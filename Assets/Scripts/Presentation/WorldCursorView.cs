using UnityEngine;
using UnityEngine.Rendering;

namespace FE.Presentation
{
    public enum WorldCursorShape
    {
        Square,
        Circle
    }

    public enum WorldCursorStyle
    {
        Hover,
        Movement,
        Attack,
        Selected,
        ValidTarget,
        ActiveTarget
    }

    public class WorldCursorView : MonoBehaviour
    {
        [SerializeField] private LineRenderer lineRenderer;
        [SerializeField] private WorldCursorShape shape;
        [SerializeField, Min(0.05f)] private float size = 0.42f;
        [SerializeField, Min(0.005f)] private float lineWidth = 0.035f;
        [SerializeField, Min(0f)] private float heightOffset = 0.035f;
        [SerializeField, Min(8)] private int circleSegments = 32;

        [SerializeField] private Color hoverColor =
            new Color(0.78f, 0.96f, 1f, 0.95f);
        [SerializeField] private Color movementColor =
            new Color(0.4f, 0.9f, 1f, 0.95f);
        [SerializeField] private Color attackColor =
            new Color(1f, 0.3f, 0.3f, 0.95f);
        [SerializeField] private Color selectedColor =
            new Color(0.85f, 0.98f, 1f, 1f);
        [SerializeField] private Color validTargetColor =
            new Color(0.62f, 0.08f, 0.1f, 0.85f);
        [SerializeField] private Color activeTargetColor =
            new Color(1f, 0.16f, 0.16f, 1f);
        private bool isInitialized;
        private MaterialPropertyBlock propertyBlock;
        private MaterialPropertyBlock ripplePropertyBlock;
        private LineRenderer rippleRenderer;
        private WorldCursorStyle currentStyle;
        private float rippleElapsed;
        private static Material sharedOverlayCursorMaterial;

        public bool IsVisible =>
            lineRenderer != null && lineRenderer.enabled;

        private void Awake()
        {
            Initialize();
            Hide();
        }

        public void ShowAt(
            Vector3 surfacePosition,
            WorldCursorStyle style)
        {
            Initialize();
            transform.position =
                surfacePosition + Vector3.up * heightOffset;
            SetStyle(style);
            lineRenderer.enabled = true;
            gameObject.SetActive(true);
        }

        public void SetStyle(WorldCursorStyle style)
        {
            currentStyle = style;
            if (lineRenderer == null)
            {
                return;
            }

            Color color = style switch
            {
                WorldCursorStyle.Movement => movementColor,
                WorldCursorStyle.Attack => attackColor,
                WorldCursorStyle.Selected => selectedColor,
                WorldCursorStyle.ValidTarget => validTargetColor,
                WorldCursorStyle.ActiveTarget => activeTargetColor,
                _ => hoverColor
            };

            propertyBlock ??= new MaterialPropertyBlock();
            lineRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_Color", color);
            lineRenderer.SetPropertyBlock(propertyBlock);

            bool showRipple = style == WorldCursorStyle.ValidTarget || style == WorldCursorStyle.ActiveTarget;
            if (showRipple)
            {
                EnsureRippleRing();
                if (rippleRenderer != null)
                {
                    rippleRenderer.enabled = true;
                }
            }
            else if (rippleRenderer != null)
            {
                rippleRenderer.enabled = false;
            }
        }

        public void Hide()
        {
            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
            }

            if (rippleRenderer != null)
            {
                rippleRenderer.enabled = false;
            }

            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (rippleRenderer == null ||
                (currentStyle != WorldCursorStyle.ValidTarget && currentStyle != WorldCursorStyle.ActiveTarget))
            {
                return;
            }

            rippleElapsed += Time.unscaledDeltaTime * 1.45f;
            float phase = Mathf.Repeat(rippleElapsed, 1f);
            float scale = Mathf.Lerp(0.86f, 1.42f, phase);
            float alpha = (1f - phase) * (currentStyle == WorldCursorStyle.ActiveTarget ? 0.92f : 0.72f);

