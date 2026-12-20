using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FE.Core;
using FE.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if FE_URP_ENABLED
using UnityEngine.Rendering.Universal;
#endif

namespace FE.Editor
{
    public static class HD2DVerticalSliceSetupTool
    {
        private const string UrpSettingsDir = "Assets/Settings/URP";
        private const string RendererAssetPath = UrpSettingsDir + "/FE_URP_Renderer.asset";
        private const string PipelineAssetPath = UrpSettingsDir + "/FE_URP_PipelineAsset.asset";
        private const string VolumeProfilePath = UrpSettingsDir + "/FE_HD2D_VolumeProfile.asset";
        private const string TerrainArtDir = "Assets/_Project/Art/HD2D/Terrain";
        private const string ForestPrefabPath = "Assets/Prefabs/Battle/Tiles/Tile_Forest.prefab";
        private const string CanopyMatPath = "Assets/Materials/Terrain/Terrain_TreeCanopy.mat";

        [MenuItem("Tools/FE/HD-2D/1. Setup URP 14 Pipeline & Upgrade Materials")]
        public static void SetupUrpAndUpgradeMaterials()
        {
#if !FE_URP_ENABLED
            EditorUtility.DisplayDialog(
                "URP 14 尚未就绪",
                "请等待 Unity 完成 com.unity.render-pipelines.universal (14.0.12) 包导入与编译后，再运行此菜单。",
                "确定");
#else
            EnsureFolder("Assets/Settings");
            EnsureFolder(UrpSettingsDir);
            EnsureFolder("Assets/_Project");
            EnsureFolder("Assets/_Project/Art");
            EnsureFolder("Assets/_Project/Art/HD2D");
            EnsureFolder(TerrainArtDir);

            // 1. Create / load UniversalRendererData with guaranteed non-null PostProcessData
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererAssetPath);
            }

            PostProcessData ppData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            if (ppData != null && rendererData.postProcessData == null)
            {
                rendererData.postProcessData = ppData;
                EditorUtility.SetDirty(rendererData);
            }
            if (rendererData.postProcessData == null)
            {
                Debug.LogWarning("[HD-2D Setup] UniversalRendererData.postProcessData is null — Bloom/DoF/ACES may not render until assigned.");
            }

