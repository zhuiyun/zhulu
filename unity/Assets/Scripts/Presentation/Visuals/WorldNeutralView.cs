using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        sealed class LocalActor
        {
            public NeutralRig Rig;
            public WorldSounds.Motion Sound;
            public string Voice;
            public Vector3 Position,Outward;
            public float Travel,LastVisible;
            public double Last;
            public bool Seen,Placed;
        }
        readonly Dictionary<int,MeshFilter> _neutralSites=new();
        readonly Dictionary<int,LocalActor> _locals=new();
        readonly List<int> _unusedLocals=new();
        readonly List<Vector3> _occupiedLocal=new();
        int _visibleLocals;

        readonly struct GroundBox
        {
            readonly Vector3 center,axis;
            readonly float width,depth,reach;
            public GroundBox(MeshFilter model)
            {
                var t=model.transform;
                var b=model.sharedMesh.bounds;
                var scale=t.localScale;
                var rotation=t.localRotation;
                center=t.localPosition+rotation*Vector3.Scale(b.center,scale);
                axis=rotation*Vector3.right;
                width=b.extents.x*scale.x;
                depth=b.extents.z*scale.z;
                reach=width+depth;
            }
            public bool Blocks(Vector3 point,float radius)
            {
                float x=point.x-center.x,z=point.z-center.z;
                if(Math.Abs(x)>reach+radius || Math.Abs(z)>reach+radius) return false;
                float u=Mathf.Max(0,Math.Abs(x*axis.x+z*axis.z)-width);
                float v=Mathf.Max(0,Math.Abs(z*axis.x-x*axis.z)-depth);
                return u*u+v*v<radius*radius;
            }
        }
        readonly List<GroundBox> _groundBoxes=new();

        // Support distance of the rotated building, including off-centre pivots.
        static float Perimeter(MeshFilter model,Vector3 direction)
        {
            var d=Quaternion.Inverse(model.transform.localRotation)*direction;
            var b=model.sharedMesh.bounds;
            return (Vector3.Dot(b.center,d)+Mathf.Abs(d.x)*b.extents.x+
                Mathf.Abs(d.z)*b.extents.z)*model.transform.localScale.x;
        }

        bool Footing(ref Vector3 point,float radius)
        {
            float x=point.x,y=-point.z;
            if(!_art.ReadyAt(x,y) || _realm.ObstacleAt(x,y) ||
                (_realm.HasCampaignPlots && _realm.InCapitalFootprint(x,y))) return false;
            foreach(var other in _occupiedLocal)
            {
                float dx=x-other.x,dy=y+other.z;
                if(dx*dx+dy*dy<4*radius*radius) return false;
            }
            foreach(var box in _groundBoxes) if(box.Blocks(point,radius)) return false;
            float h=_art.FootHeight(x,y,0);
            if(h<.12f) return false;
            for(int j=0;j<4;j++)
            {
                float a=x+(j<2 ? (j==0 ? radius : -radius) : 0);
                float b=y+(j>=2 ? (j==2 ? radius : -radius) : 0);
                if(!_art.ReadyAt(a,b) || _realm.ObstacleAt(a,b)) return false;
                float edge=_art.FootHeight(a,b,h);
                if(edge<.12f || Mathf.Abs(edge-h)>.32f*radius) return false;
            }
            point.y=h;
            return true;
        }

        void NeutralModels(bool sceneChanged)
        {
            if(_neutralSites.Count>0)
            {
                // Static instances retain their indices between animation samples.
                if(sceneChanged) _groundBoxes.Clear();
                else if(_groundBoxes.Count>_staticModels)
                    _groundBoxes.RemoveRange(_staticModels,_groundBoxes.Count-_staticModels);
                for(int i=_groundBoxes.Count;i<_used;i++) _groundBoxes.Add(new GroundBox(_instances[i]));
            }
            else _groundBoxes.Clear();
            foreach(var a in _locals.Values) a.Seen=false;
            _occupiedLocal.Clear();
            foreach(int id in _actorsSeen) _occupiedLocal.Add(_actors[id].Model.Root.transform.localPosition);
            int shown=0;
            float now=Time.unscaledTime;
            foreach(var pair in _neutralSites)
            {
                var c=_realm.Cells[pair.Key];
                if(!c.Visible || !OnScreen(ScreenPoint(SitePoint(c)),60)) continue;
                var center=pair.Value.transform.localPosition;
                float alarm=0;
                var threat=Vector3.zero;
                foreach(var j in _realm.Jobs)
                {
                    if(j.Kind!="move" || j.Next!=c.Id || j.To!=c.Id || j.Number<1) continue;
                    float progress=_realm.MarchProgress(j,_clock);
                    if(progress<=alarm) continue;
                    alarm=progress;
                    threat=WorldPos(_realm.Cells[j.At])-center;
                }
                foreach(var p in _realm.Pawns)
                {
                    if(p.Order!=WorldPawnOrder.Attack || p.TargetSite!=c.Id || p.Soldiers<=0) continue;
                    _realm.PawnPosition(p,_clock,out float x,out float y);
                    var offset=new Vector3(x-center.x,0,-y-center.z);
                    float near=1-Mathf.Clamp01(offset.magnitude/(32*LocalScale));
                    if(near>alarm) { alarm=near; threat=offset; }
                }
                threat.y=0;
                var resident=WorldNeutrals.Resident(c.Site);
                for(int slot=0;slot<3 && shown<18;slot++)
                {
                    bool civil=slot==2;
                    if(!civil && slot>=c.Garrison) continue;
                    var role=civil ? resident : WorldNeutrals.Defender(c.Site,slot);
                    if(role==NeutralRole.None) continue;
                    int key=3*c.Id+slot;
                    if(_locals.TryGetValue(key,out var actor) && actor.Rig.Role!=role)
                    {
                        actor.Rig.Release(); _locals.Remove(key); actor=null;
                    }
                    float radius=.79f*LocalScale;
                    bool danger=alarm>.52f && threat.sqrMagnitude>.001f;
                    if(actor==null)
                    {
                        for(int k=0;k<12;k++)
                        {
                            int turn=(k%2==0 ? 1 : -1)*((k+1)/2);
                            var outward=Quaternion.Euler(0,turn*30,0)*(danger ?
                                threat.normalized*(civil ? -1 : 1) : Quaternion.Euler(0,150+slot*55,0)*Vector3.forward);
                            var pos=center+outward*(Perimeter(pair.Value,outward)+radius*1.35f);
                            if(!Footing(ref pos,radius)) continue;
                            actor=new LocalActor { Rig=new NeutralRig(role,_root.transform,LocalScale*.56f),
                                Outward=outward,Position=pos,Last=_watchMotion,Voice=role.ToString() };
                            _locals.Add(key,actor);
                            break;
                        }
                        if(actor==null) continue;
                    }
                    var here=actor.Position;
                    if(!Footing(ref here,radius)) continue;
                    float dt=Mathf.Clamp((float)(_watchMotion-actor.Last),0,.12f);
                    float time=(float)(_watchMotion%3600)+key*.713f;
                    float phase=Mathf.Repeat(time,12);
                    var side=Vector3.Cross(Vector3.up,actor.Outward);
                    var dir=phase<3 ? side : phase>=6 && phase<9 ? -side : Vector3.zero;
                    if(danger)
                    {
                        var desired=threat.normalized*(civil ? -1 : 1);
                        float dot=Vector3.Dot(side,desired);
                        dir=Mathf.Abs(dot)>.18f ? side*Mathf.Sign(dot) : Vector3.zero;
                        if(civil && Vector3.Dot(desired,actor.Outward)>.3f) dir=desired;
                        if(!civil && alarm>=.8f) dir=Vector3.zero;
                    }
                    float step=dt*LocalScale*1.98f*(danger ? 2.25f : .79f);
                    var next=here+dir*step;
                    bool moved=step>0 && dir.sqrMagnitude>.01f && (next-center).sqrMagnitude<
                        Mathf.Pow(Perimeter(pair.Value,actor.Outward)+radius*3.5f,2) && Footing(ref next,radius);
                    if(moved) { here=next; actor.Travel+=step; }
                    var root=actor.Rig.Root.transform;
                    if(!root.gameObject.activeSelf) root.gameObject.SetActive(true);
                    root.localPosition=here;
                    var facing=moved ? dir : danger ? threat.normalized : actor.Outward;
                    root.localRotation=actor.Placed ?
                        Quaternion.RotateTowards(root.localRotation,Quaternion.LookRotation(facing),dt*720) :
                        Quaternion.LookRotation(facing);
                    float length=actor.Rig.Duration(NeutralRig.Action);
                    bool action=danger ? !civil && alarm>=.8f : civil && phase>=3 && phase<3+length;
                    int clip=moved ? (danger ? NeutralRig.Run : NeutralRig.Walk) :
                        action ? NeutralRig.Action : NeutralRig.Idle;
                    if(dt>0 || !actor.Placed)
                        actor.Rig.Sample(clip,action ? (danger ? Mathf.Repeat(time,length) : phase-3) : time,actor.Travel,dt);
                    Sounds?.Animate(ref actor.Sound,key,actor.Voice,here.x,-here.z,
                        moved?(danger?"Run":"Walk"):action?(civil?"Civil":"Attack"):"Idle",actor.Rig.SamplePhase,-1,false,danger);
                    actor.Placed=true;
                    root.localPosition=here+Vector3.up*actor.Rig.Support(here,root.localRotation,_art);
                    Contact(new Bounds(new Vector3(0,1,0),new Vector3(1.45f,2,1.03f)),root);
                    actor.Last=_watchMotion; actor.Position=here; actor.Seen=true; actor.LastVisible=now;
                    _occupiedLocal.Add(here); shown++;
                }
                if(shown>=18) break;
            }
            _visibleLocals=shown;
            _unusedLocals.Clear();
            int hidden=0;
            foreach(var pair in _locals)
            {
                var actor=pair.Value;
                if(actor.Seen) continue;
                // Crossing a viewport edge must not repeatedly inflate the same
                // rig and re-upload both textures while the player is panning.
                if(actor.Rig.Root.activeSelf) actor.Rig.Root.SetActive(false);
                if(now-actor.LastVisible<1.5f && hidden++<8) continue;
                actor.Rig.Release();
                _unusedLocals.Add(pair.Key);
            }
            foreach(int key in _unusedLocals) _locals.Remove(key);
        }
    }
}
