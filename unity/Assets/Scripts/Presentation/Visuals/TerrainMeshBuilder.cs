using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Builds a continuous 3D URP terrain mesh and water plane directly from FordMapSim.
    /// Map coordinates (0..84, 0..50) map to Unity world (X*2, height*2, Z*2).
    /// </summary>
    public static class TerrainMeshBuilder
    {
        public const float CellScale = 2.0f;
        public const float HeightScale = 2.0f;

        public static Vector3 SimToWorld(FordMapSim map, Vec2 pos, long tick, float yOffset = 0f)
        {
            float h = (float)map.SampleHeight(pos.X, pos.Y, tick) * HeightScale;
            return new Vector3((float)pos.X * CellScale, h + yOffset, (float)pos.Y * CellScale);
        }

        public static Vec2 WorldToSim(Vector3 worldPos) =>
            new Vec2(worldPos.x / CellScale, worldPos.z / CellScale);

        public static GameObject CreateTerrainObject(FordMapSim map, long tick, Material terrainMat = null, Material waterMat = null)
        {
            var root = new GameObject("BattlefieldTerrain");

            int w = FordMapSim.Width;
            int h = FordMapSim.Height;
            var vertices = new Vector3[w * h];
            var colors = new Color[w * h];
            var uvs = new Vector2[w * h];
            var indices = new int[(w - 1) * (h - 1) * 6];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float elev = (float)map.SampleHeight(x, y, tick) * HeightScale;
                    vertices[i] = new Vector3(x * CellScale, elev, y * CellScale);
                    uvs[i] = new Vector2(x / (float)(w - 1), y / (float)(h - 1));
                    colors[i] = ColorForTerrain(map.TerrainAt(x, y, tick));
                }
            }

            int t = 0;
            for (int y = 0; y < h - 1; y++)
            {
                for (int x = 0; x < w - 1; x++)
                {
                    int i0 = y * w + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + w;
                    int i3 = i2 + 1;
                    indices[t++] = i0; indices[t++] = i2; indices[t++] = i1;
                    indices[t++] = i1; indices[t++] = i2; indices[t++] = i3;
                }
            }

            var mesh = new Mesh { name = "FordTerrainMesh", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var mf = root.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = root.AddComponent<MeshRenderer>();
            mr.sharedMaterial = terrainMat != null ? terrainMat : CreateDefaultMaterial(new Color(0.54f, 0.57f, 0.36f));
            var mc = root.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;

            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "RiverWater";
            water.transform.SetParent(root.transform, false);
            water.transform.position = new Vector3((w - 1) * CellScale * 0.5f, -0.35f, (h - 1) * CellScale * 0.5f);
            water.transform.localScale = new Vector3((w * CellScale) / 10f, 1f, (h * CellScale) / 10f);
            Object.Destroy(water.GetComponent<Collider>());
            water.GetComponent<MeshRenderer>().sharedMaterial = waterMat != null ? waterMat : CreateDefaultMaterial(new Color(0.16f, 0.37f, 0.44f, 0.85f));

            return root;
        }

        private static Color ColorForTerrain(TerrainType type) => type switch
        {
            TerrainType.Road => new Color(0.76f, 0.66f, 0.47f),
            TerrainType.Bridge => new Color(0.86f, 0.79f, 0.62f),
            TerrainType.Slope => new Color(0.45f, 0.46f, 0.31f),
            TerrainType.Forest => new Color(0.25f, 0.35f, 0.21f),
            TerrainType.Mud => new Color(0.52f, 0.45f, 0.29f),
            TerrainType.Ford => new Color(0.51f, 0.67f, 0.65f),
            TerrainType.Water => new Color(0.16f, 0.36f, 0.44f),
            TerrainType.Cliff => new Color(0.39f, 0.25f, 0.19f),
            _ => new Color(0.54f, 0.57f, 0.36f)
        };

        private static Material CreateDefaultMaterial(Color tint)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { color = tint };
            return mat;
        }
    }
}
