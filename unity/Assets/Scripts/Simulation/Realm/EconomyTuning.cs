using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    // S2 单一数值源，与 s1-tuning-coefficients.csv 逐行对应。
    // 契约：系数只在这里定义，其他文件只读不算；S3 同 Seed 对照局回填后
    // 才允许改动这里的数字。改一处全局生效，便于归因与回滚。
    // 缺省值全部与 24cf9b9 现行行为等价：本轮改的是结构，不是数值。
    // 状态：纸面原型后的第一版结构实现，非上线结论。
    internal static class EconomyTuning
    {
        // 【代码锚点】RealmClock.cs:109 `4*c.Garrison`。固定 k，只引入曲率一个变量，
        // S2 出问题可归因到曲率而非基线（S1 §3）。
        internal const int UpkeepBase = 4;

        // 平价开局期基准：0~30 兵免额外军需倍率，保护前期发育。
        internal const int BaselineHeadcount = 30;

        // 兵力分段绝对上限：0~30、31~80、81~160、161~320、>320 兵。
        internal static readonly int[] TierBounds = { 30, 80, 160, 320 };

        // 千分比军需曲率（1.0x -> 1.2x -> 1.5x -> 2.0x -> 3.0x），整数运算保确定性。
        internal static readonly int[] UpkeepTiers = { 1000, 1200, 1500, 2000, 3000 };

        // 持续铜钱兵饷：总驻军超过 60 后，每 10 兵每 5 分钟扣 2 铜钱（缺钱不删兵）。
        internal const int CoinPayThreshold = 60;
        internal const int CoinPayPerTen = 2;
        internal static int CoinUpkeep(int headcount)
            => headcount > CoinPayThreshold ? (headcount - CoinPayThreshold) / 10 * CoinPayPerTen : 0;

        // 【代码锚点】RealmOrders.cs:66 与 RealmSandbox.cs:557 的 100 阈值。
        // 低于此值行为与现行完全一致；S2 把它作为连续惩罚起点，不再作为硬拒线。
        internal const int ArrearsOnset = 100;

        // 【代码锚点】RealmClock.cs:131 `RationCarry/100` 偿还口径与上述 100 阈值。
        internal const int DemandFloor = 100;

        // [PLACEHOLDER · 假设：复用战斗层 0~750 连续值语义，等级只改变作用面，
        //  不改变惩罚值本身；验证路径：S3 阈值震荡（失败信号 C）与 RationCarry 分布]
        // 按 penalty 分档；450 取自 EconomyTick.cs:165,181 的离队清零线，750 为其上限【代码锚点】。
        internal static readonly int[] GradePenalties = { 0, 450, 750 };

        // [PLACEHOLDER · 假设：离队率随惩罚等级递增，等级 3 等价现行每拍 -1；
        //  验证路径：S3 离队率与规模分布]。数值为 Roll 的 n：0=不触发，1=必触发，
        //  >1 时按 1/n 确定性抽样，不引真随机（S1 §5 约束①）。
        internal static readonly int[] DesertionOdds = { 0, 6, 3, 1 };

        // 欠粮民心下滑：1/2/3 档每拍依次 -2 / -5 / -8。
        internal static readonly int[] LoyaltyDrag = { 0, 2, 5, 8 };

        // 分段系数查表。headcount 为该势力现存驻军总量。
        internal static int UpkeepFactor(int headcount)
        {
            int tier = 0;
            while (tier < TierBounds.Length && headcount > TierBounds[tier]) tier++;
            return UpkeepTiers[Math.Min(tier, UpkeepTiers.Length - 1)];
        }

        internal static int UpkeepCost(int headcount, int garrison)
            => (int)(UpkeepBase * (long)garrison * UpkeepFactor(headcount) / 1000);

        // 按兵种区分日常维护（每 5 分钟一拍，整数确定性运算）：
        // 步兵/弓手/斥候/辅助：粮 4（1.0x），额外钱 0
        // 骑兵：粮 6（1.5x，人马双耗草料），额外钱 20/100（每 5 骑 +1 铜钱）
        // 军医：粮 4（1.0x），额外钱 25/100（每 4 医 +1 铜钱，药材补给）
        // 投石车：粮 3（0.75x），额外钱 100/100（每 1 台 +1 铜钱，重械维护）
        internal static int UnitFoodBase(string troop)
        {
            if (string.IsNullOrEmpty(troop)) return UpkeepBase;
            string kind = RealmRules.Catalog.TryGetValue(troop, out var spec) ? spec.BaseKind : troop;
            return kind switch
            {
                "cavalry" => 6,
                "breaker" => 3,
                _ => UpkeepBase
            };
        }

        internal static int UnitFoodBase(int unitId)
            => RealmState.Soldier(unitId) ? UnitFoodBase(RealmState.Units[unitId]) : UpkeepBase;

        internal static int UnitCoinCarry(string troop)
        {
            if (string.IsNullOrEmpty(troop)) return 0;
            string kind = RealmRules.Catalog.TryGetValue(troop, out var spec) ? spec.BaseKind : troop;
            return kind switch
            {
                "cavalry" => 20,
                "medic" => 25,
                "breaker" => 100,
                _ => 0
            };
        }

        internal static int UnitCoinCarry(int unitId)
            => RealmState.Soldier(unitId) ? UnitCoinCarry(RealmState.Units[unitId]) : 0;

        internal static int RosterFoodBase(IList<int> roster, int count)
        {
            if (count <= 0) return 0;
            if (roster == null || roster.Count == 0) return UpkeepBase * count;
            int n = Math.Min(count, roster.Count), sum = 0;
            for (int i = 0; i < n; i++) sum += UnitFoodBase(roster[i]);
            if (count > n) sum += (count - n) * UpkeepBase;
            return sum;
        }

        internal static int RosterCoinCarry(IList<int> roster, int count)
        {
            if (count <= 0 || roster == null || roster.Count == 0) return 0;
            int n = Math.Min(count, roster.Count), sum = 0;
            for (int i = 0; i < n; i++) sum += UnitCoinCarry(roster[i]);
            return sum;
        }

        internal static int UpkeepCostForBase(int headcount, int rawFoodBase)
            => (int)((long)rawFoodBase * UpkeepFactor(headcount) / 1000);

        // 欠粮惩罚最高为 75%，保留基础效率。
        internal static double Efficiency(int penalty)
            => 1 - Math.Clamp(penalty, 0, 750) / 1000.0;

        // 【代码锚点】EconomyTick.cs:180 `target = Min(750, 100 + 650*SupplyDebt/demand)`。
        // demand 取 Max(DemandFloor, UpkeepBase*headcount)，与现行线性军需同阶。
        // [假设] 世界层每 300 秒结算，不沿用战斗层 ±1/0.1s 渐变，由 S3 对照局确认。
        internal static int ArrearsPenalty(int rationCarry, int headcount)
        {
            if (rationCarry < ArrearsOnset) return 0;
            int demand = Math.Max(DemandFloor, UpkeepBase * headcount);
            return (int)Math.Min(750L, 100L + 650L * rationCarry / demand);
        }

        // 0 正常 / 1 紧 / 2 缺 / 3 危（S1 §4.2）。
        internal static int ArrearsGrade(int rationCarry, int headcount)
        {
            int penalty = ArrearsPenalty(rationCarry, headcount);
            if (penalty == 0) return 0;
            if (penalty < GradePenalties[1]) return 1;
            if (penalty < GradePenalties[2]) return 2;
            return 3;
        }

        // New living-world campaigns. Account balance and troop cost fields use 1/100 units.
        internal const int CoreFood=16, CoreCoin=10, FoodJob=18, CoinJob=12, JobsPerSite=2;
        internal const int SettlementWork=8, ExtraLoad=2, SettleFood=4, SettleCoin=3;
        internal const int DepotFoodPerLevel=12;
        internal const int HubFood=6, HubCoin=4, HubCost=1, MaxFreight=4;
        internal const int BaseAdmin=3, BaseJobs=3, StableLoyalty=60, MinimumLoyalty=45;
        internal const int BaseFoodStore=2400, BaseCoinStore=1200, FoodStoreTier=300, CoinStoreTier=250;
        internal const int FoodStoreHub=200, CoinStoreHub=150;
        internal const int GrainCentsPerBase=25, PayCents=20, MarchPercent=25;
        internal const int DebtMinutes=2, PeaceTimeFloor=80;

        // Emergency planning only. Price one relief detachment and the gap
        // during its training if all provincial receipts are interrupted.
        internal const int ReliefUnit=1, MaxRelief=8, ReliefStep=12;
        internal static int ReliefCount(int units) => Math.Min(MaxRelief,4+units/ReliefStep);
        internal static int Reserve(int count,int cost,int localIncome,int outCents)
        {
            long deficit=Math.Max(0L,outCents-100L*localIncome);
            int delay=count*RealmState.Seconds[ReliefUnit];
            return Math.Max(PeaceTimeFloor,count*cost)+(int)((deficit*delay+5999)/6000);
        }

        // Each band applies only to the heads in it. The same weighted average is used
        // for all types, regardless of where a unit is in the roster or on the map.
        internal static long MarginalTotal(int n)
        {
            long total=0;int used=0;
            for(int i=0;i<UpkeepTiers.Length && used<n;i++)
            {
                int end=i<TierBounds.Length?Math.Min(n,TierBounds[i]):n;
                total+=(long)(end-used)*UpkeepTiers[i];
                used=end;
            }
            return total;
        }
        internal static int FoodBill(int n,int raw,int field)
        {
            if(n==0)return 0;
            long scale=1000L*n;
            long all=(long)raw*GrainCentsPerBase*MarginalTotal(n);
            return (int)((all+scale-1)/scale)+(field*GrainCentsPerBase*MarchPercent+99)/100;
        }
        internal static int WageBill(int n,int special)
            => n*PayCents + Math.Max(0,n-CoinPayThreshold)*CoinPayPerTen*2 + special/5;
        // Early boroughs carry their full weight. Once their combined levels
        // exceed twice the tier, supervision needs a growing central staff.
        internal static int Delegated(int tier,int levels)
        {
            int lo=0,hi=levels;
            long square=2L*tier*levels;
            while(lo<hi)
            {
                int mid=lo+(hi-lo+1)/2;
                if((long)mid*mid<=square)lo=mid;else hi=mid-1;
            }
            return lo;
        }
        internal static int Surcharge(int load,int budget)
        {
            int e=Math.Max(0,load-budget);
            return e+(int)(((long)e*e+budget-1)/budget);
        }
        internal static (int Food,int Coins) Revenue(Province c)
        {
            return c.Site switch {
                WorldSite.City => (7,6), WorldSite.Village => (6,3), WorldSite.Farm => (10,2),
                WorldSite.Market => (2,8), WorldSite.Mine => c.Harvest<RealmState.MineLimit?(2,8):(2,2),
                WorldSite.Lumber => (3,6), WorldSite.Stable => (5,3), WorldSite.Pass => (2,2),
                WorldSite.Ferry => (3,5), WorldSite.Ruins or WorldSite.Clearing => (0,0),
                _ => (3,2) };
        }

        // Four 25-point dimensions. Neither stockpiling nor recruiting more
        // troops adds uncapped points. A grade has no effect on combat or victory.
        internal static int Assess(RealmPower f,TreasuryMinute z)
        {
            int production=Math.Min(10,f.Tier)+Math.Min(15,z.FarmHands+z.TradeHands);
            int stable=Math.Min(25,3*z.Stable+2*Math.Min(5,z.Hubs));
            int links=z.Districts==0?0:10*(z.Districts-z.Isolated)/z.Districts
                +10*z.Settled/z.Districts+(z.Excess==0?5:0);
            int treasury=(z.BalanceFood>=0?5:0)+(z.BalanceCoin>=0?5:0)
                +(f.Food>=z.ReserveFood?5:0)+(f.Coins>=z.ReserveCoin?5:0)
                +(f.RationCarry<100 && f.BackPay<100?5:0);
            z.ProductionScore=production;
            z.StabilityScore=stable;
            z.RoutesScore=links;
            z.BudgetScore=treasury;
            return production+stable+links+treasury;
        }

        internal const int LotFood=50, TransitLoss=5, ContractLoss=2, MaxLots=3;
        // Low grain reserves raise bids. No bid is accepted below the cash buffer.
        internal static int GrainBid(int grain,int target)
            => 10L*grain<=target?40:5L*grain<=target?30:25;
    }
}
