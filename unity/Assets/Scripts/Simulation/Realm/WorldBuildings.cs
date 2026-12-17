using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed class WorldBuilding
    {
        public int Id, Worker, X, Y, Harvests;
        public string Kind;
        public long Due;
        public bool Ready;
    }

    public sealed partial class RealmState
    {
        public List<WorldBuilding> Buildings = new List<WorldBuilding>();
        public int NextBuildingId;
        public static readonly string[] WorldBuildKinds = { "base", "camp", "farm", "lumber", "ore", "market", "stable" };
        public static string WorldBuildName(string kind) => kind switch {
            "base" => "主城", "camp" => "兵营", "farm" => "农田", "lumber" => "伐木场",
            "ore" => "铁矿场", "market" => "市集", "stable" => "马场", _ => "建筑" };
        public static string WorldBuildModel(string kind) => kind switch {
            "base" => "City", "camp" => "Bandits", "farm" => "Farm", "lumber" => "Lumber",
            "ore" => "Mine", "market" => "Market", "stable" => "Stable", _ => "Village" };
        public static string WorldBuildPurpose(string kind) => kind switch {
            "base" => "建立主城，招募军队", "camp" => "招募军队", "farm" => "每五分钟粮 +14",
            "lumber" => "每五分钟木 +6", "ore" => "每五分钟铁 +6，共 30 轮",
            "market" => "每五分钟铜钱 +6", "stable" => "每刻钟战马 +1", _ => "" };
        public static int WorldBuildWood(string kind) => kind == "base" ? FoundWood : kind == "farm" ? 20 : 30;
        public static string WorldBuildCost(string kind)
        {
            if (kind == "base") return FoundCost;
            if (!FordEconomySim.Cost.TryGetValue(kind, out var c)) return "";
            return $"粮 {c.FoodCost} · 木 {WorldBuildWood(kind)} · 铁 {c.MetalCost}";
        }

        public string CanBuildWorld(string kind, int x, int y)
        {
            if (kind == "base") return CanFound(x, y);
            if (!DirectControl || Array.IndexOf(WorldBuildKinds, kind) < 0) return "请选择建筑";
            if (Paused || InBattle) return "请先继续游戏";
            if (!Local.Founded) return "请先建造主城";
            if (Cells[Local.Capital].Owner != Player) return "主城已经失守";
            if (!IsBuildable(Local.Capital, x, y)) return "请选择出生地的平坦空地，避开资源和水面";
            float radius = Math.Max(1, FoundRadius * .22f);
            if ((x-Local.HomeX)*(x-Local.HomeX)+(y-Local.HomeY)*(y-Local.HomeY) < radius*radius*4)
                return "此处靠近主城，请留出通路";
            foreach (var b in Buildings)
                if ((x-b.X)*(x-b.X)+(y-b.Y)*(y-b.Y) < radius*radius*2.8f) return "建筑重叠，请换个位置";
            var cost = FordEconomySim.Cost[kind];
            if (Local.Food < cost.FoodCost || Local.Wood < WorldBuildWood(kind) || Local.Metal < cost.MetalCost)
                return "库存不足，需要 " + WorldBuildCost(kind);
            return "";
        }

        public string PlaceWorldBuilding(int workerId, string kind, int x, int y)
        {
            if (kind == "base") return FoundWithPawn(workerId, x, y);
            var p = Pawn(workerId);
            if (p == null || p.Kind != WorldPawnKind.Farmer) return "请选择农民施工";
            string error = CanBuildWorld(kind, x, y);
            if (error != "") return error;
            AssignWorker(p.Worker, -1);
            CancelWorldConstruction(workerId);
            var cost = FordEconomySim.Cost[kind];
            Local.Food -= cost.FoodCost; Local.Wood -= WorldBuildWood(kind); Local.Metal -= cost.MetalCost;
            SendPawn(p, x, y, WorldPawnOrder.Build);
            Buildings.Add(new WorldBuilding { Id=NextBuildingId++, Worker=workerId, Kind=kind, X=x, Y=y,
                Due=p.Arrives+cost.TrainSeconds });
            return "";
        }

        void CancelWorldConstruction(int workerId)
        {
            if (Buildings == null) return;
            for (int i=Buildings.Count-1; i>=0; i--)
            {
                var b=Buildings[i];
                if (b.Ready || b.Worker!=workerId) continue;
                var cost=FordEconomySim.Cost[b.Kind];
                Local.Food+=cost.FoodCost; Local.Wood+=WorldBuildWood(b.Kind); Local.Metal+=cost.MetalCost;
                Buildings.RemoveAt(i);
            }
        }

        long NextBuildingEvent(long next)
        {
            if (!DirectControl) return next;
            foreach (var b in Buildings) if (!b.Ready) next=Math.Min(next,Math.Max(Time,b.Due));
            return next;
        }

        bool AdvanceBuildings()
        {
            if (!DirectControl) return false;
            bool changed=false;
            foreach (var b in Buildings)
            {
                if (b.Ready || b.Due>Time) continue;
                b.Ready=true;
                var p=Pawn(b.Worker);
                if (p != null && p.Order==WorldPawnOrder.Build) StopPawnMotion(p);
                Note(WorldBuildName(b.Kind)+"已建成");
                changed=true;
            }
            return changed;
        }

        void WorldBuildingIncome()
        {
            if (!DirectControl || Cells[Local.Capital].Owner!=Player) return;
            foreach (var b in Buildings)
            {
                if (!b.Ready || b.Due>=Time) continue;
                switch (b.Kind)
                {
                    case "farm": Local.Food+=14; break;
                    case "lumber": Local.Wood+=6; break;
                    case "ore": if (b.Harvests++<MineLimit) Local.Metal+=6; break;
                    case "market": Local.Coins+=6; break;
                    case "stable": if (Time%900==0) Local.Horses++; break;
                }
            }
        }

        bool ValidBuildings()
        {
            if (!DirectControl) return true;
            if (Buildings==null || Buildings.Count>2048 || NextBuildingId<0) return false;
            var ids=new HashSet<int>();
            foreach (var b in Buildings)
                if (b==null || b.Id<0 || b.Id>=NextBuildingId || !ids.Add(b.Id) || b.Due<0 || b.Harvests<0 ||
                    Array.IndexOf(WorldBuildKinds,b.Kind)<=0 || !IsBuildable(Local.Capital,b.X,b.Y) ||
                    (!b.Ready && (Pawn(b.Worker)?.Order!=WorldPawnOrder.Build || b.Due<Time))) return false;
            return true;
        }
    }
}
