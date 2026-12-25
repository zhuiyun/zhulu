using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;
using Object=UnityEngine.Object;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        readonly Dictionary<int,(RealmJob Job,Vector3 Center,Vector3 Facing)> _fronts=new();
        readonly List<Vector3> _effectVertices=new(640);
        readonly List<Color32> _effectColors=new(640);
        readonly List<int> _effectIndices=new(960);
        MeshFilter _combatFilter;
        Mesh _combatMesh;

        void BeginCombat()
        {
            _fronts.Clear();
            _effectVertices.Clear(); _effectColors.Clear(); _effectIndices.Clear();
        }

        static string Defender(Province cell,int i)
        {
            if(cell.RosterOwner!=cell.Owner || cell.Roster==null || i>=cell.Roster.Count)return "guard";
            int index=cell.Roster[i];
            return RealmState.Soldier(index)?RealmState.Units[index]:"guard";
        }

        bool BattleGround(ref Vector3 point)
        {
            if(!_art.ReadyAt(point.x,-point.z) || _realm.TerrainBlocked(point.x,-point.z) ||
                _realm.ObstacleAt(point.x,-point.z) || _realm.InCapitalFootprint(point.x,-point.z))return false;
            point.y=_art.FootHeight(point.x,-point.z,0);
            return true;
        }

        // Wind up a locked interception or demolition only once in reach.
        // A pawn waiting for slower squad members faces the site without
        // swinging. Only a resolved exchange is allowed to produce a hit.
        bool PawnStrike(WorldPawn pawn,float x,float y,out CombatBeat beat,out Vector3 target)
        {
            beat=default;target=default;
            if(pawn.Kind!=WorldPawnKind.Army || pawn.Soldiers<=0)return false;
            var hit=pawn.Impact;
            long due=_realm.Time-_realm.Time%2+2;
            if(hit.Active(_clock) && _clock-hit.Tick<.48)
            {
                target=new Vector3(hit.X,0,-hit.Y);
                beat=new CombatBeat(hit,pawn.Troop,_clock,0);
                return true;
            }
            if(due-_clock>1.4)return false;
            if((uint)pawn.TargetPower<_realm.Powers.Count && pawn.TargetBuilding>=0)
            {
                var power=_realm.Powers[pawn.TargetPower];
                if(power.Active && power.Town!=null && RealmState.UnitSiegeDamage(pawn.Troop)>0)
                foreach(var b in power.Town)
                {
                    if(b.Id!=pawn.TargetBuilding || !b.Ready || b.Health<=0)continue;
                    float reach=RealmState.UnitSiegeRange(pawn.Troop)+RealmState.BuildingRadius(b.Kind);
                    if((b.X-x)*(b.X-x)+(b.Y-y)*(b.Y-y)>reach*reach)return false;
                    target=new Vector3(b.X,0,-b.Y);
                    beat=new CombatBeat(new FieldImpact(due,b.X,b.Y,0,false),pawn.Troop,_clock,0);
                    return true;
                }
            }
            if(pawn.ChaseSide>=0 || pawn.AttackMove)
            {
                foreach(var march in _realm.Jobs)
                {
                    if(march.Side==_realm.Player || march.Number<=0 || (march.Kind!="move" && march.Kind!="aid") ||
                       !MarchVisible(march))continue;
                    if(pawn.ChaseSide>=0 && (pawn.ChaseSide!=march.Side || pawn.ChaseFrom!=march.From ||
                        pawn.ChaseTo!=march.To))continue;
                    _realm.FieldPosition(march,_clock,out float tx,out float ty);
                    if((tx-x)*(tx-x)+(ty-y)*(ty-y)>42.25f)continue;
                    target=new Vector3(tx,0,-ty);
                    beat=new CombatBeat(new FieldImpact(due,tx,ty,0,false),pawn.Troop,_clock,0);
                    return true;
                }
            }
            if(!hit.Active(_clock) || (x-hit.X)*(x-hit.X)+(y-hit.Y)*(y-hit.Y)>100f)return false;
            target=new Vector3(hit.X,0,-hit.Y);
            beat=new CombatBeat(hit,pawn.Troop,_clock,0);
            return true;
        }

        static Vector3 Aim(Vector3 pos,Vector3 target,Vector3 fallback)
        {
            var facing=target-pos;
            facing.y=0;
            if(facing.sqrMagnitude>.0001f)return facing.normalized;
            return fallback.sqrMagnitude>.0001f?fallback.normalized:Vector3.forward;
        }

        Vector3 AttackStep(Vector3 pos,Vector3 direction,CombatBeat beat)
        {
            if(beat.Step==0)return pos;
            var to=pos+direction*(LocalScale*beat.Step);
            return BattleGround(ref to)?to:pos;
        }

        static string StrikeClip(Actor actor,string role)
        {
            if(actor.Model.Has("FieldStrike"))return "FieldStrike";
            string key=CombatBeat.Backup(role,actor.Mounted,actor.Vehicle);
            return actor.Model.Has(key)?key:actor.Model.Has("Attack")?"Attack":"Idle";
        }

        void FightLine(RealmJob job,Province site,int key,Vector3 origin,Vector3 dir,ref int used)
        {
            float s=LocalScale;
            var across=Vector3.Cross(Vector3.up,dir);
            bool local=_neutralSites.TryGetValue(site.Id,out var model);
            var front=origin+dir*(1.32f*s);
            if(local)
            {
                var center=model.transform.localPosition;
                front=center-dir*(Perimeter(model,-dir)+1.15f*s);
            }
            if(!BattleGround(ref front))
            {
                front=origin;
                if(!BattleGround(ref front))return;
            }
            bool first=!_fronts.ContainsKey(site.Id);
            if(first)_fronts[site.Id]=(job,front,dir);
            int defenders=Math.Min(local?2:3,site.Garrison);
            int visible=Math.Min(12,job.Number);
            int frontCount=0,backCount=0;
            for(int i=0;i<visible;i++)
            {
                var role=RealmState.MarchKind(job,i);
                if(CombatBeat.Support(role))backCount++;else frontCount++;
            }
            int melee=0,rear=0;
            for(int i=0;i<visible;i++)
            {
                string role=RealmState.MarchKind(job,i);
                bool support=CombatBeat.Support(role);
                int order=support?rear++:melee++;
                int count=support?backCount:frontCount;
                int width=CombatBeat.Engine(role)?2:3;
                int row=order/width;
                float lane=order%width-(Math.Min(width,count-row*width)-1)*.5f;
                float spacing=CombatBeat.Engine(role)?3.4f:1.65f;
                float depth=CombatBeat.Distance(role)+row*(CombatBeat.Engine(role)?4.55f:1.72f);
                var point=front+(across*(lane*spacing)-dir*depth)*s;
                if(!BattleGround(ref point))continue;
                int opponent=order%defenders;
                var aim=front+across*((opponent-(defenders-1)*.5f)*1.65f*s);
                if(local && _locals.TryGetValue(3*site.Id+opponent,out var guard) && guard.Placed)
                {
                    var close=guard.Position-front;
                    close.y=0;
                    if(close.sqrMagnitude<6*s*s)aim=guard.Position;
                }
                if(role=="medic")aim=front-dir*(1.6f*s);
                var facing=aim-point;facing.y=0;
                if(facing.sqrMagnitude>.0001f)facing.Normalize();else facing=dir;
                // Back ranks with short weapons stay ready. They only step
                // into the fighting line when an actual front rank is lost.
                bool ready=support || row==0;
                WatchActor(key+i,job.Side,point,facing,ready?"Attack":"Idle",ref used,0,-1,role,
                    ready?job:null,aim,i);
            }
            if(!first || local)return;
            for(int i=0;i<defenders;i++)
            {
                string role=Defender(site,i);
                var point=front+across*((i-(defenders-1)*.5f)*1.65f*s);
                point+=dir*((CombatBeat.Distance(role)-1.32f)*s);
                if(!BattleGround(ref point))continue;
                var target=front-dir*(1.32f*s)+across*((i-(defenders-1)*.5f)*1.65f*s);
                WatchActor(key+12+i,site.Owner,point,-dir,"Attack",ref used,0,-1,role,job,target,i,true);
            }
        }

        // Keep the last displayed casualty just long enough for a single
        // fall. A reloaded job has no exchange stamp, so it cannot replay it.
        bool FinishCombat(Actor actor)
        {
            if(!actor.Model.Root.activeSelf || !_art.Detailed || Overview)return false;
            var j=actor.Battle;
            var field=actor.March?.Impact ?? actor.Pawn?.Impact ?? default;
            long when=j?.LastExchange ?? field.Tick;
            if(when<=0 || actor.Seen<when-.45)return false;
            float age=(float)(_clock-when);
            if(age<0 || age>.48f)return false;
            int lost=j==null?field.Losses:actor.Defending?j.DefenseLost:j.AttackLost;
            int remaining=j==null?actor.March?.Number??0:actor.Defending?j.DefenseRemaining:j.Number;
            if(lost<=0 || actor.Rank<remaining || actor.Rank>=remaining+lost)return false;
            string clip=actor.Mounted && actor.Model.Has("Fall")?"Fall":"Death";
            if(!actor.Model.Has(clip))return false;
            actor.Model.Animate(clip,age/.48f,Mathf.Max(0,(float)(_watchMotion-actor.Clock)));
            actor.Clock=_watchMotion;
            return true;
        }

        // A single dynamic vertex-colour mesh holds the visible arrows,
        // stones and contact sparks. No projectile GameObjects or timers.
        void Facet(Vector3 a,Vector3 b,Vector3 c,Color32 tint)
        {
            int n=_effectVertices.Count;
            _effectVertices.Add(a);_effectVertices.Add(b);_effectVertices.Add(c);
            _effectColors.Add(tint);_effectColors.Add(tint);_effectColors.Add(tint);
            _effectIndices.Add(n);_effectIndices.Add(n+1);_effectIndices.Add(n+2);
        }

        void Dart(Vector3 tail,Vector3 tip,float radius,Color32 tint)
        {
            var axis=(tip-tail).normalized;
            var a=Vector3.Cross(axis,Mathf.Abs(axis.y)>.90f?Vector3.right:Vector3.up).normalized*radius;
            var b=Vector3.Cross(axis,a);
            var mid=(tail+tip)*.5f;
            for(int i=0;i<4;i++)
            {
                Facet(mid+a,mid+b,tip,tint);Facet(mid+b,mid+a,tail,tint);
                var c=a;a=b;b=-c;
            }
        }

        void CombatEffects(CombatBeat beat,string role,Vector3 pos,Vector3 target,Vector3 facing,int lane,float modelScale=0)
        {
            if(_scale*LocalScale<5 || _effectVertices.Count>4200)return;
            float scale=LocalScale;
            if(beat.Fired)
            {
                bool stone=role=="breaker";
                float t=beat.Flight;
                var right=Vector3.Cross(Vector3.up,facing);
                // Match the stone in the sling and the centre of the nocked
                // arrow at release, including different pawn / column scales.
                var launch=pos+(Vector3.up*(stone?4.39f:role=="lightHorse"?1.79f:.96f)+
                    facing*(stone?.43f:.50f)-right*(stone?0:.14f))*scale;
                if(modelScale>0 && (stone || role=="bow"))
                    launch=pos+(stone ? Vector3.up*4.95f+facing*.48f :
                        Vector3.up*1.16f+facing*.86f-right*.029f)*modelScale;
                target.y=_art.FootHeight(target.x,-target.z,pos.y)+.85f*scale;
                float rise=(stone?2.2f:.53f)*scale;
                var p=Vector3.Lerp(launch,target,t)+Vector3.up*(4*rise*t*(1-t));
                var tangent=(target-launch+Vector3.up*(4*rise*(1-2*t))).normalized;
                if(stone)
                {
                    var spin=Quaternion.AngleAxis(t*245,right)*Vector3.up*(.29f*scale);
                    Dart(p-spin,p+spin,.34f*scale,new Color32(107,101,105,255));
                    Dart(p-spin*.78f,p+spin*.86f,.31f*scale,new Color32(159,144,128,255));
                }
                else
                {
                    var shaft=tangent*(role=="bow" && modelScale>0?modelScale:scale);
                    Dart(p-shaft*.44f,p+shaft*.38f,.032f*scale,new Color32(143,77,31,255));
                    Dart(p+shaft*.26f,p+shaft*.46f,.062f*scale,new Color32(205,230,236,255));
                    Dart(p-shaft*.46f,p-shaft*.23f,.059f*scale,new Color32(247,218,152,255));
                }
            }
            if(!beat.Struck || lane>=3 || beat.Recoil<.05f)return;
            var center=pos+(Vector3.up*.87f+facing*.33f)*scale;
            for(int j=0;j<5;j++)
            {
                var spark=Quaternion.AngleAxis(72*j+lane*11,facing)*Vector3.up*scale;
                Dart(center+spark*.13f,center+spark*(.16f+.37f*beat.Recoil),
                    .047f*scale,new Color32(255,207,89,255));
            }
        }

        void EndCombat()
        {
            if(_effectVertices.Count==0)
            {
                if(_combatFilter!=null && _combatFilter.gameObject.activeSelf)_combatFilter.gameObject.SetActive(false);
                return;
            }
            if(_combatMesh==null)
            {
                var go=new GameObject("战场箭石"){layer=AtlasLayer};
                go.transform.SetParent(_root.transform,false);
                _combatFilter=go.AddComponent<MeshFilter>();
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=_art.ModelMaterial;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                _combatMesh=new Mesh{name="战场箭石"};
                _combatMesh.MarkDynamic();
                _combatFilter.sharedMesh=_combatMesh;
            }
            _combatMesh.Clear();
            _combatMesh.SetVertices(_effectVertices);
            _combatMesh.SetColors(_effectColors);
            _combatMesh.SetTriangles(_effectIndices,0);
            _combatMesh.RecalculateNormals();
            if(!_combatFilter.gameObject.activeSelf)_combatFilter.gameObject.SetActive(true);
        }

        void ClearCombat()
        {
            if(_combatMesh!=null)Object.Destroy(_combatMesh);
            _combatFilter=null;_combatMesh=null;
            _fronts.Clear();
        }
    }
}