            // 2. Create / configure UniversalRenderPipelineAsset
            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, PipelineAssetPath);
            }

            urpAsset.supportsHDR = true;
            urpAsset.msaaSampleCount = 4;
            urpAsset.shadowDistance = 45f;
            urpAsset.shadowCascadeCount = 2;
            urpAsset.supportsCameraDepthTexture = true;
            urpAsset.renderScale = 1f;
            EditorUtility.SetDirty(urpAsset);

            // 3. Assign to GraphicsSettings and every Quality level
            GraphicsSettings.defaultRenderPipeline = urpAsset;
            int originalQuality = QualitySettings.GetQualityLevel();
            string[] qualityNames = QualitySettings.names;
            for (int i = 0; i < qualityNames.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, applyExpensiveChanges: false);
                QualitySettings.renderPipeline = urpAsset;
            }
            QualitySettings.SetQualityLevel(originalQuality, applyExpensiveChanges: false);

            // 4. Export crisp 32x32 procedural terrain textures & normal maps
            Dictionary<string, (Texture2D albedo, Texture2D normal)> exported = ExportTerrainTextures();

            // 5. Upgrade all project battle/terrain materials cleanly
            int upgradedCount = UpgradeProjectMaterials(exported);

            // 6. Create / update persistent Global VolumeProfile
            VolumeProfile profile = CreateOrUpdateVolumeProfile();

            // 7. Enable post-processing on Main Camera in active scene and save
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                if (!mainCam.TryGetComponent(out UniversalAdditionalCameraData camData))
                {
                    camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                }
                camData.renderPostProcessing = true;
                camData.antialiasing = AntialiasingMode.None;
                if ((camData.volumeLayerMask & (1 << 0)) == 0)
                {
                    camData.volumeLayerMask |= 1 << 0;
                }
                EditorUtility.SetDirty(camData);
            }

            // Ensure a Global Volume exists in the active scene referencing our persistent profile
            Volume globalVol = UnityEngine.Object.FindObjectsOfType<Volume>().FirstOrDefault(v => v.isGlobal);
            if (globalVol == null)
            {
                var volGo = new GameObject("HD2D_GlobalVolume");
                volGo.layer = 0;
                globalVol = volGo.AddComponent<Volume>();
                globalVol.isGlobal = true;
                globalVol.priority = 10f;
            }
            globalVol.sharedProfile = profile;
            EditorUtility.SetDirty(globalVol);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path))
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);
            }

            string summary =
                $"URP 14.0.12 配置完成！\n" +
                $"- Pipeline: {PipelineAssetPath}\n" +
                $"- HDR: {urpAsset.supportsHDR} | MSAA: {urpAsset.msaaSampleCount}x | DepthTex: {urpAsset.supportsCameraDepthTexture}\n" +
                $"- PostProcessData: {(rendererData.postProcessData != null ? "已绑定" : "缺失!")}\n" +
                $"- Quality 等级已全部绑定 ({qualityNames.Length} 级)\n" +
                $"- 已升级材质数量: {upgradedCount}\n" +
                $"- VolumeProfile: {VolumeProfilePath}\n\n" +
                $"现在可以直接点击 Play 预览第 1 关 HD-2D 垂直切片效果！";
            Debug.Log($"[HD-2D Setup] {summary}");
            EditorUtility.DisplayDialog("HD-2D URP 配置完成", summary, "太好了");
#endif
        }

        [MenuItem("Tools/FE/HD-2D/2. Pixelize Selected Texture (32px + 64-Color)")]
        public static void PixelizeSelected32()
        {
            PixelizeSelectedTexture(targetSize: 32, maxColors: 64);
        }

        [MenuItem("Tools/FE/HD-2D/3. Pixelize Selected Texture (64px + 64-Color)")]
        public static void PixelizeSelected64()
        {
            PixelizeSelectedTexture(targetSize: 64, maxColors: 64);
        }

        [MenuItem("Tools/FE/HD-2D/2. Pixelize Selected Texture (32px + 64-Color)", true)]
        [MenuItem("Tools/FE/HD-2D/3. Pixelize Selected Texture (64px + 64-Color)", true)]
        private static bool ValidatePixelizeSelected()
        {
            return Selection.activeObject is Texture2D;
        }

        private static void PixelizeSelectedTexture(int targetSize, int maxColors)
        {
            Texture2D srcTex = Selection.activeObject as Texture2D;
            if (srcTex == null)
            {
                return;
            }

            string srcPath = AssetDatabase.GetAssetPath(srcTex);
            if (string.IsNullOrEmpty(srcPath))
            {
                return;
            }

            Texture2D readable = CopyToReadableTexture(srcTex);
            Color32[] sampled = SampleGridCenter(readable, targetSize);
            UnityEngine.Object.DestroyImmediate(readable);

            // Cut out uniform solid background via corner flood-fill if corners are opaque & matching.
            TryFloodFillCutoutBackground(sampled, targetSize, tolerance: 30);

            // Quantize visible RGB pixels to maxColors via popularity/median-bucket quantization.
            QuantizeColors(sampled, maxColors);

            var outTex = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, mipChain: false);
            outTex.SetPixels32(sampled);
            outTex.Apply();

            string dir = Path.GetDirectoryName(srcPath);
            string baseName = Path.GetFileNameWithoutExtension(srcPath);
            string outPath = Path.Combine(dir ?? "Assets", $"{baseName}_pixel{targetSize}.png").Replace('\\', '/');
            File.WriteAllBytes(outPath, outTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(outTex);

            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            ConfigurePixelTextureImporter(outPath, isNormalMap: false, pixelsPerUnit: 32);
            AssetDatabase.SaveAssets();

            Texture2D imported = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            Selection.activeObject = imported;
            Debug.Log($"[HD-2D Pixelizer] Exported {outPath} ({targetSize}x{targetSize}, {maxColors}-color quantized, Point/Uncompressed/PPU=32).");
        }

