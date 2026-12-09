using System;
using FE.Core;

namespace FE.Presentation
{
    public sealed class BattleRewindCoordinator
    {
        private readonly BattleContext context;
        private readonly BattleCommandProcessor commandProcessor;
        private readonly GridMapView gridMapView;
        private readonly BattleUnitsViewController unitsViewController;
        private readonly BattleSelectionController selectionController;
        private readonly BattleCardInteractionController cardInteractionController;
        private BattleTurnPresentationController turnController;

        public BattleHistoryService History =>
            commandProcessor.History;

        public BattleRewindCoordinator(
            BattleContext context,
            BattleCommandProcessor commandProcessor,
            GridMapView gridMapView,
            BattleUnitsViewController unitsViewController,
            BattleSelectionController selectionController,
            BattleCardInteractionController cardInteractionController = null,
            BattleTurnPresentationController turnController = null)
        {
            this.context = context ??
                throw new ArgumentNullException(nameof(context));
            this.commandProcessor = commandProcessor ??
                throw new ArgumentNullException(nameof(commandProcessor));
            this.gridMapView = gridMapView ??
                throw new ArgumentNullException(nameof(gridMapView));
            this.unitsViewController = unitsViewController ??
                throw new ArgumentNullException(
                    nameof(unitsViewController));
            this.selectionController = selectionController ??
                throw new ArgumentNullException(
                    nameof(selectionController));
            this.cardInteractionController = cardInteractionController;
            this.turnController = turnController;
        }

        public void BindTurnController(
            BattleTurnPresentationController controller)
        {
            turnController = controller;
        }

        public bool TryRewindToBefore(int historyIndex)
        {
            int safeIndex = ResolveSafePlayerPhaseIndex(historyIndex);
            if (safeIndex < 0 ||
                !commandProcessor.TryRewindToBefore(safeIndex))
            {
                return false;
            }

            gridMapView.RefreshTerrain(context.Map);
            unitsViewController.RefreshAfterCommand(context);
            selectionController.RefreshAfterRewind(context);
            cardInteractionController?.RefreshAfterRewind();
            turnController?.RefreshAfterRewind();
            return true;
        }

        private int ResolveSafePlayerPhaseIndex(int requestedIndex)
        {
            var entries = commandProcessor.History.Entries;
            if (requestedIndex < 0 || requestedIndex >= entries.Count)
            {
                return -1;
            }

            for (int i = requestedIndex; i >= 0; i--)
            {
                BattleHistoryEntry entry = entries[i];
                if (entry?.BeforeState != null &&
                    entry.BeforeState.Phase == BattlePhase.PlayerPhase)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
