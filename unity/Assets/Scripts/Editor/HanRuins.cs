using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Editor
{
    // Persistent silhouettes above the fallen sections of the original rig.
    // Author in a six-unit plot along the eaves, with a shorter depth for walls.
    // Everything for one site uses a single static mesh and the Han surface shader.
    internal static class HanRuins
    {
        internal static Mesh Bake(string kind, Bounds basis)
        {
            var site = new Site(kind, basis);
            return site.Build(kind);
        }

        private sealed class Site
        {
            const int Char = 0x302928, Coal = 0x514642, Oak = 0x774129, Wood = 0xA36338,
                Split = 0xD69A5A, Tile = 0x254754, Jade = 0x386461, Edge = 0x5D8781, Red = 0x982F28,
                Clay = 0x984D35, Brick = 0x797875, Light = 0xA59A87, Slate = 0x565960, Gold = 0xCA9141,
                Iron = 0x44444C, Steel = 0x929C9E, Straw = 0xAD7838, Grain = 0xE3B14B, Cloth = 0xE1C089;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Color32> colors = new List<Color32>();
            readonly List<Vector2> surface = new List<Vector2>();
            readonly List<int> indices = new List<int>();
            readonly Vector3 origin, scale;
            uint seed = 2166136261u;

            internal Site(string kind, Bounds basis)
            {
                foreach (char c in kind) seed = unchecked((seed ^ c) * 16777619u);
                bool narrow = kind is "gate" or "wall" or "palisade" or "stakes";
                var s = basis.size;
                origin = new Vector3(basis.center.x, basis.min.y, basis.center.z);
                scale = new Vector3(s.x / 6f, Mathf.Min(.27f * s.y, .22f * s.x), s.z / (narrow ? 2f : 4.8f));
            }

            // Never advance the game's random stream during an import.
            float Pick(float lo, float hi)
            {
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                return lo + (hi - lo) * ((seed & 65535) / 65536f);
            }

            void Vertex(Vector3 p, int color)
            {
                vertices.Add(origin + Vector3.Scale(p, scale));
                colors.Add(new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color,
                    (byte)(color == Red ? 180 : 0)));
                surface.Add(color is Iron or Gold or Steel ? new Vector2(.66f,.48f) : new Vector2(.01f,.86f));
            }

            void Face(int color, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
            {
                int n = vertices.Count;
                Vertex(a,color); Vertex(b,color); Vertex(c,color);
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                if (!d.HasValue) return;
                Vertex(d.Value,color);
                indices.Add(n); indices.Add(n+2); indices.Add(n+3);
            }

            // A squared beam with a sheared end and splintered, lighter heartwood.
            void Beam(int color, Vector3 start, Vector3 end, float width, float depth, bool snapped = false)
            {
                Vector3 axis = (end-start).normalized;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .96f ? Vector3.forward : Vector3.up).normalized;
                Vector3 v = Vector3.Cross(axis, u) * (.5f*depth);
                u *= .5f * width;
                float chip = snapped ? .49f * Mathf.Min((end-start).magnitude, width + depth) : 0;
                float lift = Mathf.Max(0, Mathf.Abs(u.y)+Mathf.Abs(v.y)-Mathf.Min(start.y,end.y-chip*Mathf.Max(0,axis.y)));
                start.y += lift; end.y += lift;
                var a=start-u-v; var b=start+u-v; var c=start+u+v; var d=start-u+v;
                var e=end-u-v; var f=end+u-v-axis*chip; var g=end+u+v; var h=end-u+v-axis*(chip*.63f);
                Face(color,a,d,c,b); Face(color,a,b,f,e); Face(color,b,c,g,f);
                Face(color,c,d,h,g); Face(color,d,a,e,h);
                if (snapped)
                {
                    var notch = end - axis * (chip * 1.23f);
                    Face(Split,e,f,notch); Face(Wood,f,g,notch);
                    Face(Split,g,h,notch); Face(Wood,h,e,notch);
                }
                else Face(color,e,f,g,h);
            }

            void Block(int color, float x, float y, float z, float w, float h, float d, float yaw=0)
            {
                var center = new Vector3(x,y,z);
                var side = new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw)) * (.5f*w);
                Beam(color,center-side,center+side,d,h);
            }

            void Post(float x, float z, float h, int color = Char, float w = .24f)
                => Beam(color,new(x,0,z),new(x+Pick(-.13f,.13f),h,z+Pick(-.08f,.08f)),w,w,true);

            // Faceted, asymmetrically chipped stone with two broken shoulders.
            void Rock(int color,float x,float y,float z,float r,float h)
            {
                var a=new Vector3(x-r,y,z-.35f*r);
                var b=new Vector3(x+.31f*r,y,z-.85f*r);
                var c=new Vector3(x+.92f*r,y,z+.27f*r);
                var d=new Vector3(x-.45f*r,y,z+.81f*r);
                var e=new Vector3(x-.43f*r,y+h*.78f,z-.25f*r);
                var f=new Vector3(x+.44f*r,y+h,z-.20f*r);
                var g=new Vector3(x+.17f*r,y+h*.69f,z+.44f*r);
                Face(color,a,b,c,d); Face(color,a,e,f,b); Face(color,b,f,c);
                Face(color,c,f,g); Face(color,c,g,d); Face(color,d,g,e,a); Face(color,e,g,f);
            }

            void Heap(float x,float z,int paint=Coal)
            {
                Rock(paint,x,0,z,.91f,.74f);
                for(int i=0;i<11;i++)
                {
                    float a=i*2.4f, r=Pick(.42f,.96f);
                    float size=Pick(.09f,.31f);
                    Rock(i%4==0 ? Slate : i%3==0 ? Brick : paint,x+Mathf.Cos(a)*r,0,z+Mathf.Sin(a)*r,size,size*Pick(.86f,1.9f));
                }
            }

            void BrokenRoof(float x,float z,int color)
            {
                // Cut the rafters to different lengths, leaving jagged tile edges.
                Beam(Char,new(x-.94f,.26f,z-.36f),new(x+1.16f,1.18f,z+.34f),.23f,.21f,true);
                for(int i=0;i<7;i++)
                {
                    float t=i*.213f;
                    var tip = new Vector3(x-.65f+t,.69f+t*.47f,z+.55f+t*.12f);
                    var foot = tip - new Vector3(.12f,.59f,1.34f) * Pick(.54f,1f);
                    Beam(i%2==0 ? color : Tile,foot,tip,.209f,.111f);
                    Beam(Edge,foot+new Vector3(.066f,.054f,0),tip+new Vector3(.066f,.054f,0),.057f,.082f);
                }
                Beam(Gold,new(x-.74f,.69f,z+.55f),new(x+.73f,1.3f,z+.72f),.13f,.11f);
            }

            void Masonry(float x,float z,int courses,int paint)
            {
                for(int i=0;i<courses;i++)
                {
                    float y=.155f+i*.313f;
                    int n=i<2 ? 3 : i<4 ? 2 : 1;
                    for(int j=0;j<n;j++)
                    {
                        float a=x+(j-1)*.47f+.14f*(i%2);
                        if (j==n-1 && i==courses-1)
                        {
                            Rock(paint,a,y-.156f,z,.234f,.29f);
                            Rock(Light,a-.085f,y-.156f,z+.12f,.14f,.22f);
                        }
                        else Block((i+j)%3==0 ? Light : paint,a,y,z,.451f,.31f,.57f,Pick(-.064f,.064f));
                    }
                }
            }

            // Partial shaft wheels, well rings, and broken kiln rims all expose
            // their hollow interior. Omit sectors on the impact side.
            void Ring(Vector3 hub, float radius, float width, int count, int paint, bool wheel)
            {
                var side=Vector3.right;
                var upright=wheel ? new Vector3(0,.88f,.475f) : Vector3.forward;
                Vector3 Radial(int i) => side*Mathf.Cos(i*Mathf.PI/6)+upright*Mathf.Sin(i*Mathf.PI/6);
                for (int i=0;i<count;i++)
                {
                    var rim=hub+Radial(i)*radius;
                    Beam(paint,rim,hub+Radial(i+1)*radius,width,wheel ? width : .24f);
                    if (wheel && i%2==0) Beam(Oak,hub,rim,.071f,.081f);
                }
                if(wheel) Beam(Iron,hub-Vector3.forward*.25f,hub+Vector3.forward*.25f,.23f,.23f);
            }

            void TornBanner(float x,float z,float h,int paint)
            {
                Beam(Char,new(x,0,z),new(x+.34f,h,z),.11f,.12f,true);
                var top = new Vector3(x+.32f,h-.16f,z);
                var mid = top + new Vector3(.52f,-.15f,.13f);
                var end = mid + new Vector3(.45f,-.11f,-.19f);
                Face(paint,top,mid,mid-Vector3.up*.59f,top-Vector3.up*.62f);
                Face(paint,mid,end,mid-new Vector3(-.21f,.43f,.081f),mid-Vector3.up*.59f);
                Face(paint,mid-Vector3.up*.59f,mid+new Vector3(.39f,-.65f,-.15f),mid+new Vector3(.21f,-.43f,-.081f));
                Beam(Gold,top,mid,.038f,.038f);
                Beam(Char,top+new Vector3(-.12f,0,0),mid+new Vector3(.09f,.03f,0),.04f,.05f,true);
            }

            void Spillage(float x,float z,int color)
            {
                Rock(color,x,0,z,.73f,.82f);
                for (int i=0;i<28;i++)
                {
                    float t=Pick(-1,1), d=Pick(.2f,1.13f);
                    Rock(i%3==0 ? Straw : color,x+t*d,0,z+.84f*d,.078f,.094f);
                }
            }

            void Fort(string kind)
            {
                for(int sign=-1;sign<=1;sign+=2)
                {
                    float x=sign*2.09f;
                    if (kind is "wall" or "gate")
                    {
                        Masonry(x,-.34f,sign>0 ? 5 : 3,Brick);
                        Masonry(x,.24f,sign>0 ? 3 : 2,Slate);
                        if(kind=="gate")
                        {
                            Post(x+.11f,.59f,sign>0 ? 1.62f : 1.18f,Red,.26f);
                            Beam(Iron,new(x-.56f,.22f,.74f),new(x+.50f,.92f,.64f),.11f,.11f);
                            Block(Gold,x+.1f,.91f,.59f,.36f,.11f,.32f);
                            // Fallen leaf planks cling to the hinge strap, clear of the road.
                            for(int j=0;j<3;j++)
                                Beam(j==1 ? Char : Red,new(x-.41f+j*.26f,0,.63f),
                                    new(x-.24f+j*.26f,.77f+j*.19f,.52f),.205f,.084f,true);
                        }
                    }
                    else
                    {
                        bool pointed=kind=="stakes";
                        for(int i=-2;i<=2;i++)
                        {
                            float s=x+i*.24f;
                            Beam(i%2==0 ? Char : Oak,new(s,.02f,-.26f),
                                new(s+.075f,Pick(.53f,1.71f),pointed ? .57f : .02f),.19f,.16f,true);
                        }
                        Beam(Wood,new(x-.67f,.18f,.39f),new(x+.64f,.85f,.32f),.12f,.15f,true);
                    }
                    for(int i=0;i<11;i++)
                        Rock(i%2==0 ? Brick : Coal,sign*Pick(1.42f,2.71f),0,Pick(-.72f,.72f),Pick(.08f,.24f),Pick(.12f,.49f));
                }
            }

            void District(string kind)
            {
                switch(kind)
                {
                    case "base":
                    case "base2":
                    case "base3":
                        int tier=kind=="base" ? 1 : kind=="base2" ? 2 : 3;
                        Masonry(-1.68f,-1.32f,tier+2,Brick);
                        Masonry(1.68f,-1.32f,tier+1,Brick);
                        for(int i=0;i<tier;i++)
                        {
                            float x=-1.81f+i*1.56f;
                            Post(x,1.42f,1.46f+i*.18f,Red,.31f);
                            Block(Gold,x,.97f,1.42f,.42f,.095f,.42f);
                        }
                        BrokenRoof(.88f,.46f,tier==3 ? Jade : Tile);
                        TornBanner(-.59f,-1.12f,1.83f,Red);
                        break;
                    case "tower":
                        Post(1.18f,-1.12f,1.72f); Post(-1.23f,-1.12f,.91f);
                        Beam(Oak,new(-1.27f,.7f,-1.14f),new(1.33f,1.47f,-1.14f),.24f,.21f,true);
                        BrokenRoof(.54f,.69f,Red);
                        break;
                    case "beacon":
                        Masonry(.06f,.32f,4,Slate);
                        Ring(new(.03f,1.23f,.32f),.58f,.21f,9,Iron,false);
                        for (int i=-2;i<=2;i++)
                            Beam(Char,new(-.49f,1.14f,.28f+i*.13f),new(.41f,1.46f,.28f-i*.13f),.11f,.11f,true);
                        break;
                    case "house":
                        BrokenRoof(.85f,-.68f,Jade);
                        Post(-1.38f,.49f,1.47f,Red);
                        Post(-.48f,.49f,1.14f,Oak);
                        for(int i=0;i<4;i++) Block(i==3 ? Red : Oak,-.96f,.21f+.21f*i,.49f,.86f,.18f,.1f);
                        break;
                    case "camp":
                        // Tent canvas caught between one surviving ridge pole and its guy ropes.
                        Post(.56f,.21f,1.61f);
                        Face(Cloth,new(-1.34f,.52f,.84f),new(.56f,1.46f,.21f),new(1.29f,.3f,.72f));
                        Face(Red,new(-1.34f,.52f,.84f),new(.56f,1.46f,.21f),new(.43f,.61f,-.79f));
                        Beam(Straw,new(.56f,1.46f,.21f),new(1.82f,.12f,-1.32f),.057f,.057f);
                        TornBanner(-1.94f,-.27f,1.85f,Red);
                        break;
                    case "archery":
                        for(int i=0;i<6;i++)
                            Beam(i%2==0 ? Split : Wood,new(1.53f,.14f,-.77f),new(.28f+i*.26f,1.52f-.06f*i,-.61f),.063f,.071f);
                        Ring(new(-1.3f,.72f,.76f),.53f,.22f,11,Straw,true);
                        Block(Red,-1.3f,.72f,1.04f,.31f,.31f,.09f);
                        break;
                    case "drillGround":
                        for(int i=0;i<4;i++)
                            Post(-1.81f+i*.45f,-1.41f,1.18f+i*.14f,Oak,.16f);
                        Beam(Red,new(-2.04f,1.08f,-1.32f),new(.08f,.46f,-1.34f),.16f,.16f,true);
                        TornBanner(.68f,1.18f,1.69f,Red);
                        break;
                    case "stable":
                        Post(-1.93f,1.3f,1.31f);
                        Post(.34f,1.3f,1.09f);
                        Beam(Oak,new(-2.23f,1.25f,1.26f),new(.58f,.73f,1.26f),.18f,.15f,true);
                        for(int i=-2;i<3;i++) Beam(Straw,new(.77f,.12f,-1f+i*.14f),new(1.58f,1.11f,-1.04f-i*.15f),.24f,.21f,true);
                        break;
                    case "market":
                        Ring(new(1.52f,.73f,.94f),.65f,.16f,9,Wood,true);
                        Post(-1.89f,-.84f,1.54f);
                        for(int i=0;i<6;i++)
                        {
                            float x=-2.04f+i*.34f;
                            Vector3 Tip(float s) => new(s,1.37f-(s+2)*.28f,-.83f);
                            float d=Pick(.34f,.94f);
                            Face(i%2==0 ? Cloth : Red, Tip(x), Tip(x+.33f),new(x+.34f,.47f,d),new(x,.47f,d));
                        }
                        break;
                    case "clinic":
                        BrokenRoof(-1.01f,-.42f,Jade);
                        Post(1.67f,.69f,1.64f,Wood);
                        // Cracked ceramic medicine jar with its bronze neck.
                        Rock(Clay,1.61f,0,.71f,.65f,1.08f);
                        Ring(new(1.67f,1.12f,.69f),.28f,.12f,10,Gold,false);
                        break;
                    case "relayPost":
                        TornBanner(.96f,-.77f,1.89f,Cloth);
                        Beam(Oak,new(-1.53f,.12f,1.21f),new(.76f,1.21f,.99f),.31f,.17f,true);
                        Ring(new(-1.47f,.64f,1.08f),.58f,.11f,8,Iron,true);
                        break;
                    case "workshop":
                        Ring(new(-.74f,.85f,-.61f),.82f,.19f,10,Iron,true);
                        Ring(new(.83f,.72f,.58f),.54f,.15f,8,Oak,true);
                        Beam(Wood,new(-1.58f,.16f,.8f),new(.96f,1.45f,-.3f),.32f,.19f,true);
                        break;
                    case "smith":
                        for(int i=0;i<5;i++) Ring(new(-1.27f,.12f+i*.232f,-.92f),.6f-i*.046f,.25f,12-i,Clay,false);
                        Block(Iron,1.51f,.42f,.62f,.54f,.84f,.56f);
                        Block(Steel,1.51f,.94f,.62f,1.21f,.21f,.63f,.24f);
                        break;
                    case "farm":
                        Ring(new(-1.56f,.77f,.27f),.74f,.18f,9,Oak,true);
                        for(int i=0;i<4;i++) Beam(Straw,new(1.79f,.04f,1.78f-i*.58f),new(.92f,.61f,1.52f-i*.59f),.29f,.24f,true);
                        break;
                    case "granary":
                        for(int i=0;i<5;i++) Ring(new(-1.23f,.12f+i*.226f,-.92f),.9f,.15f,10-i, i==2 ? Iron : Oak,false);
                        Spillage(1.12f,.56f,Grain);
                        break;
                    case "lumber":
                        for(int i=0;i<6;i++)
                            Beam(i%2==0 ? Char : Wood,new(-2.03f,.17f+i*.08f,-1.18f+i*.27f),new(.86f,.56f+i*.16f,-1.09f+i*.15f),.31f,.32f,true);
                        Post(1.61f,.75f,1.26f,Oak,.42f);
                        break;
                    case "mine":
                        Post(.76f,-.93f,1.56f); Post(-1.24f,-.93f,1.22f);
                        Beam(Wood,new(-1.39f,.95f,-.96f),new(.98f,1.38f,-.96f),.28f,.19f,true);
                        Ring(new(-.41f,.93f,-.67f),.38f,.11f,10,Iron,true);
                        break;
                    case "quarry":
                    case "ore":
                        bool ore=kind=="ore";
                        for(int i=0;i<6;i++)
                        {
                            int paint=ore ? i%2==0 ? Iron : Clay : i%2==0 ? Light : Brick;
                            Rock(paint,1.57f-i*.57f,0,-.96f+Pick(-.41f,.42f),Pick(.45f,.81f),Pick(.69f,1.53f));
                        }
                        if(ore) Ring(new(1.39f,.68f,1.13f),.5f,.16f,7,Iron,true);
                        else Beam(Char,new(-2.17f,.26f,.33f),new(.41f,1.33f,.37f),.28f,.26f,true);
                        break;
                    case "dock":
                    case "shipyard":
                        for(int i=0;i<6;i++)
                        {
                            float x=-1.9f+.64f*i;
                            Beam(Oak,new(x,.12f,1.9f),new(x+.14f,Pick(.66f,1.17f),-.46f),.56f,.13f,true);
                        }
                        Post(-2.25f,1.38f,1.38f); Post(2.13f,-.65f,1.07f);
                        if(kind=="shipyard")
                            for(int i=0;i<4;i++) Beam(Char,new(.74f-i*.64f,.13f,-1.17f),new(1.18f-i*.64f,1.46f,-.59f),.13f,.19f,true);
                        else Ring(new(-2.21f,1.18f,1.42f),.26f,.12f,9,Straw,false);
                        break;
                }
            }

            internal Mesh Build(string kind)
            {
                if (kind is "gate" or "wall" or "palisade" or "stakes") Fort(kind);
                else if (kind=="trap")
                {
                    for(int i=0;i<4;i++)
                        Beam(i==2 ? Iron : Wood,new(-1.54f,0,-1.34f+i*.54f),new(1.63f,.96f,1.11f-i*.56f),.31f,.23f,true);
                    Ring(new(-1.34f,.34f,.56f),.71f,.15f,8,Straw,false);
                }
                else
                {
                    District(kind);
                    if(vertices.Count==0) return null;
                    // Use the two heaps as supports for fallen purlins. Vary the
                    // impact side and grade so neighbouring sites have distinct silhouettes.
                    float left=Pick(-1.54f,-.86f), right=Pick(.81f,1.57f);
                    float back=Pick(-1.05f,-.23f),front=Pick(.27f,1.11f);
                    if(kind is "camp" or "house" or "beacon" or "mine" or "quarry" or "clinic")
                        (front,back)=(back,front);
                    Heap(left,front);
                    Heap(right,back,kind=="farm" ? Straw : kind is "ore" or "quarry" ? Slate : Coal);
                    Beam(Char,new(left-.76f,.13f,front+.69f),new(left+.62f,.99f,front-.47f),.22f,.2f,true);
                    Beam(Oak,new(right-.67f,.89f,back-.45f),new(right+.84f,.12f,back+.86f),.16f,.17f,true);
                    for(int i=0;i<14;i++)
                        Block(i%3==0 ? Tile : Coal,Pick(-2.51f,2.51f),.06f,Pick(-1.94f,1.94f),.29f,.12f,.22f,Pick(0,Mathf.PI));
                }
                var result=new Mesh { name=kind+" rubble" };
                result.SetVertices(vertices);
                result.SetColors(colors);
                result.SetUVs(0,surface);
                result.SetTriangles(indices,0);
                result.RecalculateNormals();
                return result;
            }
        }
    }
}
