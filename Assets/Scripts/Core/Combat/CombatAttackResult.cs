using System;
using System.Collections.Generic;

namespace FE.Core
{
    public readonly struct CombatStrikeResult
    {
        public UnitId StrikerId { get; }
        public UnitId TargetId { get; }
        public bool IsCounterattack { get; }
        public bool IsFollowUp { get; }
        public int HitChance { get; }
        public int HitRoll { get; }
        public bool Hit { get; }
        public int CritChance { get; }
        public int CritRoll { get; }
        public bool IsCrit { get; }
        public int Damage { get; }
        public int ShieldAbsorbed { get; }
        public int TargetRemainingHp { get; }
        public IReadOnlyList<PassiveTriggerRecord> TriggeredPassives { get; }
        public int LifestealHeal { get; }
        public bool LethalEvaded { get; }
        public int LethalHealAmount { get; }
        public bool TargetDefeated => TargetRemainingHp <= 0;

        public CombatStrikeResult(
            UnitId strikerId,
            UnitId targetId,
            bool isCounterattack,
            bool isFollowUp,
            int hitChance,
            int hitRoll,
            bool hit,
            int critChance,
            int critRoll,
            bool isCrit,
            int damage,
            int shieldAbsorbed,
            int targetRemainingHp,
            IReadOnlyList<PassiveTriggerRecord> triggeredPassives = null,
            int lifestealHeal = 0,
            bool lethalEvaded = false,
            int lethalHealAmount = 0)
        {
            StrikerId = strikerId;
            TargetId = targetId;
            IsCounterattack = isCounterattack;
            IsFollowUp = isFollowUp;
            HitChance = hitChance;
            HitRoll = hitRoll;
            Hit = hit;
            CritChance = critChance;
            CritRoll = critRoll;
            IsCrit = isCrit;
            Damage = damage;
            ShieldAbsorbed = shieldAbsorbed;
            TargetRemainingHp = targetRemainingHp;
            TriggeredPassives = triggeredPassives ?? Array.Empty<PassiveTriggerRecord>();
            LifestealHeal = lifestealHeal;
            LethalEvaded = lethalEvaded;
            LethalHealAmount = lethalHealAmount;
        }
    }

