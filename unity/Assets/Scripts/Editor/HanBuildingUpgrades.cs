using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Editor
{
    // Author in the same metres as the Han districts: +X along the eaves,
    // -Y toward the entrance, +Z up. Bake a single static subasset per tier.
    // The original rig, including the gates, hoists and wheels, stays independent.
    internal sealed class HanBuildingUpgrades
    {
        const int Tile = 0x24505B, Jade = 0x367567, Edge = 0x528487, Ink = 0x173444,
            Red = 0x9D3426, Silk = 0xBA2130, Ember = 0xE45129, Oak = 0xBE7140,
            Timber = 0x84432C, Beam = 0x512924, Cream = 0xFDE5AD, Straw = 0xD69B43,
            Gold = 0xECB34C, Iron = 0x424A55, Steel = 0xA8B6C1, Stone = 0x777D80,
            Ashlar = 0xA7A497, Leaf = 0x668C4A, Water = 0x64BCBF;

        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<Vector2> surface = new List<Vector2>();
        readonly List<int> triangles = new List<int>();
        static readonly Vector3 Up = Vector3.forward; // authoring space

        internal static Mesh Bake(string id, bool high)
        {
            var detail = new HanBuildingUpgrades();
            detail.District(id, high);
            if (detail.points.Count == 0) return null;
            var mesh = new Mesh { name = id + (high ? " III" : " II") };
            mesh.SetVertices(detail.points);
            mesh.SetColors(detail.colors);
            mesh.SetUVs(0, detail.surface);
            mesh.SetTriangles(detail.triangles, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        void Vertex(Vector3 p, int paint)
        {
            points.Add(new Vector3(-p.x, p.z, -p.y));
            int dye = paint is Red or Silk ? 255 : paint is Tile or Jade or Edge ? 96 : 0;
            colors.Add(new Color32((byte)(paint >> 16), (byte)(paint >> 8), (byte)paint, (byte)dye));
            surface.Add(paint is Gold or Steel or Iron ? new Vector2(.76f,.31f) : new Vector2(.02f,.74f));
        }

        void Face(int paint, Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
        {
            int n = points.Count;
            Vertex(a, paint); Vertex(b, paint); Vertex(c, paint);
            // Unity's import reflects the model, including triangle winding.
            triangles.Add(n); triangles.Add(n+2); triangles.Add(n+1);
            if (d == null) return;
            Vertex(d.Value, paint);
            triangles.Add(n); triangles.Add(n+3); triangles.Add(n+2);
        }

        void Box(int paint, float x, float y, float z, float w, float d, float h)
        {
            var a = new Vector3(x-w/2, y-d/2, z-h/2);
            var b = a + Vector3.right*w;
            var c = b + Vector3.up*d;
            var e = a + Vector3.up*d;
            var dz = Up*h;
            Face(paint,a,e,c,b); Face(paint,a+dz,b+dz,c+dz,e+dz);
            Face(paint,a,b,b+dz,a+dz); Face(paint,b,c,c+dz,b+dz);
            Face(paint,c,e,e+dz,c+dz); Face(paint,e,a,a+dz,e+dz);
        }

        void Rod(int paint, Vector3 a, Vector3 b, float r, float top = -1, int sides = 6)
        {
            if (top < 0) top = r;
            var axis = (b-a).normalized;
            var u = Vector3.Cross(axis, Mathf.Abs(axis.z) < .9f ? Up : Vector3.up).normalized;
            var v = Vector3.Cross(axis,u);
            Vector3 p = u;
            for (int i=1; i<=sides; i++)
            {
                float angle = 2*Mathf.PI*i/sides;
                var q = i == sides ? u : u*Mathf.Cos(angle) + v*Mathf.Sin(angle);
                Face(paint, a, a+q*r, a+p*r);
                Face(paint, a+p*r, a+q*r, b+q*top, b+p*top);
                Face(paint, b, b+p*top, b+q*top);
                p = q;
            }
        }

        void Column(int color, float x, float y, float z, float height, float radius, float top = -1, int sides = 8)
            => Rod(color, new(x,y,z), new(x,y,z+height), radius, top, sides);

        // Hipped roof with lifted corners, contrasting fascia and ridge finials.
        void Roof(float x, float y, float z, float w, float d, float h, int paint = Tile)
        {
            float ridge = Mathf.Max(.113f*w, w*.5f-.356f*d);
            for (int s=-1; s<=1; s+=2)
            {
                Vector3 Eave(float k) => new Vector3(x+k*w*.5f,y+s*d*.5f,z+.28f*h*k*k*k*k);
                Vector3 Mid(float k) => new Vector3(x+k*(w*.25f+ridge*.5f),y+s*d*.25f,z+h*(.329f+.076f*k*k*k*k));
                for (int i=-5; i<5; i++)
                {
                    float k=i*.2f;
                    var a=Eave(k); var b=Eave(k+.2f);
                    var m=Mid(k); var n=Mid(k+.2f);
                    var p=new Vector3(x+k*ridge,y,z+h);
                    var q=p+Vector3.right*(ridge*.2f);
                    int tone = i%2==0 ? paint : paint==Jade ? 0x2E675E : 0x214A58;
                    Face(tone,a,b,n,m);
                    Face(tone,m,n,q,p);
                    Face(Edge,a-Up*.1f,b-Up*.1f,b,a);
                    Face(Gold,a-Up*.145f,b-Up*.145f,b-Up*.1f,a-Up*.1f);
                    var rib = Vector3.right*.023f;
                    Face(Edge,a+Up*.013f-rib,a+Up*.013f+rib,m+Up*.016f+rib,m+Up*.016f-rib);
                    Face(Edge,m+Up*.016f-rib,m+Up*.016f+rib,p+rib,p-rib);
                }
                var tip = new Vector3(x+s*ridge, y, z+h);
                var left = new Vector3(x+s*w*.5f,y-d*.5f,z+.28f*h);
                var right = left+Vector3.up*d;
                var low = new Vector3(x+s*(w*.25f+ridge*.5f),y-d*.25f,z+h*.405f);
                var high = low+Vector3.up*(d*.5f);
                Face(paint,left,right,high,low);
                Face(paint,low,high,tip);
                Face(Edge,left-Up*.145f,right-Up*.145f,right,left);
                Rod(Edge,left,low,.052f); Rod(Edge,right,high,.052f);
                Rod(Edge,low,tip,.052f); Rod(Edge,high,tip,.052f);
                Rod(Gold,tip,tip+new Vector3(.15f*s,0,.2f),.085f,.03f);
            }
            Box(Ink,x,y,z-.087f,w*.88f,d*.87f,.11f);
            Box(Gold,x,y,z+h,ridge*2,.136f,.115f);
        }

        void Lamp(float x, float y, float z)
        {
            Column(Gold,x,y,z-.59f,.61f,.058f);
            Column(Ember,x,y,z-.49f,.175f,.099f,.17f);
            Column(Ember,x,y,z-.315f,.185f,.17f,.099f);
            Column(Gold,x,y,z-.34f,.048f,.173f);
        }

        void Porch(float x, float y, float z, float w, float d, float h, int tile = Tile)
        {
            for (int s=-1; s<=1; s+=2)
            {
                for (int t=-1; t<=1; t+=2)
                {
                    float a=x+s*w*.398f, b=y+t*d*.34f;
                    Box(Timber,a,b,z+h*.5f,.142f,.142f,h);
                    Box(Stone,a,b,z+.095f,.219f,.219f,.203f);
                    Box(Red,a,b,z+h-.218f,.275f,.289f,.16f);
                }
                Box(Beam,x,y+s*d*.34f,z+h-.192f,w*.91f,.154f,.154f);
            }
            Roof(x,y,z+h,w,d,Mathf.Min(w*.239f,d*.345f),tile);
        }

        void Arch(float x, float y, float z, float w, float h, int tile = Tile)
        {
            for (int s=-1; s<=1; s+=2)
            {
                float a=x+s*w*.359f;
                Box(Red,a,y,z+h*.5f,.185f,.226f,h);
                Box(Stone,a,y,z+.167f,.321f,.336f,.334f);
                Box(Gold,a,y,z+h-.477f,.217f,.269f,.063f);
                Lamp(a-.24f*s,y-.223f,z+h-.214f);
            }
            Box(Beam,x,y,z+h-.202f,w*.92f,.296f,.216f);
            Box(Gold,x,y-.181f,z+h-.246f,w*.279f,.09f,.342f);
            Box(Ink,x,y-.24f,z+h-.246f,w*.248f,.05f,.246f);
            Roof(x,y,z+h,w,1.19f,.55f,tile);
        }

        void Loft(float x, float y, float z, float w, float d, float h, int tile = Tile)
        {
            Box(Beam,x,y,z,w+.238f,d+.223f,.142f);
            Box(Red,x,y,z+h*.5f,w,d,h);
            for (int s=-1; s<=1; s+=2)
            {
                float face=y+s*d*.5f;
                Box(Beam,x,face,z+h*.62f,w*.94f,.088f,h*.54f);
                for (int i=-2; i<=2; i++)
                    Box(Cream,x+i*w*.171f,face+s*.053f,z+h*.62f,w*.126f,.056f,h*.38f);
                Box(Gold,x,face,z+h*.31f,w+.11f,.158f,.071f);
                Box(Beam,x+s*w*.5f,y,z+h*.62f,.114f,d*.81f,h*.56f);
                for (int i=-1; i<=1; i++)
                    Box(Cream,x+s*(w*.5f+.052f),y+i*d*.251f,z+h*.62f,.066f,d*.173f,h*.38f);
            }
            Roof(x,y,z+h,w+.658f,d+.716f,h*.55f,tile);
        }

        void Awning(float x,float y,float z,float w,float d,int cloth)
        {
            for (int i=0; i<7; i++)
            {
                int c=i%2==0 ? cloth : Cream;
                float a=x+(i/7f-.5f)*w, b=a+w/7;
                var p=new Vector3(a,y-d*.5f,z);
                var q=new Vector3(b,y-d*.5f,z);
                var rise=new Vector3(0,d,.38f);
                Face(c,p,q,q+rise,p+rise);
                Face(c,p-Up*.185f,q-Up*.185f,q,p);
            }
            for(int s=-1;s<=1;s+=2)
            {
                float a=x+s*w*.43f;
                Box(Timber,a,y-d*.45f,z*.5f,.091f,.091f,z+.04f);
                Box(Timber,a,y+d*.45f,(z+.36f)*.5f,.091f,.091f,z+.36f);
            }
        }

        void Pennant(float x,float y,float z,float dir,int color=Silk)
        {
            Column(Timber,x,y,z,1.62f,.052f);
            Column(Gold,x,y,z+1.57f,.238f,.098f,.01f);
            var a = new Vector3(x,y,z+1.51f);
            var b = a+new Vector3(.47f*dir,-.115f,-.034f);
            var c = a+new Vector3(.936f*dir,.055f,-.13f);
            Face(color,a,a-Up*.65f,b-Up*.61f,b);
            Face(color,b,b-Up*.61f,c-Up*.38f,c);
            Face(Gold,a-Up*.71f,a-Up*.65f,b-Up*.61f,b-Up*.67f);
            Face(Gold,b-Up*.67f,b-Up*.61f,c-Up*.38f,c-Up*.44f);
        }

        void District(string id, bool high)
        {
            switch (id)
            {
                case "house":
                    Arch(.41f,-2.52f,0,2.82f,1.84f);
                    if (high) Loft(.441f,.863f,2.714f,2.53f,1.49f,1.27f);
                    break;
                case "market":
                    Awning(-1.93f,-2.081f,1.71f,2.361f,1.375f,Ink);
                    Awning(1.93f,-2.081f,1.71f,2.361f,1.375f,Straw);
                    if (high)
                    {
                        Loft(0,1.399f,2.795f,4.61f,1.55f,1.43f);
                        for (int i=-2; i<=2; i++) Lamp(i*.917f,.326f,4.12f);
                    }
                    break;
                case "clinic":
                    // Drying racks over the herb beds, below the swinging gourd.
                    Porch(2.064f,-1.942f,0,2.123f,1.78f,1.846f,Jade);
                    for (int i=0; i<2; i++)
                    {
                        float z=.979f+i*.429f;
                        Box(Timber,2.069f,-1.961f,z,1.682f,.797f,.073f);
                        for(int j=0; j<4; j++)
                            Column((j+i)%2==0 ? Leaf : Straw,1.463f+j*.396f,-2.067f,z,.204f,.17f,.093f);
                    }
                    if (high)
                    {
                        Loft(.416f,.81f,3.193f,3.166f,1.829f,1.336f,Jade);
                        // Brass medicine gourd above the dispensary roof.
                        Column(Gold,.416f,.81f,5.221f,.318f,.193f,.321f);
                        Column(Gold,.416f,.81f,5.539f,.231f,.321f,.108f);
                        Column(Silk,.416f,.81f,5.77f,.081f,.133f);
                        Column(Gold,.416f,.81f,5.851f,.179f,.102f,.221f);
                        Column(Gold,.416f,.81f,6.03f,.212f,.221f,.057f);
                    }
                    break;
                case "relayPost":
                    Arch(.795f,-2.36f,0,2.712f,2.179f);
                    if (high)
                    {
                        Loft(.795f,1.022f,4.918f,1.81f,1.441f,1.33f);
                        Pennant(.795f,1.022f,6.87f,-1,Ink);
                    }
                    break;
                case "camp":
                    for (int s=-1; s<=1; s+=2)
                    {
                        float x=2.65f*s;
                        Porch(x,1.965f,0,1.418f,1.595f,2.89f);
                        Box(Oak,x,1.965f,1.688f,1.403f,1.372f,.167f);
                        Box(Red,x,1.357f,2.127f,1.362f,.128f,.161f);
                    }
                    if (high) Arch(.029f,-2.59f,0,3.44f,2.702f);
                    break;
                case "drillGround":
                    Porch(2.161f,2.117f,0,2.892f,1.928f,2.368f);
                    if (high)
                    {
                        Loft(-1.286f,1.75f,3.012f,2.861f,1.629f,1.283f);
                        Pennant(-1.286f,1.75f,4.92f,1);
                    }
                    break;
                case "archery":
                    for(int s=-1; s<=1; s+=2)
                    {
                        float x=2.91f*s;
                        Pennant(x,.261f,1.325f,-s);
                        Column(Timber,x,.261f,.124f,1.32f,.074f);
                        Column(Timber,x,-.163f,.124f,1.24f,.279f,.323f);
                        Column(Gold,x,-.163f,1.216f,.082f,.339f);
                        for(int j=-1; j<=1; j++)
                        {
                            var start=new Vector3(x+j*.096f,-.164f,1.332f);
                            var tip=start+new Vector3(j*.14f,j*.192f,.963f+.127f*j);
                            Rod(Straw,start,tip,.044f);
                            Rod(Silk,tip-Up*.248f,tip,.082f,.044f);
                        }
                    }
                    if (high)
                        for (int j=-1; j<=1; j++)
                            Awning(j*2,-2.182f,2.209f,1.958f,1.771f,j==0 ? Silk : Ink);
                    break;
                case "mine":
                    Porch(2.026f,-1.658f,.221f,2.576f,1.911f,1.648f);
                    if (high)
                    {
                        Loft(-1.392f,-.17f,4.355f,1.959f,1.421f,1.286f);
                        Lamp(-1.392f,-1.168f,5.467f);
                    }
                    break;
                case "workshop":
                    Porch(-2.747f,1.138f,.212f,1.736f,2.513f,2.101f);
                    // Timber portal carrying the axle bearings in front of both gears.
                    Box(Timber,-1.236f,-1.842f,3.038f,4.449f,.234f,.207f);
                    for (int s=-1; s<=1; s+=2)
                    {
                        float x=-1.236f+s*1.901f;
                        Box(Red,x,-1.842f,1.606f,.214f,.21f,2.836f);
                        Box(Gold,x,-1.842f,2.893f,.273f,.261f,.139f);
                        Rod(Timber,new(x,-1.842f,2.65f),new(x,-2.537f,.223f),.091f);
                    }
                    Rod(Iron,new(-1.735f,-1.843f,1.62f),new(-1.735f,-1.843f,3.079f),.074f);
                    Rod(Gold,new(-1.735f,-1.517f,1.62f),new(-1.735f,-1.946f,1.62f),.167f);
                    if (high)
                    {
                        // Spoked wheel hangs from the mechanics' loft.
                        Loft(.67f,.983f,3.836f,3.134f,1.849f,1.437f);
                        for (int i=0; i<12; i++)
                        {
                            Vector3 Rim(int j) => new Vector3(.67f+.606f*Mathf.Cos(j*Mathf.PI/6),
                                                             -.121f,4.511f+.606f*Mathf.Sin(j*Mathf.PI/6));
                            Rod(Gold,Rim(i),Rim(i+1),.087f);
                            if (i%2==0) Rod(Oak,new(.67f,-.121f,4.511f),Rim(i),.063f);
                        }
                    }
                    break;
                case "farm":
                    // Irrigation channel branching off from the wheel's trough.
                    for (int i=0; i<6; i++)
                        Box(Timber,1.051f*i-1.776f,-1.013f,.633f,.111f,.233f,.887f);
                    Box(Timber,.862f,-1.013f,1.074f,5.457f,.321f,.166f);
                    Box(Water,.862f,-1.013f,1.167f,5.447f,.213f,.047f);
                    Box(Timber,-1.776f,.746f,1.068f,.326f,3.421f,.162f);
                    Box(Water,-1.776f,.75f,1.163f,.218f,3.39f,.042f);
                    Box(Timber,-1.776f,2.44f,.723f,.221f,.212f,.69f);
                    if (high)
                    {
                        Porch(3.141f,-1.737f,.186f,1.836f,1.795f,2.055f);
                        Box(Oak,3.147f,-1.825f,.879f,1.705f,1.289f,.143f);
                        for (int i=0; i<3; i++)
                            Column(Straw,2.662f+i*.487f,-1.783f,.939f,.614f,.235f,.136f);
                        // A second header distributes the water across the far grain rows.
                        Box(Timber,.456f,.887f,1.144f,4.623f,.261f,.166f);
                        Box(Water,.456f,.887f,1.247f,4.618f,.194f,.061f);
                        for(int i=0;i<3;i++)
                            Box(Timber,-1.121f+i*1.51f,.887f,.632f,.131f,.235f,1.003f);
                    }
                    break;
                case "granary":
                    Porch(1.369f,-2.021f,.22f,3.225f,1.755f,1.861f,Jade);
                    if (high)
                    {
                        // Vented crown and golden bands on each silo.
                        for (int i=0; i<2; i++)
                        {
                            float x=i==0 ? -1.457f : 1.537f, y=i==0 ? .569f : .807f, z=i==0 ? 4.047f : 3.528f;
                            Column(Timber,x,y,z,1.238f,.762f,.719f,12);
                            Column(Gold,x,y,z+.429f,.168f,.803f,.803f,12);
                            Column(Edge,x,y,z+1.161f,.164f,1.089f,1.109f,12);
                            Column(Tile,x,y,z+1.321f,.739f,1.133f,.121f,12);
                            Column(Gold,x,y,z+1.928f,.534f,.237f,.008f);
                        }
                    }
                    break;
                case "lumber":
                    Porch(2.493f,-1.751f,0,1.921f,2.427f,2.017f);
                    if (high)
                    {
                        // A gantry spans the moving saw rather than touching its blade.
                        for (int s=-1; s<=1; s+=2)
                        {
                            Box(Timber,-.47f,-1.37f+s*1.21f,1.737f,.192f,.186f,3.471f);
                            Rod(Oak,new(-.47f,-1.37f+s*1.21f,2.539f),new(-.47f-s*.915f,-1.37f+s*1.21f,3.44f),.083f);
                            Box(Red,-.47f,-1.37f+s*1.21f,3.412f,3.276f,.22f,.191f);
                        }
                        Roof(-.47f,-1.37f,3.523f,3.492f,2.93f,.817f);
                    }
                    break;
                case "quarry":
                    Porch(-1.788f,-2.087f,.216f,2.738f,1.712f,1.978f);
                    if (high)
                    {
                        Porch(-1.237f,1.836f,1.511f,3.557f,2.203f,2.416f);
                        Box(Beam,-1.237f,1.836f,2.813f,3.31f,1.966f,.201f);
                        Box(Red,-1.237f,.963f,3.316f,3.187f,.153f,.152f);
                        Pennant(1.649f,-.66f,4.186f,1);
                    }
                    break;
                case "ore":
                    Porch(-2.334f,-1.739f,0,2.036f,2.133f,1.982f);
                    if (high)
                    {
                        // Extend the portal; maintain clearance for the ore cart.
                        Arch(0,-3.393f,0,3.545f,2.871f);
                        for (int s=-1; s<=1; s+=2)
                            Box(Red,1.278f*s,-2.231f,2.497f,.188f,2.401f,.206f);
                    }
                    break;
                case "dock":
                    Column(Timber,-3.442f,-.732f,.681f,3.441f,.148f);
                    Rod(Red,new(-3.85f,-.732f,3.751f),new(-1.691f,-.732f,3.751f),.14f);
                    Rod(Oak,new(-3.442f,-.732f,2.233f),new(-2.141f,-.732f,3.751f),.091f);
                    Column(Straw,-1.816f,-.732f,2.286f,1.47f,.029f);
                    Box(Timber,-1.816f,-.732f,1.984f,.68f,.651f,.669f);
                    Box(Gold,-1.816f,-.732f,1.984f,.712f,.673f,.086f);
                    if (high)
                    {
                        Loft(.898f,1.138f,3.619f,2.885f,1.498f,1.217f);
                        Pennant(-3.442f,-.732f,4.022f,1,Ink);
                    }
                    break;
                case "shipyard":
                    Porch(-.836f,1.695f,.705f,5.68f,2.227f,2.368f);
                    if (high)
                    {
                        Roof(0,-1.867f,4.842f,8.726f,2.013f,.77f);
                        for (int s=-1; s<=1; s+=2)
                            Lamp(3.181f*s,-2.639f,4.794f);
                    }
                    break;
                case "smith":
                    for(int j=0; j<3; j++)
                        Column(j==1 ? Iron : Gold,-1.832f,.48f,4.091f+j*.327f,.333f,.673f,.628f,12);
                    Column(Iron,-1.832f,.48f,5.068f,.233f,.726f,.786f,12);
                    Column(0x212532,-1.832f,.48f,5.292f,.024f,.556f,.553f,12);
                    if (high)
                    {
                        Loft(1.062f,1.185f,3.322f,2.649f,1.527f,1.308f);
                        Lamp(.062f,.183f,4.431f);
                        Lamp(2.062f,.183f,4.431f);
                    }
                    break;
                case "stable":
                    Arch(0,-2.919f,0,2.982f,2.101f);
                    if (high)
                    {
                        Loft(0,.93f,3.821f,4.336f,1.953f,1.481f);
                        Box(Beam,0,-.192f,3.982f,4.292f,.659f,.192f);
                        for(int j=-2; j<=2; j++)
                        {
                            Column(Straw,.82f*j,-.257f,4.041f,.779f,.284f,.229f);
                            Column(Timber,.82f*j,-.257f,4.408f,.068f,.272f);
                        }
                    }
                    break;
                default:
                    Fortification(id, high);
                    break;
            }
        }

        void Fortification(string id, bool high)
        {
            switch (id)
            {
                case "tower":
                    Box(Stone,0,0,.921f,3.058f,3.051f,1.201f);
                    Box(Ashlar,0,0,1.541f,3.274f,3.264f,.154f);
                    for(int s=-1; s<=1; s+=2)
                    {
                        Box(Red,s*.997f,-1.563f,1.059f,.588f,.074f,.921f);
                        Box(Gold,s*.997f,-1.609f,.671f,.569f,.048f,.081f);
                    }
                    if (high) Loft(0,0,6.369f,2.338f,2.096f,1.39f);
                    break;
                case "beacon":
                    for(int i=0; i<3; i++)
                    {
                        float span=3.812f-i*.372f;
                        Box(i==1 ? Iron : Gold,0,0,.438f+.794f*i,span,span,.173f);
                    }
                    for(int s=-1; s<=1; s+=2)
                    for(int t=-1; t<=1; t+=2)
                    {
                        float x=1.345f*s,y=1.345f*t;
                        Column(Timber,x,y,3.039f,.767f,.139f,.169f);
                        Column(Gold,x,y,3.783f,.177f,.178f,.253f);
                        if (high)
                        {
                            Column(Iron,x,y,3.96f,.413f,.202f,.471f);
                            Column(Gold,x,y,4.361f,.121f,.48f);
                            var spark=new Vector3(x+.12f*t,y,4.917f);
                            Rod(Ember,new(x,y,4.462f),spark,.367f,.221f);
                            Rod(Ember,spark,new(x-.128f*t,y,5.428f),.213f,.01f);
                            Rod(0xFFCC41,new(x,y-.135f,4.479f),new(x+.183f*s,y-.25f,5.095f),.286f,.012f);
                        }
                    }
                    break;
                case "gate":
                    for(int s=-1; s<=1; s+=2)
                    for(int t=-1; t<=1; t+=2)
                    {
                        float x=2.684f*s,y=1.776f*t;
                        Box(Stone,x,y,.194f,1.921f,.651f,.387f);
                        Box(Ashlar,x,y,.421f,1.785f,.564f,.128f);
                        Roof(x,y,2.421f,1.809f,1.266f,.432f);
                    }
                    if (high) Loft(0,0,5.719f,3.153f,1.883f,1.408f);
                    break;
                case "wall":
                    for(int s=-1; s<=1; s+=2)
                    {
                        Box(Stone,0,s*1.069f,.419f,5.998f,.465f,.837f);
                        Box(Ashlar,0,s*1.074f,.847f,5.998f,.49f,.144f);
                        for(int i=-2; i<=2; i++)
                        {
                            Box(Iron,i*1.244f,s*1.077f,1.548f,.208f,.293f,1.36f);
                            Box(Gold,i*1.244f,s*1.101f,2.119f,.241f,.321f,.118f);
                        }
                    }
                    if (high) Porch(0,0,2.362f,3.688f,1.887f,1.792f);
                    break;
                case "palisade":
                    for(int s=-1; s<=1; s+=2)
                    {
                        Box(Iron,0,s*.236f,.868f,6.071f,.128f,.261f);
                        for(int j=-3; j<=3; j++)
                        {
                            float x=j*.862f;
                            Rod(Steel,new(x,s*.211f,1.078f),new(x,s*.672f,1.663f),.092f,.005f);
                        }
                        for(int i=-2; i<=2; i++)
                        {
                            float x=i*1.277f;
                            Rod(Timber,new(x,s*.912f,.101f),new(x,s*.229f,1.279f),.111f);
                            Box(Gold,x,s*.351f,1.192f,.272f,.153f,.129f);
                        }
                    }
                    if (high)
                    {
                        for(int i=-2; i<=2; i++)
                            Column(Timber,i*1.294f,.528f,0,2.653f,.11f);
                        Box(Oak,0,.528f,1.94f,5.921f,.751f,.164f);
                        Box(Red,0,.528f,2.527f,5.935f,.133f,.164f);
                        Pennant(-2.588f,.528f,2.517f,1);
                    }
                    break;
                case "stakes":
                    for(int s=-1; s<=1; s+=2)
                    {
                        float x=.891f*s;
                        for(int t=-1; t<=1; t+=2)
                        {
                            var p=new Vector3(x,.784f*t,.096f);
                            var q=new Vector3(x,-.826f*t,1.413f);
                            Rod(Timber,p,q,.153f,.123f);
                            Rod(Steel,q,q+new Vector3(0,-.408f*t,.31f),.139f,.005f);
                        }
                        Box(Iron,0,s*.332f,.682f,4.309f,.12f,.155f);
                    }
                    if (high)
                        for(int i=-2; i<=2; i++)
                        {
                            float x=i*.89f;
                            Column(Red,x,0,.624f,1.094f,.143f,.103f);
                            Column(Gold,x,0,1.56f,.156f,.129f);
                            Column(Steel,x,0,1.714f,.401f,.142f,.008f);
                        }
                    break;
            }
        }
    }
}
