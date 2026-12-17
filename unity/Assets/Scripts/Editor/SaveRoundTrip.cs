using System;
using UnityEditor;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Editor
{
    // The portable tests cannot exercise Unity's serializer. Check it again
    // in the actual editor before a player is published by the build job.
    internal static class SaveRoundTrip
    {
        [MenuItem("逐鹿 (Zhulu)/3. 检查战局存档与访客快照")]
        internal static void Check()
        {
            var world=RealmState.Create(731,36,0,Era.Industry,8);
            int from=world.Local.Capital;
            var target=world.Cells.Find(c=>c.Name=="南田");
            if(world.TakeOver(from,target.Id,8,out var config)!="") throw new InvalidOperationException("全境开局异常");
            var host=new FordGameHost();
            host.CreateMatch(config);
            int id=host.State.Units[0].Id;
            var group=new SimCommand{Type=CommandType.Group,Slot=1,UnitIds=new[]{id}};
            if(host.Submit(0,group)!="") throw new InvalidOperationException("编队命令异常");
            var restored=new FordGameHost();
            var state=JsonUtility.FromJson<SimState>(JsonUtility.ToJson(host.State));
            restored.Restore(state);
            if(state.PendingOrders.Count!=1 || state.Config.FrontAttack!=8 ||
                !restored.IsExplored(0,state.Units[0].Pos)) throw new InvalidOperationException("待执行命令或视野丢失");
            restored.Step();
            if(!state.Groups.Exists(g=>g.Side==0 && g.Slot==1 && g.Ids[0]==id))
                throw new InvalidOperationException("读档后编队丢失");
            var copy=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(world));
            copy.ResolveFront(state,true);
            if(copy.InBattle || copy.Cells[from].Garrison!=24) throw new InvalidOperationException("前线撤军数量不符");
            var guest=JsonUtility.FromJson<SimState>(JsonUtility.ToJson(restored.GuestView()));
            if(guest.Groups.Count!=0 || guest.Units.Exists(u=>u.Side==0 && !restored.IsVisible(1,u.Pos)))
                throw new InvalidOperationException("访客视角异常");
            host.CreateMatch(new MatchConfig {Mode=MatchMode.Lords,Seed=7041,AiMask=0});
            host.State.Players[0].Food=500;
            var hall=host.State.Buildings.Find(b=>b.Kind=="base" && b.Side==0);
            var recruit=new SimCommand{Type=CommandType.Train,BuildingId=hall.Id,Kind="builder",Count=4};
            if(host.Submit(0,recruit)!="") throw new InvalidOperationException("农民批量招募异常");
            restored.Restore(JsonUtility.FromJson<SimState>(JsonUtility.ToJson(host.State)));
            restored.Step();
            host.Restore(JsonUtility.FromJson<SimState>(JsonUtility.ToJson(restored.State)));
            var saved=host.State.Buildings.Find(b=>b.Id==hall.Id);
            if(saved.Queue.Count!=4 || saved.Queue[0].Id==saved.Queue[3].Id ||
                saved.Pos.X!=host.Home(0).X || saved.Pos.Y!=host.Home(0).Y)
                throw new InvalidOperationException("出生点或招募队列读档异常");
            host.CreateMatch(new MatchConfig {Mode=MatchMode.Siege, Map=MapKind.Qishan,
                Seed=119, Defender=0, AiMask=2, InitialArmy=36});
            host.State.Players[0].SupplyDebt=19;
            host.State.Players[0].SupplyTicks=404;
            host.State.Points[1].FlagSide=0;
            host.State.Points[1].FlagUntil=150;
            var resumed=JsonUtility.FromJson<SimState>(JsonUtility.ToJson(host.State));
            restored.Restore(resumed);
            if(resumed.Config.LayoutVersion!=2 || resumed.Players[0].SupplyDebt!=19 ||
               resumed.Players[0].SupplyTicks!=404 || resumed.Points[1].FlagUntil!=150 ||
               restored.Map.CrossingFor(1)!=host.Map.CrossingFor(1) ||
               !restored.Map.Objective(1).Equals(resumed.Points[1].Pos))
                throw new InvalidOperationException("地图、军需或立旗读档异常");
            Debug.Log("[Zhulu] Unity JSON, supply, map topology, recruitment, fronts and guest view passed.");
        }
    }
}
