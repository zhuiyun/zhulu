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
            !ManagementSheet && !_groups && !_formation && !_worldBuildOpen && !_ordersOpen && !_wheel &&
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
                if(!MenuBack())return false;
            }
            else
            {
                if(key==KeyCode.B && _page==Page.World && _worldBuildOpen && !Paused)
                {
                    OpenWorldBuild();
                    _desktopHeld.Add(key);
                    e.Use();
                    return true;
                }
                // Only group selection is shared with the paused route editor.
                bool planKey=_planning && Paused && _page==Page.World && !_manualOutcome &&
                    !_grabbed && !_rightDrag && key>=KeyCode.Alpha0 && key<=KeyCode.Alpha9;
                if(!planKey && (!DesktopCameraReady || (Paused && key!=KeyCode.Space)))return false;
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
                    case KeyCode.Alpha4: case KeyCode.Alpha5: case KeyCode.Alpha6:
                    case KeyCode.Alpha7: case KeyCode.Alpha8: case KeyCode.Alpha9: case KeyCode.Alpha0:
                        if(_realm.WatchWorld || !_realm.Local.Founded)return false;
                        if(_placingCapital || _rallyFacilities!=null || (StrategicView && !planKey))return false;
                        int slot=key==KeyCode.Alpha0?10:1+(int)(key-KeyCode.Alpha1);
                        ReadWorldCards();
                        if(_worldCounts[slot]<=0)return false;
                        if(!planKey)EmpireClose();
                        PickWorldGroup(slot);break;
                    case KeyCode.R:
                        if(_realm.WatchWorld || _realm.Pawn(_worldPawn)?.Kind!=Zhulu.Simulation.WorldPawnKind.Army)return false;
                        DismissArmyOptions();KiteRetreatSelected();break;
                    case KeyCode.V:
                        if(_realm.WatchWorld || _worldSelectedPawns.Count<2 ||
                           _realm.Pawn(_worldPawn)?.Kind!=Zhulu.Simulation.WorldPawnKind.Army)return false;
                        DismissArmyOptions();PickWorldHalf();break;
                    case KeyCode.G:
                        if(_realm.WatchWorld || _realm.Pawn(_worldPawn)?.Kind!=Zhulu.Simulation.WorldPawnKind.Army)return false;
                        DismissArmyOptions();_membersOpen=false;_inlineFormations=!_inlineFormations;break;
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
