using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public enum GridDirection
    {
        Up,
        Down,
        Left,
        Right
    }

    public static class GridDirectionExtensions
    {
        public static GridCoord Offset(
            this GridCoord grid,
            GridDirection direction)
        {
            return direction switch
            {
                GridDirection.Up =>
                    new GridCoord(grid.x, grid.y + 1),
                GridDirection.Down =>
                    new GridCoord(grid.x, grid.y - 1),
                GridDirection.Left =>
                    new GridCoord(grid.x - 1, grid.y),
                GridDirection.Right =>
                    new GridCoord(grid.x + 1, grid.y),
                _ => grid
            };
        }
    }

    public sealed class GridNavigationRepeater
    {
        private readonly float initialDelay;
        private readonly float repeatInterval;
        private GridDirection? heldDirection;
        private float nextStepTime;

        public GridNavigationRepeater(
            float initialDelay,
            float repeatInterval)
        {
            this.initialDelay = Mathf.Max(0f, initialDelay);
            this.repeatInterval =
                Mathf.Max(0.02f, repeatInterval);
        }

        public bool TryUpdate(
            GridDirection? direction,
            float currentTime,
            out GridDirection step)
        {
            step = default;

            if (!direction.HasValue)
            {
                heldDirection = null;
                return false;
            }

            if (heldDirection != direction)
            {
                heldDirection = direction;
                nextStepTime = currentTime + initialDelay;
                step = direction.Value;
                return true;
            }

            if (currentTime < nextStepTime)
            {
                return false;
            }

            nextStepTime =
                currentTime + repeatInterval;
            step = direction.Value;
            return true;
        }

        public void Reset()
        {
            heldDirection = null;
            nextStepTime = 0f;
        }
    }
}
