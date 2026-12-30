using System;
using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Classic Fire Emblem dual 5-slot Trade modal (sortingOrder = 56).
    /// Displays the selected actor and chosen adjacent ally side-by-side (no partner switcher —
    /// picking a different ally happens on the battlefield map before opening this panel).
    /// Supports swapping items/weapons into empty slots, locking Prf exclusive weapons,
    /// highlighting non-proficient held weapons (代持), and showing whether Undo Move is locked.
    /// </summary>
    public sealed class BattleTradeView : MonoBehaviour
    {
        public delegate bool TradeSwapDelegate(BattleUnit partner, int actorSlot, int partnerSlot, out string message);

        private static readonly Color SlotBg = new Color(0.032f, 0.056f, 0.092f, 0.92f);
        private static readonly Color SlotSelectedBg = new Color(0.09f, 0.24f, 0.34f, 0.96f);
        private static readonly Color SlotLockedBg = new Color(0.08f, 0.07f, 0.09f, 0.85f);
        private static readonly Color CyanAccent = new Color(0.286f, 0.773f, 0.910f, 1f);
        private static readonly Color EmeraldAccent = new Color(0.36f, 0.84f, 0.54f, 1f);
        private static readonly Color AmberAccent = new Color(0.96f, 0.78f, 0.30f, 1f);
        private static readonly Color RoseAccent = new Color(0.94f, 0.36f, 0.36f, 1f);

        private Canvas tradeCanvas;
        private GameObject overlayRoot;
        private TMP_Text titleText;
        private TMP_Text lockPillText;
        private Image lockPillBg;
        private Outline lockPillOutline;
        private Button closeButton;
        private TMP_Text closeButtonText;
        private TMP_Text leftHeaderName;
        private TMP_Text leftHeaderSub;
        private TMP_Text leftCountText;
        private Transform leftSlotsRoot;
        private TMP_Text rightHeaderName;
        private TMP_Text rightHeaderSub;
        private TMP_Text rightCountText;
        private Transform rightSlotsRoot;
        private TMP_Text toastText;
        private bool isBuilt;

        private readonly List<GameObject> spawnedSlots = new List<GameObject>();
        private BattleUnit actorUnit;
        private BattleUnit partnerUnit;
        private TradeSwapDelegate onSwapRequested;
        private Action onClosedCallback;
        private Func<bool> hasCommittedTradeFunc;
        private int selectedSide = -1; // 0 = left(actor), 1 = right(partner)
        private int selectedSlot = -1;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public void Open(
            BattleUnit actor,
            BattleUnit partner,
            Func<bool> hasCommittedTrade,
            TradeSwapDelegate swapHandler,
            Action onClosed)
        {
            if (actor == null || partner == null)
            {
                onClosed?.Invoke();
                return;
            }

            EnsureBuilt();
            actorUnit = actor;
            partnerUnit = partner;
            hasCommittedTradeFunc = hasCommittedTrade;
            onSwapRequested = swapHandler;
            onClosedCallback = onClosed;
            selectedSide = -1;
            selectedSlot = -1;
            if (toastText != null)
            {
                toastText.text = string.Empty;
            }

            overlayRoot.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            overlayRoot.SetActive(false);
            Action cb = onClosedCallback;
            actorUnit = null;
            partnerUnit = null;
            onSwapRequested = null;
            onClosedCallback = null;
            hasCommittedTradeFunc = null;
            selectedSide = -1;
            selectedSlot = -1;
            cb?.Invoke();
        }

        public void HideImmediate()
        {
            actorUnit = null;
            partnerUnit = null;
            onSwapRequested = null;
            onClosedCallback = null;
            hasCommittedTradeFunc = null;
            selectedSide = -1;
            selectedSlot = -1;
            if (overlayRoot != null)
            {
                overlayRoot.SetActive(false);
            }
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            tradeCanvas = PrepUiTheme.CreateOverlayCanvas("BattleTradeCanvas", sortingOrder: 56);
            tradeCanvas.transform.SetParent(transform, false);
            RectTransform root = tradeCanvas.transform as RectTransform;

            RectTransform ov = PrepUiTheme.CreateRect("TradeOverlay", root);
            PrepUiTheme.Stretch(ov);
            overlayRoot = ov.gameObject;

            Image dim = ov.gameObject.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.04f, 0.07f, 0.62f);
            dim.raycastTarget = true;

            Image card = PrepUiTheme.CreatePanel("TradeCard", ov, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBright);
            card.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(860f, 520f);

            // Header
            TMP_Text kicker = PrepUiTheme.CreateText("Kicker", card.transform, "TRADE · 相邻物品交换", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            kicker.rectTransform.anchorMin = new Vector2(0f, 1f);
            kicker.rectTransform.anchorMax = new Vector2(0.6f, 1f);
            kicker.rectTransform.pivot = new Vector2(0f, 1f);
            kicker.rectTransform.anchoredPosition = new Vector2(26f, -18f);
            kicker.rectTransform.sizeDelta = new Vector2(0f, 20f);

            titleText = PrepUiTheme.CreateText("Title", card.transform, "", 22f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            titleText.richText = true;
            titleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleText.rectTransform.anchorMax = new Vector2(0.58f, 1f);
            titleText.rectTransform.pivot = new Vector2(0f, 1f);
            titleText.rectTransform.anchoredPosition = new Vector2(26f, -40f);
            titleText.rectTransform.sizeDelta = new Vector2(0f, 32f);

            // Lock status pill
            lockPillBg = PrepUiTheme.CreatePanel("LockPill", card.transform, new Color(0.08f, 0.22f, 0.30f, 0.85f), new Color(0.29f, 0.77f, 0.91f, 0.65f));
            lockPillOutline = lockPillBg.GetComponent<Outline>();
            lockPillBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            lockPillBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            lockPillBg.rectTransform.pivot = new Vector2(1f, 1f);
            lockPillBg.rectTransform.anchoredPosition = new Vector2(-26f, -34f);
            lockPillBg.rectTransform.sizeDelta = new Vector2(280f, 30f);
            lockPillText = PrepUiTheme.CreateText("Txt", lockPillBg.transform, "", 12.5f, new Color(0.62f, 0.90f, 0.98f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(lockPillText.rectTransform, 8f, 2f, 8f, 2f);

            Image divTop = PrepUiTheme.CreateDivider("TopDiv", card.transform, PrepUiTheme.GoldDim, 1.5f);
            divTop.rectTransform.anchorMin = new Vector2(0f, 1f);
            divTop.rectTransform.anchorMax = new Vector2(1f, 1f);
            divTop.rectTransform.pivot = new Vector2(0.5f, 1f);
            divTop.rectTransform.anchoredPosition = new Vector2(0f, -84f);
            divTop.rectTransform.sizeDelta = new Vector2(-52f, 1.5f);

            // Two columns
            BuildColumn(card.transform, "LeftCol", new Vector2(26f, -98f), out leftHeaderName, out leftHeaderSub, out leftCountText, out leftSlotsRoot);
            BuildColumn(card.transform, "RightCol", new Vector2(442f, -98f), out rightHeaderName, out rightHeaderSub, out rightCountText, out rightSlotsRoot);

            // Toast
            toastText = PrepUiTheme.CreateText("Toast", card.transform, "", 13.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            toastText.rectTransform.anchorMin = new Vector2(0f, 0f);
            toastText.rectTransform.anchorMax = new Vector2(1f, 0f);
            toastText.rectTransform.pivot = new Vector2(0.5f, 0f);
            toastText.rectTransform.anchoredPosition = new Vector2(0f, 70f);
            toastText.rectTransform.sizeDelta = new Vector2(-52f, 24f);

            // Footer
            Image divBot = PrepUiTheme.CreateDivider("BotDiv", card.transform, PrepUiTheme.GoldDim, 1.5f);
            divBot.rectTransform.anchorMin = new Vector2(0f, 0f);
            divBot.rectTransform.anchorMax = new Vector2(1f, 0f);
            divBot.rectTransform.pivot = new Vector2(0.5f, 0f);
            divBot.rectTransform.anchoredPosition = new Vector2(0f, 60f);
            divBot.rectTransform.sizeDelta = new Vector2(-52f, 1.5f);

            TMP_Text footerHint = PrepUiTheme.CreateText("Hint", card.transform, "点击物品选中 → 点击对方槽位互换 · 专属武器不可交换", 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            footerHint.rectTransform.anchorMin = new Vector2(0f, 0f);
            footerHint.rectTransform.anchorMax = new Vector2(0.58f, 0f);
            footerHint.rectTransform.pivot = new Vector2(0f, 0f);
            footerHint.rectTransform.anchoredPosition = new Vector2(26f, 14f);
            footerHint.rectTransform.sizeDelta = new Vector2(0f, 34f);

            closeButton = PrepUiTheme.CreateButton("DoneBtn", card.transform, "返回选人", 14.5f, new Color(0.42f, 0.31f, 0.08f, 0.98f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            closeButtonText = closeButton.GetComponentInChildren<TMP_Text>();
            var dr = (RectTransform)closeButton.transform;
            dr.anchorMin = new Vector2(1f, 0f);
            dr.anchorMax = new Vector2(1f, 0f);
            dr.pivot = new Vector2(1f, 0f);
            dr.anchoredPosition = new Vector2(-26f, 13f);
            dr.sizeDelta = new Vector2(210f, 36f);
            closeButton.onClick.AddListener(Close);

            overlayRoot.SetActive(false);
        }

        private static void BuildColumn(
            Transform parent,
            string name,
            Vector2 topLeftPos,
            out TMP_Text headerName,
            out TMP_Text headerSub,
            out TMP_Text countText,
            out Transform slotsRoot)
        {
            Image col = PrepUiTheme.CreatePanel(name, parent, new Color(0.024f, 0.045f, 0.078f, 0.85f), new Color(0.83f, 0.69f, 0.22f, 0.32f));
            col.rectTransform.anchorMin = new Vector2(0f, 1f);
            col.rectTransform.anchorMax = new Vector2(0f, 1f);
            col.rectTransform.pivot = new Vector2(0f, 1f);
            col.rectTransform.anchoredPosition = topLeftPos;
            col.rectTransform.sizeDelta = new Vector2(392f, 316f);

            headerName = PrepUiTheme.CreateText("Name", col.transform, "", 17f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            headerName.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerName.rectTransform.anchorMax = new Vector2(0.75f, 1f);
            headerName.rectTransform.pivot = new Vector2(0f, 1f);
            headerName.rectTransform.anchoredPosition = new Vector2(14f, -8f);
            headerName.rectTransform.sizeDelta = new Vector2(0f, 24f);

            headerSub = PrepUiTheme.CreateText("Sub", col.transform, "", 12.5f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            headerSub.rectTransform.anchorMin = new Vector2(0f, 1f);
            headerSub.rectTransform.anchorMax = new Vector2(0.8f, 1f);
            headerSub.rectTransform.pivot = new Vector2(0f, 1f);
            headerSub.rectTransform.anchoredPosition = new Vector2(14f, -31f);
            headerSub.rectTransform.sizeDelta = new Vector2(0f, 18f);

            countText = PrepUiTheme.CreateText("Count", col.transform, "0 / 5", 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            countText.rectTransform.anchorMin = new Vector2(1f, 1f);
            countText.rectTransform.anchorMax = new Vector2(1f, 1f);
            countText.rectTransform.pivot = new Vector2(1f, 1f);
            countText.rectTransform.anchoredPosition = new Vector2(-14f, -14f);
            countText.rectTransform.sizeDelta = new Vector2(56f, 22f);

            Image div = PrepUiTheme.CreateDivider("Div", col.transform, new Color(0.83f, 0.69f, 0.22f, 0.25f), 1f);
            div.rectTransform.anchorMin = new Vector2(0f, 1f);
            div.rectTransform.anchorMax = new Vector2(1f, 1f);
            div.rectTransform.pivot = new Vector2(0.5f, 1f);
            div.rectTransform.anchoredPosition = new Vector2(0f, -54f);
            div.rectTransform.sizeDelta = new Vector2(-24f, 1f);

            RectTransform list = PrepUiTheme.CreateRect("Slots", col.transform);
            list.anchorMin = new Vector2(0f, 0f);
            list.anchorMax = new Vector2(1f, 1f);
            list.offsetMin = new Vector2(12f, 10f);
            list.offsetMax = new Vector2(-12f, -62f);

            VerticalLayoutGroup vlg = list.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            slotsRoot = list;
        }

        private void Refresh()
        {
            for (int i = 0; i < spawnedSlots.Count; i++)
            {
                if (spawnedSlots[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(spawnedSlots[i]);
                    }
                    else
                    {
                        DestroyImmediate(spawnedSlots[i]);
                    }
                }
            }
            spawnedSlots.Clear();

            if (actorUnit == null || partnerUnit == null)
            {
                return;
            }

            BattleUnit partner = partnerUnit;
            titleText.text = $"{actorUnit.DisplayName} <color=#F3D57C>⇄</color> {partner.DisplayName}";

            bool committed = hasCommittedTradeFunc != null && hasCommittedTradeFunc();
            if (committed)
            {
                lockPillBg.color = new Color(0.32f, 0.23f, 0.06f, 0.90f);
                lockPillOutline.effectColor = AmberAccent;
                lockPillText.color = AmberAccent;
                lockPillText.text = "已发生交换 · 关闭后锁定移动取消";
                if (closeButtonText != null)
                {
                    closeButtonText.text = "完成交换（返回菜单）";
                }
            }
            else
            {
                lockPillBg.color = new Color(0.08f, 0.22f, 0.30f, 0.85f);
                lockPillOutline.effectColor = CyanAccent;
                lockPillText.color = new Color(0.62f, 0.90f, 0.98f, 1f);
                lockPillText.text = "未发生交换 · 可返回选人";
                if (closeButtonText != null)
                {
                    closeButtonText.text = "返回选人";
                }
            }

            leftHeaderName.text = actorUnit.DisplayName;
            leftHeaderSub.text = $"{(actorUnit.UnitClass != null ? actorUnit.UnitClass.DisplayName : string.Empty)}";
            leftCountText.text = $"{actorUnit.Inventory.Count} / {BattleUnit.MaxInventoryCapacity}";
            PopulateColumn(0, actorUnit, leftSlotsRoot);

            rightHeaderName.text = partner.DisplayName;
            rightHeaderSub.text = $"{(partner.UnitClass != null ? partner.UnitClass.DisplayName : string.Empty)}";
            rightCountText.text = $"{partner.Inventory.Count} / {BattleUnit.MaxInventoryCapacity}";
            PopulateColumn(1, partner, rightSlotsRoot);
        }

        private void PopulateColumn(int side, BattleUnit unit, Transform container)
        {
            for (int slot = 0; slot < BattleUnit.MaxInventoryCapacity; slot++)
            {
                int capturedSlot = slot;
                bool hasItem = slot < unit.Inventory.Count;
                InventoryItemEntry entry = hasItem ? unit.Inventory[slot] : default;
                bool isPrfLocked = hasItem && entry.Kind == BattleItemKind.Weapon && entry.Weapon != null && entry.Weapon.IsPersonal;
                bool isSelected = selectedSide == side && selectedSlot == slot;

                Color bgCol = isSelected ? SlotSelectedBg : (isPrfLocked ? SlotLockedBg : SlotBg);
                Color borderCol = isSelected ? CyanAccent : (isPrfLocked ? new Color(0.6f, 0.65f, 0.7f, 0.28f) : new Color(0.83f, 0.69f, 0.22f, 0.28f));

                Image row = PrepUiTheme.CreatePanel($"Slot_{side}_{slot}", container, bgCol, borderCol);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;

                Button btn = row.gameObject.AddComponent<Button>();
                btn.targetGraphic = row;
                btn.transition = Selectable.Transition.ColorTint;
                btn.onClick.AddListener(() => OnSlotClicked(side, capturedSlot, unit, hasItem, entry, isPrfLocked));

                if (!hasItem)
                {
                    TMP_Text emptyTxt = PrepUiTheme.CreateText("Empty", row.transform, $"{slot + 1}.  空槽位", 13f, new Color(0.32f, 0.39f, 0.48f, 1f), TextAlignmentOptions.MidlineLeft);
                    PrepUiTheme.Stretch(emptyTxt.rectTransform, 14f, 0f, 80f, 0f);
                    TMP_Text putHint = PrepUiTheme.CreateText("Put", row.transform, "可放入", 12f, new Color(0.32f, 0.39f, 0.48f, 1f), TextAlignmentOptions.MidlineRight);
                    putHint.rectTransform.anchorMin = new Vector2(1f, 0f);
                    putHint.rectTransform.anchorMax = new Vector2(1f, 1f);
                    putHint.rectTransform.offsetMin = new Vector2(-72f, 0f);
                    putHint.rectTransform.offsetMax = new Vector2(-12f, 0f);
                }
                else
                {
                    string itemName = entry.Kind == BattleItemKind.Weapon ? entry.Weapon.DisplayName : entry.Consumable.DisplayName;
                    string meta = entry.Kind == BattleItemKind.Weapon
                        ? $"威力{entry.Weapon.Might} · 射{entry.Weapon.MinRange}-{entry.Weapon.MaxRange}"
                        : $"剩余 {entry.RemainingUses}/{entry.Consumable.MaxUses} 次";

                    TMP_Text mainTxt = PrepUiTheme.CreateText("Main", row.transform, $"{slot + 1}.  {itemName}", 14f, isPrfLocked ? PrepUiTheme.TextSecondary : Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                    mainTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
                    mainTxt.rectTransform.anchorMax = new Vector2(0.56f, 1f);
                    mainTxt.rectTransform.offsetMin = new Vector2(12f, 0f);
                    mainTxt.rectTransform.offsetMax = Vector2.zero;

                    TMP_Text metaTxt = PrepUiTheme.CreateText("Meta", row.transform, meta, 12f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
                    metaTxt.rectTransform.anchorMin = new Vector2(0.52f, 0f);
                    metaTxt.rectTransform.anchorMax = new Vector2(0.82f, 1f);
                    metaTxt.rectTransform.offsetMin = Vector2.zero;
                    metaTxt.rectTransform.offsetMax = Vector2.zero;

                    string badgeText = string.Empty;
                    Color badgeCol = CyanAccent;
                    if (isPrfLocked)
                    {
                        badgeText = "专属锁";
                        badgeCol = AmberAccent;
                    }
                    else if (entry.Kind == BattleItemKind.Weapon && slot == unit.EquippedWeaponIndex)
                    {
                        badgeText = "装备中";
                        badgeCol = CyanAccent;
                    }
                    else if (entry.Kind == BattleItemKind.Weapon && !unit.CanEquipWeapon(entry.Weapon))
                    {
                        badgeText = "代持";
                        badgeCol = AmberAccent;
                    }

                    if (!string.IsNullOrEmpty(badgeText))
                    {
                        TMP_Text badge = PrepUiTheme.CreateText("Badge", row.transform, badgeText, 12f, badgeCol, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
                        badge.rectTransform.anchorMin = new Vector2(0.80f, 0f);
                        badge.rectTransform.anchorMax = new Vector2(1f, 1f);
                        badge.rectTransform.offsetMin = Vector2.zero;
                        badge.rectTransform.offsetMax = new Vector2(-12f, 0f);
                    }
                }

                spawnedSlots.Add(row.gameObject);
            }
        }

        private void OnSlotClicked(int side, int slot, BattleUnit unit, bool hasItem, InventoryItemEntry entry, bool isPrfLocked)
        {
            if (isPrfLocked)
            {
                ShowToast($"⚠ 「{entry.Weapon.DisplayName}」为角色专属武器，不可交换。", RoseAccent);
                return;
            }

            if (selectedSide < 0)
            {
                if (!hasItem)
                {
                    return;
                }

                selectedSide = side;
                selectedSlot = slot;
                string name = entry.Kind == BattleItemKind.Weapon ? entry.Weapon.DisplayName : entry.Consumable.DisplayName;
                ShowToast($"已选中「{name}」，请点击另一侧槽位完成交换。", CyanAccent);
                Refresh();
                return;
            }

            if (selectedSide == side && selectedSlot == slot)
            {
                selectedSide = -1;
                selectedSlot = -1;
                ShowToast(string.Empty, PrepUiTheme.GoldBright);
                Refresh();
                return;
            }

            if (selectedSide == side)
            {
                if (hasItem)
                {
                    selectedSlot = slot;
                    string name = entry.Kind == BattleItemKind.Weapon ? entry.Weapon.DisplayName : entry.Consumable.DisplayName;
                    ShowToast($"已切换选中「{name}」，请点击对方槽位。", CyanAccent);
                    Refresh();
                }
                return;
            }

            int actorSlot = selectedSide == 0 ? selectedSlot : slot;
            int partnerSlot = selectedSide == 1 ? selectedSlot : slot;
            BattleUnit partner = partnerUnit;
            if (partner == null)
            {
                return;
            }

            string msg = string.Empty;
            bool swapped = onSwapRequested != null && onSwapRequested(partner, actorSlot, partnerSlot, out msg);
            if (!IsOpen) return; // Movement may have hit a trap and ended the action.
            if (swapped)
            {
                selectedSide = -1;
                selectedSlot = -1;
                ShowToast(string.IsNullOrEmpty(msg) ? "交换完成，双方主手装备已自动重算。" : msg, EmeraldAccent);
                Refresh();
            }
            else
            {
                ShowToast(string.IsNullOrEmpty(msg) ? "无法完成该交换。" : msg, RoseAccent);
            }
        }

        private void ShowToast(string msg, Color color)
        {
            if (toastText == null) return;
            toastText.text = msg ?? string.Empty;
            toastText.color = color;
        }
    }
}
