using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using FE.Core.Config;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class BattleUnitDetailViewTests
    {
        private sealed class FixedRandom : IBattleRandom
        {
            public int RollPercent() => 50;
            public int NextInt(int maxExclusive) => 0;
            public BattleRandomState CaptureState() => new BattleRandomState(1);
            public void RestoreState(BattleRandomState state) { }
        }

        [SetUp]
        public void SetUp()
        {
            BattleConfigLoader.EnsureLoaded();
        }

        [TearDown]
        public void TearDown()
        {
            Config.Clear();
        }

        [Test]
        public void DetailView_DisplaysCommanderSkill_GroupedPassives_StatsRating_AndItemDetails()
        {
            var map = new BattleMap(6, 6);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var rules = new BattleRulePipeline();
            rules.Register(new ArcherTrapRangePassive());

            var context = new BattleContext(map, units, new FixedRandom(), turns, rules: rules);

            var archerClass = new UnitClassProfile(
                "狙击手",
                WeaponCategory.Bow | WeaponCategory.Sword,
                5,
                MovementType.Foot,
                immuneToBreak: false,
                classPassiveIds: new[] { 4 });

            var silverBow = new WeaponProfile("银弓", WeaponCategory.Bow, DamageType.Physical, 9, 88, 10, 2, 2);
            var reaverSword = new WeaponProfile("斩枪剑", WeaponCategory.Sword, DamageType.Physical, 6, 90, 0, 1, 1, reversesWeaponTriangle: true);
            var potion = new ConsumableProfile("potion_small", "伤药", "恢复自身 15 点生命值。", ConsumableEffectKind.HealSelf, 15, 3);

            var unitStats = UnitStats.Create(maxHP: 32, patk: 12, phyDef: 7, matk: 4, magicDef: 6, speed: 11, dexterity: 10, luck: 8);
            var commander = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "蕾达",
                5,
                archerClass,
                silverBow,
                unitStats,
                new GridCoord(2, 2),
                isBoss: false,
                initialInventory: new[]
                {
                    InventoryItemEntry.FromWeapon(silverBow),
                    InventoryItemEntry.FromWeapon(reaverSword),
                    InventoryItemEntry.FromConsumable(potion, 2)
                },
                isCommander: true,
                personalPassiveIds: new[] { 11 },
                equippedPassiveIds: new[] { 13 });

            commander.AddStatus(new UnitStatusInstance(UnitStatusType.PAtkDelta, 3, 2, StatusScope.MultiTurn));
            commander.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 6, 1));
            units.AddUnit(commander, map);

            var canvasGo = new GameObject("DetailTestCanvas", typeof(RectTransform), typeof(CanvasGroup));
            BattleUnitDetailView detailView = canvasGo.AddComponent<BattleUnitDetailView>();

            detailView.Show(commander, context);

            Assert.That(detailView.IsVisible, Is.True);
            Assert.That(detailView.HeaderUnitNameText, Is.EqualTo("蕾达"));
            // 32 + 12 + 4 + 11 + 10 + 7 + 6 + 8 = 90
            Assert.That(detailView.TotalRatingText, Is.EqualTo("90"));
            // Commander skill (1) + Personal (1) + Class (1) + Equippable (1) = 4
            Assert.That(detailView.VisiblePassiveRowCount, Is.EqualTo(4));
            Assert.That(detailView.SelectedPassiveNameText, Is.EqualTo("猎手指挥：陷阱远投"));
            Assert.That(detailView.SelectedPassiveDescText, Does.Contain("最大释放射程 +1"));

            // Select Personal passive (index 1: 占地)
            detailView.SelectPassiveRowForDisplay(1);
            Assert.That(detailView.SelectedPassiveNameText, Is.EqualTo("占地"));
            Assert.That(detailView.SelectedPassiveDescText, Does.Contain("有利地形"));

            // Select Reaver Sword (index 1) and Consumable (index 2)
            Assert.That(detailView.VisibleInventoryRowCount, Is.EqualTo(3));
            detailView.SelectInventoryRowForDisplay(1);
            Assert.That(detailView.SelectedItemDetailText, Does.Contain("斩枪剑"));
            Assert.That(detailView.SelectedItemDetailText, Does.Contain("逆武器"));

            detailView.SelectInventoryRowForDisplay(2);
            Assert.That(detailView.SelectedItemDetailText, Does.Contain("伤药"));
            Assert.That(detailView.SelectedItemDetailText, Does.Contain("15"));

            Object.DestroyImmediate(canvasGo);
        }

        [Test]
        public void DetailView_SwitchesRightTabs_AndShowsStagedCardStatusesAndTileAuras()
        {
            var map = new BattleMap(6, 6);
            map.SetTerrain(new GridCoord(2, 2), TerrainType.Forest);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var context = new BattleContext(map, units, new FixedRandom(), turns);

            var mageClass = new UnitClassProfile(
                "魔导士",
                WeaponCategory.Tome,
                4,
                MovementType.Foot,
                classPassiveIds: new[] { 25 });
            var tome = new WeaponProfile("雷电", WeaponCategory.Tome, DamageType.Magical, 6, 85, 5, 1, 2);
            var mage = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "西洛可",
                2,
                mageClass,
                tome,
                UnitStats.Create(26, 4, 5, 10, 8, 9, 8, 7),
                new GridCoord(2, 2));
            mage.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, 4, 2, StatusScope.MultiTurn));
            mage.AddStatus(new UnitStatusInstance(UnitStatusType.Broken, 1, 1, StatusScope.FullTurn));
            mage.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 5, 1));
            units.AddUnit(mage, map);

            var auraAllyClass = new UnitClassProfile(
                "卫兵",
                WeaponCategory.Lance,
                4,
                MovementType.Foot,
                classPassiveIds: new[] { 2 });
            var auraAlly = new BattleUnit(
                new UnitId(2),
                Faction.Player,
                "歌姬",
                1,
                auraAllyClass,
                new WeaponProfile("铁枪", WeaponCategory.Lance, DamageType.Physical, 5, 85, 0, 1, 1),
                UnitStats.Create(24, 7, 6, 2, 4, 7, 7, 6),
                new GridCoord(3, 2),
                personalPassiveIds: new[] { 22 }); // 绯红声援 (AuraAllies 1~2)
            units.AddUnit(auraAlly, map);

            CardProfile arcaneStorm = StageFCommanderCatalog.CreateArcaneStormCard();
            var stagedCard = new CardInstance(new CardInstanceId(10), arcaneStorm);

            var canvasGo = new GameObject("DetailTabTestCanvas", typeof(RectTransform), typeof(CanvasGroup));
            BattleUnitDetailView detailView = canvasGo.AddComponent<BattleUnitDetailView>();

            detailView.Show(mage, context, stagedCard);

            Assert.That(detailView.ActiveRightTab, Is.EqualTo(0));
            Assert.That(detailView.StatusOverviewText, Does.Contain("护盾 +5"));
            Assert.That(detailView.StatusOverviewText, Does.Contain("中毒4(2回合)"));

            detailView.SwitchRightTab(1);
            Assert.That(detailView.ActiveRightTab, Is.EqualTo(1));
            Assert.That(detailView.StagedCardTabText, Does.Contain(arcaneStorm.DisplayName));
            Assert.That(detailView.FullStatusTabText, Does.Contain("破防"));
            Assert.That(detailView.FullStatusTabText, Does.Contain("中毒"));
            Assert.That(detailView.TerrainAuraTabText, Does.Contain("森林"));
            Assert.That(detailView.TerrainAuraTabText, Does.Contain("绯红声援"));

            detailView.SwitchRightTab(1); // wraps cleanly 1 -> 0
            Assert.That(detailView.ActiveRightTab, Is.EqualTo(0));

            Object.DestroyImmediate(canvasGo);
        }

        [Test]
        public void DetailView_CycleAndCloseCallbacks_InvokeCleanly_AndHideClearsVisibility()
        {
            var map = new BattleMap(4, 4);
            var units = new BattleUnitController();
            var turns = new BattleTurnController(units);
            var context = new BattleContext(map, units, new FixedRandom(), turns);

            var unit = new BattleUnit(
                new UnitId(1),
                Faction.Player,
                "剑圣",
                UnitStats.Create(25, 9, 5, 1, 3, 12, 10, 6, movement: 5, minAttackRange: 1, maxAttackRange: 1),
                new GridCoord(1, 1));
            units.AddUnit(unit, map);

            var canvasGo = new GameObject("DetailCloseTestCanvas", typeof(RectTransform), typeof(CanvasGroup));
            CanvasGroup group = canvasGo.GetComponent<CanvasGroup>();
            BattleUnitDetailView detailView = canvasGo.AddComponent<BattleUnitDetailView>();

            int cycleDeltaSum = 0;
            bool closed = false;
            detailView.Show(
                unit,
                context,
                stagedCardForUnit: null,
                onCycleUnit: d => cycleDeltaSum += d,
                onClose: () => closed = true);

            Assert.That(detailView.IsVisible, Is.True);
            Assert.That(group.alpha, Is.EqualTo(1f));
            Assert.That(group.blocksRaycasts, Is.True);

            detailView.Hide();
            Assert.That(detailView.IsVisible, Is.False);
            Assert.That(group.alpha, Is.EqualTo(0f));
            Assert.That(group.interactable, Is.False);
            Assert.That(group.blocksRaycasts, Is.False);
            Assert.That(cycleDeltaSum, Is.EqualTo(0));
            Assert.That(closed, Is.False);

            Object.DestroyImmediate(canvasGo);
        }
    }
}
