using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Zhulu.Simulation
{
    // Coarse, immutable height deltas plus placement and water bits. Meshes stay streamed.
    public sealed class Plains
    {
        const int Columns=961,Rows=641,Offset=4+Columns*Rows*2,Plane=2400*1600/8;
        readonly byte[] data=new byte[Offset+Plane*2];
        // ZLP2 stores road coverage between the height grid and the original
        // placement/water planes. Only the visible tiles generate render meshes.
        public readonly byte[] RoadCoverage;
        readonly byte[] travel;
        public enum Ground : byte { Plain, Road, Deck, Hill, Bank, Cliff }

        public Plains(byte[] bytes)
        {
            using var stream=new GZipStream(new MemoryStream(bytes,false),CompressionMode.Decompress);
            void Read(byte[] target,int at,int end)
            {
                while(at<end)
                {
                    int n=stream.Read(target,at,end-at);
                    if(n<=0)throw new InvalidDataException("地形数据不完整");
                    at+=n;
                }
            }
            Read(data,0,Offset);
            int version=BitConverter.ToInt32(data,0);
            if(version==0x32504c5a)
            {
                RoadCoverage=new byte[(Columns*2-1)*(Rows*2-1)];
                travel=new byte[2400*1600];
                Read(RoadCoverage,0,RoadCoverage.Length);
                Read(travel,0,travel.Length);
            }
            else if(version!=0x31504c5a) throw new InvalidDataException("地形版本不匹配");
            Read(data,Offset,data.Length);
            if(stream.ReadByte()!=-1)throw new InvalidDataException("地形数据长度不符");
        }
        public Ground Surface(float x,float y)
        {
            if(x<0||y<0||x>=2400||y>=1600)return Ground.Cliff;
            return travel==null?Ground.Plain:(Ground)(travel[(int)y*2400+(int)x]&127);
        }
        public bool Blocked(int x,int y) => (uint)x>=2400 || (uint)y>=1600 ||
            Test(x,y,true) || Surface(x,y)==Ground.Cliff;

        // A segment may cross a whole bank or a thin rock between two A* nodes.
        // Visit every touched cell, including both sides of a diagonal corner.
        internal float Cost(float ax,float ay,float bx,float by,Profile profile=null)
        {
            int x=(int)ax,y=(int)ay,ex=(int)bx,ey=(int)by;
            if(ax<0 || ay<0 || bx<0 || by<0 || Blocked(x,y) || Blocked(ex,ey))
                return float.PositiveInfinity;
            double dx=bx-(double)ax,dy=by-(double)ay;
            int sx=Math.Sign(dx),sy=Math.Sign(dy);
            double ux=dx==0?double.PositiveInfinity:1/Math.Abs(dx);
            double uy=dy==0?double.PositiveInfinity:1/Math.Abs(dy);
            double t=0,total=0,length=profile==null?0:Math.Sqrt(dx*dx+dy*dy);
            while(true)
            {
                double tx=x==ex?double.PositiveInfinity:(sx>0?x+1-ax:ax-x)*ux;
                double ty=y==ey?double.PositiveInfinity:(sy>0?y+1-ay:ay-y)*uy;
                double next=Math.Min(1,Math.Min(tx,ty));
                int weight=Surface(x,y) switch { Ground.Hill=>140, Ground.Bank=>125, _=>100 };
                total+=(next-t)*weight;
                if(profile!=null && next>t) profile.Add((next-t)*length,weight);
                if(x==ex && y==ey) return (float)(total*.01);
                if(Math.Abs(tx-ty)<1e-9 && (Blocked(x+sx,y) || Blocked(x,y+sy)))
                    return float.PositiveInfinity;
                if(tx<=ty) x+=sx;
                if(ty<=tx) y+=sy;
                if(Blocked(x,y))return float.PositiveInfinity;
                t=next;
            }
        }

        // These arrays are immutable after dispatch. Cache only the transitions
        // between different speeds, without serializing derived path data.
        internal sealed class Profile
        {
            readonly List<(double Length,double Cost,int Weight)> runs=new();
            public double Total,Length;
            public void Add(double distance,int weight)
            {
                Length+=distance; Total+=distance*weight*.01;
                int last=runs.Count-1;
                if(last>=0 && runs[last].Weight==weight) runs[last]=(Length,Total,weight);
                else runs.Add((Length,Total,weight));
            }
            // Invert Progress for route corners, where the direction changes.
            // Between consecutive corners and weight changes motion is linear.
            internal double TimeAt(double fraction)
            {
                if(runs.Count<2)return fraction;
                double distance=fraction*Length;
                int lo=0,hi=runs.Count-1;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(runs[mid].Length<distance)lo=mid+1;else hi=mid;
                }
                var end=runs[lo];
                return (end.Cost-(end.Length-distance)*end.Weight*.01)/Total;
            }

            internal void AddChanges(List<double> times,long depart,long duration,double start,double end)
            {
                if(runs.Count<2)return;
                for(int i=0;i<runs.Count-1;i++)
                {
                    double t=depart+duration*(runs[i].Cost/Total);
                    if(t>=end)break;
                    if(t>start)times.Add(t);
                }
            }

            public float Progress(float time)
            {
                if(runs.Count<2 || time<=0 || time>=1) return time;
                double cost=time*Total;
                int lo=0,hi=runs.Count-1;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(runs[mid].Cost<cost)lo=mid+1;else hi=mid;
                }
                var end=runs[lo];
                return (float)((end.Length-(end.Cost-cost)*100/end.Weight)/Length);
            }
        }
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<float[],Profile> routes=new();
        Profile Measure(float[] path)
        {
            if(routes.TryGetValue(path,out var cached)) return cached;
            var profile=new Profile();
            for(int i=2;i<path.Length;i+=2)
                if(float.IsInfinity(Cost(path[i-2],path[i-1],path[i],path[i+1],profile)))
                {
                    profile.Total=double.PositiveInfinity;
                    break;
                }
            routes.Add(path,profile);
            return profile;
        }
        public double TravelDistance(float[] path) => Measure(path).Total;
        internal Profile Timing(float[] path)
        {
            if(travel==null || path==null)return null;
            var profile=Measure(path);
            // A saved pre-grading route keeps its original deadline and timing.
            return double.IsInfinity(profile.Total) || profile.Total<=0?null:profile;
        }
        public float Progress(float[] path,float time) =>
            time<=0 || time>=1?time:Timing(path)?.Progress(time)??time;
        public bool HasCrest(float x,float y)=>travel!=null && x>=0 && x<2400 && y>=0 && y<1600 &&
            (travel[(int)y*2400+(int)x]&128)!=0;
        public int Delta(int x,int y)=>BitConverter.ToInt16(data,4+2*(Math.Clamp(y,0,Rows-1)*Columns+Math.Clamp(x,0,Columns-1)));
        public float OffsetAt(float x,float y)
        {
            float u=x*.4f,v=y*.4f;int i=(int)u,j=(int)v;
            u-=i;v-=j;
            return (u+v<=1 ? Delta(i,j)*(1-u-v)+Delta(i+1,j)*u+Delta(i,j+1)*v :
                Delta(i+1,j+1)*(u+v-1)+Delta(i+1,j)*(1-v)+Delta(i,j+1)*(1-u))/512f;
        }
        public bool Test(int x,int y,bool water)
        {
            if((uint)x>=2400||(uint)y>=1600)return false;
            int bit=y*2400+x;
            return (data[Offset+(water?Plane:0)+(bit>>3)]&(1<<(bit&7)))!=0;
        }
    }
    public sealed partial class RealmState
    {
        [NonSerialized] private Plains _landscape;
        public Plains Landscape => _landscape;
        public void AttachLandscape(Plains plains) => _landscape=plains;
        public Plains ActiveTerrain => LivingWorld ? Landscape : null;
        public bool TerrainBlocked(float x,float y)=>ActiveTerrain!=null &&
            (x<0 || y<0 || ActiveTerrain.Blocked((int)x,(int)y));
        double TravelDistance(float[] path) => ActiveTerrain?.TravelDistance(path) ?? PathDistance(path);
        public bool Flooded(float x,float y)=>LivingWorld&&Landscape!=null&&Landscape.Test((int)x,(int)y,true);
        public bool ForeignObstacle(float x,float y)
        {
            if(!LivingWorld)return false;
            foreach(var f in Powers)
            {
                if(!f.Active||f==Local||Math.Abs(x-f.HomeX)>40||Math.Abs(y-f.HomeY)>40)continue;
                if(InsideWalls(x-f.HomeX,y-f.HomeY))return true;
                if(f.Town!=null)foreach(var b in f.Town)
                    if(b.Health>0&&b.Kind!="trap"&&b.Kind!="gate"&&Math.Max(Math.Abs(x-b.X),Math.Abs(y-b.Y))<BuildingRadius(b.Kind))return true;
            }
            return false;
        }
    }
}
