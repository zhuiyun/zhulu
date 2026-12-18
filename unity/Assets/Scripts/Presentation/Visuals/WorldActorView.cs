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
            public Transform Left, Right;
            public float Ankle;
            public string Clip;

            public Actor(HanModelInstance model)
            {
                Model=model;
                Left=model.Bone("Foot_L");
                Right=model.Bone("Foot_R");
                var root=model.Root.transform;
                if(Left!=null) Ankle=root.InverseTransformPoint(Left.position).y-model.RestBounds.min.y;
                // The atlas camera is disabled between renders. Only actors in
                // the viewport are active, so always skin their current pose.
                model.Root.GetComponent<SkinnedMeshRenderer>().updateWhenOffscreen=true;
            }

            public void Ground(float scale)
            {
                if(Left==null || Right==null) return;
                var root=Model.Root.transform;
                float ankle=Mathf.Min(root.InverseTransformPoint(Left.position).y,
                                      root.InverseTransformPoint(Right.position).y);
                float lift=ankle-Model.RestBounds.min.y-Ankle;
                // Preserve the airborne portion of the run cycle.
                root.localPosition-=Vector3.up*(scale*Mathf.Clamp(lift,-.10f,Clip=="Run"?.035f:.16f));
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
                string key=pawn.Kind==WorldPawnKind.Farmer?"C_farmer":pawn.Kind==WorldPawnKind.Scout?"K_scout":"K_guard";
                var model=_missingActors.Contains(key) ? null : HanModelInstance.Create(key,_root.transform,_actorMaterial);
                if(model==null)
                {
                    _missingActors.Add(key);
                    DrawSimplePawn(pawn,x,y,ground);
                    return;
                }
                model.Root.layer=AtlasLayer;
                model.SetTeam(new Color32(70,187,146,255));
                actor=new Actor(model) {Clock=_clock};
                _actors[pawn.Id]=actor;
            }
            _actorsSeen.Add(pawn.Id); actor.Seen=_clock;
            var root=actor.Model.Root.transform;
            float size=4.6f*LocalScale/Mathf.Max(.1f,actor.Model.RestBounds.size.y);
            root.localScale=Vector3.one*size;
            root.localPosition=new Vector3(x,ground-actor.Model.RestBounds.min.y*size,-y);
            actor.Model.Root.SetActive(true);
            bool moving=pawn.Arrives>_clock && pawn.Started<=_clock;
            float elapsed=(float)Math.Max(0,_clock-actor.Clock);
            var direction=Vector3.zero;
            float phase;
            string clip;
            int job=-1;
            if(moving)
            {
                bool running=pawn.Kind==WorldPawnKind.Scout;
                clip=running?"Run":"Walk";
                // Distance along the polyline survives dropped frames, corners
                // and returning to a pawn after the camera has moved away.
                float length=pawn.RouteLength>0 ? pawn.RouteLength :
                    Vector2.Distance(new Vector2(pawn.FromX,pawn.FromY),new Vector2(pawn.ToX,pawn.ToY));
                float distance=length*(float)((_clock-pawn.Started)/(pawn.Arrives-pawn.Started));
                // Full cycles in model units from the planted foot's travel.
                phase=distance/Mathf.Max(.05f,(running?1.16f:.72f)*size);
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
                else clip=pawn.Order==WorldPawnOrder.Attack?"Combat":
                    pawn.Order==WorldPawnOrder.Build?"Build":"Idle";
                if(!actor.Model.Has(clip)) clip="Idle";
                phase=(float)((_clock-pawn.Arrives)/Mathf.Max(.1f,actor.Model.Duration(clip))%1);
            }
            if(direction.sqrMagnitude>.000001f)
            {
                var facing=Quaternion.LookRotation(direction,Vector3.up);
                root.localRotation=actor.Clip==null ? facing :
                    Quaternion.RotateTowards(root.localRotation,facing,elapsed*720);
            }
            actor.Clip=clip;
            actor.Model.Sample(clip,Mathf.Repeat(phase+pawn.Id*.381966f,1));
            actor.Clock=_clock;
            if(job>=0) actor.Model.WorkProps(job);
            Contact(actor.Model.RestBounds,root);
            actor.Ground(size);
            _pawnHits.Add(ModelHit(pawn.Id,actor.Model.RestBounds,root));
            if(moving && _selectedPawnIds.Contains(pawn.Id)) DrawRoute(pawn,x,y);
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

        void RoutePoint(float x,float y) => _routePoints.Add(new Vector3(x,_art.WalkingHeight(x,y,0)+.025f,-y));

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
