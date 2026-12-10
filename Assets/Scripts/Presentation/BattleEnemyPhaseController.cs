using System.Collections;
using System.Collections.Generic;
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
        private IEnemyActionProvider actionProvider;
        private BattleCameraController cameraController;

        public BattleOutcomeResult? BattleOutcome { get; private set; }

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
            IEnemyActionProvider actionProvider)
        {
            this.context = context;
            this.commandProcessor = commandProcessor;
            this.gridMapView = gridMapView;
            this.gridGeometry = gridGeometry;
            this.unitsViewController = unitsViewController;
            this.combatPresentation = combatPresentation;
            this.debugView = debugView;
            this.actionProvider = actionProvider;
        }

        public IEnumerator PlayEnemyPhaseRoutine()
        {
            BattleOutcome = null;
            var enemyIds = new List<UnitId>();

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unit.IsDead && unit.Fac == Faction.Enemy)
                {
                    enemyIds.Add(unit.Id);
                }
            }

            foreach (UnitId enemyId in enemyIds)
            {
                BattleUnit enemy =
                    context.Units.GetUnitById(enemyId);

                if (enemy == null ||
                    enemy.IsDead ||
                    !context.Turns.CanUnitAct(enemy))
                {
                    continue;
                }

                yield return ExecuteEnemyAction(enemy);

                if (BattleOutcome.HasValue)
                {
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

        private IEnumerator ExecuteEnemyAction(BattleUnit enemy)
        {
            EnemyActionPlan plan;
            bool planned;

            using (PlanMarker.Auto())
            {
                planned = actionProvider.TryPlan(
                    context,
                    enemy,
                    out plan);
            }

            if (!planned)
            {
                yield return ExecuteWaitFallback(enemy);
                yield break;
            }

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

            Vector3 destinationPosition =
                gridGeometry.GetCellCenter(plan.Destination);

            if (targetView != null)
            {
                debugView?.SetPlan(
                    enemyView.transform.position,
                    destinationPosition,
                    targetView.transform.position);
            }
            else
            {
                debugView?.SetPlan(
                    enemyView.transform.position,
                    destinationPosition);
            }

            Debug.Log(
                $"[EnemyAI] Unit={enemy.Id} " +
                $"Action={plan.ActionType} " +
                $"Destination={plan.Destination} " +
                $"Target={plan.TargetUnitId} " +
                $"Score={plan.Score} " +
                $"ExpectedDamage={plan.ExpectedDamage} " +
                $"CanKill={plan.CanKill} " +
                $"CounterDamage={plan.ExpectedCounterDamage}");

            gridMapView.SetSelected(plan.Destination);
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

            yield return enemyView.MoveToPositionByPathRoutine(path, enemyMoveStepDuration);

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

                result = commandProcessor.Execute(
                    new MoveAndAttackCommand(
                        enemy.Id,
                        target.Id,
                        plan.Destination));

                if (result.BattleOutcome.HasValue)
                {
                    BattleOutcome = result.BattleOutcome;
                }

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
            }
            else
            {
                result = commandProcessor.Execute(
                    new MoveAndWaitCommand(
                        enemy.Id,
                        plan.Destination));

                if (result.BattleOutcome.HasValue)
                {
                    BattleOutcome = result.BattleOutcome;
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

            cameraController?.ClearTrackedTarget();
            unitsViewController.RefreshAfterCommand(context);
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
