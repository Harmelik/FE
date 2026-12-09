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
            CardSkillTargeting,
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
        private TerrainInfoView terrainInfoView;
        private ThreatArrowPresenter threatArrowPresenter;
        private BattleCardInteractionController cardInteractionController;
        private CardInstance activeSkillCard;
        private readonly List<BattleUnit> previewedSkillTargets = new List<BattleUnit>();
        private BattleUnit previewedForecastAttacker;
        private BattleUnit previewedForecastDefender;
        private BattleUnit hoveredUnit;
        private bool isExternalInputSuspended;

        public event Action<BattleOutcomeResult> BattleEnded;

        public bool CanOpenBattleMenu =>
            !isExternalInputSuspended &&
            (cardInteractionController == null ||
             !cardInteractionController.IsAimingCard) &&
            (battleStatus == BattleStatus.Idle ||
             battleStatus == BattleStatus.UnitSelected);

        public bool IsBusyForCardInteraction =>
            isExternalInputSuspended ||
            (battleStatus != BattleStatus.Idle &&
             battleStatus != BattleStatus.UnitSelected);

        public bool ShouldShowCardHud =>
            !isExternalInputSuspended &&
            (battleStatus == BattleStatus.Idle ||
             battleStatus == BattleStatus.UnitSelected);

        public void BindTerrainInfoView(TerrainInfoView view)
        {
            terrainInfoView = view;
        }

        public void BindCardInteractionController(
            BattleCardInteractionController controller)
        {
            cardInteractionController = controller;
        }

        public void RefreshHoveredUnitInfo(GridCoord? grid)
        {
            RefreshUnitInfo(grid);
        }

        public void CancelForCardTargeting()
        {
            if (curSelectPlayer != null &&
                (battleStatus == BattleStatus.UnitSelected ||
                 battleStatus == BattleStatus.Idle))
            {
                CancelCurrentSelection();
            }
        }

        public void SelectUnitForStagedSkill(BattleUnit unit)
        {
            if (unit == null || !CanHandleGridInput())
            {
                return;
            }

            OnClickPlayer(unit);
        }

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
            if (cardInteractionController != null &&
                cardInteractionController.IsAimingCard &&
                !isExternalInputSuspended)
            {
                cardInteractionController.TryHandleGridClick(grid);
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                HandleCardSkillTargetClick(grid);
                return;
            }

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
            HideHoverInfoPanels();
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
            ApplyForecastHealthPreviews(forecast, curSelectPlayer, target);
        }

        private void OnQPressed()
        {
            if ((battleStatus != BattleStatus.BattleForecast &&
                 battleStatus != BattleStatus.CardSkillTargeting) ||
                !targetSelection.HasTargets)
            {
                return;
            }

            targetSelection.SelectPrevious();
            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                RefreshCurrentCardSkillTarget();
            }
            else
            {
                RefreshCurrentTarget();
            }
        }

        private void OnEPressed()
        {
            if ((battleStatus != BattleStatus.BattleForecast &&
                 battleStatus != BattleStatus.CardSkillTargeting) ||
                !targetSelection.HasTargets)
            {
                return;
            }

            targetSelection.SelectNext();
            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                RefreshCurrentCardSkillTarget();
            }
            else
            {
                RefreshCurrentTarget();
            }
        }

        private void OnEscapePressed()
        {
            if (cardInteractionController != null &&
                cardInteractionController.IsAimingCard)
            {
                cardInteractionController.CancelCardAiming();
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                ReturnToActionMenuFromCardSkill();
                return;
            }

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

            ClearForecastHealthPreviews();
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
            ClearForecastHealthPreviews();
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

            string skillLabel = null;
            bool canUseSkill = false;
            Action skillAction = null;

            if (cardInteractionController != null &&
                cardInteractionController.TryGetStagedSkillForUnit(
                    selectedUnit,
                    destination,
                    out CardInstance stagedCard,
                    out List<BattleUnit> skillTargets))
            {
                skillLabel = stagedCard.Profile.DisplayName;
                canUseSkill = skillTargets.Count > 0;
                if (canUseSkill)
                {
                    CardInstance capturedCard = stagedCard;
                    List<BattleUnit> capturedTargets = skillTargets;
                    skillAction = () => BeginCardSkillTargeting(
                        selectedUnit,
                        capturedCard,
                        capturedTargets);
                }
            }

            ChangeState(BattleStatus.ActionMenu);
            actionMenuView.Show(
                selectedUnit,
                canAttack,
                attackAction,
                () => CommitMoveAndWait(
                    selectedUnit,
                    selectedUnitView,
                    destination),
                CancelMovePreview,
                skillLabel,
                canUseSkill,
                skillAction);
        }

        private void BeginCardSkillTargeting(
            BattleUnit caster,
            CardInstance card,
            List<BattleUnit> targets)
        {
            if (caster == null || card == null || targets == null || targets.Count == 0)
            {
                return;
            }

            actionMenuView.Hide();
            ClearHoveredUnitRange();
            battlePath?.HidePath();
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();

            activeSkillCard = card;
            targetSelection.Begin(targets, null);
            ChangeState(BattleStatus.CardSkillTargeting);
            RefreshCurrentCardSkillTarget();
        }

        private void RefreshCurrentCardSkillTarget()
        {
            ClearPreviewedSkillTargetHealth();

            if (battleStatus != BattleStatus.CardSkillTargeting ||
                curSelectPlayer == null ||
                activeSkillCard == null ||
                !targetSelection.HasTargets)
            {
                resultView.Hide();
                return;
            }

            BattleUnit target = targetSelection.ActiveTarget;
            if (target == null)
            {
                resultView.Hide();
                return;
            }

            if (!CardTargetQuery.TryCalculateSkillCombatForecast(
                    context,
                    activeSkillCard.Profile,
                    curSelectPlayer,
                    target.CurGrid,
                    previewGrid,
                    out CombatForecastResult forecast,
                    out BattleUnit primaryTarget,
                    out List<BattleUnit> affectedEnemies))
            {
                resultView.Hide();
                return;
            }

            gridMapView.SetAttackTargets(targetSelection.Targets, primaryTarget.Id);
            resultView.Show(
                forecast,
                curSelectPlayer,
                primaryTarget,
                activeSkillCard.Profile.DisplayName,
                Math.Max(0, affectedEnemies.Count - 1));

            for (int i = 0; i < affectedEnemies.Count; i++)
            {
                BattleUnit affected = affectedEnemies[i];
                int affectedDamage = CardTargetQuery.PreviewMagicSkillDamage(
                    context,
                    activeSkillCard.Profile,
                    curSelectPlayer,
                    affected,
                    previewGrid);
                if (battleUnitsViewController.TryGetUnitViewById(
                        affected.Id,
                        out BattleUnitView affectedView))
                {
                    affectedView.ShowDamagePreview(affectedDamage);
                    previewedSkillTargets.Add(affected);
                }
            }

            cardInteractionController?.ShowSkillTargetPrompt(
                activeSkillCard.Profile.DisplayName,
                forecast.AttackerForecast.Damage,
                affectedEnemies.Count);
        }

        private void OnConfirmCardSkillPressed()
        {
            if (battleStatus != BattleStatus.CardSkillTargeting ||
                curSelectPlayer == null ||
                activeSkillCard == null ||
                targetSelection.ActiveTarget == null ||
                !previewGrid.HasValue)
            {
                return;
            }

            BattleUnit caster = curSelectPlayer;
            BattleUnit target = targetSelection.ActiveTarget;
            CardInstance skillCard = activeSkillCard;
            GridCoord destination = previewGrid.Value;

            ClearPreviewedSkillTargetHealth();
            gridMapView.ClearAttackTargets();
            gridMapView.ClearCardHighlights();
            resultView.Hide();
            HideHoverInfoPanels();
            cardInteractionController?.HidePrompt();
            ChangeState(BattleStatus.ResolvingCombat);

            BattleCommandResult result = commandProcessor.Execute(
                new PlayCardCommand(
                    skillCard.InstanceId,
                    CardPlayTarget.ForUnit(target.Id, caster.Id, destination)));

            if (!result.IsSuccess || !result.CardPlayResult.HasValue)
            {
                Debug.LogError(result.ErrorMessage);
                ReturnToActionMenuFromCardSkill();
                return;
            }

            activeSkillCard = null;
            cardInteractionController?.ClearStagedCard();

            battleUnitsViewController.TryGetUnitViewById(caster.Id, out var casterView);
            battleUnitsViewController.TryGetUnitViewById(target.Id, out var targetView);
            if (targetView == null)
            {
                battleUnitsViewController.RefreshAfterCommand(context);
                ClearInactiveEnemySelections();
                ClearAllSelectionStatus(caster);
                if (result.BattleOutcome.HasValue)
                {
                    EnterBattleEnded(result.BattleOutcome.Value);
                }

                return;
            }

            combatPresentationController.StartCoroutine(
                combatPresentationController.PlayCardSkillRoutine(
                    casterView,
                    targetView,
                    result.CardPlayResult.Value,
                    destination,
                    () => OnCardSkillPresentationCompleted(
                        caster,
                        target,
                        destination,
                        result.BattleOutcome)));
        }

        private void OnCardSkillPresentationCompleted(
            BattleUnit caster,
            BattleUnit target,
            GridCoord destination,
            BattleOutcomeResult? battleOutcome)
        {
            if (battleStatus != BattleStatus.ResolvingCombat ||
                !ReferenceEquals(curSelectPlayer, caster) ||
                !ReferenceEquals(targetSelection.ActiveTarget, target) ||
                previewGrid != destination)
            {
                return;
            }

            battleUnitsViewController.RefreshAfterCommand(context);
            ClearInactiveEnemySelections();
            ClearAllSelectionStatus(caster);

            if (battleOutcome.HasValue)
            {
                EnterBattleEnded(battleOutcome.Value);
            }
        }

        private void ReturnToActionMenuFromCardSkill()
        {
            ClearPreviewedSkillTargetHealth();
            activeSkillCard = null;
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            HideHoverInfoPanels();
            cardInteractionController?.HidePrompt();

            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                HashSet<GridCoord> exactAttackRange =
                    AttackRangeQuery.TryCalculateAttackRangesByGrid(
                        curSelectPlayer,
                        context.Map,
                        previewGrid.Value);
                List<BattleUnit> attackTargets = exactAttackRange != null
                    ? AttackTargetQuery.FindTargetsInRange(
                        context,
                        curSelectPlayer,
                        exactAttackRange)
                    : new List<BattleUnit>();
                targetSelection.Begin(attackTargets, null);
            }
            else
            {
                targetSelection.Clear();
            }

            ShowMoveActionMenu();
        }

        private void ClearPreviewedSkillTargetHealth()
        {
            for (int i = 0; i < previewedSkillTargets.Count; i++)
            {
                BattleUnit trackedUnit = previewedSkillTargets[i];
                if (trackedUnit != null &&
                    battleUnitsViewController != null &&
                    battleUnitsViewController.TryGetUnitViewById(
                        trackedUnit.Id,
                        out BattleUnitView unitView))
                {
                    unitView.ClearHealthPreview();
                }
            }

            previewedSkillTargets.Clear();
        }

        private void ApplyForecastHealthPreviews(
            CombatForecastResult forecast,
            BattleUnit attacker,
            BattleUnit defender)
        {
            ClearForecastHealthPreviews();

            if (defender != null &&
                forecast.TotalAttackerRawDamage > 0 &&
                battleUnitsViewController.TryGetUnitViewById(
                    defender.Id,
                    out BattleUnitView defenderView))
            {
                defenderView.ShowDamagePreview(forecast.TotalAttackerRawDamage);
                previewedForecastDefender = defender;
            }

            if (attacker != null &&
                forecast.CanCounter &&
                !forecast.DefenderForecast.IsDefeatedAfterForecast &&
                forecast.TotalDefenderRawDamage > 0 &&
                battleUnitsViewController.TryGetUnitViewById(
                    attacker.Id,
                    out BattleUnitView attackerView))
            {
                attackerView.ShowDamagePreview(forecast.TotalDefenderRawDamage);
                previewedForecastAttacker = attacker;
            }
        }

        private void ClearForecastHealthPreviews()
        {
            ClearUnitHealthPreview(ref previewedForecastDefender);
            ClearUnitHealthPreview(ref previewedForecastAttacker);
        }

        private void ClearUnitHealthPreview(ref BattleUnit trackedUnit)
        {
            if (trackedUnit == null)
            {
                return;
            }

            if (battleUnitsViewController != null &&
                battleUnitsViewController.TryGetUnitViewById(
                    trackedUnit.Id,
                    out BattleUnitView unitView))
            {
                unitView.ClearHealthPreview();
            }

            trackedUnit = null;
        }

        private void RefreshStagedDestinationHighlights(BattleUnit unit)
        {
            if (cardInteractionController == null || unit == null)
            {
                gridMapView.ClearCardHighlights();
                return;
            }

            List<GridCoord> destinations =
                cardInteractionController.GetStagedCastableDestinations(unit);
            if (destinations.Count > 0)
            {
                gridMapView.SetCardHighlights(
                    destinations,
                    new Color(1f, 0.82f, 0.28f, 0.72f));
            }
            else
            {
                gridMapView.ClearCardHighlights();
            }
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
            HideHoverInfoPanels();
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
            RefreshStagedDestinationHighlights(unit);
            ChangeState(BattleStatus.UnitSelected);
        }

        private void OnCancelRequested()
        {
            if (isExternalInputSuspended)
            {
                return;
            }

            if (cardInteractionController != null &&
                cardInteractionController.IsAimingCard)
            {
                cardInteractionController.CancelCardAiming();
                return;
            }

            switch (battleStatus)
            {
                case BattleStatus.Idle:
                    if (cardInteractionController != null &&
                        cardInteractionController.StagedCard != null)
                    {
                        cardInteractionController.ClearStagedCard();
                        gridMapView.ClearCardHighlights();
                        cardInteractionController.HidePrompt();
                    }
                    break;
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
                case BattleStatus.CardSkillTargeting:
                    ReturnToActionMenuFromCardSkill();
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

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                OnConfirmCardSkillPressed();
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
            if ((battleStatus != BattleStatus.BattleForecast &&
                 battleStatus != BattleStatus.CardSkillTargeting) ||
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
            if ((cardInteractionController != null &&
                 cardInteractionController.IsAimingCard) ||
                battleStatus == BattleStatus.BattleForecast ||
                battleStatus == BattleStatus.CardSkillTargeting)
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
            HideHoverInfoPanels();
            ClearAllSelectionStatus(unit);
        }

        private void ClearAllSelectionStatus(BattleUnit unit)
        {
            ClearPreviewedSkillTargetHealth();
            ClearForecastHealthPreviews();
            activeSkillCard = null;
            curSelectPlayer = null;
            curMovementRange = null;
            gridMapView.SetOffMovement(unit.Id);
            gridMapView.SetOffAttackRange(unit.Id);
            gridMapView.ClearCardHighlights();
            gridMapView.ClearSelected();
            battlePath.HidePath();
            ChangeState(BattleStatus.Idle);
            previewGrid = null;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            actionMenuView.Hide();
            cardInteractionController?.HidePrompt();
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
                RefreshStagedDestinationHighlights(unit);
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
            ClearPreviewedSkillTargetHealth();
            ClearForecastHealthPreviews();
            activeSkillCard = null;
            curSelectPlayer = null;
            curMovementRange = null;
            previewGrid = null;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            gridMapView.ClearCardHighlights();
            gridMapView.ClearHovered();
            gridMapView.ClearSelected();
            battlePath.HidePath();
            threatArrowPresenter?.Hide();
            resultView.Hide();
            actionMenuView.Hide();
            HideHoverInfoPanels();
            cardInteractionController?.HidePrompt();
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
            HideHoverInfoPanels();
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
                HideHoverInfoPanels();
                return;
            }

            if (cardInteractionController != null &&
                cardInteractionController.IsAimingCard)
            {
                threatArrowPresenter?.Hide();
                ClearHoveredUnitRange();
                battlePath?.HidePath();
                cardInteractionController.HandleHoverGrid(grid);
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                threatArrowPresenter?.Hide();
                HandleCardSkillTargetHover(grid);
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

        private void HandleCardSkillTargetHover(GridCoord? grid)
        {
            RefreshUnitInfo(grid);

            if (!grid.HasValue)
            {
                targetSelection.ClearHover();
                return;
            }

            BattleUnit target = context.Units.GetUnitByGrid(grid.Value);
            if (!targetSelection.TryHover(target))
            {
                return;
            }

            RefreshCurrentCardSkillTarget();
        }

        private void HandleCardSkillTargetClick(GridCoord grid)
        {
            if (isExternalInputSuspended)
            {
                return;
            }

            BattleUnit target = context.Units.GetUnitByGrid(grid);
            if (!targetSelection.TryHover(target))
            {
                return;
            }

            RefreshCurrentCardSkillTarget();
            OnConfirmCardSkillPressed();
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
                HideHoverInfoPanels();
            }

            cardInteractionController?.SetExternalInputSuspended(isSuspended);
            RefreshPointerInputEnabled();
        }

        private void RefreshUnitInfo(GridCoord? grid)
        {
            if (context == null ||
                !grid.HasValue ||
                !context.Map.IsInside(grid.Value))
            {
                HideHoverInfoPanels();
                return;
            }

            GridCoord coord = grid.Value;
            BattleUnit unit = context.Units.GetUnitByGrid(coord);
            bool hasUnitAbove = unit != null && !unit.IsDead && unitInfoView != null;

            if (hasUnitAbove)
            {
                unitInfoView.Show(unit, context.Map);
            }
            else
            {
                unitInfoView?.Hide();
            }

            terrainInfoView?.Show(
                context.Map.GetTerrain(coord),
                hasUnitAbove,
                unitInfoView != null ? unitInfoView.PanelRect : null);
        }

        private void HideHoverInfoPanels()
        {
            unitInfoView?.Hide();
            terrainInfoView?.Hide();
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

            cardInteractionController?.RefreshHud();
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
                battleStatus == BattleStatus.BattleForecast ||
                battleStatus == BattleStatus.CardSkillTargeting;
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
