using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core;
using FE.Core.Config;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Hearthstone Scheme A high-density (4x2 = 8 families/page) deckbuilder binder:
    /// - Left-click card face to add / in-place replace upgrade; drag card face to right list to add
    /// - Hover card + mouse wheel (or click bottom dots ◀ ○ ● ○ ▶) to cycle Lv0/Lv2/Lv4 variants
    /// - Drag blank space or click large left/right edge arrows (or wheel on blank space) to flip pages
    /// - Right deck list: zero [-]/[+] buttons; left-click or drag-out removes 1 copy; vertical drag/wheel scrolls
    /// - Right-click ANY card (left or right) to open the centered enlarged inspection modal with tier comparison
    /// </summary>
    public sealed class PrepDeckbuilderPanelView : MonoBehaviour
    {
        public const int CardsPerPage = 8;
        private const int MaxXpNotches = 16;

        private enum BinderTabKind
        {
            All,
            Basic,
            CharacterSignature,
            Color
        }

        private enum EnergyFilterMode
        {
            All = -1,
            Cost0 = 0,
            Cost1 = 1,
            Cost2 = 2,
            Cost3Plus = 3
        }

        private enum XpFilterMode
        {
            All = 0,
            Lv0 = 1,
            Lv1To2 = 2,
            Lv3Plus = 3
        }

        private bool isBuilt;
        private PrepSessionState session;
        private Func<string, Sprite> iconLookup;
        private Action onDeckChanged;
        private Action onCloseRequested;

        private BinderTabKind activeTab = BinderTabKind.All;
        private CardColorCfg activeColorTab = CardColorCfg.Neutral;
        private EnergyFilterMode energyFilter = EnergyFilterMode.All;
        private XpFilterMode xpFilter = XpFilterMode.All;
        private bool onlyPlayableAllowed;
        private int currentPage;
        private int totalPages = 1;

        private readonly Dictionary<int, int> stickyVariantByGroup = new Dictionary<int, int>();
        private readonly List<CardUpgradeFamily> filteredFamilies = new List<CardUpgradeFamily>();
        private readonly List<PrepCardTileView> binderTiles = new List<PrepCardTileView>();
        private readonly List<Button> tabButtons = new List<Button>();
        private readonly List<(BinderTabKind kind, CardColorCfg color)> tabMeta = new List<(BinderTabKind, CardColorCfg)>();
        private readonly List<Button> energyFilterButtons = new List<Button>();
        private readonly List<Button> xpFilterButtons = new List<Button>();
        private Button onlyAllowedButton;
        private Image onlyAllowedBg;
        private TMP_Text onlyAllowedLabel;

        // Top Header
        private TMP_Text commanderTitleText;
        private TMP_Text commanderAllowancesText;
        private readonly Image[] xpNotchImages = new Image[MaxXpNotches];
        private TMP_Text xpSummaryText;
        private TMP_Text countSummaryText;
        private Button stripInvalidButton;
        private Button backButton;

        // Binder controls
        private RectTransform rootRect;
        private Transform tabBarRoot;
        private TMP_Text pageText;
        private Button edgePrevButton;
        private Button edgeNextButton;
        private TMP_Text emptyBinderText;
        private TMP_Text toastText;

        // Right Deck List
        private RectTransform deckPanelRect;
        private Outline deckPanelOutline;
        private ScrollRect deckScrollRect;
        private TMP_Text validationBannerText;
        private Transform deckListContent;
        private readonly List<GameObject> spawnedDeckRows = new List<GameObject>();

        // Compact hover preview tooltip (for right deck list rows)
        private GameObject tooltipRoot;
        private Image tooltipAccent;
        private TMP_Text tooltipTitleText;
        private TMP_Text tooltipMetaText;
        private TMP_Text tooltipDescText;

        // Floating drag ghost (shared by left drag-in & right drag-out)
        private GameObject dragGhostRoot;
        private RectTransform dragGhostRect;
        private Image dragGhostAccent;
        private TMP_Text dragGhostCostText;
        private TMP_Text dragGhostTitleText;
        private TMP_Text dragGhostBadgeText;

        // Centered right-click enlarged inspection modal
        private GameObject inspectModalRoot;
        private Image inspectAccent;
        private TMP_Text inspectCostText;
        private TMP_Text inspectXpText;
        private Image inspectArtImage;
        private TMP_Text inspectTitleText;
        private TMP_Text inspectMetaText;
        private TMP_Text inspectDescText;
        private TMP_Text inspectStatusText;
        private Transform inspectVariantsRow;
        private readonly List<GameObject> spawnedInspectVariants = new List<GameObject>();

        private int cachedDeckListCommanderId = -1;

        public int VisibleBinderTileCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < binderTiles.Count; i++)
                {
                    if (binderTiles[i] != null && binderTiles[i].gameObject.activeSelf)
                    {
                        c++;
                    }
                }

                return c;
            }
        }

        public int CurrentPage => currentPage;
        public int TotalPages => totalPages;
        public int DeckRowCount => spawnedDeckRows.Count;
        public bool IsInspectModalOpen => inspectModalRoot != null && inspectModalRoot.activeSelf;
        public string XpSummaryText => xpSummaryText != null ? xpSummaryText.text : string.Empty;
        public string CountSummaryText => countSummaryText != null ? countSummaryText.text : string.Empty;
        public string ValidationSummaryText => validationBannerText != null ? validationBannerText.text : string.Empty;

        public void EnsureBuilt()
        {
            if (isBuilt)
            {
                return;
            }

            isBuilt = true;
            rootRect = transform as RectTransform;
            if (rootRect == null)
            {
                return;
            }

            PrepUiTheme.Stretch(rootRect);

            // Semi-transparent backdrop so the HD-2D battlefield peeks through dimly
            Image backdrop = PrepUiTheme.CreatePanel("Backdrop", rootRect, PrepUiTheme.InkBackdrop);
            PrepUiTheme.Stretch(backdrop.rectTransform);

            // Top header bar (74px)
            Image header = PrepUiTheme.CreatePanel("HeaderBar", rootRect, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBorder);
            header.rectTransform.anchorMin = new Vector2(0f, 1f);
            header.rectTransform.anchorMax = new Vector2(1f, 1f);
            header.rectTransform.pivot = new Vector2(0.5f, 1f);
            header.rectTransform.anchoredPosition = Vector2.zero;
            header.rectTransform.sizeDelta = new Vector2(0f, 74f);

            commanderTitleText = PrepUiTheme.CreateText("CmdTitle", header.transform, "主帅", 24f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            commanderTitleText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            commanderTitleText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            commanderTitleText.rectTransform.pivot = new Vector2(0f, 0.5f);
            commanderTitleText.rectTransform.anchoredPosition = new Vector2(24f, 14f);
            commanderTitleText.rectTransform.sizeDelta = new Vector2(360f, 30f);

            commanderAllowancesText = PrepUiTheme.CreateText("CmdAllow", header.transform, "", 15f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            commanderAllowancesText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            commanderAllowancesText.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            commanderAllowancesText.rectTransform.pivot = new Vector2(0f, 0.5f);
            commanderAllowancesText.rectTransform.anchoredPosition = new Vector2(24f, -16f);
            commanderAllowancesText.rectTransform.sizeDelta = new Vector2(440f, 24f);

            // Center XP Budget Notch Bar
            RectTransform xpBar = PrepUiTheme.CreateRect("XpNotchBar", header.transform);
            xpBar.anchorMin = new Vector2(0.5f, 0.5f);
            xpBar.anchorMax = new Vector2(0.5f, 0.5f);
            xpBar.pivot = new Vector2(0.5f, 0.5f);
            xpBar.anchoredPosition = new Vector2(-60f, 0f);
            xpBar.sizeDelta = new Vector2(520f, 52f);

            xpSummaryText = PrepUiTheme.CreateText("XpSummary", xpBar, "XP预算 0 / 8", 16f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            xpSummaryText.rectTransform.anchorMin = new Vector2(0f, 1f);
            xpSummaryText.rectTransform.anchorMax = new Vector2(1f, 1f);
            xpSummaryText.rectTransform.pivot = new Vector2(0.5f, 1f);
            xpSummaryText.rectTransform.anchoredPosition = new Vector2(0f, -2f);
            xpSummaryText.rectTransform.sizeDelta = new Vector2(0f, 22f);

            RectTransform notchRow = PrepUiTheme.CreateRect("Notches", xpBar);
            notchRow.anchorMin = new Vector2(0f, 0f);
            notchRow.anchorMax = new Vector2(1f, 0f);
            notchRow.pivot = new Vector2(0.5f, 0f);
            notchRow.anchoredPosition = new Vector2(0f, 4f);
            notchRow.sizeDelta = new Vector2(0f, 22f);
            HorizontalLayoutGroup nhlg = notchRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            nhlg.childAlignment = TextAnchor.MiddleCenter;
            nhlg.spacing = 6f;
            nhlg.childControlWidth = false;
            nhlg.childControlHeight = false;

            for (int i = 0; i < MaxXpNotches; i++)
            {
                RectTransform nr = PrepUiTheme.CreateRect($"Notch_{i}", notchRow);
                nr.sizeDelta = new Vector2(20f, 20f);
                Image img = nr.gameObject.AddComponent<Image>();
                img.sprite = PrepUiTheme.GetDiamondSprite();
                img.color = PrepUiTheme.GoldDim;
                img.raycastTarget = false;
                xpNotchImages[i] = img;
            }

            // Right header counters & buttons
            countSummaryText = PrepUiTheme.CreateText("CountSummary", header.transform, "自选 0/14", 18f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Right, FontStyles.Bold);
            countSummaryText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            countSummaryText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            countSummaryText.rectTransform.pivot = new Vector2(1f, 0.5f);
            countSummaryText.rectTransform.anchoredPosition = new Vector2(-340f, 0f);
            countSummaryText.rectTransform.sizeDelta = new Vector2(260f, 32f);

            stripInvalidButton = PrepUiTheme.CreateButton("StripInvalidBtn", header.transform, "一键清理失效", 15f, new Color(0.45f, 0.14f, 0.16f, 0.96f), PrepUiTheme.TextPrimary, PrepUiTheme.ErrorRed);
            var stripRect = (RectTransform)stripInvalidButton.transform;
            stripRect.anchorMin = new Vector2(1f, 0.5f);
            stripRect.anchorMax = new Vector2(1f, 0.5f);
            stripRect.pivot = new Vector2(1f, 0.5f);
            stripRect.anchoredPosition = new Vector2(-176f, 0f);
            stripRect.sizeDelta = new Vector2(146f, 42f);
            stripInvalidButton.onClick.AddListener(OnStripInvalidClicked);

            backButton = PrepUiTheme.CreateButton("BackBtn", header.transform, "返回整备", 16f, PrepUiTheme.InkBgRow, PrepUiTheme.GoldBright, PrepUiTheme.GoldBorder);
            var backRect = (RectTransform)backButton.transform;
            backRect.anchorMin = new Vector2(1f, 0.5f);
            backRect.anchorMax = new Vector2(1f, 0.5f);
            backRect.pivot = new Vector2(1f, 0.5f);
            backRect.anchoredPosition = new Vector2(-24f, 0f);
            backRect.sizeDelta = new Vector2(134f, 42f);
            backButton.onClick.AddListener(() => onCloseRequested?.Invoke());

            // Left Collection Binder
            Image binderPanel = PrepUiTheme.CreatePanel("CollectionBinder", rootRect, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            binderPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            binderPanel.rectTransform.anchorMax = new Vector2(1f, 1f);
            binderPanel.rectTransform.offsetMin = new Vector2(18f, 18f);
            binderPanel.rectTransform.offsetMax = new Vector2(-530f, -88f);
            BinderSwipeRelay panelSwipe = binderPanel.gameObject.AddComponent<BinderSwipeRelay>();
            panelSwipe.Bind(StepPage);

            // Top Binder Color Tabs
            RectTransform tabRow = PrepUiTheme.CreateRect("TabBar", binderPanel.transform);
            tabRow.anchorMin = new Vector2(0f, 1f);
            tabRow.anchorMax = new Vector2(1f, 1f);
            tabRow.pivot = new Vector2(0.5f, 1f);
            tabRow.anchoredPosition = new Vector2(0f, -8f);
            tabRow.sizeDelta = new Vector2(-24f, 44f);
            HorizontalLayoutGroup thlg = tabRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            thlg.spacing = 8f;
            thlg.childAlignment = TextAnchor.MiddleLeft;
            thlg.childControlWidth = false;
            thlg.childControlHeight = true;
            thlg.childForceExpandWidth = false;
            thlg.childForceExpandHeight = true;
            tabBarRoot = tabRow;

            // Toast notification inside binder top-right
            toastText = PrepUiTheme.CreateText("Toast", binderPanel.transform, "", 15f, PrepUiTheme.GoldBright, TextAlignmentOptions.Right, FontStyles.Bold);
            toastText.rectTransform.anchorMin = new Vector2(1f, 1f);
            toastText.rectTransform.anchorMax = new Vector2(1f, 1f);
            toastText.rectTransform.pivot = new Vector2(1f, 1f);
            toastText.rectTransform.anchoredPosition = new Vector2(-18f, -16f);
            toastText.rectTransform.sizeDelta = new Vector2(380f, 28f);

            // 4x2 Card Grid between large edge arrows
            RectTransform gridArea = PrepUiTheme.CreateRect("CardGrid4x2", binderPanel.transform);
            gridArea.anchorMin = new Vector2(0f, 0f);
            gridArea.anchorMax = new Vector2(1f, 1f);
            gridArea.offsetMin = new Vector2(58f, 68f);
            gridArea.offsetMax = new Vector2(-58f, -62f);
            Image gridCatcher = gridArea.gameObject.AddComponent<Image>();
            gridCatcher.color = Color.clear;
            gridCatcher.raycastTarget = true;
            BinderSwipeRelay gridSwipe = gridArea.gameObject.AddComponent<BinderSwipeRelay>();
            gridSwipe.Bind(StepPage);

            GridLayoutGroup grid = gridArea.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.cellSize = new Vector2(290f, 386f);
            grid.spacing = new Vector2(20f, 18f);
            grid.padding = new RectOffset(12, 12, 18, 12);
            grid.childAlignment = TextAnchor.UpperLeft;

            for (int i = 0; i < CardsPerPage; i++)
            {
                RectTransform tileRect = PrepUiTheme.CreateRect($"CardTile_{i}", gridArea);
                PrepCardTileView tile = tileRect.gameObject.AddComponent<PrepCardTileView>();
                tile.EnsureBuilt();
                tile.CardClicked += OnBinderCardClicked;
                tile.VariantChanged += OnBinderTileVariantChanged;
                tile.PageSwipeRequested += StepPage;
                tile.CardDragStarted += OnBinderCardDragStarted;
                tile.CardDragging += OnDragGhostMoved;
                tile.CardDragEnded += OnBinderCardDragEnded;
                tile.CardInspectRequested += OpenInspectModalForFamily;
                binderTiles.Add(tile);
            }

            emptyBinderText = PrepUiTheme.CreateText("EmptyBinder", gridArea, "当前筛选条件下暂无卡牌", 22f, PrepUiTheme.TextMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(emptyBinderText.rectTransform);
            emptyBinderText.gameObject.SetActive(false);

            // Large Hearthstone edge page arrows
            edgePrevButton = PrepUiTheme.CreateButton("EdgePrevArrow", binderPanel.transform, "◀", 34f, new Color(0.08f, 0.12f, 0.18f, 0.42f), PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var epRect = (RectTransform)edgePrevButton.transform;
            epRect.anchorMin = new Vector2(0f, 0.5f);
            epRect.anchorMax = new Vector2(0f, 0.5f);
            epRect.pivot = new Vector2(0f, 0.5f);
            epRect.anchoredPosition = new Vector2(6f, 0f);
            epRect.sizeDelta = new Vector2(44f, 220f);
            edgePrevButton.onClick.AddListener(() => StepPage(-1));

            edgeNextButton = PrepUiTheme.CreateButton("EdgeNextArrow", binderPanel.transform, "▶", 34f, new Color(0.08f, 0.12f, 0.18f, 0.42f), PrepUiTheme.GoldBright, PrepUiTheme.GoldDim);
            var enRect = (RectTransform)edgeNextButton.transform;
            enRect.anchorMin = new Vector2(1f, 0.5f);
            enRect.anchorMax = new Vector2(1f, 0.5f);
            enRect.pivot = new Vector2(1f, 0.5f);
            enRect.anchoredPosition = new Vector2(-6f, 0f);
            enRect.sizeDelta = new Vector2(44f, 220f);
            edgeNextButton.onClick.AddListener(() => StepPage(1));

            // Bottom Filter & Subtle Hint Bar
            Image bottomBar = PrepUiTheme.CreatePanel("BottomFilterBar", binderPanel.transform, PrepUiTheme.InkBgDark, PrepUiTheme.GoldDim);
            bottomBar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bottomBar.rectTransform.anchorMax = new Vector2(1f, 0f);
            bottomBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            bottomBar.rectTransform.anchoredPosition = Vector2.zero;
            bottomBar.rectTransform.sizeDelta = new Vector2(0f, 58f);

            RectTransform filterLeft = PrepUiTheme.CreateRect("FilterLeft", bottomBar.transform);
            filterLeft.anchorMin = new Vector2(0f, 0f);
            filterLeft.anchorMax = new Vector2(1f, 1f);
            filterLeft.offsetMin = new Vector2(16f, 10f);
            filterLeft.offsetMax = new Vector2(-240f, -10f);
            HorizontalLayoutGroup fhlg = filterLeft.gameObject.AddComponent<HorizontalLayoutGroup>();
            fhlg.spacing = 6f;
            fhlg.childAlignment = TextAnchor.MiddleLeft;
            fhlg.childControlWidth = false;
            fhlg.childControlHeight = true;

            TMP_Text costLbl = PrepUiTheme.CreateText("CostLbl", filterLeft, "费用:", 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Right, FontStyles.Bold);
            costLbl.rectTransform.sizeDelta = new Vector2(46f, 0f);

            (string label, EnergyFilterMode mode)[] costSpecs =
            {
                ("全", EnergyFilterMode.All),
                ("0", EnergyFilterMode.Cost0),
                ("1", EnergyFilterMode.Cost1),
                ("2", EnergyFilterMode.Cost2),
                ("3+", EnergyFilterMode.Cost3Plus)
            };
            for (int i = 0; i < costSpecs.Length; i++)
            {
                EnergyFilterMode mode = costSpecs[i].mode;
                Button b = PrepUiTheme.CreateButton($"Cost_{costSpecs[i].label}", filterLeft, costSpecs[i].label, 14f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, PrepUiTheme.GoldDim);
                ((RectTransform)b.transform).sizeDelta = new Vector2(42f, 0f);
                b.onClick.AddListener(() =>
                {
                    energyFilter = mode;
                    currentPage = 0;
                    RefreshAll();
                });
                energyFilterButtons.Add(b);
            }

            RectTransform spacer = PrepUiTheme.CreateRect("Spacer", filterLeft);
            spacer.sizeDelta = new Vector2(14f, 1f);

            TMP_Text xpLbl = PrepUiTheme.CreateText("XpLbl", filterLeft, "XP:", 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Right, FontStyles.Bold);
            xpLbl.rectTransform.sizeDelta = new Vector2(36f, 0f);

            (string label, XpFilterMode mode)[] xpSpecs =
            {
                ("全部", XpFilterMode.All),
                ("0级", XpFilterMode.Lv0),
                ("1-2级", XpFilterMode.Lv1To2),
                ("3+级", XpFilterMode.Lv3Plus)
            };
            for (int i = 0; i < xpSpecs.Length; i++)
            {
                XpFilterMode mode = xpSpecs[i].mode;
                Button b = PrepUiTheme.CreateButton($"Xp_{xpSpecs[i].label}", filterLeft, xpSpecs[i].label, 14f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, PrepUiTheme.GoldDim);
                ((RectTransform)b.transform).sizeDelta = new Vector2(64f, 0f);
                b.onClick.AddListener(() =>
                {
                    xpFilter = mode;
                    currentPage = 0;
                    RefreshAll();
                });
                xpFilterButtons.Add(b);
            }

            RectTransform spacer2 = PrepUiTheme.CreateRect("Spacer2", filterLeft);
            spacer2.sizeDelta = new Vector2(14f, 1f);

            onlyAllowedButton = PrepUiTheme.CreateButton("OnlyAllowedBtn", filterLeft, "仅看可用", 14f, PrepUiTheme.InkBgRow, PrepUiTheme.TextSecondary, PrepUiTheme.GoldDim);
            ((RectTransform)onlyAllowedButton.transform).sizeDelta = new Vector2(102f, 0f);
            onlyAllowedBg = onlyAllowedButton.GetComponent<Image>();
            onlyAllowedLabel = onlyAllowedButton.GetComponentInChildren<TMP_Text>();
            onlyAllowedButton.onClick.AddListener(() =>
            {
                onlyPlayableAllowed = !onlyPlayableAllowed;
                currentPage = 0;
                RefreshAll();
            });

            RectTransform spacer3 = PrepUiTheme.CreateRect("Spacer3", filterLeft);
            spacer3.sizeDelta = new Vector2(14f, 1f);

            TMP_Text gestureHint = PrepUiTheme.CreateText("GestureHint", filterLeft, "左键/拖入编入 · 右键检视 · 悬停滚轮切等级", 13f, PrepUiTheme.TextMuted, TextAlignmentOptions.Left);
            gestureHint.rectTransform.sizeDelta = new Vector2(310f, 0f);

            pageText = PrepUiTheme.CreateText("PageText", bottomBar.transform, "第 1 / 1 页", 16f, PrepUiTheme.GoldBright, TextAlignmentOptions.Right, FontStyles.Bold);
            pageText.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            pageText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            pageText.rectTransform.pivot = new Vector2(1f, 0.5f);
            pageText.rectTransform.anchoredPosition = new Vector2(-24f, 0f);
            pageText.rectTransform.sizeDelta = new Vector2(180f, 34f);

            // Right Current Deck List (width ~494px)
            Image deckPanel = PrepUiTheme.CreatePanel("DeckListPanel", rootRect, PrepUiTheme.InkBgPanel, PrepUiTheme.GoldBorder);
            deckPanelRect = deckPanel.rectTransform;
            deckPanelOutline = deckPanel.GetComponent<Outline>();
            deckPanelRect.anchorMin = new Vector2(1f, 0f);
            deckPanelRect.anchorMax = new Vector2(1f, 1f);
            deckPanelRect.pivot = new Vector2(1f, 0.5f);
            deckPanelRect.offsetMin = new Vector2(-512f, 18f);
            deckPanelRect.offsetMax = new Vector2(-18f, -88f);

            TMP_Text deckHeader = PrepUiTheme.CreateText("DeckHeader", deckPanel.transform, "当前构筑牌组", 20f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left, FontStyles.Bold);
            deckHeader.rectTransform.anchorMin = new Vector2(0f, 1f);
            deckHeader.rectTransform.anchorMax = new Vector2(1f, 1f);
            deckHeader.rectTransform.pivot = new Vector2(0.5f, 1f);
            deckHeader.rectTransform.anchoredPosition = new Vector2(0f, -12f);
            deckHeader.rectTransform.sizeDelta = new Vector2(-28f, 28f);

            TMP_Text deckHint = PrepUiTheme.CreateText("DeckHint", deckPanel.transform, "单击/拖出退1张 · 右键检视", 12f, PrepUiTheme.TextMuted, TextAlignmentOptions.Right);
            deckHint.rectTransform.anchorMin = new Vector2(0f, 1f);
            deckHint.rectTransform.anchorMax = new Vector2(1f, 1f);
            deckHint.rectTransform.pivot = new Vector2(0.5f, 1f);
            deckHint.rectTransform.anchoredPosition = new Vector2(0f, -16f);
            deckHint.rectTransform.sizeDelta = new Vector2(-28f, 22f);

            validationBannerText = PrepUiTheme.CreateText("ValidationBanner", deckPanel.transform, "", 14f, PrepUiTheme.SuccessGreen, TextAlignmentOptions.Left, FontStyles.Normal, enableWordWrap: true);
            validationBannerText.rectTransform.anchorMin = new Vector2(0f, 1f);
            validationBannerText.rectTransform.anchorMax = new Vector2(1f, 1f);
            validationBannerText.rectTransform.pivot = new Vector2(0.5f, 1f);
            validationBannerText.rectTransform.anchoredPosition = new Vector2(0f, -42f);
            validationBannerText.rectTransform.sizeDelta = new Vector2(-28f, 34f);

            Image div = PrepUiTheme.CreateDivider("DeckHeaderDiv", deckPanel.transform, PrepUiTheme.GoldDim, 1.5f);
            div.rectTransform.anchorMin = new Vector2(0f, 1f);
            div.rectTransform.anchorMax = new Vector2(1f, 1f);
            div.rectTransform.pivot = new Vector2(0.5f, 1f);
            div.rectTransform.anchoredPosition = new Vector2(0f, -80f);
            div.rectTransform.sizeDelta = new Vector2(-24f, 1.5f);

            // ScrollView for deck rows
            RectTransform scrollRectGo = PrepUiTheme.CreateRect("DeckScrollView", deckPanel.transform);
            scrollRectGo.anchorMin = new Vector2(0f, 0f);
            scrollRectGo.anchorMax = new Vector2(1f, 1f);
            scrollRectGo.offsetMin = new Vector2(10f, 12f);
            scrollRectGo.offsetMax = new Vector2(-10f, -88f);
            Image scrollCatcher = scrollRectGo.gameObject.AddComponent<Image>();
            scrollCatcher.color = new Color(0f, 0f, 0f, 0f);
            scrollCatcher.raycastTarget = true;
            deckScrollRect = scrollRectGo.gameObject.AddComponent<ScrollRect>();
            deckScrollRect.horizontal = false;
            deckScrollRect.vertical = true;
            deckScrollRect.movementType = ScrollRect.MovementType.Clamped;
            deckScrollRect.inertia = true;
            deckScrollRect.decelerationRate = 0.135f;
            deckScrollRect.scrollSensitivity = 56f;

            RectTransform viewport = PrepUiTheme.CreateRect("Viewport", scrollRectGo);
            PrepUiTheme.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = PrepUiTheme.CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(4, 4, 4, 10);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter csf = content.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            deckScrollRect.viewport = viewport;
            deckScrollRect.content = content;
            deckListContent = content;

            BuildTooltip(rootRect);
            BuildDragGhost(rootRect);
            BuildInspectModal(rootRect);
        }

        private void BuildTooltip(RectTransform root)
        {
            Image panel = PrepUiTheme.CreatePanel("CardPreviewTooltip", root, PrepUiTheme.InkBgDark, PrepUiTheme.GoldBright);
            tooltipRoot = panel.gameObject;
            panel.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            panel.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            panel.rectTransform.pivot = new Vector2(1f, 0.5f);
            panel.rectTransform.anchoredPosition = new Vector2(-526f, 0f);
            panel.rectTransform.sizeDelta = new Vector2(310f, 210f);
            panel.raycastTarget = false;

            tooltipAccent = PrepUiTheme.CreatePanel("Accent", panel.transform, PrepUiTheme.GoldBright);
            tooltipAccent.rectTransform.anchorMin = new Vector2(0f, 1f);
            tooltipAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            tooltipAccent.rectTransform.pivot = new Vector2(0.5f, 1f);
            tooltipAccent.rectTransform.anchoredPosition = Vector2.zero;
            tooltipAccent.rectTransform.sizeDelta = new Vector2(0f, 8f);
            tooltipAccent.raycastTarget = false;

            tooltipTitleText = PrepUiTheme.CreateText("Title", panel.transform, "", 20f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            tooltipTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            tooltipTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            tooltipTitleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            tooltipTitleText.rectTransform.anchoredPosition = new Vector2(0f, -18f);
            tooltipTitleText.rectTransform.sizeDelta = new Vector2(-28f, 28f);

            tooltipMetaText = PrepUiTheme.CreateText("Meta", panel.transform, "", 14f, PrepUiTheme.GoldBright, TextAlignmentOptions.Left);
            tooltipMetaText.rectTransform.anchorMin = new Vector2(0f, 1f);
            tooltipMetaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            tooltipMetaText.rectTransform.pivot = new Vector2(0.5f, 1f);
            tooltipMetaText.rectTransform.anchoredPosition = new Vector2(0f, -50f);
            tooltipMetaText.rectTransform.sizeDelta = new Vector2(-28f, 24f);

            tooltipDescText = PrepUiTheme.CreateText("Desc", panel.transform, "", 15f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            tooltipDescText.rectTransform.anchorMin = new Vector2(0f, 0f);
            tooltipDescText.rectTransform.anchorMax = new Vector2(1f, 1f);
            tooltipDescText.rectTransform.offsetMin = new Vector2(14f, 14f);
            tooltipDescText.rectTransform.offsetMax = new Vector2(-14f, -82f);

            tooltipRoot.SetActive(false);
        }

        private void BuildDragGhost(RectTransform root)
        {
            Image ghost = PrepUiTheme.CreatePanel("DragGhost", root, new Color(0.10f, 0.16f, 0.24f, 0.90f), PrepUiTheme.GoldBright);
            dragGhostRoot = ghost.gameObject;
            dragGhostRect = ghost.rectTransform;
            dragGhostRect.anchorMin = new Vector2(0.5f, 0.5f);
            dragGhostRect.anchorMax = new Vector2(0.5f, 0.5f);
            dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
            dragGhostRect.sizeDelta = new Vector2(236f, 52f);
            ghost.raycastTarget = false;

            dragGhostAccent = PrepUiTheme.CreatePanel("Accent", ghost.transform, PrepUiTheme.GoldBright);
            dragGhostAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            dragGhostAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            dragGhostAccent.rectTransform.pivot = new Vector2(0f, 0.5f);
            dragGhostAccent.rectTransform.anchoredPosition = Vector2.zero;
            dragGhostAccent.rectTransform.sizeDelta = new Vector2(8f, 0f);
            dragGhostAccent.raycastTarget = false;

            dragGhostCostText = PrepUiTheme.CreateText("Cost", ghost.transform, "1", 20f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            dragGhostCostText.rectTransform.anchorMin = new Vector2(0f, 0f);
            dragGhostCostText.rectTransform.anchorMax = new Vector2(0f, 1f);
            dragGhostCostText.rectTransform.pivot = new Vector2(0f, 0.5f);
            dragGhostCostText.rectTransform.anchoredPosition = new Vector2(12f, 0f);
            dragGhostCostText.rectTransform.sizeDelta = new Vector2(30f, 0f);

            dragGhostTitleText = PrepUiTheme.CreateText("Title", ghost.transform, "", 17f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            dragGhostTitleText.rectTransform.anchorMin = new Vector2(0f, 0f);
            dragGhostTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            dragGhostTitleText.rectTransform.offsetMin = new Vector2(46f, 0f);
            dragGhostTitleText.rectTransform.offsetMax = new Vector2(-56f, 0f);

            dragGhostBadgeText = PrepUiTheme.CreateText("Badge", ghost.transform, "", 13f, PrepUiTheme.GoldBright, TextAlignmentOptions.Right, FontStyles.Bold);
            dragGhostBadgeText.rectTransform.anchorMin = new Vector2(1f, 0f);
            dragGhostBadgeText.rectTransform.anchorMax = new Vector2(1f, 1f);
            dragGhostBadgeText.rectTransform.pivot = new Vector2(1f, 0.5f);
            dragGhostBadgeText.rectTransform.anchoredPosition = new Vector2(-10f, 0f);
            dragGhostBadgeText.rectTransform.sizeDelta = new Vector2(52f, 0f);

            dragGhostRoot.SetActive(false);
        }

        private void BuildInspectModal(RectTransform root)
        {
            Image dim = PrepUiTheme.CreatePanel("InspectModal", root, new Color(0.02f, 0.04f, 0.07f, 0.80f));
            inspectModalRoot = dim.gameObject;
            PrepUiTheme.Stretch(dim.rectTransform);
            ModalBackdropCloser closer = dim.gameObject.AddComponent<ModalBackdropCloser>();
            closer.Bind(() => TryCloseInspectModal());

            // Centered Hero Card
            Image cardBox = PrepUiTheme.CreatePanel("HeroCard", dim.transform, PrepUiTheme.InkBgCardFace, PrepUiTheme.GoldBright);
            cardBox.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            cardBox.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            cardBox.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            cardBox.rectTransform.anchoredPosition = new Vector2(0f, 68f);
            cardBox.rectTransform.sizeDelta = new Vector2(440f, 520f);
            cardBox.raycastTarget = true;

            inspectAccent = PrepUiTheme.CreatePanel("Accent", cardBox.transform, PrepUiTheme.GoldBright);
            inspectAccent.rectTransform.anchorMin = new Vector2(0f, 1f);
            inspectAccent.rectTransform.anchorMax = new Vector2(1f, 1f);
            inspectAccent.rectTransform.pivot = new Vector2(0.5f, 1f);
            inspectAccent.rectTransform.anchoredPosition = Vector2.zero;
            inspectAccent.rectTransform.sizeDelta = new Vector2(0f, 14f);
            inspectAccent.raycastTarget = false;

            Image costBadge = PrepUiTheme.CreatePanel("CostBadge", cardBox.transform, new Color(0.09f, 0.21f, 0.36f, 0.98f), PrepUiTheme.GoldBright);
            costBadge.rectTransform.anchorMin = new Vector2(0f, 1f);
            costBadge.rectTransform.anchorMax = new Vector2(0f, 1f);
            costBadge.rectTransform.pivot = new Vector2(0f, 1f);
            costBadge.rectTransform.anchoredPosition = new Vector2(20f, -26f);
            costBadge.rectTransform.sizeDelta = new Vector2(54f, 54f);
            costBadge.raycastTarget = false;
            inspectCostText = PrepUiTheme.CreateText("Cost", costBadge.transform, "1", 28f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            PrepUiTheme.Stretch(inspectCostText.rectTransform);

            inspectXpText = PrepUiTheme.CreateText("XpLabel", cardBox.transform, "XP 0", 18f, PrepUiTheme.GoldBright, TextAlignmentOptions.Right, FontStyles.Bold);
            inspectXpText.rectTransform.anchorMin = new Vector2(1f, 1f);
            inspectXpText.rectTransform.anchorMax = new Vector2(1f, 1f);
            inspectXpText.rectTransform.pivot = new Vector2(1f, 1f);
            inspectXpText.rectTransform.anchoredPosition = new Vector2(-22f, -38f);
            inspectXpText.rectTransform.sizeDelta = new Vector2(180f, 32f);

            Image artFrame = PrepUiTheme.CreatePanel("ArtFrame", cardBox.transform, new Color(0.05f, 0.08f, 0.13f, 0.92f), PrepUiTheme.GoldDim);
            artFrame.rectTransform.anchorMin = new Vector2(0f, 1f);
            artFrame.rectTransform.anchorMax = new Vector2(1f, 1f);
            artFrame.rectTransform.pivot = new Vector2(0.5f, 1f);
            artFrame.rectTransform.anchoredPosition = new Vector2(0f, -94f);
            artFrame.rectTransform.sizeDelta = new Vector2(-40f, 156f);
            artFrame.raycastTarget = false;

            RectTransform artRect = PrepUiTheme.CreateRect("ArtImage", artFrame.transform);
            PrepUiTheme.Stretch(artRect, 8f, 8f, 8f, 8f);
            inspectArtImage = artRect.gameObject.AddComponent<Image>();
            inspectArtImage.preserveAspect = true;
            inspectArtImage.raycastTarget = false;

            inspectTitleText = PrepUiTheme.CreateText("Title", cardBox.transform, "", 28f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Center, FontStyles.Bold);
            inspectTitleText.rectTransform.anchorMin = new Vector2(0f, 1f);
            inspectTitleText.rectTransform.anchorMax = new Vector2(1f, 1f);
            inspectTitleText.rectTransform.pivot = new Vector2(0.5f, 1f);
            inspectTitleText.rectTransform.anchoredPosition = new Vector2(0f, -262f);
            inspectTitleText.rectTransform.sizeDelta = new Vector2(-36f, 40f);

            inspectMetaText = PrepUiTheme.CreateText("Meta", cardBox.transform, "", 16f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            inspectMetaText.rectTransform.anchorMin = new Vector2(0f, 1f);
            inspectMetaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            inspectMetaText.rectTransform.pivot = new Vector2(0.5f, 1f);
            inspectMetaText.rectTransform.anchoredPosition = new Vector2(0f, -304f);
            inspectMetaText.rectTransform.sizeDelta = new Vector2(-36f, 26f);

            inspectDescText = PrepUiTheme.CreateText("Desc", cardBox.transform, "", 18f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
            inspectDescText.rectTransform.anchorMin = new Vector2(0f, 0f);
            inspectDescText.rectTransform.anchorMax = new Vector2(1f, 1f);
            inspectDescText.rectTransform.offsetMin = new Vector2(28f, 64f);
            inspectDescText.rectTransform.offsetMax = new Vector2(-28f, -340f);

            inspectStatusText = PrepUiTheme.CreateText("Status", cardBox.transform, "", 15f, PrepUiTheme.SuccessGreen, TextAlignmentOptions.Center, FontStyles.Bold);
            inspectStatusText.rectTransform.anchorMin = new Vector2(0f, 0f);
            inspectStatusText.rectTransform.anchorMax = new Vector2(1f, 0f);
            inspectStatusText.rectTransform.pivot = new Vector2(0.5f, 0f);
            inspectStatusText.rectTransform.anchoredPosition = new Vector2(0f, 20f);
            inspectStatusText.rectTransform.sizeDelta = new Vector2(-36f, 28f);

            // Horizontal upgrade tiers comparison strip below the hero card
            RectTransform variantsRow = PrepUiTheme.CreateRect("VariantsRow", dim.transform);
            variantsRow.anchorMin = new Vector2(0.5f, 0.5f);
            variantsRow.anchorMax = new Vector2(0.5f, 0.5f);
            variantsRow.pivot = new Vector2(0.5f, 0.5f);
            variantsRow.anchoredPosition = new Vector2(0f, -296f);
            variantsRow.sizeDelta = new Vector2(960f, 128f);
            HorizontalLayoutGroup vhlg = variantsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            vhlg.spacing = 18f;
            vhlg.childAlignment = TextAnchor.MiddleCenter;
            vhlg.childControlWidth = false;
            vhlg.childControlHeight = false;
            inspectVariantsRow = variantsRow;

            TMP_Text hint = PrepUiTheme.CreateText("CloseHint", dim.transform, "点击空白处 / 右键 / [Esc] 关闭检视", 16f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Center, FontStyles.Bold);
            hint.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            hint.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            hint.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            hint.rectTransform.anchoredPosition = new Vector2(0f, -390f);
            hint.rectTransform.sizeDelta = new Vector2(520f, 28f);

            inspectModalRoot.SetActive(false);
        }

        public void Open(
            PrepSessionState prepSession,
            Func<string, Sprite> cardIconLookup,
            Action deckChangedCallback,
            Action closeCallback)
        {
            EnsureBuilt();
            session = prepSession;
            iconLookup = cardIconLookup;
            onDeckChanged = deckChangedCallback;
            onCloseRequested = closeCallback;

            if (session != null && cachedDeckListCommanderId != session.CommanderId)
            {
                cachedDeckListCommanderId = session.CommanderId;
                activeTab = BinderTabKind.All;
                currentPage = 0;
                stickyVariantByGroup.Clear();
                RebuildTabs();
            }

            if (toastText != null)
            {
                toastText.text = string.Empty;
            }

            TryCloseInspectModal();
            HideDragGhost();
            gameObject.SetActive(true);
            RefreshAll();
        }

        public void Close()
        {
            TryCloseInspectModal();
            HideDragGhost();
            HideTooltip();
            gameObject.SetActive(false);
        }

        public bool TryCloseInspectModal()
        {
            if (inspectModalRoot != null && inspectModalRoot.activeSelf)
            {
                inspectModalRoot.SetActive(false);
                return true;
            }

            return false;
        }

        public void OpenInspectModalForFamily(CardUpgradeFamily family, int activeVariantIndex)
        {
            if (family == null || family.Variants.Count == 0)
            {
                return;
            }

            HideTooltip();
            int clamped = Mathf.Clamp(activeVariantIndex, 0, family.Variants.Count - 1);
            CardUpgradeVariantState activeVar = family.Variants[clamped];
            ShowInspectModalCard(activeVar.Card, activeVar.IsAllowedByCommander && activeVar.IsRuntimeSupported, activeVar.LockReason);

            ClearSpawnedInspectVariants();
            if (family.Variants.Count > 1)
            {
                inspectVariantsRow.gameObject.SetActive(true);
                for (int i = 0; i < family.Variants.Count; i++)
                {
                    int idx = i;
                    CardUpgradeVariantState v = family.Variants[i];
                    bool isSel = i == clamped;
                    bool locked = !v.IsAllowedByCommander || !v.IsRuntimeSupported;
                    Color border = isSel ? PrepUiTheme.GoldBright : (locked ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldDim);
                    Image box = PrepUiTheme.CreatePanel($"Tier_{i}", inspectVariantsRow, isSel ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgDark, border);
                    box.rectTransform.sizeDelta = new Vector2(280f, 118f);

                    Button btn = box.gameObject.AddComponent<Button>();
                    btn.targetGraphic = box;
                    btn.onClick.AddListener(() => OpenInspectModalForFamily(family, idx));

                    string lockSuffix = locked ? $"  [锁]" : string.Empty;
                    TMP_Text t = PrepUiTheme.CreateText("Title", box.transform, $"{v.Card.Name}  Lv{v.Card.XpLevel}{lockSuffix}", 16f, locked ? PrepUiTheme.ErrorRed : (isSel ? PrepUiTheme.GoldBright : PrepUiTheme.TextPrimary), TextAlignmentOptions.Left, FontStyles.Bold);
                    t.rectTransform.anchorMin = new Vector2(0f, 1f);
                    t.rectTransform.anchorMax = new Vector2(1f, 1f);
                    t.rectTransform.pivot = new Vector2(0.5f, 1f);
                    t.rectTransform.anchoredPosition = new Vector2(0f, -10f);
                    t.rectTransform.sizeDelta = new Vector2(-20f, 26f);

                    TMP_Text d = PrepUiTheme.CreateText("Desc", box.transform, v.Card.Desc, 13f, PrepUiTheme.TextSecondary, TextAlignmentOptions.TopLeft, FontStyles.Normal, enableWordWrap: true);
                    d.rectTransform.anchorMin = new Vector2(0f, 0f);
                    d.rectTransform.anchorMax = new Vector2(1f, 1f);
                    d.rectTransform.offsetMin = new Vector2(12f, 10f);
                    d.rectTransform.offsetMax = new Vector2(-12f, -40f);

                    spawnedInspectVariants.Add(box.gameObject);
                }
            }
            else
            {
                inspectVariantsRow.gameObject.SetActive(false);
            }

            inspectModalRoot.SetActive(true);
        }

        public void OpenInspectModalForCard(CardConfig card)
        {
            if (card == null)
            {
                return;
            }

            if (session != null)
            {
                List<CardUpgradeFamily> allFamilies = LubanDeckbuilderService.BuildAvailableCardFamilies(
                    session.CommanderId,
                    session.GetDeployedCharacterIdList(),
                    includeUnimplemented: true);
                int group = LubanDeckbuilderService.GetEffectiveUpgradeGroup(card);
                for (int i = 0; i < allFamilies.Count; i++)
                {
                    if (allFamilies[i].UpgradeGroup != group)
                    {
                        continue;
                    }

                    for (int v = 0; v < allFamilies[i].Variants.Count; v++)
                    {
                        if (allFamilies[i].Variants[v].Card.Id == card.Id)
                        {
                            OpenInspectModalForFamily(allFamilies[i], v);
                            return;
                        }
                    }
                }
            }

            HideTooltip();
            ClearSpawnedInspectVariants();
            inspectVariantsRow.gameObject.SetActive(false);
            ShowInspectModalCard(card, true, string.Empty);
            inspectModalRoot.SetActive(true);
        }

        private void ShowInspectModalCard(CardConfig card, bool isAllowed, string lockReason)
        {
            Color accent = PrepUiTheme.GetCardColorAccent(card.Color);
            inspectAccent.color = isAllowed ? accent : PrepUiTheme.TextMuted;
            inspectCostText.text = card.EnergyCost.ToString();
            inspectXpText.text = card.XpLevel > 0 ? $"XP {card.XpLevel}" : "XP 0";

            Sprite icon = iconLookup != null ? iconLookup(card.Code) : null;
            inspectArtImage.enabled = icon != null;
            inspectArtImage.sprite = icon;

            inspectTitleText.text = card.Name;
            string wpn = PrepUiTheme.GetWeaponReqShortName(card.WeaponReq);
            string wpnPart = string.IsNullOrEmpty(wpn) ? string.Empty : $" · {wpn}";
            inspectMetaText.text = $"{PrepUiTheme.GetCardColorShortName(card.Color)} · {PrepUiTheme.GetCastModeShortName(card.CastMode)}{wpnPart}";
            inspectMetaText.color = accent;
            inspectDescText.text = card.Desc;

            if (!isAllowed)
            {
                inspectStatusText.text = $"[锁] {lockReason}";
                inspectStatusText.color = PrepUiTheme.ErrorRed;
            }
            else if (card.Role == CardRoleCfg.CommanderSignature || card.Role == CardRoleCfg.Weakness)
            {
                inspectStatusText.text = "指挥官强制锁定卡（不占自选槽与 XP）";
                inspectStatusText.color = PrepUiTheme.GoldBright;
            }
            else
            {
                int copies = GetCopiesInDeckOfCard(card.Id);
                int maxCopies = LubanDeckbuilderService.GetCardMaxCopies(card);
                inspectStatusText.text = $"当前已编入：{copies} / {maxCopies}";
                inspectStatusText.color = copies > 0 ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextSecondary;
            }
        }

        private void ClearSpawnedInspectVariants()
        {
            for (int i = 0; i < spawnedInspectVariants.Count; i++)
            {
                if (spawnedInspectVariants[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(spawnedInspectVariants[i]);
                    }
                    else
                    {
                        DestroyImmediate(spawnedInspectVariants[i]);
                    }
                }
            }

            spawnedInspectVariants.Clear();
        }

        public void RefreshAll()
        {
            if (session == null || !isBuilt)
            {
                return;
            }

            session.Revalidate();
            RefreshHeader();
            RefreshFilterVisuals();
            RefreshBinderGrid();
            RefreshDeckList();
        }

        public void ClickBinderTile(int index)
        {
            if (index >= 0 && index < binderTiles.Count && binderTiles[index].gameObject.activeSelf)
            {
                binderTiles[index].TriggerCardClick();
            }
        }

        public void CycleBinderTileVariant(int index, int delta)
        {
            if (index >= 0 && index < binderTiles.Count && binderTiles[index].gameObject.activeSelf)
            {
                binderTiles[index].StepVariant(delta);
            }
        }

        public void StepPage(int delta)
        {
            if (totalPages <= 1)
            {
                return;
            }

            int next = Mathf.Clamp(currentPage + delta, 0, totalPages - 1);
            if (next == currentPage)
            {
                return;
            }

            currentPage = next;
            RefreshBinderGrid();
        }

        private void RebuildTabs()
        {
            for (int i = 0; i < tabButtons.Count; i++)
            {
                if (tabButtons[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(tabButtons[i].gameObject);
                    }
                    else
                    {
                        DestroyImmediate(tabButtons[i].gameObject);
                    }
                }
            }

            tabButtons.Clear();
            tabMeta.Clear();

            AddTab("全部", BinderTabKind.All, CardColorCfg.Neutral, PrepUiTheme.GoldBorder);
            AddTab("基础", BinderTabKind.Basic, CardColorCfg.Neutral, PrepUiTheme.TextSecondary);

            if (Config.Commander.TryGet(session.CommanderId, out CommanderConfig cmd) && cmd.Allowances != null)
            {
                for (int i = 0; i < cmd.Allowances.Count; i++)
                {
                    ColorXpAllowanceConfig a = cmd.Allowances[i];
                    AddTab(
                        $"{PrepUiTheme.GetCardColorShortName(a.Color)}≤{a.MaxXpLevel}",
                        BinderTabKind.Color,
                        a.Color,
                        PrepUiTheme.GetCardColorAccent(a.Color));
                }
            }

            AddTab("★ 角色专属", BinderTabKind.CharacterSignature, CardColorCfg.Neutral, PrepUiTheme.GoldBright);
        }

        private void AddTab(string label, BinderTabKind kind, CardColorCfg color, Color borderColor)
        {
            Button btn = PrepUiTheme.CreateButton($"Tab_{label}", tabBarRoot, label, 15f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, borderColor);
            ((RectTransform)btn.transform).sizeDelta = new Vector2(Mathf.Max(82f, label.Length * 18f + 26f), 40f);
            int idx = tabButtons.Count;
            btn.onClick.AddListener(() =>
            {
                var meta = tabMeta[idx];
                activeTab = meta.kind;
                activeColorTab = meta.color;
                currentPage = 0;
                RefreshAll();
            });
            tabButtons.Add(btn);
            tabMeta.Add((kind, color));
        }

        private void RefreshHeader()
        {
            Config.Commander.TryGet(session.CommanderId, out CommanderConfig cmd);
            Config.Character.TryGet(session.CommanderId, out CharacterConfig ch);
            commanderTitleText.text = $"★ 主帅：{(ch != null ? ch.Name : session.CommanderId.ToString())}";

            if (cmd?.Allowances != null && cmd.Allowances.Count > 0)
            {
                var parts = new List<string>(cmd.Allowances.Count);
                for (int i = 0; i < cmd.Allowances.Count; i++)
                {
                    ColorXpAllowanceConfig a = cmd.Allowances[i];
                    parts.Add($"{PrepUiTheme.GetCardColorShortName(a.Color)}≤{a.MaxXpLevel}级");
                }

                commanderAllowancesText.text = "色系权限：" + string.Join("  ·  ", parts);
            }
            else
            {
                commanderAllowancesText.text = "色系权限：仅中立基础卡";
            }

            LubanDeckValidationResult val = session.CurrentValidation;
            bool overXp = val.UsedXp > val.CampaignXpCap;
            xpSummaryText.text = $"战役 XP 预算  {val.UsedXp} / {val.CampaignXpCap}" + (overXp ? "  [超支!]" : string.Empty);
            xpSummaryText.color = overXp ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright;

            int visibleNotches = Mathf.Clamp(Mathf.Max(val.CampaignXpCap, val.UsedXp), 0, MaxXpNotches);
            for (int i = 0; i < MaxXpNotches; i++)
            {
                bool show = i < visibleNotches;
                xpNotchImages[i].gameObject.SetActive(show);
                if (!show)
                {
                    continue;
                }

                if (i < val.UsedXp)
                {
                    xpNotchImages[i].color = i >= val.CampaignXpCap ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright;
                }
                else
                {
                    xpNotchImages[i].color = new Color(0.28f, 0.30f, 0.34f, 0.72f);
                }
            }

            bool countOk = val.CurrentCustomCount == val.RequiredCustomCount;
            countSummaryText.text = $"自选 {val.CurrentCustomCount}/{val.RequiredCustomCount}（总 {val.TotalDeckCount}）";
            countSummaryText.color = countOk ? PrepUiTheme.TextPrimary : PrepUiTheme.ErrorRed;

            bool hasInvalidCards = val.IssuesByCardId.Count > 0;
            stripInvalidButton.gameObject.SetActive(hasInvalidCards);
        }

        private void RefreshFilterVisuals()
        {
            for (int i = 0; i < tabButtons.Count; i++)
            {
                var meta = tabMeta[i];
                bool active = meta.kind == activeTab && (meta.kind != BinderTabKind.Color || meta.color == activeColorTab);
                Image bg = tabButtons[i].GetComponent<Image>();
                bg.color = active ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow;
                TMP_Text t = tabButtons[i].GetComponentInChildren<TMP_Text>();
                t.color = active ? PrepUiTheme.GoldBright : PrepUiTheme.TextSecondary;
            }

            EnergyFilterMode[] costModes =
            {
                EnergyFilterMode.All, EnergyFilterMode.Cost0, EnergyFilterMode.Cost1, EnergyFilterMode.Cost2, EnergyFilterMode.Cost3Plus
            };
            for (int i = 0; i < energyFilterButtons.Count && i < costModes.Length; i++)
            {
                bool active = energyFilter == costModes[i];
                energyFilterButtons[i].GetComponent<Image>().color = active ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow;
                energyFilterButtons[i].GetComponentInChildren<TMP_Text>().color = active ? PrepUiTheme.GoldBright : PrepUiTheme.TextSecondary;
            }

            XpFilterMode[] xpModes =
            {
                XpFilterMode.All, XpFilterMode.Lv0, XpFilterMode.Lv1To2, XpFilterMode.Lv3Plus
            };
            for (int i = 0; i < xpFilterButtons.Count && i < xpModes.Length; i++)
            {
                bool active = xpFilter == xpModes[i];
                xpFilterButtons[i].GetComponent<Image>().color = active ? PrepUiTheme.InkBgRowSelected : PrepUiTheme.InkBgRow;
                xpFilterButtons[i].GetComponentInChildren<TMP_Text>().color = active ? PrepUiTheme.GoldBright : PrepUiTheme.TextSecondary;
            }

            onlyAllowedBg.color = onlyPlayableAllowed ? new Color(0.14f, 0.30f, 0.22f, 0.96f) : PrepUiTheme.InkBgRow;
            onlyAllowedLabel.color = onlyPlayableAllowed ? PrepUiTheme.SuccessGreen : PrepUiTheme.TextSecondary;
        }

        private void RefreshBinderGrid()
        {
            filteredFamilies.Clear();
            List<CardUpgradeFamily> allFamilies = LubanDeckbuilderService.BuildAvailableCardFamilies(
                session.CommanderId,
                session.GetDeployedCharacterIdList(),
                includeUnimplemented: false);

            for (int i = 0; i < allFamilies.Count; i++)
            {
                CardUpgradeFamily fam = allFamilies[i];
                if (!MatchesTab(fam) || !MatchesBottomFilters(fam))
                {
                    continue;
                }

                filteredFamilies.Add(fam);
            }

            totalPages = Mathf.Max(1, Mathf.CeilToInt(filteredFamilies.Count / (float)CardsPerPage));
            currentPage = Mathf.Clamp(currentPage, 0, totalPages - 1);

            pageText.text = $"第 {currentPage + 1} / {totalPages} 页";
            edgePrevButton.interactable = currentPage > 0;
            edgeNextButton.interactable = currentPage < totalPages - 1;
            edgePrevButton.gameObject.SetActive(currentPage > 0);
            edgeNextButton.gameObject.SetActive(currentPage < totalPages - 1);
            emptyBinderText.gameObject.SetActive(filteredFamilies.Count == 0);

            int startIdx = currentPage * CardsPerPage;
            for (int slot = 0; slot < CardsPerPage; slot++)
            {
                int dataIdx = startIdx + slot;
                if (dataIdx >= filteredFamilies.Count)
                {
                    binderTiles[slot].gameObject.SetActive(false);
                    continue;
                }

                CardUpgradeFamily fam = filteredFamilies[dataIdx];
                int initialVarIdx = ResolveInitialVariantIndex(fam);
                binderTiles[slot].Bind(
                    fam,
                    initialVarIdx,
                    GetCopiesInDeckOfCard,
                    GetOtherVariantInDeckXp,
                    iconLookup);
            }
        }

        private bool MatchesTab(CardUpgradeFamily fam)
        {
            switch (activeTab)
            {
                case BinderTabKind.Basic:
                    return fam.Role == CardRoleCfg.Basic;
                case BinderTabKind.CharacterSignature:
                    return fam.Role == CardRoleCfg.CharacterSignature;
                case BinderTabKind.Color:
                    return fam.Role != CardRoleCfg.Basic && fam.Color == activeColorTab;
                default:
                    return true;
            }
        }

        private bool MatchesBottomFilters(CardUpgradeFamily fam)
        {
            for (int i = 0; i < fam.Variants.Count; i++)
            {
                CardUpgradeVariantState v = fam.Variants[i];
                if (onlyPlayableAllowed && (!v.IsAllowedByCommander || !v.IsRuntimeSupported))
                {
                    continue;
                }

                if (energyFilter != EnergyFilterMode.All)
                {
                    int c = v.Card.EnergyCost;
                    if (energyFilter == EnergyFilterMode.Cost3Plus)
                    {
                        if (c < 3) continue;
                    }
                    else if (c != (int)energyFilter)
                    {
                        continue;
                    }
                }

                if (xpFilter != XpFilterMode.All)
                {
                    int xp = v.Card.XpLevel;
                    if (xpFilter == XpFilterMode.Lv0 && xp != 0) continue;
                    if (xpFilter == XpFilterMode.Lv1To2 && (xp < 1 || xp > 2)) continue;
                    if (xpFilter == XpFilterMode.Lv3Plus && xp < 3) continue;
                }

                return true;
            }

            return false;
        }

        private int ResolveInitialVariantIndex(CardUpgradeFamily fam)
        {
            if (stickyVariantByGroup.TryGetValue(fam.UpgradeGroup, out int sticky) &&
                sticky >= 0 && sticky < fam.Variants.Count)
            {
                return sticky;
            }

            for (int i = 0; i < fam.Variants.Count; i++)
            {
                if (GetCopiesInDeckOfCard(fam.Variants[i].Card.Id) > 0)
                {
                    return i;
                }
            }

            return 0;
        }

        private int GetCopiesInDeckOfCard(int cardId)
        {
            int count = 0;
            IReadOnlyList<int> list = session.CurrentCustomCardIds;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == cardId)
                {
                    count++;
                }
            }

            return count;
        }

        private int GetOtherVariantInDeckXp(int cardId)
        {
            if (!Config.Card.TryGet(cardId, out CardConfig target) || target.Role == CardRoleCfg.Basic)
            {
                return -1;
            }

            int group = LubanDeckbuilderService.GetEffectiveUpgradeGroup(target);
            IReadOnlyList<int> list = session.CurrentCustomCardIds;
            for (int i = 0; i < list.Count; i++)
            {
                int id = list[i];
                if (id == cardId)
                {
                    continue;
                }

                if (Config.Card.TryGet(id, out CardConfig existing) && LubanDeckbuilderService.GetEffectiveUpgradeGroup(existing) == group)
                {
                    return existing.XpLevel;
                }
            }

            return -1;
        }

        private void RefreshDeckList()
        {
            for (int i = 0; i < spawnedDeckRows.Count; i++)
            {
                if (spawnedDeckRows[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(spawnedDeckRows[i]);
                    }
                    else
                    {
                        DestroyImmediate(spawnedDeckRows[i]);
                    }
                }
            }

            spawnedDeckRows.Clear();

            LubanDeckValidationResult val = session.CurrentValidation;
            if (val.IsValid)
            {
                validationBannerText.text = "✓ 构筑合法，可随时开始战斗";
                validationBannerText.color = PrepUiTheme.SuccessGreen;
            }
            else
            {
                string first = val.Issues.Count > 0 ? val.Issues[0].Message : "构筑未完成";
                validationBannerText.text = $"! {first}";
                validationBannerText.color = PrepUiTheme.ErrorRed;
            }

            AddSectionHeader("强制编入（锁定 · 不占自选/XP）", PrepUiTheme.GoldBright);
            for (int i = 0; i < val.MandatoryCardIds.Count; i++)
            {
                if (Config.Card.TryGet(val.MandatoryCardIds[i], out CardConfig mc))
                {
                    AddLockedDeckRow(mc);
                }
            }

            AddSectionHeader($"自选牌组（{val.CurrentCustomCount} / {val.RequiredCustomCount}）", PrepUiTheme.TextPrimary);

            var groupedCounts = new Dictionary<int, int>();
            for (int i = 0; i < session.CurrentCustomCardIds.Count; i++)
            {
                int id = session.CurrentCustomCardIds[i];
                groupedCounts.TryGetValue(id, out int cnt);
                groupedCounts[id] = cnt + 1;
            }

            var orderedEntries = groupedCounts
                .Select(kv => new { Card = Config.Card.TryGet(kv.Key, out CardConfig c) ? c : null, Id = kv.Key, Count = kv.Value })
                .OrderBy(x => x.Card != null ? x.Card.EnergyCost : 99)
                .ThenBy(x => x.Card != null ? (int)x.Card.Color : 99)
                .ThenBy(x => x.Id)
                .ToList();

            for (int i = 0; i < orderedEntries.Count; i++)
            {
                var entry = orderedEntries[i];
                if (entry.Card == null)
                {
                    continue;
                }

                val.IssuesByCardId.TryGetValue(entry.Id, out List<DeckValidationIssue> cardIssues);
                AddCustomDeckRow(entry.Card, entry.Count, cardIssues);
            }

            if (deckListContent is RectTransform contentRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
            }
        }

        private void AddSectionHeader(string title, Color color)
        {
            TMP_Text lbl = PrepUiTheme.CreateText($"Section_{title}", deckListContent, title, 14f, color, TextAlignmentOptions.Left, FontStyles.Bold);
            lbl.rectTransform.sizeDelta = new Vector2(0f, 24f);
            LayoutElement le = lbl.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 24f;
            spawnedDeckRows.Add(lbl.gameObject);
        }

        private void AddLockedDeckRow(CardConfig card)
        {
            Color accent = card.Role == CardRoleCfg.Weakness ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright;
            Image row = PrepUiTheme.CreatePanel($"Locked_{card.Id}", deckListContent, new Color(0.11f, 0.13f, 0.18f, 0.90f), PrepUiTheme.GoldDim);
            LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 40f;

            string prefix = card.Role == CardRoleCfg.Weakness ? "☠" : "★";
            TMP_Text cost = PrepUiTheme.CreateText("Cost", row.transform, card.EnergyCost.ToString(), 16f, accent, TextAlignmentOptions.Center, FontStyles.Bold);
            cost.rectTransform.anchorMin = new Vector2(0f, 0f);
            cost.rectTransform.anchorMax = new Vector2(0f, 1f);
            cost.rectTransform.pivot = new Vector2(0f, 0.5f);
            cost.rectTransform.anchoredPosition = new Vector2(8f, 0f);
            cost.rectTransform.sizeDelta = new Vector2(28f, 0f);

            TMP_Text name = PrepUiTheme.CreateText("Name", row.transform, $"{prefix} {card.Name}", 16f, accent, TextAlignmentOptions.Left, FontStyles.Bold);
            name.rectTransform.anchorMin = new Vector2(0f, 0f);
            name.rectTransform.anchorMax = new Vector2(1f, 1f);
            name.rectTransform.offsetMin = new Vector2(44f, 0f);
            name.rectTransform.offsetMax = new Vector2(-84f, 0f);

            TMP_Text tag = PrepUiTheme.CreateText("Tag", row.transform, "锁定", 13f, PrepUiTheme.TextMuted, TextAlignmentOptions.Right);
            tag.rectTransform.anchorMin = new Vector2(1f, 0f);
            tag.rectTransform.anchorMax = new Vector2(1f, 1f);
            tag.rectTransform.pivot = new Vector2(1f, 0.5f);
            tag.rectTransform.anchoredPosition = new Vector2(-12f, 0f);
            tag.rectTransform.sizeDelta = new Vector2(64f, 0f);

            DeckRowInteractRelay relay = row.gameObject.AddComponent<DeckRowInteractRelay>();
            relay.Bind(
                card,
                isRemovable: false,
                deckScrollRect,
                deckPanelRect,
                () => OnCardHovered(card),
                HideTooltip,
                null,
                () => OpenInspectModalForCard(card),
                (c, pos) => ShowDragGhost(c, pos, "锁定"),
                OnDragGhostMoved,
                null);
            spawnedDeckRows.Add(row.gameObject);
        }

        private void AddCustomDeckRow(CardConfig card, int count, List<DeckValidationIssue> issues)
        {
            bool hasError = issues != null && issues.Count > 0;
            Color accent = PrepUiTheme.GetCardColorAccent(card.Color);
            Image row = PrepUiTheme.CreatePanel(
                $"DeckRow_{card.Id}",
                deckListContent,
                hasError ? PrepUiTheme.InkBgRowInvalid : PrepUiTheme.InkBgRow,
                hasError ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldDim);
            LayoutElement le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 44f;

            Image bar = PrepUiTheme.CreatePanel("ColorBar", row.transform, accent);
            bar.rectTransform.anchorMin = new Vector2(0f, 0f);
            bar.rectTransform.anchorMax = new Vector2(0f, 1f);
            bar.rectTransform.pivot = new Vector2(0f, 0.5f);
            bar.rectTransform.anchoredPosition = Vector2.zero;
            bar.rectTransform.sizeDelta = new Vector2(6f, 0f);
            bar.raycastTarget = false;

            TMP_Text cost = PrepUiTheme.CreateText("Cost", row.transform, card.EnergyCost.ToString(), 16f, PrepUiTheme.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
            cost.rectTransform.anchorMin = new Vector2(0f, 0f);
            cost.rectTransform.anchorMax = new Vector2(0f, 1f);
            cost.rectTransform.pivot = new Vector2(0f, 0.5f);
            cost.rectTransform.anchoredPosition = new Vector2(10f, 0f);
            cost.rectTransform.sizeDelta = new Vector2(28f, 0f);

            string xpStr = card.XpLevel > 0 ? $"  <color=#F5D67A>Lv{card.XpLevel}</color>" : string.Empty;
            string badge = hasError ? $"  <color=#F25C5C>[{issues[0].ShortBadge}]</color>" : string.Empty;
            TMP_Text name = PrepUiTheme.CreateText("Name", row.transform, $"{card.Name}{xpStr}{badge}", 16f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            name.rectTransform.anchorMin = new Vector2(0f, 0f);
            name.rectTransform.anchorMax = new Vector2(1f, 1f);
            name.rectTransform.offsetMin = new Vector2(44f, 0f);
            name.rectTransform.offsetMax = new Vector2(-62f, 0f);

            TMP_Text qty = PrepUiTheme.CreateText("Qty", row.transform, $"×{count}", 16f, count > 1 ? PrepUiTheme.GoldBright : PrepUiTheme.TextSecondary, TextAlignmentOptions.Right, FontStyles.Bold);
            qty.rectTransform.anchorMin = new Vector2(1f, 0f);
            qty.rectTransform.anchorMax = new Vector2(1f, 1f);
            qty.rectTransform.pivot = new Vector2(1f, 0.5f);
            qty.rectTransform.anchoredPosition = new Vector2(-14f, 0f);
            qty.rectTransform.sizeDelta = new Vector2(44f, 0f);

            int capturedId = card.Id;
            DeckRowInteractRelay relay = row.gameObject.AddComponent<DeckRowInteractRelay>();
            relay.Bind(
                card,
                isRemovable: true,
                deckScrollRect,
                deckPanelRect,
                () => OnCardHovered(card),
                HideTooltip,
                () => RemoveOneCard(capturedId, card.Name),
                () => OpenInspectModalForCard(card),
                (c, pos) => ShowDragGhost(c, pos, "移出"),
                OnDragGhostMoved,
                pos =>
                {
                    HideDragGhost();
                    if (!RectTransformUtility.RectangleContainsScreenPoint(deckPanelRect, pos))
                    {
                        RemoveOneCard(capturedId, card.Name);
                    }
                });
            spawnedDeckRows.Add(row.gameObject);
        }

        private void RemoveOneCard(int cardId, string cardName)
        {
            if (session != null && session.TryRemoveCard(cardId))
            {
                HideTooltip();
                ShowToast($"已移出《{cardName}》。");
                RefreshAll();
                onDeckChanged?.Invoke();
            }
        }

        private void OnBinderCardClicked(PrepCardTileView tile, CardConfig card)
        {
            if (session == null || card == null)
            {
                return;
            }

            bool ok = session.TryAddOrUpgradeCard(card.Id, out _, out string msg);
            ShowToast(msg, !ok);
            if (ok)
            {
                stickyVariantByGroup[LubanDeckbuilderService.GetEffectiveUpgradeGroup(card)] = tile.SelectedVariantIndex;
                RefreshAll();
                onDeckChanged?.Invoke();
            }
        }

        private void OnBinderCardDragStarted(PrepCardTileView tile, CardConfig card, Vector2 screenPos)
        {
            HideTooltip();
            ShowDragGhost(card, screenPos, "编入");
            if (deckPanelOutline != null)
            {
                deckPanelOutline.effectColor = PrepUiTheme.GoldBright;
            }
        }

        private void OnBinderCardDragEnded(PrepCardTileView tile, CardConfig card, Vector2 screenPos)
        {
            HideDragGhost();
            if (deckPanelOutline != null)
            {
                deckPanelOutline.effectColor = PrepUiTheme.GoldBorder;
            }

            if (RectTransformUtility.RectangleContainsScreenPoint(deckPanelRect, screenPos))
            {
                OnBinderCardClicked(tile, card);
            }
        }

        private void ShowDragGhost(CardConfig card, Vector2 screenPos, string badge)
        {
            if (dragGhostRoot == null || card == null)
            {
                return;
            }

            dragGhostAccent.color = PrepUiTheme.GetCardColorAccent(card.Color);
            dragGhostCostText.text = card.EnergyCost.ToString();
            dragGhostTitleText.text = card.Name;
            dragGhostBadgeText.text = badge;
            dragGhostRoot.SetActive(true);
            OnDragGhostMoved(screenPos);
        }

        private void OnDragGhostMoved(Vector2 screenPos)
        {
            if (dragGhostRoot == null || !dragGhostRoot.activeSelf || rootRect == null)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rootRect, screenPos, null, out Vector2 localPos))
            {
                dragGhostRect.anchoredPosition = localPos;
            }

            if (deckPanelOutline != null)
            {
                bool inside = RectTransformUtility.RectangleContainsScreenPoint(deckPanelRect, screenPos);
                deckPanelOutline.effectColor = inside ? PrepUiTheme.SuccessGreen : PrepUiTheme.GoldBright;
            }
        }

        private void HideDragGhost()
        {
            if (dragGhostRoot != null)
            {
                dragGhostRoot.SetActive(false);
            }

            if (deckPanelOutline != null)
            {
                deckPanelOutline.effectColor = PrepUiTheme.GoldBorder;
            }
        }

        private void OnBinderTileVariantChanged(PrepCardTileView tile, int variantIndex)
        {
            if (tile?.Family != null)
            {
                stickyVariantByGroup[tile.Family.UpgradeGroup] = variantIndex;
            }
        }

        private void OnStripInvalidClicked()
        {
            if (session == null)
            {
                return;
            }

            session.StripInvalidCards();
            ShowToast("已清理所有失效、重复或超预算卡牌。");
            RefreshAll();
            onDeckChanged?.Invoke();
        }

        private void ShowToast(string msg, bool isError = false)
        {
            if (toastText == null)
            {
                return;
            }

            toastText.text = msg ?? string.Empty;
            toastText.color = isError ? PrepUiTheme.ErrorRed : PrepUiTheme.GoldBright;
        }

        private void OnCardHovered(CardConfig card)
        {
            if (tooltipRoot == null || card == null || IsInspectModalOpen)
            {
                return;
            }

            tooltipAccent.color = PrepUiTheme.GetCardColorAccent(card.Color);
            tooltipTitleText.text = card.Name;
            string wpn = PrepUiTheme.GetWeaponReqShortName(card.WeaponReq);
            string wpnPart = string.IsNullOrEmpty(wpn) ? string.Empty : $" · {wpn}";
            tooltipMetaText.text = $"{PrepUiTheme.GetCardColorShortName(card.Color)} · 费{card.EnergyCost} · Lv{card.XpLevel} · {PrepUiTheme.GetCastModeShortName(card.CastMode)}{wpnPart}";
            tooltipDescText.text = card.Desc;
            tooltipRoot.SetActive(true);
        }

        private void HideTooltip()
        {
            if (tooltipRoot != null)
            {
                tooltipRoot.SetActive(false);
            }
        }

        private sealed class DeckRowInteractRelay : MonoBehaviour,
            IPointerEnterHandler,
            IPointerExitHandler,
            IPointerClickHandler,
            IBeginDragHandler,
            IDragHandler,
            IEndDragHandler,
            IScrollHandler
        {
            private CardConfig card;
            private bool isRemovable;
            private ScrollRect scrollRect;
            private Action onEnter;
            private Action onExit;
            private Action onLeftClick;
            private Action onRightClick;
            private Action<CardConfig, Vector2> onDragOutStart;
            private Action<Vector2> onDragOutMove;
            private Action<Vector2> onDragOutEnd;

            private bool isDraggingOut;
            private bool isScrollingVertical;

            public void Bind(
                CardConfig boundCard,
                bool isRemovable,
                ScrollRect parentScroll,
                RectTransform deckPanel,
                Action enterCallback,
                Action exitCallback,
                Action leftClickCallback,
                Action rightClickCallback,
                Action<CardConfig, Vector2> dragOutStart,
                Action<Vector2> dragOutMove,
                Action<Vector2> dragOutEnd)
            {
                card = boundCard;
                this.isRemovable = isRemovable;
                scrollRect = parentScroll;
                onEnter = enterCallback;
                onExit = exitCallback;
                onLeftClick = leftClickCallback;
                onRightClick = rightClickCallback;
                onDragOutStart = dragOutStart;
                onDragOutMove = dragOutMove;
                onDragOutEnd = dragOutEnd;
            }

            public void OnPointerEnter(PointerEventData eventData) => onEnter?.Invoke();
            public void OnPointerExit(PointerEventData eventData) => onExit?.Invoke();

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.dragging || isDraggingOut || isScrollingVertical)
                {
                    return;
                }

                if (eventData.button == PointerEventData.InputButton.Right)
                {
                    onRightClick?.Invoke();
                }
                else if (eventData.button == PointerEventData.InputButton.Left && isRemovable)
                {
                    onLeftClick?.Invoke();
                }
            }

            public void OnBeginDrag(PointerEventData eventData)
            {
                isDraggingOut = false;
                isScrollingVertical = false;

                if (isRemovable &&
                    eventData.button == PointerEventData.InputButton.Left &&
                    Mathf.Abs(eventData.delta.x) > Mathf.Abs(eventData.delta.y) * 1.25f)
                {
                    isDraggingOut = true;
                    onDragOutStart?.Invoke(card, eventData.position);
                    return;
                }

                isScrollingVertical = true;
                scrollRect?.OnBeginDrag(eventData);
            }

            public void OnDrag(PointerEventData eventData)
            {
                if (isDraggingOut)
                {
                    onDragOutMove?.Invoke(eventData.position);
                    return;
                }

                if (isScrollingVertical)
                {
                    scrollRect?.OnDrag(eventData);
                }
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                if (isDraggingOut)
                {
                    isDraggingOut = false;
                    onDragOutEnd?.Invoke(eventData.position);
                    return;
                }

                if (isScrollingVertical)
                {
                    isScrollingVertical = false;
                    scrollRect?.OnEndDrag(eventData);
                }
            }

            public void OnScroll(PointerEventData eventData)
            {
                scrollRect?.OnScroll(eventData);
            }
        }

        private sealed class BinderSwipeRelay : MonoBehaviour,
            IBeginDragHandler,
            IDragHandler,
            IEndDragHandler,
            IScrollHandler
        {
            private const float SwipeThresholdPx = 48f;
            private const float WheelCooldownSec = 0.12f;

            private Action<int> onPageStep;
            private Vector2 dragStart;
            private float lastWheelTime;

            public void Bind(Action<int> stepCallback)
            {
                onPageStep = stepCallback;
            }

            public void OnBeginDrag(PointerEventData eventData)
            {
                dragStart = eventData.position;
            }

            public void OnDrag(PointerEventData eventData)
            {
            }

            public void OnEndDrag(PointerEventData eventData)
            {
                float dx = eventData.position.x - dragStart.x;
                if (dx <= -SwipeThresholdPx)
                {
                    onPageStep?.Invoke(1);
                }
                else if (dx >= SwipeThresholdPx)
                {
                    onPageStep?.Invoke(-1);
                }
            }

            public void OnScroll(PointerEventData eventData)
            {
                float dy = eventData.scrollDelta.y;
                if (Mathf.Abs(dy) < 0.1f || Time.unscaledTime - lastWheelTime < WheelCooldownSec)
                {
                    return;
                }

                lastWheelTime = Time.unscaledTime;
                onPageStep?.Invoke(dy > 0f ? -1 : 1);
            }
        }

        private sealed class ModalBackdropCloser : MonoBehaviour, IPointerClickHandler
        {
            private Action onClose;
            public void Bind(Action closeCallback) => onClose = closeCallback;

            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.pointerCurrentRaycast.gameObject == gameObject)
                {
                    onClose?.Invoke();
                }
            }
        }
    }
}
