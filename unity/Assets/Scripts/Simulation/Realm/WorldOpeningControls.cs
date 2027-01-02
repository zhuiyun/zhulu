using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public static string CapitalTitle(string name) => name.EndsWith("城",StringComparison.Ordinal) ? name : name+"城";

        // System names use a place name, with a geographic prefix only for collisions.
        string AvailablePowerName(string place)
        {
            int dot=place.IndexOf('·');
            if(dot>0 && dot+1<place.Length && char.IsDigit(place[dot+1]))place=place.Substring(0,dot);
            bool Taken(string name)=>Powers.Exists(p=>p.Name==name);
            if(!Taken(place))return place;
            const string prefixes="东南西北上下新古前后中远";
            foreach(char prefix in prefixes)
                if(!Taken(prefix+place))return prefix+place;
            foreach(char first in "青云沧临长白锦宁昭平玉金")
                foreach(char last in "山川江河海阳陵安州原泉泽")
                {
                    string name=$"{first}{last}{place}";
                    if(!Taken(name))return name;
                }
            throw new InvalidOperationException("势力名称已用尽");
        }

        public void RestorePowerNames()
        {
            if(!Sandbox)return;
            for(int i=0;i<Powers.Count;i++)
            {
                var power=Powers[i];
                string old=power.Name;
                if(power.CustomName||string.IsNullOrEmpty(old))continue;
                int dot=old.LastIndexOf('·');
                if(dot<=0 || !int.TryParse(old.Substring(dot+1),out int number) || number!=i+1)continue;
                power.Name=AvailablePowerName(old.Substring(0,dot));
                if((uint)power.Capital>=Cells.Count)continue;
                var seat=Cells[power.Capital];
                if(seat.Name==old)seat.Name=power.Name;
                else if(seat.Name==CapitalTitle(old))seat.Name=CapitalTitle(power.Name);
            }
        }

        public static string NameProblem(string value)
        {
            string name=(value??"").Trim();
            if(name.Length==0) return "请填写名称";
            if(new StringInfo(name).LengthInTextElements>8) return "名称最多 8 个字";
            foreach(char ch in name)
                if(!char.IsLetterOrDigit(ch) && ch!=' ' && ch!='·' && ch!='-' && ch!='_')
                    return "名称可使用汉字、字母、数字、空格、·、- 或 _";
            return "";
        }

        public string SetOpeningName(string name)
        {
            if(!Sandbox || Time!=0 || Local.Founded) return "请在开局前设置名称";
            string error=NameProblem(name);
            if(error!="") return error;
            Local.Name=name.Trim().Normalize(NormalizationForm.FormC);
            Local.CustomName=true;
            return "";
        }

        public string FoundShortage()
        {
            var parts=new List<string>(3);
            if(Local.Food<FoundFood) parts.Add("粮 "+(FoundFood-Local.Food));
            if(Local.Wood<FoundWood) parts.Add("木 "+(FoundWood-Local.Wood));
            if(Local.Metal<FoundIron) parts.Add("铁 "+(FoundIron-Local.Metal));
            return parts.Count==0 ? "建城物资已齐备" : "还缺 "+string.Join(" · ",parts);
        }

        public int WorkerResource(int worker)
        {
            var tasks=Local.Gathering;
            return tasks!=null && (uint)worker<tasks.Length && tasks[worker]!=null ? tasks[worker].Resource : -1;
        }

        public void GatherTarget(int worker,int resource,out float x,out float y)
        {
            var c=Cells[Local.Capital]; x=c.ResourceXY[resource*2]; y=c.ResourceXY[resource*2+1];
            var p=Pawns?.Find(q=>q.Kind==WorldPawnKind.Farmer && q.Worker==worker);
            if(p==null) return;
            PawnPosition(p,Time,out float px,out float py);
            double approach=Math.Atan2(py-y,px-x);
            float radius=Math.Max(2.4f,SiteRadius*.42f);
            // Keep the shortest approach for a lone worker. Reserve space at
            // the deposit for other workers, including those still en route.
            float best=-1, bx=x, by=y;
            for(int slot=0;slot<12;slot++)
            {
                double angle=approach+(slot%2==0 ? slot/2 : -(slot+1)/2)*Math.PI/6;
                float tx=x+(float)Math.Cos(angle)*radius, ty=y+(float)Math.Sin(angle)*radius;
                if(tx<0 || ty<0 || tx>=Width || ty>=WorldHeight || InCapitalFootprint(tx,ty) || TerrainBlocked(tx,ty) || ObstacleAt(tx,ty)) continue;
                float gap=radius*radius;
                foreach(var q in Pawns)
                    if(q!=p && q.Order==WorldPawnOrder.Gather)
                        gap=Math.Min(gap,(tx-q.ToX)*(tx-q.ToX)+(ty-q.ToY)*(ty-q.ToY));
                if(gap>best) { best=gap; bx=tx; by=ty; }
                if(best>=radius*radius*.85f) break;
            }
            x=bx; y=by;
        }

        // Only dispatch on lifecycle events. A manual stop or move must stay in force.
        public bool OpeningWorkAssigned;

        void StartOpeningWork()
        {
            if(!Empire || !DirectControl || !Sandbox || AllAI || WatchWorld || OpeningWorkAssigned ||
               Paused || Pawns==null || !Pawns.Exists(p=>p.Kind==WorldPawnKind.Farmer)) return;
            OpeningWorkAssigned=true;
            foreach(var pawn in Pawns) AutoGather(pawn);
        }

        bool WorkPathClear(float x,float y)
        {
            if(TerrainBlocked(x,y) || InCapitalFootprint(x,y) || ObstacleAt(x,y)) return false;
            int bc=Buildings.Count;
            for(int i=0;i<bc;i++)
            {
                var b=Buildings[i];
                if(Math.Abs(x-b.X)>=5f || Math.Abs(y-b.Y)>=5f) continue;
                if(IsClearing(b.Kind) || b.Kind=="base" || b.Kind=="trap" || (b.Kind=="gate"&&!b.Shut)) continue;
                float r=BuildingRadius(b.Kind);
                if(Math.Abs(x-b.X)<r && Math.Abs(y-b.Y)<r) return false;
            }
            return true;
        }

        public const int DefaultFoodShare=50;
        // Preserve the original serialized field for campaigns predating the
        // fixed split. New games and their peers have no ratio command.
        public int FoodShare=DefaultFoodShare;
        public int FarmShare => Stewardship?DefaultFoodShare:Math.Clamp(FoodShare,0,100);
        public int EmployIdle()
        {
            if(!Empire||Paused||WatchWorld||AllAI||!DirectControl)return 0;
            ReportOrder("resume-work",0);
            int n=0;
            foreach(var p in Pawns){
                if(p.Kind!=WorldPawnKind.Farmer||p.Order!=WorldPawnOrder.Idle)continue;
                AutoGather(p,false);
                if(p.Order==WorldPawnOrder.Gather)n++;
            }
            return n;
        }

        void AutoGather(WorldPawn pawn,bool forward=true)
        {
            if(!Empire || !DirectControl || AllAI || WatchWorld || pawn==null ||
               pawn.Kind!=WorldPawnKind.Farmer || pawn.Order!=WorldPawnOrder.Idle ||
               WorkerResource(pawn.Worker)>=0 || !Local.Active) return;
            // The two trading sites both yield coins. Split labour by output, then by site.
            int[] busy=new int[3];
            if(Local.Gathering!=null)
                foreach(var task in Local.Gathering)
                    if(task!=null && (uint)task.Resource<3) busy[task.Resource]++;
            PawnPosition(pawn,Time,out float sx,out float sy);
            int best=-1;
            float score=float.MaxValue;
            float[] route=null;
            for(int k=0;k<3;k++)
            {
                if(GatherCheck(k)!="") continue;
                GatherTarget(pawn.Worker,k,out float gx,out float gy);
                int total=busy[0]+busy[1]+busy[2]+1;
                bool food=busy[0]*100+50<=total*FarmShare;
                float rank=((k==0)==food?0:1000)+busy[k]*10;
                float dx=gx-sx,dy=gy-sy;
                float weight=rank+Math.Min(9f,(float)Math.Sqrt(dx*dx+dy*dy)*.1f);
                if(weight>=score) continue;
                var path=WorldRouting.Find(sx,sy,gx,gy,WorkPathClear,.5f,Width,WorldHeight,ActiveTerrain,ClearCapital);
                if(path==null) continue;
                best=k; score=weight; route=path;
            }
            if(best<0)return;
            if(forward)AssignWorker(pawn.Worker,best,route);
            else AssignWorkerFor(Player,pawn.Worker,best,route);
        }

        public string AssignWorker(int worker,int resource,float[] route=null) {
            var error=AssignWorkerFor(Player,worker,resource,route);
            if(error=="")Forward?.Invoke(new AtlasOrder{Op="gather",Id=worker,A=resource,Route=route});
            return error;
        }

        string AssignWorkerFor(int side,int worker,int resource,float[] route=null)
        {
            if(!Sandbox || (uint)side>=Powers.Count || worker<0 || worker>=(Empire?Powers[side].Workers:Math.Min(4,Powers[side].Workers)))
                return "请选择己方农民";
            if(resource < -1 || resource>2) return "请选择粮草、木材或铁矿";
            if(resource>=0)
            {
                string error=GatherCheck(side,resource);
                if(error!="") return error;
            }
            var f=Powers[side];
            if(Empire) {int n=Math.Max(4,f.Workers);if(f.Gathering==null||f.Gathering.Length<n){Array.Resize(ref f.Gathering,n);for(int i=0;i<n;i++) f.Gathering[i]??=new WorldWorker();}}
            else if(f.Gathering==null || f.Gathering.Length!=4)
                f.Gathering=new[]{new WorldWorker(),new WorldWorker(),new WorldWorker(),new WorldWorker()};
            var task=f.Gathering[worker]??(f.Gathering[worker]=new WorldWorker());
            // Repeated taps do not restart an in-progress collection.
            var pawn = DirectControl && side == Player ? Pawns.Find(p => p.Kind == WorldPawnKind.Farmer && p.Worker == worker) : null;
            if(task.Resource==resource && (pawn == null || resource < 0 || pawn.Order == WorldPawnOrder.Gather)) return "";
            float length=0;
            if(pawn!=null && resource>=0 && (route?.Length>0 || ActiveTerrain!=null))
            {
                PawnPosition(pawn,Time,out float sx,out float sy);
                GatherTarget(worker,resource,out float gx,out float gy);
                if(route==null || route.Length==0)
                    route=WorldRouting.Find(sx,sy,gx,gy,WorkPathClear,.5f,Width,WorldHeight,ActiveTerrain,ClearCapital);
                string error=ValidateWorldRoute(route,sx,sy,gx,gy,out length);
                if(error!="")return error;
            }
            if (pawn != null) CancelWorldConstruction(pawn.Id);
            if(LivingWorld && pawn==null && resource>=0 && (side!=Player||AllAI))
            {
                if(!SendWorker(side,worker,resource,task))return "资源点不可达";
                task.Resource=resource;return "";
            }
            task.Resource=resource;
            task.Due=resource<0 ? 0 : Time+WorkerSeconds;
            if (pawn != null)
            {
                if (resource < 0) StopPawnMotion(pawn);
                else
                {
                    GatherTarget(worker,resource,out float x,out float y);
                    SendPawn(pawn,x,y,WorldPawnOrder.Gather);
                    if(route?.Length>0) ApplyWorldRoute(pawn,route,length);
                    task.Due = pawn.Arrives + WorkerSeconds;
                }
            }
            return "";
        }

        long NextGathering(long end)
        {
            if(!Sandbox) return end;
            foreach(var f in Powers)
                if(f.Gathering!=null) foreach(var task in f.Gathering)
                    if(task!=null&&task.Sheltered)end=Math.Min(end,Time-Time%2+2);
                    else if(task!=null && task.Resource>=0) end=Math.Min(end,Math.Max(Time,task.Due));
            return end;
        }

        bool FinishGathering()
        {
            if(!Sandbox) return false;
            bool changed=false;
            for(int side=0;side<Powers.Count;side++)
            {
                var f=Powers[side];
                if(f.Gathering==null) continue;
                bool swap=IsPeer(side);
                if(swap)SwapSeat();
                try {
                for(int i=0;i<f.Gathering.Length;i++)
                {
                    var task=f.Gathering[i];
                    if(task==null || task.Resource<0 || task.Due>Time) continue;
                    changed=true;
                    if(task.Sheltered){task.Due=Time+WorkerSeconds;continue;}
                    bool collected=i<f.Workers && GatherFor(side,task.Resource,false)=="";
                    if(collected && Stewardship)task.LastHarvest=Time;
                    if(!collected || GatherLeftAt(f.Capital,task.Resource)==0)
                    {
                        if(collected && side==Player) Note(GatherText(task.Resource).Substring(0,2)+"资源已采尽");
                        task.Resource=-1; task.Due=0;
                        // Reassign only computer workers. Compare stock in
                        // collection cycles, preserving the normal travel timer.
                        if((side!=Player || AllAI) && f.Active && i<f.Workers)
                        {
                            int best=-1, stock=int.MaxValue;
                            for(int k=0;k<3;k++)
                            {
                                if(GatherLeftAt(f.Capital,k)==0) continue;
                                int cycles=k==0?f.Food/40:Empire?f.Coins/15:k==1?f.Wood/30:f.Metal/15;
                                if(cycles<stock) { stock=cycles; best=k; }
                            }
                            if(best>=0) AssignWorkerFor(side,i,best);
                        }
                        else if (DirectControl && side == Player)
                        {
                            var pawn = Pawns.Find(p => p.Kind == WorldPawnKind.Farmer && p.Worker == i);
                            if (pawn != null) { StopPawnMotion(pawn); AutoGather(pawn); }
                        }
                    }
                    else task.Due=Time+WorkerSeconds;
                }
                } finally {if(swap)SwapSeat();}
            }
            return changed;
        }
    }
}
