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
    /// Standalone Engage-style full-screen Skill Loadout panel:
    /// - Left column: compact roster selector
    /// - Middle column: fixed passives (personal + class innate) & dedicated cross-class mastery slots
    /// - Right column: class mastery progress bar + unlocked inheritable passive pool
    /// </summary>
    public sealed class PrepSkillsPanelView : MonoBehaviour
    {
        private bool isBuilt;
        private PrepSessionState session;
        private int selectedCharacterId;
        private Action<int> onCharacterSelected;
        private Action onUnitStateChanged;
        private Action onCloseRequested;

        private FullScreenHeaderRefs headerRefs;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private DebugDrawerRefs debugRefs;
#endif
        private RosterSidebarRefs rosterRefs;
        private readonly List<GameObject> spawnedCharRows = new List<GameObject>();

        // Middle column
        private Transform slotsContent;
        private readonly List<GameObject> spawnedSlotRows = new List<GameObject>();

        // Right column
        private TMP_Text masteryHeaderText;
        private TMP_Text masteryDetailText;
        private RectTransform masteryFillRect;
        private Transform poolContent;
        private readonly List<GameObject> spawnedPoolRows = new List<GameObject>();

        public int SelectedCharacterId => selectedCharacterId;
        public int EquippedSlotCount { get; private set; }
        public int UnlockedPoolCount { get; private set; }
        public string MasteryProgressText => masteryHeaderText != null ? masteryHeaderText.text : string.Empty;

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
                "▌ 特技配置",
                () => CycleCharacter(-1),
                () => CycleCharacter(1),
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                ToggleDebugDrawer,
#endif
                () => onCloseRequested?.Invoke());

            rosterRefs = PrepUnitPanelCommon.BuildRosterSidebar(root, width: 250f);

            // Middle column: Current unit skill slots (x: 284..1020)
            Image slotsPanel = PrepUiTheme.CreatePanel("SlotsPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            slotsPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            slotsPanel.rectTransform.anchorMax = new Vector2(0f, 1f);
            slotsPanel.rectTransform.offsetMin = new Vector2(284f, 20f);
            slotsPanel.rectTransform.offsetMax = new Vector2(1020f, -80f);

            TMP_Text slotsHdr = PrepUiTheme.CreateText("SlotsHdr", slotsPanel.transform, "当前角色特技槽位", 20f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            slotsHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            slotsHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            slotsHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            slotsHdr.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            slotsHdr.rectTransform.sizeDelta = new Vector2(-32f, 28f);

            Image sDiv = PrepUiTheme.CreateDivider("SlotsDiv", slotsPanel.transform, PrepUiTheme.GoldDim, 1f);
            sDiv.rectTransform.anchorMin = new Vector2(0f, 1f);
            sDiv.rectTransform.anchorMax = new Vector2(1f, 1f);
            sDiv.rectTransform.pivot = new Vector2(0.5f, 1f);
            sDiv.rectTransform.anchoredPosition = new Vector2(0f, -48f);
            sDiv.rectTransform.sizeDelta = new Vector2(-32f, 1f);

            slotsContent = PrepUnitPanelCommon.CreateScrollContent(slotsPanel.transform, "SlotsScroll", 16f, 16f, 14f, 58f, 10f);

            // Right column: Mastery progress + inheritable skill pool (x: 1036..1902)
            Image poolPanel = PrepUiTheme.CreatePanel("PoolPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            poolPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            poolPanel.rectTransform.anchorMax = new Vector2(1f, 1f);
            poolPanel.rectTransform.offsetMin = new Vector2(1036f, 20f);
            poolPanel.rectTransform.offsetMax = new Vector2(-18f, -80f);

            TMP_Text poolHdr = PrepUiTheme.CreateText("PoolHdr", poolPanel.transform, "已掌握的可继承特技池", 20f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            poolHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            poolHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            poolHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            poolHdr.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            poolHdr.rectTransform.sizeDelta = new Vector2(-32f, 28f);

            // Mastery progress card
            Image progCard = PrepUiTheme.CreatePanel("MasteryCard", poolPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            progCard.rectTransform.anchorMin = new Vector2(0f, 1f);
            progCard.rectTransform.anchorMax = new Vector2(1f, 1f);
            progCard.rectTransform.pivot = new Vector2(0.5f, 1f);
            progCard.rectTransform.anchoredPosition = new Vector2(0f, -52f);
            progCard.rectTransform.sizeDelta = new Vector2(-32f, 78f);

            masteryHeaderText = PrepUiTheme.CreateText("MasteryHdr", progCard.transform, string.Empty, 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            masteryHeaderText.rectTransform.anchorMin = new Vector2(0f, 1f);
            masteryHeaderText.rectTransform.anchorMax = new Vector2(1f, 1f);
            masteryHeaderText.rectTransform.pivot = new Vector2(0.5f, 1f);
            masteryHeaderText.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            masteryHeaderText.rectTransform.sizeDelta = new Vector2(-28f, 24f);

            masteryDetailText = PrepUiTheme.CreateText("MasterySub", progCard.transform, string.Empty, 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            masteryDetailText.rectTransform.anchorMin = new Vector2(0f, 1f);
            masteryDetailText.rectTransform.anchorMax = new Vector2(1f, 1f);
            masteryDetailText.rectTransform.pivot = new Vector2(0.5f, 1f);
            masteryDetailText.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            masteryDetailText.rectTransform.sizeDelta = new Vector2(-28f, 20f);

            Image barBg = PrepUiTheme.CreatePanel("BarBg", progCard.transform, new Color(0.12f, 0.16f, 0.22f, 0.95f), PrepUiTheme.GoldDim);
            barBg.rectTransform.anchorMin = new Vector2(0f, 0f);
            barBg.rectTransform.anchorMax = new Vector2(1f, 0f);
            barBg.rectTransform.pivot = new Vector2(0.5f, 0f);
            barBg.rectTransform.anchoredPosition = new Vector2(0f, 10f);
            barBg.rectTransform.sizeDelta = new Vector2(-28f, 10f);

            RectTransform fill = PrepUiTheme.CreateRect("Fill", barBg.transform);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            Image fillImg = fill.gameObject.AddComponent<Image>();
            fillImg.color = PrepUiTheme.SuccessGreen;
            fillImg.raycastTarget = false;
            masteryFillRect = fill;

            poolContent = PrepUnitPanelCommon.CreateScrollContent(poolPanel.transform, "PoolScroll", 16f, 16f, 14f, 142f, 10f);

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
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, string.Empty);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugRefs.Root != null)
            {
                debugRefs.Root.SetActive(false);
            }
#endif

            gameObject.SetActive(true);
            RefreshAll();
        }

        public void Close()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugRefs.Root != null)
            {
                debugRefs.Root.SetActive(false);
            }
#endif

            gameObject.SetActive(false);
        }

        public void SelectCharacter(int charId)
        {
            selectedCharacterId = charId;
            PrepUnitPanelCommon.EnsureValidSelectedChar(session, ref selectedCharacterId);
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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void ToggleDebugDrawer()
        {
            if (debugRefs.Root != null)
            {
                debugRefs.Root.SetActive(!debugRefs.Root.activeSelf);
            }
        }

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

            PrepUnitPanelCommon.UpdateHeaderCharLabel(headerRefs.CharSwitcherLabel, st);
            RefreshSlotsColumn(st);
            RefreshPoolColumn(st);
        }

        private void RefreshSlotsColumn(CharacterProgressionState st)
        {
            PrepUnitPanelCommon.ClearList(spawnedSlotRows);
            Config.Class.TryGet(st.CurrentClassId, out ClassConfig curCls);

            AddSectionHeader(slotsContent, spawnedSlotRows, "固定生效（不可卸下）", PrepUiTheme.GoldBright);

            List<int> personals = st.GetUnlockedPersonalPassiveIds();
            if (personals.Count == 0)
            {
                AddEmptyNote(slotsContent, spawnedSlotRows, "当前等级暂无个人特技", 38f);
            }
            else
            {
                for (int i = 0; i < personals.Count; i++)
                {
                    AddReadOnlySkillCard(personals[i], "个人特技", PrepUiTheme.GoldBright);
                }
            }

            if (curCls?.InnatePassiveIds != null && curCls.InnatePassiveIds.Count > 0)
            {
                for (int i = 0; i < curCls.InnatePassiveIds.Count; i++)
                {
                    AddReadOnlySkillCard(curCls.InnatePassiveIds[i], $"在职 · {curCls.Name}", PrepUiTheme.CyanGlow);
                }
            }
            else
            {
                AddEmptyNote(slotsContent, spawnedSlotRows, "当前职业无额外在职特性", 38f);
            }

            int maxSlots = Config.IsLoaded && Config.GlobalConst != null
                ? Config.GlobalConst.MaxCrossClassPassives
                : BattleUnit.DefaultMaxEquippedPassives;
            EquippedSlotCount = st.EquippedCrossClassPassiveIds.Count;

            AddSectionHeader(slotsContent, spawnedSlotRows, $"跨职业精通槽（{EquippedSlotCount} / {maxSlots} · 可自由装卸）", PrepUiTheme.SuccessGreen);

            for (int i = 0; i < maxSlots; i++)
            {
                if (i < st.EquippedCrossClassPassiveIds.Count &&
                    Config.Passive.TryGet(st.EquippedCrossClassPassiveIds[i], out PassiveConfig p))
                {
                    int pid = p.Id;
                    Image card = PrepUiTheme.CreatePanel($"Slot_{i}", slotsContent, PrepUiTheme.InkBgRowSelected, PrepUiTheme.GoldBright);
                    card.gameObject.AddComponent<LayoutElement>().preferredHeight = 86f;

                    TMP_Text title = PrepUiTheme.CreateText("Name", card.transform, $"槽位 {i + 1}：{p.Name}", 17f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
                    title.rectTransform.anchorMin = new Vector2(0f, 1f);
                    title.rectTransform.anchorMax = new Vector2(1f, 1f);
                    title.rectTransform.pivot = new Vector2(0.5f, 1f);
                    title.rectTransform.anchoredPosition = new Vector2(0f, -12f);
                    title.rectTransform.sizeDelta = new Vector2(-120f, 24f);

                    TMP_Text desc = PrepUiTheme.CreateText("Desc", card.transform, p.Desc, 14f, PrepUiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
                    desc.rectTransform.anchorMin = Vector2.zero;
                    desc.rectTransform.anchorMax = Vector2.one;
                    desc.rectTransform.offsetMin = new Vector2(14f, 10f);
                    desc.rectTransform.offsetMax = new Vector2(-108f, -40f);

                    Button removeBtn = PrepUiTheme.CreateButton("Unequip", card.transform, "卸下", 13f, PrepUiTheme.InkBgDark, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
                    PrepUnitPanelCommon.PlaceRightSmallBtn(removeBtn, -12f, 76f, 34f);
                    removeBtn.onClick.AddListener(() =>
                    {
                        bool ok = st.TryToggleCrossClassPassive(pid, out string msg);
                        PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                        if (ok) NotifyChanged();
                    });

                    spawnedSlotRows.Add(card.gameObject);
                }
                else
                {
                    Image empty = PrepUiTheme.CreatePanel($"SlotEmpty_{i}", slotsContent, new Color(0.05f, 0.08f, 0.12f, 0.45f), new Color(0.45f, 0.42f, 0.30f, 0.55f));
                    empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 86f;
                    TMP_Text txt = PrepUiTheme.CreateText("EmptyLbl", empty.transform, $"槽位 {i + 1}（空）— 点击右侧已掌握特技装配", 14f, PrepUiTheme.TextMuted, TextAlignmentOptions.Center);
                    PrepUiTheme.Stretch(txt.rectTransform, 14f, 4f, 14f, 4f);
                    spawnedSlotRows.Add(empty.gameObject);
                }
            }
        }

        private void RefreshPoolColumn(CharacterProgressionState st)
        {
            Config.Class.TryGet(st.CurrentClassId, out ClassConfig curCls);
            int curExp = curCls != null ? st.GetClassMasteryExp(curCls.Id) : 0;
            int reqExp = curCls != null ? Math.Max(0, curCls.MasteryReqExp) : 0;
            bool mastered = curCls != null && st.IsClassMastered(curCls.Id);
            string goalName = curCls != null && curCls.MasteryPassiveId.HasValue && Config.Passive.TryGet(curCls.MasteryPassiveId.Value, out PassiveConfig mp)
                ? mp.Name
                : "无";

            masteryHeaderText.text = curCls != null
                ? $"当前职业「{curCls.Name}」精通：{curExp} / {reqExp}" + (mastered ? "  <color=#5CD68A>✓ 已解锁</color>" : string.Empty)
                : "当前职业精通";
            masteryDetailText.text = $"精通奖励特技：《{goalName}》（解锁后转职亦可继续装备）";
            float ratio = reqExp > 0 ? Mathf.Clamp01((float)curExp / reqExp) : 0f;
            masteryFillRect.anchorMax = new Vector2(ratio, 1f);

            PrepUnitPanelCommon.ClearList(spawnedPoolRows);
            UnlockedPoolCount = st.UnlockedMasteryPassiveIds.Count;

            if (st.UnlockedMasteryPassiveIds.Count == 0)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                const string hint = "尚未精通任何职业。\n可通过战后结算积累精通，或点击右上角「⚙ 调试」+50 职业精通体验。";
#else
                const string hint = "尚未精通任何职业。\n战后结算可积累职业精通，精通后即可解锁对应特技。";
#endif
                AddEmptyNote(poolContent, spawnedPoolRows, hint, 90f);
                return;
            }

            int maxSlots = Config.IsLoaded && Config.GlobalConst != null
                ? Config.GlobalConst.MaxCrossClassPassives
                : BattleUnit.DefaultMaxEquippedPassives;

            for (int i = 0; i < st.UnlockedMasteryPassiveIds.Count; i++)
            {
                int pid = st.UnlockedMasteryPassiveIds[i];
                if (!Config.Passive.TryGet(pid, out PassiveConfig p)) continue;

                int equippedIndex = FindEquippedIndex(st.EquippedCrossClassPassiveIds, pid);
                bool isEquipped = equippedIndex >= 0;
                bool isClassInnate = curCls?.InnatePassiveIds != null && PrepUnitPanelCommon.ContainsInt(curCls.InnatePassiveIds, pid);

                Image card = PrepUiTheme.CreatePanel(
                    $"Pool_{pid}",
                    poolContent,
                    isEquipped ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow,
                    isEquipped ? PrepUiTheme.SuccessGreen : PrepUiTheme.GoldDim);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 82f;

                string statusTag = isEquipped
                    ? $" <color=#5CD68A>[已装于槽位 {equippedIndex + 1}]</color>"
                    : (isClassInnate ? " <color=#5CC8F5>[当前职业自带]</color>" : string.Empty);

                TMP_Text title = PrepUiTheme.CreateText("Name", card.transform, $"{p.Name}{statusTag}", 17f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                title.rectTransform.anchorMin = new Vector2(0f, 1f);
                title.rectTransform.anchorMax = new Vector2(1f, 1f);
                title.rectTransform.pivot = new Vector2(0.5f, 1f);
                title.rectTransform.anchoredPosition = new Vector2(0f, -10f);
                title.rectTransform.sizeDelta = new Vector2(-148f, 24f);

                TMP_Text desc = PrepUiTheme.CreateText("Desc", card.transform, p.Desc, 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
                desc.rectTransform.anchorMin = Vector2.zero;
                desc.rectTransform.anchorMax = Vector2.one;
                desc.rectTransform.offsetMin = new Vector2(14f, 10f);
                desc.rectTransform.offsetMax = new Vector2(-132f, -38f);

                bool slotFull = !isEquipped && st.EquippedCrossClassPassiveIds.Count >= maxSlots;
                string btnLbl = isEquipped ? "卸下" : (isClassInnate ? "已生效" : (slotFull ? "槽位已满" : "装入空槽"));
                Button actionBtn = PrepUiTheme.CreateButton(
                    "ToggleBtn",
                    card.transform,
                    btnLbl,
                    13f,
                    isEquipped ? PrepUiTheme.InkBgDark : (slotFull || isClassInnate ? PrepUiTheme.InkBgDark : new Color(0.42f, 0.31f, 0.10f, 0.96f)),
                    isEquipped ? PrepUiTheme.TextSecondary : (slotFull || isClassInnate ? PrepUiTheme.TextMuted : PrepUiTheme.GoldBright),
                    isEquipped ? PrepUiTheme.GoldDim : (slotFull || isClassInnate ? PrepUiTheme.GoldDim : PrepUiTheme.GoldBright));
                PrepUnitPanelCommon.PlaceRightSmallBtn(actionBtn, -12f, 106f, 34f);
                actionBtn.interactable = !isClassInnate;
                actionBtn.onClick.AddListener(() =>
                {
                    bool ok = st.TryToggleCrossClassPassive(pid, out string msg);
                    PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                    if (ok) NotifyChanged();
                });

                spawnedPoolRows.Add(card.gameObject);
            }
        }

        private void AddReadOnlySkillCard(int passiveId, string tag, Color tagColor)
        {
            if (!Config.Passive.TryGet(passiveId, out PassiveConfig p)) return;
            Image card = PrepUiTheme.CreatePanel($"Fixed_{passiveId}", slotsContent, PrepUiTheme.InkBgRow, PrepUiTheme.GoldDim);
            card.gameObject.AddComponent<LayoutElement>().preferredHeight = 74f;

            TMP_Text name = PrepUiTheme.CreateText("Name", card.transform, p.Name, 17f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            name.rectTransform.anchorMin = new Vector2(0f, 1f);
            name.rectTransform.anchorMax = new Vector2(1f, 1f);
            name.rectTransform.pivot = new Vector2(0.5f, 1f);
            name.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            name.rectTransform.sizeDelta = new Vector2(-150f, 24f);

            TMP_Text tagTxt = PrepUiTheme.CreateText("Tag", card.transform, tag, 13f, tagColor, TextAlignmentOptions.Right, FontStyles.Bold);
            tagTxt.rectTransform.anchorMin = new Vector2(1f, 1f);
            tagTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            tagTxt.rectTransform.pivot = new Vector2(1f, 1f);
            tagTxt.rectTransform.anchoredPosition = new Vector2(-14f, -12f);
            tagTxt.rectTransform.sizeDelta = new Vector2(130f, 22f);

            TMP_Text desc = PrepUiTheme.CreateText("Desc", card.transform, p.Desc, 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            desc.rectTransform.anchorMin = Vector2.zero;
            desc.rectTransform.anchorMax = Vector2.one;
            desc.rectTransform.offsetMin = new Vector2(14f, 8f);
            desc.rectTransform.offsetMax = new Vector2(-14f, -36f);

            spawnedSlotRows.Add(card.gameObject);
        }

        private static void AddSectionHeader(Transform parent, List<GameObject> spawned, string title, Color color)
        {
            TMP_Text t = PrepUiTheme.CreateText("Sec", parent, title, 15f, color, TextAlignmentOptions.Left, FontStyles.Bold);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
            spawned.Add(t.gameObject);
        }

        private static void AddEmptyNote(Transform parent, List<GameObject> spawned, string msg, float height)
        {
            TMP_Text t = PrepUiTheme.CreateText("Note", parent, msg, 14f, PrepUiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Normal, enableWordWrap: true);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            spawned.Add(t.gameObject);
        }

        private static int FindEquippedIndex(IReadOnlyList<int> list, int passiveId)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == passiveId) return i;
            }

            return -1;
        }
    }
}
