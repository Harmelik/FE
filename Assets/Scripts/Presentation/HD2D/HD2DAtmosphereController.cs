using System;
using System.Collections.Generic;
using FE.Core;
using UnityEngine;
using UnityEngine.Rendering;
#if FE_URP_ENABLED
using UnityEngine.Rendering.Universal;
#endif

namespace FE.Presentation
{
    /// <summary>
    /// Configures the HD-2D diorama lighting, ambient fog, runtime fallback pixel terrain
    /// textures/normal maps, and (when URP is active) Global Volume post-processing with
    /// camera-distance-linked Bokeh tilt-shift Depth of Field.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HD2DAtmosphereController : MonoBehaviour
    {
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Lighting & Mood")]
        [SerializeField] private bool applyDioramaLighting = true;
        [SerializeField] private Color sunColor = new Color(1.0f, 0.94f, 0.82f, 1f);
        [SerializeField, Min(0f)] private float sunIntensity = 1.38f;
        [SerializeField] private Vector3 sunEulerAngles = new Vector3(42f, -38f, 0f);
        [SerializeField] private Color ambientSkyColor = new Color(0.50f, 0.60f, 0.78f, 1f);
        [SerializeField] private Color ambientEquatorColor = new Color(0.46f, 0.44f, 0.42f, 1f);
        [SerializeField] private Color ambientGroundColor = new Color(0.20f, 0.22f, 0.28f, 1f);
        [SerializeField] private Color backgroundAndFogColor = new Color(0.18f, 0.21f, 0.26f, 1f);
        [SerializeField, Min(0f)] private float fogDensity = 0.009f;

        [Header("Dynamic Tilt-Shift DoF")]
        [SerializeField] private bool enableDynamicDoF = true;
        [SerializeField, Range(10f, 150f)] private float dofFocalLength = 52f;
        [SerializeField, Range(1.4f, 16f)] private float dofGameplayAperture = 4.6f;
        [SerializeField, Range(4f, 32f)] private float dofOverviewAperture = 14f;
        [SerializeField, Range(3, 9)] private int dofBladeCount = 5;

        [Header("Optional Pre-Baked Volume Profile")]
        [SerializeField] private VolumeProfile volumeProfileAsset;

        private BattleCameraController cameraController;
        private GridMapView gridMapView;
        private Camera mainCamera;
        private readonly Dictionary<string, Material> runtimeTerrainMaterialCache = new();
        private bool isInitialized;

#if FE_URP_ENABLED
        private Volume globalVolume;
        private DepthOfField activeDoF;
#endif

        public void Init(BattleCameraController camController, GridMapView mapView, Camera targetCamera = null)
        {
            if (gridMapView != null)
            {
                gridMapView.MapVisualsRefreshed -= OnMapVisualsRefreshed;
            }

            cameraController = camController;
            gridMapView = mapView;
            mainCamera = targetCamera != null ? targetCamera : Camera.main;

            if (applyDioramaLighting)
            {
                ApplyDioramaLighting();
            }

            ApplyPixelTexturesToCurrentMap();

            if (gridMapView != null)
            {
                gridMapView.MapVisualsRefreshed += OnMapVisualsRefreshed;
            }

#if FE_URP_ENABLED
            ConfigureUrpCameraAndVolume();
#endif
            isInitialized = true;
            SyncDepthOfField();
        }

        private void OnDestroy()
        {
            if (gridMapView != null)
            {
                gridMapView.MapVisualsRefreshed -= OnMapVisualsRefreshed;
            }
        }

        private void OnMapVisualsRefreshed(BattleMap _)
        {
            ApplyPixelTexturesToCurrentMap();
        }

        private void LateUpdate()
        {
            if (!isInitialized)
            {
                return;
            }

            SyncDepthOfField();
        }

        private void ApplyDioramaLighting()
        {
            Light sunLight = FindDirectionalLight();
            if (sunLight != null)
            {
                sunLight.color = sunColor;
                sunLight.intensity = sunIntensity;
                sunLight.shadows = LightShadows.Soft;
                sunLight.shadowStrength = 0.78f;
                sunLight.transform.rotation = Quaternion.Euler(sunEulerAngles);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambientSkyColor;
            RenderSettings.ambientEquatorColor = ambientEquatorColor;
            RenderSettings.ambientGroundColor = ambientGroundColor;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = backgroundAndFogColor;
            RenderSettings.fogDensity = fogDensity;

            if (mainCamera != null)
            {
                mainCamera.clearFlags = CameraClearFlags.SolidColor;
                mainCamera.backgroundColor = backgroundAndFogColor;
            }
        }

        private void ApplyPixelTexturesToCurrentMap()
        {
            if (gridMapView == null)
            {
                return;
            }

            GridTileView[] tiles = gridMapView.GetComponentsInChildren<GridTileView>(true);
            for (int i = 0; i < tiles.Length; i++)
            {
                GridTileView tile = tiles[i];
                if (tile == null)
                {
                    continue;
                }

                TerrainType terrainType = ParseTerrainTypeFromTileName(tile.name);
                MeshRenderer[] renderers = tile.GetComponentsInChildren<MeshRenderer>(true);
                for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
                {
                    MeshRenderer renderer = renderers[rIdx];
                    if (renderer == null || ReferenceEquals(renderer, tile.HighlightRenderer))
                    {
                        continue;
                    }

                    string goName = renderer.gameObject.name;
                    if (goName == "DangerZoneOverlay" ||
                        goName == "PreviewAttackOverlay" ||
                        goName == "PerimeterBorderOverlay")
                    {
                        continue;
                    }

                    Material shared = renderer.sharedMaterial;
                    if (shared == null)
                    {
                        continue;
                    }

                    // Keep authored textures intact if already assigned by Editor setup tool.
                    if (shared.HasProperty(MainTexId) && shared.GetTexture(MainTexId) != null)
                    {
                        continue;
                    }

                    Material texturedMat = ResolveTexturedMaterial(terrainType, goName, shared.name);
                    if (texturedMat != null)
                    {
                        renderer.sharedMaterial = texturedMat;
                    }
                }
            }
        }

        private Material ResolveTexturedMaterial(TerrainType terrainType, string rendererGoName, string sharedMatName)
        {
            string cacheKey;
            Texture2D albedo;
            Texture2D normalMap;
            Color emission = Color.black;
            float smoothness = 0.16f;

            if (sharedMatName.IndexOf("Trunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rendererGoName.IndexOf("Trunk", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                cacheKey = "Trunk";
                HD2DPixelArtCatalog.GetTreeTrunkTextures(out albedo, out normalMap);
                smoothness = 0.12f;
            }
            else if (terrainType == TerrainType.Forest &&
                     rendererGoName != "Ground" &&
                     rendererGoName != "Surface" &&
                     rendererGoName != "Base")
            {
                cacheKey = "TreeCanopy";
                HD2DPixelArtCatalog.GetTreeCanopyTextures(out albedo, out normalMap);
                smoothness = 0.14f;
            }
            else
            {
                cacheKey = $"Terrain_{terrainType}";
                HD2DPixelArtCatalog.GetTerrainTextures(terrainType, out albedo, out normalMap);
                if (terrainType == TerrainType.EmpowermentArray)
                {
                    emission = new Color(0.22f, 0.72f, 0.85f, 1f);
                    smoothness = 0.35f;
                }
            }

            if (runtimeTerrainMaterialCache.TryGetValue(cacheKey, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader shader = Shader.Find("FE/BattleTerrainDitherFade");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            }

            var mat = new Material(shader)
            {
                name = $"FE_Runtime_{cacheKey}"
            };

            if (mat.HasProperty(MainTexId)) mat.SetTexture(MainTexId, albedo);
            if (mat.HasProperty(BumpMapId)) mat.SetTexture(BumpMapId, normalMap);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, Color.white);
            if (mat.HasProperty(GlossinessId)) mat.SetFloat(GlossinessId, smoothness);
            if (mat.HasProperty(EmissionColorId)) mat.SetColor(EmissionColorId, emission);

            runtimeTerrainMaterialCache[cacheKey] = mat;
            return mat;
        }

        private static TerrainType ParseTerrainTypeFromTileName(string tileName)
        {
            if (string.IsNullOrEmpty(tileName))
            {
                return TerrainType.Plain;
            }

            int lastUnderscore = tileName.LastIndexOf('_');
            if (lastUnderscore >= 0 && lastUnderscore + 1 < tileName.Length)
            {
                string suffix = tileName.Substring(lastUnderscore + 1);
                if (Enum.TryParse(suffix, ignoreCase: true, out TerrainType parsed))
                {
                    return parsed;
                }
            }

            return TerrainType.Plain;
        }

        private static Light FindDirectionalLight()
        {
            if (RenderSettings.sun != null)
            {
                return RenderSettings.sun;
            }

            Light[] lights = FindObjectsOfType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    return lights[i];
                }
            }

            return null;
        }

#if FE_URP_ENABLED
        private void ConfigureUrpCameraAndVolume()
        {
            if (mainCamera != null)
            {
                if (!mainCamera.TryGetComponent(out UniversalAdditionalCameraData camData))
                {
                    camData = mainCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
                }

                camData.renderPostProcessing = true;
                // Keep pixels razor sharp by relying on URP MSAA rather than temporal/FXAA blur.
                camData.antialiasing = AntialiasingMode.None;
                if ((camData.volumeLayerMask & (1 << 0)) == 0)
                {
                    camData.volumeLayerMask |= 1 << 0;
                }
            }

            globalVolume = FindExistingGlobalVolume();
            if (globalVolume == null)
            {
                var volGo = new GameObject("HD2D_GlobalVolume");
                volGo.layer = 0;
                volGo.transform.SetParent(transform, false);
                globalVolume = volGo.AddComponent<Volume>();
                globalVolume.isGlobal = true;
                globalVolume.priority = 10f;
            }

            if (volumeProfileAsset != null && globalVolume.sharedProfile == null)
            {
                globalVolume.sharedProfile = volumeProfileAsset;
            }

            // Instantiate runtime profile clone when mutating focus distance dynamically so disk assets stay clean.
            VolumeProfile profile = globalVolume.profile;
            EnsureDefaultOverrides(profile);
            profile.TryGet(out activeDoF);
        }

        private static Volume FindExistingGlobalVolume()
        {
            Volume[] volumes = FindObjectsOfType<Volume>();
            for (int i = 0; i < volumes.Length; i++)
            {
                if (volumes[i] != null && volumes[i].isGlobal)
                {
                    return volumes[i];
                }
            }

            return null;
        }

        private void EnsureDefaultOverrides(VolumeProfile profile)
        {
            if (!profile.Has<Tonemapping>())
            {
                var tone = profile.Add<Tonemapping>(overrides: false);
                tone.mode.overrideState = true;
                tone.mode.value = TonemappingMode.ACES;
            }

            if (!profile.Has<Bloom>())
            {
                var bloom = profile.Add<Bloom>(overrides: false);
                bloom.threshold.overrideState = true;
                bloom.threshold.value = 1.08f;
                bloom.intensity.overrideState = true;
                bloom.intensity.value = 0.32f;
                bloom.scatter.overrideState = true;
                bloom.scatter.value = 0.62f;
            }

            if (!profile.Has<ColorAdjustments>())
            {
                var color = profile.Add<ColorAdjustments>(overrides: false);
                color.postExposure.overrideState = true;
                color.postExposure.value = 0.10f;
                color.contrast.overrideState = true;
                color.contrast.value = 12f;
                color.saturation.overrideState = true;
                color.saturation.value = 10f;
            }

            if (!profile.Has<SplitToning>())
            {
                var split = profile.Add<SplitToning>(overrides: false);
                split.highlights.overrideState = true;
                split.highlights.value = new Color(1.0f, 0.90f, 0.72f, 1f);
                split.shadows.overrideState = true;
                split.shadows.value = new Color(0.55f, 0.66f, 0.86f, 1f);
                split.balance.overrideState = true;
                split.balance.value = -12f;
            }

            if (!profile.Has<Vignette>())
            {
                var vignette = profile.Add<Vignette>(overrides: false);
                vignette.intensity.overrideState = true;
                vignette.intensity.value = 0.22f;
                vignette.smoothness.overrideState = true;
                vignette.smoothness.value = 0.45f;
            }

            if (!profile.Has<DepthOfField>())
            {
                var dof = profile.Add<DepthOfField>(overrides: false);
                dof.mode.overrideState = true;
                dof.mode.value = DepthOfFieldMode.Bokeh;
                dof.focusDistance.overrideState = true;
                dof.focusDistance.value = 12.5f;
                dof.focalLength.overrideState = true;
                dof.focalLength.value = dofFocalLength;
                dof.aperture.overrideState = true;
                dof.aperture.value = dofGameplayAperture;
                dof.bladeCount.overrideState = true;
                dof.bladeCount.value = dofBladeCount;
            }
        }
#endif

        private void SyncDepthOfField()
        {
#if FE_URP_ENABLED
            if (activeDoF == null || cameraController == null)
            {
                return;
            }

            activeDoF.active = enableDynamicDoF;
            if (!enableDynamicDoF)
            {
                return;
            }

            activeDoF.focusDistance.overrideState = true;
            activeDoF.focusDistance.value = Mathf.Max(2f, cameraController.CurrentDistance);

            activeDoF.aperture.overrideState = true;
            activeDoF.aperture.value = cameraController.IsOverviewActive
                ? dofOverviewAperture
                : dofGameplayAperture;
#endif
        }
    }
}
