using System;
using FE.Core.Config;

namespace FE.Core
{
    /// <summary>
    /// Fire Emblem Engage/Three Houses-style deterministic EXP & class mastery calculator
    /// with per-enemy chip-EXP pool and per-stage support-EXP anti-abuse caps.
    /// </summary>
    public static class BattleExpCalculator
    {
        public static int KillBase => GetConst(c => c.ExpKillBase, 30);
        public static int LevelDiffStep => GetConst(c => c.ExpLevelDiffStep, 5);
        public static int BossKillBonus => GetConst(c => c.ExpBossKillBonus, 20);
        public static int EnemyChipCap => GetConst(c => c.ExpEnemyChipCap, 30);
        public static int BossChipCap => GetConst(c => c.ExpBossChipCap, 80);
        public static int SupportPerStageCap => GetConst(c => c.ExpSupportPerStageCap, 100);
        public static int MasteryPerCombat => GetConst(c => c.MasteryPerCombat, 10);
        public static int MasteryKillBonus => GetConst(c => c.MasteryKillBonus, 10);

        public static int CalculateKillExp(int actorLevel, int targetLevel, bool targetIsBoss)
        {
            int delta = targetLevel - actorLevel;
            int scaled = delta >= 0
                ? Math.Min(80, KillBase + delta * LevelDiffStep)
                : Math.Max(2, KillBase + delta * LevelDiffStep);

            if (targetIsBoss)
            {
                scaled += BossKillBonus;
            }

            return Math.Max(1, Math.Min(100, scaled));
        }

        public static void CalculateCombatGain(
            BattleUnit playerUnit,
            BattleUnit enemyUnit,
            int hpDamageDealt,
            bool enemyDefeated,
            out int expGain,
            out int masteryGain)
        {
            expGain = 0;
            masteryGain = 0;

            if (playerUnit == null || enemyUnit == null || playerUnit.Fac != Faction.Player || enemyUnit.Fac != Faction.Enemy)
            {
                return;
            }

            int killExp = CalculateKillExp(playerUnit.Level, enemyUnit.Level, enemyUnit.IsBoss);

            if (enemyDefeated)
            {
                expGain = killExp;
                masteryGain = Math.Max(0, MasteryPerCombat + MasteryKillBonus);
                return;
            }

            if (hpDamageDealt <= 0)
            {
                return;
            }

            int maxHp = Math.Max(1, enemyUnit.BaseStats.MaxHP);
            int rawChip = Math.Max(1, (killExp * hpDamageDealt) / (maxHp * 2));
            rawChip = Math.Min(100, rawChip);

            int poolCap = enemyUnit.IsBoss ? BossChipCap : EnemyChipCap;
            expGain = enemyUnit.ConsumeEnemyChipExpBudget(rawChip, poolCap);
            if (expGain > 0)
            {
                masteryGain = Math.Max(0, MasteryPerCombat);
            }
        }

        public static void CalculateUnitHealGain(
            BattleUnit caster,
            BattleUnit recipient,
            int actualHealed,
            out int expGain,
            out int masteryGain)
        {
            expGain = 0;
            masteryGain = 0;

            if (caster == null || recipient == null || actualHealed <= 0 || caster.Fac != Faction.Player)
            {
                return;
            }

            int maxHp = Math.Max(1, recipient.BaseStats.MaxHP);
            int raw = Math.Max(4, Math.Min(20, 8 + (actualHealed * 12) / maxHp));
            expGain = caster.ConsumePlayerSupportExpBudget(raw, SupportPerStageCap);
            if (expGain > 0)
            {
                masteryGain = Math.Max(0, MasteryPerCombat);
            }
        }

        private static int GetConst(Func<GlobalConst, int> selector, int fallback)
        {
            if (FE.Core.Config.Config.IsLoaded && FE.Core.Config.Config.GlobalConst != null)
            {
                int val = selector(FE.Core.Config.Config.GlobalConst);
                if (val > 0)
                {
                    return val;
                }
            }

            return fallback;
        }
    }
}
