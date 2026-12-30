using System;

namespace FE.Core
{
    /// <summary>
    /// Swaps one inventory slot between a moving player unit (at destination) and an adjacent alive ally.
    /// Does NOT end the actor's turn — stays inside the open UnitActionTransaction so the entire
    /// turn (Trade + Attack/UnitSkill/Item/Wait) merges into ONE single Fire Emblem rewind entry.
    /// </summary>
    public sealed class TradeItemsCommand : IBattleCommand, IBattleHistoryCommand
    {
        public UnitId ActorUnitId { get; }
        public GridCoord Destination { get; }
        public UnitId PartnerUnitId { get; }
        public int ActorSlot { get; }
        public int PartnerSlot { get; }

        public TradeItemsCommand(
            UnitId actorUnitId,
            GridCoord destination,
            UnitId partnerUnitId,
            int actorSlot,
            int partnerSlot)
        {
            ActorUnitId = actorUnitId;
            Destination = destination;
            PartnerUnitId = partnerUnitId;
            ActorSlot = actorSlot;
            PartnerSlot = partnerSlot;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.UnitAction(
                BattleHistoryActionType.Trade,
                ActorUnitId,
                PartnerUnitId,
                Destination);
        }

        public BattleCommandResult Execute(BattleContext context)
        {
            if (context == null)
            {
                return BattleCommandResult.Failure("Battle context cannot be null.");
            }

            if (context.Turns.CurrentPhase != BattlePhase.PlayerPhase)
            {
                return BattleCommandResult.Failure("只能在玩家回合交换物品。");
            }

            BattleUnit actor = context.Units.GetUnitById(ActorUnitId);
            if (actor == null || !actor.IsOnBoard || actor.Fac != Faction.Player)
            {
                return BattleCommandResult.Failure("无效的行动角色。");
            }

            if (!context.Turns.CanUnitAct(actor))
            {
                return BattleCommandResult.Failure("该角色本回合已行动。");
            }

            BattleUnit partner = context.Units.GetUnitById(PartnerUnitId);
            if (partner == null || !partner.IsOnBoard || partner.Fac != Faction.Player || partner.Id == actor.Id)
            {
                return BattleCommandResult.Failure("无效的交换对象。");
            }

            int dist = Math.Abs(Destination.x - partner.CurGrid.x) + Math.Abs(Destination.y - partner.CurGrid.y);
            if (dist != 1)
            {
                return BattleCommandResult.Failure("只能与相邻格子内的存活友军交换物品。");
            }

            if (!actor.CanSwapInventorySlotWith(partner, ActorSlot, PartnerSlot, out string reason))
            {
                return BattleCommandResult.Failure(reason);
            }

            if (actor.CurGrid != Destination)
            {
                if (!MovementQuery.TryCalculate(actor, context.Map, context.Units, out MovementRange range) ||
                    !range.CanStopAt(Destination))
                {
                    return BattleCommandResult.Failure("目标落点不可到达。");
                }

                if (!MovementPathResolver.TryMoveAlongPathWithTraps(context, actor, range, Destination,
                        out _, out var trap))
                {
                    return BattleCommandResult.Failure("无法移动到交换位置。");
                }
                if (trap.HasValue)
                {
                    actor.MarkActed();
                    return BattleCommandResult.Success(trap.Value);
                }
            }

            if (!actor.TrySwapInventorySlotWith(partner, ActorSlot, PartnerSlot, out reason))
            {
                return BattleCommandResult.Failure(reason);
            }

            actor.HasCommittedMovement = true;
            return BattleCommandResult.Success();
        }
    }
}
