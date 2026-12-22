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
        InspectMap
    }

    /// <summary>
    /// Coordinates the 4 Prep Screen modes (MainMenu, RosterAndSwap, Deckbuilder, InspectMap)
    /// directly over the live HD-2D battlefield before transitioning into Turn 1 Player Phase.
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
        private Button startBattleButton;
        private TMP_Text startBattleAlertText;
        private TMP_Text mainToastText;

        private GameObject inspectBannerRoot;
        private PrepRosterPanelView rosterPanel;
        private PrepDeckbuilderPanelView deckbuilderPanel;

        private PrepMode currentMode = PrepMode.Hidden;
        private GridCoord? selectedSwapSource;
        private bool isDangerZoneVisible;
        private bool isSubscribed;
        private bool isBuilt;

        public PrepMode CurrentMode => currentMode;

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

            // Button 1: Roster & Swap
            Button rosterBtn = CreateMenuEntryButton(menuPanel.transform, "RosterBtn", "◆ 出战编队 & 换位", -102f, out rosterSummaryText, out _);
            rosterBtn.onClick.AddListener(() => SetMode(PrepMode.RosterAndSwap));

            // Button 2: Deckbuilder
            Button deckBtn = CreateMenuEntryButton(menuPanel.transform, "DeckBtn", "◆ 牌组构筑 & XP", -214f, out deckSummaryText, out deckAlertBadge);
            deckBtn.onClick.AddListener(() => SetMode(PrepMode.Deckbuilder));

            // Button 3: Inspect Map
            Button inspectBtn = CreateMenuEntryButton(menuPanel.transform, "InspectBtn", "◆ 巡视战场", -326f, out TMP_Text inspectSub, out _);
            inspectSub.text = "查看地形 / 敌军射程 / 单位详情";
            inspectBtn.onClick.AddListener(() => SetMode(PrepMode.InspectMap));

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
        }

        private static Button CreateMenuEntryButton(
            Transform parent,
            string name,
            string title,
            float topOffsetY,
            out TMP_Text subText,
            out TMP_Text alertBadge)
        {
            Button btn = PrepUiTheme.CreateButton(name, parent, null, 20f, PrepUiTheme.InkBgRow, PrepUiTheme.TextPrimary, PrepUiTheme.GoldDim);
            var rect = (RectTransform)btn.transform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, topOffsetY);
            rect.sizeDelta = new Vector2(-40f, 92f);

            TMP_Text titleTmp = PrepUiTheme.CreateText("Title", btn.transform, title, 21f, PrepUiTheme.TextPrimary, TextAlignmentOptions.Left, FontStyles.Bold);
            titleTmp.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            titleTmp.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            titleTmp.rectTransform.offsetMin = new Vector2(18f, 4f);
            titleTmp.rectTransform.offsetMax = new Vector2(-48f, 32f);

            subText = PrepUiTheme.CreateText("Sub", btn.transform, "", 14f, PrepUiTheme.TextSecondary, TextAlignmentOptions.Left);
            subText.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            subText.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            subText.rectTransform.offsetMin = new Vector2(22f, -30f);
            subText.rectTransform.offsetMax = new Vector2(-18f, 2f);

            alertBadge = PrepUiTheme.CreateText("Alert", btn.transform, "[!]", 18f, PrepUiTheme.ErrorRed, TextAlignmentOptions.Right, FontStyles.Bold);
            alertBadge.rectTransform.anchorMin = new Vector2(1f, 1f);
            alertBadge.rectTransform.anchorMax = new Vector2(1f, 1f);
            alertBadge.rectTransform.pivot = new Vector2(1f, 1f);
            alertBadge.rectTransform.anchoredPosition = new Vector2(-14f, -14f);
            alertBadge.rectTransform.sizeDelta = new Vector2(36f, 26f);
            alertBadge.gameObject.SetActive(false);

            return btn;
        }

        public void SetMode(PrepMode mode)
        {
            currentMode = mode;
            selectedSwapSource = null;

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

            bool allowMapInput = mode == PrepMode.RosterAndSwap || mode == PrepMode.InspectMap;
            inputRouter?.SetWorldInputEnabled(allowMapInput);
            gridCursorController?.SetNavigationEnabled(allowMapInput);
            cameraController?.SetInputEnabled(mode != PrepMode.Deckbuilder);

            if (mode == PrepMode.MainMenu)
            {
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
            else if (mode == PrepMode.Deckbuilder)
            {
                gridMapView?.ClearCardHighlights();
            }

            RefreshSummaries();
        }

        public void ExitPrep()
        {
            Unsubscribe();
            SetMode(PrepMode.Hidden);
            if (prepCanvas != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(prepCanvas.gameObject);
                }
                else
                {
                    DestroyImmediate(prepCanvas.gameObject);
                }
            }
        }

        private void RefreshSummaries()
        {
            if (session == null)
            {
                return;
            }

            StageConfig stage = session.Stage;
            Config.Difficulty.TryGet(stage.DifficultyId, out DifficultyConfig diff);
            string objText = stage.ObjectiveType == StageObjectiveTypeCfg.DefeatBoss ? "击破敌军首领" : "全灭敌军";
            string rewindText = diff != null ? diff.RewindLimit.ToString() : "-";

            topStripTitleText.text = stage.Name;
            topStripMetaText.text = $"目标：{objText}   |   回溯次数：{rewindText}   |   战役XP上限：{session.CampaignXpCap}";

            Config.Character.TryGet(session.CommanderId, out CharacterConfig cmdCh);
            rosterSummaryText.text = $"{session.DeployedCount}/{session.MaxDeployLimit} 人 · 主帅：{(cmdCh != null ? cmdCh.Name : "-")}";

            LubanDeckValidationResult val = session.CurrentValidation;
            deckSummaryText.text = $"自选 {val.CurrentCustomCount}/{val.RequiredCustomCount} · XP {val.UsedXp}/{val.CampaignXpCap}";
            deckSummaryText.color = val.IsValid ? PrepUiTheme.SuccessGreen : PrepUiTheme.ErrorRed;
            deckAlertBadge.gameObject.SetActive(!val.IsValid);
            startBattleAlertText.gameObject.SetActive(!val.IsValid);

            if (val.IsValid)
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
                if (unitDetailView != null && unitDetailView.IsVisible)
                {
                    return;
                }

                RefreshHoverPanels(grid);
            }
        }

        private void OnSubmitRequested()
        {
            if (currentMode != PrepMode.RosterAndSwap)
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

            if (currentMode == PrepMode.RosterAndSwap ||
                currentMode == PrepMode.Deckbuilder ||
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
            terrainInfoView?.Show(terrain, hasUnit, unitRect, overlay, auras);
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
