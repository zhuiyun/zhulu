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

        // 辅助字号及以下使用开源黑体（思源黑体，SIL OFL 1.1）。楷体只留给标题和按钮主文案。
        private static Font _body;
        public static Font Body
        {
            get
            {
                if(_body==null) _body=Resources.Load<Font>("Fonts/NotoSansCJKsc-Regular");
                return _body!=null ? _body : Font;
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

        public void SelectCue() { MenuCue("select"); }
        void MenuCue(string key)
        {
            Soundscape.Fx(key,.72f,0,"ui");
            Pulse();
        }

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
            ChibiTheme.SetFace(_label,size,true);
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
            if(pressed) MenuCue(selected?"tab":active||warm?"confirm":"tap");
            return pressed;
        }

        private string Field(float x,float y,float width,string value,int max)
        {
            _field??=new GUIStyle(GUI.skin.textField) {font=GameSkin.Font,fontSize=20,alignment=TextAnchor.MiddleCenter,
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
            if(_realm?.Sandbox==true && (_page==Page.Pause || _page==Page.Sound || _page==Page.Help || _page==Page.Slots))
            {
                var screen=new Rect(0,0,Screen.width,Screen.height);
                if(_worldView?.DrawPausedFrame(screen)!=true && ValleyArt!=null)
                    GUI.DrawTexture(screen,ValleyArt,ScaleMode.ScaleAndCrop,false);
                Box(0,0,Screen.width,Screen.height,new Color32(247,214,153,39));
            }
            else if(_page!=Page.Battle)
            {
                if(ValleyArt==null) Box(0,0,Screen.width,Screen.height,Ink);
                else GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),ValleyArt,ScaleMode.ScaleAndCrop,false);
                if(_page==Page.WorldSetup) DrawCampaignMap(new Rect(0,0,Screen.width,Screen.height));
                else if(_page==Page.Watch) Box(0,0,Screen.width,Screen.height,new Color32(247,214,153,100));
                else if(_page!=Page.Home) Box(0,0,Screen.width,Screen.height,new Color32(252,228,184,48));
            }
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax,0),Quaternion.identity,new Vector3(scale,scale,1));
            try
            {
                if(DrawRecovery()) return;
                switch(_page)
                {
                    case Page.Home: KingdomHome(); break;
                    case Page.Watch: case Page.WatchLobby: DrawWatchMenu(); break;
                    case Page.Network: case Page.Lobby: DrawNetwork(); break;
                    case Page.Setup: DrawRoomSetup(); break;
                    case Page.WorldSetup: KingdomSetup(); break;
                    case Page.World:
                        if(waiting)
                        {
                            _worldView?.DrawPausedFrame(new Rect(-safe.x/scale,-(Screen.height-safe.yMax)/scale,Screen.width/scale,Screen.height/scale));
                            goto case Page.Battle;
                        }
                        DrawRealm(); break;
                    case Page.Slots: EmpireShelf(); break;
                    case Page.Pause:
                        if(_realm?.Sandbox==true&&_resume==Page.World) KingdomPause();
                        else DrawPause();
                        break;
                    case Page.Result: DrawPause(); break;
                    case Page.Sound: EmpireSettings(); break;
                    case Page.Help: KingdomHelp(); break;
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

            // Preserve the start of a long storage error, even if its path must be clipped.
            bool longText=_notice.Length*15>width-24;
            HomeCaption(note,_notice,longText ? 13 : 15);
        }

        private void HomeCaption(Rect r,string text,int size)
        {
            _homeCaption??=new GUIStyle(GUI.skin.label) {
                font=GameSkin.Font,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false
            };
            ChibiTheme.SetFace(_homeCaption,size,true);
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
            if(click) MenuCue(selected?"tab":active||warm?"confirm":"tap");
            return click;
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

    }
}
