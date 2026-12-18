using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>Local selection and intent layer. Only the host may change the battle.</summary>
    public sealed partial class RtsInputController : MonoBehaviour
    {
        public BattleBootstrap Bootstrap;
        public Camera MainCamera;
        public int PlayerSide;
        public IReadOnlyList<int> SelectedIds => _selected;
        public bool HasBuildPreview => Active && _plan == Plan.Build && _hasPlot;
        public string PreviewKind => _blueprint;
        public Vec2 PreviewPosition => _plot;
        public bool PreviewValid => HasBuildPreview && string.IsNullOrEmpty(_siteError);
        private FordGameHost Host => Bootstrap.Host;
        private SimState State => Host.State;
        private PlayerState Local => State.Players[PlayerSide];
        private RtsCameraController Rig => Bootstrap.CameraController;
        private bool Active => Bootstrap != null && Bootstrap.IsPlaying && Bootstrap.Host?.State != null
            && MainCamera != null && Rig != null && State.Winner == -2;

        private enum Plan { Direct, Advance, Line, Path, Patrol, Escort, Station, Face, Focus, Build, Rally, Fronts, Tactics, Wounded, PinFire, Volley, PickOne }
        private enum Panel { None, Orders, Site, Facility, Science, Queue, Formation, Supplies, Demolish, Deck, Fronts, Tactics, Supply }
        private Plan _plan;
        private Panel _panel;
        private SimBuilding _building;
        internal SimBuilding InspectedFacility => _panel == Panel.Facility ? _building : null;
        private string _blueprint;
        private string _siteError;
        private int[] _builders;
        private long _validatedTick = -1, _groupTick = -1;
        private const int MaxPins = 12;
        private int _batch = 1, _portraitPage;
        private int _lessons;
        private bool Teaching => Bootstrap.TutorialEnabled && !Bootstrap.IsNetworked && !State.Config.Front;
        private readonly List<int> _selected = new List<int>();
        private readonly Dictionary<int, SimUnit> _living = new Dictionary<int, SimUnit>();
        private int _ships;
        private readonly List<int>[] _groups = { new List<int>(), new List<int>(), new List<int>() };
        private readonly List<Vec2> _pins = new List<Vec2>();
        private FormationKind _formation;
        private int _lastUnit = -1, _lastGroup = -1, _follow = -1;
        private float _tapTime, _recallTime, _noticeUntil;
        private long _undoThrough = -1;
        private Vec2? _siteHint;
        private string _notice, _report;
        private float _reportUntil;
        private int _page;
        private bool _hasPlot;
        private Vec2 _plot;
        private FordGameHost _oldHost;

        private void Awake() { if (MainCamera == null) MainCamera = Camera.main; }

        public void ResetBattle()
        {
            CancelPointer();
            _oldHost = Bootstrap?.Host;
            ResetSpectator();
            ResetDeck();
            _reportUntil = 0;
            EndPlan();
            _selected.Clear();
            foreach (var group in _groups) group.Clear();
            if (Bootstrap?.Host?.State?.Groups != null)
                foreach (var group in State.Groups)
                    if (group.Side == PlayerSide && group.Slot >= 0 && group.Slot < _groups.Length && group.Ids != null)
                        _groups[group.Slot].AddRange(group.Ids);
            _follow = _lastGroup = _lastUnit = -1;
            _building = null;
            _formation = FormationKind.Auto;
            _portraitPage = _lessons = 0;
            _noticeUntil = 0;
            _undoThrough = -1;
            _buttons.Clear();
            _living.Clear();
            _ships = 0;
            _overlaySelection.Clear();
            _clusters.Clear();
            _budgetTick = _mapTick = _groupTick = -1;
        }

        public void ShowReport(string text)
        {
            _report = text;
            _reportUntil = Time.unscaledTime + 8;
        }

        private void Notice(string message)
        {
            _notice = message;
            _noticeUntil = Time.unscaledTime + 2.1f;
        }

        private bool Friendly(SimUnit unit) => unit != null && unit.Side == PlayerSide && unit.Hp > 0;
        private bool Visible(Vec2 pos) => Bootstrap.SpectatorOmniscient || Host.IsVisible(PlayerSide, pos);
        private bool DisplayBuilding(SimBuilding b) => b.Hp > 0 && (!Bootstrap.IsSpectating || b.Kind != "trap") &&
            (b.Side == PlayerSide || Visible(b.Pos));
        private Vector3 World(Vec2 position)
        {
            Vector3 world = TerrainMeshBuilder.SimToWorld(Host.Map, position, State.Tick);
            if (world.y < TerrainMeshBuilder.WaterY && Host.Map.CanWalk(position.X, position.Y, UnitRole.Boat, State.Tick))
                world.y = TerrainMeshBuilder.WaterY;
            return world;
        }
        private bool Project(Vec2 position, out Vector2 point, float height = 0f)
        {
            Vector3 pixel = MainCamera.WorldToScreenPoint(World(position) + Vector3.up * height);
            point = Ui(pixel);
            return pixel.z > 0 && point.x >= 0 && point.x < _width && point.y >= 0 && point.y < _height;
        }

        // Handle a shallow camera ray ending directly at the water line.
        private bool WaterHit(Vector3 origin, Vector3 direction, out Vec2 pos)
        {
            pos = default;
            if (direction.y >= -.0001f) return false;
            float distance = (TerrainMeshBuilder.WaterY - origin.y) / direction.y;
            if (distance < 0) return false;
            pos = TerrainMeshBuilder.WorldToSim(new Vector3(origin.x + direction.x * distance,
                TerrainMeshBuilder.WaterY, origin.z + direction.z * distance));
            return FordMapSim.IsValid(pos) && Host.Map.CanWalk(pos.X, pos.Y, UnitRole.Boat, State.Tick);
        }

        private bool Ground(Vector2 p, out Vec2 pos)
        {
            pos = default;
            var ray = MainCamera.ScreenPointToRay(ScreenPoint(p));
            if (TerrainMeshBuilder.Pick(Host.Map, State.Tick, ray, MainCamera.farClipPlane, out pos)) return true;
            return WaterHit(ray.origin, ray.direction, out pos);
        }

        private SimUnit Find(int id) => _living.TryGetValue(id, out var u) && Friendly(u) ? u : null;

        private void IndexSelection()
        {
            _overlaySelection.Clear();
            foreach (int id in _selected) _overlaySelection.Add(id);
        }

        private void RefreshSelection()
        {
            if (Bootstrap.IsSpectating) { UpdateSpectator(); return; }
            _living.Clear();
            _ships = 0;
            foreach (var u in State.Units)
                if (Friendly(u))
                {
                    _living[u.Id] = u;
                    if (u.Role == UnitRole.Boat) _ships++;
                }
            _selected.RemoveAll(id => !_living.ContainsKey(id));
            if (!Bootstrap.IsNetworked || _groupTick != State.Tick)
            {
                // Apply restored or remote groups after the authoritative tick.
                _groupTick = State.Tick;
                // A paused save can include group changes still waiting for the next tick.
                foreach (var group in _groups) group.Clear();
                foreach (var saved in State.Groups)
                    if (saved.Side == PlayerSide && saved.Slot >= 0 && saved.Slot < _groups.Length && saved.Ids != null)
                        foreach (int id in saved.Ids) if (_living.ContainsKey(id)) _groups[saved.Slot].Add(id);
                foreach (var pending in State.PendingOrders)
                {
                    var cmd = pending.Command;
                    if (pending.Side != PlayerSide || cmd.Type != CommandType.Group || cmd.Slot < 0 || cmd.Slot >= _groups.Length) continue;
                    foreach (var group in _groups) group.RemoveAll(id => Array.IndexOf(cmd.UnitIds,id)>=0);
                    _groups[cmd.Slot].Clear();
                    _groups[cmd.Slot].AddRange(cmd.UnitIds);
                }
            }
            RefreshDetachments();
            _selectedFacilities.RemoveWhere(id=>!State.Buildings.Exists(b=>b.Id==id && b.Side==PlayerSide && b.Hp>0));
            if (_building != null)
                _building = State.Buildings.Find(b => b.Id == _building.Id && b.Side == PlayerSide && b.Hp > 0);
            if (_building == null && (_panel == Panel.Facility || _panel == Panel.Queue ||
                _panel == Panel.Science || _panel == Panel.Demolish || _plan == Plan.Rally))
                EndPlan();
            if (_plan == Plan.Build && _hasPlot && State.Tick != _validatedTick)
                ValidateSite();
            if (_selected.Count == 0 && (_panel == Panel.Orders || _panel == Panel.Formation ||
                (_plan != Plan.Direct && _plan != Plan.Build && _plan != Plan.Rally && _plan != Plan.PickOne && _plan != Plan.Fronts && _plan != Plan.Tactics))) EndPlan();
            if (_follow >= 0)
            {
                var watched = Find(_follow);
                if (watched == null) _follow = -1;
                else Rig.Focus(World(watched.Pos));
            }
        }

        private int SelectedBoats()
        {
            int count = 0;
            if (_ships > 0)
                foreach (int id in _selected)
                    if (Find(id)?.Role == UnitRole.Boat) count++;
            return count;
        }

        private static string ForceSize(int count, int boats) => boats == 0 ? count + " 人" :
            count == boats ? boats + " 艘" : (count - boats) + " 人 " + boats + " 艘";

        private bool HasWorker()
        {
            foreach (int id in _selected)
                if (Find(id) is SimUnit u && Worker(u)) return true;
            return false;
        }

        public void SelectAllArmy()
        {
            if (Bootstrap != null && Bootstrap.IsSpectating) return;
            EndPlan();
            _selected.Clear();
            if (Bootstrap?.Host?.State == null) return;
            foreach (var unit in State.Units)
                if (Friendly(unit) && !Worker(unit) && !_deckAway.Contains(unit.Id)) _selected.Add(unit.Id);
            if (_selected.Count == 0)
                foreach (var unit in State.Units) if (Friendly(unit) && Worker(unit) && !_deckAway.Contains(unit.Id)) _selected.Add(unit.Id);
            if (_selected.Count != 0) SelectedCue();
        }

        private void SelectedCue()
        {
            _portraitPage = 0;
            if (Teaching) _lessons |= 1;
            Bootstrap.SelectCue();
        }

        private void Choose(SimUnit u, bool additive, bool tap)
        {
            if (!Friendly(u)) return;
            EndPlan();
            bool twice = tap && _lastUnit == u.Id && Time.unscaledTime - _tapTime < 0.32f;
            _tapTime = Time.unscaledTime;
            _lastUnit = tap && !twice ? u.Id : -1;
            if (!additive) _selected.Clear();
            if (twice)
            {
                foreach (var v in State.Units)
                    if (Friendly(v) && u.Kind == v.Kind && Vec2.Distance(u.Pos,v.Pos)<=18 && Project(v.Pos, out _) && (!additive || !_selected.Contains(v.Id))) _selected.Add(v.Id);
            }
            else if (!_selected.Contains(u.Id)) _selected.Add(u.Id);
            else if (additive) _selected.Remove(u.Id);
            if (_selected.Count != 0) SelectedCue();
            _noticeUntil = 0f;
        }

        private void UseGroup(int index, bool save)
        {
            if (save) { RequestGroup(index); return; }
            RecallGroup(index);
        }

        private struct Pick
        {
            public SimUnit Unit;
            public SimBuilding Building;
            public SimResource Resource;
            public SimPoint Point;
            public SimCart Cart;
            public bool Empty => Unit == null && Building == null && Resource == null && Point == null && Cart == null;
            public Vec2 Position => Unit?.Pos ?? Building?.Pos ?? Resource?.Pos ?? Point?.Pos ?? Cart?.Pos ?? default;
        }

        // Minimize screen distance across categories, including the drawn label.
        // An explicit station/focus order always overrides ambiguous hits.
        private float BuildingLabelHeight(SimBuilding b)
        {
            if (!b.Ready) return 21f;
            bool tall = b.Kind == "tower" || b.Kind == "base" || b.Kind == "gate";
            if (!tall && b.Hp >= b.MaxHp) return 21f;
            return Mathf.Clamp((tall ? 42f : 33f) * 48f / Mathf.Max(10f, Rig.Distance), 21f, 72f);
        }

        private Pick Nearest(Vector2 pointer, bool issuing)
        {
            Pick pick = default;
            bool enemiesOnly = _plan == Plan.Focus || _plan == Plan.PinFire ||
                _motion == Motion.Hud && _pressed == "deck/pin";
            bool preferSelected = _touch && !issuing && _plan == Plan.Direct && _selected.Count != 0;
            if (issuing || preferSelected) IndexSelection();
            // A tap with an army selected must still leave room to move between ranks.
            float radius = Rig.IsStrategicZoom ? 14f : _selected.Count > 0 ? 17f : 22f;
            float best = radius;
            float bestAnchor = radius;
            bool bestSelected = false;
            bool Better(Vec2 pos, float height, float labelY = 0, bool selected = false)
            {
                if (!Project(pos, out var at)) return false;
                float anchor = Vector2.Distance(pointer, at);
                float distance = anchor;
                if (height > 0 && Project(pos, out var upper, height))
                {
                    var delta = upper - at;
                    float t = Mathf.Clamp01(Vector2.Dot(pointer - at, delta) / Mathf.Max(.001f, delta.sqrMagnitude));
                    distance = Vector2.Distance(pointer, at + delta * t);
                }
                if (labelY != 0) distance = Mathf.Min(distance, Vector2.Distance(pointer, at + new Vector2(0, labelY)));
                // Resolve close taps in a crowd without extending the hit radius or masking a direct hit.
                if (distance >= radius) return false;
                if (selected) distance -= Mathf.Min(3f, distance * .3f);
                // Overlapping body projections can both score zero. Honour an exact foot tap.
                if (distance > best || distance == best &&
                    (anchor > bestAnchor || anchor == bestAnchor && (!selected || bestSelected))) return false;
                best = distance;
                bestAnchor = anchor;
                bestSelected = selected;
                return true;
            }

            // Prioritize vessels under the finger over nearby shore labels.
            // A mixed force can aim at open water without opening a friendly shipyard.
            bool sail = false, deepWater = false;
            if (!enemiesOnly && _plan == Plan.Direct && Host.Map.HasWater && Ground(pointer, out var surface) &&
                Host.Map.CanWalk(surface.X, surface.Y, UnitRole.Boat, State.Tick))
            {
                int boats = SelectedBoats();
                deepWater = Host.Map.TerrainAt(surface.X, surface.Y, State.Tick) == TerrainType.Water;
                sail = boats > 0 && (boats == _selected.Count || deepWater);
                foreach (var u in State.Units)
                {
                    if (u.Role != UnitRole.Boat || !DisplayUnit(u) || issuing && _overlaySelection.Contains(u.Id)) continue;
                    if (Better(u.Pos, 2.8f, selected: preferSelected && _overlaySelection.Contains(u.Id))) pick = new Pick { Unit = u };
                }
                if (pick.Unit != null) return pick;
            }
            if (!enemiesOnly && _plan == Plan.Direct && !sail || _plan == Plan.Station)
            {
                foreach (var q in State.Points)
                    if (Visible(q.Pos) && Better(q.Pos, 0, -20)) pick = new Pick { Point = q };
            }
            if (_plan == Plan.Station) return pick;
            if (!enemiesOnly && _plan == Plan.Direct && !sail)
            {
                foreach (var c in State.Carts)
                    if (Visible(c.Pos) && Better(c.Pos, 0, -20)) pick = new Pick { Cart = c };
                if (Lords && HasWorker())
                    foreach (var r in State.Resources)
                        if (r.Left > 0 && Visible(r.Pos) && Better(r.Pos, 0, -12)) pick = new Pick { Resource = r };
            }
            if (!sail && _plan != Plan.Escort && !State.Config.Front)
                foreach (var b in State.Buildings)
                    if (DisplayBuilding(b) && (b.Side != PlayerSide || !enemiesOnly) && Better(b.Pos, 3.5f, -BuildingLabelHeight(b)))
                        pick = new Pick { Building = b };
            foreach (var u in State.Units)
            {
                if (u.Hp <= 0 || (issuing && _overlaySelection.Contains(u.Id))) continue;
                if (sail && deepWater && u.Role != UnitRole.Boat) continue;
                if (Friendly(u) ? enemiesOnly : _plan == Plan.Escort || !Visible(u.Pos)) continue;
                if (Better(u.Pos, Rig.IsStrategicZoom || u.Role == UnitRole.Boat ? 2.8f : 1.65f,
                    selected: preferSelected && _overlaySelection.Contains(u.Id))) pick = new Pick { Unit = u };
            }
            return pick;
        }

        private void EndPlan()
        {
            _deckMerge = false;
            _pathTarget = null;
            _selectedFacilities.Clear();
            _panel = Panel.None;
            _plan = Plan.Direct;
            _page = 0;
            _pins.Clear();
            ClearPlot();
            _quarterTurns = 0;
            _builders = null;
            _blueprint = null;
            _siteHint = null;
            _follow = -1;
        }

        private void SetPlan(Plan plan)
        {
            EndPlan();
            _plan = plan;
            _noticeUntil = 0;
        }

        private bool Send(SimCommand cmd, string label, bool motion = false)
        {
            if (Bootstrap.IsSpectating) return false;
            if (motion)
            {
                if (_selected.Count == 0) { Notice("先选择己方部队"); return false; }
                cmd.UnitIds = _selected.ToArray();
                cmd.Formation = _formation;
            }
            string error = Bootstrap.Issue(cmd);
            if (!string.IsNullOrEmpty(error)) { Notice(error); return false; }
            if (Teaching)
            {
                if (cmd.Type == CommandType.Move || cmd.Type == CommandType.Advance || cmd.Type == CommandType.Patrol)
                    _lessons |= 2;
                if (cmd.Type == CommandType.Train) _lessons |= 4;
                if (cmd.Type == CommandType.Group) _lessons |= 8;
                if (_lessons == 15)
                {
                    Bootstrap.FinishTutorial();
                    label = "演练完成 · " + label;
                }
            }
            if (motion) EndPlan();
            // Subset orders carry explicit IDs. They still use the normal march history.
            if (motion || cmd.Type == CommandType.Move || cmd.Type == CommandType.Guard ||
                cmd.Type == CommandType.PinFire || cmd.Type == CommandType.VolleyRetreat ||
                cmd.Type == CommandType.Tactics) _undoThrough = State.Tick + 30;
            else if (cmd.Type == CommandType.Undo) _undoThrough = -1;
            Notice(Bootstrap.Paused && cmd.Type != CommandType.Undo ? "已排入命令 · 继续后执行" : label);
            return true;
        }

        private void Line(Vector2 a, Vector2 b)
        {
            if (!Ground(a, out Vec2 from) || !Ground(b, out Vec2 to)) { Notice("在地形上拖出阵线"); return; }
            if (Vec2.Distance(from, to) < 1.2) { Notice("阵线太短，拖远一些"); return; }
            Vec2 mid = new Vec2((from.X + to.X) / 2, (from.Y + to.Y) / 2);
            PreviewTacticalLine(from, to, mid);
        }

        private void Pin(Vec2 point)
        {
            if (_plan == Plan.Path)
            {
                if (_pathTarget != null) { Notice("先退一步取消末尾目标"); return; }
                if (_pins.Count == MaxPins) { Notice("路点已满，点敌军或确认出发"); return; }
                if (_pins.Count == 0 || Vec2.Distance(_pins[_pins.Count - 1], point) >= .25) _pins.Add(point);
                return;
            }
            if (_pins.Count > 0 && Vec2.Distance(point, _pins[_pins.Count - 1]) < 1.25) { FinishPins(); return; }
            if (_pins.Count >= MaxPins) _pins.RemoveAt(_pins.Count - 1);
            _pins.Add(point);
            if (_pins.Count >= MaxPins) FinishPins();
        }

        private void FinishPins()
        {
            if (_pins.Count == 0) { Notice("先指定一个地点"); return; }
            if (_plan == Plan.Path && _pathTarget != null)
            {
                _pathTarget.Points = _pins.ToArray();
                Send(_pathTarget, "沿路线接敌", true);
                return;
            }
            bool patrol = _plan == Plan.Patrol;
            Send(new SimCommand { Type = patrol ? CommandType.Patrol : CommandType.Move, Points = _pins.ToArray() },
                patrol ? "开始巡逻" : "按路线行军", true);
        }

        private void Direct(Vector2 pointer, Pick hit, bool order, bool drag, bool additive)
        {
            if (_plan == Plan.Direct && !order)
            {
                if (Friendly(hit.Unit)) { Choose(hit.Unit, additive, true); return; }
                if (hit.Building?.Side == PlayerSide && !State.Config.Front)
                {
                    InspectBuilding(hit.Building);
                    Bootstrap.SelectCue();
                    return;
                }
                if (_selected.Count == 0) return;
            }
            if (!Ground(pointer, out Vec2 point))
            {
                if (hit.Empty || _plan == Plan.Build || _plan == Plan.Rally) { Notice("请在地图内下令"); return; }
                point = hit.Position;
            }
            if (_plan == Plan.Build) { PositionSite(point); return; }
            if (_plan == Plan.Rally && _building != null)
            {
                if (Send(new SimCommand { Type = CommandType.Rally, BuildingId = _building.Id, Points = new[] { point } }, "已设集结点")) EndPlan();
                return;
            }
            if (_plan == Plan.Fronts) { FrontPoint(point); return; }
            if (_plan == Plan.Tactics) { TacticsPoint(point); return; }
            if (_plan == Plan.PickOne) { DeckCandidates(pointer); return; }
            if (_selected.Count == 0) return;
            if (DeckTarget(point, hit)) return;
            if (_plan == Plan.Patrol || _plan == Plan.Path) { Pin(point); return; }
            if (_plan == Plan.Line) { Notice("按住地面拖出一条阵线"); return; }
            if (_plan == Plan.Face)
            {
                var u = Find(_selected[0]);
                if (u != null) Send(new SimCommand { Type = CommandType.Face, HasFacing = true,
                    Facing = Math.Atan2(point.Y - u.Pos.Y, point.X - u.Pos.X) }, "调整朝向", true);
                return;
            }
            if (_plan == Plan.Escort && !Friendly(hit.Unit)) { Notice("点选其他友军"); return; }
            if (_plan == Plan.Focus && hit.Unit == null && hit.Building == null) { Notice("请选择视野内的敌方目标"); return; }
            if (_plan == Plan.Station && hit.Point == null) { Notice("请选择可见据点"); return; }
            var cmd = new SimCommand { Append = additive };
            var points = drag ? new List<Vec2>(_trace) : new List<Vec2>();
            if (points.Count > 0 && Vec2.Distance(points[points.Count - 1], point) < 1.6) points.RemoveAt(points.Count - 1);
            string label;
            if (_plan == Plan.Advance)
            {
                cmd.Type = CommandType.Advance;
                points.Add(point);
                label = "进攻移动";
            }
            else if (hit.Point != null)
            {
                cmd.Type = CommandType.Station;
                cmd.Slot = State.Points.IndexOf(hit.Point);
                points.Add(hit.Point.Pos);
                label = "驻防 " + hit.Point.Name;
            }
            else if (hit.Cart != null)
            {
                cmd.Type = CommandType.Convoy;
                cmd.TargetId = hit.Cart.Id;
                label = "护送 " + hit.Cart.Name;
            }
            else if (hit.Resource != null)
            {
                if (!HasWorker()) { Notice("请先选择农民"); return; }
                var workers = new List<int>();
                foreach (int id in _selected)
                    if (Find(id) is SimUnit u && Worker(u)) workers.Add(id);
                Send(new SimCommand { Type = CommandType.Gather, TargetId = hit.Resource.Id, UnitIds = workers.ToArray() }, "开始采集");
                EndPlan();
                return;
            }
            else if (Friendly(hit.Unit))
            {
                cmd.Type = CommandType.Escort;
                cmd.TargetId = hit.Unit.Id;
                label = "护卫 " + hit.Unit.Name;
            }
            else if (hit.Building?.Side == PlayerSide)
            {
                cmd.Type = CommandType.Return;
                label = "回营";
            }
            else if (hit.Unit != null || hit.Building != null)
            {
                cmd.Type = CommandType.Focus;
                cmd.TargetId = hit.Unit?.Id ?? -1;
                cmd.BuildingId = hit.Building?.Id;
                label = "集中攻击";
            }
            else
            {
                cmd.Type = CommandType.Move;
                points.Add(point);
                int boats = SelectedBoats();
                label = boats == 0 ? "移动" : boats < _selected.Count ? "水陆协同移动" : "沿水路航行";
            }
            cmd.Points = points.ToArray();
            Send(cmd, label, true);
        }
    }
}
