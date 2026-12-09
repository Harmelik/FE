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
            gameObject.SetActive(true);
        }

        public void SetStyle(WorldCursorStyle style)
        {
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
        }

        public void Hide()
        {
            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
            }

            gameObject.SetActive(false);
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
