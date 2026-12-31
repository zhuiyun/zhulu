using System;
using System.Collections.Generic;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // New saves store the actual array stride. Earlier Unity saves lack this
        // field, but contain full-width training totals and/or a muster table.
        public int RosterWidth;

        // Original order of the 29-slot catalogue. Retired units keep their
        // headcount and paid terms, and join the nearest surviving role.
        static readonly string[] HistoricRoles={
            "guard","pike","bow","cavalry","ram","breaker","medic","farmer",
            "scout","guide","courier","drum","banner","porter","builder","road",
            "watch","wagon","crossbow","lightHorse","gunboat","palace","music",
            "mason","ranger","tide","merchant","wind","relay"
        };
        static readonly int[] HistoricUnit={0,1,2,3,4,4,5,6,7,7,3,5,0,8,8,8,7,8,2,3,4,9,5,8,7,2,8,3,3};
        static readonly int[] HistoricFood={30,25,25,50,20,30,40,30,25,25,35,35,40,40,30,28,32,48,42,38,60,45,42,42,36,40,48,62,44};
        static readonly int[] HistoricCash={10,15,20,40,100,150,30,0,8,12,20,24,25,16,20,22,35,32,28,28,70,24,30,34,22,32,28,48,27};
        static readonly int[] HistoricTime={8,8,10,15,25,35,12,8,7,9,11,13,14,12,12,12,15,16,14,12,24,15,15,16,12,14,16,19,14};

        static int HistoricIndex(int index,int width)
        {
            if((uint)index>=width)throw new InvalidOperationException("旧存档兵种编号无效");
            return width==11 && index>=9 ? (index==9?14:21) : index;
        }
        static bool ValidPaidTerms(Production o)
        {
            int former=o.HistoricRolePlusOne-1;
            bool old=o.HistoricRolePlusOne!=0;
            if(old && ((uint)former>=HistoricUnit.Length || HistoricUnit[former]!=o.Unit))return false;
            if(o.UnitSeconds==0)return !old;
            int grain=old?HistoricFood[former]:Grain[o.Unit];
            int coins=old?HistoricCash[former]:Cash[o.Unit];
            int time=old?HistoricTime[former]:Seconds[o.Unit];
            return o.UnitSeconds>=time && o.UnitSeconds<=4*time &&
                o.PaidFood>=grain && o.PaidFood<=4*grain &&
                o.PaidCoins>=coins && o.PaidCoins<=4*coins;
        }

        // Run once on an untrusted, detached archive before ValidWorld. Never
        // infer an old catalogue from a live order or rewrite a network snapshot.
        public void RestoreCampaignRoster()
        {
            if(!Empire || RosterWidth==Units.Length)return;
            if(RosterWidth!=0)throw new InvalidOperationException("存档兵种版本不受支持");
            int width=0;
            foreach(var p in Powers)
                if(p?.Drilled!=null && p.Drilled.Length!=0)
                {
                    int n=p.Drilled.Length;
                    if(width!=0 && width!=n)throw new InvalidOperationException("存档混用了不同兵种表");
                    width=n;
                }
            if(width==0)
                width=Muster?.Length switch { 290 or 87=>29,110 or 33=>11,21=>8,_=>Units.Length };
            if(width==Units.Length){RosterWidth=Units.Length;return;}
            if(width!=29 && width!=11 && width!=8 && width!=7)
                throw new InvalidOperationException("无法识别旧兵种表");
            int Convert(int i)=>HistoricUnit[HistoricIndex(i,width)];
            int[] Remap(int[] old,int rows)
            {
                var result=new int[rows*Units.Length];
                if(old==null||old.Length==0)return result;
                int stride=rows>1&&old.Length==21?7:width;
                if(old.Length%stride!=0 || old.Length/stride>rows)
                    throw new InvalidOperationException("旧存档编组长度无效");
                for(int i=0;i<old.Length;i++)
                {
                    if(old[i]<0)throw new InvalidOperationException("旧存档兵员数量无效");
                    int next=(i/stride)*Units.Length+Convert(i%stride);
                    result[next]=checked(result[next]+old[i]);
                }
                return result;
            }
            void BuildingsFor(List<WorldBuilding> buildings)
            {
                if(buildings==null)return;
                foreach(var b in buildings)
                {
                    if(b==null || b.RepeatUnitPlusOne==0)continue;
                    int next=Convert(b.RepeatUnitPlusOne-1);
                    b.RepeatUnitPlusOne=Soldier(next)&&Sites[Facility[next]]==b.Kind?next+1:0;
                }
            }
            foreach(var p in Powers)
            {
                p.Drilled=Remap(p.Drilled,1);
                BuildingsFor(p.Town);
            }
            BuildingsFor(Buildings);
            Muster=Remap(Muster,MaxCommandGroups);
            if(LinkedWorld)PeerMuster=Remap(PeerMuster,MaxCommandGroups);
            else PeerMuster=new int[Units.Length*MaxCommandGroups];
            foreach(var c in Cells)if(c.Roster!=null)
                for(int i=0;i<c.Roster.Count;i++)c.Roster[i]=Convert(c.Roster[i]);
            foreach(var j in Jobs)
            {
                if(j.Units!=null)for(int i=0;i<j.Units.Length;i++)j.Units[i]=Convert(j.Units[i]);
                if(j.Kind=="deploy" || j.Kind=="levy")j.Unit=Convert(j.Unit);
            }
            void PawnsFor(List<WorldPawn> actors)
            {
                if(actors==null)return;
                foreach(var pawn in actors)
                {
                    if(pawn==null||pawn.Kind!=WorldPawnKind.Army || string.IsNullOrEmpty(pawn.Troop))continue;
                    int i=Array.IndexOf(HistoricRoles,pawn.Troop);
                    if(i>=0)pawn.Troop=Units[HistoricUnit[i]];
                }
            }
            PawnsFor(Pawns);
            PawnsFor(PeerPawns);
            foreach(var o in Orders)
            {
                int old=HistoricIndex(o.Unit,width);
                o.Unit=HistoricUnit[old];
                o.HistoricRolePlusOne=old+1;
                if(o.UnitSeconds!=0)continue;
                o.PaidFood=HistoricFood[old];o.PaidCoins=HistoricCash[old];o.UnitSeconds=HistoricTime[old];
            }
            RosterWidth=Units.Length;
        }
    }
}
