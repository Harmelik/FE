using System;
using System.Collections.Generic;

namespace FE.Core
{
    public readonly struct TemporaryTerrainOverride
    {
        public GridCoord Grid { get; }
        public TerrainType OriginalTerrain { get; }
        public TerrainType OverrideTerrain { get; }
        public int RemainingTurns { get; }

        public TemporaryTerrainOverride(
            GridCoord grid,
            TerrainType originalTerrain,
            TerrainType overrideTerrain,
            int remainingTurns)
        {
            if (remainingTurns < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(remainingTurns),
                    remainingTurns,
                    "Temporary terrain duration must be positive.");
            }

            Grid = grid;
            OriginalTerrain = originalTerrain;
            OverrideTerrain = overrideTerrain;
            RemainingTurns = remainingTurns;
        }
    }

    /// <summary>
    /// Manages the base terrain grid, temporary base overrides, and single-layer tactical overlays.
    /// </summary>
    public class BattleMap
    {
        private readonly TerrainType[,] _terrainTypes;
        private readonly Dictionary<GridCoord, TemporaryTerrainOverride> _temporaryOverrides = new();
        private readonly Dictionary<GridCoord, TileOverlayInstance> _overlays = new();

        internal bool IsScenarioMap { get; private set; }
        public int Width { get; }
        public int Height { get; }

        public BattleMap(int width, int height, bool isScenarioMap = false)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), width, "width error:" + width.ToString());
            }

            IsScenarioMap = isScenarioMap;
            Width = width;
            Height = height;
            _terrainTypes = new TerrainType[Width, Height];

            for (var i = 0; i < Width; i++)
            {
                for (var j = 0; j < Height; j++)
                {
                    _terrainTypes[i, j] = TerrainType.Plain;
                }
            }
        }

        public bool IsInside(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height;
        }

        public bool IsInside(GridCoord grid)
        {
            return IsInside(grid.x, grid.y);
        }

        public bool IsWalkable(GridCoord grid)
        {
            return CanEnter(grid, MovementType.Foot);
        }

        public bool CanEnter(
            GridCoord grid,
            MovementType movementType)
        {
            return IsInside(grid) &&
                   GetTerrain(grid).CanEnter(movementType);
        }

        public int GetMovementCost(GridCoord grid)
        {
            return GetTerrain(grid).MovementCost;
        }

        public TerrainProfile GetTerrain(GridCoord grid)
        {
            TerrainProfile baseProfile = TerrainCatalog.Get(GetBaseTerrainType(grid));
            if (_overlays.TryGetValue(grid, out TileOverlayInstance overlay) &&
                overlay.Type != TileOverlayType.None)
            {
                return TerrainProfile.CombineWithOverlay(
                    baseProfile,
                    TileOverlayCatalog.Get(overlay.Type));
            }

            return baseProfile;
        }

        public TerrainType GetBaseTerrainType(GridCoord grid)
        {
            if (!IsInside(grid))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(grid),
                    grid,
                    "Grid coordinate must be inside the map.");
            }

            return _terrainTypes[grid.x, grid.y];
        }

        public TerrainType GetTerrainType(GridCoord grid)
        {
            TerrainType baseType = GetBaseTerrainType(grid);
            if (_overlays.TryGetValue(grid, out TileOverlayInstance overlay) &&
                overlay.Type == TileOverlayType.EmpowermentArray)
            {
                return TerrainType.EmpowermentArray;
            }

            return baseType;
        }

        public bool TryGetOverlay(GridCoord grid, out TileOverlayInstance overlay)
        {
            if (!IsInside(grid))
            {
                overlay = default;
                return false;
            }

            return _overlays.TryGetValue(grid, out overlay);
        }

        public bool IsBurning(GridCoord grid)
        {
            return _overlays.TryGetValue(grid, out TileOverlayInstance overlay) &&
                   overlay.Type == TileOverlayType.Burning;
        }

        public void SetOverlay(
            GridCoord grid,
            TileOverlayType overlayType,
            Faction ownerFaction = Faction.Player,
            int durationTurns = 1,
            int power = 0,
            int secondaryPower = 0)
        {
            if (!IsInside(grid))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(grid),
                    grid,
                    "Grid coordinate must be inside the map.");
            }

            if (overlayType == TileOverlayType.None)
            {
                _overlays.Remove(grid);
                return;
            }

            // Single-layer overlay model: new overlay cleanly replaces previous overlay on this tile.
            _overlays[grid] = new TileOverlayInstance(
                grid,
                overlayType,
                ownerFaction,
                durationTurns,
                power,
                secondaryPower);
        }

        public bool RemoveOverlay(GridCoord grid)
        {
            return IsInside(grid) && _overlays.Remove(grid);
        }

        public void SetTerrain(
            GridCoord grid,
            TerrainType terrainType)
        {
            SetTerrain(grid, terrainType, durationTurns: 0);
        }

        public void SetTerrain(
            GridCoord grid,
            TerrainType terrainType,
            int durationTurns)
        {
            if (!IsInside(grid))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(grid),
                    grid,
                    "Grid coordinate must be inside the map.");
            }

            if (durationTurns <= 0) IsScenarioMap = true;
            if (terrainType == TerrainType.EmpowermentArray)
            {
                SetOverlay(
                    grid,
                    TileOverlayType.EmpowermentArray,
                    Faction.Player,
                    durationTurns);
                return;
            }

            if (durationTurns <= 0)
            {
                _temporaryOverrides.Remove(grid);
                _terrainTypes[grid.x, grid.y] = terrainType;
                return;
            }

            TerrainType originalTerrain =
                _temporaryOverrides.TryGetValue(grid, out TemporaryTerrainOverride existing)
                    ? existing.OriginalTerrain
                    : _terrainTypes[grid.x, grid.y];

            _temporaryOverrides[grid] = new TemporaryTerrainOverride(
                grid,
                originalTerrain,
                terrainType,
                durationTurns);
            _terrainTypes[grid.x, grid.y] = terrainType;
        }

        internal List<GridCoord> TickTemporaryTerrains()
        {
            var revertedGrids = new List<GridCoord>();
            var revertedLookup = new HashSet<GridCoord>();

            if (_temporaryOverrides.Count > 0)
            {
                var keys = new List<GridCoord>(_temporaryOverrides.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    GridCoord grid = keys[i];
                    TemporaryTerrainOverride entry = _temporaryOverrides[grid];
                    int nextTurns = entry.RemainingTurns - 1;
                    if (nextTurns <= 0)
                    {
                        _terrainTypes[grid.x, grid.y] = entry.OriginalTerrain;
                        _temporaryOverrides.Remove(grid);
                        if (revertedLookup.Add(grid))
                        {
                            revertedGrids.Add(grid);
                        }
                    }
                    else
                    {
                        _temporaryOverrides[grid] = new TemporaryTerrainOverride(
                            grid,
                            entry.OriginalTerrain,
                            entry.OverrideTerrain,
                            nextTurns);
                    }
                }
            }

            if (_overlays.Count > 0)
            {
                var overlayKeys = new List<GridCoord>(_overlays.Keys);
                for (int i = 0; i < overlayKeys.Count; i++)
                {
                    GridCoord grid = overlayKeys[i];
                    TileOverlayInstance overlay = _overlays[grid];
                    if (overlay.IsPermanent)
                    {
                        continue;
                    }

                    int nextTurns = overlay.RemainingTurns - 1;
                    if (nextTurns <= 0)
                    {
                        _overlays.Remove(grid);
                        if (revertedLookup.Add(grid))
                        {
                            revertedGrids.Add(grid);
                        }
                    }
                    else
                    {
                        _overlays[grid] = overlay.WithRemainingTurns(nextTurns);
                    }
                }
            }

            return revertedGrids;
        }

        internal TerrainType[,] CaptureTerrainTypes()
        {
            return (TerrainType[,])_terrainTypes.Clone();
        }

        internal TemporaryTerrainOverride[] CaptureTemporaryTerrains()
        {
            if (_temporaryOverrides.Count == 0)
            {
                return Array.Empty<TemporaryTerrainOverride>();
            }

            var list = new TemporaryTerrainOverride[_temporaryOverrides.Count];
            int idx = 0;
            foreach (TemporaryTerrainOverride entry in _temporaryOverrides.Values)
            {
                list[idx++] = entry;
            }

            return list;
        }

        internal TileOverlayInstance[] CaptureOverlays()
        {
            if (_overlays.Count == 0)
            {
                return Array.Empty<TileOverlayInstance>();
            }

            var list = new TileOverlayInstance[_overlays.Count];
            int idx = 0;
            foreach (TileOverlayInstance entry in _overlays.Values)
            {
                list[idx++] = entry;
            }

            return list;
        }

        internal void RestoreTerrainTypes(
            TerrainType[,] terrainTypes,
            TemporaryTerrainOverride[] temporaryOverrides = null,
            TileOverlayInstance[] overlays = null)
        {
            if (terrainTypes == null ||
                terrainTypes.GetLength(0) != Width ||
                terrainTypes.GetLength(1) != Height)
            {
                throw new ArgumentException(
                    "Terrain snapshot dimensions do not match the map.",
                    nameof(terrainTypes));
            }

            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    _terrainTypes[x, y] = terrainTypes[x, y];
                }
            }

            _temporaryOverrides.Clear();
            if (temporaryOverrides != null)
            {
                for (int i = 0; i < temporaryOverrides.Length; i++)
                {
                    TemporaryTerrainOverride entry = temporaryOverrides[i];
                    if (IsInside(entry.Grid) && entry.RemainingTurns > 0)
                    {
                        _temporaryOverrides[entry.Grid] = entry;
                    }
                }
            }

            _overlays.Clear();
            if (overlays != null)
            {
                for (int i = 0; i < overlays.Length; i++)
                {
                    TileOverlayInstance entry = overlays[i];
                    if (IsInside(entry.Grid) && entry.Type != TileOverlayType.None)
                    {
                        _overlays[entry.Grid] = entry;
                    }
                }
            }
        }
    }
}


