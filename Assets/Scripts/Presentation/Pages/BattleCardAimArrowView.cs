using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FE.Presentation
{
    /// <summary>
    /// Renders a Slay the Spire-style screen-space Quadratic Bezier aim curve
    /// from the dragged card to the pointer without allocating per-frame objects.
    /// </summary>
    public class BattleCardAimArrowView : MonoBehaviour
    {
        [SerializeField] private RectTransform arrowRoot;
        [SerializeField] private Sprite dotSprite;
        [SerializeField] private Sprite headSprite;
        [SerializeField, Range(6, 24)] private int segmentCount = 14;
        [SerializeField, Min(6f)] private float minDotSize = 12f;
        [SerializeField, Min(8f)] private float maxDotSize = 24f;
        [SerializeField, Min(12f)] private float headSize = 36f;

        private readonly List<Image> dotImages = new();
        private Image headImage;

        private void Awake()
        {
            arrowRoot ??= transform as RectTransform;
            EnsureNodes();
            Hide();
        }

        public void Show(
            Vector2 startScreenPosition,
            Vector2 endScreenPosition,
            Color color)
        {
            arrowRoot ??= transform as RectTransform;
            EnsureNodes();

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    arrowRoot,
                    startScreenPosition,
                    null,
                    out Vector2 p0) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    arrowRoot,
                    endScreenPosition,
                    null,
                    out Vector2 p2))
            {
                Hide();
                return;
            }

            float distance = Vector2.Distance(p0, p2);
            float archLift = Mathf.Clamp(distance * 0.35f, 80f, 260f);
            Vector2 p1 = (p0 + p2) * 0.5f + Vector2.up * archLift;

            for (int i = 0; i < dotImages.Count; i++)
            {
                float t = (i + 1f) / (dotImages.Count + 1.5f);
                Vector2 pos = EvaluateQuadratic(p0, p1, p2, t);
                Vector2 tangent = EvaluateTangent(p0, p1, p2, t);
                float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg - 90f;
                float size = Mathf.Lerp(minDotSize, maxDotSize, t);

                Image dot = dotImages[i];
                dot.enabled = true;
                dot.color = color;
                RectTransform rect = dot.rectTransform;
                rect.anchoredPosition = pos;
                rect.sizeDelta = new Vector2(size, size);
                rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            Vector2 tipTangent = EvaluateTangent(p0, p1, p2, 1f);
            if (tipTangent.sqrMagnitude < 0.001f)
            {
                tipTangent = Vector2.up;
            }

            float tipAngle = Mathf.Atan2(tipTangent.y, tipTangent.x) * Mathf.Rad2Deg - 90f;
            headImage.enabled = true;
            headImage.color = color;
            RectTransform headRect = headImage.rectTransform;
            headRect.anchoredPosition = p2;
            headRect.sizeDelta = new Vector2(headSize, headSize);
            headRect.localRotation = Quaternion.Euler(0f, 0f, tipAngle);
        }

        public void Hide()
        {
            for (int i = 0; i < dotImages.Count; i++)
            {
                if (dotImages[i] != null)
                {
                    dotImages[i].enabled = false;
                }
            }

            if (headImage != null)
            {
                headImage.enabled = false;
            }
        }

        private void EnsureNodes()
        {
            if (dotImages.Count == segmentCount && headImage != null)
            {
                return;
            }

            arrowRoot ??= transform as RectTransform;
            for (int i = arrowRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(arrowRoot.GetChild(i).gameObject);
            }

            dotImages.Clear();
            for (int i = 0; i < segmentCount; i++)
            {
                dotImages.Add(CreateNode($"AimDot_{i}", dotSprite));
            }

            headImage = CreateNode("AimHead", headSprite != null ? headSprite : dotSprite);
        }

        private Image CreateNode(string nodeName, Sprite sprite)
        {
            var go = new GameObject(
                nodeName,
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.SetParent(arrowRoot, false);
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            Image image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private static Vector2 EvaluateQuadratic(
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            float t)
        {
            float oneMinusT = 1f - t;
            return oneMinusT * oneMinusT * p0 +
                   2f * oneMinusT * t * p1 +
                   t * t * p2;
        }

        private static Vector2 EvaluateTangent(
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            float t)
        {
            return 2f * (1f - t) * (p1 - p0) +
                   2f * t * (p2 - p1);
        }
    }
}
