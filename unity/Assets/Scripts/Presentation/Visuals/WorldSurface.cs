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
            // Collision data is decoded before the road renderers reach the GPU.
            public int PendingRoads;
            // Keep the previous, continuous overview until this tile has both
            // banks and every road section. An abandoned queue retains the
            // existing ground/water fallback if a GPU upload fails.
            public bool WaitingForRoads => PendingRoads>0 && Parts.Count>0;
            public byte[] Ground;
            public float[] Land;
            public Part[] Patches;
            public PropGroup[] Groups;
        }

        // Accelerate unit footprints and route ribbons with a small spatial
        // index into the baked road deck, including all junctions and ramps.
        sealed class RoadSurface
        {
            const int Across=48, Down=32;
            readonly List<int>[] _bins;
            readonly int[] _rowStart;
            readonly ushort[] _cells;
            readonly Vector3[] _points;
            readonly ushort[] _indices;
            readonly float _x,_y,_step;

            public RoadSurface(Vector3[] points,int faces,float x,float y,float step,
                int[] rowStart=null,ushort[] cells=null)
            {
                _points=points; _indices=new ushort[faces*3];
                _x=x; _y=y; _step=step;
                _rowStart=rowStart; _cells=cells;
                if(cells==null) _bins=new List<int>[Across*Down];
            }
            int Col(float x)=>Math.Clamp((int)((x-_x)/_step),0,Across-1);
            int Row(float z)=>Math.Clamp((int)((-z-_y)/_step),0,Down-1);

            public void Add(int i,ushort ia,ushort ib,ushort ic)
            {
                int t=i*3;
                _indices[t]=ia; _indices[t+1]=ib; _indices[t+2]=ic;
                if(_cells!=null) return;
                var a=_points[ia];var b=_points[ib];var c=_points[ic];
                int left=Col(Math.Min(a.x,Math.Min(b.x,c.x)));
                int right=Col(Math.Max(a.x,Math.Max(b.x,c.x)));
                int top=Row(Math.Max(a.z,Math.Max(b.z,c.z)));
                int bottom=Row(Math.Min(a.z,Math.Min(b.z,c.z)));
                for(int y=top;y<=bottom;y++)
                    for(int x=left;x<=right;x++)
                        (_bins[y*Across+x]??=new List<int>()).Add(t);
            }

            float SampleFace(int t,float x,float z,float y)
            {
                var a=_points[_indices[t]];
                var b=_points[_indices[t+1]]-a;
                var c=_points[_indices[t+2]]-a;
                float determinant=b.x*c.z-b.z*c.x;
                if(Math.Abs(determinant)<1e-7f) return y;
                float u=((x-a.x)*c.z-(z-a.z)*c.x)/determinant;
                if(u<-.0001f || u>1.0001f) return y;
                float v=(b.x*(z-a.z)-b.z*(x-a.x))/determinant;
                return v>=-.0001f && u+v<=1.0001f ? Math.Max(y,a.y+u*b.y+v*c.y) : y;
            }

            public float Sample(float x,float z,float y)
            {
                if(_cells!=null)
                {
                    // GradeRoads emits at most four triangles per terrain cell.
                    int col=Math.Clamp((int)((x-_x)/_step),0,LandX-1);
                    int row=Math.Clamp((int)((-z-_y)/_step),0,LandY-1);
                    int k=row*(LandX+1)+col,first=_rowStart[row];
                    int end=first+_cells[k+1];
                    for(int t=first+_cells[k];t<end;t+=3) y=SampleFace(t,x,z,y);
                    return y;
                }
                // Arbitrary bridge decks and older roads can span many cells.
                var bin=_bins[Row(z)*Across+Col(x)];
                if(bin!=null) foreach(int t in bin) y=SampleFace(t,x,z,y);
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

        // Refine the authored triangles in the decoder, without changing saved
        // route nodes or the height of any original terrain vertex. One sample
        // beyond the tile is retained so adjacent tiles share normals as well.
        const int LandX=FineX*2, LandY=FineY*2, LandRow=LandX+3;
        const int PatchX=LandX/4, PatchY=LandY/4, PatchRow=PatchX+1;
        internal const float LandPitch=1.25f;
        static readonly int[] PatchFaces=MakePatchFaces();

        static int[] MakePatchFaces()
        {
            var f=new int[6*(PatchX*PatchY+2*(PatchX+PatchY))];
            int i=0;
            for(int y=0;y<PatchY;y++)
            for(int x=0;x<PatchX;x++)
            {
                int a=y*PatchRow+x;
                f[i++]=a; f[i++]=a+1; f[i++]=a+PatchRow;
                f[i++]=a+PatchRow; f[i++]=a+1; f[i++]=a+PatchRow+1;
            }
            int top=PatchRow*(PatchY+1),count=2*(PatchX+PatchY);
            for(int k=0;k<count;k++)
            {
                int next=(k+1)%count;
                int a=Rim(k),b=Rim(next);
                f[i++]=a; f[i++]=b; f[i++]=top+k;
                f[i++]=top+k; f[i++]=b; f[i++]=top+next;
            }
            return f;
        }

        static int Rim(int k)
        {
            if(k<PatchX) return k;
            k-=PatchX;
            if(k<PatchY) return k*PatchRow+PatchX;
            k-=PatchY;
            if(k<PatchX) return PatchY*PatchRow+PatchX-k;
            return (PatchY-(k-PatchX))*PatchRow;
        }

        static Vector3 LandNormal(float[] height,int b)
        {
            float dx=height[b-1]-height[b+1],dz=height[b+LandRow]-height[b-LandRow];
            float inv=1f/(float)Math.Sqrt(dx*dx+dz*dz+4*LandPitch*LandPitch);
            return new Vector3(dx,2*LandPitch,dz)*inv;
        }

        static void SculptLand(Relief r,int tile,byte[] roadField=null)
        {
            int ox=tile%4*LandX,oy=tile/4*LandY;
            var height=r.Land=new float[LandRow*(LandY+3)];
            var bed=r.Bed;
            for(int y=-1;y<=LandY+1;y++)
            for(int x=-1;x<=LandX+1;x++)
            {
                // Opposite endpoints on the original NE-SW diagonal.
                int a=((y>>1)+1)*HaloRow+(x>>1)+1;
                float left=bed[a+(x&1)]/512f,right=bed[a+(y&1)*HaloRow]/512f;
                float h=(left+right)*.5f;
                if(((x|y)&1)!=0)
                {
                    int u=ox+x,v=oy+y;
                    float grit=(LandscapeDetail.Hash(u,v)&1023)/1023f-.5f;
                    float fold=(LandscapeDetail.Hash(u>>2,v>>2)&255)/255f-.5f;
                    float cliff=Math.Clamp((Math.Abs(left-right)-.23f)*1.4f,0,1);
                    float bank=Math.Clamp(1-Math.Abs(h-.24f)*2,0,1);
                    // Keep the waterline and low-clearance roads stable. Steep
                    // slopes receive deeper cuts than level construction land.
                    float relief=.012f+.022f*bank+.14f*cliff;
                    float offset=(grit+.53f*fold)*relief;
                    if(roadField!=null && roadField[Math.Clamp(v,0,LandY*4)*(LandX*4+1)+Math.Clamp(u,0,LandX*4)]>0)
                        offset=0;
                    h+=Math.Clamp(offset,-Math.Abs(h)*.28f,Math.Min(.009f,Math.Abs(h)*.28f));
                }
                height[(y+1)*LandRow+x+1]=h;
            }
            r.Patches=new Part[16];
            for(int i=0;i<16;i++)
            {
                int x0=i%4*PatchX,y0=i/4*PatchY;
                const int top=PatchRow*(PatchY+1),count=top+2*(PatchX+PatchY);
                var part=r.Patches[i]=new Part{Name="山河地貌 "+tile+"."+i,
                    Vertices=new Vector3[count], Normals=new Vector3[count],
                    Colors=new Color32[count], Faces=PatchFaces};
                for(int j=0;j<=PatchY;j++)
                for(int k=0;k<=PatchX;k++)
                {
                    int x=x0+k,y=y0+j,n=j*PatchRow+k,b=(y+1)*LandRow+x+1;
                    part.Vertices[n]=new Vector3((ox+x)*LandPitch,height[b],-(oy+y)*LandPitch);
                    part.Normals[n]=LandNormal(height,b);
                    int src=(y/2*FineRow+x/2)*3;
                    int p=src+3*(x&1),q=src+3*FineRow*(y&1);
                    byte[] c=r.Ground;
                    int red=(c[p]+c[q])/2, green=(c[p+1]+c[q+1])/2, blue=(c[p+2]+c[q+2])/2;
                    // Cool yellow turf towards spring green. Fade to the
                    // original pigments on rock, sand and desaturated banks.
                    int turf=Math.Clamp(Math.Min(green-red+30,green-blue-35),0,48);
                    part.Colors[n]=new Color32((byte)Math.Max(0,red-turf*3/4),
                        (byte)(green-turf/6),(byte)(blue+turf/3),255);
                }
                for(int k=top;k<count;k++)
                {
                    int n=Rim(k-top);
                    var p=part.Vertices[n];
                    part.Vertices[k]=new Vector3(p.x,Math.Min(-3,p.y-.1f),p.z);
                    part.Normals[k]=part.Normals[n];
                    part.Colors[k]=part.Colors[n];
                }
            }
            r.Ground=null;
            if(roadField!=null) GradeRoads(r,tile,roadField);
        }

        float FloorAt(Tile t,float x,float y)
        {
            var land=t.Relief.Land;
            if(land==null) return SampleBed(t.Relief.Bed,x/Pitch,y/Pitch);
            float u=Math.Clamp(x/LandPitch,0,LandX),v=Math.Clamp(y/LandPitch,0,LandY);
            int i=Math.Min((int)u,LandX-1),j=Math.Min((int)v,LandY-1);
            int a=(j+1)*LandRow+i+1;
            u-=i;v-=j;
            return u+v<=1 ? land[a]*(1-u-v)+land[a+1]*u+land[a+LandRow]*v :
                land[a+LandRow+1]*(u+v-1)+land[a+1]*(1-v)+land[a+LandRow]*(1-u);
        }


        internal float CanopyFloor(float x,float y)
        {
            if(x<0 || y<0 || x>=4*Width || y>=4*Depth || !ReadyAt(x,y)) return -100;
            int id=Cell(x,y);
            return FloorAt(_tiles[id],x-id%4*Width,y-id/4*Depth);
        }

        static readonly string[] Layers={"水面","河滩与岸坡","驿道与车辙","岩层与碎石","草木"};
        static Relief DecodeRelief(byte[] data,int world,int tile,float scale,bool gradedRoads=false)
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
                if(layer==2 && gradedRoads)
                {
                    // Keep legacy courses for older maps. The living terrain
                    // builds its roads from the final shared surface instead.
                    r.BaseStream.Position+=6L*n+9L*faces;
                    continue;
                }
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
                // The old layer duplicates boulders and loose rubble. Keep the
                // underlying sculpted ridge and its new rounded prototypes.
                if(layer==3 && scale==2)
                {
                    if(r.ReadBytes(faces*9).Length!=faces*9) throw new EndOfStreamException();
                    continue;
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
                        road.Faces[3*j]=a; road.Faces[3*j+1]=c; road.Faces[3*j+2]=b;
                    }
                    for(int j=0;j<n;j++)
                    {
                        var c=sums[j]/Math.Max(1f,sums[j].w);
                        road.Colors[j]=new Color32((byte)c.x,(byte)c.y,(byte)c.z,255);
                    }
                    int before=result.Parts.Count;
                    SplitRoads(result,road,x0,y0);
                    result.PendingRoads=result.Parts.Count-before;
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
                    if(layer==2 && scale==2) result.PendingRoads++;
                    result.Parts.Enqueue(part);
                }
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("地貌包长度不符");
            return result;
        }

        // Clip the two triangles of each ground cell against the baked road
        // edge. Interpolate heights on the same diagonal as FloorAt. Canonical
        // edge order gives identical vertices on both sides of a tile border.
        static void GradeRoads(Relief r,int tile,byte[] field)
        {
            const int row=LandX*4+1;
            int ox=tile%4*LandX,oy=tile/4*LandY;
            var points=new List<Vector3>(24576);
            var colors=new List<Color32>(24576);
            var normals=new List<Vector3>(24576);
            var faces=new List<int>(120000);
            var edges=new Dictionary<long,int>(24576);
            var polygon=new int[4];
            Vector3 Position(int at)
            {
                int x=at%row,y=at/row;
                return new Vector3(x*LandPitch,r.Land[(y-oy+1)*LandRow+x-ox+1]+.052f,-y*LandPitch);
            }
            // The halo is shared across tiles. Clipped road vertices use the
            // same two terrain normals in the same order on either side.
            Vector3 NormalAt(int at)=>LandNormal(r.Land,(at/row-oy+1)*LandRow+at%row-ox+1);
            int Vertex(int a,int b)
            {
                if(a>b){int t=a;a=b;b=t;}
                long key=((long)a<<32)|(uint)b;
                if(edges.TryGetValue(key,out int index))return index;
                var p=Position(a);
                var normal=NormalAt(a);
                if(a!=b)
                {
                    float t=Math.Clamp((127.5f-field[a])/(field[b]-field[a]),.06f,.94f);
                    p+=(Position(b)-p)*t;
                    normal+=(NormalAt(b)-normal)*t;
                }
                index=points.Count;
                if(index>=65535)throw new InvalidDataException("道路顶点超限");
                edges.Add(key,index);
                points.Add(p);
                normals.Add(normal);
                // World-grid hash keeps the same fine tonal variation across tiles.
                int dab=(int)(LandscapeDetail.Hash(a%row,a/row)>>28)-8;
                colors.Add(a==b?new Color32((byte)(238+dab/2),(byte)(195+dab),(byte)(132+dab),255):
                    new Color32((byte)(200+dab),(byte)(171+dab),(byte)(95+dab),255));
                return index;
            }
            void Face(int a,int b,int c)
            {
                if((field[a]|field[b]|field[c])<128)return;
                int n=0;
                for(int j=0;j<3;j++)
                {
                    bool inside=field[a]>=128;
                    if(inside)polygon[n++]=Vertex(a,a);
                    if(inside!=(field[b]>=128))polygon[n++]=Vertex(a,b);
                    int temp=a;a=b;b=c;c=temp;
                }
                faces.Add(polygon[0]);faces.Add(polygon[1]);faces.Add(polygon[2]);
                if(n==4){faces.Add(polygon[0]);faces.Add(polygon[2]);faces.Add(polygon[3]);}
            }
            // Row-relative offsets fit in 16 bits even for an entirely paved
            // row (480 cells x 4 triangles x 3 indices). Avoid per-bin lists.
            var rows=new int[LandY];
            var cells=new ushort[LandY*(LandX+1)];
            for(int y=0;y<LandY;y++)
            {
                rows[y]=faces.Count;
                for(int x=0;x<LandX;x++)
                {
                    int a=(y+oy)*row+x+ox;
                    Face(a,a+1,a+row);
                    Face(a+row,a+1,a+row+1);
                    cells[y*(LandX+1)+x+1]=(ushort)(faces.Count-rows[y]);
                }
            }
            var road=new Part{Name=Layers[2]+" "+tile,Vertices=points.ToArray(),
                Colors=colors.ToArray(),Normals=normals.ToArray(),Faces=faces.ToArray()};
            float left=ox*LandPitch,top=oy*LandPitch;
            r.Road=new RoadSurface(road.Vertices,faces.Count/3,left,top,LandPitch,rows,cells);
            int before=r.Parts.Count;
            SplitRoads(r,road,left,top);
            r.PendingRoads=r.Parts.Count-before;
        }

        // Compute normals on the welded surface first. Vertices shared by two
        // renderers must retain exactly the same lighting at a culling boundary.
        const float MaxRoadSlope = .364f;   // ~20 deg max road slab pitch
        const float MinRoadNormalY = .906f; // ~25 deg max road surface tilt

        static void SplitRoads(Relief result,Part road,float x0,float y0)
        {
            const int cols=4,rows=3;
            var pos=road.Vertices;
            var normal=road.Normals??new Vector3[pos.Length];
            var bins=new List<int>[cols*rows];
            var f=road.Faces;
            for(int j=0;j<f.Length;j+=3)
            {
                int a=f[j],b=f[j+1],c=f[j+2];
                var p=pos[a];var u=pos[b]-p;var v=pos[c]-p;
                var cross=new Vector3(u.y*v.z-u.z*v.y,u.z*v.x-u.x*v.z,u.x*v.y-u.y*v.x);
                float len=(float)Math.Sqrt(cross.x*cross.x+cross.y*cross.y+cross.z*cross.z);
                // Reject overly steep road triangles so large-angle road surfaces never render.
                if(len<=1e-9f || Math.Abs(cross.y)/len<MinRoadNormalY) continue;
                // Sampling and rendering must see exactly the same faces.
                result.Road.Add(j/3,(ushort)a,(ushort)b,(ushort)c);
                if(road.Normals==null) { normal[a]+=cross;normal[b]+=cross;normal[c]+=cross; }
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
        readonly List<(float x,float y,float depth,int facing)> _plots=new List<(float,float,float,int)>(64);
        int _plotSignature;
        bool _campVisible;
        internal float FootHeight(float x,float y,float fallback)
        {
            float h=WalkingHeight(x,y,fallback);
            return _grassObject!=null && _grassObject.activeSelf && _scale>=7 && Detailed
                ? _garden.PavingHeight(x,-y,h) : h;
        }

        void LaySlab(float x,float y,float height,float size,uint seed,float angle=0)
        {
            float r=size*.5f;
            if(x<r || y<r || x+r>=4*Width || y+r>=4*Depth ||
                !ReadyAt(x-r,y) || !ReadyAt(x+r,y) || !ReadyAt(x,y-r) || !ReadyAt(x,y+r))return;
            float dx=Height(x+r,y,height)-Height(x-r,y,height);
            float dz=Height(x,y-r,height)-Height(x,y+r,height);
            if(Math.Abs(dx)+Math.Abs(dz)>.095f || dx*dx+dz*dz>MaxRoadSlope*MaxRoadSlope*size*size)return;
            _garden.Paver(new Vector3(x,height,-y),size,seed,dx/size,dz/size,angle);
        }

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
                if(StoneHeight(a,b)<0)
                    LaySlab(a,b,h,(float)Math.Sqrt(best)/steps*.96f,LandscapeDetail.Hash(j,0),
                        (float)Math.Atan2(x-tx,ty-y));
            }
        }

        // Visual size only. The village walk and the rendered entrance use
        // the same front edge. Collision radii and grid ownership do not move.
        internal static float PlotDisplayScale(string kind) =>
            Zhulu.Simulation.RealmState.SiteScale(kind)*(kind switch {
                "house"=>1.20f,"camp"=>1.06f,"market"=>1.09f,
                "clinic" or "workshop"=>1.05f,_=>1f
            });

        internal void PrepareGardens(List<Zhulu.Simulation.WorldBuilding> buildings,bool camp)
        {
            if(!Campaign) return;
            _plots.Clear();
            _campVisible=camp;
            _plotSignature=camp?19:17;
            void Include(int x,int y,float depth=.825f,int facing=0)
            {
                if(x<_view.xMin-16 || x>_view.xMax+16 || y<_view.yMin-16 || y>_view.yMax+32) return;
                _plots.Add((x,y,depth,facing));
                _plotSignature=unchecked((_plotSignature*31+x+y*2400)*397+(int)(depth*1000)*8+facing);
            }
            if(camp && _home!=null) Include(_home.X,_home.Y);
            if(buildings!=null)
                foreach(var b in buildings)
                {
                    if(b.Kind=="base" || b.ClearDue!=0)continue;
                    // Local front edge (-Z) in the source mesh. Apply the same scale
                    // and 45 degree rotation as WorldPawnView.DirectModels.
                    float extent=b.Kind switch {
                        "camp"=>3.35f, "workshop" or "clinic"=>2.715f, "market"=>3.12f,
                        "house"=>3.23f, "gate"=>3.65f, "tower"=>2.91f, "farm"=>3.845f,
                        _=>0f };
                    Include(b.X,b.Y,b.Ready?extent*PlotDisplayScale(b.Kind):0,b.Facing);
                }
        }

        // Staggered close-range courses aligned to the road material. Height
        // comes from the real route triangles, including forks and tile seams.
        float StoneHeight(float x,float y)
        {
            if(x<0 || y<0 || x>=4*Width || y>=4*Depth || !ReadyAt(x,y)) return -100;
            if(CapitalBuilt && ((Math.Abs(x-_capitalX)<9.5f && Math.Abs(y-_capitalY)<10.6f) ||
                (Math.Abs(x-_capitalX)<2.65f && y>=_capitalY && y<_capitalY+_avenueLength))) return -100;
            var r=_tiles[Cell(x,y)].Relief;
            if(r.PendingRoads!=0) return -100;
            float h=r.Road.Sample(x,-y,-100);
            if(h<.04f || (r.Decks!=null && r.Decks.Sample(x,-y,-100)>h)) return -100;
            return h;
        }

        void PaveRoads(int cx,int cy,int rx,int ry,bool inlay=false)
        {
            int rows=Math.Min(2*ry,92),columns=Math.Min(rx*5/4,62);
            int start=cx*5/4;
            // Fill from the camera outward. Leave room for flowers and bank details.
            for(int row=0;row<=rows*2;row++)
            {
                int j=2*cy+(row%2==0?row/2:-(row+1)/2);
                float rowY=(j+.5f)*.5f;
                for(int col=0;col<=columns*2;col++)
                {
                    if(_garden.Points.Count>35500) return;
                    int i=start+(col%2==0?col/2:-(col+1)/2);
                    float x=(i+.5f-.5f*(j&1))*.8f,y=rowY;
                    uint seed=LandscapeDetail.Hash(i,j);
                    if(inlay && ((seed&3)==0 || _garden.Points.Count>20000))continue;
                    float h=StoneHeight(x,y);
                    if(h<0) continue;
                    float a=StoneHeight(x-.39f,y+.24f),b=StoneHeight(x-.39f,y-.24f);
                    float c=StoneHeight(x+.39f,y-.24f),d=StoneHeight(x+.39f,y+.24f);
                    // At a diagonal shoulder, fit a shorter block to the actual
                    // road instead of losing a full course at each bend.
                    float dx=.39f,dz=.24f;
                    if(Math.Min(Math.Min(a,b),Math.Min(c,d))<0)
                    {
                        if(a>=0 && b>=0) { x-=.20f; dx=.19f; }
                        else if(c>=0 && d>=0) { x+=.20f; dx=.19f; }
                        else if(a>=0 && d>=0) { y+=.125f; dz=.115f; }
                        else if(b>=0 && c>=0) { y-=.125f; dz=.115f; }
                        else continue;
                        h=StoneHeight(x,y);
                        a=StoneHeight(x-dx,y+dz); b=StoneHeight(x-dx,y-dz);
                        c=StoneHeight(x+dx,y-dz); d=StoneHeight(x+dx,y+dz);
                        if(h<0 || Math.Min(Math.Min(a,b),Math.Min(c,d))<0) continue;
                    }
                    // The cap follows the centre sample. Still reject sharp
                    // discontinuities where the road meets a different deck.
                    if(Math.Abs(h-(a+b+c+d)*.25f)>.055f) continue;
                    float slopeX=Math.Abs(((c+d)-(a+b))*.5f)/(2f*dx);
                    float slopeZ=Math.Abs(((a+d)-(b+c))*.5f)/(2f*dz);
                    if(slopeX*slopeX+slopeZ*slopeZ>MaxRoadSlope*MaxRoadSlope) continue;
                    if(inlay) _garden.Inlay(x,y,h,a,b,c,d,seed,dx,dz);
                    else _garden.RoadStone(x,y,h,a,b,c,d,seed,dx,dz);
                }
            }
        }

        // Sample the actual land triangles, including the shared tile halo.
        // Intersect each east/south edge just above the water. Each edge has
        // one owner even when the neighbouring sector hasn't streamed in yet.
        void Contours(RectInt window,int ready)
        {
            int stop=Math.Min(_garden.Points.Count+14000,49500);
            int x1=Math.Min(4*LandX,Mathf.CeilToInt(window.xMax/LandPitch));
            int y1=Math.Min(4*LandY,Mathf.CeilToInt(window.yMax/LandPitch));
            int x0=Math.Max(0,Mathf.FloorToInt(window.xMin/LandPitch));
            int y0=Math.Max(0,Mathf.FloorToInt(window.yMin/LandPitch));
            int cx=(x0+x1)/2,cy=(y0+y1)/2;
            // Visit concentric square rings so the closest ledges survive
            // the vertex budget even at the rim of a large mountain range.
            for(int ring=0;ring<=Math.Max(x1-x0,y1-y0)/2;ring++)
            for(int s=0;s<Math.Max(1,ring*8);s++)
            {
                int i=cx,j=cy;
                if(ring>0)
                {
                    int offset=s%(ring*2)-ring;
                    switch(s/(ring*2))
                    {
                        case 0: i+=offset; j-=ring; break;
                        case 1: i+=ring; j+=offset; break;
                        case 2: i-=offset; j+=ring; break;
                        default: i-=ring; j-=offset; break;
                    }
                }
                if(i<x0 || j<y0 || i>=x1 || j>=y1) continue;
                if(_garden.Points.Count+41>stop) return;
                int id=i/LandX+4*(j/LandY);
                if((ready&(1<<id))==0) continue;
                var r=_tiles[id].Relief;
                var a=r.Land;
                if(a==null) continue;
                int k=(j%LandY+1)*LandRow+i%LandX+1;
                float h=a[k],x=i*LandPitch,y=j*LandPitch;
                float dx=a[k+1]-a[k],dy=a[k+LandRow]-a[k];
                const float line=.055f;
                bool east=(h<line)!=(a[k+1]<line), south=(h<line)!=(a[k+LandRow]<line);
                bool wet=east || south;
                uint seed=LandscapeDetail.Hash(i,j);
                if(wet)
                {
                    if((seed&7)<6 || (LandscapeDetail.Hash(i>>3,j>>3)&3)==0) continue;
                    if(east) x+=(line-h)/dx*LandPitch;
                    else y+=(line-h)/dy*LandPitch;
                    h=line;
                }
                else if(h<2 || Math.Max(Math.Abs(dx),Math.Abs(dy))<.42f || (seed&15)>0) continue;
                float len=(float)Math.Sqrt(dx*dx+dy*dy);
                if(len<.001f || r.Road.Sample(x,-y,-100)>-99 ||
                    (r.Decks!=null && r.Decks.Sample(x,-y,-100)>-99)) continue;
                if(CapitalBuilt && Math.Abs(x-_capitalX)<11 && Math.Abs(y-_capitalY)<12) continue;
                bool occupied=false;
                foreach(var plot in _plots)
                    if(Math.Abs(x-plot.x)<4f && Math.Abs(y-plot.y)<4f) { occupied=true; break; }
                if(occupied) continue;
                float span=(wet?.32f:.68f)+((seed>>7)&31)*(wet?.013f:.023f);
                float rise=span*(wet?.44f:.26f+((seed>>13)&7)*.023f);
                _garden.Shelf(this,new Vector3(x,h-.035f,-y),new Vector3(dy/len,0,dx/len),span,rise,seed,wet);
            }
        }

        void UpdateMeadow()
        {
            if(_scale<7 || !Detailed)
            {
                if(_grassObject!=null) _grassObject.SetActive(false);
                return;
            }
            int ready=0,roads=0;
            for(int i=0;i<TileCount;i++)
            {
                if((_desired&(1<<i))==0 || _tiles[i]==null || !_tiles[i].Root.activeSelf) continue;
                ready|=1<<i;
                if(_tiles[i].Relief.PendingRoads==0) roads|=1<<i;
            }
            int cx=Mathf.FloorToInt(_view.center.x/8)*8, cy=Mathf.FloorToInt(_view.center.y/8)*8;
            int rx=Mathf.Min(132,Mathf.CeilToInt(_view.width/16)*8+12);
            int ry=Mathf.Min(84,Mathf.CeilToInt(_view.height/16)*8+16);
            var window=new RectInt(cx-rx,cy-ry,rx*2,ry*2);
            var capital=CapitalBuilt ? new Vector3(_capitalX,_capitalY,_avenueLength) : Vector3.zero;
            // Keep the continuous graded mesh at the command zoom. A separate
            // bevelled slab is useful only when its half-cell depth is legible.
            bool compact=_scale<22;
            bool inlay=compact && _scale>=14 && Campaign;
            int signature=unchecked((_plotSignature*3+(inlay?2:compact?1:0))*65537+roads);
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
                            _garden.Cluster(this,new Vector3(gx,bed-.012f,-gy),LandscapeDetail.Hash(k,781),false,false,false);
                    }
                }
                if(p.depth<=0)continue;
                float angle=(p.facing%360)*(float)(Math.PI/180.0);
                float sn=(float)Math.Sin(angle),cs=(float)Math.Cos(angle);
                for(int j=0;j<3;j++)
                for(int i=-1;i<=1;i++)
                {
                    float distance=p.depth+.235f+j*.47f;
                    float x=p.x+i*.47f*cs-distance*sn,y=p.y+i*.47f*sn+distance*cs;
                    if(!ReadyAt(x,y) || x<0 || y<0 || x>=4*Width || y>=4*Depth) continue;
                    float h=Height(x,y,0);
                    if(h<.14f || Math.Abs(Height(x+.35f,y,h)-h)>.06f ||
                        Math.Abs(Height(x,y+.35f,h)-h)>.06f || WalkingHeight(x,y,h)>h+.01f) continue;
                    if(StoneHeight(x,y)>=0)continue;
                    LaySlab(x,y,h,.47f,LandscapeDetail.Hash(i,j),angle);
                }
            }
            if(!compact || inlay) PaveRoads(cx,cy,rx,ry,inlay);
            if(Campaign) Contours(window,ready);
            // Bound both sampling work and the 16-bit mesh, even on wide tablets.
            int step=compact ? 2 : 1;
            int cells=window.width*window.height/(step*step);
            int threshold=Math.Min(380,(compact?1580:1050)*1024/Math.Max(cells,1));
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
                    if(Math.Abs(x-plot.x)<3.3f && Math.Abs(y-plot.y)<3.3f) { clear=false;break; }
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
                _garden.Cluster(this,new Vector3(x,h-.018f,-y),seed,shore,slope,compact);
            }
            _grassMesh.Clear();
            if(_garden.Points.Count==0) return;
            _grassMesh.SetVertices(_garden.Points);
            _grassMesh.SetColors(_garden.Colors);
            _grassMesh.SetTriangles(_garden.Faces,0);
            _grassMesh.RecalculateNormals();
        }

        // Several small road sections can share one upload, but never follow a
        // large bank mesh with another mesh. Skip intermediate scenery rebuilds.
        void UploadSurfaceBatch(Tile tile)
        {
            const int vertexBudget=16384,partBudget=6;
            var relief=tile.Relief;
            int vertices=0;
            for(int count=0;count<partBudget && relief.Parts.Count>0;count++)
            {
                int next=relief.Parts.Peek().Vertices.Length;
                if(count!=0 && vertices+next>vertexBudget)break;
                UploadPart(tile,_detailMaterial);
                vertices+=next;
                if(!Campaign || !relief.WaitingForRoads)break;
            }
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
            bool road=Campaign && part.Name.StartsWith("驿道",StringComparison.Ordinal);
            if(road) material=_roadPaint;
            Place(tile.Root.transform,m,material);
            if(road) tile.Relief.PendingRoads--;
            tile.DetailFaces+=part.Faces.Length/3;
        }
    }
}
