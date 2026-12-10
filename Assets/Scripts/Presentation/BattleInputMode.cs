using UnityEngine;

namespace FE.Presentation
{
    public enum BattleInputMode
    {
        MouseKeyboard,
        Gamepad
    }

    public readonly struct CameraPanRequest
    {
        public Vector2 Value { get; }
        public bool IsPointerDelta { get; }

        public CameraPanRequest(
            Vector2 value,
            bool isPointerDelta)
        {
            Value = value;
            IsPointerDelta = isPointerDelta;
        }
    }

    public readonly struct CameraOrbitRequest
    {
        public Vector2 Value { get; }
        public bool IsPointerDelta { get; }

        public CameraOrbitRequest(
            Vector2 value,
            bool isPointerDelta)
        {
            Value = value;
            IsPointerDelta = isPointerDelta;
        }
    }
}