            rippleRenderer.transform.localScale = new Vector3(scale, 1f, scale);
            ripplePropertyBlock ??= new MaterialPropertyBlock();
            rippleRenderer.GetPropertyBlock(ripplePropertyBlock);
            Color baseColor = currentStyle == WorldCursorStyle.ActiveTarget ? activeTargetColor : new Color(1f, 0.25f, 0.30f, 1f);
            baseColor.a = alpha;
            ripplePropertyBlock.SetColor("_Color", baseColor);
            rippleRenderer.SetPropertyBlock(ripplePropertyBlock);
        }

        private void EnsureRippleRing()
        {
            if (rippleRenderer != null)
            {
                return;
            }

            var rippleGo = new GameObject("RippleRing");
            rippleGo.transform.SetParent(transform, false);
            rippleGo.transform.localPosition = new Vector3(0f, 0.005f, 0f);
            rippleRenderer = rippleGo.AddComponent<LineRenderer>();
            rippleRenderer.useWorldSpace = false;
            rippleRenderer.loop = true;
            rippleRenderer.widthMultiplier = Mathf.Max(0.02f, lineWidth * 0.9f);
            rippleRenderer.numCapVertices = 2;
            rippleRenderer.numCornerVertices = 2;
            rippleRenderer.alignment = LineAlignment.View;
            rippleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            rippleRenderer.receiveShadows = false;
            if (sharedOverlayCursorMaterial != null)
            {
                rippleRenderer.sharedMaterial = sharedOverlayCursorMaterial;
            }

            int count = Mathf.Max(16, circleSegments);
            rippleRenderer.positionCount = count;
            float radius = size * 0.85f;
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                rippleRenderer.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
            }

            rippleRenderer.enabled = false;
        }

        private void Initialize()
        {
            if (isInitialized)
            {
                return;
            }

            if (lineRenderer == null)
            {
                lineRenderer = GetComponent<LineRenderer>();
            }

            if (lineRenderer == null)
            {
                return;
            }

            isInitialized = true;

            lineRenderer.useWorldSpace = false;
            lineRenderer.loop = true;
            lineRenderer.widthMultiplier = lineWidth;
            lineRenderer.numCapVertices = 2;
            lineRenderer.numCornerVertices = 2;
            lineRenderer.alignment = LineAlignment.View;
            lineRenderer.shadowCastingMode =
                ShadowCastingMode.Off;
            lineRenderer.receiveShadows = false;

            Shader overlayShader = Shader.Find("FE/BattleOverlayCursor");
            if (overlayShader != null)
            {
                if (sharedOverlayCursorMaterial == null)
                {
                    sharedOverlayCursorMaterial = new Material(overlayShader)
                    {
                        hideFlags = HideFlags.DontSave
                    };
                }

                lineRenderer.sharedMaterial = sharedOverlayCursorMaterial;
            }

            if (shape == WorldCursorShape.Circle)
            {
                BuildCircle();
            }
            else
            {
                BuildSquare();
            }

            lineRenderer.enabled = true;
        }

        private void BuildSquare()
        {
            float half = size;
            lineRenderer.positionCount = 4;
            lineRenderer.SetPositions(new[]
            {
                new Vector3(-half, 0f, -half),
                new Vector3(-half, 0f, half),
                new Vector3(half, 0f, half),
                new Vector3(half, 0f, -half)
            });
        }

        private void BuildCircle()
        {
            int count = Mathf.Max(8, circleSegments);
            lineRenderer.positionCount = count;

            for (int i = 0; i < count; i++)
            {
                float angle =
                    i * Mathf.PI * 2f / count;
                lineRenderer.SetPosition(
                    i,
                    new Vector3(
                        Mathf.Cos(angle) * size,
                        0f,
                        Mathf.Sin(angle) * size));
            }
        }

        private void OnValidate()
        {
            lineRenderer ??= GetComponent<LineRenderer>();
        }
    }
}
