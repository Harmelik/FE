namespace FE.Core
{
    public sealed class MoveAndUseItemCommand :
        IBattleCommand,
        IBattleHistoryCommand
    {
        public UnitId UnitId { get; }
        public GridCoord Destination { get; }
        public int ItemSlotIndex { get; }
        public int? EquipWeaponSlotIndex { get; }

        public MoveAndUseItemCommand(
            UnitId unitId,
            GridCoord destination,
            int itemSlotIndex,
            int? equipWeaponSlotIndex = null)
        {
            UnitId = unitId;
            Destination = destination;
            ItemSlotIndex = itemSlotIndex;
            EquipWeaponSlotIndex = equipWeaponSlotIndex;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.UnitAction(
                BattleHistoryActionType.UseItem,
                UnitId,
                targetUnitId: UnitId,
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

            if (!unit.CanUseConsumableSlot(ItemSlotIndex))
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} cannot use inventory slot {ItemSlotIndex}.");
            }

            if (EquipWeaponSlotIndex.HasValue &&
                !unit.CanEquipInventorySlot(EquipWeaponSlotIndex.Value))
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} cannot equip inventory slot {EquipWeaponSlotIndex.Value}.");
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

            if (!unit.TryConsumeItemAt(
                    ItemSlotIndex,
                    out string itemName,
                    out int healAmount,
                    out int remainingUses))
            {
                return BattleCommandResult.Failure(
                    $"Unit {UnitId} failed to consume item at slot {ItemSlotIndex}.");
            }

            unit.MarkActed();
            return BattleCommandResult.Success(
                new UseConsumableResult(
                    UnitId,
                    Destination,
                    itemName,
                    healAmount,
                    remainingUses));
        }
    }
}
