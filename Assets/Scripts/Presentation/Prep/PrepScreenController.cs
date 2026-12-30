using System;
using System.Collections.Generic;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    public enum PrepMode
    {
        Hidden,
        MainMenu,
        RosterAndSwap,
        Deckbuilder,
        Inventory,
        Skills,
        Reclass,
        InspectMap,
        Shop
    }

    /// <summary>
    /// Coordinates preparation panels over the live battlefield.
    /// </summary>
    public sealed class PrepScreenController : MonoBehaviour
    {
        private static readonly Color SpawnNormalColor = new Color(0.24f, 0.60f, 0.98f, 0.56f);
        private static readonly Color SpawnCommanderColor = new Color(0.96f, 0.78f, 0.28f, 0.74f);
        private static readonly Color SpawnSelectedColor = new Color(0.32f, 0.94f, 0.96f, 0.86f);
        private static readonly Color SpawnSelectedPulse = new Color(0.98f, 0.88f, 0.42f, 0.92f);

        private PrepSessionState session;
        private BattleContext previewContext;
        private GridMapView gridMapView;
        private GridCursorController gridCursorController;
        private BattleInputRouter inputRouter;
        private BattleCameraController cameraController;
        private UnitInfoView unitInfoView;
        private TerrainInfoView terrainInfoView;
        private BattleUnitDetailView unitDetailView;
        private Func<string, Sprite> cardIconLookup;
        private Func<BattleContext> rebuildPreviewCallback;
        private Action onStartBattleRequested;

        private Canvas prepCanvas;
        private GameObject topStripRoot;
        private TMP_Text topStripTitleText;
        private TMP_Text topStripMetaText;

        private GameObject mainMenuRoot;
        private TMP_Text rosterSummaryText;
        private TMP_Text deckSummaryText;
        private TMP_Text deckAlertBadge;
        private TMP_Text inventorySummaryText;
        private TMP_Text inventoryAlertBadge;
        private TMP_Text skillsSummaryText;
        private TMP_Text reclassSummaryText;
        private TMP_Text shopSummaryText;
        private RectTransform shopKinds, shopActions;
        private Button firstMenuButton, shopButton, weapons, items, buy, sell;
        private PrepShopKind shopKind;
        private PrepShopAction shopAction;
        private PrepShopPanelView shopPanel;
        private int lastCancelFrame = -1;
        private Button startBattleButton;
        private TMP_Text startBattleAlertText;
        private TMP_Text mainToastText;

        private GameObject inspectBannerRoot;
        private PrepRosterPanelView rosterPanel;
        private PrepDeckbuilderPanelView deckbuilderPanel;
        private PrepInventoryPanelView inventoryPanel;
        private PrepSkillsPanelView skillsPanel;
        private PrepReclassPanelView reclassPanel;
        private PrepSaveLoadModalView saveLoadModal;
        private int campaignGold;
        private Func<CampaignProgressState> getCampaignCallback;
        private Action<CampaignProgressState, string> onCampaignLoadedCallback;
        private Action onNewCampaignCallback;
        private Action onReturnTitleCallback, onEndingCallback;
        private Button titleButton, endingButton;
        private Button[] menuButtons;
        private CanvasGroup menuGroup;
        private RectTransform saveButtonRect;

        private PrepMode currentMode = PrepMode.Hidden;
        private int lastSelectedCharacterId;
        private GridCoord? selectedSwapSource;
        private bool isDangerZoneVisible;
        private bool isSubscribed;
        private bool isBuilt;

        public PrepMode CurrentMode => currentMode;

        public void BindSaveLoadCallbacks(
            Func<CampaignProgressState> getCampaign,
            Action<CampaignProgressState, string> onLoaded,
            Action onNewCampaign, int gold = 0, Action onReturnTitle = null, Action onEnding = null)
        {
            campaignGold = gold;
            getCampaignCallback = getCampaign;
            onCampaignLoadedCallback = onLoaded;
            onNewCampaignCallback = onNewCampaign;
            onReturnTitleCallback = onReturnTitle;
            onEndingCallback = onEnding;
        }

        public void ShowMainToast(string msg, bool isError = false)
        {
            if (isError && saveLoadModal != null && saveLoadModal.IsOpen)
            {
                saveLoadModal.ShowError(msg);
                return;
            }
            if (mainToastText == null)
            {
                return;
            }

            mainToastText.text = msg ?? string.Empty;
            mainToastText.color = isError ? PrepUiTheme.ErrorRed : PrepUiTheme.SuccessGreen;
        }

        public void Init(
            PrepSessionState prepSession,
            BattleContext initialPreviewContext,
            GridMapView mapView,
            GridCursorController cursorController,
            BattleInputRouter router,
            BattleCameraController camController,
            UnitInfoView unitInfo,
            TerrainInfoView terrainInfo,
            BattleUnitDetailView detailView,
            Func<string, Sprite> iconLookup,
            Func<BattleContext> onRebuildPreview,
            Action onStartBattle)
        {
            session = prepSession;
            lastSelectedCharacterId = prepSession != null ? prepSession.CommanderId : 0;
            previewContext = initialPreviewContext;
            gridMapView = mapView;
            gridCursorController = cursorController;
            inputRouter = router;
            cameraController = camController;
            unitInfoView = unitInfo;
            terrainInfoView = terrainInfo;
            unitDetailView = detailView;
            cardIconLookup = iconLookup;
            rebuildPreviewCallback = onRebuildPreview;
            onStartBattleRequested = onStartBattle;

            EnsureBuilt();
            if (prepCanvas != null)
            {
                prepCanvas.gameObject.SetActive(true);
            }
            if (saveLoadModal != null)
            {
                saveLoadModal.Close();
            }
            titleButton.gameObject.SetActive(onReturnTitleCallback != null);
            endingButton.gameObject.SetActive(onEndingCallback != null);
            CampaignUi.Place(saveButtonRect, .5f, 0, onEndingCallback == null ? 0 : -87, 190,
                onEndingCallback == null ? 336 : 162, 44);
            CampaignUi.LinkButtons(System.Array.FindAll(menuButtons, b => b.gameObject.activeSelf));
            mainToastText.text = string.Empty;
            Subscribe();
            SetMode(PrepMode.MainMenu);
        }

        private void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            prepCanvas = PrepUiTheme.CreateOverlayCanvas("PrepScreenCanvas", sortingOrder: 42);
            prepCanvas.transform.SetParent(transform, false);
            RectTransform root = prepCanvas.transform as RectTransform;

            // Top thin chapter strip (visible in MainMenu & RosterAndSwap)
            Image topStrip = PrepUiTheme.CreatePanel("TopStrip", root, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            topStripRoot = topStrip.gameObject;
            topStrip.rectTransform.anchorMin = new Vector2(0f, 1f);
            topStrip.rectTransform.anchorMax = new Vector2(1f, 1f);
            topStrip.rectTransform.pivot = new Vector2(0.5f, 1f);
            topStrip.rectTransform.anchoredPosition = Vector2.zero;
            topStrip.rectTransform.sizeDelta = new Vector2(0f, 54f);

            topStripTitleText = PrepUiTheme.CreateText("StageTitle", topStrip.transform, "", 20f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            topStripTitleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            topStripTitleText.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            topStripTitleText.rectTransform.offsetMin = new Vector2(24f, 0f);
            topStripTitleText.rectTransform.offsetMax = Vector2.zero;

            topStripMetaText = PrepUiTheme.CreateText("StageMeta", topStrip.transform, "", 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Right);
            topStripMetaText.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            topStripMetaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            topStripMetaText.rectTransform.offsetMin = Vector2.zero;
            topStripMetaText.rectTransform.offsetMax = new Vector2(-24f, 0f);

            // MainMenu left-docked panel (leaves ~75% live HD-2D map visible)
            Image menuPanel = PrepUiTheme.CreatePanel("MainMenuPanel", root, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            mainMenuRoot = menuPanel.gameObject;
            menuPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            menuPanel.rectTransform.anchorMax = new Vector2(0f, 1f);
            menuPanel.rectTransform.pivot = new Vector2(0f, 0.5f);
            menuPanel.rectTransform.offsetMin = new Vector2(20f, 40f);
            menuPanel.rectTransform.offsetMax = new Vector2(400f, -74f);

            TMP_Text menuHeader = PrepUiTheme.CreateText("MenuHeader", menuPanel.transform, "▌ 战前整备", 26f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            menuHeader.rectTransform.anchorMin = new Vector2(0f, 1f);
            menuHeader.rectTransform.anchorMax = new Vector2(1f, 1f);
            menuHeader.rectTransform.pivot = new Vector2(0.5f, 1f);
            menuHeader.rectTransform.anchoredPosition = new Vector2(0f, -26f);
            menuHeader.rectTransform.sizeDelta = new Vector2(-40f, 36f);

            Image div1 = PrepUiTheme.CreateDivider("Div1", menuPanel.transform, PrepUiTheme.GoldDim, 1.5f);
            div1.rectTransform.anchorMin = new Vector2(0f, 1f);
            div1.rectTransform.anchorMax = new Vector2(1f, 1f);
            div1.rectTransform.pivot = new Vector2(0.5f, 1f);
            div1.rectTransform.anchoredPosition = new Vector2(0f, -74f);
            div1.rectTransform.sizeDelta = new Vector2(-40f, 1.5f);

            // Reserve space for the header and the fixed save / launch controls.
            var entries = PrepUiTheme.CreateRect("Entries", menuPanel.transform);
            PrepUiTheme.Stretch(entries, 20, 272, 20, 86);
            Button rosterBtn = CreateMenuEntryButton(entries, "RosterBtn", "◆ 出战编队 & 换位", 0, out rosterSummaryText, out _);
            firstMenuButton = rosterBtn;
            rosterBtn.onClick.AddListener(() => SetMode(PrepMode.RosterAndSwap));

            Button deckBtn = CreateMenuEntryButton(entries, "DeckBtn", "◆ 牌组构筑 & XP", 1, out deckSummaryText, out deckAlertBadge);
            deckBtn.onClick.AddListener(() => SetMode(PrepMode.Deckbuilder));

            Button invBtn = CreateMenuEntryButton(entries, "InventoryBtn", "◆ 装备 & 运输队", 2, out inventorySummaryText, out inventoryAlertBadge);
            invBtn.onClick.AddListener(() => SetMode(PrepMode.Inventory));

            Button skillsBtn = CreateMenuEntryButton(entries, "SkillsBtn", "◆ 特技配置", 3, out skillsSummaryText, out _);
            skillsBtn.onClick.AddListener(() => SetMode(PrepMode.Skills));

            Button reclassBtn = CreateMenuEntryButton(entries, "ReclassBtn", "◆ 转职 & 资质", 4, out reclassSummaryText, out _);
            reclassBtn.onClick.AddListener(() => SetMode(PrepMode.Reclass));

            shopButton = CreateMenuEntryButton(entries, "ShopBtn", "◆ 补给商店   ▶", 5, out shopSummaryText, out _);
            shopKinds = Flyout(shopButton.transform, "ShopKinds", 248, 24f);
            weapons = Choice(shopKinds, "武器屋", "剑枪斧弓弩魔导", 0);
            items = Choice(shopKinds, "道具屋", "药水·药膏·证·教材", 1);
            shopActions = Flyout(shopKinds, "ShopActions", 156);
            weapons.onClick.AddListener(() => SelectShop(PrepShopKind.Armory, 1));
            items.onClick.AddListener(() => SelectShop(PrepShopKind.ItemShop, .5f));
            buy = Choice(shopActions, "购买", null, 0);
            buy.onClick.AddListener(() => EnterShop(PrepShopAction.Buy));
            sell = Choice(shopActions, "出售", null, 1);
            sell.onClick.AddListener(() => EnterShop(PrepShopAction.Sell));
            LinkChoices(weapons, items);
            LinkChoices(buy, sell);
            shopButton.onClick.AddListener(() =>
            {
                if (PrepShopPanelView.CancelPressed) return;
                shopActions.gameObject.SetActive(false);
                shopKinds.gameObject.SetActive(!shopKinds.gameObject.activeSelf);
                if (shopKinds.gameObject.activeSelf) weapons.Select();
            });

            shopPanel = PrepUiTheme.CreateRect("ShopPanel", root).gameObject.AddComponent<PrepShopPanelView>();
            shopPanel.gameObject.SetActive(false);

            Button inspectBtn = CreateMenuEntryButton(entries, "InspectBtn", "◆ 巡视战场", 6, out TMP_Text inspectSub, out _);
            inspectSub.text = "查看地形 / 敌军射程 / 单位详情";
            inspectBtn.onClick.AddListener(() => SetMode(PrepMode.InspectMap));

            Button saveLoadBtn = PrepUiTheme.CreateButton("SaveLoadBtn", menuPanel.transform, "◆  存档 / 读档", 16f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            saveButtonRect = (RectTransform)saveLoadBtn.transform;
            saveLoadBtn.onClick.AddListener(OpenSaveLoadModal);

            titleButton = PrepUiTheme.CreateButton("Title", menuPanel.transform, "返回标题画面（未保存进度将丢失）",
                15, PrepUiTheme.InkBgDark, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
            CampaignUi.Place((RectTransform)titleButton.transform, .5f, 0, 0, 242, 336, 42);
            titleButton.onClick.AddListener(() => onReturnTitleCallback?.Invoke());

            endingButton = PrepUiTheme.CreateButton("Ending", menuPanel.transform, "★ 查看通关战报",
                16, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            CampaignUi.Place((RectTransform)endingButton.transform, .5f, 0, 87, 190, 162, 44);
            endingButton.onClick.AddListener(() => onEndingCallback?.Invoke());

            Image div2 = PrepUiTheme.CreateDivider("Div2", menuPanel.transform, PrepUiTheme.GoldBorder, 2f);
            div2.rectTransform.anchorMin = new Vector2(0f, 0f);
            div2.rectTransform.anchorMax = new Vector2(1f, 0f);
            div2.rectTransform.pivot = new Vector2(0.5f, 0f);
            div2.rectTransform.anchoredPosition = new Vector2(0f, 152f);
            div2.rectTransform.sizeDelta = new Vector2(-40f, 2f);

            mainToastText = PrepUiTheme.CreateText("MainToast", menuPanel.transform, "", 14f, PrepUiTheme.ErrorRed, TextAlignmentOptions.Center, FontStyles.Bold, enableWordWrap: true);
            mainToastText.rectTransform.anchorMin = new Vector2(0f, 0f);
            mainToastText.rectTransform.anchorMax = new Vector2(1f, 0f);
            mainToastText.rectTransform.pivot = new Vector2(0.5f, 0f);
            mainToastText.rectTransform.anchoredPosition = new Vector2(0f, 96f);
            mainToastText.rectTransform.sizeDelta = new Vector2(-36f, 44f);

            startBattleButton = PrepUiTheme.CreateButton("StartBattleBtn", menuPanel.transform, "▶  开 始 战 斗  ◀", 22f, new Color(0.46f, 0.34f, 0.10f, 0.98f), PrepUiTheme.GoldBright, PrepUiTheme.GoldBright);
            var sbRect = (RectTransform)startBattleButton.transform;
            sbRect.anchorMin = new Vector2(0f, 0f);
            sbRect.anchorMax = new Vector2(1f, 0f);
            sbRect.pivot = new Vector2(0.5f, 0f);
            sbRect.anchoredPosition = new Vector2(0f, 26f);
            sbRect.sizeDelta = new Vector2(-44f, 58f);
            startBattleButton.onClick.AddListener(OnStartBattleClicked);
            menuButtons = new[] { rosterBtn, deckBtn, invBtn, skillsBtn, reclassBtn, shopButton, inspectBtn,
                titleButton, saveLoadBtn, endingButton, startBattleButton };
            menuGroup = mainMenuRoot.GetComponent<CanvasGroup>() ?? mainMenuRoot.AddComponent<CanvasGroup>();

            startBattleAlertText = PrepUiTheme.CreateText("StartAlert", startBattleButton.transform, "!", 20f, PrepUiTheme.ErrorRed, TextAlignmentOptions.Center, FontStyles.Bold);
            startBattleAlertText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            startBattleAlertText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            startBattleAlertText.rectTransform.pivot = new Vector2(1f, 0.5f);
            startBattleAlertText.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
            startBattleAlertText.rectTransform.sizeDelta = new Vector2(24f, 24f);
            startBattleAlertText.gameObject.SetActive(false);

            // InspectMap top banner
            Image inspectBanner = PrepUiTheme.CreatePanel("InspectBanner", root, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBorder);
            inspectBannerRoot = inspectBanner.gameObject;
            inspectBanner.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            inspectBanner.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            inspectBanner.rectTransform.pivot = new Vector2(0.5f, 1f);
            inspectBanner.rectTransform.anchoredPosition = new Vector2(0f, -12f);
            inspectBanner.rectTransform.sizeDelta = new Vector2(820f, 46f);

            TMP_Text inspectBannerTxt = PrepUiTheme.CreateText("InspectText", inspectBanner.transform, "巡视战场 · [X] 危险范围 · [I] 详情 · [Q/E] 旋转镜头 · [Esc/右键] 返回整备", 16f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(inspectBannerTxt.rectTransform, 14f, 2f, 14f, 2f);
            inspectBannerRoot.SetActive(false);

            // Roster drawer
            RectTransform rosterGo = PrepUiTheme.CreateRect("RosterPanel", root);
            rosterPanel = rosterGo.gameObject.AddComponent<PrepRosterPanelView>();
            rosterPanel.EnsureBuilt();
            rosterPanel.Close();

            // Deckbuilder panel
            RectTransform deckGo = PrepUiTheme.CreateRect("DeckbuilderPanel", root);
            deckbuilderPanel = deckGo.gameObject.AddComponent<PrepDeckbuilderPanelView>();
            deckbuilderPanel.EnsureBuilt();
            deckbuilderPanel.Close();

            // Standalone Engage-style Inventory panel
            RectTransform invGo = PrepUiTheme.CreateRect("InventoryPanel", root);
            inventoryPanel = invGo.gameObject.AddComponent<PrepInventoryPanelView>();
            inventoryPanel.EnsureBuilt();
            inventoryPanel.Close();

            // Standalone Engage-style Skills panel
            RectTransform skillsGo = PrepUiTheme.CreateRect("SkillsPanel", root);
            skillsPanel = skillsGo.gameObject.AddComponent<PrepSkillsPanelView>();
            skillsPanel.EnsureBuilt();
            skillsPanel.Close();

            // Standalone Engage-style Reclass panel
            RectTransform reclassGo = PrepUiTheme.CreateRect("ReclassPanel", root);
            reclassPanel = reclassGo.gameObject.AddComponent<PrepReclassPanelView>();
            reclassPanel.EnsureBuilt();
            reclassPanel.Close();

            // Save / Load modal
            RectTransform saveGo = PrepUiTheme.CreateRect("SaveLoadModal", root);
            saveLoadModal = saveGo.gameObject.AddComponent<PrepSaveLoadModalView>();
            saveLoadModal.EnsureBuilt();
            saveLoadModal.Close();
        }

        private static RectTransform Flyout(Transform parent, string name, float width, float gap = 4f)
        {
            var rect = PrepUiTheme.CreatePanel(name, parent, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBorder).rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(gap, 0);
            rect.sizeDelta = new Vector2(width, 136);
            rect.gameObject.SetActive(false);
            return rect;
        }

        private static Button Choice(RectTransform parent, string title, string detail, int row)
        {
            var button = PrepUiTheme.CreateButton(title, parent,
                detail == null ? title : $"{title}  ▶\n<size=14><color=#BEC7D6>{detail}</color></size>",
                19, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            HighlightMenuFocus(button);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(0, .5f - row * .5f);
            rect.anchorMax = new Vector2(1, 1 - row * .5f);
            rect.offsetMin = new Vector2(5, 4);
            rect.offsetMax = -rect.offsetMin;
            return button;
        }

        private static void HighlightMenuFocus(Button button)
        {
            var colors = button.colors;
            button.image.color = PrepUiTheme.InkBgRowSelected;
            colors.normalColor = new Color(.63f, .62f, .62f, .93f);
            colors.selectedColor = Color.white;
            colors.highlightedColor = new Color(.86f, .86f, .86f);
            button.colors = colors;
        }

        private static void LinkChoices(Button first, Button second)
        {
            first.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = second };
            second.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = first };
        }

        private void SelectShop(PrepShopKind kind, float top)
        {
            if (PrepShopPanelView.CancelPressed) return;
            shopKind = kind;
            shopActions.anchorMin = shopActions.anchorMax = new Vector2(1, top);
            shopActions.gameObject.SetActive(true);
            buy.Select();
        }

        private void CloseFlyouts()
        {
            shopActions.gameObject.SetActive(false);
            shopKinds.gameObject.SetActive(false);
        }

        private void EnterShop(PrepShopAction action)
        {
            if (PrepShopPanelView.CancelPressed) return;
            shopAction = action;
            SetMode(PrepMode.Shop);
        }

        private void OpenSaveLoadModal()
        {
            CloseFlyouts();
            if (saveLoadModal == null)
            {
                return;
            }

            if (saveLoadModal.IsOpen) return;
            var previous = EventSystem.current?.currentSelectedGameObject;
            menuGroup.interactable = false;
            menuGroup.blocksRaycasts = false;
            cameraController?.SetInputEnabled(false);
            saveLoadModal.Open(
                getCampaignCallback,
                (loaded, msg) => onCampaignLoadedCallback?.Invoke(loaded, msg),
                () => onNewCampaignCallback?.Invoke(),
                () =>
                {
                    menuGroup.interactable = true;
                    menuGroup.blocksRaycasts = true;
                    cameraController?.SetInputEnabled(true);
                    if (previous != null && previous.activeInHierarchy)
                        EventSystem.current?.SetSelectedGameObject(previous);
                    else saveButtonRect.GetComponent<Button>().Select();
                });
        }

        private static Button CreateMenuEntryButton(
            Transform parent,
            string name,
            string title,
            int row,
            out TMP_Text subText,
            out TMP_Text alertBadge)
        {
            Button btn = PrepUiTheme.CreateButton(name, parent, null, 20f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, PrepUiTheme.GoldDim);
            HighlightMenuFocus(btn);
            var rect = (RectTransform)btn.transform;
            rect.anchorMin = new Vector2(0, (6 - row) / 7f);
            rect.anchorMax = new Vector2(1, (7 - row) / 7f);
            rect.offsetMin = new Vector2(0, 4);
            rect.offsetMax = new Vector2(0, -4);

            TMP_Text titleTmp = PrepUiTheme.CreateText("Title", btn.transform, title, 19f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            titleTmp.rectTransform.anchorMin = new Vector2(0f, .45f);
            titleTmp.rectTransform.anchorMax = new Vector2(1f, .94f);
            titleTmp.rectTransform.offsetMin = new Vector2(16f, 0);
            titleTmp.rectTransform.offsetMax = new Vector2(-46f, 0);
            titleTmp.enableAutoSizing = true;
            titleTmp.fontSizeMin = 11;
            titleTmp.fontSizeMax = 19;

            subText = PrepUiTheme.CreateText("Sub", btn.transform, "", 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            subText.rectTransform.anchorMin = new Vector2(0f, .06f);
            subText.rectTransform.anchorMax = new Vector2(1f, .45f);
            subText.rectTransform.offsetMin = new Vector2(20f, 0);
            subText.rectTransform.offsetMax = new Vector2(-16f, 0);
            subText.enableAutoSizing = true;
            subText.fontSizeMin = 9;
            subText.fontSizeMax = 13;

            alertBadge = PrepUiTheme.CreateText("Alert", btn.transform, "[!]", 17f, PrepUiTheme.ErrorRed, TextAlignmentOptions.Right, FontStyles.Bold);
            alertBadge.rectTransform.anchorMin = new Vector2(1f, 1f);
            alertBadge.rectTransform.anchorMax = new Vector2(1f, 1f);
            alertBadge.rectTransform.pivot = new Vector2(1f, 1f);
            alertBadge.rectTransform.anchoredPosition = new Vector2(-12f, -10f);
            alertBadge.rectTransform.sizeDelta = new Vector2(36f, 24f);
            alertBadge.gameObject.SetActive(false);

            return btn;
        }

        public void SetMode(PrepMode mode)
        {
            CloseFlyouts();
            bool returningFromShop = currentMode == PrepMode.Shop;
            if (returningFromShop)
            {
                campaignGold = shopPanel.Gold;
                shopPanel.gameObject.SetActive(false);
                if (mode == PrepMode.MainMenu && shopPanel.InventoryChanged)
                {
                    if (rebuildPreviewCallback != null) previewContext = rebuildPreviewCallback();
                    RefreshDangerZone();
                }
            }
            if (mode == PrepMode.Shop)
            {
                var campaign = getCampaignCallback();
                shopPanel.Open(session, session.OpenShop(campaign), shopKind, shopAction,
                    lastSelectedCharacterId, id => lastSelectedCharacterId = id, OnCancelOrEscapeRequested);
            }
            currentMode = mode;
            selectedSwapSource = null;

            if (saveLoadModal != null && saveLoadModal.IsOpen)
            {
                saveLoadModal.Close();
            }

            if (unitDetailView != null && unitDetailView.IsVisible)
            {
                unitDetailView.Hide();
            }

            if (mode == PrepMode.Hidden)
            {
                topStripRoot.SetActive(false);
                mainMenuRoot.SetActive(false);
                inspectBannerRoot.SetActive(false);
                rosterPanel.Close();
                deckbuilderPanel.Close();
                inventoryPanel.Close();
                skillsPanel.Close();
                reclassPanel.Close();
                gridMapView?.ClearCardHighlights();
                gridMapView?.ClearDangerZone();
                HideHoverPanels();
                return;
            }

            topStripRoot.SetActive(mode == PrepMode.MainMenu || mode == PrepMode.RosterAndSwap);
            mainMenuRoot.SetActive(mode == PrepMode.MainMenu);
            inspectBannerRoot.SetActive(mode == PrepMode.InspectMap);

            if (mode == PrepMode.RosterAndSwap)
            {
                rosterPanel.Open(session, OnRosterChanged, () => SetMode(PrepMode.MainMenu));
            }
            else
            {
                rosterPanel.Close();
            }

            if (mode == PrepMode.Deckbuilder)
            {
                deckbuilderPanel.Open(session, cardIconLookup, RefreshSummaries, () => SetMode(PrepMode.MainMenu));
                HideHoverPanels();
            }
            else
            {
                deckbuilderPanel.Close();
            }

            if (mode == PrepMode.Inventory)
            {
                inventoryPanel.Open(session, lastSelectedCharacterId, id => lastSelectedCharacterId = id, OnRosterChanged, () => SetMode(PrepMode.MainMenu));
                HideHoverPanels();
            }
            else
            {
                inventoryPanel.Close();
            }

            if (mode == PrepMode.Skills)
            {
                skillsPanel.Open(session, lastSelectedCharacterId, id => lastSelectedCharacterId = id, OnRosterChanged, () => SetMode(PrepMode.MainMenu));
                HideHoverPanels();
            }
            else
            {
                skillsPanel.Close();
            }

            if (mode == PrepMode.Reclass)
            {
                reclassPanel.Open(session, lastSelectedCharacterId, id => lastSelectedCharacterId = id, OnRosterChanged, () => SetMode(PrepMode.MainMenu));
                HideHoverPanels();
            }
            else
            {
                reclassPanel.Close();
            }

            bool isFullScreenOverlay = mode == PrepMode.Deckbuilder || mode == PrepMode.Inventory ||
                mode == PrepMode.Skills || mode == PrepMode.Reclass || mode == PrepMode.Shop;
            bool allowMapInput = mode == PrepMode.RosterAndSwap || mode == PrepMode.InspectMap;
            inputRouter?.SetWorldInputEnabled(allowMapInput);
            gridCursorController?.SetNavigationEnabled(allowMapInput);
            cameraController?.SetInputEnabled(!isFullScreenOverlay);

            if (mode == PrepMode.MainMenu)
            {
                (returningFromShop ? shopButton : firstMenuButton).Select();
                HideHoverPanels();
                RefreshSpawnHighlights(true);
            }
            else if (mode == PrepMode.RosterAndSwap)
            {
                RefreshSpawnHighlights(true);
            }
            else if (mode == PrepMode.InspectMap)
            {
                gridMapView?.ClearCardHighlights();
                RefreshHoverPanels(gridCursorController?.CurrentGrid);
            }
            else if (isFullScreenOverlay)
            {
                gridMapView?.ClearCardHighlights();
            }

            RefreshSummaries();
        }

        public void ExitPrep()
        {
            Unsubscribe();
            if (saveLoadModal != null)
            {
                saveLoadModal.Close();
            }
            SetMode(PrepMode.Hidden);
            if (prepCanvas != null)
            {
                prepCanvas.gameObject.SetActive(false);
            }
        }

        internal void EndSession()
        {
            StopAllCoroutines();
            if (isBuilt)
            {
                ExitPrep();
                // Child panels retain callbacks and references to the old session.
                Destroy(prepCanvas.gameObject);
                prepCanvas = null;
                isBuilt = false;
                menuButtons = null;
                rosterPanel = null;
                deckbuilderPanel = null;
                inventoryPanel = null;
                skillsPanel = null;
                reclassPanel = null;
                shopPanel = null;
                saveLoadModal = null;
            }
            session = null;
            lastSelectedCharacterId = 0;
            lastCancelFrame = -1;
            previewContext = null;
            gridMapView = null;
            gridCursorController = null;
            inputRouter = null;
            cameraController = null;
            unitInfoView = null;
            terrainInfoView = null;
            unitDetailView = null;
            cardIconLookup = null;
            rebuildPreviewCallback = null;
            onStartBattleRequested = null;
            isDangerZoneVisible = false;
            selectedSwapSource = null;
            BindSaveLoadCallbacks(null, null, null);
        }

        private void RefreshSummaries()
        {
            if (session == null)
            {
                return;
            }

            StageConfig stage = session.Stage;
            Config.Difficulty.TryGet(session.DifficultyId, out DifficultyConfig diff);
            string objText = stage.ObjectiveType switch
            {
                StageObjectiveTypeCfg.DefeatBoss => "击破敌军首领",
                StageObjectiveTypeCfg.Seize => "指挥官压制据点",
                StageObjectiveTypeCfg.Defend => "坚守防线",
                StageObjectiveTypeCfg.Escape => "撤离战场",
                _ => "全灭敌军"
            };
            string rewindText = diff != null ? diff.RewindLimit.ToString() : "-";

            topStripTitleText.text = $"{stage.Name}    ·    {diff?.Name}";
            shopSummaryText.text = $"武器屋 · 道具屋    {campaignGold} G";
            topStripMetaText.text = $"目标：{objText}   |   回溯次数：{rewindText}   |   战役XP上限：{session.CampaignXpCap}   |   金币：{campaignGold} G";

            Config.Character.TryGet(session.CommanderId, out CharacterConfig cmdCh);
            rosterSummaryText.text = $"{session.DeployedCount}/{session.MaxDeployLimit} 人 · 主帅：{(cmdCh != null ? cmdCh.Name : "失效角色")}";

            bool ready = session.CanStartBattle(out _);
            LubanDeckValidationResult val = session.CurrentValidation;
            deckSummaryText.text = $"自选 {val.CurrentCustomCount}/{val.RequiredCustomCount} · XP {val.UsedXp}/{val.CampaignXpCap}";
            deckSummaryText.color = val.IsValid ? PrepUiTheme.SuccessGreen : PrepUiTheme.ErrorRed;
            deckAlertBadge.gameObject.SetActive(!val.IsValid);
            startBattleAlertText.gameObject.SetActive(!ready);

            int traumaCount = session.GetDeployedTraumaCount();
            inventorySummaryText.text = traumaCount > 0
                ? $"{traumaCount}人创伤中 · 可用安神药膏治愈"
                : "背包 / 运输队 / 武器面板 / 补给";
            inventorySummaryText.color = traumaCount > 0 ? PrepUiTheme.ErrorRed : PrepUiTheme.TextSecondary;
            inventoryAlertBadge.gameObject.SetActive(traumaCount > 0);

            int totalUnlockedMastery = 0;
            int reclassReadyCount = 0;
            for (int i = 0; i < session.RosterCharacterIds.Count; i++)
            {
                CharacterProgressionState st = session.RosterState.GetOrCreateCharacter(session.RosterCharacterIds[i]);
                if (st == null) continue;
                totalUnlockedMastery += st.UnlockedMasteryPassiveIds.Count;
                for (int c = 0; c < Config.Class.List.Count; c++)
                {
                    ClassConfig cls = Config.Class.List[c];
                    if (cls.Tier >= 2 && st.EvaluateReclass(cls.Id, session.RosterState.Convoy).CanReclass)
                    {
                        reclassReadyCount++;
                        break;
                    }
                }
            }

            int maxSlots = Config.IsLoaded && Config.GlobalConst != null ? Config.GlobalConst.MaxCrossClassPassives : BattleUnit.DefaultMaxEquippedPassives;
            skillsSummaryText.text = $"跨职业 {maxSlots} 槽 · 已掌握 {totalUnlockedMastery} 项精通特技";

            int sealQty = session.RosterState.Convoy.GetItemCount(101);
            reclassSummaryText.text = reclassReadyCount > 0
                ? $"{reclassReadyCount} 人可进阶 · 大师证 ×{sealQty}"
                : $"转职对比 / 资质教材 · 大师证 ×{sealQty}";
            reclassSummaryText.color = reclassReadyCount > 0 ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextSecondary;

            if (ready)
            {
                mainToastText.text = string.Empty;
            }
        }

        private void OnRosterChanged()
        {
            if (rebuildPreviewCallback != null)
            {
                previewContext = rebuildPreviewCallback();
            }

            RefreshSpawnHighlights(true);
            RefreshDangerZone();
            RefreshSummaries();
        }

        private void RefreshSpawnHighlights(bool show)
        {
            if (gridMapView == null)
            {
                return;
            }

            if (!show || session == null)
            {
                gridMapView.ClearCardHighlights();
                return;
            }

            var map = new Dictionary<GridCoord, GridMapView.CardTileHighlight>();
            for (int i = 0; i < session.SpawnGrids.Count; i++)
            {
                GridCoord g = session.SpawnGrids[i];
                if (selectedSwapSource.HasValue && selectedSwapSource.Value == g)
                {
                    map[g] = new GridMapView.CardTileHighlight(SpawnSelectedColor, SpawnSelectedPulse, 4.5f);
                }
                else if (session.TryGetCharacterAtSpawnGrid(g, out int charId) && charId == session.CommanderId)
                {
                    map[g] = new GridMapView.CardTileHighlight(SpawnCommanderColor);
                }
                else
                {
                    map[g] = new GridMapView.CardTileHighlight(SpawnNormalColor);
                }
            }

            gridMapView.SetCardHighlights(map);
        }

        private void RefreshDangerZone()
        {
            if (gridMapView == null)
            {
                return;
            }

            if (!isDangerZoneVisible || previewContext == null)
            {
                gridMapView.ClearDangerZone();
                return;
            }

            HashSet<GridCoord> dangerGrids = AttackRangeQuery.CalculateGlobalEnemyDangerZone(previewContext);
            gridMapView.SetDangerZone(dangerGrids);
        }

        private void OnStartBattleClicked()
        {
            CloseFlyouts();
            if (session == null)
            {
                return;
            }

            if (!session.CanStartBattle(out string reason))
            {
                mainToastText.text = $"无法出击：{reason}";
                mainToastText.color = PrepUiTheme.ErrorRed;
                RefreshSummaries();
                return;
            }

            mainToastText.text = string.Empty;
            onStartBattleRequested?.Invoke();
        }

        private void Subscribe()
        {
            if (isSubscribed)
            {
                return;
            }

            isSubscribed = true;
            if (gridCursorController != null)
            {
                gridCursorController.CursorChanged += OnCursorChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.NavigationStepRequested += OnShopNavigation;
                inputRouter.PreviousTargetRequested += OnPreviousShopTarget;
                inputRouter.NextTargetRequested += OnNextShopTarget;
                inputRouter.SubmitRequested += OnSubmitRequested;
                inputRouter.CancelRequested += OnCancelOrEscapeRequested;
                inputRouter.EscapeRequested += OnCancelOrEscapeRequested;
                inputRouter.DangerZoneToggleRequested += OnDangerZoneToggleRequested;
                inputRouter.UnitDetailRequested += OnUnitDetailRequested;
            }
        }

        private void Unsubscribe()
        {
            if (!isSubscribed)
            {
                return;
            }

            isSubscribed = false;
            if (gridCursorController != null)
            {
                gridCursorController.CursorChanged -= OnCursorChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.NavigationStepRequested -= OnShopNavigation;
                inputRouter.PreviousTargetRequested -= OnPreviousShopTarget;
                inputRouter.NextTargetRequested -= OnNextShopTarget;
                inputRouter.SubmitRequested -= OnSubmitRequested;
                inputRouter.CancelRequested -= OnCancelOrEscapeRequested;
                inputRouter.EscapeRequested -= OnCancelOrEscapeRequested;
                inputRouter.DangerZoneToggleRequested -= OnDangerZoneToggleRequested;
                inputRouter.UnitDetailRequested -= OnUnitDetailRequested;
            }
        }

        private void OnCursorChanged(GridCoord? grid)
        {
            if (currentMode == PrepMode.InspectMap || currentMode == PrepMode.RosterAndSwap)
            {
                if (saveLoadModal != null && saveLoadModal.IsOpen)
                {
                    return;
                }

                if (unitDetailView != null && unitDetailView.IsVisible)
                {
                    return;
                }

                RefreshHoverPanels(grid);
            }
        }

        private void OnShopNavigation(GridDirection direction)
        {
            if (currentMode == PrepMode.Shop) shopPanel.Navigate(direction);
        }

        private void OnPreviousShopTarget()
        {
            if (currentMode == PrepMode.Shop) shopPanel.Step(-1);
        }

        private void OnNextShopTarget()
        {
            if (currentMode == PrepMode.Shop) shopPanel.Step(1);
        }

        private void OnSubmitRequested()
        {
            // World clicks also emit submit. UI clicks use their own handlers.
            if (currentMode == PrepMode.Shop && !Input.GetMouseButtonDown(0))
            {
                shopPanel.Submit();
                return;
            }

            if (currentMode != PrepMode.RosterAndSwap)
            {
                return;
            }

            if (saveLoadModal != null && saveLoadModal.IsOpen)
            {
                return;
            }

            if (unitDetailView != null && unitDetailView.IsVisible)
            {
                return;
            }

            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                return;
            }

            GridCoord? grid = gridCursorController?.CurrentGrid;
            if (!grid.HasValue || !session.IsSpawnGrid(grid.Value))
            {
                if (selectedSwapSource.HasValue)
                {
                    selectedSwapSource = null;
                    RefreshSpawnHighlights(true);
                }

                return;
            }

            if (!selectedSwapSource.HasValue)
            {
                if (session.TryGetCharacterAtSpawnGrid(grid.Value, out int charId))
                {
                    selectedSwapSource = grid.Value;
                    Config.Character.TryGet(charId, out CharacterConfig ch);
                    rosterPanel.SetFeedback($"已选中「{(ch != null ? ch.Name : charId.ToString())}」，点击另一蓝色格互换站位。");
                    RefreshSpawnHighlights(true);
                }

                return;
            }

            if (selectedSwapSource.Value == grid.Value)
            {
                selectedSwapSource = null;
                rosterPanel.SetFeedback(string.Empty);
                RefreshSpawnHighlights(true);
                return;
            }

            if (session.TrySwapOrMoveSpawn(selectedSwapSource.Value, grid.Value))
            {
                selectedSwapSource = null;
                rosterPanel.SetFeedback("已更新初始站位。");
                OnRosterChanged();
            }
        }

        private void OnCancelOrEscapeRequested()
        {
            if (lastCancelFrame == Time.frameCount) return;
            lastCancelFrame = Time.frameCount;
            if (currentMode == PrepMode.Shop)
            {
                if (!shopPanel.CancelConfirmation()) SetMode(PrepMode.MainMenu);
                return;
            }
            if (currentMode == PrepMode.MainMenu && shopKinds.gameObject.activeSelf)
            {
                bool choosingAction = shopActions.gameObject.activeSelf;
                (choosingAction ? shopActions : shopKinds).gameObject.SetActive(false);
                (choosingAction ? (shopKind == PrepShopKind.Armory ? weapons : items) : shopButton).Select();
                return;
            }
            if (saveLoadModal != null && saveLoadModal.IsOpen)
            {
                saveLoadModal.Close();
                return;
            }

            if (unitDetailView != null && unitDetailView.IsVisible)
            {
                unitDetailView.Hide();
                RefreshHoverPanels(gridCursorController?.CurrentGrid);
                return;
            }

            if (currentMode == PrepMode.RosterAndSwap && selectedSwapSource.HasValue)
            {
                selectedSwapSource = null;
                rosterPanel.SetFeedback(string.Empty);
                RefreshSpawnHighlights(true);
                return;
            }

            if (currentMode == PrepMode.Deckbuilder && deckbuilderPanel != null && deckbuilderPanel.TryCloseInspectModal())
            {
                return;
            }

            if (currentMode == PrepMode.Reclass && reclassPanel != null && reclassPanel.TryCloseManualsPopover())
            {
                return;
            }

            if (currentMode == PrepMode.RosterAndSwap ||
                currentMode == PrepMode.Deckbuilder ||
                currentMode == PrepMode.Inventory ||
                currentMode == PrepMode.Skills ||
                currentMode == PrepMode.Reclass ||
                currentMode == PrepMode.InspectMap)
            {
                SetMode(PrepMode.MainMenu);
            }
        }

        private void OnDangerZoneToggleRequested()
        {
            if (currentMode != PrepMode.RosterAndSwap && currentMode != PrepMode.InspectMap)
            {
                return;
            }

            isDangerZoneVisible = !isDangerZoneVisible;
            RefreshDangerZone();
        }

        private void OnUnitDetailRequested()
        {
            if (currentMode != PrepMode.RosterAndSwap && currentMode != PrepMode.InspectMap)
            {
                return;
            }

            if (unitDetailView == null || previewContext == null)
            {
                return;
            }

            if (unitDetailView.IsVisible)
            {
                unitDetailView.Hide();
                return;
            }

            GridCoord? grid = gridCursorController?.CurrentGrid;
            if (!grid.HasValue)
            {
                return;
            }

            BattleUnit unit = previewContext.Units.GetUnitByGrid(grid.Value);
            if (unit != null && !unit.IsDead)
            {
                HideHoverPanels();
                unitDetailView.Show(unit, previewContext, null, null, () => unitDetailView.Hide());
            }
        }

        private void RefreshHoverPanels(GridCoord? grid)
        {
            if (previewContext == null || !grid.HasValue || !previewContext.Map.IsInside(grid.Value))
            {
                HideHoverPanels();
                return;
            }

            // In RosterAndSwap mode, the left drawer occupies the UnitInfoView slot, so skip overlapping left panels.
            if (currentMode == PrepMode.RosterAndSwap)
            {
                HideHoverPanels();
                return;
            }

            BattleUnit unit = previewContext.Units.GetUnitByGrid(grid.Value);
            bool hasUnit = unit != null && !unit.IsDead;
            if (hasUnit)
            {
                unitInfoView?.Show(unit, previewContext.Map);
            }
            else
            {
                unitInfoView?.Hide();
            }

            TerrainProfile terrain = previewContext.Map.GetTerrain(grid.Value);
            TileOverlayInstance? overlay = previewContext.Map.TryGetOverlay(grid.Value, out TileOverlayInstance ov)
                ? ov
                : (TileOverlayInstance?)null;
            IReadOnlyList<TileAuraEntry> auras = PassiveRuleEvaluator.QueryTileAuras(previewContext, grid.Value);
            RectTransform unitRect = hasUnit && unitInfoView != null ? unitInfoView.transform as RectTransform : null;
            terrainInfoView?.Show(terrain, hasUnit, unitRect, overlay, auras, BattleMapMarkerView.Describe(previewContext, grid.Value));
        }

        private void HideHoverPanels()
        {
            unitInfoView?.Hide();
            terrainInfoView?.Hide();
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }
    }
}
