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
        public BattleRewindCoordinator RewindCoordinator { get; private set; }

        public void Start()
        {
            BattleSetUpFactory factory = new BattleSetUpFactory();
            battleSelectionController = new BattleSelectionController();
            BattleContext context = factory.CreateContext(
                encounterConfig,
                battleRandomSeed);
            BattleCommandProcessor commandProcessor =
                new BattleCommandProcessor(context);
            BindObjectiveHud(context, commandProcessor);
            battleInputRouter =
                GetComponent<BattleInputRouter>();
            if (battleInputRouter == null)
            {
                battleInputRouter =
                    gameObject.AddComponent<BattleInputRouter>();
            }

            gridCursorController =
                GetComponent<GridCursorController>();
            if (gridCursorController == null)
            {
                gridCursorController =
                    gameObject.AddComponent<GridCursorController>();
            }

            GridGeometry gg = new GridGeometry(gridMap.transform.position, cellSize);
            gridMap.CreateTiles(context.Map, gg);
            gridCursorController.Init(
                context.Map,
                gridMap,
                battleInputRouter);
            gridPointerController.Init(
                gg,
                context.Map,
                gridCursorController,
                battleInputRouter);
            if (battleCameraController == null)
            {
                Camera mainCamera = Camera.main;
                battleCameraController =
                    mainCamera.GetComponent<
                        BattleCameraController>();
                if (battleCameraController == null)
                {
                    battleCameraController =
                        mainCamera.gameObject.AddComponent<
                            BattleCameraController>();
                }
            }

            battleCameraController.Init(
                Camera.main,
                gg,
                context,
                gridMap,
                gridCursorController,
                battleInputRouter);
            battlePathView.Init(gg, gridMap);
            battleUnitsViewController.Init(
                context,
                gg,
                gridMap);
            InitializeGridCursor(context);
            threatArrowPresenter = threatArrowPrefab != null
                ? new ThreatArrowPresenter(
                    threatArrowPrefab,
                    gridMap,
                    battleUnitsViewController,
                    Camera.main)
                : null;
            EnsureUnitInfoView();

            battleSelectionController.Init(gridMap, context,
                battleInputRouter,
                gridCursorController,
                battleCameraController,
                battlePathView, battleUnitsViewController, battleActionMenuView,
                commandProcessor, battleForecastView,
                battleCombatPresentationController,
                unitInfoView,
                threatArrowPresenter);
            RewindCoordinator = new BattleRewindCoordinator(
                context,
                commandProcessor,
                gridMap,
                battleUnitsViewController,
                battleSelectionController);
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
                battleUnitsViewController);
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

        private void BindObjectiveHud(
            BattleContext context,
            BattleCommandProcessor commandProcessor)
        {
            if (objectiveHudPrefab != null)
            {
                BattleObjectiveHudView hud =
                    Instantiate(objectiveHudPrefab);
                hud.Bind(context, commandProcessor);
                return;
            }

            BattleObjectiveHudView existingHud =
                FindObjectOfType<BattleObjectiveHudView>();
            if (existingHud != null)
            {
                existingHud.Bind(context, commandProcessor);
                return;
            }

            Debug.LogWarning(
                "BattleBootstrap: objectiveHudPrefab is not assigned.");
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

        private void OnDestroy()
        {
            battleSelectionController?.Dispose();
            threatArrowPresenter?.Hide();
        }
    }
}

