using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using Object=UnityEngine.Object;

namespace Zhulu.Presentation
{
    // Keep animation state local to each displayed unit. A new route restarts
    // its odometer, but the foot that was planted must not switch sides.
    internal struct ActorMotion
    {
        Vector2 _previous;
        float _distance,_phase;
        long _leg;
        bool _walking;

        public void Stop() => _walking=false;
        // A miniature rig can cover several of its own strides per second on
        // the campaign map. Preserve slow steps and cap fast ones at the
        // original animation tempo. Never bank distance for a later frame.
        public static float Cycles(float advance,float stride,float elapsed,float duration) =>
            Math.Min(Math.Max(0,advance)/Math.Max(stride,.05f),Math.Max(0,elapsed)/Math.Max(.1f,duration));

        public float Step(Vector2 point,long leg,float distance,float stride,float offset,float elapsed,float duration)
        {
            float advance=distance;
            if(!_walking) _phase=offset;
            else advance=leg==_leg && distance>=_distance ? distance-_distance : Vector2.Distance(point,_previous);
            _previous=point; _leg=leg; _distance=distance; _walking=true;
            float cycles=_phase+Cycles(advance,stride,elapsed,duration);
            return _phase=cycles-(float)Math.Floor(cycles);
        }
        public static bool Crowd(float height,bool selected,bool reduced) => !selected && height<(reduced?25:18);

    }

    // The simulation already owns the site. Move only the visible survivors,
    // from their last rendered footprints, along a short path around the site.
    internal readonly struct GarrisonWalk
    {
        readonly float[] _path;
        readonly double _start;
        readonly float _length,_speed,_ramp,_duration;
        public bool Active=>_duration>0;
        float Age(double clock)=>Math.Max(0,(float)(clock-_start));
        public bool InProgress(double clock)=>Age(clock)<_duration;
        public GarrisonWalk(float[] path,double start,float speed)
        {
            _path=path;
            _start=start;
            _speed=speed;
            _length=0;
            for(int i=2;i<path.Length;i+=2)
                _length+=Vector2.Distance(new Vector2(path[i-2],path[i-1]),new Vector2(path[i],path[i+1]));
            float run=_length>=.001f && speed>0?_length/speed:0;
            _ramp=Math.Min(.18f,run);
            _duration=run+_ramp;
        }

        public bool Sample(double clock,ref Vector2 target,out Vector2 forward,out float travel)
        {
            forward=default;
            travel=0;
            // Ramp up and down without exceeding the unit's walking pace.
            float age=Age(clock);
            float ramp=_ramp;
            float left=_duration-age;
            if(left<=0)return false;
            travel=age<ramp ? _speed*age*age/(2*ramp) :
                left<ramp ? _length-_speed*left*left/(2*ramp) : _speed*(age-ramp*.5f);
            float remaining=travel;
            var a=new Vector2(_path[0],_path[1]);
            for(int i=2;i<_path.Length;i+=2)
            {
                var b=new Vector2(_path[i],_path[i+1]);
                float span=Vector2.Distance(a,b);
                if(remaining<span || i==_path.Length-2)
                {
                    // A fresh order can move the authoritative pawn during the
                    // walk. Blend into that live position, never an old endpoint.
                    var delta=target-new Vector2(_path[^2],_path[^1]);
                    float t=travel/_length;
                    forward=b-a;
                    target=a+forward*Math.Min(1,remaining/Math.Max(.00001f,span))+delta*(t*t*(3-2*t));
                    return true;
                }
                remaining-=span;
                a=b;
            }
            return false;
        }
    }

    internal sealed partial class WorldAtlasView
    {
        sealed class Actor
        {
            public HanModelInstance Model;
            public double Clock, Seen;
            public Vector3 FrontAnchor,RejoinFrom;
            public long RejoinTick;
            public int WatchSide=int.MinValue;
            public string Clip,Role;
            public RealmJob Battle,March;
            public WorldPawn Pawn;
            // Remember the last wall we aimed at through its destruction tick.
            public WorldBuilding SiegeTarget;
            public long SiegeDue;
            public bool Defending;
            public int Rank;
            public WorldSounds.Motion Sound;
            public ActorMotion Motion;
            public GarrisonWalk Occupation;
            public readonly bool Mounted, Vehicle;
            public double IdleSince=-1;

