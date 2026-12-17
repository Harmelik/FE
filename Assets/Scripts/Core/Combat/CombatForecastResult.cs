using System;

namespace FE.Core
{
    /// <summary>
    /// One side's immutable values in a combat forecast.
    /// </summary>
    public readonly struct CombatSideForecast
    {
        public UnitId UnitId { get; }
        public int CurrentHp { get; }
        public int MaxHp { get; }
        public int Damage { get; }
        public int HitChance { get; }
        public int ProjectedHp { get; }
        public bool CanAttack { get; }
        public int CritChance { get; }
        public int AttackCount { get; }
        public int FirstStrikeDamage { get; }
        public int FirstStrikeCritChance { get; }
        public bool CanFollowUp => CanAttack && AttackCount > 1;
        public int TotalForecastDamage =>
            !CanAttack
                ? 0
                : FirstStrikeDamage + Damage * Math.Max(0, AttackCount - 1);

        public CombatSideForecast(
            UnitId unitId,
            int currentHp,
            int maxHp,
            int damage,
            int hitChance,
            int projectedHp,
            bool canAttack,
            int critChance = 0,
            int attackCount = 1,
            int? firstStrikeDamage = null,
            int? firstStrikeCritChance = null)
        {
            if (maxHp <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxHp),
                    maxHp,
                    "Max HP must be greater than zero.");
            }

            if (currentHp < 0 || currentHp > maxHp)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentHp),
                    currentHp,
                    "Current HP must be within the valid HP range.");
            }

            if (damage < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(damage),
                    damage,
                    "Damage cannot be negative.");
            }

            int resolvedFirstStrikeDamage = firstStrikeDamage ?? damage;
            if (resolvedFirstStrikeDamage < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(firstStrikeDamage),
                    resolvedFirstStrikeDamage,
                    "First strike damage cannot be negative.");
            }

            if (hitChance < 0 || hitChance > 100)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(hitChance),
                    hitChance,
                    "Hit chance must be between 0 and 100.");
            }

            if (projectedHp < 0 || projectedHp > maxHp)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(projectedHp),
                    projectedHp,
                    "Projected HP must be within the valid HP range.");
            }

            if (critChance < 0 || critChance > 100)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(critChance),
                    critChance,
                    "Crit chance must be between 0 and 100.");
            }

            int resolvedFirstStrikeCrit = firstStrikeCritChance ?? critChance;
            if (resolvedFirstStrikeCrit < 0 || resolvedFirstStrikeCrit > 100)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(firstStrikeCritChance),
                    resolvedFirstStrikeCrit,
                    "First strike crit chance must be between 0 and 100.");
            }

            if (attackCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackCount),
                    attackCount,
                    "Attack count cannot be negative.");
            }

            UnitId = unitId;
            CurrentHp = currentHp;
            MaxHp = maxHp;
            Damage = damage;
            HitChance = hitChance;
            ProjectedHp = projectedHp;
            CanAttack = canAttack;
            CritChance = canAttack ? critChance : 0;
            FirstStrikeDamage = canAttack ? resolvedFirstStrikeDamage : 0;
            FirstStrikeCritChance = canAttack ? resolvedFirstStrikeCrit : 0;
            AttackCount = canAttack ? Math.Max(1, attackCount) : 0;
        }

        public bool IsDefeatedAfterForecast => ProjectedHp <= 0;
    }

    /// <summary>
    /// Immutable combat forecast calculated for one attacker and one defender.
    /// </summary>
    public readonly struct CombatForecastResult
    {
        public UnitId AttackerId { get; }
        public UnitId DefenderId { get; }
        public int Distance { get; }
        public CombatSideForecast AttackerForecast { get; }
        public CombatSideForecast DefenderForecast { get; }
        public WeaponTriangleResult Triangle { get; }
        public WeaponTriangleOutcome AttackerTriangleOutcome => Triangle.AttackerOutcome;
        public WeaponTriangleOutcome DefenderTriangleOutcome => Triangle.DefenderOutcome;
        public bool TriangleReversed => Triangle.IsReversed;
        public bool WillBreakDefender { get; }
        public bool DefenderAlreadyBroken { get; }
        public bool DefenderCanCounterIfNotBroken { get; }
        public CombatSideForecast DefenderCounterFallbackForecast { get; }
        public CombatSideCalculationBasis AttackerCalculationBasis { get; }
        public CombatSideCalculationBasis DefenderCalculationBasis { get; }
        public bool CanCounter => DefenderForecast.CanAttack;
        public int TotalAttackerRawDamage { get; }
        public int TotalDefenderRawDamage { get; }

        public CombatForecastResult(
            UnitId attackerId,
            UnitId defenderId,
            int distance,
            CombatSideForecast attackerForecast,
            CombatSideForecast defenderForecast,
            int totalAttackerRawDamage = -1,
            int totalDefenderRawDamage = -1,
            WeaponTriangleResult? triangle = null,
            bool willBreakDefender = false,
            bool defenderAlreadyBroken = false,
            bool? defenderCanCounterIfNotBroken = null,
            CombatSideForecast? defenderCounterFallbackForecast = null,
            CombatSideCalculationBasis attackerCalculationBasis = default,
            CombatSideCalculationBasis defenderCalculationBasis = default)
        {
            if (attackerId == defenderId)
            {
                throw new ArgumentException(
                    "Attacker and defender must be different units.");
            }

            if (distance < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(distance),
                    distance,
                    "Combat distance cannot be negative.");
            }

            if (attackerForecast.UnitId != attackerId ||
                defenderForecast.UnitId != defenderId)
            {
                throw new ArgumentException(
                    "Forecast unit IDs must match the combat participants.");
            }

            AttackerId = attackerId;
            DefenderId = defenderId;
            Distance = distance;
            AttackerForecast = attackerForecast;
            DefenderForecast = defenderForecast;
            Triangle = triangle ?? WeaponTriangleResult.Neutral;
            WillBreakDefender = willBreakDefender;
            DefenderAlreadyBroken = defenderAlreadyBroken;
            DefenderCanCounterIfNotBroken = defenderCanCounterIfNotBroken ?? defenderForecast.CanAttack;
            DefenderCounterFallbackForecast = defenderCounterFallbackForecast ?? defenderForecast;
            AttackerCalculationBasis = attackerCalculationBasis;
            DefenderCalculationBasis = defenderCalculationBasis;
            TotalAttackerRawDamage = totalAttackerRawDamage >= 0
                ? totalAttackerRawDamage
                : attackerForecast.TotalForecastDamage;
            TotalDefenderRawDamage = totalDefenderRawDamage >= 0
                ? totalDefenderRawDamage
                : defenderForecast.TotalForecastDamage;
        }
    }
}
