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

            if (!attacker.IsOnBoard || !defender.IsOnBoard)
                throw new InvalidOperationException("Combat participants must be on the board.");

            if (forecast.AttackerId != attacker.Id ||
                forecast.DefenderId != defender.Id)
            {
                throw new ArgumentException(
                    "Forecast participants do not match combat participants.");
            }

            bool attackerWasBrokenBeforeCombat = attacker.IsBroken;
            bool defenderWasBrokenBeforeCombat = defender.IsBroken;
            var strikes = new List<CombatStrikeResult>(4);

            // 1. Attacker initial strike (applies NextStrike modifiers)
            CombatStrikeResult firstStrike = ExecuteSingleStrike(
                context,
                attacker,
                defender,
                forecast.AttackerForecast,
                forecast.AttackerCalculationBasis,
                isCounterattack: false,
                isFollowUp: false,
                useFirstStrikeModifiers: true);
            strikes.Add(firstStrike);

            bool defenderBrokenThisCombat = false;
            if (!defender.IsDead &&
                !defenderWasBrokenBeforeCombat &&
                forecast.Triangle.CanBreakDefender &&
                firstStrike.Hit &&
                !firstStrike.LethalEvaded &&
                (!WeaponTriangleResolver.RequireHpDamageForBreak || firstStrike.Damage > 0))
            {
                defenderBrokenThisCombat = true;
                defender.AddStatus(new UnitStatusInstance(
                    UnitStatusType.Broken,
                    1,
                    remainingTurns: 1,
                    scope: StatusScope.FullTurn,
                    stackMode: StatusStackMode.RefreshDuration,
                    sourceId: "weapon_triangle_break"));
            }

            if (firstStrike.Hit &&
                !firstStrike.LethalEvaded &&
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

            // 2. Defender counterattack (if alive, in range, and neither previously nor newly Broken)
            CombatSideForecast counterForecast = forecast.DefenderForecast.CanAttack
                ? forecast.DefenderForecast
                : forecast.DefenderCounterFallbackForecast;
            bool countered =
                !defender.IsDead &&
                !defenderWasBrokenBeforeCombat &&
                !defenderBrokenThisCombat &&
                forecast.DefenderCanCounterIfNotBroken &&
                counterForecast.CanAttack;

            int defenderRoll = -1;
            bool defenderHit = false;
            int defenderHitChance = 0;
            int defenderTotalDamage = 0;

            if (countered)
            {
                defenderHitChance = counterForecast.HitChance;
                CombatStrikeResult counterStrike = ExecuteSingleStrike(
                    context,
                    defender,
                    attacker,
                    counterForecast,
                    forecast.DefenderCalculationBasis,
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
                    context,
                    attacker,
                    defender,
                    forecast.AttackerForecast,
                    forecast.AttackerCalculationBasis,
                    isCounterattack: false,
                    isFollowUp: true);
                strikes.Add(followUp);

                attackerHit |= followUp.Hit;
                attackerTotalDamage += followUp.Damage;
            }

            // 4. Defender follow-up strike (if both alive, able to counter, and defender AS >= attacker AS + 4)
            if (!defender.IsDead &&
                !attacker.IsDead &&
                countered &&
                counterForecast.CanFollowUp)
            {
                CombatStrikeResult followUpCounter = ExecuteSingleStrike(
                    context,
                    defender,
                    attacker,
                    counterForecast,
                    forecast.DefenderCalculationBasis,
                    isCounterattack: true,
                    isFollowUp: true);
                strikes.Add(followUpCounter);

                defenderHit |= followUpCounter.Hit;
                defenderTotalDamage += followUpCounter.Damage;
            }

            if (!attacker.IsDead && attackerWasBrokenBeforeCombat)
            {
                attacker.ClearStatus(UnitStatusType.Broken);
            }

            if (!defender.IsDead && defenderWasBrokenBeforeCombat)
            {
                defender.ClearStatus(UnitStatusType.Broken);
            }

            List<PassiveCombatEvent> postCombatEvents = PassiveRuleEvaluator.ResolvePostCombat(
                context,
                attacker,
                defender,
                attackerHit,
                defenderHit);

            if (defender.IsDead)
            {
                context.Units.RemoveFromBoard(defender);
            }

            if (attacker.IsDead)
            {
                context.Units.RemoveFromBoard(attacker);
            }

            // Award real-time Fire Emblem EXP & class mastery to the participating player unit
            // (covers both player-phase offense and enemy-phase counterattacks).
            BattleUnit playerUnit = null;
            BattleUnit enemyUnit = null;
            int playerHpDamage = 0;
            bool enemyDefeated = false;
            if (attacker.Fac == Faction.Player && defender.Fac == Faction.Enemy)
            {
                playerUnit = attacker;
                enemyUnit = defender;
                playerHpDamage = attackerTotalDamage;
                enemyDefeated = defender.IsDead;
            }
            else if (defender.Fac == Faction.Player && attacker.Fac == Faction.Enemy)
            {
                playerUnit = defender;
                enemyUnit = attacker;
                playerHpDamage = defenderTotalDamage;
                enemyDefeated = attacker.IsDead;
            }

            if (playerUnit != null && !playerUnit.IsDead && playerUnit.HasBattleProgression)
            {
                BattleExpCalculator.CalculateCombatGain(
                    playerUnit,
                    enemyUnit,
                    playerHpDamage,
                    enemyDefeated,
                    out int expGain,
                    out int masteryGain);
                BattleProgressionGainEvent gainEvt = playerUnit.ApplyBattleProgressionGain(
                    expGain,
                    masteryGain,
                    isKill: enemyDefeated);
                context.RecordProgressionGain(gainEvt);
            }

            // Recoil can kill the recipient, and chest EXP must not change the combat award.
            if (defender.IsDead) MapInteractableQuery.RecoverStolenChest(context, defender, attacker);
            if (attacker.IsDead) MapInteractableQuery.RecoverStolenChest(context, attacker, defender);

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
                strikes,
                defenderBrokenThisCombat,
                postCombatEvents);
        }

        private static CombatStrikeResult ExecuteSingleStrike(
            BattleContext context,
            BattleUnit striker,
            BattleUnit target,
            CombatSideForecast sideForecast,
            CombatSideCalculationBasis basis,
            bool isCounterattack,
            bool isFollowUp,
            bool useFirstStrikeModifiers = false)
        {
            IBattleRandom battleRandom = context.BattleRandom;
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
            int lifestealHeal = 0;
            bool lethalEvaded = false;
            int lethalHealAmount = 0;
            IReadOnlyList<PassiveTriggerRecord> triggeredPassives = null;

            if (hit)
            {
                DamageType damageType = basis.IsValid
                    ? basis.WeaponDamageType
                    : (striker.EquippedWeapon != null ? striker.EquippedWeapon.DamageType : DamageType.Physical);

                var strikeCtx = new StrikeProcContext(
                    context,
                    striker,
                    target,
                    damageType,
                    basis.GuaranteedIgnoreDefensePct,
                    basis.GuaranteedDamageReducePct);

                PassiveRuleEvaluator.EvaluateStrikeOffenseProcs(strikeCtx, battleRandom);

                if (strikeCritChance > 0)
                {
                    critRoll = battleRandom.RollPercent();
                    isCrit = critRoll < strikeCritChance;
                }

                int firstStrikeExtra = useFirstStrikeModifiers
                    ? striker.GetNextStrikeDamageBonus()
                    : 0;

                int preReductionFinal = basis.IsValid
                    ? PassiveRuleEvaluator.ComputeStrikeDamage(
                        basis,
                        firstStrikeExtra,
                        strikeCtx.IgnoreDefensePct,
                        isCrit,
                        0)
                    : (isCrit
                        ? strikeDamage * CombatForecastQuery.CritDamageMultiplier
                        : strikeDamage);

                PassiveRuleEvaluator.EvaluateStrikeDefenseProcs(strikeCtx, battleRandom, preReductionFinal);

                int afterMitigationFinal = basis.IsValid
                    ? PassiveRuleEvaluator.ComputeStrikeDamage(
                        basis,
                        firstStrikeExtra,
                        strikeCtx.IgnoreDefensePct,
                        isCrit,
                        strikeCtx.DamageReducePct)
                    : preReductionFinal * Math.Max(0, 100 - strikeCtx.DamageReducePct) / 100;

                int projectedHpDamage = Math.Max(0, afterMitigationFinal - target.Shield);
                PassiveRuleEvaluator.EvaluateStrikeLethalGuardProcs(strikeCtx, battleRandom, projectedHpDamage);

                if (strikeCtx.LethalEvaded)
                {
                    lethalEvaded = true;
                    lethalHealAmount = strikeCtx.LethalHealAmount;
                    hpDamage = 0;
                    shieldAbsorbed = 0;
                }
                else
                {
                    target.ApplyDamageDetailed(
                        afterMitigationFinal,
                        out hpDamage,
                        out shieldAbsorbed, deferLoot: true);

                    if (strikeCtx.LifestealPct > 0 && hpDamage > 0 && !striker.IsDead)
                    {
                        int healRequest = Math.Max(1, hpDamage * strikeCtx.LifestealPct / 100);
                        lifestealHeal = striker.Heal(healRequest);
                    }
                }

                if (strikeCtx.TriggeredPassives.Count > 0)
                {
                    triggeredPassives = strikeCtx.TriggeredPassives;
                }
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
                target.CurHP,
                triggeredPassives,
                lifestealHeal,
                lethalEvaded,
                lethalHealAmount);
        }
    }
}
