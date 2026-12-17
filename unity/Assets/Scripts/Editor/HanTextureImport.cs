using UnityEditor;
using UnityEngine;

namespace Zhulu.Editor
{
    internal sealed class HanTextureImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            bool brand = assetPath.StartsWith("Assets/Art/Brand/");
            if (!brand && !(assetPath.StartsWith("Assets/Art/Imported/east/") && assetPath.EndsWith("-paint.jpg"))) return;
            var texture = (TextureImporter)assetImporter;
            texture.maxTextureSize = assetPath.EndsWith("PeachValley.png") ? 2048 : 1024;
            texture.mipmapEnabled = !brand;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.anisoLevel = brand ? 1 : 2;
            texture.isReadable = assetPath.EndsWith("ZhuluIcon.png");
            texture.textureCompression = texture.isReadable ? TextureImporterCompression.Uncompressed : TextureImporterCompression.Compressed;
            if (!brand) return;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.alphaIsTransparency = assetPath.EndsWith("ZhuluTitle.png");
        }
    }
}
