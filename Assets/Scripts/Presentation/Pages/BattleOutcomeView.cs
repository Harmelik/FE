using System;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    public class BattleOutcomeView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text reasonText;
        [SerializeField] private TMP_Text statsText;
        [SerializeField] private Button retryButton;

        private Action retryAction;
        private bool isVisible;

        private void Awake()
        {
            if (retryButton != null)
            {
                retryButton.onClick.RemoveListener(
                    OnRetryClicked);
                retryButton.onClick.AddListener(
                    OnRetryClicked);
            }

            Hide();
        }

        public void Show(
            BattleResultSummary summary,
            Action onRetry)
        {
            if (isVisible ||
                !summary.Outcome.IsBattleEnded)
            {
                return;
            }

            retryAction = onRetry;
            titleText.text =
                GetTitle(summary.Outcome.OutcomeType);
            reasonText.text =
                GetReason(summary.Outcome.Reason);
            statsText.text =
                $"Turns: {summary.TurnNumber}\n" +
                $"Enemies defeated: " +
                $"{summary.DefeatedEnemies} / " +
                $"{summary.TotalEnemies}\n" +
                $"Allies surviving: " +
                $"{summary.SurvivingPlayers} / " +
                $"{summary.TotalPlayers}\n" +
                $"Rewinds used: {summary.RewindCount}";

            titleText.color =
                summary.Outcome.OutcomeType ==
                BattleOutcomeType.PlayerVictory
                    ? new Color(1f, 0.82f, 0.3f, 1f)
                    : new Color(0.95f, 0.3f, 0.25f, 1f);

            retryButton.interactable = true;
            isVisible = true;
            SetVisible(true);

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(
                    retryButton.gameObject);
            }
        }

        public void SetRetryInteractable(bool isInteractable)
        {
            if (retryButton != null)
            {
                retryButton.interactable = isInteractable;
            }
        }

        public void Hide()
        {
            retryAction = null;
            isVisible = false;
            SetVisible(false);
        }

        private void OnRetryClicked()
        {
            Action action = retryAction;
            if (action == null)
            {
                return;
            }

            retryButton.interactable = false;
            action.Invoke();
        }

        private static string GetTitle(
            BattleOutcomeType outcomeType)
        {
            return outcomeType switch
            {
                BattleOutcomeType.PlayerVictory => "VICTORY",
                BattleOutcomeType.PlayerDefeat => "DEFEAT",
                _ => string.Empty
            };
        }

        private static string GetReason(
            BattleOutcomeReason reason)
        {
            return reason switch
            {
                BattleOutcomeReason.AllEnemiesDefeated =>
                    "All enemies defeated",
                BattleOutcomeReason.AllPlayersDefeated =>
                    "All player units defeated",
                BattleOutcomeReason.BothSidesDefeated =>
                    "Both sides defeated",
                BattleOutcomeReason.BossDefeated =>
                    "Enemy commander defeated",
                BattleOutcomeReason.CommanderDefeated =>
                    "我方指挥官阵亡",
                _ => string.Empty
            };
        }

        private void SetVisible(bool visible)
        {
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = visible;
            canvasGroup.blocksRaycasts = visible;
        }

        private void OnDestroy()
        {
            if (retryButton != null)
            {
                retryButton.onClick.RemoveListener(
                    OnRetryClicked);
            }
        }
    }
}
