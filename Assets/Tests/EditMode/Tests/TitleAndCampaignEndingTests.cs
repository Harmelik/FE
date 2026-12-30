using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FE.Core;
using FE.Core.Config;
using Luban.SimpleJSON;
using NUnit.Framework;
using static FE.Core.CampaignEndingService;
using static FE.Core.CampaignProgressState;
using static FE.Core.CampaignSaveSerializer;
using static FE.Core.SaveSlotSelector;

namespace FE.Tests
{
    public sealed class TitleAndCampaignEndingTests
    {
        private const int Hero = 1001, Ranger = 1002, Mage = 1003, Gunner = 1004, Guard = 1005;
        private const int TraumaCard = 9003;
        private static readonly int[] Allies = { Hero, Ranger, Mage, Gunner, Guard };
        private static readonly string[] DifficultyNames = { "普通", "困难", "疯狂" };

        private static string Table(string name) =>
            File.ReadAllText(Path.Combine("Assets", "Resources", "ConfigData", name + ".json"));

        [OneTimeSetUp]
        public void LoadTables() => Config.LoadAll(Table);

        [OneTimeTearDown]
        public void ReleaseTables() => Config.Clear();

        private static BattleMap ChapterMap(StageConfig stage)
        {
            if (ChapterMapCatalog.TryCreateBuiltInMap(stage.MapAssetKey, out var map)) return map;
            // Chapter 1 stores its terrain in a text asset. Keep the Core runner independent of Unity.
            Assert.AreEqual(1, stage.Id);
            string data = File.ReadAllText(Path.Combine("Assets", "Datas", "BattleMaps", stage.MapAssetKey + ".asset"));
            int Dimension(string key) => int.Parse(Regex.Match(data, @"(?m)^\s*" + key + @":\s*(\d+)").Groups[1].Value);
            map = new BattleMap(Dimension("width"), Dimension("height"), isScenarioMap: true);
            var tiles = Regex.Matches(data, @"gridPosition:\s*\{x:\s*(\d+),\s*y:\s*(\d+)\}\s*terrainType:\s*(\d+)");
            Assert.Greater(tiles.Count, 0);
            Assert.AreEqual(Regex.Matches(data, "gridPosition:").Count, tiles.Count);
            foreach (Match tile in tiles)
                map.SetTerrain(new GridCoord(int.Parse(tile.Groups[1].Value), int.Parse(tile.Groups[2].Value)),
                    (TerrainType)int.Parse(tile.Groups[3].Value));
            return map;
        }

        private static PrepSessionState OpenPrep(CampaignProgressState campaign)
        {
            var stage = Config.Stage.Get(campaign.CurrentStageId);
            PrepSessionState Open() => new PrepSessionState(stage, campaign.PresetStore, campaign.CampaignXpCap,
                campaign.RosterState, campaign.SelectedCommanderId,
                campaign.SavedDeploymentStageId == stage.Id ? campaign.SavedDeployedPositions : null);
            var prep = Open();
            // The fifth deployment in chapter 2 changes the required number of custom cards.
            if (prep.CurrentCustomCardIds.Count == LubanDeckbuilderService.GetRequiredCustomCount(prep.DeployedCount))
                return prep;
            campaign.PresetStore.SavePreset(prep.CommanderId, LubanDeckbuilderService.BuildDefaultCustomDeck(
                prep.CommanderId, prep.GetDeployedCharacterIdList(), campaign.CampaignXpCap));
            return Open();
        }

        private static CampaignProgressState Load(string json)
        {
            Assert.IsTrue(Deserialize(json, out var saved, out _), "Cannot restore campaign");
            return saved;
        }

        private static void CheckRules(BattleContext battle, int difficulty)
        {
            var rules = battle.EnemyAiRules;
            Assert.AreEqual(difficulty, rules.DifficultyId);
            Assert.IsTrue(rules.DynamicActionOrder);
            Assert.AreEqual(difficulty >= 2, rules.CoordinatedLethal);
            Assert.AreEqual(difficulty == 3, rules.IgnoreZeroDamageTargets);
        }

        private static void CheckTrauma(PrepSessionState prep, BattleContext battle, int expected)
        {
            Assert.AreEqual(expected, prep.CurrentValidation.MandatoryCardIds.Count(id => id == TraumaCard));
            Assert.AreEqual(expected, prep.CurrentValidation.FinalDeckCardIds.Count(id => id == TraumaCard));
            var cards = battle.Cards.CaptureState();
            var deck = cards.DrawPile.Concat(cards.Hand).Concat(cards.DiscardPile)
                .Concat(cards.ExhaustPile).Concat(cards.DeferredOpeningWeaknesses);
            Assert.AreEqual(expected, deck.Count(c => c.Profile.ConfigId == TraumaCard), "Actual battle deck");
            if (cards.IsMulliganPending)
                Assert.AreEqual(expected, cards.DeferredOpeningWeaknesses.Count(c => c.Profile.ConfigId == TraumaCard));
        }

