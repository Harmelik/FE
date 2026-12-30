using FE.Core;
using FE.Core.Config;
using System.Linq;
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
            WeaponSelect,
            InventoryMenu,
            TradeTarget,
            TradeMenu,
            BattleForecast,
            CardSkillTargeting,
            UnitDetail,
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
        private BattleInventoryView inventoryView;
        private BattleTradeView tradeView;
        private BattleAttackWeaponSelectView attackWeaponSelectView;
        private bool hasCommittedTradeThisAction;
        private readonly List<BattleUnit> pendingTradePartners = new List<BattleUnit>();
        private GridCoord? pendingTradeDestination;
        private BattleUnitDetailView unitDetailView;
        private ThreatArrowPresenter threatArrowPresenter;
        private BattleCardInteractionController cardInteractionController;
        private readonly BattleSkillTargetingController skillTargetingController =
            new BattleSkillTargetingController();
        private readonly List<int> forecastReachableWeaponSlots = new List<int>();
        private int? preMoveEquippedWeaponIndex;
        private int? preWeaponSelectEquippedIndex;
        private bool forecastEnteredFromWeaponSelect;
        private QuickEngagePlan? pendingQuickEngagePlan;
        private BattleUnit previewedForecastAttacker;
        private BattleUnit previewedForecastDefender;
        private BattleUnit hoveredUnit;
        private BattleUnit inspectedDetailUnit;
        private BattleStatus detailReturnStatus;
        private bool isExternalInputSuspended;
        private bool isMulliganInspectOnly;
        private BattleCardHudView mulliganHud;
        private bool isGlobalDangerZoneVisible;

        public event Action<BattleOutcomeResult> BattleEnded;
        public event Action<bool> GlobalDangerZoneChanged;

        public bool IsGlobalDangerZoneVisible => isGlobalDangerZoneVisible;
        internal bool IsResolvingCombat => battleStatus == BattleStatus.ResolvingCombat;
        public bool IsUnitDetailOpen => battleStatus == BattleStatus.UnitDetail;

        public bool CanOpenBattleMenu =>
            !isExternalInputSuspended &&
            !isMulliganInspectOnly &&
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

        public void BindInventoryView(BattleInventoryView view)
        {
            inventoryView = view;
        }

        public void BindTradeView(BattleTradeView view)
        {
            tradeView = view;
        }

        public void BindAttackWeaponSelectView(BattleAttackWeaponSelectView view)
        {
            attackWeaponSelectView = view;
        }

        public void BindUnitDetailView(BattleUnitDetailView view)
        {
            unitDetailView = view;
        }

        public void BindCardInteractionController(
            BattleCardInteractionController controller)
        {
            cardInteractionController = controller;
            skillTargetingController.Bind(
                context,
                gridMapView,
                battleUnitsViewController,
                resultView,
                cardInteractionController);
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

            this.gridMapView = mapView;
            this.context = context;
            this.battlePath = battlePathView;
            this.battleUnitsViewController = battleUnitsViewController;
            this.actionMenuView = actionMenuView;
            if (this.commandProcessor != null)
            {
                this.commandProcessor.StateChanged -= OnProcessorStateChanged;
            }

            this.commandProcessor = commandProcessor;
            this.commandProcessor.StateChanged += OnProcessorStateChanged;
            this.combatPresentationController = combatPresentationController;
            this.unitInfoView = unitInfoView;
            this.threatArrowPresenter = threatArrowPresenter;
            isMulliganInspectOnly = false;
            pendingTradePartners.Clear();
            pendingTradeDestination = null;
            skillTargetingController.Bind(
                context,
                gridMapView,
                battleUnitsViewController,
                resultView,
                cardInteractionController);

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
                inputRouter.CycleUnitRequested -=
                    OnCycleUnitRequested;
                inputRouter.UnitDetailRequested -=
                    OnUnitDetailRequested;
                inputRouter.DangerZoneToggleRequested -=
                    OnDangerZoneToggleRequested;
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
            inputRouter.CycleUnitRequested +=
                OnCycleUnitRequested;
            inputRouter.UnitDetailRequested +=
                OnUnitDetailRequested;
            inputRouter.DangerZoneToggleRequested +=
                OnDangerZoneToggleRequested;

            this.resultView = resultView;
            RefreshGlobalDangerZone();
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

            if (battleStatus == BattleStatus.TradeTarget)
            {
                HandleTradeTargetClick(grid);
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
                    else if (unitAtTile.Fac == Faction.Enemy &&
                             !unitAtTile.IsDead &&
                             curMovementRange != null)
                    {
                        CardProfile stagedSkillProfile =
                            cardInteractionController != null &&
                            cardInteractionController.StagedCasterUnitId == curSelectPlayer.Id &&
                            cardInteractionController.StagedCard != null
                                ? cardInteractionController.StagedCard.Profile
                                : null;

                        if (QuickEngageQuery.TryPlanQuickEngage(
                                context,
                                curSelectPlayer,
                                unitAtTile,
                                curMovementRange,
                                stagedSkillProfile,
                                out QuickEngagePlan engagePlan))
                        {
                            BeginMovePreviewToDestination(
                                curSelectPlayer,
                                engagePlan.Destination,
                                engagePlan);
                        }
                    }

                    return;
                }

                if (curMovementRange == null ||
                    !curMovementRange.CanStopAt(grid))
                {
                    return;
                }

                BeginMovePreviewToDestination(curSelectPlayer, grid);
            }
        }

        private void BeginMovePreviewToDestination(
            BattleUnit selectedUnit,
            GridCoord destination,
            QuickEngagePlan? quickEngage = null)
        {
            if (selectedUnit == null ||
                curMovementRange == null ||
                !curMovementRange.CanStopAt(destination) ||
                !battleUnitsViewController.TryGetUnitViewById(
                    selectedUnit.Id,
                    out BattleUnitView unitView) ||
                !curMovementRange.TryGetPath(
                    destination,
                    out IReadOnlyList<GridCoord> path))
            {
                return;
            }

            preMoveEquippedWeaponIndex = selectedUnit.EquippedWeaponIndex;
            pendingQuickEngagePlan = quickEngage;
            previewPath = path;
            previewGrid = destination;
            ChangeState(BattleStatus.MovePreviewing);
            this.curOpUnitView = unitView;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            gridMapView.ClearPreviewAttackRange();
            gridMapView.ClearCardHighlights();
            curMovementRange = null;
            gridMapView.SetOffMovement(selectedUnit.Id);
            gridMapView.SetOffAttackRange(selectedUnit.Id);
            gridMapView.ClearSelected();
            battlePath.HidePath();
            battleCameraController?.FollowTarget(unitView.transform);

            unitView.MoveToPreviewPositionByPath(
                path,
                () => OnMovePreviewCompleted(
                    selectedUnit,
                    destination,
                    unitView));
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

            battleCameraController?.ClearTrackedTarget();

            QuickEngagePlan? quickPlan = pendingQuickEngagePlan;
            pendingQuickEngagePlan = null;

            if (quickPlan.HasValue &&
                quickPlan.Value.Kind == QuickEngageKind.WeaponAttack &&
                quickPlan.Value.WeaponSlotIndex.HasValue)
            {
                selectedUnit.TryEquipWeaponAt(quickPlan.Value.WeaponSlotIndex.Value);
                RefreshUnitHudView(selectedUnit);
            }

            RefreshPostMoveAttackTargets(selectedUnit, destination);

            if (quickPlan.HasValue)
            {
                BattleUnit targetEnemy = context.Units.GetUnitById(quickPlan.Value.TargetEnemyId);
                if (quickPlan.Value.Kind == QuickEngageKind.StagedCardSkill &&
                    cardInteractionController != null &&
                    cardInteractionController.TryGetStagedSkillForUnit(
                        selectedUnit,
                        destination,
                        out CardInstance stagedCard,
                        out List<BattleUnit> skillTargets) &&
                    skillTargets.Count > 0)
                {
                    BeginCardSkillTargeting(
                        selectedUnit,
                        stagedCard,
                        skillTargets,
                        targetEnemy,
                        quickPlan.Value.SkillDirection);
                    return;
                }

                if (quickPlan.Value.Kind == QuickEngageKind.WeaponAttack &&
                    targetSelection.HasTargets)
                {
                    if (targetEnemy != null)
                    {
                        targetSelection.TryHover(targetEnemy);
                    }

                    CommitMoveAndAttack(selectedUnit, skipWeaponSelect: true);
                    return;
                }
            }

            ShowMoveActionMenu();
        }

        private void RefreshPostMoveAttackTargets(
            BattleUnit unit,
            GridCoord destination)
        {
            if (unit == null)
            {
                targetSelection.Clear();
                return;
            }

            gridMapView.SetOffAttackRange(unit.Id);
            HashSet<GridCoord> exactAttackRange =
                AttackRangeQuery.TryCalculateAttackRangesByGrid(
                    unit,
                    context.Map,
                    destination);

            List<BattleUnit> attackTargets = new List<BattleUnit>();
            if (exactAttackRange != null)
            {
                attackTargets = AttackTargetQuery.FindTargetsInRange(
                    context,
                    unit,
                    exactAttackRange);
            }

            if (attackTargets.Count > 0)
            {
                BattleUnit preferredTarget = null;
                for (int i = 0; i < attackTargets.Count; i++)
                {
                    BattleUnit candidate = attackTargets[i];
                    int dist =
                        Math.Abs(destination.x - candidate.CurGrid.x) +
                        Math.Abs(destination.y - candidate.CurGrid.y);
                    if (unit.EquippedWeapon.CanAttackAtDistance(dist))
                    {
                        preferredTarget = candidate;
                        break;
                    }
                }

                gridMapView.SetInAttackRange(
                    exactAttackRange,
                    unit.Id);
                gridMapView.SetAttackTargets(
                    attackTargets,
                    null);
                targetSelection.Begin(attackTargets, preferredTarget);
            }
            else
            {
                gridMapView.ClearAttackTargets();
                targetSelection.Clear();
            }
        }

        private void CommitMoveAndWait(
            BattleUnit unit,
            BattleUnitView unitView,
            GridCoord destination)
        {
            int? pendingWeaponSlot = PreparePreMoveWeaponForCommand(unit);
            BattleCommandResult result = commandProcessor.Execute(
                new MoveAndWaitCommand(
                    unit.Id,
                    destination,
                    pendingWeaponSlot));

            if (!result.IsSuccess)
            {
                RestoreDesiredWeaponOnCommandFailure(unit, pendingWeaponSlot);
                Debug.LogError(result.ErrorMessage);
            }

            if (result.TrapTrigger.HasValue)
            {
                FinishTrapInterruption(unit, result);
                return;
            }

            preMoveEquippedWeaponIndex = null;
            unitView.RefreshToDefaultPosition();
            ClearAllSelectionStatus(unit);
            if (result.BattleOutcome.HasValue) EnterBattleEnded(result.BattleOutcome.Value);
        }

        private void CommitMoveAndAttack(BattleUnit attacker, bool skipWeaponSelect = false)
        {
            if (attacker == null || !targetSelection.HasTargets || !previewGrid.HasValue)
            {
                return;
            }

            if (!skipWeaponSelect && attackWeaponSelectView != null)
            {
                OpenAttackWeaponSelect(attacker);
                return;
            }

            actionMenuView.Hide();
            attackWeaponSelectView?.Hide();
            ClearHoveredUnitRange();
            battlePath?.HidePath();
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            forecastEnteredFromWeaponSelect = false;
            ChangeState(BattleStatus.BattleForecast);
            RefreshCurrentTarget();
        }

        private void OpenAttackWeaponSelect(BattleUnit attacker)
        {
            if (attacker == null || !previewGrid.HasValue || attackWeaponSelectView == null)
            {
                return;
            }

            List<int> reachableSlots = CollectReachableWeaponSlotsFrom(attacker, previewGrid.Value, targetSelection.Targets);
            if (reachableSlots.Count == 0)
            {
                CommitMoveAndAttack(attacker, skipWeaponSelect: true);
                return;
            }

            preWeaponSelectEquippedIndex = attacker.EquippedWeaponIndex;
            actionMenuView.Hide();
            ClearHoveredUnitRange();
            battlePath?.HidePath();
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            ChangeState(BattleStatus.WeaponSelect);

            TerrainProfile terrain = context.Map.GetTerrain(previewGrid.Value);
            attackWeaponSelectView.Show(
                attacker,
                terrain,
                reachableSlots,
                slotIndex => OnAttackWeaponSelected(attacker, slotIndex),
                slotIndex => OnAttackWeaponHovered(attacker, slotIndex),
                CloseWeaponSelectToActionMenu);
        }

        private static List<int> CollectReachableWeaponSlotsFrom(
            BattleUnit attacker,
            GridCoord origin,
            IReadOnlyList<BattleUnit> candidates)
        {
            var slots = new List<int>();
            if (attacker?.Inventory == null || candidates == null || candidates.Count == 0)
            {
                return slots;
            }

            for (int i = 0; i < attacker.Inventory.Count; i++)
            {
                if (!attacker.CanEquipInventorySlot(i))
                {
                    continue;
                }

                WeaponProfile w = attacker.Inventory[i].Weapon;
                for (int t = 0; t < candidates.Count; t++)
                {
                    BattleUnit enemy = candidates[t];
                    if (enemy == null || enemy.IsDead)
                    {
                        continue;
                    }

                    int dist = Math.Abs(origin.x - enemy.CurGrid.x) + Math.Abs(origin.y - enemy.CurGrid.y);
                    if (w.CanAttackAtDistance(dist))
                    {
                        slots.Add(i);
                        break;
                    }
                }
            }

            return slots;
        }

        private void OnAttackWeaponHovered(BattleUnit attacker, int slotIndex)
        {
            if (attacker == null || !previewGrid.HasValue ||
                slotIndex < 0 || slotIndex >= attacker.Inventory.Count ||
                !attacker.CanEquipInventorySlot(slotIndex))
            {
                return;
            }

            WeaponProfile weapon = attacker.Inventory[slotIndex].Weapon;
            HashSet<GridCoord> range = AttackRangeQuery.TryCalculateAttackRangesForWeapon(
                context.Map,
                previewGrid.Value,
                weapon);
            gridMapView.SetInAttackRange(range, attacker.Id);

            List<BattleUnit> targets = AttackTargetQuery.FindTargetsInRange(context, attacker, range);
            gridMapView.SetAttackTargets(targets, null);
        }

        private void OnAttackWeaponSelected(BattleUnit attacker, int slotIndex)
        {
            if (battleStatus != BattleStatus.WeaponSelect ||
                attacker == null ||
                !previewGrid.HasValue ||
                !attacker.TryEquipWeaponAt(slotIndex))
            {
                return;
            }

            RefreshUnitHudView(attacker);

            WeaponProfile weapon = attacker.EquippedWeapon;
            HashSet<GridCoord> range = AttackRangeQuery.TryCalculateAttackRangesForWeapon(
                context.Map,
                previewGrid.Value,
                weapon);
            List<BattleUnit> weaponTargets = AttackTargetQuery.FindTargetsInRange(context, attacker, range);
            if (weaponTargets.Count == 0)
            {
                return;
            }

            attackWeaponSelectView?.Hide();
            gridMapView.SetInAttackRange(range, attacker.Id);
            targetSelection.Begin(weaponTargets, weaponTargets[0]);
            forecastEnteredFromWeaponSelect = true;
            ChangeState(BattleStatus.BattleForecast);
            RefreshCurrentTarget();
        }

        private void CloseWeaponSelectToActionMenu()
        {
            if (battleStatus != BattleStatus.WeaponSelect)
            {
                return;
            }

            attackWeaponSelectView?.Hide();
            if (curSelectPlayer != null && preWeaponSelectEquippedIndex.HasValue)
            {
                curSelectPlayer.TryEquipWeaponAt(preWeaponSelectEquippedIndex.Value);
                RefreshUnitHudView(curSelectPlayer);
            }

            preWeaponSelectEquippedIndex = null;
            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                RefreshPostMoveAttackTargets(curSelectPlayer, previewGrid.Value);
            }

            ShowMoveActionMenu();
        }

        private void ReturnToWeaponSelectFromForecast()
        {
            ClearForecastHealthPreviews();
            forecastReachableWeaponSlots.Clear();
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            forecastEnteredFromWeaponSelect = false;

            if (curSelectPlayer != null && preWeaponSelectEquippedIndex.HasValue)
            {
                curSelectPlayer.TryEquipWeaponAt(preWeaponSelectEquippedIndex.Value);
                RefreshUnitHudView(curSelectPlayer);
            }

            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                RefreshPostMoveAttackTargets(curSelectPlayer, previewGrid.Value);
                OpenAttackWeaponSelect(curSelectPlayer);
            }
            else
            {
                ShowMoveActionMenu();
            }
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

            if (previewGrid.HasValue)
            {
                EnsureEquippableWeaponForTarget(
                    curSelectPlayer,
                    previewGrid.Value,
                    target);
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

            forecastReachableWeaponSlots.Clear();
            if (previewGrid.HasValue)
            {
                int distance =
                    Math.Abs(previewGrid.Value.x - target.CurGrid.x) +
                    Math.Abs(previewGrid.Value.y - target.CurGrid.y);
                forecastReachableWeaponSlots.AddRange(
                    curSelectPlayer.GetEquippableWeaponSlotsForDistance(distance));
            }

            bool canSwitchWeapon = forecastReachableWeaponSlots.Count > 1;
            resultView.Show(
                forecast,
                curSelectPlayer,
                target,
                attackerWeaponOverride: null,
                additionalAffectedEnemyCount: 0,
                canSwitchWeapon: canSwitchWeapon,
                onPreviousWeapon: canSwitchWeapon ? () => CycleForecastWeapon(-1) : null,
                onNextWeapon: canSwitchWeapon ? () => CycleForecastWeapon(1) : null);
            gridMapView.SetAttackTargets(
                targetSelection.Targets,
                target.Id);
            ApplyForecastHealthPreviews(forecast, curSelectPlayer, target);
        }

        private void EnsureEquippableWeaponForTarget(
            BattleUnit attacker,
            GridCoord origin,
            BattleUnit target)
        {
            if (attacker == null || target == null)
            {
                return;
            }

            int distance =
                Math.Abs(origin.x - target.CurGrid.x) +
                Math.Abs(origin.y - target.CurGrid.y);
            if (attacker.EquippedWeapon.CanAttackAtDistance(distance))
            {
                return;
            }

            List<int> validSlots = attacker.GetEquippableWeaponSlotsForDistance(distance);
            if (validSlots.Count > 0)
            {
                attacker.TryEquipWeaponAt(validSlots[0]);
                RefreshUnitHudView(attacker);
            }
        }

        private void CycleForecastWeapon(int delta)
        {
            if (battleStatus != BattleStatus.BattleForecast ||
                curSelectPlayer == null ||
                !previewGrid.HasValue ||
                forecastReachableWeaponSlots.Count <= 1)
            {
                return;
            }

            int currentIndex = forecastReachableWeaponSlots.IndexOf(
                curSelectPlayer.EquippedWeaponIndex);
            if (currentIndex < 0)
            {
                currentIndex = 0;
            }

            int count = forecastReachableWeaponSlots.Count;
            int nextIndex = ((currentIndex + delta) % count + count) % count;
            if (!curSelectPlayer.TryEquipWeaponAt(forecastReachableWeaponSlots[nextIndex]))
            {
                return;
            }

            RefreshUnitHudView(curSelectPlayer);

            gridMapView.SetOffAttackRange(curSelectPlayer.Id);
            HashSet<GridCoord> range =
                AttackRangeQuery.TryCalculateAttackRangesByGrid(
                    curSelectPlayer,
                    context.Map,
                    previewGrid.Value);
            if (range != null)
            {
                gridMapView.SetInAttackRange(range, curSelectPlayer.Id);
            }

            RefreshCurrentTarget();
        }

        private void OnQPressed()
        {
            if (battleStatus == BattleStatus.UnitDetail)
            {
                CycleDetailUnit(-1);
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                skillTargetingController.Cycle(-1);
                return;
            }

            if (battleStatus == BattleStatus.BattleForecast &&
                targetSelection.HasTargets)
            {
                targetSelection.SelectPrevious();
                RefreshCurrentTarget();
                return;
            }

            if (isExternalInputSuspended ||
                (cardInteractionController != null && cardInteractionController.IsAimingCard) ||
                (battleStatus != BattleStatus.Idle && battleStatus != BattleStatus.UnitSelected))
            {
                return;
            }

            if (inputRouter != null && inputRouter.CurrentInputMode == BattleInputMode.Gamepad)
            {
                CycleUnactedPlayerUnit(-1);
            }
            else
            {
                battleCameraController?.StepRotateYaw(-90f);
            }
        }

        private void OnEPressed()
        {
            if (battleStatus == BattleStatus.UnitDetail)
            {
                CycleDetailUnit(1);
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                skillTargetingController.Cycle(1);
                return;
            }

            if (battleStatus == BattleStatus.BattleForecast &&
                targetSelection.HasTargets)
            {
                targetSelection.SelectNext();
                RefreshCurrentTarget();
                return;
            }

            if (isExternalInputSuspended ||
                (cardInteractionController != null && cardInteractionController.IsAimingCard) ||
                (battleStatus != BattleStatus.Idle && battleStatus != BattleStatus.UnitSelected))
            {
                return;
            }

            if (inputRouter != null && inputRouter.CurrentInputMode == BattleInputMode.Gamepad)
            {
                CycleUnactedPlayerUnit(1);
            }
            else
            {
                battleCameraController?.StepRotateYaw(90f);
            }
        }

        private void OnCycleUnitRequested(int delta)
        {
            if (battleStatus == BattleStatus.UnitDetail)
            {
                CycleDetailUnit(delta);
                return;
            }

            if (isExternalInputSuspended ||
                isMulliganInspectOnly ||
                (cardInteractionController != null && cardInteractionController.IsAimingCard) ||
                (battleStatus != BattleStatus.Idle && battleStatus != BattleStatus.UnitSelected))
            {
                return;
            }

            CycleUnactedPlayerUnit(delta);
        }

        private void OnUnitDetailRequested()
        {
            if (battleStatus == BattleStatus.UnitDetail)
            {
                CloseUnitDetail();
                return;
            }

            TryOpenUnitDetail();
        }

        public bool TryOpenUnitDetail(BattleUnit explicitUnit = null)
        {
            if (unitDetailView == null ||
                context == null ||
                isExternalInputSuspended ||
                isMulliganInspectOnly ||
                (cardInteractionController != null && cardInteractionController.IsAimingCard) ||
                (battleStatus != BattleStatus.Idle && battleStatus != BattleStatus.UnitSelected))
            {
                return false;
            }

            BattleUnit target = explicitUnit ?? GetUnitAtCurrentCursor() ?? curSelectPlayer ?? hoveredUnit;
            if (target == null || target.IsDead)
            {
                return false;
            }

            detailReturnStatus = battleStatus;
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            battlePath?.HidePath();
            ChangeState(BattleStatus.UnitDetail);
            ShowInspectedDetailUnit(target);
            return true;
        }

        public void CloseUnitDetail()
        {
            if (battleStatus != BattleStatus.UnitDetail)
            {
                return;
            }

            inspectedDetailUnit = null;
            if (unitDetailView != null)
            {
                unitDetailView.Hide();
            }
            ClearHoveredUnitRange();
            ChangeState(detailReturnStatus == BattleStatus.UnitSelected && curSelectPlayer != null
                ? BattleStatus.UnitSelected
                : BattleStatus.Idle);

            if (battleStatus == BattleStatus.UnitSelected && curSelectPlayer != null)
            {
                gridMapView.SetSelected(curSelectPlayer.CurGrid);
            }
            else if (gridCursor != null && gridCursor.CurrentGrid.HasValue)
            {
                gridMapView.SetSelected(gridCursor.CurrentGrid.Value);
            }

            RefreshUnitInfo(gridCursor?.CurrentGrid);
        }

        private void CycleDetailUnit(int delta)
        {
            if (battleStatus != BattleStatus.UnitDetail || context?.Units == null)
            {
                return;
            }

            var aliveUnits = new List<BattleUnit>();
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.IsOnBoard && unit.Fac == Faction.Player)
                {
                    aliveUnits.Add(unit);
                }
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.IsOnBoard && unit.Fac != Faction.Player)
                {
                    aliveUnits.Add(unit);
                }
            }

            if (aliveUnits.Count == 0)
            {
                CloseUnitDetail();
                return;
            }

            int idx = inspectedDetailUnit != null ? aliveUnits.IndexOf(inspectedDetailUnit) : 0;
            if (idx < 0)
            {
                idx = 0;
            }

            int nextIdx = ((idx + delta) % aliveUnits.Count + aliveUnits.Count) % aliveUnits.Count;
            ShowInspectedDetailUnit(aliveUnits[nextIdx]);
        }

        private void ShowInspectedDetailUnit(BattleUnit unit)
        {
            if (unit == null || !unit.IsOnBoard || unitDetailView == null)
            {
                CloseUnitDetail();
                return;
            }

            inspectedDetailUnit = unit;
            battleCameraController?.FocusOn(unit.CurGrid, force: true);
            gridMapView.SetSelected(unit.CurGrid);
            UpdateHoveredUnitRange(unit);

            CardInstance stagedCardForUnit = null;
            if (cardInteractionController != null &&
                cardInteractionController.StagedCasterUnitId.HasValue &&
                cardInteractionController.StagedCasterUnitId.Value == unit.Id)
            {
                stagedCardForUnit = cardInteractionController.StagedCard;
            }

            unitDetailView.Show(
                unit,
                context,
                stagedCardForUnit,
                CycleDetailUnit,
                CloseUnitDetail);
        }

        private BattleUnit GetUnitAtCurrentCursor()
        {
            if (context?.Units == null || gridCursor == null || !gridCursor.CurrentGrid.HasValue)
            {
                return null;
            }

            BattleUnit unit = context.Units.GetUnitByGrid(gridCursor.CurrentGrid.Value);
            return unit != null && unit.IsOnBoard ? unit : null;
        }

        private void CycleUnactedPlayerUnit(int delta)
        {
            if (context == null)
            {
                return;
            }

            var candidates = new List<BattleUnit>();
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.IsOnBoard &&
                    unit.Fac == Faction.Player &&
                    context.Turns.CanUnitAct(unit))
                {
                    candidates.Add(unit);
                }
            }

            if (candidates.Count == 0)
            {
                return;
            }

            int currentIndex = -1;
            if (curSelectPlayer != null)
            {
                currentIndex = candidates.IndexOf(curSelectPlayer);
            }
            else if (gridCursor != null && gridCursor.CurrentGrid.HasValue)
            {
                BattleUnit hovered = context.Units.GetUnitByGrid(gridCursor.CurrentGrid.Value);
                if (hovered != null)
                {
                    currentIndex = candidates.IndexOf(hovered);
                }
            }

            int count = candidates.Count;
            int nextIndex = currentIndex < 0
                ? (delta >= 0 ? 0 : count - 1)
                : ((currentIndex + delta) % count + count) % count;

            BattleUnit nextUnit = candidates[nextIndex];
            gridCursor?.SetCursor(nextUnit.CurGrid);
            battleCameraController?.FocusOn(nextUnit.CurGrid, force: true);
            if (battleStatus == BattleStatus.UnitSelected && nextUnit != curSelectPlayer)
            {
                OnClickPlayer(nextUnit);
            }
        }

        private void OnEscapePressed()
        {
            if (isExternalInputSuspended || isMulliganInspectOnly)
            {
                return;
            }

            if (cardInteractionController != null &&
                cardInteractionController.IsAimingCard)
            {
                cardInteractionController.CancelCardAiming();
                return;
            }

            if (battleStatus == BattleStatus.InventoryMenu)
            {
                CloseInventoryMenuToActionMenu();
                return;
            }

            if (battleStatus == BattleStatus.WeaponSelect)
            {
                CloseWeaponSelectToActionMenu();
                return;
            }

            if (battleStatus == BattleStatus.TradeTarget)
            {
                CancelTradeTargetToActionMenu();
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                if (skillTargetingController.CancelStep())
                {
                    ReturnToActionMenuFromCardSkill();
                }

                return;
            }

            if (battleStatus != BattleStatus.BattleForecast) return;
            if (curSelectPlayer == null || !targetSelection.HasTargets) return;

            if (forecastEnteredFromWeaponSelect && attackWeaponSelectView != null)
            {
                ReturnToWeaponSelectFromForecast();
            }
            else
            {
                ReturnToActionMenu();
            }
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
            int? pendingWeaponSlot = PreparePreMoveWeaponForCommand(attacker);

            ClearForecastHealthPreviews();
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            forecastReachableWeaponSlots.Clear();
            ChangeState(BattleStatus.ResolvingCombat);
            combatPresentationController?.BeginDeferringProgression();
            BattleCommandResult result = commandProcessor.Execute(
                new MoveAndAttackCommand(
                    attacker.Id,
                    defender.Id,
                    destination,
                    pendingWeaponSlot));

            if (!result.IsSuccess)
            {
                combatPresentationController?.EndDeferringProgression();
                RestoreDesiredWeaponOnCommandFailure(attacker, pendingWeaponSlot);
                Debug.LogError(result.ErrorMessage);
                RefreshPostMoveAttackTargets(attacker, destination);
                ShowMoveActionMenu();
                return;
            }

            if (result.TrapTrigger.HasValue)
            {
                combatPresentationController?.EndDeferringProgression();
                FinishTrapInterruption(attacker, result);
                return;
            }

            preMoveEquippedWeaponIndex = null;

            battleUnitsViewController.TryGetUnitViewById(attacker.Id, out var attackerView);
            battleUnitsViewController.TryGetUnitViewById(defender.Id, out var defenderView);
            if (attackerView != null && defenderView != null)
            {
                battleCameraController?.FocusBetween(
                    attackerView.transform.position,
                    defenderView.transform.position);
            }
            else
            {
                battleCameraController?.ClearTrackedTarget();
            }

            if (attackerView == null || defenderView == null)
            {
                combatPresentationController?.EndDeferringProgression();
                battleUnitsViewController.RefreshAfterCommand(context);
                ClearInactiveEnemySelections();
                ClearAllSelectionStatus(attacker);
                if (result.BattleOutcome.HasValue) EnterBattleEnded(result.BattleOutcome.Value);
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
            forecastReachableWeaponSlots.Clear();
            preWeaponSelectEquippedIndex = null;
            forecastEnteredFromWeaponSelect = false;
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                RefreshPostMoveAttackTargets(curSelectPlayer, previewGrid.Value);
            }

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

            gridMapView.ClearCardHighlights();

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

            bool canOpenItems =
                selectedUnit.Inventory.Count > 0 &&
                inventoryView != null;
            Action itemAction = canOpenItems
                ? (Action)(() => OpenInventoryMenu(
                    selectedUnit,
                    selectedUnitView,
                    destination))
                : null;

            List<BattleUnit> adjacentAllies = FindAdjacentAliveAllies(selectedUnit, destination);
            bool canTrade = adjacentAllies.Count > 0 && tradeView != null;
            Action tradeAction = canTrade
                ? (Action)(() => EnterTradeTargetSelection(
                    selectedUnit,
                    destination,
                    adjacentAllies))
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
                CancelMovePreview,
                skillLabel,
                canUseSkill,
                skillAction,
                canOpenItems,
                itemAction,
                canTrade,
                tradeAction,
                canCancel: !hasCommittedTradeThisAction);

            if (Events == null || previewPath == null) return;
            if (selectedUnit.IsCommander && context.Objective is SeizeBattleObjective seize &&
                seize.SeizeGrids.Contains(destination))
                actionMenuView.AddMapAction("压制", () =>
                    CommitMapAction(selectedUnit, new MoveAndSeizeCommand(selectedUnit.Id, previewPath)));
            if (context.Objective is EscapeBattleObjective escape && escape.Mode != StageEscapeModeCfg.None &&
                escape.EscapeGrids.Contains(destination))
                actionMenuView.AddMapAction("撤离", () => Escape(selectedUnit, escape.Mode));
            foreach (var point in context.MapEvents.Interactables)
                if (point.Grid == destination && point.Status == MapInteractableStatus.Intact)
                    actionMenuView.AddMapAction(point.Config.Kind == StageInteractableKindCfg.Chest ? "开箱" : "访问",
                        () => Interact(selectedUnit, point));
        }

        internal BattleDialogueOverlayView Events { get; set; }
        private IReadOnlyList<GridCoord> previewPath;

        private void Escape(BattleUnit unit, StageEscapeModeCfg mode)
        {
            void Submit() => CommitMapAction(unit, new MoveAndEscapeCommand(unit.Id, previewPath));
            if (unit.IsCommander && mode == StageEscapeModeCfg.CommanderLastLeaveTrauma)
            {
                var allies = BattleEscapeQuery.GetUnescapedAlliesOnCommanderEscape(context);
                if (allies.Count > 0)
                {
                    actionMenuView.Hide();
                    BattleEscapeConfirmModalView.Show(Events, allies, Submit, ShowMoveActionMenu);
                    return;
                }
            }
            Submit();
        }

        private void Interact(BattleUnit unit, MapInteractable point)
        {
            void Submit(int? choice) => CommitMapAction(unit,
                new MoveAndInteractCommand(unit.Id, previewPath, point.Id, choice), point);
            if (!MapInteractableQuery.NeedsOverflowChoice(unit, point))
            {
                Submit(null);
                return;
            }
            actionMenuView.Hide();
            BattleInventoryOverflowModalView.Show(Events, unit, point.Config,
                MapInteractableQuery.GetSendableSlots(unit, point), index => Submit(index), ShowMoveActionMenu);
        }

        private void CommitMapAction(BattleUnit unit, MapActionCommand command, MapInteractable point = null)
        {
            // Snapshot before applying the preview equipment, preserving any earlier trade steps.
            int? desired = PreparePreMoveWeaponForCommand(unit);
            if (desired.HasValue)
            {
                commandProcessor.BeginUnitAction(unit.Id);
                unit.TryEquipWeaponAt(desired.Value);
            }
            var result = commandProcessor.Execute(command);
            if (!result.IsSuccess)
            {
                if (desired.HasValue && !hasCommittedTradeThisAction) commandProcessor.CancelUnitAction();
                Events.Report(result.ErrorMessage);
                ShowMoveActionMenu();
                return;
            }
            if (result.TrapTrigger.HasValue)
            {
                FinishTrapInterruption(unit, result);
                return;
            }
            if (point?.Status == MapInteractableStatus.Claimed)
                Events.Report(BattleInventoryOverflowModalView.RewardText(point.Config));
            battleUnitsViewController.RefreshAfterCommand(context);
            ClearAllSelectionStatus(unit);
            HideHoverInfoPanels();
            cardInteractionController?.RefreshHud();
            if (point?.Status == MapInteractableStatus.Claimed &&
                (point.Config.RewardKind == StageRewardKindCfg.CardToHand ||
                 point.Config.SecondaryRewardKind == StageRewardKindCfg.CardToHand))
                cardInteractionController?.FlushPendingCardFlowAnimations();
            if (result.BattleOutcome.HasValue) EnterBattleEnded(result.BattleOutcome.Value);
        }

        private void FinishTrapInterruption(BattleUnit unit, BattleCommandResult result)
        {
            gridMapView.RefreshOverlay(context.Map, result.TrapTrigger.Value.TrapGrid);
            Events?.Report("触发陷阱，行动中断");
            battleUnitsViewController.RefreshAfterCommand(context);
            ClearInactiveEnemySelections();
            ClearAllSelectionStatus(unit);
            HideHoverInfoPanels();
            cardInteractionController?.RefreshHud();
            if (result.BattleOutcome.HasValue) EnterBattleEnded(result.BattleOutcome.Value);
        }

        private List<BattleUnit> FindAdjacentAliveAllies(BattleUnit actor, GridCoord destination)
        {
            var allies = new List<BattleUnit>();
            if (context == null || actor == null)
            {
                return allies;
            }

            IReadOnlyList<BattleUnit> all = context.Units.AllUnits;
            for (int i = 0; i < all.Count; i++)
            {
                BattleUnit other = all[i];
                if (other == null || !other.IsOnBoard || other.Fac != Faction.Player || other.Id == actor.Id)
                {
                    continue;
                }

                int dist = Math.Abs(destination.x - other.CurGrid.x) + Math.Abs(destination.y - other.CurGrid.y);
                if (dist == 1)
                {
                    allies.Add(other);
                }
            }

            return allies;
        }

        private void EnterTradeTargetSelection(
            BattleUnit unit,
            GridCoord destination,
            List<BattleUnit> partners)
        {
            if (unit == null || partners == null || partners.Count == 0)
            {
                return;
            }

            actionMenuView?.Hide();
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            battlePath?.HidePath();
            gridMapView?.ClearPreviewAttackRange();
            gridMapView?.ClearAttackTargets();

            pendingTradePartners.Clear();
            pendingTradePartners.AddRange(partners);
            pendingTradeDestination = destination;

            var highlights = new Dictionary<GridCoord, GridMapView.CardTileHighlight>(partners.Count);
            Color baseCol = new Color(0.20f, 0.86f, 0.64f, 0.72f);
            Color pulseCol = new Color(0.46f, 0.98f, 0.80f, 0.96f);
            for (int i = 0; i < partners.Count; i++)
            {
                if (partners[i] != null && !partners[i].IsDead)
                {
                    highlights[partners[i].CurGrid] = new GridMapView.CardTileHighlight(baseCol, pulseCol, 4.2f);
                }
            }

            gridMapView?.SetCardHighlights(highlights);
            cardInteractionController?.ShowCustomPrompt("交换 · 请选择相邻友军（左键确认，右键 / Esc 返回行动菜单）");
            ChangeState(BattleStatus.TradeTarget);
        }

        private BattleUnit FindPendingTradePartnerAt(GridCoord grid)
        {
            for (int i = 0; i < pendingTradePartners.Count; i++)
            {
                BattleUnit candidate = pendingTradePartners[i];
                if (candidate != null && !candidate.IsDead && candidate.CurGrid == grid)
                {
                    return candidate;
                }
            }

            return null;
        }

        private void HandleTradeTargetHover(GridCoord? grid)
        {
            RefreshUnitInfo(grid);
            if (!grid.HasValue || !context.Map.IsInside(grid.Value))
            {
                gridMapView?.ClearHovered();
                cardInteractionController?.ShowCustomPrompt("交换 · 请选择相邻友军（左键确认，右键 / Esc 返回行动菜单）");
                return;
            }

            gridMapView?.SetHovered(grid.Value);
            BattleUnit partner = FindPendingTradePartnerAt(grid.Value);
            if (partner != null)
            {
                cardInteractionController?.ShowCustomPrompt($"交换 · 点击与「{partner.DisplayName}」交换物品（右键 / Esc 返回行动菜单）");
            }
            else
            {
                cardInteractionController?.ShowCustomPrompt("交换 · 请选择相邻友军（左键确认，右键 / Esc 返回行动菜单）");
            }
        }

        private void HandleTradeTargetClick(GridCoord grid)
        {
            if (isExternalInputSuspended || curSelectPlayer == null || !pendingTradeDestination.HasValue)
            {
                return;
            }

            BattleUnit partner = FindPendingTradePartnerAt(grid);
            if (partner == null)
            {
                return;
            }

            GridCoord destination = pendingTradeDestination.Value;
            gridMapView?.ClearCardHighlights();
            cardInteractionController?.HidePrompt();
            OpenTradeMenu(curSelectPlayer, destination, partner);
        }

        private void CancelTradeTargetToActionMenu()
        {
            if (battleStatus != BattleStatus.TradeTarget)
            {
                return;
            }

            gridMapView?.ClearCardHighlights();
            cardInteractionController?.HidePrompt();
            pendingTradePartners.Clear();
            pendingTradeDestination = null;

            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                RefreshPostMoveAttackTargets(curSelectPlayer, previewGrid.Value);
            }

            ShowMoveActionMenu();
        }

        private void OpenTradeMenu(
            BattleUnit unit,
            GridCoord destination,
            BattleUnit partner)
        {
            if (unit == null || tradeView == null || partner == null)
            {
                return;
            }

            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            ChangeState(BattleStatus.TradeMenu);
            tradeView.Open(
                unit,
                partner,
                () => hasCommittedTradeThisAction,
                (BattleUnit targetPartner, int actorSlot, int partnerSlot, out string message) =>
                {
                    message = string.Empty;
                    if (!unit.CanSwapInventorySlotWith(targetPartner, actorSlot, partnerSlot, out message))
                    {
                        return false;
                    }

                    // Keep one open UnitActionTransaction for the entire unit turn (merged with final Attack/UnitSkill/Item/Wait)
                    commandProcessor.BeginUnitAction(unit.Id);
                    BattleCommandResult res = commandProcessor.Execute(
                        new TradeItemsCommand(unit.Id, destination, targetPartner.Id, actorSlot, partnerSlot));
                    if (!res.IsSuccess)
                    {
                        message = res.ErrorMessage;
                        if (!hasCommittedTradeThisAction)
                        {
                            commandProcessor.CancelUnitAction();
                        }
                        return false;
                    }

                    if (res.TrapTrigger.HasValue)
                    {
                        FinishTrapInterruption(unit, res);
                        return false;
                    }

                    hasCommittedTradeThisAction = true;
                    preMoveEquippedWeaponIndex = unit.EquippedWeaponIndex;
                    previewGrid = unit.CurGrid;
                    previewPath = new[] { unit.CurGrid };
                    battleUnitsViewController?.RefreshAfterCommand(context);
                    RefreshPostMoveAttackTargets(unit, destination);
                    message = "交换完成，双方主手装备已自动重算。";
                    return true;
                },
                CloseTradeMenuAfterAction);
        }

        private void CloseTradeMenuAfterAction()
        {
            if (battleStatus != BattleStatus.TradeMenu)
            {
                return;
            }

            if (!hasCommittedTradeThisAction &&
                curSelectPlayer != null &&
                pendingTradeDestination.HasValue &&
                pendingTradePartners.Count > 0)
            {
                EnterTradeTargetSelection(
                    curSelectPlayer,
                    pendingTradeDestination.Value,
                    new List<BattleUnit>(pendingTradePartners));
                return;
            }

            pendingTradePartners.Clear();
            pendingTradeDestination = null;

            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                RefreshPostMoveAttackTargets(curSelectPlayer, previewGrid.Value);
            }

            ShowMoveActionMenu();
        }

        private void OpenInventoryMenu(
            BattleUnit unit,
            BattleUnitView unitView,
            GridCoord destination)
        {
            if (unit == null ||
                inventoryView == null ||
                !previewGrid.HasValue)
            {
                return;
            }

            ChangeState(BattleStatus.InventoryMenu);
            inventoryView.Show(
                unit,
                slotIndex => OnInventorySlotSelected(unit, unitView, destination, slotIndex),
                CloseInventoryMenuToActionMenu,
                slotIndex => OnInventorySlotHovered(unit, unitView, slotIndex),
                () => unitView?.ClearHealthPreview());
        }

        private void OnInventorySlotHovered(
            BattleUnit unit,
            BattleUnitView unitView,
            int slotIndex)
        {
            if (unit == null || unitView == null)
            {
                return;
            }

            unitView.ClearHealthPreview();
            if (unit.CanUseConsumableSlot(slotIndex) &&
                unit.Inventory[slotIndex].Consumable != null &&
                unit.Inventory[slotIndex].Consumable.EffectKind == ConsumableEffectKind.HealSelf)
            {
                unitView.ShowHealPreview(unit.Inventory[slotIndex].Consumable.Power);
            }
        }

        private void OnInventorySlotSelected(
            BattleUnit unit,
            BattleUnitView unitView,
            GridCoord destination,
            int slotIndex)
        {
            if (battleStatus != BattleStatus.InventoryMenu ||
                unit == null ||
                slotIndex < 0 ||
                slotIndex >= unit.Inventory.Count)
            {
                return;
            }

            InventoryItemEntry entry = unit.Inventory[slotIndex];
            if (entry.Kind == BattleItemKind.Weapon)
            {
                if (slotIndex != unit.EquippedWeaponIndex &&
                    unit.TryEquipWeaponAt(slotIndex))
                {
                    RefreshUnitHudView(unit);
                    RefreshPostMoveAttackTargets(unit, destination);
                    inventoryView?.Show(
                        unit,
                        idx => OnInventorySlotSelected(unit, unitView, destination, idx),
                        CloseInventoryMenuToActionMenu,
                        idx => OnInventorySlotHovered(unit, unitView, idx),
                        () => unitView?.ClearHealthPreview());
                }

                return;
            }

            if (entry.Kind == BattleItemKind.Consumable &&
                unit.CanUseConsumableSlot(slotIndex))
            {
                unitView?.ClearHealthPreview();
                inventoryView?.Hide();
                CommitMoveAndUseItem(unit, unitView, destination, slotIndex);
            }
        }

        private void CloseInventoryMenuToActionMenu()
        {
            if (battleStatus != BattleStatus.InventoryMenu)
            {
                return;
            }

            curOpUnitView?.ClearHealthPreview();
            inventoryView?.Hide();
            ShowMoveActionMenu();
        }

        private void CommitMoveAndUseItem(
            BattleUnit unit,
            BattleUnitView unitView,
            GridCoord destination,
            int itemSlotIndex)
        {
            if (unit == null)
            {
                return;
            }

            int? pendingWeaponSlot = PreparePreMoveWeaponForCommand(unit);
            BattleCommandResult result = commandProcessor.Execute(
                new MoveAndUseItemCommand(
                    unit.Id,
                    destination,
                    itemSlotIndex,
                    pendingWeaponSlot));

            if (!result.IsSuccess)
            {
                RestoreDesiredWeaponOnCommandFailure(unit, pendingWeaponSlot);
                Debug.LogError(result.ErrorMessage);
                ShowMoveActionMenu();
                return;
            }

            if (result.TrapTrigger.HasValue)
            {
                FinishTrapInterruption(unit, result);
                return;
            }

            preMoveEquippedWeaponIndex = null;
            battleUnitsViewController.RefreshAfterCommand(context);

            if (unitView != null && result.ItemUseResult.HasValue)
            {
                combatPresentationController?.ShowCardFeedback(
                    unitView.transform.position,
                    $"+{result.ItemUseResult.Value.HealAmount} HP",
                    new Color(0.42f, 0.96f, 0.56f, 1f));
            }

            ClearAllSelectionStatus(unit);

            if (result.BattleOutcome.HasValue)
            {
                EnterBattleEnded(result.BattleOutcome.Value);
            }
        }

        private int? PreparePreMoveWeaponForCommand(BattleUnit unit)
        {
            if (unit == null ||
                !preMoveEquippedWeaponIndex.HasValue ||
                unit.EquippedWeaponIndex == preMoveEquippedWeaponIndex.Value)
            {
                return null;
            }

            int desiredSlot = unit.EquippedWeaponIndex;
            unit.TryEquipWeaponAt(preMoveEquippedWeaponIndex.Value);
            return desiredSlot;
        }

        private static void RestoreDesiredWeaponOnCommandFailure(
            BattleUnit unit,
            int? pendingWeaponSlot)
        {
            if (unit != null && pendingWeaponSlot.HasValue)
            {
                unit.TryEquipWeaponAt(pendingWeaponSlot.Value);
            }
        }

        private void BeginCardSkillTargeting(
            BattleUnit caster,
            CardInstance card,
            List<BattleUnit> targets,
            BattleUnit preselectedTarget = null,
            CardinalDirection? prelockedDirection = null)
        {
            if (caster == null || card == null || !previewGrid.HasValue)
            {
                return;
            }

            actionMenuView.Hide();
            ClearHoveredUnitRange();
            battlePath?.HidePath();
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            gridMapView.SetOffAttackRange(caster.Id);

            if (!skillTargetingController.Begin(
                    caster,
                    card,
                    previewGrid.Value,
                    targets,
                    preselectedTarget,
                    prelockedDirection))
            {
                RefreshPostMoveAttackTargets(caster, previewGrid.Value);
                ShowMoveActionMenu();
                return;
            }

            ChangeState(BattleStatus.CardSkillTargeting);
        }

        private void OnConfirmCardSkillPressed()
        {
            if (battleStatus != BattleStatus.CardSkillTargeting ||
                curSelectPlayer == null ||
                !previewGrid.HasValue)
            {
                return;
            }

            if (!skillTargetingController.TrySubmit(out CardPlayTarget playTarget))
            {
                return;
            }

            ExecuteCardSkillPlay(playTarget);
        }

        private void ExecuteCardSkillPlay(CardPlayTarget playTarget)
        {
            BattleUnit caster = curSelectPlayer;
            CardInstance skillCard = skillTargetingController.ActiveCard;
            BattleUnit primaryTarget = skillTargetingController.PrimaryTarget;
            GridCoord destination = previewGrid.Value;
            if (caster == null || skillCard == null)
            {
                return;
            }

            int? pendingWeaponSlot = PreparePreMoveWeaponForCommand(caster);

            skillTargetingController.Stop();
            HideHoverInfoPanels();
            ChangeState(BattleStatus.ResolvingCombat);
            combatPresentationController?.BeginDeferringProgression();

            BattleCommandResult result = commandProcessor.Execute(
                new PlayCardCommand(
                    skillCard.InstanceId,
                    playTarget,
                    pendingWeaponSlot));

            if (result.IsSuccess && result.TrapTrigger.HasValue)
            {
                combatPresentationController?.EndDeferringProgression();
                cardInteractionController?.ClearStagedCard();
                FinishTrapInterruption(caster, result);
                return;
            }

            if (!result.IsSuccess || !result.CardPlayResult.HasValue)
            {
                combatPresentationController?.EndDeferringProgression();
                RestoreDesiredWeaponOnCommandFailure(caster, pendingWeaponSlot);
                Debug.LogError(result.ErrorMessage);
                ReturnToActionMenuFromCardSkill();
                return;
            }

            preMoveEquippedWeaponIndex = null;
            cardInteractionController?.PlayUnitSkillCastAnimation(skillCard);
            cardInteractionController?.ClearStagedCard();

            battleUnitsViewController.TryGetUnitViewById(caster.Id, out var casterView);
            BattleUnitView targetView = null;
            if (primaryTarget != null)
            {
                battleUnitsViewController.TryGetUnitViewById(primaryTarget.Id, out targetView);
            }

            if (casterView != null && targetView != null)
            {
                battleCameraController?.FocusBetween(
                    casterView.transform.position,
                    targetView.transform.position);
            }
            else
            {
                battleCameraController?.ClearTrackedTarget();
            }

            combatPresentationController.StartCoroutine(
                combatPresentationController.PlayCardSkillRoutine(
                    casterView,
                    targetView,
                    result.CardPlayResult.Value,
                    destination,
                    () => OnCardSkillPresentationCompleted(
                        caster,
                        destination,
                        result.BattleOutcome),
                    battleUnitsViewController));
        }

        private void OnCardSkillPresentationCompleted(
            BattleUnit caster,
            GridCoord destination,
            BattleOutcomeResult? battleOutcome)
        {
            if (battleStatus != BattleStatus.ResolvingCombat ||
                !ReferenceEquals(curSelectPlayer, caster) ||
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
            skillTargetingController.Stop();
            HideHoverInfoPanels();

            if (curSelectPlayer != null && previewGrid.HasValue)
            {
                RefreshPostMoveAttackTargets(curSelectPlayer, previewGrid.Value);
            }
            else
            {
                targetSelection.Clear();
            }

            ShowMoveActionMenu();
        }

        private void ApplyForecastHealthPreviews(
            CombatForecastResult forecast,
            BattleUnit attacker,
            BattleUnit defender)
        {
            ClearForecastHealthPreviews();

            if (defender != null &&
                battleUnitsViewController.TryGetUnitViewById(
                    defender.Id,
                    out BattleUnitView defenderView))
            {
                bool hasPreview = false;
                if (forecast.TotalAttackerRawDamage > 0)
                {
                    defenderView.ShowDamagePreview(forecast.TotalAttackerRawDamage);
                    hasPreview = true;
                }

                if (forecast.WillBreakDefender)
                {
                    defenderView.ShowBreakPreview(true);
                    hasPreview = true;
                }

                if (hasPreview)
                {
                    previewedForecastDefender = defender;
                }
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

        private void RefreshUnitHudView(BattleUnit unit)
        {
            if (unit == null || battleUnitsViewController == null)
            {
                return;
            }

            if (battleUnitsViewController.TryGetUnitViewById(unit.Id, out BattleUnitView unitView))
            {
                unitView.RefreshHealth();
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
            if (hasCommittedTradeThisAction)
            {
                return;
            }

            if ((battleStatus != BattleStatus.MovePreviewing &&
                 battleStatus != BattleStatus.ActionMenu &&
                 battleStatus != BattleStatus.InventoryMenu) ||
                curSelectPlayer == null ||
                curOpUnitView == null)
            {
                return;
            }

            BattleUnit unit = curSelectPlayer;
            BattleUnitView unitView = curOpUnitView;

            if (preMoveEquippedWeaponIndex.HasValue)
            {
                unit.TryEquipWeaponAt(preMoveEquippedWeaponIndex.Value);
                preMoveEquippedWeaponIndex = null;
                RefreshUnitHudView(unit);
            }

            forecastReachableWeaponSlots.Clear();
            preWeaponSelectEquippedIndex = null;
            forecastEnteredFromWeaponSelect = false;
            pendingQuickEngagePlan = null;
            hasCommittedTradeThisAction = false;
            pendingTradePartners.Clear();
            pendingTradeDestination = null;
            tradeView?.HideImmediate();
            battleCameraController?.ClearTrackedTarget();
            unitView.ClearHealthPreview();
            attackWeaponSelectView?.Hide();
            inventoryView?.Hide();
            tradeView?.HideImmediate();
            hasCommittedTradeThisAction = false;
            actionMenuView.Hide();
            resultView.Hide();
            battlePath.HidePath();
            gridMapView.ClearPreviewAttackRange();
            gridMapView.ClearAttackTargets();
            gridMapView.SetOffMovement(unit.Id);
            gridMapView.SetOffAttackRange(unit.Id);
            gridMapView.ClearSelected();
            targetSelection.Clear();
            threatArrowPresenter?.Hide();
            ClearHoveredUnitRange();
            HideHoverInfoPanels();
            unitView.RefreshToDefaultPosition();
            battleCameraController?.FocusOn(unit.CurGrid, force: true);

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
                CalculateSelectedUnitAttackCoverage(unit, movement);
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

            if (isExternalInputSuspended || isMulliganInspectOnly)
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
                case BattleStatus.UnitDetail:
                    inputRouter?.ConsumeCancel();
                    CloseUnitDetail();
                    break;
                case BattleStatus.Idle:
                    if (cardInteractionController != null &&
                        cardInteractionController.StagedCard != null)
                    {
                        cardInteractionController.ClearStagedCard();
                        gridMapView.ClearCardHighlights();
                        cardInteractionController.HidePrompt();
                    }
                    else
                    {
                        BattleUnit cursorUnit = GetUnitAtCurrentCursor();
                        if (cursorUnit != null)
                        {
                            TryOpenUnitDetail(cursorUnit);
                        }
                    }
                    break;
                case BattleStatus.UnitSelected:
                    CancelCurrentSelection();
                    break;
                case BattleStatus.MovePreviewing:
                case BattleStatus.ActionMenu:
                    CancelMovePreview();
                    break;
                case BattleStatus.WeaponSelect:
                    CloseWeaponSelectToActionMenu();
                    break;
                case BattleStatus.InventoryMenu:
                    CloseInventoryMenuToActionMenu();
                    break;
                case BattleStatus.TradeTarget:
                    CancelTradeTargetToActionMenu();
                    break;
                case BattleStatus.TradeMenu:
                    if (tradeView != null && tradeView.IsOpen)
                    {
                        tradeView.Close();
                    }
                    else
                    {
                        CloseTradeMenuAfterAction();
                    }
                    break;
                case BattleStatus.BattleForecast:
                    if (forecastEnteredFromWeaponSelect && attackWeaponSelectView != null)
                    {
                        ReturnToWeaponSelectFromForecast();
                    }
                    else
                    {
                        ReturnToActionMenu();
                    }
                    break;
                case BattleStatus.CardSkillTargeting:
                    if (skillTargetingController.CancelStep())
                    {
                        ReturnToActionMenuFromCardSkill();
                    }
                    break;
            }
        }

        private void OnSubmitRequested()
        {
            if (inputRouter.MulliganSubmittedFrame == Time.frameCount) return;
            if (isMulliganInspectOnly && !isExternalInputSuspended && !Input.GetMouseButtonDown(0))
            {
                mulliganHud?.SubmitMulligan();
                return;
            }
            if (isExternalInputSuspended || isMulliganInspectOnly)
            {
                return;
            }

            if (battleStatus == BattleStatus.BattleForecast)
            {
                OnConfirmPressed();
                return;
            }

            if (battleStatus == BattleStatus.TradeTarget)
            {
                if (gridCursor != null && gridCursor.CurrentGrid.HasValue)
                {
                    HandleTradeTargetClick(gridCursor.CurrentGrid.Value);
                }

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
            if (isMulliganInspectOnly && !isExternalInputSuspended)
            {
                mulliganHud?.NavigateMulligan(direction);
                return;
            }
            if (battleStatus == BattleStatus.UnitDetail && !isExternalInputSuspended)
            {
                if (direction == GridDirection.Left)
                {
                    if (unitDetailView != null)
                    {
                        unitDetailView.SwitchRightTab(-1);
                    }
                }
                else if (direction == GridDirection.Right)
                {
                    if (unitDetailView != null)
                    {
                        unitDetailView.SwitchRightTab(1);
                    }
                }

                return;
            }

            if ((battleStatus != BattleStatus.BattleForecast &&
                 battleStatus != BattleStatus.CardSkillTargeting) ||
                isExternalInputSuspended)
            {
                return;
            }

            if (battleStatus == BattleStatus.CardSkillTargeting)
            {
                skillTargetingController.HandleNavigationStep(direction);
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
            else if (battleStatus == BattleStatus.BattleForecast)
            {
                if (direction == GridDirection.Up)
                {
                    CycleForecastWeapon(-1);
                }
                else if (direction == GridDirection.Down)
                {
                    CycleForecastWeapon(1);
                }
            }
        }

        private void OnEscapeInputRequested()
        {
            if (isMulliganInspectOnly)
            {
                return;
            }

            if (battleStatus == BattleStatus.UnitDetail)
            {
                inputRouter?.ConsumeCancel();
                CloseUnitDetail();
                return;
            }

            if ((cardInteractionController != null &&
                 cardInteractionController.IsAimingCard) ||
                battleStatus == BattleStatus.InventoryMenu ||
                battleStatus == BattleStatus.TradeTarget ||
                battleStatus == BattleStatus.TradeMenu ||
                battleStatus == BattleStatus.BattleForecast ||
                battleStatus == BattleStatus.CardSkillTargeting)
            {
                inputRouter?.ConsumeCancel();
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
            skillTargetingController.Stop();
            ClearForecastHealthPreviews();
            forecastReachableWeaponSlots.Clear();
            preMoveEquippedWeaponIndex = null;
            preWeaponSelectEquippedIndex = null;
            forecastEnteredFromWeaponSelect = false;
            pendingQuickEngagePlan = null;
            hasCommittedTradeThisAction = false;
            pendingTradePartners.Clear();
            pendingTradeDestination = null;
            tradeView?.HideImmediate();
            battleCameraController?.ClearTrackedTarget();
            curOpUnitView?.ClearHealthPreview();
            curOpUnitView = null;
            curSelectPlayer = null;
            curMovementRange = null;
            gridMapView.SetOffMovement(unit.Id);
            gridMapView.SetOffAttackRange(unit.Id);
            gridMapView.ClearPreviewAttackRange();
            gridMapView.ClearCardHighlights();
            gridMapView.ClearSelected();
            battlePath.HidePath();
            ChangeState(BattleStatus.Idle);
            previewGrid = null;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            resultView.Hide();
            attackWeaponSelectView?.Hide();
            inventoryView?.Hide();
            tradeView?.HideImmediate();
            hasCommittedTradeThisAction = false;
            actionMenuView.Hide();
            cardInteractionController?.HidePrompt();
            battleUnitsViewController.RefreshActionStates(context);
            RefreshIdleThreatArrowsIfIdle();
        }

        public void OnClickPlayer(BattleUnit unit)
        {
            if (unit == null ||
                !unit.IsOnBoard ||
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

                var range = CalculateSelectedUnitAttackCoverage(unit, result);
                if (range == null) return;

                ChangeState(BattleStatus.UnitSelected);
                gridMapView.SetInMovement(result, unit.Id);
                gridMapView.SetInAttackRange(range,unit.Id);
                gridMapView.SetSelected(unit.CurGrid);
                curMovementRange = result;

                curSelectPlayer = unit;
                RefreshStagedDestinationHighlights(unit);
                battleCameraController?.EnsureGridVisible(unit.CurGrid);
            //}
        }

        private HashSet<GridCoord> CalculateSelectedUnitAttackCoverage(
            BattleUnit unit,
            MovementRange movement)
        {
            HashSet<GridCoord> range =
                AttackRangeQuery.CalculateCoverage(unit, context.Map, movement);
            if (range != null &&
                cardInteractionController != null &&
                cardInteractionController.StagedCasterUnitId == unit.Id &&
                cardInteractionController.StagedCard != null)
            {
                range.UnionWith(
                    QuickEngageQuery.CalculateStagedSkillCoverage(
                        context,
                        unit,
                        movement,
                        cardInteractionController.StagedCard.Profile));
            }

            return range;
        }

        public void OnClickEnemies(BattleUnit unit)
        {
            if (unit == null || !unit.IsOnBoard || unit.Fac != Faction.Enemy) return;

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

                gridMapView.SetInAttackRange(range, unit.Id);
            }

            RefreshIdleThreatArrowsIfIdle();
        }

        public void ToggleGlobalDangerZone()
        {
            SetGlobalDangerZoneVisible(!isGlobalDangerZoneVisible);
        }

        public void SetGlobalDangerZoneVisible(bool visible)
        {
            if (isGlobalDangerZoneVisible == visible)
            {
                RefreshGlobalDangerZone();
                RefreshIdleThreatArrowsIfIdle();
                return;
            }

            isGlobalDangerZoneVisible = visible;
            RefreshGlobalDangerZone();
            RefreshIdleThreatArrowsIfIdle();
            GlobalDangerZoneChanged?.Invoke(isGlobalDangerZoneVisible);
        }

        private void OnDangerZoneToggleRequested()
        {
            if (isExternalInputSuspended ||
                context == null ||
                battleStatus == BattleStatus.BattleEnded ||
                battleStatus == BattleStatus.PhaseTransition)
            {
                return;
            }

            ToggleGlobalDangerZone();
        }

        private void OnProcessorStateChanged(BattleContext _)
        {
            RefreshGlobalDangerZone();
        }

        private void RefreshGlobalDangerZone()
        {
            if (gridMapView == null)
            {
                return;
            }

            if (!isGlobalDangerZoneVisible ||
                context == null ||
                battleStatus == BattleStatus.BattleEnded ||
                battleStatus == BattleStatus.PhaseTransition)
            {
                gridMapView.ClearDangerZone();
                return;
            }

            HashSet<GridCoord> dangerGrids =
                AttackRangeQuery.CalculateGlobalEnemyDangerZone(context);
            gridMapView.SetDangerZone(dangerGrids);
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

            curOpUnitView?.ClearHealthPreview();
            curOpUnitView?.RefreshToDefaultPosition();
            curOpUnitView = null;
            battleCameraController?.ClearTrackedTarget();
            skillTargetingController.Stop();
            ClearForecastHealthPreviews();
            forecastReachableWeaponSlots.Clear();
            preMoveEquippedWeaponIndex = null;
            preWeaponSelectEquippedIndex = null;
            forecastEnteredFromWeaponSelect = false;
            pendingQuickEngagePlan = null;
            curSelectPlayer = null;
            curMovementRange = null;
            previewGrid = null;
            targetSelection.Clear();
            gridMapView.ClearAttackTargets();
            gridMapView.ClearPreviewAttackRange();
            gridMapView.ClearCardHighlights();
            gridMapView.ClearHovered();
            gridMapView.ClearSelected();
            battlePath.HidePath();
            threatArrowPresenter?.Hide();
            resultView.Hide();
            attackWeaponSelectView?.Hide();
            inventoryView?.Hide();
            tradeView?.HideImmediate();
            hasCommittedTradeThisAction = false;
            pendingTradePartners.Clear();
            pendingTradeDestination = null;
            actionMenuView.Hide();
            HideHoverInfoPanels();
            cardInteractionController?.HidePrompt();
            ChangeState(BattleStatus.Idle);
            RefreshGlobalDangerZone();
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
            RefreshGlobalDangerZone();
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

            RefreshGlobalDangerZone();
            battleUnitsViewController.RefreshActionStates(context);
            RefreshIdleThreatArrowsIfIdle();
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
                gridMapView.ClearPreviewAttackRange();
                gridMapView.ClearAttackTargets();
                resultView.Hide();
                attackWeaponSelectView?.Hide();
                inventoryView?.Hide();
                actionMenuView.Hide();
            }

            ClearEnemySelections();
            ClearHoveredUnitRange();
            pendingTradePartners.Clear();
            pendingTradeDestination = null;
            gridMapView?.ClearCardHighlights();
            HideHoverInfoPanels();
            threatArrowPresenter?.Hide();
            ChangeState(BattleStatus.BattleEnded);
            RefreshGlobalDangerZone();
            inputRouter?.SetWorldInputEnabled(false);
            gridCursor?.SetNavigationEnabled(false);
            battleUnitsViewController.RefreshActionStates(context);
            BattleEnded?.Invoke(outcome);
        }

        public void OnHoverChanged(GridCoord? grid)
        {
            if (isExternalInputSuspended ||
                battleStatus == BattleStatus.UnitDetail ||
                battleStatus == BattleStatus.PhaseTransition ||
                battleStatus == BattleStatus.ResolvingCombat ||
                battleStatus == BattleStatus.BattleEnded)
            {
                if (battleStatus != BattleStatus.UnitDetail)
                {
                    threatArrowPresenter?.Hide();
                    ClearHoveredUnitRange();
                }

                battlePath?.HidePath();
                gridMapView.ClearPreviewAttackRange();
                HideHoverInfoPanels();
                return;
            }

            if (cardInteractionController != null &&
                cardInteractionController.IsAimingCard)
            {
                threatArrowPresenter?.Hide();
                ClearHoveredUnitRange();
                battlePath?.HidePath();
                gridMapView.ClearPreviewAttackRange();
                cardInteractionController.HandleHoverGrid(grid);
                return;
            }

            if (battleStatus == BattleStatus.TradeTarget)
            {
                threatArrowPresenter?.Hide();
                ClearHoveredUnitRange();
                battlePath?.HidePath();
                gridMapView?.ClearPreviewAttackRange();
                HandleTradeTargetHover(grid);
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

            if (battleStatus == BattleStatus.UnitSelected)
            {
                if (grid.HasValue && !isHoveringEnemy)
                {
                    threatArrowPresenter?.ShowForGrid(context, grid.Value);
                }
                else
                {
                    threatArrowPresenter?.Hide();
                }
            }
            else if (battleStatus == BattleStatus.Idle)
            {
                RefreshIdleThreatArrows(grid, unitAtGrid);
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
                gridMapView.ClearPreviewAttackRange();
                if (battleStatus != BattleStatus.ActionMenu &&
                    battleStatus != BattleStatus.WeaponSelect &&
                    battleStatus != BattleStatus.BattleForecast)
                {
                    gridMapView.ClearAttackTargets();
                }
                return;
            }

            if (!curMovementRange.TryGetPath(grid.Value, out var path))
            {
                battlePath?.HidePath();
                gridMapView.ClearPreviewAttackRange();
                gridMapView.ClearAttackTargets();
                return;
            }

            battlePath.ShowPath(path);
            HashSet<GridCoord> previewAttack = AttackRangeQuery.TryCalculateAttackRangesByGrid(
                curSelectPlayer,
                context.Map,
                grid.Value,
                useAllEquippableWeapons: true);
            gridMapView.SetPreviewAttackRange(previewAttack);
            List<BattleUnit> reachableTargets = previewAttack != null
                ? AttackTargetQuery.FindTargetsInRange(context, curSelectPlayer, previewAttack)
                : null;
            if (reachableTargets != null && reachableTargets.Count > 0)
            {
                gridMapView.SetAttackTargets(reachableTargets, null);
            }
            else
            {
                gridMapView.ClearAttackTargets();
            }
        }

        private void RefreshIdleThreatArrowsIfIdle()
        {
            if (battleStatus != BattleStatus.Idle || gridCursor == null)
            {
                return;
            }

            GridCoord? grid = gridCursor.CurrentGrid;
            BattleUnit unitAtGrid = grid.HasValue ? context?.Units.GetUnitByGrid(grid.Value) : null;
            RefreshIdleThreatArrows(grid, unitAtGrid);
        }

        private void RefreshIdleThreatArrows(GridCoord? grid, BattleUnit unitAtGrid)
        {
            if (context == null || !grid.HasValue)
            {
                threatArrowPresenter?.Hide();
                return;
            }

            bool isHoveringEnemy = unitAtGrid != null && !unitAtGrid.IsDead && unitAtGrid.Fac == Faction.Enemy;
            if (isHoveringEnemy)
            {
                threatArrowPresenter?.Hide();
                return;
            }

            bool isHoveringPlayer = unitAtGrid != null && !unitAtGrid.IsDead && unitAtGrid.Fac == Faction.Player;
            if (isHoveringPlayer || isGlobalDangerZoneVisible)
            {
                threatArrowPresenter?.ShowForGrid(context, grid.Value, allowedEnemyIds: null);
            }
            else if (enemyRangeSelection.Count > 0)
            {
                threatArrowPresenter?.ShowForGrid(context, grid.Value, enemyRangeSelection.TrackedIds);
            }
            else
            {
                threatArrowPresenter?.Hide();
            }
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
            skillTargetingController.HandleHoverGrid(grid);
        }

        private void HandleCardSkillTargetClick(GridCoord grid)
        {
            if (isExternalInputSuspended)
            {
                return;
            }

            if (skillTargetingController.TryHandleGridClick(grid, out CardPlayTarget readyTarget))
            {
                ExecuteCardSkillPlay(readyTarget);
            }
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
            if (!isSuspended)
            {
                RefreshIdleThreatArrowsIfIdle();
            }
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
            bool hasUnitAbove = unit != null && unit.IsOnBoard && unitInfoView != null;

            if (hasUnitAbove)
            {
                unitInfoView.Show(unit, context.Map, context.MapEvents);
            }
            else
            {
                unitInfoView?.Hide();
            }

            TileOverlayInstance? overlay = context.Map.TryGetOverlay(coord, out TileOverlayInstance foundOverlay)
                ? (TileOverlayInstance?)foundOverlay
                : null;
            IReadOnlyList<TileAuraEntry> tileAuras = PassiveRuleEvaluator.QueryTileAuras(context, coord);
            terrainInfoView?.Show(
                context.Map.GetTerrain(coord),
                hasUnitAbove,
                unitInfoView != null ? unitInfoView.PanelRect : null,
                overlay,
                tileAuras, BattleMapMarkerView.Describe(context, coord));
        }

        private void HideHoverInfoPanels()
        {
            unitInfoView?.Hide();
            terrainInfoView?.Hide();
        }

        public void SetMulliganInspectMode(bool active, BattleCardHudView hud = null)
        {
            if (isMulliganInspectOnly == active)
            {
                return;
            }

            if (!active && inputRouter != null) inputRouter.MulliganSubmittedFrame = Time.frameCount;
            mulliganHud = active ? hud : null;
            isMulliganInspectOnly = active;
            if (active)
            {
                battlePath?.HidePath();
                ClearHoveredUnitRange();
            }

            RefreshPointerInputEnabled();
            if (!active)
            {
                RefreshIdleThreatArrowsIfIdle();
            }

            cardInteractionController?.RefreshHud();
        }

        private bool CanHandleGridInput()
        {
            return !isExternalInputSuspended &&
                   !isMulliganInspectOnly &&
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
                battleStatus == BattleStatus.TradeTarget ||
                battleStatus == BattleStatus.BattleForecast ||
                battleStatus == BattleStatus.CardSkillTargeting;
            bool isEnabled =
                isPlayable && !isExternalInputSuspended;
            inputRouter.SetWorldInputEnabled(isEnabled);
            gridCursor.SetNavigationEnabled(
                isEnabled && !isMulliganInspectOnly &&
                (battleStatus == BattleStatus.Idle ||
                 battleStatus == BattleStatus.UnitSelected ||
                 battleStatus == BattleStatus.TradeTarget));
            battleCameraController?.SetInputEnabled(
                isEnabled &&
                (battleStatus == BattleStatus.Idle ||
                 battleStatus == BattleStatus.UnitSelected ||
                 battleStatus == BattleStatus.TradeTarget));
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
                inputRouter.CycleUnitRequested -=
                    OnCycleUnitRequested;
                inputRouter.UnitDetailRequested -=
                    OnUnitDetailRequested;
                inputRouter.DangerZoneToggleRequested -=
                    OnDangerZoneToggleRequested;
                inputRouter.SetWorldInputEnabled(true);
            }

            if (commandProcessor != null)
            {
                commandProcessor.StateChanged -= OnProcessorStateChanged;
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

            if (inventoryView != null)
            {
                inventoryView.Hide();
            }

            tradeView?.HideImmediate();

            if (unitDetailView != null)
            {
                unitDetailView.Hide();
            }

        }
    }
}
