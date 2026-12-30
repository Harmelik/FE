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
            out CombatForecastResult result,
            WeaponProfile attackerWeaponOverride = null)
        {
            result = default;

            if (context == null ||
                attacker == null ||
                defender == null ||
                !attacker.IsOnBoard ||
                !defender.IsOnBoard ||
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

            WeaponProfile attackerWeapon = attackerWeaponOverride ?? attacker.EquippedWeapon;
            WeaponProfile defenderWeapon = defender.EquippedWeapon;

            if (attackerWeapon == null || !attackerWeapon.CanAttackAtDistance(distance))
            {
                return false;
            }

            TerrainProfile attackerTerrain =
                context.Map.GetTerrain(attackPosition);
            TerrainProfile defenderTerrain =
                context.Map.GetTerrain(defender.CurGrid);

            WeaponTriangleResult triangle = WeaponTriangleResolver.Evaluate(
                attackerWeapon,
                defenderWeapon,
                defender.IsImmuneToBreak);

            bool defenderInRange =
                defenderWeapon != null && defenderWeapon.CanAttackAtDistance(distance);
            bool defenderAlreadyBroken = defender.IsBroken;
            bool defenderCanCounterIfNotBroken = defenderInRange && !defenderAlreadyBroken;

            var attackerPassiveCtx = new CombatPassiveQueryContext(
                context,
                attacker,
                defender,
                attackPosition,
                defender.CurGrid,
                attackerTerrain,
                defenderTerrain,
                attackerWeapon,
                defenderWeapon,
                isInitiating: true,
                selfCanCounter: true,
                opponentCanCounter: defenderCanCounterIfNotBroken,
                opponentIsBroken: defenderAlreadyBroken);

            var defenderPassiveCtx = new CombatPassiveQueryContext(
                context,
                defender,
                attacker,
                defender.CurGrid,
                attackPosition,
                defenderTerrain,
                attackerTerrain,
                defenderWeapon,
                attackerWeapon,
                isInitiating: false,
                selfCanCounter: defenderCanCounterIfNotBroken,
                opponentCanCounter: true,
                opponentIsBroken: attacker.IsBroken);

            int rawAttackerPanelAtk = attacker.GetAttackPower(attackerTerrain, attackerWeapon);
            int rawDefenderPanelAtk = defenderWeapon != null
                ? defender.GetAttackPower(defenderTerrain, defenderWeapon)
                : 0;

            PassiveRuleEvaluator.EvaluateCombatPair(
                attackerPassiveCtx,
                defenderPassiveCtx,
                rawAttackerPanelAtk,
                rawDefenderPanelAtk,
                out CombatPassiveModifiers attackerMods,
                out CombatPassiveModifiers defenderMods,
                out int resolvedAttackerBaseAtk,
                out int resolvedDefenderBaseAtk);

            int defenderDefenseAgainstAttacker = CalculateDefense(
                defender,
                defenderTerrain,
                attackerWeapon.DamageType,
                defenderMods);

            int attackerAttackWithFlatMods = Math.Max(
                0,
                resolvedAttackerBaseAtk +
                triangle.AttackerDamageDelta +
                attackerMods.DamageDelta +
                defenderMods.DamageTakenDelta +
                (attackerWeapon.DamageType == DamageType.Magical ? defenderMods.IncomingMagicDamageDelta : 0));

            var attackerBasis = new CombatSideCalculationBasis(
                attackerAttackWithFlatMods,
                defenderDefenseAgainstAttacker,
                attackerWeapon.DamageType,
                attackerMods.GuaranteedIgnoreDefensePct,
                defenderMods.GuaranteedDamageReducePct);

            int attackerDamage = PassiveRuleEvaluator.ComputeStrikeDamage(
                attackerBasis,
                0,
                attackerBasis.GuaranteedIgnoreDefensePct,
                false,
                attackerBasis.GuaranteedDamageReducePct);

            int attackerHitChance = CalculateHitChance(
                attacker.GetPanelHit(attackerWeapon) + triangle.AttackerHitDelta + attackerMods.HitDelta,
                defender.GetPanelAvoid(attackerWeapon.DamageType, defenderTerrain) + defenderMods.AvoidDelta);

            int attackerCritChance = CalculateCritChance(
                attacker.GetPanelCrit(attackerWeapon) + attackerMods.CritDelta,
                defender.GetCritAvoid() + defenderMods.CritAvoidDelta);

            int attackerFirstStrikeDamage = PassiveRuleEvaluator.ComputeStrikeDamage(
                attackerBasis,
                attacker.GetNextStrikeDamageBonus(),
                attackerBasis.GuaranteedIgnoreDefensePct,
                false,
                attackerBasis.GuaranteedDamageReducePct);
            int attackerFirstStrikeCrit = Math.Max(
                0,
                Math.Min(100, attackerCritChance + attacker.GetNextStrikeCritBonus()));

            int defenderFirstStrikeHpPotential = Math.Max(0, attackerFirstStrikeDamage - defender.Shield);
            bool willBreakDefender =
                !defenderAlreadyBroken &&
                triangle.CanBreakDefender &&
                (!WeaponTriangleResolver.RequireHpDamageForBreak ||
                 (attackerHitChance > 0 && defenderFirstStrikeHpPotential > 0));

            bool defenderCanAttack = defenderCanCounterIfNotBroken && !willBreakDefender;

            int attackerDefenseAgainstDefender = defenderInRange
                ? CalculateDefense(attacker, attackerTerrain, defenderWeapon.DamageType, attackerMods)
                : 0;

            int defenderAttackWithFlatMods = defenderInRange
                ? Math.Max(
                    0,
                    resolvedDefenderBaseAtk +
                    triangle.DefenderDamageDelta +
                    defenderMods.DamageDelta +
                    attackerMods.DamageTakenDelta +
                    (defenderWeapon.DamageType == DamageType.Magical ? attackerMods.IncomingMagicDamageDelta : 0))
                : 0;

            CombatSideCalculationBasis defenderBasis = defenderInRange
                ? new CombatSideCalculationBasis(
                    defenderAttackWithFlatMods,
                    attackerDefenseAgainstDefender,
                    defenderWeapon.DamageType,
                    defenderMods.GuaranteedIgnoreDefensePct,
                    attackerMods.GuaranteedDamageReducePct)
                : default;

            int defenderDamage = defenderInRange
                ? PassiveRuleEvaluator.ComputeStrikeDamage(
                    defenderBasis,
                    0,
                    defenderBasis.GuaranteedIgnoreDefensePct,
                    false,
                    defenderBasis.GuaranteedDamageReducePct)
                : 0;

            int defenderHitChance = defenderInRange
                ? CalculateHitChance(
                    defender.GetPanelHit() + triangle.DefenderHitDelta + defenderMods.HitDelta,
                    attacker.GetPanelAvoid(defenderWeapon.DamageType, attackerTerrain, attackerWeapon) + attackerMods.AvoidDelta)
                : 0;

            int defenderCritChance = defenderInRange
                ? CalculateCritChance(
                    defender.GetPanelCrit() + defenderMods.CritDelta,
                    attacker.GetCritAvoid() + attackerMods.CritAvoidDelta)
                : 0;

            int speedDiff = (attacker.GetAttackSpeed(attackerWeapon) + attackerMods.AttackSpeedDelta) -
                            (defender.GetAttackSpeed(defenderWeapon) + defenderMods.AttackSpeedDelta);
            int attackerAttackCount = !attackerMods.PreventAllFollowUp && speedDiff >= FollowUpSpeedThreshold ? 2 : 1;
            int defenderPotentialAttackCount = defenderCanCounterIfNotBroken
                ? (!defenderMods.PreventAllFollowUp && -speedDiff >= FollowUpSpeedThreshold ? 2 : 1)
                : 0;
            int defenderAttackCount = defenderCanAttack ? defenderPotentialAttackCount : 0;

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

            // Strike 2: Defender counterattack (if alive, in range, and not broken)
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

            // Strike 4: Defender follow-up (if both alive, in range, not broken, and defender doubles)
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
                defenderCanAttack ? defenderDamage : 0,
                defenderCanAttack ? defenderHitChance : 0,
                simDefenderHp,
                defenderCanAttack,
                defenderCanAttack ? defenderCritChance : 0,
                defenderAttackCount);

            var defenderFallbackForecast = new CombatSideForecast(
                defender.Id,
                defender.CurHP,
                defender.BaseStats.MaxHP,
                defenderDamage,
                defenderHitChance,
                simDefenderHp,
                defenderCanCounterIfNotBroken,
                defenderCritChance,
                defenderPotentialAttackCount);

            result = new CombatForecastResult(
                attacker.Id,
                defender.Id,
                distance,
                attackerForecast,
                defenderForecast,
                totalAttackerRawDamage,
                totalDefenderRawDamage,
                triangle,
                willBreakDefender,
                defenderAlreadyBroken,
                defenderCanCounterIfNotBroken,
                defenderFallbackForecast,
                attackerBasis,
                defenderBasis);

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
            DamageType damageType,
            CombatPassiveModifiers unitMods)
        {
            int passiveDef = damageType == DamageType.Magical
                ? unitMods.MagicDefDelta
                : unitMods.PhyDefDelta;
            return Math.Max(0, unit.GetEffectiveDefense(damageType, terrain) + passiveDef);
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
