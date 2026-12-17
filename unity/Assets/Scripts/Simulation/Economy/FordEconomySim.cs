using System;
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
        public const int DispatchOpenSeconds = 6 * 60;
        public const int DispatchOpenTick = (int)(DispatchOpenSeconds / FordGameHost.StepSeconds);
        public const int GuildDividendFood = 20;
        public const int SupplyGraceTicks = 150;
        public const int GuildIntervalTicks = 300;
        internal const int SiegeOpeningFoodBonus = 320;
        internal static readonly string[] SiegeEngines = { "breaker", "ram" };
        const int BaseFood = 60, MineFood = 40;
        const int LargeOpeningFoodRate = BaseFood + 2 * MineFood;
        internal static readonly string[] Roster = {
            "guard", "bow", "pike", "cavalry", "guard", "scout",
            "bow", "pike", "cavalry", "builder", "guard", "breaker"
        };
        public static readonly string[] BuildableKinds = {
            "camp", "mine", "tower", "workshop",
            "farm", "granary", "house", "market",
            "lumber", "quarry", "ore", "dock",
            "archery", "stable", "smith", "drillGround",
            "clinic", "relayPost", "beacon", "palisade",
            "wall", "gate", "stakes", "trap", "shipyard"
        };
        public static readonly Dictionary<string, UnitCard> Catalog = new Dictionary<string, UnitCard>();
        public static readonly Dictionary<string, UnitCard> Cost = new Dictionary<string, UnitCard>();
        static readonly Dictionary<string, UnitCard> Improvements = new Dictionary<string, UnitCard>();
        static readonly UnitCard Civilian, IndustryWind;

        static FordEconomySim()
        {
            Add("guard", "盾卫", "卫勤步兵", 80, 0, 15, 1, UnitRole.Guard, UnitRole.Guard, 2, 2, 135, "camp");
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
            Add("crossbow", "强弩手", "破甲弩手", 135, 25, 26, 2, UnitRole.Bow, UnitRole.Bow, 4, 5, 90, "archery");
            Add("lightHorse", "轻骑兵", "游击骑兵", 125, 20, 24, 2, UnitRole.Cavalry, UnitRole.Cavalry, 4, 5, 125, "stable");
            Add("ram", "冲车", "铁甲冲车", 150, 35, 30, 2, UnitRole.Cart, UnitRole.Cart, 6, 7, 290, "workshop");
            Add("gunboat", "艨艟", "火器艨艟", 170, 40, 32, 2, UnitRole.Boat, UnitRole.Boat, 7, 9, 210, "shipyard");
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
            Price("base", "主基地", 0, 0, 0, 1, 3600);
            Price("camp", "营地", 120, 10, 20, 1, 500);
            Price("mine", "采集站", 160, 20, 20, 1, 300);
            Price("workshop", "工坊", 140, 30, 25, 2, 500);
            Price("tower", "哨所", 100, 20, 15, 1, 700);
            Price("farm", "农田", 110, 5, 20, 1, 260);
            Price("granary", "粮仓", 120, 10, 20, 1, 420);
            Price("house", "民居", 45, 0, 10, 1, 220);
            Price("market", "市集", 150, 20, 25, 2, 400);
            Price("lumber", "伐木场", 90, 5, 15, 1, 280);
            Price("quarry", "采石场", 95, 5, 18, 1, 360);
            Price("ore", "铁矿场", 150, 15, 23, 2, 420);
            Price("dock", "码头", 145, 15, 22, 2, 420);
            Price("shipyard", "造船厂", 170, 30, 26, 2, 570);
            Price("archery", "弓兵营", 125, 15, 20, 1, 450);
            Price("stable", "马厩", 150, 25, 25, 2, 500);
            Price("smith", "铁匠铺", 145, 30, 23, 2, 480);
            Price("drillGround", "校场", 130, 20, 25, 2, 460);
            Price("clinic", "医馆", 140, 15, 22, 2, 380);
            Price("relayPost", "驿馆", 90, 10, 14, 1, 300);
            Price("beacon", "烽火台", 85, 10, 16, 1, 320);
            Price("palisade", "木栅栏", 30, 0, 7, 1, 270);
            Price("wall", "城墙", 65, 10, 12, 2, 900);
            Price("gate", "城门", 100, 15, 18, 2, 750);
            Price("stakes", "拒马", 45, 5, 8, 1, 185);
            Price("trap", "陷阱", 40, 10, 7, 1, 80);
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
            if (hp <= 0 || kind == "base" || kind == "trap") return;
            // Each upgrade costs 60% of the original materials, rounded to the nearest unit.
            Improvements.Add(kind, new UnitCard { Kind = "improve", KingdomName = "加固", IndustryName = "加固",
                FoodCost = (3 * f + 2) / 5, MetalCost = (3 * m + 2) / 5, RequiredLevel = 1 });
        }

        public static UnitCard ImprovementCost(string kind)
            => kind != null && Improvements.TryGetValue(kind, out var card) ? card : null;

        public static UnitCard GetCard(SimState state, string kind)
        {
            if (kind == "builder" && state.Config.Mode == MatchMode.Lords) return Civilian;
            if (kind == "wind" && state.Config.Era == Era.Industry) return IndustryWind;
            return kind != null && Catalog.TryGetValue(kind, out var c) ? c : null;
        }

        public static bool Available(SimState state, int side, UnitCard card)
            => card != null && side >= 0 && side <= 1 &&
                (string.IsNullOrEmpty(card.Faction) || card.Faction == state.Players[side].Faction);

        public static bool CanTrain(string building, UnitCard card)
            => card != null && (card.Building == building || (building switch {
                "archery" => card.BaseKind == "bow",
                "stable" => card.BaseKind == "cavalry" || card.BaseKind == "courier",
                "smith" => card.BaseKind == "ram" || card.BaseKind == "breaker",
                "dock" => card.BaseKind == "porter",
                _ => false
            }));

        public static string SitePurpose(string kind) => kind switch {
            "camp" => "招募步兵与弓手",
            "mine" => "采集与交付资源",
            "tower" => "守备与瞭望",
            "workshop" => "招募骑兵与器械",
            "farm" => $"物资 +{FarmFoodPerMinute(1)}/分",
            "granary" => "收粮并补给驻军",
            "market" => "物资 +12 金属 +6/分",
            "house" => "物资 +8/分",
            "lumber" => "木材交付  物资 +20/分",
            "quarry" => "金属 +6/分",
            "ore" => "矿石交付  金属 +12/分",
            "dock" => "近水通商与招募驮运队",
            "shipyard" => "近岸建造、维修艨艟",
            "archery" => "快速招募弓弩手",
            "stable" => "快速招募轻骑与骑卫",
            "smith" => "器械快造与附近武备",
            "drillGround" => "附近军营加快训练",
            "clinic" => "恢复附近伤兵",
            "relayPost" => "前线补给与加速调度",
            "beacon" => "远距离预警",
            "palisade" => "迅速封锁要道",
            "wall" => "阻挡敌军",
            "gate" => "友军可通行",
            "stakes" => "阻挡骑兵冲锋",
            "trap" => "敌军踏入时触发",
            _ => ""
        };

        public static bool IsEconomy(CommandType type)
            => type == CommandType.Train || type == CommandType.Build || type == CommandType.Upgrade ||
               type == CommandType.Gather || type == CommandType.Research || type == CommandType.Cancel ||
               type == CommandType.Rally || type == CommandType.Charter || type == CommandType.Dispatch ||
               type == CommandType.Prioritize || type == CommandType.Improve;

        internal static bool ControlsStation(SimState state, int side, int index)
        {
            if ((index != 0 && index != 2) || state.Points.Count <= index) return false;
            var point = state.Points[index];
            return point.Owner == side && point.Active == side && !point.Contested;
        }

        public static string DispatchHint(SimState state, int side, int index)
        {
            if ((index != 0 && index != 2) || index >= state.Points.Count) return "请选择调度据点";
            if (state.Config.Era != Era.Industry) return "机关火器可用";
            var p = state.Players[side];
            if (p.Level < 2) return "主城二级";
            if (state.Tick < DispatchOpenTick) return $"{DispatchOpenSeconds / 60}分钟开驿";
            if (state.Tick < p.DispatchReady) return $"冷却{(p.DispatchReady - state.Tick + 9) / 10}秒";
            if (!ControlsStation(state, side, index)) return "需控" + state.Points[index].Name;
            foreach (var b in state.Buildings)
                if (b.Side == side && b.Hp > 0 && b.Queue.Exists(q => q.Site >= 0)) return "已有调度单";
            return "";
        }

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
            "tower" or "beacon" or "house" => 1.25,
            "wall" or "gate" or "palisade" => 1.0,
            "stakes" => .9,
            "trap" => .75,
            _ => 1.65
        };

        static Vec2[] Sites(int side, bool mines)
        {
            Vec2 Point(int x, int y) => new Vec2(side == 0 ? x : 84 - x, y);
            return mines ? new [] { Point(6,15), Point(12,7) } :
                new [] { Point(11,20), Point(6,20), Point(16,20), Point(6,30), Point(11,30), Point(16,30) };
        }

        public static double SupplyEfficiency(PlayerState p)
            => 1 - Math.Clamp(p.SupplyPenalty, 0, 750) / 1000.0;

        public static int FarmFoodPerMinute(int level) => 28 + 18 * (level - 1);

        static int OpeningSiegeSupply(Era era)
        {
            int supply = 0;
            foreach (string kind in SiegeEngines) supply += Catalog[kind].Upkeep(era);
            return supply;
        }

        // Only the two original siege engines bring supplies. Replacements and
        // transport outside the supply radius are charged to the player.
        public static int SiegeSupplyPerMinute(SimState state, int side)
        {
            if (state.Config.Front || state.Config.Mode != MatchMode.Siege || state.Config.Defender == side) return 0;
            int supply = 0;
            foreach (var u in state.Units)
                if (u.Side == side && u.Hp > 0 && u.SiegeProvisioned)
                    supply += GetCard(state, u.Kind).Upkeep(state.Config.Era);
            return supply;
        }

        public static int OpeningUpkeep(Era era, int count)
        {
            int sum = 0;
            for (int i = 0; i < Roster.Length; i++)
                sum += Catalog[Roster[i]].Upkeep(era) * (count / Roster.Length + (i < count % Roster.Length ? 1 : 0));
            return sum;
        }

        public static int OpeningUpkeep(Era era, int count, bool siegeAttacker)
            => OpeningUpkeep(era, count) + (siegeAttacker ? OpeningSiegeSupply(era) : 0);

        // Start large armies with completed stations. Extra farms are destructible
        // just like player-built sites. Keep their actual economy and UI in sync.
        internal static int OpeningFarms(Era era, int count)
        {
            if (count < 36) return 0;
            int rate = FarmFoodPerMinute(3);
            return Math.Clamp((OpeningUpkeep(era, count) - LargeOpeningFoodRate + rate - 1) / rate, 0, 4);
        }

        public static int OpeningIncome(Era era, int count)
            => count < 36 ? BaseFood : LargeOpeningFoodRate + OpeningFarms(era, count) * FarmFoodPerMinute(3);

        public static int OpeningIncome(Era era, int count, bool siegeAttacker)
            => OpeningIncome(era, count) + (siegeAttacker ? OpeningSiegeSupply(era) : 0);

        public static int OpeningFood(Era era, int count)
            => count < 36 ? 260 : 260 + 5 * Math.Max(0, OpeningUpkeep(era, count) - OpeningIncome(era, count)) +
                OpeningUpkeep(era, count);

        public static int OpeningFood(Era era, int count, bool siegeAttacker)
            => OpeningFood(era, count) + (siegeAttacker ? SiegeOpeningFoodBonus : 0);

        // A guild pays in batches. Include its minute average in forecasts only.
        public static int PassiveFoodPerMinute(SimState state, int side)
            => PassiveFoodPerMinute(state, side, out _, out _, out _);

        public static int PassiveFoodPerMinute(SimState state, int side, out int buildings, out int stations, out int guild)
        {
            buildings = stations = guild = 0;
            if (state.Config.Front) return 0;
            guild = state.Config.Mode == MatchMode.Trade && state.Players[side].Charter == "guild"
                ? GuildDividendFood * 600 / GuildIntervalTicks : 0;
            return FoodRate(state, side, out buildings, out stations) + guild;
        }

        internal static int FoodRate(SimState state, int side)
            => FoodRate(state, side, out _, out _);

        static int FoodRate(SimState state, int side, out int buildings, out int stations)
        {
            var p = state.Players[side];
            bool gathering = state.Config.Mode == MatchMode.Lords;
            int food = 0;
            stations = state.Config.Mode == MatchMode.Trade && state.Points.Count > 0 &&
                state.Points[0].Active == side && !state.Points[0].Contested ? 40 : 0;
            foreach (var b in state.Buildings)
            {
                if (b.Side != side || !b.Ready || b.Hp <= 0) continue;
                int level = Math.Max(1, b.Level);
                if (b.Kind == "mine" && !gathering) food += MineFood + (p.Branch == "expand" ? 10 : 0) + 10 * (level - 1);
                else if (b.Kind == "farm") food += FarmFoodPerMinute(level);
                else if (b.Kind == "lumber") food += 20 + 10 * (level - 1);
                else if (b.Kind == "house") food += 8 * level;
                else if (b.Kind == "market") food += 12 * level;
                else if (b.Kind == "dock") food += 18 * level;
            }
            buildings = food;
            return (gathering ? 12 : BaseFood) + stations + food + SiegeSupplyPerMinute(state, side);
        }

        public static int TotalUpkeepPerMinute(SimState state, int side)
            => TotalUpkeepPerMinute(state, side, out _);

        public static int TotalUpkeepPerMinute(SimState state, int side, out int transport)
        {
            transport = 0;
            Vec2 home = default;
            bool hasDepot = false;
            foreach (var b in state.Buildings)
            {
                if (b.Side != side || b.Hp <= 0 || !b.Ready) continue;
                if (b.Kind == "base") home = b.Pos;
                if (b.Kind == "granary" || b.Kind == "relayPost") hasDepot = true;
            }
            int sum = 0;
            foreach (var u in state.Units)
            {
                if (u.Side != side || u.Hp <= 0) continue;
                int upkeep = GetCard(state, u.Kind)?.Upkeep(state.Config.Era) ?? 0;
                sum += upkeep;
                if (state.Config.Front || upkeep == 0 || Vec2.Distance(u.Pos, home) <= 36) continue;
                bool supplied = false;
                if (hasDepot)
                    foreach (var b in state.Buildings)
                        if (b.Side == side && b.Hp > 0 && b.Ready && (b.Kind == "granary" || b.Kind == "relayPost") &&
                            Vec2.Distance(u.Pos, b.Pos) <= 14 + 4 * b.Level)
                        { supplied = true; break; }
                if (!supplied) transport += (upkeep + 3) / 4;
            }
            return sum + transport;
        }
    }
}
