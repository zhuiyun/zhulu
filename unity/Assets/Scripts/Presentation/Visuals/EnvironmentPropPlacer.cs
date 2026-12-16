using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Populates the 3D battlefield with realistic bridges, forests, cliff rocks,
    /// river boulders and distant mountain peaks driven deterministically by the map seed.
    /// </summary>
    public static class EnvironmentPropPlacer
    {
        private static readonly int[] BridgeRows = { 7, 25, 43 };

        public static GameObject Populate(FordMapSim map, ArtCatalog catalog, uint seed, long tick)
        {
            var root = new GameObject("EnvironmentProps");
            if (catalog == null) return root;

            var rng = new System.Random((int)(seed ^ 0x517CC1B7u));

            // 1. Place realistic stone arch bridges on all 6 river crossings
            if (catalog.StoneArchBridge != null)
            {
                foreach (int row in BridgeRows)
                {
                    foreach (int col in new[] { 27, 57 })
                    {
                        if (map.TerrainAt(col, row, tick) != TerrainType.Bridge) continue;
                        // The imported arch runs along local X. Its deck is at
                        // y=0.215 in the middle, with a 1.90 unit span.
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(col, row), tick, -0.86f);
                        var bridge = Object.Instantiate(catalog.StoneArchBridge, pos, Quaternion.identity, root.transform);
                        bridge.name = $"Bridge_{col}_{row}";
                        bridge.transform.localScale = new Vector3(9.5f, 4.2f, 5.8f);
                    }
                }
            }

            // 2. Scatter forests, boulders and cliff outcrops with deterministic variation
            for (int y = 2; y < FordMapSim.Height - 2; y += 2)
            {
                for (int x = 2; x < FordMapSim.Width - 2; x += 2)
                {
                    TerrainType t = map.TerrainAt(x, y, tick);
                    if (t == TerrainType.Forest && catalog.Trees != null && catalog.Trees.Length > 0 && rng.NextDouble() < 0.68)
                    {
                        var prefab = catalog.Trees[rng.Next(catalog.Trees.Length)];
                        if (prefab == null) continue;
                        double ox = (rng.NextDouble() - 0.5) * 1.4;
                        double oy = (rng.NextDouble() - 0.5) * 1.4;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x + ox, y + oy), tick);
                        var tree = Object.Instantiate(prefab, pos, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), root.transform);
                        NormalizeScale(tree, (float)(4.2 + rng.NextDouble() * 2.6));
                    }
                    else if (t == TerrainType.Cliff && catalog.Cliffs != null && catalog.Cliffs.Length > 0 && rng.NextDouble() < 0.45)
                    {
                        var prefab = catalog.Cliffs[rng.Next(catalog.Cliffs.Length)];
                        if (prefab == null) continue;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x, y), tick, -0.4f);
                        var rock = Object.Instantiate(prefab, pos, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), root.transform);
                        NormalizeScale(rock, (float)(5.5 + rng.NextDouble() * 3.0));
                    }
                    else if (t == TerrainType.Mud && catalog.Boulders != null && catalog.Boulders.Length > 0 && rng.NextDouble() < 0.14)
                    {
                        var prefab = catalog.Boulders[rng.Next(catalog.Boulders.Length)];
                        if (prefab == null) continue;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x, y), tick, -0.1f);
                        var boulder = Object.Instantiate(prefab, pos, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), root.transform);
                        NormalizeScale(boulder, (float)(1.6 + rng.NextDouble() * 1.1));
                    }
                }
            }

            // 3. Distant horizon mountain peaks framing the valley for epic scale
            if (catalog.MountainPeak != null)
            {
                Vector3[] peaks =
                {
                    new Vector3(-28f, -1f, 22f), new Vector3(-22f, -1f, 84f),
                    new Vector3(196f, -1f, 18f), new Vector3(192f, -1f, 86f),
                    new Vector3(84f, -2f, 128f), new Vector3(36f, -2f, 132f), new Vector3(132f, -2f, 130f)
                };
                for (int i = 0; i < peaks.Length; i++)
                {
                    var peak = Object.Instantiate(catalog.MountainPeak, peaks[i], Quaternion.Euler(0f, i * 53f, 0f), root.transform);
                    peak.name = $"HorizonPeak_{i}";
                    NormalizeScale(peak, 34f + (i % 3) * 10f);
                }
            }

            return root;
        }

        public static void NormalizeHeight(GameObject instance, float targetHeight)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            if (bounds.size.y <= 0.001f) return;
            float ratio = targetHeight / bounds.size.y;
            float feet = bounds.min.y - instance.transform.position.y;
            instance.transform.localScale *= ratio;
            instance.transform.position -= Vector3.up * (feet * ratio);
        }

        public static void NormalizeScale(GameObject instance, float targetMaxExtent)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            float maxDim = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (maxDim > 0.001f)
            {
                float scale = targetMaxExtent / maxDim;
                instance.transform.localScale *= scale;
                // Re-seat bottom of mesh onto ground plane
                Bounds scaled = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) scaled.Encapsulate(renderers[i].bounds);
                float lift = instance.transform.position.y - scaled.min.y;
                instance.transform.position += Vector3.up * lift;
            }
        }
    }
}
