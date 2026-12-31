using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Derived afresh on each decision boundary, never serialized. Seats act in ID
        // order so a split Advance, a reload and a LAN host see the same orders.
        bool ComputerSeat(int a) => !IsPeer(a) && (AllAI || a!=Player);
        bool CampaignDecisions()
        {
            bool acted=false;
            int slice=(int)(Time/5);
            // One immutable advisory snapshot for this slice, never an independent balance.
            var routes=Stewardship?TreasuryRoutes():null;
            var accounts=routes!=null?Accounts(routes):null;
            for(int a=0;a<Powers.Count;a++)
            {
                var f=Powers[a];
                if(!ComputerSeat(a)||!f.Active||!f.Founded)continue;
                if(Time!=60 && (slice+a)%6!=0)continue;
                // The first command cycle is shared. Do not repeat it five seconds later.
                if(Time>60 && Time<90)continue;
                Normalize(f);
                var land=new List<Province>();
                foreach(var c in Cells)if(c.Owner==a)land.Add(c);
                if(land.Count==0)continue;
                bool danger=Jobs.Exists(j=>j.Kind=="move"&&j.Side!=a&&j.To==f.Capital);
                var book=accounts?[a];
                if(Stewardship && book!=null && (slice+a)%12==0 && !danger &&
                    EasePressure(a,f,land,book))continue;
                DevelopCapital(a,f,land.Count,danger,book);
                if(Time>=120 && (slice+a)%12==0)
                {
                    DevelopProvinces(a,f,land,book);
                    CommandFront(a,f,land,book,routes);
                }
                acted=true;
            }
            return acted;
        }

        void DevelopCapital(int a,RealmPower f,int districts,bool danger,TreasuryMinute book)
        {
            var b=f.Infrastructure;
            Array.Clear(b,0,b.Length);
            foreach(var site in f.Town)
                if(site.Ready && site.Health>0)b[Array.IndexOf(Sites,site.Kind)]++;
            int population=Headcount(a)+Reserved(a);
            int free=Capacity(a)-population;
            int farms=Math.Min(16,2+population/18+districts/5);
            int markets=Math.Min(20,3+f.Tier+districts/4);
            int laborTarget=0;
            if(book!=null)
            {
                laborTarget=Math.Min(2*Math.Min(book.FarmLimit,book.TradeLimit),7+f.Tier+districts/4+Math.Max(0,f.Tier-3));
                farms=Math.Max(1,(laborTarget+3)/4);
                markets=Math.Max(1,(laborTarget+2)/4);
            }
            int camps=Math.Min(5,1+districts/4+(danger||f.Personality==5?1:0));
            bool military=danger||f.Personality==0||f.Personality==5;
            int k=military&&b[4]==0 ? 4 :
                b[3]==0 && f.Personality==4 ? 3 :
                b[2]==0 ? 2 : b[3]==0 ? 3 : b[4]==0 ? 4 :
                free<=4 && b[1]<6+districts ? 1 :
                b[3]<2 ? 3 : f.Tier<2 ? 0 :
                danger && b[9]<2 ? 9 : b[5]==0 ? 5 :
                b[9]==0 ? 9 : b[8]==0 && (Time/30+a)%3==0 ? 8 :
                b[2]<farms && (f.Food<500 || b[2]<2) ? 2 :
                b[3]<markets ? 3 : b[4]<camps ? 4 :
                b[6]==0 ? 6 : b[10]==0 ? 10 : b[11]==0 ? 11 :
                b[2]<farms ? 2 : b[9]<Math.Min(5,1+f.Tier/2) ? 9 :
                b[7]<Math.Min(30,4+2*f.Tier+districts) ? 7 : 0;
            // A blocked site must not indefinitely stall the economy or upgrades.
            if(f.Tier>=2 && f.Tier<MaxTownTier && b[3]>=3 && f.Coins>=UpgradePrice(f.Tier)+150 &&
                !danger && (Time/30+a)%3==0)k=0;
            if(book!=null && !danger && b[4]>0 && f.Tier>=2)
            {
                if(b[3]<markets)k=3;
                else if(b[2]<farms)k=2;
            }
            bool saving=book!=null && !danger && f.Tier<MaxTownTier &&
                (f.Tier<2+districts/2 || book.Excess>0 || book.Available>=book.FarmLimit+book.TradeLimit);
            int minReserve=book==null||danger?0:Math.Max(book.ReserveCoin,Math.Min(450,80+Math.Max(0,-book.BalanceCoin/100)*3));
            if(saving && b[4]>0 && b[3]>=2 && f.Coins>=UpgradePrice(f.Tier)+minReserve+40)k=0;
            if(k==0)
            {
                if(f.Tier<MaxTownTier && f.Coins>=UpgradePrice(f.Tier)+minReserve)UpgradeTown(a);
            }
            else if(f.Coins>=Prices[k]+minReserve && !PlanSite(a,k))
            {
                if(b[3]<markets && k!=3 && !danger && (book==null||f.Coins>=Prices[3]+minReserve))PlanSite(a,3);
                else if(f.Tier<MaxTownTier && f.Coins>=UpgradePrice(f.Tier)+Math.Max(100,minReserve))UpgradeTown(a);
            }
            bool resources=GatherLeftAt(f.Capital,0)+GatherLeftAt(f.Capital,1)+GatherLeftAt(f.Capital,2)>0;
            if(resources && f.Gathering!=null)
                for(int i=0;i<Math.Min(f.Workers,f.Gathering.Length);i++)
                    if(f.Gathering[i]?.Resource<0)
                        for(int n=0;n<3;n++)if(AssignWorkerFor(a,i,(i+n)%3)=="")break;
            bool addFamily=book==null?resources && f.Workers<Math.Min(12,5+districts/2+f.Tier):
                f.Workers<laborTarget && f.Food>=110;
            if(addFamily && !danger && free>3 &&
                !Orders.Exists(o=>o.Side==a&&o.Unit==FarmerUnit)&&Enlist(a,-1,FarmerUnit,1)=="")free--;
            if(b[4]==0||free<=0)return;
            int turn=(int)(Time/30)+a;
            int unit=danger?1:b[5]>0&&f.Tier>=3&&turn%9==0?4:
                b[6]>0&&turn%11==0?5:
                f.Tier>=2&&military&&turn%3==0?3:turn%4;
            if(!danger && f.Tier>=2 && turn%5==0){
                int specialist=7+(turn/5)%3;
                if(b[Facility[specialist]]>0 && f.Tier>=Unlock[specialist])unit=specialist;
            }
            if(f.Tier<Unlock[unit])unit=0;
            // Leave funds for the next market or upgrade unless the capital is threatened.
            int buffer=danger?0:b[3]<2?Prices[3]:Math.Min(180,40+10*f.Tier);
            if(book!=null && !danger)
            {
                if(f.RationCarry>=100 || f.BackPay>=100)return;
                buffer=Math.Max(buffer,minReserve+40);
                if(book.Units>=24 && f.Tier>=3 && f.Tier<MaxTownTier && f.Coins<UpgradePrice(f.Tier)+buffer && turn%(saving?3:5)==0)return;
            }
            var price=new TrainingQuote(unit,SupplyEfficiency(a));
            if(f.Coins-price.Coins<buffer && !danger)return;
            int count=Math.Min(free,Math.Min(3,b[4]+(danger?1:0)));
            if(book!=null)
            {
                count=Math.Min(count,free/UnitPopulation(unit));
                if(!danger)
                {
                    int reserve=Math.Max(book.ReserveFood,EconomyTuning.PeaceTimeFloor+Math.Max(0,-book.BalanceFood/100)*5);
                    count=Math.Min(count,Math.Max(0,f.Food-reserve)/price.Food);
                    if(book.Units>=24 && f.Coins<UpgradePrice(f.Tier)+buffer && f.Tier<MaxTownTier)
                        count=Math.Min(count,Math.Max(1,book.BalanceCoin/(saving?5000:3400)));
                }
            }
            if(price.Coins>0)count=Math.Min(count,Math.Max(0,f.Coins-buffer)/price.Coins);
            count=Math.Min(count,f.Food/price.Food);
            if(count>0)EnlistAt(a,-Facility[unit]-1,unit,count,price);
        }

        // Outposts have their own jobs and garrison. Keep their resources in the
        // same treasury as the capital and reserve population until delivery.
        void DevelopProvinces(int a,RealmPower f,List<Province> land,TreasuryMinute book)
        {
            if(f.Tier<2||book!=null && (f.RationCarry>=100 || f.BackPay>=100))return;
            int foodFloor=book==null?80:Math.Max(book.ReserveFood,100+Math.Max(0,-book.BalanceFood/100)*4);
            int coinFloor=book==null?100:Math.Max(book.ReserveCoin,120+Math.Max(0,-book.BalanceCoin/100)*3);
            int room=Capacity(a)-Headcount(a)-Reserved(a);
            int offset=(int)((Time/60+a)%land.Count);
            bool opened=false;
            for(int i=0;i<land.Count;i++)
            {
                var c=land[(offset+i)%land.Count];
                if(book!=null&&!c.Registered)continue;
                if(c.Capital || c.Site!=WorldSite.City && c.Site!=WorldSite.Village)continue;
                if(Stewardship?DistrictBusy(a,c.Id):Jobs.Exists(j=>j.To==c.Id&&(j.Kind=="borough"||j.Kind=="levy"||j.Kind=="move"&&j.Side!=a)))continue;
                int cost=120*(1+c.Borough);
                if(!opened && c.Borough<3 && (c.Borough==0 || c.Garrison>=4 && f.Tier>c.Borough+1)
                    && f.Coins>=cost+coinFloor && f.Food>=Math.Max(150,foodFloor+50))
                {
                    if(book!=null)
                    {
                        opened=CommissionFor(a,c)=="";
                        continue;
                    }
                    f.Coins-=cost;f.Food-=50;
                    Jobs.Add(new RealmJob{Kind="borough",Side=a,At=c.Id,From=c.Id,To=c.Id,Next=c.Id,Due=Time+60});
                    opened=true;
                }
                else if(c.Borough>0 && room>0 && c.Garrison<GarrisonRecruitLimit(c.Borough))
                {
                    int u=(int)((Time/60+c.Id)%3);
                    if(StartLevy(a,c,u,room,foodFloor,coinFloor)=="")room-=UnitPopulation(u);
                }
            }
        }
    }
}
