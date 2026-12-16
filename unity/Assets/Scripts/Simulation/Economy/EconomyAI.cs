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
            int rush = 0, mounted = 0, archers = 0, pikes = 0, queued = 0, labor = 0;
            int demand = TotalUpkeepPerMinute(State, side);
            foreach (var u in State.Units)
            {
                if (u.Hp <= 0 || u.Side == 2) continue;
                if (u.Side == side)
                {
                    if (GatheringMode && Laborer(u)) workers.Add(u);
                    else military++;
                }
                else if (IsVisible(side, u.Pos))
                {
                    if (Vec2.Distance(home.Pos, u.Pos) < 14) rush++;
                    string key = GetCard(State, u.Kind)?.BaseKind;
                    if (key == "cavalry" || key == "courier") mounted++;
                    if (key == "bow") archers++;
                    if (key == "pike") pikes++;
                }
            }
            staff = workers.Count;
            foreach (var b in State.Buildings)
            {
                if (b.Side != side || b.Hp <= 0) continue;
                if (b.Kind == "camp") camps++;
                if (b.Kind == "mine") mines++;
                if (b.Kind == "workshop") workshops++;
                if (b.Kind == "tower") towers++;
                foreach (var q in b.Queue)
                {
                    if (GatheringMode && q.Kind == "builder") staff++;
                    else military++;
                    queued++;
                    demand += GetCard(State, q.Kind).Upkeep(State.Config.Era);
                }
            }
            int style = (int)((State.Config.Seed % 3 + side) % 3);
            bool danger = rush > 0;

            bool Order(CommandType type, string key, string id = null) =>
                Submit(side, new SimCommand { Type = type, Kind = key, BuildingId = id }) == "";

            bool Train(string kind)
            {
                var c = GetCard(State, kind);
                if (!Available(State, side, c) || p.Level < c.RequiredLevel || p.Metal < c.MetalCost) return false;
                int upkeep = c.Upkeep(State.Config.Era);
                int reserve = danger || upkeep == 0 ? 0 : (demand + upkeep + 1) / 2;
                if (p.Food < c.FoodCost + reserve) return false;
                SimBuilding best = null;
                foreach (var b in State.Buildings)
                    if (b.Side == side && b.Hp > 0 && b.Ready && b.Kind == c.Building && b.Queue.Count < 2 &&
                        (best == null || b.Queue.Count < best.Queue.Count)) best = b;
                if (best == null || !Order(CommandType.Train, kind, best.Id)) return false;
                if (upkeep != 0) p.ProductionIndex++;
                return true;
            }

            if (GatheringMode)
            {
                BalanceHarvest(p, workers);
                foreach (var w in workers) if (w.Work != "build") labor++;
                if (staff < 2) { Train("builder"); return; }
            }
            if (State.Config.Mode == MatchMode.Trade && string.IsNullOrEmpty(p.Charter) &&
                Order(CommandType.Charter, style == 1 ? "relay" : "guild", home.Id)) return;
            if (camps == 0) { Order(CommandType.Build, "camp"); return; }
            if (danger && military < rush + 3 && (Train("guard") || Train("bow"))) return;
            if (!danger && GatheringMode)
            {
                int target = State.Config.Difficulty == 0 ? 4 : p.Level == 1 ? 5 : 6;
                if ((staff < 4 || (staff < target && military >= 2)) && Train("builder")) return;
            }
            if (!danger && !GatheringMode && mines == 0 && Order(CommandType.Build, "mine")) return;
            if (!danger && p.Level < 3 && p.UpgradeSeconds == 0 && military >= p.Level * 3)
            {
                if (Order(CommandType.Upgrade, style == 0 ? "expand" : "drill", home.Id)) return;
                if (p.Metal >= Cost[p.Level == 1 ? "upgrade" : "upgrade3"].MetalCost) return;
            }
            if (!danger && p.Level >= 2 && military >= 4)
            {
                if (GatheringMode && mines == 0 && labor >= 2 && Order(CommandType.Build, "mine")) return;
                if (workshops == 0 && Order(CommandType.Build, "workshop")) return;
            }
            if (towers == 0 && military >= 3 && (danger || (p.Level >= 2 && State.Config.Difficulty > 0)) &&
                Order(CommandType.Build, "tower")) return;
            if (!danger && GatheringMode && p.ResearchSeconds <= 0 && p.Techs.Count < p.Level &&
                (p.Plans > 0 || (military >= 7 && p.Food >= 380 && p.Metal >= 95)))
            {
                for (int i = 0; i < 3; i++)
                {
                    string key = EconomicStudies[(i + style) % 3];
                    if (!p.Techs.Contains(key) && Order(CommandType.Research, key)) return;
                }
            }
            if (!danger && p.Level == 3 && camps < 2 && queued >= 2 && p.Food > demand + 120 &&
                Order(CommandType.Build, "camp")) return;
            if (mounted > pikes + archers && Train("pike")) return;
            if (pikes > mounted + archers && Train("bow")) return;
            if (archers > pikes + mounted && Train("cavalry")) return;
            if (p.Level >= 2 && p.ProductionIndex % 5 == 3)
                foreach (var card in Catalog.Values)
                    if (card.Faction == p.Faction && Train(card.Kind)) return;
            for (int offset = 0; offset < RecruitRotation.Length; offset++)
                if (Train(RecruitRotation[(p.ProductionIndex + offset + style) % RecruitRotation.Length])) return;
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
