using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// <summary>
    /// Derives the displayed structure, construction progress and activity from the battle.
    /// </summary>
    public sealed class CityGrowthVisuals : MonoBehaviour
    {
        public string BuildingId;
        public int Side;
        public string Kind;

        private Transform _modelRoot;
        private Vector3 _finishedScale, _finishedOffset;
        private GameObject _scaffold;
        private GameObject _ornament;
        private GameObject _level2Decor;
        private GameObject _level3Decor;
        private int _appliedLevel = -1;
        private HanModelInstance _model;
        private Renderer _renderer;
        private Material _modelMaterial;
        private Color _team;
        private Vec2 _plot;
        private int _modelLevel;
        private int _quarterTurns = -1;
        private Bounds? _damageBounds;
        private float _clock, _sampleWait, _gateTime;
        private bool _ready, _working, _structureInitialized, _ruined, _distantRuin;
        private float _damage, _goal, _lastSway;
        internal bool WitnessedFall { get; private set; }
        internal float ImpactDelay { get; private set; }
        internal bool UsesHanModel => _model!=null;
        internal SkinnedMeshRenderer WallSurface => _renderer as SkinnedMeshRenderer;
        internal Transform DamageAnchor => _model?.Root.transform ?? _modelRoot ?? transform;

        internal Bounds DamageBounds()
        {
            if(_model!=null)
            {
                _damageBounds??=_model.GeometryBounds();
                return _damageBounds.Value;
            }
            // Legacy buildings keep scaffolds and town outskirts as siblings.
            var bounds=new Bounds(transform.position,Vector3.zero);
            if(_modelRoot!=null)
                foreach(var part in _modelRoot.GetComponentsInChildren<Renderer>())
                    if(part.enabled && (part is MeshRenderer or SkinnedMeshRenderer)) bounds.Encapsulate(part.bounds);
            return bounds;
        }

        // Rotate the entire plot around its center. Both teams' authored model
        // facings put a zero-turn wall along Z (the simulation's Y axis).
        internal static Quaternion PlotRotation(int turns) => Quaternion.Euler(0,(turns & 3)*90f,0);

        // Use the same footprint for construction previews and their completed buildings.
        // A renderer's current bounds may describe a flattened Build pose or a swinging gate.
        internal static HanModelInstance PlaceHanModel(Transform parent,string kind,int side,int level,Material material)
        {
            if(material==null) return null;
            var model=HanModelInstance.Create(HanModelIds.Building(kind,level),parent,material);
            if(model==null) return null;
            FitModel(model,kind,side,level);
            model.Sample("Build",1f);
            return model;
        }

        private static void FitModel(HanModelInstance model,string kind,int side,int level)
        {
            var bounds=model.RestBounds;
            var root=model.Root.transform;
            float span=(float)FordEconomySim.BuildRadius(kind)*TerrainMeshBuilder.CellScale*2f;
            // Reserve the outer edge for later upgrades. Adjacent wall segments must meet.
            if(kind is not ("wall" or "gate" or "palisade" or "stakes" or "trap"))
                span*=1f-(3-Mathf.Clamp(level,1,3))*(kind=="base" ? .08f : .035f);
            float scale=span/Mathf.Max(.001f,Mathf.Max(bounds.size.x,bounds.size.z));
            root.localRotation=Quaternion.Euler(0f,side==0 ? 90f : -90f,0f);
            // The authored opening is 3.1 wide by 2.79 high. Keep it centered,
            // with 2.54 x 3.2 clear for mounted units. Piers cap the wall ends.
            root.localScale=kind=="gate" ? new Vector3(2.54f/3.1f,3.2f/2.79f,2.54f/3.1f) : Vector3.one*scale;
            var origin=kind=="gate" ? Vector3.zero : bounds.center;
            origin.y=bounds.min.y;
            root.localPosition=root.localRotation*Vector3.Scale(-origin,root.localScale);
            model.ApplyUpgrade(level);
        }

        private void InstallModel(int level)
        {
            _modelLevel=level;
            var next=PlaceHanModel(transform,Kind,Side,level,_modelMaterial);
            if(next==null) return;
            next.SetTeam(_team);
            if(_model!=null)
            {
                _model.Root.SetActive(false);
                Destroy(_model.Root);
            }
            _model=next;
            _structureInitialized=false;
            _renderer=next.Root.GetComponentInChildren<Renderer>(true);
            _sampleWait=0;
        }

        public static void PlaceModel(GameObject inst,string kind,int side)
        {
            inst.transform.localPosition=Vector3.zero;
            inst.transform.localRotation=Quaternion.Euler(0f,side==0 ? 90f : -90f,0f);
            float size=(float)FordEconomySim.BuildRadius(kind)*TerrainMeshBuilder.CellScale*1.93f;
            inst.transform.localScale=Vector3.Scale(inst.transform.localScale,new Vector3(1.09f,kind=="tower" ? .94f : .84f,1.09f));
            EnvironmentPropPlacer.NormalizeScale(inst,size);
        }

        public void Initialize(SimBuilding b, Era era, ArtCatalog catalog, int townLevel, string faction = null)
        {
            BuildingId = b.Id;
            Side = b.Side;
            Kind = b.Kind;
            _plot=b.Pos;
            _clock=(float)(b.Pos.X*.37 + b.Pos.Y*.71);
            _team=HanStyle.FactionColor(faction,Side);
            _modelMaterial=catalog!=null ? catalog.HanModelMaterial : null;
            InstallModel(Kind=="base" ? townLevel : b.Level);
            if(_model==null) InstallLegacy(b,era,catalog != null ? catalog.Fallback() : null,faction);

            SyncState(b, townLevel);
        }

        private void InstallLegacy(SimBuilding b,Era era,ArtCatalog catalog,string faction)
        {
            GameObject prefab = catalog != null ? catalog.GetBuildingPrefab(era, b.Side, b.Kind, faction) : null;

            if (prefab != null)
            {
                var inst = Instantiate(prefab, transform);
                PlaceModel(inst,b.Kind,b.Side);
                _modelRoot = inst.transform;
                _finishedScale = _modelRoot.localScale;
                _finishedOffset = _modelRoot.localPosition;
            }
            else
            {
                Debug.LogWarning("[Zhulu] Missing building art: " + b.Kind);
            }

            // All meshes come from imported assets. Props identify workshops sharing the same Han roof.
            if (catalog != null)
            {
                GameObject prop=catalog.Buildings==null ? catalog.SiteProp(b.Kind) : null;
                if (prop!=null)
                {
                    _ornament=Instantiate(prop,transform,false);
                    _ornament.transform.localPosition=new Vector3((b.Side==0 ? 1 : -1)*
                        (float)FordEconomySim.BuildRadius(b.Kind)*1.52f,0,-.72f);
                    EnvironmentPropPlacer.NormalizeScale(_ornament,b.Kind=="stable" ? 2.4f : 1.62f);
                }
                if (!b.Ready && catalog.Scaffold!=null)
                {
                    _scaffold=Instantiate(catalog.Scaffold,transform,false);
                    EnvironmentPropPlacer.NormalizeScale(_scaffold,(float)FordEconomySim.BuildRadius(b.Kind)*3.6f);
                }
            }

            if (b.Kind == "base" && catalog != null)
            {
                GameObject housePrefab = catalog.EastDecorHouse;
                if (housePrefab != null)
                {
                    _level2Decor = BuildOutskirtRing("TownOutskirts_Lv2", housePrefab, new[]
                    {
                        new Vector3(-5.8f, 0f, -4.6f), new Vector3(5.6f, 0f, 4.8f)
                    }, 4.0f);
                    _level3Decor = BuildOutskirtRing("TownOutskirts_Lv3", housePrefab, new[]
                    {
                        new Vector3(-6.2f, 0f, 4.9f), new Vector3(6.0f, 0f, -4.7f), new Vector3(0f, 0f, 6.8f)
                    }, 4.4f);
                }
            }
        }

        public void SyncState(SimBuilding b, int townLevel)
        {
            if(_quarterTurns!=b.QuarterTurns)
            {
                _damageBounds=null;
                _quarterTurns=b.QuarterTurns;
                transform.localRotation=PlotRotation(_quarterTurns);
            }
            if(_model!=null)
            {
                int level=Kind=="base" ? townLevel : b.Level;
                if(!b.Ready || !_ready || _modelLevel!=level) _damageBounds=null;
                if(_modelLevel!=level)
                {
                    if(Kind=="base") InstallModel(level);
                    else
                    {
                        FitModel(_model,Kind,Side,level);
                        _modelLevel=level;
                    }
                }
                if(!b.Ready || !_ready) _model.Sample("Build",b.Ready ? 1f : Mathf.Clamp01((float)b.Progress));
                _ready=b.Ready;
                float goal = 0;
                if (b.Ready && Kind != "trap" && b.MaxHp > 0)
                {
                    double hp = b.Hp / b.MaxHp;
                    goal = hp < .10 ? .85f : hp < .25 ? .56f : hp < .50 ? .20f : 0;
                }
                // A loaded save, a new level or a structure emerging from fog
                // must display the current damage, not replay earlier attacks.
                if (!_structureInitialized)
                {
                    _structureInitialized = true;
                    _damage = goal;
                    if (goal > 0) _model.SetStructuralDamage(goal, 0);
                }
                _goal = goal;
            }
            if(_scaffold!=null && b.Ready) { Destroy(_scaffold); _scaffold=null; }
            if(_ornament!=null && _ornament.activeSelf!=b.Ready) _ornament.SetActive(b.Ready);
            if (_modelRoot != null)
            {
                float p = b.Ready ? 1+.10f*Mathf.Clamp(b.Level-1,0,2) : Mathf.Clamp((float)b.Progress, 0.15f, 1f);
                _modelRoot.localScale = new Vector3(_finishedScale.x, _finishedScale.y * p, _finishedScale.z);
                _modelRoot.localPosition = new Vector3(_finishedOffset.x, _finishedOffset.y * p, _finishedOffset.z);
            }

            if (townLevel != _appliedLevel)
            {
                _appliedLevel = townLevel;
                if (_level2Decor != null) _level2Decor.SetActive(townLevel >= 2);
                if (_level3Decor != null) _level3Decor.SetActive(townLevel >= 3);
            }
        }

        // Called once per simulation change, including guest snapshots. Never consult an
        // opponent's private production orders or reveal units concealed by fog.
        internal void Observe(SimBuilding b,FordGameHost host,int viewer,bool spectating)
        {
            if(_model==null || !_ready || !_model.Has("Action") || Kind=="trap") return;
            bool own=viewer<0 || Side==viewer;
            bool privateOrders=!spectating && own;
            bool producing=privateOrders && Kind!="gate" && b.Queue.Count>0 && !b.Queue[0].Blocked;
            bool working=producing || (Kind switch
            {
                "farm" or "market" or "quarry" or "ore" or "lumber" or "dock" or "house" => true,
                "mine" => host.State.Config.Mode!=MatchMode.Lords || Nearby(host,viewer,3),
                "gate" => !b.GateLocked && Nearby(host,viewer,3),
                "clinic" or "shipyard" or "smith" => Nearby(host,viewer,4+b.Level),
                "granary" or "relayPost" => Nearby(host,viewer,3),
                "tower" => own && Nearby(host,viewer,8),
                "beacon" => own && Nearby(host,viewer,13+b.Level),
                "base" => own && (privateOrders && host.State.Players[Side].UpgradeSeconds>0 || Nearby(host,viewer,6)),
                "drillGround" => privateOrders && TrainingNearby(host.State),
                _ => false
            });
            if(_working==working) return;
            _working=working;
            if(Kind=="archery" && !working) _model.Sample("Build",1f);
            _sampleWait=0;
        }

        private bool TrainingNearby(SimState state)
        {
            foreach(var site in state.Buildings)
                if(site.Side==Side && site.Kind!="base" && site.Hp>0 && site.Ready &&
                   site.Queue.Count>0 && !site.Queue[0].Blocked && Vec2.Distance(site.Pos,_plot)<=10) return true;
            return false;
        }

        private bool Nearby(FordGameHost host,int viewer,double range)
        {
            bool alert=Kind is "tower" or "beacon" or "base";
            foreach(var u in host.State.Units)
            {
                if(u.Hp<=0 || (alert ? u.Side==Side : u.Side!=Side)) continue;
                if(viewer>=0 && u.Side!=viewer && !host.IsVisible(viewer,u.Pos)) continue;
                if(!alert && (Kind=="shipyard" ? u.Role!=UnitRole.Boat : u.Role==UnitRole.Boat)) continue;
                if((Kind=="clinic" || Kind=="shipyard") && u.Hp>=u.MaxHp) continue;
                if(Vec2.Distance(u.Pos,_plot)<=range) return true;
            }
            return false;
        }

        internal void Collapse(bool settled)
        {
            if (_model == null) return;
            _ruined = true;
            WitnessedFall = !settled;
            ImpactDelay = Mathf.Max(0f, .85f - _damage) / .68f + .14f;
            _ready = true;
            _goal = 1f;
            _working = false;
            _model.Sample("Build", 1f);
            if (settled) _damage = 1f;
            _model.SetStructuralDamage(_damage, 0);
        }

        internal void Animate(float elapsed,bool strategic)
        {
            if(_model==null || !_ready || Kind=="trap") return;
            if (_ruined && _damage >= 1f)
            {
                if (_distantRuin != strategic)
                {
                    _distantRuin = strategic;
                    _model.SetStructuralDamage(1f, 0, strategic);
                }
                return;
            }
            if(elapsed<=0) return;
            _clock+=elapsed;
            bool changing = _damage != _goal;
            if (changing)
            {
                float rate = _damage >= .85f && _ruined ? .33f : _goal < _damage ? .38f : .68f;
                _damage = Mathf.MoveTowards(_damage, _goal, elapsed * rate);
            }
            float sway = _damage >= .85f && !_ruined && !strategic && _renderer != null && _renderer.isVisible
                ? .011f * Mathf.Sin(7.1f * _clock) + .004f * Mathf.Sin(15.7f * _clock) : 0;
            if (changing || _lastSway != sway)
            {
                _lastSway = sway;
                _model.SetStructuralDamage(_damage, sway);
            }
            if (_ruined) return;
            // The fracture pivots use the rest pose. Keep working gate leaves
            // functional until the breach, but stop rotating broken machinery.
            if (Kind != "gate" && _damage > .20f)
            {
                if (_sampleWait >= 0) _model.Sample("Build", 1f);
                _sampleWait = -1f;
                return;
            }
            if(Kind=="gate")
            {
                // Gate leaves finish opening at 31% of Action. Reverse this segment
                // after the last friendly unit clears the passage.
                _gateTime=Mathf.MoveTowards(_gateTime,_working ? .31f : 0f,2f*elapsed/_model.Duration("Action"));
            }
            _sampleWait-=Time.unscaledDeltaTime;
            if(_sampleWait>0 || _renderer!=null && !_renderer.isVisible) return;
            _sampleWait=strategic ? .2f : .04f;
            if(Kind=="gate" && _gateTime>0) _model.Sample("Action",_gateTime);
            else
            {
                string clip=_working ? "Action" : "Idle";
                if(_model.Has(clip)) _model.Sample(clip,Mathf.Repeat(_clock/_model.Duration(clip),1f));
            }
        }

        // A trap is removed on the hit tick. Keep the jaws briefly only if an actual,
        // locally reported strike occurred at this visible plot.
        internal bool SpringTrap(FordGameHost host,int viewer,long previousTick)
        {
            if(Kind!="trap" || !_ready || _model==null || !host.IsVisible(viewer,_plot)) return false;
            foreach(var ev in host.State.Events)
            {
                if(ev.Side!=viewer || ev.Tick<=previousTick || ev.Code!="snare" || !ev.Pos.Equals(_plot)) continue;
                _clock=.22f;
                return true;
            }
            return false;
        }

        internal bool AdvanceTrap(FordGameHost host,int viewer,float elapsed)
        {
            _clock+=elapsed/_model.Duration("Action");
            if(_clock>=.60f || !host.IsVisible(viewer,_plot)) return false;
            _model.Sample("Action",_clock);
            return true;
        }

        private GameObject BuildOutskirtRing(string groupName, GameObject prefab, Vector3[] offsets, float size)
        {
            var group = new GameObject(groupName);
            group.transform.SetParent(transform, false);
            for (int i = 0; i < offsets.Length; i++)
            {
                var h = Instantiate(prefab, group.transform);
                h.transform.localPosition = offsets[i];
                h.transform.localRotation = Quaternion.Euler(0f, i * 95f + 25f, 0f);
                EnvironmentPropPlacer.NormalizeScale(h, size);
            }
            return group;
        }
    }
}
