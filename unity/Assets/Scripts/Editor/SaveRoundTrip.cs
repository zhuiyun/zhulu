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
            Debug.Log("[Zhulu] Unity JSON save, pending order, front reconciliation and guest view passed.");
        }
    }
}
