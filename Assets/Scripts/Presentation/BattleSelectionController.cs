using FE.Core;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 判断点击具体点击的是哪个物体
    /// </summary>
    public class BattleSelectionController:IDisposable
    {
        private enum BattleStatus
        {
            Idle,
            UnitSelected,
            MovePreviewing,
            ActionMenu,
            BattleForecast,
            ResolvingCombat,
            PhaseTransition,
            BattleEnded
        }

        private BattleUnit curSelectPlayer;
        private readonly EnemyRangeSelectionTracker enemyRangeSelection =
            new EnemyRangeSelectionTracker();
        private GridMapView gridMapView;
        private BattleContext context;
        private BattleInputRouter inputRouter;
        private GridCursorController gridCursor;
        private BattleCameraController battleCameraController;
        private BattlePathView battlePath;
        private MovementRange curMovementRange;
        private BattleUnitsViewController battleUnitsViewController;
        private BattleActionMenuView actionMenuView;
        private BattleForecastView resultView;
        private BattleCommandProcessor commandProcessor;
        private GridCoord? previewGrid;
        private readonly BattleTargetSelection targetSelection =
            new BattleTargetSelection();
        private BattleUnitView curOpUnitView;
        private BattleStatus battleStatus;
        private BattleCombatPresentationController combatPresentationController;
        private UnitInfoView unitInfoView;
        private ThreatArrowPresenter threatArrowPresenter;
        private BattleUnit hoveredUnit;
        private bool isExternalInputSuspended;

        public event Action<BattleOutcomeResult> BattleEnded;

        public bool CanOpenBattleMenu =>
            !isExternalInputSuspended &&
            (battleStatus == BattleStatus.Idle ||
             battleStatus == BattleStatus.UnitSelected);

        public void Init(GridMapView mapView, BattleContext context,
            BattleInputRouter battleInputRouter,
            GridCursorController gridCursorController,
            BattleCameraController battleCameraController,
            BattlePathView battlePathView,
            BattleUnitsViewController battleUnitsViewController, BattleActionMenuView actionMenuView,
            BattleCommandProcessor commandProcessor, BattleForecastView resultView,
            BattleCombatPresentationController combatPresentationController,
            UnitInfoView unitInfoView,
            ThreatArrowPresenter threatArrowPresenter)
        {
            if (mapView == null || context == null 
            || battleInputRouter == null || gridCursorController == null
            || battlePathView == null
            || battleUnitsViewController == null || actionMenuView == null
            || commandProcessor == null || resultView == null
            || combatPresentationController == null) return;

            gridMapView = mapView;
            this.context = context;
            battlePath = battlePathView;
            this.battleUnitsViewController = battleUnitsViewController;
            this.actionMenuView = actionMenuView;
            this.commandProcessor = commandProcessor;
            this.combatPresentationController = combatPresentationController;
            this.unitInfoView = unitInfoView;
            this.threatArrowPresenter = threatArrowPresenter;

            if (inputRouter != null)
            {
                inputRouter.SubmitRequested -=
                    OnSubmitRequested;
                inputRouter.CancelRequested -=
                    OnCancelRequested;
                inputRouter.EscapeRequested -=
                    OnEscapeInputRequested;
                inputRouter.NavigationStepRequested -=
                    OnNavigationStepRequested;
                inputRouter.PreviousTargetRequested -=
                    OnQPressed;
                inputRouter.NextTargetRequested -=
                    OnEPressed;
            }

            if (gridCursor != null)
            {
                gridCursor.CursorChanged -=
                    OnHoverChanged;
            }

            inputRouter = battleInputRouter;
            gridCursor = gridCursorController;
            this.battleCameraController =
                battleCameraController;
            gridCursor.CursorChanged += OnHoverChanged;
            inputRouter.SubmitRequested +=
                OnSubmitRequested;
            inputRouter.CancelRequested +=
                OnCancelRequested;
            inputRouter.EscapeRequested +=
                OnEscapeInputRequested;
            inputRouter.NavigationStepRequested +=
                OnNavigationStepRequested;
            inputRouter.PreviousTargetRequested +=
                OnQPressed;
            inputRouter.NextTargetRequested +=
                OnEPressed;

            this.resultView = resultView;
        }

        public void OnClickGrid(GridCoord grid)
        {
            if (battleStatus == BattleStatus.BattleForecast)
            {
                HandleBattleForecastClick(grid);
                return;
            }

            if (!CanHandleGridInput())
            {
                return;
            }

            if (curSelectPlayer == null)
            {
                BattleUnit unit = context.Units.GetUnitByGrid(grid);

                if (unit == null)
                {
                    Debug.Log("点击空地");
                    gridMapView.SetSelected(grid);
                }
                else if (unit.Fac == Faction.Enemy)
                {
                    OnClickEnemies(unit);
                }
                else if (unit.Fac == Faction.Player)
                {
                    OnClickPlayer(unit);
                }
            }
            else
            {
                BattleUnit unitAtTile = context.Units.GetUnitByGrid(grid);

                //点击的不是当前选中的人且是我方的人，切换选中的我方弟子
                if (unitAtTile != null && unitAtTile != curSelectPlayer)
                {
                    if (unitAtTile.Fac == Faction.Player)
                    {
                        OnClickPlayer(unitAtTile);
                    }

                    return;
                }

                if (curMovementRange == null ||
                    !curMovementRange.CanStopAt(grid))
                {
                    return;
                }

                if (!battleUnitsViewController.TryGetUnitViewById(
                        curSelectPlayer.Id,
                        out BattleUnitView unitView))
                {
                    return;
                }

                if (!curMovementRange.TryGetPath(
                        grid,
                        out IReadOnlyList<GridCoord> path))
                {
                    return;
                }

                GridCoord destination = grid;
                BattleUnit selectedUnit = curSelectPlayer;

                previewGrid = destination;
                ChangeState(BattleStatus.MovePreviewing);
                this.curOpUnitView = unitView;
                targetSelection.Clear();
                gridMapView.ClearAttackTargets();
                curMovementRange = null;
                gridMapView.SetOffMovement(selectedUnit.Id);
                gridMapView.SetOffAttackRange(selectedUnit.Id);
                gridMapView.ClearSelected();
                battlePath.HidePath();

                unitView.MoveToPreviewPositionByPath(
                    path,
                    () => OnMovePreviewCompleted(
                        selectedUnit,
                        destination,
                        unitView));
            }
        }

        private void OnMovePreviewCompleted(
            BattleUnit selectedUnit,
            GridCoord destination,
            BattleUnitView unitView)
        {
            if (battleStatus != BattleStatus.MovePreviewing ||
                !ReferenceEquals(curSelectPlayer, selectedUnit) ||
                previewGrid != destination ||
                !ReferenceEquals(curOpUnitView, unitView))
            {
                return;
            }

            HashSet<GridCoord> exactAttackRange =
                AttackRangeQuery.TryCalculateAttackRangesByGrid(
                    selectedUnit,
                    context.Map,
                    destination);

            List<BattleUnit> attackTargets = new List<BattleUnit>();

            if (exactAttackRange != null)
            {
                attackTargets = AttackTargetQuery.FindTargetsInRange(
                    context,
                    selectedUnit,
                    exactAttackRange);
            }

            if (attackTargets.Count > 0)
            {
                gridMapView.SetInAttackRange(
                    exactAttackRange,
                    selectedUnit.Id);
            }

            targetSelection.Begin(attackTargets, null);
            ShowMoveActionMenu();
        }

        private void CommitMoveAndWait(
            BattleUnit unit,
            BattleUnitView unitView,
            GridCoord destination)
        {
            BattleCommandResult result = commandProcessor.Execute(
                new MoveAndWaitCommand(unit.Id, destination));

            if (!result.IsSuccess)
            {
                Debug.LogError(result.ErrorMessage);
            }

            unitView.RefreshToDefaultPosition();
            ClearAllSelectionStatus(unit);
        }

        private void CommitMoveAndAttack(BattleUnit attacker)
        {
            if (attacker == null || !targetSelection.HasTargets)
            {
                return;
            }

            actionMenuView.Hide();
            ClearHoveredUnitRange();
            battlePath?.HidePath();
            unitInfoView?.Hide();
            threatArrowPresenter?.Hide();
            ChangeState(BattleStatus.BattleForecast);
            RefreshCurrentTarget();
        }

        private void RefreshCurrentTarget()
        {
            if (battleStatus != BattleStatus.BattleForecast ||
                curSelectPlayer == null ||
                !targetSelection.HasTargets)
            {
                return;
            }

            BattleUnit target = targetSelection.ActiveTarget;
            if (target == null)
            {
                return;
            }

            if (previewGrid == null ||
                !CombatForecastQuery.TryCalculate(
                    context,
                    curSelectPlayer,
                    target,
                    previewGrid.Value,
                    out CombatForecastResult forecast))
            {
                Debug.LogError(
                    $"Failed to calculate combat forecast for " +
                    $"{curSelectPlayer.Id} and {target.Id}.");
                ReturnToActionMenu();
                return;
            }

            resultView.Show(forecast, curSelectPlayer, target);
            gridMapView.SetAttackTargets(
                targetSelection.Targets,
                target.Id);
        }

        private void OnQPressed()
        {
            if (battleStatus != BattleStatus.BattleForecast ||
                !targetSelection.HasTargets)
            {
                return;
            }

            targetSelection.SelectPrevious();
            RefreshCurrentTarget();
        }

        private void OnEPressed()
        {
            if (battleStatus != BattleStatus.BattleForecast ||
                !targetSelection.HasTargets)
            {
                return;
            }

            targetSelection.SelectNext();
            RefreshCurrentTarget();
        }

        private void OnEscapePressed()
        {
            if (battleStatus != BattleStatus.BattleForecast) return;
            if (curSelectPlayer == null || !targetSelection.HasTargets) return;

            ReturnToActionMenu();
        }

        private void OnConfirmPressed()
        {
            if (battleStatus != BattleStatus.BattleForecast ||
                curSelectPlayer == null ||
                targetSelection.ActiveTarget == null ||
                !previewGrid.HasValue)
            {
                return;
            }

            BattleUnit attacker = curSelectPlayer;
            BattleUnit defender = targetSelection.ActiveTarget;
            GridCoord destination = previewGrid.Value;

            gridMapView.ClearAttackTargets();
            resultView.Hide();
            ChangeState(BattleStatus.ResolvingCombat);
            BattleCommandResult result = commandProcessor.Execute(
                new MoveAndAttackCommand(
                    attacker.Id,
                    defender.Id,
                    destination));

            if (!result.IsSuccess)
            {
                Debug.LogError(result.ErrorMessage);
                ShowMoveActionMenu();
                return;
            }

            battleUnitsViewController.TryGetUnitViewById(attacker.Id, out var attackerView);
            battleUnitsViewController.TryGetUnitViewById(defender.Id, out var defenderView);
            if (attackerView == null || defenderView == null)
            {
                battleUnitsViewController.RefreshAfterCommand(context);
                ClearInactiveEnemySelections();
                ClearAllSelectionStatus(attacker);
                return;
            }

            combatPresentationController.StartCoroutine(
                combatPresentationController.PlayCombatRoutine(
                    attackerView,
                    defenderView,
                    result.AttackResult,
                    () => OnCombatPresentationCompleted(
                        attacker,
                        defender,
                        destination,
                        result.BattleOutcome)));
        }

        private void OnCombatPresentationCompleted(
            BattleUnit attacker,
            BattleUnit defender,
            GridCoord destination,
            BattleOutcomeResult? battleOutcome)
        {
            if (battleStatus != BattleStatus.ResolvingCombat ||
                !ReferenceEquals(curSelectPlayer, attacker) ||
                !ReferenceEquals(targetSelection.ActiveTarget, defender) ||
                previewGrid != destination)
            {
                return;
            }

            battleUnitsViewController.RefreshAfterCommand(context);
            ClearInactiveEnemySelections();
            ClearAllSelectionStatus(attacker);

            if (battleOutcome.HasValue)
            {
                EnterBattleEnded(battleOutcome.Value);
            }
        }

        private void ReturnToActionMenu()
        {
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            ShowMoveActionMenu();
        }

        private void ShowMoveActionMenu()
        {
            if (curSelectPlayer == null ||
                curOpUnitView == null ||
                !previewGrid.HasValue)
            {
                return;
            }

            bool canAttack =
                targetSelection.HasTargets;

            BattleUnit selectedUnit = curSelectPlayer;
            BattleUnitView selectedUnitView = curOpUnitView;
            GridCoord destination = previewGrid.Value;
            Action attackAction = canAttack
                ? (Action)(() => CommitMoveAndAttack(selectedUnit))
                : null;

            ChangeState(BattleStatus.ActionMenu);
            actionMenuView.Show(
                selectedUnit,
                canAttack,
                attackAction,
                () => CommitMoveAndWait(
                    selectedUnit,
                    selectedUnitView,
                    destination),
                CancelMovePreview);
        }

        private void ClearInactiveEnemySelections()
        {
            List<UnitId> inactiveEnemies = null;

            foreach (UnitId enemyId in
                     enemyRangeSelection.CreateSnapshot())
            {
                BattleUnit enemy =
                    context.Units.GetUnitById(enemyId);

                if (enemy != null && !enemy.IsDead)
                {
                    continue;
                }

                inactiveEnemies ??= new List<UnitId>();
                inactiveEnemies.Add(enemyId);
            }

            if (inactiveEnemies == null)
            {
                return;
            }

            foreach (UnitId enemyId in inactiveEnemies)
            {
                enemyRangeSelection.Remove(enemyId);
                gridMapView.SetOffMovement(enemyId);
                gridMapView.SetOffAttackRange(enemyId);
            }
        }

        private void CancelMovePreview()
        {
            if ((battleStatus != BattleStatus.MovePreviewing &&
                 battleStatus != BattleStatus.ActionMenu) ||
                curSelectPlayer == null ||
                curOpUnitView == null)
            {
                return;
            }

            BattleUnit unit = curSelectPlayer;
            BattleUnitView unitView = curOpUnitView;

            actionMenuView.Hide();
            resultView.Hide();
            battlePath.HidePath();
            gridMapView.ClearAttackTargets();
            gridMapView.SetOffMovement(unit.Id);
            gridMapView.SetOffAttackRange(unit.Id);
            gridMapView.ClearSelected();
            targetSelection.Clear();
            threatArrowPresenter?.Hide();
            ClearHoveredUnitRange();
            unitInfoView?.Hide();
            unitView.RefreshToDefaultPosition();

            previewGrid = null;
            curOpUnitView = null;

            if (!MovementQuery.TryCalculate(
                    unit,
                    context.Map,
                    context.Units,
                    out MovementRange movement))
            {
                ClearAllSelectionStatus(unit);
                return;
            }

            HashSet<GridCoord> attackRange =
                AttackRangeQuery.CalculateCoverage(
                    unit,
                    context.Map,
                    movement);
            if (attackRange == null)
            {
                ClearAllSelectionStatus(unit);
                return;
            }

            curMovementRange = movement;
            gridMapView.SetInMovement(movement, unit.Id);
            gridMapView.SetInAttackRange(attackRange, unit.Id);
            gridMapView.SetSelected(unit.CurGrid);
            ChangeState(BattleStatus.UnitSelected);
        }

        private void OnCancelRequested()
        {
            if (isExternalInputSuspended)
            {
                return;
            }

            switch (battleStatus)
            {
                case BattleStatus.UnitSelected:
                    CancelCurrentSelection();
                    break;
                case BattleStatus.MovePreviewing:
                case BattleStatus.ActionMenu:
                    CancelMovePreview();
                    break;
                case BattleStatus.BattleForecast:
                    ReturnToActionMenu();
                    break;
            }
        }

        private void OnSubmitRequested()
        {
            if (isExternalInputSuspended)
            {
                return;
            }

            if (battleStatus == BattleStatus.BattleForecast)
            {
                OnConfirmPressed();
                return;
            }

            if (!CanHandleGridInput() ||
                gridCursor == null ||
                !gridCursor.CurrentGrid.HasValue)
            {
                return;
            }

            OnClickGrid(gridCursor.CurrentGrid.Value);
        }

        private void OnNavigationStepRequested(
            GridDirection direction)
        {
            if (battleStatus != BattleStatus.BattleForecast ||
                isExternalInputSuspended)
            {
                return;
            }

            if (direction == GridDirection.Left)
            {
                OnQPressed();
            }
            else if (direction == GridDirection.Right)
            {
                OnEPressed();
            }
        }

        private void OnEscapeInputRequested()
        {
            if (battleStatus == BattleStatus.BattleForecast)
            {
                OnEscapePressed();
            }
        }

        private void CancelCurrentSelection()
        {
            if (curSelectPlayer == null)
            {
                return;
            }

            BattleUnit unit = curSelectPlayer;
            battlePath.HidePath();
            threatArrowPresenter?.Hide();
            ClearHoveredUnitRange();
            unitInfoView?.Hide();
            ClearAllSelectionStatus(unit);
        }

        private void ClearAllSelectionStatus(BattleUnit unit)
        {
            curSelectPlayer = null;
            curMovementRange = null;
            gridMapView.SetOffMovement(unit.Id);
            gridMapView.SetOffAttackRange(unit.Id);
            gridMapView.ClearSelected();
            battlePath.HidePath();
            ChangeState(BattleStatus.Idle);
            previewGrid = null;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            actionMenuView.Hide();
            battleUnitsViewController.RefreshActionStates(context);
        }

        public void OnClickPlayer(BattleUnit unit)
        {
            if (unit == null ||
                unit.IsDead ||
                unit.Fac != Faction.Player ||
                !context.Turns.CanUnitAct(unit))
            {
                return;
            }

            ClearHoveredUnitRange();
            
            ////点击正在操作中的弟子，取消该弟子的当前选择
            //if (unit == curSelectPlayer)
            //{
            //    ClearAllSelectionStatus(unit);
            //}
            //else
            //{
                if(curSelectPlayer != null && curSelectPlayer != unit)
                {
                    ClearAllSelectionStatus(curSelectPlayer);
                }
                if (!MovementQuery.TryCalculate(unit, context.Map,
                        context.Units, out var result))
                {
                    if(curSelectPlayer != null) ClearAllSelectionStatus(curSelectPlayer);
                    return;
                }

                var range = AttackRangeQuery.CalculateCoverage(unit, context.Map, result);
                if (range == null) return;

                ChangeState(BattleStatus.UnitSelected);
                gridMapView.SetInMovement(result, unit.Id);
                gridMapView.SetInAttackRange(range,unit.Id);
                gridMapView.SetSelected(unit.CurGrid);
                curMovementRange = result;

                curSelectPlayer = unit;
            //}
        }

        public void OnClickEnemies(BattleUnit unit)
        {
            if (unit == null || unit.IsDead || unit.Fac != Faction.Enemy) return;

            ClearHoveredUnitRange();
            bool isTracked = enemyRangeSelection.Toggle(unit.Id);

            if (!isTracked)
            {
                gridMapView.SetOffMovement(unit.Id);
                gridMapView.SetOffAttackRange(unit.Id);
            }
            else
            {
                if (!MovementQuery.TryCalculate(unit, context.Map, context.Units, out var result1))
                {
                    enemyRangeSelection.Remove(unit.Id);
                    gridMapView.SetOffMovement(unit.Id);
                    gridMapView.SetOffAttackRange(unit.Id);
                    return;
                }
                var range = AttackRangeQuery.CalculateCoverage(unit, context.Map, result1);
                if(range == null) return;

                gridMapView.SetInMovement(result1, unit.Id);
                gridMapView.SetInAttackRange(range, unit.Id);
            }
        }

        public void RefreshAfterRewind(BattleContext context)
        {
            if (context == null)
            {
                return;
            }

            foreach (UnitId enemyId in
                     enemyRangeSelection.CreateSnapshot())
            {
                gridMapView.SetOffMovement(enemyId);
                gridMapView.SetOffAttackRange(enemyId);
            }

            enemyRangeSelection.Clear();

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                gridMapView.SetOffMovement(unit.Id);
                gridMapView.SetOffAttackRange(unit.Id);
                gridMapView.SetOffHoverMovement(unit.Id);
                gridMapView.SetOffHoverAttackRange(unit.Id);
            }

            curOpUnitView?.RefreshToDefaultPosition();
            curSelectPlayer = null;
            curMovementRange = null;
            previewGrid = null;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            gridMapView.ClearHovered();
            gridMapView.ClearSelected();
            battlePath.HidePath();
            threatArrowPresenter?.Hide();
            resultView.Hide();
            actionMenuView.Hide();
            unitInfoView?.Hide();
            ChangeState(BattleStatus.Idle);
        }

        public bool TryBeginPhaseTransition()
        {
            if (battleStatus != BattleStatus.Idle &&
                battleStatus != BattleStatus.UnitSelected)
            {
                return false;
            }

            if (curSelectPlayer != null)
            {
                ClearAllSelectionStatus(curSelectPlayer);
            }

            HideEnemyRangeVisuals();
            threatArrowPresenter?.Hide();
            ChangeState(BattleStatus.PhaseTransition);
            return true;
        }

        public void CompletePhaseTransition()
        {
            if (battleStatus != BattleStatus.PhaseTransition)
            {
                return;
            }

            ChangeState(BattleStatus.Idle);

            if (context.Turns.CurrentPhase == BattlePhase.PlayerPhase)
            {
                RestoreTrackedEnemyRanges();
            }

            battleUnitsViewController.RefreshActionStates(context);
        }

        public void EnterBattleEnded(BattleOutcomeResult outcome)
        {
            if (battleStatus == BattleStatus.BattleEnded)
            {
                return;
            }

            if (curSelectPlayer != null)
            {
                ClearAllSelectionStatus(curSelectPlayer);
            }
            else
            {
                gridMapView.ClearSelected();
                battlePath.HidePath();
                curMovementRange = null;
                previewGrid = null;
                targetSelection.Clear();
                gridMapView.ClearAttackTargets();
                resultView.Hide();
                actionMenuView.Hide();
            }

            ClearEnemySelections();
            ClearHoveredUnitRange();
            unitInfoView?.Hide();
            threatArrowPresenter?.Hide();
            ChangeState(BattleStatus.BattleEnded);
            inputRouter?.SetWorldInputEnabled(false);
            gridCursor?.SetNavigationEnabled(false);
            battleUnitsViewController.RefreshActionStates(context);
            BattleEnded?.Invoke(outcome);
        }

        public void OnHoverChanged(GridCoord? grid)
        {
            if (isExternalInputSuspended ||
                battleStatus == BattleStatus.PhaseTransition ||
                battleStatus == BattleStatus.ResolvingCombat ||
                battleStatus == BattleStatus.BattleEnded)
            {
                threatArrowPresenter?.Hide();
                ClearHoveredUnitRange();
                battlePath?.HidePath();
                unitInfoView?.Hide();
                return;
            }

            if (battleStatus == BattleStatus.BattleForecast)
            {
                threatArrowPresenter?.Hide();
                HandleBattleForecastHover(grid);
                return;
            }

            BattleUnit unitAtGrid = grid.HasValue
                ? context.Units.GetUnitByGrid(grid.Value)
                : null;

            bool isHoveringEnemy =
                unitAtGrid != null &&
                unitAtGrid.Fac == Faction.Enemy;

            if (grid.HasValue &&
                !isHoveringEnemy &&
                battleStatus == BattleStatus.UnitSelected)
            {
                threatArrowPresenter?.ShowForGrid(
                    context,
                    grid.Value);
            }
            else
            {
                threatArrowPresenter?.Hide();
            }

            RefreshUnitInfo(grid);

            UpdateHoveredUnitRange(unitAtGrid);

            if (battleStatus != BattleStatus.UnitSelected ||
                battlePath == null ||
                curSelectPlayer == null ||
                curMovementRange == null ||
                !grid.HasValue)
            {
                battlePath?.HidePath();
                return;
            }

            if (!curMovementRange.TryGetPath(grid.Value, out var path))
            {
                battlePath?.HidePath();
                return;
            }

            battlePath.ShowPath(path);
        }

        private void HandleBattleForecastHover(GridCoord? grid)
        {
            if (!grid.HasValue)
            {
                targetSelection.ClearHover();
                return;
            }

            BattleUnit target =
                context.Units.GetUnitByGrid(grid.Value);

            if (!targetSelection.TryHover(target))
            {
                return;
            }

            RefreshCurrentTarget();
        }

        private void HandleBattleForecastClick(GridCoord grid)
        {
            if (isExternalInputSuspended)
            {
                return;
            }

            BattleUnit target =
                context.Units.GetUnitByGrid(grid);

            if (!targetSelection.TryHover(target))
            {
                return;
            }

            RefreshCurrentTarget();
            OnConfirmPressed();
        }

        public void SetExternalInputSuspended(bool isSuspended)
        {
            if (isExternalInputSuspended == isSuspended)
            {
                return;
            }

            isExternalInputSuspended = isSuspended;

            if (isSuspended)
            {
                threatArrowPresenter?.Hide();
                ClearHoveredUnitRange();
                battlePath?.HidePath();
                unitInfoView?.Hide();
            }

            RefreshPointerInputEnabled();
        }

        private void RefreshUnitInfo(GridCoord? grid)
        {
            if (unitInfoView == null)
            {
                return;
            }

            if (!grid.HasValue)
            {
                unitInfoView.Hide();
                return;
            }

            BattleUnit unit =
                context.Units.GetUnitByGrid(grid.Value);

            if (unit == null)
            {
                unitInfoView.Hide();
                return;
            }

            unitInfoView.Show(unit, context.Map);
        }

        private bool CanHandleGridInput()
        {
            return !isExternalInputSuspended &&
                   (battleStatus == BattleStatus.Idle ||
                    battleStatus == BattleStatus.UnitSelected);
        }

        private void ChangeState(BattleStatus next)
        {
            battleStatus = next;

            if (inputRouter != null)
            {
                RefreshPointerInputEnabled();
            }
        }

        private void ClearEnemySelections()
        {
            foreach (UnitId enemyId in
                     enemyRangeSelection.CreateSnapshot())
            {
                gridMapView.SetOffMovement(enemyId);
                gridMapView.SetOffAttackRange(enemyId);
            }

            enemyRangeSelection.Clear();
        }

        private void HideEnemyRangeVisuals()
        {
            foreach (UnitId enemyId in
                     enemyRangeSelection.CreateSnapshot())
            {
                gridMapView.SetOffMovement(enemyId);
                gridMapView.SetOffAttackRange(enemyId);
            }

        }

        private void RestoreTrackedEnemyRanges()
        {
            foreach (UnitId enemyId in
                     enemyRangeSelection.CreateSnapshot())
            {
                BattleUnit enemy =
                    context.Units.GetUnitById(enemyId);

                if (enemy == null || enemy.IsDead)
                {
                    enemyRangeSelection.Remove(enemyId);
                    gridMapView.SetOffMovement(enemyId);
                    gridMapView.SetOffAttackRange(enemyId);
                    continue;
                }

                if (!MovementQuery.TryCalculate(
                        enemy,
                        context.Map,
                        context.Units,
                        out MovementRange movement))
                {
                    enemyRangeSelection.Remove(enemyId);
                    gridMapView.SetOffMovement(enemyId);
                    gridMapView.SetOffAttackRange(enemyId);
                    continue;
                }

                HashSet<GridCoord> attackRange =
                    AttackRangeQuery.CalculateCoverage(
                        enemy,
                        context.Map,
                        movement);
                gridMapView.SetInMovement(movement, enemyId);
                gridMapView.SetInAttackRange(
                    attackRange,
                    enemyId);
            }

        }

        private void UpdateHoveredUnitRange(BattleUnit unit)
        {
            if (ReferenceEquals(hoveredUnit, unit))
            {
                return;
            }

            ClearHoveredUnitRange();
            hoveredUnit = unit;

            if (hoveredUnit == null ||
                hoveredUnit.IsDead ||
                ReferenceEquals(hoveredUnit, curSelectPlayer) ||
                enemyRangeSelection.IsTracked(hoveredUnit.Id))
            {
                hoveredUnit = null;
                return;
            }

            if (!MovementQuery.TryCalculate(
                    hoveredUnit,
                    context.Map,
                    context.Units,
                    out MovementRange movement))
            {
                hoveredUnit = null;
                return;
            }

            HashSet<GridCoord> attackRange =
                AttackRangeQuery.CalculateCoverage(
                    hoveredUnit,
                    context.Map,
                    movement);
            gridMapView.SetInHoverMovement(
                movement,
                hoveredUnit.Id);
            gridMapView.SetInHoverAttackRange(
                attackRange,
                hoveredUnit.Id);
        }

        private void ClearHoveredUnitRange()
        {
            if (hoveredUnit == null)
            {
                return;
            }

            UnitId unitId = hoveredUnit.Id;
            gridMapView.SetOffHoverMovement(unitId);
            gridMapView.SetOffHoverAttackRange(unitId);
            hoveredUnit = null;
        }

        private void RefreshPointerInputEnabled()
        {
            if (inputRouter == null ||
                gridCursor == null)
            {
                return;
            }

            bool isPlayable =
                battleStatus == BattleStatus.Idle ||
                battleStatus == BattleStatus.UnitSelected ||
                battleStatus == BattleStatus.BattleForecast;
            bool isEnabled =
                isPlayable && !isExternalInputSuspended;
            inputRouter.SetWorldInputEnabled(isEnabled);
            gridCursor.SetNavigationEnabled(
                isEnabled &&
                (battleStatus == BattleStatus.Idle ||
                 battleStatus == BattleStatus.UnitSelected));
            battleCameraController?.SetInputEnabled(
                isEnabled &&
                (battleStatus == BattleStatus.Idle ||
                 battleStatus == BattleStatus.UnitSelected));
        }

        public void Dispose()
        {
            if (inputRouter != null)
            {
                inputRouter.SubmitRequested -=
                    OnSubmitRequested;
                inputRouter.CancelRequested -=
                    OnCancelRequested;
                inputRouter.EscapeRequested -=
                    OnEscapeInputRequested;
                inputRouter.NavigationStepRequested -=
                    OnNavigationStepRequested;
                inputRouter.PreviousTargetRequested -=
                    OnQPressed;
                inputRouter.NextTargetRequested -=
                    OnEPressed;
                inputRouter.SetWorldInputEnabled(true);
            }

            if (gridCursor != null)
            {
                gridCursor.CursorChanged -=
                    OnHoverChanged;
            }

            if (battlePath != null)
            {
                battlePath.HidePath();
            }

            threatArrowPresenter?.Hide();

            if (resultView != null)
            {
                resultView.Hide();
            }

        }
    }
}
