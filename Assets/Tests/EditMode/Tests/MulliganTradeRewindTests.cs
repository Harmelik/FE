using System.Linq;
using FE.Core;
using NUnit.Framework;

namespace FE.Tests
{
    public class MulliganTradeRewindTests
    {
        private static BattleUnit CreateUnit(
            int id,
            Faction faction,
            string name,
            UnitClassProfile cls,
            WeaponProfile primary,
            GridCoord grid,
            InventoryItemEntry[] extraItems = null)
        {
            var inv = new System.Collections.Generic.List<InventoryItemEntry> { InventoryItemEntry.FromWeapon(primary) };
            if (extraItems != null) inv.AddRange(extraItems);
            return new BattleUnit(
                new UnitId(id),
                faction,
                name,
                1,
                cls,
                primary,
                UnitStats.Create(24, 9, 2, 7, 4, 8, 9, 6, build: 8),
                grid,
                initialInventory: inv);
        }

        [Test]
        public void OpeningMulligan_DefersWeaknessesUntilAfterConfirm_AndPreservesSnapshot()
        {
            var normalA = CardProfile.CreateComposable("n1", "铁壁", "盾", 1, CardCastMode.CommanderTactic, CardTargetKind.AllyUnit, CardColor.Blue, new[] { FE.Core.CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 4, 1) });
            var normalB = CardProfile.CreateComposable("n2", "重斩", "攻", 1, CardCastMode.CommanderTactic, CardTargetKind.EnemyUnit, CardColor.Red, new[] { FE.Core.CardEffectAtom.PhysicalDamage(5) });
            var normalC = CardProfile.CreateComposable("n3", "包扎", "疗", 1, CardCastMode.CommanderTactic, CardTargetKind.AllyUnit, CardColor.Purple, new[] { FE.Core.CardEffectAtom.Heal(6) });
            var normalD = CardProfile.CreateComposable("n4", "疾行", "移", 1, CardCastMode.CommanderTactic, CardTargetKind.AllyUnit, CardColor.Yellow, new[] { FE.Core.CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 2, 1) });
            var normalE = CardProfile.CreateComposable("n5", "穿甲", "攻", 1, CardCastMode.CommanderTactic, CardTargetKind.EnemyUnit, CardColor.Green, new[] { FE.Core.CardEffectAtom.PhysicalDamage(4) });
            var normalF = CardProfile.CreateComposable("n6", "回响", "盾", 1, CardCastMode.CommanderTactic, CardTargetKind.AllyUnit, CardColor.Blue, new[] { FE.Core.CardEffectAtom.ApplyStatus(UnitStatusType.Shield, 3, 1) });
            var weak1 = CardProfile.CreateComposable("w1", "创伤", "弱", 1, CardCastMode.CommanderTactic, CardTargetKind.Self, CardColor.Neutral, System.Array.Empty<FE.Core.CardEffectAtom>(), role: CardRole.Weakness);
            var weak2 = CardProfile.CreateComposable("w2", "噩梦", "弱", 1, CardCastMode.CommanderTactic, CardTargetKind.Self, CardColor.Neutral, System.Array.Empty<FE.Core.CardEffectAtom>(), role: CardRole.Weakness);

            var deck = new[] { normalA, normalB, normalC, normalD, normalE, normalF, weak1, weak2 };
            var cards = new BattleCardController(BattleCardRules.Default, deck, enableOpeningMulligan: true);
            var rng = new SeededBattleRandom(42);
            cards.InitializeForBattle(rng);

            Assert.IsTrue(cards.IsMulliganPending);
            Assert.AreEqual(2, cards.DeferredWeaknessCount);
            Assert.AreEqual(4, cards.Hand.Count);
            Assert.IsFalse(cards.Hand.Any(c => c.Profile.Role == CardRole.Weakness));

