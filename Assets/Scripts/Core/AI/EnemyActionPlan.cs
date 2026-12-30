using System;

namespace FE.Core
{
    public enum EnemyActionType
    {
        Attack,
        Move,
        Wait,
        UseItem,
        HealAlly,
        StealChest,
        RazeVillage,
        Escape
    }

    public readonly struct EnemyActionPlan
    {
        public EnemyActionType ActionType { get; }
        public UnitId UnitId { get; }
        public GridCoord Destination { get; }
        public UnitId? TargetUnitId { get; }
        public int Score { get; }
        public int ExpectedDamage { get; }
        public bool CanKill { get; }
        public int ExpectedCounterDamage { get; }
        public int? EquipWeaponSlotIndex { get; }
        public int ItemSlotIndex { get; }

        private EnemyActionPlan(
            EnemyActionType actionType,
            UnitId unitId,
            GridCoord destination,
            UnitId? targetUnitId,
            int score,
            int expectedDamage,
            bool canKill,
            int expectedCounterDamage,
            int? equipWeaponSlotIndex = null,
            int itemSlotIndex = -1)
        {
            ActionType = actionType;
            UnitId = unitId;
            Destination = destination;
            TargetUnitId = targetUnitId;
            Score = score;
            ExpectedDamage = expectedDamage;
            CanKill = canKill;
            ExpectedCounterDamage = expectedCounterDamage;
            EquipWeaponSlotIndex = equipWeaponSlotIndex;
            ItemSlotIndex = itemSlotIndex;
        }

        public static EnemyActionPlan Attack(
            UnitId unitId,
            GridCoord destination,
            UnitId? targetUnitId,
            int score,
            int expectedDamage,
            bool canKill,
            int expectedCounterDamage,
            int? equipWeaponSlotIndex = null)
        {
            if (!targetUnitId.HasValue)
            {
                throw new ArgumentException(
                    "Attack plan requires a target.",
                    nameof(targetUnitId));
            }
            return new EnemyActionPlan(EnemyActionType.Attack, unitId, destination, targetUnitId, score, expectedDamage, canKill, expectedCounterDamage, equipWeaponSlotIndex);
        }

        public static EnemyActionPlan UseItem(UnitId unitId, GridCoord destination, int itemSlotIndex, int score = 0)
        {
            if (itemSlotIndex < 0) throw new ArgumentOutOfRangeException(nameof(itemSlotIndex));
            return new EnemyActionPlan(EnemyActionType.UseItem, unitId, destination, null, score,
                0, false, 0, itemSlotIndex: itemSlotIndex);
        }

        public static EnemyActionPlan HealAlly(UnitId unitId, GridCoord destination, UnitId targetUnitId, int score = 0)
        {
            return new EnemyActionPlan(EnemyActionType.HealAlly, unitId, destination, targetUnitId, score, 0, false, 0);
        }

        internal static EnemyActionPlan MapAction(EnemyActionType type, UnitId unitId, GridCoord destination) =>
            new EnemyActionPlan(type, unitId, destination, null, 0, 0, false, 0);

        public IBattleCommand CreateCommand() => ActionType switch
        {
            EnemyActionType.Attack => new MoveAndAttackCommand(UnitId, TargetUnitId.Value, Destination, EquipWeaponSlotIndex),
            EnemyActionType.UseItem => new MoveAndUseItemCommand(UnitId, Destination, ItemSlotIndex),
            EnemyActionType.HealAlly => new MoveAndHealAllyCommand(UnitId, TargetUnitId.Value, Destination),
            EnemyActionType.StealChest => new EnemyStealChestCommand(UnitId, Destination),
            EnemyActionType.RazeVillage => new EnemyRazeVillageCommand(UnitId, Destination),
            EnemyActionType.Escape => new EnemyEscapeCommand(UnitId, Destination),
            EnemyActionType.Move or EnemyActionType.Wait => new MoveAndWaitCommand(UnitId, Destination),
            _ => throw new InvalidOperationException("Unknown enemy action.")
        };

        public static EnemyActionPlan Move(
            UnitId unitId,
            GridCoord destination,
            int score)
        {
            return new EnemyActionPlan(EnemyActionType.Move, unitId, destination,null, score,0,false, 0);
        }

        public static EnemyActionPlan Wait(
            UnitId unitId,
            GridCoord destination)
        {
            return new EnemyActionPlan(EnemyActionType.Wait, unitId, destination, null, 0, 0, false, 0);

        }
    }
}
