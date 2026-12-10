using System;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public sealed class GridCursorController :
        MonoBehaviour
    {
        private BattleMap map;
        private GridMapView gridMapView;
        private BattleInputRouter inputRouter;
        private GridCoord? currentGrid;
        private GridCoord? lastGrid;
        private Func<float> cameraYawProvider;
        private bool isInitialized;
        private bool navigationEnabled = true;

        public GridCoord? CurrentGrid => currentGrid;
        public bool HasCursor => currentGrid.HasValue;

        public event Action<GridCoord?> CursorChanged;

        public void BindCameraYawProvider(Func<float> yawProvider)
        {
            cameraYawProvider = yawProvider;
        }

        public void Init(
            BattleMap battleMap,
            GridMapView mapView,
            BattleInputRouter router)
        {
            if (battleMap == null ||
                mapView == null ||
                router == null)
            {
                Debug.LogError(
                    "GridCursorController dependencies are missing.");
                enabled = false;
                return;
            }

            if (inputRouter != null)
            {
                inputRouter.NavigationStepRequested -=
                    OnNavigationStepRequested;
            }

            map = battleMap;
            gridMapView = mapView;
            inputRouter = router;
            inputRouter.NavigationStepRequested +=
                OnNavigationStepRequested;
            isInitialized = true;
        }

        public void SetNavigationEnabled(bool isEnabled)
        {
            navigationEnabled = isEnabled;
        }

        public bool SetCursor(GridCoord grid)
        {
            if (!isInitialized ||
                !map.IsInside(grid))
            {
                return false;
            }

            if (currentGrid == grid)
            {
                return true;
            }

            currentGrid = grid;
            lastGrid = grid;
            gridMapView.SetHovered(grid);
            CursorChanged?.Invoke(grid);
            return true;
        }

        public bool TryMove(GridDirection direction)
        {
            if (!isInitialized ||
                !navigationEnabled)
            {
                return false;
            }

            GridCoord? origin =
                currentGrid ?? lastGrid;
            if (!origin.HasValue)
            {
                return false;
            }

            GridDirection mappedDirection = cameraYawProvider != null
                ? BattleCameraMapQuery.RemapDirectionForYaw(direction, cameraYawProvider())
                : direction;
            GridCoord destination =
                origin.Value.Offset(mappedDirection);
            if (SetCursor(destination))
            {
                return true;
            }

            if (!currentGrid.HasValue)
            {
                SetCursor(origin.Value);
            }

            return false;
        }

        public void ClearCursor()
        {
            if (!currentGrid.HasValue)
            {
                return;
            }

            currentGrid = null;
            gridMapView?.ClearHovered();
            CursorChanged?.Invoke(null);
        }

        private void OnNavigationStepRequested(
            GridDirection direction)
        {
            TryMove(direction);
        }

        private void OnDestroy()
        {
            if (inputRouter != null)
            {
                inputRouter.NavigationStepRequested -=
                    OnNavigationStepRequested;
            }
        }
    }
}
