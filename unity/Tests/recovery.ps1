# Run with pwsh -NoProfile -File unity/Tests/recovery.ps1
# Compile the unmodified battle clock, pause callbacks, recovery UI, save/load and all
# simulation sources. The driver supplies a deterministic clock and in-memory slots.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../Assets/Scripts'
$files = @((Get-ChildItem "$root/Simulation" -Recurse -Filter '*.cs').FullName)
$files += @('BattleBootstrap.cs','Archives.cs','Recovery.cs','SpectatorSession.cs') |
    ForEach-Object { Join-Path "$root/Presentation/Bootstrap" $_ }
$files += @((Get-ChildItem "$root/Presentation/Network" -Filter '*.cs').FullName)
$driver = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Zhulu.Simulation;
using UnityEngine;

namespace UnityEngine
{
    public static class Random { public static int Range(int a,int b) => System.Random.Shared.Next(a,b); }
    public struct Rect
    {
        public float x,y,xMax;
        public Rect(float x,float y,float width,float height)
        {
            this.x=x; this.y=y; xMax=x+width;
            if(x<0 || y<0 || width<0 || height<0 || x+width>920 || y+height>490)
                throw new Exception($"Unexpected menu bounds {x},{y} {width}x{height}");
        }
    }
    public static class Resources { public static void UnloadUnusedAssets() {} }
    public class GameObject
    {
        public bool activeSelf;
        public void SetActive(bool on) => activeSelf=on;
        public T AddComponent<T>() where T:new() => new T();
    }
    public class MonoBehaviour
    {
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() where T:class => null;
    }
    public class Camera : MonoBehaviour { public static readonly Camera main = new Camera(); }
    public static class Application { public static string persistentDataPath => "memory"; }
    public static class Time
    {
        public static double realtimeSinceStartupAsDouble;
        public static float realtimeSinceStartup => (float)realtimeSinceStartupAsDouble;
        public static float unscaledDeltaTime;
    }
    public static class Mathf { public static float Min(float a,float b) => Math.Min(a,b); public static float Max(float a,float b) => Math.Max(a,b); }
    public static class PlayerPrefs
    {
        static Dictionary<string,int> ints = new Dictionary<string,int>();
        static readonly Dictionary<string,string> strings=new Dictionary<string,string>();
        public static string Latest;
        public static void SetString(string key,string s)
        {
            strings[key]=s;
            if(key.EndsWith(".latest")) Latest=s;
        }
        public static string GetString(string key,string fallback) => strings.TryGetValue(key,out var s) ? s : fallback;
        public static void SetInt(string key,int i) { ints[key]=i; }
        public static int GetInt(string key,int fallback) => ints.TryGetValue(key,out var n) ? n : fallback;
        public static void Save() {}
    }
    public static class JsonUtility
    {
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions {
            IncludeFields=true, IgnoreReadOnlyProperties=true
        };
        public static string ToJson<T>(T data) => JsonSerializer.Serialize(data,Options);
        public static T FromJson<T>(string value) => JsonSerializer.Deserialize<T>(value,Options);
    }
}

namespace Zhulu.Presentation
{
    internal static class ChibiTheme
    {
        public const int Pine=1,Lagoon=2;
        public static int Panels;
        public static void Panel(Rect r) { Panels++; }
        public static void ResourcePlate(Rect r) {}
        public static void Info(Rect r) {}
        public static void Fill(Rect r,int color,float radius) {}
    }

    // Use normal namespace resolution to control wall time, including rollback and
    // process restart. Simulating a week should never sleep or change the OS clock.
    internal static class DateTime
    {
        public static System.DateTime UtcNow = new System.DateTime(2026,1,1,0,0,0,System.DateTimeKind.Utc);
        public static System.DateTime Now => UtcNow;
        public static void Elapse(double seconds)
        {
            Time.realtimeSinceStartupAsDouble+=Math.Max(0,seconds);
            UtcNow=UtcNow.AddTicks((long)Math.Round(seconds*TimeSpan.TicksPerSecond));
        }
    }

    internal sealed class SlotStore
    {
        static readonly Dictionary<string,string> Data = new Dictionary<string,string>();
        static readonly Dictionary<string,string> Titles=new Dictionary<string,string>();
        public static int Writes, Days;
        public bool FailNext;
        public SlotStore(string path) {}
        public void Write(string key,string title,string value)
        {
            if(FailNext) { FailNext=false; throw new System.IO.IOException("test: no space left"); }
            Data[key]=value;
            Titles[key]=title;
            Writes++;
            if(key.StartsWith("campaignD")) Days++;
        }
        public string Read(string key) => Data[key];
        public string Title(string key) => Titles.TryGetValue(key,out var t) ? t : "";
    }
    public class ArtCatalog {}
    public class ZhuluAtmosphereRig {}
    public class RtsCameraController
    {
        public Vec2 Pivot;
        public void ResetView(int side,bool spectating=false) {}
        public void ToggleOverview() {}
        public void Focus(Vec2 p) { Pivot=p; }
    }
    public static class TerrainMeshBuilder
    {
        public static Vec2 SimToWorld(FordMapSim map,Vec2 p,long tick) => p;
        public static Vec2 WorldToSim(Vec2 p) => p;
    }
    public class RtsInputController
    {
        public BattleBootstrap Bootstrap;
        public int PlayerSide;
        public readonly List<string> Reports = new List<string>();
        public void ResetBattle() { Reports.Clear(); }
        public void ShowReport(string text) { Reports.Add(text); }
    }
    public class BattleAudio
    {
        public void WorldAmbience(int weather) {}
        public void ResetMatch() {}
        public void CommandCue(SimState state,int side,SimCommand cmd,string error) {}
        public void Sync(FordGameHost host,int side,bool play,Vec2 center,bool watch,bool full) {}
    }
    internal sealed class Link
    {
        public bool Online=true,Server=true;
        public readonly List<bool> Changes = new List<bool>();
        public void Suspend(bool pause) { Changes.Add(pause); }
        public bool Send(string s) => true;
    }

