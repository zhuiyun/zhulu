using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zhulu.Editor
{
    // Simplify in bind space once for each unit type. A cluster can never
    // connect two bones, dye masks or surface parameters.
    internal static class HanCrowdBake
    {
        internal static Mesh Bake(Mesh source)
        {
            var p = source.vertices;
            var n = source.normals;
            var colors = source.colors32;
            var skin = source.boneWeights;
            var uv = source.uv;
            var faces = source.triangles;
            var groups = new Dictionary<(int, int, int, float, float), int>();
            var group = new int[p.Length];
            var lo = new Vector3[p.Length];
            var hi = new Vector3[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                var c = colors[i];
                // Nearby shades (e.g. the face gradient) may share a sample,
                // but the output still uses an exact original paint value.
                int rgba = (c.r & 0xe0) | (c.g & 0xe0) << 8 | (c.b & 0xe0) << 16 | c.a << 24;
                // Keep the other joint in the cluster key. A cuff and the
                // upper sleeve may share a dominant joint at the elbow.
                int second = skin[i].weight1 > 0 ? skin[i].boneIndex1 : -1;
                var key = (skin[i].boneIndex0, second, rgba, uv[i].x, uv[i].y);
                if (!groups.TryGetValue(key, out int first))
                {
                    groups.Add(key, first = i);
                    lo[first] = hi[first] = p[i];
                }
                group[i] = first;
                lo[first] = Vector3.Min(lo[first], p[i]);
                hi[first] = Vector3.Max(hi[first], p[i]);
            }

            // Align each painted component's centre with the cell boundary.
            // This keeps both sides of narrow shafts, fingers and wheels.
            var local = new Vector3[p.Length];
            for (int i = 0; i < p.Length; i++)
                local[i] = p[i] - (lo[group[i]] + hi[group[i]]) * .5f;

            // Long diagonal elements such as a mounted lancer's shaft may
            // cross many cells without having a second sample in the same
            // cross-section. Keep those original edges and their end rings.
            var preserve = new bool[p.Length];
            float reach = source.bounds.size.sqrMagnitude * .0064f;
            for (int t = 0; t < faces.Length; t += 3)
            {
                int a = faces[t], b = faces[t + 1], c = faces[t + 2];
                if ((p[a] - p[b]).sqrMagnitude > reach || (p[b] - p[c]).sqrMagnitude > reach ||
                    (p[c] - p[a]).sqrMagnitude > reach)
                    preserve[a] = preserve[b] = preserve[c] = true;
            }

            var cells = new Dictionary<(int, int, int, int), int>(p.Length / 4);
            var remap = new int[p.Length];
            var unique = new HashSet<(int, int, int)>();
            var triangles = new List<int>(faces.Length / 4);
            void Cluster(float width)
            {
                cells.Clear();
                for (int i = 0; i < p.Length; i++)
                {
                    if (preserve[i]) { remap[i] = i; continue; }
                    Vector3 q = local[i] / width;
                    var key = (group[i], Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.y), Mathf.FloorToInt(q.z));
                    if (!cells.TryGetValue(key, out int first)) cells.Add(key, first = i);
                    remap[i] = first;
                }
                triangles.Clear();
                unique.Clear();
                for (int i = 0; i < faces.Length; i += 3)
                {
                    int a = remap[faces[i]], b = remap[faces[i+1]], c = remap[faces[i+2]];
                    if (a == b || b == c || c == a) continue;
                    int min = Mathf.Min(a, Mathf.Min(b, c)), max = Mathf.Max(a, Mathf.Max(b, c));
                    if (!unique.Add((min, a + b + c - min - max, max))) continue;
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                }
            }

            // Warships, infantry and mounted operators have very different
            // dimensions and detail densities. Fit the budget per source.
            float width = source.bounds.size.magnitude / 90f;
            float best = width, error = float.MaxValue;
            for (int step = 0; step < 7; step++)
            {
                Cluster(width);
                float ratio = (float)triangles.Count / faces.Length;
                float delta = Mathf.Abs(ratio - .20f);
                if (delta < error && triangles.Count != 0) { best = width; error = delta; }
                if (error < .024f) break;
                width *= Mathf.Clamp(Mathf.Sqrt(ratio / .20f), .55f, 2f);
            }
            if (width != best) Cluster(best);

            var sums = new Vector3[p.Length];
            var normals = new Vector3[p.Length];
            var count = new int[p.Length];
            var secondary = new float[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                int v = remap[i];
                sums[v] += p[i];
                normals[v] += n[i];
                count[v]++;
                secondary[v] += skin[i].weight1;
            }

            var outP = new List<Vector3>();
            var outN = new List<Vector3>();
            var outC = new List<Color32>();
            var outUv = new List<Vector2>();
            var outSkin = new List<BoneWeight>();
            var indices = new int[p.Length];
            for (int t = 0; t < triangles.Count; t++)
            {
                int v = triangles[t];
                if (indices[v] == 0)
                {
                    outP.Add(sums[v] / count[v]);
                    outN.Add(normals[v].sqrMagnitude > 1e-8f ? normals[v].normalized : n[v]);
                    outC.Add(colors[v]);
                    outUv.Add(uv[v]);
                    var weight = skin[v];
                    weight.weight1 = secondary[v] / count[v];
                    weight.weight0 = 1 - weight.weight1;
                    outSkin.Add(weight);
                    indices[v] = outP.Count;
                }
                triangles[t] = indices[v] - 1;
            }

            var mesh = new Mesh
            {
                name = source.name + " crowd",
                indexFormat = outP.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(outP);
            mesh.SetNormals(outN);
            mesh.SetColors(outC);
            mesh.SetUVs(0, outUv);
            mesh.bindposes = source.bindposes;
            mesh.boneWeights = outSkin.ToArray();
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = source.bounds;
            return mesh;
        }
    }
}