            public Actor(HanModelInstance model)
            {
                Model=model;
                Mounted=model.Has("Trot");
                Vehicle=model.Has("Move");
                model.Root.GetComponent<SkinnedMeshRenderer>().updateWhenOffscreen=true;
            }

            bool _reduced, _smallMesh;
            int _job=-1;
            float _lift,_pending;

            // Keep root motion, heading, hit tests and footstep audio live. Only
            // resample the distant skeleton and feet at a lower frequency.
            public void Pose(string clip,float phase,float elapsed,int job,float height,bool selected)
            {
                bool reduced=ActorMotion.Crowd(height,selected,_reduced);
                _pending+=elapsed;
                if(reduced && _reduced && Clip==clip && _job==job && _pending<1f/15) return;
                // The screen-space mesh budget is independent of the 15 Hz
                // pose threshold. Keep selected units and siege rigs full size.
                bool small=!selected && !Vehicle && height<(_smallMesh?44:37);
                if(small!=_smallMesh) Model.SetCrowd(small);
                _smallMesh=small;
                _reduced=reduced;
                Clip=clip; _job=job;
                Model.Animate(clip,phase,_pending,job);
                _pending=0;
                if(!Vehicle)
                {
                    float lift=Model.SoleHeight()-Model.RestBounds.min.y;
                    _lift=Mathf.Clamp(lift,-.12f,clip=="Run" || clip=="Gallop" ? .035f : .16f);
                }
            }

            public void Ground(float scale)
            {
                if(!Vehicle) Model.Root.transform.localPosition-=Vector3.up*(scale*_lift);
            }
        }
        readonly Dictionary<int,Actor> _actors=new Dictionary<int,Actor>();
        readonly HashSet<int> _actorsSeen=new HashSet<int>();
        readonly List<int> _expiredActors=new List<int>();
        Material _actorMaterial, _routeMaterial;
        readonly List<LineRenderer> _routes=new List<LineRenderer>();
        readonly List<Vector3> _routePoints=new List<Vector3>(256);
        int _routeCount;

        readonly RealmState.FieldContacts _crossings=new();

        void BeginActors()
        {
            _actorsSeen.Clear(); _routeCount=0; BeginCombat();
            _realm.FindContacts(_crossings,_realm.Time-_realm.Time%2,_clock);
        }

        readonly HashSet<string> _missingActors=new HashSet<string>();
        void DrawSimplePawn(WorldPawn pawn,float x,float y,float ground)
        {
            string mesh=pawn.Kind==WorldPawnKind.Farmer?"Farmer":pawn.Kind==WorldPawnKind.Scout?"Scout":"Guard";
            int start=_used;
            Instance(mesh,new Vector3(x,ground,-y),LocalScale*(mesh=="Guard"?1.5f:2f));
            if(_used==start) return;
            _nextUnits.Add(ModelHit(pawn.Id,_instances[_used-1]));
            if(pawn.Arrives>_clock && _selectedPawnIds.Contains(pawn.Id)) DrawRoute(pawn,x,y);
        }

        static float Stature(string role,Actor actor) => role switch
        {
            "guard"=>1.05f, "pike"=>1.08f, "bow"=>1.03f,
            _=>actor.Mounted?1.65f:actor.Vehicle?CombatSlot.EngineHeight(role):1f
        };

