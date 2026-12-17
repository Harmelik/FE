namespace FE.Core
{
    public sealed class PlayCardCommand :
        IBattleCommand,
        IBattleHistoryCommand
    {
        public CardInstanceId CardInstanceId { get; }
        public CardPlayTarget Target { get; }
        public int? EquipWeaponSlotIndex { get; }

        public PlayCardCommand(
            CardInstanceId cardInstanceId,
            CardPlayTarget target,
            int? equipWeaponSlotIndex = null)
        {
            CardInstanceId = cardInstanceId;
            Target = target;
            EquipWeaponSlotIndex = equipWeaponSlotIndex;
        }

        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.CardPlay(
                Target.CasterUnitId,
                Target.TargetUnitId,
                Target.TargetGrid);
        }

        public BattleCommandResult Execute(BattleContext context)
        {
            if (context == null)
            {
                return BattleCommandResult.Failure(
                    "Battle context is null.");
            }

            if (context.Turns.CurrentPhase != BattlePhase.PlayerPhase)
            {
                return BattleCommandResult.Failure(
                    $"Cards can only be played during PlayerPhase, not {context.Turns.CurrentPhase}.");
            }

            if (!context.Cards.TryGetHandCard(
                    CardInstanceId,
                    out CardInstance card))
            {
                return BattleCommandResult.Failure(
                    $"Card {CardInstanceId} is not in hand.");
            }

            if (context.Rules != null &&
                !context.Rules.CanPlayCard(context, card.Profile, out string ruleError))
            {
                return BattleCommandResult.Failure(ruleError);
            }

            int effectiveCost = context.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                : card.Profile.EnergyCost;

            if (!context.Energy.CanSpend(effectiveCost))
            {
                return BattleCommandResult.Failure(
                    $"Insufficient energy for {card.Profile.DisplayName}: " +
                    $"requires {effectiveCost}, have {context.Energy.CurrentEnergy}.");
            }

            if (!CardTargetQuery.IsValidTarget(
                    context,
                    card.Profile,
                    Target,
                    out string targetError))
            {
                return BattleCommandResult.Failure(targetError);
            }

            BattleUnit casterForEquip = null;
            if (EquipWeaponSlotIndex.HasValue && Target.CasterUnitId.HasValue)
            {
                casterForEquip = context.Units.GetUnitById(Target.CasterUnitId.Value);
                if (casterForEquip == null ||
                    !casterForEquip.CanEquipInventorySlot(EquipWeaponSlotIndex.Value))
                {
                    return BattleCommandResult.Failure(
                        $"Caster cannot equip inventory slot {EquipWeaponSlotIndex.Value}.");
                }
            }

            if (card.Profile.CastMode == CardCastMode.UnitSkill &&
                Target.CasterUnitId.HasValue &&
                Target.CasterDestination.HasValue)
            {
                BattleUnit caster =
                    context.Units.GetUnitById(Target.CasterUnitId.Value);
                if (caster != null &&
                    caster.CurGrid != Target.CasterDestination.Value)
                {
                    if (!MovementQuery.TryCalculate(
                            caster,
                            context.Map,
                            context.Units,
                            out MovementRange movementRange) ||
                        !MovementPathResolver.TryMoveAlongPathWithTraps(
                            context,
                            caster,
                            movementRange,
                            Target.CasterDestination.Value,
                            out _,
                            out MovementTrapTriggerResult? trapTrigger))
                    {
                        return BattleCommandResult.Failure(
                            $"Caster {caster.DisplayName} failed to move to {Target.CasterDestination.Value}.");
                    }

                    if (trapTrigger.HasValue)
                    {
                        caster.MarkActed();
                        return BattleCommandResult.Success(trapTrigger.Value);
                    }
                }
            }

            if (EquipWeaponSlotIndex.HasValue && casterForEquip != null)
            {
                casterForEquip.TryEquipWeaponAt(EquipWeaponSlotIndex.Value);
            }

            if (!context.Energy.TrySpend(effectiveCost))
            {
                return BattleCommandResult.Failure(
                    $"Failed to spend energy for {card.Profile.DisplayName}.");
            }

            bool movedCard = card.Profile.ExhaustsOnPlay
                ? context.Cards.MoveFromHandToExhaust(CardInstanceId, out _)
                : context.Cards.MoveFromHandToDiscard(CardInstanceId, out _);

            if (!movedCard)
            {
                return BattleCommandResult.Failure(
                    $"Failed to move {card.Profile.DisplayName} out of hand.");
            }

            CardPlayResult playResult = CardEffectResolver.Resolve(
                context,
                card,
                Target,
                effectiveCost);

            context.Cards.RecordCardPlayed(card.Profile);
            context.Counters.IncrementTurn(BattleCounterStore.CardPlayedTotalKey);
            context.Counters.IncrementTurn(BattleCounterStore.CardPlayedColorKey(card.Profile.Color));
            context.Counters.IncrementTurn(BattleCounterStore.CardPlayedColorModeKey(card.Profile.Color, card.Profile.CastMode));

            return BattleCommandResult.Success(playResult);
        }
    }
}
