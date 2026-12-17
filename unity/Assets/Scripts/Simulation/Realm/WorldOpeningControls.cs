using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        public static string CapitalTitle(string name) => name.EndsWith("城",StringComparison.Ordinal) ? name : name+"城";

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
            double angle=Math.Atan2(py-y,px-x)+(worker-1.5)*.16;
            float radius=Math.Max(2.4f,FoundRadius*.38f)*WorldUnit;
            x=Math.Clamp(x+(float)Math.Cos(angle)*radius,0,1199.9f);
            y=Math.Clamp(y+(float)Math.Sin(angle)*radius,0,799.9f);
        }

        public string AssignWorker(int worker,int resource) => AssignWorkerFor(Player,worker,resource);

        string AssignWorkerFor(int side,int worker,int resource)
        {
            if(!Sandbox || (uint)side>=Powers.Count || worker<0 || worker>=Math.Min(4,Powers[side].Workers))
                return "请选择己方农民";
            if(resource < -1 || resource>2) return "请选择粮草、木材或铁矿";
            if(resource>=0)
            {
                string error=GatherCheck(side,resource);
                if(error!="") return error;
            }
            var f=Powers[side];
            if(f.Gathering==null || f.Gathering.Length!=4)
                f.Gathering=new[]{new WorldWorker(),new WorldWorker(),new WorldWorker(),new WorldWorker()};
            var task=f.Gathering[worker]??(f.Gathering[worker]=new WorldWorker());
            // Repeated taps do not restart an in-progress collection.
            var pawn = DirectControl && side == Player ? Pawns.Find(p => p.Kind == WorldPawnKind.Farmer && p.Worker == worker) : null;
            if(task.Resource==resource && (pawn == null || resource < 0 || pawn.Order == WorldPawnOrder.Gather)) return "";
            if (pawn != null) CancelWorldConstruction(pawn.Id);
            task.Resource=resource;
            task.Due=resource<0 ? 0 : Time+WorkerSeconds;
            if (pawn != null)
            {
                if (resource < 0) StopPawnMotion(pawn);
                else
                {
                    GatherTarget(worker,resource,out float x,out float y);
                    SendPawn(pawn,x,y,WorldPawnOrder.Gather);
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
                    if(task!=null && task.Resource>=0) end=Math.Min(end,Math.Max(Time,task.Due));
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
                for(int i=0;i<f.Gathering.Length;i++)
                {
                    var task=f.Gathering[i];
                    if(task==null || task.Resource<0 || task.Due>Time) continue;
                    changed=true;
                    bool collected=i<f.Workers && GatherFor(side,task.Resource,false)=="";
                    if(!collected || GatherLeftAt(f.Capital,task.Resource)==0)
                    {
                        if(collected && side==Player) Note(GatherText(task.Resource).Substring(0,2)+"资源已采尽");
                        task.Resource=-1; task.Due=0;
                        if (DirectControl && side == Player)
                        {
                            var pawn = Pawns.Find(p => p.Kind == WorldPawnKind.Farmer && p.Worker == i);
                            if (pawn != null) StopPawnMotion(pawn);
                        }
                    }
                    else task.Due=Time+WorkerSeconds;
                }
            }
            return changed;
        }
    }
}
