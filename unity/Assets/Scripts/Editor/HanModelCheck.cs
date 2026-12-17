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
        // Reuse the game's resolution rules, including the industrial override.
        // Missing art is an import error, not a reason to ship a 2D-only unit.
        [MenuItem("逐鹿 (Zhulu)/检查战场三维资源")]
        public static void Validate()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                if (building) { Require("Build"); return; }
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
            Debug.Log("[Zhulu] Validated " + seen.Count + " animated Han3D models.");
        }
    }
}
