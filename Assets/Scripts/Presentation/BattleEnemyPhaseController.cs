using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using FE.Battle;
using FE.Core;
using Unity.Profiling;
using UnityEngine;

namespace FE.Presentation
{
    public class BattleEnemyPhaseController : MonoBehaviour
    {
        private static readonly ProfilerMarker PlanMarker =
            new ProfilerMarker("EnemyAI.Plan");

        [SerializeField, Min(0f)] private float stepDelay = 0.55f;
        [SerializeField, Min(0.04f)] private float enemyMoveStepDuration = 0.14f;
        [SerializeField, Min(0f)] private float preMoveCameraPause = 0.28f;

        private BattleContext context;
        private BattleCommandProcessor commandProcessor;
        private GridMapView gridMapView;
        private GridGeometry gridGeometry;
        private BattleUnitsViewController unitsViewController;
        private BattleCombatPresentationController combatPresentation;
        private EnemyAiDebugView debugView;
        private IEnemyPhaseCoordinator coordinator;
        private BattleCameraController cameraController;

        public BattleOutcomeResult? BattleOutcome =>
            context != null && context.Turns.CurrentOutcome.IsBattleEnded ? context.Turns.CurrentOutcome : null;

        public void BindCameraController(BattleCameraController controller)
        {
            cameraController = controller;
        }

        public void Init(
            BattleContext context,
            BattleCommandProcessor commandProcessor,
            GridMapView gridMapView,
            GridGeometry gridGeometry,
            BattleUnitsViewController unitsViewController,
            BattleCombatPresentationController combatPresentation,
            EnemyAiDebugView debugView,
            IEnemyPhaseCoordinator coordinator)
        {
            StopAllCoroutines();

            this.context = context;
            this.commandProcessor = commandProcessor;
            this.gridMapView = gridMapView;
            this.gridGeometry = gridGeometry;
            this.unitsViewController = unitsViewController;
            this.combatPresentation = combatPresentation;
            this.debugView = debugView;
            this.coordinator = coordinator;
        }

        internal BattleDialogueOverlayView Events { get; set; }

        public IEnumerator PlayEnemyPhaseRoutine()
        {
            if (BattleOutcome.HasValue) yield break;
            while (context.Turns.CurrentPhase == BattlePhase.EnemyPhase)
            {
                while (Events != null && Events.Pending) yield return null;
                EnemyActionPlan plan;
                using (PlanMarker.Auto())
                {
                    if (!coordinator.TrySelectNextAction(context, out plan)) break;
                }

                BattleUnit enemy = context.Units.GetUnitById(plan.UnitId);
                yield return ExecuteEnemyAction(enemy, plan);
                while (Events != null && Events.Pending) yield return null;

                if (BattleOutcome.HasValue || context.Turns.CurrentPhase != BattlePhase.EnemyPhase)
                {
                    break;
                }
                if (context.Turns.CanUnitAct(enemy))
                {
                    Debug.LogError($"Enemy {enemy.Id} could not complete its action or fallback.");
                    break;
                }

                if (stepDelay > 0f)
                {
                    yield return new WaitForSeconds(stepDelay);
                }
            }

            debugView?.ClearPlan();
            cameraController?.ClearTrackedTarget();
        }

