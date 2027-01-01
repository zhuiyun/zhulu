# Exercise the actual IMGUI theme and menu button with synthetic pointer events,
# independent of the rendering device. World and battle logic have separate probes.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Presentation'
$menu = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/Bootstrap/GameMenu.cs"))
$button = $menu.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -in 'Btn','JewelButton'
}
$probe = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float a,float b,float w,float h){x=a;y=b;width=w;height=h;}
        public Vector2 center=>new Vector2(x+width/2,y+height/2);
        public bool Contains(Vector2 p)=>p.x>=x && p.x<x+width && p.y>=y && p.y<y+height;
    }
    public enum EventType { MouseDown, MouseDrag, MouseUp, Repaint, Ignore, Used }
    public enum FocusType { Passive }
    public enum TextAnchor { MiddleCenter }
    public class Event
    {
        public static Event current;
        public EventType type,rawType;
        public int button;
        public Vector2 mousePosition;
        public EventType GetTypeForControl(int id)=>type;
        public void Use()=>type=EventType.Used;
    }
    public static class GUIUtility
    {
        public static int hotControl,sequence;
        public static int GetControlID(int hint,FocusType focus,Rect r)=>++sequence;
    }
    public static class Mathf
    {
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static int FloorToInt(float v)=>(int)Math.Floor(v);
        public static float Clamp01(float v)=>Math.Clamp(v,0,1);
    }
    public struct Color32
    {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;}
    }
    public struct Color
    {
        public int rgb;
        public static Color Lerp(Color a,Color b,float t)=>a;
        public static Color white=>new Color{rgb=0xffffff};
        public static implicit operator Color(Color32 c)=>new Color{rgb=(c.r<<16)|(c.g<<8)|c.b};
    }
    public class Font {}
    public class GUIStyle { public int fontSize; public Font font; }
    public enum ScaleMode { StretchToFill }
    public enum TextureFormat { RGBA32 }
    public enum TextureWrapMode { Clamp }
    public enum FilterMode { Bilinear }
    public class Texture2D
    {
        public static Texture2D whiteTexture;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public string name;
        public static int uploads;
        public int width,height;
        public Color32[] pixels;
        public int RGB(int x,int y)
        {
            var c=pixels[(height-y-1)*width+x];
            return (c.r<<16)|(c.g<<8)|c.b;
        }
        public Texture2D(int w,int h,TextureFormat f,bool mip,bool linear){width=w;height=h;}
        public void SetPixels32(Color32[] data)
        {
            pixels=data;
            if(name=="OrchardFace")
            {
                if(data.Length!=width*height)throw new Exception("bad dimensions");
                for(int y=15;y<85;y++)
                for(int x=width/4;x<width*3/4;x++)
                    if(pixels[y*width+x].a!=255)throw new Exception("transparent button seam");
                return;
            }
            for(int tile=0;tile<4;tile++)
            {
                int opaque=0;
                for(int i=0;i<data.Length;i++) if(i%256/64==tile && data[i].a>128) opaque++;
                if(opaque<400) throw new Exception("empty action icon "+tile);
            }
        }
        public void Apply(bool mip,bool release) { uploads++; }
    }
    public class TextAsset { public byte[] bytes; }
    public class Object { public static void Destroy(Texture2D t){} }
    public static class Resources
    {
        public static T Load<T>(string path)=>default;
        public static void UnloadAsset(TextAsset t){}
    }
    public static class ImageConversion { public static bool LoadImage(Texture2D t,byte[] b,bool release)=>true; }
    public static class Debug { public static void LogError(string message)=>throw new Exception(message); }
    public static class GUI
    {
        public static bool enabled=true,changed;
        public static Color color;
        public static List<int> fills=new();
        public static Rect uv;
        public static Texture2D face;
        public static void DrawTexture(Rect r,Texture2D t)
        {
            if(t.name!="OrchardFace" || r.width<=0 || r.height<=0)throw new Exception("bad face");
            face=t;
            fills.Add(t.RGB(t.width/2,t.height/2));
        }
        public static void DrawTexture(Rect r,Texture2D t,ScaleMode m,bool a,float f,Color c,float border,float radius)
        {
            if(radius<0 || r.width<=0 || r.height<=0) throw new Exception("bad rounded rect");
            fills.Add(c.rgb);
        }
        public static void DrawTextureWithTexCoords(Rect r,Texture2D t,Rect area,bool blend)=>uv=area;
    }
}
namespace Zhulu.Presentation
{
    public class ControlProbe
    {
        /* button */
        enum Page {Home,Setup}
        Page _page=Page.Setup;
        void HomeCaption(Rect r,string text,int size) { labelY=r.y; }
        int cues;
        float labelY;
        Color caption;
        void MenuCue(string key)=>cues++;
        void Label(Rect r,string text,int size,Color color,TextAnchor anchor,bool literal=false,bool bold=false) { labelY=r.y; caption=color; }
        static void Check(bool ok,string why) { if(!ok) throw new Exception(why); }
        static void Pointer(EventType type,float x)
        {
            GUIUtility.sequence=0;
            GUI.fills.Clear();
            Event.current=new Event{type=type,rawType=type,mousePosition=new Vector2(x,20)};
        }
        bool Button(EventType type,float x,bool disabled=false)
        {
            Pointer(type,x);
            bool clicked=Btn(0,0,100,44,"确认建造",active:true,disabled:disabled);
            Check(!ChibiTheme.Tap(new Rect(105,0,90,44),true,out bool over) && !over,"adjacent button took pointer");
            return clicked;
        }
        public static void Run()
        {
            var p=new ControlProbe();
            p.Button(EventType.MouseDown,20);
            p.Button(EventType.Repaint,20);
            Check(Math.Abs(p.labelY-2f)<.001f && p.caption.rgb==0xfffbef && GUI.fills.Count==2 && GUI.fills[1]!=0xffbf4f,"missing pressed text shift");
            p.Button(EventType.MouseDrag,135);
            p.Button(EventType.Repaint,135);
            Check(p.labelY==0 && !p.Button(EventType.MouseUp,135) && GUIUtility.hotControl==0,"released outside");
            p.Button(EventType.MouseDown,20,true);
            p.Button(EventType.Repaint,20,true);
            Check(GUI.fills.Count==1 && p.labelY==0 && p.caption.rgb==0x7d6e63,"disabled face moves");
            Check(!p.Button(EventType.MouseUp,20) && p.cues==0,"enabled during hold");
            p.Button(EventType.MouseDown,20);
            Check(!p.Button(EventType.MouseUp,20,true) && p.cues==0 && GUIUtility.hotControl==0,"disabled during hold");
            p.Button(EventType.MouseDown,20);
            p.Button(EventType.Ignore,20);
            Check(!p.Button(EventType.MouseUp,20) && p.cues==0,"cancelled press");
            p.Button(EventType.MouseDown,20);
            Check(p.Button(EventType.MouseUp,20) && p.cues==1,"valid confirmation");
            var r=new Rect(0,0,220,44);
            Pointer(EventType.Repaint,0);
            ChibiTheme.Control(r);
            var plain=GUI.face;
            Check(plain.RGB(110,50)==0xfef3e2 && plain.RGB(110,93)==0xfdecd5,"warm porcelain wash");
            for(int x=1;x<plain.width-1;x++)
                Check(plain.RGB(x,50)==plain.RGB(110,50),"raised bevel or rim");
            ChibiTheme.Control(r,true);
            var primary=GUI.face;
            int body=primary.RGB(110,50);
            Check((body>>16)>170 && ((body>>8)&255)<80 && (body&255)<70,"primary is not coral");
            Check(ChibiTheme.ButtonText(false,false,true,false).rgb==ChibiTheme.Danger.rgb &&
                ChibiTheme.ButtonText(true,false,false,true).rgb==ChibiTheme.Pine.rgb,"semantic text emphasis");
            var tint=GUI.color;
            foreach(var rect in new[]{new Rect(0,0,55,52),new Rect(.6f,1,54,34),new Rect(0,0,88,52),
                new Rect(0,0,141,148),new Rect(0,0,422,49),new Rect(0,0,96,215)})
            {
                Pointer(EventType.Repaint,0);
                ChibiTheme.Jewel(rect,false,0);
                var normal=GUI.face;
                ChibiTheme.Jewel(rect,true,0);
                Check(normal.RGB(26,50)!=GUI.face.RGB(26,50),"no press colour");
                ChibiTheme.Jewel(rect,false,0,selected:true);
                Check(normal.RGB(4,50)!=GUI.face.RGB(4,50),"no selection marker");
                ChibiTheme.Jewel(rect,false,0,true);
                Check(normal.RGB(26,50)!=GUI.face.RGB(26,50),"no disabled tint");
                int uploads=Texture2D.uploads;
                ChibiTheme.Jewel(rect,false,0);
                Check(GUI.face==normal && tint.rgb==GUI.color.rgb && Texture2D.uploads==uploads,"repaint cache or tint");
            }
            void Colored(int rgb)
            {
                int red=rgb>>16, green=(rgb>>8)&255, blue=rgb&255;
                Check(Math.Max(red,Math.Max(green,blue))>=50 && Math.Min(red,Math.Min(green,blue))<=240,
                    "black or white background "+rgb.ToString("X6"));
            }
            foreach(var paint in new[]{ChibiTheme.Lagoon,ChibiTheme.LagoonPanel,ChibiTheme.SeaGlass,
                ChibiTheme.PageGold,ChibiTheme.Veil}) Colored(paint.rgb);
            foreach(bool pressed in new[]{false,true})
            foreach(bool disabled in new[]{false,true})
            foreach(bool selected in new[]{false,true})
            {
                Pointer(EventType.Repaint,0);
                ChibiTheme.Control(r,selected,pressed,disabled,selected:selected);
                Colored(GUI.fills[disabled?0:1]);
                for(int tone=0;tone<=2;tone++)
                {
                    Pointer(EventType.Repaint,0);
                    ChibiTheme.Jewel(r,pressed,tone,disabled,selected);
                    Colored(GUI.fills[disabled?0:1]);
                }
            }
            foreach(Action<Rect> draw in new Action<Rect>[] {ChibiTheme.Panel,ChibiTheme.ResourcePlate,ChibiTheme.Info})
            {
                Pointer(EventType.Repaint,0);
                draw(r);
                Colored(GUI.fills[GUI.fills.Count-1]);
            }
            Pointer(EventType.Repaint,0);
            ChibiTheme.Control(r,selected:true);
            Check(GUI.face.RGB(110,97)==0x318b71 && GUI.face.RGB(110,50)!=plain.RGB(110,50),"selection missing");
            Pointer(EventType.Repaint,0);
            ChibiTheme.Control(r,warm:true);
            Check(GUI.face.RGB(7,50)!=plain.RGB(7,50) && GUI.face.RGB(7,50)!=primary.RGB(7,50),"destructive control not distinct");
            Pointer(EventType.Repaint,0);
            Pointer(EventType.MouseDown,20);
            Check(!p.JewelButton(0,0,120,44,"观战"),"activated before release");
            Pointer(EventType.Repaint,20);
            p.JewelButton(0,0,120,44,"观战");
            Check(p.labelY==2,"raised label did not move");
            Pointer(EventType.MouseUp,20);
            Check(p.JewelButton(0,0,120,44,"观战") && p.cues==2,"spectator button lost press");
            Pointer(EventType.Repaint,0);
            Check(ChibiTheme.Jewel(new Rect(0,0,41,39),true,2)==2 && GUI.fills.Count==2 && GUI.face.RGB(7,50)!=0xffc944,"spectator press missing");
            Pointer(EventType.MouseDown,110);
            float v=ChibiTheme.Slider(r,0);
            Check(v==.5f && GUI.changed && GUIUtility.hotControl!=0,"slider press");
            Pointer(EventType.MouseDrag,-99);
            Check(ChibiTheme.Slider(r,v)==0,"negative volume");
            Pointer(EventType.MouseUp,350);
            Check(ChibiTheme.Slider(r,0)==1 && GUIUtility.hotControl==0,"slider clamp or release");
            Pointer(EventType.Repaint,20);
            int oldUploads=Texture2D.uploads;
            for(int i=0;i<40;i++)
            {
                ChibiTheme.Icon(r,12+i%4);
                Check(GUI.uv.x==i%4*.25f && GUI.uv.width==.25f,"wrong icon tile");
            }
            Check(Texture2D.uploads==oldUploads+1,"rebuilt action atlas");
        }
    }
}
'@
$probe=$probe.Replace('/* button */',($button -join [Environment]::NewLine))
$trees=@([CSharpSyntaxTree]::ParseText($probe))
foreach ($name in 'ChibiTheme','ChibiActionIcons') {
    $trees+=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/UI/$name.cs"))
}
$refs=Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) }
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[CSharpCompilation]::Create('ChibiControls',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$options)
$buffer=[IO.MemoryStream]::new()
$result=$compiler.Emit($buffer)
if (!$result.Success) { $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object {$_.ToString()}; throw 'control compilation failed' }
[void][Reflection.Assembly]::Load($buffer.ToArray())
$buffer.Dispose()
[Zhulu.Presentation.ControlProbe]::Run()
Write-Host 'PASS Q buttons: shared drawing, pointer capture, cancellation, disabled transitions, volume drag, four cached actions'
