using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public static class WorldRouting
    {
        // Bounded A* over sampled ground. Only the search corridor is sampled;
        // it never loads a whole map or creates scene objects for navigation.
        public static float[] Find(float sx,float sy,float tx,float ty,Func<float,float,bool> walkable,float spacing=2)
        {
            spacing=Math.Clamp(spacing,.4f,2);
            int width=(int)Math.Ceiling(1200/spacing),height=(int)Math.Ceiling(800/spacing);
            int start=Math.Clamp((int)(sy/spacing),0,height-1)*width+Math.Clamp((int)(sx/spacing),0,width-1);
            int end=Math.Clamp((int)(ty/spacing),0,height-1)*width+Math.Clamp((int)(tx/spacing),0,width-1);
            if (!walkable(tx,ty)) return null;
            if (start==end) return new[]{sx,sy,tx,ty};
            var open=new SortedSet<(double,int)>();
            var cost=new Dictionary<int,double>();
            var parent=new Dictionary<int,int>();
            var valid=new Dictionary<int,bool>();
            var closed=new HashSet<int>();
            double H(int id) {double dx=id%width-end%width,dy=id/width-end/width;return Math.Sqrt(dx*dx+dy*dy);}
            bool Can(int id)
            {
                if (id==start || id==end) return true;
                if (valid.TryGetValue(id,out bool cached)) return cached;
                return valid[id]=walkable((id%width+.5f)*spacing,(id/width+.5f)*spacing);
            }
            cost[start]=0; open.Add((H(start),start));
            int visits=0;
            while (open.Count>0 && visits++<12000)
            {
                var item=open.Min; open.Remove(item);
                int at=item.Item2;
                if (!closed.Add(at)) continue;
                if (at==end)
                {
                    var cells=new List<int>{end};
                    while(at!=start) {at=parent[at];cells.Add(at);}
                    cells.Reverse();
                    var route=new List<float>{sx,sy};
                    for(int i=1;i<cells.Count-1;i++)
                    {
                        int last=cells[i-1],next=cells[i+1],current=cells[i];
                        if(current-last==next-current) continue;
                        route.Add((current%width+.5f)*spacing);route.Add((current/width+.5f)*spacing);
                    }
                    route.Add(tx);route.Add(ty);
                    return route.Count<=2048?route.ToArray():null;
                }
                int x=at%width,y=at/width;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0 && dy==0 || x+dx<0 || x+dx>=width || y+dy<0 || y+dy>=height) continue;
                    int next=(y+dy)*width+x+dx;
                    if(closed.Contains(next) || !Can(next)) continue;
                    if(dx!=0 && dy!=0 && (!Can(y*width+x+dx) || !Can((y+dy)*width+x))) continue;
                    double g=cost[at]+(dx!=0 && dy!=0?1.41421356237:1);
                    if(cost.TryGetValue(next,out double old) && g>=old) continue;
                    cost[next]=g;parent[next]=at;open.Add((g+H(next),next));
                }
            }
            return null;
        }
    }

    public sealed partial class RealmState
    {
        public string SetPawnRoute(int id,float[] route)
        {
            var p=Pawn(id);
            if(p==null || route==null || route.Length<4 || route.Length>2048 || route.Length%2!=0) return "没有可通行的路线";
            float length=0;
            for(int i=0;i<route.Length;i+=2)
            {
                if(!Finite(route[i]) || !Finite(route[i+1]) || route[i]<0 || route[i]>=1200 || route[i+1]<0 || route[i+1]>=800) return "路线超出地图";
                if(i>0) {float dx=route[i]-route[i-2],dy=route[i+1]-route[i-1];length+=(float)Math.Sqrt(dx*dx+dy*dy);}
            }
            if(Math.Abs(route[0]-p.FromX)>.1f || Math.Abs(route[1]-p.FromY)>.1f ||
                Math.Abs(route[route.Length-2]-p.ToX)>.1f || Math.Abs(route[route.Length-1]-p.ToY)>.1f) return "路线起终点已变化";
            long old=p.Arrives;
            p.Route=route;p.RouteLength=length;
            p.Arrives=p.Started+Math.Max(1,(long)Math.Ceiling(length/PawnSpeed(p)));
            if(p.Order==WorldPawnOrder.Gather) Local.Gathering[p.Worker].Due=p.Arrives+WorkerSeconds;
            if(p.Order==WorldPawnOrder.Build) foreach(var b in Buildings) if(!b.Ready && b.Worker==id) b.Due+=p.Arrives-old;
            return "";
        }
    }
}