        void DrawActor(WorldPawn pawn,float x,float y,float ground,Vector3 approach,float regroup)
        {
            if(!_art.ReadyAt(x,y)) return;
            if(!_actors.TryGetValue(pawn.Id,out var actor))
            {
                string key=pawn.Kind==WorldPawnKind.Farmer?"C_farmer":pawn.Kind==WorldPawnKind.Scout?"K_scout":"K_"+(string.IsNullOrEmpty(pawn.Troop)?"guard":pawn.Troop);
                var model=_missingActors.Contains(key) ? null : HanModelInstance.Create(key,_root.transform,_actorMaterial);
                if(model==null)
                {
                    _missingActors.Add(key);
                    DrawSimplePawn(pawn,x,y,ground);
                    return;
                }
                model.Root.layer=AtlasLayer;
                model.SetTeam(WatchColor(_realm.Player));
                actor=new Actor(model) {Clock=_clock};
                _actors[pawn.Id]=actor;
            }
            _actorsSeen.Add(pawn.Id); actor.Seen=_clock; actor.Pawn=pawn;
            var root=actor.Model.Root.transform;
            float stature=Stature(pawn.Kind==WorldPawnKind.Army?SoldierRole(pawn):pawn.Troop,actor);
            float size=stature*1.65f*LocalScale/Mathf.Max(.1f,actor.Model.RestBounds.size.y);
            root.localScale=Vector3.one*size;
            root.localPosition=new Vector3(x,ground-actor.Model.RestBounds.min.y*size,-y);
            actor.Model.Root.SetActive(true);
            bool marching=pawn.Arrives>_clock && pawn.Started<=_clock && _crossings.Clock(pawn,_clock)>=_clock;
            bool moving=regroup>=0 ? regroup>0 : marching;
            float elapsed=(float)Math.Max(0,_clock-actor.Clock);
            var direction=Vector3.zero;
            float phase;
            string clip;
            int job=-1;
            bool idle=!moving && pawn.Order==WorldPawnOrder.Idle;
            if(!idle) actor.IdleSince=-1;
            else if(actor.IdleSince<0) actor.IdleSince=_clock;
            if(moving)
            {
                bool running=pawn.Kind==WorldPawnKind.Scout;
                clip=actor.Vehicle?"Move":actor.Mounted?"Gallop":running?"Run":"Walk";
                // Distance along the polyline survives dropped frames, corners
                // and returning to a pawn after the camera has moved away.
                float distance=LegLength(pawn)*_realm.PawnProgress(pawn,_clock);
                if(approach.sqrMagnitude>0 && _approaching.TryGetValue(pawn.Id,out var lane))
                    distance=LegLength(pawn)-lane.Span+Vector2.Distance(new Vector2(x,y),new Vector2(lane.Start.x,-lane.Start.z));
                // Full cycles in model units from the planted foot's travel.
                float stride=actor.Vehicle?3.35f:actor.Mounted?1.65f:running?1.16f:.72f;
                phase=actor.Motion.Step(new Vector2(x,y),regroup>=0 ? -1 : pawn.Started,
                    regroup>=0 ? regroup : distance,stride*size,0,elapsed,actor.Model.Duration(clip));
                _realm.PawnPosition(pawn,_clock+.08,out float nx,out float ny);
                direction=new Vector3(nx-x,0,y-ny);
            }
            else
            {
                actor.Motion.Stop();
                job=pawn.Kind==WorldPawnKind.Farmer && pawn.Order==WorldPawnOrder.Gather
                    ? _realm.WorkerResource(pawn.Worker) : -1;
                if((uint)job<3)
                {
                    var xy=_realm.Cells[_realm.Local.Capital].ResourceXY;
                    direction=new Vector3(xy[2*job]-x,0,y-xy[2*job+1]);
                    // Harvest sweep, single chopping stroke, double hammer blow.
                    clip=job==0?"HoeHarvest":job==1?"Attack":"Build";
                    if(!actor.Model.Has(clip)) clip="Gather";
                }
                else clip=pawn.Order==WorldPawnOrder.Build?"Build":"Idle";
                if(pawn.Order==WorldPawnOrder.Attack && (uint)pawn.TargetSite<_realm.Cells.Count)
                    direction=Aim(root.localPosition,WorldPos(_realm.Cells[pawn.TargetSite]),Vector3.forward);
                if(pawn.Order==WorldPawnOrder.Build)
                {
                    var task=_realm.Buildings.Find(b=>b.Worker==pawn.Id && b.Kind=="single");
                    if(task!=null)
                    {
                        int key=task.Objects[0];
                        direction=new Vector3(RealmState.PropX(key)-x,0,y-RealmState.PropY(key));
                        float obstacleSize=_realm.ObjectSize(key);
                        job=obstacleSize==0?0:obstacleSize>0?1:2;
                        clip=job==0?"HoeHarvest":job==1?"Attack":"Build";
                        if(!actor.Model.Has(clip)) clip="Gather";
                    }
                }
                if(!actor.Model.Has(clip)) clip="Idle";
                phase=Mathf.Repeat((float)((_clock-pawn.Arrives)/Mathf.Max(.1f,actor.Model.Duration(clip))%1),1);
            }
            if(approach.sqrMagnitude>0)direction=approach;
            phase=Mathf.Repeat(phase+pawn.Id*.381966f,1);
            if(idle && actor.Model.Has("Rest"))
            {
                double age=_clock-actor.IdleSince-12-pawn.Id%7;
                float duration=actor.Model.Duration("Rest");
                if(age>=0 && age%29<duration)
                {
                    clip="Rest";
                    phase=(float)(age%29)/duration;
                }
            }
            bool engaged=PawnStrike(actor,pawn,x,y,out var beat,out var aim);
            if(engaged)
            {
                actor.IdleSince=-1;
                direction=Aim(root.localPosition,aim,direction);
                var pos=AttackStep(new Vector3(x,ground,-y),direction,beat);
                root.localPosition=pos-Vector3.up*(actor.Model.RestBounds.min.y*size);
                clip=StrikeClip(actor,pawn.Troop);
                phase=beat.Phase;
            }
            if(direction.sqrMagnitude>.000001f)
            {
                var facing=Quaternion.LookRotation(direction,Vector3.up);
                root.localRotation=actor.Clip==null ? facing :
                    Quaternion.RotateTowards(root.localRotation,facing,elapsed*(engaged?540:360));
            }
            actor.Pose(clip,phase,elapsed,job,stature*1.65f*LocalScale*_scale,
                engaged || _selectedPawnIds.Contains(pawn.Id) || _pawnSelection==pawn.Id);
            if(engaged)
            {
                SiegeContact(actor,pawn,root.localPosition,direction,ref aim);
                CombatEffects(beat,pawn.Troop,root.localPosition,aim,direction,0,size);
            }
            Sounds?.Animate(ref actor.Sound,pawn.Id,pawn.Kind==WorldPawnKind.Farmer?"farmer":pawn.Troop??"guard",
                x,y,clip,phase,job,pawn.Order==WorldPawnOrder.Build);
            actor.Clock=_clock;
            Contact(actor.Model.RestBounds,root);
            actor.Ground(size);
            _nextUnits.Add(ModelHit(pawn.Id,actor.Model.RestBounds,root));
            if(!_planning && marching && _selectedPawnIds.Contains(pawn.Id)) DrawRoute(pawn,x,y);
        }

