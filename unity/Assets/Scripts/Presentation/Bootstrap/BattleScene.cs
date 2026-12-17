using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private GameObject _scene, _terrain, _props;
        private Texture2D _fog;
        private readonly Color32[] _mask=new Color32[FordMapSim.CellCount];
        private readonly Dictionary<int,UnitVisualActor> _actors=new Dictionary<int,UnitVisualActor>();
        private readonly Dictionary<string,CityGrowthVisuals> _towns=new Dictionary<string,CityGrowthVisuals>();
        private readonly List<CityGrowthVisuals> _sprungTraps=new List<CityGrowthVisuals>();
        private readonly HashSet<int> _shown=new HashSet<int>(), _selected=new HashSet<int>();
        private readonly HashSet<string> _standing=new HashSet<string>();
        private readonly List<int> _removeUnits=new List<int>();
        private readonly List<string> _removeTowns=new List<string>();
        private readonly HashSet<int> _occupiedGround=new HashSet<int>();
        private long _visualTick=-1;
        private bool _lowTide;
        private BuildingDamageEffects _damageEffects;

        private void ClearScene()
        {
            ClearPreview();
            _damageEffects?.Dispose();
            _damageEffects = null;
            if (_rangeMesh != null) Destroy(_rangeMesh);
            _rangeMesh = null;
            _rangeRenderer = null;
            _supportSite = null;
            if(_scene!=null) { _scene.SetActive(false); Destroy(_scene); }
            if(_fog!=null) Destroy(_fog);
            _fog=null;
            _scene=_terrain=_props=null;
            _falling.Clear();
            _flights.Clear();
            _actors.Clear();
            _towns.Clear();
            _forts.Clear();
            _corners.Clear();
            _sprungTraps.Clear();
            _visualTick=-1;
        }

        private void CreateScene()
        {
            var config=Host.State.Config;
            AtmosphereRig.ApplyBiome(config.Map,config.Era);
            _scene=new GameObject("逐鹿 · "+config.Map);
            if (Catalog != null && Catalog.Markers != null && Catalog.Dust != null)
                _damageEffects = new BuildingDamageEffects(_scene.transform, Catalog.Markers, Catalog.Dust);
            AtmosphereRig.WeatherLayer(_scene.transform,Catalog!=null ? Catalog.Dust : null);
            _fog=new Texture2D(FordMapSim.Width,FordMapSim.Height,TextureFormat.RGBA32,false,true)
                {filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            Shader.SetGlobalTexture("_ZhuluVision",_fog);
            RefreshTerrain();
            SyncScene();
        }

        private void RefreshTerrain()
        {
            if(_terrain!=null)
            {
                _terrain.SetActive(false);
                _props.SetActive(false);
                Destroy(_terrain);
                Destroy(_props);
            }
            long tick=Host.State.Tick;
            _lowTide=tick>=FordMapSim.LowTideTick;
            _terrain=TerrainMeshBuilder.CreateTerrainObject(Host.Map,tick,Catalog,Host.State.Config.Map);
            _props=EnvironmentPropPlacer.Populate(Host.Map,Catalog,Host.State.Config.Seed,tick,Host.State.Config.Map);
            HanStyle.Paint(_props,PaintedScenery,Color.white,false);
            _terrain.transform.SetParent(_scene.transform,false);
            _props.transform.SetParent(_scene.transform,false);
        }

        private void UpdateVision()
        {
            bool dirty=_visualTick<0;
            for(int i=0;i<_mask.Length;i++)
            {
                var p=new Vec2(i%FordMapSim.Width,i/FordMapSim.Width);
                byte light=Host.IsVisible(PlayerSide,p) ? (byte)255 : Host.IsExplored(PlayerSide,p) ? (byte)73 : (byte)0;
                if(_visualTick>=0 && _mask[i].r==light) continue;
                _mask[i]=new Color32(light,light,light,255);
                dirty=true;
            }
            if(dirty)
            {
                _fog.SetPixels32(_mask);
                _fog.Apply(false);
            }
            // Suppress decorative trees and rocks inside known foundations only.
            // Removing a tree under an unseen enemy building would leak its position.
            _occupiedGround.Clear();
            foreach(var b in Host.State.Buildings)
            {
                if(b.Hp<=0 || (b.Side!=PlayerSide && !Host.IsVisible(PlayerSide,b.Pos))) continue;
                double d=FordEconomySim.BuildRadius(b.Kind)+.65;
                for(int y=(int)(b.Pos.Y-d);y<=b.Pos.Y+d;y++)
                    for(int x=(int)(b.Pos.X-d);x<=b.Pos.X+d;x++)
                        if(x>=0 && x<FordMapSim.Width && y>=0 && y<FordMapSim.Height)
                            _occupiedGround.Add(y*FordMapSim.Width+x);
            }
            foreach(Transform prop in _props.transform)
            {
                var p=TerrainMeshBuilder.WorldToSim(prop.position);
                int cell=(int)System.Math.Round(p.Y)*FordMapSim.Width+(int)System.Math.Round(p.X);
                bool visible=!FordMapSim.IsValid(p) || (Host.IsExplored(PlayerSide,p) && !_occupiedGround.Contains(cell));
                if(prop.gameObject.activeSelf!=visible) prop.gameObject.SetActive(visible);
            }
        }

        private void SyncScene()
        {
            var s=Host.State;
            ShowSupportRange();
            AtmosphereRig.FollowClock(s.Tick,s.Config.Seed,CameraController.Pivot);
            bool changed=_visualTick!=s.Tick;
            if(changed)
            {
                if(_lowTide!=(s.Tick>=FordMapSim.LowTideTick)) RefreshTerrain();
                UpdateVision();
                _standing.Clear();
                _damageEffects?.BeginFrame();
                _forts.Clear();
                foreach(var b in s.Buildings)
                {
                    if(b.Hp<=0 || (b.Side!=PlayerSide && !Host.IsVisible(PlayerSide,b.Pos))) continue;
                    _standing.Add(b.Id);
                    int level=b.Side>=0 && b.Side<2 ? s.Players[b.Side].Level : 1;
                    if(!_towns.TryGetValue(b.Id,out var item))
                    {
                        var go=new GameObject(b.Kind+"_"+b.Id);
                        go.transform.SetParent(_scene.transform,false);
                        go.transform.position=TerrainMeshBuilder.SimToWorld(Host.Map,b.Pos,s.Tick);
                        item=go.AddComponent<CityGrowthVisuals>();
                        item.Initialize(b,s.Config.Era,Catalog,level,b.Side>=0 && b.Side<2 ? s.Players[b.Side].Faction : null);
                        if(!item.UsesHanModel)
                            HanStyle.Paint(go,PaintedScenery,HanStyle.FactionColor(b.Side>=0 && b.Side<2 ? s.Players[b.Side].Faction : null,b.Side),true);
                        _towns.Add(b.Id,item);
                    }
                    else item.SyncState(b,level);
                    item.Observe(b,Host,PlayerSide);
                    _damageEffects?.Observe(b, item);
                    if(b.Ready && IsFort(b.Kind))
                        _forts[b.Pos]=new FortPiece(b.Kind,b.Side,b.QuarterTurns,item.transform.position,item.WallSurface);
                }
                SyncCorners(false);
                _removeTowns.Clear();
                foreach(var pair in _towns) if(!_standing.Contains(pair.Key)) _removeTowns.Add(pair.Key);
                foreach(string id in _removeTowns)
                {
                    var old=_towns[id];
                    _towns.Remove(id);
                    if(old.SpringTrap(Host,PlayerSide,_visualTick)) _sprungTraps.Add(old);
                    else Destroy(old.gameObject);
                }
            }

            PreviewSite(changed);
            bool zoom=CameraController.IsStrategicZoom;
            float speed=RunningOrGuest() ? (IsNetworked || InRealm ? 1 : TimeScale) : 0;
            float elapsed=Time.unscaledDeltaTime*speed;
            _damageEffects?.Render(elapsed, zoom, CameraController.transform.rotation);
            foreach(var town in _towns.Values) town.Animate(elapsed,zoom);
            for(int i=_sprungTraps.Count-1;i>=0;i--)
            {
                if(_sprungTraps[i].AdvanceTrap(Host,PlayerSide,elapsed)) continue;
                Destroy(_sprungTraps[i].gameObject);
                _sprungTraps.RemoveAt(i);
            }
            AnimateEffects(elapsed,zoom);
            _selected.Clear();
            foreach(int id in _input.SelectedIds) _selected.Add(id);
            _shown.Clear();
            foreach(var u in s.Units)
            {
                if(u.Hp<=0 || (u.Side!=PlayerSide && !Host.IsVisible(PlayerSide,u.Pos))) continue;
                _shown.Add(u.Id);
                var pos=TerrainMeshBuilder.SimToWorld(Host.Map,u.Pos,s.Tick);
                if(u.Role==UnitRole.Boat) pos.y=TerrainMeshBuilder.WaterY;
                bool moving=u.Route.Count!=0;
                if(!_actors.TryGetValue(u.Id,out var actor))
                {
                    var go=new GameObject($"Unit_{u.Id}_{u.Kind}");
                    go.transform.SetParent(_scene.transform,false);
                    go.transform.position=pos;
                    actor=go.AddComponent<UnitVisualActor>();
                    actor.Initialize(u,s.Config.Era,Catalog,u.Side>=0 && u.Side<2 ? s.Players[u.Side].Faction : null);
                    _actors.Add(u.Id,actor);
                }
                if(!zoom && changed) Fire(u,pos,s.Tick);
                moving|=(pos-actor.transform.position).sqrMagnitude>0.02f;
                float sq=(CameraController.Pivot-pos).sqrMagnitude;
                int detail=sq>2304 ? 1 : sq>784 ? Mathf.Min(2,_detail) : _detail;
                actor.UpdateVisual(pos,moving && speed>0,_selected.Contains(u.Id),zoom,
                    Mathf.Clamp01(Time.unscaledDeltaTime*12),u,detail,speed,s.Tick,RangeTint(u));
            }
            _removeUnits.Clear();
            foreach(var pair in _actors) if(!_shown.Contains(pair.Key)) _removeUnits.Add(pair.Key);
            foreach(int id in _removeUnits)
            {
                var retired=_actors[id];
                // Losing sight must not announce an enemy death or reveal its last movement.
                if(!zoom && speed>0 && (retired.Side==PlayerSide || !IsNetworked &&
                    Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(retired.transform.position)) &&
                    !s.Units.Exists(u=>u.Id==id))) _falling.Add(retired);
                else Destroy(retired.gameObject);
                _actors.Remove(id);
            }
            _visualTick=s.Tick;
        }

        private bool RunningOrGuest() => IsNetworked ? _link.Online : Running;
    }
}
