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

        public void Init(
            BattleMenuView view,
            BattleTurnPresentationController turns,
            BattleSelectionController selection,
            BattleInputRouter router)
        {
            if (turnController != null)
            {
                turnController.BattleEnded -= OnBattleEnded;
            }

            menuView = view;
            turnController = turns;
            selectionController = selection;
            inputRouter = router;
            isBattleEnded = false;

            menuView.Init(OnEndPhaseRequested);
            menuView.Hide();
            turnController.BattleEnded -= OnBattleEnded;
            turnController.BattleEnded += OnBattleEnded;
            inputRouter.EscapeRequested -= OnEscapeRequested;
            inputRouter.EscapeRequested += OnEscapeRequested;
            inputRouter.CancelRequested -= OnCancelRequested;
            inputRouter.CancelRequested += OnCancelRequested;
        }

        public void ResetBattleEnded() => isBattleEnded = false;

        public void ForceHideForPrep()
        {
            isBattleEnded = true;
            if (menuView != null)
            {
                menuView.Hide();
            }
        }

        private void OnEscapeRequested()
        {
            if (menuView == null || isBattleEnded)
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
            selectionController?.SetExternalInputSuspended(true);
            menuView.Show();
        }

        private void CloseMenu()
        {
            menuView.Hide();
            selectionController?.SetExternalInputSuspended(false);
        }

        private void OnEndPhaseRequested()
        {
            if (turnController == null ||
                !turnController.TryEndPlayerPhase())
            {
                return;
            }

            CloseMenu();
        }

        private void OnBattleEnded(BattleOutcomeResult outcome)
        {
            isBattleEnded = true;

            if (menuView != null && menuView.IsVisible)
            {
                CloseMenu();
            }
        }

        private void OnDestroy()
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
