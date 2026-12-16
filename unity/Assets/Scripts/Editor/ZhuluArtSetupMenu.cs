using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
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

        [MenuItem("逐鹿 (Zhulu)/1. 一键构建 URP 材质与 ArtCatalog")]
        public static ArtCatalog BuildArtCatalog()
        {
            EnsureFolder("Assets/Art");
            EnsureFolder("Assets/Art/Materials");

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

            // Kingdom East (Tang/Song architecture)
            catalog.EastBase = LoadModel("Assets/Art/Imported/east/chinese-palace-hall.glb");
            catalog.EastCamp = LoadModel("Assets/Art/Imported/east/chinese-courtyard-house.glb");
            catalog.EastMine = LoadModel("Assets/Art/Imported/east/ancient-chinese-house.glb");
            catalog.EastWorkshop = LoadModel("Assets/Art/Imported/east/chinese-garden-pavilion.glb");
            catalog.EastTower = LoadModel("Assets/Art/Imported/east/chinese-pagoda.glb");
            catalog.EastDecorHouse = LoadModel("Assets/Art/Imported/east/ancient-chinese-house.glb");

            // Kingdom West (Medieval stone architecture)
            catalog.WestBase = LoadModel("Assets/Art/Imported/east/medieval-stone-castle.glb");
            catalog.WestCamp = LoadModel("Assets/Art/Imported/east/medieval-house.glb");
            catalog.WestMine = LoadModel("Assets/Art/Imported/east/medieval-windmill.glb");
            catalog.WestWorkshop = LoadModel("Assets/Art/Imported/east/medieval-blacksmith-forge.glb");
            catalog.WestTower = LoadModel("Assets/Art/Imported/east/medieval-stone-watchtower.glb");
            catalog.WestDecorHouse = LoadModel("Assets/Art/Imported/east/medieval-house.glb");

            // Industry architecture
            catalog.IndustryBase = LoadModel("Assets/Art/Imported/buildings/factory_a.glb");
            catalog.IndustryCamp = LoadModel("Assets/Art/Imported/buildings/factory_h.glb");
            catalog.IndustryWorkshop = LoadModel("Assets/Art/Imported/buildings/factory_h.glb");
            catalog.IndustryChimney = LoadModel("Assets/Art/Imported/buildings/chimney.glb");

            // Units
            catalog.WestGuard = LoadModel("Assets/Art/Imported/recruits/plate.glb") ?? LoadModel("Assets/Art/Imported/recruits/guard.glb");
            catalog.EastGuard = LoadModel("Assets/Art/Imported/recruits/lamellar.glb") ?? LoadModel("Assets/Art/Imported/recruits/guard.glb");
            catalog.Pikeman = LoadModel("Assets/Art/Imported/recruits/pikeman.glb");
            catalog.Bowman = LoadModel("Assets/Art/Imported/recruits/bowman.glb");
            catalog.Worker = LoadModel("Assets/Art/Imported/recruits/worker.glb");
            catalog.Warhorse = LoadModel("Assets/Art/Imported/recruits/warhorse.glb") ?? LoadModel("Assets/Art/Imported/units/horse.glb");
            catalog.Trebuchet = LoadModel("Assets/Art/Imported/recruits/trebuchet.glb");
            catalog.IndustrialSoldier = LoadModel("Assets/Art/Imported/units/industrial.glb");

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

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Zhulu] ArtCatalog built and linked to Assets/Art/Imported/ GLB models.");
            return catalog;
        }

        [MenuItem("逐鹿 (Zhulu)/2. 一键生成仿真 3D 战场场景 (Battlefield)")]
        public static void CreateBattlefieldScene()
        {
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
            bootstrap.CameraController = camCtrl;
            bootstrap.AtmosphereRig = rig;
            bootstrap.InitialArmy = 12;

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[Zhulu] Created {ScenePath}. Press Play to enter the URP 3D battlefield.");
        }

        /// <summary>
        /// Headless entry point invoked by game-ci/unity-builder on GitHub Actions.
        /// </summary>
        public static void BuildAndroidCI()
        {
            CreateBattlefieldScene();

            PlayerSettings.companyName = "zhuiyun";
            PlayerSettings.productName = "逐鹿";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.zhuiyun.zhulu");
            PlayerSettings.bundleVersion = "0.6.0";
            PlayerSettings.Android.bundleVersionCode = 6;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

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
            if (mat != null) return mat;
            Shader shader = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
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
