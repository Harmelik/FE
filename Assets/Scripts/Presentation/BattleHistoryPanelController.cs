using System.Collections;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public class BattleHistoryPanelController : MonoBehaviour
    {
        [SerializeField] private BattleHistoryView view;

        private BattleContext context;
        private BattleHistoryService history;
        private BattleRewindCoordinator rewindCoordinator;
        private BattleInputRouter inputRouter;
        private BattleSelectionController selectionController;
        private BattleTurnPresentationController turnController;
        private BattleSettlementPanelView settlement;
        private int lastToggleFrame = -1;
        private bool initialized;
        private bool isOpen;
        private bool isDefeatRecoveryMode;
        private System.Action onDefeatRewound;
        private System.Action onDefeatCancelled;

        public bool IsOpen => isOpen;

        public void Init(
            BattleContext context,
            BattleRewindCoordinator rewindCoordinator,
            BattleInputRouter inputRouter,
            BattleSelectionController selectionController,
            BattleTurnPresentationController turnController,
            BattleSettlementPanelView settlement = null)
        {
            if (this.turnController != null)
            {
                this.turnController.BattleEnded -= OnBattleEnded;
            }

            isOpen = false;
            isDefeatRecoveryMode = false;
            onDefeatRewound = null;
            onDefeatCancelled = null;

            this.context = context;
            this.settlement = settlement;
            this.rewindCoordinator = rewindCoordinator;
            this.inputRouter = inputRouter;
            this.selectionController = selectionController;
            this.turnController = turnController;
            history = rewindCoordinator.History;

            view ??= GetComponent<BattleHistoryView>();
            if (view == null)
            {
                Debug.LogError(
                    "BattleHistoryPanelController requires " +
                    "a BattleHistoryView.",
                    this);
                enabled = false;
                return;
            }

            view.ConfirmRequested -= OnConfirmRequested;
            view.ConfirmRequested += OnConfirmRequested;
            view.CancelRequested -= OnViewCancelRequested;
            view.CancelRequested += OnViewCancelRequested;
            view.EntrySelected -= OnEntrySelectedForPreview;
            view.EntrySelected += OnEntrySelectedForPreview;
            view.LiveStateSelected -= OnLiveStateSelectedForPreview;
            view.LiveStateSelected += OnLiveStateSelectedForPreview;
            inputRouter.HistoryRequested -= OnHistoryRequested;
            inputRouter.CancelRequested -= OnCancelRequested;
            inputRouter.EscapeRequested -= OnCancelRequested;
            inputRouter.SubmitRequested -= OnSubmitRequested;
            inputRouter.NavigationStepRequested -=
                OnNavigationStepRequested;
            inputRouter.ScrollRequested -= OnScrollRequested;
            inputRouter.HistoryRequested += OnHistoryRequested;
            inputRouter.CancelRequested += OnCancelRequested;
            inputRouter.EscapeRequested += OnCancelRequested;
            inputRouter.SubmitRequested += OnSubmitRequested;
            inputRouter.NavigationStepRequested +=
                OnNavigationStepRequested;
            inputRouter.ScrollRequested += OnScrollRequested;

            if (turnController != null)
            {
                turnController.BattleEnded -= OnBattleEnded;
                turnController.BattleEnded += OnBattleEnded;
            }

            initialized = true;
            view.Hide();
        }

        private void OnHistoryRequested()
        {
            if (!initialized || lastToggleFrame == Time.frameCount) return;
            if (!isOpen && context.Turns.CurrentOutcome.OutcomeType == BattleOutcomeType.PlayerDefeat)
            {
                if (rewindCoordinator.CanRewind) settlement?.RequestDefeatRewind();
                return;
            }

            if (isOpen)
            {
                Close();
                return;
            }

            if (CanOpen())
            {
                Open();
            }
        }

        private void OnCancelRequested()
        {
            if (isOpen)
            {
                Close(true);
            }
        }

        private void OnSubmitRequested()
        {
            if (lastToggleFrame == Time.frameCount) return;
            if (isOpen)
            {
                view.ConfirmSelection();
            }
        }

        private void OnNavigationStepRequested(
            GridDirection direction)
        {
            if (!isOpen)
            {
                return;
            }

            if (direction == GridDirection.Up)
            {
                view.SelectPrevious();
            }
            else if (direction == GridDirection.Down)
            {
                view.SelectNext();
            }
        }

        private void OnScrollRequested(float scroll)
        {
            if (isOpen)
            {
                view.Scroll(scroll * 70f);
            }
        }

        private bool CanOpen()
        {
            // Allow opening even at 0 remaining rewinds so player can inspect battle log read-only
            return context != null &&
                   rewindCoordinator != null &&
                   context.Turns.CurrentPhase ==
                   BattlePhase.PlayerPhase &&
                   turnController != null &&
                   turnController.CanOpenBattleMenu;
        }

        public void ForceCloseForPrep()
        {
            StopAllCoroutines();
            if (rewindCoordinator != null && rewindCoordinator.IsPreviewing)
            {
                rewindCoordinator.EndPreviewAndRestoreLive();
            }

            isOpen = false;
            isDefeatRecoveryMode = false;
            onDefeatRewound = null;
            onDefeatCancelled = null;
            if (view != null)
            {
                view.Hide();
            }
            Unsubscribe();
            initialized = false;
            turnController = null;
            inputRouter = null;
            selectionController = null;
            context = null;
            rewindCoordinator = null;
            history = null;
        }

        public bool OpenForDefeatRecovery(System.Action onRewound, System.Action onCancelled)
        {
            if (!initialized || rewindCoordinator == null || !rewindCoordinator.CanRewind || history.Count == 0)
            {
                return false;
            }

            isDefeatRecoveryMode = true;
            onDefeatRewound = onRewound;
            onDefeatCancelled = onCancelled;
            Open();
            return true;
        }

        private void Open()
        {
            if (isOpen)
            {
                return;
            }

            lastToggleFrame = Time.frameCount;
            isOpen = true;
            inputRouter?.SetWorldInputEnabled(false);
            selectionController?.SetExternalInputSuspended(true);
            turnController?.SetExternalInputSuspended(true);
            rewindCoordinator?.BeginPreview();
            view.Show(
                history.Entries,
                context,
                rewindCoordinator != null ? rewindCoordinator.RemainingRewinds : -1,
                rewindCoordinator != null ? rewindCoordinator.MaxRewinds : -1);
        }

        private void OnEntrySelectedForPreview(int historyIndex)
        {
            if (!isOpen || rewindCoordinator == null)
            {
                return;
            }

            rewindCoordinator.PreviewBeforeHistoryIndex(historyIndex);
        }

        private void OnLiveStateSelectedForPreview()
        {
            if (!isOpen || rewindCoordinator == null)
            {
                return;
            }

            rewindCoordinator.PreviewLiveState();
        }

        private void Close(bool releaseInputNextFrame = false, bool didRewind = false)
        {
            if (!isOpen)
            {
                return;
            }

            lastToggleFrame = Time.frameCount;
            isOpen = false;
            view.Hide();
            if (!didRewind && rewindCoordinator != null && rewindCoordinator.IsPreviewing)
            {
                rewindCoordinator.EndPreviewAndRestoreLive();
            }

            if (isDefeatRecoveryMode)
            {
                isDefeatRecoveryMode = false;
                System.Action rewoundCb = onDefeatRewound;
                System.Action cancelledCb = onDefeatCancelled;
                onDefeatRewound = null;
                onDefeatCancelled = null;

                if (didRewind)
                {
                    if (releaseInputNextFrame)
                    {
                        StartCoroutine(ReleaseInputNextFrame(rewoundCb));
                    }
                    else
                    {
                        ReleaseInput();
                        rewoundCb?.Invoke();
                    }
                }
                else
                {
                    cancelledCb?.Invoke();
                }

                return;
            }

            if (releaseInputNextFrame)
            {
                StartCoroutine(ReleaseInputNextFrame(null));
                return;
            }

            ReleaseInput();
        }

        private IEnumerator ReleaseInputNextFrame(System.Action afterRelease)
        {
            yield return null;
            ReleaseInput();
            afterRelease?.Invoke();
        }

        private void ReleaseInput()
        {
            turnController?.SetExternalInputSuspended(false);
            selectionController?.SetExternalInputSuspended(false);
            inputRouter?.SetWorldInputEnabled(true);
        }

        private void OnConfirmRequested()
        {
            if (!isOpen)
            {
                return;
            }

            int targetHistoryIndex = view.SelectedHistoryIndex;
            if (targetHistoryIndex < 0)
            {
                return;
            }

            if (rewindCoordinator.ConfirmRewindFromPreview(
                    targetHistoryIndex))
            {
                Close(releaseInputNextFrame: true, didRewind: true);
            }
        }

        private void OnViewCancelRequested()
        {
            Close();
        }

        private void OnBattleEnded(BattleOutcomeResult outcome)
        {
            if (isOpen && !isDefeatRecoveryMode)
            {
                Close();
            }
        }

        private void Unsubscribe()
        {
            if (view != null)
            {
                view.ConfirmRequested -= OnConfirmRequested;
                view.CancelRequested -= OnViewCancelRequested;
                view.EntrySelected -= OnEntrySelectedForPreview;
                view.LiveStateSelected -= OnLiveStateSelectedForPreview;
            }

            if (inputRouter != null)
            {
                inputRouter.HistoryRequested -=
                    OnHistoryRequested;
                inputRouter.CancelRequested -=
                    OnCancelRequested;
                inputRouter.EscapeRequested -=
                    OnCancelRequested;
                inputRouter.SubmitRequested -=
                    OnSubmitRequested;
                inputRouter.NavigationStepRequested -=
                    OnNavigationStepRequested;
                inputRouter.ScrollRequested -=
                    OnScrollRequested;
            }

            if (turnController != null)
            {
                turnController.BattleEnded -= OnBattleEnded;
            }
        }

        private void OnDestroy()
        {
            Unsubscribe();
            ReleaseInput();
        }
    }
}
