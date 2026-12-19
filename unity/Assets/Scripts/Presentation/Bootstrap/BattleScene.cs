using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        private GameObject _scene, _terrain;
        private HanGround _ground;
        private Camera _terrainCamera;
        private EnvironmentPropPlacer _props;
        private readonly Plane[] _viewPlanes=new Plane[6];
        private Matrix4x4 _lastProjection;
        private bool _newTerrain, _refreshProps;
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
        private int _visualPerspective;
        private bool _lowTide;
        private BuildingDamageEffects _damageEffects;
        private ArtCatalog _loadedField;
        private System.Predicate<Bounds> _damageVisible;

        private bool DamageInView(Bounds box)
        {
            // Keep smoke visible above a roof just outside the lower screen edge.
            box.center += Vector3.up * 5;
            box.Expand(new Vector3(12, 14, 12));
            return GeometryUtility.TestPlanesAABB(_viewPlanes, box);
        }

        private UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset _scaledPipeline;
        private float _fullScale, _fullShadowDistance;
        private bool _crowdMode;
        private int _fullSamples, _slowFrames, _smoothFrames;

        private void RestoreFieldQuality()
        {
            if (_scaledPipeline != null)
            {
                _scaledPipeline.renderScale = _fullScale;
                _scaledPipeline.shadowDistance = _fullShadowDistance;
                _scaledPipeline.msaaSampleCount = _fullSamples;
                _scaledPipeline = null;
            }
            _slowFrames = _smoothFrames = 0;
        }

        private void AdaptFieldQuality()
        {
            // Change only the 3D render target. HUD text, input coordinates and
            // simulation time stay at their native resolution and cadence.
            if (Quality != 0) { RestoreFieldQuality(); return; }
            if (Paused || !Application.isFocused) return;
            float dt = Time.unscaledDeltaTime;
            _slowFrames = dt > .085f ? _slowFrames + 1 : 0;
            _smoothFrames = dt < .045f ? _smoothFrames + 1 : 0;
            if (_scaledPipeline != null && _smoothFrames >= 300) { RestoreFieldQuality(); return; }
            if (_slowFrames < 8) return;
            _slowFrames = 0;
            if (_scaledPipeline == null)
            {
                _scaledPipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as
                    UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                if (_scaledPipeline == null) return;
                _fullScale = _scaledPipeline.renderScale;
                _fullShadowDistance = _scaledPipeline.shadowDistance;
                _scaledPipeline.shadowDistance = Mathf.Min(22f, _fullShadowDistance);
                _fullSamples = _scaledPipeline.msaaSampleCount;
                _scaledPipeline.msaaSampleCount = 1;
                _scaledPipeline.renderScale = Mathf.Min(.75f, _fullScale);
            }
            else if (_scaledPipeline.renderScale > .55f)
                _scaledPipeline.renderScale = .55f;
        }

        private void ClearScene()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            RestoreFieldQuality();
