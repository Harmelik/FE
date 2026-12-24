using UnityEditor;
using UnityEngine;

namespace FE.Editor
{
    /// <summary>
    /// Automatically applies crisp pixel-art texture import settings (Point, Uncompressed,
    /// Mipmaps Off, NPOT None, maxTextureSize = 4096 so 2560..3072px strips never downscale)
    /// and low-latency PCM audio settings to all VFX assets under _Project/Art/VFX and Resources/VFX.
    /// </summary>
    public sealed class PixelVfxAssetPostprocessor : AssetPostprocessor
    {
        private static bool IsVfxPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            string normalized = path.Replace('\\', '/');
            return normalized.StartsWith("Assets/_Project/Art/VFX/") ||
                   normalized.StartsWith("Assets/Resources/VFX/");
        }

        private void OnPreprocessTexture()
        {
            if (!IsVfxPath(assetPath))
            {
                return;
            }

            var importer = assetImporter as TextureImporter;
            if (importer == null)
            {
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = 4096;
        }

        private void OnPreprocessAudio()
        {
            if (!IsVfxPath(assetPath))
            {
                return;
            }

            var importer = assetImporter as AudioImporter;
            if (importer == null)
            {
                return;
            }

            importer.forceToMono = true;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
        }
    }
}
