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

        static ChineseFontAssetSetup()
        {
            EditorApplication.delayCall += EnsureChineseFallbackAsset;
        }

        [MenuItem("Tools/FE/Setup Chinese TMP Font")]
        public static void EnsureChineseFallbackAsset()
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
                    1024,
                    1024,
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

                EditorUtility.SetDirty(fontAsset);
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
    }
}
