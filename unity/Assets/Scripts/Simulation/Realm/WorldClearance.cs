using System;
using System.Collections.Generic;
using System.IO;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Quarter-tile positions are stable across detail levels, streaming and reloads.
        const int KeyWidth=CampaignWidth*4;
        public List<int> ClearedProps=new List<int>();
        [NonSerialized] byte[] land;
        [NonSerialized] Dictionary<int,List<int>> buckets;
        [NonSerialized] HashSet<int> removed;
        public bool CanOpenLand => FreePlacement && land!=null;
        static int Bucket(int x,int y)=>(y>>3)*512+(x>>3);
        static int PropKey(float x,float y)=>(int)Math.Round(y*4)*KeyWidth+(int)Math.Round(x*4);
        // Use the entire survey, including neighbours across stream seams. Never
        // serialize art omissions as player-cleared objects or award salvage for them.
        [NonSerialized] HashSet<int> omitted;
        public bool RemovedAt(float x,float y)
        {
            int k=PropKey(x,y);
            return removed!=null && (removed.Contains(k) || omitted.Contains(k));
        }

        public static bool SparseStone(float x,float y) =>
            (unchecked((uint)PropKey(x,y)*2654435761u)>>30)!=0;

        static HashSet<int> GroveMask(byte[] data,int first)
        {
            var hide=new HashSet<int>();
            var cells=new Dictionary<int,List<int>>();
            for(int i=first;i<data.Length;i+=8)
            {
                int k=BitConverter.ToInt32(data,i);
                float size=BitConverter.ToSingle(data,i+4);
                if(size<0 && SparseStone(PropX(k),PropY(k))) hide.Add(k);
                if(size<=0) continue;
                int cell=Bucket(k%KeyWidth/4,k/KeyWidth/4);
                if(!cells.TryGetValue(cell,out var list)) cells.Add(cell,list=new List<int>());
                list.Add(k);
                hide.Add(k);
            }
            // Retain the centre and all its neighbours when a six-unit circle
            // includes three or more trees. A pair in open ground stays absent.
            var group=new List<int>(16);
            foreach(var pair in cells) foreach(int k in pair.Value)
            {
                group.Clear();
                for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++)
                {
                    if(!cells.TryGetValue(pair.Key+512*y+x,out var local)) continue;
                    foreach(int p in local)
                    {
                        int dx=k%KeyWidth-p%KeyWidth,dy=k/KeyWidth-p/KeyWidth;
                        if(dx*dx+dy*dy<=24*24) group.Add(p);
                    }
                }
                if(group.Count>=3) foreach(int p in group) hide.Remove(p);
            }
            return hide;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[],HashSet<int>> groves=new();

        public void AttachClearance(byte[] data)
        {
            const int first=4+PlaneBytes;
            if(!FreePlacement || data==null || data.Length<first || (data.Length-first)%8!=0 ||
                BitConverter.ToInt32(data,0)!=0x314c435a)
                throw new InvalidDataException("开垦地块无效");
            var index=new Dictionary<int,List<int>>();
            ClearedProps??=new List<int>();
            var seen=new HashSet<int>(ClearedProps);
            int last=-1;
            for(int i=first;i<data.Length;i+=8)
            {
                int key=BitConverter.ToInt32(data,i);
                float radius=Math.Abs(BitConverter.ToSingle(data,i+4));
                if(key<=last || key>=KeyWidth*4*CampaignHeight || !(radius>=0 && radius<=3))
                    throw new InvalidDataException("障碍数据无效");
                last=key;
                seen.Remove(key);
                int bucket=Bucket(key%KeyWidth/4,key/KeyWidth/4);
                if(!index.TryGetValue(bucket,out var list)) index.Add(bucket,list=new List<int>());
                list.Add(i);
            }
            omitted=groves.GetValue(data,bytes=>GroveMask(bytes,first));
            removed=new HashSet<int>(ClearedProps);
            if(seen.Count!=0 || removed.Count!=ClearedProps.Count) throw new InvalidDataException("开垦记录无效");
            land=data; buckets=index;
        }

        bool SafeFoundation(int x,int y)
        {
            if(!CanOpenLand || (uint)x>=Width || (uint)y>=WorldHeight) return false;
            int bit=y*Width+x;
            return (land[4+(bit>>3)] & (1<<(bit&7)))!=0;
        }

        public static bool IsClearing(string kind)=>kind=="clear" || kind=="single";
        public static float ClearRadius(string kind)=>kind=="single"?1.5f:6;
        public struct LandPlan
        {
            public int Trees, Grass, Rocks, Wood, Seconds;

            public int Count=>Trees+Rocks+Grass;
        }

        public LandPlan Survey(string kind,int x,int y,List<int> keys=null)
        {
            var plan=new LandPlan();
            if(!CanOpenLand || (uint)x>=Width || (uint)y>=WorldHeight) return plan;
            bool palace=kind=="base", area=IsClearing(kind);
            float reach=palace?15:area?ClearRadius(kind):5;

            float half=LivingWorld&&!area&&!palace?BuildingRadius(kind):1.6f;
            int total=0;
            for(int row=Math.Max(0,(int)(y-reach))>>3;row<=(int)(y+reach)>>3;row++)
            for(int col=Math.Max(0,(int)(x-reach))>>3;col<=(int)(x+reach)>>3;col++)
            {
                if(!buckets.TryGetValue(row*512+col,out var objects)) continue;
                foreach(int offset in objects)
                {
                    int key=BitConverter.ToInt32(land,offset);
                    if(removed.Contains(key) || omitted.Contains(key)) continue;
                    float dx=key%KeyWidth*.25f-x,dy=key/KeyWidth*.25f-y;
                    float size=BitConverter.ToSingle(land,offset+4),r=Math.Abs(size);
                    float distance=dx*dx+dy*dy;
                    if(area ? distance>reach*reach : palace ?
                        Math.Abs(dx)>10+r || dy< -9-r || dy>11+r :
                        Math.Abs(dx)>half+r || Math.Abs(dy)>half+r) continue;
                    keys?.Add(key);
                    if(size==0) {plan.Grass++;total++;}
                    else if(size>0) {plan.Trees++;plan.Wood+=r>=1?10:4;total+=r>=1?8:4;}
                    else {plan.Rocks++;total+=r>=1?15:3;}
                }
            }
            plan.Seconds=plan.Count==0?0:plan.Grass==plan.Count?1:Math.Max(3,(total+Math.Min(3,plan.Count)-1)/Math.Min(3,plan.Count));
            return plan;
        }

        bool LandReserved(List<int> keys)
        {
            if(keys.Count==0)return false;
            if(LivingWorld)foreach(var f in Powers)if(f.Active&&f.Town!=null)
                foreach(var site in f.Town)if(site.ClearDue>0&&site.Objects!=null)
                    foreach(int key in keys)if(site.Objects.Contains(key))return true;
            foreach(var b in Buildings)
                if(b.ClearDue>0 && b.Objects!=null)
                    foreach(int key in keys) if(b.Objects.Contains(key)) return true;
            return false;
        }

        public bool ObstacleAt(float x,float y)
        {
            if(!CanOpenLand) return false;
            for(int row=Math.Max(0,(int)y-2)>>3;row<=((int)y+2)>>3;row++)
            for(int col=Math.Max(0,(int)x-2)>>3;col<=((int)x+2)>>3;col++)
            {
                if(!buckets.TryGetValue(row*512+col,out var objects)) continue;
                foreach(int i in objects)
                {
                    int key=BitConverter.ToInt32(land,i);
                    float dx=key%KeyWidth*.25f-x,dy=key/KeyWidth*.25f-y;
                    float size=BitConverter.ToSingle(land,i+4);
                    if(size==0) continue;
                    float r=size>0?.42f:Math.Min(1.7f,.3f-size*.55f);
                    if(dx*dx+dy*dy<r*r && !removed.Contains(key) && !omitted.Contains(key)) return true;
                }
            }
            return false;
        }

        public static float PropX(int key)=>key%KeyWidth*.25f;
        public static float PropY(int key)=>key/KeyWidth*.25f;

        public int PickObstacle(float x,float y)
        {
            int best=-1;
            float limit=float.MaxValue;
            if(!CanOpenLand || !Finite(x) || !Finite(y) || x<0 || x>=Width || y<0 || y>=WorldHeight) return -1;
            for(int row=Math.Max(0,(int)y-2)>>3;row<=((int)y+2)>>3;row++)
            for(int col=Math.Max(0,(int)x-2)>>3;col<=((int)x+2)>>3;col++)
            {
                if(!buckets.TryGetValue(row*512+col,out var objects)) continue;
                foreach(int offset in objects)
                {
                    int key=BitConverter.ToInt32(land,offset);
                    float dx=PropX(key)-x,dy=PropY(key)-y;
                    float r=Math.Clamp(Math.Abs(BitConverter.ToSingle(land,offset+4)),.55f,1.7f);
                    float d=(dx*dx+dy*dy)/(r*r);
                    if(d<=1 && d<limit && !removed.Contains(key) && !omitted.Contains(key)) {limit=d;best=key;}
                }
            }
            return best;
        }

        public string SendFarmerToClear(int id,int key,float[] route)
        {
            var p=Pawn(id);
            if(Buildings.Count>=2048) return "建设队列已满";
            if(!CanOpenLand || !DirectControl || Paused || InBattle || WatchWorld ||
                p==null || p.Kind!=WorldPawnKind.Farmer) return "请先选中农民";
            if(key<0 || key>=KeyWidth*CampaignHeight*4 || PickObstacle(PropX(key),PropY(key))!=key) return "目标已消失";
            int x=(int)Math.Round(PropX(key)),y=(int)Math.Round(PropY(key));
            if(OtherSeatAt(x,y,true) || InCapitalFootprint(PropX(key),PropY(key))) return "请避开城池";
            var keys=new List<int>{key};
            if(LandReserved(keys)) return "已有清障任务";
            if(route==null || route.Length<4) return "无法到达障碍旁边";
            float tx=route[route.Length-2],ty=route[route.Length-1];
            float dx=tx-PropX(key),dy=ty-PropY(key);
            if(dx*dx+dy*dy>6.25f || ObstacleAt(tx,ty) || InCapitalFootprint(tx,ty)) return "请选择障碍旁的空地";
            PawnPosition(p,Time,out float sx,out float sy);
            string error=ValidateWorldRoute(route,sx,sy,tx,ty,out float length);
            if(error!="") return error;
            float size=ObjectSize(key);
            int seconds=size==0?2:size>0?(size>=1?8:4):(size<=-1?15:3);
            CancelWorldConstruction(id);
            AssignWorker(p.Worker,-1);
            Forward?.Invoke(new AtlasOrder{Op="clear",Id=id,A=key,Route=route});
            SendPawn(p,tx,ty,WorldPawnOrder.Build);
            ApplyWorldRoute(p,route,length);
            Buildings.Add(new WorldBuilding{Id=NextBuildingId++,Kind="single",Worker=id,X=x,Y=y,
                Objects=keys,Salvage=FarmerWood(size),Due=p.Arrives+seconds,ClearDue=p.Arrives+seconds});
            return "";
        }

        static int FarmerWood(float size)=>size<=0?0:size>=1?25:10;
        public float ObjectSize(int key)
        {
            if(buckets.TryGetValue(Bucket((int)PropX(key),(int)PropY(key)),out var list))
                foreach(int i in list) if(BitConverter.ToInt32(land,i)==key) return BitConverter.ToSingle(land,i+4);
            return float.NaN;
        }

        void FinishLand(List<int> keys,int wood,int side)
        {
            if(keys==null || removed==null) return;
            foreach(int key in keys) if(removed.Add(key)) ClearedProps.Add(key);
            if(Empire)Powers[side].Coins+=wood;else Powers[side].Wood+=wood;
        }
    }
}
