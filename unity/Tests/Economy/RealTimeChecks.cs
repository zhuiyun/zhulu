using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        internal (int,int) SimulatedVolley(int type,int target,int formation,MapKind map)
        {
            var us=MeasureLine(Enumerable.Repeat(type,9).ToArray(),9,9,formation,map,true);
            var them=MeasureLine(Enumerable.Repeat(target,8).ToArray(),8,8,1,map,false);
            int wounds=319;
            int loss=Volley(us,them,Player,2,ref wounds);
            return (loss,wounds);
        }
    }
}
partial class Program
{
    static void RealTimeChecks(Action<string,Action> Test)
    {
        Test("a 17 second siege suspends exactly 17 seconds of settlement",()=>{
            var r=Position();
            for(int i=0;i<29;i++)r.LabStep();
            var s=r.Cells[462];
            Check(s.RecoverySeconds==58&&s.Recovery==0,"prorated");
            r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,ContactTime=29,Number=2});
            for(int i=0;i<17;i++)r.LabStep();
            Check(s.RecoverySeconds==58&&s.Recovery==0,"siege");
            r.Jobs.RemoveAt(1);r.LabStep();
            Check(s.Recovery==1 && s.RecoverySeconds==0,"resume");
            for(int i=0;i<209;i++)r.LabStep();
            Check(!s.Registered&&s.Recovery==7&&s.RecoverySeconds==58,"too early");
            r.LabStep();
            Check(s.Registered&&r.Time==257&&s.Recovery==8&&s.RecoverySeconds==0,"settled");
        });
        Test("mid-minute changes earn only the worked seconds, all remainders preserved",()=>{
            var r=Position();
            int food=r.Local.Food,coins=r.Local.Coins,earnedF=0,earnedC=0,spentF=0,spentC=0;
            for(int t=0;t<113;t++){
                r.Buildings[0].Ready=t%2==0;
                if(t==14)r.Jobs.Add(new RealmJob{Kind="move",Side=1,To=3,ContactTime=14,Number=2});
                if(t==25)r.Jobs.RemoveAt(1);
                var book=r.Treasury(0);
                earnedF+=book.InFood;earnedC+=book.InCoin;spentF+=book.OutFoodCents;spentC+=book.OutCoinCents;
                r.LabStep();
                var f=r.Local;
                Check(f.Food==food+earnedF/60-spentF/6000&&f.Coins==coins+earnedC/60-spentC/6000,"cash flow");
                Check(f.FoodSeconds==earnedF%60&&f.CoinSeconds==earnedC%60&&
                    f.RationSeconds==spentF%60&&f.WageSeconds==spentC%60&&
                    f.RationCarry==spentF/60%100 && f.BackPay==spentC/60%100,"fraction");
            }
        });
        Test("empty stores slow new training, identical field damage and wounds under the same orders",()=>{
            var r=New(2718,false);var f=r.Local;
            var regular=r.TrainingCost(1);
            var trials=(from attacker in new[]{0,1,2,3,5} from target in new[]{0,1,2,3}
                        from form in Enumerable.Range(0,9) from terrain in new[]{r.Cells[3].Terrain,MapKind.Forest,MapKind.Ridge}
                        select (attacker,target,form,terrain)).ToArray();
            var damage=trials.Select(p=>r.SimulatedVolley(p.attacker,p.target,p.form,p.terrain)).ToArray();
            f.Food=f.Coins=0;f.LastRations=f.LastWages=6000;f.RationCarry=f.BackPay=12000;
            var emergency=r.TrainingCost(1);
            Check(emergency.Duration>regular.Duration&&emergency.Food>regular.Food,"no shortage");
            Check(damage.SequenceEqual(trials.Select(p=>r.SimulatedVolley(p.attacker,p.target,p.form,p.terrain))),"treasury changed damage");
            Check(r.SimulatedVolley(1,3,1,MapKind.Forest)!=r.SimulatedVolley(2,3,1,MapKind.Forest),"roster ignored");
            Check(r.SimulatedVolley(1,3,1,MapKind.Forest)!=r.SimulatedVolley(1,3,0,MapKind.Forest),"formation ignored");
        });
        Test("invalid sub-second carry and settlement residue are rejected",()=>{
            var r=New(2718,false);
            Check(r.ValidWorld(),"opening");
            r.Local.FoodSeconds=60;Check(!r.ValidWorld(),"food overflow");
            r.Local.FoodSeconds=0;r.Local.WageSeconds=-1;Check(!r.ValidWorld(),"negative wage remainder");
            r.Local.WageSeconds=0;r.Cells[3].RecoverySeconds=60;Check(!r.ValidWorld(),"work overflow");
        });
    }
}
