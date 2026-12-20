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
            ["guide"]=("guide",78),
            ["courier"]=("courier",95),
            ["cavalry"]=("cavalry",190),
            ["medic"]=("medic",85),
            ["drum"]=("drum",95),
            ["banner"]=("banner",130),
            ["porter"]=("porter",105),
            ["builder"]=("builder",90),
            ["road"]=("road",95),
            ["watch"]=("watch",115),
            ["wagon"]=("wagon",155),
            ["crossbow"]=("crossbow",90),
            ["lightHorse"]=("lightHorse",125),
            ["ram"]=("ram",290),
            ["gunboat"]=("gunboat",210),
            ["palace"]=("guard",135),
            ["music"]=("drum",95),
            ["mason"]=("builder",90),
            ["ranger"]=("guide",78),
            ["tide"]=("bow",85),
            ["merchant"]=("porter",105),
            ["wind"]=("cavalry",190),
            ["relay"]=("courier",95),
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
