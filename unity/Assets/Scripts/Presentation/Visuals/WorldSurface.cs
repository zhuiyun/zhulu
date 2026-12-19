using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Zhulu.Presentation
{
    // ZBL1. Blender exports the same triangles used for ground picking. Only
    // the uniform terrain topology is implicit. No Unity objects on the worker.
    internal sealed partial class WorldArt
    {
        const int FineX=Columns*2, FineY=Rows*2, FineRow=FineX+1, HaloRow=FineX+3;
        float Pitch => Step*.5f;
        internal int DetailFaces
        {
            get
            {
                int n=0;
                foreach(var tile in _tiles)
                    if(tile!=null && tile.Root.activeSelf) n+=tile.DetailFaces;
                return n;
            }
        }

        sealed class Part
        {
            public string Name;
            public Vector3[] Vertices,Normals;
            public int[] Faces;
            public Color32[] Colors;
            public Vector2[] Uv,Depth;
        }

        sealed class Relief
        {
            public readonly short[] Bed=new short[HaloRow*(FineY+3)];
            public readonly Queue<Part> Parts=new Queue<Part>();
            public RoadSurface Road,Decks;
            public byte[] Ground;
            public PropGroup[] Groups;
        }

        // Accelerate unit footprints and route ribbons with a small spatial
        // index into the baked road deck, including all junctions and ramps.
        sealed class RoadSurface
        {
            const int Across=48, Down=32;
            readonly List<int>[] _bins=new List<int>[Across*Down];
            readonly Vector3[] _points;
            readonly ushort[] _indices;
            readonly float _x,_y,_step;

            public RoadSurface(Vector3[] points,int faces,float x,float y,float step)
            {
                _points=points; _indices=new ushort[faces*3];
                _x=x; _y=y; _step=step;
            }
            int Col(float x)=>Math.Clamp((int)((x-_x)/_step),0,Across-1);
            int Row(float z)=>Math.Clamp((int)((-z-_y)/_step),0,Down-1);

            public void Add(int i,ushort ia,ushort ib,ushort ic)
            {
                int t=i*3;
                _indices[t]=ia; _indices[t+1]=ib; _indices[t+2]=ic;
                var a=_points[ia];var b=_points[ib];var c=_points[ic];
                int left=Col(Math.Min(a.x,Math.Min(b.x,c.x)));
                int right=Col(Math.Max(a.x,Math.Max(b.x,c.x)));
                int top=Row(Math.Max(a.z,Math.Max(b.z,c.z)));
                int bottom=Row(Math.Min(a.z,Math.Min(b.z,c.z)));
                for(int y=top;y<=bottom;y++)
                    for(int x=left;x<=right;x++)
                        (_bins[y*Across+x]??=new List<int>()).Add(t);
            }

            public float Sample(float x,float z,float y)
            {
                var bin=_bins[Row(z)*Across+Col(x)];
                if(bin==null) return y;
                foreach(int t in bin)
                {
                    var a=_points[_indices[t]];
                    var b=_points[_indices[t+1]]-a;
                    var c=_points[_indices[t+2]]-a;
                    float determinant=b.x*c.z-b.z*c.x;
                    if(Math.Abs(determinant)<1e-7f) continue;
                    float u=((x-a.x)*c.z-(z-a.z)*c.x)/determinant;
                    if(u<-.0001f || u>1.0001f) continue;
                    float v=(b.x*(z-a.z)-b.z*(x-a.x))/determinant;
                    if(v>=-.0001f && u+v<=1.0001f)
                        y=Math.Max(y,a.y+u*b.y+v*c.y);
                }
                return y;
            }
        }

        internal float WalkingHeight(float x,float z,float fallback)
        {
            float ground=Height(x,z,fallback);
            if (!ReadyAt(x,z)) return ground;
            float road=_tiles[Cell(x,z)].Relief.Road.Sample(x,-z,ground);
            if (AvenueVisible && Math.Abs(x-_capitalX)<1.36f && z-_capitalY>=5.29f && z-_capitalY<=_avenueLength)
                road=Math.Max(road,ground+.116f);
            return road;
        }

        static float SampleBed(short[] bed,float u,float v)
        {
            u=Math.Clamp(u,0,FineX);v=Math.Clamp(v,0,FineY);
            int i=Math.Min((int)u,FineX-1),j=Math.Min((int)v,FineY-1);
            u-=i;v-=j;
            int k=(j+1)*HaloRow+i+1;
            return (u+v<=1 ? bed[k]*(1-u-v)+bed[k+1]*u+bed[k+HaloRow]*v :
                bed[k+HaloRow+1]*(u+v-1)+bed[k+1]*(1-v)+bed[k+HaloRow]*(1-u))/512f;
        }

        float FloorAt(Tile t,float x,float y) => SampleBed(t.Relief.Bed,x/Pitch,y/Pitch);

        static readonly string[] Layers={"水面","河滩与岸坡","驿道与车辙","岩层与碎石","草木"};
        static Relief DecodeRelief(byte[] data,int world,int tile,float scale)
        {
            using var r=Open(data,"ZBL1");
            if(r.ReadByte()!=world || r.ReadByte()!=tile) throw new InvalidDataException("地貌块序号错误");
            var result=new Relief();
            for(int i=0;i<result.Bed.Length;i++) result.Bed[i]=r.ReadInt16();
            float x0=tile%4*300*scale,y0=tile/4*200*scale;
            for(int layer=0;layer<Layers.Length;layer++)
            {
                int n=r.ReadInt32(),faces=r.ReadInt32();
                if(n<=0 || n>65535 || faces<=0 || faces>120000) throw new InvalidDataException("地貌网格超限");
                bool water=layer==0;
                var vertices=new Vector3[n];
                var uv=water?new Vector2[n]:null;
                var depth=water?new Vector2[n]:null;
                for(int j=0;j<n;j++)
                {
                    float x=(r.ReadUInt16()-2000)/200f,y=(r.ReadUInt16()-2000)/200f;
                    vertices[j]=new Vector3(x0+x*scale,r.ReadInt16()/512f,-y0-y*scale);
                    if(!water) continue;
                    uv[j]=new Vector2((16+x*1.28f)/416,1-(16+y*1.28f)/288);
                    depth[j]=new Vector2(-SampleBed(result.Bed,x/1.25f,y/1.25f),0);
                }
                if(layer==2) result.Road=new RoadSurface(vertices,faces,x0,y0,6.25f*scale);
                // Share campaign road vertices so the rut and shoulder tones
                // interpolate across the lane. Keep the original collision triangles.
                if(layer==2 && scale==2 && n<65535)
                {
                    var road=new Part{Name=Layers[layer]+" "+tile,Vertices=vertices,
                        Faces=new int[faces*3],Colors=new Color32[n]};
                    var sums=new Vector4[n];
                    for(int j=0;j<faces;j++)
                    {
                        ushort a=r.ReadUInt16(),b=r.ReadUInt16(),c=r.ReadUInt16();
                        if(a>=n || b>=n || c>=n) throw new InvalidDataException("道路索引越界");
                        var tint=new Vector4(r.ReadByte(),r.ReadByte(),r.ReadByte(),1);
                        sums[a]+=tint; sums[b]+=tint; sums[c]+=tint;
                        result.Road.Add(j,a,b,c);
                        road.Faces[3*j]=a; road.Faces[3*j+1]=c; road.Faces[3*j+2]=b;
                    }
                    for(int j=0;j<n;j++)
                    {
                        var c=sums[j]/Math.Max(1f,sums[j].w);
                        road.Colors[j]=new Color32((byte)c.x,(byte)c.y,(byte)c.z,255);
                    }
                    SplitRoads(result,road,x0,y0);
                    continue;
                }
                // Split only flat-colored layers. Keep the water vertices welded
                // to preserve smooth normals and the crests at the wet margin.
                int batch=water ? faces : 20000;
                for(int start=0;start<faces;start+=batch)
                {
                    int count=Math.Min(faces-start,batch)*3;
                    var part=new Part {Name=Layers[layer]+" "+tile, Faces=new int[count],
                        Vertices=water ? vertices : new Vector3[count],
                        Colors=water ? null : new Color32[count],Uv=uv,Depth=depth};
                    for(int j=0;j<count;j+=3)
                    {
                        ushort a=r.ReadUInt16(),b=r.ReadUInt16(),c=r.ReadUInt16();
                        if(a>=n || b>=n || c>=n) throw new InvalidDataException("地貌索引越界");
                        var color=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),255);
                        // Swapping Blender Y and Z reverses handedness.
                        if(water)
                        {
                            part.Faces[j]=a;part.Faces[j+1]=c;part.Faces[j+2]=b;
                            continue;
                        }
                        if(layer==2) result.Road.Add(start+j/3,a,b,c);
                        part.Vertices[j]=vertices[a];part.Vertices[j+1]=vertices[c];part.Vertices[j+2]=vertices[b];
                        part.Colors[j]=part.Colors[j+1]=part.Colors[j+2]=color;
                        part.Faces[j]=j;part.Faces[j+1]=j+1;part.Faces[j+2]=j+2;
                    }
                    result.Parts.Enqueue(part);
                }
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("地貌包长度不符");
            return result;
        }

        // Compute normals on the welded surface first. Vertices shared by two
        // renderers must retain exactly the same lighting at a culling boundary.
        static void SplitRoads(Relief result,Part road,float x0,float y0)
        {
            const int cols=4,rows=3;
            var pos=road.Vertices;
            var normal=new Vector3[pos.Length];
            var bins=new List<int>[cols*rows];
            var f=road.Faces;
            for(int j=0;j<f.Length;j+=3)
            {
                int a=f[j],b=f[j+1],c=f[j+2];
                var p=pos[a];var u=pos[b]-p;var v=pos[c]-p;
                var cross=new Vector3(u.y*v.z-u.z*v.y,u.z*v.x-u.x*v.z,u.x*v.y-u.y*v.x);
                normal[a]+=cross;normal[b]+=cross;normal[c]+=cross;
                int x=Math.Clamp((int)((p.x-x0)*cols/600),0,cols-1);
                int y=Math.Clamp((int)((-p.z-y0)*rows/400),0,rows-1);
                (bins[x+cols*y]??=new List<int>()).Add(j);
            }
            for(int i=0;i<normal.Length;i++)
            {
                var v=normal[i];
                float d=(float)Math.Sqrt(v.x*v.x+v.y*v.y+v.z*v.z);
                normal[i]=d>1e-9f ? v*(1/d) : Vector3.up;
            }
            var index=new int[pos.Length];
            var used=new int[pos.Length];
            for(int k=0;k<bins.Length;k++)
            {
                var bin=bins[k];
                if(bin==null) continue;
                var faces=new int[3*bin.Count];
                int n=0,at=0;
                foreach(int j in bin)
                for(int t=j;t<j+3;t++)
                {
                    int source=f[t];
                    if(index[source]==0)
                    {
                        used[n]=source;
                        index[source]=++n;
                    }
                    faces[at++]=index[source]-1;
                }
                var part=new Part{Name=road.Name+"."+k,Faces=faces,Vertices=new Vector3[n],
                    Normals=new Vector3[n],Colors=new Color32[n]};
                for(int j=0;j<n;j++)
                {
                    int source=used[j];
                    part.Vertices[j]=pos[source];
                    part.Normals[j]=normal[source];
                    part.Colors[j]=road.Colors[source];
                    index[source]=0;
                }
                result.Parts.Enqueue(part);
            }
        }

        // A single, reusable mesh follows the camera. World-cell seeds keep the
        // same clump in place as neighbouring cells enter and leave the view.
        Mesh _grassMesh;
        GameObject _grassObject;
        readonly LandscapeDetail _garden=new LandscapeDetail();
        RectInt _grassWindow;
        int _grassTiles, _gardenSignature;
        Vector3 _grassCapital;
        readonly List<Vector2> _plots=new List<Vector2>(64);
        int _plotSignature;
        bool _campVisible;
        void CampWalk()
        {
            if(!_campVisible || _home==null || !ReadyAt(_home.X,_home.Y)) return;
            float x=_home.X,y=_home.Y+2.10f;
            if(x<_view.xMin-8 || x>_view.xMax+8 || y<_view.yMin-8 || y>_view.yMax+8)return;
            // Look for the nearest public path in front of the camp door.
            float best=40,tx=0,ty=0;
            for(int j=0;j<=12;j++)
            for(int i=-12;i<=12;i++)
            {
                float a=x+i*.5f,b=y+j*.5f,d=(i*i+j*j)*.25f;
                if(d>=best || a<0 || b<0 || a>=4*Width || b>=4*Depth || !ReadyAt(a,b)) continue;
                if(_tiles[Cell(a,b)].Relief.Road.Sample(a,-b,-100)<-99) continue;
                best=d;tx=a;ty=b;
            }
            if(best<1 || best>=40) return;
            int steps=(int)Math.Ceiling(Math.Sqrt(best)/.49);
            for(int j=2;j<steps;j++)
            {
                float a=x+(tx-x)*j/steps,b=y+(ty-y)*j/steps;
                float h=Height(a,b,0);
                if(h<.2f || Math.Abs(h-Height(x,y,0))>.15f || WalkingHeight(a,b,h)>h+.015f) break;
                _garden.Paver(new Vector3(a,h,-b),.46f,LandscapeDetail.Hash(j,0));
            }
        }

        internal void PrepareGardens(List<Zhulu.Simulation.WorldBuilding> buildings,bool camp)
        {
            if(!Campaign) return;
            _plots.Clear();
            _campVisible=camp;
            _plotSignature=camp?19:17;
            void Include(int x,int y)
            {
                if(x<_view.xMin-16 || x>_view.xMax+16 || y<_view.yMin-16 || y>_view.yMax+32) return;
                _plots.Add(new Vector2(x,y));
                _plotSignature=unchecked(_plotSignature*31+x+y*2400);
            }
            if(camp && _home!=null) Include(_home.X,_home.Y);
            if(buildings!=null)
                foreach(var b in buildings) if(b.Kind!="base" && b.ClearDue==0) Include(b.X,b.Y);
        }

        void UpdateMeadow()
        {
            if(_scale<7 || !Detailed)
            {
                if(_grassObject!=null) _grassObject.SetActive(false);
                return;
            }
            int ready=0;
            for(int i=0;i<TileCount;i++)
                if((_desired&(1<<i))!=0 && _tiles[i]!=null && _tiles[i].Root.activeSelf) ready|=1<<i;
            int cx=Mathf.FloorToInt(_view.center.x/8)*8, cy=Mathf.FloorToInt(_view.center.y/8)*8;
            int rx=Mathf.Min(132,Mathf.CeilToInt(_view.width/16)*8+12);
            int ry=Mathf.Min(84,Mathf.CeilToInt(_view.height/16)*8+16);
            var window=new RectInt(cx-rx,cy-ry,rx*2,ry*2);
            var capital=CapitalBuilt ? new Vector3(_capitalX,_capitalY,_avenueLength) : Vector3.zero;
            bool compact=_scale<16;
            int signature=unchecked(_plotSignature*2+(compact?1:0));
            if(_grassObject!=null)
            {
                _grassObject.SetActive(true);
                if(_grassWindow.Equals(window) && ready==_grassTiles && _grassCapital==capital &&
                    _gardenSignature==signature) return;
            }
            else
            {
                _grassMesh=new Mesh{name="野花、芦苇、卵石与屋前石径"};
                _grassMesh.MarkDynamic();
                _grassObject=Place(_root,_grassMesh,_detailMaterial);
                _permanent.Add(_grassMesh);
                _permanent.Add(_grassObject);
            }
            _grassWindow=window; _grassTiles=ready; _grassCapital=capital; _gardenSignature=signature;
            _garden.Clear();
            CampWalk();
            foreach(var p in _plots)
            {
                if(_garden.Points.Count>8000) break;
                if(_campVisible && _home!=null && p.x==_home.X && p.y==_home.Y)
                {
                    for(int k=0;k<18;k++)
                    {
                        float gx=p.x+(k%2==0?-1:1)*(2.14f+(k%3)*.16f),gy=p.y-1.25f+(k/2)*.42f;
                        if(gy>p.y+1.59f || !ReadyAt(gx,gy) || gx<0 || gy<0 || gx>=4*Width || gy>=4*Depth) continue;
                        float bed=Height(gx,gy,0);
                        if(bed>.18f && WalkingHeight(gx,gy,bed)<=bed+.01f)
                            _garden.Cluster(new Vector3(gx,bed-.012f,-gy),LandscapeDetail.Hash(k,781),false,false,false);
                    }
                }
                for(int j=0;j<3;j++)
                for(int i=-1;i<=1;i++)
                {
                    float x=p.x+i*.47f,y=p.y+1.06f+j*.47f;
                    if(!ReadyAt(x,y) || x<0 || y<0 || x>=4*Width || y>=4*Depth) continue;
                    float h=Height(x,y,0);
                    if(h<.14f || Math.Abs(Height(x+.35f,y,h)-h)>.06f ||
                        Math.Abs(Height(x,y+.35f,h)-h)>.06f || WalkingHeight(x,y,h)>h+.01f) continue;
                    _garden.Paver(new Vector3(x,h,-y),.47f,LandscapeDetail.Hash(i,j));
                }
            }
            // Bound both sampling work and the 16-bit mesh, even on wide tablets.
            int step=compact ? 2 : 1;
            int cells=window.width*window.height/(step*step);
            int threshold=Math.Min(580,(compact?2500:1440)*1024/Math.Max(cells,1));
            for(int j=window.yMin;j<window.yMax;j+=step)
            for(int i=window.xMin;i<window.xMax;i+=step)
            {
                uint seed=LandscapeDetail.Hash(i,j);
                if(((seed>>6)&1023)>=threshold || _garden.Points.Count>64000) continue;
                float x=i+((seed>>16)&255)*.0039f, y=j+((seed>>24)&255)*.0039f;
                if(x<0 || y<0 || x>=4*Width || y>=4*Depth) continue;
                int id=Cell(x,y);
                if((ready&(1<<id))==0) continue;
                if(CapitalBuilt && Math.Abs(x-_capitalX)<5.6f && y>_capitalY-5 &&
                    y<_capitalY+Math.Max(11f,_avenueLength) && (y<_capitalY+6.2f || Math.Abs(x-_capitalX)<2.1f)) continue;
                bool clear=true;
                foreach(var plot in _plots)
                    if(Math.Abs(x-plot.x)<1.15f && y>plot.y-1.1f && y<plot.y+2.28f) { clear=false;break; }
                if(!clear || (_campVisible && _home!=null && Math.Abs(x-_home.X)<3.75f &&
                    y>_home.Y+1.68f && y<_home.Y+2.52f)) continue;
                var tile=_tiles[id];
                float u=x-id%4*Width,v=y-id/4*Depth;
                float h=FloorAt(tile,u,v);
                if(h<-.025f || h>12 || tile.Relief.Road.Sample(x,-y,-100)>-99 || Height(x,y,h)>h+.02f) continue;
                float grade=Math.Max(Math.Abs(FloorAt(tile,u+.5f,v)-h),Math.Abs(FloorAt(tile,u,v+.5f)-h));
                if(grade>.34f) continue;
                bool shore=h<.38f,slope=grade>.115f || h>6;
                // Cluster wildflowers into patches, leaving open paths through the meadow.
                if(!shore && !slope && (LandscapeDetail.Hash(i>>2,j>>2)&7)<3 && (seed&3)!=0) continue;
                _garden.Cluster(new Vector3(x,h-.018f,-y),seed,shore,slope,compact);
            }
            _grassMesh.Clear();
            if(_garden.Points.Count==0) return;
            _grassMesh.SetVertices(_garden.Points);
            _grassMesh.SetColors(_garden.Colors);
            _grassMesh.SetTriangles(_garden.Faces,0);
            _grassMesh.RecalculateNormals();
        }

        void UploadPart(Tile tile,Material material)
        {
            var part=tile.Relief.Parts.Dequeue();
            var m=new Mesh {name=part.Name};
            tile.Assets.Add(m);
            m.vertices=part.Vertices;
            if(part.Colors!=null) m.colors32=part.Colors;
            if(part.Uv!=null) { m.uv=part.Uv; m.uv2=part.Depth; }
            m.triangles=part.Faces;
            if(part.Normals!=null) m.normals=part.Normals;
            else m.RecalculateNormals();
            m.UploadMeshData(true);
            if (Campaign && part.Name.StartsWith("驿道",StringComparison.Ordinal)) material=_roadPaint;
            Place(tile.Root.transform,m,material);
            tile.DetailFaces+=part.Faces.Length/3;
        }
    }
}
