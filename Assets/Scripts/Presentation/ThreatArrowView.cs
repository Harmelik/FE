using UnityEngine;
using UnityEngine.Rendering;

namespace FE.Presentation
{
    public class ThreatArrowView : MonoBehaviour
    {
        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField, Min(8)] private int curveSegments = 24;
        [SerializeField, Min(0.005f)] private float lineWidth = 0.035f;
        [SerializeField, Min(0.02f)] private float arrowHeadLength = 0.16f;
        [SerializeField, Min(0.01f)] private float arrowHeadWidth = 0.08f;
        [SerializeField, Min(0f)] private float baseArcHeight = 0.9f;
        [SerializeField, Min(0f)] private float distanceArcFactor = 0.12f;
        [SerializeField, Min(0f)] private float maxArcHeight = 3.2f;
        [SerializeField] private Color arrowColor =
            new Color(0.75f, 0.08f, 0.09f, 0.9f);

        private bool isInitialized;
        private MaterialPropertyBlock propertyBlock;

        private void Awake()
        {
            Initialize();
            Hide();
        }

        public void Show(
            Vector3 start,
            Vector3 end,
            Camera camera,
            float lateralOffset)
        {
            Initialize();
            if (lineRenderer == null)
            {
                return;
            }

            Vector3 cameraUp = camera != null
                ? camera.transform.up
                : Vector3.up;
            Vector3 cameraForward = camera != null
                ? camera.transform.forward
                : Vector3.forward;

            Vector3 direction = end - start;
            Vector3 horizontal = direction;
            horizontal.y = 0f;
            Vector3 horizontalDirection =
                horizontal.sqrMagnitude > 0.0001f
                    ? horizontal.normalized
                    : Vector3.forward;
            Vector3 lateralDirection =
                Vector3.Cross(horizontalDirection, cameraForward);
            if (lateralDirection.sqrMagnitude <= 0.0001f)
            {
                lateralDirection = Vector3.right;
            }
            else
            {
                lateralDirection.Normalize();
            }

            float distance = horizontal.magnitude;
            float arcHeight = Mathf.Min(
                maxArcHeight,
                baseArcHeight + distance * distanceArcFactor);
            Vector3 midpoint = (start + end) * 0.5f;
            Vector3 controlPoint =
                midpoint +
                cameraUp * arcHeight +
                lateralDirection * lateralOffset;

            BuildArrow(
                start,
                controlPoint,
                end,
                cameraForward);
            ApplyColor();
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
            }

            gameObject.SetActive(false);
        }

        private void BuildArrow(
            Vector3 start,
            Vector3 control,
            Vector3 end,
            Vector3 cameraForward)
        {
            int segments = Mathf.Max(8, curveSegments);
            int count = segments + 1;
            var points = new Vector3[count + 3];

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                points[i] = QuadraticBezier(
                    start,
                    control,
                    end,
                    t);
            }

            Vector3 tangent = end - points[count - 2];
            if (tangent.sqrMagnitude <= 0.0001f)
            {
                tangent = end - control;
            }

            Vector3 direction = tangent.normalized;
            Vector3 side = Vector3.Cross(direction, cameraForward);
            if (side.sqrMagnitude <= 0.0001f)
            {
                side = Vector3.right;
            }
            else
            {
                side.Normalize();
            }

            Vector3 wingBase = end - direction * arrowHeadLength;
            Vector3 leftWing =
                wingBase + side * arrowHeadWidth;
            Vector3 rightWing =
                wingBase - side * arrowHeadWidth;

            points[count] = leftWing;
            points[count + 1] = end;
            points[count + 2] = rightWing;

            lineRenderer.positionCount = points.Length;
            lineRenderer.SetPositions(points);
            lineRenderer.enabled = true;
        }

        private static Vector3 QuadraticBezier(
            Vector3 start,
            Vector3 control,
            Vector3 end,
            float t)
        {
            float inverse = 1f - t;
            return
                inverse * inverse * start +
                2f * inverse * t * control +
                t * t * end;
        }

        private void Initialize()
        {
            if (isInitialized)
            {
                return;
            }

            lineRenderer ??= GetComponent<LineRenderer>();
            if (lineRenderer == null)
            {
                return;
            }

            isInitialized = true;
            lineRenderer.useWorldSpace = true;
            lineRenderer.loop = false;
            lineRenderer.widthMultiplier = lineWidth;
            lineRenderer.numCapVertices = 2;
            lineRenderer.numCornerVertices = 2;
            lineRenderer.alignment = LineAlignment.View;
            lineRenderer.shadowCastingMode =
                ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;
        }

        private void ApplyColor()
        {
            propertyBlock ??= new MaterialPropertyBlock();
            lineRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_Color", arrowColor);
            lineRenderer.SetPropertyBlock(propertyBlock);
        }
    }
}
