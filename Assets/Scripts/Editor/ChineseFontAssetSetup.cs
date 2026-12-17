using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace FE.Editor
{
    /// <summary>
    /// Ensures the fantasy-serif NotoSerifCJKsc Dynamic TMP_FontAsset exists and is registered
    /// in TMP Settings fallbackFontAssets so Chinese characters render crisply across all UI.
    /// </summary>
    [InitializeOnLoad]
    public static class ChineseFontAssetSetup
    {
        private const string SourceFontPath = "Assets/Fonts/NotoSerifCJKsc-SemiBold.otf";
        private const string TargetSdfPath = "Assets/Fonts/NotoSerifCJKsc-SemiBold SDF.asset";
        private const int TargetAtlasSize = 2048;

        static ChineseFontAssetSetup()
        {
            EditorApplication.delayCall += EnsureChineseFallbackAsset;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode ||
                change == PlayModeStateChange.EnteredEditMode)
            {
                SanitizeExistingFontAsset();
            }
        }

        [MenuItem("Tools/FE/Setup Chinese TMP Font")]
        public static void EnsureChineseFallbackAsset()
        {
            EnsureChineseFallbackAssetInternal(forceRepair: false);
        }

        [MenuItem("Tools/FE/Repair Chinese TMP Font Atlas")]
        public static void ForceRepairChineseFallbackAsset()
        {
            EnsureChineseFallbackAssetInternal(forceRepair: true);
        }

        public static void SanitizeExistingFontAsset()
        {
            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TargetSdfPath);
            if (fontAsset != null && SanitizeFontAsset(fontAsset, forceRepair: false))
            {
                AssetDatabase.SaveAssets();
            }
        }

        private static void EnsureChineseFallbackAssetInternal(bool forceRepair)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (sourceFont == null)
            {
                return;
            }

            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TargetSdfPath);
            bool modified = false;

            if (fontAsset == null)
            {
                fontAsset = TMP_FontAsset.CreateFontAsset(
                    sourceFont,
                    44,
                    6,
                    GlyphRenderMode.SDFAA,
                    TargetAtlasSize,
                    TargetAtlasSize,
                    AtlasPopulationMode.Dynamic,
                    true);

                if (fontAsset == null)
                {
                    Debug.LogError($"Failed to create TMP_FontAsset from {SourceFontPath}.");
                    return;
                }

                fontAsset.name = "NotoSerifCJKsc-SemiBold SDF";
                AssetDatabase.CreateAsset(fontAsset, TargetSdfPath);

                if (fontAsset.material != null)
                {
                    fontAsset.material.name = "NotoSerifCJKsc-SemiBold SDF Material";
                    AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
                }

                if (fontAsset.atlasTexture != null)
                {
                    fontAsset.atlasTexture.name = "NotoSerifCJKsc-SemiBold SDF Atlas";
                    AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
                }

                ApplyDynamicFontSettings(fontAsset);
                EditorUtility.SetDirty(fontAsset);
                modified = true;
            }
            else if (SanitizeFontAsset(fontAsset, forceRepair))
            {
                modified = true;
            }

            if (TMP_Settings.instance != null)
            {
                List<TMP_FontAsset> fallbacks = TMP_Settings.fallbackFontAssets;
                if (fallbacks != null)
                {
                    int removed = fallbacks.RemoveAll(f => f == null);
                    if (removed > 0)
                    {
                        modified = true;
                    }

                    if (!fallbacks.Contains(fontAsset))
                    {
                        fallbacks.Add(fontAsset);
                        modified = true;
                    }
                }

                if (modified)
                {
                    EditorUtility.SetDirty(TMP_Settings.instance);
                }
            }

            if (modified)
            {
                AssetDatabase.SaveAssets();
            }
        }

        private static bool SanitizeFontAsset(TMP_FontAsset fontAsset, bool forceRepair)
        {
            if (fontAsset == null)
            {
                return false;
            }

            bool needsRepair = forceRepair ||
                               fontAsset.atlasWidth < TargetAtlasSize ||
                               fontAsset.atlasHeight < TargetAtlasSize;

            Texture2D[] atlases = fontAsset.atlasTextures;
            if (atlases == null || atlases.Length == 0 || atlases[0] == null)
            {
                needsRepair = true;
            }
            else
            {
                for (int i = 0; i < atlases.Length; i++)
                {
                    if (atlases[i] == null || (i >= 1 && !EditorUtility.IsPersistent(atlases[i])))
                    {
                        needsRepair = true;
                        break;
                    }
                }
            }

            if (!needsRepair)
            {
                return false;
            }

            ApplyDynamicFontSettings(fontAsset);

            if (fontAsset.atlasTextures == null ||
                fontAsset.atlasTextures.Length == 0 ||
                fontAsset.atlasTextures[0] == null)
            {
                var fallbackAtlas = new Texture2D(TargetAtlasSize, TargetAtlasSize, TextureFormat.Alpha8, false)
                {
                    name = "NotoSerifCJKsc-SemiBold SDF Atlas"
                };
                AssetDatabase.AddObjectToAsset(fallbackAtlas, fontAsset);

                var so = new SerializedObject(fontAsset);
                SerializedProperty atlasProp = so.FindProperty("m_AtlasTexture");
                if (atlasProp != null)
                {
                    atlasProp.objectReferenceValue = fallbackAtlas;
                }

                SerializedProperty texturesProp = so.FindProperty("m_AtlasTextures");
                if (texturesProp != null)
                {
                    texturesProp.arraySize = 1;
                    texturesProp.GetArrayElementAtIndex(0).objectReferenceValue = fallbackAtlas;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }

            fontAsset.ClearFontAssetData(setAtlasSizeToZero: false);

            if (fontAsset.material != null && fontAsset.atlasTexture != null)
            {
                fontAsset.material.mainTexture = fontAsset.atlasTexture;
                EditorUtility.SetDirty(fontAsset.material);
            }

            EditorUtility.SetDirty(fontAsset);
            return true;
        }

        private static void ApplyDynamicFontSettings(TMP_FontAsset fontAsset)
        {
            var so = new SerializedObject(fontAsset);
            SerializedProperty widthProp = so.FindProperty("m_AtlasWidth");
            if (widthProp != null)
            {
                widthProp.intValue = TargetAtlasSize;
            }

            SerializedProperty heightProp = so.FindProperty("m_AtlasHeight");
            if (heightProp != null)
            {
                heightProp.intValue = TargetAtlasSize;
            }

            SerializedProperty clearOnBuildProp = so.FindProperty("m_ClearDynamicDataOnBuild");
            if (clearOnBuildProp != null)
            {
                clearOnBuildProp.boolValue = true;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
