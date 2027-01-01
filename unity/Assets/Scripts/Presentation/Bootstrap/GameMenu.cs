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

    public sealed partial class RealmBootstrap
    {
        public Texture2D TitleArt, ValleyArt, Crest, MapArt, OrdersArt;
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
            ChibiTheme.Fill(r,color,radius);

        private static Rect Inset(Rect r, float d) => new Rect(r.x+d,r.y+d,r.width-2*d,r.height-2*d);

        private bool Btn(float x,float y,float w,float h,string label,bool active=false,bool disabled=false,bool warm=false,bool selected=false)
        {
            var r=new Rect(x,y,w,h);
            bool pressed=ChibiTheme.Tap(r,!disabled,out bool down);
            bool emphasized=active || warm || selected;
            float shift=ChibiTheme.Jewel(r,down,warm?2:emphasized?1:0,disabled,selected);
            var text=new Rect(x,y+shift,w,h-4);
            Label(text,label,Mathf.Min(_page==Page.Home ? (h>60 ? 26 : 20) : 17,Mathf.Max(12,Mathf.FloorToInt((w-10)/Mathf.Max(1,label.Length)))),
                ChibiTheme.Caption(emphasized,disabled),TextAnchor.MiddleCenter,bold:true);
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

        bool MenuBack()
        {
            if(_page==Page.Home){_exitPrompt=!_exitPrompt;return true;}
            if(_page==Page.WorldSetup){_page=Page.Home;_notice="";return true;}
            if(_page==Page.Setup){_page=Page.Network;_notice="";return true;}
            if(_page==Page.Network){Leave();return true;}
            if(_page==Page.Watch){_page=Page.WorldSetup;_notice="";return true;}
            if(_page==Page.Pause)
            {
                if(_retireConfirm){_retireConfirm=false;return true;}
                _page=_resume;
                // A menu opened while the battle was already paused must not start the clock.
                _notice="";
                return true;
            }
            if(_page==Page.Sound || _page==Page.Help || _page==Page.Slots)
            {
                if(_page==Page.Sound && _audioPage!=0)BackSoundPage();
                else if(_page==Page.Help && _guideTab==Lessons.Length)_guideTab=0;
                else if(_page==Page.Slots && _overwrite!=-1)_overwrite=-1;
                else ReturnPage();
                return true;
            }
            if(_page!=Page.World || _realm==null || _manualOutcome)return false;
            bool drawing=_grabbed || _rightDrag || _wheel || _mapTool!=MapTool.Pan;
            CancelAtlasInput();
            if(drawing)return true;
            if(_planning){LeavePlan();return true;}
            if(AtWorldOverview && !_realm.WatchWorld && !_worldBuildOpen && !_layerMenu &&
               !_economyDetail && _layerInfo.width<=0){ToggleWorldOverview();return true;}
            if(_layerMenu || _economyDetail || _radarOpen){_layerMenu=_economyDetail=_radarOpen=false;return true;}
            if(_groups){CloseGroupPicker();return true;}
            if(_formation || _inlineFormations){_formation=_inlineFormations=false;return true;}
            if(_worldBuildOpen){OpenWorldBuild();return true;}
            if(ManagementSheet && _queueOpen){CloseQueue();return true;}
            if(_needHouse && _panelId==_worldBuilding){_needHouse=false;return true;}
            if(_training && _panelId==_worldBuilding){_training=false;return true;}
            if(_detailStep!=DetailStep.Summary && _panelId==_worldBuilding)
            { _detailStep=DetailStep.Summary;return true; }
            if(_confirmDistrict>=0 || _levySite>=0){_confirmDistrict=_levySite=-1;return true;}
            if(_gatherPick || _attackMoveMode || _pendingSite>=0)
            { _gatherPick=_attackMoveMode=false;_pendingSite=-1;_notice="";return true; }
            if(_wallChain || _buildRotating){_wallChain=_buildRotating=false;return true;}
            if(_worldAction!=WorldAction.Normal){CloseWorldOrders();_notice="";return true;}
            if(_ordersOpen){CollapseWorldOrders();return true;}
            if(_realm.WatchWorld && _watchClean){_watchClean=false;return true;}
            if(_layerInfo.width>0 && _worldView!=null && _worldView.Highlight>=0)
            { _worldView.Highlight=-1;return true; }
            if(_placingCapital || _worldSiteSelected || _worldBuilding>=0 ||
                _worldPawn>=0 || _rallyFacilities!=null){EmpireClose();return true;}
            if(AtWorldOverview){ToggleWorldOverview();return true;}
            ShowMenu();
            return true;
        }

        private void OnGUI()
        {
            if(_store==null) return;
            ValidateOrderPress(Event.current);
            bool waiting=WatchDisconnected || IsNetworked && _started && !_link.Online;
            Rect safe=ScreenLayout.Current;
            if (_menuRevision != ScreenLayout.Revision)
            {
                // A held button or map drag must never be released against a new layout.
                if (_menuRevision >= 0)
                {
                    GUIUtility.hotControl = 0;
#if UNITY_STANDALONE_OSX
                    _desktopHeld.Clear();
#endif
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
            else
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
#if UNITY_STANDALONE_OSX
                if(DesktopInput(Event.current,waiting))return;
#elif UNITY_ANDROID
                var e=Event.current;
                if(e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape && !waiting &&
                   GUIUtility.hotControl==0 && MenuBack())
                { e.Use();return; }
#endif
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
                        ChibiTheme.Panel(new Rect(W/2-295,H/2-49,590,98));
                        Txt(W/2-272,H/2-29,400,58,RemoteViewer ? _watchLink.Status : "连接中断，战局暂停，等待重连");
                        if(Btn(W/2+145,H/2-24,126,48,RemoteViewer ? "退出观战" : "退出房间",warm:true)) Leave();
                        break;
                        }
                        DrawRealm(); break;
                    case Page.Slots: EmpireShelf(); break;
                    case Page.Pause: KingdomPause(); break;
                    case Page.Sound: EmpireSettings(); break;
                    case Page.Help: KingdomHelp(); break;
                }
                if (_page==Page.World && _notice!=_visibleWorldNotice)
                { _visibleWorldNotice=_notice; _worldNoticeUntil=Time.realtimeSinceStartupAsDouble+4; }
                if(_page==Page.World && Time.realtimeSinceStartupAsDouble>=_worldNoticeUntil)
                    _visibleWorldNotice=_notice="";
                if(!string.IsNullOrEmpty(_notice))DrawNotice();
            }
            finally { GUI.matrix=old; }
        }

        private void DrawNotice()
        {
            // Reserve the home buttons and map tool columns.
            float left=_page==Page.Home ? 350 : 20;
            float width=Mathf.Min(W-left-20,Mathf.Max(180,_notice.Length*16+34));
            float x=Mathf.Max(left,(W-width)/2);
            float y=_page==Page.World ? 76 : H-38;
            if(_page==Page.World)
            {
                float margin=Mathf.Min(W*.25f,212);
                width=Mathf.Min(width,W-2*margin);
                x=(W-width)/2;
                if(_groups || _formation || ManagementSheet)y=H-40;
            }
            if(_page==Page.World && _economyDetail)y=Mathf.Min(H-38,TreasuryCard.yMax+8);
            else if(_page==Page.World && _layerMenu)y=_layerBar.yMax+6;
            var note=new Rect(x,y,width,32);

            bool longText=_notice.Length*15>width-24;
            if(_page==Page.World)
            {
                ChibiTheme.Fill(note,new Color32(65,38,20,220),13);
                ResourceText(Inset(note,5),_notice,longText?14:15,ChibiTheme.Porcelain);
            }
            else HomeCaption(note,_notice,longText ? 13 : 15);
        }

        private void HomeCaption(Rect r,string text,int size)
        {
            _homeCaption??=new GUIStyle(GUI.skin.label) {
                font=GameSkin.Font,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false
            };
            ChibiTheme.SetFace(_homeCaption,size,true);
            _homeCaption.normal.textColor=new Color32(42,22,12,215);
            GUI.Label(new Rect(r.x+1f,r.y+1.25f,r.width,r.height),text,_homeCaption);
            _homeCaption.normal.textColor=ChibiTheme.Porcelain;
            GUI.Label(r,text,_homeCaption);
        }

        private bool JewelButton(float x,float y,float w,float h,string label,bool active=false,
            bool disabled=false,bool warm=false,bool selected=false,int icon=-1)
        {
            var r=new Rect(x,y,w,h);
            bool click=ChibiTheme.Tap(r,!disabled,out bool down);
            float shift=ChibiTheme.Jewel(r,down,warm ? 2 : active || selected ? 1 : 0,disabled,selected);
            float inset=icon<0 ? 0 : h*.72f;
            if(icon>=0) ChibiTheme.Icon(new Rect(x+7,y+h*.14f+shift,inset,inset),icon);
            int size=Mathf.Min(h>=60 ? 27 : 19,Mathf.Max(12,Mathf.FloorToInt((w-inset-18)/Mathf.Max(1,label.Length))));
            Label(new Rect(x+inset,y+shift-1,w-inset,h),label,size,
                ChibiTheme.Caption(active||warm||selected,disabled),TextAnchor.MiddleCenter,literal:true,bold:true);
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
            if(!_realm.AllAI) AutoSave();
        }

    }
}
