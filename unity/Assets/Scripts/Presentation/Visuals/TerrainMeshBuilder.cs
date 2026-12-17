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

        public static GameObject CreateTerrainObject(FordMapSim map, long tick, Material terrainMat = null, Material waterMat = null,
            MapKind region = MapKind.Valley)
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
                    colors[i] = ColorForTerrain(map.TerrainAt(x, y, tick),region);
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

        private static Color ColorForTerrain(TerrainType type,MapKind region) => type switch
        {
            TerrainType.Road => new Color(.94f,.71f,.39f),
            TerrainType.Bridge => new Color(.85f,.69f,.52f),
            TerrainType.Slope => region==MapKind.Oasis ? new Color(.92f,.58f,.26f) : new Color(.54f,.57f,.29f),
            TerrainType.Forest => region==MapKind.Plateau ? new Color(.79f,.32f,.08f) : new Color(.13f,.40f,.19f),
            TerrainType.Mud => new Color(.52f,.33f,.18f),
            TerrainType.Ford => new Color(.41f,.86f,.72f),
            TerrainType.Water => new Color(.08f,.48f,.6f),
            TerrainType.Cliff => region==MapKind.Bay ? new Color(.73f,.29f,.16f) : new Color(.42f,.36f,.34f),
            _ => region switch {
                MapKind.Ridge => new Color(.44f,.59f,.36f),
                MapKind.River => new Color(.56f,.74f,.19f),
                MapKind.Plateau => new Color(.85f,.56f,.21f),
                MapKind.Oasis => new Color(.97f,.75f,.37f),
                MapKind.Islands => new Color(.28f,.68f,.36f),
                MapKind.Forest => new Color(.26f,.55f,.25f),
                MapKind.Bay => new Color(.62f,.65f,.21f),
                _ => new Color(.48f,.73f,.24f)
            }
        };

        private static Material CreateDefaultMaterial(Color tint)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { color = tint };
            return mat;
        }
    }
}
