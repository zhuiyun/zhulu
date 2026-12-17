using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Zhulu.Presentation;

namespace Zhulu.Editor
{
    /// <summary>
    /// One-click Editor menu to assemble URP materials, auto-wire imported GLB assets
    /// into ArtCatalog, and generate the playable 3D Battlefield scene.
    /// </summary>
    public static class ZhuluArtSetupMenu
    {
        private const string CatalogPath = "Assets/Art/ArtCatalog.asset";
        private const string TerrainMatPath = "Assets/Art/Materials/ZhuluTerrainPBR.mat";
        private const string WaterMatPath = "Assets/Art/Materials/ZhuluRiverWater.mat";
        private const string ScenePath = "Assets/Scenes/Battlefield.unity";
        private const string PipelinePath = "Assets/Art/Settings/ZhuluMobile.asset";
        private const string RendererPath = "Assets/Art/Settings/ZhuluRenderer.asset";

        private static void ActivatePipeline()
        {
            EnsureFolder("Assets/Art/Settings");
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
            }
            ResourceReloader.ReloadAllNullIn(renderer, "Packages/com.unity.render-pipelines.universal");
            EditorUtility.SetDirty(renderer);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.supportsHDR = false;
                pipeline.msaaSampleCount = 2;
                pipeline.shadowDistance = 80f;
                pipeline.supportsCameraDepthTexture = true;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            bool changed = GraphicsSettings.defaultRenderPipeline != pipeline || QualitySettings.renderPipeline != pipeline;
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;
            AssetDatabase.SaveAssets();
            // A clean checkout imports GLBs before this first URP setup. Have
            // glTFast rebuild embedded materials with the active pipeline.
            if (changed && AssetDatabase.IsValidFolder("Assets/Art/Imported"))
            {
                foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/Art/Imported" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
            }
        }

