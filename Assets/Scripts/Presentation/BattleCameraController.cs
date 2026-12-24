using FE.Battle;
using FE.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FE.Presentation
{
    public sealed class BattleCameraController :
        MonoBehaviour
    {
        [SerializeField] private Camera battleCamera;
        [SerializeField, Min(0.01f)]
        private float followSmoothTime = 0.22f;
        [SerializeField, Min(0.01f)]
        private float panSpeed = 9f;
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

        [Header("Orbit & Zoom-Linked Pitch")]
        [SerializeField, Min(0.01f)]
        private float orbitSmoothTime = 0.12f;
        [SerializeField, Min(0.1f)]
        private float mouseOrbitYawSensitivity = 3.2f;
        [SerializeField, Min(0.1f)]
        private float mouseOrbitPitchSensitivity = 2.0f;
        [SerializeField, Min(10f)]
        private float gamepadOrbitYawSpeed = 110f;
        [SerializeField, Range(15f, 80f)]
        private float minZoomPitch = 36f;
        [SerializeField, Range(20f, 85f)]
        private float maxZoomPitch = 68f;
        [SerializeField]
        private float minPitchOffset = -12f;
        [SerializeField]
        private float maxPitchOffset = 14f;
        [SerializeField, Range(30f, 88f)]
        private float overviewPitch = 72f;

        [Header("Smart Edge Panning (Mouse)")]
        [SerializeField]
        private bool enableEdgePanning = true;
        [SerializeField, Min(4f)]
        private float edgePanMarginPx = 28f;
        [SerializeField, Min(0f)]
        private float edgePanGraceDelay = 0.08f;
        [SerializeField, Min(0.1f)]
        private float edgePanSpeedMultiplier = 0.9f;

        [Header("Gamepad Safe-Zone Follow")]
        [SerializeField, Range(0.05f, 0.45f)]
        private float gamepadSafeZoneMin = 0.24f;
        [SerializeField, Range(0.55f, 0.95f)]
        private float gamepadSafeZoneMax = 0.76f;

        private BattleMap map;
        private GridMapView gridMapView;
        private GridCursorController gridCursor;
        private BattleInputRouter inputRouter;

        private float defaultFocusY;
        private float defaultYaw;
        private float defaultPitch;
        private float defaultDistance;
        private float defaultOrthographicSize;
        private float pitchCalibrationBias;

        private Vector3 currentFocus;
        private Vector3 desiredFocus;
        private Vector3 lastCursorFocus;
        private Vector3 followVelocity;
        private float currentDistance;
        private float desiredDistance;
        private float zoomVelocity;
        private float currentOrthographicSize;
        private float desiredOrthographicSize;
        private float orthographicZoomVelocity;
        private float currentYaw;
        private float desiredYaw;
        private float yawVelocity;
        private float currentPitch;
        private float desiredPitch;
        private float desiredPitchOffset;
        private float pitchVelocity;

        private Vector2 panInput;
        private bool panIsPointerDelta;
        private Vector2 orbitInput;
        private bool orbitIsPointerDelta;
        private float lastManualPanTime;
        private float edgePanEnterTime = -1f;
        private bool wasEdgeHovering;
        private bool hasCursorFocus;
        private bool isInitialized;
        private bool inputEnabled = true;
        private bool followCursor;
        private bool isOrthographic;
        private BattleCameraFocusBounds focusBounds;
        private Vector3 mapCenterWorld;

        private bool isInCombatFocus;
        private float preCombatDistance;
        private float preCombatOrthoSize;
        private float shakeTimeRemaining;
        private float shakeTotalDuration;
        private float shakeIntensity;
        private Vector3 shakeOffset;
        private Transform trackedTarget;

        private bool isOverviewActive;
        private Vector3 savedFocusBeforeOverview;
        private float savedDistanceBeforeOverview;
        private float savedOrthoBeforeOverview;
        private float savedPitchOffsetBeforeOverview;

        public float CurrentYaw => currentYaw;
        public float DesiredYaw => desiredYaw;
        public float CurrentPitch => currentPitch;
        public float DesiredPitch => desiredPitch;
        public float CurrentDistance => currentDistance;
        public float DesiredDistance => desiredDistance;
        public Vector3 CurrentFocus => currentFocus;
        public Vector3 DesiredFocus => desiredFocus;
        public bool IsOverviewActive => isOverviewActive;

        public bool IsEdgePanEnabled
        {
            get => enableEdgePanning;
            set => enableEdgePanning = value;
        }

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

            UnsubscribeEvents();

            battleCamera = camera;
            isOrthographic = camera.orthographic;
            map = context.Map;
            gridMapView = mapView;
            gridCursor = cursor;
            inputRouter = router;
            followCursor = router.CurrentInputMode == BattleInputMode.Gamepad;
            trackedTarget = null;
            isOverviewActive = false;

            Vector3 euler = camera.transform.rotation.eulerAngles;
            defaultYaw = euler.y;
            float rawPitch = euler.x > 180f ? euler.x - 360f : euler.x;
            defaultPitch = Mathf.Clamp(rawPitch, 18f, 82f);

            Vector3 firstCell = geometry.GetCellCenter(new GridCoord(0, 0));
            Vector3 lastCell = geometry.GetCellCenter(
                new GridCoord(map.Width - 1, map.Height - 1));
            float halfCell = geometry.CellSize * 0.5f;
            focusBounds = new BattleCameraFocusBounds(
                firstCell.x - halfCell + boundsPadding,
                lastCell.x + halfCell - boundsPadding,
                firstCell.z - halfCell + boundsPadding,
                lastCell.z + halfCell - boundsPadding);
            mapCenterWorld = (firstCell + lastCell) * 0.5f;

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
                desiredOrthographicSize = currentOrthographicSize;
                defaultOrthographicSize = currentOrthographicSize;
                camera.orthographicSize = currentOrthographicSize;
            }

            GridCoord initialGrid =
                BattleCameraMapQuery.FindInitialGrid(
                    context,
                    cursor.CurrentGrid);
            currentFocus = gridMapView.GetWorldPosition(initialGrid);
            defaultFocusY = currentFocus.y;
            desiredFocus = currentFocus;
            lastCursorFocus = currentFocus;
            hasCursorFocus = true;

            currentDistance = Mathf.Clamp(
                initialDistance,
                minDistance,
                maxDistance);
            desiredDistance = currentDistance;
            defaultDistance = currentDistance;

            float uncalibratedInitialPitch =
                BattleCameraMapQuery.CalculateZoomLinkedPitch(
                    currentDistance,
                    minDistance,
                    maxDistance,
                    minZoomPitch,
                    maxZoomPitch);
            pitchCalibrationBias = defaultPitch - uncalibratedInitialPitch;

            currentYaw = defaultYaw;
            desiredYaw = defaultYaw;
            currentPitch = defaultPitch;
            desiredPitch = defaultPitch;
            desiredPitchOffset = 0f;

            lastManualPanTime = Time.unscaledTime - manualFollowPause;
            SubscribeEvents();
            isInitialized = true;
            ForceExitCombatFocus();
            ApplyCameraTransform();
        }

        public void SetInputEnabled(bool isEnabled)
        {
            inputEnabled = isEnabled;
            if (!isEnabled)
            {
                panInput = Vector2.zero;
                orbitInput = Vector2.zero;
                wasEdgeHovering = false;
                return;
            }

            if (trackedTarget == null &&
                hasCursorFocus &&
                followCursor &&
                !isOverviewActive &&
                Time.unscaledTime >= lastManualPanTime + manualFollowPause)
            {
                UpdateGamepadSafeZoneFocus();
            }
        }

        public void FocusOn(GridCoord grid)
        {
            FocusOn(grid, force: false);
        }

        public void FocusOn(GridCoord grid, bool force)
        {
            if (!isInitialized || !map.IsInside(grid))
            {
                return;
            }

            lastCursorFocus = gridMapView.GetWorldPosition(grid);
            hasCursorFocus = true;
            if (force || inputEnabled)
            {
                trackedTarget = null;
                desiredFocus = lastCursorFocus;
            }
        }

        public void EnsureGridVisible(GridCoord grid)
        {
            if (!isInitialized || battleCamera == null || !map.IsInside(grid))
            {
                return;
            }

            Vector3 worldPos = gridMapView.GetWorldPosition(grid);
            Vector3 vp = battleCamera.WorldToViewportPoint(worldPos);
            if (vp.z <= 0f ||
                vp.x < 0.18f || vp.x > 0.82f ||
                vp.y < 0.22f || vp.y > 0.82f)
            {
                desiredFocus = Vector3.Lerp(desiredFocus, worldPos, 0.72f);
            }
        }

        public void FollowTarget(Transform target)
        {
            if (!isInitialized || target == null)
            {
                return;
            }

            trackedTarget = target;
            Vector3 targetPos = target.position;
            desiredFocus = new Vector3(targetPos.x, defaultFocusY, targetPos.z);
        }

        public bool IsWorldPointComfortablyVisible(
            Vector3 worldPos,
            float margin = 0.20f)
        {
            if (battleCamera == null)
            {
                return true;
            }

            Vector3 vp = battleCamera.WorldToViewportPoint(worldPos);
            return vp.z > 0f &&
                   vp.x >= margin &&
                   vp.x <= 1f - margin &&
                   vp.y >= margin &&
                   vp.y <= 1f - margin;
        }

        public void FocusBetween(Vector3 worldA, Vector3 worldB)
        {
            if (!isInitialized)
            {
                return;
            }

            trackedTarget = null;
            Vector3 midpoint = (worldA + worldB) * 0.5f;
            desiredFocus = new Vector3(midpoint.x, defaultFocusY, midpoint.z);
        }

        public void ClearTrackedTarget()
        {
            trackedTarget = null;
        }

        public void EnterCombatFocus(Vector3 worldA, Vector3 worldB, float zoomRatio = 0.78f)
        {
            if (!isInitialized)
            {
                return;
            }

            if (!isInCombatFocus)
            {
                preCombatDistance = desiredDistance;
                preCombatOrthoSize = desiredOrthographicSize;
                isInCombatFocus = true;
            }

            trackedTarget = null;
            Vector3 midpoint = (worldA + worldB) * 0.5f;
            desiredFocus = new Vector3(midpoint.x, defaultFocusY, midpoint.z);
            float clampedRatio = Mathf.Clamp(zoomRatio, 0.55f, 1f);
            if (isOrthographic)
            {
                desiredOrthographicSize = Mathf.Max(minOrthographicSize, preCombatOrthoSize * clampedRatio);
            }
            else
            {
                desiredDistance = Mathf.Max(minDistance, preCombatDistance * clampedRatio);
            }
        }

        public void ExitCombatFocus()
        {
            if (!isInCombatFocus)
            {
                return;
            }

            isInCombatFocus = false;
            if (isOrthographic)
            {
                desiredOrthographicSize = Mathf.Clamp(preCombatOrthoSize, minOrthographicSize, maxOrthographicSize);
            }
            else
            {
                desiredDistance = Mathf.Clamp(preCombatDistance, minDistance, maxDistance);
            }
        }

        public void ForceExitCombatFocus()
        {
            if (isInCombatFocus)
            {
                isInCombatFocus = false;
                if (isOrthographic)
                {
                    desiredOrthographicSize = Mathf.Clamp(preCombatOrthoSize, minOrthographicSize, maxOrthographicSize);
                }
                else
                {
                    desiredDistance = Mathf.Clamp(preCombatDistance, minDistance, maxDistance);
                }
            }

            shakeTimeRemaining = 0f;
            shakeTotalDuration = 0f;
            shakeIntensity = 0f;
            shakeOffset = Vector3.zero;
        }

        public void PlayCameraShake(float intensity, float duration)
        {
            if (intensity <= 0.001f || duration <= 0.001f)
            {
                return;
            }

            if (intensity >= shakeIntensity || shakeTimeRemaining <= 0f)
            {
                shakeIntensity = intensity;
                shakeTotalDuration = duration;
                shakeTimeRemaining = duration;
            }
        }

        public void StepRotateYaw(float deltaDegrees)
        {
            if (!isInitialized || !inputEnabled)
            {
                return;
            }

            if (Mathf.Abs(Mathf.Abs(deltaDegrees) - 90f) < 0.01f)
            {
                desiredYaw = Mathf.Round((desiredYaw + deltaDegrees) / 90f) * 90f;
            }
            else
            {
                desiredYaw += deltaDegrees;
            }
        }

        public void ToggleOverview()
        {
            if (!isInitialized || !inputEnabled)
            {
                return;
            }

            if (!isOverviewActive)
            {
                savedFocusBeforeOverview = desiredFocus;
                savedDistanceBeforeOverview = desiredDistance;
                savedOrthoBeforeOverview = desiredOrthographicSize;
                savedPitchOffsetBeforeOverview = desiredPitchOffset;

                isOverviewActive = true;
                trackedTarget = null;
                desiredFocus = new Vector3(mapCenterWorld.x, defaultFocusY, mapCenterWorld.z);
                desiredDistance = maxDistance;
                if (isOrthographic)
                {
                    desiredOrthographicSize = maxOrthographicSize;
                }
            }
            else
            {
                isOverviewActive = false;
                desiredFocus = savedFocusBeforeOverview;
                desiredDistance = Mathf.Clamp(savedDistanceBeforeOverview, minDistance, maxDistance);
                desiredPitchOffset = Mathf.Clamp(
                    savedPitchOffsetBeforeOverview,
                    minPitchOffset,
                    maxPitchOffset);
                if (isOrthographic)
                {
                    desiredOrthographicSize = Mathf.Clamp(
                        savedOrthoBeforeOverview,
                        minOrthographicSize,
                        maxOrthographicSize);
                }
            }
        }

        public void ResetView()
        {
            if (!isInitialized)
            {
                return;
            }

            isOverviewActive = false;
            trackedTarget = null;
            desiredYaw = defaultYaw;
            desiredPitchOffset = 0f;
            desiredDistance = defaultDistance;
            if (isOrthographic)
            {
                desiredOrthographicSize = defaultOrthographicSize;
            }

            if (hasCursorFocus)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        public void SimulateStepForTest(float deltaTime)
        {
            if (!isInitialized)
            {
                return;
            }

            StepCamera(Mathf.Max(0.0001f, deltaTime), allowEdgePanning: false);
        }

        private void LateUpdate()
        {
            if (!isInitialized)
            {
                return;
            }

            StepCamera(Time.unscaledDeltaTime, allowEdgePanning: true);
        }

        private void StepCamera(float deltaTime, bool allowEdgePanning)
        {
            if (trackedTarget != null)
            {
                Vector3 pos = trackedTarget.position;
                desiredFocus = new Vector3(pos.x, defaultFocusY, pos.z);
            }
            else
            {
                UpdateManualOrbit(deltaTime);
                UpdateManualPan(deltaTime, allowEdgePanning);

                if (inputEnabled &&
                    followCursor &&
                    hasCursorFocus &&
                    !isOverviewActive &&
                    Time.unscaledTime >= lastManualPanTime + manualFollowPause)
                {
                    UpdateGamepadSafeZoneFocus();
                }
            }

            ClampDesiredFocus();

            desiredPitch = isOverviewActive
                ? overviewPitch
                : BattleCameraMapQuery.CalculateZoomLinkedPitch(
                    desiredDistance,
                    minDistance,
                    maxDistance,
                    minZoomPitch + pitchCalibrationBias,
                    maxZoomPitch + pitchCalibrationBias,
                    desiredPitchOffset);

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
            currentYaw = Mathf.SmoothDampAngle(
                currentYaw,
                desiredYaw,
                ref yawVelocity,
                orbitSmoothTime,
                Mathf.Infinity,
                deltaTime);
            currentPitch = Mathf.SmoothDamp(
                currentPitch,
                desiredPitch,
                ref pitchVelocity,
                orbitSmoothTime,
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
                battleCamera.orthographicSize = currentOrthographicSize;
            }

            if (shakeTimeRemaining > 0f)
            {
                shakeTimeRemaining = Mathf.Max(0f, shakeTimeRemaining - deltaTime);
                float falloff = shakeTotalDuration > 0.001f
                    ? shakeTimeRemaining / shakeTotalDuration
                    : 0f;
                float mag = shakeIntensity * falloff;
                Vector2 rnd = UnityEngine.Random.insideUnitCircle * mag;
                Vector3 right = battleCamera != null ? battleCamera.transform.right : Vector3.right;
                Vector3 up = battleCamera != null ? battleCamera.transform.up : Vector3.up;
                shakeOffset = right * rnd.x + up * rnd.y;
                if (shakeTimeRemaining <= 0f)
                {
                    shakeIntensity = 0f;
                    shakeOffset = Vector3.zero;
                }
            }
            else
            {
                shakeOffset = Vector3.zero;
            }

            ApplyCameraTransform();
        }

        private void UpdateManualOrbit(float deltaTime)
        {
            if (!inputEnabled || orbitInput.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            if (orbitIsPointerDelta)
            {
                desiredYaw += orbitInput.x * mouseOrbitYawSensitivity;
                desiredPitchOffset = Mathf.Clamp(
                    desiredPitchOffset - orbitInput.y * mouseOrbitPitchSensitivity,
                    minPitchOffset,
                    maxPitchOffset);
            }
            else
            {
                desiredYaw += orbitInput.x * gamepadOrbitYawSpeed * deltaTime;
            }
        }

        private void UpdateManualPan(float deltaTime, bool allowEdgePanning)
        {
            if (!inputEnabled)
            {
                wasEdgeHovering = false;
                return;
            }

            Vector2 activePan = panInput;
            bool isPointerDelta = panIsPointerDelta;

            if (activePan.sqrMagnitude <= 0.0001f &&
                allowEdgePanning &&
                enableEdgePanning &&
                inputRouter != null &&
                inputRouter.CurrentInputMode == BattleInputMode.MouseKeyboard)
            {
                Vector2 edgeVector = EvaluateSmartEdgePan();
                if (edgeVector.sqrMagnitude > 0.0001f)
                {
                    activePan = edgeVector * edgePanSpeedMultiplier;
                    isPointerDelta = false;
                }
            }
            else
            {
                wasEdgeHovering = false;
            }

            if (activePan.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            Quaternion yawRotation = Quaternion.Euler(0f, currentYaw, 0f);
            Vector3 right = yawRotation * Vector3.right;
            Vector3 forward = yawRotation * Vector3.forward;

            if (isPointerDelta)
            {
                desiredFocus -= (right * activePan.x + forward * activePan.y) * mouseDragSensitivity;
            }
            else
            {
                desiredFocus += (right * activePan.x + forward * activePan.y) * (panSpeed * deltaTime);
            }

            lastManualPanTime = Time.unscaledTime;
        }

        private Vector2 EvaluateSmartEdgePan()
        {
            if (!Application.isFocused ||
                Input.GetMouseButton(0) ||
                Input.GetMouseButton(1) ||
                Input.GetMouseButton(2))
            {
                wasEdgeHovering = false;
                return Vector2.zero;
            }

            if (EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject())
            {
                wasEdgeHovering = false;
                return Vector2.zero;
            }

            Vector2 edge = BattleCameraMapQuery.CalculateEdgePanVector(
                Input.mousePosition,
                Screen.width,
                Screen.height,
                edgePanMarginPx,
                excludeBottomCardBand: true);
            if (edge.sqrMagnitude <= 0.0001f)
            {
                wasEdgeHovering = false;
                return Vector2.zero;
            }

            if (!wasEdgeHovering)
            {
                wasEdgeHovering = true;
                edgePanEnterTime = Time.unscaledTime;
                return Vector2.zero;
            }

            if (Time.unscaledTime - edgePanEnterTime < edgePanGraceDelay)
            {
                return Vector2.zero;
            }

            return edge;
        }

        private void UpdateGamepadSafeZoneFocus()
        {
            if (battleCamera == null)
            {
                desiredFocus = lastCursorFocus;
                return;
            }

            Vector3 vp = battleCamera.WorldToViewportPoint(lastCursorFocus);
            if (vp.z <= 0f ||
                vp.x < gamepadSafeZoneMin || vp.x > gamepadSafeZoneMax ||
                vp.y < gamepadSafeZoneMin || vp.y > gamepadSafeZoneMax)
            {
                desiredFocus = lastCursorFocus;
            }
        }

        private void OnCursorChanged(GridCoord? grid)
        {
            if (!isInitialized || !grid.HasValue)
            {
                return;
            }

            lastCursorFocus = gridMapView.GetWorldPosition(grid.Value);
            hasCursorFocus = true;

            if (trackedTarget == null &&
                inputEnabled &&
                followCursor &&
                !isOverviewActive &&
                Time.unscaledTime >= lastManualPanTime + manualFollowPause)
            {
                UpdateGamepadSafeZoneFocus();
            }
        }

        private void OnCameraPanRequested(CameraPanRequest pan)
        {
            panInput = pan.Value.sqrMagnitude > 0.0001f
                ? Vector2.ClampMagnitude(pan.Value, 3f)
                : Vector2.zero;
            panIsPointerDelta = pan.IsPointerDelta;
        }

        private void OnCameraOrbitRequested(CameraOrbitRequest orbit)
        {
            orbitInput = orbit.Value.sqrMagnitude > 0.0001f
                ? Vector2.ClampMagnitude(orbit.Value, 6f)
                : Vector2.zero;
            orbitIsPointerDelta = orbit.IsPointerDelta;
        }

        private void OnCameraZoomRequested(float zoom)
        {
            if (!inputEnabled || Mathf.Abs(zoom) <= 0.0001f)
            {
                return;
            }

            if (isOverviewActive && zoom > 0f)
            {
                isOverviewActive = false;
            }

            if (isOrthographic)
            {
                desiredOrthographicSize = Mathf.Clamp(
                    desiredOrthographicSize - zoom * orthographicZoomStep,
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

        private void OnCameraResetRequested()
        {
            if (inputEnabled)
            {
                ResetView();
            }
        }

        private void OnCameraOverviewToggled()
        {
            ToggleOverview();
        }

        private void ClampDesiredFocus()
        {
            desiredFocus = focusBounds.Clamp(desiredFocus);
        }

        private void OnInputModeChanged(BattleInputMode mode)
        {
            followCursor = mode == BattleInputMode.Gamepad;
            wasEdgeHovering = false;

            if (!followCursor)
            {
                desiredFocus = currentFocus;
                followVelocity = Vector3.zero;
                return;
            }

            if (inputEnabled && hasCursorFocus && trackedTarget == null && !isOverviewActive)
            {
                UpdateGamepadSafeZoneFocus();
            }
        }

        private void OnFocusRequested()
        {
            if (inputEnabled && hasCursorFocus)
            {
                trackedTarget = null;
                isOverviewActive = false;
                desiredFocus = lastCursorFocus;
            }
        }

        private void ApplyCameraTransform()
        {
            if (battleCamera == null)
            {
                return;
            }

            Quaternion orbitRotation = Quaternion.Euler(currentPitch, currentYaw, 0f);
            Vector3 forward = orbitRotation * Vector3.forward;
            battleCamera.transform.rotation = orbitRotation;
            battleCamera.transform.position = currentFocus - forward * currentDistance + shakeOffset;
        }

        private void SubscribeEvents()
        {
            if (gridCursor != null)
            {
                gridCursor.CursorChanged += OnCursorChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.CameraPanRequested += OnCameraPanRequested;
                inputRouter.CameraOrbitRequested += OnCameraOrbitRequested;
                inputRouter.CameraZoomRequested += OnCameraZoomRequested;
                inputRouter.CameraResetRequested += OnCameraResetRequested;
                inputRouter.CameraOverviewToggled += OnCameraOverviewToggled;
                inputRouter.InputModeChanged += OnInputModeChanged;
                inputRouter.FocusRequested += OnFocusRequested;
            }
        }

        private void UnsubscribeEvents()
        {
            if (gridCursor != null)
            {
                gridCursor.CursorChanged -= OnCursorChanged;
            }

            if (inputRouter != null)
            {
                inputRouter.CameraPanRequested -= OnCameraPanRequested;
                inputRouter.CameraOrbitRequested -= OnCameraOrbitRequested;
                inputRouter.CameraZoomRequested -= OnCameraZoomRequested;
                inputRouter.CameraResetRequested -= OnCameraResetRequested;
                inputRouter.CameraOverviewToggled -= OnCameraOverviewToggled;
                inputRouter.InputModeChanged -= OnInputModeChanged;
                inputRouter.FocusRequested -= OnFocusRequested;
            }
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }
    }
}
