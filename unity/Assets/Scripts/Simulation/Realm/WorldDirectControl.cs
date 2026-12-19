using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public enum WorldPawnKind { Farmer, Scout, Army }
    public enum WorldPawnOrder { Idle, Move, Gather, Found, Attack, Build }

    [Serializable]
    public sealed class WorldPawn
    {
        public int Id, Worker = -1, Site = -1, TargetSite = -1, Soldiers;
        // 0 is unassigned, including saves made before persistent army cards.
        public int CommandGroup;
        public bool Detached;
        public string Troop;
        public WorldPawnKind Kind;
        public WorldPawnOrder Order;
        public float X, Y, FromX, FromY, ToX, ToY;
        public long Started, Arrives;
        public bool Patrol;
        public float[] Route;
        public float RouteLength;
    }

    public sealed partial class RealmState
    {
        public bool DirectControl;
        public List<WorldPawn> Pawns = new List<WorldPawn>();
        public int NextPawnId;

        public WorldPawn Pawn(int id) => Pawns?.Find(p => p.Id == id);
        public int PawnSoldiers(WorldPawn p) => p == null || p.Kind != WorldPawnKind.Army ? 0 :
            p.Soldiers > 0 ? p.Soldiers : (uint)p.Site < Cells.Count && Cells[p.Site].Owner == Player
                ? Math.Min(1, Math.Max(0, Cells[p.Site].Garrison - 1)) : 0;

        public int Population
        {
            get
            {
                int n = Local.Workers + Local.Scouts;
                foreach (var c in Cells) if (c.Owner == Player) n += c.Garrison;
                foreach (var j in Jobs) if (j.Side == Player && (j.Kind == "move" || j.Kind == "aid" || j.Kind == "deploy")) n += j.Number;
                if (Pawns != null) foreach (var p in Pawns) n += p.Soldiers;
                if (InBattle) n += Attackers;
                return n;
            }
        }

        public void EnableDirectControl()
        {
            if (!Sandbox) throw new InvalidOperationException("分区存档不能转换为三维地图");
            DirectControl = true;
            Pawns ??= new List<WorldPawn>();
            Buildings ??= new List<WorldBuilding>();
            foreach(var b in Buildings)
            {
                if(b.Ready || b.Automatic || IsClearing(b.Kind)) continue;
                var builder=Pawn(b.Worker);
                if(builder?.Order==WorldPawnOrder.Build) StopPawnMotion(builder);
                b.Worker=-1; b.Automatic=true;
            }
            var home = Cells[Local.Capital];
            float s = SiteRadius / 8f;
            for (int i = 0; i < (Empire?Local.Workers:Math.Min(4, Local.Workers)); i++)
            {
                if (Pawns.Exists(p => p.Kind == WorldPawnKind.Farmer && p.Worker == i)) continue;
                var p = AddPawn(WorldPawnKind.Farmer, home.Id, Local.HomeX + (i % 2 == 0 ? -4 : 4) * s,
                    Local.HomeY + (HasCampaignPlots ? 11.75f+i/2*1.5f : (Local.Founded ? 9 : 5)*s+i/2*5*s));
                p.Worker = i;
                int task = WorkerResource(i);
                if (task >= 0) AssignWorker(i, task);
            }
            if (Local.Scouts > 0 && !Pawns.Exists(p => p.Kind == WorldPawnKind.Scout))
                AddPawn(WorldPawnKind.Scout, home.Id, Local.HomeX + 8 * s, Local.HomeY+(HasCampaignPlots?11.75f:0));
            SyncWorldArmies();
            StartOpeningWork();
            // Migrate old fogged saves without retiming a current save on load.
            if (Cells.Exists(c => !c.Known || !c.Visible)) Observe();
        }

        WorldPawn AddPawn(WorldPawnKind kind, int site, float x, float y)
        {
            // A long garrison formation may extend past the last row of a border town.
            x=Math.Clamp(x,0,Width-.01f); y=Math.Clamp(y,0,WorldHeight-.01f);
            var p = new WorldPawn { Id = NextPawnId++, Kind = kind, Site = site,
                X = x, Y = y, FromX = x, FromY = y, ToX = x, ToY = y };
            Pawns.Add(p);
            return p;
        }

        void SyncWorldArmies()
        {
            if (!DirectControl) return;
            Pawns.RemoveAll(p => p.Kind == WorldPawnKind.Army && p.Soldiers == 0 &&
                ((uint)p.Site >= Cells.Count || Cells[p.Site].Owner != Player || Cells[p.Site].Garrison <= 1));
            foreach (var c in Cells)
            {
                if (c.Owner != Player || c.Garrison <= 1 || c.Id == FrontTo) continue;
                int wanted=c.Garrison-1;
                var idle=Pawns.FindAll(p=>p.Kind==WorldPawnKind.Army && p.Site==c.Id && p.Soldiers==0);
                for (int i=idle.Count-1;i>=wanted;i--) Pawns.Remove(idle[i]);
                float x=c.Capital?Local.HomeX:c.X, y=c.Capital?Local.HomeY:c.Y, s=SiteRadius/8f;
                for (int i=idle.Count;i<wanted;i++)
                {
                    if(HasCampaignPlots && c.Id==Local.Capital && Local.Founded)
                        AddPawn(WorldPawnKind.Army,c.Id,x+(i%5-2)*.86f,y+11.05f+i/5*.86f);
                    else AddPawn(WorldPawnKind.Army,c.Id,x+(8+(i%4)*2.3f)*s,y+(8+(i/4)*2.5f)*s);
                }
            }
        }

        public void PawnPosition(WorldPawn p, double clock, out float x, out float y)
        {
            float t = p.Arrives <= p.Started ? 1 : (float)Math.Max(0, Math.Min(1,
                (clock - p.Started) / (p.Arrives - p.Started)));
            if (p.Route?.Length>=4 && p.RouteLength>0)
            {
                float distance=t*p.RouteLength;
                for (int i=2;i<p.Route.Length;i+=2)
                {
                    float dx=p.Route[i]-p.Route[i-2],dy=p.Route[i+1]-p.Route[i-1];
                    float length=(float)Math.Sqrt(dx*dx+dy*dy);
                    if (distance<=length || i==p.Route.Length-2)
                    {float u=length<=0?1:Math.Min(1,distance/length);x=p.Route[i-2]+dx*u;y=p.Route[i-1]+dy*u;return;}
                    distance-=length;
                }
            }
            x = p.FromX + (p.ToX - p.FromX) * t;
            y = p.FromY + (p.ToY - p.FromY) * t;
        }

        void StopPawnMotion(WorldPawn p)
        {
            PawnPosition(p, Time, out p.X, out p.Y);
            p.Patrol=false; p.Route=null; p.RouteLength=0;
            p.FromX = p.ToX = p.X; p.FromY = p.ToY = p.Y;
            p.Started = p.Arrives = Time; p.Order = WorldPawnOrder.Idle; p.TargetSite = -1;
        }

        void SendPawn(WorldPawn p, float x, float y, WorldPawnOrder order, int site = -1)
        {
            PawnPosition(p, Time, out p.X, out p.Y);
            p.Patrol=false; p.Route=null; p.RouteLength=0;
            CapitalApproach(ref x,ref y);
            p.FromX = p.X; p.FromY = p.Y; p.ToX = x; p.ToY = y;
            p.Started = Time;
            double speed = PawnSpeed(p);
            double dx = x - p.X, dy = y - p.Y;
            p.Arrives = Time + Math.Max(1, (long)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / speed));
            p.Order = order; p.TargetSite = site;
            RouteAroundCapital(p);
        }

        double PawnSpeed(WorldPawn p)
        {
            double pace = p.Kind == WorldPawnKind.Scout ? 5 : p.Kind == WorldPawnKind.Farmer ? 3 : 2.5;
            if(Empire&&p.Troop=="cavalry")pace=4.5;
            if(Empire&&(p.Troop=="breaker"||p.Troop=="ram"))pace=1.65;
            return pace * TravelFactor * (Empire ? 4.5 : 1.5) * WorldUnit * (Width == CampaignWidth ? 1.5 : 1.0);
        }

        public string MovePawn(int id, float x, float y, int target = -1)
        {
            var p = Pawn(id);
            if (!DirectControl || p == null) return "请先点选己方单位";
            if (Paused || InBattle) return "请先继续游戏";
            if (!Finite(x) || !Finite(y) || x < 0 || x >= Width || y < 0 || y >= WorldHeight) return "请点地图内的地面";
            if (p.Kind == WorldPawnKind.Farmer) { CancelWorldConstruction(p.Id); AssignWorker(p.Worker, -1); }
            if (p.Kind == WorldPawnKind.Army)
            {
                if (target >= 0)
                {
                    if ((uint)target >= Cells.Count || !Cells[target].Visible) return "请先派斥候探索";
                    if (Cells[target].Owner != Player && Protected(Player, Cells[target])) return "此处当前不能交战";
                }
                if (p.Soldiers == 0)
                {
                    int count = PawnSoldiers(p);
                    if (count <= 0) return "没有可移动的军队";
                    Cells[p.Site].Garrison -= count; p.Soldiers = count;
                }
            }
            bool attack = p.Kind == WorldPawnKind.Army && target >= 0 && Cells[target].Owner != Player;
            Forward?.Invoke(new AtlasOrder{Op="move",Id=id,A=target,X=x,Y=y});
            SendPawn(p, x, y, attack ? WorldPawnOrder.Attack : WorldPawnOrder.Move, target);
            Observe();
            return "";
        }

        public string StopPawn(int id)
        {
            var p = Pawn(id);
            if (p == null) return "请选择单位";
            if (p.Kind == WorldPawnKind.Farmer) { CancelWorldConstruction(p.Id); AssignWorker(p.Worker, -1); }
            Forward?.Invoke(new AtlasOrder{Op="stop",Id=id});
            StopPawnMotion(p);
            return "";
        }

        public string FoundWithPawn(int id, int x, int y)
        {
            var p = Pawn(id);
            if (p == null || p.Kind != WorldPawnKind.Farmer) return "请先点选农民";
            string error = CanFound(x, y);
            if (error != "") return error;
            if (Pawns.Exists(q => q.Order == WorldPawnOrder.Found)) return "已有农民前往建城";
            AssignWorker(p.Worker, -1);
            SendPawn(p, x, y, WorldPawnOrder.Found);
            return "";
        }

        // A straggler only holds up the army marching to the same target.
        public WorldPawn ReadyPawnBattle()
        {
            if (!DirectControl || Paused || InBattle) return null;
            HashSet<int> waiting=null;
            foreach (var p in Pawns)
                if (p.Order==WorldPawnOrder.Attack && p.Arrives>Time)
                    (waiting??=new HashSet<int>()).Add(p.TargetSite);
            foreach (var p in Pawns)
                if (p.Order==WorldPawnOrder.Attack && p.Soldiers>0 && waiting?.Contains(p.TargetSite)!=true)
                    return p;
            return null;
        }

        // Transfer arrived units exactly once into the same queue that handles AI attacks.
        // The final approach has already elapsed, so do not route them from home again.
        public void JoinFieldBattles()
        {
            if(!DirectControl || InBattle || Paused || AllAI)return;
            WorldPawn lead;
            while((lead=ReadyPawnBattle())!=null)
            {
                int to=lead.TargetSite;
                var force=Pawns.FindAll(q=>q.Order==WorldPawnOrder.Attack && q.TargetSite==to && q.Soldiers>0);
                if((uint)to>=Cells.Count || !Local.Active || (Cells[to].Owner!=Player && Protected(Player,Cells[to])))
                {
                    foreach(var q in force)StopPawnMotion(q);
                    Note("目标已变化，部队就地驻守");
                    continue;
                }
                int from=Cells[lead.Site].Owner==Player?lead.Site:Local.Capital;
                var kinds=new List<int>();
                var groups=new List<int>();
                foreach(var q in force)
                {
                    int unit=Array.IndexOf(Units,q.Troop);
                    for(int i=0;i<q.Soldiers;i++)
                    {
                        kinds.Add((uint)unit<7?unit:0);
                        groups.Add(q.Detached?-q.CommandGroup:q.CommandGroup);
                    }
                    Pawns.Remove(q);
                }
                Jobs.Add(new RealmJob{Side=Player,From=from,At=from,Next=to,To=to,Kind="move",
                    Track=new[]{lead.ToX,lead.ToY,lead.ToX,lead.ToY},
                    Distance=0,LegStart=Time,Due=Time+1,Number=kinds.Count,Units=kinds.ToArray(),FieldGroups=groups.ToArray()});
                Note("抵达"+Cells[to].Name+" · "+kinds.Count+" 人");
            }
        }

        // Use the existing battle simulation when an army reaches its attack target.
        // No numerical auto-resolution or dispatch-result screen for player orders.
        public string OpenPawnBattle(int id, out MatchConfig config)
        {
            config=null;
            var p=Pawn(id);
            if (p==null || p.Order!=WorldPawnOrder.Attack || p.Soldiers<=0 || InBattle || Paused) return "军队尚未抵达";
            int to=p.TargetSite;
            var force=Pawns.FindAll(q=>q.Kind==WorldPawnKind.Army && q.Order==WorldPawnOrder.Attack && q.TargetSite==to);
            if (force.Exists(q=>q.Arrives>Time)) return "军队尚未全部抵达";
            if ((uint)to>=Cells.Count || !Cells[to].Visible || Cells[to].Owner==Player || Protected(Player,Cells[to]))
            { foreach (var q in force) StopPawnMotion(q); return "目标状态已变化，请重新下令"; }
            int from=force.Find(q=>(uint)q.Site<Cells.Count && Cells[q.Site].Owner==Player)?.Site ?? Local.Capital;
            if (Cells[from].Owner!=Player) return "没有可用的后方据点";
            int count=0;
            foreach (var q in force) count+=q.Soldiers;
            var dest=Cells[to];
            if(Empire&&dest.Capital&&dest.Owner>=0)
            {
                var fort=Powers[dest.Owner];Normalize(fort);
                int shield=fort.Infrastructure[7]+fort.Infrastructure[8]+2*fort.Infrastructure[9];
                int siege=force.FindAll(q=>q.Troop=="ram"||q.Troop=="breaker").Count;
                dest.Garrison+=Math.Max(0,shield-2*siege);
            }
            ReinforceBorder(dest,Player,count);
            FrontFrom=from; FrontTo=to; Defender=dest.Owner;
            var defenseRoster=HomeDefense(dest);
            Attackers=count; Defenders=dest.Garrison;
            AttackWeight=count*4; DefenseWeight=Defenders*4;
            dest.Garrison=0;
            foreach (var q in force) Pawns.Remove(q);
            config=new MatchConfig {Front=true, NeutralSite=WorldNeutrals.Token(Sandbox,Cells[to]),FrontAttack=Attackers,FrontDefense=Defenders,AiMask=2,
                FrontAssignments=FrontAssignments(force,count),
                HasClinic=Empire&&Built(Player,6)>0,FrontKinds=Empire?FieldKinds(force):null,EnemyKinds=defenseRoster??ArmyKinds(Defender,Defenders),
                Factions=new[]{Local.Name,Defender<0?"地方守军":Powers[Defender].Name},Difficulty=Difficulty,
                Map=dest.Terrain,Era=Era,Mode=MatchMode.Base,Seed=unchecked(Seed^(uint)(Time+to*17))};
            Observe();
            return "";
        }

        long NextPawnEvent(long next)
        {
            if (!DirectControl || InBattle) return next;
            foreach (var p in Pawns)
                if (p.Arrives > Time) next = Math.Min(next, p.Arrives);
            return next;
        }

        bool AdvancePawns()
        {
            if (!DirectControl || InBattle) return false;
            bool changed = false;
            foreach (var p in Pawns)
            {
                PawnPosition(p, Time, out p.X, out p.Y);
                if (p.Arrives > Time || p.Order == WorldPawnOrder.Idle || p.Order == WorldPawnOrder.Gather || p.Order == WorldPawnOrder.Attack || p.Order == WorldPawnOrder.Build) continue;
                if(p.Patrol&&p.Kind==WorldPawnKind.Army&&p.Order==WorldPawnOrder.Move&&p.Route!=null&&p.RouteLength>.01f)
                {
                    var reverse=new List<float>{p.X,p.Y};
                    float x=p.X,y=p.Y;
                    for(int k=p.Route.Length-4;k>=0;k-=2){
                        float tx=p.Route[k],ty=p.Route[k+1];
                        var leg=WorldRouting.Find(x,y,tx,ty,WorkPathClear,.5f,Width,WorldHeight);
                        if(leg==null){reverse.Clear();break;}
                        for(int j=2;j<leg.Length;j++)reverse.Add(leg[j]);
                        x=tx;y=ty;
                    }
                    var path=reverse.ToArray();
                    p.Patrol=false;
                    if(path.Length>=4&&ValidateWorldRoute(path,p.X,p.Y,x,y,out float distance)==""){
                        SendPawn(p,x,y,WorldPawnOrder.Move);
                        ApplyWorldRoute(p,path,distance);
                        p.Patrol=true;changed=true;continue;
                    }
                    Note("巡逻路线中断，部队原地驻守");
                }
                if (p.Order == WorldPawnOrder.Found)
                {
                    string problem = Found((int)p.ToX, (int)p.ToY);
                    if (problem != "") Note(problem);
                }
                if (p.Kind == WorldPawnKind.Army && (uint)p.TargetSite < Cells.Count && Cells[p.TargetSite].Owner == Player)
                {
                    p.Site = p.TargetSite;
                    Cells[p.Site].Garrison += p.Soldiers;
                    p.Soldiers = 0;
                }
                p.Order = WorldPawnOrder.Idle;
                changed = true;
            }
            return changed;
        }

        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        bool ValidPawns()
        {
            if (!DirectControl) return true;
            if (Pawns == null || Pawns.Count > 4096 || NextPawnId < 0) return false;
            var ids = new HashSet<int>();
            foreach (var p in Pawns)
                if (p == null || !ids.Add(p.Id) || p.Id < 0 || p.Id >= NextPawnId || (uint)p.Kind > 2 || (uint)p.Order > 5 ||
                    (uint)p.CommandGroup > 3 || (p.Detached && p.CommandGroup==0) || (p.CommandGroup != 0 && p.Kind != WorldPawnKind.Army) ||
                    !Finite(p.X) || !Finite(p.Y) || !Finite(p.FromX) || !Finite(p.FromY) || !Finite(p.ToX) || !Finite(p.ToY) ||
                    p.ToX < 0 || p.ToX >= Width || p.ToY < 0 || p.ToY >= WorldHeight || p.Arrives < p.Started || p.Soldiers < 0 ||
                    (uint)p.Site >= Cells.Count || p.TargetSite < -1 || p.TargetSite >= Cells.Count ||
                    (p.Kind == WorldPawnKind.Farmer && (uint)p.Worker >= (Empire?Local.Workers:4))) return false;
            foreach (var p in Pawns)
            {
                if (p.Route==null || p.Route.Length==0) continue;
                if (p.Route.Length<4 || p.Route.Length>2048 || p.Route.Length%2!=0 || !Finite(p.RouteLength) || p.RouteLength<0) return false;
                for (int i=0;i<p.Route.Length;i+=2)
                    if (!Finite(p.Route[i]) || !Finite(p.Route[i+1]) || p.Route[i]<0 || p.Route[i]>=Width || p.Route[i+1]<0 || p.Route[i+1]>=WorldHeight) return false;
            }
            return true;
        }
    }
}
