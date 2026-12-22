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
        [SerializeField] private bool openPrepScreenOnStart = false;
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
        private BattleMapConfig activeLubanMapConfig;
        public BattleRewindCoordinator RewindCoordinator { get; private set; }

        public void Start()
        {
            BattleSetUpFactory factory = new BattleSetUpFactory();
            if (useLubanStage && openPrepScreenOnStart)
            {
                activeLubanMapConfig = lubanMapConfigOverride != null
                    ? lubanMapConfigOverride
                    : (encounterConfig != null ? encounterConfig.MapConfig : null);
                StartPrepScreen(activeLubanMapConfig);
                return;
            }

            BattleContext context;
            if (useLubanStage)
            {
                BattleMapConfig mapCfg = lubanMapConfigOverride != null
                    ? lubanMapConfigOverride
                    : (encounterConfig != null ? encounterConfig.MapConfig : null);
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

        private void StartPrepScreen(BattleMapConfig mapConfig)
        {
            if (mapConfig == null)
            {
                Debug.LogError("BattleBootstrap: Luban Prep Screen requires a valid BattleMapConfig.");
                return;
            }

            BattleConfigLoader.EnsureLoaded();
            FE.Core.Config.StageConfig stage = FE.Core.Config.Config.Stage.Get(lubanStageId);
            if (stage == null)
            {
                Debug.LogError($"BattleBootstrap: Missing Luban StageConfig ID={lubanStageId}.");
                return;
            }

            prepSessionState = new PrepSessionState(stage);
            BattleContext previewContext = prepSessionState.BuildPreviewBattleContext(
                mapConfig.CreateMap(),
                battleRandomSeed);

            EnsureCoreSceneControllers(previewContext, out GridGeometry gg);
            EnsureUnitInfoView();
            EnsureTerrainInfoView();
            EnsureUnitDetailView();
            unitInfoView?.Hide();
            terrainInfoView?.Hide();

            if (prepScreenController == null)
            {
                prepScreenController = GetComponent<PrepScreenController>();
                if (prepScreenController == null)
                {
                    prepScreenController = gameObject.AddComponent<PrepScreenController>();
                }
            }

            Dictionary<string, Sprite> cardIcons = BuildCardIconLookup();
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
                        mapConfig.CreateMap(),
                        battleRandomSeed);
                    battleUnitsViewController.Init(nextPreview, gg, gridMap, unitHudOverlay);
                    return nextPreview;
                },
                OnPrepStartBattleConfirmed);
        }

        private void OnPrepStartBattleConfirmed()
        {
            if (prepSessionState == null || activeLubanMapConfig == null)
            {
                return;
            }

            BattleContext finalContext = prepSessionState.BuildFinalBattleContext(
                activeLubanMapConfig.CreateMap(),
                battleRandomSeed);
            prepScreenController?.ExitPrep();
            StartLiveBattle(finalContext, reuseExistingMapAndCamera: true);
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
            battleSelectionController = new BattleSelectionController();
            BattleCommandProcessor commandProcessor = new BattleCommandProcessor(context);
            BattleObjectiveHudView objectiveHudView = BindObjectiveHud(context, commandProcessor);

            GridGeometry gg;
            if (reuseExistingMapAndCamera)
            {
                gg = new GridGeometry(gridMap.transform.position, cellSize);
                gridCursorController.SetNavigationEnabled(true);
                battleInputRouter.SetWorldInputEnabled(true);
                battleCameraController.SetInputEnabled(true);
                battleUnitsViewController.Init(context, gg, gridMap, unitHudOverlay);
                InitializeGridCursor(context);
            }
            else
            {
                EnsureCoreSceneControllers(context, out gg);
            }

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
            EnsureAttackWeaponSelectView();
            EnsureUnitDetailView();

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
            RewindCoordinator = new BattleRewindCoordinator(
                context,
                commandProcessor,
                gridMap,
                battleUnitsViewController,
                battleSelectionController,
                battleCardInteractionController);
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

            battleEnemyPhaseController.Init(
                context,
                commandProcessor,
                gridMap,
                gg,
                battleUnitsViewController,
                battleCombatPresentationController,
                enemyAiDebugView,
                new AggressiveEnemyActionProvider());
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
            battleHistoryPanelController ??=
                FindObjectOfType<BattleHistoryPanelController>();
            battleHistoryPanelController?.Init(
                context,
                RewindCoordinator,
                battleInputRouter,
                battleSelectionController,
                battleTurnPresentationController);

            EnsureBattleMenu();
            EnsureBattleOutcomeView();
            battleSceneFlowController =
                GetComponent<BattleSceneFlowController>();
            if (battleSceneFlowController == null)
            {
                battleSceneFlowController =
                    gameObject.AddComponent<
                        BattleSceneFlowController>();
            }

            battleSceneFlowController.Init(
                context,
                commandProcessor,
                battleTurnPresentationController,
                battleSelectionController,
                battleOutcomeView);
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
            if (objectiveHudPrefab != null)
            {
                BattleObjectiveHudView hud =
                    Instantiate(objectiveHudPrefab);
                hud.Bind(context, commandProcessor);
                return hud;
            }

            BattleObjectiveHudView existingHud =
                FindObjectOfType<BattleObjectiveHudView>();
            if (existingHud != null)
            {
                existingHud.Bind(context, commandProcessor);
                return existingHud;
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
                battleInputRouter);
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
            battleCardInteractionController?.Dispose();
            battleSelectionController?.Dispose();
            threatArrowPresenter?.Hide();
        }
    }
}

