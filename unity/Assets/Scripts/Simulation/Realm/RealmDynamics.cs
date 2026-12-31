using System;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public const int TerritoryVictory = 1, LeagueVictory = 2, CouncilVictory = 4, ProsperityVictory = 8;
        public int Victories;
        public static readonly string[] CrisisNames = {"", "旱灾", "洪灾", "山火"};

        // The military goal excludes protected capitals. It remains reachable even
        // on the introductory six-province board with five separate rulers.
        public int MilitaryGoal()
        {
            int available=0;
            foreach(var c in Cells) if(!c.Capital && (!Sandbox || c.Site!=WorldSite.Clearing)) available++;
            return Math.Max(2,1+(available*2+2)/3);
        }

        public int DistrictsHeld()
        {
            int count=0;
            foreach(var c in Cells) if(c.Owner==Player) count++;
            return count;
        }

        public int TradeAllies()
        {
            int count=0;
            foreach(var pact in Pacts)
                if((pact.A==Player || pact.B==Player) && pact.Trade>Time &&
                    pact.Peace>Time && pact.Transit>Time) count++;
            return count;
        }

        void Award(int code,string title)
        {
            if((Victories & code)!=0) return;
            Victories|=code;
            Note("达成胜利 · "+title+" · 仍可继续征战");
        }

        void CheckMilestones()
        {
            if((Victories & TerritoryVictory)==0 && DistrictsHeld()>=MilitaryGoal())
                Award(TerritoryVictory,"雄踞九州");
            if((Victories & LeagueVictory)==0 && TradeAllies()>=2)
                Award(LeagueVictory,"诸侯盟主");
            if(Local.Food>=3000 && (Empire?Local.Coins:Local.Metal)>=1200 && Local.RationCarry<100 && (!Stewardship||Local.BackPay<100))
                Award(ProsperityVictory,"仓廪丰实");
        }

        int AidDuration(Province origin,Province dest)
        {
            int distance=Sandbox ? (Math.Abs(origin.X-dest.X)+Math.Abs(origin.Y-dest.Y))/50 :
                Math.Abs(origin.Id%Width-dest.Id%Width)+Math.Abs(origin.Id/Width-dest.Id/Width);
            return 90+distance*12;
        }

        // Reinforcements are real troops in transit. They consume rations from
        // the sender until they arrive and cannot be duplicated by re-signing.
        string TransferAid(int other,Treaty pact,bool request)
        {
            if(!Allied(Player,other)) return "联合后可调援";
            if(pact.ReliefReady>Time) return "双方援军仍在整备";
            int from=request ? other : Player, to=request ? Player : other;
            var origin=Cells[Powers[from].Capital];
            var dest=Cells[Powers[to].Capital];
            if(origin.Owner!=from || dest.Owner!=to || origin.Garrison<6) return "首府至少需六队驻军才能调援";
            if(request && (Stewardship?Local.Coins:Local.Metal)<15) return Stewardship?"请援需 15 铜钱":"请援需 15 金属";
            int seconds=AidDuration(origin,dest);
            var task=new RealmJob{Kind="aid",Side=from,From=origin.Id,At=origin.Id,To=dest.Id,
                Next=dest.Id,LegStart=Time,Due=Time+seconds,Number=4};
            // Preview the same four units as Depart before committing anything.
            // The pact must last through the actual detour as well.
            if(LivingWorld)
            {
                task.Units=new int[4];
                if(origin.RosterOwner==origin.Owner && origin.Roster!=null)
                    for(int i=0;i<4;i++)
                    {
                        int index=origin.Garrison-4+i;
                        if(index<origin.Roster.Count)task.Units[i]=origin.Roster[index];
                    }
                if(!FieldRoute(task))return "援军暂无可通行路线";
                task.Due=Math.Max(Time+seconds,task.Due);
                seconds=(int)(task.Due-Time);
            }
            if(pact.Peace<=task.Due || pact.Transit<=task.Due) return "联合即将届满，请先续约";
            if(request && Stewardship){Local.Coins-=15;Powers[other].Coins+=15;}
            else if(request) { Local.Metal-=15; Powers[other].Metal+=15; }
            if(LivingWorld)task.Units=Depart(origin,4);
            origin.Garrison-=4;
            pact.ReliefReady=Time+3600;
            Jobs.Add(task);
            Note(Powers[from].Name+"援军四队出发，约 "+((seconds+59)/60)+" 分钟抵达");
            return "";
        }

        // Only a signed defense pact permits withdrawing a neighbour's troops.
        // Reserve defenders leave at least two teams at home. The same rule
        // applies to all armies arriving at a contested site.
        Province BorderGuard(Province cell,int attacker)
        {
            if(cell.Owner<0 || cell.Owner==attacker) return null;
            foreach(int id in Neighbors(cell.Id))
            {
                var donor=Cells[id];
                int side=donor.Owner;
                if(side<0 || side==attacker || side==cell.Owner || donor.Garrison<=2) continue;
                var pact=Relation(cell.Owner,side);
                if(pact==null || pact.Defense<=Time || pact.GuardReady>Time ||
                    !Allied(cell.Owner,side) || Relation(side,attacker)?.Peace>Time) continue;
                return donor;
            }
            return null;
        }

        void ReinforceBorder(Province cell,int attacker,int incoming)
        {
            if(incoming<cell.Garrison) return;
            var donor=BorderGuard(cell,attacker);
            if(donor!=null)
            {
                int side=donor.Owner;
                var pact=Relation(cell.Owner,side);
                int count=Math.Min(4,Math.Min(donor.Garrison-2,incoming-cell.Garrison+1));
                if(LivingWorld)Receive(cell,new RealmJob{Units=Depart(donor,count)},count);
                else cell.Garrison+=count;
                donor.Garrison-=count;
                pact.GuardReady=Time+900;
                if(Player==cell.Owner || Player==side || Player==attacker)
                    Note(Powers[side].Name+"履行共防，支援"+cell.Name+" "+count+" 队");
            }
        }

        void DailyChanges()
        {
            int day=(int)(Time/86400);
            int[] districts=new int[Powers.Count];
            foreach(var c in Cells) if(c.Owner>=0) districts[c.Owner]++;
            for(int i=0;i<Powers.Count;i++)
            {
                var power=Powers[i];
                if(!power.Active || (Sandbox && !power.Founded) || i==Player) continue;
                power.IsolatedDays=districts[i]==1 ? power.IsolatedDays+1 : 0;
                if(power.Minor && districts[i]>=4)
                {
                    power.Minor=false;
                    Note(power.Name+"据有四郡，晋为大国");
                }
                else if(!power.Minor && power.IsolatedDays>=2 && power.Capital!=Topic)
                {
                    power.Minor=true;
                    Note(power.Name+"孤城两日，降为自治领");
                }
            }
            // Choose eligible regions deterministically without disclosing hidden
            // garrisons or a remote disaster through news or the atlas.
            int start=Roll(day,701,Cells.Count);
            int remaining=Math.Max(1,Cells.Count/72);
            for(int j=0;j<Cells.Count && remaining>0;j++)
            {
                var c=Cells[(j+start)%Cells.Count];
                if(c.Owner<0 || (Sandbox && !Powers[c.Owner].Founded) || c.CrisisUntil>Time || Jobs.Exists(x=>x.To==c.Id && x.Kind=="relief"))
                    continue;
                c.Crisis=1+Roll(c.Id,day+443,3);
                c.CrisisUntil=Time+10800;
                remaining--;
                if(c.Owner==Player || c.Visible)
                    Note(c.Name+"发生"+CrisisNames[c.Crisis]+"，三小时内可赈灾");
                if(c.Owner!=Player && Powers[c.Owner].Food>180 && Roll(day,c.Id,3)!=0)
                    BuildFor(c.Owner,c.Id,"relief");
            }

            // Nearby AI states can sign a one-day border alliance. Add at most
            // one per block of provinces per day to keep diplomacy local.
            int wanted=Math.Max(1,Cells.Count/72);
            for(int j=0;j<Cells.Count && wanted>0;j++)
            {
                var c=Cells[(j+start)%Cells.Count];
                int a=c.Owner;
                if(a<0 || (Sandbox && !Powers[a].Founded) || (Stewardship ? !ComputerSeat(a):a==Player) || (Stewardship?Powers[a].Coins:Powers[a].Metal)<10) continue;
                foreach(int id in Neighbors(c.Id))
                {
                    int b=Cells[id].Owner;
                    if(b<0 || (Sandbox && !Powers[b].Founded) || b==a || (Stewardship ? !ComputerSeat(b):b==Player) || (Stewardship?Powers[b].Coins:Powers[b].Metal)<10 || Relation(a,b)!=null) continue;
                    long expiry=Time+86400;
                    if(Stewardship){Powers[a].Coins-=10;Powers[b].Coins-=10;}
                    else {Powers[a].Metal-=10;Powers[b].Metal-=10;}
                    Pacts.Add(new Treaty { A=a,B=b,Trade=expiry,Peace=expiry,Transit=expiry,Defense=expiry });
                    if(c.Visible || Cells[id].Visible) Note(Powers[a].Name+"与"+Powers[b].Name+"结盟");
                    wanted--;
                    break;
                }
            }
        }
    }
}
