using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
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
        private Rect NorthButton => new Rect(W-84,76,72,42);

        private bool AtlasAccepts(Rect viewport,Vector2 point)
        {
            if (!viewport.Contains(point)) return false;
            if (!_realm.Sandbox) return true;
            if (ShowNorth && !_atlasPinch && NorthButton.Contains(point)) return false;
            if (_realm.WatchWorld)
            {
                if (_watchClean) return true;
                return point.y>53 || (point.x>170 && point.x<W-470);
            }
            if (point.x<0 || point.x>=W || point.y<70 || point.y>=H) return false;
            if (_realm.Empire && (_worldBuilding>=0||_worldSiteSelected&&_land==_realm.Local.Capital) && WorldBuildPanel.Contains(point)) return false;
            if (_worldBuildOpen || WorldControlsBlock(point)) return false;
            if(_realm.Empire&&_placingCapital&&_worldBlueprint=="wall"&&point.y>H-140)return false;
            if (StrategicView) return true;
            return !((_worldBuilding>=0 || _worldSiteSelected || _placingCapital) && WorldContext.Contains(point));
        }

        private void ClearWorldSelection()
        {
            CollapseWorldOrders();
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
            var p=_realm.Pawn(id);
            if (p==null) return;
            bool all=DoubleWorldTap(id,0);
            _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
            _realm.PawnPosition(p,_realm.Time,out float cx,out float cy);
            foreach (var q in _realm.Pawns)
            {
                _realm.PawnPosition(q,_realm.Time,out float x,out float y);
                if (q.Id==id || (all && q.Kind==p.Kind && (q.Troop??"guard")==(p.Troop??"guard") && (x-cx)*(x-cx)+(y-cy)*(y-cy)<=1600 &&
                    (_worldView?.PawnVisible(q.Id)??false))) _worldSelectedPawns.Add(q.Id);
            }
            _worldPawn=id; _worldWorker=p.Kind==WorldPawnKind.Farmer ? p.Worker : -1;
            _worldBuilding=-1; _worldSiteSelected=_worldBuildOpen=false;
            _notice="";
            SelectCue();
        }

        private bool WorldIconButton(float x,int icon,string title,bool active=false,bool selected=false,bool home=false)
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
            bool primary=active || selected;
            float y=r.y+ChibiTheme.Jewel(r,down,primary ? 1 : 0,selected:selected);
            var pic=new Rect(x+13,y+2,29,29);
            if(home||title=="建造"||title=="全图")EmpirePicture(pic,home?0:title=="全图"?20:21);
            else ChibiTheme.Icon(pic,icon);
            Label(new Rect(x,y+30,55,18),title,12,ChibiTheme.Porcelain,TextAnchor.MiddleCenter);
            if (click) SelectCue();
            return click;
        }

        private void OpenWorldBuild()
        {
            CollapseWorldOrders();
            _worldBuildOpen=!_worldBuildOpen;
            _placingCapital=false;
            CancelAtlasInput();
        }

        private void ChooseWorldBlueprint(string kind)
        {
            CollapseWorldOrders();
            _worldPawn=_worldWorker=_worldBuilding=-1;
            _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear(); _worldSiteSelected=false;
            _worldBlueprint=kind; _worldBuildOpen=false; _placingCapital=true;
            var c=_realm.Cells[_realm.Local.Capital];
            if(_realm.FreePlacement)
            {
                var focus=WorldFocus;
                if(StrategicView) FocusWorldPoint(focus);
                SetPreviewCell(_worldView?.GroundPoint(focus) ?? focus);
                // Search only around the current pointer, never jump to the spawn.
                if(RealmState.IsClearing(kind)) { _notice="点地面开垦 · 农民可单独清障";CancelAtlasInput();return; }
                int cx=(int)_candidate.x,cy=(int)_candidate.y;
                int best=int.MaxValue;
                for(int y=cy-12;y<=cy+12;y++)
                for(int x=cx-12;x<=cx+12;x++)
                {
                    int d=(x-cx)*(x-cx)+(y-cy)*(y-cy);
                    if(d>=best || !_realm.IsFreePlot(c.Id,x,y)) continue;
                    best=d;
                    _candidate=new Vector2(x,y);
                }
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
            string detail=building!=null ? building.Ready ? RealmState.WorldBuildPurpose(building.Kind) : "施工中 · "+Math.Max(0,building.Due-_realm.Time)+"秒" : _realm.Empire?RealmState.EmpireIncome(site.Site):RealmState.SiteIncome(site.Site);
            float width=recruit?166:272;
            Label(new Rect(pane.x+14,pane.y+5,width,recruit?54:29),title,16,ChibiTheme.Porcelain,TextAnchor.MiddleLeft);
            if(!recruit)
                Label(new Rect(pane.x+14,pane.y+33,width,24),detail,13,ChibiTheme.Porcelain,TextAnchor.MiddleLeft);
            else if(JewelButton(pane.xMax-122,pane.y+7,114,52,"招募 +2",active:true))
                Result(_realm.Build(_realm.Local.Capital,"raise"),"开始训练 · "+_realm.BuildCostText(_realm.Player,"raise"));
        }

        private int _watchSideIndex, _marchIndex;
        private bool _watchClean;
        private void InspectWatchPoint(Vector2 point)
        {
            if(_watchClean) { _watchClean=false; return; }
            float nearest=36f*36f/(_cellSize*_cellSize);
            Province found=null;
            foreach(var site in _realm.Cells)
            {
                if(site.Owner<0 && site.Site==WorldSite.Clearing) continue;
                float d=(WorldPoint(site)-point).sqrMagnitude;
                if(d>=nearest) continue;
                found=site; nearest=d;
            }
            if(found==null) { _land=-1; _notice=""; return; }
            _land=found.Id;
            if(found.Owner>=0) _watchSideIndex=found.Owner;
            string name=found.Owner>=0 ? _realm.Powers[found.Owner].Name : "中立";
            _notice=$"{name} · {found.Name}   驻军 {found.Garrison}   等级 {found.Level}";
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
                var a=WorldPoint(_realm.Cells[j.At]);
                var b=WorldPoint(_realm.Cells[j.Next]);
                FocusWorldPoint((a+b)*.5f);
                _cellSize=Mathf.Clamp(Mathf.Min((W-120)/(Mathf.Abs(a.x-b.x)+30),
                    (H-110)/(Mathf.Abs(a.y-b.y)+30)),WorldFit,10);
                WorldFocus=(a+b)*.5f;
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

        private void DrawWorldWatch()
        {
            if(_watchClean) return;
            if(JewelButton(8,7,86,42,_realm.AllAI ? "菜单" : "返回"))
            {
                if(_realm.AllAI) ShowMenu();
                else { _realm.WatchWorld=false; _realm.Clashes.Clear(); CancelAtlasInput(); ClearWorldSelection(); WorldHome(); }
                return;
            }
            if(JewelButton(99,7,66,42,Paused ? "继续" : "暂停",Paused)) Paused=!Paused;
            float x=W-465;
            if(_realm.AllAI && JewelButton(x,7,72,42,TimeScale+"×")) TimeScale=TimeScale==1 ? 60 : TimeScale==60 ? 180 : 1;
            if(JewelButton(x+78,7,104,42,"下一势力"))
            {
                for(int i=0;i<_realm.Powers.Count;i++)
                {
                    _watchSideIndex=(_watchSideIndex+1)%_realm.Powers.Count;
                    var f=_realm.Powers[_watchSideIndex];
                    if(!f.Active) continue;
                    _land=f.Capital;
                    FocusWorldPoint(WorldPoint(_realm.Cells[_land]));
                    _notice=$"{f.Name}   粮 {f.Food}   铜钱 {f.Coins}   驻军 {_realm.Cells[_land].Garrison}";
                    break;
                }
            }
            if(JewelButton(x+188,7,110,42,"查看战况",true)) WatchNextConflict();
            if(JewelButton(x+304,7,76,42,AtWorldOverview ? "近景" : "全图")) ToggleWorldOverview();
            if(JewelButton(x+386,7,70,42,"净屏")) { _watchClean=true; _notice=""; }
            HomeCaption(new Rect(170,7,x-175,42),$"第 {_realm.Time/86400+1} 日  {_realm.Time/3600%24:00}:{_realm.Time/60%60:00}",16);
        }

        private void DrawWorldHud()
        {
            var safe=ScreenLayout.Current;
            float scale=ScreenLayout.MenuScale(safe);
            var view=ScreenLayout.WorldViewport(safe,scale,Screen.width,Screen.height);
            ResizeAtlas(view);
            if (_viewingRealm!=_realm)
            {
                ReleaseWorldView(); _viewingRealm=_realm; _returnScale=0;
                _realm.EnableEmpire();
                if(!_realm.AllAI) _realm.EnableDirectControl();
                ResetWorldCommands(); ClearWorldSelection();
                _watchClean=false; _marchIndex=0; _watchSideIndex=_realm.Player;
                WorldHome();
            }
            if(!_realm.AllAI) TimeScale=1;
            if(!_realm.WatchWorld) RefreshWorldRoster();
            ClampAtlas();
            DrawAtlas(view);
            if(ShowNorth && JewelButton(NorthButton.x,NorthButton.y,NorthButton.width,NorthButton.height,"正北"))
            {
                CancelAtlasInput();
                TurnAtlas(-MapBearing.Degrees,_worldFrame.center-view.center);
                ClampAtlas();
            }
            if(_realm.WatchWorld) { DrawWorldWatch(); return; }
            if(!_realm.EndSeen&&(!_realm.Local.Active||_realm.WonEmpire))
            {
                bool won=_realm.Local.Active;
                Paused=true;
                bool close=EmpireHeader(won?"统一山河":"主城失守");
                EmpirePicture(ER(112,118,300,274),won?0:8);
                ET(430,170,464,60,_realm.Local.Name+" · 第 "+(_realm.Time/86400+1)+" 日",27);
                ET(430,251,464,48,"占领据点 "+_realm.DistrictsHeld()+" 处",23);
                if(EB(470,330,370,59,"返回首页",true)){Leave();return;}
                if(close){_realm.EndSeen=true;if(won)Paused=false;}
                return;
            }
            if(_realm.AlertUntil>_realm.Time)HomeCaption(new Rect(W/2-160,84,320,44),"警戒箭塔 · 敌军来袭 "+_realm.AlertCount+" 人",19);
            EmpireBar();
            float x=W-240;
            if (WorldIconButton(x-59,AtWorldOverview?13:12,AtWorldOverview?"返回":"全图",selected:AtWorldOverview))
            {
                CollapseWorldOrders();
                ToggleWorldOverview();
            }
            if (WorldIconButton(x,6,_worldBackScale>0?"回原处":"主城",selected:_worldBackScale>0,home:true))
            {
                ClearWorldSelection(); WorldHome();
                if(_realm.Local.Founded) _worldSiteSelected=true;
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
            if (WorldIconButton(x+59,_realm.InBattle?15:10,_realm.InBattle?"前线":"建造",active:true,selected:_worldBuildOpen))
            { if (_realm.InBattle) ViewFront(); else OpenWorldBuild(); }
            if (WorldIconButton(x+118,Paused?14:7,Paused?"继续":"暂停",selected:Paused)) Paused=!Paused;
            if (WorldIconButton(x+177,9,"菜单")) { ShowMenu(); return; }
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
                    var area=WorldContext;
                    HomeCaption(new Rect(area.x,area.y,173,58),RealmState.WorldBuildName(chosen.Kind)+" · "+Math.Max(0,chosen.Due-_realm.Time)+" 秒",16);
                    if(JewelButton(area.x+177,area.y,120,51,"撤销任务"))EmpireResult(_realm.CancelWorldBuilding(chosen.Id),"任务已撤销");
                    if(JewelButton(area.x+177,area.y-55,120,48,"收起"))EmpireClose();
                    return;
                }
                if(_placingCapital&&_worldBlueprint=="wall"){
                    var area=WorldContext;
                    if(JewelButton(area.x,area.y-56,143,48,"横向六段"))EmpireResult(_realm.WallLine((int)_candidate.x,(int)_candidate.y,1,0),"城墙施工中");
                    if(JewelButton(area.x+148,area.y-56,143,48,"纵向六段"))EmpireResult(_realm.WallLine((int)_candidate.x,(int)_candidate.y,0,1),"城墙施工中");
                }
                DrawWorldContext();
                DrawWorldOrders();
            }
        }
    }
}
