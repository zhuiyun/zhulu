using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Actor roots remain at simulation ground level. Models and their authored
    // animation tracks are children so the clips cannot overwrite path movement.
    public sealed class UnitVisualActor : MonoBehaviour
    {
        public int UnitId;
        public int Side;

        private GameObject _modelRoot;
        private HanUnitMotion _han;
        private NeutralRig _neutral;
        private bool _running;
        private float _gaitDistance;
        private void OnDestroy() => _neutral?.Release();
        private HanSpriteActor _sprite;
        private LineRenderer _ring, _counter;
        private ParticleSystem _dust;
        private SoldierMotion _motion;
        private MountedRig _mount;
        private CombatTransfer _combat;
        private SiegeMotion _mechanism;
        private HanRoster.Entry _entry;
        private Color _tint;
        private bool _wrecked;
        private ArtCatalog _catalog;
        private bool _armoured, _strategic, _fighting;
        private float _distance, _elapsed, _swingTime;
        private long _lastAttack, _lastAbility;
        private float _aidTime=10;
        private int _aidCooldown;
        private float _lastHp=-1, _hitTime=10, _fallProgress;
        private bool _siege, _mounted, _boat;
        private Vector3 _neutralOffset;
        private Quaternion _neutralRotation;
        private float _sampleWait;
        private bool _missedPose, _lastWalking;
        private float _stepHold;
        private static readonly Plane[] ViewPlanes = new Plane[6];
        private static int _viewFrame = -1;
        private static bool _hasCamera;
        private static Quaternion _viewRotation;

        private bool _awaitingRig;
        internal bool DetailedModelVisible => _modelRoot != null && _modelRoot.activeInHierarchy &&
            !_strategic && InView(transform.position);

        public void Initialize(SimUnit unit, Era era, ArtCatalog catalog, string faction = null, bool deferRig = false)
        {
            UnitId = unit.Id;
            Side = unit.Side;
            _catalog = catalog;
            _elapsed = UnitId * 0.137f;
            // FiredAt is in simulation ticks. A newly revealed actor may be mid-swing.
            _lastAttack=0;
            _lastAbility=0;
            _aidCooldown=era==Era.Industry ? 240 : 10;
            _swingTime=10;
            _tint = HanStyle.FactionColor(faction, unit.Side);
            _boat=unit.Kind=="gunboat";
            _awaitingRig = deferRig;
            if (!deferRig) CreateRig(unit, era, catalog, faction);
            transform.rotation = Heading(unit.Facing);
            if (catalog == null) return;
            if (!deferRig) CreateRing(unit);
            _counter = MakeOutline("Direction", _tint, 0.44f, 4);
            _counter.SetPositions(new[] {
                new Vector3(0,1.35f,1.6f), new Vector3(-1.25f,1.35f,-1),
                new Vector3(0,1.35f,-0.5f), new Vector3(1.25f,1.35f,-1)
            });
            UpdateCounter();
        }

        private void CreateRig(SimUnit unit, Era era, ArtCatalog catalog, string faction)
        {
            if(unit.Neutral!=NeutralRole.None)
            {
                _neutral=new NeutralRig(unit.Neutral,transform,.56f);
                _modelRoot=_neutral.Root;
                return;
            }
            // A mounted rig includes its horse. Crewed vehicles include their
            // operator. Never layer the old sprite, wardrobe or rider on either.
            var model = catalog != null && catalog.HanModelMaterial != null
                ? HanModelInstance.Create(HanModelIds.Unit(unit,era), transform, catalog.HanModelMaterial)
                : null;
            if (model != null)
            {
                model.SetTeam(_tint);
                _modelRoot=model.Root;
                _han=new HanUnitMotion(model,unit,_elapsed);
                _mounted=_han.Mounted;
                _siege=_han.Vehicle;
            }
            else
            {
                if (catalog != null) _catalog = catalog.Fallback();
                InitializeFallback(unit,era,_catalog,faction);
            }
        }

        private void CreateRing(SimUnit unit)
        {
            _ring = MakeOutline("Selection", _tint, 0.08f, 28);
            float radius = _mounted || unit.Role == UnitRole.Cavalry || unit.Role == UnitRole.Cart ? 1.28f : 0.86f;
            if (_han != null && _siege) radius=_han.SelectionRadius;
            for (int i = 0; i < 28; i++)
            {
                float phase = i * (Mathf.PI * 2f / 28f);
                _ring.SetPosition(i, new Vector3(Mathf.Sin(phase) * radius, 0.11f, Mathf.Cos(phase) * radius));
            }
            _ring.enabled = false;
        }

        // Large AI battles keep one marker per visible unit. Entering a close
        // view builds the rigs over several frames, independently of simulation
        // ticks. Hidden actors are still removed by the normal visibility pass.
        internal bool PrepareArmyView(SimUnit unit, Era era, string faction, Vector3 position,
            bool strategic, bool selected, bool near, bool snap, ref int standard, ref int priority)
        {
            if (!InView(position))
            {
                if (gameObject.activeSelf)
                {
                    CancelFlight();
                    gameObject.SetActive(false);
                }
                return false;
            }
            if (!gameObject.activeSelf || snap)
            {
                // A camera cut or a paused snapshot must not retain the last
                // on-screen position when there is no time left to interpolate.
                transform.position = position;
                transform.rotation = Heading(unit.Facing);
                if (!gameObject.activeSelf) gameObject.SetActive(true);
                _lastWalking = false;
                _stepHold = 0;
                _missedPose = true;
            }
            if (strategic) return true;
            if (_awaitingRig)
            {
                // Reserve extra work for the action without starving other ranks.
                if ((near || unit.Engaged) && priority > 0) priority--;
                else if (standard > 0) standard--;
                else if (!selected) return true;
                _awaitingRig = false;
                CreateRig(unit, era, _catalog, faction);
                UpdateCounter();
                _missedPose = true;
            }
            if (selected && _ring == null && _catalog != null) CreateRing(unit);
            return true;
        }

        private void InitializeFallback(SimUnit unit, Era era, ArtCatalog catalog, string faction)
        {
            _entry=catalog?.Troops?.Find(era,unit.Kind);
            GameObject prefab = catalog != null ? catalog.GetUnitPrefab(era, unit.Side, unit, faction) : null;
            var rig=_entry?.Skeleton;
            bool vehicle=prefab!=null && HanSpriteActor.HasCrew(unit.Kind) &&
                (rig is HanRoster.Rig.Engine or HanRoster.Rig.Cart or HanRoster.Rig.Ship ||
                 prefab==catalog.Trebuchet || prefab==catalog.Ram || prefab==catalog.Gunboat);
            _sprite=HanSpriteActor.TryCreate(transform,unit,era,vehicle ? (_entry?.Height ?? 3.6f) : 0);
            _mounted=_sprite?.Mounted == true;
            if (prefab != null && (_sprite == null || vehicle))
            {
                _modelRoot = Instantiate(prefab, transform, false);
                _modelRoot.name = "Model3D";
                _modelRoot.transform.localPosition = Vector3.zero;
                _mounted=rig==HanRoster.Rig.Horse || prefab==catalog.Warhorse;
                _siege=rig is HanRoster.Rig.Engine or HanRoster.Rig.Cart or HanRoster.Rig.Ship ||
                    prefab==catalog.Trebuchet || unit.Kind=="ram" || _boat;
                float yaw=_entry?.Yaw ?? (_boat || prefab==catalog.Pikeman ? 180 : 0);
                float height=_entry?.Height ?? (_boat ? 3.45f : _siege ? 3.6f : _mounted ? 2.36f : 1.88f);
                _modelRoot.transform.localRotation=Quaternion.Euler(0,yaw,0);
                _motion = new SoldierMotion(_modelRoot, catalog.ClipsFor(prefab), _mounted);
                _motion.Sample(false, false, false, _elapsed, 0, 0);
                if (_siege)
                {
                    EnvironmentPropPlacer.NormalizeScale(_modelRoot,height);
                    if(_entry?.Wreck!=null) _mechanism=new SiegeMotion(_modelRoot);
                }
                else
                {
                    EnvironmentPropPlacer.NormalizeHeight(_modelRoot,height);
                    _motion.SetProportions(_modelRoot,prefab,catalog,rig);
                }
                _armoured=prefab==catalog.EastGuard;
                if (_armoured && prefab != catalog.MeleeReference)
                    SoldierMotion.EquipGuard(_modelRoot, catalog.MeleeReference, false);
                _neutralOffset=_modelRoot.transform.localPosition;
                _neutralRotation=_modelRoot.transform.localRotation;
                catalog.Dress(_modelRoot, _tint);
                if (_mounted && ArtCatalog.HasRider(unit) && catalog.EastGuard != null)
                    _mount = new MountedRig(_modelRoot, catalog, _tint, height);
                if ((_mount!=null || _armoured || rig==HanRoster.Rig.Lamellar) &&
                    catalog.CombatFor(transform.parent) is CombatSource source)
                    _combat=new CombatTransfer(_mount?.Rider ?? _modelRoot,source,unit.Kind,_mount!=null);
            }
            else if (_sprite == null) Debug.LogWarning("[Zhulu] Missing unit art: " + unit.Kind);
        }

        internal void GroundNeutral(FordMapSim map,long tick)
        {
            if(_neutral==null || _strategic) return;
            var pos=transform.position;
            pos.y=TerrainMeshBuilder.Surface(map,TerrainMeshBuilder.WorldToSim(pos),tick);
            float support=_neutral.Support(pos,transform.rotation,null,map,tick);
            _modelRoot.transform.localPosition=Vector3.up*(pos.y+support-transform.position.y);
        }

        internal void CancelFlight() => _han?.CancelFlight();

        internal float PrepareMissile(SimUnit unit, ref Vector3 start)
        {
            if (_han == null) return 0;
            return _han.PrepareMissile(unit.FiredAt, Heading(unit.Facing), ref start);
        }

        private void UpdateCounter()
        {
            if (_counter == null) return;
            _counter.enabled = _strategic || _modelRoot == null;
            if (_sprite == null || _modelRoot != null) return;
            // A small facing chevron carries faction colour without tinting the art.
            _counter.transform.localScale = _strategic ? Vector3.one : Vector3.one * .22f;
            _counter.transform.localPosition = _strategic ? Vector3.zero :
                new Vector3(0, -.15f, _mounted ? .88f : .55f);
        }

        public void UpdateVisual(Vector3 targetPos, bool moving, bool selected, bool strategicZoom, float lerpFactor, SimUnit state = null, int detail=2, float speed=1f, long tick=0, Color? rangeTint=null, bool crowd=false, SimResource workTarget=null)
        {
            Vector3 delta = targetPos - transform.position;
            delta.y = 0;
            Quaternion heading = state != null ? Heading(state.Facing) :
                delta.sqrMagnitude > 0.0005f ? Quaternion.LookRotation(delta) : transform.rotation;
            if(workTarget!=null && state!=null)
            {
                var toward=new Vector3((float)(workTarget.Pos.X-state.Pos.X),0,(float)(workTarget.Pos.Y-state.Pos.Y));
                if(toward.sqrMagnitude>.0001f) heading=Quaternion.LookRotation(toward);
            }
            if (speed <= 0) lerpFactor = 0;
            transform.rotation = Quaternion.Slerp(transform.rotation, heading, lerpFactor);
            transform.position = Vector3.Lerp(transform.position, targetPos, lerpFactor);
            if (_ring != null)
            {
                _ring.enabled = !strategicZoom && (selected || rangeTint.HasValue);
                if (_ring.enabled) _ring.startColor = _ring.endColor = selected ? _tint : rangeTint.Value;
            }
            if (_modelRoot == null && _sprite == null) return;
            if (_strategic != strategicZoom)
            {
                _strategic = strategicZoom;
                if (_modelRoot != null) _modelRoot.SetActive(!strategicZoom);
                if (strategicZoom) _han?.CancelFlight();
                _sprite?.Show(!strategicZoom);
                UpdateCounter();
                if (_mount != null) _mount.Rider.SetActive(!strategicZoom);
            }
            _fighting = state?.Engaged == true;
            float elapsed=Time.unscaledDeltaTime*Mathf.Max(0,speed);
            _elapsed+=elapsed;
            _hitTime+=elapsed;
            if(state!=null)
            {
                if(_lastHp>(float)state.Hp) _hitTime=0;
                _lastHp=(float)state.Hp;
            }
            // A route can disappear on the last simulation tick while the
            // rendered unit is still approaching. Measure rendered travel.
            float travel=delta.magnitude*Mathf.Clamp01(lerpFactor);
            if(elapsed>0)
            {
                if(travel>.0005f && (moving || delta.sqrMagnitude>.0004f))
                    _stepHold=(float)FordGameHost.StepSeconds+.015f;
                else _stepHold=Mathf.Max(0,_stepHold-elapsed);
            }
            bool walking=_stepHold>0 && !(_fighting && state.FiredAt==tick && tick>0);
            bool gaitChanged=walking!=_lastWalking;
            if(_han!=null) _han.WorkTarget=workTarget?.Kind;
            _distance += travel;
            if (elapsed>0) _lastWalking=walking;
            if(_neutral!=null && elapsed>0)
            {
                // Pick the gait at departure. Don't flip between walk and run
                // as the render interpolator eases between simulation ticks.
                if(walking && gaitChanged) _running=moving && travel/elapsed>1.05f;
                if(walking) _gaitDistance+=travel;
                else _gaitDistance=0;
            }
            _han?.Advance(state,walking,travel,elapsed,tick);
            _swingTime+=elapsed;
            _aidTime+=elapsed;
            if(state!=null && state.FiredAt>_lastAttack)
            {
                _lastAttack=state.FiredAt;
                _swingTime=Mathf.Max(0,(float)((tick-_lastAttack)*FordGameHost.StepSeconds));
            }
            if(state!=null && state.AbilityAt>_lastAbility)
            {
                _lastAbility=state.AbilityAt;
                _aidTime=Mathf.Max(0,(float)((tick-_lastAbility+_aidCooldown)*FordGameHost.StepSeconds));
            }
            // Keep the gait and combat phase even off screen. Skip sampling
            // and particles until the unit approaches the edge of the view.
            if (strategicZoom || !InView(transform.position))
            {
                if (elapsed>0) _missedPose=true;
                if (_dust != null && _dust.isPlaying) _dust.Stop();
                return;
            }
            if(_neutral!=null)
            {
                int clip=walking ? (_running ? NeutralRig.Run : NeutralRig.Walk) :
                    _hitTime<.26f ? NeutralRig.Hit :
                    _swingTime<_neutral.Duration(NeutralRig.Action) ? NeutralRig.Action : NeutralRig.Idle;
                _neutral.Sample(clip,clip==NeutralRig.Hit ? _hitTime : clip==NeutralRig.Action ? _swingTime : _elapsed,_gaitDistance);
                return;
            }
            _han?.SetCrowd(crowd);
            if (_missedPose)
            {
                // A paused camera may return to a unit whose last visible pose
                // was several simulated seconds ago. Refresh once, then freeze.
                _missedPose=false;
                _sampleWait=0;
                if (speed<=0) _han?.Sample(state,_lastWalking,_elapsed,_swingTime,_lastAttack,_hitTime,_aidTime,tick);
            }
            _sprite?.FaceCamera(_viewRotation,transform.forward);
            if (speed <= 0)
            {
                if (_dust != null && _dust.isPlaying) _dust.Stop();
                return;
            }
            _sampleWait-=Time.unscaledDeltaTime;
            bool releasing=_han?.ReleaseDue(_lastAttack,_swingTime)==true;
            // Selection rings update immediately above. Selecting an army must
            // not switch every visible rig to full-rate animation on mobile.
            if(!gaitChanged && _sampleWait>0 && _swingTime>elapsed && _hitTime>0 && !releasing) return;
            _sampleWait=detail==1 ? .08f : detail==2 ? .035f : 0;
            if (!_boat && detail>1 && walking && _dust == null && _catalog?.Dust != null) _dust = CreateMarchDust();
            if (_dust != null)
            {
                if (walking && detail>1 && !_dust.isPlaying) _dust.Play();
                else if ((!walking || detail==1) && _dust.isPlaying) _dust.Stop();
            }
            if (_han != null)
            {
                _han.Sample(state,walking,_elapsed,_swingTime,_lastAttack,_hitTime,_aidTime,tick);
                return;
            }
            float duration=state?.Kind switch {
                "breaker" or "crossbow" or "ram" => 1.32f,
                "tide" or "bow" or "gunboat" => 1.02f, _ => .83f
            };
            float phase=Mathf.Clamp01(_swingTime/duration);
            bool attacking=phase<1 && !walking;
            bool braced=state!=null && _armoured && !walking && !attacking && state.Stationary>=20;
            bool supporting=state!=null && (state.Work is "build" or "gather" ||
                state.Kind=="medic" && _aidTime<.94f ||
                tick>0 && state.HelpingTick==tick ||
                state.Kind=="watch" && state.Stationary>=20 && Mathf.Repeat(_elapsed,4.2f)<1f ||
                state.Kind is "drum" or "music" && Mathf.Repeat(_elapsed,3.3f)<1.25f);
            bool hit=_hitTime<.24f && (!attacking || phase>.45f);
            bool sprint=_mounted && walking && delta.sqrMagnitude>.10f;
            float actionClock=state?.Kind=="medic" && supporting ? _aidTime : _elapsed;
            _sprite?.Sample(walking,attacking,supporting,actionClock,_distance,phase,_hitTime);
            if (_modelRoot == null) return;
            _motion.Sample(walking,attacking && !_siege,supporting,
                actionClock,_distance,phase,braced,sprint,!sprint && (_mounted || !_fighting && delta.sqrMagnitude<.035f));
            bool nativeHit=hit && _motion.Hit(_hitTime/.24f);
            _mechanism?.Pose(_distance,phase);
            if(_siege || _hitTime<.4f || _modelRoot.transform.localRotation!=_neutralRotation)
            {
                float shock=!nativeHit && _hitTime<.28f ? Mathf.Sin(Mathf.PI*_hitTime/.28f) : 0;
                float thrust=_siege && attacking ? Mathf.Sin(Mathf.PI*Mathf.Clamp01(_swingTime/.42f)) : 0;
                _modelRoot.transform.localRotation=Quaternion.Euler(-shock*6-thrust*(_mechanism==null ? 4 : 1),0,0)*_neutralRotation;
                _modelRoot.transform.localPosition=_neutralOffset+Vector3.forward*((state?.Kind=="ram" ? .36f : -.15f)*thrust-shock*.09f);
            }
            if(_boat)
            {
                float roll=Mathf.Sin(_elapsed*2.15f);
                _modelRoot.transform.localPosition+=Vector3.up*(.055f*roll-.16f);
                _modelRoot.transform.localRotation=Quaternion.Euler(Mathf.Cos(_elapsed*1.47f),0,roll*2.5f)*_modelRoot.transform.localRotation;
            }
            _mount?.Sync();
            if(_combat!=null && (hit || attacking || braced))
                _combat.Apply(hit ? _hitTime/.24f : braced ? Mathf.Repeat(_elapsed,1) : phase,braced,hit);
        }

        internal bool Fall(float seconds)
        {
            if ((_modelRoot==null && _sprite==null) || _strategic || !InView(transform.position)) return true;
            _fallProgress+=seconds/(_neutral?.Duration(NeutralRig.Fall) ?? .84f);
            if(_ring!=null) _ring.enabled=false;
            if(_counter!=null) _counter.enabled=false;
            if(_dust!=null && _dust.isPlaying) _dust.Stop();
            if(_neutral!=null)
            {
                _modelRoot.transform.localPosition=Vector3.zero;
                _neutral.Sample(NeutralRig.Fall,_fallProgress*_neutral.Duration(NeutralRig.Fall),0);
                return _fallProgress>=1;
            }
            if (_han != null)
            {
                _han.Fall(Mathf.Clamp01(_fallProgress));
                return _fallProgress>=1;
            }
            _sprite?.Fall(_fallProgress,_viewRotation);
            if (_modelRoot==null) return _fallProgress>=1;
            if(_entry?.Wreck!=null)
            {
                if(!_wrecked)
                {
                    _wrecked=true;
                    _modelRoot.SetActive(false);
                    var wreck=Instantiate(_entry.Wreck,transform,false);
                    wreck.transform.localRotation=_neutralRotation;
                    wreck.transform.localPosition=Vector3.zero;
                    EnvironmentPropPlacer.NormalizeScale(wreck,_entry.Height);
                    _catalog.Dress(wreck,_tint);
                }
                return _fallProgress>=1;
            }
            if(_boat)
            {
                _modelRoot.transform.localPosition=_neutralOffset-Vector3.up*(_fallProgress*1.7f);
                _modelRoot.transform.localRotation=Quaternion.Euler(12*_fallProgress,0,46*_fallProgress)*_neutralRotation;
                return _fallProgress>=1;
            }
            bool animated=_motion.Fall(_fallProgress);
            if(!animated && !_mounted && _combat!=null)
            {
                _motion.Sample(false,false,false,_elapsed,0,0);
                animated=_combat.Apply(_fallProgress,falling:true);
            }
            if(!animated)
            {
                float p=Mathf.SmoothStep(0,1,Mathf.Clamp01(_fallProgress*1.4f));
                _modelRoot.transform.localRotation=Quaternion.Euler(-8*p,0,82*p)*_neutralRotation;
                _modelRoot.transform.localPosition=_neutralOffset+Vector3.up*(.28f*p);
            }
            if(_mount!=null)
            {
                _mount.Sync();
                _mount.Rider.transform.localRotation=Quaternion.Euler(-28*_fallProgress,0,64*_fallProgress);
                _combat?.Apply(_fallProgress,falling:true);
            }
            return _fallProgress>=1;
        }

        private static bool InView(Vector3 position)
        {
            if (_viewFrame != Time.frameCount)
            {
                _viewFrame = Time.frameCount;
                Camera camera = Camera.main;
                _hasCamera = camera != null;
                _viewRotation = _hasCamera ? camera.transform.rotation : Quaternion.identity;
                if (_hasCamera) GeometryUtility.CalculateFrustumPlanes(camera, ViewPlanes);
            }
            // Include the rider, raised weapons and a small pre-roll margin.
            return !_hasCamera || GeometryUtility.TestPlanesAABB(ViewPlanes,
                new Bounds(position + Vector3.up * 1.5f, new Vector3(7f, 6f, 7f)));
        }

        private static Quaternion Heading(double radians) =>
            Quaternion.Euler(0, 90f - (float)radians * Mathf.Rad2Deg, 0);

        private LineRenderer MakeOutline(string label, Color color, float width, int count)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _catalog.Markers;
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = count;
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = color;
            line.numCornerVertices = 2;
            return line;
        }

        private ParticleSystem CreateMarchDust()
        {
            var go = new GameObject("MarchDust");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0, 0.15f, -0.35f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = _catalog.Dust;
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.75f;
            main.startSpeed = 0.5f;
            main.startSize = 0.7f;
            main.maxParticles = 8;
            main.startColor = new Color(0.76f, 0.70f, 0.56f, 0.36f);
            var emission = ps.emission;
            emission.rateOverTime = 7f;
            return ps;
        }
    }
}