#if FE_URP_ENABLED
        private static Dictionary<string, (Texture2D albedo, Texture2D normal)> ExportTerrainTextures()
        {
            var result = new Dictionary<string, (Texture2D, Texture2D)>();
            var pairs = new (string key, Action<OutPair> fetch)[]
            {
                ("Plain", p => HD2DPixelArtCatalog.GetTerrainTextures(TerrainType.Plain, out p.Albedo, out p.Normal)),
                ("Forest", p => HD2DPixelArtCatalog.GetTerrainTextures(TerrainType.Forest, out p.Albedo, out p.Normal)),
                ("Mountain", p => HD2DPixelArtCatalog.GetTerrainTextures(TerrainType.Mountain, out p.Albedo, out p.Normal)),
                ("Wall", p => HD2DPixelArtCatalog.GetTerrainTextures(TerrainType.Wall, out p.Albedo, out p.Normal)),
                ("Stronghold", p => HD2DPixelArtCatalog.GetStrongholdTextures(out p.Albedo, out p.Normal)),
                ("EmpowermentArray", p => HD2DPixelArtCatalog.GetTerrainTextures(TerrainType.EmpowermentArray, out p.Albedo, out p.Normal)),
                ("TreeCanopy", p => HD2DPixelArtCatalog.GetTreeCanopyTextures(out p.Albedo, out p.Normal)),
                ("Trunk", p => HD2DPixelArtCatalog.GetTreeTrunkTextures(out p.Albedo, out p.Normal))
            };

            foreach (var entry in pairs)
            {
                var p = new OutPair();
                entry.fetch(p);
                string albedoPath = $"{TerrainArtDir}/Terrain_{entry.key}_Albedo.png";
                string normalPath = $"{TerrainArtDir}/Terrain_{entry.key}_Normal.png";

                File.WriteAllBytes(albedoPath, p.Albedo.EncodeToPNG());
                File.WriteAllBytes(normalPath, p.Normal.EncodeToPNG());
                AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);

                ConfigurePixelTextureImporter(albedoPath, isNormalMap: false, pixelsPerUnit: 32);
                ConfigurePixelTextureImporter(normalPath, isNormalMap: true, pixelsPerUnit: 32);

                result[entry.key] = (
                    AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),
                    AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            }

            return result;
        }

        private sealed class OutPair
        {
            public Texture2D Albedo;
            public Texture2D Normal;
        }

        private static int UpgradeProjectMaterials(Dictionary<string, (Texture2D albedo, Texture2D normal)> textures)
        {
            Shader ditherShader = Shader.Find("FE/BattleTerrainDitherFade");
            Shader urpLitShader = Shader.Find("Universal Render Pipeline/Lit");
            Shader spriteDefault = Shader.Find("Sprites/Default");
            int count = 0;

            var terrainMap = new (string matPath, string texKey, float smoothness)[]
            {
                ("Assets/Materials/Terrain/Terrain_Plain.mat", "Plain", 0.14f),
                ("Assets/Materials/Terrain/Terrain_Forest.mat", "Forest", 0.14f),
                ("Assets/Materials/Terrain/Terrain_Mountain.mat", "Mountain", 0.18f),
                ("Assets/Materials/Terrain/Terrain_Wall.mat", "Wall", 0.22f),
                ("Assets/Materials/Terrain/Terrain_Stronghold.mat", "Stronghold", 0.26f),
                ("Assets/Materials/Terrain/Terrain_Trunk.mat", "Trunk", 0.12f)
            };

            foreach (var entry in terrainMap)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(entry.matPath);
                if (mat == null || ditherShader == null)
                {
                    continue;
                }

                mat.shader = ditherShader;
                mat.SetColor("_Color", Color.white);
                mat.SetFloat("_Glossiness", entry.smoothness);
                mat.SetFloat("_Metallic", 0f);
                mat.SetColor("_EmissionColor", Color.black);
                if (textures.TryGetValue(entry.texKey, out var pair))
                {
                    mat.SetTexture("_MainTex", pair.albedo);
                    mat.SetTexture("_BumpMap", pair.normal);
                }

                EditorUtility.SetDirty(mat);
                count++;
            }

            // Dedicated leafy canopy material for Tile_Forest foliage cubes
            if (ditherShader != null && textures.TryGetValue("TreeCanopy", out var canopyPair))
            {
                Material canopyMat = AssetDatabase.LoadAssetAtPath<Material>(CanopyMatPath);
                if (canopyMat == null)
                {
                    canopyMat = new Material(ditherShader);
                    AssetDatabase.CreateAsset(canopyMat, CanopyMatPath);
                }

                canopyMat.shader = ditherShader;
                canopyMat.SetColor("_Color", Color.white);
                canopyMat.SetFloat("_Glossiness", 0.14f);
                canopyMat.SetFloat("_Metallic", 0f);
                canopyMat.SetTexture("_MainTex", canopyPair.albedo);
                canopyMat.SetTexture("_BumpMap", canopyPair.normal);
                EditorUtility.SetDirty(canopyMat);
                AssignCanopyMaterialToForestPrefab(canopyMat);
                count++;
            }

            Material highlightMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Terrain/Terrain_Highlight.mat");
            if (highlightMat != null && spriteDefault != null)
            {
                highlightMat.shader = spriteDefault;
                EditorUtility.SetDirty(highlightMat);
                count++;
            }

            foreach (string unitMatPath in new[] { "Assets/Materials/BattleUnit_Player.mat", "Assets/Materials/BattleUnit_Enemy.mat" })
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(unitMatPath);
                if (mat == null || urpLitShader == null)
                {
                    continue;
                }

                Color preserved = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                mat.shader = urpLitShader;
                mat.SetColor("_BaseColor", preserved);
                mat.SetFloat("_Smoothness", 0.25f);
                EditorUtility.SetDirty(mat);
                count++;
            }

            return count;
        }

        private static void AssignCanopyMaterialToForestPrefab(Material canopyMat)
        {
            if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(ForestPrefabPath)))
            {
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(ForestPrefabPath);
            if (root == null)
            {
                return;
            }

            try
            {
                GridTileView tileView = root.GetComponent<GridTileView>();
                MeshRenderer highlight = tileView != null ? tileView.HighlightRenderer : null;
                MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true);
                bool changed = false;

                for (int i = 0; i < renderers.Length; i++)
                {
                    MeshRenderer r = renderers[i];
                    if (r == null || ReferenceEquals(r, highlight))
                    {
                        continue;
                    }

                    string n = r.gameObject.name;
                    if (n == "Ground" || n == "Surface" || n == "Base" || n.IndexOf("Trunk", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    if (r.sharedMaterial != null && r.sharedMaterial.name.IndexOf("Trunk", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }

                    r.sharedMaterial = canopyMat;
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, ForestPrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static VolumeProfile CreateOrUpdateVolumeProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            if (!profile.TryGet(out Tonemapping tone))
                tone = profile.Add<Tonemapping>(overrides: false);
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom))
                bloom = profile.Add<Bloom>(overrides: false);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.08f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.32f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.62f;

            if (!profile.TryGet(out ColorAdjustments color))
                color = profile.Add<ColorAdjustments>(overrides: false);
            color.postExposure.overrideState = true;
            color.postExposure.value = 0.10f;
            color.contrast.overrideState = true;
            color.contrast.value = 12f;
            color.saturation.overrideState = true;
            color.saturation.value = 10f;

            if (!profile.TryGet(out SplitToning split))
                split = profile.Add<SplitToning>(overrides: false);
            split.highlights.overrideState = true;
            split.highlights.value = new Color(1.0f, 0.90f, 0.72f, 1f);
            split.shadows.overrideState = true;
            split.shadows.value = new Color(0.55f, 0.66f, 0.86f, 1f);
            split.balance.overrideState = true;
            split.balance.value = -12f;

            if (!profile.TryGet(out Vignette vignette))
                vignette = profile.Add<Vignette>(overrides: false);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.22f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.45f;

            if (!profile.TryGet(out DepthOfField dof))
                dof = profile.Add<DepthOfField>(overrides: false);
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focusDistance.overrideState = true;
            dof.focusDistance.value = 12.5f;
            dof.focalLength.overrideState = true;
            dof.focalLength.value = 52f;
            dof.aperture.overrideState = true;
            dof.aperture.value = 4.6f;
            dof.bladeCount.overrideState = true;
            dof.bladeCount.value = 5;

            EditorUtility.SetDirty(profile);
            return profile;
        }
#endif

        private static void ConfigurePixelTextureImporter(string assetPath, bool isNormalMap, int pixelsPerUnit)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !isNormalMap;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = !isNormalMap;
            importer.spritePixelsPerUnit = pixelsPerUnit;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
            {
                if (!AssetDatabase.IsValidFolder(parent))
                {
                    EnsureFolder(parent);
                }
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }

        private static Texture2D CopyToReadableTexture(Texture2D source)
        {
            RenderTexture rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var readable = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            readable.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return readable;
        }

        private static Color32[] SampleGridCenter(Texture2D source, int targetSize)
        {
            Color32[] src = source.GetPixels32();
            int sw = source.width;
            int sh = source.height;
            Color32[] dst = new Color32[targetSize * targetSize];

            for (int y = 0; y < targetSize; y++)
            {
                int sy = Mathf.Clamp(Mathf.FloorToInt(((y + 0.5f) / targetSize) * sh), 0, sh - 1);
                for (int x = 0; x < targetSize; x++)
                {
                    int sx = Mathf.Clamp(Mathf.FloorToInt(((x + 0.5f) / targetSize) * sw), 0, sw - 1);
                    dst[y * targetSize + x] = src[sy * sw + sx];
                }
            }

            return dst;
        }

        private static void TryFloodFillCutoutBackground(Color32[] pixels, int size, int tolerance)
        {
            Color32 seed = pixels[0];
            if (seed.a < 200)
            {
                return;
            }

            // Only auto-cut if at least 3 corners match the seed color closely.
            int matchingCorners = 0;
            int[] corners = { 0, size - 1, (size - 1) * size, size * size - 1 };
            foreach (int c in corners)
            {
                if (ColorDistance(pixels[c], seed) <= tolerance)
                {
                    matchingCorners++;
                }
            }
            if (matchingCorners < 3)
            {
                return;
            }

            bool[] visited = new bool[pixels.Length];
            var queue = new Queue<int>();
            foreach (int c in corners)
            {
                if (ColorDistance(pixels[c], seed) <= tolerance)
                {
                    visited[c] = true;
                    queue.Enqueue(c);
                }
            }

            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                pixels[idx] = new Color32(0, 0, 0, 0);

                int x = idx % size;
                int y = idx / size;
                TryEnqueue(x - 1, y);
                TryEnqueue(x + 1, y);
                TryEnqueue(x, y - 1);
                TryEnqueue(x, y + 1);
            }

            void TryEnqueue(int nx, int ny)
            {
                if ((uint)nx >= size || (uint)ny >= size)
                {
                    return;
                }
                int nIdx = ny * size + nx;
                if (!visited[nIdx] && ColorDistance(pixels[nIdx], seed) <= tolerance)
                {
                    visited[nIdx] = true;
                    queue.Enqueue(nIdx);
                }
            }
        }

        private static void QuantizeColors(Color32[] pixels, int maxColors)
        {
            var opaqueIndices = new List<int>(pixels.Length);
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a >= 128)
                {
                    opaqueIndices.Add(i);
                }
                else
                {
                    pixels[i] = new Color32(0, 0, 0, 0);
                }
            }

            if (opaqueIndices.Count == 0)
            {
                return;
            }

            // Median-cut palette quantization across RGB space.
            var buckets = new List<List<Color32>> { opaqueIndices.Select(i => pixels[i]).ToList() };
            while (buckets.Count < maxColors)
            {
                int splitIdx = -1;
                int bestRange = -1;
                int bestChannel = 0;

                for (int b = 0; b < buckets.Count; b++)
                {
                    var list = buckets[b];
                    if (list.Count < 2)
                    {
                        continue;
                    }

                    int rMin = 255, rMax = 0, gMin = 255, gMax = 0, bMin = 255, bMax = 0;
                    for (int k = 0; k < list.Count; k++)
                    {
                        Color32 c = list[k];
                        if (c.r < rMin) rMin = c.r; if (c.r > rMax) rMax = c.r;
                        if (c.g < gMin) gMin = c.g; if (c.g > gMax) gMax = c.g;
                        if (c.b < bMin) bMin = c.b; if (c.b > bMax) bMax = c.b;
                    }

                    int rr = rMax - rMin;
                    int gr = gMax - gMin;
                    int br = bMax - bMin;
                    int maxR = Mathf.Max(rr, Mathf.Max(gr, br));
                    if (maxR > bestRange)
                    {
                        bestRange = maxR;
                        splitIdx = b;
                        bestChannel = rr >= gr && rr >= br ? 0 : (gr >= br ? 1 : 2);
                    }
                }

                if (splitIdx < 0 || bestRange <= 0)
                {
                    break;
                }

                var toSplit = buckets[splitIdx];
                toSplit.Sort((a, b) =>
                {
                    int va = bestChannel == 0 ? a.r : (bestChannel == 1 ? a.g : a.b);
                    int vb = bestChannel == 0 ? b.r : (bestChannel == 1 ? b.g : b.b);
                    return va.CompareTo(vb);
                });

                int mid = toSplit.Count / 2;
                var upper = toSplit.GetRange(mid, toSplit.Count - mid);
                toSplit.RemoveRange(mid, toSplit.Count - mid);
                buckets.Add(upper);
            }

            var palette = new List<Color32>(buckets.Count);
            foreach (var bucket in buckets)
            {
                long rs = 0, gs = 0, bs = 0;
                foreach (Color32 c in bucket)
                {
                    rs += c.r;
                    gs += c.g;
                    bs += c.b;
                }
                int cnt = Mathf.Max(1, bucket.Count);
                palette.Add(new Color32((byte)(rs / cnt), (byte)(gs / cnt), (byte)(bs / cnt), 255));
            }

            foreach (int idx in opaqueIndices)
            {
                Color32 src = pixels[idx];
                Color32 nearest = palette[0];
                int bestDist = int.MaxValue;
                for (int p = 0; p < palette.Count; p++)
                {
                    int d = ColorDistanceSq(src, palette[p]);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        nearest = palette[p];
                    }
                }
                pixels[idx] = nearest;
            }
        }

        private static int ColorDistance(Color32 a, Color32 b)
        {
            return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
        }

        private static int ColorDistanceSq(Color32 a, Color32 b)
        {
            int dr = a.r - b.r;
            int dg = a.g - b.g;
            int db = a.b - b.b;
            return dr * dr + dg * dg + db * db;
        }
    }
}
