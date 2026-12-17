using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace FE.Core
{
    public enum CardinalDirection
    {
        North,
        East,
        South,
        West
    }

    public enum CardAreaShapeKind
    {
        SingleTarget,
        UnoccupiedTile,
        SelfCenteredDiamond,
        DirectionalPattern
    }

    /// <summary>
    /// Immutable spatial targeting and area-of-effect shape definition for cards.
    /// </summary>
    public sealed class CardAreaShape
    {
        private readonly ReadOnlyCollection<GridCoord> baseEastOffsetsView;

        public CardAreaShapeKind Kind { get; }
        public int Radius { get; }
        public bool IncludeCenter { get; }
        public GridCoord PatternCenterOffset { get; }
        public IReadOnlyList<GridCoord> BaseEastOffsets => baseEastOffsetsView;

        private CardAreaShape(
            CardAreaShapeKind kind,
            int radius,
            GridCoord patternCenterOffset,
            IList<GridCoord> baseEastOffsets,
            bool includeCenter = false)
        {
            Kind = kind;
            Radius = radius;
            IncludeCenter = includeCenter;
            PatternCenterOffset = patternCenterOffset;
            baseEastOffsetsView = new ReadOnlyCollection<GridCoord>(
                baseEastOffsets ?? Array.Empty<GridCoord>());
        }

        public static CardAreaShape Single() =>
            new CardAreaShape(CardAreaShapeKind.SingleTarget, 0, default, null);

        public static CardAreaShape UnoccupiedTile() =>
            new CardAreaShape(CardAreaShapeKind.UnoccupiedTile, 0, default, null);

        public static CardAreaShape SelfDiamond(int radius, bool includeCenter = false)
        {
            if (radius < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(radius),
                    radius,
                    "Diamond radius cannot be negative.");
            }

            return new CardAreaShape(
                CardAreaShapeKind.SelfCenteredDiamond,
                radius,
                default,
                null,
                includeCenter);
        }

        public static CardAreaShape Directional(
            IEnumerable<GridCoord> eastOffsets,
            GridCoord patternCenterOffset = default)
        {
            if (eastOffsets == null)
            {
                throw new ArgumentNullException(nameof(eastOffsets));
            }

            var list = new List<GridCoord>(eastOffsets);
            if (list.Count == 0)
            {
                throw new ArgumentException(
                    "Directional pattern must contain at least one offset.",
                    nameof(eastOffsets));
            }

            return new CardAreaShape(
                CardAreaShapeKind.DirectionalPattern,
                0,
                patternCenterOffset,
                list);
        }

        public static CardAreaShape Hammer3x3()
        {
            var offsets = new List<GridCoord>(9);
            for (int dx = 1; dx <= 3; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    offsets.Add(new GridCoord(dx, dy));
                }
            }

            return Directional(offsets, new GridCoord(2, 0));
        }

        public static CardAreaShape Volley1x3()
        {
            var offsets = new[]
            {
                new GridCoord(2, -1),
                new GridCoord(2, 0),
                new GridCoord(2, 1)
            };
            return Directional(offsets, new GridCoord(2, 0));
        }

        public static CardAreaShape Line(int length)
        {
            if (length <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(length),
                    length,
                    "Line length must be positive.");
            }

            var offsets = new List<GridCoord>(length);
            for (int dx = 1; dx <= length; dx++)
            {
                offsets.Add(new GridCoord(dx, 0));
            }

            return Directional(offsets, new GridCoord(1, 0));
        }

        public static GridCoord RotateFromEast(GridCoord offset, CardinalDirection direction)
        {
            return direction switch
            {
                CardinalDirection.East => offset,
                CardinalDirection.North => new GridCoord(-offset.y, offset.x),
                CardinalDirection.West => new GridCoord(-offset.x, -offset.y),
                CardinalDirection.South => new GridCoord(offset.y, -offset.x),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(direction),
                    direction,
                    "Unknown cardinal direction.")
            };
        }

        public List<GridCoord> ResolveAffectedGrids(
            BattleMap map,
            GridCoord origin,
            CardinalDirection? direction = null,
            GridCoord? anchorOverride = null,
            int aoeRadiusOverride = 0)
        {
            var grids = new List<GridCoord>();
            if (map == null)
            {
                return grids;
            }

            switch (Kind)
            {
                case CardAreaShapeKind.SingleTarget:
                case CardAreaShapeKind.UnoccupiedTile:
                {
                    GridCoord center = anchorOverride ?? origin;
                    int radius = Math.Max(Radius, aoeRadiusOverride);
                    if (radius <= 0)
                    {
                        if (map.IsInside(center))
                        {
                            grids.Add(center);
                        }
                    }
                    else
                    {
                        AddDiamondGrids(map, center, radius, includeCenter: true, grids);
                    }

                    break;
                }

                case CardAreaShapeKind.SelfCenteredDiamond:
                {
                    GridCoord center = anchorOverride ?? origin;
                    int radius = Math.Max(Radius, aoeRadiusOverride);
                    AddDiamondGrids(map, center, radius, includeCenter: IncludeCenter, grids);
                    break;
                }

                case CardAreaShapeKind.DirectionalPattern:
                {
                    CardinalDirection dir = direction ?? CardinalDirection.East;
                    GridCoord anchor = anchorOverride ?? origin;
                    for (int i = 0; i < baseEastOffsetsView.Count; i++)
                    {
                        GridCoord rawOffset = baseEastOffsetsView[i];
                        if (anchorOverride.HasValue)
                        {
                            rawOffset = new GridCoord(
                                rawOffset.x - PatternCenterOffset.x,
                                rawOffset.y - PatternCenterOffset.y);
                        }

                        GridCoord rotated = RotateFromEast(rawOffset, dir);
                        var tile = new GridCoord(anchor.x + rotated.x, anchor.y + rotated.y);
                        if (map.IsInside(tile))
                        {
                            grids.Add(tile);
                        }
                    }

                    break;
                }
            }

            return grids;
        }

        private static void AddDiamondGrids(
            BattleMap map,
            GridCoord center,
            int radius,
            bool includeCenter,
            List<GridCoord> output)
        {
            for (int x = center.x - radius; x <= center.x + radius; x++)
            {
                for (int y = center.y - radius; y <= center.y + radius; y++)
                {
                    int dist = Math.Abs(x - center.x) + Math.Abs(y - center.y);
                    if (dist > radius || (!includeCenter && dist == 0))
                    {
                        continue;
                    }

                    var grid = new GridCoord(x, y);
                    if (map.IsInside(grid))
                    {
                        output.Add(grid);
                    }
                }
            }
        }
    }
}
