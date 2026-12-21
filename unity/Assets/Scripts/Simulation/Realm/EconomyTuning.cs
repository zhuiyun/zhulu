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
        // 骑兵/轻骑/游骑：粮 6（1.5x，人马双耗草料），额外钱 20/100（每 5 骑 +1 铜钱）
        // 军医：粮 4（1.0x），额外钱 25/100（每 4 医 +1 铜钱，药材补给）
        // 冲车：粮 3（0.75x），额外钱 50/100（每 2 车 +1 铜钱，木铁修缮）
        // 投石车/艨艟：粮 3（0.75x），额外钱 100/100（每 1 台 +1 铜钱，重械维护）
        internal static int UnitFoodBase(string troop)
        {
            if (string.IsNullOrEmpty(troop)) return UpkeepBase;
            string kind = RealmRules.Catalog.TryGetValue(troop, out var spec) ? spec.BaseKind : troop;
            return kind switch
            {
                "cavalry" or "lightHorse" or "courier" => 6,
                "ram" or "breaker" or "gunboat" => 3,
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
                "cavalry" or "lightHorse" or "courier" => 20,
                "medic" => 25,
                "ram" => 50,
                "breaker" or "gunboat" => 100,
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
    }
}
