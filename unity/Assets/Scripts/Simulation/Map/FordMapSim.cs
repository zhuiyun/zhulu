using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    /// <summary>
    /// Authoritative 85x51 battlefield grid shared by terrain rendering, picking,
    /// A* pathfinding, fog-of-war occlusion and drawn-line tactical formations.
    /// </summary>
    public sealed partial class FordMapSim
    {
        public const int Width = 85;
        public const int Height = 51;
        public const int CellCount = Width * Height;
        public const long LowTideTick = 3600;
        private const double Eps = 1e-8;
        private static readonly int[] LegacyRows = { 7, 25, 43 };
        public int[] BridgeRows { get; private set; } = LegacyRows;
        public int CrossingFor(int lane)
        {
            int best=BridgeRows[0];
            foreach(int row in BridgeRows)
                if(Math.Abs(row-_lanes[lane]) < Math.Abs(best-_lanes[lane])) best=row;
            return best;
        }

        private readonly TerrainType[][] _layers = { new TerrainType[CellCount], new TerrainType[CellCount] };
        private readonly float[] _elev = new float[CellCount];
        private readonly byte[] _bridgeId = new byte[CellCount];
        private readonly float[][] _corners =
        {
            new float[(Width + 1) * (Height + 1)],
            new float[(Width + 1) * (Height + 1)]
        };

        private Era _era = Era.Kingdom;
        private double _bend = 1.7;
        private double _shift;

        private readonly int[] _lanes = { 7, 25, 43 };
        public Vec2 Objective(int index) => new Vec2(42, _lanes[index]);

        public void Configure(MapKind kind, uint seed, Era era, int layoutVersion = 2)
        {
            _era = era;
            bool variable = layoutVersion >= 2;
            bool fixedMap = !variable && (kind == MapKind.Valley || kind == MapKind.Ridge);
            bool rock = kind == MapKind.Ridge || kind == MapKind.Plateau || kind == MapKind.Qishan;
            uint rng = fixedMap ? 0u : seed;

            double NextRand()
            {
                rng = unchecked(rng * 1664525u + 1013904223u);
                return rng / 4294967296.0;
            }

            _shift = fixedMap ? 0.0 : NextRand() * 6.0;
            _bend = fixedMap ? 1.7 : 1.0 + NextRand() * 1.35;
            double dx = fixedMap ? 0.0 : NextRand() * 4.0 - 2.0;
            double dy = fixedMap ? 0.0 : NextRand() * 4.0 - 2.0;

            // Separate the seed-driven interior from the dry settlement footprints.
            Array.Copy(LegacyRows, _lanes, 3);
            BridgeRows = LegacyRows;
            if (variable)
            {
                uint style = unchecked((seed ^ ((uint)kind * 2654435761u)) * 2246822519u);
                int plan = (int)(style % 6);
                if(plan != 0)
                {
                    _lanes[0] += (int)(NextRand()*9)-4;
                    _lanes[1] += (int)(NextRand()*11)-5;
                    _lanes[2] += (int)(NextRand()*9)-4;
                }
                // Disputed high passes force a detour. A fourth crossing opens a flank.
                if (kind == MapKind.Qishan || plan == 1 || kind == MapKind.Ridge && plan < 4)
                    BridgeRows = new[] { _lanes[0], _lanes[2] };
                else if (kind == MapKind.Luoyang || kind == MapKind.Guandu || plan >= 4)
                {
                    int gap = _lanes[1]-_lanes[0] > _lanes[2]-_lanes[1] ? 0 : 1;
                    BridgeRows = new[] { _lanes[0], _lanes[1], _lanes[2], (_lanes[gap]+_lanes[gap+1])/2 };
                    Array.Sort(BridgeRows);
                }
                else BridgeRows = (int[])_lanes.Clone();
            }

            Array.Clear(_elev, 0, _elev.Length);
            Array.Clear(_bridgeId, 0, _bridgeId.Length);

            for (int i = 0; i < CellCount; i++)
            {
                int x = i % Width;
                int y = i / Width;
                int u = Math.Min(x, 84 - x);
                int cross = -1;
                for (int r = 0; r < BridgeRows.Length; r++)
                {
                    if (Math.Abs(y - BridgeRows[r]) <= 1) { cross = r; break; }
                }

                double center = 27.0 + Math.Sin((y - 7) * Math.PI / 18.0) * (_bend + 0.4 * Math.Cos(y * 0.69 + _shift))
                    + 0.42 * Math.Sin((y - 7) * Math.PI / 6.0);
                double gap = Math.Abs(u - center);
                double width = 3.0;
                if (cross < 0)
                {
                    if (kind == MapKind.Islands) width += 2.6 + 1.6 * Math.Sin(y * 0.46 + _shift);
                    if (kind == MapKind.Bay) width += Math.Max(0.0, y - 20) * 0.19;
                    if (kind == MapKind.Oasis)
                    {
                        double c = Math.Cos(y * 0.35 + _shift);
                        width = 1.2 + 1.1 * c * c;
                    }
                    if (kind == MapKind.Plateau || kind == MapKind.Ridge) width += 1.5 * Math.Sin(y * 0.47 + _shift);
                }

                bool channel = gap < width && u > 17 && u < 41;
                if (cross < 0 && kind == MapKind.Qishan) channel |= u >= 21 && u <= 32;
                if (cross < 0 && kind == MapKind.Luoyang) channel = gap < 1.9;
                if (cross < 0 && kind == MapKind.Changban) channel = gap < 1.4;
                bool ramp = cross >= 0 && Math.Abs(u - 27) <= 4;
                // Low tide exposes the riverbed below a bridge, never the deck.
                // Replacing its tile would strand carts already crossing at tick 3600.
                bool shoal = !ramp && channel && (!variable || !rock) && Math.Abs(y - 35.0 - 0.45 * (u - 27)) < 2.0;
                double h1 = 1.0 - Math.Pow((u - 35 - dx) / 6.0, 2) - Math.Pow((y - 16 - dy) / 7.0, 2);
                double h2 = 1.0 - Math.Pow((u - 20 + dx * 0.5) / 3.0, 2) - Math.Pow((y - 38 - dy) / 6.0, 2);
                if (kind == MapKind.Changban) h1 = Math.Max(h1, 1.0 - Math.Pow((u-35)/8.0,2) - Math.Pow((y-33-dy)/13,2));
                double hill = Math.Max(0.0, Math.Max(h1, h2));
                double patch = Math.Sin(0.6 * u + _shift) + Math.Sin(0.56 * y + dx) + 0.5 * Math.Cos((y + u) * 0.95 + dy);

                TerrainType type = TerrainType.Plain;
                if (ramp)
                {
                    type = TerrainType.Bridge;
                    _bridgeId[i] = (byte)(1 + cross + (x > 42 ? BridgeRows.Length : 0));
                    // Half-scale centreline samples of the authored stone arch.
                    _elev[i] = Math.Abs(u - 27) switch
                    {
                        0 => 0.40f, 1 => 0.38f, 2 => 0.27f, 3 => 0.15f, _ => 0.05f
                    };
                }
                else if (channel)
                {
                    type = rock ? TerrainType.Cliff : TerrainType.Water;
                    _elev[i] = (float)(rock ? 3.5 + 0.64 * patch : -0.42);
                }
                else if (variable
                    ? (u >= 18 && cross >= 0) || (u >= 6 && u < 18 && (Math.Abs(y-7)<=1 || Math.Abs(y-25)<=1 || Math.Abs(y-43)<=1)) ||
                      (u >= 41 && y >= _lanes[0] && y <= _lanes[2]) ||
                      (kind == MapKind.Luoyang && u >= 18 && (u%5==0 || y%7==0))
                    : (cross >= 0 && u >= 6) || (u >= 41 && y >= 7 && y <= 43))
                {
                    type = TerrainType.Road;
                }
                else if (u >= 18)
                {
                    if (kind == MapKind.Guandu && u>=31 && Math.Abs(y - 25) < 15 && patch > 0.12) type = TerrainType.Forest;
                    else if (hill > 0.0)
                    {
                        type = TerrainType.Slope;
                        _elev[i] = (float)(2.4 * hill * hill);
                    }
                    else if (kind == MapKind.Oasis && patch > 1.15)
                    {
                        type = TerrainType.Slope;
                        _elev[i] = (float)(0.5 * patch);
                    }
                    else if ((kind == MapKind.Forest && patch > -0.35) ||
                             (kind != MapKind.Oasis &&
                              (Math.Pow(u - 20, 2) + Math.Pow(y - 13 - dy, 2) * 0.8 < 9.0 ||
                               Math.Pow(u - 36 - dx, 2) + Math.Pow(y - 32, 2) * 0.6 < 18.0 ||
                               Math.Pow(u - 41, 2) + Math.Pow(y - 20 + dx, 2) < 11.0)))
                    {
                        type = TerrainType.Forest;
                    }
                    else if ((y >= 30 && y <= 40 && gap <= width + 2.5) || (kind == MapKind.River && patch > 0.98))
                    {
                        type = TerrainType.Mud;
                    }
                }

                _layers[0][i] = type;
                _layers[1][i] = shoal ? TerrainType.Ford : type;
            }

            if (variable && kind == MapKind.Forest)
            {
                // Keep the dense canopy between crossings. Each bank gets two
                // small, mirrored shipyard clearings alongside an actual water cell.
                ClearLanding(5);
                ClearLanding(39);
            }
            BuildWaterways(rock);
            for (int layer = 0; layer < 2; layer++)
            {
                for (int y = 0; y <= Height; y++)
                {
                    for (int x = 0; x <= Width; x++)
                    {
                        float a = AltitudeAt(ClampCell(x, y), layer);
                        float b = AltitudeAt(ClampCell(x - 1, y), layer);
                        float c = AltitudeAt(ClampCell(x, y - 1), layer);
                        float d = AltitudeAt(ClampCell(x - 1, y - 1), layer);
                        _corners[layer][y * (Width + 1) + x] = (a + b + c + d) * 0.25f;
                    }
                }
            }
        }

        private void ClearLanding(int startRow)
        {
            for (int row=startRow; row<=Math.Min(startRow+12,Height-3); row++)
            for (int x=18; x<=25; x++)
            {
                if (_layers[0][row*Width+x+3] != TerrainType.Water) continue;
                bool buildable = true;
                for (int y=row-1; y<=row+1; y++)
                for (int dx=-1; dx<=1; dx++)
                {
                    var ground = _layers[0][y*Width+x+dx];
                    if (ground==TerrainType.Road || ground==TerrainType.Bridge || ground==TerrainType.Water)
                        buildable=false;
                }
                if (!buildable) continue;
                for (int y=row-1; y<=row+1; y++)
                for (int dx=-1; dx<=1; dx++)
                {
                    int west=y*Width+x+dx, east=y*Width+Width-1-x-dx;
                    _layers[0][west]=_layers[1][west]=TerrainType.Plain;
                    _layers[0][east]=_layers[1][east]=TerrainType.Plain;
                    _elev[west]=_elev[east]=0;
                }
                return;
            }
        }

        private int Phase(long tick) => tick >= LowTideTick && _era != Era.Industry ? 1 : 0;

        private static int Column(double x) =>
            x <= 42.0 ? (int)Math.Floor(x + 0.5 + Eps) : 84 - (int)Math.Floor(84.0 - x + 0.5 + Eps);

        private static int Row(double y) => (int)Math.Floor(y + 0.5 + Eps);

        private static int ClampCell(int x, int y) =>
            Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1);

        public static bool IsValid(Vec2 p) =>
            !double.IsNaN(p.X) && !double.IsNaN(p.Y) && p.X >= 0.0 && p.Y >= 0.0 && p.X <= Width - 1 + Eps && p.Y <= Height - 1 + Eps;

        public TerrainType TerrainAt(double x, double y, long tick)
        {
            if (!IsValid(new Vec2(x, y))) return TerrainType.Water;
            return _layers[Phase(tick)][Row(y) * Width + Column(x)];
        }

        private float AltitudeAt(int idx, int layer) => _layers[layer][idx] == TerrainType.Ford ? -0.17f : _elev[idx];

        public double SampleHeight(double x, double y, long tick)
        {
            if (!IsValid(new Vec2(x, y))) return -0.42;
            int layer = Phase(tick);
            int a = Column(x);
            int b = Row(y);
            double h = AltitudeAt(b * Width + a, layer);
            double dx = x - a;
            double dy = y - b;
            double ax = Math.Abs(dx);
            double ay = Math.Abs(dy);
            if (ax < Eps && ay < Eps) return h;

            float[] v = _corners[layer];
            int c = b * (Width + 1) + a;
            if (ax >= ay)
            {
                int k = c + (dx > 0 ? 1 : 0);
                return h * (1.0 - 2.0 * ax) + v[k] * (ax - dy) + v[k + Width + 1] * (ax + dy);
            }
            int m = c + (dy > 0 ? Width + 1 : 0);
            return h * (1.0 - 2.0 * ay) + v[m] * (ay - dx) + v[m + 1] * (ay + dx);
        }

        public static double Speed(UnitRole role, TerrainType surface)
        {
            if (role == UnitRole.Boat)
                return surface switch
                {
                    TerrainType.Water => 1.25, TerrainType.Ford => .8, TerrainType.Bridge => .95, _ => 0
                };
            double baseSpeed = role switch
            {
                UnitRole.Scout => 1.5,
                UnitRole.Cavalry => 1.4,
                UnitRole.Bow => 0.95,
                UnitRole.Cart => 0.8,
                _ => 1.0
            };
            int mode = role == UnitRole.Cart ? 2 : role == UnitRole.Cavalry ? 1 : 0;
            double mult = surface switch
            {
                TerrainType.Road => 1.15,
                TerrainType.Plain or TerrainType.Bridge => 1.0,
                TerrainType.Slope => mode == 2 ? 0.65 : mode == 1 ? 0.80 : 0.90,
                TerrainType.Forest => mode == 2 ? 0.55 : mode == 1 ? 0.70 : 0.85,
                TerrainType.Mud => mode == 2 ? 0.50 : mode == 1 ? 0.65 : 0.80,
                TerrainType.Ford => mode == 2 ? 0.0 : mode == 1 ? 0.60 : 0.75,
                _ => 0.0
            };
            return baseSpeed * mult * 1.5;
        }

        public bool CanWalk(double x, double y, UnitRole role, long tick) =>
            role == UnitRole.Boat ? CanSail(new Vec2(x,y),tick) : Speed(role, TerrainAt(x, y, tick)) > 0.0;

        public static int TacticalTier(UnitRole role) => role switch
        {
            UnitRole.Guard or UnitRole.Scout => 0,
            UnitRole.Cavalry => 1,
            UnitRole.Bow => 2,
            _ => 3
        };

        /// <summary>
        /// Computes deterministic tactical formation slots with melee in front,
        /// cavalry on flanks/mid-front, archers behind, and support/siege in rear.
        /// Supports drawn 2-point battle lines.
        /// </summary>
        public Vec2[] ComputeDeployment(IReadOnlyList<SimUnit> members, Vec2 goal, UnitRole slowRole, long tick, FormationKind formation, Vec2[] line = null, bool reverseFront = false)
        {
            int n = members.Count;
            if (n == 0) return Array.Empty<Vec2>();

            int vessels = 0;
            for (int i=0; i<n; i++) if (members[i].Role == UnitRole.Boat) vessels++;
            if (vessels > 0 && vessels < n)
            {
                // Form each branch of a mixed order on its own traversable layer.
                // Preserve caller ordering so ids, routes, and formation slots stay aligned.
                var ships = new List<SimUnit>(vessels);
                var land = new List<SimUnit>(n-vessels);
                for (int i=0; i<n; i++)
                {
                    var unit = members[i];
                    if (unit.Role == UnitRole.Boat) ships.Add(unit);
                    else
                    {
                        if (land.Count==0 || Speed(unit.Role,TerrainType.Plain) < Speed(slowRole,TerrainType.Plain))
                            slowRole=unit.Role;
                        land.Add(unit);
                    }
                }
                var wet = ComputeDeployment(ships, goal, UnitRole.Boat, tick, formation, line, reverseFront);
                var dry = ComputeDeployment(land, goal, slowRole, tick, formation, line, reverseFront);
                var combined = new Vec2[n];
                int w=0, d=0;
                for (int i=0; i<n; i++) combined[i] = members[i].Role == UnitRole.Boat ? wet[w++] : dry[d++];
                return combined;
            }

            int side = members[0].Side;
            int dir = side == 1 ? -1 : 1;
            double ox = 0.0, oy = 0.0;
            for (int i = 0; i < n; i++) { ox += members[i].Pos.X / n; oy += members[i].Pos.Y / n; }

            var orderIdx = new int[n];
            for (int i = 0; i < n; i++) orderIdx[i] = i;
            Array.Sort(orderIdx, (a, b) =>
            {
                int cmp = TacticalTier(members[a].Role).CompareTo(TacticalTier(members[b].Role));
                return cmp != 0 ? cmp : members[a].Id.CompareTo(members[b].Id);
            });

            bool drawn = n > 1 && line != null && line.Length == 2 && Vec2.Distance(line[0], line[1]) >= 1.2;
            double lineLen = drawn ? Vec2.Distance(line[0], line[1]) : 0.0;
            int widthLimit = Math.Min(n, 16);
            double space = drawn
                ? Math.Clamp(lineLen / Math.Max(1, Math.Min(n, 18) - 1), 1.2, 1.9)
                : formation == FormationKind.Loose ? 2.55 : formation == FormationKind.Compact ? 1.2 : 1.45;
            // The first wave must leave enough space for the next one to pass
            // between its occupied slots after it fans out at the bridge exit.
            if (drawn && n >= 8 && vessels == 0)
            {
                double largest = .355;
                for (int i=0;i<n;i++) largest = Math.Max(largest, FordGameHost.BodyRadius(members[i].Role));
                space = Math.Max(space, largest * 4 + .18);
            }
            int across = drawn
                ? Math.Clamp((int)Math.Round(lineLen / space) + 1, 2, Math.Min(n, 18))
                : formation == FormationKind.Line ? widthLimit
                : formation == FormationKind.Column ? Math.Min(3, (int)Math.Ceiling((double)n / widthLimit))
                : formation == FormationKind.Wing ? Math.Min(n, 11)
                : (int)Math.Ceiling(Math.Sqrt(n));

            double fx, fy;
            if (drawn)
            {
                double lx = (line[1].X - line[0].X) / lineLen;
                double ly = (line[1].Y - line[0].Y) / lineLen;
                double nx = -ly, ny = lx;
                if (nx * (goal.X - ox) + ny * (goal.Y - oy) < 0.0) { nx = -nx; ny = -ny; }
                if (reverseFront) { nx = -nx; ny = -ny; }
                fx = dir * nx;
                fy = ny;
            }
            else
            {
                double len = Vec2.Distance(new Vec2(ox, oy), goal);
                fx = len > Eps ? dir * (goal.X - ox) / len : 1.0;
                fy = len > Eps ? (goal.Y - oy) / len : 0.0;
            }

            // A short front rank must not be padded with archers. Centre the
            // remaining melee units on the drawn line and start ranged behind.
            int front = n;
            if (drawn)
            {
                front = 0;
                while (front < n && TacticalTier(members[orderIdx[front]].Role) < 2) front++;
            }
            int rowsAhead = (front + across - 1) / across;
            int Rank(int j) => j < front ? j / across : rowsAhead + (j - front) / across;
            double centerRow = 0.0;
            for (int j = 0; j < n; j++) centerRow += Rank(j) / (double)n;

            // Reuse the role sort for front ranks and outer guards in a ring.
            int ringStart=0, ringSize=0;
            double ringRadius=0;
            int triangleRow=0;
            var result = new Vec2[n];
            var taken = new HashSet<int>();
            for (int slot = 0; slot < n; slot++)
            {
                int idx = orderIdx[slot];
                int row = Rank(slot);
                int inBand = slot < front ? slot : slot - front;
                int rowWidth = Math.Min(across, (slot < front ? front : n - front) - (inBand / across) * across);
                double lateral = (inBand % across - (rowWidth - 1) * 0.5) * space;
                double forward = (centerRow - row) * space;
                if (!drawn && n > 1)
                {
                    switch (formation)
                    {
                        case FormationKind.Wing:
                            forward += Math.Abs(lateral)*.62 - (across-1)*space*.16;
                            break;
                        case FormationKind.Wedge:
                            if (slot >= (triangleRow+1)*(triangleRow+2)/2) triangleRow++;
                            int start=triangleRow*(triangleRow+1)/2;
                            lateral=(slot-start-(Math.Min(n-start,triangleRow+1)-1)*.5)*space;
                            forward=(Math.Sqrt(n*2)*.55-triangleRow)*space;
                            break;
                        case FormationKind.Ring:
                            if (slot >= ringStart+ringSize)
                            {
                                ringStart=slot;
                                ringRadius=slot==0 ? Math.Max(1,Math.Sqrt(n/Math.PI))*space : Math.Max(0,ringRadius-space);
                                ringSize=Math.Min(n-slot,Math.Max(1,(int)Math.Floor(2*Math.PI*ringRadius/space)));
                                if (ringSize==1) ringRadius=0;
                            }
                            double angle=2*Math.PI*(slot-ringStart)/ringSize;
                            forward=ringRadius*Math.Cos(angle);
                            lateral=ringRadius*Math.Sin(angle);
                            break;
                        case FormationKind.Auto:
                            forward -= Math.Abs(lateral)*.26;
                            if ((row & 1)==1) lateral+=space*.35;
                            break;
                    }
                }
                Vec2 candidate = new Vec2(
                    Math.Clamp(goal.X + dir * (forward * fx - lateral * fy), 0.5, Width - 1.5),
                    Math.Clamp(goal.Y + forward * fy + lateral * fx, 0.5, Height - 1.5));
                result[idx] = vessels > 0 ? SailSlot(members[idx].Pos, candidate, taken)
                    : SnapToLand(candidate, slowRole, tick, taken);
                taken.Add(Index(result[idx]));
            }

            return result;
        }
    }
}
