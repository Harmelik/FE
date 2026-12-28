using System;
using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    public sealed class ImmuneToBreakBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "ImmuneToBreak";
        public override bool GrantsBreakImmunity(PassiveConfig config, BattleUnit owner) => true;
    }

    public sealed class PreventAllFollowUpBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "PreventAllFollowUp";
        public override bool PreventsAllFollowUp(PassiveConfig config, CombatPassiveQueryContext ctx) => true;
    }

    public sealed class DefendPhaseStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "DefendPhaseStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (!ctx.IsInitiating)
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class ImpassableTerrainStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "ImpassableTerrainStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (ctx.SelfTerrain != null && !ctx.SelfTerrain.WalkableByFoot)
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class TerrainMoveCostDeltaBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "TerrainMoveCostDelta";

        public override int ModifyTerrainMoveCost(
            PassiveConfig config,
            BattleUnit owner,
            TerrainProfile terrain,
            int currentCost)
        {
            int delta = GetArg(config, "delta");
            int minCost = Math.Max(1, GetArg(config, "minCost", 1));
            return Math.Max(minCost, currentCost + delta);
        }
    }

    public sealed class FavorableTerrainStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "FavorableTerrainStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (IsFavorableTerrain(ctx.SelfTerrain))
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class PlainTerrainStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "PlainTerrainStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (ctx.SelfTerrain != null &&
                ctx.SelfTerrain.Type == TerrainType.Plain &&
                !IsFavorableTerrain(ctx.SelfTerrain))
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class TargetFavorableTerrainStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "TargetFavorableTerrainStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (IsFavorableTerrain(ctx.OpponentTerrain))
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class AuraCombatStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "AuraCombatStat";

        public override void CollectAuraCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext targetCtx,
            BattleUnit sourceUnit,
            int distance,
            ref CombatPassiveModifiers mods)
        {
            ApplyStatArgs(config, ref mods);
        }
    }

    public sealed class AuraIncomingMagicDeltaBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "AuraIncomingMagicDelta";

        public override void CollectAuraCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext targetCtx,
            BattleUnit sourceUnit,
            int distance,
            ref CombatPassiveModifiers mods)
        {
            mods.IncomingMagicDamageDelta += GetArg(config, "damageTaken");
        }
    }

    public sealed class InitiateCombatStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "InitiateCombatStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (ctx.IsInitiating)
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class DefendCombatStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "DefendCombatStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (!ctx.IsInitiating && ctx.SelfCanCounter)
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class TargetCannotCounterOrBrokenStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "TargetCannotCounterOrBrokenStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (!ctx.OpponentCanCounter || ctx.OpponentIsBroken)
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class SelfHpThresholdStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "SelfHpThresholdStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (MeetsHpThreshold(ctx.Self, config.Args))
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class TargetHpThresholdStatBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "TargetHpThresholdStat";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (MeetsHpThreshold(ctx.Opponent, config.Args))
            {
                ApplyStatArgs(config, ref mods);
            }
        }
    }

    public sealed class StrikeIgnoreDefensePctBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "StrikeIgnoreDefensePct";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (PassiveRuleEvaluator.IsDeterministicProc(config, ctx.Self))
            {
                int pct = Math.Max(0, Math.Min(100, GetArg(config, "pct")));
                mods.GuaranteedIgnoreDefensePct = Math.Max(mods.GuaranteedIgnoreDefensePct, pct);
            }
        }

        public override void OnStrikeOffenseProc(
            PassiveConfig config,
            StrikeProcContext strikeCtx,
            bool triggered)
        {
            if (!triggered)
            {
                return;
            }

            int pct = Math.Max(0, Math.Min(100, GetArg(config, "pct")));
            if (pct <= 0)
            {
                return;
            }

            strikeCtx.IgnoreDefensePct = Math.Max(strikeCtx.IgnoreDefensePct, pct);
            strikeCtx.TriggeredPassives.Add(new PassiveTriggerRecord(strikeCtx.Striker.Id, config.Name, false));
        }
    }

    public sealed class DefendDamageReducePctBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "DefendDamageReducePct";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (!MatchesIncomingDamageType(config, ctx.OpponentWeapon?.DamageType))
            {
                return;
            }

            if (PassiveRuleEvaluator.IsDeterministicProc(config, ctx.Self))
            {
                int pct = Math.Max(0, Math.Min(100, GetArg(config, "pct")));
                mods.GuaranteedDamageReducePct = Math.Max(mods.GuaranteedDamageReducePct, pct);
            }
        }

        public override void OnStrikeDefenseProc(
            PassiveConfig config,
            StrikeProcContext strikeCtx,
            bool triggered,
            int incomingFinalDamage)
        {
            if (!triggered || incomingFinalDamage <= 0 || !MatchesIncomingDamageType(config, strikeCtx.DamageType))
            {
                return;
            }

            int pct = Math.Max(0, Math.Min(100, GetArg(config, "pct")));
            if (pct <= 0)
            {
                return;
            }

            strikeCtx.DamageReducePct = Math.Max(strikeCtx.DamageReducePct, pct);
            strikeCtx.TriggeredPassives.Add(new PassiveTriggerRecord(strikeCtx.Target.Id, config.Name, true));
        }

        private static bool MatchesIncomingDamageType(PassiveConfig config, DamageType? incomingType)
        {
            if (!incomingType.HasValue)
            {
                return false;
            }

            if (GetArg(config, "physOnly") > 0 && incomingType.Value != DamageType.Physical)
            {
                return false;
            }

            if (GetArg(config, "magicOnly") > 0 && incomingType.Value != DamageType.Magical)
            {
                return false;
            }

            return true;
        }
    }

    public sealed class StrikeLifestealPctBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "StrikeLifestealPct";

        public override void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
            if (PassiveRuleEvaluator.IsDeterministicProc(config, ctx.Self))
            {
                int pct = Math.Max(0, Math.Min(100, GetArg(config, "pct")));
                mods.GuaranteedLifestealPct = Math.Max(mods.GuaranteedLifestealPct, pct);
            }
        }

        public override void OnStrikeOffenseProc(
            PassiveConfig config,
            StrikeProcContext strikeCtx,
            bool triggered)
        {
            if (!triggered)
            {
                return;
            }

            int pct = Math.Max(0, Math.Min(100, GetArg(config, "pct")));
            if (pct <= 0)
            {
                return;
            }

            strikeCtx.LifestealPct = Math.Max(strikeCtx.LifestealPct, pct);
            strikeCtx.TriggeredPassives.Add(new PassiveTriggerRecord(strikeCtx.Striker.Id, config.Name, false));
        }
    }

    public sealed class PostCombatApplyDefenseDeltaBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "PostCombatApplyDefenseDelta";

        public override void OnPostCombat(
            PassiveConfig config,
            BattleContext context,
            BattleUnit owner,
            BattleUnit other,
            bool ownerInitiated,
            bool ownerLandedHit,
            IList<PassiveCombatEvent> events)
        {
            if (!ownerLandedHit || other == null || other.IsDead)
            {
                return;
            }

            int phyDef = GetArg(config, "phyDef");
            int magicDef = GetArg(config, "magicDef");
            int turns = Math.Max(1, GetArg(config, "turns", 1));
            string sourceKey = "passive_" + config.Id;

            if (phyDef != 0)
            {
                other.AddStatus(new UnitStatusInstance(
                    UnitStatusType.PhyDefDelta,
                    phyDef,
                    remainingTurns: turns,
                    scope: StatusScope.MultiTurn,
                    stackMode: StatusStackMode.RefreshDuration,
                    sourceId: sourceKey));
            }

            if (magicDef != 0)
            {
                other.AddStatus(new UnitStatusInstance(
                    UnitStatusType.MagicDefDelta,
                    magicDef,
                    remainingTurns: turns,
                    scope: StatusScope.MultiTurn,
                    stackMode: StatusStackMode.RefreshDuration,
                    sourceId: sourceKey));
            }

            if (phyDef != 0 || magicDef != 0)
            {
                events?.Add(new PassiveCombatEvent(
                    other.Id,
                    other.CurGrid,
                    config.Name + " 破防",
                    0,
                    isBuff: false));
            }
        }
    }

    public sealed class AuraAllyPostCombatHealBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "AuraAllyPostCombatHeal";

        internal static int HealAmount(PassiveConfig config) => Math.Max(0, GetArg(config, "heal"));

        public override void OnAuraPostCombat(
            PassiveConfig config,
            BattleContext context,
            BattleUnit auraSource,
            BattleUnit combatant,
            IList<PassiveCombatEvent> events)
        {
            if (combatant == null || combatant.IsDead)
            {
                return;
            }

            int amount = HealAmount(config);
            if (amount <= 0)
            {
                return;
            }

            int healed = combatant.Heal(amount);
            if (healed > 0)
            {
                events?.Add(new PassiveCombatEvent(
                    combatant.Id,
                    combatant.CurGrid,
                    config.Name + " +" + healed,
                    healed,
                    isBuff: true));
            }
        }
    }

    public sealed class OnKillApplyAttackSpeedBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "OnKillApplyAttackSpeed";

        public override void OnPostCombat(
            PassiveConfig config,
            BattleContext context,
            BattleUnit owner,
            BattleUnit other,
            bool ownerInitiated,
            bool ownerLandedHit,
            IList<PassiveCombatEvent> events)
        {
            if (!ownerInitiated || owner == null || owner.IsDead || other == null || !other.IsDead)
            {
                return;
            }

            int bonus = GetArg(config, "attackSpeed");
            int turns = Math.Max(1, GetArg(config, "turns", 1));
            if (bonus == 0)
            {
                return;
            }

            owner.AddStatus(new UnitStatusInstance(
                UnitStatusType.AttackSpeedBonus,
                bonus,
                remainingTurns: turns,
                scope: StatusScope.FullTurn,
                stackMode: StatusStackMode.Additive,
                sourceId: "passive_" + config.Id));

            events?.Add(new PassiveCombatEvent(
                owner.Id,
                owner.CurGrid,
                config.Name + " 攻速+" + bonus,
                0,
                isBuff: true));
        }
    }

    public sealed class CustomNeverGiveUpBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "Custom_NeverGiveUp";
        public override int DefenseProcOrder => 100;

        internal static (int Uses, int Heal) GetGuard(PassiveConfig config, BattleContext battle, BattleUnit owner)
        {
            int limit = Math.Max(1, GetArg(config, "maxPerBattle", 1));
            int used = battle.Counters.GetBattle(BattleCounterStore.PassiveBattleUsageKey(owner.Id, config.Id));
            int healPct = Math.Max(1, GetArg(config, "healPct", 30));
            return (Math.Max(0, limit - used), Math.Max(1, owner.BaseStats.MaxHP * healPct / 100));
        }

        public override void OnStrikeDefenseProc(
            PassiveConfig config,
            StrikeProcContext strikeCtx,
            bool triggered,
            int incomingFinalDamage)
        {
            if (!triggered || strikeCtx.Battle == null || strikeCtx.Target == null)
            {
                return;
            }

            if (incomingFinalDamage < strikeCtx.Target.CurHP)
            {
                return;
            }

            var guard = GetGuard(config, strikeCtx.Battle, strikeCtx.Target);
            if (guard.Uses == 0)
            {
                return;
            }

            strikeCtx.Battle.Counters.IncrementBattle(BattleCounterStore.PassiveBattleUsageKey(strikeCtx.Target.Id, config.Id));
            strikeCtx.Battle.Counters.SetTurn(
                BattleCounterStore.PassiveTurnPendingKey(strikeCtx.Target.Id, config.Id),
                1);

            int actualHealed = strikeCtx.Target.Heal(guard.Heal);

            strikeCtx.LethalEvaded = true;
            strikeCtx.LethalHealAmount = actualHealed;
            strikeCtx.TriggeredPassives.Add(new PassiveTriggerRecord(strikeCtx.Target.Id, config.Name, true));
        }

        public override void OnPostCombat(
            PassiveConfig config,
            BattleContext context,
            BattleUnit owner,
            BattleUnit other,
            bool ownerInitiated,
            bool ownerLandedHit,
            IList<PassiveCombatEvent> events)
        {
            if (context == null || owner == null || owner.IsDead)
            {
                return;
            }

            string pendingKey = BattleCounterStore.PassiveTurnPendingKey(owner.Id, config.Id);
            if (context.Counters.GetTurn(pendingKey) <= 0)
            {
                return;
            }

            context.Counters.SetTurn(pendingKey, 0);
            owner.AddStatus(new UnitStatusInstance(
                UnitStatusType.AllStatsDelta,
                1,
                remainingTurns: 0,
                scope: StatusScope.Permanent,
                stackMode: StatusStackMode.Additive,
                sourceId: "passive_" + config.Id));

            events?.Add(new PassiveCombatEvent(
                owner.Id,
                owner.CurGrid,
                config.Name + " 全属性+1",
                0,
                isBuff: true));
        }
    }

    public sealed class CustomTrickEqualizeAtkBehavior : PassiveBehaviorBase
    {
        public override string BehaviorKey => "Custom_TrickEqualizeAtk";

        public override bool TryEqualizeAttack(
            PassiveConfig config,
            BattleUnit owner,
            int selfBaseAttack,
            int opponentBaseAttack,
            out int equalizedAttack)
        {
            if (opponentBaseAttack > selfBaseAttack)
            {
                equalizedAttack = (selfBaseAttack + opponentBaseAttack) / 2;
                return true;
            }

            equalizedAttack = selfBaseAttack;
            return false;
        }
    }
}
