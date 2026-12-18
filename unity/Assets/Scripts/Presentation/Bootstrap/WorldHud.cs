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
        private Rect WorldBuildPanel => new Rect(W/2-Mathf.Min(360,W/2-12),H/2-155,Mathf.Min(720,W-24),310);
        private Rect WorldContext => new Rect(W/2-Mathf.Min(270,W/2-12),H-80,Mathf.Min(540,W-24),66);

        private string MenuText(string text)
        {
            string name=_realm?.Local.CustomName==true ? _realm.Local.Name : null;
            return string.IsNullOrEmpty(name) ? HanStyle.Text(text) :
                HanStyle.Text(text.Replace(name,"\ue000")).Replace("\ue000",name);
        }

        private bool AtlasAccepts(Rect viewport,Vector2 point)
        {
            if (!viewport.Contains(point)) return false;
            if (!_realm.Sandbox) return true;
            if (_realm.WatchWorld)
            {
                if (_watchClean) return true;
                return point.y>53 || (point.x>170 && point.x<W-470);
            }
            if (point.x<0 || point.x>=W || point.y<70 || point.y>=H) return false;
            if (_worldBuildOpen || WorldControlsBlock(point)) return false;
            if (StrategicView) return true;
            return !((_worldBuilding>=0 || _worldSiteSelected || _placingCapital) && WorldContext.Contains(point));
        }

        private void ClearWorldSelection()
        {
            CloseWorldOrders();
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
                if (q.Id==id || (all && q.Kind==p.Kind && (x-cx)*(x-cx)+(y-cy)*(y-cy)<=1600 &&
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
            ChibiTheme.Icon(new Rect(x+14,y+3,27,27),icon);
            Label(new Rect(x,y+30,55,18),title,12,ChibiTheme.Porcelain,TextAnchor.MiddleCenter);
            if (click) SelectCue();
            return click;
        }

        private void DrawWorldResources()
        {
            var f=_realm.Local;
            int letters=Math.Min(8,f.Name?.Length??0);
            float nameWidth=Mathf.Max(81,letters*14+16);
            ChibiTheme.ResourcePlate(new Rect(8,8,nameWidth,52));
            Label(new Rect(11,10,nameWidth-6,25),f.Name,letters>4?14:16,ChibiTheme.Porcelain,TextAnchor.MiddleCenter,true);
            Label(new Rect(11,35,nameWidth-6,20),$"第 {_realm.Time/86400+1} 日",11,new Color32(255,209,126,255),TextAnchor.MiddleCenter);

            // Leave the full lower line for totals even at the narrowest safe width.
            float left=nameWidth+15, width=(W-305-left)/6;
            void Resource(int index,string title,int value)
            {
                var r=new Rect(left+index*width,8,width-5,52);
                ChibiTheme.ResourcePlate(r);
                ChibiTheme.Icon(new Rect(r.center.x-27,r.y+3,23,23),index);
                Label(new Rect(r.center.x-3,r.y+3,32,23),title,11,new Color32(255,209,126,255),TextAnchor.MiddleCenter);
                string total=value.ToString();
                int size=Mathf.Min(14,Mathf.FloorToInt((r.width-10)/(.61f*total.Length)));
                Label(new Rect(r.x+1,r.y+26,r.width-2,23),total,size,ChibiTheme.Porcelain,TextAnchor.MiddleCenter);
            }
            Resource(0,"粮食",f.Food);
            Resource(1,"木材",f.Wood);
            Resource(2,"铁矿",f.Metal);
            Resource(3,"铜钱",f.Coins);
            Resource(4,"战马",f.Horses);
            Resource(5,"人口",_realm.Population);
        }

        private void OpenWorldBuild()
        {
            CloseWorldOrders();
            _worldBuildOpen=!_worldBuildOpen;
            _placingCapital=false;
            CancelAtlasInput();
        }

        private void ChooseWorldBlueprint(string kind)
        {
            CloseWorldOrders();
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

        private void DrawWorldBuildMenu()
        {
            var pane=WorldBuildPanel;
            ChibiTheme.Panel(pane);
            ChibiTheme.Icon(new Rect(pane.x+13,pane.y+8,38,38),10);
            Txt(pane.x+57,pane.y+10,300,36,"建造 · 放置后自动建设",20);
            if (JewelButton(pane.xMax-78,pane.y+6,66,44,"关闭")) _worldBuildOpen=false;
            float width=(pane.width-32)/4;
            for (int i=0;i<RealmState.WorldBuildKinds.Length;i++)
            {
                string kind=RealmState.WorldBuildKinds[i];
                var r=new Rect(pane.x+10+i%4*(width+4),pane.y+57+i/4*122,width,111);
                bool disabled=kind=="base" ? _realm.Local.Founded || _realm.Buildings.Exists(b=>b.Kind=="base") : !_realm.Local.Founded;
                bool click=ChibiTheme.Tap(r,!disabled,out bool down);
                r.y+=ChibiTheme.Jewel(r,down,0,disabled);
                var color=ChibiTheme.Caption(active:true,disabled:disabled);
                int icon=kind switch { "base"=>6, "farm"=>0, "lumber"=>1, "ore"=>2, "market"=>3, "stable"=>4, _=>10 };
                ChibiTheme.Icon(new Rect(r.x+7,r.y+5,35,35),icon);
                Label(new Rect(r.x+45,r.y+7,r.width-49,30),RealmState.WorldBuildName(kind),16,color,TextAnchor.MiddleLeft);
                Label(new Rect(r.x+3,r.y+43,r.width-6,26),RealmState.WorldBuildCost(kind),12,color,TextAnchor.MiddleCenter);
                string detail=RealmState.WorldBuildPurpose(kind);
                if (disabled) detail=kind!="base" ? "请先建造主城" : _realm.Local.Founded ? "主城已建成" : "主城建设中";
                Label(new Rect(r.x+3,r.y+71,r.width-6,30),detail,12,color,TextAnchor.MiddleCenter);
                if (click) { SelectCue(); ChooseWorldBlueprint(kind); }
            }
        }

        private void DrawWorldContext()
        {
            var pawn=_realm.Pawn(_worldPawn);
            if (_worldPawn>=0 && pawn==null) _worldPawn=_worldWorker=-1;
            var building=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
            if (!_placingCapital && building==null && !_worldSiteSelected) return;
            var pane=WorldContext;
            ChibiTheme.Panel(pane);
            if (_placingCapital)
            {
                string error=_realm.CanBuildWorld(_worldBlueprint,(int)_candidate.x,(int)_candidate.y);
                bool valid=error=="";
                Label(new Rect(pane.x+12,pane.y+4,pane.width-207,26),RealmState.WorldBuildName(_worldBlueprint)+" · "+RealmState.WorldBuildCost(_worldBlueprint),13,ChibiTheme.Ink,TextAnchor.MiddleLeft);
                Label(new Rect(pane.x+12,pane.y+30,pane.width-207,25),valid?"可建造 · 确认后位置固定":error,12,
                    valid?ChibiTheme.Pine:ChibiTheme.Danger,TextAnchor.MiddleLeft);
                if (JewelButton(pane.xMax-187,pane.y+10,105,44,"确认建造",active:true,disabled:!valid)) ConfirmSettlement();
                if (JewelButton(pane.xMax-74,pane.y+10,63,44,"取消")) { _placingCapital=false; CancelAtlasInput(); }
                return;
            }
            var site=_realm.Cells[_land];
            string title=building!=null ? RealmState.WorldBuildName(building.Kind) : site.Name;
            if (_worldSelectedBuildings.Count>1) title+=" · 已选 "+_worldSelectedBuildings.Count+" 座";
            string detail=building!=null ? building.Ready ? RealmState.WorldBuildPurpose(building.Kind) : "施工中 · "+Math.Max(0,building.Due-_realm.Time)+"秒" : RealmState.SiteIncome(site.Site);
            Txt(pane.x+14,pane.y+3,pane.width-233,29,title,17);
            Txt(pane.x+14,pane.y+32,pane.width-233,22,detail,12);
            bool recruit=building!=null ? building.Ready && building.Kind=="camp" : site.Capital && site.Owner==_realm.Player;
            if (recruit && JewelButton(pane.xMax-214,pane.y+10,132,44,"招募 +2",active:true))
                Result(_realm.Build(_realm.Local.Capital,"raise"),"开始训练 · "+_realm.BuildCostText(_realm.Player,"raise"));
            if (JewelButton(pane.xMax-74,pane.y+10,63,44,"关闭")) ClearWorldSelection();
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
                    _notice=$"{f.Name}   粮 {f.Food}   木 {f.Wood}   铁 {f.Metal}   驻军 {_realm.Cells[_land].Garrison}";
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
                if(!_realm.AllAI) _realm.EnableDirectControl();
                ResetWorldCommands(); ClearWorldSelection();
                _watchClean=false; _marchIndex=0; _watchSideIndex=_realm.Player;
                WorldHome();
            }
            if(!_realm.AllAI) TimeScale=1;
            if(!_realm.WatchWorld) RefreshWorldRoster();
            ClampAtlas();
            DrawAtlas(view);
            if(_realm.WatchWorld) { DrawWorldWatch(); return; }
            DrawWorldResources();
            float x=W-240;
            if (WorldIconButton(x-59,AtWorldOverview?13:12,AtWorldOverview?"返回":"全图",selected:AtWorldOverview))
            {
                CloseWorldOrders();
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
            if (_worldBuildOpen) DrawWorldBuildMenu();
            else if (!StrategicView)
            {
                DrawWorldContext();
                DrawWorldOrders();
            }
        }
    }
}
