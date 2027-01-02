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
            _label.font=size<=16?GameSkin.Body:GameSkin.Font;
            ChibiTheme.SetFace(_label,size,true);
            _label.normal.textColor=color;
            _label.alignment=align;
            _label.fontStyle=bold && size>16 ? FontStyle.Bold : FontStyle.Normal;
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
            var text=new Rect(x,y+shift,w,h-shift);
            Label(text,label,Mathf.Min(_page==Page.Home ? (h>60 ? 26 : 20) : 17,Mathf.Max(12,Mathf.FloorToInt((w-10)/Mathf.Max(1,label.Length)))),
                ChibiTheme.ButtonText(active,disabled,warm,selected),TextAnchor.MiddleCenter,bold:true);
            if(pressed) MenuCue(selected?"tab":active||warm?"confirm":"tap");
            return pressed;
        }

        enum MenuField { Faction, Seed, Host, RoomCode, WatchCode }

        ref string FormValue(MenuField field)
        {
            switch(field)
            {
                case MenuField.Faction:return ref _worldName;
                case MenuField.Seed:return ref _seedField;
                case MenuField.Host:return ref _ip;
                case MenuField.RoomCode:return ref _pin;
                case MenuField.WatchCode:return ref _watchPin;
                default:throw new ArgumentOutOfRangeException(nameof(field));
            }
        }

        static int EntryLimit(MenuField field)=>field switch
        {
            MenuField.Faction=>16, MenuField.Seed=>10, MenuField.Host=>15, _=>6
        };

        void Field(float x,float y,float width,MenuField field)
        {
            var r=new Rect(x,y,width,46);
            ref string value=ref FormValue(field);
            ChibiTheme.Info(r);
            ChibiTheme.Fill(new Rect(x+11,y+41,width-22,2),ChibiTheme.Edge,1);
#if UNITY_ANDROID && !UNITY_EDITOR
            // A TextField can keep IMGUI's pointer after the Android IME is
            // dismissed. Release our tap before opening the platform editor.
            bool open=ChibiTheme.Tap(r,true,out bool held);
            if(held)ChibiTheme.Fill(Inset(r,3),ChibiTheme.Mint,8);
            ResourceText(new Rect(x+8,y,width-16,44),value??"",19,Ink);
            if(open)BeginPhoneEdit(field);
#else
            _field??=new GUIStyle(GUI.skin.textField) {font=GameSkin.Font,fontSize=20,alignment=TextAnchor.MiddleCenter,
                padding=new RectOffset(12,12,7,7),border=new RectOffset(),richText=false};
            _field.normal.background=_field.focused.background=_field.hover.background=_field.active.background=null;
            _field.normal.textColor=_field.focused.textColor=_field.hover.textColor=_field.active.textColor=ChibiTheme.Ink;
            value=GUI.TextField(r,value,EntryLimit(field),_field);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Only the value box is a native EditText. The buttons remain part
        // of this menu, including its normal pointer capture and safe area.
        sealed class NativeField : IDisposable
        {
            readonly AndroidJavaObject _editor;
            NativeField(AndroidJavaObject editor)=>_editor=editor;
            public int State=>_editor.Get<int>("state");
            public string Text=>_editor.Get<string>("value");
            public void Clear()=>_editor.Call("clear");
            public void Dispose()
            {
                try { _editor.Call("close"); }
                finally { _editor.Dispose(); }
            }

            public static NativeField Open(string text,MenuField field,Rect box)
            {
                try
                {
                    using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
                    if(activity==null)return null;
                    int mode=field==MenuField.Faction?0:field==MenuField.Host?2:1;
                    var safe=ScreenLayout.Current;
                    float scale=ScreenLayout.MenuScale(safe);
                    return new NativeField(new AndroidJavaObject("com.zhuiyun.zhulu.ui.MenuEditor",
                        activity,text,EntryLabel(field),mode,EntryLimit(field),
                        (safe.x+(box.x+7)*scale)/Screen.width,
                        (Screen.height-safe.yMax+(box.y+3)*scale)/Screen.height,
                        (box.width-14)*scale/Screen.width,(box.height-6)*scale/Screen.height));
                }
                catch(AndroidJavaException)
                {
                    // A player missing the platform plug-in can still use the Unity editor.
                    return null;
                }
            }
        }

        NativeField _nativeField;
        TouchScreenKeyboard _phoneKeyboard;
        MenuField _editingField;
        Page _editingPage;
        bool _priorHideInput;

        static string EntryLabel(MenuField field)=>field switch
        {
            MenuField.Faction=>"势力名", MenuField.Seed=>"地图种子", MenuField.Host=>"房主地址",
            MenuField.RoomCode=>"房间码", _=>"观战码"
        };

        static TouchScreenKeyboardType EntryKeyboard(MenuField field)=>field switch
        {
            MenuField.Faction=>TouchScreenKeyboardType.Default,
            MenuField.Host=>TouchScreenKeyboardType.NumbersAndPunctuation,
            _=>TouchScreenKeyboardType.NumberPad
        };

        Rect PhoneEntryBox()=>new Rect((W-744)*.5f+113,23,332,50);

        void BeginPhoneEdit(MenuField field)
        {
            if(_phoneKeyboard!=null || _nativeField!=null)return;
            GUIUtility.hotControl=GUIUtility.keyboardControl=0;
            _editingField=field;
            _editingPage=_page;
            _nativeField=NativeField.Open(FormValue(field)??"",field,PhoneEntryBox());
            if(_nativeField==null)BeginUnityEditor(field);
        }

        void BeginUnityEditor(MenuField field)
        {
            _priorHideInput=TouchScreenKeyboard.hideInput;
            TouchScreenKeyboard.hideInput=true;
            try
            {
                _phoneKeyboard=TouchScreenKeyboard.Open(FormValue(field)??"",EntryKeyboard(field),
                    false,false,false,false,EntryLabel(field),EntryLimit(field));
            }
            catch(UnityException ex){Debug.LogWarning("Android keyboard unavailable: "+ex.Message);}
            finally
            {
                if(_phoneKeyboard==null)
                {
                    TouchScreenKeyboard.hideInput=_priorHideInput;
                    _notice="无法打开键盘，请重新点按输入框";
                }
            }
        }

        void EndPhoneEdit(bool accept)
        {
            var keyboard=_phoneKeyboard;
            var native=_nativeField;
            if(keyboard==null && native==null)return;
            _phoneKeyboard=null;
            _nativeField=null;
            GUIUtility.hotControl=GUIUtility.keyboardControl=0;
            if(accept && _editingPage==_page)
            {
                var text=native?.Text??keyboard?.text??"";
                int count=Math.Min(text.Length,EntryLimit(_editingField));
                if(count>0 && char.IsHighSurrogate(text[count-1]))count--;
                FormValue(_editingField)=text.Substring(0,count);
                _notice="";
            }
            native?.Dispose();
            if(keyboard!=null)
            {
                keyboard.active=false;
                TouchScreenKeyboard.hideInput=_priorHideInput;
            }
        }

        void PhoneValue(Rect box,string text,TouchScreenKeyboard keyboard)
        {
            var rect=Inset(box,6);
            ResourceText(rect,text,19,Ink,true);
            if(_resourceStyle==null)return;
            _resourceContent.text=text;
            if(ChibiTheme.Tap(box,keyboard.canSetSelection,out _))
            {
                int pos=_resourceStyle.GetCursorStringIndex(rect,_resourceContent,Event.current.mousePosition);
                keyboard.selection=new RangeInt(Mathf.Clamp(pos,0,text.Length),0);
            }
            if(Event.current.type!=EventType.Repaint)return;
            var range=keyboard.canGetSelection?keyboard.selection:new RangeInt(text.Length,0);
            float X(int i)=>Mathf.Clamp(_resourceStyle.GetCursorPixelPosition(
                rect,_resourceContent,Mathf.Clamp(i,0,text.Length)).x,rect.x,rect.xMax-2);
            float a=X(range.start),b=X(range.end);
            if(b>a)ChibiTheme.Fill(new Rect(a,rect.y+4,b-a,rect.height-8),new Color32(26,103,87,45),1);
            else if(Time.unscaledTime%1f<.63f)
                ChibiTheme.Fill(new Rect(a,rect.center.y-11,2,22),ChibiTheme.Pine,1);
        }

        // Landscape keyboards can cover most of a phone. Keep a single live
        // value above them and never let their dismissing tap reach the menu.
        bool DrawPhoneEdit()
        {
            var keyboard=_phoneKeyboard;
            var native=_nativeField;
            if(keyboard==null && native==null)return false;
            var e=Event.current;
            bool back=e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape;
            if(back)e.Use();
            int state=native?.State??0;
            var status=keyboard?.status??TouchScreenKeyboard.Status.Visible;
            if(back || state!=0 || status!=TouchScreenKeyboard.Status.Visible || _editingPage!=_page)
            {
                EndPhoneEdit(!back && (state==1 || status==TouchScreenKeyboard.Status.Done));
                if(state==3 && !back && _editingPage==_page)BeginUnityEditor(_editingField);
                return true;
            }
            const float width=744;
            float x=(W-width)*.5f;
            ChibiTheme.Panel(new Rect(x,10,width,76));
            ResourceText(new Rect(x+7,22,103,50),EntryLabel(_editingField),17,ChibiTheme.Pine);
            var box=PhoneEntryBox();
            ChibiTheme.Fill(box,ChibiTheme.Porcelain,9);
            ChibiTheme.Fill(new Rect(box.x+8,box.yMax-3,box.width-16,2),ChibiTheme.Pine,1);
            var text=native?.Text??keyboard?.text??"";
            if(keyboard!=null)PhoneValue(box,text,keyboard);
            if(JewelButton(x+453,23,79,50,"清空",false,text.Length==0))
            {
                if(native!=null)native.Clear();
                else keyboard.text="";
            }
            bool cancel=JewelButton(x+540,23,82,50,"取消");
            bool done=JewelButton(x+630,23,103,50,"完成",true);
            if(cancel || done)EndPhoneEdit(done);
            return true;
        }
#endif

        bool MenuBack()
        {
            if(_page==Page.Home){_exitPrompt=!_exitPrompt;return true;}
            if(_page==Page.WorldSetup){_page=Page.Home;_notice="";return true;}
            if(_page==Page.Setup){_page=_setupFromWatch?Page.Watch:Page.Network;_notice="";return true;}
            if(_page==Page.Network){Leave();return true;}
            if(_page==Page.Watch)
            {
                if(_previous!=Page.Network)StopDiscovery();
                ReturnPage();
                return true;
            }
            if(_page==Page.Lobby || _page==Page.WatchLobby){CloseWaitingRoom();return true;}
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
            if(ArmyOptions){DismissArmyOptions();return true;}
            if(_formation || _inlineFormations){_formation=_inlineFormations=false;return true;}
            if(_membersOpen && _worldPawn>=0 && !_ordersOpen){_membersOpen=false;_memberPage=0;return true;}
            if(_worldBuildOpen){OpenWorldBuild();return true;}
            if(ManagementSheet && _queueOpen){CloseQueue();return true;}
            if(_needHouse && _panelId==_worldBuilding){_needHouse=false;return true;}
            if(_trainPicker!=TrainPicker.None){_trainPicker=TrainPicker.None;return true;}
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
                _worldPawn>=0 || _selectedAssault!=null || _rallyFacilities!=null){EmpireClose();return true;}
            if(AtWorldOverview){ToggleWorldOverview();return true;}
            ShowMenu();
            return true;
        }

        private bool _recoveryVisible;

        private void OnGUI()
        {
            if(_store==null) return;
            ValidateOrderPress(Event.current);
            bool waiting=_page==Page.World && (WatchDisconnected || IsNetworked && _started && !_link.Online);
            Rect safe=ScreenLayout.Current;
            if (_menuRevision != ScreenLayout.Revision || _recoveryVisible!=HasRecovery)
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
                _recoveryVisible=HasRecovery;
            }
            float scale=ScreenLayout.MenuScale(safe);
            if(scale<=0) return;
            W=safe.width/scale;
            H=safe.height/scale;
            Matrix4x4 old=GUI.matrix;
            if(_realm?.Sandbox==true && (HasRecovery || _page==Page.Pause || _page==Page.Sound || _page==Page.Help || _page==Page.Slots))
            {
                var screen=new Rect(0,0,Screen.width,Screen.height);
                if(_worldView?.DrawPausedFrame(screen)!=true && ValleyArt!=null)
                    GUI.DrawTexture(screen,ValleyArt,ScaleMode.ScaleAndCrop,false);
                Box(0,0,Screen.width,Screen.height,ChibiTheme.Veil);
            }
            else
            {
                if(ValleyArt==null) Box(0,0,Screen.width,Screen.height,Ink);
                else GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),ValleyArt,ScaleMode.ScaleAndCrop,false);
                if(_page==Page.WorldSetup) DrawCampaignMap(new Rect(0,0,Screen.width,Screen.height));
                else if(_page!=Page.Home) Box(0,0,Screen.width,Screen.height,ChibiTheme.Veil);
            }
            GUI.matrix=Matrix4x4.TRS(new Vector3(safe.x,Screen.height-safe.yMax,0),Quaternion.identity,new Vector3(scale,scale,1));
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if(DrawPhoneEdit())return;
#endif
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
                // The paused route editor includes feedback in its own header.
                if(!string.IsNullOrEmpty(_notice) && !(_page==Page.World && _planning))DrawNotice();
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
            else
            {
                ChibiTheme.ResourcePlate(note);
                ResourceText(Inset(note,3),_notice,longText ? 13 : 15,ChibiTheme.Porcelain);
            }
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
            int length=Mathf.Max(1,label.Length);
            float glyph=icon<0 ? 0 : Mathf.Min(32,h*.58f);
            float inset=glyph>0 ? glyph+7 : 0;
            int size=Mathf.Min(h>=56 ? 23 : h>=45 ? 18 : 16,Mathf.Max(12,Mathf.FloorToInt((w-inset-10)/length)));
            float center=x+w*.5f;
            if(icon>=0)
            {
                float start=Mathf.Max(x+4,center-(size*length+inset)*.5f);
                ChibiTheme.Mark(new Rect(start,y+(h-glyph+shift)*.5f,glyph,glyph),(UiMark)icon,disabled?.45f:1);
                center+=inset*.5f;
            }
            Label(new Rect(center-(w-inset)*.5f,y+shift,w-inset,h-shift),label,size,
                ChibiTheme.ButtonText(active,disabled,warm,selected),TextAnchor.MiddleCenter,literal:true,bold:true);
            if(click) MenuCue(selected?"tab":active||warm?"confirm":"tap");
            return click;
        }

        // Tabs choose content, while an action immediately operates on the
        // current object. Neither needs a separate raised button background.
        bool Tab(Rect r,string label,bool selected)
        {
            bool click=ChibiTheme.Tap(r,true,out bool down);
            if(down)ChibiTheme.Fill(r,ChibiTheme.Peach,9);
            ResourceText(new Rect(r.x+2,r.y,r.width-4,r.height-3),label,16,
                selected?ChibiTheme.Pine:ChibiTheme.Muted);
            if(selected)ChibiTheme.Fill(new Rect(r.x+r.width*.18f,r.yMax-4,r.width*.64f,3),ChibiTheme.Pine,1.5f);
            if(click)MenuCue("tab");
            return click;
        }

        bool ActionItem(Rect r,string label,UiMark mark,bool selected=false,bool stacked=false,bool caution=false)
        {
            bool click=ChibiTheme.Tap(r,true,out bool down);
            if(down || selected)ChibiTheme.Fill(Inset(r,1),selected?ChibiTheme.Mint:ChibiTheme.Peach,11);
            var color=caution?ChibiTheme.Danger:selected?ChibiTheme.Pine:Ink;
            float nudge=down?1.5f:0;
            if(stacked)
            {
                float size=Mathf.Min(32,r.height-22);
                ChibiTheme.Mark(new Rect(r.center.x-size*.5f,r.y+2+nudge,size,size),mark);
                ResourceText(new Rect(r.x+1,r.y+size+1+nudge,r.width-2,20),label,14,color);
            }
            else
            {
                float size=mark==UiMark.None?0:Mathf.Min(26,r.height*.57f);
                float gap=size>0?6:0;
                int font=Mathf.Min(17,Mathf.Max(13,Mathf.FloorToInt((r.width-size-gap-6)/Mathf.Max(1,label.Length))));
                float start=r.center.x-(size+gap+font*label.Length)*.5f;
                if(size>0)ChibiTheme.Mark(new Rect(start,r.center.y-size/2+nudge,size,size),mark);
                ResourceText(new Rect(r.x+size+gap,r.y+nudge,r.width-size-gap,r.height),label,font,color);
            }
            if(click)MenuCue("tap");
            return click;
        }

        void SheetTitle(Rect r,string title)
        {
            float b=Mathf.Min(134,r.width*.23f);
            ChibiTheme.Branch(new Rect(r.x+4,r.center.y-b/8,b,b/4));
            ChibiTheme.Branch(new Rect(r.xMax-4-b,r.center.y-b/8,b,b/4),true);
            ResourceText(new Rect(r.x+b,r.y,r.width-2*b,r.height),title,22,Ink);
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
