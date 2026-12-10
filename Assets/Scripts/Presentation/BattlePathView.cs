using System.Collections.Generic;
using FE.Battle;
using FE.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FE.Presentation
{
    /// <summary>
    /// Procedural tactical ribbon arrow for unit movement preview:
    /// dark-outlined flat ribbon with rounded corner fillets, circular start cap,
    /// swallowtail arrowhead, and animated flow highlights.
    /// </summary>
    public class BattlePathView : MonoBehaviour
    {
        private static Material sharedRibbonMaterial;

        private GridGeometry gg;
        private GridMapView gridMapView;
        [SerializeField] private LineRenderer lineRenderer;

        [Header("Ribbon Geometry")]
        [SerializeField, Min(0.01f)] private float heightOffset = 0.055f;
        [SerializeField, Min(0.02f)] private float shaftHalfWidth = 0.115f;
        [SerializeField, Min(0.005f)] private float outlineThickness = 0.042f;
        [SerializeField, Min(0.05f)] private float cornerRadius = 0.34f;
        [SerializeField, Range(2, 12)] private int cornerSubdivisions = 6;
        [SerializeField, Min(0f)] private float startInset = 0.14f;
        [SerializeField, Min(0.1f)] private float arrowHeadLength = 0.44f;
        [SerializeField, Min(0.08f)] private float arrowHeadHalfWidth = 0.27f;
        [SerializeField, Min(0f)] private float arrowHeadNotch = 0.10f;

        [Header("Ribbon Colors")]
        [SerializeField] private Color coreStartColor = new Color(0.18f, 0.72f, 0.96f, 0.94f);
        [SerializeField] private Color coreTipColor = new Color(0.42f, 0.94f, 1.0f, 0.98f);
        [SerializeField] private Color outlineColor = new Color(0.05f, 0.10f, 0.18f, 0.92f);

        private Transform ribbonTransform;
        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh ribbonMesh;

        private readonly List<Vector3> rawPoints = new();
        private readonly List<Vector3> smoothedPoints = new();
        private readonly List<float> arcLengths = new();
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector2> uvs = new();
        private readonly List<Vector2> uv2s = new();
        private readonly List<Color> colors = new();
        private readonly List<int> triangles = new();

        public bool IsVisible { get; private set; }
        public int VertexCount => ribbonMesh != null ? ribbonMesh.vertexCount : 0;

        public void Init(
            GridGeometry gg,
            GridMapView gridMapView)
        {
            this.gg = gg;
            this.gridMapView = gridMapView;
            EnsureRibbonRenderer();
            HidePath();
        }

        public void ShowPath(IReadOnlyList<GridCoord> path)
        {
            if (path == null || path.Count < 2)
            {
                HidePath();
                return;
            }

            EnsureRibbonRenderer();
            if (lineRenderer != null)
            {
                lineRenderer.positionCount = 0;
                lineRenderer.enabled = false;
            }

            rawPoints.Clear();
            for (int i = 0; i < path.Count; i++)
            {
                rawPoints.Add(GetPathWorldPoint(path[i]));
            }

            BuildSmoothedCenterline(rawPoints, smoothedPoints);
            if (smoothedPoints.Count < 2)
            {
                HidePath();
                return;
            }

            Vector3 tipWorld = smoothedPoints[smoothedPoints.Count - 1];
            Vector3 endTangent = ComputeEndTangent(smoothedPoints);

            float effectiveHeadLen = Mathf.Min(arrowHeadLength, ComputePolylineLength(smoothedPoints) * 0.55f);
            float effectiveNotch = Mathf.Min(arrowHeadNotch, effectiveHeadLen * 0.35f);
            float effectiveHeadHalfW = arrowHeadHalfWidth * (effectiveHeadLen / Mathf.Max(0.01f, arrowHeadLength));

            TrimStart(smoothedPoints, startInset);
            TrimEnd(smoothedPoints, Mathf.Max(0.04f, effectiveHeadLen - effectiveNotch));
            if (smoothedPoints.Count < 2)
            {
                smoothedPoints.Clear();
                Vector3 tailBackup = tipWorld - endTangent * Mathf.Max(0.18f, effectiveHeadLen);
                smoothedPoints.Add(tailBackup);
                smoothedPoints.Add(tipWorld - endTangent * Mathf.Max(0.04f, effectiveHeadLen - effectiveNotch));
            }

            Vector3 headBaseCenter = smoothedPoints[smoothedPoints.Count - 1];
            Vector3 headDirection = (tipWorld - headBaseCenter);
            headDirection.y = 0f;
            if (headDirection.sqrMagnitude <= 0.0001f)
            {
                headDirection = endTangent;
            }
            else
            {
                headDirection.Normalize();
            }

            BuildRibbonMesh(
                smoothedPoints,
                headBaseCenter,
                tipWorld,
                headDirection,
                effectiveHeadLen,
                effectiveHeadHalfW,
                effectiveNotch);

            enabled = true;
            if (meshRenderer != null)
            {
                meshRenderer.enabled = true;
            }

            IsVisible = true;
        }

        public void HidePath()
        {
            if (lineRenderer != null)
            {
                lineRenderer.positionCount = 0;
                lineRenderer.enabled = false;
            }

            if (ribbonMesh != null)
            {
                ribbonMesh.Clear();
            }

            if (meshRenderer != null)
            {
                meshRenderer.enabled = false;
            }

            IsVisible = false;
            enabled = false;
        }

        private Vector3 GetPathWorldPoint(GridCoord coord)
        {
            if (gridMapView != null)
            {
                return gridMapView.GetWorldPosition(coord, heightOffset);
            }

            if (gg != null)
            {
                return gg.GetCellCenter(coord) + Vector3.up * heightOffset;
            }

            return new Vector3(coord.x, heightOffset, coord.y);
        }

        private void EnsureRibbonRenderer()
        {
            if (ribbonMesh != null && meshRenderer != null)
            {
                return;
            }

            Transform existing = transform.Find("PathRibbonMesh");
            GameObject childGo = existing != null
                ? existing.gameObject
                : new GameObject("PathRibbonMesh", typeof(MeshFilter), typeof(MeshRenderer));
            if (existing == null)
            {
                childGo.transform.SetParent(transform, false);
            }

            ribbonTransform = childGo.transform;
            meshFilter = childGo.GetComponent<MeshFilter>();
            meshRenderer = childGo.GetComponent<MeshRenderer>();

            if (ribbonMesh == null)
            {
                ribbonMesh = new Mesh
                {
                    name = "BattlePathRibbonMesh"
                };
                ribbonMesh.MarkDynamic();
            }

            meshFilter.sharedMesh = ribbonMesh;
            meshRenderer.sharedMaterial = GetOrCreateMaterial();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.enabled = false;
        }

        private static Material GetOrCreateMaterial()
        {
            if (sharedRibbonMaterial != null)
            {
                return sharedRibbonMaterial;
            }

            Shader shader = Shader.Find("FE/BattlePathRibbon");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            sharedRibbonMaterial = new Material(shader)
            {
                name = "BattlePathRibbonSharedMat"
            };
            return sharedRibbonMaterial;
        }

        private void BuildSmoothedCenterline(List<Vector3> input, List<Vector3> output)
        {
            output.Clear();
            if (input.Count < 2)
            {
                return;
            }

            output.Add(input[0]);
            for (int i = 1; i < input.Count - 1; i++)
            {
                Vector3 prev = input[i - 1];
                Vector3 curr = input[i];
                Vector3 next = input[i + 1];

                Vector3 toPrev = prev - curr;
                Vector3 toNext = next - curr;
                float lenPrev = toPrev.magnitude;
                float lenNext = toNext.magnitude;
                if (lenPrev < 0.001f || lenNext < 0.001f)
                {
                    continue;
                }

                Vector3 dirIn = -toPrev / lenPrev;
                Vector3 dirOut = toNext / lenNext;
                if (Vector3.Dot(dirIn, dirOut) > 0.995f)
                {
                    output.Add(curr);
                    continue;
                }

                float radius = Mathf.Min(cornerRadius, lenPrev * 0.45f, lenNext * 0.45f);
                Vector3 cornerStart = curr + toPrev.normalized * radius;
                Vector3 cornerEnd = curr + dirOut * radius;

                for (int s = 0; s <= cornerSubdivisions; s++)
                {
                    float t = s / (float)cornerSubdivisions;
                    float inv = 1f - t;
                    Vector3 arcPoint =
                        inv * inv * cornerStart +
                        2f * inv * t * curr +
                        t * t * cornerEnd;
                    AppendDistinctPoint(output, arcPoint);
                }
            }

            AppendDistinctPoint(output, input[input.Count - 1]);
        }

        private static void AppendDistinctPoint(List<Vector3> list, Vector3 point)
        {
            if (list.Count == 0 || (list[list.Count - 1] - point).sqrMagnitude > 0.00001f)
            {
                list.Add(point);
            }
        }

        private static float ComputePolylineLength(List<Vector3> points)
        {
            float total = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                total += Vector3.Distance(points[i - 1], points[i]);
            }

            return total;
        }

        private static Vector3 ComputeEndTangent(List<Vector3> points)
        {
            for (int i = points.Count - 1; i >= 1; i--)
            {
                Vector3 delta = points[i] - points[i - 1];
                delta.y = 0f;
                if (delta.sqrMagnitude > 0.0001f)
                {
                    return delta.normalized;
                }
            }

            return Vector3.forward;
        }

        private static void TrimStart(List<Vector3> points, float distance)
        {
            if (points.Count < 2 || distance <= 0f)
            {
                return;
            }

            float maxTrim = ComputePolylineLength(points) * 0.25f;
            float remaining = Mathf.Min(distance, maxTrim);

            while (points.Count > 2 && remaining > 0f)
            {
                float segLen = Vector3.Distance(points[0], points[1]);
                if (segLen <= remaining)
                {
                    remaining -= segLen;
                    points.RemoveAt(0);
                }
                else
                {
                    points[0] = Vector3.Lerp(points[0], points[1], remaining / segLen);
                    remaining = 0f;
                }
            }

            if (points.Count == 2 && remaining > 0f)
            {
                float segLen = Vector3.Distance(points[0], points[1]);
                if (segLen > remaining + 0.05f)
                {
                    points[0] = Vector3.Lerp(points[0], points[1], remaining / segLen);
                }
            }
        }

        private static void TrimEnd(List<Vector3> points, float distance)
        {
            if (points.Count < 2 || distance <= 0f)
            {
                return;
            }

            float remaining = distance;
            while (points.Count > 2 && remaining > 0f)
            {
                int last = points.Count - 1;
                float segLen = Vector3.Distance(points[last - 1], points[last]);
                if (segLen <= remaining)
                {
                    remaining -= segLen;
                    points.RemoveAt(last);
                }
                else
                {
                    points[last] = Vector3.Lerp(points[last], points[last - 1], remaining / segLen);
                    remaining = 0f;
                }
            }

            if (points.Count == 2 && remaining > 0f)
            {
                float segLen = Vector3.Distance(points[0], points[1]);
                if (segLen > remaining + 0.05f)
                {
                    points[1] = Vector3.Lerp(points[1], points[0], remaining / segLen);
                }
            }
        }

        private void BuildRibbonMesh(
            List<Vector3> centerline,
            Vector3 headBaseCenter,
            Vector3 tipWorld,
            Vector3 headDirection,
            float headLen,
            float headHalfWidth,
            float notchDepth)
        {
            vertices.Clear();
            uvs.Clear();
            uv2s.Clear();
            colors.Clear();
            triangles.Clear();

            arcLengths.Clear();
            float totalLen = 0f;
            arcLengths.Add(0f);
            for (int i = 1; i < centerline.Count; i++)
            {
                totalLen += Vector3.Distance(centerline[i - 1], centerline[i]);
                arcLengths.Add(totalLen);
            }

            // Layer 0: Dark outline beneath core ribbon
            AppendRibbonLayer(
                centerline,
                headBaseCenter,
                tipWorld,
                headDirection,
                shaftHalfWidth + outlineThickness,
                headLen + outlineThickness * 1.35f,
                headHalfWidth + outlineThickness * 1.25f,
                notchDepth,
                yOffset: -0.006f,
                isFill: false,
                startColor: outlineColor,
                endColor: outlineColor);

            // Layer 1: Bright inner core ribbon with directional gradient & UV scroll
            AppendRibbonLayer(
                centerline,
                headBaseCenter,
                tipWorld,
                headDirection,
                shaftHalfWidth,
                headLen,
                headHalfWidth,
                notchDepth,
                yOffset: 0f,
                isFill: true,
                startColor: coreStartColor,
                endColor: coreTipColor);

            ribbonMesh.Clear();
            ribbonMesh.SetVertices(vertices);
            ribbonMesh.SetUVs(0, uvs);
            ribbonMesh.SetUVs(1, uv2s);
            ribbonMesh.SetColors(colors);
            ribbonMesh.SetTriangles(triangles, 0, calculateBounds: true);
        }

        private void AppendRibbonLayer(
            List<Vector3> centerline,
            Vector3 headBaseCenter,
            Vector3 tipWorld,
            Vector3 headDirection,
            float halfWidth,
            float headLen,
            float headHalfWidth,
            float notchDepth,
            float yOffset,
            bool isFill,
            Color startColor,
            Color endColor)
        {
            float fillFlag = isFill ? 1f : 0f;
            var uv2Flag = new Vector2(fillFlag, 0f);
            float totalLen = Mathf.Max(0.001f, arcLengths[arcLengths.Count - 1]);

            // Start rounded semicircle cap
            Vector3 startTangent = ComputeTangentAt(centerline, 0);
            Vector3 startPos = centerline[0] + Vector3.up * yOffset;
            AppendStartCap(startPos, startTangent, halfWidth, startColor, uv2Flag);

            // Ribbon shaft strip
            int shaftBaseIndex = vertices.Count;
            for (int i = 0; i < centerline.Count; i++)
            {
                Vector3 tangent = ComputeTangentAt(centerline, i);
                Vector3 right = new Vector3(tangent.z, 0f, -tangent.x).normalized;
                float uDist = arcLengths[i];
                float tNorm = uDist / totalLen;
                Color c = Color.Lerp(startColor, endColor, tNorm);

                Vector3 center = centerline[i] + Vector3.up * yOffset;
                AddVertex(center - right * halfWidth, new Vector2(0f, uDist), uv2Flag, c);
                AddVertex(center + right * halfWidth, new Vector2(1f, uDist), uv2Flag, c);

                if (i > 0)
                {
                    int v0 = shaftBaseIndex + (i - 1) * 2;
                    int v1 = v0 + 1;
                    int v2 = v0 + 2;
                    int v3 = v0 + 3;
                    triangles.Add(v0);
                    triangles.Add(v2);
                    triangles.Add(v1);
                    triangles.Add(v1);
                    triangles.Add(v2);
                    triangles.Add(v3);
                }
            }

            // Swallowtail arrowhead at destination
            Vector3 headRight = new Vector3(headDirection.z, 0f, -headDirection.x).normalized;
            Vector3 tipPos = (isFill ? tipWorld : tipWorld + headDirection * (outlineThickness * 1.1f)) + Vector3.up * yOffset;
            Vector3 wingCenter = tipPos - headDirection * headLen;
            Vector3 leftWing = wingCenter - headRight * headHalfWidth;
            Vector3 rightWing = wingCenter + headRight * headHalfWidth;
            Vector3 notchPos = wingCenter + headDirection * Mathf.Max(0f, notchDepth);

            int headBaseIdx = vertices.Count;
            AddVertex(tipPos, new Vector2(0.5f, totalLen + headLen), uv2Flag, endColor);
            AddVertex(leftWing, new Vector2(0f, totalLen), uv2Flag, endColor);
            AddVertex(notchPos, new Vector2(0.5f, totalLen + notchDepth), uv2Flag, endColor);
            AddVertex(rightWing, new Vector2(1f, totalLen), uv2Flag, endColor);

            // Two triangles forming swallowtail arrowhead: (Tip, LeftWing, Notch) and (Tip, Notch, RightWing)
            triangles.Add(headBaseIdx);
            triangles.Add(headBaseIdx + 2);
            triangles.Add(headBaseIdx + 1);

            triangles.Add(headBaseIdx);
            triangles.Add(headBaseIdx + 3);
            triangles.Add(headBaseIdx + 2);
        }

        private void AppendStartCap(
            Vector3 centerWorld,
            Vector3 forwardTangent,
            float radius,
            Color color,
            Vector2 uv2Flag)
        {
            const int capSegments = 6;
            Vector3 right = new Vector3(forwardTangent.z, 0f, -forwardTangent.x).normalized;
            int centerIdx = vertices.Count;
            AddVertex(centerWorld, new Vector2(0.5f, 0f), uv2Flag, color);

            for (int s = 0; s <= capSegments; s++)
            {
                // Sweep from right (+90 deg) through back (-forwardTangent) to left (-90 deg)
                float angle = Mathf.PI * (s / (float)capSegments);
                Vector3 dir = Mathf.Cos(angle) * right - Mathf.Sin(angle) * forwardTangent;
                AddVertex(centerWorld + dir * radius, new Vector2(0.5f, 0f), uv2Flag, color);

                if (s > 0)
                {
                    triangles.Add(centerIdx);
                    triangles.Add(centerIdx + s);
                    triangles.Add(centerIdx + s + 1);
                }
            }
        }

        private static Vector3 ComputeTangentAt(List<Vector3> points, int index)
        {
            Vector3 tangent;
            if (index <= 0)
            {
                tangent = points[1] - points[0];
            }
            else if (index >= points.Count - 1)
            {
                tangent = points[points.Count - 1] - points[points.Count - 2];
            }
            else
            {
                Vector3 d1 = points[index] - points[index - 1];
                Vector3 d2 = points[index + 1] - points[index];
                d1.y = 0f;
                d2.y = 0f;
                tangent = d1.normalized + d2.normalized;
                if (tangent.sqrMagnitude <= 0.0001f)
                {
                    tangent = d2;
                }
            }

            tangent.y = 0f;
            return tangent.sqrMagnitude > 0.0001f ? tangent.normalized : Vector3.forward;
        }

        private void AddVertex(Vector3 worldPos, Vector2 uv, Vector2 uv2, Color color)
        {
            Vector3 localPos = ribbonTransform != null
                ? ribbonTransform.InverseTransformPoint(worldPos)
                : worldPos;
            vertices.Add(localPos);
            uvs.Add(uv);
            uv2s.Add(uv2);
            colors.Add(color);
        }

        private void OnDestroy()
        {
            if (ribbonMesh != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(ribbonMesh);
                }
                else
                {
                    DestroyImmediate(ribbonMesh);
                }

                ribbonMesh = null;
            }
        }
    }
}
