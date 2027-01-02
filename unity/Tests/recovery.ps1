using namespace Zhulu.Simulation
using namespace System.Text.Json
$ErrorActionPreference='Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../Assets/Scripts/Simulation" -Recurse -Filter '*.cs').FullName
$options=[JsonSerializerOptions]::new()
$options.IncludeFields=$true
$options.IgnoreReadOnlyProperties=$true
foreach ($winner in -2,-1,0,1) {
    $r=[RealmState]::Create(718,36,0,[Era]::Kingdom,7,1)
    $homeCell=$r.Cells[$r.Local.Capital]
    $near=($r.Cells|Where-Object Name -eq '南田')[0]
    $r.FrontTo=$near.Id
    $r.FrontFrom=$homeCell.Id
    $r.Defender=-1
    $near.Garrison=0
    $before=$homeCell.Garrison
    $data=[JsonSerializer]::Deserialize('{"Config":{"Front":true},"Units":[{"Id":1,"Side":0,"Hp":1},{"Id":2,"Side":0,"Hp":0},{"Id":3,"Side":1,"Hp":2}]}',[LegacyFront],$options)
    $data.Winner=$winner
    $r.MigrateFront($data)
    if($r.HasLegacyFront -or $near.Garrison -ne 1){throw 'unsettled front or resurrected troops'}
    if($winner -eq 0){
        if($near.Owner -ne 0 -or $homeCell.Garrison -ne $before){throw 'capture failed'}
    } elseif($near.Owner -ne -1 -or $homeCell.Garrison -ne ($before+1)){throw 'retreat failed'}
    $snapshot=[JsonSerializer]::Serialize($r,[RealmState],$options)
    $r=[JsonSerializer]::Deserialize($snapshot,[RealmState],$options)
    $r.MigrateFront($data)
    if($snapshot -cne [JsonSerializer]::Serialize($r,[RealmState],$options)){throw 'duplicate settlement'}
}

