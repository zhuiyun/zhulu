using System;
using static Zhulu.Simulation.FordMapSim;

namespace Zhulu.Simulation
{
    public sealed partial class FordGameHost
    {
        // Preview only. Compare connected patches of walkable ground before and after a
        // placement. An existing pocket elsewhere should not cause a false warning.
        private int[] _fortRegions, _fortSearch;
        private bool[] _fortPlan;

        public bool EnclosesFort(int side, string kind, Vec2[] sites)
        {
            if (State == null || sites == null || sites.Length == 0 ||
                (kind != "wall" && kind != "palisade")) return false;
            _fortRegions ??= new int[CellCount];
            _fortSearch ??= new int[CellCount];
            _fortPlan ??= new bool[CellCount];
            const int impassableTerrain = -2;
            Array.Clear(_fortPlan, 0, CellCount);
            for (int i = 0; i < CellCount; i++)
                _fortRegions[i] = Map.CanWalk(i % Width, i / Width, UnitRole.Builder, State.Tick) ? 0 : impassableTerrain;

            // Include work already ordered, but never reveal enemy construction in fog.
            foreach (var b in State.Buildings)
            {
                if (b.Hp <= 0 || b.Side != side && !IsVisible(side, b.Pos)) continue;
                if (b.Kind == "wall" || b.Kind == "palisade" ||
                    b.Kind == "gate" && (b.Side != side || b.GateLocked))
                    Paint(b.Pos, false);
            }
            foreach (var pos in sites) Paint(pos, true);

            // Label all surviving areas with the plan applied. Then remove the new
            // barriers and check whether they were separating distinct areas.
            for (int i = 0; i < CellCount; i++)
                if (_fortRegions[i] == 0 && !_fortPlan[i]) Flood(i, i + 1);
            for (int i = 0; i < CellCount; i++)
                if (_fortRegions[i] == 0 && Flood(i, -1)) return true;
            return false;

            void Paint(Vec2 p, bool planned)
            {
                int center = Index(p);
                // A 1-grid wall plus the builder radius covers the four cardinal cells.
                Mark(center);
                if (center % Width != 0) Mark(center - 1);
                if (center % Width != Width - 1) Mark(center + 1);
                if (center >= Width) Mark(center - Width);
                if (center < CellCount - Width) Mark(center + Width);
                void Mark(int cell)
                {
                    if (_fortRegions[cell] == impassableTerrain) return;
                    if (planned) _fortPlan[cell] = true;
                    else _fortRegions[cell] = -1;
                }
            }

            bool Flood(int start, int label)
            {
                int tail = 1, neighbor = 0;
                _fortSearch[0] = start;
                _fortRegions[start] = label;
                for (int j = 0; j < tail; j++)
                {
                    int cell = _fortSearch[j];
                    bool left = cell % Width != 0, right = cell % Width != Width - 1;
                    bool up = cell >= Width, down = cell < CellCount - Width;
                    if (left && Visit(cell - 1) || right && Visit(cell + 1) ||
                        up && Visit(cell - Width) || down && Visit(cell + Width)) return true;

                    // A builder can move diagonally out of a wall corner. The
                    // nearest wall center is √2 away, above the 1.3 clearance.
                    if (left && up && Diagonal(cell, -1, -Width) ||
                        right && up && Diagonal(cell, 1, -Width) ||
                        left && down && Diagonal(cell, -1, Width) ||
                        right && down && Diagonal(cell, 1, Width)) return true;
                }
                // A wall one cell from the map boundary leaves isolated edge pixels
                // between adjacent segments. Those slivers have no usable exit.
                if (label > 0 && tail == 1 && (start < Width || start >= CellCount - Width ||
                    start % Width == 0 || start % Width == Width - 1)) _fortRegions[start] = -1;
                return false;

                // Do not cut terrain corners, matching WalkSegment.
                bool Diagonal(int cell, int dx, int dy) =>
                    _fortRegions[cell + dx] != impassableTerrain &&
                    _fortRegions[cell + dy] != impassableTerrain && Visit(cell + dx + dy);

                bool Visit(int cell)
                {
                    int region = _fortRegions[cell];
                    if (region == 0 && (label == -1 || !_fortPlan[cell]))
                    {
                        _fortRegions[cell] = label;
                        _fortSearch[tail++] = cell;
                    }
                    else if (label == -1 && region > 0)
                    {
                        if (neighbor != 0 && neighbor != region) return true;
                        neighbor = region;
                    }
                    return false;
                }
            }
        }
    }
}
