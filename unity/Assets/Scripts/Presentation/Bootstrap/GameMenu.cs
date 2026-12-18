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
        public Texture2D TitleArt, ValleyArt, Crest, MapArt, OrdersArt;
        private static readonly string[] Eras={"三国 · 冷兵器","三国 · 机关火器"};
        private static readonly string[] Levels={"初试","标准","强敌"};
        private static readonly Color Ink=ChibiTheme.Ink;
        private static readonly Color Paper=ChibiTheme.Ink;
        private static readonly Color Gold=ChibiTheme.Gold;
        private GUIStyle _label,_field,_homeCaption;
        private int _difficulty=1;
        private string _seedField;
        private float W,H;
        private int _menuRevision = -1;
        private string _visibleWorldNotice;
        private double _worldNoticeUntil;

        public void SelectCue() { _sound?.Cue("select"); Pulse(); }

        private static void Box(float x,float y,float w,float h,Color color)
        {
            Color old=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=old;
        }

        private void Label(Rect rect,string label,int size,Color color,TextAnchor align,bool literal=false,bool bold=false)
        {
            _label??=new GUIStyle(GUI.skin.label){font=GameSkin.Font,richText=false,wordWrap=false,clipping=TextClipping.Clip};
            _label.fontSize=size;
            _label.normal.textColor=color;
            _label.alignment=align;
            _label.fontStyle=bold ? FontStyle.Bold : FontStyle.Normal;
            GUI.Label(rect,literal ? label : MenuText(label),_label);
        }

        private void Txt(float x,float y,float w,float h,string label,int size=16) =>
            Label(new Rect(x,y,w,h),label,size,Paper,TextAnchor.MiddleLeft);

        private static void Plaque(Rect r,Color color,float radius=8) =>
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,radius);

        private static Rect Inset(Rect r, float d) => new Rect(r.x+d,r.y+d,r.width-2*d,r.height-2*d);

        private bool Btn(float x,float y,float w,float h,string label,bool active=false,bool disabled=false,bool warm=false,bool selected=false)
        {
            var r=new Rect(x,y,w,h);
            bool pressed=ChibiTheme.Tap(r,!disabled,out bool down);
            bool emphasized=active || warm || selected;
            float shift=ChibiTheme.Jewel(r,down,emphasized?1:0,disabled,selected);
            var text=new Rect(x,y+shift,w,h-4);
            Label(text,label,Mathf.Min(_page==Page.Home ? (h>60 ? 26 : 20) : 17,Mathf.Max(12,Mathf.FloorToInt((w-10)/Mathf.Max(1,label.Length)))),
                !disabled ? ChibiTheme.Porcelain : ChibiTheme.Ink,TextAnchor.MiddleCenter,bold:true);
            if(pressed) SelectCue();
            return pressed;
        }

        private string Field(float x,float y,float width,string value,int max)
        {
            _field??=new GUIStyle(GUI.skin.textField) {font=GameSkin.Font,fontSize=19,alignment=TextAnchor.MiddleCenter,
                padding=new RectOffset(12,12,7,7),border=new RectOffset(),richText=false};
            _field.normal.background=_field.focused.background=_field.hover.background=_field.active.background=null;
            _field.normal.textColor=_field.focused.textColor=_field.hover.textColor=_field.active.textColor=ChibiTheme.Ink;
            var r=new Rect(x,y,width,46);
            ChibiTheme.Info(r);
            ChibiTheme.Fill(new Rect(x+11,y+41,width-22,2),ChibiTheme.Edge,1);
            return GUI.TextField(r,value,max,_field);
        }

        private void OnGUI()
        {
            if(_store==null || _collapseRemaining>0) return;
            bool waiting=WatchDisconnected || IsNetworked && _started && !_link.Online;
            if(_page==Page.Battle && !waiting && _debt<=0) return;
            Rect safe=ScreenLayout.Current;
            if (_menuRevision != ScreenLayout.Revision)
            {
                // A held button or map drag must never be released against a new layout.
                if (_menuRevision >= 0)
                {
                    GUIUtility.hotControl = 0;
                    CancelAtlasInput();
                }
                _menuRevision = ScreenLayout.Revision;
            }
            float scale=ScreenLayout.MenuScale(safe);
            if(scale<=0) return;
            W=safe.width/scale;
            H=safe.height/scale;
            Matrix4x4 old=GUI.matrix;
            if(_page==Page.Pause && _realm?.AllAI==true)
            {
                var screen=new Rect(0,0,Screen.width,Screen.height);
                if(_worldView?.DrawPausedFrame(screen)!=true && ValleyArt!=null)
                    GUI.DrawTexture(screen,ValleyArt,ScaleMode.ScaleAndCrop,false);
                Box(0,0,Screen.width,Screen.height,new Color32(247,214,153,118));
            }
            else if(_page!=Page.Battle)
            {
                if(ValleyArt==null) Box(0,0,Screen.width,Screen.height,Ink);
                else GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),ValleyArt,ScaleMode.ScaleAndCrop,false);
                if(_page==Page.WorldSetup) DrawCampaignMap(new Rect(0,0,Screen.width,Screen.height));
                else if(_page==Page.Watch) Box(0,0,Screen.width,Screen.height,new Color32(13,35,44,151));
                else if(_page!=Page.Home) Box(0,0,Screen.width,Screen.height,new Color32(252,228,184,241));
            }
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax,0),Quaternion.identity,new Vector3(scale,scale,1));
            try
            {
                if(DrawRecovery()) return;
                switch(_page)
                {
                    case Page.Home: DrawHome(); break;
                    case Page.Watch: case Page.WatchLobby: DrawWatchMenu(); break;
                    case Page.Network: case Page.Lobby: DrawNetwork(); break;
                    case Page.Setup: DrawRoomSetup(); break;
                    case Page.WorldSetup: DrawCampaignSetup(); break;
                    case Page.World: DrawRealm(); break;
                    case Page.Slots: DrawSlots(); break;
                    case Page.Pause: case Page.Result: DrawPause(); break;
                    case Page.Sound: case Page.Help: DrawOptions(); break;
                    case Page.Battle:
                        ChibiTheme.Panel(new Rect(W/2-295,H/2-49,590,98));
                        Txt(W/2-272,H/2-29,400,58,RemoteViewer ? _watchLink.Status : "连接中断，战局暂停，等待重连");
                        if(Btn(W/2+145,H/2-24,126,48,RemoteViewer ? "退出观战" : "退出房间",warm:true)) Leave();
                        break;
                }
                if (_page==Page.World && _notice!=_visibleWorldNotice)
                { _visibleWorldNotice=_notice; _worldNoticeUntil=Time.realtimeSinceStartupAsDouble+4; }
                if(!string.IsNullOrEmpty(_notice) && (_page!=Page.World || Time.realtimeSinceStartupAsDouble<_worldNoticeUntil))
                    DrawNotice();
            }
            finally { GUI.matrix=old; }
        }

        private void DrawNotice()
        {
            // Keep the bottom-left home buttons and the build panel title unobstructed.
            float left=_page==Page.Home ? 350 : 20;
            float width=Mathf.Min(W-left-20,Mathf.Max(180,_notice.Length*16+34));
            float x=Mathf.Max(left,(W-width)/2);
            float y=_page==Page.World && !_worldBuildOpen ? 76 : H-38;
            var note=new Rect(x,y,width,32);
            ChibiTheme.Fill(note,Ink,12);
            // Preserve the start of a long storage error, even if its path must be clipped.
            bool longText=_notice.Length*15>width-24;
            Label(new Rect(x+10,y,width-20,32),_notice,longText ? 13 : 15,ChibiTheme.Porcelain,
                longText ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
        }

        private void HomeCaption(Rect r,string text,int size)
        {
            _homeCaption??=new GUIStyle(GUI.skin.label) {
                font=GameSkin.Font,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false
            };
            _homeCaption.fontSize=size;
            _homeCaption.normal.textColor=Ink;
            for(int dx=-1;dx<=1;dx++)
                for(int dy=-1;dy<=1;dy++)
                    if(dx!=0 || dy!=0)
                        GUI.Label(new Rect(r.x+dx,r.y+dy+.25f,r.width,r.height),text,_homeCaption);
            _homeCaption.normal.textColor=ChibiTheme.Porcelain;
            GUI.Label(r,text,_homeCaption);
        }

        private bool JewelButton(float x,float y,float w,float h,string label,bool active=false,
            bool disabled=false,bool warm=false,bool selected=false,int icon=-1)
        {
            var r=new Rect(x,y,w,h);
            bool click=ChibiTheme.Tap(r,!disabled,out bool down);
            float shift=ChibiTheme.Jewel(r,down,active || warm || selected ? 1 : 0,disabled,selected);
            float inset=icon<0 ? 0 : h*.72f;
            if(icon>=0) ChibiTheme.Icon(new Rect(x+7,y+h*.14f+shift,inset,inset),icon);
            int size=Mathf.Min(h>=60 ? 27 : 19,Mathf.Max(12,Mathf.FloorToInt((w-inset-18)/Mathf.Max(1,label.Length))));
            HomeCaption(new Rect(x+inset,y+shift-1,w-inset,h),label,size);
            if(click) SelectCue();
            return click;
        }

        private void DrawHome()
        {
            const float width=314;
            float x=W*.785f-width/2, y=(H-368)/2;
            var title=new Rect(x-12,y-3,width+24,146);
            if(TitleArt!=null) GUI.DrawTexture(title,TitleArt,ScaleMode.ScaleToFit,true);
            else Label(title,"逐  鹿",76,Ink,TextAnchor.MiddleCenter);
            HomeCaption(new Rect(x,y+145,width,24),"VYING FOR SUPREMACY",16);
            if(JewelButton(x,y+189,width,68,"开疆立国",true)) OpenCampaignSetup();
            float half=(width-10)/2;
            if(JewelButton(x,y+270,half,50,"继续游戏",icon:8)) ContinueCampaign();
            if(JewelButton(x+half+10,y+270,half,50,"我的存档")) Slots();
            if(JewelButton(x,y+330,half,50,"局域网对战"))
            { _page=Page.Network; _pin=""; _notice=""; }
            if(JewelButton(x+half+10,y+330,half,50,"观战",true,icon:15)) EnterWatchMenu();
            if(JewelButton(22,H-70,half,48,"玩法说明"))
            { _previous=Page.Home; _page=Page.Help; _notice=""; }
            if(JewelButton(32+half,H-70,half,48,"游戏设置",icon:9))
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

        private bool _watchOpening;
        private void OpenCampaignSetup(bool watch=false)
        {
            _watchOpening=watch;
            _worldName=PlayerPrefs.GetString("zhulu.world.name","云");
            RerollWorld();
            _page=Page.WorldSetup;
        }

        private void BeginCampaign()
        {
            if(!uint.TryParse(_seedField,out Seed)) { _notice="请填写有效种子"; return; }
            if(!StartWorld()) return;
            _notice="";
            _page=Page.World;
            PlayerSide=0;
            if(!_realm.AllAI) AutoSave();
        }

        private void DrawCampaignSetup()
        {
            const int map=RealmState.CampaignWorld;
            float pad=Mathf.Clamp(W*.024f,18,52), w=Mathf.Clamp(W*.39f,390,560);
            float x=W-w-pad, left=x-2*pad, y=H*.5f-204;
            ChibiTheme.Fill(new Rect(x-14,12,w+28,H-24),new Color32(253,223,165,238),24);
            if(JewelButton(pad,20,110,46,"返回")) { _page=Page.Home; _notice=""; return; }
            if(_watchOpening && JewelButton(pad+122,20,165,46,"局域网观战",icon:15))
            { _page=Page.Watch; _notice=""; return; }
            HomeCaption(new Rect(pad,H*.4f-40,left,78),RealmState.WorldNames[map],52);
            HomeCaption(new Rect(pad,H*.4f+43,left,36),
                $"{RealmState.CampaignWidth} × {RealmState.CampaignHeight}   ·   {RealmState.Starts[map]} 家势力开局   ·   上限 {RealmState.Limits[map]} 家",18);
            HomeCaption(new Rect(pad,H-78,left,37),_watchOpening ? "全势力自主发展   ·   自由拖图查看战局" : "初始物资    粮食 1200    铜钱 860",17);
            HomeCaption(new Rect(x,y,w,44),_watchOpening ? "全境观战" : "开疆立国",30);
            float half=(w-8)/2, third=(w-16)/3;
            for(int i=0;i<Eras.Length;i++)
                if(JewelButton(x+i*(half+8),y+59,half,46,Eras[i],selected:(int)Era==i)) Era=(Era)i;
            for(int i=0;i<Levels.Length;i++)
                if(JewelButton(x+i*(third+8),y+114,third,44,Levels[i],selected:i==_difficulty)) _difficulty=i;
            if(Era==Era.Industry) DrawVehicleStyle(x,y+165,w);
            else HomeCaption(new Rect(x,y+165,w,44),_watchOpening ? "AI 自主建城、采集、扩张与交战" : "选择出生点，建造你的主城",16);
            if(!_watchOpening)
            {
                HomeCaption(new Rect(x,y+218,64,46),"名称",17);
                _worldName=Field(x+70,y+218,w-70,_worldName,16);
            }
            else HomeCaption(new Rect(x,y+218,w,46),"本局不会覆盖你的存档",16);
            HomeCaption(new Rect(x,y+277,64,46),"种子",17);
            _seedField=Field(x+70,y+277,w-208,_seedField,10);
            if(JewelButton(x+w-132,y+277,132,46,_watchOpening ? "重抽布局" : "重抽出生点")) RerollWorld();
            if(JewelButton(x,y+346,w,62,_watchOpening ? "进入全境观战" : "进入万里山河",true,icon:15)) BeginCampaign();
        }

        private void DrawPause()
        {
            if(_realm?.AllAI==true)
            {
                float width=Mathf.Min(W*.54f,H*1.12f);
                var card=new Rect((W-width)/2,H/2-86,width,172);
                ChibiTheme.ResourcePlate(card);
                HomeCaption(new Rect(card.x,card.y+16,width,56),"万里山河 · 观战",26);
                float half=(width-64)/2;
                if(JewelButton(card.x+24,card.y+88,half,58,"退出观战")) { Leave(); return; }
                if(JewelButton(card.xMax-24-half,card.y+88,half,58,"继续观战",true,icon:14)) _page=Page.World;
                return;
            }
            if (IsSpectating) { DrawWatchPause(); return; }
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
            Txt(x,y,490,54,_commandDrill ? "桥头演练 · 不写入存档" : IsNetworked ? "局域网对局仍在进行" : "战局已暂停",28);
            if(JewelButton(x,y+73,490,54,"返回战局",true)) { _page=_resume; _notice=""; }
            bool canWatch=_resume==Page.World && _realm?.Sandbox==true && Host==null;
            if (_commandDrill) { if (JewelButton(x,y+138,490,51,"重开演练")) { BeginCommandDrill(); return; } }
            else if(!IsNetworked && JewelButton(x,y+138,canWatch ? 240 : 490,51,"保存与读取")) Slots();
            if(canWatch && JewelButton(x+250,y+138,240,51,"旁观当前世界",true))
            {
                ClearWorldSelection(); CancelAtlasInput();
                _realm.WatchWorld=true;
                _page=Page.World;
                _watchClean=false; _marchIndex=0; _watchSideIndex=_realm.Player;
            }
            if(Broadcasting) DrawAudienceAccess(x,y+138,490);
            else if(IsNetworked) Txt(x,y+138,490,51,"房间观战  ·  "+WatchRuleName(_watchRule));
            if(JewelButton(x,y+200,240,51,"操作与鸣谢")) { _previous=Page.Pause; _page=Page.Help; _notice=""; }
            if(JewelButton(x+250,y+200,240,51,"声音、画质与操作")) { _previous=Page.Pause; _page=Page.Sound; _notice=""; }
            if(JewelButton(x,y+282,490,54,_commandDrill ? "结束演练" : IsNetworked ? "离开房间" : "保存并退出",warm:IsNetworked))
            {
                if(_commandDrill || IsNetworked || AutoSave()) Leave();
            }
        }

        private bool DrillEntry(float x,float y)
        {
            if (_page!=Page.Help || _previous!=Page.Home || Host!=null || InRealm || IsSpectating || IsNetworked)
                return false;
            if (!Btn(x+604,y,222,46,"桥头演练 · 单机不存档",true)) return false;
            BeginCommandDrill();
            return true;
        }

        private void DrawOptions()
        {
            float x=W/2-414, y=H/2-215;
            if(Btn(x,y,112,46,"返回")) { _page=_previous; _notice=""; return; }
            Txt(x+145,y,450,46,_page==Page.Sound ? "声音、画质与操作" : "玩法说明   /   美术鸣谢",26);
            if(_page==Page.Sound)
            {
                float Slider(string name,float top,float value)
                {
                    Txt(x,top,220,50,name+"   "+Mathf.RoundToInt(value*100)+"%",19);
                    return ChibiTheme.Slider(new Rect(x+232,top+3,590,44),value);
                }
                _sound.MasterVolume=Slider("主音量",y+48,_sound.MasterVolume);
                _sound.VoiceVolume=Slider("军令语音",y+100,_sound.VoiceVolume);
                _sound.MusicVolume=Slider("背景音乐",y+152,_sound.MusicVolume);
                DrawPreferences(x,y+208);
                return;
            }
            // Campaign help only. LAN training keeps its own internal test entry.
            string[] guide={
                "万里山河中有 72 家势力。选择时代和难度，输入名称，重抽出生点可更换开局位置。",
                "点农民，再点粮食或铜钱，农民会前往采集。双击可选中附近同类。",
                "点建造，选择建筑后拖动预览，确认选址后自动施工。主城招农民，军营练兵，工坊造器械，医馆招军医。",
                "拖动地图移动视野，双指缩放。选中军队后点地行军，点敌方据点发起进攻。",
                "点队卡选兵，双点定位。点「合选」并队。按住警报只看，拖队卡到警报再选支援人数。",
                "切到后台后按实际离开时间推进。主动暂停或保存退出会停止计时。",
                $"离开超过 {ImmediateRecoverySeconds} 秒时，补算前可暂缓推演或放弃剩余后台时间。已推演进度保留。",
                "War Horse · Plate Armour Knight · Samurai Warrior   /   vinish.dev   /   CC BY 4.0",
                "vinish.dev/free-3d-models/  horses · knights · samurai-and-ninja",
                "creativecommons.org/licenses/by/4.0/     已调整面数、材质、UV、头身比例、配色和骑乘姿态。",
                "其他角色与攻城美术    System G6 (Qoma) · mujtaba-io · Mint   /   CC0",
                "城防与器材    Kay Lousberg (KayKit)   /   CC0　　 字体    霞鹜文楷   /   OFL"
            };
            if (_commandDrill)
            {
                guide[0]="开场已暂停，点右上角「继续」开战。点队卡选兵，双点定位，点「合选」临时合队。";
                guide[1]="1 队守桥。拖「伤兵」到后方，剩下的盾卫照常迎敌。拖回原按钮可放弃。";
                guide[2]="2 队掩护。拖「定点射击」到敌军。骑兵贴近时点「射后退」，再选退路。";
                guide[3]="3 队支援。按住警报速看，拖 3 队到警报，选择派半队或全部。";
                guide[4]="再选 1 队，先从 3 队补位，剩余缺额点「补兵」。新兵出营后再点「接应」。";
                guide[5]="用「军令 → 指挥」查看完整操作。合选 1、2 队后可画线布阵、整阵平移或协同进攻。";
                guide[6]="演练使用独立战局，退到后台不计时。可在菜单重开，退出不会改变主线存档。";
            }
            for(int i=0;i<guide.Length;i++) Txt(x,y+58+i*31,836,31,guide[i],i<7 ? 17 : 15);
        }
    }
}
