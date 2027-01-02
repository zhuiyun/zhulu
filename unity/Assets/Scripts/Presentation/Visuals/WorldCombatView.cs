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
        readonly CombatSlot[] _assaultLine=new CombatSlot[12],_defenseLine=new CombatSlot[3];
        MeshFilter _combatFilter;
        Mesh _combatMesh;

        // Preserve each survivor's rig when a casualty is replaced by the
        // last archer, or a defending line closes up. Release dead slots
        // before drawing survivors, including on the final capture tick.
        readonly List<(int Old,int Next,Actor Unit)> _rankChanges=new(16);
        readonly List<(Actor Unit,long Tick)> _falling=new(8);

        void ResolveFront()
        {
            _rankChanges.Clear();
            foreach(var pair in _actors)
            {
                var a=pair.Value;
                var j=a.Battle;
                if(j==null || j.LastExchange<=0 || a.Seen>=j.LastExchange ||
                   a.Seen<j.LastExchange-.45 || _clock<j.LastExchange ||
                   _clock>=j.LastExchange+CombatSlot.FallSeconds || !a.Model.Root.activeSelf)continue;
                int lost=a.Defending?j.DefenseLost:j.AttackLost;
                if(lost==0)continue;
                a.RejoinFrom=a.FrontAnchor;
                a.RejoinTick=j.LastExchange;
                int rank=j.SurvivingRank(a.Rank,a.Defending);
                if(rank!=a.Rank)_rankChanges.Add((pair.Key,rank,a));
            }
            foreach(var item in _rankChanges)_actors.Remove(item.Old);
            foreach(var item in _rankChanges)
            {
                var a=item.Unit;
                long tick=a.Battle.LastExchange;
                if(item.Next<0)
                {
                    _falling.Add((a,tick));
                    continue;
                }
                int id=item.Old-a.Rank+item.Next;
                if(_actors.TryGetValue(id,out var prior))
                {
                    prior.Model.Root.SetActive(false);
                    Object.Destroy(prior.Model.Root);
                }
                a.Rank=item.Next;
                a.Seen=tick;
                _actors[id]=a;
            }
        }

        // ResolveFront has already removed the dead and applied the last
        // replacement order. Never transfer a defender or a reused watch slot.
        void OccupyFront()
        {
            _rankChanges.Clear();
            foreach(var pair in _actors)
            {
                var a=pair.Value;
                var j=a.Battle;
                if(j==null || a.Defending || j.Side!=_realm.Player || !a.Model.Root.activeSelf)continue;
                var pawn=j.Occupant(a.Rank);
                if(pawn==null || pawn!=_realm.Pawn(pawn.Id) || a.Role!=SoldierRole(pawn) ||
                   _actors.ContainsKey(pawn.Id) || _clock<j.LastExchange || _clock-j.LastExchange>=CombatSlot.FallSeconds)continue;
                _rankChanges.Add((pair.Key,pawn.Id,a));
            }
            foreach(var item in _rankChanges)
            {
                var a=item.Unit;
                var j=a.Battle;
                var pawn=j.Occupant(a.Rank);
                var foot=a.Model.Root.transform.localPosition;
                var path=OccupationPath(foot,pawn);
                if(path!=null)
                {
                    float pace=a.Vehicle?1.15f:a.Mounted?2.75f:1.85f;
                    a.Occupation=new GarrisonWalk(path,j.LastExchange+.28+.075*a.Rank,pace);
                }
                _actors.Remove(item.Old);
                _actors[item.Next]=a;
                a.Battle=null;
                a.Pawn=pawn;
                a.Clock=a.Seen;
                a.Motion.Stop();
                a.RejoinTick=0;
                a.IdleSince=-1;
            }
        }

        float[] OccupationPath(Vector3 foot,WorldPawn pawn)
        {
            float sx=foot.x,sy=-foot.z,tx=pawn.FromX,ty=pawn.FromY;
            var center=Vector3.zero;
            var inverse=Quaternion.identity;
            var bounds=default(Bounds);
            bool site=_battleSites.TryGetValue(pawn.Site,out var model);
            if(site)
            {
                var t=model.transform;
                center=t.localPosition;
                inverse=Quaternion.Inverse(t.localRotation);
                bounds=_art.ModelBounds(model.sharedMesh);
                bounds.center*=t.localScale.x;
                bounds.size*=t.localScale.x;
            }
            float Clearance(float x,float y)
            {
                var local=inverse*(new Vector3(x,0,-y)-center);
                local.y=bounds.center.y;
                return bounds.SqrDistance(local);
            }
            float margin=site ? Mathf.Min(.11f,Mathf.Min(Clearance(tx,ty),Clearance(sx,sy))) : 0;
            bool Open(float x,float y)
            {
                if(x<Mathf.Min(sx,tx)-3 || x>Mathf.Max(sx,tx)+3 ||
                   y<Mathf.Min(sy,ty)-3 || y>Mathf.Max(sy,ty)+3)return false;
                return (margin<=0 || Clearance(x,y)>=margin) && !_realm.TerrainBlocked(x,y) &&
                    !_realm.ObstacleAt(x,y) && !_realm.InCapitalFootprint(x,y);
            }
            return WorldRouting.Find(sx,sy,tx,ty,Open,.45f,_realm.Width,_realm.WorldHeight);
        }

        void DrawFallen()
        {
            for(int i=_falling.Count-1;i>=0;i--)
            {
                var (a,tick)=_falling[i];
                float age=(float)(_clock-tick);
                string clip=a.Mounted && a.Model.Has("Fall")?"Fall":"Death";
                if(age<0 || age>=CombatSlot.FallSeconds || Overview || !_art.Detailed || (!a.Vehicle && !a.Model.Has(clip)))
                {
                    a.Model.Root.SetActive(false);
                    Object.Destroy(a.Model.Root);
                    _falling.RemoveAt(i);
                    continue;
                }
                var root=a.Model.Root.transform;
                if(a.Vehicle)
                {
                    // These rigs have no death track. Settle onto a broken axle
                    // from the last displayed pose, even if the clock is paused.
                    if(a.Clip!="Disabled")
                    {
                        a.RejoinFrom=root.localEulerAngles;
                        a.Clip="Disabled";
                    }
                    float tilt=Mathf.SmoothStep(0,15,age/.42f);
                    root.localRotation=Quaternion.Euler(a.RejoinFrom)*Quaternion.AngleAxis(tilt,Vector3.forward);
                }
                else
                {
                    a.Clip=clip;
                    a.Model.Animate(clip,age/CombatSlot.FallSeconds,Mathf.Max(0,(float)(_watchMotion-a.Clock)));
                }
                a.Clock=_watchMotion;
                Contact(a.Model.RestBounds,root);
                ImpactFlash(root.localPosition,root.localRotation*Vector3.forward,age,a.Rank);
            }
        }

        void BeginCombat()
        {
            _fronts.Clear();
            _forming.Clear();
            _approaching.Clear();
            ResolveFront();
            OccupyFront();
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
        bool PawnStrike(Actor actor,WorldPawn pawn,float x,float y,out CombatBeat beat,out Vector3 target)
        {
            beat=default;target=default;
            if(pawn.Kind!=WorldPawnKind.Army || pawn.Soldiers<=0)return false;
            var hit=pawn.Impact;
            long due=_realm.Time-_realm.Time%2+2;
            if(hit.Active(_clock) && (_clock-hit.Tick<.48 || pawn.Started>_clock && pawn.ChaseSide>=0))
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
                    actor.SiegeTarget=b;
                    actor.SiegeDue=due;
                    target=new Vector3(b.X,0,-b.Y);
                    beat=new CombatBeat(new FieldImpact(due,b.X,b.Y,0,false),pawn.Troop,_clock,0);
                    return true;
                }
            }
            if(pawn.ChaseSide>=0 || pawn.AttackMove)
            {
                foreach(var march in _realm.Jobs)
                {
                    if(march.Side==_realm.Player || !_realm.InterceptTarget(pawn,march) || !MarchVisible(march))continue;
                    _realm.FieldPosition(march,_crossings.Clock(march,_clock),out float tx,out float ty);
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

        // Aim at the near edge of the structure. Only the simulation's
        // confirmed hit may light up the wall, even on the final blow.
        void SiegeContact(Actor actor,WorldPawn pawn,Vector3 pos,Vector3 facing,ref Vector3 aim)
        {
            var b=actor.SiegeTarget;
            if(b==null || aim.x!=b.X || aim.z!=-b.Y)return;
            double age=_clock-actor.SiegeDue;
            if(age< -1.41 || age>=.48)return;
            float gap=Vector3.Dot(aim-pos,facing);
            aim-=facing*Mathf.Min(RealmState.BuildingRadius(b.Kind),Mathf.Max(0,gap-.2f));
            if(age<0 || pawn.Impact.Tick!=actor.SiegeDue || !CombatBeat.Engine(pawn.Troop))return;
            aim.y=_art.FootHeight(aim.x,-aim.z,pos.y)+LocalScale;
            ImpactFlash(aim-facing*(LocalScale*.6f),facing,(float)age,pawn.Id);
        }

        static Vector3 Aim(Vector3 pos,Vector3 target,Vector3 fallback)
        {
            var facing=target-pos;
            facing.y=0;
            if(facing.sqrMagnitude>.0001f)return facing.normalized;
            return fallback.sqrMagnitude>.0001f?fallback.normalized:Vector3.forward;
        }

        Vector3 AttackStep(Vector3 pos,Vector3 direction,CombatBeat beat,bool survivor=false)
        {
            float step=survivor ? beat.Advance : beat.Step;
            if(step==0)return pos;
            var to=pos+direction*(LocalScale*step);
            return BattleGround(ref to)?to:pos;
        }

        static string StrikeClip(Actor actor,string role)
        {
            if(actor.Model.Has("FieldStrike"))return "FieldStrike";
            string key=CombatBeat.Backup(role,actor.Mounted,actor.Vehicle);
            return actor.Model.Has(key)?key:actor.Model.Has("Attack")?"Attack":"Idle";
        }

        // Losing a front rank can move several rows forward. Keep the old
        // positions through the fall, then close ranks on the world clock.
        Vector3 CloseRank(int id,RealmJob job,Vector3 end,out float travel)
        {
            travel=0;
            double age=_clock-job.LastExchange;
            if(job.LastExchange<=0 || age<0 || age>=CombatSlot.FallSeconds+CombatSlot.ReformSeconds ||
               !_actors.TryGetValue(id,out var actor) || actor.Battle!=job ||
               actor.RejoinTick!=job.LastExchange)return end;
            var start=actor.RejoinFrom;
            start.y=end.y;
            float distance=(end-start).magnitude;
            if(distance<.01f)return end;
            float progress=CombatSlot.Reform(age);
            var current=Vector3.Lerp(start,end,progress);
            if(!BattleGround(ref current))return end;
            if(distance>LocalScale*.8f)travel=distance*progress;
            return current;
        }

        bool Vacating(RealmJob job,int rank,bool defending)
        {
            foreach(var item in _falling)
            {
                var a=item.Unit;
                if(a.Battle==job && a.Defending==defending && a.Rank==rank && _clock-item.Tick<CombatSlot.FallSeconds)return true;
            }
            return false;
        }

        readonly Dictionary<int,(Vector3 Center,Vector3 Facing)> _forming=new();
        readonly Dictionary<int,(Vector3 Start,Vector3 Stop,Vector3 Facing,float Span)> _approaching=new();
        readonly WorldPawn[] _incoming=new WorldPawn[12];

        static Vector3 FromEnd(float[] path,Vector3 start,Vector3 end,float remaining)
        {
            if(path==null || path.Length<4)return Vector3.MoveTowards(end,start,remaining);
            for(int i=path.Length-4;i>=0;i-=2)
            {
                var point=new Vector3(path[i],0,-path[i+1]);
                float length=(point-end).magnitude;
                if(length>=remaining)return Vector3.MoveTowards(end,point,remaining);
                remaining-=length;
                end=point;
            }
            return end;
        }

        // Calculate this both before and after the simulation transfers the
        // pawns. Use the last stretch of the leader's route, not its home city.
        Vector3 BattleFront(Province site,WorldPawn lead,Vector3 end,ref Vector3 dir)
        {
            float s=LocalScale;
            if(lead!=null)
            {
                end=new Vector3(lead.ToX,0,-lead.ToY);
                var start=FromEnd(lead.Route,new Vector3(lead.FromX,0,-lead.FromY),end,15*s);
                dir=Aim(start,end,dir);
            }
            var front=end+dir*((lead!=null?-2.2f:1.32f)*s);
            if(_battleSites.TryGetValue(site.Id,out var model))
            {
                var center=model.transform.localPosition;
                front=center-dir*(Perimeter(model,-dir)+1.3f*s);
            }
            // Pull a blocked line back toward the incoming troops. Never put
            // the first rank inside a building just because the edge is wet.
            var check=front;
            for(int i=0;i<10;i++,check-=dir*(.65f*s))
            {
                var first=check-dir*(1.32f*s);
                if(BattleGround(ref check) && BattleGround(ref first))return check;
            }
            return front;
        }

        Vector3 AttackPoint(Vector3 front,Vector3 dir,CombatSlot slot)
        {
            var point=front+(Vector3.Cross(Vector3.up,dir)*slot.Across-dir*slot.Depth)*LocalScale;
            for(int k=0;k<6;k++)
            {
                if(BattleGround(ref point))return point;
                point-=dir*(.65f*LocalScale);
            }
            return point;
        }

        static float LegLength(WorldPawn pawn) => pawn.RouteLength>0 ? pawn.RouteLength :
            Vector2.Distance(new Vector2(pawn.FromX,pawn.FromY),new Vector2(pawn.ToX,pawn.ToY));

        static string SoldierRole(WorldPawn p) => string.IsNullOrEmpty(p.Troop)?"guard":p.Troop;

        void FormParty(Province site)
        {
            int count=0;
            float rear=0;
            var dir=Vector3.forward;
            Vector3 front=default;
            // The first twelve must match the visible engagement exactly.
            // Stage larger forces in batches behind them so no reserve pawn
            // follows its original route through the defenders.
            foreach(var pawn in _realm.Pawns)
            {
                if(pawn.Order!=WorldPawnOrder.Attack || pawn.TargetSite!=site.Id || pawn.Soldiers<=0)continue;
                if(count==0 && rear==0)
                {
                    front=BattleFront(site,pawn,default,ref dir);
                    _forming[site.Id]=(front,dir);
                }
                for(int i=0;i<pawn.Soldiers;i++)
                {
                    _incoming[count]=i==0?pawn:null;
                    _assaultLine[count++].Role=SoldierRole(pawn);
                    if(count==_incoming.Length)
                    {
                        rear=StageRanks(front,dir,count,rear);
                        count=0;
                    }
                }
            }
            if(count>0)StageRanks(front,dir,count,rear);
        }

        float StageRanks(Vector3 front,Vector3 dir,int count,float rear)
        {
            float next=CombatSlot.Arrange(_assaultLine,count,rear);
            for(int i=0;i<count;i++)
            {
                var p=_incoming[i];
                if(p==null)continue;
                var end=new Vector3(p.ToX,0,-p.ToY);
                var stop=AttackPoint(front,dir,_assaultLine[i]);
                stop.y=0;
                float span=Mathf.Min(LegLength(p),(end-stop).magnitude+11*LocalScale);
                var start=FromEnd(p.Route,new Vector3(p.FromX,0,-p.FromY),end,span);
                _approaching[p.Id]=(start,stop,dir,span);
                _incoming[i]=null;
            }
            return next;
        }

        // Preserve the skinned instance, feet, animation crossfade, team
        // colour and heading when a direct unit becomes a battle rank.
        void TransferRanks(RealmJob job,int key)
        {
            if(job.LastExchange>0)return;
            int rank=0;
            for(int n=0;rank<12;n++)
            {
                var pawn=job.Arrival(n);
                if(pawn==null)break;
                if(_actors.TryGetValue(pawn.Id,out var actor) && actor.Pawn==pawn &&
                    !_actors.ContainsKey(key+rank) && SoldierRole(pawn)==RealmState.MarchKind(job,rank))
                {
                    _actors.Remove(pawn.Id);
                    _actors[key+rank]=actor;
                    actor.Role=SoldierRole(pawn);
                    actor.Pawn=null;
                    actor.Clock=_watchMotion-Math.Max(0,_clock-actor.Seen);
                }
                rank+=pawn.Soldiers;
            }
        }

        void FightLine(RealmJob job,Province site,int key,Vector3 front,Vector3 dir,ref int used,
            float approach=1,Vector3 start=default,Vector3 marchAcross=default,bool contact=true)
        {
            float s=LocalScale;
            var across=Vector3.Cross(Vector3.up,dir);
            bool local=_neutralSites.ContainsKey(site.Id);
            bool first=!_fronts.ContainsKey(site.Id);
            if(contact)
            {
                TransferRanks(job,key);
                if(first)_fronts[site.Id]=(job,front,dir);
            }
            else if(first)_forming.TryAdd(site.Id,(front,dir));
            int defenders=Math.Min(local?2:3,site.Garrison);
            int visible=Math.Min(12,job.Number);
            for(int i=0;i<visible;i++)_assaultLine[i].Role=RealmState.MarchKind(job,i);
            for(int i=0;i<defenders;i++)_defenseLine[i].Role=local?"guard":Defender(site,i);
            CombatSlot.Arrange(_assaultLine,visible);
            CombatSlot.Arrange(_defenseLine,defenders);
            float nearest=float.PositiveInfinity;
            for(int i=0;i<defenders;i++)nearest=Mathf.Min(nearest,_defenseLine[i].Depth);
            int leading=Math.Min(3,visible);
            float cursor=0;
            for(int i=0;i<leading;i++)cursor-=CombatSlot.Width(_assaultLine[i].Role)*.5f;
            for(int i=0;i<visible;i++)
            {
                var slot=_assaultLine[i];
                string role=slot.Role;
                var point=AttackPoint(front,dir,slot);
                if(!contact)
                {
                    // Preserve the three marching lanes. Remaining ranks
                    // follow the leaders in from the rear before first contact.
                    float width=CombatSlot.Width(role);
                    var origin=i<leading ? start+marchAcross*((cursor+width*.5f)*s) :
                        start+(across*slot.Across-dir*slot.Depth)*s;
                    cursor+=width;
                    var current=Vector3.Lerp(origin,point,approach);
                    if(!BattleGround(ref current))continue;
                    var heading=Aim(origin,point,dir);
                    WatchActor(key+i,job.Side,current,heading,approach<.999f?"Walk":"Idle",ref used,
                        (point-origin).magnitude*approach,-1,role,lane:i,march:job);
                    continue;
                }
                if(!BattleGround(ref point))continue;
                // A replacement from outside the visible twelve has no
                // previous pose. Let its predecessor finish falling first.
                if(!_actors.ContainsKey(key+i) && Vacating(job,i,false))continue;
                point=CloseRank(key+i,job,point,out float travel);
                int opponent=CombatSlot.Nearest(_defenseLine,defenders,slot.Across);
                var defender=_defenseLine[opponent];
                var aim=front+(across*defender.Across+dir*(defender.Depth-nearest))*s;
                if(local && _locals.TryGetValue(3*site.Id+opponent,out var guard) && guard.Placed)
                {
                    var foot=guard.VisibleAt==_clock ? guard.StepOrigin : guard.Position;
                    var close=foot-front;
                    close.y=0;
                    if(close.sqrMagnitude<6*s*s)aim=foot;
                }
                if(role=="medic")aim=front-dir*(1.6f*s);
                var facing=aim-point;facing.y=0;
                if(facing.sqrMagnitude>.0001f)facing.Normalize();else facing=dir;
                // Back ranks with short weapons stay ready. They only step
                // into the fighting line when an actual front rank is lost.
                bool ready=slot.Ready;
                if(!ready)facing=dir;
                bool stepping=travel>0 && !CombatBeat.Support(role);
                WatchActor(key+i,job.Side,point,facing,stepping?"Walk":ready?"Attack":"Idle",ref used,travel,-1,role,
                    job,aim,i);
            }
            if(!first || local)return;
            for(int i=0;i<defenders;i++)
            {
                var slot=_defenseLine[i];
                var point=front+(across*slot.Across+dir*(slot.Depth-nearest))*s;
                if(!BattleGround(ref point))continue;
                if(!contact)
                {
                    WatchActor(key+12+i,site.Owner,point,-dir,"Idle",ref used,0,-1,slot.Role);
                    continue;
                }
                if(!_actors.ContainsKey(key+12+i) && Vacating(job,i,true))continue;
                point=CloseRank(key+12+i,job,point,out float travel);
                var attacker=_assaultLine[CombatSlot.Nearest(_assaultLine,visible,slot.Across)];
                var target=front+(across*attacker.Across-dir*attacker.Depth)*s;
                bool stepping=travel>0 && !CombatBeat.Support(slot.Role);
                WatchActor(key+12+i,site.Owner,point,Aim(point,target,-dir),stepping?"Walk":slot.Ready?"Attack":"Idle",
                    ref used,travel,-1,slot.Role,job,target,i,true);
            }
        }

        // Keep the last displayed casualty just long enough for a single
        // fall. A reloaded job has no exchange stamp, so it cannot replay it.
        bool FinishCombat(Actor actor)
        {
            if(!actor.Model.Root.activeSelf || !_art.Detailed || Overview)return false;
            if(actor.Battle!=null)return false; // Handled by ResolveFront, even on occupation.
            var field=actor.March?.Impact ?? actor.Pawn?.Impact ?? default;
            long when=field.Tick;
            int lost=field.Losses;
            int remaining=actor.March?.Number??0;
            if(!CombatBeat.Fall(_clock,actor.Seen,when,actor.Rank,remaining,lost,out float phase))return false;
            string clip=actor.Mounted && actor.Model.Has("Fall")?"Fall":"Death";
            if(!actor.Model.Has(clip))return false;
            actor.Model.Animate(clip,phase,Mathf.Max(0,(float)(_watchMotion-actor.Clock)));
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

        // Ground crescents are part of the same transient mesh as arrows.
        // Only engaged troops get them. They face the opponent and follow
        // the ground on each side of the model, including on sloping roads.
        void CombatFoot(Vector3 pos,Vector3 facing,Color32 team)
        {
            if(_scale*LocalScale<10 || _effectVertices.Count>3400)return;
            var right=Vector3.Cross(Vector3.up,facing);
            Vector3 last=default,inner=default;
            float radius=.59f*LocalScale;
            float floor=_art.FootHeight(pos.x,-pos.z,pos.y)+.038f;
            var center=new Vector3(pos.x,floor,pos.z);
            float dx=_art.FootHeight(pos.x+radius,-pos.z,pos.y)+.038f-floor;
            float dz=_art.FootHeight(pos.x,-pos.z-radius,pos.y)+.038f-floor;
            if(Mathf.Abs(dx)+Mathf.Abs(dz)>radius*.75f)return;
            for(int i=0;i<=10;i++)
            {
                float angle=(i-5)*.46f;
                var ray=(right*Mathf.Sin(angle)-facing*Mathf.Cos(angle))*radius;
                var outside=center+ray;
                outside.y+=(dx*ray.x+dz*ray.z)/radius;
                var inside=Vector3.Lerp(center,outside,.78f+.04f*Mathf.Abs(i-5));
                if(i>0 && Mathf.Abs(outside.y-last.y)<radius*.6f && Mathf.Abs(outside.y-floor)<radius*.7f)
                {
                    Facet(last,outside,inner,team);
                    Facet(inner,outside,inside,team);
                }
                last=outside;inner=inside;
            }
        }

        void BladeSweep(Vector3 pos,Vector3 facing,float phase)
        {
            float time=(phase-.40f)/.27f;
            if(time<=0 || time>=1 || _scale*LocalScale<13 || _effectVertices.Count>3800)return;
            var right=Vector3.Cross(Vector3.up,facing);
            float s=LocalScale;
            Vector3 edge=default,inner=default;
            for(int i=0;i<=6;i++)
            {
                float fraction=i/6f;
                float yaw=(time-.5f)*2.06f+.84f*(fraction-.66f);
                var dir=facing*Mathf.Cos(yaw)+right*Mathf.Sin(yaw);
                var next=pos+s*(Vector3.up*(1.24f-.32f*yaw)+dir*1.04f);
                var inside=next-dir*(s*.12f*Mathf.Sin(Mathf.PI*fraction)*Mathf.Sin(Mathf.PI*time));
                if(i>0)
                {
                    var c=new Color32(255,235,161,255);
                    if(i>1)Facet(edge,next,inner,c);
                    if(i<6)Facet(inner,next,inside,c);
                }
                edge=next;inner=inside;
            }
        }

        void CombatEffects(CombatBeat beat,string role,Vector3 pos,Vector3 target,Vector3 facing,int lane,float modelScale=0,bool front=false)
        {
            if(_scale*LocalScale<5 || _effectVertices.Count>4200)return;
            float scale=LocalScale;
            if(role=="guard")BladeSweep(pos,facing,beat.Phase);
            if(beat.Fired)
            {
                bool stone=role=="breaker";
                float t=beat.Flight;
                var right=Vector3.Cross(Vector3.up,facing);
                // Match the stone in the sling and the centre of the nocked
                // arrow at release, including different pawn / column scales.
                var launch=pos+(Vector3.up*(stone?4.39f:.96f)+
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
                    // Taper the wake behind the fletching, never beyond the
                    // impact point. Keep the same flight time and endpoints.
                    float trail=Mathf.Min(.94f*scale,(p-launch).magnitude*.65f);
                    if(trail>.08f*scale)
                        Dart(p-shaft*.39f-tangent*trail,p-shaft*.35f,.045f*scale,new Color32(255,219,106,255));
                    Dart(p-shaft*.44f,p+shaft*.38f,.042f*scale,new Color32(112,59,27,255));
                    Dart(p+shaft*.26f,p+shaft*.46f,.084f*scale,new Color32(235,250,255,255));
                    Dart(p-shaft*.46f,p-shaft*.23f,.059f*scale,new Color32(247,218,152,255));
                }
            }
            if(front || !beat.Struck || lane>=3 || beat.Recoil<.05f)return;
            var center=pos+(Vector3.up*.87f+facing*.33f)*scale;
            for(int j=0;j<5;j++)
            {
                var spark=Quaternion.AngleAxis(72*j+lane*11,facing)*Vector3.up*scale;
                Dart(center+spark*.13f,center+spark*(.16f+.37f*beat.Recoil),
                    .047f*scale,new Color32(255,207,89,255));
            }
        }

        // Compact tapered streaks at a resolved hit. No per-hit material,
        // emitter or timer. The burst closes on the same world clock as the fall.
        void ImpactFlash(Vector3 pos,Vector3 facing,float age,int lane)
        {
            if(age<0 || age>=.29f || _scale*LocalScale<5 || _effectVertices.Count>=4200)return;
            var scale=LocalScale;
            float t=age/.29f;
            float width=.116f*scale*(1-t);
            var center=pos+(Vector3.up*(1.02f+.18f*t)+facing*.60f)*scale;
            var right=_camera.transform.localRotation*Vector3.right;
            var up=_camera.transform.localRotation*Vector3.up;
            for(int k=0;k<6;k++)
            {
                float angle=k*1.04719755f+lane*.29f;
                var ray=right*Mathf.Cos(angle)+up*Mathf.Sin(angle);
                float length=(k%2==0?.82f:.62f)*scale;
                var tip=center+ray*length*(.60f+t*.63f);
                var tail=center+ray*length*(.08f+t*1.12f);
                Dart(tail,tip,width,k%2==0?new Color32(255,243,156,255):new Color32(255,160,41,255));
            }
        }

        void EndCombat()
        {
            DrawFallen();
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
                renderer.sharedMaterial=_art.CombatMaterial;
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
            _forming.Clear();
            _approaching.Clear();
            _rankChanges.Clear(); _falling.Clear();
        }
    }
}