# Exercise the actual choice UI and save rollback with a fixed clock. The
# separate native probe renders these views over the Metal map.
$ui=Get-Content (Join-Path $PSScriptRoot '../Assets/Scripts/Presentation/Bootstrap/Recovery.cs') -Raw
$ui+=@'
namespace UnityEngine
{
    public enum EventType { Layout, Repaint, KeyDown, Used }
    public enum KeyCode { None, Escape }
    public enum TextAnchor { MiddleRight }
    public class Event
    {
        public static Event current=new Event();
        public EventType type;
        public KeyCode keyCode;
        public void Use()=>type=EventType.Used;
    }
    public static class GUIUtility { public static int hotControl; }
    public static class Time { public static double realtimeSinceStartupAsDouble; }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float a,float b,float w,float h){x=a;y=b;width=w;height=h;}
        public bool Inside(Rect p)=>x>=p.x && y>=p.y && x+width<=p.x+p.width && y+height<=p.y+p.height;
        public bool Overlaps(Rect r)=>x<r.x+r.width && y<r.y+r.height && x+width>r.x && y+height>r.y;
    }
}
namespace Zhulu.Simulation
{
    public class RecoveryFixture
    {
        public int Player=0;
        public long Time=10;
        public (int Food,int Coins) Local=(100,100);
        public (int Owner,int Garrison)[] Cells={(0,5)};
        public System.Collections.Generic.List<string> News=new();
    }
}
namespace Zhulu.Presentation
{
    enum UiMark { Time, Save, None }
    static class ChibiTheme
    {
        public const int Ink=0, Pine=1, Muted=2, Rule=3, Danger=4;
        internal static Rect card;
        public static void Panel(Rect r)=>card=r;
        public static void Mark(Rect r,UiMark icon){}
        public static void Fill(Rect r,int color,float radius){}
    }
    public sealed partial class RealmBootstrap
    {
        double _debt,saved;
        float W=920,H=490;
        bool InRealm=true,Active=true,IsNetworked=false,fail;
        string _notice="",tap;
        readonly RecoveryFixture _realm=new();
        readonly System.Collections.Generic.List<Rect> buttons=new();
        static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
        bool AutoSave(){if(fail){_notice="保存失败";return false;}saved=_debt;return true;}
        void Leave(){Active=false;}
        void ResourceText(Rect r,string value,int size,int color,bool left=false)=>Check(r.Inside(ChibiTheme.card),"text outside");
        void Label(Rect r,string value,int size,int color,TextAnchor align)=>Check(r.Inside(ChibiTheme.card),"duration outside");
        bool JewelButton(float x,float y,float w,float h,string label,bool active=false,bool disabled=false,bool warm=false,int icon=-1)
        {
            var r=new Rect(x,y,w,h);
            Check(r.Inside(ChibiTheme.card)&&w>=96&&h>=44&&!buttons.Exists(r.Overlaps),"unsafe action "+label);
            buttons.Add(r);
            if(disabled || label!=tap)return false;
            tap=null;
            return true;
        }
        bool ActionItem(Rect r,string label,UiMark icon,bool caution)=>JewelButton(r.x,r.y,r.width,r.height,label);
        void Frame(string action=null,EventType type=EventType.Repaint)
        {
            buttons.Clear();tap=action;
            Event.current=new Event{type=type,keyCode=KeyCode.Escape};
            Check(DrawRecovery() && tap==null,"missing recovery action "+action);
            var r=ChibiTheme.card;
            Check(r.Inside(new Rect(0,0,W,H)) && r.width*r.height<=W*H*.23f,"card too large");
        }
        void Exercise()
        {
            _debt=3;OfferRecoveryChoice();
            Check(!WaitingForRecoveryChoice,"short absence blocked");
            _debt=73;OfferRecoveryChoice();
            Time.realtimeSinceStartupAsDouble=10;
            Frame(type:EventType.Layout);
            Check(double.IsInfinity(_choiceUntil),"countdown before first paint");
            Time.realtimeSinceStartupAsDouble=65;
            Frame();
            Check(_choiceUntil==70 && WaitingForRecoveryChoice,"missing full countdown");
            Time.realtimeSinceStartupAsDouble=70;
            Check(!WaitingForRecoveryChoice,"expired choice");
            OfferRecoveryChoice();Frame();Frame("立即推演");
            Check(!WaitingForRecoveryChoice && !_suspendCatchUp,"start now");
            BeginRecovery();_debt=37;_realm.Time+=36;
            Frame("暂缓");Frame("放弃剩余时间");
            Check(_confirmDiscard && _suspendCatchUp && _debt==37,"discard without confirmation");
            GUIUtility.hotControl=11;
            Frame(type:EventType.KeyDown);
            Check(_suspendCatchUp && !_confirmDiscard && _debt==37 && GUIUtility.hotControl==0 &&
                  Event.current.type==EventType.Used,"back changed recovery");
            Frame("继续推演");
            Check(!_suspendCatchUp && _debt==37 && _pendingAtStart==73,"progress lost");
            Frame("放弃剩余时间");fail=true;Frame("确认放弃");
            Check(_suspendCatchUp && _debt==37 && !_confirmDiscard && _realm.Time==46,"failed save discarded progress");
            Frame();fail=false;Frame("放弃剩余时间");Frame("确认放弃");
            Check(!HasRecovery && saved==0 && _realm.Time==46 && !_catchingUp,"discard rollback");
            _debt=31*86400;OfferRecoveryChoice();Frame();
            Check(_suspendCatchUp && !WaitingForRecoveryChoice && _clockWarning!=null,"clock anomaly not held");
            Frame("继续推演");fail=true;Frame("保存并回首页");
            Check(Active && _suspendCatchUp && _debt==31*86400,"failed exit advanced time");
            fail=false;Frame("保存并回首页");
            Check(!Active && saved==31*86400 && !DrawRecovery(),"saved time lost");
            Active=IsNetworked=true;
            Check(!DrawRecovery(),"network prompt");
            Check(RecoveryDuration(73)=="1 分 13 秒" && RecoveryDuration(90061)=="1 天 01:01:01","time units");
        }
        public static void TestRecovery()
        {
            foreach(int width in new[]{920,1024,1280,1920})new RealmBootstrap{W=width}.Exercise();
        }
    }
}
'@
Add-Type -TypeDefinition $ui
[Zhulu.Presentation.RealmBootstrap]::TestRecovery()
Write-Host 'PASS 4 recovery layouts, countdown, pause, resume, discard confirmation, failed saves and network isolation'
