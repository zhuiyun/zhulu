using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Groups store identity only. Saving a selection never moves a soldier.
        public string SaveWorldGroup(int slot,IReadOnlyList<int> selected,bool append)
        {
            if(!DirectControl || slot<1 || slot>MaxCommandGroups || selected==null || selected.Count==0)
                return "请先选中军队";
            var members=new HashSet<int>(selected);
            int eligible=0;
            foreach(var p in Pawns)
                if(members.Contains(p.Id) && PawnSoldiers(p)>0) eligible++;
            if(eligible!=members.Count) return "选兵已变化，请重新选择";
            foreach(var p in Pawns)
            {
                if(members.Contains(p.Id)) { p.CommandGroup=slot; p.Detached=false; ReportGroup(p); }
                else if(!append && p.CommandGroup==slot) { p.CommandGroup=0; p.Detached=false; ReportGroup(p); }
            }
            return "";
        }

        // Temporary detachments stay on the original roster. Rejoining only
        // restores card selection; it must never interrupt an active march.
        public void RejoinWorldGroup(int slot)
        {
            if(slot<1 || slot>MaxCommandGroups) return;
            foreach(var p in Pawns) if(p.CommandGroup==slot) { p.Detached=false; ReportGroup(p); }
        }

        // Preview and commit use the same ordered membership. Keep nearby recruits together.
        public int[] PlanWorldGroups()
        {
            if(!DirectControl) return Array.Empty<int>();
            var open=new bool[MaxCommandGroups+1];
            for(int s=1;s<=MaxCommandGroups;s++) open[s]=true;
            var ids=new List<int>();
            foreach(var p in Pawns)
            {
                if(p.CommandGroup>0 && p.CommandGroup<=MaxCommandGroups) open[p.CommandGroup]=false;
                else if(p.CommandGroup==0 && p.Order==WorldPawnOrder.Idle && PawnSoldiers(p)>0) ids.Add(p.Id);
            }
            var chosen=new List<int>();
            for(int slot=1;slot<=MaxCommandGroups && chosen.Count<3;slot++) if(open[slot]) chosen.Add(slot);
            int slots=chosen.Count;
            if(slots==0 || ids.Count==0) return Array.Empty<int>();
            var plan=new int[ids.Count*2];
            int i=0;
            foreach(int slot in chosen)
            {
                int size=(ids.Count-i+slots-1)/slots;
                for(int j=0;j<size;j++,i++)
                {
                    plan[2*i]=ids[i];
                    plan[2*i+1]=slot;
                }
                slots--;
            }
            return plan;
        }

        public string ApplyWorldGroups(int[] preview)
        {
            int[] current=PlanWorldGroups();
            if(preview==null || preview.Length==0 || preview.Length!=current.Length)
                return "空位或空闲士兵已变化，请重新分队";
            var assignments=new Dictionary<int,int>();
            for(int i=0;i<current.Length;i+=2)
            {
                if(preview[i]!=current[i] || preview[i+1]!=current[i+1]) return "分队名单已变化，请重新确认";
                assignments.Add(current[i],current[i+1]);
            }
            foreach(var p in Pawns)
                if(assignments.TryGetValue(p.Id,out int slot)) { p.CommandGroup=slot; ReportGroup(p); }
            return "";
        }

        // The paused preview and the eventual order use the same roads, bridges,
        // gates, buildings and terrain. Planning never changes a unit's orders.
        public float[] WaypointLeg(float sx,float sy,float tx,float ty,Func<float,float,bool> terrain)
        {
            if(!Finite(tx)||!Finite(ty)||tx<0||ty<0||tx>=Width||ty>=WorldHeight)return null;
            bool Open(float x,float y)=>WorkPathClear(x,y)&&(terrain==null||terrain(x,y));
            return WorldRouting.Find(sx,sy,tx,ty,Open,.5f,Width,WorldHeight,ActiveTerrain,ClearCapital);
        }

        // Validate all endpoints and paths before reserving troops or replacing any orders.
        public string MarchWaypoints(IReadOnlyList<int> ids,float[][] marks,Func<float,float,bool> terrain=null)
        {
            if(!Empire||WatchWorld||Paused||ids==null||ids.Count==0||ids.Count!=marks?.Length)return "无法行军";
            var paths=new float[ids.Count][];
            for(int i=0;i<ids.Count;i++){
                var p=Pawn(ids[i]);
                var points=marks[i];
                if(p==null||points==null||points.Length<2||points.Length>16||points.Length%2!=0)return "无效路标";
                PawnPosition(p,Time,out float x,out float y);
                var path=new List<float>{x,y};
                for(int j=0;j<points.Length;j+=2){
                    float tx=points[j],ty=points[j+1];
                    if(!Finite(tx)||!Finite(ty)||tx<0||ty<0||tx>=Width||ty>=WorldHeight)return "路标越界";
                    var part=WaypointLeg(x,y,tx,ty,terrain);
                    if(part==null)return "路线受阻，保留原令";
                    for(int k=2;k<part.Length;k++)path.Add(part[k]);
                    x=tx;y=ty;
                }
                paths[i]=path.ToArray();
            }
            return MarchWorldFormation(ids,paths);
        }

        public string MarchWorldFormation(IReadOnlyList<int> selected,float[][] routes)
        {
            if(!DirectControl || Paused) return "请先继续游戏";
            if(selected==null || selected.Count==0 || selected.Count!=routes?.Length)
                return "请先选中军队";
            var members=new Dictionary<int,WorldPawn>();
            foreach(var pawn in Pawns) members.Add(pawn.Id,pawn);
            var force=new WorldPawn[selected.Count];
            var lengths=new float[selected.Count];
            var mobilized=new Dictionary<int,int>();
            for(int i=0;i<selected.Count;i++)
            {
                if(!members.TryGetValue(selected[i],out var p) || PawnSoldiers(p)<=0)
                    return "军队成员已变化，请重新选兵";
                members.Remove(selected[i]);
                force[i]=p;
                if(p.Soldiers==0)
                {
                    mobilized.TryGetValue(p.Site,out int reserved);
                    if(reserved+1>=Cells[p.Site].Garrison) return "驻军人数已变化";
                    mobilized[p.Site]=reserved+1;
                }
                var path=routes[i];
                if(path==null || path.Length<4) return "部分站位不可达，请更换落点";
                PawnPosition(p,Time,out float sx,out float sy);
                float tx=path[path.Length-2], ty=path[path.Length-1];
                CapitalApproach(ref tx,ref ty);
                string issue=ValidateWorldRoute(path,sx,sy,tx,ty,out lengths[i]);
                if(issue!="") return issue;
            }
            foreach(var pair in mobilized) Cells[pair.Key].Garrison-=pair.Value;
            for(int i=0;i<force.Length;i++)
            {
                var p=force[i];
                var path=routes[i];
                if(p.Soldiers==0) p.Soldiers=1;
                SendPawn(p,path[path.Length-2],path[path.Length-1],WorldPawnOrder.Move);
                ApplyWorldRoute(p,path,lengths[i]);
                Forward?.Invoke(new AtlasOrder{Op="move",Id=p.Id,A=-1,X=path[path.Length-2],Y=path[path.Length-1],Route=path});
            }
            Observe();
            return "";
        }
    }
}
