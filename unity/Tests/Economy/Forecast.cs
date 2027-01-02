using Zhulu.Simulation;
using static Zhulu.Simulation.RealmState;
partial class Program
{
    // First four minutes, sampled at minute boundaries. No AI actions, battles or discretionary purchases.
    static void Forecast()
    {
        var r=Position();
        Console.WriteLine("heads,share,field,guard,initialGrain,initialCash,tick,grain,cash,foodCarry,payCarry,progress,warningFood,warningCoin");
        foreach(int n in new[]{60,79,80,81,95,96,97,121,160})
        foreach(int share in new[]{DefaultFoodShare})
        foreach(int away in new[]{0,20,40})
        foreach(int guard in new[]{1,2})
        foreach(var stocks in new[]{(0,0),(68,34),(54,27),(3300,1950),((n*7+share)%420,(n*13+away)%185)})
        {
            r.Time=0;
            Scenario(r,"rush",n,share,away);
            r.Local.Food=stocks.Item1;r.Local.Coins=stocks.Item2;
            r.Local.RationCarry=r.Local.BackPay=r.Local.LastWages=r.Local.LastRations=0;
            r.Local.FoodSeconds=r.Local.CoinSeconds=r.Local.RationSeconds=r.Local.WageSeconds=0;
            foreach(int id in Frontier)
            {
                r.Cells[id].Garrison=guard;
                r.Cells[509].Garrison+=2-guard;
            }
            var warning=FirstMissedIssue(r.Local,r.Treasury(r.Player));
            int food=-1,coin=-1;
            for(int k=1;k<=4;k++){
                for(int t=1;t<=60;t++){
                    r.LabStep();
                    if(k>2)continue;
                    if(food<0 && r.Local.RationCarry>=100)food=(k-1)*60+t;
                    if(coin<0 && r.Local.BackPay>=100)coin=(k-1)*60+t;
                }
                if(k==2)Check(warning==(food,coin),"warning mismatch");
                int progress=r.Cells[462].Recovery;
                Check(Frontier.All(id=>r.Cells[id].Recovery==progress),"frontier drift");
                Console.WriteLine(string.Join(",",n,share,away,guard,stocks.Item1,stocks.Item2,k,r.Local.Food,r.Local.Coins,r.Local.RationCarry,r.Local.BackPay,progress,warning.Food,warning.Coin));
            }
        }
    }
}
