using System;

namespace Zhulu.Simulation
{
    public sealed partial class SimPoint
    {
        public int Active = -1, Challenger = -1, FlagSide = -1;
        public long FlagUntil;
    }

    public sealed partial class SimCart
    {
        public int Lane, Challenger = -1;
        public double Progress;
        public long Expires;
        public bool Moving, Contested;
    }

    public sealed partial class PlayerState
    {
        public int TwoTicks, ThreeTicks;
        public long RaiseFlagAt;
    }

    public sealed partial class FordGameHost
    {
        private int Presence(Vec2 pos, double radius, bool waterSupport = false)
        {
            int mask = 0;
            foreach (var u in State.Units)
                if (u.Hp > 0 && u.Side < 2 && (waterSupport || u.Role != UnitRole.Boat) &&
                    string.IsNullOrEmpty(u.Work) && Vec2.Distance(u.Pos, pos) <= radius)
                    mask |= 1 << u.Side;
            return mask;
        }

        // Raising a flag is a passive result of controlling the capture circle.
        // An unattended flag can finish capturing, but never contests an enemy alone.
        private int FlagPresence(SimPoint point, int mask)
        {
            if (State.Config.Era != Era.Kingdom) return mask;
            int side = mask == 1 ? 0 : mask == 2 ? 1 : -1;
            if (point.FlagSide >= 0 && (State.Tick >= point.FlagUntil || side >= 0 && side != point.FlagSide))
            {
                int old = point.FlagSide;
                point.FlagSide = -1;
                point.FlagUntil = 0;
                Within(_targets, point.Pos, 4);
                if (_targets.Exists(a => a.Side == old && a.Kind == "banner"))
                    foreach (var ally in _targets)
                        if (ally.Side == old) ally.ProtectedUntil = Math.Max(ally.ProtectedUntil, State.Tick + 40);
            }
            if (side >= 0 && point.Owner != side && point.FlagSide < 0 && State.Players[side].RaiseFlagAt <= State.Tick)
            {
                int count = 0;
                bool banner = false;
                Within(_targets, point.Pos, 2.5);
                foreach (var ally in _targets)
                {
                    if (ally.Hp <= 0 || ally.Side != side || ally.Role == UnitRole.Boat || !string.IsNullOrEmpty(ally.Work)) continue;
                    count++;
                    if (ally.Kind == "banner" && ally.Stationary >= 10) banner = true;
                }
                if (banner || count >= 2 && State.Players[side].Level >= 2)
                {
                    point.FlagSide = side;
                    point.FlagUntil = State.Tick + 200;
                    State.Players[side].RaiseFlagAt = State.Tick + 750;
                    Emit(side, "flag", point.Name + "立旗 · 占领加速", point.Pos);
                }
            }
            return mask == 0 && point.FlagSide >= 0 ? 1 << point.FlagSide : mask;
        }

        private void StepObjectives()
        {
            foreach (var point in State.Points)
            {
                int mask = FlagPresence(point, Presence(point.Pos, 2.5));
                int side = mask == 1 ? 0 : mask == 2 ? 1 : -1;
                point.Contested = mask == 3;
                if (!point.Contested)
                {
                    if (side < 0 || side == point.Owner || point.Challenger >= 0 && point.Challenger != side)
                    {
                        point.Progress = Math.Max(0, point.Progress - (side < 0 ? 0.5 : 1));
                        if (point.Progress == 0) point.Challenger = -1;
                    }
                    else
                    {
                        point.Challenger = side;
                        point.Progress += point.FlagSide == side ? 1.25 : 1;
                        if (point.Progress >= 100)
                        {
                            point.Owner = point.Owner < 0 ? side : -1;
                            point.Progress = 0;
                            point.Challenger = -1;
                            Emit(-1, "capture", point.Name + (point.Owner < 0 ? "已中立" : "归属" + State.Players[side].Faction), point.Pos);
                        }
                    }
                }
                point.Active = point.Contested || side >= 0 && side != point.Owner ? -1 : point.Owner;
            }
            if (State.Config.Front || State.Config.Mode == MatchMode.Points)
            {
                if (State.Tick <= 1800) return;
                foreach (var player in State.Players)
                {
                    int count = 0;
                    foreach (var point in State.Points) if (point.Active == player.Side) count++;
                    bool single = State.Config.Front && Math.Min(State.Config.FrontAttack, State.Config.FrontDefense) == 1;
                    if ((count == 2 || single && count == 1) && ++player.TwoTicks == 10)
                    {
                        player.TwoTicks = 0;
                        State.Score[player.Side]++;
                    }
                    if (count == 3 && ++player.ThreeTicks == 20)
                    {
                        player.ThreeTicks = 0;
                        State.Score[player.Side] += 3;
                    }
                    State.Score[player.Side] = Math.Min(420, State.Score[player.Side]);
                }
            }
            else if (State.Config.Mode == MatchMode.Trade) StepCaravans();
        }

