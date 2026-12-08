using FE.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FE.Presentation
{
    public sealed class BattleSceneFlowController :
        MonoBehaviour
    {
        private BattleContext context;
        private BattleCommandProcessor commandProcessor;
        private BattleTurnPresentationController turnController;
        private BattleSelectionController selectionController;
        private BattleOutcomeView outcomeView;
        private bool hasEnded;
        private bool isReloading;

        public void Init(
            BattleContext context,
            BattleCommandProcessor commandProcessor,
            BattleTurnPresentationController turnController,
            BattleSelectionController selectionController,
            BattleOutcomeView outcomeView)
        {
            if (context == null ||
                commandProcessor == null ||
                turnController == null ||
                selectionController == null ||
                outcomeView == null)
            {
                Debug.LogError(
                    "BattleSceneFlowController dependencies are missing.");
                enabled = false;
                return;
            }

            this.context = context;
            this.commandProcessor = commandProcessor;
            this.turnController = turnController;
            this.selectionController = selectionController;
            this.outcomeView = outcomeView;
            hasEnded = false;
            isReloading = false;

            turnController.BattleEnded -= OnBattleEnded;
            turnController.BattleEnded += OnBattleEnded;
        }

        private void OnBattleEnded(
            BattleOutcomeResult battleOutcome)
        {
            if (hasEnded || !battleOutcome.IsBattleEnded)
            {
                return;
            }

            hasEnded = true;
            selectionController.SetExternalInputSuspended(true);
            turnController.SetExternalInputSuspended(true);

            BattleResultSummary summary =
                BattleResultSummaryQuery.Create(
                    context,
                    commandProcessor.RewindCount);
            outcomeView.Show(summary, RetryCurrentScene);
        }

        private void RetryCurrentScene()
        {
            if (isReloading)
            {
                return;
            }

            isReloading = true;
            Scene activeScene =
                SceneManager.GetActiveScene();
            if (!activeScene.IsValid() ||
                activeScene.buildIndex < 0)
            {
                Debug.LogError(
                    "BattleSceneFlowController: the active scene " +
                    "must be included in Build Settings.");
                isReloading = false;
                outcomeView.SetRetryInteractable(true);
                return;
            }

            Time.timeScale = 1f;
            SceneManager.LoadScene(
                activeScene.buildIndex,
                LoadSceneMode.Single);
        }

        private void OnDestroy()
        {
            if (turnController != null)
            {
                turnController.BattleEnded -= OnBattleEnded;
            }
        }
    }
}