        [MenuItem("逐鹿 (Zhulu)/1. 一键构建 URP 材质与 ArtCatalog")]
        public static ArtCatalog BuildArtCatalog()
        {
            EnsureFolder("Assets/Art");
            EnsureFolder("Assets/Art/Materials");
            ActivatePipeline();

            Material terrainMat = CreateOrLoadMaterial(TerrainMatPath, "Zhulu/URP/TerrainPBR");
            Material waterMat = CreateOrLoadMaterial(WaterMatPath, "Zhulu/URP/RiverWater");

            var catalog = AssetDatabase.LoadAssetAtPath<ArtCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ArtCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            catalog.TerrainMaterial = terrainMat;
            catalog.WaterMaterial = waterMat;
            catalog.UnitInk = CreateOrLoadMaterial("Assets/Art/Materials/ZhuluUnitInk.mat", "Zhulu/URP/UnitInk");
            catalog.Markers = CreateOrLoadMaterial("Assets/Art/Materials/ZhuluMarkers.mat", "Zhulu/URP/Markers");
            catalog.Dust = CreateOrLoadMaterial("Assets/Art/Materials/ZhuluDust.mat", "Zhulu/URP/Markers");
            catalog.Dust.SetFloat("_Feather", 1);
            EditorUtility.SetDirty(catalog.Dust);

            // Kingdom East (Tang/Song architecture)
            catalog.EastBase = LoadModel("Assets/Art/Imported/east/chinese-palace-hall.glb");
            catalog.EastCamp = LoadModel("Assets/Art/Imported/east/chinese-courtyard-house.glb");
            catalog.EastMine = LoadModel("Assets/Art/Imported/east/chinese-garden-pavilion.glb");
            catalog.EastWorkshop = LoadModel("Assets/Art/Imported/east/ancient-chinese-house.glb");
            catalog.EastTower = LoadModel("Assets/Art/Imported/east/chinese-pagoda.glb");
            catalog.EastDecorHouse = LoadModel("Assets/Art/Imported/east/ancient-chinese-house.glb");

            // Archived rigs and buildings stay available to the editor and source
            // validation, but no catalog, scene or player references them.
            foreach (string path in new [] {
                "Assets/Art/Imported/east/medieval-stone-castle.glb",
                "Assets/Art/Imported/east/medieval-house.glb",
                "Assets/Art/Imported/east/medieval-windmill.glb",
                "Assets/Art/Imported/east/medieval-blacksmith-forge.glb",
                "Assets/Art/Imported/east/medieval-stone-watchtower.glb",
                "Assets/Art/Imported/buildings/factory_a.glb",
                "Assets/Art/Imported/buildings/factory_h.glb",
                "Assets/Art/Imported/buildings/chimney.glb",
                "Assets/Art/Imported/recruits/plate.glb",
                "Assets/Art/Imported/units/industrial.glb" })
                if (!File.Exists(path)) Debug.LogWarning("[Zhulu] Optional reference missing " + path);

            // Units
            catalog.EastGuard = LoadModel("Assets/Art/Imported/recruits/lamellar.glb") ?? LoadModel("Assets/Art/Imported/recruits/guard.glb");
            catalog.Pikeman = LoadModel("Assets/Art/Imported/recruits/pikeman.glb");
            catalog.Bowman = LoadModel("Assets/Art/Imported/recruits/bowman.glb");
            catalog.Worker = LoadModel("Assets/Art/Imported/recruits/worker.glb");
            catalog.Warhorse = LoadModel("Assets/Art/Imported/recruits/warhorse.glb") ?? LoadModel("Assets/Art/Imported/units/horse.glb");
            catalog.Trebuchet = LoadModel("Assets/Art/Imported/recruits/trebuchet.glb");
            catalog.MeleeReference = LoadModel("Assets/Art/Imported/recruits/guard.glb");
            var motions = new List<ArtCatalog.MotionSet>();
            foreach (var model in new[] { catalog.EastGuard, catalog.Pikeman, catalog.Bowman,
                catalog.Worker, catalog.Warhorse, catalog.MeleeReference })
            {
                if (model == null) throw new InvalidOperationException("Missing animated GLB. Run unity/sync-assets before importing.");
                var clips = new List<AnimationClip>();
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(model)))
                    if (asset is AnimationClip clip) clips.Add(clip);
                if (clips.Count == 0 && model.GetComponentInChildren<Animation>(true) == null)
                    Debug.LogWarning("[Zhulu] No animation clips found in " + model.name);
                motions.Add(new ArtCatalog.MotionSet { Model = model, Clips = clips.ToArray() });
            }
            catalog.Motions = motions.ToArray();

            // Nature & landmarks
            catalog.StoneArchBridge = LoadModel("Assets/Art/Imported/east/stone-arch-bridge.glb");
            catalog.MountainPeak = LoadModel("Assets/Art/Imported/east/snowy-mountain-peak.glb");
            catalog.Trees = LoadList(
                "Assets/Art/Imported/east/fir-tree.glb",
                "Assets/Art/Imported/east/cypress-tree.glb",
                "Assets/Art/Imported/east/japanese-black-pine-tree.glb");
            catalog.Cliffs = LoadList(
                "Assets/Art/Imported/east/granite-cliff-rock.glb",
                "Assets/Art/Imported/east/basalt-column-rock.glb");
            catalog.Boulders = LoadList("Assets/Art/Imported/east/mossy-boulder.glb");

            foreach (var model in new[] { catalog.EastBase, catalog.EastCamp, catalog.EastMine, catalog.EastWorkshop, catalog.EastTower,
                catalog.EastDecorHouse, catalog.Trebuchet, catalog.StoneArchBridge, catalog.MountainPeak })
                if (model == null) throw new InvalidOperationException("Missing GLB in Assets/Art/Imported. Run unity/sync-assets.");

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Zhulu] ArtCatalog built and linked to Assets/Art/Imported/ GLB models.");
            return catalog;
        }

        [MenuItem("逐鹿 (Zhulu)/2. 一键生成仿真 3D 战场场景 (Battlefield)")]
        public static void CreateBattlefieldScene()
        {
            MobileLandscapeBuild.Apply();
            PlayerSettings.companyName = "zhuiyun";
            PlayerSettings.productName = "逐鹿";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.zhuiyun.zhulu");
            PlayerSettings.bundleVersion = "0.7.1";
            PlayerSettings.Android.bundleVersionCode = 10;
            var crest = Brand("ZhuluIcon");
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { crest }, IconKind.Application);
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            ArtCatalog catalog = BuildArtCatalog();
            EnsureFolder("Assets/Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Camera cam = Camera.main;
            RtsCameraController camCtrl = null;
            if (cam != null)
            {
                camCtrl = cam.gameObject.AddComponent<RtsCameraController>();
                cam.farClipPlane = 600f;
            }

            var hostGo = new GameObject("GameHost");
            var rig = hostGo.AddComponent<ZhuluAtmosphereRig>();
            rig.SunLight = UnityEngine.Object.FindFirstObjectByType<Light>();

            var bootstrap = hostGo.AddComponent<BattleBootstrap>();
            bootstrap.Catalog = catalog;
            bootstrap.TitleArt = Brand("ZhuluTitle");
            bootstrap.ValleyArt = Brand("PeachValley");
            bootstrap.MapArt = Brand("Provinces");
            bootstrap.OrdersArt = Brand("Orders");
            bootstrap.Crest = crest;
            bootstrap.PaintedScenery = CreateOrLoadMaterial("Assets/Art/Materials/ZhuluPainted.mat", "Zhulu/URP/Painted");
            bootstrap.Blueprint = CreateOrLoadMaterial("Assets/Art/Materials/ZhuluBlueprint.mat", "Zhulu/URP/Blueprint");
            bootstrap.CameraController = camCtrl;
            bootstrap.AtmosphereRig = rig;
            bootstrap.InitialArmy = 12;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log($"[Zhulu] Created {ScenePath}. Press Play to enter the URP 3D battlefield.");
        }

        /// <summary>
        /// Headless entry point invoked by game-ci/unity-builder on GitHub Actions.
        /// </summary>
        public static void BuildAndroidCI()
        {
            CreateBattlefieldScene();
            SaveRoundTrip.Check();

            string outputPath = GetArg("-customBuildPath") ?? "build/Android/zhulu-unity.apk";
            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"[Zhulu] Android CI build failed: {report.summary.result} (errors: {report.summary.totalErrors})");
            }

            Debug.Log($"[Zhulu] Android CI build succeeded: {outputPath} ({report.summary.totalSize} bytes)");
        }

        private static Texture2D Brand(string name)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Brand/" + name + ".png");
            if (tex == null) throw new InvalidOperationException("Missing brand texture " + name);
            return tex;
        }

        private static string GetArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return null;
        }

        private static Material CreateOrLoadMaterial(string path, string shaderName)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException("Missing shader " + shaderName);
            if (mat != null)
            {
                if (mat.shader != shader) { mat.shader = shader; EditorUtility.SetDirty(mat); }
                return mat;
            }
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static GameObject LoadModel(string assetPath) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);

        private static GameObject[] LoadList(params string[] paths)
        {
            var list = new List<GameObject>();
            foreach (string p in paths)
            {
                var go = LoadModel(p);
                if (go != null) list.Add(go);
            }
            return list.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
