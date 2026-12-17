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
            "banner", "lightHorse", "guide", "drum", "crossbow", "courier", "pike", "watch", "wagon", "road", "ram"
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
            int spear = 0, bow = 0, cavalry = 0, shield = 0, siege = 0, armor = 0, ships = 0, enemyShips = 0;
            int scouts = 0;
            bool fortified = false, readyShop = false, readyYard = false;
            bool expanding = false;
            int doctrine = Doctrine(State.Config, side);
            var built = new HashSet<string>();
            int demand = TotalUpkeepPerMinute(State, side);
            void CountTroop(string kind)
            {
                military++;
                switch (GetCard(State, kind)?.BaseKind)
                {
                    case "pike": spear++; break;
                    case "bow": case "crossbow": bow++; break;
                    case "cavalry": case "lightHorse": cavalry++; break;
                    case "guard": shield++; break;
                    case "breaker": case "ram": siege++; break;
                    case "gunboat": ships++; break;
                    case "scout": case "guide": scouts++; break;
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
                    case "cavalry": case "lightHorse": mounted++; break;
                    case "bow": case "crossbow": archers++; break;
                    case "pike": pikes++; break;
                    case "guard": armor++; break;
                    case "gunboat": enemyShips++; break;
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
                    if ((b.Kind is "tower" or "base" or "wall" or "palisade") && IsVisible(side, b.Pos)) fortified = true;
                    continue;
                }
                built.Add(b.Kind);
                if (!b.Ready && (b.Kind is "farm" or "mine" or "house")) expanding = true;
                if (b.Kind == "camp") { camps++; if (b.Queue.Count > 0) busyCamps++; }
                if (b.Kind == "mine") mines++;
                if (b.Kind == "workshop") { workshops++; readyShop |= b.Ready; }
                if (b.Kind == "shipyard" && b.Ready) readyYard = true;
                if (b.Kind == "tower") towers++;
                foreach (var q in b.Queue)
                {
                    if (q.Kind == "builder" || q.Kind == "mason") { if (GatheringMode) staff++; }
                    else CountTroop(q.Kind);
                    demand += GetCard(State, q.Kind).Upkeep(State.Config.Era);
                }
            }
            int style = doctrine - 1;
            bool danger = rush > 0;
            bool siegeMode = GatheringMode || State.Config.Mode is MatchMode.Base or MatchMode.Siege;
            int net = PassiveFoodPerMinute(State, side) - demand;

            bool Order(CommandType type, string key, string id = null) =>
                Submit(side, new SimCommand { Type = type, Kind = key, BuildingId = id }) == "";

            // A purchase can be planned before it is affordable. A plan consumes
            // this decision only, so raids, lost facilities and food shortages
            // can interrupt saving without leaving a stale order in the queue.
            bool Train(string kind, int desired = 1, bool save = false)
            {
                var c = GetCard(State, kind);
                if (!Available(State, side, c) || p.Level < c.RequiredLevel) return false;
                if ((c.BaseKind is "guide" or "scout") &&
                    (danger || military < 5 || scouts >= Math.Max(1, military / 9))) return false;
                int upkeep = c.Upkeep(State.Config.Era);
                int reserve = danger || upkeep == 0 ? 0 : (demand + upkeep + 1) / 2 + p.SupplyDebt;
                bool shortfall = p.Food < c.FoodCost + reserve || p.Metal < c.MetalCost;
                if (shortfall && (!save || danger || p.SupplyDebt > 0 || (net <= 0 && labor < 2) ||
                    c.MetalCost - p.Metal > (GatheringMode ? 10 : 20))) return false;
                SimBuilding best = null;
                double earliest = double.MaxValue;
                foreach (var b in State.Buildings)
                {
                    if (b.Side != side || b.Hp <= 0 || !b.Ready || !CanTrain(b.Kind, c)) continue;
                    // Leave room to respond to the next scout report. Two full
                    // queues can have very different times until the next slot.
                    if (b.Queue.Count > 1 || (b.Queue.Count == 1 && b.Queue[0].Blocked)) continue;
                    double rate = TrainingRate(b);
                    double wait = b.Queue.Count == 0 ? 0 : b.Queue[0].WorkSeconds / rate;
                    double completion = wait + TrainingWork(b,c,p) / rate;
                    if (completion >= earliest || wait > (danger ? 25 : 9)) continue;
                    best = b;
                    earliest = completion;
                }
                if (best == null) return false;
                if (shortfall) return true;
                bool pair = desired >= 2 && best.Queue.Count == 0 &&
                    p.Food >= 2 * c.FoodCost + reserve + upkeep && p.Metal >= 2 * c.MetalCost;
                int count = pair ? 2 : 1;
                if (Submit(side, new SimCommand { Type = CommandType.Train, Kind = kind,
                    BuildingId = best.Id, Count = count }) != "") return false;
                if (upkeep != 0) p.ProductionIndex += count;
                return true;
            }

            bool Recruit(string kind, int desired = 1) => Train(kind, desired, save: true);

            bool ImproveFarm()
            {
                foreach (var b in State.Buildings)
                    if (b.Side == side && b.Kind == "farm" && b.Ready && b.Hp > 0 && b.Level < 3 &&
                        Order(CommandType.Improve, "", b.Id)) return true;
                return false;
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
                    if (a >= b && a >= c) { if (Recruit("pike", a)) return true; a = 0; }
                    else if (b >= c) { if (Recruit("bow", b)) return true; b = 0; }
                    else { if (Recruit("cavalry", c) || Recruit("lightHorse", c)) return true; c = 0; }
                }
                if (armor > bow + 1 && Recruit("crossbow", armor - bow)) return true;
                return needRiders > 0 && (!readyShop || p.Level < 3 || danger) && Recruit("guard", needRiders);
            }

            if (GatheringMode)
            {
                BalanceHarvest(p, workers);
                foreach (var w in workers) if (w.Work != "build") labor++;
                if (staff < 2) { Train("builder", 2 - staff); return; }
            }
            if (State.Config.Mode == MatchMode.Trade && string.IsNullOrEmpty(p.Charter) &&
                Order(CommandType.Charter, doctrine == 6 ? "relay" : "guild", home.Id)) return;
            if (camps == 0) { Order(CommandType.Build, "camp"); return; }
            if (danger && Counter()) return;
            if (danger && military < rush + 1 && (Train("guard", rush - military) || Train("bow"))) return;
            if (!danger && GatheringMode)
            {
                int target = State.Config.Difficulty == 0 ? 4 : p.Level == 1 ? 5 : doctrine == 3 ? 8 : 6;
                if ((staff < 4 || (staff < target && military >= 2)) && Train("builder", target - staff)) return;
            }
            // River patrols are an opening for control and convoy doctrines.
            // Scouts get one short window to reveal a usable bank before we
            // spend the same stock on a mine. Reject debt or a weak land line.
            bool patrol = Map.HasWater && (doctrine == 5 || doctrine == 6) &&
                (State.Config.Mode == MatchMode.Trade || State.Config.Mode == MatchMode.Points &&
                    State.Config.Map is MapKind.Islands or MapKind.Bay);
            if (patrol && !danger && p.Level >= 2 && p.SupplyDebt == 0 && ships == 0 &&
                military >= 2 && spear + shield + bow + cavalry > 0)
            {
                var vessel = GetCard(State,"gunboat");
                var yard = Cost["shipyard"];
                if (net >= vessel.Upkeep(State.Config.Era) + 6)
                {
                    if (built.Contains("shipyard"))
                    {
                        if (!readyYard || Recruit("gunboat")) return;
                    }
                    else if (State.Tick <= 150 && military >= 6 && p.Metal >= yard.MetalCost + vessel.MetalCost &&
                        p.Food >= yard.FoodCost + Math.Max(demand, Catalog["guard"].FoodCost))
                    {
                        if (TryShipyard(side) || State.Tick < 150) return;
                    }
                }
            }
            if (!danger && !GatheringMode && mines == 0 && Order(CommandType.Build, "mine")) return;
            // Count prepaid troops before committing more food. A gathering
            // economy can live off deliveries, so require actual debt there.
            if (!danger && (p.SupplyDebt > 0 || (!GatheringMode && net < 0 && !expanding)))
            {
                if (!expanding)
                {
                    // Improving is immediate. Prefer a whole new farm for larger deficits.
                    bool smallGap = -net <= FarmFoodPerMinute(2) - FarmFoodPerMinute(1);
                    if (smallGap && ImproveFarm() || Order(CommandType.Build, "farm") ||
                        !smallGap && ImproveFarm() || Order(CommandType.Build, "house")) return;
                }
                if (p.SupplyDebt > 0)
                {
                    foreach (var b in State.Buildings)
                    {
                        if (b.Side != side || b.Queue.Count < 2) continue;
                        var last = b.Queue[b.Queue.Count - 1];
                        if (last.Kind == "builder" || last.Site >= 0) continue;
                        if (Submit(side, new SimCommand { Type = CommandType.Cancel, BuildingId = b.Id,
                            Slot = b.Queue.Count - 1, OrderId = last.Id }) == "") return;
                    }
                    return;
                }
            }
            // Rebuild the line with a mix of counter units and local specialists.
            int rotation = p.ProductionIndex + style;
            if (!danger && spear + shield == 0)
            {
                if ((needPikes > 0 || rotation % 3 == 1) && Recruit("pike")) return;
                if (needRiders > 0 && cavalry == 0 && (Recruit("lightHorse") || Recruit("cavalry"))) return;
                if (Recruit("palace") || Recruit("guard")) return;
            }
            if (!danger && bow == 0 && needPikes <= 0 &&
                (Recruit("tide") || Recruit("crossbow") || Recruit("bow"))) return;
            // A secure start can afford a farm before a workshop. At low net
            // income this pays for the next reinforcement instead of using up
            // all new food on armies that barely cover their own upkeep.
            if (!danger && !GatheringMode && !expanding && military >= 6 && mines > 0 &&
                net < 90 && !built.Contains("farm") && Order(CommandType.Build, "farm")) return;
            bool unlockPikes = mounted > 0 && p.Level == 1 && military >= rush;
            if ((!danger || unlockPikes) && p.Level < 3 && p.UpgradeSeconds == 0 &&
                (military >= p.Level * 3 || unlockPikes))
            {
                if (Order(CommandType.Upgrade, doctrine == 3 || doctrine == 6 ? "expand" : "drill", home.Id)) return;
                if (p.Metal >= Cost[p.Level == 1 ? "upgrade" : "upgrade3"].MetalCost) return;
            }
            if (!danger && p.Level >= 2 && (military >= 3 || siegeMode && p.Level == 3 && military >= 2))
            {
                if (GatheringMode && mines == 0 && labor >= 2 && TryStrategicSite(p, home.Pos, "mine")) return;
                // On an open field a faster counter to the visible line is
                // worth more than a siege shop or a tower back at the base.
                if (workshops == 0 && (siegeMode || !built.Contains("archery") && !built.Contains("stable")))
                {
                    string site = siegeMode ? "workshop" : doctrine == 4 || needRiders > 0 ? "stable" :
                        doctrine == 5 || armor > bow ? "archery" : "workshop";
                    if (Order(CommandType.Build, site)) return;
                    if (p.Food < Cost[site].FoodCost && p.Metal >= Cost[site].MetalCost) return;
                }
            }
            if (towers == 0 && military >= 3 && (danger || ((siegeMode || doctrine == 2) && p.Level >= 2 && State.Config.Difficulty > 0)) &&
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
            // Use the nearby river to contest crossings only once scouts have
            // actually uncovered enough bank for a yard and a launch point.
            if (!danger && p.Level >= 2 && military >= 5 && (doctrine == 5 || doctrine == 6 || enemyShips > 0))
            {
                if (built.Contains("shipyard"))
                {
                    if (ships <= enemyShips && Recruit("gunboat")) return;
                }
                else if (State.Tick % 100 == 10 && p.Food >= 250 + demand / 2 && p.Metal >= 50 &&
                         TryShipyard(side)) return;
            }
            // Invest in a specialized building only after securing a front line.
            if (!danger && p.Level >= 2 && military >= 3 && p.Food > 250 + demand / 2)
            {
                string desired = armor >= 3 ? "archery" : doctrine switch {
                    1 => "smith", 2 => "clinic", 3 => "market", 4 => "stable",
                    5 => "archery", 6 => "relayPost", _ => "drillGround"
                };
                if (!built.Contains(desired) && Order(CommandType.Build, desired)) return;
                if (p.Food > 500 + demand && State.Config.Difficulty > 0)
                    foreach (var b in State.Buildings)
                        if (b.Side == side && b.Ready && b.Level < 3 && (b.Kind == desired || b.Kind == "tower") &&
                            Order(CommandType.Improve, "", b.Id)) return;
            }
            if (!danger && p.Level >= 2)
            {
                if ((fortified || doctrine == 1) && siege == 0 && p.Level == 2 && Recruit("ram")) return;
                if (doctrine == 4 && cavalry * 3 < military && Recruit("lightHorse")) return;
                if (doctrine == 5 && bow * 3 < military && Recruit("crossbow")) return;
            }
            if (!danger && p.Level == 3 && readyShop && military >= 2)
            {
                string priority = (fortified || siegeMode) && siege == 0 ? "breaker" : needRiders > 0 ? "cavalry" : null;
                if (priority != null && Recruit(priority)) return;
            }
            if (p.Level >= 2 && p.ProductionIndex % 4 == 2)
                foreach (var card in Catalog.Values)
                    if (card.Faction == p.Faction && Recruit(card.Kind)) return;
            for (int offset = 0; offset < RecruitRotation.Length; offset++)
                if (Recruit(RecruitRotation[(rotation + offset) % RecruitRotation.Length])) return;
        }

        bool TryShipyard(int side)
        {
            if (!Map.HasWater) return false;
            // Prefer a short trip to the crossing, but do not exclude a remote
            // clearing when dense trees prevent construction by the bridge.
            double best = double.MaxValue;
            Vec2 chosen = default;
            for (int y = 2; y < FordMapSim.Height-2; y++)
            {
                int distance = FordMapSim.Height;
                foreach (int crossing in Map.BridgeRows) distance = Math.Min(distance, Math.Abs(y - crossing));
                if (distance < 3 || distance >= best) continue;
                for (int x = 15; x <= 26; x++)
                {
                    var pos = Mirror(side, new Vec2(x,y));
                    double cost = distance + Vec2.Distance(pos, Home(side)) * .2;
                    if (cost >= best || !IsVisible(side,pos) || SiteError(side,"shipyard",pos) != "") continue;
                    if (GatheringMode && BuilderFor(side,pos,null,null) == null) continue;
                    best = cost;
                    chosen = pos;
                }
            }
            return best < double.MaxValue && Submit(side, new SimCommand {
                Type = CommandType.Build, Kind = "shipyard", Points = new[] { chosen }
            }) == "";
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
                    if (node.Left <= 0 || (node.Pos.X < 42) != (p.Side == 0) || !IsVisible(p.Side, node.Pos)) continue;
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
