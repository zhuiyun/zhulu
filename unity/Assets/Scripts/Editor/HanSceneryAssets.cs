using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Zhulu.Simulation;
using Zhulu.Presentation;

namespace Zhulu.Editor
{
    // Keep names, not references to all twelve maps' textures, in the shared catalog.
    internal static class HanSceneryAssets
    {
        public static string[] Load()
        {
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            foreach (MapKind region in Enum.GetValues(typeof(MapKind)))
                foreach (var item in HanScenery.Layout(region))
                {
                    if (!paths.Add(item.Model)) continue;
                    string path = "Assets/Art/HanScenery/Resources/" + item.Model + ".glb";
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null || prefab.GetComponentInChildren<Renderer>(true) == null)
                        throw new InvalidOperationException("Missing scenery asset or renderer at " + path);
                }
            var result = new string[paths.Count];
            paths.CopyTo(result);
            return result;
        }
    }
}