        private IEnumerator ExecuteEnemyAction(BattleUnit enemy, EnemyActionPlan plan)
        {
            if (!unitsViewController.TryGetUnitViewById(
                    enemy.Id,
                    out BattleUnitView enemyView))
            {
                ExecuteWaitFallbackImmediate(enemy);
                yield break;
            }

            if (!MovementQuery.TryCalculate(
                    enemy,
                    context.Map,
                    context.Units,
                    out MovementRange movement) ||
                !movement.TryGetPath(
                    plan.Destination,
                    out IReadOnlyList<GridCoord> path))
            {
                yield return ExecuteWaitFallback(enemy);
                yield break;
            }

            BattleUnitView targetView = null;
            if (plan.TargetUnitId.HasValue)
            {
                unitsViewController.TryGetUnitViewById(
                    plan.TargetUnitId.Value,
                    out targetView);
            }

            IReadOnlyList<GridCoord> visualPath = TruncatePathAtEnemyTrap(
                context,
                enemy,
                path,
                out GridCoord visualDestination);
            Vector3 destinationPosition =
                gridGeometry.GetCellCenter(visualDestination);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (BattleAiDebugOptions.ShowEnemyAiDebugInfo)
            {
                if (targetView != null)
                    debugView?.SetPlan(enemyView.transform.position, destinationPosition, targetView.transform.position);
                else
                    debugView?.SetPlan(enemyView.transform.position, destinationPosition);
                Debug.Log($"[EnemyAI] {enemy.Id} {plan.ActionType} → {plan.Destination} " +
                          $"Target={plan.TargetUnitId} Score={plan.Score} Damage={plan.ExpectedDamage}");
            }
            else debugView?.ClearPlan();
#endif

            gridMapView.SetSelected(visualDestination);
            if (cameraController != null)
            {
                bool originVisible = cameraController.IsWorldPointComfortablyVisible(
                    enemyView.transform.position,
                    margin: 0.20f);
                bool destinationVisible = cameraController.IsWorldPointComfortablyVisible(
                    destinationPosition,
                    margin: 0.20f);

                if (originVisible && destinationVisible)
                {
                    // Both start & end are already framed; keep camera calm without chasing every tile.
                    cameraController.ClearTrackedTarget();
                }
                else
                {
                    if (!originVisible)
                    {
                        cameraController.FocusOn(enemy.CurGrid, force: true);
                        if (preMoveCameraPause > 0f)
                        {
                            yield return new WaitForSeconds(preMoveCameraPause);
                        }
                    }

                    cameraController.FollowTarget(enemyView.transform);
                }
            }

            yield return enemyView.MoveToPositionByPathRoutine(visualPath, enemyMoveStepDuration);

            BattleCommandResult result;

            if (plan.ActionType == EnemyActionType.Attack &&
                plan.TargetUnitId.HasValue)
            {
                BattleUnit target =
                    context.Units.GetUnitById(
                        plan.TargetUnitId.Value);

                if (target == null || target.IsDead)
                {
                    gridMapView.ClearSelected();
                    yield return ExecuteWaitFallback(enemy);
                    yield break;
                }

                combatPresentation?.BeginDeferringProgression();
                result = commandProcessor.Execute(
                    new MoveAndAttackCommand(
                        enemy.Id,
                        target.Id,
                        plan.Destination,
                        plan.EquipWeaponSlotIndex));

                if (result.IsSuccess &&
                    result.AttackResult.HasValue &&
                    targetView != null)
                {
                    if (cameraController != null)
                    {
                        Vector3 combatMidpoint =
                            (enemyView.transform.position + targetView.transform.position) * 0.5f;
                        if (!cameraController.IsWorldPointComfortablyVisible(combatMidpoint, margin: 0.24f))
                        {
                            cameraController.FocusBetween(
                                enemyView.transform.position,
                                targetView.transform.position);
                        }
                        else
                        {
                            cameraController.ClearTrackedTarget();
                        }
                    }

                    yield return combatPresentation.PlayCombatRoutine(
                        enemyView,
                        targetView,
                        result.AttackResult,
                        null);
                }
                else
                {
                    combatPresentation?.EndDeferringProgression();
                }
            }
            else
            {
                IBattleCommand command = plan.ActionType switch
                {
                    EnemyActionType.UseItem => new MoveAndUseItemCommand(
                        enemy.Id, plan.Destination, plan.ItemSlotIndex),
                    EnemyActionType.HealAlly when plan.TargetUnitId.HasValue => new MoveAndHealAllyCommand(
                        enemy.Id, plan.TargetUnitId.Value, plan.Destination),
                    _ => new MoveAndWaitCommand(enemy.Id, plan.Destination)
                };
                result = commandProcessor.Execute(command);

                BattleUnitView healedView = result.HealAllyResult.HasValue ? targetView : enemyView;
                int heal = result.HealAllyResult?.HealAmount ?? result.ItemUseResult?.HealAmount ?? 0;
                if (heal > 0 && healedView != null)
                {
                    combatPresentation?.ShowCardFeedback(healedView.transform.position,
                        $"+{heal} HP", new Color(0.42f, 0.96f, 0.56f, 1f));
                }
            }

            gridMapView.ClearSelected();

            if (!result.IsSuccess)
            {
                Debug.LogError(result.ErrorMessage);
                unitsViewController.RefreshAfterCommand(context);
                ExecuteWaitFallbackImmediate(enemy);
                yield break;
            }

            if (result.TrapTrigger.HasValue)
            {
                MovementTrapTriggerResult trap = result.TrapTrigger.Value;
                gridMapView.RefreshOverlay(context.Map, trap.TrapGrid);
                combatPresentation?.ShowCardFeedback(
                    enemyView.transform.position,
                    $"中陷阱！禁足{trap.RootTurns}回合",
                    new Color(1f, 0.72f, 0.24f, 1f));
                yield return enemyView.PlayHitReaction().WaitForCompletion();
            }

            cameraController?.ClearTrackedTarget();
            unitsViewController.RefreshAfterCommand(context);
        }

        private static IReadOnlyList<GridCoord> TruncatePathAtEnemyTrap(
            BattleContext context,
            BattleUnit mover,
            IReadOnlyList<GridCoord> path,
            out GridCoord stopGrid)
        {
            if (path == null || path.Count == 0)
            {
                stopGrid = mover?.CurGrid ?? default;
                return path;
            }
            stopGrid = path[path.Count - 1];
            if (context == null || mover == null || path.Count == 1)
            {
                return path;
            }

            for (int i = 1; i < path.Count; i++)
            {
                GridCoord step = path[i];
                if (context.Map.TryGetOverlay(step, out TileOverlayInstance overlay) &&
                    overlay.Type == TileOverlayType.Trap &&
                    overlay.OwnerFaction != mover.Fac &&
                    !context.Units.IsOccupied(step))
                {
                    var truncated = new List<GridCoord>(i + 1);
                    for (int k = 0; k <= i; k++)
                    {
                        truncated.Add(path[k]);
                    }

                    stopGrid = step;
                    return truncated;
                }
            }

            return path;
        }

        private IEnumerator ExecuteWaitFallback(BattleUnit enemy)
        {
            ExecuteWaitFallbackImmediate(enemy);
            yield return null;
        }

        private void ExecuteWaitFallbackImmediate(BattleUnit enemy)
        {
            BattleCommandResult result = commandProcessor.Execute(
                new MoveAndWaitCommand(
                    enemy.Id,
                    enemy.CurGrid));

            if (!result.IsSuccess)
            {
                Debug.LogError(result.ErrorMessage);
            }
            cameraController?.ClearTrackedTarget();
            unitsViewController.RefreshAfterCommand(context);
        }
    }
}
