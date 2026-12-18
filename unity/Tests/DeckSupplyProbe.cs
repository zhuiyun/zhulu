// Called from hud.ps1, using the same selection, menu, queue and host as the game.
using System.Linq;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        private void CheckDeckSupply(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode = MatchMode.Base, Era = era, AiMask = 0, InitialArmy = 12 });
            Bootstrap.IsSpectating = Bootstrap.Paused = false;
            PlayerSide = 0;
            ResetBattle();
            var front = Enumerable.Range(0, 5).Select(i => Host.SpawnUnit(0, "guard", new Vec2(14, 8 + 2*i))).ToArray();
            var reserve = Host.SpawnUnit(0, "guard", new Vec2(7, 9));
            Check(Host.Submit(0, new SimCommand { Type = CommandType.Group, Slot = 0,
                UnitIds = front.Select(u => u.Id).ToArray() }) == "", "front roster");
            Check(Host.Submit(0, new SimCommand { Type = CommandType.Group, Slot = 2,
                UnitIds = new[] { reserve.Id } }) == "", "reserve roster");
            Host.Step();
            front[0].Hp = front[1].Hp = front[2].Hp = 0;
            Host.Step();
            RefreshSelection();
            Choose(front[4], false, false);
            OnButton("supply/fill", false);
            Press("supply/source/2");
            Check(_supplyOffer?.UnitIds.Length == 1 && !State.PendingOrders.Any(), "transfer needs confirmation");
            Press("supply/confirm");
            Host.Step();
            RefreshSelection();
            Check(_selected.SequenceEqual(new[] { front[4].Id }) && _groups[0].Contains(reserve.Id) &&
                !_groups[2].Contains(reserve.Id), "supply changed selection or doubled membership");
            Local.Food = 1000;
            OnButton("supply/train", false);
            Press("supply/kind/guard");
            Draw();
            Check(_supplyOffer?.Count == 2 && rendered.Contains("物160 金0") &&
                Local.Food == 1000 && !State.PendingOrders.Any(), "wrong two-man quote");
            Press("supply/single");
            Press("supply/confirm");
            OnButton("supply/confirm", false);
            Check(State.PendingOrders.Count == 1 && State.PendingOrders[0].Command.Count == 1, "double tap on training");
            Host.Step();
            var camp = State.Buildings.First(b => b.Side == 0 && b.Kind == "camp");
            camp.Queue[0].WorkSeconds = .01;
            Host.Step();
            RefreshSelection();
            OnButton("supply/receive", false);
            Press("supply/confirm");
            Check(State.PendingOrders.Single().Command.Type == CommandType.Receive, "rendezvous order");
            Host.Step();
            var row = Host.PreviewReinforcements(0, 0).Single();
            Check(row.Active == 4 && row.Waiting == 0 && row.Needed == 1 && _selected.Single() == front[4].Id,
                "recruits were not received or changed the selected unit");
            foreach (var member in State.Units)
                if (State.Groups[0].Ids.Contains(member.Id)) member.Hp = 0;
            Host.Step();
            RefreshSelection();
            OnButton("supply/train/0", false);
            Press("supply/kind/guard");
            Check(_supplyOffer?.Count == 5 && _selected.Count == 0, "empty group cannot rebuild");
            ResetBattle();
            Check(_supplyOffer == null && _supplySlot == -1, "supply confirmation leaked across match reset");
        }
    }
}
