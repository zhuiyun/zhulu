using System;
using static Zhulu.Simulation.FordEconomySim;

namespace Zhulu.Simulation
{
    public static partial class FordEconomySim
    {
        // Use the resolved card: faction variants inherit combat behavior, but
        // the industrial variant of wind is a scout and the civilian has no upkeep.
        public static (string Tactic, string Detail) RecruitAdvice(UnitCard card, Era era)
        {
            bool machines = era == Era.Industry;
            if (card.Kind == "merchant")
                return machines ? ("残骸抵扣", "靠近建筑残骸回收，限时抵扣同类建筑的金属费用")
                    : ("据点交货", "从采集站取货，送主城得全额，送己方据点得七成");
            return card.BaseKind switch
            {
                "guard" => ("正面挡箭", "原地列阵抵挡正面攻击，掩护侧翼，避免逐个进入敌方射程"),
                "bow" => ("压制长枪", "集火单个长枪兵，避免硬射盾卫，提防侧翼骑兵"),
                "pike" => ("列阵抗骑", "面朝敌骑静止至少1.5秒，可挡住冲锋并反击"),
                "breaker" => ("攻城溅射", "远射破坏建筑，命中点周围敌军会受溅射伤害，也可打舰船"),
                "scout" => ("侦察探路", "视野比普通士兵更远，恶劣天气下视野损失较小"),
                "guide" => machines ? ("驿道加速", "沿道路带队，加快附近友军行进速度")
                    : ("山地引路", "带队穿越树林与泥地，减轻附近友军的地形减速"),
                "courier" => ("据点接力", "在己方启用的据点附近，为正在赶路的友军短时加速"),
                "cavalry" => ("突袭弓弩", "侧击弓弩手，避开泥地与正面列阵的长枪兵"),
                "medic" => machines ? ("保护伤员", "停下并脱战，短时保护附近生命不足四成的步兵")
                    : ("战后救治", "停下并脱战，消耗物资治疗附近脱战至少5秒的步兵"),
                "drum" => ("鼓舞步弓", "停驻后强化附近步弓兵的攻击，加快盾卫进入防御状态"),
                "banner" => machines ? ("调度后援", "调度时若两处驿站均在掌控，可将另一站设为备用交付点")
                    : ("立旗占点", "在未占领据点停驻1秒可立旗，友军离开后仍能继续占领"),
                "porter" => machines ? ("回收残骸", "靠近建筑残骸回收，获得原造价一半的金属")
                    : ("运送物资", "靠近采集站取得货包，再运回主城增加物资"),
                "builder" when card.Building == "base" => ("采集营建", "采木采矿并交付，也能参与施工和维修建筑"),
                "builder" => machines ? ("施工修车", "可参与施工，脱战后还可维修附近受损的车辆")
                    : ("施工维修", "参与施工和修复受损建筑，多人配合可加快进度"),
                "road" => machines ? ("驿道提速", "带队沿道路行进，加快附近友军行军速度")
                    : ("铺设便道", "穿过树林、泥地或斜坡，留下持续45秒的便道"),
                "watch" => ("定向瞭望", "停驻2秒后向正前方扇区瞭望，可调整朝向侦察"),
                "wagon" => machines ? ("驻车维修", "停驻2秒并脱战，消耗物资维修附近脱战车辆")
                    : ("扎营救治", "停驻2秒并脱战，消耗物资救治附近脱战士兵"),
                "crossbow" => ("破盾抗骑", "对盾卫、重骑与舰船有额外伤害，需前排掩护"),
                "lightHorse" => ("绕后袭弓", "袭击弓弩、运输队和营造队，从背后攻击伤害更高"),
                "ram" => ("贴门攻坚", "贴近建筑破门，能抵挡部分箭矢和塔火，需步兵护送"),
                "gunboat" => ("水上截运", "沿岸截击冲车和运输队，避开强弩与投石车的集火"),
                _ => ("", "")
            };
        }
    }

    public sealed partial class FordGameHost
    {
        // Both times include the camp branch, nearby drill grounds and town control.
        public double ImprovedTrainingSeconds(SimBuilding b, UnitCard card) =>
            TrainingWork(b, card, State.Players[b.Side]) / TrainingRate(b, b.Level < 3 ? 1 : 0);

        public string ImprovementBenefit(SimBuilding b)
        {
            if (b.Level >= 3 || ImprovementCost(b.Kind) == null) return "";
            int level = b.Level, next = level + 1;
            bool expand = State.Players[b.Side].Branch == "expand";
            int food = SiteFood(b.Kind, level, GatheringMode, expand);
            int metal = SiteMetal(b.Kind, level, GatheringMode);
            int newFood = SiteFood(b.Kind, next, GatheringMode, expand);
            int newMetal = SiteMetal(b.Kind, next, GatheringMode);
            if (food > 0 && metal > 0) return $"物+{newFood-food} 金+{newMetal-metal}/分";
            if (food > 0) return $"物{food}→{newFood}/分";
            if (metal > 0) return $"金{metal}→{newMetal}/分";
            return b.Kind switch
            {
                "mine" => "交付加成+1/8",
                "granary" or "relayPost" => $"补给{SupplyRadius(next)}格 省{TransportSavings(State, b)}/分",
                "camp" or "workshop" or "archery" or "stable" => $"训练{TrainingRate(b):0.##}→{TrainingRate(b,1):0.##}倍",
                "drillGround" => $"训练加成{level*10}→{next*10}%",
                "clinic" => $"治疗{SupportRadius(level)}→{SupportRadius(next)}格",
                "shipyard" => $"修船{SupportRadius(level)}→{SupportRadius(next)}格",
                "smith" => $"武备{SupportRadius(level)}→{SupportRadius(next)}格",
                "tower" => $"塔伤{15 + 1.5*(level-1)}→{15 + 1.5*level}/秒",
                "beacon" => $"视野{13+level}→{13+next}格",
                _ => $"耐久{b.MaxHp}→{b.MaxHp + Cost[b.Kind].MaxHp * .25}"
            };
        }
    }
}
