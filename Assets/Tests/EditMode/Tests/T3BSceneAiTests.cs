using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FE.Core;
using FE.Core.Config;
using Luban.SimpleJSON;
using NUnit.Framework;
using ActionType = FE.Core.EnemyActionType;
using Bonus = FE.Core.Config.StageBonusObjectiveTypeCfg;
using Goal = FE.Core.Config.StageObjectiveTypeCfg;
using Kind = FE.Core.Config.StageInteractableKindCfg;
using MapEvent = FE.Core.EnemyMapEventKind;
using Move = FE.Core.EnemyAiMovePolicy;
using Policy = FE.Core.EnemyAiActionPolicy;
using Reward = FE.Core.Config.StageRewardKindCfg;
using State = FE.Core.MapInteractableStatus;

namespace FE.Tests
{
    public sealed class T3BSceneAiTests
    {
        private const int Chest = 71;
        private const int Village = 82;
        private const int Rescue = 2051;
        private const int Sword = 1010;
        private const int Potion = 1;
        private readonly EnemyPhaseCoordinator ai = new EnemyPhaseCoordinator();
        private string template;
        private BattleContext battle;
        private BattleCommandProcessor commands;
        private BattleMapEventState Events => battle.MapEvents;
        private BattleLootLedger Loot => Events.Loot;
        private BattleCardController Cards => battle.Cards;
        private IReadOnlyList<EnemyMapEvent> Log => Events.EnemyActionLog;
        private BonusObjectiveResult CurrentBonus =>
            BonusObjectiveEvaluator.Evaluate(battle, battle.Stage, commands.RewindCount);

        [OneTimeSetUp]
        public void LoadTables()
        {
            Config.LoadAll(name =>
            {
                string json = File.ReadAllText(Path.Combine("Assets", "Resources", "ConfigData", name + ".json"));
                if (name == "tbstage")
                    template = JSON.Parse(json).Children.Single(row => row["id"].AsInt == 1).ToString();
                return json;
            });
        }

        [OneTimeTearDown]
        public void ClearTables() => Config.Clear();

        private static GridCoord At(int x, int y = 0) => new GridCoord(x, y);
        private static GridCoordCfg Tile(int x, int y = 0) =>
            new GridCoordCfg(new JSONObject { ["x"] = x, ["y"] = y });

        // Use fresh beans for synthetic maps. No shared table rows are edited.
        private StageConfig Stage(Goal goal = Goal.Rout, Bonus bonus = Bonus.AllChestsOpened, int limit = 0)
        {
            var row = JSON.Parse(template);
            row["objectiveType"] = (int)goal;
            row["objectiveParam"] = 9;
            row["turnLimit"] = limit;
            row["bonusObjectiveType"] = (int)bonus;
            if (goal == Goal.Escape) row["escapeRuleMode"] = (int)StageEscapeModeCfg.AllUnitsAnyOrder;
            row["bonusObjectiveDesc"] = "";
            foreach (string key in new[] { "interactables", "reinforcements", "dialogues", "enemyEscapeGrids",
                         "defendGrids", "seizeGrids", "escapeGrids", "rewardWeaponIds", "rewardItemIds" })
                row[key] = new JSONArray();
            var stage = new StageConfig(row);
            if (goal == Goal.Seize) stage.SeizeGrids.Add(Tile(9, 3));
            return stage;
        }

        private static void Point(StageConfig stage, int x, int y = 0, int id = Chest,
            Kind kind = Kind.Chest, Reward reward = Reward.Gold, int rewardId = 0, int amount = 1,
            Reward second = Reward.None, int secondId = 0, int secondAmount = 1, bool unlock = true)
        {
            stage.Interactables.Add(new StageInteractableConfig(new JSONObject
            {
                ["stageId"] = stage.Id, ["id"] = id, ["kind"] = (int)kind, ["title"] = "Reward",
                ["x"] = x, ["y"] = y, ["rewardKind"] = (int)reward, ["rewardId"] = rewardId,
                ["rewardAmount"] = amount, ["secondaryRewardKind"] = (int)second,
                ["secondaryRewardId"] = secondId, ["secondaryRewardAmount"] = secondAmount,
                ["alsoUnlockCardInCampaign"] = unlock, ["dialogueEventId"] = 0
            }));
        }

        private static BattleUnit Unit(int id, GridCoord grid, Policy? policy = null, int move = 3,
            int hp = 20, int attack = 8, int defense = 0, int range = 1, Move movement = Move.Aggressive,
            int activate = 0, int potions = 0, int healThreshold = 0, int[] passives = null)
        {
            var weapon = new WeaponProfile("Sword", WeaponCategory.Sword, DamageType.Physical, 0, 0, 0, 1, range);
            var inventory = new List<InventoryItemEntry> { InventoryItemEntry.FromWeapon(weapon) };
            for (int i = 0; i < potions; i++)
                inventory.Add(InventoryItemEntry.FromConsumable(
                    LubanBattleFactory.CreateConsumableProfile(Config.Item.Get(Potion))));
            var profile = policy.HasValue ? new EnemyAiProfile(policy.Value, movement,
                aiActivateTurn: activate, recoveryThresholdPercent: healThreshold) : null;
            return new BattleUnit(new UnitId(id), policy.HasValue ? Faction.Enemy : Faction.Player,
                "Unit " + id, 1, new UnitClassProfile("Soldier", WeaponCategory.Sword, move), weapon,
                new UnitStats(hp, attack, defense, 0, 0, 100, 0), grid, initialInventory: inventory,
                isCommander: id == 1, personalPassiveIds: passives, aiProfile: profile);
        }

        private static BattleUnit Leader() => LubanBattleFactory.CreateBattleUnit(new UnitId(1), Faction.Player,
            new LubanUnitDeployment(1001, At(9, 3), isCommander: true));

        private static BattleCardController Deck(bool discard = false) =>
            new BattleCardController(new BattleCardRules(6, 1, 6, discard),
                Enumerable.Repeat(LubanBattleFactory.CreateCardProfile(Config.Card.Get(1)), 12));

        private void Start(StageConfig stage, params BattleUnit[] units) =>
            StartOn(stage, new BattleMap(10, 4), null, units);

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
            Assert.IsTrue(result.IsSuccess, $"Turn {battle.Turns.TurnNumber} {command.GetType().Name} {result.ErrorMessage}");
            return result;
        }

        private void Reject(IBattleCommand command)
        {
            int before = commands.History.Count;
            Assert.IsFalse(commands.Execute(command).IsSuccess, command.GetType().Name);
            Assert.AreEqual(before, commands.History.Count);
        }

        private BattleCommandResult End() => Run(new EndPhaseCommand());

        private void NextEnemyTurn()
        {
            Assert.AreEqual(BattlePhase.EnemyPhase, battle.Turns.CurrentPhase);
            End();
            End();
            Assert.AreEqual(BattlePhase.EnemyPhase, battle.Turns.CurrentPhase);
        }

        private EnemyActionPlan Next()
        {
            Assert.IsTrue(ai.TrySelectNextAction(battle, out var plan), "Expected another enemy action");
            return plan;
        }

        private BattleCommandResult Act(BattleUnit actor, ActionType type, GridCoord destination,
            BattleUnit target = null)
        {
            var plan = Next();
            Assert.AreEqual(actor.Id, plan.UnitId);
            Assert.AreEqual(type, plan.ActionType, $"Turn {battle.Turns.TurnNumber}, destination {plan.Destination}");
            Assert.AreEqual(destination, plan.Destination);
            Assert.AreEqual(target?.Id, plan.TargetUnitId);
            return Run(plan.CreateCommand());
        }

        private void Rewind(int index)
        {
            int before = commands.RewindCount;
            Assert.IsTrue(commands.TryRewindToBefore(index));
            Assert.AreEqual(index, commands.History.Count);
            Assert.AreEqual(before + 1, commands.RewindCount);
        }

        private void Outcome(BattleOutcomeReason reason, BattleOutcomeType type = BattleOutcomeType.PlayerVictory)
        {
            Assert.AreEqual(BattlePhase.BattleEnded, battle.Turns.CurrentPhase);
            Assert.AreEqual(type, battle.Turns.CurrentOutcome.OutcomeType);
            Assert.AreEqual(reason, battle.Turns.CurrentOutcome.Reason);
            Assert.IsFalse(ai.TrySelectNextAction(battle, out _));
        }

        private void CheckPoint(int id, State expected) =>
            Assert.AreEqual(expected, Events.GetInteractable(id).Status, $"Point {id}");

        private void EmptyLoot()
        {
            Assert.AreEqual(0, Loot.EarnedGold);
            Assert.AreEqual(0, Loot.PendingBonusXpCap);
            Assert.IsEmpty(Loot.PendingConvoyWeapons);
            Assert.IsEmpty(Loot.PendingConvoyItems);
            Assert.IsEmpty(Loot.PendingUnlockedCardIds);
        }

        private void CheckEvent(int index, MapEvent kind, BattleUnit actor, int? point, int turn,
            GridCoord grid, BattleUnit killer = null)
        {
            var entry = Log[index];
            Assert.AreEqual(kind, entry.Kind);
            Assert.AreEqual(actor.Id, entry.EnemyUnitId);
            Assert.AreEqual(point, entry.InteractableId);
            Assert.AreEqual(turn, entry.TurnNumber);
            Assert.AreEqual(grid, entry.Grid);
            Assert.AreEqual(killer?.Id, entry.KillerUnitId);
        }

        private void Stolen(BattleUnit thief, int id = Chest)
        {
            Assert.IsTrue(thief.IsOnBoard);
            Assert.IsFalse(thief.IsEscaped);
            CollectionAssert.AreEqual(new[] { id }, thief.StolenChestIds);
            CheckPoint(id, State.Stolen);
            Assert.AreEqual(BonusObjectiveStatus.InProgress, CurrentBonus.Status);
        }

