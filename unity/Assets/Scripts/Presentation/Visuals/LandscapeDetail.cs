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
        internal void Clear() { Points.Clear(); Colors.Clear(); Faces.Clear(); }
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
        void Stone(Vector3 foot,int spin,float r,bool wet)
        {
            int n=Points.Count;
            var baseTone=wet ? new Color32(67,87,78,255) : new Color32(113,90,61,255);
            var cap=wet ? new Color32(166,177,150,255) : new Color32(210,186,136,255);
            for(int k=0;k<6;k++)
            {
                var radial=D(spin+k*32/6);
                radial.z*=.74f;
                Vertex(foot+(radial-Vector3.up*.32f)*r,baseTone);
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
        internal void Shelf(Vector3 foot,Vector3 tangent,float span,float rise,uint seed,bool wet)
        {
            int n=Points.Count;
            var side=new Vector3(-tangent.z,0,tangent.x);
            bool moss=(seed&3)!=0;
            var baseTint=wet?new Color32(62,91,93,255):new Color32(76,63,78,255);
            var face=wet?new Color32(117,139,132,255):new Color32(155,123,107,255);
            var rim=wet?new Color32(191,189,155,255):new Color32(207,172,130,255);
            var cap=moss?(wet?new Color32(147,174,83,255):new Color32(158,163,76,255)):rim;
            for(int k=0;k<10;k++)
            {
                var d=D(k*32/10);
                float r=span*(.87f+((seed>>(k*3))&7)*.026f);
                var radial=(tangent*d.x+side*(d.z*.61f))*r;
                var up=Vector3.up*(rise*(1+.12f*d.x-.08f*d.z));
                Vertex(foot+radial*.86f-Vector3.up*span,baseTint);
                Vertex(foot+radial,face);
                Vertex(foot+radial*.91f+up*.72f,rim);
                Vertex(foot+radial*.68f+up,cap);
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
        internal void Cluster(Vector3 foot,uint seed,bool shore,bool slope,bool compact)
        {
            int spin=(int)(seed&31);
            float scale=.21f+((seed>>21)&127)*.0021f;
            bool gravel=slope || (seed>>28)<(shore?8u:2u);
            if(gravel)
            {
                float r=scale*(slope?.98f:.50f);
                Stone(foot,spin,r,shore);
                if(!compact) Stone(foot+D(spin)*r*1.15f,spin+6,r*.55f,shore);
                return;
            }
            float height=shore?scale*2.25f:scale;
            // A low spreading rosette softens the gap between individual clumps.
            if(!compact && (seed&7)<4)
            {
                var stem=new Color32(81,115,39,255);
                var edge=new Color32(133,169,54,255);
                for(int j=0;j<5;j++)
                {
                    int angle=spin+j*7;
                    Leaf(foot+D(angle)*.06f,angle,.27f*scale,.26f*scale,scale*(1.12f+.16f*(j%3)),stem,edge);
                }
            }
            var low=shore?new Color32(52,99,67,255):new Color32(71,103,37,255);
            var high=shore?new Color32(187,207,94,255):
                (seed&32)==0?new Color32(190,208,82,255):new Color32(153,197,77,255);
            int blades=compact?3:6;
            for(int k=0;k<blades;k++)
            {
                int angle=spin+k*13;
                Leaf(foot+D(angle)*scale*.15f,angle,height*(.64f+.13f*(k%4)),
                    scale*.145f,scale*(.45f+.18f*(k%3)),low,high);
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

        internal const int RoadVertices=17;
        internal void RoadStone(float x,float y,float center,float a,float b,float c,float d,uint seed,
            float halfX,float halfZ)
        {
            int n=Points.Count;
            byte value=(byte)(seed%16);
            var cap=new Color32((byte)(216+value),(byte)(183+value),(byte)(153+value),255);
            var edge=new Color32(148,112,89,255);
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
                Vertex(new Vector3(x+(dx-.022f)*sx,h+.018f,-y+(dz-.022f)*sz),cap);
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
        }

        // Use the actual slab elevation. Keep the paving below doors and above soil.
        internal void Paver(Vector3 p,float size,uint seed)
        {
            float rx=size*(.41f+.025f*(seed&3)),rz=size*.43f;
            int n=Points.Count;
            var top=(seed&8)==0?new Color32(201,179,139,255):new Color32(179,156,120,255);
            for(int i=0;i<4;i++)
            {
                var a=p+new Vector3(i<2?-rx:rx,0,i==0||i==3?-rz:rz);
                Vertex(a-Vector3.up*.08f,new Color32(103,78,50,255));
                Vertex(a+Vector3.up*.032f,top);
            }
            Tri(n+1,n+3,n+5); Tri(n+1,n+5,n+7);
            for(int i=0;i<4;i++)
            {
                int a=n+2*i,b=n+2*((i+1)&3);
                Tri(a,b,a+1); Tri(b,b+1,a+1);
            }
        }
    }
}
