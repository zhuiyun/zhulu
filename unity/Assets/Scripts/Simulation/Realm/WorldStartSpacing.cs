using System;
using System.Collections.Generic;
using System.IO;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // The road graph is unchanged when coordinates double. Physical buffers
        // scale with the map, while the minimum hop counts stay the same.
        public const int OpeningFactionDistance = 180, OpeningCampDistance = 100;
        public int FactionClearance => OpeningFactionDistance*MapScale;
        public int CampClearance => OpeningCampDistance*MapScale;
        // Even the corner of a new 29 x 29 mask must remain in the buffer.
        private int PlacementMargin => Width==CampaignWidth ? (int)Math.Ceiling(FoundRadius*Math.Sqrt(2)) : FoundRadius;
        private int _spawnHome = -1;
        private int[] _spawnHops;

        private int[] RoadHops(int start)
        {
            var distance=new int[Cells.Count];
            Array.Fill(distance,-1);
            var queue=new Queue<int>();
            distance[start]=0;
            queue.Enqueue(start);
            while(queue.Count>0)
            {
                int at=queue.Dequeue();
                foreach(int id in Cells[at].Links)
                    if(distance[id]<0) { distance[id]=distance[at]+1; queue.Enqueue(id); }
            }
            return distance;
        }

        private bool InsidePlayerOpening(Province c,int radius,int steps)
        {
            if(!Sandbox) return false;
            var f=Local;
            if(_spawnHops==null || _spawnHome!=f.Capital || _spawnHops.Length!=Cells.Count)
            { _spawnHome=f.Capital; _spawnHops=RoadHops(f.Capital); }
            var origin=Cells[f.Capital];
            int x=c.X-(f.Founded ? f.HomeX : origin.X), y=c.Y-(f.Founded ? f.HomeY : origin.Y);
            // Reserve every legal player placement until its city is confirmed.
            int safe=radius+(f.Founded ? 0 : PlacementMargin);
            return x*x+y*y<safe*safe || _spawnHops[c.Id]<steps;
        }

        private void SpreadWorldStarts(int[] seats,int player)
        {
            var used=new bool[Cells.Count];
            foreach(int id in seats)
            {
                if(used[id]) throw new InvalidDataException("重复的出生点");
                used[id]=true;
            }
            Array.Clear(used,0,used.Length);
            var origin=Cells[seats[player]];
            var hops=RoadHops(origin.Id);
            int gap=FactionClearance+2*PlacementMargin;
            // Keep the authored separation of non-local capitals when replacing
            // seats inside the player's buffer, including replacements of replacements.
            int apart=Width==CampaignWidth ? 120 : 2*FoundRadius;
            bool Suitable(Province c) => c.Site==WorldSite.Clearing && hops[c.Id]>=4 &&
                LandDistance(c,origin)>=gap*gap;
            used[origin.Id]=true;
            for(int side=0;side<seats.Length;side++)
            {
                if(side==player) continue;
                var seat=Cells[seats[side]];
                bool keep=Suitable(seat);
                if(keep && Width==CampaignWidth)
                    for(int i=0;i<side;i++)
                        if(seats[i]>=0 && LandDistance(seat,Cells[seats[i]])<apart*apart) { keep=false; break; }
                if(keep) used[seat.Id]=true;
                else seats[side]=-1;
            }
            for(int side=0;side<seats.Length;side++)
            {
                if(seats[side]>=0) continue;
                int choice=-1, best=-1, tie=-1;
                foreach(var c in Cells)
                {
                    if(used[c.Id] || !Suitable(c)) continue;
                    int nearest=int.MaxValue;
                    foreach(int id in seats) if(id>=0 && used[id]) nearest=Math.Min(nearest,LandDistance(c,Cells[id]));
                    if(nearest<apart*apart) continue;
                    int rank=Roll(c.Id,1300+side,1024);
                    if(nearest>best || nearest==best && rank>tie) { choice=c.Id; best=nearest; tie=rank; }
                }
                if(choice<0) throw new InvalidDataException("这组地图缺少满足开局间距的城址");
                seats[side]=choice;
                used[choice]=true;
            }
        }

        private void SpreadOpeningCamps()
        {
            var reserved=ReservedLand();
            foreach(var camp in Cells)
            {
                if(!IsCamp(camp.Site) || !InsidePlayerOpening(camp,CampClearance,3)) continue;
                Province target=null;
                int nearest=int.MaxValue;
                foreach(var c in Cells)
                {
                    // Swap with an inland neutral site, preserving the complete
                    // site inventory, road graph, resource coordinates and terrain.
                    if(c.Owner>=0 || reserved[c.Id] || c.Site==WorldSite.Clearing || IsCamp(c.Site) ||
                        c.Site==WorldSite.City || c.Site==WorldSite.Pass || c.Site==WorldSite.Ferry ||
                        c.Site==WorldSite.Mine || !AwayFromHomes(c)) continue;
                    int distance=LandDistance(c,camp);
                    if(distance<nearest) { target=c; nearest=distance; }
                }
                if(target==null) throw new InvalidDataException("这组地图缺少远离出生地的匪寨位置");
                (camp.Site,target.Site)=(target.Site,camp.Site);
                (camp.Name,target.Name)=(target.Name,camp.Name);
                (camp.Garrison,target.Garrison)=(target.Garrison,camp.Garrison);
                foreach(var c in new[]{camp,target})
                {
                    c.Good=WorldGood(c.Site);
                    c.Terrain=WorldTerrain(c);
                    c.LastSite=c.Site;
                    c.LastGarrison=c.Garrison;
                }
            }
        }
    }
}
