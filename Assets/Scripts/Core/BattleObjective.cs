using System;
using System.Linq;
using System.Collections.Generic;
using FE.Core.Config;

namespace FE.Core
{
    public enum BattleObjectiveKind
    {
        Rout,
        DefeatBoss,
        Seize,
        Defend,
        Escape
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
                if (!unit.IsOnBoard)
                {
                    completed++;
                }
            }

            return new BattleObjectiveProgress(
                completed,
                required + BattleReinforcementService.CountPendingSpawns(context));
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

    public sealed class SeizeBattleObjective : IBattleObjective
    {
        public BattleObjectiveKind Kind => BattleObjectiveKind.Seize;
        public IReadOnlyList<GridCoord> SeizeGrids { get; }
        public SeizeBattleObjective(IEnumerable<GridCoord> grids) => SeizeGrids = grids.ToArray();
        public BattleObjectiveProgress GetProgress(BattleContext context) =>
            new BattleObjectiveProgress(context.MapEvents.SeizedGrid.HasValue ? 1 : 0, 1);
    }

    public sealed class DefendBattleObjective : IBattleObjective
    {
        public BattleObjectiveKind Kind => BattleObjectiveKind.Defend;
        public int RequiredTurns { get; }
        public IReadOnlyList<GridCoord> DefendGrids { get; }

        public DefendBattleObjective(int requiredTurns, IEnumerable<GridCoord> defendGrids = null)
        {
            if (requiredTurns <= 0) throw new ArgumentOutOfRangeException(nameof(requiredTurns));
            RequiredTurns = requiredTurns;
            DefendGrids = defendGrids?.ToArray() ?? Array.Empty<GridCoord>();
        }

        public bool IsBreached(BattleContext context) => context.MapEvents.BreachedGrid.HasValue ||
            context.Units.AllUnits.Any(u => u.Fac == Faction.Enemy && u.IsOnBoard && DefendGrids.Contains(u.CurGrid));

        public BattleObjectiveProgress GetProgress(BattleContext context)
        {
            bool cleared = !context.Units.AllUnits.Any(u => u.Fac == Faction.Enemy && u.IsOnBoard) &&
                           !BattleReinforcementService.HasPendingWaves(context);
            int held = cleared ? RequiredTurns : Math.Min(context.Turns.TurnNumber - 1, RequiredTurns);
            return new BattleObjectiveProgress(held, RequiredTurns);
        }
    }

    public sealed class EscapeBattleObjective : IBattleObjective
    {
        public BattleObjectiveKind Kind => BattleObjectiveKind.Escape;
        public StageEscapeModeCfg Mode { get; }
        public IReadOnlyList<GridCoord> EscapeGrids { get; }

        public EscapeBattleObjective(StageEscapeModeCfg mode, IEnumerable<GridCoord> grids)
        {
            Mode = mode;
            EscapeGrids = grids.ToArray();
        }

        public BattleObjectiveProgress GetProgress(BattleContext context)
        {
            var allies = context.Units.AllUnits.Where(u => u.Fac == Faction.Player && !u.IsDead);
            if (Mode == StageEscapeModeCfg.CommanderLastLeaveTrauma)
                return new BattleObjectiveProgress(allies.Any(u => u.IsCommander && u.IsEscaped) ? 1 : 0, 1);
            return new BattleObjectiveProgress(
                Mode == StageEscapeModeCfg.AllUnitsAnyOrder ? allies.Count(u => u.IsEscaped) : 0, allies.Count());
        }
    }

    public static class BattleEscapeQuery
    {
        public static IReadOnlyList<BattleUnit> GetUnescapedAlliesOnCommanderEscape(BattleContext context) =>
            context.Units.AllUnits.Where(u => u.Fac == Faction.Player && u.IsOnBoard && !u.IsCommander).ToArray();
    }
}
