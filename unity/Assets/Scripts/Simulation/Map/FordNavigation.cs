using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class FordMapSim
    {
        public static int Index(Vec2 position) => ClampCell(Column(position.X), Row(position.Y));
        private static Vec2 Center(int cell) => new Vec2(cell % Width, cell / Width);

        // Identify each waterway once. A ford is still navigable after low tide.
        // The arch spans the river while its two bank-side ramps stay on land.
        readonly int[] _waterway = new int[CellCount];
        readonly List<List<int>> _riverCells = new List<List<int>>();
        public bool HasWater => _riverCells.Count != 0;

        void BuildWaterways(bool canyon)
        {
            _riverCells.Clear();
            Array.Clear(_waterway, 0, _waterway.Length);
            if (canyon) return;
            var frontier = new Queue<int>();
            void Visit(int id)
            {
                if (_waterway[id] != 0) return;
                int x = id % Width;
                var terrain = _layers[0][id];
                if (terrain != TerrainType.Water && !(terrain == TerrainType.Bridge &&
                    Math.Abs(Math.Min(x, Width-1-x) - 27) <= 3)) return;
                _waterway[id] = _riverCells.Count + 1;
                frontier.Enqueue(id);
            }
            for (int i=0; i<CellCount; i++)
            {
                Visit(i);
                if (frontier.Count == 0) continue;
                var reach = new List<int>();
                while (frontier.Count != 0)
                {
                    int id = frontier.Dequeue();
                    reach.Add(id);
                    if (id % Width > 0) Visit(id-1);
                    if (id % Width < Width-1) Visit(id+1);
                    if (id >= Width) Visit(id-Width);
                    if (id < CellCount-Width) Visit(id+Width);
                }
                _riverCells.Add(reach);
            }
        }

        public bool CanSail(Vec2 p, long tick) => IsValid(p) && _waterway[Index(p)] != 0 &&
            Speed(UnitRole.Boat, TerrainAt(p.X,p.Y,tick)) > 0;

        internal Vec2 SailSlot(Vec2 origin, Vec2 target, HashSet<int> taken = null)
        {
            int channel = _waterway[Index(origin)];
            if (channel == 0) return origin;
            int goal = Index(target);
            if (IsValid(target) && _waterway[goal] == channel && (taken == null || !taken.Contains(goal))) return target;
            int best = -1;
            double least = double.PositiveInfinity;
            foreach (int id in _riverCells[channel-1])
            {
                if (taken != null && taken.Contains(id)) continue;
                var p = Center(id);
                double dx = target.X-p.X, dy = target.Y-p.Y;
                double d = dx*dx + dy*dy;
                if (d < least) { least = d; best = id; }
            }
            return best < 0 ? origin : Center(best);
        }

        // Expand symmetric squares. When a river or a crowd displaces a slot, choose
        // the closest free cell. Ties resolve in stable grid order.
        public Vec2 SnapToLand(Vec2 p, UnitRole role, long tick, HashSet<int> taken = null)
        {
            if (!IsValid(p)) p = new Vec2(Math.Clamp(double.IsNaN(p.X) ? 42 : p.X, 0, Width - 1),
                                        Math.Clamp(double.IsNaN(p.Y) ? 25 : p.Y, 0, Height - 1));
            int cell = Index(p);
            if ((taken == null || !taken.Contains(cell)) && CanWalk(p.X, p.Y, role, tick)) return p;
            int cx = cell % Width, cy = cell / Width, best = -1;
            double least = double.PositiveInfinity;
            for (int r = 1; r < Width && r - 0.5 <= least; r++)
            {
                for (int y = Math.Max(0, cy - r); y <= Math.Min(Height - 1, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x <= Math.Min(Width - 1, cx + r); x++)
                {
                    if (Math.Abs(x - cx) != r && Math.Abs(y - cy) != r) continue;
                    int id = x + Width * y;
                    if (taken != null && taken.Contains(id) || !CanWalk(x, y, role, tick)) continue;
                    double distance = Vec2.Distance(p, new Vec2(x, y));
                    if (distance < least) { least = distance; best = id; }
                }
            }
            return best >= 0 ? Center(best) : taken == null ? p : SnapToLand(p, role, tick);
        }

        // Test each crossed grid boundary, including the adjacent cells at a corner.
        public bool WalkSegment(Vec2 a, Vec2 b, UnitRole role, long tick)
        {
            if (!CanWalk(a.X, a.Y, role, tick) || !CanWalk(b.X, b.Y, role, tick)) return false;
            int x = Column(a.X), y = Row(a.Y), tx = Column(b.X), ty = Row(b.Y);
            int sx = Math.Sign(tx - x), sy = Math.Sign(ty - y);
            while (x != tx || y != ty)
            {
                double hx = x == tx ? double.PositiveInfinity : (x + sx * 0.5 - a.X) / (b.X - a.X);
                double hy = y == ty ? double.PositiveInfinity : (y + sy * 0.5 - a.Y) / (b.Y - a.Y);
                bool stepX = hx <= hy + Eps, stepY = hy <= hx + Eps;
                if (stepX && stepY &&
                    (!CanWalk(x + sx, y, role, tick) || !CanWalk(x, y + sy, role, tick))) return false;
                if (stepX) x += sx;
                if (stepY) y += sy;
                if (!CanWalk(x, y, role, tick)) return false;
            }
            return true;
        }

        // One workspace per match. An indexed min heap supports decrease-key on
        // Unity's .NET Standard profile without allocating a node for each visit.
        private readonly double[] _cost = new double[CellCount], _priority = new double[CellCount];
        private readonly int[] _prev = new int[CellCount], _heap = new int[CellCount], _slot = new int[CellCount];
        private int _count;

        private bool Earlier(int a, int b) => _priority[a] < _priority[b] || _priority[a] == _priority[b] && a < b;
        private void Queue(int cell, double priority)
        {
            _priority[cell] = priority;
            int i = _slot[cell] < 0 ? _count++ : _slot[cell];
            while (i > 0 && Earlier(cell, _heap[(i - 1) / 2]))
            {
                _heap[i] = _heap[(i - 1) / 2];
                _slot[_heap[i]] = i;
                i = (i - 1) / 2;
            }
            _heap[i] = cell;
            _slot[cell] = i;
        }

        private int Pop()
        {
            int first = _heap[0], tail = _heap[--_count], i = 0;
            while (2 * i + 1 < _count)
            {
                int ch = 2 * i + 1;
                if (ch + 1 < _count && Earlier(_heap[ch + 1], _heap[ch])) ch++;
                if (!Earlier(_heap[ch], tail)) break;
                _heap[i] = _heap[ch];
                _slot[_heap[i]] = i;
                i = ch;
            }
            _heap[i] = tail;
            _slot[tail] = i;
            _slot[first] = -2;
            return first;
        }

        public bool PlanRoute(List<Vec2> route, Vec2 from, Vec2 to, UnitRole role, long tick,
            HashSet<int> avoid = null)
        {
            route.Clear();
            if (!IsValid(from) || !IsValid(to)) return false;
            if (role == UnitRole.Boat)
            {
                if (!CanSail(from,tick)) return false;
                to = SailSlot(from,to);
            }
            else to = SnapToLand(to, role, tick);
            if ((avoid == null || avoid.Count == 0) && WalkSegment(from, to, role, tick)) { route.Add(to); return true; }
            int start = Index(from), end = Index(to);
            Array.Fill(_slot, -1);
            _count = 0;
            _cost[start] = 0;
            _prev[start] = -1;
            Queue(start, 0);
            double fastest = Speed(role, role == UnitRole.Boat ? TerrainType.Water : TerrainType.Plain);
            while (_count > 0)
            {
                int cell = Pop();
                if (cell == end)
                {
                    // Preserve bends and directed entry/exit on bridges. Moving from
                    // a fractional start to its cell centre avoids grazing a bank.
                    route.Add(to);
                    int prevDir = 0;
                    for (int c = end; c != start; c = _prev[c])
                    {
                        int dir = c - _prev[c];
                        if (dir != prevDir && !Center(c).Equals(to)) route.Add(Center(c));
                        prevDir = dir;
                    }
                    if (!Center(start).Equals(from)) route.Add(Center(start));
                    route.Reverse();
                    return true;
                }
                int x = cell % Width, y = cell / Width;
                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(Height - 1, y + 1); ny++)
                for (int nx = Math.Max(0, x - 1); nx <= Math.Min(Width - 1, x + 1); nx++)
                {
                    int next = nx + ny * Width;
                    if (_slot[next] == -2 || role == UnitRole.Boat && _waterway[next] == 0) continue;
                    if (avoid != null && avoid.Contains(next)) continue;
                    bool diagonal = nx != x && ny != y;
                    double speed = Speed(role, _layers[Phase(tick)][next]);
                    if (speed <= 0 || diagonal && (!CanWalk(nx, y, role, tick) || !CanWalk(x, ny, role, tick))) continue;
                    if (diagonal && avoid != null && (avoid.Contains(nx + y * Width) || avoid.Contains(x + ny * Width))) continue;
                    double cost = _cost[cell] + (diagonal ? 1.414213562373095 : 1.0) / speed;
                    if (_slot[next] >= 0 && cost >= _cost[next]) continue;
                    _cost[next] = cost;
                    _prev[next] = cell;
                    Queue(next, cost + Vec2.Distance(Center(next), Center(end)) / fastest);
                }
            }
            return false;
        }
    }
}