    /// <summary>
    /// Values produced after a combat exchange (initial strike, optional counterattack,
    /// and any speed-based follow-up strikes).
    /// </summary>
    public readonly struct CombatAttackResult
    {
        public UnitId AttackerId { get; }
        public UnitId DefenderId { get; }
        public int AttackerHitChance { get; }
        public int AttackerRoll { get; }
        public bool AttackerHit { get; }
        public int AttackerDamage { get; }
        public bool Countered { get; }
        public int DefenderHitChance { get; }
        public int DefenderRoll { get; }
        public bool DefenderHit { get; }
        public int DefenderDamage { get; }
        public int AttackerRemainingHp { get; }
        public int DefenderRemainingHp { get; }
        public GridCoord AttackerGrid { get; }
        public GridCoord DefenderGrid { get; }
        public IReadOnlyList<CombatStrikeResult> Strikes { get; }
        public bool AttackerFollowedUp { get; }
        public bool DefenderFollowedUp { get; }
        public bool AttackerCritted { get; }
        public bool DefenderCritted { get; }
        public bool DefenderBroken { get; }
        public IReadOnlyList<PassiveCombatEvent> PostCombatEvents { get; }
        public bool AttackerDefeated => AttackerRemainingHp <= 0;
        public bool DefenderDefeated => DefenderRemainingHp <= 0;

        public CombatAttackResult(
            UnitId attackerId,
            UnitId defenderId,
            int attackerHitChance,
            int attackerRoll,
            bool attackerHit,
            int attackerDamage,
            bool countered,
            int defenderHitChance,
            int defenderRoll,
            bool defenderHit,
            int defenderDamage,
            int attackerRemainingHp,
            int defenderRemainingHp,
            GridCoord attackerGrid,
            GridCoord defenderGrid)
            : this(
                attackerId,
                defenderId,
                attackerHitChance,
                attackerRoll,
                attackerHit,
                attackerDamage,
                countered,
                defenderHitChance,
                defenderRoll,
                defenderHit,
                defenderDamage,
                attackerRemainingHp,
                defenderRemainingHp,
                attackerGrid,
                defenderGrid,
                BuildLegacyStrikes(
                    attackerId,
                    defenderId,
                    attackerHitChance,
                    attackerRoll,
                    attackerHit,
                    attackerDamage,
                    countered,
                    defenderHitChance,
                    defenderRoll,
                    defenderHit,
                    defenderDamage,
                    attackerRemainingHp,
                    defenderRemainingHp))
        {
        }

        public CombatAttackResult(
            UnitId attackerId,
            UnitId defenderId,
            int attackerHitChance,
            int attackerRoll,
            bool attackerHit,
            int attackerDamage,
            bool countered,
            int defenderHitChance,
            int defenderRoll,
            bool defenderHit,
            int defenderDamage,
            int attackerRemainingHp,
            int defenderRemainingHp,
            GridCoord attackerGrid,
            GridCoord defenderGrid,
            IReadOnlyList<CombatStrikeResult> strikes,
            bool defenderBroken = false,
            IReadOnlyList<PassiveCombatEvent> postCombatEvents = null)
        {
            if (attackerId == defenderId)
            {
                throw new ArgumentException(
                    "Attacker and defender must be different units.");
            }

            if (!IsPercent(attackerHitChance) ||
                !IsPercent(attackerRoll) ||
                !IsPercent(defenderHitChance))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackerHitChance),
                    "Hit chances and rolls must be between 0 and 100.");
            }

            if (countered && !IsPercent(defenderRoll))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(defenderRoll),
                    "A counterattack must contain a valid roll.");
            }

            if (!countered && defenderRoll != -1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(defenderRoll),
                    "A skipped counterattack must use -1 as its roll.");
            }

            if (!countered &&
                (defenderHit ||
                 defenderDamage != 0 ||
                 defenderHitChance != 0))
            {
                throw new ArgumentException(
                    "A skipped counterattack cannot hit or deal damage.");
            }

            if ((!attackerHit && attackerDamage != 0) ||
                (!defenderHit && defenderDamage != 0))
            {
                throw new ArgumentException(
                    "A missed attack cannot deal damage.");
            }

            if (attackerDamage < 0 ||
                defenderDamage < 0 ||
                attackerRemainingHp < 0 ||
                defenderRemainingHp < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attackerDamage),
                    "Damage and remaining HP cannot be negative.");
            }

            AttackerId = attackerId;
            DefenderId = defenderId;
            AttackerHitChance = attackerHitChance;
            AttackerRoll = attackerRoll;
            AttackerHit = attackerHit;
            AttackerDamage = attackerDamage;
            Countered = countered;
            DefenderHitChance = defenderHitChance;
            DefenderRoll = defenderRoll;
            DefenderHit = defenderHit;
            DefenderDamage = defenderDamage;
            AttackerRemainingHp = attackerRemainingHp;
            DefenderRemainingHp = defenderRemainingHp;
            AttackerGrid = attackerGrid;
            DefenderGrid = defenderGrid;

            var strikeList = strikes != null
                ? new List<CombatStrikeResult>(strikes)
                : new List<CombatStrikeResult>();
            Strikes = strikeList;

            bool attackerFollowedUp = false;
            bool defenderFollowedUp = false;
            bool attackerCritted = false;
            bool defenderCritted = false;

            for (int i = 0; i < strikeList.Count; i++)
            {
                CombatStrikeResult s = strikeList[i];
                if (!s.IsCounterattack)
                {
                    if (s.IsFollowUp) attackerFollowedUp = true;
                    if (s.IsCrit) attackerCritted = true;
                }
                else
                {
                    if (s.IsFollowUp) defenderFollowedUp = true;
                    if (s.IsCrit) defenderCritted = true;
                }
            }

            AttackerFollowedUp = attackerFollowedUp;
            DefenderFollowedUp = defenderFollowedUp;
            AttackerCritted = attackerCritted;
            DefenderCritted = defenderCritted;
            DefenderBroken = defenderBroken;
            PostCombatEvents = postCombatEvents ?? Array.Empty<PassiveCombatEvent>();
        }

        private static List<CombatStrikeResult> BuildLegacyStrikes(
            UnitId attackerId,
            UnitId defenderId,
            int attackerHitChance,
            int attackerRoll,
            bool attackerHit,
            int attackerDamage,
            bool countered,
            int defenderHitChance,
            int defenderRoll,
            bool defenderHit,
            int defenderDamage,
            int attackerRemainingHp,
            int defenderRemainingHp)
        {
            var list = new List<CombatStrikeResult>(2)
            {
                new CombatStrikeResult(
                    attackerId,
                    defenderId,
                    isCounterattack: false,
                    isFollowUp: false,
                    attackerHitChance,
                    attackerRoll,
                    attackerHit,
                    critChance: 0,
                    critRoll: -1,
                    isCrit: false,
                    attackerDamage,
                    shieldAbsorbed: 0,
                    defenderRemainingHp)
            };

            if (countered)
            {
                list.Add(new CombatStrikeResult(
                    defenderId,
                    attackerId,
                    isCounterattack: true,
                    isFollowUp: false,
                    defenderHitChance,
                    defenderRoll,
                    defenderHit,
                    critChance: 0,
                    critRoll: -1,
                    isCrit: false,
                    defenderDamage,
                    shieldAbsorbed: 0,
                    attackerRemainingHp));
            }

            return list;
        }

        private static bool IsPercent(int value)
        {
            return value >= 0 && value <= 100;
        }
    }
}
