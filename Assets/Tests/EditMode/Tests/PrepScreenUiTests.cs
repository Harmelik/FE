using System.Collections.Generic;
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
    public class PrepScreenUiTests
    {
        [OneTimeSetUp]
        public void LoadTables()
        {
            string jsonDir = Path.Combine(Application.dataPath, "Resources", "ConfigData");
            Config.LoadAll(name => File.ReadAllText(Path.Combine(jsonDir, name + ".json"), Encoding.UTF8));
        }

        [Test]
        public void PrepSessionState_SwapsPositions_SwitchesCommanders_AndBuildsFinalContext()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);

            Assert.IsTrue(prep.CanStartBattle(out _));
            Assert.IsFalse(prep.TryToggleDeploy(1001, out _));

            GridCoord gA = prep.DeployedPositions[1001];
            GridCoord gB = prep.DeployedPositions[1002];
            Assert.IsTrue(prep.TrySwapOrMoveSpawn(gA, gB));
            Assert.AreEqual(gB, prep.DeployedPositions[1001]);
            Assert.AreEqual(gA, prep.DeployedPositions[1002]);

            Assert.IsTrue(prep.TrySelectCommander(1002, out _));
            Assert.AreEqual(1002, prep.CommanderId);
            Assert.IsTrue(prep.TrySelectCommander(1001, out _));
            Assert.AreEqual(1001, prep.CommanderId);

            BattleContext ctx = prep.BuildFinalBattleContext(new BattleMap(12, 10), 11);
            BattleUnit knight = ctx.Units.AllUnits.First(u => u.Fac == Faction.Player && u.DisplayName == "示例骑士");
            Assert.AreEqual(gB, knight.CurGrid);
        }

        [Test]
        public void PrepDeckbuilderPanelView_Builds4x2Binder_Paginates_AndCyclesVariants()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);

            var canvasGo = new GameObject("TestPrepCanvas", typeof(RectTransform), typeof(Canvas));
            var panelGo = new GameObject("DeckbuilderPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);

            try
            {
                PrepDeckbuilderPanelView panel = panelGo.AddComponent<PrepDeckbuilderPanelView>();
                panel.Open(prep, _ => null, null, null);

                Assert.Greater(panel.VisibleBinderTileCount, 0);
                Assert.LessOrEqual(panel.VisibleBinderTileCount, PrepDeckbuilderPanelView.CardsPerPage);
                Assert.GreaterOrEqual(panel.TotalPages, 2);
                Assert.Greater(panel.DeckRowCount, 10);
                StringAssert.Contains("XP", panel.XpSummaryText);
                StringAssert.Contains("14/14", panel.CountSummaryText);

                int beforePage = panel.CurrentPage;
                panel.StepPage(1);
                Assert.AreEqual(beforePage + 1, panel.CurrentPage);

                panel.StepPage(-1);
                panel.CycleBinderTileVariant(0, 1);

                panel.OpenInspectModalForCard(Config.Card.Get(2001));
                Assert.IsTrue(panel.IsInspectModalOpen);
                Assert.IsTrue(panel.TryCloseInspectModal());
                Assert.IsFalse(panel.IsInspectModalOpen);
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }

        [Test]
        public void PrepRosterPanelView_PopulatesAllStageRosterCharacters()
        {
            StageConfig stage = Config.Stage.Get(1);
            var prep = new PrepSessionState(stage);

            var canvasGo = new GameObject("TestRosterCanvas", typeof(RectTransform), typeof(Canvas));
            var panelGo = new GameObject("RosterPanel", typeof(RectTransform));
            panelGo.transform.SetParent(canvasGo.transform, false);

            try
            {
                PrepRosterPanelView roster = panelGo.AddComponent<PrepRosterPanelView>();
                roster.Open(prep, null, null);

                Assert.AreEqual(stage.RosterCharacterIds.Count, roster.RosterRowCount);
                StringAssert.Contains("4 / 4", roster.HeaderCountText);
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }
    }
}
