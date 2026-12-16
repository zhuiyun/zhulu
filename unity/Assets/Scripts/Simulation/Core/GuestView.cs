using System;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // A transient projection, consumed synchronously before the next step.
        // Never serialize the host's full save file for the remote player.
        public SimState GuestView()
        {
            const int guest=1;
            var s=State;
            var view=new SimState {
                Config=s.Config, Tick=s.Tick, Winner=s.Winner, ResultReason=s.ResultReason,
                EventId=s.EventId, Score=s.Score,
                Players=new[]{new PlayerState{Side=0,Faction=s.Players[0].Faction,Level=s.Players[0].Level},s.Players[guest]}
            };
            Array.Copy(s.ExploredBits,VisionWords,view.ExploredBits,VisionWords,VisionWords);
            foreach(var point in s.Points)
            {
                // Objectives have public locations and ownership. Contest progress
                // and current occupation are private outside the guest's vision.
                view.Points.Add(IsVisible(guest,point.Pos) ? point : new SimPoint {
                    Name=point.Name,Pos=point.Pos,Owner=point.Owner
                });
            }
            foreach(var g in s.Groups) if(g.Side==guest) view.Groups.Add(g);
            foreach(var ev in s.Events) if(ev.Side<0 || ev.Side==guest) view.Events.Add(ev);
            foreach(var c in s.Carts) if(c.Owner==guest || IsVisible(guest,c.Pos)) view.Carts.Add(c);
            foreach(var c in s.Camps) if(IsVisible(guest,c.Pos)) view.Camps.Add(c);
            foreach(var r in s.Resources) if(IsVisible(guest,r.Pos)) view.Resources.Add(r);
            foreach(var u in s.Units)
            {
                if(u.Side==guest) view.Units.Add(u);
                else if(IsVisible(guest,u.Pos)) view.Units.Add(new SimUnit {
                    Id=u.Id, Side=u.Side, Name=u.Name, Kind=u.Kind, Role=u.Role, MarchRole=u.MarchRole,
                    Pos=u.Pos, Facing=u.Facing, Hp=u.Hp, MaxHp=u.MaxHp, Engaged=u.Engaged,
                    LastCombatTick=u.LastCombatTick, CampId=u.CampId
                });
            }
            foreach(var b in s.Buildings)
            {
                if(b.Side==guest) view.Buildings.Add(b);
                else if(IsVisible(guest,b.Pos)) view.Buildings.Add(new SimBuilding {
                    Id=b.Id, Side=b.Side, Kind=b.Kind, Pos=b.Pos, Hp=b.Hp, MaxHp=b.MaxHp,
                    Ready=b.Ready, Progress=b.Progress
                });
            }
            return view;
        }
    }
}
