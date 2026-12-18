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
        private static readonly Color PanelColor=new Color32(255,247,221,250);
        private static readonly Color Gold=new Color32(163,92,30,255);
        private static readonly Color Ink=new Color32(36,29,32,255);
        private static readonly Color Paper=new Color32(86,55,36,255);
        private static readonly Color Teal=new Color32(146,216,176,255);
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
            bool held=GUIUtility.hotControl!=0 && r.Contains(Event.current.mousePosition);
            bool confirm=label=="确认建造";
            if (active) ChibiTheme.ActionFace(r,confirm,held);
            else ChibiTheme.Surface(r,false,held);
            var text=new Rect(r.x,r.y+(held?2:0),r.width,r.height-2);
            Label(text,label,Mathf.Min(17,Mathf.Max(12,Mathf.FloorToInt((w-10)/Mathf.Max(1,label.Length)))),
                active?ChibiTheme.Porcelain:ChibiTheme.Ink,TextAnchor.MiddleCenter);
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
            ChibiTheme.Surface(r);
            return GUI.TextField(r,value,max,_field);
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
                if(_page!=Page.Home) Box(0,0,Screen.width,Screen.height,new Color32(221,235,222,239));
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
                    case Page.WorldSetup: DrawCampaignSetup(); break;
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
                if (_page==Page.World && _notice!=_visibleWorldNotice)
                { _visibleWorldNotice=_notice; _worldNoticeUntil=Time.realtimeSinceStartupAsDouble+4; }
                if(!string.IsNullOrEmpty(_notice) && (_page!=Page.World || Time.realtimeSinceStartupAsDouble<_worldNoticeUntil))
                {
                    var note=new Rect(Mathf.Max(340,W/2-205),H-38,410,32);
                    if(_page==Page.Home) Plaque(note,Ink);
                    else note=new Rect(28,H-36,W-56,30);
                    if (_page==Page.World)
                    { note=new Rect(W/2-Mathf.Min(W-30,_notice.Length*14+26)/2,76,Mathf.Min(W-30,_notice.Length*14+26),32); ChibiTheme.Panel(note); }
                    Label(note,_notice,15,Gold,TextAnchor.MiddleCenter);
                }
            }
            finally { GUI.matrix=old; }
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
            float x=W*.785f-width/2, y=(H-368)/2;
            var title=new Rect(x-12,y-3,width+24,146);
            if(TitleArt!=null) GUI.DrawTexture(title,TitleArt,ScaleMode.ScaleToFit,true);
            else Label(title,"逐  鹿",76,Ink,TextAnchor.MiddleCenter);
            HomeCaption(new Rect(x,y+145,width,24),"VYING FOR SUPREMACY",16);
            if(Btn(x,y+189,width,68,"开疆立国",true)) OpenCampaignSetup();
            float half=(width-10)/2;
            if(Btn(x,y+270,half,50,"继续游戏")) ContinueCampaign();
            if(Btn(x+half+10,y+270,half,50,"我的存档")) Slots();
            if(Btn(22,H-70,half,48,"玩法说明"))
            { _previous=Page.Home; _page=Page.Help; _notice=""; }
            if(Btn(32+half,H-70,half,48,"游戏设置"))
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

        private void OpenCampaignSetup()
        {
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
            AutoSave();
        }

        private void DrawCampaignSetup()
        {
            float x=W/2-416, y=H/2-218;
            if(Btn(x,y,100,44,"返回")) { _page=Page.Home; _notice=""; return; }
            Txt(x+125,y,290,44,"开疆立国",26);
            if(Era==Era.Industry) DrawVehicleStyle(x+585,y,247);
            DrawCampaignMap(x,y+57);
            for(int i=0;i<Eras.Length;i++)
                if(Btn(x+i*199,y+240,193,46,Eras[i],(int)Era==i)) Era=(Era)i;
            for(int i=0;i<Levels.Length;i++)
                if(Btn(x+421+i*139,y+240,133,46,Levels[i],i==_difficulty)) _difficulty=i;
            Txt(x,y+305,70,46,"名称",17);
            _worldName=Field(x+57,y+305,228,_worldName,16);
            Label(new Rect(x+302,y+305,530,46),"主城  "+RealmState.CapitalTitle(_worldName.Trim())+"     旗号  "+_worldName.Trim(),
                16,Paper,TextAnchor.MiddleLeft,true);
            Txt(x,y+370,70,46,"种子",17);
            _seedField=Field(x+57,y+370,174,_seedField,10);
            if(Btn(x+239,y+370,152,46,"重抽出生点")) RerollWorld();
            if(Btn(x+421,y+366,411,54,"进入万里山河",true)) BeginCampaign();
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
            Txt(x+145,y,665,46,_page==Page.Sound ? "声音、画质与操作" : "玩法说明   /   美术鸣谢",26);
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
                "万里山河中有 72 家势力。选择时代和难度，输入名称，重抽出生点可更换开局位置。",
                "点农民，再点粮草、林场或铁矿，农民会前往采集。双击可选中附近同类。",
                "点建造，选择建筑后拖动预览，确认选址后自动施工。点主城或兵营可以招募。",
                "拖动地图移动视野，双指缩放。选中军队后点地行军，点敌方据点发起进攻。",
                "接管战斗后，点己方单位选择，点地移动，点敌军交战。可以随时切回大地图。",
                "切到后台后按实际离开时间推进。主动暂停或保存退出会停止计时。",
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
