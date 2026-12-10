using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FE.Presentation
{
    /// <summary>
    /// Coordinates Slay the Spire-style card dragging/aiming, Fire Emblem health/shield bar
    /// hover previews, and UnitSkill staging/unstaging between the card HUD and battlefield.
    /// </summary>
    public sealed class BattleCardInteractionController : IDisposable
    {
        private static readonly Color TacticHighlightColor =
            new Color(0.26f, 0.82f, 1f, 0.72f);
        private static readonly Color SkillCasterHighlightColor =
            new Color(1f, 0.78f, 0.24f, 0.78f);

        private BattleContext context;
        private BattleCommandProcessor commandProcessor;
        private BattleCardHudView cardHudView;
        private GridMapView gridMapView;
        private GridPointerController gridPointerController;
        private BattleUnitsViewController unitsViewController;
        private BattleCombatPresentationController combatPresentationController;
        private BattleSelectionController selectionController;
        private BattleTurnPresentationController turnController;
        private BattleInputRouter inputRouter;
        private Func<string, Sprite> iconLookup;

        private readonly HashSet<GridCoord> validAimGrids = new();
        private readonly List<GridCoord> validAimGridList = new();

        private CardInstance activeCard;
        private bool isDraggingCard;
        private Color activeCardAccent = Color.white;
        private BattleUnitView previewedHealthUnitView;

        private CardInstance stagedCard;
        private UnitId? stagedCasterUnitId;
        private bool isExternalInputSuspended;

        public bool IsAimingCard => activeCard != null;
        public CardInstance StagedCard => stagedCard;
        public UnitId? StagedCasterUnitId => stagedCasterUnitId;

        public void Init(
            BattleContext battleContext,
            BattleCommandProcessor processor,
            BattleCardHudView hudView,
            GridMapView mapView,
            GridPointerController pointerController,
            BattleUnitsViewController unitsController,
            BattleCombatPresentationController combatController,
            BattleSelectionController selection,
            BattleTurnPresentationController turns,
            BattleInputRouter router,
            Func<string, Sprite> cardIconLookup)
        {
            Dispose();

            context = battleContext;
            commandProcessor = processor;
            cardHudView = hudView;
            gridMapView = mapView;
            gridPointerController = pointerController;
            unitsViewController = unitsController;
            combatPresentationController = combatController;
            selectionController = selection;
            turnController = turns;
            inputRouter = router;
            iconLookup = cardIconLookup;

            if (cardHudView != null)
            {
                cardHudView.CardDragStarted += OnCardDragStarted;
                cardHudView.CardDragged += OnCardDragged;
                cardHudView.CardDragEnded += OnCardDragEnded;
                cardHudView.CardClicked += OnCardClicked;
                cardHudView.StagedCardClicked += OnStagedCardClicked;
            }

            if (commandProcessor != null)
            {
                commandProcessor.StateChanged += OnProcessorStateChanged;
            }

            if (turnController != null)
            {
                turnController.PhaseChanged += OnPhaseChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.PointerMoved += OnPointerMoved;
            }

            RefreshHud();
        }

        public bool CanPlayCard(CardInstance card)
        {
            if (context == null ||
                card == null ||
                isExternalInputSuspended ||
                context.Turns.CurrentPhase != BattlePhase.PlayerPhase ||
                !context.Cards.TryGetHandCard(card.InstanceId, out _) ||
                !context.Energy.CanSpend(card.Profile.EnergyCost))
            {
                return false;
            }

            if (card.Profile.CastMode == CardCastMode.CommanderTactic)
            {
                return CardTargetQuery.GetValidTargetGrids(
                    context,
                    card.Profile).Count > 0;
            }

            return CardTargetQuery.GetValidCastersWithMovement(
                context,
                card.Profile).Count > 0;
        }

        public bool TryStageUnitSkill(CardInstance card, BattleUnit caster)
        {
            if (context == null ||
                card == null ||
                caster == null ||
                card.Profile.CastMode != CardCastMode.UnitSkill ||
                !CanPlayCard(card) ||
                CardTargetQuery.GetValidCasterDestinations(
                    context,
                    card.Profile,
                    caster).Count == 0)
            {
                return false;
            }

            stagedCard = card;
            stagedCasterUnitId = caster.Id;
            RefreshHud();
            return true;
        }

        public bool TryGetStagedSkillForUnit(
            BattleUnit unit,
            GridCoord destination,
            out CardInstance card,
            out List<BattleUnit> validTargets)
        {
            card = null;
            validTargets = new List<BattleUnit>();

            ValidateStagedCard(refreshHudOnChange: false);

            if (context == null ||
                unit == null ||
                stagedCard == null ||
                !stagedCasterUnitId.HasValue ||
                stagedCasterUnitId.Value != unit.Id)
            {
                return false;
            }

            card = stagedCard;
            List<GridCoord> grids = CardTargetQuery.GetValidTargetGrids(
                context,
                stagedCard.Profile,
                unit.Id,
                destination);

            for (int i = 0; i < grids.Count; i++)
            {
                BattleUnit target = context.Units.GetUnitByGrid(grids[i]);
                if (target != null && !target.IsDead && !validTargets.Contains(target))
                {
                    validTargets.Add(target);
                }
            }

            return true;
        }

        public List<GridCoord> GetStagedCastableDestinations(BattleUnit unit)
        {
            ValidateStagedCard(refreshHudOnChange: false);

            if (context == null ||
                unit == null ||
                stagedCard == null ||
                !stagedCasterUnitId.HasValue ||
                stagedCasterUnitId.Value != unit.Id)
            {
                return new List<GridCoord>();
            }

            return CardTargetQuery.GetValidCasterDestinations(
                context,
                stagedCard.Profile,
                unit);
        }

        public void ClearStagedCard(bool refreshHud = true)
        {
            bool changed = stagedCard != null || stagedCasterUnitId.HasValue;
            stagedCard = null;
            stagedCasterUnitId = null;

            if (changed && refreshHud)
            {
                RefreshHud();
            }
        }

        public void ValidateStagedCard(bool refreshHudOnChange = true)
        {
            if (stagedCard == null || !stagedCasterUnitId.HasValue)
            {
                return;
            }

            bool valid = context != null &&
                context.Turns.CurrentPhase == BattlePhase.PlayerPhase &&
                context.Cards.TryGetHandCard(stagedCard.InstanceId, out _) &&
                context.Energy.CanSpend(stagedCard.Profile.EnergyCost);

            if (valid)
            {
                BattleUnit caster = context.Units.GetUnitById(stagedCasterUnitId.Value);
                valid = caster != null &&
                    !caster.IsDead &&
                    !caster.HasActed &&
                    CardTargetQuery.GetValidCasterDestinations(
                        context,
                        stagedCard.Profile,
                        caster).Count > 0;
            }

            if (!valid)
            {
                ClearStagedCard(refreshHudOnChange);
            }
        }

        public void RefreshHud()
        {
            if (cardHudView == null || context == null)
            {
                return;
            }

            bool showDeckHud =
                !isExternalInputSuspended &&
                context.Turns.CurrentPhase == BattlePhase.PlayerPhase &&
                (selectionController == null || selectionController.ShouldShowCardHud);

            bool canInteract =
                showDeckHud &&
                (selectionController == null || !selectionController.IsBusyForCardInteraction);

            cardHudView.Refresh(
                context,
                canInteract,
                CanPlayCard,
                iconLookup,
                activeCard?.InstanceId,
                stagedCard?.InstanceId);
            cardHudView.SetDeckHudVisible(showDeckHud);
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
                CancelCardAiming();
            }

            RefreshHud();
        }

        public void RefreshAfterRewind()
        {
            CancelCardAiming(refreshHud: false);
            ClearStagedCard(refreshHud: false);
            ClearUnitHealthPreview();
            gridMapView?.ClearCardHighlights();
            gridMapView?.ClearAttackTargets();
            cardHudView?.HidePrompt();
            RefreshHud();
        }

        public void ShowSkillTargetPrompt(
            string cardName,
            int rawDamage,
            int affectedEnemyCount = 1)
        {
            if (affectedEnemyCount > 1)
            {
                cardHudView?.ShowPrompt(
                    $"{cardName}：范围命中 {affectedEnemyCount} 名敌人，主目标预计 {rawDamage} 点魔法伤害（Q/E 切换目标，左键或空格确认，右键取消）");
                return;
            }

            cardHudView?.ShowPrompt(
                $"{cardName}：预计 {rawDamage} 点魔法伤害（Q/E 切换目标，左键或空格确认，右键取消）");
        }

        public void HidePrompt()
        {
            if (!IsAimingCard)
            {
                cardHudView?.HidePrompt();
            }
        }

        public void CancelCardAiming(bool refreshHud = true)
        {
            if (activeCard != null)
            {
                cardHudView?.SetDraggingCardVisual(activeCard.InstanceId, false);
            }

            activeCard = null;
            isDraggingCard = false;
            validAimGrids.Clear();
            validAimGridList.Clear();

            ClearUnitHealthPreview();
            selectionController?.RefreshHoveredUnitInfo(null);
            cardHudView?.HideAimArrow();
            cardHudView?.HidePrompt();
            gridMapView?.ClearCardHighlights();
            gridMapView?.ClearAttackTargets();
            gridMapView?.ClearHovered();

            if (refreshHud)
            {
                RefreshHud();
            }
        }

        public bool TryHandleGridClick(GridCoord grid)
        {
            if (!IsAimingCard || isDraggingCard)
            {
                return false;
            }

            if (validAimGrids.Contains(grid))
            {
                CommitAimedGrid(grid);
            }
            else
            {
                CancelCardAiming();
            }

            return true;
        }

        public void HandleHoverGrid(GridCoord? grid)
        {
            if (!IsAimingCard)
            {
                return;
            }

            if (!grid.HasValue || !context.Map.IsInside(grid.Value))
            {
                gridMapView?.ClearHovered();
                UpdateActiveTargetCursor(null);
                ClearUnitHealthPreview();
                selectionController?.RefreshHoveredUnitInfo(null);
                return;
            }

            GridCoord coord = grid.Value;
            gridMapView?.SetHovered(coord);
            selectionController?.RefreshHoveredUnitInfo(coord);

            if (validAimGrids.Contains(coord))
            {
                UpdateActiveTargetCursor(coord);
                ShowAimHoverHealthPreview(coord);
            }
            else
            {
                UpdateActiveTargetCursor(null);
                ClearUnitHealthPreview();
            }
        }

        private void OnCardDragStarted(
            BattleCardItemView itemView,
            PointerEventData eventData)
        {
            if (itemView == null ||
                itemView.BoundCard == null ||
                !CanPlayCard(itemView.BoundCard) ||
                (selectionController != null && selectionController.IsBusyForCardInteraction))
            {
                return;
            }

            BeginAiming(
                itemView.BoundCard,
                itemView.GetAccentColor(),
                dragging: true,
                eventData != null ? eventData.position : itemView.GetScreenCenter());
        }

        private void OnCardDragged(
            BattleCardItemView itemView,
            PointerEventData eventData)
        {
            if (!IsAimingCard ||
                !isDraggingCard ||
                itemView == null ||
                itemView.BoundCard == null ||
                itemView.BoundCard.InstanceId != activeCard.InstanceId ||
                eventData == null)
            {
                return;
            }

            UpdateAimArrowAndPreview(eventData.position);
        }

        private void OnCardDragEnded(
            BattleCardItemView itemView,
            PointerEventData eventData)
        {
            if (!IsAimingCard || !isDraggingCard)
            {
                return;
            }

            if (eventData != null &&
                !IsPointerOverBlockingUi() &&
                gridPointerController != null &&
                gridPointerController.TryGetGridUnderPointer(
                    eventData.position,
                    out GridCoord dropGrid) &&
                validAimGrids.Contains(dropGrid))
            {
                CommitAimedGrid(dropGrid);
                return;
            }

            CancelCardAiming();
        }

        private void OnCardClicked(BattleCardItemView itemView)
        {
            if (itemView == null || itemView.BoundCard == null)
            {
                return;
            }

            if (IsAimingCard &&
                activeCard.InstanceId == itemView.BoundCard.InstanceId &&
                !isDraggingCard)
            {
                CancelCardAiming();
                return;
            }

            if (!CanPlayCard(itemView.BoundCard) ||
                (selectionController != null && selectionController.IsBusyForCardInteraction))
            {
                return;
            }

            BeginAiming(
                itemView.BoundCard,
                itemView.GetAccentColor(),
                dragging: false,
                Input.mousePosition);
        }

        private void OnStagedCardClicked(CardInstanceId id)
        {
            if (stagedCard == null ||
                stagedCard.InstanceId != id ||
                isExternalInputSuspended ||
                (selectionController != null && selectionController.IsBusyForCardInteraction))
            {
                return;
            }

            ClearStagedCard(refreshHud: true);
            gridMapView?.ClearCardHighlights();
            cardHudView?.HidePrompt();
        }

        private void OnPointerMoved(Vector2 screenPosition)
        {
            if (!IsAimingCard || isDraggingCard)
            {
                return;
            }

            UpdateAimArrowAndPreview(screenPosition);
        }

        private void BeginAiming(
            CardInstance card,
            Color accentColor,
            bool dragging,
            Vector2 initialPointerPosition)
        {
            CancelCardAiming(refreshHud: false);
            selectionController?.CancelForCardTargeting();

            activeCard = card;
            isDraggingCard = dragging;
            activeCardAccent = accentColor;

            PopulateValidAimGrids(card);
            if (validAimGridList.Count == 0)
            {
                CancelCardAiming();
                return;
            }

            RefreshHud();

            Color highlightColor = card.Profile.CastMode == CardCastMode.UnitSkill
                ? SkillCasterHighlightColor
                : TacticHighlightColor;
            gridMapView?.SetCardHighlights(validAimGridList, highlightColor);

            if (card.Profile.CastMode == CardCastMode.UnitSkill ||
                card.Profile.TargetKind != CardTargetKind.Tile)
            {
                gridMapView?.SetTargetGrids(validAimGridList, null);
            }

            cardHudView?.SetDraggingCardVisual(card.InstanceId, true);
            cardHudView?.ShowPrompt(BuildAimPrompt(card.Profile));
            UpdateAimArrowAndPreview(initialPointerPosition);
        }

        private void PopulateValidAimGrids(CardInstance card)
        {
            validAimGrids.Clear();
            validAimGridList.Clear();

            if (card.Profile.CastMode == CardCastMode.CommanderTactic)
            {
                List<GridCoord> targets = CardTargetQuery.GetValidTargetGrids(
                    context,
                    card.Profile);
                for (int i = 0; i < targets.Count; i++)
                {
                    if (validAimGrids.Add(targets[i]))
                    {
                        validAimGridList.Add(targets[i]);
                    }
                }

                return;
            }

            List<BattleUnit> casters = CardTargetQuery.GetValidCastersWithMovement(
                context,
                card.Profile);
            for (int i = 0; i < casters.Count; i++)
            {
                if (validAimGrids.Add(casters[i].CurGrid))
                {
                    validAimGridList.Add(casters[i].CurGrid);
                }
            }
        }

        private void UpdateAimArrowAndPreview(Vector2 screenPosition)
        {
            if (!IsAimingCard || cardHudView == null)
            {
                return;
            }

            Vector2 origin = cardHudView.GetCardScreenCenter(activeCard.InstanceId);
            cardHudView.ShowAimArrow(origin, screenPosition, activeCardAccent);

            if (IsPointerOverBlockingUi() || gridPointerController == null)
            {
                HandleHoverGrid(null);
                return;
            }

            if (gridPointerController.TryGetGridUnderPointer(
                    screenPosition,
                    out GridCoord grid))
            {
                HandleHoverGrid(grid);
            }
            else
            {
                HandleHoverGrid(null);
            }
        }

        private void CommitAimedGrid(GridCoord grid)
        {
            CardInstance card = activeCard;
            CancelCardAiming(refreshHud: false);

            if (card == null || context == null)
            {
                RefreshHud();
                return;
            }

            if (card.Profile.CastMode == CardCastMode.UnitSkill)
            {
                BattleUnit caster = context.Units.GetUnitByGrid(grid);
                if (caster != null && TryStageUnitSkill(card, caster))
                {
                    selectionController?.SelectUnitForStagedSkill(caster);
                    cardHudView?.ShowPrompt(
                        $"已暂存【{card.Profile.DisplayName}】给 {caster.DisplayName}（移至黄格后可在行动菜单施放，点击暂存卡可退回）");
                }
                else
                {
                    RefreshHud();
                }

                return;
            }

            if (!TryBuildCommanderTarget(card.Profile, grid, out CardPlayTarget playTarget))
            {
                RefreshHud();
                return;
            }

            BattleCommandResult result = commandProcessor.Execute(
                new PlayCardCommand(card.InstanceId, playTarget));

            if (!result.IsSuccess)
            {
                Debug.LogWarning(result.ErrorMessage);
                RefreshHud();
                return;
            }

            if (result.CardPlayResult.HasValue)
            {
                ApplyCommanderCardFeedback(result.CardPlayResult.Value);
            }

            RefreshHud();

            if (result.BattleOutcome.HasValue)
            {
                selectionController?.EnterBattleEnded(result.BattleOutcome.Value);
            }
        }

        private bool TryBuildCommanderTarget(
            CardProfile profile,
            GridCoord grid,
            out CardPlayTarget playTarget)
        {
            if (profile.TargetKind == CardTargetKind.Tile)
            {
                playTarget = CardPlayTarget.ForTile(grid);
                return true;
            }

            BattleUnit targetUnit = context.Units.GetUnitByGrid(grid);
            if (targetUnit == null || targetUnit.IsDead)
            {
                playTarget = default;
                return false;
            }

            playTarget = CardPlayTarget.ForUnit(targetUnit.Id);
            return true;
        }

        private void ApplyCommanderCardFeedback(CardPlayResult playResult)
        {
            switch (playResult.EffectKind)
            {
                case CardEffectKind.SetTerrain:
                    if (playResult.TargetGrid.HasValue)
                    {
                        GridCoord grid = playResult.TargetGrid.Value;
                        gridMapView?.RefreshTile(context.Map, grid);
                        if (gridMapView != null)
                        {
                            combatPresentationController?.ShowCardFeedback(
                                gridMapView.GetWorldPosition(grid),
                                playResult.CardName,
                                new Color(1f, 0.85f, 0.35f, 1f));
                        }
                    }

                    break;

                case CardEffectKind.GrantShield:
                    unitsViewController?.RefreshAfterCommand(context);
                    if (playResult.TargetUnitId.HasValue &&
                        unitsViewController != null &&
                        unitsViewController.TryGetUnitViewById(
                            playResult.TargetUnitId.Value,
                            out BattleUnitView shieldView))
                    {
                        combatPresentationController?.ShowCardFeedback(
                            shieldView.transform.position,
                            $"+{playResult.AppliedAmount} 护盾",
                            new Color(0.55f, 0.94f, 1f, 1f));
                    }

                    break;

                case CardEffectKind.GrantTurnMovement:
                    unitsViewController?.RefreshAfterCommand(context);
                    if (playResult.TargetUnitId.HasValue &&
                        unitsViewController != null &&
                        unitsViewController.TryGetUnitViewById(
                            playResult.TargetUnitId.Value,
                            out BattleUnitView moveView))
                    {
                        combatPresentationController?.ShowCardFeedback(
                            moveView.transform.position,
                            $"+{playResult.AppliedAmount} 移动",
                            new Color(0.45f, 1f, 0.58f, 1f));
                    }

                    break;
            }
        }

        private void UpdateActiveTargetCursor(GridCoord? activeGrid)
        {
            if (gridMapView == null || activeCard == null)
            {
                return;
            }

            if (activeCard.Profile.CastMode == CardCastMode.UnitSkill ||
                activeCard.Profile.TargetKind != CardTargetKind.Tile)
            {
                gridMapView.SetTargetGrids(validAimGridList, activeGrid);
            }
        }

        private void ShowAimHoverHealthPreview(GridCoord grid)
        {
            if (activeCard == null ||
                context == null ||
                unitsViewController == null ||
                activeCard.Profile.CastMode != CardCastMode.CommanderTactic)
            {
                ClearUnitHealthPreview();
                return;
            }

            BattleUnit hoveredUnit = context.Units.GetUnitByGrid(grid);
            if (hoveredUnit == null ||
                hoveredUnit.IsDead ||
                !unitsViewController.TryGetUnitViewById(
                    hoveredUnit.Id,
                    out BattleUnitView unitView))
            {
                ClearUnitHealthPreview();
                return;
            }

            if (!ReferenceEquals(previewedHealthUnitView, unitView))
            {
                ClearUnitHealthPreview();
                previewedHealthUnitView = unitView;
            }

            if (activeCard.Profile.EffectKind == CardEffectKind.GrantShield)
            {
                unitView.ShowShieldPreview(activeCard.Profile.Power);
            }
            else
            {
                ClearUnitHealthPreview();
            }
        }

        private void ClearUnitHealthPreview()
        {
            if (previewedHealthUnitView != null)
            {
                previewedHealthUnitView.ClearHealthPreview();
                previewedHealthUnitView = null;
            }
        }

        private void OnProcessorStateChanged(BattleContext _)
        {
            ValidateStagedCard(refreshHudOnChange: false);
            RefreshHud();
        }

        private void OnPhaseChanged(BattlePhaseTransitionResult transition)
        {
            CancelCardAiming(refreshHud: false);
            if (transition.NewPhase != BattlePhase.PlayerPhase)
            {
                ClearStagedCard(refreshHud: false);
            }
            else
            {
                ValidateStagedCard(refreshHudOnChange: false);
            }

            RefreshHud();
        }

        private static string BuildAimPrompt(CardProfile profile)
        {
            if (profile.CastMode == CardCastMode.UnitSkill)
            {
                return $"【{profile.DisplayName}】拖拽或点击一名高亮未行动友军作为施法者（右键取消）";
            }

            return profile.TargetKind == CardTargetKind.Tile
                ? $"【{profile.DisplayName}】拖拽或点击高亮可行走地块生效（右键取消）"
                : $"【{profile.DisplayName}】拖拽或点击高亮目标单位生效（右键取消）";
        }

        private static bool IsPointerOverBlockingUi()
        {
            return EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject();
        }

        public void Dispose()
        {
            if (cardHudView != null)
            {
                cardHudView.CardDragStarted -= OnCardDragStarted;
                cardHudView.CardDragged -= OnCardDragged;
                cardHudView.CardDragEnded -= OnCardDragEnded;
                cardHudView.CardClicked -= OnCardClicked;
                cardHudView.StagedCardClicked -= OnStagedCardClicked;
            }

            if (commandProcessor != null)
            {
                commandProcessor.StateChanged -= OnProcessorStateChanged;
            }

            if (turnController != null)
            {
                turnController.PhaseChanged -= OnPhaseChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.PointerMoved -= OnPointerMoved;
            }

            CancelCardAiming(refreshHud: false);
            ClearStagedCard(refreshHud: false);
        }
    }
}
