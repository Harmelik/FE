using System.Collections.Generic;
using System.IO;
using System.Linq;
using FE.Core;
using NUnit.Framework;
using Config = FE.Core.Config.Config;

namespace FE.Tests
{
    public sealed class T3EnemyAiTests
    {
        private static GridCoord At(int x, int y = 0) => new GridCoord(x, y);

        private static BattleUnit Unit(int id, GridCoord grid, Faction faction = Faction.Enemy,
            int move = 0, int attack = 8, int defense = 0, int hp = 20, int range = 1,
            int hit = 100, int avoid = 0, int magic = 0, WeaponCategory weapon = WeaponCategory.Sword,
            EnemyAiProfile profile = null, bool boss = false, bool commander = false,
            bool potion = false, MovementType movementType = MovementType.Foot, int[] passives = null,
            WeaponProfile alternateWeapon = null)
        {
            var damageType = weapon == WeaponCategory.Tome ? DamageType.Magical : DamageType.Physical;
            var equipped = new WeaponProfile("Weapon", weapon, damageType, 0, 0, 0, 1, range);
            var items = new List<InventoryItemEntry> { InventoryItemEntry.FromWeapon(equipped) };
            if (alternateWeapon != null) items.Add(InventoryItemEntry.FromWeapon(alternateWeapon));
            if (potion)
                items.Add(InventoryItemEntry.FromConsumable(new ConsumableProfile(
                    "potion", "伤药", "", ConsumableEffectKind.HealSelf, 6, 2)));
            return new BattleUnit(new UnitId(id), faction, "Unit" + id, 1,
                new UnitClassProfile("Class", weapon, move, movementType), equipped,
                new UnitStats(hp, attack, defense, magic, 0, hit, avoid), grid,
                boss, items, commander, personalPassiveIds: passives, aiProfile: profile);
        }

        private static BattleContext Battle(int width, int height, params BattleUnit[] units)
            => Battle(width, height, null, units);

        private static BattleContext Battle(int width, int height, BattleCardController cards, params BattleUnit[] units)
        {
            var map = new BattleMap(width, height);
            var roster = new BattleUnitController();
            foreach (BattleUnit unit in units) Assert.IsNotNull(roster.AddUnit(unit, map));
            return new BattleContext(map, roster, new SeededBattleRandom(1), new BattleTurnController(roster), cards: cards);
        }

        private static BattleCommandProcessor BeginEnemyPhase(BattleContext context, int difficulty = 2)
        {
            if (difficulty != 2)
                context.SetEnemyAiRules(new EnemyAiDifficultyRules(true, difficulty >= 2, difficulty == 3, difficulty));
            var processor = new BattleCommandProcessor(context);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.AreEqual(BattlePhase.EnemyPhase, context.Turns.CurrentPhase);
            return processor;
        }

        private static EnemyActionPlan Next(BattleContext context)
        {
            Assert.IsTrue(new EnemyPhaseCoordinator().TrySelectNextAction(context, out var plan));
            return plan;
        }

        private static EnemyActionPlan Single(BattleContext context, BattleUnit unit)
        {
            Assert.IsTrue(new AggressiveEnemyActionProvider().TryPlan(context, unit, out var plan));
            return plan;
        }

        private static BattleCommandResult Execute(BattleCommandProcessor processor, EnemyActionPlan plan)
        {
            IBattleCommand command = plan.ActionType switch
            {
                EnemyActionType.Attack => new MoveAndAttackCommand(
                    plan.UnitId, plan.TargetUnitId.Value, plan.Destination, plan.EquipWeaponSlotIndex),
                EnemyActionType.HealAlly => new MoveAndHealAllyCommand(
                    plan.UnitId, plan.TargetUnitId.Value, plan.Destination),
                EnemyActionType.UseItem => new MoveAndUseItemCommand(plan.UnitId, plan.Destination, plan.ItemSlotIndex),
                _ => new MoveAndWaitCommand(plan.UnitId, plan.Destination)
            };
            BattleCommandResult result = processor.Execute(command);
            Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
            return result;
        }

        [TestCase(TerrainType.Wall, MovementType.Foot, 1, 0)]
        [TestCase(TerrainType.Mountain, MovementType.Foot, 1, 0)]
        [TestCase(TerrainType.Mountain, MovementType.Flying, 3, 2)]
        public void Pursuit_LeavesDeadEndOrFliesOverMountain(TerrainType terrain, MovementType type, int x, int y)
        {
            var enemy = Unit(2, At(1, 2), move: 2, movementType: type);
            var ctx = Battle(6, 5, enemy, Unit(1, At(5, 2), Faction.Player));
            for (int row = 1; row < 5; row++) ctx.Map.SetTerrain(At(2, row), terrain);
            BeginEnemyPhase(ctx);
            Assert.AreEqual(At(x, y), Next(ctx).Destination);
        }

        [Test]
        public void Pursuit_ForestEntryCostsFavorLongerPlainRoad()
        {
            var ctx = Battle(6, 2, Unit(2, At(0, 1), move: 2), Unit(1, At(5, 1), Faction.Player));
            for (int x = 1; x <= 3; x++) ctx.Map.SetTerrain(At(x, 1), TerrainType.Forest);
            BeginEnemyPhase(ctx);
            Assert.AreEqual(At(1, 0), Next(ctx).Destination);
        }

        [Test]
        public void Position_PrefersArrayAndCoverButAvoidsBurning()
        {
            var ctx = Battle(3, 3, Unit(2, At(0, 0), move: 2), Unit(1, At(1, 1), Faction.Player));
            ctx.Map.SetTerrain(At(1, 0), TerrainType.Forest);
            BeginEnemyPhase(ctx);
            Assert.AreEqual(At(1, 0), Next(ctx).Destination);
            ctx.Map.SetTerrain(At(0, 1), TerrainType.EmpowermentArray);
            Assert.AreEqual(At(0, 1), Next(ctx).Destination);
            Assert.IsTrue(ctx.Map.RemoveOverlay(At(0, 1)));
            Assert.IsFalse(ctx.Map.TryGetOverlay(At(0, 1), out _));
            Assert.AreEqual(TerrainType.Plain, ctx.Map.GetTerrainType(At(0, 1)));
            Assert.AreEqual(At(1, 0), Next(ctx).Destination);
            ctx.Map.SetOverlay(At(1, 0), TileOverlayType.Burning, Faction.Player);
            Assert.IsTrue(ctx.Map.IsBurning(At(1, 0)));
            Assert.AreEqual(At(0, 1), Next(ctx).Destination);
        }

        [TestCase(EnemyAiMovePolicy.Guard1Turn, 3, true)]
        [TestCase(EnemyAiMovePolicy.Guard1Turn, 4, false)]
        [TestCase(EnemyAiMovePolicy.Guard2Turn, 5, true)]
        [TestCase(EnemyAiMovePolicy.Guard2Turn, 6, false)]
        public void Guard_UsesRealReachAndLatchesGroupAcrossTurnsUntilRewind(
            EnemyAiMovePolicy policy, int distance, bool wakes)
        {
            var guard = Unit(2, At(0), move: 2, profile: new EnemyAiProfile(movePolicy: policy, aiGroupId: 7));
            var linked = Unit(3, At(9), move: 1, profile: new EnemyAiProfile(
                movePolicy: EnemyAiMovePolicy.ActivateOnTurn, aiGroupId: 7));
            var other = Unit(4, At(10), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn));
            var ctx = Battle(11, 1, other, linked, guard, Unit(1, At(distance), Faction.Player));
            BattleSnapshot before = BattleSnapshotService.Capture(ctx);
            var processor = BeginEnemyPhase(ctx, 3);
            Assert.AreEqual(wakes, guard.IsAiAggroActivated);
            Assert.AreEqual(wakes, linked.IsAiAggroActivated);
            Assert.IsFalse(other.IsAiAggroActivated);
            Assert.AreEqual(wakes ? EnemyActionType.Move : EnemyActionType.Wait, Single(ctx, linked).ActionType);
            ctx.Map.SetTerrain(At(1), TerrainType.Wall);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.AreEqual(wakes, guard.IsAiAggroActivated);
            BattleSnapshotService.Restore(ctx, before);
            Assert.IsFalse(guard.IsAiAggroActivated || linked.IsAiAggroActivated);
            Assert.AreSame(guard.AiProfile, before.UnitStates.Single(s => s.UnitId == guard.Id).AiProfile);
            Assert.AreEqual(2, ctx.EnemyAiRules.DifficultyId);
            Assert.IsFalse(ctx.EnemyAiRules.IgnoreZeroDamageTargets);
            Assert.IsTrue(ctx.EnemyAiRules.CoordinatedLethal);
        }

