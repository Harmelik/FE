using System.IO;
using System.Linq;
using System.Text;
using FE.Core;
using FE.Core.Config;
using FE.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace FE.Tests
{
    public class ProgressionAndUnitPrepTests
    {
        [OneTimeSetUp]
        public void LoadTables()
        {
            string jsonDir = Path.Combine(Application.dataPath, "Resources", "ConfigData");
            Config.LoadAll(name => File.ReadAllText(Path.Combine(jsonDir, name + ".json"), Encoding.UTF8));
        }

        [Test]
        public void AttackSpeed_AppliesWeightMinusBuildPenalty()
        {
            var stats = UnitStats.Create(20, 8, 5, 0, 3, speed: 10, dexterity: 8, luck: 5, build: 6);
            var lightWpn = new WeaponProfile("轻剑", WeaponCategory.Sword, DamageType.Physical, 5, 90, 0, 1, 1, weight: 5);
            var heavyWpn = new WeaponProfile("重斧", WeaponCategory.Axe, DamageType.Physical, 9, 80, 0, 1, 1, weight: 10);
            var cls = new UnitClassProfile("测试", WeaponCategory.Sword | WeaponCategory.Axe, 5);
            var unit = new BattleUnit(new UnitId(1), Faction.Player, "测速", 1, cls, lightWpn, stats, new GridCoord(0, 0));

            Assert.AreEqual(10, unit.GetAttackSpeed(lightWpn));
            Assert.AreEqual(6, unit.GetAttackSpeed(heavyWpn));
        }

        [Test]
        public void EngageFixedGrowth_AndSymmetricalReclass_WorkDeterministically()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);
            CharacterProgressionState hero = prep.RosterState.GetOrCreateCharacter(1001);

            Assert.AreEqual(65, hero.GrowthAccumulators.Hp);
            LevelUpResult lv2 = hero.ApplyFixedLevelUp();
            Assert.AreEqual(1, lv2.Gains.Hp);
            Assert.AreEqual(1, lv2.Gains.Dex);
            Assert.AreEqual(0, lv2.Gains.Patk);

            while (hero.Level < 10) hero.ApplyFixedLevelUp();

            Assert.IsFalse(hero.TryLearnProficiencyFromManual(104, prep.RosterState.Convoy, out _));
            Assert.IsTrue(hero.TryLearnProficiencyFromManual(103, prep.RosterState.Convoy, out _));

            StatBlock9Runtime before = hero.CurrentStats;
            Assert.IsTrue(hero.TryReclassTo(201, prep.RosterState.Convoy, out _));
            Assert.AreEqual(before.Pdef + 8, hero.CurrentStats.Pdef);
            Assert.IsFalse(hero.WeaponIds.Contains(1099));

            prep.RosterState.Convoy.AddItem(101, 1);
            Assert.IsTrue(hero.TryReclassTo(101, prep.RosterState.Convoy, out _));
            Assert.AreEqual(before.Pdef, hero.CurrentStats.Pdef);
        }

        [Test]
        public void TraumaSchemeB_AppliesDebuff_InjectsWeakness_AndDualCures()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);
            CharacterProgressionState ranger = prep.RosterState.GetOrCreateCharacter(1002);

            ranger.SetTrauma(true);
            prep.Revalidate();
            Assert.Contains(9003, prep.CurrentValidation.MandatoryCardIds.ToList());

            BattleContext ctx = prep.BuildFinalBattleContext(new BattleMap(12, 10), 7);
            BattleUnit u = ctx.Units.AllUnits.First(x => x.Fac == Faction.Player && x.DisplayName == "示例游侠");
            Assert.AreEqual(-2, u.GetStatusSum(UnitStatusType.AllStatsDelta));

            var cured = prep.RosterState.ResolvePostBattleBenchRecovery(new[] { 1001, 1003, 1004 });
            Assert.Contains(1002, cured);
            Assert.IsFalse(ranger.HasTrauma);

            ranger.SetTrauma(true);
            Assert.IsTrue(ranger.TryCureTraumaWithItem(201, prep.RosterState.Convoy, out _));
            Assert.IsFalse(ranger.HasTrauma);
        }

        [Test]
        public void PrepInventoryPanelView_Opens_FiltersConvoy_AndShowsTraumaBanner()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);

            var canvasGo = new GameObject("TestInventoryCanvas", typeof(RectTransform), typeof(Canvas));
            var panelGo = new GameObject("InventoryPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);

            try
            {
                PrepInventoryPanelView view = panelGo.AddComponent<PrepInventoryPanelView>();
                view.Open(prep, 1001, null, null, null);

                Assert.AreEqual(1001, view.SelectedCharacterId);
                Assert.Greater(view.BackpackFilledCount, 0);
                Assert.IsFalse(view.IsTraumaBannerVisible);
                StringAssert.Contains("实际攻速", view.CombatPreviewText);

                int allCount = view.ConvoyVisibleRowCount;
                view.SetFilter(6); // 道具
                Assert.Greater(view.ConvoyVisibleRowCount, 0);
                Assert.LessOrEqual(view.ConvoyVisibleRowCount, allCount);

                view.ClickDebugToggleTrauma();
                Assert.IsTrue(view.IsTraumaBannerVisible);
                Assert.IsTrue(prep.RosterState.GetOrCreateCharacter(1001).HasTrauma);
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void PrepSkillsPanelView_Opens_AndUnlocksMasteryPassive()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);

            var canvasGo = new GameObject("TestSkillsCanvas", typeof(RectTransform), typeof(Canvas));
            var panelGo = new GameObject("SkillsPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);

            try
            {
                PrepSkillsPanelView view = panelGo.AddComponent<PrepSkillsPanelView>();
                view.Open(prep, 1001, null, null, null);

                Assert.AreEqual(1001, view.SelectedCharacterId);
                Assert.AreEqual(0, view.UnlockedPoolCount);

                view.ClickDebugMastery();
                view.ClickDebugMastery();
                Assert.Contains(2, prep.RosterState.GetOrCreateCharacter(1001).UnlockedMasteryPassiveIds.ToList());
                Assert.Greater(view.UnlockedPoolCount, 0);
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void PrepReclassPanelView_InlineManualUnlock_AndReclassFlowWork()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);
            CharacterProgressionState hero = prep.RosterState.GetOrCreateCharacter(1001);
            while (hero.Level < 10) hero.ApplyFixedLevelUp();

            var canvasGo = new GameObject("TestReclassCanvas", typeof(RectTransform), typeof(Canvas));
            var panelGo = new GameObject("ReclassPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);

            try
            {
                PrepReclassPanelView view = panelGo.AddComponent<PrepReclassPanelView>();
                view.Open(prep, 1001, null, null, null);

                Assert.AreEqual(Config.Class.Count, view.ClassListRowCount);
                view.SelectTargetClass(201); // 重装骑士 (requires Axe)
                Assert.IsFalse(view.CanConfirmCurrentTarget);
                Assert.IsTrue(view.HasQuickManualButton);

                Assert.IsTrue(view.TryClickQuickManual());
                Assert.IsTrue(view.CanConfirmCurrentTarget);

                Assert.IsTrue(view.TryConfirmReclass());
                Assert.AreEqual(201, hero.CurrentClassId);
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }
    }
}