        private void Recovered(BattleUnit thief, BattleUnit killer = null)
        {
            Assert.IsTrue(thief.IsDead);
            Assert.IsFalse(thief.IsEscaped);
            Assert.IsEmpty(thief.StolenChestIds);
            Assert.IsFalse(battle.Units.IsOccupied(thief.CurGrid));
            CheckPoint(Chest, State.Claimed);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, CurrentBonus.Status);
            Assert.AreEqual(1, CurrentBonus.Completed);
            Assert.AreEqual(2, Log.Count);
            CheckEvent(1, MapEvent.ChestRecovered, thief, Chest, battle.Turns.TurnNumber, thief.CurGrid, killer);
        }

        #region Assignment, target selection and activation

        [Test]
        public void Thief_OneChestOnly_RunsPastSecondChestToNearestReachableExit()
        {
            var stage = Stage();
            Point(stage, 3, 1, Chest + 1);
            Point(stage, 2, 1);
            stage.EnemyEscapeGrids.Add(Tile(9, 1));
            stage.EnemyEscapeGrids.Add(Tile(0, 1)); // Shorter, across a solid wall.
            stage.EnemyEscapeGrids.Add(Tile(7, 1));
            var thief = Unit(10, At(2, 2), Policy.LootAndEscape, move: 3);
            var bait = Unit(1, At(5, 2), hp: 1);
            var map = new BattleMap(10, 3);
            for (int y = 0; y < map.Height; y++) map.SetTerrain(At(1, y), TerrainType.Wall);
            StartOn(stage, map, null, bait, thief);
            End();
            Act(thief, ActionType.StealChest, At(2, 1));
            Stolen(thief);
            CheckEvent(0, MapEvent.ChestStolen, thief, Chest, 1, At(2, 1));
            Assert.AreEqual(BattleHistoryActionType.StealChest, commands.History.Entries.Last().PrimaryActionType);
            NextEnemyTurn();
            Reject(new EnemyStealChestCommand(thief.Id, At(3, 1)));
            Act(thief, ActionType.Move, At(5, 1));
            Stolen(thief);
            NextEnemyTurn();
            Act(thief, ActionType.Escape, At(7, 1));
            Assert.AreEqual(1, bait.CurHP);
            Assert.AreEqual(BattleHistoryActionType.EnemyEscape, commands.History.Entries.Last().PrimaryActionType);
            CheckPoint(Chest + 1, State.Intact);
            CheckPoint(Chest, State.Lost);
            CheckEvent(1, MapEvent.Escaped, thief, Chest, 3, At(7, 1));
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            Assert.IsTrue(thief.IsEscaped);
            EmptyLoot();
        }

        [TestCase(Goal.Rout, BattleOutcomeReason.AllEnemiesDefeated)]
        [TestCase(Goal.Defend, BattleOutcomeReason.DefenseHeld)]
        public void LastEnemy_CarryingLootEscapes_ClearsMapButIsNotAKill(Goal goal, BattleOutcomeReason reason)
        {
            var stage = Stage(goal);
            if (goal == Goal.Defend) stage.DefendGrids.Add(Tile(8));
            Point(stage, 1, reward: Reward.CardToHand, rewardId: Rescue, second: Reward.Gold, secondAmount: 410);
            stage.EnemyEscapeGrids.Add(Tile(3));
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            Start(stage, Leader(), thief);
            End();
            Act(thief, ActionType.StealChest, At(1));
            Stolen(thief);
            NextEnemyTurn();
            Act(thief, ActionType.Escape, At(3));
            Outcome(reason);
            Assert.IsTrue(thief.IsEscaped);
            Assert.IsFalse(thief.IsOnBoard || thief.IsDead || thief.CanAct);
            Assert.IsEmpty(thief.StolenChestIds);
            Assert.IsFalse(battle.Units.IsOccupied(At(3)));
            CheckPoint(Chest, State.Lost);
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            Assert.IsEmpty(Cards.Hand);
            EmptyLoot();
            var summary = BattleResultSummaryQuery.Create(battle, 0);
            Assert.AreEqual(1, summary.TotalEnemies);
            Assert.AreEqual(0, summary.DefeatedEnemies);
            var campaign = CampaignProgressState.CreateNewCampaign();
            var report = Settle(campaign);
            Assert.AreEqual(0, report.DefeatedEnemies);
            Assert.AreEqual(0, report.EarnedGold);
            Assert.IsEmpty(report.NewlyUnlockedCardIds);
        }

        [Test]
        public void Thief_PlayerClaimedEveryChest_EmptyEscapePreservesBonusAndRout()
        {
            var stage = Stage();
            Point(stage, 1, 1, amount: 37);
            Point(stage, 3, 1, Chest + 1, amount: 51);
            stage.EnemyEscapeGrids.Add(Tile(3));
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            var leader = Unit(1, At(1, 2));
            var ally = Unit(2, At(3, 2));
            Start(stage, leader, ally, thief);
            Run(new MoveAndInteractCommand(leader.Id, At(1, 1), Chest));
            Run(new MoveAndInteractCommand(ally.Id, At(3, 1), Chest + 1));
            Assert.AreEqual(BonusObjectiveStatus.Achieved, CurrentBonus.Status);
            End();
            Act(thief, ActionType.Escape, At(3));
            Outcome(BattleOutcomeReason.AllEnemiesDefeated);
            CheckEvent(0, MapEvent.Escaped, thief, null, 1, At(3));
            Assert.AreEqual(1, Log.Count);
            Assert.IsTrue(thief.IsEscaped);
            Assert.AreEqual(2, CurrentBonus.Completed);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, CurrentBonus.Status);
            Assert.AreEqual(88, Loot.EarnedGold);
        }

        [TestCase(Move.Guard1Turn)]
        [TestCase(Move.ActivateOnTurn)]
        public void Thief_WaitsUntilGuardContactOrActivationTurn_ThenStealsAndLeaves(Move movement)
        {
            var stage = Stage();
            Point(stage, 2);
            stage.EnemyEscapeGrids.Add(Tile(4));
            var thief = Unit(10, At(0), Policy.LootAndEscape, move: 2, movement: movement, activate: 2);
            var leader = Unit(1, At(5, 1), move: 4);
            Start(stage, leader, thief);
            End();
            Assert.IsFalse(thief.IsAiAggroActivated);
            Reject(new EnemyStealChestCommand(thief.Id, At(2)));
            Act(thief, ActionType.Wait, At(0));
            CheckPoint(Chest, State.Intact);
            Assert.IsEmpty(Log);
            End();
            if (movement == Move.Guard1Turn) Run(new MoveAndWaitCommand(leader.Id, At(1, 1)));
            End();
            Assert.IsTrue(thief.IsAiAggroActivated);
            Act(thief, ActionType.StealChest, At(2));
            Stolen(thief);
            NextEnemyTurn();
            Act(thief, ActionType.Escape, At(4));
            Assert.IsTrue(thief.IsEscaped);
            Assert.AreEqual(20, leader.CurHP);
            Rewind(0);
            Assert.IsFalse(thief.IsAiAggroActivated);
            Assert.IsFalse(thief.IsEscaped);
            Assert.IsEmpty(Log);
        }

        [TestCase(Policy.LootAndEscape)]
        [TestCase(Policy.RazeVillage)]
        public void Runner_IgnoresGuaranteedKillUntilNoProgressThenClearsBlocker(Policy policy)
        {
            var stage = Stage();
            Point(stage, 6, kind: policy == Policy.RazeVillage ? Kind.Village : Kind.Chest);
            var runner = Unit(10, At(1), policy, move: 2, range: 3);
            var bait = Unit(1, At(0), hp: 1);
            var blocker = Unit(2, At(4), attack: 0, hp: 6);
            StartOn(stage, new BattleMap(7, 1), null, runner, bait, blocker);
            End();
            Act(runner, ActionType.Move, At(3));
            Assert.AreEqual(6, blocker.CurHP);
            Assert.AreEqual(1, bait.CurHP);
            NextEnemyTurn();
            Act(runner, ActionType.Attack, At(3), blocker);
            Assert.IsTrue(blocker.IsDead);
            Assert.AreEqual(1, bait.CurHP);
            NextEnemyTurn();
            Act(runner, ActionType.Move, At(5));
            NextEnemyTurn();
            bool thief = policy == Policy.LootAndEscape;
            Act(runner, thief ? ActionType.StealChest : ActionType.RazeVillage, At(6));
            CheckPoint(Chest, thief ? State.Stolen : State.Destroyed);
        }

        [TestCase(Policy.LootAndEscape)]
        [TestCase(Policy.RazeVillage)]
        [TestCase(Policy.RushDefendPoint)]
        public void Runner_NearestByPathCost_DetoursAroundWallAndIgnoresRoadsideKill(Policy policy)
        {
            bool rush = policy == Policy.RushDefendPoint;
            bool village = policy == Policy.RazeVillage;
            var stage = Stage(rush ? Goal.Defend : Goal.Rout,
                village ? Bonus.AllVillagesSaved : Bonus.AllChestsOpened);
            if (rush)
            {
                stage.DefendGrids.Add(Tile(6));
                stage.DefendGrids.Add(Tile(3));
            }
            else
            {
                var kind = village ? Kind.Village : Kind.Chest;
                Point(stage, 6, id: 91, kind: kind);
                Point(stage, 3, kind: kind, amount: 500);
            }
            var map = new BattleMap(8, 3);
            map.SetTerrain(At(2), TerrainType.Wall);
            var actor = Unit(10, At(1), policy, move: 2);
            var bait = Unit(1, At(0), hp: 1);
            StartOn(stage, map, null, actor, bait);
            End();
            Act(actor, ActionType.Move, At(2, 1));
            Assert.AreEqual(1, bait.CurHP);
            NextEnemyTurn();
            Act(actor, rush ? ActionType.Move : village ? ActionType.RazeVillage : ActionType.StealChest, At(3));
            if (rush)
            {
                Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
                return;
            }
            CheckPoint(91, State.Intact);
            if (!village)
            {
                Stolen(actor);
                return;
            }
            CheckPoint(Chest, State.Destroyed);
            CheckEvent(0, MapEvent.VillageDestroyed, actor, Chest, 2, At(3));
            Assert.AreEqual(BattleHistoryActionType.RazeVillage, commands.History.Entries.Last().PrimaryActionType);
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            End();
            EmptyLoot();
        }

        [Test]
        public void Brigand_DestroyedVillageCannotBeVisitedEvenAfterKillingRaider()
        {
            var stage = Stage(Goal.Seize, Bonus.AllVillagesSaved);
            Point(stage, 2, id: Village, kind: Kind.Village, reward: Reward.Weapon, rewardId: Sword,
                second: Reward.Gold, secondAmount: 400);
            var raider = Unit(10, At(0), Policy.RazeVillage);
            var ally = Unit(2, At(3), attack: 30);
            var visitor = Unit(3, At(2, 1));
            Start(stage, Leader(), ally, visitor, raider);
            End();
            Act(raider, ActionType.RazeVillage, At(2));
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            End();
            Run(new MoveAndAttackCommand(ally.Id, raider.Id, ally.CurGrid));
            Assert.IsTrue(raider.IsDead);
            Reject(new MoveAndInteractCommand(visitor.Id, At(2), Village));
            CheckPoint(Village, State.Destroyed);
            Assert.AreEqual(1, visitor.Inventory.Count);
            Assert.IsFalse(visitor.HasActed);
            EmptyLoot();
            Run(new MoveAndSeizeCommand(new UnitId(1), At(9, 3)));
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            Assert.AreEqual(0, Settle(CampaignProgressState.CreateNewCampaign()).EarnedGold);
        }

        [TestCase(Policy.LootAndEscape, Goal.Rout)]
        [TestCase(Policy.RushDefendPoint, Goal.Defend)]
        [TestCase(Policy.RushDefendPoint, Goal.Rout)]
        [TestCase(Policy.RazeVillage, Goal.Rout)]
        public void NoAssignment_RevertsToOrdinaryAttack(Policy policy, Goal goal)
        {
            var actor = Unit(10, At(0), policy);
            var leader = Unit(1, At(4), attack: 0);
            Start(Stage(goal), leader, actor);
            End();
            Act(actor, ActionType.Attack, At(3), leader);
            Assert.AreEqual(12, leader.CurHP);
            Assert.IsEmpty(Log);
        }

        [TestCase(Policy.LootAndEscape, State.Intact)]
        [TestCase(Policy.LootAndEscape, State.Stolen)]
        [TestCase(Policy.RazeVillage, State.Intact)]
        [TestCase(Policy.RazeVillage, State.Claimed)]
        [TestCase(Policy.RazeVillage, State.Destroyed)]
        public void FocusFire_OnlyUnassignedActorsCanSupplyTheSecondLethalStrike(Policy policy, State status)
        {
            // Both swords can hit both targets. Each prefers 9 damage to the decoy over
            // 5 to the commander. Only a coordinated pair can kill the commander (10 HP).
            bool thief = policy == Policy.LootAndEscape;
            var stage = Stage();
            Point(stage, 1, 2, kind: thief ? Kind.Chest : Kind.Village);
            if (thief) stage.EnemyEscapeGrids.Add(Tile(1, 3));
            var focus = Unit(1, At(2, 1), hp: 10, defense: 4);
            var decoy = Unit(2, At(0, 1), hp: 40);
            var attacker = Unit(10, At(1), Policy.Attack, move: 0, attack: 9, range: 2);
            var runner = Unit(11, At(1, 2), policy, move: 0, attack: 9, range: 2);
            if (status == State.Claimed)
            {
                // Visit first, then move off the village before the pair can attack.
                runner = Unit(11, At(1, 3), policy, move: 1, attack: 9, range: 2);
                var visitor = Unit(3, At(0, 2), hp: 40, defense: 30);
                Start(stage, attacker, runner, focus, decoy, visitor);
                Run(new MoveAndInteractCommand(visitor.Id, At(1, 2), Chest));
                End();
                Run(new MoveAndWaitCommand(attacker.Id, attacker.CurGrid));
                Run(new MoveAndWaitCommand(runner.Id, runner.CurGrid));
                End();
                Run(new MoveAndWaitCommand(visitor.Id, At(4, 2)));
            }
            else Start(stage, runner, focus, decoy, attacker);
            End();
            if (status == State.Stolen || status == State.Destroyed)
            {
                Run(thief ? (IBattleCommand)new EnemyStealChestCommand(runner.Id, runner.CurGrid)
                          : new EnemyRazeVillageCommand(runner.Id, runner.CurGrid));
                NextEnemyTurn();
            }
            CheckPoint(Chest, status);
            Assert.IsTrue(battle.EnemyAiRules.CoordinatedLethal);
            bool assigned = status == State.Intact || status == State.Stolen;
            var first = Next();
            Assert.AreEqual(assigned ? decoy.Id : focus.Id, first.TargetUnitId);
            Assert.IsFalse(first.CanKill);
            Run(first.CreateCommand());
            var second = Next();
            if (assigned)
            {
                Assert.AreEqual(runner.Id, second.UnitId);
                Assert.AreEqual(10, focus.CurHP);
                Assert.AreEqual(status == State.Stolen ? ActionType.Attack :
                    thief ? ActionType.StealChest : ActionType.RazeVillage, second.ActionType);
                if (status == State.Stolen) Assert.AreEqual(decoy.Id, second.TargetUnitId);
            }
            else
            {
                Assert.AreEqual(focus.Id, second.TargetUnitId);
                Assert.IsTrue(second.CanKill);
                Run(second.CreateCommand());
                Assert.IsTrue(focus.IsDead);
            }
        }

        [Test]
        public void Thief_WoundedWithPotion_StillTakesOpenExitWithLoot()
        {
            var stage = Stage();
            Point(stage, 1);
            stage.EnemyEscapeGrids.Add(Tile(2));
            var thief = Unit(10, At(0), Policy.LootAndEscape, potions: 1, healThreshold: 50);
            Start(stage, Leader(), thief);
            End();
            Act(thief, ActionType.StealChest, At(1));
            thief.ApplyDamage(12);
            NextEnemyTurn();
            Act(thief, ActionType.Escape, At(2));
            Assert.IsTrue(thief.IsEscaped);
            Assert.AreEqual(3, thief.Inventory[1].RemainingUses);
        }

        private BattleSettlementReport Settle(CampaignProgressState campaign) =>
            BattleSettlementService.ApplyVictorySettlement(campaign,
                new PrepSessionState(battle.Stage, rosterState: campaign.RosterState), battle, commands.RewindCount);

        #endregion

        #region Defense points and hidden traps

        [Test]
        public void Rush_OpenPointOverridesAdjacentKillAndAnotherEnemyGuaranteedKill()
        {
            var stage = Stage(Goal.Defend);
            stage.DefendGrids.Add(Tile(5, 1));
            stage.DefendGrids.Add(Tile(3, 1));
            var victim = Unit(1, At(1, 2), hp: 1);
            var rusher = Unit(12, At(1, 1), Policy.RushDefendPoint, move: 4);
            var swordsman = Unit(10, At(0, 2), Policy.Attack);
            Start(stage, victim, swordsman, rusher);
            End();
            var result = Act(rusher, ActionType.Move, At(3, 1));
            Assert.IsFalse(result.AttackResult.HasValue);
            Assert.IsFalse(swordsman.HasActed);
            Assert.AreEqual(1, victim.CurHP);
            Assert.AreEqual(At(3, 1), rusher.CurGrid);
            Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
            Rewind(1);
            Assert.IsNull(Events.BreachedGrid);
            Assert.AreEqual(At(1, 1), rusher.CurGrid);
            Assert.AreEqual(At(3, 1), Next().Destination);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Rush_OutOfRange_OnlyAttacksFromFurthestAdvance(bool trap)
        {
            var stage = Stage(Goal.Defend);
            stage.DefendGrids.Add(Tile(8));
            stage.DefendGrids.Add(Tile(6));
            var rusher = Unit(10, At(0), Policy.RushDefendPoint, move: 3);
            var bait = Unit(1, At(0, 1), hp: 1);
            var target = Unit(2, At(3, 1), attack: 0);
            Start(stage, bait, target, rusher);
            End();
            var plan = Next();
            Assert.AreEqual(ActionType.Attack, plan.ActionType);
            Assert.AreEqual(target.Id, plan.TargetUnitId);
            Assert.AreEqual(At(3), plan.Destination);
            if (trap) HideTrapAndCompare(plan, At(2));
            var result = Run(plan.CreateCommand());
            Assert.AreEqual(trap, result.TrapTrigger.HasValue);
            Assert.AreEqual(!trap, result.AttackResult.HasValue);
            Assert.AreEqual(At(trap ? 2 : 3), rusher.CurGrid);
            Assert.AreEqual(1, bait.CurHP);
            Assert.AreEqual(trap ? 20 : 12, target.CurHP);
            Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
            if (!trap)
            {
                NextEnemyTurn();
                Act(rusher, ActionType.Move, At(6));
                Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Rush_OccupiedPoint_AttacksOccupantBeforeAnyBreach(bool lethalCounter)
        {
            var stage = Stage(Goal.Defend);
            stage.DefendGrids.Add(Tile(3));
            var guard = Unit(1, At(3), attack: lethalCounter ? 40 : 0);
            var rusher = Unit(10, At(0), Policy.RushDefendPoint, attack: 5);
            StartOn(stage, new BattleMap(4, 1), null, guard, rusher);
            End();
            var hit = Act(rusher, ActionType.Attack, At(2), guard);
            Assert.AreEqual(15, guard.CurHP);
            Assert.AreEqual(lethalCounter, hit.AttackResult.Value.AttackerDefeated);
            Assert.IsNull(Events.BreachedGrid);
            if (lethalCounter) Outcome(BattleOutcomeReason.DefenseHeld);
            else Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Rush_AttackFromDefenseTile_AdjudicatesAfterCounter(bool lethalCounter)
        {
            var stage = Stage(Goal.Defend);
            stage.DefendGrids.Add(Tile(2));
            var guard = Unit(1, At(3), attack: lethalCounter ? 25 : 1);
            var rusher = Unit(10, At(0), Policy.RushDefendPoint);
            Start(stage, guard, rusher);
            End();
            // Explicit T4 command: a freely choosing rusher would simply occupy this tile.
            var hit = Run(new MoveAndAttackCommand(rusher.Id, guard.Id, At(2)));
            Assert.AreEqual(12, guard.CurHP);
            Assert.AreEqual(lethalCounter, hit.AttackResult.Value.AttackerDefeated);
            Assert.AreEqual(!lethalCounter, battle.Units.IsOccupied(At(2)));
            if (lethalCounter) Outcome(BattleOutcomeReason.DefenseHeld);
            else Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
        }

        private void HideTrapAndCompare(EnemyActionPlan visible, GridCoord trap)
        {
            var rng = battle.BattleRandom.CaptureState().Value;
            battle.Map.SetOverlay(trap, TileOverlayType.Trap, Faction.Player, 0, 2, 20);
            var hidden = Next();
            Assert.AreEqual(visible, hidden, "A hidden snare changed the plan, score, weapon or actor.");
            Assert.AreEqual(rng, battle.BattleRandom.CaptureState().Value);
            Assert.IsTrue(battle.Map.TryGetOverlay(trap, out _));
        }

        private void CheckTrap(BattleCommandResult result, BattleUnit actor, GridCoord grid, bool lethal)
        {
            Assert.IsTrue(result.TrapTrigger.HasValue);
            var trap = result.TrapTrigger.Value;
            Assert.IsTrue(trap.Interrupted);
            Assert.AreEqual(actor.Id, trap.UnitId);
            Assert.AreEqual(2, trap.RootTurns);
            Assert.AreEqual(20, trap.DotPercentPerTurn);
            Assert.AreEqual(grid, trap.TrapGrid);
            Assert.AreEqual(grid, actor.CurGrid);
            Assert.IsFalse(battle.Map.TryGetOverlay(grid, out _));
            Assert.IsFalse(actor.IsEscaped || actor.CanAct);
            Assert.AreEqual(lethal, actor.IsDead);
            Assert.AreEqual(!lethal, battle.Units.IsOccupied(grid));
            Assert.AreEqual(lethal ? 0 : 16, actor.CurHP, "Exactly one immediate 20% tick");
            Assert.AreEqual(grid, commands.History.Entries.Last().Destination);
            if (!lethal)
            {
                Assert.IsTrue(actor.IsRooted);
                Assert.AreEqual(0, actor.Movement);
            }
        }

        [TestCase(Policy.LootAndEscape, 2, false)]
        [TestCase(Policy.LootAndEscape, 2, true)]
        [TestCase(Policy.LootAndEscape, 4, false)]
        [TestCase(Policy.LootAndEscape, 4, true)]
        [TestCase(Policy.RazeVillage, 2, false)]
        [TestCase(Policy.RazeVillage, 2, true)]
        [TestCase(Policy.RazeVillage, 4, false)]
        [TestCase(Policy.RazeVillage, 4, true)]
        [TestCase(Policy.RushDefendPoint, 2, false)]
        [TestCase(Policy.RushDefendPoint, 2, true)]
        [TestCase(Policy.RushDefendPoint, 4, false)]
        [TestCase(Policy.RushDefendPoint, 4, true)]
        public void HiddenTrap_RouteOrDestination_InterruptsBeforeMapAction(Policy policy, int x, bool lethal)
        {
            bool rush = policy == Policy.RushDefendPoint;
            bool village = policy == Policy.RazeVillage;
            var stage = Stage(rush ? Goal.Defend : Goal.Seize,
                village ? Bonus.AllVillagesSaved : Bonus.AllChestsOpened);
            if (rush) stage.DefendGrids.Add(Tile(4));
            else Point(stage, 4, kind: village ? Kind.Village : Kind.Chest);
            var runner = Unit(10, At(0), policy, move: 6);
            if (lethal) runner.ApplyDamage(16);
            Start(stage, Leader(), runner);
            End();
            var plan = Next();
            Assert.AreEqual(rush ? ActionType.Move : village ? ActionType.RazeVillage : ActionType.StealChest,
                plan.ActionType);
            Assert.AreEqual(At(4), plan.Destination);
            HideTrapAndCompare(plan, At(x)); // A safe, two-step-longer detour fits this turn.
            CheckTrap(Run(Next().CreateCommand()), runner, At(x), lethal);
            Assert.IsEmpty(runner.StolenChestIds);
            Assert.IsEmpty(Log);
            EmptyLoot();
            if (!rush)
            {
                CheckPoint(Chest, State.Intact);
                Assert.AreEqual(BonusObjectiveStatus.InProgress, CurrentBonus.Status);
            }
            else if (lethal) Outcome(BattleOutcomeReason.DefenseHeld);
            else if (x == 4) Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
            else Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
            Rewind(1);
            Assert.IsTrue(battle.Map.TryGetOverlay(At(x), out _));
            Assert.AreEqual(At(0), runner.CurGrid);
            Assert.AreEqual(lethal ? 4 : 20, runner.CurHP);
            Assert.IsFalse(runner.IsRooted);
            Assert.AreEqual(plan, Next());
        }

        [TestCase(3, true)]
        [TestCase(3, false)]
        [TestCase(5, true)]
        [TestCase(5, false)]
        public void EscapeTrap_NeverCommitsEscape_RecoversOnlyOnDeath(int x, bool lethal)
        {
            var stage = Stage();
            Point(stage, 1, reward: Reward.Weapon, rewardId: Sword, second: Reward.Item, secondId: Potion);
            stage.EnemyEscapeGrids.Add(Tile(5));
            var thief = Unit(10, At(0), Policy.LootAndEscape, move: 6);
            if (lethal) thief.ApplyDamage(16);
            Start(stage, Leader(), thief);
            End();
            Act(thief, ActionType.StealChest, At(1));
            NextEnemyTurn();
            var plan = Next();
            Assert.AreEqual(ActionType.Escape, plan.ActionType);
            Assert.AreEqual(At(5), plan.Destination);
            HideTrapAndCompare(plan, At(x));
            int before = commands.History.Count;
            CheckTrap(Run(Next().CreateCommand()), thief, At(x), lethal);
            Assert.IsFalse(Log.Any(e => e.Kind == MapEvent.Escaped));
            if (lethal)
            {
                Recovered(thief);
                CheckConvoy(1, 1);
                Outcome(BattleOutcomeReason.AllEnemiesDefeated);
            }
            else
            {
                Stolen(thief);
                Assert.AreEqual(1, Log.Count);
                EmptyLoot();
            }
            Rewind(before);
            Stolen(thief);
            Assert.AreEqual(1, Log.Count);
            EmptyLoot();
            Assert.IsTrue(battle.Map.TryGetOverlay(At(x), out _));
            CheckTrap(Run(Next().CreateCommand()), thief, At(x), lethal);
            if (lethal) CheckConvoy(1, 1);
        }

        [TestCase(2, 20)]
        [TestCase(3, 25)]
        public void Trap_ImmediateBleedCountsTowardConfiguredTickBudget(int duration, int percent)
        {
            var stage = Stage();
            Point(stage, 7);
            var runner = Unit(10, At(0), Policy.LootAndEscape, hp: 100);
            var leader = Unit(1, At(1, 2));
            var card = LubanBattleFactory.CreateCardProfile(Config.Card.Get(duration == 2 ? 3001 : 3002));
            StartOn(stage, new BattleMap(8, 3), new BattleCardController(new[] { card }), leader, runner);
            Run(new PlayCardCommand(Cards.Hand.Single().InstanceId, CardPlayTarget.ForTile(At(1))));
            End();
            var hit = Act(runner, ActionType.Move, At(3));
            Assert.AreEqual(duration, hit.TrapTrigger.Value.RootTurns);
            Assert.AreEqual(100 - percent, runner.CurHP);
            for (int phase = 1; phase <= duration; phase++)
            {
                End();
                var transition = End().PhaseTransition.Value;
                Assert.LessOrEqual(transition.TurnStartStatusEvents.Count, 1);
                Assert.AreEqual(100 - percent * Math.Min(phase + 1, duration), runner.CurHP,
                    $"A {duration}-turn trap must not deal {duration + 1} ticks including the initial hit.");
                Assert.AreEqual(phase < duration, runner.IsRooted);
            }
            Assert.IsFalse(runner.HasStatus(UnitStatusType.PercentMaxHpDot));
        }

        [Test]
        public void Trap_FriendlyTileIsIgnoredAndShieldAbsorbsOnlyOneImmediateHit()
        {
            var stage = Stage();
            Point(stage, 3);
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            thief.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 5, scope: StatusScope.Permanent));
            Start(stage, Leader(), thief);
            battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Enemy, 0);
            battle.Map.SetOverlay(At(2), TileOverlayType.Trap, Faction.Player, 0);
            End();
            Act(thief, ActionType.StealChest, At(3));
            Assert.AreEqual(At(2), thief.CurGrid);
            Assert.AreEqual(20, thief.CurHP);
            Assert.AreEqual(1, thief.Shield);
            Assert.IsTrue(battle.Map.TryGetOverlay(At(1), out _));
            Assert.IsFalse(battle.Map.TryGetOverlay(At(2), out _));
            NextEnemyTurn();
            Assert.AreEqual(17, thief.CurHP);
            Assert.AreEqual(0, thief.Shield);
            CheckPoint(Chest, State.Intact);
        }

        private void CheckConvoy(int weapons, int items)
        {
            CollectionAssert.AreEqual(Enumerable.Repeat(Sword, weapons), Loot.PendingConvoyWeapons);
            CollectionAssert.AreEqual(Enumerable.Repeat(Potion, items), Loot.PendingConvoyItems);
        }

        #endregion

        #region Recovery and attribution

        public enum Death { Melee, Ranged, Counter, Skill, Trap, Poison, Bleed }

        private static CardProfile DamageCard() =>
            CardProfile.CreateComposable("strike", "Strike", "", 0, CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit, CardColor.Red, new[] { FE.Core.CardEffectAtom.PhysicalDamage(30) },
                minRange: 1, maxRange: 2);

        private static bool Environmental(Death cause) =>
            cause == Death.Trap || cause == Death.Poison || cause == Death.Bleed;

        // The thief always reaches the chest in phase one. The counterattacker occupies
        // the sole exit. For a snare the exit is farther down the same open lane.
        private BattleUnit Steal(StageConfig stage, BattleUnit leader, BattleUnit ally,
            Death cause, BattleCardController deck = null)
        {
            var thief = Unit(10, At(0), Policy.LootAndEscape, move: 4, attack: 2);
            stage.EnemyEscapeGrids.Add(Tile(cause == Death.Counter ? 3 : 6));
            if (cause == Death.Trap) thief.ApplyDamage(16);
            if (cause == Death.Skill) deck = new BattleCardController(new[] { DamageCard() });
            StartOn(stage, new BattleMap(10, 4), deck, leader, ally, thief);
            End();
            Act(thief, ActionType.StealChest, At(2));
            Stolen(thief);
            CheckEvent(0, MapEvent.ChestStolen, thief, Chest, 1, At(2));
            EmptyLoot();
            End();
            return thief;
        }

        private void Kill(Death cause, BattleUnit thief, BattleUnit fighter)
        {
            switch (cause)
            {
                case Death.Melee:
                case Death.Ranged:
                    Assert.AreEqual(cause == Death.Melee ? 1 : 2, fighter.CurGrid.x - thief.CurGrid.x);
                    var attack = Run(new MoveAndAttackCommand(fighter.Id, thief.Id, fighter.CurGrid));
                    Assert.IsTrue(attack.AttackResult.Value.DefenderDefeated);
                    break;
                case Death.Counter:
                    End();
                    var counter = Act(thief, ActionType.Attack, At(2), fighter);
                    Assert.IsTrue(counter.AttackResult.Value.AttackerDefeated);
                    if (!fighter.IsDead) Assert.AreEqual(18, fighter.CurHP);
                    break;
                case Death.Skill:
                    var skill = Run(new PlayCardCommand(Cards.Hand.Single().InstanceId,
                        CardPlayTarget.ForUnit(thief.Id, fighter.Id)));
                    Assert.IsTrue(skill.CardPlayResult.Value.TargetDefeated);
                    Assert.IsTrue(fighter.HasActed);
                    break;
                case Death.Trap:
                    battle.Map.SetOverlay(At(4), TileOverlayType.Trap, Faction.Player, 0, 2, 20);
                    End();
                    CheckTrap(Act(thief, ActionType.Escape, At(6)), thief, At(4), true);
                    break;
                case Death.Poison:
                case Death.Bleed:
                    bool poison = cause == Death.Poison;
                    var status = poison ? UnitStatusType.Poisoned : UnitStatusType.PercentMaxHpDot;
                    thief.AddStatus(new UnitStatusInstance(status, poison ? 20 : 100));
                    var tick = End().PhaseTransition.Value.TurnStartStatusEvents.Single();
                    Assert.AreEqual(thief.Id, tick.UnitId);
                    Assert.AreEqual(status, tick.StatusType);
                    Assert.IsTrue(tick.UnitDefeated);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(cause));
            }
            Recovered(thief, Environmental(cause) ? null : fighter);
        }

        private static BattleUnit Fighter(Death cause, int potions = 0)
        {
            int range = cause == Death.Ranged || cause == Death.Skill ? 2 : 1;
            return Unit(2, Environmental(cause) ? At(3, 1) : At(2 + range),
                attack: 30, range: range, potions: potions);
        }

        [TestCase(Death.Melee, 0)]
        [TestCase(Death.Ranged, 0)]
        [TestCase(Death.Counter, 0)]
        [TestCase(Death.Skill, 0)]
        [TestCase(Death.Melee, 3)]
        [TestCase(Death.Melee, 4)]
        [TestCase(Death.Ranged, 4)]
        [TestCase(Death.Counter, 4)]
        [TestCase(Death.Skill, 4)]
        [TestCase(Death.Trap, 0)]
        [TestCase(Death.Poison, 0)]
        [TestCase(Death.Bleed, 0)]
        public void Recovery_TwoPhysicalRewardsRespectKillerCapacityAndSurviveSettlement(Death cause, int potions)
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.Weapon, rewardId: Sword, second: Reward.Item, secondId: Potion);
            var leader = Leader();
            var fighter = Fighter(cause, potions);
            var thief = Steal(stage, leader, fighter, cause);
            var equipped = fighter.EquippedWeapon;
            var inventory = fighter.Inventory.ToArray();
            var leaderInventory = leader.Inventory.ToArray();
            var campaign = CampaignProgressState.CreateNewCampaign();
            var convoy = campaign.RosterState.Convoy;
            int swords = convoy.GetWeaponCount(Sword);
            int items = convoy.GetItemCount(Potion);
            Assert.AreEqual(1 + potions, inventory.Length);
            Kill(cause, thief, fighter);
            Outcome(BattleOutcomeReason.AllEnemiesDefeated);
            int received = Environmental(cause) ? 0 : Math.Min(2, 5 - inventory.Length);
            Assert.AreEqual(inventory.Length + received, fighter.Inventory.Count);
            CollectionAssert.AreEqual(inventory, fighter.Inventory.Take(inventory.Length));
            CollectionAssert.AreEqual(leaderInventory, leader.Inventory);
            Assert.AreSame(equipped, fighter.EquippedWeapon);
            if (received > 0) Assert.AreEqual(Sword, fighter.Inventory[inventory.Length].Weapon.ConfigWeaponId);
            if (received == 2)
            {
                var item = fighter.Inventory.Last();
                Assert.AreEqual(Potion, item.Consumable.ConfigItemId);
                Assert.AreEqual(Config.Item.Get(Potion).MaxUses, item.RemainingUses);
            }
            int storedSwords = received == 0 ? 1 : 0;
            int storedItems = received < 2 ? 1 : 0;
            CheckConvoy(storedSwords, storedItems);
            Assert.AreEqual(swords, convoy.GetWeaponCount(Sword));
            Assert.AreEqual(items, convoy.GetItemCount(Potion));
            var report = Settle(campaign);
            Assert.AreEqual(swords + storedSwords, convoy.GetWeaponCount(Sword));
            Assert.AreEqual(items + storedItems, convoy.GetItemCount(Potion));
            Assert.AreEqual(1, report.DefeatedEnemies);
            CollectionAssert.AreEqual(Loot.PendingConvoyWeapons, report.ConvoyWeaponIds);
            CollectionAssert.AreEqual(Loot.PendingConvoyItems, report.ConvoyItemIds);
        }

        [TestCase(Death.Melee, 0)]
        [TestCase(Death.Ranged, 0)]
        [TestCase(Death.Counter, 0)]
        [TestCase(Death.Skill, 0)]
        [TestCase(Death.Trap, 0)]
        [TestCase(Death.Poison, 0)]
        [TestCase(Death.Bleed, 0)]
        [TestCase(Death.Melee, 90)]
        [TestCase(Death.Counter, 90)]
        [TestCase(Death.Skill, 90)]
        public void UnitExp_AddsToOriginalKillAward_OrGoesToCommander(Death cause, int startingExp)
        {
            var stage = Stage();
            const int reward = 17;
            Point(stage, 2, reward: Reward.Gold, amount: 89, second: Reward.UnitExp, secondAmount: reward);
            var leader = Leader();
            var fighter = Fighter(cause);
            fighter.InitializeBattleProgression(1002, 102, startingExp, default, 0, false);
            var thief = Steal(stage, leader, fighter, cause);
            var notifications = new List<BattleProgressionGainEvent>();
            commands.ProgressionGained += gains => notifications.AddRange(gains);
            int killExp = BattleExpCalculator.CalculateKillExp(fighter.Level, thief.Level, false);
            Kill(cause, thief, fighter);
            bool indirect = Environmental(cause);
            int expected = reward + (indirect ? 0 : killExp);
            Assert.AreEqual(89, Loot.EarnedGold);
            Assert.AreEqual(indirect ? reward : 0, leader.BattleExpEarnedTotal);
            Assert.AreEqual(indirect ? 0 : expected, fighter.BattleExpEarnedTotal,
                "An EXP chest must not lower the combat award by leveling the killer before kill EXP is calculated.");
            Assert.AreEqual(indirect ? 0 : 1, fighter.BattleKillsCount);
            Assert.AreEqual(0, leader.BattleKillsCount);
            Assert.AreEqual(expected, notifications.Sum(g => g.ExpGained));
            Assert.IsTrue(notifications.All(g => g.UnitId == (indirect ? leader.Id : fighter.Id)));
            Assert.AreEqual((startingExp + expected) % 100, (indirect ? leader : fighter).CurrentExp);
            Assert.IsNull(battle.DrainProgressionEvents());
        }

        [Test]
        public void DoT_NonLethalPoisonCannotRecoverAndSubsequentCounterPaysOnce()
        {
            var stage = Stage();
            Point(stage, 2, amount: 420);
            var fighter = Fighter(Death.Counter);
            var thief = Steal(stage, Leader(), fighter, Death.Counter);
            thief.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, 100, canKill: false));
            End();
            Assert.AreEqual(1, thief.CurHP);
            Stolen(thief);
            EmptyLoot();
            Act(thief, ActionType.Attack, At(2), fighter);
            Recovered(thief, fighter);
            Assert.AreEqual(420, Loot.EarnedGold);
            Assert.AreEqual(0, thief.ApplyDamage(99));
            Assert.AreEqual(420, Loot.EarnedGold);
            Assert.AreEqual(2, Log.Count);
        }

        [Test]
        public void DoT_EscapedLivingCommanderStillReceivesRecoveredExp()
        {
            var stage = Stage(Goal.Escape);
            // AllUnitsAnyOrder allows the commander to leave while a companion stays behind.
            stage.EscapeGrids.Add(Tile(9, 3));
            Point(stage, 2, reward: Reward.UnitExp, amount: 23);
            var leader = Leader();
            var companion = Fighter(Death.Poison);
            var thief = Steal(stage, leader, companion, Death.Poison);
            Run(new MoveAndEscapeCommand(leader.Id, leader.CurGrid));
            Assert.IsTrue(leader.IsEscaped && !leader.IsDead);
            Kill(Death.Poison, thief, companion);
            Assert.AreEqual(23, leader.BattleExpEarnedTotal);
            Assert.AreEqual(0, companion.BattleExpEarnedTotal);
        }

        // Model lethal recoil through the public passive hook, during the very same combat.
        // Slot 63 is a self post-combat effect. Restore its actual handler even on failures.
        private sealed class LethalRecoil : PassiveBehaviorBase
        {
            public override string BehaviorKey => "OnKillApplyAttackSpeed";
            public override void OnPostCombat(PassiveConfig config, BattleContext context, BattleUnit owner,
                BattleUnit other, bool ownerInitiated, bool ownerLandedHit, IList<PassiveCombatEvent> events)
            {
                if (ownerLandedHit && other.IsDead) owner.ApplyDamage(owner.CurHP);
            }
        }

        [TestCase(Death.Melee)]
        [TestCase(Death.Counter)]
        public void MutualKill_NoPhysicalLootOnTheFallenKiller(Death cause)
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.Weapon, rewardId: Sword, second: Reward.Item, secondId: Potion);
            var fighter = Unit(2, At(3), attack: 30, passives: new[] { 63 });
            var thief = Steal(stage, Leader(), fighter, cause);
            Assert.IsTrue(PassiveRuleEvaluator.TryGetBehavior(63, out _, out var original));
            var recoil = new LethalRecoil();
            Assert.AreEqual(original.BehaviorKey, recoil.BehaviorKey);
            try
            {
                PassiveRuleEvaluator.Register(recoil);
                Kill(cause, thief, fighter);
            }
            finally
            {
                PassiveRuleEvaluator.Register(original);
            }
            Assert.IsTrue(fighter.IsDead && thief.IsDead);
            Outcome(BattleOutcomeReason.AllEnemiesDefeated);
            Assert.AreEqual(1, fighter.Inventory.Count,
                $"The fallen unit retained loot. Convoy weapons {Loot.PendingConvoyWeapons.Count}, items {Loot.PendingConvoyItems.Count}.");
            CheckConvoy(1, 1);
        }

        #endregion

        #region Cards, mixed rewards and campaign isolation

        private static string SavedData(CampaignProgressState campaign)
        {
            var data = JSON.Parse(CampaignSaveSerializer.Serialize(campaign));
            data["savedAtUtc"] = "";
            return data.ToString();
        }

        [TestCase(Death.Melee)]
        [TestCase(Death.Counter)]
        [TestCase(Death.Trap)]
        [TestCase(Death.Poison)]
        public void Rescue_FullHandGetsOneSeventhCard_OnlyVictoryUnlocksIt(Death cause)
        {
            var stage = Stage(Goal.Seize);
            Point(stage, 2, reward: Reward.Gold, amount: 115, second: Reward.CardToHand, secondId: Rescue);
            var campaign = CampaignProgressState.CreateNewCampaign();
            string before = SavedData(campaign);
            var leader = Leader();
            leader.ApplyDamage(8);
            var fighter = Fighter(cause);
            var thief = Steal(stage, leader, fighter, cause, Deck());
            var original = Cards.CaptureState();
            Assert.AreEqual(6, original.Hand.Count);
            Cards.DrainFlowEvents();
            Kill(cause, thief, fighter);
            Assert.AreEqual(7, Cards.Hand.Count);
            var rescue = Cards.Hand.Single(c => c.Profile.ConfigId == Rescue);
            Assert.AreEqual(original.NextInstanceId, rescue.InstanceId.Value);
            Assert.AreEqual(original.NextInstanceId + 1, Cards.CaptureState().NextInstanceId);
            CollectionAssert.AreEqual(original.Hand, Cards.Hand.Where(c => c != rescue));
            CollectionAssert.AreEqual(original.DrawPile, Cards.DrawPile);
            CollectionAssert.AreEqual(original.DiscardPile, Cards.DiscardPile);
            Assert.AreEqual(0, Cards.Draw(1, battle.BattleRandom));
            var flow = Cards.DrainFlowEvents().Single();
            Assert.AreEqual(CardFlowEventKind.DrawnToHand, flow.Kind);
            Assert.AreSame(rescue, flow.Card);
            CollectionAssert.AreEqual(new[] { Rescue }, Loot.PendingUnlockedCardIds);
            Assert.AreEqual(115, Loot.EarnedGold);
            Assert.AreEqual(before, SavedData(campaign));
            if (battle.Turns.CurrentPhase == BattlePhase.EnemyPhase) End();
            var play = new PlayCardCommand(rescue.InstanceId, CardPlayTarget.ForUnit(leader.Id));
            Run(play);
            Reject(play);
            Assert.AreEqual(leader.BaseStats.MaxHP, leader.CurHP);
            CollectionAssert.AreEqual(new[] { rescue }, Cards.ExhaustPile);
            CollectionAssert.AreEqual(original.DrawPile, Cards.DrawPile);
            Assert.AreEqual(before, SavedData(campaign));
            Run(new MoveAndSeizeCommand(leader.Id, leader.CurGrid));
            Outcome(BattleOutcomeReason.Seized);
            var report = Settle(campaign);
            CollectionAssert.AreEqual(new[] { Rescue }, report.NewlyUnlockedCardIds);
            CollectionAssert.AreEqual(new[] { Rescue }, campaign.UnlockedCardIds);
            Assert.AreEqual(115, report.EarnedGold);
        }

        [Test]
        public void Rescue_EnemyTurnDotRewardSurvivesPlayerEndDiscard()
        {
            var stage = Stage(Goal.Seize);
            Point(stage, 2, reward: Reward.CardToHand, rewardId: Rescue);
            var fighter = Fighter(Death.Poison);
            var thief = Steal(stage, Leader(), fighter, Death.Poison, Deck(discard: true));
            var oldHand = Cards.Hand.ToArray();
            Assert.IsNotEmpty(oldHand);
            Kill(Death.Poison, thief, fighter);
            Assert.AreEqual(BattlePhase.EnemyPhase, battle.Turns.CurrentPhase);
            CollectionAssert.IsSubsetOf(oldHand, Cards.DiscardPile);
            Assert.AreEqual(1, Cards.Hand.Count(c => c.Profile.ConfigId == Rescue),
                "An enemy turn-start reward was swept away with the preceding player hand.");
            Assert.IsFalse(Cards.DiscardPile.Any(c => c.Profile.ConfigId == Rescue));
            End();
            Assert.AreEqual(1, Cards.Hand.Count(c => c.Profile.ConfigId == Rescue));
        }

        [Test]
        public void Skill_RewardDrawFollowsSkillDiscard_AndBothAreRewindable()
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.CardToHand, rewardId: Rescue,
                second: Reward.CardUnlockPool, secondId: Rescue);
            var fighter = Fighter(Death.Skill);
            var thief = Steal(stage, Leader(), fighter, Death.Skill);
            var card = Cards.Hand.Single();
            Cards.DrainFlowEvents();
            int before = commands.History.Count;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Kill(Death.Skill, thief, fighter);
                var flow = Cards.DrainFlowEvents();
                CollectionAssert.AreEqual(new[] { CardFlowEventKind.PlayedToDiscard, CardFlowEventKind.DrawnToHand },
                    flow.Select(e => e.Kind));
                Assert.AreSame(card, Cards.DiscardPile.Single());
                Assert.AreEqual(Rescue, Cards.Hand.Single().Profile.ConfigId);
                Assert.AreSame(Cards.Hand.Single(), flow[1].Card);
                Assert.IsEmpty(Cards.DrawPile);
                CollectionAssert.AreEqual(new[] { Rescue }, Loot.PendingUnlockedCardIds);
                Rewind(before);
                Stolen(thief);
                Assert.AreSame(card, Cards.Hand.Single());
                Assert.IsEmpty(Cards.DiscardPile);
                Assert.IsEmpty(Cards.PendingFlowEvents);
                Assert.IsFalse(fighter.HasActed);
                EmptyLoot();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MixedLoot_ExactCapAndGold_PoolOnlyNeverCreatesHandCards(bool pool)
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.CampaignXpCap, amount: 4,
                second: pool ? Reward.CardUnlockPool : Reward.Gold, secondId: pool ? Rescue : 0,
                secondAmount: pool ? 1 : 650, unlock: false);
            var campaign = CampaignProgressState.CreateNewCampaign();
            campaign.Gold = 19;
            int cap = campaign.CampaignXpCap;
            string before = SavedData(campaign);
            var fighter = Fighter(Death.Skill);
            var thief = Steal(stage, Leader(), fighter, Death.Skill);
            int next = Cards.CaptureState().NextInstanceId;
            Kill(Death.Skill, thief, fighter);
            Assert.AreEqual(4, Loot.PendingBonusXpCap);
            int gold = pool ? 0 : 650;
            Assert.AreEqual(gold, Loot.EarnedGold);
            Assert.AreEqual(next, Cards.CaptureState().NextInstanceId);
            Assert.IsEmpty(Cards.Hand);
            Assert.IsEmpty(Cards.DrawPile);
            CollectionAssert.AreEqual(pool ? new[] { Rescue } : Array.Empty<int>(), Loot.PendingUnlockedCardIds);
            Assert.AreEqual(before, SavedData(campaign));
            var report = Settle(campaign);
            Assert.AreEqual(4, report.BonusXpCapFromLoot);
            Assert.AreEqual(cap + stage.ClearXpCapReward + stage.BonusXpCapReward + 4, campaign.CampaignXpCap);
            Assert.AreEqual(19 + gold, campaign.Gold);
            CollectionAssert.AreEqual(Loot.PendingUnlockedCardIds, campaign.UnlockedCardIds);
            var committed = SavedData(campaign);
            Assert.Throws<InvalidOperationException>(() => Settle(campaign));
            Assert.IsFalse(commands.TryRewindToBefore(0));
            Assert.AreEqual(committed, SavedData(campaign));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FourThieves_OneAreaKill_NoCampaignWritesOnInterruptionOrLoss(bool lose)
        {
            var stage = Stage(Goal.Seize, limit: 2);
            Point(stage, 1, 1, reward: Reward.Gold, amount: 347, second: Reward.CampaignXpCap, secondAmount: 3);
            Point(stage, 3, 1, Chest + 1, reward: Reward.CardUnlockPool, rewardId: Rescue,
                second: Reward.CardToHand, secondId: Rescue);
            Point(stage, 2, 0, Chest + 2, reward: Reward.Weapon, rewardId: Sword,
                second: Reward.Item, secondId: Potion);
            Point(stage, 2, 2, Chest + 3, reward: Reward.UnitExp, amount: 12,
                second: Reward.Gold, secondAmount: 53);
            var campaign = CampaignProgressState.CreateNewCampaign();
            var prep = new PrepSessionState(stage, rosterState: campaign.RosterState);
            string before = SavedData(campaign);
            var area = CardProfile.CreateComposable("area", "Area", "", 0, CardCastMode.UnitSkill,
                CardTargetKind.Self, CardColor.Purple, new[] { FE.Core.CardEffectAtom.MagicalDamage(40) },
                FE.Core.CardAreaShape.SelfDiamond(1));
            var caster = Unit(2, At(2, 1), potions: 4);
            caster.InitializeBattleProgression(1002, 102, 0, default, 0, false);
            var thieves = stage.Interactables.Select(p => Unit(p.Id, At(p.X, p.Y), Policy.LootAndEscape)).ToArray();
            StartOn(stage, new BattleMap(10, 4), new BattleCardController(new[] { area }),
                thieves.Concat(new[] { Leader(), caster }).ToArray());
            End();
            foreach (var thief in thieves)
            {
                Act(thief, ActionType.StealChest, thief.CurGrid);
                Stolen(thief, thief.Id.Value);
            }
            Assert.AreEqual(0, CurrentBonus.Completed);
            End();
            var result = Run(new PlayCardCommand(Cards.Hand.Single().InstanceId, CardPlayTarget.ForSelf(caster.Id)));
            Assert.AreEqual(4, result.CardPlayResult.Value.UnitHits.Count(h => h.Defeated));
            Assert.AreEqual(4, caster.BattleKillsCount);
            Assert.AreEqual(112, caster.BattleExpEarnedTotal, "100 capped skill EXP plus the independent 12 from loot");
            Assert.AreEqual(4, CurrentBonus.Completed);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, CurrentBonus.Status);
            Assert.IsTrue(thieves.All(t => t.IsDead && t.StolenChestIds.Count == 0));
            Assert.AreEqual(8, Log.Count);
            CollectionAssert.AreEquivalent(thieves.Select(t => t.Id.Value),
                Log.Where(e => e.Kind == MapEvent.ChestRecovered && e.KillerUnitId == caster.Id)
                    .Select(e => e.InteractableId.Value));
            Assert.AreEqual(400, Loot.EarnedGold);
            Assert.AreEqual(3, Loot.PendingBonusXpCap);
            CheckConvoy(1, 1);
            CollectionAssert.AreEqual(new[] { Rescue }, Loot.PendingUnlockedCardIds);
            Assert.AreEqual(Rescue, Cards.Hand.Single().Profile.ConfigId);
            if (lose)
            {
                End();
                End();
                Outcome(BattleOutcomeReason.TurnLimitExceeded, BattleOutcomeType.PlayerDefeat);
            }
            else Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
            Assert.AreEqual(before, SavedData(campaign));
            Assert.Throws<InvalidOperationException>(() =>
                BattleSettlementService.ApplyVictorySettlement(campaign, prep, battle, commands.RewindCount));
            Assert.AreEqual(before, SavedData(campaign));
            Rewind(0);
            EmptyLoot();
            Assert.AreEqual(0, caster.BattleExpEarnedTotal);
            Assert.AreEqual(0, caster.BattleKillsCount);
            Assert.AreEqual(before, SavedData(campaign));
            Assert.IsEmpty(Log);
            Assert.IsTrue(Events.Interactables.All(p => p.Status == State.Intact));
        }

        [Test]
        public void DualDot_BreakingShieldOnBleedMustNotSkipLethalPoison()
        {
            var stage = Stage();
            Point(stage, 2, amount: 75);
            stage.EnemyEscapeGrids.Add(Tile(5));
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            thief.ApplyDamage(11);
            thief.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 5, scope: StatusScope.Permanent));
            Start(stage, Leader(), thief);
            End();
            Act(thief, ActionType.StealChest, At(2));
            NextEnemyTurn();
            battle.Map.SetOverlay(At(3), TileOverlayType.Trap, Faction.Player, 0, 2, 20);
            Act(thief, ActionType.Escape, At(5));
            Stolen(thief);
            Assert.AreEqual(9, thief.CurHP);
            Assert.AreEqual(1, thief.Shield);
            End();
            thief.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, 6));
            var events = End().PhaseTransition.Value.TurnStartStatusEvents;
            Assert.AreEqual(2, events.Count, $"Remaining HP {thief.CurHP}, only resolved {string.Join(", ", events.Select(e => e.StatusType))}");
            CollectionAssert.AreEqual(new[] { UnitStatusType.PercentMaxHpDot, UnitStatusType.Poisoned },
                events.Select(e => e.StatusType));
            Assert.AreEqual(1, events.Sum(e => e.ShieldAbsorbed));
            Assert.AreEqual(9, events.Sum(e => e.DamageDealt));
            Recovered(thief);
            Assert.AreEqual(75, Loot.EarnedGold);
        }

        #endregion

        #region Real chapter deployments and enemy phases

        private void Launch(int chapter)
        {
            var stage = Config.Stage.Get(chapter);
            Assert.IsTrue(ChapterMapCatalog.TryCreateBuiltInMap(stage.MapAssetKey, out var map));
            var prep = new PrepSessionState(stage);
            Assert.IsTrue(prep.CanStartBattle(out string error), error);
            battle = prep.BuildFinalBattleContext(map, randomSeed: 7);
            commands = new BattleCommandProcessor(battle);
            if (Cards.IsMulliganPending) Cards.ApplyOpeningMulligan(Array.Empty<CardInstanceId>(), battle.BattleRandom);
            Assert.AreSame(stage, battle.Stage);
        }

        private static IEnumerable<GridCoord> Neighbors(GridCoord p)
        {
            yield return At(p.x - 1, p.y);
            yield return At(p.x + 1, p.y);
            yield return At(p.x, p.y - 1);
            yield return At(p.x, p.y + 1);
        }

        [TestCase(2, 0, 1, 0)]
        [TestCase(3, 1, 0, 0)]
        [TestCase(4, 0, 1, 2)]
        [TestCase(5, 1, 0, 0)]
        public void Chapters_AllSceneGridsAndWavePoliciesAreValid(int chapter, int thieves, int brigands, int rushers)
        {
            Launch(chapter);
            var stage = battle.Stage;
            var map = battle.Map;
            var leader = battle.Units.AllUnits.Single(u => u.IsCommander);
            var connected = new HashSet<GridCoord> { leader.CurGrid };
            var frontier = new Queue<GridCoord>(connected);
            while (frontier.Count > 0)
                foreach (var cell in Neighbors(frontier.Dequeue()))
                    if (map.IsWalkable(cell) && connected.Add(cell)) frontier.Enqueue(cell);

            var used = new HashSet<GridCoord>();
            void Check(int x, int y)
            {
                var p = At(x, y);
                Assert.IsTrue(map.IsInside(p) && map.IsWalkable(p), $"Invalid tile {p}");
                Assert.IsTrue(connected.Contains(p), $"Disconnected tile {p}");
                Assert.IsTrue(used.Add(p), $"Duplicate tile {p}");
            }
            void Zone(int x1, int y1, int x2, int y2)
            {
                Assert.IsTrue(map.IsInside(x1, y1) && map.IsInside(x2, y2));
                Assert.IsTrue(connected.Any(g => x1 <= g.x && g.x <= x2 && y1 <= g.y && g.y <= y2));
            }
            foreach (var g in stage.PlayerSpawnGrids.Concat(stage.SeizeGrids).Concat(stage.DefendGrids)
                         .Concat(stage.EscapeGrids).Concat(stage.EnemyEscapeGrids))
                Check(g.X, g.Y);
            foreach (var point in stage.Interactables) Check(point.X, point.Y);
            foreach (var spawn in stage.EnemySpawns)
            {
                Check(spawn.X, spawn.Y);
                var unit = battle.Units.GetUnitByGrid(At(spawn.X, spawn.Y));
                Assert.AreEqual(spawn.CharacterId, unit.CharacterConfigId);
                Assert.AreEqual((Policy)spawn.AiActionPolicy, unit.AiProfile.ActionPolicy);
                Assert.AreEqual((Move)spawn.AiMovePolicy, unit.AiProfile.MovePolicy);
                Assert.IsTrue(map.CanEnter(unit.CurGrid, unit.MovementType));
            }
            foreach (var wave in stage.Reinforcements)
            {
                Check(wave.Spawn.X, wave.Spawn.Y);
                if (wave.TriggerKind == StageReinforcementTriggerCfg.OnEnterZone)
                    Zone(wave.ZoneMinX, wave.ZoneMinY, wave.ZoneMaxX, wave.ZoneMaxY);
                else Assert.Greater(wave.TriggerTurn, 0);
            }
            foreach (var d in stage.Dialogues.Where(d => d.TriggerKind == StageDialogueTriggerCfg.EnterZone))
                Zone(d.ZoneMinX, d.ZoneMinY, d.ZoneMaxX, d.ZoneMaxY);
            var spawns = stage.EnemySpawns.Concat(stage.Reinforcements.Select(w => w.Spawn)).ToArray();
            Assert.AreEqual(thieves, spawns.Count(s => s.AiActionPolicy == EnemyAiActionPolicyCfg.LootAndEscape));
            Assert.AreEqual(brigands, spawns.Count(s => s.AiActionPolicy == EnemyAiActionPolicyCfg.RazeVillage));
            Assert.AreEqual(rushers, spawns.Count(s => s.AiActionPolicy == EnemyAiActionPolicyCfg.RushDefendPoint));
            Assert.AreEqual(thieves > 0, battle.EnemyEscapeGrids.Count > 0);
            CollectionAssert.AreEqual(stage.EnemyEscapeGrids.Select(p => At(p.X, p.Y)), battle.EnemyEscapeGrids);
            Assert.AreEqual(stage.Interactables.Count, stage.Interactables.Select(p => p.Id).Distinct().Count());
        }

        // Independent forward search on the real terrain. Allied squares can be crossed
        // but only a free destination is a valid objective. No AI scores or reverse costs.
        private int DistanceToAny(BattleUnit actor, GridCoord origin, HashSet<GridCoord> goals)
        {
            var costs = new Dictionary<GridCoord, int> { [origin] = 0 };
            var queue = new Queue<GridCoord>();
            queue.Enqueue(origin);
            while (queue.Count > 0)
            {
                var from = queue.Dequeue();
                foreach (var to in Neighbors(from))
                {
                    if (!battle.Map.CanEnter(to, actor.MovementType) ||
                        battle.Units.GetUnitByGrid(to)?.Fac == Faction.Player) continue;
                    var terrain = battle.Map.GetTerrain(to);
                    int step = PassiveRuleEvaluator.ModifyTerrainMoveCost(actor, terrain, terrain.MovementCost);
                    int total = costs[from] + step;
                    if (step > actor.Movement || costs.TryGetValue(to, out int old) && old <= total) continue;
                    costs[to] = total;
                    queue.Enqueue(to);
                }
            }
            return goals.Where(g => costs.ContainsKey(g) && (g == actor.CurGrid || !battle.Units.IsOccupied(g)))
                .Select(g => costs[g]).DefaultIfEmpty(int.MaxValue).Min();
        }

        private void CheckChapterPlan(BattleUnit actor, EnemyActionPlan plan)
        {
            var role = actor.AiProfile.ActionPolicy;
            bool rush = role == Policy.RushDefendPoint;
            bool thief = role == Policy.LootAndEscape;
            bool leaving = thief && (actor.StolenChestIds.Count > 0 ||
                !Events.Interactables.Any(p => p.Config.Kind == Kind.Chest && p.Status == State.Intact));
            var kind = thief ? Kind.Chest : Kind.Village;
            var goals = new HashSet<GridCoord>(rush ? ((DefendBattleObjective)battle.Objective).DefendGrids :
                leaving ? battle.EnemyEscapeGrids : Events.Interactables
                    .Where(p => p.Config.Kind == kind && p.Status == State.Intact).Select(p => p.Grid));
            if (goals.Count == 0) return;
            int distance = DistanceToAny(actor, actor.CurGrid, goals);
            string where = $"Turn {battle.Turns.TurnNumber} {role} {actor.CurGrid} -> {plan.Destination}";
            if (distance <= actor.Movement)
            {
                Assert.AreEqual(rush ? ActionType.Move : leaving ? ActionType.Escape :
                    thief ? ActionType.StealChest : ActionType.RazeVillage, plan.ActionType, where);
                Assert.IsTrue(goals.Contains(plan.Destination), where);
                Assert.IsTrue(MovementQuery.TryCalculate(actor, battle.Map, battle.Units, out var range));
                Assert.IsTrue(range.TryGetCost(plan.Destination, out int actual));
                Assert.AreEqual(distance, actual, where);
            }
            else if (distance < int.MaxValue)
            {
                Assert.IsTrue(plan.ActionType == ActionType.Move || rush && plan.ActionType == ActionType.Attack, where);
                Assert.Less(DistanceToAny(actor, plan.Destination, goals), distance, where);
            }
        }

        [TestCase(2, false)]
        [TestCase(3, false)]
        [TestCase(4, false)]
        [TestCase(5, false)]
        [TestCase(3, true)]
        [TestCase(4, true)]
        [TestCase(5, true)]
        public void Chapters_ContinuousEnemyPhasesExecuteScenePlansAndRewind(int chapter, bool defend)
        {
            Launch(chapter);
            // Pair the unmodified idle-player run with a stress run that keeps the
            // commander and the line alive long enough for escapes and late reinforcements.
            if (defend)
                foreach (var unit in battle.Units.AllUnits.Where(u => u.Fac == Faction.Player))
                    unit.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 200, scope: StatusScope.Permanent));
            var initial = BattleSnapshotService.Capture(battle);
            if (defend && chapter == 4)
            {
                foreach (int row in new[] { 4, 5 })
                    Run(new MoveAndWaitCommand(battle.Units.GetUnitByGrid(At(2, row)).Id, At(1, row)));
            }
            else if (defend)
            {
                var leader = battle.Units.AllUnits.Single(u => u.IsCommander);
                Run(new MoveAndWaitCommand(leader.Id, chapter == 3 ? At(0, 7) : At(1, 7)));
            }
            var observed = new List<Policy>();
            var actors = new HashSet<UnitId>();
            var route = new List<string>();
            int phases = 0;
            for (int turn = 1; turn <= 5 && battle.Turns.CurrentPhase == BattlePhase.PlayerPhase; turn++)
            {
                End();
                if (battle.Turns.CurrentPhase != BattlePhase.EnemyPhase) break;
                phases++;
                var acted = new HashSet<UnitId>();
                while (ai.TrySelectNextAction(battle, out var plan))
                {
                    Assert.IsTrue(acted.Add(plan.UnitId), $"Repeated action on turn {turn}");
                    var actor = battle.Units.GetUnitById(plan.UnitId);
                    Assert.IsTrue(battle.Turns.CanUnitAct(actor));
                    var role = actor.AiProfile.ActionPolicy;
                    if (role == Policy.LootAndEscape || role == Policy.RazeVillage || role == Policy.RushDefendPoint)
                    {
                        observed.Add(role);
                        actors.Add(actor.Id);
                        route.Add($"T{turn} {role} {actor.CurGrid} {plan.ActionType} {plan.Destination}");
                        CheckChapterPlan(actor, plan);
                    }
                    Run(plan.CreateCommand());
                    Assert.IsFalse(actor.CanAct);
                    if (plan.ActionType == ActionType.StealChest)
                    {
                        CheckPoint(actor.StolenChestIds.Single(), State.Stolen);
                        Assert.AreEqual(MapEvent.ChestStolen, Log.Last().Kind);
                    }
                    if (plan.ActionType == ActionType.Escape)
                    {
                        Assert.IsTrue(actor.IsEscaped);
                        Assert.Contains(actor.CurGrid, battle.EnemyEscapeGrids.ToArray());
                        CheckPoint(Log.Last().InteractableId.Value, State.Lost);
                    }
                    if (plan.ActionType == ActionType.RazeVillage)
                        CheckPoint(Log.Last().InteractableId.Value, State.Destroyed);
                }
                if (battle.Turns.CurrentPhase == BattlePhase.BattleEnded) break;
                Assert.IsFalse(battle.Units.AllUnits.Any(u => u.Fac == Faction.Enemy && u.CanAct));
                End();
            }
            string trace = string.Join(", ", route) + " / " + battle.Turns.CurrentOutcome.Reason +
                           " / " + string.Join(", ", Log.Select(e => e.Kind));
            Assert.GreaterOrEqual(phases, 2, trace);
            if (chapter == 3 || chapter == 5)
            {
                Assert.GreaterOrEqual(observed.Count(p => p == Policy.LootAndEscape), 2);
                Assert.AreEqual(MapEvent.ChestStolen, Log.First().Kind, trace);
                if (defend)
                {
                    CollectionAssert.AreEqual(new[] { MapEvent.ChestStolen, MapEvent.Escaped }, Log.Select(e => e.Kind), trace);
                    Assert.AreEqual(Log[0].InteractableId, Log[1].InteractableId);
                    Assert.AreEqual(Log[0].EnemyUnitId, Log[1].EnemyUnitId);
                }
                else Assert.IsTrue(battle.Turns.CurrentOutcome.IsBattleEnded || Log.Count == 2, trace);
            }
            else
            {
                Assert.Contains(Policy.RazeVillage, observed);
                if (chapter == 2 || defend) Assert.IsTrue(Log.Any(e => e.Kind == MapEvent.VillageDestroyed), trace);
                if (chapter == 2) Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
                if (chapter == 4) Assert.GreaterOrEqual(observed.Count(p => p == Policy.RushDefendPoint), 2);
                if (chapter == 4 && !defend) Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
                if (chapter == 4 && defend)
                {
                    var wave = Events.Reinforcements.Single(r => r.Config.Spawn.AiActionPolicy == EnemyAiActionPolicyCfg.RushDefendPoint);
                    Assert.IsTrue(wave.SpawnedUnitId.HasValue, trace);
                    Assert.AreEqual(Policy.RushDefendPoint, battle.Units.GetUnitById(wave.SpawnedUnitId.Value).AiProfile.ActionPolicy);
                    Assert.IsTrue(actors.Contains(wave.SpawnedUnitId.Value), trace);
                }
            }
            Rewind(0);
            Assert.AreEqual(BattlePhase.PlayerPhase, battle.Turns.CurrentPhase);
            Assert.AreEqual(1, battle.Turns.TurnNumber);
            Assert.AreEqual(initial.UnitStates.Count, battle.Units.AllUnits.Count);
            foreach (var unit in initial.UnitStates)
            {
                var restored = battle.Units.GetUnitByGrid(unit.Grid);
                Assert.AreEqual(unit.UnitId, restored.Id);
                Assert.AreEqual(unit.CurrentHP, restored.CurHP);
                Assert.IsEmpty(restored.StolenChestIds);
                Assert.IsFalse(restored.IsEscaped);
            }
            Assert.IsTrue(Events.Interactables.All(p => p.Status == State.Intact));
            Assert.IsEmpty(Log);
            EmptyLoot();
            CollectionAssert.AreEqual(initial.CardState.Hand, Cards.Hand);
        }

        #endregion

        #region Branching histories

        private void CheckCards(BattleCardSnapshot before)
        {
            CollectionAssert.AreEqual(before.Hand, Cards.Hand);
            CollectionAssert.AreEqual(before.DrawPile, Cards.DrawPile);
            CollectionAssert.AreEqual(before.DiscardPile, Cards.DiscardPile);
            CollectionAssert.AreEqual(before.ExhaustPile, Cards.ExhaustPile);
            Assert.AreEqual(before.NextInstanceId, Cards.CaptureState().NextInstanceId);
        }

        [TestCase(Reward.Gold, 0, 310)]
        [TestCase(Reward.CampaignXpCap, 0, 4)]
        [TestCase(Reward.Weapon, Sword, 2)]
        [TestCase(Reward.Item, Potion, 2)]
        public void Rewind_StealRazeRecoverPlayEscapeAndDestroy_IndependentBranches(Reward reward, int id, int count)
        {
            var stage = Stage(Goal.Seize);
            Point(stage, 2, reward: Reward.CardToHand, rewardId: Rescue, second: reward,
                secondId: id, secondAmount: count);
            Point(stage, 2, 1, Village, Kind.Village);
            stage.EnemyEscapeGrids.Add(Tile(2, 2));
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            var raider = Unit(11, At(0, 1), Policy.RazeVillage);
            var fighter = Fighter(Death.Melee, potions: 4);
            var leader = Leader();
            leader.ApplyDamage(10);
            StartOn(stage, new BattleMap(10, 4), Deck(), leader, thief, raider, fighter);
            Cards.DrainFlowEvents();
            var original = BattleSnapshotService.Capture(battle);
            End();
            int beforeTheft = commands.History.Count;
            Act(thief, ActionType.StealChest, At(2));
            var carried = thief.StolenChestIds;
            var afterTheft = BattleSnapshotService.Capture(battle);
            int beforeRaze = commands.History.Count;
            Act(raider, ActionType.RazeVillage, At(2, 1));
            CheckPoint(Village, State.Destroyed);
            End();
            int beforeKill = commands.History.Count;
            var ready = BattleSnapshotService.Capture(battle);
            var stolenLog = Log.ToArray();

            void CheckReady()
            {
                Assert.AreEqual(BattlePhase.PlayerPhase, battle.Turns.CurrentPhase);
                Assert.AreEqual(2, battle.Turns.TurnNumber);
                Stolen(thief);
                Assert.AreSame(thief, battle.Units.GetUnitByGrid(At(2)));
                CheckPoint(Village, State.Destroyed);
                CheckCards(ready.CardState);
                EmptyLoot();
                CollectionAssert.AreEqual(stolenLog, Log);
                Assert.IsFalse(fighter.HasActed);
                Assert.IsEmpty(Cards.PendingFlowEvents);
            }

            void CheckPaid()
            {
                Assert.IsTrue(thief.IsDead);
                Assert.IsFalse(thief.IsEscaped);
                Assert.IsEmpty(thief.StolenChestIds);
                CheckPoint(Chest, State.Claimed);
                CheckPoint(Village, State.Destroyed);
                Assert.AreEqual(BonusObjectiveStatus.Achieved, CurrentBonus.Status);
                Assert.AreEqual(3, Log.Count);
                CheckEvent(2, MapEvent.ChestRecovered, thief, Chest, 2, At(2), fighter);
                Assert.AreEqual(7, Cards.Hand.Count);
                Assert.AreEqual(ready.CardState.NextInstanceId, Cards.Hand.Single(c => c.Profile.ConfigId == Rescue).InstanceId.Value);
                CollectionAssert.AreEqual(new[] { Rescue }, Loot.PendingUnlockedCardIds);
                Assert.AreEqual(reward == Reward.Gold ? count : 0, Loot.EarnedGold);
                Assert.AreEqual(reward == Reward.CampaignXpCap ? count : 0, Loot.PendingBonusXpCap);
                CheckConvoy(reward == Reward.Weapon ? count : 0, reward == Reward.Item ? count : 0);
            }

            Run(new MoveAndAttackCommand(fighter.Id, thief.Id, fighter.CurGrid));
            CheckPaid();
            var paid = BattleSnapshotService.Capture(battle);
            var paidLog = Log.ToArray();
            int beforeCard = commands.History.Count;
            var rescue = Cards.Hand.Single(c => c.Profile.ConfigId == Rescue);
            Run(new PlayCardCommand(rescue.InstanceId, CardPlayTarget.ForUnit(leader.Id)));
            Assert.AreSame(rescue, Cards.ExhaustPile.Single());
            Rewind(beforeCard);
            CheckPaid();
            CheckCards(paid.CardState);
            Rewind(beforeKill);
            CheckReady();

            // On the second timeline do not kill the thief. The brigand may have
            // reverted to Attack, so ask the public single-actor provider for this exit.
            End();
            int beforeExit = commands.History.Count;
            Assert.IsTrue(new AggressiveEnemyActionProvider().TryPlan(battle, thief, out var exit));
            Assert.AreEqual(ActionType.Escape, exit.ActionType);
            Run(exit.CreateCommand());
            Assert.IsTrue(thief.IsEscaped && !thief.IsDead);
            Assert.IsEmpty(thief.StolenChestIds);
            Assert.IsFalse(battle.Units.IsOccupied(At(2, 2)));
            CheckPoint(Chest, State.Lost);
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            Assert.AreEqual(3, Log.Count);
            CheckEvent(2, MapEvent.Escaped, thief, Chest, 2, At(2, 2));
            var lost = BattleSnapshotService.Capture(battle);
            EmptyLoot();
            Rewind(beforeExit);
            Stolen(thief);
            Assert.AreSame(thief, battle.Units.GetUnitByGrid(At(2)));
            CollectionAssert.AreEqual(stolenLog, Log);
            Rewind(beforeRaze);
            Stolen(thief);
            Assert.AreEqual(1, Log.Count);
            CheckPoint(Village, State.Intact);
            Assert.AreEqual(At(0, 1), raider.CurGrid);
            Rewind(beforeTheft);
            Assert.AreEqual(At(0), thief.CurGrid);
            Assert.IsEmpty(thief.StolenChestIds);
            Assert.IsEmpty(Log);
            CheckPoint(Chest, State.Intact);
            Rewind(0);
            Assert.AreEqual(6, commands.RewindCount);
            CheckCards(original.CardState);
            Assert.IsTrue(Events.DestroyInteractable(Chest));
            CheckPoint(Chest, State.Destroyed);
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);

            // Reuse snapshots from discarded branches, including a fresh lethal hit
            // after restoring the carrier. No mutable state may leak into older captures.
            CollectionAssert.AreEqual(new[] { Chest }, carried);
            Assert.AreEqual(Chest, afterTheft.UnitStates.Single(u => u.UnitId == thief.Id).StolenChestId);
            BattleSnapshotService.Restore(battle, lost);
            Assert.IsTrue(thief.IsEscaped);
            CheckPoint(Chest, State.Lost);
            CheckPoint(Village, State.Destroyed);
            EmptyLoot();
            CheckEvent(2, MapEvent.Escaped, thief, Chest, 2, At(2, 2));
            BattleSnapshotService.Restore(battle, afterTheft);
            Stolen(thief);
            CheckPoint(Village, State.Intact);
            Assert.AreEqual(1, Log.Count);
            BattleSnapshotService.Restore(battle, paid);
            CheckPaid();
            CollectionAssert.AreEqual(paidLog, Log);
            CheckCards(paid.CardState);
            BattleSnapshotService.Restore(battle, ready);
            CheckReady();
            Run(new MoveAndAttackCommand(fighter.Id, thief.Id, fighter.CurGrid));
            CheckPaid();
            CollectionAssert.AreEqual(paidLog, Log);
            Rewind(0);
            CheckReady();
            BattleSnapshotService.Restore(battle, original);
            CheckCards(original.CardState);
            Assert.IsTrue(Events.Interactables.All(p => p.Status == State.Intact));
            Assert.IsEmpty(Log);
            Assert.IsEmpty(thief.StolenChestIds);
            Assert.IsFalse(thief.IsEscaped || thief.IsDead);
            EmptyLoot();
        }

        [Test]
        public void Rewind_ProgressionNotificationsAndInventoryAreRestoredExactlyOnce()
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.Item, rewardId: Potion, second: Reward.UnitExp, secondAmount: 13);
            var fighter = Fighter(Death.Melee);
            fighter.InitializeBattleProgression(1002, 102, 0, default, 0, false);
            var leader = Leader();
            var thief = Steal(stage, leader, fighter, Death.Melee);
            var pending = leader.ApplyBattleProgressionGain(7, 0);
            battle.RecordProgressionGain(pending);
            var notifications = new List<BattleProgressionGainEvent>();
            commands.ProgressionGained += events => notifications.AddRange(events);
            int index = commands.History.Count;
            for (int i = 0; i < 3; i++)
            {
                Kill(Death.Melee, thief, fighter);
                Assert.AreEqual(2, fighter.Inventory.Count);
                Assert.AreEqual(Potion, fighter.Inventory.Last().Consumable.ConfigItemId);
                Assert.AreEqual(1, notifications.Count(e => e == pending));
                Assert.AreEqual(13 + BattleExpCalculator.KillBase,
                    notifications.Where(e => e.UnitId == fighter.Id).Sum(e => e.ExpGained));
                Assert.IsNull(battle.DrainProgressionEvents());
                notifications.Clear();
                Rewind(index);
                Assert.IsEmpty(notifications);
                Assert.AreEqual(1, fighter.Inventory.Count);
                Assert.AreEqual(0, fighter.BattleExpEarnedTotal);
                Assert.AreEqual(7, leader.BattleExpEarnedTotal);
                Stolen(thief);
            }
            Assert.AreSame(pending, battle.DrainProgressionEvents().Single());
            Assert.IsNull(battle.DrainProgressionEvents());
        }

        private static void AddThiefWave(StageConfig stage, int turn)
        {
            stage.Reinforcements.Add(new StageReinforcementConfig(new JSONObject
            {
                ["stageId"] = stage.Id, ["id"] = 1, ["waveId"] = 1, ["triggerTurn"] = turn,
                ["triggerKind"] = (int)StageReinforcementTriggerCfg.OnTurn, ["stopCondition"] = 0,
                ["zoneMinX"] = 0, ["zoneMinY"] = 0, ["zoneMaxX"] = 0, ["zoneMaxY"] = 0,
                ["dialogueEventId"] = 0, ["announceText"] = "Thief",
                ["spawn"] = new JSONObject
                {
                    ["characterId"] = 2007, ["classId"] = 0, ["level"] = 1, ["x"] = 0, ["y"] = 0,
                    ["isBoss"] = false, ["aiActionPolicy"] = (int)EnemyAiActionPolicyCfg.LootAndEscape,
                    ["aiMovePolicy"] = (int)EnemyAiMovePolicyCfg.Aggressive, ["aiGroupId"] = 0,
                    ["aiActivateTurn"] = 0, ["recoveryThresholdPercent"] = 0, ["allowRetreatToHeal"] = false
                }
            }));
        }

        [Test]
        public void Rewind_RebuiltReinforcementOwnsLootCallback_StaleCarrierCannotClaim()
        {
            var stage = Stage();
            Point(stage, 2, amount: 192);
            AddThiefWave(stage, 1);
            var fighter = Fighter(Death.Skill);
            StartOn(stage, new BattleMap(10, 4), new BattleCardController(new[] { DamageCard() }), Leader(), fighter);
            End();
            var original = battle.Units.GetUnitById(Events.Reinforcements.Single().SpawnedUnitId.Value);
            Assert.IsTrue(original.HasActed);
            Assert.IsFalse(ai.TrySelectNextAction(battle, out _));
            NextEnemyTurn();
            Act(original, ActionType.StealChest, At(2));
            End();
            var carrying = BattleSnapshotService.Capture(battle);
            Rewind(0);
            Assert.IsNull(battle.Units.GetUnitById(original.Id));
            Assert.AreEqual(ReinforcementStatus.Pending, Events.Reinforcements.Single().Status);
            BattleSnapshotService.Restore(battle, carrying);
            var rebuilt = battle.Units.GetUnitById(original.Id);
            Assert.AreNotSame(original, rebuilt);
            Stolen(rebuilt);
            original.ApplyDamage(999);
            Stolen(rebuilt);
            EmptyLoot();
            Assert.AreEqual(1, Log.Count);
            Kill(Death.Skill, rebuilt, fighter);
            Assert.AreEqual(192, Loot.EarnedGold);
            Rewind(0);
            Stolen(rebuilt);
            EmptyLoot();
            Kill(Death.Skill, rebuilt, fighter);
            Assert.AreEqual(192, Loot.EarnedGold);
        }

        [TestCase(Goal.Rout)]
        [TestCase(Goal.Defend)]
        public void Escape_PendingWaveDelaysEarlyVictoryButEscapedUnitsNeverCountAsKills(Goal goal)
        {
            var stage = Stage(goal);
            if (goal == Goal.Defend) stage.DefendGrids.Add(Tile(7));
            stage.EnemyEscapeGrids.Add(Tile(2));
            AddThiefWave(stage, 2);
            var thief = Unit(10, At(1), Policy.LootAndEscape);
            Start(stage, Leader(), thief);
            End();
            Act(thief, ActionType.Escape, At(2));
            Assert.AreEqual(BattleOutcomeType.None, battle.Turns.CurrentOutcome.OutcomeType);
            Assert.IsTrue(BattleReinforcementService.HasPendingWaves(battle));
            NextEnemyTurn();
            var wave = battle.Units.GetUnitById(Events.Reinforcements.Single().SpawnedUnitId.Value);
            Assert.IsTrue(wave.HasActed);
            NextEnemyTurn();
            Act(wave, ActionType.Escape, At(2));
            Outcome(goal == Goal.Rout ? BattleOutcomeReason.AllEnemiesDefeated : BattleOutcomeReason.DefenseHeld);
            Assert.AreEqual(2, Log.Count);
            var report = Settle(CampaignProgressState.CreateNewCampaign());
            Assert.AreEqual(2, report.TotalEnemies);
            Assert.AreEqual(0, report.DefeatedEnemies);
        }

        #endregion

        #region Adversarial inputs and competing objectives

        [TestCase(Policy.LootAndEscape)]
        [TestCase(Policy.RazeVillage)]
        [TestCase(Policy.RushDefendPoint)]
        public void NearestGoal_AdvanceUsesTotalCostEvenWhenOneMovementPointIsStranded(Policy policy)
        {
            // 0(F) . . . A . . 7(F)     A has 3 movement, forest costs 2.
            // Right costs 4, left costs 5. Both best first stops leave 2 cost to go.
            // A coordinate tie-break on remaining distance alone chooses the longer route.
            bool rush = policy == Policy.RushDefendPoint;
            var stage = Stage(rush ? Goal.Defend : Goal.Rout);
            if (rush)
            {
                stage.DefendGrids.Add(Tile(7));
                stage.DefendGrids.Add(Tile(0));
            }
            else if (policy == Policy.RazeVillage)
            {
                Point(stage, 7, id: Village, kind: Kind.Village);
                Point(stage, 0, id: Village + 1, kind: Kind.Village);
            }
            else
            {
                Point(stage, 4);
                stage.EnemyEscapeGrids.Add(Tile(7));
                stage.EnemyEscapeGrids.Add(Tile(0));
            }
            var actor = Unit(10, At(4), policy, move: 3);
            var map = new BattleMap(10, 4);
            map.SetTerrain(At(0), TerrainType.Forest);
            map.SetTerrain(At(7), TerrainType.Forest);
            StartOn(stage, map, null, Leader(), actor);
            End();
            if (policy == Policy.LootAndEscape)
            {
                Act(actor, ActionType.StealChest, At(4));
                NextEnemyTurn();
            }
            Assert.AreEqual(4, DistanceToAny(actor, actor.CurGrid, new HashSet<GridCoord> { At(7) }));
            Assert.AreEqual(5, DistanceToAny(actor, actor.CurGrid, new HashSet<GridCoord> { At(0) }));
            var first = Next();
            Assert.AreEqual(ActionType.Move, first.ActionType);
            Run(first.CreateCommand());
            NextEnemyTurn();
            var arrival = Next();
            Assert.AreEqual(rush ? ActionType.Move :
                policy == Policy.LootAndEscape ? ActionType.Escape : ActionType.RazeVillage, arrival.ActionType);
            Run(arrival.CreateCommand());
            Assert.AreEqual(At(7), actor.CurGrid, $"Moved via {first.Destination} to the more expensive objective.");
            Assert.AreEqual(At(6), first.Destination);
        }

        [Test]
        public void Rush_BlockedNearPointPrefersReachableOpenPointAndBypassesGuard()
        {
            var stage = Stage(Goal.Defend);
            stage.DefendGrids.Add(Tile(1));
            stage.DefendGrids.Add(Tile(3));
            var rusher = Unit(10, At(0), Policy.RushDefendPoint, move: 5);
            var guard = Unit(1, At(1), hp: 1);
            Start(stage, guard, rusher);
            End();
            Act(rusher, ActionType.Move, At(3));
            Assert.AreEqual(1, guard.CurHP);
            Outcome(BattleOutcomeReason.DefensePointBreached, BattleOutcomeType.PlayerDefeat);
        }

        [TestCase(Policy.LootAndEscape)]
        [TestCase(Policy.RazeVillage)]
        public void Runner_ManhattanNearestBehindWallLosesToCheaperTarget(Policy role)
        {
            var stage = Stage();
            var kind = role == Policy.LootAndEscape ? Kind.Chest : Kind.Village;
            Point(stage, 2, id: 99, kind: kind);
            Point(stage, 7, kind: kind);
            var actor = Unit(10, At(4), role, move: 4);
            var map = new BattleMap(10, 4);
            map.SetTerrain(At(3), TerrainType.Wall);
            StartOn(stage, map, null, Leader(), actor);
            End();
            bool theft = role == Policy.LootAndEscape;
            Act(actor, theft ? ActionType.StealChest : ActionType.RazeVillage, At(7));
            CheckPoint(99, State.Intact);
            CheckPoint(Chest, theft ? State.Stolen : State.Destroyed);
        }

        [TestCase(Policy.LootAndEscape)]
        [TestCase(Policy.RazeVillage)]
        [TestCase(Policy.RushDefendPoint)]
        public void WoundedRunner_NoHealingDetourWhileProgressIsPossible(Policy policy)
        {
            bool rush = policy == Policy.RushDefendPoint;
            var stage = Stage(rush ? Goal.Defend : Goal.Rout);
            if (rush) stage.DefendGrids.Add(Tile(6));
            else Point(stage, 6, kind: policy == Policy.RazeVillage ? Kind.Village : Kind.Chest);
            var actor = Unit(10, At(0), policy, potions: 1, healThreshold: 50);
            actor.ApplyDamage(12);
            Start(stage, Leader(), actor);
            End();
            Act(actor, ActionType.Move, At(3));
            Assert.AreEqual(8, actor.CurHP);
            Assert.AreEqual(3, actor.Inventory[1].RemainingUses);
        }

        [TestCase(Policy.LootAndEscape)]
        [TestCase(Policy.RazeVillage)]
        public void MapCommands_RejectWrongSideRoleReplaysAndMalformedPathsBeforeTouchingTrap(Policy role)
        {
            var stage = Stage();
            bool theft = role == Policy.LootAndEscape;
            Point(stage, 2, kind: theft ? Kind.Chest : Kind.Village);
            stage.EnemyEscapeGrids.Add(Tile(1));
            var leader = Unit(1, At(2, 1));
            var actor = Unit(10, At(0), role);
            var ordinary = Unit(11, At(1, 1), Policy.Attack);
            Start(stage, leader, actor, ordinary);
            battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Player, 0);
            IBattleCommand Command(BattleUnit u, params GridCoord[] path) => theft
                ? (IBattleCommand)new EnemyStealChestCommand(u.Id, path)
                : new EnemyRazeVillageCommand(u.Id, path);
            var valid = new[] { At(0), At(1), At(2) };
            Reject(Command(leader, leader.CurGrid, At(2)));
            Reject(Command(actor, valid));
            End();
            Reject(Command(ordinary, ordinary.CurGrid, At(1), At(2)));
            Reject(Command(actor));
            Reject(Command(actor, At(0), At(2)));
            Reject(Command(actor, At(1), At(2)));
            Reject(Command(actor, At(0), At(1), At(0), At(1), At(2)));
            Reject(new EnemyEscapeCommand(actor.Id, At(1)));
            Assert.AreEqual(At(0), actor.CurGrid);
            Assert.IsTrue(actor.CanAct && ordinary.CanAct);
            Assert.IsTrue(battle.Map.TryGetOverlay(At(1), out _));
            Assert.IsEmpty(Log);
            CheckPoint(Chest, State.Intact);
            var command = Command(actor, valid);
            valid[1] = At(9, 3);
            CheckTrap(Run(command), actor, At(1), false);
            Reject(command);
            CheckPoint(Chest, State.Intact);
            EmptyLoot();
            Assert.IsEmpty(Log);
        }

        [Test]
        public void LastChest_SecondThiefReplansToEscape_NoDuplicateClaimOnFreedTile()
        {
            var stage = Stage();
            Point(stage, 2, amount: 155);
            stage.EnemyEscapeGrids.Add(Tile(3, 1));
            var first = Unit(10, At(0), Policy.LootAndEscape);
            var second = Unit(11, At(0, 1), Policy.LootAndEscape);
            var fighter = Unit(2, At(3), attack: 30);
            Start(stage, first, second, fighter, Leader());
            End();
            Assert.IsTrue(new AggressiveEnemyActionProvider().TryPlan(battle, second, out var stale));
            Assert.AreEqual(ActionType.StealChest, stale.ActionType);
            Act(first, ActionType.StealChest, At(2));
            Assert.IsFalse(Events.DestroyInteractable(Chest), "A stolen chest is no longer an intact target.");
            Reject(stale.CreateCommand());
            Act(second, ActionType.Escape, At(3, 1));
            Stolen(first);
            Assert.IsTrue(second.IsEscaped);
            CheckEvent(1, MapEvent.Escaped, second, null, 1, At(3, 1));
            End();
            Run(new MoveAndAttackCommand(fighter.Id, first.Id, fighter.CurGrid));
            Outcome(BattleOutcomeReason.AllEnemiesDefeated);
            CheckPoint(Chest, State.Claimed);
            Assert.AreEqual(BonusObjectiveStatus.Achieved, CurrentBonus.Status);
            Assert.AreEqual(155, Loot.EarnedGold);
            var summary = BattleResultSummaryQuery.Create(battle, 0);
            Assert.AreEqual(1, summary.DefeatedEnemies);
            Assert.AreEqual(2, summary.TotalEnemies);
        }

        [Test]
        public void LostBeatsStolen_AnotherRecoveryCannotRepairTheBonus()
        {
            var stage = Stage(Goal.Seize);
            Point(stage, 1, amount: 99);
            Point(stage, 1, 2, Chest + 1, amount: 88);
            stage.EnemyEscapeGrids.Add(Tile(2));
            var a = Unit(10, At(0), Policy.LootAndEscape);
            var b = Unit(11, At(0, 2), Policy.LootAndEscape);
            var fighter = Unit(2, At(2, 2), attack: 30);
            Start(stage, Leader(), fighter, a, b);
            End();
            Act(a, ActionType.StealChest, At(1));
            Act(b, ActionType.StealChest, At(1, 2));
            NextEnemyTurn();
            Act(a, ActionType.Escape, At(2));
            CheckPoint(Chest, State.Lost);
            CheckPoint(Chest + 1, State.Stolen);
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
            Run(new MoveAndWaitCommand(b.Id, b.CurGrid));
            End();
            Reject(new MoveAndInteractCommand(fighter.Id, At(1), Chest));
            Run(new MoveAndAttackCommand(fighter.Id, b.Id, fighter.CurGrid));
            CheckPoint(Chest + 1, State.Claimed);
            Assert.AreEqual(88, Loot.EarnedGold);
            Assert.AreEqual(1, CurrentBonus.Completed);
            Assert.AreEqual(2, CurrentBonus.Required);
            Assert.AreEqual(BonusObjectiveStatus.Failed, CurrentBonus.Status);
        }

        [TestCase(Reward.Item, 99999, 1)]
        [TestCase(Reward.Weapon, 99999, 1)]
        [TestCase(Reward.CardToHand, 99999, 1)]
        [TestCase(Reward.Gold, 0, int.MaxValue)]
        public void Recovery_UncreditableSecondaryRewardCannotStrandDeadCarrier(Reward kind, int id, int amount)
        {
            var stage = Stage();
            Point(stage, 2, amount: 1, second: kind, secondId: id, secondAmount: amount);
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            var fighter = Fighter(Death.Melee);
            Start(stage, Leader(), fighter, thief);
            End();
            // Early validation is fine. If theft is accepted, lethal damage must be
            // atomic even for bad data. Never leave a 0 HP carrier in a live battle.
            var steal = commands.Execute(new EnemyStealChestCommand(thief.Id, At(2)));
            if (!steal.IsSuccess)
            {
                Assert.AreEqual(At(0), thief.CurGrid);
                Assert.IsTrue(thief.CanAct);
                Assert.IsEmpty(Log);
                CheckPoint(Chest, State.Intact);
            }
            else
            {
                Stolen(thief);
                End();
                int before = commands.History.Count;
                BattleCommandResult hit;
                try
                {
                    hit = commands.Execute(new MoveAndAttackCommand(fighter.Id, thief.Id, fighter.CurGrid));
                }
                catch (InvalidOperationException error)
                {
                    throw new InvalidOperationException($"{error.Message} HP={thief.CurHP}, status={Events.GetInteractable(Chest).Status}, " +
                        $"carried={thief.StolenChestIds.Count}, history delta={commands.History.Count - before}, " +
                        $"outcome={battle.Turns.CurrentOutcome.OutcomeType}", error);
                }
                if (!hit.IsSuccess)
                {
                    Assert.AreEqual(before, commands.History.Count);
                    Assert.IsTrue(fighter.CanAct);
                    Assert.AreEqual(20, thief.CurHP);
                    Stolen(thief);
                }
                else
                {
                    Assert.IsTrue(thief.IsDead);
                    Assert.IsEmpty(thief.StolenChestIds);
                    Assert.AreNotEqual(State.Stolen, Events.GetInteractable(Chest).Status);
                    Rewind(before);
                    Stolen(thief);
                }
            }
            EmptyLoot();
        }

        [Test]
        public void Recovery_RealKillerKeepsUnequippableBowAndCarryOnlyItemThroughRedeploy()
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.Weapon, rewardId: 1003, second: Reward.Item, secondId: 101);
            var leader = LubanBattleFactory.CreateBattleUnit(new UnitId(1), Faction.Player,
                new LubanUnitDeployment(1001, At(3), isCommander: true,
                    weaponIdsOverride: new[] { 1001 }, itemIdsOverride: Array.Empty<int>()));
            var thief = Unit(10, At(0), Policy.LootAndEscape, hp: 5);
            Start(stage, leader, thief);
            End();
            Act(thief, ActionType.StealChest, At(2));
            End();
            Run(new MoveAndAttackCommand(leader.Id, thief.Id, leader.CurGrid));
            Recovered(thief, leader);
            CheckConvoy(0, 0);
            var campaign = CampaignProgressState.CreateNewCampaign();
            Settle(campaign);
            var saved = campaign.RosterState.GetOrCreateCharacter(1001);
            CollectionAssert.AreEqual(new[] { 1001, 1003 }, saved.WeaponIds);
            var rebuilt = LubanBattleFactory.CreateBattleUnit(leader.Id, Faction.Player, saved.ToDeployment(At(0), true));
            Assert.AreEqual(1001, rebuilt.EquippedWeapon.ConfigWeaponId);
            Assert.IsFalse(rebuilt.CanEquipInventorySlot(1));
            Assert.AreEqual(101, rebuilt.Inventory[2].Consumable.ConfigItemId);
            Assert.AreEqual(ConsumableEffectKind.CarryOnly, rebuilt.Inventory[2].Consumable.EffectKind);
        }

        #endregion

        #region Additional phase and settlement boundaries

        [Test]
        public void BurningTile_OneHpCarrierDiesAtEnemyTurnStartAndPaysCommander()
        {
            // Burning is a map overlay. Exercise it separately from Poisoned and the
            // percent-HP bleed status. One HP avoids assuming a specific fire formula.
            var stage = Stage();
            Point(stage, 2, reward: Reward.UnitExp, amount: 8, second: Reward.Item, secondId: Potion);
            var leader = Leader();
            var thief = Steal(stage, leader, Fighter(Death.Poison), Death.Poison);
            thief.ApplyDamage(thief.CurHP - 1);
            battle.Map.SetOverlay(thief.CurGrid, TileOverlayType.Burning, Faction.Player, 2, power: 20);
            Assert.IsTrue(battle.Map.IsBurning(thief.CurGrid));
            End();
            Assert.IsTrue(thief.IsDead, "The carrier started its turn on an active burning tile at 1 HP.");
            Recovered(thief);
            CheckConvoy(0, 1);
            Assert.AreEqual(8, leader.BattleExpEarnedTotal);
            Outcome(BattleOutcomeReason.AllEnemiesDefeated);
        }

        [Test]
        public void Trap_SurvivesImpactThenDiesToFirstBleedBeforeTakingAnyAction()
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.Weapon, rewardId: Sword, second: Reward.UnitExp, secondAmount: 14);
            stage.EnemyEscapeGrids.Add(Tile(5));
            var leader = Leader();
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            thief.ApplyDamage(12);
            Start(stage, leader, thief);
            End();
            Act(thief, ActionType.StealChest, At(2));
            NextEnemyTurn();
            battle.Map.SetOverlay(At(3), TileOverlayType.Trap, Faction.Player, 0, 2, 20);
            var hit = Act(thief, ActionType.Escape, At(5));
            Assert.IsTrue(hit.TrapTrigger.HasValue);
            Assert.AreEqual(4, thief.CurHP);
            Stolen(thief);
            EmptyLoot();
            End();
            int index = commands.History.Count;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var tick = End().PhaseTransition.Value.TurnStartStatusEvents.Single();
                Assert.AreEqual(UnitStatusType.PercentMaxHpDot, tick.StatusType);
                Assert.AreEqual(4, tick.DamageDealt);
                Assert.IsTrue(tick.UnitDefeated);
                Outcome(BattleOutcomeReason.AllEnemiesDefeated);
                Recovered(thief);
                CheckConvoy(1, 0);
                Assert.AreEqual(14, leader.BattleExpEarnedTotal);
                Rewind(index);
                Stolen(thief);
                Assert.AreEqual(4, thief.CurHP);
                Assert.IsTrue(thief.IsRooted);
                Assert.AreEqual(0, leader.BattleExpEarnedTotal);
                EmptyLoot();
            }
        }

        [Test]
        public void Trap_EnemyOwnedSnareStillStopsPlayerWithoutImmediateDamage()
        {
            var leader = Unit(1, At(0));
            Start(Stage(), leader, Unit(10, At(8), Policy.LootAndEscape));
            battle.Map.SetOverlay(At(1), TileOverlayType.Trap, Faction.Enemy, 0, 2, 20);
            var hit = Run(new MoveAndWaitCommand(leader.Id, At(3)));
            Assert.AreEqual(At(1), hit.TrapTrigger.Value.TrapGrid);
            Assert.IsTrue(leader.IsRooted);
            Assert.AreEqual(20, leader.CurHP);
            End();
            End();
            Assert.AreEqual(16, leader.CurHP);
            Assert.IsEmpty(Log);
        }

        [Test]
        public void Escape_ExplicitPathCannotJumpTrapOrSpendMovementOnInvalidExit()
        {
            var stage = Stage();
            Point(stage, 2, amount: 60);
            stage.EnemyEscapeGrids.Add(Tile(5));
            var thief = Steal(stage, Leader(), Fighter(Death.Bleed), Death.Bleed);
            battle.Map.SetOverlay(At(3), TileOverlayType.Trap, Faction.Player, 0, 2, 20);
            End();
            Reject(new EnemyEscapeCommand(thief.Id, new[] { At(2), At(4), At(5) }));
            Reject(new EnemyEscapeCommand(thief.Id, new[] { At(2), At(3), At(4) }));
            Assert.IsTrue(battle.Map.TryGetOverlay(At(3), out _));
            Assert.AreEqual(At(2), thief.CurGrid);
            Assert.IsTrue(thief.CanAct);
            CheckTrap(Run(new EnemyEscapeCommand(thief.Id, new[] { At(2), At(3), At(4), At(5) })),
                thief, At(3), false);
            Stolen(thief);
            Assert.AreEqual(1, Log.Count);
            EmptyLoot();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Recovery_RescueWithoutDeckHonorsPermanentUnlockFlag(bool unlock)
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.CardToHand, rewardId: Rescue, unlock: unlock);
            var fighter = Fighter(Death.Ranged);
            var thief = Steal(stage, Leader(), fighter, Death.Ranged);
            Assert.IsFalse(Cards.HasDeck);
            Kill(Death.Ranged, thief, fighter);
            Assert.AreEqual(Rescue, Cards.Hand.Single().Profile.ConfigId);
            Assert.IsEmpty(Cards.DrawPile);
            Assert.IsEmpty(Cards.DiscardPile);
            Assert.IsEmpty(Cards.ExhaustPile);
            var campaign = CampaignProgressState.CreateNewCampaign();
            Settle(campaign);
            CollectionAssert.AreEqual(unlock ? new[] { Rescue } : Array.Empty<int>(), campaign.UnlockedCardIds);
        }

        [Test]
        public void CapRecovery_PositiveRewardsCannotWrapLedgerNegative()
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.CampaignXpCap, amount: int.MaxValue,
                second: Reward.CampaignXpCap, secondAmount: 1);
            var thief = Unit(10, At(0), Policy.LootAndEscape);
            var fighter = Fighter(Death.Melee);
            Start(stage, Leader(), fighter, thief);
            End();
            if (!commands.Execute(new EnemyStealChestCommand(thief.Id, At(2))).IsSuccess)
            {
                CheckPoint(Chest, State.Intact);
                EmptyLoot();
                return;
            }
            End();
            var hit = commands.Execute(new MoveAndAttackCommand(fighter.Id, thief.Id, fighter.CurGrid));
            if (!hit.IsSuccess)
            {
                Stolen(thief);
                EmptyLoot();
                return;
            }
            Assert.GreaterOrEqual(Loot.PendingBonusXpCap, 0);
            if (Events.GetInteractable(Chest).Status == State.Claimed)
                Assert.AreEqual(int.MaxValue, Loot.PendingBonusXpCap, "A successful capped credit cannot lose both amounts.");
        }

        [Test]
        public void CapSettlement_NearLimitCannotSilentlyLoseCapWhileCommittingOtherLoot()
        {
            var stage = Stage();
            Point(stage, 2, reward: Reward.CampaignXpCap, amount: 4,
                second: Reward.CardUnlockPool, secondId: Rescue);
            var campaign = CampaignProgressState.CreateNewCampaign();
            campaign.CampaignXpCap = int.MaxValue - 1;
            var prep = new PrepSessionState(stage, rosterState: campaign.RosterState);
            var before = SavedData(campaign);
            var fighter = Fighter(Death.Melee);
            var thief = Steal(stage, Leader(), fighter, Death.Melee);
            Kill(Death.Melee, thief, fighter);
            Assert.AreEqual(4, Loot.PendingBonusXpCap);
            try
            {
                BattleSettlementService.ApplyVictorySettlement(campaign, prep, battle, 0);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is OverflowException)
            {
                Assert.AreEqual(before, SavedData(campaign), "Overflow rejection must be atomic.");
                return;
            }
            CollectionAssert.Contains(campaign.UnlockedCardIds, Rescue);
            Assert.AreEqual(int.MaxValue, campaign.CampaignXpCap, "A successful settlement must credit available headroom.");
        }

        #endregion
    }
}
