using System;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Use the dimensions of the scaled skinned models in map units. Keep actor
    // indices stable while forming a front line, support ranks and artillery.
    internal struct CombatSlot
    {
        internal string Role;
        internal float Across,Depth;
        internal bool Ready;
        internal const float FallSeconds=.64f,ReformSeconds=.62f;
        // Approach a fixed slot from a fixed point on the route. Easing a
        // moving endpoint instead would let it pass the slot and double back.
        internal static float Approach(float remaining,float span)
        {
            if(remaining<=0)return 1;
            if(remaining>=span)return 0;
            float t=1-remaining/span;
            return t+t*t*(1-t);
        }

        internal static float Reform(double age)
        {
            float t=Math.Clamp(((float)age-FallSeconds)/ReformSeconds,0,1);
            return t*t*(3-2*t);
        }
        internal static float EngineHeight(string role) => role switch
        {
            "breaker"=>2.4f,_=>2.1f
        };
        internal static float Width(string role) => role switch
        {
            "breaker"=>3.55f,"cavalry"=>1.95f,_=>1.65f
        };
        internal static float HalfLength(string role) => role switch
        {
            "breaker"=>2.45f,"cavalry"=>1.32f,_=>.8f
        };
        // Open the shield line at contact only. Keep march spacing and
        // path clearance independent from the presentation of a battle.
        internal static float FrontWidth(string role) => role switch
        {
            "guard"=>2.08f, "cavalry"=>2.50f, _=>Width(role)
        };
        static int Band(string role) => role=="breaker"?2:CombatBeat.Support(role)?1:0;

        internal static void Arrange(CombatSlot[] slots,int count)
        {
            float behind=0;
            for(int band=0;band<=2;band++)
            {
                int first=0;
                for(int row=0;first<count;row++)
                {
                    int end=first,columns=0;
                    float width=0;
                    for(;end<count;end++)
                    {
                        string role=slots[end].Role;
                        if(Band(role)!=band)continue;
                        float space=FrontWidth(role);
                        if(columns==3 || width+space>9.2f)break;
                        width+=space;
                        columns++;
                    }
                    float cursor=-width*.5f,next=behind;
                    for(int i=first;i<end;i++)
                    {
                        ref var spot=ref slots[i];
                        if(Band(spot.Role)!=band)continue;
                        float space=FrontWidth(spot.Role);
                        spot.Across=cursor+space*.5f;
                        cursor+=space;
                        float length=HalfLength(spot.Role);
                        spot.Depth=Math.Max(CombatBeat.Distance(spot.Role),behind+length);
                        spot.Ready=band>0 || row==0;
                        next=Math.Max(next,spot.Depth+length+.12f);
                    }
                    first=end;
                    behind=next;
                }
            }
        }

        internal static int Nearest(CombatSlot[] slots,int count,float offset)
        {
            int best=0;
            float score=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                float cost=Math.Abs(slots[i].Across-offset)+slots[i].Depth;
                if(cost<score){best=i;score=cost;}
            }
            return best;
        }
    }

    // The simulation exchanges damage every two seconds. Sample against that
    // clock (including pause and speed changes), never against frame count.
    internal readonly struct CombatBeat
    {
        public readonly float Phase,Flight,Reaction,Recoil,Reach,Advance,Step;
        public readonly bool Fired,Struck;
        public const float Release=.55f;
        public static bool Ranged(string role) => role is "bow" or "breaker";
        public static bool Engine(string role) => role=="breaker";
        public static bool Support(string role) => Ranged(role) || role=="medic";
        public static string Backup(string troop,bool mounted,bool vehicle) => troop switch
        {
            "bow"=>"DrawAndLoose", "pike"=>"LungeThrust", "medic"=>"GourdTend",
            _=>vehicle?"Action":mounted?"RideAttack":"Attack"
        };

        // Target distances in units of the same scale used to draw the models.
        // Siege wheels and raised lances need more space.
        public static float Distance(string role) => role switch
        {
            "breaker"=>9.4f, "cavalry"=>2.62f, "pike"=>1.72f,
            "bow"=>5.35f, "medic"=>3.85f, _=>1.32f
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
                "guard"=>.47f,"pike"=>.61f,"cavalry"=>.55f,
                "breaker"=>.84f,"medic"=>.84f,_=>.72f
            };
            float recover=role switch { "breaker"=>.65f,"medic"=>.72f,_=>.48f };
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
            Reaction=Struck?Clamp(age/.32f):0;
            Recoil=Struck?(float)Math.Sin(Math.PI*Reaction):0;
            Reach=Distance(role);
            float urge=role switch { "cavalry"=>.40f, "pike"=>.19f, "guard"=>.12f, _=>0 };
            Advance=urge*Smooth(Phase,.33f,.55f)*(1-Smooth(Phase,.58f,.85f));
            Step=Advance-.14f*Recoil;
        }
        // Continue the last visible model only for a rank removed by this
        // exchange. Old reports, new arrivals and residents never play a fall.
        internal static bool Fall(double now,double seen,long tick,int rank,int left,int casualties,
            out float phase)
        {
            double age=now-tick;
            phase=Clamp((float)(age/.64));
            return tick>0 && seen>=tick-.45 && seen<=tick && age>=0 && age<.64 &&
                casualties>0 && rank>=left && rank<left+casualties;
        }

        static float Clamp(float t)=>Math.Clamp(t,0,1);
        static float Smooth(float t,float a,float b)
        {
            float f=Clamp((t-a)/(b-a));
            return f*f*(3-2*f);
        }
    }
}
