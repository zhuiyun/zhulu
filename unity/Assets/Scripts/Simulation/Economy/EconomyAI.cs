using System;
using System.Collections.Generic;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        static readonly string[] EconomicStudies = { "craft", "march", "care" };
        static readonly string[] RecruitRotation = {
            "guard", "bow", "scout", "pike", "guard", "bow", "medic", "breaker", "cavalry",
            "banner", "guard", "guide", "drum", "bow", "courier", "pike", "watch", "wagon", "road"
        };

        // Make decisions from own stocks, active work and visible opponents.
        // All jobs go through Submit so the computer pays the same prices as the player.
        void ThinkEconomy(int side)
        {
            var p = State.Players[side];
            var home = EconomyHome(side);
            if (home == null) return;
            var workers = new List<SimUnit>();
            int military = 0, staff = 0, camps = 0, towers = 0, workshops = 0, mines = 0;
            int rush = 0, mounted = 0, archers = 0, pikes = 0, busyCamps = 0, labor = 0;
            int spear = 0, bow = 0, cavalry = 0, shield = 0, siege = 0;
            bool fortified = false, readyShop = false;
            int demand = TotalUpkeepPerMinute(State, side);
            void CountTroop(string kind)
            {
                military++;
                switch (GetCard(State, kind)?.BaseKind)
                {
                    case "pike": spear++; break;
                    case "bow": bow++; break;
                    case "cavalry": cavalry++; break;
                    case "guard": shield++; break;
                    case "breaker": siege++; break;
                }
            }
            // Use the scouts' last report, never the current position or type
            // of a unit that has disappeared into the fog.
            foreach (var contact in State.AiMemory)
            {
                if (contact.Side != side) continue;
                if (Vec2.Distance(home.Pos, contact.Pos) < 14) rush++;
                switch (GetCard(State, contact.Kind)?.BaseKind)
                {
                    case "cavalry": mounted++; break;
                    case "bow": archers++; break;
                    case "pike": pikes++; break;
                }
            }
            foreach (var u in State.Units)
            {
                if (u.Hp <= 0 || u.Side != side) continue;
                if (Laborer(u)) { if (GatheringMode) workers.Add(u); }
                else CountTroop(u.Kind);
            }
            staff = workers.Count;
            foreach (var b in State.Buildings)
            {
                if (b.Hp <= 0) continue;
                if (b.Side != side)
                {
                    if ((b.Kind == "tower" || b.Kind == "base") && IsVisible(side, b.Pos)) fortified = true;
                    continue;
                }
                if (b.Kind == "camp") { camps++; if (b.Queue.Count > 0) busyCamps++; }
                if (b.Kind == "mine") mines++;
                if (b.Kind == "workshop") { workshops++; readyShop |= b.Ready; }
                if (b.Kind == "tower") towers++;
                foreach (var q in b.Queue)
                {
                    if (q.Kind == "builder" || q.Kind == "mason") { if (GatheringMode) staff++; }
                    else CountTroop(q.Kind);
                    demand += GetCard(State, q.Kind).Upkeep(State.Config.Era);
                }
            }
            int style = (int)((State.Config.Seed % 3 + side) % 3);
            bool danger = rush > 0;
            bool siegeMode = GatheringMode || State.Config.Mode == MatchMode.Base;

            bool Order(CommandType type, string key, string id = null) =>
                Submit(side, new SimCommand { Type = type, Kind = key, BuildingId = id }) == "";

            bool Train(string kind, int desired = 1)
            {
                var c = GetCard(State, kind);
                if (!Available(State, side, c) || p.Level < c.RequiredLevel || p.Metal < c.MetalCost) return false;
                int upkeep = c.Upkeep(State.Config.Era);
                int reserve = danger || upkeep == 0 ? 0 : (demand + upkeep + 1) / 2;
                if (p.Food < c.FoodCost + reserve) return false;
                SimBuilding best = null;
                double shortest = double.MaxValue;
                foreach (var b in State.Buildings)
                {
                    if (b.Side != side || b.Hp <= 0 || !b.Ready || b.Kind != c.Building) continue;
                    // Leave room to respond to the next scout report. Two full
                    // queues can have very different times until the next slot.
                    if (b.Queue.Count > 1 || (b.Queue.Count == 1 && b.Queue[0].Blocked)) continue;
                    double wait = b.Queue.Count == 0 ? 0 : b.Queue[0].WorkSeconds / TrainingRate(b);
                    if (wait >= shortest || wait > (danger ? 25 : 9)) continue;
                    best = b;
                    shortest = wait;
                }
                if (best == null) return false;
                bool pair = desired >= 2 && best.Queue.Count == 0 &&
                    p.Food >= 2 * c.FoodCost + reserve + upkeep && p.Metal >= 2 * c.MetalCost;
                int count = pair ? 2 : 1;
                if (Submit(side, new SimCommand { Type = CommandType.Train, Kind = kind,
                    BuildingId = best.Id, Count = count }) != "") return false;
                if (upkeep != 0) p.ProductionIndex += count;
                return true;
            }

            // Buy against gaps in the deployed AND paid roster. When several
            // counters are needed, prefer the largest deficit. Guards absorb
            // arrows while cavalry is still locked behind the workshop.
            int needPikes = mounted - spear, needBows = pikes - bow;
            int needRiders = archers - cavalry - shield / 2;
            bool Counter()
            {
                int a = needPikes, b = needBows, c = needRiders;
                while (a > 0 || b > 0 || c > 0)
                {
                    if (a >= b && a >= c) { if (Train("pike", a)) return true; a = 0; }
                    else if (b >= c) { if (Train("bow", b)) return true; b = 0; }
                    else { if (Train("cavalry", c)) return true; c = 0; }
                }
                return needRiders > 0 && (!readyShop || p.Level < 3 || danger) && Train("guard", needRiders);
            }

            if (GatheringMode)
            {
                BalanceHarvest(p, workers);
                foreach (var w in workers) if (w.Work != "build") labor++;
                if (staff < 2) { Train("builder", 2 - staff); return; }
            }
            if (State.Config.Mode == MatchMode.Trade && string.IsNullOrEmpty(p.Charter) &&
                Order(CommandType.Charter, style == 1 ? "relay" : "guild", home.Id)) return;
            if (camps == 0) { Order(CommandType.Build, "camp"); return; }
            if (danger && Counter()) return;
            if (danger && military < rush + 1 && (Train("guard", rush - military) || Train("bow"))) return;
            if (!danger && GatheringMode)
            {
                int target = State.Config.Difficulty == 0 ? 4 : p.Level == 1 ? 5 : 6;
                if ((staff < 4 || (staff < target && military >= 2)) && Train("builder", target - staff)) return;
            }
            if (!danger && !GatheringMode && mines == 0 && Order(CommandType.Build, "mine")) return;
            // Rebuild the line after losses. Saving for an archer or a guard
            // prevents a low-income base from buying only the cheapest scout.
            if (!danger && spear + shield == 0 && needPikes <= 0) { Train("guard"); return; }
            if (!danger && bow == 0 && p.Metal >= GetCard(State, "bow").MetalCost && needPikes <= 0)
            {
                Train("bow");
                return;
            }
            bool unlockPikes = mounted > 0 && p.Level == 1 && military >= rush;
            if ((!danger || unlockPikes) && p.Level < 3 && p.UpgradeSeconds == 0 &&
                (military >= p.Level * 3 || unlockPikes))
            {
                if (Order(CommandType.Upgrade, style == 0 ? "expand" : "drill", home.Id)) return;
                if (p.Metal >= Cost[p.Level == 1 ? "upgrade" : "upgrade3"].MetalCost) return;
            }
            if (!danger && p.Level >= 2 && (military >= 4 || siegeMode && p.Level == 3 && military >= 2))
            {
                if (GatheringMode && mines == 0 && labor >= 2 && TryStrategicSite(p, home.Pos, "mine")) return;
                if (workshops == 0)
                {
                    if (Order(CommandType.Build, "workshop")) return;
                    if (p.Food < Cost["workshop"].FoodCost && p.Metal >= Cost["workshop"].MetalCost) return;
                }
            }
            if (towers == 0 && military >= 3 && (danger || (p.Level >= 2 && State.Config.Difficulty > 0)) &&
                TryStrategicSite(p, home.Pos, "tower")) return;
            if (!danger && GatheringMode && p.ResearchSeconds <= 0 && p.Techs.Count < p.Level &&
                (p.Plans > 0 || (military >= 7 && p.Food >= 380 && p.Metal >= 95)))
            {
                for (int i = 0; i < 3; i++)
                {
                    string key = EconomicStudies[(i + style) % 3];
                    if (!p.Techs.Contains(key) && Order(CommandType.Research, key)) return;
                }
            }
            if (!danger && p.Level >= 2 && camps < 2 && busyCamps == camps && p.Food >= demand + 320 &&
                Order(CommandType.Build, "camp")) return;
            if (!danger && Counter()) return;
            if (!danger && p.Level == 3 && readyShop && military >= 2)
            {
                string priority = (fortified || siegeMode) && siege == 0 ? "breaker" : needRiders > 0 ? "cavalry" : null;
                if (priority != null && p.Metal >= GetCard(State, priority).MetalCost)
                {
                    if (Train(priority) || p.Food < GetCard(State, priority).FoodCost + demand) return;
                }
            }
            if (p.Level >= 2 && p.ProductionIndex % 5 == 3)
                foreach (var card in Catalog.Values)
                    if (card.Faction == p.Faction && Train(card.Kind)) return;
            for (int offset = 0; offset < RecruitRotation.Length; offset++)
                if (Train(RecruitRotation[(p.ProductionIndex + offset + style) % RecruitRotation.Length])) return;
        }

        // Place a tower on the approach actually under attack. For a depot,
        // maximize the return distance saved on visible, unexhausted nodes.
        bool TryStrategicSite(PlayerState p, Vec2 home, string kind)
        {
            var cost = Cost[kind];
            if (p.Food < cost.FoodCost || p.Metal < cost.MetalCost) return false;
            bool tower = kind == "tower";
            int side = p.Side;
            double best = 0;
            Vec2 chosen = default;
            for (int forward = -5; forward <= 11; forward++)
            for (int y = -12; y <= 12; y++)
            {
                var pos = new Vec2(home.X + (side == 0 ? forward : -forward), home.Y + y);
                if (!IsVisible(side, pos)) continue;
                double score = 0;
                if (tower)
                {
                    score = 14 - Math.Abs(forward - 6) - Math.Abs(y);
                    foreach (var contact in State.AiMemory)
                    {
                        if (contact.Side != side) continue;
                        double distance = Vec2.Distance(contact.Pos, pos);
                        if (distance <= 8 && SightLine(pos, contact.Pos)) score += 32 - distance;
                    }
                }
                else
                {
                    foreach (var node in State.Resources)
                    {
                        if (node.Left <= 0 || !IsVisible(side, node.Pos)) continue;
                        double gain = Vec2.Distance(home, node.Pos) - Vec2.Distance(pos, node.Pos);
                        score += Math.Max(0, gain) * Math.Min(node.Left, 600);
                    }
                }
                if (score <= best || SiteError(side, kind, pos) != "") continue;
                if (GatheringMode && BuilderFor(side, pos, null, null) == null) continue;
                best = score;
                chosen = pos;
            }
            return best > 0 && Submit(side, new SimCommand {
                Type = CommandType.Build, Kind = kind, Points = new[] {chosen}
            }) == "";
        }

        void BalanceHarvest(PlayerState p, List<SimUnit> workers)
        {
            int miners = 0;
            foreach (var u in workers)
                if (State.Resources.Exists(r => r.Id == u.ResourceId && r.Kind == "ore" && r.Left > 0)) miners++;
            int desired = workers.Count < 2 || (p.Metal > 225 && p.Food < 200) ? 0 :
                p.Metal > 135 ? 1 : (workers.Count >= 6 || (p.Metal < (p.Level == 1 ? 30 : 65) && workers.Count >= 4)) ? 2 : 1;
            foreach (var u in workers)
            {
                if (u.Work == "build" || u.Engaged || u.GatherTicks > 0 || u.Load > 0) continue;
                var current = State.Resources.Find(r => r.Id == u.ResourceId && r.Left > 0);
                if (current != null)
                {
                    if (current.Kind == "ore" ? miners <= desired : miners >= desired) continue;
                    if (!State.Buildings.Exists(b => b.Side == p.Side && b.Ready && (b.Kind == "mine" || b.Kind == "base") &&
                        Vec2.Distance(u.Pos, b.Pos) <= 5)) continue;
                }
                SimResource best = null;
                double score = double.MaxValue;
                foreach (var node in State.Resources)
                {
                    if (node.Left <= 0 || (node.Pos.X < 42) != (p.Side == 0)) continue;
                    double cost = Vec2.Distance(node.Pos, u.Pos) * .25 + ((miners < desired) == (node.Kind == "ore") ? 0 : 80);
                    double route = double.MaxValue;
                    foreach (var b in State.Buildings)
                        if (b.Side == p.Side && b.Ready && (b.Kind == "mine" || b.Kind == "base"))
                            route = Math.Min(route, Vec2.Distance(b.Pos, node.Pos));
                    cost += route;
                    foreach (var w in workers) if (w.ResourceId == node.Id) cost += 1.3;
                    if (cost < score) { score = cost; best = node; }
                }
                if (best == null || best == current) continue;
                if (Submit(p.Side, new SimCommand { Type = CommandType.Gather, UnitIds = new [] {u.Id}, TargetId = best.Id }) != "") continue;
                if (current?.Kind == "ore") miners--;
                if (best.Kind == "ore") miners++;
            }
        }
    }
}
