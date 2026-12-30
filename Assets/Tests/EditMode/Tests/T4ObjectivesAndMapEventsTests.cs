using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FE.Core;
using FE.Core.Config;
using Luban.SimpleJSON;
using NUnit.Framework;
using Bonus = FE.Core.Config.StageBonusObjectiveTypeCfg;
using Dialogue = FE.Core.Config.StageDialogueTriggerCfg;
using Goal = FE.Core.Config.StageObjectiveTypeCfg;
using Mode = FE.Core.Config.StageEscapeModeCfg;
using PointKind = FE.Core.Config.StageInteractableKindCfg;
using Reward = FE.Core.Config.StageRewardKindCfg;
using Stop = FE.Core.Config.StageReinforcementStopCfg;
using Trigger = FE.Core.Config.StageReinforcementTriggerCfg;

namespace FE.Tests
{
    public sealed class T4ObjectivesAndMapEventsTests
    {
        private string stageTemplate;
        private BattleContext battle;
        private BattleCommandProcessor commands;
        private BattleMapEventState Events => battle.MapEvents;
        private BattleLootLedger Loot => Events.Loot;
        private BattleCardController Cards => battle.Cards;
        private BonusObjectiveResult LiveBonus =>
            BonusObjectiveEvaluator.Evaluate(battle, battle.Stage, commands.RewindCount);

        [OneTimeSetUp]
        public void LoadTables()
        {
            var loaded = new HashSet<string>();
            Config.LoadAll(name =>
            {
                loaded.Add(name);
                string json = File.ReadAllText(Path.Combine("Assets", "Resources", "ConfigData", name + ".json"));
                if (name == "tbstage")
                    stageTemplate = JSON.Parse(json).Children.Single(row => row["id"].AsInt == 1).ToString();
                return json;
            });
            Assert.AreEqual(12, loaded.Count);
        }

        [OneTimeTearDown]
        public void ReleaseTables() => Config.Clear();

        private static GridCoord At(int x, int y = 0) => new GridCoord(x, y);

        // Fresh Luban beans per scenario. Never mutate a shared table row.
        private StageConfig Stage(Goal goal = Goal.Seize, int turns = 3, int limit = 0,
            Mode mode = Mode.AllUnitsAnyOrder, Bonus bonus = Bonus.NoAlliedRetreat, int bonusTurns = 1)
        {
            JSONNode row = JSON.Parse(stageTemplate);
            row["objectiveType"] = (int)goal;
            row["objectiveParam"] = turns;
            row["turnLimit"] = limit;
            row["escapeRuleMode"] = (int)mode;
            row["bonusObjectiveType"] = (int)bonus;
            row["bonusObjectiveParam"] = bonusTurns;
            row["bonusObjectiveDesc"] = "";
            row["rewardWeaponIds"] = new JSONArray();
            row["rewardItemIds"] = new JSONArray();
            row["interactables"] = new JSONArray();
            row["reinforcements"] = new JSONArray();
            row["dialogues"] = new JSONArray();
            var stage = new StageConfig(row);
            var tile = new GridCoordCfg(new JSONObject { ["x"] = 2, ["y"] = 0 });
            if (goal == Goal.Seize) stage.SeizeGrids.Add(tile);
            if (goal == Goal.Defend) stage.DefendGrids.Add(tile);
            if (goal == Goal.Escape) stage.EscapeGrids.Add(tile);
            return stage;
        }

        private static void AddDialogue(StageConfig stage, int id, Dialogue kind, int param = 0, int zoneX = 2)
        {
            stage.Dialogues.Add(new StageDialogueConfig(new JSONObject
            {
                ["stageId"] = stage.Id, ["eventId"] = id, ["triggerKind"] = (int)kind, ["triggerParam"] = param,
                ["zoneMinX"] = zoneX, ["zoneMaxX"] = zoneX, ["zoneMinY"] = 0, ["zoneMaxY"] = 0,
                ["lines"] = new JSONArray()
            }));
        }

        private static void Wave(StageConfig stage, int turn = 1, int x = 5, int y = 0,
            Trigger trigger = Trigger.OnTurn, Stop stop = Stop.None, int zoneX = 2, int wave = 1,
            int character = 2001, int group = 0, EnemyAiMovePolicy policy = EnemyAiMovePolicy.Aggressive,
            EnemyAiActionPolicy action = EnemyAiActionPolicy.Attack)
        {
            stage.Reinforcements.Add(new StageReinforcementConfig(new JSONObject
            {
                ["stageId"] = stage.Id, ["id"] = stage.Reinforcements.Count + 1, ["waveId"] = wave,
                ["triggerKind"] = (int)trigger, ["triggerTurn"] = trigger == Trigger.OnTurn ? turn : 0,
                ["zoneMinX"] = zoneX, ["zoneMaxX"] = zoneX, ["zoneMinY"] = 0, ["zoneMaxY"] = 0,
                ["stopCondition"] = (int)stop, ["dialogueEventId"] = 0, ["announceText"] = "Reinforcement",
                ["spawn"] = new JSONObject
                {
                    ["characterId"] = character, ["classId"] = 0, ["level"] = 1, ["x"] = x, ["y"] = y,
                    ["isBoss"] = false, ["aiActionPolicy"] = (int)action, ["aiMovePolicy"] = (int)policy,
                    ["aiGroupId"] = group, ["aiActivateTurn"] = 0, ["recoveryThresholdPercent"] = 0,
                    ["allowRetreatToHeal"] = false
                }
            }));
        }

        private static void Point(StageConfig stage, int x, Reward reward, int id = 0, int amount = 1,
            Reward second = Reward.None, int secondId = 0, int secondAmount = 1,
            PointKind kind = PointKind.Chest, bool unlock = true)
        {
            // The x coordinate doubles as the point ID on the small test maps.
            stage.Interactables.Add(new StageInteractableConfig(new JSONObject
            {
                ["stageId"] = stage.Id, ["id"] = x, ["kind"] = (int)kind, ["title"] = "Loot",
                ["x"] = x, ["y"] = 0, ["rewardKind"] = (int)reward, ["rewardId"] = id,
                ["rewardAmount"] = amount, ["secondaryRewardKind"] = (int)second,
                ["secondaryRewardId"] = secondId, ["secondaryRewardAmount"] = secondAmount,
                ["alsoUnlockCardInCampaign"] = unlock, ["dialogueEventId"] = 0
            }));
        }

        // Equal-speed swords, guaranteed hits, no triangle or passives in timing tests.
        private static BattleUnit Fighter(int id, int x, int y = 0, bool enemy = false,
            int attack = 8, int hp = 20, int move = 4, bool boss = false, EnemyAiProfile ai = null)
        {
            var sword = new WeaponProfile("Sword", WeaponCategory.Sword, DamageType.Physical, 0, 0, 0, 1, 1);
            return new BattleUnit(new UnitId(id), enemy ? Faction.Enemy : Faction.Player, "Unit " + id, 1,
                new UnitClassProfile("Soldier", WeaponCategory.Sword, move), sword,
                new UnitStats(hp, attack, 0, 0, 0, 100, 0), At(x, y), boss, isCommander: id == 1, aiProfile: ai);
        }

        private static BattleUnit Ally(int id, int x, int y = 0, int[] weapons = null, int[] items = null, int exp = 0)
            => LubanBattleFactory.CreateBattleUnit(new UnitId(id), Faction.Player,
                new LubanUnitDeployment(1000 + id, At(x, y), isCommander: id == 1,
                    weaponIdsOverride: weapons, itemIdsOverride: items, currentExp: exp));

        private void Start(StageConfig stage, params BattleUnit[] units)
            => StartOn(stage, new BattleMap(10, 4), null, units);

        private void StartOn(StageConfig stage, BattleMap map, BattleCardController cards, params BattleUnit[] units)
        {
            var roster = new BattleUnitController();
            foreach (var unit in units) Assert.AreSame(unit, roster.AddUnit(unit, map));
            battle = new BattleContext(map, roster, new SeededBattleRandom(7), new BattleTurnController(roster),
                cards: cards, stage: stage);
            commands = new BattleCommandProcessor(battle);
        }

        private BattleCommandResult Run(IBattleCommand command)
        {
            var result = commands.Execute(command);
            Assert.IsTrue(result.IsSuccess, command.GetType().Name + " " + result.ErrorMessage);
            return result;
        }

        private void Reject(IBattleCommand command)
        {
            int count = commands.History.Count;
            Assert.IsFalse(commands.Execute(command).IsSuccess, command.GetType().Name);
            Assert.AreEqual(count, commands.History.Count);
        }

        private void Ongoing()
        {
            Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
            Assert.IsFalse(BattleOutcomeQuery.TryEvaluate(battle, out _));
        }

        private void Ended(BattleCommandResult result, BattleOutcomeReason reason,
            BattleOutcomeType type = BattleOutcomeType.PlayerVictory)
        {
            Assert.AreEqual(BattlePhase.BattleEnded, battle.Turns.CurrentPhase);
            Assert.AreEqual(reason, result.BattleOutcome?.Reason);
            Assert.AreEqual(type, result.BattleOutcome?.OutcomeType);
            Assert.AreEqual(reason, battle.Turns.CurrentOutcome.Reason);
            Assert.AreEqual(type, battle.Turns.CurrentOutcome.OutcomeType);
        }

        private BattleCommandResult EndPhase() => Run(new EndPhaseCommand());

        private void NextTurn()
        {
            int turn = battle.Turns.TurnNumber;
            EndPhase();
            Assert.AreEqual(BattlePhase.EnemyPhase, battle.Turns.CurrentPhase);
            EndPhase();
            Assert.AreEqual(BattlePhase.PlayerPhase, battle.Turns.CurrentPhase);
            Assert.AreEqual(turn + 1, battle.Turns.TurnNumber);
        }

        private void Rewind(int index)
        {
            int used = commands.RewindCount;
            Assert.IsTrue(commands.TryRewindToBefore(index));
            Assert.AreEqual(used + 1, commands.RewindCount);
            Assert.AreEqual(index, commands.History.Count);
        }

        private BattleSettlementReport Settle(CampaignProgressState campaign, PrepSessionState prep) =>
            BattleSettlementService.ApplyVictorySettlement(campaign, prep, battle, commands.RewindCount);

        #region Primary objectives and turn boundaries

        [Test]
        public void Seize_OnlyCommanderMayCaptureAndStopWaves()
        {
            var stage = Stage();
            Wave(stage, turn: 3, stop: Stop.SeizePointCaptured);
            Wave(stage, trigger: Trigger.OnEnterZone, stop: Stop.SeizePointCaptured);
            AddDialogue(stage, 11, Dialogue.BattleStart);
            AddDialogue(stage, 12, Dialogue.SeizeVictory);
            var leader = Fighter(1, 0);
            var ally = Fighter(2, 2);
            Start(stage, leader, ally, Fighter(9, 6, enemy: true));
            Reject(new MoveAndSeizeCommand(ally.Id, ally.CurGrid));
            Reject(new MoveAndSeizeCommand(leader.Id, At(1)));
            Reject(new MoveAndSeizeCommand(leader.Id, At(2)));
            Assert.IsFalse(ally.HasActed || leader.HasActed);
            Assert.IsNull(Events.SeizedGrid);
            Run(new MoveAndWaitCommand(ally.Id, At(3)));
            var capture = new MoveAndSeizeCommand(leader.Id, new[] { At(0), At(1), At(2) });
            Ended(Run(capture), BattleOutcomeReason.Seized);
            Assert.AreEqual(At(2), leader.CurGrid);
            Assert.AreEqual(At(2), Events.SeizedGrid);
            Assert.IsTrue(Events.Reinforcements.All(r => r.Status == ReinforcementStatus.Cancelled));
            Assert.IsFalse(BattleReinforcementService.HasPendingWaves(battle));
            CollectionAssert.AreEqual(new[] { 11, 12 }, Events.DialogueLog.Select(d => d.EventId));
            Rewind(1);
            Ongoing();
            Assert.IsNull(Events.SeizedGrid);
            Assert.IsTrue(Events.Reinforcements.All(r => r.Status == ReinforcementStatus.Pending));
            CollectionAssert.AreEqual(new[] { 11 }, Events.TriggeredDialogueIds);
            Ended(Run(capture), BattleOutcomeReason.Seized);
            CollectionAssert.AreEqual(new[] { 11, 12 }, Events.DialogueLog.Select(d => d.EventId));
        }

        [Test]
        public void Seize_InvalidPathAndIntermediateTrapCannotCaptureOrFireDestinationZone()
        {
            var stage = Stage();
            Wave(stage, trigger: Trigger.OnEnterZone);
            var leader = Fighter(1, 0);
            Start(stage, leader);
            battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Enemy);
            Reject(new MoveAndSeizeCommand(leader.Id, new[] { At(0), At(2) }));
            Reject(new MoveAndSeizeCommand(leader.Id, new[] { At(1), At(2) }));
            var result = Run(new MoveAndSeizeCommand(leader.Id, At(2)));
            Assert.IsTrue(result.TrapTrigger.HasValue);
            Assert.AreEqual(At(1), leader.CurGrid);
            Assert.IsTrue(leader.HasActed && leader.IsRooted);
            Assert.IsNull(Events.SeizedGrid);
            Assert.AreEqual(ReinforcementStatus.Pending, Events.Reinforcements.Single().Status);
            Ongoing();
            Rewind(0);
            Assert.IsTrue(battle.Map.TryGetOverlay(At(1), out _));
            Assert.IsFalse(leader.IsRooted);
        }

