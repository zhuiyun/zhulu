using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        // A single cached mesh. Gaps at the map edge avoid drawing outside the battlefield.
        private static readonly Color CurrentRange = new Color32(97, 239, 190, 235);
        private static readonly Color ImprovedRange = new Color32(255, 205, 99, 210);
        private SimBuilding _supportSite;
        private int _rangeLevel;
        private bool _rangeTide;
        private Mesh _rangeMesh;
        private MeshRenderer _rangeRenderer;

        private void ShowSupportRange()
        {
            var b = IsSpectating ? null : _input.InspectedFacility;
            if (b == null || !b.Ready || b.Hp <= 0 || b.Side != PlayerSide || !IsPlaying ||
                b.Kind is not ("granary" or "relayPost" or "clinic" or "smith" or "shipyard"))
            {
                _supportSite = null;
                if (_rangeRenderer != null) _rangeRenderer.enabled = false;
                return;
            }
            long tick = Host.State.Tick;
            bool tide = tick >= FordMapSim.LowTideTick;
            bool redraw = _supportSite?.Id != b.Id || _rangeLevel != b.Level || tide != _rangeTide;
            _supportSite = b;
            if (!redraw && _rangeMesh != null) return;
            _rangeLevel = b.Level;
            _rangeTide = tide;
            if (_rangeMesh == null)
            {
                var obj = new GameObject("建筑作用范围");
                obj.transform.SetParent(_scene.transform, false);
                _rangeMesh = new Mesh { name = "设施覆盖范围" };
                obj.AddComponent<MeshFilter>().sharedMesh = _rangeMesh;
                _rangeRenderer = obj.AddComponent<MeshRenderer>();
                _rangeRenderer.sharedMaterial = Catalog.Markers;
                _rangeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _rangeRenderer.enabled = true;
            var vertices = new List<Vector3>(1500);
            var colors = new List<Color>(1500);
            var indices = new List<int>(2300);
            Arc(RangeOf(b, b.Level), CurrentRange, false);
            if (b.Level < 3) Arc(RangeOf(b, b.Level + 1), ImprovedRange, true);
            _rangeMesh.Clear();
            _rangeMesh.SetVertices(vertices);
            _rangeMesh.SetColors(colors);
            _rangeMesh.SetTriangles(indices, 0);

            void Arc(int radius, Color tint, bool dashed)
            {
                int steps = 16 * radius;
                int previous = -1;
                for (int i = 0; i <= steps; ++i)
                {
                    float angle = 2 * Mathf.PI * i / steps;
                    float dx = Mathf.Cos(angle), dy = Mathf.Sin(angle);
                    Vec2 At(double r) => new Vec2(b.Pos.X + dx * r, b.Pos.Y + dy * r);
                    var p = At(radius);
                    if (!FordMapSim.IsValid(p)) { previous = -1; continue; }
                    int next = vertices.Count;
                    var center = TerrainMeshBuilder.SimToWorld(Host.Map, p, tick, .18f);
                    var offset = new Vector3(dx, 0, dy) * .075f;
                    vertices.Add(center - offset);
                    vertices.Add(center + offset);
                    colors.Add(tint);
                    colors.Add(tint);
                    if (previous >= 0 && (!dashed || i % 4 < 2))
                    {
                        indices.Add(previous); indices.Add(next); indices.Add(next + 1);
                        indices.Add(previous); indices.Add(next + 1); indices.Add(previous + 1);
                    }
                    previous = next;
                }
            }
        }

        private static int RangeOf(SimBuilding site, int level) => site.Kind is "granary" or "relayPost"
            ? SupplyRadius(level) : SupportRadius(level);

        private Color? RangeTint(SimUnit u)
        {
            var b = _supportSite;
            if (b == null || u.Side != b.Side) return null;
            if (b.Kind is "granary" or "relayPost")
            {
                if (Host.State.Config.Front || Vec2.Distance(u.Pos, Host.Home(u.Side)) <= 36 ||
                    (GetCard(Host.State, u.Kind)?.Upkeep(Host.State.Config.Era) ?? 0) == 0) return null;
            }
            else if ((b.Kind == "shipyard") != (u.Role == UnitRole.Boat)) return null;
            double distance = Vec2.Distance(u.Pos, b.Pos);
            if (distance <= RangeOf(b, b.Level)) return CurrentRange;
            if (b.Level < 3 && distance <= RangeOf(b, b.Level + 1)) return ImprovedRange;
            return null;
        }
    }
}
