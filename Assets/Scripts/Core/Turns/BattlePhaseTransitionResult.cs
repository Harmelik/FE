using System;
using System.Collections.Generic;

namespace FE.Core
{
    public readonly struct BattlePhaseTransitionResult
    {
        public BattlePhase PreviousPhase { get; }
        public BattlePhase NewPhase { get; }
        public int PreviousTurnNumber { get; }
        public int NewTurnNumber { get; }
        public IReadOnlyList<GridCoord> RevertedTerrainGrids { get; }
        public IReadOnlyList<TurnStartStatusEvent> TurnStartStatusEvents { get; }
        public IReadOnlyList<CardDrawTriggerEvent> DrawTriggerEvents { get; }

        public BattlePhaseTransitionResult(
            BattlePhase previousPhase,
            BattlePhase newPhase,
            int previousTurnNumber,
            int newTurnNumber,
            IReadOnlyList<GridCoord> revertedTerrainGrids = null,
            IReadOnlyList<TurnStartStatusEvent> turnStartStatusEvents = null,
            IReadOnlyList<CardDrawTriggerEvent> drawTriggerEvents = null)
        {
            if (previousPhase == BattlePhase.BattleEnded)
            {
                throw new ArgumentException(
                    "BattleEnded cannot transition to another phase.");
            }

            if (previousTurnNumber < 1 || newTurnNumber < previousTurnNumber)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(previousTurnNumber),
                    "Turn numbers must be positive and cannot decrease.");
            }

            PreviousPhase = previousPhase;
            NewPhase = newPhase;
            PreviousTurnNumber = previousTurnNumber;
            NewTurnNumber = newTurnNumber;
            RevertedTerrainGrids = revertedTerrainGrids ?? Array.Empty<GridCoord>();
            TurnStartStatusEvents = turnStartStatusEvents ?? Array.Empty<TurnStartStatusEvent>();
            DrawTriggerEvents = drawTriggerEvents ?? Array.Empty<CardDrawTriggerEvent>();
        }
    }
}
