using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // Everything affecting the next simulation tick is carried in public save fields.
    public sealed partial class PlayerState
    {
        public int FoodCarry, MetalCarry, SupplyCarry;
        // Persist the entire shortage timeline, including the recovery ramp.
        public int SupplyDebt, SupplyTicks, SupplyPenalty, DesertionTicks, SupplyPaidTicks;
        public string UpgradeBranch, ResearchKind;
        public double UpgradeSeconds, ResearchSeconds;
        public List<string> Techs = new List<string>();
        public int Cleared;
        public string Charter;
        public long CharterReady, GuildNext;
        public long DispatchReady;
        public bool GuildPending;
        public List<SimWreck> Wrecks = new List<SimWreck>();
        public string CreditKind;
        public int CreditMetal;
        public long CreditUntil;
        public int ProductionIndex;
    }

    [Serializable]
    public sealed class SimWreck
    {
        public string Kind;
        public Vec2 Pos;
    }

    [Serializable]
    public sealed class SimCamp
    {
        public int Id, Tier;
        public Vec2 Pos;
        public string Name;
        public bool Cleared;
        public int Winner = -1;
    }

    public sealed partial class SimState
    {
        public List<SimCamp> Camps = new List<SimCamp>();
    }

    public sealed partial class SimUnit
    {
        public int CampId;
        public int LastHitSide = -1;
        public Vec2 Post;
        public string Work = "";
        public string BuildSite, LoadKind;
        public int Load, ResourceId, GatherTicks, GatherSlot;
        public int Cargo, MachineTicks;
        public long HelpingTick, TechnicianTick;
        public bool SiegeProvisioned;
    }

    public sealed partial class SimBuilding
    {
        public int Level = 1;
        // IDs waiting to transfer here once the previous foundation is complete.
        public List<int> WaitingWorkers = new List<int>();
        public int WorkerId, ReleasedId, PaidMetal;
        public Vec2 ReleasedAt;
        public bool Paused, WorkerMoved;
        public int RepairTicks;
        // Fraction of one prepaid ration, retained across damage, upgrades and saves.
        public double RepairCredit;
        public long CargoReady;
    }

    public sealed partial class SimProduction
    {
        public bool Blocked;
        public int Site = -1, Backup = -1;
        public int FoodPaid, MetalPaid;
        public double WorkSeconds;
    }
}
