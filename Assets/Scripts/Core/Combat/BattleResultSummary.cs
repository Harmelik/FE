using System;

namespace FE.Core
{
    public readonly struct BattleResultSummary
    {
        public BattleOutcomeResult Outcome { get; }
        public int TurnNumber { get; }
        public int DefeatedEnemies { get; }
        public int TotalEnemies { get; }
        public int SurvivingPlayers { get; }
        public int TotalPlayers { get; }
        public int RewindCount { get; }

        public BattleResultSummary(
            BattleOutcomeResult outcome,
            int turnNumber,
            int defeatedEnemies,
            int totalEnemies,
            int survivingPlayers,
            int totalPlayers,
            int rewindCount)
        {
            if (!outcome.IsBattleEnded)
            {
                throw new ArgumentException(
                    "Result summary requires a finished battle.",
                    nameof(outcome));
            }

            if (turnNumber < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            if (defeatedEnemies < 0 ||
                totalEnemies < defeatedEnemies ||
                survivingPlayers < 0 ||
                totalPlayers < survivingPlayers ||
                rewindCount < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(defeatedEnemies));
            }

            Outcome = outcome;
            TurnNumber = turnNumber;
            DefeatedEnemies = defeatedEnemies;
            TotalEnemies = totalEnemies;
            SurvivingPlayers = survivingPlayers;
            TotalPlayers = totalPlayers;
            RewindCount = rewindCount;
        }
    }

    public static class BattleResultSummaryQuery
    {
        public static BattleResultSummary Create(
            BattleContext context,
            int rewindCount)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (!context.Turns.CurrentOutcome.IsBattleEnded)
            {
                throw new InvalidOperationException(
                    "Battle result is not finalized.");
            }

            int defeatedEnemies = 0;
            int totalEnemies = 0;
            int survivingPlayers = 0;
            int totalPlayers = 0;

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac == Faction.Enemy)
                {
                    totalEnemies++;
                    if (unit.IsDead)
                    {
                        defeatedEnemies++;
                    }
                }
                else if (unit.Fac == Faction.Player)
                {
                    totalPlayers++;
                    if (!unit.IsDead)
                    {
                        survivingPlayers++;
                    }
                }
            }

            return new BattleResultSummary(
                context.Turns.CurrentOutcome,
                context.TurnCount,
                defeatedEnemies,
                totalEnemies,
                survivingPlayers,
                totalPlayers,
                Math.Max(context.RewindCount, rewindCount));
        }
    }
}
