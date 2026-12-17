using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    public interface IPassiveBehavior
    {
        string BehaviorKey { get; }
        int DefenseProcOrder { get; }
        bool GrantsBreakImmunity(PassiveConfig config, BattleUnit owner);
        bool PreventsAllFollowUp(PassiveConfig config, CombatPassiveQueryContext ctx);
        int ModifyTerrainMoveCost(PassiveConfig config, BattleUnit owner, TerrainProfile terrain, int currentCost);
        void CollectSelfCombatModifiers(PassiveConfig config, CombatPassiveQueryContext ctx, ref CombatPassiveModifiers mods);
        void CollectAuraCombatModifiers(PassiveConfig config, CombatPassiveQueryContext targetCtx, BattleUnit sourceUnit, int distance, ref CombatPassiveModifiers mods);
        bool TryEqualizeAttack(PassiveConfig config, BattleUnit owner, int selfBaseAttack, int opponentBaseAttack, out int equalizedAttack);
        void OnStrikeOffenseProc(PassiveConfig config, StrikeProcContext strikeCtx, bool triggered);
        void OnStrikeDefenseProc(PassiveConfig config, StrikeProcContext strikeCtx, bool triggered, int incomingFinalDamage);
        void OnPostCombat(PassiveConfig config, BattleContext context, BattleUnit owner, BattleUnit other, bool ownerInitiated, bool ownerLandedHit, IList<PassiveCombatEvent> events);
        void OnAuraPostCombat(PassiveConfig config, BattleContext context, BattleUnit auraSource, BattleUnit combatant, IList<PassiveCombatEvent> events);
    }

    public abstract class PassiveBehaviorBase : IPassiveBehavior
    {
        public abstract string BehaviorKey { get; }
        public virtual int DefenseProcOrder => 0;

        public virtual bool GrantsBreakImmunity(PassiveConfig config, BattleUnit owner) => false;

        public virtual bool PreventsAllFollowUp(PassiveConfig config, CombatPassiveQueryContext ctx) => false;

        public virtual int ModifyTerrainMoveCost(PassiveConfig config, BattleUnit owner, TerrainProfile terrain, int currentCost) =>
            currentCost;

        public virtual void CollectSelfCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext ctx,
            ref CombatPassiveModifiers mods)
        {
        }

        public virtual void CollectAuraCombatModifiers(
            PassiveConfig config,
            CombatPassiveQueryContext targetCtx,
            BattleUnit sourceUnit,
            int distance,
            ref CombatPassiveModifiers mods)
        {
        }

        public virtual bool TryEqualizeAttack(
            PassiveConfig config,
            BattleUnit owner,
            int selfBaseAttack,
            int opponentBaseAttack,
            out int equalizedAttack)
        {
            equalizedAttack = selfBaseAttack;
            return false;
        }

        public virtual void OnStrikeOffenseProc(
            PassiveConfig config,
            StrikeProcContext strikeCtx,
            bool triggered)
        {
        }

        public virtual void OnStrikeDefenseProc(
            PassiveConfig config,
            StrikeProcContext strikeCtx,
            bool triggered,
            int incomingFinalDamage)
        {
        }

        public virtual void OnPostCombat(
            PassiveConfig config,
            BattleContext context,
            BattleUnit owner,
            BattleUnit other,
            bool ownerInitiated,
            bool ownerLandedHit,
            IList<PassiveCombatEvent> events)
        {
        }

        public virtual void OnAuraPostCombat(
            PassiveConfig config,
            BattleContext context,
            BattleUnit auraSource,
            BattleUnit combatant,
            IList<PassiveCombatEvent> events)
        {
        }

        protected static int GetArg(PassiveConfig config, string key, int defaultValue = 0)
        {
            if (config?.Args != null && config.Args.TryGetValue(key, out int value))
            {
                return value;
            }

            return defaultValue;
        }

        protected static void ApplyStatArgs(PassiveConfig config, ref CombatPassiveModifiers mods)
        {
            if (config?.Args == null)
            {
                return;
            }

            mods.DamageDelta += GetArg(config, "damage");
            mods.DamageTakenDelta += GetArg(config, "damageTaken");
            mods.PhyDefDelta += GetArg(config, "phyDef");
            mods.MagicDefDelta += GetArg(config, "magicDef");
            mods.HitDelta += GetArg(config, "hit");
            mods.AvoidDelta += GetArg(config, "avoid");
            mods.CritDelta += GetArg(config, "crit");
            mods.CritAvoidDelta += GetArg(config, "critAvoid");
            mods.AttackSpeedDelta += GetArg(config, "attackSpeed");
        }

        protected static bool IsFavorableTerrain(TerrainProfile terrain)
        {
            if (terrain == null)
            {
                return false;
            }

            return terrain.PhysicalAvoidBonus > 0 ||
                   terrain.MagicalAvoidBonus > 0 ||
                   terrain.PhyDefBonus > 0 ||
                   terrain.MagicDefBonus > 0 ||
                   terrain.PAtkBonus > 0 ||
                   terrain.MAtkBonus > 0;
        }

        protected static bool MeetsHpThreshold(BattleUnit unit, IReadOnlyDictionary<string, int> args)
        {
            if (unit == null || unit.BaseStats.MaxHP <= 0)
            {
                return false;
            }

            int curScaled = unit.CurHP * 100;
            int maxHp = unit.BaseStats.MaxHP;

            if (args != null && args.TryGetValue("minHpPct", out int minPct) && curScaled < maxHp * minPct)
            {
                return false;
            }

            if (args != null && args.TryGetValue("maxHpPct", out int maxPct) && curScaled > maxHp * maxPct)
            {
                return false;
            }

            return true;
        }
    }
}
