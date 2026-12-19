using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Initial garrisons are guards. Keep the identity of later graduates from door to battle.
        static void FitRoster(Province site)
        {
            site.Roster??=new List<int>();
            if(site.RosterOwner!=site.Owner){site.RosterOwner=site.Owner;site.Roster.Clear();}
            if(site.Roster.Count>site.Garrison)site.Roster.RemoveRange(site.Garrison,site.Roster.Count-site.Garrison);
            while(site.Roster.Count<site.Garrison)site.Roster.Add(0);
        }
        static int[] Depart(Province site,int number)
        {
            FitRoster(site);
            int start=site.Roster.Count-number;
            int[] result=site.Roster.GetRange(start,number).ToArray();
            site.Roster.RemoveRange(start,number);
            return result;
        }
        static void Receive(Province site,RealmJob job,int survivors)
        {
            FitRoster(site);
            for(int i=0;i<survivors;i++)site.Roster.Add(job.Units!=null&&i<job.Units.Length?job.Units[i]:0);
            site.Garrison+=survivors;
        }
        public static string MarchKind(RealmJob job,int index) =>
            job.Units!=null&&(uint)index<job.Units.Length&&(uint)job.Units[index]<7?Units[job.Units[index]]:"guard";
        string[] HomeDefense(Province site)
        {
            if(!LivingWorld||site.Owner<0)return null;
            FitRoster(site);
            return site.Roster.ConvertAll(unit=>Units[unit]).ToArray();
        }
        void ShelterWorkers(int side,RealmPower f)
        {
            if(f.Gathering==null||IsPeer(side)||side==Player&&!AllAI)return;
            bool danger=false;
            foreach(var j in Jobs)
            {
                if(j.Kind!="move"||j.To!=f.Capital||j.Side==side||j.Next!=j.To)continue;
                FieldPosition(j,Time,out float x,out float y);
                if(Math.Abs(x-f.HomeX)<32&&Math.Abs(y-f.HomeY)<32){danger=true;break;}
            }
            for(int worker=0;worker<f.Gathering.Length;worker++)
            {
                var t=f.Gathering[worker];
                if(t==null||t.Resource<0||t.Sheltered==danger)continue;
                if(!danger)
                {
                    if(Time<t.Arrive)continue;
                    if(!SendWorker(side,worker,t.Resource,t)){t.Resource=-1;t.Due=0;}
                    t.Sheltered=false;
                    continue;
                }
                WorkerPoint(t,Time,out float sx,out float sy);
                bool Safe(float x,float y)
                {
                    if(Flooded(x,y)||InsideWalls(x-f.HomeX,y-f.HomeY)||ObstacleAt(x,y))return false;
                    foreach(var b in f.Town)
                        if(b.Health>0&&b.Kind!="gate"&&b.Kind!="trap"&&Math.Max(Math.Abs(b.X-x),Math.Abs(b.Y-y))<BuildingRadius(b.Kind))return false;
                    return true;
                }
                float tx=f.HomeX-3+worker%6,ty=f.HomeY-WallHalfWidth-2-worker/6;
                var path=WorldRouting.Find(sx,sy,tx,ty,Safe,1,Width,WorldHeight);
                if(path==null)continue;
                t.Path=path;t.Depart=Time;t.FromX=sx;t.FromY=sy;t.ToX=tx;t.ToY=ty;
                t.Arrive=Time+Math.Max(1,(long)Math.Ceiling(PathDistance(path)/PawnSpeed(new WorldPawn{Kind=WorldPawnKind.Farmer})));
                t.Sheltered=true;t.Due=t.Arrive+WorkerSeconds;
            }
        }
    }
}
