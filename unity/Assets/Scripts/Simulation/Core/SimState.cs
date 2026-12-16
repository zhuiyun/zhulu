using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed class SimCommand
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
    public sealed class SimUnit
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
        public bool Engaged;
        public bool Advance;
        public List<Vec2> Route = new List<Vec2>();
        public List<Vec2> Waypoints = new List<Vec2>();
        public int WaypointIndex;
    }

    [Serializable]
    public sealed class SimBuilding
    {
        public string Id;
        public int Side;
        public string Kind; // base, camp, mine, workshop, tower
        public Vec2 Pos;
        public double Hp;
        public double MaxHp;
        public bool Ready;
        public double Progress;
        public double LeftSeconds;
        public Vec2? Rally;
    }

    [Serializable]
    public sealed class PlayerState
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
    public sealed class SimState
    {
        public int Version = 1;
        public long Tick;
        public MatchConfig Config = new MatchConfig();
        public PlayerState[] Players = new PlayerState[2];
        public List<SimUnit> Units = new List<SimUnit>();
        public List<SimBuilding> Buildings = new List<SimBuilding>();
        public List<OrderedCommand> PendingOrders = new List<OrderedCommand>();
        public List<OrderedCommand> CommandLog = new List<OrderedCommand>();
        public List<SimEvent> Events = new List<SimEvent>();
        public int[] Seq = new int[2];
        public int NextUnitId = 1;
        public int NextBuildingId = 1;
        public int EventId;
        public int Winner = -2; // -2 = ongoing, -1 = draw, 0/1 = side
        public string ResultReason;
    }
}
