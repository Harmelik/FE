using System;
using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    /// <summary>
    /// Central stateless dispatcher for all exported passive skills.
    /// Keeps combat, movement, forecast, and HUD decoupled from individual passive rules.
    /// </summary>
    public static class PassiveRuleEvaluator
    {
        private static readonly Dictionary<string, IPassiveBehavior> Registry =
            new Dictionary<string, IPassiveBehavior>(StringComparer.Ordinal);

        static PassiveRuleEvaluator()
        {
            Register(new ImmuneToBreakBehavior());
            Register(new PreventAllFollowUpBehavior());
            Register(new DefendPhaseStatBehavior());
            Register(new ImpassableTerrainStatBehavior());
            Register(new TerrainMoveCostDeltaBehavior());
            Register(new FavorableTerrainStatBehavior());
            Register(new PlainTerrainStatBehavior());
            Register(new TargetFavorableTerrainStatBehavior());
            Register(new AuraCombatStatBehavior());
            Register(new AuraIncomingMagicDeltaBehavior());
            Register(new InitiateCombatStatBehavior());
            Register(new DefendCombatStatBehavior());
            Register(new TargetCannotCounterOrBrokenStatBehavior());
            Register(new SelfHpThresholdStatBehavior());
            Register(new TargetHpThresholdStatBehavior());
            Register(new StrikeIgnoreDefensePctBehavior());
            Register(new DefendDamageReducePctBehavior());
            Register(new StrikeLifestealPctBehavior());
            Register(new PostCombatApplyDefenseDeltaBehavior());
            Register(new AuraAllyPostCombatHealBehavior());
            Register(new OnKillApplyAttackSpeedBehavior());
            Register(new CustomNeverGiveUpBehavior());
            Register(new CustomTrickEqualizeAtkBehavior());
        }

        public static void Register(IPassiveBehavior behavior)
        {
            if (behavior == null || string.IsNullOrEmpty(behavior.BehaviorKey))
            {
                return;
            }

            Registry[behavior.BehaviorKey] = behavior;
        }

        public static bool TryGetBehavior(int passiveId, out PassiveConfig config, out IPassiveBehavior behavior)
        {
            config = null;
            behavior = null;

            if (passiveId <= 0 || !Config.Config.IsLoaded)
            {
                return false;
            }

            if (!Config.Config.Passive.TryGet(passiveId, out config))
            {
                return false;
            }

            if (string.IsNullOrEmpty(config.Behavior))
            {
                return false;
            }

            return Registry.TryGetValue(config.Behavior, out behavior);
        }

        public static bool HasBreakImmunity(BattleUnit unit)
        {
            if (unit == null || unit.AllPassiveIds == null || !Config.Config.IsLoaded)
            {
                return false;
            }

            IReadOnlyList<int> ids = unit.AllPassiveIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (TryGetBehavior(ids[i], out PassiveConfig cfg, out IPassiveBehavior behavior) &&
                    behavior.GrantsBreakImmunity(cfg, unit))
                {
                    return true;
                }
            }

            return false;
        }

        public static int ModifyTerrainMoveCost(BattleUnit unit, TerrainProfile terrain, int baseCost)
        {
            int cost = baseCost;
            if (unit == null || terrain == null || unit.AllPassiveIds == null || !Config.Config.IsLoaded)
            {
                return cost;
            }

            IReadOnlyList<int> ids = unit.AllPassiveIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (TryGetBehavior(ids[i], out PassiveConfig cfg, out IPassiveBehavior behavior))
                {
                    cost = behavior.ModifyTerrainMoveCost(cfg, unit, terrain, cost);
                }
            }

            return Math.Max(1, cost);
        }

        public static List<TileAuraEntry> QueryTileAuras(
            BattleContext context,
            GridCoord tileCoord,
            BattleUnit movingUnitOverride = null,
            GridCoord? movingUnitPositionOverride = null)
        {
            var entries = new List<TileAuraEntry>();
            if (context?.Units == null || !Config.Config.IsLoaded)
            {
                return entries;
            }

            IReadOnlyList<BattleUnit> allUnits = context.Units.AllUnits;
            for (int u = 0; u < allUnits.Count; u++)
            {
                BattleUnit source = allUnits[u];
                if (source == null || !source.IsOnBoard || source.AllPassiveIds == null)
                {
                    continue;
                }

                GridCoord sourcePos = ReferenceEquals(source, movingUnitOverride) && movingUnitPositionOverride.HasValue
                    ? movingUnitPositionOverride.Value
                    : source.CurGrid;

                int dist = Math.Abs(sourcePos.x - tileCoord.x) + Math.Abs(sourcePos.y - tileCoord.y);
                IReadOnlyList<int> ids = source.AllPassiveIds;
                for (int p = 0; p < ids.Count; p++)
                {
                    if (!Config.Config.Passive.TryGet(ids[p], out PassiveConfig cfg) ||
                        cfg.Scope == PassiveScope.Self)
                    {
                        continue;
                    }

                    if (dist < cfg.MinRange || dist > cfg.MaxRange)
                    {
                        continue;
                    }

                    entries.Add(new TileAuraEntry(
                        source.Id,
                        source.DisplayName,
                        source.Fac,
                        cfg.Id,
                        cfg.Name,
                        cfg.ShortTag,
                        cfg.Desc,
                        cfg.Scope,
                        dist));
                }
            }

            return entries;
        }

        public static void EvaluateCombatPair(
            CombatPassiveQueryContext attackerCtx,
            CombatPassiveQueryContext defenderCtx,
            int attackerBaseAttack,
            int defenderBaseAttack,
            out CombatPassiveModifiers attackerMods,
            out CombatPassiveModifiers defenderMods,
            out int resolvedAttackerBaseAttack,
            out int resolvedDefenderBaseAttack)
        {
            attackerMods = default;
            defenderMods = default;
            resolvedAttackerBaseAttack = attackerBaseAttack;
            resolvedDefenderBaseAttack = defenderBaseAttack;

            if (!Config.Config.IsLoaded)
            {
                return;
            }

            if (TryResolveEqualizedAttack(attackerCtx.Self, attackerBaseAttack, defenderBaseAttack, out int atkEq) ||
                TryResolveEqualizedAttack(defenderCtx.Self, defenderBaseAttack, attackerBaseAttack, out atkEq))
            {
                resolvedAttackerBaseAttack = atkEq;
                resolvedDefenderBaseAttack = atkEq;
            }

            CollectCombatModifiersForSide(attackerCtx, ref attackerMods);
            CollectCombatModifiersForSide(defenderCtx, ref defenderMods);

            if (attackerMods.PreventAllFollowUp || defenderMods.PreventAllFollowUp)
            {
                attackerMods.PreventAllFollowUp = true;
                defenderMods.PreventAllFollowUp = true;
            }
        }

        public static int ComputeStrikeDamage(
            CombatSideCalculationBasis basis,
            int firstStrikeExtraDamage,
            int ignoreDefensePct,
            bool isCrit,
            int damageReducePct)
        {
            int effectiveDefense = basis.TargetEffectiveDefense;
            if (ignoreDefensePct > 0)
            {
                effectiveDefense = effectiveDefense * Math.Max(0, 100 - ignoreDefensePct) / 100;
            }

            int baseDamage = Math.Max(0, basis.AttackPowerWithFlatMods - effectiveDefense);
            int preCritDamage = Math.Max(0, baseDamage + firstStrikeExtraDamage);
            int afterCrit = isCrit ? preCritDamage * CombatForecastQuery.CritDamageMultiplier : preCritDamage;
            if (damageReducePct > 0)
            {
                afterCrit = afterCrit * Math.Max(0, 100 - damageReducePct) / 100;
            }

            return Math.Max(0, afterCrit);
        }

        public static int GetProcChance(PassiveConfig config, BattleUnit owner)
        {
            if (config == null)
            {
                return 0;
            }

            switch (config.ProcMode)
            {
                case PassiveProcMode.Always:
                    return 100;
                case PassiveProcMode.Fixed:
                    return Math.Max(0, Math.Min(100, config.ProcValue));
                case PassiveProcMode.Dex:
                    return owner != null
                        ? Math.Max(0, Math.Min(100, owner.BaseStats.Dexterity + owner.GetStatusSum(UnitStatusType.AllStatsDelta)))
                        : 0;
                case PassiveProcMode.Spd:
                    return owner != null ? Math.Max(0, Math.Min(100, owner.AttackSpeed)) : 0;
                case PassiveProcMode.Luck:
                    return owner != null ? Math.Max(0, Math.Min(100, owner.GetCritAvoid())) : 0;
                default:
                    return 0;
            }
        }

        public static bool IsDeterministicProc(PassiveConfig config, BattleUnit owner)
        {
            return config != null &&
                   (config.ProcMode == PassiveProcMode.Always || GetProcChance(config, owner) >= 100);
        }

        public static bool RollProc(PassiveConfig config, BattleUnit owner, IBattleRandom random)
        {
            int chance = GetProcChance(config, owner);
            if (chance >= 100)
            {
                return true;
            }

            if (chance <= 0 || random == null)
            {
                return false;
            }

            return random.RollPercent() < chance;
        }

        public static void EvaluateStrikeOffenseProcs(StrikeProcContext strikeCtx, IBattleRandom random)
        {
            if (strikeCtx?.Striker?.AllPassiveIds == null || !Config.Config.IsLoaded)
            {
                return;
            }

            IReadOnlyList<int> ids = strikeCtx.Striker.AllPassiveIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!TryGetBehavior(ids[i], out PassiveConfig cfg, out IPassiveBehavior behavior) ||
                    cfg.Scope != PassiveScope.Self)
                {
                    continue;
                }

                bool triggered = RollProc(cfg, strikeCtx.Striker, random);
                behavior.OnStrikeOffenseProc(cfg, strikeCtx, triggered);
            }
        }

        public static void EvaluateStrikeDefenseProcs(
            StrikeProcContext strikeCtx,
            IBattleRandom random,
            int incomingFinalDamage)
        {
            EvaluateStrikeDefenseProcsInternal(strikeCtx, random, incomingFinalDamage, lethalPass: false);
        }

        public static void EvaluateStrikeLethalGuardProcs(
            StrikeProcContext strikeCtx,
            IBattleRandom random,
            int projectedHpDamage)
        {
            EvaluateStrikeDefenseProcsInternal(strikeCtx, random, projectedHpDamage, lethalPass: true);
        }

        // Prediction must never roll a proc, spend a charge or set a pending turn effect.
        internal static (int Uses, int Heal) GuaranteedLethalGuard(BattleContext context, BattleUnit target)
        {
            foreach (int id in target.AllPassiveIds)
            {
                if (!TryGetBehavior(id, out var cfg, out var behavior) || cfg.Scope != PassiveScope.Self ||
                    !(behavior is CustomNeverGiveUpBehavior) || !IsDeterministicProc(cfg, target)) continue;

                var guard = CustomNeverGiveUpBehavior.GetGuard(cfg, context, target);
                if (guard.Uses > 0) return guard;
            }
            return default;
        }

        private static void EvaluateStrikeDefenseProcsInternal(
            StrikeProcContext strikeCtx,
            IBattleRandom random,
            int amount,
            bool lethalPass)
        {
            if (strikeCtx?.Target?.AllPassiveIds == null || !Config.Config.IsLoaded)
            {
                return;
            }

            IReadOnlyList<int> ids = strikeCtx.Target.AllPassiveIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!TryGetBehavior(ids[i], out PassiveConfig cfg, out IPassiveBehavior behavior) ||
                    cfg.Scope != PassiveScope.Self)
                {
                    continue;
                }

                bool isLethalBehavior = behavior.DefenseProcOrder > 0;
                if (isLethalBehavior != lethalPass)
                {
                    continue;
                }

                bool triggered = RollProc(cfg, strikeCtx.Target, random);
                behavior.OnStrikeDefenseProc(cfg, strikeCtx, triggered, amount);
            }
        }

        public static List<PassiveCombatEvent> ResolvePostCombat(
            BattleContext context,
            BattleUnit attacker,
            BattleUnit defender,
            bool attackerLandedHit,
            bool defenderLandedHit)
        {
            var events = new List<PassiveCombatEvent>();
            if (context == null || attacker == null || defender == null || !Config.Config.IsLoaded)
            {
                return events;
            }

            RunSelfPostCombat(context, attacker, defender, ownerInitiated: true, attackerLandedHit, events);
            RunSelfPostCombat(context, defender, attacker, ownerInitiated: false, defenderLandedHit, events);
            RunAuraPostCombatForUnit(context, attacker, events);
            RunAuraPostCombatForUnit(context, defender, events);
            return events;
        }

        private static bool TryResolveEqualizedAttack(
            BattleUnit owner,
            int selfBaseAttack,
            int opponentBaseAttack,
            out int equalizedAttack)
        {
            equalizedAttack = selfBaseAttack;
            if (owner?.AllPassiveIds == null)
            {
                return false;
            }

            IReadOnlyList<int> ids = owner.AllPassiveIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (TryGetBehavior(ids[i], out PassiveConfig cfg, out IPassiveBehavior behavior) &&
                    behavior.TryEqualizeAttack(cfg, owner, selfBaseAttack, opponentBaseAttack, out equalizedAttack))
                {
                    return true;
                }
            }

            return false;
        }

        private static void CollectCombatModifiersForSide(
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (ctx.Self == null)
            {
                return;
            }

            IReadOnlyList<int> selfIds = ctx.Self.AllPassiveIds;
            if (selfIds != null)
            {
                for (int i = 0; i < selfIds.Count; i++)
                {
                    if (!TryGetBehavior(selfIds[i], out PassiveConfig cfg, out IPassiveBehavior behavior))
                    {
                        continue;
                    }

                    if (cfg.Scope == PassiveScope.Self)
                    {
                        if (behavior.PreventsAllFollowUp(cfg, ctx))
                        {
                            mods.PreventAllFollowUp = true;
                        }

                        behavior.CollectSelfCombatModifiers(cfg, ctx, ref mods);
                    }
                }
            }

            if (ctx.Battle?.Units == null)
            {
                return;
            }

            IReadOnlyList<BattleUnit> allUnits = ctx.Battle.Units.AllUnits;
            for (int u = 0; u < allUnits.Count; u++)
            {
                BattleUnit source = allUnits[u];
                if (source == null || !source.IsOnBoard || source.AllPassiveIds == null)
                {
                    continue;
                }

                GridCoord sourcePos;
                if (ReferenceEquals(source, ctx.Self))
                {
                    sourcePos = ctx.SelfPosition;
                }
                else if (ReferenceEquals(source, ctx.Opponent))
                {
                    sourcePos = ctx.OpponentPosition;
                }
                else
                {
                    sourcePos = source.CurGrid;
                }

                int dist = Math.Abs(sourcePos.x - ctx.SelfPosition.x) + Math.Abs(sourcePos.y - ctx.SelfPosition.y);
                IReadOnlyList<int> sourceIds = source.AllPassiveIds;
                for (int p = 0; p < sourceIds.Count; p++)
                {
                    if (!TryGetBehavior(sourceIds[p], out PassiveConfig cfg, out IPassiveBehavior behavior) ||
                        cfg.Scope == PassiveScope.Self)
                    {
                        continue;
                    }

                    if (dist < cfg.MinRange || dist > cfg.MaxRange)
                    {
                        continue;
                    }

                    if (!DoesAuraApplyToTarget(cfg.Scope, source.Fac, ctx.Self.Fac))
                    {
                        continue;
                    }

                    behavior.CollectAuraCombatModifiers(cfg, ctx, source, dist, ref mods);
                }
            }
        }

        private static void RunSelfPostCombat(
            BattleContext context,
            BattleUnit owner,
            BattleUnit other,
            bool ownerInitiated,
            bool ownerLandedHit,
            IList<PassiveCombatEvent> events)
        {
            if (owner?.AllPassiveIds == null)
            {
                return;
            }

            IReadOnlyList<int> ids = owner.AllPassiveIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!TryGetBehavior(ids[i], out PassiveConfig cfg, out IPassiveBehavior behavior) ||
                    cfg.Scope != PassiveScope.Self)
                {
                    continue;
                }

                behavior.OnPostCombat(cfg, context, owner, other, ownerInitiated, ownerLandedHit, events);
            }
        }

        private static void RunAuraPostCombatForUnit(
            BattleContext context,
            BattleUnit combatant,
            IList<PassiveCombatEvent> events)
        {
            foreach (var aura in PostCombatAuras(context, combatant))
            {
                aura.Behavior.OnAuraPostCombat(aura.Config, context, aura.Source, combatant, events);
            }
        }

        internal static int PostCombatHeal(BattleContext context, BattleUnit combatant)
        {
            int amount = 0;
            foreach (var aura in PostCombatAuras(context, combatant))
            {
                if (aura.Behavior is AuraAllyPostCombatHealBehavior)
                    amount += AuraAllyPostCombatHealBehavior.HealAmount(aura.Config);
            }
            return amount;
        }

        private static IEnumerable<(BattleUnit Source, PassiveConfig Config, IPassiveBehavior Behavior)> PostCombatAuras(
            BattleContext context, BattleUnit combatant)
        {
            if (combatant == null || !combatant.IsOnBoard || context.Units == null || !Config.Config.IsLoaded)
                yield break;

            IReadOnlyList<BattleUnit> allUnits = context.Units.AllUnits;
            for (int u = 0; u < allUnits.Count; u++)
            {
                BattleUnit source = allUnits[u];
                if (source == null || !source.IsOnBoard || source.AllPassiveIds == null)
                {
                    continue;
                }

                int dist = Math.Abs(source.CurGrid.x - combatant.CurGrid.x) +
                           Math.Abs(source.CurGrid.y - combatant.CurGrid.y);

                IReadOnlyList<int> ids = source.AllPassiveIds;
                for (int p = 0; p < ids.Count; p++)
                {
                    if (!TryGetBehavior(ids[p], out PassiveConfig cfg, out IPassiveBehavior behavior) ||
                        cfg.Scope == PassiveScope.Self)
                    {
                        continue;
                    }

                    if (dist < cfg.MinRange || dist > cfg.MaxRange)
                    {
                        continue;
                    }

                    if (!DoesAuraApplyToTarget(cfg.Scope, source.Fac, combatant.Fac))
                    {
                        continue;
                    }

                    yield return (source, cfg, behavior);
                }
            }
        }

        private static bool DoesAuraApplyToTarget(PassiveScope scope, Faction sourceFaction, Faction targetFaction)
        {
            switch (scope)
            {
                case PassiveScope.AuraAllies:
                    return sourceFaction == targetFaction;
                case PassiveScope.AuraEnemies:
                    return sourceFaction != targetFaction;
                case PassiveScope.AuraAll:
                    return true;
                default:
                    return false;
            }
        }
    }
}