    public sealed partial class BattleBootstrap
    {
        static void LoadOpenPlots(RealmState realm)
        {
            if(realm.HasCampaignPlots)
                realm.AttachOpenPlots(System.IO.File.ReadAllBytes(System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(Environment.GetEnvironmentVariable("ZHULU_TEST_MAP")),"OpenPlots.bytes")));
        }
        private string _seedField;
        private bool _started;
        private string _ip="", _pin="", _addresses="";
        private GameObject _scene;
        private Link _link;
        private const float W=920, H=490;
        private const int Ink=0;
        private string tap;
        private readonly List<(string Text,bool Active,bool Disabled,bool Warm,bool Selected)> controls=new();
        private void ClearScene() { _scene=null; }
        private void CreateScene() { _scene=new GameObject(); }
        private void SyncScene() {}
        private void Pulse() {}
        private void LoadPreferences() {}
        private void CloseNetwork() { _link=null; }
        private void PumpNetwork() {}
        private void SendSnapshot() {}
        private void Box(float x,float y,float w,float h,int color) {}
        private void Txt(float x,float y,float w,float h,string text,int size=16) {}
        private bool Btn(float x,float y,float w,float h,string text,bool active=false,bool disabled=false,bool warm=false,bool selected=false)
        {
            _=new Rect(x,y,w,h);
            controls.Add((text,active,disabled,warm,selected));
            if(disabled || text!=tap) return false;
            tap=null;
            return true;
        }

