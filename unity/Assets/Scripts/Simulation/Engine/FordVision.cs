using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class SimState
    {
        public int[] ExploredBits = new int[2 * FordGameHost.VisionWords];
    }

    public sealed partial class FordGameHost
    {
        public const int VisionWords = (FordMapSim.CellCount + 31) / 32;
        private readonly int[] _visible = new int[VisionWords * 2];
        private readonly Dictionary<int, int[]> _views = new Dictionary<int, int[]>();

        public bool IsExplored(int side, Vec2 pos) => State != null && TestBit(State.ExploredBits, side, pos);
        public bool IsVisible(int side, Vec2 pos) => State != null && TestBit(_visible, side, pos);

        private static bool TestBit(int[] bits, int side, Vec2 pos)
        {
            if (side < 0 || side > 1 || !FordMapSim.IsValid(pos)) return false;
            int i = FordMapSim.Index(pos);
            return (bits[side * VisionWords + (i >> 5)] & (1 << (i & 31))) != 0;
        }

        public static bool HeavyFog(long tick, uint seed) =>
            tick >= 1200 && (unchecked(((uint)(tick/1200) + seed) * 2654435761u) >> 29) == 3;

        private int VisionLoss()
        {
            long phase = State.Tick % 7200;
            return (phase >= 2400 && phase < 4800 ? 2 : 0) + (HeavyFog(State.Tick, State.Config.Seed) ? 2 : 0);
        }

        public void RefreshVision()
        {
            if (State.ExploredBits == null || State.ExploredBits.Length != 2 * VisionWords)
                State.ExploredBits = new int[2 * VisionWords];
            CalculateVision(State.SpectatorMask);
            for (int i = 0; i < _visible.Length; i++) State.ExploredBits[i] |= _visible[i];
        }

        // Zero is the normal simulation. A projected frame must never reconstruct
        // enemy exploration from the few enemy units visible to its recipient.
        private void CalculateVision(int observerMask)
        {
            Array.Clear(_visible, 0, _visible.Length);
            int loss = VisionLoss();
            foreach (var b in State.Buildings)
            {
                if (b.Hp <= 0 || b.Side >= 2 || !b.Ready) continue;
                if (observerMask != 0 && (b.Kind == "trap" || (observerMask & (1 << b.Side)) == 0)) continue;
                int radius = b.Kind == "beacon" ? 14 + Math.Max(0, b.Level - 1)
                    : b.Kind == "tower" ? 11 : b.Kind == "base" ? 10 : 6;
                Reveal(b.Side, b.Pos, radius - (b.Kind == "beacon" ? loss / 2 : loss));
            }
            foreach (var u in State.Units)
            {
                if (u.Hp <= 0 || u.Side >= 2) continue;
                if (observerMask != 0 && (observerMask & (1 << u.Side)) == 0) continue;
                bool scout = u.Role == UnitRole.Scout;
                int radius = scout ? 10 : u.Role == UnitRole.Builder ? 5 : 8;
                if (u.Kind == "watch" && u.Stationary >= 20)
                {
                    // A halted watch cart keeps local coverage and surveys a 90° arc.
                    int facing = (int)Math.Round(Math.Atan2(Math.Sin(u.Facing),Math.Cos(u.Facing)) * 4 / Math.PI);
                    Reveal(u.Side, u.Pos, 14 - loss / 2, (facing + 8) % 8);
                }
                Reveal(u.Side, u.Pos, Math.Max(3, radius - (scout ? loss / 2 : loss)));
            }
        }

        private void Reveal(int side, Vec2 eye, int radius, int facing = -1)
        {
            const int width = FordMapSim.Width;
            int cell = FordMapSim.Index(eye);
            int key = cell + FordMapSim.CellCount * (radius + 32 * (facing + 1) + (State.Tick >= FordMapSim.LowTideTick ? 320 : 0));
            if (!_views.TryGetValue(key, out int[] mask))
            {
                if (_views.Count > 4096) _views.Clear();
                int x0 = cell % width, y0 = cell / width;
                var origin = new Vec2(x0, y0);
                if (Map.SampleHeight(x0, y0, State.Tick) > 1) radius += 2;
                double fx = Math.Cos(facing * Math.PI / 4), fy = Math.Sin(facing * Math.PI / 4);
                // Emit only nonempty words so a shared cell mask takes few ORs per viewer.
                var words = new List<int>();
                int last = -1;
                for (int y = Math.Max(0, y0 - radius); y <= Math.Min(FordMapSim.Height - 1, y0 + radius); y++)
                for (int x = Math.Max(0, x0 - radius); x <= Math.Min(width - 1, x0 + radius); x++)
                {
                    int r2 = (x-x0)*(x-x0) + (y-y0)*(y-y0);
                    if (r2 > radius * radius) continue;
                    if (facing >= 0 && fx * (x-x0) + fy * (y-y0) + 1e-8 < Math.Sqrt(.5 * r2)) continue;
                    if (r2 > 9 && (Map.TerrainAt(x, y, State.Tick) == TerrainType.Forest || !SightLine(origin, new Vec2(x, y)))) continue;
                    int index = y * width + x;
                    if (last != (index >> 5))
                    {
                        last = index >> 5;
                        words.Add(last);
                        words.Add(0);
                    }
                    words[words.Count - 1] |= 1 << (index & 31);
                }
                mask = words.ToArray();
                _views[key] = mask;
            }
            int start = side * VisionWords;
            for (int i = 0; i < mask.Length; i += 2) _visible[start + mask[i]] |= mask[i+1];
        }

        private bool SightLine(Vec2 a, Vec2 b)
        {
            double from = Map.SampleHeight(a.X, a.Y, State.Tick) + 1, to = Map.SampleHeight(b.X, b.Y, State.Tick) + 1;
            int steps = (int)Math.Ceiling(Vec2.Distance(a, b));
            for (int s = 1; s < steps; s++)
            {
                double t = s / (double)steps;
                double x = a.X + (b.X-a.X)*t, y = a.Y + (b.Y-a.Y)*t;
                TerrainType type = Map.TerrainAt(x, y, State.Tick);
                if (type == TerrainType.Cliff || type == TerrainType.Forest && steps > 3 ||
                    Map.SampleHeight(x, y, State.Tick) > from + (to - from)*t) return false;
            }
            return true;
        }
    }
}
