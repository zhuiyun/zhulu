using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Only new campaigns opt in. Older saves retain pending foundation work and orders.
        public bool LivingWorld;
        public long CalendarSeconds => LivingWorld ? 7*3600L+Time*60L : Time;
        public int WeatherAt(long tick)
        {
            // A front lasts four minutes. Snow is confined to winter days.
            int day=(int)((tick+420)/1440), slot=(int)(tick/240);
            int roll=Roll(slot,891,100);
            if(roll<38)return 0;
            if(roll<57)return 1;
            if(roll<70)return 2;
            if(roll<80)return 3;
            if(roll<87)return 4;
            if(roll<92)return 5;
            return day%12>=9 ? 7 : 6;
        }
        // The rate is latched when issuing a route, so later weather cannot move a pawn backwards.
        public double TravelFactor => !LivingWorld?1:WeatherAt(Time) switch {
            3=>.96,4=>.87,5=>.9,7=>.91,_=>1};
        public static readonly string[] Skies={"晴","多云","阴","小雨","暴雨","雷雨","雾","雪"};
        public void StartLivingWorld()
        {
            if(Time!=0 || LivingWorld || !FreePlacement || Powers.Exists(f=>f.Founded))
                throw new InvalidOperationException("只能在新地图初始化城池");
            LivingWorld=true;
            News.Clear();
            EnableEmpire();
            // Found the first seat before issuing any work or creating its garrison.
            var c=Cells[Local.Capital];
            string error=FoundFor(Player,c.X,c.Y);
            for(int r=1;r<=FoundRadius&&!Local.Founded;r++)
                for(int x=-r;x<=r&&!Local.Founded;x++)
                    for(int y=-r;y<=r&&!Local.Founded;y++)
                        if(Math.Max(Math.Abs(x),Math.Abs(y))==r)error=FoundFor(Player,c.X+x,c.Y+y);
            if(!Local.Founded)throw new InvalidOperationException(error);
            WorldOpening();
            if(Powers.Exists(f=>f.Active&&!f.Founded))throw new InvalidOperationException("出生地缺少主城空地");
            if(!AllAI)EnableDirectControl();
            Note(AllAI?"各方主城已就绪，进入观战":$"主城已就绪 · 粮食 {Local.Food} · 铜钱 {Local.Coins} · 农民已开工");
        }

        bool OccupiedTown(int x,int y,float radius)
        {
            if(!LivingWorld)return false;
            foreach(var f in Powers)
            {
                if(!f.Active||f.Town==null||Math.Abs(x-f.HomeX)>48||Math.Abs(y-f.HomeY)>48)continue;
                foreach(var b in f.Town)
                    if(b.Health>0 && Math.Max(Math.Abs(x-b.X),Math.Abs(y-b.Y))<radius+BuildingRadius(b.Kind))return true;
            }
            return false;
        }
        bool PlanSite(int side,int k)
        {
            var f=Powers[side];string kind=Sites[k];
            f.Town??=new List<WorldBuilding>();
            if(f.Town.Count>=2048||f.Coins<Prices[k]||f.Town.Exists(b=>!b.Ready&&b.Kind==kind))return false;
            float radius=BuildingRadius(kind);
            var c=Cells[f.Capital];
            int start=Roll(side,700+k+(int)(Time/60),64);
            // A square curtain follows the same four-cell pitch as a player wall.
            // Keep the south approach and gate clear; skip water and occupied plots.
            int tries=k==7?32:k==8?5:256;
            int checkedRoutes=0;
            for(int i=0;i<tries;i++)
            {
                double angle=(i+start)*Math.PI/32;
                int ring=(k>=9?20:12)+i/64*5;
                int x=f.HomeX+(int)Math.Round(Math.Cos(angle)*ring);
                int y=f.HomeY+(int)Math.Round(Math.Sin(angle)*ring);
                int facing=0;
                if(k==8){x=f.HomeX;y=f.HomeY+16+i;}
                if(k==7)
                {
                    int edge=i/8, offset=(i%8-4)*WallStep;
                    if(edge==0 && Math.Abs(offset)<6)continue;
                    x=f.HomeX+(edge==0?offset:edge==1?16:edge==2?-offset:-16);
                    y=f.HomeY+(edge==0?16:edge==1?-offset:edge==2?-16:offset);
                    facing=(edge%2)*2;
                }
                if((uint)x>=Width||(uint)y>=WorldHeight||TerrainBlocked(x,y))continue;
                if((!TerrainAllows(x,y,false)&&!SafeFoundation(x,y)&&Landscape?.Test(x,y,false)!=true)||k!=8&&Math.Abs(x-f.HomeX)<5&&y>f.HomeY||
                    OccupiedTown(x,y,radius)||Buildings.Exists(b=>Math.Max(Math.Abs(x-b.X),Math.Abs(y-b.Y))<radius+BuildingRadius(b.Kind)))continue;
                if(Powers.Exists(other=>other.Active&&Math.Max(Math.Abs(x-other.HomeX),Math.Abs(y-other.HomeY))<9+radius))continue;
                bool blocked=false;
                if(c.ResourceXY!=null)for(int n=0;n<c.ResourceXY.Length;n+=2)
                    if(Math.Max(Math.Abs(x-c.ResourceXY[n]),Math.Abs(y-c.ResourceXY[n+1]))<radius+3)blocked=true;
                if(blocked)continue;
                var keys=new List<int>();
                var plan=Survey(kind,x,y,keys);
                if(LandReserved(keys))continue;
                if(++checkedRoutes>3)break;
                var candidate=new WorldBuilding{Id=NextBuildingId,Facing=facing,X=x,Y=y,Kind=kind,Automatic=true,Worker=-1,
                    Objects=keys,Salvage=plan.Wood,ClearDue=keys.Count>0?Time+plan.Seconds:0,Due=Time+plan.Seconds+20};
                f.Town.Add(candidate);
                bool connected=true;
                foreach(var site in f.Town)
                    if((site.Kind=="camp"||site.Kind=="clinic"||site.Kind=="workshop")&&site.Health>0&&RallyRoute(f,site)==null)
                    {connected=false;break;}
                if(!connected){f.Town.RemoveAt(f.Town.Count-1);continue;}
                NextBuildingId++;
                f.Coins-=Prices[k];
                return true;
            }
            return false;
        }
        long NextTown(long end)
        {
            if(!LivingWorld)return end;
            foreach(var f in Powers)if(f.Active&&f.Town!=null)
                foreach(var b in f.Town)if(!b.Ready)end=Math.Min(end,Math.Max(Time+1,b.ClearDue>0?b.ClearDue:b.Due));
            return end;
        }
        bool FinishTowns()
        {
            if(!LivingWorld)return false;
            bool changed=false;
            for(int a=0;a<Powers.Count;a++)
            {
                var f=Powers[a];if(!f.Active||f.Town==null||IsPeer(a))continue;
                foreach(var b in f.Town)
                {
                    if(b.Ready)continue;
                    if(b.ClearDue>0&&b.ClearDue<=Time)
                    {
                        FinishLand(b.Objects,b.Salvage,a);b.ClearDue=0;b.Objects=null;changed=true;
                    }
                    if(b.Due>Time)continue;
                    b.Ready=true;Normalize(f);f.Infrastructure[Array.IndexOf(Sites,b.Kind)]++;changed=true;
                }
            }
            return changed;
        }
        int ProductionDoor(int a,int k)
        {
            if(k==0)return -1;
            long first=long.MaxValue;int id=-1;
            foreach(var b in Powers[a].Town)
            {
                if(!b.Ready||b.Health<=0||b.Kind!=Sites[k])continue;
                long free=Time;
                foreach(var o in Orders)if(o.Side==a&&o.Facility==b.Id)free=Math.Max(free,o.End);
                if(free<first){first=free;id=b.Id;}
            }
            return id;
        }
        bool SendWorker(int side,int worker,int resource,WorldWorker t)
        {
            var f=Powers[side];var xy=Cells[f.Capital].ResourceXY;
            if(xy==null||xy.Length<=resource*2+1)return false;
            float sx=f.HomeX+(worker%2==0?-1:1),sy=f.HomeY+9;
            if(t.Path!=null&&t.Path.Length>=4){WorkerPoint(t,Time,out sx,out sy,ActiveTerrain);}
            bool Walk(float x,float y)
            {
                if(TerrainBlocked(x,y)||InsideWalls(x-f.HomeX,y-f.HomeY)||ObstacleAt(x,y))return false;
                foreach(var b in f.Town)if(b.Kind!="trap"&&b.Kind!="gate"&&
                    Math.Max(Math.Abs(x-b.X),Math.Abs(y-b.Y))<BuildingRadius(b.Kind))return false;
                return true;
            }
            float gx=xy[resource*2],gy=xy[resource*2+1];
            for(int n=0;n<12;n++)
            {
                double angle=Math.Atan2(sy-gy,sx-gx)+(n+worker/3)*Math.PI/6;
                float tx=gx+2.4f*(float)Math.Cos(angle),ty=gy+2.4f*(float)Math.Sin(angle);
                if(!Walk(tx,ty))continue;
                var path=WorldRouting.Find(sx,sy,tx,ty,Walk,1,Width,WorldHeight,ActiveTerrain);
                if(path==null)continue;
                t.Path=path;t.Depart=Time;t.FromX=sx;t.FromY=sy;t.ToX=tx;t.ToY=ty;
                t.Arrive=Time+Math.Max(1,(long)Math.Ceiling(TravelDistance(path)/PawnSpeed(new WorldPawn{Kind=WorldPawnKind.Farmer})));
                t.Due=t.Arrive+WorkerSeconds;
                return true;
            }
            return false;
        }
        static float PathDistance(float[] path)
        {
            float d=0;
            for(int i=2;i<path.Length;i+=2)
            {
                float x=path[i]-path[i-2],y=path[i+1]-path[i-1];d+=(float)Math.Sqrt(x*x+y*y);
            }
            return d;
        }
        public static float WalkDistance(WorldWorker t,double time,Plains terrain=null)
        {
            if(t.Path==null)return 0;
            float progress=(float)Math.Clamp((time-t.Depart)/Math.Max(1,t.Arrive-t.Depart),0,1);
            return PathDistance(t.Path)*(terrain?.Progress(t.Path,progress)??progress);
        }
        public static void WorkerPoint(WorldWorker t,double time,out float x,out float y,Plains terrain=null)
        {
            x=t.ToX;y=t.ToY;
            if(t.Path==null||t.Path.Length<4||time>=t.Arrive)return;
            float d=WalkDistance(t,time,terrain);
            var path=t.Path;
            for(int i=2;i<path.Length;i+=2)
            {
                float dx=path[i]-path[i-2],dy=path[i+1]-path[i-1],length=(float)Math.Sqrt(dx*dx+dy*dy);
                if(d<=length&&length>0){x=path[i-2]+dx*d/length;y=path[i-1]+dy*d/length;return;}
                d-=length;
            }
        }
    }
}
