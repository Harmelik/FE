using System.Collections.Generic;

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

            Faction upcomingFaction =
                context.Turns.CurrentPhase == BattlePhase.PlayerPhase
                    ? Faction.Enemy
                    : Faction.Player;

            var statusEvents = new List<TurnStartStatusEvent>();
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac == upcomingFaction && !unit.IsDead)
                {
                    unit.ApplyTurnStartStatusEffects(statusEvents);
                    if (unit.IsDead)
                    {
                        context.Units.RemoveFromBoard(unit);
                    }
                }
            }

            BattlePhaseTransitionResult transition =
                context.Turns.AdvancePhase();

            if (transition.PreviousPhase == BattlePhase.PlayerPhase)
            {
                context.Cards.OnPlayerPhaseEnded();
            }

            List<GridCoord> revertedGrids = null;
            var drawEvents = new List<CardDrawTriggerEvent>();
            if (transition.NewPhase == BattlePhase.PlayerPhase)
            {
                context.Counters.ClearTurn();
                revertedGrids = context.Map.TickTemporaryTerrains();

                if (context.Energy.Rules.TurnStartEnergy > 0)
                {
                    context.Energy.Gain(context.Energy.Rules.TurnStartEnergy);
                }

                context.Cards.OnPlayerPhaseStarted(context.BattleRandom, context, drawEvents);
            }

            transition = new BattlePhaseTransitionResult(
                transition.PreviousPhase,
                transition.NewPhase,
                transition.PreviousTurnNumber,
                transition.NewTurnNumber,
                revertedGrids,
                statusEvents,
                drawEvents);

            return BattleCommandResult.Success(transition);
        }
    }
}
