using System;
using System.Linq;
using System.Collections.Generic;

namespace FE.Core
{
    public readonly struct MovementTrapTriggerResult
    {
        public UnitId UnitId { get; }
        public GridCoord TrapGrid { get; }
        public int RootTurns { get; }
        public int DotPercentPerTurn { get; }
        public bool Interrupted { get; }

        public MovementTrapTriggerResult(
            UnitId unitId,
            GridCoord trapGrid,
            int rootTurns,
            int dotPercentPerTurn,
            bool interrupted)
        {
            UnitId = unitId;
            TrapGrid = trapGrid;
            RootTurns = rootTurns;
            DotPercentPerTurn = dotPercentPerTurn;
            Interrupted = interrupted;
        }
    }

    /// <summary>
    /// Moves a unit step-by-step along its shortest path, interrupting immediately if an enemy trap is triggered.
    /// </summary>
    public static class MovementPathResolver
    {
        public static bool TryMoveAlongPathWithTraps(
            BattleContext context,
            BattleUnit unit,
            MovementRange range,
            GridCoord destination,
            out GridCoord finalGrid,
            out MovementTrapTriggerResult? trapTrigger)
        {
            finalGrid = unit != null ? unit.CurGrid : default;
            trapTrigger = null;

            if (context == null || unit == null || range == null || !unit.IsOnBoard)
            {
                return false;
            }

            if (unit.CurGrid == destination)
            {
                finalGrid = destination;
                return true;
            }

            if (!range.TryGetPath(destination, out IReadOnlyList<GridCoord> path) ||
                path == null ||
                path.Count == 0)
            {
                return false;
            }

            return TryFollowPath(context, unit, path, out finalGrid, out trapTrigger);
        }

        internal static bool TryFollowPath(BattleContext context, BattleUnit unit, IReadOnlyList<GridCoord> path,
            out GridCoord finalGrid, out MovementTrapTriggerResult? trapTrigger)
        {
            finalGrid = unit.CurGrid;
            trapTrigger = null;
            GridCoord destination = path[path.Count - 1];
            for (int i = 1; i < path.Count; i++)
            {
                GridCoord step = path[i];
                if (unit.Fac == Faction.Enemy && context.Objective is DefendBattleObjective defense &&
                    defense.DefendGrids.Contains(step))
                {
                    context.MapEvents.BreachedGrid = step;
                    finalGrid = context.Units.MoveUnit(unit, step, context.Map) ?? unit.CurGrid;
                    return true;
                }
                if (context.Map.TryGetOverlay(step, out TileOverlayInstance overlay) &&
                    overlay.Type == TileOverlayType.Trap &&
                    overlay.OwnerFaction != unit.Fac &&
                    !context.Units.IsOccupied(step))
                {
                    GridCoord? trappedPos = context.Units.MoveUnit(unit, step, context.Map);
                    if (!trappedPos.HasValue)
                    {
                        return false;
                    }

                    context.Map.RemoveOverlay(step);

                    int rootTurns = overlay.Power > 0 ? overlay.Power : 2;
                    int dotPercent = overlay.SecondaryPower > 0 ? overlay.SecondaryPower : 20;

                    unit.AddStatus(new UnitStatusInstance(
                        UnitStatusType.Rooted,
                        value: 1,
                        remainingTurns: rootTurns,
                        scope: StatusScope.MultiTurn,
                        stackMode: StatusStackMode.RefreshDuration,
                        sourceId: "trap_root"));

                    unit.AddStatus(new UnitStatusInstance(
                        UnitStatusType.PercentMaxHpDot,
                        value: dotPercent,
                        remainingTurns: rootTurns,
                        scope: StatusScope.MultiTurn,
                        stackMode: StatusStackMode.RefreshDuration,
                        sourceId: "trap_bleed"));

                    finalGrid = trappedPos.Value;
                    trapTrigger = new MovementTrapTriggerResult(
                        unit.Id,
                        step,
                        rootTurns,
                        dotPercent,
                        interrupted: true);
                    return true;
                }
            }

            if (destination == unit.CurGrid) return true;
            GridCoord? movedPosition = context.Units.MoveUnit(unit, destination, context.Map);
            if (!movedPosition.HasValue)
            {
                return false;
            }

            finalGrid = movedPosition.Value;
            return true;
        }
    }
}
