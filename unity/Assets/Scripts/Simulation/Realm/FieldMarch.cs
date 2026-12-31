using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Strategic orders keep concrete waypoints even while their district is off screen.
        public void FieldPoint(int at,out float x,out float y)
        {
            var c=Cells[at];
            x=c.X;y=c.Y;
            if(c.Capital&&c.Owner>=0&&Powers[c.Owner].Capital==at)
            {
                var f=Powers[c.Owner];x=f.HomeX;y=f.HomeY+9;
            }
            else if(TerrainBlocked(x,y))
            {
                // The marker of a port may be in the channel. Its garrison
                // arrives at and leaves by the nearest dry landing.
                float best=float.MaxValue;
                for(int dy=-12;dy<=12;dy++)for(int dx=-12;dx<=12;dx++)
                {
                    float px=c.X+dx+.5f,py=c.Y+dy+.5f;
                    if(TerrainBlocked(px,py) || ObstacleAt(px,py)) continue;
                    float score=dx*dx+dy*dy+(ActiveTerrain.Surface(px,py)==Plains.Ground.Road?0:16);
                    if(score<best){best=score;x=px;y=py;}
                }
            }
        }
        // A marching column keeps formation. Road cost already includes the
        // strategic clock, so apply only the new reduction and relative pace.
        static double ColumnSpeed(RealmJob job)
        {
            double slowest=RolePace("guard");
            if(job.Number>0 && job.Units!=null)
            {
                slowest=RolePace(MarchKind(job,0));
                if(job.Number>job.Units.Length)slowest=Math.Min(slowest,RolePace("guard"));
                for(int i=1;i<Math.Min(job.Number,job.Units.Length);i++)
                    slowest=Math.Min(slowest,RolePace(MarchKind(job,i)));
            }
            return MovementRate*slowest/RolePace("guard");
        }

        bool FieldRoute(RealmJob job,Province departure=null)
        {
            if(!LivingWorld)return true;
            FieldPoint(job.At,out float sx,out float sy);
            FieldPoint(job.Next,out float tx,out float ty);
            var nearby=new List<WorldBuilding>();
            void Include(List<WorldBuilding> list)
            {
                if(list==null)return;
                foreach(var b in list)
                    if(b.X>Math.Min(sx,tx)-14&&b.X<Math.Max(sx,tx)+14&&b.Y>Math.Min(sy,ty)-14&&b.Y<Math.Max(sy,ty)+14&&
                       !IsClearing(b.Kind)&&b.Health>0&&b.Kind!="trap"&&b.Kind!="gate")nearby.Add(b);
            }
            Include(Buildings);
            foreach(var f in Powers)if(f.Active&&f.HomeX>Math.Min(sx,tx)-48&&f.HomeX<Math.Max(sx,tx)+48&&
                f.HomeY>Math.Min(sy,ty)-48&&f.HomeY<Math.Max(sy,ty)+48)Include(f.Town);
            var walls=new List<RealmPower>();
            foreach(var f in Powers)if(f.Active&&f.Founded&&f.HomeX>Math.Min(sx,tx)-18&&f.HomeX<Math.Max(sx,tx)+18&&
                f.HomeY>Math.Min(sy,ty)-18&&f.HomeY<Math.Max(sy,ty)+18)walls.Add(f);
            bool Walk(float x,float y)
            {
                foreach(var seat in walls)if(InsideWalls(x-seat.HomeX,y-seat.HomeY))return false;
                if(TerrainBlocked(x,y)||ObstacleAt(x,y))return false;
                foreach(var b in nearby)if(Math.Max(Math.Abs(b.X-x),Math.Abs(b.Y-y))<BuildingRadius(b.Kind))return false;
                return true;
            }
            float dx=sx-tx,dy=sy-ty;
            double angle=Math.Atan2(dy,dx);
            float[] path=null;
            for(int k=0;k<8;k++)
            {
                double a=angle+(k%2==0?k:-k)*Math.PI/8;
                float r=Cells[job.Next].Capital?1.5f:5f;
                float x=tx+r*(float)Math.Cos(a),y=ty+r*(float)Math.Sin(a);
                if(!Walk(x,y))continue;
                path=job.Kind=="aid" ? WorldRouting.Find(sx,sy,x,y,Walk,2,Width,WorldHeight,ActiveTerrain) :
                    WorldRouting.Search(sx,sy,x,y,Walk,2,Width,WorldHeight,ComputerSeat(job.Side)?2400:12000,ActiveTerrain);
                if(path!=null || job.Kind!="aid")break;
            }
            if(path==null)return false;
            // Take the roster only after the route succeeds, before timing the first leg.
            if(departure!=null)job.Units=Depart(departure,job.Number);
            job.Track=path;job.Distance=PathDistance(path);job.LegStart=Time;
            double direct=Math.Max(1,Math.Sqrt(dx*dx+dy*dy));
            job.Due=Time+Math.Max(1,(long)Math.Ceiling(Leg(Cells[job.Next],job.Side)*Math.Max(1,TravelDistance(path)/direct)/(TravelFactor*ColumnSpeed(job))));
            return true;
        }
        public void FieldPosition(RealmJob job,double now,out float x,out float y)
        {
            float t=MarchProgress(job,now);
            if(job.Track==null||job.Track.Length<4)
            {
                // Earlier reinforcements only serialized From and To.
                FieldPoint(job.Kind=="aid"?job.From:job.At,out float ax,out float ay);
                FieldPoint(job.Kind=="aid"?job.To:job.Next,out float bx,out float by);
                x=ax+(bx-ax)*t;y=ay+(by-ay)*t;return;
            }
            float d=t*job.Distance;
            var p=job.Track;
            x=p[p.Length-2];y=p[p.Length-1];
            for(int i=2;i<p.Length;i+=2)
            {
                float dx=p[i]-p[i-2],dy=p[i+1]-p[i-1],length=(float)Math.Sqrt(dx*dx+dy*dy);
                if(length>0&&d<=length){x=p[i-2]+dx*d/length;y=p[i-1]+dy*d/length;return;}
                d-=length;
            }
        }
        float[] RallyRoute(RealmPower f,WorldBuilding b)
        {
            // Keep the deployment ring connected even when a later wall closes the first exit.
            FieldPoint(f.Capital,out float tx,out float ty);
            bool Free(float px,float py)
            {
                if(TerrainBlocked(px,py)||ObstacleAt(px,py)||InsideWalls(px-f.HomeX,py-f.HomeY))return false;
                foreach(var site in f.Town)
                    if(site.Health>0&&site.Kind!="gate"&&site.Kind!="trap"&&
                       Math.Max(Math.Abs(px-site.X),Math.Abs(py-site.Y))<BuildingRadius(site.Kind))return false;
                return true;
            }
            float radius=BuildingRadius(b.Kind)+.7f;
            for(int door=0;door<12;door++)
            {
                int face=door/3;
                float offset=(door%3==0?0:door%3==1?-1:1)*radius*.65f;
                float x=b.X+(face==1?-radius:face==2?radius:offset);
                float y=b.Y+(face==0?radius:face==3?-radius:offset);
                if(!Free(x,y))continue;
                for(int row=0;row<3;row++)
                {
                    float gy=ty+row*1.4f;
                    for(int i=0;i<7;i++)
                    {
                        float gx=tx+((i+1)/2)*(i%2==0?1:-1);
                        if(!Free(gx,gy))continue;
                        var path=WorldRouting.Search(x,y,gx,gy,Free,.8f,Width,WorldHeight,1200,ActiveTerrain);
                        if(path!=null)return path;
                        break;
                    }
                }
            }
            return null;
        }
        void MusterAtDoor(Production o,RealmPower f)
        {
            var b=f.Town.Find(site=>site.Id==o.Facility);
            if(b==null)return;
            var path=RallyRoute(f,b);
            float length=path==null?0:PathDistance(path);
            string troop=Units[o.Unit];
            long travel=path==null?60:Math.Max(1,(long)Math.Ceiling(TravelDistance(path)/PawnSpeed(new WorldPawn{Kind=WorldPawnKind.Army,Troop=troop})));
            Jobs.Add(new RealmJob{Side=o.Side,From=f.Capital,At=f.Capital,Next=f.Capital,To=f.Capital,Number=1,
                Kind="deploy",Track=path,Distance=length,LegStart=Time,Due=Time+travel,Facility=b.Id,Unit=o.Unit});
        }
        // In a live campaign, resolve a tower once per firing opportunity.
        // Splitting a column must not multiply the shots it attracts.
        void DefendTowns()
        {
            if(!Stewardship){LegacyTowers();return;}
            Dictionary<int,List<(RealmJob Job,float X,float Y)>> fronts=null;
            foreach(var j in Jobs)
            {
                if(j.Kind!="move" || j.Next!=j.To || j.Number<=0)continue;
                var c=Cells[j.To];
                int a=c.Owner;
                if(!c.Capital || a<0 || a==j.Side || !Powers[a].Active || Powers[a].Capital!=c.Id)continue;
                FieldPosition(j,Time,out float x,out float y);
                fronts??=new Dictionary<int,List<(RealmJob,float,float)>>();
                if(!fronts.TryGetValue(a,out var list))fronts[a]=list=new List<(RealmJob,float,float)>();
                list.Add((j,x,y));
            }
            if(fronts==null)return;
            foreach(var front in fronts)
            {
                int a=front.Key;
                var structures=a==Player&&!AllAI?Buildings:Powers[a].Town;
                if(structures==null)continue;
                foreach(var b in structures)
                {
                    if(!b.Ready || b.Health<=0 || b.Kind!="tower")continue;
                    int incoming=0;
                    RealmJob target=null;
                    float best=float.PositiveInfinity;
                    foreach(var (job,x,y) in front.Value)
                    {
                        if(job.Number<=0)continue;
                        float dx=x-b.X,dy=y-b.Y,d=dx*dx+dy*dy;
                        if(d<=256)incoming+=job.Number;
                        if(d>64)continue;
                        float score=d-(TowerPriority(job,b.Priority)?65:0);
                        if(score<best){target=job;best=score;}
                    }
                    if(!b.Silent && incoming>0)
                    {
                        if(a==Player && !AllAI && AlertUntil<=Time)
                        {AlertCount=incoming;AlertUntil=Time+12;Note("警戒箭塔 · 敌军来袭 "+incoming+" 人");}
                        else if(IsPeer(a) && PeerAlert<=Time){PeerCount=incoming;PeerAlert=Time+12;}
                    }
                    if(target==null)continue;
                    int last=target.Number-1;
                    if(TowerPriority(target,b.Priority))
                    {
                        string role=b.Priority==1?"cavalry":"breaker";
                        int at=0;
                        while(at<last && MarchKind(target,at)!=role)at++;
                        var units=target.Units;
                        units[at]=last<units.Length?units[last]:0;
                        if(target.FieldGroups!=null && at<target.FieldGroups.Length)
                            target.FieldGroups[at]=last<target.FieldGroups.Length?target.FieldGroups[last]:0;
                        if(target.LastExchange==Time)target.AttackOrder.ReplaceWithLast(at,last);
                    }
                    if(--target.Number==0)Jobs.Remove(target);
                }
            }
        }

        void LegacyTowers()
        {
            for(int i=Jobs.Count-1;i>=0;i--)
            {
                var j=Jobs[i];if(j.Kind!="move"||j.Next!=j.To)continue;
                var c=Cells[j.To];
                if(!c.Capital||c.Owner<0||c.Owner==j.Side)continue;
                var f=Powers[c.Owner];
                if(!f.Active||f.Capital!=c.Id)continue;
                FieldPosition(j,Time,out float x,out float y);
                var structures=c.Owner==Player&&!AllAI?Buildings:f.Town;
                if(structures==null)continue;
                foreach(var b in structures)
                {
                    if(!b.Ready||b.Health<=0||b.Kind!="tower")continue;
                    float dx=x-b.X,dy=y-b.Y,d=dx*dx+dy*dy;
                    if(c.Owner==Player&&!AllAI&&!b.Silent&&d<=256&&AlertUntil<=Time)
                    {AlertCount=j.Number;AlertUntil=Time+12;Note("警戒箭塔 · 敌军来袭 "+j.Number+" 人");}
                    if(d<=64&&--j.Number==0){Jobs.RemoveAt(i);break;}
                }
            }
        }
    }
}
