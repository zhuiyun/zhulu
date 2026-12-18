using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldArt
    {
        const int FineX=Columns*2,FineY=Rows*2,FineRow=FineX+1;
        const float Pitch=Step*.5f;
        internal int DetailFaces
        {
            get
            {
                int n=0;
                foreach(var t in _tiles) if(t!=null && t.Root.activeSelf) n+=t.DetailFaces;
                return n;
            }
        }
        readonly List<Lane>[] _lanes=new List<Lane>[TileCount];
        struct Lane
        {
            public Vector2 A,B,SideA,SideB;
            public bool Trail;
        }

        // Only control points of this world's network are resident. The generated
        // road, rock and river meshes belong to the same cache entry as their land.
        void ReadRoads()
        {
            for(int i=0;i<TileCount;i++) _lanes[i]=new List<Lane>();
            var src=Resources.Load<TextAsset>(Folder+"Roads"+_world);
            if(src==null) throw new FileNotFoundException("地图道路数据缺失");
            byte[] bytes;
            try {bytes=src.bytes;} finally {Resources.UnloadAsset(src);}
            using var reader=Open(bytes,"ZWR1");
            if(reader.ReadByte()!=_world) throw new InvalidDataException("道路地图序号错误");
            int count=reader.ReadUInt16();
            for(int i=0;i<count;i++)
            {
                int x=reader.ReadUInt16(),y=reader.ReadUInt16(),n=reader.ReadUInt16();
                bool spur=x!=0 || y!=0;
                if(spur && (x!=_home.X || y!=_home.Y)) {reader.BaseStream.Position+=4*n;continue;}
                var path=new Vector2[n];
                for(int k=0;k<n;k++) path[k]=new Vector2(reader.ReadUInt16(),reader.ReadUInt16());
                Register(path,spur);
            }
            var xy=_home.ResourceXY;
            for(int j=0;xy!=null && j+1<xy.Length;j+=2)
            {
                var a=new Vector2(_home.X,_home.Y);
                var b=new Vector2(xy[j],xy[j+1]);
                var d=(b-a).normalized;
                var side=new Vector2(-d.y,d.x);
                var p=new Vector2[9];
                for(int k=0;k<9;k++)
                {
                    float t=k/8f;
                    p[k]=Vector2.Lerp(a,b,t)+side*(Mathf.Sin(t*Mathf.PI)*Vector2.Distance(a,b)*.062f);
                }
                Register(p,true);
            }
        }

        void Register(Vector2[] p,bool trail)
        {
            Vector2 Side(int k)
            {
                var a=k==0?p[1]-p[0]:p[k]-p[k-1];
                var b=k==p.Length-1?a:p[k+1]-p[k];
                var axis=(a.normalized+b.normalized).normalized;
                return new Vector2(-axis.y,axis.x)/Mathf.Max(.72f,Vector2.Dot(axis,a.normalized));
            }
            for(int j=1;j<p.Length;j++)
            {
                var a=p[j-1];var b=p[j];
                if((b-a).sqrMagnitude<.0001f) continue;
                var lane=new Lane {A=a,B=b,SideA=Side(j-1),SideB=Side(j),Trail=trail};
                var lo=Vector2.Min(a,b);var hi=Vector2.Max(a,b);
                for(int y=(int)(lo.y/Depth);y<=Mathf.Min(3,(int)(hi.y/Depth));y++)
                    for(int x=(int)(lo.x/Width);x<=Mathf.Min(3,(int)(hi.x/Width));x++)
                        _lanes[y*4+x].Add(lane);
            }
        }

        // World-space functions and the tile apron give shared edges the same
        // elevation on either side. Preserve the opening's graded foundations.
        float Elevation(short[] data,int id,int ix,int iz)
        {
            float h=SampleGround(data,ix*.5f,iz*.5f);
            float x=id%4*Width+ix*Pitch, z=id/4*Depth+iz*Pitch;
            float dx=x-_home.X,dz=z-_home.Y,unit=Scale/_worldUnit;
            if(dx*dx+dz*dz<unit*unit*196) return h;
            float breakup=Mathf.PerlinNoise(x*.18f,z*.18f)-.5f;
            if(h<0) return h*(1.45f+.27f*breakup);
            float cliff=Mathf.SmoothStep(0,1,Mathf.InverseLerp(7,18,h));
            float shelf=h/2.85f,frac=shelf-Mathf.Floor(shelf);
            float step=(Mathf.SmoothStep(0,1,frac)-frac)*2.85f;
            return h+cliff*(step+.74f*breakup)+Mathf.Min(1,h)*.085f*breakup;
        }

        static float FloorAt(Tile tile,float x,float z)
        {
            x=Mathf.Clamp(x/Pitch,0,FineX);
            z=Mathf.Clamp(z/Pitch,0,FineY);
            int ix=Mathf.Min((int)x,FineX-1),iz=Mathf.Min((int)z,FineY-1);
            float u=x-ix,v=z-iz;
            int i=ix+iz*FineRow;
            var h=tile.Surface;
            return u+v<=1 ? h[i]*(1-u-v)+h[i+1]*u+h[i+FineRow]*v :
                h[i+FineRow+1]*(u+v-1)+h[i+1]*(1-v)+h[i+FineRow]*(1-u);
        }

        // Sample a road section across the apron with the same diagonal on
        // both tiles. The complete section belongs to exactly one tile.
        float Apron(Tile tile,int id,float x,float z)
        {
            if(x>=0 && z>=0 && x<=Width && z<=Depth) return FloorAt(tile,x,z);
            float gx=x/Pitch,gz=z/Pitch;
            int i=Mathf.FloorToInt(gx),j=Mathf.FloorToInt(gz);
            float u=gx-i,v=gz-j;
            var h=tile.Heights;
            float b=Elevation(h,id,i+1,j),c=Elevation(h,id,i,j+1);
            return u+v<=1 ? Elevation(h,id,i,j)*(1-u-v)+b*u+c*v :
                Elevation(h,id,i+1,j+1)*(u+v-1)+b*(1-v)+c*(1-u);
        }

        internal float WalkingHeight(float x,float z,float fallback)
        {
            float h=Height(x,z,fallback);
            if(h<.09f || !ReadyAt(x,z)) return h;
            float raise=0,unit=Scale/_worldUnit;
            var point=new Vector2(x,z);
            foreach(var lane in _lanes[Cell(x,z)])
            {
                var d=lane.B-lane.A;
                float t=Mathf.Clamp01(Vector2.Dot(point-lane.A,d)/d.sqrMagnitude);
                var center=lane.A+t*d;
                float width=lane.Trail ? unit*.66f : .58f+.28f*unit;
                float sq=(point-center).sqrMagnitude;
                if(sq>width*width*1.22f) continue;
                float f=Mathf.Sqrt(sq)/(width*(.93f+.17f*Mathf.PerlinNoise(center.x*.32f,center.y*.32f)));
                for(int j=5;j<LaneX.Length;j++)
                {
                    if(f>LaneX[j]) continue;
                    float u=Mathf.InverseLerp(LaneX[j-1],LaneX[j],f);
                    raise=Mathf.Max(raise,width*Mathf.Lerp(LaneY[j-1],LaneY[j],u)+(lane.Trail?0:.012f));
                    break;
                }
            }
            return h+raise;
        }

        sealed class DetailBatch
        {
            readonly Tile _tile;
            readonly Material _material;
            readonly string _name;
            readonly List<Vector3> _v=new List<Vector3>(8192);
            readonly List<Color32> _c=new List<Color32>(8192);
            readonly List<int> _t=new List<int>(12288);
            public DetailBatch(Tile tile,Material material,string name)
            { _tile=tile;_material=material;_name=name; }
            public void Triangle(Vector3 a,Vector3 b,Vector3 c,Color32 tint)
            {
                if(_v.Count>=59998) Flush();
                int i=_v.Count;
                _v.Add(a);_v.Add(b);_v.Add(c);
                _c.Add(tint);_c.Add(tint);_c.Add(tint);
                _t.Add(i);_t.Add(i+1);_t.Add(i+2);
            }
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 tint)
            {
                if(_v.Count>=59997) Flush();
                int i=_v.Count;
                _v.Add(a);_v.Add(b);_v.Add(c);_v.Add(d);
                for(int j=0;j<4;j++) _c.Add(tint);
                _t.Add(i);_t.Add(i+1);_t.Add(i+2);_t.Add(i);_t.Add(i+2);_t.Add(i+3);
            }
            public void Flush()
            {
                if(_v.Count==0) return;
                _tile.DetailFaces+=_t.Count/3;
                var m=new Mesh {name=_name};
                _tile.Assets.Add(m);
                m.SetVertices(_v);m.SetColors(_c);m.SetTriangles(_t,0);
                m.RecalculateNormals();m.UploadMeshData(true);
                Place(_tile.Root.transform,m,_material);
                _v.Clear();_c.Clear();_t.Clear();
            }
        }

        // A crowned section with two compressed wheel tracks and cut shoulders.
        static readonly float[] LaneX={-1,-.77f,-.48f,-.32f,0,.32f,.48f,.77f,1};
        static readonly float[] LaneY={-.03f,.055f,.078f,.052f,.10f,.052f,.078f,.055f,-.03f};
        void Roads(Tile tile,int id)
        {
            var batch=new DetailBatch(tile,_meadow,"驿道与车辙 "+id);
            var left=new Vector3[LaneX.Length];
            var right=new Vector3[left.Length];
            float x0=id%4*Width,z0=id/4*Depth;
            float unit=Scale/_worldUnit;
            float half=.58f+.28f*unit;
            // Clip sloping sections along the two grid axes and the actual
            // terrain diagonal. Interpolate only the road thickness across a
            // cut, then resample the new vertex from the supporting triangle.
            // Reuse the scratch polygons for all sections of this tile.
            var polys=new Vector3[13][];
            for(int j=0;j<polys.Length;j++) polys[j]=new Vector3[16];
            float Bed(Vector3 v)=>Apron(tile,id,v.x-x0,-v.z-z0);
            Vector3 Lift(Vector3 v) {v.y+=Bed(v);return v;}
            float Axis(Vector3 v,int plane)=>plane==0?v.x:plane==1?-v.z:v.x-v.z;
            void Split(int depth,int count,int plane,Color32 color)
            {
                var p=polys[depth];
                for(;plane<3 && depth<12;plane++)
                {
                    float lo=Axis(p[0],plane),hi=lo;
                    for(int i=1;i<count;i++)
                    {
                        float v=Axis(p[i],plane);
                        lo=Mathf.Min(lo,v);hi=Mathf.Max(hi,v);
                    }
                    float cut=(Mathf.Floor((lo+.001f)/Pitch)+1)*Pitch;
                    if(hi<=cut+.001f) continue;
                    for(int side=-1;side<=1;side+=2)
                    {
                        var dst=polys[depth+1];
                        int n=0;
                        Vector3 prev=p[count-1];float d=(Axis(prev,plane)-cut)*side;
                        for(int i=0;i<count;i++)
                        {
                            float e=(Axis(p[i],plane)-cut)*side;
                            if((d<0 && e>0)||(d>0 && e<0)) dst[n++]=Vector3.Lerp(prev,p[i],d/(d-e));
                            if(e>=0) dst[n++]=p[i];
                            prev=p[i];d=e;
                        }
                        if(n>=3) Split(depth+1,n,plane,color);
                    }
                    return;
                }
                var a=Lift(p[0]);var b=Lift(p[1]);
                for(int i=2;i<count;i++)
                {
                    var c=Lift(p[i]);
                    batch.Triangle(a,b,c,color);
                    b=c;
                }
            }
            void Pave(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 color)
            {
                // Straight inclines need no subdivision. Split only at changes
                // in grade large enough to bury a rut or suspend a shoulder.
                bool Fits(Vector3 point)
                {
                    float gap=point.y-Bed(point);
                    return gap>-.024f && gap<.14f*unit+.016f;
                }
                if(Fits((a+c)*.5f) && Fits((a+b+c)*(1f/3)) && Fits((a+c+d)*(1f/3)))
                { batch.Quad(a,b,c,d,color);return; }
                var p=polys[0];
                p[0]=a;p[1]=b;p[2]=c;p[3]=d;
                for(int j=0;j<4;j++) p[j].y-=Bed(p[j]);
                Split(0,4,0,color);
            }
            foreach(var lane in _lanes[id])
            {
                int n=Mathf.CeilToInt(Vector2.Distance(lane.A,lane.B)/1.18f);
                float width=lane.Trail ? unit*.66f : half;
                bool Section(int j,Vector3[] dst)
                {
                    float t=(float)j/n;
                    var center=Vector2.Lerp(lane.A,lane.B,t);
                    var axis=Vector2.Lerp(lane.SideA,lane.SideB,t);
                    float w=width*(.93f+.17f*Mathf.PerlinNoise(center.x*.32f,center.y*.32f));
                    float baseY=Apron(tile,id,center.x-x0,center.y-z0);
                    if(baseY<.09f) return false;
                    for(int k=0;k<dst.Length;k++)
                    {
                        var v=center+axis*(LaneX[k]*w);
                        float x=v.x-x0,z=v.y-z0;
                        float h=Apron(tile,id,x,z);
                        dst[k]=new Vector3(v.x,h+LaneY[k]*width+(lane.Trail?0:.012f),-v.y);
                    }
                    return true;
                }
                bool prior=Section(0,left);
                for(int j=1;j<=n;j++)
                {
                    bool next=Section(j,right);
                    var mid=Vector2.Lerp(lane.A,lane.B,(j-.5f)/n);
                    if(next && prior && Cell(mid.x,mid.y)==id)
                    {
                        for(int k=0;k<left.Length-1;k++)
                        {
                            var color=k==0 || k==7 ? new Color32(142,109,70,255) :
                                k==2 || k==5 ? new Color32(174,132,84,255) :
                                lane.Trail ? new Color32(211,168,107,255) : new Color32(200,161,112,255);
                            Pave(left[k],left[k+1],right[k+1],right[k],color);
                        }
                    }
                    var tmp=left;left=right;right=tmp;prior=next;
                }
            }
            batch.Flush();
        }

        // Intersect the actual terrain triangles with the shoreline rather than
        // placing a chain of decals. The sloping bands follow the wet/dry line.
        void BanksAndCliffs(Tile tile,int id)
        {
            var strips=new DetailBatch(tile,_meadow,"河滩与岸坡 "+id);
            var stones=new DetailBatch(tile,_meadow,"岩层与碎石 "+id);
            float x0=id%4*Width,z0=id/4*Depth;
            float unit=Scale/_worldUnit;
            var rng=new System.Random(47291+id+_world*91);
            float Rand()=>(float)rng.NextDouble();
            var sand=_world==1?new Color32(222,188,128,255):new Color32(199,181,130,255);
            var mud=new Color32(123,121,99,255);
            var dark=new Color32(76,80,78,255);
            var light=_world==1?new Color32(190,142,95,255):new Color32(153,159,145,255);
            var ring=new Vector3[6];
            void Boulder(Vector3 p,float radius,float height)
            {
                float start=Rand()*6.28f;
                for(int j=0;j<6;j++)
                {
                    float t=start+j*1.0472f;
                    ring[j]=new Vector3(Mathf.Cos(t),0,Mathf.Sin(t)*.81f)*radius*(.76f+Rand()*.4f);
                }
                var cap=p+Vector3.up*height;
                var ledge=p+Vector3.up*(height*.61f);
                var foot=p-Vector3.up*Mathf.Max(radius*.67f,.14f);
                var tone=Color32.Lerp(dark,light,.35f+Rand()*.53f);
                for(int j=0;j<6;j++)
                {
                    var a=ring[j];var b=ring[(j+1)%6];
                    stones.Quad(foot+a,ledge+a*.93f,ledge+b*.93f,foot+b,tone);
                    stones.Quad(ledge+a*.93f,cap+a*.54f,cap+b*.54f,ledge+b*.93f,light);
                }
                stones.Quad(cap+ring[0]*.54f,cap+ring[5]*.54f,cap+ring[4]*.54f,cap+ring[3]*.54f,light);
                stones.Quad(cap+ring[3]*.54f,cap+ring[2]*.54f,cap+ring[1]*.54f,cap+ring[0]*.54f,light);
            }
            Vector3 Vertex(int x,int z)=>new Vector3(x0+x*Pitch,tile.Surface[z*FineRow+x],-z0-z*Pitch);
            Vector3 Level(Vector3 a,Vector3 b,float h)=>Vector3.Lerp(a,b,(h-a.y)/(b.y-a.y));
            void Shore(Vector3 a,Vector3 b,Vector3 c)
            {
                if(a.y>b.y) {var t=a;a=b;b=t;}
                if(b.y>c.y) {var t=b;b=c;c=t;}
                if(a.y>b.y) {var t=a;a=b;b=t;}
                void Band(float low,float high,Color32 color)
                {
                    low=Mathf.Max(low,a.y); high=Mathf.Min(high,c.y);
                    if(high-low<.00001f) return;
                    void Part(float u,float v,Vector3 l,Vector3 r)
                    {
                        if(v-u<.00001f || r.y-l.y<.00001f) return;
                        var lift=Vector3.up*.035f;
                        var p=Level(a,c,u)+lift;var q=Level(a,c,v)+lift;
                        var s=Level(l,r,u)+lift;var t=Level(l,r,v)+lift;
                        if(Vector3.Cross(q-p,s-p).y+Vector3.Cross(t-q,s-q).y>=0)
                            strips.Quad(p,q,t,s,color);
                        else strips.Quad(s,t,q,p,color);
                    }
                    Part(low,Mathf.Min(high,b.y),a,b);
                    Part(Mathf.Max(low,b.y),high,b,c);
                }
                Band(-.09f,.075f,mud);
                Band(.075f,.25f,sand);
            }
            for(int z=0;z<FineY;z++) for(int x=0;x<FineX;x++)
            {
                var a=Vertex(x,z);var b=Vertex(x+1,z);
                var c=Vertex(x,z+1);var d=Vertex(x+1,z+1);
                float lo=Mathf.Min(Mathf.Min(a.y,b.y),Mathf.Min(c.y,d.y));
                float hi=Mathf.Max(Mathf.Max(a.y,b.y),Mathf.Max(c.y,d.y));
                if(lo<.25f && hi>-.09f) { Shore(a,b,c);Shore(d,c,b); }
                float rise=hi-lo;
                bool bank=lo<.18f && hi>.03f;
                if(!bank && (rise<.86f || hi<3)) continue;
                if(Rand()>(bank?.083f:.054f)) continue;
                var p=(b+c)*.5f;
                var offset=new Vector2(p.x-_home.X,-p.z-_home.Y);
                if(offset.sqrMagnitude<unit*unit*225) continue;
                bool clear=true;
                var xy=_home.ResourceXY;
                for(int j=0;xy!=null && j+1<xy.Length;j+=2)
                {
                    var dir=new Vector2(xy[j]-_home.X,xy[j+1]-_home.Y);
                    float t=Mathf.Clamp01(Vector2.Dot(offset,dir)/Mathf.Max(.01f,dir.sqrMagnitude));
                    if((offset-dir*t).sqrMagnitude<unit*unit*16) clear=false;
                }
                if(!clear) continue;
                foreach(var lane in _lanes[id])
                {
                    var delta=lane.B-lane.A;
                    var v=new Vector2(p.x,-p.z)-lane.A;
                    float t=Mathf.Clamp01(Vector2.Dot(v,delta)/delta.sqrMagnitude);
                    if((v-delta*t).sqrMagnitude<6.25f) {clear=false;break;}
                }
                if(!clear) continue;
                float size=bank ? .25f+Rand()*.46f : .54f+Rand()*1.12f;
                float height=bank ? size*.71f : Mathf.Min(2.88f,rise*.62f+size*.73f);
                Boulder(p,size,height);
                if(bank)
                {
                    var q=p+Vector3.right*size;
                    q.y=FloorAt(tile,q.x-x0,-q.z-z0);
                    Boulder(q,size*.47f,height*.65f);
                }
            }
            strips.Flush();stones.Flush();
        }
    }
}
