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
        [SerializeField] private Button itemButton;
        [SerializeField] private Button tradeButton;
        [SerializeField] private Button waitButton;
        [SerializeField] private Button cancelButton;

        private Action onAttack;
        private Action onSkill;
        private Action onItem;
        private Action onTrade;
        private Action onWait;
        private Action onCancel;
        private TMP_Text skillButtonLabel;
        private TMP_Text itemButtonLabel;
        private TMP_Text tradeButtonLabel;
        private TMP_Text cancelButtonLabel;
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
                cancelButtonLabel = cancelButton.GetComponentInChildren<TMP_Text>(true);
            }

            if (tradeButton != null)
            {
                tradeButton.onClick.RemoveListener(OnTradeClicked);
                tradeButton.onClick.AddListener(OnTradeClicked);
                tradeButtonLabel = tradeButton.GetComponentInChildren<TMP_Text>(true);
            }

            if (skillButton != null)
            {
                skillButton.onClick.RemoveListener(OnSkillClicked);
                skillButton.onClick.AddListener(OnSkillClicked);
                skillButtonLabel = skillButton.GetComponentInChildren<TMP_Text>(true);
            }

            if (itemButton != null)
            {
                itemButton.onClick.RemoveListener(OnItemClicked);
                itemButton.onClick.AddListener(OnItemClicked);
                itemButtonLabel = itemButton.GetComponentInChildren<TMP_Text>(true);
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

        private void OnItemClicked()
        {
            Action callback = onItem;
            Hide();
            callback?.Invoke();
        }

        private void OnTradeClicked()
        {
            Action callback = onTrade;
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
            Show(
                unit,
                canAttack,
                attackCallback,
                waitCallback,
                cancelCallback,
                skillLabel,
                canUseSkill,
                skillCallback,
                canOpenItems: false,
                itemCallback: null);
        }

        public void Show(
            BattleUnit unit,
            bool canAttack,
            Action attackCallback,
            Action waitCallback,
            Action cancelCallback,
            string skillLabel,
            bool canUseSkill,
            Action skillCallback,
            bool canOpenItems,
            Action itemCallback,
            bool canTrade = false,
            Action tradeCallback = null,
            bool canCancel = true)
        {
            EnsureInitialized();
            if (!isReady || unit == null)
            {
                return;
            }

            onAttack = attackCallback;
            onSkill = skillCallback;
            onItem = itemCallback;
            onTrade = tradeCallback;
            onWait = waitCallback;
            onCancel = canCancel ? cancelCallback : null;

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

            bool hasItemOption = itemCallback != null || canOpenItems;
            if (hasItemOption)
            {
                EnsureItemButton();
                if (itemButton != null)
                {
                    itemButton.gameObject.SetActive(true);
                    itemButton.interactable = canOpenItems && itemCallback != null;
                    if (itemButtonLabel != null)
                    {
                        itemButtonLabel.text = "物品";
                    }
                }
            }
            else if (itemButton != null)
            {
                itemButton.gameObject.SetActive(false);
            }

            bool hasTradeOption = canTrade && tradeCallback != null;
            if (hasTradeOption)
            {
                EnsureTradeButton();
                if (tradeButton != null)
                {
                    tradeButton.gameObject.SetActive(true);
                    tradeButton.interactable = true;
                    if (tradeButtonLabel != null)
                    {
                        tradeButtonLabel.text = "交换";
                    }
                }
            }
            else if (tradeButton != null)
            {
                tradeButton.gameObject.SetActive(false);
            }

            if (cancelButton != null)
            {
                cancelButton.interactable = canCancel;
                if (cancelButtonLabel != null)
                {
                    cancelButtonLabel.text = canCancel ? "取消" : "取消(已锁)";
                }
            }

            int extraButtons =
                (hasSkillOption && skillButton != null ? 1 : 0) +
                (hasItemOption && itemButton != null ? 1 : 0) +
                (hasTradeOption && tradeButton != null ? 1 : 0);
            ClearMapActions();
            regularExtras = extraButtons;
            RefreshPanelHeight(extraButtons);
            SetVisible(true);
            SelectDefaultButton();
        }

        private readonly System.Collections.Generic.List<Button> mapButtons = new();
        private int mapCount, regularExtras;

        public void AddMapAction(string label, Action callback)
        {
            if (!isReady || attackButton == null) return;
            if (mapCount == mapButtons.Count)
            {
                var clone = Instantiate(attackButton, attackButton.transform.parent, false);
                clone.name = "MapAction";
                clone.transform.SetSiblingIndex(waitButton.transform.GetSiblingIndex());
                mapButtons.Add(clone);
            }
            var button = mapButtons[mapCount++];
            button.gameObject.SetActive(true);
            button.interactable = true;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => callback());
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = label;
            RefreshPanelHeight(regularExtras + mapCount);
        }

        private void ClearMapActions()
        {
            foreach (var button in mapButtons)
            {
                button.onClick.RemoveAllListeners();
                button.gameObject.SetActive(false);
            }
            mapCount = 0;
        }

        public void Hide()
        {
            ClearMapActions();
            onAttack = null;
            onSkill = null;
            onItem = null;
            onTrade = null;
            onWait = null;
            onCancel = null;

            if (skillButton != null)
            {
                skillButton.gameObject.SetActive(false);
            }

            if (itemButton != null)
            {
                itemButton.gameObject.SetActive(false);
            }

            if (tradeButton != null)
            {
                tradeButton.gameObject.SetActive(false);
            }

            RefreshPanelHeight(0);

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
                skillButtonLabel.color = new Color(0.66f, 0.36f, 0.04f, 1f);
            }
        }

        private void EnsureItemButton()
        {
            if (itemButton != null)
            {
                if (itemButtonLabel == null)
                {
                    itemButtonLabel =
                        itemButton.GetComponentInChildren<TMP_Text>(true);
                }

                return;
            }

            Button template = attackButton != null ? attackButton : waitButton;
            if (template == null)
            {
                return;
            }

            itemButton = Instantiate(
                template,
                template.transform.parent,
                false);
            itemButton.name = "ItemButton";
            if (waitButton != null &&
                waitButton.transform.parent == template.transform.parent)
            {
                itemButton.transform.SetSiblingIndex(
                    waitButton.transform.GetSiblingIndex());
            }

            itemButton.onClick = new Button.ButtonClickedEvent();
            itemButton.onClick.AddListener(OnItemClicked);

            itemButtonLabel =
                itemButton.GetComponentInChildren<TMP_Text>(true);
            if (itemButtonLabel != null)
            {
                itemButtonLabel.color = new Color(0.14f, 0.42f, 0.30f, 1f);
                itemButtonLabel.text = "物品";
            }
        }

        private void EnsureTradeButton()
        {
            if (tradeButton != null)
            {
                if (tradeButtonLabel == null)
                {
                    tradeButtonLabel = tradeButton.GetComponentInChildren<TMP_Text>(true);
                }

                return;
            }

            Button template = itemButton != null ? itemButton : (attackButton != null ? attackButton : waitButton);
            if (template == null)
            {
                return;
            }

            tradeButton = Instantiate(
                template,
                template.transform.parent,
                false);
            tradeButton.name = "TradeButton";
            if (waitButton != null &&
                waitButton.transform.parent == template.transform.parent)
            {
                tradeButton.transform.SetSiblingIndex(
                    waitButton.transform.GetSiblingIndex());
            }

            tradeButton.onClick = new Button.ButtonClickedEvent();
            tradeButton.onClick.AddListener(OnTradeClicked);

            tradeButtonLabel =
                tradeButton.GetComponentInChildren<TMP_Text>(true);
            if (tradeButtonLabel != null)
            {
                tradeButtonLabel.color = new Color(0.76f, 0.56f, 0.12f, 1f);
                tradeButtonLabel.text = "交换";
            }
        }

        private void RefreshPanelHeight(int extraButtonsCount)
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
            size.y = basePanelHeight + Mathf.Max(0, extraButtonsCount) * 90f;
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

            if (itemButton != null)
            {
                itemButton.onClick.RemoveListener(OnItemClicked);
            }

            if (tradeButton != null)
            {
                tradeButton.onClick.RemoveListener(OnTradeClicked);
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

