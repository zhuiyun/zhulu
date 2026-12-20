using System;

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

        // 【代码锚点】Empire.cs:111 Tier1=20，S1 §3 取现行首档 Capacity 为 N0。
        // 民居加成 [PLACEHOLDER · 假设：平价期与现行开局规模对齐；验证路径：S3 平价期失败信号 B]
        internal const int BaselineHeadcount = 20;

        // 【待设计验证】S1 §4.1 档位定义：0~1、1~2、2~4、4~8、>8 倍 N0。
        internal static readonly int[] TierBounds = { 1, 2, 4, 8 };

        // [PLACEHOLDER · 假设：分段表可等价逼近 U(N)=k*N^α，α∈1.15~1.45；
        //  验证路径：S3 同 Seed 三档对照局，看部队数 P90 是否收敛；收敛前不得改]
        // 千分比，1000 = 1.00 = 现行线性基线。长度 = TierBounds.Length + 1。
        // 整数运算落地，避免浮点幂函数影响整数军需与确定性复现（S1 §3 rationale）。
        internal static readonly int[] UpkeepTiers = { 1000, 1000, 1000, 1000, 1000 };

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
        internal static readonly int[] DesertionOdds = { 0, 0, 0, 1 };

        // [PLACEHOLDER · 假设：民心下滑随惩罚等级递增，危档 8 取自
        //  RealmSandbox.cs:569 `- (starving ? 8 : 0)` 【代码锚点】；验证路径：S3 领地净变化 P50/P90]
        // 缺省只有危档生效，与现行等价；S3 回填前不得改。
        internal static readonly int[] LoyaltyDrag = { 0, 0, 0, 8 };

        // 分段系数查表。headcount 为该势力现存驻军总量。
        internal static int UpkeepFactor(int headcount)
        {
            int tier = 0;
            while (tier < TierBounds.Length && headcount > TierBounds[tier] * BaselineHeadcount) tier++;
            return UpkeepTiers[Math.Min(tier, UpkeepTiers.Length - 1)];
        }

        internal static int UpkeepCost(int headcount, int garrison)
            => (int)(UpkeepBase * (long)garrison * UpkeepFactor(headcount) / 1000);

        // 【代码锚点】FordEconomySim.cs:272 `1 - Math.Clamp(p.SupplyPenalty, 0, 750) / 1000.0`。
        // 世界层不新造第二套惩罚语义，复用战斗层已有两时代各 72 场换边实测背书的系数。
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
