using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // The ticket belongs to this particular order, never to a mutable control group.
    // A manual command invalidates it even if the new destination happens to coincide.
    public sealed partial class SimUnit
    {
        public int TacticalTicket, RallyWing;
        public Vec2 RallyTarget;
        public bool CrossingOrder;
    }

    public sealed partial class SimState
    {
        public int[] LastTacticalTicket = new int[2];
        public List<TacticalWait> TacticalWaits = new List<TacticalWait>();
    }

    [Serializable]
    public sealed class TacticalWait
    {
        public int Side, Ticket, Leader;
        public int[] First, Second;
        public Vec2[] ReturnSlots;
        public Vec2 Goal;
        public string Gate;
        public bool Started;
        public long Deadline;
    }

    public sealed partial class FordGameHost
    {
        // Preview and execution use identical terrain and ownership checks. No client
        // supplied slot or member can sneak past the second check on the host tick.
        public string PreviewTactic(int side, SimCommand cmd, out Vec2[] slots)
        {
            slots = null;
            if (side < 0 || side > 1 || cmd == null || cmd.Type != CommandType.Tactics || !ValidInput(cmd))
                return "指令无效";
            return Tactic(side, cmd, false, out slots);
        }

        int NewTicket(int side)
        {
            if (State.LastTacticalTicket?.Length != 2) State.LastTacticalTicket = new int[2];
            return ++State.LastTacticalTicket[side];
        }

        void RestoreTactic(SimUnit u, MarchSnapshot order)
        {
            u.CrossingOrder = order.CrossingOrder;
            if (order.TacticalTicket <= 0) return;
            // A wing carries its own orders. River and ram actions rely on a
            // live host task, which may have ended while this unit was away.
            if (order.RallyWing >= 1 && order.RallyWing <= 3)
            {
                u.TacticalTicket = order.TacticalTicket;
                u.RallyWing = order.RallyWing;
                u.RallyTarget = order.RallyTarget;
                return;
            }
            var task = State.TacticalWaits?.Find(t => t.Side == u.Side &&
                t.Ticket == order.TacticalTicket && t.Deadline >= State.Tick);
            if (task == null) return;
            if (task.Leader == u.Id || task.First != null && Array.IndexOf(task.First, u.Id) >= 0 ||
                task.Second != null && Array.IndexOf(task.Second, u.Id) >= 0)
                u.TacticalTicket = task.Ticket;
        }

        string Tactic(int side, SimCommand cmd, bool commit, out Vec2[] slots)
        {
            slots = null;
            if (cmd.Append || cmd.UnitIds == null || cmd.UnitIds.Length == 0 ||
                cmd.UnitIds.Length > State.Units.Count || cmd.Points == null) return "战术指令无效";
            var ids = new HashSet<int>(cmd.UnitIds);
            var units = State.Units.FindAll(u => u.Side == side && u.Hp > 0 && ids.Contains(u.Id));
            if (units.Count != cmd.UnitIds.Length) return "部队有变化，请重选";
            if (units.Exists(u => !string.IsNullOrEmpty(u.Work))) return "请先让劳工完成任务";
            var p = cmd.Points;
            if (cmd.Kind == "shift" && p.Length == 1)
            {
                Vec2 center = FormationCenter(units);
                slots = new Vec2[units.Count];
                bool obstructed = false;
                for (int i=0;i<units.Count;i++)
                {
                    var u = units[i];
                    var at = slots[i] = new Vec2(p[0].X + u.Pos.X - center.X, p[0].Y + u.Pos.Y - center.Y);
                    if (!CanStand(u, at)) obstructed = true;
                }
                if (obstructed) return "部分站位不可达，请换落点";
                if (commit)
                {
                    SaveOrders(side, units);
                    for (int i=0;i<units.Count;i++) MoveExactly(units[i], slots[i], 0, true);
                    PrepareMarch(units);
                }
                return "";
            }
            if (cmd.Kind == "clear" && p.Length == 1)
                return RamPassage(side, cmd, commit, units, out slots);
            if (cmd.Kind == "water" && p.Length == 2 && cmd.Slot >= 0 && cmd.Slot <= 2)
                return RiverOrder(side, cmd, commit, units);
            if (cmd.Kind == "sync" || cmd.Kind == "adjust" || cmd.Kind == "strike")
                return RallyOrder(side, cmd, commit, units);
            return "战术参数不完整";
        }

        public static Vec2 FormationCenter(List<SimUnit> units)
        {
            double x=0, y=0;
            foreach (var u in units) { x+=u.Pos.X; y+=u.Pos.Y; }
            return units.Count == 0 ? default : new Vec2(x/units.Count,y/units.Count);
        }

        bool CanStand(SimUnit u, Vec2 pos)
        {
            if (!Map.CanWalk(pos.X,pos.Y,u.Role,State.Tick)) return false;
            if (u.Role == UnitRole.Boat) return Map.SailSlot(u.Pos,pos).Equals(pos);
            foreach (var b in State.Buildings)
                if (KnownBlock(u,b) && Vec2.Distance(pos,b.Pos) < BodyRadius(u.Role)+FordEconomySim.BuildRadius(b.Kind))
                    return false;
            return true;
        }

        static void MoveExactly(SimUnit u, Vec2 point, int ticket, bool keepFacing = false)
        {
            ResetOrder(u);
            u.TacticalTicket=ticket;
            u.Order=CommandType.Move;
            u.FaceOnArrival=keepFacing;
            u.DestinationFacing=u.Facing;
            u.Waypoints.Add(point);
        }

        static int[] TacticalIds(List<SimUnit> units) => units.ConvertAll(u=>u.Id).ToArray();

        void SendLeg(int side,List<SimUnit> units, Vec2 point, int ticket, bool attack=false)
        {
            ExecuteOrder(side,new SimCommand { Type=attack ? CommandType.Advance : CommandType.Move,
                UnitIds=TacticalIds(units), Points=new[]{point} },false);
            foreach(var u in units) u.TacticalTicket=ticket;
        }

        // Each pair is that wing's waiting point and attack destination. Keep
        // numbers one-based to distinguish a paused wing from a normal guard.
        string RallyOrder(int side,SimCommand cmd,bool commit,List<SimUnit> units)
        {
            if (units.Exists(u=>u.Role==UnitRole.Boat)) return "水师请使用水陆分令";
            var wings=new[] {new List<SimUnit>(),new List<SimUnit>(),new List<SimUnit>()};
            bool stage=cmd.Kind=="sync";
            if (stage)
            {
                foreach(var u in units)
                {
                    var group=State.Groups.Find(g=>g.Side==side && g.Slot>=0 && g.Slot<3 && g.Ids!=null &&
                        Array.IndexOf(g.Ids,u.Id)>=0);
                    if(group==null)return "联攻需要先编队";
                    wings[group.Slot].Add(u);
                }
            }
            else
            {
                if(cmd.OrderId<=0)return "请重新查看联攻";
                var expected=new HashSet<int>(cmd.UnitIds);
                foreach(var u in State.Units)
                {
                    if(u.Side!=side || u.Hp<=0 || u.TacticalTicket!=cmd.OrderId ||
                        u.RallyWing<1 || u.RallyWing>3 || (cmd.Slot&(1<<(u.RallyWing-1)))==0) continue;
                    if(!expected.Remove(u.Id))return "人数变化，请重新确认";
                    wings[u.RallyWing-1].Add(u);
                }
                if(expected.Count>0)return "联攻已变化，请重新确认";
            }
            int mask=0, count=0;
            for(int i=0;i<3;i++) if(wings[i].Count>0){mask|=1<<i;count++;}
            if(mask!=cmd.Slot || stage && count<2 || cmd.Kind=="adjust" && count!=1 ||
                cmd.Points.Length!=(stage?2*count:cmd.Kind=="adjust"?1:0)) return "联攻编队已变化";
            int at=0;
            foreach(var wing in wings)
            {
                if(wing.Count==0)continue;
                if(cmd.Kind=="strike")
                {
                    if(wing.Exists(u=>u.Order!=CommandType.Guard)) return "仍有部队未就位";
                }
                else
                {
                    var point=cmd.Points[at++];
                    if(wing.Exists(u=>!CanStand(u,point)))return "请将等待点设在可通行的陆地";
                    if(stage)
                    {
                        var target=cmd.Points[at++];
                        if(!Map.CanWalk(target.X,target.Y,UnitRole.Guard,State.Tick))return "请选择陆上目标";
                    }
                }
            }
            if(!commit)return "";
            SaveOrders(side,units);
            int token=stage?NewTicket(side):cmd.OrderId;
            at=0;
            for(int i=0;i<3;i++)
            {
                var wing=wings[i];
                if(wing.Count==0)continue;
                var target=wing[0].RallyTarget;
                if(cmd.Kind=="strike") { SendLeg(side,wing,target,0,true); continue; }
                SendLeg(side,wing,cmd.Points[at++],token);
                if(stage)target=cmd.Points[at++];
                foreach(var u in wing){u.RallyWing=i+1;u.RallyTarget=target;}
            }
            return "";
        }

        // Slot 0 sends ships first, 1 sends land first, 2 launches both.
        string RiverOrder(int side,SimCommand cmd,bool commit,List<SimUnit> units)
        {
            var ships=units.FindAll(u=>u.Role==UnitRole.Boat);
            var land=units.FindAll(u=>u.Role!=UnitRole.Boat);
            if(ships.Count==0 || land.Count==0)return "请同时选择水师和陆军";
            if(ships.Exists(u=>!CanStand(u,cmd.Points[0])))return "水师无法抵达该河道";
            if(land.Exists(u=>!CanStand(u,cmd.Points[1])))return "请选择可通行的陆地";
            if(!commit)return "";
            SaveOrders(side,units);
            if(cmd.Slot==2)
            {
                SendLeg(side,ships,cmd.Points[0],0);
                SendLeg(side,land,cmd.Points[1],0);
                return "";
            }
            var first=cmd.Slot==0?ships:land;
            var second=cmd.Slot==0?land:ships;
            int ticket=NewTicket(side);
            SendLeg(side,first,cmd.Points[cmd.Slot],ticket);
            foreach(var u in second){ResetOrder(u);u.TacticalTicket=ticket;u.Order=CommandType.Guard;}
            (State.TacticalWaits??=new List<TacticalWait>()).Add(new TacticalWait {
                Ticket=ticket,Side=side,First=TacticalIds(first),Second=TacticalIds(second),
                Goal=cmd.Points[1-cmd.Slot], Deadline=State.Tick+1200
            });
            return "";
        }

        public SimCommand PreviewPassage(int side, int ramId, Vec2 point)
        {
            var ram=State.Units.Find(u=>u.Id==ramId && u.Side==side && u.Hp>0 && u.Kind=="ram");
            if(ram==null || !FordMapSim.IsValid(point))return null;
            var ids=new List<int>{ramId};
            foreach(var u in State.Units)
                if(u.Side==side && u.Hp>0 && InPassage(ram,point,u))ids.Add(u.Id);
            return new SimCommand { Type=CommandType.Tactics,Kind="clear",TargetId=ramId,
                Points=new[]{point},UnitIds=ids.ToArray() };
        }

        static bool InPassage(SimUnit ram,Vec2 goal,SimUnit u) =>
            u!=ram && u.Role!=UnitRole.Boat &&
            Intersects(ram.Pos,goal,u.Pos,BodyRadius(ram.Role)+BodyRadius(u.Role)+.13);

        string RamPassage(int side,SimCommand cmd,bool commit,List<SimUnit> units,out Vec2[] slots)
        {
            slots=null;
            var ram=units.Find(u=>u.Id==cmd.TargetId && u.Kind=="ram");
            if(ram==null)return "只能从冲车开道";
            var end=cmd.Points[0];
            double length=Vec2.Distance(ram.Pos,end);
            if(length<1.2)return "请划出更长的通道";
            var gate=State.Config.Front ? null : State.Buildings.Find(b=>b.Side!=side && b.Hp>0 &&
                Vec2.Distance(b.Pos,end)<1.4 && IsVisible(side,b.Pos));
            if(!Map.WalkSegment(ram.Pos,end,ram.Role,State.Tick))return "通道穿过不可通行地形";
            foreach(var b in State.Buildings)
                if(b!=gate && KnownBlock(ram,b) && Intersects(ram.Pos,end,b.Pos,
                    BodyRadius(ram.Role)+FordEconomySim.BuildRadius(b.Kind))) return "前方有阻挡";
            double nx=-(end.Y-ram.Pos.Y)/length,ny=(end.X-ram.Pos.X)/length;
            var helpers=new List<SimUnit>();
            var places=new List<Vec2>();
            foreach(var u in State.Units)
            {
                if(u.Hp<=0 || !InPassage(ram,end,u))continue;
                if(u.Side!=side)
                {
                    if(IsVisible(side,u.Pos))return "前方有敌，先清理通道";
                    continue;
                }
                if(!units.Contains(u))return "通道人员变化，请重新确认";
                if(u.Detached || u.ReliefGroup!=0 || u.Engaged || u.Order!=CommandType.Stop || u.TacticalTicket!=0 ||
                    u.Role==UnitRole.Cart || u.Role==UnitRole.Builder) return "需先调开驻守、作业或交战部队";
                double lateral=(u.Pos.X-ram.Pos.X)*nx+(u.Pos.Y-ram.Pos.Y)*ny;
                int preferred=Math.Abs(lateral)<.01 ? (u.Id%2==0?1:-1) : Math.Sign(lateral);
                bool found=false;
                for(int i=0;i<6;i++)
                {
                    double offset=(1.45+i/2*1.15)*(i%2==0?preferred:-preferred)-lateral;
                    var spot=new Vec2(u.Pos.X+nx*offset,u.Pos.Y+ny*offset);
                    if(!CanStand(u,spot) || !ClearApproach(u,u.Pos,spot) ||
                        places.Exists(q=>Vec2.Distance(spot,q)<1.05) ||
                        State.Units.Exists(v=>v!=u && v.Hp>0 && v.Role!=UnitRole.Boat &&
                            (v.Side==side || IsVisible(side,v.Pos)) &&
                            Vec2.Distance(spot,v.Pos)<BodyRadius(u.Role)+BodyRadius(v.Role)+.05))continue;
                    places.Add(spot);
                    helpers.Add(u);
                    found=true;
                    break;
                }
                if(!found)return "两侧空间不足，请改线";
            }
            if(helpers.Count+1!=units.Count)return "让行人数变化，请重新确认";
            slots=places.ToArray();
            if(!commit)return "";
            SaveOrders(side,units);
            var wait=new TacticalWait {
                Side=side,Ticket=NewTicket(side),Leader=ram.Id,
                First=TacticalIds(helpers),ReturnSlots=helpers.ConvertAll(u=>u.Pos).ToArray(),
                Gate=gate?.Id,Goal=end,Deadline=State.Tick+180
            };
            ResetOrder(ram);
            ram.TacticalTicket=wait.Ticket;
            ram.Order=CommandType.Guard;
            for(int i=0;i<helpers.Count;i++)MoveExactly(helpers[i],slots[i],wait.Ticket,true);
            (State.TacticalWaits??=new List<TacticalWait>()).Add(wait);
            return "";
        }

        // The authored crossings are three cells wide. March via their two
        // ramps in the same lanes, then fan out to the already allocated slots.
        void PrepareCrossing(List<SimUnit> units, Vec2 center)
        {
            if (units.Count < 3) return;
            Vec2 start=FormationCenter(units);
            int dir=Math.Sign(center.X-start.X);
            if(dir==0)return;
            int first=dir>0?27:FordMapSim.Width-28;
            int second=FordMapSim.Width-1-first;
            foreach(int x in new[]{first,second})
            {
                if((x-start.X)*dir<4 || (center.X-x)*dir<4)continue;
                int row=Map.BridgeRows[0];
                double best=double.PositiveInfinity;
                foreach(int y in Map.BridgeRows)
                {
                    double distance=Vec2.Distance(start,new Vec2(x,y))+Vec2.Distance(center,new Vec2(x,y));
                    if(distance<best){row=y;best=distance;}
                }
                // Match each exit lane to the final slots, avoiding cross traffic on the far bank.
                var ordered=units.FindAll(u=>u.Role!=UnitRole.Boat && (x-u.Pos.X)*dir>=4 &&
                    (u.Waypoints[0].X-x)*dir>=4);
                ordered.Sort((a,b)=>
                {
                    int rank=a.Waypoints[a.Waypoints.Count-1].Y.CompareTo(b.Waypoints[b.Waypoints.Count-1].Y);
                    return rank!=0 ? rank : a.Id.CompareTo(b.Id);
                });
                for(int i=0;i<ordered.Count;i++)
                {
                    var u=ordered[i];
                    double lane=row+(3*i/ordered.Count-1)*1.15;
                    Vec2 enter=new Vec2(x-4*dir,lane),exit=new Vec2(x+4*dir,lane);
                    if(!Map.WalkSegment(enter,exit,u.Role,State.Tick))continue;
                    int at=u.Waypoints.Count-1;
                    u.Waypoints.Insert(at,enter);
                    u.Waypoints.Insert(at+1,exit);
                    u.CrossingOrder=true;
                }
            }
        }

        bool WaitForBridgeExit(SimUnit u)
        {
            if(u.WaypointIndex%2==0 || u.WaypointIndex>=u.Waypoints.Count-1)return false;
            var entrance=u.Waypoints[u.WaypointIndex-1];
            if(Vec2.Distance(entrance,u.Pos)>1.5)return false;
            var exit=u.Waypoints[u.WaypointIndex];
            bool blocked = !CanStand(u,exit);
            Within(_targets,exit,1.3);
            foreach(var other in _targets)
            {
                if(other.Role==UnitRole.Boat || other.Hp<=0)continue;
                if(other.Side==u.Side ? other.Stationary<3 : !IsVisible(u.Side,other.Pos))continue;
                blocked = true;
                break;
            }
            if (!blocked) return false;
            // Debounce for the entire bridge, not once for every waiting soldier.
            if (++u.BlockedTicks == 12 && !State.Events.Exists(e => e.Side == u.Side &&
                e.Code == "blocked" && State.Tick - e.Tick < 100 && Vec2.Distance(e.Pos,exit) < 3))
                Emit(u.Side,"blocked","桥口受阻，后队等候。可重新画线改道",exit);
            return true;
        }

        // Only the authoritative host advances these dependencies. They survive
        // a save while the camera and selection can change independently.
        void StepTactics()
        {
            var tasks=State.TacticalWaits;
            if(tasks==null || tasks.Count==0)return;
            for(int i=tasks.Count-1;i>=0;i--)
            {
                var t=tasks[i];
                if(t.Leader!=0)
                {
                    if(!StepPassage(t)) continue;
                }
                else
                {
                    bool interrupted=State.Tick>t.Deadline,ready=true;
                    int first=0,remaining=0;
                    foreach(var u in State.Units)
                    {
                        if(u.TacticalTicket!=t.Ticket || u.Side!=t.Side || u.Hp<=0)continue;
                        if(Array.IndexOf(t.First,u.Id)>=0)
                        {
                            first++;
                            if(u.Order!=CommandType.Guard)ready=false;
                        }
                        else remaining++;
                    }
                    interrupted|=first!=t.First.Length || remaining!=t.Second.Length;
                    if(!ready && !interrupted)continue;
                    if(!interrupted)
                    {
                        var waiting=State.Units.FindAll(u=>u.Side==t.Side && u.TacticalTicket==t.Ticket &&
                            u.Hp>0 && Array.IndexOf(t.Second,u.Id)>=0);
                        if(waiting.Exists(u=>!CanStand(u,t.Goal)))interrupted=true;
                        else SendLeg(t.Side,waiting,t.Goal,0);
                    }
                    Emit(t.Side,interrupted?"blocked":"rally",interrupted?
                        "水陆协同中断，后队原地待命":"前队已到，后队出发",t.Goal);
                }
                foreach(var u in State.Units)if(u.Side==t.Side && u.TacticalTicket==t.Ticket)u.TacticalTicket=0;
                tasks.RemoveAt(i);
            }
        }

        bool StepPassage(TacticalWait t)
        {
            var ram=State.Units.Find(u=>u.Id==t.Leader && u.Side==t.Side && u.Hp>0 && u.TacticalTicket==t.Ticket);
            bool cancel=ram==null || State.Tick>t.Deadline;
            if(!cancel && !t.Started)
            {
                bool waiting=false;
                foreach(var u in State.Units)
                {
                    if(u.Hp<=0 || !InPassage(ram,t.Goal,u))continue;
                    if(u.Side==t.Side && u.TacticalTicket==t.Ticket)waiting=true;
                    else if(u.Side==t.Side || IsVisible(t.Side,u.Pos))cancel=true;
                }
                if(waiting && !cancel)return false;
                var gate=string.IsNullOrEmpty(t.Gate)?null:State.Buildings.Find(b=>b.Id==t.Gate && b.Hp>0 &&
                    b.Side!=t.Side && IsVisible(t.Side,b.Pos));
                if(!string.IsNullOrEmpty(t.Gate) && gate==null)cancel=true;
                foreach(var b in State.Buildings)
                    if(b!=gate && KnownBlock(ram,b) && Intersects(ram.Pos,t.Goal,b.Pos,
                        BodyRadius(ram.Role)+FordEconomySim.BuildRadius(b.Kind)))cancel=true;
                if(!cancel)
                {
                    if(gate!=null)
                    {
                        ram.Order=CommandType.Focus;
                        ram.TargetBuildingId=gate.Id;
                        ram.LastSeen=gate.Pos;
                    }
                    else MoveExactly(ram,t.Goal,t.Ticket);
                    t.Started=true;
                    t.Deadline=State.Tick+1100;
                }
            }
            bool done=true;
            for(int j=0;j<t.First.Length;j++)
            {
                var u=State.Units.Find(v=>v.Side==t.Side && v.Id==t.First[j] && v.TacticalTicket==t.Ticket && v.Hp>0);
                if(u==null)continue; // A manual order is always final.
                Vec2 back=t.ReturnSlots[j];
                if(!cancel && ram.Order!=CommandType.Guard && !ram.Engaged &&
                    (Intersects(ram.Pos,t.Goal,back,1.3) || Vec2.Distance(ram.Pos,back)<1.3))
                {
                    done=false;
                    continue;
                }
                if(CanStand(u,back) && (ram==null || Vec2.Distance(ram.Pos,back)>BodyRadius(ram.Role)+BodyRadius(u.Role)))
                    MoveExactly(u,back,0,true);
                else ResetOrder(u);
            }
            if(cancel)Emit(t.Side,"blocked","开道中断，让行部队归位",t.Goal);
            return done;
        }
    }
}
