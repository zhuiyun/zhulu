using Zhulu.Simulation;
using System.Text.Json;
using static Zhulu.Simulation.RealmState;
namespace Zhulu.Simulation{
    public sealed partial class RealmState{
        internal void SyncTest(){SyncWorldArmies();Observe();}
        internal int[] ConnectedForTest()=>TreasuryRoutes();
    }
}
partial class Program
{
    static void Staff(RealmState r,int id,int troops,int unit){
        var c=r.Cells[id];c.Garrison=troops;c.RosterOwner=c.Owner;
        c.Roster=Enumerable.Repeat(unit,troops).ToList();
    }
    static bool archers;
    static RealmState TacticalPost(){
        var r=New(2718,false);
        r.StartLink();
        foreach(int i in Core.Concat(Frontier))Put(r,i,0,8,i==3?1:0,2);
        Put(r,453,1,8,0,7);
        Staff(r,453,7,3);r.Cells[453].Roster[0]=0;
        Staff(r,3,2,archers?2:1);Staff(r,180,2,archers?1:2);Staff(r,272,9,1);Staff(r,509,8,1);r.Cells[509].Roster[0]=0;
        r.Local.Tier=r.Powers[1].Tier=3;
        r.SyncTest();r.SwapSeat();r.SyncTest();r.SwapSeat();
        Check(r.ValidWorld(),"bad tactical opening");
        return r;
    }
    static List<WorldPawn> OrderRoute(RealmState r,int side,int from,int to,int count,int formation,int unit){
        if(side==1)r.SwapSeat();
        try{
            var pawns=r.Pawns.Where(p=>p.Kind==WorldPawnKind.Army && p.Site==from && p.Soldiers==0 && p.Order==WorldPawnOrder.Idle).Take(count).ToList();
            Check(pawns.Count==count,"not enough");
            r.FieldPoint(to,out float x,out float y);
            foreach(var p in pawns){
                p.Troop=Units[unit];p.Formation=formation;
                string error=r.MovePawn(p.Id,x,y,to);
                Check(error=="","order "+from+" -> "+to+" at "+x+","+y+" failed "+error);
                Check(p.Troop==Units[unit],"roster mismatch");
            }
            return pawns;
        }finally{if(side==1)r.SwapSeat();}
    }
    static int[] RosterNow(RealmState r,int a){
        var result=new int[Units.Length];
        void Add(IList<int> kinds,int n){for(int i=0;i<n;i++)result[kinds!=null&&kinds.Count>i?kinds[i]:0]++;}
        foreach(var c in r.Cells)if(c.Owner==a)Add(c.RosterOwner==a?c.Roster:null,c.Garrison);
        foreach(var j in r.Jobs)if(j.Side==a && (j.Kind=="move"||j.Kind=="aid"||j.Kind=="deploy")){
            if(j.Kind=="deploy")result[j.Unit]+=j.Number;
            else Add(j.Units,j.Number);
        }
        foreach(var p in a==0?r.Pawns:r.PeerPawns)if(p.Soldiers>0)result[Array.IndexOf(Units,p.Troop)]+=p.Soldiers;
        Check(result.Sum()==Live(r,a),"incomplete roster");
        return result;
    }
    static int[] Replacement(int[] before,int[] now){
        int[] losses=before.Zip(now,(b,n)=>b-n).ToArray();
        Check(losses.All(n=>n>=0),"unit type changed");
        int Sum(int[] coeff)=>losses.Select((v,i)=>v*coeff[i]).Sum();
        return new[]{Sum(Grain),Sum(Cash),Sum(Seconds)};
    }
    static int[] Trace(List<WorldPawn> group,RealmState r){
        if(group==null)return null;
        var p=group[0];
        if(p.Arrives<=r.Time)return null;
        r.PawnPosition(p,r.Time,out float x,out float y);
        return new[]{(int)Math.Round(x*10),(int)Math.Round(y*10)};
    }
    static readonly Dictionary<string,int> UniqueFrames=new();
    static readonly List<int[]> Frames=new();
    static readonly Dictionary<string,int[][]> Tracks=new();
    static readonly Dictionary<string,string> TrackIndex=new();
    const int Horizon=90;
    static object RunTactic(int target,int react,int delay){
        var r=TacticalPost();
        var initial=RosterNow(r,0);var other=RosterNow(r,1);
        Check(initial.Sum()==31&&other.Sum()==13,"fixed groups");
        int[] baseD=Replacement(initial,new int[initial.Length]),baseA=Replacement(other,new int[other.Length]);
        var x=OrderRoute(r,1,453,target,6,5,3);
        List<WorldPawn> y=null;
        var pathA=new List<int[]>();var pathD=new List<int[]>();
        int[] steps=new int[Horizon+1];
        int lostAt=-1,second=-1,retake=-1,disrupted=0,missedF=0,missedC=0;
        int amin=(int)x.Min(p=>p.Arrives),amax=(int)x.Max(p=>p.Arrives);
        int dmin=-1,dmax=-1;
        var atStart=r.Treasury(0);
        Check(atStart.LandFood==55 && atStart.LandCoin==52,"territory baseline");
        for(int t=0;t<=Horizon;t++){
            if(t==delay && react>0){
                y=OrderRoute(r,0,509,react==2?480:3,7,1,1);
                dmin=(int)y.Min(p=>p.Arrives);dmax=(int)y.Max(p=>p.Arrives);
            }
            if(r.Cells[3].Owner==1 && lostAt<0)lostAt=t;
            if(r.Cells[3].Owner==0 && lostAt>=0 && retake<0)retake=t;
            // A friendly move does not turn into a hostile attack on its own.
            // This branch issues an explicit new order two seconds after a loss.
            if(react==3 && lostAt>=0 && t==lostAt+2 && r.Cells[3].Owner==1){
                r.FieldPoint(3,out float tx,out float ty);
                int assigned=0;
                foreach(var p in y.Where(p=>p.Soldiers>0 && r.Pawns.Contains(p))){
                    string e=r.MovePawn(p.Id,tx,ty,3);
                    if(e!="")e=r.MovePawn(p.Id,tx+1,ty+1,3);
                    Check(e=="","reissue failed "+e);
                    assigned++;
                }
                if(assigned>0)second=t;
            }
            var z=r.Treasury(0);var d=r.ConnectedForTest();
            int blocked=Frontier.Count(id=>r.Cells[id].Owner==0&&d[id]<0);
            int combat=0;
            foreach(var j in r.Jobs)if(j.Kind=="move"&&j.ContactTime>0)
                combat|=j.To==3?1:j.To==272?2:j.To==480?4:0;
            var a=r.Cells[3];var b=r.Cells[272];var c=r.Cells[480];
            var cost=Replacement(initial,RosterNow(r,0));
            var enemyCost=Replacement(other,RosterNow(r,1));
            var frame=new[]{a.Owner,a.Garrison,b.Owner,b.Garrison,c.Owner,c.Garrison,blocked,combat,
                z.LandFood,z.LandCoin,z.BalanceFood,z.BalanceCoin,cost[0],cost[1],cost[2],
                enemyCost[0],enemyCost[1],enemyCost[2],z.Overhead,z.Transport,a.Recovery};
            string key=string.Join(',',frame);
            if(!UniqueFrames.ContainsKey(key)){UniqueFrames[key]=Frames.Count;Frames.Add(frame);}
            steps[t]=UniqueFrames[key];
            var pa=Trace(x,r);pathA.Add(pa);
            var pd=Trace(y,r);pathD.Add(pd);
            Check(r.ValidWorld(),"bad state at "+t);
            if(t<Horizon){
                if(blocked==6)disrupted++;
                missedF+=atStart.LandFood-z.LandFood;
                missedC+=atStart.LandCoin-z.LandCoin;
                r.Advance(1);
            }
        }
        string StoreTrace(List<int[]> line){
            string id=string.Join(",",line.Select(p=>p==null?"-":p[0]+"."+p[1]));
            if(!TrackIndex.TryGetValue(id,out string code)){
                code="p"+Tracks.Count;TrackIndex.Add(id,code);Tracks.Add(code,line.ToArray());
            }
            return code;
        }
        string kA=StoreTrace(pathA),kD=StoreTrace(pathD);
        var log=r.Clashes.Where(c=>c.Site==3||c.Site==272||c.Site==480).Select(c=>new[]{(int)c.Tick,c.Site,c.Owner,c.Remaining}).ToArray();
        return new{target,react,delay,kA,kD,guard=archers?2:1,amin,amax,dmin,dmax,second,lostAt,retake,disrupted,missedF,missedC,log,steps};
    }
    static void Tactics(){
        var outcomes=new Dictionary<string,object>();
        foreach(int target in new[]{3,272})
        foreach(bool useBow in new[]{false,true})
        foreach(int action in new[]{0,1,2,3}){
            archers=useBow;
            for(int delay=0;delay<=(action==0?0:30);delay++){
                if(target==272 && action==3)continue;
                string k=string.Join("-",target,useBow?2:1,action,delay);
                outcomes.Add(k,RunTactic(target,action,delay));
            }
        }
        var r=TacticalPost();
        var points=new[]{509,180,3,347,40,272,462,249,65,480,453}.Select(id=>r.Cells[id])
            .Select(c=>new{ id=c.Id,name=c.Name,x=c.X,y=c.Y}).ToArray();
        Console.Error.WriteLine($"PASS {outcomes.Count} paired skirmish cases, {outcomes.Count*(Horizon+1)} states, {Frames.Count} unique");
        var data=new{points,horizon=Horizon,tracks=Tracks,frames=Frames,cases=outcomes};
        Console.WriteLine(JsonSerializer.Serialize(data,new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}));
    }
}
