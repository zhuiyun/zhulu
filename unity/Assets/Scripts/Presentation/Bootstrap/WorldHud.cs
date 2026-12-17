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
            if (point.y<70) return false;
            if (_worldBuildOpen) return false;
            return !((_worldPawn>=0 || _worldBuilding>=0 || _worldSiteSelected || _placingCapital) && WorldContext.Contains(point));
        }

        private void ClearWorldSelection()
        {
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

        private bool WorldIconButton(float x,int icon,string title,bool active=false)
        {
            var r=new Rect(x,8,55,52);
            bool click=GUI.Button(r,GUIContent.none,GUIStyle.none);
            bool down=GUIUtility.hotControl!=0 && r.Contains(Event.current.mousePosition);
            ChibiTheme.Surface(r,active,down);
            ChibiTheme.Icon(new Rect(x+12,9+(down?2:0),31,30),icon);
            Label(new Rect(x,38+(down?2:0),55,19),title,12,ChibiTheme.Ink,TextAnchor.MiddleCenter);
            if (click) SelectCue();
            return click;
        }

        private void DrawWorldResources()
        {
            var f=_realm.Local;
            ChibiTheme.Surface(new Rect(8,8,81,52));
            Label(new Rect(11,11,75,25),f.Name,16,ChibiTheme.Ink,TextAnchor.MiddleCenter,true);
            Label(new Rect(11,35,75,18),$"第 {_realm.Time/86400+1} 日",11,ChibiTheme.Ink,TextAnchor.MiddleCenter);
            int[] value={f.Food,f.Wood,f.Metal,f.Coins,f.Horses,_realm.Population};
            string[] title={"粮食","木材","铁矿","铜钱","战马","人口"};
            float width=(W-342)/6;
            for (int i=0;i<6;i++)
            {
                var r=new Rect(96+i*width,10,width-5,48);
                ChibiTheme.Surface(r);
                float icon=Mathf.Min(32,width*.35f);
                ChibiTheme.Icon(new Rect(r.x+2,r.y+7,icon,icon),i);
                Label(new Rect(r.x+icon,r.y+2,r.width-icon,18),title[i],10,ChibiTheme.Ink,TextAnchor.MiddleCenter);
                Label(new Rect(r.x+icon,r.y+18,r.width-icon-1,26),value[i].ToString(),13,ChibiTheme.Ink,TextAnchor.MiddleCenter);
            }
        }

        private void OpenWorldBuild()
        {
            _worldBuildOpen=!_worldBuildOpen;
            _placingCapital=false;
            CancelAtlasInput();
        }

        private void ChooseWorldBlueprint(string kind)
        {
            var p=_realm.Pawn(_worldPawn);
            if (p?.Kind!=WorldPawnKind.Farmer)
                p=_realm.Pawns.Find(q=>q.Kind==WorldPawnKind.Farmer && q.Order==WorldPawnOrder.Idle)
                    ?? _realm.Pawns.Find(q=>q.Kind==WorldPawnKind.Farmer);
            if (p==null) { _notice="没有可用的农民"; return; }
            SelectWorldPawn(p.Id);
            _worldBlueprint=kind; _worldBuildOpen=false; _placingCapital=true;
            var c=_realm.Cells[_realm.Local.Capital];
            _candidate=new Vector2(c.X,c.Y);
            _notice="点地面选择位置，再确认建造";
            CancelAtlasInput();
        }

        private void DrawWorldBuildMenu()
        {
            var pane=WorldBuildPanel;
            ChibiTheme.Panel(pane);
            ChibiTheme.Icon(new Rect(pane.x+13,pane.y+8,38,38),10);
            Txt(pane.x+57,pane.y+10,300,36,"建造 · 农民前往施工",20);
            if (Btn(pane.xMax-72,pane.y+9,60,38,"关闭")) _worldBuildOpen=false;
            float width=(pane.width-32)/4;
            for (int i=0;i<RealmState.WorldBuildKinds.Length;i++)
            {
                string kind=RealmState.WorldBuildKinds[i];
                var r=new Rect(pane.x+10+i%4*(width+4),pane.y+57+i/4*122,width,111);
                bool disabled=kind=="base" ? _realm.Local.Founded : !_realm.Local.Founded;
                bool click=GUI.Button(r,GUIContent.none,GUIStyle.none);
                ChibiTheme.Surface(r,false,GUIUtility.hotControl!=0 && r.Contains(Event.current.mousePosition),disabled);
                ChibiTheme.Icon(new Rect(r.x+7,r.y+5,35,35),kind=="base"?6:kind=="farm"?0:kind=="lumber"?1:kind=="ore"?2:kind=="market"?3:kind=="stable"?4:10);
                Label(new Rect(r.x+42,r.y+7,r.width-45,29),RealmState.WorldBuildName(kind),16,ChibiTheme.Ink,TextAnchor.MiddleLeft);
                Label(new Rect(r.x+3,r.y+43,r.width-6,26),RealmState.WorldBuildCost(kind),11,ChibiTheme.Ink,TextAnchor.MiddleCenter);
                Label(new Rect(r.x+3,r.y+71,r.width-6,30),disabled ? kind=="base"?"主城已建成":"请先建造主城" : RealmState.WorldBuildPurpose(kind),11,ChibiTheme.Ink,TextAnchor.MiddleCenter);
                if (click && !disabled) ChooseWorldBlueprint(kind);
            }
        }

        private void DrawWorldContext()
        {
            var pawn=_realm.Pawn(_worldPawn);
            if (_worldPawn>=0 && pawn==null) _worldPawn=_worldWorker=-1;
            var building=_realm.Buildings.Find(b=>b.Id==_worldBuilding);
            if (!_placingCapital && pawn==null && building==null && !_worldSiteSelected) return;
            var pane=WorldContext;
            ChibiTheme.Panel(pane);
            if (_placingCapital)
            {
                string error=_realm.CanBuildWorld(_worldBlueprint,(int)_candidate.x,(int)_candidate.y);
                Label(new Rect(pane.x+12,pane.y+4,pane.width-194,27),RealmState.WorldBuildName(_worldBlueprint)+" · "+RealmState.WorldBuildCost(_worldBlueprint),13,ChibiTheme.Ink,TextAnchor.MiddleLeft);
                Label(new Rect(pane.x+12,pane.y+30,pane.width-194,25),error==""?"位置可用 · 点击确认施工":error,12,ChibiTheme.Ink,TextAnchor.MiddleLeft);
                if (Btn(pane.xMax-179,pane.y+10,105,44,"确认建造",error=="")) ConfirmSettlement();
                if (Btn(pane.xMax-67,pane.y+10,56,44,"取消")) _placingCapital=false;
                return;
            }
            if (pawn!=null)
            {
                string name=pawn.Kind==WorldPawnKind.Farmer ? "农民 "+(pawn.Worker+1) : pawn.Kind==WorldPawnKind.Scout ? "斥候" : "军队 · "+_realm.PawnSoldiers(pawn)+" 人";
                if (_worldSelectedPawns.Count>1) name=(pawn.Kind==WorldPawnKind.Farmer?"农民":pawn.Kind==WorldPawnKind.Scout?"斥候":"军队")+" · 已选 "+_worldSelectedPawns.Count+" 人";
                string hint=pawn.Kind==WorldPawnKind.Farmer ? "点资源采集 · 点地移动" : pawn.Kind==WorldPawnKind.Scout ? "点地移动并探索" : "点地移动 · 点敌人进攻";
                Txt(pane.x+14,pane.y+3,250,29,name,17);
                Txt(pane.x+14,pane.y+32,250,22,hint,12);
                if (pawn.Kind==WorldPawnKind.Farmer && Btn(pane.xMax-221,pane.y+11,67,42,"建造")) OpenWorldBuild();
                if (Btn(pane.xMax-147,pane.y+11,65,42,"停止")) { foreach (int id in _worldSelectedPawns) _realm.StopPawn(id); _notice="已停止所选单位"; }
                if (Btn(pane.xMax-75,pane.y+11,65,42,"取消")) ClearWorldSelection();
                return;
            }
            var site=_realm.Cells[_land];
            string title=building!=null ? RealmState.WorldBuildName(building.Kind) : site.Name;
            if (_worldSelectedBuildings.Count>1) title+=" · 已选 "+_worldSelectedBuildings.Count+" 座";
            string detail=building!=null ? building.Ready ? RealmState.WorldBuildPurpose(building.Kind) : "施工中 · "+Math.Max(0,building.Due-_realm.Time)+"秒" : RealmState.SiteIncome(site.Site);
            Txt(pane.x+14,pane.y+3,pane.width-233,29,title,17);
            Txt(pane.x+14,pane.y+32,pane.width-233,22,detail,12);
            bool recruit=building!=null ? building.Ready && building.Kind=="camp" : site.Capital && site.Owner==_realm.Player;
            if (recruit && Btn(pane.xMax-213,pane.y+11,132,42,"招募 +2",true))
                Result(_realm.Build(_realm.Local.Capital,"raise"),"开始训练 · "+_realm.BuildCostText(_realm.Player,"raise"));
            if (Btn(pane.xMax-74,pane.y+11,63,42,"关闭")) ClearWorldSelection();
        }

        private void DrawWorldHud()
        {
            var safe=ScreenLayout.Current;
            float scale=ScreenLayout.MenuScale(safe);
            var view=ScreenLayout.WorldViewport(safe,scale,Screen.width,Screen.height);
            ResizeAtlas(view);
            if (_viewingRealm!=_realm)
            {
                ReleaseWorldView(); _viewingRealm=_realm;
                _realm.EnableDirectControl(); ClearWorldSelection(); WorldHome();
            }
            TimeScale=1;
            ClampAtlas();
            DrawAtlas(view);
            DrawWorldResources();
            float x=W-240;
            if (WorldIconButton(x,6,"主城")) { ClearWorldSelection(); WorldHome(); }
            if (WorldIconButton(x+59,10,_realm.InBattle?"前线":"建造",_worldBuildOpen))
            { if (_realm.InBattle) ViewFront(); else OpenWorldBuild(); }
            if (WorldIconButton(x+118,7,Paused?"继续":"暂停",Paused)) Paused=!Paused;
            if (WorldIconButton(x+177,9,"菜单")) { ShowMenu(); return; }
            DrawWorldContext();
            if (_worldBuildOpen) DrawWorldBuildMenu();
        }
    }
}
