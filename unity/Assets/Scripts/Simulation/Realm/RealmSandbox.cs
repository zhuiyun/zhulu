using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public const int FoundFood = 80, FoundWood = 60, FoundIron = 30;
        public const int GatherLimit = 60, MineLimit = 30, WorkerSeconds = 12;
        public static string FoundCost => $"粮 {FoundFood} · 木 {FoundWood} · 铁 {FoundIron}";
        static readonly string[] WorldSites =
        {
            "城池", "村落", "田庄", "铁矿", "马场", "林场", "商埠", "关隘", "渡口", "遗迹",
            "土匪营", "山贼寨", "空地", "大型匪寨", "水寇", "游骑", "流民", "义军", "叛军", "残部"
        };
        static readonly string[] Natures = { "好战", "重农", "固守", "合纵", "通商", "奇袭", "游牧", "开拓" };
        static readonly string[] GatherLabels = { "采粮 +40", "伐木 +30", "采铁 +15" };

        public static string SiteName(WorldSite site) =>
            (uint)site < WorldSites.Length ? WorldSites[(int)site] : "未知地点";
        public static string PersonalityName(int personality) =>
            (uint)personality < Natures.Length ? Natures[personality] : "兼顾";
        public static string GatherText(int resource) =>
            (uint)resource < GatherLabels.Length ? GatherLabels[resource] : "未知资源";

        // The same table supplies the displayed rewards and the actual transfer.
        readonly struct WorldStock
        {
            public readonly int Food, Wood, Iron, Horses, Coins, Plans;
            public WorldStock(int food, int wood, int iron, int horses=0, int coins=0, int plans=0)
            {
                Food=food; Wood=wood; Iron=iron; Horses=horses; Coins=coins; Plans=plans;
            }

            public void Give(RealmPower f)
            {
                f.Food+=Food; f.Wood+=Wood; f.Metal+=Iron;
                f.Horses+=Horses; f.Coins+=Coins; f.Plans+=Plans;
            }

            public string Text()
            {
                var parts=new List<string>(4);
                if(Food>0) parts.Add("粮 "+Food);
                if(Wood>0) parts.Add("木 "+Wood);
                if(Iron>0) parts.Add("铁 "+Iron);
                if(Horses>0) parts.Add("战马 "+Horses);
                if(Coins>0) parts.Add("铜钱 "+Coins);
                if(Plans>0) parts.Add("图纸 "+Plans);
                return parts.Count==0 ? "无" : string.Join(" · ",parts);
            }
        }

        static readonly WorldStock[] Spoils =
        {
            new WorldStock(150,80,40), new WorldStock(90,35,0), new WorldStock(140,0,0),
            new WorldStock(0,0,60), new WorldStock(45,0,0,4), new WorldStock(0,120,0),
            new WorldStock(30,0,0,0,90), new WorldStock(0,20,45), new WorldStock(40,80,0),
            new WorldStock(0,0,35,0,0,1), new WorldStock(65,0,15,2), new WorldStock(90,60,30),
            new WorldStock(), new WorldStock(150,100,60,3,60,1)
        };

        public static string RewardText(WorldSite site) =>
            (uint)site < Spoils.Length ? Spoils[(int)site].Text() : "无";

        public static string SiteIncome(WorldSite site) => site switch
        {
            WorldSite.City => "每五分钟粮 +8、铁 +3",
            WorldSite.Village => "每五分钟粮 +7",
            WorldSite.Farm => "每五分钟粮 +14",
            WorldSite.Mine => "每五分钟铁 +6，最多开采 30 轮",
            WorldSite.Stable => "每五分钟粮 +2，每刻钟战马 +1",
            WorldSite.Lumber => "每五分钟木 +6",
            WorldSite.Market => "每五分钟铜钱 +6",
            WorldSite.Pass => "每五分钟铁 +2，控制山路",
            WorldSite.Ferry => "每五分钟铜钱 +3、粮 +2",
            WorldSite.Ruins => "遗物只可领取一次",
            WorldSite.Bandits => "清剿后约半小时至一小时异地重聚",
            WorldSite.Mountain => "清剿后一至三小时异地重聚",
            WorldSite.Stronghold => "清剿后六至十二小时异地重聚",
            WorldSite.Clearing => "无首夺奖励",
            _ => "地方势力据点"
        };

        // Read old saves without resetting consumption. New counters cannot carry
        // into a neighbouring resource when an opening has more than nine harvests.
        static int HarvestUnit(int resource) => resource==0 ? 1 : resource==1 ? 10 : 100;
        static int OpeningUsed(Province c,int resource) => c.OpeningHarvest?.Length==3
            ? c.OpeningHarvest[resource] : c.Harvest/HarvestUnit(resource)%10;
        public int GatherLeftAt(int at,int resource)
        {
            if(!Sandbox || (uint)at>=Cells.Count || (uint)resource>=3) return 0;
            var c=Cells[at];
            if(c.Site!=WorldSite.Clearing || c.ResourceXY==null || c.ResourceXY.Length<6) return 0;
            return Math.Max(0,GatherLimit-OpeningUsed(c,resource));
        }

        public int GatherLeft(int resource) => Sandbox ? GatherLeftAt(Local.Capital,resource) : 0;
        public string GatherCheck(int resource) => GatherCheck(Player,resource);
        string GatherCheck(int side,int resource)
        {
            if(!Sandbox || (uint)resource>=3) return "请选择粮草、木材或铁矿";
            if(Paused) return "请先回到运行中的全境";
            var f=Powers[side];
            if(!f.Active || f.Workers<=0 || Cells[f.Capital].Owner!=side) return "没有可用的采集队";
            if(GatherLeftAt(f.Capital,resource)==0) return "此处资源已经采完";
            return "";
        }

        public string Gather(int resource) => GatherFor(Player,resource);
        string GatherFor(int side,int resource,bool announce=true)
        {
            string problem=GatherCheck(side,resource);
            if(problem!="") return problem;
            var f=Powers[side];
            var c=Cells[f.Capital];
            if(c.OpeningHarvest==null || c.OpeningHarvest.Length!=3)
                c.OpeningHarvest=new[]{OpeningUsed(c,0),OpeningUsed(c,1),OpeningUsed(c,2)};
            c.OpeningHarvest[resource]++;
            if(resource==0) f.Food+=40;
            else if(Empire) f.Coins+=15;
            else if(resource==1) f.Wood+=30;
            else f.Metal+=15;
            if(side==Player && announce) Note(GatherText(resource)+" · 剩余 "+GatherLeft(resource)+" 次");
            return "";
        }

        public string CanFound(int x,int y) => CanFound(Player,x,y);
        string CanFound(int side,int x,int y,bool prepaid=false)
        {
            if(!Sandbox) return "仅全境开荒可以选址";
            if(Paused) return "请先回到运行中的全境";
            var f=Powers[side];
            var c=Cells[f.Capital];
            if(f.Founded || c.Capital) return "已选定首府";
            if(!prepaid && side==Player && Buildings!=null && Buildings.Exists(b=>b.Kind=="base" && !b.Ready)) return "主城正在建设";
            if(!f.Active || c.Owner!=side || c.Site!=WorldSite.Clearing) return "此地不能建城";
            if(!Empire && !prepaid && (f.Food<FoundFood || f.Wood<FoundWood || f.Metal<FoundIron))
                return side==Player ? FoundShortage() : "建城需要 "+FoundCost;
            if(!IsBuildable(c.Id,x,y) && !(prepaid && side==Player && RetiredPlot(x,y,true)))
                return "请为城墙和南门留足平地，避开水面、山岩和资源";
            if(FreePlacement && side==Player && !prepaid && OtherSeatAt(x,y,true)) return "此地已有其他势力";
            if(FreePlacement && side!=Player)
            {
                if(CapitalLocation(out int cx,out int cy) && Math.Abs(x-cx)<=14 && Math.Abs(y-cy)<=14)
                    return "此地已有主城";
                if(Buildings.Exists(b=>Math.Abs(x-b.X)<=4 && Math.Abs(y-b.Y)<=4)) return "此地已有建筑";
            }
            return "";
        }

        public string Found(int x,int y) => FoundFor(Player,x,y);
        string FoundFor(int side,int x,int y,bool prepaid=false)
        {
            string problem=CanFound(side,x,y,prepaid);
            if(problem!="") return problem;
            var f=Powers[side];
            var c=Cells[f.Capital];
            if(!Empire&&!prepaid) { f.Food-=FoundFood; f.Wood-=FoundWood; f.Metal-=FoundIron; }
            f.Founded=true; f.FoundedAt=Time; f.HomeX=x; f.HomeY=y;
            if(CanOpenLand && (side!=Player || !prepaid))
            {
                var keys=new System.Collections.Generic.List<int>();
                var plan=Survey("base",x,y,keys);
                if(!LandReserved(keys)) FinishLand(keys,plan.Wood,side);
            }
            c.Capital=true; c.Garrison=6; c.Loyalty=100;
            c.Name=CapitalTitle(f.Name);
            if(side!=Player || AllAI) for(int i=0;i<Math.Min(4,f.Workers);i++) AssignWorkerFor(side,i,i%3);
            if(side==Player)
            {
                if(!prepaid) ReserveCapital(x,y);
                Note("在选址处建起"+c.Name+"，六队守军就绪。可继续采集、招募或派兵争夺据点。");
                Observe();
            }
            return "";
        }

        // Fixed 15-second boundaries, no frame or wall-clock randomness.
        void WorldOpening()
        {
            for(int side=0;side<Powers.Count;side++)
            {
                if(((side==Player || IsPeer(side)) && !AllAI) || !Powers[side].Active) continue;
                var f=Powers[side];
                var c=Cells[f.Capital];
                if(c.Site!=WorldSite.Clearing) continue;
                if(!f.Founded && (Empire || f.Food>=FoundFood && f.Wood>=FoundWood && f.Metal>=FoundIron))
                {
                    int radius=FoundRadius;
                    for(int n=0; n<12 && !f.Founded; n++)
                    {
                        int x=c.X+Roll(side,352+n*2,radius*2+1)-radius;
                        int y=c.Y+Roll(side,353+n*2,radius*2+1)-radius;
                        if(IsBuildable(c.Id,x,y)) FoundFor(side,x,y);
                    }
                    // Even an unusually small valley with just one legal tile remains playable.
                    for(int x=-radius;x<=radius && !f.Founded;x++)
                        for(int y=-radius;y<=radius && !f.Founded;y++)
                            if(IsBuildable(c.Id,c.X+x,c.Y+y)) FoundFor(side,c.X+x,c.Y+y);
                    continue;
                }
                if(f.Founded || (GatherLeftAt(c.Id,0)==0 && GatherLeftAt(c.Id,1)==0 && GatherLeftAt(c.Id,2)==0)) continue;
                int first=(int)((Time/15+side)%3);
                for(int k=0;k<3;k++) if(GatherFor(side,(first+k)%3)=="") break;
            }
        }

        // Optional substitutes have explicit rates. A shortage never makes a
        // build more expensive than its normal grain and iron cost.
        static WorldStock Quote(RealmPower f,string kind,int food,int iron)
        {
            int wood=0, horses=0, plans=0;
            if(kind=="road" && f.Wood>=20) { wood=20; iron-=10; }
            if(kind=="mine" && f.Plans>0) { plans=1; iron-=30; }
            if(kind=="raise" && f.Horses>0) { horses=1; food-=10; }
            int coins=Math.Min(f.Coins,Math.Max(0,food-f.Food));
            return new WorldStock(food-coins,wood,iron,horses,coins,plans);
        }

        public string BuildCostText(int side,string kind)
        {
            if((uint)side>=Powers.Count)return "";
            var cost=ProjectCost(side,kind,kind=="raise" ? SupplyEfficiency(side) : 1,out int seconds);
            if(seconds==0)return "";
            return Sandbox ? cost.Text() : cost.Food+" / "+cost.Iron;
        }

        static bool IsCamp(WorldSite site) => site==WorldSite.Bandits || site==WorldSite.Mountain || site==WorldSite.Stronghold;

        WorldStock CaptureStock(WorldSite site)
        {
            if(site==WorldSite.Clearing || (uint)site>=Spoils.Length)return default;
            var reward=Spoils[(int)site];
            if(Empire)reward=new WorldStock(reward.Food,0,0,0,
                reward.Coins+reward.Wood/2+reward.Iron+reward.Horses*4+reward.Plans*10);
            return Stewardship && !IsCamp(site) && site!=WorldSite.Ruins?
                new WorldStock(reward.Food/4,0,0,0,reward.Coins/4):reward;
        }

        // Persist the most recent displacement so a save between the battle
        // and the next migration pulse yields the same refugees or survivors.
        public int RetreatFrom=-1, RetreatSide=-1;

        void OnWorldCaptured(Province c,int previous,int side)
        {
            if(!Sandbox || side<0 || side==previous) return;
            if(Empire&&previous>=0&&c.Capital&&Powers[previous].Capital==c.Id)
            {
                var conquered=Powers[previous];
                conquered.Active=false;conquered.Gathering=null;
                c.Capital=false;
                if(LivingWorld)
                {
                    c.Borough=Math.Max(c.Borough,1);
                    if(c.Site!=WorldSite.Clearing)c.Site=WorldSite.City;
                }
                foreach(var district in Cells)if(district.Owner==previous)
                {
                    district.Owner=side;
                    if(Stewardship)
                    {
                        ResetRegistry(district,65);
                        // The surrendered garrison stays with the district, including its real types.
                        if(district.RosterOwner==previous)district.RosterOwner=side;
                    }
                }
                Orders.RemoveAll(o=>o.Side==previous);
                if(c.Site==WorldSite.Clearing)c.Site=WorldSite.City;
                if(previous==Player||side==Player)Note(conquered.Name+"主城失守");
            }
            if(previous>=0)
            {
                RetreatFrom=c.Id;
                RetreatSide=previous;
            }
            c.Loyalty=previous<0 ? 80 : 65;
            if(Stewardship)ResetRegistry(c,c.Loyalty);
            if(c.Looted) return;
            c.Looted=true;
            var site=c.Site;
            if(site!=WorldSite.Clearing && (uint)site<Spoils.Length)
            {
                var reward=CaptureStock(site);
                reward.Give(Powers[side]);
                if(side==Player) Note("首夺"+c.Name+" · "+reward.Text());
            }
            if(!IsCamp(site)) return;
            // One pending relocation on the old ruins. Reoccupying these
            // ruins neither pays again nor restarts the respawn clock.
            int min=site==WorldSite.Bandits ? 1800 : site==WorldSite.Mountain ? 3600 : 21600;
            int max=site==WorldSite.Mountain ? 10800 : min*2;
            int delay=min+Roll(c.Id,(int)(Time/300)+182,(max-min)/300+1)*300;
            c.RespawnAt=Time-Time%300+delay;
            if(c.RespawnAt<Time+min) c.RespawnAt+=300;
            c.Site=WorldSite.Ruins; c.Harvest=(int)site;
            c.Name+="旧址";
        }

        // Called from the ordinary frontier scorer. Troops, passage, peace
        // and reinforcement requirements remain identical for every AI.
        int WorldPreference(int side,Province from,Province dest)
        {
            var f=Powers[side];
            var t=dest.Site;
            int value=0;
            if(dest.Owner<0 && dest.Garrison>0)
            {
                var lead=WorldNeutrals.Defender(t,0);
                // Prefer clearing raiders close to home. Avoid costly mountain
                // attacks with a marginal force, without changing troop costs.
                if(t is WorldSite.Bandits or WorldSite.Pirates or WorldSite.Uprising or WorldSite.Revolt) value+=from.Capital ? 12 : 4;
                else if(lead==NeutralRole.TigerChief) value+=from.Garrison<dest.Garrison+4 ? -10 : 5;
                if(t is WorldSite.City or WorldSite.Pass or WorldSite.Remnants && from.Garrison<dest.Garrison+3) value-=6;
                if(t==WorldSite.Market && f.Coins<40) value+=8;
                if(t==WorldSite.Ferry && f.Food<65) value+=6;
            }
            if(t==WorldSite.Clearing) value-=13;
            if(!dest.Looted && t==WorldSite.City) value+=5;
            if(f.Food<65 && (t==WorldSite.Farm || t==WorldSite.Village)) value+=13;
            if((Empire?f.Coins:f.Metal)<20 && t==WorldSite.Mine && dest.Harvest<MineLimit) value+=11;
            switch(f.Personality)
            {
                case 0: value+=dest.Owner>=0 ? 15 : IsCamp(t) ? 7 : 0; break;
                case 1: value+=t==WorldSite.Farm || t==WorldSite.Village || t==WorldSite.Lumber ? 17 : 0; break;
                case 2: value+=t==WorldSite.Pass || t==WorldSite.Ferry ? 19 : from.Capital ? -4 : 0; break;
                case 3: value+=dest.Owner<0 ? 12 : -7; break;
                case 4: value+=t==WorldSite.Market || t==WorldSite.Ferry || dest.Road ? 17 : 0; break;
                case 5: value+=dest.Owner>=0 && (dest.Loyalty<60 || dest.Crisis!=0) ? 20 : IsCamp(t) ? 10 : 0; break;
                case 6: value+=t==WorldSite.Stable || t==WorldSite.Bandits ? 21 : dest.Road ? 5 : 0; break;
                case 7: value+=dest.Owner<0 ? 8+Math.Min(7,dest.Links?.Length ?? 0) : 0; break;
            }
            return value;
        }

        void DistrictYield(Province c)
        {
            var f=Powers[c.Owner];
            int food=0, iron=0, wood=0, coins=0;
            switch(c.Site)
            {
                case WorldSite.City: food=8; iron=3; break;
                case WorldSite.Village: food=7; break;
                case WorldSite.Farm: food=14; break;
                case WorldSite.Mine:
                    if(c.Harvest<MineLimit)
                    {
                        iron=6;
                        if(++c.Harvest==MineLimit && c.Owner==Player) Note(c.Name+"的矿藏已采尽");
                    }
                    break;
                case WorldSite.Stable: food=2; if(Time%900==0){if(Empire)coins+=4;else f.Horses++;} break;
                case WorldSite.Lumber: wood=6; break;
                case WorldSite.Market: coins=6; break;
                case WorldSite.Ferry: food=2; coins=3; break;
                case WorldSite.Pass: iron=2; break;
            }
            if(c.Level>=2)
            {
                // An exhausted mine can still support a small farming settlement.
                food+=2; iron+=iron/2; wood+=wood/2; coins+=coins/2;
            }
            f.Food+=c.Crisis==1 ? food/2 : food;
            if(Empire){coins+=wood+iron;wood=iron=0;}
            f.Metal+=c.Crisis==3 ? iron/2 : iron;
            f.Wood+=c.Crisis==3 ? wood/2 : wood;
            f.Coins+=c.Crisis==2 ? coins/2 : coins;
        }

        // A single multi-source flood gives each province its land supply
        // distance. Paths stop at borders and at a currently contested front.
        int[] SupplyRoutes(int[] held)
        {
            var distance=new int[Cells.Count];
            Array.Fill(distance,-1);
            var queue=new Queue<int>();
            foreach(var c in Cells)
            {
                if(c.Owner<0) continue;
                held[c.Owner]++;
                if((!c.Capital && c.Borough==0)) continue;
                distance[c.Id]=0;
                queue.Enqueue(c.Id);
            }
            while(queue.Count>0)
            {
                var from=Cells[queue.Dequeue()];
                foreach(int next in from.Links)
                    if(distance[next]<0 && Cells[next].Owner==from.Owner)
                    {
                        queue.Enqueue(next);
                        distance[next]=distance[from.Id]+1;
                    }
            }
            return distance;
        }

        // Refugees and returning raiders use vacant sites only. In addition
        // to the physical buffer, reserve every immediate exit of every home.
        bool[] ReservedLand()
        {
            var reserved=new bool[Cells.Count];
            foreach(var j in Jobs)
            {
                reserved[j.To]=true;
                if(j.Kind!="move" && j.Kind!="aid") continue;
                reserved[j.From]=true;
                if(j.Kind=="move") { reserved[j.At]=true; reserved[j.Next]=true; }
            }
            foreach(var f in Powers)
            {
                if(!f.Active) continue;
                var home=Cells[f.Capital];
                reserved[home.Id]=true;
                foreach(int id in home.Links) reserved[id]=true;
            }
            return reserved;
        }

        static int LandDistance(Province a,Province b)
        {
            int x=a.X-b.X, y=a.Y-b.Y;
            return x*x+y*y;
        }

        bool AwayFromHomes(Province c,bool faction=false)
        {
            if(InsidePlayerOpening(c,faction ? FactionClearance : CampClearance,faction ? 4 : 3)) return false;
            int radius=Math.Max(1,FoundRadius*4);
            foreach(var f in Powers)
            {
                if(!f.Active) continue;
                var home=Cells[f.Capital];
                if(LandDistance(c,home)<radius*radius) return false;
            }
            return true;
        }

        Province FindVacancy(WorldSite kind,Province origin,bool[] reserved,bool faction=false)
        {
            int best=int.MinValue, season=(int)(Time/1800);
            Province choice=null;
            foreach(var c in Cells)
            {
                if(c.Owner>=0 || c.Site!=WorldSite.Clearing || c.Garrison!=0 || c.Looted ||
                    c.ResourceXY==null || c.ResourceXY.Length!=6 || reserved[c.Id]) continue;
                int value=Roll(c.Id,season+811*(int)kind,16);
                bool river=false, steppe=c.Y<180*MapScale;
                foreach(int id in c.Links)
                {
                    var near=Cells[id];
                    bool trade=near.Site==WorldSite.Market || near.Road;
                    river|=near.Site==WorldSite.Ferry;
                    steppe|=near.Site==WorldSite.Stable;
                    if(kind==WorldSite.Bandits && trade) value+=20;
                    if((kind==WorldSite.Mountain || kind==WorldSite.Stronghold) &&
                        (near.Site==WorldSite.Pass || near.Site==WorldSite.Mine || near.Site==WorldSite.Mountain)) value+=16;
                    if(kind==WorldSite.Pirates && trade) value+=16;
                    if(near.Owner>=0) value-=3;
                }
                if(kind==WorldSite.Pirates && !river || kind==WorldSite.Nomads && !steppe) continue;
                if(origin!=null)
                {
                    int distance=LandDistance(c,origin);
                    if(IsCamp(kind))
                    {
                        if(distance<FoundRadius*FoundRadius*9) continue;
                    }
                    else value-=distance/600;
                }
                if(value>best && AwayFromHomes(c,faction)) { choice=c; best=value; }
            }
            return choice;
        }

        void RelocateCamp(Province old,bool[] reserved)
        {
            var kind=(WorldSite)old.Harvest;
            if(!IsCamp(kind)) return;
            var next=FindVacancy(kind,old,reserved);
            if(next==null)
            {
                // Never destroy a player's settlement just to fill a spawn quota.
                old.RespawnAt=Time+1800;
                return;
            }
            old.RespawnAt=0; old.Harvest=0;
            next.Site=kind;
            next.Name=SiteName(kind)+"·"+(next.Id+1);
            next.Garrison=kind==WorldSite.Stronghold ? 8 : kind==WorldSite.Mountain ? 5 : 3;
            next.Harvest=0;
            reserved[next.Id]=true;
            if(next.Visible) Note(next.Name+"在附近重聚");
        }

        int RaisePower(WorldSite kind,Province origin,bool[] reserved)
        {
            if(Powers.Count>=FoundingLimit) return -1;
            // Spread founding over several councils. Insurgents can still
            // seize a district without founding a new, protected capital.
            int initial=Starts[WorldIndex], room=FoundingLimit-initial;
            long windows=2+Time/Session;
            if(Powers.Count-initial>=windows*Math.Max(1,(room+15)/16)) return -1;
            int same=0;
            for(int i=initial;i<Powers.Count;i++)
                if(Cells[Powers[i].Capital].Site==kind) same++;
            if(same>=(room+3)/4) return -1;
            var seat=FindVacancy(kind,origin,reserved,true);
            if(seat==null) return -1;
            int side=Powers.Count;
            int nature=kind switch
            {
                WorldSite.Pirates => 5, WorldSite.Nomads => 6, WorldSite.Refugees => 1,
                WorldSite.Uprising => 7, WorldSite.Revolt => 0, WorldSite.Remnants => 2,
                _ => Roll(side,(int)(Time/300),8)
            };
            string name=AvailablePowerName(SiteName(kind));
            seat.Site=kind; seat.Name=name;
            seat.Capital=true; seat.Owner=side; seat.Looted=true; seat.Loyalty=100;
            seat.Garrison=kind==WorldSite.Refugees ? 4 : 6;
            Powers.Add(new RealmPower {
                Name=name, Capital=seat.Id, Founded=true, FoundedAt=Time, HomeX=seat.X, HomeY=seat.Y,
                Food=70, Metal=26, Wood=30, Minor=true, Personality=nature
            });
            reserved[seat.Id]=true;
            foreach(int id in seat.Links) reserved[id]=true;
            Note(name+"自立，现有 "+Powers.Count+" 家势力");
            return side;
        }

        void CampGrowth(Province c,bool[] reserved)
        {
            c.Harvest++;
            if(c.Harvest%6==0)
                c.Garrison=Math.Min(c.Site==WorldSite.Stronghold ? 13 : 8,c.Garrison+1);
            int age=24+Roll(c.Id,920,24);
            if(c.Site!=WorldSite.Stronghold && c.Harvest>=age)
            {
                c.Site=WorldSite.Stronghold;
                c.Name+="大寨";
                if(c.Visible) Note(c.Name+"聚众筑垒，首夺奖励提高");
            }
            if(c.Site!=WorldSite.Stronghold || c.Harvest<age+24 || Time%1800!=0 ||
                Powers.Count>=FoundingLimit || Roll(c.Id,(int)(Time/1800)+927,16)!=0 || !AwayFromHomes(c,true)) return;
            int side=RaisePower(WorldSite.Stronghold,c,reserved);
            if(side<0) return;
            // Leave the original site contestable. The organised raiders
            // send a real army to seize the nearest accessible village.
            c.Owner=side; c.Loyalty=85;
            foreach(int id in c.Links)
            {
                var v=Cells[id];
                if((v.Site!=WorldSite.Village && v.Site!=WorldSite.Farm) ||
                    v.Owner>=0 || reserved[id] || c.Garrison<=v.Garrison+2) continue;
                if(Dispatch(side,c.Id,id,c.Garrison-2)=="") { reserved[id]=true; break; }
            }
        }

        void BorderPressure(Province c,int distance,int count,int[] head,bool[] reserved)
        {
            var f=Powers[c.Owner];
            // S2: `bool starving=f.RationCarry>=100` 改分级（0 正常/1 紧/2 缺/3 危），
            // 阈值 [PLACEHOLDER] 在 EconomyTuning，缺省危档等价现行 starving 后果。
            int grade=EconomyTuning.ArrearsGrade(f.RationCarry,head[c.Owner]);
            int strain=distance<0 ? 8 : Math.Max(0,distance-3);
            strain+=Math.Max(0,count-9)/3;
            if(c.Road) strain=Math.Max(0,strain-2);
            if(strain>0)
            {
                int cost=Math.Min(8,strain);
                // S2: 食物见底时按危档处理，与现行 `starving=true` 后果等价。
                if(f.Food<cost) grade=Math.Max(grade,3);
                f.Food=Math.Max(0,f.Food-cost);
            }
            // S2 回收端：离队率随惩罚等级递增；Odds 走 Roll 派生种子，
            // 同 Seed 可复现，不引真随机（S1 §5 约束①）。缺省仅危档每拍 -1，等价现行。
            int odds=EconomyTuning.DesertionOdds[grade];
            if(odds>0 && c.Garrison>1 && (odds==1 || Roll(c.Id,(int)(Time/300)+931,odds)==0))
                c.Garrison--;
            int change=2+(c.Garrison>=5 ? 2 : 0)-strain-EconomyTuning.LoyaltyDrag[grade]-(c.Crisis>0 ? 4 : 0);
            int before=c.Loyalty;
            c.Loyalty=Math.Max(0,Math.Min(100,before+change));
            if(c.Owner==Player && before>=45 && c.Loyalty<45) Note(c.Name+"民心不稳，修路并恢复补给可缓和局势");
            if(c.Loyalty>=30 || reserved[c.Id] || !AwayFromHomes(c)) return;
            int previous=c.Owner;
            var kind=grade>=3 || c.Crisis!=0 ? WorldSite.Uprising : WorldSite.Revolt;
            // Without a free seat rebels remain neutral. Do not replace a
            // depleted mine with fresh ore or grant a second first-capture bonus.
            c.Owner=RaisePower(kind,c,reserved);
            c.Loyalty=70; c.Looted=true;
            reserved[c.Id]=true;
            if(previous==Player || c.Visible) Note(c.Name+"爆发"+SiteName(kind)+"，脱离原有势力");
        }

        void WorldDiplomacy(int[] held)
        {
            int largest=0;
            foreach(int count in held) largest=Math.Max(largest,count);
            foreach(var c in Cells)
            {
                int a=c.Owner;
                if(a<0 || a>=held.Length || (Stewardship ? !ComputerSeat(a):a==Player) || !Powers[a].Founded || (Stewardship?Powers[a].Coins:Powers[a].Metal)<10) continue;
                var f=Powers[a];
                bool diplomatic=f.Personality==3 || f.Personality==4;
                bool coalition=false;
                if(largest>=12 && held[a]*2<largest)
                    foreach(int id in c.Links)
                    {
                        int neighbor=Cells[id].Owner;
                        if(neighbor>=0 && neighbor<held.Length && held[neighbor]==largest) { coalition=true; break; }
                    }
                if(!diplomatic && !coalition) continue;
                foreach(int id in c.Links)
                {
                    var target=Cells[id]; int b=target.Owner;
                    if(b<0 || a==b || (Stewardship ? !ComputerSeat(b):b==Player) || b>=held.Length || !Powers[b].Founded ||
                        (Stewardship?Powers[b].Coins:Powers[b].Metal)<10 || (coalition && held[b]*2>=largest) || Relation(a,b)!=null) continue;
                    long until=Time+Session;
                    if(Stewardship){f.Coins-=10;Powers[b].Coins-=10;}
                    else {f.Metal-=10; Powers[b].Metal-=10;}
                    Pacts.Add(new Treaty { A=a, B=b, Trade=until, Peace=until, Transit=until,
                        Defense=coalition || f.Personality==3 ? until : 0 });
                    if(c.Visible || target.Visible)
                        Note(f.Name+"与"+Powers[b].Name+(coalition ? "联防强邻" : "开通商路"));
                    return;
                }
            }
        }

        void WorldPulse()
        {
            if(Time<=3600) WorldOpening();
            bool quarter=Time%900==0;
            var reserved=ReservedLand();
            int[] held=null, distance=null, head=null;
            if(quarter)
            {
                held=new int[Powers.Count];
                distance=SupplyRoutes(held);
                // S2: 现存驻军规模单遍统计，供 BorderPressure 的分级惩罚复用。
                // 前置而非逐格计算，避免 O(Cells^2)（AGENTS.md 拥挤地图约束）。
                head=new int[Powers.Count];
                foreach(var c in Cells)
                    if(c.Owner>=0 && c.Owner<head.Length && Powers[c.Owner].Founded)
                        head[c.Owner]+=c.Garrison;
            }
            foreach(var c in Cells)
            {
                if(c.Capital)
                {
                    if(!Stewardship && c.Level>1)
                    {
                        Powers[c.Owner].Food+=2;
                        Powers[c.Owner].Metal+=2;
                    }
                    continue;
                }
                if(c.RespawnAt>0 && c.RespawnAt<=Time) RelocateCamp(c,reserved);
                if(c.Owner<0)
                {
                    if(IsCamp(c.Site) && !reserved[c.Id]) CampGrowth(c,reserved);
                    continue;
                }
                if(!Powers[c.Owner].Founded) continue;
                if(!Stewardship)
                {
                    DistrictYield(c);
                    if(quarter && c.Owner<held.Length) BorderPressure(c,distance[c.Id],held[c.Owner],head,reserved);
                }
            }
            if(Time%3600==0) WorldDiplomacy(held);
            if(Time%1800!=0 || Powers.Count>=FoundingLimit) return;
            int round=(int)(Time/1800);
            if(RetreatFrom>=0 && RetreatFrom<Cells.Count && RetreatSide>=0 && RetreatSide<held.Length && round%3!=1)
            {
                var group=held[RetreatSide]<=1 ? WorldSite.Remnants : WorldSite.Refugees;
                RaisePower(group,Cells[RetreatFrom],reserved);
                RetreatFrom=RetreatSide=-1;
            }
            else if(round%3==1)
            {
                var group=WorldIndex==3 || round%2==0 ? WorldSite.Pirates : WorldSite.Nomads;
                RaisePower(group,null,reserved);
            }
        }
    }
}
