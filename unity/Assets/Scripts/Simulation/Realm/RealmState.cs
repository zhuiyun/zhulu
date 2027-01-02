using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed class Province
    {
        [field:NonSerialized] public FieldImpact Impact { get; internal set; }
        public int Id, Owner = -1, Garrison, Level = 1, Good;
        // Zero on legacy saves. The settlement stays with the province after conquest.
        public int Borough;
        // Transfer clears enrollment and any grain waiting in a local depot.
        public int Recovery, RecoverySeconds;
        public int HeldGrain60; // Sixtieths of one food. Not spendable by the treasury.
        public bool Registered;
        public bool Road, Capital, Known, Visible;
        public int LastOwner = -1, LastGarrison, LastLevel;
        public bool LastRoad;
        public long Seen, CrisisUntil;
        public int Crisis;
        public string Name;
        public MapKind Terrain;
        public int X, Y, Harvest, Loyalty=100;
        public float Elevation;
        public WorldSite Site, LastSite;
        public int[] Links, ResourceXY, BuildRows;
        // Separate counters; Harvest remains the legacy packed opening counter and mine counter.
        public int[] OpeningHarvest;
        public List<int> Roster;
        public int RosterOwner=-1;
        public bool Looted;
        public long RespawnAt;
    }

    [Serializable]
    public sealed class RealmPower
    {
        public string Name;
        public bool CustomName;
        public bool Minor, Project, Active = true;
        public int Capital, Metal = 110, Food = 260, Score, Held, RationCarry;
        public int Policy, Budget, IsolatedDays;
        public long DelegateUntil;
        public int Tier=1, FieldCount;
        public int BackPay, LastRations, LastWages;
        // Exact conversion of minute rates into one-second receipts and charges.
        public int FoodSeconds, CoinSeconds, RationSeconds, WageSeconds;
        public long ShortageNoteAt;
        public bool BorderMarket, ProtectReserve;
        public int LotsBought, LotsSold;
        public int[] Infrastructure, Drilled;
        public List<WorldBuilding> Town = new List<WorldBuilding>();
        public int Workers=4, Scouts=1, Wood, Horses, Coins, Plans, Personality;
        public int HomeX, HomeY, HomeFacing;
        public bool Founded;
        public long FoundedAt;
        public WorldWorker[] Gathering;
    }

    [Serializable]
    public sealed class WorldWorker
    {
        public int Resource = -1;
        public float FromX,FromY,ToX,ToY;
        public long Depart,Arrive;
        public bool Sheltered;
        public long LastHarvest;
        public float[] Path;
        public long Due;
    }

    [Serializable]
    public sealed class RealmJob
    {
        [field:NonSerialized] public FieldImpact Impact { get; internal set; }
        public int Side, From, To, Number, At, Next, Legs;
        public long Due;
        public long LegStart;
        // A stopped column can still be intercepted by reinforcements before
        // its next scheduled step. Persist this interval across saves.
        public long HaltedAt;
        public int Facility,Unit;
        public int Engaged,InitialForce,InitialDefense;
        public int Formation,AttackWounds,DefenseWounds;
        public int[] Units;
        public int[] FieldGroups;
        // The renderer can carry the same models and approach side into the
        // first exchange. These retired pawns never take part in simulation.
        [NonSerialized] internal List<WorldPawn> Arrivals;
        public WorldPawn Arrival(int index) => Arrivals!=null && (uint)index<Arrivals.Count ? Arrivals[index] : null;
        // The last exchange retires this job. A renderer that still holds it
        // can match surviving ranks to the exact pawns assigned by the roster.
        [NonSerialized] internal WorldPawn[] Occupants;
        public WorldPawn Occupant(int rank) => Occupants!=null && (uint)rank<Occupants.Length ? Occupants[rank] : null;
        public long ContactTime;
        // Last resolved exchange, used for visual reactions only. Never replay
        // an impact on restore or change the saved army and network formats.
        [field:NonSerialized] public long LastExchange { get; internal set; }
        [field:NonSerialized] public int AttackLost { get; internal set; }
        [field:NonSerialized] public int DefenseLost { get; internal set; }
        [field:NonSerialized] public int DefenseRemaining { get; internal set; }
        [NonSerialized] internal ExchangeOrder AttackOrder,DefenseOrder;
        public int SurvivingRank(int original,bool defending) =>
            (defending ? DefenseOrder : AttackOrder).SurvivingRank(original,defending ? DefenseRemaining : Number);
        public float[] Track;
        public float Distance;
        public string Kind;
    }

    [Serializable]
    public sealed class Treaty
    {
        public int A, B;
        public long Trade, Peace, Transit, Defense, War, ReliefReady, GuardReady;
        public bool Between(int a, int b) => (A == a && B == b) || (A == b && B == a);
    }

    [Serializable]
    public sealed partial class RealmState
    {
        public const int Session = 21600, Week = 604800;
        public static readonly int[] Sizes = {6, 36, 144, 324, 576};
        public static readonly string[] Nations = {"河冠", "赤岩", "雾港", "长原", "千桥会", "白塔院"};
        public static readonly string[] Goods = {"粮邑", "铜矿", "集市", "港埠", "林场", "海关"};
        public static readonly string[] Topics = {"旧桥开闸","矿城修路","白塔公证","粮市换约","外港复航","履约公示","千川议席"};
        public uint Seed;
        public long Time;
        public int Width, Player, Topic, Difficulty;
        // The server owns a single clock, resource map, territory graph and order queue.
        // The two human seats have separate controllable pawn lists and town inventories.
        public bool LinkedWorld;
        public int Peer;
        public List<WorldPawn> PeerPawns;
        [NonSerialized] public Action<AtlasOrder> Forward;
        public bool IsPeer(int side)=>LinkedWorld && side==Peer;
        public void StartLink()
        {
            if(!LivingWorld || AllAI || LinkedWorld || Time!=0 || !DirectControl)throw new InvalidOperationException();
            Peer=Player==0?1:0;
            PeerPawns=new List<WorldPawn>();
            LinkedWorld=true;
            SwapSeat();
            try
            {
                Local.Gathering=null;
                OpeningWorkAssigned=false;
                EnableDirectControl();
            }
            finally {SwapSeat();}
        }
        public void SwapSeat()
        {
            if(!LinkedWorld)throw new InvalidOperationException();
            Local.Town=Buildings;
            (Player,Peer)=(Peer,Player);
            (Pawns,PeerPawns)=(PeerPawns,Pawns);
            Buildings=Local.Town;
            Local.Town=new List<WorldBuilding>();
            (FoodShare,PeerShare)=(PeerShare,FoodShare);
            (Muster,PeerMuster)=(PeerMuster,Muster);
            (TrainingReserve,PeerReserve)=(PeerReserve,TrainingReserve);
            (AlertUntil,PeerAlert)=(PeerAlert,AlertUntil);
            (AlertCount,PeerCount)=(PeerCount,AlertCount);
        }
        public int[] PeerMuster=new int[Units.Length*MaxCommandGroups];
        public int PeerShare=DefaultFoodShare,PeerReserve=100,PeerCount;
        public long PeerAlert;
        public void CopyTerrain(RealmState other)
        {
            _openPlots=other._openPlots;
            // 省略的草木集合与障碍数据配套，同步副本缺少它会让建造校验空引用。
            land=other.land;buckets=other.buckets;omitted=other.omitted;removed=new HashSet<int>(ClearedProps);
            AttachLandscape(other.Landscape);
        }
        [Serializable]
        public sealed class AtlasOrder
        {
            public string Op,Kind;
            public bool AttackMove;
            public FieldTarget Objective;
            public int Id,A,B;
            public long Serial;
            public float X,Y;
            public float[] Route;
        }
        public void ReportOrder(string op,int id,int value=0,float x=0,float y=0)
        {
            Forward?.Invoke(new AtlasOrder{Op=op,Id=id,A=value,X=x,Y=y});
        }
        public void ReportGroup(WorldPawn pawn)
        {
            Forward?.Invoke(new AtlasOrder{Op="group",Id=pawn.Id,A=pawn.CommandGroup,B=pawn.Detached?1:0});
        }
        private string PeerBuildingOrder(AtlasOrder order)
        {
            var site=Buildings.Find(v=>v.Id==order.Id);
            if(site==null||!site.Ready||site.Health<=0)return "建筑不可用";
            int n=order.A,k=Array.IndexOf(Sites,site.Kind);
            bool school=k>=4&&k<=6;
            switch(order.Op)
            {
                case "repeat" when school && (n==0 || n>0&&Soldier(n-1)&&InTradition(Player,n-1)&&Facility[n-1]==k&&Local.Tier>=Unlock[n-1]):
                    site.RepeatUnitPlusOne=n;break;
                case "roster" when school && (uint)n<=MaxCommandGroups:site.RallyGroup=n;break;
                case "rally" when school && order.X>=0 && order.X<Width && order.Y>=0 && order.Y<WorldHeight:
                    site.RallyEnabled=n==1;site.RallyX=order.X;site.RallyY=order.Y;break;
                case "priority" when k==9 && (uint)n<=2:site.Priority=n;break;
                case "silent" when k==9:site.Silent=n==1;break;
                case "facing" when k==10 && (uint)n<360:site.Facing=n;break;
                case "shut" when k==8:site.Shut=n==1;break;
                case "reset" when k==11 && site.Spent && Local.Coins>=15:site.Spent=false;Local.Coins-=15;break;
                case "remove" when k>=1 && k<=11:if(k!=11)Local.Coins+=Price(site.Kind)/2;Buildings.Remove(site);break;
                case "repair" when (k==7||k==10) && site.Health<100 && Local.Coins>=8:site.Health=100;Local.Coins-=8;break;
                default:return "此操作不可用";
            }
            return "";
        }
        public string SubmitPeer(AtlasOrder order)
        {
            if(!LinkedWorld || Forward!=null || WatchWorld || Paused || order==null || !Powers[Peer].Active)
                return "当前不可操作";
            if(!Finite(order.X)||!Finite(order.Y)||order.Route?.Length>2048)return "无效路线";
            SwapSeat();
            try
            {
                int id=order.Id,a=order.A,b=order.B;
                switch(order.Op)
                {
                    case "move":
                        var pawn=Pawn(id);
                        if(pawn==null || a < -1 || a>=Cells.Count)return "目标不存在";
                        if(a>=0)
                        {
                            FieldPoint(a,out var tx,out var ty);
                            if(Math.Abs(tx-order.X)>18||Math.Abs(ty-order.Y)>18)return "请在目标附近交战";
                        }
                        return MarchPawn(id,order.X,order.Y,a,order.Route,order.AttackMove,order.Objective);
                    case "stop":return StopPawn(id);
                    case "gather":return AssignWorker(id,a,order.Route);
                    case "clear":return SendFarmerToClear(id,a,order.Route);
                    case "build":
                        if((uint)a>=Width || (uint)b>=WorldHeight || string.IsNullOrEmpty(order.Kind))return "无效地块";
                        return PlaceWorldBuilding(order.Kind,a,b,id);
                    case "cancel":return CancelWorldBuilding(id);
                    case "upgrade":return UpgradeTown(Player);
                    case "borough":return CommissionBorough(id);
                    case "levy":return RecruitGarrison(id,a);
                    case "road":case "relief":return ImproveDistrict(id,order.Op);
                    case "keep-reserve" when (uint)a<=1:return SetReserveProtection(a==1);
                    case "release":return ReleaseGarrison(id,a);
                    case "withdraw":return LeaveDistrict(id);
                    case "exchange" when (uint)a<=1:return SetBorderMarket(a==1);
                    case "train":return Enlist(Player,id,a,b);
                    case "reserve" when (uint)a<=500:TrainingReserve=a;return "";
                    case "resume-work" when id==0 && a==0 && b==0:EmployIdle();return "";
                    case "muster" when id>=1&&id<=MaxCommandGroups && (uint)a<=1:
                        if(Replenishing(id)!=(a==1))ToggleMuster(id);
                        return "";
                    case "patrol":
                        var scout=Pawn(id);
                        if(scout==null||scout.Kind!=WorldPawnKind.Army||scout.Order!=WorldPawnOrder.Move)return "巡逻路线不可用";
                        scout.Patrol=true;return "";
                    case "formation" when (uint)a<=8:
                        var rank=Pawn(id);
                        if(rank==null||rank.Kind!=WorldPawnKind.Army)return "阵型无效";
                        rank.Formation=a;return "";
                    case "group":
                        var member=Pawn(id);
                        if(member==null || member.Kind!=WorldPawnKind.Army || (uint)a>MaxCommandGroups)return "编队无效";
                        member.CommandGroup=a;member.Detached=a>0&&b!=0;return "";
                    case "untrain":
                        var item=Orders.Find(o=>o.Side==Player&&o.Facility==id&&o.Unit==a&&o.End==order.Serial);
                        if(item==null)return "该订单已结束";
                        CancelProduction(item);return "";
                    default:return PeerBuildingOrder(order);
                }
            }
            finally { SwapSeat(); }
        }
        public Era Era;
        public List<Province> Cells = new List<Province>();
        public List<RealmPower> Powers = new List<RealmPower>();
        public List<RealmJob> Jobs = new List<RealmJob>();
        public List<Treaty> Pacts = new List<Treaty>();
        public List<string> News = new List<string>();
        public List<string> History = new List<string>();
        public int FrontFrom = -1, FrontTo = -1, Defender = -1;
        public bool HasLegacyFront => FrontTo >= 0;
        public RealmPower Local => Powers[Player];
        public string Agenda => Topics[(int)(Time / 86400 % 7)];

        private int Roll(int i, int k, int n)
        {
            unchecked
            {
                uint value = Seed ^ ((uint)(i + 1) * 0x9e3779b1u) ^ ((uint)(k + 5) * 0x846ca68bu);
                value = (value ^ (value >> 16)) * 0x7feb352du;
                value = (value ^ (value >> 15)) * 0x846ca68bu;
                return (int)((value ^ (value >> 16)) % (uint)n);
            }
        }

        public static RealmState Create(uint seed, int size, int player, Era era, int count, int difficulty = 1)
        {
            if (Array.IndexOf(Sizes, size) < 0 || player < 0 || player > 3) throw new ArgumentException("无效全境设定");
            var realm = new RealmState {Seed = seed, Width = size == 6 ? 3 : (int)Math.Sqrt(size),
                Player = player, Era = era, Difficulty = difficulty};
            const string first = "云风岚沙霜雪金银赤青玉雁虎狼龙虎秋星松雨青盐铁江";
            const string last = "泽田岗岭山谷洲城港原川浦桥湾关滩坡泉渡崖海台湖河";
            for (int i = 0; i < size; i++)
            {
                int band = i % realm.Width / 3 + i / realm.Width / 3 * 10;
                realm.Cells.Add(new Province {Id=i, Garrison=2+realm.Roll(i,3,6), Good=realm.Roll(i,2,6),
                    Terrain=(MapKind)realm.Roll(realm.Roll(i,9,4)==0 ? i : band,1,12),
                    Name=$"{first[realm.Roll(i,6,first.Length)]}{last[realm.Roll(i,7,last.Length)]}·{i+1}"});
            }
            count = Math.Max(4, Math.Min(size - 1, count));
            // Reserve an adjacent free province, even on a six-region map
            // with five protected capitals. Other seats use a seeded shuffle.
            int start = realm.Roll(0,77,size);
            int near = start%realm.Width==realm.Width-1 ? start-1 : start+1;
            var seats = new List<int>();
            for (int i=0; i<size; i++) if(i!=start && i!=near) seats.Add(i);
            for (int i=seats.Count-1; i>0; i--)
            {
                int k=realm.Roll(i,48,i+1);
                int at=seats[i]; seats[i]=seats[k]; seats[k]=at;
            }
            seats.Insert(player,start);
            realm.Cells[near].Name="南田";
            for (int i=0; i<count; i++)
            {
                int at = seats[i];
                string name = i < Nations.Length ? Nations[i] : realm.Cells[at].Name + (i % 3 == 0 ? "国" : "盟");
                realm.AddPower(at, name, i >= 4 && i % 3 != 0);
            }
            realm.Topic = realm.Roll(0,50,size);
            realm.Observe();
            realm.Note("议会开幕，守住议题地区并参与建设。");
            return realm;
        }

        private void AddPower(int at, string name, bool minor)
        {
            name=AvailablePowerName(name);
            var cell = Cells[at];
            cell.Owner = Powers.Count;
            cell.Capital = true;
            cell.Garrison = minor ? 10 : 24;
            cell.Name = name + "城";
            Powers.Add(new RealmPower {Name=name, Minor=minor, Capital=at});
        }

        public void Note(string message)
        {
            if (News.Count >= 50) News.RemoveAt(0);
            long stamp=CalendarSeconds;
            News.Add($"{(LivingWorld?stamp/3600%24:stamp/3600)}时{stamp / 60 % 60:00}分  {message}");
        }

        public IEnumerable<int> Neighbors(int i)
        {
            if(Sandbox)
            {
                foreach(int j in Cells[i].Links) yield return j;
                yield break;
            }
            if (i % Width > 0) yield return i-1;
            if (i % Width < Width-1) yield return i+1;
            if (i >= Width) yield return i-Width;
            if (i+Width < Cells.Count) yield return i+Width;
        }

        public bool Adjacent(int a,int b) => Sandbox
            ? (uint)a<Cells.Count && Array.IndexOf(Cells[a].Links,b)>=0
            : Math.Abs(a%Width - b%Width) + Math.Abs(a/Width - b/Width) == 1;

        // UI invalidation only. Never serialize a frame counter in the simulation.
        [NonSerialized] private int _observed;
        public int ObservationVersion => _observed;

        // View-only data never travels in a player save. Keep Player valid for the atlas.
        [NonSerialized] public bool WatchWorld, AllAI;
        public struct WorldClash
        {
            public int Site, Side, Enemy, Sent, Defenders, Remaining, Owner;
            public long Tick;
        }
        [NonSerialized] public readonly List<WorldClash> Clashes = new List<WorldClash>();
        long MarchStart(RealmJob job) =>
            job.Kind=="aid" && job.Track==null ? job.Due-AidDuration(Cells[job.From],Cells[job.To]) :
                LivingWorld || job.LegStart>0 ? job.LegStart : job.Due-Leg(Cells[job.Next],job.Side);

        public float MarchProgress(RealmJob job,double clock)
        {
            if(job.ContactTime>0)return 1;
            long start=MarchStart(job);
            float time=(float)Math.Clamp((clock-start)/Math.Max(1,job.Due-start),0,1);
            return ActiveTerrain?.Progress(job.Track,time)??time;
        }

        public void Observe()
        {
            // A campaign is open information, including snapshots loaded with
            // old exploration flags. Keep the separate district rules intact.
            if (Sandbox)
            {
                foreach (var c in Cells) c.Visible = true;
            }
            else
            {
                foreach (var c in Cells) c.Visible = false;
                foreach (var job in Jobs)
                    if (job.Side == Player && job.Kind == "move")
                    {
                        Cells[job.At].Visible = true;
                        foreach (int i in Neighbors(job.At)) Cells[i].Visible = true;
                    }
                foreach (var c in Cells)
                {
                    if (c.Owner != Player) continue;
                    c.Visible = true;
                    foreach (int i in Neighbors(c.Id)) Cells[i].Visible = true;
                }
            }
            foreach (var c in Cells)
            {
                if (!c.Visible && c.LastOwner != Player) continue;
                c.Known = true;
                c.LastOwner = c.Owner;
                c.LastSite = c.Site;
                c.LastGarrison = c.Garrison;
                c.LastLevel = c.Level;
                c.LastRoad = c.Road;
                c.Seen = Time;
            }
            unchecked { _observed++; }
        }

        public Treaty Relation(int a,int b) => Pacts.Find(p=>p.Between(a,b));
        public bool Allied(int a,int b)
        {
            var p=Relation(a,b);
            return p!=null && p.Peace>Time && p.Transit>Time;
        }

        public string Sign(int other,string kind)
        {
            if(Paused) return Queue("pact",kind,other);
            if (other<0 || other>=Powers.Count || other==Player || !Powers[other].Active)
                return "当前不能与该势力签约";
            if(Sandbox && (!Local.Founded || !Powers[other].Founded)) return "双方建城后才可签约";
            var p=Relation(Player,other) ?? new Treaty{A=Player,B=other};
            if(kind=="war")
            {
                if(p.War>Time) return "已处于交战状态";
                p.Peace=p.Transit=p.Trade=p.Defense=0;
                p.War=Time+Session;
                if(!Pacts.Contains(p)) Pacts.Add(p);
                Note("向"+Powers[other].Name+"宣战 · 双边协定全部终止");
                return "";
            }
            if(p.War>Time) return "交战期间不能签约或调援";
            if(kind=="request" || kind=="aid") return TransferAid(other,p,kind=="request");
            if (Stewardship ? Local.Coins<10 : Local.Metal<10)
                return Stewardship?"签约需要 10 铜钱":"签约需要 10 金属";
            long until=Time+Session;
            switch(kind)
            {
                case "trade": p.Trade=until; break;
                case "peace": p.Peace=until; break;
                case "transit": p.Transit=until; break;
                case "defense":
                    if(!Allied(Player,other)) return "共同防御须先签订停战和通行协定";
                    p.Defense=Math.Min(p.Peace,p.Transit);
                    break;
                default: return "未知协定";
            }
            if(Stewardship)Local.Coins-=10;else Local.Metal-=10;
            if(!Pacts.Contains(p)) Pacts.Add(p);
            Note(kind=="defense" ? "与"+Powers[other].Name+"约定在联合期间共防" :
                $"与{Powers[other].Name}签约六小时" + (Allied(Player,other) ? "，双方已联合" : ""));
            CheckMilestones();
            return "";
        }

        public string Delegate(int policy)
        {
            if(Paused) return Queue("delegate","",policy);
            if(Sandbox && !Local.Founded) return "建城后才能委托管理";
            Local.Policy=policy;
            Local.Budget=policy==0 ? 0 : 180;
            Local.DelegateUntil=policy==0 ? 0 : Time+Session;
            Note(policy==0 ? "收回委托" : "已委托六小时");
            return "";
        }
    }
}
