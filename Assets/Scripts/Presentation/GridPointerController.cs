using FE.Battle;
using FE.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FE.Presentation
{
    public sealed class GridPointerController :
        MonoBehaviour
    {
        [SerializeField] private LayerMask tileLayerMask;
        [SerializeField] private Camera battleCamera;

        private bool isInitialized;
        private GridGeometry geometry;
        private BattleMap battleMap;
        private GridCursorController gridCursor;
        private BattleInputRouter inputRouter;

        public void Init(
            GridGeometry gridGeometry,
            BattleMap map,
            GridCursorController cursor,
            BattleInputRouter router)
        {
            if (battleCamera == null ||
                gridGeometry == null ||
                map == null ||
                cursor == null ||
                router == null)
            {
                Debug.LogError(
                    "GridPointerController dependencies are missing.",
                    this);
                enabled = false;
                return;
            }

            if (inputRouter != null)
            {
                inputRouter.PointerMoved -= OnPointerMoved;
            }

            geometry = gridGeometry;
            battleMap = map;
            gridCursor = cursor;
            inputRouter = router;
            inputRouter.PointerMoved += OnPointerMoved;
            isInitialized = true;
        }

        public bool TryGetGridUnderPointer(
            Vector2 screenPosition,
            out GridCoord grid)
        {
            grid = default;
            if (!isInitialized ||
                battleCamera == null)
            {
                return false;
            }

            Ray ray =
                battleCamera.ScreenPointToRay(screenPosition);
            var groundPlane = new Plane(
                Vector3.up,
                geometry.Origin + Vector3.up * 0.05f);

            if (groundPlane.Raycast(ray, out float enter) && enter > 0f)
            {
                grid = geometry.WorldPosToGrid(ray.GetPoint(enter));
                return battleMap.IsInside(grid);
            }

            if (tileLayerMask.value != 0 &&
                Physics.Raycast(
                    ray,
                    out RaycastHit hitInfo,
                    100f,
                    tileLayerMask))
            {
                grid = geometry.WorldPosToGrid(hitInfo.point);
                return battleMap.IsInside(grid);
            }

            return false;
        }

        private void OnPointerMoved(Vector2 screenPosition)
        {
            if (!isInitialized)
            {
                return;
            }

            if (EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject())
            {
                gridCursor.ClearCursor();
                return;
            }

            if (TryGetGridUnderPointer(
                    screenPosition,
                    out GridCoord grid))
            {
                gridCursor.SetCursor(grid);
            }
            else
            {
                gridCursor.ClearCursor();
            }
        }

        private void OnDestroy()
        {
            if (inputRouter != null)
            {
                inputRouter.PointerMoved -= OnPointerMoved;
            }
        }
    }
}
