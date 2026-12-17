using System;

namespace Zhulu.Simulation
{
    public static partial class FordEconomySim
    {
        public static int SupplyRadius(int level) => 14 + 4 * level;
        public static int SupportRadius(int level) => 5 + Math.Max(0, level - 1);

        // Round transport per soldier, exactly as in the actual supply ledger.
        static int TransportCost(int upkeep) => (upkeep + 3) / 4;

        readonly struct SupplyCoverage
        {
            readonly SimState state;
            readonly int side;
            readonly Vec2 home;
            readonly bool hasDepot;

            public SupplyCoverage(SimState state, int side)
            {
                this.state = state;
                this.side = side;
                home = default;
                hasDepot = false;
                foreach (var b in state.Buildings)
                {
                    if (b.Side != side || b.Hp <= 0 || !b.Ready) continue;
                    if (b.Kind == "base") home = b.Pos;
                    if (b.Kind is "granary" or "relayPost") hasDepot = true;
                }
            }

            public bool NeedsTransport(Vec2 pos)
            {
                if (state.Config.Front || Vec2.Distance(pos, home) <= 36) return false;
                if (hasDepot)
                    foreach (var b in state.Buildings)
                        if (b.Side == side && b.Hp > 0 && b.Ready && (b.Kind is "granary" or "relayPost") &&
                            Vec2.Distance(pos, b.Pos) <= SupplyRadius(b.Level)) return false;
                return true;
            }
        }

        // This is a steady-state projection only. No queue is ever billed here.
        // Use rally positions, then a controlled dispatch point or production site.
        // Actual exit offsets, blocked routes and future movements are unknown.
        public readonly struct RecruitmentForecast
        {
            public readonly int Income, Active, Queued;
            readonly Era era;
            readonly bool transport;

            public RecruitmentForecast(SimState state, SimBuilding producer, int income, int active)
            {
                Income = income;
                Active = active;
                era = state.Config.Era;
                int side = producer.Side;
                var coverage = new SupplyCoverage(state, side);
                transport = coverage.NeedsTransport(producer.HasRally ? producer.Rally : producer.Pos);
                int queued = 0;
                foreach (var b in state.Buildings)
                {
                    if (b.Side != side || !b.Ready || b.Hp <= 0 || b.Queue.Count == 0) continue;
                    bool remote = coverage.NeedsTransport(b.HasRally ? b.Rally : b.Pos);
                    foreach (var q in b.Queue)
                    {
                        int rate = GetCard(state, q.Kind)?.Upkeep(era) ?? 0;
                        bool delivery = remote;
                        if (!b.HasRally && q.Site >= 0)
                        {
                            int index = ControlsStation(state, side, q.Site) ? q.Site : q.Backup;
                            if (ControlsStation(state, side, index))
                                delivery = coverage.NeedsTransport(state.Points[index].Pos);
                        }
                        queued += rate + (delivery ? TransportCost(rate) : 0);
                    }
                }
                Queued = queued;
            }

            public int BatchCost(UnitCard card, int quantity)
            {
                int rate = card.Upkeep(era);
                return quantity * (rate + (transport ? TransportCost(rate) : 0));
            }

            public int NetAfter(UnitCard card, int quantity) => Income - Active - Queued - BatchCost(card, quantity);
        }

        public static int TransportSavings(SimState state, SimBuilding depot)
        {
            if (depot.Kind != "granary" && depot.Kind != "relayPost" || !depot.Ready || depot.Hp <= 0 ||
                depot.Level >= 3 || state.Config.Front) return 0;
            var coverage = new SupplyCoverage(state, depot.Side);
            int saved = 0;
            foreach (var u in state.Units)
                if (u.Side == depot.Side && u.Hp > 0 &&
                    Vec2.Distance(depot.Pos, u.Pos) <= SupplyRadius(depot.Level + 1) && coverage.NeedsTransport(u.Pos))
                    saved += TransportCost(GetCard(state, u.Kind)?.Upkeep(state.Config.Era) ?? 0);
            return saved;
        }
    }
}
