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

        public bool InterceptTarget(WorldPawn p,RealmJob job) =>
            p.Order==WorldPawnOrder.Move && p.Kind==WorldPawnKind.Army && p.Soldiers>0 &&
            (p.Objective.Kind==FieldTarget.Type.None ? p.AttackMove : p.Objective.Matches(job)) &&
            HostileColumn(job);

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

        bool Meet(WorldPawn p,RealmJob j,double start,double end,double stop,out double time)
        {
            start=Math.Max(start,Math.Max(p.Started,j.LegStart));
            time=start;
            if(start>end)return false;
            float reach=Math.Min(6.4f,SiteRadius/8f*Math.Max(1.45f,WeaponDistance(p.Troop)));
            void Delta(double t,out float x,out float y)
            {
                PawnPosition(p,t,out float px,out float py);
                FieldPosition(j,Math.Min(stop,t),out float ex,out float ey);
                x=px-ex;y=py-ey;
            }
            Delta(start,out float ax,out float ay);
            float gap=ax*ax+ay*ay;
            if(gap<=(reach+.001f)*(reach+.001f))return true;
            // Reject distant columns before walking their local trajectory.
            float travel=p.RouteLength>0?p.RouteLength:Math.Abs(p.ToX-p.FromX)+Math.Abs(p.ToY-p.FromY);
            float span=reach+travel*(PawnProgress(p,end)-PawnProgress(p,start))+
                j.Distance*(MarchProgress(j,Math.Min(stop,end))-MarchProgress(j,Math.Min(stop,start)));
            if(gap>(span+.01f)*(span+.01f))return false;
            for(double a=start;a<end;)
            {
                double b=Math.Min(end,a+.125);
                if(a<stop && stop<b)b=stop;
                Delta(b,out float bx,out float by);
                float dx=bx-ax,dy=by-ay,sq=dx*dx+dy*dy;
                float closing=-(ax*dx+ay*dy);
                float disc=closing*closing-sq*(ax*ax+ay*ay-reach*reach);
                if(closing>0 && sq>0 && disc>=0)
                {
                    double u=(closing-Math.Sqrt(disc))/sq;
                    if(u<=1.0001)
                    {
                        time=a+(b-a)*Math.Clamp(u,0,1);
                        return true;
                    }
                }
                ax=bx;ay=by;a=b;
            }
            return false;
        }

        // A preview must never modify a route. Keep separate scratch storage
        // for the presentation and simulation calls.
        public sealed class FieldContacts
        {
            internal readonly Dictionary<WorldPawn,(RealmJob Job,double At)> Units=new();
            internal readonly Dictionary<RealmJob,double> Columns=new();
            public double Clock(WorldPawn p,double now) => Units.TryGetValue(p,out var pair)?Math.Min(now,pair.At):now;
            public double Clock(RealmJob j,double now) => Columns.TryGetValue(j,out var at)?Math.Min(now,at):now;
        }
        [NonSerialized] FieldContacts _meetings;

        public void FindContacts(FieldContacts contacts,double start,double end)
        {
            contacts.Units.Clear();
            contacts.Columns.Clear();
            if(!DirectControl || AllAI)return;
            // Resolve the first soldier to meet each column first. A
            // following soldier must approach the halted target, regardless
            // of the order in which the player selected the soldiers.
            foreach(var p in Pawns)
            {
                if(p.Order!=WorldPawnOrder.Move || (!p.AttackMove && p.ChaseSide<0))continue;
                RealmJob target=null;
                double earliest=double.PositiveInfinity;
                foreach(var j in Jobs)
                {
                    if(j.Side==Player || j.Track==null || j.Track.Length<4 || !InterceptTarget(p,j))continue;
                    if(!Meet(p,j,start,end,end,out double when) || when>=earliest)continue;
                    target=j;earliest=when;
                }
                if(target==null)continue;
                contacts.Units[p]=(target,earliest);
                contacts.Columns[target]=contacts.Clock(target,earliest);
            }
            if(contacts.Columns.Count==0)return;
            foreach(var p in Pawns)
            {
                if(p.Order!=WorldPawnOrder.Move || (!p.AttackMove && p.ChaseSide<0))continue;
                contacts.Units.Remove(p);
                foreach(var pair in contacts.Columns)
                {
                    if(!InterceptTarget(p,pair.Key) ||
                       !Meet(p,pair.Key,start,end,pair.Value,out double when))continue;
                    if(!contacts.Units.TryGetValue(p,out var prior) || when<prior.At)
                        contacts.Units[p]=(pair.Key,when);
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

        void HoldContacts(FieldContacts contacts)
        {
            foreach(var pair in contacts.Units)
            {
                var p=pair.Key;
                var (j,at)=pair.Value;
                p.Objective=FieldTarget.Column(j.Side,j.From,j.To);
                PawnPosition(p,at,out p.FromX,out p.FromY);
                p.Route=RemainingPath(p.Route,p.RouteLength*PawnProgress(p,at),p.FromX,p.FromY);
                if(p.Route?.Length>=4)p.RouteLength=PathDistance(p.Route);
                p.Started=Time+2;
                p.Arrives=p.Started+Math.Max(1,(long)Math.Ceiling(p.Arrives-at));
            }
            foreach(var pair in contacts.Columns)
            {
                var j=pair.Key;
                double at=pair.Value;
                FieldPosition(j,at,out float x,out float y);
                j.Track=RemainingPath(j.Track,j.Distance*MarchProgress(j,at),x,y);
                j.Distance=PathDistance(j.Track);
                j.LegStart=Time+2;
                j.Due=j.LegStart+Math.Max(1,(long)Math.Ceiling(j.Due-at));
            }
        }
    }
}
