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
            out MovementTrapTriggerResult? trapTrigger,
            bool attackAtDestination = false)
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

            return TryFollowPath(context, unit, path, out finalGrid, out trapTrigger, attackAtDestination);
        }

        public static int GetStopIndex(BattleContext context, BattleUnit unit, IReadOnlyList<GridCoord> path)
        {
            for (int i = 1; i < path.Count; i++)
            {
                if (IsDefensePoint(context, unit, path[i]) || IsTrap(context, unit, path[i], out _))
                    return i;
            }
            return path.Count - 1;
        }

        private static bool IsDefensePoint(BattleContext context, BattleUnit unit, GridCoord grid) =>
            unit.Fac == Faction.Enemy && context.Objective is DefendBattleObjective defense &&
            defense.DefendGrids.Contains(grid);

        private static bool IsTrap(BattleContext context, BattleUnit unit, GridCoord grid, out TileOverlayInstance overlay) =>
            context.Map.TryGetOverlay(grid, out overlay) && overlay.Type == TileOverlayType.Trap &&
            overlay.OwnerFaction != unit.Fac && !context.Units.IsOccupied(grid);

        private static void TriggerCrossedZones(BattleContext context, BattleUnit unit,
            IReadOnlyList<GridCoord> path, int stop)
        {
            if (unit.Fac != Faction.Player) return;
            // The command processor also handles stationary actions at the landing tile.
            for (int i = 1; i < stop; i++)
                BattleReinforcementService.OnPlayerLanding(context, path[i]);
        }

        internal static bool TryFollowPath(BattleContext context, BattleUnit unit, IReadOnlyList<GridCoord> path,
            out GridCoord finalGrid, out MovementTrapTriggerResult? trapTrigger, bool attackAtDestination = false)
        {
            finalGrid = unit.CurGrid;
            trapTrigger = null;
            if (unit.HasCommittedMovement && path.Count > 1) return false;
            int stop = GetStopIndex(context, unit, path);
            GridCoord step = path[stop];
            bool trapped = IsTrap(context, unit, step, out var overlay);
            if (step != unit.CurGrid)
            {
                var position = context.Units.MoveUnit(unit, step, context.Map);
                if (!position.HasValue) return false;
                finalGrid = position.Value;
            }
            TriggerCrossedZones(context, unit, path, stop);

            // A strike from the line is resolved first. IsBreached then checks living occupants.
            if (!trapped && IsDefensePoint(context, unit, step) && (!attackAtDestination || stop < path.Count - 1))
                context.MapEvents.BreachedGrid = step;

            if (trapped)
            {
                context.Map.RemoveOverlay(step);
                int rootTurns = overlay.Power > 0 ? overlay.Power : 2;
                int dotPercent = overlay.SecondaryPower > 0 ? overlay.SecondaryPower : 20;
                // Player snares deal one immediate bleed tick before applying their timed effects.
                int bleedTurns = rootTurns;
                if (unit.Fac == Faction.Enemy && overlay.OwnerFaction == Faction.Player)
                {
                    unit.ApplyDamage(unit.PercentMaxHpDamage(dotPercent));
                    bleedTurns--;
                    if (unit.IsDead) context.Units.RemoveFromBoard(unit);
                }
                if (!unit.IsDead)
                {
                    unit.AddStatus(new UnitStatusInstance(UnitStatusType.Rooted, value: 1,
                        remainingTurns: rootTurns, scope: StatusScope.MultiTurn,
                        stackMode: StatusStackMode.RefreshDuration, sourceId: "trap_root"));
                    if (bleedTurns > 0)
                        unit.AddStatus(new UnitStatusInstance(UnitStatusType.PercentMaxHpDot, value: dotPercent,
                            remainingTurns: bleedTurns, scope: StatusScope.MultiTurn,
                            stackMode: StatusStackMode.RefreshDuration, sourceId: "trap_bleed"));
                }
                trapTrigger = new MovementTrapTriggerResult(unit.Id, step, rootTurns, dotPercent, interrupted: true);
            }
            return true;
        }
    }
}
