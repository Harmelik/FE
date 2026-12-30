using System;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public enum BonusObjectiveStatus { InProgress, Achieved, Failed }

    public readonly struct BonusObjectiveResult
    {
        public BonusObjectiveStatus Status { get; }
        public int Completed { get; }
        public int Required { get; }
        public string Description { get; }

        internal BonusObjectiveResult(BonusObjectiveStatus status, int completed, int required, string description)
        {
            Status = status;
            Completed = completed;
            Required = required;
            Description = description;
        }
    }

    public static class BonusObjectiveEvaluator
    {
        public static BonusObjectiveResult Evaluate(BattleContext context, StageConfig stage, int rewindCount) =>
            Evaluate(context, stage, rewindCount, context.Turns.CurrentOutcome.OutcomeType);

        internal static BonusObjectiveResult Evaluate(BattleContext context, StageConfig stage, int rewindCount,
            BattleOutcomeType outcome)
        {
            bool victory = outcome == BattleOutcomeType.PlayerVictory;
            bool defeat = outcome == BattleOutcomeType.PlayerDefeat;
            var units = context.Units.AllUnits;
            var kind = stage.BonusObjectiveType;
            int turn = context.TurnCount;
            rewindCount = Math.Max(context.RewindCount, rewindCount);

            BonusObjectiveResult Result(int current, int required, string text, bool achieved, bool failed = false)
            {
                var status = defeat || failed ? BonusObjectiveStatus.Failed
                    : achieved ? BonusObjectiveStatus.Achieved
                    : victory ? BonusObjectiveStatus.Failed : BonusObjectiveStatus.InProgress;
                return new BonusObjectiveResult(status, current, required,
                    string.IsNullOrWhiteSpace(stage.BonusObjectiveDesc) ? text : stage.BonusObjectiveDesc);
            }

            switch (kind)
            {
                case StageBonusObjectiveTypeCfg.NoAlliedRetreat:
                    var allies = units.Where(u => u.Fac == Faction.Player).ToList();
                    int safe = allies.Count(u => !u.IsDead && !u.WasAbandonedOnEscape);
                    return Result(safe, allies.Count, "全员无撤退过关", victory, safe < allies.Count);
                case StageBonusObjectiveTypeCfg.ClearWithinTurns:
                    int limit = stage.BonusObjectiveParam;
                    return Result(turn, limit, $"{limit}回合内通关", victory, turn > limit);
                case StageBonusObjectiveTypeCfg.AllVillagesSaved:
                case StageBonusObjectiveTypeCfg.AllChestsOpened:
                    bool villages = kind == StageBonusObjectiveTypeCfg.AllVillagesSaved;
                    var target = villages ? StageInteractableKindCfg.Village : StageInteractableKindCfg.Chest;
                    var points = context.MapEvents.Interactables.Where(p => p.Config.Kind == target).ToList();
                    int claimed = points.Count(p => p.Status == MapInteractableStatus.Claimed);
                    bool lost = points.Any(p => p.Status == MapInteractableStatus.Destroyed ||
                                                p.Status == MapInteractableStatus.Lost);
                    if (!villages && !lost && !victory && !defeat &&
                        points.Any(p => p.Status == MapInteractableStatus.Stolen))
                        return new BonusObjectiveResult(BonusObjectiveStatus.InProgress, claimed, points.Count,
                            "仍有宝箱在盗贼身上，击杀可追回");
                    return Result(claimed, points.Count, villages ? "访问全部村庄" : "开启全部宝箱",
                        claimed > 0 && claimed == points.Count, lost);
                case StageBonusObjectiveTypeCfg.DefeatBoss:
                case StageBonusObjectiveTypeCfg.DefeatAllEnemies:
                    bool boss = kind == StageBonusObjectiveTypeCfg.DefeatBoss;
                    var enemies = units.Where(u => u.Fac == Faction.Enemy && (!boss || u.IsBoss)).ToList();
                    int killed = enemies.Count(u => u.IsDead);
                    return Result(killed, enemies.Count, boss ? "击败敌军首领" : "全灭敌军",
                        killed > 0 && killed == enemies.Count && (boss || !BattleReinforcementService.HasPendingWaves(context)));
                case StageBonusObjectiveTypeCfg.NoRewind:
                    return Result(rewindCount, 0, "不使用回溯过关", victory, rewindCount > 0);
                default:
                    return new BonusObjectiveResult(BonusObjectiveStatus.InProgress, 0, 0, string.Empty);
            }
        }
    }
}
