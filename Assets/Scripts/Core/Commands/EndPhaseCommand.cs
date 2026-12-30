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

            // Check the turn boundary before a new player phase can deal DoT or draw cards.
            if (upcomingFaction == Faction.Player &&
                context.Turns.TurnNumber >= context.LastPlayableTurn)
                return BattleCommandResult.Success(context.Turns.AdvancePhase());

            if (upcomingFaction == Faction.Enemy) context.Cards.OnPlayerPhaseEnded();

            var statusEvents = new List<TurnStartStatusEvent>();
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.Fac == upcomingFaction && unit.IsOnBoard)
                {
                    unit.ApplyTurnStartStatusEffects(statusEvents);
                    if (upcomingFaction == Faction.Enemy && unit.IsOnBoard &&
                        context.Map.TryGetOverlay(unit.CurGrid, out var tile) &&
                        tile.Type == TileOverlayType.Burning)
                    {
                        unit.ApplyDamageDetailed(unit.PercentMaxHpDamage(tile.Power), out int damage, out int absorbed);
                        statusEvents.Add(new TurnStartStatusEvent(unit.Id, unit.CurGrid, UnitStatusType.Burning,
                            damage, absorbed, unit.IsDead));
                    }
                    if (!unit.IsOnBoard)
                    {
                        context.Units.RemoveFromBoard(unit);
                    }
                }
            }

            BattlePhaseTransitionResult transition =
                context.Turns.AdvancePhase();

            if (transition.PreviousPhase == BattlePhase.PlayerPhase)
            {
                BattleReinforcementService.OnEnemyPhaseStart(context);
            }

            List<GridCoord> revertedGrids = null;
            var drawEvents = new List<CardDrawTriggerEvent>();
            if (transition.NewPhase == BattlePhase.PlayerPhase)
            {
                context.MapEvents.Trigger(Config.StageDialogueTriggerCfg.TurnStart, context.Turns.TurnNumber);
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
