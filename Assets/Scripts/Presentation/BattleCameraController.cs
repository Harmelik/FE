using FE.Battle;
using FE.Core;
using UnityEngine;

namespace FE.Presentation
{
    public sealed class BattleCameraController :
        MonoBehaviour
    {
        [SerializeField] private Camera battleCamera;
        [SerializeField, Min(0.01f)]
        private float followSmoothTime = 0.22f;
        [SerializeField, Min(0.01f)]
        private float panSpeed = 8f;
        [SerializeField, Min(0.001f)]
        private float mouseDragSensitivity = 0.08f;
        [SerializeField, Min(0.1f)]
        private float initialDistance = 12.5f;
        [SerializeField, Min(0.01f)]
        private float zoomSmoothTime = 0.12f;
        [SerializeField, Min(0.01f)]
        private float zoomStep = 1.8f;
        [SerializeField, Min(0.1f)]
        private float minDistance = 7.5f;
        [SerializeField, Min(0.1f)]
        private float maxDistance = 24f;
        [SerializeField, Min(0.1f)]
        private float initialOrthographicSize = 3.2f;
        [SerializeField, Min(0.1f)]
        private float minOrthographicSize = 1.5f;
        [SerializeField, Min(0.1f)]
        private float maxOrthographicSize = 8f;
        [SerializeField, Min(0.01f)]
        private float orthographicZoomStep = 0.4f;
        [SerializeField, Min(0f)]
        private float manualFollowPause = 0.8f;
        [SerializeField, Min(0f)]
        private float boundsPadding = 0.25f;

        private BattleMap map;
        private GridMapView gridMapView;
        private GridCursorController gridCursor;
        private BattleInputRouter inputRouter;
        private Quaternion fixedRotation;
        private Vector3 currentFocus;
        private Vector3 desiredFocus;
        private Vector3 lastCursorFocus;
        private Vector3 followVelocity;
        private float zoomVelocity;
        private float orthographicZoomVelocity;
        private Vector2 panInput;
        private bool panIsPointerDelta;
        private float currentDistance;
        private float desiredDistance;
        private float currentOrthographicSize;
        private float desiredOrthographicSize;
        private float lastManualPanTime;
        private bool hasCursorFocus;
        private bool isInitialized;
        private bool inputEnabled = true;
        private bool followCursor;
        private bool isOrthographic;
        private BattleCameraFocusBounds focusBounds;

        public void Init(
            Camera camera,
            GridGeometry geometry,
            BattleContext context,
            GridMapView mapView,
            GridCursorController cursor,
            BattleInputRouter router)
        {
            if (camera == null ||
                geometry == null ||
                context == null ||
                mapView == null ||
                cursor == null ||
                router == null)
            {
                Debug.LogError(
                    "BattleCameraController dependencies are missing.",
                    this);
                enabled = false;
                return;
            }

            if (gridCursor != null)
            {
                gridCursor.CursorChanged -=
                    OnCursorChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.CameraPanRequested -=
                    OnCameraPanRequested;
                inputRouter.CameraZoomRequested -=
                    OnCameraZoomRequested;
                inputRouter.InputModeChanged -=
                    OnInputModeChanged;
                inputRouter.FocusRequested -=
                    OnFocusRequested;
            }

            battleCamera = camera;
            isOrthographic = camera.orthographic;
            map = context.Map;
            gridMapView = mapView;
            gridCursor = cursor;
            inputRouter = router;
            followCursor =
                router.CurrentInputMode ==
                BattleInputMode.Gamepad;
            fixedRotation = camera.transform.rotation;

            Vector3 firstCell = geometry.GetCellCenter(
                new GridCoord(0, 0));
            Vector3 lastCell = geometry.GetCellCenter(
                new GridCoord(
                    map.Width - 1,
                    map.Height - 1));
            float halfCell = geometry.CellSize * 0.5f;
            focusBounds = new BattleCameraFocusBounds(
                firstCell.x - halfCell + boundsPadding,
                lastCell.x + halfCell - boundsPadding,
                firstCell.z - halfCell + boundsPadding,
                lastCell.z + halfCell - boundsPadding);

            maxDistance =
                BattleCameraMapQuery.CalculateOverviewDistance(
                    map.Width,
                    map.Height,
                    geometry.CellSize,
                    camera.fieldOfView,
                    camera.aspect,
                    maxDistance);
            if (isOrthographic)
            {
                maxOrthographicSize = Mathf.Max(
                    maxOrthographicSize,
                    Mathf.Max(
                        map.Height * geometry.CellSize * 0.5f,
                        map.Width * geometry.CellSize * 0.5f /
                        Mathf.Max(0.5f, camera.aspect)) *
                    1.1f);
                currentOrthographicSize = Mathf.Clamp(
                    initialOrthographicSize,
                    minOrthographicSize,
                    maxOrthographicSize);
                desiredOrthographicSize =
                    currentOrthographicSize;
                camera.orthographicSize =
                    currentOrthographicSize;
            }
            GridCoord initialGrid =
                BattleCameraMapQuery.FindInitialGrid(
                    context,
                    cursor.CurrentGrid);
            currentFocus = gridMapView.GetWorldPosition(
                initialGrid);
            desiredFocus = currentFocus;
            lastCursorFocus = currentFocus;
            hasCursorFocus = true;

            currentDistance = Mathf.Clamp(
                initialDistance,
                minDistance,
                maxDistance);
            desiredDistance = currentDistance;
            lastManualPanTime =
                Time.unscaledTime - manualFollowPause;

            gridCursor.CursorChanged +=
                OnCursorChanged;
            inputRouter.CameraPanRequested +=
                OnCameraPanRequested;
            inputRouter.CameraZoomRequested +=
                OnCameraZoomRequested;
            inputRouter.InputModeChanged +=
                OnInputModeChanged;
            inputRouter.FocusRequested +=
                OnFocusRequested;
            isInitialized = true;
            ApplyCameraTransform();
        }

        public void SetInputEnabled(bool isEnabled)
        {
            inputEnabled = isEnabled;
            if (!isEnabled)
            {
                panInput = Vector2.zero;
                return;
            }

            if (hasCursorFocus &&
                followCursor &&
                Time.unscaledTime >=
                lastManualPanTime + manualFollowPause)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        public void FocusOn(GridCoord grid)
        {
            if (!isInitialized || !map.IsInside(grid))
            {
                return;
            }

            lastCursorFocus =
                gridMapView.GetWorldPosition(grid);
            hasCursorFocus = true;
            if (inputEnabled)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        private void LateUpdate()
        {
            if (!isInitialized)
            {
                return;
            }

            UpdateManualPan();

            if (inputEnabled &&
                followCursor &&
                hasCursorFocus &&
                Time.unscaledTime >=
                lastManualPanTime + manualFollowPause)
            {
                desiredFocus = lastCursorFocus;
            }

            ClampDesiredFocus();
            float deltaTime =
                Time.unscaledDeltaTime;
            currentFocus = Vector3.SmoothDamp(
                currentFocus,
                desiredFocus,
                ref followVelocity,
                followSmoothTime,
                Mathf.Infinity,
                deltaTime);
            currentDistance = Mathf.SmoothDamp(
                currentDistance,
                desiredDistance,
                ref zoomVelocity,
                zoomSmoothTime,
                Mathf.Infinity,
                deltaTime);
            if (isOrthographic)
            {
                currentOrthographicSize = Mathf.SmoothDamp(
                    currentOrthographicSize,
                    desiredOrthographicSize,
                    ref orthographicZoomVelocity,
                    zoomSmoothTime,
                    Mathf.Infinity,
                    deltaTime);
                battleCamera.orthographicSize =
                    currentOrthographicSize;
            }
            ApplyCameraTransform();
        }

        private void UpdateManualPan()
        {
            if (!inputEnabled ||
                panInput.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            Vector3 right = Vector3.ProjectOnPlane(
                fixedRotation * Vector3.right,
                Vector3.up).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(
                fixedRotation * Vector3.forward,
                Vector3.up).normalized;
            desiredFocus +=
                GetPanDelta(right, forward);
            lastManualPanTime = Time.unscaledTime;
        }

        private void OnCursorChanged(GridCoord? grid)
        {
            if (!isInitialized || !grid.HasValue)
            {
                return;
            }

            lastCursorFocus =
                gridMapView.GetWorldPosition(grid.Value);
            hasCursorFocus = true;

            if (inputEnabled &&
                followCursor &&
                Time.unscaledTime >=
                lastManualPanTime + manualFollowPause)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        private void OnCameraPanRequested(
            CameraPanRequest pan)
        {
            panInput = pan.Value.sqrMagnitude > 0.0001f
                ? Vector2.ClampMagnitude(
                    pan.Value,
                    3f)
                : Vector2.zero;
            panIsPointerDelta = pan.IsPointerDelta;
        }

        private void OnCameraZoomRequested(float zoom)
        {
            if (!inputEnabled ||
                Mathf.Abs(zoom) <= 0.01f)
            {
                return;
            }

            if (isOrthographic)
            {
                desiredOrthographicSize = Mathf.Clamp(
                    desiredOrthographicSize -
                    zoom * orthographicZoomStep,
                    minOrthographicSize,
                    maxOrthographicSize);
            }
            else
            {
                desiredDistance = Mathf.Clamp(
                    desiredDistance - zoom * zoomStep,
                    minDistance,
                    maxDistance);
            }
        }

        private void ClampDesiredFocus()
        {
            desiredFocus = focusBounds.Clamp(
                desiredFocus);
        }

        private Vector3 GetPanDelta(
            Vector3 right,
            Vector3 forward)
        {
            if (panIsPointerDelta)
            {
                return
                    (right * panInput.x +
                     forward * panInput.y) *
                    mouseDragSensitivity;
            }

            return
                (right * panInput.x +
                 forward * panInput.y) *
                panSpeed *
                Time.unscaledDeltaTime;
        }

        private void OnInputModeChanged(
            BattleInputMode mode)
        {
            followCursor =
                mode == BattleInputMode.Gamepad;

            if (!followCursor)
            {
                desiredFocus = currentFocus;
                followVelocity = Vector3.zero;
                return;
            }

            if (inputEnabled && hasCursorFocus)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        private void OnFocusRequested()
        {
            if (inputEnabled && hasCursorFocus)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        private void ApplyCameraTransform()
        {
            Vector3 forward =
                fixedRotation * Vector3.forward;
            battleCamera.transform.rotation =
                fixedRotation;
            battleCamera.transform.position =
                currentFocus -
                forward * currentDistance;
        }

        private void OnDestroy()
        {
            if (gridCursor != null)
            {
                gridCursor.CursorChanged -=
                    OnCursorChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.CameraPanRequested -=
                    OnCameraPanRequested;
                inputRouter.CameraZoomRequested -=
                    OnCameraZoomRequested;
                inputRouter.InputModeChanged -=
                    OnInputModeChanged;
                inputRouter.FocusRequested -=
                    OnFocusRequested;
            }
        }
    }
}