            // Replace 2 cards -> replacement hand is STILL weakness-free, Rule 1B draws first then shuffles tossed cards back
            var toReplace = new[] { cards.Hand[0].InstanceId, cards.Hand[1].InstanceId };
            int replaced = cards.ApplyOpeningMulligan(toReplace, rng);
            Assert.AreEqual(2, replaced);
            Assert.IsFalse(cards.IsMulliganPending);
            Assert.AreEqual(0, cards.DeferredWeaknessCount);
            Assert.AreEqual(4, cards.Hand.Count);
            Assert.AreEqual(0, cards.DiscardPile.Count);
            Assert.IsFalse(cards.Hand.Any(c => c.Profile.Role == CardRole.Weakness));
            Assert.IsFalse(cards.Hand.Any(c => toReplace.Contains(c.InstanceId)));
            Assert.IsTrue(toReplace.All(id => cards.DrawPile.Any(c => c.InstanceId == id)));

            // Both weakness cards are now safely shuffled into the draw pile
            Assert.AreEqual(2, cards.DrawPile.Count(c => c.Profile.Role == CardRole.Weakness));
            Assert.AreEqual(4, cards.DrawPile.Count);
        }

        [Test]
        public void TradeItems_EnforcesPrfAndLastWeapon_AllowsNonProfHold_AndMergesIntoOneHistoryEntry()
        {
            var knightCls = new UnitClassProfile("Knight", WeaponCategory.Sword | WeaponCategory.Lance, 5);
            var rangerCls = new UnitClassProfile("Ranger", WeaponCategory.Bow | WeaponCategory.Sword, 5);
            var sword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1, configWeaponId: 1001);
            var lance = new WeaponProfile("IronLance", WeaponCategory.Lance, DamageType.Physical, 7, 80, 0, 1, 1, configWeaponId: 1002);
            var prfGun = new WeaponProfile("ArcaneGun", WeaponCategory.Crossbow, DamageType.Magical, 10, 95, 10, 1, 4, configWeaponId: 1099, isPersonal: true);
            var bow = new WeaponProfile("HunterBow", WeaponCategory.Bow, DamageType.Physical, 6, 85, 0, 2, 2, configWeaponId: 1003);
            var vuln = new ConsumableProfile("vuln", "伤药", "HP+10", ConsumableEffectKind.HealSelf, 10, 3, configItemId: 1);

            var knight = CreateUnit(1, Faction.Player, "Knight", knightCls, sword, new GridCoord(1, 1), new[]
            {
                InventoryItemEntry.FromWeapon(lance),
                InventoryItemEntry.FromWeapon(prfGun),
                InventoryItemEntry.FromConsumable(vuln)
            });
            var ranger = CreateUnit(2, Faction.Player, "Ranger", rangerCls, bow, new GridCoord(2, 1));
            var enemy = CreateUnit(3, Faction.Enemy, "Bandit", knightCls, sword, new GridCoord(7, 7));

            var units = new BattleUnitController();
            var map = new BattleMap(10, 10);
            units.AddUnit(knight, map);
            units.AddUnit(ranger, map);
            units.AddUnit(enemy, map);

            var ctx = new BattleContext(map, units, new SeededBattleRandom(7), new BattleTurnController(units));
            var processor = new BattleCommandProcessor(ctx);

            // Personal weapon locked
            Assert.IsFalse(knight.CanSwapInventorySlotWith(ranger, 2, 4, out _));

            // Cannot take ranger's ONLY equippable weapon
            Assert.IsFalse(knight.CanSwapInventorySlotWith(ranger, 3, 0, out _));

            // Trade knight's IronLance (slot 1) to ranger's empty slot (slot 4) — allowed as 代持!
            Assert.IsTrue(processor.BeginUnitAction(knight.Id));
            Assert.IsTrue(processor.Execute(new TradeItemsCommand(knight.Id, knight.CurGrid, ranger.Id, 1, 4)).IsSuccess);
            Assert.IsFalse(knight.HasActed);
            Assert.AreEqual(0, processor.History.Count); // Still inside open transaction!
            Assert.AreEqual(2, ranger.Inventory.Count);
            Assert.AreEqual("IronLance", ranger.Inventory[1].Weapon.DisplayName);
            Assert.AreEqual("HunterBow", ranger.EquippedWeapon.DisplayName); // Ranger keeps equipping bow!

            // Finish unit turn with Wait -> merges Trade + Wait into ONE single history entry
            Assert.IsTrue(processor.Execute(new MoveAndWaitCommand(knight.Id, knight.CurGrid)).IsSuccess);
            Assert.IsTrue(knight.HasActed);
            Assert.AreEqual(1, processor.History.Count);
            Assert.AreEqual(BattleHistoryActionType.Wait, processor.History.Entries[0].PrimaryActionType);
            Assert.IsTrue(processor.History.Entries[0].Steps.Any(s => s.ActionType == BattleHistoryActionType.Trade));

            // Rewind 1 step restores both inventories cleanly!
            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.IsFalse(knight.HasActed);
            Assert.AreEqual(4, knight.Inventory.Count);
            Assert.AreEqual(1, ranger.Inventory.Count);
        }

        [Test]
        public void TradeThenUnitSkill_MergesIntoSingleCardPlayHistoryEntry()
        {
            var knightCls = new UnitClassProfile("Knight", WeaponCategory.Sword | WeaponCategory.Lance, 5);
            var sword = new WeaponProfile("IronSword", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1, configWeaponId: 1001);
            var vuln = new ConsumableProfile("vuln", "伤药", "HP+10", ConsumableEffectKind.HealSelf, 10, 3, configItemId: 1);
            var skill = CardProfile.CreateComposable("sk1", "猛击", "打", 0, CardCastMode.UnitSkill, CardTargetKind.EnemyUnit, CardColor.Red, new[] { FE.Core.CardEffectAtom.PhysicalDamage(5) }, minRange: 1, maxRange: 3);

            var knight = CreateUnit(1, Faction.Player, "Knight", knightCls, sword, new GridCoord(1, 1), new[] { InventoryItemEntry.FromConsumable(vuln) });
            var ally = CreateUnit(2, Faction.Player, "Ally", knightCls, sword, new GridCoord(2, 1));
            var enemy = CreateUnit(3, Faction.Enemy, "Enemy", knightCls, sword, new GridCoord(1, 2));

            var units = new BattleUnitController();
            var map = new BattleMap(10, 10);
            units.AddUnit(knight, map);
            units.AddUnit(ally, map);
            units.AddUnit(enemy, map);

            var cards = new BattleCardController(BattleCardRules.Default, new[] { skill, skill, skill, skill });
            var ctx = new BattleContext(map, units, new SeededBattleRandom(9), new BattleTurnController(units), cards: cards);
            var processor = new BattleCommandProcessor(ctx);

            Assert.IsTrue(processor.BeginUnitAction(knight.Id));
            Assert.IsTrue(processor.Execute(new TradeItemsCommand(knight.Id, knight.CurGrid, ally.Id, 1, 4)).IsSuccess);
            Assert.AreEqual(0, processor.History.Count);

            var cardId = ctx.Cards.Hand[0].InstanceId;
            Assert.IsTrue(processor.Execute(new PlayCardCommand(cardId, CardPlayTarget.ForUnit(enemy.Id, knight.Id, knight.CurGrid))).IsSuccess);
            Assert.AreEqual(1, processor.History.Count);
            Assert.AreEqual(BattleHistoryKind.CardPlay, processor.History.Entries[0].Kind);
            Assert.IsTrue(processor.History.Entries[0].Steps.Any(s => s.ActionType == BattleHistoryActionType.Trade));

            // Single rewind restores BOTH traded consumable AND enemy HP AND hand card!
            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.AreEqual(2, knight.Inventory.Count);
            Assert.AreEqual(1, ally.Inventory.Count);
            Assert.AreEqual(24, enemy.CurHP);
            Assert.AreEqual(4, ctx.Cards.Hand.Count);
        }
    }
}
