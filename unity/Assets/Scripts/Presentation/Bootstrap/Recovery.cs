using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private bool _suspendCatchUp,_catchingUp,_confirmDiscard;
        private bool HasRecovery => Active && _debt>0 && !IsNetworked;
        private long _backFrom;
        private double _pendingAtStart,_choiceUntil;
        private int _backFood,_backMetal,_backTroops,_backCities;
        private const int ImmediateRecoverySeconds=3;
        private const double ConfirmOfflineSeconds=30*86400;
        private string _clockWarning;
        private bool WaitingForRecoveryChoice => _debt>0 && _choiceUntil>Time.realtimeSinceStartupAsDouble;

        private void ClearRecovery()
        {
            _suspendCatchUp=_catchingUp=_confirmDiscard=false;
            _pendingAtStart=_choiceUntil=0;
            _clockWarning=null;
        }

        private void ReportRecovery(string message)
        {
            _notice=message;
        }

        private void AddAbsence(long utcTicks,double? elapsed=null)
        {
            // Only a cold start needs the wall clock for simulation.
            _clockWarning=null;
            double wall=utcTicks>0 ? (DateTime.UtcNow.Ticks-utcTicks)/(double)TimeSpan.TicksPerSecond : -1;
            double seconds=elapsed ?? wall;
            if(seconds<0 || double.IsNaN(seconds) || double.IsInfinity(seconds))
            {
                _clockWarning="计时异常，已忽略本次离开时长";
            }
            else
            {
                if(elapsed.HasValue && Math.Abs(wall-seconds)>5)
                    _clockWarning="系统时间有变化，已按实际离开时长计时";
                _debt+=seconds;
                if(_catchingUp) _pendingAtStart+=seconds;
            }
            if(_clockWarning!=null && _debt<=ImmediateRecoverySeconds) ReportRecovery(_clockWarning);
        }

        private void OfferRecoveryChoice()
        {
            // Preserve a possibly legitimate long absence, including when an old save
            // already converted a changed wall clock into a large pending interval.
            if(_debt>ConfirmOfflineSeconds)
            {
                _suspendCatchUp=true;
                _clockWarning="待推演时间超过 30 天，请核对系统时间后决定是否继续推演";
            }
            // Start the countdown only when the choice has actually been drawn.
            _choiceUntil=_debt>ImmediateRecoverySeconds && !_suspendCatchUp ? double.PositiveInfinity : 0;
        }

        private void DiscardRemaining()
        {
            _confirmDiscard=false;
            double remaining=_debt;
            _debt=0;
            _suspendCatchUp=false;
            if(!AutoSave())
            {
                _debt=remaining;
                _choiceUntil=0;
                _suspendCatchUp=true;
                return;
            }
            ClearRecovery();
            ReportRecovery($"已放弃剩余 {Math.Ceiling(remaining):0} 秒，已推演的进度保留");
        }

        // Sample only the returning player's information. Never persist a second copy of the battle.
        private long Situation(out int food,out int metal,out int troops,out int cities)
        {
            cities=troops=0;
            food=_realm.Local.Food;
            metal=_realm.Local.Coins;
            foreach(var cell in _realm.Cells)
                if(cell.Owner==_realm.Player){cities++;troops+=cell.Garrison;}
            return _realm.Time;
        }

        private void BeginRecovery()
        {
            _catchingUp=true;
            _pendingAtStart=_debt;
            _backFrom=Situation(out _backFood,out _backMetal,out _backTroops,out _backCities);
        }

        private void EndRecovery()
        {
            long elapsed=Situation(out int food,out int metal,out int troops,out int cities)-_backFrom;
            ClearRecovery();
            // Even a single step can finish a battle. Persist completion independently
            // of whether the absence was long enough to warrant a summary.
            if(elapsed<5) { AutoSave(); return; }
            string delta(int value)=>value.ToString("+0;-0;0");
            string summary=$"推进 {elapsed/60}分{elapsed%60}秒　粮食{delta(food-_backFood)}　铜钱{delta(metal-_backMetal)}　"+
                (InRealm ? "驻军" : "兵力")+delta(troops-_backTroops)+"　"+(InRealm ? "领地" : "建筑")+delta(cities-_backCities);
            if(InRealm)
            {
                _realm.News.Add(summary);
                if(_realm.News.Count>40) _realm.News.RemoveAt(0);
            }
            ReportRecovery(summary);
            AutoSave();
        }

        private static string RecoveryDuration(double seconds)
        {
            double total=Math.Ceiling(seconds);
            if(total<60)return $"{total:0} 秒";
            if(total<3600)return $"{Math.Floor(total/60):0} 分 {total%60:0} 秒";
            string days=total<86400?"":$"{Math.Floor(total/86400):0} 天 ";
            return days+$"{Math.Floor(total%86400/3600):00}:{Math.Floor(total%3600/60):00}:{total%60:00}";
        }

        private void HoldRecovery(bool confirmDiscard)
        {
            _choiceUntil=0;
            _suspendCatchUp=true;
            _confirmDiscard=confirmDiscard;
        }

        private bool DrawRecovery()
        {
            if(!HasRecovery)return false;
            var e=Event.current;
            if(e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape)
            {
                // Back holds the simulation, even when cancelling a discard.
                GUIUtility.hotControl=0;
                HoldRecovery(false);
                e.Use();
                return true;
            }
            if(double.IsPositiveInfinity(_choiceUntil) && e.type==EventType.Repaint)
                _choiceUntil=Time.realtimeSinceStartupAsDouble+5;
            string duration=RecoveryDuration(_debt);
            if(_confirmDiscard)
            {
                var prompt=new Rect((W-414)/2,(H-156)/2,414,156);
                ChibiTheme.Panel(prompt);
                float left=prompt.x+16,top=prompt.y+12;
                ResourceText(new Rect(left,top,382,36),"放弃剩余 "+duration+"？",21,ChibiTheme.Ink);
                ResourceText(new Rect(left,top+38,382,32),"已推演的进度会保留，剩余时间不再产生收益。",15,ChibiTheme.Muted);
                if(JewelButton(left,top+80,187,48,"返回",true))_confirmDiscard=false;
                if(JewelButton(left+195,top+80,187,48,"确认放弃",warm:true))DiscardRemaining();
                return true;
            }

            // Keep the three actions in place during countdown, pause and catch-up.
            // Only extend the card when a clock or storage warning needs a row.
            bool waiting=WaitingForRecoveryChoice;
            bool failed=_notice.StartsWith("保存失败",StringComparison.Ordinal);
            string warning=failed?"保存失败，请检查存储空间后重试。":_clockWarning;
            float height=warning==null?168:202;
            var panel=new Rect((W-492)/2,(H-height)/2,492,height);
            ChibiTheme.Panel(panel);
            float x=panel.x+16,y=panel.y+10;
            string status=_suspendCatchUp?"离线推演已暂缓":waiting?"离线推演":"正在推演";
            ChibiTheme.Mark(new Rect(x+2,y+7,26,26),UiMark.Time);
            ResourceText(new Rect(x+36,y,188,40),status,19,ChibiTheme.Ink,true);
            Label(new Rect(x+224,y,232,40),"剩余 "+duration,17,ChibiTheme.Pine,TextAnchor.MiddleRight);
            double progress=1-_debt/Math.Max(_debt,_pendingAtStart);
            var line=new Rect(x,y+45,460,5);
            ChibiTheme.Fill(line,ChibiTheme.Rule,2.5f);
            if(progress>0)ChibiTheme.Fill(new Rect(x,line.y,line.width*(float)progress,5),ChibiTheme.Pine,2.5f);
            float row=y+60;
            if(warning!=null)
            {
                ResourceText(new Rect(x,row-5,460,32),warning,15,ChibiTheme.Danger,true);
                row+=34;
            }
            bool running=!waiting && !_suspendCatchUp;
            if(JewelButton(x,row,151,48,waiting?"立即推演":running?"推演中":"继续推演",true,running))
            {
                _choiceUntil=0;
                _suspendCatchUp=false;
                _clockWarning=null;
            }
            if(JewelButton(x+159,row,106,48,"暂缓",disabled:_suspendCatchUp))HoldRecovery(false);
            if(JewelButton(x+273,row,187,48,"保存并回首页",icon:(int)UiMark.Save))
            {
                if(AutoSave())Leave();
                else HoldRecovery(false);
                return true;
            }

            string hint=_suspendCatchUp?"继续后按原进度推演":$"已推演 {progress:P0}";
            if(waiting && !double.IsPositiveInfinity(_choiceUntil))
                hint=$"{Math.Max(1,Math.Ceiling(_choiceUntil-Time.realtimeSinceStartupAsDouble)):0} 秒后自动推演";
            ResourceText(new Rect(x+3,row+50,268,42),hint,15,ChibiTheme.Muted,true);
            if(ActionItem(new Rect(x+307,row+50,153,44),"放弃剩余时间",UiMark.None,caution:true))
                HoldRecovery(true);
            return true;
        }
    }
}
