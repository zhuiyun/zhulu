# Exercise the actual IMGUI theme and menu button with synthetic pointer events,
# independent of the rendering device. World and battle logic have separate probes.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts/Presentation'
$android = [CSharpParseOptions]::Default.WithPreprocessorSymbols([string[]]@('UNITY_ANDROID'))
$menu = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/Bootstrap/GameMenu.cs"),$android)
$button = $menu.GetRoot().DescendantNodes() | Where-Object {
    ($_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -in 'Btn','JewelButton','Field','FormValue','EntryLimit',
        'EntryLabel','EntryKeyboard','PhoneEntryBox','BeginPhoneEdit','BeginUnityEditor','EndPhoneEdit','DrawPhoneEdit','Inset') -or
    ($_ -is [EnumDeclarationSyntax] -and $_.Identifier.ValueText -eq 'MenuField') -or
    ($_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -in
        '_editingField','_editingPage','_phoneKeyboard','_priorHideInput','_nativeField')
}
$probe = @'
#define UNITY_ANDROID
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
        public float yMax=>y+height;
        public Vector2 center=>new Vector2(x+width/2,y+height/2);
        public bool Contains(Vector2 p)=>p.x>=x && p.x<x+width && p.y>=y && p.y<y+height;
    }
    public class UnityException : Exception {}
    public enum KeyCode { None, Escape }
    public enum TouchScreenKeyboardType { Default, NumberPad, NumbersAndPunctuation }
    public class TouchScreenKeyboard
    {
        public enum Status { Visible, Done, Canceled, LostFocus }
        public Status status;
        public bool active=true;
        public static bool hideInput;
        public TouchScreenKeyboardType type;
        public string text;
        public int limit;
        public static TouchScreenKeyboard Open(string text,TouchScreenKeyboardType type,bool correct,bool lines,
            bool secure,bool alert,string title,int limit)
        {
            if(GUIUtility.hotControl!=0 || GUIUtility.keyboardControl!=0 || !hideInput || title.Length<3)
                throw new Exception("platform editor opened before pointer release");
            return new TouchScreenKeyboard{text=text,type=type,limit=limit};
        }
    }
    public enum EventType { KeyDown,MouseDown, MouseDrag, MouseUp, Repaint, Ignore, Used }
    public enum FocusType { Passive }
    public enum TextAnchor { MiddleCenter }
    public class Event
    {
        public static Event current;
        public EventType type,rawType;
        public int button;
        public KeyCode keyCode;
        public Vector2 mousePosition;
        public EventType GetTypeForControl(int id)=>type;
        public void Use()=>type=EventType.Used;
    }
    public static class GUIUtility
    {
        public static int hotControl,keyboardControl,sequence;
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
    public static class Debug { public static void LogWarning(string message){} public static void LogError(string message)=>throw new Exception(message); }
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
        sealed class NativeField
        {
            public static bool Available;
            public int State;
            public string Text;
            public bool Closed;
            public void Clear()=>Text="";
            public void Dispose()=>Closed=true;
            public static NativeField Open(string text,MenuField field,Rect box)
            {
                Check(box.x==201 && box.y==23 && box.yMax==73,"unsafe native field");
                return Available ? new NativeField{ Text=text } : null;
            }
        }
        const float W=920;
        static Color Ink=>ChibiTheme.Ink;
        string _ip="",_pin="000123",_watchPin="000456",_seedField="77",_worldName="云",_notice="";
        string shown;
        void PhoneValue(Rect box,string text,TouchScreenKeyboard keyboard)
            =>ResourceText(Inset(box,6),text,19,Ink,true);
        void ResourceText(Rect r,string text,int size,Color color,bool left=false)
        {
            if(r.x<0 || r.x+r.width>W || r.yMax>90)throw new Exception("editor behind the keyboard");
            if(left)shown=text;
        }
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
        void EditButton(float x)
        {
            foreach(var ev in new[]{EventType.MouseDown, EventType.MouseUp})
            {
                Pointer(ev,x);Event.current.mousePosition=new Vector2(x,44);
                Check(DrawPhoneEdit(),"editor leaked tap");
            }
        }
        void CheckPhoneEditor()
        {
            foreach(var field in new[]{MenuField.Seed,MenuField.RoomCode,MenuField.WatchCode,MenuField.Faction,MenuField.Host})
            {
                GUIUtility.keyboardControl=11;
                Pointer(EventType.MouseDown,45);Field(0,0,240,field);
                Check(_phoneKeyboard==null && GUIUtility.hotControl!=0,"opening on touch down");
                Pointer(EventType.MouseUp,45);Field(0,0,240,field);
                var k=_phoneKeyboard;
                Check(k!=null && k.text==FormValue(field) && k.limit==EntryLimit(field),"bad initial value");
                var original=k.text;
                k.text=field==MenuField.Host?"192.168.1.2":field==MenuField.Faction?"云城":"000123";
                Pointer(EventType.Repaint,600);Check(DrawPhoneEdit() && shown==k.text,"edit not visible");
                GUIUtility.hotControl=24;
                k.status=TouchScreenKeyboard.Status.Canceled;
                Check(DrawPhoneEdit() && FormValue(field)==original && !k.active && !TouchScreenKeyboard.hideInput,
                    "keyboard cancel changed value");
                Check(GUIUtility.hotControl==0 && GUIUtility.keyboardControl==0 &&
                    !Button(EventType.MouseDown,20) && Button(EventType.MouseUp,20),"next button stuck after Android input");
            }
            BeginPhoneEdit(MenuField.Seed);
            Check(_phoneKeyboard.type==TouchScreenKeyboardType.NumberPad,"seed must use number keys");
            EditButton(563);
            Check(_phoneKeyboard.text=="" && _seedField=="77","clear committed too early");
            _phoneKeyboard.text="2718";
            EditButton(761);
            Check(_phoneKeyboard==null && _seedField=="2718","done did not commit seed");
            BeginPhoneEdit(MenuField.RoomCode);_phoneKeyboard.text="000005";
            _phoneKeyboard.status=TouchScreenKeyboard.Status.Done;
            Check(DrawPhoneEdit() && _pin=="000005" && _watchPin=="000456","mixed up room codes");
            BeginPhoneEdit(MenuField.WatchCode);_phoneKeyboard.text="123456";EditButton(670);
            Check(_watchPin=="000456" && _phoneKeyboard==null,"cancel button changed watch code");
            BeginPhoneEdit(MenuField.Faction);_phoneKeyboard.text="不保存";
            Pointer(EventType.KeyDown,1);Event.current.keyCode=KeyCode.Escape;
            Check(DrawPhoneEdit() && _worldName=="云" && Event.current.type==EventType.Used,"back left editing page");
            BeginPhoneEdit(MenuField.Host);_phoneKeyboard.text="127.0.0.1";
            _phoneKeyboard.status=TouchScreenKeyboard.Status.LostFocus;
            Check(DrawPhoneEdit() && _ip=="" && !DrawPhoneEdit(),"lost focus trapped input");
            NativeField.Available=true;
            BeginPhoneEdit(MenuField.Seed);
            var editor=_nativeField;
            Check(editor.Text=="2718" && _phoneKeyboard==null,"two keyboards opened");
            EditButton(563);
            Check(editor.Text=="" && _seedField=="2718","native clear submitted early");
            editor.Text="31415";editor.State=1;
            Pointer(EventType.Repaint,10);
            Check(DrawPhoneEdit() && _nativeField==null && editor.Closed && _seedField=="31415" &&
                !Button(EventType.MouseDown,20) && Button(EventType.MouseUp,20),"native done trapped next button");
            BeginPhoneEdit(MenuField.RoomCode);_nativeField.Text="000456";_nativeField.State=2;
            Check(DrawPhoneEdit() && _nativeField==null && _pin=="000005","system back wrote a code");
            BeginPhoneEdit(MenuField.Host);_nativeField.Text="127.0.0.1";EditButton(761);
            Check(_nativeField==null && _ip=="127.0.0.1","native confirm did not write");
            BeginPhoneEdit(MenuField.WatchCode);_nativeField.Text="123456";EditButton(670);
            Check(_nativeField==null && _watchPin=="000456","native cancel wrote a code");
            BeginPhoneEdit(MenuField.Faction);_nativeField.Text="云城";_nativeField.State=3;
            Check(DrawPhoneEdit() && _nativeField==null && _phoneKeyboard.text=="云","fallback copied unfinished input");
            EndPhoneEdit(false);
            NativeField.Available=false;
            Console.WriteLine("PASS native and Unity phone entry, separate codes, clear, cancel, IME done, keyboard dismissal, fallback and next tap");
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
            p.CheckPhoneEditor();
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
