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
            public Vector3 Position,Outward,StepOrigin;
            public bool Moving;
            public float Travel,LastVisible;
            public double Last,VisibleAt;
            public RealmJob Battle;
            public bool Seen,Placed;
        }
        readonly Dictionary<int,MeshFilter> _neutralSites=new(),_battleSites=new();
        readonly Dictionary<int,LocalActor> _locals=new();
        readonly List<int> _unusedLocals=new();
        readonly List<(Vector3 Point,float Radius)> _occupiedLocal=new();

        // Support distance of the rotated building, including off-centre pivots.
        float Perimeter(MeshFilter model,Vector3 direction)
        {
            var d=Quaternion.Inverse(model.transform.localRotation)*direction;
            var b=_art.ModelBounds(model.sharedMesh);
            return (Vector3.Dot(b.center,d)+Mathf.Abs(d.x)*b.extents.x+
                Mathf.Abs(d.z)*b.extents.z)*model.transform.localScale.x;
        }

        bool Footing(ref Vector3 point,float radius)
        {
            float x=point.x,y=-point.z;
            if(!_art.ReadyAt(x,y) || _realm.TerrainBlocked(x,y) || _realm.ObstacleAt(x,y) ||
                (_realm.HasCampaignPlots && _realm.InCapitalFootprint(x,y))) return false;
            foreach(var other in _occupiedLocal)
            {
                float dx=x-other.Point.x,dy=y+other.Point.z;
                float separation=radius+other.Radius;
                if(dx*dx+dy*dy<separation*separation) return false;
            }
            for(int i=0;i<_used;i++)
            {
                var model=_instances[i];
                var tr=model.transform;
                var d=(Quaternion.Inverse(tr.localRotation)*(point-tr.localPosition))/tr.localScale.x;
                var bounds=_art.ModelBounds(model.sharedMesh);
                d.y=bounds.center.y;
                float margin=radius/tr.localScale.x;
                if(bounds.SqrDistance(d)<margin*margin) return false;
            }
            float h=_art.FootHeight(x,y,0);
            if(h<.12f) return false;
            for(int j=0;j<4;j++)
            {
                float a=x+(j<2 ? (j==0 ? radius : -radius) : 0);
                float b=y+(j>=2 ? (j==2 ? radius : -radius) : 0);
                if(!_art.ReadyAt(a,b) || _realm.TerrainBlocked(a,b) || _realm.ObstacleAt(a,b)) return false;
                float edge=_art.FootHeight(a,b,h);
                if(edge<.12f || Mathf.Abs(edge-h)>.32f*radius) return false;
            }
            point.y=h;
            return true;
        }

        void NeutralModels()
        {
            float now=Time.unscaledTime;
            foreach(var a in _locals.Values) a.Seen=false;
            _occupiedLocal.Clear();
            foreach(int id in _actorsSeen)
            {
                var actor=_actors[id];
                // Leave space for wheels and horses. At blade contact test the
                // soldier's body, not the sweep of his extended weapon.
                float radius=actor.Vehicle?1.7f:actor.Mounted?.92f:actor.Battle!=null?.38f:.79f;
                _occupiedLocal.Add((actor.Model.Root.transform.localPosition,radius*LocalScale));
            }
            int shown=0;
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
                    _realm.FieldPosition(j,_clock,out float mx,out float my);
                    threat=new Vector3(mx,0,-my)-center;
                }
                foreach(var p in _realm.Pawns)
                {
                    if(p.Order!=WorldPawnOrder.Attack || p.TargetSite!=c.Id || p.Soldiers<=0) continue;
                    _realm.PawnPosition(p,_clock,out float x,out float y);
                    var offset=new Vector3(x-center.x,0,-y-center.z);
                    float near=1-Mathf.Clamp01(offset.magnitude/(32*LocalScale));
                    if(near>alarm) { alarm=near; threat=offset; }
                }
                bool contact=_fronts.TryGetValue(c.Id,out var line);
                bool sortie=!contact && c.Impact.Active(_clock);
                if(sortie)
                {
                    var enemy=new Vector3(c.Impact.X,0,-c.Impact.Y);
                    var facing=Aim(enemy,center,Vector3.forward);
                    var guard=center-facing*(Perimeter(pair.Value,-facing)+1.15f*LocalScale);
                    line=(null,guard,facing);
                }
                // Form up before the first blow, without starting attack
                // animations or effects while the enemy is still on the road.
                bool forming=false;
                if(contact || sortie){alarm=1;threat=-line.Facing;}
                else if(alarm>.52f && _forming.TryGetValue(c.Id,out var approach))
                {
                    forming=true;
                    line=(null,approach.Center,approach.Facing);
                    threat=-line.Facing;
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
                    bool fighting=(contact || sortie) && !civil;
                    Vector3 defend=default;
                    if(fighting || forming && !civil)
                    {
                        var along=Vector3.Cross(Vector3.up,line.Facing);
                        defend=line.Center+along*((slot-(Math.Min(2,c.Garrison)-1)*.5f)*CombatSlot.FrontWidth("guard")*LocalScale);
                    }
                    if(actor==null)
                    {
                        for(int k=0;k<12;k++)
                        {
                            int turn=(k%2==0 ? 1 : -1)*((k+1)/2);
                            var outward=Quaternion.Euler(0,turn*30,0)*(danger ?
                                threat.normalized*(civil ? -1 : 1) : Quaternion.Euler(0,150+slot*55,0)*Vector3.forward);
                            var pos=center+outward*(Perimeter(pair.Value,outward)+radius*1.35f);
                            if((fighting || forming && !civil) && k==0)pos=defend;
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
                        if(fighting || forming && !civil)
                        {
                            var delta=defend-here;delta.y=0;
                            // Approach around the building until the firing line
                            // is clear. Never walk through a wall to reach it.
                            if(delta.sqrMagnitude<.07f*LocalScale*LocalScale)dir=Vector3.zero;
                            else if(Vector3.Dot(actor.Outward,desired)>.68f)dir=delta.normalized;
                            else dir=side*(dot>=0?1:-1);
                        }
                    }
                    float step=dt*LocalScale*1.98f*WorldNeutrals.WalkRate(role)*(danger ? 2.25f : .79f);
                    var next=here+dir*step;
                    bool moved=step>0 && dir.sqrMagnitude>.01f && (next-center).sqrMagnitude<
                        Mathf.Pow(Perimeter(pair.Value,actor.Outward)+radius*3.5f,2) && Footing(ref next,radius);
                    // WatchModels reads the previous footing before this pass.
                    // Keep that same target and stance on a paused redraw.
                    if(!actor.Placed || actor.VisibleAt!=_clock)
                    {
                        actor.StepOrigin=here;
                        actor.Moving=moved;
                        if(moved) { here=next; actor.Travel+=step; }
                    }
                    else moved=actor.Moving;
                    var root=actor.Rig.Root.transform;
                    if(!root.gameObject.activeSelf) root.gameObject.SetActive(true);
                    actor.LastVisible=now;
                    root.localPosition=here;
                    var facing=moved ? dir : danger ? threat.normalized : actor.Outward;
                    root.localRotation=actor.Placed ?
                        Quaternion.RotateTowards(root.localRotation,Quaternion.LookRotation(facing),dt*(fighting?540:360)) :
                        Quaternion.LookRotation(facing);
                    float length=actor.Rig.Duration(NeutralRig.Action);
                    var deltaToLine=defend-here;deltaToLine.y=0;
                    bool action=danger ? fighting && !moved && deltaToLine.sqrMagnitude<2.25f*LocalScale*LocalScale :
                        civil && phase>=3 && phase<3+length;
                    string card=WorldNeutrals.Card(role);
                    var beat=!fighting ? default : sortie ? new CombatBeat(c.Impact,card,_clock,slot) :
                        new CombatBeat(line.Job,card,_clock,slot,true);
                    if(fighting && !moved)CombatFoot(here,-line.Facing,new Color32(255,124,53,255));
                    if(fighting && action)
                    {
                        var target=sortie ? new Vector3(c.Impact.X,0,-c.Impact.Y) :
                            line.Center-line.Facing*(1.32f*LocalScale);
                        CombatEffects(beat,card,here,target,Aim(here,target,-line.Facing),slot,front:contact);
                    }
                    int clip=moved ? (danger ? NeutralRig.Run : NeutralRig.Walk) :
                        action ? NeutralRig.Action : NeutralRig.Idle;
                    float sample=action ? (fighting ? beat.Phase*length : phase-3) : time;
                    if(sortie && fighting && beat.Struck && !moved)
                    {
                        clip=NeutralRig.Hit;
                        sample=beat.Reaction*actor.Rig.Duration(clip);
                    }
                    if(dt>0 || !actor.Placed)
                        actor.Rig.Sample(clip,sample,actor.Travel,actor.Placed?dt:-1);
                    Sounds?.Animate(ref actor.Sound,key,actor.Voice,here.x,-here.z,
                        clip==NeutralRig.Hit?"Hit":moved?(danger?"Run":"Walk"):action?(civil?"Civil":"Attack"):"Idle",actor.Rig.SamplePhase,-1,false,danger);
                    actor.Placed=true;
                    root.localPosition=here+Vector3.up*actor.Rig.Support(here,root.localRotation,_art);
                    Contact(new Bounds(new Vector3(0,1,0),new Vector3(1.45f,2,1.03f)),root);
                    actor.Last=_watchMotion; actor.Position=here; actor.Seen=true;
                    actor.Battle=contact && !civil ? line.Job : null;
                    actor.VisibleAt=_clock;
                    _occupiedLocal.Add((here,radius)); shown++;
                }
                if(shown>=18) break;
            }
            _unusedLocals.Clear();
            int hidden=0;
            foreach(var pair in _locals)
            {
                if(pair.Value.Seen || FinishNeutral(pair.Key,pair.Value)) continue;
                // Keep a small, invisible cache across short pans, after casualty handling.
                var actor=pair.Value;
                if(actor.Rig.Root.activeSelf) actor.Rig.Root.SetActive(false);
                if(!Overview && now-actor.LastVisible<1.5f && hidden++<8) continue;
                actor.Rig.Release();
                _unusedLocals.Add(pair.Key);
            }
            foreach(int key in _unusedLocals) _locals.Remove(key);
        }

        // Keep the model of a fallen defender after capture removes the
        // neutral site. The civilian in slot two always remains a civilian.
        bool FinishNeutral(int key,LocalActor actor)
        {
            int site=key/3,slot=key%3;
            if(slot==2 || !actor.Rig.Root.activeSelf || !actor.Placed || Overview || !_art.Detailed ||
                (uint)site>=_realm.Cells.Count || !InSight(site))return false;
            var cell=_realm.Cells[site];
            var job=actor.Battle;
            bool assault=job!=null && job.LastExchange>=cell.Impact.Tick;
            long tick=assault?job.LastExchange:cell.Impact.Tick;
            int lost=assault?job.DefenseLost:cell.Impact.Losses;
            int left=assault?job.DefenseRemaining:cell.Garrison;
            if(!CombatBeat.Fall(_clock,actor.VisibleAt,tick,slot,left,lost,out float phase))return false;
            var rig=actor.Rig;
            var root=rig.Root.transform;
            rig.Sample(NeutralRig.Fall,phase*rig.Duration(NeutralRig.Fall),actor.Travel,
                Mathf.Clamp((float)(_watchMotion-actor.Last),0,.12f));
            actor.Last=_watchMotion;
            ImpactFlash(actor.Position,root.localRotation*Vector3.forward,(float)(_clock-tick),slot);
            root.localPosition=actor.Position+Vector3.up*rig.Support(actor.Position,root.localRotation,_art);
            Contact(new Bounds(new Vector3(0,.5f,0),new Vector3(1.65f,1,1.85f)),root);
            return true;
        }
    }
}
