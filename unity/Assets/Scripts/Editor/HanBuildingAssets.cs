using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Zhulu.Presentation;
using Zhulu.Simulation;

namespace Zhulu.Editor
{
    public static class HanBuildingAssets
    {
        public static HanBuildings Load(ArtCatalog catalog)
        {
            var buildings = new HanBuildings
            {
                Hall = catalog.EastBase, Barracks = catalog.EastCamp,
                Depot = catalog.EastMine, Pagoda = catalog.EastTower,
                Residence = catalog.EastWorkshop, Fields = catalog.Grain
            };

            // Check authored assets before shipping. A missing building must not silently
            // pick a generic house from a legacy scene during the editor build.
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Check(string kind)
            {
                string resource = HanBuildings.ResourcePath(kind);
                string path = resource == null ? AssetDatabase.GetAssetPath(buildings.Prefab(kind)) :
                    "Assets/Art/HanBuildings/Resources/" + resource + ".glb";
                var model = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model == null || model.GetComponentInChildren<Renderer>(true) == null)
                    throw new InvalidOperationException($"Missing building art for {kind} at {path}");
                if (!paths.Add(path))
                    throw new InvalidOperationException($"Shared building mesh for {kind} at {path}");
            }

            Check("base");
            foreach (string kind in FordEconomySim.BuildableKinds) Check(kind);
            return buildings;
        }
    }
}
