using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed partial class SimCommand
    {
        public CommandType Type;
        public int[] UnitIds;
        public Vec2[] Points;
        public Vec2[] FormationLine; // Optional 2-point drawn battle line
        public FormationKind Formation = FormationKind.Auto;
        public int TargetId = -1;
        public string BuildingId;
        public string Kind;
        public int Slot;
        // Train requests in saves made before batch recruitment use zero for one.
        public int Count;
        // Zero preserves the default orientation and automatic gates in existing saves.
        public int QuarterTurns;
        public bool GateLocked;
        // A queued unit keeps its identity when an earlier unit leaves the queue.
        public int OrderId;
        public bool Append;
        // A temporary assignment changes group recall, never the saved roster.
        public bool Detach, Rejoin;
        public bool HasFacing;
        public double Facing;
    }

    [Serializable]
    public sealed class OrderedCommand
    {
        public int Side;
        public int Seq;
        public long Tick;
        public SimCommand Command;
    }

    [Serializable]
    public sealed partial class SimUnit
    {
        public int Id;
        public int Side; // 0 = West, 1 = East, 2 = Neutral
        public string Kind;
        public string Name;
        public UnitRole Role;
        public UnitRole MarchRole;
        public Vec2 Pos;
        public double Hp;
        public double MaxHp;
        public double Reach = 1.6;
        public long FiredAt;
        public Vec2 AttackPoint;
        public bool Engaged;
        public double Facing;
        public int TargetId = -1;
        public string TargetBuildingId;
        public bool Advance;
        public List<Vec2> Route = new List<Vec2>();
        public List<Vec2> Waypoints = new List<Vec2>();
        public int WaypointIndex;
    }

    [Serializable]
    public sealed partial class SimBuilding
    {
        public string Id;
        public int Side;
        public string Kind; // "base" or a stable key from FordEconomySim.BuildableKinds
        public Vec2 Pos;
        public double Hp;
        public double MaxHp;
        public bool Ready;
        public double Progress;
        public double LeftSeconds;
        public Vec2 Rally;
        public bool HasRally;
        public int QuarterTurns;
        public bool GateLocked;
        // Order identity is local to the building. A guest must not learn
        // how many hidden enemy orders were placed between their own.
        public int NextProductionId = 1;
        public List<SimProduction> Queue = new List<SimProduction>();
    }

    [Serializable]
    public sealed class SimRuin
    {
        public const int LifetimeTicks = 300;
        internal const int Capacity = 128;

        // The former building ID is stable across saves and snapshots. Ruins are
        // visual history only, independent of salvage, targeting and collision.
        public string Id, Kind;
        public Vec2 Pos;
        public int Side, Level, QuarterTurns;
        public long Tick;
    }

    [Serializable]
    public sealed partial class PlayerState
    {
        public int Side;
        public string Faction;
        public double Food;
        public double Metal;
        public int Level = 1;
        public string Branch; // expand / drill
        public int Plans;
    }

    [Serializable]
    public sealed class SimEvent
    {
        public int Id;
        public long Tick;
        public int Side;
        public string Code;
        public string Text;
        public Vec2 Pos;
    }

    [Serializable]
    public sealed partial class SimState
    {
        public int Version = 1;
        public long Tick;
        public MatchConfig Config = new MatchConfig();
        public PlayerState[] Players = new PlayerState[2];
        public List<SimUnit> Units = new List<SimUnit>();
        public List<SimBuilding> Buildings = new List<SimBuilding>();
        public List<SimRuin> Ruins = new List<SimRuin>();
        public List<OrderedCommand> PendingOrders = new List<OrderedCommand>();
        public List<OrderedCommand> CommandLog = new List<OrderedCommand>();
        public List<SimEvent> Events = new List<SimEvent>();
        public int[] Seq = new int[2];
        public int NextUnitId = 1;
        public int NextBuildingId = 1;
        public int EventId;
        public int Winner = -2; // -2 = ongoing, -1 = draw, 0/1 = side
        public string ResultReason;
        public List<SimPoint> Points = new List<SimPoint>();
        public int[] Score = new int[2];
        public List<SimCart> Carts = new List<SimCart>();
        public List<SimResource> Resources = new List<SimResource>();
    }

    [Serializable]
    public sealed partial class SimProduction
    {
        public int Id;
        public string Kind;
        public double LeftSeconds;
        public double TotalSeconds;
    }

    [Serializable]
    public sealed partial class SimPoint
    {
        public string Name;
        public Vec2 Pos;
        public int Owner = -1;
        public double Progress;
        public bool Contested;
    }

    [Serializable]
    public sealed partial class SimCart
    {
        public int Id;
        public string Name;
        public Vec2 Pos;
        public int Owner = -1;
        public int Value;
    }

    [Serializable]
    public sealed partial class SimResource
    {
        public int Id;
        public string Kind;
        public Vec2 Pos;
        public int Left;
    }
}
