using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public abstract class EnemyMapActionCommand : MapActionCommand
    {
        protected override Faction ActorFaction => Faction.Enemy;

        protected EnemyMapActionCommand(UnitId unitId, GridCoord destination, BattleHistoryActionType type)
            : base(unitId, destination, type) { }

        protected EnemyMapActionCommand(UnitId unitId, IReadOnlyList<GridCoord> path, BattleHistoryActionType type)
            : base(unitId, path, type) { }

        protected bool CanPerform(BattleUnit unit, EnemyAiActionPolicy policy) =>
            unit.AiProfile.ActionPolicy == policy && unit.IsAiAggroActivated &&
            (!unit.AiProfile.IsStationary || unit.CurGrid == Destination);
    }

    public sealed class EnemyStealChestCommand : EnemyMapActionCommand
    {
        public EnemyStealChestCommand(UnitId unitId, GridCoord destination)
            : base(unitId, destination, BattleHistoryActionType.StealChest) { }
        public EnemyStealChestCommand(UnitId unitId, IReadOnlyList<GridCoord> path)
            : base(unitId, path, BattleHistoryActionType.StealChest) { }

        protected override Action Prepare(BattleContext context, BattleUnit unit)
        {
            if (!CanPerform(unit, EnemyAiActionPolicy.LootAndEscape) || unit.StolenChestIds.Count != 0) return null;
            var chest = MapInteractableQuery.Intact(context, StageInteractableKindCfg.Chest)
                .FirstOrDefault(p => p.Grid == Destination);
            if (chest == null) return null;

            return () =>
            {
                chest.Status = MapInteractableStatus.Stolen;
                unit.SetStolenChest(context, chest.Id);
                context.MapEvents.RecordEnemyAction(EnemyMapEventKind.ChestStolen, context.Turns.TurnNumber, unit, chest.Id);
            };
        }
    }

    public sealed class EnemyRazeVillageCommand : EnemyMapActionCommand
    {
        public EnemyRazeVillageCommand(UnitId unitId, GridCoord destination)
            : base(unitId, destination, BattleHistoryActionType.RazeVillage) { }
        public EnemyRazeVillageCommand(UnitId unitId, IReadOnlyList<GridCoord> path)
            : base(unitId, path, BattleHistoryActionType.RazeVillage) { }

        protected override Action Prepare(BattleContext context, BattleUnit unit)
        {
            if (!CanPerform(unit, EnemyAiActionPolicy.RazeVillage)) return null;
            var village = MapInteractableQuery.Intact(context, StageInteractableKindCfg.Village)
                .FirstOrDefault(p => p.Grid == Destination);
            if (village == null) return null;

            return () =>
            {
                context.MapEvents.DestroyInteractable(village.Id);
                context.MapEvents.RecordEnemyAction(EnemyMapEventKind.VillageDestroyed, context.Turns.TurnNumber, unit, village.Id);
            };
        }
    }

    public sealed class EnemyEscapeCommand : EnemyMapActionCommand
    {
        public EnemyEscapeCommand(UnitId unitId, GridCoord destination)
            : base(unitId, destination, BattleHistoryActionType.EnemyEscape) { }
        public EnemyEscapeCommand(UnitId unitId, IReadOnlyList<GridCoord> path)
            : base(unitId, path, BattleHistoryActionType.EnemyEscape) { }

        protected override Action Prepare(BattleContext context, BattleUnit unit)
        {
            if (!CanPerform(unit, EnemyAiActionPolicy.LootAndEscape) || !context.EnemyEscapeGrids.Contains(Destination))
                return null;
            var chest = unit.StolenChestId is int id ? context.MapEvents.GetInteractable(id) : null;
            if (chest == null && MapInteractableQuery.Intact(context, StageInteractableKindCfg.Chest).Any()) return null;
            return () =>
            {
                if (chest != null) chest.Status = MapInteractableStatus.Lost;
                unit.SetStolenChest(context, null);
                unit.IsEscaped = true;
                context.Units.RemoveFromBoard(unit);
                context.MapEvents.RecordEnemyAction(EnemyMapEventKind.Escaped, context.Turns.TurnNumber, unit, chest?.Id);
            };
        }
    }
}
