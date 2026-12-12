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
        private static readonly Color ValidDirectionHighlightColor =
            new Color(0.96f, 0.36f, 0.24f, 0.72f);
        private static readonly Color EmptyDirectionHighlightColor =
            new Color(0.62f, 0.56f, 0.48f, 0.48f);
        private static readonly Color DiamondHighlightColor =
            new Color(0.69f, 0.42f, 0.96f, 0.68f);

        private BattleContext context;
        private GridMapView gridMapView;
        private BattleUnitsViewController unitsViewController;
        private BattleForecastView forecastView;
        private BattleCardInteractionController cardInteractionController;

        private readonly BattleTargetSelection targetSelection = new();
        private readonly List<BattleUnit> previewedHealthTargets = new();
        private readonly List<CardinalDirection> validDirections = new();
        private readonly List<BattleUnit> currentAffectedEnemies = new();

        public SkillTargetingMode Mode { get; private set; }
        public BattleUnit Caster { get; private set; }
        public CardInstance ActiveCard { get; private set; }
        public GridCoord CasterDestination { get; private set; }
        public CardinalDirection HoveredDirection { get; private set; }
        public CardinalDirection LockedDirection { get; private set; }
        public BattleUnit PrimaryTarget { get; private set; }
        public IReadOnlyList<CardinalDirection> ValidDirections => validDirections;
        public IReadOnlyList<BattleUnit> CurrentAffectedEnemies => currentAffectedEnemies;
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
            List<BattleUnit> fallbackTargets)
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

                HoveredDirection = validDirections[0];
                Mode = SkillTargetingMode.DirectionalAiming;
                RefreshDirectionalAimPreview();
                return true;
            }

            if (profile.TargetKind == CardTargetKind.Self &&
                profile.AreaShape.Kind == CardAreaShapeKind.SelfCenteredDiamond)
            {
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
                RefreshSelfDiamondPreview();
                return true;
            }

            if (fallbackTargets == null || fallbackTargets.Count == 0)
            {
                ResetState();
                return false;
            }

            targetSelection.Begin(fallbackTargets, null);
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
                HoveredDirection = StepCardinalDirection(HoveredDirection, delta >= 0 ? 1 : -1);
                RefreshDirectionalAimPreview();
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
                if (mapped != HoveredDirection)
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

            List<GridCoord> tiles = ActiveCard.Profile.AreaShape.ResolveAffectedGrids(
                context.Map,
                CasterDestination,
                HoveredDirection);

            currentAffectedEnemies.Clear();
            currentAffectedEnemies.AddRange(
                CardTargetQuery.GetAffectedEnemyTargetsInShape(
                    context,
                    ActiveCard.Profile,
                    Caster,
                    CasterDestination,
                    HoveredDirection));

            bool hasEnemies = currentAffectedEnemies.Count > 0;
            gridMapView?.SetCardHighlights(
                tiles,
                hasEnemies ? ValidDirectionHighlightColor : EmptyDirectionHighlightColor);
            gridMapView?.SetAttackTargets(
                currentAffectedEnemies,
                currentAffectedEnemies.Count > 0 ? currentAffectedEnemies[0].Id : (UnitId?)null);

            string dirLabel = FormatDirectionName(HoveredDirection);
            string msg = hasEnemies
                ? $"【{ActiveCard.Profile.DisplayName}】朝向：{dirLabel}（可命中 {currentAffectedEnemies.Count} 名敌人），左键/空格锁定方向查看战报（右键取消）"
                : $"【{ActiveCard.Profile.DisplayName}】朝向：{dirLabel}（无敌人，请切换方向，右键取消）";
            cardInteractionController?.ShowCustomPrompt(msg);
        }

        private void RefreshDirectionalConfirmPreview()
        {
            ClearPreviewedHealth();

            if (!CardTargetQuery.TryCalculateSkillCombatForecast(
                    context,
                    ActiveCard.Profile,
                    Caster,
                    CasterDestination,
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
            gridMapView?.SetCardHighlights(tiles, ValidDirectionHighlightColor);
            gridMapView?.SetAttackTargets(affectedEnemies, primaryTarget.Id);

            ShowForecastAndEnemyPreviews(forecast, primaryTarget, affectedEnemies);
        }

        private void RefreshSelfDiamondPreview()
        {
            ClearPreviewedHealth();

            if (!CardTargetQuery.TryCalculateSkillCombatForecast(
                    context,
                    ActiveCard.Profile,
                    Caster,
                    CasterDestination,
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
            currentAffectedEnemies.Clear();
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

        private static CardinalDirection StepCardinalDirection(CardinalDirection current, int delta)
        {
            int next = ((int)current + delta) % 4;
            if (next < 0) next += 4;
            return (CardinalDirection)next;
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
