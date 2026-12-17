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
        public string Building;
        public string Faction;
        public string BaseKind;

        public string Name(Era era) => era == Era.Industry ? IndustryName : KingdomName;
        public UnitRole Role(Era era) => era == Era.Industry ? IndustryRole : KingdomRole;
        public int Upkeep(Era era) => era == Era.Industry ? IndustryUpkeep : KingdomUpkeep;
    }

    public static class FordEconomySim
    {
        // Bound the work triggered by one network message, not queue length or population.
        public const int BatchSize = 99;
        public static readonly Dictionary<string, UnitCard> Catalog = new Dictionary<string, UnitCard>();
        public static readonly Dictionary<string, UnitCard> Cost = new Dictionary<string, UnitCard>();
        static readonly UnitCard Civilian, IndustryWind;

        static FordEconomySim()
        {
            Add("guard", "盾卫", "卫勤步兵", 80, 0, 15, 1, UnitRole.Guard, UnitRole.Guard, 2, 2, 160, "camp");
            Add("bow", "弓手", "步枪队", 100, 10, 20, 1, UnitRole.Bow, UnitRole.Bow, 3, 4, 85, "camp");
            Add("pike", "长枪兵", "重装护队", 120, 20, 25, 2, UnitRole.Guard, UnitRole.Guard, 4, 5, 165, "camp");
            Add("breaker", "投石车", "牵引车组", 160, 45, 35, 3, UnitRole.Cart, UnitRole.Cart, 8, 9, 175, "workshop");
            Add("scout", "轻装斥候", "通信侦察队", 80, 0, 15, 1, UnitRole.Scout, UnitRole.Scout, 1, 2, 75, "camp");
            Add("guide", "山径向导", "路网巡查队", 70, 5, 15, 1, UnitRole.Scout, UnitRole.Scout, 2, 3, 78, "camp");
            Add("courier", "游骑传令队", "机动接驳队", 110, 15, 20, 2, UnitRole.Cavalry, UnitRole.Cart, 4, 5, 95, "camp");
            Add("cavalry", "骑卫", "装甲车组", 180, 50, 35, 3, UnitRole.Cavalry, UnitRole.Cart, 6, 10, 190, "workshop");
            Add("medic", "行医队", "救护队", 100, 10, 20, 2, UnitRole.Builder, UnitRole.Builder, 3, 4, 85, "camp");
            Add("drum", "鼓乐队", "轮值通信队", 100, 15, 25, 2, UnitRole.Builder, UnitRole.Builder, 2, 3, 95, "camp");
            Add("banner", "守誓旗手", "站务调度队", 120, 25, 25, 2, UnitRole.Guard, UnitRole.Guard, 3, 4, 130, "camp");
            Add("porter", "驮运队", "回收队", 110, 20, 25, 2, UnitRole.Cart, UnitRole.Cart, 3, 5, 105, "workshop");
            Add("builder", "营造队", "工程队", 100, 20, 20, 2, UnitRole.Builder, UnitRole.Builder, 2, 3, 90, "camp");
            Add("road", "筑路班", "养路车组", 120, 25, 25, 2, UnitRole.Builder, UnitRole.Cart, 3, 5, 95, "workshop");
            Add("watch", "瞭望车", "测绘车组", 140, 30, 30, 2, UnitRole.Cart, UnitRole.Cart, 4, 6, 115, "workshop");
            Add("wagon", "行营车队", "移动工务站", 180, 55, 40, 3, UnitRole.Cart, UnitRole.Cart, 5, 7, 155, "workshop");
            Special("palace", "宫门卫", "钟楼卫队", "河冠", "guard", 4, 5);
            Special("music", "誓约乐师", "议事传声队", "河冠", "drum", 3, 4);
            Special("mason", "石契营造队", "炉城机修队", "赤岩", "builder", 3, 4);
            Special("ranger", "岩阶向导", "矿路巡查队", "赤岩", "guide", 3, 4);
            Special("tide", "潮汐弓团", "港务轮班队", "雾港", "bow", 4, 5);
            Special("merchant", "联运行商队", "船坞回收队", "雾港", "porter", 4, 6);
            Special("wind", "逐风骑卫", "驿路勘测队", "长原", "cavalry", 7, 3);
            Special("relay", "换乘驿骑", "巡回接驳队", "长原", "courier", 5, 6);
            // 长原在工业时代以侦察队为母队，价格、门槛和生产建筑随之改变。
            Catalog["wind"].IndustryRole = UnitRole.Scout;
            IndustryWind = Specialty(Catalog["scout"], "wind", "逐风骑卫", "驿路勘测队", "长原", 7, 3);
            Civilian = new UnitCard {
                Kind = "builder", BaseKind = "builder", KingdomName = "农民", IndustryName = "农民",
                Building = "base", KingdomRole = UnitRole.Builder, IndustryRole = UnitRole.Builder,
                FoodCost = 50, TrainSeconds = 10, RequiredLevel = 1, MaxHp = 90
            };
            Price("base", "主基地", 0, 0, 0, 1, 1800);
            Price("camp", "营地", 120, 10, 20, 1, 500);
            Price("mine", "采集站", 160, 20, 20, 1, 300);
            Price("workshop", "工坊", 140, 30, 25, 2, 500);
            Price("tower", "哨所", 100, 20, 15, 1, 240);
            Price("upgrade", "二级基地", 160, 40, 35, 1, 0);
            Price("upgrade3", "三级基地", 240, 80, 50, 2, 0);
            Price("research", "研究", 120, 45, 30, 1, 0);
        }

        static void Add(string kind, string a, string b, int f, int m, int duration, int level,
            UnitRole r1, UnitRole r2, int k, int i, double hp, string building)
        {
            Catalog.Add(kind, new UnitCard {
                Kind = kind, BaseKind = kind, KingdomName = a, IndustryName = b, FoodCost = f, MetalCost = m,
                TrainSeconds = duration, RequiredLevel = level, KingdomRole = r1, IndustryRole = r2,
                KingdomUpkeep = k, IndustryUpkeep = i, MaxHp = hp, Building = building
            });
        }

        static UnitCard Specialty(UnitCard parent, string kind, string a, string b, string faction, int k, int i)
        {
            return new UnitCard {
                Kind = kind, BaseKind = parent.Kind, KingdomName = a, IndustryName = b, Faction = faction,
                FoodCost = parent.FoodCost + 20, MetalCost = parent.MetalCost, TrainSeconds = parent.TrainSeconds + 5,
                RequiredLevel = System.Math.Max(2, parent.RequiredLevel), KingdomRole = parent.KingdomRole,
                IndustryRole = parent.IndustryRole, KingdomUpkeep = k, IndustryUpkeep = i, MaxHp = parent.MaxHp,
                Building = parent.Building
            };
        }

        static void Special(string kind, string a, string b, string faction, string parent, int k, int i)
            => Catalog.Add(kind, Specialty(Catalog[parent], kind, a, b, faction, k, i));

        static void Price(string kind, string name, int f, int m, int duration, int level, double hp)
        {
            Cost.Add(kind, new UnitCard { Kind = kind, KingdomName = name, IndustryName = name,
                FoodCost = f, MetalCost = m, TrainSeconds = duration, RequiredLevel = level, MaxHp = hp });
        }

        public static UnitCard GetCard(SimState state, string kind)
        {
            if (kind == "builder" && state.Config.Mode == MatchMode.Lords) return Civilian;
            if (kind == "wind" && state.Config.Era == Era.Industry) return IndustryWind;
            return kind != null && Catalog.TryGetValue(kind, out var c) ? c : null;
        }

        public static bool Available(SimState state, int side, UnitCard card)
            => card != null && side >= 0 && side <= 1 &&
                (string.IsNullOrEmpty(card.Faction) || card.Faction == state.Players[side].Faction);

        public static bool IsEconomy(CommandType type)
            => type == CommandType.Train || type == CommandType.Build || type == CommandType.Upgrade ||
               type == CommandType.Gather || type == CommandType.Research || type == CommandType.Cancel ||
               type == CommandType.Rally || type == CommandType.Charter || type == CommandType.Dispatch;

        static readonly Vec2[][] Land = { Sites(0, false), Sites(1, false) };
        static readonly Vec2[][] Mines = { Sites(0, true), Sites(1, true) };
        public static Vec2[] Plots(int side, bool mines) => (mines ? Mines : Land)[side];

        public static Vec2 SnapSite(Vec2 pos)
        {
            if (!FordMapSim.IsValid(pos)) return pos;
            int cell = FordMapSim.Index(pos);
            return new Vec2(cell % FordMapSim.Width, cell / FordMapSim.Width);
        }

        public static double BuildRadius(string kind) => kind switch
        {
            "base" => 2.65,
            "workshop" => 1.85,
            "tower" => 1.25,
            _ => 1.65
        };

        static Vec2[] Sites(int side, bool mines)
        {
            Vec2 Point(int x, int y) => new Vec2(side == 0 ? x : 84 - x, y);
            return mines ? new [] { Point(6,15), Point(12,7) } :
                new [] { Point(11,20), Point(6,20), Point(16,20), Point(6,30), Point(11,30), Point(16,30) };
        }

        public static int TotalUpkeepPerMinute(SimState state, int side)
        {
            int sum = 0;
            foreach (var u in state.Units)
                if (u.Side == side && u.Hp > 0) sum += GetCard(state, u.Kind)?.Upkeep(state.Config.Era) ?? 0;
            return sum;
        }
    }
}
