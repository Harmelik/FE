namespace FE.Core
{
    public sealed class MoveAndWaitCommand :
        IBattleCommand,
        IBattleHistoryCommand
    {
        public UnitId UnitId { get; }
        public GridCoord Destination { get; }
        public int? EquipWeaponSlotIndex { get; }

        public MoveAndWaitCommand(
            UnitId unitId,
            GridCoord destination,
            int? equipWeaponSlotIndex = null)
        {
            UnitId = unitId;
            Destination = destination;
            EquipWeaponSlotIndex = equipWeaponSlotIndex;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.UnitAction(
                BattleHistoryActionType.Wait,
                UnitId,
                destination: Destination);
        }

        public BattleCommandResult Execute(BattleContext context)
        {
            if (context == null)
            {
                return BattleCommandResult.Failure(
                    "Battle context is null.");
            }

            BattleUnit unit = context.Units.GetUnitById(UnitId);

            if (unit == null)
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} does not exist.");
            }

            if (!unit.IsOnBoard)
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} is not on the board.");
            }

            if (unit.HasActed)
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} has already acted.");
            }

            if (!context.Turns.CanFactionAct(unit.Fac))
            {
                return BattleCommandResult.Failure(
                    $"Faction {unit.Fac} cannot act during " +
                    $"{context.Turns.CurrentPhase}.");
            }

            if (!MovementQuery.TryCalculate(
                    unit,
                    context.Map,
                    context.Units,
                    out MovementRange range))
            {
                return BattleCommandResult.Failure(
                    $"Could not calculate movement for unit {UnitId}.");
            }

            if (!range.CanStopAt(Destination))
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} cannot stop at {Destination}.");
            }

            if (EquipWeaponSlotIndex.HasValue &&
                !unit.CanEquipInventorySlot(EquipWeaponSlotIndex.Value))
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} cannot equip inventory slot {EquipWeaponSlotIndex.Value}.");
            }

            if (unit.CurGrid != Destination)
            {
                if (!MovementPathResolver.TryMoveAlongPathWithTraps(
                        context,
                        unit,
                        range,
                        Destination,
                        out _,
                        out MovementTrapTriggerResult? trapTrigger))
                {
                    return BattleCommandResult.Failure(
                        $"Unit {UnitId} failed to move to {Destination}.");
                }

                if (context.MapEvents.BreachedGrid.HasValue)
                {
                    unit.MarkActed();
                    return BattleCommandResult.Success();
                }

                if (trapTrigger.HasValue)
                {
                    unit.MarkActed();
                    return BattleCommandResult.Success(trapTrigger.Value);
                }
            }

            if (EquipWeaponSlotIndex.HasValue)
            {
                unit.TryEquipWeaponAt(EquipWeaponSlotIndex.Value);
            }

            unit.MarkActed();
            return BattleCommandResult.Success();
        }
    }
}