        [Test]
        public void Guard2_CannotPoolUnusedMovementOrCrossWalls()
        {
            var guard = Unit(2, At(0), move: 3, profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard2Turn));
            var ctx = Battle(5, 1, guard, Unit(1, At(4), Faction.Player));
            for (int x = 1; x <= 3; x++) ctx.Map.SetTerrain(At(x), TerrainType.Forest);
            BeginEnemyPhase(ctx);
            // Three steps costing 2 each cannot be split into two budgets of 3.
            Assert.AreEqual(EnemyActionType.Wait, Next(ctx).ActionType);
            ctx.Map.SetTerrain(At(2), TerrainType.Wall);
            Assert.AreEqual(EnemyActionType.Wait, Next(ctx).ActionType);
            ctx.Map.SetTerrain(At(2), TerrainType.Plain);
            Assert.AreEqual(EnemyActionType.Move, Next(ctx).ActionType);
        }

        [Test]
        public void ActivateOnTurn_ActivatesGroupAtExactTurnAndRewinds()
        {
            var timed = Unit(2, At(0), move: 1, profile: new EnemyAiProfile(
                movePolicy: EnemyAiMovePolicy.ActivateOnTurn, aiGroupId: 1, aiActivateTurn: 2));
            var ally = Unit(3, At(1), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn, aiGroupId: 1));
            var ctx = Battle(6, 1, timed, ally, Unit(1, At(5), Faction.Player));
            var processor = BeginEnemyPhase(ctx);
            Assert.IsFalse(timed.IsAiAggroActivated);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.AreEqual(2, ctx.Turns.TurnNumber);
            Assert.IsTrue(timed.IsAiAggroActivated && ally.IsAiAggroActivated);
            Assert.IsTrue(processor.TryRewindToBefore(1));
            Assert.IsFalse(timed.IsAiAggroActivated || ally.IsAiAggroActivated);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Hit_WeaponOrCardAlertsGroupEvenThroughShield(bool skill)
        {
            var guard = Unit(2, At(2), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn, aiGroupId: 4));
            var ally = Unit(3, At(4), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.ActivateOnTurn, aiGroupId: 4));
            var hero = Unit(1, At(0), Faction.Player, range: 2, magic: 9);
            var ctx = Battle(5, 1, guard, ally, hero);
            guard.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 30));
            BattleSnapshot before = BattleSnapshotService.Capture(ctx);
            if (skill)
            {
                CardEffectResolver.Resolve(ctx, new CardInstance(new CardInstanceId(1),
                    DefaultBattleCardCatalog.CreateArcaneBoltCard()), CardPlayTarget.ForUnit(guard.Id, hero.Id), 2);
            }
            else
            {
                Assert.IsTrue(new MoveAndAttackCommand(hero.Id, guard.Id, hero.CurGrid).Execute(ctx).IsSuccess);
            }
            Assert.Less(guard.Shield, 30);
            Assert.AreEqual(20, guard.CurHP);
            Assert.IsTrue(guard.IsAiAggroActivated && ally.IsAiAggroActivated);
            BattleSnapshotService.Restore(ctx, before);
            Assert.AreEqual(30, guard.Shield);
            Assert.IsFalse(guard.IsAiAggroActivated || ally.IsAiAggroActivated);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Hit_FullyResistedCardAlertsOnlyVictimsGroupAndRewinds(bool magical)
        {
            var guard = Unit(2, At(2), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn, aiGroupId: 4));
            var linked = Unit(3, At(4), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.ActivateOnTurn, aiGroupId: 4));
            var other = Unit(4, At(5), profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn, aiGroupId: 5));
            var caster = Unit(1, At(0), Faction.Player, magic: 9);
            guard.AddStatus(new UnitStatusInstance(magical ? UnitStatusType.MagicDefDelta : UnitStatusType.PhyDefDelta, 30));
            var damage = magical ? CardEffectAtom.MagicalDamage(3) : CardEffectAtom.PhysicalDamage(3);
            var skill = CardProfile.CreateComposable("strike", "Strike", "", 1, CardCastMode.UnitSkill,
                CardTargetKind.EnemyUnit, CardColor.Red, new[] { damage }, minRange: 1, maxRange: 2);
            var cards = new BattleCardController(new[] { skill });
            var ctx = Battle(6, 1, cards, caster, guard, linked, other);
            var processor = new BattleCommandProcessor(ctx);
            var card = cards.Hand.Single();
            Assert.IsFalse(guard.IsAiAggroActivated || linked.IsAiAggroActivated);

            var result = processor.Execute(new PlayCardCommand(card.InstanceId, CardPlayTarget.ForUnit(guard.Id, caster.Id)));
            Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
            var hit = result.CardPlayResult.Value.UnitHits.Single();
            Assert.AreEqual(guard.Id, hit.UnitId);
            Assert.AreEqual(0, hit.DamageDealt);
            Assert.AreEqual(0, hit.ShieldAbsorbed);
            Assert.IsTrue(guard.IsAiAggroActivated && linked.IsAiAggroActivated);
            Assert.IsFalse(other.IsAiAggroActivated);

            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.IsFalse(guard.IsAiAggroActivated || linked.IsAiAggroActivated);
            Assert.IsFalse(caster.HasActed);
            Assert.AreEqual(card.InstanceId, cards.Hand.Single().InstanceId);
        }

        [TestCase(EnemyAiMovePolicy.Stationary)]
        [TestCase(EnemyAiMovePolicy.Guard1Turn)]
        public void DangerPreview_DoesNotRevealPolicy(EnemyAiMovePolicy policy)
        {
            var guard = Unit(2, At(0), move: 3, range: 2, profile: new EnemyAiProfile(movePolicy: policy));
            var ctx = Battle(7, 1, guard, Unit(1, At(6), Faction.Player));
            var threats = EnemyThreatQuery.GetThreatSources(ctx, At(5));
            Assert.AreEqual(1, threats.Count);
            Assert.AreEqual(At(3), threats[0].AttackPosition);
            Assert.IsFalse(guard.IsAiAggroActivated);
            BeginEnemyPhase(ctx);
            Assert.AreEqual(EnemyActionType.Wait, Next(ctx).ActionType);
        }

        [TestCase(EnemyAiActionPolicy.AttackStationary, EnemyAiMovePolicy.Aggressive)]
        [TestCase(EnemyAiActionPolicy.Attack, EnemyAiMovePolicy.Stationary)]
        public void Stationary_AttacksWithoutLeavingPost(EnemyAiActionPolicy action, EnemyAiMovePolicy move)
        {
            var enemy = Unit(2, At(1), move: 3, profile: new EnemyAiProfile(action, move));
            var ctx = Battle(5, 1, enemy, Unit(1, At(0), Faction.Player), Unit(3, At(4), Faction.Player, hp: 1));
            BeginEnemyPhase(ctx);
            var plan = Next(ctx);
            Assert.AreEqual(enemy.CurGrid, plan.Destination);
            Assert.AreEqual(new UnitId(1), plan.TargetUnitId);
        }

        private static BattleUnit Wounded(GridCoord grid, bool boss = false)
        {
            var patient = Unit(2, grid, move: 2, potion: true, boss: boss,
                profile: new EnemyAiProfile(movePolicy: boss ? EnemyAiMovePolicy.Stationary : EnemyAiMovePolicy.Aggressive,
                    recoveryThresholdPercent: 50, allowRetreatToHeal: !boss));
            patient.ApplyDamage(10);
            return patient;
        }

        [Test]
        public void Recovery_RetreatsBeyondPlayerMovementDrinksAndRewinds()
        {
            var enemy = Wounded(At(1));
            var ctx = Battle(6, 1, Unit(1, At(0), Faction.Player, move: 1), enemy);
            var processor = BeginEnemyPhase(ctx);
            Assert.IsTrue(enemy.IsInRecoveryMode);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.UseItem, plan.ActionType);
            Assert.AreEqual(1, plan.ItemSlotIndex);
            Assert.AreEqual(At(3), plan.Destination);
            var result = Execute(processor, plan);
            Assert.AreEqual(6, result.ItemUseResult.Value.HealAmount);
            Assert.AreEqual(1, enemy.Inventory[1].RemainingUses);
            Assert.IsFalse(enemy.IsInRecoveryMode);
            Assert.IsTrue(processor.TryRewindToBefore(1));
            Assert.IsTrue(enemy.IsInRecoveryMode);
            Assert.AreEqual(At(1), enemy.CurGrid);
            Assert.AreEqual(10, enemy.CurHP);
            Assert.AreEqual(2, enemy.Inventory[1].RemainingUses);
        }

        [Test]
        public void Recovery_StaysLatchedBetweenEntryAndExitThresholds()
        {
            var enemy = Wounded(At(0));
            enemy.Heal(5);
            Assert.IsTrue(enemy.IsInRecoveryMode);
            enemy.Heal(1);
            Assert.IsFalse(enemy.IsInRecoveryMode);
            enemy.ApplyDamage(5);
            Assert.IsFalse(enemy.IsInRecoveryMode);
            enemy.ApplyDamage(1);
            Assert.IsTrue(enemy.IsInRecoveryMode);
        }

        [Test]
        public void Recovery_EncircledFightsInsteadOfDrinking()
        {
            var enemy = Wounded(At(1));
            var ctx = Battle(4, 1, Unit(1, At(0), Faction.Player, move: 2), enemy);
            BeginEnemyPhase(ctx);
            Assert.AreEqual(EnemyActionType.Attack, Next(ctx).ActionType);
        }

        [Test]
        public void Recovery_StationaryBossDrinksInPlace()
        {
            var boss = Wounded(At(1), true);
            var ctx = Battle(4, 1, Unit(1, At(0), Faction.Player, move: 2), boss);
            var processor = BeginEnemyPhase(ctx);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.UseItem, plan.ActionType);
            Assert.AreEqual(boss.CurGrid, plan.Destination);
            Execute(processor, plan);
            Assert.AreEqual(16, boss.CurHP);
            Assert.IsTrue(boss.HasActed);
        }

        [Test]
        public void Recovery_StationaryBossDrinksInPlaceDespiteBreakWithFollowUp()
        {
            var boss = Wounded(At(1), true);
            var hero = Unit(1, At(2), Faction.Player, weapon: WeaponCategory.Axe);
            var ally = Unit(3, At(3), attack: 4, weapon: WeaponCategory.Axe);
            var ctx = Battle(4, 1, boss, hero, ally);
            var processor = BeginEnemyPhase(ctx);
            Assert.IsTrue(CombatForecastQuery.TryCalculate(ctx, boss, hero, boss.CurGrid, out var forecast));
            Assert.IsTrue(forecast.WillBreakDefender);
            Assert.AreEqual(EnemyActionType.Attack, Single(ctx, ally).ActionType);
            Assert.AreEqual(EnemyActionType.UseItem, Single(ctx, boss).ActionType);

            var plan = Next(ctx);
            Assert.AreEqual(boss.Id, plan.UnitId);
            Assert.AreEqual(EnemyActionType.UseItem, plan.ActionType);
            Assert.AreEqual(boss.CurGrid, plan.Destination);
            Assert.AreEqual(6, Execute(processor, plan).ItemUseResult.Value.HealAmount);
            Assert.IsFalse(hero.IsBroken);
        }

        private static BattleUnit Cleric(GridCoord grid, int move = 3)
        {
            return Unit(3, grid, move: move, magic: 7,
                profile: new EnemyAiProfile(EnemyAiActionPolicy.HealAndSupport, healAllyRange: 2, healAllyPower: 12));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void Support_OnlyDirectCommanderKillOverridesHealing(bool cleric, bool commander)
        {
            var actor = cleric ? Cleric(At(1), 0) : Wounded(At(1), true);
            var patient = Unit(4, At(2));
            patient.ApplyDamage(12);
            var hero = Unit(1, At(0), Faction.Player, hp: 8, commander: commander);
            var ctx = Battle(5, 1, actor, patient, hero, Unit(5, At(4), Faction.Player));
            var processor = BeginEnemyPhase(ctx);
            var expected = commander ? EnemyActionType.Attack :
                cleric ? EnemyActionType.HealAlly : EnemyActionType.UseItem;
            Assert.AreEqual(expected, Single(ctx, actor).ActionType);
            var plan = Next(ctx);
            Assert.AreEqual(actor.Id, plan.UnitId);
            Assert.AreEqual(expected, plan.ActionType);
            var result = Execute(processor, plan);
            if (commander)
                Assert.AreEqual(BattleOutcomeReason.CommanderDefeated, result.BattleOutcome.Value.Reason);
            else
            {
                Assert.IsFalse(hero.IsDead);
                Assert.AreEqual(cleric ? 20 : 16, cleric ? patient.CurHP : actor.CurHP);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Support_NeverGiveUpPreventsCommanderKillUntilSpent(bool cleric)
        {
            bool loadedHere = !Config.IsLoaded;
            try
            {
                if (loadedHere) LoadConfig();
                const int neverGiveUp = 71;
                var actor = cleric ? Cleric(At(1), 0) : Wounded(At(1), true);
                var patient = Unit(4, At(2));
                patient.ApplyDamage(12);
                var hero = Unit(1, At(0), Faction.Player, hp: 1, commander: true, passives: new[] { neverGiveUp });
                var ctx = Battle(3, 1, actor, patient, hero);
                var processor = BeginEnemyPhase(ctx);
                Assert.IsTrue(CombatForecastQuery.TryCalculate(ctx, actor, hero, actor.CurGrid, out var forecast));
                Assert.AreEqual(0, forecast.DefenderForecast.ProjectedHp);
                string usage = BattleCounterStore.PassiveBattleUsageKey(hero.Id, neverGiveUp);
                var expected = cleric ? EnemyActionType.HealAlly : EnemyActionType.UseItem;
                Assert.AreEqual(expected, Single(ctx, actor).ActionType);
                var plan = Next(ctx);
                Assert.AreEqual(actor.Id, plan.UnitId);
                Assert.AreEqual(expected, plan.ActionType);
                Assert.AreEqual(actor.CurGrid, plan.Destination);
                Assert.AreEqual(0, ctx.Counters.GetBattle(usage));
                Execute(processor, plan);
                Assert.AreEqual(cleric ? 20 : 16, cleric ? patient.CurHP : actor.CurHP);
                Assert.AreEqual(1, hero.CurHP);

                Assert.IsTrue(processor.TryRewindToBefore(1));
                ctx.Counters.IncrementBattle(usage);
                var kill = Next(ctx);
                Assert.IsTrue(kill.CanKill);
                Assert.AreEqual(actor.Id, kill.UnitId);
                Assert.AreEqual(BattleOutcomeReason.CommanderDefeated, Execute(processor, kill).BattleOutcome.Value.Reason);
            }
            finally
            {
                if (loadedHere) Config.Clear();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HealAlly_PrioritizesBossThenLowestRatioAndUsesSafeTileWithRewind(bool boss)
        {
            var healer = Cleric(At(6), 4);
            var first = Unit(2, At(1), hp: 40, boss: boss, profile: new EnemyAiProfile(recoveryThresholdPercent: 50));
            first.ApplyDamage(20);
            var second = Unit(4, At(2, 1), hp: 20);
            second.ApplyDamage(19);
            var ctx = Battle(7, 2, first, healer, second, Unit(1, At(0), Faction.Player, move: 1));
            var processor = BeginEnemyPhase(ctx);
            var patient = boss ? first : second;
            int oldHp = patient.CurHP;
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.HealAlly, plan.ActionType);
            Assert.AreEqual(patient.Id, plan.TargetUnitId);
            Assert.AreEqual(At(3), plan.Destination);
            var result = Execute(processor, plan);
            Assert.AreEqual(15, result.HealAllyResult.Value.HealAmount);
            Assert.AreEqual(oldHp + 15, patient.CurHP);
            Assert.IsTrue(healer.HasActed);
            Assert.AreEqual(BattleHistoryActionType.HealAlly, processor.History.Entries[1].PrimaryActionType);
            Assert.AreEqual(patient.Id, processor.History.Entries[1].HealAllyResult.Value.TargetUnitId);
            Assert.IsTrue(processor.TryRewindToBefore(1));
            Assert.AreEqual(oldHp, patient.CurHP);
            Assert.IsTrue(first.IsInRecoveryMode);
            Assert.IsFalse(healer.HasActed);
            Assert.AreEqual(At(6), healer.CurGrid);
        }

        [Test]
        public void HealAlly_RejectsInvalidCommandsAndPursuesDistantRecoveringAlly()
        {
            var healer = Cleric(At(4), 1);
            var patient = Wounded(At(0));
            patient.Heal(2);
            var hero = Unit(1, At(7), Faction.Player);
            var ctx = Battle(8, 1, healer, hero, patient);
            var processor = BeginEnemyPhase(ctx);
            foreach (var id in new[] { hero.Id, healer.Id, patient.Id })
                Assert.IsFalse(processor.Execute(new MoveAndHealAllyCommand(healer.Id, id, At(3))).IsSuccess);
            Assert.AreEqual(At(4), healer.CurGrid);
            Assert.IsFalse(healer.HasActed);
            Assert.AreEqual(1, processor.History.Count);
            var move = Single(ctx, healer);
            Assert.AreEqual(EnemyActionType.Move, move.ActionType);
            Assert.AreEqual(At(3), move.Destination);
        }

        [Test]
        public void HealAlly_TrapInterruptsBeforeHealingAndRewindRestoresTrap()
        {
            var healer = Cleric(At(5));
            var ally = Unit(2, At(1));
            ally.ApplyDamage(12);
            var ctx = Battle(7, 1, healer, ally, Unit(1, At(0), Faction.Player));
            var processor = BeginEnemyPhase(ctx);
            var original = Next(ctx);
            ctx.Map.SetOverlay(At(4), TileOverlayType.Trap);
            var plan = Next(ctx);
            Assert.AreEqual(original.Destination, plan.Destination);
            Assert.AreEqual(EnemyActionType.HealAlly, plan.ActionType);
            var result = Execute(processor, plan);
            Assert.IsTrue(result.TrapTrigger.HasValue);
            Assert.IsFalse(result.HealAllyResult.HasValue);
            Assert.AreEqual(8, ally.CurHP);
            Assert.AreEqual(At(4), healer.CurGrid);
            Assert.IsTrue(healer.IsRooted && healer.HasActed);
            Assert.IsTrue(processor.TryRewindToBefore(1));
            Assert.IsTrue(ctx.Map.TryGetOverlay(At(4), out _));
            Assert.IsFalse(healer.IsRooted || healer.HasActed);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DynamicOrder_AlwaysBreaksBeforeStrongerOrdinaryAttack(int difficulty)
        {
            var regular = Unit(2, At(2), attack: 13, weapon: WeaponCategory.Axe);
            var breaker = Unit(3, At(0), attack: 3);
            var hero = Unit(1, At(1), Faction.Player, hp: 40, weapon: WeaponCategory.Axe);
            var ctx = Battle(3, 1, regular, hero, breaker);
            var processor = BeginEnemyPhase(ctx, difficulty);
            var plan = Next(ctx);
            Assert.AreEqual(breaker.Id, plan.UnitId);
            Assert.IsTrue(Execute(processor, plan).AttackResult.Value.DefenderBroken);
            Assert.AreEqual(regular.Id, Next(ctx).UnitId);
            Assert.IsFalse(Execute(processor, Next(ctx)).AttackResult.Value.Countered);
            Assert.IsFalse(new EnemyPhaseCoordinator().TrySelectNextAction(ctx, out _));
        }

        [Test]
        public void DynamicOrder_KillsCommanderBeforeHigherDamageKill()
        {
            var ctx = Battle(5, 1, Unit(2, At(0), attack: 50), Unit(1, At(1), Faction.Player),
                Unit(3, At(3)), Unit(4, At(4), Faction.Player, hp: 4, commander: true));
            var processor = BeginEnemyPhase(ctx);
            var plan = Next(ctx);
            Assert.AreEqual(new UnitId(4), plan.TargetUnitId);
            Assert.IsTrue(Execute(processor, plan).BattleOutcome.HasValue);
            Assert.IsFalse(new EnemyPhaseCoordinator().TrySelectNextAction(ctx, out _));
        }

        [Test]
        public void DynamicOrder_RangedNonblockingAllyFiresFirst()
        {
            var archer = Unit(3, At(3), attack: 4, range: 2);
            var ctx = Battle(4, 1, Unit(2, At(0), attack: 12), Unit(1, At(1), Faction.Player, hp: 40), archer);
            BeginEnemyPhase(ctx, 1);
            Assert.AreEqual(archer.Id, Next(ctx).UnitId);
        }

        private static BattleContext FocusBoard(int hit, int shield = 1)
        {
            var focus = Unit(1, At(2, 1), Faction.Player, defense: 4, hp: 9, commander: true);
            focus.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, shield, scope: StatusScope.Permanent));
            var decoy = Unit(2, At(0, 1), Faction.Player, hp: 40);
            return Battle(3, 3, Unit(11, At(1, 2), range: 2, attack: 9, hit: hit),
                focus, decoy, Unit(10, At(1, 0), range: 2, attack: 9, hit: hit));
        }

        [TestCase(2)]
        [TestCase(3)]
        public void CoordinatedLethal_AddsRawDamageAgainstShieldAndKillsOnSecondAction(int difficulty)
        {
            var ctx = FocusBoard(100);
            var processor = BeginEnemyPhase(ctx, difficulty);
            var first = Next(ctx);
            Assert.AreEqual(new UnitId(10), first.UnitId);
            Assert.AreEqual(new UnitId(1), first.TargetUnitId);
            Assert.IsFalse(first.CanKill);
            Assert.AreEqual(1, ctx.Units.GetUnitById(new UnitId(1)).Shield);
            Execute(processor, first);
            var second = Next(ctx);
            Assert.AreEqual(new UnitId(11), second.UnitId);
            Assert.AreEqual(first.TargetUnitId, second.TargetUnitId);
            Assert.IsTrue(second.CanKill);
            Assert.IsTrue(Execute(processor, second).AttackResult.Value.DefenderDefeated);
        }

        [TestCase(2)]
        [TestCase(3)]
        public void CoordinatedLethal_MissReplansWithoutStaleCommitment(int difficulty)
        {
            var ctx = FocusBoard(50);
            var processor = BeginEnemyPhase(ctx, difficulty);
            uint seed = ctx.BattleRandom.CaptureState().Value;
            var first = Next(ctx);
            Assert.AreEqual(seed, ctx.BattleRandom.CaptureState().Value);
            Assert.AreEqual(new UnitId(1), first.TargetUnitId);
            Assert.IsFalse(Execute(processor, first).AttackResult.Value.AttackerHit);
            Assert.AreEqual(new UnitId(2), Next(ctx).TargetUnitId);
            Assert.IsTrue(processor.TryRewindToBefore(1));
            Assert.AreEqual(seed, ctx.BattleRandom.CaptureState().Value);
            Assert.AreEqual(first.UnitId, Next(ctx).UnitId);
            Assert.AreEqual(first.TargetUnitId, Next(ctx).TargetUnitId);
        }

        [TestCase(1, 100, 1)]
        [TestCase(2, 49, 1)]
        [TestCase(3, 100, 2)]
        public void NoFocus_WhenDisabledBelowHitCutoffOrShieldTooLarge(int difficulty, int hit, int shield)
        {
            var ctx = FocusBoard(hit, shield);
            BeginEnemyPhase(ctx, difficulty);
            Assert.AreEqual(new UnitId(2), Next(ctx).TargetUnitId);
        }

        [Test]
        public void NoFocus_WhenAttackersWouldNeedSameTile()
        {
            var ctx = Battle(4, 2, Unit(10, At(0, 1), move: 2), Unit(11, At(1, 1), move: 1),
                Unit(1, At(3, 1), Faction.Player, hp: 10, defense: 3),
                Unit(2, At(0, 0), Faction.Player, hp: 30));
            BeginEnemyPhase(ctx);
            Assert.AreEqual(new UnitId(2), Next(ctx).TargetUnitId);
        }

        [TestCase(3)]
        [TestCase(8)]
        public void CoordinatedLethal_BreakerMustPreserveKillOnContestedTile(int breakDamage)
        {
            // Sword advantage adds 2. Both melee units need (2,0), the third unit can only hit from (4,0).
            var breaker = Unit(10, At(0), move: 2, attack: breakDamage - 2);
            var regular = Unit(11, At(1), move: 1, attack: 8, weapon: WeaponCategory.Axe);
            var ally = Unit(12, At(4), attack: 2, weapon: WeaponCategory.Axe);
            var hero = Unit(1, At(3), Faction.Player, hp: 10, weapon: WeaponCategory.Axe);
            var ctx = Battle(5, 1, breaker, regular, ally, hero);
            var processor = BeginEnemyPhase(ctx);
            Assert.IsTrue(CombatForecastQuery.TryCalculate(ctx, breaker, hero, At(2), out var forecast));
            Assert.IsTrue(forecast.WillBreakDefender);
            Assert.AreEqual(breakDamage, forecast.TotalAttackerRawDamage);
            Assert.AreEqual(At(2), Single(ctx, breaker).Destination);
            Assert.AreEqual(At(2), Single(ctx, regular).Destination);
            Assert.AreEqual(8, Single(ctx, regular).ExpectedDamage);
            Assert.AreEqual(2, Single(ctx, ally).ExpectedDamage);

            var first = Next(ctx);
            if (breakDamage == 8) Assert.AreEqual(breaker.Id, first.UnitId);
            else Assert.AreNotEqual(breaker.Id, first.UnitId);
            Execute(processor, first);
            var second = Next(ctx);
            CollectionAssert.AreEquivalent(new[] { breakDamage == 8 ? breaker.Id : regular.Id, ally.Id },
                new[] { first.UnitId, second.UnitId });
            Assert.IsTrue(Execute(processor, second).AttackResult.Value.DefenderDefeated);
        }

        [Test]
        public void CoordinatedLethal_FirstAidMakesLowDamageBreakLoseTheKill()
        {
            bool loadedHere = !Config.IsLoaded;
            try
            {
                if (loadedHere) LoadConfig();
                var breaker = Unit(10, At(0), move: 2, attack: 1);
                var regular = Unit(11, At(1), move: 1, attack: 8, weapon: WeaponCategory.Axe);
                var ally = Unit(12, At(4), attack: 7, weapon: WeaponCategory.Axe);
                var hero = Unit(1, At(3), Faction.Player, hp: 10, weapon: WeaponCategory.Axe, commander: true);
                var medic = Unit(2, At(3, 1), Faction.Player, passives: new[] { 62 });
                var ctx = Battle(5, 2, breaker, regular, ally, hero, medic);
                var processor = BeginEnemyPhase(ctx);
                Assert.IsTrue(CombatForecastQuery.TryCalculate(ctx, breaker, hero, At(2), out var forecast));
                Assert.IsTrue(forecast.WillBreakDefender);
                Assert.AreEqual(3, forecast.TotalAttackerRawDamage);
                Assert.AreEqual(At(2), Single(ctx, breaker).Destination);
                Assert.AreEqual(At(2), Single(ctx, regular).Destination);

                var first = Next(ctx);
                Assert.AreNotEqual(breaker.Id, first.UnitId);
                Assert.AreEqual(hero.Id, first.TargetUnitId);
                Execute(processor, first);
                Assert.AreEqual(10 - first.ExpectedDamage + 5, hero.CurHP);
                var second = Next(ctx);
                CollectionAssert.AreEquivalent(new[] { regular.Id, ally.Id }, new[] { first.UnitId, second.UnitId });
                CollectionAssert.AreEquivalent(new[] { 8, 7 }, new[] { first.ExpectedDamage, second.ExpectedDamage });
                Assert.AreEqual(BattleOutcomeReason.CommanderDefeated, Execute(processor, second).BattleOutcome.Value.Reason);
            }
            finally
            {
                if (loadedHere) Config.Clear();
            }
        }

        [TestCase(2)]
        [TestCase(3)]
        public void CoordinatedLethal_FirstAidCannotRestoreShieldBeforeFinisher(int difficulty)
        {
            bool loadedHere = !Config.IsLoaded;
            try
            {
                if (loadedHere) LoadConfig();
                const int firstAid = 62;
                Assert.AreEqual(5, Config.Passive.Get(firstAid).Args["heal"]);
                var hero = Unit(1, At(1, 1), Faction.Player, hp: 10, commander: true);
                hero.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 6, scope: StatusScope.Permanent));
                var medic = Unit(2, At(1, 2), Faction.Player, passives: new[] { firstAid });
                var finisher = Unit(10, At(1), attack: 10);
                var ctx = Battle(3, 3, finisher, Unit(11, At(0, 1), attack: 3),
                    Unit(12, At(2, 1), attack: 3), hero, medic);
                var processor = BeginEnemyPhase(ctx, difficulty);

                // The strongest attack wins ordinary priority, but must wait until both shield hits land.
                foreach (int remainingShield in new[] { 3, 0 })
                {
                    var plan = Next(ctx);
                    Assert.AreEqual(hero.Id, plan.TargetUnitId);
                    Assert.AreEqual(3, plan.ExpectedDamage);
                    Execute(processor, plan);
                    Assert.AreEqual(remainingShield, hero.Shield);
                    Assert.AreEqual(10, hero.CurHP);
                }
                var last = Next(ctx);
                Assert.AreEqual(finisher.Id, last.UnitId);
                Assert.AreEqual(10, last.ExpectedDamage);
                Assert.IsTrue(last.CanKill);
                Assert.AreEqual(BattleOutcomeReason.CommanderDefeated, Execute(processor, last).BattleOutcome.Value.Reason);
            }
            finally
            {
                if (loadedHere) Config.Clear();
            }
        }

        [TestCase(2)]
        [TestCase(3)]
        public void CoordinatedLethal_MageVacatesOnlySwordTileBeforeCrossbowCanBlock(int difficulty)
        {
            var breaker = Unit(10, At(0), move: 2, attack: 1, range: 2, weapon: WeaponCategory.Crossbow);
            var sword = Unit(11, At(1), move: 2, attack: 8);
            var mage = Unit(12, At(3), move: 1, range: 2, magic: 2, weapon: WeaponCategory.Tome);
            var hero = Unit(1, At(4), Faction.Player, hp: 10, commander: true);
            var ctx = Battle(5, 1, breaker, sword, mage, hero);
            var processor = BeginEnemyPhase(ctx, difficulty);
            Assert.IsTrue(CombatForecastQuery.TryCalculate(ctx, breaker, hero, At(2), out var forecast));
            Assert.IsTrue(forecast.WillBreakDefender);
            Assert.AreEqual(3, forecast.TotalAttackerRawDamage);
            Assert.AreNotEqual(EnemyActionType.Attack, Single(ctx, sword).ActionType);
            uint seed = ctx.BattleRandom.CaptureState().Value;
            var first = Next(ctx);
            Assert.AreEqual(mage.Id, first.UnitId);
            Assert.AreEqual(At(2), first.Destination);
            Assert.AreEqual(2, first.ExpectedDamage);
            Assert.AreEqual(first.Destination, Next(ctx).Destination);
            Assert.AreEqual(seed, ctx.BattleRandom.CaptureState().Value);
            Assert.AreEqual(At(3), mage.CurGrid);
            Execute(processor, first);
            Assert.AreEqual(8, hero.CurHP);
            var second = Next(ctx);
            Assert.AreEqual(sword.Id, second.UnitId);
            Assert.AreEqual(At(3), second.Destination);
            Assert.AreEqual(8, second.ExpectedDamage);
            Assert.AreEqual(BattleOutcomeReason.CommanderDefeated, Execute(processor, second).BattleOutcome.Value.Reason);
            Assert.IsFalse(breaker.HasActed);
        }

        [Test]
        public void CoordinatedLethal_ThreeAttackersAndFlexiblePositionProtectScarceTile()
        {
            // Only the left unit can use (1,1). The bottom unit can also take (2,0).
            var left = Unit(10, At(0, 1), move: 1);
            var bottom = Unit(11, At(1, 0), move: 1);
            var right = Unit(12, At(3, 1));
            var hero = Unit(1, At(2, 1), Faction.Player, defense: 3, hp: 15);
            var decoy = Unit(2, At(0, 0), Faction.Player, hp: 60);
            var ctx = Battle(4, 3, bottom, right, hero, decoy, left);
            var processor = BeginEnemyPhase(ctx);
            var occupied = new HashSet<GridCoord>();
            for (int i = 0; i < 3; i++)
            {
                var plan = Next(ctx);
                Assert.AreEqual(hero.Id, plan.TargetUnitId);
                Assert.IsTrue(occupied.Add(plan.Destination));
                Execute(processor, plan);
            }
            Assert.IsTrue(hero.IsDead);
            Assert.AreEqual(60, decoy.CurHP);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Lunatic_FlanksInvulnerableOrUnhittableTankToHitBackLine(bool invulnerable)
        {
            var tank = Unit(1, At(1), Faction.Player, defense: invulnerable ? 99 : 0, avoid: invulnerable ? 0 : 100);
            var back = Unit(2, At(3), Faction.Player);
            var ctx = Battle(4, 2, Unit(3, At(0), move: 4), tank, back);
            var processor = BeginEnemyPhase(ctx, 3);
            var plan = Next(ctx);
            Assert.AreEqual(back.Id, plan.TargetUnitId);
            Assert.AreEqual(EnemyActionType.Attack, plan.ActionType);
            Execute(processor, plan);
            Assert.Less(back.CurHP, 20);
            Assert.AreEqual(20, tank.CurHP);
        }

        [Test]
        public void Lunatic_PursuesReachableBackLineInsteadOfNearbyTank()
        {
            var ctx = Battle(6, 2, Unit(3, At(0), move: 2),
                Unit(1, At(1), Faction.Player, defense: 99), Unit(2, At(5), Faction.Player));
            BeginEnemyPhase(ctx, 3);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.Move, plan.ActionType);
            Assert.AreEqual(At(1, 1), plan.Destination);
        }

        [Test]
        public void Lunatic_IgnoresIsolatedZeroDamageUnitEvenForPursuit()
        {
            var ctx = Battle(6, 3, Unit(2, At(0), move: 2), Unit(1, At(5), Faction.Player, defense: 99));
            BeginEnemyPhase(ctx, 3);
            Assert.AreEqual(EnemyActionType.Wait, Next(ctx).ActionType);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void NormalAndHard_StillEngageZeroDamageBlocker(int difficulty)
        {
            var ctx = Battle(4, 1, Unit(2, At(0), move: 2),
                Unit(1, At(2), Faction.Player, defense: 99), Unit(3, At(3), Faction.Player));
            var processor = BeginEnemyPhase(ctx, difficulty);
            var plan = Next(ctx);
            Assert.AreEqual(new UnitId(1), plan.TargetUnitId);
            Assert.AreEqual(0, plan.ExpectedDamage);
            Assert.IsTrue(Execute(processor, plan).AttackResult.Value.Countered);
        }

        [Test]
        public void Lunatic_BlockedCorridor_HoldsFrontWithoutFeedingCounter()
        {
            var enemy = Unit(2, At(0), move: 3);
            var ctx = Battle(5, 1, enemy, Unit(1, At(3), Faction.Player, defense: 99), Unit(3, At(4), Faction.Player));
            var processor = BeginEnemyPhase(ctx, 3);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.Move, plan.ActionType);
            Assert.AreEqual(At(2), plan.Destination);
            Assert.IsFalse(Execute(processor, plan).AttackResult.HasValue);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
            Assert.AreEqual(EnemyActionType.Wait, Next(ctx).ActionType);
            Assert.AreEqual(20, enemy.CurHP);
        }

        [Test]
        public void Lunatic_HittingOnlyShieldStillCounts()
        {
            var hero = Unit(1, At(1), Faction.Player);
            var ctx = Battle(2, 1, hero, Unit(2, At(0)));
            hero.AddStatus(new UnitStatusInstance(UnitStatusType.Shield, 15));
            var processor = BeginEnemyPhase(ctx, 3);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.Attack, plan.ActionType);
            Execute(processor, plan);
            Assert.AreEqual(7, hero.Shield);
            Assert.AreEqual(20, hero.CurHP);
        }

        [TestCase(1)]
        [TestCase(2)]
        public void HiddenTrap_DoesNotChangeRouteOrScore_InterruptsAtExecution(int x)
        {
            var enemy = Unit(2, At(0), move: 2);
            var ctx = Battle(6, 2, enemy, Unit(1, At(5), Faction.Player));
            var processor = BeginEnemyPhase(ctx, 3);
            var baseline = Next(ctx);
            Assert.AreEqual(At(2), baseline.Destination);
            ctx.Map.SetOverlay(At(x), TileOverlayType.Trap);
            var actual = Next(ctx);
            Assert.AreEqual(baseline.Destination, actual.Destination);
            Assert.AreEqual(baseline.Score, actual.Score);
            Assert.IsTrue(Execute(processor, actual).TrapTrigger.HasValue);
            Assert.AreEqual(At(x), enemy.CurGrid);
            Assert.IsTrue(enemy.HasActed && enemy.IsRooted);
        }

        [Test]
        public void Engage_PrefersOneMoreDamageDespiteFatalCounter()
        {
            var enemy = Unit(3, At(1), hp: 8);
            var deadly = Unit(2, At(2), Faction.Player, attack: 99);
            var safe = Unit(1, At(0), Faction.Player, attack: 0, defense: 1);
            var ctx = Battle(3, 1, enemy, deadly, safe);
            var processor = BeginEnemyPhase(ctx);
            var attack = Next(ctx);
            Assert.AreEqual(deadly.Id, attack.TargetUnitId);
            Assert.IsTrue(Execute(processor, attack).AttackResult.Value.AttackerDefeated);
            Assert.AreEqual(12, deadly.CurHP);
        }

        [Test]
        public void MoveOnly_NeverInitiatesCombat()
        {
            var ctx = Battle(4, 1, Unit(2, At(0), move: 3,
                profile: new EnemyAiProfile(EnemyAiActionPolicy.MoveOnly)), Unit(1, At(3), Faction.Player));
            BeginEnemyPhase(ctx);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.Move, plan.ActionType);
            Assert.AreEqual(At(2), plan.Destination);
        }

        [Test]
        public void DisabledDynamicOrder_RespectsRosterOrder()
        {
            var first = Unit(3, At(0), move: 1);
            var ctx = Battle(5, 1, first, Unit(2, At(3)), Unit(1, At(4), Faction.Player, hp: 1));
            ctx.SetEnemyAiRules(new EnemyAiDifficultyRules(dynamicActionOrder: false));
            BeginEnemyPhase(ctx);
            Assert.AreEqual(first.Id, Next(ctx).UnitId);
        }

        [TestCase(Faction.Enemy, BattleOutcomeReason.AllEnemiesDefeated)]
        [TestCase(Faction.Player, BattleOutcomeReason.CommanderDefeated)]
        public void EndPhase_LethalTurnStartDamageEndsBattleBeforeNextAction(Faction victim, BattleOutcomeReason reason)
        {
            var commander = Unit(1, At(0), Faction.Player, commander: true);
            var enemy = Unit(2, At(3));
            var ctx = Battle(4, 1, commander, enemy);
            var processor = victim == Faction.Enemy ? new BattleCommandProcessor(ctx) : BeginEnemyPhase(ctx);
            var unit = victim == Faction.Enemy ? enemy : commander;
            unit.AddStatus(new UnitStatusInstance(UnitStatusType.Poisoned, unit.CurHP));

            var result = processor.Execute(new EndPhaseCommand());
            Assert.IsTrue(result.IsSuccess, result.ErrorMessage);
            Assert.IsTrue(result.PhaseTransition.Value.TurnStartStatusEvents.Single().UnitDefeated);
            Assert.AreEqual(reason, result.BattleOutcome.Value.Reason);
            Assert.AreEqual(BattlePhase.BattleEnded, ctx.Turns.CurrentPhase);
            Assert.IsFalse(new EnemyPhaseCoordinator().TrySelectNextAction(ctx, out _));
            Assert.AreEqual(result.BattleOutcome.Value, ctx.Turns.CurrentOutcome);
        }

        [TestCase(1, 0)]
        [TestCase(1, 1)]
        [TestCase(1, 2)]
        [TestCase(1, 3)]
        [TestCase(2, 0)]
        [TestCase(2, 1)]
        [TestCase(2, 2)]
        [TestCase(2, 3)]
        public void Luban_ChapterSpawnsRulesAndWholePhaseAreExecutable(int chapter, int difficulty)
        {
            bool loadedHere = !Config.IsLoaded;
            try
            {
                if (loadedHere) LoadConfig();
                var stage = Config.Stage.Get(chapter);
                if (!ChapterMapCatalog.TryCreateBuiltInMap(stage.MapAssetKey, out var map))
                {
                    // The first chapter is authored as a BattleMapConfig, unlike the built-in village.
                    Assert.AreEqual(1, chapter);
                    var config = UnityEditor.AssetDatabase.LoadAssetAtPath<FE.Battle.BattleMapConfig>(
                        $"Assets/Datas/BattleMaps/{stage.MapAssetKey}.asset");
                    Assert.IsNotNull(config);
                    map = config.CreateMap();
                }
                Assert.AreEqual(chapter == 1 ? 50 : 12, map.Width);
                Assert.AreEqual(chapter == 1 ? 20 : 10, map.Height);
                Assert.AreEqual(TerrainType.Wall, map.GetTerrainType(At(chapter == 1 ? 4 : 5, 0)));
                var deployments = LubanBattleFactory.BuildDefaultPlayerDeployments(stage);
                var deck = LubanDeckbuilderService.BuildDefaultCustomDeck(stage.DefaultCommanderId,
                    deployments.Select(d => d.CharacterId).ToList(), stage.CampaignXpCap);
                var ctx = LubanBattleFactory.CreateBattleContextFromStage(stage, map, 19,
                    stage.DefaultCommanderId, deployments, deck, difficultyOverrideId: difficulty);
                int expectedId = difficulty == 0 ? stage.DifficultyId : difficulty;
                Assert.AreEqual(expectedId, ctx.EnemyAiRules.DifficultyId);
                Assert.IsTrue(ctx.EnemyAiRules.DynamicActionOrder);
                Assert.AreEqual(expectedId >= 2, ctx.EnemyAiRules.CoordinatedLethal);
                Assert.AreEqual(expectedId == 3, ctx.EnemyAiRules.IgnoreZeroDamageTargets);
                var enemies = ctx.Units.AllUnits.Where(u => u.Fac == Faction.Enemy).ToList();
                Assert.AreEqual(chapter == 1 ? 5 : 7, enemies.Count);
                var boss = enemies.Single(u => u.IsBoss);
                Assert.IsTrue(boss.AiProfile.IsStationary && !boss.AiProfile.AllowRetreatToHeal);
                Assert.AreEqual(50, boss.AiProfile.RecoveryThresholdPercent);
                Assert.IsTrue(boss.Inventory.Any(i => i.Consumable?.EffectKind == ConsumableEffectKind.HealSelf));
                if (chapter == 2)
                {
                    var healer = enemies.Single(u => u.AiProfile.ActionPolicy == EnemyAiActionPolicy.HealAndSupport);
                    Assert.AreEqual("帝国随军牧师", healer.DisplayName);
                    Assert.AreEqual(2, healer.AiProfile.AiGroupId);
                    Assert.AreEqual(2, healer.AiProfile.HealAllyRange);
                    Assert.AreEqual(12 + healer.BaseStats.MAtk / 2, healer.HealAllyAmount);
                    var elite = enemies.Single(u => u.AiProfile.AllowRetreatToHeal);
                    Assert.AreEqual(50, elite.AiProfile.RecoveryThresholdPercent);
                    Assert.IsTrue(elite.Inventory.Any(i => i.Consumable?.EffectKind == ConsumableEffectKind.HealSelf));
                    Assert.IsTrue(enemies.Any(u => u.AiProfile.MovePolicy == EnemyAiMovePolicy.Guard2Turn));
                }
                else
                {
                    Assert.AreEqual(2, enemies.Count(u => u.AiProfile.MovePolicy == EnemyAiMovePolicy.Guard1Turn &&
                        u.AiProfile.AiGroupId == 1));
                }

                var processor = BeginEnemyPhase(ctx);
                var acted = new HashSet<UnitId>();
                var coordinator = new EnemyPhaseCoordinator();
                while (coordinator.TrySelectNextAction(ctx, out var plan))
                {
                    Assert.IsTrue(acted.Add(plan.UnitId));
                    Execute(processor, plan);
                }
                Assert.AreEqual(enemies.Count, acted.Count);
                Assert.IsTrue(processor.Execute(new EndPhaseCommand()).IsSuccess);
                Assert.AreEqual(BattlePhase.PlayerPhase, ctx.Turns.CurrentPhase);
                Assert.AreEqual(2, ctx.Turns.TurnNumber);
            }
            finally
            {
                if (loadedHere) Config.Clear();
            }
        }

        [TestCase(21, Faction.Enemy, 1)]
        [TestCase(24, Faction.Player, 0)]
        public void Position_WeighsBeneficialAndHostileAuras(int aura, Faction source, int expectedX)
        {
            bool loadedHere = !Config.IsLoaded;
            try
            {
                if (loadedHere) LoadConfig();
                var enemy = Unit(2, At(0), move: 1);
                var ctx = Battle(4, 3, enemy, Unit(1, At(1, 1), Faction.Player),
                    Unit(3, At(2, 0), source, defense: 99, passives: new[] { aura }));
                BeginEnemyPhase(ctx, 3);
                Assert.AreEqual(expectedX, Single(ctx, enemy).Destination.x);
            }
            finally
            {
                if (loadedHere) Config.Clear();
            }
        }

        private static void LoadConfig()
        {
            Config.LoadAll(name => File.ReadAllText(Path.Combine("Assets", "Resources", "ConfigData", name + ".json")));
            Assert.AreEqual(12, Config.TableNames.Length);
        }

        [Test]
        public void Guard_EnteringRangeOnPlayerCommandAlertsGroup_AndRewindClearsBoth()
        {
            var guard = Unit(2, At(0), move: 1,
                profile: new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.Guard1Turn, aiGroupId: 6));
            var timed = Unit(3, At(7), profile: new EnemyAiProfile(
                movePolicy: EnemyAiMovePolicy.ActivateOnTurn, aiGroupId: 6, aiActivateTurn: 9));
            var hero = Unit(1, At(4), Faction.Player, move: 2);
            var ctx = Battle(8, 1, timed, guard, hero);
            var processor = new BattleCommandProcessor(ctx);
            Assert.IsTrue(processor.Execute(new MoveAndWaitCommand(hero.Id, At(2))).IsSuccess);
            Assert.IsTrue(guard.IsAiAggroActivated && timed.IsAiAggroActivated);
            Assert.IsTrue(processor.TryRewindToBefore(0));
            Assert.IsFalse(guard.IsAiAggroActivated || timed.IsAiAggroActivated);
            Assert.AreEqual(At(4), hero.CurGrid);
        }

        [Test]
        public void Guard_LethalHitWakesSurvivingGroupButMissDoesNot()
        {
            var profile = new EnemyAiProfile(movePolicy: EnemyAiMovePolicy.ActivateOnTurn, aiGroupId: 4);
            var struck = Unit(2, At(1), profile: profile);
            var survivor = Unit(3, At(4), profile: profile);
            var ctx = Battle(5, 1, struck, survivor, Unit(1, At(0), Faction.Player, attack: 40, hit: 0),
                Unit(5, At(2), Faction.Player, attack: 40));
            var processor = new BattleCommandProcessor(ctx);
            Assert.IsFalse(processor.Execute(new MoveAndAttackCommand(new UnitId(1), struck.Id, At(0)))
                .AttackResult.Value.AttackerHit);
            Assert.IsFalse(survivor.IsAiAggroActivated);
            Assert.IsTrue(processor.Execute(new MoveAndAttackCommand(new UnitId(5), struck.Id, At(2)))
                .AttackResult.Value.DefenderDefeated);
            Assert.IsTrue(survivor.IsAiAggroActivated);
            Assert.IsTrue(processor.TryRewindToBefore(1));
            Assert.IsFalse(struck.IsDead || survivor.IsAiAggroActivated);
        }

        [Test]
        public void NoPatient_ClericStillAttacks()
        {
            var ctx = Battle(5, 1, Cleric(At(4)), Unit(2, At(0)), Unit(1, At(1), Faction.Player));
            BeginEnemyPhase(ctx);
            var cleric = ctx.Units.GetUnitById(new UnitId(3));
            Assert.AreEqual(EnemyActionType.Attack, Single(ctx, cleric).ActionType);
        }

        [Test]
        public void HealAlly_UsesActualCappedHealingAndCannotRepeat()
        {
            var patient = Unit(2, At(1), hp: 10);
            patient.ApplyDamage(5);
            var healer = Cleric(At(2));
            var ctx = Battle(3, 1, healer, patient, Unit(1, At(0), Faction.Player));
            var processor = BeginEnemyPhase(ctx);
            var result = Execute(processor, Next(ctx));
            Assert.AreEqual(5, result.HealAllyResult.Value.HealAmount);
            Assert.AreEqual(10, patient.CurHP);
            patient.ApplyDamage(5);
            Assert.IsFalse(processor.Execute(new MoveAndHealAllyCommand(healer.Id, patient.Id, At(2))).IsSuccess);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void DynamicOrder_ScarcePositionBeforeFlexibleMelee(int difficulty)
        {
            var constrained = Unit(10, At(0, 1), move: 1, attack: 3);
            var flexible = Unit(9, At(1), move: 1, attack: 9);
            var ctx = Battle(4, 3, flexible, constrained, Unit(1, At(2, 1), Faction.Player, hp: 30));
            var processor = BeginEnemyPhase(ctx, difficulty);
            var first = Next(ctx);
            Assert.AreEqual(constrained.Id, first.UnitId);
            Assert.AreEqual(At(1, 1), first.Destination);
            Execute(processor, first);
            Assert.AreEqual(At(2, 0), Next(ctx).Destination);
        }

        [Test]
        public void CoordinatedLethal_ChoosesCommanderOverSofterKillablePairTarget()
        {
            var ctx = Battle(3, 3, Unit(10, At(1, 0), range: 2), Unit(11, At(1, 2), range: 2),
                Unit(1, At(0, 1), Faction.Player, hp: 16),
                Unit(2, At(2, 1), Faction.Player, hp: 10, defense: 3, commander: true));
            BeginEnemyPhase(ctx);
            Assert.AreEqual(new UnitId(2), Next(ctx).TargetUnitId);
        }

        [Test]
        public void Lunatic_ZeroHitCannotClaimLethalOrInitiateCombat()
        {
            var ctx = Battle(3, 2, Unit(2, At(0), attack: 50),
                Unit(1, At(1), Faction.Player, avoid: 100));
            BeginEnemyPhase(ctx, 3);
            Assert.AreEqual(EnemyActionType.Wait, Next(ctx).ActionType);
        }

        [Test]
        public void HiddenTrap_DoesNotChangeFiringPositionOrWeapon()
        {
            var ranged = new WeaponProfile("Ranged", WeaponCategory.Sword, DamageType.Physical, 4, 0, 0, 2, 2);
            var enemy = Unit(2, At(0), move: 2, range: 2, alternateWeapon: ranged);
            var hero = Unit(1, At(2, 1), Faction.Player);
            var ctx = Battle(3, 2, hero, enemy);
            var processor = BeginEnemyPhase(ctx, 3);
            Assert.IsTrue(MovementQuery.TryCalculate(enemy, ctx.Map, ctx.Units, out var movement));
            foreach (GridCoord cell in new[] { At(0, 1), At(1, 0) })
            {
                Assert.IsTrue(movement.CanStopAt(cell));
                for (int slot = 0; slot < 2; slot++)
                {
                    Assert.IsTrue(enemy.CanEquipInventorySlot(slot));
                    Assert.IsTrue(CombatForecastQuery.TryCalculate(ctx, enemy, hero, cell, out _, enemy.Inventory[slot].Weapon));
                }
            }
            var baseline = Next(ctx);
            Assert.AreEqual(1, baseline.EquipWeaponSlotIndex);
            Assert.AreEqual(At(0, 1), baseline.Destination);
            ctx.Map.SetOverlay(baseline.Destination, TileOverlayType.Trap);
            var plan = Next(ctx);
            Assert.AreEqual(EnemyActionType.Attack, plan.ActionType);
            Assert.AreEqual(hero.Id, plan.TargetUnitId);
            Assert.AreEqual(baseline.Destination, plan.Destination);
            Assert.AreEqual(baseline.EquipWeaponSlotIndex, plan.EquipWeaponSlotIndex);
            Assert.AreEqual(baseline.Score, plan.Score);
            var result = Execute(processor, plan);
            Assert.IsTrue(result.TrapTrigger.HasValue);
            Assert.AreEqual(baseline.Destination, result.TrapTrigger.Value.TrapGrid);
            Assert.IsFalse(result.AttackResult.HasValue);
        }
    }
}
