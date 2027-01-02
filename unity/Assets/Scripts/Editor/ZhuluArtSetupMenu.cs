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
    /// into ArtCatalog, and generate the playable campaign scene.
    /// </summary>
    public static class ZhuluArtSetupMenu
    {
        internal const string CatalogPath = "Assets/Resources/" + ArtCatalog.LegacyResource + ".asset";
        private const string FieldPath = "Assets/Resources/" + ArtCatalog.FieldResource + ".asset";
        private const string TerrainMatPath = "Assets/Art/Materials/ZhuluTerrainPBR.mat";
        private const string WaterMatPath = "Assets/Art/Materials/ZhuluRiverWater.mat";
        private const string ScenePath = "Assets/Scenes/Campaign.unity";
        private const string PipelinePath = "Assets/Art/Settings/ZhuluMobile.asset";
        private const string RendererPath = "Assets/Art/Settings/ZhuluRenderer.asset";

        // Check each imported source by its full project path during editor builds.
        internal static T WorldAsset<T>(string file) where T : UnityEngine.Object
        {
            string path = "Assets/Resources/ZhuluWorld/" + file;
            var item = AssetDatabase.LoadAssetAtPath<T>(path);
            if (item == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                item = AssetDatabase.LoadAssetAtPath<T>(path);
            }
            if (item == null) throw new InvalidOperationException($"Missing {typeof(T).Name} at {path}");
            return item;
        }

        private static void BindWorldAssets(ArtCatalog catalog)
        {
            // Rules, card images, models and tiles stay out of the scene dependency graph.
            catalog.WorldShader = WorldAsset<Shader>("WorldMap.shader");
        }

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
            // A clean checkout imports the models before this first URP setup. Have
            // glTFast rebuild embedded materials with the active pipeline.
            if (changed && AssetDatabase.IsValidFolder("Assets/Art/Imported"))
            {
                foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/Art/Imported", "Assets/Art/FieldKit", "Assets/Art/HanGround", "Assets/Art/HanUnits", "Assets/Art/HanBuildings", "Assets/Art/HanScenery" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
            }
        }

        [MenuItem("逐鹿 (Zhulu)/1. 一键构建 URP 材质与 ArtCatalog")]
        public static ArtCatalog BuildArtCatalog()
        {
            EnsureFolder("Assets/Art");
            EnsureFolder("Assets/Art/Materials");
            EnsureFolder("Assets/Resources/ZhuluCampaign");
            ActivatePipeline();

            Material terrainMat = CreateOrLoadMaterial(TerrainMatPath, "Zhulu/URP/TerrainPBR");
            Material waterMat = CreateOrLoadMaterial(WaterMatPath, "Zhulu/URP/RiverWater");

            var catalog = AssetDatabase.LoadAssetAtPath<ArtCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ArtCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            var groundAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/HanGround/PeachAtlas.png");
            if(groundAtlas==null) throw new InvalidOperationException("Missing terrain painting");
            terrainMat.SetTexture("_Atlas", groundAtlas);
            terrainMat.enableInstancing = waterMat.enableInstancing = true;
            EditorUtility.SetDirty(terrainMat);
            EditorUtility.SetDirty(waterMat);
            catalog.LandTiles = LoadList(
                "Assets/Art/HanGround/cliff-block-rock.glb",
                "Assets/Art/HanGround/ground-riveropen.glb",
                "Assets/Art/HanGround/ground-pathrocks.glb",
                "Assets/Art/HanGround/path-stone.glb",
                "Assets/Art/HanGround/platform-grass.glb",
                "Assets/Art/HanGround/platform-beach.glb",
                "Assets/Art/HanGround/platform-stone.glb");
            if(catalog.LandTiles.Length!=7) throw new InvalidOperationException("Incomplete HanGround");

            catalog.TerrainMaterial = terrainMat;
            catalog.WaterMaterial = waterMat;
            catalog.HanModelMaterial = CreateOrLoadMaterial("Assets/Art/Materials/ZhuluHanModel.mat", "Zhulu/URP/HanModel");
            HanModelCheck.Validate();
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
            catalog.Wall = LoadModel("Assets/Art/FieldKit/wall_straight.gltf");
            catalog.Gate = LoadModel("Assets/Art/FieldKit/wall_straight_gate.gltf");
            catalog.Palisade = LoadModel("Assets/Art/FieldKit/fence_wood_straight.gltf");
            catalog.Stakes = LoadModel("Assets/Art/FieldKit/fence_wood_straight_gate.gltf");
            catalog.Grain = LoadModel("Assets/Art/FieldKit/building_grain.gltf");
            catalog.Scaffold = LoadModel("Assets/Art/FieldKit/building_scaffolding.gltf");
            catalog.RockShot = LoadModel("Assets/Art/FieldKit/projectile_catapult.gltf");
            catalog.Gunboat = LoadModel("Assets/Art/FieldKit/chinese-junk-ship.glb");
            catalog.Ram = LoadModel("Assets/Art/FieldKit/medieval-battering-ram.glb");
            catalog.Arrow = LoadModel("Assets/Art/FieldKit/arrow.gltf");
            catalog.Crossbow = LoadModel("Assets/Art/FieldKit/crossbow_2handed.gltf");
            catalog.Target = LoadModel("Assets/Art/FieldKit/target.gltf");
            catalog.Barrel = LoadModel("Assets/Art/FieldKit/barrel.gltf");
            catalog.Flag = LoadModel("Assets/Art/FieldKit/flag_red.gltf");
            catalog.Racks = LoadModel("Assets/Art/FieldKit/weaponrack.gltf");
            catalog.Sack = LoadModel("Assets/Art/FieldKit/sack.gltf");
            catalog.Ore = LoadModel("Assets/Art/FieldKit/resource_stone.gltf");
            catalog.Timber = LoadModel("Assets/Art/FieldKit/resource_lumber.gltf");
            catalog.Cart = LoadModel("Assets/Art/FieldKit/wheelbarrow.gltf");
            catalog.Arrows = LoadModel("Assets/Art/FieldKit/bucket_arrows.gltf");
            catalog.Chest = LoadModel("Assets/Art/FieldKit/crate_long_A.gltf");
            catalog.Well = LoadModel("Assets/Art/FieldKit/building_well_red.gltf");
            catalog.Tent = LoadModel("Assets/Art/FieldKit/tent.gltf");
            catalog.StoneFence = LoadModel("Assets/Art/FieldKit/fence_stone_straight.gltf");
            catalog.Jetty = LoadModel("Assets/Art/FieldKit/building_bridge_B.gltf");

            // Archived rigs and buildings stay available to the editor and source
            // validation, but no catalog, scene or player references them.
            foreach (string path in new [] {
                "Assets/Art/Imported/east/medieval-stone-castle.glb",
                "Assets/Art/Imported/east/medieval-house.glb",
                "Assets/Art/Imported/east/medieval-windmill.glb",
                "Assets/Art/Imported/east/medieval-blacksmith-forge.glb",
                "Assets/Art/Imported/east/medieval-stone-watchtower.glb",
                "Assets/Art/Imported/recruits/plate.glb" })
                if (!File.Exists(path)) Debug.LogWarning("[Zhulu] Optional reference missing " + path);

            // Units
            catalog.EastGuard = LoadModel("Assets/Art/Imported/recruits/lamellar.glb") ?? LoadModel("Assets/Art/Imported/recruits/guard.glb");
            catalog.Pikeman = LoadModel("Assets/Art/Imported/recruits/pikeman.glb");
            catalog.Bowman = LoadModel("Assets/Art/Imported/recruits/bowman.glb");
            catalog.Worker = LoadModel("Assets/Art/Imported/recruits/worker.glb");
            catalog.Warhorse = LoadModel("Assets/Art/Imported/recruits/warhorse.glb") ?? LoadModel("Assets/Art/Imported/units/horse.glb");
            catalog.Trebuchet = LoadModel("Assets/Art/Imported/recruits/trebuchet.glb");
            catalog.MeleeReference = LoadModel("Assets/Art/Imported/recruits/guard.glb");
            catalog.Buildings=HanBuildingAssets.Load(catalog);
            catalog.CombatLibrary = LoadModel("Assets/Art/FieldKit/MotionLibrary.glb");
            catalog.Troops=HanTroopAssets.Load();
            var motions = new List<ArtCatalog.MotionSet>();
            var animated = new List<GameObject>{ catalog.EastGuard, catalog.Pikeman, catalog.Bowman,
                catalog.Worker, catalog.Warhorse, catalog.MeleeReference, catalog.CombatLibrary };
            animated.AddRange(catalog.Troops.Animated());
            foreach (var model in animated)
            {
                if (motions.Exists(s => s.Model == model)) continue;
                if (model == null) throw new InvalidOperationException("Missing animated GLB. Run unity/sync-assets before importing.");
                var clips = new List<AnimationClip>();
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(model)))
                    if (asset is AnimationClip clip) clips.Add(clip);
                if (clips.Count == 0 && model.GetComponentInChildren<Animation>(true) == null)
                    throw new InvalidOperationException("[Zhulu] No animation clips found in " + model.name);
                motions.Add(new ArtCatalog.MotionSet { Model = model, Clips = clips.ToArray() });
            }
            catalog.Motions = motions.ToArray();
            BindWorldAssets(catalog);

            // Nature & landmarks
            catalog.StoneArchBridge = LoadModel("Assets/Art/Imported/east/stone-arch-bridge.glb");
            catalog.MountainPeak = LoadModel("Assets/Art/Imported/east/snowy-mountain-peak.glb");
            // Tree and ground-cover LODs resolve by resource ID only in the current view.
            catalog.Trees = Array.Empty<GameObject>();
            catalog.Cliffs = LoadList(
                "Assets/Art/Imported/east/granite-cliff-rock.glb",
                "Assets/Art/Imported/east/basalt-column-rock.glb");
            catalog.Boulders = LoadList("Assets/Art/Imported/east/mossy-boulder.glb");

            foreach (var model in new[] { catalog.EastBase, catalog.EastCamp, catalog.EastMine, catalog.EastWorkshop, catalog.EastTower,
                catalog.EastDecorHouse, catalog.Trebuchet, catalog.StoneArchBridge, catalog.MountainPeak })
                if (model == null) throw new InvalidOperationException("Missing GLB in Assets/Art/Imported. Run unity/sync-assets.");

            catalog.LegacyOnDemand = false;
            EditorUtility.SetDirty(catalog);
            BuildFieldCatalog(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Zhulu] ArtCatalog built and linked to Assets/Art/Imported/ GLB models.");
            return catalog;
        }

        // Only shared terrain, effects and small projectiles belong here.
        // Scenery identifiers are strings. Each Han3D model is resolved separately.
        private static void BuildFieldCatalog(ArtCatalog source)
        {
            var field = AssetDatabase.LoadAssetAtPath<ArtCatalog>(FieldPath);
            if (field == null)
            {
                field = ScriptableObject.CreateInstance<ArtCatalog>();
                AssetDatabase.CreateAsset(field, FieldPath);
            }
            field.LegacyOnDemand = true;
            field.TerrainMaterial = source.TerrainMaterial;
            field.WaterMaterial = source.WaterMaterial;
            field.Markers = source.Markers;
            field.Dust = source.Dust;
            field.UnitInk = source.UnitInk;
            field.HanModelMaterial = source.HanModelMaterial;
            field.WorldShader = source.WorldShader;
            field.LandTiles = source.LandTiles;
            field.Landmarks = source.Landmarks;
            field.StoneArchBridge = source.StoneArchBridge;
            field.Trees = source.Trees;
            field.Cliffs = source.Cliffs;
            field.Boulders = source.Boulders;
            field.MountainPeak = source.MountainPeak;
            field.Arrow = source.Arrow;
            field.RockShot = source.RockShot;
            EditorUtility.SetDirty(field);
        }

        private static void VerifyArtDependencies()
        {
            var field = Resources.Load<ArtCatalog>(ArtCatalog.FieldResource);
            if (field == null || !field.LegacyOnDemand || field.HanModelMaterial == null ||
                field.LandTiles?.Length != 7 ||
                field.Arrow == null || field.RockShot == null ||
                Resources.Load<ArtCatalog>(ArtCatalog.LegacyResource) == null)
                throw new InvalidOperationException("Incomplete battle resource catalogs");

            foreach (var root in new[] { ScenePath, FieldPath })
            {
                string[] dependencies = AssetDatabase.GetDependencies(root, true);
                foreach (string path in dependencies)
                {
                    if (path == CatalogPath || (root == ScenePath && path == FieldPath) ||
                        path.Contains("/ZhuluWorld/Stream/") || path.Contains("/Resources/Han3D/") ||
                        path.Contains("/HanScenery/") || path.Contains("/HanBuildings/") ||
                        path.Contains("/HanUnits/") || path.Contains("/Imported/recruits/") ||
                        path.EndsWith("medieval-battering-ram.glb") || path.EndsWith("chinese-junk-ship.glb"))
                        throw new InvalidOperationException($"Unexpected eager dependency of {root}: {path}");
                }
                Debug.Log($"[Zhulu] Dependency check passed: {root} ({dependencies.Length} paths)");
            }
        }

        [MenuItem("逐鹿 (Zhulu)/2. 生成万里山河场景")]
        public static void CreateCampaignScene()
        {
            var target=EditorUserBuildSettings.activeBuildTarget;
            PlayerSettings.companyName = "zhuiyun";
            PlayerSettings.productName = "逐鹿";
            PlayerSettings.bundleVersion = "0.9.9";
            if(target==BuildTarget.StandaloneOSX) MacPlayerSettings.Apply();
            if(target==BuildTarget.Android || target==BuildTarget.iOS) MobileLandscapeBuild.Apply(target);
            if(target==BuildTarget.Android)
            {
                PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.zhuiyun.zhulu");
                PlayerSettings.Android.bundleVersionCode = 27;
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            }
            var crest = Brand("ZhuluIcon");
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { crest }, IconKind.Application);
            BuildArtCatalog();
            EnsureFolder("Assets/Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            Camera cam = Camera.main;
            if(cam!=null){cam.cullingMask=0;cam.clearFlags=CameraClearFlags.SolidColor;}
            var hostGo=new GameObject("万里山河");
            var bootstrap = hostGo.AddComponent<RealmBootstrap>();
            // The menu and the world atlas never need the battle catalog.
            bootstrap.TitleArt = Brand("ZhuluTitle");
            bootstrap.ValleyArt = Brand("PeachValley");
            bootstrap.MapArt = Brand("Provinces");
            bootstrap.OrdersArt = Brand("Orders");
            bootstrap.Crest = crest;
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save battlefield scene");
            VerifyArtDependencies();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log($"[Zhulu] Created {ScenePath}. Press Play to enter the campaign map.");
        }

        // Both players stage the same resources, generate the same scene and
        // exercise the same save round-trip before invoking Unity's packager.
        public static void BuildAndroidCI() => BuildCampaign(BuildTarget.Android);
        public static void BuildAndroidDeviceQA() => BuildCampaign(BuildTarget.Android,AndroidArchitecture.ARM64);
        public static void BuildAndroidEmulatorQA() => BuildCampaign(BuildTarget.Android,AndroidArchitecture.X86_64);
        public static void BuildMacOSCI() => BuildCampaign(BuildTarget.StandaloneOSX);

        private static void BuildCampaign(BuildTarget target,
            AndroidArchitecture androidAbis=AndroidArchitecture.ARM64 | AndroidArchitecture.X86_64)
        {
            if(EditorUserBuildSettings.activeBuildTarget!=target)
                throw new InvalidOperationException($"Use -buildTarget {target} before importing the project.");
            bool mac=target==BuildTarget.StandaloneOSX;
            MobileModelTextures.Prepare();
            CreateCampaignScene();
            MobileModelTextures.Validate();
            SaveRoundTrip.Check();

            if(!mac)
            {
                if(Application.isBatchMode && Application.platform==RuntimePlatform.LinuxEditor)
                {
                    Environment.SetEnvironmentVariable("DOTNET_PROCESSOR_COUNT","2");
                    Environment.SetEnvironmentVariable("DOTNET_EnableDiagnostics","0");
                }
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = androidAbis;
                PlayerSettings.Android.buildApkPerCpuArchitecture = false;
            }

            string outputPath=GetArg("-customBuildPath") ??
                (mac ? "build/StandaloneOSX/Zhulu.app" : "build/Android/zhulu-unity.apk");
            if(mac && !outputPath.EndsWith(".app",StringComparison.OrdinalIgnoreCase)) outputPath+=".app";
            string dir=Path.GetDirectoryName(outputPath);
            if(!string.IsNullOrEmpty(dir))Directory.CreateDirectory(dir);
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=new[]{ScenePath},
                locationPathName=outputPath,
                target=target,
                options=BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded)
                throw new Exception($"[Zhulu] {target} build failed: {report.summary.result} (errors: {report.summary.totalErrors})");
            if(mac)
            {
                if(!File.Exists(Path.Combine(outputPath,"Contents","Info.plist")))
                    throw new InvalidDataException("Missing macOS application at "+outputPath);
                Debug.Log($"[Zhulu] macOS CI build succeeded: {outputPath} ({report.summary.totalSize} bytes)");
            }
            else Debug.Log($"[Zhulu] Android CI build succeeded: {outputPath} (APK: {new FileInfo(outputPath).Length} bytes; build report total: {report.summary.totalSize} bytes)");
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

        private static GameObject LoadModel(string assetPath)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (assetPath.StartsWith("Assets/Art/FieldKit/", StringComparison.Ordinal) &&
                (model == null || model.GetComponentInChildren<Renderer>(true) == null))
                throw new InvalidOperationException("Missing field model or renderer at " + assetPath);
            return model;
        }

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
