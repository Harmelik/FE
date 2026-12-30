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
        private BattleCameraController cameraController;
        private BattleSnapshot previewBackup;

        public BattleHistoryService History =>
            commandProcessor.History;
        public int MaxRewinds => commandProcessor.MaxRewinds;
        public int RemainingRewinds => commandProcessor.RemainingRewinds;
        public bool CanRewind => commandProcessor.CanRewind;
        public bool IsPreviewing => previewBackup != null;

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

        public void BindCameraController(
            BattleCameraController controller)
        {
            cameraController = controller;
        }

        internal BattleMapMarkerView Markers { get; set; }
        internal BattleDialogueOverlayView Events { get; set; }
        internal BattleObjectiveHudView Objectives { get; set; }

        // Preview restores bypass the command processor. Do not consume dialogue or report rewards.
        private void RefreshSnapshotViews()
        {
            gridMapView.RefreshTerrain(context.Map);
            unitsViewController.SyncRoster(context);
            unitsViewController.RefreshAfterCommand(context);
            Markers?.Refresh(context);
            Objectives?.RefreshSnapshot(context);
        }

        public void BeginPreview()
        {
            if (context == null || previewBackup != null)
            {
                return;
            }

            previewBackup = BattleSnapshotService.Capture(context);
            Events?.SetPreviewing(true);
        }

        public void PreviewBeforeHistoryIndex(int historyIndex)
        {
            if (previewBackup == null || historyIndex < 0 || historyIndex >= History.Entries.Count)
            {
                return;
            }

            BattleHistoryEntry entry = History.Entries[historyIndex];
            if (entry?.BeforeState == null)
            {
                return;
            }

            BattleSnapshotService.Restore(context, entry.BeforeState);
            RefreshSnapshotViews();

            GridCoord? focusGrid = ResolveRewindFocusGrid(entry);
            if (focusGrid.HasValue)
            {
                cameraController?.FocusOn(focusGrid.Value, force: true);
            }
        }

        public void PreviewLiveState()
        {
            if (previewBackup == null)
            {
                return;
            }

            BattleSnapshotService.Restore(context, previewBackup);
            RefreshSnapshotViews();
        }

        public void EndPreviewAndRestoreLive()
        {
            if (previewBackup == null)
            {
                return;
            }

            BattleSnapshot backup = previewBackup;
            previewBackup = null;
            BattleSnapshotService.Restore(context, backup);
            RefreshRestoredBattle();
            Events?.SetPreviewing(false);
        }

        private void RefreshRestoredBattle()
        {
            cameraController?.ForceExitCombatFocus();
            RefreshSnapshotViews();
            selectionController.RefreshAfterRewind(context);
            cardInteractionController?.RefreshAfterRewind();
            turnController?.RefreshAfterRewind();
        }

        public bool ConfirmRewindFromPreview(int historyIndex)
        {
            if (previewBackup == null) return TryRewindToBefore(historyIndex);
            BattleSnapshotService.Restore(context, previewBackup);
            previewBackup = null;
            bool rewound = TryRewindToBefore(historyIndex);
            if (!rewound) RefreshRestoredBattle();
            Events?.SetPreviewing(false);
            return rewound;
        }

        public bool TryRewindToBefore(int historyIndex)
        {
            if (!commandProcessor.CanRewind)
            {
                return false;
            }

            int safeIndex = ResolveSafePlayerPhaseIndex(historyIndex);
            GridCoord? focusGrid = safeIndex >= 0
                ? ResolveRewindFocusGrid(commandProcessor.History.Entries[safeIndex])
                : null;
            if (safeIndex < 0 ||
                !commandProcessor.TryRewindToBefore(safeIndex))
            {
                return false;
            }

            RefreshRestoredBattle();
            if (focusGrid.HasValue)
            {
                cameraController?.FocusOn(focusGrid.Value, force: true);
            }

            return true;
        }

        private GridCoord? ResolveRewindFocusGrid(BattleHistoryEntry entry)
        {
            if (entry?.BeforeState == null)
            {
                return null;
            }

            if (entry.ActorUnitId.HasValue)
            {
                foreach (BattleUnitState unitState in entry.BeforeState.UnitStates)
                {
                    if (unitState.UnitId == entry.ActorUnitId.Value &&
                        context.Map.IsInside(unitState.Grid))
                    {
                        return unitState.Grid;
                    }
                }
            }

            if (entry.Destination.HasValue && context.Map.IsInside(entry.Destination.Value))
            {
                return entry.Destination.Value;
            }

            return BattleCameraMapQuery.FindInitialGrid(context, null);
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
