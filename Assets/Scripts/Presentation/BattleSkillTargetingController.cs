using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public enum SkillTargetingMode
    {
        None,
        SingleTarget,
        DirectionalAiming,
        DirectionalConfirming,
        SelfDiamondConfirming
    }

    /// <summary>
    /// Coordinates CardSkillTargeting state, 2-step directional AOE aiming -> confirmation forecast,
    /// self-centered diamond AOE previews, and single-target skill selection.
    /// </summary>
    public sealed class BattleSkillTargetingController
    {
        private static readonly Color ValidDirectionAnchorColor =
            new Color(0.90f, 0.20f, 0.20f, 0.78f);
        private static readonly Color ActiveDirectionAnchorBaseColor =
            new Color(0.96f, 0.18f, 0.16f, 0.90f);
        private static readonly Color ActiveDirectionAnchorPulseColor =
            new Color(1.0f, 0.58f, 0.16f, 0.90f);
        private static readonly Color AoePulseBaseColor =
            new Color(1.0f, 0.56f, 0.14f, 0.06f);
        private static readonly Color AoePulsePeakColor =
            new Color(1.0f, 0.56f, 0.14f, 0.78f);
        private const float AoePulseSpeed = 3.8f;
        private static readonly Color DiamondHighlightColor =
            new Color(0.69f, 0.42f, 0.96f, 0.68f);
        private static readonly Color AllyHealDiamondHighlightColor =
            new Color(0.28f, 0.88f, 0.52f, 0.66f);

        private BattleContext context;
        private GridMapView gridMapView;
        private BattleUnitsViewController unitsViewController;
        private BattleForecastView forecastView;
        private BattleCardInteractionController cardInteractionController;

        private readonly BattleTargetSelection targetSelection = new();
        private readonly List<BattleUnit> previewedHealthTargets = new();
        private readonly List<CardinalDirection> validDirections = new();
        private readonly List<GridCoord> validDirectionAdjacentGrids = new();
        private readonly List<BattleUnit> currentAffectedEnemies = new();
        private readonly List<BattleUnit> currentAffectedAllies = new();

        public SkillTargetingMode Mode { get; private set; }
        public BattleUnit Caster { get; private set; }
        public CardInstance ActiveCard { get; private set; }
        public GridCoord CasterDestination { get; private set; }
        public CardinalDirection HoveredDirection { get; private set; }
        public CardinalDirection LockedDirection { get; private set; }
        public BattleUnit PrimaryTarget { get; private set; }
        public IReadOnlyList<CardinalDirection> ValidDirections => validDirections;
        public IReadOnlyList<GridCoord> ValidDirectionAdjacentGrids => validDirectionAdjacentGrids;
        public IReadOnlyList<BattleUnit> CurrentAffectedEnemies => currentAffectedEnemies;
        public IReadOnlyList<BattleUnit> CurrentAffectedAllies => currentAffectedAllies;
        public bool IsActive => Mode != SkillTargetingMode.None;

        public void Bind(
            BattleContext battleContext,
            GridMapView mapView,
            BattleUnitsViewController unitsController,
            BattleForecastView resultView,
            BattleCardInteractionController cardController)
        {
            context = battleContext;
            gridMapView = mapView;
            unitsViewController = unitsController;
            forecastView = resultView;
            cardInteractionController = cardController;
        }

        public bool Begin(
            BattleUnit caster,
            CardInstance card,
            GridCoord casterDestination,
            List<BattleUnit> fallbackTargets,
            BattleUnit preselectedTarget = null,
            CardinalDirection? prelockedDirection = null)
        {
            ClearVisuals();
            ResetState();

            if (context == null || caster == null || card == null)
            {
                return false;
            }

            Caster = caster;
            ActiveCard = card;
            CasterDestination = casterDestination;

            CardProfile profile = card.Profile;
            if (profile.TargetKind == CardTargetKind.Direction &&
                profile.AreaShape.Kind == CardAreaShapeKind.DirectionalPattern)
            {
                validDirections.Clear();
                validDirections.AddRange(
                    CardTargetQuery.GetValidDirections(
                        context,
                        profile,
                        caster.Id,
                        casterDestination));
                if (validDirections.Count == 0)
                {
                    ResetState();
                    return false;
                }

                validDirectionAdjacentGrids.Clear();
                for (int i = 0; i < validDirections.Count; i++)
                {
                    GridCoord adj = GetAdjacentGrid(casterDestination, validDirections[i]);
                    if (context.Map.IsInside(adj))
                    {
                        validDirectionAdjacentGrids.Add(adj);
                    }
                }

                if (prelockedDirection.HasValue && validDirections.Contains(prelockedDirection.Value))
                {
                    HoveredDirection = prelockedDirection.Value;
                    LockedDirection = prelockedDirection.Value;
                    Mode = SkillTargetingMode.DirectionalConfirming;
                    RefreshDirectionalConfirmPreview(preselectedTarget);
                    return true;
                }

                HoveredDirection = validDirections[0];
                Mode = SkillTargetingMode.DirectionalAiming;
                RefreshDirectionalAimPreview();
                return true;
            }

            if (profile.TargetKind == CardTargetKind.Self &&
                CardTargetQuery.IsSelfBuffOnlyCard(profile))
            {
                PrimaryTarget = caster;
                Mode = SkillTargetingMode.SelfDiamondConfirming;
                gridMapView?.SetCardHighlights(
                    new[] { casterDestination },
                    new Color(0.28f, 0.82f, 0.96f, 0.72f));
                cardInteractionController?.ShowCustomPrompt(
                    $"{profile.DisplayName}：{profile.Description}（左键或空格确认，右键取消）");
                return true;
            }

            if (profile.TargetKind == CardTargetKind.Self &&
                profile.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond)
            {
                if (CardTargetQuery.IsAllyHealingCard(profile))
                {
                    currentAffectedAllies.Clear();
                    currentAffectedAllies.AddRange(
                        CardTargetQuery.GetAffectedAllyTargetsInShape(
                            context,
                            profile,
                            caster,
                            casterDestination));
                    if (currentAffectedAllies.Count == 0)
                    {
                        ResetState();
                        return false;
                    }

                    Mode = SkillTargetingMode.SelfDiamondConfirming;
                    RefreshSelfDiamondAllyHealPreview();
                    return true;
                }

                currentAffectedEnemies.Clear();
                currentAffectedEnemies.AddRange(
                    CardTargetQuery.GetAffectedEnemyTargetsInShape(
                        context,
                        profile,
                        caster,
                        casterDestination));
                if (currentAffectedEnemies.Count == 0)
                {
                    ResetState();
                    return false;
                }

                Mode = SkillTargetingMode.SelfDiamondConfirming;
                RefreshSelfDiamondPreview(preselectedTarget);
                return true;
            }

            if (fallbackTargets == null || fallbackTargets.Count == 0)
            {
                ResetState();
                return false;
            }

            targetSelection.Begin(fallbackTargets, preselectedTarget);
            Mode = SkillTargetingMode.SingleTarget;
            RefreshSingleTargetPreview();
            return true;
        }

        public void HandleHoverGrid(GridCoord? grid)
        {
            if (!IsActive || !grid.HasValue)
            {
                if (Mode == SkillTargetingMode.SingleTarget && !grid.HasValue)
                {
                    targetSelection.ClearHover();
                }

                return;
            }

            GridCoord coord = grid.Value;
            if (Mode == SkillTargetingMode.DirectionalAiming)
            {
                var offset = new GridCoord(coord.x - CasterDestination.x, coord.y - CasterDestination.y);
                if (TryResolveDirectionFromOffset(offset, out CardinalDirection nextDir) &&
                    nextDir != HoveredDirection)
                {
                    HoveredDirection = nextDir;
                    RefreshDirectionalAimPreview();
                }

                return;
            }

            if (Mode == SkillTargetingMode.SingleTarget)
            {
                BattleUnit target = context.Units.GetUnitByGrid(coord);
                if (targetSelection.TryHover(target))
                {
                    RefreshSingleTargetPreview();
                }
            }
        }

        public void Cycle(int delta)
        {
            if (!IsActive)
            {
                return;
            }

            if (Mode == SkillTargetingMode.DirectionalAiming)
            {
                if (validDirections.Count > 0)
                {
                    int currentIndex = validDirections.IndexOf(HoveredDirection);
                    int step = delta >= 0 ? 1 : -1;
                    int nextIndex = currentIndex < 0
                        ? 0
                        : ((currentIndex + step) % validDirections.Count + validDirections.Count) % validDirections.Count;
                    CardinalDirection nextDir = validDirections[nextIndex];
                    if (nextDir != HoveredDirection || currentAffectedEnemies.Count == 0)
                    {
                        HoveredDirection = nextDir;
                        RefreshDirectionalAimPreview();
                    }
                }
            }
            else if (Mode == SkillTargetingMode.SingleTarget && targetSelection.HasTargets)
            {
                if (delta >= 0)
                {
                    targetSelection.SelectNext();
                }
                else
                {
                    targetSelection.SelectPrevious();
                }

                RefreshSingleTargetPreview();
            }
        }

        public void HandleNavigationStep(GridDirection direction)
        {
            if (Mode == SkillTargetingMode.DirectionalAiming)
            {
                CardinalDirection mapped = direction switch
                {
                    GridDirection.Up => CardinalDirection.North,
                    GridDirection.Right => CardinalDirection.East,
                    GridDirection.Down => CardinalDirection.South,
                    GridDirection.Left => CardinalDirection.West,
                    _ => HoveredDirection
                };
                if (mapped != HoveredDirection && validDirections.Contains(mapped))
                {
                    HoveredDirection = mapped;
                    RefreshDirectionalAimPreview();
                }

                return;
            }

            if (Mode == SkillTargetingMode.SingleTarget && targetSelection.HasTargets)
            {
                if (direction == GridDirection.Left)
                {
                    Cycle(-1);
                }
                else if (direction == GridDirection.Right)
                {
                    Cycle(1);
                }
            }
        }

        public bool TryHandleGridClick(
            GridCoord grid,
            out CardPlayTarget readyTarget)
        {
            readyTarget = default;
            if (!IsActive)
            {
                return false;
            }

            if (Mode == SkillTargetingMode.DirectionalAiming)
            {
                var offset = new GridCoord(grid.x - CasterDestination.x, grid.y - CasterDestination.y);
                if (TryResolveDirectionFromOffset(offset, out CardinalDirection clickedDir) &&
                    clickedDir != HoveredDirection)
                {
                    HoveredDirection = clickedDir;
                    RefreshDirectionalAimPreview();
                }

                return TrySubmit(out readyTarget);
            }

            if (Mode == SkillTargetingMode.DirectionalConfirming ||
                Mode == SkillTargetingMode.SelfDiamondConfirming)
            {
                return TrySubmit(out readyTarget);
            }

            if (Mode == SkillTargetingMode.SingleTarget)
            {
                BattleUnit target = context.Units.GetUnitByGrid(grid);
                if (!targetSelection.TryHover(target))
                {
                    return false;
                }

                RefreshSingleTargetPreview();
                return TrySubmit(out readyTarget);
            }

            return false;
        }

        public bool TrySubmit(out CardPlayTarget readyTarget)
        {
            readyTarget = default;
            if (!IsActive || Caster == null || ActiveCard == null)
            {
                return false;
            }

            switch (Mode)
            {
                case SkillTargetingMode.DirectionalAiming:
                {
                    if (!validDirections.Contains(HoveredDirection))
                    {
                        return false;
                    }

                    LockedDirection = HoveredDirection;
                    Mode = SkillTargetingMode.DirectionalConfirming;
                    RefreshDirectionalConfirmPreview();
                    return false; // Step 1 -> Step 2 (awaiting final confirm)
                }

                case SkillTargetingMode.DirectionalConfirming:
                    readyTarget = CardPlayTarget.ForDirection(
                        LockedDirection,
                        Caster.Id,
                        CasterDestination);
                    return true;

                case SkillTargetingMode.SelfDiamondConfirming:
                    readyTarget = CardPlayTarget.ForSelf(
                        Caster.Id,
                        CasterDestination);
                    return true;

                case SkillTargetingMode.SingleTarget:
                {
                    BattleUnit target = targetSelection.ActiveTarget;
                    if (target == null)
                    {
                        return false;
                    }

                    readyTarget = CardPlayTarget.ForUnit(
                        target.Id,
                        Caster.Id,
                        CasterDestination);
                    return true;
                }

                default:
                    return false;
            }
        }

        /// <summary>
        /// Cancels one step. Returns true if skill targeting exited completely back to ActionMenu,
        /// or false if it stepped back from DirectionalConfirming to DirectionalAiming.
        /// </summary>
        public bool CancelStep()
        {
            if (Mode == SkillTargetingMode.DirectionalConfirming)
            {
                ClearPreviewedHealth();
                forecastView?.Hide();
                PrimaryTarget = null;
                Mode = SkillTargetingMode.DirectionalAiming;
                RefreshDirectionalAimPreview();
                return false;
            }

            Stop();
            return true;
        }

        public void Stop()
        {
            ClearVisuals();
            ResetState();
        }

        private void RefreshDirectionalAimPreview()
        {
            ClearPreviewedHealth();
            forecastView?.Hide();
            PrimaryTarget = null;

            var highlights = new Dictionary<GridCoord, GridMapView.CardTileHighlight>();
            currentAffectedEnemies.Clear();

            bool isHoveredValid = validDirections.Contains(HoveredDirection);
            if (isHoveredValid)
            {
                List<GridCoord> tiles = ActiveCard.Profile.AreaShape.ResolveAffectedGrids(
                    context.Map,
                    CasterDestination,
                    HoveredDirection);
                for (int i = 0; i < tiles.Count; i++)
                {
                    highlights[tiles[i]] = new GridMapView.CardTileHighlight(
                        AoePulseBaseColor,
                        AoePulsePeakColor,
                        AoePulseSpeed);
                }

                currentAffectedEnemies.AddRange(
                    CardTargetQuery.GetAffectedEnemyTargetsInShape(
                        context,
                        ActiveCard.Profile,
                        Caster,
                        CasterDestination,
                        HoveredDirection));
            }

            for (int i = 0; i < validDirections.Count; i++)
            {
                CardinalDirection dir = validDirections[i];
                GridCoord adj = GetAdjacentGrid(CasterDestination, dir);
                if (!context.Map.IsInside(adj))
                {
                    continue;
                }

                if (isHoveredValid && dir == HoveredDirection)
                {
                    highlights[adj] = highlights.ContainsKey(adj)
                        ? new GridMapView.CardTileHighlight(
                            ActiveDirectionAnchorBaseColor,
                            ActiveDirectionAnchorPulseColor,
                            AoePulseSpeed)
                        : new GridMapView.CardTileHighlight(ActiveDirectionAnchorBaseColor);
                }
                else
                {
                    highlights[adj] = new GridMapView.CardTileHighlight(ValidDirectionAnchorColor);
                }
            }

            bool hasEnemies = currentAffectedEnemies.Count > 0;
            gridMapView?.SetCardHighlights(highlights);
            gridMapView?.SetAttackTargets(
                currentAffectedEnemies,
                hasEnemies ? currentAffectedEnemies[0].Id : (UnitId?)null);

            string dirLabel = FormatDirectionName(HoveredDirection);
            string msg = hasEnemies
                ? $"【{ActiveCard.Profile.DisplayName}】朝向：{dirLabel}（可命中 {currentAffectedEnemies.Count} 名敌人），左键/空格锁定方向查看战报（右键取消）"
                : $"【{ActiveCard.Profile.DisplayName}】请指向/点击脚边红色有效方向格切换朝向（右键取消）";
            cardInteractionController?.ShowCustomPrompt(msg);
        }

        private void RefreshDirectionalConfirmPreview(BattleUnit preferredPrimary = null)
        {
            ClearPreviewedHealth();

            GridCoord focusGrid = preferredPrimary != null ? preferredPrimary.CurGrid : CasterDestination;
            if (!CardTargetQuery.TryCalculateSkillCombatForecast(
                    context,
                    ActiveCard.Profile,
                    Caster,
                    focusGrid,
                    CasterDestination,
                    LockedDirection,
                    anchorOverride: null,
                    out CombatForecastResult forecast,
                    out BattleUnit primaryTarget,
                    out List<BattleUnit> affectedEnemies))
            {
                forecastView?.Hide();
                return;
            }

            PrimaryTarget = primaryTarget;
            currentAffectedEnemies.Clear();
            currentAffectedEnemies.AddRange(affectedEnemies);

            List<GridCoord> tiles = ActiveCard.Profile.AreaShape.ResolveAffectedGrids(
                context.Map,
                CasterDestination,
                LockedDirection);
            var highlights = new Dictionary<GridCoord, GridMapView.CardTileHighlight>(tiles.Count + 1);
            for (int i = 0; i < tiles.Count; i++)
            {
                highlights[tiles[i]] = new GridMapView.CardTileHighlight(
                    AoePulseBaseColor,
                    AoePulsePeakColor,
                    AoePulseSpeed);
            }

            GridCoord lockedAdj = GetAdjacentGrid(CasterDestination, LockedDirection);
            if (context.Map.IsInside(lockedAdj))
            {
                highlights[lockedAdj] = highlights.ContainsKey(lockedAdj)
                    ? new GridMapView.CardTileHighlight(
                        ActiveDirectionAnchorBaseColor,
                        ActiveDirectionAnchorPulseColor,
                        AoePulseSpeed)
                    : new GridMapView.CardTileHighlight(ActiveDirectionAnchorBaseColor);
            }

            gridMapView?.SetCardHighlights(highlights);
            gridMapView?.SetAttackTargets(affectedEnemies, primaryTarget.Id);

            ShowForecastAndEnemyPreviews(forecast, primaryTarget, affectedEnemies);
        }

        private void RefreshSelfDiamondPreview(BattleUnit preferredPrimary = null)
        {
            ClearPreviewedHealth();

            GridCoord focusGrid = preferredPrimary != null ? preferredPrimary.CurGrid : CasterDestination;
            if (!CardTargetQuery.TryCalculateSkillCombatForecast(
                    context,
                    ActiveCard.Profile,
                    Caster,
                    focusGrid,
                    CasterDestination,
                    direction: null,
                    anchorOverride: null,
                    out CombatForecastResult forecast,
                    out BattleUnit primaryTarget,
                    out List<BattleUnit> affectedEnemies))
            {
                forecastView?.Hide();
                return;
            }

            PrimaryTarget = primaryTarget;
            currentAffectedEnemies.Clear();
            currentAffectedEnemies.AddRange(affectedEnemies);

            List<GridCoord> tiles = ActiveCard.Profile.AreaShape.ResolveAffectedGrids(
                context.Map,
                CasterDestination);
            gridMapView?.SetCardHighlights(tiles, DiamondHighlightColor);
            gridMapView?.SetAttackTargets(affectedEnemies, primaryTarget.Id);

            ShowForecastAndEnemyPreviews(forecast, primaryTarget, affectedEnemies);
        }

        private void RefreshSelfDiamondAllyHealPreview()
        {
            ClearPreviewedHealth();
            forecastView?.Hide();
            PrimaryTarget = Caster;

            List<GridCoord> tiles = ActiveCard.Profile.AreaShape.ResolveAffectedGrids(
                context.Map,
                CasterDestination);
            gridMapView?.SetCardHighlights(tiles, AllyHealDiamondHighlightColor);
            gridMapView?.ClearAttackTargets();

            int healPower = CardTargetQuery.GetTotalHealPower(ActiveCard.Profile);
            for (int i = 0; i < currentAffectedAllies.Count; i++)
            {
                BattleUnit ally = currentAffectedAllies[i];
                if (unitsViewController != null &&
                    unitsViewController.TryGetUnitViewById(ally.Id, out BattleUnitView allyView))
                {
                    allyView.ShowHealPreview(healPower);
                    previewedHealthTargets.Add(ally);
                }
            }

            cardInteractionController?.ShowCustomPrompt(
                $"【{ActiveCard.Profile.DisplayName}】范围治疗 {currentAffectedAllies.Count} 名友军（回复 +{healPower} HP），左键或空格确认施放（右键取消）");
        }

        private void RefreshSingleTargetPreview()
        {
            ClearPreviewedHealth();

            BattleUnit target = targetSelection.ActiveTarget;
            if (target == null)
            {
                forecastView?.Hide();
                return;
            }

            if (!CardTargetQuery.TryCalculateSkillCombatForecast(
                    context,
                    ActiveCard.Profile,
                    Caster,
                    target.CurGrid,
                    CasterDestination,
                    out CombatForecastResult forecast,
                    out BattleUnit primaryTarget,
                    out List<BattleUnit> affectedEnemies))
            {
                forecastView?.Hide();
                return;
            }

            PrimaryTarget = primaryTarget;
            currentAffectedEnemies.Clear();
            currentAffectedEnemies.AddRange(affectedEnemies);

            gridMapView?.SetAttackTargets(targetSelection.Targets, primaryTarget.Id);
            ShowForecastAndEnemyPreviews(forecast, primaryTarget, affectedEnemies);
        }

        private void ShowForecastAndEnemyPreviews(
            CombatForecastResult forecast,
            BattleUnit primaryTarget,
            List<BattleUnit> affectedEnemies)
        {
            forecastView?.Show(
                forecast,
                Caster,
                primaryTarget,
                ActiveCard.Profile.DisplayName,
                Math.Max(0, affectedEnemies.Count - 1));

            CardEffectAtom damageAtom = FindDamageAtom(ActiveCard.Profile);
            for (int i = 0; i < affectedEnemies.Count; i++)
            {
                BattleUnit affected = affectedEnemies[i];
                int affectedDamage = damageAtom != null
                    ? CardTargetQuery.PreviewSkillDamage(
                        context,
                        damageAtom,
                        Caster,
                        affected,
                        CasterDestination)
                    : CardTargetQuery.PreviewMagicSkillDamage(
                        context,
                        ActiveCard.Profile,
                        Caster,
                        affected,
                        CasterDestination);
                if (unitsViewController != null &&
                    unitsViewController.TryGetUnitViewById(affected.Id, out BattleUnitView affectedView))
                {
                    affectedView.ShowDamagePreview(affectedDamage);
                    previewedHealthTargets.Add(affected);
                }
            }

            cardInteractionController?.ShowSkillTargetPrompt(
                ActiveCard.Profile.DisplayName,
                forecast.AttackerForecast.Damage,
                affectedEnemies.Count,
                damageAtom != null && damageAtom.Kind == CardEffectAtomKind.DealPhysicalDamage);
        }

        private void ClearVisuals()
        {
            ClearPreviewedHealth();
            gridMapView?.ClearAttackTargets();
            gridMapView?.ClearCardHighlights();
            forecastView?.Hide();
            cardInteractionController?.HidePrompt();
        }

        private void ClearPreviewedHealth()
        {
            for (int i = 0; i < previewedHealthTargets.Count; i++)
            {
                BattleUnit trackedUnit = previewedHealthTargets[i];
                if (trackedUnit != null &&
                    unitsViewController != null &&
                    unitsViewController.TryGetUnitViewById(trackedUnit.Id, out BattleUnitView unitView))
                {
                    unitView.ClearHealthPreview();
                }
            }

            previewedHealthTargets.Clear();
        }

        private void ResetState()
        {
            Mode = SkillTargetingMode.None;
            Caster = null;
            ActiveCard = null;
            PrimaryTarget = null;
            validDirections.Clear();
            validDirectionAdjacentGrids.Clear();
            currentAffectedEnemies.Clear();
            currentAffectedAllies.Clear();
            targetSelection.Clear();
        }

        private static CardEffectAtom FindDamageAtom(CardProfile profile)
        {
            if (profile?.Effects == null)
            {
                return null;
            }

            for (int i = 0; i < profile.Effects.Count; i++)
            {
                CardEffectAtomKind kind = profile.Effects[i].Kind;
                if (kind == CardEffectAtomKind.DealPhysicalDamage ||
                    kind == CardEffectAtomKind.DealMagicalDamage)
                {
                    return profile.Effects[i];
                }
            }

            return null;
        }

        public static GridCoord GetAdjacentGrid(
            GridCoord origin,
            CardinalDirection direction)
        {
            return direction switch
            {
                CardinalDirection.North => new GridCoord(origin.x, origin.y + 1),
                CardinalDirection.East => new GridCoord(origin.x + 1, origin.y),
                CardinalDirection.South => new GridCoord(origin.x, origin.y - 1),
                CardinalDirection.West => new GridCoord(origin.x - 1, origin.y),
                _ => origin
            };
        }

        private static bool TryResolveDirectionFromOffset(
            GridCoord delta,
            out CardinalDirection direction)
        {
            if (delta.x == 0 && delta.y == 0)
            {
                direction = default;
                return false;
            }

            if (Math.Abs(delta.x) >= Math.Abs(delta.y))
            {
                direction = delta.x >= 0 ? CardinalDirection.East : CardinalDirection.West;
            }
            else
            {
                direction = delta.y >= 0 ? CardinalDirection.North : CardinalDirection.South;
            }

            return true;
        }

        private static string FormatDirectionName(CardinalDirection dir)
        {
            return dir switch
            {
                CardinalDirection.North => "上（北）",
                CardinalDirection.East => "右（东）",
                CardinalDirection.South => "下（南）",
                CardinalDirection.West => "左（西）",
                _ => dir.ToString()
            };
        }
    }
}
