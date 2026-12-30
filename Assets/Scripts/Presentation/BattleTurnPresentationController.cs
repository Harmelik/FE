using System;
using System.Collections;
using FE.Core;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    public class BattleTurnPresentationController : MonoBehaviour
    {
        [SerializeField] private Button endTurnButton;

        private BattleContext context;
        private BattleCommandProcessor commandProcessor;
        private BattleSelectionController selectionController;
        private BattleEnemyPhaseController enemyPhaseController;
        private BattleInputRouter inputRouter;
        private BattleUnitsViewController unitsViewController;
        private GridMapView gridMapView;
        private BattleCameraController cameraController;
        private BattleCombatPresentationController combatPresentationController;
        private BattleCardInteractionController cardInteractionController;
        private Coroutine enemyPhaseRoutine;
        private bool isTransitioning;
        private bool isExternalInputSuspended;

        public event Action<BattlePhaseTransitionResult> PhaseChanged;
        public event Action<BattleOutcomeResult> BattleEnded;

        public bool CanOpenBattleMenu =>
            context != null &&
            !isExternalInputSuspended &&
            !isTransitioning &&
            context.Turns.CurrentPhase == BattlePhase.PlayerPhase &&
            selectionController != null &&
            selectionController.CanOpenBattleMenu;

        public void BindCameraController(BattleCameraController controller)
        {
            cameraController = controller;
        }

        public void BindPresentationHooks(
            BattleCombatPresentationController combatController,
            BattleCardInteractionController cardController)
        {
            combatPresentationController = combatController;
            cardInteractionController = cardController;
        }

        public void Init(
            BattleContext context,
            BattleCommandProcessor commandProcessor,
            BattleSelectionController selectionController,
            BattleEnemyPhaseController enemyPhaseController,
            BattleInputRouter inputRouter,
            BattleUnitsViewController unitsViewController,
            GridMapView gridMapView = null)
        {
            if (this.selectionController != null)
            {
                this.selectionController.BattleEnded -= OnBattleEnded;
            }
            if (this.inputRouter != null)
            {
                this.inputRouter.EndTurnRequested -= OnEndTurnInputRequested;
            }
            if (enemyPhaseRoutine != null)
            {
                StopCoroutine(enemyPhaseRoutine);
                enemyPhaseRoutine = null;
            }

            isTransitioning = false;
            isExternalInputSuspended = false;

            this.context = context;
            this.commandProcessor = commandProcessor;
            this.selectionController = selectionController;
            this.enemyPhaseController = enemyPhaseController;
            this.inputRouter = inputRouter;
            this.unitsViewController = unitsViewController;
            this.gridMapView = gridMapView;
            selectionController.BattleEnded -= OnBattleEnded;
            selectionController.BattleEnded += OnBattleEnded;
            inputRouter.EndTurnRequested -= OnEndTurnInputRequested;
            inputRouter.EndTurnRequested += OnEndTurnInputRequested;

            if (endTurnButton != null)
            {
                endTurnButton.onClick.RemoveListener(OnEndTurnClicked);
                endTurnButton.onClick.AddListener(OnEndTurnClicked);
            }

            UpdateView();
        }

        private void OnEndTurnClicked()
        {
            TryEndPlayerPhase();
        }

        private void OnEndTurnInputRequested()
        {
            TryEndPlayerPhase();
        }

        public bool TryEndPlayerPhase()
        {
            if (context == null ||
                (inputRouter != null && inputRouter.MenuOpen) ||
                commandProcessor == null ||
                selectionController == null ||
                isExternalInputSuspended ||
                (selectionController.Events != null && selectionController.Events.BlocksInput) ||
                isTransitioning ||
                context.Turns.CurrentPhase != BattlePhase.PlayerPhase)
            {
                return false;
            }

            if (!selectionController.TryBeginPhaseTransition())
            {
                return false;
            }

            inputRouter?.SetWorldInputEnabled(false);

            BattleCommandResult result = commandProcessor.Execute(
                new EndPhaseCommand());

            if (TryEndBattleOnTransition(result)) return true;

            if (!result.IsSuccess ||
                !result.PhaseTransition.HasValue)
            {
                Debug.LogError(result.ErrorMessage);
                selectionController.CompletePhaseTransition();
                inputRouter?.SetWorldInputEnabled(true);
                UpdateView();
                return false;
            }

            isTransitioning = true;
            ApplyTransition(result.PhaseTransition.Value);

            enemyPhaseRoutine = StartCoroutine(
                FinishEnemyPhaseRoutine());
            return true;
        }

        private IEnumerator FinishEnemyPhaseRoutine()
        {
            yield return enemyPhaseController.PlayEnemyPhaseRoutine();

            if (enemyPhaseController.BattleOutcome.HasValue)
            {
                BattleOutcomeResult outcome =
                    enemyPhaseController.BattleOutcome.Value;
                selectionController.EnterBattleEnded(outcome);
                enemyPhaseRoutine = null;
                yield break;
            }

            BattleCommandResult result = commandProcessor.Execute(
                new EndPhaseCommand());

            if (TryEndBattleOnTransition(result)) yield break;

            if (result.IsSuccess && result.PhaseTransition.HasValue)
            {
                ApplyTransition(result.PhaseTransition.Value);
            }
            else
            {
                Debug.LogError(result.ErrorMessage);
            }

            enemyPhaseRoutine = null;
            isTransitioning = false;
            selectionController.CompletePhaseTransition();
            inputRouter?.SetWorldInputEnabled(true);
            if (cameraController != null && context != null)
            {
                GridCoord returnGrid = BattleCameraMapQuery.FindInitialGrid(context, null);
                cameraController.FocusOn(returnGrid, force: true);
            }

            UpdateView();
        }

        private bool TryEndBattleOnTransition(BattleCommandResult result)
        {
            if (!result.BattleOutcome.HasValue && !context.Turns.CurrentOutcome.IsBattleEnded) return false;

            // Turn-start damage can end the battle before the next faction gets to act.
            unitsViewController?.RefreshAfterCommand(context);
            selectionController.EnterBattleEnded(result.BattleOutcome ?? context.Turns.CurrentOutcome);
            return true;
        }

        private void OnBattleEnded(BattleOutcomeResult outcome)
        {
            enemyPhaseRoutine = null;
            isTransitioning = false;
            inputRouter?.SetWorldInputEnabled(false);
            Debug.Log(
                $"[BattleOutcome] {outcome.OutcomeType}: " +
                $"{outcome.Reason}");
            var events = selectionController.Events;
            if (events != null && events.Pending)
                events.WhenFinished(() => BattleEnded?.Invoke(outcome));
            else BattleEnded?.Invoke(outcome);
            UpdateView();
        }

        private void ApplyTransition(
            BattlePhaseTransitionResult transition)
        {
            if (gridMapView != null &&
                transition.RevertedTerrainGrids != null)
            {
                for (int i = 0; i < transition.RevertedTerrainGrids.Count; i++)
                {
                    gridMapView.RefreshOverlay(
                        context.Map,
                        transition.RevertedTerrainGrids[i]);
                }
            }

            if (transition.TurnStartStatusEvents != null &&
                transition.TurnStartStatusEvents.Count > 0 &&
                unitsViewController != null)
            {
                for (int i = 0; i < transition.TurnStartStatusEvents.Count; i++)
                {
                    TurnStartStatusEvent statusEvent = transition.TurnStartStatusEvents[i];
                    if (unitsViewController.TryGetUnitViewById(statusEvent.UnitId, out BattleUnitView unitView))
                    {
                        string dotKindLabel = statusEvent.StatusType switch
                        {
                            UnitStatusType.Poisoned => "中毒",
                            UnitStatusType.Burning => "燃烧",
                            _ => "流血"
                        };
                        string label = statusEvent.DamageDealt > 0
                            ? $"-{statusEvent.DamageDealt} {dotKindLabel}"
                            : "护盾格挡";
                        Color color = statusEvent.StatusType == UnitStatusType.Poisoned
                            ? new Color(0.52f, 0.92f, 0.32f, 1f)
                            : new Color(0.95f, 0.36f, 0.36f, 1f);
                        combatPresentationController?.ShowCardFeedback(
                            unitView.transform.position,
                            label,
                            color);
                    }
                }

                unitsViewController.RefreshAfterCommand(context);
            }

            unitsViewController?.RefreshActionStates(context);
            PhaseChanged?.Invoke(transition);
            UpdateView();
        }

        public void RefreshAfterRewind()
        {
            if (enemyPhaseRoutine != null)
            {
                StopCoroutine(enemyPhaseRoutine);
                enemyPhaseRoutine = null;
            }

            isTransitioning = false;
            cameraController?.ClearTrackedTarget();
            unitsViewController?.RefreshActionStates(context);
            UpdateView();
        }

        private void UpdateView()
        {
            if (context == null)
            {
                return;
            }

            if (endTurnButton != null)
            {
                endTurnButton.interactable =
                    !isTransitioning &&
                    !isExternalInputSuspended &&
                    context.Turns.CurrentPhase ==
                    BattlePhase.PlayerPhase;
            }
        }

        private void OnDestroy() => EndSession();

        internal void EndSession()
        {
            if (selectionController != null)
            {
                selectionController.BattleEnded -= OnBattleEnded;
            }
            if (endTurnButton != null)
            {
                endTurnButton.onClick.RemoveListener(OnEndTurnClicked);
            }

            if (enemyPhaseRoutine != null)
            {
                StopCoroutine(enemyPhaseRoutine);
                enemyPhaseRoutine = null;
            }

            if (inputRouter != null)
            {
                inputRouter.EndTurnRequested -=
                    OnEndTurnInputRequested;
                inputRouter.SetWorldInputEnabled(true);
            }
            if (endTurnButton != null) endTurnButton.interactable = false;
            inputRouter = null;
            selectionController = null;
            commandProcessor = null;
            context = null;
            cardInteractionController = null;
            isExternalInputSuspended = false;
            isTransitioning = false;
        }

        public void SetExternalInputSuspended(bool isSuspended)
        {
            isExternalInputSuspended = isSuspended;
            UpdateView();
        }
    }
}
