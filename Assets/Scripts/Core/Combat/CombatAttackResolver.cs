using System;
using System.Collections.Generic;

namespace FE.Core
{
    /// <summary>
    /// Resolves an already validated combat exchange and applies its results.
    /// </summary>
    public static class CombatAttackResolver
    {
        public static CombatAttackResult Resolve(
            BattleContext context,
            BattleUnit attacker,
            BattleUnit defender,
            CombatForecastResult forecast)
        {
            if (context == null ||
                attacker == null ||
                defender == null ||
                context.BattleRandom == null)
            {
                throw new ArgumentNullException(
                    nameof(context),
                    "Combat context, participants, and random source are required.");
            }

            if (forecast.AttackerId != attacker.Id ||
                forecast.DefenderId != defender.Id)
            {
                throw new ArgumentException(
                    "Forecast participants do not match combat participants.");
            }

            var strikes = new List<CombatStrikeResult>(4);

            // 1. Attacker initial strike (applies NextStrike modifiers)
            CombatStrikeResult firstStrike = ExecuteSingleStrike(
                context.BattleRandom,
                attacker,
                defender,
                forecast.AttackerForecast,
                isCounterattack: false,
                isFollowUp: false,
                useFirstStrikeModifiers: true);
            strikes.Add(firstStrike);

            if (firstStrike.Hit &&
                !defender.IsDead &&
                attacker.HasApplyPoisonOnHit(out int poisonDamage))
            {
                defender.AddStatus(new UnitStatusInstance(
                    UnitStatusType.Poisoned,
                    poisonDamage,
                    remainingTurns: 2,
                    scope: StatusScope.MultiTurn,
                    stackMode: StatusStackMode.RefreshDuration,
                    sourceId: "poison_on_hit"));
            }

            attacker.ConsumeNextStrikeStatuses();

            int attackerRoll = firstStrike.HitRoll;
            bool attackerHit = firstStrike.Hit;
            int attackerTotalDamage = firstStrike.Damage;

            // 2. Defender counterattack (if alive and in range)
            bool countered =
                !defender.IsDead &&
                forecast.DefenderForecast.CanAttack;

            int defenderRoll = -1;
            bool defenderHit = false;
            int defenderHitChance = 0;
            int defenderTotalDamage = 0;

            if (countered)
            {
                defenderHitChance = forecast.DefenderForecast.HitChance;
                CombatStrikeResult counterStrike = ExecuteSingleStrike(
                    context.BattleRandom,
                    defender,
                    attacker,
                    forecast.DefenderForecast,
                    isCounterattack: true,
                    isFollowUp: false);
                strikes.Add(counterStrike);

                defenderRoll = counterStrike.HitRoll;
                defenderHit = counterStrike.Hit;
                defenderTotalDamage += counterStrike.Damage;
            }

            // 3. Attacker follow-up strike (if both alive and attacker AS >= defender AS + 4)
            if (!attacker.IsDead &&
                !defender.IsDead &&
                forecast.AttackerForecast.CanFollowUp)
            {
                CombatStrikeResult followUp = ExecuteSingleStrike(
                    context.BattleRandom,
                    attacker,
                    defender,
                    forecast.AttackerForecast,
                    isCounterattack: false,
                    isFollowUp: true);
                strikes.Add(followUp);

                attackerHit |= followUp.Hit;
                attackerTotalDamage += followUp.Damage;
            }

            // 4. Defender follow-up strike (if both alive, in range, and defender AS >= attacker AS + 4)
            if (!defender.IsDead &&
                !attacker.IsDead &&
                forecast.DefenderForecast.CanFollowUp)
            {
                CombatStrikeResult followUpCounter = ExecuteSingleStrike(
                    context.BattleRandom,
                    defender,
                    attacker,
                    forecast.DefenderForecast,
                    isCounterattack: true,
                    isFollowUp: true);
                strikes.Add(followUpCounter);

                defenderHit |= followUpCounter.Hit;
                defenderTotalDamage += followUpCounter.Damage;
            }

            if (defender.IsDead)
            {
                context.Units.RemoveFromBoard(defender);
            }

            if (attacker.IsDead)
            {
                context.Units.RemoveFromBoard(attacker);
            }

            return new CombatAttackResult(
                attacker.Id,
                defender.Id,
                forecast.AttackerForecast.HitChance,
                attackerRoll,
                attackerHit,
                attackerTotalDamage,
                countered,
                defenderHitChance,
                defenderRoll,
                defenderHit,
                defenderTotalDamage,
                attacker.CurHP,
                defender.CurHP,
                attacker.CurGrid,
                defender.CurGrid,
                strikes);
        }

        private static CombatStrikeResult ExecuteSingleStrike(
            IBattleRandom battleRandom,
            BattleUnit striker,
            BattleUnit target,
            CombatSideForecast sideForecast,
            bool isCounterattack,
            bool isFollowUp,
            bool useFirstStrikeModifiers = false)
        {
            int strikeDamage = useFirstStrikeModifiers
                ? sideForecast.FirstStrikeDamage
                : sideForecast.Damage;
            int strikeCritChance = useFirstStrikeModifiers
                ? sideForecast.FirstStrikeCritChance
                : sideForecast.CritChance;

            int hitRoll = battleRandom.RollPercent();
            bool hit = hitRoll < sideForecast.HitChance;

            int critRoll = -1;
            bool isCrit = false;
            int hpDamage = 0;
            int shieldAbsorbed = 0;

            if (hit)
            {
                if (strikeCritChance > 0)
                {
                    critRoll = battleRandom.RollPercent();
                    isCrit = critRoll < strikeCritChance;
                }

                int rawDamage = isCrit
                    ? strikeDamage * CombatForecastQuery.CritDamageMultiplier
                    : strikeDamage;
                target.ApplyDamageDetailed(
                    rawDamage,
                    out hpDamage,
                    out shieldAbsorbed);
            }

            return new CombatStrikeResult(
                striker.Id,
                target.Id,
                isCounterattack,
                isFollowUp,
                sideForecast.HitChance,
                hitRoll,
                hit,
                strikeCritChance,
                critRoll,
                isCrit,
                hpDamage,
                shieldAbsorbed,
                target.CurHP);
        }
    }
}
