// Compiled with the production controller by hud.ps1.
using System.Linq;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private void CheckDeckFronts(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode = MatchMode.Points, Era = era, AiMask = 0, InitialArmy = 4 });
            Bootstrap.IsSpectating = false;
            PlayerSide = 0;
            Bootstrap.Paused = false;
            Time.unscaledTime = 200;
            ResetBattle();

            var bridge = Host.SpawnUnit(0, "guard", new Vec2(15, 12));
            var reserve = Enumerable.Range(0, 12).Select(i => Host.SpawnUnit(0,
                i < 10 ? "lightHorse" : "guard", new Vec2(8 + i % 5, 17 + i / 5))).ToArray();
            Check(string.IsNullOrEmpty(Host.Submit(0, new SimCommand {
                Type = CommandType.Group, Slot = 2, UnitIds = reserve.Select(a => a.Id).ToArray()
            })), "unable to form reserve");
            Host.Step();
            RefreshSelection();
            Choose(bridge, false, false);
            Rig.Yaw = 127;
            Rig.Focus(new Vector3(56, 0, 54), 28);
            UpdateDeckFronts();
            var home = State.Buildings.First(b => b.Kind == "base" && b.Side == 0);
            var enemy = State.Buildings.First(b => b.Kind == "base" && b.Side == 1);
            enemy.Hp -= 20;
            Host.Emit(1, "lost", "private", enemy.Pos);
            State.Tick++;
            UpdateDeckFronts();
            Check(_frontAlerts.Count == 0, "enemy health leaked into local alerts");

            home.Hp -= 10;
            State.Tick++;
            UpdateDeckFronts();
            Check(_frontAlerts.Count == 1 && _frontAlerts[0].Point.Equals(home.Pos), "home damage not detected");
            string alarm = _frontAlerts[0].Key;
            Draw();
            var screenAlert = ScreenPoint(Target(alarm).center);
            Begin(screenAlert, true);
            Drag(screenAlert, .4f);
            Check(_frontPeek != null && Rig.Pivot.x == 2 * home.Pos.X, "held alarm did not focus");
            CancelPointer();
            Check(_frontPeek == null && Rig.Pivot.x == 56 && Rig.Pivot.z == 54 &&
                Rig.Yaw == 127 && Rig.Distance == 28 && _selected.SequenceEqual(new[] { bridge.Id }),
                "interrupted peek lost return camera or selection");
            Rig.ToggleOverview();
            var screenHome = ScreenPoint(Target("home").center);
            Begin(screenHome, true);
            Drag(screenHome, .34f);
            Check(_frontPeek != null && Rig.Pivot.x == 2 * home.Pos.X && !Rig.CaptureView().Overview, "held home did not focus");
            Release(screenHome, .34f);
            Check(_frontPeek == null && _frontOrigin == null && Rig.Pivot.x == 56 && Rig.Distance == 28 &&
                _selected.SequenceEqual(new[] { bridge.Id }) && Rig.CaptureView().Overview,
                "peek release fell through to a normal tap or cleared overview history");
            Rig.ToggleOverview();

            for (int i = 0; i < 3; i++) FrontButton("front/save", false);
            Rig.Yaw = 30;
            Rig.Focus(new Vector3(46, 0, 44), 50);
            FrontButton("front/save", false);
            Check(_panel == Panel.Fronts && _frontMarks[0].Camera.Pivot.x == 56, "fourth mark silently replaced first");
            Press("front/set1");
            Check(_frontMarks[1].Camera.Pivot.x == 46 && _frontMarks[2].Camera.Pivot.x == 56, "wrong mark replaced");
            Press("front/mark/0");
            Check(Rig.Pivot.x == 56 && Rig.Yaw == 127 && Rig.Distance == 28 && _selected.Count == 0,
                "bookmark lost orientation or left remote selection active");
            Press(alarm);
            Press("front/back");
            Check(Rig.Pivot.x == 46 && Rig.Pivot.z == 44 && Rig.Yaw == 30 && Rig.Distance == 50 &&
                _selected.SequenceEqual(new[] { bridge.Id }), "chained visits lost original return point");
            Check(State.PendingOrders.Count == 0, "viewing issued an order");

            Draw();
            var source = ScreenPoint(Target("g3").center);
            var dest = ScreenPoint(Target(alarm).center);
            Begin(source, true);
            Drag(dest, .25f);
            CancelPointer();
            Check(_panel == Panel.None && State.PendingOrders.Count == 0, "interrupted drop sent army");
            Begin(source, true);
            Release(dest, .25f);
            Check(_panel == Panel.Fronts && State.PendingOrders.Count == 0, "drop did not stop for confirmation");
            Press("front/half");
            var order = State.PendingOrders.Single().Command;
            Check(order.UnitIds.Length == 6 && order.UnitIds.All(id => Find(id).Role == UnitRole.Cavalry) &&
                order.Type == CommandType.Guard && order.Points.Single().Equals(home.Pos) &&
                _selected.SequenceEqual(new[] { bridge.Id }), "half dispatch changed bridge selection or moved reserves");
            Host.Step();
            RefreshSelection();
            UpdateDeckFronts();
            Check(order.UnitIds.All(id => _deckAway.Contains(id)), "dispatched troops not marked aside");
            Choose(Find(order.UnitIds[0]), false, false);
            Press(alarm);
            Back();
            Check(_selected.SequenceEqual(new[] { order.UnitIds[0] }), "lost manually selected detachment on back");
            Choose(bridge, false, false);
            FrontDrop(2, alarm);
            Check(_frontArmy.Count == 6 && !_frontArmy.Intersect(order.UnitIds).Any(), "sent contingent offered twice");
            State.Tick += FrontLifetime;
            UpdateDeckFronts();
            FrontButton("front/all", false);
            Check(State.PendingOrders.Count == 0 && _panel == Panel.None, "expired warning redirected reserve");

            home.Hp -= 5;
            State.Tick++;
            UpdateDeckFronts();
            Draw();
            string stale = _frontAlerts[0].Key;
            Begin(ScreenPoint(Target("g3").center), true);
            State.Tick += FrontLifetime;
            bridge.Hp -= 2;
            UpdateDeckFronts();
            Draw();
            Release(ScreenPoint(Target(stale).center), .2f);
            Check(_panel == Panel.None && State.PendingOrders.Count == 0, "warning changed under dragged card");
            State.Tick++;
            UpdateDeckFronts();
            Check(_frontAlerts.Count == 1 && _frontAlerts[0].Key != stale, "new warning dropped during drag");

            FrontButton("front/split", false);
            Check(FrontPoint(home.Pos) && _panel == Panel.Fronts && _frontArmy.Count == 1, "manual split missing");
            bridge.Hp = 1;
            FrontButton("front/all", false);
            Check(State.PendingOrders.Count == 0, "wounded after preview still dispatched");
            bridge.Hp = bridge.MaxHp;
            FrontButton("front/split", false);
            FrontPoint(home.Pos);
            Press("front/all");
            Check(State.PendingOrders.Single().Command.UnitIds.SequenceEqual(new[] { bridge.Id }) &&
                _selected.Count == 0 && !_deckAway.Contains(bridge.Id), "unrostered split incorrectly joined a roster");
            Host.Step();
            RefreshSelection();
            Check(!bridge.Detached && !_deckAway.Contains(bridge.Id), "unrostered split became permanently detached");
            ResetBattle();
            Check(_frontAlerts.Count == 0 && _frontOrigin == null && _frontMarks[0] == null,
                "front controls carried into a new match");
        }
    }
}