        readonly WatchJobSlots _watchSlots=new WatchJobSlots();

        // Render representatives of actual orders, independent from player picking.
        private void WatchModels()
        {
            int used=0;
            if(_realm.LinkedWorld && _realm.PeerPawns!=null)
            {
                foreach(var peer in _realm.PeerPawns)
                {
                    _realm.PawnPosition(peer,_clock,out float x,out float y);
                    _realm.PawnPosition(peer,_clock+.1,out float nx,out float ny);
                    var facing=new Vector3(nx-x,0,y-ny);
                    bool walk=facing.sqrMagnitude>.000001f;
                    bool farmer=peer.Kind==WorldPawnKind.Farmer;
                    string clip=walk?"Walk":peer.Order==WorldPawnOrder.Gather?"Gather":peer.Order==WorldPawnOrder.Build?"Build":"Idle";
                    int resource=clip=="Gather"?_realm.Powers[_realm.Peer].Gathering[peer.Worker].Resource:-1;
                    WatchActor(farmer?-9000000-peer.Id:9000000+peer.Id,_realm.Peer,new Vector3(x,0,-y),
                        walk?facing:Vector3.forward,clip,ref used,Vector2.Distance(new Vector2(x,y),
                        new Vector2(peer.FromX,peer.FromY)),resource,peer.Kind==WorldPawnKind.Scout?"scout":peer.Troop??"guard");
                    if(used>=24)break;
                }
            }
            foreach(var job in _realm.Jobs)
            {
                if(used>=36)break;
                if(!MarchVisible(job))continue;
                if(job.Kind=="deploy")
                {
                    if(job.Track==null||job.Track.Length<4)continue;
                    _realm.FieldPosition(job,_clock,out float sx,out float sy);
                    _realm.FieldPosition(job,_clock+.1,out float ex,out float ey);
                    var facing=new Vector3(ex-sx,0,sy-ey);
                    int id=_watchSlots.First(job);
                    WatchActor(id,job.Side,new Vector3(sx,0,-sy),facing.sqrMagnitude>.000001f?facing:Vector3.forward,
                        "Walk",ref used,job.Distance*_realm.MarchProgress(job,_clock),-1,RealmState.Units[job.Unit]);
                    continue;
                }
                if(job.Kind!="move" && job.Kind!="aid")continue;
                var from=WorldPos(_realm.Cells[job.Kind=="aid"?job.From:job.At]);
                var target=_realm.Cells[job.Kind=="aid"?job.To:job.Next];
                var to=WorldPos(target);
                var step=to-from;
                step.y=0;
                bool tracked=job.Track!=null&&job.Track.Length>=4;
                if(!tracked && step.sqrMagnitude<.01f) continue;
                var dir=step.sqrMagnitude<.01f ? Vector3.forward : step.normalized;
                var across=new Vector3(-dir.z,0,dir.x);
                double marchClock=_crossings.Clock(job,_clock);
                float t=_realm.MarchProgress(job,marchClock);
                bool halted=marchClock<_clock || _clock<job.LegStart;
                bool clash=!halted && job.Kind=="move" && job.Next==job.To && job.Side!=target.Owner && target.Garrison>0;
                float stop=6;
                if(clash && _neutralSites.TryGetValue(target.Id,out var site))
                    stop=Perimeter(site,-dir)+4.6f*LocalScale;
                float distance=Mathf.Max(0,step.magnitude-stop);
                float advance=Mathf.Min(1,t/(clash ? .8f : 1f));
                var pos=from+dir*(distance*advance);
                if(tracked)
                {
                    _realm.FieldPosition(job,marchClock,out float px,out float py);
                    _realm.FieldPosition(job,Math.Max(marchClock,job.LegStart)+.1,out float qx,out float qy);
                    var along=new Vector3(qx-px,0,py-qy);
                    if(along.sqrMagnitude>.000001f)dir=along.normalized;
                    across=Vector3.Cross(Vector3.up,dir);
                    pos=new Vector3(px,0,-py);distance=job.Distance;advance=t;
                }
                if(_realm.DirectControl && job.Side!=_realm.Player)
                    _nextUnits.Columns[job]=new Vector2(pos.x,-pos.z);
                int key=_watchSlots.First(job);
                float remaining=tracked ? job.Distance*(1-t) : distance*(1-advance);
                bool contact=clash && CombatBeat.Ready(job,_clock,remaining);
                if(clash && (contact || remaining<=5+17*LocalScale))
                {
                    var lead=job.Arrival(0);
                    var end=tracked ? new Vector3(job.Track[^2],0,-job.Track[^1]) : from+dir*distance;
                    var lineDir=lead!=null ? Vector3.forward : Aim(end,to,Aim(from,to,dir));
                    var front=BattleFront(target,lead,end,ref lineDir);
                    if(contact)
                    {
                        FightLine(job,target,key,front,lineDir,ref used);
                        continue;
                    }
                    float span=Mathf.Min(distance,5+17*LocalScale);
                    from.y=end.y=0;
                    var start=FromEnd(job.Track,from,end,span);
                    var into=Aim(FromEnd(job.Track,from,end,span+.1f),
                        FromEnd(job.Track,from,end,Mathf.Max(0,span-.1f)),lineDir);
                    var right=tracked?Vector3.Cross(Vector3.up,into):new Vector3(-into.z,0,into.x);
                    float deploy=CombatSlot.Approach(remaining-5,span-5);
                    FightLine(job,target,key,front,lineDir,ref used,deploy,start,right,false);
                    continue;
                }
                // A march remains in motion until it reaches the engagement.
                // Project each model separately to avoid culling the rear rank.
                int visible=Math.Min(3,job.Number);
                float cursor=0;
                for(int i=0;i<visible;i++)
                    cursor-=CombatSlot.Width(RealmState.MarchKind(job,i))*.5f;
                for(int i=0;i<visible;i++)
                {
                    string kind=RealmState.MarchKind(job,i);
                    float space=CombatSlot.Width(kind);
                    float offset=cursor+space*.5f;
                    cursor+=space;
                    WatchActor(key+i,job.Side,pos+across*(offset*LocalScale),dir,halted?"Idle":"Walk",ref used,distance*advance,-1,kind,
                        lane:i,march:job);
                }
            }
            foreach(var c in _window)
            {
                if(used>=40 || c.Owner<0 || _realm.IsPeer(c.Owner) || c.Owner==_realm.Player && _realm.DirectControl) continue;
                var f=Founder(c);
                if(f?.Gathering==null) continue;
                for(int i=0;i<f.Gathering.Length;i++)
                {
                    int resource=f.Gathering[i]?.Resource ?? -1;
                    if((uint)resource>=3) continue;
                    var spot=new Vector3(c.ResourceXY[resource*2],0,-c.ResourceXY[resource*2+1]);
                    var dir=i%2==0 ? Vector3.right : Vector3.left;
                    var task=f.Gathering[i];
                    int key=-2000000-c.Owner*2048-i;
                    if(task.Path==null){WatchActor(key,c.Owner,spot-dir*2,dir,"Gather",ref used,0,resource);continue;}
                    RealmState.WorkerPoint(task,_clock,out float x,out float y,_realm.ActiveTerrain);
                    bool walking=_clock<task.Arrive;
                    var at=new Vector3(x,0,-y);
                    if(walking)
                    {
                        RealmState.WorkerPoint(task,_clock+.08,out float nx,out float ny,_realm.ActiveTerrain);
                        dir=new Vector3(nx-x,0,y-ny);
                    }
                    else dir=spot-at;
                    float traveled=RealmState.WalkDistance(task,_clock,_realm.ActiveTerrain);
                    WatchActor(key,c.Owner,at,dir.sqrMagnitude<.000001f?Vector3.forward:dir,
                        walking?"Walk":task.Sheltered?"Idle":"Gather",ref used,traveled,walking||task.Sheltered?-1:resource);
                }
            }
        }

