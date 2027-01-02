# CPU checks for the real mixer settings pages, default gain validation,
# generated hit rectangles, and the one-sample-per-click preview path.
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot '../Assets/Scripts/Presentation/Soundscape'
$stub=@'
namespace UnityEngine
{
    static class Mathf
    {
        public static float Clamp01(float x)=>System.Math.Clamp(x,0,1);
        public static int RoundToInt(float x)=>(int)System.Math.Round(x);
    }
    static class PlayerPrefs
    {
        public static int Writes;
        public static readonly System.Collections.Generic.Dictionary<string,float> Data=new()
        {
            ["zhulu.audio.speech"]=.32f,["zhulu.audio.music"]=.65f,["zhulu.audio.master"]=.31f,
            ["zhulu.audio.work"]=float.NaN,["zl.quality"]=2
        };
        public static float GetFloat(string key,float fallback)=>Data.TryGetValue(key,out float v)?v:fallback;
        public static int GetInt(string key,int fallback)=>(int)GetFloat(key,fallback);
        public static void SetInt(string key,int v)=>Data[key]=v;
        public static void SetFloat(string key,float v)=>Data[key]=v;
        public static void Save()=>Writes++;
    }
}
namespace Zhulu.Simulation
{
    enum NeutralRole { None, TigerChief, BanditArcher, Raider, Guard, Merchant, Scholar }
    static class WorldNeutrals { public static string Title(NeutralRole role)=>role.ToString(); }
    class RealmState
    {
        public static string[] Units={"guard","pike","bow","cavalry","breaker","medic","farmer"};
        public static string[] UnitLabels=Units;
    }
}
namespace Zhulu.Presentation
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;
    using Zhulu.Simulation;
    static class Soundscape
    {
        public static List<string> Played=new();
        public static void Audition(string role,int id,string evt)=>Played.Add(role+"/"+id);
    }
    static class ChibiTheme
    {
        public static float Slider(int r,float value)=>value;
    }
    public sealed partial class RealmBootstrap
    {
        string _notice="";
        List<(int x,int y,int w,int h)> rects=new();
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
        void ET(int x,int y,int w,int h,string label,int size){}
        void JadeText(int x,int y,int w,int h,string label,int size){}
        bool EmpireHeader(string name)=>false;
        void ReturnPage(){}
        int ER(int x,int y,int w,int h)
        {
            Check(x>=50&&y>=92&&x+w<=950&&y+h<=425&&h>=44&&w>=100,"unsafe touch target");
            foreach(var r in rects)
                Check(x+w<=r.x||r.x+r.w<=x||y+h<=r.y||r.y+r.h<=y,"overlapping controls");
            rects.Add((x,y,w,h));
            return 0;
        }
        bool ToggleItem(int r,string label,bool value)=>false;
        bool EB(int x,int y,int w,int h,string name,bool hot=false,bool locked=false,bool selected=false){ER(x,y,w,h);return false;}
        public static void Validate()
        {
            var ui=new RealmBootstrap();

            Check(SoundPrefs.Get("work")==.6f,"invalid gain");
            Check(!SoundPrefs.Enabled("mute")&&!SoundPrefs.Enabled("economy")&&SoundPrefs.Enabled("idle"),"initial flags");
            SoundPrefs.Set("music",2f); SoundPrefs.Set("music",false);
            Check(SoundPrefs.Get("music")==1f&&!SoundPrefs.Enabled("music"),"dynamic vs gain");
            SoundPrefs.Set("voice",-1f); SoundPrefs.Set("voice",float.NaN);
            Check(PlayerPrefs.Data["zhulu.audio.speech"]==0&&PlayerPrefs.Writes==0,"drag disk write");
            SoundPrefs.Flush();SoundPrefs.Flush();
            Check(PlayerPrefs.Writes==1,"only one save per drag");
            ui.VoiceSample();
            Check(ui._notice!=""&&Soundscape.Played.Count==0,"silent preview");
            SoundPrefs.Reset();
            Check(SoundPrefs.Enabled("music")&&SoundPrefs.Get("music")==.45f&&SoundPrefs.Get("voice")==.8f&&PlayerPrefs.Data["zl.quality"]==2,"restore defaults");
            for(int i=0;i<7;i++){ui.VoiceSample(i);Check(Soundscape.Played[i]==RealmState.Units[i]+"/0","wrong speaker");}
            for(int i=7;i<13;i++)ui.VoiceSample(i);
            ui.VoiceSample(0);
            Check(Soundscape.Played[7]=="TigerChief/0"&&Soundscape.Played[10]=="Guard/0"&&Soundscape.Played[12]=="Scholar/0"&&Soundscape.Played[13]=="guard/1","role and voice rotation");
            Check(SoundPrefs.Enabled("comic"),"comic voices default");
            ui.PreviewLine("farmer","idle");ui.PreviewLine("medic","idle");ui.PreviewLine("announcer","coin");
            Check(Soundscape.Played[14]=="farmer/0" && Soundscape.Played[15]=="medic/0" &&
                Soundscape.Played[16]=="announcer/0","featured preview");
            SoundPrefs.Set("report",false);ui.PreviewLine("announcer","coin");
            Check(Soundscape.Played.Count==17,"muted report preview leaked");
            ui._audioPage=1;ui.DrawSoundPage();
            Check(ui.rects.Count==16,"gain control count");
            ui.rects.Clear();ui._audioPage=2;ui.DrawSoundPage();
            Check(ui.rects.Count==14,"flag control count");
            foreach(int parent in new[]{0,1})
            {
                ui._audioPage=parent;
                ui.OpenVoiceSamples();
                Check(ui._audioPage==3,"voice entry");
                ui.BackSoundPage();
                Check(ui._audioPage==parent,"voice back lost parent");
            }
            ui.rects.Clear();ui.OpenVoiceSamples();ui.DrawSoundPage();
            Check(ui.rects.Count==17,"speaker count");
        }
    }
}
'@
$code=([IO.File]::ReadAllText("$dir/SoundPrefs.cs")) + [Environment]::NewLine +
    ([IO.File]::ReadAllText("$dir/SoundPanel.cs") -replace '(?m)^using .*?;\r?$','') + [Environment]::NewLine + $stub
Add-Type -TypeDefinition ("using Zhulu.Simulation;`n"+$code)
[Zhulu.Presentation.RealmBootstrap]::Validate()
Write-Output 'PASS audio preferences: 11 volumes, 10 flags, legacy migration, one flush, layout, preview'
