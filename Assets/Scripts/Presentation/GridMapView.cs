using System;
using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class GridMapView : MonoBehaviour
    {
        [SerializeField] private TerrainTileCatalog terrainTileCatalog;
        [SerializeField] private WorldCursorView hoverCursorPrefab;
        [SerializeField] private WorldCursorView selectedCursorPrefab;
        [SerializeField] private WorldCursorView targetCursorPrefab;

        private GridTileView[,] tileObjects;
        private GridGeometry geometry;
        private WorldCursorView hoverCursor;
        private WorldCursorView selectedCursor;
        private readonly List<WorldCursorView> targetCursors = new();

        private bool hasHoveredGrid;
        private bool hasSelectedGrid;
        private GridCoord curHoveredGrid;
        private GridCoord curSelectedGrid;
        private Dictionary<GridCoord, HashSet<UnitId>> inMovementGrids = new();
        private Dictionary<GridCoord, HashSet<UnitId>> inAttackGrids = new();
        private Dictionary<GridCoord, HashSet<UnitId>> inHoverMovementGrids = new();
        private Dictionary<GridCoord, HashSet<UnitId>> inHoverAttackGrids = new();
        private readonly Dictionary<GridCoord, Color> cardHighlightGrids = new();

        public event Action<BattleMap> MapVisualsRefreshed;

        public bool TryGetTileView(GridCoord grid, out GridTileView tileView) =>
            TryGetTile(grid, out tileView);

        private void Awake()
        {
            EnsureCursors();
        }

        public void CreateTiles(BattleMap map, GridGeometry gg)
        {
            ClearTiles();

            geometry = gg;
            tileObjects = new GridTileView[map.Width, map.Height];

            for (var i = 0; i < map.Width; i++)
            {
                for (var j = 0; j < map.Height; j++)
                {
                    GridCoord grid = new GridCoord(i, j);
                    TerrainType terrainType =
                        map.GetTerrainType(grid);
                    GridTileView tilePrefab =
                        terrainTileCatalog.GetPrefab(terrainType);
                    GridTileView tile =
                        Instantiate(tilePrefab, transform);
                    tile.name =
                        $"{i}_{j}_{terrainType}";
                    tile.transform.position =
                        gg.GetCellCenter(grid);
                    tileObjects[i, j] = tile;
                }
            }

            ClearHovered();
            ClearSelected();
            ClearAttackTargets();
            MapVisualsRefreshed?.Invoke(map);
        }

        public Vector3 GetWorldPosition(
            GridCoord grid,
            float extraHeight = 0f)
        {
            float surfaceHeight =
                TryGetTile(grid, out GridTileView tile)
                    ? tile.SurfaceHeight
                    : 0f;

            return geometry.GetCellCenter(grid) +
                   Vector3.up * (surfaceHeight + extraHeight);
        }

        public void RefreshTerrain(BattleMap map)
        {
            if (map == null || geometry == null)
            {
                return;
            }

            CreateTiles(map, geometry);
        }

        public void RefreshTile(BattleMap map, GridCoord grid)
        {
            if (map == null || geometry == null || !map.IsInside(grid))
            {
                return;
            }

            if (TryGetTile(grid, out GridTileView existingTile) && existingTile != null)
            {
                Destroy(existingTile.gameObject);
            }

            TerrainType terrainType = map.GetTerrainType(grid);
            GridTileView tilePrefab = terrainTileCatalog.GetPrefab(terrainType);
            GridTileView tile = Instantiate(tilePrefab, transform);
            tile.name = $"{grid.x}_{grid.y}_{terrainType}";
            tile.transform.position = geometry.GetCellCenter(grid);
            tileObjects[grid.x, grid.y] = tile;

            RefreshRangeTiles();
            MapVisualsRefreshed?.Invoke(map);
        }

        private void ClearTiles()
        {
            if (tileObjects != null)
            {
                foreach (var tile in tileObjects)
                {
                    if (tile != null)
                    {
                        Destroy(tile.gameObject);
                    }
                }
            }

            tileObjects = null;
            geometry = null;
            hasHoveredGrid = false;
            hasSelectedGrid = false;
            inMovementGrids.Clear();
            inAttackGrids.Clear();
            inHoverMovementGrids.Clear();
            inHoverAttackGrids.Clear();
            cardHighlightGrids.Clear();
        }

        public void SetHovered(GridCoord grid)
        {
            if (!TryGetTile(grid, out _))
            {
                ClearHovered();
                return;
            }

            EnsureCursors();
            if (hoverCursor == null)
            {
                return;
            }

            hasHoveredGrid = true;
            curHoveredGrid = grid;
            hoverCursor.ShowAt(
                GetWorldPosition(grid),
                GetHoverStyle(grid));
        }

        public void ClearHovered()
        {
            if (!hasHoveredGrid) return;

            hoverCursor?.Hide();

            hasHoveredGrid = false;
        }

        public void SetSelected(GridCoord grid)
        {
            if (!TryGetTile(grid, out _))
            {
                return;
            }

            EnsureCursors();
            if (selectedCursor == null)
            {
                return;
            }

            hasSelectedGrid = true;
            curSelectedGrid = grid;
            selectedCursor.ShowAt(
                GetWorldPosition(grid),
                WorldCursorStyle.Selected);
        }

        public void ClearSelected()
        {
            if (!hasSelectedGrid)
            {
                return;
            }

            selectedCursor?.Hide();

            hasSelectedGrid = false;
        }

        public void SetAttackTargets(
            IReadOnlyList<BattleUnit> targets,
            UnitId? activeTargetId)
        {
            EnsureCursors();

            int targetCount = targets?.Count ?? 0;
            EnsureTargetCursorCount(targetCount);

            for (int i = 0; i < targetCursors.Count; i++)
            {
                WorldCursorView cursor = targetCursors[i];
                if (i >= targetCount || targets[i] == null)
                {
                    cursor.Hide();
                    continue;
                }

                BattleUnit target = targets[i];
                WorldCursorStyle style =
                    activeTargetId.HasValue &&
                    target.Id == activeTargetId.Value
                        ? WorldCursorStyle.ActiveTarget
                        : WorldCursorStyle.ValidTarget;

                cursor.ShowAt(
                    GetWorldPosition(target.CurGrid),
                    style);
            }
        }

        public void ClearAttackTargets()
        {
            foreach (WorldCursorView cursor in targetCursors)
            {
                if (cursor != null)
                {
                    cursor.Hide();
                }
            }
        }

        public void SetTargetGrids(
            IReadOnlyList<GridCoord> grids,
            GridCoord? activeGrid)
        {
            EnsureCursors();

            int count = grids?.Count ?? 0;
            EnsureTargetCursorCount(count);

            for (int i = 0; i < targetCursors.Count; i++)
            {
                WorldCursorView cursor = targetCursors[i];
                if (i >= count)
                {
                    cursor.Hide();
                    continue;
                }

                GridCoord grid = grids[i];
                if (!TryGetTile(grid, out _))
                {
                    cursor.Hide();
                    continue;
                }

                WorldCursorStyle style =
                    activeGrid.HasValue && grid == activeGrid.Value
                        ? WorldCursorStyle.ActiveTarget
                        : WorldCursorStyle.ValidTarget;
                cursor.ShowAt(GetWorldPosition(grid), style);
            }
        }

        public void SetCardHighlights(
            IEnumerable<GridCoord> grids,
            Color color)
        {
            cardHighlightGrids.Clear();
            if (grids != null)
            {
                foreach (GridCoord grid in grids)
                {
                    cardHighlightGrids[grid] = color;
                }
            }

            RefreshRangeTiles();
        }

        public void ClearCardHighlights()
        {
            if (cardHighlightGrids.Count == 0)
            {
                return;
            }

            cardHighlightGrids.Clear();
            RefreshRangeTiles();
        }

        public void SetInMovement(MovementRange range, UnitId id)
        {
            RemoveMovementRangeSource(id);
            foreach (var grid in range.Destinations)
            {
                if (!inMovementGrids.TryGetValue(grid, out var ids))
                {
                    if (ids == null) ids = new HashSet<UnitId>();
                    ids.Add(id);
                    inMovementGrids.Add(grid, ids);
                }
                else
                { 
                    ids.Add(id);
                }
            }

            RefreshMovement();
        }

        public void SetOffMovement(UnitId id)
        {
            if (inMovementGrids == null) return;
            RemoveMovementRangeSource(id);
            //if()inMovementGrids = null;
            RefreshMovement();
        }

        private void RefreshMovement()
        {
            RefreshRangeTiles();
        }

        private void RemoveMovementRangeSource(UnitId unitId)
        {
            foreach (HashSet<UnitId> ids in inMovementGrids.Values)
            {
                ids.Remove(unitId);
            }
        }

        public void SetInAttackRange(
            IEnumerable<GridCoord> attackRange,
            UnitId unitId)
        {
            if (attackRange == null)
            {
                return;
            }

            RemoveAttackRangeSource(unitId);

            foreach (GridCoord grid in attackRange)
            {
                if (!inAttackGrids.TryGetValue(
                        grid,
                        out HashSet<UnitId> ids))
                {
                    ids = new HashSet<UnitId>();
                    inAttackGrids.Add(grid, ids);
                }

                ids.Add(unitId);
            }

            RefreshAttackRange();
        }

        private void RemoveAttackRangeSource(UnitId unitId)
        {
            foreach (HashSet<UnitId> ids in inAttackGrids.Values)
            {
                ids.Remove(unitId);
            }
        }

        public void SetOffAttackRange(UnitId unitId)
        {
            RemoveAttackRangeSource(unitId);
            RefreshAttackRange();
        }

        public void SetInHoverMovement(
            MovementRange range,
            UnitId unitId)
        {
            if (range == null)
            {
                return;
            }

            RemoveHoverMovementRangeSource(unitId);

            foreach (GridCoord grid in range.Destinations)
            {
                if (!inHoverMovementGrids.TryGetValue(
                        grid,
                        out HashSet<UnitId> ids))
                {
                    ids = new HashSet<UnitId>();
                    inHoverMovementGrids.Add(grid, ids);
                }

                ids.Add(unitId);
            }

            RefreshMovement();
        }

        public void SetOffHoverMovement(UnitId unitId)
        {
            RemoveHoverMovementRangeSource(unitId);
            RefreshMovement();
        }

        public void SetInHoverAttackRange(
            IEnumerable<GridCoord> attackRange,
            UnitId unitId)
        {
            if (attackRange == null)
            {
                return;
            }

            RemoveHoverAttackRangeSource(unitId);

            foreach (GridCoord grid in attackRange)
            {
                if (!inHoverAttackGrids.TryGetValue(
                        grid,
                        out HashSet<UnitId> ids))
                {
                    ids = new HashSet<UnitId>();
                    inHoverAttackGrids.Add(grid, ids);
                }

                ids.Add(unitId);
            }

            RefreshAttackRange();
        }

        public void SetOffHoverAttackRange(UnitId unitId)
        {
            RemoveHoverAttackRangeSource(unitId);
            RefreshAttackRange();
        }

        private void RefreshAttackRange()
        {
            RefreshRangeTiles();
        }

        private void RemoveHoverMovementRangeSource(UnitId unitId)
        {
            foreach (HashSet<UnitId> ids in
                     inHoverMovementGrids.Values)
            {
                ids.Remove(unitId);
            }
        }

        private void RemoveHoverAttackRangeSource(UnitId unitId)
        {
            foreach (HashSet<UnitId> ids in
                     inHoverAttackGrids.Values)
            {
                ids.Remove(unitId);
            }
        }

        private void RefreshRangeTiles()
        {
            if (tileObjects == null)
            {
                return;
            }

            for (int x = 0; x < tileObjects.GetLength(0); x++)
            {
                for (int y = 0; y < tileObjects.GetLength(1); y++)
                {
                    GridTileView tileView = tileObjects[x, y];
                    if (tileView == null)
                    {
                        continue;
                    }

                    var grid = new GridCoord(x, y);
                    bool hasCardHighlight = cardHighlightGrids.TryGetValue(grid, out Color cardColor);
                    tileView.SetCardHighlight(hasCardHighlight, cardColor);
                    tileView.SetMovement(
                        HasRangeSource(inMovementGrids, grid));
                    tileView.SetAttack(
                        HasRangeSource(inAttackGrids, grid));
                    tileView.SetHoverMovement(
                        HasRangeSource(
                            inHoverMovementGrids,
                            grid));
                    tileView.SetHoverAttack(
                        HasRangeSource(
                            inHoverAttackGrids,
                            grid));
                }
            }

            if (hasHoveredGrid)
            {
                hoverCursor?.ShowAt(
                    GetWorldPosition(curHoveredGrid),
                    GetHoverStyle(curHoveredGrid));
            }
        }

        private WorldCursorStyle GetHoverStyle(GridCoord grid)
        {
            if (HasRangeSource(inAttackGrids, grid))
            {
                return WorldCursorStyle.Attack;
            }

            if (HasRangeSource(inMovementGrids, grid))
            {
                return WorldCursorStyle.Movement;
            }

            return WorldCursorStyle.Hover;
        }

        private void EnsureCursors()
        {
            if (hoverCursor == null &&
                hoverCursorPrefab != null)
            {
                hoverCursor = Instantiate(
                    hoverCursorPrefab,
                    transform);
                hoverCursor.name = "HoverCursor";
                hoverCursor.Hide();
            }

            if (selectedCursor == null &&
                selectedCursorPrefab != null)
            {
                selectedCursor = Instantiate(
                    selectedCursorPrefab,
                    transform);
                selectedCursor.name = "SelectedCursor";
                selectedCursor.Hide();
            }
        }

        private void EnsureTargetCursorCount(int count)
        {
            while (targetCursors.Count < count)
            {
                if (targetCursorPrefab == null)
                {
                    return;
                }

                WorldCursorView cursor =
                    Instantiate(targetCursorPrefab, transform);
                cursor.name =
                    $"TargetCursor_{targetCursors.Count}";
                cursor.Hide();
                targetCursors.Add(cursor);
            }
        }

        private static bool HasRangeSource(
            Dictionary<GridCoord, HashSet<UnitId>> ranges,
            GridCoord grid)
        {
            return ranges.TryGetValue(
                       grid,
                       out HashSet<UnitId> ids) &&
                   ids.Count > 0;
        }

        private bool TryGetTile(GridCoord grid, out GridTileView tileView)
        {
            tileView = null;

            if (tileObjects == null)
            {
                return false;
            }

            var width = tileObjects.GetLength(0);
            var height = tileObjects.GetLength(1);
            if (grid.x >= width || grid.y >= height || grid.x < 0 || grid.y < 0)
            {
                return false;
            }

            tileView = tileObjects[grid.x, grid.y];
            return tileView != null;
        }

        private void OnValidate()
        {
            if (terrainTileCatalog == null)
            {
                Debug.LogWarning(
                    $"{name}: terrainTileCatalog is not assigned.",
                    this);
            }

            if (hoverCursorPrefab == null ||
                selectedCursorPrefab == null ||
                targetCursorPrefab == null)
            {
                Debug.LogWarning(
                    $"{name}: world cursor prefabs are not assigned.",
                    this);
            }
        }
    }
}

