using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // Read-only migration schema. No simulation, clock, commands or renderer.
    [Serializable] public sealed class LegacyFront
    {
        [Serializable] public sealed class Header { public bool Front; }
        [Serializable] public sealed class Unit { public int Id,Side; public double Hp; public bool Detached; public string Kind; }
        [Serializable] public sealed class Group { public int Slot,Side; public int[] Ids; }
        public Header Config;
        public long Tick;
        public int Winner=-2;
        public List<Unit> Units;
        public List<Group> Groups;
    }
    public sealed partial class RealmState
    {
        private void RestoreFrontGroups(LegacyFront state,int site,int firstNewPawn)
        {
            if (!DirectControl || state.Groups==null || state.Groups.Count==0) return;
            var groupById=new Dictionary<int,int>();
            foreach (var g in state.Groups)
                if (g!=null && g.Side==0 && (uint)g.Slot<3 && g.Ids!=null)
                    foreach (int id in g.Ids) groupById[id]=g.Slot+1;
            if (groupById.Count==0) return;

            // Only bind newly mobilisable survivors. Never overwrite a march
            // on another front, a recruit or a soldier already in the town.
            var returning=Pawns.FindAll(p=>p.Id>=firstNewPawn && p.Site==site && p.Kind==WorldPawnKind.Army);
            if (returning.Count==0) return;
            var survivors=new List<(int Group,bool Detached)>();
            var counts=new int[4];
            foreach (var u in state.Units)
            {
                if (u.Side!=0 || u.Hp<=0) continue;
                groupById.TryGetValue(u.Id,out int group);
                survivors.Add((group,group!=0 && u.Detached));
                counts[group]++;
            }
            // A conquered town needs one permanent defender. Prefer an
            // unassigned survivor, otherwise take one from the largest team.
            if (survivors.Count>returning.Count)
            {
                int guard=0;
                if (counts[0]==0)
                    for (int i=1;i<=3;i++) if (counts[i]>counts[guard]) guard=i;
                survivors.RemoveAt(survivors.FindLastIndex(s=>s.Group==guard));
            }
            for (int i=0;i<returning.Count && i<survivors.Count;i++)
            {
                returning[i].CommandGroup=survivors[i].Group;
                returning[i].Detached=survivors[i].Detached;
            }
        }
    }
}
