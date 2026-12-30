using System;

namespace FE.Core
{
    public readonly struct HealAllyResult
    {
        public UnitId HealerId { get; }
        public UnitId TargetUnitId { get; }
        public GridCoord Destination { get; }
        public int HealAmount { get; }

        public HealAllyResult(UnitId healerId, UnitId targetUnitId, GridCoord destination, int healAmount)
        {
            HealerId = healerId;
            TargetUnitId = targetUnitId;
            Destination = destination;
            HealAmount = healAmount;
        }
    }

    public sealed class MoveAndHealAllyCommand : IBattleCommand, IBattleHistoryCommand
    {
        public UnitId HealerId { get; }
        public UnitId TargetUnitId { get; }
        public GridCoord Destination { get; }

        public MoveAndHealAllyCommand(UnitId healerId, UnitId targetUnitId, GridCoord destination)
        {
            HealerId = healerId;
            TargetUnitId = targetUnitId;
            Destination = destination;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.UnitAction(
                BattleHistoryActionType.HealAlly, HealerId, TargetUnitId, Destination);
        }

        public BattleCommandResult Execute(BattleContext context)
        {
            BattleUnit healer = context?.Units.GetUnitById(HealerId);
            BattleUnit ally = context?.Units.GetUnitById(TargetUnitId);
            if (healer == null || !context.Turns.CanUnitAct(healer) ||
                healer.AiProfile.HealAllyRange <= 0 || healer.HealAllyAmount <= 0)
            {
                return BattleCommandResult.Failure("The healer cannot act or has no healing ability.");
            }

            if (ally == null || ally == healer || !ally.IsOnBoard || ally.Fac != healer.Fac ||
                ally.CurHP >= ally.BaseStats.MaxHP)
            {
                return BattleCommandResult.Failure("Healing requires a wounded living ally.");
            }

            if (!MovementQuery.TryCalculate(healer, context.Map, context.Units, out MovementRange movement) ||
                !movement.CanStopAt(Destination) ||
                Math.Abs(Destination.x - ally.CurGrid.x) + Math.Abs(Destination.y - ally.CurGrid.y) >
                healer.AiProfile.HealAllyRange)
            {
                return BattleCommandResult.Failure("Cannot reach the healing position or target.");
            }

            if (!MovementPathResolver.TryMoveAlongPathWithTraps(
                context, healer, movement, Destination, out _, out MovementTrapTriggerResult? trap))
            {
                return BattleCommandResult.Failure("The healer could not move.");
            }

            healer.MarkActed();
            if (context.MapEvents.BreachedGrid.HasValue) return BattleCommandResult.Success();
            if (trap.HasValue) return BattleCommandResult.Success(trap.Value);

            int amount = ally.Heal(healer.HealAllyAmount);
            return BattleCommandResult.Success(new HealAllyResult(HealerId, TargetUnitId, Destination, amount));
        }
    }
}
