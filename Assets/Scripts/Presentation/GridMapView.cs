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

        public readonly struct CardTileHighlight
        {
            public Color BaseColor { get; }
            public Color? PulseColor { get; }
            public float PulseSpeed { get; }
            public bool IsPulsing => PulseColor.HasValue;

            public CardTileHighlight(Color baseColor, Color? pulseColor = null, float pulseSpeed = 3.8f)
            {
                BaseColor = baseColor;
                PulseColor = pulseColor;
                PulseSpeed = Mathf.Max(0.1f, pulseSpeed);
            }
        }

        private bool hasHoveredGrid;
        private bool hasSelectedGrid;
        private GridCoord curHoveredGrid;
        private GridCoord curSelectedGrid;
        private Dictionary<GridCoord, HashSet<UnitId>> inMovementGrids = new();
        private Dictionary<GridCoord, HashSet<UnitId>> inAttackGrids = new();
        private Dictionary<GridCoord, HashSet<UnitId>> inHoverMovementGrids = new();
        private Dictionary<GridCoord, HashSet<UnitId>> inHoverAttackGrids = new();
        private readonly Dictionary<GridCoord, CardTileHighlight> cardHighlightGrids = new();
        private readonly List<GridCoord> pulsingCardHighlightGrids = new();
        private readonly HashSet<GridCoord> dangerZoneGrids = new();
        private readonly HashSet<GridCoord> previewAttackGrids = new();
        private float cardHighlightPulseElapsed;
        private readonly Dictionary<GridCoord, GameObject> overlayVisuals = new();
        private Material mistOverlayMaterial;
        private Material trapOverlayMaterial;
        private Material empowerOverlayMaterial;
        private Material burnOverlayMaterial;

        public event Action<BattleMap> MapVisualsRefreshed;

        public int DangerZoneTileCount => dangerZoneGrids.Count;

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
                    TerrainType terrainType = ResolveTilePrefabType(map, grid);
                    GridTileView tilePrefab =
                        terrainTileCatalog.GetPrefab(terrainType);
                    GridTileView tile =
                        Instantiate(tilePrefab, transform);
                    tile.name =
                        $"{i}_{j}_{terrainType}";
                    tile.transform.position =
                        gg.GetCellCenter(grid);
                    tileObjects[i, j] = tile;
                    RefreshOverlayVisual(map, grid);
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

            TerrainType terrainType = ResolveTilePrefabType(map, grid);
            GridTileView tilePrefab = terrainTileCatalog.GetPrefab(terrainType);
            GridTileView tile = Instantiate(tilePrefab, transform);
            tile.name = $"{grid.x}_{grid.y}_{terrainType}";
            tile.transform.position = geometry.GetCellCenter(grid);
            tileObjects[grid.x, grid.y] = tile;
            RefreshOverlayVisual(map, grid);

            RefreshRangeTiles();
            MapVisualsRefreshed?.Invoke(map);
        }

        public void RefreshOverlay(BattleMap map, GridCoord grid)
        {
            if (map == null || geometry == null || !map.IsInside(grid))
            {
                return;
            }

            TerrainType expectedType = ResolveTilePrefabType(map, grid);
            bool tileMismatch =
                !TryGetTile(grid, out GridTileView existing) ||
                existing == null ||
                !existing.name.EndsWith($"_{expectedType}", StringComparison.Ordinal);

            if (tileMismatch)
            {
                RefreshTile(map, grid);
                return;
            }

            RefreshOverlayVisual(map, grid);
        }

        private static TerrainType ResolveTilePrefabType(BattleMap map, GridCoord grid)
        {
            TerrainType baseType = map.GetBaseTerrainType(grid);
            if (baseType == TerrainType.Plain &&
                map.TryGetOverlay(grid, out TileOverlayInstance overlay) &&
                overlay.Type == TileOverlayType.EmpowermentArray)
            {
                return TerrainType.EmpowermentArray;
            }

            return baseType;
        }

        private void RefreshOverlayVisual(BattleMap map, GridCoord grid)
        {
            if (overlayVisuals.TryGetValue(grid, out GameObject existingOverlay))
            {
                if (existingOverlay != null)
                {
                    DestroyVisualObject(existingOverlay);
                }

                overlayVisuals.Remove(grid);
            }

            if (map == null || geometry == null || !map.TryGetOverlay(grid, out TileOverlayInstance overlay))
            {
                return;
            }

            if (overlay.Type == TileOverlayType.None)
            {
                return;
            }

            // Plain + EmpowermentArray already swaps the full golden tile prefab.
            if (overlay.Type == TileOverlayType.EmpowermentArray &&
                map.GetBaseTerrainType(grid) == TerrainType.Plain)
            {
                return;
            }

            // Hidden opponent traps stay invisible to the opposing faction.
            if (overlay.Type == TileOverlayType.Trap &&
                overlay.OwnerFaction != Faction.Player)
            {
                return;
            }

            GameObject overlayRoot = CreateOverlayVisualObject(grid, overlay.Type);
            if (overlayRoot != null)
            {
                overlayVisuals[grid] = overlayRoot;
            }
        }

        private GameObject CreateOverlayVisualObject(GridCoord grid, TileOverlayType overlayType)
        {
            var root = new GameObject($"Overlay_{grid.x}_{grid.y}_{overlayType}");
            root.transform.SetParent(transform, false);
            root.transform.position = GetWorldPosition(grid);

            switch (overlayType)
            {
                case TileOverlayType.Mist:
                {
                    Material mat = GetOrCreateOverlayMaterial(
                        ref mistOverlayMaterial,
                        new Color(0.84f, 0.92f, 0.98f, 0.42f));
                    CreateFlatQuad(root.transform, "MistLayerLow", new Vector3(0f, 0.08f, 0f), 0.92f, 0.92f, 0f, mat);
                    CreateFlatQuad(root.transform, "MistLayerHigh", new Vector3(0f, 0.22f, 0f), 0.72f, 0.72f, 22f, mat);
                    break;
                }

                case TileOverlayType.Trap:
                {
                    Material mat = GetOrCreateOverlayMaterial(
                        ref trapOverlayMaterial,
                        new Color(0.96f, 0.70f, 0.16f, 0.88f));
                    CreateFlatQuad(root.transform, "TrapArmA", new Vector3(0f, 0.045f, 0f), 0.76f, 0.14f, 45f, mat);
                    CreateFlatQuad(root.transform, "TrapArmB", new Vector3(0f, 0.046f, 0f), 0.76f, 0.14f, -45f, mat);
                    break;
                }

                case TileOverlayType.EmpowermentArray:
                {
                    Material mat = GetOrCreateOverlayMaterial(
                        ref empowerOverlayMaterial,
                        new Color(1f, 0.82f, 0.26f, 0.52f));
                    CreateFlatQuad(root.transform, "EmpowerDiamond", new Vector3(0f, 0.05f, 0f), 0.72f, 0.72f, 45f, mat);
                    break;
                }

                case TileOverlayType.Burning:
                {
                    Material mat = GetOrCreateOverlayMaterial(
                        ref burnOverlayMaterial,
                        new Color(0.96f, 0.34f, 0.14f, 0.54f));
                    CreateFlatQuad(root.transform, "BurnQuad", new Vector3(0f, 0.05f, 0f), 0.84f, 0.84f, 0f, mat);
                    break;
                }
            }

            return root;
        }

        private static void CreateFlatQuad(
            Transform parent,
            string name,
            Vector3 localOffset,
            float scaleX,
            float scaleZ,
            float yawDegrees,
            Material material)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Collider collider = quad.GetComponent<Collider>();
            if (collider != null)
            {
                DestroyVisualObject(collider);
            }

            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localOffset;
            quad.transform.localRotation = Quaternion.Euler(90f, yawDegrees, 0f);
            quad.transform.localScale = new Vector3(scaleX, scaleZ, 1f);

            MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        private static Material GetOrCreateOverlayMaterial(ref Material cached, Color color)
        {
            if (cached != null)
            {
                return cached;
            }

            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            cached = new Material(shader) { color = color };
            return cached;
        }

        private static void DestroyVisualObject(UnityEngine.Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }

        private void ClearTiles()
        {
            if (tileObjects != null)
            {
                foreach (var tile in tileObjects)
                {
                    if (tile != null)
                    {
                        tile.gameObject.SetActive(false);
                        Destroy(tile.gameObject);
                    }
                }
            }

            foreach (GameObject overlayGo in overlayVisuals.Values)
            {
                if (overlayGo != null)
                {
                    overlayGo.SetActive(false);
                    DestroyVisualObject(overlayGo);
                }
            }

            overlayVisuals.Clear();
            tileObjects = null;
            geometry = null;
            hasHoveredGrid = false;
            hasSelectedGrid = false;
            inMovementGrids.Clear();
            inAttackGrids.Clear();
            inHoverMovementGrids.Clear();
            inHoverAttackGrids.Clear();
            cardHighlightGrids.Clear();
            pulsingCardHighlightGrids.Clear();
            dangerZoneGrids.Clear();
            previewAttackGrids.Clear();
            cardHighlightPulseElapsed = 0f;
        }

        private void Update()
        {
            if (pulsingCardHighlightGrids.Count == 0 || tileObjects == null)
            {
                return;
            }

            cardHighlightPulseElapsed += Time.unscaledDeltaTime;
            for (int i = 0; i < pulsingCardHighlightGrids.Count; i++)
            {
                GridCoord grid = pulsingCardHighlightGrids[i];
                if (cardHighlightGrids.TryGetValue(grid, out CardTileHighlight highlight) &&
                    highlight.IsPulsing &&
                    TryGetTile(grid, out GridTileView tileView) &&
                    tileView != null)
                {
                    tileView.SetCardHighlight(true, EvaluateCardHighlightColor(highlight));
                }
            }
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
            pulsingCardHighlightGrids.Clear();
            cardHighlightPulseElapsed = 0f;

            if (grids != null)
            {
                var entry = new CardTileHighlight(color);
                foreach (GridCoord grid in grids)
                {
                    cardHighlightGrids[grid] = entry;
                }
            }

            RefreshRangeTiles();
        }

        public void SetCardHighlights(
            IReadOnlyDictionary<GridCoord, CardTileHighlight> highlights)
        {
            cardHighlightGrids.Clear();
            pulsingCardHighlightGrids.Clear();
            cardHighlightPulseElapsed = 0f;

            if (highlights != null)
            {
                foreach (KeyValuePair<GridCoord, CardTileHighlight> kvp in highlights)
                {
                    cardHighlightGrids[kvp.Key] = kvp.Value;
                    if (kvp.Value.IsPulsing)
                    {
                        pulsingCardHighlightGrids.Add(kvp.Key);
                    }
                }
            }

            RefreshRangeTiles();
        }

        public void ClearCardHighlights()
        {
            if (cardHighlightGrids.Count == 0 && pulsingCardHighlightGrids.Count == 0)
            {
                return;
            }

            cardHighlightGrids.Clear();
            pulsingCardHighlightGrids.Clear();
            cardHighlightPulseElapsed = 0f;
            RefreshRangeTiles();
        }

        public void SetDangerZone(IEnumerable<GridCoord> grids)
        {
            dangerZoneGrids.Clear();
            if (grids != null)
            {
                foreach (GridCoord grid in grids)
                {
                    dangerZoneGrids.Add(grid);
                }
            }

            RefreshRangeTiles();
        }

        public void ClearDangerZone()
        {
            if (dangerZoneGrids.Count == 0)
            {
                return;
            }

            dangerZoneGrids.Clear();
            RefreshRangeTiles();
        }

        public void SetPreviewAttackRange(IEnumerable<GridCoord> grids)
        {
            previewAttackGrids.Clear();
            if (grids != null)
            {
                foreach (GridCoord grid in grids)
                {
                    previewAttackGrids.Add(grid);
                }
            }

            RefreshRangeTiles();
        }

        public void ClearPreviewAttackRange()
        {
            if (previewAttackGrids.Count == 0)
            {
                return;
            }

            previewAttackGrids.Clear();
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
                    bool hasCardHighlight = cardHighlightGrids.TryGetValue(grid, out CardTileHighlight highlight);
                    Color cardColor = hasCardHighlight
                        ? EvaluateCardHighlightColor(highlight)
                        : default;
                    bool inMovement = HasRangeSource(inMovementGrids, grid);
                    bool inHoverMovement = HasRangeSource(inHoverMovementGrids, grid);
                    int moveBorderMask = inMovement ? ComputeOuterBorderMask(inMovementGrids, grid) : 0;
                    int hoverMoveBorderMask = !inMovement && inHoverMovement ? ComputeOuterBorderMask(inHoverMovementGrids, grid) : 0;

                    tileView.SetCardHighlight(hasCardHighlight, cardColor);
                    tileView.SetDangerZone(dangerZoneGrids.Contains(grid));
                    tileView.SetPreviewAttack(previewAttackGrids.Contains(grid));
                    tileView.SetMovement(inMovement, moveBorderMask);
                    tileView.SetAttack(
                        HasRangeSource(inAttackGrids, grid));
                    tileView.SetHoverMovement(inHoverMovement, hoverMoveBorderMask);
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

        private Color EvaluateCardHighlightColor(CardTileHighlight highlight)
        {
            if (!highlight.IsPulsing)
            {
                return highlight.BaseColor;
            }

            float t = 0.5f - 0.5f * Mathf.Cos(cardHighlightPulseElapsed * highlight.PulseSpeed);
            return Color.Lerp(highlight.BaseColor, highlight.PulseColor.Value, t);
        }

        private WorldCursorStyle GetHoverStyle(GridCoord grid)
        {
            if (HasRangeSource(inAttackGrids, grid) || previewAttackGrids.Contains(grid))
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

        private static int ComputeOuterBorderMask(
            Dictionary<GridCoord, HashSet<UnitId>> ranges,
            GridCoord grid)
        {
            int mask = 0;
            if (!HasRangeSource(ranges, new GridCoord(grid.x, grid.y + 1))) mask |= 1; // North (+Z)
            if (!HasRangeSource(ranges, new GridCoord(grid.x + 1, grid.y))) mask |= 2; // East (+X)
            if (!HasRangeSource(ranges, new GridCoord(grid.x, grid.y - 1))) mask |= 4; // South (-Z)
            if (!HasRangeSource(ranges, new GridCoord(grid.x - 1, grid.y))) mask |= 8; // West (-X)
            return mask;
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

