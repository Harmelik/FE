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

        private static Material cachedDangerZoneMaterial;
        private static Material cachedFramedTileMaterial;
        private static Material cachedFlatFillMaterial;
        private static readonly Material[] cachedPerimeterBorderMaterials = new Material[16];

        private bool isInMovement;
        private bool isInAttack;
        private bool isInHoverMovement;
        private bool isInHoverAttack;
        private bool isInPreviewAttack;
        private bool isCardHighlighted;
        private bool isInDangerZone;
        private int movementBorderMask;
        private int hoverMovementBorderMask;
        private Color cardHighlightColor;
        private MaterialPropertyBlock propertyBlock;
        private MaterialPropertyBlock previewAttackPropertyBlock;
        private MaterialPropertyBlock perimeterBorderPropertyBlock;
        private MeshRenderer[] obstacleRenderers;
        private MeshRenderer dangerZoneRenderer;
        private MeshRenderer previewAttackOverlayRenderer;
        private MeshRenderer perimeterBorderRenderer;
        private float currentFadeAlpha = 1f;
        private MaterialPropertyBlock fadePropertyBlock;

        public float SurfaceHeight => surfaceHeight;
        public bool IsInDangerZone => isInDangerZone;
        public bool IsInMovement => isInMovement;
        public bool IsInAttack => isInAttack;
        public bool IsInPreviewAttack => isInPreviewAttack;
        public int ActiveMovementBorderMask { get; private set; }
        public MeshRenderer HighlightRenderer => highlightRenderer;

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
            fadePropertyBlock = new MaterialPropertyBlock();
            EnsureFramedHighlightMaterial();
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
                if (r == null ||
                    ReferenceEquals(r, highlightRenderer) ||
                    ReferenceEquals(r, dangerZoneRenderer))
                {
                    continue;
                }

                string goName = r.gameObject.name;
                if (goName == "Surface" ||
                    goName == "Ground" ||
                    goName == "Base" ||
                    goName == "DangerZoneOverlay" ||
                    goName == "PreviewAttackOverlay" ||
                    goName == "PerimeterBorderOverlay")
                {
                    continue;
                }

                list.Add(r);
            }

            obstacleRenderers = list.ToArray();
        }

        public void SetMovement(bool isMovement, int outerBorderMask = 0)
        {
            isInMovement = isMovement;
            movementBorderMask = isMovement ? (outerBorderMask & 0xF) : 0;

            RefreshTileColor();
        }

        public void SetAttack(bool isAttack)
        {
            isInAttack = isAttack;

            RefreshTileColor();
        }

        public void SetHoverMovement(bool isHoverMovement, int outerBorderMask = 0)
        {
            isInHoverMovement = isHoverMovement;
            hoverMovementBorderMask = isHoverMovement ? (outerBorderMask & 0xF) : 0;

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

        public void SetPreviewAttack(bool active)
        {
            isInPreviewAttack = active;
            if (highlightRenderer == null)
            {
                return;
            }

            if (!active)
            {
                if (previewAttackOverlayRenderer != null)
                {
                    previewAttackOverlayRenderer.enabled = false;
                }

                return;
            }

            EnsurePreviewAttackOverlay();
            if (previewAttackOverlayRenderer != null)
            {
                previewAttackPropertyBlock ??= new MaterialPropertyBlock();
                previewAttackOverlayRenderer.GetPropertyBlock(previewAttackPropertyBlock);
                previewAttackPropertyBlock.SetColor("_Color", new Color(0.98f, 0.34f, 0.38f, 0.90f));
                previewAttackOverlayRenderer.SetPropertyBlock(previewAttackPropertyBlock);
                previewAttackOverlayRenderer.enabled = true;
            }
        }

        private void EnsureFramedHighlightMaterial()
        {
            if (highlightRenderer == null)
            {
                return;
            }

            Material mat = GetFramedTileMaterial();
            if (mat != null)
            {
                highlightRenderer.sharedMaterial = mat;
            }
        }

        private void EnsurePreviewAttackOverlay()
        {
            if (previewAttackOverlayRenderer != null)
            {
                return;
            }

            Transform existing = transform.Find("PreviewAttackOverlay");
            if (existing != null)
            {
                previewAttackOverlayRenderer = existing.GetComponent<MeshRenderer>();
                if (previewAttackOverlayRenderer != null)
                {
                    return;
                }
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "PreviewAttackOverlay";
            quad.layer = gameObject.layer;

            Collider quadCollider = quad.GetComponent<Collider>();
            if (quadCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(quadCollider);
                }
                else
                {
                    DestroyImmediate(quadCollider);
                }
            }

            Transform quadTransform = quad.transform;
            quadTransform.SetParent(transform, false);
            quadTransform.localPosition = highlightRenderer.transform.localPosition + Vector3.up * 0.005f;
            quadTransform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quadTransform.localScale = new Vector3(0.97f, 0.97f, 1f);

            previewAttackOverlayRenderer = quad.GetComponent<MeshRenderer>();
            if (previewAttackOverlayRenderer != null)
            {
                previewAttackOverlayRenderer.sharedMaterial = GetFramedTileMaterial();
                previewAttackOverlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                previewAttackOverlayRenderer.receiveShadows = false;
                previewAttackOverlayRenderer.enabled = false;
            }
        }

        public static Material GetFramedTileMaterial()
        {
            if (cachedFramedTileMaterial != null)
            {
                return cachedFramedTileMaterial;
            }

            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "FE_FramedHighlightTile",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edgeDist = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    float alpha;
                    float brightness;
                    if (edgeDist < 3)
                    {
                        alpha = 0.96f;
                        brightness = 1f;
                    }
                    else if (edgeDist < 5)
                    {
                        alpha = 0.56f;
                        brightness = 0.95f;
                    }
                    else
                    {
                        alpha = 0.27f;
                        brightness = 0.88f;
                    }

                    texture.SetPixel(x, y, new Color(brightness, brightness, brightness, alpha));
                }
            }

            texture.Apply();

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Transparent");
            }

            cachedFramedTileMaterial = new Material(shader)
            {
                name = "FE_FramedHighlightMat",
                mainTexture = texture
            };
            if (cachedFramedTileMaterial.HasProperty("_Color"))
            {
                cachedFramedTileMaterial.SetColor("_Color", Color.white);
            }

            return cachedFramedTileMaterial;
        }

        public static Material GetFlatFillTileMaterial()
        {
            if (cachedFlatFillMaterial != null)
            {
                return cachedFlatFillMaterial;
            }

            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, mipChain: false)
            {
                name = "FE_FlatFillTile",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    texture.SetPixel(x, y, Color.white);
                }
            }

            texture.Apply();

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Transparent");
            }

            cachedFlatFillMaterial = new Material(shader)
            {
                name = "FE_FlatFillTileMat",
                mainTexture = texture
            };
            if (cachedFlatFillMaterial.HasProperty("_Color"))
            {
                cachedFlatFillMaterial.SetColor("_Color", Color.white);
            }

            return cachedFlatFillMaterial;
        }

        public static Material GetPerimeterBorderMaterial(int edgeMask)
        {
            int mask = edgeMask & 0xF;
            if (cachedPerimeterBorderMaterials[mask] != null)
            {
                return cachedPerimeterBorderMaterials[mask];
            }

            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "FE_PerimeterBorder_" + mask,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            bool north = (mask & 1) != 0;
            bool east = (mask & 2) != 0;
            bool south = (mask & 4) != 0;
            bool west = (mask & 8) != 0;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int minEdgeDist = int.MaxValue;
                    if (north) minEdgeDist = Mathf.Min(minEdgeDist, size - 1 - y);
                    if (east) minEdgeDist = Mathf.Min(minEdgeDist, size - 1 - x);
                    if (south) minEdgeDist = Mathf.Min(minEdgeDist, y);
                    if (west) minEdgeDist = Mathf.Min(minEdgeDist, x);

                    float alpha;
                    if (minEdgeDist < 4)
                    {
                        alpha = 0.98f;
                    }
                    else if (minEdgeDist < 6)
                    {
                        alpha = 0.48f;
                    }
                    else
                    {
                        alpha = 0f;
                    }

                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Transparent");
            }

            var mat = new Material(shader)
            {
                name = "FE_PerimeterBorderMat_" + mask,
                mainTexture = texture
            };
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", Color.white);
            }

            cachedPerimeterBorderMaterials[mask] = mat;
            return mat;
        }

        private void EnsurePerimeterBorderOverlay()
        {
            if (perimeterBorderRenderer != null)
            {
                return;
            }

            Transform existing = transform.Find("PerimeterBorderOverlay");
            if (existing != null)
            {
                perimeterBorderRenderer = existing.GetComponent<MeshRenderer>();
                if (perimeterBorderRenderer != null)
                {
                    return;
                }
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "PerimeterBorderOverlay";
            quad.layer = gameObject.layer;

            Collider quadCollider = quad.GetComponent<Collider>();
            if (quadCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(quadCollider);
                }
                else
                {
                    DestroyImmediate(quadCollider);
                }
            }

            Transform quadTransform = quad.transform;
            quadTransform.SetParent(transform, false);
            quadTransform.localPosition = highlightRenderer.transform.localPosition + Vector3.up * 0.003f;
            quadTransform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quadTransform.localScale = new Vector3(0.98f, 0.98f, 1f);

            perimeterBorderRenderer = quad.GetComponent<MeshRenderer>();
            if (perimeterBorderRenderer != null)
            {
                perimeterBorderRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                perimeterBorderRenderer.receiveShadows = false;
                perimeterBorderRenderer.enabled = false;
            }
        }

        public void SetDangerZone(bool active)
        {
            isInDangerZone = active;
            if (highlightRenderer == null)
            {
                return;
            }

            if (!active)
            {
                if (dangerZoneRenderer != null)
                {
                    dangerZoneRenderer.enabled = false;
                }

                return;
            }

            EnsureDangerZoneOverlay();
            if (dangerZoneRenderer != null)
            {
                dangerZoneRenderer.enabled = true;
            }
        }

        private void EnsureDangerZoneOverlay()
        {
            if (dangerZoneRenderer != null)
            {
                return;
            }

            Transform existing = transform.Find("DangerZoneOverlay");
            if (existing != null)
            {
                dangerZoneRenderer = existing.GetComponent<MeshRenderer>();
                if (dangerZoneRenderer != null)
                {
                    return;
                }
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "DangerZoneOverlay";
            quad.layer = gameObject.layer;

            Collider quadCollider = quad.GetComponent<Collider>();
            if (quadCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(quadCollider);
                }
                else
                {
                    DestroyImmediate(quadCollider);
                }
            }

            Transform quadTransform = quad.transform;
            quadTransform.SetParent(transform, false);
            quadTransform.localPosition = highlightRenderer.transform.localPosition + Vector3.up * 0.006f;
            quadTransform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quadTransform.localScale = new Vector3(0.96f, 0.96f, 1f);

            dangerZoneRenderer = quad.GetComponent<MeshRenderer>();
            if (dangerZoneRenderer != null)
            {
                dangerZoneRenderer.sharedMaterial = GetDangerZoneMaterial();
                dangerZoneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                dangerZoneRenderer.receiveShadows = false;
                dangerZoneRenderer.enabled = false;
            }
        }

        private static Material GetDangerZoneMaterial()
        {
            if (cachedDangerZoneMaterial != null)
            {
                return cachedDangerZoneMaterial;
            }

            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "FE_DangerZoneTile",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color outerBorder = new Color(0.96f, 0.64f, 0.93f, 0.94f);
            Color innerGlow = new Color(0.85f, 0.31f, 0.78f, 0.62f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edgeDist = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    Color pixel;
                    if (edgeDist < 3)
                    {
                        pixel = outerBorder;
                    }
                    else if (edgeDist < 5)
                    {
                        pixel = innerGlow;
                    }
                    else
                    {
                        // Subtle 45-degree diagonal hatching inside deep translucent magenta fill
                        int stripe = ((x + y) % 16);
                        float sheen = stripe < 2 ? 0.08f : 0f;
                        pixel = new Color(0.63f, 0.12f, 0.55f, 0.34f + sheen);
                    }

                    texture.SetPixel(x, y, pixel);
                }
            }

            texture.Apply();

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Transparent");
            }

            cachedDangerZoneMaterial = new Material(shader)
            {
                name = "FE_DangerZoneMat",
                mainTexture = texture
            };
            if (cachedDangerZoneMaterial.HasProperty("_Color"))
            {
                cachedDangerZoneMaterial.SetColor("_Color", Color.white);
            }

            return cachedDangerZoneMaterial;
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
                ActiveMovementBorderMask = 0;
                if (perimeterBorderRenderer != null)
                {
                    perimeterBorderRenderer.enabled = false;
                }

                return;
            }

            Color color;
            Material highlightMat;
            int activeBorderMask = 0;
            Color borderColor = default;

            if (isCardHighlighted)
            {
                color = cardHighlightColor;
                highlightMat = GetFramedTileMaterial();
            }
            else if (isInMovement)
            {
                color = new Color(0.26f, 0.58f, 0.98f, 0.30f);
                highlightMat = GetFlatFillTileMaterial();
                activeBorderMask = movementBorderMask;
                borderColor = new Color(0.48f, 0.84f, 1.0f, 0.98f);
            }
            else if (isInAttack)
            {
                color = new Color(0.98f, 0.34f, 0.38f, 0.92f);
                highlightMat = GetFramedTileMaterial();
            }
            else if (isInHoverMovement)
            {
                color = new Color(0.38f, 0.72f, 1.0f, 0.24f);
                highlightMat = GetFlatFillTileMaterial();
                activeBorderMask = hoverMovementBorderMask;
                borderColor = new Color(0.58f, 0.88f, 1.0f, 0.84f);
            }
            else if (isInHoverAttack)
            {
                color = new Color(0.98f, 0.44f, 0.48f, 0.80f);
                highlightMat = GetFramedTileMaterial();
            }
            else
            {
                color = new Color(0.98f, 0.34f, 0.38f, 0.92f);
                highlightMat = GetFramedTileMaterial();
            }

            if (highlightMat != null)
            {
                highlightRenderer.sharedMaterial = highlightMat;
            }

            propertyBlock ??= new MaterialPropertyBlock();
            highlightRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_Color", color);
            highlightRenderer.SetPropertyBlock(propertyBlock);

            ActiveMovementBorderMask = activeBorderMask;
            if (activeBorderMask != 0)
            {
                EnsurePerimeterBorderOverlay();
                if (perimeterBorderRenderer != null)
                {
                    perimeterBorderRenderer.sharedMaterial = GetPerimeterBorderMaterial(activeBorderMask);
                    perimeterBorderPropertyBlock ??= new MaterialPropertyBlock();
                    perimeterBorderRenderer.GetPropertyBlock(perimeterBorderPropertyBlock);
                    perimeterBorderPropertyBlock.SetColor("_Color", borderColor);
                    perimeterBorderRenderer.SetPropertyBlock(perimeterBorderPropertyBlock);
                    perimeterBorderRenderer.enabled = true;
                }
            }
            else if (perimeterBorderRenderer != null)
            {
                perimeterBorderRenderer.enabled = false;
            }
        }
    }
}

