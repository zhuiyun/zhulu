using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed class UnitCard
    {
        public string Kind;
        public string KingdomName;
        public string IndustryName;
        public int FoodCost;
        public int MetalCost;
        public int TrainSeconds;
        public int RequiredLevel;
        public UnitRole KingdomRole;
        public UnitRole IndustryRole;
        public int KingdomUpkeep;
        public int IndustryUpkeep;
        public double MaxHp;

        public string Name(Era era) => era == Era.Industry ? IndustryName : KingdomName;
        public UnitRole Role(Era era) => era == Era.Industry ? IndustryRole : KingdomRole;
        public int Upkeep(Era era) => era == Era.Industry ? IndustryUpkeep : KingdomUpkeep;
    }

    public static class FordEconomySim
    {
        public static readonly Dictionary<string, UnitCard> Catalog = new Dictionary<string, UnitCard>
        {
            ["guard"]   = new UnitCard { Kind = "guard",   KingdomName = "盾卫",     IndustryName = "卫勤步兵", FoodCost = 80,  MetalCost = 0,  TrainSeconds = 15, RequiredLevel = 1, KingdomRole = UnitRole.Guard,   IndustryRole = UnitRole.Guard,   KingdomUpkeep = 2, IndustryUpkeep = 2, MaxHp = 135 },
            ["bow"]     = new UnitCard { Kind = "bow",     KingdomName = "弓手",     IndustryName = "步枪队",   FoodCost = 100, MetalCost = 10, TrainSeconds = 20, RequiredLevel = 1, KingdomRole = UnitRole.Bow,     IndustryRole = UnitRole.Bow,     KingdomUpkeep = 3, IndustryUpkeep = 4, MaxHp = 95  },
            ["pike"]    = new UnitCard { Kind = "pike",    KingdomName = "长枪兵",   IndustryName = "重装护队", FoodCost = 120, MetalCost = 20, TrainSeconds = 25, RequiredLevel = 2, KingdomRole = UnitRole.Guard,   IndustryRole = UnitRole.Guard,   KingdomUpkeep = 4, IndustryUpkeep = 5, MaxHp = 150 },
            ["scout"]   = new UnitCard { Kind = "scout",   KingdomName = "轻装斥候", IndustryName = "通信侦察", FoodCost = 80,  MetalCost = 0,  TrainSeconds = 15, RequiredLevel = 1, KingdomRole = UnitRole.Scout,   IndustryRole = UnitRole.Scout,   KingdomUpkeep = 1, IndustryUpkeep = 2, MaxHp = 85  },
            ["cavalry"] = new UnitCard { Kind = "cavalry", KingdomName = "骑卫",     IndustryName = "装甲车组", FoodCost = 180, MetalCost = 50, TrainSeconds = 35, RequiredLevel = 3, KingdomRole = UnitRole.Cavalry, IndustryRole = UnitRole.Cart,    KingdomUpkeep = 6, IndustryUpkeep = 10, MaxHp = 180 },
            ["breaker"] = new UnitCard { Kind = "breaker", KingdomName = "投石车",   IndustryName = "牵引车组", FoodCost = 160, MetalCost = 45, TrainSeconds = 35, RequiredLevel = 3, KingdomRole = UnitRole.Cart,    IndustryRole = UnitRole.Cart,    KingdomUpkeep = 8, IndustryUpkeep = 9, MaxHp = 210 },
            ["builder"] = new UnitCard { Kind = "builder", KingdomName = "营造队",   IndustryName = "工程队",   FoodCost = 100, MetalCost = 20, TrainSeconds = 20, RequiredLevel = 2, KingdomRole = UnitRole.Builder, IndustryRole = UnitRole.Builder, KingdomUpkeep = 2, IndustryUpkeep = 3, MaxHp = 90  }
        };

        public static int TotalUpkeepPerMinute(SimState state, int side)
        {
            int sum = 0;
            for (int i = 0; i < state.Units.Count; i++)
            {
                SimUnit u = state.Units[i];
                if (u.Side == side && u.Hp > 0 && Catalog.TryGetValue(u.Kind, out UnitCard card))
                {
                    sum += card.Upkeep(state.Config.Era);
                }
            }
            return sum;
        }
    }
}
