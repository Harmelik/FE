using System.Collections.Generic;
using System.Linq;
using FE.Battle;
using FE.Core;
using NUnit.Framework;
using UnityEditor;

namespace FE.Tests
{
    public class BattleDeckSetupTests
    {
        [Test]
        public void Chapter01Encounter_HasStarterDeckWithFourMvpCards()
        {
            BattleEncounterConfig encounter =
                AssetDatabase.LoadAssetAtPath<BattleEncounterConfig>(
                    "Assets/Datas/BattleEncounters/Chapter01Encounter.asset");

            Assert.That(encounter, Is.Not.Null);
            Assert.That(encounter.DeckConfig, Is.Not.Null);
            Assert.That(encounter.DeckConfig.Cards.Count, Is.EqualTo(4));

            foreach (DeckCardEntry entry in encounter.DeckConfig.Cards)
            {
                Assert.That(entry, Is.Not.Null);
                Assert.That(entry.Card, Is.Not.Null);
                Assert.That(entry.Count, Is.EqualTo(2));
            }

            CardDefinition arcaneBolt =
                encounter.DeckConfig.FindCardDefinition("arcane_bolt");
            Assert.That(arcaneBolt, Is.Not.Null);
            Assert.That(arcaneBolt.CastMode, Is.EqualTo(CardCastMode.UnitSkill));
            Assert.That(arcaneBolt.EnergyCost, Is.EqualTo(2));
        }

        [Test]
        public void BattleSetUpFactory_InitializesEnergyAndOpeningHandFromEncounterDeck()
        {
            BattleEncounterConfig encounter =
                AssetDatabase.LoadAssetAtPath<BattleEncounterConfig>(
                    "Assets/Datas/BattleEncounters/Chapter01Encounter.asset");
            Assert.That(encounter, Is.Not.Null);

            var factory = new BattleSetUpFactory();
            BattleContext context = factory.CreateContext(encounter, battleRandomSeed: 1);

            Assert.That(context.Energy.CurrentEnergy, Is.EqualTo(2));
            Assert.That(context.Energy.MaxEnergy, Is.EqualTo(6));
            Assert.That(context.Cards.Hand.Count, Is.EqualTo(4));
            Assert.That(context.Cards.DrawPile.Count, Is.EqualTo(4));
            Assert.That(context.Cards.DiscardPile.Count, Is.EqualTo(0));

            var allCardIds = new HashSet<string>(
                context.Cards.Hand
                    .Concat(context.Cards.DrawPile)
                    .Select(card => card.Profile.CardId));

            Assert.That(allCardIds, Does.Contain("empowerment_array"));
            Assert.That(allCardIds, Does.Contain("iron_shield"));
            Assert.That(allCardIds, Does.Contain("swift_order"));
            Assert.That(allCardIds, Does.Contain("arcane_bolt"));
        }
    }
}
