namespace FE.Core
{
    public sealed class PlayCardCommand :
        IBattleCommand,
        IBattleHistoryCommand
    {
        public CardInstanceId CardInstanceId { get; }
        public CardPlayTarget Target { get; }

        public PlayCardCommand(
            CardInstanceId cardInstanceId,
            CardPlayTarget target)
        {
            CardInstanceId = cardInstanceId;
            Target = target;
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

            if (!context.Energy.CanSpend(card.Profile.EnergyCost))
            {
                return BattleCommandResult.Failure(
                    $"Insufficient energy for {card.Profile.DisplayName}: " +
                    $"requires {card.Profile.EnergyCost}, have {context.Energy.CurrentEnergy}.");
            }

            if (!CardTargetQuery.IsValidTarget(
                    context,
                    card.Profile,
                    Target,
                    out string targetError))
            {
                return BattleCommandResult.Failure(targetError);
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
                    GridCoord? movedPosition = context.Units.MoveUnit(
                        caster,
                        Target.CasterDestination.Value,
                        context.Map);
                    if (!movedPosition.HasValue)
                    {
                        return BattleCommandResult.Failure(
                            $"Caster {caster.DisplayName} failed to move to {Target.CasterDestination.Value}.");
                    }
                }
            }

            if (!context.Energy.TrySpend(card.Profile.EnergyCost))
            {
                return BattleCommandResult.Failure(
                    $"Failed to spend energy for {card.Profile.DisplayName}.");
            }

            if (!context.Cards.MoveFromHandToDiscard(
                    CardInstanceId,
                    out _))
            {
                return BattleCommandResult.Failure(
                    $"Failed to move {card.Profile.DisplayName} to discard pile.");
            }

            CardPlayResult playResult = CardEffectResolver.Resolve(
                context,
                card,
                Target,
                card.Profile.EnergyCost);

            return BattleCommandResult.Success(playResult);
        }
    }
}
