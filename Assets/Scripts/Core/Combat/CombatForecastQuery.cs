using System;

namespace FE.Core
{
    /// <summary>
    /// Calculates deterministic combat forecasts without changing battle state
    /// or consuming random numbers.
    /// </summary>
    public static class CombatForecastQuery
    {
        public const int FollowUpSpeedThreshold = 4;
        public const int CritDamageMultiplier = 3;

        public static bool TryCalculate(
            BattleContext context,
            BattleUnit attacker,
            BattleUnit defender,
            GridCoord attackPosition,
            out CombatForecastResult result)
        {
            result = default;

            if (context == null ||
                attacker == null ||
                defender == null ||
                attacker.IsDead ||
                defender.IsDead ||
                ReferenceEquals(attacker, defender) ||
                attacker.Id == defender.Id ||
                attacker.Fac == defender.Fac ||
                !context.Map.IsInside(attackPosition) ||
                !context.Map.IsInside(defender.CurGrid))
            {
                return false;
            }

            int distance = CalculateDistance(
                attackPosition,
                defender.CurGrid);

            WeaponProfile attackerWeapon = attacker.EquippedWeapon;
            WeaponProfile defenderWeapon = defender.EquippedWeapon;

            if (!attackerWeapon.CanAttackAtDistance(distance))
            {
                return false;
            }

            TerrainProfile attackerTerrain =
                context.Map.GetTerrain(attackPosition);
            TerrainProfile defenderTerrain =
                context.Map.GetTerrain(defender.CurGrid);

            int attackerDamage = CalculateDamage(
                attacker.GetAttackPower(attackerTerrain),
                CalculateDefense(
                    defender,
                    defenderTerrain,
                    attackerWeapon.DamageType));

            int attackerHitChance = CalculateHitChance(
                attacker.GetPanelHit(),
                defender.GetPanelAvoid(attackerWeapon.DamageType, defenderTerrain));

            int attackerCritChance = CalculateCritChance(
                attacker.GetPanelCrit(),
                defender.GetCritAvoid());

            int attackerFirstStrikeDamage = Math.Max(
                0,
                attackerDamage + attacker.GetNextStrikeDamageBonus());
            int attackerFirstStrikeCrit = Math.Max(
                0,
                Math.Min(100, attackerCritChance + attacker.GetNextStrikeCritBonus()));

            bool defenderCanAttack =
                defenderWeapon.CanAttackAtDistance(distance);

            int defenderDamage = defenderCanAttack ?
                CalculateDamage(
                    defender.GetAttackPower(defenderTerrain),
                    CalculateDefense(
                        attacker,
                        attackerTerrain,
                        defenderWeapon.DamageType)) : 0;

            int defenderHitChance = defenderCanAttack ?
                CalculateHitChance(
                    defender.GetPanelHit(),
                    attacker.GetPanelAvoid(defenderWeapon.DamageType, attackerTerrain)) : 0;

            int defenderCritChance = defenderCanAttack ?
                CalculateCritChance(
                    defender.GetPanelCrit(),
                    attacker.GetCritAvoid()) : 0;

            int speedDiff = attacker.AttackSpeed - defender.AttackSpeed;
            int attackerAttackCount = speedDiff >= FollowUpSpeedThreshold ? 2 : 1;
            int defenderAttackCount = defenderCanAttack
                ? (-speedDiff >= FollowUpSpeedThreshold ? 2 : 1)
                : 0;

            int simAttackerHp = attacker.CurHP;
            int simAttackerShield = attacker.Shield;
            int simDefenderHp = defender.CurHP;
            int simDefenderShield = defender.Shield;
            int totalAttackerRawDamage = 0;
            int totalDefenderRawDamage = 0;

            // Strike 1: Attacker initial attack (applies NextStrike bonuses only to first strike)
            ApplySimulatedStrike(
                attackerFirstStrikeDamage,
                ref simDefenderHp,
                ref simDefenderShield,
                ref totalAttackerRawDamage);

            // Strike 2: Defender counterattack (if alive and in range)
            if (defenderCanAttack && simDefenderHp > 0)
            {
                ApplySimulatedStrike(
                    defenderDamage,
                    ref simAttackerHp,
                    ref simAttackerShield,
                    ref totalDefenderRawDamage);
            }

            // Strike 3: Attacker follow-up (if both alive and attacker doubles; uses base damage without NextStrike bonus)
            if (attackerAttackCount > 1 && simAttackerHp > 0 && simDefenderHp > 0)
            {
                ApplySimulatedStrike(
                    attackerDamage,
                    ref simDefenderHp,
                    ref simDefenderShield,
                    ref totalAttackerRawDamage);
            }

            // Strike 4: Defender follow-up (if both alive, in range, and defender doubles)
            if (defenderAttackCount > 1 && simDefenderHp > 0 && simAttackerHp > 0)
            {
                ApplySimulatedStrike(
                    defenderDamage,
                    ref simAttackerHp,
                    ref simAttackerShield,
                    ref totalDefenderRawDamage);
            }

            var attackerForecast = new CombatSideForecast(
                attacker.Id,
                attacker.CurHP,
                attacker.BaseStats.MaxHP,
                attackerDamage,
                attackerHitChance,
                simAttackerHp,
                true,
                attackerCritChance,
                attackerAttackCount,
                attackerFirstStrikeDamage,
                attackerFirstStrikeCrit);

            var defenderForecast = new CombatSideForecast(
                defender.Id,
                defender.CurHP,
                defender.BaseStats.MaxHP,
                defenderDamage,
                defenderHitChance,
                simDefenderHp,
                defenderCanAttack,
                defenderCritChance,
                defenderAttackCount);

            result = new CombatForecastResult(
                attacker.Id,
                defender.Id,
                distance,
                attackerForecast,
                defenderForecast,
                totalAttackerRawDamage,
                totalDefenderRawDamage);

            return true;
        }

        private static void ApplySimulatedStrike(
            int rawDamage,
            ref int targetHp,
            ref int targetShield,
            ref int totalRawDamage)
        {
            totalRawDamage += rawDamage;
            int absorbed = Math.Min(targetShield, rawDamage);
            targetShield -= absorbed;
            int hpDamage = Math.Max(0, rawDamage - absorbed);
            targetHp = Math.Max(0, targetHp - hpDamage);
        }

        private static int CalculateDistance(
            GridCoord from,
            GridCoord to)
        {
            return Math.Abs(from.x - to.x) +
                   Math.Abs(from.y - to.y);
        }

        private static int CalculateDamage(
            int attack,
            int defense)
        {
            return Math.Max(0, attack - defense);
        }

        private static int CalculateDefense(
            BattleUnit unit,
            TerrainProfile terrain,
            DamageType damageType)
        {
            int baseDefense = damageType == DamageType.Magical
                ? unit.BaseStats.MagicDef
                : unit.BaseStats.PhyDef;

            return baseDefense +
                   terrain.GetDefenseBonus(damageType);
        }

        private static int CalculateHitChance(
            int hit,
            int avoid)
        {
            return Math.Max(0, Math.Min(100, hit - avoid));
        }

        private static int CalculateCritChance(
            int panelCrit,
            int critAvoid)
        {
            return Math.Max(0, Math.Min(100, panelCrit - critAvoid));
        }
    }
}
