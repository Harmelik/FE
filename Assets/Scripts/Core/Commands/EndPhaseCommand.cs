namespace FE.Core
{
    public sealed class EndPhaseCommand :
        IBattleCommand,
        IBattleHistoryCommand
    {
        public BattleCommandHistoryDescriptor GetHistoryDescriptor()
        {
            return BattleCommandHistoryDescriptor.PhaseTransition();
        }

        public BattleCommandResult Execute(BattleContext context)
        {
            if (context == null)
            {
                return BattleCommandResult.Failure(
                    "Battle context is null.");
            }

            if (context.Turns.CurrentPhase == BattlePhase.BattleEnded)
            {
                return BattleCommandResult.Failure(
                    "The battle has already ended.");
            }

            BattlePhaseTransitionResult transition =
                context.Turns.AdvancePhase();

            if (transition.PreviousPhase == BattlePhase.PlayerPhase)
            {
                context.Cards.OnPlayerPhaseEnded();
            }

            if (transition.NewPhase == BattlePhase.PlayerPhase)
            {
                if (context.Energy.Rules.TurnStartEnergy > 0)
                {
                    context.Energy.Gain(context.Energy.Rules.TurnStartEnergy);
                }

                context.Cards.OnPlayerPhaseStarted(context.BattleRandom);
            }

            return BattleCommandResult.Success(transition);
        }
    }
}
