using System.Collections.Generic;
using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// 
    /// </summary>
    public class GridTileView : MonoBehaviour
    {
        private static readonly int FadeAlphaPropertyId =
            Shader.PropertyToID("_FadeAlpha");

        [SerializeField] private MeshRenderer highlightRenderer;
        [SerializeField] private Color movementColor;
        [SerializeField] private Color attackColor;
        [SerializeField] private Color hoveredMovementColor =
            new Color(0.45f, 0.9f, 1f, 1f);
        [SerializeField] private Color hoveredAttackColor =
            new Color(1f, 0.45f, 0.45f, 1f);
        [SerializeField, Min(0f)] private float surfaceHeight;

        private bool isInMovement;
        private bool isInAttack;
        private bool isInHoverMovement;
        private bool isInHoverAttack;
        private bool isCardHighlighted;
        private Color cardHighlightColor;
        private MaterialPropertyBlock propertyBlock;
        private MeshRenderer[] obstacleRenderers;
        private float currentFadeAlpha = 1f;
        private MaterialPropertyBlock fadePropertyBlock;

        public float SurfaceHeight => surfaceHeight;

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
            fadePropertyBlock = new MaterialPropertyBlock();
            CacheObstacleRenderers();
            RefreshTileColor();
        }

        public void SetOcclusionFade(float alpha)
        {
            float clamped = Mathf.Clamp01(alpha);
            if (Mathf.Abs(clamped - currentFadeAlpha) < 0.005f)
            {
                return;
            }

            currentFadeAlpha = clamped;
            if (obstacleRenderers == null || obstacleRenderers.Length == 0)
            {
                return;
            }

            fadePropertyBlock ??= new MaterialPropertyBlock();
            for (int i = 0; i < obstacleRenderers.Length; i++)
            {
                MeshRenderer r = obstacleRenderers[i];
                if (r == null)
                {
                    continue;
                }

                r.GetPropertyBlock(fadePropertyBlock);
                fadePropertyBlock.SetFloat(FadeAlphaPropertyId, clamped);
                r.SetPropertyBlock(fadePropertyBlock);
            }
        }

        public bool TryGetObstacleBounds(out Bounds bounds)
        {
            bounds = default;
            if (obstacleRenderers == null || obstacleRenderers.Length == 0)
            {
                return false;
            }

            bool hasBounds = false;
            for (int i = 0; i < obstacleRenderers.Length; i++)
            {
                MeshRenderer r = obstacleRenderers[i];
                if (r == null || !r.enabled)
                {
                    continue;
                }

                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            return hasBounds;
        }

        private void CacheObstacleRenderers()
        {
            MeshRenderer[] allRenderers = GetComponentsInChildren<MeshRenderer>(true);
            var list = new List<MeshRenderer>(allRenderers.Length);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer r = allRenderers[i];
                if (r == null || ReferenceEquals(r, highlightRenderer))
                {
                    continue;
                }

                string goName = r.gameObject.name;
                if (goName == "Surface" || goName == "Ground" || goName == "Base")
                {
                    continue;
                }

                list.Add(r);
            }

            obstacleRenderers = list.ToArray();
        }

        public void SetMovement(bool isMovement)
        {
            isInMovement = isMovement;

            RefreshTileColor();
        }

        public void SetAttack(bool isAttack)
        {
            isInAttack = isAttack;

            RefreshTileColor();
        }

        public void SetHoverMovement(bool isHoverMovement)
        {
            isInHoverMovement = isHoverMovement;

            RefreshTileColor();
        }

        public void SetHoverAttack(bool isHoverAttack)
        {
            isInHoverAttack = isHoverAttack;

            RefreshTileColor();
        }

        public void SetCardHighlight(bool active, Color color)
        {
            isCardHighlighted = active;
            cardHighlightColor = color;

            RefreshTileColor();
        }

        private void RefreshTileColor()
        {
            if (highlightRenderer == null)
            {
                return;
            }

            bool isVisible =
                isCardHighlighted ||
                isInMovement ||
                isInAttack ||
                isInHoverMovement ||
                isInHoverAttack;

            highlightRenderer.enabled = isVisible;
            if (!isVisible)
            {
                return;
            }

            Color color;

            if (isCardHighlighted)
            {
                color = cardHighlightColor;
            }
            else if (isInMovement)
            {
                color = movementColor;
            } 
            else if (isInAttack)
            {
                color = attackColor;
            }
            else if (isInHoverMovement)
            {
                color = hoveredMovementColor;
            }
            else if (isInHoverAttack)
            {
                color = hoveredAttackColor;
            }
            else
            {
                color = attackColor;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            highlightRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_Color", color);
            highlightRenderer.SetPropertyBlock(propertyBlock);
        }
    }
}

