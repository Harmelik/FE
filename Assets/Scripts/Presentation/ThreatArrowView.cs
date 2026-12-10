using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FE.Presentation
{
    public class ThreatArrowView : MonoBehaviour
    {
        private static Material sharedVertexColorMaterial;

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

        [Header("Fortune's Weave Stream Animation")]
        [SerializeField, Min(0.05f)] private float extendDuration = 0.55f;
        [SerializeField, Min(0f)] private float holdDuration = 0.25f;
        [SerializeField, Min(0.05f)] private float fadeDuration = 0.42f;
        [SerializeField, Min(0f)] private float pauseDuration = 0.18f;
        [SerializeField, Min(0.01f)] private float animatedLineWidth = 0.06f;
        [SerializeField] private Color tailColor =
            new Color(0.55f, 0.04f, 0.18f, 0.08f);
        [SerializeField] private Color headColor =
            new Color(1.0f, 0.24f, 0.34f, 0.98f);

        private bool isInitialized;
        private bool isShowing;
        private Vector3 cachedStart;
        private Vector3 cachedControl;
        private Vector3 cachedEnd;
        private Vector3 cachedCameraForward = Vector3.forward;
        private float animationTimer;

        private Vector3[] pointsBuffer;
        private Gradient cachedGradient;
        private GradientColorKey[] cachedColorKeys;
        private GradientAlphaKey[] cachedAlphaKeys;
        private AnimationCurve cachedWidthCurve;

        private Transform headTransform;
        private MeshFilter headMeshFilter;
        private MeshRenderer headMeshRenderer;
        private Mesh headMesh;
        private readonly Vector3[] headVertices = new Vector3[4];
        private readonly Color[] headColors = new Color[4];
        private static readonly int[] HeadTriangles = { 0, 1, 2, 0, 2, 3 };

        public bool IsShowing => isShowing;
        public float CurrentHeadT { get; private set; }
        public float CurrentAlpha { get; private set; }
        public float TotalCycleDuration =>
            Mathf.Max(0.1f, extendDuration + holdDuration + fadeDuration + pauseDuration);

        private void Awake()
        {
            Initialize();
            Hide();
        }

        public void Show(
            Vector3 start,
            Vector3 end,
            Camera camera,
            float lateralOffset,
            float phaseOffset = 0f,
            bool resetAnimation = true)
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

            cachedStart = start;
            cachedControl =
                midpoint +
                cameraUp * arcHeight +
                lateralDirection * lateralOffset;
            cachedEnd = end;
            cachedCameraForward = cameraForward.sqrMagnitude > 0.0001f
                ? cameraForward.normalized
                : Vector3.forward;

            if (resetAnimation || !isShowing)
            {
                animationTimer = -Mathf.Max(0f, phaseOffset);
            }

            isShowing = true;
            gameObject.SetActive(true);
            EvaluateTimerState();
        }

        public void Hide()
        {
            isShowing = false;
            CurrentHeadT = 0f;
            CurrentAlpha = 0f;

            if (lineRenderer != null)
            {
                lineRenderer.positionCount = 0;
                lineRenderer.enabled = false;
            }

            if (headMeshRenderer != null)
            {
                headMeshRenderer.enabled = false;
            }

            gameObject.SetActive(false);
        }

        public void EvaluateAtTimeForTest(float cycleTimeSeconds)
        {
            Initialize();
            isShowing = true;
            animationTimer = cycleTimeSeconds;
            EvaluateTimerState();
        }

        private void Update()
        {
            if (!isShowing || lineRenderer == null)
            {
                return;
            }

            animationTimer += Time.unscaledDeltaTime;
            EvaluateTimerState();
        }

        private void EvaluateTimerState()
        {
            if (animationTimer < 0f)
            {
                ApplyHiddenFrame(0f);
                return;
            }

            float totalCycle = TotalCycleDuration;
            float cycleTime = animationTimer % totalCycle;
            ApplyCycleFrame(cycleTime);
        }

        private void ApplyCycleFrame(float cycleTime)
        {
            float tExtendEnd = extendDuration;
            float tHoldEnd = tExtendEnd + holdDuration;
            float tFadeEnd = tHoldEnd + fadeDuration;

            float headT;
            float tailT;
            float alpha;

            if (cycleTime < tExtendEnd)
            {
                float p = Mathf.Clamp01(cycleTime / Mathf.Max(0.01f, extendDuration));
                float inv = 1f - p;
                headT = 1f - inv * inv * inv; // EaseOutCubic
                tailT = 0f;
                alpha = 1f;
            }
            else if (cycleTime < tHoldEnd)
            {
                headT = 1f;
                tailT = 0f;
                alpha = 1f;
            }
            else if (cycleTime < tFadeEnd)
            {
                float fp = Mathf.Clamp01((cycleTime - tHoldEnd) / Mathf.Max(0.01f, fadeDuration));
                float smooth = fp * fp * (3f - 2f * fp);
                headT = 1f;
                tailT = fp * fp * 0.48f;
                alpha = 1f - smooth;
            }
            else
            {
                ApplyHiddenFrame(1f);
                return;
            }

            if (headT - tailT <= 0.015f || alpha <= 0.01f)
            {
                ApplyHiddenFrame(headT);
                return;
            }

            CurrentHeadT = headT;
            CurrentAlpha = alpha;

            int pointCount = pointsBuffer.Length;
            for (int i = 0; i < pointCount; i++)
            {
                float u = i / (float)(pointCount - 1);
                float t = Mathf.Lerp(tailT, headT, u);
                pointsBuffer[i] = QuadraticBezier(
                    cachedStart,
                    cachedControl,
                    cachedEnd,
                    t);
            }

            lineRenderer.positionCount = pointCount;
            lineRenderer.SetPositions(pointsBuffer);
            ApplyGradient(alpha);
            lineRenderer.enabled = true;

            UpdateArrowHead(headT, alpha);
        }

        private void ApplyHiddenFrame(float headT)
        {
            CurrentHeadT = headT;
            CurrentAlpha = 0f;
            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
            }

            if (headMeshRenderer != null)
            {
                headMeshRenderer.enabled = false;
            }
        }

        private void ApplyGradient(float masterAlpha)
        {
            Color midColor = Color.Lerp(tailColor, headColor, 0.55f);
            cachedColorKeys[0].color = tailColor;
            cachedColorKeys[0].time = 0f;
            cachedColorKeys[1].color = midColor;
            cachedColorKeys[1].time = 0.45f;
            cachedColorKeys[2].color = headColor;
            cachedColorKeys[2].time = 1f;

            cachedAlphaKeys[0].alpha = tailColor.a * masterAlpha;
            cachedAlphaKeys[0].time = 0f;
            cachedAlphaKeys[1].alpha = Mathf.Lerp(tailColor.a, headColor.a, 0.7f) * masterAlpha;
            cachedAlphaKeys[1].time = 0.4f;
            cachedAlphaKeys[2].alpha = headColor.a * masterAlpha;
            cachedAlphaKeys[2].time = 1f;

            cachedGradient.SetKeys(cachedColorKeys, cachedAlphaKeys);
            lineRenderer.colorGradient = cachedGradient;
        }

        private void UpdateArrowHead(float headT, float alpha)
        {
            if (headMeshRenderer == null || headMesh == null)
            {
                return;
            }

            Vector3 tipCenter = QuadraticBezier(cachedStart, cachedControl, cachedEnd, headT);
            Vector3 tangent = QuadraticBezierTangent(cachedStart, cachedControl, cachedEnd, headT);
            if (tangent.sqrMagnitude <= 0.0001f)
            {
                tangent = cachedEnd - cachedStart;
            }

            Vector3 dir = tangent.sqrMagnitude > 0.0001f ? tangent.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(dir, cachedCameraForward);
            if (side.sqrMagnitude <= 0.0001f)
            {
                side = Vector3.right;
            }
            else
            {
                side.Normalize();
            }

            float headLen = Mathf.Max(0.14f, arrowHeadLength);
            float headHalfW = Mathf.Max(0.07f, arrowHeadWidth * 1.15f);

            Vector3 tipPos = tipCenter + dir * (headLen * 0.45f);
            Vector3 wingBase = tipCenter - dir * (headLen * 0.55f);
            Vector3 leftWing = wingBase + side * headHalfW;
            Vector3 rightWing = wingBase - side * headHalfW;
            Vector3 notch = tipCenter - dir * (headLen * 0.22f);

            Transform tr = headTransform;
            headVertices[0] = tr != null ? tr.InverseTransformPoint(tipPos) : tipPos;
            headVertices[1] = tr != null ? tr.InverseTransformPoint(rightWing) : rightWing;
            headVertices[2] = tr != null ? tr.InverseTransformPoint(notch) : notch;
            headVertices[3] = tr != null ? tr.InverseTransformPoint(leftWing) : leftWing;

            Color tipC = new Color(headColor.r, headColor.g, headColor.b, headColor.a * alpha);
            Color wingC = new Color(arrowColor.r, arrowColor.g, arrowColor.b, headColor.a * alpha * 0.92f);
            headColors[0] = tipC;
            headColors[1] = wingC;
            headColors[2] = wingC;
            headColors[3] = wingC;

            headMesh.vertices = headVertices;
            headMesh.colors = headColors;
            headMesh.triangles = HeadTriangles;
            headMesh.RecalculateBounds();
            headMeshRenderer.enabled = true;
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

        private static Vector3 QuadraticBezierTangent(
            Vector3 start,
            Vector3 control,
            Vector3 end,
            float t)
        {
            return 2f * (1f - t) * (control - start) + 2f * t * (end - control);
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
            int segments = Mathf.Max(8, curveSegments);
            pointsBuffer = new Vector3[segments + 1];
            cachedGradient = new Gradient();
            cachedColorKeys = new GradientColorKey[3];
            cachedAlphaKeys = new GradientAlphaKey[3];
            cachedWidthCurve = new AnimationCurve(
                new Keyframe(0f, 0.32f),
                new Keyframe(0.75f, 1.15f),
                new Keyframe(1f, 0.85f));

            Material mat = GetOrCreateVertexColorMaterial();
            lineRenderer.useWorldSpace = true;
            lineRenderer.loop = false;
            lineRenderer.widthMultiplier = Mathf.Max(lineWidth, animatedLineWidth);
            lineRenderer.widthCurve = cachedWidthCurve;
            lineRenderer.numCapVertices = 3;
            lineRenderer.numCornerVertices = 2;
            lineRenderer.alignment = LineAlignment.View;
            lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;
            if (mat != null)
            {
                lineRenderer.sharedMaterial = mat;
            }

            EnsureHeadRenderer(mat);
        }

        private void EnsureHeadRenderer(Material mat)
        {
            if (headMeshRenderer != null && headMesh != null)
            {
                return;
            }

            Transform existing = transform.Find("ThreatArrowHead");
            GameObject headGo = existing != null
                ? existing.gameObject
                : new GameObject("ThreatArrowHead", typeof(MeshFilter), typeof(MeshRenderer));
            if (existing == null)
            {
                headGo.transform.SetParent(transform, false);
            }

            headTransform = headGo.transform;
            headMeshFilter = headGo.GetComponent<MeshFilter>();
            headMeshRenderer = headGo.GetComponent<MeshRenderer>();

            if (headMesh == null)
            {
                headMesh = new Mesh
                {
                    name = "ThreatArrowHeadMesh"
                };
                headMesh.MarkDynamic();
                headMesh.vertices = headVertices;
                headMesh.colors = headColors;
                headMesh.triangles = HeadTriangles;
            }

            headMeshFilter.sharedMesh = headMesh;
            if (mat != null)
            {
                headMeshRenderer.sharedMaterial = mat;
            }

            headMeshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            headMeshRenderer.receiveShadows = false;
            headMeshRenderer.lightProbeUsage = LightProbeUsage.Off;
            headMeshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            headMeshRenderer.enabled = false;
        }

        private static Material GetOrCreateVertexColorMaterial()
        {
            if (sharedVertexColorMaterial != null)
            {
                return sharedVertexColorMaterial;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return null;
            }

            sharedVertexColorMaterial = new Material(shader)
            {
                name = "ThreatArrowVertexColorMat"
            };
            return sharedVertexColorMaterial;
        }

        private void OnDestroy()
        {
            if (headMesh != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(headMesh);
                }
                else
                {
                    DestroyImmediate(headMesh);
                }

                headMesh = null;
            }
        }
    }
}
