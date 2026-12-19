# CPU-only validation. Does not open a sound device.
using namespace Zhulu.Presentation
$ErrorActionPreference = 'Stop'
$unity = Split-Path $PSScriptRoot -Parent
if (Test-Path (Join-Path $unity '../preview/ford-voice.js')) {
    & (Join-Path $unity 'sync-voice.ps1')
}
# Record what the actual mixer would have played. The fake sources do not
# connect to an audio device or load UnityEngine.
$driver = @'
using System;
using System.Collections.Generic;
using Zhulu.Presentation;
using Zhulu.Simulation;
using UnityEngine;

namespace UnityEngine
{
    public class MonoBehaviour
    {
        protected MonoBehaviour gameObject => this;
        public T AddComponent<T>() where T:new() => new T();
        protected static void Destroy(AudioClip clip) {}
    }
    public class AudioSource
    {
        public static readonly List<string> Played=new List<string>();
        public float spatialBlend, volume, panStereo;
        public int priority;
        public bool playOnAwake, loop, isPlaying;
        public AudioClip clip;
        public void Stop() => isPlaying=false;
        public void Play()
        {
            isPlaying=true;
            Played.Add(clip.Key);
        }
        public void PlayOneShot(AudioClip sound,float gain=1) => Played.Add(sound.Key);
    }
    public class AudioClip
    {
        public string Key;
        public static AudioClip Create(string key,int n,int channels,int rate,bool stream) => new AudioClip{Key=key};
        public bool SetData(float[] samples,int offset) => samples.Length>0;
    }
    public class TextAsset { public byte[] bytes = new byte[256]; }
    public static class Resources { public static T Load<T>(string id) where T:new() => new T(); }
    public static class Time { public static float unscaledTime; }
    public static class PlayerPrefs
    {
        public static float GetFloat(string key,float fallback) => fallback;
        public static void SetFloat(string key,float value) {}
        public static void Save() {}
    }
    public static class Mathf
    {
        public static float Clamp01(float x)=>Math.Clamp(x,0,1);
        public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
        public static bool Approximately(float a,float b)=>Math.Abs(a-b)<.00001f;
    }
}

