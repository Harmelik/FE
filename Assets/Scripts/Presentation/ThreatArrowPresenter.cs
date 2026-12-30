using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public sealed class ThreatArrowPresenter : IDisposable
    {
        private const float LateralSpacing = 0.32f;
        private const float MaxLateralSpan = 1.6f;
        private const float TargetHeight = 0.55f;

        private readonly ThreatArrowView arrowPrefab;
        private readonly GridMapView gridMapView;
        private readonly BattleUnitsViewController unitsViewController;
        private readonly Camera camera;
        private readonly Transform parent;
        private readonly List<ThreatArrowView> arrows = new();
        private readonly List<UnitId> activeSourceIds = new();
        private GridCoord? activeTargetGrid;

        public int ActiveArrowCount => activeSourceIds.Count;
        public IReadOnlyList<UnitId> ActiveSourceIds => activeSourceIds;

        public ThreatArrowPresenter(
            ThreatArrowView arrowPrefab,
            GridMapView gridMapView,
            BattleUnitsViewController unitsViewController,
            Camera camera)
        {
            this.arrowPrefab = arrowPrefab ??
                throw new ArgumentNullException(nameof(arrowPrefab));
            this.gridMapView = gridMapView ??
                throw new ArgumentNullException(nameof(gridMapView));
            this.unitsViewController = unitsViewController ??
                throw new ArgumentNullException(
                    nameof(unitsViewController));
            this.camera = camera;
            parent = gridMapView.transform;
        }

        public void Dispose()
        {
            foreach (var arrow in arrows)
            {
                if (arrow == null) continue;
                arrow.Hide();
                UnityEngine.Object.Destroy(arrow.gameObject);
            }
            arrows.Clear();
            activeSourceIds.Clear();
            activeTargetGrid = null;
        }

        public void ShowForGrid(
            BattleContext context,
            GridCoord targetGrid,
            IReadOnlyCollection<UnitId> allowedEnemyIds = null)
        {
            if (context == null)
            {
                Hide();
                return;
            }

            IReadOnlyList<EnemyThreatSource> queryResult =
                EnemyThreatQuery.GetThreatSources(
                    context,
                    targetGrid);

            var sources = new List<EnemyThreatSource>(queryResult.Count);
            if (allowedEnemyIds == null)
            {
                sources.AddRange(queryResult);
            }
            else if (allowedEnemyIds.Count > 0)
            {
                HashSet<UnitId> filterSet = allowedEnemyIds as HashSet<UnitId> ?? new HashSet<UnitId>(allowedEnemyIds);
                for (int i = 0; i < queryResult.Count; i++)
                {
                    if (filterSet.Contains(queryResult[i].EnemyId))
                    {
                        sources.Add(queryResult[i]);
                    }
                }
            }

            if (sources.Count == 0)
            {
                Hide();
                return;
            }

            sources.Sort(CompareSources);

            bool sameQuery =
                activeTargetGrid.HasValue &&
                activeTargetGrid.Value == targetGrid &&
                SourcesMatchActive(sources);

            if (!sameQuery)
            {
                activeTargetGrid = targetGrid;
                activeSourceIds.Clear();
                for (int i = 0; i < sources.Count; i++)
                {
                    activeSourceIds.Add(sources[i].EnemyId);
                }
            }

            int visibleCount = sources.Count;
            EnsureArrowCount(visibleCount);

            Vector3 targetPosition =
                gridMapView.GetWorldPosition(
                    targetGrid,
                    TargetHeight);
            float lateralSpacing = visibleCount > 1
                ? Mathf.Min(
                    LateralSpacing,
                    MaxLateralSpan / (visibleCount - 1))
                : 0f;

            for (int i = 0; i < arrows.Count; i++)
            {
                if (i >= visibleCount)
                {
                    arrows[i].Hide();
                    continue;
                }

                EnemyThreatSource source = sources[i];
                if (!unitsViewController.TryGetUnitViewById(
                        source.EnemyId,
                        out BattleUnitView enemyView))
                {
                    arrows[i].Hide();
                    continue;
                }

                float lateralOffset =
                    (i - (visibleCount - 1) * 0.5f) *
                    lateralSpacing;

                arrows[i].Show(
                    enemyView.ThreatAnchorPosition,
                    targetPosition,
                    camera,
                    lateralOffset,
                    phaseOffset: Mathf.Min(i * 0.06f, 0.24f),
                    resetAnimation: !sameQuery);
            }
        }

        public void Hide()
        {
            activeTargetGrid = null;
            activeSourceIds.Clear();

            foreach (ThreatArrowView arrow in arrows)
            {
                if (arrow != null)
                {
                    arrow.Hide();
                }
            }
        }

        private bool SourcesMatchActive(List<EnemyThreatSource> sources)
        {
            if (sources.Count != activeSourceIds.Count)
            {
                return false;
            }

            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i].EnemyId != activeSourceIds[i])
                {
                    return false;
                }
            }

            return true;
        }

        private void EnsureArrowCount(int count)
        {
            while (arrows.Count < count)
            {
                ThreatArrowView arrow =
                    InstantiatePrefab(
                        arrowPrefab,
                        parent);
                arrow.name = $"ThreatArrow_{arrows.Count}";
                arrow.Hide();
                arrows.Add(arrow);
            }
        }

        private static int CompareSources(
            EnemyThreatSource left,
            EnemyThreatSource right)
        {
            int movementComparison =
                left.MovementCost.CompareTo(right.MovementCost);
            if (movementComparison != 0)
            {
                return movementComparison;
            }

            return left.EnemyId.Value.CompareTo(
                right.EnemyId.Value);
        }

        private static ThreatArrowView InstantiatePrefab(
            ThreatArrowView prefab,
            Transform parent)
        {
            return UnityEngine.Object.Instantiate(
                prefab,
                parent);
        }
    }
}
