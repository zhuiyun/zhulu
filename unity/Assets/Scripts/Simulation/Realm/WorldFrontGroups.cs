using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class MatchConfig
    {
        // Only used between OpenPawnBattle and CreateMatch. Once spawned,
        // the regular battle roster and unit flags are authoritative.
        public bool HasClinic;
        [NonSerialized] internal string[] FrontKinds,EnemyKinds;
        [NonSerialized] internal (int Group, bool Detached)[] FrontAssignments;
    }

    public sealed partial class FordGameHost
    {
        private void SeedFrontGroups((int Group, bool Detached)[] assignments)
        {
            if (assignments==null) return;
            var teams=new List<SimUnit>[3];
            int index=0;
            foreach (var u in State.Units)
            {
                if (u.Side!=0) continue;
                if (index>=assignments.Length) break;
                var assignment=assignments[index++];
                int slot=assignment.Group-1;
                if ((uint)slot>=teams.Length) continue;
                u.Detached=assignment.Detached;
                (teams[slot]??=new List<SimUnit>()).Add(u);
            }
            for (int slot=0;slot<teams.Length;slot++)
                if (teams[slot]!=null) SaveRoster(0,slot,teams[slot],false);
        }
    }

    public sealed partial class RealmState
    {
        private static (int Group, bool Detached)[] FrontAssignments(List<WorldPawn> force,int count)
        {
            if (!force.Exists(p=>p.CommandGroup!=0)) return null;
            var assignments=new (int,bool)[count];
            int index=0;
            foreach (var p in force)
                for (int i=0;i<p.Soldiers;i++) assignments[index++]=(p.CommandGroup,p.Detached);
            return assignments;
        }

        private void RestoreFrontGroups(SimState state,int site,int firstNewPawn)
        {
            if (!DirectControl || Attackers==0 || state.Groups==null || state.Groups.Count==0) return;
            var groupById=new Dictionary<int,int>();
            foreach (var g in state.Groups)
                if (g.Side==0 && (uint)g.Slot<3 && g.Ids!=null)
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
