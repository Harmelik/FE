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
    /// 
    /// </summary>
    public class BattleMap
    {
        private readonly TerrainType[,] _terrainTypes;
        private readonly Dictionary<GridCoord, TemporaryTerrainOverride> _temporaryOverrides = new();

        public int Width { get; }
        public int Height { get; }

        public BattleMap(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), width, "width error:" + width.ToString());
            }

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
            return TerrainCatalog.Get(GetTerrainType(grid));
        }

        public TerrainType GetTerrainType(GridCoord grid)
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
            if (_temporaryOverrides.Count == 0)
            {
                return revertedGrids;
            }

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
                    revertedGrids.Add(grid);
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

        internal void RestoreTerrainTypes(
            TerrainType[,] terrainTypes,
            TemporaryTerrainOverride[] temporaryOverrides = null)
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
        }
    }
}


