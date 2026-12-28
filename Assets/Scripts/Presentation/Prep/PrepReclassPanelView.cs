using System;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Standalone Engage-style full-screen Change Class & Proficiency panel:
    /// - Left column: compact roster selector
    /// - Middle column: clean grouped class list (Tier 2 Advanced / Tier 1 Base) + [全部教材] popover
    /// - Right column: dedicated comparison sheet (class transition header, requirements + inline manual unlock,
    ///   2x5 10-stat before/after table, weapon compatibility/return warning, innate & mastery skills, confirm button)
    /// </summary>
    public sealed class PrepReclassPanelView : MonoBehaviour
    {
        private bool isBuilt;
        private PrepSessionState session;
        private int selectedCharacterId;
        private int selectedTargetClassId;
        private int quickManualItemId;
        private Action<int> onCharacterSelected;
        private Action onUnitStateChanged;
        private Action onCloseRequested;

        private FullScreenHeaderRefs headerRefs;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private DebugDrawerRefs debugRefs;
#endif
        private RosterSidebarRefs rosterRefs;
        private readonly List<GameObject> spawnedCharRows = new List<GameObject>();

        // Middle column: class list + manuals popover
        private Transform classListContent;
        private readonly List<GameObject> spawnedClassRows = new List<GameObject>();
        private GameObject manualsPopoverRoot;
        private Transform manualsPopoverList;
        private readonly List<GameObject> spawnedManualRows = new List<GameObject>();

        // Right column: Engage comparison panel
        private TMP_Text transitionText;
        private TMP_Text sealBadgeText;
        private TMP_Text requirementsText;
        private Button quickManualBtn;
        private readonly TMP_Text[] statLabelTexts = new TMP_Text[10];
        private readonly TMP_Text[] statValueTexts = new TMP_Text[10];
        private TMP_Text weaponsListText;
        private TMP_Text returnWarningText;
        private TMP_Text innateSkillText;
        private TMP_Text masterySkillText;
        private TMP_Text footerHintText;
        private Button confirmButton;

        public int SelectedCharacterId => selectedCharacterId;
        public int SelectedTargetClassId => selectedTargetClassId;
        public int ClassListRowCount { get; private set; }
        public bool IsManualsPopoverOpen => manualsPopoverRoot != null && manualsPopoverRoot.activeSelf;
        public bool CanConfirmCurrentTarget => confirmButton != null && confirmButton.interactable;
        public bool HasQuickManualButton => quickManualBtn != null && quickManualBtn.gameObject.activeSelf;

        private static readonly string[] StatNames =
        {
            "HP", "力量", "魔力", "物防", "魔防",
            "速度", "技巧", "幸运", "体格", "移动"
        };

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
            Image backdrop = PrepUiTheme.CreatePanel("Backdrop", root, PrepUiTheme.InkBackdrop);
            PrepUiTheme.Stretch(backdrop.rectTransform);

            headerRefs = PrepUnitPanelCommon.BuildFullScreenHeader(
                root,
                "▌ 转职 & 资质",
                () => CycleCharacter(-1),
                () => CycleCharacter(1),
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                ToggleDebugDrawer,
#endif
                () => onCloseRequested?.Invoke());

            rosterRefs = PrepUnitPanelCommon.BuildRosterSidebar(root, width: 234f);

            // Middle column: clean grouped class list (x: 266..586, width 320)
            Image classPanel = PrepUiTheme.CreatePanel("ClassListPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            classPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            classPanel.rectTransform.anchorMax = new Vector2(0f, 1f);
            classPanel.rectTransform.offsetMin = new Vector2(266f, 20f);
            classPanel.rectTransform.offsetMax = new Vector2(586f, -80f);

            TMP_Text clsHdr = PrepUiTheme.CreateText("ClsHdr", classPanel.transform, "选择目标职业", 18f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            clsHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            clsHdr.rectTransform.anchorMax = new Vector2(0.65f, 1f);
            clsHdr.rectTransform.pivot = new Vector2(0f, 1f);
            clsHdr.rectTransform.anchoredPosition = new Vector2(14f, -14f);
            clsHdr.rectTransform.sizeDelta = new Vector2(0f, 28f);

            Button allManualsBtn = PrepUiTheme.CreateButton("AllManualsBtn", classPanel.transform, "全部教材", 13f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var amRect = (RectTransform)allManualsBtn.transform;
            amRect.anchorMin = new Vector2(1f, 1f);
            amRect.anchorMax = new Vector2(1f, 1f);
            amRect.pivot = new Vector2(1f, 1f);
            amRect.anchoredPosition = new Vector2(-12f, -12f);
            amRect.sizeDelta = new Vector2(96f, 30f);
            allManualsBtn.onClick.AddListener(ToggleManualsPopover);

            Image cDiv = PrepUiTheme.CreateDivider("ClsDiv", classPanel.transform, PrepUiTheme.GoldDim, 1f);
            cDiv.rectTransform.anchorMin = new Vector2(0f, 1f);
            cDiv.rectTransform.anchorMax = new Vector2(1f, 1f);
            cDiv.rectTransform.pivot = new Vector2(0.5f, 1f);
            cDiv.rectTransform.anchoredPosition = new Vector2(0f, -50f);
            cDiv.rectTransform.sizeDelta = new Vector2(-24f, 1f);

            classListContent = PrepUnitPanelCommon.CreateScrollContent(classPanel.transform, "ClassScroll", 10f, 10f, 12f, 58f, 6f);

            // Lightweight popover for all proficiency manuals inside the class panel
            Image pop = PrepUiTheme.CreatePanel("ManualsPopover", classPanel.transform, new Color(0.05f, 0.09f, 0.15f, 0.99f), PrepUiTheme.GoldBright);
            manualsPopoverRoot = pop.gameObject;
            pop.rectTransform.anchorMin = new Vector2(0f, 1f);
            pop.rectTransform.anchorMax = new Vector2(1f, 1f);
            pop.rectTransform.pivot = new Vector2(0.5f, 1f);
            pop.rectTransform.anchoredPosition = new Vector2(0f, -48f);
            pop.rectTransform.sizeDelta = new Vector2(-16f, 220f);

            TMP_Text popTitle = PrepUiTheme.CreateText("PopTitle", pop.transform, "运输队资质教材（点击研习）", 14f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            popTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            popTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            popTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            popTitle.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            popTitle.rectTransform.sizeDelta = new Vector2(-24f, 22f);

            Button popClose = PrepUiTheme.CreateButton("PopClose", pop.transform, "×", 15f, PrepUiTheme.InkBgRow, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
            var pcRect = (RectTransform)popClose.transform;
            pcRect.anchorMin = new Vector2(1f, 1f);
            pcRect.anchorMax = new Vector2(1f, 1f);
            pcRect.pivot = new Vector2(1f, 1f);
            pcRect.anchoredPosition = new Vector2(-8f, -6f);
            pcRect.sizeDelta = new Vector2(26f, 24f);
            popClose.onClick.AddListener(() => manualsPopoverRoot.SetActive(false));

            manualsPopoverList = PrepUnitPanelCommon.CreateScrollContent(pop.transform, "ManualsScroll", 8f, 8f, 8f, 38f, 6f);
            manualsPopoverRoot.SetActive(false);

            // Right column: Engage comparison sheet (x: 602..1902, width 1300)
            Image rightPanel = PrepUiTheme.CreatePanel("ComparisonPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            rightPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            rightPanel.rectTransform.anchorMax = new Vector2(1f, 1f);
            rightPanel.rectTransform.offsetMin = new Vector2(602f, 20f);
            rightPanel.rectTransform.offsetMax = new Vector2(-18f, -80f);

            // 1. Header transition bar
            TMP_Text subHdr = PrepUiTheme.CreateText("SubHdr", rightPanel.transform, "职业变更预览", 14f, PrepUiTheme.TextMuted, TextAlignmentOptions.Left);
            subHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            subHdr.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            subHdr.rectTransform.pivot = new Vector2(0f, 1f);
            subHdr.rectTransform.anchoredPosition = new Vector2(26f, -16f);
            subHdr.rectTransform.sizeDelta = new Vector2(200f, 20f);

            transitionText = PrepUiTheme.CreateText("TransitionText", rightPanel.transform, string.Empty, 26f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            transitionText.rectTransform.anchorMin = new Vector2(0f, 1f);
            transitionText.rectTransform.anchorMax = new Vector2(0.70f, 1f);
            transitionText.rectTransform.pivot = new Vector2(0f, 1f);
            transitionText.rectTransform.anchoredPosition = new Vector2(26f, -38f);
            transitionText.rectTransform.sizeDelta = new Vector2(0f, 38f);

            Image sealBadge = PrepUiTheme.CreatePanel("SealBadge", rightPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            sealBadge.rectTransform.anchorMin = new Vector2(1f, 1f);
            sealBadge.rectTransform.anchorMax = new Vector2(1f, 1f);
            sealBadge.rectTransform.pivot = new Vector2(1f, 1f);
            sealBadge.rectTransform.anchoredPosition = new Vector2(-26f, -26f);
            sealBadge.rectTransform.sizeDelta = new Vector2(280f, 42f);

            sealBadgeText = PrepUiTheme.CreateText("SealText", sealBadge.transform, string.Empty, 14f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(sealBadgeText.rectTransform, 10f, 2f, 10f, 2f);

            // 2. Requirements & inline manual unlock bar
            Image reqBar = PrepUiTheme.CreatePanel("RequirementsBar", rightPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            reqBar.rectTransform.anchorMin = new Vector2(0f, 1f);
            reqBar.rectTransform.anchorMax = new Vector2(1f, 1f);
            reqBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            reqBar.rectTransform.anchoredPosition = new Vector2(0f, -92f);
            reqBar.rectTransform.sizeDelta = new Vector2(-52f, 56f);

            requirementsText = PrepUiTheme.CreateText("ReqText", reqBar.transform, string.Empty, 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            requirementsText.rectTransform.anchorMin = new Vector2(0f, 0f);
            requirementsText.rectTransform.anchorMax = new Vector2(1f, 1f);
            requirementsText.rectTransform.offsetMin = new Vector2(18f, 2f);
            requirementsText.rectTransform.offsetMax = new Vector2(-280f, -2f);

            quickManualBtn = PrepUiTheme.CreateButton("QuickManualBtn", reqBar.transform, string.Empty, 14f, new Color(0.46f, 0.34f, 0.10f, 0.98f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            PrepUnitPanelCommon.PlaceRightSmallBtn(quickManualBtn, -12f, 256f, 36f);
            quickManualBtn.onClick.AddListener(() => TryClickQuickManual());
            quickManualBtn.gameObject.SetActive(false);

            // 3. Engage 10-stat comparison grid (2 columns x 5 rows)
            TMP_Text gridTitle = PrepUiTheme.CreateText("GridTitle", rightPanel.transform, "属性对比（方案C 严格对称基准差值 · 绿升红降）", 15f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left, FontStyles.Bold);
            gridTitle.rectTransform.anchorMin = new Vector2(0f, 1f);
            gridTitle.rectTransform.anchorMax = new Vector2(1f, 1f);
            gridTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            gridTitle.rectTransform.anchoredPosition = new Vector2(0f, -166f);
            gridTitle.rectTransform.sizeDelta = new Vector2(-52f, 24f);

            RectTransform gridRoot = PrepUiTheme.CreateRect("StatGrid", rightPanel.transform);
            gridRoot.anchorMin = new Vector2(0f, 1f);
            gridRoot.anchorMax = new Vector2(1f, 1f);
            gridRoot.pivot = new Vector2(0.5f, 1f);
            gridRoot.anchoredPosition = new Vector2(0f, -198f);
            gridRoot.sizeDelta = new Vector2(-52f, 304f);

            GridLayoutGroup glg = gridRoot.gameObject.AddComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.startAxis = GridLayoutGroup.Axis.Vertical;
            glg.cellSize = new Vector2(610f, 52f);
            glg.spacing = new Vector2(24f, 10f);
            glg.childAlignment = TextAnchor.UpperLeft;

            for (int i = 0; i < 10; i++)
            {
                Image cell = PrepUiTheme.CreatePanel($"StatCell_{i}", gridRoot, PrepUiTheme.InkBgRow, PrepUiTheme.GoldDim);
                statLabelTexts[i] = PrepUiTheme.CreateText("Lbl", cell.transform, StatNames[i], 16f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left, FontStyles.Bold);
                statLabelTexts[i].rectTransform.anchorMin = new Vector2(0f, 0f);
                statLabelTexts[i].rectTransform.anchorMax = new Vector2(0.32f, 1f);
                statLabelTexts[i].rectTransform.offsetMin = new Vector2(18f, 0f);
                statLabelTexts[i].rectTransform.offsetMax = Vector2.zero;

                statValueTexts[i] = PrepUiTheme.CreateText("Val", cell.transform, string.Empty, 18f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Right, FontStyles.Bold);
                statValueTexts[i].rectTransform.anchorMin = new Vector2(0.28f, 0f);
                statValueTexts[i].rectTransform.anchorMax = new Vector2(1f, 1f);
                statValueTexts[i].rectTransform.offsetMin = Vector2.zero;
                statValueTexts[i].rectTransform.offsetMax = new Vector2(-18f, 0f);
            }

            // 4. Dual info cards: Weapons compatibility + Class skills
            Image wpnCard = PrepUiTheme.CreatePanel("WeaponsCard", rightPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            wpnCard.rectTransform.anchorMin = new Vector2(0f, 0f);
            wpnCard.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            wpnCard.rectTransform.pivot = new Vector2(0f, 0f);
            wpnCard.rectTransform.offsetMin = new Vector2(26f, 108f);
            wpnCard.rectTransform.offsetMax = new Vector2(-12f, 294f);

            TMP_Text wcHdr = PrepUiTheme.CreateText("WcHdr", wpnCard.transform, "可用武器变更", 15f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            wcHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            wcHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            wcHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            wcHdr.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            wcHdr.rectTransform.sizeDelta = new Vector2(-32f, 24f);

            weaponsListText = PrepUiTheme.CreateText("WeaponsText", wpnCard.transform, string.Empty, 20f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            weaponsListText.rectTransform.anchorMin = new Vector2(0f, 1f);
            weaponsListText.rectTransform.anchorMax = new Vector2(1f, 1f);
            weaponsListText.rectTransform.pivot = new Vector2(0.5f, 1f);
            weaponsListText.rectTransform.anchoredPosition = new Vector2(0f, -44f);
            weaponsListText.rectTransform.sizeDelta = new Vector2(-32f, 32f);

            returnWarningText = PrepUiTheme.CreateText("ReturnWarn", wpnCard.transform, string.Empty, 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            returnWarningText.rectTransform.anchorMin = Vector2.zero;
            returnWarningText.rectTransform.anchorMax = Vector2.one;
            returnWarningText.rectTransform.offsetMin = new Vector2(16f, 14f);
            returnWarningText.rectTransform.offsetMax = new Vector2(-16f, -84f);

            Image skCard = PrepUiTheme.CreatePanel("SkillsCard", rightPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            skCard.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            skCard.rectTransform.anchorMax = new Vector2(1f, 0f);
            skCard.rectTransform.pivot = new Vector2(1f, 0f);
            skCard.rectTransform.offsetMin = new Vector2(12f, 108f);
            skCard.rectTransform.offsetMax = new Vector2(-26f, 294f);

            TMP_Text scHdr = PrepUiTheme.CreateText("ScHdr", skCard.transform, "职业特性 & 精通奖励", 15f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            scHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            scHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            scHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            scHdr.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            scHdr.rectTransform.sizeDelta = new Vector2(-32f, 24f);

            innateSkillText = PrepUiTheme.CreateText("InnateSkill", skCard.transform, string.Empty, 14f, PrepUiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            innateSkillText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            innateSkillText.rectTransform.anchorMax = new Vector2(1f, 1f);
            innateSkillText.rectTransform.offsetMin = new Vector2(16f, 4f);
            innateSkillText.rectTransform.offsetMax = new Vector2(-16f, -44f);

            masterySkillText = PrepUiTheme.CreateText("MasterySkill", skCard.transform, string.Empty, 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            masterySkillText.rectTransform.anchorMin = new Vector2(0f, 0f);
            masterySkillText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            masterySkillText.rectTransform.offsetMin = new Vector2(16f, 14f);
            masterySkillText.rectTransform.offsetMax = new Vector2(-16f, -4f);

            // 5. Confirm footer
            Image footerDiv = PrepUiTheme.CreateDivider("FooterDiv", rightPanel.transform, PrepUiTheme.GoldDim, 1f);
            footerDiv.rectTransform.anchorMin = new Vector2(0f, 0f);
            footerDiv.rectTransform.anchorMax = new Vector2(1f, 0f);
            footerDiv.rectTransform.pivot = new Vector2(0.5f, 0f);
            footerDiv.rectTransform.anchoredPosition = new Vector2(0f, 88f);
            footerDiv.rectTransform.sizeDelta = new Vector2(-52f, 1f);

            footerHintText = PrepUiTheme.CreateText("FooterHint", rightPanel.transform, string.Empty, 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            footerHintText.rectTransform.anchorMin = new Vector2(0f, 0f);
            footerHintText.rectTransform.anchorMax = new Vector2(0.66f, 0f);
            footerHintText.rectTransform.pivot = new Vector2(0f, 0f);
            footerHintText.rectTransform.anchoredPosition = new Vector2(26f, 28f);
            footerHintText.rectTransform.sizeDelta = new Vector2(0f, 36f);

            confirmButton = PrepUiTheme.CreateButton("ConfirmReclassBtn", rightPanel.transform, "确认转职", 18f, new Color(0.16f, 0.36f, 0.24f, 0.98f), PrepUiTheme.SuccessGreen, PrepUiTheme.SuccessGreen);
            var cbRect = (RectTransform)confirmButton.transform;
            cbRect.anchorMin = new Vector2(1f, 0f);
            cbRect.anchorMax = new Vector2(1f, 0f);
            cbRect.pivot = new Vector2(1f, 0f);
            cbRect.anchoredPosition = new Vector2(-26f, 20f);
            cbRect.sizeDelta = new Vector2(290f, 52f);
            confirmButton.onClick.AddListener(() => TryConfirmReclass());

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            debugRefs = PrepUnitPanelCommon.BuildCollapsibleDebugDrawer(root, ClickDebugLevelUp, ClickDebugMastery, ClickDebugToggleTrauma);
#endif
        }

        public void Open(
            PrepSessionState prepSession,
            int initialCharId,
            Action<int> charSelectedCallback,
            Action unitChangedCallback,
            Action closeCallback)
        {
            EnsureBuilt();
            session = prepSession;
            selectedCharacterId = initialCharId;
            onCharacterSelected = charSelectedCallback;
            onUnitStateChanged = unitChangedCallback;
            onCloseRequested = closeCallback;

            PrepUnitPanelCommon.EnsureValidSelectedChar(session, ref selectedCharacterId);
            PickDefaultTargetClass(CurrentState());
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, string.Empty);
            if (manualsPopoverRoot != null) manualsPopoverRoot.SetActive(false);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugRefs.Root != null) debugRefs.Root.SetActive(false);
#endif

            gameObject.SetActive(true);
            RefreshAll();
        }

        public void Close()
        {
            if (manualsPopoverRoot != null) manualsPopoverRoot.SetActive(false);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugRefs.Root != null) debugRefs.Root.SetActive(false);
#endif
            gameObject.SetActive(false);
        }

        public bool TryCloseManualsPopover()
        {
            if (manualsPopoverRoot != null && manualsPopoverRoot.activeSelf)
            {
                manualsPopoverRoot.SetActive(false);
                return true;
            }

            return false;
        }

        public void SelectCharacter(int charId)
        {
            selectedCharacterId = charId;
            PrepUnitPanelCommon.EnsureValidSelectedChar(session, ref selectedCharacterId);
            PickDefaultTargetClass(CurrentState());
            onCharacterSelected?.Invoke(selectedCharacterId);
            RefreshAll();
        }

        public void CycleCharacter(int delta)
        {
            int next = PrepUnitPanelCommon.StepCharacterId(session, selectedCharacterId, delta);
            if (next != selectedCharacterId)
            {
                SelectCharacter(next);
            }
        }

        public void SelectTargetClass(int classId)
        {
            selectedTargetClassId = classId;
            RefreshAll();
        }

        private void ToggleManualsPopover()
        {
            if (manualsPopoverRoot == null) return;
            bool next = !manualsPopoverRoot.activeSelf;
            manualsPopoverRoot.SetActive(next);
            if (next)
            {
                manualsPopoverRoot.transform.SetAsLastSibling();
                RefreshManualsPopover(CurrentState());
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void ToggleDebugDrawer()
        {
            if (debugRefs.Root != null)
            {
                debugRefs.Root.SetActive(!debugRefs.Root.activeSelf);
            }
        }
#endif

        public bool TryClickQuickManual()
        {
            CharacterProgressionState st = CurrentState();
            if (st == null || quickManualItemId <= 0)
            {
                return false;
            }

            bool ok = st.TryLearnProficiencyFromManual(quickManualItemId, session.RosterState.Convoy, out string msg);
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
            if (ok)
            {
                NotifyChanged();
            }

            return ok;
        }

        public bool TryConfirmReclass()
        {
            CharacterProgressionState st = CurrentState();
            if (st == null)
            {
                return false;
            }

            bool ok = st.TryReclassTo(selectedTargetClassId, session.RosterState.Convoy, out string msg);
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
            if (ok)
            {
                NotifyChanged();
            }

            return ok;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void ClickDebugLevelUp()
        {
            CharacterProgressionState st = CurrentState();
            if (st == null) return;
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, PrepUnitPanelCommon.ExecuteDebugLevelUp(st));
            NotifyChanged();
        }

        public void ClickDebugMastery()
        {
            CharacterProgressionState st = CurrentState();
            if (st == null) return;
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, PrepUnitPanelCommon.ExecuteDebugMastery(st));
            NotifyChanged();
        }

        public void ClickDebugToggleTrauma()
        {
            CharacterProgressionState st = CurrentState();
            if (st == null) return;
            string msg = PrepUnitPanelCommon.ExecuteDebugToggleTrauma(st, out bool isErr);
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, isErr);
            NotifyChanged();
        }
#endif

        private void Update()
        {
            if (!gameObject.activeInHierarchy || session == null)
            {
                return;
            }

            PrepUnitPanelCommon.HandleQuickSwitchHotkeys(session, ref selectedCharacterId, () =>
            {
                PickDefaultTargetClass(CurrentState());
                onCharacterSelected?.Invoke(selectedCharacterId);
                RefreshAll();
            });
        }

        private CharacterProgressionState CurrentState()
        {
            return session != null ? session.RosterState.GetOrCreateCharacter(selectedCharacterId) : null;
        }

        private void NotifyChanged()
        {
            session?.Revalidate();
            RefreshAll();
            onUnitStateChanged?.Invoke();
        }

        private void PickDefaultTargetClass(CharacterProgressionState st)
        {
            if (st == null || !Config.IsLoaded)
            {
                return;
            }

            IReadOnlyList<ClassConfig> classes = Config.Class.List;
            int fallbackOther = 0;
            for (int i = 0; i < classes.Count; i++)
            {
                ClassConfig c = classes[i];
                if (c.Id == st.CurrentClassId) continue;
                if (fallbackOther == 0) fallbackOther = c.Id;
                if (c.Tier >= 2)
                {
                    selectedTargetClassId = c.Id;
                    return;
                }
            }

            selectedTargetClassId = fallbackOther != 0 ? fallbackOther : st.CurrentClassId;
        }

        public void RefreshAll()
        {
            if (session == null || !isBuilt)
            {
                return;
            }

            PrepUnitPanelCommon.PopulateRosterSidebar(rosterRefs.Content, spawnedCharRows, session, selectedCharacterId, SelectCharacter);
            CharacterProgressionState st = CurrentState();
            if (st == null)
            {
                return;
            }

            if (!Config.Class.TryGet(selectedTargetClassId, out _))
            {
                PickDefaultTargetClass(st);
            }

            PrepUnitPanelCommon.UpdateHeaderCharLabel(headerRefs.CharSwitcherLabel, st);
            RefreshClassList(st);
            RefreshComparisonPanel(st);
            if (manualsPopoverRoot != null && manualsPopoverRoot.activeSelf)
            {
                RefreshManualsPopover(st);
            }
        }

        private void RefreshClassList(CharacterProgressionState st)
        {
            PrepUnitPanelCommon.ClearList(spawnedClassRows);
            var tier2 = new List<ClassConfig>();
            var tier1 = new List<ClassConfig>();
            IReadOnlyList<ClassConfig> all = Config.Class.List;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Tier >= 2) tier2.Add(all[i]);
                else tier1.Add(all[i]);
            }

            ClassListRowCount = 0;
            if (tier2.Count > 0)
            {
                AddClassGroupHeader("进阶职业（Lv≥10 + 大师证）");
                for (int i = 0; i < tier2.Count; i++) AddClassRow(st, tier2[i]);
            }

            if (tier1.Count > 0)
            {
                AddClassGroupHeader("基础职业（同阶横转免证）");
                for (int i = 0; i < tier1.Count; i++) AddClassRow(st, tier1[i]);
            }
        }

        private void AddClassGroupHeader(string text)
        {
            TMP_Text hdr = PrepUiTheme.CreateText("GroupHdr", classListContent, text, 13f, PrepUiTheme.TextMuted, TextAlignmentOptions.Left, FontStyles.Bold);
            hdr.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;
            spawnedClassRows.Add(hdr.gameObject);
        }

        private void AddClassRow(CharacterProgressionState st, ClassConfig cls)
        {
            ReclassCheckResult chk = st.EvaluateReclass(cls.Id, session.RosterState.Convoy);
            bool isSel = cls.Id == selectedTargetClassId;

            Image row = PrepUiTheme.CreatePanel(
                $"Cls_{cls.Id}",
                classListContent,
                isSel ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow,
                isSel ? PrepUiTheme.GoldBright : (chk.CanReclass ? PrepUiTheme.SuccessGreen : PrepUiTheme.GoldDim));
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 54f;

            Button btn = row.gameObject.AddComponent<Button>();
            btn.targetGraphic = row;
            int targetId = cls.Id;
            btn.onClick.AddListener(() => SelectTargetClass(targetId));

            TMP_Text name = PrepUiTheme.CreateText("Name", row.transform, cls.Name, 16f, isSel ? PrepUiTheme.GoldBright : PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            name.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            name.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            name.rectTransform.offsetMin = new Vector2(12f, 2f);
            name.rectTransform.offsetMax = new Vector2(-68f, 22f);

            var wpns = new List<string>();
            if (cls.EquippableWeapons != null)
            {
                for (int i = 0; i < cls.EquippableWeapons.Count; i++)
                {
                    wpns.Add(PrepUnitPanelCommon.WeaponCatLabel(cls.EquippableWeapons[i]));
                }
            }
            TMP_Text wTxt = PrepUiTheme.CreateText("Wpns", row.transform, string.Join(" · ", wpns), 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            wTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            wTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            wTxt.rectTransform.offsetMin = new Vector2(12f, -20f);
            wTxt.rectTransform.offsetMax = new Vector2(-68f, 2f);

            string badge = chk.IsSameClass ? "当前" : (chk.CanReclass ? "可转" : "未达标");
            Color badgeCol = chk.IsSameClass ? PrepUiTheme.GoldBright : (chk.CanReclass ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextMuted);
            TMP_Text bTxt = PrepUiTheme.CreateText("Badge", row.transform, badge, 13f, badgeCol, TextAlignmentOptions.Right, FontStyles.Bold);
            bTxt.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            bTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            bTxt.rectTransform.pivot = new Vector2(1f, 0.5f);
            bTxt.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
            bTxt.rectTransform.sizeDelta = new Vector2(56f, 24f);

            spawnedClassRows.Add(row.gameObject);
            ClassListRowCount++;
        }

        private void RefreshManualsPopover(CharacterProgressionState st)
        {
            PrepUnitPanelCommon.ClearList(spawnedManualRows);
            IReadOnlyList<ItemConfig> allItems = Config.Item.List;
            for (int i = 0; i < allItems.Count; i++)
            {
                ItemConfig it = allItems[i];
                if (it.ItemType != ItemType.ProfManual) continue;

                int qty = session.RosterState.Convoy.GetItemCount(it.Id);
                Enum.TryParse(it.StrParam, true, out WeaponCategoryCfg cat);
                bool owned = st.HasProficiency(cat);
                bool forbidden = st.IsForbiddenProficiency(cat);

                Image row = PrepUiTheme.CreatePanel($"Man_{it.Id}", manualsPopoverList, PrepUiTheme.InkBgRow, forbidden ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldDim);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 42f;

                TMP_Text lbl = PrepUiTheme.CreateText("Lbl", row.transform, $"{it.Name}  ×{qty}", 13f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                lbl.rectTransform.anchorMin = new Vector2(0f, 0f);
                lbl.rectTransform.anchorMax = new Vector2(1f, 1f);
                lbl.rectTransform.offsetMin = new Vector2(10f, 0f);
                lbl.rectTransform.offsetMax = new Vector2(-84f, 0f);

                string btnLbl = owned ? "已掌握" : (forbidden ? "禁修" : "使用");
                Color btnTxt = owned ? PrepUiTheme.SuccessGreen : (forbidden ? PrepUiTheme.ErrorRed : (qty > 0 ? PrepUiTheme.GoldBright : PrepUiTheme.TextMuted));
                Button useBtn = PrepUiTheme.CreateButton("Use", row.transform, btnLbl, 12f, PrepUiTheme.InkBgDark, btnTxt, forbidden ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldDim);
                PrepUnitPanelCommon.PlaceRightSmallBtn(useBtn, -6f, 68f, 28f);
                useBtn.interactable = !owned && !forbidden && qty > 0;
                int capturedId = it.Id;
                useBtn.onClick.AddListener(() =>
                {
                    bool ok = st.TryLearnProficiencyFromManual(capturedId, session.RosterState.Convoy, out string msg);
                    PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                    if (ok) NotifyChanged();
                });

                spawnedManualRows.Add(row.gameObject);
            }
        }

        private void RefreshComparisonPanel(CharacterProgressionState st)
        {
            Config.Class.TryGet(st.CurrentClassId, out ClassConfig oldCls);
            if (!Config.Class.TryGet(selectedTargetClassId, out ClassConfig targetCls))
            {
                return;
            }

            ReclassCheckResult chk = st.EvaluateReclass(targetCls.Id, session.RosterState.Convoy);

            string oldName = oldCls != null ? oldCls.Name : st.CurrentClassId.ToString();
            transitionText.text = $"{oldName} (Lv.{st.Level})  <color=#B8C4D4>──▶</color>  <color=#F5D67A>{targetCls.Name}</color> <color=#B8C4D4>(阶位{targetCls.Tier})</color>";

            if (chk.RequiredSealItemId > 0)
            {
                string sealName = Config.Item.TryGet(chk.RequiredSealItemId, out ItemConfig sealCfg) ? sealCfg.Name : "转职证";
                int qty = session.RosterState.Convoy.GetItemCount(chk.RequiredSealItemId);
                string col = qty > 0 ? "#F5D67A" : "#F25C5C";
                sealBadgeText.text = $"所需道具：{sealName} ×1  <color={col}>(库存 {qty})</color>";
            }
            else
            {
                sealBadgeText.text = "所需道具：同阶横转免证";
            }

            // Requirements & inline quick manual button
            var reqParts = new List<string>
            {
                $"{(chk.MeetsLevel ? "<color=#5CD68A>✓</color>" : "<color=#F25C5C>✗</color>")} 等级 ≥ {targetCls.ReqLevel}"
            };

            quickManualItemId = 0;
            string quickManualLabel = string.Empty;
            if (targetCls.ReqProfs != null)
            {
                for (int i = 0; i < targetCls.ReqProfs.Count; i++)
                {
                    WeaponCategoryCfg p = targetCls.ReqProfs[i];
                    bool has = st.HasProficiency(p);
                    bool forb = st.IsForbiddenProficiency(p);
                    string suffix = forb ? "(禁修)" : string.Empty;
                    reqParts.Add($"{(has ? "<color=#5CD68A>✓</color>" : "<color=#F25C5C>✗</color>")} 资质：{PrepUnitPanelCommon.WeaponCatLabel(p)}{suffix}");

                    if (!has && !forb && quickManualItemId == 0 && TryFindAvailableManual(p, out ItemConfig manualCfg))
                    {
                        quickManualItemId = manualCfg.Id;
                        quickManualLabel = $"使用《{manualCfg.Name}》立即解锁";
                    }
                }
            }
            requirementsText.text = string.Join("      ", reqParts);

            if (quickManualItemId > 0)
            {
                quickManualBtn.gameObject.SetActive(true);
                quickManualBtn.GetComponentInChildren<TMP_Text>().text = quickManualLabel;
            }
            else
            {
                quickManualBtn.gameObject.SetActive(false);
            }

            // 10-stat comparison table (9 stats + movement)
            StatBlock9Runtime oldS = st.CurrentStats;
            StatBlock9Runtime newS = chk.IsSameClass ? oldS : StatBlock9Runtime.AddClamped(oldS, chk.StatDelta);
            int oldMov = oldCls != null ? oldCls.Movement : 0;
            int newMov = targetCls.Movement;

            SetStatCell(0, oldS.Hp, newS.Hp);
            SetStatCell(1, oldS.Patk, newS.Patk);
            SetStatCell(2, oldS.Matk, newS.Matk);
            SetStatCell(3, oldS.Pdef, newS.Pdef);
            SetStatCell(4, oldS.Mdef, newS.Mdef);
            SetStatCell(5, oldS.Spd, newS.Spd);
            SetStatCell(6, oldS.Dex, newS.Dex);
            SetStatCell(7, oldS.Lck, newS.Lck);
            SetStatCell(8, oldS.Build, newS.Build);
            SetStatCell(9, oldMov, newMov);

            // Weapon compatibility & auto-return warning
            var allowedNames = new List<string>();
            if (targetCls.EquippableWeapons != null)
            {
                for (int i = 0; i < targetCls.EquippableWeapons.Count; i++)
                {
                    allowedNames.Add(PrepUnitPanelCommon.WeaponCatLabel(targetCls.EquippableWeapons[i]));
                }
            }
            weaponsListText.text = allowedNames.Count > 0 ? string.Join(" · ", allowedNames) : "无";

            if (chk.IsSameClass)
            {
                returnWarningText.text = "当前已处于该职业。";
                returnWarningText.color = PrepUiTheme.TextSecondary;
            }
            else
            {
                var returned = new List<string>();
                for (int i = 0; i < st.WeaponIds.Count; i++)
                {
                    if (Config.Weapon.TryGet(st.WeaponIds[i], out WeaponConfig w))
                    {
                        bool allowed = targetCls.EquippableWeapons != null && targetCls.EquippableWeapons.Contains(w.Category);
                        if (!allowed)
                        {
                            returned.Add($"《{w.Name}》");
                        }
                    }
                }

                if (returned.Count > 0)
                {
                    returnWarningText.text = $"<color=#F5B84B>⚠ 背包中的 {string.Join("、", returned)} 无法在此职业使用，转职后将自动退回运输队。</color>";
                }
                else
                {
                    returnWarningText.text = "<color=#5CD68A>✓ 当前背包内全部武器均可继续使用。</color>";
                }
            }

            // Innate & mastery skills preview
            if (targetCls.InnatePassiveIds != null && targetCls.InnatePassiveIds.Count > 0 &&
                Config.Passive.TryGet(targetCls.InnatePassiveIds[0], out PassiveConfig innateP))
            {
                innateSkillText.text = $"<color=#5CC8F5>在职特性：</color><b>{innateP.Name}</b>\n{innateP.Desc}";
            }
            else
            {
                innateSkillText.text = "<color=#5CC8F5>在职特性：</color>无";
            }

            if (targetCls.MasteryPassiveId.HasValue && Config.Passive.TryGet(targetCls.MasteryPassiveId.Value, out PassiveConfig mastP))
            {
                int exp = st.GetClassMasteryExp(targetCls.Id);
                string doneTag = st.IsClassMastered(targetCls.Id) ? " <color=#5CD68A>[已精通]</color>" : $" <color=#B8C4D4>({exp}/{targetCls.MasteryReqExp})</color>";
                masterySkillText.text = $"<color=#5CD68A>精通可继承：</color><b>{mastP.Name}</b>{doneTag}\n{mastP.Desc}";
            }
            else
            {
                masterySkillText.text = "<color=#5CD68A>精通可继承：</color>无";
            }

            // Footer confirm
            if (chk.IsSameClass)
            {
                footerHintText.text = "当前已处于该职业。";
                confirmButton.interactable = false;
                confirmButton.GetComponentInChildren<TMP_Text>().text = "当前职业";
            }
            else if (chk.CanReclass)
            {
                footerHintText.text = "确认后立即完成转职，不可装备的武器自动退回运输队。";
                confirmButton.interactable = true;
                confirmButton.GetComponentInChildren<TMP_Text>().text = $"确认转职为 {targetCls.Name}";
            }
            else
            {
                footerHintText.text = $"未满足条件：{chk.BlockingReason}";
                confirmButton.interactable = false;
                confirmButton.GetComponentInChildren<TMP_Text>().text = "未满足转职条件";
            }

            Image cbImg = confirmButton.GetComponent<Image>();
            TMP_Text cbTxt = confirmButton.GetComponentInChildren<TMP_Text>();
            if (cbImg != null)
            {
                cbImg.color = chk.CanReclass ? new Color(0.16f, 0.36f, 0.24f, 0.98f) : PrepUiTheme.InkBgDark;
            }
            if (cbTxt != null)
            {
                cbTxt.color = chk.CanReclass ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextMuted;
            }
        }

        private void SetStatCell(int idx, int oldVal, int newVal)
        {
            int delta = newVal - oldVal;
            if (delta > 0)
            {
                statValueTexts[idx].text = $"{oldVal}  <color=#B8C4D4>→</color>  <color=#5CD68A>{newVal}   ▲+{delta}</color>";
            }
            else if (delta < 0)
            {
                statValueTexts[idx].text = $"{oldVal}  <color=#B8C4D4>→</color>  <color=#F25C5C>{newVal}   ▼{delta}</color>";
            }
            else
            {
                statValueTexts[idx].text = $"{oldVal}  <color=#B8C4D4>→  {newVal}   —</color>";
            }
        }

        private bool TryFindAvailableManual(WeaponCategoryCfg cat, out ItemConfig manualCfg)
        {
            IReadOnlyList<ItemConfig> allItems = Config.Item.List;
            for (int i = 0; i < allItems.Count; i++)
            {
                ItemConfig it = allItems[i];
                if (it.ItemType != ItemType.ProfManual || string.IsNullOrWhiteSpace(it.StrParam))
                {
                    continue;
                }

                if (Enum.TryParse(it.StrParam.Trim(), true, out WeaponCategoryCfg itemCat) &&
                    itemCat == cat &&
                    session.RosterState.Convoy.GetItemCount(it.Id) > 0)
                {
                    manualCfg = it;
                    return true;
                }
            }

            manualCfg = null;
            return false;
        }
    }
}
