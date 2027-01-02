using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Zhulu.Editor
{
    // Only generated model textures use this policy. UI, flags, fonts and the
    // authored GLBs remain untouched in the source project.
    internal sealed class MobileModelTextures : AssetPostprocessor
    {
        internal const string Root = "Assets/Art/MobileTextures/";
        private const string ManifestPath = Root + "manifest.json";

        [Serializable] internal sealed class TextureRecord
        {
            public string file, role, sha256;
            public int minFilter, magFilter, wrapS, wrapT;
        }
        [Serializable] internal sealed class ModelRecord { public string file; }
        [Serializable] internal sealed class Manifest
        {
            public int version;
            public TextureRecord[] textures;
            public ModelRecord[] models;
        }

        private static DateTime _manifestTime;
        private static Dictionary<string, TextureRecord> _records;

        private static Manifest ReadManifest()
        {
            if (!File.Exists(ManifestPath))
                throw new InvalidOperationException("Run prepare_android_textures.py to stage the shared player assets first.");
            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
            if (manifest == null || manifest.version != 1 || manifest.textures == null || manifest.models == null)
                throw new InvalidDataException("Invalid player texture manifest");
            return manifest;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal)) return;
            DateTime modified = File.GetLastWriteTimeUtc(ManifestPath);
            if (_records == null || modified != _manifestTime)
            {
                _records = new Dictionary<string, TextureRecord>(StringComparer.Ordinal);
                foreach (var record in ReadManifest().textures) _records.Add(record.file, record);
                _manifestTime = modified;
            }
            if (!_records.TryGetValue(assetPath, out var item))
                throw new InvalidDataException("Generated texture is missing from manifest: " + assetPath);

            var importer = (TextureImporter)assetImporter;
            // glTF normals are raw RGB vectors. Do not apply Unity normal-map
            // channel swizzling or alpha dilation to glTFast's material inputs.
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = item.role == "srgb";
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.isReadable = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 16384;
            importer.mipmapEnabled = true;
            importer.wrapModeU = Wrap(item.wrapS);
            importer.wrapModeV = Wrap(item.wrapT);
            importer.filterMode = Filter(item);
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            // The shared sources stay at their authored resolution. The
            // Standalone importer selects a native desktop format per texture.
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android)return;
            var android = importer.GetPlatformTextureSettings("Android");
            android.name = "Android";
            android.overridden = true;
            android.maxTextureSize = 16384;
            android.format = FineDetail(item) ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            android.compressionQuality = 100;
            android.crunchedCompression = false;
            importer.SetPlatformTextureSettings(android);
        }

        private static bool FineDetail(TextureRecord item) => item.role == "normal" || Filter(item) == FilterMode.Point;
        private static TextureWrapMode Wrap(int value) => value == 33071 ? TextureWrapMode.Clamp :
            value == 33648 ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
        private static FilterMode Filter(TextureRecord item) => item.minFilter == 9987 ? FilterMode.Trilinear :
            item.minFilter == 9728 || item.minFilter == 9984 || item.minFilter == 9986 || item.magFilter == 9728
                ? FilterMode.Point : FilterMode.Bilinear;

        internal static void Prepare()
        {
            var manifest = ReadManifest();
            // glTFast discovers external dependencies during import. Import the
            // images first, then rebuild models even when a Library cache exists.
            foreach (var item in manifest.textures)
                AssetDatabase.ImportAsset(item.file, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            foreach (var item in manifest.models)
                AssetDatabase.ImportAsset(item.file, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        internal static void Validate()
        {
            var manifest = ReadManifest();
            bool android=EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android;
            long storage = 0;
            foreach (var item in manifest.textures)
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(item.file);
                var importer = AssetImporter.GetAtPath(item.file) as TextureImporter;
                var format = FineDetail(item) ? TextureFormat.ASTC_4x4 : TextureFormat.ASTC_6x6;
                if (texture == null || importer == null || (android && texture.format != format) ||
                    importer.sRGBTexture != (item.role == "srgb"))
                    throw new InvalidOperationException("Player texture compression/color space failed: " + item.file);
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                if (texture.width != width || texture.height != height)
                    throw new InvalidOperationException("Unexpected texture downscale: " + item.file);
                if(!android) continue;
                int block = FineDetail(item) ? 4 : 6;
                for (int mip = 0; mip < texture.mipmapCount; mip++)
                    storage += (long)((Math.Max(1, width >> mip) + block - 1) / block) *
                        ((Math.Max(1, height >> mip) + block - 1) / block) * 16;
            }
            foreach (var item in manifest.models)
            {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(item.file))
                    if (asset is Texture2D)
                        throw new InvalidOperationException("Embedded texture still included: " + item.file);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(item.file);
                if (prefab == null || prefab.GetComponentsInChildren<Renderer>(true).Length == 0)
                    throw new InvalidOperationException("Model import failed: " + item.file);
            }
            if(!android)
            {
                Debug.Log($"[Zhulu] Desktop textures verified: {manifest.models.Length} models, {manifest.textures.Length} shared textures.");
                return;
            }
            Debug.Log($"[Zhulu] Mobile textures verified: {manifest.models.Length} models, " +
                $"{manifest.textures.Length} shared ASTC textures, {storage} texture storage bytes; original dimensions retained.");
        }
    }
}
