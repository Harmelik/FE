using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FE.Presentation
{
    public sealed class BattleInputRouter :
        MonoBehaviour
    {
        [SerializeField, Range(0.1f, 0.9f)]
        private float navigationDeadzone = 0.5f;
        [SerializeField, Min(0f)]
        private float navigationRepeatDelay = 0.35f;
        [SerializeField, Min(0.02f)]
        private float navigationRepeatInterval = 0.12f;
        [SerializeField, Min(0.5f)]
        private float gamepadStickZoomSpeed = 5f;

        public event Action<Vector2> PointerMoved;
        public event Action<GridDirection>
            NavigationStepRequested;
        public event Action SubmitRequested;
        public event Action CancelRequested;
        public event Action EscapeRequested;
        internal int CancelConsumedFrame { get; private set; } = -1;
        internal void ConsumeCancel() => CancelConsumedFrame = Time.frameCount;
        internal bool MenuOpen { get; set; }
        internal int MulliganSubmittedFrame { get; set; } = -1;
        public event Action EndTurnRequested;
        public event Action HistoryRequested;
        public event Action PreviousTargetRequested;
        public event Action NextTargetRequested;
        public event Action<int> CycleUnitRequested;
        public event Action UnitDetailRequested;
        public event Action<float> ScrollRequested;
        public event Action<CameraPanRequest> CameraPanRequested;
        public event Action<CameraOrbitRequest> CameraOrbitRequested;
        public event Action<float> CameraZoomRequested;
        public event Action CameraResetRequested;
        public event Action CameraOverviewToggled;
        public event Action DangerZoneToggleRequested;
        public event Action<BattleInputMode> InputModeChanged;
        public event Action FocusRequested;

        public bool WorldInputEnabled { get; private set; } = true;
        public BattleInputMode CurrentInputMode { get; private set; } =
            BattleInputMode.MouseKeyboard;

        private Vector2 lastPointerPosition;
        private bool hasPointerPosition;
        private GridNavigationRepeater navigationRepeater;
        private readonly HashSet<string> missingAxes = new();

        private void Awake()
        {
            navigationRepeater = new GridNavigationRepeater(
                navigationRepeatDelay,
                navigationRepeatInterval);
            ValidateAxis("GamepadCursorHorizontal");
            ValidateAxis("GamepadCursorVertical");
            ValidateAxis("CameraHorizontal");
            ValidateAxis("CameraVertical");
        }

        internal BattleDialogueOverlayView Events { get; set; }

        private void Update()
        {
            if (Events != null && Events.BlocksInput)
            {
                UpdateModalInput();
                return;
            }
            if (MenuOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton7))
                    EscapeRequested?.Invoke();
                else if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.JoystickButton1))
                    CancelRequested?.Invoke();
                return;
            }
            UpdateInputMode();
            if (WorldInputEnabled)
            {
                UpdatePointer();
            }

            UpdateNavigation();
            UpdateCameraInput();
            UpdateButtons();
        }

        private void UpdateModalInput()
        {
            if (!Events.AcceptsNavigation)
            {
                navigationRepeater.Reset();
                return;
            }

            var axes = new Vector2(ReadAxisKey(KeyCode.LeftArrow, KeyCode.RightArrow),
                ReadAxisKey(KeyCode.DownArrow, KeyCode.UpArrow));
            if (axes == Vector2.zero)
                axes = new Vector2(ReadAxisRawSafe("GamepadCursorHorizontal"), ReadAxisRawSafe("GamepadCursorVertical"));

            if (Input.GetButtonDown("Cancel") || Input.GetMouseButtonDown(1) ||
                Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton1))
                Events.CancelFocused();
            else if (Input.GetButtonDown("Submit") || Input.GetKeyDown(KeyCode.Space) ||
                Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(KeyCode.JoystickButton0))
                Events.SubmitFocused();
            else if (navigationRepeater.TryUpdate(ResolveDirection(axes), Time.unscaledTime, out var step))
                Events.MoveFocus(step == GridDirection.Up || step == GridDirection.Left ? -1 : 1);
        }

        public void SetWorldInputEnabled(bool isEnabled)
        {
            if (WorldInputEnabled == isEnabled)
            {
                return;
            }

            WorldInputEnabled = isEnabled;
            navigationRepeater?.Reset();

            if (isEnabled)
            {
                EmitPointerPosition(
                    Input.mousePosition,
                    force: true);
            }
        }

        private void UpdatePointer()
        {
            Vector2 pointer = Input.mousePosition;
            if (!hasPointerPosition ||
                (pointer - lastPointerPosition).sqrMagnitude >
                0.01f ||
                Input.GetMouseButtonDown(0))
            {
                EmitPointerPosition(pointer, force: true);
            }
        }

        private void EmitPointerPosition(
            Vector2 pointer,
            bool force)
        {
            if (!force &&
                hasPointerPosition &&
                (pointer - lastPointerPosition).sqrMagnitude <=
                0.01f)
            {
                return;
            }

            lastPointerPosition = pointer;
            hasPointerPosition = true;
            PointerMoved?.Invoke(pointer);
        }

        private void UpdateNavigation()
        {
            Vector2 input =
                CurrentInputMode == BattleInputMode.Gamepad
                    ? new Vector2(
                        ReadAxisRawSafe(
                            "GamepadCursorHorizontal"),
                        ReadAxisRawSafe(
                            "GamepadCursorVertical"))
                    : new Vector2(
                        ReadAxisKey(
                            KeyCode.LeftArrow,
                            KeyCode.RightArrow),
                        ReadAxisKey(
                            KeyCode.DownArrow,
                            KeyCode.UpArrow));
            GridDirection? direction =
                ResolveDirection(input);

            if (navigationRepeater == null ||
                !navigationRepeater.TryUpdate(
                    direction,
                    Time.unscaledTime,
                    out GridDirection step))
            {
                return;
            }

            NavigationStepRequested?.Invoke(
                step);
        }

        private GridDirection? ResolveDirection(
            Vector2 input)
        {
            float horizontal = Mathf.Abs(input.x);
            float vertical = Mathf.Abs(input.y);
            if (Mathf.Max(horizontal, vertical) <
                navigationDeadzone)
            {
                return null;
            }

            if (horizontal > vertical)
            {
                return input.x > 0f
                    ? GridDirection.Right
                    : GridDirection.Left;
            }

            return input.y > 0f
                ? GridDirection.Up
                : GridDirection.Down;
        }

        private void UpdateButtons()
        {
            bool pointerOverUi =
                EventSystem.current != null &&
                EventSystem.current.IsPointerOverGameObject();

            if (Input.GetKeyDown(KeyCode.Space) ||
                Input.GetKeyDown(KeyCode.Return) ||
                Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetKeyDown(KeyCode.JoystickButton0) ||
                (Input.GetMouseButtonDown(0) &&
                 !pointerOverUi))
            {
                SubmitRequested?.Invoke();
                if (Events != null && Events.BlocksInput) return;
            }

            if (Input.GetMouseButtonDown(1) ||
                Input.GetKeyDown(KeyCode.JoystickButton1))
            {
                CancelRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton7))
            {
                if (CancelConsumedFrame == Time.frameCount) return;
                EscapeRequested?.Invoke();
                if (MenuOpen) return;
            }

            if (Input.GetKeyDown(KeyCode.F))
            {
                FocusRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.C) ||
                Input.GetKeyDown(KeyCode.JoystickButton9))
            {
                CameraResetRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.Tab) ||
                Input.GetKeyDown(KeyCode.JoystickButton8))
            {
                CameraOverviewToggled?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.X) ||
                Input.GetKeyDown(KeyCode.JoystickButton2))
            {
                DangerZoneToggleRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.T))
            {
                EndTurnRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.R) ||
                Input.GetKeyDown(KeyCode.JoystickButton6))
            {
                HistoryRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.Q) ||
                Input.GetKeyDown(KeyCode.JoystickButton4))
            {
                PreviousTargetRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.E) ||
                Input.GetKeyDown(KeyCode.JoystickButton5))
            {
                NextTargetRequested?.Invoke();
            }

            if (Input.GetKeyDown(KeyCode.LeftBracket))
            {
                CycleUnitRequested?.Invoke(-1);
            }

            if (Input.GetKeyDown(KeyCode.RightBracket))
            {
                CycleUnitRequested?.Invoke(1);
            }

            if (Input.GetKeyDown(KeyCode.I) ||
                Input.GetKeyDown(KeyCode.JoystickButton3))
            {
                UnitDetailRequested?.Invoke();
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                ScrollRequested?.Invoke(scroll);
                if (!pointerOverUi)
                {
                    CameraZoomRequested?.Invoke(scroll);
                }
            }
        }

        private void UpdateCameraInput()
        {
            if (CurrentInputMode == BattleInputMode.MouseKeyboard)
            {
                if (Input.GetMouseButton(2))
                {
                    var delta = new Vector2(
                        Input.GetAxisRaw("Mouse X"),
                        Input.GetAxisRaw("Mouse Y"));
                    bool shiftHeld =
                        Input.GetKey(KeyCode.LeftShift) ||
                        Input.GetKey(KeyCode.RightShift);
                    if (shiftHeld)
                    {
                        CameraOrbitRequested?.Invoke(default);
                        CameraPanRequested?.Invoke(new CameraPanRequest(delta, true));
                    }
                    else
                    {
                        CameraPanRequested?.Invoke(default);
                        CameraOrbitRequested?.Invoke(new CameraOrbitRequest(delta, true));
                    }

                    return;
                }

                CameraOrbitRequested?.Invoke(default);
                Vector2 pan = new Vector2(
                    ReadAxisKey(KeyCode.A, KeyCode.D),
                    ReadAxisKey(KeyCode.S, KeyCode.W));
                CameraPanRequested?.Invoke(new CameraPanRequest(pan, false));
                return;
            }

            // Gamepad mode: Right stick rotates yaw (X) & zooms (Y); left stick navigates tiles.
            CameraPanRequested?.Invoke(default);
            float rightX = ReadAxisRawSafe("CameraHorizontal");
            float rightY = ReadAxisRawSafe("CameraVertical");
            float orbitX = Mathf.Abs(rightX) >= 0.18f ? rightX : 0f;
            CameraOrbitRequested?.Invoke(
                new CameraOrbitRequest(new Vector2(orbitX, 0f), false));

            if (Mathf.Abs(rightY) >= 0.18f)
            {
                CameraZoomRequested?.Invoke(
                    rightY * gamepadStickZoomSpeed * Time.unscaledDeltaTime);
            }
        }

        private void UpdateInputMode()
        {
            if (HasGamepadActivity())
            {
                SetInputMode(BattleInputMode.Gamepad);
            }
            else if (HasMouseKeyboardActivity())
            {
                SetInputMode(
                    BattleInputMode.MouseKeyboard);
            }
        }

        private void SetInputMode(BattleInputMode mode)
        {
            if (CurrentInputMode == mode)
            {
                return;
            }

            CurrentInputMode = mode;
            InputModeChanged?.Invoke(mode);
        }

        private bool HasGamepadActivity()
        {
            float leftStick = Mathf.Max(
                Mathf.Abs(ReadAxisRawSafe(
                    "GamepadCursorHorizontal")),
                Mathf.Abs(ReadAxisRawSafe(
                    "GamepadCursorVertical")));
            float rightStick = Mathf.Max(
                Mathf.Abs(ReadAxisRawSafe(
                    "CameraHorizontal")),
                Mathf.Abs(ReadAxisRawSafe(
                    "CameraVertical")));
            if (Mathf.Max(leftStick, rightStick) > 0.25f)
            {
                return true;
            }

            for (int button = 0; button <= 9; button++)
            {
                KeyCode keyCode =
                    (KeyCode)((int)KeyCode.JoystickButton0 +
                              button);
                if (Input.GetKeyDown(keyCode))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasMouseKeyboardActivity()
        {
            if (Mathf.Abs(Input.GetAxisRaw("Mouse X")) >
                    0.01f ||
                Mathf.Abs(Input.GetAxisRaw("Mouse Y")) >
                    0.01f)
            {
                return true;
            }

            if (Input.GetMouseButton(0) ||
                Input.GetMouseButton(1) ||
                Input.GetMouseButton(2))
            {
                return true;
            }

            return Input.GetKey(KeyCode.W) ||
                   Input.GetKey(KeyCode.A) ||
                   Input.GetKey(KeyCode.S) ||
                   Input.GetKey(KeyCode.D) ||
                   Input.GetKey(KeyCode.LeftArrow) ||
                   Input.GetKey(KeyCode.RightArrow) ||
                   Input.GetKey(KeyCode.UpArrow) ||
                   Input.GetKey(KeyCode.DownArrow) ||
                   Input.GetKey(KeyCode.F) ||
                   Input.GetKey(KeyCode.C) ||
                   Input.GetKey(KeyCode.Tab) ||
                   Input.GetKey(KeyCode.Q) ||
                   Input.GetKey(KeyCode.E) ||
                   Input.GetKey(KeyCode.R) ||
                   Input.GetKey(KeyCode.T) ||
                   Input.GetKey(KeyCode.X) ||
                   Input.GetKey(KeyCode.I) ||
                   Input.GetKey(KeyCode.LeftBracket) ||
                   Input.GetKey(KeyCode.RightBracket) ||
                   Input.GetKey(KeyCode.Space) ||
                   Input.GetKey(KeyCode.Escape);
        }

        private static float ReadAxisKey(
            KeyCode negative,
            KeyCode positive)
        {
            float value = 0f;
            if (Input.GetKey(negative))
            {
                value -= 1f;
            }

            if (Input.GetKey(positive))
            {
                value += 1f;
            }

            return value;
        }

        private void ValidateAxis(string axisName)
        {
            ReadAxisRawSafe(axisName);
        }

        private float ReadAxisRawSafe(string axisName)
        {
            if (missingAxes.Contains(axisName))
            {
                return 0f;
            }

            try
            {
                return Input.GetAxisRaw(axisName);
            }
            catch (ArgumentException)
            {
                missingAxes.Add(axisName);
                Debug.LogWarning(
                    $"Input axis '{axisName}' is not loaded. " +
                    "Restart Unity after changing Input Manager " +
                    "settings. Gamepad stick input is disabled " +
                    "for this session.",
                    this);
                return 0f;
            }
        }
    }
}
