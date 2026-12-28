namespace FE.Core
{
    // Compatibility entry point for callers planning a single actor.
    public sealed class AggressiveEnemyActionProvider : IEnemyActionProvider
    {
        public bool TryPlan(BattleContext context, BattleUnit enemy, out EnemyActionPlan plan)
        {
            plan = default;
            if (context == null || enemy == null || enemy.Fac != Faction.Enemy ||
                !context.Turns.CanUnitAct(enemy) ||
                !MovementQuery.TryCalculate(enemy, context.Map, context.Units, out MovementRange range))
                return false;

            EnemyAiAggro.Refresh(context);
            plan = new EnemyActionPlanner(context, enemy, range).Plan;
            return true;
        }
    }
}
