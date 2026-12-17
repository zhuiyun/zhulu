using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public static class GameSkin
    {
        private static Font _font;
        public static Font Font
        {
            get
            {
                if(_font==null) _font=Resources.Load<Font>("Fonts/LXGWWenKai-Regular");
                if(_font==null) _font=UnityEngine.Font.CreateDynamicFontFromOSFont(new[]{
                    "Microsoft YaHei","Noto Sans CJK SC","Droid Sans Fallback","PingFang SC","Heiti SC","Arial Unicode MS","Arial"},20);
                return _font;
            }
        }
    }

    public sealed partial class BattleBootstrap
    {
        public Texture2D TitleArt, HomeButtons, ValleyArt, Crest, MapArt, OrdersArt;
        private string _heldHomeAction;
        private static readonly string[] Maps={"涿郡桃溪","剑阁雄关","荆襄水网","汉中台地","凉州绿洲","洞庭群岛","夷陵深林","赤壁江湾","洛阳城郭","长坂险坡","官渡粮道","祁山栈道"};
        private static readonly string[] Eras={"三国 · 冷兵器","三国 · 机关火器"};
        private static readonly string[] Modes={"开疆立国","护送商队","三津争夺","破城决胜","快速遭遇","攻城之战","无尽坚守"};
        private static readonly string[] Objectives={
            "从四名农民起家，采集资源、建兵营、招募军士，攻破敌方主城。30 分钟结算。",
            "护送商队回到己方，集齐 8 张商票或摧毁对方主基地。20 分钟结算。",
            "开战 3 分钟后，控制至少两处据点开始计分。先到 420 分获胜。",
            "两岸正面对决，保护主基地并摧毁对手的主基地。20 分钟结算。",
            "15 分钟决胜。第 1 分钟后，每处有效据点每秒得 1 分，摧毁主城可直接获胜。",
            "攻方带两部自备补给的攻城器，守方有坚城和望楼。45 分钟未破城则守方胜。",
            "守方有坚城和望楼，攻方每 90 秒增援一波，攻破敌方主城获胜。"};
        private static readonly string[] Levels={"初试","标准","强敌"};
        private static readonly int[] Army={2,6,12,36,60};
        private static readonly string[] Origins={
            "曹魏据守中原，虎贲卫披坚执锐，军鼓一响，众军齐进。",
            "蜀汉凭险据守，工匠修筑蜀道，斥候穿越山林，伏兵直出险关。",
            "东吴经营江东水路，弓手掩护商队，联络沿江城镇。",
            "群雄逐鹿中原，西凉铁骑与白马义从沿驿道疾驰，争夺关隘。"};
        private static readonly Color PanelColor=new Color32(48,70,65,255);
        private static readonly Color Gold=new Color32(255,204,112,255);
        private static readonly Color Ink=new Color32(36,29,32,255);
        private static readonly Color Paper=new Color32(255,243,210,255);
        private static readonly Color Teal=new Color32(44,125,108,255);
        private GUIStyle _label,_field,_homeCaption;
        private int _west,_east=3,_difficulty=1,_side,_armyIndex=2,_sizeIndex=1,_powers=6;
        private string _seedField;
        private bool _hosting;
        private float W,H;
        private int _menuRevision = -1;

        public void SelectCue() { _sound?.Cue("select"); Pulse(); }

        private static void Box(float x,float y,float w,float h,Color color)
        {
            Color old=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=old;
        }

        private void Label(Rect rect,string label,int size,Color color,TextAnchor align,bool literal=false)
        {
            _label??=new GUIStyle(GUI.skin.label){font=GameSkin.Font,richText=false,wordWrap=false,clipping=TextClipping.Clip};
            _label.fontSize=size;
            _label.normal.textColor=color;
            _label.alignment=align;
            GUI.Label(rect,literal ? label : MenuText(label),_label);
        }

        private void Txt(float x,float y,float w,float h,string label,int size=16) =>
            Label(new Rect(x,y,w,h),label,size,Paper,TextAnchor.MiddleLeft);

        private static void Plaque(Rect r,Color color,float radius=8) =>
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,radius);

        private static Rect Inset(Rect r, float d) => new Rect(r.x+d,r.y+d,r.width-2*d,r.height-2*d);

        private bool Btn(float x,float y,float w,float h,string label,bool active=false)
        {
            var r=new Rect(x,y,w,h);
            bool pressed=GUI.Button(r,GUIContent.none,GUIStyle.none);
            Plaque(r,active ? new Color32(255,237,158,255) : new Color32(146,121,81,255));
            Plaque(Inset(r,1.5f),active ? Gold : r.Contains(Event.current.mousePosition) ? Teal : PanelColor,7);
            Label(r,label,Mathf.Min(17,Mathf.Max(12,Mathf.FloorToInt((w-6)/Mathf.Max(1,label.Length)))),
                active ? Ink : Paper,TextAnchor.MiddleCenter);
            if(pressed) SelectCue();
            return pressed;
        }

        private string Field(float x,float y,float width,string value,int max)
        {
            _field??=new GUIStyle(GUI.skin.textField) {font=GameSkin.Font,fontSize=19,alignment=TextAnchor.MiddleCenter};
            return GUI.TextField(new Rect(x,y,width,46),value,max,_field);
        }

        private void OnGUI()
        {
            if(_store==null || _collapseRemaining>0) return;
            bool waiting=IsNetworked && _started && !_link.Online;
            if(_page==Page.Battle && !waiting && _debt<=0) return;
            Rect safe=ScreenLayout.Current;
            if (_menuRevision != ScreenLayout.Revision)
            {
                // A held button or map drag must never be released against a new layout.
                if (_menuRevision >= 0)
                {
                    GUIUtility.hotControl = 0;
                    _heldHomeAction = null;
                    CancelAtlasInput();
                }
                _menuRevision = ScreenLayout.Revision;
            }
            float scale=ScreenLayout.MenuScale(safe);
            if(scale<=0) return;
            W=safe.width/scale;
            H=safe.height/scale;
            Matrix4x4 old=GUI.matrix;
            if(_page!=Page.Battle)
            {
                if(ValleyArt==null) Box(0,0,Screen.width,Screen.height,Ink);
                else GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),ValleyArt,ScaleMode.ScaleAndCrop,false);
                if(_page!=Page.Home) Box(0,0,Screen.width,Screen.height,new Color32(28,25,28,233));
            }
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax,0),Quaternion.identity,new Vector3(scale,scale,1));
            try
            {
                if(_page!=Page.Home && _page!=Page.World && _page!=Page.Battle)
                {
                    Box(30,5,W-60,2,Gold);
                    Box(30,H-11,W-60,1,Teal);
                }
                if(DrawRecovery()) return;
                switch(_page)
                {
                    case Page.Home: DrawHome(); break;
                    case Page.Setup: DrawSetup(false); break;
                    case Page.WorldSetup: DrawSetup(true); break;
                    case Page.Network: case Page.Lobby: DrawNetwork(); break;
                    case Page.World: DrawRealm(); break;
                    case Page.Slots: DrawSlots(); break;
                    case Page.Pause: case Page.Result: DrawPause(); break;
                    case Page.Sound: case Page.Help: DrawOptions(); break;
                    case Page.Battle:
                        Box(W/2-235,H/2-49,470,98,Ink);
                        Txt(W/2-210,H/2-29,315,58,"连接中断，战局暂停，等待重连");
                        if(Btn(W/2+100,H/2-24,105,48,"退出房间")) Leave();
                        break;
                }
                if(!string.IsNullOrEmpty(_notice))
                {
                    var note=new Rect(Mathf.Max(340,W/2-205),H-38,410,32);
                    if(_page==Page.Home) Plaque(note,Ink);
                    else note=new Rect(28,H-36,W-56,30);
                    Label(note,_notice,15,Gold,TextAnchor.MiddleCenter);
                }
            }
            finally { GUI.matrix=old; }
        }

        private bool HomeAction(Rect r,string label,Rect sprite)
        {
            if(HomeButtons==null) return Btn(r.x,r.y,r.width,r.height,label);
            int previous=GUIUtility.hotControl;
            bool pressed=GUI.Button(r,GUIContent.none,GUIStyle.none);
            if(previous!=GUIUtility.hotControl) _heldHomeAction=GUIUtility.hotControl==0 ? null : label;
            if(pressed) SelectCue();

            // Keep the full hit target while the illustrated button moves underneath the finger.
            bool over=r.Contains(Event.current.mousePosition);
            bool held=over && GUIUtility.hotControl!=0 && _heldHomeAction==label;
            float scale=held ? .955f : over && GUIUtility.hotControl==0 ? 1.015f : 1f;
            float w=r.width*scale, h=w*sprite.height/sprite.width;
            var face=new Rect(r.x+(r.width-w)/2,r.y+(r.height-h)/2+(held ? 2 : 0),w,h);
            // Source rectangles use top-left pixels in the 1254 x 1254 HomeButtons atlas.
            const float side=1254f;
            var uv=new Rect(sprite.x/side,1-sprite.yMax/side,sprite.width/side,sprite.height/side);
            GUI.DrawTextureWithTexCoords(face,HomeButtons,uv);
            return pressed;
        }

        private void HomeCaption(Rect r,string text,int size)
        {
            _homeCaption??=new GUIStyle(GUI.skin.label) {
                font=GameSkin.Font,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false
            };
            _homeCaption.fontSize=size;
            _homeCaption.normal.textColor=new Color32(84,34,19,255);
            for(int dx=-1;dx<=1;dx++)
                for(int dy=-1;dy<=1;dy++)
                    if(dx!=0 || dy!=0)
                        GUI.Label(new Rect(r.x+dx,r.y+dy+.25f,r.width,r.height),text,_homeCaption);
            _homeCaption.normal.textColor=Paper;
            GUI.Label(r,text,_homeCaption);
        }

        private void DrawHome()
        {
            const float width=314;
            float x=W*.79f-width/2, y=(H-458)/2;
            var title=new Rect(x-12,y-3,width+24,146);
            if(TitleArt!=null) GUI.DrawTexture(title,TitleArt,ScaleMode.ScaleToFit,true);
            else Label(title,"逐  鹿",76,Ink,TextAnchor.MiddleCenter);
            HomeCaption(new Rect(x,y+145,width,24),"VYING FOR SUPREMACY",16);
            if(HomeAction(new Rect(x-8,y+177,width+16,64),"单机遭遇战",new Rect(0,68,1254,243)))
            {
                Reroll(); _hosting=false; _page=Page.Setup; _notice="";
            }
            if(HomeAction(new Rect(x,y+248,width,56),"九州全境·长局",new Rect(0,327,1254,225)))
            {
                RerollWorld(); _page=Page.WorldSetup; _notice="";
            }
            if(HomeAction(new Rect(x,y+311,width,56),"局域网对战",new Rect(0,566,1254,227)))
            { _page=Page.Network; _pin=""; _notice=""; }
            float half=(width-10)/2;
            if(HomeAction(new Rect(x,y+373,half,48),"继续战局",new Rect(0,820,626,179)))
            {
                string key=PlayerPrefs.GetString(LatestKey,"");
                if(key=="") _notice="还没有自动存档";
                else LoadSlot(key,true);
            }
            if(HomeAction(new Rect(x+half+10,y+373,half,48),"我的存档",new Rect(627,820,627,179))) Slots();
            if(HomeAction(new Rect(22,H-70,half,48),"战场手册",new Rect(0,1022,626,180)))
            { _previous=Page.Home; _page=Page.Help; _notice=""; }
            if(HomeAction(new Rect(22+half+10,H-70,half,48),"声音设置",new Rect(627,1022,627,180)))
            { _previous=Page.Home; _page=Page.Sound; _notice=""; }
            if(Crest!=null)
            {
                Plaque(new Rect(22,21,51,51),Gold);
                GUI.DrawTexture(new Rect(24,23,47,47),Crest);
                HomeCaption(new Rect(77,33,78,27),"v"+Application.version,15);
            }
        }

        private void Landscape(Rect rect,int index)
        {
            if(MapArt==null) return;
            GUI.DrawTextureWithTexCoords(rect,MapArt,new Rect((index%4)*.25f+.006f,index<4?.512f:.012f,.238f,.476f));
        }

        private bool MapChoice(float x,float y,int index)
        {
            bool chosen=(int)Map==index;
            var r=new Rect(x,y,135,46);
            bool clicked=GUI.Button(r,GUIContent.none,GUIStyle.none);
            Plaque(r,chosen ? Gold : new Color32(132,109,77,255));
            Plaque(Inset(r,2),chosen ? new Color32(142,54,28,255) : PanelColor);
            if(index<8) Landscape(new Rect(x+4,y+6,34,34),index);
            else
            {
                var seal=new Rect(x+5,y+7,32,32);
                Plaque(seal,new Color32(154,51,32,255),4);
                Label(seal,Maps[index].Substring(0,1),21,Gold,TextAnchor.MiddleCenter);
            }
            Label(new Rect(x+40,y,83,46),Maps[index],16,Paper,TextAnchor.MiddleCenter);
            if(chosen) Label(new Rect(x+120,y,13,46),"◆",10,Gold,TextAnchor.MiddleCenter);
            if(clicked) SelectCue();
            return clicked;
        }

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
            Factions=new[]{RealmState.Nations[_west],RealmState.Nations[_east]}, Difficulty=_difficulty, AiMask=mask
        };

        private void DrawSetup(bool world)
        {
            float x=W/2-420, y=H/2-234;
            if(Btn(x,y,98,42,"返回"))
            {
                _page=!world && _hosting ? Page.Network : Page.Home;
                _notice="";
                return;
            }
            if(world)
            {
                Txt(x+117,y,138,42,"九州全境",24);
                if(Btn(x+262,y,151,42,"山河沙盘 · 3D",!_classicRealm)) _classicRealm=false;
                if(Btn(x+420,y,151,42,"经典分区",_classicRealm)) _classicRealm=true;
            }
            else Txt(x+126,y,447,42,_hosting ? "局域网   /   房主设定" : "遭遇战   /   战场设定",24);
            if(Era==Era.Industry) DrawVehicleStyle(x+591,y,244);
            y+=59;
            for(int i=0;i<2;i++) if(Btn(x+i*210,y,204,46,Eras[i],(int)Era==i)) Era=(Era)i;
            if(!world && _hosting) Txt(x+435,y,405,46,"双人直连  ·  双方使用同一时代");
            else for(int i=0;i<3;i++)
                if(Btn(x+428+i*138,y,132,46,Levels[i],i==_difficulty)) _difficulty=i;
            y+=55;
            bool sandbox=world && !_classicRealm;
            if(sandbox)
            {
                DrawWorldChoices(x,y);
                y+=220;
            }
            else if(world)
            {
                for(int i=0;i<RealmState.Sizes.Length;i++)
                    if(Btn(x+168*i,y,162,46,RealmState.Sizes[i]+" 地区",_sizeIndex==i)) _sizeIndex=i;
                int size=RealmState.Sizes[_sizeIndex];
                _powers=Mathf.Clamp(_powers,4,size-1);
                y+=55;
                for(int i=0;i<4;i++)
                    if(Btn(x+210*i,y,204,46,RealmState.Nations[i],i==_west)) { _west=i; if(_west==_east) _east=(_west+1)%4; }
                y+=55;
                Txt(x,y,844,44,Origins[_west],18);
                y+=55;
                Txt(x,y,170,45,"初始势力  "+_powers);
                if(Btn(x+172,y,70,45,"−")) _powers=Math.Max(4,_powers-1);
                if(Btn(x+250,y,70,45,"＋")) _powers=Math.Min(size-1,_powers+1);
                if(Btn(x+328,y,80,45,"＋10")) _powers=Math.Min(size-1,_powers+10);
                if(Btn(x+424,y,170,45,"重抽局势")) { Reroll(); _powers=UnityEngine.Random.Range(4,size); }
                Txt(x+608,y,235,45,"首府受旧约保护",15);
                y+=55;
                Txt(x,y,850,43,"每 6 小时结算声望，每日更换议题。第 168 小时换届，疆域、军队与战局保留。");
            }
            else
            {
                DrawBattleSetup(x,y);
                y+=218;
            }
            y+=58;
            Txt(x,y,88,46,"种子");
            _seedField=Field(x+67,y,193,_seedField,10);
            if(Btn(x+269,y,154,46,"重抽出生点"))
            {
                if(sandbox) RerollWorld();
                else Reroll();
            }
            if(Btn(x+456,y,379,48,sandbox ? "进入 "+RealmState.WorldNames[_worldIndex] : world ? "进入全境" : _hosting ? "创建房间" : "进入战场",true))
            {
                if(!uint.TryParse(_seedField,out Seed)) { _notice="请填写有效种子"; return; }
                if(world)
                {
                    if(sandbox)
                    {
                        if(!StartWorld()) return;
                    }
                    else _realm=RealmState.Create(Seed,RealmState.Sizes[_sizeIndex],_west,Era,_powers,_difficulty);
                    _notice="";
                    _page=Page.World;
                    PlayerSide=0;
                    AutoSave();
                }
                else if(_hosting) Connect(true);
                else StartMatch(Config(1<<(1-_side)),_side);
            }
        }

        private void DrawPause()
        {
            float x=W/2-245, y=H/2-204;
            if(_page==Page.Result)
            {
                string title=Host.State.Winner==PlayerSide ? "凯旋" : Host.State.Winner<0 ? "平局" : "战败";
                Txt(x,y+52,490,76,title,52);
                Txt(x,y+136,490,45,Host.State.ResultReason,22);
                Txt(x,y+197,490,42,$"用时   {Host.State.Tick/600:00}:{Host.State.Tick/10%60:00}      双方得分   {Host.State.Score[0]}  /  {Host.State.Score[1]}");
                if(Btn(x,y+288,490,54,"回到首页",true)) Leave();
                return;
            }
            Txt(x,y,490,54,IsNetworked ? "局域网对局仍在进行" : "战局已暂停",28);
            if(Btn(x,y+73,490,54,"返回战局",true)) { _page=_resume; _notice=""; }
            if(!IsNetworked && Btn(x,y+138,490,51,"保存与读取")) Slots();
            if(Btn(x,y+200,240,51,"操作与鸣谢")) { _previous=Page.Pause; _page=Page.Help; }
            if(Btn(x+250,y+200,240,51,"声音、画质与操作")) { _previous=Page.Pause; _page=Page.Sound; }
            if(Btn(x,y+282,490,54,IsNetworked ? "离开房间" : "保存并退出"))
            {
                if(IsNetworked || AutoSave()) Leave();
            }
        }

        private void DrawOptions()
        {
            float x=W/2-414, y=H/2-215;
            if(Btn(x,y,112,46,"返回")) { _page=_previous; _notice=""; }
            Txt(x+145,y,665,46,_page==Page.Sound ? "声音、画质与操作" : "战场手册   /   美术鸣谢",26);
            if(_page==Page.Sound)
            {
                float Slider(string name,float top,float value)
                {
                    Txt(x,top,220,50,name+"   "+Mathf.RoundToInt(value*100)+"%",19);
                    return GUI.HorizontalSlider(new Rect(x+232,top+19,510,34),value,0,1);
                }
                _sound.MasterVolume=Slider("主音量",y+48,_sound.MasterVolume);
                _sound.VoiceVolume=Slider("军令语音",y+100,_sound.VoiceVolume);
                _sound.MusicVolume=Slider("背景音乐",y+152,_sound.MusicVolume);
                DrawPreferences(x,y+208);
                return;
            }
            string[] guide={
                "点己方角色单选，双点选同兵种。点地移动，点敌人交战。军令可巡逻、护送、列阵。",
                "单指拖动框选，双指平移、缩放或旋转。设置可切回拖兵行军。",
                "点农民选建造，选建筑后点地或拖动，再确认。点主城或兵营选数量，点兵种排队。",
                "临水处建造船厂，点选艨艟下水。混编军令会按水陆拆分，受损舰船可回港维修。",
                "全境点粮、木、铁采集，再选址建城。从己方调兵，相邻可见据点可亲自指挥。",
                "单机快速遭遇切后台暂停，其他单机局按 1 倍速补算。主动暂停、保存退出停表。联机断线双方等待。",
                $"离开超过 {ImmediateRecoverySeconds} 秒时，补算前可暂缓推演或放弃剩余后台时间。已推演进度保留。",
                "War Horse · Plate Armour Knight · Samurai Warrior   /   vinish.dev   /   CC BY 4.0",
                "vinish.dev/free-3d-models/  horses · knights · samurai-and-ninja",
                "creativecommons.org/licenses/by/4.0/     已调整面数、材质、UV、头身比例、配色和骑乘姿态。",
                "其他角色与攻城美术    System G6 (Qoma) · mujtaba-io · Mint   /   CC0",
                "城防与器材    Kay Lousberg (KayKit)   /   CC0　　 字体    霞鹜文楷   /   OFL"
            };
            for(int i=0;i<guide.Length;i++) Txt(x,y+58+i*31,836,31,guide[i],i<7 ? 17 : 15);
        }
    }
}
