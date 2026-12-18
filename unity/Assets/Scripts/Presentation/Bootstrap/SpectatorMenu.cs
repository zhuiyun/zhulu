using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private static readonly string[] Maps={"涿郡桃溪","剑阁雄关","荆襄水网","汉中台地","凉州绿洲","洞庭群岛","夷陵深林","赤壁江湾","洛阳城郭","长坂险坡","官渡粮道","祁山栈道"};
        private static readonly string[] Modes={"开疆立国","护送商队","三津争夺","破城决胜","快速遭遇","攻城之战","无尽坚守"};
        private static readonly string[] Objectives={
            "从四名农民起家，采集资源、建兵营、招募军士，攻破敌方主城。30 分钟结算。",
            "护送商队回到己方，集齐 8 张商票或摧毁对方主基地。20 分钟结算。",
            "开战 3 分钟后，控制至少两处据点开始计分。先到 420 分获胜。",
            "两岸正面对决，保护主基地并摧毁对手的主基地。20 分钟结算。",
            "15 分钟决胜。第 1 分钟后，每处有效据点每秒得 1 分，摧毁主城可直接获胜。",
            "攻方带两部自备补给的攻城器，守方有坚城和望楼。45 分钟未破城则守方胜。",
            "守方有坚城和望楼，攻方每 90 秒增援一波，攻破敌方主城获胜。"};
        private static readonly int[] Army={2,6,12,36,60};
        private static readonly string[] Doctrines={"随机","强攻","固守","兴业","游骑","控点","护运","均衡"};
        private bool _hosting, _switchDefender;
        private int _personality, _armyIndex=2;
        private int DefendingSide => (Mode==MatchMode.Survival ? 0 : 1)^(_switchDefender ? 1 : 0);

        private void Reroll()
        {
            var previous=FordGameHost.RollWestHome(new MatchConfig{Seed=Seed,Map=Map});
            if(!uint.TryParse(_seedField,out uint current)) current=Seed;
            var oldChoice=FordGameHost.RollWestHome(new MatchConfig{Seed=current,Map=Map});
            var next=new MatchConfig{Map=Map};
            Vec2 home;
            do
            {
                next.Seed=(uint)UnityEngine.Random.Range(1,int.MaxValue);
                home=FordGameHost.RollWestHome(next);
            } while(home.Equals(previous) || home.Equals(oldChoice));
            _seedField=next.Seed.ToString();
        }

        private MatchConfig Config(int mask) => new MatchConfig {
            Seed=Seed, Map=Map, Mode=Mode, Era=Era, InitialArmy=Army[_armyIndex],
            Personality=_personality, Defender=DefendingSide,
            Factions=new[]{RealmState.Nations[0],RealmState.Nations[1]},
            Difficulty=_hosting ? 1 : _difficulty, AiMask=mask, LayoutVersion=FordGameHost.CurrentLayoutVersion
        };

        private void DrawRoomSetup()
        {
            float x=W/2-420, y=H/2-234;
            if(Btn(x,y,98,42,"返回"))
            {
                _page=_aiSetup ? Page.Watch : Page.Network;
                _aiSetup=false;
                _notice="";
                return;
            }
            Txt(x+126,y,447,42,_aiSetup ? "观战   /   双方 AI 设定" : "局域网   /   房主设定",24);
            if(Era==Era.Industry) DrawVehicleStyle(x+591,y,244);
            y+=59;
            for(int i=0;i<Eras.Length;i++) if(Btn(x+i*210,y,204,46,Eras[i],selected:(int)Era==i)) Era=(Era)i;
            if(_hosting)
            {
                if(Btn(x+428,y,410,46,"观战权限  ·  "+WatchRuleName(_plannedWatch)+"  ⇄",selected:_plannedWatch!=WatchClosed))
                    _plannedWatch=_plannedWatch==1 ? WatchClosed : _plannedWatch+1;
            }
            else for(int i=0;i<Levels.Length;i++)
                if(Btn(x+428+i*138,y,132,46,Levels[i],selected:i==_difficulty)) _difficulty=i;
            y+=55;
            for(int i=0;i<Modes.Length;i++)
                if(Btn(x+i*120,y,115,44,Modes[i],selected:(int)Mode==i))
                {
                    Mode=(MatchMode)i;
                    _switchDefender=false;
                }
            for(int i=0;i<Maps.Length;i++)
                if(Btn(x+i%6*140,y+50+i/6*50,135,46,Maps[i],selected:(int)Map==i)) Map=(MapKind)i;
            float row=y+151;
            if(_aiSetup)
            {
                Txt(x,row,196,43,"西岸 AI    对    东岸 AI",16);
                if(Btn(x+199,row,246,43,_shareAi ? "局域网共享 · 全图" : "仅本机观看",selected:_shareAi))
                    _shareAi=!_shareAi;
            }
            else Txt(x,row,435,43,"西岸房主    对    东岸访客",16);
            if(Mode==MatchMode.Lords) Txt(x+463,row,195,43,"双方各 4 名农民");
            else if(Btn(x+453,row,196,43,"初始兵力  "+Army[_armyIndex]+" 人 / 方")) _armyIndex=(_armyIndex+1)%Army.Length;
            if(Mode==MatchMode.Siege || Mode==MatchMode.Survival)
            {
                if(Btn(x+655,row,179,43,DefendingSide==0 ? "西岸守城 ⇄" : "东岸守城 ⇄")) _switchDefender=!_switchDefender;
            }
            else if(_aiSetup && Btn(x+655,row,179,43,"双方方略  "+Doctrines[_personality]))
                _personality=(_personality+1)%Doctrines.Length;
            Txt(x,y+196,838,27,Objectives[(int)Mode],15);
            y+=246;
            Txt(x,y,88,46,"种子");
            _seedField=Field(x+67,y,193,_seedField,10);
            if(Btn(x+269,y,154,46,"重抽出生点")) Reroll();
            if(Btn(x+456,y,379,48,_aiSetup ? "开始 AI 观战" : "创建房间",true))
            {
                if(!uint.TryParse(_seedField,out Seed)) { _notice="请填写有效种子"; return; }
                if(_aiSetup) BeginAiWatch(Config(3), _shareAi);
                else if(_hosting) Connect(true);
            }
        }

        private bool _shareAi;
        private static string WatchRuleName(int value) => value switch {
            WatchAll => "开放全图", 0 => "仅看西岸", 1 => "仅看东岸", _ => "关闭"
        };

        private void EnterWatchMenu()
        {
            _page = Page.Watch;
            _notice = "";
            _shareAi = _hosting = _aiSetup = false;
        }

        private void AiPreset(MapKind map, MatchMode mode, int army)
        {
            Reroll();
            var config = Config(3);
            config.Seed = uint.Parse(_seedField);
            config.Map = map;
            config.Mode = mode;
            config.Era = Era.Kingdom;
            config.InitialArmy = army;
            config.Difficulty = config.Defender = 1;
            config.Personality = 0;
            BeginAiWatch(config, _shareAi);
        }

        private void BeginGrandBattle() => BeginAiWatch(FordGameHost.GrandBattle(), _shareAi);

        private void DrawWatchMenu()
        {
            float x = W/2-400, y = H/2-222;
            if (Btn(x,y,100,44,"返回"))
            {
                if (RemoteViewer) { CloseAudience(); _watchRole=WatchRole.None; EnterWatchMenu(); }
                else Leave();
                return;
            }
            Txt(x+119,y,415,44,_page==Page.WatchLobby ? "局域网观战" : "观战",27);
            if (_page == Page.WatchLobby)
            {
                Txt(x,y+105,800,42,_watchLink.Status,23);
                if (_watchRoom != null)
                {
                    Txt(x,y+165,800,44,$"{Modes[(int)_watchRoom.Mode]}  ·  {Maps[(int)_watchRoom.Map]}  ·  {WatchRuleName(_watchRule)}");
                    Txt(x,y+212,800,44,$"观众 {_watchCount}/{SpectatorLink.Capacity}    等待双方准备，开战后自动进入。");
                }
                else Txt(x,y+165,800,44,"等待房主发送房间信息。请确认同一局域网、游戏版本与观战码。");
                return;
            }

            if (Btn(x+562,y,238,44,_shareAi ? "AI 局共享 · 全图" : "AI 局仅本机",_shareAi))
                _shareAi = !_shareAi;
            Txt(x,y+49,800,32,_shareAi ? "AI 自动对战    同网朋友可凭观战码加入，联机固定 1 倍。" :
                "AI 自动对战    选一场直接观看，或自定义地图、玩法和难度。",17);
            if (Btn(x,y+85,192,52,"建城  ·  涿郡桃溪",true))
            { AiPreset(MapKind.Valley,MatchMode.Lords,4); return; }
            if (Btn(x+202,y+85,192,52,"会战  ·  官渡粮道",true))
            { AiPreset(MapKind.Guandu,MatchMode.Points,36); return; }
            if (Btn(x+404,y+85,192,52,"攻城  ·  剑阁雄关",true))
            { AiPreset(MapKind.Ridge,MatchMode.Siege,12); return; }
            if (Btn(x+606,y+85,194,52,"自定义 AI 对战"))
            {
                Reroll();
                _aiSetup = true;
                _page = Page.Setup;
                _notice = "";
                return;
            }

            if (Btn(x,y+146,398,56,"大会战  ·  200 对 200",true))
            { BeginGrandBattle(); return; }
            Txt(x+416,y+146,384,56,"汉中台地  ·  破城决胜  ·  1 倍速",17);

            Txt(x,y+211,800,32,"局域网观战",23);
            Txt(x,y+244,356,33,"房主的 IPv4 地址");
            Txt(x+370,y+244,216,33,"六位观战码");
            _ip = Field(x,y+282,350,_ip,15);
            _watchPin = Field(x+370,y+282,215,_watchPin,6);
            if (Btn(x+605,y+281,195,49,"加入观战",true)) JoinAudience();
            Txt(x,y+335,800,35,"使用同版本和可信 Wi-Fi。观战码与参战码不同，观众中途进出不影响比赛。",16);
            Txt(x,y+375,800,32,"单指拖图，双指缩放和旋转，双击单位跟随。战况变化时可开启自动导播。",15);
        }

        private void DrawAudienceAccess(float x, float y, float width)
        {
            string status = _watchLink.Online
                ? $"观战码  {_watchPin}   ·   观众 {_watchLink.Count}/{SpectatorLink.Capacity}"
                : _watchLink.Status;
            Txt(x,y,width-132,46,status,16);
            if (!Btn(x+width-126,y,126,46,"关闭观战")) return;
            CloseAudience();
            if (IsNetworked && _link.Server) _link.Send("V");
        }

        private void DrawWatchPause()
        {
            var state = Host.State;
            float x = W/2-295, y = H/2-203;
            string time = $"{state.Tick/600:00}:{state.Tick/10%60:00}";
            if (_page == Page.Result)
            {
                string result = state.Winner < 0 ? "双方战平" :
                    (state.Winner == 0 ? "西岸" : "东岸")+"  ·  "+state.Players[state.Winner].Faction+" 获胜";
                Txt(x,y+18,590,65,result,36);
                Txt(x,y+95,590,44,state.ResultReason,21);
                Txt(x,y+148,590,40,$"用时  {time}     西岸  {state.Score[0]}     东岸  {state.Score[1]}",18);
                Txt(x,y+196,590,48,Maps[(int)state.Config.Map]+"  ·  "+Modes[(int)state.Config.Mode]+"  ·  种子 "+state.Config.Seed);
                if (IsLocalSpectator && Btn(x,y+263,590,52,"按原设置再看一局",true))
                {
                    var config=state.Config;
                    bool share=Broadcasting;
                    Leave();
                    BeginAiWatch(config,share);
                    return;
                }
                if (Btn(x,y+333,590,52,"返回观战大厅")) { Leave(); EnterWatchMenu(); }
                return;
            }

            string heading = CanControlSpectatorTime ? "AI 对战已暂停" : Broadcasting ? "共享 AI 对战" : "局域网观战";
            Txt(x,y,590,59,heading+"    "+time,27);
            Txt(x,y+65,590,38,Maps[(int)state.Config.Map]+"  ·  "+Modes[(int)state.Config.Mode]+"  ·  "+
                WatchRuleName(SpectatorPerspective),17);
            if (CanControlSpectatorTime)
            {
                bool grand=FordGameHost.IsGrandBattle(state.Config);
                if(grand) Txt(x,y+122,590,49,"大会战固定 1 倍速，优先保持操作流畅。",17);
                for(int i=0;!grand && i<3;i++)
                {
                    int speed=1<<i;
                    if(Btn(x+i*200,y+122,190,49,speed+" 倍速",TimeScale==speed && !Paused))
                    { TimeScale=speed; Paused=false; _page=Page.Battle; return; }
                }
                if(Btn(x,y+188,590,49,"暂停推演，查看战场",Paused))
                { Paused=true; _page=Page.Battle; return; }
            }
            else if (Broadcasting)
            {
                Txt(x,y+118,590,44,"房主地址  "+_addresses);
                DrawAudienceAccess(x,y+180,590);
            }
            else
            {
                Txt(x,y+118,590,44,"观众 "+_watchCount+"/"+SpectatorLink.Capacity+"   ·   "+WatchRuleName(_watchRule));
                Txt(x,y+178,590,44,_remotePlaying ? "比赛继续进行，退出观战不会影响其他人。" : "等待房主恢复比赛。");
            }
            if(Btn(x,y+263,590,52,CanControlSpectatorTime ? "继续推演" : "返回战场",true))
            { Paused=false; _page=Page.Battle; _notice=""; }
            if(Btn(x,y+330,284,52,"声音与画质")) { _previous=Page.Pause; _page=Page.Sound; }
            if(Btn(x+301,y+330,289,52,Broadcasting ? "结束共享对战" : "退出观战")) Leave();
        }
    }
}
