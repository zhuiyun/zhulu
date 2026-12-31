#if UNITY_STANDALONE_OSX
using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Presentation
{
    // Only desktop input lives here. All commands go through the map's existing
    // camera, selection and pause handlers, including their authority checks.
    public sealed partial class RealmBootstrap
    {
        readonly HashSet<KeyCode> _desktopHeld=new HashSet<KeyCode>();
        bool _desktopAway;
        bool _invertZoom,_dragBox,_desktopBoxPending;
        int _desktopPreviousVSync,_desktopPreviousLimit;

        void OnApplicationFocus(bool focused)
        {
            if(_desktopAway==!focused)return;
            _desktopAway=!focused;
            _desktopHeld.Clear();
            CancelAtlasInput();
            if(!focused)
            {
                _desktopPreviousVSync=QualitySettings.vSyncCount;
                _desktopPreviousLimit=Application.targetFrameRate;
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=15;
                // Stay connected while a player changes windows. A local world
                // freezes at its current tick and never ages twice on return.
                if(_store!=null && InRealm && !IsNetworked && !IsSpectating && !WaitingForRecoveryChoice)
                    AutoSave(true);
            }
            else
            {
                QualitySettings.vSyncCount=_desktopPreviousVSync;
                Application.targetFrameRate=_desktopPreviousLimit;
                if(!IsNetworked && !RemoteViewer)_skipResumeDelta=true;
            }
        }

        bool DesktopCameraReady => _page==Page.World && _realm!=null && _worldView!=null &&
            !_desktopAway && !_manualOutcome && !_retireConfirm && !_planning &&
            !_groups && !_formation && !_worldBuildOpen && !_ordersOpen && !_wheel &&
            !_economyDetail && !_layerMenu && _worldAction==WorldAction.Normal &&
            _peekScale<=0 && !_grabbed && !_rightDrag && !_dragRotate && !_dragPreview;

        void MoveDesktopCamera()
        {
            if(_desktopHeld.Count==0 || !DesktopCameraReady || Paused || AtWorldOverview || GUIUtility.hotControl!=0)return;
            int Held(KeyCode a,KeyCode b) => _desktopHeld.Contains(a)||_desktopHeld.Contains(b)?1:0;
            var step=new Vector2(Held(KeyCode.D,KeyCode.RightArrow)-Held(KeyCode.A,KeyCode.LeftArrow),
                Held(KeyCode.S,KeyCode.DownArrow)-Held(KeyCode.W,KeyCode.UpArrow));
            if(step.sqrMagnitude==0)return;
            if(step.sqrMagnitude>1)step*=.70710678f;
            _watchFollow=_watchDirector=false;
            float distance=Mathf.Min(.075f,Time.unscaledDeltaTime)*Mathf.Min(W,H)*.86f;
            _atlasCenter+=AtlasBearing.Units(step*distance,_cellSize);
            ClampAtlas();
        }

        bool DesktopBack()
        {
            if(_page==Page.Pause)
            {
                if(_retireConfirm){_retireConfirm=false;return true;}
                _page=_resume;
                if(!IsNetworked)Paused=false;
                _notice="";
                return true;
            }
            if(_page==Page.Sound || _page==Page.Help || _page==Page.Slots)
            {
                if(_page==Page.Sound && _audioPage!=0)_audioPage=0;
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
            if(_groups || _formation || _inlineFormations){_groups=_formation=_inlineFormations=_quickSelect=_subsetOnly=false;return true;}
            if(_ordersOpen || _worldAction!=WorldAction.Normal){CollapseWorldOrders();return true;}
            if(_layerMenu || _economyDetail || _radarOpen){_layerMenu=_economyDetail=_radarOpen=false;return true;}
            if(_realm.WatchWorld && _watchClean){_watchClean=false;return true;}
            if(_worldBuildOpen || _placingCapital || _worldSiteSelected || _worldBuilding>=0 ||
                _worldPawn>=0 || _rallyFacilities!=null){EmpireClose();return true;}
            if(AtWorldOverview){ToggleWorldOverview();return true;}
            ShowMenu();
            return true;
        }

        // IMGUI can repeat KeyDown while a key is held. Only camera movement
        // is continuous. Keep text entry, Command shortcuts and modals exclusive.
        bool DesktopInput(Event e,bool waiting)
        {
            if(e.type==EventType.KeyUp){_desktopHeld.Remove(e.keyCode);return false;}
            if(e.type==EventType.Ignore){_desktopHeld.Clear();CancelAtlasInput();return false;}
            if(waiting || _desktopAway || WaitingForRecoveryChoice)return false;
            if(e.type==EventType.Repaint){MoveDesktopCamera();return false;}
            if(e.type!=EventType.KeyDown || e.command || e.control || e.alt ||
                GUIUtility.hotControl!=0 || e.keyCode==KeyCode.None)return false;
            var key=e.keyCode;
            if(_desktopHeld.Contains(key)){e.Use();return true;}
            if(key==KeyCode.Escape)
            {
                if(!DesktopBack())return false;
            }
            else
            {
                if(!DesktopCameraReady || (Paused && key!=KeyCode.Space))return false;
                var anchor=_worldFrame.center-_worldViewport.center;
                switch(key)
                {
                    case KeyCode.W: case KeyCode.A: case KeyCode.S: case KeyCode.D:
                    case KeyCode.UpArrow: case KeyCode.DownArrow: case KeyCode.LeftArrow: case KeyCode.RightArrow:
                        break;
                    case KeyCode.Q: case KeyCode.E: case KeyCode.N:
                        TurnAtlas(key==KeyCode.N?-MapBearing.Degrees:key==KeyCode.Q?-15:15,anchor);
                        ClampAtlas();break;
                    case KeyCode.Plus: case KeyCode.Equals: case KeyCode.KeypadPlus:
                    case KeyCode.Minus: case KeyCode.KeypadMinus:
                        ZoomAtlas((key==KeyCode.Minus||key==KeyCode.KeypadMinus) ? .8f : 1.25f,anchor);
                        ClampAtlas();break;
                    case KeyCode.M:
                        _watchFollow=_watchDirector=false;
                        ToggleWorldOverview();break;
                    case KeyCode.H: case KeyCode.Home:
                        if(_realm.WatchWorld)return false;
                        ClearWorldSelection();WorldHome();break;
                    case KeyCode.B:
                        if(_realm.WatchWorld || StrategicView || _placingCapital)return false;
                        OpenWorldBuild();break;
                    case KeyCode.Alpha1: case KeyCode.Alpha2: case KeyCode.Alpha3:
                    case KeyCode.Alpha4: case KeyCode.Alpha5:
                        if(_realm.WatchWorld || !_realm.Local.Founded)return false;
                        int slot=1+(int)(key-KeyCode.Alpha1);
                        ReadWorldCards();
                        if(_worldCounts[slot]<=0)return false;
                        PickWorldGroup(slot);break;
                    case KeyCode.R:
                        if(_realm.WatchWorld || _worldSelectedPawns.Count==0)return false;
                        KiteRetreatSelected();break;
                    case KeyCode.V:
                        if(_realm.WatchWorld || _worldSelectedPawns.Count<2)return false;
                        PickWorldHalf();break;
                    case KeyCode.G:
                        if(_realm.WatchWorld || _worldSelectedPawns.Count==0)return false;
                        _inlineFormations=!_inlineFormations;break;
                    case KeyCode.Space:
                        if(RemoteViewer || IsNetworked && !_link.Server)return false;
                        Paused=!Paused;CancelAtlasInput();break;
                    default:return false;
                }
            }
            _desktopHeld.Add(key);
            e.Use();return true;
        }

        // Defer switching to a box until there is actually a drag. Otherwise
        // "drag to select" also consumes ordinary building and unit clicks.
        void DesktopDrag(Event e,Vector2 p)
        {
            if(e.type==EventType.MouseDown && e.button==0)
                _desktopBoxPending=CanTrace() && _mapTool==MapTool.Pan && e.shift!=_dragBox;
            if(!_grabbed || _wheel || _mapTool!=MapTool.Pan)return;
            if(_desktopBoxPending && (e.type==EventType.MouseDrag || e.type==EventType.MouseUp) &&
                (p-_pointerStart).sqrMagnitude>=100 && CanTrace())
            {
                _mapTool=MapTool.Box;
                _stroke.Add(_pointerStart);
                _desktopBoxPending=false;
            }
            if(e.type==EventType.Repaint && !_moving)TraceDrag(_pointerStart,false);
        }

        // Preserve the magnitude of high-resolution trackpad deltas. A single
        // conventional three-unit wheel notch retains the 1.25x zoom step.
        void DesktopScroll(Event e,Vector2 anchor)
        {
            float delta=e.delta.y;
            if(e.shift)
            {
                if(Mathf.Abs(delta)<Mathf.Abs(e.delta.x))delta=e.delta.x;
                TurnAtlas(Mathf.Clamp(delta*4,-22.5f,22.5f),anchor);
            }
            else if(Mathf.Abs(e.delta.x)>Mathf.Abs(delta))
            {
                if(!AtWorldOverview)_atlasCenter+=AtlasBearing.Units(new Vector2(e.delta.x*12,0),_cellSize);
            }
            else if(delta!=0)ZoomAtlas(Mathf.Pow(1.25f,Mathf.Clamp((_invertZoom?delta:-delta)/3f,-1.5f,1.5f)),anchor);
        }
    }
}
#endif
