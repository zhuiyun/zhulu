using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    [Serializable]
    public sealed class WorldBuilding
    {
        public int Id, Worker=-1, X, Y, Harvests;
        public int DistrictPlusOne; // Zero is a capital facility or a legacy placement.
        public string Kind;
        public long Due, ClearDue;
        public List<int> Objects;
        public int Salvage;
        public bool Ready, Automatic, Silent, Shut, Spent;
        public bool RallyEnabled;
        public float RallyX, RallyY;
        public int RallyGroup, RepeatUnitPlusOne;
        public int Health=100, Facing, Priority;
    }

    public sealed partial class RealmState
    {
        public List<WorldBuilding> Buildings = new List<WorldBuilding>();
        public int NextBuildingId;
        public static readonly string[] WorldBuildKinds = { "base", "camp", "farm", "lumber", "ore", "market", "stable" };
        public static string WorldBuildName(string kind) => Array.IndexOf(Sites,kind)>=0?SiteLabels[Array.IndexOf(Sites,kind)]:kind switch {
            "clear" => "开垦", "single" => "单个清除", "base" => "主城", "camp" => "兵营", "farm" => "农田", "lumber" => "伐木场",
            "ore" => "铁矿场", "market" => "市集", "stable" => "马场", _ => "建筑" };
        public static string WorldBuildModel(string kind) => kind switch {
            "wall"=>"Rampart","gate"=>"Pass","house"=>"Village","clinic"=>"Infirmary","tower"=>"Beacon","workshop"=>"Arsenal","stakes"=>"Chevaux","trap"=>"Pitfall",
            "base" => "City", "camp" => "Barracks", "farm" => "Farm", "lumber" => "Lumber",
            "ore" => "Mine", "market" => "Market", "stable" => "Stable", _ => "Village" };
        public static string WorldBuildPurpose(string kind) => kind switch {
            "clear" => "点地面选择范围", "base" => "建立主城，招募军队", "camp" => "招募军队", "farm" => "每五分钟粮 +14",
            "lumber" => "每五分钟木 +6", "ore" => "每五分钟铁 +6，共 30 轮",
            "market" => "每五分钟铜钱 +6", "stable" => "每刻钟战马 +1", _ => "" };
        public static int WorldBuildWood(string kind) => kind == "base" ? FoundWood : kind == "farm" ? 20 : 30;
        public static string WorldBuildCost(string kind)
        {
            if(IsClearing(kind)) return "清理草木和散石";
            if (kind == "base") return FoundCost;
            if (!RealmRules.Cost.TryGetValue(kind, out var c)) return "";
            return $"粮 {c.FoodCost} · 木 {WorldBuildWood(kind)} · 铁 {c.MetalCost}";
        }

        public const float KeepScale=.56f;
        // World-space widths derived from the packed meshes. Keep walls flush.
        public const int WallStep=4;
        public static float SiteScale(string kind) => kind switch {
            "camp"=>.72f, "workshop"=>.81f, "clinic"=>.76f, "house"=>.60f,
            "farm"=>.62f, "market"=>.60f, "gate"=>.53f, "tower"=>.67f,
            "wall"=>WallStep/6f, "stakes" or "trap"=>.68f, _=>.5f
        };
        public static float BuildingRadius(string kind) => kind switch {
            "camp"=>3.25f, "gate"=>3.05f, "workshop"=>2.9f, "farm"=>2.95f, "market"=>2.8f,
            "clinic"=>2.75f, "wall"=>WallStep*.5f, "trap" or "stakes"=>2.1f,
            "tower"=>2.55f, "house"=>2.5f, _=>2f
        };
        public bool IsFreePlot(int at,int x,int y,string kind=null) => PlotProblem(at,x,y,kind)=="";

        string PlotProblem(int at,int x,int y,string kind)
        {
            if(!IsBuildable(at,x,y)) return HasCampaignPlots
                ? "请避开王城、道路、资源、水面和陡坡" : "请选择出生地的平坦空地，避开资源和水面";
            if(FreePlacement && at==Local.Capital && OtherSeatAt(x,y,!Local.Founded)) return "此地已有其他势力";
            if(at!=Local.Capital || !Local.Founded) return "";
            float radius = Math.Max(.65f, SiteRadius * .22f);
            if ((x-Local.HomeX)*(x-Local.HomeX)+(y-Local.HomeY)*(y-Local.HomeY) < radius*radius*4)
                return "此处靠近主城，请留出通路";
            if(Empire && HasCampaignPlots)
            {
                float margin=BuildingRadius(kind);
                int ax=Math.Abs(x-Local.HomeX),south=y-Local.HomeY;
                if(ax<WallHalfWidth+margin && south>WallNorth-margin && south<WallSouth+margin)
                    return "请避开主城外墙";
                if(ax<1.36f+margin && south>=WallSouth && south<CapitalAvenueLength(Local.HomeX,Local.HomeY)+margin)
                    return "请留出主城通路";
            }
            float spacing=HasCampaignPlots ? 5f : radius*radius*2.8f;
            foreach (var b in Buildings)
                {
                if(IsClearing(b.Kind)) continue;
                int dx=Math.Abs(x-b.X), dy=Math.Abs(y-b.Y);
                if(Empire && HasCampaignPlots ? Math.Max(dx,dy)<BuildingRadius(kind)+BuildingRadius(b.Kind)
                    : dx*dx+dy*dy<spacing) return "建筑重叠，请换个位置";
            }
            return "";
        }

        int ProductionDistrict(int x,int y)
        {
            int anchor=Local.Capital;
            if(Empire && HasCampaignPlots)
            {
                int bestDist=(x-Local.HomeX)*(x-Local.HomeX)+(y-Local.HomeY)*(y-Local.HomeY);
                foreach(var cell in Cells)
                {
                    if(cell.Owner!=Player || cell.Id==Local.Capital) continue;
                    if(cell.Borough<=0 && cell.Site!=WorldSite.City && cell.Site!=WorldSite.Village) continue;
                    int d=(x-cell.X)*(x-cell.X)+(y-cell.Y)*(y-cell.Y);
                    if(d<bestDist && d<=BuildRadius*BuildRadius) { bestDist=d; anchor=cell.Id; }
                }
            }
            return anchor;
        }
        public string CanBuildWorld(string kind, int x, int y)
        {
            if(WatchWorld) return "观战中无法下令";
            if(OccupiedTown(x,y,BuildingRadius(kind)))return "此地已有城镇建筑";
            if(Buildings.Count>=2048) return "建设队列已满";
            if(CanOpenLand)
            {
                var keys=new List<int>();
                var plan=Survey(kind,x,y,keys);
                if(LandReserved(keys)) return "范围内已有清障任务";
                if(kind=="clear")
                {
                    if(!DirectControl || Paused || WatchWorld) return "当前不能开垦";
                    if(OtherSeatAt(x,y,true)) return "请避开其他势力";
                    return plan.Count==0?"附近没有可清除的草木或散石":"";
                }
            }
            if (kind == "base") return CanFound(x, y);
            if (!DirectControl || Array.IndexOf(Empire?Sites:WorldBuildKinds, kind) < 0) return "请选择建筑";
            if (Paused) return "请先继续游戏";
            if (!Local.Founded) return "请先建造主城";
            if (Cells[Local.Capital].Owner != Player) return "主城已经失守";
            int anchor=ProductionDistrict(x,y);
            string problem=PlotProblem(anchor,x,y,kind);
            if(problem!="") return problem;
            if(Empire)return Array.IndexOf(Sites,kind)>=5 && Local.Tier<2?"主城二级解锁":Local.Coins<Price(kind)?"铜钱不足":"";
            var cost = RealmRules.Cost[kind];
            if (Local.Food < cost.FoodCost || Local.Wood < WorldBuildWood(kind) || Local.Metal < cost.MetalCost)
                return "库存不足，需要 " + WorldBuildCost(kind);
            return "";
        }

        public string PlaceWorldBuilding(int workerId, string kind, int x, int y) => PlaceWorldBuilding(kind,x,y);

        public string PlaceWorldBuilding(string kind, int x, int y, int facing=0)
        {
            if((uint)facing>=360)return "无效朝向";
            string error = CanBuildWorld(kind, x, y);
            if (error != "") return error;
            var keys=new List<int>();
            var plan=Survey(kind,x,y,keys);
            if(Empire&&!IsClearing(kind))Local.Coins-=Price(kind);
            else if(kind=="base")
            { Local.Food-=FoundFood; Local.Wood-=FoundWood; Local.Metal-=FoundIron; }
            else if(!IsClearing(kind))
            {
                var cost=RealmRules.Cost[kind];
                Local.Food-=cost.FoodCost; Local.Wood-=WorldBuildWood(kind); Local.Metal-=cost.MetalCost;
            }
            int district=Stewardship && (kind=="market"||kind=="farm")?ProductionDistrict(x,y):Local.Capital;
            Buildings.Add(new WorldBuilding { Id=NextBuildingId++, Worker=-1, Automatic=true,Kind=kind, Facing=facing, X=x, Y=y,
                DistrictPlusOne=district==Local.Capital?0:district+1,
                ClearDue=plan.Count==0?0:Time+plan.Seconds, Objects=plan.Count==0?null:keys, Salvage=plan.Wood,
                Due=Time+plan.Seconds+(IsClearing(kind)?0:kind=="base"?30:Empire?20:RealmRules.Cost[kind].TrainSeconds) });
            Forward?.Invoke(new AtlasOrder{Op="build",Id=facing,A=x,B=y,Kind=kind});
            if(kind=="base") ReserveCapital(x,y);
            return "";
        }

        void RefundWorldBuilding(WorldBuilding b)
        {
            if(IsClearing(b.Kind)) return;
            if(Empire){Local.Coins+=Price(b.Kind);return;}
            if(b.Kind=="base") {Local.Food+=FoundFood;Local.Wood+=FoundWood;Local.Metal+=FoundIron;}
            else {var cost=RealmRules.Cost[b.Kind]; Local.Food+=cost.FoodCost;Local.Wood+=WorldBuildWood(b.Kind);Local.Metal+=cost.MetalCost;}
        }

        public string CancelWorldBuilding(int id)
        {
            var b=Buildings.Find(q=>q.Id==id);
            if(b==null || b.Ready) return "请选择未完成的建筑";
            if(Paused || WatchWorld) return "请先继续游戏";
            Forward?.Invoke(new AtlasOrder{Op="cancel",Id=id});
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
            foreach (var b in Buildings) if (!b.Ready) next=Math.Min(next,Math.Max(Time,b.ClearDue>0?b.ClearDue:b.Due));
            return next;
        }

        bool AdvanceBuildings()
        {
            if (!DirectControl) return false;
            bool changed=false;
            for(int i=Buildings.Count-1;i>=0;i--)
            {
                var b=Buildings[i];
                if(b.ClearDue>0 && b.ClearDue<=Time)
                {
                    FinishLand(b.Objects,b.Salvage,Player);
                    Note($"清障完成 · {b.Objects.Count} 处 · {(Empire?"铜钱":"木材")} +{b.Salvage}");
                    b.ClearDue=0; b.Objects=null; b.Salvage=0;
                    changed=true;
                    if(IsClearing(b.Kind))
                    {
                        var farmer=Pawn(b.Worker);
                        if(farmer?.Order==WorldPawnOrder.Build) StopPawnMotion(farmer);
                        Buildings.RemoveAt(i);
                        AutoGather(farmer);
                        continue;
                    }
                }
                if (b.Ready || b.Due>Time) continue;
                if(b.Kind=="base")
                {
                    string error=FoundFor(Player,b.X,b.Y,true);
                    if(error!="") {RefundWorldBuilding(b);Note(error);}
                    else Local.HomeFacing=b.Facing;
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
            if (Empire || !DirectControl || Cells[Local.Capital].Owner!=Player) return;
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

        bool ValidLandOrder(WorldBuilding b)
        {
            if(b.ClearDue==0) return !IsClearing(b.Kind) && b.Salvage==0 && (b.Objects==null || b.Objects.Count==0);
            if(!CanOpenLand || b.Ready || b.ClearDue<Time || b.ClearDue>b.Due ||
                b.Objects==null || b.Objects.Count==0) return false;
            if(b.Kind=="single")
            {
                if(b.Automatic || b.Objects.Count!=1 || b.ClearDue!=b.Due || Pawn(b.Worker)?.Kind!=WorldPawnKind.Farmer) return false;
                int key=b.Objects[0];
                return key>=0 && key<KeyWidth*CampaignHeight*4 && !removed.Contains(key) &&
                    !float.IsNaN(ObjectSize(key)) && b.Salvage==FarmerWood(ObjectSize(key)) &&
                    b.X==(int)Math.Round(PropX(key)) && b.Y==(int)Math.Round(PropY(key));
            }
            if(!b.Automatic) return false;
            var expected=new List<int>();
            var plan=Survey(b.Kind,b.X,b.Y,expected);
            if(plan.Wood!=b.Salvage || expected.Count!=b.Objects.Count) return false;
            for(int i=0;i<expected.Count;i++) if(expected[i]!=b.Objects[i]) return false;
            return true;
        }

        bool ValidBuildings()
        {
            if (!DirectControl) return true;
            if (Buildings==null || Buildings.Count>2048 || NextBuildingId<0) return false;
            var ids=new HashSet<int>();
            var claimed=new HashSet<int>();
            foreach(var job in Buildings)
                if(job?.Objects!=null) foreach(int key in job.Objects) if(!claimed.Add(key)) return false;
            foreach (var b in Buildings)
                if (b==null || b.Id<0 || b.Id>=NextBuildingId || !ids.Add(b.Id) || b.Due<0 || b.Harvests<0 ||
                    !ValidLandOrder(b) || !IsClearing(b.Kind) && (Array.IndexOf(Empire?Sites:WorldBuildKinds,b.Kind)<0 ||
                    (!IsBuildable(Local.Capital,b.X,b.Y) && !RetiredPlot(b.X,b.Y,b.Kind=="base"))) ||
                    (b.Kind=="base" && (b.Ready || Local.Founded)) ||
                    (!b.Ready && (b.Due<Time || (!b.Automatic && Pawn(b.Worker)?.Order!=WorldPawnOrder.Build)))) return false;
            if(Buildings.FindAll(b=>b.Kind=="base").Count>1) return false;
            return true;
        }
    }
}
