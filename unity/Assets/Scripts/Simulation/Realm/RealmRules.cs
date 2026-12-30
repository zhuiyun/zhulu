using System;
using System.Collections.Generic;
namespace Zhulu.Simulation
{
    public enum Era { Kingdom }
    public enum MapKind { Valley, Ridge, River, Plateau, Oasis, Islands, Forest, Bay, Luoyang, Changban, Guandu, Qishan }
    public static class RealmRules
    {
        public static readonly Dictionary<string,(string BaseKind,int MaxHp)> Catalog = new()
        {
            ["guard"]=("guard",135),
            ["bow"]=("bow",85),
            ["pike"]=("pike",165),
            ["breaker"]=("breaker",175),
            ["scout"]=("scout",75),
            ["cavalry"]=("cavalry",190),
            ["medic"]=("medic",85),
            ["builder"]=("builder",90),
            ["ram"]=("ram",290),
            ["palace"]=("guard",135),
        };
        // Building costs for early world saves that predate the coin economy.
        public static readonly Dictionary<string,(int FoodCost,int MetalCost,int TrainSeconds)> Cost = new()
        {
            ["base"]=(0,0,0),
            ["camp"]=(120,10,20),
            ["farm"]=(110,5,20),
            ["market"]=(150,20,25),
            ["lumber"]=(90,5,15),
            ["ore"]=(150,15,23),
            ["stable"]=(150,25,25),
        };
        public static readonly string[] BuildableKinds = {
            "camp", "mine", "tower", "workshop",
            "farm", "granary", "house", "market",
            "lumber", "quarry", "ore", "dock",
            "archery", "stable", "smith", "drillGround",
            "clinic", "relayPost", "beacon", "palisade",
            "wall", "gate", "stakes", "trap", "shipyard"
        };
    }
}
