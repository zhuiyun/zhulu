using UnityEditor;
using UnityEngine;

namespace Zhulu.Editor
{
    internal sealed class HanTextureImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            bool brand = assetPath.StartsWith("Assets/Art/Brand/");
            bool ui = assetPath.StartsWith("Assets/Resources/UI/");
            bool troop = assetPath.StartsWith("Assets/Resources/Han2D/");
            if (!brand && !troop && !ui && !(assetPath.StartsWith("Assets/Art/Imported/east/") && assetPath.EndsWith("-paint.jpg"))) return;
            var texture = (TextureImporter)assetImporter;
            if (troop || ui)
            {
                // The shared frame index addresses original, top-left PNG pixels.
                texture.textureType = TextureImporterType.Default;
                texture.npotScale = TextureImporterNPOTScale.None;
                texture.maxTextureSize = 2048;
                texture.alphaIsTransparency = true;
                texture.isReadable = false;
                texture.mipmapEnabled = false;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                texture.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            bool lettering = assetPath.EndsWith("HomeButtons.png") || assetPath.EndsWith("ZhuluTitle.png");
            texture.maxTextureSize = lettering || assetPath.EndsWith("PeachValley.png") ? 2048 : 1024;
            texture.mipmapEnabled = !brand;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.anisoLevel = brand ? 1 : 2;
            texture.isReadable = assetPath.EndsWith("ZhuluIcon.png");
            texture.textureCompression = texture.isReadable || lettering ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            if (!brand) return;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.alphaIsTransparency = lettering;
        }
    }
}
