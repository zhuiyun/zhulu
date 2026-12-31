using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
using static Zhulu.Simulation.EconomyTuning;
partial class Program
{
    // Static feasibility probes, not a victory simulation. Use connected prefixes
    // of a stable BFS over the 504 non-clearing nodes around the original player.
    static void Scale()
    {
        Console.WriteLine("seed,goal,reachable,sites,investment,garrisons,hubLevels,load,admin,overhead,foodNetCents,coinNetCents,isolated");
        foreach(uint seed in Enumerable.Range(0,12).Select(i=>(uint)i).Append((uint)2718)){
            var r=New(seed,false);
            int home=r.Local.Capital;
            int goal=r.MilitaryGoal();
            var order=new List<int>(){home};
            var seen=new HashSet<int>(){home};
            for(int k=0;k<order.Count;k++)foreach(var id in r.Cells[order[k]].Links)
                if(r.Cells[id].Site!=WorldSite.Clearing && seen.Add(id))order.Add(id);
            Family(r,20,6,6,10);r.Cells[home].Garrison=20;
            var sites=r.Cells.Select(c=>c.Site).ToArray();
            foreach(int length in new[]{9,17,33,65,129,257,goal,order.Count}.Distinct().Where(i=>i<=order.Count)){
                foreach(int model in new[]{0,1,2,3,4})
                {
                    Family(r,model==4?40:20,model==4?10:6,model==4?10:6,10);
                    foreach(int id in order.Take(length).Skip(1)){
                        var c=r.Cells[id];
                        Check(!c.Capital,"a foreign capital is not part of this benchmark");
                        c.Site=sites[id] is WorldSite.Bandits or WorldSite.Mountain or WorldSite.Stronghold ? WorldSite.Ruins:sites[id];
                        int hub=c.Site is WorldSite.City or WorldSite.Village ? Math.Min(3,model):0;
                        Put(r,id,0,8,hub,2);
                        if(hub>0)c.Site=WorldSite.City;
                        c.Road=true;
                        if(c.Site==WorldSite.Mine)c.Harvest=MineLimit;
                    }
                    var z=r.Treasury(0);
                    Check(z.Isolated==0,"nonconnected prefix");
                    Console.WriteLine(string.Join(",",seed,goal,order.Count,length,model,z.Units,z.Hubs,z.Load,z.Budget,z.Overhead,z.BalanceFood,z.BalanceCoin,z.Isolated));
                }
            }
        }
    }
}
