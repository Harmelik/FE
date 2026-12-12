using System.Collections.Generic;
using System.Linq;
using FE.Core;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleCardMotionFlowTests
    {
        private static UnitStats MakeStats()
        {
            return UnitStats.Create(
                maxHP: 24,
                patk: 8,
                phyDef: 3,
                matk: 8,
                magicDef: 3,
                speed: 8,
                dexterity: 10,
                luck: 5,
                movement: 4,
                minAttackRange: 1,
                maxAttackRange: 1);
        }

        [Test]
        public void CardFlowEvents_OpeningDraw_RecordsDrawnEvents_AndDrainClearsBuffer()
        {
            CardProfile shield = DefaultBattleCardCatalog.CreateIronShieldCard();
            var deck = new[] { shield, shield, shield, shield, shield, shield };

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            units.AddUnit(new BattleUnit(new UnitId(1), Faction.Player, "P", MakeStats(), new GridCoord(0, 0)), map);
            units.AddUnit(new BattleUnit(new UnitId(2), Faction.Enemy, "E", MakeStats(), new GridCoord(4, 4)), map);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(1),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, deck));

            Assert.That(context.Cards.PendingFlowEvents.Count, Is.EqualTo(4));
            Assert.That(
                context.Cards.PendingFlowEvents.All(e => e.Kind == CardFlowEventKind.DrawnToHand),
                Is.True);

            List<CardFlowEvent> drained = context.Cards.DrainFlowEvents();
            Assert.That(drained.Count, Is.EqualTo(4));
            Assert.That(context.Cards.PendingFlowEvents.Count, Is.EqualTo(0));
        }

        [Test]
        public void CardFlowEvents_EmptyDrawPileReshuffle_EmitsShuffledBeforeSubsequentDraws()
        {
            CardProfile shield = DefaultBattleCardCatalog.CreateIronShieldCard();
            var deck = new[] { shield, shield, shield, shield };

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "P", MakeStats(), new GridCoord(0, 0));
            units.AddUnit(hero, map);
            units.AddUnit(new BattleUnit(new UnitId(2), Faction.Enemy, "E", MakeStats(), new GridCoord(4, 4)), map);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(2),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, deck));
            var processor = new BattleCommandProcessor(context);

            // Drain opening hand events first.
            context.Cards.DrainFlowEvents();

            // Play 2 cards into discard; drawPile is now empty (0) and discardPile has 2.
            Assert.That(processor.Execute(new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);
            Assert.That(processor.Execute(new PlayCardCommand(context.Cards.Hand[0].InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);
            context.Cards.DrainFlowEvents();

            // Next player turn draws 2 -> must emit Shuffled(2) before DrawnToHand(s).
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);
            Assert.That(processor.Execute(new EndPhaseCommand()).IsSuccess, Is.True);

            List<CardFlowEvent> turnEvents = context.Cards.DrainFlowEvents();
            Assert.That(turnEvents.Count, Is.EqualTo(3));
            Assert.That(turnEvents[0].Kind, Is.EqualTo(CardFlowEventKind.Shuffled));
            Assert.That(turnEvents[0].Count, Is.EqualTo(2));
            Assert.That(turnEvents[1].Kind, Is.EqualTo(CardFlowEventKind.DrawnToHand));
            Assert.That(turnEvents[2].Kind, Is.EqualTo(CardFlowEventKind.DrawnToHand));
        }

        [Test]
        public void CardFlowEvents_RevelationWeaknessOnDraw_EmitsSingleRevealedOnDrawEvent()
        {
            CardProfile shield = DefaultBattleCardCatalog.CreateIronShieldCard();
            CardProfile bogged = StageFCommanderCatalog.CreateBoggedDownWeaknessCard();

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "猎手", MakeStats(), new GridCoord(0, 0));
            units.AddUnit(hero, map);
            units.AddUnit(new BattleUnit(new UnitId(2), Faction.Enemy, "E", MakeStats(), new GridCoord(4, 4)), map);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(3),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(
                    new BattleCardRules(openingHandSize: 0, turnStartDrawCount: 1, maxHandSize: 6, discardHandAtTurnEnd: false),
                    new[] { bogged, shield }));

            context.Cards.DrainFlowEvents();
            context.Cards.Draw(2, context.BattleRandom, context);

            List<CardFlowEvent> events = context.Cards.DrainFlowEvents();
            Assert.That(events.Count, Is.EqualTo(2));
            Assert.That(events.Count(e => e.Kind == CardFlowEventKind.RevealedOnDraw && e.Card.Profile.CardId == "bogged_down"), Is.EqualTo(1));
            Assert.That(events.Count(e => e.Kind == CardFlowEventKind.PlayedToDiscard), Is.EqualTo(0));
            Assert.That(context.Cards.DiscardPile.Any(c => c.Profile.CardId == "bogged_down"), Is.True);
        }

        [Test]
        public void CardFlowEvents_PlayNormalAndExhaustCards_EmitsCorrectDisposalEvents_AndRewindClearsPending()
        {
            CardProfile shield = DefaultBattleCardCatalog.CreateIronShieldCard();
            CardProfile exhaustCard = CardProfile.CreateComposable(
                "exhaust_shield",
                "一次性护盾",
                "消耗。",
                1,
                CardCastMode.CommanderTactic,
                CardTargetKind.AllyUnit,
                CardColor.Blue,
                new[] { CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 4) },
                exhaustsOnPlay: true);

            var map = new BattleMap(5, 5);
            var units = new BattleUnitController();
            var hero = new BattleUnit(new UnitId(1), Faction.Player, "战士", MakeStats(), new GridCoord(0, 0));
            units.AddUnit(hero, map);
            units.AddUnit(new BattleUnit(new UnitId(2), Faction.Enemy, "E", MakeStats(), new GridCoord(4, 4)), map);

            var context = new BattleContext(
                map,
                units,
                new SeededBattleRandom(4),
                new BattleTurnController(units),
                energy: new BattleEnergyState(BattleEnergyRules.Default),
                cards: new BattleCardController(BattleCardRules.Default, new[] { shield, exhaustCard, shield, exhaustCard }));
            var processor = new BattleCommandProcessor(context);
            context.Cards.DrainFlowEvents();

            CardInstance normalInst = context.Cards.Hand.First(c => c.Profile.CardId == "iron_shield");
            CardInstance exhaustInst = context.Cards.Hand.First(c => c.Profile.CardId == "exhaust_shield");

            Assert.That(processor.Execute(new PlayCardCommand(normalInst.InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);
            Assert.That(processor.Execute(new PlayCardCommand(exhaustInst.InstanceId, CardPlayTarget.ForUnit(hero.Id))).IsSuccess, Is.True);

            List<CardFlowEvent> events = context.Cards.DrainFlowEvents();
            Assert.That(events.Count, Is.EqualTo(2));
            Assert.That(events[0].Kind, Is.EqualTo(CardFlowEventKind.PlayedToDiscard));
            Assert.That(events[0].Exhausted, Is.False);
            Assert.That(events[1].Kind, Is.EqualTo(CardFlowEventKind.PlayedToExhaust));
            Assert.That(events[1].Exhausted, Is.True);

            // Rewind clears any unconsumed pending flow events so stale animations do not replay.
            context.Cards.Draw(0, context.BattleRandom, context);
            Assert.That(processor.TryRewindToBefore(0), Is.True);
            Assert.That(context.Cards.PendingFlowEvents.Count, Is.EqualTo(0));
        }

        [Test]
        public void BattleCardAnimator_HandlesEditModeFlowAndCancelSafely()
        {
            var go = new GameObject("CardHudTest", typeof(RectTransform));
            var animator = go.AddComponent<BattleCardAnimator>();
            animator.Configure(go.GetComponent<RectTransform>(), null, null, null, null, null);

            CardProfile bogged = StageFCommanderCatalog.CreateBoggedDownWeaknessCard();
            var inst = new CardInstance(new CardInstanceId(1), bogged);
            bool impactCalled = false;

            animator.PlayFlowBatch(
                new[] { CardFlowEvent.RevealedOnDraw(inst, false) },
                null,
                null,
                null,
                _ => impactCalled = true);

            Assert.That(impactCalled, Is.True);
            Assert.That(animator.IsAnimating, Is.False);

            animator.CancelAll();
            Object.DestroyImmediate(go);
        }
    }
}
