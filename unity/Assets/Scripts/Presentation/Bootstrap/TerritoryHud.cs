using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        static readonly string[] MapTitles={"自动","自然","势力","军事","资源"};
        Rect _layerBar,_layerInfo;
        bool _layerMenu;

        bool CanReadMap => _worldView?.Map!=null && _peekScale<=0 &&
            (_realm.WatchWorld ? !_watchClean : !Paused&&!_planning&&!_placingCapital&&!_worldBuildOpen&&
            !_ordersOpen&&_worldAction==WorldAction.Normal&&_rallyFacilities==null&&
            !_worldSiteSelected&&_worldPawn<0&&_worldBuilding<0&&_worldSelectedPawns.Count==0&&
            _worldSelectedBuildings.Count==0);

        bool InspectTerritory(Vector2 cell)
        {
            if(!CanReadMap||_worldView.Map.Fog!=_worldView.Fog)return false;
            if(_layerMenu){_layerMenu=false;return true;}
            var view=_worldView;
            bool political=view.Layer==MapLayer.Political;
            if(!political&&!(StrategicView&&view.Layer==MapLayer.Auto))return false;
            int side=view.OwnerUnder(cell);
            view.Highlight=side<0?-1:side;
            if(side<0)return political;
            _watchFollow=false;_following=null;
            if(_realm.WatchWorld)_watchSideIndex=side;
            return true;
        }

        void TerritoryControls()
        {
            _layerBar=_layerInfo=default;
            var v=_worldView;
            if(!CanReadMap)
            {
                _layerMenu=false;
                if(v!=null)v.Highlight=-1;
                return;
            }
            bool allowFog=!_realm.WatchWorld&&!_realm.LinkedWorld;
            var button=LayerButton;
            if(JewelButton(button.x,button.y,button.width,button.height,MapTitles[(int)v.Layer]+(v.Fog?" · 有雾":" · 全明"),selected:_layerMenu))
            { _layerMenu=!_layerMenu; if(_layerMenu){_radarOpen=false;_economyDetail=false;} CancelAtlasInput(); }
            _layerBar=button;
            if(_layerMenu)
            {
                // AtlasAccepts already blocks the whole player header. When
                // expanded, reserve the actual row of layer choices as well.
                float x=OverviewHeader ? button.x : button.xMax+5;
                _layerBar=new Rect(button.x,76,x-button.x+(allowFog?482:366),44);
                for(int i=0;i<MapTitles.Length;i++)
                    if(JewelButton(x+74*i,76,70,44,MapTitles[i],selected:(int)v.Layer==i))
                    {
                        v.Layer=(MapLayer)i;v.Highlight=-1;_layerMenu=false;CancelAtlasInput();
                    }
                if(allowFog&&JewelButton(x+372,76,110,44,v.Fog?"关闭迷雾":"开启迷雾",selected:v.Fog))
                {
                    v.FogRequested=!v.Fog;v.Highlight=-1;_layerMenu=false;CancelAtlasInput();
                }
                return;
            }
            int side=v.Highlight;
            if(side<0||v.Totals==null||side>=v.Totals.Length)
            {
                string tip=v.Layer==MapLayer.Resources?"绿 · 粮食    金 · 铜钱    蓝 · 矿点":
                    v.Layer==MapLayer.Army?"圆点 · 驻军    线 · 行军    红圈 · 交战":
                    v.Fog?"深雾 · 未知    浅雾 · 旧报":v.Layer==MapLayer.Political?"点领土查看势力":"";
                if(tip!="")HomeCaption(new Rect(212,_economyDetail?TreasuryCard.yMax+2:76,308,44),tip,15);
                return;
            }
            var f=_realm.Powers[side];
            var t=v.Totals[side];
            bool partialIntel=v.Fog&&side!=_realm.Player;
            _layerInfo=new Rect(12,126,346,partialIntel?153:_realm.WatchWorld?277:253);
            ChibiTheme.Fill(_layerInfo,new Color32(236,176,76,248),16);
            ChibiTheme.Fill(new Rect(_layerInfo.x+2,_layerInfo.y+2,_layerInfo.width-4,_layerInfo.height-4),new Color32(252,232,190,248),14);
            ChibiTheme.Fill(new Rect(24,140,18,22),v.Banner(side),5);
            void Row(int i,string line)=>Label(new Rect(26,171+25*i,320,25),line,16,Ink,TextAnchor.MiddleLeft,true);
            Label(new Rect(50,130,221,42),f.Name+(side==_realm.Player&&!_realm.AllAI?" · 我方":""),21,Ink,TextAnchor.MiddleLeft,true,true);
            if(JewelButton(279,131,72,40,"关闭")){v.Highlight=-1;return;}
            if(partialIntel)
            {
                Row(0,$"已知据点 {t.Sites}    已知面积约 {t.Area} 格²");
                Row(1,$"视野内驻军 {t.Troops}    可见分城 {t.Towns}");
                Row(2,"含旧报，国力、库存与外交未知");
                Row(3,"派斥候接近据点可更新情报");
                return;
            }
            int rank=1;
            string allies="",wars="";
            for(int i=0;i<v.Totals.Length;i++)
            {
                if(i==side||!_realm.Powers[i].Active)continue;
                if(!v.Fog&&v.Totals[i].Score>t.Score)rank++;
                if(_realm.Allied(side,i))allies+=" "+_realm.Powers[i].Name;
                if(_realm.Relation(side,i)?.War>_realm.Time)wars+=" "+_realm.Powers[i].Name;
            }
            string leader=side==_realm.Player&&!_realm.AllAI?"玩家":_realm.IsPeer(side)?"联机玩家":"AI · "+RealmState.PersonalityName(f.Personality);
            Row(0,"统领 "+leader+(v.Fog?"":"    综合实力第 "+rank+" 名"));
            Row(1,$"据点 {t.Sites}    分城 {t.Towns}    约 {t.Area} 格²");
            Row(2,$"人口 {t.Population}/{_realm.Capacity(side)}    总兵力 {t.Troops}");
            Row(3,$"粮食 {f.Food}    铜钱 {f.Coins}"+(_realm.Stewardship?$"    国力 {t.Score}":""));
            Row(4,"盟友"+(allies==""?" 无":allies));
            Row(5,"交战"+(wars==""?" 无":wars));
            if(_realm.WatchWorld)
            {
                int marching=0;
                foreach(var j in _realm.Jobs)
                    if(j.Side==side&&(j.Kind=="move"||j.Kind=="deploy"||j.Kind=="aid"))marching+=j.Number;
                Row(6,$"农民 {f.Workers}    行军 {marching}    主城驻军 {_realm.Cells[f.Capital].Garrison}");
            }
            if(f.Founded&&JewelButton(23,_realm.WatchWorld?351:327,324,44,$"定位主城 · {_realm.Cells[f.Capital].Name}  {f.Tier} 级",true))
            {
                if(!_realm.WatchWorld)v.Highlight=-1;v.Layer=MapLayer.Auto;
                _watchFollow=false;_following=null;CancelAtlasInput();
                FocusWorldPoint(WorldPoint(_realm.Cells[f.Capital]));
            }
        }
    }
}