        [TestCase(1)]
        [TestCase(3)]
        public void Defend_HoldThroughLastEnemyPhaseBeforeNextDot(int turns)
        {
            var leader = Fighter(1, 0);
            var foe = Fighter(9, 5, enemy: true);
            Start(Stage(Goal.Defend, turns, limit: turns, bonus: Bonus.ClearWithinTurns, bonusTurns: turns), leader, foe);
            for (int t = 1; t < turns; ++t) NextTurn();
            Ongoing();
            Assert.AreEqual(turns - 1, battle.Objective.GetProgress(battle).Completed);
            leader.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 100));
            EndPhase();
            Ongoing();
            Assert.AreEqual(turns, battle.Turns.TurnNumber);
            Assert.AreEqual(BattlePhase.EnemyPhase, battle.Turns.CurrentPhase);
            Run(new MoveAndWaitCommand(foe.Id, At(4)));
            Ongoing();
            Ended(EndPhase(), BattleOutcomeReason.DefenseHeld);
            Assert.AreEqual(turns + 1, battle.Turns.TurnNumber);
            Assert.AreEqual(20, leader.CurHP);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
            Assert.AreEqual(turns, LiveBonus.Completed);
        }

        [Test]
        public void Defend_SettlementCountsOnlyCompletedTurns()
        {
            var stage = Stage(Goal.Defend, turns: 2, bonus: Bonus.ClearWithinTurns, bonusTurns: 2);
            Start(stage, Ally(1, 0), Fighter(9, 8, enemy: true));
            NextTurn();
            EndPhase();
            Ended(EndPhase(), BattleOutcomeReason.DefenseHeld);
            var report = Settle(CampaignProgressState.CreateNewCampaign(), new PrepSessionState(stage));
            Assert.AreEqual(2, report.BonusObjective.Completed);
            Assert.AreEqual(2, report.TurnCount, "The boundary at the start of turn 3 did not consume a third turn.");
        }

        [TestCase(Trigger.OnTurn, false)]
        [TestCase(Trigger.OnEnterZone, false)]
        [TestCase(Trigger.OnEnterZone, true)]
        public void Defend_LastKillCannotSkipPendingOrTriggeredWave(Trigger trigger, bool entered)
        {
            var stage = Stage(Goal.Defend, turns: 5, bonus: Bonus.DefeatAllEnemies);
            Wave(stage, turn: 2, trigger: trigger, zoneX: 1);
            var leader = Fighter(1, 0, attack: 60);
            var foe = Fighter(9, 1, entered ? 1 : 0, enemy: true);
            Start(stage, leader, foe);
            Run(new MoveAndAttackCommand(leader.Id, foe.Id, At(entered ? 1 : 0)));
            Assert.IsTrue(foe.IsDead);
            Ongoing();
            Assert.IsTrue(BattleReinforcementService.HasPendingWaves(battle));
            Assert.AreEqual(entered ? ReinforcementStatus.Triggered : ReinforcementStatus.Pending,
                Events.Reinforcements.Single().Status);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            if (!entered)
            {
                NextTurn();
                Ongoing();
                if (trigger == Trigger.OnEnterZone) Run(new MoveAndWaitCommand(leader.Id, At(1)));
            }
            EndPhase();
            Ongoing();
            Assert.AreEqual(ReinforcementStatus.Spawned, Events.Reinforcements.Single().Status);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Defend_LastKillWinsWithNoRemainingWaves(bool cancelled)
        {
            var stage = Stage(Goal.Defend, bonus: Bonus.DefeatAllEnemies);
            if (cancelled)
            {
                Wave(stage, turn: 2, stop: Stop.BossDefeated);
                Wave(stage, trigger: Trigger.OnEnterZone, zoneX: 1, stop: Stop.BossDefeated);
            }
            AddDialogue(stage, 31, Dialogue.BossFirstCombat);
            AddDialogue(stage, 32, Dialogue.BossDefeated);
            var boss = Fighter(9, 1, 1, enemy: true, boss: true);
            var leader = Fighter(1, 0, attack: 60);
            Start(stage, leader, boss);
            Ended(Run(new MoveAndAttackCommand(leader.Id, boss.Id, At(1))), BattleOutcomeReason.DefenseHeld);
            Assert.IsTrue(boss.IsDead);
            Assert.AreEqual(1, battle.Turns.TurnNumber);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
            CollectionAssert.AreEqual(new[] { 31, 32 }, Events.DialogueLog.Select(d => d.EventId));
            Assert.IsFalse(BattleReinforcementService.HasPendingWaves(battle));
            Assert.IsTrue(Events.Reinforcements.All(r => r.Status == ReinforcementStatus.Cancelled));
            Rewind(0);
            Assert.IsTrue(boss.IsOnBoard);
            Assert.AreEqual(cancelled, BattleReinforcementService.HasPendingWaves(battle));
            Assert.IsEmpty(Events.DialogueLog);
        }

        [Test]
        public void Defend_BossDeathCancelsOnlyMatchingWaves()
        {
            var stage = Stage(Goal.Defend);
            Wave(stage, stop: Stop.BossDefeated);
            Wave(stage, wave: 2);
            var leader = Fighter(1, 0, attack: 60);
            var boss = Fighter(9, 1, enemy: true, boss: true);
            Start(stage, leader, boss);
            Run(new MoveAndAttackCommand(leader.Id, boss.Id, At(0)));
            Ongoing();
            EndPhase();
            CollectionAssert.AreEqual(new[] { ReinforcementStatus.Cancelled, ReinforcementStatus.Spawned },
                Events.Reinforcements.Select(r => r.Status));
            Ongoing();
        }

        [TestCase(2)]
        [TestCase(1)]
        public void Defend_MovingOntoOrThroughLineEndsBattleImmediately(int destination)
        {
            var foe = Fighter(9, 4, enemy: true);
            Start(Stage(Goal.Defend), Fighter(1, 0), foe);
            EndPhase();
            Ended(Run(new MoveAndWaitCommand(foe.Id, At(destination))), BattleOutcomeReason.DefensePointBreached,
                BattleOutcomeType.PlayerDefeat);
            Assert.AreEqual(At(2), foe.CurGrid);
            Assert.AreSame(foe, battle.Units.GetUnitByGrid(At(2)));
            Rewind(1);
            Assert.IsNull(Events.BreachedGrid);
            Assert.AreEqual(At(4), foe.CurGrid);
            Ongoing();
        }

        [Test]
        public void Defend_SurvivingAttackerDealsDamageThenBreaches()
        {
            var leader = Fighter(1, 1);
            var foe = Fighter(9, 4, enemy: true);
            Start(Stage(Goal.Defend), leader, foe);
            EndPhase();
            var hit = Run(new MoveAndAttackCommand(foe.Id, leader.Id, At(2)));
            Ended(hit, BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
            Assert.AreEqual(At(2), foe.CurGrid);
            Assert.IsTrue(hit.AttackResult.HasValue, "Missing combat on the final tile");
            Assert.AreEqual(12, leader.CurHP);
            Assert.AreEqual(12, foe.CurHP);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Defend_LethalCounterLeavesNoLivingIntruder(bool onLine)
        {
            int destination = onLine ? 2 : 3;
            var leader = Fighter(1, destination - 1, attack: 60);
            var foe = Fighter(9, 4, enemy: true);
            Start(Stage(Goal.Defend), leader, foe);
            EndPhase();
            var result = Run(new MoveAndAttackCommand(foe.Id, leader.Id, At(destination)));
            Assert.AreEqual(At(destination), foe.CurGrid);
            Ended(result, BattleOutcomeReason.DefenseHeld);
            Assert.IsTrue(result.AttackResult.Value.AttackerDefeated);
            Assert.IsTrue(foe.IsDead);
            Assert.IsNull(Events.BreachedGrid);
            Assert.IsFalse(battle.Units.IsOccupied(At(destination)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Defend_OnlyLivingOccupantAfterTurnStartDotCanBreach(bool lethal)
        {
            // Start directly on the point so the very first command processes the DoT.
            var foe = Fighter(9, 2, enemy: true);
            foe.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 100, canKill: lethal));
            Start(Stage(Goal.Defend), Fighter(1, 0), foe, Fighter(10, 8, enemy: true));
            var result = EndPhase();
            Assert.AreEqual(lethal, foe.IsDead);
            Assert.AreEqual(!lethal, battle.Units.IsOccupied(At(2)));
            if (lethal) Ongoing();
            else Ended(result, BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
        }

        [Test]
        public void Defend_BfsLandingOnLineStopsRestOfWaveAndCanRewind()
        {
            var stage = Stage(Goal.Defend);
            Wave(stage, x: 2, y: 1);
            Wave(stage, x: 8);
            Start(stage, Fighter(1, 0), Fighter(9, 2, 1, enemy: true));
            Ended(EndPhase(), BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
            Assert.AreEqual(At(2), Events.Reinforcements[0].SpawnGrid);
            Assert.IsTrue(battle.Units.GetUnitByGrid(At(2)).HasActed);
            Assert.IsNull(Events.Reinforcements[1].SpawnedUnitId);
            Rewind(0);
            Assert.IsNull(Events.BreachedGrid);
            Assert.IsFalse(battle.Units.IsOccupied(At(2)));
            Ongoing();
        }

        [Test]
        public void Defend_WaveScheduledAfterLastEnemyPhaseCannotBlockEarlyVictory()
        {
            var stage = Stage(Goal.Defend, turns: 2);
            Wave(stage, turn: 3);
            var leader = Fighter(1, 0, attack: 90);
            var enemy = Fighter(9, 1, enemy: true);
            Start(stage, leader, enemy);
            var result = Run(new MoveAndAttackCommand(leader.Id, enemy.Id, At(0)));
            Assert.IsTrue(enemy.IsDead);
            Ended(result, BattleOutcomeReason.DefenseHeld);
        }

        [TestCase(Trigger.OnTurn)]
        [TestCase(Trigger.OnEnterZone)]
        public void Rout_LastKillMustNotSkipAnIncomingWave(Trigger trigger)
        {
            var stage = Stage(Goal.Rout, bonus: Bonus.DefeatAllEnemies);
            Wave(stage, trigger: trigger, zoneX: 1, x: 3);
            var leader = Fighter(1, 0, attack: 90);
            var enemy = Fighter(9, 2, enemy: true);
            Start(stage, leader, enemy);
            Run(new MoveAndAttackCommand(leader.Id, enemy.Id, At(1)));
            Assert.IsTrue(enemy.IsDead && BattleReinforcementService.HasPendingWaves(battle));
            Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType,
                "Both the Rout HUD and DefeatAllEnemies still require the incoming wave.");
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            NextTurn();
            Assert.AreEqual(2, battle.Objective.GetProgress(battle).Required);
            Ended(Run(new MoveAndAttackCommand(leader.Id, Spawned().Id, At(2))), BattleOutcomeReason.AllEnemiesDefeated);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
        }

        [Test]
        public void Rout_CancelledWaveDoesNotPreventVictory()
        {
            var stage = Stage(Goal.Rout, bonus: Bonus.DefeatAllEnemies);
            Wave(stage, turn: 2, stop: Stop.BossDefeated);
            var leader = Fighter(1, 0, attack: 90);
            var boss = Fighter(9, 1, enemy: true, boss: true);
            Start(stage, leader, boss);
            Ended(Run(new MoveAndAttackCommand(leader.Id, boss.Id, At(0))), BattleOutcomeReason.AllEnemiesDefeated);
            Assert.AreEqual(ReinforcementStatus.Cancelled, Events.Reinforcements.Single().Status);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
        }

        [TestCase(Goal.Rout)]
        [TestCase(Goal.DefeatBoss)]
        [TestCase(Goal.Seize)]
        [TestCase(Goal.Escape)]
        [TestCase(Goal.Defend)]
        public void Limit_ExpiresOnlyAfterFinalEnemyPhase(Goal goal)
        {
            var leader = Fighter(1, 0);
            var foe = Fighter(9, 6, enemy: true, boss: true);
            Start(Stage(goal, turns: 4, limit: 2), leader, foe);
            NextTurn();
            Run(new MoveAndWaitCommand(leader.Id, At(1)));
            Ongoing();
            EndPhase();
            Ongoing();
            Run(new MoveAndWaitCommand(foe.Id, At(5)));
            Ongoing();
            Ended(EndPhase(), BattleOutcomeReason.TurnLimitExceeded, BattleOutcomeType.PlayerDefeat);
            Assert.AreEqual(3, battle.Turns.TurnNumber);
            Assert.AreEqual(20, leader.CurHP);
        }

        [TestCase(Goal.Rout, BattleOutcomeReason.AllEnemiesDefeated)]
        [TestCase(Goal.DefeatBoss, BattleOutcomeReason.BossDefeated)]
        [TestCase(Goal.Defend, BattleOutcomeReason.DefenseHeld)]
        public void Limit_CounterKillOnLastEnemyPhaseBeatsTimeout(Goal goal, BattleOutcomeReason reason)
        {
            var leader = Fighter(1, 0, attack: 60);
            var foe = Fighter(9, 1, 1, enemy: true, boss: true);
            Start(Stage(goal, limit: 2), leader, foe);
            NextTurn();
            EndPhase();
            Ongoing();
            var kill = Run(new MoveAndAttackCommand(foe.Id, leader.Id, At(1)));
            Assert.IsTrue(kill.AttackResult?.AttackerDefeated == true);
            Ended(kill, reason);
            Assert.AreEqual(2, battle.Turns.TurnNumber);
        }

        [Test]
        public void Limit_RewindTimeoutAndCaptureOnLastPlayerTurn()
        {
            var leader = Fighter(1, 0);
            Start(Stage(limit: 1), leader, Fighter(9, 7, enemy: true));
            EndPhase();
            Ended(EndPhase(), BattleOutcomeReason.TurnLimitExceeded, BattleOutcomeType.PlayerDefeat);
            Rewind(0);
            Ongoing();
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(2))), BattleOutcomeReason.Seized);
        }

        [TestCase(Goal.Rout)]
        [TestCase(Goal.Defend)]
        public void Limit_NoNextTurnDotBeforeTimeout(Goal goal)
        {
            var leader = Fighter(1, 0);
            Start(Stage(goal, turns: 3, limit: 1), leader, Fighter(9, 4, enemy: true));
            leader.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 100));
            EndPhase();
            Ended(EndPhase(), BattleOutcomeReason.TurnLimitExceeded, BattleOutcomeType.PlayerDefeat);
            Assert.IsFalse(leader.IsDead);
        }

        #endregion

        #region Enemy actions and escape

        private EnemyActionPlan NextPlan()
        {
            Assert.IsTrue(new EnemyPhaseCoordinator().TrySelectNextAction(battle, out var plan));
            return plan;
        }

        private BattleCommandResult ExecutePlan(EnemyActionPlan plan)
        {
            IBattleCommand command = plan.ActionType switch
            {
                EnemyActionType.Attack => new MoveAndAttackCommand(plan.UnitId, plan.TargetUnitId.Value,
                    plan.Destination, plan.EquipWeaponSlotIndex),
                EnemyActionType.HealAlly => new MoveAndHealAllyCommand(plan.UnitId, plan.TargetUnitId.Value,
                    plan.Destination),
                EnemyActionType.UseItem => new MoveAndUseItemCommand(plan.UnitId, plan.Destination, plan.ItemSlotIndex),
                _ => new MoveAndWaitCommand(plan.UnitId, plan.Destination)
            };
            return Run(command);
        }

        private BattleCommandResult Escape(BattleUnit unit) => Run(new MoveAndEscapeCommand(unit.Id, At(2)));

        [Test]
        public void EscapeA_CommanderFirstReleasesBothTilesAndNeverWakesGuard()
        {
            var leader = Fighter(1, 1);
            var ally = Fighter(2, 0);
            var guard = Fighter(9, 3, enemy: true, move: 0,
                ai: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn));
            Start(Stage(Goal.Escape), leader, ally, guard);
            leader.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 100));
            Escape(leader);
            Ongoing();
            Assert.AreEqual(1, battle.Objective.GetProgress(battle).Completed);
            Assert.AreEqual(2, battle.Objective.GetProgress(battle).Required);
            Assert.IsTrue(leader.IsEscaped && !leader.IsOnBoard && !leader.IsDead);
            Assert.IsFalse(battle.Turns.CanUnitAct(leader));
            Assert.IsFalse(commands.BeginUnitAction(leader.Id));
            Assert.IsFalse(battle.Units.IsOccupied(At(1)) || battle.Units.IsOccupied(At(2)));
            Assert.IsFalse(MovementQuery.TryCalculate(leader, battle.Map, battle.Units, out _));
            Assert.IsNull(AttackRangeQuery.TryCalculateAttackRangesByGrid(leader, battle.Map, At(2)));
            Assert.IsEmpty(AttackTargetQuery.TryCalculateCanAttackTargets(battle, guard, guard.CurGrid));
            Assert.IsFalse(CombatForecastQuery.TryCalculate(battle, guard, leader, At(3), out _));
            Assert.IsTrue(MovementQuery.TryCalculate(ally, battle.Map, battle.Units, out var range));
            Assert.IsTrue(range.CanStopAt(At(1)) && range.CanStopAt(At(2)));
            Run(new MoveAndWaitCommand(ally.Id, At(1)));
            EndPhase();
            Assert.IsFalse(guard.IsAiAggroActivated);
            Assert.AreEqual(EnemyActionType.Wait, NextPlan().ActionType);
            Reject(new MoveAndAttackCommand(guard.Id, leader.Id, guard.CurGrid));
            ExecutePlan(NextPlan());
            EndPhase();
            Assert.AreEqual(20, leader.CurHP);
            Assert.IsFalse(leader.CanAct);
            Ended(Escape(ally), BattleOutcomeReason.Escaped);
            Assert.IsTrue(ally.IsEscaped);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
            Rewind(commands.History.Count - 1);
            Assert.IsTrue(leader.IsEscaped && ally.CanAct);
            Assert.AreSame(ally, battle.Units.GetUnitByGrid(At(1)));
            Assert.IsNull(battle.Units.GetUnitByGrid(At(2)));
        }

        [Test]
        public void EscapeA_SameGridReoccupiedUsesOnlyNewOccupantEvenAfterRestore()
        {
            var leader = Fighter(1, 1);
            var ally = Fighter(2, 0);
            var enemy = Fighter(9, 3, enemy: true);
            Start(Stage(Goal.Escape), leader, ally, enemy);
            Escape(leader);
            Run(new MoveAndWaitCommand(ally.Id, At(2)));
            EndPhase();
            Rewind(2);
            Assert.IsTrue(leader.IsEscaped);
            Assert.AreSame(ally, battle.Units.GetUnitByGrid(leader.CurGrid));
            CollectionAssert.AreEqual(new[] { ally }, AttackTargetQuery.TryCalculateCanAttackTargets(battle, enemy, At(3)));
            EndPhase();
            var plan = NextPlan();
            Assert.AreEqual(EnemyActionType.Attack, plan.ActionType);
            Assert.AreEqual(ally.Id, plan.TargetUnitId);
            ExecutePlan(plan);
            Assert.Less(ally.CurHP, 20);
            Assert.AreEqual(20, leader.CurHP);
            EndPhase();
            Ended(Escape(ally), BattleOutcomeReason.Escaped);
        }

        [Test]
        public void EscapeA_EnemyCanMoveThroughExitAndOccupyIt()
        {
            var leader = Fighter(1, 1);
            var ally = Fighter(2, 0);
            var enemy = Fighter(9, 4, enemy: true);
            Start(Stage(Goal.Escape), leader, ally, enemy);
            Escape(leader);
            EndPhase();
            Assert.IsTrue(MovementQuery.TryCalculate(enemy, battle.Map, battle.Units, out var range));
            Assert.IsTrue(range.CanStopAt(At(2)) && range.CanStopAt(At(1)));
            Assert.AreEqual(ally.Id, NextPlan().TargetUnitId);
            Run(new MoveAndWaitCommand(enemy.Id, At(2)));
            Assert.AreSame(enemy, battle.Units.GetUnitByGrid(At(2)));
            EndPhase();
            Reject(new MoveAndEscapeCommand(ally.Id, At(2)));
            Ongoing();
        }

        [Test]
        public void EscapeA_LastFieldAllyDiesOnlySurvivorAlreadySafe()
        {
            var stage = Stage(Goal.Escape);
            var leader = Ally(1, 1);
            var ally = Ally(2, 4);
            var enemy = Fighter(9, 5, enemy: true, attack: 100);
            Start(stage, leader, ally, enemy);
            Escape(leader);
            EndPhase();
            var plan = NextPlan();
            Assert.AreEqual(ally.Id, plan.TargetUnitId);
            Ended(ExecutePlan(plan), BattleOutcomeReason.Escaped);
            Assert.IsTrue(ally.IsDead && leader.IsEscaped);
            Assert.IsFalse(battle.Units.AllUnits.Any(u => u.Fac == Faction.Player && u.IsOnBoard));
            Assert.AreEqual(1, battle.Objective.GetProgress(battle).Required);
            var report = Settle(CampaignProgressState.CreateNewCampaign(), new PrepSessionState(stage));
            Assert.IsFalse(report.BonusObjectiveAchieved);
            Assert.IsTrue(report.UnitReports.Single(u => u.CharacterId == 1002).NewlyTraumatized);
            Assert.IsFalse(report.UnitReports.Single(u => u.CharacterId == 1001).WasRetreated);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EscapeB_TraumaAndRetreatOnlyForThoseLeftBehind(bool commanderLast)
        {
            var stage = Stage(Goal.Escape, mode: Mode.CommanderLastLeaveTrauma);
            var campaign = CampaignProgressState.CreateNewCampaign();
            var prep = new PrepSessionState(stage, rosterState: campaign.RosterState);
            var leader = Ally(1, 0);
            var first = Ally(2, 1);
            var last = Ally(3, 3);
            var other = Ally(4, 2, 1);
            Start(stage, leader, first, last, other, Fighter(9, 7, enemy: true));
            Escape(first);
            Ongoing();
            Assert.IsFalse(first.WasAbandonedOnEscape);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            CollectionAssert.AreEquivalent(new[] { last, other },
                BattleEscapeQuery.GetUnescapedAlliesOnCommanderEscape(battle));
            if (commanderLast)
            {
                Escape(last);
                Escape(other);
                Ongoing();
                Assert.IsEmpty(BattleEscapeQuery.GetUnescapedAlliesOnCommanderEscape(battle));
            }
            Ended(Escape(leader), BattleOutcomeReason.Escaped);
            Assert.IsTrue(leader.IsEscaped);
            Assert.AreEqual(commanderLast ? 4 : 2, LiveBonus.Completed);
            Assert.AreEqual(commanderLast ? BonusObjectiveStatus.Achieved : BonusObjectiveStatus.Failed, LiveBonus.Status);
            var report = Settle(campaign, prep);
            Assert.AreEqual(commanderLast, report.BonusObjectiveAchieved);
            Assert.AreEqual(4, report.UnitReports.Count);
            foreach (var unit in new[] { leader, first, last, other })
            {
                bool left = !commanderLast && (unit == last || unit == other);
                var row = report.UnitReports.Single(u => u.CharacterId == unit.CharacterConfigId);
                Assert.AreEqual(left, unit.WasAbandonedOnEscape);
                Assert.AreEqual(!left, unit.IsEscaped);
                Assert.AreEqual(left, row.WasRetreated);
                Assert.AreEqual(left, row.NewlyTraumatized);
                Assert.AreEqual(left, campaign.RosterState.GetOrCreateCharacter(unit.CharacterConfigId).HasTrauma);
            }
        }

        [Test]
        public void EscapeB_ExcludesDeadAllyAndDoesNotDoubleCountExistingTrauma()
        {
            var stage = Stage(Goal.Escape, mode: Mode.CommanderLastLeaveTrauma);
            var campaign = CampaignProgressState.CreateNewCampaign();
            campaign.RosterState.GetOrCreateCharacter(1003).SetTrauma(true);
            var leader = Ally(1, 0);
            var dead = Ally(2, 1);
            var survivor = Ally(3, 4);
            Start(stage, leader, dead, survivor);
            dead.ApplyDamage(999);
            CollectionAssert.AreEqual(new[] { survivor }, BattleEscapeQuery.GetUnescapedAlliesOnCommanderEscape(battle));
            Ended(Escape(leader), BattleOutcomeReason.Escaped);
            Assert.IsFalse(dead.WasAbandonedOnEscape);
            Assert.IsTrue(survivor.WasAbandonedOnEscape);
            var report = Settle(campaign, new PrepSessionState(stage, rosterState: campaign.RosterState));
            Assert.IsFalse(report.UnitReports.Single(r => r.CharacterId == 1003).NewlyTraumatized);
            Assert.IsTrue(report.UnitReports.Single(r => r.CharacterId == 1002).NewlyTraumatized);
        }

        [TestCase(Mode.AllUnitsAnyOrder)]
        [TestCase(Mode.CommanderLastLeaveTrauma)]
        public void Escape_RewindRestoresOccupancyActionFlagsAndAiAttack(Mode mode)
        {
            var leader = Fighter(1, 1);
            var ally = Fighter(2, 7);
            var enemy = Fighter(9, 0, enemy: true, move: 0);
            Start(Stage(Goal.Escape, mode: mode), leader, ally, enemy);
            Escape(leader);
            Assert.AreEqual(mode == Mode.CommanderLastLeaveTrauma, ally.WasAbandonedOnEscape);
            Assert.IsNull(battle.Units.GetUnitByGrid(At(1)));
            Rewind(0);
            Ongoing();
            Assert.IsFalse(ally.WasAbandonedOnEscape || leader.WasAbandonedOnEscape || leader.IsEscaped);
            Assert.AreSame(leader, battle.Units.GetUnitByGrid(At(1)));
            Assert.AreSame(leader, battle.Units.GetUnitById(leader.Id));
            Assert.IsTrue(battle.Turns.CanUnitAct(leader));
            Assert.IsTrue(MovementQuery.TryCalculate(leader, battle.Map, battle.Units, out _));
            Assert.IsTrue(AttackRangeQuery.TryCalculateAttackRangesByGrid(leader, battle.Map, At(1)).Contains(At(0)));
            EndPhase();
            var plan = NextPlan();
            Assert.AreEqual(leader.Id, plan.TargetUnitId);
            Assert.IsTrue(ExecutePlan(plan).AttackResult.HasValue);
            Assert.AreEqual(12, leader.CurHP);
        }

        [Test]
        public void Escape_CannotTradeHealOrCastOnEscapedAllyAndExitTrapInterrupts()
        {
            var leader = Ally(1, 1);
            var ally = Ally(2, 3);
            Start(Stage(Goal.Escape), leader, ally);
            battle.Map.SetOverlay(At(2), TileOverlayType.Trap, Faction.Enemy);
            Assert.IsTrue(Escape(leader).TrapTrigger.HasValue);
            Assert.IsTrue(leader.IsOnBoard && !leader.IsEscaped);
            Ongoing();
            NextTurn();
            Escape(leader);
            Reject(new TradeItemsCommand(ally.Id, At(3), leader.Id, 1, 2));
            Assert.AreEqual(0, leader.ApplyDamage(5));
            Assert.AreEqual(0, leader.Heal(5));
            var rescue = Cards.AddRewardToHand(LubanBattleFactory.CreateCardProfile(Config.Card.Get(2051)));
            Reject(new PlayCardCommand(rescue.InstanceId, CardPlayTarget.ForUnit(leader.Id)));
            Assert.AreEqual(1, Cards.Hand.Count);
            Run(new PlayCardCommand(rescue.InstanceId, CardPlayTarget.ForUnit(ally.Id)));
            Assert.AreEqual(5, ally.Shield);
            Assert.AreEqual(0, leader.Shield);
        }

        [Test]
        public void EscapeA_CachedAttackAndAuraQueriesDropEscapedCommanderUntilRewind()
        {
            var leader = Ally(1, 2);
            var ally = Ally(2, 1);
            var enemy = Fighter(9, 3, enemy: true);
            Start(Stage(Goal.Escape), leader, ally, enemy);
            Assert.IsTrue(MovementQuery.TryCalculate(leader, battle.Map, battle.Units, out var cached));
            bool HasAura() => PassiveRuleEvaluator.QueryTileAuras(battle, ally.CurGrid)
                .Any(a => a.SourceUnitId == leader.Id);
            bool CanAttack() => QuickEngageQuery.TryPlanQuickEngage(battle, leader, enemy, cached, null, out _);
            Assert.IsTrue(HasAura() && CanAttack());
            Escape(leader);
            Assert.IsFalse(HasAura() || CanAttack());
            Assert.IsEmpty(AttackRangeQuery.CalculateCoverage(leader, battle.Map, cached));
            Rewind(0);
            Assert.IsTrue(HasAura() && CanAttack());
        }

        #endregion

        #region Map rewards, settlement and rewind

        private static BattleUnit PackedLeader(int exp = 0) =>
            Ally(1, 0, weapons: new[] { 1001 }, items: new[] { 1, 1, 1, 1 }, exp: exp);

        private BattleCommandResult Claim(BattleUnit unit, int point, int? send = null) =>
            Run(new MoveAndInteractCommand(unit.Id, At(point), point, send));

        private void EmptyLedger()
        {
            Assert.AreEqual(0, Loot.EarnedGold);
            Assert.AreEqual(0, Loot.PendingBonusXpCap);
            Assert.IsEmpty(Loot.PendingConvoyWeapons);
            Assert.IsEmpty(Loot.PendingConvoyItems);
            Assert.IsEmpty(Loot.PendingUnlockedCardIds);
        }

        private void AssertUnchanged(BattleUnit unit, BattleSnapshot before)
        {
            var old = before.UnitStates.Single(s => s.UnitId == unit.Id);
            Assert.AreEqual(old.Grid, unit.CurGrid);
            Assert.AreSame(unit, battle.Units.GetUnitByGrid(old.Grid));
            Assert.AreEqual(old.HasActed, unit.HasActed);
            Assert.AreEqual(old.CurrentHP, unit.CurHP);
            Assert.AreEqual(old.EquippedWeaponIndex, unit.EquippedWeaponIndex);
            Assert.AreSame(old.EquippedWeapon, unit.EquippedWeapon);
            CollectionAssert.AreEqual(old.InventoryItems, unit.Inventory);
            CollectionAssert.AreEqual(old.Statuses, unit.Statuses);
            var cards = before.CardState;
            CollectionAssert.AreEqual(cards.DrawPile, Cards.DrawPile);
            CollectionAssert.AreEqual(cards.DiscardPile, Cards.DiscardPile);
            CollectionAssert.AreEqual(cards.Hand, Cards.Hand);
            CollectionAssert.AreEqual(cards.ExhaustPile, Cards.ExhaustPile);
            Assert.AreEqual(cards.NextInstanceId, Cards.CaptureState().NextInstanceId);
            Assert.AreEqual(before.RandomState, battle.BattleRandom.CaptureState());
        }

        [TestCase(Reward.Item, 1)]
        [TestCase(Reward.Weapon, 1003)]
        public void Loot_OnlyUsableWeaponProtectedAndForgedChoicesAreAtomic(Reward kind, int id)
        {
            var stage = Stage();
            Point(stage, 1, kind, id, second: Reward.CardToHand, secondId: 2051);
            AddDialogue(stage, 9, Dialogue.InteractableClaimed, 1);
            Wave(stage, trigger: Trigger.OnEnterZone, zoneX: 1);
            var hero = PackedLeader();
            Start(stage, hero);
            var point = Events.GetInteractable(1);
            Assert.IsTrue(MapInteractableQuery.NeedsOverflowChoice(hero, point));
            CollectionAssert.AreEqual(new[] { false, true, true, true, true },
                MapInteractableQuery.GetSendableSlots(hero, point));
            var before = BattleSnapshotService.Capture(battle);
            int notifications = 0;
            commands.StateChanged += _ => notifications++;
            foreach (int? slot in new int?[] { null, 0, -2, 5, int.MaxValue })
            {
                Reject(new MoveAndInteractCommand(hero.Id, At(1), 1, slot));
                AssertUnchanged(hero, before);
                Assert.IsNull(battle.Units.GetUnitByGrid(At(1)));
                Assert.AreEqual(MapInteractableStatus.Intact, point.Status);
                Assert.AreEqual(ReinforcementStatus.Pending, Events.Reinforcements.Single().Status);
                Assert.IsEmpty(Events.DialogueLog);
                Assert.IsEmpty(Cards.PendingFlowEvents);
                EmptyLedger();
                Assert.AreEqual(0, notifications);
            }
            Claim(hero, 1, 4);
            Assert.AreEqual(1, notifications);
            Assert.AreEqual(1001, hero.EquippedWeapon.ConfigWeaponId);
            Assert.AreEqual(5, hero.Inventory.Count);
            Assert.AreEqual(1, Cards.Hand.Count);
            Assert.AreEqual(MapInteractableStatus.Claimed, point.Status);
            CollectionAssert.AreEqual(new[] { 1 }, Loot.PendingConvoyItems);
            CollectionAssert.AreEqual(new[] { 9 }, Events.TriggeredDialogueIds);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Loot_SendEquippedWeaponEquipsFirstLegalReplacement(bool hasBackup)
        {
            var stage = Stage();
            Point(stage, 1, hasBackup ? Reward.Item : Reward.Weapon, hasBackup ? 1 : 1010);
            // The bow is carried but cannot be equipped. It must never become the primary.
            var hero = hasBackup
                ? Ally(1, 0, weapons: new[] { 1001, 1003, 1002 }, items: new[] { 1, 1 })
                : PackedLeader();
            Start(stage, hero);
            Assert.IsTrue(MapInteractableQuery.GetSendableSlots(hero, Events.GetInteractable(1))[0]);
            Claim(hero, 1, 0);
            Assert.AreEqual(5, hero.Inventory.Count);
            Assert.AreEqual(hasBackup ? 1 : 4, hero.EquippedWeaponIndex);
            Assert.AreSame(hero.Inventory[hero.EquippedWeaponIndex].Weapon, hero.EquippedWeapon);
            Assert.AreEqual(hasBackup ? 1002 : 1010, hero.EquippedWeapon.ConfigWeaponId);
            CollectionAssert.AreEqual(new[] { 1001 }, Loot.PendingConvoyWeapons);
            Assert.IsEmpty(Loot.PendingConvoyItems);
        }

        [Test]
        public void Loot_PersonalWeaponOfWrongOwnerDoesNotCountAsBackup()
        {
            var stage = Stage();
            Point(stage, 1, Reward.Weapon, 1099);
            var unit = Ally(4, 0, weapons: new[] { 1001 }, items: new[] { 1, 1, 1, 1 });
            Start(stage, unit);
            Assert.IsTrue(unit.UnitClass.CanEquip(WeaponCategory.Sword));
            Assert.IsFalse(MapInteractableQuery.GetSendableSlots(unit, Events.GetInteractable(1))[0]);
            Reject(new MoveAndInteractCommand(unit.Id, At(1), 1, 0));
            Claim(unit, 1, 1);
            Assert.IsFalse(unit.CanEquipInventorySlot(4));
            Assert.AreEqual(1001, unit.EquippedWeapon.ConfigWeaponId);
        }

        [TestCase(Reward.Item, 1)]
        [TestCase(Reward.Weapon, 1010)]
        public void Loot_MinusOneSendsNewCopiesToConvoyOnlyOnce(Reward kind, int id)
        {
            var stage = Stage();
            Point(stage, 1, kind, id, 2, Reward.Gold, secondAmount: 37);
            var hero = PackedLeader();
            Start(stage, hero);
            var inventory = hero.Inventory.ToArray();
            Claim(hero, 1, -1);
            CollectionAssert.AreEqual(inventory, hero.Inventory);
            Assert.AreEqual(0, hero.EquippedWeaponIndex);
            Assert.AreEqual(37, Loot.EarnedGold);
            CollectionAssert.AreEqual(new[] { id, id },
                kind == Reward.Item ? Loot.PendingConvoyItems : Loot.PendingConvoyWeapons);
            NextTurn();
            Reject(new MoveAndInteractCommand(hero.Id, At(1), 1, -1));
            Assert.IsFalse(Events.DestroyInteractable(1));
            Assert.AreEqual(MapInteractableStatus.Claimed, Events.GetInteractable(1).Status);
            Assert.AreEqual(37, Loot.EarnedGold);
        }

        [TestCase(5, false)]
        [TestCase(4, true)]
        public void Loot_SecondaryWeaponCountsOnlyIfItWillFit(int occupied, bool canSend)
        {
            var stage = Stage();
            Point(stage, 1, Reward.Item, 1, second: Reward.Weapon, secondId: 1010);
            var hero = Ally(1, 0, weapons: new[] { 1001 }, items: Enumerable.Repeat(1, occupied - 1).ToArray());
            Start(stage, hero);
            Assert.AreEqual(canSend, MapInteractableQuery.GetSendableSlots(hero, Events.GetInteractable(1))[0]);
            if (!canSend)
            {
                Reject(new MoveAndInteractCommand(hero.Id, At(1), 1, 0));
                EmptyLedger();
            }
            Claim(hero, 1, canSend ? 0 : 1);
            Assert.AreEqual(5, hero.Inventory.Count);
            Assert.AreEqual(canSend ? 1010 : 1001, hero.EquippedWeapon.ConfigWeaponId);
            CollectionAssert.AreEqual(canSend ? new[] { 1001 } : new[] { 1010 }, Loot.PendingConvoyWeapons);
            Assert.AreEqual(canSend ? 0 : 1, Loot.PendingConvoyItems.Count);
        }

        [TestCase(Reward.Weapon, 99999, 1)]
        [TestCase(Reward.Item, 1, 0)]
        [TestCase(Reward.CardToHand, 99999, 1)]
        [TestCase(Reward.UnitExp, 0, 40)]
        public void Loot_InvalidSecondRewardRejectsWholeClaim(Reward kind, int id, int amount)
        {
            var stage = Stage();
            Point(stage, 1, Reward.Gold, amount: 200, second: kind, secondId: id, secondAmount: amount);
            var unit = Fighter(1, 0); // no campaign progression for UnitExp
            Start(stage, unit);
            var before = BattleSnapshotService.Capture(battle);
            Reject(new MoveAndInteractCommand(unit.Id, At(1), 1));
            AssertUnchanged(unit, before);
            Assert.AreEqual(MapInteractableStatus.Intact, Events.GetInteractable(1).Status);
            EmptyLedger();
        }

        [Test]
        public void Loot_TrapAfterValidatedOverflowLeavesBothRewardsUnclaimed()
        {
            var stage = Stage();
            Point(stage, 3, Reward.Weapon, 1010, second: Reward.Gold, secondAmount: 80);
            var hero = PackedLeader();
            Start(stage, hero);
            var items = hero.Inventory.ToArray();
            battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Enemy);
            Reject(new MoveAndInteractCommand(hero.Id, At(1), 3, 0));
            Assert.IsTrue(Claim(hero, 3, 0).TrapTrigger.HasValue);
            Assert.AreEqual(At(1), hero.CurGrid);
            Assert.AreEqual(MapInteractableStatus.Intact, Events.GetInteractable(3).Status);
            CollectionAssert.AreEqual(items, hero.Inventory);
            EmptyLedger();
        }

        [Test]
        public void Loot_CarryOnlyItemAndUnusableWeaponSurviveSettlementAndRedeploy()
        {
            var stage = Stage();
            Point(stage, 1, Reward.Weapon, 1003, second: Reward.Item, secondId: 101);
            var hero = Ally(1, 0, weapons: new[] { 1001 }, items: Array.Empty<int>());
            Start(stage, hero);
            Reject(new MoveAndInteractCommand(hero.Id, At(1), 1, -1));
            Claim(hero, 1);
            Assert.IsFalse(hero.CanEquipInventorySlot(1));
            Assert.AreEqual(ConsumableEffectKind.CarryOnly, hero.Inventory[2].Consumable.EffectKind);
            hero.ApplyDamage(5);
            Assert.IsFalse(hero.CanUseConsumableSlot(2));
            NextTurn();
            Reject(new MoveAndUseItemCommand(hero.Id, At(1), 2));
            Ended(Run(new MoveAndSeizeCommand(hero.Id, At(2))), BattleOutcomeReason.Seized);
            var campaign = CampaignProgressState.CreateNewCampaign();
            Settle(campaign, new PrepSessionState(stage, rosterState: campaign.RosterState));
            var saved = campaign.RosterState.GetOrCreateCharacter(1001);
            CollectionAssert.AreEqual(new[] { 1001, 1003 }, saved.WeaponIds);
            Assert.AreEqual(101, saved.Consumables.Single().ItemId);
            Assert.IsFalse(saved.TryStoreWeaponToConvoy(0, campaign.RosterState.Convoy, out _));
            Assert.IsFalse(saved.TryPromoteWeaponToPrimary(1));
            var redeployed = LubanBattleFactory.CreateBattleUnit(hero.Id, Faction.Player, saved.ToDeployment(At(0), true));
            Assert.AreEqual(1001, redeployed.EquippedWeapon.ConfigWeaponId);
            Assert.AreEqual(101, redeployed.Inventory[2].Consumable.ConfigItemId);
            Assert.IsFalse(redeployed.CanEquipInventorySlot(1));
        }

        [Test]
        public void Loot_OverflowPotionRetainsRemainingUsesThroughConvoy()
        {
            var stage = Stage();
            Point(stage, 1, Reward.Weapon, 1010);
            var hero = PackedLeader();
            Start(stage, hero);
            hero.ApplyDamage(10);
            Run(new MoveAndUseItemCommand(hero.Id, At(0), 1));
            Assert.AreEqual(2, hero.Inventory[1].RemainingUses);
            NextTurn();
            Claim(hero, 1, 1);
            CollectionAssert.AreEqual(new[] { 1 }, Loot.PendingConvoyItems);
            NextTurn();
            Ended(Run(new MoveAndSeizeCommand(hero.Id, At(2))), BattleOutcomeReason.Seized);
            var roster = new CampaignRosterState(new ConvoyInventory());
            var campaign = new CampaignProgressState(1, 8, 2, roster);
            Settle(campaign, new PrepSessionState(stage, rosterState: roster));
            Assert.AreEqual(1, roster.Convoy.GetItemCount(1));
            var recipient = roster.GetOrCreateCharacter(1002);
            Assert.IsTrue(recipient.TryTakeConsumableFromConvoy(1, roster.Convoy, out _));
            Assert.AreEqual(2, recipient.Consumables.Last().RemainingUses, "Convoy must not refill the used charge.");
        }

        private static BattleCardController FullHand()
        {
            var basic = LubanBattleFactory.CreateCardProfile(Config.Card.Get(1));
            return new BattleCardController(new BattleCardRules(6, 1, 6, false), Enumerable.Repeat(basic, 10));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Rescue_SeventhCardPlayableImmediatelyAndExhaustedExactlyOnce(bool unlock)
        {
            var stage = Stage();
            Point(stage, 1, Reward.CardToHand, 2051, unlock: unlock);
            var leader = Ally(1, 0);
            StartOn(stage, new BattleMap(5, 1), FullHand(), leader);
            leader.ApplyDamage(10);
            var prior = Cards.CaptureState();
            Assert.AreEqual(6, prior.Hand.Count);
            Claim(leader, 1);
            Assert.AreEqual(7, Cards.Hand.Count);
            var rescue = Cards.Hand.Single(c => c.Profile.ConfigId == 2051);
            Assert.AreEqual(prior.NextInstanceId, rescue.InstanceId.Value);
            Assert.AreEqual(prior.NextInstanceId + 1, Cards.CaptureState().NextInstanceId);
            Assert.AreEqual(0, Cards.Draw(1, battle.BattleRandom));
            CollectionAssert.AreEqual(prior.DrawPile, Cards.DrawPile);
            Assert.AreEqual(unlock, Loot.PendingUnlockedCardIds.Contains(2051));
            var use = new PlayCardCommand(rescue.InstanceId, CardPlayTarget.ForUnit(leader.Id));
            Run(use);
            Assert.AreEqual(leader.BaseStats.MaxHP, leader.CurHP);
            Assert.AreEqual(5, leader.Shield);
            CollectionAssert.AreEqual(prior.Hand, Cards.Hand);
            CollectionAssert.AreEqual(prior.DrawPile, Cards.DrawPile);
            CollectionAssert.AreEqual(new[] { rescue }, Cards.ExhaustPile);
            Assert.IsEmpty(Cards.DiscardPile);
            Reject(use);
            NextTurn();
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(2))), BattleOutcomeReason.Seized);
            var campaign = CampaignProgressState.CreateNewCampaign();
            var report = Settle(campaign, new PrepSessionState(stage));
            CollectionAssert.AreEqual(unlock ? new[] { 2051 } : Array.Empty<int>(), report.NewlyUnlockedCardIds);
            CollectionAssert.AreEqual(report.NewlyUnlockedCardIds, campaign.UnlockedCardIds);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Loot_PoolOnlyDeduplicatesBothRewardsWithoutInstantiatingCards(bool alreadyOwned)
        {
            var stage = Stage();
            Point(stage, 1, Reward.CardUnlockPool, 2051, second: Reward.CardUnlockPool, secondId: 2051,
                kind: PointKind.Village, unlock: false);
            var campaign = CampaignProgressState.CreateNewCampaign();
            if (alreadyOwned) campaign.UnlockedCardIds.Add(2051);
            var leader = Ally(1, 0);
            Start(stage, leader);
            var next = Cards.CaptureState().NextInstanceId;
            Claim(leader, 1);
            Assert.IsFalse(Cards.HasDeck);
            Assert.AreEqual(next, Cards.CaptureState().NextInstanceId);
            CollectionAssert.AreEqual(new[] { 2051 }, Loot.PendingUnlockedCardIds);
            NextTurn();
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(2))), BattleOutcomeReason.Seized);
            var report = Settle(campaign, new PrepSessionState(stage, rosterState: campaign.RosterState));
            Assert.AreEqual(alreadyOwned ? 0 : 1, report.NewlyUnlockedCardIds.Count);
            CollectionAssert.AreEqual(new[] { 2051 }, campaign.UnlockedCardIds);
        }

        private StageConfig LootStage()
        {
            var stage = Stage(limit: 4);
            Point(stage, 1, Reward.Weapon, 1010, second: Reward.Item, secondId: 1);
            Point(stage, 3, Reward.CardToHand, 2051, second: Reward.UnitExp, secondAmount: 115);
            Point(stage, 4, Reward.Gold, amount: 410, second: Reward.CampaignXpCap, secondAmount: 3,
                kind: PointKind.Village);
            AddDialogue(stage, 10, Dialogue.BattleStart);
            AddDialogue(stage, 11, Dialogue.InteractableClaimed, 1);
            AddDialogue(stage, 12, Dialogue.TurnStart, 2);
            AddDialogue(stage, 13, Dialogue.InteractableClaimed, 3);
            AddDialogue(stage, 14, Dialogue.InteractableClaimed, 4);
            return stage;
        }

        private void CollectLoot(BattleUnit hero)
        {
            Claim(hero, 1, 0);
            Assert.AreEqual(4, hero.EquippedWeaponIndex);
            Assert.AreEqual(1010, hero.EquippedWeapon.ConfigWeaponId);
            // Make both piles change before the turn-start draw refills the sixth slot.
            int drawCount = Cards.DrawPile.Count;
            Assert.IsTrue(Cards.TryDiscardFromHand(Cards.Hand[0].InstanceId, out var discarded));
            NextTurn();
            Assert.AreEqual(drawCount - 1, Cards.DrawPile.Count);
            Assert.AreSame(discarded, Cards.DiscardPile.Single());
            Claim(hero, 3);
            Assert.AreEqual(7, Cards.Hand.Count);
            Run(new PlayCardCommand(Cards.Hand.Single(c => c.Profile.ConfigId == 2051).InstanceId,
                CardPlayTarget.ForUnit(hero.Id)));
            NextTurn();
            Claim(hero, 4);
            Assert.AreEqual(3, hero.Level);
            Assert.AreEqual(5, hero.CurrentExp);
            Assert.AreEqual(115, hero.BattleExpEarnedTotal);
            Assert.AreEqual(2, hero.BattleLevelsGained);
            Assert.AreEqual(410, Loot.EarnedGold);
            Assert.AreEqual(3, Loot.PendingBonusXpCap);
            CollectionAssert.AreEqual(new[] { 1001 }, Loot.PendingConvoyWeapons);
            CollectionAssert.AreEqual(new[] { 1 }, Loot.PendingConvoyItems);
            CollectionAssert.AreEqual(new[] { 2051 }, Loot.PendingUnlockedCardIds);
            CollectionAssert.AreEqual(new[] { 10, 11, 12, 13, 14 }, Events.DialogueLog.Select(d => d.EventId));
            Assert.IsTrue(Events.Interactables.All(p => p.Status == MapInteractableStatus.Claimed));
        }

        [Test]
        public void Loot_OneRewindRestoresAllLedgersLevelUpCardPilesAndDialogueThenReplays()
        {
            var hero = PackedLeader(90);
            StartOn(LootStage(), new BattleMap(6, 1), FullHand(), hero);
            hero.ApplyDamage(12);
            Cards.DrainFlowEvents();
            var original = BattleSnapshotService.Capture(battle);
            var stats = hero.BaseStats;
            var growth = hero.GrowthAccumulators;
            var notifications = new List<BattleProgressionGainEvent>();
            commands.ProgressionGained += gains => notifications.AddRange(gains);
            CollectLoot(hero);
            Assert.IsTrue(notifications.Single().HasLevelUp);
            var firstId = Cards.ExhaustPile.Single().InstanceId;
            Assert.AreEqual(original.CardState.NextInstanceId, firstId.Value);
            Rewind(0);
            AssertUnchanged(hero, original);
            Assert.AreEqual(1, battle.Turns.TurnNumber);
            Assert.AreEqual(1, hero.Level);
            Assert.AreEqual(90, hero.CurrentExp);
            Assert.AreEqual(0, hero.BattleExpEarnedTotal);
            Assert.AreEqual(0, hero.BattleLevelsGained);
            Assert.AreEqual(stats, hero.BaseStats);
            Assert.AreEqual(growth, hero.GrowthAccumulators);
            Assert.IsEmpty(Cards.PendingFlowEvents);
            Assert.IsNull(battle.DrainProgressionEvents());
            EmptyLedger();
            Assert.IsTrue(Events.Interactables.All(p => p.Status == MapInteractableStatus.Intact));
            CollectionAssert.AreEqual(new[] { 10 }, Events.DialogueLog.Select(d => d.EventId));
            CollectionAssert.AreEqual(new[] { 10 }, Events.TriggeredDialogueIds);
            CollectLoot(hero);
            Assert.AreEqual(firstId, Cards.ExhaustPile.Single().InstanceId);
            Assert.AreEqual(2, notifications.Count);
        }

        private static string CampaignData(CampaignProgressState campaign)
        {
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            data["savedAtUtc"] = "";
            return data.ToString();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Loot_InterruptedOrDefeatedBattleCannotWriteCampaign(bool lose)
        {
            var stage = LootStage();
            var campaign = CampaignProgressState.CreateNewCampaign();
            var prep = new PrepSessionState(stage, rosterState: campaign.RosterState);
            campaign.Gold = 17;
            var old = CampaignData(campaign);
            var hero = PackedLeader(90);
            StartOn(stage, new BattleMap(6, 1), FullHand(), hero);
            CollectLoot(hero);
            if (lose)
            {
                NextTurn();
                EndPhase();
                Ended(EndPhase(), BattleOutcomeReason.TurnLimitExceeded, BattleOutcomeType.PlayerDefeat);
            }
            else Ongoing();
            Assert.AreEqual(old, CampaignData(campaign));
            Assert.Throws<InvalidOperationException>(() => Settle(campaign, prep));
            Assert.AreEqual(old, CampaignData(campaign));
            Rewind(0);
            EmptyLedger();
            Assert.AreEqual(old, CampaignData(campaign));
        }

        [Test]
        public void Loot_VictoryAppliesEveryRewardOnceAndLocksCommandsAndHistory()
        {
            var stage = LootStage();
            var campaign = CampaignProgressState.CreateNewCampaign();
            var prep = new PrepSessionState(stage, rosterState: campaign.RosterState);
            campaign.Gold = 17;
            int cap = campaign.CampaignXpCap;
            var convoy = campaign.RosterState.Convoy;
            int swords = convoy.GetWeaponCount(1001);
            int items = convoy.GetItemCount(1);
            var hero = PackedLeader(90);
            StartOn(stage, new BattleMap(6, 1), FullHand(), hero);
            CollectLoot(hero);
            NextTurn();
            Ended(Run(new MoveAndSeizeCommand(hero.Id, At(2))), BattleOutcomeReason.Seized);
            Assert.AreEqual(17, campaign.Gold);
            var report = Settle(campaign, prep);
            Assert.AreEqual(410, report.EarnedGold);
            Assert.AreEqual(427, campaign.Gold);
            Assert.AreEqual(3, report.BonusXpCapFromLoot);
            Assert.AreEqual(cap + stage.ClearXpCapReward + stage.BonusXpCapReward + 3, campaign.CampaignXpCap);
            Assert.AreEqual(campaign.CampaignXpCap, report.NewXpCap);
            Assert.AreEqual(swords + 1, convoy.GetWeaponCount(1001));
            Assert.AreEqual(items + 1, convoy.GetItemCount(1));
            CollectionAssert.AreEqual(new[] { 1001 }, report.ConvoyWeaponIds);
            CollectionAssert.AreEqual(new[] { 1 }, report.ConvoyItemIds);
            CollectionAssert.AreEqual(new[] { 2051 }, campaign.UnlockedCardIds);
            var saved = campaign.RosterState.GetOrCreateCharacter(1001);
            Assert.AreEqual(3, saved.Level);
            Assert.AreEqual(5, saved.CurrentExp);
            CollectionAssert.AreEqual(new[] { 1010 }, saved.WeaponIds);
            Assert.AreEqual(115, report.UnitReports.Single().ExpEarned);
            string committed = CampaignData(campaign);
            Assert.Throws<InvalidOperationException>(() => Settle(campaign, prep));
            Assert.IsFalse(commands.TryRewindToBefore(0));
            Assert.IsFalse(commands.History.TryRewindToBefore(0));
            Reject(new EndPhaseCommand());
            Assert.AreEqual(committed, CampaignData(campaign));
        }

        [Test]
        public void Loot_OverflowingGoldCannotWrapOrPartiallyUnlockCards()
        {
            var stage = Stage();
            Point(stage, 1, Reward.Gold, amount: 300, second: Reward.CardUnlockPool, secondId: 2051);
            var campaign = CampaignProgressState.CreateNewCampaign();
            campaign.Gold = int.MaxValue - 1;
            var prep = new PrepSessionState(stage, rosterState: campaign.RosterState);
            var leader = Ally(1, 0);
            Start(stage, leader);
            Claim(leader, 1);
            NextTurn();
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(2))), BattleOutcomeReason.Seized);
            string original = CampaignData(campaign);
            try
            {
                Settle(campaign, prep);
                Assert.GreaterOrEqual(campaign.Gold, int.MaxValue - 1, "Positive gold cannot reduce the balance.");
                CollectionAssert.Contains(campaign.UnlockedCardIds, 2051);
            }
            catch (Exception ex) when (ex is OverflowException || ex is InvalidOperationException)
            {
                Assert.AreEqual(original, CampaignData(campaign), "Rejected settlement must also roll back unlocks.");
            }
        }

        [Test]
        public void Village_DestroyedBlocksClaimAndRewindRestoresIntact()
        {
            var stage = Stage(bonus: Bonus.AllVillagesSaved);
            Point(stage, 1, Reward.Gold, amount: 20, kind: PointKind.Village);
            var hero = Ally(1, 0);
            var other = Ally(2, 3);
            Start(stage, hero, other);
            Run(new MoveAndWaitCommand(other.Id, At(4)));
            Assert.IsTrue(Events.DestroyInteractable(1));
            Assert.IsFalse(Events.DestroyInteractable(1));
            Assert.AreEqual(MapInteractableStatus.Destroyed, Events.GetInteractable(1).Status);
            Assert.AreEqual(BonusObjectiveStatus.Failed, LiveBonus.Status);
            Reject(new MoveAndInteractCommand(hero.Id, At(1), 1));
            EmptyLedger();
            Rewind(0);
            Assert.AreEqual(MapInteractableStatus.Intact, Events.GetInteractable(1).Status);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            Claim(hero, 1);
            Assert.AreEqual(20, Loot.EarnedGold);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
            Assert.IsFalse(Events.DestroyInteractable(1));
        }

        #endregion

        #region Reinforcements, AI and dynamic rosters

        private BattleUnit Spawned(int row = 0)
        {
            var record = Events.Reinforcements[row];
            Assert.AreEqual(ReinforcementStatus.Spawned, record.Status);
            Assert.IsTrue(record.SpawnedUnitId.HasValue);
            var unit = battle.Units.GetUnitById(record.SpawnedUnitId.Value);
            Assert.IsNotNull(unit);
            Assert.AreEqual(Faction.Enemy, unit.Fac);
            Assert.AreEqual(record.Config.Spawn.CharacterId, unit.CharacterConfigId);
            return unit;
        }

        private void NoEnemyAction()
        {
            Assert.AreEqual(BattlePhase.EnemyPhase, battle.Turns.CurrentPhase);
            Assert.IsFalse(new EnemyPhaseCoordinator().TrySelectNextAction(battle, out _));
        }

        [TestCase(Trigger.OnTurn)]
        [TestCase(Trigger.OnEnterZone)]
        public void Wave_AppearsAtNextEnemyStartCannotActUntilFollowingEnemyPhase(Trigger trigger)
        {
            var stage = Stage();
            Wave(stage, turn: 2, x: 3, trigger: trigger);
            AddDialogue(stage, 21, Dialogue.EnterZone);
            AddDialogue(stage, 22, Dialogue.ReinforcementSpawned, 1);
            var leader = Fighter(1, 0, hp: 90);
            Start(stage, leader);
            NextTurn();
            Assert.AreEqual(ReinforcementStatus.Pending, Events.Reinforcements.Single().Status);
            Assert.AreEqual(1, battle.Units.AllUnits.Count);
            Run(new MoveAndWaitCommand(leader.Id, At(2)));
            var wave = Events.Reinforcements.Single();
            Assert.AreEqual(trigger == Trigger.OnEnterZone ? ReinforcementStatus.Triggered : ReinforcementStatus.Pending,
                wave.Status);
            Assert.IsNull(wave.SpawnedUnitId);
            Assert.IsFalse(battle.Units.IsOccupied(At(3)));
            EndPhase();
            var unit = Spawned();
            Assert.AreEqual(2, wave.SpawnTurn);
            Assert.AreSame(unit, battle.Units.GetUnitByGrid(At(3)));
            Assert.IsTrue(unit.HasActed);
            Assert.IsFalse(new AggressiveEnemyActionProvider().TryPlan(battle, unit, out _));
            Reject(new MoveAndAttackCommand(unit.Id, leader.Id, At(3)));
            NoEnemyAction();
            EndPhase();
            Run(new MoveAndWaitCommand(leader.Id, At(2)));
            EndPhase();
            Assert.IsFalse(unit.HasActed);
            var plan = NextPlan();
            Assert.AreEqual(EnemyActionType.Attack, plan.ActionType);
            Assert.AreEqual(unit.Id, plan.UnitId);
            Assert.AreEqual(leader.Id, plan.TargetUnitId);
            Assert.IsTrue(ExecutePlan(plan).AttackResult.HasValue);
            NoEnemyAction();
            Assert.AreEqual(2, battle.Units.AllUnits.Count);
            CollectionAssert.AreEqual(new[] { 21, 22 }, Events.DialogueLog.Select(d => d.EventId));
        }

        [Test]
        public void Wave_CrossingNarrowZoneTriggersEvenIfDestinationIsBeyondIt()
        {
            var stage = Stage();
            Wave(stage, trigger: Trigger.OnEnterZone);
            AddDialogue(stage, 25, Dialogue.EnterZone);
            var leader = Fighter(1, 0);
            StartOn(stage, new BattleMap(7, 1), null, leader);
            Assert.IsTrue(MovementQuery.TryCalculate(leader, battle.Map, battle.Units, out var movement));
            Assert.IsTrue(movement.TryGetPath(At(4), out var path));
            CollectionAssert.Contains(path, At(2));
            Run(new MoveAndWaitCommand(leader.Id, At(4)));
            Assert.AreEqual(ReinforcementStatus.Triggered, Events.Reinforcements.Single().Status);
            CollectionAssert.AreEqual(new[] { 25 }, Events.TriggeredDialogueIds);
            EndPhase();
            Assert.IsTrue(Spawned().HasActed);
        }

        [Test]
        public void Wave_ZoneTriggeredThenBossDiesByDotBeforeScheduledSpawn()
        {
            var stage = Stage(Goal.Defend);
            Wave(stage, trigger: Trigger.OnEnterZone, stop: Stop.BossDefeated, zoneX: 1);
            AddDialogue(stage, 26, Dialogue.BossDefeated);
            AddDialogue(stage, 27, Dialogue.ReinforcementSpawned);
            var leader = Fighter(1, 0);
            var boss = Fighter(9, 7, enemy: true, boss: true);
            Start(stage, leader, boss);
            boss.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, 50));
            Run(new MoveAndWaitCommand(leader.Id, At(1)));
            Assert.AreEqual(ReinforcementStatus.Triggered, Events.Reinforcements.Single().Status);
            Ended(EndPhase(), BattleOutcomeReason.DefenseHeld);
            Assert.IsTrue(boss.IsDead);
            Assert.AreEqual(ReinforcementStatus.Cancelled, Events.Reinforcements.Single().Status);
            Assert.AreEqual(2, battle.Units.AllUnits.Count);
            CollectionAssert.AreEqual(new[] { 26 }, Events.TriggeredDialogueIds);
            Rewind(1);
            Assert.IsTrue(boss.IsOnBoard);
            Assert.AreEqual(ReinforcementStatus.Triggered, Events.Reinforcements.Single().Status);
            Assert.IsEmpty(Events.DialogueLog);
        }

        [TestCase(false, false, 4, 1)]
        [TestCase(true, false, 4, 1)]
        [TestCase(false, true, 3, 2)]
        [TestCase(true, true, 3, 2)]
        public void Wave_BfsOccupiedOrWallThenDistanceYAndX(bool wall, bool blockNorth, int x, int y)
        {
            var stage = Stage();
            Wave(stage, x: 4, y: 2);
            var map = new BattleMap(8, 5);
            if (wall) map.SetTerrain(At(4, 2), TerrainType.Wall);
            if (blockNorth) map.SetTerrain(At(4, 1), TerrainType.Wall);
            var leader = wall ? Fighter(1, 0) : Fighter(1, 4, 2);
            StartOn(stage, map, null, leader);
            EndPhase();
            var unit = Spawned();
            Assert.AreEqual(At(x, y), unit.CurGrid);
            Assert.AreEqual(unit.CurGrid, Events.Reinforcements.Single().SpawnGrid);
            Assert.AreSame(unit, battle.Units.GetUnitByGrid(At(x, y)));
            Assert.AreSame(leader, battle.Units.GetUnitByGrid(leader.CurGrid));
        }

        [Test]
        public void Wave_BfsExpandsPastCompletelyBlockedRing()
        {
            var stage = Stage();
            Wave(stage, x: 3, y: 2);
            var map = new BattleMap(7, 5);
            foreach (var p in new[] { At(3, 2), At(3, 1), At(3, 3), At(2, 2), At(4, 2) })
                map.SetTerrain(p, TerrainType.Wall);
            StartOn(stage, map, null, Fighter(1, 0));
            EndPhase();
            Assert.AreEqual(At(3), Spawned().CurGrid);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Wave_FullBoardRetriesOnlyMissingMembersWithoutBurningIds(bool partial)
        {
            var stage = Stage(Goal.Escape);
            Wave(stage, x: 2);
            if (partial) Wave(stage, x: 2, character: 2002);
            AddDialogue(stage, 28, Dialogue.ReinforcementSpawned, 1);
            var leader = Fighter(1, 0);
            var ally = Fighter(2, 2);
            var blocker = Fighter(3, 1);
            StartOn(stage, new BattleMap(partial ? 4 : 3, 1), null, leader, blocker, ally);
            int index = partial ? 1 : 0;
            int expectedId = Events.NextDynamicUnitId + index;
            EndPhase();
            if (partial) Assert.AreEqual(At(3), Spawned().CurGrid);
            var delayed = Events.Reinforcements[index];
            Assert.AreEqual(ReinforcementStatus.Triggered, delayed.Status);
            Assert.IsNull(delayed.SpawnedUnitId);
            Assert.AreEqual(expectedId, Events.NextDynamicUnitId);
            Assert.IsTrue(BattleReinforcementService.HasPendingWaves(battle));
            Assert.AreEqual(index, Events.DialogueLog.Count);
            EndPhase();
            Escape(ally);
            EndPhase();
            var late = Spawned(index);
            Assert.AreEqual(expectedId, late.Id.Value);
            Assert.AreEqual(At(2), late.CurGrid);
            Assert.AreEqual(2, delayed.SpawnTurn);
            Assert.IsTrue(late.HasActed);
            Assert.IsFalse(BattleReinforcementService.HasPendingWaves(battle));
            Assert.AreEqual(1, Events.DialogueLog.Count);
            Assert.AreEqual(4 + index, battle.Units.AllUnits.Count);
            Assert.AreEqual(expectedId + 1, Events.NextDynamicUnitId);
            if (partial) Assert.AreEqual(1, Events.Reinforcements[0].SpawnTurn);
        }

        [Test]
        public void Wave_TwiceRewindAcrossTurnThreeRestoresIdGridAiAndDialogue()
        {
            var stage = Stage();
            Wave(stage, turn: 3, x: 3, group: 7, policy: EnemyAiMovePolicy.Guard1Turn);
            Wave(stage, turn: 3, x: 8, group: 7, policy: EnemyAiMovePolicy.ActivateOnTurn);
            AddDialogue(stage, 30, Dialogue.TurnStart, 3);
            AddDialogue(stage, 31, Dialogue.ReinforcementSpawned, 1);
            var leader = Fighter(1, 0, hp: 120);
            Start(stage, leader);
            NextTurn();
            int before = commands.History.Count;
            int id = Events.NextDynamicUnitId;
            var grids = new[] { At(3), At(8) };
            for (int pass = 0; pass < 2; ++pass)
            {
                NextTurn();
                Assert.AreEqual(3, battle.Turns.TurnNumber);
                EndPhase();
                NoEnemyAction();
                CollectionAssert.AreEqual(new[] { 30, 31 }, Events.DialogueLog.Select(d => d.EventId));
                for (int i = 0; i < grids.Length; ++i)
                {
                    var spawned = Spawned(i);
                    Assert.AreEqual(id + i, spawned.Id.Value);
                    Assert.AreEqual(grids[i], spawned.CurGrid);
                    Assert.AreSame(spawned, battle.Units.GetUnitByGrid(grids[i]));
                    Assert.IsTrue(spawned.IsAiAggroActivated && spawned.HasActed);
                }
                EndPhase();
                EndPhase();
                var attack = NextPlan();
                Assert.AreEqual(new UnitId(id), attack.UnitId);
                Assert.IsTrue(ExecutePlan(attack).AttackResult.HasValue);
                var linked = NextPlan();
                Assert.AreEqual(new UnitId(id + 1), linked.UnitId);
                Assert.AreEqual(EnemyActionType.Move, linked.ActionType);
                ExecutePlan(linked);
                NoEnemyAction();
                Rewind(before);
                Assert.AreEqual(2, battle.Turns.TurnNumber);
                Assert.AreEqual(BattlePhase.PlayerPhase, battle.Turns.CurrentPhase);
                Assert.AreEqual(id, Events.NextDynamicUnitId);
                Assert.IsEmpty(Events.DialogueLog);
                Assert.IsEmpty(Events.TriggeredDialogueIds);
                Assert.IsTrue(Events.Reinforcements.All(r => r.Status == ReinforcementStatus.Pending &&
                    r.SpawnedUnitId == null && r.SpawnTurn == 0));
                Assert.AreEqual(1, battle.Units.AllUnits.Count);
                Assert.AreEqual(120, leader.CurHP);
                Assert.IsEmpty(EnemyThreatQuery.GetThreatSources(battle, leader.CurGrid));
                foreach (var p in new[] { attack.Destination, linked.Destination, grids[0], grids[1] })
                    Assert.IsNull(battle.Units.GetUnitByGrid(p));
                for (int i = 0; i < grids.Length; ++i)
                    Assert.IsNull(battle.Units.GetUnitById(new UnitId(id + i)));
            }
        }

        [Test]
        public void Wave_RestoringAlternateTimelineWithReusedIdRestoresOriginalClassAndProfile()
        {
            var stage = Stage();
            Wave(stage, trigger: Trigger.OnEnterZone, zoneX: 1, x: 6, character: 2002);
            Wave(stage, x: 7, character: 2004, action: EnemyAiActionPolicy.HealAndSupport);
            var leader = Fighter(1, 0);
            Start(stage, leader);
            Run(new MoveAndWaitCommand(leader.Id, At(1)));
            EndPhase();
            var archer = Spawned();
            var snapshot = BattleSnapshotService.Capture(battle);
            Rewind(0);
            EndPhase();
            Assert.AreEqual(archer.Id, Spawned(1).Id);
            Assert.AreEqual(2004, Spawned(1).CharacterConfigId);
            BattleSnapshotService.Restore(battle, snapshot);
            Assert.AreEqual(2002, Spawned().CharacterConfigId);
            Assert.AreEqual(WeaponCategory.Bow, Spawned().EquippedWeapon.Category);
            Assert.AreSame(Spawned(), battle.Units.GetUnitByGrid(At(6)));
            Assert.AreEqual(EnemyAiActionPolicy.HealAndSupport, Spawned(1).AiProfile.ActionPolicy);
            Assert.AreSame(Spawned(1), battle.Units.GetUnitByGrid(At(7)));
            Assert.AreEqual(archer.Id.Value + 2, Events.NextDynamicUnitId);
        }

        [Test]
        public void Wave_TwoFreshSwordsCoordinateLethalOnSecondEnemyPhase()
        {
            var stage = Stage();
            Wave(stage, x: 1, y: 1);
            Wave(stage, x: 3, y: 1);
            var leader = Fighter(1, 2, 1, hp: 36);
            var decoy = Fighter(2, 2, 3, hp: 80);
            Start(stage, leader, decoy);
            EndPhase();
            NoEnemyAction();
            EndPhase();
            EndPhase();
            int before = commands.History.Count;
            var first = NextPlan();
            Assert.AreEqual(EnemyActionType.Attack, first.ActionType);
            Assert.AreEqual(leader.Id, first.TargetUnitId);
            Assert.IsFalse(first.CanKill);
            ExecutePlan(first);
            var second = NextPlan();
            Assert.AreNotEqual(first.UnitId, second.UnitId);
            Assert.AreEqual(leader.Id, second.TargetUnitId);
            Assert.IsTrue(second.CanKill);
            Ended(ExecutePlan(second), BattleOutcomeReason.CommanderDefeated, BattleOutcomeType.PlayerDefeat);
            Rewind(before);
            Assert.AreEqual(36, leader.CurHP);
            Assert.AreEqual(first.UnitId, NextPlan().UnitId);
            Assert.IsTrue(Spawned().CanAct && Spawned(1).CanAct);
        }

        [Test]
        public void Wave_WoundedReinforcementGetsHealedByNewClericAndRewinds()
        {
            var stage = Stage();
            Wave(stage, x: 8);
            Wave(stage, x: 9, character: 2004, action: EnemyAiActionPolicy.HealAndSupport);
            Start(stage, Fighter(1, 0));
            EndPhase();
            NoEnemyAction();
            EndPhase();
            var patient = Spawned();
            patient.ApplyDamage(15);
            int injured = patient.CurHP;
            EndPhase();
            var plan = NextPlan();
            Assert.AreEqual(Spawned(1).Id, plan.UnitId);
            Assert.AreEqual(EnemyActionType.HealAlly, plan.ActionType);
            Assert.AreEqual(patient.Id, plan.TargetUnitId);
            int before = commands.History.Count;
            var result = ExecutePlan(plan);
            Assert.AreEqual(15, result.HealAllyResult?.HealAmount);
            Assert.AreEqual(patient.BaseStats.MaxHP, patient.CurHP);
            Rewind(before);
            Assert.AreEqual(injured, Spawned().CurHP);
            Assert.AreEqual(EnemyActionType.HealAlly, NextPlan().ActionType);
            Rewind(0);
            Assert.AreEqual(1, battle.Units.AllUnits.Count);
            Assert.IsNull(battle.Units.GetUnitById(patient.Id));
        }

        [Test]
        public void Wave_LateGuardJoinsAlreadyAlertedGroup()
        {
            var stage = Stage();
            Wave(stage, x: 9, group: 8, policy: EnemyAiMovePolicy.Guard1Turn);
            var guard = Fighter(9, 3, enemy: true, move: 1,
                ai: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn, aiGroupId: 8));
            var leader = Fighter(1, 0, hp: 60);
            Start(stage, guard, leader);
            Run(new MoveAndWaitCommand(leader.Id, At(1)));
            Assert.IsTrue(guard.IsAiAggroActivated);
            EndPhase();
            Assert.IsTrue(Spawned().HasActed);
            EndPhase();
            EndPhase();
            Assert.IsTrue(new AggressiveEnemyActionProvider().TryPlan(battle, Spawned(), out var plan));
            Assert.AreEqual(EnemyActionType.Move, plan.ActionType, "A late member should inherit group 8's alert.");
            Assert.IsTrue(Spawned().IsAiAggroActivated);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Wave_UnitSkillLandingIncludingTrapCanBeRewound(bool trap)
        {
            var stage = Stage();
            Wave(stage, trigger: Trigger.OnEnterZone, zoneX: trap ? 1 : 2);
            AddDialogue(stage, 35, Dialogue.EnterZone, zoneX: trap ? 1 : 2);
            var leader = Fighter(1, 0);
            var enemy = Fighter(9, 3, enemy: true, boss: true);
            var skill = CardProfile.CreateComposable("skill", "Skill", "", 0, CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit, CardColor.Red, new[] { FE.Core.CardEffectAtom.PhysicalDamage(2) },
                minRange: 1, maxRange: 1);
            StartOn(stage, new BattleMap(6, 1), new BattleCardController(new[] { skill }), leader, enemy);
            if (trap) battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Enemy);
            var before = BattleSnapshotService.Capture(battle);
            var result = Run(new PlayCardCommand(Cards.Hand.Single().InstanceId,
                CardPlayTarget.ForUnit(enemy.Id, leader.Id, At(2))));
            Assert.AreEqual(trap, result.TrapTrigger.HasValue);
            Assert.AreEqual(ReinforcementStatus.Triggered, Events.Reinforcements.Single().Status);
            CollectionAssert.AreEqual(new[] { 35 }, Events.TriggeredDialogueIds);
            Assert.AreEqual(1, commands.History.Count, "A committed landing that changes a wave must be rewindable.");
            Rewind(0);
            AssertUnchanged(leader, before);
            Assert.IsEmpty(Events.DialogueLog);
            Assert.AreEqual(ReinforcementStatus.Pending, Events.Reinforcements.Single().Status);
            Assert.AreEqual(trap, battle.Map.TryGetOverlay(At(1), out _));
        }

        #endregion

        #region Trade and map actions

        [TestCase(Goal.Seize)]
        [TestCase(Goal.Escape)]
        [TestCase(Goal.Rout)]
        public void Trade_MapActionRequiresPathFromCommittedTradePosition(Goal goal)
        {
            var stage = Stage(goal, mode: Mode.CommanderLastLeaveTrauma);
            if (goal == Goal.Rout) Point(stage, 2, Reward.Gold, amount: 50);
            var leader = Ally(1, 0);
            var partner = Ally(2, 3);
            Start(stage, leader, partner, Fighter(9, 6, enemy: true));
            var before = BattleSnapshotService.Capture(battle);
            Assert.IsTrue(MovementQuery.TryCalculate(leader, battle.Map, battle.Units, out var range));
            Assert.IsTrue(range.TryGetPath(At(2), out var preview));
            Assert.IsTrue(commands.BeginUnitAction(leader.Id));
            Run(new TradeItemsCommand(leader.Id, At(2), partner.Id, 2, 2));
            Assert.AreEqual(At(2), leader.CurGrid);
            Assert.AreEqual(0, commands.History.Count);
            IBattleCommand ActionAt(IReadOnlyList<GridCoord> path) => goal switch
            {
                Goal.Seize => new MoveAndSeizeCommand(leader.Id, path),
                Goal.Escape => new MoveAndEscapeCommand(leader.Id, path),
                _ => new MoveAndInteractCommand(leader.Id, path, 2)
            };
            // Replaying the pre-trade menu's route is invalid. The remaining route is now a single tile.
            Reject(ActionAt(preview));
            Run(ActionAt(new[] { leader.CurGrid }));
            Assert.AreEqual(1, commands.History.Count);
            if (goal == Goal.Rout) Assert.AreEqual(50, Loot.EarnedGold);
            else Assert.AreEqual(BattleOutcomeType.PlayerVictory, battle.Turns.CurrentOutcome.OutcomeType);
            Rewind(0);
            AssertUnchanged(leader, before);
            AssertUnchanged(partner, before);
            EmptyLedger();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Trade_CannotRefreshMovementBudgetToSeize(bool explicitPath)
        {
            var leader = Ally(1, 9);
            var partner = Ally(2, 4, 1);
            Start(Stage(), leader, partner);
            Assert.AreEqual(5, leader.Movement);
            Assert.IsTrue(commands.BeginUnitAction(leader.Id));
            Run(new TradeItemsCommand(leader.Id, At(4), partner.Id, 2, 2));
            Assert.AreEqual(At(4), leader.CurGrid);
            var capture = explicitPath
                ? new MoveAndSeizeCommand(leader.Id, new[] { At(4), At(3), At(2) })
                : new MoveAndSeizeCommand(leader.Id, At(2));
            Reject(capture);
            Assert.IsNull(Events.SeizedGrid);
            Ongoing();
            Run(new MoveAndWaitCommand(leader.Id, leader.CurGrid));
            Rewind(0);
            Assert.AreEqual(At(9), leader.CurGrid);
        }

        [Test]
        public void Trade_TrapBeforeZoneCannotBeSkippedToTriggerWaveAndLootChest()
        {
            var stage = Stage();
            Point(stage, 3, Reward.Gold, amount: 100);
            Wave(stage, trigger: Trigger.OnEnterZone, zoneX: 3);
            var leader = Ally(1, 0);
            var partner = Ally(2, 4);
            StartOn(stage, new BattleMap(6, 1), null, leader, partner);
            battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Enemy);
            Assert.IsTrue(commands.BeginUnitAction(leader.Id));
            var result = commands.Execute(new TradeItemsCommand(leader.Id, At(3), partner.Id, 2, 2));
            if (result.IsSuccess && !leader.HasActed)
                commands.Execute(new MoveAndInteractCommand(leader.Id, At(3), 3));
            Assert.AreEqual(ReinforcementStatus.Pending, Events.Reinforcements.Single().Status,
                $"After trade at {leader.CurGrid}, chest {Events.GetInteractable(3).Status}, gold {Loot.EarnedGold}");
            Assert.AreEqual(MapInteractableStatus.Intact, Events.GetInteractable(3).Status);
            EmptyLedger();
            Assert.AreEqual(result.IsSuccess ? At(1) : At(0), leader.CurGrid);
            Assert.AreEqual(result.IsSuccess, result.TrapTrigger.HasValue);
            Assert.AreEqual(3, leader.Inventory.Count);
        }

        #endregion

        #region Bonus objectives, saves and card access

        private void CaptureAndCompareBonus(BattleUnit leader, bool achieved)
        {
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(2))), BattleOutcomeReason.Seized);
            var expected = LiveBonus;
            Assert.AreEqual(achieved ? BonusObjectiveStatus.Achieved : BonusObjectiveStatus.Failed, expected.Status);
            var campaign = CampaignProgressState.CreateNewCampaign();
            var stage = battle.Stage;
            var report = Settle(campaign, new PrepSessionState(stage, rosterState: campaign.RosterState));
            Assert.AreEqual(expected.Status, report.BonusObjective.Status);
            Assert.AreEqual(expected.Completed, report.BonusObjective.Completed);
            Assert.AreEqual(expected.Required, report.BonusObjective.Required);
            Assert.AreEqual(expected.Description, report.BonusObjectiveDesc);
            Assert.AreEqual(achieved, report.BonusObjectiveAchieved);
            Assert.AreEqual(commands.RewindCount, report.RewindCount);
            Assert.AreEqual(stage.ClearXpCapReward + (achieved ? stage.BonusXpCapReward : 0),
                report.NewXpCap - report.OldXpCap);
        }

        [TestCase(Bonus.NoAlliedRetreat, true)]
        [TestCase(Bonus.NoAlliedRetreat, false)]
        [TestCase(Bonus.ClearWithinTurns, true)]
        [TestCase(Bonus.ClearWithinTurns, false)]
        [TestCase(Bonus.NoRewind, true)]
        [TestCase(Bonus.NoRewind, false)]
        public void Bonus_RestrictionsLiveAndAtSettlement(Bonus kind, bool success)
        {
            var leader = Ally(1, 0);
            var ally = Ally(2, 3);
            Start(Stage(bonus: kind, bonusTurns: 2), leader, ally, Fighter(9, 7, enemy: true));
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            if (kind == Bonus.NoAlliedRetreat && !success)
                ally.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, 100));
            NextTurn();
            if (kind == Bonus.NoRewind && !success)
            {
                int index = commands.History.Count;
                Run(new MoveAndWaitCommand(ally.Id, At(4)));
                Rewind(index);
                Assert.AreEqual(1, LiveBonus.Completed);
            }
            if (kind == Bonus.ClearWithinTurns)
            {
                Assert.AreEqual(2, LiveBonus.Completed);
                Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
                if (!success) NextTurn();
            }
            if (kind == Bonus.NoAlliedRetreat)
            {
                Assert.AreEqual(!success, ally.IsDead);
                Assert.AreEqual(success ? 2 : 1, LiveBonus.Completed);
            }
            Assert.AreEqual(success ? BonusObjectiveStatus.InProgress : BonusObjectiveStatus.Failed, LiveBonus.Status);
            CaptureAndCompareBonus(leader, success);
        }

        [TestCase(Bonus.AllVillagesSaved, true)]
        [TestCase(Bonus.AllVillagesSaved, false)]
        [TestCase(Bonus.AllChestsOpened, true)]
        [TestCase(Bonus.AllChestsOpened, false)]
        public void Bonus_InteractablesCountOnlyCorrectKind(Bonus kind, bool success)
        {
            var stage = Stage(bonus: kind);
            var target = kind == Bonus.AllVillagesSaved ? PointKind.Village : PointKind.Chest;
            Point(stage, 3, Reward.Gold, kind: target);
            Point(stage, 5, Reward.Gold, kind: target);
            Point(stage, 7, Reward.Gold, kind: target == PointKind.Village ? PointKind.Chest : PointKind.Village);
            var leader = Ally(1, 0);
            var first = Ally(2, 3, 1);
            var second = Ally(3, 5, 1);
            Start(stage, leader, first, second);
            Assert.AreEqual(2, LiveBonus.Required);
            Assert.AreEqual(0, LiveBonus.Completed);
            Claim(first, 3);
            Assert.AreEqual(1, LiveBonus.Completed);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            if (success) Claim(second, 5);
            else if (target == PointKind.Village) Assert.IsTrue(Events.DestroyInteractable(5));
            var incomplete = target == PointKind.Village ? BonusObjectiveStatus.Failed : BonusObjectiveStatus.InProgress;
            Assert.AreEqual(success ? BonusObjectiveStatus.Achieved : incomplete, LiveBonus.Status);
            CaptureAndCompareBonus(leader, success);
        }

        [TestCase(Bonus.DefeatBoss, false)]
        [TestCase(Bonus.DefeatBoss, true)]
        [TestCase(Bonus.DefeatAllEnemies, false)]
        [TestCase(Bonus.DefeatAllEnemies, true)]
        public void Bonus_KillsIncludeDynamicEnemiesAndIgnoreOnlyCancelledWaves(Bonus kind, bool success)
        {
            var stage = Stage(bonus: kind);
            Wave(stage, x: 6);
            Wave(stage, turn: 4, x: 9, wave: 2, stop: Stop.BossDefeated);
            var leader = Ally(1, 0);
            var hunter = Fighter(2, 3, attack: 90);
            var boss = Fighter(9, 4, enemy: true, boss: true);
            Start(stage, leader, hunter, boss);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
            NextTurn();
            Assert.AreEqual(kind == Bonus.DefeatBoss ? 1 : 2, LiveBonus.Required);
            if (success || kind == Bonus.DefeatAllEnemies)
            {
                Run(new MoveAndAttackCommand(hunter.Id, boss.Id, At(3)));
                Assert.IsTrue(boss.IsDead);
                Assert.AreEqual(ReinforcementStatus.Cancelled, Events.Reinforcements[1].Status);
                Assert.AreEqual(1, LiveBonus.Completed);
            }
            if (kind == Bonus.DefeatAllEnemies && success)
            {
                Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
                NextTurn();
                Run(new MoveAndAttackCommand(hunter.Id, Spawned().Id, At(5)));
                Assert.IsTrue(Spawned().IsDead);
                Assert.AreEqual(2, LiveBonus.Completed);
            }
            Assert.AreEqual(success ? BonusObjectiveStatus.Achieved : BonusObjectiveStatus.InProgress, LiveBonus.Status);
            CaptureAndCompareBonus(leader, success);
        }

        [Test]
        public void Bonus_EarlyAchievementCannotSurviveDefeat()
        {
            var stage = Stage(limit: 1, bonus: Bonus.AllChestsOpened);
            Point(stage, 1, Reward.Gold);
            var leader = Ally(1, 0);
            Start(stage, leader);
            Claim(leader, 1);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, LiveBonus.Status);
            EndPhase();
            Ended(EndPhase(), BattleOutcomeReason.TurnLimitExceeded, BattleOutcomeType.PlayerDefeat);
            Assert.AreEqual(BonusObjectiveStatus.Failed, LiveBonus.Status);
            Rewind(0);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, LiveBonus.Status);
        }

        [Test]
        public void Bonus_HistoryCannotBypassNoRewind()
        {
            var leader = Ally(1, 0);
            Start(Stage(bonus: Bonus.NoRewind), leader);
            Run(new MoveAndWaitCommand(leader.Id, At(1)));
            // If direct rewinds are supported they must count, otherwise refuse them.
            if (!commands.History.TryRewindToBefore(0))
            {
                Assert.AreEqual(At(1), leader.CurGrid);
                return;
            }
            Assert.AreEqual(At(0), leader.CurGrid);
            var afterRewind = LiveBonus.Status;
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(2))), BattleOutcomeReason.Seized);
            var report = Settle(CampaignProgressState.CreateNewCampaign(), new PrepSessionState(battle.Stage));
            Assert.IsFalse(report.BonusObjectiveAchieved, "A real rewind must invalidate the NoRewind payout.");
            Assert.AreEqual(BonusObjectiveStatus.Failed, afterRewind);
        }

        [Test]
        public void Save_GoldAndUnlocksRoundTripAndAreIndependentOfOriginalRoster()
        {
            var campaign = CampaignProgressState.CreateNewCampaign(3);
            campaign.Gold = 654321;
            campaign.UnlockedCardIds.AddRange(new[] { 2051, 1 });
            campaign.CompletedStageIds.AddRange(new[] { 1, 2 });
            string json = CampaignSaveSerializer.Serialize(campaign, "siege");
            Assert.IsTrue(CampaignSaveSerializer.Deserialize(json, out var loaded, out var summary));
            Assert.AreEqual("siege", summary.Label);
            Assert.AreEqual(2, summary.CompletedCount);
            Assert.AreEqual(654321, loaded.Gold);
            Assert.AreEqual(3, loaded.CurrentStageId);
            CollectionAssert.AreEqual(new[] { 2051, 1 }, loaded.RosterState.UnlockedCardIds);
            loaded.UnlockedCardIds.Clear();
            Assert.AreEqual(2, campaign.UnlockedCardIds.Count);
        }

        [Test]
        public void Save_PreT4VersionOneDefaultsMissingGoldAndUnlocks()
        {
            const string old = @"{""saveVersion"":1,""currentStageId"":2,""campaignXpCap"":11,
                ""difficultyId"":2,""selectedCommanderId"":1001,""completedStageIds"":[1],
                ""convoy"":{""weapons"":[{""id"":1002,""qty"":3}],""items"":[]},
                ""characters"":[],""deckPresets"":[],""label"":""legacy""}";
            Assert.IsTrue(CampaignSaveSerializer.Deserialize(old, out var loaded, out var summary));
            Assert.AreEqual(1, summary.SaveVersion);
            Assert.AreEqual(2, loaded.CurrentStageId);
            Assert.AreEqual(11, loaded.CampaignXpCap);
            Assert.AreEqual(3, loaded.RosterState.Convoy.GetWeaponCount(1002));
            Assert.AreEqual(0, loaded.Gold);
            Assert.IsEmpty(loaded.UnlockedCardIds);
            Assert.IsFalse(ContainsRescue(new PrepSessionState(Config.Stage.Get(2), rosterState: loaded.RosterState)));
        }

        [Test]
        public void Prep_LockedRescueCannotSneakInThroughASavedPreset()
        {
            var stage = Config.Stage.Get(3);
            var prep = new PrepSessionState(stage);
            var edited = prep.CurrentCustomCardIds.ToArray();
            edited[edited.Length - 1] = 2051;
            prep.PresetStore.SavePreset(prep.CommanderId, edited);
            var restored = new PrepSessionState(stage, prep.PresetStore);
            Assert.IsFalse(restored.CanStartBattle(out _));
            Assert.IsTrue(restored.CurrentValidation.IssuesByCardId.ContainsKey(2051));
            Assert.Throws<InvalidOperationException>(() => restored.BuildFinalBattleContext(ChapterMap(stage), 7));
            restored.StripInvalidCards();
            CollectionAssert.DoesNotContain(restored.CurrentCustomCardIds, 2051);
        }

        private static bool ContainsRescue(PrepSessionState prep) =>
            prep.BuildAvailableCardFamilies().SelectMany(f => f.Variants).Any(v => v.Card.Id == 2051);

        #endregion

        #region Real chapter maps and command routes

        private static BattleMap ChapterMap(StageConfig stage)
        {
            if (stage.Id != 1)
            {
                Assert.IsTrue(ChapterMapCatalog.TryCreateBuiltInMap(stage.MapAssetKey, out var builtIn));
                return builtIn;
            }

            // Chapter 1 is a serialized BattleMapConfig. Read its dimensions and placement list
            // directly so the offline runner checks the same terrain as the Unity scene.
            var yaml = File.ReadAllText(Path.Combine("Assets", "Datas", "BattleMaps", stage.MapAssetKey + ".asset"));
            int Dimension(string key) => int.Parse(Regex.Match(yaml, @"(?m)^\s*" + key + @":\s*(\d+)").Groups[1].Value);
            var map = new BattleMap(Dimension("width"), Dimension("height"));
            var tiles = Regex.Matches(yaml, @"gridPosition:\s*\{x:\s*(-?\d+),\s*y:\s*(-?\d+)\}\s*terrainType:\s*(\d+)");
            Assert.Greater(tiles.Count, 0);
            Assert.AreEqual(Regex.Matches(yaml, "gridPosition:").Count, tiles.Count);
            var used = new HashSet<GridCoord>();
            foreach (Match tile in tiles)
            {
                var p = At(int.Parse(tile.Groups[1].Value), int.Parse(tile.Groups[2].Value));
                Assert.IsTrue(used.Add(p), p.ToString());
                map.SetTerrain(p, (TerrainType)int.Parse(tile.Groups[3].Value));
            }
            return map;
        }

        private BattleUnit Launch(PrepSessionState prep)
        {
            Assert.IsTrue(prep.CanStartBattle(out var reason), reason);
            battle = prep.BuildFinalBattleContext(ChapterMap(prep.Stage), randomSeed: 7);
            commands = new BattleCommandProcessor(battle);
            Assert.AreSame(prep.Stage, battle.Stage);
            Assert.AreEqual(prep.Stage.TurnLimit, battle.TurnLimit);
            return battle.Units.AllUnits.Single(u => u.IsCommander);
        }

        // Independent terrain flood fill, ignoring units that can move or be defeated.
        private static HashSet<GridCoord> ConnectedTiles(BattleMap map, GridCoord origin)
        {
            var seen = new HashSet<GridCoord> { origin };
            var pending = new Queue<GridCoord>();
            pending.Enqueue(origin);
            while (pending.Count > 0)
            {
                var p = pending.Dequeue();
                foreach (var q in new[] { At(p.x + 1, p.y), At(p.x - 1, p.y), At(p.x, p.y + 1), At(p.x, p.y - 1) })
                    if (map.IsWalkable(q) && seen.Add(q)) pending.Enqueue(q);
            }
            return seen;
        }

        [TestCase(1, BattleObjectiveKind.DefeatBoss)]
        [TestCase(2, BattleObjectiveKind.Rout)]
        [TestCase(3, BattleObjectiveKind.Seize)]
        [TestCase(4, BattleObjectiveKind.Defend)]
        [TestCase(5, BattleObjectiveKind.Escape)]
        public void Chapters_RealDeploymentsGridIntegrityAndObjectiveReachability(int chapter, BattleObjectiveKind goal)
        {
            var stage = Config.Stage.Get(chapter);
            var prep = new PrepSessionState(stage);
            var leader = Launch(prep);
            var map = battle.Map;
            Assert.AreEqual(goal, battle.Objective.Kind);
            Assert.AreEqual(stage.MaxDeployCount + stage.EnemySpawns.Count, battle.Units.AllUnits.Count);
            Assert.AreEqual(stage.DefaultCommanderId, leader.CharacterConfigId);
            var reachable = ConnectedTiles(map, leader.CurGrid);
            var occupied = new HashSet<GridCoord>();
            void Check(int x, int y)
            {
                var p = At(x, y);
                Assert.IsTrue(map.IsInside(p), $"Off map {p}");
                Assert.IsTrue(map.IsWalkable(p), $"Blocked tile {p}");
                Assert.IsTrue(occupied.Add(p), $"Overlapping tiles at {p}");
                Assert.IsTrue(reachable.Contains(p), $"Disconnected from {leader.CurGrid} at {p}");
            }
            void Zone(int minX, int minY, int maxX, int maxY)
            {
                Assert.IsTrue(map.IsInside(minX, minY) && map.IsInside(maxX, maxY));
                Assert.IsTrue(reachable.Any(p => p.x >= minX && p.x <= maxX && p.y >= minY && p.y <= maxY));
            }
            foreach (var g in stage.PlayerSpawnGrids.Concat(stage.SeizeGrids).Concat(stage.DefendGrids).Concat(stage.EscapeGrids))
                Check(g.X, g.Y);
            foreach (var spawn in stage.EnemySpawns) Check(spawn.X, spawn.Y);
            foreach (var point in stage.Interactables) Check(point.X, point.Y);
            foreach (var wave in stage.Reinforcements)
            {
                Check(wave.Spawn.X, wave.Spawn.Y);
                if (wave.TriggerKind == Trigger.OnEnterZone)
                    Zone(wave.ZoneMinX, wave.ZoneMinY, wave.ZoneMaxX, wave.ZoneMaxY);
                else Assert.Greater(wave.TriggerTurn, 0);
            }
            foreach (var dialogue in stage.Dialogues.Where(d => d.TriggerKind == Dialogue.EnterZone))
                Zone(dialogue.ZoneMinX, dialogue.ZoneMinY, dialogue.ZoneMaxX, dialogue.ZoneMaxY);
            foreach (var id in stage.Interactables.Select(p => p.DialogueEventId)
                         .Concat(stage.Reinforcements.Select(r => r.DialogueEventId)).Where(id => id != 0))
                Assert.AreEqual(1, stage.Dialogues.Count(d => d.EventId == id));
            foreach (var u in battle.Units.AllUnits)
            {
                Assert.AreSame(u, battle.Units.GetUnitByGrid(u.CurGrid));
                Assert.IsTrue(map.CanEnter(u.CurGrid, u.MovementType));
            }
            Assert.Greater(battle.Objective.GetProgress(battle).Required, 0);
            if (goal == BattleObjectiveKind.Seize) Assert.IsNotEmpty(stage.SeizeGrids);
            if (goal == BattleObjectiveKind.Defend) Assert.IsNotEmpty(stage.DefendGrids);
            if (goal == BattleObjectiveKind.Escape) Assert.IsNotEmpty(stage.EscapeGrids);
            Ongoing();
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void Chapters_RealAiEntireFirstPhaseAndRewind(int chapter)
        {
            var prep = new PrepSessionState(Config.Stage.Get(chapter));
            var leader = Launch(prep);
            var initial = BattleSnapshotService.Capture(battle);
            EndPhase();
            var actors = new HashSet<UnitId>();
            var ai = new EnemyPhaseCoordinator();
            while (ai.TrySelectNextAction(battle, out var plan))
            {
                Assert.IsTrue(actors.Add(plan.UnitId));
                ExecutePlan(plan);
            }
            Assert.AreEqual(prep.Stage.EnemySpawns.Count, actors.Count);
            EndPhase();
            Assert.AreEqual(2, battle.Turns.TurnNumber);
            Rewind(0);
            AssertUnchanged(leader, initial);
            Assert.AreEqual(BattlePhase.PlayerPhase, battle.Turns.CurrentPhase);
            Assert.AreEqual(1, battle.Turns.TurnNumber);
        }

        // Scripted objective routes isolate the win conditions. Enemy action selection is
        // exercised separately above. All movement, combat and phase changes use commands.
        private void Advance(BattleUnit unit, int x, int y)
        {
            Run(new MoveAndWaitCommand(unit.Id, At(x, y)));
            NextTurn();
        }

        private BattleCommandResult ClearBlocker(BattleUnit attacker, GridCoord enemyGrid, GridCoord attackFrom)
        {
            var enemy = battle.Units.GetUnitByGrid(enemyGrid);
            Assert.IsNotNull(enemy, enemyGrid.ToString());
            Assert.AreEqual(Faction.Enemy, enemy.Fac);
            int slot = attacker.IsCommander
                ? attacker.Inventory.ToList().FindIndex(i => i.Weapon?.ConfigWeaponId == 1099)
                : attacker.EquippedWeaponIndex;
            Assert.GreaterOrEqual(slot, 0);
            for (int i = 0; i < 8; ++i)
            {
                var hit = Run(new MoveAndAttackCommand(attacker.Id, enemy.Id, attackFrom, slot));
                Assert.IsTrue(attacker.IsOnBoard, $"Attacker fell at {attackFrom} fighting {enemyGrid}");
                if (enemy.IsDead) return hit;
                NextTurn();
            }
            throw new AssertionException($"Blocker at {enemyGrid} survived eight rounds.");
        }

        [Test]
        public void Chapter1_NoInteractablesCannotGrantCapBeforeVictory()
        {
            var campaign = CampaignProgressState.CreateNewCampaign();
            var prep = new PrepSessionState(Config.Stage.Get(1), rosterState: campaign.RosterState);
            Launch(prep);
            Ongoing();
            Assert.IsEmpty(Events.Interactables);
            int cap = campaign.CampaignXpCap;
            string before = CampaignData(campaign);
            // Regression boundary for the legacy no-interactables exception: this is a
            // fully initialized chapter, with its living boss and no victory recorded.
            Assert.IsTrue(battle.Units.AllUnits.Any(u => u.IsBoss && u.IsOnBoard));
            try { Settle(campaign, prep); }
            catch (InvalidOperationException) { /* Refusing the request is valid. */ }
            Assert.AreEqual(cap, campaign.CampaignXpCap, $"Campaign advanced to stage {campaign.CurrentStageId}");
            Assert.AreEqual(before, CampaignData(campaign));
        }

        [Test]
        public void Chapter1_MageCanReachAndDefeatBossAcrossThePass()
        {
            Launch(new PrepSessionState(Config.Stage.Get(1)));
            var mage = battle.Units.AllUnits.Single(u => u.CharacterConfigId == 1003);
            Advance(mage, 5, 2);
            Advance(mage, 6, 4);
            Ended(ClearBlocker(mage, At(9, 6), At(7, 6)), BattleOutcomeReason.BossDefeated);
        }

        [Test]
        public void Chapter2_RoutIncludesTheThirdTurnReinforcement()
        {
            var leader = Launch(new PrepSessionState(Config.Stage.Get(2)));
            var mage = battle.Units.AllUnits.Single(u => u.CharacterConfigId == 1003);
            Advance(mage, 4, 3);
            ClearBlocker(mage, At(7, 2), At(6, 3));
            NextTurn();
            ClearBlocker(mage, At(9, 1), At(9, 2));
            NextTurn();
            Advance(leader, 4, 2);
            Advance(leader, 7, 3);
            ClearBlocker(leader, At(8, 4), At(8, 3));
            NextTurn();
            ClearBlocker(leader, At(9, 5), At(9, 4));
            NextTurn();
            ClearBlocker(mage, At(10, 4), At(8, 4));
            NextTurn();
            ClearBlocker(mage, At(7, 6), At(8, 5));
            NextTurn();
            ClearBlocker(mage, At(9, 7), At(9, 6));
            Ongoing();
            Assert.AreEqual(7, battle.Objective.GetProgress(battle).Completed);
            Assert.AreEqual(8, battle.Objective.GetProgress(battle).Required);
            NextTurn();
            Ended(ClearBlocker(mage, Spawned().CurGrid, At(9, 6)), BattleOutcomeReason.AllEnemiesDefeated);
        }

        [Test]
        public void Chapter3_RealChestToSeizeToSaveToNextDeck()
        {
            var campaign = CampaignProgressState.CreateNewCampaign(3);
            var prep = new PrepSessionState(Config.Stage.Get(3), campaign.PresetStore, rosterState: campaign.RosterState);
            Assert.IsFalse(ContainsRescue(prep));
            Assert.IsFalse(prep.TryAddOrUpgradeCard(2051, out _, out _));
            var leader = Launch(prep);
            var chest = Events.Interactables.Single(p => p.Config.RewardId == 2051);
            var opener = battle.Units.GetUnitByGrid(At(2, 3));
            Assert.IsFalse(Cards.Hand.Concat(Cards.DrawPile).Any(c => c.Profile.ConfigId == 2051));
            Run(new MoveAndInteractCommand(opener.Id, chest.Grid, chest.Id));
            Assert.AreEqual(1, Cards.Hand.Count(c => c.Profile.ConfigId == 2051));
            Assert.IsFalse(Cards.DrawPile.Any(c => c.Profile.ConfigId == 2051));
            Assert.IsFalse(ContainsRescue(prep));
            Assert.IsEmpty(campaign.UnlockedCardIds);
            ClearBlocker(leader, At(5, 3), At(4, 3));
            NextTurn();
            Advance(leader, 8, 4);
            Assert.IsTrue(Spawned().HasActed);
            Advance(leader, 12, 5);
            Ended(Run(new MoveAndSeizeCommand(leader.Id, At(12, 4))), BattleOutcomeReason.Seized);
            Assert.IsTrue(Events.DialogueLog.Any(d => d.TriggerKind == Dialogue.SeizeVictory));
            var report = Settle(campaign, prep);
            Assert.AreEqual(4, report.NextStageId);
            CollectionAssert.AreEqual(new[] { 2051 }, report.NewlyUnlockedCardIds);
            Assert.IsTrue(ContainsRescue(prep));
            Assert.IsTrue(CampaignSaveSerializer.Deserialize(CampaignSaveSerializer.Serialize(campaign), out var saved, out _));
            var next = new PrepSessionState(Config.Stage.Get(saved.CurrentStageId), saved.PresetStore,
                saved.CampaignXpCap, saved.RosterState);
            Assert.IsTrue(ContainsRescue(next));
            Assert.IsTrue(next.TryRemoveCard(next.CurrentCustomCardIds.Last()));
            Assert.IsTrue(next.TryAddOrUpgradeCard(2051, out _, out var feedback), feedback);
            next.StripInvalidCards();
            CollectionAssert.Contains(next.CurrentCustomCardIds, 2051);
            Launch(next);
            Assert.AreEqual(1, Cards.Hand.Concat(Cards.DrawPile).Count(c => c.Profile.ConfigId == 2051));
        }

        [Test]
        public void Chapter4_BothReinforcementsSpawnBeforeHoldAtEndOfSix()
        {
            Launch(new PrepSessionState(Config.Stage.Get(4)));
            for (int turn = 1; turn <= 6; ++turn)
            {
                Assert.AreEqual(turn, battle.Turns.TurnNumber);
                Ongoing();
                EndPhase();
                Assert.AreEqual(turn < 3 ? 0 : turn < 5 ? 1 : 2,
                    Events.Reinforcements.Count(r => r.Status == ReinforcementStatus.Spawned));
                Ongoing();
                var result = EndPhase();
                if (turn == 6) Ended(result, BattleOutcomeReason.DefenseHeld);
            }
            Assert.AreEqual(7, battle.Turns.TurnNumber);
            CollectionAssert.AreEqual(new[] { 4001, 4002 }, Events.DialogueLog.Select(d => d.EventId));
        }

        [Test]
        public void Chapter5_ThroughChokeToExitAndPursuitSpawn()
        {
            var leader = Launch(new PrepSessionState(Config.Stage.Get(5)));
            ClearBlocker(leader, At(5, 5), At(4, 5));
            NextTurn();
            Advance(leader, 8, 5);
            Assert.AreEqual(2, Events.Reinforcements.Count(r => r.Status == ReinforcementStatus.Spawned));
            Assert.AreEqual(At(0, 4), Spawned().CurGrid);
            Assert.AreEqual(At(0, 5), Spawned(1).CurGrid);
            Advance(leader, 10, 3);
            Ended(Run(new MoveAndEscapeCommand(leader.Id, At(13, 4))), BattleOutcomeReason.Escaped);
            Assert.AreEqual(4, battle.Units.AllUnits.Count(u => u.WasAbandonedOnEscape));
            Assert.AreEqual(BonusObjectiveStatus.Failed, LiveBonus.Status);
        }

        #endregion
    }
}
