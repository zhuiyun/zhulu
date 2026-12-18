using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // The draft freezes unit IDs. A late recruit or a change of camera never
    // changes who receives the next confirmation.
    public sealed partial class RtsInputController
    {
        private string _tacticMode;
        private readonly List<Vec2> _tacticPoints = new List<Vec2>(6);
        private readonly List<int> _tacticLanes = new List<int>(3);
        private int[] _tacticIds;
        private int _tacticMask, _waveTicket, _waveReady, _waveMembers, _ramId;
        private long _waveTick = -1, _expectWaveThrough = -1;
        private Vec2[] _tacticSlots;
        private SimCommand _tacticDraft;

        private void ResetTactics()
        {
            _tacticMode = null;
            _tacticPoints.Clear();
            _tacticLanes.Clear();
            _tacticIds = null;
            _tacticSlots = null;
            _tacticDraft = null;
            _waveTick = _expectWaveThrough = -1;
            _tacticMask = _waveTicket = _waveReady = _waveMembers = _ramId = 0;
        }

        private void UpdateTactics()
        {
            if (_waveTick == State.Tick || (_waveTicket <= 0 && _expectWaveThrough < State.Tick)) return;
            _waveTick = State.Tick;
            if (_waveTicket == 0)
            {
                foreach (int id in _tacticIds)
                {
                    var member = Find(id);
                    if (member == null || member.RallyWing <= 0) continue;
                    _waveTicket = member.TacticalTicket;
                    _expectWaveThrough = -1;
                    break;
                }
                if (_waveTicket == 0) return;
            }
            int ready = _waveReady;
            _waveMembers = ReadyWings(_waveTicket, out _waveReady);
            if (_waveMembers == 0) _waveTicket = 0;
            else if (_waveReady != 0 && ready != _waveReady && _panel == Panel.None && _plan == Plan.Direct)
                Notice("联攻 · " + WingsCount(_waveReady) + " 路就位，点联攻发令");
        }

        private static int WingsCount(int mask) => (mask & 1) + ((mask >> 1) & 1) + ((mask >> 2) & 1);

        private int ReadyWings(int ticket, out int ready)
        {
            int mask = 0, missing = 0;
            foreach (var u in State.Units)
            {
                if (!Friendly(u) || u.TacticalTicket != ticket || u.RallyWing < 1 || u.RallyWing > 3) continue;
                int wing = 1 << (u.RallyWing - 1);
                mask |= wing;
                if (u.Order != CommandType.Guard) missing |= wing;
            }
            ready = mask & ~missing;
            return mask;
        }

        private void PreviewTacticalLine(Vec2 from, Vec2 to, Vec2 mid)
        {
            if (_plan != Plan.Line)
            {
                Send(new SimCommand { Type = CommandType.Move, FormationLine = new[] {from,to}, Points = new[] {mid} },
                    "画线列阵", true);
                return;
            }
            ResetTactics();
            _tacticMode = "line";
            _tacticIds = _selected.ToArray();
            _tacticDraft = new SimCommand { Type = CommandType.Move, UnitIds = _tacticIds, Formation = _formation,
                FormationLine = new[] {from,to}, Points = new[] {mid}, HasFacing = true, Kind = "deploy-line" };
            LineSlots();
            Open(Panel.Tactics);
        }

        private void LineSlots()
        {
            var line = _tacticDraft.FormationLine;
            Vec2 mid = _tacticDraft.Points[0];
            var ids = new HashSet<int>(_tacticIds);
            var units = State.Units.FindAll(u => Friendly(u) && ids.Contains(u.Id));
            Vec2 center = FordGameHost.FormationCenter(units);
            double nx = line[0].Y - line[1].Y, ny = line[1].X - line[0].X;
            bool flip = _tacticDraft.Kind == "reverse-line";
            if (((mid.X - center.X) * nx + (mid.Y - center.Y) * ny < 0) != flip) { nx = -nx; ny = -ny; }
            _tacticDraft.Facing = Math.Atan2(ny, nx);
            var slow = UnitRole.Guard;
            foreach (var u in units)
                if (u.Role != UnitRole.Boat && FordMapSim.Speed(u.Role,TerrainType.Plain) < FordMapSim.Speed(slow,TerrainType.Plain))
                    slow = u.Role;
            _tacticSlots = Host.Map.ComputeDeployment(units,mid,slow,State.Tick,_formation,line,flip);
        }

        private bool TacticsButton(string key)
        {
            if (!key.StartsWith("tactics/", StringComparison.Ordinal)) return false;
            string verb = key.Substring(8);
            if (verb == "confirm" || verb == "sea" || verb == "shore" || verb == "both")
            {
                if (_tacticDraft == null || _panel != Panel.Tactics) return true;
                if (_tacticMode == "water") _tacticDraft.Slot = verb == "both" ? 2 : verb == "shore" ? 1 : 0;
                ConfirmTactic();
                return true;
            }
            if (verb == "flip" && _tacticDraft?.FormationLine != null)
            {
                _tacticDraft.Kind = _tacticDraft.Kind == "deploy-line" ? "reverse-line" : "deploy-line";
                LineSlots();
                return true;
            }
            if (verb == "redraw")
            {
                if (_tacticMode == "line") SetPlan(Plan.Line);
                else { _tacticPoints.Clear(); _tacticDraft = null; _tacticSlots = null; SetPlan(Plan.Tactics); }
                return true;
            }
            if (verb == "strike" || verb.StartsWith("adjust", StringComparison.Ordinal))
            {
                if (_tacticMode != "progress" || _waveTicket == 0) return true;
                _tacticMask = verb == "strike" ? _waveReady : 1 << (verb[verb.Length - 1] - '1');
                if (_tacticMask == 0) { Notice("还没有一路就位"); return true; }
                var ready = State.Units.FindAll(u => Friendly(u) && u.TacticalTicket == _waveTicket &&
                    u.RallyWing > 0 && (_tacticMask & (1 << (u.RallyWing - 1))) != 0);
                _tacticIds = ready.ConvertAll(u => u.Id).ToArray();
                _tacticMode = verb == "strike" ? "strike" : "adjust";
                _tacticPoints.Clear();
                if (_tacticMode == "strike") PreviewTactic();
                else SetPlan(Plan.Tactics);
                return true;
            }
            if (verb != "shift" && verb != "clear" && verb != "water" && verb != "sync" && verb != "new") return false;
            ResetTactics();
            var chosen = _selected.FindAll(id => Find(id) != null && !_deckAway.Contains(id));
            if (chosen.Count == 0) { Notice("先选择待命部队"); return true; }
            _tacticIds = chosen.ToArray();
            _tacticMode = verb == "new" ? "sync" : verb;
            if (verb == "clear")
            {
                _ramId = chosen.Find(id => Find(id).Kind == "ram");
                if (_ramId == 0) { Notice("请先选择冲车"); return true; }
            }
            if (verb == "water" && (!chosen.Exists(id => Find(id).Role == UnitRole.Boat) ||
                !chosen.Exists(id => Find(id).Role != UnitRole.Boat)))
            {
                Notice("请合选陆军和水师");
                return true;
            }
            if (_tacticMode == "sync")
            {
                if (verb != "new")
                {
                    foreach (var id in chosen)
                    {
                        var u = Find(id);
                        if (u.RallyWing == 0 || u.TacticalTicket <= 0) continue;
                        _tacticMode = "progress";
                        _waveTicket = u.TacticalTicket;
                        _waveMembers = ReadyWings(_waveTicket, out _waveReady);
                        Open(Panel.Tactics);
                        return true;
                    }
                }
                for (int i = 0; i < _groups.Length; i++)
                    if (_groups[i].Exists(chosen.Contains)) { _tacticMask |= 1 << i; _tacticLanes.Add(i+1); }
                if (_tacticLanes.Count < 2) { Notice("请合选至少两支编队"); return true; }
            }
            SetPlan(Plan.Tactics);
            return true;
        }

        private string TacticsHint()
        {
            if (_tacticMode == "water") return _tacticPoints.Count == 0 ? "点水师掩护位" : "点陆军登陆点";
            if (_tacticMode == "shift") return "点新阵心 · 保持朝向";
            if (_tacticMode == "clear") return "点冲车通道尽头";
            if (_tacticMode == "adjust") return "重新指定本路等待点";
            int i = _tacticPoints.Count;
            return i/2 < _tacticLanes.Count ? _tacticLanes[i/2] + " 队 · " +
                (i%2 == 0 ? "点等待位置" : "点进攻目标") : "检查待命点";
        }

        private void TacticsPoint(Vec2 point)
        {
            if (_tacticMode == "water" && _tacticPoints.Count == 0 && !Host.Map.CanSail(point, State.Tick))
            {
                Notice("先点可通航的水面");
                return;
            }
            _tacticPoints.Add(point);
            int wanted = _tacticMode == "water" ? 2 : _tacticMode == "sync" ? _tacticLanes.Count * 2 : 1;
            if (_tacticPoints.Count >= wanted) PreviewTactic();
        }

        private void PreviewTactic()
        {
            _tacticDraft = _tacticMode == "clear" ? Host.PreviewPassage(PlayerSide,_ramId,_tacticPoints[0]) :
                new SimCommand { Type = CommandType.Tactics, UnitIds = _tacticIds, Kind = _tacticMode,
                    OrderId = _waveTicket, Slot = _tacticMask, Points = _tacticPoints.ToArray() };
            string error = Host.PreviewTactic(PlayerSide,_tacticDraft,out _tacticSlots);
            if (!string.IsNullOrEmpty(error))
            {
                _tacticSlots = null;
                _tacticDraft = null;
                _tacticPoints.Clear();
                if (_tacticMode == "strike") EndPlan();
                Notice(error);
                return;
            }
            Open(Panel.Tactics);
        }

        private void ConfirmTactic()
        {
            if (Array.Exists(_tacticDraft.UnitIds,id => Find(id) == null || _deckAway.Contains(id)))
            {
                EndPlan();
                Notice("人员有变，请重选");
                return;
            }
            if (_tacticMode != "line")
            {
                var error = Host.PreviewTactic(PlayerSide,_tacticDraft,out var slots);
                if (!string.IsNullOrEmpty(error)) { EndPlan(); Notice(error); return; }
                if (slots != null)
                {
                    for (int i=0; i<slots.Length; i++)
                        if (Vec2.Distance(slots[i],_tacticSlots[i]) > .5)
                        {
                            _tacticSlots = slots;
                            Notice("站位已变，请再次确认");
                            return;
                        }
                }
            }
            string label = _tacticMode switch {
                "line" => "画线列阵 · 过桥收窄", "shift" => "整阵平移", "clear" => "让路后冲车前进",
                "sync" => "各路就位后再点联攻", "strike" => "已就位部队出击", "adjust" => "本路改道",
                _ => _tacticDraft.Slot == 0 ? "水师先行" : _tacticDraft.Slot == 1 ? "陆军先行" : "水陆并进" };
            if (!Send(_tacticDraft,label)) return;
            if (_tacticMode == "sync") _expectWaveThrough = State.Tick + 30;
            EndPlan();
        }

        private string TacticsOptions()
        {
            if (_tacticMode == "progress")
            {
                Item("tactics/strike", "就位先攻", WingsCount(_waveReady)+" 路", _waveReady == 0);
                for (int i=0;i<3;i++)
                    if ((_waveMembers & (1 << i)) != 0)
                        Item("tactics/adjust"+(i+1), "改 "+(i+1)+" 队", (_waveReady & (1 << i))==0 ? "行进中" : "已到位");
                Item("tactics/new","重新联攻","重新设点");
                return $"联攻 · {WingsCount(_waveReady)}/{WingsCount(_waveMembers)} 路就位";
            }
            int n = _tacticDraft?.UnitIds.Length ?? 0;
            if (_tacticMode == "water")
            {
                Item("tactics/sea","船到再进","水师先行");
                Item("tactics/shore","陆军先行","陆军到再进");
                Item("tactics/both","同时出发","各走各路");
            }
            else
            {
                var action = _tacticMode switch {
                    "line" => "执行列阵", "clear" => "让路前进", "sync" => "分路就位",
                    "strike" => "仅就位先攻", "adjust" => "改等待点", _ => "整阵平移" };
                Item("tactics/confirm",action,_tacticMode == "clear" ? (n-1)+" 人让行" : n+" 人");
            }
            if (_tacticMode == "line") Item("tactics/flip","转向","反转正面");
            if (_tacticMode != "strike") Item("tactics/redraw","重新指定","不发令");
            return _tacticMode == "water" ? "水陆分令 · 确认次序" : "战术预览 · "+n+" 人";
        }

        private void DrawTactics()
        {
            if (_plan != Plan.Tactics && _panel != Panel.Tactics) return;
            if (_tacticSlots != null)
                foreach(var slot in _tacticSlots)
                    if (Project(slot,out var p)) Border(new Rect(p.x-4,p.y-4,8,8),Accent,2);
            if (_tacticMode == "line" && _tacticDraft != null)
            {
                var line = _tacticDraft.FormationLine;
                if (Project(line[0], out var a) && Project(line[1], out var b)) Segment(a,b,Accent);
                var c = _tacticDraft.Points[0];
                Marker(new Vec2(c.X+3*Math.Cos(_tacticDraft.Facing),c.Y+3*Math.Sin(_tacticDraft.Facing)),"正面",Jade);
            }
            if (_tacticMode == "clear" && _tacticPoints.Count > 0 && Find(_ramId) is SimUnit ram &&
                Project(ram.Pos,out var origin) && Project(_tacticPoints[0],out var goal))
            {
                Segment(origin,goal,Accent);
                for (int i = 0; i < (_tacticSlots?.Length ?? 0); i++)
                    if (Find(_tacticDraft.UnitIds[i+1]) is SimUnit mover && Project(mover.Pos,out var from) &&
                        Project(_tacticSlots[i],out var to)) Segment(from,to,Jade);
            }
            for (int i=0; i<_tacticPoints.Count; i++)
            {
                bool wing = _tacticMode == "sync" && i/2 < _tacticLanes.Count;
                string label = _tacticMode == "water" ? (i==0 ? "水师" : "陆军") :
                    wing ? _tacticLanes[i/2]+(i%2==0 ? " 等待" : " 进攻") : "落点";
                Marker(_tacticPoints[i], label, Accent);
                if (wing && i%2==1 && Project(_tacticPoints[i-1],out var a) && Project(_tacticPoints[i],out var b))
                    Segment(a,b,Jade);
            }
        }
    }
}
