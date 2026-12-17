using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Only visible, damaged buildings contribute geometry. Two draw calls for
    // the whole battlefield, no emitters, lights or material clones per site.
    internal sealed class BuildingDamageEffects
    {
        private readonly struct Site
        {
            public readonly Bounds Bounds;
            public readonly Vector3 Axis;
            public readonly float Phase, Severity;
            public readonly bool Critical, Stone, Buttress, Fractured;
            public readonly string Kind;

            public Site(SimBuilding b, CityGrowthVisuals town)
            {
                Kind = b.Kind;
                Stone = Kind == "wall" || Kind == "quarry" || Kind == "ore";
                Critical = b.Hp < b.MaxHp * .25;
                Buttress = b.Level > 1;
                Fractured = town.UsesHanModel;
                Severity = (float)(1 - 2 * b.Hp / b.MaxHp);
                Bounds = town.DamageBounds();
                Axis = town.DamageAnchor.rotation * Vector3.right;
                Phase = (float)(b.Pos.X * .71 + b.Pos.Y * 1.33);
            }
        }

        private sealed class Batch
        {
            private readonly List<Vector3> _positions = new List<Vector3>(512);
            private readonly List<Color32> _colors = new List<Color32>(512);
            private readonly List<Vector2> _uv = new List<Vector2>(512);
            private readonly List<int> _triangles = new List<int>(768);
            private readonly MeshRenderer _renderer;
            private readonly Mesh _mesh;

            public Batch(Transform parent, string name, Material material)
            {
                var obj = new GameObject(name);
                obj.transform.SetParent(parent, false);
                _mesh = new Mesh { name = name };
                _mesh.MarkDynamic();
                obj.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = obj.AddComponent<MeshRenderer>();
                _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _renderer.sharedMaterial = material;
                _renderer.enabled = false;
            }

            public void Clear()
            {
                _positions.Clear();
                _colors.Clear();
                _uv.Clear();
                _triangles.Clear();
            }

            private void Vertex(Vector3 p, Color32 c, float u, float v)
            {
                _positions.Add(p);
                _colors.Add(c);
                _uv.Add(new Vector2(u, v));
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 lo, Color32 hi)
            {
                int n = _positions.Count;
                if (n >= 64000) return;
                Vertex(a, lo, 0, 0);
                Vertex(b, lo, 1, 0);
                Vertex(c, hi, 1, 1);
                Vertex(d, hi, 0, 1);
                _triangles.Add(n); _triangles.Add(n+1); _triangles.Add(n+2);
                _triangles.Add(n); _triangles.Add(n+2); _triangles.Add(n+3);
            }

            public void Flush()
            {
                _renderer.enabled = _positions.Count != 0;
                _mesh.Clear();
                if (!_renderer.enabled) return;
                _mesh.SetVertices(_positions);
                _mesh.SetColors(_colors);
                _mesh.SetUVs(0, _uv);
                _mesh.SetTriangles(_triangles, 0);
            }

            public void Dispose() => Object.Destroy(_mesh);
        }

        private readonly List<Site> _sites = new List<Site>();
        private readonly List<int> _inView = new List<int>();
        private System.Predicate<Bounds> _visible;
        private readonly Batch _soft, _solid;
        private readonly List<(Vector3 Center, float Size, float Start)> _impacts =
            new List<(Vector3, float, float)>();
        private float _time, _wait;
        private bool _dirty, _strategic, _shown;
        private Vector3 _right, _up, _towardEye;

        internal BuildingDamageEffects(Transform root, Material markers, Material dust)
        {
            _soft = new Batch(root, "烟尘与火光", dust);
            _solid = new Batch(root, "火焰与碎石", markers);
        }

        internal void Dispose()
        {
            _soft.Dispose();
            _solid.Dispose();
        }

        internal void SetView(System.Predicate<Bounds> visible)
        {
            _visible = visible;
            _dirty = true;
        }

        internal void BeginFrame()
        {
            _sites.Clear();
            _impacts.Clear();
            _dirty = true;
        }

        internal void ObserveImpact(Vector3 center, float size, float age)
        {
            if (age < 1.25f) _impacts.Add((center, size, _time - age));
        }

        internal void Observe(SimBuilding b, CityGrowthVisuals town)
        {
            if (b.Kind == "trap" || b.MaxHp <= 0 || b.Hp <= 0 || b.Hp >= b.MaxHp * .5) return;
            _sites.Add(new Site(b, town));
        }

        internal void Render(float elapsed, bool strategic, Quaternion viewRotation)
        {
            _time += elapsed;
            _wait -= elapsed;
            if (_sites.Count == 0 && _impacts.Count == 0 && !_shown) return;
            // The player can orbit while the simulation clock is stopped.
            Vector3 right = viewRotation * Vector3.right, up = viewRotation * Vector3.up;
            if (!_dirty && strategic == _strategic && (_wait > 0 || elapsed <= 0) &&
                right.Equals(_right) && up.Equals(_up)) return;
            _dirty = false;
            _strategic = strategic;
            _shown = _sites.Count > 0 || _impacts.Count > 0;
            _wait = strategic ? .10f : .04f;
            _right = right;
            _up = up;
            _towardEye = viewRotation * Vector3.forward * -.05f;
            _solid.Clear();
            _soft.Clear();
            // Damage on a distant front should not reduce detail in the current view.
            _inView.Clear();
            for (int i = 0; i < _sites.Count; ++i)
                if (_visible == null || _visible(_sites[i].Bounds)) _inView.Add(i);
            bool compact = strategic || _inView.Count > 128;
            foreach (int index in _inView) Draw(_sites[index], compact);
            foreach (var burst in _impacts)
            {
                float t = (_time - burst.Start) * .8f;
                if (t < 0 || t >= 1) continue;
                int count = compact ? 5 : 12;
                for (int i = 0; i < count; i++)
                {
                    float az = i * 6.283185f / count;
                    Vector3 lateral = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                    float distance = burst.Size * (.28f + .8f * t * (2 - t));
                    var center = burst.Center + lateral * distance + Vector3.up * burst.Size * (.06f + t * .47f);
                    byte opacity = (byte)(207 * Mathf.Min(1f, t * 12) * (1 - t));
                    Puff(center, burst.Size * (.30f + t * .37f), new Color32(153, 125, 96, opacity));
                }
            }
            _soft.Flush();
            _solid.Flush();
        }

        private static float Cycle(float x) => x - (float)System.Math.Floor(x);

        private void Puff(Vector3 p, float radius, Color32 color)
        {
            Vector3 u = _up * radius, r = _right * radius;
            _soft.Quad(p-r-u, p+r-u, p+r+u, p-r+u, color, color);
        }

        private void Draw(Site site, bool compact)
        {
            Vector3 extent = site.Bounds.size;
            float span = Mathf.Max(extent.x, extent.z);
            float size = Mathf.Clamp(span * .21f, .53f, 2.2f);
            float roof = site.Kind switch
            {
                "wall" => .76f, "camp" or "drillGround" or "archery" => .47f,
                "farm" or "dock" or "shipyard" => .29f, "gate" => .79f, "beacon" => .63f,
                _ => .67f
            };
            Vector3 p = site.Bounds.center;
            // Stay on the surviving structure as roof spans and beams collapse.
            float heightScale = site.Severity > .8f ? (site.Kind == "gate" ? .62f : .39f)
                : site.Critical ? .72f : 1f;
            p.y = site.Bounds.min.y + extent.y * roof * heightScale;
            Vector3 axis = site.Axis;
            float t = _time + site.Phase;
            Vector3 wind = new Vector3(.36f + .09f * Mathf.Sin(.71f * _time), 0, -.15f);
            // Flat cracks can float across a gap after actual masonry has fallen.
            if (site.Kind == "wall" && !site.Fractured && site.Critical && !compact) Cracks(site, span);
            int fires = !site.Critical || compact ? 1 : site.Kind == "base" ? 3 : 2;
            for (int i = 0; i < fires; ++i)
            {
                float offset = i == 0 ? .07f : i == 1 ? -.23f : .26f;
                Vector3 origin = p + axis * (span * offset);
                float scale = size * (i == 0 ? 1 : .77f);
                float phase = t + i * 1.67f;
                int puffs = compact ? 3 : site.Critical ? 8 : 5;
                for (int j = 0; j < puffs; ++j)
                {
                    float age = Cycle(phase * .49f + (float)j / puffs);
                    float rise = age * (site.Critical ? 3.7f : 2.45f);
                    Vector3 drift = wind * (age * rise) + _right * (.16f * Mathf.Sin(4 * phase + j) * age);
                    Vector3 smoke = origin + (Vector3.up * rise + drift) * scale;
                    float opacity = Mathf.Min(1, age * 6) * (1 - age);
                    byte shade = (byte)((site.Stone ? 118 : site.Critical ? 37 : 75) + age * 38);
                    var tint = new Color32(shade, (byte)(shade * .92f), (byte)(shade * .84f),
                        (byte)((97 + 143 * site.Severity) * opacity));
                    Puff(smoke, (.38f + age * .75f) * scale, tint);
                }
                if (!site.Critical) continue;
                if (site.Stone)
                {
                    Rubble(origin, axis, phase, scale, compact);
                    continue;
                }
                float height = (1.05f + site.Severity * .55f + .17f * Mathf.Sin(phase * 9)) * scale;
                Puff(origin + Vector3.up * (.48f * height), height * .76f, new Color32(255, 99, 19, 155));
                int tongues = compact ? 2 : 5;
                for (int j = 0; j < tongues; ++j)
                {
                    float wave = phase * 7 + j * 2.51f;
                    float across = j == 0 ? 0 : Mathf.Cos(j * 2.51f) * .34f;
                    Vector3 root = origin + (axis * across + _right * (.17f * Mathf.Sin(wave * .59f))) * scale;
                    float h = height * ((j == 0 ? 1f : .72f) + .18f * Mathf.Sin(wave));
                    Flame(root, h, wave);
                }
                if (compact) continue;
                for (int j = 0; j < 6; j++)
                {
                    float age = Cycle(phase * .86f + j * .38f);
                    Vector3 ember = origin + (Vector3.up * (.58f + 2.15f * age) + wind * age +
                        _right * ((.24f + age * .25f) * Mathf.Sin(phase * 3 + j * 2))) * scale;
                    var c = new Color32(255, 199, 69, (byte)(255 * (1 - age)));
                    Vector3 r = _right * (.023f * scale), v = (wind + Vector3.up) * (.10f * scale);
                    _solid.Quad(ember-r, ember+r, ember+r+v, ember-r+v, c, c);
                }
            }
        }

        private void Flame(Vector3 root, float h, float phase)
        {
            Vector3 shoulder = root + (Vector3.up * .39f + _right * (.09f * Mathf.Sin(phase))) * h;
            Vector3 tip = root + (Vector3.up + new Vector3(.12f, 0, -.06f) +
                _right * (.16f * Mathf.Sin(phase + 1.3f))) * h;
            Vector3 w = _right * (.19f * h);
            Color32 yellow = new Color32(255, 198, 50, 245), orange = new Color32(255, 92, 12, 230);
            _solid.Quad(root-w, root+w, shoulder+w*.78f, shoulder-w*.78f, yellow, orange);
            _solid.Quad(shoulder-w*.78f, shoulder+w*.78f, tip, tip, orange, new Color32(252, 47, 11, 55));
            Vector3 hot = root + _towardEye, center = shoulder + _towardEye;
            _solid.Quad(hot-w*.65f, hot+w*.65f, center, center, new Color32(255, 249, 166, 255), yellow);
        }

        private void Cracks(Site site, float span)
        {
            // The brick faces sit at +/-0.895 on a 6-unit section. The upgraded
            // stone plinth projects to 1.319. Keep cracks flush with both faces.
            Vector3 tangent = site.Axis, normal = new Vector3(-tangent.z, 0, tangent.x);
            Vector3 foot = site.Bounds.center;
            foot.y = site.Bounds.min.y;
            float scale = span / 6f;
            var shade = new Color32(39, 30, 23, 238);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 At(float x, float y, float depth = .91f) =>
                    foot + (normal * (depth * side) + tangent * x + Vector3.up * y) * scale;
                void Split(Vector3 a, Vector3 b, float w)
                {
                    Vector3 r = tangent * (w * scale);
                    _solid.Quad(a-r, a+r, b+r*.72f, b-r*.72f, shade, shade);
                }
                float x = .62f + Mathf.Sin(site.Phase) * .17f;
                Split(At(x-.22f,2.05f), At(x+.12f,1.63f), .088f);
                Split(At(x+.12f,1.64f), At(x-.22f,1.29f), .074f);
                Split(At(x-.22f,1.30f), At(x+.06f,.9f), .059f);
                Split(At(x-.22f,1.30f), At(x-.84f,1.06f), .051f);
                float lower = site.Buttress ? 1.332f : .91f;
                Split(At(x+.06f,.92f,lower), At(x-.32f,.51f,lower), .049f);
                Split(At(x-.32f,.52f,lower), At(x-.18f,.11f,lower), .035f);
            }
        }

        private void Rubble(Vector3 origin, Vector3 axis, float t, float size, bool compact)
        {
            // Ballistic fragments tumble outwards and disappear near ground level.
            int rocks = compact ? 3 : 8;
            for (int j = 0; j < rocks; j++)
            {
                float age = Cycle(t * .86f + j * .43f);
                Vector3 p = origin + (axis * (.44f * Mathf.Sin(j * 3.7f)) +
                    _right * ((j % 2 == 0 ? 1 : -1) * age * .98f) +
                    _up * (.79f * age) + Vector3.up * (age * (2.3f - 5.4f * age))) * size;
                float spin = j + age * 9;
                Vector3 w = (_right * Mathf.Cos(spin) + _up * Mathf.Sin(spin)) * (size * .105f);
                Vector3 v = (_up * Mathf.Cos(spin) - _right * Mathf.Sin(spin)) * (size * .11f);
                _solid.Quad(p-w-v, p+w-v, p+w*.7f+v, p-w+v, new Color32(65, 55, 50, 249),
                    new Color32(176, 151, 117, 255));
            }
        }
    }
}
