using System;

namespace Zhulu.Simulation
{
    public enum Era { Kingdom, Industry }
    public enum MatchMode { Lords, Trade, Points, Base }
    public enum MapKind { Valley, Ridge, River, Plateau, Oasis, Islands, Forest, Bay }
    public enum TerrainType { Plain, Road, Bridge, Slope, Forest, Mud, Ford, Water, Cliff }
    public enum UnitRole { Guard, Bow, Scout, Builder, Cavalry, Cart }
    public enum FormationKind { Auto, Line, Column, Compact }
    public enum CommandType
    {
        Move, Advance, Stop, Patrol, Guard, Escort, Focus, Return, Build, Train, Upgrade, Research, Group,
        Gather, Rally, Cancel, Charter, Station, Face, Undo, Convoy, Dispatch
    }

    [Serializable]
    public struct Vec2 : IEquatable<Vec2>
    {
        public double X;
        public double Y;

        public Vec2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public static double Distance(Vec2 a, Vec2 b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public bool Equals(Vec2 other) => Math.Abs(X - other.X) < 1e-8 && Math.Abs(Y - other.Y) < 1e-8;
        public override bool Equals(object obj) => obj is Vec2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Math.Round(X, 6), Math.Round(Y, 6));
        public override string ToString() => $"({X:F2}, {Y:F2})";
    }

    [Serializable]
    public sealed partial class MatchConfig
    {
        public MapKind Map = MapKind.Valley;
        public Era Era = Era.Kingdom;
        public MatchMode Mode = MatchMode.Points;
        public uint Seed = 2718;
        public int InitialArmy = 12;
        public int Difficulty = 1;
        public int AiMask = 2;
        public bool Front;
        public int FrontAttack;
        public int FrontDefense;
        public string[] Factions = { "河冠", "长原" };
    }
}
