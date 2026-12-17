using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private Texture2D _mapTexture;
        private readonly Color32[] _mapPixels = new Color32[FordMapSim.CellCount];
        private long _mapTick = -1;
        private Rect Mini => new Rect(10, _height - 98, 148, 88);
        private Color Team(int side) => side == PlayerSide ? Jade : side < 0 || side > 1 ? Accent : Danger;

        private void FocusMini(Vector2 at)
        {
            _follow = -1;
            float x = Mathf.InverseLerp(Mini.xMin, Mini.xMax, at.x);
            float y = Mathf.InverseLerp(Mini.yMax, Mini.yMin, at.y);
            Rig.Focus(new Vector3(x * 168, 0, y * 100), Rig.IsStrategicZoom ? 48f : -1f);
        }

        private static Color GroundTint(TerrainType t) => t switch
        {
            TerrainType.Water => new Color32(50, 130, 167, 255),
            TerrainType.Ford => new Color32(111, 185, 188, 255),
            TerrainType.Forest => new Color32(39, 103, 77, 255),
            TerrainType.Cliff => new Color32(100, 80, 75, 255),
            TerrainType.Mud => new Color32(136, 95, 69, 255),
            TerrainType.Slope => new Color32(160, 139, 95, 255),
            TerrainType.Bridge => new Color32(238, 206, 148, 255),
            TerrainType.Road => new Color32(205, 164, 104, 255),
            _ => new Color32(130, 147, 83, 255)
        };

        private void PaintMap()
        {
            if (_mapTexture == null)
                _mapTexture = new Texture2D(FordMapSim.Width, FordMapSim.Height, TextureFormat.RGBA32, false)
                    { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            if (_mapTick >= 0 && _mapTick <= State.Tick && State.Tick - _mapTick < 3) return;
            _mapTick = State.Tick;
            for (int i = 0; i < _mapPixels.Length; i++)
            {
                int x = i % FordMapSim.Width, y = i / FordMapSim.Width;
                var pos = new Vec2(x, y);
                Color tint = new Color32(16, 26, 32, 255);
                if (Host.IsExplored(PlayerSide, pos))
                {
                    var terrain = GroundTint(Host.Map.TerrainAt(x, y, State.Tick));
                    tint = Visible(pos) ? terrain : Color.Lerp(tint, terrain, .42f);
                }
                _mapPixels[i] = tint;
            }
            _mapTexture.SetPixels32(_mapPixels);
            _mapTexture.Apply(false, false);
        }

        private Vector2 MapPoint(Vec2 p) => new Vector2(Mini.x + (float)p.X / 84 * Mini.width, Mini.yMax - (float)p.Y / 50 * Mini.height);

        private void Dot(Vec2 pos, Color color, float radius)
        {
            var p = MapPoint(pos);
            Fill(new Rect(p.x - radius, p.y - radius, radius * 2, radius * 2), color);
        }

        private void DrawMini()
        {
            PaintMap();
            var mini = Mini;
            Plate(new Rect(mini.x - 4, mini.y - 4, mini.width + 8, mini.height + 8));
            _buttons.Add((mini, "mini"));
            GUI.DrawTexture(mini, _mapTexture);
            foreach (var p in State.Points)
                if (Host.IsExplored(PlayerSide, p.Pos))
                    Dot(p.Pos, Visible(p.Pos) ? Team(p.Owner) : Muted, 3.5f);
            foreach (var p in State.Resources)
                if (p.Left > 0 && Visible(p.Pos)) Dot(p.Pos, Accent, 1.6f);
            foreach (var b in State.Buildings)
                if (b.Hp > 0 && (b.Side == PlayerSide || Visible(b.Pos))) Dot(b.Pos, Team(b.Side), b.Kind == "base" ? 4f : 2.5f);
            foreach (var u in State.Units)
                if (u.Hp > 0 && (u.Side == PlayerSide || Visible(u.Pos))) Dot(u.Pos, Team(u.Side), 1.5f);
            foreach (var c in State.Carts)
                if (Visible(c.Pos)) Dot(c.Pos, Accent, 2.5f);
            if (HasBuildPreview)
            {
                Dot(_plot, Ink, 4);
                Dot(_plot, PreviewValid ? Jade : Danger, 3);
            }
            var center = MapPoint(new Vec2(Rig.Pivot.x / 2f, Rig.Pivot.z / 2f));
            float radius = Mathf.Clamp(Rig.Distance * .24f, 3f, 31f);
            Border(Rect.MinMaxRect(Mathf.Max(mini.x, center.x - radius * 1.45f), Mathf.Max(mini.y, center.y - radius),
                Mathf.Min(mini.xMax, center.x + radius * 1.45f), Mathf.Min(mini.yMax, center.y + radius)), Paper);
        }

        private void Marker(Vec2 at, string label, Color color, float y = 20)
        {
            if (!Project(at, out Vector2 p)) return;
            float w = 10 + label.Length * 11;
            var r = new Rect(p.x - w / 2, p.y - y - 9, w, 18);
            if (r.x < 0 || r.xMax > _width || r.y < 52 || r.yMax > _height) return;
            Fill(r, Ink, 3);
            Text(r, label, 11, color);
            Fill(new Rect(p.x - 2, p.y - 2, 4, 4), color);
        }

        private static void Segment(Vector2 a, Vector2 b, Color color)
        {
            Vector2 delta = b - a;
            if (delta.sqrMagnitude < 1) return;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(a, Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg), Vector3.one);
            Fill(new Rect(0, -1, delta.magnitude, 2), color);
            GUI.matrix = old;
        }

        private void DrawMineSites()
        {
            // The model and footprint are already drawn in 3D by SitePreview.
            var deposits = Host.Plots(PlayerSide, true);
            for (int i = 0; i < deposits.Length; ++i)
            {
                Vec2 pos = deposits[i];
                if (!Visible(pos) || (HasBuildPreview && _plot.Equals(pos))) continue;
                if (!State.Buildings.Exists(b => b.Hp > 0 && Vec2.Distance(b.Pos, pos) < 2))
                    Marker(pos, i == 0 ? "矿位" : "矿位 · 需驻军", Accent, 0);
            }
        }

        private void DrawWorld()
        {
            bool detailed = !Rig.IsStrategicZoom;
            foreach (var p in State.Points)
                if (Visible(p.Pos)) Marker(p.Pos, p.Name + (p.Contested ? " · 争夺" : p.Progress > 0 ? $" {(int)p.Progress}%" : ""), Team(p.Owner));
            foreach (var c in State.Carts)
                if (Visible(c.Pos)) Marker(c.Pos, c.Name + " " + c.Value, Team(c.Owner));
            foreach (var camp in State.Camps)
                if (detailed && !camp.Cleared && Visible(camp.Pos)) Marker(camp.Pos, camp.Name, Accent);
            bool worker = HasWorker();
            foreach (var r in State.Resources)
                if (r.Left > 0 && Visible(r.Pos))
                    Marker(r.Pos, (r.Kind == "ore" ? "矿" : "木") + (worker ? " " + r.Left : ""), Accent, 12);
            foreach (var b in State.Buildings)
            {
                if (b.Hp <= 0 || (b.Side != PlayerSide && !Visible(b.Pos))) continue;
                string name = SiteName(b.Kind);
                if (b.Side == PlayerSide && detailed)
                {
                    if (!b.Ready) name += b.Paused ? " · 停工" : " " + TimeLeft(b.LeftSeconds);
                    else if (b.Queue.Count > 0) name += " " + b.Queue.Count + " · " + TimeLeft(b.Queue[0].LeftSeconds);
                    else if (b.Kind == "base" && Local.UpgradeSeconds > 0) name += " 升级 " + TimeLeft(Local.UpgradeSeconds);
                }
                if (detailed || b.Kind == "base") Marker(b.Pos, name, Team(b.Side), 21);
                if (b.HasRally && b.Side == PlayerSide && b == _building && _panel == Panel.Facility)
                    Marker(b.Rally, "集结", Jade);
            }
            if (_plan == Plan.Build && RequiresMine) DrawMineSites();
            if (_motion == Motion.Box)
            {
                Fill(Box, new Color(.15f, .85f, .63f, .15f));
                Border(Box, Jade, 2f);
                int count = 0;
                foreach (var u in State.Units) if (InBox(u)) count++;
                var r = new Rect(Box.center.x - 31, Box.yMin - 24, 62, 22);
                Fill(r, Ink, 4);
                Text(r, count + " 人", 13, Jade);
            }
            if (_motion == Motion.Line) Segment(_start, _at, Accent);
            Vector2 previous = _start;
            bool hasPrevious = _motion == Motion.Move;
            var route = hasPrevious ? _trace : _pins;
            for (int i = 0; i < route.Count; i++)
            {
                if (!Project(route[i], out var at)) { hasPrevious = false; continue; }
                if (hasPrevious) Segment(previous, at, Jade);
                if (_motion != Motion.Move) Marker(route[i], (i + 1).ToString(), Jade, 0);
                previous = at;
                hasPrevious = true;
            }
            if (_motion == Motion.Move) Segment(previous, _at, Jade);
            if (_motion == Motion.Pending && BoxArmed)
                Border(new Rect(_start.x - 17, _start.y - 17, 34, 34), Jade, 2);
        }
    }
}
