using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private Texture2D _mapTexture;
        private readonly Color32[] _mapPixels = new Color32[FordMapSim.CellCount];
        private long _mapTick = -1;
        private Rect Mini => Bootstrap.IsSpectating
            ? new Rect(Bootstrap.LeftHanded ? _width-116 : 8, _height-72, 108, 64)
            : new Rect(Bootstrap.LeftHanded ? _width - 158 : 10, _height - 98, 148, 88);
        private Color Team(int side)
        {
            // Unlike text on cream controls, the team marks sit on dark bars and terrain.
            if (side < 0 || side > 1) return MapTint.Neutral;
            if (Bootstrap.IsSpectating && !Bootstrap.ColorAssist)
                return HanStyle.FactionColor(State.Players[side].Faction, side);
            if (!Bootstrap.ColorAssist) return side == PlayerSide ? MapTint.Ally : MapTint.Foe;
            return side == PlayerSide ? MapTint.AllyAssist : MapTint.FoeAssist;
        }

        private struct UnitCluster
        {
            public int Count, Side, Boats;
            public double Hp, MaxHp;
            public Vector2 Center;
            public bool Fighting, Selected;
        }

        // Buckets hold visible actors only. They are cleared even when rewinding or restoring an earlier tick.
        private readonly Dictionary<(int x, int y, int side), UnitCluster> _clusters =
            new Dictionary<(int, int, int), UnitCluster>();
        private readonly HashSet<int> _overlaySelection = new HashSet<int>();

        private void GroupMarker(Vector2 screen, int size, SimUnit u, bool selected)
        {
            var key = ((int)screen.x / size, (int)screen.y / size, u.Side);
            _clusters.TryGetValue(key, out var cell);
            cell.Side = u.Side;
            cell.Count++;
            if (u.Role == UnitRole.Boat) cell.Boats++;
            cell.Hp += u.Hp;
            cell.MaxHp += u.MaxHp;
            cell.Center += screen;
            cell.Fighting |= u.Engaged;
            cell.Selected |= selected;
            _clusters[key] = cell;
        }

        private bool DisplayUnit(SimUnit u) => u.Hp > 0 && (u.Side == PlayerSide || Visible(u.Pos));

        private void FocusMini(Vector2 at)
        {
            TakeCamera();
            float x = Mathf.InverseLerp(Mini.xMin, Mini.xMax, at.x);
            float y = Mathf.InverseLerp(Mini.yMax, Mini.yMin, at.y);
            Rig.Focus(new Vector3(x * 168, 0, y * 100), Rig.IsStrategicZoom ? 48f : -1f);
        }

        private static Color GroundTint(TerrainType t) => t switch
        {
            TerrainType.Water => MapTint.Water,
            TerrainType.Ford => MapTint.Ford,
            TerrainType.Forest => MapTint.Forest,
            TerrainType.Cliff => MapTint.Cliff,
            TerrainType.Mud => MapTint.Mud,
            TerrainType.Slope => MapTint.Slope,
            TerrainType.Bridge => MapTint.Bridge,
            TerrainType.Road => MapTint.Road,
            _ => MapTint.Field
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
                Color tint = MapTint.Unexplored;
                if (Bootstrap.SpectatorOmniscient || Host.IsExplored(PlayerSide, pos))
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
            if (!Bootstrap.IsSpectating && _selected.Count==0 && _panel==Panel.None && _plan==Plan.Direct && !ShowDeck) return;
            PaintMap();
            var mini = Mini;
            Plate(new Rect(mini.x - 4, mini.y - 4, mini.width + 8, mini.height + 8));
            _buttons.Add((mini, "mini"));
            GUI.DrawTexture(mini, _mapTexture);
            // Highlight the drag surface without moving the map under the pointer.
            if (_motion == Motion.Mini) Border(mini, ChibiTheme.Porcelain, 2);
            foreach (var p in State.Points)
                if (Bootstrap.IsSpectating || Host.IsExplored(PlayerSide, p.Pos))
                    Dot(p.Pos, Bootstrap.IsSpectating || Visible(p.Pos) ? Team(p.Owner) : Muted, 3.5f);
            foreach (var p in State.Resources)
                if (p.Left > 0 && Visible(p.Pos)) Dot(p.Pos, Accent, 1.6f);
            foreach (var b in State.Buildings)
                if (DisplayBuilding(b)) Dot(b.Pos, Team(b.Side), b.Kind == "base" ? 4f : 2.5f);
            _clusters.Clear();
            var home = Host.Home(PlayerSide);
            bool threatened = false;
            foreach (var u in State.Units)
            {
                if (!DisplayUnit(u)) continue;
                GroupMarker(MapPoint(u.Pos), 6, u, _overlaySelection.Contains(u.Id));
                if (!Bootstrap.IsSpectating && u.Side == 1 - PlayerSide && Vec2.Distance(home, u.Pos) < 12) threatened = true;
            }
            if (threatened)
            {
                var point = MapPoint(home);
                float extent = 6 + (State.Tick % 10) * .4f;
                Border(new Rect(point.x - extent, point.y - extent, 2 * extent, 2 * extent), Team(1 - PlayerSide), 2);
            }
            foreach (var cell in _clusters.Values)
            {
                Vector2 at = cell.Center / cell.Count;
                float r = cell.Count > 4 ? 3.5f : cell.Count > 1 ? 2.7f : 2;
                bool foe = cell.Side == 1 - PlayerSide;
                var dot = new Rect(at.x - r, at.y - r, r * 2, r * 2);
                if (cell.Fighting)
                    Border(new Rect(at.x - r - 2, at.y - r - 2, r * 2 + 4, r * 2 + 4), ChibiTheme.Porcelain);
                Fill(dot, Team(cell.Side), foe && Bootstrap.ColorAssist ? 5 : 0);
                if (cell.Selected) Border(dot, ChibiTheme.Porcelain);
                if (cell.Boats > 0) Fill(new Rect(dot.x - 1, dot.yMax + 1, dot.width + 2, 1), ChibiTheme.Porcelain);
                if (foe && Bootstrap.ColorAssist) Fill(new Rect(at.x - 1, at.y - 1, 2, 2), Ink);
            }
            foreach (var c in State.Carts)
                if (Visible(c.Pos)) Dot(c.Pos, Accent, 2.5f);
            for (int i = 0; i < PreviewCount; i++)
            {
                var site = PreviewPoint(i);
                Dot(site, Ink, 4);
                Dot(site, PreviewValid ? Jade : Danger, 3);
            }
            var center = MapPoint(new Vec2(Rig.Pivot.x / 2f, Rig.Pivot.z / 2f));
            float radius = Mathf.Clamp(Rig.Distance * .24f, 3f, 31f);
            Border(Rect.MinMaxRect(Mathf.Max(mini.x, center.x - radius * 1.45f), Mathf.Max(mini.y, center.y - radius),
                Mathf.Min(mini.xMax, center.x + radius * 1.45f), Mathf.Min(mini.yMax, center.y + radius)), ChibiTheme.Porcelain);
        }

        private void Marker(Vec2 at, string label, Color color, float y = 20)
        {
            if (!Project(at, out Vector2 p)) return;
            float w = 10 + HanStyle.Text(label).Length * 11;
            var r = new Rect(p.x - w / 2, p.y - y - 9, w, 18);
            if (r.x < 0 || r.xMax > _width || r.y < 52 || r.yMax > _height) return;
            Fill(r, ChibiTheme.Lagoon, 6);
            Text(r, label, 11, Color.Lerp(color, ChibiTheme.Porcelain, .55f));
            if (y >= 12) Fill(new Rect(p.x - 2, p.y - 2, 4, 4), color);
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
                if (!State.Buildings.Exists(b => b.Hp > 0 && (b.Side == PlayerSide || Visible(b.Pos)) && Vec2.Distance(b.Pos, pos) < 2))
                    Marker(pos, i == 0 ? "矿位" : "矿位 · 需驻军", Accent, 0);
            }
        }

        private void DrawHealth(float x, float y, float width, double hp, double max, int side)
        {
            var ratio = Mathf.Clamp01((float)(hp / Math.Max(1, max)));
            var r = new Rect(x - width / 2, y, width, 5);
            Fill(r, Ink);
            Fill(new Rect(r.x + 1, y + 1, (width - 2) * ratio, 3), Team(side));
            if (ratio < .3f) Fill(new Rect(r.x - 3, y, 2, 5), ChibiTheme.Porcelain);
        }

        private void DrawArmy(bool detailed)
        {
            // The 3D direction markers and spectator header already show both armies.
            // Preserve the extra team cues when colour assistance is enabled.
            bool grand = Bootstrap.IsSpectating && FordGameHost.IsGrandBattle(State.Config);
            if (grand && !detailed && !Bootstrap.ColorAssist) return;
            IndexSelection();
            // Large selections already have ground rings and portrait bars.
            // Keep wounded units visible without covering them in full bars.
            bool smallGroup = _overlaySelection.Count <= 8;
            _clusters.Clear();
            foreach (var u in State.Units)
            {
                if (!DisplayUnit(u)) continue;
                bool selected = _overlaySelection.Contains(u.Id);
                bool hurt = u.Hp < u.MaxHp;
                bool showBar = grand ? u.Id == _watchUnit || u.Hp < u.MaxHp * .3 : hurt || (selected && smallGroup);
                if (detailed && !showBar && !Bootstrap.ColorAssist) continue;
                if (!Project(u.Pos, out var p, u.Role == UnitRole.Boat ? 3.1f : 2.3f)) continue;
                if (!detailed)
                {
                    GroupMarker(p, 40, u, selected);
                    continue;
                }
                if (showBar) DrawHealth(p.x, p.y - 7, selected && smallGroup ? 30 : 23, u.Hp, u.MaxHp, u.Side);
                if (Bootstrap.ColorAssist)
                {
                    var mark = new Rect(p.x - 4, p.y - 17, 8, 8);
                    if (u.Side == PlayerSide) Fill(mark, Team(u.Side));
                    else Border(mark, Team(u.Side), 2);
                }
            }
            if (detailed) return;
            foreach (var c in _clusters.Values)
            {
                var p = c.Center / c.Count;
                // Split opposing labels vertically when armies meet.
                float y = p.y + (c.Side == PlayerSide ? -22 : 1);
                float w = (c.Count < 10 ? 26 : 36) + (c.Boats > 0 ? 12 : 0);
                if (Bootstrap.IsSpectating) w += 10;
                var badge = new Rect(p.x - w / 2, y, w, 20);
                Fill(badge, ChibiTheme.Lagoon, 3);
                if (c.Selected || c.Fighting) Border(badge, c.Selected ? ChibiTheme.Porcelain : Danger);
                string mark = Bootstrap.ColorAssist ? (c.Side == PlayerSide ? "我" : c.Side == 2 ? "野" : "敌") : "";
                if (Bootstrap.IsSpectating && c.Side < 2) mark = c.Side == 0 ? "西" : "东";
                if (c.Boats == c.Count) mark += "舰";
                Text(badge, mark + c.Count, 11, Color.Lerp(Team(c.Side), ChibiTheme.Porcelain, .55f));
                DrawHealth(p.x, y + 16, w, c.Hp, c.MaxHp, c.Side);
            }
        }

        private void DrawIntent()
        {
            if (_selected.Count == 0 || _panel != Panel.None || _motion == Motion.Move || _plan != Plan.Direct) return;
            var leader = Find(_selected[0]);
            if (leader == null) return;
            // Trace only the lead unit. Never draw a hidden enemy's current coordinates.
            bool valid = Project(leader.Pos, out var previous);
            if (valid)
            {
                var facing = new Vec2(leader.Pos.X + Math.Cos(leader.Facing), leader.Pos.Y + Math.Sin(leader.Facing));
                if (Project(facing, out var front)) Segment(previous, front, Accent);
            }
            bool aiming = leader.Order == CommandType.Focus || leader.EnemyId >= 0;
            if (aiming)
            {
                Vec2? target = null;
                int id = leader.EnemyId >= 0 ? leader.EnemyId : leader.TargetId;
                if (id >= 0)
                    foreach (var u in State.Units)
                        if (u.Id == id && DisplayUnit(u)) { target = u.Pos; break; }
                if (!target.HasValue && !string.IsNullOrEmpty(leader.TargetBuildingId))
                    foreach (var b in State.Buildings)
                        if (b.Id == leader.TargetBuildingId && Visible(b.Pos)) { target = b.Pos; break; }
                if (target.HasValue && Project(target.Value, out var enemy))
                {
                    if (valid) Segment(previous, enemy, Team(1 - PlayerSide));
                    Border(new Rect(enemy.x - 12, enemy.y - 12, 24, 24), Team(1 - PlayerSide), 2);
                    return;
                }
                if (leader.Order == CommandType.Focus) return;
            }
            // Route is authoritative up to the next waypoint. Subsequent orders
            // remain dotted by their waypoints until pathfinding has run for them.
            int remaining = 40;
            foreach (var pos in leader.Route)
            {
                if (!Project(pos, out var next)) { valid = false; continue; }
                if (valid) Segment(previous, next, Jade);
                previous = next;
                valid = true;
                if (--remaining == 0) break;
            }
            for (int i = leader.WaypointIndex; i < leader.Waypoints.Count && i < leader.WaypointIndex + MaxPins; i++)
            {
                if (!Project(leader.Waypoints[i], out var next)) { valid = false; continue; }
                if (valid && remaining > 0) Segment(previous, next, Accent);
                Border(new Rect(next.x - 4, next.y - 4, 8, 8), Accent, 2);
                previous = next;
                valid = true;
            }
        }

        private void DrawWorld()
        {
            bool detailed = !Rig.IsStrategicZoom;
            if (!Bootstrap.IsSpectating) DrawIntent();
            DrawArmy(detailed);
            foreach (var p in State.Points)
                if (Visible(p.Pos))
                {
                    string status = p.Contested ? " · 争夺" : p.Progress > 0 ? $" {(int)p.Progress}%" : "";
                    if (!Bootstrap.IsSpectating && p.FlagSide >= 0 && p.FlagUntil > State.Tick)
                        status += $" · {(p.FlagSide == PlayerSide ? "我旗" : "敌旗")}{(p.FlagUntil - State.Tick + 9) / 10}秒";
                    Marker(p.Pos, p.Name + status, Team(p.Owner));
                }
            foreach (var c in State.Carts)
                if (Visible(c.Pos)) Marker(c.Pos, c.Name + " " + c.Value, Team(c.Owner));
            foreach (var camp in State.Camps)
                if (!Bootstrap.IsSpectating && detailed && !camp.Cleared && Visible(camp.Pos)) Marker(camp.Pos, camp.Name, Accent);
            bool worker = HasWorker();
            foreach (var r in State.Resources)
                if (!Bootstrap.IsSpectating && r.Left > 0 && Visible(r.Pos))
                    Marker(r.Pos, (r.Kind == "ore" ? "矿" : "木") + (worker ? " " + r.Left : ""), Accent, 12);
            foreach (var b in State.Buildings)
            {
                if (!DisplayBuilding(b)) continue;
                if (Bootstrap.IsSpectating && b.Kind!="base" && b.Id!=_watchBuilding && b.Hp>=b.MaxHp) continue;
                string name = (_selectedFacilities.Contains(b.Id)?"✓ ":"")+SiteName(b.Kind);
                if (!Bootstrap.IsSpectating && b.Side == PlayerSide && detailed)
                {
                    if (!b.Ready) name += b.Paused ? " · 停工" : " " + TimeLeft(b.LeftSeconds);
                    else if (b.Kind == "gate" && b.GateLocked) name += " · 锁闭";
                    else if (b.Queue.Count > 0) name += " " + b.Queue.Count + " · " + TimeLeft(b.Queue[0].LeftSeconds);
                    else if (b.Kind == "base" && Local.UpgradeSeconds > 0) name += " 升级 " + TimeLeft(Local.UpgradeSeconds);
                }
                if (detailed || b.Kind == "base")
                {
                    float lift = BuildingLabelHeight(b);
                    Marker(b.Pos, name, Team(b.Side), lift);
                    if (Project(b.Pos, out var bp))
                    {
                        if (b.Hp < b.MaxHp) DrawHealth(bp.x, bp.y - lift - 16, 52, b.Hp, b.MaxHp, b.Side);
                        if (!Bootstrap.IsSpectating && b.Side == PlayerSide && b.Ready && b.Queue.Count > 0)
                            Progress(new Rect(bp.x - 26, bp.y - 11, 52, 3), b.Queue[0]);
                        else if ((Bootstrap.IsSpectating || b.Side == PlayerSide) && !b.Ready)
                        {
                            Fill(new Rect(bp.x - 26, bp.y - 11, 52, 3), Ink);
                            Fill(new Rect(bp.x - 26, bp.y - 11, 52 * Mathf.Clamp01((float)b.Progress), 3), Accent);
                        }
                    }
                }
                if (b.HasRally && b.Side == PlayerSide && b == _building && _panel == Panel.Facility)
                    Marker(b.Rally, "集结", Jade);
            }
            if (Bootstrap.IsSpectating) return;
            if (_plan == Plan.Build && RequiresMine) DrawMineSites();
            if (_motion == Motion.Box)
            {
                Fill(Box, new Color(.15f, .85f, .63f, .15f));
                Border(Box, Jade, 2f);
                int count = 0, boats = 0;
                foreach (var u in State.Units)
                    if (InBox(u)) { count++; if (u.Role == UnitRole.Boat) boats++; }
                float width = boats > 0 && boats < count ? 108 : 62;
                var r = new Rect(Mathf.Clamp(Box.center.x - width / 2, 0, _width - width),
                    Mathf.Clamp(Box.yMin - 24, 54, _height - 23), width, 22);
                Fill(r, ChibiTheme.Lagoon, 4);
                Text(r, ForceSize(count, boats), 13, ChibiTheme.Porcelain);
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
            if (_plan == Plan.Path && _pathTarget != null)
            {
                // Only project a live, visible target. Never track it through the fog.
                var goal = string.IsNullOrEmpty(_pathTarget.BuildingId)
                    ? State.Units.Find(u => u.Id == _pathTarget.TargetId && u.Hp > 0)?.Pos
                    : State.Buildings.Find(b => b.Id == _pathTarget.BuildingId && b.Hp > 0)?.Pos;
                if (goal.HasValue && Visible(goal.Value) && Project(goal.Value, out var end))
                {
                    if (hasPrevious) Segment(previous, end, Danger);
                    Marker(goal.Value, "集火", Danger);
                }
            }
            if (_motion == Motion.Move && hasPrevious) Segment(previous, _at, Jade);
            if (_motion == Motion.Pending && BoxArmed)
                Border(new Rect(_start.x - 17, _start.y - 17, 34, 34), Jade, 2);
        }
    }

    // 小地图上的阵营色与地形色属于战场语义，不并入界面色板。集中命名，绘制时不再写内联颜色。
    internal static class MapTint
    {
        internal static readonly Color Neutral = new Color32(255, 199, 99, 255);
        internal static readonly Color Ally = new Color32(66, 218, 172, 255);
        internal static readonly Color Foe = new Color32(255, 113, 84, 255);
        internal static readonly Color AllyAssist = new Color32(94, 202, 255, 255);
        internal static readonly Color FoeAssist = new Color32(255, 171, 32, 255);
        internal static readonly Color Unexplored = new Color32(32, 102, 108, 255);
        internal static readonly Color Water = new Color32(50, 130, 167, 255);
        internal static readonly Color Ford = new Color32(111, 185, 188, 255);
        internal static readonly Color Forest = new Color32(39, 103, 77, 255);
        internal static readonly Color Cliff = new Color32(100, 80, 75, 255);
        internal static readonly Color Mud = new Color32(136, 95, 69, 255);
        internal static readonly Color Slope = new Color32(160, 139, 95, 255);
        internal static readonly Color Bridge = new Color32(238, 206, 148, 255);
        internal static readonly Color Road = new Color32(205, 164, 104, 255);
        internal static readonly Color Field = new Color32(130, 147, 83, 255);
    }
}
