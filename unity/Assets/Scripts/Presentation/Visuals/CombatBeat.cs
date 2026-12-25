using System;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // The simulation exchanges damage every two seconds. Sample against that
    // clock (including pause and speed changes), never against frame count.
    internal readonly struct CombatBeat
    {
        public readonly float Phase,Flight,Recoil,Reach,Step;
        public readonly bool Fired,Struck;
        public const float Release=.55f;
        public static bool Ranged(string role) => role is "bow" or "crossbow" or "lightHorse" or "breaker";
        public static bool Engine(string role) => role=="ram" || role=="breaker";
        public static bool Support(string role) => Ranged(role) || role=="medic";
        public static string Backup(string troop,bool mounted,bool vehicle) => troop switch
        {
            "bow"=>"DrawAndLoose", "crossbow"=>"KneelBolt", "pike"=>"LungeThrust",
            "lightHorse"=>"RideBackShot", "medic"=>"GourdTend",
            _=>vehicle?"Action":mounted?"RideAttack":"Attack"
        };

        // Target distances in units of the same scale used to draw the models.
        // Siege wheels, raised lances and a lowered ram all need more space.
        public static float Distance(string role) => role switch
        {
            "ram"=>4.65f, "breaker"=>9.4f, "cavalry"=>2.62f, "pike"=>1.72f,
            "bow" or "crossbow"=>5.35f, "lightHorse"=>6.5f, "medic"=>3.85f, _=>1.32f
        };
        public static bool Ready(RealmJob job,double clock,float remaining) =>
            job.ContactTime>0 || (job.Due-clock<=1.4 && remaining<=5);
        public CombatBeat(RealmJob job,string role,double clock,int lane,bool defending=false)
            : this(role,clock,lane,job.Due,job.ContactTime>0,job.LastExchange,
                defending?job.DefenseLost:job.AttackLost) {}

        public CombatBeat(FieldImpact hit,string role,double clock,int lane)
            : this(role,clock,lane,hit.Tick+(hit.Continues?2:0),hit.Continues,hit.Tick,hit.Losses) {}

        CombatBeat(string role,double clock,int lane,long due,bool repeat,long last,int casualties)
        {
            bool shot=Ranged(role);
            float flight=role=="breaker"?.56f:shot?.30f:0;
            float prepare=role switch
            {
                "guard"=>.47f,"pike"=>.61f,"cavalry"=>.55f,"ram"=>.76f,
                "breaker"=>.84f,"medic"=>.84f,_=>.72f
            };
            float recover=role switch { "ram" or "breaker"=>.65f,"medic"=>.72f,_=>.48f };
            // Stagger the wind-up but keep every actual impact on its exchange.
            prepare*=1f-(lane%4)*.055f;
            double next=clock-due;
            double sinceRelease=next+flight;
            if(repeat && sinceRelease< -prepare)sinceRelease+=2;
            Phase=sinceRelease<0 ? Release*Clamp(1+(float)sinceRelease/prepare) :
                Release+(1-Release)*Clamp((float)sinceRelease/recover);
            Flight=flight>0?Clamp(1+(float)next/flight):0;
            Fired=shot && next>=-flight && next<0;
            float age=(float)(clock-last);
            Struck=last>0 && age>=0 && age<.32f && lane<casualties;
            Recoil=Struck?(float)Math.Sin(Math.PI*age/.32):0;
            Reach=Distance(role);
            float urge=role switch { "ram"=>.20f, "cavalry"=>.40f, "pike"=>.19f, "guard"=>.12f, _=>0 };
            Step=urge*Smooth(Phase,.33f,.55f)*(1-Smooth(Phase,.58f,.85f))-.14f*Recoil;
        }
        static float Clamp(float t)=>Math.Clamp(t,0,1);
        static float Smooth(float t,float a,float b)
        {
            float f=Clamp((t-a)/(b-a));
            return f*f*(3-2*f);
        }
    }
}