        [TestCase(1, 8, false, "动态出手序")]
        [TestCase(2, 5, true, "动态出手序 + 多敌合击集火")]
        [TestCase(3, 3, true, "动态出手序 + 多敌合击集火 + 无视 0 伤或 0 命中目标，绕打后排")]
        public void Title_OptionsMatchTheActualRules(int id, int limit, bool trauma, string tactics)
        {
            var options = GetDifficultyOptions();
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, options.Select(o => o.DifficultyId));
            var option = options[id - 1];
            Assert.AreEqual(DifficultyNames[id - 1], option.Name);
            Assert.AreEqual(limit, option.RewindLimit);
            Assert.AreEqual(trauma, option.TraumaWeaknessEnabled);
            Assert.AreEqual(tactics, option.AiSummary);
            string injury = trauma ? "带伤出战会加入创伤弱点牌" : "带伤出战不加入创伤弱点牌";
            Assert.AreEqual($"每章可回溯 {limit} 次，{injury}。敌军采用{tactics}。", option.Description);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void Title_NewCampaignStartsClean(int id)
        {
            var c = CreateNewCampaign(1, id);
            Assert.AreEqual(id, c.DifficultyId);
            Assert.AreEqual(1, c.CurrentStageId);
            Assert.AreEqual(8, c.CampaignXpCap);
            Assert.AreEqual(500, c.Gold);
            Assert.AreEqual(Hero, c.SelectedCommanderId);
            CollectionAssert.AreEquivalent(Allies, c.RosterState.Characters.Keys);
            Assert.IsEmpty(c.CompletedStageIds);
            Assert.IsEmpty(c.ChapterRecords);
            Assert.IsEmpty(c.UnitRecords);
            Assert.IsFalse(c.IsCampaignCleared);
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(99)]
        [TestCase(int.MinValue)]
        [TestCase(int.MaxValue)]
        public void Title_RejectsUnknownDifficulty(int id)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => CreateNewCampaign(1, id));
            Assert.AreEqual("difficultyId", error.ParamName);
        }

        [TestCase(1, false)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        [TestCase(2, true)]
        [TestCase(3, false)]
        [TestCase(3, true)]
        public void Prep_WoundedStartersButNotBenchAffectDeck(int id, bool mulligan)
        {
            var c = CreateNewCampaign(1, id);
            foreach (int unit in new[] { Ranger, Mage, Guard }) c.RosterState.Characters[unit].SetTrauma(true);
            var prep = OpenPrep(Load(Serialize(c)));
            Assert.AreEqual(id, prep.DifficultyId);
            Assert.AreEqual(2, prep.GetDeployedTraumaCount());
            Assert.IsFalse(prep.IsDeployed(Guard));
            CheckRules(prep.BuildPreviewBattleContext(ChapterMap(prep.Stage), 7), id);
            var battle = prep.BuildFinalBattleContext(ChapterMap(prep.Stage), 7, mulligan);
            CheckRules(battle, id);
            CheckTrauma(prep, battle, id == 1 ? 0 : 2);
            var wounded = battle.Units.AllUnits.Single(u => u.CharacterConfigId == Ranger);
            Assert.AreEqual(-2, wounded.GetStatusSum(UnitStatusType.AllStatsDelta));
            if (mulligan)
            {
                Assert.IsTrue(battle.Cards.IsMulliganPending);
                battle.Cards.ApplyOpeningMulligan(Array.Empty<CardInstanceId>(), battle.BattleRandom);
                Assert.IsFalse(battle.Cards.IsMulliganPending);
                CheckTrauma(prep, battle, id == 1 ? 0 : 2);
            }
        }

        [Test]
        public void Prep_IndependentCampaignsAndStandaloneUseTheirOwnRules()
        {
            var stage = Config.Stage.Get(1);
            var normal = OpenPrep(CreateNewCampaign(1, 1));
            var lunatic = OpenPrep(CreateNewCampaign(1, 3));
            var standalone = new PrepSessionState(stage);
            Assert.AreEqual(2, stage.DifficultyId);
            Assert.AreEqual(2, CreateNewCampaign().DifficultyId);
            Assert.AreEqual(2, standalone.DifficultyId);
            CheckRules(lunatic.BuildFinalBattleContext(ChapterMap(stage), 7), 3);
            CheckRules(normal.BuildFinalBattleContext(ChapterMap(stage), 7), 1);
            CheckRules(standalone.BuildFinalBattleContext(ChapterMap(stage), 7), 2);
        }

        [TestCase(1)]
        [TestCase(3)]
        public void Prep_HardAlsoOverridesANonHardChapter(int stageDefault)
        {
            // All shipped stage defaults are Hard. Use a fresh in-memory row to expose a fallback to it.
            var row = JSON.Parse(Table("tbstage")).Children.Single(r => r["id"].AsInt == 1);
            row["difficultyId"] = stageDefault;
            var stage = new StageConfig(row);
            var c = CreateNewCampaign(1, 2);
            c.RosterState.Characters[Mage].SetTrauma(true);
            var prep = new PrepSessionState(stage, c.PresetStore, c.CampaignXpCap, c.RosterState);
            Assert.AreEqual(2, prep.DifficultyId);
            CheckRules(prep.BuildPreviewBattleContext(ChapterMap(stage), 7), 2);
            var battle = prep.BuildFinalBattleContext(ChapterMap(stage), 7);
            CheckRules(battle, 2);
            CheckTrauma(prep, battle, 1);
            Assert.AreEqual(stageDefault, stage.DifficultyId);
            Assert.AreEqual(stageDefault, new PrepSessionState(stage).DifficultyId);
        }

        [Test]
        public void Title_OfflineDifficultyValidationBeforeTablesAreReady()
        {
            Config.Clear();
            try
            {
                foreach (int id in new[] { 1, 2, 3 })
                {
                    var c = CreateNewCampaign(1, id);
                    Assert.AreEqual(id, c.DifficultyId);
                    Assert.IsTrue(TryReadSummary(Serialize(c), out var slot));
                    Assert.AreEqual(DifficultyNames[id - 1], slot.DifficultyName);
                }
                foreach (int id in new[] { -1, 0, 99 })
                    Assert.Throws<ArgumentOutOfRangeException>(() => CreateNewCampaign(1, id));
            }
            finally { LoadTables(); }
        }

        [Test]
        public void Prep_SharedRoster()
        {
            var active = CreateNewCampaign(1, 3);
            var prep = OpenPrep(active);
            Assert.AreEqual(3, prep.DifficultyId);
            // A second campaign can reject an already bound roster, but must not change the first one.
            try { _ = new CampaignProgressState(1, 8, 1, active.RosterState); }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            Assert.AreEqual((3, 3, 3), (active.DifficultyId, prep.DifficultyId, Load(Serialize(active)).DifficultyId),
                "A different campaign rewrote an existing campaign, prep and save");
        }

        // Use the public command path for movement, reinforcements, actual kills, rewinds and outcomes.
        // Direct damage only prepares casualties. No test assigns an outcome or changes a table row.
        private sealed class Chapter
        {
            public readonly PrepSessionState Prep;
            public readonly BattleContext Battle;
            public readonly BattleCommandProcessor Commands;

            public Chapter(CampaignProgressState state)
            {
                Prep = OpenPrep(state);
                Assert.IsTrue(Prep.CanStartBattle(out string reason), reason);
                Battle = Prep.BuildFinalBattleContext(ChapterMap(Prep.Stage), 7);
                Commands = new BattleCommandProcessor(Battle, Config.Difficulty.Get(Battle.EnemyAiRules.DifficultyId).RewindLimit);
            }

            public BattleUnit Player(int id) =>
                Battle.Units.AllUnits.Single(u => u.Fac == Faction.Player && u.CharacterConfigId == id);

            public void Run(IBattleCommand command)
            {
                var result = Commands.Execute(command);
                Assert.IsTrue(result.IsSuccess, $"Ch{Prep.Stage.Id} {command.GetType().Name} {result.ErrorMessage}");
            }

            public void RewindWait()
            {
                var leader = Player(Hero);
                int index = Commands.History.Count;
                Run(new MoveAndWaitCommand(leader.Id, leader.CurGrid));
                Assert.IsTrue(Commands.TryRewindToBefore(index));
                Assert.IsFalse(leader.HasActed);
            }

            public void NextTurn()
            {
                Run(new EndPhaseCommand());
                Run(new EndPhaseCommand());
            }

            private void Advance(int id, int x, int y)
            {
                Run(new MoveAndWaitCommand(Player(id).Id, new GridCoord(x, y)));
                NextTurn();
            }

            private void FinishEnemy(int id, int x, int y, int fromX, int fromY)
            {
                var unit = Player(id);
                var foe = Battle.Units.GetUnitByGrid(new GridCoord(x, y));
                Assert.AreEqual(Faction.Enemy, foe.Fac);
                // A one-turn accuracy and damage boost makes the outcome independent of hit rolls.
                unit.AddStatus(new UnitStatusInstance(UnitStatusType.AllStatsDelta, 100));
                int slot = id == Hero ? unit.Inventory.ToList().FindIndex(i => i.Weapon?.ConfigWeaponId == 1099)
                    : unit.EquippedWeaponIndex;
                Assert.GreaterOrEqual(slot, 0);
                Run(new MoveAndAttackCommand(unit.Id, foe.Id, new GridCoord(fromX, fromY), slot));
                Assert.IsTrue(foe.IsDead, $"Expected a finishing blow at ({x},{y})");
            }

            public void Win()
            {
                switch (Prep.Stage.Id)
                {
                    case 1:
                        Advance(Mage, 5, 2);
                        Advance(Mage, 6, 4);
                        FinishEnemy(Mage, 9, 6, 7, 6);
                        break;
                    case 2:
                        // Visit one village, then finish the rout with the turn-three reinforcement.
                        Advance(Mage, 4, 3);
                        FinishEnemy(Mage, 7, 2, 6, 3);
                        NextTurn();
                        FinishEnemy(Mage, 9, 1, 9, 2);
                        NextTurn();
                        Run(new MoveAndInteractCommand(Player(Hero).Id, new GridCoord(4, 2), 201));
                        NextTurn();
                        Advance(Hero, 7, 3);
                        FinishEnemy(Hero, 8, 4, 8, 3);
                        NextTurn();
                        FinishEnemy(Hero, 9, 5, 9, 4);
                        NextTurn();
                        FinishEnemy(Mage, 10, 4, 8, 4);
                        NextTurn();
                        FinishEnemy(Mage, 7, 6, 8, 5);
                        NextTurn();
                        FinishEnemy(Mage, 9, 7, 9, 6);
                        NextTurn();
                        FinishEnemy(Mage, 11, 6, 9, 6);
                        break;
                    case 3:
                        FinishEnemy(Hero, 5, 3, 4, 3);
                        NextTurn();
                        Advance(Hero, 8, 4);
                        Advance(Hero, 12, 5);
                        Run(new MoveAndSeizeCommand(Player(Hero).Id, new GridCoord(12, 4)));
                        break;
                    case 4:
                        // Retreat after scoring a kill. Neither that kill nor the deployed turn should be lost.
                        FinishEnemy(Ranger, 7, 4, 5, 4);
                        Player(Ranger).ApplyDamage(Player(Ranger).CurHP);
                        for (int i = 0; i < 6; i++) NextTurn();
                        break;
                    case 5:
                        Assert.AreEqual(StageEscapeModeCfg.CommanderLastLeaveTrauma, Prep.Stage.EscapeRuleMode);
                        FinishEnemy(Hero, 5, 5, 4, 5);
                        NextTurn();
                        Advance(Hero, 8, 5);
                        Advance(Hero, 10, 3);
                        Run(new MoveAndEscapeCommand(Player(Hero).Id, new GridCoord(13, 4)));
                        break;
                    default:
                        Assert.Fail("Unexpected stage " + Prep.Stage.Id);
                        break;
                }
                Assert.AreEqual(BattleOutcomeType.PlayerVictory, Battle.Turns.CurrentOutcome.OutcomeType);
            }

            public BattleSettlementReport Settle(CampaignProgressState target, int rewinds = 0) =>
                BattleSettlementService.ApplyVictorySettlement(target, Prep, Battle, rewinds);
        }

        [TestCase(1, 8)]
        [TestCase(2, 5)]
        [TestCase(3, 3)]
        public void Rewind_BattleLimitAndActualUsageSurviveSettlement(int difficulty, int limit)
        {
            var c = CreateNewCampaign(1, difficulty);
            var ch = new Chapter(c);
            for (int i = 0; i < limit; i++) ch.RewindWait();
            Assert.AreEqual(0, ch.Commands.RemainingRewinds);
            ch.Run(new MoveAndWaitCommand(ch.Player(Hero).Id, ch.Player(Hero).CurGrid));
            Assert.IsFalse(ch.Commands.TryRewindToBefore(0));
            Assert.IsFalse(ch.Commands.History.TryRewindToBefore(0));
            CheckRules(ch.Battle, difficulty);
            ch.Win();
            var report = ch.Settle(c, -1);
            Assert.AreEqual(limit, report.RewindCount);
            Assert.AreEqual(limit, Load(Serialize(c)).ChapterRecords.Single().Rewinds);
            Assert.AreEqual(limit, BuildEndingSummary(c).TotalRewinds);
        }

        private static CampaignChapterRecord Record(int id, int turns, int rewinds, int kills, int enemies, bool bonus) =>
            new CampaignChapterRecord(id, Config.Stage.Get(id).Name, turns, rewinds, kills, enemies, bonus);

        private static void CheckUnit(CampaignProgressState c, int id, int deployed, int kills, int retreats)
        {
            Assert.IsTrue(c.UnitRecords.TryGetValue(id, out var row), "Missing unit " + id);
            Assert.AreEqual(id, row.CharacterId);
            Assert.AreEqual(deployed, row.BattlesDeployed, "Deployments of " + id);
            Assert.AreEqual(kills, row.TotalKills, "Kills by " + id);
            Assert.AreEqual(retreats, row.TotalRetreats, "Retreats by " + id);
        }

        private static void CheckChapter(CampaignProgressState c, BattleSettlementReport report, CampaignChapterRecord expected)
        {
            Assert.AreEqual(expected.StageId, report.ClearedStageId);
            Assert.AreEqual(expected.StageName, report.ClearedStageName);
            Assert.AreEqual(expected.Turns, report.TurnCount, "Turns in " + expected.StageId);
            Assert.AreEqual(expected.Rewinds, report.RewindCount);
            Assert.AreEqual(expected.DefeatedEnemies, report.DefeatedEnemies);
            Assert.AreEqual(expected.TotalEnemies, report.TotalEnemies, "Spawned enemies in " + expected.StageId);
            Assert.AreEqual(expected.BonusObjectiveAchieved, report.BonusObjectiveAchieved);
            Assert.AreEqual(expected, c.ChapterRecords.Single(r => r.StageId == expected.StageId));
            Assert.AreEqual(expected.StageId == 5, report.IsCampaignCleared);
            Assert.AreEqual(report.IsCampaignCleared, c.IsCampaignCleared);
            Assert.AreEqual(expected.StageId == 5 ? 0 : expected.StageId + 1, report.NextStageId);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void FiveChapters_SaveAfterEveryVictoryPreservesDifficultyAndBothLedgers(int id)
        {
            var expected = new[]
            {
                Record(1, 3, 1, 1, 5, true),
                Record(2, 11, 2, 8, 8, false),
                Record(3, 4, 0, 1, 8, true),
                Record(4, 6, 1, 1, 8, false),
                Record(5, 4, 2, 1, 8, false)
            };
            var c = CreateNewCampaign(1, id);
            foreach (var row in expected)
            {
                int n = row.StageId;
                Assert.AreEqual(n, c.CurrentStageId);
                Assert.AreEqual(id, c.DifficultyId);
                var ch = new Chapter(c);
                Assert.AreEqual(id, ch.Prep.DifficultyId);
                CheckRules(ch.Battle, id);
                CheckTrauma(ch.Prep, ch.Battle, n == 5 && id != 1 ? 1 : 0);
                for (int i = 0; i < row.Rewinds; i++) ch.RewindWait();
                ch.Win();
                var report = ch.Settle(c);
                CheckChapter(c, report, row);
                CollectionAssert.AreEquivalent(Allies.Take(n == 1 ? 4 : 5), report.UnitReports.Select(u => u.CharacterId));
                Assert.AreEqual(row.DefeatedEnemies, report.UnitReports.Sum(u => u.Kills));
                Assert.AreEqual(n == 5 ? 4 : n == 4 ? 1 : 0, report.UnitReports.Count(u => u.WasRetreated));
                Assert.AreEqual(Math.Min(n + 1, 5), c.CurrentStageId);
                Assert.AreEqual(id, c.DifficultyId);
                var units = c.UnitRecords.Values.OrderBy(u => u.CharacterId).ToArray();
                Assert.AreEqual(n == 1 ? 4 : 5, units.Length);
                c = Load(Serialize(c));
                Assert.AreEqual(id, c.DifficultyId);
                Assert.AreEqual(n == 5, c.IsCampaignCleared);
                CollectionAssert.AreEqual(Enumerable.Range(1, n), c.CompletedStageIds);
                CollectionAssert.AreEqual(expected.Take(n), c.ChapterRecords.OrderBy(r => r.StageId));
                CollectionAssert.AreEqual(units, c.UnitRecords.Values.OrderBy(u => u.CharacterId));
            }
            CheckUnit(c, Hero, 5, 4, 0);
            CheckUnit(c, Ranger, 5, 1, 2);
            CheckUnit(c, Mage, 5, 7, 1);
            CheckUnit(c, Gunner, 5, 0, 1);
            CheckUnit(c, Guard, 4, 0, 1);
            var summary = BuildEndingSummary(c);
            Assert.AreEqual(5, summary.ClearedChapterCount);
            Assert.AreEqual(5, summary.TotalChapterCount);
            Assert.AreEqual(28, summary.TotalTurns);
            Assert.AreEqual(6, summary.TotalRewinds);
            Assert.AreEqual(12, summary.TotalDefeatedEnemies);
            Assert.AreEqual(2, summary.BonusObjectivesAchieved);
            Assert.AreEqual(5, summary.TotalRetreats);
            Assert.AreEqual(Mage, summary.MvpCharacterId);
            Assert.AreEqual(28 + (id - 1) * 5, summary.RankScore);
            Assert.AreEqual(id, summary.DifficultyId);
            Assert.AreEqual(DifficultyNames[id - 1], summary.DifficultyName);
            Assert.AreEqual(4800, summary.FinalGold);
            Assert.AreEqual(20, summary.FinalXpCap);
        }

        [TestCase(1, "remove", 0)]
        [TestCase(2, "remove", 1)]
        [TestCase(3, "add", 2)]
        [TestCase(3, "commander", 1)]
        public void Prep_TransitionKeepsTrauma(int id, string change, int expected)
        {
            var c = CreateNewCampaign(1, id);
            c.RosterState.Characters[Mage].SetTrauma(true);
            c.RosterState.Characters[Guard].SetTrauma(true);
            var prep = OpenPrep(c);
            if (change == "commander") Assert.IsTrue(prep.TrySelectCommander(Ranger, out _));
            else
            {
                Assert.IsTrue(prep.TryToggleDeploy(Gunner, out _));
                if (change == "add") Assert.IsTrue(prep.TryToggleDeploy(Guard, out _));
            }
            var immediate = prep.CurrentValidation;
            var transition = prep.LastTransitionDiff.Validation;
            prep.Revalidate();
            Assert.AreEqual(expected, prep.CurrentValidation.MandatoryCardIds.Count(i => i == TraumaCard));
            Assert.AreEqual(expected, immediate.MandatoryCardIds.Count(i => i == TraumaCard), "Before Revalidate");
            Assert.AreEqual(expected, transition.FinalDeckCardIds.Count(i => i == TraumaCard), "Transition deck");
        }

        [Test]
        public void Rewind_ReplayingTheWinningBlowCreditsOneKill()
        {
            var c = CreateNewCampaign(1, 3);
            var ch = new Chapter(c);
            ch.Win();
            Assert.IsTrue(ch.Commands.TryRewindToBefore(ch.Commands.History.Count - 1));
            Assert.AreEqual(0, ch.Player(Mage).BattleKillsCount);
            Assert.AreEqual(BattleOutcomeType.None, ch.Battle.Turns.CurrentOutcome.OutcomeType);
            var mage = ch.Player(Mage);
            var boss = ch.Battle.Units.AllUnits.Single(u => u.IsBoss);
            ch.Run(new MoveAndAttackCommand(mage.Id, boss.Id, new GridCoord(7, 6), mage.EquippedWeaponIndex));
            CheckChapter(c, ch.Settle(c), Record(1, 3, 1, 1, 5, true));
            CheckUnit(c, Mage, 1, 1, 0);
            Assert.IsFalse(ch.Commands.TryRewindToBefore(0));
        }

        [Test]
        public void ModeB_FourSurvivingStragglersCostTwentyPoints()
        {
            var c = CreateNewCampaign(5, 3);
            var ch = new Chapter(c);
            ch.Win();
            var report = ch.Settle(c);
            Assert.IsTrue(ch.Player(Hero).IsEscaped);
            Assert.IsFalse(ch.Player(Hero).WasAbandonedOnEscape);
            CheckUnit(c, Hero, 1, 1, 0);
            foreach (int id in Allies.Skip(1))
            {
                Assert.IsFalse(ch.Player(id).IsDead);
                Assert.IsTrue(ch.Player(id).WasAbandonedOnEscape);
                Assert.IsTrue(report.UnitReports.Single(u => u.CharacterId == id).WasRetreated);
                Assert.IsTrue(c.RosterState.Characters[id].HasTrauma);
                CheckUnit(c, id, 1, 0, 1);
            }
            var summary = BuildEndingSummary(Load(Serialize(c)));
            Assert.AreEqual(4, summary.TotalRetreats);
            Assert.AreEqual(35, summary.RankScore); // 45 + 10 - 4 * 5
            Assert.AreEqual(4, summary.UnitEndings.Count(u => u.TotalRetreats == 1));
        }

        private static CampaignProgressState ClearedFinale()
        {
            var c = CreateNewCampaign(5, 3);
            var first = new Chapter(c);
            first.Win();
            CheckChapter(c, first.Settle(c), Record(5, 4, 0, 1, 8, false));
            return Load(Serialize(c));
        }

        [Test]
        public void Replay_NewFinaleOverwritesChapterAndPreservesClearFlag()
        {
            var c = CreateNewCampaign(1, 3);
            for (int stage = 1; stage <= 5; stage++)
            {
                Assert.AreEqual(stage, c.CurrentStageId);
                var first = new Chapter(c);
                first.Win();
                first.Settle(c);
            }
            var prior = c.ChapterRecords.Where(r => r.StageId != 5).ToArray();
            Assert.AreEqual(4, prior.Length);
            Assert.IsTrue(c.IsCampaignCleared);
            c = Load(Serialize(c));
            var replay = new Chapter(c);
            replay.RewindWait();
            // Change the route, enemy count and bonus as well as the clock and rewind count.
            var leader = replay.Player(Hero);
            foreach (var enemy in replay.Battle.Units.AllUnits.Where(u => u.Fac == Faction.Enemy))
            {
                enemy.ApplyDamage(enemy.CurHP);
                replay.Player(Mage).ApplyBattleProgressionGain(0, 0, isKill: true);
            }
            replay.Run(new MoveAndInteractCommand(leader.Id, new GridCoord(5, 2), 501));
            replay.NextTurn();
            replay.Run(new MoveAndWaitCommand(leader.Id, new GridCoord(4, 5)));
            replay.NextTurn();
            replay.Run(new MoveAndWaitCommand(leader.Id, new GridCoord(8, 5)));
            replay.NextTurn();
            replay.Run(new MoveAndInteractCommand(leader.Id, new GridCoord(10, 7), 502));
            replay.NextTurn();
            replay.Run(new MoveAndWaitCommand(leader.Id, new GridCoord(11, 4)));
            replay.NextTurn();
            replay.Run(new MoveAndEscapeCommand(leader.Id, new GridCoord(13, 4)));
            var expected = Record(5, 6, 1, 6, 8, true);
            CheckChapter(c, replay.Settle(c), expected);
            c = Load(Serialize(c));
            Assert.IsTrue(c.IsCampaignCleared);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, c.CompletedStageIds);
            CollectionAssert.AreEquivalent(prior.Concat(new[] { expected }), c.ChapterRecords);
            var ending = BuildEndingSummary(c);
            Assert.AreEqual(5, ending.ClearedChapterCount);
            Assert.AreEqual(30, ending.TotalTurns);
            Assert.AreEqual(17, ending.TotalDefeatedEnemies);
            Assert.AreEqual(3, ending.BonusObjectivesAchieved);
            Assert.AreEqual(1, ending.TotalRewinds);
        }

        [Test]
        public void Replay_NoDoubleCredit()
        {
            var c = ClearedFinale();
            var replay = new Chapter(c);
            replay.Win();
            replay.Settle(c);
            var ending = BuildEndingSummary(Load(Serialize(c)));
            // The only chapter on file has one kill and four retreats, regardless of retries.
            Assert.AreEqual(1, ending.ChapterRecords.Count);
            Assert.AreEqual(1, ending.TotalDefeatedEnemies);
            Assert.AreEqual((1, 1, 4, 35),
                (ending.UnitEndings.Max(u => u.BattlesDeployed), ending.UnitEndings.Sum(u => u.TotalKills),
                    ending.TotalRetreats, ending.RankScore), "Deployments, kills, retreats, score");
        }

        [Test]
        public void Replay_ReplacesOldLineup()
        {
            var c = CreateNewCampaign(4, 3);
            foreach (int stage in new[] { 4, 5 })
            {
                Assert.AreEqual(stage, c.CurrentStageId);
                var first = new Chapter(c);
                first.Win();
                first.Settle(c);
            }
            var prep = OpenPrep(c);
            Assert.IsTrue(prep.TryToggleDeploy(Guard, out _));
            c.CapturePrepState(prep);
            c = Load(Serialize(c));
            var replay = new Chapter(c);
            Assert.IsFalse(replay.Prep.IsDeployed(Guard));
            replay.Win();
            var report = replay.Settle(c);
            Assert.IsFalse(report.UnitReports.Any(u => u.CharacterId == Guard));
            // Guard participated in chapter 4 and sat out the replacement for chapter 5.
            CheckUnit(c, Guard, 1, 0, 0);
            Assert.AreEqual(4, BuildEndingSummary(c).TotalRetreats); // One in chapter 4, three in chapter 5.
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(int.MaxValue)]
        public void Career_SaturatesEveryCounterBeforeAndAfterLoad(int kills)
        {
            var c = CreateNewCampaign();
            const int max = int.MaxValue;
            c.UnitRecords[Hero] = new CampaignUnitRecord(Hero, max - 1, max - 1, max - 1);
            c.AccumulateUnitRecord(Hero, kills, true);
            CheckUnit(c, Hero, max, kills == 0 ? max - 1 : max, max);
            c = Load(Serialize(c));
            c.AccumulateUnitRecord(Hero, 2, true);
            CheckUnit(c, Hero, max, max, max);
            c.AccumulateUnitRecord(Hero, int.MinValue, false);
            CheckUnit(c, Hero, max, max, max);
        }

        [Test]
        public void Career_FinalSettlementAtLimitDoesNotWrap()
        {
            var c = CreateNewCampaign(5);
            c.UnitRecords[Hero] = new CampaignUnitRecord(Hero, int.MaxValue, int.MaxValue, 0);
            c.UnitRecords[Mage] = new CampaignUnitRecord(Mage, int.MaxValue, 3, int.MaxValue);
            var ch = new Chapter(c);
            ch.Win();
            ch.Settle(c);
            CheckUnit(c, Hero, int.MaxValue, int.MaxValue, 0);
            CheckUnit(c, Mage, int.MaxValue, 3, int.MaxValue);
            Assert.AreEqual(int.MaxValue, BuildEndingSummary(c).TotalRetreats);
            Assert.AreEqual(0, BuildEndingSummary(c).RankScore);
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void Records_NonPositiveIdsDoNotMutateCampaign(int id)
        {
            var c = CreateNewCampaign();
            Assert.Throws<ArgumentOutOfRangeException>(() => c.AccumulateUnitRecord(id, 10, true));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                c.UpsertChapterRecord(new CampaignChapterRecord(id, null, 1, 0, 1, 1, true)));
            Assert.IsEmpty(c.ChapterRecords);
            Assert.IsEmpty(c.UnitRecords);
        }

        private static string Snapshot(CampaignProgressState state)
        {
            var data = JSON.Parse(Serialize(state));
            data.Remove("savedAtUtc");
            return data.ToString();
        }

        private static void Reject<T>(CampaignProgressState c, TestDelegate settle) where T : Exception
        {
            var chapters = c.ChapterRecords.ToArray();
            var units = c.UnitRecords.ToArray();
            bool cleared = c.IsCampaignCleared;
            string before = Snapshot(c);
            Assert.Throws<T>(settle);
            Assert.AreEqual(cleared, c.IsCampaignCleared);
            CollectionAssert.AreEqual(chapters, c.ChapterRecords);
            CollectionAssert.AreEquivalent(units, c.UnitRecords);
            Assert.AreEqual(before, Snapshot(c), "Rejected settlement altered the campaign");
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void Settlement_OngoingOrLostNeverWritesRecords(bool defeated, bool cleared)
        {
            var c = cleared ? ClearedFinale() : CreateNewCampaign(5);
            var ch = new Chapter(c);
            ch.RewindWait();
            if (defeated)
            {
                var leader = ch.Player(Hero);
                leader.ApplyDamage(leader.CurHP);
                ch.Run(new EndPhaseCommand());
            }
            Assert.AreEqual(defeated ? BattleOutcomeType.PlayerDefeat : BattleOutcomeType.None,
                ch.Battle.Turns.CurrentOutcome.OutcomeType);
            Reject<InvalidOperationException>(c, () => ch.Settle(c));
        }

        [TestCase(1)]
        [TestCase(5)]
        public void Settlement_SameBattleCanNeverBePaidTwice(int chapter)
        {
            var c = CreateNewCampaign(chapter);
            var ch = new Chapter(c);
            ch.Win();
            ch.Settle(c);
            Reject<InvalidOperationException>(c, () => ch.Settle(c));
            Assert.IsFalse(ch.Commands.History.TryRewindToBefore(0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Settlement_OtherSlotWithIdenticalProgressIsStillForeign(bool substitutePrep)
        {
            var source = CreateNewCampaign(5, 3);
            var ch = new Chapter(source);
            var target = Load(Serialize(source));
            var prep = substitutePrep ? OpenPrep(target) : ch.Prep;
            ch.Win();
            string original = Snapshot(source);
            Reject<InvalidOperationException>(target, () =>
                BattleSettlementService.ApplyVictorySettlement(target, prep, ch.Battle, 0));
            Assert.AreEqual(original, Snapshot(source));
            Assert.IsTrue(ch.Settle(source).IsCampaignCleared);
            Assert.IsFalse(target.IsCampaignCleared);
        }

        [Test]
        public void Settlement_StaleChapterCannotDisplaceNextChapter()
        {
            var c = CreateNewCampaign(1);
            var stale = new Chapter(c);
            var current = new Chapter(c);
            stale.Win();
            current.Win();
            current.Settle(c);
            Assert.AreEqual(2, c.CurrentStageId);
            Reject<InvalidOperationException>(c, () => stale.Settle(c));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Settlement_FinalOverflowIsAtomicAndRetryable(bool fullConvoy)
        {
            var c = CreateNewCampaign(4);
            var bridge = new Chapter(c);
            bridge.Win();
            bridge.Settle(c);
            var ch = new Chapter(c);
            ch.Win();
            var convoy = c.RosterState.Convoy;
            if (fullConvoy) convoy.AddItem(1, int.MaxValue - convoy.GetItemCount(1));
            else c.Gold = int.MaxValue - 1199;
            Reject<OverflowException>(c, () => ch.Settle(c));
            Assert.IsFalse(c.IsCampaignCleared);
            Assert.AreEqual(1, c.ChapterRecords.Count);
            if (fullConvoy) Assert.IsTrue(convoy.TryTakeItem(1));
            else c.Gold--;
            Assert.IsTrue(ch.Settle(c).IsCampaignCleared);
            Assert.AreEqual(int.MaxValue, fullConvoy ? convoy.GetItemCount(1) : c.Gold);
            CheckUnit(c, Ranger, 2, 1, 2);
            Assert.AreEqual(2, c.ChapterRecords.Count);
        }

        [Test]
        public void Settlement_FullWeaponStackLeavesNoChapterOneRecord()
        {
            var c = CreateNewCampaign();
            var ch = new Chapter(c);
            ch.Win();
            var convoy = c.RosterState.Convoy;
            convoy.AddWeapon(1006, int.MaxValue - convoy.GetWeaponCount(1006));
            Reject<OverflowException>(c, () => ch.Settle(c));
            Assert.IsTrue(convoy.TryTakeWeapon(1006));
            Assert.AreEqual(2, ch.Settle(c).NextStageId);
            CheckUnit(c, Mage, 1, 1, 0);
        }

        [Test]
        public void Settlement_StandaloneMapWithNoNextStageDoesNotClearCampaign()
        {
            var c = CreateNewCampaign(1);
            var template = new StageConfig(JSON.Parse(Table("tbstage")).Children.Single(s => s["id"].AsInt == 1));
            var prep = new PrepSessionState(template);
            var battle = LubanBattleFactory.CreateBattleContextFromStage(template, new BattleMap(12, 10), 7,
                prep.CommanderId, prep.BuildLaunchDeployments(), prep.CurrentCustomCardIds);
            var boss = battle.Units.AllUnits.Single(u => u.IsBoss);
            boss.ApplyDamage(boss.CurHP);
            Assert.IsTrue(new BattleCommandProcessor(battle).Execute(new EndPhaseCommand()).IsSuccess);
            Assert.AreEqual(BattleOutcomeType.PlayerVictory, battle.Turns.CurrentOutcome.OutcomeType);
            var report = BattleSettlementService.ApplyVictorySettlement(c, prep, battle, 0);
            Assert.AreEqual(0, report.NextStageId);
            Assert.IsFalse(report.IsCampaignCleared);
            Assert.IsFalse(c.IsCampaignCleared);
            Assert.IsEmpty(c.CompletedStageIds);
            Assert.IsEmpty(c.ChapterRecords);
            Assert.IsEmpty(c.UnitRecords);
        }

        [Test]
        public void Settlement_MissingSuccessor()
        {
            // Broken foreign key, not a terminal chapter. Only the in-memory provider changes.
            var stages = JSON.Parse(Table("tbstage"));
            stages.Children.Single(r => r["id"].AsInt == 1)["nextStageId"] = 999999;
            try
            {
                Config.LoadAll(name => name == "tbstage" ? stages.ToString() : Table(name));
                var c = CreateNewCampaign();
                var ch = new Chapter(c);
                ch.Win();
                string before = Snapshot(c);
                BattleSettlementReport report;
                try { report = ch.Settle(c); }
                catch (InvalidOperationException)
                {
                    Assert.AreEqual(before, Snapshot(c));
                    return;
                }
                Assert.AreEqual((false, false), (c.IsCampaignCleared, report.IsCampaignCleared),
                    "A dangling chapter 1 link triggered the campaign ending");
            }
            finally { LoadTables(); }
        }

        [Test]
        public void ModeB_EarlierEscapeIsSafeAndFallenAllyCountsOnlyOnce()
        {
            var c = CreateNewCampaign(5);
            var ch = new Chapter(c);
            var ranger = ch.Player(Ranger);
            var hero = ch.Player(Hero);
            var fallen = ch.Player(Gunner);
            fallen.ApplyDamage(fallen.CurHP);
            foreach (var enemy in ch.Battle.Units.AllUnits.Where(u => u.Fac == Faction.Enemy))
                enemy.ApplyDamage(enemy.CurHP);
            foreach (var grid in new[] { new GridCoord(4, 5), new GridCoord(8, 5), new GridCoord(11, 4) })
            {
                ch.Run(new MoveAndWaitCommand(ranger.Id, grid));
                ch.NextTurn();
            }
            ch.Run(new MoveAndEscapeCommand(ranger.Id, new GridCoord(13, 4)));
            Assert.IsTrue(ranger.IsEscaped);
            Assert.AreEqual(BattleOutcomeType.None, ch.Battle.Turns.CurrentOutcome.OutcomeType);
            foreach (var grid in new[] { new GridCoord(4, 5), new GridCoord(8, 5), new GridCoord(11, 4) })
            {
                ch.Run(new MoveAndWaitCommand(hero.Id, grid));
                ch.NextTurn();
            }
            ch.Run(new MoveAndEscapeCommand(hero.Id, new GridCoord(13, 5)));
            var report = ch.Settle(c);
            Assert.IsTrue(report.IsCampaignCleared);
            Assert.IsFalse(ranger.WasAbandonedOnEscape);
            Assert.IsFalse(fallen.WasAbandonedOnEscape);
            Assert.AreEqual(2, ch.Battle.Units.AllUnits.Count(u => u.WasAbandonedOnEscape));
            CheckUnit(c, Ranger, 1, 0, 0);
            CheckUnit(c, Gunner, 1, 0, 1);
            Assert.AreEqual(3, BuildEndingSummary(c).TotalRetreats);
        }

        // Exact breakpoints on both sides of each grade. Expected scores are fixed examples.
        [TestCase(3, 5, 0, 0, 100, CampaignRank.S)]
        [TestCase(2, 5, 0, 0, 100, CampaignRank.S)]
        [TestCase(3, 5, 3, 0, 99, CampaignRank.S)]
        [TestCase(2, 4, 0, 0, 90, CampaignRank.S)]
        [TestCase(3, 4, 3, 0, 89, CampaignRank.A)]
        [TestCase(1, 4, 0, 2, 75, CampaignRank.A)]
        [TestCase(2, 3, 3, 0, 74, CampaignRank.B)]
        [TestCase(2, 1, 0, 0, 60, CampaignRank.B)]
        [TestCase(1, 2, 3, 0, 59, CampaignRank.C)]
        [TestCase(1, 0, 22, 0, 1, CampaignRank.C)]
        [TestCase(1, 0, 20, 1, 0, CampaignRank.C)]
        [TestCase(1, 0, 40, 5, 0, CampaignRank.C)]
        public void Rank_ThresholdsAndClamping(int difficulty, int bonuses, int rewinds, int retreats,
            int score, CampaignRank rank)
        {
            var c = CreateNewCampaign(5, difficulty);
            for (int i = 1; i <= 5; i++)
                c.UpsertChapterRecord(Record(i, 8, rewinds / 5 + (i <= rewinds % 5 ? 1 : 0), 1, 5, i <= bonuses));
            c.UnitRecords[Mage] = new CampaignUnitRecord(Mage, 5, 5, retreats);
            var s = BuildEndingSummary(c);
            Assert.AreEqual(bonuses, s.BonusObjectivesAchieved);
            Assert.AreEqual(rewinds, s.TotalRewinds);
            Assert.AreEqual(retreats, s.TotalRetreats);
            Assert.AreEqual(score, s.RankScore);
            Assert.AreEqual(rank, s.Rank);
            StringAssert.StartsWith(rank.ToString(), s.RankTitle);
            StringAssert.Contains($"{score} 分", s.RankSummary);
            StringAssert.Contains($"{bonuses}/5", s.RankSummary);
        }

        [TestCase(1, 61)]
        [TestCase(2, 78)]
        public void Rank_FloorsFractionAndOnlyScoresRecordedChapters(int achieved, int expected)
        {
            var c = CreateNewCampaign(5, 1);
            c.CompletedStageIds.AddRange(new[] { 1, 2, 3, 4, 5 });
            for (int stage = 3; stage <= 5; stage++)
                c.UpsertChapterRecord(Record(stage, 8, 0, 3, 8, stage - 2 <= achieved));
            var s = BuildEndingSummary(c);
            Assert.AreEqual(5, s.ClearedChapterCount);
            Assert.AreEqual(3, s.ChapterRecords.Count);
            Assert.AreEqual(expected, s.RankScore);
            StringAssert.Contains($"{achieved}/3", s.RankSummary);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Rank_NoRecordsNoDivisionAndNoPhantomMvp(bool legacy)
        {
            var c = CreateNewCampaign(1, 3);
            if (legacy) c.CompletedStageIds.AddRange(new[] { 1, 2, 2, -1 });
            var s = BuildEndingSummary(c);
            Assert.AreEqual(legacy ? 2 : 0, s.ClearedChapterCount);
            Assert.AreEqual(0, s.RankScore);
            Assert.AreEqual(CampaignRank.C, s.Rank);
            Assert.AreEqual(0, s.TotalTurns);
            Assert.AreEqual(0, s.TotalRewinds);
            Assert.AreEqual(0, s.TotalRetreats);
            Assert.AreEqual(0, s.TotalDefeatedEnemies);
            Assert.AreEqual(0, s.MvpCharacterId);
            Assert.IsFalse(s.UnitEndings.Any(u => u.IsMvp));
            Assert.IsFalse(string.IsNullOrWhiteSpace(s.RankSummary));
        }

        [Test]
        public void Ending_SortsAStableSnapshotWithoutMutatingCampaign()
        {
            var c = CreateNewCampaign(5, 2);
            c.Gold = 107;
            c.CampaignXpCap = 31;
            c.UnlockedCardIds.Add(2051);
            c.CompletedStageIds.AddRange(new[] { 1, 2, 3 });
            foreach (int id in new[] { 5, 1, 3 }) c.UpsertChapterRecord(Record(id, id, 0, 0, 5, false));
            c.UpsertChapterRecord(Record(1, 6, 2, 1, 5, true));
            c.AccumulateUnitRecord(Gunner, 1, false);
            var s = BuildEndingSummary(c);
            CollectionAssert.AreEqual(new[] { 5, 1, 3 }, c.ChapterRecords.Select(r => r.StageId));
            c.ChapterRecords.Clear();
            c.AccumulateUnitRecord(Hero, 9, false);
            c.Gold = 0;
            c.UnlockedCardIds.Clear();
            Assert.AreEqual(4, s.ClearedChapterCount);
            CollectionAssert.AreEqual(new[] { 1, 3, 5 }, s.ChapterRecords.Select(r => r.StageId));
            Assert.AreEqual(14, s.TotalTurns);
            Assert.AreEqual(2, s.TotalRewinds);
            Assert.AreEqual(1, s.TotalDefeatedEnemies);
            Assert.AreEqual(1, s.BonusObjectivesAchieved);
            Assert.AreEqual(107, s.FinalGold);
            Assert.AreEqual(31, s.FinalXpCap);
            Assert.AreEqual(1, s.UnlockedCardCount);
            Assert.AreEqual(Gunner, s.MvpCharacterId);
            Assert.IsTrue(s.UnitEndings.Single(u => u.CharacterId == Gunner).IsMvp);
        }

        [Test]
        public void Ending_DuplicateChapter()
        {
            var c = CreateNewCampaign(2, 2);
            // Public lists may contain imported rows. The last row wins on disk and in the title.
            c.ChapterRecords.Add(Record(1, 10, 3, 4, 5, false));
            c.ChapterRecords.Add(Record(1, 4, 0, 1, 5, true));
            var before = BuildEndingSummary(c);
            var after = BuildEndingSummary(Load(Serialize(c)));
            Assert.AreEqual((1, 4, 100), (after.ChapterRecords.Count, after.TotalTurns, after.RankScore));
            Assert.AreEqual((1, 4, 100), (before.ChapterRecords.Count, before.TotalTurns, before.RankScore),
                "Saving and loading should not change the ending grade");
        }

        [Test]
        public void Ending_AggregatesSaturateAndPenaltiesStayWide()
        {
            var c = CreateNewCampaign(5, 3);
            const int max = int.MaxValue;
            c.UpsertChapterRecord(Record(1, max - 1, max - 1, max - 1, max, true));
            c.UpsertChapterRecord(Record(5, 5, 2, 3, 5, true));
            c.UnitRecords[Hero] = new CampaignUnitRecord(Hero, max, max, max);
            c.UnitRecords[Ranger] = new CampaignUnitRecord(Ranger, 2, 2, 2);
            string data = Serialize(c);
            Assert.IsTrue(TryReadSummary(data, out var slot));
            Assert.AreEqual(max, slot.TotalTurns);
            var s = BuildEndingSummary(Load(data));
            Assert.AreEqual(max, s.TotalTurns);
            Assert.AreEqual(max, s.TotalRewinds);
            Assert.AreEqual(max, s.TotalDefeatedEnemies);
            Assert.AreEqual(max, s.TotalRetreats);
            Assert.AreEqual(0, s.RankScore);
            Assert.AreEqual(CampaignRank.C, s.Rank);
            StringAssert.Contains("10737418235", s.RankSummary);
            StringAssert.Contains("4294967294", s.RankSummary);
        }

        [TestCase(3, 5, 0, 4, 1, 1, Ranger)]
        [TestCase(4, 2, 0, 4, 3, 2, Ranger)]
        [TestCase(4, 3, 2, 4, 3, 1, Ranger)]
        [TestCase(4, 3, 1, 4, 3, 1, Hero)]
        [TestCase(0, 1, 0, 0, 5, 3, Ranger)]
        [TestCase(0, 3, 1, 0, 3, 0, Ranger)]
        [TestCase(0, 1, 0, 0, 1, 0, Hero)]
        [TestCase(99, 0, 0, 0, 1, 0, Ranger)]
        [TestCase(0, 0, 0, 0, 0, 0, 0)]
        public void Mvp_DeterministicInEitherInsertionOrder(int killsA, int battlesA, int retreatsA,
            int killsB, int battlesB, int retreatsB, int winner)
        {
            var pair = new[]
            {
                new CampaignUnitRecord(Hero, battlesA, killsA, retreatsA),
                new CampaignUnitRecord(Ranger, battlesB, killsB, retreatsB)
            };
            var c = CreateNewCampaign();
            for (int order = 0; order < 2; order++)
            {
                c.UnitRecords.Clear();
                foreach (var r in pair) c.UnitRecords.Add(r.CharacterId, r);
                var s = BuildEndingSummary(c);
                Assert.AreEqual(winner, s.MvpCharacterId);
                var marked = s.UnitEndings.Where(u => u.IsMvp).ToArray();
                Assert.AreEqual(winner == 0 ? 0 : 1, marked.Length);
                if (winner != 0)
                {
                    var mvp = marked.Single();
                    Assert.AreEqual(winner, mvp.CharacterId);
                    var record = c.UnitRecords[winner];
                    Assert.AreEqual(record.BattlesDeployed, mvp.BattlesDeployed);
                    Assert.AreEqual(record.TotalKills, mvp.TotalKills);
                    Assert.AreEqual(record.TotalRetreats, mvp.TotalRetreats);
                    StringAssert.Contains(record.TotalKills > 0 ? "功簿之首" : "全军首功", mvp.EpilogueText);
                }
                Array.Reverse(pair);
            }
        }

        [Test]
        public void Ending_TrulyEmptyRosterHasNoWinner()
        {
            var s = BuildEndingSummary(new CampaignProgressState(1, 8, 1));
            Assert.AreEqual(0, s.MvpCharacterId);
            Assert.IsEmpty(s.UnitEndings);
            Assert.AreEqual(0, s.RankScore);
        }

        [Test]
        public void Ending_OrphanRecord()
        {
            var c = CreateNewCampaign();
            c.UpsertChapterRecord(Record(1, 4, 0, 1, 5, true));
            c.AccumulateUnitRecord(Mage, 1, false);
            // No serializer involved. An orphan has no epilogue and cannot receive the MVP badge.
            c.UnitRecords[999999] = new CampaignUnitRecord(999999, 1, 9, 1);
            var s = BuildEndingSummary(c);
            Assert.AreEqual((Mage, 1, 0, 100),
                (s.MvpCharacterId, s.UnitEndings.Count(u => u.IsMvp), s.TotalRetreats, s.RankScore));
        }

        [Test]
        public void Epilogues_DistinctForAllFiveIncludingUndeployedAndReclassed()
        {
            var c = CreateNewCampaign();
            c.AccumulateUnitRecord(Mage, 2, true);
            var data = JSON.Parse(Serialize(c));
            var hero = data["characters"].Children.Single(u => u["characterId"].AsInt == Hero);
            int otherClass = c.RosterState.Characters[Ranger].CurrentClassId;
            hero["currentClassId"] = otherClass;
            hero["level"] = 17;
            var s = BuildEndingSummary(Load(data.ToString()));
            CollectionAssert.AreEqual(Allies, s.UnitEndings.Select(u => u.CharacterId));
            CollectionAssert.AreEqual(new[] { "边境的旗手", "林间的引路人", "星塔的守灯人", "巧手匠师", "铁桥的守望者" },
                s.UnitEndings.Select(u => u.EpilogueTitle));
            Assert.AreEqual(5, s.UnitEndings.Select(u => u.EpilogueText).Distinct().Count());
            foreach (var entry in s.UnitEndings)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.EpilogueTitle));
                Assert.IsFalse(string.IsNullOrWhiteSpace(entry.EpilogueText));
                Assert.AreEqual(Config.Character.Get(entry.CharacterId).Name, entry.CharacterName);
                Assert.AreEqual(entry.CharacterId == Mage, entry.IsMvp);
            }
            var leader = s.UnitEndings.Single(u => u.CharacterId == Hero);
            Assert.AreEqual(Config.Class.Get(otherClass).Name, leader.FinalClassName);
            Assert.AreEqual(17, leader.FinalLevel);
            Assert.AreEqual(0, leader.BattlesDeployed);
        }

        [TestCase(-1)]
        [TestCase(0)]
        [TestCase(999999)]
        public void Epilogues_UnknownClassInOldSaveKeepsCharacterAndStory(int job)
        {
            var c = Load("{\"saveVersion\":1,\"currentStageId\":3,\"characters\":[{\"characterId\":1001," +
                "\"level\":9,\"currentClassId\":" + job + "}]}");
            var entry = BuildEndingSummary(c).UnitEndings.Single(u => u.CharacterId == Hero);
            Assert.AreEqual(9, entry.FinalLevel);
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.FinalClassName));
            Assert.AreEqual("边境的旗手", entry.EpilogueTitle);
            Assert.IsFalse(string.IsNullOrWhiteSpace(entry.EpilogueText));
        }

        [TestCase(1, 0, false)]
        [TestCase(2, 8765, true)]
        [TestCase(3, int.MaxValue, true)]
        public void Save_RoundTripAndTitleSummaryAgree(int difficulty, int gold, bool cleared)
        {
            const string label = "边境 \"终章\" · #3\n存档";
            var c = CreateNewCampaign(5, difficulty);
            c.Gold = gold;
            c.CampaignXpCap = 26;
            c.IsCampaignCleared = cleared;
            c.CompletedStageIds.AddRange(Enumerable.Range(1, cleared ? 5 : 4));
            if (cleared) c.UpsertChapterRecord(Record(5, 12, 2, 5, 8, false));
            c.UpsertChapterRecord(Record(2, 7, 0, 8, 8, true));
            c.UpsertChapterRecord(Record(4, 6, 3, 2, 8, false));
            c.AccumulateUnitRecord(Guard, 1, true);
            c.AccumulateUnitRecord(Ranger, 7, false);
            c.AccumulateUnitRecord(Ranger, 1, true);
            c.UnlockedCardIds.Add(2051);
            c.ShopPurchasedCounts.Add("armory:1010", 1);
            string data = Serialize(c, label);
            Assert.IsTrue(TryReadSummary(data, out var slot));
            Assert.IsTrue(Deserialize(data, out var loaded, out var restored));
            Assert.AreEqual(slot, restored);
            Assert.AreEqual(CurrentSaveVersion, slot.SaveVersion);
            Assert.AreEqual(5, slot.StageId);
            Assert.AreEqual(Config.Stage.Get(5).Name, slot.StageName);
            Assert.AreEqual(label, slot.Label);
            Assert.AreEqual(26, slot.CampaignXpCap);
            Assert.AreEqual(difficulty, slot.DifficultyId);
            Assert.AreEqual(DifficultyNames[difficulty - 1], slot.DifficultyName);
            Assert.AreEqual(gold, slot.Gold);
            Assert.AreEqual(cleared, slot.IsCampaignCleared);
            Assert.AreEqual(cleared ? 5 : 4, slot.CompletedChapterCount);
            Assert.AreEqual(slot.CompletedChapterCount, slot.CompletedCount);
            Assert.AreEqual(cleared ? 25 : 13, slot.TotalTurns);
            Assert.IsTrue(DateTime.TryParseExact(slot.SavedAtUtc, "O", CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var savedAt));
            Assert.AreEqual(DateTimeKind.Utc, savedAt.Kind);
            Assert.AreEqual(1, FindLatestSlotIndex(new[] { default, slot }));
            Assert.AreEqual(gold, loaded.Gold);
            Assert.AreEqual(cleared, loaded.IsCampaignCleared);
            Assert.AreEqual(difficulty, loaded.DifficultyId);
            CollectionAssert.AreEquivalent(c.ChapterRecords, loaded.ChapterRecords);
            CollectionAssert.AreEquivalent(c.UnitRecords, loaded.UnitRecords);
            CollectionAssert.AreEqual(c.CompletedStageIds, loaded.CompletedStageIds);
            CollectionAssert.AreEqual(c.UnlockedCardIds, loaded.UnlockedCardIds);
            CollectionAssert.AreEquivalent(c.ShopPurchasedCounts, loaded.ShopPurchasedCounts);
            var ending = BuildEndingSummary(loaded);
            Assert.AreEqual(slot.TotalTurns, ending.TotalTurns);
            Assert.AreEqual(slot.CompletedChapterCount, ending.ClearedChapterCount);
            Assert.AreEqual(slot.DifficultyName, ending.DifficultyName);
            Assert.AreEqual(slot.Gold, ending.FinalGold);
            Assert.AreEqual(Ranger, ending.MvpCharacterId);
            loaded.AccumulateUnitRecord(Guard, 99, true);
            CheckUnit(c, Guard, 1, 1, 1);
        }

        // A pre-T4 fixture, independent of the current writer. It contains no economy, shop,
        // campaign unlocks, clear flag, performance rows or per-copy convoy charges.
        private const string OldSave = @"{
            ""saveVersion"":1, ""label"":""旧战役"", ""savedAtUtc"":""2025-03-01 17:02:03"",
            ""currentStageId"":2, ""campaignXpCap"":11, ""difficultyId"":3,
            ""completedStageIds"":[1], ""selectedCommanderId"":1002,
            ""savedDeploymentStageId"":2, ""savedDeployedPositions"":[{""charId"":1002,""x"":1,""y"":3}],
            ""characters"":[{""characterId"":1001,""level"":7,""currentExp"":43,""currentClassId"":101,
                ""stats"":{""hp"":31,""patk"":12},""growthAcc"":{""hp"":39},""hasTrauma"":true,
                ""profs"":[1,2],""weapons"":[1001],""consumables"":[{""id"":1,""uses"":2}]}],
            ""convoy"":{""weapons"":[{""id"":1006,""qty"":2}],""items"":[{""id"":1,""qty"":4}]},
            ""deckPresets"":[{""commanderId"":1002,""cardIds"":[1001,2001]}]
        }";

        [Test]
        public void Legacy_PreT4ProgressSurvivesMigrationAndResave()
        {
            Assert.IsTrue(Deserialize(OldSave, out var c, out var summary));
            Assert.AreEqual(1, summary.CompletedChapterCount);
            Assert.AreEqual("疯狂", summary.DifficultyName);
            Assert.AreEqual(0, summary.TotalTurns);
            Assert.IsFalse(summary.IsCampaignCleared);
            Assert.AreEqual(0, FindLatestSlotIndex(new[] { summary }));
            foreach (var state in new[] { c, Load(Serialize(c)) })
            {
                Assert.AreEqual(2, state.CurrentStageId);
                Assert.AreEqual(3, state.DifficultyId);
                Assert.AreEqual(11, state.CampaignXpCap);
                Assert.AreEqual(Ranger, state.SelectedCommanderId);
                Assert.AreEqual(2, state.SavedDeploymentStageId);
                Assert.AreEqual(new GridCoord(1, 3), state.SavedDeployedPositions[Ranger]);
                Assert.AreEqual(2, state.RosterState.Convoy.GetWeaponCount(1006));
                Assert.AreEqual(4, state.RosterState.Convoy.GetItemCount(1));
                var hero = state.RosterState.Characters[Hero];
                Assert.AreEqual(7, hero.Level);
                Assert.AreEqual(43, hero.CurrentExp);
                Assert.AreEqual(31, hero.CurrentStats.Hp);
                Assert.AreEqual(39, hero.GrowthAccumulators.Hp);
                Assert.IsTrue(hero.HasTrauma);
                Assert.AreEqual(2, hero.Consumables.Single().RemainingUses);
                CollectionAssert.AreEqual(new[] { 1001, 2001 }, state.PresetStore.GetPreset(Ranger));
                CollectionAssert.AreEqual(new[] { 1 }, state.CompletedStageIds);
                Assert.IsEmpty(state.ChapterRecords);
                Assert.IsEmpty(state.UnitRecords);
                Assert.IsEmpty(state.UnlockedCardIds);
                Assert.IsEmpty(state.ShopPurchasedCounts);
                Assert.IsFalse(state.IsCampaignCleared);
                Assert.AreEqual(1, BuildEndingSummary(state).ClearedChapterCount);
                Assert.AreEqual(0, BuildEndingSummary(state).RankScore);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Legacy_FinalClear(bool finished)
        {
            // Both saves are on stage 5. Only a victory put 5 into the old completedStageIds.
            var data = JSON.Parse(OldSave);
            data["currentStageId"] = 5;
            data["completedStageIds"] = JSON.Parse(finished ? "[1,2,3,4,5]" : "[1,2,3,4]");
            data["gold"] = 4567;
            data["unlockedCardIds"] = JSON.Parse("[2051]");
            Assert.IsTrue(TryReadSummary(data.ToString(), out var slot));
            var c = Load(data.ToString());
            Assert.AreEqual(4567, c.Gold);
            CollectionAssert.AreEqual(new[] { 2051 }, c.UnlockedCardIds);
            Assert.AreEqual(finished ? 5 : 4, slot.CompletedChapterCount);
            Assert.AreEqual(slot.CompletedChapterCount, BuildEndingSummary(c).ClearedChapterCount);
            Assert.AreEqual((finished, finished, finished),
                (slot.IsCampaignCleared, c.IsCampaignCleared, Load(Serialize(c)).IsCampaignCleared),
                "Title, loaded state, resaved state");
            Assert.IsEmpty(c.ChapterRecords);
            Assert.IsEmpty(c.UnitRecords);
        }

        [Test]
        public void Save_DuplicateRowsDoNotInflateTurnsOrCareer()
        {
            const string json = @"{""saveVersion"":1,""currentStageId"":4,""difficultyId"":2,
              ""completedStageIds"":[1,2,2,0,-7],""characters"":[{""characterId"":1001,""currentClassId"":101}],
              ""chapterRecords"":[{""stageId"":3,""turns"":18},{""stageId"":1,""turns"":4},{""stageId"":3,""turns"":6}],
              ""unitRecords"":[{""characterId"":1001,""battlesDeployed"":2,""totalKills"":4},
                {""characterId"":1001,""battlesDeployed"":3,""totalKills"":9,""totalRetreats"":1}]}";
            Assert.IsTrue(TryReadSummary(json, out var slot));
            var c = Load(json);
            Assert.AreEqual(3, slot.CompletedChapterCount);
            Assert.AreEqual(10, slot.TotalTurns);
            Assert.AreEqual(2, c.ChapterRecords.Count);
            CheckUnit(c, Hero, 3, 9, 1);
            Assert.AreEqual(1, c.UnitRecords.Count);
            var s = BuildEndingSummary(c);
            Assert.AreEqual(3, s.ClearedChapterCount);
            Assert.AreEqual(10, s.TotalTurns);
            Assert.AreEqual(1, s.TotalRetreats);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \r\n")]
        [TestCase("{")]
        [TestCase("null")]
        [TestCase("not JSON")]
        [TestCase("[]")]
        [TestCase("{}")]
        [TestCase("{\"saveVersion\":0,\"currentStageId\":1}")]
        [TestCase("{\"saveVersion\":1,\"currentStageId\":-1}")]
        [TestCase("{\"saveVersion\":1,\"currentStageId\":1,\"label\":\"unfinished")]
        [TestCase("{\"saveVersion\":1,\"currentStageId\":1}}")]
        public void Save_UnreadableJsonFailsCleanly(string input)
        {
            Assert.IsFalse(TryReadSummary(input, out _));
            Assert.IsFalse(Deserialize(input, out var state, out _));
            Assert.IsNull(state);
        }

        [TestCase("truncated")]
        [TestCase("wrongCloser")]
        [TestCase("trailingGarbage")]
        public void Save_BrokenEnvelope(string damage)
        {
            string valid = Serialize(CreateNewCampaign(3, 2));
            string bad = damage == "trailingGarbage" ? valid + "corrupt" :
                valid.Substring(0, valid.Length - 1) + (damage == "wrongCloser" ? "]" : "");
            bool header = TryReadSummary(bad, out var slot);
            bool loaded = Deserialize(bad, out var state, out _);
            Assert.AreEqual((false, false, true, -1), (header, loaded, state == null,
                FindLatestSlotIndex(new[] { header ? slot : default })), "Summary, loaded, null state, continue slot");
        }

        private static SaveSlotSummary Slot(string time, int stage = 1, int version = 1) =>
            new SaveSlotSummary(version, stage, "Chapter", 8, 0, time, "Slot");

        [Test]
        public void Continue_NoCandidatesReturnsMinusOne()
        {
            Assert.AreEqual(-1, FindLatestSlotIndex(Array.Empty<SaveSlotSummary>()));
            const string utc = "2026-11-18T22:00:00Z";
            Assert.AreEqual(-1, FindLatestSlotIndex(new[] {
                default, Slot(null), Slot("bad"), Slot(utc, version: 0), Slot(utc, version: -1),
                Slot(utc, stage: 0), Slot(utc, stage: -1)
            }));
        }

        [TestCase("2026-01-01T00:05:00+14:00", "2025-12-31T10:05:01Z")]
        [TestCase("2026-01-01T00:00:00Z", "2025-12-31T16:30:01-07:30")]
        [TestCase("2026-03-01T00:01:00+05:45", "2026-02-28T18:16:00.0000001Z")]
        [TestCase("2026-01-02T02:00:00.1234567Z", "2026-01-01T21:00:00.1234568-05:00")]
        [TestCase("2024-02-29 23:59:59", "2024-03-01T00:00:00Z")]
        [TestCase("2026-07-11T07:59:59.9999999+08:00", "2026-07-11 00:00:00")]
        [TestCase("2026-06-30T19:00:00Z", "2026-07-01T00:30:01+0530")]
        public void Continue_NewestInstantWinsInEitherOrder(string older, string newer)
        {
            var first = Slot(older, 5);
            var last = Slot(newer);
            Assert.AreEqual(3, FindLatestSlotIndex(new[] { first, default, Slot("n/a"), last }));
            Assert.AreEqual(0, FindLatestSlotIndex(new[] { last, first }));
            Assert.AreEqual(0, FindLatestSlotIndex(new[] { first }));
        }

        [TestCase("2026-12-31T23:59:59.1250000Z", "2027-01-01T05:29:59.125+05:30")]
        [TestCase("2026-12-31 16:00:00", "2027-01-01T00:00:00+08:00")]
        [TestCase("2026-12-30T19:00:00-05:00", "2026-12-31T00:00:00.0000000Z")]
        [TestCase("2026-01-01T00:00:00Z", "2026-01-01T00:00:00Z")]
        public void Continue_EqualInstantsFavorLowerIndex(string a, string b)
        {
            Assert.AreEqual(1, FindLatestSlotIndex(new[] { default, Slot(a), Slot(b, 5), Slot(a, 3) }));
            Assert.AreEqual(0, FindLatestSlotIndex(new[] { Slot(b), default, Slot(a, 5) }));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not a date")]
        [TestCase("2099-02-29T00:00:00Z")]
        [TestCase("2099-10-01T25:01:59Z")]
        [TestCase("2099-10-01T23:60:59Z")]
        [TestCase("2099-10-01T12:00:00+15:00")]
        [TestCase("2099-01-01T00:00:00+02:67")]
        [TestCase("2099-01-01T00:00:00Zjunk")]
        [TestCase("2099-01-01")]
        [TestCase("2099/01/01 00:00:00")]
        [TestCase("9999-12-31T23:59:59-01:00")]
        [TestCase("2099-01-01T00:00:00.Z")]
        [TestCase("2099-01-01T00:00:00.+08:00")]
        [TestCase("2099-01-01T00:00:00+8:00")]
        public void Continue_BadTimestamp(string bad)
        {
            var invalid = Slot(bad, 5);
            var valid = Slot("2026-12-30T08:15:00.12Z");
            Assert.AreEqual(1, FindLatestSlotIndex(new[] { invalid, valid, invalid }));
            Assert.AreEqual(-1, FindLatestSlotIndex(new[] { default, invalid }));
        }

        [Test]
        public void Continue_MinimumRepresentableInstantIsValid()
        {
            Assert.AreEqual(1, FindLatestSlotIndex(new[] { default, Slot("0001-01-01T00:00:00Z") }));
        }

        [Test]
        public void Continue_TruncatedBody()
        {
            const string truncated = @"{""saveVersion"":1,""savedAtUtc"":""2026-11-03T12:00:00Z"",
                ""currentStageId"":5,""difficultyId"":3,""campaignXpCap"":20,""isCampaignCleared"":true,
                ""completedStageIds"":[1,2,3,4,5],""convoy"":";
            Assert.IsTrue(TryReadSummary(OldSave, out var old));
            // Simulate the title screen's header scan and full-load fallback in memory.
            var slots = new[] { old, default, default };
            if (TryReadSummary(truncated, out var latest)) slots[2] = latest;
            int selected = FindLatestSlotIndex(slots);
            if (selected == 2 && !Deserialize(truncated, out _, out _))
            {
                slots[2] = default;
                selected = FindLatestSlotIndex(slots);
            }
            Assert.AreEqual(0, selected, "Continue selected a save with the entire roster and convoy missing");
        }

        // Corrupt records may be rejected or sanitized. A successful load must keep the
        // title summary and playable state consistent, including after a second save.
        private static JSONNode SaveWithRecords()
        {
            var c = CreateNewCampaign(2, 2);
            c.CompletedStageIds.Add(1);
            c.UpsertChapterRecord(Record(1, 4, 0, 1, 5, true));
            c.AccumulateUnitRecord(Hero, 1, false);
            return JSON.Parse(Serialize(c));
        }

        private static bool TryRestore(JSONNode data, out CampaignProgressState c, out SaveSlotSummary slot)
        {
            string json = data.ToString();
            bool readable = TryReadSummary(json, out slot);
            if (!Deserialize(json, out c, out var loaded))
            {
                Assert.IsNull(c);
                return false;
            }
            Assert.IsTrue(readable);
            Assert.AreEqual(slot, loaded);
            var ending = BuildEndingSummary(c);
            Assert.AreEqual(slot.TotalTurns, ending.TotalTurns);
            Assert.AreEqual(slot.CompletedChapterCount, ending.ClearedChapterCount);
            var resaved = BuildEndingSummary(Load(Serialize(c)));
            Assert.AreEqual(ending.RankScore, resaved.RankScore);
            Assert.AreEqual(ending.MvpCharacterId, resaved.MvpCharacterId);
            return true;
        }

        [TestCase("chapterRecords", "null")]
        [TestCase("chapterRecords", "{}")]
        [TestCase("chapterRecords", "[null,3,false]")]
        [TestCase("chapterRecords", "[[],{}]")]
        [TestCase("unitRecords", "\"oops\"")]
        [TestCase("unitRecords", "[42,null]")]
        [TestCase("unitRecords", "[{},[]]")]
        public void Save_NonRowsNeverCrashOrInventProgress(string field, string bad)
        {
            var data = SaveWithRecords();
            data[field] = JSON.Parse(bad);
            if (!TryRestore(data, out var c, out var slot)) return;
            Assert.AreEqual(1, slot.CompletedChapterCount);
            Assert.AreEqual(2, c.CurrentStageId);
            Assert.IsFalse(c.IsCampaignCleared);
            if (field == "chapterRecords") Assert.IsEmpty(c.ChapterRecords);
            else Assert.IsEmpty(c.UnitRecords);
        }

        [Test]
        public void Save_NegativeCountersAndNonPositiveIdsCannotCorruptTotals()
        {
            var data = SaveWithRecords();
            data["chapterRecords"] = JSON.Parse(@"[
                {""stageId"":-9,""turns"":80},{""stageId"":0,""turns"":77},
                {""stageId"":1,""turns"":-2147483648,""rewinds"":-1,""defeatedEnemies"":-3,""totalEnemies"":-9}]");
            data["unitRecords"] = JSON.Parse(@"[
                {""characterId"":-1,""battlesDeployed"":4,""totalKills"":42},{""characterId"":0,""totalRetreats"":5},
                {""characterId"":1001,""battlesDeployed"":-5,""totalKills"":-6,""totalRetreats"":-9}]");
            if (!TryRestore(data, out var c, out var slot)) return;
            Assert.AreEqual(1, slot.CompletedChapterCount);
            Assert.AreEqual(0, slot.TotalTurns);
            Assert.IsFalse(c.ChapterRecords.Any(r => r.StageId <= 0));
            Assert.IsFalse(c.UnitRecords.Keys.Any(i => i <= 0));
            foreach (var row in c.ChapterRecords)
                Assert.AreEqual((0, 0, 0, 0), (row.Turns, row.Rewinds, row.DefeatedEnemies, row.TotalEnemies));
            foreach (var row in c.UnitRecords.Values)
                Assert.AreEqual((0, 0, 0), (row.BattlesDeployed, row.TotalKills, row.TotalRetreats));
            var s = BuildEndingSummary(c);
            Assert.AreEqual(0, s.MvpCharacterId);
            Assert.AreEqual(0, s.TotalRetreats);
            Assert.AreEqual(0, s.TotalRewinds);
        }

        [TestCase(999999)]
        [TestCase(2001)] // Enemy profile exists, but cannot be a deployed member of this roster.
        public void Save_GhostMvp(int id)
        {
            var data = SaveWithRecords();
            data["unitRecords"].Add(new JSONObject {
                ["characterId"] = id, ["battlesDeployed"] = 1, ["totalKills"] = 99, ["totalRetreats"] = 1
            });
            if (!TryRestore(data, out var c, out _)) return;
            var s = BuildEndingSummary(c);
            Assert.AreEqual((Hero, 1, 0, 100),
                (s.MvpCharacterId, s.UnitEndings.Count(u => u.IsMvp), s.TotalRetreats, s.RankScore),
                "A unit outside the roster took the MVP or affected rank");
            Assert.IsFalse(c.UnitRecords.ContainsKey(id));
        }

        [TestCase("chapterRecords")]
        [TestCase("completedStageIds")]
        public void Save_GhostChapter(string source)
        {
            var data = SaveWithRecords();
            if (source == "chapterRecords")
                data[source].Add(new JSONObject { ["stageId"] = 999999, ["turns"] = 100, ["rewinds"] = 9 });
            else data[source].Add(999999);
            if (!TryRestore(data, out var c, out var slot)) return;
            var s = BuildEndingSummary(c);
            Assert.AreEqual((1, 4, 100), (slot.CompletedChapterCount, slot.TotalTurns, s.RankScore));
            Assert.IsFalse(c.CompletedStageIds.Contains(999999));
            Assert.IsFalse(c.ChapterRecords.Any(r => r.StageId == 999999));
        }

        [TestCase("chapterRecords")]
        [TestCase("unitRecords")]
        public void Save_FractionalId(string source)
        {
            var data = SaveWithRecords();
            if (source == "chapterRecords")
                data[source].Add(new JSONObject { ["stageId"] = 1.9, ["turns"] = 300 });
            else data[source].Add(new JSONObject {
                ["characterId"] = 1001.9, ["battlesDeployed"] = 1, ["totalKills"] = 300
            });
            if (!TryRestore(data, out var c, out var slot)) return;
            Assert.AreEqual(4, slot.TotalTurns, "A fractional stage ID overwrote chapter 1");
            CheckUnit(c, Hero, 1, 1, 0);
        }

        [TestCase("isCampaignCleared")]
        [TestCase("bonusObjectiveAchieved")]
        public void Save_ZeroIsNotTrue(string field)
        {
            var data = SaveWithRecords();
            if (field == "isCampaignCleared") data[field] = 0;
            else data["chapterRecords"][0][field] = 0;
            if (!TryRestore(data, out var c, out var slot)) return;
            Assert.IsFalse(slot.IsCampaignCleared);
            Assert.IsFalse(c.IsCampaignCleared);
            if (field == "bonusObjectiveAchieved")
                Assert.AreEqual(0, BuildEndingSummary(c).BonusObjectivesAchieved);
        }

        [Test]
        public void Save_ImpossibleKills()
        {
            var data = SaveWithRecords();
            data["chapterRecords"][0]["defeatedEnemies"] = 6;
            if (!TryRestore(data, out var c, out _)) return;
            Assert.IsTrue(c.ChapterRecords.All(r => r.DefeatedEnemies <= r.TotalEnemies),
                "The chapter shows more kills than enemies");
            Assert.LessOrEqual(BuildEndingSummary(c).TotalDefeatedEnemies, 5);
        }

        [Test]
        public void Save_UndeployedRetreat()
        {
            var data = SaveWithRecords();
            data["unitRecords"].Add(new JSONObject {
                ["characterId"] = Mage, ["battlesDeployed"] = 0, ["totalRetreats"] = 1
            });
            if (!TryRestore(data, out var c, out _)) return;
            var s = BuildEndingSummary(c);
            Assert.AreEqual((0, 100), (s.TotalRetreats, s.RankScore), "Undeployed unit incurred a retreat penalty");
            Assert.IsTrue(c.UnitRecords.Values.All(u => u.TotalRetreats <= u.BattlesDeployed));
        }

        [TestCase(-1L)]
        [TestCase(2147483648L)]
        public void Save_InvalidGold(long gold)
        {
            var data = SaveWithRecords();
            data["gold"] = (double)gold;
            if (!TryRestore(data, out var c, out var slot)) return;
            Assert.GreaterOrEqual(slot.Gold, 0, "Invalid balance in title summary");
            Assert.AreEqual(slot.Gold, c.Gold);
            Assert.AreEqual(slot.Gold, BuildEndingSummary(c).FinalGold);
        }

        [Test]
        public void Save_UnknownDifficulty()
        {
            var data = SaveWithRecords();
            data["difficultyId"] = 99;
            if (!TryRestore(data, out var c, out var slot)) return;
            Assert.AreEqual(slot.DifficultyId, c.DifficultyId);
            var prep = OpenPrep(c);
            Assert.DoesNotThrow(() => prep.BuildPreviewBattleContext(ChapterMap(prep.Stage), 7),
                "A successful Core load must yield a usable difficulty");
        }
    }
}