        private void StepCaravans()
        {
            if (State.Tick >= 400 && (State.Tick - 400) % 650 == 0)
            {
                int n = (int)((State.Tick - 400) / 650);
                bool flip = (unchecked(State.Config.Seed * 1664525u + (uint)(n/3) * 1013904223u) & 1) != 0;
                int lane = n % 3 == 0 ? 1 : (n % 3 == 1) == flip ? 2 : 0;
                var point = State.Points[lane];
                State.Carts.Add(new SimCart {
                    Id = n + 1, Name = point.Name + "商队", Lane = lane, Pos = point.Pos,
                    Value = State.Tick > 3600 && lane == 1 ? 2 : 1, Expires = State.Tick + 1200
                });
                Emit(-1, "trade", point.Name + "商队等待接应", point.Pos);
            }
            for (int index = State.Carts.Count - 1; index >= 0; index--)
            {
                var cart = State.Carts[index];
                if (State.Tick >= cart.Expires)
                {
                    State.Carts.RemoveAt(index);
                    Emit(-1, "trade", cart.Name + "超时撤离", cart.Pos);
                    continue;
                }
                int mask = Presence(cart.Pos, 3.5, true);
                int side = mask == 1 ? 0 : mask == 2 ? 1 : -1;
                cart.Contested = mask == 3;
                if (side < 0 || side == cart.Owner) { cart.Challenger = -1; cart.Progress = 0; }
                else
                {
                    if (cart.Challenger != side) { cart.Challenger = side; cart.Progress = 0; }
                    cart.Progress += cart.Owner < 0 ? 10.0 / 3 : 2;
                    if (cart.Progress >= 99.99999)
                    {
                        cart.Owner = side;
                        cart.Progress = 0;
                        cart.Challenger = -1;
                        Emit(-1, "trade", State.Players[side].Faction + "接管" + cart.Name, cart.Pos);
                    }
                }
                cart.Moving = side >= 0 && side == cart.Owner;
                if (!cart.Moving) continue;
                var p = State.Players[side];
                double distance = p.Charter == "relay" ? 0.085 : 0.068;
                // A central objective may have no bridge of its own. Stay on
                // the middle road until this lane reaches its nearest open crossing.
                int crossing = Map.CrossingFor(cart.Lane);
                if (Math.Abs(cart.Pos.Y - crossing) > 1e-8 && Math.Abs(cart.Pos.X - 42) < .01)
                {
                    cart.Pos = new Vec2(42, cart.Pos.Y + Math.Clamp(crossing - cart.Pos.Y, -distance, distance));
                    continue;
                }
                cart.Pos = new Vec2(cart.Pos.X + (side == 0 ? -distance : distance), cart.Pos.Y);
                if (cart.Pos.X > 14 && cart.Pos.X < 70) continue;
                State.Carts.RemoveAt(index);
                State.Score[side] += cart.Value;
                p.Food += cart.Lane == 0 ? 60 : cart.Lane == 1 ? 25 : 0;
                p.Metal += cart.Lane == 1 ? 8 : cart.Lane == 2 ? 20 : 0;
                Emit(-1, "trade", p.Faction + "交付 +" + cart.Value + " 票", cart.Pos);
            }
        }

        private void FinishMatch(int winner, string reason)
        {
            State.Winner = winner;
            State.ResultReason = reason;
            Emit(-1, "result", reason, new Vec2(42, 25));
        }

        private void ResolveWinner()
        {
            if (ResolveScenario()) return;
            var config = State.Config;
            MatchMode mode = config.Front ? MatchMode.Points : config.Mode;
            int west = 0, east = 0;
            foreach (var u in State.Units)
                if (u.Side == 0) west++;
                else if (u.Side == 1) east++;
            if (config.Front && (west == 0 || east == 0))
            {
                FinishMatch(west == east ? -1 : west > 0 ? 0 : 1, west == east ? "双方均无可用部队" : "一方已无可用部队");
                return;
            }
            double a = 0, b = 0;
            foreach (var building in State.Buildings)
                if (building.Kind == "base")
                {
                    if (building.Side == 0) a = building.Hp / building.MaxHp;
                    else if (building.Side == 1) b = building.Hp / building.MaxHp;
                }
            if (a <= 0 || b <= 0)
            {
                FinishMatch(a == b ? -1 : a > 0 ? 0 : 1, a == b ? "双方主基地同时失守" : "主基地失守");
                return;
            }
            int score = State.Score[0] - State.Score[1];
            int goal = mode == MatchMode.Trade ? 8 : 420;
            if ((mode == MatchMode.Trade || mode == MatchMode.Points) && Math.Max(State.Score[0], State.Score[1]) >= goal)
            {
                FinishMatch(score == 0 ? -1 : score > 0 ? 0 : 1, mode == MatchMode.Trade ? "商票达到 8" : "据点积分达到 420");
                return;
            }
            if (State.Tick < (mode == MatchMode.Lords ? 18000 : 12000)) return;
            int points = 0;
            foreach (var p in State.Points) points += p.Active == 0 ? 1 : p.Active == 1 ? -1 : 0;
            bool Decide(double difference, string reason)
            {
                if (difference == 0) return false;
                FinishMatch(difference > 0 ? 0 : 1, "时间到，" + reason + "领先");
                return true;
            }
            if (mode == MatchMode.Lords)
            {
                if (Decide(a-b, "主基地耐久比例") || Decide(State.Players[0].Cleared - State.Players[1].Cleared, "野外营地数")
                    || Decide(west-east, "剩余队伍")) return;
            }
            else if (mode == MatchMode.Base)
            {
                if (Decide(a-b, "主基地耐久比例") || Decide(points, "有效据点数")) return;
            }
            else if (Decide(score, mode == MatchMode.Trade ? "商票" : "据点积分") ||
                     Decide(points, "有效据点数") || Decide(a-b, "主基地耐久比例")) return;
            FinishMatch(-1, "时间到，各项持平");
        }
    }
}
