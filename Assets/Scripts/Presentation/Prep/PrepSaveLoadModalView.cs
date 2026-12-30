using System;
using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    internal static class PanelNavigation
    {
        // Match CampaignOverlay's optional Input System support. Legacy axes only expose the stick.
        private static readonly Func<object> CurrentPad = (Func<object>)Type
            .GetType("UnityEngine.InputSystem.Gamepad, Unity.InputSystem")?
            .GetProperty("current")?.GetGetMethod()?.CreateDelegate(typeof(Func<object>));
        private static object pad;
        private static Func<Vector2> readDpad;

        private static bool DpadPressed()
        {
            var device = CurrentPad?.Invoke();
            if (device != pad)
            {
                pad = device;
                var control = pad?.GetType().GetProperty("dpad")?.GetValue(pad);
                var read = control?.GetType().GetMethod("ReadValue", Type.EmptyTypes);
                readDpad = (Func<Vector2>)read?.CreateDelegate(typeof(Func<Vector2>), control);
            }
            return readDpad != null && readDpad() != Vector2.zero;
        }

        internal static int RecoveryIndex(IList<Button> choices)
        {
            var events = EventSystem.current;
            if (events == null) return -1;
            var selected = events.currentSelectedGameObject;
            if (selected != null && selected.activeInHierarchy &&
                selected.TryGetComponent<Selectable>(out var activeSelectable) &&
                activeSelectable.isActiveAndEnabled && activeSelectable.IsInteractable())
            {
                return -1;
            }
            int first = -1;
            for (int i = 0; i < choices.Count; i++)
            {
                var button = choices[i];
                if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) continue;
                if (first < 0) first = i;
            }
            if (first >= 0 && (Mathf.Abs(Input.GetAxisRaw("Horizontal")) > .55f ||
                Mathf.Abs(Input.GetAxisRaw("Vertical")) > .55f || Input.GetButtonDown("Submit") ||
                DpadPressed())) return first;
            return -1;
        }
    }

    /// <summary>
    /// Save / Load modal with 1 Auto-save slot (slot 0) and 3 Manual save slots (slots 1..3),
    /// plus a button to start a fresh Chapter 1 campaign.
    /// </summary>
    public sealed class PrepSaveLoadModalView : MonoBehaviour
    {
        private bool isBuilt;
        private Func<CampaignProgressState> getCampaignFunc;
        private Action<CampaignProgressState, string> onLoadedCallback;
        private Action onNewCampaignCallback;
        private TMP_Text toastText, title;
        private Button newGameBtn, closeBtn;
        private Action<CampaignProgressState, SaveSlotSummary> loadOnly;
        private Action onClosed;
        private Action<int> saved;
        internal readonly List<Button> Choices = new List<Button>();
        internal int DefaultChoice { get; private set; }
        internal Action ChoicesChanged;
        private Button cancelOverwrite, confirmOverwrite;
        private int pendingSlot = -1;
        private Transform slotsRoot;
        private readonly List<GameObject> spawnedSlots = new List<GameObject>();

        public bool IsOpen => gameObject.activeSelf;

        // CampaignOverlay handles submit in LateUpdate. Reset its index before it can invoke a stale choice.
        private void Update()
        {
            if (ChoicesChanged == null) return;
            int index = PanelNavigation.RecoveryIndex(Choices);
            if (index >= 0) FocusChoices(index);
        }

        private void LateUpdate()
        {
            if (ChoicesChanged != null) return;
            int index = PanelNavigation.RecoveryIndex(Choices);
            if (index >= 0) Choices[index].Select();
        }

        public void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            RectTransform root = transform as RectTransform;
            if (root == null)
            {
                return;
            }

            PrepUiTheme.Stretch(root);
            Image dim = PrepUiTheme.CreatePanel("Backdrop", root, new Color(0.02f, 0.04f, 0.08f, 0.72f));
            PrepUiTheme.Stretch(dim.rectTransform);

            Image card = PrepUiTheme.CreatePanel("ModalCard", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBright);
            card.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(780f, 540f);

            title = PrepUiTheme.CreateText("Title", card.transform, "▌ 战役存档 / 读档", 24f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(0.7f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(24f, -18f);
            title.rectTransform.sizeDelta = new Vector2(0f, 34f);

            closeBtn = PrepUiTheme.CreateButton("CloseBtn", card.transform, "关闭 [Esc]", 14f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, PrepUiTheme.GoldDim);
            var cr = (RectTransform)closeBtn.transform;
            cr.anchorMin = new Vector2(1f, 1f);
            cr.anchorMax = new Vector2(1f, 1f);
            cr.pivot = new Vector2(1f, 1f);
            cr.anchoredPosition = new Vector2(-22f, -18f);
            cr.sizeDelta = new Vector2(118f, 34f);
            closeBtn.onClick.AddListener(Close);

            toastText = PrepUiTheme.CreateText("Toast", card.transform, string.Empty, 14f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            toastText.rectTransform.anchorMin = new Vector2(0f, 1f);
            toastText.rectTransform.anchorMax = new Vector2(1f, 1f);
            toastText.rectTransform.pivot = new Vector2(0.5f, 1f);
            toastText.rectTransform.anchoredPosition = new Vector2(0f, -58f);
            toastText.rectTransform.sizeDelta = new Vector2(-48f, 24f);

            RectTransform listRect = PrepUiTheme.CreateRect("Slots", card.transform);
            listRect.anchorMin = new Vector2(0f, 0f);
            listRect.anchorMax = new Vector2(1f, 1f);
            listRect.offsetMin = new Vector2(24f, 82f);
            listRect.offsetMax = new Vector2(-24f, -92f);

            VerticalLayoutGroup vlg = listRect.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            slotsRoot = listRect;
            cancelOverwrite = CampaignUi.Choice(card.transform, "取消", -150, 0, 250, 60, CancelOverwrite);
            confirmOverwrite = CampaignUi.Choice(card.transform, "确认覆盖", 150, 0, 250, 60, () =>
            {
                if (pendingSlot > 0) Save(pendingSlot);
            });

            newGameBtn = PrepUiTheme.CreateButton("NewCampaignBtn", card.transform, "重开第 1 章新档（不清除已存槽位）", 15f, PrepUiTheme.InkBgDark, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
            var nr = (RectTransform)newGameBtn.transform;
            nr.anchorMin = new Vector2(0.5f, 0f);
            nr.anchorMax = new Vector2(0.5f, 0f);
            nr.pivot = new Vector2(0.5f, 0f);
            nr.anchoredPosition = new Vector2(0f, 20f);
            nr.sizeDelta = new Vector2(380f, 44f);
            newGameBtn.onClick.AddListener(() =>
            {
                onNewCampaignCallback?.Invoke();
            });
        }

        public void Open(
            Func<CampaignProgressState> getCampaign,
            Action<CampaignProgressState, string> onLoaded,
            Action onNewCampaign, Action closed = null)
        {
            EnsureBuilt();
            loadOnly = null;
            saved = null;
            onClosed = closed;
            getCampaignFunc = getCampaign;
            onLoadedCallback = onLoaded;
            onNewCampaignCallback = onNewCampaign;
            Display("◆ 战役存档 / 读档");
        }

        public void OpenLoadOnly(Action<CampaignProgressState, SaveSlotSummary> onLoaded, Action onClosed = null)
        {
            EnsureBuilt();
            loadOnly = onLoaded ?? throw new ArgumentNullException(nameof(onLoaded));
            saved = null;
            this.onClosed = onClosed;
            Display("◆ 读取存档");
        }

        internal void OpenSaveOnly(Func<CampaignProgressState> campaign, Action<int> onSaved, Action closed)
        {
            EnsureBuilt();
            getCampaignFunc = campaign;
            saved = onSaved ?? throw new ArgumentNullException(nameof(onSaved));
            loadOnly = null;
            onClosed = closed;
            Display("◆ 保存通关档案");
        }

        private void Display(string heading)
        {
            title.text = heading;
            newGameBtn.gameObject.SetActive(loadOnly == null && saved == null);
            if (toastText != null) toastText.text = string.Empty;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            RefreshSlots();
        }

        public void Close()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            var callback = onClosed;
            onClosed = null;
            callback?.Invoke();
        }

        private void RefreshSlots()
        {
            pendingSlot = -1;
            cancelOverwrite.gameObject.SetActive(false);
            confirmOverwrite.gameObject.SetActive(false);
            slotsRoot.gameObject.SetActive(true);
            newGameBtn.gameObject.SetActive(loadOnly == null && saved == null);
            Choices.Clear();
            int firstSave = -1, firstEmpty = -1;
            foreach (var row in spawnedSlots) row.SetActive(false);
            PrepUnitPanelCommon.ClearList(spawnedSlots);
            for (int slot = 0; slot < CampaignSaveStore.TotalSlotCount; slot++)
            {
                int slotIdx = slot;
                bool isAuto = slot == CampaignSaveStore.AutoSaveSlot;
                bool occupied = CampaignSaveStore.HasSave(slotIdx);
                bool exists = CampaignSaveStore.TryLoadSlot(slotIdx, out _, out SaveSlotSummary sum);

                Image row = PrepUiTheme.CreatePanel(
                    $"SaveSlot_{slot}",
                    slotsRoot,
                    isAuto ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow,
                    exists ? PrepUiTheme.GoldBorder : PrepUiTheme.GoldDim);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;

                string slotTitle = isAuto ? "自动存档" : $"手动槽位 {slotIdx}";
                if (exists && SaveSlotSelector.TryParseTimestamp(sum.SavedAtUtc, out var stamp))
                    slotTitle += $"    {stamp.LocalDateTime:yyyy-MM-dd HH:mm}";
                string detail = exists
                    ? $"第{sum.StageId}章  ·  {sum.DifficultyName}  ·  {sum.Gold} G  ·  总回合 {sum.TotalTurns}"
                    : occupied ? "[损坏存档]" : "空槽位";

                TMP_Text t = PrepUiTheme.CreateText("Title", row.transform, slotTitle, 17f, isAuto ? PrepUiTheme.GoldBright : PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                t.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                t.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                t.rectTransform.offsetMin = new Vector2(16f, 4f);
                t.rectTransform.offsetMax = new Vector2(-280f, 26f);

                t.enableAutoSizing = true;
                t.fontSizeMin = 12;
                t.fontSizeMax = 17;
                t.rectTransform.offsetMax = new Vector2(-390f, 26f);

                TMP_Text d = PrepUiTheme.CreateText("Detail", row.transform, detail, 13f, exists ? PrepUiTheme.TextSecondary : PrepUiTheme.TextMuted, TextAlignmentOptions.Left);
                d.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                d.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                d.rectTransform.offsetMin = new Vector2(16f, -24f);
                d.rectTransform.offsetMax = new Vector2(-280f, 2f);
                d.enableAutoSizing = true;
                d.fontSizeMin = 11;
                d.fontSizeMax = 15;

                if (exists && sum.IsCampaignCleared)
                {
                    var badge = PrepUiTheme.CreateText("Cleared", row.transform, "★已通关", 16, PrepUiTheme.GoldBright);
                    CampaignUi.Place(badge.rectTransform, .5f, .5f, 35, 15, 100, 26);
                }
                spawnedSlots.Add(row.gameObject);
                if (!isAuto && loadOnly == null)
                {
                    Button saveBtn = PrepUiTheme.CreateButton("Save", row.transform, "保存", 13f, new Color(0.42f, 0.31f, 0.10f, 0.96f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
                    PrepUnitPanelCommon.PlaceRightSmallBtn(saveBtn, saved == null ? -184f : -16f, saved == null ? 78f : 108f, 36f);
                    if (firstSave < 0) firstSave = Choices.Count;
                    if (!occupied && firstEmpty < 0) firstEmpty = Choices.Count;
                    Choices.Add(saveBtn);
                    saveBtn.onClick.AddListener(() => RequestSave(slotIdx));
                }

                if (saved != null) continue;
                Button loadBtn = PrepUiTheme.CreateButton("Load", row.transform, "读取", 13f, PrepUiTheme.InkBgDark, exists ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextMuted, exists ? PrepUiTheme.SuccessGreen : PrepUiTheme.GoldDim);
                PrepUnitPanelCommon.PlaceRightSmallBtn(loadBtn, loadOnly == null ? -96f : -16f, loadOnly == null ? 78f : 108f, 36f);
                loadBtn.interactable = exists;
                if (exists) Choices.Add(loadBtn);
                loadBtn.onClick.AddListener(() =>
                {
                    if (CampaignSaveStore.TryLoadSlot(slotIdx, out CampaignProgressState loaded, out SaveSlotSummary loadedSum))
                    {
                        if (loadOnly != null) loadOnly(loaded, loadedSum);
                        else onLoadedCallback?.Invoke(loaded, $"已读取「{loadedSum.StageName}」。");
                    }
                    else
                    {
                        PrepUnitPanelCommon.ShowToast(toastText, "读取存档失败（可能已损坏）。", isError: true);
                    }
                });

                if (loadOnly != null) continue;
                Button delBtn = PrepUiTheme.CreateButton("Del", row.transform, "清空", 13f, PrepUiTheme.InkBgDark, exists ? PrepUiTheme.ErrorRed : PrepUiTheme.TextMuted, exists ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldDim);
                PrepUnitPanelCommon.PlaceRightSmallBtn(delBtn, -12f, 74f, 34f);
                delBtn.interactable = occupied;
                if (occupied) Choices.Add(delBtn);
                delBtn.onClick.AddListener(() =>
                {
                    if (!CampaignSaveStore.DeleteSlot(slotIdx))
                    {
                        ShowError($"删除{slotTitle}失败。");
                        return;
                    }
                    PrepUnitPanelCommon.ShowToast(toastText, $"已清空{slotTitle}。");
                    RefreshSlots();
                });
            }
            if (newGameBtn.gameObject.activeSelf) Choices.Add(newGameBtn);
            Choices.Add(closeBtn);
            FocusChoices(firstEmpty >= 0 ? firstEmpty : Mathf.Max(0, firstSave));
        }

        internal void ShowError(string message) => PrepUnitPanelCommon.ShowToast(toastText, message, isError: true);

        private void FocusChoices(int index)
        {
            DefaultChoice = index;
            CampaignUi.LinkButtons(Choices);
            Choices[index].Select();
            ChoicesChanged?.Invoke();
        }

        private void RequestSave(int slot)
        {
            if (!CampaignSaveStore.HasSave(slot))
            {
                Save(slot);
                return;
            }
            pendingSlot = slot;
            slotsRoot.gameObject.SetActive(false);
            newGameBtn.gameObject.SetActive(false);
            cancelOverwrite.gameObject.SetActive(true);
            confirmOverwrite.gameObject.SetActive(true);
            toastText.color = PrepUiTheme.GoldBright;
            toastText.text = $"覆盖手动槽位 {slot} 的存档？原存档将丢失。";
            Choices.Clear();
            Choices.Add(cancelOverwrite);
            Choices.Add(confirmOverwrite);
            Choices.Add(closeBtn);
            FocusChoices(0);
        }

        private void CancelOverwrite()
        {
            toastText.text = string.Empty;
            RefreshSlots();
        }

        private void Save(int slot)
        {
            if (!CampaignSaveStore.SaveSlot(slot, getCampaignFunc?.Invoke()))
            {
                ShowError("保存失败。");
                return;
            }
            if (saved != null)
            {
                var notify = saved;
                Close();
                notify(slot);
                return;
            }
            PrepUnitPanelCommon.ShowToast(toastText, $"已保存至手动槽位 {slot}。");
            RefreshSlots();
        }
    }
}
