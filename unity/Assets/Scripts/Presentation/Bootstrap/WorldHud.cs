using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private readonly List<int> _worldSelectedPawns=new List<int>();
        private readonly List<int> _worldSelectedBuildings=new List<int>();
        private int _lastWorldTap=-1, _lastWorldTapClass=-1;
        private double _lastWorldTapAt=-10;
        private bool DoubleWorldTap(int id,int kind)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            bool twice=id==_lastWorldTap && kind==_lastWorldTapClass && now-_lastWorldTapAt<=.32;
            _lastWorldTap=id; _lastWorldTapClass=kind; _lastWorldTapAt=twice?-10:now;
            return twice;
        }

        private int _worldWorker=-1, _worldPawn=-1, _worldBuilding=-1;
        private bool _worldBuildOpen, _worldSiteSelected;
        private int _buildFacing;
        private bool _buildRotating;
        private string _worldBlueprint="base";
        private Rect WorldBuildPanel => new Rect(0,0,W,H);
        private Rect WorldContext => _placingCapital
            ? new Rect(W/2-270,H-80,540,66)
            : new Rect(LeftHanded?12:W-316,H-80,304,66);

        private string MenuText(string text)
        {
            string name=_realm?.Local.CustomName==true ? _realm.Local.Name : null;
            return string.IsNullOrEmpty(name) ? HanStyle.Text(text) :
                HanStyle.Text(text.Replace(name,"\ue000")).Replace("\ue000",name);
        }

        private bool ShowNorth => _peekScale<=0 && MapBearing.Degrees!=0 && (!_realm.WatchWorld || !_watchClean) &&
            !_worldBuildOpen && !_ordersOpen;
        // The fitted map starts at y=74. Keep its north-west names and their
        // tap targets below the controls, including in a 1024 x 640 window.
        private bool OverviewHeader => !_realm.WatchWorld && !_worldBuildOpen &&
            (!Paused || IsNetworked) && AtWorldOverview;
        private Rect LayerButton => new Rect(12,OverviewHeader?14:76,117,44);
        private Rect NorthButton => OverviewHeader ? new Rect(139,15,72,42) : new Rect(W-84,76,72,42);
        private Rect OverviewHint => new Rect(Mathf.Min(W/2-180,W-297-12-360),12,360,46);

        bool ManagementSheet=>!Paused && !_realm.WatchWorld && !_worldBuildOpen && !StrategicView &&
            _panelId==_worldBuilding && (_worldBuilding>=0 || (_worldSiteSelected && _land==_realm.Local.Capital)) &&
            (_queueOpen || _detailStep==DetailStep.Domains);

        private bool AtlasAccepts(Rect viewport,Vector2 point,bool navigate=false)
        {
            if (_manualOutcome || !viewport.Contains(point)||_overlayBlock.Contains(point)||_layerBar.Contains(point)||_layerInfo.Contains(point)) return false;
            for(int i=0;i<_hudBlocks.Count;i++) if(_hudBlocks[i].Contains(point)) return false;
            if (!_realm.Sandbox) return true;
            if (ShowNorth && !_atlasPinch && NorthButton.Contains(point)) return false;
            if (_realm.WatchWorld)
            {
                if (_watchClean) return true;
                return point.y>53 || (point.x>315 && point.x<W-575);
            }
            if (point.x<0 || point.x>=W || point.y<70 || point.y>=H) return false;

            if(_planning)return true;
            // Construction owns the next tap. Away from the cards the camera
            // may still pan, pinch or rotate to find a suitable plot.
            if(_economyDetail)return navigate;
            if(_worldBuildOpen)return navigate && !BuildDrawer.Contains(point);
            if (_groups || _formation || ManagementSheet || WorldControlsBlock(point)) return false;
            if(_realm.Empire) return true;
            if (StrategicView) return true;
            return !((_worldBuilding>=0 || _worldSiteSelected || _placingCapital) && WorldContext.Contains(point));
        }

        private void ClearWorldSelection()
        {
            _selectedAssault=null;
            _memberPage=0;_membersOpen=false;
            CollapseWorldOrders();
            _formation=_inlineFormations=_gatherPick=_groups=_wallChain=_attackMoveMode=_buildRotating=false;
            _rallyFacilities=null;_quickSelect=_subsetOnly=false;_formationKind=0;_pendingSite=-1;
            _worldPawn=_worldWorker=_worldBuilding=-1;
            _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
            _worldSiteSelected=_worldBuildOpen=_placingCapital=false;
            _notice="";
        }

        private void SelectWorldWorker(int worker)
        {
            var p=_realm.Pawns.Find(q=>q.Kind==WorldPawnKind.Farmer && q.Worker==worker);
            if (p==null) return;
            SelectWorldPawn(p.Id);
        }

        private void SelectWorldPawn(int id)
        {
            _selectedAssault=null;
            var p=_realm.Pawn(id);
            if (p==null) return;
            bool all=DoubleWorldTap(id,0);
            if(!all && !_planning && _worldPawn==id && _worldSelectedPawns.Count==1)
            {
                ClearWorldSelection();
                _lastWorldTap=-1;
                return;
            }
            _memberPage=0;_membersOpen=false;
            _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
            _realm.PawnPosition(p,_realm.Time,out float cx,out float cy);
            foreach (var q in _realm.Pawns)
            {
                _realm.PawnPosition(q,_realm.Time,out float x,out float y);
                if (q.Id==id || (all && q.Kind==p.Kind && WorldTroop(q)==WorldTroop(p) && (x-cx)*(x-cx)+(y-cy)*(y-cy)<=1600 &&
                    (_worldView?.PawnVisible(q.Id)??false))) _worldSelectedPawns.Add(q.Id);
            }
            _worldPawn=id; _worldWorker=p.Kind==WorldPawnKind.Farmer ? p.Worker : -1;
            _worldBuilding=-1; _worldSiteSelected=_worldBuildOpen=false;
            _notice="";
            WorldAck("select");
        }

        private bool WorldIconButton(float x,UiMark icon,string title,bool selected=false,bool home=false)
        {
            var r=new Rect(x,8,55,52);
            bool press=Event.current.type==EventType.MouseDown;
            bool click=ChibiTheme.Tap(r,true,out bool down);
            if(home)
            {
                bool interrupted=Event.current.rawType==EventType.Ignore;
#if ENABLE_INPUT_SYSTEM
                var contacts=UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches;
                interrupted|=contacts.Count>1 || contacts.Count==1 &&
                    contacts[0].phase==UnityEngine.InputSystem.TouchPhase.Canceled;
#elif ENABLE_LEGACY_INPUT_MANAGER
                interrupted|=Input.touchCount>1 || Input.touchCount==1 && Input.GetTouch(0).phase==TouchPhase.Canceled;
#endif
                click=HandleWorldHome(click,down,press,interrupted);
            }
            if(down || selected)ChibiTheme.Fill(Inset(r,3),selected?ChibiTheme.Mint:ChibiTheme.Peach,12);
            float y=r.y+(down?2:0);
            ChibiTheme.Mark(new Rect(x+14,y+3,27,27),icon);
            ResourceText(new Rect(x,y+29,55,20),title,13,selected?ChibiTheme.Pine:Ink);
            if (click) SelectCue();
            return click;
        }

        private void OpenWorldBuild()
        {
            CollapseWorldOrders();
            _groups=_wallChain=false;
            _worldBuildOpen=!_worldBuildOpen;
            _radarOpen=_layerMenu=_economyDetail=false;
            _placingCapital=_buildRotating=false;
            CancelAtlasInput();
        }

        private void ChooseWorldBlueprint(string kind)
        {
            CollapseWorldOrders();
            _formation=_inlineFormations=_gatherPick=_groups=_wallChain=_attackMoveMode=false;
            _rallyFacilities=null;_quickSelect=_subsetOnly=false;_formationKind=0;_pendingSite=-1;
            _worldPawn=_worldWorker=_worldBuilding=-1;
            _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear(); _worldSiteSelected=false;
            _groups=_wallChain=false;_panelId=-99;_detailStep=DetailStep.Summary;
            _repeatBuild=false;_buildFacing=0;_buildRotating=false;_worldBlueprint=kind; _worldBuildOpen=false; _placingCapital=true;
            var c=_realm.Cells[_realm.Local.Capital];
            if(_realm.FreePlacement)
            {
                var focus=WorldFocus;
                if(StrategicView) FocusWorldPoint(focus);
                SetPreviewCell(_worldView?.GroundPoint(focus) ?? focus);
                // Search only around the current pointer, never jump to the spawn.
                if(RealmState.IsClearing(kind)) { _notice="点地面开垦 · 农民可单独清障";CancelAtlasInput();return; }
                SuggestWorldPlot(c.Id,kind);
                _notice="全图空地可建 · 拖动地图或点地面选址";
                CancelAtlasInput();
                return;
            }
            _candidate=new Vector2(c.X,c.Y);
            // Start secondary previews on the nearest legal tile, outside the city.
            if(kind!="base")
            {
                int best=int.MaxValue, radius=_realm.BuildRadius;
                for(int y=c.Y-radius;y<=c.Y+radius;y++)
                for(int x=c.X-radius;x<=c.X+radius;x++)
                {
                    int d=(x-c.X)*(x-c.X)+(y-c.Y)*(y-c.Y);
                    if(d>=best || _realm.CanBuildWorld(kind,x,y)!="") continue;
                    best=d;
                    _candidate=new Vector2(x,y);
                }
            }
            // Building can also start from a distant viewport or the overview.
            FrameHome(c);
            _notice="拖动建筑或点地面选址，确认后位置固定";
            CancelAtlasInput();
        }

        // Called once on entry only. A tap, drag or rotation never snaps back
        // to an automatic choice, even when a streamed model arrives later.
        private void SuggestWorldPlot(int capital,string kind)
        {
            int cx=(int)_candidate.x,cy=(int)_candidate.y;
            int best=int.MaxValue;
            var offset=_worldView?.PreviewOffsets(kind) ?? default;
            var dock=DockArea;
            float vertical=AtlasBearing.VerticalScale(_cellSize);
            for(int y=cy-12;y<=cy+12;y++)
            for(int x=cx-12;x<=cx+12;x++)
            {
                int score=(x-cx)*(x-cx)+(y-cy)*(y-cy);
                if(score>=best || !_realm.IsFreePlot(capital,x,y,kind))continue;
                var cell=new Vector2(x,y);
                if(_worldView!=null)
                {
                    var foot=_worldView.PreviewFoot(cell);
                    var area=new Rect(foot.x+offset.x,foot.y+offset.y,offset.width,offset.height);
                    var pixel=_worldViewport.center+AtlasBearing.Pixels(foot-_atlasCenter,_cellSize);
                    var screen=new Rect(pixel.x+offset.x*_cellSize,pixel.y+offset.y*vertical,
                        offset.width*_cellSize,offset.height*vertical);
                    // A fully hidden target costs more than any distance in the
                    // 25 x 25 search. Partial clipping matters less at close zoom.
                    if(!_worldFrame.Contains(pixel) || dock.Contains(pixel))score+=900;
                    if(_worldView.PreviewObstructed(area))score+=400;
                    if(screen.Overlaps(dock) || screen.x<_worldFrame.x || screen.y<_worldFrame.y ||
                        screen.xMax>_worldFrame.xMax || screen.yMax>_worldFrame.yMax)score+=100;
                }
                if(score>=best)continue;
                if(_realm.Survey(kind,x,y).Count>0)score+=32;
                // Prefer a site usable right now. If funds are short, still
                // offer the best physical plot and show the usual cost warning.
                if(score>=best)continue;
                if(_realm.CanBuildWorld(kind,x,y)!="")score+=2048;
                if(score>=best)continue;
                best=score;
                _candidate=cell;
            }
        }

        private void DrawWorldContext()
        {
            var pawn=_realm.Pawn(_worldPawn);
            if (_worldPawn>=0 && pawn==null) _worldPawn=_worldWorker=-1;
            var building=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
            if (!_placingCapital && building==null && !_worldSiteSelected) return;
            var pane=WorldContext;
            ChibiTheme.ResourcePlate(pane);
            if (_placingCapital)
            {
                string error=_realm.CanBuildWorld(_worldBlueprint,(int)_candidate.x,(int)_candidate.y);
                bool valid=error=="";
                Label(new Rect(pane.x+12,pane.y+4,pane.width-207,26),RealmState.WorldBuildName(_worldBlueprint)+" · "+(RealmState.IsClearing(_worldBlueprint)?"开垦":RealmState.Price(_worldBlueprint)+" 铜钱"),13,ChibiTheme.Porcelain,TextAnchor.MiddleLeft);
                Label(new Rect(pane.x+12,pane.y+30,pane.width-207,25),valid?(_realm.Survey(_worldBlueprint,(int)_candidate.x,(int)_candidate.y).Count>0?"先清障，再自动施工":"确认后自动施工"):error,12,
                    valid?new Color32(158,246,177,255):new Color32(255,174,137,255),TextAnchor.MiddleLeft);
                if (JewelButton(pane.xMax-187,pane.y+10,105,44,"确认建造",active:true,disabled:!valid)) ConfirmSettlement();
                if (JewelButton(pane.xMax-74,pane.y+10,63,44,"取消")) { _placingCapital=false; CancelAtlasInput(); }
                return;
            }
            var site=_realm.Cells[_land];
            string title=building!=null ? RealmState.WorldBuildName(building.Kind) : site.Name;
            if (_worldSelectedBuildings.Count>1) title+=" · 已选 "+_worldSelectedBuildings.Count+" 座";
            bool recruit=building!=null ? building.Ready && building.Kind=="camp" : site.Capital && site.Owner==_realm.Player;
            string detail=building!=null ? building.Ready ? RealmState.WorldBuildPurpose(building.Kind) : "施工中 · "+Math.Max(0,building.Due-_realm.Time)+"秒" : _realm.SiteProspect(site);
            float width=recruit?166:272;
            Label(new Rect(pane.x+14,pane.y+5,width,recruit?54:29),title,16,ChibiTheme.Porcelain,TextAnchor.MiddleLeft);
            if(!recruit)
                Label(new Rect(pane.x+14,pane.y+33,width,24),detail,13,ChibiTheme.Porcelain,TextAnchor.MiddleLeft);
            else if(JewelButton(pane.xMax-122,pane.y+7,114,52,"招募 +2",active:true))
            {
                string price=_realm.BuildCostText(_realm.Player,"raise");
                Result(_realm.Build(_realm.Local.Capital,"raise"),"开始训练 · "+price);
            }
        }

        private int _watchSideIndex, _marchIndex;
        private bool _watchClean, _watchDirector;
        private float _directorNextAt;
        private int _hintStage, _knownReadyCount=-1, _knownTownTier=-1, _lastClashSeen;
        private long _nextChronicleAt=360;
        private bool _hintDismissed, _radarOpen;
        private void InspectWatchPoint(Vector2 point)
        {
            if(_watchClean) { _watchClean=false; return; }
            int tapped=_worldView?.PickSite(point)??-1;
            float nearest=36f*36f;
            Province found=null;
            foreach(var site in _realm.Cells)
            {
                if(site.Id==tapped){found=site;break;}
                if(site.Owner<0 && site.Site==WorldSite.Clearing) continue;
                float d=AtlasBearing.Pixels(WorldPoint(site)-point,_cellSize).sqrMagnitude;
                if(d>=nearest) continue;
                found=site; nearest=d;
            }
            if(found==null) { _land=-1; _notice=""; return; }
            _land=found.Id;
            if(found.Owner>=0)
            {
                _following=null;
                _worldView.Highlight=_watchSideIndex=found.Owner;
            }
            string name=found.Owner>=0 ? _realm.Powers[found.Owner].Name : "中立";
            _notice=$"{name} · {found.Name}   驻军 {found.Garrison}   等级 {found.Level}";
        }

        readonly AtlasRadar _radar=new();
        private Rect RadarArea
        {
            get
            {
                float width=H<510?180:210;
                return new Rect(LeftHanded?W-width-18:18,132,width,width*2/3);
            }
        }

        static void RadarDot(Vector2 at,AtlasRadar.Kind type,bool legend=false)
        {
            if(type==AtlasRadar.Kind.Home || type==AtlasRadar.Kind.Battle)
            {
                if(!legend)ChibiTheme.Fill(new Rect(at.x-8,at.y-8,16,16),ChibiTheme.Porcelain,8);
                ChibiTheme.Mark(new Rect(at.x-7,at.y-7,14,14),type==AtlasRadar.Kind.Home?UiMark.Home:UiMark.Swords);
                return;
            }
            bool ours=type==AtlasRadar.Kind.Friendly;
            float radius=legend?4:ours?3.5f:2.3f;
            ChibiTheme.Fill(new Rect(at.x-radius,at.y-radius,2*radius,2*radius),new Color32(68,45,31,245),radius);
            radius-=.9f;
            var color=ours?new Color32(66,216,166,255):new Color32(253,131,99,255);
            ChibiTheme.Fill(new Rect(at.x-radius,at.y-radius,2*radius,2*radius),color,radius);
        }

        private void FocusRadar(Vector2 target)
        {
            CancelAtlasInput();
            WorldFocus=_worldView.PreviewFoot(target);
            ClampAtlas();
        }

        private void DrawMiniRadar()
        {
            if(!_radarOpen || _planning || AtWorldOverview || _layerMenu || _worldView==null)return;
            Rect image=RadarArea;
            Rect box=new Rect(image.x-6,image.y-6,image.width+12,image.height+35);
            BlockHud(box);
            var pointer=Event.current.mousePosition;
            bool jump=ChibiTheme.Tap(image,!_overlayBlock.Contains(pointer),out _);
            if(jump || Event.current.type==EventType.Repaint)
                _radar.Refresh(_realm,_worldView.Map,_worldView.Fog,image.width,image.height);
            if(jump)
            {
                FocusRadar(_radar.Destination(_realm,pointer-image.position));
                return;
            }
            if(Event.current.type!=EventType.Repaint)return;
            ChibiTheme.Toolbar(box);
            GUI.BeginGroup(image);
            try
            {
                var surface=new Rect(0,0,image.width,image.height);
                var terrain=WorldCard(_realm.WorldIndex);
                if(terrain!=null)GUI.DrawTexture(surface,terrain);
                else ChibiTheme.Fill(surface,new Color32(84,124,105,255),0);
                ChibiTheme.Fill(surface,new Color32(36,47,36,35),0);
                foreach(var pin in _radar.Pins)if(pin.Type==AtlasRadar.Kind.Foreign)RadarDot(pin.Position,pin.Type);
                foreach(var pin in _radar.Pins)if(pin.Type!=AtlasRadar.Kind.Foreign)RadarDot(pin.Position,pin.Type);
                _worldView.DrawRadarFrame(_radar,WorldFocus,_worldFrame,_cellSize);
            }
            finally { GUI.EndGroup(); }
            void Key(int i,string caption,AtlasRadar.Kind type)
            {
                float x=image.x+image.width*(i+.5f)/3,y=image.yMax+14;
                RadarDot(new Vector2(x-17,y),type,true);
                ResourceText(new Rect(x-8,y-13,33,26),caption,14,Ink);
            }
            Key(0,"我方",AtlasRadar.Kind.Friendly);
            Key(1,"他国",AtlasRadar.Kind.Foreign);
            Key(2,"交战",AtlasRadar.Kind.Battle);
        }

        private void DrawQuickGroupStrip()
        {
            if(_placingCapital || _worldBuildOpen || _panelId>=-1 || _ordersOpen || _planning || AtWorldOverview || _worldSiteSelected) return;
            // Keep selection on the opposite side even before a unit is
            // selected: the collapsed groups button already owns the dock.
            bool onLeft=!LeftHanded;
            float baseY=H-56;
            int totalArmy=0;
            foreach(var p in _realm.Pawns)if(p.Kind==WorldPawnKind.Army && _realm.PawnSoldiers(p)>0)totalArmy++;
            float panelWidth=totalArmy>0?164:84;
            var tray=new Rect(onLeft?10:W-10-panelWidth,baseY-3,panelWidth,48);
            BlockHud(tray);
            ChibiTheme.Toolbar(tray);
            if(totalArmy>0)ChibiTheme.Fill(new Rect(tray.center.x,baseY+9,1,24),ChibiTheme.Rule,0);
            float cursor=onLeft ? 14 : W-14;
            void Step(float w, out float x)
            {
                if(onLeft){ x=cursor; cursor+=w+4; }
                else { cursor-=w; x=cursor; cursor-=4; }
            }
            Step(76,out float boxX);
            if(ActionItem(new Rect(boxX,baseY,76,42),"框选",UiMark.Select,_mapTool==MapTool.Box))
            {
                _mapTool=_mapTool==MapTool.Box?MapTool.Pan:MapTool.Box;
                _notice=_mapTool==MapTool.Box?"框选模式 · 拖动拉框选中士兵":"已退出框选模式";
            }
            if(totalArmy>0)
            {
                Step(76,out float allX);
                if(ActionItem(new Rect(allX,baseY,76,42),"全军",UiMark.Army))
                    FilterArmy(RealmState.FarmerUnit,false);
            }
            cursor+=onLeft?4:-4;
            int shown=0;
            float limit=onLeft ? (_worldSelectedPawns.Count>0 ? W-DockArea.width-24 : W-254) : (_worldSelectedPawns.Count>0 ? DockArea.width+24 : 254);
            for(int g=1;g<=RealmState.MaxCommandGroups && shown<5;g++)
            {
                int count=0;
                bool fighting=false, moving=false;
                WorldPawn lead=null;
                foreach(var p in _realm.Pawns)
                {
                    if(p.Kind!=WorldPawnKind.Army || p.CommandGroup!=g || p.Detached || _realm.PawnSoldiers(p)<=0) continue;
                    count++; lead??=p;
                    if(p.Order==WorldPawnOrder.Attack || p.ChaseSide>=0 || p.TargetBuilding>=0) fighting=true;
                    else if(p.Order==WorldPawnOrder.Move) moving=true;
                }
                if(count==0) continue;
                float bw=65;
                if(onLeft ? cursor+bw>limit : cursor-bw<limit) break;
                Step(bw, out float bx);
                bool active=lead!=null && _worldSelectedPawns.Contains(lead.Id);
                BlockHud(new Rect(bx,baseY,bw,40));
                if(JewelButton(bx,baseY,bw,40,$"{g}队·{count}",active:fighting && !active,selected:active))
                {
                    bool jump=DoubleWorldTap(g,2);
                    ClearWorldSelection();
                    foreach(var p in _realm.Pawns)
                        if(p.Kind==WorldPawnKind.Army && p.CommandGroup==g && !p.Detached && _realm.PawnSoldiers(p)>0) _worldSelectedPawns.Add(p.Id);
                    if(lead!=null)
                    {
                        _worldPawn=lead.Id;
                        if(jump)
                        {
                            FocusWorldPoint(_worldView.PreviewFoot(_worldView.DisplayedPawn(lead)));
                        }
                        WorldAck("select");
                    }
                }
                // Status dot on top-right corner of group chip: red=fighting, blue=marching, jade=idle
                Color32 dot=fighting ? new Color32(252,78,62,255) : moving ? new Color32(106,196,252,255) : new Color32(104,234,174,255);
                ChibiTheme.Fill(new Rect(bx+bw-10,baseY+3,7,7),dot,3.5f);
                shown++;
            }
        }

        private void KiteRetreatSelected()
        {
            if(_worldSelectedPawns.Count==0 || _worldView==null) return;
            var center=Vector2.zero;
            var threat=Vector2.zero;
            int count=0, threats=0;
            foreach(int id in _worldSelectedPawns)
            {
                var p=_realm.Pawn(id);
                if(p==null || p.Kind!=WorldPawnKind.Army) continue;
                _realm.PawnPosition(p,_realm.Time,out float px,out float py);
                center+=new Vector2(px,py); count++;
                if(p.ChaseSide>=0)
                {
                    var job=_realm.Jobs.Find(j=>j.Side==p.ChaseSide&&j.From==p.ChaseFrom&&j.To==p.ChaseTo&&(j.Kind=="move"||j.Kind=="aid")&&j.Number>0);
                    if(job!=null){ _realm.FieldPosition(job,_realm.Time,out float tx,out float ty); threat+=new Vector2(tx,ty); threats++; }
                }
                else if(p.TargetPower>=0 && p.TargetPower<_realm.Powers.Count && p.TargetBuilding>=0)
                {
                    var tb=_realm.Powers[p.TargetPower].Town?.Find(q=>q.Id==p.TargetBuilding&&q.Health>0);
                    if(tb!=null){ threat+=new Vector2(tb.X,tb.Y); threats++; }
                }
            }
            if(count==0) return;
            center/=count;
            Vector2 away;
            if(threats>0)
            {
                threat/=threats;
                away=center-threat;
                if(away.sqrMagnitude<.01f) away=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY)-center;
            }
            else
            {
                away=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY)-center;
            }
            float mag=Mathf.Sqrt(away.sqrMagnitude);
            Vector2 dir=mag>.01f ? away/mag : new Vector2(0,1);
            float pull=Mathf.Clamp(5.5f, 3.5f, 7f);
            Vector2 goal=new Vector2(Mathf.Clamp(center.x+dir.x*pull,2,_realm.Width-2),Mathf.Clamp(center.y+dir.y*pull,2,_realm.WorldHeight-2));
            _attackMoveMode=false;
            foreach(int id in _worldSelectedPawns) _realm.SetPawnAttackMove(id,false);
            SendWorldParty(goal);
            _notice="战术拉扯 · 后撤重整阵位";
        }

        private void DrawRangeRings()
        {
            if(Event.current.type!=EventType.Repaint || _worldView==null || AtWorldOverview) return;
            void Ring(Vector2 mapPos,float radiusCells,Color32 col,int segments=28)
            {
                float rPx=radiusCells*_cellSize;
                if(rPx<12f || rPx>W*1.3f) return;
                var c=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(mapPos)-_atlasCenter,_cellSize);
                if(c.x+rPx<0 || c.x-rPx>W || c.y+rPx<60 || c.y-rPx>H) return;
                float ry=rPx*.68f;
                for(int s=0;s<segments;s++)
                {
                    float a=s*(Mathf.PI*2f/segments);
                    float px=c.x+Mathf.Cos(a)*rPx;
                    float py=c.y+Mathf.Sin(a)*ry;
                    if(px<4||px>W-4||py<64||py>H-6) continue;
                    ChibiTheme.Fill(new Rect(px-2.5f,py-2.5f,5f,5f),col,2.5f);
                }
            }
            // 1. Placing or selected Watchtower (8-cell fire ring + 16-cell warning ring) or Clinic (6-cell heal ring)
            if(_placingCapital)
            {
                if(_worldBlueprint=="tower")
                {
                    Ring(_candidate,8f,new Color32(236,112,74,215),32);
                    Ring(_candidate,16f,new Color32(242,196,92,140),44);
                }
                else if(_worldBlueprint=="clinic")
                    Ring(_candidate,6f,new Color32(84,218,168,200),28);
            }
            else if(_worldBuilding>=0)
            {
                var b=_realm.Buildings.Find(q=>q.Id==_worldBuilding);
                if(b!=null)
                {
                    if(b.Kind=="tower")
                    {
                        Ring(new Vector2(b.X,b.Y),8f,new Color32(236,112,74,200),32);
                        Ring(new Vector2(b.X,b.Y),16f,new Color32(242,196,92,125),44);
                    }
                    else if(b.Kind=="clinic")
                        Ring(new Vector2(b.X,b.Y),6f,new Color32(84,218,168,185),28);
                }
            }
            // 2. Selected ranged / healer squads show crisp celadon range ring around group centroid
            if(_worldSelectedPawns.Count>0)
            {
                Vector2 bowSum=Vector2.zero, brkSum=Vector2.zero, medSum=Vector2.zero;
                int bowN=0, brkN=0, medN=0;
                foreach(int id in _worldSelectedPawns)
                {
                    var p=_realm.Pawn(id);
                    if(p==null || p.Kind!=WorldPawnKind.Army) continue;
                    var location=_worldView.DisplayedPawn(p);
                    float px=location.x,py=location.y;
                    if(p.Troop=="bow"){ bowSum+=new Vector2(px,py); bowN++; }
                    else if(p.Troop=="breaker"){ brkSum+=new Vector2(px,py); brkN++; }
                    else if(p.Troop=="medic"){ medSum+=new Vector2(px,py); medN++; }
                }
                if(bowN>0) Ring(bowSum/bowN,7.5f,new Color32(94,224,186,205),32);
                if(brkN>0) Ring(brkSum/brkN,11.5f,new Color32(248,182,78,195),36);
                if(medN>0) Ring(medSum/medN,4.8f,new Color32(118,244,172,195),24);
            }
        }

        private void DrawHealthBars()
        {
            if(Event.current.type!=EventType.Repaint || _worldView==null || AtWorldOverview) return;
            void Bar(Vector2 pos,float w,float h,float ratio,Color32 fill)
            {
                if(pos.x<10||pos.x>W-10||pos.y<68||pos.y>H-10) return;
                float x=pos.x-w*.5f, y=pos.y-h*.5f;
                ChibiTheme.Fill(new Rect(x-1,y-1,w+2,h+2),new Color32(34,24,18,215),2);
                ChibiTheme.Fill(new Rect(x,y,w,h),new Color32(62,48,40,190),1.5f);
                float fw=Mathf.Clamp01(ratio)*w;
                if(fw>0.5f) ChibiTheme.Fill(new Rect(x,y,fw,h),fill,1.5f);
            }
            // Each soldier is either present or lost. There is no continuous
            // health value. The actual model and its selection ring suffice.
            // 2. Player buildings (damaged or selected)
            if(_realm.Buildings!=null)
            {
                foreach(var b in _realm.Buildings)
                {
                    if(!b.Ready || b.Health<=0) continue;
                    if(b.Health>=100 && b.Id!=_worldBuilding) continue;
                    var sp=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(new Vector2(b.X,b.Y))-_atlasCenter,_cellSize);
                    float ratio=b.Health/100f;
                    Color32 col=ratio>0.6f?new Color32(92,232,148,240):ratio>0.3f?new Color32(252,196,72,240):new Color32(238,84,72,245);
                    Bar(new Vector2(sp.x,sp.y-24f),36f,5f,ratio,col);
                }
            }
            // 3. Visible neutral & enemy sites with garrison
            foreach(var c in _realm.Cells)
            {
                if(c.Owner==_realm.Player || c.Garrison<=0 || !c.Visible || c.Site==WorldSite.Clearing) continue;
                var sp=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(new Vector2(c.X,c.Y))-_atlasCenter,_cellSize);
                float maxG=Math.Max(4f,c.Level*5f);
                Color32 col=c.Owner<0?new Color32(248,186,74,235):new Color32(238,82,72,240);
                Bar(new Vector2(sp.x,sp.y-28f),40f,5f,Math.Min(1f,c.Garrison/maxG),col);
            }
            // 3b. Visible enemy buildings (damaged or targeted by selected soldiers, viewport pre-culled)
            float bCull=Mathf.Max(90f,(W+H)/Mathf.Max(1f,_cellSize));
            for(int pi=0;pi<_realm.Powers.Count;pi++)
            {
                var f=_realm.Powers[pi];
                if(pi==_realm.Player || !f.Active || f.Town==null || !_worldView.InSight(f.Capital)) continue;
                if(Mathf.Abs(f.HomeX-_atlasCenter.x)>bCull+40f || Mathf.Abs(f.HomeY-_atlasCenter.y)>bCull+40f) continue;
                foreach(var b in f.Town)
                {
                    if(!b.Ready || b.Health<=0 || b.Kind=="base") continue;
                    if(Mathf.Abs(b.X-_atlasCenter.x)>bCull || Mathf.Abs(b.Y-_atlasCenter.y)>bCull) continue;
                    bool targeted=_worldSelectedPawns.Exists(id=>{var p=_realm.Pawn(id);return p!=null&&p.TargetPower==pi&&p.TargetBuilding==b.Id;});
                    if(b.Health>=100 && !targeted) continue;
                    var sp=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(new Vector2(b.X,b.Y))-_atlasCenter,_cellSize);
                    Bar(new Vector2(sp.x,sp.y-24f),34f,5f,b.Health/100f,new Color32(242,84,72,245));
                }
            }
            // Only label a visible enemy column, once, above its rendered
            // front. A count is meaningful even if the column has >15 units.
            _worldView.DrawMarchCounts();
        }

        private void DrawCommandLines()
        {
            if(Event.current.type!=EventType.Repaint || _worldView==null || AtWorldOverview || _worldSelectedPawns.Count==0) return;
            for(int i=0;i<_worldSelectedPawns.Count && i<24;i++)
            {
                var p=_realm.Pawn(_worldSelectedPawns[i]);
                if(p==null || p.Kind!=WorldPawnKind.Army) continue;
                if(p.Order!=WorldPawnOrder.Move && p.Order!=WorldPawnOrder.Attack && p.TargetBuilding<0) continue;
                var from=_worldView.DisplayedPawn(p);
                float tx=p.ToX, ty=p.ToY;
                bool chasing=false;
                if(p.TargetPower>=0 && p.TargetPower<_realm.Powers.Count && p.TargetBuilding>=0)
                {
                    var tb=_realm.Powers[p.TargetPower].Town?.Find(q=>q.Id==p.TargetBuilding&&q.Health>0);
                    if(tb!=null){ tx=tb.X; ty=tb.Y; chasing=true; }
                }
                else if(p.ChaseSide>=0)
                {
                    var job=_realm.Jobs.Find(j=>j.Side==p.ChaseSide&&j.From==p.ChaseFrom&&j.To==p.ChaseTo&&(j.Kind=="move"||j.Kind=="aid")&&j.Number>0);
                    if(job!=null){ var contact=_worldView.DisplayedMarch(job);tx=contact.x;ty=contact.y;chasing=true; }
                }
                var a=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(from)-_atlasCenter,_cellSize);
                var b=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(new Vector2(tx,ty))-_atlasCenter,_cellSize);
                Color32 col=(p.Order==WorldPawnOrder.Attack||chasing)?new Color32(226,64,48,230):p.AttackMove?new Color32(246,162,56,225):new Color32(78,214,162,215);
                // The close-up already draws the walkable route on the
                // ground. Never overlay a second straight path through a
                // building, an enemy formation or an obstacle.
                for(int k=1;!_worldView.HasGroundRoute && k<=7;k++)
                {
                    var pt=Vector2.Lerp(a,b,k/7f);
                    if(pt.x<6||pt.x>W-6||pt.y<64||pt.y>H-8) continue;
                    float sz=k==7?8.5f:4.2f;
                    ChibiTheme.Fill(new Rect(pt.x-sz*.5f,pt.y-sz*.5f,sz,sz),col,sz*.5f);
                }
                // Sharp 4-tick Vermilion Focus-Fire Crosshair on locked enemy targets
                if((chasing || p.Order==WorldPawnOrder.Attack) && b.x>16 && b.x<W-16 && b.y>72 && b.y<H-16)
                {
                    var red=new Color32(224,54,38,235);
                    var cream=new Color32(255,244,218,220);
                    ChibiTheme.Fill(new Rect(b.x-15,b.y-15,30,30),new Color32(224,54,38,68),15);
                    ChibiTheme.Fill(new Rect(b.x-18,b.y-1.5f,10,3),red,1.5f);
                    ChibiTheme.Fill(new Rect(b.x+8,b.y-1.5f,10,3),red,1.5f);
                    ChibiTheme.Fill(new Rect(b.x-1.5f,b.y-18,3,10),red,1.5f);
                    ChibiTheme.Fill(new Rect(b.x-1.5f,b.y+8,3,10),red,1.5f);
                    ChibiTheme.Fill(new Rect(b.x-3,b.y-3,6,6),cream,3);
                }
            }
        }

        // Keep the note next to the active dock, including its rotation and
        // mixed-unit rows. At rest leave the bottom strip to quick groups.
        private Rect WorldNote(float width)
        {
            var dock=DockArea;
            width=Mathf.Min(width,W-dock.width-40);
            float x=LeftHanded ? dock.xMax+12 : dock.x-12-width;
            float bottom=_placingCapital?16:62;
            return new Rect(x,H-bottom-46,width,46);
        }

        private void DrawSiteIntelCard()
        {
            if(_economyDetail || _realm.Stewardship&&!StrategicView)return; // The district drawer already quotes this site.
            if(_placingCapital || _worldBuildOpen || _panelId>=-1 || _ordersOpen || _planning || AtWorldOverview) return;
            if(!_worldSiteSelected || _land<0 || _land>=_realm.Cells.Count || _worldSelectedPawns.Count==0) return;
            var c=_realm.Cells[_land];
            if(c.Owner==_realm.Player || !c.Known) return;
            var card=WorldNote(_realm.Stewardship?550:440);
            BlockHud(card);
            ChibiTheme.ResourcePlate(card);
            if(!c.Visible || _worldView!=null&&!_worldView.InSight(c.Id))
            {
                Label(new Rect(card.x+12,card.y,card.width-24,card.height),$"{c.Name} · 敌情未知，请派斥候或部队靠近侦察",13,ChibiTheme.Porcelain,TextAnchor.MiddleCenter,true,true);
                return;
            }
            if(_realm.Stewardship)
            {
                ReadDistrict(c);
                string plan=c.Capital?"主城 · 留意救援":_prospect.Distance<0?"占后无通路":
                    _prospect.Restored>0?$"可复通 {_prospect.Restored} 处":
                    $"两分钟需存粮 {_prospect.ExtraFood} 钱 {_prospect.ExtraCoin}";
                string loot=c.Capital||c.Looted||c.Site==WorldSite.Clearing?"":" · 首夺 "+CompactStock(_realm.CampaignReward(c.Site));
                ResourceText(Inset(card,8),$"{c.Name} · 守军 {c.Garrison} · {plan}{loot}",14,ChibiTheme.Porcelain);
                return;
            }
            int myForce=_worldSelectedPawns.Count;
            string odds=c.Garrison<=0?"无守军":myForce*3>=c.Garrison*4?"优势":myForce*4>=c.Garrison*3?"均势":"劣势";
            string reward=c.Looted||c.Site==WorldSite.Clearing?"无首夺奖":"首夺 "+CompactStock(_realm.CampaignReward(c.Site));
            Label(new Rect(card.x+12,card.y,card.width-24,card.height),$"{c.Name} · 守军 {c.Garrison} · {odds} · {reward}",13,ChibiTheme.Porcelain,TextAnchor.MiddleCenter,true,true);
        }

        private void UpdateBuildAndWorldEvents()
        {
            if(_realm.WatchWorld || _worldView==null) return;
            int ready=0;
            WorldBuilding latest=null;
            foreach(var b in _realm.Buildings) if(b.Ready){ ready++; latest=b; }
            if(_knownReadyCount>=0 && ready>_knownReadyCount && latest!=null)
            {
                _worldView.PushRipple(new Vector2(latest.X,latest.Y),new Color32(255,214,76,255));
                _worldView.PushRipple(new Vector2(latest.X+0.4f,latest.Y+0.4f),new Color32(255,244,176,255));
            }
            _knownReadyCount=ready;
            if(_knownTownTier>=0 && _realm.Local.Tier>_knownTownTier)
            {
                var home=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY);
                _worldView.PushRipple(home,new Color32(255,214,76,255));
                _notice=$"盛世晋升 · {_realm.Local.Name} 升至 {_realm.Local.Tier} 级！";
            }
            _knownTownTier=_realm.Local.Tier;
            // Dynamic Three Kingdoms chronicle ticker every 360 simulated seconds.
            if(_realm.Time>=_nextChronicleAt)
            {
                _nextChronicleAt=_realm.Time+360;
                if(_realm.Clashes.Count>_lastClashSeen)
                {
                    var c=_realm.Clashes[_realm.Clashes.Count-1];
                    _lastClashSeen=_realm.Clashes.Count;
                    if(c.Site>=0 && c.Site<_realm.Cells.Count && c.Side>=0 && c.Side<_realm.Powers.Count)
                        _notice=$"天下大势 · {_realm.Powers[c.Side].Name} {(c.Owner==c.Side?"攻克":"激战")} {_realm.Cells[c.Site].Name}";
                }
            }
        }

        // Empty selection = world actions. A selection replaces this entire
        // dock, so the new controls never float over the selected object.
        private Rect ActivityBar => new Rect(LeftHanded?12:W-240,H-74,228,62);
        private void DrawThumbShortcuts()
        {
            if(_placingCapital || _worldBuildOpen || _ordersOpen || _planning || AtWorldOverview ||
               _worldSiteSelected || _worldBuilding>=0 || _worldSelectedPawns.Count>0 || _rallyFacilities!=null)return;
            Rect r=ActivityBar;
            if(_selectedAssault!=null)
            {
                var job=_selectedAssault;
                var site=_realm.Cells[job.To];
                BlockHud(r);
                ChibiTheme.Toolbar(r);
                var head=new Rect(r.x+4,r.y+4,r.width-58,54);
                var close=new Rect(r.xMax-52,r.y+4,48,54);
                bool focus=ChibiTheme.Tap(head,true,out bool held);
                bool dismiss=ChibiTheme.Tap(close,true,out bool down);
                if(held)ChibiTheme.Fill(head,ChibiTheme.Mint,10);
                if(down)ChibiTheme.Fill(close,ChibiTheme.Mint,10);
                ChibiTheme.Mark(new Rect(head.x+6,head.y+(held?14:12),30,30),UiMark.Swords);
                ResourceText(new Rect(head.x+41,head.y+2,head.width-42,24),site.Name+" · 交战中",15,PineText,true);
                ResourceText(new Rect(head.x+41,head.y+26,head.width-42,23),$"我军 {job.Number} · 守军 {site.Garrison}",14,ChibiTheme.Muted,true);
                ChibiTheme.Fill(new Rect(close.x-2,close.y+11,1,32),ChibiTheme.Rule,0);
                ChibiTheme.Mark(new Rect(close.x+11,close.y+(down?16:14),26,26),UiMark.Close);
                if(dismiss){ClearWorldSelection();MenuCue("close");}
                else if(focus)
                {
                    _cellSize=Mathf.Max(_cellSize,Mathf.Min(_worldFrame.width,_worldFrame.height)/32f);
                    WorldFocus=WorldPoint(site);
                    ClampAtlas();
                    MenuCue("tap");
                }
                return;
            }
            if(!_realm.Local.Founded)
            {
                var baseSite=_realm.Buildings.Find(b=>b.Kind=="base");
                if(baseSite!=null)return;
                var build=new Rect(LeftHanded?r.x:r.xMax-160,r.y+6,160,56);
                BlockHud(build);
                if(JewelButton(build.x,build.y,build.width,build.height,"建造主城",true,icon:(int)UiMark.Home))
                    ChooseWorldBlueprint("base");
                return;
            }
            BlockHud(r);
            ChibiTheme.Toolbar(r);
            Rect Item(int i) => new Rect(r.x+4+(LeftHanded?2-i:i)*73,r.y+3,73,56);
            if(ActionItem(Item(0),"清障",UiMark.Clear,stacked:true))
            {
                if(_realm.CanOpenLand) ChooseWorldBlueprint("clear");
                else _notice="当前没有可清理的障碍";
            }
            if(ActionItem(Item(1),"编队",UiMark.Party,stacked:true))
            {
                if(StrategicView)WorldHome();
                _groups=true;
            }
            if(ActionItem(Item(2),"建造",UiMark.Hammer,stacked:true)){if(StrategicView)WorldHome();OpenWorldBuild();}
        }

        void OpenCapitalUpgrade()
        {
            EmpireClose();
            InspectLand(_realm.Local.Capital);
            _worldSiteSelected=true;
            _panelId=-1;
            _detailStep=DetailStep.Upgrade;
        }
        private void DrawQuickAlerts()
        {
            if(_placingCapital || _worldBuildOpen || _panelId>=-1 || _ordersOpen || _planning) return;
            float y=ShowNorth?124:68, x=W-148;
            if(_alertsEnabled && _realm.AlertUntil>_realm.Time && _realm.AlertUntil!=_dismissedAlert)
            {
                float ax=W-250;
                BlockHud(new Rect(ax,y,240,40));
                if(JewelButton(ax,y,168,40,$"来袭 {_realm.AlertCount} 人 · 定位",true))LocateThreat();
                if(JewelButton(ax+174,y,66,40,"忽略"))_dismissedAlert=_realm.AlertUntil;
                y+=46;
            }
            if(_realm.Stewardship && !_worldSiteSelected && !_economyDetail && _realm.Local.Founded)
            {
                var z=CurrentBooks();
                if((uint)z.CutSite<_realm.Cells.Count && _realm.Cells[z.CutSite].Owner==_realm.Player)
                {
                    BlockHud(new Rect(x,y,138,36));
                    if(JewelButton(x,y,138,36,$"断供 {z.Isolated} · 定位",warm:true))
                    {
                        OpenDomain(_realm.Cells[z.CutSite]);return;
                    }
                    y+=42;
                }
                // Give an actual interruption priority. Show at most one
                // economy shortcut, even if both supplies run out together.
                else if(!_radarOpen && !_layerMenu)
                {
                    bool grain=_missed.Food>=0 && (_missed.Coin<0 || _missed.Food<=_missed.Coin);
                    int due=grain?_missed.Food:_missed.Coin;
                    if(due>=0 && due<=60)
                    {
                        BlockHud(new Rect(x,y,138,36));
                        if(JewelButton(x,y,138,36,PaymentRisk(grain,due)+" · 账本",warm:true))
                        {
                            _ledgerOpen=_economyDetail=true;
                            if(_worldView!=null)_worldView.Highlight=-1;
                            return;
                        }
                        y+=42;
                    }
                }
            }
            // Keep threat and supply actions in combat. The optional objective
            // and upgrade would cover the cancel or formation row on short screens.
            if(_worldSelectedPawns.Count!=0 || _selectedAssault!=null || y>(ShowNorth?124:68))return;
            // Opening 3-minute objective: highlight nearest unlooted neutral site to encourage early skirmish.
            if(_realm.Time<180 && _realm.Local.Founded)
            {
                int ownedCount=0;
                Province bestTarget=null;
                int bestDist=int.MaxValue;
                foreach(var c in _realm.Cells)
                {
                    if(c.Owner==_realm.Player){ ownedCount++; continue; }
                    if(c.Owner>=0 || c.Site==WorldSite.Clearing || c.Looted || _worldView!=null&&!_worldView.InSight(c.Id)) continue;
                    int d=(c.X-_realm.Local.HomeX)*(c.X-_realm.Local.HomeX)+(c.Y-_realm.Local.HomeY)*(c.Y-_realm.Local.HomeY);
                    if(d<bestDist){ bestDist=d; bestTarget=c; }
                }
                if(ownedCount<=1 && bestTarget!=null)
                {
                    // This optional goal is not an incoming attack. Keep the
                    // warning colour for actual threats and shortages.
                    var goal=new Rect(W-158,y,148,40);
                    BlockHud(goal);
                    ChibiTheme.Toolbar(goal);
                    if(ActionItem(goal,"首夺 "+bestTarget.Name,UiMark.Flag))
                    {
                        ClearWorldSelection();_land=bestTarget.Id;_worldSiteSelected=true;
                        FocusWorldPoint(WorldPoint(bestTarget));
                    }
                    return;
                }
            }
            int tier=_realm.Local.Tier;
            if(_realm.Time>=60 && _realm.Local.Founded && tier<_realm.MaxTownTier && _realm.Local.Coins>=RealmState.UpgradePrice(tier))
            {
                var upgrade=new Rect(W-137,y,127,40);
                BlockHud(upgrade);
                ChibiTheme.Toolbar(upgrade);
                if(ActionItem(upgrade,"主城升级",UiMark.Home))
                {
                    OpenCapitalUpgrade();
                }
            }
        }

        private void DrawContextualHint()
        {
            if(!TutorialEnabled || _hintDismissed || _panelId>=-1 || _worldBuildOpen || _ordersOpen || _economyDetail || _radarOpen) return;
            if(_worldSiteSelected || _wheel || _planning || _peekScale>0 || StrategicView) return;
            string hint=null;
            // Unit guidance is inside the command tray, clear of the troops.
            if(_hintStage<=1 && _placingCapital)
                hint=RealmState.IsClearing(_worldBlueprint)?"点选草木或散石，再确认开垦":
                    _buildRotating?"拖动金色箭头或滑杆调朝向，收起后保留角度":
                    "点地面或拖动建筑选址，点「旋转」调整朝向";
            else if(_hintStage==2 && (_realm.Stewardship?CurrentBooks().BalanceFood:_realm.EstimateDailyGrainNet(_realm.Player))<0)
                hint="粮食入不敷出。可增建农田、恢复粮道或调回远征军";
            if(hint==null) return;
            var bar=WorldNote(500);
            BlockHud(bar);
            ChibiTheme.ResourcePlate(bar);
            ResourceText(new Rect(bar.x+12,bar.y,bar.width-100,bar.height),hint,15,ChibiTheme.Porcelain,true);
            if(JewelButton(bar.xMax-80,bar.y+4,72,38,"知道了") || ChibiTheme.Tap(bar,true,out _))
            {
                _hintStage=_placingCapital?2:_hintStage+1;
                if(_hintStage>2) _hintDismissed=true;
                CancelAtlasInput();
            }
        }

        private Vector2 WatchMarchPoint(RealmJob job)
        {
            _realm.FieldPosition(job,_realm.Time+_accumulator,out float x,out float y);
            var position=new Vector2(x,y);
            return _worldView!=null ? _worldView.WatchFoot(position,out _) : MapBearing.Forward(position);
        }

        private void WatchNextConflict()
        {
            int count=_realm.Jobs.Count;
            for(int i=0;i<count;i++)
            {
                int index=(_marchIndex+i)%count;
                var j=_realm.Jobs[index];
                if(j.Kind!="move" || _realm.Cells[j.To].Owner==j.Side) continue;
                _marchIndex=index+1;
                _land=j.To;
                // A road may curve around water, or a column may have just
                // started a long leg. Frame the marching models, not the chord.
                FocusWorldPoint(WatchMarchPoint(j));
                if(_watchFollow)_following=j;
                _notice=$"{_realm.Powers[j.Side].Name} · {j.Number} 队进攻{_realm.Cells[j.To].Name}";
                return;
            }
            if(_realm.Clashes.Count==0) { _notice="各地正在发展，暂无交战"; return; }
            var fight=_realm.Clashes[_realm.Clashes.Count-1];
            _land=fight.Site;
            var site=_realm.Cells[_land];
            FocusWorldPoint(WorldPoint(site));
            _notice=$"最近战报 · {_realm.Powers[fight.Side].Name}攻{site.Name}   {fight.Sent} 对 {fight.Defenders}   "+
                (fight.Owner==fight.Side ? "攻下" : "守住")+$" · 余 {fight.Remaining}";
        }

        Vector2 MarchScreen(Vector2 point) =>
            _worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(point)-_atlasCenter,_cellSize);

        // Reproject the cached route as the player pans or rotates. Carry the
        // spacing across corners, so short segments never crowd the trail.
        void DrawMarchTrail(float[] path,ref int remaining)
        {
            if(path==null || path.Length<4 || remaining<=0)return;
            var a=MarchScreen(new Vector2(path[0],path[1]));
            float next=12;
            for(int i=2;i<path.Length && remaining>0;i+=2)
            {
                var b=MarchScreen(new Vector2(path[i],path[i+1]));
                float d=Vector2.Distance(a,b);
                if(d>.01f)
                {
                    if(Math.Max(a.x,b.x)<4 || Math.Min(a.x,b.x)>W-4 ||
                       Math.Max(a.y,b.y)<66 || Math.Min(a.y,b.y)>H-4)
                        next=(next-d)%14;
                    else
                    {
                        for(;next<d && remaining>0;next+=14)
                        {
                            var p=a+(b-a)*(next/d);
                            if(p.x<4||p.x>W-4||p.y<66||p.y>H-4 || (ShowNorth && NorthButton.Contains(p)))continue;
                            ChibiTheme.Fill(new Rect(p.x-4,p.y-4,8,8),ChibiTheme.Pine,4);
                            ChibiTheme.Fill(new Rect(p.x-2,p.y-2,4,4),ChibiTheme.Porcelain,2);
                            remaining--;
                        }
                        next-=d;
                    }
                    if(next<0)next+=14;
                }
                a=b;
            }
        }

        void DrawMarchPlan()
        {
            int activeMarks=PreviewMarch(_worldPawn,out int blocked,out string sequence);
            if(Event.current.type==EventType.Repaint)
            {
                int dots=192;
                for(int i=0;i<_marchPlan.Count && (blocked==0 || i+1<blocked);i++)
                    if((activeMarks&(1<<i))!=0)DrawMarchTrail(_marchPlan[i].Preview,ref dots);
            }
            for(int i=0;i<_marchPlan.Count;i++){
                var mark=_marchPlan[i];
                bool mine=(activeMarks&(1<<i))!=0;
                var v=MarchScreen(mine?mark.PreviewGoal:mark.Center);
                if(v.x<18||v.x>W-18||v.y<83||v.y>H-18)continue;
                if(ShowNorth && NorthButton.Overlaps(new Rect(v.x-18,v.y-18,36,36)))continue;
                float r=mine?16:13;
                var badge=new Rect(v.x-r,v.y-r,2*r,2*r);
                if(mine)ChibiTheme.Fill(new Rect(v.x-r-2,v.y-r-2,2*r+4,2*r+4),ChibiTheme.Porcelain,r+2);
                ChibiTheme.Fill(badge,i+1==blocked?ChibiTheme.Danger:mine?ChibiTheme.Pine:ChibiTheme.Porcelain,r);
                Label(badge,(i+1).ToString(),mine?18:15,mine?ChibiTheme.Porcelain:ChibiTheme.Muted,TextAnchor.MiddleCenter);
            }
            int selected=_worldSelectedPawns.Count;
            string status=$"暂停   ·   已选 {selected} 人   ·   路标 {_marchPlan.Count}/8";
            string tip=!string.IsNullOrEmpty(_notice)?_notice:selected==0?"选士兵或编队，再点地面":
                blocked!=0?$"路标 {blocked} 受阻，请撤回调整":
                activeMarks!=0?(selected>1?"领队路线   ":"行军路线   ")+sequence:
                _marchPlan.Count>0 && _marchPlan.Count<8?"当前未布令，点地面加路标":
                _marchPlan.Count==8?"已满，撤一步可更改":"点地面添加路标";
            float width=Mathf.Min(556,W-336);
            var header=new Rect(LeftHanded?W-width-12:12,10,width,50);
            ChibiTheme.Toolbar(header);
            ResourceText(new Rect(header.x+8,header.y,224,50),status,16,ChibiTheme.Pine);
            ChibiTheme.Fill(new Rect(header.x+237,header.y+11,1,28),ChibiTheme.Rule,0);
            ResourceText(new Rect(header.x+245,header.y+2,width-254,46),tip,15,ChibiTheme.Ink);

            float X(int i)=>LeftHanded?12+i*102:W-108-i*102;
            if(JewelButton(X(0),10,96,50,"执行",true,_marchPlan.Count==0))
            {
                string error=CommitPlan();
                if(error==""){WorldAck("move",_marchPlan[0].Ids);LeavePlan();Paused=false;_notice="开始按计划行军";AutoSave();return;}
                _notice=error;
            }
            if(JewelButton(X(1),10,96,50,"撤一步",false,_marchPlan.Count==0))UndoMark();
            if(JewelButton(X(2),10,96,50,"放弃")){LeavePlan();return;}

            // Use the same side as normal army selection. Preserve the real
            // number of every occupied group, including sparse slots like 10.
            ReadWorldCards();
            int groups=0,total=0;
            for(int i=1;i<=RealmState.MaxCommandGroups;i++)if(_worldCounts[i]>0)groups++;
            foreach(var pawn in _realm.Pawns)
                if(pawn.Kind==WorldPawnKind.Army && _realm.PawnSoldiers(pawn)>0)total++;
            if(total==0)return;
            float pitch=Mathf.Min(88,(W-32-88)/Mathf.Max(1,groups));
            float span=88+groups*pitch;
            var tray=new Rect(LeftHanded?W-span-12:12,H-66,span,56);
            BlockHud(tray);
            ChibiTheme.Toolbar(tray);
            float start=LeftHanded?tray.xMax-84:tray.x+4;
            if(ActionItem(new Rect(start,tray.y+4,80,48),"全军",UiMark.Army,selected==total))
            {FilterArmy(RealmState.FarmerUnit,false);return;}
            int index=0;
            for(int i=1;i<=RealmState.MaxCommandGroups;i++)
            {
                if(_worldCounts[i]==0)continue;
                float x=LeftHanded?start-(index+1)*pitch:start+80+index*pitch;
                var button=new Rect(x+1,tray.y+4,pitch-2,48);
                bool active=selected==_worldCounts[i] && selected==_worldHighlights[i];
                if(ActionItem(button,i+" 队",UiMark.None,active))
                {PickWorldGroup(i);return;}
                index++;
            }
        }

        private void DrawWorldHud()
        {
            if(!_worldSiteSelected||_land!=_confirmDistrict||_manualOutcome||_worldBuildOpen||_worldBuilding>=0)
                _confirmDistrict=-1;
            if(!_worldSiteSelected||_land!=_levySite||_manualOutcome||_worldBuildOpen||_worldBuilding>=0)
                _levySite=-1;
            var safe=ScreenLayout.Current;
            float scale=ScreenLayout.MenuScale(safe);
            var view=ScreenLayout.WorldViewport(safe,scale,Screen.width,Screen.height);
            ResizeAtlas(view);
            if (_viewingRealm!=_realm)
            {
                _economyDetail=_radarOpen=_layerMenu=false;ReleaseWorldView(); _viewingRealm=_realm; _returnScale=0;
                _realm.EnableEmpire();
                if(!_realm.AllAI && !_realm.LinkedWorld) _realm.EnableDirectControl();
                ResetWorldCommands(); ClearWorldSelection();
                _following=null;_watchFollow=false;_watchDirector=false;_directorNextAt=0;_overlayBlock=default;_panelId=-99;_dismissedAlert=0;
                _knownReadyCount=-1;_knownTownTier=-1;_lastClashSeen=0;_nextChronicleAt=360;
                _watchClean=false; _marchIndex=0; _watchSideIndex=_realm.Player;
                if(_realm.LivingWorld&&_realm.Time==0&&!_realm.AllAI)
                {
                    InspectLand(_realm.Local.Capital);
                    _worldView??=new WorldAtlasView(_realm,Catalog);
                    FrameHome(_realm.Cells[_realm.Local.Capital]);
                }
                else WorldHome();
            }
            if(!_realm.AllAI) TimeScale=1;
            if(!_realm.WatchWorld) RefreshWorldRoster();
            if(_realm.WatchWorld && _watchFollow && _following!=null)
            {
                if(!_realm.Jobs.Contains(_following))_following=null;
                else WorldFocus=WatchMarchPoint(_following);
            }
            if(_planning&&(!Paused||_realm.WatchWorld))LeavePlan();
            ClampAtlas();
            DrawAtlas(view);
            DrawRangeRings();
            if(!_planning)DrawCommandLines();
            DrawHealthBars();
            if(Event.current.type==EventType.Repaint){ _overlayBlock=default; _hudBlocks.Clear(); }
            if(_manualOutcome || (!_realm.WatchWorld && !_realm.EndSeen && (!_realm.Local.Active || _realm.WonEmpire)))
            { WorldOutcome();return; }
            if(!_realm.WatchWorld && !Paused && (_groups||_formation))
            {
                if(_groups)GroupsPage();
                else DrawFormations();
                return;
            }
            if(ManagementSheet)
            {
                var building=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
                if(_queueOpen)EmpireQueue();else BuildingPage(building,0);
                return;
            }
            TerritoryControls();
            if(ShowNorth && JewelButton(NorthButton.x,NorthButton.y,NorthButton.width,NorthButton.height,"正北",icon:(int)UiMark.Compass))
            {
                CancelAtlasInput();
                TurnAtlas(-MapBearing.Degrees,_worldFrame.center-view.center);
                ClampAtlas();
            }

            if(_realm.WatchWorld)
            {
                if(_watchDirector && !Paused && Time.unscaledTime>=_directorNextAt)
                {
                    _directorNextAt=Time.unscaledTime+6f;
                    var active=_realm.Jobs.Find(j=>j.Kind=="move" && j.ContactTime>0);
                    if(active!=null && active.To>=0 && active.To<_realm.Cells.Count)
                    {
                        var site=_realm.Cells[active.To];
                        _land=site.Id;
                        FocusWorldPoint(WorldPoint(site));
                        _notice=$"追战 · {_realm.Powers[active.Side].Name} 激战 {site.Name}";
                    }
                    else if(_realm.Clashes.Count>0) WatchNextConflict();
                }
                WatchPanel();return;
            }

            if(Paused&&!IsNetworked)
            {
                if(_planning){DrawMarchPlan();return;}
                HomeCaption(new Rect(W/2-180,H*.33f,360,62),"战局已暂停",32);
                if(!IsNetworked&&_realm.Empire&&_realm.Local.Founded&&JewelButton(W/2-98,H*.33f+70,196,54,"战术布令",true)){
                    BeginPlan();return;
                }
                if(Event.current.type==EventType.Repaint)_overlayBlock=new Rect(W/2-315,H-95,630,75);
                if(JewelButton(W/2-310,H-88,196,56,"返回主城")){ClearWorldSelection();WorldHome();}
                if(JewelButton(W/2-98,H-88,196,56,"打开菜单"))ShowMenu();
                if(JewelButton(W/2+114,H-88,196,56,"继续游戏",true))Paused=false;
                return;
            }
            if(OverviewHeader)
            {
                HomeCaption(OverviewHint,"全图 · 点势力看详情，点空地定位",20);
                if(JewelButton(W-297,12,112,49,"主城",icon:(int)UiMark.Home)){ClearWorldSelection();WorldHome();return;}
                if(JewelButton(W-175,12,162,49,"返回近景"))ToggleWorldOverview();
                return;
            }
            UpdateBuildAndWorldEvents();
            // The ledger temporarily replaces lower controls. Keep the current
            // selection, blueprint, direction and training quantity on return.
            EmpireBar();
            if(!_economyDetail && _worldBuilding<0 && !_worldSiteSelected && !_worldBuildOpen && !_placingCapital)
            {
                DrawQuickAlerts();
                DrawQuickGroupStrip();
                DrawThumbShortcuts();
            }
            DrawSiteIntelCard();
            DrawContextualHint();
            float x=W-244;
            ChibiTheme.Toolbar(new Rect(x-61,8,295,52));
            if (WorldIconButton(x-59,UiMark.Map,"全图",selected:AtWorldOverview))
            {
                _economyDetail=_radarOpen=false;
                CollapseWorldOrders();
                ToggleWorldOverview();
            }
            if (WorldIconButton(x,UiMark.Home,"主城",home:true))
            {
                _economyDetail=_radarOpen=_layerMenu=false;
                EmpireClose(); WorldHome();
                if(_realm.Local.Founded) _worldSiteSelected=false;
                else
                {
                    var home=_realm.Buildings.Find(b=>b.Kind=="base");
                    if(home!=null) { _worldBuilding=home.Id;_worldSelectedBuildings.Add(home.Id); }
                    else ChooseWorldBlueprint("base");
                }
            }
            if(_peekScale>0)
            {
                Label(new Rect(W-245,72,240,38),"仅查看 · 松手返回",17,ChibiTheme.Ink,TextAnchor.MiddleCenter);
                return;
            }
            if (WorldIconButton(x+59,UiMark.Radar,"雷达",selected:_radarOpen))
            {
                _radarOpen=!_radarOpen;
                _layerMenu=_economyDetail=false;
                if(_worldView!=null)_worldView.Highlight=-1;
                CancelAtlasInput();
            }
            if(IsNetworked&&!_link.Server)ResourceText(new Rect(x+118,8,55,52),Paused?"暂停":"联机",15,Ink);
            else if (WorldIconButton(x+118,Paused?UiMark.Play:UiMark.Pause,Paused?"继续":"暂停",selected:Paused)) Paused=!Paused;
            if (WorldIconButton(x+177,UiMark.Gear,"菜单")) { ShowMenu(); return; }
            if(_radarOpen && !_economyDetail)DrawMiniRadar();
            if(_economyDetail)return;
            if (_worldBuildOpen) EmpireGrid();
            else if (!StrategicView)
            {
                if(_worldAction==WorldAction.Recruit)
                {
                    var camp=_realm.Buildings.Find(q=>q.Kind=="camp"&&q.Ready);
                    ClearWorldSelection();
                    if(camp==null)ChooseWorldBlueprint("camp");else _worldBuilding=camp.Id;
                    return;
                }
                var chosen=_realm.Buildings.Find(q=>q.Id==_worldBuilding);
                if(!_placingCapital&&(chosen!=null&&chosen.Ready||_worldSiteSelected&&_land==_realm.Local.Capital&&_realm.Local.Founded)){
                    EmpireDetails(chosen);return;
                }
                _panelId=-99;
                if(chosen!=null&&!chosen.Ready&&!_placingCapital)
                {
                    int action=Dock(RealmState.WorldBuildName(chosen.Kind)+" · "+Math.Max(0,chosen.Due-_realm.Time)+" 秒","撤销任务","收起");
                    if(action==0)EmpireResult(_realm.CancelWorldBuilding(chosen.Id),"任务已撤销");
                    if(action==1)EmpireClose();
                    return;
                }
                if(_placingCapital){ DrawPlacement();return; }
                if(_worldSiteSelected&&_land>=0){SitePage();return;}
                var pawn=_realm.Pawn(_worldPawn);
                if(pawn?.Kind==WorldPawnKind.Army && _pendingSite>=0 && !_ordersOpen && !_inlineFormations)
                {
                    var cancel=CancelSelectionArea;
                    BlockHud(cancel);
                    if(JewelButton(cancel.x,cancel.y,cancel.width,cancel.height,"取消选中"))
                    { ClearWorldSelection();return; }
                }
                if(pawn?.Kind==WorldPawnKind.Scout){ScoutPanel(pawn);return;}
                if(pawn?.Kind==WorldPawnKind.Farmer){FarmerPanel(pawn);return;}
                if(pawn?.Kind==WorldPawnKind.Army){PartyPanel(pawn);return;}
                if(_ordersOpen)DrawWorldOrders();
            }
        }
    }
}
