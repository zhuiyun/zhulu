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
            public Vector3[] Vertices;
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
            if (AvenueVisible && Math.Abs(x-_capitalX)<2.42f && z-_capitalY>=9.45f && z-_capitalY<=_avenueLength)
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

        void UploadPart(Tile tile,Material material)
        {
            var part=tile.Relief.Parts.Dequeue();
            var m=new Mesh {name=part.Name};
            tile.Assets.Add(m);
            m.vertices=part.Vertices;
            if(part.Colors!=null) m.colors32=part.Colors;
            if(part.Uv!=null) { m.uv=part.Uv; m.uv2=part.Depth; }
            m.triangles=part.Faces;
            m.RecalculateNormals();
            m.UploadMeshData(true);
            if (Campaign && part.Name.StartsWith("驿道",StringComparison.Ordinal)) material=_roadPaint;
            Place(tile.Root.transform,m,material);
            tile.DetailFaces+=part.Faces.Length/3;
        }
    }
}