public static class AudioChecks
{
    static void Check(bool flag,string key) { if(!flag)throw new Exception("Mixer regression "+key); }
    public static void Run()
    {
        var mixer=new BattleAudio();
        typeof(BattleAudio).GetMethod("Awake",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(mixer,null);
        var host=new FordGameHost();
        host.CreateMatch(new MatchConfig{Mode=MatchMode.Base,Era=Era.Kingdom,AiMask=0,InitialArmy=6});
        var s=host.State;
        var p=s.Players[0];
        var home=host.Home(0);
        var log=AudioSource.Played;
        void Sync(float t)
        {
            Time.unscaledTime=t;
            mixer.Sync(host,0,true,home);
        }
        s.Units.Clear();
        var guard=host.SpawnUnit(0,"guard",home);
        var bow=host.SpawnUnit(0,"bow",home);
        var foe=host.SpawnUnit(1,"breaker",host.Home(1));
        host.RefreshVision();
        host.Emit(0,"supply","",home);
        Sync(0);
        Check(!log.Contains("supply"),"restore replayed events");
        var move=new SimCommand{Type=CommandType.Move,UnitIds=new[]{guard.Id}};
        p.Faction="河冠";
        mixer.CommandCue(s,0,move,"");
        Check(log.Contains("ZhuluVoice/kingdom/order@95"),"guard acknowledgement");
        mixer.ResetMatch();
        Sync(1);
        p.Faction="雾港";
        move.UnitIds[0]=bow.Id;
        mixer.CommandCue(s,0,move,"");
        Check(log.Contains("ZhuluVoice/kingdom/order@106"),"bow acknowledgement");
        mixer.ResetMatch();
        Sync(2);
        log.Clear();

        p.SupplyDebt=1; p.SupplyTicks=1;
        for(int i=0;i<30;i++)host.Emit(0,"trained","",home);
        host.Emit(1,"lost","",home);
        host.Emit(0,"supply","",home);
        Sync(3);
        Check(log.Contains("shortage") && !log.Contains("trained") && !log.Contains("lost") &&
            !log.Contains("ZhuluVoice/kingdom/supply"),"shortage, ally filter or stale queue");
        p.SupplyTicks=151; host.Emit(0,"supply","",home); Sync(4);
        p.DesertionTicks=1; host.Emit(0,"supply","",home); Sync(5);
        host.Emit(0,"supply","",home); Sync(6);
        Check(log.Contains("hunger") && log.FindAll(a=>a=="desertion").Count==1,"ration escalation");
        p.SupplyDebt=p.SupplyTicks=p.DesertionTicks=0;
        host.Emit(0,"supply","",home); Sync(9);
        Check(log.Contains("ZhuluVoice/kingdom/supply"),"recovery");
        bow.Engaged=foe.Engaged=true;
        bow.NextAttackTick=foe.NextAttackTick=13;
        Sync(10); Sync(11);
        Check(log.FindAll(a=>a=="arrow").Count==1 && !log.Contains("siege"),"repeated or hidden attack");
        foe.Pos=home;
        host.RefreshVision();
        Sync(12);
        Check(log.Contains("incoming") && log.Contains("siege"),"visible threat");
        s.Buildings.Find(b=>b.Side==0 && b.Kind=="base").Hp-=10;
        Sync(13);
        Check(log.Contains("alert"),"home not defended");
        host.Emit(0,"snare","",home);
        mixer.Sync(host,0,false,home);
        Sync(15);
        Check(!log.Contains("snare"),"paused event replay");
        mixer.MasterVolume=0;
        log.Clear();
        host.Emit(0,"lost","",home); Sync(20);
        mixer.MasterVolume=1;
        Sync(21);
        Check(!log.Contains("lost"),"unmute replayed old loss");
        s.Units.Clear();
        log.Clear();
        var ship=host.SpawnUnit(0,"gunboat",new Vec2(27,31));
        ship.Engaged=true;
        ship.NextAttackTick=30;
        ship.Route.Add(new Vec2(27,32));
        s.Tick=25; ship.MovedAt=s.Tick;
        Time.unscaledTime=24;
        mixer.Sync(host,0,true,ship.Pos);
        Check(log.Contains("oars") && log.Contains("arrow") && !log.Contains("walk"),"fleet audio");

        // The spectator gets motion without private waypoints. Camera placement
        // alone must never make hidden footsteps or construction audible.
        s.Units.Clear();
        s.Tick=55;
        var east=host.Home(1);
        var enemy=host.SpawnUnit(1,"gunboat",east);
        enemy.MovedAt=s.Tick;
        enemy.NextAttackTick=s.Tick+5;
        enemy.Engaged=true;
        s.Buildings.Add(new SimBuilding{Id="east-work",Side=1,Kind="house",Pos=east,Ready=false,Hp=20});
        host.RefreshVision();
        Check(!host.IsVisible(0,east) && enemy.Route.Count==0,"observer fog fixture");
        void Observe(float at,int side,bool all)
        {
            Time.unscaledTime=at;
            mixer.Sync(host,side,true,east,true,all);
        }
        log.Clear();
        Observe(25,0,false);
        host.Emit(-1,"capture","北渡易主",east);
        Observe(26,0,false);
        Check(!log.Exists(a=>a=="oars" || a=="arrow" || a=="construct" || a=="capture"),"fog revealed by audio");
        Observe(27,0,true);
        Check(log.Contains("oars") && log.Contains("arrow") && log.Contains("construct"), "full-map field audio");
        host.Emit(1,"lost","建筑被摧毁",east);
        host.Emit(1,"snare","陷阱触发",east);
        Observe(28,0,true);
        Check(log.Contains("lost") && !log.Contains("snare") && !log.Exists(a=>a.StartsWith("ZhuluVoice/")),
              "spectator voice, trap or faction bias");
        log.Clear();
        Observe(29,0,false);
        Check(!log.Exists(a=>a=="oars" || a=="arrow" || a=="construct" || a=="lost"),"perspective retained enemy audio");
        Observe(30,1,false);
        Check(log.Contains("oars") && log.Contains("arrow"),"east perspective");
        s.Winner=1;
        Observe(31,1,false);
        Check(!log.Contains("victory") && !log.Contains("defeat"),"victory or defeat addressed to observer");
    }
}
'@
$files=@((Get-ChildItem "$unity/Assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName)
$files+=@((Get-ChildItem "$unity/Assets/Scripts/Presentation/Audio" -Filter '*.cs').FullName)
$trees=@($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_))
})
$trees+=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($driver)
$refs=@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'ZhuluAudioTest',[Microsoft.CodeAnalysis.SyntaxTree[]]$trees,[Microsoft.CodeAnalysis.MetadataReference[]]$refs,$options)
$buffer=[IO.MemoryStream]::new()
$result=$compiler.Emit($buffer)
if (!$result.Success) {
    $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object { $_.ToString() }
    throw "Audio compilation failed"
}
[void][Reflection.Assembly]::Load($buffer.ToArray())
$buffer.Dispose()
[AudioChecks]::Run()
function Assert-Samples([string]$name, [float[]]$samples) {
    if ($samples.Length -lt 128) { throw "$name missing or truncated" }
    $high = [Linq.Enumerable]::Max($samples)
    $low = [Linq.Enumerable]::Min($samples)
    if (-not ($high -gt .001 -and $high -le 1 -and $low -lt -.001 -and $low -ge -1)) {
        throw "$name contains clipped, empty or non-finite samples"
    }
}
$vector = [FordSoundBank]::Voice([byte[]]@(0xf7,0x10,0x32,0x54,0x76))
$pcm = ($vector | ForEach-Object { [int]($_ * 32768) }) -join ','
if ($pcm -ne '11,-19,-15,-5,12,33,58,96,162,298') { throw "IMA nibble ordering or predictor mismatch" }
$clips = @(Get-ChildItem -Path (Join-Path $unity 'Assets/Art/Imported/Resources/ZhuluVoice') -Filter '*.bytes' -Recurse)
if ($clips.Count -ne 48) { throw "Expected both eras of voice clips" }
foreach ($clip in $clips) {
    $bytes = [IO.File]::ReadAllBytes($clip.FullName)
    $decoded = [FordSoundBank]::Voice($bytes)
    if ($decoded.Length -ne 2 * $bytes.Length) { throw "Incorrect decoded length for $clip" }
    Assert-Samples $clip.BaseName $decoded
    if ($clip.BaseName -eq 'order') {
        foreach ($rate in 89,95,100,106,112) {
            Assert-Samples "command $rate" ([FordSoundBank]::CommandVoice($bytes,$rate))
        }
    }
}
$effects = 'wind water select order group reject blocked built trained upgraded flag lost alert fight warning dispatch tide capture cargo trade guild draw victory defeat construct ford oars bridge mud forest walk horse cart drum supply shortage hunger desertion wave incoming snare blade arrow siege charge'.Split(' ')
foreach ($effect in $effects) { Assert-Samples $effect ([FordSoundBank]::Effect($effect)) }
foreach ($tone in 123,147,247,294,330,392,440) {
    Assert-Samples "kingdom $tone" ([FordSoundBank]::Note($tone, $false))
    Assert-Samples "industry $tone" ([FordSoundBank]::Note($tone, $true))
}
Write-Output "PASS audio: $($clips.Count) decoded clips, $($effects.Count) effects, 14 notes, command pitch, budget alerts and mixer throttling"
