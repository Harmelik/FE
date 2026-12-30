using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    internal sealed class EnemyAttackOption
    {
        public EnemyActionPlan Plan { get; }
        public BattleUnit Target { get; }
        public GridCoord Origin { get; }
        public int RawDamage { get; }
        public int Hit { get; }
        public bool Breaks { get; }
        public bool Ranged { get; }
        public bool Effective => RawDamage > 0 && Hit > 0;

        public EnemyAttackOption(BattleContext context, BattleUnit unit, BattleUnit target, GridCoord position, int slot,
            CombatForecastResult forecast, int positionScore)
        {
            Target = target;
            Origin = unit.CurGrid;
            Hit = forecast.AttackerForecast.HitChance;
            RawDamage = forecast.TotalAttackerRawDamage;
            Ranged = forecast.Distance > 1;
            bool kill = forecast.DefenderForecast.ProjectedHp <= 0 && Hit > 0;
            bool firstEvaded = false;
            var guard = kill ? PassiveRuleEvaluator.GuaranteedLethalGuard(context, target) : default;
            var reply = forecast.DefenderCounterFallbackForecast;
            if (guard.Uses > 0)
            {
                // An evaded first strike leaves the shield intact and allows a counter.
                // Only a surviving attacker's follow-up can still finish this exchange.
                firstEvaded = forecast.AttackerForecast.FirstStrikeDamage >= (long)target.CurHP + target.Shield;
                bool survives = !reply.CanAttack || reply.HitChance == 0 || reply.Damage < (long)unit.CurHP + unit.Shield;
                long healedHp = Math.Min(target.BaseStats.MaxHP, (long)target.CurHP + guard.Heal);
                kill = firstEvaded && guard.Uses == 1 && forecast.AttackerForecast.CanFollowUp &&
                       survives && forecast.AttackerForecast.Damage >= healedHp + target.Shield;
            }
            Breaks = forecast.WillBreakDefender && Hit > 0 && !firstEvaded;
            int counter = firstEvaded ? reply.TotalForecastDamage * reply.HitChance / 100 :
                forecast.CanCounter && !kill ? forecast.TotalDefenderRawDamage * forecast.DefenderForecast.HitChance / 100 : 0;
            // Damage is evaluated before counter risk. A lethal counter never vetoes an attack.
            int expected = RawDamage * Hit;
            int score = expected * 10 + positionScore - Math.Min(200, counter * 5);
            Plan = EnemyActionPlan.Attack(unit.Id, position, target.Id, score, expected / 100, kill, counter, slot);
        }

        public bool BetterThan(EnemyAttackOption other)
        {
            if (other == null) return true;
            if (Plan.CanKill != other.Plan.CanKill) return Plan.CanKill;
            if (Plan.CanKill && Target.IsCommander != other.Target.IsCommander) return Target.IsCommander;
            if (Plan.CanKill && Hit != other.Hit) return Hit > other.Hit;
            if (Breaks != other.Breaks) return Breaks;
            if (Effective != other.Effective) return Effective;
            if (Plan.Score != other.Plan.Score) return Plan.Score > other.Plan.Score;
            if (Plan.UnitId != other.Plan.UnitId) return Plan.UnitId.Value < other.Plan.UnitId.Value;
            if (Target.CurGrid != other.Target.CurGrid)
                return EnemyActionPlanner.Earlier(Target.CurGrid, other.Target.CurGrid);
            if (Plan.Destination != other.Plan.Destination)
                return EnemyActionPlanner.Earlier(Plan.Destination, other.Plan.Destination);
            return Plan.EquipWeaponSlotIndex < other.Plan.EquipWeaponSlotIndex;
        }
    }

    // One actor on the current board. Keep every weapon and position for joint attacks.
    internal sealed class EnemyActionPlanner
    {
        private readonly BattleContext context;
        private readonly BattleUnit unit;
        private readonly MovementRange movement;
        private readonly bool stationary;
        private HashSet<GridCoord> danger;
        public List<EnemyAttackOption> Attacks { get; } = new List<EnemyAttackOption>();
        public EnemyAttackOption BestAttack { get; private set; }
        public EnemyActionPlan Plan { get; private set; }
        public bool HasSceneObjective { get; private set; }
        public bool CanBreach { get; private set; }

        public EnemyActionPlanner(BattleContext context, BattleUnit unit, MovementRange movement)
        {
            this.context = context;
            this.unit = unit;
            this.movement = movement;
            EnemyAiProfile profile = unit.AiProfile;
            stationary = profile.IsStationary || !unit.IsAiAggroActivated;
            Plan = EnemyActionPlan.Wait(unit.Id, unit.CurGrid);

            if (!unit.IsAiAggroActivated && profile.MovePolicy == EnemyAiMovePolicy.ActivateOnTurn) return;
            if (TryPlanSceneObjective()) return;

            if (profile.ActionPolicy != EnemyAiActionPolicy.MoveOnly)
            {
                FindAttacks();
                bool killsCommander = BestAttack != null && BestAttack.Plan.CanKill &&
                                      BestAttack.Target.IsCommander && BestAttack.Hit == 100;
                if (!killsCommander && !HasSceneObjective && (TryRecover() || TryHeal())) return;
            }
            if (BestAttack != null)
            {
                Plan = BestAttack.Plan;
                return;
            }
            if (!stationary) Advance();
        }

        private bool TryPlanSceneObjective()
        {
            IReadOnlyList<GridCoord> goals;
            EnemyActionType arrival;
            switch (unit.AiProfile.ActionPolicy)
            {
                case EnemyAiActionPolicy.LootAndEscape:
                    goals = unit.StolenChestIds.Count == 0
                        ? MapInteractableQuery.StealableChests(context).Select(p => p.Grid).ToArray()
                        : Array.Empty<GridCoord>();
                    arrival = EnemyActionType.StealChest;
                    if (goals.Count == 0)
                    {
                        goals = context.EnemyEscapeGrids;
                        arrival = EnemyActionType.Escape;
                    }
                    break;
                case EnemyAiActionPolicy.RazeVillage:
                    goals = MapInteractableQuery.Intact(context, StageInteractableKindCfg.Village).Select(p => p.Grid).ToArray();
                    arrival = EnemyActionType.RazeVillage;
                    break;
                case EnemyAiActionPolicy.RushDefendPoint when context.Objective is DefendBattleObjective defense:
                    goals = defense.DefendGrids;
                    arrival = EnemyActionType.Move;
                    break;
                default:
                    return false;
            }

            // With no assignment left, use all of Attack, including coordinated lethal.
            if (goals.Count == 0) return false;
            HasSceneObjective = true;
            bool rushing = arrival == EnemyActionType.Move;
            if (unit.IsAiAggroActivated && TryReachGoal(goals, out GridCoord destination))
            {
                CanBreach = rushing;
                Plan = EnemyActionPlan.MapAction(arrival, unit.Id, destination);
                return true;
            }
            if (!stationary && TryAdvanceToGoal(goals, rushing)) return true;
            return TryRecover();
        }

        private bool TryReachGoal(IEnumerable<GridCoord> goals, out GridCoord destination)
        {
            destination = default;
            int nearest = int.MaxValue;
            foreach (GridCoord goal in goals)
            {
                if (stationary && goal != unit.CurGrid) continue;
                if (!movement.CanStopAt(goal) || !movement.TryGetCost(goal, out int cost)) continue;
                if (cost < nearest || (cost == nearest && Earlier(goal, destination)))
                {
                    destination = goal;
                    nearest = cost;
                }
            }
            return nearest != int.MaxValue;
        }

        private bool TryAdvanceToGoal(IReadOnlyList<GridCoord> goals, bool rushing)
        {
            var costs = MovementQuery.ReverseCosts(unit, context.Map, context.Units, goals);
            bool blocked = !costs.TryGetValue(unit.CurGrid, out int origin);
            if (blocked)
            {
                // No open route. Measure progress up to a blockade, never through it.
                // Actual stops still come exclusively from the real movement range.
                var blockers = new HashSet<GridCoord>(context.Units.AllUnits
                    .Where(u => u.IsOnBoard && u != unit).Select(u => u.CurGrid));
                costs = MovementQuery.ReverseCosts(unit, context.Map, context.Units, goals, blockers: blockers);
                if (!costs.TryGetValue(unit.CurGrid, out origin)) return false;
            }

            int best = origin;
            long bestTotal = long.MaxValue;
            GridCoord stop = unit.CurGrid;
            foreach (GridCoord cell in movement.Destinations)
            {
                if (!costs.TryGetValue(cell, out int remaining) || remaining >= origin) continue;
                if (!movement.TryGetCost(cell, out int spent)) continue;
                long total = (long)spent + remaining;
                if (total < bestTotal || (total == bestTotal &&
                    (remaining < best || (remaining == best && Earlier(cell, stop)))))
                {
                    bestTotal = total;
                    best = remaining;
                    stop = cell;
                }
            }
            // Only rushers attack while advancing. At a standstill, clear the front
            // before considering an unrelated, potentially higher-scoring victim.
            if (rushing || stop == unit.CurGrid)
            {
                FindAttacks(cell => costs.TryGetValue(cell, out int remaining) && remaining == best &&
                    (stop == unit.CurGrid || (movement.TryGetCost(cell, out int spent) && (long)spent + remaining == bestTotal)));
                if (blocked && BestAttack != null)
                {
                    EnemyAttackOption blocker = null;
                    foreach (var option in Attacks)
                        if (costs.TryGetValue(option.Target.CurGrid, out int next) && next < best &&
                            option.BetterThan(blocker)) blocker = option;
                    BestAttack = blocker ?? BestAttack;
                }
            }
            if (BestAttack != null) Plan = BestAttack.Plan;
            else if (stop != unit.CurGrid) Plan = EnemyActionPlan.Move(unit.Id, stop, -best);
            else return false;
            return true;
        }

        internal static bool Earlier(GridCoord a, GridCoord b)
        {
            return a.x < b.x || (a.x == b.x && a.y < b.y);
        }

        private static int Distance(GridCoord a, GridCoord b)
        {
            return Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);
        }

        private int PositionScore(GridCoord cell)
        {
            TerrainProfile terrain = context.Map.GetTerrain(cell);
            int score = (terrain.PhysicalAvoidBonus + terrain.MagicalAvoidBonus) / 2 +
                        (terrain.PhyDefBonus + terrain.MagicDefBonus) * 6;
            if (terrain.Type == TerrainType.EmpowermentArray) score += 35;
            foreach (TileAuraEntry aura in PassiveRuleEvaluator.QueryTileAuras(context, cell, unit, cell))
            {
                if (aura.SourceUnitId == unit.Id) continue;
                bool friendly = aura.SourceFaction == unit.Fac;
                if (friendly && aura.Scope == PassiveScope.AuraAllies) score += 20;
                if (!friendly && aura.Scope == PassiveScope.AuraEnemies) score -= 20;
            }
            movement.TryGetCost(cell, out int cost);
            return Math.Max(-80, Math.Min(80, score)) - cost - (context.Map.IsBurning(cell) ? 300 : 0);
        }

        private bool IsDangerous(GridCoord cell)
        {
            if (danger == null)
            {
                danger = new HashSet<GridCoord>();
                foreach (BattleUnit player in context.Units.AllUnits)
                {
                    if (!player.IsOnBoard || player.Fac != Faction.Player) continue;
                    if (MovementQuery.TryCalculate(player, context.Map, context.Units, out var range, unit))
                        danger.UnionWith(AttackRangeQuery.CalculateCoverage(player, context.Map, range));
                }
            }
            return danger.Contains(cell);
        }

        private void FindAttacks(Func<GridCoord, bool> allowed = null)
        {
            foreach (GridCoord cell in movement.Destinations)
            {
                if (stationary && cell != unit.CurGrid) continue;
                if (allowed != null && !allowed(cell)) continue;
                int? positionScore = null;
                foreach (BattleUnit target in context.Units.AllUnits)
                {
                    if (!target.IsOnBoard || target.Fac != Faction.Player) continue;
                    int distance = Distance(cell, target.CurGrid);
                    for (int slot = 0; slot < unit.Inventory.Count; slot++)
                    {
                        if (!TryForecast(cell, target, distance, slot, out var forecast)) continue;

                        positionScore ??= PositionScore(cell);
                        var option = new EnemyAttackOption(context, unit, target, cell, slot, forecast, positionScore.Value);
                        Attacks.Add(option);
                        if (option.BetterThan(BestAttack)) BestAttack = option;
                    }
                }
            }
        }

        private bool TryForecast(GridCoord cell, BattleUnit target, int distance, int slot, out CombatForecastResult forecast)
        {
            forecast = default;
            if (!unit.CanEquipInventorySlot(slot)) return false;
            WeaponProfile weapon = unit.Inventory[slot].Weapon;
            if (!weapon.CanAttackAtDistance(distance) ||
                !CombatForecastQuery.TryCalculate(context, unit, target, cell, out forecast, weapon)) return false;
            return !context.EnemyAiRules.IgnoreZeroDamageTargets ||
                   (forecast.TotalAttackerRawDamage > 0 && forecast.AttackerForecast.HitChance > 0);
        }

        // Friendly occupied cells have a path cost but are not legal stops yet.
        // Return damage only, so an occupied tile can never become an executable plan.
        internal int DamageAfterVacancy(BattleUnit target, GridCoord cell, int minHit)
        {
            if (stationary || unit.AiProfile.ActionPolicy == EnemyAiActionPolicy.MoveOnly ||
                movement.CanStopAt(cell) || !movement.TryGetCost(cell, out _)) return 0;

            int best = 0;
            int distance = Distance(cell, target.CurGrid);
            for (int slot = 0; slot < unit.Inventory.Count; slot++)
            {
                if (TryForecast(cell, target, distance, slot, out var forecast) && forecast.AttackerForecast.HitChance >= minHit)
                    best = Math.Max(best, forecast.TotalAttackerRawDamage);
            }
            return best;
        }

        private bool TryRecover()
        {
            if (!unit.IsInRecoveryMode) return false;
            for (int slot = 0; slot < unit.Inventory.Count; slot++)
            {
                if (!unit.CanUseConsumableSlot(slot) ||
                    unit.Inventory[slot].Consumable.EffectKind != ConsumableEffectKind.HealSelf) continue;
                GridCoord stop = unit.CurGrid;
                if (unit.AiProfile.AllowRetreatToHeal && !unit.AiProfile.IsStationary &&
                    !FindSupportPosition(null, out stop)) return false;

                Plan = EnemyActionPlan.UseItem(unit.Id, stop, slot, Urgency(unit));
                return true;
            }
            return false;
        }

        private bool TryHeal()
        {
            if (unit.AiProfile.ActionPolicy != EnemyAiActionPolicy.HealAndSupport ||
                unit.AiProfile.HealAllyRange <= 0 || unit.HealAllyAmount <= 0) return false;

            BattleUnit patient = null;
            BattleUnit distant = null;
            GridCoord destination = default;
            foreach (BattleUnit ally in context.Units.AllUnits)
            {
                if (ally == unit || ally.Fac != unit.Fac || !ally.IsOnBoard || ally.CurHP >= ally.BaseStats.MaxHP ||
                    (!ally.IsInRecoveryMode && ally.CurHP * 2L > ally.BaseStats.MaxHP)) continue;

                if (FindSupportPosition(ally, out GridCoord stop))
                {
                    if (!MoreUrgent(ally, patient)) continue;
                    patient = ally;
                    destination = stop;
                }
                else if (MoreUrgent(ally, distant)) distant = ally;
            }

            if (patient != null)
            {
                Plan = EnemyActionPlan.HealAlly(unit.Id, destination, patient.Id, Urgency(patient));
                return true;
            }
            if (stationary || distant == null || BestAttack != null) return false;
            var positions = new List<GridCoord>();
            int radius = unit.AiProfile.HealAllyRange;
            for (int x = Math.Max(0, distant.CurGrid.x - radius); x <= Math.Min(context.Map.Width - 1, distant.CurGrid.x + radius); x++)
            for (int y = Math.Max(0, distant.CurGrid.y - radius); y <= Math.Min(context.Map.Height - 1, distant.CurGrid.y + radius); y++)
            {
                var cell = new GridCoord(x, y);
                if (Distance(cell, distant.CurGrid) <= radius) positions.Add(cell);
            }
            return MoveTowards(positions, true);
        }

        private static int Urgency(BattleUnit ally)
        {
            return (ally.IsBoss ? 200 : 100) - (int)(ally.CurHP * 100L / ally.BaseStats.MaxHP);
        }

        private static bool MoreUrgent(BattleUnit ally, BattleUnit current)
        {
            if (current == null) return true;
            if (ally.IsBoss != current.IsBoss) return ally.IsBoss;
            long diff = (long)ally.CurHP * current.BaseStats.MaxHP - (long)current.CurHP * ally.BaseStats.MaxHP;
            return diff != 0 ? diff < 0 : ally.Id.Value < current.Id.Value;
        }

        // A potion requires safety. A healer can still rescue an ally under fire.
        private bool FindSupportPosition(BattleUnit patient, out GridCoord stop)
        {
            int best = int.MinValue;
            stop = unit.CurGrid;
            foreach (GridCoord cell in movement.Destinations)
            {
                if (stationary && cell != unit.CurGrid) continue;
                if (patient != null && Distance(cell, patient.CurGrid) > unit.AiProfile.HealAllyRange) continue;
                bool unsafeCell = IsDangerous(cell);
                if (patient == null && unsafeCell) continue;
                int score = PositionScore(cell) - (unsafeCell ? 1000 : 0);
                if (score > best || (score == best && Earlier(cell, stop)))
                {
                    best = score;
                    stop = cell;
                }
            }
            return best != int.MinValue;
        }

        private void Advance()
        {
            var goals = new HashSet<GridCoord>();
            var blockers = new HashSet<GridCoord>();
            foreach (BattleUnit target in context.Units.AllUnits)
            {
                if (!target.IsOnBoard || target.Fac != Faction.Player) continue;
                bool effective = false;
                foreach (GridCoord cell in AttackRangeQuery.TryCalculateAttackRangesByGrid(unit, context.Map, target.CurGrid))
                {
                    if (!context.Map.CanEnter(cell, unit.MovementType)) continue;
                    if (!context.EnemyAiRules.IgnoreZeroDamageTargets || CanDamageFrom(cell, target))
                    {
                        effective = true;
                        goals.Add(cell);
                    }
                }
                if (!effective) blockers.Add(target.CurGrid);
            }
            if (goals.Count > 0) MoveTowards(goals, false, blockers);
        }

        private bool CanDamageFrom(GridCoord cell, BattleUnit target)
        {
            int distance = Distance(cell, target.CurGrid);
            for (int slot = 0; slot < unit.Inventory.Count; slot++)
            {
                if (TryForecast(cell, target, distance, slot, out _)) return true;
            }
            return false;
        }

        private bool MoveTowards(IEnumerable<GridCoord> goals, bool supporting, ISet<GridCoord> blockers = null)
        {
            var costs = MovementQuery.ReverseCosts(unit, context.Map, context.Units, goals);
            if (!costs.TryGetValue(unit.CurGrid, out int originCost))
            {
                if (blockers == null || blockers.Count == 0) return false;
                // Only a valid target beyond a blockade can attract us. Measure the
                // route through that front, but stop strictly within real movement.
                costs = MovementQuery.ReverseCosts(unit, context.Map, context.Units, goals, blockers: blockers);
                if (!costs.TryGetValue(unit.CurGrid, out originCost)) return false;
            }

            int best = int.MinValue;
            GridCoord stop = unit.CurGrid;
            foreach (GridCoord cell in movement.Destinations)
            {
                if (!costs.TryGetValue(cell, out int remaining) || remaining >= originCost) continue;
                // Require progress to avoid oscillating between two equally good terrain bonuses.
                int score = -remaining * 180 + PositionScore(cell);
                if (supporting && IsDangerous(cell)) score -= 200;
                if (score > best || (score == best && Earlier(cell, stop)))
                {
                    best = score;
                    stop = cell;
                }
            }
            if (stop != unit.CurGrid) Plan = EnemyActionPlan.Move(unit.Id, stop, best);
            return true;
        }
    }
}
