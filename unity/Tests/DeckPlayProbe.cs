// Drive the production HUD using the same pointer and command dispatch as a player.
using System.Linq;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RtsInputController
    {
        // Run the playable tutorial through the normal HUD. No synthetic alerts,
        // damage injection or direct roster calls once the scenario has loaded.
        private void CheckBridgeDrill(bool full)
        {
            Host.CreateCommandDrill();
            Bootstrap.IsSpectating=Bootstrap.IsNetworked=false;
            Bootstrap.Paused=true;
            PlayerSide=0;
            ResetBattle();
            Draw();
            UpdateDeckFronts();
            Press("g1");
            Draw();
            Check(_selected.Count==18 && _deckHurt==2 && _buttons.Any(q=>q.key=="deck/wound"),"drill shield card");
            Press("g2");
            Draw();
            Check(_selected.Count==16 && _deckBows==16 && _buttons.Any(q=>q.key=="deck/pin"),"drill bow card");
            Press("g1");
            Bootstrap.Paused=false;
            for(int t=0;t<60 && !_frontAlerts.Any(a=>a.Priority>=3);t++)
            {
                Host.Step();
                RefreshSelection();
                UpdateDeckFronts();
            }
            Draw();
            Check(_frontAlerts.Any(a=>a.Priority>=3),"no outpost under attack in drill");
            var source=ScreenPoint(Target("g3").center);
            var dest=ScreenPoint(Target(_frontAlerts[0].Key).center);
            Begin(source,true);
            Release(dest,.22f);
            Check(_panel==Panel.Fronts && _frontArmy.Count==12 && State.PendingOrders.Count==0,"drill preview");
            Press(full?"front/all":"front/half");
            Host.Step();
            Draw();
            Check(_groups[2].Count(_deckAway.Contains)==(full?12:6),"drill dispatch");
            Press("g1");
            if (!full)
            {
                Press("supply/fill");
                Press("supply/source/2");
                Check(_supplyOffer?.UnitIds.Length==2,"drill reserve preview");
                Press("supply/confirm");
                Host.Step();
                Press("g1");
            }
            Press("supply/train");
            Press("supply/kind/guard");
            Draw();
            Check(_supplyOffer?.Count==(full?5:3) && rendered.Contains(full?"物400 金0":"物240 金0"),
                "drill recovery quote");
            Press("close");
            ResetBattle();
        }

        private void CheckCommandDeck(Era era)
        {
            Host.CreateMatch(new MatchConfig { Mode=MatchMode.Base, Era=era, InitialArmy=0, AiMask=0 });
            PlayerSide=0;
            Bootstrap.IsSpectating=Bootstrap.Paused=Bootstrap.IsNetworked=false;
            Bootstrap.TutorialEnabled=false;
            ResetBattle();
            State.Units.Clear();
            groundUnavailable=false;
            groundFollowsPointer=true;
            Time.unscaledTime=500;
            var a=Host.SpawnUnit(0,"guard",new Vec2(20,19));
            var b=Host.SpawnUnit(0,"guard",new Vec2(20,19.7));
            var bow=Host.SpawnUnit(0,"bow",new Vec2(21,19));
            var horse=Host.SpawnUnit(0,"lightHorse",new Vec2(21,21));
            var worker=Host.SpawnUnit(0,"builder",new Vec2(14,22));
            Host.RefreshVision();
            Press("deck/expand");
            Press("deck/auto");
            Check(State.PendingOrders.Count==0,"previewing auto groups must not save");
            Press("deck/saveauto");
            Check(State.PendingOrders.Count==3 && State.PendingOrders.All(x=>!x.Command.UnitIds.Contains(worker.Id)),
                "all three idle cohorts and no workers");
            Host.Step();
            Press("g1");
            Check(_selected.Count==2 && _selected.Contains(a.Id) && _selected.Contains(b.Id),"front card");
            Press("deck/merge");
            Press("g2");
            Press("deck/merge");
            Draw();
            Check(_selected.Count==3 && _selected.Contains(bow.Id) && _buttons.Any(q=>q.key=="tactics/sync"),
                "merged commands");
            Check(!_buttons.Any(q=>q.key=="clear" || q.key=="stop"),"stop/clear leaked to combat dock");
            a.Hp=a.MaxHp*.16;
            Draw();
            Check(_buttons.Count(q=>q.key=="deck/wound")==1 && _buttons.Any(q=>q.key=="tactics/sync"),
                "merged army cannot withdraw without losing sync controls");
            Press("line");
            Line(new Vector2(212,130),new Vector2(212,165));
            Check(_panel==Panel.Tactics && State.PendingOrders.Count==0, "unconfirmed line march");
            Press("tactics/flip");
            Press("close");
            Press("g1");
            Draw();
            var start=ScreenPoint(Target("deck/wound").center);
            var goal=ScreenPoint(new Vector2(235,200));
            Begin(start,true);
            Drag(goal,.15f);
            Release(start,.22f);
            Check(!State.PendingOrders.Any() && _plan==Plan.Direct && _panel==Panel.None,"drag back must not arm or send");
            Draw();
            Begin(start,true);
            Drag(goal,.1f);
            Release(goal,.15f);
            Check(State.PendingOrders.Single().Command.UnitIds.SequenceEqual(new[]{a.Id}) &&
                _selected.SequenceEqual(new[]{b.Id}),"withdraw exactly one wounded unit");
            Host.Step();
            Draw();
            Check(_buttons.Any(q=>q.key=="undo"),"subset retreat has no undo affordance");
            ResetBattle();
            Press("g1");
            Check(_selected.SequenceEqual(new[]{b.Id}) && a.Detached,"recall ignored temporary absence after HUD reset");
            OnButton("deck/teams",false);
            Press("deck/recall/0"); Press("deck/join");
            Host.Step();
            Press("g1");
            Check(_selected.Count==2 && !a.Detached,"explicit return failed");
            Press("g1",true);
            Check(_panel==Panel.Deck && !State.PendingOrders.Any(),"occupied slot overwritten on hold");
            Press("deck/pick");
            Project(a.Pos,out var feet);
            DeckCandidates(feet);
            Check(_deckIds[0]==a.Id && _deckIds.Contains(b.Id),"candidate identity or health ordering");
            Draw();
            Check(GUI.PortraitAreas.Any(r=>Target("deck/id/"+b.Id).Contains(r.center)),"missing candidate portrait");
            Press("deck/id/"+b.Id);
            Check(_selected.SequenceEqual(new[]{b.Id}) && !State.PendingOrders.Any(),"pick issued order");
            Press("g2");
            Draw();
            start=ScreenPoint(Target("orders").center);
            Begin(start,true); Drag(start,.36f);
            Check(_deckWheel,"wheel missed long press");
            Release(start,.4f);
            Check(_panel==Panel.None && State.PendingOrders.Count==0,"wheel return-to-centre issued order");
            Begin(start,true);Drag(start,.36f);var guard=ScreenPoint(WheelRect(1).center);Release(guard,.44f);
            Check(State.PendingOrders.Single().Command.Type==CommandType.Guard,"quick guard");
            Host.Step();
            var foe=Host.SpawnUnit(1,"guard",new Vec2(bow.Pos.X+3,bow.Pos.Y));
            Host.RefreshVision();
            Press("deck/pin");
            Host.SpawnUnit(0,"guard",foe.Pos);
            Draw();
            Project(foe.Pos,out var aim);
            Check(Nearest(aim,false).Unit==foe,"ally stole pin-fire target");
            var enemy=new Pick {Unit=foe};
            DeckTarget(foe.Pos,enemy);
            Check(State.PendingOrders.Single().Command.Type==CommandType.PinFire,"ranged card");
            Host.Step();
            Press("deck/volley");
            DeckTarget(new Vec2(17,21),default);
            Check(!State.PendingOrders.Any(),"retreat preview issued a command");
            Press("deck/shoot");
            Check(State.PendingOrders.Single().Command.Type==CommandType.VolleyRetreat,"volley preview confirm");
            Host.Step();
            Press("g3");
            Press("path");
            for(int i=0;i<12;i++) Pin(new Vec2(18+i,20));
            Check(!State.PendingOrders.Any() && _pins.Count==12,"route editor auto-dispatched");
            DeckTarget(foe.Pos,enemy);
            Check(_pathTarget!=null && !State.PendingOrders.Any(),"flanking target lost");
            Press("back");
            Check(_pathTarget==null && _pins.Count==12,"undo should remove only final focus");
            DeckTarget(foe.Pos,enemy);
            Press("done");
            Check(State.PendingOrders.Single().Command.Type==CommandType.Focus &&
                State.PendingOrders.Single().Command.Points.Length==12,"flank then attack");
            groundFollowsPointer=false;
            ResetBattle();
        }
    }
}
