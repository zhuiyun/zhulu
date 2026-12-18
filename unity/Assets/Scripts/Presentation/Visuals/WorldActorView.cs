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
            public Vector2 Position;
            public float Stride;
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
                actor=new Actor {Model=model,Clock=_clock,Position=new Vector2(x,y)};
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
            if(moving)
            {
                bool running=pawn.Kind==WorldPawnKind.Scout;
                float travel=Vector2.Distance(actor.Position,new Vector2(x,y));
                float stride=(running?1.85f:1.34f)*size;
                actor.Stride=Mathf.Repeat(actor.Stride+travel/Mathf.Max(.05f,stride),1);
                actor.Model.Sample(running?"Run":"Walk",actor.Stride);
                _realm.PawnPosition(pawn,_clock+.08,out float nx,out float ny);
                var delta=new Vector3(nx-x,0,-(ny-y));
                if(delta.sqrMagnitude>.000001f)
                {
                    var facing=Quaternion.LookRotation(delta,Vector3.up);
                    root.localRotation=elapsed>0 ? Quaternion.RotateTowards(root.localRotation,facing,elapsed*540) : facing;
                }
            }
            else
            {
                string clip=pawn.Kind==WorldPawnKind.Farmer && pawn.Order==WorldPawnOrder.Gather ? "Gather" : "Idle";
                actor.Model.Sample(clip,Mathf.Repeat((float)_clock/Mathf.Max(.1f,actor.Model.Duration(clip)),1));
            }
            actor.Position=new Vector2(x,y); actor.Clock=_clock;
            Contact(actor.Model.RestBounds,root);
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

        void RoutePoint(float x,float y) => _routePoints.Add(new Vector3(x,Height(x,y,0)+.02f,-y));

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