        private void WatchActor(int id,int side,Vector3 pos,Vector3 direction,string clip,ref int used,float travel=0,int resource=-1,string troop="guard",
            RealmJob battle=null,Vector3 aim=default,int lane=0,bool defending=false,RealmJob march=null)
        {
            if(used>=40 || !_art.ReadyAt(pos.x,-pos.z))return;
            if(!WatchInView(new Vector2(pos.x,-pos.z),Mathf.Max(48,LocalScale*_scale*9f),out float ground))return;
            pos.y=ground;
            used++;
            bool farmer=id<=-2000000 || clip=="Gather";
            string role=farmer?"farmer":troop;
            _actors.TryGetValue(id,out var actor);
            // After losses the same slot can contain a different weapon.
            if(actor!=null && actor.Role!=role)
            {
                actor.Model.Root.SetActive(false);
                Object.Destroy(actor.Model.Root);
                _actors.Remove(id);
                actor=null;
            }
            if(actor==null)
            {
                string key=farmer ? "C_farmer" : "K_"+troop;
                var model=_actorMaterial==null || _missingActors.Contains(key) ? null :
                    HanModelInstance.Create(key,_root.transform,_actorMaterial);
                if(model==null)
                {
                    _missingActors.Add(key);
                    Instance(id<=-2000000 || clip=="Gather" ? "Farmer" : "Guard",pos,LocalScale*1.6f);
                    return;
                }
                model.Root.layer=AtlasLayer;
                actor=new Actor(model){Role=role,Clock=_watchMotion};
                _actors[id]=actor;
            }
            _actorsSeen.Add(id);
            actor.Seen=_clock;actor.Battle=battle;actor.Defending=defending;actor.Rank=lane;actor.March=march;
            bool intercept=march!=null && march.Impact.Active(_clock);
            // Waiting ranks still belong to this exchange. They must follow
            // roster changes without attacking from behind the front row.
            bool striking=battle!=null && clip=="Attack";
            bool engaged=striking || intercept;
            var beat=striking ? new CombatBeat(battle,troop,_clock,lane,defending) :
                intercept ? new CombatBeat(march.Impact,troop,_clock,lane) : default;
            if(intercept)
            {
                aim=new Vector3(march.Impact.X,0,-march.Impact.Y);
                direction=Aim(pos,aim,direction);
            }
            // Save the unadvanced lane, never add a lunge twice during regrouping.
            if(battle!=null)actor.FrontAnchor=pos;
            if(engaged)pos=AttackStep(pos,direction,beat,battle!=null);
            if(actor.WatchSide!=side) { actor.Model.SetTeam(WatchColor(side)); actor.WatchSide=side; }
            var root=actor.Model.Root.transform;
            actor.Model.Root.SetActive(true);
            float scale=Stature(role,actor)*1.65f*LocalScale/Mathf.Max(.1f,actor.Model.RestBounds.size.y);
            root.localScale=Vector3.one*scale;
            root.localPosition=pos-Vector3.up*(actor.Model.RestBounds.min.y*scale);
            var facing=Quaternion.LookRotation(direction,Vector3.up);
            float elapsed=(float)Math.Max(0,_watchMotion-actor.Clock);
            root.localRotation=actor.Clip==null?facing:Quaternion.RotateTowards(root.localRotation,facing,elapsed*(engaged?540:360));
            if(engaged)clip=StrikeClip(actor,troop);
            if(clip=="Walk"&&actor.Mounted)clip="Gallop";
            if(clip=="Walk"&&actor.Vehicle)clip="Move";
            if(resource>=0) clip=resource==0?"HoeHarvest":resource==1?"Attack":"Build";
            if(!actor.Model.Has(clip)) clip="Idle";
            float stride=clip=="Walk"?.72f:clip=="Gallop"?1.65f:clip=="Move"?3.35f:0;
            float sample;
            if(!engaged && stride>0)
                sample=actor.Motion.Step(new Vector2(pos.x,-pos.z),0,travel,stride*scale,id%11*.13f,elapsed,actor.Model.Duration(clip));
            else
            {
                actor.Motion.Stop();
                float duration=Mathf.Max(.1f,actor.Model.Duration(clip));
                sample=engaged?beat.Phase:Mathf.Repeat((float)(_watchMotion/duration%1)+id%11*.13f,1);
            }
            actor.Pose(clip,sample,elapsed,resource,scale*actor.Model.RestBounds.size.y*_scale,engaged);
            if(engaged)
            {
                if(!actor.Vehicle)CombatFoot(pos,direction,WatchColor(side));
                if(beat.Struck && intercept)actor.Model.Recoil(beat.Recoil);
                CombatEffects(beat,role,pos,aim,direction,lane,scale,battle!=null);
            }
            Sounds?.Animate(ref actor.Sound,id,id<=-2000000?"farmer":troop,pos.x,-pos.z,clip,sample,resource);
            actor.Clock=_watchMotion;
            Contact(actor.Model.RestBounds,root);
            actor.Ground(scale);
            if(march!=null && _realm.DirectControl && march.Side!=_realm.Player)
            {
                _nextUnits.Marchers.Add(ModelHit(_nextUnits.Orders.Count,actor.Model.RestBounds,root));
                _nextUnits.Orders.Add(march);
            }
        }

