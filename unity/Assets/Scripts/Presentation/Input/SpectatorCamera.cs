using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        // A remote frame replaces every SimUnit/SimBuilding. Keep only identities,
        // and resolve them through the current perspective before moving or drawing.
        private int _watchUnit = -1, _watchSide = -1, _watchView;
        private string _watchBuilding;
        private bool _directing, _cleanScreen, _watchStats;
        private readonly int[] _battleDensity = new int[7 * 5];
        private float _nextCut, _nextScan, _lastCut;
        private Vec2 _lastShot;
        private int _criticalBases;

        private void ResetSpectator()
        {
            _directing = Bootstrap != null && Bootstrap.IsSpectating;
            _watchView = _directing ? Bootstrap.SpectatorPerspective : -1;
            _watchUnit = _watchSide = -1;
            _watchBuilding = null;
            _cleanScreen = _watchStats = false;
            _criticalBases = 0;
            _nextCut = _nextScan = Time.unscaledTime + 3f;
            _lastCut = -20f;
        }

        private void TakeCamera()
        {
            _follow = -1;
            if (!Bootstrap.IsSpectating) return;
            _directing = false;
            _watchUnit = _watchSide = _lastUnit = -1;
            _watchBuilding = null;
        }

        private SimUnit WatchedUnit()
        {
            if (_watchUnit >= 0)
                foreach (var u in State.Units)
                    if (u.Id == _watchUnit && DisplayUnit(u)) return u;
            return null;
        }

        private SimBuilding WatchedBuilding()
        {
            if (_watchBuilding != null)
                foreach (var b in State.Buildings)
                    if (b.Id == _watchBuilding && DisplayBuilding(b)) return b;
            return null;
        }

        private void SpectatorTap(Vector2 at)
        {
            if (_cleanScreen) { _cleanScreen = false; return; }
            if (_watchStats) { _watchStats = false; return; }
            var hit = Nearest(at, false);
            bool twice = hit.Unit != null && _lastUnit == hit.Unit.Id && Time.unscaledTime - _tapTime < .36f;
            TakeCamera();
            if (hit.Unit != null)
            {
                _watchUnit = hit.Unit.Id;
                _tapTime = Time.unscaledTime;
                if (twice)
                {
                    _follow = _watchUnit;
                    Rig.Focus(World(hit.Unit.Pos), Mathf.Min(32, Rig.Distance));
                }
                else _lastUnit = _watchUnit;
            }
            else if (hit.Building != null) _watchBuilding = hit.Building.Id;
        }

        private void WatchPerspectiveChanged()
        {
            bool keepDirector = _directing;
            TakeCamera();
            _directing = keepDirector;
            _watchView = Bootstrap.SpectatorPerspective;
            _mapTick = -1;
            _criticalBases = 0;
            _lastCut = -20f;
            _nextCut = _nextScan = Time.unscaledTime;
            _noticeUntil = 0;
            _buttons.Clear();

            // Changing fog can hide the old shot, even with the director off or paused.
            if (_watchView < 0) return;
            if (FocusVisibleBank(_watchView)) _nextCut += 6f;
            else
            {
                Rig.Focus(new Vector3(84f, 0f, 50f), 138f);
                Notice("此方暂未进入视野");
            }
        }

        private bool FocusVisibleBank(int side)
        {
            foreach (var u in State.Units)
                if (u.Side == side && u.Engaged && DisplayUnit(u))
                { Rig.Focus(World(u.Pos), 40); return true; }
            foreach (var b in State.Buildings)
                if (b.Side == side && b.Kind == "base" && DisplayBuilding(b))
                { Rig.Focus(World(b.Pos), 44); return true; }
            foreach (var u in State.Units)
                if (u.Side == side && DisplayUnit(u))
                { Rig.Focus(World(u.Pos), 40); return true; }
            foreach (var b in State.Buildings)
                if (b.Side == side && DisplayBuilding(b))
                { Rig.Focus(World(b.Pos), 44); return true; }
            return false;
        }

        private void SpectatorButton(string key, bool held)
        {
            switch (key)
            {
                case "menu": Bootstrap.ShowMenu(); return;
                case "watchStats": _watchStats = !_watchStats; return;
                case "watchHide": _cleanScreen = true; _watchStats = false; _buttons.Clear(); return;
                case "watchMap": TakeCamera(); Rig.ToggleOverview(); return;
                case "watchView":
                    if (!Bootstrap.CanSwitchPerspective) return;
                    Bootstrap.SetSpectatorPerspective(_watchView == 1 ? -1 : _watchView + 1);
                    WatchPerspectiveChanged();
                    return;
                case "watchAuto":
                    bool start = !_directing || _watchSide >= 0;
                    TakeCamera();
                    if (start) StartDirector(-1);
                    return;
                case "watchWest":
                case "watchEast":
                    int side = key == "watchWest" ? 0 : 1;
                    TakeCamera();
                    if (held) { StartDirector(side); return; }
                    if (!FocusVisibleBank(side)) Notice("此方暂未进入视野");
                    return;
            }
            if (!key.StartsWith("event/", StringComparison.Ordinal) || !int.TryParse(key.Substring(6), out int id)) return;
            foreach (var ev in State.Events)
                if (ev.Id == id && Host.SpectatorEventVisible(ev, _watchView))
                {
                    TakeCamera();
                    Rig.Focus(World(ev.Pos), 40);
                    return;
                }
        }

        private void StartDirector(int side)
        {
            _watchSide = side;
            _directing = true;
            _lastCut = -20f;
            _nextCut = _nextScan = Time.unscaledTime;
        }

        private void UpdateSpectator()
        {
            if (_watchView != Bootstrap.SpectatorPerspective) WatchPerspectiveChanged();
            if (_watchUnit >= 0)
            {
                var u = WatchedUnit();
                if (u == null)
                {
                    if (_follow >= 0) Notice("跟随目标已离开视野或阵亡");
                    TakeCamera();
                }
                else if (_follow >= 0 && _motion == Motion.Idle && !_multi)
                    Rig.Focus(World(u.Pos));
            }
            if (_watchBuilding != null && WatchedBuilding() == null) _watchBuilding = null;
            if (!_directing || _multi || _motion != Motion.Idle || !Bootstrap.SpectatorPlaying) return;
            float now = Time.unscaledTime;
            if (now < _nextScan) return;
            _nextScan = now + .5f;
            ChooseShot(now);
        }

        // A single bounded pass over visible actors avoids pairwise combat scans.
        private void ChooseShot(float now)
        {
            int best = 0, critical = 0;
            Vec2 shot = default;
            float zoom = 40;
            void Consider(Vec2 p, int priority, float distance)
            {
                if (priority <= best || priority < 100 && (now < _nextCut ||
                    now < _lastCut + 12 && Vec2.Distance(p, _lastShot) < 9)) return;
                best = priority;
                shot = p;
                zoom = distance;
            }
            foreach (var b in State.Buildings)
            {
                if (!DisplayBuilding(b) || _watchSide >= 0 && b.Side != _watchSide) continue;
                if (b.Kind == "base")
                {
                    bool danger = b.Hp < b.MaxHp * .25;
                    int bit = 1 << b.Side;
                    if (danger) critical |= bit;
                    Consider(b.Pos, danger && (_criticalBases & bit) == 0 ? 100 : danger ? 85 : 5, 42);
                }
                else if (!b.Ready) Consider(b.Pos, 15, 34);
            }
            _criticalBases = critical;
            if (now >= _nextCut)
            {
                Array.Clear(_battleDensity, 0, _battleDensity.Length);
                foreach (var u in State.Units)
                {
                    if (u.Side > 1 || _watchSide >= 0 && u.Side != _watchSide || !DisplayUnit(u)) continue;
                    if (!u.Engaged) { Consider(u.Pos, 3, 42); continue; }
                    int cell = Mathf.Clamp((int)u.Pos.X / 12, 0, 6) + 7 * Mathf.Clamp((int)u.Pos.Y / 10, 0, 4);
                    int count = ++_battleDensity[cell];
                    Consider(u.Pos, 50 + Math.Min(25, count), count > 7 ? 50 : 36);
                }
                if (_watchSide < 0)
                    foreach (var p in State.Points)
                        if (Visible(p.Pos) && p.Contested) Consider(p.Pos, 48, 44);
                for (int i = State.Events.Count - 1; i >= 0; i--)
                {
                    var ev = State.Events[i];
                    if (State.Tick - ev.Tick > 100) break;
                    if (_watchSide >= 0 && ev.Side != _watchSide || !Host.SpectatorEventVisible(ev, _watchView)) continue;
                    int weight = ev.Code switch
                    {
                        "lost" => 80, "capture" or "wave" or "trade" => 45,
                        "built" or "trained" or "upgraded" => 30, _ => 0
                    };
                    Consider(ev.Pos, weight, 38);
                }
            }
            if (best == 0) return;
            Rig.Focus(World(shot), zoom);
            _lastShot = shot;
            _lastCut = now;
            _nextCut = now + 6;
        }
    }
}
