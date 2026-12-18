using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        // Use the player's own HP observations only. Network snapshots replace unit
        // objects, and a defender's attacker may still be outside player vision.
        private sealed class FrontAlert
        {
            public Vec2 Point;
            public int Priority;
            public long Tick;
            public string Key, Name;
        }

        private readonly List<FrontAlert> _frontAlerts = new List<FrontAlert>(3);
        private Dictionary<int, (double Hp, Vec2 Pos, bool Worker)> _frontTroops = new();
        private Dictionary<int, (double Hp, Vec2 Pos, bool Worker)> _frontNext = new();
        private Dictionary<string, double> _frontSites = new(), _frontSitesNext = new();
        private long _frontTick = -1;
        private int _frontSequence;
        private const int FrontLifetime = 100; // Ten simulation seconds; pauses freeze the feed.

        private sealed class FrontView
        {
            public RtsCameraController.View Camera;
            public int Follow;
            public int[] Ids;
            public HashSet<int> SelectedAway;
        }

        private readonly FrontView[] _frontMarks = new FrontView[3];
        private int _nextMark;
        private bool _frontReplacing;
        private FrontView _frontOrigin, _frontPeek;
        private FrontAlert _frontTarget;
        private int _frontSlot;
        private Vec2 _frontPoint;
        private readonly List<int> _frontArmy = new List<int>();
        private readonly List<Vec2> _frontRoute = new List<Vec2>();
        private readonly Dictionary<UnitRole, Vec2> _frontReachable = new();
        private readonly HashSet<int> _frontBusy = new HashSet<int>();

        private void ResetDeckFronts()
        {
            _frontTick = -1;
            _frontSequence = _nextMark = 0;
            _frontReplacing = false;
            _frontTroops.Clear();
            _frontNext.Clear();
            _frontSites.Clear();
            _frontSitesNext.Clear();
            _frontAlerts.Clear();
            _frontOrigin = _frontPeek = null;
            Array.Clear(_frontMarks, 0, _frontMarks.Length);
            _frontTarget = null;
            _frontArmy.Clear();
            _frontReachable.Clear();
            _frontBusy.Clear();
        }

        private void ReportFront(Vec2 pos, int priority, string title)
        {
            foreach (var active in _frontAlerts)
            {
                if (State.Tick - active.Tick >= FrontLifetime || Vec2.Distance(active.Point, pos) > 6) continue;
                active.Tick = State.Tick;
                // The drop target a player can already see must not move beneath
                // the finger. Never redirect a preview to a different location.
                if (priority > active.Priority && _motion != Motion.Hud && (_panel != Panel.Fronts || active != _frontTarget))
                {
                    active.Priority = priority;
                    active.Name = title;
                    active.Point = pos;
                }
                return;
            }
            var alert = new FrontAlert { Tick = State.Tick, Point = pos, Name = title,
                Priority = priority, Key = "front/warning/" + (++_frontSequence) };
            int at = 0;
            while (at < _frontAlerts.Count && _frontAlerts[at].Priority >= priority) at++;
            if (_motion == Motion.Hud && at == 0 && _frontAlerts.Count != 0) at = 1;
            if (at >= 3) return;
            if (_frontAlerts.Count == 3) _frontAlerts.RemoveAt(2);
            _frontAlerts.Insert(at, alert);
        }

        private void UpdateDeckFronts()
        {
            if (Bootstrap.IsSpectating || State.Tick == _frontTick) return;
            if (State.Tick < _frontTick) ResetDeckFronts();
            for (int i = _frontAlerts.Count - 1; i >= 0; i--)
                if (_motion != Motion.Hud && State.Tick - _frontAlerts[i].Tick >= FrontLifetime) _frontAlerts.RemoveAt(i);
            _frontSitesNext.Clear();
            foreach (var b in State.Buildings)
            {
                if (b.Side != PlayerSide || b.Hp <= 0 || string.IsNullOrEmpty(b.Id)) continue;
                if (_frontSites.TryGetValue(b.Id, out double prior) && prior > b.Hp)
                    ReportFront(b.Pos, b.Kind == "base" ? 4 : 3, SiteName(b.Kind) + "遇袭");
                _frontSitesNext[b.Id] = b.Hp;
            }
            (_frontSitesNext, _frontSites) = (_frontSites, _frontSitesNext);
            for (int i = State.Events.Count - 1; i >= 0; i--)
            {
                var ev = State.Events[i];
                if (ev.Tick <= _frontTick || State.Tick - ev.Tick >= FrontLifetime) break;
                if (ev.Side == PlayerSide && ev.Code == "lost")
                    ReportFront(ev.Pos, 3, "建筑失守");
            }
            _frontNext.Clear();
            foreach (var u in State.Units)
            {
                if (!Friendly(u)) continue;
                bool worker = Worker(u);
                if (_frontTroops.TryGetValue(u.Id, out var old) && u.Hp < old.Hp)
                    ReportFront(u.Pos, worker ? 2 : 1, worker ? "农民遇袭" : "部队遇袭");
                _frontNext[u.Id] = (u.Hp, u.Pos, worker);
            }
            // A lethal hit can remove the victim before the next frame.
            foreach (var old in _frontTroops)
                if (!_frontNext.ContainsKey(old.Key))
                    ReportFront(old.Value.Pos, old.Value.Worker ? 2 : 1, old.Value.Worker ? "农民阵亡" : "部队折损");
            (_frontNext, _frontTroops) = (_frontTroops, _frontNext);
            _frontTick = State.Tick;
        }

        private FrontView CaptureFront(bool saveSelection) => new FrontView {
            Camera = Rig.CaptureView(), Follow = _follow,
            Ids = saveSelection ? _selected.ToArray() : null,
            SelectedAway = saveSelection && _deckAway.Count > 0 ? new HashSet<int>(_deckAway) : null
        };

        private void RestoreFront(FrontView view)
        {
            Rig.RestoreView(view.Camera);
            if (view.Ids == null) return;
            _selected.Clear();
            // Restore manually selected detachments, but do not grab troops
            // that were just dispatched during this visit.
            foreach (int id in view.Ids)
                if (Find(id) != null && (!_deckAway.Contains(id) || view.SelectedAway?.Contains(id) == true))
                    _selected.Add(id);
            _follow = Find(view.Follow) != null && _selected.Contains(view.Follow) ? view.Follow : -1;
            _lastGroup = _lastUnit = -1;
            _portraitPage = 0;
        }

        private void CancelFrontPeek()
        {
            if (_frontPeek == null) return;
            if (Bootstrap != null && Rig != null && Bootstrap.Host == _oldHost && !Bootstrap.IsSpectating)
                RestoreFront(_frontPeek);
            _frontPeek = null;
            if (_notice == "仅查看 · 松手返回") _noticeUntil = 0;
        }

        private bool FrontBack()
        {
            if (_frontOrigin == null || _panel != Panel.None || _plan != Plan.Direct) return false;
            RestoreFront(_frontOrigin);
            _frontOrigin = null;
            Notice("已返回原视角");
            return true;
        }

        private FrontAlert FindAlert(string key)
        {
            foreach (var a in _frontAlerts)
                if (a.Key == key && State.Tick - a.Tick < FrontLifetime) return a;
            return null;
        }

        private void VisitFront(string key, bool peek)
        {
            if (_plan != Plan.Direct) { Notice("请先完成当前操作"); return; }
            FrontView mark = null;
            Vec2 pos = default;
            if (key == "home")
            {
                var home = State.Buildings.Find(b => b.Side == PlayerSide && b.Kind == "base" && b.Hp > 0);
                if (home == null) { Notice("主城已失守"); return; }
                pos = home.Pos;
            }
            else if (key.StartsWith("front/mark/", StringComparison.Ordinal))
            {
                if (!int.TryParse(key.Substring(11), out int index) || index < 0 || index >= 3 ||
                    (mark = _frontMarks[index]) == null) return;
            }
            else
            {
                var a = FindAlert(key);
                if (a == null) { Notice("警报已过期"); return; }
                pos = a.Point;
            }
            if (peek)
            {
                _frontPeek = CaptureFront(true);
                _follow = -1;
                Notice("仅查看 · 松手返回");
            }
            else
            {
                _frontOrigin ??= CaptureFront(true);
                EndPlan();
                _selected.Clear(); // No remote tap can redirect the original army.
                if (key == "home" && !State.Config.Front) { Home(); return; }
            }
            if (mark != null) RestoreFront(mark);
            else Rig.Focus(World(pos), key == "home" ? 46f : 38f);
        }

        private static bool IsFrontView(string key) => key == "home" || (key != null &&
            (key.StartsWith("front/warning/", StringComparison.Ordinal) ||
             key.StartsWith("front/mark/", StringComparison.Ordinal)));

        private void HoldFront(string key, float held)
        {
            if (held < .30f || _frontPeek != null || !IsFrontView(key) || _plan != Plan.Direct ||
                Bootstrap.IsSpectating || HudHit(_at) != key || Vector2.Distance(_start, _at) > 10f) return;
            VisitFront(key, true);
        }

        private void DrawDeckFronts()
        {
            if (Bootstrap.IsSpectating || _plan != Plan.Direct) return;
            // Keep the minimap column free of portraits and all order panels,
            // also in the mirrored 690 x 390 safe area.
            float left = Mini.x, y = Mini.y - 56;
            if (_panel == Panel.Fronts && !_frontReplacing)
            {
                Dot(_frontPoint, ChibiTheme.Porcelain, 5);
                Dot(_frontPoint, Danger, 3);
            }
            if (_frontAlerts.Count > 0 && _panel == Panel.None)
            {
                var a = _frontAlerts[0];
                bool cycle = _frontAlerts.Count > 1;
                bool drag = _motion == Motion.Hud && _pressed != null && _pressed.Length == 2 && _pressed[0] == 'g';
                var region = (a.Point.X < 28 ? "西" : a.Point.X > 56 ? "东" : "中") +
                    (a.Point.Y < 17 ? "北" : a.Point.Y > 33 ? "南" : "路");
                Button(new Rect(left, y, cycle ? 96 : 148, 48), a.Key, a.Name,
                    hint: drag ? "松手选人数" : region + " · 按住看", warm: true);
                if (_selected.Count != 0 || ShowDeck)
                {
                    Dot(a.Point, ChibiTheme.Porcelain, 5);
                    Dot(a.Point, Danger, 3);
                }
                if (cycle) Button(new Rect(left + 100, y, 48, 48), "front/next", "切换", hint: _frontAlerts.Count + " 处");
                y -= 52;
            }
            if (_frontOrigin != null)
            {
                Button(new Rect(left, y, 148, 48), "front/back", "回原处", true, "恢复视角和选兵");
                y -= 52;
            }
            if (_panel != Panel.None) return;
            for (int i = 0; i < _frontMarks.Length; i++)
                if (_frontMarks[i] != null)
                    Button(new Rect(left + 50 * i, y, 48, 48), "front/mark/" + i, "地" + (i + 1));
        }

        private bool FrontButton(string key, bool held)
        {
            if (key == null || Bootstrap.IsSpectating) return false;
            if (IsFrontView(key))
            {
                if (_frontPeek == null && !held) VisitFront(key, false);
                CancelFrontPeek();
                return true;
            }
            switch (key)
            {
                case "front/back":
                    if (_frontOrigin != null) { EndPlan(); FrontBack(); }
                    break;
                case "front/next":
                    if (_frontAlerts.Count > 1)
                    {
                        var previous = _frontAlerts[0];
                        _frontAlerts.RemoveAt(0);
                        _frontAlerts.Add(previous);
                    }
                    break;
                case "front/save":
                    if (_nextMark == _frontMarks.Length)
                    {
                        _frontReplacing = true;
                        Open(Panel.Fronts);
                        break;
                    }
                    SaveFrontMark(_nextMark++);
                    break;
                case "front/set0": case "front/set1": case "front/set2":
                    if (_frontReplacing && _panel == Panel.Fronts) SaveFrontMark(key[key.Length-1] - '0');
                    break;
                case "front/split":
                    if (_selected.Count == 0) { Notice("请先选择陆军"); break; }
                    SetPlan(Plan.Fronts);
                    break;
                case "front/aid":
                    if (_frontAlerts.Count == 0) { Notice("当前没有警报"); break; }
                    PreviewFront(-1, _frontAlerts[0].Point, _frontAlerts[0]);
                    break;
                case "front/half": SendFront(true); break;
                case "front/all": SendFront(false); break;
                default: return false;
            }
            return true;
        }

        private void SaveFrontMark(int index)
        {
            _frontMarks[index] = CaptureFront(false);
            _frontReplacing = false;
            EndPlan();
            Notice("已收藏地点 " + (index + 1) + " · 按住速看");
        }

        private bool FrontDrop(int slot, string hit)
        {
            if (hit == null || !hit.StartsWith("front/warning/", StringComparison.Ordinal)) return false;
            if (slot < 0 || slot >= _groups.Length || Bootstrap.IsSpectating || _panel != Panel.None ||
                _plan != Plan.Direct) return true;
            var alert = FindAlert(hit);
            if (alert == null) Notice("警报已过期，未派兵");
            else PreviewFront(slot, alert.Point, alert);
            return true;
        }

        private bool FrontPoint(Vec2 point)
        {
            if (_plan != Plan.Fronts) return false;
            PreviewFront(-1, point, null);
            return true;
        }

        private bool UsableFrontUnit(SimUnit u)
        {
            if (u == null || _deckAway.Contains(u.Id) || u.Role == UnitRole.Boat ||
                Worker(u) || Injured(u) || !string.IsNullOrEmpty(u.Work)) return false;
            // A straight path to a reachable neighbour proves connectivity.
            // Avoid a separate long-distance A* search for every soldier.
            if (_frontReachable.TryGetValue(u.Role, out var near) &&
                Host.Map.WalkSegment(u.Pos, near, u.Role, State.Tick)) return true;
            if (!Host.Map.PlanRoute(_frontRoute, u.Pos, _frontPoint, u.Role, State.Tick)) return false;
            _frontReachable[u.Role] = u.Pos;
            return true;
        }

        private static bool BusyAtFront(SimUnit u) =>
            u.Engaged || u.Order != CommandType.Stop && u.Order != CommandType.Guard;

        private void PreviewFront(int slot, Vec2 point, FrontAlert alert)
        {
            if (!FordMapSim.IsValid(point)) { Notice("请选择地图内的地点"); return; }
            if (alert == null && !Host.Map.CanWalk(point.X, point.Y, UnitRole.Guard, State.Tick))
            { Notice("请在可通行的陆地分兵"); return; }
            _frontReplacing = false;
            _frontPoint = point;
            _frontTarget = alert;
            _frontSlot = slot;
            var source = slot >= 0 ? _groups[slot] : _selected;
            _frontArmy.Clear();
            _frontReachable.Clear();
            _frontBusy.Clear();
            foreach (int id in source)
            {
                var u = Find(id);
                if (!UsableFrontUnit(u)) continue;
                _frontArmy.Add(id);
                if (BusyAtFront(u)) _frontBusy.Add(id);
            }
            if (_frontArmy.Count == 0) { Notice("没有可派的陆军 · 跳过伤兵和外派"); return; }
            _frontArmy.Sort((a, b) =>
            {
                int cmp = _frontBusy.Contains(a).CompareTo(_frontBusy.Contains(b));
                if (cmp != 0) return cmp;
                var u = Find(a);
                var v = Find(b);
                cmp = (v.Role == UnitRole.Cavalry).CompareTo(u.Role == UnitRole.Cavalry);
                if (cmp != 0) return cmp;
                cmp = Vec2.Distance(u.Pos, point).CompareTo(Vec2.Distance(v.Pos, point));
                return cmp == 0 ? a.CompareTo(b) : cmp;
            });
            Open(Panel.Fronts);
        }

        private int HalfFront => (_frontArmy.Count + 1) / 2;
        private string FrontOptions()
        {
            if (_frontReplacing)
            {
                for (int i = 0; i < 3; i++)
                {
                    var p = _frontMarks[i].Camera.Pivot;
                    Item("front/set" + i, "替换地点 " + (i + 1), $"原位置 {(int)(p.x/2)}，{(int)(p.z/2)}");
                }
                return "地点已满 · 选择替换位置";
            }
            int count = _frontArmy.Count;
            bool expired = _frontTarget != null && FindAlert(_frontTarget.Key) == null;
            string Hint(int n)
            {
                int busy = 0, mounted = 0;
                for (int i = 0; i < n; i++)
                {
                    if (_frontBusy.Contains(_frontArmy[i])) busy++;
                    if (Find(_frontArmy[i])?.Role == UnitRole.Cavalry) mounted++;
                }
                if (expired) return "警报已过期";
                return $"含骑 {mounted} · 留 {count - n}" + (busy > 0 ? $" · 改令 {busy}" : "");
            }
            if (count > 1) Item("front/half", $"派半队 {HalfFront} 人", Hint(HalfFront), expired);
            Item("front/all", $"派全部 {count} 人", Hint(count), expired);
            Item("close", "不派兵", "保留原令");
            string from = _frontSlot < 0 ? "选区" : (_frontSlot + 1) + " 队";
            return $"{from} · {_frontTarget?.Name ?? "分兵驻守"} · 可调 {count} 人";
        }

        private void SendFront(bool half)
        {
            if (_panel != Panel.Fronts || _frontReplacing || _frontArmy.Count == 0 || Bootstrap.IsSpectating) return;
            if (_frontTarget != null && FindAlert(_frontTarget.Key) == null)
            { EndPlan(); Notice("警报已过期，未派兵"); return; }
            var source = _frontSlot < 0 ? _selected : _groups[_frontSlot];
            int n = half ? HalfFront : _frontArmy.Count;
            int[] ids = _frontArmy.GetRange(0, n).ToArray();
            _frontReachable.Clear();
            foreach (int id in ids)
            {
                var u = Find(id);
                if (!source.Contains(id) || !UsableFrontUnit(u) || BusyAtFront(u) && !_frontBusy.Contains(id))
                {
                    EndPlan();
                    Notice("兵力或任务有变化，请重新选择");
                    return;
                }
            }
            if (!Send(new SimCommand { Type = CommandType.Guard, UnitIds = ids, Points = new[] { _frontPoint },
                Detach = true,
                Formation = _formation }, $"派出 {n} 人 · 到达后驻守")) return;
            foreach (int id in ids)
            {
                _selected.Remove(id);
                if (_teamById.ContainsKey(id)) _deckAway.Add(id);
            }
            EndPlan();
        }
    }
}
