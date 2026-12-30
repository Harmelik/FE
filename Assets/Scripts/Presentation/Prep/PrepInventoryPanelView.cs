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
    /// Standalone Engage-style full-screen Inventory & Convoy panel:
    /// - Left column: compact roster selector
    /// - Middle column: character header, contextual trauma cure banner, spacious 5-slot backpack, live primary weapon/AS preview
    /// - Right column: categorized Convoy warehouse with weapon filters
    /// </summary>
    public sealed class PrepInventoryPanelView : MonoBehaviour
    {
        private const int TraumaCureItemId = 201;

        private static readonly string[] FilterLabels =
        {
            "全部", "剑", "枪", "斧", "弓·弩", "魔导", "道具"
        };

        private bool isBuilt;
        private PrepSessionState session;
        private int selectedCharacterId;
        private int activeFilterIndex;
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
        private TMP_Text profileNameText;
        private TMP_Text profileProfsText;
        private GameObject traumaBannerRoot;
        private Button cureTraumaButton;
        private TMP_Text backpackHeaderText;
        private RectTransform backpackContainerRect;
        private Transform backpackListRoot;
        private readonly List<GameObject> spawnedBackpackSlots = new List<GameObject>();
        private TMP_Text combatPreviewText;

        // Right column
        private readonly List<Button> filterButtons = new List<Button>();
        private Transform convoyContent;
        private readonly List<GameObject> spawnedConvoyRows = new List<GameObject>();

        public int SelectedCharacterId => selectedCharacterId;
        public int BackpackFilledCount { get; private set; }
        public int ConvoyVisibleRowCount => spawnedConvoyRows.Count;
        public string ActiveFilter => FilterLabels[Mathf.Clamp(activeFilterIndex, 0, FilterLabels.Length - 1)];
        public bool IsTraumaBannerVisible => traumaBannerRoot != null && traumaBannerRoot.activeSelf;
        public string CombatPreviewText => combatPreviewText != null ? combatPreviewText.text : string.Empty;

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
                "▌ 装备 & 运输队",
                () => CycleCharacter(-1),
                () => CycleCharacter(1),
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                ToggleDebugDrawer,
#endif
                () => onCloseRequested?.Invoke());

            rosterRefs = PrepUnitPanelCommon.BuildRosterSidebar(root, width: 250f);

            // Middle column: 5-slot backpack + live weapon/AS preview (x: 284..940, width 656)
            Image midPanel = PrepUiTheme.CreatePanel("BackpackPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            midPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            midPanel.rectTransform.anchorMax = new Vector2(0f, 1f);
            midPanel.rectTransform.offsetMin = new Vector2(284f, 20f);
            midPanel.rectTransform.offsetMax = new Vector2(940f, -80f);

            profileNameText = PrepUiTheme.CreateText("ProfileName", midPanel.transform, string.Empty, 22f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            profileNameText.rectTransform.anchorMin = new Vector2(0f, 1f);
            profileNameText.rectTransform.anchorMax = new Vector2(1f, 1f);
            profileNameText.rectTransform.pivot = new Vector2(0.5f, 1f);
            profileNameText.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            profileNameText.rectTransform.sizeDelta = new Vector2(-32f, 30f);

            profileProfsText = PrepUiTheme.CreateText("ProfileProfs", midPanel.transform, string.Empty, 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            profileProfsText.rectTransform.anchorMin = new Vector2(0f, 1f);
            profileProfsText.rectTransform.anchorMax = new Vector2(1f, 1f);
            profileProfsText.rectTransform.pivot = new Vector2(0.5f, 1f);
            profileProfsText.rectTransform.anchoredPosition = new Vector2(0f, -46f);
            profileProfsText.rectTransform.sizeDelta = new Vector2(-32f, 24f);

            // Contextual Trauma Cure Banner (shown only when HasTrauma)
            Image traumaBar = PrepUiTheme.CreatePanel("TraumaBanner", midPanel.transform, new Color(0.34f, 0.10f, 0.12f, 0.96f), PrepUiTheme.ErrorRed);
            traumaBannerRoot = traumaBar.gameObject;
            traumaBar.rectTransform.anchorMin = new Vector2(0f, 1f);
            traumaBar.rectTransform.anchorMax = new Vector2(1f, 1f);
            traumaBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            traumaBar.rectTransform.anchoredPosition = new Vector2(0f, -78f);
            traumaBar.rectTransform.sizeDelta = new Vector2(-28f, 48f);

            TMP_Text traumaTxt = PrepUiTheme.CreateText("TraumaText", traumaBar.transform, "创伤中：出战全属性 -2 + 弱点《战地创伤》", 14f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            traumaTxt.rectTransform.anchorMin = new Vector2(0f, 0f);
            traumaTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            traumaTxt.rectTransform.offsetMin = new Vector2(14f, 2f);
            traumaTxt.rectTransform.offsetMax = new Vector2(-176f, -2f);

            cureTraumaButton = PrepUiTheme.CreateButton("CureBtn", traumaBar.transform, "使用安神药膏", 13f, new Color(0.16f, 0.34f, 0.22f, 0.98f), PrepUiTheme.SuccessGreen, PrepUiTheme.SuccessGreen);
            PrepUnitPanelCommon.PlaceRightSmallBtn(cureTraumaButton, -10f, 154f, 32f);
            cureTraumaButton.onClick.AddListener(OnCureTraumaClicked);
            traumaBannerRoot.SetActive(false);

            // Backpack header + 5 spacious slot cards
            backpackContainerRect = PrepUiTheme.CreateRect("BackpackContainer", midPanel.transform);
            backpackContainerRect.anchorMin = Vector2.zero;
            backpackContainerRect.anchorMax = Vector2.one;
            backpackContainerRect.offsetMin = new Vector2(16f, 152f);
            backpackContainerRect.offsetMax = new Vector2(-16f, -84f);

            backpackHeaderText = PrepUiTheme.CreateText("BpHdr", backpackContainerRect, "个人背包（0 / 5）", 17f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            backpackHeaderText.rectTransform.anchorMin = new Vector2(0f, 1f);
            backpackHeaderText.rectTransform.anchorMax = new Vector2(1f, 1f);
            backpackHeaderText.rectTransform.pivot = new Vector2(0.5f, 1f);
            backpackHeaderText.rectTransform.anchoredPosition = Vector2.zero;
            backpackHeaderText.rectTransform.sizeDelta = new Vector2(0f, 28f);

            TMP_Text bpHint = PrepUiTheme.CreateText("BpHint", backpackContainerRect, "0号位为主手武器 · 最多携带 5 件武器/消耗品", 13f, PrepUiTheme.TextMuted, TextAlignmentOptions.Right);
            bpHint.rectTransform.anchorMin = new Vector2(0.35f, 1f);
            bpHint.rectTransform.anchorMax = new Vector2(1f, 1f);
            bpHint.rectTransform.pivot = new Vector2(1f, 1f);
            bpHint.rectTransform.anchoredPosition = new Vector2(0f, -2f);
            bpHint.rectTransform.sizeDelta = new Vector2(0f, 24f);

            RectTransform listRect = PrepUiTheme.CreateRect("BpList", backpackContainerRect);
            listRect.anchorMin = new Vector2(0f, 0f);
            listRect.anchorMax = new Vector2(1f, 1f);
            listRect.offsetMin = Vector2.zero;
            listRect.offsetMax = new Vector2(0f, -34f);

            VerticalLayoutGroup vlg = listRect.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            backpackListRoot = listRect;

            // Bottom live primary weapon & AS preview card
            Image previewCard = PrepUiTheme.CreatePanel("CombatPreviewCard", midPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBorder);
            previewCard.rectTransform.anchorMin = new Vector2(0f, 0f);
            previewCard.rectTransform.anchorMax = new Vector2(1f, 0f);
            previewCard.rectTransform.pivot = new Vector2(0.5f, 0f);
            previewCard.rectTransform.anchoredPosition = new Vector2(0f, 16f);
            previewCard.rectTransform.sizeDelta = new Vector2(-32f, 118f);

            TMP_Text pvHdr = PrepUiTheme.CreateText("PvHdr", previewCard.transform, "当前主手实战面板预览", 14f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            pvHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            pvHdr.rectTransform.anchorMax = new Vector2(1f, 1f);
            pvHdr.rectTransform.pivot = new Vector2(0.5f, 1f);
            pvHdr.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            pvHdr.rectTransform.sizeDelta = new Vector2(-28f, 22f);

            combatPreviewText = PrepUiTheme.CreateText("PvBody", previewCard.transform, string.Empty, 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            combatPreviewText.rectTransform.anchorMin = Vector2.zero;
            combatPreviewText.rectTransform.anchorMax = Vector2.one;
            combatPreviewText.rectTransform.offsetMin = new Vector2(16f, 12f);
            combatPreviewText.rectTransform.offsetMax = new Vector2(-16f, -38f);
            combatPreviewText.enableAutoSizing = true;
            combatPreviewText.fontSizeMin = 12;
            combatPreviewText.fontSizeMax = 16;

            // Right column: Categorized Convoy warehouse (x: 956..1902)
            Image convoyPanel = PrepUiTheme.CreatePanel("ConvoyPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            convoyPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            convoyPanel.rectTransform.anchorMax = new Vector2(1f, 1f);
            convoyPanel.rectTransform.offsetMin = new Vector2(956f, 20f);
            convoyPanel.rectTransform.offsetMax = new Vector2(-18f, -80f);

            TMP_Text convoyHdr = PrepUiTheme.CreateText("ConvoyHdr", convoyPanel.transform, "运输队仓库", 20f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            convoyHdr.rectTransform.anchorMin = new Vector2(0f, 1f);
            convoyHdr.rectTransform.anchorMax = new Vector2(0f, 1f);
            convoyHdr.rectTransform.pivot = new Vector2(0f, 1f);
            convoyHdr.rectTransform.anchoredPosition = new Vector2(18f, -14f);
            convoyHdr.rectTransform.sizeDelta = new Vector2(160f, 30f);

            // Filter chip bar
            RectTransform filterBar = PrepUiTheme.CreateRect("FilterBar", convoyPanel.transform);
            filterBar.anchorMin = new Vector2(0f, 1f);
            filterBar.anchorMax = new Vector2(1f, 1f);
            filterBar.pivot = new Vector2(0.5f, 1f);
            filterBar.anchoredPosition = new Vector2(0f, -52f);
            filterBar.sizeDelta = new Vector2(-32f, 36f);

            HorizontalLayoutGroup fhlg = filterBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            fhlg.spacing = 8f;
            fhlg.childControlWidth = true;
            fhlg.childControlHeight = true;
            fhlg.childForceExpandWidth = true;
            fhlg.childForceExpandHeight = true;

            filterButtons.Clear();
            for (int i = 0; i < FilterLabels.Length; i++)
            {
                int idx = i;
                Button fb = PrepUiTheme.CreateButton($"Filter_{i}", filterBar, FilterLabels[i], 14f, PrepUiTheme.InkBgRow, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
                fb.onClick.AddListener(() => SetFilter(idx));
                filterButtons.Add(fb);
            }

            Image convDiv = PrepUiTheme.CreateDivider("ConvoyDiv", convoyPanel.transform, PrepUiTheme.GoldDim, 1f);
            convDiv.rectTransform.anchorMin = new Vector2(0f, 1f);
            convDiv.rectTransform.anchorMax = new Vector2(1f, 1f);
            convDiv.rectTransform.pivot = new Vector2(0.5f, 1f);
            convDiv.rectTransform.anchoredPosition = new Vector2(0f, -98f);
            convDiv.rectTransform.sizeDelta = new Vector2(-32f, 1f);

            convoyContent = PrepUnitPanelCommon.CreateScrollContent(convoyPanel.transform, "ConvoyScroll", 16f, 16f, 14f, 108f, 8f);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Build collapsible debug drawer last so it renders on top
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

        public void SetFilter(int filterIndex)
        {
            activeFilterIndex = Mathf.Clamp(filterIndex, 0, FilterLabels.Length - 1);
            RefreshAll();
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
            RefreshMiddleColumn(st);
            RefreshFilterChips();
            RefreshConvoy(st);
        }

        private void RefreshMiddleColumn(CharacterProgressionState st)
        {
            Config.Character.TryGet(st.CharacterId, out CharacterConfig ch);
            Config.Class.TryGet(st.CurrentClassId, out ClassConfig cls);
            StatBlock9Runtime s = st.CurrentStats;

            profileNameText.text = $"{(ch != null ? ch.Name : st.CharacterId.ToString())}   Lv.{st.Level}   {(cls != null ? cls.Name : string.Empty)}";

            var profNames = new List<string>();
            foreach (WeaponCategoryCfg p in st.UnlockedProficiencies)
            {
                profNames.Add(PrepUnitPanelCommon.WeaponCatLabel(p));
            }
            var forbNames = new List<string>();
            if (ch?.ForbiddenProfs != null)
            {
                for (int i = 0; i < ch.ForbiddenProfs.Count; i++)
                {
                    forbNames.Add(PrepUnitPanelCommon.WeaponCatLabel(ch.ForbiddenProfs[i]));
                }
            }
            profileProfsText.text = $"资质：{(profNames.Count > 0 ? string.Join("·", profNames) : "无")}   |   禁修：{(forbNames.Count > 0 ? string.Join("·", forbNames) : "无")}   |   体格 {s.Build}";

            // Dynamic trauma banner shifts backpack top cleanly so no dead gap appears when healthy
            traumaBannerRoot.SetActive(st.HasTrauma);
            if (st.HasTrauma)
            {
                int salveCount = session.RosterState.Convoy.GetItemCount(TraumaCureItemId);
                cureTraumaButton.interactable = salveCount > 0;
                cureTraumaButton.GetComponentInChildren<TMP_Text>().text = $"使用安神药膏 (×{salveCount})";
                backpackContainerRect.offsetMax = new Vector2(-16f, -138f);
            }
            else
            {
                backpackContainerRect.offsetMax = new Vector2(-16f, -84f);
            }

            // 5 spacious backpack slot cards
            BackpackFilledCount = st.TotalInventoryCount;
            backpackHeaderText.text = $"个人背包（{st.TotalInventoryCount} / {BattleUnit.MaxInventoryCapacity}）";
            PrepUnitPanelCommon.ClearList(spawnedBackpackSlots);

            int rendered = 0;
            int primary = st.EquippedWeaponIndex;
            for (int i = 0; i < st.WeaponIds.Count && rendered < BattleUnit.MaxInventoryCapacity; i++)
            {
                int slotIdx = i;
                Config.Weapon.TryGet(st.WeaponIds[i], out WeaponConfig w);
                bool isPrimary = i == primary;
                bool legal = st.CanEquipWeapon(w, out string equipReason);

                Image card = PrepUiTheme.CreatePanel(
                    $"BpWpn_{i}",
                    backpackListRoot,
                    isPrimary ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow,
                    isPrimary ? PrepUiTheme.GoldBright : PrepUiTheme.GoldDim);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 68f;

                string pfx = isPrimary ? "<color=#F5D67A>[主手]</color> " : string.Empty;
                string prf = w?.ExclusiveCharacterIds != null && w.ExclusiveCharacterIds.Count > 0 ? " <color=#F5D67A>[专属]</color>" : string.Empty;
                string weaponName = w?.Name ?? $"失效武器 #{st.WeaponIds[i]}";
                TMP_Text nameTxt = PrepUiTheme.CreateText("Name", card.transform, $"{pfx}{weaponName}{prf}", 17f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                nameTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                nameTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                nameTxt.rectTransform.offsetMin = new Vector2(14f, 4f);
                nameTxt.rectTransform.offsetMax = new Vector2(-150f, 28f);

                string meta = w == null ? "配置已失效" :
                    $"{PrepUnitPanelCommon.WeaponCatLabel(w.Category)}  ·  威 {w.Might}  ·  命 {w.Hit}  ·  重 {w.Weight}  ·  射程 {w.MinRange}-{w.MaxRange}";
                if (!legal) meta = $"代持 · {equipReason}  ·  {meta}";
                TMP_Text metaTxt = PrepUiTheme.CreateText("Meta", card.transform, meta, 13f, legal ? PrepUiTheme.TextSecondary : PrepUiTheme.TextMuted, TextAlignmentOptions.Left);
                metaTxt.enableAutoSizing = true;
                metaTxt.fontSizeMin = 10;
                metaTxt.fontSizeMax = 13;
                metaTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                metaTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                metaTxt.rectTransform.offsetMin = new Vector2(14f, -24f);
                metaTxt.rectTransform.offsetMax = new Vector2(-150f, 2f);

                if (!isPrimary)
                {
                    Button eqBtn = PrepUiTheme.CreateButton("Equip", card.transform, "设主", 13f, PrepUiTheme.InkBgDark, legal ? PrepUiTheme.GoldBright : PrepUiTheme.TextMuted, PrepUiTheme.GoldDim);
                    eqBtn.interactable = legal;
                    PrepUnitPanelCommon.PlaceRightSmallBtn(eqBtn, -76f, 62f, 32f);
                    eqBtn.onClick.AddListener(() =>
                    {
                        if (st.TryPromoteWeaponToPrimary(slotIdx)) NotifyChanged();
                    });
                }

                Button storeBtn = PrepUiTheme.CreateButton("Store", card.transform, "存库", 13f, PrepUiTheme.InkBgDark, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
                PrepUnitPanelCommon.PlaceRightSmallBtn(storeBtn, -10f, 58f, 32f);
                storeBtn.onClick.AddListener(() =>
                {
                    bool ok = st.TryStoreWeaponToConvoy(slotIdx, session.RosterState.Convoy, out string msg);
                    PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                    if (ok) NotifyChanged();
                });

                spawnedBackpackSlots.Add(card.gameObject);
                rendered++;
            }

            for (int i = 0; i < st.Consumables.Count && rendered < BattleUnit.MaxInventoryCapacity; i++)
            {
                int slotIdx = i;
                ConsumableBackpackEntry entry = st.Consumables[i];
                Config.Item.TryGet(entry.ItemId, out ItemConfig it);

                Image card = PrepUiTheme.CreatePanel($"BpIt_{i}", backpackListRoot, PrepUiTheme.InkBgRow, PrepUiTheme.GoldDim);
                card.gameObject.AddComponent<LayoutElement>().preferredHeight = 68f;

                TMP_Text nameTxt = PrepUiTheme.CreateText("Name", card.transform, it?.Name ?? $"失效道具 #{entry.ItemId}", 17f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                nameTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                nameTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                nameTxt.rectTransform.offsetMin = new Vector2(14f, 4f);
                nameTxt.rectTransform.offsetMax = new Vector2(-84f, 28f);

                string itemType = it == null ? "配置已失效" : it.UsableInBattle ? "战内消耗品" : "整备代持，存库后使用";
                string itemMeta = it == null ? itemType : $"{itemType}  ·  剩余 {entry.RemainingUses}/{it.MaxUses} 次  ·  {it.Desc}";
                TMP_Text metaTxt = PrepUiTheme.CreateText("Meta", card.transform, itemMeta, 13f,
                    it == null ? PrepUiTheme.TextMuted : PrepUiTheme.SuccessGreen, TextAlignmentOptions.Left);
                metaTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                metaTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                metaTxt.rectTransform.offsetMin = new Vector2(14f, -24f);
                metaTxt.rectTransform.offsetMax = new Vector2(-84f, 2f);

                Button storeBtn = PrepUiTheme.CreateButton("Store", card.transform, "存库", 13f, PrepUiTheme.InkBgDark, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
                PrepUnitPanelCommon.PlaceRightSmallBtn(storeBtn, -10f, 58f, 32f);
                storeBtn.onClick.AddListener(() =>
                {
                    bool ok = st.TryStoreConsumableToConvoy(slotIdx, session.RosterState.Convoy, out string msg);
                    PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                    if (ok) NotifyChanged();
                });

                spawnedBackpackSlots.Add(card.gameObject);
                rendered++;
            }

            while (rendered < BattleUnit.MaxInventoryCapacity)
            {
                Image empty = PrepUiTheme.CreatePanel($"BpEmpty_{rendered}", backpackListRoot, new Color(0.05f, 0.08f, 0.12f, 0.45f), new Color(0.32f, 0.30f, 0.24f, 0.50f));
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 68f;
                TMP_Text emptyTxt = PrepUiTheme.CreateText("EmptyLbl", empty.transform, $"空槽位 {rendered + 1}", 14f, PrepUiTheme.TextMuted, TextAlignmentOptions.Center);
                PrepUiTheme.Stretch(emptyTxt.rectTransform);
                spawnedBackpackSlots.Add(empty.gameObject);
                rendered++;
            }

            // Live combat stats preview for primary weapon
            if (primary >= 0 && Config.Weapon.TryGet(st.WeaponIds[primary], out var pw))
            {
                var panel = PrepShopService.ComputeWeaponEquipPreview(st, pw);
                string attack = pw.DamageType == DamageTypeCfg.Magical ? "法攻" : "物攻";
                string trauma = st.HasTrauma ? "  <color=#F25C5C>[含创伤-2]</color>" : string.Empty;
                combatPreviewText.text =
                    $"主手：<b>{pw.Name}</b>{trauma}    射程 {panel.RangeLabel.Current}    重量 {panel.Weight.Current}\n" +
                    $"{attack} <color=#F5D67A>{panel.Atk.Current}</color>   ·   命中 {panel.Hit.Current}   ·   暴击 {panel.Crit.Current}\n" +
                    $"实际攻速 <color=#F5D67A>{panel.AttackSpeed.Current}</color>   ·   回避 {panel.Avoid.Current}   ·   必避 {panel.Dodge.Current}";
            }
            else
            {
                combatPreviewText.text = "当前未装备主手武器，请从右侧运输队选取。";
            }
        }

        private void RefreshFilterChips()
        {
            for (int i = 0; i < filterButtons.Count; i++)
            {
                bool active = i == activeFilterIndex;
                Image bg = filterButtons[i].GetComponent<Image>();
                TMP_Text lbl = filterButtons[i].GetComponentInChildren<TMP_Text>();
                if (bg != null) bg.color = active ? new Color(0.46f, 0.34f, 0.10f, 0.98f) : PrepUiTheme.InkBgRow;
                if (lbl != null) lbl.color = active ? PrepUiTheme.GoldBright : PrepUiTheme.TextSecondary;
            }
        }

        private void RefreshConvoy(CharacterProgressionState st)
        {
            PrepUnitPanelCommon.ClearList(spawnedConvoyRows);
            bool full = st.TotalInventoryCount >= BattleUnit.MaxInventoryCapacity;

            if (activeFilterIndex != 6) // Weapons shown unless filtering "道具"
            {
                List<KeyValuePair<int, int>> weapons = session.RosterState.Convoy.GetWeaponEntries();
                for (int i = 0; i < weapons.Count; i++)
                {
                    int wId = weapons[i].Key;
                    int qty = weapons[i].Value;
                    if (!Config.Weapon.TryGet(wId, out WeaponConfig w)) continue;
                    if (!MatchesWeaponFilter(w.Category, activeFilterIndex)) continue;

                    bool canEquip = st.CanEquipWeapon(w, out string reason);
                    Image row = PrepUiTheme.CreatePanel(
                        $"CvWpn_{wId}",
                        convoyContent,
                        canEquip ? PrepUiTheme.InkBgRow : new Color(0.09f, 0.10f, 0.13f, 0.68f),
                        canEquip ? PrepUiTheme.GoldDim : PrepUiTheme.TextMuted);
                    row.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;

                    string tag = !canEquip
                        ? $" <color=#F25C5C>[{reason}]</color>"
                        : (w.ExclusiveCharacterIds != null && w.ExclusiveCharacterIds.Count > 0 ? " <color=#F5D67A>[专属]</color>" : string.Empty);

                    TMP_Text title = PrepUiTheme.CreateText("Title", row.transform, $"{w.Name}  <color=#B8C4D4>×{qty}</color>{tag}", 16f, canEquip ? PrepUiTheme.TextPrimary : PrepUiTheme.TextMuted, TextAlignmentOptions.Left, FontStyles.Bold);
                    title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                    title.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                    title.rectTransform.offsetMin = new Vector2(14f, 2f);
                    title.rectTransform.offsetMax = new Vector2(-128f, 24f);

                    string sub = $"{PrepUnitPanelCommon.WeaponCatLabel(w.Category)}  ·  威 {w.Might}  ·  命 {w.Hit}  ·  重 {w.Weight}  ·  射程 {w.MinRange}-{w.MaxRange}";
                    TMP_Text subTxt = PrepUiTheme.CreateText("Sub", row.transform, sub, 13f, canEquip ? PrepUiTheme.TextSecondary : PrepUiTheme.TextMuted, TextAlignmentOptions.Left);
                    subTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                    subTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                    subTxt.rectTransform.offsetMin = new Vector2(14f, -22f);
                    subTxt.rectTransform.offsetMax = new Vector2(-128f, 2f);

                    bool enabled = canEquip && !full;
                    Button takeBtn = PrepUiTheme.CreateButton(
                        "Take",
                        row.transform,
                        canEquip ? (full ? "背包已满" : "收入背包") : "不可用",
                        13f,
                        enabled ? new Color(0.42f, 0.31f, 0.10f, 0.96f) : PrepUiTheme.InkBgDark,
                        enabled ? PrepUiTheme.GoldBright : PrepUiTheme.TextMuted,
                        enabled ? PrepUiTheme.GoldBright : PrepUiTheme.GoldDim);
                    PrepUnitPanelCommon.PlaceRightSmallBtn(takeBtn, -12f, 102f, 34f);
                    takeBtn.interactable = enabled;
                    takeBtn.onClick.AddListener(() =>
                    {
                        bool ok = st.TryEquipWeaponFromConvoy(wId, session.RosterState.Convoy, out string msg);
                        PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                        if (ok) NotifyChanged();
                    });

                    spawnedConvoyRows.Add(row.gameObject);
                }
            }

            if (activeFilterIndex == 0 || activeFilterIndex == 6) // "全部" or "道具"
            {
                List<KeyValuePair<int, int>> items = session.RosterState.Convoy.GetItemEntries();
                for (int i = 0; i < items.Count; i++)
                {
                    int itId = items[i].Key;
                    int qty = items[i].Value;
                    if (!Config.Item.TryGet(itId, out ItemConfig it) || !it.UsableInBattle) continue;

                    Image row = PrepUiTheme.CreatePanel($"CvIt_{itId}", convoyContent, PrepUiTheme.InkBgRow, PrepUiTheme.GoldDim);
                    row.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;

                    TMP_Text title = PrepUiTheme.CreateText("Title", row.transform, $"{it.Name}  <color=#8DD8A6>×{qty}</color>", 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
                    title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                    title.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                    title.rectTransform.offsetMin = new Vector2(14f, 2f);
                    title.rectTransform.offsetMax = new Vector2(-128f, 24f);

                    TMP_Text subTxt = PrepUiTheme.CreateText("Sub", row.transform, $"战内消耗品  ·  {it.MaxUses} 次  ·  {it.Desc}", 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
                    subTxt.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                    subTxt.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                    subTxt.rectTransform.offsetMin = new Vector2(14f, -22f);
                    subTxt.rectTransform.offsetMax = new Vector2(-128f, 2f);

                    Button takeBtn = PrepUiTheme.CreateButton(
                        "Take",
                        row.transform,
                        full ? "背包已满" : "携带",
                        13f,
                        !full ? new Color(0.16f, 0.34f, 0.22f, 0.96f) : PrepUiTheme.InkBgDark,
                        !full ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextMuted,
                        !full ? PrepUiTheme.SuccessGreen : PrepUiTheme.GoldDim);
                    PrepUnitPanelCommon.PlaceRightSmallBtn(takeBtn, -12f, 102f, 34f);
                    takeBtn.interactable = !full;
                    takeBtn.onClick.AddListener(() =>
                    {
                        bool ok = st.TryTakeConsumableFromConvoy(itId, session.RosterState.Convoy, out string msg);
                        PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
                        if (ok) NotifyChanged();
                    });

                    spawnedConvoyRows.Add(row.gameObject);
                }
            }

            if (spawnedConvoyRows.Count == 0)
            {
                TMP_Text empty = PrepUiTheme.CreateText("Empty", convoyContent, "当前分类下运输队暂无可用物资。", 15f, PrepUiTheme.TextMuted, TextAlignmentOptions.Center);
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 60f;
                spawnedConvoyRows.Add(empty.gameObject);
            }
        }

        private static bool MatchesWeaponFilter(WeaponCategoryCfg cat, int filterIdx)
        {
            switch (filterIdx)
            {
                case 0: return true;
                case 1: return cat == WeaponCategoryCfg.Sword;
                case 2: return cat == WeaponCategoryCfg.Lance;
                case 3: return cat == WeaponCategoryCfg.Axe;
                case 4: return cat == WeaponCategoryCfg.Bow || cat == WeaponCategoryCfg.Crossbow;
                case 5: return cat == WeaponCategoryCfg.Tome;
                default: return false;
            }
        }

        private void OnCureTraumaClicked()
        {
            CharacterProgressionState st = CurrentState();
            if (st == null) return;
            bool ok = st.TryCureTraumaWithItem(TraumaCureItemId, session.RosterState.Convoy, out string msg);
            PrepUnitPanelCommon.ShowToast(headerRefs.ToastText, msg, !ok);
            if (ok) NotifyChanged();
        }
    }
}
