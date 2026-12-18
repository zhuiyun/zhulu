using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private bool _suspendCatchUp,_catchingUp;
        private long _backFrom;
        private double _pendingAtStart,_choiceUntil;
        private int _backFood,_backMetal,_backTroops,_backCities;
        private const string QuickPauseMessage="后台期间快速遭遇已暂停，现从离开处继续";
        private const int ImmediateRecoverySeconds=3;
        private const double ConfirmOfflineSeconds=30*86400;
        private string _clockWarning;
        private bool QuickPauses => !IsNetworked && !InRealm && Host?.State.Config.Mode==MatchMode.Quick &&
            !Host.State.Config.Front;
        private bool WaitingForRecoveryChoice => _debt>0 && _choiceUntil>Time.realtimeSinceStartupAsDouble;

        private void ClearRecovery()
        {
            _suspendCatchUp=_catchingUp=false;
            _pendingAtStart=_choiceUntil=0;
            _clockWarning=null;
        }

        private void ReportRecovery(string message)
        {
            if(_page==Page.Battle) _input.ShowReport(message);
            else _notice=message;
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
            if(InRealm)
            {
                food=_realm.Local.Food;
                metal=_realm.Local.Metal;
                foreach(var cell in _realm.Cells)
                    if(cell.Owner==_realm.Player) { cities++; troops+=cell.Garrison; }
                return _realm.Time;
            }
            var state=Host.State;
            var p=state.Players[PlayerSide];
            food=(int)p.Food;
            metal=(int)p.Metal;
            foreach(var b in state.Buildings) if(b.Side==PlayerSide && b.Ready) cities++;
            foreach(var u in state.Units) if(u.Side==PlayerSide) troops++;
            return state.Tick/10;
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
            string summary=$"推进 {elapsed/60}分{elapsed%60}秒　物资{delta(food-_backFood)}　金属{delta(metal-_backMetal)}　"+
                (InRealm ? "驻军" : "兵力")+delta(troops-_backTroops)+"　"+(InRealm ? "领地" : "建筑")+delta(cities-_backCities);
            if(InRealm)
            {
                _realm.News.Add(summary);
                if(_realm.News.Count>40) _realm.News.RemoveAt(0);
            }
            ReportRecovery(summary);
            AutoSave();
        }

        private bool DrawRecovery()
        {
            if(!Active || _debt<=0 || IsNetworked) return false;
            if(double.IsPositiveInfinity(_choiceUntil)) _choiceUntil=Time.realtimeSinceStartupAsDouble+5;
            bool waiting=WaitingForRecoveryChoice;
            float x=W/2-300,y=H/2-143;
            Box(0,0,W,H,ChibiTheme.Lagoon);
            ChibiTheme.Panel(new Rect(x-24,y-18,648,308));
            Txt(x,y,600,44,_suspendCatchUp ? "战局推演已暂停" : waiting ?
                $"{Math.Ceiling(_choiceUntil-Time.realtimeSinceStartupAsDouble):0} 秒后自动推演" : "正在补算后台时间",24);
            double progress=1-_debt/Math.Max(_debt,_pendingAtStart);
            ChibiTheme.Info(new Rect(x,y+51,600,8));
            ChibiTheme.Fill(new Rect(x,y+51,600*(float)progress,8),ChibiTheme.Pine,4);
            Txt(x,y+65,600,40,$"已完成 {progress:P0}　·　剩余游戏时间 {Math.Ceiling(_debt):0} 秒",17);
            if(waiting && Btn(x,y+112,139,48,"立即推演",true)) _choiceUntil=0;
            if(Btn(x+(waiting ? 151 : 0),y+112,waiting ? 139 : 290,48,_suspendCatchUp ? "继续推演" : "暂缓推演",!waiting))
            {
                _choiceUntil=0;
                _suspendCatchUp=!_suspendCatchUp;
                if(!_suspendCatchUp) _clockWarning=null;
            }
            if(Btn(x+302,y+112,298,48,"保存进度并返回首页") && AutoSave()) { Leave(); return true; }
            if(Btn(x,y+175,214,48,"放弃剩余后台时间",warm:true)) DiscardRemaining();
            Txt(x+228,y+175,372,48,"保留已推演进度，放弃的时间不产生收益",16);
            if(_notice.StartsWith("保存失败",StringComparison.Ordinal))
                Txt(x,y+232,600,40,_notice,16);
            else if(_clockWarning!=null) Txt(x,y+232,600,40,_clockWarning,16);
            return true;
        }
    }
}
