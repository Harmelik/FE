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
                if (unit.IsOnBoard &&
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

        public static GridDirection RemapDirectionForYaw(
            GridDirection inputDirection,
            float cameraYawDegrees)
        {
            float normalizedYaw = Mathf.Repeat(cameraYawDegrees, 360f);
            int quadrant = Mathf.RoundToInt(normalizedYaw / 90f) % 4;

            return quadrant switch
            {
                1 => inputDirection switch
                {
                    GridDirection.Up => GridDirection.Right,
                    GridDirection.Right => GridDirection.Down,
                    GridDirection.Down => GridDirection.Left,
                    GridDirection.Left => GridDirection.Up,
                    _ => inputDirection
                },
                2 => inputDirection switch
                {
                    GridDirection.Up => GridDirection.Down,
                    GridDirection.Right => GridDirection.Left,
                    GridDirection.Down => GridDirection.Up,
                    GridDirection.Left => GridDirection.Right,
                    _ => inputDirection
                },
                3 => inputDirection switch
                {
                    GridDirection.Up => GridDirection.Left,
                    GridDirection.Right => GridDirection.Up,
                    GridDirection.Down => GridDirection.Right,
                    GridDirection.Left => GridDirection.Down,
                    _ => inputDirection
                },
                _ => inputDirection
            };
        }

        public static float CalculateZoomLinkedPitch(
            float distance,
            float minDistance,
            float maxDistance,
            float minPitch,
            float maxPitch,
            float manualPitchOffset = 0f,
            float absoluteMinPitch = 28f,
            float absoluteMaxPitch = 78f)
        {
            float t = Mathf.InverseLerp(minDistance, maxDistance, distance);
            float basePitch = Mathf.Lerp(minPitch, maxPitch, t);
            return Mathf.Clamp(
                basePitch + manualPitchOffset,
                absoluteMinPitch,
                absoluteMaxPitch);
        }

        public static Vector2 CalculateEdgePanVector(
            Vector2 mousePosition,
            float screenWidth,
            float screenHeight,
            float marginPx,
            bool excludeBottomCardBand = true)
        {
            if (screenWidth <= 0f || screenHeight <= 0f || marginPx <= 0f)
            {
                return Vector2.zero;
            }

            if (mousePosition.x < 0f ||
                mousePosition.x > screenWidth ||
                mousePosition.y < 0f ||
                mousePosition.y > screenHeight)
            {
                return Vector2.zero;
            }

            float edgeX = 0f;
            if (mousePosition.x < marginPx)
            {
                float d = Mathf.Clamp01(1f - mousePosition.x / marginPx);
                edgeX = -(d * d);
            }
            else if (mousePosition.x > screenWidth - marginPx)
            {
                float d = Mathf.Clamp01(1f - (screenWidth - mousePosition.x) / marginPx);
                edgeX = d * d;
            }

            float edgeY = 0f;
            if (mousePosition.y > screenHeight - marginPx)
            {
                float d = Mathf.Clamp01(1f - (screenHeight - mousePosition.y) / marginPx);
                edgeY = d * d;
            }
            else if (mousePosition.y < marginPx)
            {
                bool insideCardBand =
                    excludeBottomCardBand &&
                    mousePosition.x >= screenWidth * 0.16f &&
                    mousePosition.x <= screenWidth * 0.84f;
                if (!insideCardBand)
                {
                    float d = Mathf.Clamp01(1f - mousePosition.y / marginPx);
                    edgeY = -(d * d);
                }
            }

            return Vector2.ClampMagnitude(new Vector2(edgeX, edgeY), 1f);
        }
    }
}
