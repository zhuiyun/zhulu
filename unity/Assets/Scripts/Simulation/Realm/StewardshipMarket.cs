using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public string SetBorderMarket(bool enabled)
        {
            if(!Stewardship||Paused||WatchWorld||AllAI||!Local.Active)return "当前不可调整互市";
            ReportOrder("exchange",0,enabled?1:0);
            Local.BorderMarket=enabled;
            return "";
        }
        internal static bool SellLot(RealmPower seller,TreasuryMinute offer,RealmPower buyer,TreasuryMinute bid,
            bool contract,out int payment)
        {
            payment=0;
            if(offer==null||bid==null||seller==buyer||buyer.BackPay>=100||seller.RationCarry>=100 ||
                offer.TradeHands<1 || bid.TradeHands<1 || !buyer.Active || !seller.Active)return false;
            int lot=EconomyTuning.LotFood;
            if(4L*buyer.Food>bid.FoodLimit ||
                seller.Food-lot<Math.Max(3*offer.FoodLimit/5,offer.OutFood*3))return false;
            int price=EconomyTuning.GrainBid(buyer.Food,bid.FoodLimit);
            int delivered=lot-(contract?EconomyTuning.ContractLoss:EconomyTuning.TransitLoss);
            if(buyer.Coins-price<Math.Max(EconomyTuning.PeaceTimeFloor,bid.OutCoin) ||
                (long)seller.Coins+price+offer.EscrowCoin>offer.CoinLimit ||
                (long)buyer.Food+delivered+bid.EscrowFood>bid.FoodLimit)return false;
            seller.Food-=lot;buyer.Food+=delivered;
            buyer.Coins-=price;seller.Coins+=price;
            seller.LotsSold++;buyer.LotsBought++;
            payment=price;
            return true;
        }
        // Match only neighbours with a continuous, owned corridor to both capitals.
        // Rotating priority is deterministic. A pair settles at most once per fair.
        void ClearBorderMarkets(TreasuryMinute[] books,int[] route)
        {
            int n=Powers.Count, offset=(int)(Time/300%n);
            var rooms=new int[n];
            var contact=new bool[n*n];
            for(int a=0;a<n;a++)
                if(books[a]!=null && (ComputerSeat(a)||Powers[a].BorderMarket))
                    rooms[a]=Math.Min(EconomyTuning.MaxLots,books[a].TradeHands);
            foreach(var c in Cells)
            {
                int a=c.Owner;
                if(a<0||rooms[a]==0||route[c.Id]<0 || !c.Capital && !c.Registered)continue;
                foreach(int id in c.Links)
                {
                    int b=Cells[id].Owner;
                    if(b<0||a==b||rooms[b]==0||route[id]<0||!Cells[id].Capital&&!Cells[id].Registered)continue;
                    contact[a*n+b]=true;
                }
            }
            foreach(var j in Jobs)if(j.Kind=="move")
            {
                int a=j.Side,b=Cells[j.To].Owner;
                if(b>=0&&b!=a){contact[a*n+b]=false;contact[b*n+a]=false;}
            }
            for(int i=0;i<n;i++)
            {
                int a=(offset+i)%n;
                if(rooms[a]==0 || 4L*Powers[a].Food>books[a].FoodLimit)continue;
                for(int k=1;k<n&&rooms[a]>0;k++)
                {
                    int b=(offset+k+i)%n;
                    if(rooms[b]==0||!contact[a*n+b])continue;
                    var pact=Relation(a,b);
                    if(pact?.War>Time)continue;
                    bool charter=pact?.Trade>Time;
                    if(!SellLot(Powers[b],books[b],Powers[a],books[a],charter,out int price))continue;
                    rooms[a]--;rooms[b]--;
                    if(!AllAI&&!WatchWorld&&(a==Player||b==Player))
                    {
                        int net=EconomyTuning.LotFood-(charter?EconomyTuning.ContractLoss:EconomyTuning.TransitLoss);
                        Note(a==Player?$"边市购粮 · 支付 {price} 钱，实收 {net} 粮":
                            $"边市售粮 · 运出 {EconomyTuning.LotFood} 粮，实收 {price} 钱");
                    }
                }
            }
        }
    }
}
