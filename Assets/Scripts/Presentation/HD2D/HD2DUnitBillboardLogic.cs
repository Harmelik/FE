using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Pure helper resolving 2-direction (Front / Back) + horizontal flip orientation
    /// for cylindrical Y-axis HD-2D billboards relative to the active camera forward vector.
    /// </summary>
    public static class HD2DUnitBillboardLogic
    {
        public static void ResolveSpriteOrientation(
            Vector3 unitFacingWorld,
            Vector3 cameraForwardWorld,
            bool previousFlipX,
            out bool useBackView,
            out bool flipX)
        {
            Vector3 flatFacing = new Vector3(unitFacingWorld.x, 0f, unitFacingWorld.z);
            Vector3 flatCamForward = new Vector3(cameraForwardWorld.x, 0f, cameraForwardWorld.z);

            if (flatFacing.sqrMagnitude <= 0.0001f || flatCamForward.sqrMagnitude <= 0.0001f)
            {
                useBackView = false;
                flipX = previousFlipX;
                return;
            }

            flatFacing.Normalize();
            flatCamForward.Normalize();

            float dotForward = Vector3.Dot(flatFacing, flatCamForward);
            useBackView = dotForward > 0.05f;

            // Unity left-handed cross: Up x Forward = Right.
            Vector3 camRight = Vector3.Cross(Vector3.up, flatCamForward).normalized;
            float dotRight = Vector3.Dot(flatFacing, camRight);
            if (Mathf.Abs(dotRight) > 0.10f)
            {
                flipX = dotRight < 0f;
            }
            else
            {
                flipX = previousFlipX;
            }
        }
    }
}
