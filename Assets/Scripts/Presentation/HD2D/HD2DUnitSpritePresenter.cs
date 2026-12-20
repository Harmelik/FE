using FE.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FE.Presentation
{
    /// <summary>
    /// Renders a BattleUnit as an upright HD-2D lit alpha-clip billboard sprite with
    /// 2-direction (Front/Back) x horizontal flip orientation, 4-frame Idle/Walk playback,
    /// cast shadows, acted desaturation, hit-flash, and an optional weapon-overlay socket.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HD2DUnitSpritePresenter : MonoBehaviour
    {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        private static readonly int FlipXId = Shader.PropertyToID("_FlipX");
        private static readonly int DesaturateId = Shader.PropertyToID("_Desaturate");
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");

        private static Mesh sharedUnitQuadMesh;
        private static Material sharedSpriteMaterial;

        [SerializeField, Range(0f, 25f)] private float pitchTiltDegrees = 10f;
        [SerializeField] private bool preferFrontWhenIdle = true;
        [SerializeField] private bool useDetailedArtAssets = true;
        [SerializeField] private bool enableIdleBreathingBob = true;
        [SerializeField, Min(0.1f)] private float defaultSpriteWidth = 1.08f;
        [SerializeField, Min(0.1f)] private float defaultSpriteHeight = 1.08f;
        [SerializeField, Min(0.1f)] private float detailedSpriteSize = 1.08f;
        [SerializeField, Min(0.5f)] private float defaultIdleFps = 5f;
        [SerializeField, Min(0.5f)] private float defaultWalkFps = 10f;

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private MeshRenderer weaponOverlayRenderer;
        private MaterialPropertyBlock propertyBlock;
        private MaterialPropertyBlock weaponPropertyBlock;

        private HD2DUnitSpriteSet customSet;
        private HD2DUnitSpriteFrames proceduralFrames;
        private Texture2D detailedIdleTexture;
        private BattleUnit boundUnit;
        private WeaponCategory activeWeaponCategory;
        private bool hasBoundUnit;
        private bool isLeader;
        private Faction faction;

        private Vector3 logicalFacingWorld = Vector3.forward;
        private bool currentBackView;
        private bool currentFlipX;
        private bool isMoving;
        private bool isGrayed;
        private float hitFlashTimer;
        private float hitFlashDuration = 0.18f;
        private float animTimer;
        private int lastFrameIndex = -1;
        private Texture2D lastBoundTexture;
        private Vector3 baseLocalScale = Vector3.one;
        private float baseLocalPosY;

        public bool IsUsingBackView => currentBackView;
        public bool IsFlippedX => currentFlipX;
        public Vector3 LogicalFacingWorld => logicalFacingWorld;
        public bool IsGrayed => isGrayed;
        public bool IsMoving => isMoving;
        public MeshRenderer SpriteRenderer => meshRenderer;

        public void Bind(BattleUnit unit, float footOffsetY, HD2DUnitSpriteSet spriteSetOverride = null)
        {
            if (unit == null)
            {
                return;
            }

            boundUnit = unit;
            hasBoundUnit = true;
            faction = unit.Fac;
            isLeader = unit.IsCommander || unit.IsBoss;
            activeWeaponCategory = unit.EquippedWeapon != null
                ? unit.EquippedWeapon.Category
                : WeaponCategory.Sword;
            customSet = spriteSetOverride;

            EnsureVisualComponents();

            detailedIdleTexture = (useDetailedArtAssets && (customSet == null || !customSet.HasValidIdleFrames))
                ? TryLoadDetailedUnitTexture(faction, activeWeaponCategory)
                : null;

            float width = customSet != null
                ? customSet.SpriteWidth
                : (detailedIdleTexture != null ? detailedSpriteSize : defaultSpriteWidth);
            float height = customSet != null
                ? customSet.SpriteHeight
                : (detailedIdleTexture != null ? detailedSpriteSize : defaultSpriteHeight);
            baseLocalScale = new Vector3(width, height, 1f);
            baseLocalPosY = -footOffsetY + 0.01f;
            transform.localPosition = new Vector3(0f, baseLocalPosY, 0f);
            transform.localScale = baseLocalScale;

            logicalFacingWorld = faction == Faction.Enemy ? Vector3.left : Vector3.right;

            if ((customSet == null || !customSet.HasValidIdleFrames) && detailedIdleTexture == null)
            {
                proceduralFrames = HD2DPixelArtCatalog.GetProceduralUnitSpriteFrames(
                    faction,
                    activeWeaponCategory,
                    isLeader);
            }

            ConfigureWeaponOverlaySocket();
            lastFrameIndex = -1;
            lastBoundTexture = null;
            animTimer = (unit.Id.Value % 7) * 0.13f; // Subtle idle phase offset across squad

            ApplyOrientationFromCamera(Camera.main);
            ApplyFrameAndProperties(force: true);
        }

        public void SetLogicalFacing(Vector3 worldDirection)
        {
            Vector3 flat = new Vector3(worldDirection.x, 0f, worldDirection.z);
            if (flat.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            logicalFacingWorld = flat.normalized;
            ApplyOrientationFromCamera(Camera.main);
            ApplyFrameAndProperties(force: true);
        }

        public void SetMoving(bool moving)
        {
            if (isMoving == moving)
            {
                return;
            }

            isMoving = moving;
            animTimer = 0f;
            lastFrameIndex = -1;
            ApplyFrameAndProperties(force: true);
        }

        public void SetGrayed(bool grayed)
        {
            if (isGrayed == grayed)
            {
                return;
            }

            isGrayed = grayed;
            ApplyFrameAndProperties(force: true);
        }

        public void TriggerHitFlash(float duration = 0.18f)
        {
            hitFlashDuration = Mathf.Max(0.05f, duration);
            hitFlashTimer = hitFlashDuration;
            ApplyFrameAndProperties(force: true);
        }

        public void RefreshWeaponVisual(WeaponCategory category)
        {
            if (!hasBoundUnit || activeWeaponCategory == category)
            {
                return;
            }

            activeWeaponCategory = category;
            if (customSet == null || !customSet.HasValidIdleFrames)
            {
                detailedIdleTexture = useDetailedArtAssets
                    ? TryLoadDetailedUnitTexture(faction, activeWeaponCategory)
                    : null;
                if (detailedIdleTexture != null)
                {
                    baseLocalScale = new Vector3(detailedSpriteSize, detailedSpriteSize, 1f);
                    transform.localScale = baseLocalScale;
                }
                else
                {
                    proceduralFrames = HD2DPixelArtCatalog.GetProceduralUnitSpriteFrames(
                        faction,
                        activeWeaponCategory,
                        isLeader);
                }

                lastFrameIndex = -1;
                lastBoundTexture = null;
                ApplyFrameAndProperties(force: true);
            }
        }

        public void ResetScale()
        {
            transform.localScale = baseLocalScale;
            Vector3 p = transform.localPosition;
            p.y = baseLocalPosY;
            transform.localPosition = p;
        }

        public void ApplyOrientationFromCamera(Camera cam)
        {
            if (cam == null)
            {
                return;
            }

            Vector3 camForward = cam.transform.forward;
            Vector3 flatForward = new Vector3(camForward.x, 0f, camForward.z);
            if (flatForward.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            flatForward.Normalize();
            transform.rotation =
                Quaternion.LookRotation(flatForward, Vector3.up) *
                Quaternion.Euler(-pitchTiltDegrees, 0f, 0f);

            bool prevBack = currentBackView;
            bool prevFlip = currentFlipX;
            HD2DUnitBillboardLogic.ResolveSpriteOrientation(
                logicalFacingWorld,
                flatForward,
                currentFlipX,
                out currentBackView,
                out currentFlipX);

            if (preferFrontWhenIdle && !isMoving)
            {
                currentBackView = false;
            }

            if (prevBack != currentBackView || prevFlip != currentFlipX)
            {
                lastFrameIndex = -1;
            }
        }

        private void LateUpdate()
        {
            if (!hasBoundUnit || meshRenderer == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            animTimer += dt;

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer = Mathf.Max(0f, hitFlashTimer - dt);
            }

            ApplyOrientationFromCamera(Camera.main);
            ApplyFrameAndProperties(force: false);
            UpdateMicroMotion();
        }

        private void UpdateMicroMotion()
        {
            if (detailedIdleTexture == null || !enableIdleBreathingBob)
            {
                return;
            }

            float breathScaleY = isMoving
                ? 1f + Mathf.Sin(animTimer * 14f) * 0.04f
                : 1f + Mathf.Sin(animTimer * 4.2f) * 0.018f;
            float hopY = isMoving
                ? Mathf.Abs(Mathf.Sin(animTimer * 14f)) * 0.08f
                : 0f;

            transform.localScale = new Vector3(baseLocalScale.x, baseLocalScale.y * breathScaleY, baseLocalScale.z);
            Vector3 p = transform.localPosition;
            p.y = baseLocalPosY + hopY;
            transform.localPosition = p;
        }

        private static Texture2D TryLoadDetailedUnitTexture(Faction unitFaction, WeaponCategory weapon)
        {
#if UNITY_EDITOR
            string fileName;
            if (unitFaction == Faction.Enemy)
            {
                fileName = "sprite_unit_enemy_warrior.png";
            }
            else if (weapon == WeaponCategory.Bow || weapon == WeaponCategory.Axe)
            {
                fileName = "sprite_unit_player_archer.png";
            }
            else if (weapon == WeaponCategory.Tome)
            {
                fileName = "sprite_unit_player_mage.png";
            }
            else
            {
                fileName = "sprite_unit_player_knight.png";
            }

            string path = $"Assets/_Project/Art/HD2D/Units/{fileName}";
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(path);
#else
            return null;
#endif
        }

        private void ApplyFrameAndProperties(bool force)
        {
            if (meshRenderer == null)
            {
                return;
            }

            if (detailedIdleTexture != null)
            {
                if (!force &&
                    lastFrameIndex == 0 &&
                    ReferenceEquals(detailedIdleTexture, lastBoundTexture) &&
                    hitFlashTimer <= 0f)
                {
                    return;
                }

                lastFrameIndex = 0;
                lastBoundTexture = detailedIdleTexture;
                ApplyPropertyBlockForTexture(detailedIdleTexture);
                return;
            }

            Texture2D[] frames = SelectActiveFrameArray();
            if (frames == null || frames.Length == 0)
            {
                return;
            }

            float fps = isMoving
                ? (customSet != null ? customSet.WalkFps : defaultWalkFps)
                : (customSet != null ? customSet.IdleFps : defaultIdleFps);
            int frameIdx = Mathf.FloorToInt(animTimer * fps) % frames.Length;
            Texture2D tex = frames[frameIdx];
            if (tex == null)
            {
                return;
            }

            if (!force &&
                frameIdx == lastFrameIndex &&
                ReferenceEquals(tex, lastBoundTexture) &&
                hitFlashTimer <= 0f)
            {
                return;
            }

            lastFrameIndex = frameIdx;
            lastBoundTexture = tex;
            ApplyPropertyBlockForTexture(tex);
        }

        private void ApplyPropertyBlockForTexture(Texture2D tex)
        {
            float flash = hitFlashTimer > 0f ? (hitFlashTimer / hitFlashDuration) : 0f;
            float desat = isGrayed ? 0.85f : 0f;
            float flip = currentFlipX ? 1f : 0f;

            propertyBlock ??= new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetTexture(MainTexId, tex);
            propertyBlock.SetFloat(FlipXId, flip);
            propertyBlock.SetFloat(DesaturateId, desat);
            propertyBlock.SetFloat(HitFlashId, flash);

            if (customSet != null)
            {
                Texture2D normal = currentBackView ? customSet.BackNormalMap : customSet.FrontNormalMap;
                if (normal != null)
                {
                    propertyBlock.SetTexture(BumpMapId, normal);
                }
            }

            meshRenderer.SetPropertyBlock(propertyBlock);

            if (weaponOverlayRenderer != null && weaponOverlayRenderer.enabled)
            {
                weaponPropertyBlock ??= new MaterialPropertyBlock();
                weaponOverlayRenderer.GetPropertyBlock(weaponPropertyBlock);
                weaponPropertyBlock.SetFloat(FlipXId, flip);
                weaponPropertyBlock.SetFloat(DesaturateId, desat);
                weaponPropertyBlock.SetFloat(HitFlashId, flash);
                weaponOverlayRenderer.SetPropertyBlock(weaponPropertyBlock);
            }
        }

        private Texture2D[] SelectActiveFrameArray()
        {
            if (customSet != null && customSet.HasValidIdleFrames)
            {
                if (currentBackView)
                {
                    if (isMoving && customSet.BackWalkFrames != null && customSet.BackWalkFrames.Length > 0)
                        return customSet.BackWalkFrames;
                    if (customSet.BackIdleFrames != null && customSet.BackIdleFrames.Length > 0)
                        return customSet.BackIdleFrames;
                }

                if (isMoving && customSet.FrontWalkFrames != null && customSet.FrontWalkFrames.Length > 0)
                    return customSet.FrontWalkFrames;
                return customSet.FrontIdleFrames;
            }

            if (currentBackView)
            {
                return isMoving ? proceduralFrames.BackWalk : proceduralFrames.BackIdle;
            }

            return isMoving ? proceduralFrames.FrontWalk : proceduralFrames.FrontIdle;
        }

        private void EnsureVisualComponents()
        {
            if (meshFilter == null)
            {
                meshFilter = GetComponent<MeshFilter>();
                if (meshFilter == null)
                {
                    meshFilter = gameObject.AddComponent<MeshFilter>();
                }
            }

            if (meshRenderer == null)
            {
                meshRenderer = GetComponent<MeshRenderer>();
                if (meshRenderer == null)
                {
                    meshRenderer = gameObject.AddComponent<MeshRenderer>();
                }
            }

            meshFilter.sharedMesh = GetOrCreateUnitQuadMesh();
            meshRenderer.sharedMaterial = GetOrCreateSpriteMaterial();
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            meshRenderer.receiveShadows = true;
            meshRenderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private void ConfigureWeaponOverlaySocket()
        {
            bool hasOverlay = customSet != null && customSet.WeaponOverlayTexture != null;
            if (!hasOverlay)
            {
                if (weaponOverlayRenderer != null)
                {
                    weaponOverlayRenderer.enabled = false;
                }
                return;
            }

            if (weaponOverlayRenderer == null)
            {
                Transform existing = transform.Find("WeaponOverlaySocket");
                GameObject overlayGo;
                if (existing != null)
                {
                    overlayGo = existing.gameObject;
                }
                else
                {
                    overlayGo = new GameObject("WeaponOverlaySocket");
                    overlayGo.transform.SetParent(transform, false);
                    overlayGo.AddComponent<MeshFilter>().sharedMesh = GetOrCreateUnitQuadMesh();
                    overlayGo.AddComponent<MeshRenderer>().sharedMaterial = GetOrCreateSpriteMaterial();
                }

                weaponOverlayRenderer = overlayGo.GetComponent<MeshRenderer>();
                weaponOverlayRenderer.shadowCastingMode = ShadowCastingMode.On;
                weaponOverlayRenderer.receiveShadows = true;
            }

            Vector2 offset = customSet.WeaponSocketOffset;
            weaponOverlayRenderer.transform.localPosition = new Vector3(offset.x, offset.y, -0.02f);
            weaponOverlayRenderer.transform.localScale = new Vector3(0.55f, 0.55f, 1f);
            weaponPropertyBlock ??= new MaterialPropertyBlock();
            weaponOverlayRenderer.GetPropertyBlock(weaponPropertyBlock);
            weaponPropertyBlock.SetTexture(MainTexId, customSet.WeaponOverlayTexture);
            weaponOverlayRenderer.SetPropertyBlock(weaponPropertyBlock);
            weaponOverlayRenderer.enabled = true;
        }

        private static Mesh GetOrCreateUnitQuadMesh()
        {
            if (sharedUnitQuadMesh != null)
            {
                return sharedUnitQuadMesh;
            }

            var mesh = new Mesh
            {
                name = "FE_HD2D_UnitQuadBottomPivot"
            };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, 0f),
                new Vector3(-0.5f, 1f, 0f),
                new Vector3( 0.5f, 1f, 0f),
                new Vector3( 0.5f, 0f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f)
            };
            mesh.normals = new[]
            {
                Vector3.back,
                Vector3.back,
                Vector3.back,
                Vector3.back
            };
            mesh.tangents = new[]
            {
                new Vector4(1f, 0f, 0f, -1f),
                new Vector4(1f, 0f, 0f, -1f),
                new Vector4(1f, 0f, 0f, -1f),
                new Vector4(1f, 0f, 0f, -1f)
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            sharedUnitQuadMesh = mesh;
            return sharedUnitQuadMesh;
        }

        private static Material GetOrCreateSpriteMaterial()
        {
            if (sharedSpriteMaterial != null)
            {
                return sharedSpriteMaterial;
            }

            Shader shader = Shader.Find("FE/HD2DUnitSpriteLit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            sharedSpriteMaterial = new Material(shader)
            {
                name = "FE_HD2D_UnitSpriteLit_Shared"
            };
            return sharedSpriteMaterial;
        }
    }
}
