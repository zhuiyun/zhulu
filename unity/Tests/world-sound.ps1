# Bind the real campaign state and event bridge to a recording audio sink.
# Device playback, channel levels and rendered motion are checked by the Android probe.
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$presentation="$assets/Scripts/Presentation"
$files=@((Get-ChildItem "$assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$files+="$presentation/Soundscape/WorldSounds.cs"
$files+="$presentation/Soundscape/SoundBank.cs"
$atlas=Get-Content -Raw "$presentation/Visuals/WorldAtlasView.cs"
$bearing=$atlas.Substring($atlas.IndexOf('internal readonly struct AtlasBearing'))
$bearing=$bearing.Substring(0,$bearing.IndexOf('/// <summary>'))
$driver=@'
using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public static float Clamp(float a,float x,float y)=>Math.Clamp(a,x,y);
        public static float Clamp01(float a)=>Clamp(a,0,1);
        public static float Min(float a,float b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static float Sqrt(float a)=>(float)Math.Sqrt(a);
    }
    public struct Rect { public Vector2 center; public float width,height; }
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 operator -(Vector2 a,Vector2 b)=>new Vector2(a.x-b.x,a.y-b.y);
    }
}
namespace Zhulu.Presentation {
    static class SoundPrefs { public static bool Enabled(string s)=>true; }
    static class Soundscape {
        public static List<string> Log=new();
        public static void Fx(string key,float volume=1,float pan=0,string bus="combat"){
            if(SoundBank.Count(key)<1)throw new Exception(key);
            Log.Add(key);
        }
        public static void Loop(string key,float volume=1,float pan=0,string bus="environment")=>Fx(key);
        public static void Score(int score)=>Log.Add("music"+score);
        public static void Sting(int piece)=>Log.Add("sting"+piece);
        public static void Say(string role,int id,string evt,float pan=0,float volume=1,bool chatter=false)
            =>Log.Add((chatter?"chatter/":"")+role+"/"+evt);
    }
    sealed partial class WorldArt {
        public class RoadSampler { public float Sample(float x,float y,float z)=>-100; }
        public class Mesh { public RoadSampler Road=new(), Decks; }
        public class Tile { public Mesh Relief=new(); }
        public Tile[] _tiles={new Tile()};
        public bool Campaign=true,AvenueVisible;
        float _capitalX,_capitalY,_avenueLength;
        public bool ReadyAt(float x,float y)=>true;
        public float Height(float x,float y,float z)=>1;
        public float FootHeight(float x,float y,float z)=>1;
        int Cell(float x,float y)=>0;
    }
    sealed partial class WorldAtlasView {
        public Vector2 _center=new Vector2(20,20),_middle=new Vector2(320,180);
        public AtlasBearing Bearing;
        public float _scale=20;
        public RealmState _realm;
        readonly WorldArt _art=new();
        public bool Overview;
        public double _clock;
        public float Height(float x,float y,float z)=>0;
        const float Slope=1.46f;
        public Vector2 GroundPoint(Vector2 p)=>p;
        readonly List<Province> _window=new();
        RealmPower Founder(Province c)=>null;
    }
    public static class WorldSoundChecks {
        public static void Run(){
            var r=new RealmState{LivingWorld=true,DirectControl=true,Empire=true,Width=2400};
            r.Powers.Add(new RealmPower{Founded=true});
            r.Powers.Add(new RealmPower{Founded=true});
            var w=new WorldSounds();
            var view=new WorldAtlasView{_realm=r};
            var log=Soundscape.Log;
            void Check(bool ok,string why){if(!ok)throw new Exception("World audio "+why+": "+string.Join(",",log));}
            void Sync(){Time.unscaledTime+=.4f;view._clock=r.Time;w.Sync(r,view);}
            var site=new WorldBuilding{Kind="camp",Ready=true,X=20,Y=20,Automatic=true};
            r.Buildings.Add(site);Sync();
            Check(!log.Contains("built")&&log.Contains("music3"),"startup");
            var next=new WorldBuilding{Id=1,Kind="house",X=20,Y=20,Automatic=true,Due=20};
            r.Buildings.Add(next);Sync();
            Check(log.Contains("foundation"),"foundation");
            for(int i=1;i<=20;i++){r.Time=i;next.Ready=i==20;Sync();}
            Sync();
            Check(log.Contains("hammer")||log.Contains("saw"),"construction");
            Check(log.FindAll(k=>k=="built").Count==1,"duplicate completion");
            var o=new Production{Side=0,Facility=0,Unit=1,Count=1,End=28};
            r.Orders.Add(o);Sync();
            for(int i=21;i<28;i++){r.Time=i;Sync();}
            r.Time++;o.Count=0;r.Orders.Remove(o);Sync();
            Check(log.Contains("trained")&&log.Contains("announcer/trained"),"training completion");
            log.Clear();
            WorldSounds.Motion m=default;
            void Play(string clip,float phase,float x,int work) {
                Time.unscaledTime+=.12f;
                w.Animate(ref m,4,"farmer",x,20,clip,phase,work);
            }
            Play("Walk",.4f,20,-1);Play("Walk",.6f,20,-1);
            Check(log.Count==0,"stationary step");
            Play("Walk",.1f,21,-1);
            Check(log.Count==1 && !log.Contains("harvest"),"motion");
            Play("HoeHarvest",.4f,21,0);Play("HoeHarvest",.6f,21,0);Play("HoeHarvest",.6f,21,0);
            Check(log.FindAll(k=>k=="harvest").Count==1,"work phase");
            Time.unscaledTime+=15;
            Play("HoeHarvest",.78f,21,0);
            Check(log.Contains("chatter/farmer/grain") && !log.Contains("farmer/grain"),"work priority");
            log.Clear();
            WorldSounds.Motion fighter=default;
            foreach(var clip in new[]{"Hit","Fall","FieldStrike"})
                foreach(float phase in new[]{.35f,.6f,.72f})
                {
                    Time.unscaledTime+=.12f;
                    w.Animate(ref fighter,18,"pike",21,20,clip,phase);
                }
            Check(log.FindAll(k=>k=="pike").Count==1,"reaction played a second attack");
            view.Audible(25,20,out float a);
            view.Bearing=new AtlasBearing(180,view._center);
            view.Audible(25,20,out float b);
            Check(a>0&&b<0&&view.Audible(300,20,out _)==0,"position or rotation");
            view.Overview=true;Check(view.Audible(25,20,out _)==0,"overview");
            view.Overview=false;
            r.Paused=true;Sync();Check(view.Sounds==null,"pause");
            log.Clear();r.Paused=false;r.WatchWorld=true;Sync();
            site.Health=0;r.AlertUntil=r.Time+10;Sync();
            Check(log.Contains("collapse")&&!log.Exists(k=>k.StartsWith("announcer/")),"observer");
            w.Reset();log.Clear();Sync();
            Check(!log.Contains("collapse")&&!log.Contains("built"),"repeat on resume");
        }
    }
}
'@
$driver+="`nnamespace Zhulu.Presentation { $bearing }"
$tmp=Join-Path ([IO.Path]::GetTempPath()) ("world-audio-"+[Guid]::NewGuid()+".cs")
try {
    Set-Content $tmp $driver
    Add-Type -Path ($files+@($tmp)) -CompilerOptions '/langversion:9','/nowarn:0649'
    [Zhulu.Presentation.WorldSoundChecks]::Run()
    Write-Host 'PASS campaign audio: placement, completion, training, steps, harvest, rotation, pause, perspective and restore'
} finally { Remove-Item $tmp -Force }
