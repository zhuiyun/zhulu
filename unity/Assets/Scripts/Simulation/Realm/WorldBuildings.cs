using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed class WorldBuilding
    {
        public int Id, Worker=-1, X, Y, Harvests;
        public string Kind;
        public long Due;
        public bool Ready, Automatic;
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

        public bool IsFreePlot(int at,int x,int y) => PlotProblem(at,x,y)=="";

        string PlotProblem(int at,int x,int y)
        {
            if(!IsBuildable(at,x,y)) return HasCampaignPlots
                ? "请避开王城、道路、资源、水面和陡坡" : "请选择出生地的平坦空地，避开资源和水面";
            if(FreePlacement && at==Local.Capital && OtherSeatAt(x,y,!Local.Founded)) return "此地已有其他势力";
            if(at!=Local.Capital || !Local.Founded) return "";
            float radius = Math.Max(.65f, SiteRadius * .22f);
            if ((x-Local.HomeX)*(x-Local.HomeX)+(y-Local.HomeY)*(y-Local.HomeY) < radius*radius*4)
                return "此处靠近主城，请留出通路";
            float spacing=HasCampaignPlots ? 5f : radius*radius*2.8f;
            foreach (var b in Buildings)
                if ((x-b.X)*(x-b.X)+(y-b.Y)*(y-b.Y) < spacing) return "建筑重叠，请换个位置";
            return "";
        }

        public string CanBuildWorld(string kind, int x, int y)
        {
            if (kind == "base") return CanFound(x, y);
            if (!DirectControl || Array.IndexOf(WorldBuildKinds, kind) < 0) return "请选择建筑";
            if (Paused || InBattle) return "请先继续游戏";
            if (!Local.Founded) return "请先建造主城";
            if (Cells[Local.Capital].Owner != Player) return "主城已经失守";
            string problem=PlotProblem(Local.Capital,x,y);
            if(problem!="") return problem;
            var cost = FordEconomySim.Cost[kind];
            if (Local.Food < cost.FoodCost || Local.Wood < WorldBuildWood(kind) || Local.Metal < cost.MetalCost)
                return "库存不足，需要 " + WorldBuildCost(kind);
            return "";
        }

        public string PlaceWorldBuilding(int workerId, string kind, int x, int y) => PlaceWorldBuilding(kind,x,y);

        public string PlaceWorldBuilding(string kind, int x, int y)
        {
            string error = CanBuildWorld(kind, x, y);
            if (error != "") return error;
            if(kind=="base")
            { Local.Food-=FoundFood; Local.Wood-=FoundWood; Local.Metal-=FoundIron; }
            else
            {
                var cost=FordEconomySim.Cost[kind];
                Local.Food-=cost.FoodCost; Local.Wood-=WorldBuildWood(kind); Local.Metal-=cost.MetalCost;
            }
            Buildings.Add(new WorldBuilding { Id=NextBuildingId++, Worker=-1, Automatic=true,Kind=kind, X=x, Y=y,
                Due=Time+(kind=="base"?30:FordEconomySim.Cost[kind].TrainSeconds) });
            if(kind=="base") ReserveCapital(x,y);
            return "";
        }

        void RefundWorldBuilding(WorldBuilding b)
        {
            if(b.Kind=="base") {Local.Food+=FoundFood;Local.Wood+=FoundWood;Local.Metal+=FoundIron;}
            else {var cost=FordEconomySim.Cost[b.Kind]; Local.Food+=cost.FoodCost;Local.Wood+=WorldBuildWood(b.Kind);Local.Metal+=cost.MetalCost;}
        }

        public string CancelWorldBuilding(int id)
        {
            var b=Buildings.Find(q=>q.Id==id);
            if(b==null || b.Ready) return "请选择未完成的建筑";
            if(Paused || InBattle) return "请先继续游戏";
            RefundWorldBuilding(b); Buildings.Remove(b);
            var p=Pawn(b.Worker); if(p!=null && p.Order==WorldPawnOrder.Build) StopPawnMotion(p);
            return "";
        }

        void CancelWorldConstruction(int workerId)
        {
            if (Buildings == null) return;
            for (int i=Buildings.Count-1; i>=0; i--)
            {
                var b=Buildings[i];
                if (b.Ready || b.Automatic || b.Worker!=workerId) continue;
                RefundWorldBuilding(b);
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
            for(int i=Buildings.Count-1;i>=0;i--)
            {
                var b=Buildings[i];
                if (b.Ready || b.Due>Time) continue;
                if(b.Kind=="base")
                {
                    string error=FoundFor(Player,b.X,b.Y,true);
                    if(error!="") {RefundWorldBuilding(b);Note(error);}
                    Buildings.RemoveAt(i); changed=true; continue;
                }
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
                    Array.IndexOf(WorldBuildKinds,b.Kind)<0 ||
                    (!IsBuildable(Local.Capital,b.X,b.Y) && !RetiredPlot(b.X,b.Y,b.Kind=="base")) ||
                    (b.Kind=="base" && (b.Ready || Local.Founded)) ||
                    (!b.Ready && (b.Due<Time || (!b.Automatic && Pawn(b.Worker)?.Order!=WorldPawnOrder.Build)))) return false;
            if(Buildings.FindAll(b=>b.Kind=="base").Count>1) return false;
            return true;
        }
    }
}
