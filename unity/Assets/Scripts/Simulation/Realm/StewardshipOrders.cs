using System;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public string SetReserveProtection(bool enabled)
        {
            if(!Stewardship || Paused || WatchWorld || AllAI || !Local.Active)return "当前不可调整战备";
            ReportOrder("keep-reserve",0,enabled?1:0);
            Local.ProtectReserve=enabled;
            return "";
        }

        bool DistrictBusy(int side,int id) => Jobs.Exists(j=>j.To==id && j.Kind!="aid" &&
            (j.Kind!="move"||j.Side!=side));

        public static int GarrisonRecruitLimit(int borough) => borough>0?5+3*borough:0;

        // Local recruitment shares the existing provincial queue. The limit is
        // on starting a local order, never on a relief column arriving from home.
        string StartLevy(int side,Province c,int unit,int room,int foodFloor,int coinFloor)
        {
            if((uint)unit>=3 || c.Owner!=side || c.Capital || c.Borough<=0 ||
                (c.Site!=WorldSite.City&&c.Site!=WorldSite.Village))return "请在分城补充基础守军";
            if(c.Garrison>=GarrisonRecruitLimit(c.Borough))return "本地守备已足";
            if(room<UnitPopulation(unit))return "人口不足";
            var f=Powers[side];
            var price=new TrainingQuote(unit,SupplyEfficiency(side));
            if(f.Food<foodFloor+price.Food||f.Coins<coinFloor+price.Coins)return "粮食或铜钱不足";
            f.Food-=price.Food;f.Coins-=price.Coins;
            Jobs.Add(new RealmJob{Kind="levy",Side=side,From=c.Id,At=c.Id,Next=c.Id,To=c.Id,
                Number=1,Unit=unit,Due=Time+price.Duration});
            return "";
        }
        public string RecruitGarrison(int id,int unit)
        {
            if(!Stewardship||Paused||WatchWorld||AllAI||!Local.Active||(uint)id>=Cells.Count)
                return "当前不能补充守军";
            var c=Cells[id];
            if(c.Owner!=Player||!c.Registered||TreasuryRoutes()[id]<0)return "须是已安定通达的己方分城";
            if(DistrictBusy(Player,id))return "当地正忙或有敌军";
            string why=StartLevy(Player,c,unit,Capacity(Player)-Headcount(Player)-Reserved(Player),0,0);
            if(why=="")ReportOrder("levy",id,unit);
            return why;
        }

        public string ImproveDistrict(int id,string kind)
        {
            if(!Stewardship || Paused || WatchWorld || AllAI || !Local.Active || (uint)id>=Cells.Count ||
                (kind!="road" && kind!="relief"))return "当前无法开工";
            var c=Cells[id];
            if(c.Owner!=Player || c.Capital || TreasuryRoutes()[id]<0)
                return "须先打通通往己方外郡的粮道";
            if(DistrictBusy(Player,id))return "当地正忙或有敌军";
            string why=BuildFor(Player,id,kind);
            if(why=="")ReportOrder(kind,id);
            return why;
        }

        public (int Distance,int Food,int Coin,int WorkLeft) DistrictState(int id)
        {
            if(!Stewardship || (uint)id>=Cells.Count || Cells[id].Owner!=Player)return (-1,0,0,0);
            var c=Cells[id];
            int d=TreasuryRoutes()[id];
            var z=new TreasuryMinute();
            if(!c.Capital)LandAccount(z,c,d);
            int work=c.Capital || !Populated(c)?0:
                Math.Max(0,60*(EconomyTuning.SettlementWork-c.Recovery)-c.RecoverySeconds);
            return (d,z.LandFood,z.LandCoin,work);
        }

        public string CampaignReward(WorldSite site) => CaptureStock(site).Text();

        // Only the visible prospect of a site is shown. Actual registration,
        // combat, loyalty and storage are evaluated again on every world tick.
        public string SiteProspect(Province c)
        {
            if(!Stewardship)return Empire?EmpireIncome(c.Site):SiteIncome(c.Site);
            if(c.Capital)return "主城 · 控制周边粮道";
            if(IsCamp(c.Site))return "破寨后成为遗迹";
            if(!Populated(c))return "无常税 · 可作通道";
            var (food,coin)=EconomyTuning.Revenue(c);
            return $"基础税每分 粮 {food} 钱 {coin}";
        }

        // The same one-pass accounts power the map and the result screen.
        // Hidden seats must not contribute live financial data to UI rankings.
        public TreasuryMinute[] CampaignAccounts(bool localOnly=false)
        {
            if(!Stewardship)return null;
            return Accounts(TreasuryRoutes(),localOnly?Player:-1);
        }
    }
}
