using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Owns global-menu input and keeps map input suspended while it is open.
    /// </summary>
    public class BattleMenuController : MonoBehaviour
    {
        private BattleMenuView menuView;
        private BattleTurnPresentationController turnController;
        private BattleSelectionController selectionController;
        private BattleInputRouter inputRouter;
        private bool isBattleEnded;
        private System.Action returnTitle;

        public void Init(
            BattleMenuView view,
            BattleTurnPresentationController turns,
            BattleSelectionController selection,
            BattleInputRouter router, System.Action onReturnTitle = null)
        {
            Unsubscribe();
            returnTitle = onReturnTitle;
            menuView = view;
            turnController = turns;
            selectionController = selection;
            inputRouter = router;
            isBattleEnded = false;

            menuView.Init(OnEndPhaseRequested, returnTitle == null ? null : (System.Action)OnReturnTitle);
            menuView.Hide();
            turnController.BattleEnded += OnBattleEnded;
            inputRouter.EscapeRequested += OnEscapeRequested;
            inputRouter.CancelRequested += OnCancelRequested;
        }

        public void ResetBattleEnded() => isBattleEnded = false;

        public void ForceHideForPrep()
        {
            isBattleEnded = true;
            if (inputRouter != null) inputRouter.MenuOpen = false;
            Unsubscribe();
            returnTitle = null;
            selectionController = null;
            turnController = null;
            inputRouter = null;
            if (menuView != null)
            {
                menuView.Hide();
            }
        }

        private void OnEscapeRequested()
        {
            if (menuView == null || isBattleEnded || inputRouter.CancelConsumedFrame == Time.frameCount)
            {
                return;
            }

            if (menuView.IsVisible)
            {
                CloseMenu();
            }
            else if (turnController != null &&
                     turnController.CanOpenBattleMenu)
            {
                OpenMenu();
            }
        }

        private void OnCancelRequested()
        {
            if (menuView != null &&
                menuView.IsVisible)
            {
                CloseMenu();
            }
        }

        private void OpenMenu()
        {
            inputRouter.MenuOpen = true;
            turnController.SetExternalInputSuspended(true);
            selectionController?.SetExternalInputSuspended(true);
            menuView.Show();
        }

        private void CloseMenu()
        {
            menuView.Hide();
            inputRouter.MenuOpen = false;
            inputRouter.ConsumeCancel();
            turnController?.SetExternalInputSuspended(false);
            selectionController?.SetExternalInputSuspended(false);
        }

        private void OnEndPhaseRequested()
        {
            if (turnController == null || !menuView.IsVisible || isBattleEnded) return;
            CloseMenu();
            turnController.TryEndPlayerPhase();
        }

        private void OnBattleEnded(BattleOutcomeResult outcome)
        {
            isBattleEnded = true;

            if (menuView != null && menuView.IsVisible)
            {
                CloseMenu();
            }
        }

        private void OnReturnTitle()
        {
            CloseMenu();
            returnTitle?.Invoke();
        }

        private void OnDestroy() => Unsubscribe();

        private void Unsubscribe()
        {
            if (turnController != null)
            {
                turnController.BattleEnded -= OnBattleEnded;
            }

            if (inputRouter != null)
            {
                inputRouter.EscapeRequested -=
                    OnEscapeRequested;
                inputRouter.CancelRequested -=
                    OnCancelRequested;
            }
        }
    }
}
