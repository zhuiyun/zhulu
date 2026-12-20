using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed class RealmIntent
    {
        public string Action, Kind;
        public int At, To, Number;
    }

    public sealed partial class RealmState
    {
        public bool Paused;
        public List<RealmIntent> Pending = new List<RealmIntent>();
        private string Queue(string action,string kind,int at,int to=0,int number=0)
        {
            if(Pending.Count>=12) return "待执行指令已满，请撤回或继续";
            Pending.Add(new RealmIntent{Action=action,Kind=kind,At=at,To=to,Number=number});
            return "";
        }

        public void Pause(bool on)
        {
            Paused=on;
            if(on || Pending.Count==0) return;
            foreach(var order in Pending)
            {
                string error=order.Action switch
                {
                    "march" => March(order.At,order.To,order.Number),
                    "pact" => Sign(order.At,order.Kind),
                    "build" => Build(order.At,order.Kind),
                    "delegate" => Delegate(order.At),
                    _ => "无法识别"
                };
                if(error!="") Note("指令未执行 · "+error);
            }
            Pending.Clear();
            Observe();
        }

        public string Build(int at, string kind) => Paused ? Queue("build",kind,at) : BuildFor(Player, at, kind);

        private WorldStock ProjectCost(int side,string kind,double efficiency,out int seconds)
        {
            int food,metal;
            switch(kind)
            {
                case "relief": food=40; metal=5; seconds=30; break;
                case "road": food=60; metal=20; seconds=60; break;
                case "mine": food=80; metal=30; seconds=90; break;
                case "raise": food=(int)(30/efficiency); metal=(int)(5/efficiency); seconds=45; break;
                case "project": food=60; metal=15; seconds=120; break;
                default: seconds=0; return default;
            }
            seconds=(int)(seconds/efficiency);
            if(!Sandbox)return new WorldStock(food,0,metal);
            return Empire ? new WorldStock(food,0,0,0,metal) : Quote(Powers[side],kind,food,metal);
        }

        private string BuildFor(int side,int at,string kind,int garrison=-1,bool delegated=false)
        {
            if(at<0 || at>=Cells.Count || Cells[at].Owner!=side || at==FrontTo)return "请选择己方地区";
            if(Jobs.Exists(j=>j.To==at && j.Kind!="move" && j.Kind!="aid"))return "本地正在施工";
            var f=Powers[side];
            if(Sandbox && !f.Founded)return "请先采集资源，选择空地建城";
            if(kind=="relief" && Cells[at].CrisisUntil<=Time)return "该地区当前没有灾情";
            if(kind=="road" && Cells[at].Road)return "已有道路";
            if(kind=="mine" && Cells[at].Level>=2)return "矿场已升级";
            if(kind=="raise" && Empire)return "请在军营选择兵种";
            if(kind=="project" && (f.Project || Jobs.Exists(j=>j.Side==side && j.Kind==kind)))return "本时段已参与共建";
            var cost=ProjectCost(side,kind,SupplyEfficiency(side,garrison),out int seconds);
            if(seconds==0)return "未知项目";
            // 委托按实际消耗的粮食及代粮铜钱计费，保留至少 80 粮。
            int charge=cost.Food+(Empire?0:cost.Coins);
            if(delegated && (f.Budget<charge || f.Food-cost.Food<80))return "委托预算或预留粮食不足";
            if(f.Food<cost.Food || f.Metal<cost.Iron || f.Coins<cost.Coins)
                return Sandbox ? "库存不足，需要 "+cost.Text() : "库存不足";
            f.Food-=cost.Food; f.Metal-=cost.Iron; f.Wood-=cost.Wood;
            f.Horses-=cost.Horses; f.Coins-=cost.Coins; f.Plans-=cost.Plans;
            if(delegated)f.Budget-=charge;
            Jobs.Add(new RealmJob{Side=side, To=at, Kind=kind, Due=Time+seconds});
            return "";
        }

        private bool Protected(int side,Province c) =>
            c.Id==FrontTo || (c.Owner!=side && ((!Empire&&c.Capital) || (Sandbox && c.Site==WorldSite.Clearing && !c.Capital)
                || Relation(side,c.Owner)?.Peace>Time));

        static readonly int[] TravelSeconds = {128,164,115,174,152,142,159,133,130,126,110,188};

        private int Leg(Province c,int side)
        {
            if (side==Player && !c.Visible) return Sandbox ? 100 : 150;
            int travel=TravelSeconds[(int)c.Terrain];
            if (c.Crisis==2 && c.CrisisUntil>Time) travel=travel*3/2;
            if(c.Road) travel=travel*(Era==Era.Industry ? 45 : 68)/100;
            if(Relation(side,c.Owner)?.Transit>Time) travel=travel*7/10;
            if(!Sandbox)return travel;
            return Empire ? Math.Max(1,(travel*2+8)/9) : (travel*2+2)/3;
        }

        // Use public geography only when plotting a route into the fog.
        private int Next(int side,int from,int to)
        {
            // Leg costs depend on the destination. A direct link is always optimal.
            if (Adjacent(from,to)) return to;
            var next=new int[Cells.Count];
            Array.Fill(next,-1);
            var distance=new int[Cells.Count];
            Array.Fill(distance,int.MaxValue);
            var queue=new SortedSet<(int Seconds,int Id)>();
            queue.Add((0,from));
            distance[from]=0;
            next[from]=from;
            while(queue.Count!=0)
            {
                var first=queue.Min;
                queue.Remove(first);
                int at=first.Id;
                if(at==to) return next[at];
                foreach(int i in Neighbors(at))
                {
                    if (i==FrontTo || distance[i]<=first.Seconds) continue;
                    var c=Cells[i];
                    if (Sandbox && i!=to && c.Owner!=side && !(Relation(side,c.Owner)?.Transit>Time)) continue;
                    if (i!=to && (side!=Player || c.Visible) && c.Owner!=-1 && c.Owner!=side
                        && !(Relation(side,c.Owner)?.Transit>Time)) continue;
                    int eta=first.Seconds+Leg(c,side);
                    if(eta>=distance[i]) continue;
                    if(distance[i]!=int.MaxValue) queue.Remove((distance[i],i));
                    distance[i]=eta;
                    next[i]=at==from ? i : next[at];
                    queue.Add((eta,i));
                }
            }
            return -1;
        }

        public string March(int from,int to,int count) => Paused ? Queue("march","",from,to,count) : Dispatch(Player,from,to,count,false);
        private string Dispatch(int side,int from,int to,int count,bool front)
        {
            if (from<0 || to<0 || from>=Cells.Count || to>=Cells.Count || from==to || Cells[from].Owner!=side)
                return "请选择出发地和目的地";
            if(Sandbox && !Powers[side].Founded) return "建城后才能出兵";
            var dest=Cells[to];
            if(Sandbox && dest.Visible && dest.Site==WorldSite.Clearing && !dest.Capital && dest.Owner!=side)
                return "空地没有驻军，不能作为进攻目标";
            if(count<1 || count>=Cells[from].Garrison) return "出发地至少留守一队";
            if ((side!=Player || dest.Visible) && Protected(side,dest)) return "首府、停战区或接管区不可进军";
            if (front && (InBattle || !Adjacent(from,to) || dest.Owner==Player || !dest.Visible
                || Jobs.Exists(j=>j.To==to))) return "接管需要相邻且无在途任务的敌方或中立地区";
            int first=Next(side,from,to);
            if (first<0) return "道路不通，请先签署通行协定";
            var column=new RealmJob{Side=side, From=from, At=from, Next=first, To=to,
                Number=count, Kind="move", LegStart=Time, Due=Time+Leg(Cells[first],side)};
            if(!front&&!FieldRoute(column))return "目标暂时没有通路";
            if(LivingWorld&&!front)column.Units=Depart(Cells[from],count);
            Cells[from].Garrison-=count;
            if (front)
            {
                ReinforceBorder(dest,side,count);
                FrontFrom=from; FrontTo=to; Defender=dest.Owner;
                Attackers=count; Defenders=dest.Garrison;
                AttackWeight=count*4; DefenseWeight=Defenders*4;
                dest.Garrison=0;
                Observe();
            }
            else Jobs.Add(column);
            return "";
        }

        public string TakeOver(int from,int to,int count,out MatchConfig config)
        {
            config=null;
            if(Paused) return "请先继续全境，再接管前线";
            string issue=Dispatch(Player,from,to,count,true);
            if(issue!="") return issue;
            config=new MatchConfig {
                Front=true, NeutralSite=WorldNeutrals.Token(Sandbox,Cells[to]), FrontAttack=Attackers, FrontDefense=Defenders, AiMask=2,
                Factions=new[]{Local.Name,Defender<0 ? "地方守军" : Powers[Defender].Name},
                Difficulty=Difficulty, Map=Cells[to].Terrain, Era=Era, Mode=MatchMode.Base,
                Seed=unchecked(Seed ^ (uint)(Time+to*17))
            };
            return "";
        }

        public void UpdateFront(SimState state)
        {
            if (!InBattle || state?.Config.Front!=true) return;
            Attackers=state.Units.FindAll(u=>u.Side==0 && u.Hp>0).Count;
            Defenders=state.Units.FindAll(u=>u.Side==1 && u.Hp>0).Count;
            AttackWeight=FordEconomySim.TotalUpkeepPerMinute(state,0);
            DefenseWeight=FordEconomySim.TotalUpkeepPerMinute(state,1);
        }

        public void ResolveFront(SimState state,bool withdraw)
        {
            if (!InBattle || state?.Config.Front!=true || (!withdraw && state.Winner==-2)) return;
            UpdateFront(state);
            var c=Cells[FrontTo];
            int destination=FrontTo;
            if(!withdraw && state.Winner==0 && Attackers>0)
            {
                if (Defender>=0) Return(Defender,FrontTo,Defenders,true);
                c.Owner=Player;
                c.Garrison=Attackers;
                if(Sandbox) OnWorldCaptured(c,Defender,Player);
                Note("进驻"+c.Name);
            }
            else
            {
                destination=Return(Player,FrontFrom,Attackers,false);
                c.Garrison=Defenders;
                Note("撤回 "+Attackers+" 队，前线结算完毕");
            }
            FrontFrom=FrontTo=Defender=-1;
            int firstNewPawn=NextPawnId;
            SyncWorldArmies();
            RestoreFrontGroups(state,destination,firstNewPawn);
            Attackers=Defenders=AttackWeight=DefenseWeight=0;
            Observe();
            CheckMilestones();
        }

        private int Return(int side,int at,int number,bool capital)
        {
            int home=capital || Cells[at].Owner!=side ? Powers[side].Capital : at;
            Cells[home].Garrison+=number;
            return home;
        }

        private void Finish(RealmJob job)
        {
            if(Empire&&!Powers[job.Side].Active)return;
            var cell=Cells[job.To];
            int a=job.Side;
            if(job.Kind=="borough" || job.Kind=="levy")
            {
                if(cell.Owner!=a || cell.Capital)return;
                if(job.Kind=="borough")
                {
                    if(cell.Borough<3)cell.Borough++;
                    if(cell.Site==WorldSite.Village)cell.Site=WorldSite.City;
                    if(WatchWorld||a==Player)Note(Powers[a].Name+" · "+cell.Name+"分城 "+cell.Borough+" 级");
                }
                else if(cell.Borough>0)
                {
                    FitRoster(cell);
                    cell.Roster.Add(job.Unit);
                    cell.Garrison++;
                    Powers[a].Drilled[job.Unit]++;
                }
                return;
            }
            if(job.Kind=="deploy")
            {
                if(job.Track==null||job.Track.Length<4)
                    MusterAtDoor(new Production{Side=a,Unit=job.Unit,Facility=job.Facility},Powers[a]);
                else if(cell.Owner==a)
                {
                    FitRoster(cell);cell.Roster.Add(job.Unit);cell.Garrison++;
                }
                return;
            }
            if (job.Kind=="aid")
            {
                int receiver=cell.Owner;
                if(receiver>=0 && receiver!=a && Powers[receiver].Active && Allied(a,receiver) && job.To!=FrontTo)
                {
                    cell.Garrison+=job.Number;
                    Note(Powers[receiver].Name+"收到盟军 "+job.Number+" 队");
                }
                else
                {
                    Return(a,job.From,job.Number,false);
                    Note("联合已终止，援军返回首府");
                }
                return;
            }
            if (job.Kind!="move")
            {
                if(cell.Owner!=a) { if(a==Player) Note("地区已易主，工程中止"); return; }
                if(job.Kind=="relief") { cell.Crisis=0; cell.CrisisUntil=0; }
                if(job.Kind=="raise") cell.Garrison+=2;
                if(job.Kind=="mine") cell.Level=2;
                if(job.Kind=="road") cell.Road=true;
                if(job.Kind=="project") Powers[a].Project=true;
                if(a==Player) Note(cell.Name+" · 项目完成");
                return;
            }
            var step=Cells[job.Next];
            if (step.Id!=job.To)
            {
                if (step.Id!=FrontTo && ((!Sandbox && step.Owner<0) || step.Owner==a || Relation(a,step.Owner)?.Transit>Time))
                {
                    job.At=step.Id;
                    int n=Next(a,job.At,job.To);
                    if(n>=0 && ++job.Legs<=Cells.Count)
                    {
                        job.Next=n;
                        job.LegStart=Time;
                        job.Due=Time+Leg(Cells[n],a);
                        if(FieldRoute(job)){Jobs.Add(job);return;}
                    }
                }
                Return(a,job.From,job.Number,false);
                if(a==Player) Note("通行受阻，部队已返回");
                return;
            }
            if (Protected(a,cell)) { Return(a,job.From,job.Number,false); return; }
            bool report=a==Player || cell.Owner==Player;
            if(job.ContactTime==0)ReinforceBorder(cell,a,job.Number);
            int enemy=cell.Owner, defense=cell.Garrison;
            if((LivingWorld || Empire && DirectControl) && enemy!=a && defense>0)
            {
                if(job.ContactTime==0 || job.Engaged!=enemy)
                {
                    job.InitialForce=job.Number;job.InitialDefense=defense;
                    job.Engaged=enemy;job.ContactTime=Time;
                    if(enemy>=0 && cell.Id==Powers[enemy].Capital)job.Number=Repel(enemy,a,job.Number,job);
                }
                // One exchange every two simulated seconds. Both sides lose real
                // troops and any relief arriving before the next volley still counts.
                if(job.Number>0)
                {
                    int loss=Math.Min(Math.Min(job.Number,cell.Garrison),Math.Max(1,(job.Number+cell.Garrison)/12));
                    job.Number-=loss;cell.Garrison-=loss;
                    if(job.Number>0 && cell.Garrison>0)
                    {
                        job.Due=Time+2;Jobs.Add(job);return;
                    }
                }
            }
            else if(!LivingWorld&&Empire&&a!=enemy&&enemy>=0&&cell.Id==Powers[enemy].Capital)
                job.Number=Repel(enemy,a,job.Number);
            if (cell.Owner==a)
            {
                if(LivingWorld)Receive(cell,job,job.Number);
                else cell.Garrison+=job.Number;
            }
            else if(job.Number>cell.Garrison)
            {
                int survivors=job.Number-cell.Garrison;
                int previous=cell.Owner;
                cell.Owner=a;
                if(LivingWorld){cell.Garrison=0;Receive(cell,job,survivors);}
                else cell.Garrison=survivors;
                if(Sandbox) OnWorldCaptured(cell,previous,a);
            }
            else cell.Garrison-=job.Number;
            bool guestWon=IsPeer(a) && cell.Owner==a && job.FieldGroups!=null;
            if(guestWon)SwapSeat();
            try {
            if(cell.Owner==Player && a==Player && job.FieldGroups!=null && DirectControl)
            {
                int first=NextPawnId;
                SyncWorldArmies();
                int index=0;
                foreach(var pawn in Pawns)
                {
                    if(pawn.Id<first || pawn.Site!=cell.Id || pawn.Kind!=WorldPawnKind.Army)continue;
                    if(index>=job.FieldGroups.Length)break;
                    int group=job.FieldGroups[index];
                    pawn.Troop=MarchKind(job,index++);
                    pawn.CommandGroup=Math.Abs(group);
                    pawn.Detached=group<0;
                }
            }
            } finally {if(guestWon)SwapSeat();}
            if((WatchWorld || DirectControl && (a==Player || enemy==Player)) && enemy!=a && defense>0)
            {
                if(Clashes.Count>=64) Clashes.RemoveAt(0);
                Clashes.Add(new WorldClash { Site=cell.Id, Side=a, Enemy=enemy, Sent=job.ContactTime>0?job.InitialForce:job.Number,
                    Defenders=job.ContactTime>0?job.InitialDefense:defense, Remaining=cell.Garrison, Owner=cell.Owner, Tick=Time });
            }
            if(report)
            {
                Note(cell.Name+" · 调动结束，驻军 "+cell.Garrison);
                CheckMilestones();
            }
        }
    }
}
