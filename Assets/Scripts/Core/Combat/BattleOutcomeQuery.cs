namespace FE.Core
{
    public static class BattleOutcomeQuery
    {
        public static bool TryEvaluate(
            BattleContext context,
            out BattleOutcomeResult result)
        {
            result = default;

            if (context == null)
            {
                return false;
            }

            if (context.Objective is DefendBattleObjective defense && defense.IsBreached(context))
            {
                result = new BattleOutcomeResult(BattleOutcomeType.PlayerDefeat, BattleOutcomeReason.DefensePointBreached);
                return true;
            }

            // Escaped allies remain alive, including an early departing commander.
            int playersAlive = 0;
            int enemiesAlive = 0;
            bool commanderDefeated = false;

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.IsDead)
                {
                    if (unit.Fac == Faction.Player && unit.IsCommander)
                    {
                        commanderDefeated = true;
                    }

                    continue;
                }

                if (unit.Fac == Faction.Player)
                {
                    playersAlive++;
                }
                else if (unit.Fac == Faction.Enemy)
                {
                    enemiesAlive++;
                }
            }

            if (commanderDefeated)
            {
                result = new BattleOutcomeResult(
                    BattleOutcomeType.PlayerDefeat,
                    BattleOutcomeReason.CommanderDefeated);
                return true;
            }

            if (playersAlive == 0 && enemiesAlive == 0)
            {
                result = new BattleOutcomeResult(
                    BattleOutcomeType.PlayerDefeat,
                    BattleOutcomeReason.BothSidesDefeated);
                return true;
            }

            if (playersAlive == 0)
            {
                result = new BattleOutcomeResult(
                    BattleOutcomeType.PlayerDefeat,
                    BattleOutcomeReason.AllPlayersDefeated);
                return true;
            }

            BattleObjectiveProgress progress =
                context.Objective.GetProgress(context);
            if (!progress.IsSatisfied)
            {
                if (context.Objective.Kind != BattleObjectiveKind.Defend &&
                    context.TurnLimit > 0 && context.Turns.TurnNumber > context.TurnLimit)
                {
                    result = new BattleOutcomeResult(BattleOutcomeType.PlayerDefeat, BattleOutcomeReason.TurnLimitExceeded);
                    return true;
                }
                return false;
            }

            BattleOutcomeReason reason =
                context.Objective.Kind switch
                {
                    BattleObjectiveKind.Seize => BattleOutcomeReason.Seized,
                    BattleObjectiveKind.Defend => BattleOutcomeReason.DefenseHeld,
                    BattleObjectiveKind.Escape => BattleOutcomeReason.Escaped,
                    BattleObjectiveKind.Rout =>
                        BattleOutcomeReason.AllEnemiesDefeated,
                    BattleObjectiveKind.DefeatBoss =>
                        BattleOutcomeReason.BossDefeated,
                    _ => throw new System.InvalidOperationException(
                        $"Unsupported objective: {context.Objective.Kind}.")
                };

            result = new BattleOutcomeResult(
                BattleOutcomeType.PlayerVictory,
                reason);
            return true;
        }
    }
}
