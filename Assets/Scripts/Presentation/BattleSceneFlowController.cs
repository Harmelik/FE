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
        private System.Action<BattleResultSummary> onCampaignVictory;
        private System.Action<BattleResultSummary> onCampaignDefeat;
        private bool hasEnded;
        private bool isReloading;

        public void Init(
            BattleContext context,
            BattleCommandProcessor commandProcessor,
            BattleTurnPresentationController turnController,
            BattleSelectionController selectionController,
            BattleOutcomeView outcomeView)
        {
            onCampaignVictory = null;
            onCampaignDefeat = null;
            InitInternal(context, commandProcessor, turnController, selectionController, outcomeView);
        }

        public void InitForCampaign(
            BattleContext context,
            BattleCommandProcessor commandProcessor,
            BattleTurnPresentationController turnController,
            BattleSelectionController selectionController,
            BattleOutcomeView outcomeView,
            System.Action<BattleResultSummary> victoryCallback,
            System.Action<BattleResultSummary> defeatCallback)
        {
            onCampaignVictory = victoryCallback;
            onCampaignDefeat = defeatCallback;
            InitInternal(context, commandProcessor, turnController, selectionController, outcomeView);
        }

        public void ResumeAfterDefeatRewind()
        {
            hasEnded = false;
            selectionController?.SetExternalInputSuspended(false);
            turnController?.SetExternalInputSuspended(false);
        }

        private void InitInternal(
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
                (outcomeView == null && (onCampaignVictory == null || onCampaignDefeat == null)))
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

            if (battleOutcome.OutcomeType == BattleOutcomeType.PlayerVictory && onCampaignVictory != null)
            {
                onCampaignVictory.Invoke(summary);
                return;
            }

            if (battleOutcome.OutcomeType == BattleOutcomeType.PlayerDefeat && onCampaignDefeat != null)
            {
                onCampaignDefeat.Invoke(summary);
                return;
            }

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

        private void OnDestroy() => EndSession();

        internal void EndSession()
        {
            StopAllCoroutines();
            context = null;
            commandProcessor = null;
            selectionController = null;
            outcomeView = null;
            onCampaignVictory = null;
            onCampaignDefeat = null;
            hasEnded = false;
            isReloading = false;
            if (turnController != null)
            {
                turnController.BattleEnded -= OnBattleEnded;
                turnController = null;
            }
        }
    }
}
