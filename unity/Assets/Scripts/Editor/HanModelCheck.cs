using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Zhulu.Presentation;
using Zhulu.Simulation;

namespace Zhulu.Editor
{
    public static class HanModelCheck
    {
        private static void CheckFracture(Mesh mesh)
        {
            var pivots = new List<Vector4>();
            var landings = new List<Vector4>();
            mesh.GetUVs(1, pivots);
            mesh.GetUVs(2, landings);
            if (pivots.Count != mesh.vertexCount || landings.Count != mesh.vertexCount)
                throw new InvalidOperationException("Missing fracture data for " + mesh.name);
            for (int i = 0; i < pivots.Count; ++i)
            {
                float length = pivots[i].sqrMagnitude + landings[i].sqrMagnitude;
                if (float.IsNaN(length) || float.IsInfinity(length) || pivots[i].w <= 0 || pivots[i].w > 1)
                    throw new InvalidOperationException("Invalid fracture data for " + mesh.name);
            }
            // Every triangle must rotate as a single rigid piece, even at sharp seams.
            var indices = mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (!pivots[a].Equals(pivots[b]) || !pivots[a].Equals(pivots[c]) ||
                    !landings[a].Equals(landings[b]) || !landings[a].Equals(landings[c]))
                    throw new InvalidOperationException("Split triangle in " + mesh.name);
            }
        }

        // Reuse the game's resolution rules, including the industrial override.
        // Missing art is an import error, not a reason to ship a 2D-only unit.
        [MenuItem("逐鹿 (Zhulu)/检查战场三维资源")]
        public static void Validate()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int upgrades = 0, ruins = 0, crowdCount = 0;
            long fullTriangles = 0, crowdTriangles = 0;
            void Check(string id, bool building)
            {
                if (!seen.Add(id)) throw new InvalidOperationException("Repeated Han3D asset " + id);
                var model = AssetDatabase.LoadAssetAtPath<HanModelAsset>("Assets/Resources/Han3D/" + id + ".han3d");
                if (model == null || model.Geometry == null || model.Geometry.vertexCount == 0 ||
                    model.Joints.Length != model.Geometry.bindposes.Length)
                    throw new InvalidOperationException("Missing mesh or skin for " + id);
                void Require(string name)
                {
                    var clip = model.Find(name);
                    if (clip == null || clip.Duration <= 0 || clip.Tracks.Length == 0)
                        throw new InvalidOperationException("Missing " + name + " for " + id);
                }
                if (building)
                {
                    Require("Build");
                    if (model.Crowd != null) throw new InvalidOperationException("Unexpected crowd detail for " + id);
                    if (model.Ruins == null || model.Ruins.vertexCount < 3 || model.Ruins.subMeshCount != 1)
                        throw new InvalidOperationException("Missing rubble for " + id);
                    CheckFracture(model.Geometry);
                    ++ruins;
                    if (FordEconomySim.ImprovementCost(id) != null)
                    {
                        var second = model.Upgrade2;
                        var third = model.Upgrade3;
                        if (second == null || third == null || second.vertexCount == 0 ||
                            third.vertexCount <= second.vertexCount || second.subMeshCount != 1 || third.subMeshCount != 1)
                            throw new InvalidOperationException("Invalid upgrade geometry for " + id);
                        // FitModel scales by the longest ground axis of the original rig.
                        // Ornaments may rise above it but must stay inside that plot.
                        var plot = model.Geometry.bounds;
                        float limit = Mathf.Max(plot.extents.x, plot.extents.z) + .001f;
                        foreach (var detail in new[] { second, third })
                        {
                            CheckFracture(detail);
                            var bounds = detail.bounds;
                            var offset = bounds.center - plot.center;
                            if (Mathf.Abs(offset.x) + bounds.extents.x > limit ||
                                Mathf.Abs(offset.z) + bounds.extents.z > limit)
                                throw new InvalidOperationException("Upgrade outside plot for " + detail.name);
                        }
                        upgrades += 2;
                    }
                    else if (model.Upgrade2 != null || model.Upgrade3 != null)
                        throw new InvalidOperationException("Unexpected upgrade geometry for " + id);
                    return;
                }
                if (model.Ruins != null) throw new InvalidOperationException("Unexpected rubble for " + id);
                var crowd = model.Crowd;
                if (crowd == null || crowd.vertexCount < 3 || crowd.subMeshCount != 1 ||
                    crowd.bindposes.Length != model.Joints.Length || crowd.uv.Length != crowd.vertexCount ||
                    crowd.colors32.Length != crowd.vertexCount || crowd.boneWeights.Length != crowd.vertexCount ||
                    crowd.GetIndexCount(0) < 3 || crowd.GetIndexCount(0) >= model.Geometry.GetIndexCount(0))
                    throw new InvalidOperationException("Invalid mobile crowd mesh for " + id);
                ++crowdCount;
                fullTriangles += model.Geometry.GetIndexCount(0) / 3;
                crowdTriangles += crowd.GetIndexCount(0) / 3;
                Require("Idle");
                bool crew = id.StartsWith("I_", StringComparison.Ordinal) ? false :
                    id == "F_crossbow" || id.Substring(2) is "breaker" or "ram" or "porter" or "merchant" or
                        "wagon" or "watch" or "gunboat";
                if (crew || id.StartsWith("I_", StringComparison.Ordinal))
                {
                    Require("Move");
                    Require("Action");
                    if (crew && !Array.Exists(model.Joints, j => j.Name.StartsWith("Crew_", StringComparison.Ordinal)))
                        throw new InvalidOperationException("Missing crew for " + id);
                }
                else
                {
                    Require("Walk");
                    Require("Run");
                    Require("Attack");
                    Require("Rest");
                    Require("Death");
                }
            }

