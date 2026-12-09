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
        private bool initialized;
        private bool isOpen;

        public bool IsOpen => isOpen;

        public void Init(
            BattleContext context,
            BattleRewindCoordinator rewindCoordinator,
            BattleInputRouter inputRouter,
            BattleSelectionController selectionController,
            BattleTurnPresentationController turnController)
        {
            this.context = context;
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
            inputRouter.HistoryRequested -= OnHistoryRequested;
            inputRouter.CancelRequested -= OnCancelRequested;
            inputRouter.SubmitRequested -= OnSubmitRequested;
            inputRouter.NavigationStepRequested -=
                OnNavigationStepRequested;
            inputRouter.ScrollRequested -= OnScrollRequested;
            inputRouter.HistoryRequested += OnHistoryRequested;
            inputRouter.CancelRequested += OnCancelRequested;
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
            if (!initialized)
            {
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
            return context != null &&
                   context.Turns.CurrentPhase ==
                   BattlePhase.PlayerPhase &&
                   turnController != null &&
                   turnController.CanOpenBattleMenu;
        }

        private void Open()
        {
            if (isOpen)
            {
                return;
            }

            isOpen = true;
            inputRouter?.SetWorldInputEnabled(false);
            selectionController?.SetExternalInputSuspended(true);
            turnController?.SetExternalInputSuspended(true);
            view.Show(history.Entries, context);
        }

        private void Close(bool releaseInputNextFrame = false)
        {
            if (!isOpen)
            {
                return;
            }

            isOpen = false;
            view.Hide();

            if (releaseInputNextFrame)
            {
                StartCoroutine(ReleaseInputNextFrame());
                return;
            }

            ReleaseInput();
        }

        private IEnumerator ReleaseInputNextFrame()
        {
            yield return null;
            ReleaseInput();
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

            if (rewindCoordinator.TryRewindToBefore(
                    targetHistoryIndex))
            {
                Close(releaseInputNextFrame: true);
            }
        }

        private void OnViewCancelRequested()
        {
            Close();
        }

        private void OnBattleEnded(BattleOutcomeResult outcome)
        {
            if (isOpen)
            {
                Close();
            }
        }

        private void OnDestroy()
        {
            if (view != null)
            {
                view.ConfirmRequested -= OnConfirmRequested;
                view.CancelRequested -= OnViewCancelRequested;
            }

            if (inputRouter != null)
            {
                inputRouter.HistoryRequested -=
                    OnHistoryRequested;
                inputRouter.CancelRequested -=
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

            turnController?.SetExternalInputSuspended(false);
            selectionController?.SetExternalInputSuspended(false);
            inputRouter?.SetWorldInputEnabled(true);
        }
    }
}
