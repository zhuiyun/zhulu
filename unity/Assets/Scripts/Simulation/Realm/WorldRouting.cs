using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public static class WorldRouting
    {
        // Bounded A* over sampled ground. Only the search corridor is sampled;
        // it never loads a whole map or creates scene objects for navigation.
        public static float[] Find(float sx,float sy,float tx,float ty,Func<float,float,bool> walkable,float spacing=2,
            int worldWidth=1200,int worldHeight=800,Plains terrain=null,
            Func<float,float,float,float,bool> segmentFree=null)
        {
            if(terrain!=null && walkable!=null && Math.Max(Math.Abs(sx-tx),Math.Abs(sy-ty))>100)
            {
                // Use an unloaded-tile-safe corridor for long orders. Each short
                // leg is still validated against the current walls and scenery.
                bool Open(float x,float y)=>!terrain.Blocked((int)x,(int)y);
                for(int stride=8;stride>=4;stride/=2)
                {
                    var guide=Search(sx,sy,tx,ty,Open,stride,worldWidth,worldHeight,18000,terrain,true);
                    if(guide==null)continue;
                    var path=new List<float>{sx,sy};
                    float x=sx,y=sy;
                    bool failed=false;
                    for(int k=2;k<guide.Length && !failed;k+=2)
                    {
                        float a=guide[k-2],b=guide[k-1],dx=guide[k]-a,dy=guide[k+1]-b;
                        int parts=Math.Max(1,(int)Math.Ceiling(Math.Max(Math.Abs(dx),Math.Abs(dy))/40));
                        for(int j=1;j<=parts;j++)
                        {
                            float px=j==parts?guide[k]:a+dx*j/parts,py=j==parts?guide[k+1]:b+dy*j/parts;
                            bool last=k==guide.Length-2 && j==parts;
                            if(!last && (Math.Abs(px-x)+Math.Abs(py-y)<26 || !walkable(px,py)))continue;
                            var leg=Search(x,y,px,py,walkable,1,worldWidth,worldHeight,4200,terrain,false,segmentFree);
                            if(leg==null){failed=true;break;}
                            for(int i=2;i<leg.Length;i++)path.Add(leg[i]);
                            x=px;y=py;
                        }
                    }
                    if(!failed && path.Count<=2048)return path.ToArray();
                }
            }
            return Search(sx,sy,tx,ty,walkable,spacing,worldWidth,worldHeight,12000,terrain,false,segmentFree);
        }

        internal static float[] Search(float sx,float sy,float tx,float ty,Func<float,float,bool> walkable,
            float spacing,int worldWidth,int worldHeight,int budget,Plains terrain=null,bool coarse=false,
            Func<float,float,float,float,bool> segmentFree=null)
        {
            bool Inside(float x,float y) => x>=0 && x<worldWidth && y>=0 && y<worldHeight;
            if(!Inside(sx,sy) || !Inside(tx,ty) || float.IsNaN(spacing) || walkable==null) return null;
            spacing=Math.Clamp(spacing,.4f,coarse?8:2);
            int width=(int)Math.Ceiling(worldWidth/spacing),height=(int)Math.Ceiling(worldHeight/spacing);
            if(width<=0 || height<=0 || (long)width*height>int.MaxValue) return null;
            // A partial cell along the right/bottom edge has a different centre.
            float Centre(int cell,int extent) => (cell*spacing+Math.Min(extent,(cell+1)*spacing))*.5f;
            int start=Math.Clamp((int)(sy/spacing),0,height-1)*width+Math.Clamp((int)(sx/spacing),0,width-1);
            int end=Math.Clamp((int)(ty/spacing),0,height-1)*width+Math.Clamp((int)(tx/spacing),0,width-1);
            if (!walkable(tx,ty) || (terrain!=null && (terrain.Blocked((int)sx,(int)sy) ||
                terrain.Blocked((int)tx,(int)ty)))) return null;
            // Check the actual segment, including off-centre endpoints. On a
            // shortcut keep the same diagonal corner rule as the grid search.
            bool Clear(float ax,float ay,float bx,float by,bool shortcut)
            {
                if(segmentFree!=null && !segmentFree(ax,ay,bx,by))return false;
                float dx=bx-ax,dy=by-ay;
                int steps=2*Math.Max(1,(int)Math.Ceiling(Math.Sqrt(dx*dx+dy*dy)/spacing));
                int px=(int)(ax/spacing),py=(int)(ay/spacing);
                for(int i=1;i<=steps;i++)
                {
                    float t=(float)i/steps;
                    float x=i==steps?bx:ax+dx*t,y=i==steps?by:ay+dy*t;
                    if(i<steps && !walkable(x,y)) return false;
                    if(!shortcut) continue;
                    int nx=(int)(x/spacing),ny=(int)(y/spacing);
                    if(nx!=px && ny!=py &&
                       (!walkable(Centre(nx,worldWidth),Centre(py,worldHeight)) ||
                        !walkable(Centre(px,worldWidth),Centre(ny,worldHeight)))) return false;
                    px=nx;py=ny;
                }
                return true;
            }
            float directCost=terrain?.Cost(sx,sy,tx,ty)??1;
            float[] direct=null;
            if(!float.IsInfinity(directCost) && Clear(sx,sy,tx,ty,true))
            {
                direct=new[]{sx,sy,tx,ty};
                if(directCost<=1 || start==end) return direct;
            }
            if(start==end) return null;
            float X(int id) => id==start?sx:id==end?tx:Centre(id%width,worldWidth);
            float Y(int id) => id==start?sy:id==end?ty:Centre(id/width,worldHeight);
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
            while (open.Count>0 && visits<budget)
            {
                var item=open.Min; open.Remove(item);
                int at=item.Id;
                if (!closed.Add(at)) continue;
                visits++;
                if (at==end)
                {
                    var cells=new List<int>{end};
                    while(at!=start) {at=parent[at];cells.Add(at);}
                    cells.Reverse();
                    var route=new List<float>{sx,sy};
                    for(int i=1;i<cells.Count-1;i++)
                    {
                        int last=cells[i-1],next=cells[i+1],current=cells[i];
                        // Preserve endpoint bends and partial edge cells.
                        if(i>1 && i<cells.Count-2 && current-last==next-current &&
                           (last%width==next%width || last%width<width-1 && next%width<width-1) &&
                           (last/width==next/width || last/width<height-1 && next/width<height-1)) continue;
                        route.Add(Centre(current%width,worldWidth));route.Add(Centre(current/width,worldHeight));
                    }
                    route.Add(tx);route.Add(ty);
                    if(route.Count>2048) return direct;
                    var result=route.ToArray();
                    if(terrain!=null)
                    {
                        double effort=terrain.TravelDistance(result);
                        if(double.IsInfinity(effort) || (direct!=null && terrain.TravelDistance(direct)<=effort))
                            return direct;
                    }
                    return result;
                }
                int x=at%width,y=at/width;
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    if(dx==0 && dy==0 || x+dx<0 || x+dx>=width || y+dy<0 || y+dy>=height) continue;
                    int next=(y+dy)*width+x+dx;
                    if(closed.Contains(next) || !Can(next)) continue;
                    if(dx!=0 && dy!=0 && (!Can(y*width+x+dx) || !Can((y+dy)*width+x))) continue;
                    int step=dx!=0 && dy!=0?1414:1000;
                    int g=cost[at]+step;
                    bool seen=cost.TryGetValue(next,out int old);
                    if(seen && g>=old) continue;
                    if(terrain!=null)
                    {
                        float weight=terrain.Cost(X(at),Y(at),X(next),Y(next));
                        if(float.IsInfinity(weight))continue;
                        g=cost[at]+(int)Math.Round(step*weight);
                        if(seen && g>=old) continue;
                    }
                    if(!Clear(X(at),Y(at),X(next),Y(next),false)) continue;
                    int h=H(next);
                    if(seen) open.Remove((old+h,h,next));
                    cost[next]=g;parent[next]=at;open.Add((g+h,h,next));
                }
            }
            return direct;
        }
    }

    public sealed partial class RealmState
    {
        // Test the entire edge. A long diagonal can graze the corner between
        // two otherwise valid samples, particularly on a small capital.
        public bool ClearCapital(float x,float y,float tx,float ty)=>
            !CapitalLocation(out int cx,out int cy) || !CrossesWalls(x,y,tx,ty,cx,cy);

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
            if(ActiveTerrain!=null && double.IsInfinity(ActiveTerrain.TravelDistance(route)))
                return "路线经过深水或山崖，请绕行";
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
            p.Arrives=p.Started+Math.Max(1,(long)Math.Ceiling((ActiveTerrain?.TravelDistance(route)??length)/PawnSpeed(p)));
            if(p.Order==WorldPawnOrder.Gather) Local.Gathering[p.Worker].Due=p.Arrives+WorkerSeconds;
            if(p.Order==WorldPawnOrder.Build) foreach(var b in Buildings) if(!b.Ready && b.Worker==p.Id) { b.Due+=p.Arrives-old; if(b.ClearDue>0) b.ClearDue+=p.Arrives-old; }
        }
    }
}
