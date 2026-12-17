using System;
using System.Collections.Generic;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // Return the actual footprint even on a terrain, labor or budget error
        // so the preview can mark the rejected line and show its full price.
        public string PreviewConstruction(int side, SimCommand cmd, out Vec2[] sites, out int[] turns)
        {
            sites = Array.Empty<Vec2>();
            turns = Array.Empty<int>();
            string error = EconomyError(side, cmd, out _);
            if (error != "") return error;
            if (cmd.Type != CommandType.Build) return "请选择建造指令";
            return BuildCommand(State.Players[side], cmd, false, out sites, out turns);
        }

        static bool Wall(string kind) => kind is "wall" or "palisade";

        static bool BlocksDoor(Vec2 gate, int turns, string kind, Vec2 other)
        {
            if (!Wall(kind)) return false;
            double dx = Math.Abs(gate.X - other.X), dy = Math.Abs(gate.Y - other.Y);
            return (turns & 1) == 0 ? dx == 2 && dy == 0 : dy == 2 && dx == 0;
        }

        // Only snap to one's own walls and gates. Never ask about unseen enemy
        // sites, even when determining how many segments a player can afford.
        bool Anchor(int side, ref Vec2 pos, bool allowNearby)
        {
            SimBuilding anchor = null;
            foreach (var b in State.Buildings)
            {
                if (b.Side != side || b.Hp <= 0 || !(Wall(b.Kind) || b.Kind == "gate")) continue;
                if (b.Pos.Equals(pos)) return true;
                if (allowNearby && anchor == null && Vec2.Distance(b.Pos, pos) <= 1) anchor = b;
            }
            if (anchor == null) return false;
            pos = anchor.Pos;
            return true;
        }

        string WallLine(int side, Vec2 start, Vec2 end, int rotation, out Vec2[] sites, out int[] turns)
        {
            sites = Array.Empty<Vec2>();
            turns = Array.Empty<int>();
            bool fromWall = Anchor(side, ref start, true);
            bool toWall = Anchor(side, ref end, true);
            // Center spacing is twice BuildRadius. Keep a snapped endpoint fixed,
            // round the other toward it and ignore a one-cell finger drift.
            int dx = (int)(end.X - start.X) / 2;
            int dy = (int)(end.Y - start.Y) / 2;
            if (toWall)
            {
                var aligned = new Vec2(end.X - 2 * dx, end.Y - 2 * dy);
                if (fromWall && !start.Equals(aligned)) return "两端墙段未对齐，请调整起点";
                start = aligned;
            }
            bool verticalFirst = (rotation & 1) != 0;
            int first = Math.Abs(verticalFirst ? dy : dx);
            int last = Math.Abs(dx) + Math.Abs(dy);
            var positions = new List<Vec2>();
            var directions = new List<int>();
            for (int i = 0; i <= last; i++)
            {
                bool vertical = i < first || first == last ? verticalFirst : !verticalFirst;
                // Existing gates are preserved, not replaced or charged again.
                if (!Anchor(side, ref start, false))
                {
                    if (positions.Count >= 24) return "一次最多连建24段";
                    positions.Add(start);
                    directions.Add(last == 0 ? rotation : (rotation & 2) + (vertical ? 0 : 1));
                }
                if (vertical) start.Y += 2 * Math.Sign(dy);
                else start.X += 2 * Math.Sign(dx);
            }
            if (positions.Count == 0) return "此处已有城防";
            sites = positions.ToArray();
            turns = directions.ToArray();
            return "";
        }

        string BuildCommand(PlayerState p, SimCommand cmd, bool apply, out Vec2[] sites, out int[] turns)
        {
            sites = Array.Empty<Vec2>();
            turns = Array.Empty<int>();
            string kind = cmd.Kind;
            if (Array.IndexOf(BuildableKinds, kind) < 0) return "请选择可建造的建筑";
            if (cmd.QuarterTurns < 0 || cmd.QuarterTurns > 3) return "建筑方向无效";
            int n = cmd.Points?.Length ?? 0;
            if (n > 2 || n == 2 && !Wall(kind)) return "仅城墙和木栅栏可拖动连建";
            for (int i = 0; i < n; i++)
                if (!FordMapSim.IsValid(cmd.Points[i])) return "选址超出地图";

            string error;
            if (n == 2)
            {
                error = WallLine(p.Side, SnapSite(cmd.Points[0]), SnapSite(cmd.Points[1]), cmd.QuarterTurns,
                    out sites, out turns);
                if (error != "") return error;
            }
            else
            {
                Vec2 pos;
                if (n == 1) pos = SnapSite(cmd.Points[0]);
                else if (!FindAutomaticSite(p.Side, kind, cmd.QuarterTurns, out pos))
                    return "暂无合适空地，试试开拓视野或手动选址";
                sites = new[] { pos };
                turns = new[] { cmd.QuarterTurns };
            }

            var card = Cost[kind];
            int credit = p.CreditKind == kind && State.Tick < p.CreditUntil ? p.CreditMetal : 0;
            error = Budget(p, card, false, credit, sites.Length);
            if (error != "") return error;

            // Check the entire order before spending, reserving IDs or moving
            // workers. A two-cell orthogonal path never overlaps itself.
            bool assigned = cmd.UnitIds?.Length > 0;
            var workers = GatheringMode || assigned ? new SimUnit[sites.Length] : null;
            for (int i = 0; i < sites.Length; i++)
            {
                error = SiteError(p.Side, kind, sites[i], turns[i]);
                if (error != "") return n == 2 ? $"第{i + 1}段 · {error}" : error;
                if (workers == null) continue;
                workers[i] = BuilderFor(p.Side, sites[i], cmd.UnitIds, null, assigned && cmd.Append);
                if (workers[i] == null) return "请选择能抵达此处且未在施工的农民";
            }
            if (!apply) return "";

            // Freeze eligible helpers before the first foundation makes them
            // busy. Queue later segments by ID, including automatic laborers.
            var crew = assigned ? new List<SimUnit>() : null;
            if (assigned)
                foreach (var u in State.Units)
                    if (u.Side == p.Side && u.Hp > 0 && Laborer(u) && !WorkInterrupted(u) &&
                        (cmd.Append || u.Work != "build") && Array.IndexOf(cmd.UnitIds, u.Id) >= 0)
                        crew.Add(u);
            Budget(p, card, true, credit, sites.Length);
            if (credit > 0) { p.CreditKind = ""; p.CreditMetal = 0; }
            for (int i = 0; i < sites.Length; i++)
            {
                var site = new SimBuilding {
                    Id = "b" + State.NextBuildingId++, Pos = sites[i], Side = p.Side, Kind = kind,
                    Hp = card.MaxHp, MaxHp = card.MaxHp, LeftSeconds = card.TrainSeconds,
                    PaidMetal = Math.Max(0, card.MetalCost - (i == 0 ? credit : 0)), QuarterTurns = turns[i]
                };
                State.Buildings.Add(site);
                // Clear only the occupied footprint, not the neighboring wall
                // segments or the independent industrial salvage records.
                for (int r = State.Ruins.Count - 1; r >= 0; r--)
                {
                    var old = State.Ruins[r];
                    if (Vec2.Distance(old.Pos, site.Pos) < BuildRadius(old.Kind) + BuildRadius(kind))
                        State.Ruins.RemoveAt(r);
                }
                if (workers == null) continue;
                if (assigned)
                {
                    foreach (var u in crew)
                        if (u == workers[i] || CanReachSite(u, site.Pos)) Enlist(u, site);
                }
                else Enlist(workers[i], site);
                site.Paused = site.WorkerId == 0 || site.Paused;
            }
            return "";
        }

        void Enlist(SimUnit worker, SimBuilding site)
        {
            if (worker.Work == "build") site.WaitingWorkers.Add(worker.Id);
            else AssignWorker(worker, site);
        }
    }
}
