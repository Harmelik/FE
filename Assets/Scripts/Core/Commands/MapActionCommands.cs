using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public abstract class MapActionCommand : IBattleCommand, IBattleHistoryCommand
    {
        private readonly IReadOnlyList<GridCoord> path;
        private readonly BattleHistoryActionType type;
        protected virtual Faction ActorFaction => Faction.Player;
        public UnitId UnitId { get; }
        public GridCoord Destination { get; }

        protected MapActionCommand(UnitId unitId, IReadOnlyList<GridCoord> path, BattleHistoryActionType type)
        {
            UnitId = unitId;
            this.path = path?.ToArray() ?? Array.Empty<GridCoord>();
            Destination = this.path.LastOrDefault();
            this.type = type;
        }

        protected MapActionCommand(UnitId unitId, GridCoord destination, BattleHistoryActionType type)
        {
            UnitId = unitId;
            Destination = destination;
            this.type = type;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor() =>
            BattleCommandHistoryDescriptor.UnitAction(type, UnitId, destination: Destination);

        public BattleCommandResult Execute(BattleContext context)
        {
            var unit = context?.Units.GetUnitById(UnitId);
            if (unit == null || unit.Fac != ActorFaction || !context.Turns.CanUnitAct(unit))
                return BattleCommandResult.Failure("该单位无法行动。");

            IReadOnlyList<GridCoord> route = path;
            if (route == null)
            {
                if (!MovementQuery.TryCalculate(unit, context.Map, context.Units, out var range) ||
                    !range.TryGetPath(Destination, out route))
                    return BattleCommandResult.Failure("目标格不可达。");
            }
            else if (!IsValidPath(context, unit))
                return BattleCommandResult.Failure("移动路径无效。");

            // Validate the interaction and any overflow choice before committing the first step.
            Action commit = Prepare(context, unit);
            if (commit == null) return BattleCommandResult.Failure("目标或背包选择无效。");
            if (!MovementPathResolver.TryFollowPath(context, unit, route, out var finalGrid, out var trap))
                return BattleCommandResult.Failure("移动失败。");
            unit.MarkActed();
            if (trap.HasValue) return BattleCommandResult.Success(trap.Value);
            if (finalGrid != Destination || !unit.IsOnBoard || context.MapEvents.BreachedGrid.HasValue)
                return BattleCommandResult.Success();
            commit();
            return BattleCommandResult.Success();
        }

        private bool IsValidPath(BattleContext context, BattleUnit unit)
        {
            if (path.Count == 0 || path[0] != unit.CurGrid) return false;
            int remaining = unit.Movement;
            for (int i = 1; i < path.Count; i++)
            {
                var p = path[i];
                var prev = path[i - 1];
                if (!context.Map.IsInside(p) || Math.Abs(p.x - prev.x) + Math.Abs(p.y - prev.y) != 1 ||
                    !MovementQuery.TryGetStep(unit, context.Map, context.Units, p, null, out int cost, out bool stop) ||
                    (i == path.Count - 1 && !stop) || cost > remaining) return false;
                remaining -= cost;
            }
            return true;
        }

        protected abstract Action Prepare(BattleContext context, BattleUnit unit);
    }

    public sealed class MoveAndSeizeCommand : MapActionCommand
    {
        public MoveAndSeizeCommand(UnitId unitId, IReadOnlyList<GridCoord> path)
            : base(unitId, path, BattleHistoryActionType.Seize) { }
        public MoveAndSeizeCommand(UnitId unitId, GridCoord destination)
            : base(unitId, destination, BattleHistoryActionType.Seize) { }

        protected override Action Prepare(BattleContext context, BattleUnit unit)
        {
            if (!unit.IsCommander || !(context.Objective is SeizeBattleObjective objective) ||
                !objective.SeizeGrids.Contains(Destination)) return null;
            return () => context.MapEvents.SeizedGrid = Destination;
        }
    }

    public sealed class MoveAndEscapeCommand : MapActionCommand
    {
        public MoveAndEscapeCommand(UnitId unitId, IReadOnlyList<GridCoord> path)
            : base(unitId, path, BattleHistoryActionType.Escape) { }
        public MoveAndEscapeCommand(UnitId unitId, GridCoord destination)
            : base(unitId, destination, BattleHistoryActionType.Escape) { }

        protected override Action Prepare(BattleContext context, BattleUnit unit)
        {
            if (!(context.Objective is EscapeBattleObjective objective) ||
                objective.Mode == StageEscapeModeCfg.None || !objective.EscapeGrids.Contains(Destination)) return null;
            return () =>
            {
                unit.IsEscaped = true;
                context.Units.RemoveFromBoard(unit);
                if (unit.IsCommander && objective.Mode == StageEscapeModeCfg.CommanderLastLeaveTrauma)
                    foreach (var ally in BattleEscapeQuery.GetUnescapedAlliesOnCommanderEscape(context))
                        ally.WasAbandonedOnEscape = true;
            };
        }
    }

    public sealed class MoveAndInteractCommand : MapActionCommand
    {
        public int InteractableId { get; }
        public int? OverflowSendIndex { get; }

        public MoveAndInteractCommand(UnitId unitId, IReadOnlyList<GridCoord> path, int interactableId,
            int? overflowSendIndex = null) : base(unitId, path, BattleHistoryActionType.Interact)
        {
            InteractableId = interactableId;
            OverflowSendIndex = overflowSendIndex;
        }

        public MoveAndInteractCommand(UnitId unitId, GridCoord destination, int interactableId,
            int? overflowSendIndex = null) : base(unitId, destination, BattleHistoryActionType.Interact)
        {
            InteractableId = interactableId;
            OverflowSendIndex = overflowSendIndex;
        }

        protected override Action Prepare(BattleContext context, BattleUnit unit)
        {
            var point = context.MapEvents.GetInteractable(InteractableId);
            if (point == null || point.Grid != Destination) return null;
            return MapInteractableQuery.PrepareClaim(context, unit, point, OverflowSendIndex);
        }
    }
}
