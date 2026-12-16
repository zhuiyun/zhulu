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

        public void RefreshVision()
        {
            if (State.ExploredBits == null || State.ExploredBits.Length != 2 * VisionWords)
                State.ExploredBits = new int[2 * VisionWords];
            Array.Clear(_visible, 0, _visible.Length);
            foreach (var b in State.Buildings)
                if (b.Hp > 0 && b.Side < 2 && b.Ready) Reveal(b.Side, b.Pos, b.Kind == "tower" ? 11 : b.Kind == "base" ? 10 : 6);
            foreach (var u in State.Units)
                if (u.Hp > 0 && u.Side < 2) Reveal(u.Side, u.Pos, u.Role == UnitRole.Scout || u.Kind == "watch" && u.Stationary >= 20 ? 10 : u.Role == UnitRole.Builder ? 5 : 8);
            for (int i = 0; i < _visible.Length; i++) State.ExploredBits[i] |= _visible[i];
        }

        private void Reveal(int side, Vec2 eye, int radius)
        {
            const int width = FordMapSim.Width;
            int cell = FordMapSim.Index(eye);
            int key = cell + FordMapSim.CellCount * (radius + (State.Tick >= FordMapSim.LowTideTick ? 12 : 0));
            if (!_views.TryGetValue(key, out int[] mask))
            {
                if (_views.Count > 4096) _views.Clear();
                int x0 = cell % width, y0 = cell / width;
                var origin = new Vec2(x0, y0);
                if (Map.SampleHeight(x0, y0, State.Tick) > 1) radius += 2;
                var cells = new List<int>();
                for (int y = Math.Max(0, y0 - radius); y <= Math.Min(FordMapSim.Height - 1, y0 + radius); y++)
                for (int x = Math.Max(0, x0 - radius); x <= Math.Min(width - 1, x0 + radius); x++)
                {
                    int r2 = (x-x0)*(x-x0) + (y-y0)*(y-y0);
                    if (r2 > radius * radius) continue;
                    if (r2 > 9 && (Map.TerrainAt(x, y, State.Tick) == TerrainType.Forest || !SightLine(origin, new Vec2(x, y)))) continue;
                    cells.Add(y * width + x);
                }
                mask = cells.ToArray();
                _views[key] = mask;
            }
            int start = side * VisionWords;
            foreach (int i in mask) _visible[start + (i >> 5)] |= 1 << (i & 31);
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