        private bool _watchClean; private int _marchIndex, _watchSideIndex;
        private void ClearWorldSelection() {}
        private void CancelAtlasInput() {}
        private void HomeCaption(Rect r,string text,int size) {}
        private bool JewelButton(float x,float y,float w,float h,string label,bool active=false,bool disabled=false,bool warm=false,bool selected=false,int icon=-1) => Btn(x,y,w,h,label,active,disabled,warm,selected);
        /* DRILL_MENU */
        private void DrawWatchPause() {}
        private void DrawAudienceAccess(float x,float y,float w) {}
        private static string WatchRuleName(int rule) => "";
        private static int checks;
        private static void Check(bool ok,string reason)
        {
            checks++;
            if(!ok) throw new Exception("Recovery regression: "+reason);
        }
        private static bool Near(double a,double b) => Math.Abs(a-b)<1e-6;
        private static BattleBootstrap Boot()
        {
            var app=new BattleBootstrap();
            app.Start();
            return app;
        }
        private static BattleBootstrap Battle(int count=6,MatchMode mode=MatchMode.Quick)
        {
            var app=Boot();
            app.StartMatch(new MatchConfig { Mode=mode, InitialArmy=count, Seed=134, AiMask=2 },0);
            Check(app.IsPlaying,"failed to start battle");
            return app;
        }
        // No camera or render target exists in the headless recovery driver.
        private object _worldView;
        private void ReleaseWorldView() => _worldView=null;
        private static BattleBootstrap World()
        {
            var app=Boot();
            app._realm=RealmState.CreateWorld(718,RealmState.CampaignWorld,0,Era.Industry,1,System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("ZHULU_TEST_MAP")));
            var seat=app._realm.Cells[app._realm.Local.Capital];
            Check(app._realm.Found(seat.X,seat.Y)=="","world recovery founding fixture");
            seat.Garrison=20;
            var neighbour=app._realm.Cells[seat.Links.First(i=>app._realm.Cells[i].Site!=WorldSite.Clearing)];
            neighbour.Name="南田"; neighbour.Owner=-1; neighbour.Garrison=2;
            app._realm.EnableDirectControl();
            app._page=Page.World;
            Check(app.AutoSave(),"initial realm save");
            return app;
        }
        private static BattleBootstrap Resume(bool automatic=true)
        {
            var app=Boot();
            if(PlayerPrefs.Latest.StartsWith("campaign")) app.LoadSlot(PlayerPrefs.Latest,automatic);
            // Independent host fixtures exercise the underlying recovery engine.
            // Only campaign snapshots are accepted by the player's load menu.
            else app.RestoreSnapshot(app.Last(),false,automatic);
            Check(app.Active,"failed to resume: "+app._notice);
            return app;
        }
        private SaveGame Last() => JsonUtility.FromJson<SaveGame>(_store.Read(PlayerPrefs.Latest));
        private void Press(string label)
        {
            tap=label;
            Check(DrawRecovery() && tap==null,"missing button "+label);
        }
        private void Frame(float dt=0)
        {
            Time.unscaledDeltaTime=dt;
            Update();
        }
        private int Complete()
        {
            if(WaitingForRecoveryChoice) Press("立即推演");
            int frames=0;
            while(_debt>0)
            {
                double before=_debt;
                Frame(.125f);
                if(_debt>=before || ++frames>2000) throw new Exception("Recovery stalled at "+before);
            }
            Check(!_suspendCatchUp && !_catchingUp && !DrawRecovery(),"overlay or suspended flag leaked");
            return frames;
        }
        private void Away(double seconds)
        {
            OnApplicationPause(true);
            DateTime.Elapse(seconds);
            OnApplicationPause(false);
        }
        private static void CheckResultSaved(BattleBootstrap app,long end)
        {
            var saved=app.Last();
            Check(saved.Battle.Tick==end && saved.Battle.Winner!=-2 && saved.Debt==0 && saved.Background==0,
                "last moments of battle lost at settlement");
            app.Leave();
            app.RestoreSnapshot(app.Last(),false,true);
            app.Frame(10);
            Check(app._page==Page.Result && app.Host.State.Tick==end && !app.DrawRecovery(),"result replayed on resume");
        }

        private static void CampaignSlots()
        {
            var test=Boot();
            test.ContinueCampaign();
            Check(!test.Active && test._notice.Contains("万里山河"),"no campaign autosave");
            test.Slots();
            test.tap="读取";
            test.DrawSlots();
            Check(test._page==Page.Slots && test.tap=="读取" && test._notice=="" &&
                test.controls.Count(c=>c.Text=="读取" && c.Disabled)==5 &&
                !test.controls.Any(c=>c.Text=="保存"),"empty home slots must not allow reading or saving");
            Check(test.controls.Single(c=>c.Selected).Text=="手动存档","default slot tab not marked");
            test.tap="每日结算";
            test.DrawSlots();
            test.controls.Clear();
            test.DrawSlots();
            Check(test.controls.Single(c=>c.Selected).Text=="每日结算" &&
                test.controls.Count(c=>c.Text=="读取" && c.Disabled)==7,"daily tab selection or rows lost");
            test.tap="返回";
            test.DrawSlots();
            Check(test._page==Page.Home && test.tap==null,"archive return lost its destination");
            var skirmish=Battle().Last();
            string battle=JsonUtility.ToJson(skirmish);
            test._store.Write("battleA0","legacy battle",battle);
            PlayerPrefs.SetString("zl.latest","battleA0");
            test.ContinueCampaign();
            Check(!test.Active && test.Host==null,"continued a standalone battle");

            var world=World();
            string oldTitle=world._store.Title(PlayerPrefs.Latest);
            var saved=world.Last();
            // Model the original archive layout without shipping a second map.
            // Pre-expansion snapshots store 11-row placement masks and their
            // own coordinates; loading one must never implicitly multiply them.
            var old=saved.Realm;
            old.Width=1200; old.FoundRadius=5;
            foreach(var cell in old.Cells)
            {
                cell.X/=2; cell.Y/=2;
                if(cell.ResourceXY==null) continue;
                for(int i=0;i<cell.ResourceXY.Length;i++) cell.ResourceXY[i]/=2;
                cell.BuildRows=new int[11];
                cell.BuildRows[5]=1<<5;
            }
            foreach(var f in old.Powers) { f.HomeX/=2; f.HomeY/=2; }
            old.Pawns.Clear();
            old.EnableDirectControl();
            string legacy=JsonUtility.ToJson(saved);
            // Simulate an upgrade before the first campaign save.
            world._store.Write(PlayerPrefs.Latest,"",legacy);
            world._store.Write("worldA0",oldTitle,legacy);
            world._store.Write("worldM0",oldTitle,legacy);
            saved.Realm.WorldIndex=0;
            string other=JsonUtility.ToJson(saved);
            world._store.Write("worldM1","云 · 万里山河 · 九州逐鹿 · 1时0分",other);
            world._store.Write("worldA1","云 · 九州逐鹿 · 2时0分",other);
            PlayerPrefs.SetInt("world.next",2);
            test.ContinueCampaign();
            Check(test._page==Page.World && test._realm.WorldIndex==RealmState.CampaignWorld,
                "failed to locate compatible old autosave behind incompatible latest");
            var current=test._realm;
            Check(current.Width==1200 && current.WorldHeight==800 && current.FoundRadius==5 &&
                current.SiteRadius==5 && current.Local.HomeX==old.Local.HomeX && current.Local.HomeY==old.Local.HomeY &&
                current.IsBuildable(current.Local.Capital,current.Local.HomeX,current.Local.HomeY),
                "legacy world bounds, placement mask or home position changed");
            test._store.Write("worldM2",oldTitle,battle);
            test.LoadSlot("worldM2");
            Check(test._realm==current && test.Host==null && test._notice.Contains("仅支持"),
                "battle snapshot accepted under a campaign title");
            test.LoadSlot("worldM1");
            Check(test._realm==current && test._notice.Contains("仅支持"),"loaded a different world");
            test.Slots();
            Check(test.SlotCount==5 && test._titles[0]==oldTitle && test._titles[1]=="" &&
                test._readKeys[0]=="worldM0","old map visible or valid legacy slot missing");
            test.tap="读取";
            test.DrawSlots();
            Check(test.tap==null && test._page==Page.World && test._realm!=current,"compatible manual save not restored");
            test._realm.Time=321;
            test.ShowMenu();
            test.Slots();
            test.tap="保存";
            test.DrawSlots();
            Check(test.tap==null && test._notice.Contains("已保存") && test.AutoSave(),"campaign save failed");
            Check(test._store.Read("worldM0")==legacy && test._store.Read("worldA0")==legacy &&
                test._store.Read("worldM1")==other && test._store.Read("battleA0")==battle,"overwrote old files");
            var resume=Boot();
            resume.ContinueCampaign();
            Check(resume._realm.Time==321 && resume.Host==null,"campaign autosave did not take precedence");
            resume.Slots();
            Check(resume._readKeys[0]=="campaignM0" && resume._titles[0]!="","manual campaign slot not preferred");
        }

        private static void QuickPause()
        {
            var app=Battle();
            app.Host.State.Tick=8997;
            app.Away(600);
            app.Frame(600);
            Check(app._debt==0 && app.Host.State.Tick==8997 && !app.Paused && app.IsPlaying &&
                app._input.Reports.Single().Contains("暂停"),"quick match advanced during sleep or did not notify");
            app.Frame(.31f);
            CheckResultSaved(app,9000);

            app=Battle();
            app.Frame(.125f);
            app.OnApplicationPause(true);
            Check(app.Last().QuickPaused && app.Last().Background==0 && app.Last().Debt==0,"quick sleep recorded a running clock");
            DateTime.Elapse(600);
            app=Resume();
            Check(!app.Paused && app._debt==0 && app.Host.State.Tick==1 && Near(app._accumulator,.025) &&
                app._input.Reports.Count==1 && !app.Last().QuickPaused,"cold restore lost quick pause or fractional time");
            app=Resume();
            Check(app._input.Reports.Count==0 && !app.DrawRecovery(),"quick pause notice repeated");
            var legacy=app.Last();
            legacy.Background=DateTime.UtcNow.Ticks-TimeSpan.TicksPerMinute;
            legacy.Debt=90;
            app._store.Write(PlayerPrefs.Latest,"legacy",JsonUtility.ToJson(legacy));
            app=Resume();
            Check(app.Host.State.Tick==1 && app._debt==0 && app.Last().Debt==0 && app.Last().Background==0,
                "legacy quick save charged sleep time");
        }

        private static void Choices()
        {
            var app=World();
            app.Away(3600);
            app.Frame(40);
            int panels=ChibiTheme.Panels;
            Check(app._realm.Time==0 && app._debt==3600 && app.DrawRecovery(),"one-hour replay raced the choice");
            Check(ChibiTheme.Panels==panels+1 && app.controls.Any(c=>c.Text=="立即推演" && c.Active && !c.Disabled) &&
                app.controls.Single(c=>c.Warm).Text=="放弃剩余后台时间","recovery panel or action emphasis missing");
            DateTime.Elapse(4.9);
            app.Frame();
            Check(app._realm.Time==0,"replay began before countdown");
            DateTime.Elapse(.2);
            app.Frame();
            Check(app._realm.Time==3600 && app._debt==0 && !app.DrawRecovery(),"automatic recovery did not resume");
            app.Away(3);
            app.Frame();
            Check(app._realm.Time==3603 && app.Last().Debt==0 && !app.DrawRecovery(),"short absence blocked on a choice");

            string before=JsonUtility.ToJson(app._realm);
            app.Away(7200);
            app.Press("放弃剩余后台时间");
            app=Resume();
            Check(app._debt==0 && app.Last().Background==0 && JsonUtility.ToJson(app._realm)==before,
                "discarding the whole interval granted income or advanced the realm");
            app.Away(7200);
            app.Press("立即推演");
            app.Frame();
            Check(app._debt==3600 && app._realm.Time==7203,"partial replay fixture");
            before=JsonUtility.ToJson(app._realm);
            app._store.FailNext=true;
            app.Press("放弃剩余后台时间");
            app.Frame();
            Check(app._suspendCatchUp && app._debt==3600 && app._notice.Contains("保存失败"),"failed discard consumed progress");
            app.Press("放弃剩余后台时间");
            app=Resume();
            Check(!app.Paused && !app.DrawRecovery() && app.Last().Debt==0 && JsonUtility.ToJson(app._realm)==before,
                "discard rolled back the simulated portion or charged the rest");

            app=Battle(mode:MatchMode.Survival);
            app.Away(12);
            app.Press("立即推演");
            app.Frame();
            app.Press("暂缓推演");
            app.Press("放弃剩余后台时间");
            app=Resume();
            Check(app.IsPlaying && !app.Paused && app.Host.State.Tick==20 && app._debt==0,
                "endless mode treated as Quick or pending time replayed");
        }

        private static void Clocks()
        {
            var app=World();
            app.OnApplicationPause(true);
            DateTime.Elapse(12);
            DateTime.UtcNow=DateTime.UtcNow.AddDays(90);
            app.OnApplicationPause(false);
            Check(app._debt==12 && !app._suspendCatchUp && app._clockWarning!=null,"wall-clock edit affected live recovery");
            app.Complete();
            app.OnApplicationPause(true);
            DateTime.Elapse(-120);
            app=Resume();
            Check(app._realm.Time==12 && app._debt==0 && app._notice.Contains("计时异常") && app.Last().Background==0,
                "clock rollback was silently accepted");
            app.OnApplicationPause(true);
            DateTime.Elapse(31*86400);
            app=Resume();
            DateTime.Elapse(15);
            app.Frame();
            Check(app._debt==31*86400 && app._suspendCatchUp && app.DrawRecovery() && app._clockWarning!=null &&
                app._realm.Time==12,"unverified long gap advanced without confirmation");
            app=Resume();
            Check(app._suspendCatchUp && app._debt==31*86400 && app._clockWarning!=null,
                "restart bypassed clock confirmation");
            app.Press("继续推演");
            app.Frame();
            Check(app._realm.Time==3612,"confirmed long gap not recoverable");
            app.Press("放弃剩余后台时间");
            Check(Resume()._realm.Time==3612,"time after confirmed slice was replayed");
            app=World();
            app.Away(31*86400);
            DateTime.Elapse(10);
            app.Frame();
            Check(app._suspendCatchUp && Near(app._debt,31*86400) && app._realm.Time==0 &&
                !app.WaitingForRecoveryChoice,"live long absence bypassed the choice");
        }

        private static void DailySnapshots()
        {
            var app=World();
            app.Away(2*86400);
            app.Complete();
            var day=JsonUtility.FromJson<SaveGame>(app._store.Read("campaignD0"));
            Check(day.Realm.Time==86400 && day.Debt==0 && day.Remainder==0 && day.Background==0,"day snapshot carried debt");
            app.LoadSlot("campaignD0");
            Check(!app.DrawRecovery() && app._realm.Time==86400,"daily checkpoint fast-forwarded");
            day.Debt=86400;
            day.Remainder=1.5;
            app._store.Write("worldD0","legacy day",JsonUtility.ToJson(day));
            app.LoadSlot("worldD0");
            app.Frame();
            Check(app._debt==0 && app._realm.Time==86400 && app._accumulator==0 && !app.DrawRecovery(),
                "legacy day snapshot replayed the following day");
        }

        private static void Slices()
        {
            var app=Battle(mode:MatchMode.Base);
            app.TimeScale=4;
            app.Frame(.125f);
            Check(app.Host.State.Tick==5,"foreground speed");
            var gate = new SimBuilding { Id="save-gate", Side=0, Kind="gate", Pos=new Vec2(7,7), Ready=true,
                Level=2, Hp=720, MaxHp=937.5, QuarterTurns=3, GateLocked=true };
            app.Host.State.Buildings.Add(gate);
            Check(app.Host.Submit(0, new SimCommand { Type=CommandType.SetGate, BuildingId=gate.Id, GateLocked=false })=="",
                "pending gate order rejected");
            var reference=new FordGameHost();
            reference.Restore(JsonUtility.FromJson<SimState>(JsonUtility.ToJson(app.Host.State)));
            app.OnApplicationPause(true);
            var saved=app.Last();
            var loaded=saved.Battle.Buildings.Find(b=>b.Id==gate.Id);
            Check(loaded!=null && loaded.GateLocked && loaded.QuarterTurns==3 && loaded.Level==2,
                "building state missing from saved game");
            reference.Step();
            Check(!reference.State.Buildings.Find(b=>b.Id==gate.Id).GateLocked,
                "pending gate command lost on restore");
            reference.Restore(JsonUtility.FromJson<SimState>(JsonUtility.ToJson(saved.Battle)));
            Check(saved.Background>0 && !saved.Halted && saved.Battle.Tick==5,"running save has no sleep timestamp");
            DateTime.Elapse(2);
            int writes=SlotStore.Writes;
            app.OnApplicationPause(true);
            app.Frame(50);
            Check(app.Host.State.Tick==5 && SlotStore.Writes==writes,"duplicate pause overwrote start or ran hidden simulation");
            DateTime.Elapse(5.25);
            app.OnApplicationPause(false);
            writes=SlotStore.Writes;
            DateTime.Elapse(4);
            app.OnApplicationPause(false);
            Check(Near(app._debt,7.25) && SlotStore.Writes==writes,"foreground multiplier or duplicate wake added time");
            Check(app.Last().Background==0 && Near(app.Last().Debt,7.25),"wake failed to consume stored timestamp");
            app.Press("立即推演");
            app.Frame(18);
            Check(app.Host.State.Tick==25 && Near(app._debt,5.25) && !app.IsPlaying && !app._scene.activeSelf,
                "battle slice or time counted from both clocks");
            app.Press("暂缓推演");
            app.Frame(9);
            Check(!app.Paused && app._suspendCatchUp && app.Host.State.Tick==25,"recovery pause changed player pause state");
            app.Away(900);
            app.Frame(3);
            Check(app.Last().Background==0 && Near(app._debt,5.25) && app.Host.State.Tick==25,"suspended recovery accrued time");
            app.Press("继续推演");
            Check(app.Complete()==3 && app.Host.State.Tick==77 && Near(app._accumulator,.05),"lost sub-tick remainder");
            for(int n=0;n<72;n++) reference.Step();
            Check(JsonUtility.ToJson(app.Host.State)==JsonUtility.ToJson(reference.State),"AI or production diverged from fixed-step replay");
            Check(app.IsPlaying && app._scene.activeSelf && app._input.Reports.Count==1 &&
                app._input.Reports[0].Contains("0分7秒") && app._input.Reports[0].Contains("兵力"),"single battle report");
            app.Frame(.0125f);
            Check(app.Host.State.Tick==78 && app._input.Reports.Count==1,"foreground speed or one-shot report");
            app.Away(-60);
            Check(app._debt==0 && app._sleepStart==0,"clock rollback generated negative time");
        }

        private static void ManualPause()
        {
            var app=Battle();
            app.Paused=true;
            var u=app.Host.State.Units.Find(x=>x.Side==0);
            var stop=new SimCommand { Type=CommandType.Stop, UnitIds=new[]{u.Id} };
            Check(app.Issue(stop)=="" && app.Host.State.PendingOrders.Count==1,"pause should accept pending orders");
            app.Away(600);
            app.Frame(2);
            Check(app.Last().Background==0 && app.Last().Halted && app.Host.State.Tick==0 && app._debt==0,"active pause lost");
            app=Resume();
            app.Frame(2);
            Check(app.Paused && app.Host.State.PendingOrders.Count==1 && app.Host.State.Tick==0,"restart unpaused pending orders");
            app.Paused=false;
            app.Frame(.125f);
            Check(app.Host.State.PendingOrders.Count==0 && app.Host.State.CommandLog.Count==1,"queued order did not run once");
            app.ShowMenu();
            app.Away(60);
            app.Frame(3);
            Check(app._debt==0 && app.Last().Background==0 && app.Host.State.Tick==1,"pause menu started background simulation");
            app.OnApplicationQuit();
            DateTime.Elapse(3*86400);
            app=Resume();
            Check(app._debt==0 && app.Host.State.Tick==1,"exit counted stopped days");
        }

        private static void RecoveryRestart()
        {
            var app=Battle(2,MatchMode.Base);
            app.OnApplicationPause(true);
            DateTime.Elapse(90);
            var manual=Resume(false);
            Check(manual.Host.State.Tick==0 && manual._debt==0,"manual load unexpectedly charged background time");
            app=Resume();
            Check(app._debt==90 && app.Last().Background==0 && app.Last().Debt==90,"cold start missed elapsed time");
            DateTime.Elapse(8);
            app=Resume();
            Check(app._debt==90,"cold restart counted the same sleep twice");
            app.Press("立即推演");
            app.Frame();
            app.OnApplicationPause(true);
            DateTime.Elapse(4);
            app=Resume();
            Check(app._debt==92 && app.Host.State.Tick==20,"process loss during recovery discarded prior progress");
            app.Press("暂缓推演");
            app.OnApplicationPause(true);
            DateTime.Elapse(7200);
            app=Resume();
            app.Frame(5);
            Check(app._suspendCatchUp && app._debt==92 && app.Host.State.Tick==20 && app.Last().Background==0,
                "restart while suspended charged time or lost paused state");
            app._store.FailNext=true;
            app.Press("保存进度并返回首页");
            Check(app.Active && app._suspendCatchUp && app._debt==92,"save failure discarded battle");
            app.Press("保存进度并返回首页");
            Check(app._page==Page.Home && app.Host==null && !app._suspendCatchUp,"save and exit did not clear session");
            DateTime.Elapse(86400);
            app=Resume();
            Check(app._debt==92 && app.Host.State.Tick==20 && !app.Paused,"added time after explicitly exiting");
            app.Frame(5);
            Check(app._suspendCatchUp && app.Host.State.Tick==20 && app._debt==92,"cold restart lost temporary recovery pause");
            app.Press("继续推演");
            app.Complete();
            Check(app.Host.State.Tick==940 && app._input.Reports.Count==1 && app.Last().Debt==0,"recovery duplicated or skipped simulation");
            app=Resume();
            Check(app._debt==0 && app.Host.State.Tick==940 && app._input.Reports.Count==0,"replayed completed recovery");
        }

        private static void LargeAndFinished()
        {
            var app=Battle(80,MatchMode.Base);
            Check(app.Host.State.Units.Count>150,"stress fixture too small");
            app.Away(1.25);
            app.Frame(.5f);
            Check(app.Host.State.Tick==5 && Near(app._debt,.75),"large battle exceeded five steps in a frame");
            Check(!app.IsPlaying && app.DrawRecovery() && !app._scene.activeSelf,"accepted player input in last fraction of recovery");
            var stop=new SimCommand { Type=CommandType.Stop, UnitIds=new[]{app.Host.State.Units.Find(x=>x.Side==0).Id} };
            Check(app.Issue(stop)!="" && app.Host.State.PendingOrders.Count==0,"command accepted while still catching up");
            app.Press("暂缓推演");
            app.Frame(1);
            Check(app.Host.State.Tick==5,"short recovery cannot be suspended");
            app.Press("继续推演");
            Check(app.Complete()==2 && app.Host.State.Tick==12 && Near(app._accumulator,.05),"large battle remainder");
            Check(app._input.Reports.Count==0,"short absence should not trigger a full report");
            app=Battle(mode:MatchMode.Siege);
            long end=10L*FordGameHost.DurationSeconds(MatchMode.Siege);
            app.Host.State.Tick=end-3;
            app.Away(180);
            app.Press("立即推演");
            app.Frame();
            Check(app.Host.State.Tick==end && app._debt==0 && app._page==Page.Result,"finished battle kept simulating");
            app.Frame(4);
            Check(app.Host.State.Tick==end && !app.DrawRecovery(),"result screen blocked");
            CheckResultSaved(app,end);
        }

        private static void Realm()
        {
            var app=World();
            var local=app._realm.Local;
            int food=local.Food;
            app.Paused=true;
            Check(app._realm.Build(local.Capital,"road")=="" && app._realm.Pending.Count==1,"realm pending fixture");
            app.Away(21600);
            app.Frame();
            Check(app._realm.Paused && app._realm.Time==0 && app._debt==0 && local.Food==food,"realm pause spent food or time");
            app=Resume();
            Check(app.Paused && app._realm.Pending.Count==1 && app._realm.Time==0,"paused realm queue lost");
            app.Paused=false;
            app.Frame(.25f);
            Check(!app._realm.Paused && app._realm.Pending.Count==0 && app._realm.Jobs.Count==1,"realm command not committed");
            var reference=JsonUtility.FromJson<RealmState>(JsonUtility.ToJson(app._realm));
            long duration=RealmState.Week+90;
            int days=SlotStore.Days;
            app.Away(duration);
            app.Press("立即推演");
            app.Frame(60);
            Check(app._realm.Time==3600 && app._debt==duration-3600,"realm must process one hour per slice");
            app.Press("暂缓推演");
            app.Away(777);
            app.Frame(60);
            Check(app._realm.Time==3600 && app._debt==duration-3600 && !app._realm.Paused,"realm catch-up pause changed strategic pause");
            app=Resume();
            app.Frame(3);
            Check(app._suspendCatchUp && !app.Paused && !app._realm.Paused && app._realm.Time==3600 &&
                app._debt==duration-3600,"realm cold restart confused strategic and recovery pauses");
            app.Press("继续推演");
            app.Complete();
            reference.Advance(duration);
            Check(app._realm.Time==duration && Near(app._accumulator,.25),"realm exceeded background time or lost remainder");
            Check(SlotStore.Days-days==7 && app._realm.History.Count==1,"duplicate day save or weekly transition");
            Check(app._realm.News.Last()==app._notice && app._notice.Contains("驻军") && app._notice.Contains("领地") &&
                app._realm.News.Count(s=>s.StartsWith("推进 "))==1,"missing or duplicate realm report");
            // Recovery itself adds a player-facing news item, the simulation must be identical.
            var actual=app.Last().Realm;
            actual.News=reference.News;
            Check(JsonUtility.ToJson(actual)==JsonUtility.ToJson(reference),"campaign state differed from uninterrupted schedule");
            app=Resume();
            app.Frame(.75f);
            Check(app._realm.Time==duration+1 && app._debt==0 && SlotStore.Days-days==7,"restart duplicated campaign time");
        }

        private static void Front()
        {
            var app=World();
            app.Frame(.75f);
            int near=app._realm.Cells.Find(c=>c.Name=="南田").Id;
            app.EnterFront(app._realm.Local.Capital,near,12);
            Check(app.IsPlaying && app._realm.InBattle,"front failed: "+app._notice);
            app=Resume();
            app.Away(6.25);
            app.Complete();
            Check(app.Host.State.Tick==62 && app._realm.Time==6 && app._input.Reports.Count==1,"battle and realm clocks diverged");
            app.Host.State.Units.RemoveAll(u=>u.Side==1);
            app.Away(7);
            app.Complete();
            Check(app.Host==null && !app._realm.InBattle && app._page==Page.World,"front did not return to campaign");
            Check(app._realm.Time==14 && Near(app._accumulator,0),
                "front lost time across entry, save, fractional last tick and world recovery: "+app._realm.Time+" + "+app._accumulator);
            Check(app._realm.Cells[near].Owner==app._realm.Player,"resolved front not awarded");
            app=Resume();
            Check(app._realm.Time==14 && !app._realm.InBattle && app._debt==0,"front replayed after resume");

            app=World();
            app.Frame(.75f);
            app.EnterFront(app._realm.Local.Capital,near,12);
            app.Away(600);
            app.Press("立即推演");
            app.Frame();
            app.Press("放弃剩余后台时间");
            app=Resume();
            Check(app._realm.InBattle && app._realm.Time==2 && app.Host.State.Tick==20 &&
                app._debt==0 && Near(app._worldFraction,.75),"discard changed prior front progress or realm remainder");
            app.WithdrawFront();
            app.Frame(.25f);
            Check(!app._realm.InBattle && app._realm.Time==3,"discarded time replayed after leaving the front");
        }

        private static void MidnightFront()
        {
            var app=World();
            int near=app._realm.Cells.Find(c=>c.Name=="南田").Id;
            app.EnterFront(app._realm.Local.Capital,near,12);
            app._realm.Time=86399;
            app.Host.State.Tick=9;
            app.Host.State.Units.RemoveAll(u=>u.Side==1);
            Check(app.AutoSave(),"midnight fixture");
            var legacy=app.Last();
            int days=SlotStore.Days;
            app.Frame(.125f);
            var day=JsonUtility.FromJson<SaveGame>(app._store.Read("campaignD0"));
            Check(SlotStore.Days==days+1 && day.Realm.Time==86400 && !day.Front && !day.Realm.InBattle &&
                day.Realm.Cells[near].Owner==day.Realm.Player && day.Realm.Cells[near].Garrison==12,
                "midnight checkpoint saved before the winning front settled");
            app.LoadSlot("campaignD0");
            app.Frame(.125f);
            Check(app.Host==null && app._realm.Time==86400 && Near(app._accumulator,.125),
                "midnight checkpoint replayed the last second of combat");

            // Recreate a checkpoint written by the previous runtime between Advance and ResolveFront.
            legacy.Battle.Winner=0;
            legacy.Battle.Tick=10;
            legacy.Realm.UpdateFront(legacy.Battle);
            legacy.Realm.Advance(1);
            app._store.Write("worldD0","legacy front",JsonUtility.ToJson(legacy));
            app.LoadSlot("worldD0");
            Check(app.Host==null && !app._realm.InBattle && app._realm.Cells[near].Owner==app._realm.Player &&
                app._realm.Cells[near].Garrison==12,"legacy checkpoint left the front unresolved");
            app.Frame(.125f);
            Check(app._realm.Time==86400 && Near(app._accumulator,.125) &&
                app._realm.News.Count(s=>s.Contains("进驻南田"))==1,"legacy front advanced or resolved twice");
        }

        private static void Lan()
        {
            var app=Battle();
            app._link=new Link();
            app._started=true;
            int writes=SlotStore.Writes;
            app.Away(1200);
            Check(app._link.Changes.SequenceEqual(new[]{true,false}) && app._debt==0 && !app.DrawRecovery() &&
                SlotStore.Writes==writes && app._sleepStart==0,"network session used local recovery");
            app.Frame(10f);
            Check(app.Host.State.Tick==0,"reconnected host simulated sleep time on the wake frame");
            app.Frame(.125f);
            Check(app.Host.State.Tick==1 && SlotStore.Writes==writes,"host failed to resume live simulation");
        }

        private static void Spectators()
        {
            int writes = SlotStore.Writes;
            int legacyNext = PlayerPrefs.GetInt("battle.next", 0);
            int practiceNext = PlayerPrefs.GetInt("practice.next", 0);
            int campaignNext = PlayerPrefs.GetInt("campaign.next", 0);
            string latest = PlayerPrefs.Latest;
            var app=Boot();
            app._realm=RealmState.CreateWorld(2718,RealmState.CampaignWorld,0,Era.Kingdom,1,
                System.IO.File.ReadAllBytes(Environment.GetEnvironmentVariable("ZHULU_TEST_MAP")));
            app._realm.WatchWorld=app._realm.AllAI=true;
            app._watchRole=WatchRole.Campaign;
            app._page=Page.World;
            app.TimeScale=60;
            app.Frame(20);
            Check(app.Host==null && app._realm.Time==1200 && app._realm.Clashes.Count>0,"campaign watch clock or combat");
            app.StageSave(app._realm);
            Check(!app.AutoSave() && !app.WriteSlot("campaignM0") && SlotStore.Writes==writes,"world spectator touched save");
            Check(app.Issue(new SimCommand { Type=CommandType.Stop })=="观战期间不能下令","campaign spectator sent order");
            app.ShowMenu();
            app.tap="继续观战";
            app.DrawPause();
            Check(app.tap==null && app._page==Page.World && app._realm.Time==1200,"watch resume changed session");
            app.ShowMenu();
            app.tap="退出观战";
            app.DrawPause();
            Check(app.tap==null && SlotStore.Writes==writes,"watch exit wrote saves");
            Check(!app.IsSpectating && app.TimeScale==1 && !app.InRealm,"world observation leaked on exit");
            var cfg=new MatchConfig { Mode=MatchMode.Points, InitialArmy=12, Seed=1401,
                LayoutVersion=FordGameHost.CurrentLayoutVersion, AiMask=3 };
            app.BeginAiWatch(cfg,false);
            Check(app.IsLocalSpectator && app.SpectatorOmniscient && app.CanControlSpectatorTime, "AI spectator start");
            Check(app.Issue(new SimCommand { Type=CommandType.Stop })=="观战期间不能下令", "watch issued an order");
            app.Frame(.5f);
            app.Paused=true;
            app.SetSpectatorPerspective(1);
            app.Frame(1);
            Check(app.PlayerSide==1 && app._input.PlayerSide==1 && !app.SpectatorOmniscient &&
                app.Host.State.Tick==5 && !app.SpectatorPlaying, "paused watch selection");
            app.SetSpectatorPerspective(0);
            app.Paused=false;
            app.TimeScale=4;
            app.Frame(.5f);
            Check(app.Host.State.Tick==25, "AI spectator speed");
            app.Away(300);
            app.Frame(300);
            Check(app.Host.State.Tick==25 && app._debt==0 && !app.AutoSave() && !app.WriteSlot("practiceM0") &&
                !app.WriteSlot("campaignM0") && !app.WriteSlot("battleM0"),"watch recovery");
            app.Slots();
            Check(app._page == Page.Battle, "spectator opened campaign slots");
            var frame = new WatchFrame { Session=Guid.NewGuid().ToString("N"), Policy=1, Started=true,
                Count=1, Playing=true, State=app.Host.SpectatorView(1) };
            var remote=Boot();
            remote._watchRole=WatchRole.Remote;
            Check(remote.AcceptWatch(JsonUtility.FromJson<WatchFrame>(JsonUtility.ToJson(frame))), "join ongoing AI");
            remote.SetSpectatorPerspective(WatchAll);
            Check(remote.PlayerSide==1 && !remote.CanSwitchPerspective && !remote.CanControlSpectatorTime &&
                !remote.Running && !remote.AutoSave() && !remote.WriteSlot("campaignM0"), "remote role changed");
            frame.Policy=WatchAll;
            frame.State=app.Host.SpectatorView(WatchAll);
            Check(!remote.AcceptWatch(frame), "locked room changed visibility");
            frame.Policy=1; frame.State=app.Host.SpectatorView(1);
            frame.State.Tick=0;
            Check(!remote.AcceptWatch(frame), "accepted an old frame");
            frame.State=app.Host.SpectatorView(1);
            frame.Session=Guid.NewGuid().ToString("N");
            Check(!remote.AcceptWatch(frame), "cross session frame");
            remote.Leave();
            app.Host.State.Buildings.RemoveAll(b=>b.Side==1 && b.Kind=="base");
            app.Frame(.5f);
            Check(app._page==Page.Result && !app.Running, "AI watch settlement");
            app.Leave();
            app.BeginAiWatch(FordGameHost.GrandBattle(),false);
            Check(app.Host.State.Units.Count==400 && app.IsLocalSpectator, "200 vs 200 opening");
            app.TimeScale=4;
            app.Frame(.1f);
            Check(app.Host.State.Tick==1, "grand battle should stay at 1x");
            app.Frame(4);
            Check(app.Host.State.Tick==3 && app._accumulator<.001, "grand battle burst was unbounded");
            app.Paused=true;
            app.Frame(2);
            Check(app.Host.State.Tick==3, "grand battle pause");
            app.Leave();
            Check(!app.IsSpectating && !remote.IsSpectating && app.TimeScale==1 &&
                SlotStore.Writes==writes && latest==PlayerPrefs.Latest &&
                legacyNext==PlayerPrefs.GetInt("battle.next",0) && practiceNext==PlayerPrefs.GetInt("practice.next",0) &&
                campaignNext==PlayerPrefs.GetInt("campaign.next",0),
                "watch modified player archives");
        }

        private static void CommandDrill()
        {
            int writes=SlotStore.Writes;
            var latest=PlayerPrefs.Latest;
            var app=Boot();
            app._page=Page.Help;
            app._previous=Page.Home;
            app.tap="桥头演练 · 单机不存档";
            Check(app.DrillEntry(W/2-414,H/2-215) && app.tap==null && app._commandDrill &&
                app.IsPlaying && app.Paused && app.Host.State.Groups.Count(g=>g.Side==0)==3,"drill entry");
            var original=app.Host;
            long start=original.State.Tick;
            app.Frame(.5f);
            Check(original.State.Tick==start && !app.AutoSave() && !app.WriteSlot("practiceM0"),"drill pause or save");
            app.Paused=false;
            app.Frame(.25f);
            Check(original.State.Tick==start+2,"drill clock");
            app.Away(400);
            app.Frame(400);
            Check(original.State.Tick==start+2 && app._debt==0 && app._sleepStart==0,"drill charged background time");
            app.ShowMenu();
            app.tap="重开演练";
            app.DrawPause();
            Check(app.tap==null && app.IsPlaying && app.Host!=original && app.Paused &&
                app.Host.State.Tick==start && !app.controls.Any(x=>x.Text=="保存与读取"),"drill restart");
            app.ShowMenu();
            app.tap="结束演练";
            app.DrawPause();
            Check(!app._commandDrill && app._page==Page.Home && app.Host==null &&
                SlotStore.Writes==writes && latest==PlayerPrefs.Latest,"drill wrote player saves");
            var world=World();
            world._previous=Page.Pause;
            world._page=Page.Help;
            Check(!world.DrillEntry(0,0),"campaign help offered to replace game");
            world.BeginCommandDrill();
            Check(world.InRealm && world.Host==null && !world._commandDrill,"drill replaced campaign");
        }

        public static string TestRecovery()
        {
            CampaignSlots();
            QuickPause();
            Choices();
            Clocks();
            DailySnapshots();
            Slices();
            ManualPause();
            RecoveryRestart();
            LargeAndFinished();
            Realm();
            Front();
            MidnightFront();
            Lan();
            Spectators();
            CommandDrill();
            return "PASS recovery: "+checks+" checks across campaign slots, Quick, clocks, discard, save/restore, realm days, front, LAN, spectators and command drill";
        }
    }
}
'@
$menu = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$root/Presentation/Bootstrap/GameMenu.cs"))
$actions = $menu.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -in 'DrillEntry','DrawPause'
} | ForEach-Object { $_.ToString() }
$driver=$driver.Replace('/* DRILL_MENU */',($actions -join "`n"))
$trees = @($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_), $null, $_)
})
$trees += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($driver)
$refs = @(Get-ChildItem "$PSHOME/ref" -Filter '*.dll' | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'ZhuluRecoveryTest', [Microsoft.CodeAnalysis.SyntaxTree[]]$trees,
    [Microsoft.CodeAnalysis.MetadataReference[]]$refs, $options)
$buffer = [IO.MemoryStream]::new()
try {
    $result = $compiler.Emit($buffer)
    if (!$result.Success) {
        $result.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object { $_.ToString() }
        throw "Recovery test compilation failed"
    }
    [void][Reflection.Assembly]::Load($buffer.ToArray())
}
finally {
    $buffer.Dispose()
}
$env:ZHULU_TEST_MAP=(Resolve-Path "$PSScriptRoot/../Assets/Resources/ZhuluWorld/Map4.bytes").Path
[Zhulu.Presentation.BattleBootstrap]::TestRecovery()
