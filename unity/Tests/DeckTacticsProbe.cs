using System.Linq;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        void CheckDeckTactics(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Map=MapKind.River, Era=era, InitialArmy=0, AiMask=0 });
            Bootstrap.IsSpectating=Bootstrap.Paused=Bootstrap.IsNetworked=false;
            PlayerSide=0;
            ResetBattle();
            State.Units.Clear();
            var shield=Host.SpawnUnit(0,"guard",new Vec2(6,3));
            var bow=Host.SpawnUnit(0,"bow",new Vec2(6,7));
            var ram=Host.SpawnUnit(0,"ram",new Vec2(4,3));
            var boat=Host.SpawnUnit(0,"gunboat",new Vec2(27,6));
            void Group(int slot,SimUnit u) =>
                Check(Host.Submit(0,new SimCommand { Type=CommandType.Group, Slot=slot, UnitIds=new[]{u.Id} })=="","group");
            Group(0,shield);
            Group(1,bow);
            Host.Step();
            _selected.AddRange(new[]{shield.Id,bow.Id});
            Press("tactics/shift");
            TacticsPoint(new Vec2(11,5));
            Check(_panel==Panel.Tactics && _tacticSlots.Length==2 && !State.PendingOrders.Any(),"preview shift");
            DrawTactics();
            Press("tactics/redraw");
            Check(_plan==Plan.Tactics && !State.PendingOrders.Any(),"redrawing shift mutated orders");
            TacticsPoint(new Vec2(10,5));
            Press("tactics/confirm");
            Check(State.PendingOrders.Single().Command.Kind=="shift","shift commit");
            Host.Submit(0,new SimCommand {Type=CommandType.Undo});

            Press("tactics/sync");
            TacticsPoint(new Vec2(6,3)); TacticsPoint(new Vec2(15,3));
            TacticsPoint(new Vec2(6,7)); TacticsPoint(new Vec2(15,7));
            DrawTactics();
            Check(!State.PendingOrders.Any() && _panel==Panel.Tactics,"rally preview");
            Press("tactics/confirm");
            Host.Step();
            Press("tactics/sync");
            Check(_tacticMode=="progress" && _waveReady==3,"existing wings not detected");
            Press("tactics/strike");
            Press("tactics/confirm");
            Check(State.PendingOrders.Single().Command.Kind=="strike","ready wing launch");
            Host.Submit(0,new SimCommand {Type=CommandType.Undo});

            _selected.Clear(); _selected.Add(ram.Id);
            Press("tactics/clear");
            TacticsPoint(new Vec2(12,3));
            Check(!State.PendingOrders.Any() && _plan==Plan.Tactics,"displaced locked guard");
            TacticsPoint(new Vec2(4,8));
            DrawTactics();
            Press("tactics/confirm");
            Check(State.PendingOrders.Single().Command.Kind=="clear","clear passage");
            Host.Submit(0,new SimCommand {Type=CommandType.Undo});

            _selected.Clear(); _selected.Add(boat.Id); _selected.Add(bow.Id);
            Press("tactics/water");
            TacticsPoint(new Vec2(10,3));
            Check(_tacticPoints.Count==0 && !State.PendingOrders.Any(),"accepted dry landing");
            TacticsPoint(boat.Pos);
            TacticsPoint(new Vec2(14,8));
            DrawTactics();
            Press("tactics/sea");
            Check(State.PendingOrders.Single().Command.Kind=="water" &&
                State.PendingOrders.Single().Command.Slot==0,"ship first");
            ResetBattle();
        }
    }
}