#endif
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
            _scene=_terrain=null;
            _ground=null;
            _terrainCamera=null;
            _props=null;
            if (_loadedField != null && Catalog == _loadedField) Catalog = null;
            _loadedField = null;
            _falling.Clear();
            _flights.Clear();
            _actors.Clear();
            _crowdMode = false;
            _towns.Clear();
            _ruins.Clear();
            _collapseRemaining = 0;
            _forts.Clear();
            _corners.Clear();
            _sprungTraps.Clear();
            _visualTick=-1;
        }

        private void CreateScene()
        {
            if (Catalog == null)
            {
                _loadedField = Resources.Load<ArtCatalog>(ArtCatalog.FieldResource);
                if (_loadedField == null)
                    throw new System.InvalidOperationException("请重新生成逐鹿战场资源目录");
                Catalog = _loadedField;
            }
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
            _visualPerspective=SpectatorPerspective;
            SyncScene();
        }

        private void RefreshTerrain()
        {
            if(_terrain!=null)
            {
                _terrain.SetActive(false);
                _props.Root.SetActive(false);
                Destroy(_terrain);
                Destroy(_props.Root);
            }
            long tick=Host.State.Tick;
            _lowTide=tick>=FordMapSim.LowTideTick;
            _terrain=TerrainMeshBuilder.CreateTerrainObject(Host.Map,tick,Catalog,Host.State.Config.Map);
            _ground=_terrain.GetComponent<HanGround>();
            _terrainCamera=CameraController.GetComponent<Camera>() ?? Camera.main;
            _props=new EnvironmentPropPlacer(Host.Map,Catalog,Host.State.Config.Seed,tick,Host.State.Config.Map);
            _newTerrain=true;
            _terrain.transform.SetParent(_scene.transform,false);
            _props.Root.transform.SetParent(_scene.transform,false);
        }

        // Keep terrain footprints, buildings and damage effects on the same visibility rule.
        // A spectator never sees a concealed trap, even with a local all-AI match.
        private bool SceneBuildingVisible(SimBuilding b) =>
            b.Hp>0 && (!IsSpectating || b.Kind!="trap") &&
            (SpectatorOmniscient || b.Side==PlayerSide || Host.IsVisible(PlayerSide,b.Pos));

        private void UpdateVision()
        {
            bool dirty=_visualTick<0;
            bool all=SpectatorOmniscient;
            // Full vision is constant until the spectator changes perspective. Never
            // write it back to the simulation's scouting or AI observation data.
            int cells=all && !dirty ? 0 : _mask.Length;
            for(int i=0;i<cells;i++)
            {
                var p=new Vec2(i%FordMapSim.Width,i/FordMapSim.Width);
                byte light=all || Host.IsVisible(PlayerSide,p) ? (byte)255 : Host.IsExplored(PlayerSide,p) ? (byte)73 : (byte)0;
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
                if(!SceneBuildingVisible(b)) continue;
                double d=FordEconomySim.BuildRadius(b.Kind)+.65;
                for(int y=(int)(b.Pos.Y-d);y<=b.Pos.Y+d;y++)
                    for(int x=(int)(b.Pos.X-d);x<=b.Pos.X+d;x++)
                        if(x>=0 && x<FordMapSim.Width && y>=0 && y<FordMapSim.Height)
                            _occupiedGround.Add(y*FordMapSim.Width+x);
            }
            _refreshProps=true;
        }

        // Wait until input has moved the camera. A fast pan can invalidate
        // an entire queue before any of its prefabs need to be instantiated.
        private void LateUpdate()
        {
            if(_scene==null || !_scene.activeInHierarchy || _ground==null || _terrainCamera==null) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            AdaptFieldQuality();
#endif
            var view=_terrainCamera.projectionMatrix*_terrainCamera.worldToCameraMatrix;
            bool moved=_newTerrain || _lastProjection!=view;
            if(moved)
            {
                GeometryUtility.CalculateFrustumPlanes(view,_viewPlanes);
                _lastProjection=view;
                _newTerrain=false;
                _ground.SetView(_viewPlanes);
                _damageEffects?.SetView(_damageVisible ??= DamageInView);
            }
            if(moved || _refreshProps)
            {
                _props.Refresh(_mask,_occupiedGround,_viewPlanes,_terrainCamera);
                _refreshProps=false;
            }
            _props.Pump(PaintedScenery,_detail==1 ? 2 : 4);
            _ground.Draw();
        }

        private void SyncScene()
        {
            var s=Host.State;
            // Switching while paused must invalidate the terrain mask, hidden towns,
            // ruins and previous projectiles without changing the battle clock.
            if(IsSpectating && _visualPerspective!=SpectatorPerspective)
            {
                _visualPerspective=SpectatorPerspective;
                _visualTick=-1;
                ResetViewEffects();
            }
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
                    if(!SceneBuildingVisible(b)) continue;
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
                    item.Observe(b,Host,SpectatorOmniscient ? -1 : PlayerSide,IsSpectating);
                    _damageEffects?.Observe(b, item);
                    if(b.Ready && IsFort(b.Kind))
                        _forts[b.Pos]=new FortPiece(b.Kind,b.Side,b.QuarterTurns,item.transform.position,item.WallSurface);
                }
                SyncCorners(false);
                SyncRuins(s);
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
            float speed=_collapseRemaining>0 ? 1 : RunningOrGuest() ? (IsNetworked || Broadcasting || InRealm ? 1 : TimeScale) : 0;
            float elapsed=Time.unscaledDeltaTime*speed;
            _damageEffects?.Render(elapsed, zoom, CameraController.transform.rotation);
            foreach(var town in _towns.Values) town.Animate(elapsed,zoom);
            foreach(var fallen in _ruins.Values) fallen.Animate(elapsed,zoom);
            for(int i=_sprungTraps.Count-1;i>=0;i--)
            {
                if(_sprungTraps[i].AdvanceTrap(Host,PlayerSide,elapsed)) continue;
                Destroy(_sprungTraps[i].gameObject);
                _sprungTraps.RemoveAt(i);
            }
            AnimateEffects(elapsed,zoom);
            _selected.Clear();
            foreach(int id in _input.SelectedIds) _selected.Add(id);
            // Count only known troops. A hidden army must not change the
            // player's rendering. Use different enter/leave thresholds so
            // models do not alternate while units cross a fog boundary.
            bool stressed = _scaledPipeline != null && Quality == 0;
            int groupLimit = stressed || _detail == 1 ? 10 : 30;
            _crowdMode = Quality <= 1 && _actors.Count >= (_crowdMode ? groupLimit - 4 : groupLimit)
                && CameraController.Distance >= (_crowdMode ? 29f : 34f);
            bool armyWatch=s.Config.InitialArmy==200 && s.Config.AiMask==3;
            int standardRigs=12, priorityRigs=10;
            _shown.Clear();
            foreach(var u in s.Units)
            {
                if(u.Hp<=0 || (!SpectatorOmniscient && u.Side!=PlayerSide && !Host.IsVisible(PlayerSide,u.Pos))) continue;
                _shown.Add(u.Id);
                var pos=TerrainMeshBuilder.SimToWorld(Host.Map,u.Pos,s.Tick);
                if(u.Role==UnitRole.Boat) pos.y=TerrainMeshBuilder.WaterY;
                // Spectator frames deliberately omit private paths.
                bool moving=IsSpectating ? u.MovedAt>0 && s.Tick-u.MovedAt<=1 : u.Route.Count!=0;
                string faction=u.Side>=0 && u.Side<2 ? s.Players[u.Side].Faction : null;
                if(!_actors.TryGetValue(u.Id,out var actor))
                {
                    var go=new GameObject($"Unit_{u.Id}_{u.Kind}");
                    go.transform.SetParent(_scene.transform,false);
                    go.transform.position=pos;
                    actor=go.AddComponent<UnitVisualActor>();
                    actor.Initialize(u,s.Config.Era,Catalog,faction,armyWatch);
                    _actors.Add(u.Id,actor);
                }
                float sq=(CameraController.Pivot-pos).sqrMagnitude;
                bool selected=_selected.Contains(u.Id);
                if(armyWatch && !actor.PrepareArmyView(u,s.Config.Era,faction,pos,zoom,selected,sq<324f,
                    changed && speed<=0,ref standardRigs,ref priorityRigs)) continue;
                if(!zoom && changed) Fire(u,pos,s.Tick);
                moving|=(pos-actor.transform.position).sqrMagnitude>0.02f;
                // Distant actors keep their animated crowd mesh and combat beats
                // but do not need individual particle emitters or full-rate poses.
                bool distant=armyWatch && !selected && (sq>324f || CameraController.Distance>=50f);
                int detail=distant || sq>2304 ? 1 : sq>784 ? Mathf.Min(2,_detail) : _detail;
                bool closeRig=!zoom && CameraController.Distance<25f && sq<100f;
                if(closeRig) detail=3;
                SimResource workTarget=null;
                if(u.Work=="gather" && u.Load==0 && u.Route.Count==0 && !u.Engaged)
                    foreach(var node in s.Resources)
                        if(node.Id==u.ResourceId) { workTarget=node; break; }
                actor.UpdateVisual(pos,moving && speed>0,selected,zoom,
                    Mathf.Clamp01(Time.unscaledDeltaTime*12),u,detail,speed,s.Tick,RangeTint(u),!closeRig && (_crowdMode || distant),workTarget);
                if(u.Neutral!=NeutralRole.None) actor.GroundNeutral(Host.Map,s.Tick);
            }
            _removeUnits.Clear();
            foreach(var pair in _actors) if(!_shown.Contains(pair.Key)) _removeUnits.Add(pair.Key);
            foreach(int id in _removeUnits)
            {
                var retired=_actors[id];
                // Losing sight must not announce an enemy death or reveal its last movement.
                if(!zoom && speed>0 && _visualTick>=0 && (!armyWatch || retired.gameObject.activeSelf) &&
                    (SpectatorOmniscient || retired.Side==PlayerSide ||
                    !IsNetworked && (!IsSpectating || IsLocalSpectator) &&
                    Host.IsVisible(PlayerSide,TerrainMeshBuilder.WorldToSim(retired.transform.position)) &&
                    !s.Units.Exists(u=>u.Id==id))) _falling.Add(retired);
                else Destroy(retired.gameObject);
                _actors.Remove(id);
            }
            _visualTick=s.Tick;
        }

        private bool RunningOrGuest() => IsSpectating ? SpectatorPlaying : IsNetworked ? _link.Online : Running;
    }
}
