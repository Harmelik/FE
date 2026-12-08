using UnityEngine;
using FE.Core;

namespace FE.Presentation
{
    public readonly struct BattleCameraFocusBounds
    {
        private readonly float minX;
        private readonly float maxX;
        private readonly float minZ;
        private readonly float maxZ;

        public BattleCameraFocusBounds(
            float minX,
            float maxX,
            float minZ,
            float maxZ)
        {
            this.minX = minX;
            this.maxX = maxX;
            this.minZ = minZ;
            this.maxZ = maxZ;
        }

        public Vector3 Clamp(Vector3 focus)
        {
            focus.x = Mathf.Clamp(
                focus.x,
                minX,
                maxX);
            focus.z = Mathf.Clamp(
                focus.z,
                minZ,
                maxZ);
            return focus;
        }
    }

    public static class BattleCameraMapQuery
    {
        public static GridCoord FindInitialGrid(
            BattleContext context,
            GridCoord? preferredGrid)
        {
            if (context == null)
            {
                return new GridCoord(0, 0);
            }

            if (preferredGrid.HasValue &&
                context.Map.IsInside(preferredGrid.Value))
            {
                return preferredGrid.Value;
            }

            foreach (BattleUnit unit in context.Units.AllUnits)
            {
                if (!unit.IsDead &&
                    unit.Fac == Faction.Player &&
                    context.Map.IsInside(unit.CurGrid))
                {
                    return unit.CurGrid;
                }
            }

            return new GridCoord(
                context.Map.Width / 2,
                context.Map.Height / 2);
        }

        public static float CalculateOverviewDistance(
            int mapWidth,
            int mapHeight,
            float cellSize,
            float fieldOfView,
            float aspect,
            float configuredMaximum)
        {
            float safeCellSize = Mathf.Max(0.1f, cellSize);
            float safeAspect = Mathf.Max(0.5f, aspect);
            float halfVerticalFov =
                fieldOfView * 0.5f * Mathf.Deg2Rad;
            float tangent = Mathf.Max(
                0.1f,
                Mathf.Tan(halfVerticalFov));
            float verticalDistance =
                mapHeight * safeCellSize * 0.5f / tangent;
            float horizontalDistance =
                mapWidth * safeCellSize * 0.5f /
                (tangent * safeAspect);

            return Mathf.Max(
                configuredMaximum,
                Mathf.Max(
                    verticalDistance,
                    horizontalDistance));
        }
    }
}
