using System;
using FE.Battle;
using FE.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class GridPointerController : MonoBehaviour
    {
        [SerializeField] private LayerMask tileLayerMask;
        [SerializeField] private Camera battleCamera;
        private bool isInit;
        private GridGeometry geometry;
        private GridMapView gridMapView;
        private BattleMap bmMap;
        public event Action<GridCoord> TileSelected;
        public event Action CancelRequested;

        private GridCoord? curHoverGrid;
        public event Action<GridCoord?> HoverGridChanged;

        public bool lockInput;

        public bool IsGameplayInputEnabled => !lockInput;

        public void SetGameplayInputEnabled(bool isEnabled)
        {
            lockInput = !isEnabled;

            if (!isEnabled)
            {
                UpdateHoveredGrid(null);
            }
        }

        private void Update()
        {
            if (!isInit) return;

            if (Input.GetMouseButtonDown(1))
            {
                CancelRequested?.Invoke();
            }

            if (EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject())
            {
                UpdateHoveredGrid(null);
                return;
            }

            if (lockInput)
            {
                UpdateHoveredGrid(null);
                return;
            }

            Ray ray = battleCamera.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out var hitInfo, 100f, tileLayerMask))
            {
                var curGrid = geometry.WorldPosToGrid(hitInfo.point);
                if (!bmMap.IsInside(curGrid))
                {
                    UpdateHoveredGrid(null);
                    HoverGridChanged?.Invoke(null);
                    curHoverGrid = null;
                    return;
                }
                UpdateHoveredGrid(curGrid);
                if (curGrid != curHoverGrid)
                {
                    HoverGridChanged?.Invoke(curGrid);
                    curHoverGrid = curGrid;
                }
                if(Input.GetMouseButtonDown(0))
                {
                    TileSelected?.Invoke(curGrid);
                }
            }
            else
            {
                gridMapView.ClearHovered();
                HoverGridChanged?.Invoke(null);
            }
        }

        private void UpdateHoveredGrid(GridCoord? grid)
        {
            if (curHoverGrid == grid)
            {
                return;
            }

            curHoverGrid = grid;

            if (grid.HasValue)
            {
                gridMapView.SetHovered(grid.Value);
            }
            else
            {
                gridMapView.ClearHovered();
            }

            HoverGridChanged?.Invoke(grid);
        }

        public void Init(GridMapView map, GridGeometry geometry, BattleMap battleMap)
        {
            if (battleCamera == null)
            {
                Debug.LogError("GridPointerController: Battle Camera 未赋值。", this);
                enabled = false;
                return;
            }

            if (map == null || geometry == null || battleMap == null)
            {
                Debug.LogError("GridPointerController: 运行时依赖未注入。", this);
                enabled = false;
                return;
            }

            if (tileLayerMask.value == 0)
            {
                Debug.LogError("GridPointerController: Tile Layer Mask 没有选择任何 Layer。", this);
                enabled = false;
                return;
            }

            gridMapView = map;
            this.geometry = geometry;
            bmMap = battleMap;
            isInit = true;
        }
    }
}

