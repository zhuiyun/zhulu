using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Editor
{
    // Store two rigid-body poses per connected part in the existing mesh. The
    // renderer needs no additional bones, rigidbodies, submeshes or draw calls.
    internal static class HanFractureBake
    {
        private sealed class Part
        {
            internal List<int> Vertices;
            internal Vector3 Min, Max;
            internal float Rank;
            internal readonly List<Part> Adjacent = new();
            internal bool Supported;
        }

        internal static void Bake(string kind, Mesh mesh, Bounds basis)
        {
            if (mesh == null) return;
            var points = mesh.vertices;
            var skin = mesh.boneWeights ?? Array.Empty<BoneWeight>();
            var colors = mesh.colors32;
            int count = points.Length;
            var start = new Vector4[count];
            var end = new Vector4[count];
            var parts = new List<Part>();

            foreach (var part in Islands(points, skin, colors, mesh.triangles))
            {
                int first = part[0];
                Vector3 lo = points[first], hi = lo;
                foreach (int i in part)
                {
                    lo = Vector3.Min(lo, points[i]);
                    hi = Vector3.Max(hi, points[i]);
                }
                Vector3 pivot = (lo + hi) * .5f;
                var size = hi - lo;
                bool leaf = kind == "gate" && skin.Length != 0 && skin[first].boneIndex0 is 1 or 2;
                float rank = FailureOrder(kind, basis, pivot, size, leaf, first);
                parts.Add(new Part { Vertices = part, Min = lo, Max = hi, Rank = rank });
            }
            // The unskinned upgrade meshes have no footing of their own.
            if (skin.Length > 0) ResolveSupports(parts, basis.min.y);
            foreach (var part in parts)
            {
                var pivot = (part.Min + part.Max) * .5f;
                var rest = Landing(kind, basis, points, part.Vertices, pivot, part.Max - part.Min, part.Rank);
                var origin = new Vector4(pivot.x, pivot.y, pivot.z, part.Rank);
                foreach (int i in part.Vertices)
                {
                    start[i] = origin;
                    end[i] = rest;
                }
            }
            mesh.SetUVs(1, new List<Vector4>(start));
            mesh.SetUVs(2, new List<Vector4>(end));
        }

        // Sweep contact boxes once at import. At each damage stop, any pieces
        // with no remaining path to the ground fall with their last support.
        private static void ResolveSupports(List<Part> parts, float floor)
        {
            const float gap = .024f;
            parts.Sort((a,b) => a.Min.x.CompareTo(b.Min.x));
            for (int i = 0; i < parts.Count; ++i)
            {
                var a = parts[i];
                for (int j = i+1; j < parts.Count; ++j)
                {
                    var b = parts[j];
                    if (b.Min.x > a.Max.x + gap) break;
                    if (b.Min.y > a.Max.y + gap || a.Min.y > b.Max.y + gap ||
                        b.Min.z > a.Max.z + gap || a.Min.z > b.Max.z + gap) continue;
                    a.Adjacent.Add(b);
                    b.Adjacent.Add(a);
                }
            }

            var pending = new Stack<Part>();
            foreach (float stage in new[] { .20f, .56f, .85f })
            {
                foreach (var part in parts)
                {
                    part.Supported = part.Min.y <= floor + .12f && part.Rank > stage;
                    if (part.Supported) pending.Push(part);
                }
                while (pending.Count != 0)
                {
                    foreach (var next in pending.Pop().Adjacent)
                    {
                        if (next.Rank <= stage || next.Supported) continue;
                        next.Supported = true;
                        pending.Push(next);
                    }
                }
                foreach (var part in parts)
                    if (!part.Supported && part.Rank > stage)
                        part.Rank = stage - .01f - .04f * Noise(part.Vertices[0]);
            }
        }

        // Blender splits vertices on hard normals. Reconnect matching painted
        // edges instead of single contact points (adjacent rafters and roof
        // strips often touch at a ridge). Never weld across animated hinges.
        private static IEnumerable<List<int>> Islands(Vector3[] points, BoneWeight[] skin, Color32[] colors, int[] triangles)
        {
            var parent = new int[points.Length];
            var seam = new int[points.Length];
            var coincident = new Dictionary<(int, int, int, int, int), int>();
            const float precision = 10000;
            for (int i = 0; i < points.Length; ++i)
            {
                parent[i] = i;
                var p = points[i];
                var c = colors[i];
                int dye = (c.r << 16) | (c.g << 8) | c.b;
                var key = (Mathf.RoundToInt(p.x * precision), Mathf.RoundToInt(p.y * precision),
                    Mathf.RoundToInt(p.z * precision), dye, skin.Length == 0 ? 0 : skin[i].boneIndex0);
                if (!coincident.TryGetValue(key, out int v)) coincident.Add(key, v = i);
                seam[i] = v;
            }

            int Root(int i)
            {
                while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
                return i;
            }

            var edges = new Dictionary<(int, int), int>();
            void Edge(int i, int j)
            {
                int a = seam[i], b = seam[j];
                parent[Root(j)] = Root(i);
                if (a == b) return;
                var key = a < b ? (a,b) : (b,a);
                if (edges.TryGetValue(key, out int other)) parent[Root(other)] = Root(i);
                else edges.Add(key, i);
            }

            for (int t = 0; t < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t+1], c = triangles[t+2];
                Edge(a,b);
                Edge(b,c);
                Edge(c,a);
            }

            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < points.Length; ++i)
            {
                int root = Root(i);
                if (!groups.TryGetValue(root, out var members)) groups.Add(root, members = new List<int>());
                members.Add(i);
            }
            return groups.Values;
        }

        // Stable at import time, independent of game RNG or editor platform.
        private static float Noise(int id)
        {
            unchecked
            {
                uint v = (uint)id + 0x9E3779B9u;
                v = (v ^ v >> 16) * 0x7FEB352Du;
                v = (v ^ v >> 15) * 0x846CA68Bu;
                return ((v ^ v >> 16) & 0xFFFF) / 65535f;
            }
        }

        private static bool Barrier(string id) => id is "wall" or "palisade" or "stakes";

        private static float FailureOrder(string id, Bounds basis, Vector3 p, Vector3 size, bool leaf, int seed)
        {
            float x = (p.x - basis.center.x) / basis.size.x;
            float z = (p.z - basis.center.z) / basis.size.z;
            float h = (p.y - basis.min.y) / basis.size.y;
            float noise = Noise(seed);
            // Intact thresholds for the operable leaves and supporting abutments
            // prevent a traversable opening before the simulation authorizes it.
            if (leaf) return .86f + .025f * noise;
            if (id == "gate" && p.y < 2.85f) return .90f + .08f * (1 - h);
            if (h < .092f && size.y < basis.size.y * .145f) return .96f + .03f * noise;

            // Start at the eaves of one wing, progressing inwards and down. An
            // over-tall banner must not save the entire tent under it.
            float flank = Mathf.Clamp01(.5f + x * 1.14f + z * .53f);
            float height = id switch
            {
                "camp" or "drillGround" or "farm" => h * 1.24f,
                "tower" => h * .96f,
                "gate" => .20f + (h - .44f) * 1.5f,
                _ => h * 1.08f
            };
            float exposure = Mathf.Clamp01(height) * .68f + flank * .32f;
            if (Barrier(id))
            {
                // Localized breach in the middle, leaving two torn ends.
                float hit = Mathf.Clamp01(1 - 2.7f * Mathf.Abs(x - .066f));
                exposure = .49f * Mathf.Clamp01(h) + .51f * hit;
                if (size.x > .68f * basis.size.x) exposure = .45f + .34f * h;
            }
            else
            {
                // Keep some of the low posts and stout walls standing until
                // destruction. Roof fins and high trim cannot outlive the roof.
                exposure -= .098f * Mathf.Clamp01((.57f - exposure) * 6);
                if (h >= (id == "gate" ? .75f : .582f)) exposure = Mathf.Max(exposure, .585f);
                if (size.x > .18f * basis.size.x && size.z > .15f * basis.size.z && size.y > .35f * basis.size.y && h > .22f)
                    exposure = Mathf.Max(exposure, .36f);
                // Circular grain-store roofs are stacked rings. The girdle
                // trim needs to come away with the lowest ring on each drum.
                if (id == "granary" && x > 0 && h >= .27f)
                    exposure = Mathf.Max(exposure, h >= .70f ? .79f : .585f);
            }
            exposure += .052f * (noise - .5f);

            // The four intervals correspond to chips, roof loss, structural
            // failure and final collapse. Timing varies within each interval.
            if (exposure >= .755f) return Mathf.Lerp(.195f,.03f,(exposure-.755f)/.22f);
            if (exposure >= .55f) return Mathf.Lerp(.55f,.21f,(exposure-.55f)/.205f);
            if (exposure >= .30f) return Mathf.Lerp(.84f,.57f,(exposure-.30f)/.25f);
            return Mathf.Lerp(.955f,.86f,exposure/.30f);
        }

        private static Vector4 Landing(string id, Bounds basis, Vector3[] points, List<int> part,
            Vector3 pivot, Vector3 size, float rank)
        {
            int seed = part[0];
            float h = basis.size.y;
            float w = Mathf.Max(basis.size.x, basis.size.z);
            float floor = basis.min.y;
            float elevation = Mathf.Clamp01((pivot.y - floor) / h);
            bool gate = id == "gate";
            bool breach = gate || Barrier(id);
            if (!breach && rank >= .96f)
                return new Vector4(pivot.x, floor + (pivot.y - floor) * .86f, pivot.z, 0);

            float scatter = w * (.038f + .135f * elevation) * (.4f + Noise(seed+17));
            float angle = Noise(seed+13) * (2 * Mathf.PI);
            Vector3 target = pivot + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * scatter;
            float roomX = Mathf.Max(.001f, .49f * w - .5f * size.x);
            float roomZ = Mathf.Max(.001f, .49f * w - .5f * size.z);
            float dx = Mathf.Clamp(target.x - basis.center.x, -roomX, roomX);
            float dz = Mathf.Clamp(target.z - basis.center.z, -roomZ, roomZ);
            float lane = gate ? 1.38f : w * .17f;
            if (breach)
            {
                float sign = pivot.x > 0 || (pivot.x == 0 && Noise(seed) > .5f) ? 1 : -1;
                dx = sign * Mathf.Min(roomX, Mathf.Max(lane + .5f * size.x, Mathf.Abs(dx)));
                dz = Mathf.Clamp(dz, -basis.extents.z, basis.extents.z);
            }
            target = basis.center + new Vector3(dx,0,dz);

            // Find the flattest resting angle in the plane of motion by fitting
            // the principal direction of this part. Tall posts topple, roof
            // panels lie along the ground and horizontal slabs settle in place.
            float sx = target.x - pivot.x, sz = target.z - pivot.z;
            float length = Mathf.Sqrt(sx * sx + sz * sz);
            if (length < .0001f) { sx = 0; sz = -1; }
            else { sx /= length; sz /= length; }

            double cross = 0, difference = 0;
            foreach (int index in part)
            {
                Vector3 v = points[index] - pivot;
                float along = v.x * sx + v.z * sz;
                cross += 2 * v.y * along;
                difference += along * along - v.y * v.y;
            }
            float turn = -.5f * (float)Math.Atan2(cross, difference);
            if (turn > 1.42f) turn -= Mathf.PI;
            turn += (Noise(seed+301) - .5f) * .18f;
            float sin = Mathf.Sin(turn), cos = Mathf.Cos(turn);
            float low = float.MaxValue, high = float.MinValue, halfWidth = 0;
            foreach (int index in part)
            {
                Vector3 v = points[index] - pivot;
                float along = v.x * sx + v.z * sz;
                float y = v.y * cos + along * sin;
                low = Mathf.Min(low,y);
                high = Mathf.Max(high,y);
                halfWidth = Mathf.Max(halfWidth,Mathf.Abs(v.x + sx * ((cos - 1) * along - sin * v.y)));
            }
            float pile = (.03f + .12f * Noise(seed+91)) * h;
            // Large lintels and solid hall cores mostly disappear under rubble.
            float limit = h * (.17f + .073f * Noise(seed+143));
            if (breach && Mathf.Abs(target.x) - halfWidth < lane - .015f)
                limit = .018f * h;
            target.y = floor + Mathf.Min(pile - low, limit - high);
            return new Vector4(target.x,target.y,target.z,turn);
        }
    }
}
