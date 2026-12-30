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
        private bool pendingHandFlow;
        private bool isMulliganActive;
        private readonly HashSet<CardInstanceId> mulliganSelectedIds = new();
        private Action onMulliganCompleted;

        public bool IsAimingCard => activeCard != null;
        public bool IsMulliganActive => isMulliganActive;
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
            FlushPendingCardFlowAnimations(initialDelay: 0.18f);
        }

        public void BeginInlineMulligan(Action onCompleted)
        {
            if (context?.Cards == null || !context.Cards.IsMulliganPending)
            {
                onCompleted?.Invoke();
                return;
            }

            CancelCardAiming(refreshHud: false);
            mulliganSelectedIds.Clear();
            isMulliganActive = true;
            onMulliganCompleted = onCompleted;
            RefreshHud();
        }

        public void CancelInlineMulligan()
        {
            if (!isMulliganActive && mulliganSelectedIds.Count == 0 && onMulliganCompleted == null)
            {
                return;
            }

            isMulliganActive = false;
            mulliganSelectedIds.Clear();
            onMulliganCompleted = null;
            cardHudView?.SetMulliganBarState(false, 0, 0, 0, null);
        }

        private void ConfirmInlineMulligan()
        {
            if (!isMulliganActive || context?.Cards == null)
            {
                return;
            }

            context.Cards.ApplyOpeningMulligan(mulliganSelectedIds, context.BattleRandom);
            isMulliganActive = false;
            mulliganSelectedIds.Clear();
            cardHudView?.SetMulliganBarState(false, 0, 0, 0, null);
            RefreshHud();
            cardHudView?.PlayDrawPilePulse();
            FlushPendingCardFlowAnimations(initialDelay: 0.04f);

            Action cb = onMulliganCompleted;
            onMulliganCompleted = null;
            cb?.Invoke();
        }

        public bool CanPlayCard(CardInstance card)
        {
            if (context == null ||
                card == null ||
                isMulliganActive ||
                isExternalInputSuspended ||
                context.Turns.CurrentPhase != BattlePhase.PlayerPhase ||
                !context.Cards.TryGetHandCard(card.InstanceId, out _))
            {
                return false;
            }

            if (context.Rules != null &&
                !context.Rules.CanPlayCard(context, card.Profile, out _))
            {
                return false;
            }

            int effectiveCost = context.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                : card.Profile.EnergyCost;
            if (!context.Energy.CanSpend(effectiveCost))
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

        internal void RefreshRecoveredCards()
        {
            // A card cast consumes its own discard/exhaust event and the follow-up draws together.
            var pending = context.Cards.PendingFlowEvents;
            bool casting = false;
            for (int i = 0; i < pending.Count; i++)
                if (pending[i].Kind == CardFlowEventKind.PlayedToDiscard ||
                    pending[i].Kind == CardFlowEventKind.PlayedToExhaust) casting = true;
            if (!casting) pendingHandFlow = true;
            RefreshHud();
        }

        public void FlushPendingCardFlowAnimations(float initialDelay = 0f)
        {
            if (context?.Cards == null)
            {
                return;
            }

            FlushPendingCardFlowAnimations(context.Cards.DrainFlowEvents(), initialDelay);
        }

        private void FlushPendingCardFlowAnimations(List<CardFlowEvent> events, float initialDelay)
        {
            if (events.Count == 0)
            {
                return;
            }

            if (cardHudView != null)
            {
                cardHudView.PlayFlowEvents(
                    events,
                    context,
                    iconLookup,
                    OnRevelationCardImpact,
                    initialDelay);
            }
            else
            {
                for (int i = 0; i < events.Count; i++)
                {
                    if (events[i].Kind == CardFlowEventKind.RevealedOnDraw)
                    {
                        OnRevelationCardImpact(events[i].Card);
                    }
                }
            }
        }

        public void PlayUnitSkillCastAnimation(CardInstance card)
        {
            if (card == null || context == null)
            {
                return;
            }

            Vector2 startScreenPos = cardHudView != null
                ? cardHudView.GetStagedSlotScreenCenter()
                : new Vector2(Screen.width * 0.16f, Screen.height * 0.16f);
            int effectiveCost = context.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                : card.Profile.EnergyCost;
            Sprite icon = iconLookup?.Invoke(card.Profile.CardId);

            DrainCommandAndPlayAnimations(card, icon, effectiveCost, startScreenPos);
        }

        private void OnRevelationCardImpact(CardInstance card)
        {
            if (context == null || unitsViewController == null)
            {
                return;
            }

            unitsViewController.RefreshAfterCommand(context);
            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (unit.IsOnBoard &&
                    unit.Fac == Faction.Player &&
                    unitsViewController.TryGetUnitViewById(unit.Id, out BattleUnitView unitView))
                {
                    combatPresentationController?.ShowCardFeedback(
                        unitView.transform.position,
                        "-1 移动",
                        new Color(1f, 0.42f, 0.48f, 1f));
                }
            }
        }

        private void DrainCommandAndPlayAnimations(
            CardInstance playedCard,
            Sprite icon,
            int effectiveCost,
            Vector2 startScreenPos)
        {
            bool exhaust = playedCard.Profile.ExhaustsOnPlay;
            if (context?.Cards != null)
            {
                List<CardFlowEvent> drained = context.Cards.DrainFlowEvents();
                var followUpDraws = new List<CardFlowEvent>();
                for (int i = 0; i < drained.Count; i++)
                {
                    CardFlowEvent ev = drained[i];
                    if ((ev.Kind == CardFlowEventKind.PlayedToDiscard ||
                         ev.Kind == CardFlowEventKind.PlayedToExhaust) &&
                        ev.Card != null &&
                        ev.Card.InstanceId == playedCard.InstanceId)
                    {
                        exhaust = ev.Exhausted;
                        continue;
                    }

                    followUpDraws.Add(ev);
                }

                cardHudView?.PlayCardCastAnimation(
                    playedCard,
                    icon,
                    effectiveCost,
                    startScreenPos,
                    exhaust);

                FlushPendingCardFlowAnimations(followUpDraws, 0f);

                return;
            }

            cardHudView?.PlayCardCastAnimation(
                playedCard,
                icon,
                effectiveCost,
                startScreenPos,
                exhaust);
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
            if (stagedCard.Profile.TargetKind == CardTargetKind.Direction)
            {
                List<CardinalDirection> validDirs = CardTargetQuery.GetValidDirections(
                    context,
                    stagedCard.Profile,
                    unit.Id,
                    destination);
                for (int d = 0; d < validDirs.Count; d++)
                {
                    List<BattleUnit> dirTargets = CardTargetQuery.GetAffectedEnemyTargetsInShape(
                        context,
                        stagedCard.Profile,
                        unit,
                        destination,
                        validDirs[d]);
                    for (int t = 0; t < dirTargets.Count; t++)
                    {
                        if (!validTargets.Contains(dirTargets[t]))
                        {
                            validTargets.Add(dirTargets[t]);
                        }
                    }
                }

                return validDirs.Count > 0;
            }

            if (stagedCard.Profile.TargetKind == CardTargetKind.Self)
            {
                if (CardTargetQuery.IsSelfBuffOnlyCard(stagedCard.Profile))
                {
                    validTargets.Add(unit);
                    return true;
                }

                List<BattleUnit> shapeTargets = CardTargetQuery.IsAllyHealingCard(stagedCard.Profile)
                    ? CardTargetQuery.GetAffectedAllyTargetsInShape(
                        context,
                        stagedCard.Profile,
                        unit,
                        destination)
                    : CardTargetQuery.GetAffectedEnemyTargetsInShape(
                        context,
                        stagedCard.Profile,
                        unit,
                        destination);
                for (int i = 0; i < shapeTargets.Count; i++)
                {
                    if (!validTargets.Contains(shapeTargets[i]))
                    {
                        validTargets.Add(shapeTargets[i]);
                    }
                }

                return validTargets.Count > 0;
            }

            List<GridCoord> grids = CardTargetQuery.GetValidTargetGrids(
                context,
                stagedCard.Profile,
                unit.Id,
                destination);

            for (int i = 0; i < grids.Count; i++)
            {
                BattleUnit target = context.Units.GetUnitByGrid(grids[i]);
                if (target != null && target.IsOnBoard && !validTargets.Contains(target))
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

            int stagedCost = context != null && context.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, stagedCard.Profile)
                : stagedCard.Profile.EnergyCost;
            bool valid = context != null &&
                context.Turns.CurrentPhase == BattlePhase.PlayerPhase &&
                context.Cards.TryGetHandCard(stagedCard.InstanceId, out _) &&
                (context.Rules == null || context.Rules.CanPlayCard(context, stagedCard.Profile, out _)) &&
                context.Energy.CanSpend(stagedCost);

            if (valid)
            {
                BattleUnit caster = context.Units.GetUnitById(stagedCasterUnitId.Value);
                valid = caster != null &&
                    caster.IsOnBoard &&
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

            if (isMulliganActive)
            {
                bool showMulliganHud = context.Turns.CurrentPhase == BattlePhase.PlayerPhase;
                cardHudView.Refresh(
                    context,
                    canInteract: false,
                    CanPlayCard,
                    iconLookup,
                    selectedCardId: null,
                    stagedCardId: null,
                    mulliganSelectedIds: mulliganSelectedIds);
                cardHudView.SetDeckHudVisible(showMulliganHud);
                cardHudView.SetMulliganBarState(
                    showMulliganHud,
                    mulliganSelectedIds.Count,
                    context.Cards != null ? context.Cards.Hand.Count : 0,
                    context.Cards != null ? context.Cards.DeferredWeaknessCount : 0,
                    ConfirmInlineMulligan);
                return;
            }

            cardHudView.SetMulliganBarState(false, 0, 0, 0, null);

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
            // PhaseChanged precedes CompletePhaseTransition. The latter restores the hand
            // after enemy combat and trap animations and calls RefreshHud again.
            if (pendingHandFlow && showDeckHud && cardHudView.IsHandVisible)
            {
                pendingHandFlow = false;
                FlushPendingCardFlowAnimations();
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
                CancelCardAiming();
            }

            RefreshHud();
        }

        public void RefreshAfterRewind()
        {
            pendingHandFlow = false;
            cardHudView?.CancelAllCardAnimations();
            context?.Cards?.DrainFlowEvents();
            CancelCardAiming(refreshHud: false);
            ClearStagedCard(refreshHud: false);
            ClearUnitHealthPreview();
            gridMapView?.ClearCardHighlights();
            gridMapView?.ClearAttackTargets();
            cardHudView?.HidePrompt();
            RefreshHud();
        }

        public void ShowCustomPrompt(string message)
        {
            if (!string.IsNullOrEmpty(message))
            {
                cardHudView?.ShowPrompt(message);
            }
        }

        public void ShowSkillTargetPrompt(
            string cardName,
            int rawDamage,
            int affectedEnemyCount = 1,
            bool isPhysical = false)
        {
            string dmgTypeLabel = isPhysical ? "物理" : "魔法";
            if (affectedEnemyCount > 1)
            {
                cardHudView?.ShowPrompt(
                    $"{cardName}：范围命中 {affectedEnemyCount} 名敌人，主目标预计 {rawDamage} 点{dmgTypeLabel}伤害（左键或空格确认，右键取消）");
                return;
            }

            cardHudView?.ShowPrompt(
                $"{cardName}：预计 {rawDamage} 点{dmgTypeLabel}伤害（Q/E 切换目标，左键或空格确认，右键取消）");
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

            if (TryHandleSelfCommanderDrop(grid))
            {
                return true;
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

        private bool TryHandleSelfCommanderDrop(GridCoord grid)
        {
            if (activeCard == null ||
                activeCard.Profile.CastMode != CardCastMode.CommanderTactic ||
                activeCard.Profile.TargetKind != CardTargetKind.Self ||
                context == null ||
                !context.Map.IsInside(grid))
            {
                return false;
            }

            CommitAimedGrid(grid);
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
            if (isMulliganActive ||
                itemView == null ||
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
                (validAimGrids.Contains(dropGrid) ||
                 (activeCard.Profile.CastMode == CardCastMode.CommanderTactic &&
                  activeCard.Profile.TargetKind == CardTargetKind.Self &&
                  context != null &&
                  context.Map.IsInside(dropGrid))))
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

            if (isMulliganActive)
            {
                CardInstanceId id = itemView.BoundCard.InstanceId;
                if (!mulliganSelectedIds.Remove(id))
                {
                    mulliganSelectedIds.Add(id);
                }

                RefreshHud();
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
                if (card.Profile.TargetKind == CardTargetKind.Self)
                {
                    foreach (BattleUnit unit in context.Units.AllUnits)
                    {
                        if (unit.IsOnBoard && unit.Fac == Faction.Player && validAimGrids.Add(unit.CurGrid))
                        {
                            validAimGridList.Add(unit.CurGrid);
                        }
                    }

                    return;
                }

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
            Vector2 cardStartScreenPos = card != null && cardHudView != null
                ? cardHudView.GetCardScreenCenter(card.InstanceId)
                : new Vector2(Screen.width * 0.5f, 120f);
            CancelCardAiming(refreshHud: false);

            if (card == null || context == null)
            {
                RefreshHud();
                return;
            }

            int effectiveCost = context.Rules != null
                ? context.Rules.GetEffectiveEnergyCost(context, card.Profile)
                : card.Profile.EnergyCost;
            Sprite icon = iconLookup?.Invoke(card.Profile.CardId);

            if (card.Profile.CastMode == CardCastMode.UnitSkill)
            {
                BattleUnit caster = context.Units.GetUnitByGrid(grid);
                if (caster != null && TryStageUnitSkill(card, caster))
                {
                    cardHudView?.PlayStageCardAnimation(
                        card,
                        icon,
                        effectiveCost,
                        cardStartScreenPos);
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
            DrainCommandAndPlayAnimations(card, icon, effectiveCost, cardStartScreenPos);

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
            if (profile.TargetKind == CardTargetKind.Self)
            {
                playTarget = CardPlayTarget.ForSelf();
                return true;
            }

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
            if (playResult.TargetGrid.HasValue &&
                context.Map.IsInside(playResult.TargetGrid.Value) &&
                playResult.TargetUnitId == null)
            {
                GridCoord grid = playResult.TargetGrid.Value;
                if (playResult.PreviousTerrain != playResult.NewTerrain)
                {
                    gridMapView?.RefreshTile(context.Map, grid);
                }

                gridMapView?.RefreshOverlay(context.Map, grid);
                if (gridMapView != null)
                {
                    string feedbackLabel = playResult.NewTerrain == TerrainType.Wall
                        ? "筑起城墙"
                        : playResult.CardName;
                    if (context.Map.TryGetOverlay(grid, out TileOverlayInstance overlay))
                    {
                        feedbackLabel = overlay.Type switch
                        {
                            TileOverlayType.Trap => "已埋设暗置陷阱",
                            TileOverlayType.Mist => "迷雾笼罩",
                            _ => feedbackLabel
                        };
                    }

                    combatPresentationController?.ShowCardFeedback(
                        gridMapView.GetWorldPosition(grid),
                        feedbackLabel,
                        new Color(1f, 0.85f, 0.35f, 1f));
                }

                return;
            }

            unitsViewController?.RefreshAfterCommand(context);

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

                case CardEffectKind.Composable:
                    if (playResult.UnitHits != null && playResult.UnitHits.Count > 0)
                    {
                        for (int i = 0; i < playResult.UnitHits.Count; i++)
                        {
                            CardUnitHitResult hit = playResult.UnitHits[i];
                            if (unitsViewController != null &&
                                unitsViewController.TryGetUnitViewById(hit.UnitId, out BattleUnitView unitView))
                            {
                                ResolveComposableHitFeedback(
                                    playResult,
                                    hit,
                                    out string label,
                                    out Color color);
                                combatPresentationController?.ShowCardFeedback(
                                    unitView.transform.position + Vector3.up * (hit.HealApplied > 0 ? .45f : 0f),
                                    label,
                                    color);
                            }
                        }
                    }
                    else if (playResult.TargetUnitId == null && gridMapView != null)
                    {
                        // Self-target commander card cleared (e.g., 法力短缺)
                        foreach (BattleUnit unit in context.Units.AllUnits)
                        {
                            if (unit.IsOnBoard &&
                                unit.Fac == Faction.Player &&
                                unitsViewController != null &&
                                unitsViewController.TryGetUnitViewById(unit.Id, out BattleUnitView commanderView))
                            {
                                combatPresentationController?.ShowCardFeedback(
                                    commanderView.transform.position,
                                    $"已解除【{playResult.CardName}】",
                                    new Color(0.76f, 0.62f, 1f, 1f));
                                break;
                            }
                        }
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

            int shieldPower = 0;
            if (activeCard.Profile.EffectKind == CardEffectKind.GrantShield)
            {
                shieldPower = activeCard.Profile.Power;
            }
            else if (activeCard.Profile.Effects != null)
            {
                for (int i = 0; i < activeCard.Profile.Effects.Count; i++)
                {
                    if (activeCard.Profile.Effects[i].Kind == CardEffectAtomKind.ApplyStatus &&
                        activeCard.Profile.Effects[i].StatusType == UnitStatusType.Shield)
                    {
                        shieldPower += activeCard.Profile.Effects[i].Power;
                    }
                }
            }

            int healPower = CardTargetQuery.GetTotalHealPower(activeCard.Profile);

            if (shieldPower > 0)
            {
                unitView.ShowShieldPreview(shieldPower, healPower);
            }
            else if (healPower > 0)
            {
                unitView.ShowHealPreview(healPower);
            }
            else
            {
                ClearUnitHealthPreview();
            }
        }

        private static void ResolveComposableHitFeedback(
            CardPlayResult playResult,
            CardUnitHitResult hit,
            out string label,
            out Color color)
        {
            if (hit.HealApplied > 0)
            {
                label = $"+{hit.HealApplied} HP";
                color = new Color(0.38f, 0.96f, 0.54f, 1f);
                return;
            }

            if (hit.AppliedStatus.HasValue)
            {
                switch (hit.AppliedStatus.Value)
                {
                    case UnitStatusType.Shield:
                        label = $"+{hit.StatusAmount} 盾";
                        color = new Color(0.55f, 0.94f, 1f, 1f);
                        return;
                    case UnitStatusType.MovementDelta:
                        label = hit.StatusAmount >= 0
                            ? $"移动 +{hit.StatusAmount}"
                            : $"移动 {hit.StatusAmount}";
                        color = hit.StatusAmount >= 0
                            ? new Color(0.45f, 1f, 0.58f, 1f)
                            : new Color(0.95f, 0.62f, 0.34f, 1f);
                        return;
                    case UnitStatusType.NextStrikeDamageBonus:
                        label = $"下次攻击 +{hit.StatusAmount}";
                        color = new Color(1f, 0.56f, 0.30f, 1f);
                        return;
                    case UnitStatusType.NextStrikeCritBonus:
                        label = $"下次暴击 +{hit.StatusAmount}%";
                        color = new Color(0.98f, 0.84f, 0.32f, 1f);
                        return;
                    case UnitStatusType.AttackSpeedBonus:
                        label = $"攻速 +{hit.StatusAmount}";
                        color = new Color(0.36f, 0.95f, 0.72f, 1f);
                        return;
                    case UnitStatusType.ApplyPoisonOnHit:
                        label = "武器淬毒";
                        color = new Color(0.62f, 0.94f, 0.32f, 1f);
                        return;
                }
            }

            label = playResult.EffectKind == CardEffectKind.Composable &&
                    hit.ShieldAbsorbed == 0 &&
                    hit.DamageDealt == 0 &&
                    !hit.AppliedStatus.HasValue
                ? "生命已满"
                : playResult.CardName;
            color = new Color(0.68f, 0.96f, 0.78f, 1f);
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

            if (transition.NewPhase == BattlePhase.PlayerPhase)
            {
                if (cardHudView == null) FlushPendingCardFlowAnimations();
                else pendingHandFlow = true;
            }
            RefreshHud();
        }

        private static string BuildAimPrompt(CardProfile profile)
        {
            if (profile.CastMode == CardCastMode.UnitSkill)
            {
                return $"【{profile.DisplayName}】拖拽或点击一名高亮未行动友军作为施法者（右键取消）";
            }

            if (profile.TargetKind == CardTargetKind.Self)
            {
                return $"【{profile.DisplayName}】点击或拖至战场任意处花费能量解除（右键取消）";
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
            pendingHandFlow = false;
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

            CancelInlineMulligan();
            CancelCardAiming(refreshHud: false);
            ClearStagedCard(refreshHud: false);
            cardHudView?.CancelAllCardAnimations();
        }
    }
}