        void EndActors()
        {
            EndCombat();
            _expiredActors.Clear();
            foreach(var pair in _actors)
            {
                if(_actorsSeen.Contains(pair.Key)) continue;
                if(FinishCombat(pair.Value))continue;
                pair.Value.Model.Root.SetActive(false);
                if(_clock-pair.Value.Seen>20 || _realm.Pawn(pair.Key)==null) _expiredActors.Add(pair.Key);
            }
            foreach(int id in _expiredActors) {Object.Destroy(_actors[id].Model.Root);_actors.Remove(id);}
            for(int i=_routeCount;i<_routes.Count;i++) _routes[i].gameObject.SetActive(false);
        }

        void RoutePoint(float x,float y) => _routePoints.Add(new Vector3(x,_art.FootHeight(x,y,0)+.025f,-y));

        void RouteSegment(float x,float y,float nx,float ny,float spacing)
        {
            int count=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(new Vector2(x,y),new Vector2(nx,ny))/spacing));
            for(int i=1;i<=count;i++) {float t=i/(float)count;RoutePoint(Mathf.Lerp(x,nx,t),Mathf.Lerp(y,ny,t));}
        }

        void DrawRoute(WorldPawn pawn,float x,float y)
        {
            if(_routeCount>=32) return;
            if(_routeMaterial==null)
            {
                var shader=Resources.Load<Shader>("ZhuluWorld/WorldRoute");
                if(shader==null) return;
                _routeMaterial=new Material(shader);
            }
            if(_routeCount==_routes.Count)
            {
                var go=new GameObject("贴地指令路径"){layer=AtlasLayer};go.transform.SetParent(_root.transform,false);
                var line=go.AddComponent<LineRenderer>();line.useWorldSpace=false;line.sharedMaterial=_routeMaterial;
                line.numCapVertices=3;line.numCornerVertices=3;
                line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows=false;_routes.Add(line);
            }
            var renderer=_routes[_routeCount++];
            _routePoints.Clear();RoutePoint(x,y);
            float spacing=Mathf.Max(.45f,pawn.RouteLength/240);
            float sx=x,sy=y;
            bool staging=_approaching.TryGetValue(pawn.Id,out var lane);
            if(staging && LegLength(pawn)*(1-_realm.PawnProgress(pawn,_clock))<=lane.Span)
                RouteSegment(sx,sy,lane.Stop.x,-lane.Stop.z,spacing);
            else if(pawn.Route?.Length>=4 && pawn.RouteLength>0)
            {
                float done=pawn.RouteLength*_realm.PawnProgress(pawn,_clock);
                float left=pawn.RouteLength;
                for(int i=2;i<pawn.Route.Length;i+=2)
                {
                    float length=Vector2.Distance(new Vector2(pawn.Route[i-2],pawn.Route[i-1]),new Vector2(pawn.Route[i],pawn.Route[i+1]));
                    left-=length;
                    if(done>=length) {done-=length;continue;}
                    if(staging && left<=lane.Span)
                    {
                        RouteSegment(sx,sy,lane.Start.x,-lane.Start.z,spacing);
                        RouteSegment(lane.Start.x,-lane.Start.z,lane.Stop.x,-lane.Stop.z,spacing);
                        break;
                    }
                    done=0;float nx=pawn.Route[i],ny=pawn.Route[i+1];
                    RouteSegment(sx,sy,nx,ny,spacing);sx=nx;sy=ny;
                }
            }
            else if(staging)RouteSegment(sx,sy,lane.Stop.x,-lane.Stop.z,spacing);
            else RouteSegment(sx,sy,pawn.ToX,pawn.ToY,spacing);
            renderer.startWidth=renderer.endWidth=Mathf.Max(.025f,.16f*_realm.WorldUnit);
            renderer.positionCount=_routePoints.Count;
            for(int i=0;i<_routePoints.Count;i++) renderer.SetPosition(i,_routePoints[i]);
            renderer.gameObject.SetActive(true);
        }
    }
}
