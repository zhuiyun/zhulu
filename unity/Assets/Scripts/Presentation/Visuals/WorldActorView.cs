using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;
using Object=UnityEngine.Object;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        sealed class Actor
        {
            public HanModelInstance Model;
            public double Clock, Seen;
            public int WatchSide=int.MinValue;
            public string Clip;
            public WorldSounds.Motion Sound;
            public readonly bool Mounted, Vehicle;
            public double IdleSince=-1;

            public Actor(HanModelInstance model)
            {
                Model=model;
                Mounted=model.Has("Trot");
                Vehicle=model.Has("Move");
                model.Root.GetComponent<SkinnedMeshRenderer>().updateWhenOffscreen=true;
            }

            public void Ground(float scale)
            {
                if(Vehicle) return;
                float lift=Model.SoleHeight()-Model.RestBounds.min.y;
                // Leave room for the flight phase of a running stride.
                Model.Root.transform.localPosition-=Vector3.up*(scale*Mathf.Clamp(lift,-.12f,
                    Clip=="Run" || Clip=="Gallop" ? .035f : .16f));
            }
        }
        readonly Dictionary<int,Actor> _actors=new Dictionary<int,Actor>();
        readonly HashSet<int> _actorsSeen=new HashSet<int>();
        readonly List<int> _expiredActors=new List<int>();
        Material _actorMaterial, _routeMaterial;
        readonly List<LineRenderer> _routes=new List<LineRenderer>();
        readonly List<Vector3> _routePoints=new List<Vector3>(256);
        int _routeCount;

        void BeginActors()
        {
            _actorsSeen.Clear(); _routeCount=0;
        }

        readonly HashSet<string> _missingActors=new HashSet<string>();
        void DrawSimplePawn(WorldPawn pawn,float x,float y,float ground)
        {
            string mesh=pawn.Kind==WorldPawnKind.Farmer?"Farmer":pawn.Kind==WorldPawnKind.Scout?"Scout":"Guard";
            int start=_used;
            Instance(mesh,new Vector3(x,ground,-y),LocalScale*(mesh=="Guard"?1.5f:2f));
            if(_used==start) return;
            _pawnHits.Add(ModelHit(pawn.Id,_instances[_used-1]));
            if(pawn.Arrives>_clock && _selectedPawnIds.Contains(pawn.Id)) DrawRoute(pawn,x,y);
        }

        void DrawActor(WorldPawn pawn,float x,float y,float ground)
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
            _actorsSeen.Add(pawn.Id); actor.Seen=_clock;
            var root=actor.Model.Root.transform;
            float stature=pawn.Troop switch {"cavalry"=>1.65f,"ram"=>1.8f,"breaker"=>2.4f,"guard"=>1.05f,"pike"=>1.08f,"bow"=>1.03f,_=>actor.Mounted?1.65f:1f};
            float size=stature*1.65f*LocalScale/Mathf.Max(.1f,actor.Model.RestBounds.size.y);
            root.localScale=Vector3.one*size;
            root.localPosition=new Vector3(x,ground-actor.Model.RestBounds.min.y*size,-y);
            actor.Model.Root.SetActive(true);
            bool moving=pawn.Arrives>_clock && pawn.Started<=_clock;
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
                float length=pawn.RouteLength>0 ? pawn.RouteLength :
                    Vector2.Distance(new Vector2(pawn.FromX,pawn.FromY),new Vector2(pawn.ToX,pawn.ToY));
                float distance=length*(float)((_clock-pawn.Started)/(pawn.Arrives-pawn.Started));
                // Full cycles in model units from the planted foot's travel.
                float stride=actor.Vehicle?3.35f:actor.Mounted?1.65f:running?1.16f:.72f;
                phase=distance/Mathf.Max(.05f,stride*size);
                _realm.PawnPosition(pawn,_clock+.08,out float nx,out float ny);
                direction=new Vector3(nx-x,0,y-ny);
            }
            else
            {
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
                else clip=pawn.Order==WorldPawnOrder.Attack?
                    (actor.Vehicle?"Action":actor.Mounted?"RideAttack":pawn.Troop=="bow"?"DrawAndLoose":
                     pawn.Troop=="pike"?"LungeThrust":"Attack"):
                    pawn.Order==WorldPawnOrder.Build?"Build":"Idle";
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
                phase=(float)((_clock-pawn.Arrives)/Mathf.Max(.1f,actor.Model.Duration(clip))%1);
            }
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
            if(direction.sqrMagnitude>.000001f)
            {
                var facing=Quaternion.LookRotation(direction,Vector3.up);
                root.localRotation=actor.Clip==null ? facing :
                    Quaternion.RotateTowards(root.localRotation,facing,elapsed*720);
            }
            actor.Clip=clip;
            actor.Model.Animate(clip,phase,elapsed,job);
            Sounds?.Animate(ref actor.Sound,pawn.Id,pawn.Kind==WorldPawnKind.Farmer?"farmer":pawn.Troop??"guard",
                x,y,clip,phase,job,pawn.Order==WorldPawnOrder.Build);
            actor.Clock=_clock;
            Contact(actor.Model.RestBounds,root);
            actor.Ground(size);
            _pawnHits.Add(ModelHit(pawn.Id,actor.Model.RestBounds,root));
            if(moving && _selectedPawnIds.Contains(pawn.Id)) DrawRoute(pawn,x,y);
        }

        // Render only visible representatives of actual strategic orders. Negative
        // keys keep them out of the player's pawn registry and picking tables.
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
                    int id=-300000-job.Facility*100-job.Unit*10-(int)(job.LegStart%10);
                    WatchActor(id,job.Side,new Vector3(sx,0,-sy),facing.sqrMagnitude>.000001f?facing:Vector3.forward,
                        "Walk",ref used,job.Distance*_realm.MarchProgress(job,_clock),-1,RealmState.Units[job.Unit]);
                    continue;
                }
                if(job.Kind!="move")continue;
                var from=WorldPos(_realm.Cells[job.At]);
                var target=_realm.Cells[job.Next];
                var to=WorldPos(target);
                var step=to-from;
                step.y=0;
                if(step.sqrMagnitude<.01f) continue;
                var dir=step.normalized;
                var across=new Vector3(-dir.z,0,dir.x);
                float t=_realm.MarchProgress(job,_clock);
                bool clash=job.Next==job.To && job.Side!=target.Owner && target.Garrison>0;
                float stop=6;
                if(clash && _neutralSites.TryGetValue(target.Id,out var site))
                    stop=Perimeter(site,-dir)+4.6f*LocalScale;
                float distance=Mathf.Max(0,step.magnitude-stop);
                float advance=Mathf.Min(1,t/(clash ? .8f : 1f));
                var pos=from+dir*(distance*advance);
                if(job.Track!=null&&job.Track.Length>=4)
                {
                    _realm.FieldPosition(job,_clock,out float px,out float py);
                    _realm.FieldPosition(job,_clock+.1,out float qx,out float qy);
                    var along=new Vector3(qx-px,0,py-qy);
                    if(along.sqrMagnitude>.000001f)dir=along.normalized;
                    across=Vector3.Cross(Vector3.up,dir);
                    pos=new Vector3(px,0,-py);distance=job.Distance;advance=t;
                }
                bool contact=clash && t>=(job.Track!=null&&job.Track.Length>=4 ? .95f : .8f);
                if(job.FieldGroups!=null && clash)
                {
                    contact=true;
                    var facing=to-pos;
                    facing.y=0;
                    if(facing.sqrMagnitude>.01f) dir=facing.normalized;
                    across=new Vector3(-dir.z,0,dir.x);
                }
                if(contact&&job.Track!=null&&job.Track.Length>=4)to=pos+dir*4.1f;
                if(!OnScreen(ScreenPoint(Project(new Vector2(pos.x,-pos.z),pos.y)),Mathf.Max(120,LocalScale*_scale*9f)) && !clash) continue;
                int key=-100000-(job.Side*2048+job.At)*8;
                int visible=Math.Min(contact?12:3,job.Number);
                for(int i=0;i<visible;i++)
                {
                    int row=i/4;
                    float offset=(i%4-(Math.Min(4,visible-row*4)-1)*.5f)*1.35f;
                    int id=i<3?key-i:10000000-key*16+i;
                    WatchActor(id,job.Side,pos+across*offset-dir*(row*1.65f),dir,contact?"Attack":"Walk",ref used,distance*advance,-1,RealmState.MarchKind(job,i));
                }
                if(clash && t>.6f && !_neutralSites.ContainsKey(target.Id))
                    for(int i=0;i<Math.Min(3,target.Garrison);i++)
                        WatchActor(key-4-i,target.Owner,to-dir*3+across*((i-1)*1.5f),-dir,contact?"Attack":"Idle",ref used);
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
                    RealmState.WorkerPoint(task,_clock,out float x,out float y);
                    bool walking=_clock<task.Arrive;
                    var at=new Vector3(x,0,-y);
                    if(walking)
                    {
                        RealmState.WorkerPoint(task,_clock+.08,out float nx,out float ny);
                        dir=new Vector3(nx-x,0,y-ny);
                    }
                    else dir=spot-at;
                    float traveled=RealmState.WalkDistance(task,_clock);
                    WatchActor(key,c.Owner,at,dir.sqrMagnitude<.000001f?Vector3.forward:dir,
                        walking?"Walk":task.Sheltered?"Idle":"Gather",ref used,traveled,walking||task.Sheltered?-1:resource);
                }
            }
        }

        private void WatchActor(int id,int side,Vector3 pos,Vector3 direction,string clip,ref int used,float travel=0,int resource=-1,string troop="guard")
        {
            if(used>=40 || !OnScreen(ScreenPoint(Project(new Vector2(pos.x,-pos.z),pos.y)),Mathf.Max(48,LocalScale*_scale*9f)) ||
                !_art.ReadyAt(pos.x,-pos.z)) return;
            used++;
            pos.y=_art.FootHeight(pos.x,-pos.z,pos.y);
            if(!_actors.TryGetValue(id,out var actor))
            {
                string key=id<=-2000000 || clip=="Gather" ? "C_farmer" : "K_"+troop;
                var model=_actorMaterial==null || _missingActors.Contains(key) ? null :
                    HanModelInstance.Create(key,_root.transform,_actorMaterial);
                if(model==null)
                {
                    _missingActors.Add(key);
                    Instance(id<=-2000000 || clip=="Gather" ? "Farmer" : "Guard",pos,LocalScale*1.6f);
                    return;
                }
                model.Root.layer=AtlasLayer;
                actor=new Actor(model);
                _actors[id]=actor;
            }
            _actorsSeen.Add(id);
            actor.Seen=_clock;
            if(actor.WatchSide!=side) { actor.Model.SetTeam(WatchColor(side)); actor.WatchSide=side; }
            var root=actor.Model.Root.transform;
            actor.Model.Root.SetActive(true);
            float scale=(actor.Mounted?1.65f:actor.Vehicle?2.1f:1f)*1.65f*LocalScale/Mathf.Max(.1f,actor.Model.RestBounds.size.y);
            root.localScale=Vector3.one*scale;
            root.localPosition=pos-Vector3.up*(actor.Model.RestBounds.min.y*scale);
            var facing=Quaternion.LookRotation(direction,Vector3.up);
            float elapsed=(float)Math.Max(0,_watchMotion-actor.Clock);
            root.localRotation=actor.Clip==null?facing:Quaternion.RotateTowards(root.localRotation,facing,720*elapsed);
            if(clip=="Attack")clip=actor.Vehicle?"Action":actor.Mounted?"RideAttack":troop=="bow"?"DrawAndLoose":troop=="pike"?"LungeThrust":"Attack";
            if(clip=="Walk"&&actor.Mounted)clip="Gallop";
            if(clip=="Walk"&&actor.Vehicle)clip="Move";
            if(resource>=0) clip=resource==0?"HoeHarvest":resource==1?"Attack":"Build";
            if(!actor.Model.Has(clip)) clip="Idle";
            actor.Clip=clip;
            float duration=Mathf.Max(.1f,actor.Model.Duration(clip));
            float phase=clip=="Walk"?travel/(.72f*scale):clip=="Gallop"?travel/(1.65f*scale):clip=="Move"?travel/(3.35f*scale):(float)(_watchMotion/duration);
            float sample=Mathf.Repeat(phase+id%11*.13f,1);
            actor.Model.Animate(clip,sample,elapsed,resource);
            Sounds?.Animate(ref actor.Sound,id,id<=-2000000?"farmer":troop,pos.x,-pos.z,clip,sample,resource);
            actor.Clock=_watchMotion;
            Contact(actor.Model.RestBounds,root);
            actor.Ground(scale);
        }

        void EndActors()
        {
            _expiredActors.Clear();
            foreach(var pair in _actors)
            {
                if(_actorsSeen.Contains(pair.Key)) continue;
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
            if(pawn.Route?.Length>=4 && pawn.RouteLength>0)
            {
                float done=pawn.RouteLength*(float)Math.Clamp((_clock-pawn.Started)/Math.Max(1,pawn.Arrives-pawn.Started),0,1);
                for(int i=2;i<pawn.Route.Length;i+=2)
                {
                    float length=Vector2.Distance(new Vector2(pawn.Route[i-2],pawn.Route[i-1]),new Vector2(pawn.Route[i],pawn.Route[i+1]));
                    if(done>=length) {done-=length;continue;}
                    done=0;float nx=pawn.Route[i],ny=pawn.Route[i+1];
                    RouteSegment(sx,sy,nx,ny,spacing);sx=nx;sy=ny;
                }
            }
            else RouteSegment(sx,sy,pawn.ToX,pawn.ToY,spacing);
            renderer.startWidth=renderer.endWidth=Mathf.Max(.025f,.16f*_realm.WorldUnit);
            renderer.positionCount=_routePoints.Count;
            for(int i=0;i<_routePoints.Count;i++) renderer.SetPosition(i,_routePoints[i]);
            renderer.gameObject.SetActive(true);
        }
    }
}
