using System;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleActionMenuView : MonoBehaviour
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Button attackButton;
        [SerializeField] private Button skillButton;
        [SerializeField] private Button waitButton;
        [SerializeField] private Button cancelButton;

        private Action onAttack;
        private Action onSkill;
        private Action onWait;
        private Action onCancel;
        private TMP_Text skillButtonLabel;
        private RectTransform panelRect;
        private float basePanelHeight = -1f;
        private bool isReady;

        private void Awake()
        {
            EnsureInitialized();
            Hide();
        }

        private void EnsureInitialized()
        {
            if (isReady)
            {
                return;
            }

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            panelRect = transform as RectTransform;
            if (panelRect != null && basePanelHeight < 0f)
            {
                basePanelHeight = panelRect.sizeDelta.y;
            }

            if (attackButton != null)
            {
                attackButton.onClick.RemoveListener(OnAttackClicked);
                attackButton.onClick.AddListener(OnAttackClicked);
            }

            if (waitButton != null)
            {
                waitButton.onClick.RemoveListener(OnWaitClicked);
                waitButton.onClick.AddListener(OnWaitClicked);
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveListener(OnCancelClicked);
                cancelButton.onClick.AddListener(OnCancelClicked);
            }

            if (skillButton != null)
            {
                skillButton.onClick.RemoveListener(OnSkillClicked);
                skillButton.onClick.AddListener(OnSkillClicked);
                skillButtonLabel = skillButton.GetComponentInChildren<TMP_Text>(true);
            }

            isReady = true;
        }

        private void OnAttackClicked()
        {
            Action callback = onAttack;
            Hide();
            callback?.Invoke();
        }

        private void OnSkillClicked()
        {
            Action callback = onSkill;
            Hide();
            callback?.Invoke();
        }

        private void OnWaitClicked()
        {
            Action callback = onWait;
            Hide();
            callback?.Invoke();
        }

        private void OnCancelClicked()
        {
            Action callback = onCancel;
            Hide();
            callback?.Invoke();
        }

        public void Show(
            BattleUnit unit,
            bool canAttack,
            Action attackCallback,
            Action waitCallback,
            Action cancelCallback)
        {
            Show(
                unit,
                canAttack,
                attackCallback,
                waitCallback,
                cancelCallback,
                skillLabel: null,
                canUseSkill: false,
                skillCallback: null);
        }

        public void Show(
            BattleUnit unit,
            bool canAttack,
            Action attackCallback,
            Action waitCallback,
            Action cancelCallback,
            string skillLabel,
            bool canUseSkill,
            Action skillCallback)
        {
            EnsureInitialized();
            if (!isReady || unit == null)
            {
                return;
            }

            onAttack = attackCallback;
            onSkill = skillCallback;
            onWait = waitCallback;
            onCancel = cancelCallback;

            if (attackButton != null)
            {
                attackButton.interactable = canAttack && attackCallback != null;
            }

            bool hasSkillOption = !string.IsNullOrEmpty(skillLabel);
            if (hasSkillOption)
            {
                EnsureSkillButton();
                if (skillButton != null)
                {
                    skillButton.gameObject.SetActive(true);
                    skillButton.interactable = canUseSkill && skillCallback != null;
                    if (skillButtonLabel != null)
                    {
                        skillButtonLabel.text = skillLabel;
                    }
                }
            }
            else if (skillButton != null)
            {
                skillButton.gameObject.SetActive(false);
            }

            RefreshPanelHeight(hasSkillOption && skillButton != null);
            SetVisible(true);
            SelectDefaultButton();
        }

        public void Hide()
        {
            onAttack = null;
            onSkill = null;
            onWait = null;
            onCancel = null;

            if (skillButton != null)
            {
                skillButton.gameObject.SetActive(false);
            }

            RefreshPanelHeight(false);

            if (EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject
                    .transform.IsChildOf(transform))
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            SetVisible(false);
        }

        private void SelectDefaultButton()
        {
            if (EventSystem.current == null)
            {
                return;
            }

            Button defaultButton =
                skillButton != null &&
                skillButton.gameObject.activeSelf &&
                skillButton.interactable
                    ? skillButton
                    : (attackButton != null && attackButton.interactable
                        ? attackButton
                        : waitButton);
            if (defaultButton != null &&
                defaultButton.interactable)
            {
                EventSystem.current.SetSelectedGameObject(
                    defaultButton.gameObject);
            }
        }

        private void EnsureSkillButton()
        {
            if (skillButton != null)
            {
                if (skillButtonLabel == null)
                {
                    skillButtonLabel =
                        skillButton.GetComponentInChildren<TMP_Text>(true);
                }

                return;
            }

            if (attackButton == null)
            {
                return;
            }

            skillButton = Instantiate(
                attackButton,
                attackButton.transform.parent,
                false);
            skillButton.name = "StagedCardSkillButton";
            skillButton.transform.SetSiblingIndex(
                attackButton.transform.GetSiblingIndex() + 1);
            skillButton.onClick = new Button.ButtonClickedEvent();
            skillButton.onClick.AddListener(OnSkillClicked);

            skillButtonLabel =
                skillButton.GetComponentInChildren<TMP_Text>(true);
            if (skillButtonLabel != null)
            {
                skillButtonLabel.color = new Color(1f, 0.84f, 0.34f, 1f);
            }
        }

        private void RefreshPanelHeight(bool showSkill)
        {
            if (panelRect == null)
            {
                panelRect = transform as RectTransform;
            }

            if (panelRect == null)
            {
                return;
            }

            if (basePanelHeight < 0f)
            {
                basePanelHeight = panelRect.sizeDelta.y;
            }

            Vector2 size = panelRect.sizeDelta;
            size.y = showSkill ? basePanelHeight + 90f : basePanelHeight;
            panelRect.sizeDelta = size;
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRect);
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
            if (attackButton != null)
            {
                attackButton.onClick.RemoveListener(OnAttackClicked);
            }

            if (skillButton != null)
            {
                skillButton.onClick.RemoveListener(OnSkillClicked);
            }

            if (waitButton != null)
            {
                waitButton.onClick.RemoveListener(OnWaitClicked);
            }

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveListener(OnCancelClicked);
            }
        }
    }
}

