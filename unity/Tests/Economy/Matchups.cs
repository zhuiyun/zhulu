using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Isolate actual contact resolution from pathfinding, reinforcements and towers.
        // First contact is time 0 in the output. Preserve wounds between exchanges.
        internal (int Attack,int Defense,int Seconds) LabEngagement(int unit,int guard,int n,int m,
            int formation,MapKind terrain,bool borough)
        {
            var job=new RealmJob{Side=0,ContactTime=1,Number=n,InitialForce=n,InitialDefense=m,
                Units=Enumerable.Repeat(unit,n).ToArray(),Formation=formation};
            var site=new Province{Owner=1,RosterOwner=1,Garrison=m,Terrain=terrain,
                Borough=borough?1:0,Roster=Enumerable.Repeat(guard,m).ToList()};
            for(int elapsed=0;elapsed<=240;elapsed+=2)
            {
                Time=job.ContactTime+elapsed;
                Exchange(job,site);
                if(job.Number==0||site.Garrison==0)return (job.Number,site.Garrison,elapsed);
            }
            throw new InvalidOperationException("Unresolved skirmish");
        }
    }
}
partial class Program
{
    static void Matchups()
    {
        var r=New(2718,false);
        int rows=0;
        Console.WriteLine("unit,guard,attack,defense,formation,rough,fort,aliveA,aliveD,seconds,foodA,coinA,campA,foodD,coinD,campD");
        for(int a=0;a<4;a++)
        for(int d=0;d<4;d++)
        for(int n=6;n<=12;n++)
        for(int m=6;m<=12;m++)
        for(int form=0;form<=8;form++)
        for(int rough=0;rough<=1;rough++)
        for(int fort=0;fort<=1;fort++)
        {
            var (survivors,defenders,elapsed)=r.LabEngagement(a,d,n,m,form,rough==1?MapKind.Forest:MapKind.Valley,fort==1);
            Check(survivors>=0 && defenders>=0 && survivors<=n && defenders<=m,"casualties out of range");
            int lost=n-survivors,killed=m-defenders;
            Console.WriteLine(string.Join(",",a,d,n,m,form,rough,fort,survivors,defenders,elapsed,
                lost*Grain[a],lost*Cash[a],lost*Seconds[a],killed*Grain[d],killed*Cash[d],killed*Seconds[d]));
            rows++;
        }
        Console.Error.WriteLine("PASS "+rows+" deterministic contact cases");
    }
}
