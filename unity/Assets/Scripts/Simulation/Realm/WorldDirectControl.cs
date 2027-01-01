using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public enum WorldPawnKind { Farmer, Scout, Army }
    public enum WorldPawnOrder { Idle, Move, Gather, Found, Attack, Build }

    // A resolved interception, sortie or building hit. Short-lived visual
    // information only. It is never part of saved routes or network orders.
    public readonly struct FieldImpact
    {
        public readonly long Tick;
        public readonly float X,Y;
        public readonly int Losses;
        public readonly bool Continues;
        public FieldImpact(long tick,float x,float y,int losses,bool continues)
        {
            Tick=tick; X=x; Y=y; Losses=losses; Continues=continues;
        }
        public bool Active(double clock) => Tick>0 && clock>=Tick && clock-Tick<(Continues?2:.48);
    }

    [Serializable]
    public sealed class WorldPawn
    {
        public int Id, Worker = -1, Site = -1, TargetSite = -1, Soldiers;
        // 0 is unassigned, including saves made before persistent army cards.
        public int CommandGroup,Formation;
        public bool Detached;
        [field:NonSerialized] public FieldImpact Impact { get; internal set; }
        public string Troop;
        public WorldPawnKind Kind;
        public WorldPawnOrder Order;
        public float X, Y, FromX, FromY, ToX, ToY;
        public long Started, Arrives;
        public bool Patrol, AttackMove;
        public float[] Route;
        public float RouteLength;
        public FieldTarget Objective;
        public int ChaseSide => Objective.Kind==FieldTarget.Type.Column ? Objective.Side : -1;
        public int ChaseFrom => ChaseSide>=0 ? Objective.From : -1;
        public int ChaseTo => ChaseSide>=0 ? Objective.To : -1;
        public int TargetPower => Objective.Kind==FieldTarget.Type.Structure ? Objective.Side : -1;
        public int TargetBuilding => TargetPower>=0 ? Objective.To : -1;
    }

    public sealed partial class RealmState
    {
        public bool DirectControl;
        public List<WorldPawn> Pawns = new List<WorldPawn>();
        public int NextPawnId;

        public WorldPawn Pawn(int id) => Pawns?.Find(p => p.Id == id);
        public int PawnSoldiers(WorldPawn p) => p == null || p.Kind != WorldPawnKind.Army ? 0 :
            p.Soldiers > 0 ? p.Soldiers : (uint)p.Site < Cells.Count && Cells[p.Site].Owner == Player
                ? Math.Min(1, Math.Max(0, Cells[p.Site].Garrison - (Cells[p.Site].Capital ? 1 : 0))) : 0;

        public int Population
        {
            get
            {
                int n = Local.Workers + Local.Scouts;
                foreach (var c in Cells) if (c.Owner == Player) n += RosterPopulation(c.Roster, c.Garrison);
                foreach (var j in Jobs) if (j.Side == Player && (j.Kind == "move" || j.Kind == "aid" || j.Kind == "deploy")) n += OnTheRoad(j);
                if (Pawns != null) foreach (var p in Pawns) n += p.Soldiers * UnitPopulation(p.Troop);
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
                ((uint)p.Site >= Cells.Count || Cells[p.Site].Owner != Player || Cells[p.Site].Garrison <= (Cells[p.Site].Capital ? 1 : 0)));
            foreach (var c in Cells)
            {
                int reserve=c.Capital?1:0;
                if (c.Owner != Player || c.Garrison <= reserve) continue;
                int wanted=c.Garrison-reserve;
                var idle=Pawns.FindAll(p=>p.Kind==WorldPawnKind.Army && p.Site==c.Id && p.Soldiers==0);
                for (int i=idle.Count-1;i>=wanted;i--) Pawns.Remove(idle[i]);
                float x=c.Capital?Local.HomeX:c.X, y=c.Capital?Local.HomeY:c.Y, s=SiteRadius/8f;
                for (int i=idle.Count;i<wanted;i++)
                {
                    if(HasCampaignPlots && c.Id==Local.Capital && Local.Founded)
                        AddPawn(WorldPawnKind.Army,c.Id,x+(i%5-2)*.86f,y+11.05f+i/5*.86f);
                    else if(!c.Capital)
                        AddPawn(WorldPawnKind.Army,c.Id,x+((i%4)-1.5f)*1.15f,y+2.6f+(i/4)*1.15f);
                    else AddPawn(WorldPawnKind.Army,c.Id,x+(8+(i%4)*2.3f)*s,y+(8+(i/4)*2.5f)*s);
                }
            }
        }

        public float PawnProgress(WorldPawn p,double clock)
        {
            float t = p.Arrives <= p.Started ? 1 : (float)Math.Max(0, Math.Min(1,
                (clock - p.Started) / (p.Arrives - p.Started)));
            return ActiveTerrain?.Progress(p.Route,t)??t;
        }

        public void PawnPosition(WorldPawn p, double clock, out float x, out float y)
        {
            float t=PawnProgress(p,clock);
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
            p.Impact=default;
            p.Patrol=false; p.AttackMove=false; p.Objective=default;
            p.Route=null; p.RouteLength=0;
            p.FromX = p.ToX = p.X; p.FromY = p.ToY = p.Y;
            p.Started = p.Arrives = Time; p.Order = WorldPawnOrder.Idle; p.TargetSite = -1;
        }

        public void SetPawnAttackMove(int id, bool on)
        {
            var p = Pawn(id);
            if (p != null && p.Kind == WorldPawnKind.Army) p.AttackMove = on;
        }

        public void SetPawnChase(int id, int side, int from, int to)
        {
            var p = Pawn(id);
            if (p == null || p.Kind != WorldPawnKind.Army) return;
            p.Impact=default;
            p.Objective=FieldTarget.Column(side,from,to);
            p.AttackMove = false;
        }

        public void SetPawnTargetBuilding(int id, int power, int buildingId)
        {
            var p = Pawn(id);
            if (p == null || p.Kind != WorldPawnKind.Army) return;
            p.Impact=default;
            p.Objective=FieldTarget.Structure(power,buildingId);
            p.AttackMove = false;
        }

        void SendPawn(WorldPawn p, float x, float y, WorldPawnOrder order, int site = -1)
        {
            PawnPosition(p, Time, out p.X, out p.Y);
            p.Impact=default;
            p.Patrol=false; p.AttackMove=false; p.Objective=default;
            p.Route=null; p.RouteLength=0;
            CapitalApproach(ref x,ref y);
            p.FromX = p.X; p.FromY = p.Y; p.ToX = x; p.ToY = y;
            p.Started = Time;
            double speed = PawnSpeed(p);
            double dx = x - p.X, dy = y - p.Y;
            p.Arrives = Time + Math.Max(1, (long)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / speed));
            p.Order = order; p.TargetSite = site;
            RouteAroundCapital(p);
        }

        // Keep the speed change separate from weather, the map metric and
        // production time. Existing routes retain their serialized arrival.
        public const float MovementRate = .75f;
        static double RolePace(string troop) => troop switch
        {
            "scout" => 5, "cavalry" => 4.5, "farmer" => 3, "medic" => 2.9,
            "bow" => 2.8, "pike" => 2.6, "guard" => 2.5, "palace" => 2.4,
            "builder" => 2.2, "breaker" => 1.4,
            _ => 2.5
        };

        double PawnSpeed(WorldPawn p)
        {
            string role=p.Kind==WorldPawnKind.Scout ? "scout" :
                p.Kind==WorldPawnKind.Farmer ? "farmer" : p.Troop;
            return RolePace(role) * .75 * MovementRate * TravelFactor * (Empire ? 4.5 : 1.5)
                * WorldUnit * (Width == CampaignWidth ? 1.5 : 1.0);
        }

        public string MovePawn(int id, float x, float y, int target = -1, float[] route=null) =>
            MarchPawn(id,x,y,target,route,false,default);

        public string MarchPawn(int id,float x,float y,int target,float[] route,bool attackMove,FieldTarget objective)
        {
            var p = Pawn(id);
            if (!DirectControl || p == null) return "请先点选己方单位";
            if (Paused) return "请先继续游戏";
            if (!Finite(x) || !Finite(y) || x < 0 || x >= Width || y < 0 || y >= WorldHeight) return "请点地图内的地面";
            if(attackMove || objective.Kind!=FieldTarget.Type.None)
            {
                if(target!=-1 || p.Kind!=WorldPawnKind.Army)return "仅可指挥己方军队作战";
                if(objective.Kind!=FieldTarget.Type.None && (attackMove || !ValidObjective(objective)))
                    return "交战目标已变化，请重新选择";
            }
            // Validate before taking a guard out of the garrison or cancelling
            // a worker's task. Hosts and direct commands use the same terrain.
            CapitalApproach(ref x,ref y);
            float length=0;
            if(route?.Length>0 || ActiveTerrain!=null)
            {
                PawnPosition(p,Time,out float sx,out float sy);
                if(route==null || route.Length==0)
                    route=WorldRouting.Find(sx,sy,x,y,WorkPathClear,1,Width,WorldHeight,ActiveTerrain,ClearCapital);
                string error=ValidateWorldRoute(route,sx,sy,x,y,out length);
                if(error!="")return error;
            }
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
                    if(LivingWorld){
                        var site=Cells[p.Site];
                        FitRoster(site);
                        int match=site.Roster.LastIndexOf(Array.IndexOf(Units,p.Troop??"guard"));
                        if(match<0)match=site.Roster.Count-1;
                        p.Troop=Units[site.Roster[match]];
                        site.Roster.RemoveAt(match);
                    }
                    Cells[p.Site].Garrison -= count; p.Soldiers = count;
                }
            }
            bool attack = p.Kind == WorldPawnKind.Army && target >= 0 && Cells[target].Owner != Player;
            Forward?.Invoke(new AtlasOrder{Op="move",Id=id,A=target,X=x,Y=y,Route=route,
                AttackMove=attackMove,Objective=objective});
            SendPawn(p, x, y, attack ? WorldPawnOrder.Attack : WorldPawnOrder.Move, target);
            p.AttackMove=attackMove;
            p.Objective=objective;
            if(route?.Length>0)ApplyWorldRoute(p,route,length);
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
        private WorldPawn NextArrivedArmy()
        {
            if (!DirectControl || Paused) return null;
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
            if(!DirectControl || Paused || AllAI)return;
            WorldPawn lead;
            while((lead=NextArrivedArmy())!=null)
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
                        kinds.Add(Soldier(unit)?unit:0);
                        groups.Add(q.Detached?-q.CommandGroup:q.CommandGroup);
                    }
                    Pawns.Remove(q);
                }
                Jobs.Add(new RealmJob{Side=Player,From=from,At=from,Next=to,To=to,Kind="move",
                    Track=new[]{lead.ToX,lead.ToY,lead.ToX,lead.ToY},
                    Arrivals=force,
                    Formation=force.TrueForAll(q=>q.Formation==lead.Formation)?lead.Formation:0,
                    Distance=0,LegStart=Time,Due=Time+1,Number=kinds.Count,Units=kinds.ToArray(),FieldGroups=groups.ToArray()});
                Note("抵达"+Cells[to].Name+" · "+kinds.Count+" 人");
            }
        }

        long NextPawnEvent(long next)
        {
            if (!DirectControl) return next;
            foreach (var p in Pawns)
            {
                if (p.Arrives > Time) next = Math.Min(next, p.Arrives);
                if (p.Kind == WorldPawnKind.Army && (p.AttackMove || p.ChaseSide >= 0 || p.TargetBuilding >= 0))
                    next = Math.Min(next, Time - Time % 2 + 2);
            }
            return next;
        }

        bool AdvancePawns()
        {
            if (!DirectControl) return false;
            bool changed = false;
            changed |= Time % 2 == 0 ? UpdateFieldIntercepts() : HoldArrivingColumns();
            foreach (var p in Pawns)
            {
                PawnPosition(p, Time, out p.X, out p.Y);
                if (p.Arrives > Time || p.Order == WorldPawnOrder.Idle || p.Order == WorldPawnOrder.Gather || p.Order == WorldPawnOrder.Attack || p.Order == WorldPawnOrder.Build) continue;
                // Keep a chase that arrives between volleys alive until the
                // next exchange, otherwise an odd-second arrival drops its lock.
                if(Time%2!=0 && p.Order==WorldPawnOrder.Move && (p.ChaseSide>=0 || p.AttackMove))continue;
                if(p.Patrol&&p.Kind==WorldPawnKind.Army&&p.Order==WorldPawnOrder.Move&&p.Route!=null&&p.RouteLength>.01f)
                {
                    var reverse=new List<float>{p.X,p.Y};
                    float x=p.X,y=p.Y;
                    for(int k=p.Route.Length-4;k>=0;k-=2){
                        float tx=p.Route[k],ty=p.Route[k+1];
                        var leg=WorldRouting.Find(x,y,tx,ty,WorkPathClear,.5f,Width,WorldHeight,ActiveTerrain,ClearCapital);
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
                    if(LivingWorld && p.Soldiers>0)
                    {
                        var site=Cells[p.Site];
                        FitRoster(site);
                        int unit=Array.IndexOf(Units,p.Troop);
                        for(int i=0;i<p.Soldiers;i++)site.Roster.Add(Soldier(unit)?unit:0);
                    }
                    Cells[p.Site].Garrison += p.Soldiers;
                    p.Soldiers = 0;
                }
                p.Order = WorldPawnOrder.Idle;
                p.AttackMove = false;
                if(p.ChaseSide>=0)p.Objective=default;
                changed = true;
            }
            if (changed) SeparateIdlePawns();
            return changed;
        }

        private bool UpdateFieldIntercepts()
        {
            if (!DirectControl || Paused || AllAI) return false;
            _meetings??=new FieldContacts();
            FindContacts(_meetings,Time-2,Time);
            HoldContacts(_meetings);
            bool changed=_meetings.Units.Count>0;
            foreach (var p in Pawns)
            {
                if (p.Kind != WorldPawnKind.Army || p.Soldiers <= 0 || p.Order != WorldPawnOrder.Move) continue;
                if ((!p.AttackMove && p.ChaseSide < 0) || _meetings.Units.ContainsKey(p)) continue;
                PawnPosition(p, Time, out float px, out float py);
                if (p.ChaseSide < 0 && p.AttackMove)
                {
                    RealmJob bestJob = null;
                    float bestD = 196f;
                    foreach (var j in Jobs)
                    {
                        if (j.Side == Player || !InterceptTarget(p,j)) continue;
                        FieldPosition(j, Time, out float ex, out float ey);
                        float d = (ex - px) * (ex - px) + (ey - py) * (ey - py);
                        if (d < bestD) { bestD = d; bestJob = j; }
                    }
                    if (bestJob != null)
                    {
                        p.Objective=FieldTarget.Column(bestJob.Side,bestJob.From,bestJob.To);
                    }
                    else
                    {
                        int bestSite = -1;
                        float bestSiteD = 196f;
                        foreach (var c in Cells)
                        {
                            if (c.Owner == Player || c.Site == WorldSite.Clearing || Protected(Player, c)) continue;
                            FieldPoint(c.Id, out float sx, out float sy);
                            float d = (sx - px) * (sx - px) + (sy - py) * (sy - py);
                            if (d < bestSiteD) { bestSiteD = d; bestSite = c.Id; }
                        }
                        if (bestSite >= 0)
                        {
                            FieldPoint(bestSite, out float sx, out float sy);
                            var leg = WorldRouting.Find(px, py, sx, sy, WorkPathClear, .5f, Width, WorldHeight,ActiveTerrain,ClearCapital);
                            if (leg != null && ValidateWorldRoute(leg, px, py, sx, sy, out float dist) == "")
                            {
                                p.TargetSite = bestSite;
                                SendPawn(p, sx, sy, WorldPawnOrder.Attack, bestSite);
                                ApplyWorldRoute(p, leg, dist);
                                changed = true;
                                continue;
                            }
                        }
                    }
                }
                if (p.ChaseSide >= 0)
                {
                    var target = Jobs.Find(j => InterceptTarget(p,j));
                    if (target == null)
                    {
                        if(p.AttackMove)p.Objective=default;
                        else StopPawnMotion(p);
                        changed=true;
                        continue;
                    }
                    FieldPosition(target, Time, out float ex, out float ey);
                    float d2 = (ex - p.ToX) * (ex - p.ToX) + (ey - p.ToY) * (ey - p.ToY);
                    if (d2 > 9f)
                    {
                        var leg = WorldRouting.Find(px, py, ex, ey, WorkPathClear, .5f, Width, WorldHeight,ActiveTerrain,ClearCapital);
                        if (leg != null && ValidateWorldRoute(leg, px, py, ex, ey, out float dist) == "")
                        {
                            bool am = p.AttackMove;
                            var objective=p.Objective;
                            SendPawn(p, ex, ey, WorldPawnOrder.Move);
                            ApplyWorldRoute(p, leg, dist);
                            p.AttackMove=am; p.Objective=objective;
                            changed = true;
                        }
                    }
                }
            }
            for (int ji = Jobs.Count - 1; ji >= 0; ji--)
            {
                var job = Jobs[ji];
                if (job.Side == Player || (job.Kind != "move" && job.Kind != "aid") || job.Number <= 0) continue;
                FieldPosition(job, Time, out float ex, out float ey);
                var engagers = new List<WorldPawn>();
                foreach (var p in Pawns)
                {
                    if (p.Kind != WorldPawnKind.Army || p.Soldiers <= 0) continue;
                    if (!InterceptTarget(p,job) || p.Impact.Tick==Time ||
                        _meetings.Units.TryGetValue(p,out var pinned) && pinned.Job!=job) continue;
                    PawnPosition(p, Time, out float px, out float py);
                    if ((ex - px) * (ex - px) + (ey - py) * (ey - py) <= 42.25f) engagers.Add(p);
                }
                if (engagers.Count == 0) continue;
                var ourRoster = new List<int>(engagers.Count);
                foreach (var p in engagers)
                {
                    int u = Array.IndexOf(Units, p.Troop ?? "guard");
                    ourRoster.Add(Soldier(u) ? u : 0);
                }
                var terrain = (uint)job.To < Cells.Count ? Cells[job.To].Terrain : default(MapKind);
                var us = MeasureLine(ourRoster, ourRoster.Count, ourRoster.Count, engagers[0].Formation, terrain, false);
                var them = MeasureLine(job.Units, job.Number, job.Number, job.Formation, terrain, false);
                int w1 = 0, w2 = 0;
                int enemyLoss = Math.Max(1, Volley(us, them, Player, 2, ref w1));
                int ourLoss = Volley(them, us, job.Side, 2, ref w2);
                enemyLoss = Math.Min(job.Number, enemyLoss);
                DropAttackUnits(job.Units, job.Number, enemyLoss);
                job.Number -= enemyLoss;
                PawnPosition(engagers[0],Time,out float hitX,out float hitY);
                bool ongoing=job.Number>0 && ourLoss<engagers.Count;
                job.Impact=new FieldImpact(Time,hitX,hitY,enemyLoss,ongoing);
                foreach(var pawn in engagers)pawn.Impact=new FieldImpact(Time,ex,ey,0,ongoing);
                if (job.Number <= 0)
                {
                    Jobs.RemoveAt(ji);
                    Note($"野外歼灭 {Powers[job.Side].Name} 部队");
                    foreach (var p in engagers)
                    {
                        if (p.ChaseSide!=job.Side || p.ChaseFrom!=job.From || p.ChaseTo!=job.To)continue;
                        if(p.AttackMove)p.Objective=default;
                        else
                        {
                            // A pursuit ends here. Do not march on toward
                            // the enemy's former position after the kill.
                            var last=p.Impact;
                            StopPawnMotion(p);
                            p.Impact=last;
                        }
                    }
                }
                int drop = Math.Min(engagers.Count, ourLoss);
                for (int k = 0; k < drop; k++)
                {
                    int pick = engagers.Count - 1, bestTier = CasualtyTier(ourRoster[pick]);
                    for (int m = 0; m < engagers.Count - 1; m++)
                    {
                        int t = CasualtyTier(ourRoster[m]);
                        if (t < bestTier) { bestTier = t; pick = m; }
                    }
                    engagers[pick].Impact=new FieldImpact(Time,ex,ey,1,false);
                    Pawns.Remove(engagers[pick]);
                    engagers.RemoveAt(pick);
                    ourRoster.RemoveAt(pick);
                }
                changed = true;
            }
            // 3. Hostile neutral camps actively attack nearby player soldiers within 10 units
            foreach (var c in Cells)
            {
                if (c.Owner >= 0 || c.Garrison <= 0) continue;
                bool hostile = c.Site is WorldSite.Bandits or WorldSite.Pirates or WorldSite.Nomads or WorldSite.Stronghold or WorldSite.Uprising or WorldSite.Revolt or WorldSite.Remnants;
                if (!hostile) continue;
                var nearby = new List<WorldPawn>();
                foreach (var p in Pawns)
                {
                    if (p.Kind != WorldPawnKind.Army || p.Soldiers <= 0) continue;
                    PawnPosition(p, Time, out float px, out float py);
                    float dx = px - c.X, dy = py - c.Y;
                    if (dx * dx + dy * dy <= 100f) nearby.Add(p);
                }
                if (nearby.Count == 0) continue;
                var ourRoster = new List<int>(nearby.Count);
                foreach (var p in nearby)
                {
                    int u = Array.IndexOf(Units, p.Troop ?? "guard");
                    ourRoster.Add(Soldier(u) ? u : 0);
                }
                FitRoster(c);
                var us = MeasureLine(ourRoster, ourRoster.Count, ourRoster.Count, nearby[0].Formation, c.Terrain, false);
                var them = MeasureLine(c.Roster, c.Garrison, c.Garrison, 0, c.Terrain, false);
                int w1 = 0, w2 = 0;
                int ourLoss = Volley(them, us, -1, 1, ref w1);
                int neutralLoss = Volley(us, them, Player, 1, ref w2);
                if (ourLoss == 0 && neutralLoss == 0) neutralLoss = 1;
                neutralLoss = Math.Min(c.Garrison, neutralLoss);
                if (neutralLoss > 0)
                {
                    RemoveCasualties(c.Roster, neutralLoss);
                    c.Garrison -= neutralLoss;
                    if (c.Garrison == 0) Note($"已肃清 {c.Name} 守军，点击据点即可占领");
                }
                PawnPosition(nearby[0],Time,out float hitX,out float hitY);
                bool ongoing=c.Garrison>0 && ourLoss<nearby.Count;
                c.Impact=new FieldImpact(Time,hitX,hitY,neutralLoss,ongoing);
                foreach(var pawn in nearby)
                    if(pawn.Impact.Tick!=Time)pawn.Impact=new FieldImpact(Time,c.X,c.Y,0,ongoing);
                int drop = Math.Min(nearby.Count, ourLoss);
                for (int k = 0; k < drop; k++)
                {
                    int pick = nearby.Count - 1, bestTier = CasualtyTier(ourRoster[pick]);
                    for (int m = 0; m < nearby.Count - 1; m++)
                    {
                        int t = CasualtyTier(ourRoster[m]);
                        if (t < bestTier) { bestTier = t; pick = m; }
                    }
                    nearby[pick].Impact=new FieldImpact(Time,c.X,c.Y,1,false);
                    Pawns.Remove(nearby[pick]);
                    nearby.RemoveAt(pick);
                    ourRoster.RemoveAt(pick);
                }
                if (AlertUntil <= Time)
                {
                    AlertCount = c.Garrison; AlertUntil = Time + 8;
                    Note($"中立守军（{c.Name}）主动迎击我方部队！");
                }
                changed = true;
            }
            // 4. Player soldiers demolishing targeted enemy buildings (or AttackMove auto-acquiring nearby enemy buildings)
            foreach (var p in Pawns)
            {
                if (p.Kind != WorldPawnKind.Army || p.Soldiers <= 0) continue;
                int siegeDmg = UnitSiegeDamage(p.Troop);
                if (siegeDmg <= 0) continue;
                PawnPosition(p, Time, out float px, out float py);
                if (p.TargetBuilding < 0 && p.AttackMove && p.ChaseSide < 0 && p.Order == WorldPawnOrder.Move)
                {
                    float bestD = 196f;
                    int bp = -1, bb = -1;
                    for (int pi = 0; pi < Powers.Count; pi++)
                    {
                        var pw = Powers[pi];
                        if (!FieldEnemy(pi) || pw.Town == null) continue;
                        foreach (var tb in pw.Town)
                        {
                            if (!tb.Ready || tb.Health <= 0 || tb.Kind == "base" || IsClearing(tb.Kind)) continue;
                            float d = (tb.X - px) * (tb.X - px) + (tb.Y - py) * (tb.Y - py);
                            if (d < bestD) { bestD = d; bp = pi; bb = tb.Id; }
                        }
                    }
                    if (bp >= 0)p.Objective=FieldTarget.Structure(bp,bb);
                }
                if (p.TargetPower < 0 || p.TargetPower >= Powers.Count || p.TargetBuilding < 0) continue;
                var foe = Powers[p.TargetPower];
                var b=FieldEnemy(p.TargetPower)?foe.Town?.Find(q=>q.Id==p.TargetBuilding && q.Ready && q.Health>0 && q.Kind!="base" && !IsClearing(q.Kind)):null;
                if (b == null) { p.Objective=default; continue; }
                float reach = UnitSiegeRange(p.Troop) + BuildingRadius(b.Kind);
                float dx = b.X - px, dy = b.Y - py;
                if (dx * dx + dy * dy > reach * reach) continue;
                if (p.Order == WorldPawnOrder.Move)
                {
                    var objective=p.Objective;
                    StopPawnMotion(p);
                    p.Objective=objective;
                }
                int dmg = Math.Max(1, siegeDmg * BuildingDamageTakenPct(b.Kind) / 100);
                b.Health = Math.Max(0, b.Health - dmg);
                p.Impact=new FieldImpact(Time,b.X,b.Y,0,b.Health>0);
                changed = true;
                if (b.Health == 0)
                {
                    int si = Array.IndexOf(Sites, b.Kind);
                    if (si > 0 && foe.Infrastructure != null && si < foe.Infrastructure.Length && foe.Infrastructure[si] > 0)
                        foe.Infrastructure[si]--;
                    Orders.RemoveAll(o => o.Side == p.TargetPower && o.Facility == b.Id);
                    if (b.Kind == "farm") { Local.Food += 25; Note($"烧毁 {foe.Name} 农田 · 缴获 25 粮"); }
                    else if (b.Kind == "market") { Local.Coins += 25; Note($"洗劫 {foe.Name} 市集 · 缴获 25 铜钱"); }
                    else Note($"摧毁 {foe.Name} 的{WorldBuildName(b.Kind)}");
                    int doneP = p.TargetPower, doneB = b.Id;
                    foreach (var q in Pawns) if (q.TargetPower == doneP && q.TargetBuilding == doneB) q.Objective=default;
                }
            }
            // 5. AI raiding / besieging player buildings along enemy march paths
            if (Empire && Buildings != null && Buildings.Count > 0)
            {
                foreach (var job in Jobs)
                {
                    if (job.Side == Player || (job.Kind != "move" && job.Kind != "aid") || job.Number <= 0) continue;
                    FieldPosition(job, Time, out float ex, out float ey);
                    WorldBuilding hit = null;
                    float bestD = 42.25f;
                    foreach (var b in Buildings)
                    {
                        if (!b.Ready || b.Health <= 0 || b.Kind == "base" || IsClearing(b.Kind)) continue;
                        float d = (b.X - ex) * (b.X - ex) + (b.Y - ey) * (b.Y - ey);
                        if (d > bestD) continue;
                        bool isDef = b.Kind == "tower" || b.Kind == "gate" || b.Kind == "wall";
                        if (hit == null || isDef || d < bestD) { bestD = d; hit = b; if (isDef) break; }
                    }
                    if (hit == null) continue;
                    int aiDmg = Math.Max(2, Math.Min(14, job.Number * 2) * BuildingDamageTakenPct(hit.Kind) / 100);
                    hit.Health = Math.Max(0, hit.Health - aiDmg);
                    if(job.Impact.Tick!=Time)job.Impact=new FieldImpact(Time,hit.X,hit.Y,0,hit.Health>0);
                    changed = true;
                    if (hit.Health == 0)
                    {
                        Orders.RemoveAll(o => o.Side == Player && o.Facility == hit.Id);
                        Buildings.Remove(hit);
                        Note($"敌军摧毁了我方{WorldBuildName(hit.Kind)}！");
                    }
                    else if (AlertUntil <= Time)
                    {
                        AlertCount = job.Number; AlertUntil = Time + 8;
                        Note($"敌军正在攻击我方{WorldBuildName(hit.Kind)}！");
                    }
                }
            }
            return changed;
        }

        private bool SeparateIdlePawns()
        {
            if (!DirectControl || Pawns == null || Pawns.Count < 2) return false;
            bool moved = false;
            const float minDist = 0.9f, minSq = minDist * minDist;
            int n = Math.Min(Pawns.Count, 120);
            for (int i = 0; i < n; i++)
            {
                var a = Pawns[i];
                if (a.Kind != WorldPawnKind.Army || a.Order != WorldPawnOrder.Idle || a.Soldiers <= 0) continue;
                for (int j = i + 1; j < n; j++)
                {
                    var b = Pawns[j];
                    if (b.Kind != WorldPawnKind.Army || b.Order != WorldPawnOrder.Idle || b.Soldiers <= 0) continue;
                    float dx = b.X - a.X, dy = b.Y - a.Y, d2 = dx * dx + dy * dy;
                    if (d2 >= minSq) continue;
                    float dist = (float)Math.Sqrt(d2);
                    float nx = dist > 0.01f ? dx / dist : ((i + j) % 2 == 0 ? 1f : -1f);
                    float ny = dist > 0.01f ? dy / dist : 0.4f;
                    float push = (minDist - dist) * 0.52f;
                    float ax = a.X - nx * push, ay = a.Y - ny * push;
                    float bx = b.X + nx * push, by = b.Y + ny * push;
                    if (ax > 2 && ay > 2 && ax < Width - 2 && ay < WorldHeight - 2 && WorkPathClear(ax, ay))
                    { a.X = a.FromX = a.ToX = ax; a.Y = a.FromY = a.ToY = ay; moved = true; }
                    if (bx > 2 && by > 2 && bx < Width - 2 && by < WorldHeight - 2 && WorkPathClear(bx, by))
                    { b.X = b.FromX = b.ToX = bx; b.Y = b.FromY = b.ToY = by; moved = true; }
                }
                // Keep idle soldiers outside neutral/enemy site cores (collision volume without blocking attack routing)
                foreach (var c in Cells)
                {
                    if (c.Owner == Player || c.Capital || c.Site == WorldSite.Clearing) continue;
                    float dx = a.X - c.X, dy = a.Y - c.Y, d2 = dx * dx + dy * dy;
                    if (d2 >= 4.84f) continue; // 2.2 unit core radius
                    float dist = (float)Math.Sqrt(d2);
                    float nx = dist > 0.01f ? dx / dist : 1f, ny = dist > 0.01f ? dy / dist : 0f;
                    float tx = c.X + nx * 2.3f, ty = c.Y + ny * 2.3f;
                    if (tx > 2 && ty > 2 && tx < Width - 2 && ty < WorldHeight - 2 && WorkPathClear(tx, ty))
                    { a.X = a.FromX = a.ToX = tx; a.Y = a.FromY = a.ToY = ty; moved = true; }
                    break;
                }
            }
            return moved;
        }

        static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        bool ValidPawns()
        {
            if (!DirectControl) return true;
            if (Pawns == null || Pawns.Count > 4096 || NextPawnId < 0) return false;
            var ids = new HashSet<int>();
            foreach (var p in Pawns)
                if (p == null || !ids.Add(p.Id) || p.Id < 0 || p.Id >= NextPawnId || (uint)p.Kind > 2 || (uint)p.Order > 5 ||
                    (uint)p.Formation>8 || (uint)p.CommandGroup > MaxCommandGroups || (p.Detached && p.CommandGroup==0) || (p.CommandGroup != 0 && p.Kind != WorldPawnKind.Army) ||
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
