using System;

namespace FE.Core
{
    public enum BattleObjectiveKind
    {
        Rout,
        DefeatBoss
    }

    public readonly struct BattleObjectiveProgress
    {
        public int Completed { get; }
        public int Required { get; }
        public bool IsSatisfied =>
            Required > 0 &&
            Completed >= Required;

        public BattleObjectiveProgress(
            int completed,
            int required)
        {
            if (completed < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(completed));
            }

            if (required < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(required));
            }

            Completed = completed;
            Required = required;
        }
    }

    public interface IBattleObjective
    {
        BattleObjectiveKind Kind { get; }
        BattleObjectiveProgress GetProgress(
            BattleContext context);
    }

    public sealed class RoutBattleObjective :
        IBattleObjective
    {
        public BattleObjectiveKind Kind =>
            BattleObjectiveKind.Rout;

        public BattleObjectiveProgress GetProgress(
            BattleContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            int completed = 0;
            int required = 0;

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac != Faction.Enemy)
                {
                    continue;
                }

                required++;
                if (unit.IsDead)
                {
                    completed++;
                }
            }

            return new BattleObjectiveProgress(
                completed,
                required);
        }
    }

    public sealed class DefeatBossBattleObjective :
        IBattleObjective
    {
        public BattleObjectiveKind Kind =>
            BattleObjectiveKind.DefeatBoss;

        public BattleObjectiveProgress GetProgress(
            BattleContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            int completed = 0;
            int required = 0;

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac != Faction.Enemy ||
                    !unit.IsBoss)
                {
                    continue;
                }

                required++;
                if (unit.IsDead)
                {
                    completed++;
                }
            }

            return new BattleObjectiveProgress(
                completed,
                required);
        }
    }
}
