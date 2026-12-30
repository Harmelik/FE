using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class BattleBootstrap : MonoBehaviour
    {
        [SerializeField] private BattleEncounterConfig encounterConfig;
        [Header("Stage F Commander Test Preset")]
        [SerializeField] private BattleCommanderPreset commanderPreset = BattleCommanderPreset.DefaultEncounterDeck;
        [Header("Luban Table-Driven Stage")]
        [SerializeField] private bool useLubanStage = false;
        [SerializeField] private int lubanStageId = 1;
        [SerializeField] private BattleMapConfig lubanMapConfigOverride;
        [SerializeField] private bool openTitleScreenOnStart = true;
        [SerializeField] private bool openPrepScreenOnStart = true;
        [SerializeField] private bool loadAutoSaveOnStart = false;
        [SerializeField] private GridMapView gridMap;
        [SerializeField, Min(0.1f)] private float cellSize = 1f;
        [SerializeField] private GridPointerController gridPointerController;
        [SerializeField] private BattleUnitsViewController battleUnitsViewController;
        [SerializeField] private BattlePathView battlePathView;
        [SerializeField] private BattleActionMenuView battleActionMenuView;
        [SerializeField] private BattleForecastView battleForecastView;
        [SerializeField] private int battleRandomSeed = 1;
        [SerializeField] private BattleCombatPresentationController battleCombatPresentationController;
        [SerializeField] private UnitInfoView unitInfoView;
        [SerializeField] private BattleOutcomeView battleOutcomePrefab;
        [SerializeField] private BattleHistoryPanelController battleHistoryPanelController;
        [SerializeField] private ThreatArrowView threatArrowPrefab;
        [SerializeField] private BattleObjectiveHudView objectiveHudPrefab;
        [SerializeField] private BattleCardHudView cardHudPrefab;
        [SerializeField] private BattleUnitHudOverlayController unitHudOverlayPrefab;
        [SerializeField] private BattleInputRouter battleInputRouter;
        [SerializeField] private GridCursorController gridCursorController;
        [SerializeField] private BattleCameraController battleCameraController;


        private BattleSelectionController battleSelectionController;
        private BattleTurnPresentationController battleTurnPresentationController;
        private BattleEnemyPhaseController battleEnemyPhaseController;
        private EnemyAiDebugView enemyAiDebugView;
        private BattleMenuController battleMenuController;
        private ThreatArrowPresenter threatArrowPresenter;
        private BattleOutcomeView battleOutcomeView;
        private BattleSceneFlowController battleSceneFlowController;
        private BattleCardHudView battleCardHudView;
        private BattleCardInteractionController battleCardInteractionController;
        private BattleUnitHudOverlayController unitHudOverlay;
        private BattleTerrainOcclusionController terrainOcclusionController;
        private TerrainInfoView terrainInfoView;
        private BattleInventoryView battleInventoryView;
        private BattleAttackWeaponSelectView attackWeaponSelectView;
        private BattleUnitDetailView unitDetailView;
        private HD2DAtmosphereController hd2dAtmosphereController;
        private PrepScreenController prepScreenController;
        private PrepSessionState prepSessionState;
        private CampaignProgressState activeCampaign;
        private TitleScreenPanelView titleScreen;
        private CampaignEndingPanelView endingScreen;
        private BattleMapConfig activeLubanMapConfig;
        private BattleObjectiveHudView activeObjectiveHud;
        private BattleLevelUpToastView levelUpToastView;
        private BattleSettlementPanelView settlementPanelView;
        private BattleTradeView tradeView;
        private BattlePixelVfxPlayer pixelVfxPlayer;
        private BattleAudioPlayer audioPlayer;
        private BattleClashHudView clashHudView;
        private BattleCritCutInView critCutInView;
        private BattleContext activeBattleContext;
        private BattleCommandProcessor activeCommandProcessor;
        public BattleRewindCoordinator RewindCoordinator { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private EnemyAiDifficultyRules stageAiRules;

        private void OnEnable() => BattleAiDebugOptions.Changed += ApplyAiDebugOptions;
        private void OnDisable() => BattleAiDebugOptions.Changed -= ApplyAiDebugOptions;

        private void Update()
        {
            if (activeBattleContext == null || (battleEvents != null && battleEvents.BlocksInput)) return;
            if (Input.GetKeyDown(KeyCode.F8))
            {
                BattleAiDebugOptions.ToggleInfo();
                NotifyAiDebugChange();
            }
            if (Input.GetKeyDown(KeyCode.F9))
            {
                BattleAiDebugOptions.CycleDifficulty();
                NotifyAiDebugChange();
            }
        }

        private void NotifyAiDebugChange()
        {
            string infoState = BattleAiDebugOptions.ShowEnemyAiDebugInfo ? "开" : "关";
            string effective = activeBattleContext != null
                ? activeBattleContext.EnemyAiRules.DifficultyId switch { 1 => "普通", 2 => "困难", 3 => "疯狂", _ => "默认" }
                : BattleAiDebugOptions.DifficultyLabel;
            string msg = $"[AI调试] F8 信息显示：{infoState}  ｜  F9 难度：{BattleAiDebugOptions.DifficultyLabel}（当前生效：{effective}）";
            battleEvents?.ReportDebugImmediate(msg);
            Debug.Log(msg);
        }

        private void ApplyAiDebugOptions()
        {
            if (activeBattleContext != null && stageAiRules != null)
            {
                int id = BattleAiDebugOptions.DifficultyOverrideId;
                if (id == 0)
                    activeBattleContext.SetEnemyAiRules(stageAiRules);
                else if (activeBattleContext.EnemyAiRules.DifficultyId != id)
                {
                    BattleConfigLoader.EnsureLoaded();
                    activeBattleContext.SetEnemyAiRules(LubanBattleFactory.CreateEnemyAiRules(id));
                }
            }
            if (!BattleAiDebugOptions.ShowEnemyAiDebugInfo) enemyAiDebugView?.ClearPlan();
            if (unitInfoView != null && unitInfoView.RefreshAiDebug() &&
                terrainInfoView != null && terrainInfoView.IsVisible)
            {
                terrainInfoView.UpdatePosition(true, unitInfoView.PanelRect);
            }
        }

        private void SyncAiDifficultyAfterRewind(BattleContext context)
        {
            int selected = BattleAiDebugOptions.DifficultyOverrideId;
            int actual = context.EnemyAiRules.DifficultyId;
            if (actual != (selected == 0 ? stageAiRules.DifficultyId : selected))
                BattleAiDebugOptions.DifficultyOverrideId = actual == stageAiRules.DifficultyId ? 0 : actual;
        }
#endif

        public void Start()
        {
            if (openTitleScreenOnStart) useLubanStage = true;
            BattleSetUpFactory factory = new BattleSetUpFactory();
            if (openTitleScreenOnStart || (useLubanStage && openPrepScreenOnStart))
            {
                activeLubanMapConfig = lubanMapConfigOverride != null
                    ? lubanMapConfigOverride
                    : (encounterConfig != null ? encounterConfig.MapConfig : null);
                BattleConfigLoader.EnsureLoaded();
                if (openTitleScreenOnStart)
                {
                    OpenTitleScreen();
                    return;
                }
                if (loadAutoSaveOnStart &&
                    CampaignSaveStore.TryLoadSlot(CampaignSaveStore.AutoSaveSlot, out CampaignProgressState loaded, out _))
                {
                    activeCampaign = loaded;
                    lubanStageId = loaded.CurrentStageId;
                }
                else
                {
                    activeCampaign = CampaignProgressState.CreateNewCampaign(lubanStageId);
                }

                if (!StartPrepScreen(activeLubanMapConfig, activeCampaign))
                {
                    OpenTitleScreen();
                    titleScreen.ShowError("整备预览失败，请选择其他存档。");
                }
                return;
            }

            BattleContext context;
            if (useLubanStage)
            {
                BattleMapConfig mapCfg = lubanMapConfigOverride != null
                    ? lubanMapConfigOverride
                    : (encounterConfig != null ? encounterConfig.MapConfig : null);
                activeLubanMapConfig = mapCfg;
                context = factory.CreateContextFromLubanStage(
                    lubanStageId,
                    mapCfg,
                    battleRandomSeed);
            }
            else
            {
                context = factory.CreateContext(
                    encounterConfig,
                    battleRandomSeed,
                    commanderPreset);
            }

            StartLiveBattle(context, reuseExistingMapAndCamera: false);
        }

        private BattleDialogueOverlayView battleEvents;
        private BattleMapMarkerView markers;
        private int observedRewinds;

        private void RefreshMapEvents(BattleContext battle)
        {
            if (activeCommandProcessor.RewindCount != observedRewinds)
            {
                observedRewinds = activeCommandProcessor.RewindCount;
                battleEvents.ResetAfterRewind();
                // The rewind coordinator rebuilds the final roster, tiles and markers together.
                return;
            }
            battleUnitsViewController.SyncRoster(battle);
            markers.Refresh(battle);
            battleEvents.Sync(battle);
            if (terrainInfoView != null && terrainInfoView.IsVisible)
                battleSelectionController.RefreshHoveredUnitInfo(gridCursorController?.CurrentGrid);
        }

        private void ReleaseMapEvents()
        {
            if (activeCommandProcessor != null) activeCommandProcessor.StateChanged -= RefreshMapEvents;
            if (battleEvents != null)
            {
                battleEvents.gameObject.SetActive(false);
                Destroy(battleEvents.gameObject);
            }
            if (markers != null)
            {
                markers.gameObject.SetActive(false);
                Destroy(markers.gameObject);
            }
            battleEvents = null;
            markers = null;
            if (battleInputRouter != null) battleInputRouter.Events = null;
        }

        private void TeardownPreviousLiveBattle(bool enteringPrep)
        {
            ReleaseMapEvents();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (activeCommandProcessor != null)
                activeCommandProcessor.StateChanged -= SyncAiDifficultyAfterRewind;
            stageAiRules = null;
#endif
            if (activeObjectiveHud != null && battleSelectionController != null)
                battleSelectionController.GlobalDangerZoneChanged -= activeObjectiveHud.SetDangerZoneActive;
            activeObjectiveHud?.Unbind();
            levelUpToastView?.Bind(null);
            battleCardInteractionController?.Dispose();
            battleCardInteractionController = null;
            battleSelectionController?.Dispose();
            battleSelectionController = null;
            battleSceneFlowController?.EndSession();
            battleEnemyPhaseController?.EndSession();
            battleTurnPresentationController?.EndSession();
            terrainOcclusionController?.Init(null, null, null, null);
            enemyAiDebugView?.ClearPlan();
            threatArrowPresenter?.Dispose();
            threatArrowPresenter = null;
            activeBattleContext = null;
            activeCommandProcessor = null;
            RewindCoordinator = null;
            battleCombatPresentationController?.ResetPresentationState();
            battleCameraController?.ForceExitCombatFocus();

            if (enteringPrep)
            {
                battleHistoryPanelController?.ForceCloseForPrep();
                battleMenuController?.ForceHideForPrep();
            }
        }

        private static T CreateCampaignOverlay<T>() where T : CampaignOverlay
        {
            var canvas = PrepUiTheme.CreateOverlayCanvas(typeof(T).Name, 2000);
            canvas.GetComponent<CanvasScaler>().screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas.gameObject.AddComponent<T>();
        }

        private void LeaveBattleOrPrep()
        {
            prepScreenController?.EndSession();
            TeardownPreviousLiveBattle(enteringPrep: true);
            settlementPanelView?.Hide();
            levelUpToastView?.HideImmediate();
            battleOutcomeView?.Hide();
            unitInfoView?.Hide();
            terrainInfoView?.Hide();
            unitDetailView?.Hide();
            battleActionMenuView?.Hide();
            battleForecastView?.Hide();
            battleInventoryView?.Hide();
            attackWeaponSelectView?.Hide();
            tradeView?.HideImmediate();
            if (activeObjectiveHud != null) activeObjectiveHud.gameObject.SetActive(false);
            if (battleCardHudView != null) battleCardHudView.gameObject.SetActive(false);
            battleCameraController?.ClearTrackedTarget();
            gridCursorController?.ClearCursor();
            prepSessionState = null;
        }

        private void SuspendMap()
        {
            unitHudOverlay?.ClearAll();
            gridCursorController.SetNavigationEnabled(false);
            gridCursorController.ClearCursor();
            battleCameraController.SetInputEnabled(false);
            battleInputRouter.SetWorldInputEnabled(false);
            battleInputRouter.enabled = false;
        }

        private void OpenTitleScreen()
        {
            BattleConfigLoader.EnsureLoaded();
            HideEnding();
            LeaveBattleOrPrep();
            activeCampaign = null;
            // A fresh preview keeps the map lit without any live command or turn handlers.
            var preview = new BattleSetUpFactory().CreateContextFromLubanStage(1, activeLubanMapConfig, battleRandomSeed);
            EnsureCoreSceneControllers(preview, out _);
            SuspendMap();
            if (titleScreen == null) titleScreen = CreateCampaignOverlay<TitleScreenPanelView>();
            titleScreen.Show(StartNewCampaignFromTitle, ContinueOrLoadCampaignFromTitle);
        }

        private void StartNewCampaignFromTitle(int difficultyId)
        {
            var campaign = CampaignProgressState.CreateNewCampaign(1, difficultyId);
            if (!StartPrepScreen(activeLubanMapConfig, campaign)) return;
            bool saved = CampaignSaveStore.SaveSlot(CampaignSaveStore.AutoSaveSlot, campaign);
            prepScreenController.ShowMainToast(saved ? "已开启第 1 章新战役。" : "自动存档失败，请手动存档。");
        }

        private void ContinueOrLoadCampaignFromTitle(CampaignProgressState loaded, string toast)
        {
            if (StartPrepScreen(activeLubanMapConfig, loaded)) prepScreenController.ShowMainToast(toast);
        }

        private void ShowCampaignEnding()
        {
            if (prepSessionState != null && activeBattleContext == null)
                activeCampaign.CapturePrepState(prepSessionState);
            ShowCampaignEnding(string.Empty);
        }

        private void ShowCampaignEnding(string notice)
        {
            LeaveBattleOrPrep();
            SuspendMap();
            endingScreen = CreateCampaignOverlay<CampaignEndingPanelView>();
            endingScreen.Show(activeCampaign, OpenTitleScreen, ResumeFreePrep, notice);
        }

        private void HideEnding()
        {
            if (endingScreen == null) return;
            endingScreen.gameObject.SetActive(false);
            Destroy(endingScreen.gameObject);
            endingScreen = null;
        }

        private void ResumeFreePrep()
        {
            StartPrepScreen(activeLubanMapConfig);
        }

        private bool StartPrepScreen(BattleMapConfig mapConfig, CampaignProgressState replacement = null)
        {
            // Validate the entire candidate before dismissing the page that initiated the load.
            CampaignProgressState candidate = replacement ?? activeCampaign;
            PrepSessionState session;
            BattleContext previewContext;
            try
            {
                BattleConfigLoader.EnsureLoaded();
                candidate ??= CampaignProgressState.CreateNewCampaign(lubanStageId);
                if (!FE.Core.Config.Config.Stage.TryGet(candidate.CurrentStageId, out var chapter))
                    throw new System.InvalidOperationException($"Missing chapter {candidate.CurrentStageId}.");
                session = new PrepSessionState(chapter, candidate.PresetStore, candidate.CampaignXpCap,
                    candidate.RosterState, preferredCommanderId: candidate.SelectedCommanderId,
                    savedDeployedPositions: candidate.SavedDeploymentStageId == chapter.Id
                        ? candidate.SavedDeployedPositions : null);
                previewContext = session.BuildPreviewBattleContext(
                    BattleSetUpFactory.CreateMapForStage(chapter, mapConfig), battleRandomSeed);
            }
            catch (System.Exception ex)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(ex, this);
#else
                _ = ex;
#endif
                const string message = "整备预览失败，请检查存档或章节配置。";
                if (titleScreen != null && titleScreen.isActiveAndEnabled) titleScreen.ShowError(message);
                else if (endingScreen != null) endingScreen.ShowError(message);
                else if (settlementPanelView != null && settlementPanelView.IsVisible) settlementPanelView.ShowError(message);
                else prepScreenController?.ShowMainToast(message, true);
                return false;
            }

            if (replacement != null)
            {
                prepScreenController?.EndSession();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                BattleAiDebugOptions.DifficultyOverrideId = 0;
#endif
            }
            TeardownPreviousLiveBattle(enteringPrep: true);
            activeCampaign = candidate;
            prepSessionState = session;
            var stage = session.Stage;
            lubanStageId = stage.Id;
            if (titleScreen != null) titleScreen.gameObject.SetActive(false);
            HideEnding();

            EnsureCoreSceneControllers(previewContext, out GridGeometry gg);
            battleInputRouter.enabled = true;
            markers = BattleMapMarkerView.Create(previewContext, gridMap, cellSize);
            EnsureUnitInfoView();
            EnsureTerrainInfoView();
            EnsureUnitDetailView();
            unitInfoView?.Hide();
            terrainInfoView?.Hide();
            if (battleCardHudView != null) battleCardHudView.gameObject.SetActive(false);
            if (activeObjectiveHud != null) activeObjectiveHud.gameObject.SetActive(false);
            battleOutcomeView?.Hide();
            settlementPanelView?.Hide();
            levelUpToastView?.HideImmediate();
            battleCombatPresentationController?.ResetPresentationState();
            battleCardInteractionController?.CancelInlineMulligan();
            battleSelectionController?.SetMulliganInspectMode(false);
            tradeView?.HideImmediate();

            if (prepScreenController == null)
            {
                prepScreenController = GetComponent<PrepScreenController>();
                if (prepScreenController == null)
                {
                    prepScreenController = gameObject.AddComponent<PrepScreenController>();
                }
            }

            Dictionary<string, Sprite> cardIcons = BuildCardIconLookup();
            prepScreenController.BindSaveLoadCallbacks(
                () =>
                {
                    if (activeCampaign != null && prepSessionState != null)
                    {
                        activeCampaign.CapturePrepState(prepSessionState);
                    }
                    return activeCampaign;
                },
                OnCampaignLoadedFromPrep,
                OnNewCampaignFromPrep, activeCampaign.Gold, OpenTitleScreen,
                activeCampaign.IsCampaignCleared ? (System.Action)ShowCampaignEnding : null);
            prepScreenController.Init(
                prepSessionState,
                previewContext,
                gridMap,
                gridCursorController,
                battleInputRouter,
                battleCameraController,
                unitInfoView,
                terrainInfoView,
                unitDetailView,
                code => cardIcons.TryGetValue(code, out Sprite icon) ? icon : null,
                () =>
                {
                    BattleContext nextPreview = prepSessionState.BuildPreviewBattleContext(
                        BattleSetUpFactory.CreateMapForStage(stage, mapConfig),
                        battleRandomSeed);
                    battleUnitsViewController.Init(nextPreview, gg, gridMap, unitHudOverlay);
                    return nextPreview;
                },
                OnPrepStartBattleConfirmed);
            return true;
        }

        private void OnCampaignLoadedFromPrep(CampaignProgressState loaded, string message)
        {
            if (loaded != null && StartPrepScreen(activeLubanMapConfig, loaded))
                prepScreenController.ShowMainToast(message);
        }

        private void OnNewCampaignFromPrep() =>
            OnCampaignLoadedFromPrep(CampaignProgressState.CreateNewCampaign(1), "已开启第 1 章新战役。");

        private void OnPrepStartBattleConfirmed() => StartPreparedBattle(fromPrep: true);

        private void StartPreparedBattle(bool fromPrep)
        {
            if (prepSessionState == null)
            {
                return;
            }

            activeCampaign?.CapturePrepState(prepSessionState);
            BattleContext finalContext = prepSessionState.BuildFinalBattleContext(
                BattleSetUpFactory.CreateMapForStage(prepSessionState.Stage, activeLubanMapConfig),
                battleRandomSeed,
                enableOpeningMulligan: true);
            if (fromPrep) prepScreenController?.ExitPrep();
            StartLiveBattle(finalContext, reuseExistingMapAndCamera: fromPrep);
        }

        private void EnsureCoreSceneControllers(BattleContext context, out GridGeometry gg)
        {
            battleInputRouter = GetComponent<BattleInputRouter>();
            if (battleInputRouter == null)
            {
                battleInputRouter = gameObject.AddComponent<BattleInputRouter>();
            }

            gridCursorController = GetComponent<GridCursorController>();
            if (gridCursorController == null)
            {
                gridCursorController = gameObject.AddComponent<GridCursorController>();
            }

            gg = new GridGeometry(gridMap.transform.position, cellSize);
            gridMap.CreateTiles(context.Map, gg);
            gridCursorController.Init(context.Map, gridMap, battleInputRouter);
            gridPointerController.Init(gg, context.Map, gridCursorController, battleInputRouter);

            if (battleCameraController == null)
            {
                Camera mainCamera = Camera.main;
                battleCameraController = mainCamera.GetComponent<BattleCameraController>();
                if (battleCameraController == null)
                {
                    battleCameraController = mainCamera.gameObject.AddComponent<BattleCameraController>();
                }
            }

            battleCameraController.Init(
                Camera.main,
                gg,
                context,
                gridMap,
                gridCursorController,
                battleInputRouter);
            gridCursorController.BindCameraYawProvider(() => battleCameraController.CurrentYaw);
            EnsureHD2DAtmosphere(battleCameraController, gridMap);
            battlePathView.Init(gg, gridMap);
            EnsureUnitHudOverlay();
            unitHudOverlay?.Init(Camera.main);
            battleUnitsViewController.Init(context, gg, gridMap, unitHudOverlay);
            InitializeGridCursor(context);
        }

        private void StartLiveBattle(BattleContext context, bool reuseExistingMapAndCamera)
        {
            TeardownPreviousLiveBattle(enteringPrep: false);
            int maxRewinds = -1;
            if (useLubanStage &&
                FE.Core.Config.Config.IsLoaded &&
                FE.Core.Config.Config.Difficulty.TryGet(activeCampaign?.DifficultyId ?? prepSessionState?.DifficultyId ??
                    context.EnemyAiRules.DifficultyId, out FE.Core.Config.DifficultyConfig diffCfg))
            {
                maxRewinds = diffCfg.RewindLimit;
                if (context.EnemyAiRules.DifficultyId != diffCfg.Id)
                    context.SetEnemyAiRules(LubanBattleFactory.CreateEnemyAiRules(diffCfg.Id));
            }

            battleSelectionController = new BattleSelectionController();
            BattleCommandProcessor commandProcessor = new BattleCommandProcessor(context, maxRewinds);
            activeBattleContext = context;
            activeCommandProcessor = commandProcessor;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            stageAiRules = context.EnemyAiRules;
            commandProcessor.StateChanged += SyncAiDifficultyAfterRewind;
            ApplyAiDebugOptions();
#endif
            if (battleCardHudView != null) battleCardHudView.gameObject.SetActive(true);
            EnsureLevelUpToastView();
            EnsureSettlementPanelView();
            settlementPanelView?.Hide();

            GridGeometry gg;
            if (reuseExistingMapAndCamera)
            {
                gg = new GridGeometry(gridMap.transform.position, cellSize);
                battleUnitsViewController.Init(context, gg, gridMap, unitHudOverlay);
                InitializeGridCursor(context);
            }
            else
            {
                EnsureCoreSceneControllers(context, out gg);
            }
            gridCursorController.SetNavigationEnabled(true);
            battleInputRouter.SetWorldInputEnabled(true);
            battleCameraController.SetInputEnabled(true);

            terrainOcclusionController = GetComponent<BattleTerrainOcclusionController>();
            if (terrainOcclusionController == null)
            {
                terrainOcclusionController = gameObject.AddComponent<BattleTerrainOcclusionController>();
            }

            terrainOcclusionController.Init(
                Camera.main,
                context,
                gridMap,
                gridCursorController);
            threatArrowPresenter = threatArrowPrefab != null
                ? new ThreatArrowPresenter(
                    threatArrowPrefab,
                    gridMap,
                    battleUnitsViewController,
                    Camera.main)
                : null;
            EnsureUnitInfoView();
            EnsureTerrainInfoView();
            EnsureInventoryView();
            EnsureTradeView();
            EnsureAttackWeaponSelectView();
            EnsureUnitDetailView();
            levelUpToastView?.Bind(commandProcessor, context, battleInputRouter, RefreshUnitInfoAfterLevelUp);

            battleEvents = BattleDialogueOverlayView.Create(context, battleSelectionController, battleCombatPresentationController, levelUpToastView);
            markers = BattleMapMarkerView.Create(context, gridMap, cellSize);
            observedRewinds = 0;
            commandProcessor.StateChanged += RefreshMapEvents;
            battleInputRouter.Events = battleEvents;
            battleSelectionController.Events = battleEvents;
            // Reset the event queue before the HUD reports a rewind-related objective change.
            BattleObjectiveHudView objectiveHudView = BindObjectiveHud(context, commandProcessor);
            if (objectiveHudView != null)
            {
                objectiveHudView.Events = battleEvents;
                objectiveHudView.gameObject.SetActive(true);
            }
            battleSelectionController.Init(gridMap, context,
                battleInputRouter,
                gridCursorController,
                battleCameraController,
                battlePathView, battleUnitsViewController, battleActionMenuView,
                commandProcessor, battleForecastView,
                battleCombatPresentationController,
                unitInfoView,
                threatArrowPresenter);
            battleSelectionController.BindTerrainInfoView(terrainInfoView);
            battleSelectionController.BindInventoryView(battleInventoryView);
            battleSelectionController.BindTradeView(tradeView);
            battleSelectionController.BindAttackWeaponSelectView(attackWeaponSelectView);
            battleSelectionController.BindUnitDetailView(unitDetailView);
            if (objectiveHudView != null)
            {
                objectiveHudView.BindDangerZoneToggle(
                    battleSelectionController.ToggleGlobalDangerZone,
                    battleSelectionController.IsGlobalDangerZoneVisible);
                battleSelectionController.GlobalDangerZoneChanged +=
                    objectiveHudView.SetDangerZoneActive;
            }
            battleCardInteractionController =
                new BattleCardInteractionController();
            battleEvents.HandRewardRecovered = battleCardInteractionController.RefreshRecoveredCards;
            RewindCoordinator = new BattleRewindCoordinator(
                context,
                commandProcessor,
                gridMap,
                battleUnitsViewController,
                battleSelectionController,
                battleCardInteractionController);
            RewindCoordinator.Markers = markers;
            RewindCoordinator.Events = battleEvents;
            RewindCoordinator.Objectives = objectiveHudView;
            enemyAiDebugView = GetComponent<EnemyAiDebugView>();
            if (enemyAiDebugView == null)
            {
                enemyAiDebugView =
                    gameObject.AddComponent<EnemyAiDebugView>();
            }

            battleEnemyPhaseController =
                GetComponent<BattleEnemyPhaseController>();
            if (battleEnemyPhaseController == null)
            {
                battleEnemyPhaseController =
                    gameObject.AddComponent<BattleEnemyPhaseController>();
            }

            battleEnemyPhaseController.Events = battleEvents;
            battleEnemyPhaseController.Init(
                context,
                commandProcessor,
                gridMap,
                gg,
                battleUnitsViewController,
                battleCombatPresentationController,
                enemyAiDebugView,
                new EnemyPhaseCoordinator());
            battleEnemyPhaseController.BindCameraController(battleCameraController);

            battleTurnPresentationController =
                GetComponent<BattleTurnPresentationController>();

            if (battleTurnPresentationController == null)
            {
                battleTurnPresentationController =
                    gameObject.AddComponent<BattleTurnPresentationController>();
            }

            battleTurnPresentationController.Init(
                context,
                commandProcessor,
                battleSelectionController,
                battleEnemyPhaseController,
                battleInputRouter,
                battleUnitsViewController,
                gridMap);
            battleTurnPresentationController.BindCameraController(battleCameraController);
            RewindCoordinator.BindTurnController(
                battleTurnPresentationController);
            RewindCoordinator.BindCameraController(
                battleCameraController);

            EnsureCardHudView();
            Dictionary<string, Sprite> cardIcons = BuildCardIconLookup();
            battleCardInteractionController.Init(
                context,
                commandProcessor,
                battleCardHudView,
                gridMap,
                gridPointerController,
                battleUnitsViewController,
                battleCombatPresentationController,
                battleSelectionController,
                battleTurnPresentationController,
                battleInputRouter,
                cardId => cardIcons.TryGetValue(cardId, out Sprite icon) ? icon : null);
            battleSelectionController.BindCardInteractionController(
                battleCardInteractionController);
            battleTurnPresentationController.BindPresentationHooks(
                battleCombatPresentationController,
                battleCardInteractionController);
            EnsureCombatPresentationSystems();
            battleCombatPresentationController.BindPresentationSystems(
                battleCameraController,
                pixelVfxPlayer,
                audioPlayer,
                clashHudView,
                critCutInView,
                levelUpToastView);
            battleHistoryPanelController ??=
                FindObjectOfType<BattleHistoryPanelController>();
            battleHistoryPanelController?.Init(
                context,
                RewindCoordinator,
                battleInputRouter,
                battleSelectionController,
                battleTurnPresentationController,
                settlementPanelView);

            EnsureBattleMenu();
            bool campaignBattle = useLubanStage && prepSessionState != null && activeCampaign != null;
            if (!campaignBattle) EnsureBattleOutcomeView();
            battleSceneFlowController =
                GetComponent<BattleSceneFlowController>();
            if (battleSceneFlowController == null)
            {
                battleSceneFlowController =
                    gameObject.AddComponent<
                        BattleSceneFlowController>();
            }

            if (campaignBattle)
            {
                battleSceneFlowController.InitForCampaign(
                    context,
                    commandProcessor,
                    battleTurnPresentationController,
                    battleSelectionController,
                    battleOutcomeView,
                    OnCampaignVictory,
                    OnCampaignDefeat);
            }
            else
            {
                battleSceneFlowController.Init(
                    context,
                    commandProcessor,
                    battleTurnPresentationController,
                    battleSelectionController,
                    battleOutcomeView);
            }

            RefreshMapEvents(context);
            if (context.Cards != null && context.Cards.IsMulliganPending)
            {
                battleSelectionController.SetMulliganInspectMode(true, battleCardHudView);
                battleTurnPresentationController.SetExternalInputSuspended(true);
                battleCardInteractionController.BeginInlineMulligan(() =>
                {
                    battleSelectionController?.SetMulliganInspectMode(false);
                    battleTurnPresentationController?.SetExternalInputSuspended(false);
                    battleCardInteractionController?.RefreshHud();
                });
                battleEvents.WhenFinished(() => battleCardHudView?.FocusMulligan());
            }
        }

        private void OnCampaignVictory(BattleResultSummary summary)
        {
            BattleSettlementReport report;
            try
            {
                report = BattleSettlementService.ApplyVictorySettlement(
                    activeCampaign, prepSessionState, activeBattleContext, summary.RewindCount);
            }
            catch (System.Exception ex)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(ex, this);
#endif
                StartPrepScreen(activeLubanMapConfig);
                string reason = ex is System.OverflowException ? "军费或运输队库存超出上限" : "战斗记录异常";
                prepScreenController?.ShowMainToast($"胜利结算失败，{reason}。已返回整备。", isError: true);
                return;
            }

            bool saved = CampaignSaveStore.SaveSlot(CampaignSaveStore.AutoSaveSlot, activeCampaign,
                $"自动存档 · 第{report.ClearedStageId}章通关");

            void ShowVictoryPanel()
            {
                settlementPanelView.ShowVictory(report, () =>
                {
                    if (report.IsCampaignCleared)
                    {
                        ShowCampaignEnding(saved ? "通关进度已自动保存" : "自动存档失败，请手动保存通关档案。");
                        return;
                    }
                    if (!StartPrepScreen(activeLubanMapConfig)) return;
                    if (!saved) prepScreenController?.ShowMainToast("自动存档失败，请手动存档。", isError: true);
                });
            }

            if (levelUpToastView != null)
            {
                levelUpToastView.RunAfterPendingLevelUpOrNow(ShowVictoryPanel);
            }
            else
            {
                ShowVictoryPanel();
            }
        }

        private void RefreshUnitInfoAfterLevelUp()
        {
            if (unitInfoView == null || !unitInfoView.IsVisible || activeBattleContext == null || gridCursorController == null)
            {
                return;
            }

            GridCoord? grid = gridCursorController.CurrentGrid;
            if (!grid.HasValue)
            {
                return;
            }

            BattleUnit u = activeBattleContext.Units.GetUnitByGrid(grid.Value);
            if (u != null && !u.IsDead)
            {
                battleSelectionController.RefreshHoveredUnitInfo(grid);
            }
        }

        private void OnCampaignDefeat(BattleResultSummary summary)
        {
            levelUpToastView?.HideImmediate();
            battleCombatPresentationController?.ResetPresentationState();
            battleCardInteractionController?.CancelInlineMulligan();
            battleSelectionController?.SetMulliganInspectMode(false);
            tradeView?.HideImmediate();
            bool canRewind = RewindCoordinator != null &&
                             RewindCoordinator.CanRewind &&
                             RewindCoordinator.History.Count > 0;
            int remaining = RewindCoordinator != null ? RewindCoordinator.RemainingRewinds : 0;
            int max = RewindCoordinator != null ? RewindCoordinator.MaxRewinds : -1;

            settlementPanelView.ShowDefeat(
                summary,
                canRewind,
                remaining,
                max,
                onUseRewind: () =>
                {
                    bool opened = battleHistoryPanelController != null &&
                                  battleHistoryPanelController.OpenForDefeatRecovery(
                                      onRewound: () =>
                                      {
                                          levelUpToastView?.HideImmediate();
                                          battleMenuController?.ResetBattleEnded();
                                          battleSceneFlowController?.ResumeAfterDefeatRewind();
                                      },
                                      onCancelled: () =>
                                      {
                                          OnCampaignDefeat(summary);
                                      });
                    if (!opened)
                    {
                        OnCampaignDefeat(summary);
                    }
                },
                onReturnToPrep: () =>
                {
                    // Discard all in-battle EXP/items by simply returning to the untouched activeCampaign prep state
                    StartPrepScreen(activeLubanMapConfig);
                },
                onRetryBattle: () => StartPreparedBattle(fromPrep: false));
        }

        private void EnsureLevelUpToastView()
        {
            if (levelUpToastView != null)
            {
                return;
            }

            levelUpToastView = GetComponent<BattleLevelUpToastView>();
            if (levelUpToastView == null)
            {
                levelUpToastView = gameObject.AddComponent<BattleLevelUpToastView>();
            }
        }

        private void EnsureCombatPresentationSystems()
        {
            if (audioPlayer == null)
            {
                audioPlayer = GetComponent<BattleAudioPlayer>() ?? gameObject.AddComponent<BattleAudioPlayer>();
            }

            if (pixelVfxPlayer == null)
            {
                pixelVfxPlayer = GetComponent<BattlePixelVfxPlayer>() ?? gameObject.AddComponent<BattlePixelVfxPlayer>();
            }

            if (clashHudView == null)
            {
                clashHudView = GetComponent<BattleClashHudView>() ?? gameObject.AddComponent<BattleClashHudView>();
            }

            if (critCutInView == null)
            {
                critCutInView = GetComponent<BattleCritCutInView>() ?? gameObject.AddComponent<BattleCritCutInView>();
            }
        }

        private void EnsureTradeView()
        {
            if (tradeView != null)
            {
                return;
            }

            tradeView = GetComponent<BattleTradeView>();
            if (tradeView == null)
            {
                tradeView = gameObject.AddComponent<BattleTradeView>();
            }
        }

        private void EnsureSettlementPanelView()
        {
            if (settlementPanelView != null)
            {
                return;
            }

            settlementPanelView = GetComponent<BattleSettlementPanelView>();
            if (settlementPanelView == null)
            {
                settlementPanelView = gameObject.AddComponent<BattleSettlementPanelView>();
            }
        }

        private void EnsureHD2DAtmosphere(
            BattleCameraController camController,
            GridMapView mapView)
        {
            hd2dAtmosphereController = GetComponent<HD2DAtmosphereController>();
            if (hd2dAtmosphereController == null)
            {
                hd2dAtmosphereController = gameObject.AddComponent<HD2DAtmosphereController>();
            }

            hd2dAtmosphereController.Init(camController, mapView, Camera.main);
        }

        private BattleObjectiveHudView BindObjectiveHud(
            BattleContext context,
            BattleCommandProcessor commandProcessor)
        {
            if (activeObjectiveHud != null)
            {
                activeObjectiveHud.Bind(context, commandProcessor);
                return activeObjectiveHud;
            }

            if (objectiveHudPrefab != null)
            {
                activeObjectiveHud =
                    Instantiate(objectiveHudPrefab);
                activeObjectiveHud.Bind(context, commandProcessor);
                return activeObjectiveHud;
            }

            BattleObjectiveHudView existingHud =
                FindObjectOfType<BattleObjectiveHudView>();
            if (existingHud != null)
            {
                activeObjectiveHud = existingHud;
                activeObjectiveHud.Bind(context, commandProcessor);
                return activeObjectiveHud;
            }

            Debug.LogWarning(
                "BattleBootstrap: objectiveHudPrefab is not assigned.");
            return null;
        }

        private void EnsureBattleMenu()
        {
            BattleMenuView menuView =
                FindObjectOfType<BattleMenuView>();

            if (menuView == null)
            {
                GameObject menuCanvas = new GameObject(
                    "BattleMenuCanvas",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler),
                    typeof(GraphicRaycaster),
                    typeof(CanvasGroup),
                    typeof(BattleMenuView),
                    typeof(BattleMenuController));
                menuView =
                    menuCanvas.GetComponent<BattleMenuView>();
                battleMenuController =
                    menuCanvas.GetComponent<BattleMenuController>();
            }
            else
            {
                battleMenuController =
                    menuView.GetComponent<BattleMenuController>();
                if (battleMenuController == null)
                {
                    battleMenuController =
                        menuView.gameObject.AddComponent<
                            BattleMenuController>();
                }
            }

            battleMenuController.Init(
                menuView,
                battleTurnPresentationController,
                battleSelectionController,
                battleInputRouter,
                (openTitleScreenOnStart || useLubanStage || activeCampaign != null) ? (System.Action)OpenTitleScreen : null);
        }

        private void InitializeGridCursor(
            BattleContext context)
        {
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unit.IsDead &&
                    unit.Fac == Faction.Player)
                {
                    gridCursorController.SetCursor(unit.CurGrid);
                    return;
                }
            }
        }

        private void EnsureBattleOutcomeView()
        {
            if (battleOutcomeView != null)
            {
                return;
            }

            if (battleOutcomePrefab != null)
            {
                battleOutcomeView =
                    Instantiate(battleOutcomePrefab);
                return;
            }

            battleOutcomeView =
                FindObjectOfType<BattleOutcomeView>();
            if (battleOutcomeView == null)
            {
                Debug.LogError(
                    "BattleBootstrap: battleOutcomePrefab is not assigned.");
            }
        }

        private void EnsureUnitInfoView()
        {
            if (unitInfoView != null)
            {
                return;
            }

            GameObject infoPanel =
                GameObject.Find("UnitInfoCanvas/InfoPanel");

            if (infoPanel == null)
            {
                Debug.LogError(
                    "UnitInfoCanvas/InfoPanel was not found.");
                return;
            }

            unitInfoView =
                infoPanel.GetComponent<UnitInfoView>();

            if (unitInfoView == null)
            {
                unitInfoView =
                    infoPanel.AddComponent<UnitInfoView>();
            }
        }

        private void EnsureTerrainInfoView()
        {
            if (terrainInfoView != null)
            {
                return;
            }

            terrainInfoView = FindObjectOfType<TerrainInfoView>();
            if (terrainInfoView != null)
            {
                return;
            }

            Transform canvasParent = unitInfoView != null && unitInfoView.transform.parent != null
                ? unitInfoView.transform.parent
                : null;

            if (canvasParent == null)
            {
                GameObject canvasGo = new GameObject(
                    "TerrainInfoCanvas",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler));
                Canvas canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 15;
                CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                canvasParent = canvasGo.transform;
            }

            GameObject terrainGo = new GameObject(
                "TerrainInfoPanel",
                typeof(RectTransform),
                typeof(CanvasGroup));
            terrainGo.transform.SetParent(canvasParent, false);
            terrainInfoView = terrainGo.AddComponent<TerrainInfoView>();
        }

        private void EnsureInventoryView()
        {
            if (battleInventoryView != null)
            {
                return;
            }

            battleInventoryView = FindObjectOfType<BattleInventoryView>();
            if (battleInventoryView != null)
            {
                return;
            }

            GameObject canvasGo = new GameObject(
                "BattleInventoryCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 35;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panelGo = new GameObject(
                "BattleInventoryPanel",
                typeof(RectTransform),
                typeof(CanvasGroup));
            panelGo.transform.SetParent(canvasGo.transform, false);
            battleInventoryView = panelGo.AddComponent<BattleInventoryView>();
        }

        private void EnsureAttackWeaponSelectView()
        {
            if (attackWeaponSelectView != null)
            {
                return;
            }

            attackWeaponSelectView = FindObjectOfType<BattleAttackWeaponSelectView>();
            if (attackWeaponSelectView != null)
            {
                return;
            }

            Transform canvasParent = battleInventoryView != null && battleInventoryView.transform.parent != null
                ? battleInventoryView.transform.parent
                : null;

            if (canvasParent == null)
            {
                GameObject canvasGo = new GameObject(
                    "AttackWeaponSelectCanvas",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler),
                    typeof(GraphicRaycaster));
                Canvas canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 36;
                CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                canvasParent = canvasGo.transform;
            }

            GameObject panelGo = new GameObject(
                "BattleAttackWeaponSelectPanel",
                typeof(RectTransform),
                typeof(CanvasGroup));
            panelGo.transform.SetParent(canvasParent, false);
            attackWeaponSelectView = panelGo.AddComponent<BattleAttackWeaponSelectView>();
        }

        private void EnsureUnitDetailView()
        {
            if (unitDetailView != null)
            {
                return;
            }

            unitDetailView = FindObjectOfType<BattleUnitDetailView>();
            if (unitDetailView != null)
            {
                return;
            }

            GameObject canvasGo = new GameObject(
                "BattleUnitDetailCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 38;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panelGo = new GameObject(
                "BattleUnitDetailPanel",
                typeof(RectTransform),
                typeof(CanvasGroup));
            panelGo.transform.SetParent(canvasGo.transform, false);
            unitDetailView = panelGo.AddComponent<BattleUnitDetailView>();
        }

        private void EnsureCardHudView()
        {
            if (battleCardHudView != null)
            {
                return;
            }

            if (cardHudPrefab != null)
            {
                battleCardHudView = Instantiate(cardHudPrefab);
                return;
            }

            battleCardHudView = FindObjectOfType<BattleCardHudView>();
            if (battleCardHudView != null)
            {
                return;
            }

#if UNITY_EDITOR
            BattleCardHudView editorPrefab =
                UnityEditor.AssetDatabase.LoadAssetAtPath<BattleCardHudView>(
                    "Assets/Prefabs/UI/BattleCardHudCanvas.prefab");
            if (editorPrefab != null)
            {
                Debug.LogWarning(
                    "BattleBootstrap: cardHudPrefab was null in the open scene (reload BattleProto.unity or assign it in Inspector); using Editor prefab fallback.");
                battleCardHudView = Instantiate(editorPrefab);
                return;
            }
#endif

            Debug.LogWarning(
                "BattleBootstrap: cardHudPrefab is not assigned.");
        }

        private void EnsureUnitHudOverlay()
        {
            if (unitHudOverlay != null)
            {
                return;
            }

            if (unitHudOverlayPrefab != null)
            {
                unitHudOverlay = Instantiate(unitHudOverlayPrefab);
                return;
            }

            unitHudOverlay = FindObjectOfType<BattleUnitHudOverlayController>();
            if (unitHudOverlay != null)
            {
                return;
            }

#if UNITY_EDITOR
            BattleUnitHudOverlayController editorPrefab =
                UnityEditor.AssetDatabase.LoadAssetAtPath<BattleUnitHudOverlayController>(
                    "Assets/Prefabs/UI/BattleUnitHudOverlayCanvas.prefab");
            if (editorPrefab != null)
            {
                unitHudOverlay = Instantiate(editorPrefab);
                return;
            }
#endif

            Debug.LogWarning(
                "BattleBootstrap: unitHudOverlayPrefab is not assigned.");
        }

        private Dictionary<string, Sprite> BuildCardIconLookup()
        {
            var icons = new Dictionary<string, Sprite>();
            BattleDeckConfig deckConfig = encounterConfig != null
                ? encounterConfig.DeckConfig
                : null;
            if (deckConfig == null || deckConfig.Cards == null)
            {
                return icons;
            }

            for (int i = 0; i < deckConfig.Cards.Count; i++)
            {
                DeckCardEntry entry = deckConfig.Cards[i];
                if (entry != null &&
                    entry.Card != null &&
                    !string.IsNullOrWhiteSpace(entry.Card.CardId) &&
                    entry.Card.Icon != null)
                {
                    icons[entry.Card.CardId] = entry.Card.Icon;
                }
            }

            // Alias Luban variant card codes to existing encounter card art sprites when available.
            TryAliasIcon(icons, "iron_shield_0", "iron_shield");
            TryAliasIcon(icons, "iron_shield_2", "iron_shield");
            TryAliasIcon(icons, "iron_shield_4", "iron_shield");
            TryAliasIcon(icons, "power_strike", "power_strike_buff");
            TryAliasIcon(icons, "power_strike_2", "power_strike_buff");
            TryAliasIcon(icons, "power_strike_4", "power_strike_buff");
            TryAliasIcon(icons, "empowerment_array_2", "empowerment_array");
            TryAliasIcon(icons, "swift_order_2", "swift_order");
            TryAliasIcon(icons, "arcane_bolt_2", "arcane_bolt");
            TryAliasIcon(icons, "mist_veil_2", "mist_veil");

            return icons;
        }

        private static void TryAliasIcon(Dictionary<string, Sprite> icons, string targetCode, string sourceCode)
        {
            if (!icons.ContainsKey(targetCode) && icons.TryGetValue(sourceCode, out Sprite sprite))
            {
                icons[targetCode] = sprite;
            }
        }

        private void OnDestroy()
        {
            if (activeObjectiveHud != null && battleSelectionController != null)
                battleSelectionController.GlobalDangerZoneChanged -= activeObjectiveHud.SetDangerZoneActive;
            if (titleScreen != null) Destroy(titleScreen.gameObject);
            HideEnding();
            ReleaseMapEvents();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (activeCommandProcessor != null)
                activeCommandProcessor.StateChanged -= SyncAiDifficultyAfterRewind;
#endif
            battleCardInteractionController?.Dispose();
            battleSelectionController?.Dispose();
            threatArrowPresenter?.Dispose();
            threatArrowPresenter = null;
        }
    }
}

