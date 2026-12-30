using System.Collections.Generic;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Smoothly dither-fades Mountain, Wall, and Forest obstacles when they sit
    /// along the camera's sightline to any unit or the active grid cursor.
    /// </summary>
    public sealed class BattleTerrainOcclusionController : MonoBehaviour
    {
        [SerializeField, Range(0.1f, 0.8f)] private float fadedAlpha = 0.28f;
        [SerializeField, Min(1f)] private float fadeSpeed = 10f;
        [SerializeField] private float sightlineCheckPadding = 0.14f;

        private Camera battleCamera;
        private BattleContext context;
        private GridMapView gridMapView;
        private GridCursorController gridCursor;

        private readonly List<ObstacleTileState> obstacleTiles = new();
        private readonly List<Vector3> focusPoints = new(16);

        private struct ObstacleTileState
        {
            public GridTileView TileView;
            public float CurrentFade;
        }

        public void Init(
            Camera targetCamera,
            BattleContext battleContext,
            GridMapView mapView,
            GridCursorController cursor)
        {
            if (gridMapView != null)
            {
                gridMapView.MapVisualsRefreshed -= OnMapVisualsRefreshed;
            }

            battleCamera = targetCamera != null ? targetCamera : Camera.main;
            context = battleContext;
            gridMapView = mapView;
            gridCursor = cursor;

            if (gridMapView != null)
            {
                gridMapView.MapVisualsRefreshed += OnMapVisualsRefreshed;
            }

            RebuildObstacleCache(context?.Map);
        }

        private void OnMapVisualsRefreshed(BattleMap map)
        {
            RebuildObstacleCache(map);
        }

        private void RebuildObstacleCache(BattleMap map)
        {
            for (int i = 0; i < obstacleTiles.Count; i++)
            {
                if (obstacleTiles[i].TileView != null)
                {
                    obstacleTiles[i].TileView.SetOcclusionFade(1f);
                }
            }

            obstacleTiles.Clear();

            if (map == null || gridMapView == null)
            {
                return;
            }

            for (int x = 0; x < map.Width; x++)
            {
                for (int y = 0; y < map.Height; y++)
                {
                    var grid = new GridCoord(x, y);
                    TerrainType type = map.GetTerrainType(grid);
                    if (type != TerrainType.Mountain &&
                        type != TerrainType.Wall &&
                        type != TerrainType.Forest)
                    {
                        continue;
                    }

                    if (gridMapView.TryGetTileView(grid, out GridTileView tileView) &&
                        tileView != null)
                    {
                        obstacleTiles.Add(new ObstacleTileState
                        {
                            TileView = tileView,
                            CurrentFade = 1f
                        });
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (obstacleTiles.Count == 0 || context == null || gridMapView == null)
            {
                return;
            }

            if (battleCamera == null)
            {
                battleCamera = Camera.main;
                if (battleCamera == null)
                {
                    return;
                }
            }

            CollectFocusPoints();
            Vector3 camPos = battleCamera.transform.position;
            float maxDelta = fadeSpeed * Time.unscaledDeltaTime;

            for (int i = 0; i < obstacleTiles.Count; i++)
            {
                ObstacleTileState state = obstacleTiles[i];
                if (state.TileView == null)
                {
                    continue;
                }

                bool blocking = IsBlockingAnyFocus(camPos, state.TileView);
                float targetAlpha = blocking ? fadedAlpha : 1f;
                state.CurrentFade = Mathf.MoveTowards(state.CurrentFade, targetAlpha, maxDelta);
                state.TileView.SetOcclusionFade(state.CurrentFade);
                obstacleTiles[i] = state;
            }
        }

        private void CollectFocusPoints()
        {
            focusPoints.Clear();

            IReadOnlyList<BattleUnit> units = context.Units.AllUnits;
            for (int i = 0; i < units.Count; i++)
            {
                BattleUnit unit = units[i];
                if (unit == null || !unit.IsOnBoard)
                {
                    continue;
                }

                Vector3 groundPos = gridMapView.GetWorldPosition(unit.CurGrid);
                focusPoints.Add(groundPos + Vector3.up * 0.45f);
            }

            if (gridCursor != null && gridCursor.CurrentGrid.HasValue)
            {
                focusPoints.Add(
                    gridMapView.GetWorldPosition(gridCursor.CurrentGrid.Value) + Vector3.up * 0.1f);
            }
        }

        private bool IsBlockingAnyFocus(Vector3 camPos, GridTileView tileView)
        {
            if (!tileView.TryGetObstacleBounds(out Bounds bounds))
            {
                return false;
            }

            for (int i = 0; i < focusPoints.Count; i++)
            {
                Vector3 focus = focusPoints[i];
                Vector3 toFocus = focus - camPos;
                float dist = toFocus.magnitude;
                if (dist <= 0.25f)
                {
                    continue;
                }

                var ray = new Ray(camPos, toFocus / dist);
                if (bounds.IntersectRay(ray, out float hitDist) &&
                    hitDist > 0.05f &&
                    hitDist < dist - sightlineCheckPadding)
                {
                    return true;
                }
            }

            return false;
        }

        private void OnDestroy()
        {
            if (gridMapView != null)
            {
                gridMapView.MapVisualsRefreshed -= OnMapVisualsRefreshed;
            }
        }
    }
}
