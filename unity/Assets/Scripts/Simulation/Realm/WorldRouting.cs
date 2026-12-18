using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public static class WorldRouting
    {
        // Bounded A* over sampled ground. Only the search corridor is sampled;
        // it never loads a whole map or creates scene objects for navigation.
        public static float[] Find(float sx,float sy,float tx,float ty,Func<float,float,bool> walkable,float spacing=2,
            int worldWidth=1200,int worldHeight=800)
        {
            bool Inside(float x,float y) => x>=0 && x<worldWidth && y>=0 && y<worldHeight;
            if(!Inside(sx,sy) || !Inside(tx,ty) || float.IsNaN(spacing) || walkable==null) return null;
            spacing=Math.Clamp(spacing,.4f,2);
            int width=(int)Math.Ceiling(worldWidth/spacing),height=(int)Math.Ceiling(worldHeight/spacing);
            if(width<=0 || height<=0 || (long)width*height>int.MaxValue) return null;
            // A partial cell along the right/bottom edge has a different centre.
            float Centre(int cell,int extent) => (cell*spacing+Math.Min(extent,(cell+1)*spacing))*.5f;
            int start=Math.Clamp((int)(sy/spacing),0,height-1)*width+Math.Clamp((int)(sx/spacing),0,width-1);
            int end=Math.Clamp((int)(ty/spacing),0,height-1)*width+Math.Clamp((int)(tx/spacing),0,width-1);
            if (!walkable(tx,ty)) return null;
            if (start==end) return new[]{sx,sy,tx,ty};
            var open=new SortedSet<(int F,int H,int Id)>();
            var cost=new Dictionary<int,int>();
            var parent=new Dictionary<int,int>();
            var valid=new Dictionary<int,bool>();
            var closed=new HashSet<int>();
            // Octile distance matches the 8-way movement costs. Prefer the
            // nearest-to-goal node on ties to keep long marches bounded.
            int H(int id)
            {
                int dx=Math.Abs(id%width-end%width),dy=Math.Abs(id/width-end/width);
                return 1000*Math.Max(dx,dy)+414*Math.Min(dx,dy);
            }
            bool Can(int id)
            {
                if (id==start || id==end) return true;
                if (valid.TryGetValue(id,out bool cached)) return cached;
                return valid[id]=walkable(Centre(id%width,worldWidth),Centre(id/width,worldHeight));
            }
            cost[start]=0; open.Add((H(start),H(start),start));
            int visits=0;
            while (open.Count>0 && visits++<12000)
            {
                var item=open.Min; open.Remove(item);
                int at=item.Id;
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
                        route.Add(Centre(current%width,worldWidth));route.Add(Centre(current/width,worldHeight));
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
                    int g=cost[at]+(dx!=0 && dy!=0?1414:1000);
                    if(cost.TryGetValue(next,out int old) && g>=old) continue;
                    int h=H(next);
                    cost[next]=g;parent[next]=at;open.Add((g+h,h,next));
                }
            }
            return null;
        }
    }

    public sealed partial class RealmState
    {
        private string ValidateWorldRoute(float[] route,float sx,float sy,float tx,float ty,out float length)
        {
            length=0;
            if(route==null || route.Length<4 || route.Length>2048 || route.Length%2!=0) return "没有可通行的路线";
            bool palace=CapitalLocation(out int cx,out int cy);
            for(int i=0;i<route.Length;i+=2)
            {
                if(!Finite(route[i]) || !Finite(route[i+1]) || route[i]<0 || route[i]>=Width || route[i+1]<0 || route[i+1]>=WorldHeight) return "路线超出地图";
                if(i==0) continue;
                if(palace && CrossesWalls(route[i-2],route[i-1],route[i],route[i+1],cx,cy))
                    return "路线经过城墙，请从城门外绕行";
                float dx=route[i]-route[i-2],dy=route[i+1]-route[i-1];
                length+=(float)Math.Sqrt(dx*dx+dy*dy);
            }
            if(Math.Abs(route[0]-sx)>.1f || Math.Abs(route[1]-sy)>.1f ||
                Math.Abs(route[route.Length-2]-tx)>.1f || Math.Abs(route[route.Length-1]-ty)>.1f) return "路线起终点已变化";
            return "";
        }

        public string SetPawnRoute(int id,float[] route)
        {
            var p=Pawn(id);
            if(p==null) return "没有可通行的路线";
            string error=ValidateWorldRoute(route,p.FromX,p.FromY,p.ToX,p.ToY,out float length);
            if(error!="") return error;
            ApplyWorldRoute(p,route,length);
            return "";
        }

        private void ApplyWorldRoute(WorldPawn p,float[] route,float length)
        {
            long old=p.Arrives;
            p.Route=route;p.RouteLength=length;
            p.Arrives=p.Started+Math.Max(1,(long)Math.Ceiling(length/PawnSpeed(p)));
            if(p.Order==WorldPawnOrder.Gather) Local.Gathering[p.Worker].Due=p.Arrives+WorkerSeconds;
            if(p.Order==WorldPawnOrder.Build) foreach(var b in Buildings) if(!b.Ready && b.Worker==p.Id) b.Due+=p.Arrives-old;
        }
    }
}
