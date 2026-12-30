using System.Collections.Generic;

namespace FE.Core
{
    public interface IEnemyPhaseCoordinator
    {
        bool TrySelectNextAction(BattleContext context, out EnemyActionPlan plan);
    }

    public sealed class EnemyPhaseCoordinator : IEnemyPhaseCoordinator
    {
        // No planned queue survives this call. A miss, a trap, or a newly freed tile
        // must all affect the very next decision.
        public bool TrySelectNextAction(BattleContext context, out EnemyActionPlan plan)
        {
            plan = default;
            if (context == null || context.Turns.CurrentPhase != BattlePhase.EnemyPhase) return false;
            EnemyAiAggro.Refresh(context);
            var targets = new Dictionary<UnitId, EnemyAttackGroup>();
            var followers = new List<EnemyActionPlanner>();
            EnemyAttackOption bestAttack = null;
            EnemyActionPlan? support = null;
            EnemyActionPlan? fallback = null;

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac != Faction.Enemy || !context.Turns.CanUnitAct(unit)) continue;
                if (!MovementQuery.TryCalculate(unit, context.Map, context.Units, out var range)) continue;
                var actor = new EnemyActionPlanner(context, unit, range);
                if (!context.EnemyAiRules.DynamicActionOrder)
                {
                    plan = actor.Plan;
                    return true;
                }

                if (actor.CanBreach)
                {
                    plan = actor.Plan;
                    return true;
                }

                // A supporting unit cannot offer its action to the group. A unit
                // without a legal attack yet may still attack from a vacated tile.
                if (actor.Plan.ActionType == EnemyActionType.HealAlly || actor.Plan.ActionType == EnemyActionType.UseItem)
                {
                    if (BetterPlan(actor.Plan, support)) support = actor.Plan;
                    continue;
                }
                // Even when clearing a blocker, an objective runner cannot be reassigned
                // to another target or counted as a follow-up from a newly freed tile.
                if (actor.HasSceneObjective)
                {
                    if (BetterPlan(actor.Plan, fallback)) fallback = actor.Plan;
                    continue;
                }
                if (context.EnemyAiRules.CoordinatedLethal) followers.Add(actor);
                if (actor.Plan.ActionType != EnemyActionType.Attack)
                {
                    if (BetterPlan(actor.Plan, fallback)) fallback = actor.Plan;
                    continue;
                }

                foreach (EnemyAttackOption option in actor.Attacks)
                {
                    if (!targets.TryGetValue(option.Target.Id, out var group))
                    {
                        group = new EnemyAttackGroup(option.Target);
                        targets.Add(option.Target.Id, group);
                    }
                    group.Add(option);
                }

                targets[actor.BestAttack.Target.Id].Preferred.Add(actor.BestAttack);
                if (actor.BestAttack.BetterThan(bestAttack)) bestAttack = actor.BestAttack;
            }

            EnemyAttackOption kill = null;
            EnemyAttackOption breaker = null;
            EnemyAttackOption focus = null;
            EnemyAttackOption shared = null;
            foreach (EnemyAttackGroup group in targets.Values)
            {
                EnemyAttackOption groupBreaker = null;
                foreach (EnemyAttackOption option in group.Options)
                {
                    if (option.Plan.CanKill && option.BetterThan(kill)) kill = option;
                    if (option.Breaks && group.HasAnyFollowUp(option) && group.BetterOpener(option, groupBreaker))
                        groupBreaker = option;
                }
                if (groupBreaker != null && groupBreaker.BetterThan(breaker)) breaker = groupBreaker;

                // On every difficulty, avoid blocking allies who independently chose the same target.
                if (group.Preferred.Count > 1)
                {
                    EnemyAttackOption first = null;
                    foreach (EnemyAttackOption option in group.Preferred)
                        if (group.BetterOpener(option, first)) first = option;
                    if (first.BetterThan(shared)) shared = first;
                }
                if (kill != null || !context.EnemyAiRules.CoordinatedLethal) continue;
                EnemyAttackOption opener = group.CoordinatedOpener(context, followers);
                if (opener != null && (focus == null ||
                    (opener.Target.IsCommander != focus.Target.IsCommander
                        ? opener.Target.IsCommander : opener.BetterThan(focus))))
                    focus = opener;
            }

            if (kill != null) plan = kill.Plan;
            // CoordinatedOpener already prefers Break among strikes that preserve lethal damage.
            else if (focus != null && focus.Breaks) plan = focus.Plan;
            else if (focus == null && breaker != null) plan = breaker.Plan;
            else if (support.HasValue) plan = support.Value;
            else if (focus != null) plan = focus.Plan;
            else if (shared != null) plan = shared.Plan;
            else if (bestAttack != null) plan = bestAttack.Plan;
            else if (fallback.HasValue) plan = fallback.Value;
            else return false;
            return true;
        }

        private static bool BetterPlan(EnemyActionPlan candidate, EnemyActionPlan? previous)
        {
            if (!previous.HasValue) return true;
            EnemyActionPlan current = previous.Value;
            if (candidate.ActionType == EnemyActionType.Wait && current.ActionType != EnemyActionType.Wait) return false;
            if (current.ActionType == EnemyActionType.Wait && candidate.ActionType != EnemyActionType.Wait) return true;
            if (candidate.Score != current.Score) return candidate.Score > current.Score;
            return candidate.UnitId.Value < current.UnitId.Value;
        }
    }
}
