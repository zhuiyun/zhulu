using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // A single clip drives the whole rig, including harnesses, mounts and crew.
    // Time comes from the scene's simulation clock, never an independent Animator.
    internal sealed class HanUnitMotion
    {
        private readonly HanModelInstance _model;
        private readonly Transform _root, _round;
        private readonly string _kind;
        private readonly bool _boat;
        private readonly float _attackSeconds, _release, _scale, _restDelay;
        private readonly Vector3 _launchPoint;
        private long _externalShot;
        private float _stride, _pace, _calm, _cargoAge=10;
        private int _cargo;
        private bool _running, _awaitingRelease;

        bool _crowd;
        internal void SetCrowd(bool reduced)
        {
            _crowd=reduced;
            _model.SetCrowd(reduced);
            if(reduced && !Vehicle) _root.localPosition=Vector3.zero;
        }

        internal string WorkTarget { get; set; }
        internal bool Mounted { get; }
        internal bool Vehicle { get; }
        internal float SelectionRadius { get; }

        internal HanUnitMotion(HanModelInstance model, SimUnit unit, float clock)
        {
            _model=model;
            _root=model.Root.transform;
            _kind=unit.Kind;
            _boat=unit.Role==UnitRole.Boat;
            _cargo=unit.Cargo;
            _stride=Mathf.Repeat(unit.Id*.381966f,1f);
            Mounted=model.Has("Trot");
            Vehicle=model.Has("Move");
            _attackSeconds=_kind switch
            {
                "breaker" or "crossbow" or "ram" => 1.32f,
                "tide" or "bow" or "gunboat" => 1.02f,
                _ => .83f
            };
            _restDelay=13+(unit.Id%13)*.61f;
            // Fit the travel footprint, not the height of a flag or a raised arm.
            var size=model.RestBounds.size;
            float span=Mathf.Max(size.x,size.z);
            _scale=Vehicle ? Mathf.Min(1f, (_boat ? 4.9f : 3.7f)/Mathf.Max(span,.01f)) : 1f;
            _root.localScale=Vector3.one*_scale;
            SelectionRadius=Mathf.Max(1.28f,size.x*_scale*.54f);

            // The short studio projectile belongs to the mesh. Read its release
            // point from the actual clip once so the long flight can start there.
            if (Vehicle && (_kind is "breaker" or "crossbow"))
            {
                _round=model.Bone(_kind=="breaker" ? "Shot" : "Bolt");
                if (_round!=null)
                {
                    _release=_kind=="breaker" ? .47f : .511f;
                    model.Sample("Action",_release);
                    _launchPoint=_root.parent.InverseTransformPoint(_round.position);
                }
            }
            Loop("Idle",clock);
            if (_boat) SetHull(clock,10f);
        }

        // Called only after the battle's visibility and effects budget checks.
        internal float PrepareMissile(long firedAt, Quaternion heading, ref Vector3 start)
        {
            if (_round==null) return 0;
            _externalShot=firedAt;
            _awaitingRelease=true;
            start+=heading*_launchPoint;
            return _release*_attackSeconds;
        }

        // The strategic overlay clears the flight pool, so a subsequent
        // close-up should show the built-in action again.
        internal void CancelFlight()
        {
            _awaitingRelease=false;
            _externalShot=0;
        }

        // A low-detail sample period can span several display frames. Force
        // one sample at release so the local rock and its flight never overlap.
        internal bool ReleaseDue(long attackTick, float swing)
        {
            if (!_awaitingRelease || _externalShot!=attackTick || swing<_release*_attackSeconds)
                return false;
            _awaitingRelease=false;
            return true;
        }

        // Advance distance even when hidden. Culling only skips bone evaluation.
        internal void Advance(SimUnit state, bool walking, float travel, float dt, long tick)
        {
            if (dt<=0) return;
            _cargoAge+=dt;
            if (state!=null && _cargo!=state.Cargo)
            {
                _cargo=state.Cargo;
                _cargoAge=0;
            }
            _calm=!walking && state!=null && !state.Engaged && state.Order==CommandType.Stop &&
                string.IsNullOrEmpty(state.Work) && state.Stationary>=10 &&
                state.HelpingTick!=tick && tick-state.LastCombatTick>80 ? _calm+dt : 0;
            if (!walking)
            {
                _pace=0;
                _running=false;
                return;
            }
            // Filter the fixed simulation steps before selecting a gait. Changing
            // between walking and running must not reset the current footfall.
            _pace=Mathf.Lerp(_pace,Mathf.Min(7f,travel/dt),1-Mathf.Exp(-dt*7));
            _running=state?.Pursuing==true || state?.Order==CommandType.Advance ||
                _pace>(Mounted || Vehicle ? (_running ? 2.85f : 3.15f) : (_running ? 1.35f : 1.65f));
            float stride=Vehicle ? (_boat ? 5.4f : 3.35f)*_scale :
                Mounted ? (_running ? 2.75f : 2.1f) : (_running ? 1.16f : .72f);
            _stride=Mathf.Repeat(_stride+travel/stride,1f);
        }

        float _lastSample, _interval;
        private void Pose(string name,float phase,int job=-1)
        {
            // Keep siege projectile release and hit timing exact.
            if(Vehicle) _model.Sample(name,phase);
            else
            {
                _model.Animate(name,phase,_interval,job);
                if(!_crowd)
                {
                    float lift=_model.SoleHeight()-_model.RestBounds.min.y;
                    float limit=name=="Run" || name=="Gallop" || name=="Charge" ? .035f : .16f;
                    _root.localPosition=Vector3.down*Mathf.Clamp(lift,-.12f,limit);
                }
            }
        }

        internal void Sample(SimUnit state, bool walking, float clock, float swing,
            long attackTick, float hurt, float aid, long tick)
        {
            _interval=Mathf.Max(0,clock-_lastSample);
            _lastSample=clock;
            bool attack=!walking && swing<_attackSeconds;
            if (Vehicle) SetHull(clock,hurt);
            if (attack)
            {
                float phase=swing/_attackSeconds;
                Pose(Vehicle ? "Action" : Mounted ? "RideAttack" : "Attack",phase);
                // Suppress only the flying round. Keep the loaded and reloading
                // poses, and the full short action if no world flight was queued.
                if (_round!=null && _externalShot==attackTick && swing>=_release*_attackSeconds && phase<.8f)
                    _round.localScale=Vector3.one*.001f;
                return;
            }
            if (!Vehicle && hurt<.26f)
            {
                Pose("Hit",hurt/.26f);
                return;
            }
            if (walking)
            {
                string gait=Vehicle ? "Move" : Mounted ?
                    (state!=null && state.RunUp>=2 && state.Pursuing ? "Charge" :
                        _running ? "Gallop" : "Trot") : _running ? "Run" : "Walk";
                Pose(gait,_stride);
                return;
            }
            if (Vehicle)
            {
                float service=_kind switch
                {
                    "watch" or "wagon" => Mathf.Repeat(clock,6f),
                    "porter" or "merchant" => _cargoAge,
                    _ => float.PositiveInfinity
                };
                if (service<_model.Duration("Action") && state?.Engaged!=true)
                    Loop("Action",service);
                else Loop("Idle",clock);
                return;
            }
            if (state!=null && !state.Engaged)
            {
                if (state.Work=="build" && _model.Has("Build")) { Loop("Build",clock); return; }
                if (state.Work=="gather" && _model.Has("Gather"))
                {
                    if(state.Load>0) Loop(_model.Has("Carry") ? "Carry" : "Idle",clock);
                    else if(WorkTarget=="ore" || WorkTarget=="wood")
                    {
                        bool mining=WorkTarget=="ore";
                        string clip=mining ? "Build" : "Attack";
                        Loop(_model.Has(clip) ? clip : "Gather",clock,mining ? 2 : 1);
                    }
                    else Loop(_model.Has("HoeHarvest")?"HoeHarvest":"Gather",clock,0);
                    return;
                }
                if (tick>0 && state.HelpingTick==tick && _model.Has("Repair")) { Loop("Repair",clock); return; }
                if (_kind=="medic" && aid<.94f)
                {
                    Pose(_model.Has("OfferAid") ? "OfferAid" : "WrapBandage",aid/.94f);
                    return;
                }
                if ((_kind is "drum" or "music") && Mathf.Repeat(clock,3.6f)<1.8f)
                {
                    Pose(_model.Has("Rally") ? "Rally" : "Recall",Mathf.Repeat(clock,3.6f)/1.8f);
                    return;
                }
                // Only a genuinely idle unit may rest. The authored Rest clip
                // includes sitting down, the held pose and standing back up.
                if (_calm>=_restDelay)
                {
                    float age=Mathf.Repeat(_calm-_restDelay,29f);
                    if (age<_model.Duration("Rest")) { Loop("Rest",age); return; }
                }
                if (state.Stationary>=15 && _kind=="pike") { Loop("Brace",clock); return; }
                if (state.Stationary>=(state.Prepared ? 10 : 20) && _kind=="guard")
                {
                    Loop("Guard",clock);
                    return;
                }
            }
            Loop(state?.Engaged==true && _model.Has("Combat") ? "Combat" : "Idle",clock);
        }

        private void Loop(string name, float seconds,int job=-1)
        {
            Pose(name,Mathf.Repeat(seconds/Mathf.Max(_model.Duration(name),.001f),1f),job);
        }

        private void SetHull(float clock,float hurt)
        {
            float shock=hurt<.28f ? Mathf.Sin(Mathf.PI*hurt/.28f) : 0;
            float roll=_boat ? Mathf.Sin(clock*2.15f) : 0;
            _root.localPosition=new Vector3(0,_boat ? .045f*roll-.14f : 0,-.09f*shock);
            _root.localRotation=Quaternion.Euler(-5*shock,0,2.3f*roll);
        }

        internal void Fall(float progress)
        {
            if (!Vehicle)
            {
                _model.Sample(Mounted ? "Fall" : "Death",progress);
                return;
            }
            // No legacy wreck prefab. Preserve the machine and its crew as a
            // single silhouette throughout the short collapse or sinking.
            if (_awaitingRelease && _round!=null) _round.localScale=Vector3.one*.001f;
            float p=Mathf.SmoothStep(0,1,progress);
            _root.localRotation=Quaternion.Euler((_boat ? 12 : -9)*p,0,(_boat ? 46 : 21)*p);
            _root.localPosition=Vector3.down*(_boat ? .14f+2.1f*p : .58f*p);
        }
    }
}
