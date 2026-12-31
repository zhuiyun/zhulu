using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Leave control and the actual garrison to the local polity. No teleport,
        // refund, new harvest or repeatable capture prize.
        bool CanLeave(int a,Province c)
        {
            if(c.Owner!=a || c.Capital || Powers[a].Capital==c.Id)return false;
            if(Jobs.Exists(j=>j.To==c.Id ||
                (j.Kind=="move"||j.Kind=="aid"||j.Kind=="deploy") && (j.At==c.Id||j.From==c.Id||j.Next==c.Id)))return false;
            return !UnderDirectOrder(Pawns,c.Id)&&!UnderDirectOrder(PeerPawns,c.Id);
        }
        static bool UnderDirectOrder(List<WorldPawn> actors,int id) =>
            actors!=null && actors.Exists(p=>p.Soldiers>0 && (p.TargetSite==id||p.Site==id));
        void Surrender(Province c)
        {
            FitRoster(c);
            c.Owner=-1;c.RosterOwner=-1;c.Looted=true;
            ResetRegistry(c,70);
        }
        public string LeaveDistrict(int id)
        {
            if(!Stewardship||Paused||WatchWorld||AllAI||!Local.Active||(uint)id>=Cells.Count||!CanLeave(Player,Cells[id]))
                return "只能撤去无任务、未交战的己方外郡";
            ReportOrder("withdraw",id,0);
            Surrender(Cells[id]); SyncWorldArmies();
            return "";
        }
        bool EasePressure(int side,RealmPower f,List<Province> land,TreasuryMinute z)
        {
            if(f.BackPay<100 && f.RationCarry<100)return false;
            if(f.BackPay>=100 && z.BalanceCoin<0 && z.Excess>0)
            {
                var d=TreasuryRoutes();
                Province target=null;int highest=0;
                foreach(var c in land)
                {
                    if(!CanLeave(side,c))continue;
                    int hops=d[c.Id];
                    if(hops>=0 && Array.FindAll(c.Links,id=>Cells[id].Owner==side).Length>1)continue;
                    int score=(hops<0?50:0)+Freight(c,hops)*4+(Mature(c)?0:8)-c.Borough*5-c.Garrison;
                    if(score>highest){target=c;highest=score;}
                }
                if(target!=null){Surrender(target);return true;}
            }
            if(f.RationCarry>=100 && z.BalanceFood<0)
            {
                Province donor=null;
                foreach(var c in land)
                    if(c.Garrison>3 && !Jobs.Exists(j=>j.To==c.Id&&j.Kind=="move"&&j.Side!=side) &&
                        (donor==null||c.Garrison>donor.Garrison))donor=c;
                if(donor!=null)
                {
                    int cut=Math.Min(donor.Garrison-3,Math.Min(8,1-z.BalanceFood/100));
                    FitRoster(donor);donor.Garrison-=cut;
                    donor.Roster.RemoveRange(donor.Garrison,cut);
                    return true;
                }
            }
            return false;
        }
    }
}
