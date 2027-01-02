using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // Save the order on the same snapshot as its route. A missing target
    // (older saves, or a plain ground tap) always decodes to None, even when
    // Unity deserializes fields without invoking a constructor.
    [Serializable]
    public struct FieldTarget
    {
        public enum Type { None, Column, Structure }
        public Type Kind;
        public int Side,From,To;
        public static FieldTarget Column(int side,int from,int to) =>
            new FieldTarget{Kind=Type.Column,Side=side,From=from,To=to};
        public static FieldTarget Structure(int side,int building) =>
            new FieldTarget{Kind=Type.Structure,Side=side,To=building};
        public bool Matches(RealmJob j) => Kind==Type.Column && j.Side==Side && j.From==From && j.To==To;
    }

    public sealed partial class RealmState
    {
        // In units of the displayed soldier scale. Stand farther back for
        // a horse, long spear, bow, or siege engine.
        public static float WeaponDistance(string role) => role switch
        {
            "breaker"=>9.4f, "cavalry"=>2.62f, "pike"=>1.72f,
            "bow"=>5.35f, "medic"=>3.85f, _=>1.32f
        };

        // The combat clock resolves volleys at two-second intervals. A fast
        // pair can swap sides between ticks. Both the view and the simulation
        // use the first contact on their actual routes, including corners.
        bool HostileColumn(RealmJob j) =>
            j.Number>0 && j.ContactTime==0 && (j.Kind=="move" || j.Kind=="aid") && FieldEnemy(j.Side);
        bool FieldEnemy(int side)
        {
            if(side==Player || (uint)side>=Powers.Count || !Powers[side].Active)return false;
            // Called per moving pair in the renderer. Avoid allocating a
            // capturing predicate on every pass through the pact list.
            foreach(var pact in Pacts)if(pact.Between(side,Player) && pact.Peace>Time)return false;
            return true;
        }

        static bool Pursuing(WorldPawn p) =>
            p.Order==WorldPawnOrder.Move && p.Kind==WorldPawnKind.Army && p.Soldiers>0 &&
            (p.Objective.Kind==FieldTarget.Type.Column || p.Objective.Kind==FieldTarget.Type.None && p.AttackMove);

        public bool InterceptTarget(WorldPawn p,RealmJob job) =>
            Pursuing(p) && (p.Objective.Kind==FieldTarget.Type.None || p.Objective.Matches(job)) && HostileColumn(job);

        float Reach(WorldPawn p) => Math.Min(6.4f,SiteRadius/8f*Math.Max(1.45f,WeaponDistance(p.Troop)));

        // Re-check the objective on the authoritative seat before changing
        // the old route, detaching a garrison or charging for an order.
        bool ValidObjective(FieldTarget target)
        {
            if(!FieldEnemy(target.Side))return false;
            switch(target.Kind)
            {
                case FieldTarget.Type.Column:
                    return Jobs.Exists(j=>target.Matches(j) && HostileColumn(j));
                case FieldTarget.Type.Structure:
                    return Powers[target.Side].Town?.Exists(b=>b.Id==target.To && b.Ready && b.Health>0 &&
                        b.Kind!="base" && !IsClearing(b.Kind))==true;
                default:return false;
            }
        }

        // Gather the actual turns and terrain speed transitions for the two
        // routes. All previews of a volley use the same line segments. Ending
        // a segment at the current frame instead would move its chord every
        // frame and could erase a contact on the inside of a bend.
        void AddTurns(List<double> times,float[] path,float length,long depart,long arrive,
            double start,double end)
        {
            if(arrive<=start || depart>=end || start>=end)return;
            if(depart>start)times.Add(depart);
            if(arrive<end){times.Add(arrive);end=arrive;}
            if(path==null || length<=0)return;
            var profile=ActiveTerrain?.Timing(path);
            long duration=arrive-depart;
            profile?.AddChanges(times,depart,duration,start,end);
            double distance=0;
            for(int i=2;i<path.Length-2;i+=2)
            {
                double dx=path[i]-path[i-2],dy=path[i+1]-path[i-1];
                distance+=Math.Sqrt(dx*dx+dy*dy);
                double fraction=distance/length;
                double at=depart+duration*(profile?.TimeAt(fraction)??fraction);
                if(at>=end)break;
                if(at>start)times.Add(at);
            }
        }

        bool Meet(FieldContacts contacts,WorldPawn p,RealmJob j,double start,double end,out double time)
        {
            double stop=contacts.Clock(j,double.PositiveInfinity);
            long marchStart=MarchStart(j);
            long visible=j.HaltedAt>0 && j.HaltedAt<marchStart?j.HaltedAt:marchStart;
            start=Math.Max(start,Math.Max(p.Started,visible));
            time=start;
            if(start>end)return false;
            float reach=Reach(p);
            void Delta(double t,out float x,out float y)
            {
                PawnPosition(p,t,out float px,out float py);
                FieldPosition(j,Math.Min(stop,t),out float ex,out float ey);
                x=px-ex;y=py-ey;
            }
            Delta(start,out float ax,out float ay);
            float gap=ax*ax+ay*ay;
            if(gap<=(reach+.001f)*(reach+.001f))return true;
            if(start>=end)return false;
            var turns=contacts.Turns;
            turns.Clear();
            double horizon=Math.Max(start+2,end);
            AddTurns(turns,p.Route,p.RouteLength,p.Started,p.Arrives,start,horizon);
            AddTurns(turns,j.Track,j.Distance,marchStart,j.Due,start,Math.Min(stop,horizon));
            if(stop>start && stop<horizon)turns.Add(stop);
            turns.Add(horizon);
            turns.Sort();
            double a=start;
            foreach(double b in turns)
            {
                if(a>=end)break;
                if(b<=a)continue;
                Delta(b,out float bx,out float by);
                double dx=bx-ax,dy=by-ay,sq=dx*dx+dy*dy;
                double closing=-(ax*dx+ay*dy);
                double outside=(double)ax*ax+(double)ay*ay-(double)reach*reach;
                if(outside<=0){time=a;return true;}
                double disc=closing*closing-sq*outside;
                if(closing>0 && disc>=0)
                {
                    double u=outside/(closing+Math.Sqrt(disc));
                    if(u<=1.000001)
                    {
                        time=a+(b-a)*Math.Min(1,u);
                        return time<=end;
                    }
                }
                ax=bx;ay=by;a=b;
            }
            return false;
        }

        // Share the initial route samples across all pairs in a preview.
        // Even a route with many turns cannot leave a circle containing its
        // entire remaining travel over this interval.
        internal readonly struct Sweep
        {
            readonly float x,y,radius;
            internal Sweep(float x,float y,float radius){this.x=x;this.y=y;this.radius=radius;}
            internal bool Overlaps(Sweep other)
            {
                float dx=x-other.x,dy=y-other.y,r=radius+other.radius+.01f;
                return dx*dx+dy*dy<=r*r;
            }
        }

        // A preview must never modify a route. Keep separate scratch storage
        // for the presentation and simulation calls.
        public sealed class FieldContacts
        {
            internal readonly List<double> Turns=new(12);
            internal readonly List<(WorldPawn Pawn,Sweep Area)> Soldiers=new();
            internal readonly List<(RealmJob Job,Sweep Area)> Routes=new();
            internal readonly Dictionary<WorldPawn,(RealmJob Job,double At,Sweep Area)> Units=new();
            internal readonly Dictionary<RealmJob,double> Columns=new();
            public double Clock(WorldPawn p,double now) => Units.TryGetValue(p,out var pair)?Math.Min(now,pair.At):now;
            public double Clock(RealmJob j,double now) => Columns.TryGetValue(j,out var at)?Math.Min(now,at):now;
        }
        [NonSerialized] FieldContacts _meetings;

        public void FindContacts(FieldContacts contacts,double start,double end)
        {
            contacts.Units.Clear();
            contacts.Columns.Clear();
            contacts.Soldiers.Clear();
            contacts.Routes.Clear();
            if(!DirectControl || AllAI)return;
            foreach(var p in Pawns)
            {
                if(!Pursuing(p) || p.Started>end)continue;
                PawnPosition(p,start,out float x,out float y);
                float length=p.Route?.Length>=4 && p.RouteLength>0
                    ? p.RouteLength : Math.Abs(p.ToX-p.FromX)+Math.Abs(p.ToY-p.FromY);
                float radius=Reach(p)+length*(PawnProgress(p,end)-PawnProgress(p,start));
                contacts.Soldiers.Add((p,new Sweep(x,y,radius)));
            }
            if(contacts.Soldiers.Count==0)return;
            foreach(var j in Jobs)
            {
                if(j.Track==null || j.Track.Length<4 || !HostileColumn(j))continue;
                FieldPosition(j,start,out float x,out float y);
                float radius=j.Distance*(MarchProgress(j,end)-MarchProgress(j,start));
                contacts.Routes.Add((j,new Sweep(x,y,radius)));
            }
            if(contacts.Routes.Count==0)return;
            void Consider((WorldPawn Pawn,Sweep Area) unit,(RealmJob Job,Sweep Area) route)
            {
                if(!unit.Area.Overlaps(route.Area))return;
                var p=unit.Pawn;
                var j=route.Job;
                if(p.Objective.Kind!=FieldTarget.Type.None && !p.Objective.Matches(j))return;
                if(Meet(contacts,p,j,start,end,out double when) &&
                   (!contacts.Units.TryGetValue(p,out var prior) || when<prior.At))
                    contacts.Units[p]=(j,when,route.Area);
            }
            foreach(var unit in contacts.Soldiers)
                foreach(var route in contacts.Routes)Consider(unit,route);

            // Resolve only the earliest outstanding stop. A column which has
            // halted can intercept another soldier before that soldier meets a
            // different column, or leave the second soldier's lane entirely.
            // Never freeze a column on a prediction that has been superseded.
            while(true)
            {
                RealmJob halted=null;
                Sweep area=default;
                double at=double.PositiveInfinity;
                foreach(var pair in contacts.Units.Values)
                    if(pair.At<at && !contacts.Columns.ContainsKey(pair.Job))
                    { halted=pair.Job;at=pair.At;area=pair.Area; }
                if(halted==null)return;
                contacts.Columns.Add(halted,at);
                foreach(var unit in contacts.Soldiers)
                {
                    var p=unit.Pawn;
                    if(contacts.Units.TryGetValue(p,out var hit) && hit.At<=at)continue;
                    if(hit.Job==halted)
                    {
                        contacts.Units.Remove(p);
                        foreach(var route in contacts.Routes)Consider(unit,route);
                    }
                    else Consider(unit,(halted,area));
                }
            }
        }

        // Cut only the consumed part of a route, preserving all future turns.
        // A fresh start at the next exchange holds both feet until then.
        static float[] RemainingPath(float[] route,float done,float x,float y)
        {
            if(route==null || route.Length<4 || done<=0)return route;
            int i=2;
            for(;i<route.Length-2;i+=2)
            {
                float dx=route[i]-route[i-2],dy=route[i+1]-route[i-1];
                float length=(float)Math.Sqrt(dx*dx+dy*dy);
                if(done<length)break;
                done-=length;
            }
            float[] tail=new float[route.Length-i+2];
            tail[0]=x;tail[1]=y;
            Array.Copy(route,i,tail,2,route.Length-i);
            return tail;
        }

        // A column may finish its leg on the odd second between volleys.
        // If intercepted, stop it before Finish consumes that leg. Damage
        // is still resolved only on the next regular combat tick.
        bool HoldArrivingColumns()
        {
            if(AllAI)return false;
            foreach(var column in Jobs)
            {
                if(column.Due>Time || column.Track==null || !HostileColumn(column))continue;
                _meetings??=new FieldContacts();
                FindContacts(_meetings,Time-1,Time);
                foreach(var j in _meetings.Columns.Keys)
                    if(j.Due<=Time)
                    {
                        HoldContacts(_meetings);
                        return true;
                    }
                break;
            }
            return false;
        }

        void HoldContacts(FieldContacts contacts)
        {
            long resume=Time-Time%2+2;
            foreach(var pair in contacts.Units)
            {
                var p=pair.Key;
                var (j,at,_)=pair.Value;
                p.Objective=FieldTarget.Column(j.Side,j.From,j.To);
                PawnPosition(p,at,out p.FromX,out p.FromY);
                p.Route=RemainingPath(p.Route,p.RouteLength*PawnProgress(p,at),p.FromX,p.FromY);
                if(p.Route?.Length>=4)p.RouteLength=PathDistance(p.Route);
                p.Started=resume;
                p.Arrives=p.Started+Math.Max(1,(long)Math.Ceiling(p.Arrives-at));
            }
            foreach(var pair in contacts.Columns)
            {
                var j=pair.Key;
                double at=pair.Value;
                FieldPosition(j,at,out float x,out float y);
                j.Track=RemainingPath(j.Track,j.Distance*MarchProgress(j,at),x,y);
                j.Distance=PathDistance(j.Track);
                // A second soldier joining a stationary fight consumes
                // none of the column's remaining travel time.
                j.Due=resume+Math.Max(1,(long)Math.Ceiling(j.Due-Math.Max(at,j.LegStart)));
                j.HaltedAt=Time;
                j.LegStart=resume;
            }
        }
    }
}