            foreach (string kind in FordEconomySim.Catalog.Keys)
            {
                Check(HanModelIds.Resolve(kind, Era.Kingdom, false, false), false);
                string normal = HanModelIds.Resolve(kind, Era.Industry, false, false);
                string industrial = HanModelIds.Resolve(kind, Era.Industry, false, true);
                Check(normal, false);
                if (normal != industrial) Check(industrial, false);
            }
            Check(HanModelIds.Resolve("builder", Era.Kingdom, true, false), false);
            foreach (string kind in FordEconomySim.BuildableKinds) Check(HanModelIds.Building(kind, 1), true);
            for (int i = 1; i <= 3; i++) Check(HanModelIds.Building("base", i), true);
            if (seen.Count != 94) throw new InvalidOperationException("Unexpected Han3D count " + seen.Count);
            if (upgrades != 48) throw new InvalidOperationException("Unexpected building upgrade count " + upgrades);
            if (ruins != 28) throw new InvalidOperationException("Unexpected rubble count " + ruins);
            if (crowdCount != 66) throw new InvalidOperationException("Unexpected crowd mesh count " + crowdCount);
            Debug.Log("[Zhulu] Validated " + crowdCount + " mobile crowd meshes, " + crowdTriangles +
                " triangles vs " + fullTriangles + " at close range.");
            Debug.Log("[Zhulu] Validated " + (ruins + upgrades) + " fracture meshes and " + ruins + " rubble meshes.");
            Debug.Log("[Zhulu] Validated " + upgrades + " building upgrade meshes.");
            Debug.Log("[Zhulu] Validated " + seen.Count + " animated Han3D models.");
            string[] families={"Pine","Willow","Bamboo","Broadleaf","GrassShort","GrassTall","Shrub","Fern","Reed","Meadow"};
            int plants=0;
            foreach(string family in families)
            for(int variant=1;variant<=3;variant++)
            {
                long previous=long.MaxValue;
                for(int lod=0;lod<3;lod++)
                {
                    string id=family+(variant==1 ? "" : "_"+variant)+"_L"+lod;
                    var model=AssetDatabase.LoadAssetAtPath<HanModelAsset>("Assets/Resources/HanVegetation/"+id+".han3d");
                    if(model==null || model.Geometry==null || model.Geometry.vertexCount<3 ||
                        model.Geometry.subMeshCount!=1 || model.Find("Wind")==null || model.Ruins!=null)
                        throw new InvalidOperationException("Invalid vegetation LOD " + id);
                    long triangles=model.Geometry.GetIndexCount(0)/3;
                    if(triangles>previous) throw new InvalidOperationException("Increasing plant LOD cost " + id);
                    previous=triangles;
                    plants++;
                }
            }
            Debug.Log("[Zhulu] Validated " + plants + " imported vegetation LODs.");
        }
    }
}
