using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Presentation
{
    // One reusable, camera-local mesh. Local hashes make geometry independent
    // of play time, seed, input order, and the order in which tiles arrive.
    internal sealed class LandscapeDetail
    {
        internal readonly List<Vector3> Points=new List<Vector3>();
        internal readonly List<Color32> Colors=new List<Color32>();
        internal readonly List<int> Faces=new List<int>();
        internal void Clear() { Points.Clear(); Colors.Clear(); Faces.Clear(); _cells.Clear(); _slabs.Clear(); }
        static readonly Vector3[] Directions=BuildDirections();
        static Vector3[] BuildDirections()
        {
            var d=new Vector3[32];
            for(int i=0;i<32;i++)
                d[i]=new Vector3((float)Math.Cos(i*Math.PI/16),0,(float)Math.Sin(i*Math.PI/16));
            return d;
        }
        static Vector3 D(int k) => Directions[k&31];
        internal static uint Hash(int x,int y)
        {
            unchecked
            {
                uint h=(uint)x*0x9e3779b9u+(uint)y*0x85ebca6bu+12345u;
                h=(h^(h>>16))*0x7feb352du;
                h=(h^(h>>15))*0x846ca68bu;
                return h^(h>>16);
            }
        }
        void Vertex(Vector3 p,Color32 color) { Points.Add(p); Colors.Add(color); }
        void Tri(int a,int b,int c) { Faces.Add(a); Faces.Add(b); Faces.Add(c); }
        void Leaf(Vector3 root,int angle,float height,float width,float bend,Color32 low,Color32 high)
        {
            var rib=D(angle)*bend;
            var edge=D(angle+8)*width;
            int n=Points.Count;
            // Folded leaf with a raised centre vein and an outward leaning tip.
            Vertex(root-edge,low); Vertex(root+edge,low);
            Vertex(root+rib*.34f+Vector3.up*(height*.67f),high);
            Vertex(root+rib+Vector3.up*height,high);
            Tri(n,n+2,n+1); Tri(n,n+3,n+2); Tri(n+1,n+2,n+3);
        }
        // A centre sample leaves a visible opening on the downhill side of a
        // ledge. Seat the whole lower ring on the same triangles as the ground.
        static Vector3 Anchor(WorldArt terrain,Vector3 rim,float span)
        {
            float floor=terrain.CanopyFloor(rim.x,-rim.z);
            // The neighbouring tile may still be loading. The detail window
            // is rebuilt when its ready mask changes.
            float below=floor<=-99 ? rim.y-3*span : floor-.12f-.32f*span;
            return new Vector3(rim.x,Math.Min(rim.y,below),rim.z);
        }
        void Stone(WorldArt terrain,Vector3 foot,int spin,float r,bool wet)
        {
            int n=Points.Count;
            var baseTone=wet ? new Color32(67,87,78,255) : new Color32(78,87,82,255);
            var cap=wet ? new Color32(166,177,150,255) : new Color32(166,173,151,255);
            for(int k=0;k<6;k++)
            {
                var radial=D(spin+k*32/6);
                radial.z*=.74f;
                var root=foot+(radial-Vector3.up*.32f)*r;
                Vertex(wet?root:Anchor(terrain,root,r),baseTone);
                Vertex(foot+(radial*.68f+Vector3.up*(.33f+.18f*radial.x))*r,cap);
            }
            Vertex(foot+(D(spin)*.15f+Vector3.up*.65f)*r,cap);
            for(int k=0;k<6;k++)
            {
                int a=n+k*2,b=n+(k+1)%6*2;
                Tri(a,a+1,b); Tri(b,a+1,b+1); Tri(a+1,n+12,b+1);
            }
        }
        // Broad, softened rock ledges oriented along the local height contour.
        // The lower ring is buried on the downhill side to keep each shelf rooted.
        internal void Shelf(WorldArt terrain,Vector3 foot,Vector3 tangent,float span,float rise,uint seed,bool wet)
        {
            int n=Points.Count;
            var side=new Vector3(-tangent.z,0,tangent.x);
            // The dry placement test already consumed the low four bits.
            // Vary the cover independently, thinning it near the snow line.
            bool moss=wet?(seed&3)!=0:((seed>>16)&7)<(foot.y>14?1u:3u);
            var baseTint=wet?new Color32(62,91,93,255):new Color32(59,68,73,255);
            var face=wet?new Color32(117,139,132,255):new Color32(110,128,125,255);
            var rim=wet?new Color32(191,189,155,255):new Color32(147,161,149,255);
            var cap=moss?(wet?new Color32(147,174,83,255):new Color32(126,153,82,255)):rim;
            float width=wet?.61f:.39f+((seed>>23)&7)*.024f;
            for(int k=0;k<10;k++)
            {
                var d=D(k*32/10);
                float r=span*(.87f+((seed>>(k*3))&7)*.026f);
                var radial=(tangent*d.x+side*(d.z*width))*r;
                var up=Vector3.up*(rise*(1+.12f*d.x-.08f*d.z));
                var root=foot+radial*(wet?.86f:1.07f)-Vector3.up*span;
                Vertex(wet?root:Anchor(terrain,root,span),baseTint);
                Vertex(foot+radial,face);
                Vertex(foot+radial*.91f+up*.72f,wet?rim:face);
                Vertex(foot+radial*.68f+up,wet || ((seed>>(k+18))&1)!=0 ? cap : rim);
            }
            Vertex(foot+Vector3.up*(rise*1.06f),cap);
            for(int k=0;k<10;k++)
            {
                int a=n+k*4,b=n+(k+1)%10*4;
                for(int t=0;t<3;t++)
                {
                    Tri(a+t,a+t+1,b+t); Tri(b+t,a+t+1,b+t+1);
                }
                Tri(a+3,n+40,b+3);
            }
        }
        internal void Cluster(WorldArt terrain,Vector3 foot,uint seed,bool shore,bool slope,bool compact)
        {
            int spin=(int)(seed&31);
            float scale=.21f+((seed>>21)&127)*.0021f;
            bool gravel=(seed>>28)<(slope?3u:shore?2u:0u);
            if(gravel)
            {
                float r=scale*(slope?.98f:.50f);
                Stone(terrain,foot,spin,r,shore);
                
                return;
            }
            float height=shore?scale*2.25f:scale*.84f;
            // A low spreading rosette softens the gap between individual clumps.
            if(!compact && (seed&7)<4)
            {
                var stem=new Color32(113,145,68,255);
                var edge=new Color32(151,181,83,255);
                for(int j=0;j<5;j++)
                {
                    int angle=spin+j*7;
                    Leaf(foot+D(angle)*.06f,angle,.27f*scale,.26f*scale,scale*(1.12f+.16f*(j%3)),stem,edge);
                }
            }
            var low=shore?new Color32(52,99,67,255):new Color32(118,148,67,255);
            var high=shore?new Color32(187,207,94,255):
                (seed&32)==0?new Color32(179,205,100,255):new Color32(144,191,91,255);
            int blades=compact?4:6;
            for(int k=0;k<blades;k++)
            {
                int angle=spin+k*13;
                Leaf(foot+D(angle)*scale*.15f,angle,height*(.64f+.13f*(k%4)),
                    scale*(shore?.145f:.225f),scale*(.45f+.18f*(k%3)),low,high);
            }
            if(compact && !shore && (seed&15)==1)
            {
                var tip=foot+Vector3.up*(height*1.16f);
                int first=Points.Count;
                var ivoryBud=new Color32(255,247,183,255);
                for(int i=0;i<5;i++)Vertex(tip+D(i*6)*.096f,ivoryBud);
                Vertex(tip+Vector3.up*.051f,new Color32(255,167,29,255));
                for(int i=0;i<5;i++)Tri(first+5,first+(i+1)%5,first+i);
            }
            if(compact || (!shore && (seed>>28)!=6 && (seed>>28)!=11)) return;
            var bud=foot+Vector3.up*(height*1.28f);
            int n=Points.Count;
            Vertex(foot-D(spin)*.012f,low); Vertex(foot+D(spin)*.012f,low);
            Vertex(bud,high); Tri(n,n+2,n+1);
            if(shore)
            {
                Leaf(bud,spin,.17f,.04f,.027f,new Color32(130,65,27,255),new Color32(208,132,54,255));
                return;
            }
            var ivory=(seed>>28)==6 ? new Color32(255,248,197,255) : new Color32(255,163,53,255);
            var honey=new Color32(248,154,24,255);
            // Cup the petals around a raised pollen centre. Both sides are visible.
            int center=Points.Count;
            Vertex(bud+Vector3.up*.052f,honey);
            for(int k=0;k<6;k++)
            {
                int angle=spin+(k*32+1)/6;
                var ray=D(angle);
                var edge=D(angle+8)*.042f;
                int start=Points.Count;
                Vertex(bud+ray*.044f+Vector3.up*.016f,honey);
                var lip=bud+ray*.124f+Vector3.up*(.049f+.006f*(k%3));
                Vertex(lip-edge,ivory);
                Vertex(lip+ray*.029f+Vector3.up*.013f,ivory);
                Vertex(lip+edge,ivory);
                Tri(start,start+2,start+1);
                Tri(start,start+3,start+2);
                Tri(center,center+1+4*((k+1)%6),start);
            }
        }

        // Shared spatial index for the exact visible stone triangles. Reuse the
        // buffers across camera shifts. A lookup never loads a tile or changes AI.
        struct Slab { public int Start,End,Next; }
        readonly Dictionary<(int,int),int> _cells=new Dictionary<(int,int),int>();
        readonly List<Slab> _slabs=new List<Slab>();
        void Register(int start,float x,float z,float rx,float rz)
        {
            for(int i=(int)Math.Floor(x-rx);i<=(int)Math.Floor(x+rx);i++)
            for(int j=(int)Math.Floor(z-rz);j<=(int)Math.Floor(z+rz);j++)
            {
                _cells.TryGetValue((i,j),out int next);
                _slabs.Add(new Slab{Start=start,End=Faces.Count,Next=next});
                _cells[(i,j)]=_slabs.Count;
            }
        }
        internal float PavingHeight(float x,float z,float floor)
        {
            _cells.TryGetValue(((int)Math.Floor(x),(int)Math.Floor(z)),out int link);
            while(link>0)
            {
                var slab=_slabs[link-1];
                link=slab.Next;
                for(int i=slab.Start;i<slab.End;i+=3)
                {
                    var a=Points[Faces[i]];
                    var b=Points[Faces[i+1]]-a;
                    var c=Points[Faces[i+2]]-a;
                    float det=b.z*c.x-b.x*c.z;
                    if(det<1e-8f)continue;
                    float u=(z-a.z)*c.x-(x-a.x)*c.z;
                    float v=(x-a.x)*b.z-(z-a.z)*b.x;
                    if(u<0 || v<0 || u+v>det)continue;
                    floor=Math.Max(floor,a.y+(u*b.y+v*c.y)/det);
                    break;
                }
            }
            return floor;
        }

        internal const int RoadVertices=17;
        // At command zoom the authored road already supplies the surface.
        // Add short, inlaid stones, with no slab height or collision changes.
        internal void Inlay(float x,float y,float h,float a,float b,float c,float d,uint seed,float dx,float dz)
        {
            int start=Points.Count;
            int value=(int)(seed%19);
            var lit=new Color32((byte)(235+value),(byte)(194+value),(byte)(131+value),255);
            var lip=new Color32(223,178,115,255);
            dx-=.026f; dz-=.026f;
            Vertex(new Vector3(x-dx+.059f,a+.012f,-y-dz),lip);
            Vertex(new Vector3(x-dx,a+.012f,-y-dz+.06f),lip);
            Vertex(new Vector3(x-dx,b+.012f,-y+dz-.05f),lit);
            Vertex(new Vector3(x-dx+.061f,b+.012f,-y+dz),lit);
            Vertex(new Vector3(x+dx-.054f,c+.012f,-y+dz),lit);
            Vertex(new Vector3(x+dx,c+.012f,-y+dz-.053f),lit);
            Vertex(new Vector3(x+dx,d+.012f,-y-dz+.062f),lip);
            Vertex(new Vector3(x+dx-.055f,d+.012f,-y-dz),lip);
            Vertex(new Vector3(x,h+.013f,-y),lit);
            for(int i=0;i<8;i++) Tri(start+8,start+i,start+((i+1)&7));
        }

        internal void RoadStone(float x,float y,float center,float a,float b,float c,float d,uint seed,
            float halfX,float halfZ)
        {
            int n=Points.Count;
            int start=Faces.Count;
            byte value=(byte)(seed%16);
            // Use the same weathered sandstone family as bridge approaches.
            var cap=new Color32((byte)(208+value),(byte)(181+value),(byte)(142+value),255);
            var edge=new Color32(149,121,92,255);
            // Vary the corner cuts within the existing footprint. Sample the slope
            // at each cut so stones do not lift off the ground on inclines.
            for(int i=0;i<8;i++)
            {
                int corner=i/2;
                float sx=corner<2?-1:1,sz=corner==0||corner==3?-1:1;
                float cut=.046f+.009f*((seed>>(corner*3))&3);
                bool alongX=((i+corner)&1)==0;
                float dx=halfX+.003f-(alongX?cut:0),dz=halfZ+.003f-(alongX?0:cut);
                float u=.5f+sx*dx/(2*halfX),v=.5f+sz*dz/(2*halfZ);
                float h=(a+(d-a)*u)*(1-v)+(b+(c-b)*u)*v;
                Vertex(new Vector3(x+dx*sx,h-.009f,-y+dz*sz),edge);
                var face=cap;
                if(sx>0 || sz>0) { face.r-=11; face.g-=10; face.b-=8; }
                Vertex(new Vector3(x+(dx-.022f)*sx,h+.018f,-y+(dz-.022f)*sz),face);
            }
            // Follow the sampled crest of a ramp instead of spanning the road
            // diagonally with one flat fan rooted at a corner.
            int top=Points.Count;
            Vertex(new Vector3(x,center+.018f,-y),cap);
            for(int i=0;i<8;i++)
            {
                int u=n+2*i,v=n+2*((i+1)&7);
                Tri(top,u+1,v+1);
                Tri(u,v,u+1);Tri(v,v+1,u+1);
            }
            Register(start,x,-y,halfX+.004f,halfZ+.004f);
        }

        // Recessed plinth, warm edge, narrow chamfer and a cut-stone crown.
        // The slope is sampled by the caller at both sides of the actual slab.
        internal void Paver(Vector3 p,float size,uint seed,float tiltX,float tiltZ,float angle=0)
        {
            int n=Points.Count,start=Faces.Count;
            float r=size*.474f,sn=(float)Math.Sin(angle),cs=(float)Math.Cos(angle);
            byte tone=(byte)(seed%19);
            var foot=new Color32(98,76,59,255);
            var lip=new Color32(166,135,103,255);
            var light=new Color32((byte)(213+tone),(byte)(188+tone),(byte)(151+tone),255);
            var face=new Color32((byte)(189+tone),(byte)(164+tone),(byte)(134+tone),255);
            for(int i=0;i<8;i++)
            {
                int k=i/2;
                float sx=k<2?-1:1,sz=k==0||k==3?-1:1;
                float cut=size*(.061f+.013f*((seed>>(k*3))&3));
                bool alongX=((i+k)&1)==0;
                float x=sx*(r-(alongX?cut:0)),z=sz*(r-(alongX?0:cut));
                for(int layer=0;layer<4;layer++)
                {
                    float inset=layer==0?0:layer==1?.003f:layer==2?.018f:.029f;
                    float u=x-sx*inset,v=z-sz*inset;
                    float dx=u*cs+v*sn,dz=v*cs-u*sn;
                    float h=layer==0?-.057f:layer==1?.009f:layer==2?.024f:.026f;
                    Vertex(p+new Vector3(dx,h+tiltX*dx+tiltZ*dz,dz),
                        layer==0?foot:layer==1?lip:layer==2?light:face);
                }
            }
            int center=Points.Count;
            Vertex(p+Vector3.up*.027f,face);
            for(int i=0;i<8;i++)
            {
                int a=n+i*4,b=n+((i+1)&7)*4;
                for(int k=0;k<3;k++)
                {
                    Tri(a+k,b+k,a+k+1);
                    Tri(b+k,b+k+1,a+k+1);
                }
                Tri(center,a+3,b+3);
            }
            float span=r*(Math.Abs(sn)+Math.Abs(cs));
            Register(start,p.x,p.z,span,span);
        }
    }
}
