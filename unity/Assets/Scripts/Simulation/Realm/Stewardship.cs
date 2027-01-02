using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // Public estimates are snapshots. In/Out use whole amounts for display, costs
    // ending in Cents, MilitaryFood and MilitaryCoin use 1/100. No event is advanced.
    public sealed class TreasuryMinute
    {
        public int FarmHands, TradeHands, Available, FarmLimit, TradeLimit, Farms, Markets;
        public int Units, Field, MilitaryFood, MilitaryCoin, Multiplier=1000;
        public int LandFood, LandCoin, Transport, CivilService, Load, Budget, Excess, Overhead;
        public int Isolated, Unsettled, Hubs, FoodLimit, CoinLimit, InFood, InCoin;
        public int Districts, Settled, Stable, Prosperity;
        public int ProductionScore, StabilityScore, RoutesScore, BudgetScore;
        public int EscrowFood, EscrowCoin;
        public int Stored60, Waiting60, Reshipping;
        public int CutSite=-1;
        public int JobsPerSite => EconomyTuning.JobsPerSite;
        public int FoodPerHand => EconomyTuning.FoodJob;
        public int CoinPerHand => EconomyTuning.CoinJob;
        public int OpenFarmJobs => Math.Min(FarmLimit,Farms*JobsPerSite);
        public int OpenTradeJobs => Math.Min(TradeLimit,Markets*JobsPerSite);
        public int OutFoodCents => 100*Transport+MilitaryFood;
        public int OutCoinCents => 100*(CivilService+Overhead)+MilitaryCoin;
        public int OutFood => (OutFoodCents+99)/100;
        public int OutCoin => (OutCoinCents+99)/100;
        public int BalanceFood => 100*InFood-OutFoodCents;
        public int BalanceCoin => 100*InCoin-OutCoinCents;
        public int ReliefCount => EconomyTuning.ReliefCount(Units);
        public int ReserveFood => EconomyTuning.Reserve(ReliefCount,RealmState.Grain[EconomyTuning.ReliefUnit],
            InFood-LandFood,OutFoodCents);
        public int ReserveCoin => EconomyTuning.Reserve(ReliefCount,RealmState.Cash[EconomyTuning.ReliefUnit],
            InCoin-LandCoin,OutCoinCents);
        internal int Raw, Travel, Extras;
        internal void Count(int n,int food,int special,bool field)
        {
            Units+=n; Raw+=food;Extras+=special;
            if(field){Field+=n; Travel+=food;}
        }
        internal int DailyFood(RealmPower f)
        {
            // Frozen recurring flows only, ignore non-recurring collections and loot.
            int potential=24*InFood+(Stored60-Waiting60+f.FoodSeconds)/60-(int)((24L*OutFoodCents+f.RationCarry)/100);
            return Math.Min(Math.Max(0,FoodLimit-EscrowFood-f.Food),potential);
        }
    }

    public sealed partial class RealmState
    {
        // Default false preserves old campaigns and control runs. For a new campaign
        // session call StartStewardship once immediately after StartLivingWorld.
        public bool Stewardship;
        public void StartStewardship()
        {
            if(!LivingWorld || !Empire || !Sandbox || Time!=0 || WatchWorld&&!AllAI || Forward!=null)
                throw new InvalidOperationException("只可在新战局开局前由本机或房主启用");
            Stewardship=true;
        }
        bool ValidStewardship()
        {
            if(!LivingWorld||!Empire||!Sandbox || FoodShare!=DefaultFoodShare ||
                LinkedWorld && PeerShare!=DefaultFoodShare)return false;
            foreach(var b in Buildings)if((uint)b.DistrictPlusOne>Cells.Count)return false;
            foreach(var f in Powers)if(f.Town!=null)
                foreach(var b in f.Town)if((uint)b.DistrictPlusOne>Cells.Count)return false;
            foreach(var c in Cells)if(c.HeldGrain60<0 || c.HeldGrain60>c.Borough*EconomyTuning.DepotFoodPerLevel*60 ||
                c.HeldGrain60>0 && (c.Owner<0 || c.Capital || !Mature(c) || !Populated(c)) ||
                (uint)c.Recovery>EconomyTuning.SettlementWork ||
                (uint)c.RecoverySeconds>=60 || Mature(c)&&c.RecoverySeconds!=0 ||
                c.Registered&&(c.Owner<0||c.Capital||c.Recovery!=EconomyTuning.SettlementWork))return false;
            foreach(var p in Powers)
            {
                if((uint)p.FoodSeconds>=60 || (uint)p.CoinSeconds>=60 ||
                    (uint)p.RationSeconds>=60 || (uint)p.WageSeconds>=60 || p.ShortageNoteAt<0)return false;
                if(p.LotsBought<0||p.LotsSold<0||p.BackPay<0||p.LastWages<0||p.LastRations<0||p.RationCarry<0)return false;
                if(p.Gathering!=null)foreach(var w in p.Gathering)
                    if(w!=null && (w.LastHarvest<0||w.LastHarvest>Time))return false;
            }
            return true;
        }
        static void ResetRegistry(Province c,int loyalty)
        {
            c.Registered=false;c.Recovery=c.RecoverySeconds=c.HeldGrain60=0;c.Loyalty=loyalty;
        }
        static bool Populated(Province c)=>c.Site!=WorldSite.Ruins&&c.Site!=WorldSite.Clearing;
        static bool Mature(Province c)=>c.Recovery==EconomyTuning.SettlementWork;
        static bool ReadyHub(Province c)=>c.Borough>0 && Mature(c) && c.Loyalty>=EconomyTuning.MinimumLoyalty;
        static int FoodPenalty(RealmPower f)
        {
            if(f.RationCarry<100)return 0;
            return (int)Math.Min(750,100+650L*f.RationCarry/Math.Max(100L,(long)EconomyTuning.DebtMinutes*f.LastRations));
        }
        static int FiscalPenalty(RealmPower f)
        {
            long wage=f.BackPay<100?0:Math.Min(250,250L*f.BackPay/Math.Max(100L,(long)EconomyTuning.DebtMinutes*f.LastWages));
            return Math.Max(FoodPenalty(f),(int)wage);
        }

        // A disconnected borough must not create its own link back to the capital.
        // First determine sovereignty corridors, then the nearest supplied hub.
        int[] TreasuryRoutes(int closed=-1)
        {
            var d=new int[Cells.Count];Array.Fill(d,-1);
            var q=new Queue<int>();
            bool[] fighting=new bool[Cells.Count];
            foreach(var j in Jobs)if(j.Kind=="move"&&j.ContactTime>0&&Cells[j.To].Owner!=j.Side)
                fighting[j.To]=true;
            void Flood()
            {
                while(q.Count>0)
                {
                    var c=Cells[q.Dequeue()];
                    foreach(int id in c.Links)
                        if(d[id]<0 && id!=closed && !fighting[id] && Cells[id].Owner==c.Owner &&
                            (Cells[id].Garrison>0||Mature(Cells[id])))
                        {d[id]=d[c.Id]+1;q.Enqueue(id);}
                }
            }
            foreach(var c in Cells)if(c.Owner>=0 && c.Capital && Powers[c.Owner].Active)
                {d[c.Id]=0;q.Enqueue(c.Id);}
            Flood();
            foreach(var c in Cells)
            {
                if(d[c.Id]>=0 && (c.Capital||ReadyHub(c))) {d[c.Id]=0;q.Enqueue(c.Id);}
                else d[c.Id]=-1;
            }
            Flood();
            // The besieged junction itself cannot collect. A quiet, isolated
            // borough behind it can retain part of its own harvest locally.
            for(int i=0;i<d.Length;i++)if(fighting[i] && d[i]<0)d[i]=-2;
            return d;
        }
        internal static int Freight(Province c,int distance)=>distance<0?EconomyTuning.MaxFreight:
            Math.Min(EconomyTuning.MaxFreight,Math.Max(0,distance-2-(c.Road?1:0)));

        static void LandAccount(TreasuryMinute z,Province c,int distance)
        {
            bool inhabited=Populated(c), linked=distance>=0;
            bool early=inhabited && !Mature(c);
            int freight=Freight(c,distance);
            z.Districts++;
            if(!linked)
            {
                z.Isolated++;
                // Prefer the contested junction to a quiet site further down the line.
                if(z.CutSite<0 || distance==-2)z.CutSite=c.Id;
            }
            if(early)z.Unsettled++;
            z.Load+=1+(early?EconomyTuning.ExtraLoad:0)+freight;
            z.Transport+=1+freight+(early?EconomyTuning.SettleFood:0);
            z.CivilService+=1+c.Borough*EconomyTuning.HubCost+(early?EconomyTuning.SettleCoin:0);
            z.Stored60+=c.HeldGrain60;
            if(!inhabited || !linked || c.Loyalty<EconomyTuning.MinimumLoyalty)
            {
                z.Waiting60+=c.HeldGrain60;
                return;
            }
            if(!early)
            {
                z.Settled++;
                if(c.Loyalty>=EconomyTuning.StableLoyalty)z.Stable++;
                z.Hubs+=c.Borough;
                if(c.Site==WorldSite.Farm||c.Site==WorldSite.Village||c.Site==WorldSite.City)z.FarmLimit++;
                if(c.Site==WorldSite.Market||c.Site==WorldSite.City||c.Site==WorldSite.Ferry)z.TradeLimit++;
            }
            if(2*c.Recovery<EconomyTuning.SettlementWork)return;
            var (food,coin)=CurrentYield(c);
            z.LandFood+=food;z.LandCoin+=coin;
        }

        static (int Food,int Coin) CurrentYield(Province c)
        {
            var (food,coin)=EconomyTuning.Revenue(c);
            if(c.Level>1){food+=2;coin+=coin/2;}
            food+=c.Borough*EconomyTuning.HubFood;
            coin+=c.Borough*EconomyTuning.HubCoin;
            if(!Mature(c)||c.Loyalty<EconomyTuning.StableLoyalty){food/=2;coin/=2;}
            return (c.Crisis==1?food/2:food,c.Crisis==2?coin/2:coin);
        }

        // Rates are per minute. Each second credits exactly that many sixtieths
        // to one place. A disconnected site has already contributed zero tax.
        void MoveGrain(TreasuryMinute[] books,int[] route)
        {
            foreach(var c in Cells)
            {
                if(c.Owner<0 || c.Capital || c.Borough==0 || !Mature(c) || !Populated(c) ||
                    c.Loyalty<EconomyTuning.MinimumLoyalty || books[c.Owner]==null)continue;
                var z=books[c.Owner];
                if(route[c.Id]==-1 && c.Garrison>0)
                {
                    int limit=60*EconomyTuning.DepotFoodPerLevel*c.Borough;
                    c.HeldGrain60=Math.Min(limit,c.HeldGrain60+CurrentYield(c).Food/2);
                }
                else if(route[c.Id]>=0 && c.HeldGrain60>0)
                {
                    var f=Powers[c.Owner];
                    // Same-second ordinary receipts and previous depots get
                    // first use of storage. Overflow waits in the borough.
                    long spare=60L*(z.FoodLimit-z.EscrowFood-f.Food)-f.FoodSeconds-z.InFood-z.Reshipping;
                    if(spare<=0)continue;
                    int release=(int)Math.Min(spare,Math.Min(c.HeldGrain60,CurrentYield(c).Food));
                    c.HeldGrain60-=release;
                    z.Reshipping+=release;
                }
            }
        }

        int CivicWorkers(RealmPower f,List<WorldPawn> actors)
        {
            int idle=0;
            bool Works(int w)
            {
                if(f.Gathering==null||w>=f.Gathering.Length)return false;
                var t=f.Gathering[w];
                // Busy seconds have already been excluded. Returning workers
                // take an open civilian job immediately, without a second cooldown.
                return t!=null&&(t.Resource>=0||t.Sheltered);
            }
            if(actors!=null)
            {
                foreach(var p in actors)if(p.Kind==WorldPawnKind.Farmer&&p.Order==WorldPawnOrder.Idle&&
                    (uint)p.Worker<f.Workers&&!Works(p.Worker))idle++;
            }
            else for(int i=0;i<f.Workers;i++)if(!Works(i))idle++;
            return Math.Min(idle,f.Workers);
        }

        void FinishAccount(int a,TreasuryMinute z,int[] d)
        {
            var f=Powers[a];
            var people=DirectControl&&a==Player&&!AllAI?Pawns:IsPeer(a)?PeerPawns:null;
            if(people!=null)foreach(var p in people)
            {
                // Pawns with zero soldiers are display handles for units already in the garrison.
                if(p.Soldiers<=0)continue;
                PawnPosition(p,Time,out float x,out float y);
                bool based=(uint)p.Site<Cells.Count && Cells[p.Site].Owner==a;
                var anchor=Cells[based?p.Site:f.Capital];
                float dx=x-(anchor.Capital?f.HomeX:anchor.X),dy=y-(anchor.Capital?f.HomeY:anchor.Y);
                bool away=!based||p.Order!=WorldPawnOrder.Idle||dx*dx+dy*dy>(anchor.Capital?1024:144);
                z.Count(p.Soldiers,EconomyTuning.UnitFoodBase(p.Troop)*p.Soldiers,
                    EconomyTuning.UnitCoinCarry(p.Troop)*p.Soldiers,away);
            }
            var town=a==Player&&!AllAI?Buildings:f.Town;
            if(town!=null)foreach(var b in town)
            {
                if(IsClearing(b.Kind)||b.Health<=0)continue;
                if(!b.Ready)
                {
                    if(Array.IndexOf(Sites,b.Kind)>=0)z.EscrowCoin+=Price(b.Kind);
                    continue;
                }
                int site=b.DistrictPlusOne-1;
                if(site>=0 && (site>=Cells.Count || Cells[site].Owner!=a || d[site]<0 ||
                    !Mature(Cells[site]) || Cells[site].Loyalty<EconomyTuning.MinimumLoyalty))continue;
                if(b.Kind=="farm")z.Farms++;
                if(b.Kind=="market")z.Markets++;
            }
            z.FarmLimit+=EconomyTuning.BaseJobs+f.Tier;
            z.TradeLimit+=EconomyTuning.BaseJobs+f.Tier;
            z.Available=CivicWorkers(f,people);
            int farm=(z.Available*DefaultFoodShare+50)/100;
            z.FarmHands=Math.Min(farm,z.OpenFarmJobs);
            z.TradeHands=Math.Min(z.Available-farm,z.OpenTradeJobs);
            z.InFood=EconomyTuning.CoreFood+z.FarmHands*EconomyTuning.FoodJob+z.LandFood;
            z.InCoin=EconomyTuning.CoreCoin+z.TradeHands*EconomyTuning.CoinJob+z.LandCoin;
            z.Budget=EconomyTuning.BaseAdmin+f.Tier+EconomyTuning.Delegated(f.Tier,z.Hubs);
            z.Excess=Math.Max(0,z.Load-z.Budget);
            z.Overhead=EconomyTuning.Surcharge(z.Load,z.Budget);
            z.MilitaryFood=EconomyTuning.FoodBill(z.Units,z.Raw,z.Travel);
            z.MilitaryCoin=EconomyTuning.WageBill(z.Units,z.Extras);
            z.Prosperity=EconomyTuning.Assess(f,z);
            if(z.Units>0)z.Multiplier=(int)(EconomyTuning.MarginalTotal(z.Units)/z.Units);
            z.FoodLimit=EconomyTuning.BaseFoodStore+f.Tier*EconomyTuning.FoodStoreTier+z.Hubs*EconomyTuning.FoodStoreHub;
            z.CoinLimit=EconomyTuning.BaseCoinStore+f.Tier*EconomyTuning.CoinStoreTier+z.Hubs*EconomyTuning.CoinStoreHub;
        }
        TreasuryMinute[] Accounts(int[] d,int only=-1)
        {
            var rows=new TreasuryMinute[Powers.Count];
            for(int a=0;a<rows.Length;a++)if((only<0||only==a)&&Powers[a].Founded&&Powers[a].Active)
                rows[a]=new TreasuryMinute();
            foreach(var c in Cells)
            {
                if(c.Owner<0)continue;
                var z=rows[c.Owner];if(z==null)continue;
                var roster=c.RosterOwner==c.Owner?c.Roster:null;
                z.Count(c.Garrison,EconomyTuning.RosterFoodBase(roster,c.Garrison),
                    EconomyTuning.RosterCoinCarry(roster,c.Garrison),false);
                if(!c.Capital)LandAccount(z,c,d[c.Id]);
            }
            foreach(var j in Jobs)
            {
                var z=rows[j.Side];if(z==null)continue;
                if(j.Kind=="deploy")z.Count(j.Number,j.Number*EconomyTuning.UnitFoodBase(j.Unit),
                    j.Number*EconomyTuning.UnitCoinCarry(j.Unit),false);
                else if(j.Kind=="move" || j.Kind=="aid")
                    z.Count(j.Number,EconomyTuning.RosterFoodBase(j.Units,j.Number),
                        EconomyTuning.RosterCoinCarry(j.Units,j.Number),true);
            }
            foreach(var o in Orders)
            {
                var z=rows[o.Side];if(z==null)continue;
                z.EscrowFood+=o.Count*o.FoodPerUnit;z.EscrowCoin+=o.Count*o.CoinsPerUnit;
            }
            for(int a=0;a<rows.Length;a++)if(rows[a]!=null)FinishAccount(a,rows[a],d);
            return rows;
        }
        public TreasuryMinute Treasury(int side)
        {
            if(!Stewardship||(uint)side>=Powers.Count)throw new InvalidOperationException("未启用新经济或势力无效");
            return Accounts(TreasuryRoutes(),side)[side]??new TreasuryMinute();
        }

        // Collect only what can be used or stored. Existing stock and one-time receipts
        // above the collection target are never confiscated. Cancellable orders count
        // as storage, not as spendable stock. Missed issues cause hardship, not interest.
        internal static int PayAccount(ref int stock,int incoming,int due,int arrears,int room,int minuteCost=-1)
        {
            long outstanding=(long)due+arrears;
            int whole=(int)(outstanding/100);
            int paid=Math.Min(whole,(int)Math.Min(int.MaxValue,(long)stock+incoming));
            int net=incoming-paid;
            stock+=Math.Min(net,(int)Math.Clamp((long)room-stock,0L,int.MaxValue));
            return (int)Math.Min(outstanding-100L*paid,Math.Max(Math.Max(100L,arrears),(long)(minuteCost<0?due:minuteCost)*EconomyTuning.DebtMinutes));
        }
        static int RateStep(int rate,ref int carried)
        {
            long ticks=(long)carried+rate;
            carried=(int)(ticks%60);
            return (int)(ticks/60);
        }

        // Freeze today's ordinary flows for the first two minutes of a new
        // occupation. Annualized or averaged net income can miss a payment
        // between receipts. Reuse both rounding stages on private copies.
        // 0 means unpaid now, -1 means no missed issue inside the window.
        public static (int Food,int Coin) FirstMissedIssue(RealmPower f,TreasuryMinute z)
        {
            const int horizon=120;
            static int First(int stock,int income,int cost,int inCarry,int outCarry,int due,int room)
            {
                if(due>=100)return 0;
                if((long)stock*100>=due+((long)cost*horizon+outCarry)/60)return -1;
                for(int t=1;t<=horizon;t++)
                {
                    int credit=RateStep(income,ref inCarry);
                    int debit=RateStep(cost,ref outCarry);
                    due=PayAccount(ref stock,credit,debit,due,room,cost);
                    if(due>=100)return t;
                }
                return -1;
            }
            return (First(f.Food,z.InFood,z.OutFoodCents,f.FoodSeconds,f.RationSeconds,
                          f.RationCarry,z.FoodLimit-z.EscrowFood),
                    First(f.Coins,z.InCoin,z.OutCoinCents,f.CoinSeconds,f.WageSeconds,
                          f.BackPay,z.CoinLimit-z.EscrowCoin));
        }

        // Snapshot [t,t+1) once. All sides receive and pay from the same pre-event
        // snapshot. The four mod-60 fields survive pause, saves and seat swaps.
        void SettleSecond()
        {
            foreach(var c in Cells)if(c.Owner>=0 && c.Crisis!=0 && c.CrisisUntil<=Time)
                {c.Crisis=0;c.CrisisUntil=0;}
            int[] d=TreasuryRoutes();
            var books=Accounts(d);
            MoveGrain(books,d);
            for(int a=0;a<books.Length;a++)
            {
                var z=books[a];if(z==null)continue;
                var f=Powers[a];
                int food=RateStep(z.InFood+z.Reshipping,ref f.FoodSeconds);
                int money=RateStep(z.InCoin,ref f.CoinSeconds);
                if((CalendarSeconds+60)%86400==0)money+=40*f.Tier;
                bool warning=f.BackPay>=100||f.RationCarry>=100;
                f.LastRations=z.OutFoodCents;f.LastWages=z.OutCoinCents;
                int rations=RateStep(f.LastRations,ref f.RationSeconds);
                int wages=RateStep(f.LastWages,ref f.WageSeconds);
                f.RationCarry=PayAccount(ref f.Food,food,rations,f.RationCarry,z.FoodLimit-z.EscrowFood,f.LastRations);
                f.BackPay=PayAccount(ref f.Coins,money,wages,f.BackPay,z.CoinLimit-z.EscrowCoin,f.LastWages);
                if(a==Player && !AllAI && !WatchWorld && !warning && Time>=f.ShortageNoteAt &&
                    (f.BackPay>=100 || f.RationCarry>=100))
                {
                    Note(f.RationCarry>=100?"军粮未足，调回远征军或恢复粮道":"发饷不足，暂停增兵，恢复商税或减轻转运");
                    f.ShortageNoteAt=Time+30;
                }
            }
            foreach(var c in Cells)
            {
                if(c.Owner<0||c.Capital||books[c.Owner]==null)continue;
                var f=Powers[c.Owner];
                bool linked=d[c.Id]>=0;
                if(linked && !Mature(c) && Populated(c) && c.Garrison>0 && f.RationCarry<100 && f.BackPay<100)
                {
                    c.RecoverySeconds+=Math.Min(2,c.Garrison);
                    if(c.RecoverySeconds>=60)
                    {
                        c.Recovery++;c.RecoverySeconds=Mature(c)?0:c.RecoverySeconds-60;
                    }
                }
                c.Registered=linked && Mature(c) && c.Loyalty>=EconomyTuning.MinimumLoyalty && Populated(c);
            }
        }
        void ReviewDistricts()
        {
            int[] d=TreasuryRoutes();
            var books=Accounts(d);
            ClearBorderMarkets(books,d);
            bool[] reserved=ReservedLand();
            foreach(var c in Cells)
            {
                if(c.Owner<0||c.Capital||books[c.Owner]==null)continue;
                var z=books[c.Owner];var f=Powers[c.Owner];
                int distance=d[c.Id];
                bool linked=distance>=0;
                if(linked && c.Site==WorldSite.Mine && c.Harvest<MineLimit &&
                    c.Recovery>=EconomyTuning.SettlementWork/2 && c.Loyalty>=EconomyTuning.MinimumLoyalty)c.Harvest++;
                int penalty=FoodPenalty(f);
                int grade=penalty==0?0:penalty<450?1:penalty<750?2:3;
                int odds=EconomyTuning.DesertionOdds[grade];
                if(odds>0 && c.Garrison>1 && (odds==1 || Roll(c.Id,(int)(Time/300)+931,odds)==0))
                {
                    FitRoster(c); c.Garrison--; c.Roster.RemoveAt(c.Garrison);
                }
                int freight=Freight(c,distance);
                int delta=linked ? (c.Garrison>=2?3:c.Garrison==1?2:-1)-freight : -6;
                if(z.Excess>0 && (!Mature(c)||freight>0))delta-=Math.Min(4,z.Excess);
                delta-=EconomyTuning.LoyaltyDrag[grade]+(c.Crisis>0?4:0)+(f.BackPay>=100?3:0);
                int before=c.Loyalty;
                c.Loyalty=Math.Clamp(c.Loyalty+delta,0,100);
                if(c.Loyalty<EconomyTuning.MinimumLoyalty)c.Registered=false;
                if(before>=45 && c.Loyalty<45 && c.Owner==Player)Note(c.Name+"民心不稳，恢复交通并补足粮饷");
                if(c.Loyalty>=30 || reserved[c.Id] || !AwayFromHomes(c))continue;
                int prev=c.Owner;
                c.Owner=RaisePower(grade>=3||c.Crisis!=0?WorldSite.Uprising:WorldSite.Revolt,c,reserved);
                ResetRegistry(c,70);c.Looted=true;reserved[c.Id]=true;
                if(prev==Player || c.Visible)Note(c.Name+"脱离原有势力");
            }
        }

        // New commands do not create resources, waive protection or change a queued price.
        public string CommissionBorough(int id)
        {
            if(!Stewardship||Paused||WatchWorld||AllAI||!Local.Active||(uint)id>=Cells.Count)return "当前不能建设分城";
            return CommissionFor(Player,Cells[id]);
        }
        string CommissionFor(int a,Province c)
        {
            var f=Powers[a];
            if(c.Owner!=a||c.Capital||!c.Registered||TreasuryRoutes()[c.Id]<0||(c.Site!=WorldSite.City&&c.Site!=WorldSite.Village))
                return "须是已安定通达的己方城村";
            if(c.Borough>=3||f.Tier<c.Borough+2 || c.Garrison<(c.Borough==0?1:4))return "主城等级或驻军不足，或分城已满级";
            if(DistrictBusy(a,c.Id))return "当地正忙或有敌军";
            int cost=120*(c.Borough+1);
            if(f.Coins<cost || f.Food<50)return "建设资金不足";
            if(a==Player)ReportOrder("borough",c.Id,0);
            f.Coins-=cost;f.Food-=50;
            Jobs.Add(new RealmJob{Kind="borough",Side=a,At=c.Id,From=c.Id,To=c.Id,Next=c.Id,Due=Time+60});
            return "";
        }
        public string ReleaseGarrison(int id,int n)
        {
            if(!Stewardship||Paused||WatchWorld||AllAI||!Local.Active||(uint)id>=Cells.Count)return "当前不能遣散";
            var c=Cells[id];
            if(c.Owner!=Player||n<=0||n>=c.Garrison||Jobs.Exists(j=>j.Kind=="move"&&j.To==id&&j.Side!=Player))return "须留一名守军并避开战区";
            ReportOrder("release",id,n);
            FitRoster(c);
            c.Garrison-=n;c.Roster.RemoveRange(c.Garrison,n);
            SyncWorldArmies();
            return "";
        }
    }
}
