using System;
using System.Collections.Generic;
using FE.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Redesigned Fire Emblem (Engage / Three Houses)-style right-docked Rewind Chronology Rail
    /// (sortingOrder = 55) leaving ~75% of the live HD-2D battlefield unobstructed for real-time
    /// snapshot preview as the player scrubs nodes.
    ///
    /// Strictly chronological (oldest at top, latest at bottom).
    /// Displays ONLY the two user-specified playable entry categories:
    /// 1) Card play (CommanderTactic)
    /// 2) Complete Unit Action (Attack / UnitSkill / UseItem / Wait; Trade merges cleanly inside)
    /// Plus turn phase anchors and non-selectable crimson enemy-phase reference rows.
    /// </summary>
    public class BattleHistoryView : MonoBehaviour
    {
        private sealed class RowModel
        {
            public bool IsSelectable;
            public bool IsLiveAnchor;
            public int HistoryIndex;
            public string PreviewBannerText;
            public string ConfirmTargetLabel;
            public GameObject Go;
            public Image Bg;
            public Outline Border;
            public Color BaseBg;
            public Color BaseBorder;
            public GameObject Caret;
        }

        private static readonly Color RailBg = new Color(0.032f, 0.055f, 0.088f, 0.97f);
        private static readonly Color RowNormalBg = new Color(0.045f, 0.082f, 0.138f, 0.92f);
        private static readonly Color RowSelectedBg = new Color(0.18f, 0.16f, 0.08f, 0.96f);
        private static readonly Color PhaseBg = new Color(0.05f, 0.12f, 0.19f, 0.92f);
        private static readonly Color EnemyBg = new Color(0.24f, 0.06f, 0.09f, 0.56f);
        private static readonly Color CyanAccent = new Color(0.286f, 0.773f, 0.910f, 1f);
        private static readonly Color EmeraldAccent = new Color(0.36f, 0.84f, 0.54f, 1f);
        private static readonly Color RoseAccent = new Color(0.94f, 0.36f, 0.36f, 1f);

        // Legacy serialized fields kept so existing BattleProto.unity references never break
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private RectTransform content;
        [SerializeField] private BattleHistoryEntryView entryPrefab;
        [SerializeField] private BattleHistoryButtonView confirmButton;
        [SerializeField] private BattleHistoryButtonView cancelButton;
        [SerializeField] private TMP_Text emptyHint;

        private Canvas railCanvas;
        private GameObject railRoot;
        private TMP_Text previewBannerLabel;
        private TMP_Text chargeBadgeText;
        private Image chargeBadgeBg;
        private Outline chargeBadgeOutline;
        private ScrollRect scrollRect;
        private RectTransform listContent;
        private GameObject emptyWarnRoot;
        private Button modernConfirmBtn;
        private TMP_Text modernConfirmLabel;
        private Button modernCancelBtn;
        private bool isModernBuilt;

        private readonly List<RowModel> rows = new List<RowModel>();
        private readonly List<int> selectableRowIndices = new List<int>();
        private int selectedSelectablePos = -1;
        private int remainingRewinds = -1;
        private int maxRewinds = -1;

        public event Action<int> EntrySelected;
        public event Action LiveStateSelected;
        public event Action ConfirmRequested;
        public event Action CancelRequested;

        public int SelectedIndex => selectedSelectablePos;
        public int SelectedHistoryIndex
        {
            get
            {
                if (selectedSelectablePos < 0 || selectedSelectablePos >= selectableRowIndices.Count)
                {
                    return -1;
                }

                RowModel m = rows[selectableRowIndices[selectedSelectablePos]];
                return m.IsLiveAnchor ? -1 : m.HistoryIndex;
            }
        }

        private void Awake()
        {
            // Hide legacy scene-baked history panel cleanly without editing BattleProto.unity
            canvasGroup ??= GetComponent<CanvasGroup>();
            HideLegacyPanel();
            Hide();
        }

        public void Show(
            IReadOnlyList<BattleHistoryEntry> entries,
            BattleContext context)
        {
            Show(entries, context, remaining: -1, max: -1);
        }

        public void Show(
            IReadOnlyList<BattleHistoryEntry> entries,
            BattleContext context,
            int remaining,
            int max)
        {
            EnsureModernBuilt();
            HideLegacyPanel();
            remainingRewinds = remaining;
            maxRewinds = max;
            ClearRows();

            // Charge badge
            bool unlimited = max < 0;
            bool hasCharges = unlimited || remaining > 0;
            if (chargeBadgeText != null)
            {
                chargeBadgeText.text = unlimited ? "∞" : $"剩 {remaining} / {max}";
                chargeBadgeText.color = hasCharges ? PrepUiTheme.GoldBright : RoseAccent;
            }
            if (chargeBadgeBg != null)
            {
                chargeBadgeBg.color = hasCharges
                    ? new Color(0.28f, 0.22f, 0.06f, 0.85f)
                    : new Color(0.32f, 0.08f, 0.11f, 0.88f);
            }
            if (chargeBadgeOutline != null)
            {
                chargeBadgeOutline.effectColor = hasCharges ? PrepUiTheme.GoldBright : RoseAccent;
            }
            if (emptyWarnRoot != null)
            {
                emptyWarnRoot.SetActive(!hasCharges);
            }

            // Build strict chronological Fire Emblem timeline (oldest top, latest bottom)
            int stepCounter = 0;
            int lastPlayerTurnHeader = -1;
            int lastEnemyTurnHeader = -1;

            if (entries != null && context != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    BattleHistoryEntry entry = entries[i];
                    if (entry == null || entry.BeforeState == null)
                    {
                        continue;
                    }

                    bool isEnemyPhaseEntry = entry.BeforeState.Phase == BattlePhase.EnemyPhase;

                    if (isEnemyPhaseEntry)
                    {
                        if (entry.Kind == BattleHistoryKind.UnitAction)
                        {
                            if (lastEnemyTurnHeader != entry.TurnNumber)
                            {
                                lastEnemyTurnHeader = entry.TurnNumber;
                                AddDividerRow($"◆ 第 {entry.TurnNumber} 回合 · 敌方阶段", "只读", isEnemy: true);
                            }

                            AddEnemyReferenceRow(entry, context);
                        }
                        continue;
                    }

                    // Player phase turn start ribbon (attached to the first player entry of that turn)
                    if (lastPlayerTurnHeader != entry.TurnNumber && entry.Kind != BattleHistoryKind.PhaseTransition)
                    {
                        lastPlayerTurnHeader = entry.TurnNumber;
                        AddPhaseAnchorRow(
                            $"◆ 第 {entry.TurnNumber} 回合 · 我方阶段开始",
                            $"第 {entry.TurnNumber} 回合 · 我方阶段开始",
                            $"第 {entry.TurnNumber} 回合开始",
                            i,
                            isTransition: false);
                    }

                    if (entry.Kind == BattleHistoryKind.PhaseTransition &&
                        entry.PhaseTransition.HasValue &&
                        entry.PhaseTransition.Value.NewPhase == BattlePhase.EnemyPhase)
                    {
                        AddPhaseAnchorRow(
                            $"◆ 第 {entry.TurnNumber} 回合 · 我方阶段结束",
                            $"第 {entry.TurnNumber} 回合 · 我方阶段结束前",
                            $"第 {entry.TurnNumber} 回合结束",
                            i,
                            isTransition: true);
                        continue;
                    }

                    if (entry.Kind == BattleHistoryKind.CardPlay || entry.Kind == BattleHistoryKind.UnitAction)
                    {
                        stepCounter++;
                        AddPlayerActionRow(stepCounter, i, entry, context);
                    }
                }
            }

            // Bottom anchor: live current state
            AddLiveAnchorRow();

            railRoot.SetActive(true);
            Canvas.ForceUpdateCanvases();

            // Default highlight: last selectable rewind node (or live anchor if no actions yet)
            if (selectableRowIndices.Count >= 2)
            {
                SelectSelectablePos(selectableRowIndices.Count - 2, emitPreview: true);
            }
            else if (selectableRowIndices.Count == 1)
            {
                SelectSelectablePos(0, emitPreview: true);
            }

            ScrollToBottom();
        }

        public void Hide()
        {
            HideLegacyPanel();
            if (railRoot != null)
            {
                railRoot.SetActive(false);
            }
        }

        public void Scroll(float delta)
        {
            if (scrollRect == null || listContent == null)
            {
                return;
            }

            float maxOffset = Mathf.Max(0f, listContent.rect.height - scrollRect.viewport.rect.height);
            if (maxOffset <= 0.1f)
            {
                return;
            }

            float curY = listContent.anchoredPosition.y;
            listContent.anchoredPosition = new Vector2(listContent.anchoredPosition.x, Mathf.Clamp(curY - delta, 0f, maxOffset));
        }

        public void SelectPrevious()
        {
            if (selectableRowIndices.Count == 0) return;
            SelectSelectablePos(Mathf.Clamp(selectedSelectablePos - 1, 0, selectableRowIndices.Count - 1), emitPreview: true);
        }

        public void SelectNext()
        {
            if (selectableRowIndices.Count == 0) return;
            SelectSelectablePos(Mathf.Clamp(selectedSelectablePos + 1, 0, selectableRowIndices.Count - 1), emitPreview: true);
        }

        public void ConfirmSelection()
        {
            OnConfirmClicked();
        }

        public void Cancel()
        {
            CancelRequested?.Invoke();
        }

        private void EnsureModernBuilt()
        {
            if (isModernBuilt)
            {
                return;
            }

            isModernBuilt = true;
            railCanvas = PrepUiTheme.CreateOverlayCanvas("BattleRewindRailCanvas", sortingOrder: 55);
            CanvasGroup railGroup = railCanvas.gameObject.GetComponent<CanvasGroup>();
            if (railGroup == null)
            {
                railGroup = railCanvas.gameObject.AddComponent<CanvasGroup>();
            }
            railGroup.ignoreParentGroups = true;
            railGroup.alpha = 1f;
            railGroup.interactable = true;
            railGroup.blocksRaycasts = true;
            RectTransform root = railCanvas.transform as RectTransform;

            RectTransform fullRoot = PrepUiTheme.CreateRect("RewindRailRoot", root);
            PrepUiTheme.Stretch(fullRoot);
            railRoot = fullRoot.gameObject;

            // Subtle time-preview tint pill in top-left (leaves entire battlefield unobstructed!)
            Image banner = PrepUiTheme.CreatePanel("PreviewBanner", fullRoot, new Color(0.035f, 0.06f, 0.10f, 0.90f), PrepUiTheme.GoldBorder);
            banner.rectTransform.anchorMin = new Vector2(0f, 1f);
            banner.rectTransform.anchorMax = new Vector2(0f, 1f);
            banner.rectTransform.pivot = new Vector2(0f, 1f);
            banner.rectTransform.anchoredPosition = new Vector2(22f, -20f);
            banner.rectTransform.sizeDelta = new Vector2(420f, 38f);
            previewBannerLabel = PrepUiTheme.CreateText("Txt", banner.transform, "时光预览", 14.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            PrepUiTheme.Stretch(previewBannerLabel.rectTransform, 14f, 2f, 14f, 2f);

            // Subtle RNG integrity hint bottom-left
            Image rngNote = PrepUiTheme.CreatePanel("RngNote", fullRoot, new Color(0.03f, 0.05f, 0.09f, 0.78f), new Color(0.83f, 0.69f, 0.22f, 0.35f));
            rngNote.rectTransform.anchorMin = new Vector2(0f, 0f);
            rngNote.rectTransform.anchorMax = new Vector2(0f, 0f);
            rngNote.rectTransform.pivot = new Vector2(0f, 0f);
            rngNote.rectTransform.anchoredPosition = new Vector2(22f, 20f);
            rngNote.rectTransform.sizeDelta = new Vector2(486f, 32f);
            TMP_Text rngTxt = PrepUiTheme.CreateText("Txt", rngNote.transform, "提示：回溯严格倒带随机种子（相同行动结果不变，需调整顺序）", 12.5f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            PrepUiTheme.Stretch(rngTxt.rectTransform, 12f, 2f, 12f, 2f);

            // Right-docked Chronology Rail (440px wide out of 1920 -> ~23% width!)
            Image rail = PrepUiTheme.CreatePanel("RightChronologyRail", fullRoot, RailBg, PrepUiTheme.GoldBorder);
            rail.rectTransform.anchorMin = new Vector2(1f, 0f);
            rail.rectTransform.anchorMax = new Vector2(1f, 1f);
            rail.rectTransform.pivot = new Vector2(1f, 0.5f);
            rail.rectTransform.anchoredPosition = Vector2.zero;
            rail.rectTransform.sizeDelta = new Vector2(440f, 0f);

            // Rail Header
            TMP_Text title = PrepUiTheme.CreateText("Title", rail.transform, "▌ 时光回溯 [R]", 19f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(0.72f, 1f);
            title.rectTransform.pivot = new Vector2(0f, 1f);
            title.rectTransform.anchoredPosition = new Vector2(20f, -14f);
            title.rectTransform.sizeDelta = new Vector2(0f, 28f);

            TMP_Text sub = PrepUiTheme.CreateText("Sub", rail.transform, "选中节点实时预览「该步之前」· 最早在顶，最新在底", 12f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            sub.rectTransform.anchorMin = new Vector2(0f, 1f);
            sub.rectTransform.anchorMax = new Vector2(0.95f, 1f);
            sub.rectTransform.pivot = new Vector2(0f, 1f);
            sub.rectTransform.anchoredPosition = new Vector2(20f, -44f);
            sub.rectTransform.sizeDelta = new Vector2(0f, 20f);

            chargeBadgeBg = PrepUiTheme.CreatePanel("ChargeBadge", rail.transform, new Color(0.28f, 0.22f, 0.06f, 0.85f), PrepUiTheme.GoldBright);
            chargeBadgeOutline = chargeBadgeBg.GetComponent<Outline>();
            chargeBadgeBg.rectTransform.anchorMin = new Vector2(1f, 1f);
            chargeBadgeBg.rectTransform.anchorMax = new Vector2(1f, 1f);
            chargeBadgeBg.rectTransform.pivot = new Vector2(1f, 1f);
            chargeBadgeBg.rectTransform.anchoredPosition = new Vector2(-18f, -14f);
            chargeBadgeBg.rectTransform.sizeDelta = new Vector2(96f, 28f);
            chargeBadgeText = PrepUiTheme.CreateText("Val", chargeBadgeBg.transform, "剩 3 / 3", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(chargeBadgeText.rectTransform, 4f, 1f, 4f, 1f);

            Image hDiv = PrepUiTheme.CreateDivider("HeaderDiv", rail.transform, PrepUiTheme.GoldDim, 1.5f);
            hDiv.rectTransform.anchorMin = new Vector2(0f, 1f);
            hDiv.rectTransform.anchorMax = new Vector2(1f, 1f);
            hDiv.rectTransform.pivot = new Vector2(0.5f, 1f);
            hDiv.rectTransform.anchoredPosition = new Vector2(0f, -72f);
            hDiv.rectTransform.sizeDelta = new Vector2(0f, 1.5f);

            // Scrollable Timeline List
            RectTransform scrollGo = PrepUiTheme.CreateRect("TimelineScroll", rail.transform);
            scrollGo.anchorMin = new Vector2(0f, 0f);
            scrollGo.anchorMax = new Vector2(1f, 1f);
            scrollGo.offsetMin = new Vector2(0f, 134f);
            scrollGo.offsetMax = new Vector2(0f, -76f);
            scrollRect = scrollGo.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 28f;

            RectTransform vp = PrepUiTheme.CreateRect("Viewport", scrollGo);
            PrepUiTheme.Stretch(vp);
            vp.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
            vp.gameObject.AddComponent<RectMask2D>();
            scrollRect.viewport = vp;

            listContent = PrepUiTheme.CreateRect("Content", vp);
            listContent.anchorMin = new Vector2(0f, 1f);
            listContent.anchorMax = new Vector2(1f, 1f);
            listContent.pivot = new Vector2(0.5f, 1f);
            listContent.anchoredPosition = Vector2.zero;
            listContent.sizeDelta = new Vector2(0f, 0f);
            VerticalLayoutGroup vlg = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(14, 14, 10, 12);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            ContentSizeFitter csf = listContent.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.content = listContent;

            // Footer
            Image fDiv = PrepUiTheme.CreateDivider("FooterDiv", rail.transform, PrepUiTheme.GoldDim, 1.5f);
            fDiv.rectTransform.anchorMin = new Vector2(0f, 0f);
            fDiv.rectTransform.anchorMax = new Vector2(1f, 0f);
            fDiv.rectTransform.pivot = new Vector2(0.5f, 0f);
            fDiv.rectTransform.anchoredPosition = new Vector2(0f, 130f);
            fDiv.rectTransform.sizeDelta = new Vector2(0f, 1.5f);

            Image emptyWarn = PrepUiTheme.CreatePanel("EmptyWarn", rail.transform, new Color(0.30f, 0.08f, 0.11f, 0.85f), RoseAccent);
            emptyWarnRoot = emptyWarn.gameObject;
            emptyWarn.rectTransform.anchorMin = new Vector2(0f, 0f);
            emptyWarn.rectTransform.anchorMax = new Vector2(1f, 0f);
            emptyWarn.rectTransform.pivot = new Vector2(0.5f, 0f);
            emptyWarn.rectTransform.anchoredPosition = new Vector2(0f, 96f);
            emptyWarn.rectTransform.sizeDelta = new Vector2(-28f, 26f);
            TMP_Text ewTxt = PrepUiTheme.CreateText("Txt", emptyWarn.transform, "回溯次数已用尽 · 当前仅可只读浏览战报", 12f, new Color(1f, 0.82f, 0.82f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(ewTxt.rectTransform, 6f, 1f, 6f, 1f);
            emptyWarnRoot.SetActive(false);

            modernConfirmBtn = PrepUiTheme.CreateButton("ConfirmRewindBtn", rail.transform, null, 13.5f, new Color(0.42f, 0.31f, 0.08f, 0.98f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            var cr = (RectTransform)modernConfirmBtn.transform;
            cr.anchorMin = new Vector2(0f, 0f);
            cr.anchorMax = new Vector2(1f, 0f);
            cr.pivot = new Vector2(0.5f, 0f);
            cr.anchoredPosition = new Vector2(0f, 50f);
            cr.sizeDelta = new Vector2(-28f, 38f);
            modernConfirmLabel = PrepUiTheme.CreateText("Label", modernConfirmBtn.transform, "确认回溯", 13.5f, new Color(1f, 0.95f, 0.77f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(modernConfirmLabel.rectTransform, 8f, 2f, 8f, 2f);
            modernConfirmBtn.onClick.AddListener(OnConfirmClicked);

            modernCancelBtn = PrepUiTheme.CreateButton("CancelPreviewBtn", rail.transform, "取消预览 [Esc]（不扣次数）", 13f, PrepUiTheme.InkBgRow, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
            var br = (RectTransform)modernCancelBtn.transform;
            br.anchorMin = new Vector2(0f, 0f);
            br.anchorMax = new Vector2(1f, 0f);
            br.pivot = new Vector2(0.5f, 0f);
            br.anchoredPosition = new Vector2(0f, 12f);
            br.sizeDelta = new Vector2(-28f, 32f);
            modernCancelBtn.onClick.AddListener(() => CancelRequested?.Invoke());

            railRoot.SetActive(false);
        }

        private void AddDividerRow(string label, string rightTag, bool isEnemy)
        {
            Color bg = isEnemy ? new Color(0.28f, 0.07f, 0.10f, 0.72f) : PhaseBg;
            Color textCol = isEnemy ? new Color(1f, 0.78f, 0.78f, 1f) : new Color(0.66f, 0.90f, 0.98f, 1f);
            Image row = PrepUiTheme.CreatePanel("Divider", listContent, bg, isEnemy ? new Color(0.94f, 0.36f, 0.36f, 0.45f) : new Color(0.29f, 0.77f, 0.91f, 0.45f));
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;

            TMP_Text txt = PrepUiTheme.CreateText("Txt", row.transform, label, 12.5f, textCol, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            PrepUiTheme.Stretch(txt.rectTransform, 10f, 0f, 60f, 0f);

            if (!string.IsNullOrEmpty(rightTag))
            {
                TMP_Text rt = PrepUiTheme.CreateText("Tag", row.transform, rightTag, 12f, isEnemy ? new Color(1f, 0.65f, 0.65f, 0.85f) : PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
                rt.rectTransform.anchorMin = new Vector2(1f, 0f);
                rt.rectTransform.anchorMax = new Vector2(1f, 1f);
                rt.rectTransform.offsetMin = new Vector2(-56f, 0f);
                rt.rectTransform.offsetMax = new Vector2(-10f, 0f);
            }

            rows.Add(new RowModel { IsSelectable = false, Go = row.gameObject });
        }

        private void AddPhaseAnchorRow(string label, string previewText, string confirmLabel, int historyIndex, bool isTransition)
        {
            Color baseBg = isTransition ? new Color(0.18f, 0.14f, 0.06f, 0.84f) : PhaseBg;
            Color baseBorder = isTransition ? new Color(0.96f, 0.82f, 0.42f, 0.50f) : new Color(0.29f, 0.77f, 0.91f, 0.45f);
            Color textCol = isTransition ? new Color(1f, 0.90f, 0.62f, 1f) : new Color(0.66f, 0.90f, 0.98f, 1f);

            Image row = PrepUiTheme.CreatePanel($"Phase_{historyIndex}", listContent, baseBg, baseBorder);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;

            TMP_Text txt = PrepUiTheme.CreateText("Txt", row.transform, label, 12.5f, textCol, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            PrepUiTheme.Stretch(txt.rectTransform, 10f, 0f, 34f, 0f);

            TMP_Text caret = PrepUiTheme.CreateText("Caret", row.transform, "◀", 12.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            caret.rectTransform.anchorMin = new Vector2(1f, 0f);
            caret.rectTransform.anchorMax = new Vector2(1f, 1f);
            caret.rectTransform.offsetMin = new Vector2(-28f, 0f);
            caret.rectTransform.offsetMax = new Vector2(-10f, 0f);
            caret.gameObject.SetActive(false);

            var model = new RowModel
            {
                IsSelectable = true,
                HistoryIndex = historyIndex,
                PreviewBannerText = $"时光预览 · {previewText}",
                ConfirmTargetLabel = confirmLabel,
                Go = row.gameObject,
                Bg = row,
                Border = row.GetComponent<Outline>(),
                BaseBg = baseBg,
                BaseBorder = baseBorder,
                Caret = caret.gameObject
            };
            int selectablePos = selectableRowIndices.Count;
            selectableRowIndices.Add(rows.Count);
            rows.Add(model);

            Button btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectSelectablePos(selectablePos, emitPreview: true));
        }

        private void AddPlayerActionRow(int stepNum, int historyIndex, BattleHistoryEntry entry, BattleContext context)
        {
            BuildCompactEntryInfo(entry, context, out string glyph, out Color badgeBg, out string title, out string sub, out string pill, out Color pillColor);

            Color baseBorder = new Color(0.83f, 0.69f, 0.22f, 0.26f);
            Image row = PrepUiTheme.CreatePanel($"Entry_{historyIndex}", listContent, RowNormalBg, baseBorder);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;

            // Step #
            TMP_Text numTxt = PrepUiTheme.CreateText("Num", row.transform, $"#{stepNum:00}", 12f, new Color(0.50f, 0.58f, 0.68f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            numTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            numTxt.rectTransform.anchorMax = new Vector2(0f, 1f);
            numTxt.rectTransform.offsetMin = new Vector2(6f, 0f);
            numTxt.rectTransform.offsetMax = new Vector2(36f, 0f);

            // Glyph badge circle
            RectTransform badgeRect = PrepUiTheme.CreateRect("GlyphBg", row.transform);
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(40f, 0f);
            badgeRect.sizeDelta = new Vector2(28f, 28f);
            Image gImg = badgeRect.gameObject.AddComponent<Image>();
            gImg.sprite = BattleHudIconCatalog.GetPortraitFrameSprite();
            gImg.color = badgeBg;
            gImg.preserveAspect = true;
            gImg.raycastTarget = false;
            TMP_Text gTxt = PrepUiTheme.CreateText("G", badgeRect, glyph, 13f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(gTxt.rectTransform, 0f, 1f, 0f, 0f);

            // Title & Sub
            float rightPad = string.IsNullOrEmpty(pill) ? -28f : -106f;
            TMP_Text tTxt = PrepUiTheme.CreateText("Title", row.transform, title, 13.5f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            tTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            tTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            tTxt.rectTransform.offsetMin = new Vector2(76f, 1f);
            tTxt.rectTransform.offsetMax = new Vector2(rightPad, 22f);

            TMP_Text sTxt = PrepUiTheme.CreateText("Sub", row.transform, sub, 12f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            sTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            sTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            sTxt.rectTransform.offsetMin = new Vector2(76f, -20f);
            sTxt.rectTransform.offsetMax = new Vector2(rightPad, 1f);

            // Outcome pill
            if (!string.IsNullOrEmpty(pill))
            {
                Image pBg = PrepUiTheme.CreatePanel("Pill", row.transform, new Color(pillColor.r, pillColor.g, pillColor.b, 0.16f), new Color(pillColor.r, pillColor.g, pillColor.b, 0.58f));
                pBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
                pBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                pBg.rectTransform.pivot = new Vector2(1f, 0.5f);
                pBg.rectTransform.anchoredPosition = new Vector2(-24f, 0f);
                pBg.rectTransform.sizeDelta = new Vector2(78f, 22f);
                TMP_Text pTxt = PrepUiTheme.CreateText("Txt", pBg.transform, pill, 12f, pillColor, TextAlignmentOptions.Center, FontStyles.Bold);
                PrepUiTheme.Stretch(pTxt.rectTransform, 3f, 0f, 3f, 0f);
            }

            TMP_Text caret = PrepUiTheme.CreateText("Caret", row.transform, "◀", 12.5f, PrepUiTheme.GoldBright, TextAlignmentOptions.MidlineRight, FontStyles.Bold);
            caret.rectTransform.anchorMin = new Vector2(1f, 0f);
            caret.rectTransform.anchorMax = new Vector2(1f, 1f);
            caret.rectTransform.offsetMin = new Vector2(-20f, 0f);
            caret.rectTransform.offsetMax = new Vector2(-6f, 0f);
            caret.gameObject.SetActive(false);

            string shortLabel = $"#{stepNum:00} {title}";
            var model = new RowModel
            {
                IsSelectable = true,
                HistoryIndex = historyIndex,
                PreviewBannerText = $"时光预览 · {shortLabel} 之前",
                ConfirmTargetLabel = shortLabel,
                Go = row.gameObject,
                Bg = row,
                Border = row.GetComponent<Outline>(),
                BaseBg = RowNormalBg,
                BaseBorder = baseBorder,
                Caret = caret.gameObject
            };
            int selectablePos = selectableRowIndices.Count;
            selectableRowIndices.Add(rows.Count);
            rows.Add(model);

            Button btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectSelectablePos(selectablePos, emitPreview: true));
        }

        private void AddEnemyReferenceRow(BattleHistoryEntry entry, BattleContext context)
        {
            BuildCompactEntryInfo(entry, context, out string glyph, out _, out string title, out string sub, out string pill, out _);

            Image row = PrepUiTheme.CreatePanel("EnemyRef", listContent, EnemyBg, new Color(0.94f, 0.36f, 0.36f, 0.28f));
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;

            RectTransform badgeRect = PrepUiTheme.CreateRect("GlyphBg", row.transform);
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(14f, 0f);
            badgeRect.sizeDelta = new Vector2(24f, 24f);
            Image gImg = badgeRect.gameObject.AddComponent<Image>();
            gImg.sprite = BattleHudIconCatalog.GetPortraitFrameSprite();
            gImg.color = new Color(0.62f, 0.16f, 0.22f, 0.95f);
            gImg.preserveAspect = true;
            gImg.raycastTarget = false;
            TMP_Text gTxt = PrepUiTheme.CreateText("G", badgeRect, glyph, 12f, new Color(1f, 0.85f, 0.85f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(gTxt.rectTransform);

            TMP_Text tTxt = PrepUiTheme.CreateText("Title", row.transform, title, 12.5f, new Color(1f, 0.82f, 0.82f, 0.95f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            tTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            tTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            tTxt.rectTransform.offsetMin = new Vector2(46f, 1f);
            tTxt.rectTransform.offsetMax = new Vector2(-92f, 20f);

            TMP_Text sTxt = PrepUiTheme.CreateText("Sub", row.transform, sub, 12f, new Color(0.92f, 0.68f, 0.68f, 0.82f), TextAlignmentOptions.MidlineLeft);
            sTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            sTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            sTxt.rectTransform.offsetMin = new Vector2(46f, -18f);
            sTxt.rectTransform.offsetMax = new Vector2(-92f, 1f);

            if (!string.IsNullOrEmpty(pill))
            {
                Image pBg = PrepUiTheme.CreatePanel("Pill", row.transform, new Color(0.55f, 0.14f, 0.18f, 0.55f), RoseAccent);
                pBg.rectTransform.anchorMin = new Vector2(1f, 0.5f);
                pBg.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                pBg.rectTransform.pivot = new Vector2(1f, 0.5f);
                pBg.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
                pBg.rectTransform.sizeDelta = new Vector2(78f, 20f);
                TMP_Text pTxt = PrepUiTheme.CreateText("Txt", pBg.transform, pill, 12f, new Color(1f, 0.88f, 0.88f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
                PrepUiTheme.Stretch(pTxt.rectTransform, 2f, 0f, 2f, 0f);
            }

            rows.Add(new RowModel { IsSelectable = false, Go = row.gameObject });
        }

        private void AddLiveAnchorRow()
        {
            Color baseBg = new Color(0.03f, 0.08f, 0.14f, 0.94f);
            Color baseBorder = new Color(0.286f, 0.773f, 0.910f, 0.55f);
            Image row = PrepUiTheme.CreatePanel("LiveAnchor", listContent, baseBg, baseBorder);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;

            TMP_Text txt = PrepUiTheme.CreateText("Txt", row.transform, "● 当前时刻", 13f, CyanAccent, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            PrepUiTheme.Stretch(txt.rectTransform, 12f, 0f, 130f, 0f);

            TMP_Text hint = PrepUiTheme.CreateText("Hint", row.transform, "退出预览返回此刻", 12f, PrepUiTheme.TextSecondary, TextAlignmentOptions.MidlineRight);
            hint.rectTransform.anchorMin = new Vector2(1f, 0f);
            hint.rectTransform.anchorMax = new Vector2(1f, 1f);
            hint.rectTransform.offsetMin = new Vector2(-132f, 0f);
            hint.rectTransform.offsetMax = new Vector2(-12f, 0f);

            var model = new RowModel
            {
                IsSelectable = true,
                IsLiveAnchor = true,
                HistoryIndex = -1,
                PreviewBannerText = "当前时刻（未回溯）",
                ConfirmTargetLabel = string.Empty,
                Go = row.gameObject,
                Bg = row,
                Border = row.GetComponent<Outline>(),
                BaseBg = baseBg,
                BaseBorder = baseBorder
            };
            int selectablePos = selectableRowIndices.Count;
            selectableRowIndices.Add(rows.Count);
            rows.Add(model);

            Button btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectSelectablePos(selectablePos, emitPreview: true));
        }

        private void SelectSelectablePos(int pos, bool emitPreview)
        {
            if (pos < 0 || pos >= selectableRowIndices.Count)
            {
                return;
            }

            selectedSelectablePos = pos;
            for (int i = 0; i < selectableRowIndices.Count; i++)
            {
                RowModel m = rows[selectableRowIndices[i]];
                bool active = i == selectedSelectablePos;
                if (m.Bg != null) m.Bg.color = active ? RowSelectedBg : m.BaseBg;
                if (m.Border != null) m.Border.effectColor = active ? PrepUiTheme.GoldBright : m.BaseBorder;
                if (m.Caret != null) m.Caret.SetActive(active);
            }

            RowModel sel = rows[selectableRowIndices[selectedSelectablePos]];
            if (previewBannerLabel != null)
            {
                previewBannerLabel.text = sel.PreviewBannerText;
            }

            UpdateConfirmButton(sel);
            if (emitPreview)
            {
                if (sel.IsLiveAnchor)
                {
                    LiveStateSelected?.Invoke();
                }
                else
                {
                    EntrySelected?.Invoke(sel.HistoryIndex);
                }
            }
        }

        private void UpdateConfirmButton(RowModel selected)
        {
            if (modernConfirmBtn == null || modernConfirmLabel == null)
            {
                return;
            }

            bool hasCharges = maxRewinds < 0 || remainingRewinds > 0;
            if (selected == null || selected.IsLiveAnchor)
            {
                modernConfirmBtn.interactable = false;
                modernConfirmLabel.text = "当前已是最新战局";
            }
            else if (!hasCharges)
            {
                modernConfirmBtn.interactable = false;
                modernConfirmLabel.text = "回溯次数已用尽";
            }
            else
            {
                modernConfirmBtn.interactable = true;
                modernConfirmLabel.text = $"回溯至「{selected.ConfirmTargetLabel}」之前（耗 1 次）";
            }
        }

        private static void BuildCompactEntryInfo(
            BattleHistoryEntry entry,
            BattleContext context,
            out string glyph,
            out Color badgeBg,
            out string title,
            out string sub,
            out string pill,
            out Color pillColor)
        {
            glyph = "?";
            badgeBg = new Color(0.18f, 0.36f, 0.58f, 0.95f);
            title = string.Empty;
            sub = string.Empty;
            pill = string.Empty;
            pillColor = CyanAccent;

            bool hadTrade = false;
            if (entry.Steps != null)
            {
                for (int i = 0; i < entry.Steps.Count; i++)
                {
                    if (entry.Steps[i].ActionType == BattleHistoryActionType.Trade)
                    {
                        hadTrade = true;
                        break;
                    }
                }
            }

            string tradeSuffix = hadTrade ? " · 含交换" : string.Empty;

            if (entry.Kind == BattleHistoryKind.CardPlay && entry.CardPlayResult.HasValue)
            {
                CardPlayResult cp = entry.CardPlayResult.Value;
                bool isHeal = cp.AppliedAmount > 0 && cp.TargetUnitId.HasValue && cp.CasterUnitId.HasValue &&
                              context.Units.GetUnitById(cp.TargetUnitId.Value)?.Fac == Faction.Player &&
                              cp.EffectKind == CardEffectKind.Composable && !cp.TargetDefeated &&
                              (cp.CardName.Contains("包扎") || cp.CardName.Contains("疗") || cp.CardName.Contains("愈"));
                if (cp.CastMode == CardCastMode.UnitSkill && cp.CasterUnitId.HasValue)
                {
                    string casterName = GetUnitName(context, cp.CasterUnitId);
                    glyph = FirstChar(casterName);
                    badgeBg = new Color(0.30f, 0.20f, 0.44f, 0.95f);
                    title = $"{casterName} · 单位技";
                    sub = $"《{cp.CardName}》{tradeSuffix}";
                    if (cp.TargetDefeated)
                    {
                        pill = "击破";
                        pillColor = RoseAccent;
                    }
                    else if (cp.AppliedAmount > 0)
                    {
                        pill = isHeal ? $"+{cp.AppliedAmount} HP" : $"{cp.AppliedAmount} 伤";
                        pillColor = isHeal ? EmeraldAccent : RoseAccent;
                    }
                    else
                    {
                        pill = "已释放";
                        pillColor = CyanAccent;
                    }
                }
                else
                {
                    glyph = "卡";
                    badgeBg = new Color(0.18f, 0.32f, 0.56f, 0.95f);
                    title = $"指挥战术 · 《{cp.CardName}》";
                    string targetName = GetUnitName(context, cp.TargetUnitId);
                    sub = !string.IsNullOrEmpty(targetName) ? $"→ {targetName}" : "全域/地块";
                    if (cp.TargetDefeated)
                    {
                        pill = "击破";
                        pillColor = RoseAccent;
                    }
                    else if (cp.AppliedAmount > 0)
                    {
                        pill = cp.EffectKind == CardEffectKind.GrantShield
                            ? $"盾+{cp.AppliedAmount}"
                            : (isHeal ? $"+{cp.AppliedAmount} HP" : $"{cp.AppliedAmount} 伤");
                        pillColor = isHeal ? EmeraldAccent : CyanAccent;
                    }
                    else
                    {
                        pill = "生效";
                        pillColor = CyanAccent;
                    }
                }
                return;
            }

            string actorName = GetUnitName(context, entry.ActorUnitId);
            glyph = FirstChar(actorName);
            badgeBg = entry.ActorFaction == Faction.Enemy
                ? new Color(0.55f, 0.14f, 0.18f, 0.95f)
                : new Color(0.12f, 0.38f, 0.60f, 0.95f);

            switch (entry.PrimaryActionType)
            {
                case BattleHistoryActionType.Attack:
                {
                    string targetName = GetUnitName(context, entry.TargetUnitId);
                    title = $"{actorName} · 攻击";
                    sub = $"vs {targetName}{tradeSuffix}";
                    if (entry.AttackResult.HasValue)
                    {
                        CombatAttackResult atk = entry.AttackResult.Value;
                        if (atk.DefenderDefeated)
                        {
                            pill = atk.AttackerCritted ? "暴击·击破" : "击破";
                            pillColor = RoseAccent;
                        }
                        else if (atk.AttackerDefeated)
                        {
                            pill = "反杀撤退";
                            pillColor = RoseAccent;
                        }
                        else if (!atk.AttackerHit)
                        {
                            pill = "未命中";
                            pillColor = PrepUiTheme.TextSecondary;
                        }
                        else if (atk.AttackerCritted)
                        {
                            pill = $"暴击 {atk.AttackerDamage}伤";
                            pillColor = RoseAccent;
                        }
                        else
                        {
                            pill = $"{atk.AttackerDamage} 伤";
                            pillColor = RoseAccent;
                        }
                    }
                    break;
                }
                case BattleHistoryActionType.HealAlly:
                {
                    title = $"{actorName} · 治疗";
                    sub = GetUnitName(context, entry.TargetUnitId);
                    pill = entry.HealAllyResult.HasValue ? $"+{entry.HealAllyResult.Value.HealAmount} HP" : "中断";
                    pillColor = EmeraldAccent;
                    break;
                }
                case BattleHistoryActionType.UseItem:
                {
                    title = $"{actorName} · 道具";
                    if (entry.ItemUseResult.HasValue)
                    {
                        UseConsumableResult it = entry.ItemUseResult.Value;
                        sub = $"{it.ItemName}{tradeSuffix}";
                        pill = it.HealAmount > 0 ? $"+{it.HealAmount} HP" : "使用";
                        pillColor = EmeraldAccent;
                    }
                    else
                    {
                        sub = $"消耗品{tradeSuffix}";
                    }
                    break;
                }
                case BattleHistoryActionType.Seize:
                case BattleHistoryActionType.Escape:
                case BattleHistoryActionType.Interact:
                {
                    string action = entry.PrimaryActionType == BattleHistoryActionType.Seize ? "压制" :
                        entry.PrimaryActionType == BattleHistoryActionType.Escape ? "撤离" : "探索";
                    title = $"{actorName} · {action}";
                    sub = entry.Destination.HasValue
                        ? $"({entry.Destination.Value.x}, {entry.Destination.Value.y}){tradeSuffix}" : tradeSuffix;
                    break;
                }
                case BattleHistoryActionType.Wait:
                {
                    title = $"{actorName} · 待机";
                    sub = entry.Destination.HasValue
                        ? $"({entry.Destination.Value.x}, {entry.Destination.Value.y}){tradeSuffix}"
                        : (hadTrade ? "含交换" : "原地待机");
                    break;
                }
                default:
                {
                    title = $"{actorName} · 行动";
                    sub = hadTrade ? "含交换" : "完成行动";
                    break;
                }
            }
        }

        private static string GetUnitName(BattleContext context, UnitId? unitId)
        {
            if (context == null || !unitId.HasValue)
            {
                return string.Empty;
            }

            BattleUnit unit = context.Units.GetUnitById(unitId.Value);
            return unit != null ? unit.DisplayName : string.Empty;
        }

        private static string FirstChar(string s)
        {
            return string.IsNullOrEmpty(s) ? "?" : s.Substring(0, 1);
        }

        private void ClearRows()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Go != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(rows[i].Go);
                    }
                    else
                    {
                        DestroyImmediate(rows[i].Go);
                    }
                }
            }
            rows.Clear();
            selectableRowIndices.Clear();
            selectedSelectablePos = -1;
        }

        private void ScrollToBottom()
        {
            if (scrollRect == null) return;
            Canvas.ForceUpdateCanvases();
            scrollRect.verticalNormalizedPosition = 0f;
        }

        private void HideLegacyPanel()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
        }

        private void OnConfirmClicked()
        {
            if (SelectedHistoryIndex >= 0 && (maxRewinds < 0 || remainingRewinds > 0))
            {
                ConfirmRequested?.Invoke();
            }
        }

        private void OnDestroy()
        {
            if (railCanvas != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(railCanvas.gameObject);
                }
                else
                {
                    DestroyImmediate(railCanvas.gameObject);
                }
                railCanvas = null;
            }
        }
    }
}
