using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Zhulu.Simulation
{
    // Append only: the first 13 values are also the on-disk ZLW1 site IDs.
    public enum WorldSite
    {
        City,Village,Farm,Mine,Stable,Lumber,Market,Pass,Ferry,Ruins,Bandits,Mountain,
        Clearing,Stronghold,Pirates,Nomads,Refugees,Uprising,Revolt,Remnants
    }

    public sealed partial class RealmState
    {
        public bool Sandbox;
        public int WorldIndex, LayoutIndex, PowerLimit, FoundRadius;
        // Width is serialized. Older campaign saves keep their original grid,
        // build masks, routes, asset scale and economic clock.
        public const int CampaignWidth=2400, CampaignHeight=1600, CampaignRadius=14;
        public int WorldHeight => Width==CampaignWidth ? CampaignHeight : 800;
        public int SiteRadius => Width==CampaignWidth ? Radii[CampaignWorld] : FoundRadius;
        private int MapScale => Width==CampaignWidth ? 2 : 1;
        public int WorldDistanceScale;
        public float WorldUnit => 1f / Math.Max(1,WorldDistanceScale);
        // Keep the serialized map ID stable for existing 万里山河 saves.
        public const int CampaignWorld = 4;
        public static readonly string[] WorldNames={"剑门群峰","河西走廊","九州逐鹿","云梦水国","万里山河"};
        public static readonly int[] Starts={8,16,24,48,72};
        public static readonly int[] Limits={12,24,36,72,84};

        // Old campaigns retain the IDs of all 108 possible founders, including
        // those already defeated. Apply today's budget to new foundations only.
        const int LegacyCampaignLimit=108;
        public int FoundingLimit => WorldIndex==CampaignWorld ? Math.Min(PowerLimit,Limits[CampaignWorld]) : PowerLimit;
        private static readonly int[] Places={24,48,72,144,215};
        private static readonly int[] Radii={14,11,8,6,5};

        public static RealmState CreateWorld(uint seed,int world,int player,Era era,int difficulty,byte[] bytes)
        {
            if ((uint)world>=WorldNames.Length || (uint)player>=4 || bytes==null)
                throw new ArgumentException("地图或主公无效");
            var r=new RealmState { Sandbox=true, RosterWidth=Units.Length, WorldIndex=world, LayoutIndex=(int)(seed%12),
                Width=world==CampaignWorld ? CampaignWidth : 1200, WorldDistanceScale=world<2?2:world+1, PowerLimit=Limits[world], Player=player, Era=era, Seed=seed, Difficulty=difficulty };
            using var input=new BinaryReader(new MemoryStream(bytes,false),Encoding.UTF8);
            if (input.ReadUInt32()!=0x31574c5a || input.ReadByte()!=world) throw new InvalidDataException("地图版本不匹配");
            r.FoundRadius=input.ReadByte();
            int n=input.ReadUInt16(), towns=input.ReadUInt16(), places=input.ReadUInt16();
            if (n!=Starts[world] || towns!=7*n || places!=Places[world] || r.FoundRadius!=(world==CampaignWorld ? CampaignRadius : Radii[world]))
                throw new InvalidDataException("开局数量不匹配");
            for (int i=0;i<towns+places;i++)
            {
                var c=new Province { Id=i, X=input.ReadUInt16(), Y=input.ReadUInt16(), Elevation=input.ReadSingle(),
                    Site=(WorldSite)input.ReadByte(), Loyalty=100 };
                c.LastSite=c.Site;
                c.Name=Encoding.UTF8.GetString(input.ReadBytes(input.ReadByte()));
                c.Links=new int[input.ReadByte()];
                for(int j=0;j<c.Links.Length;j++) c.Links[j]=input.ReadUInt16();
                if (i>=towns)
                {
                    c.ResourceXY=new int[6];
                    for(int j=0;j<6;j++) c.ResourceXY[j]=input.ReadUInt16();
                    c.BuildRows=new int[2*r.FoundRadius+1];
                    for(int j=0;j<c.BuildRows.Length;j++) c.BuildRows[j]=input.ReadInt32();
                }
                c.Terrain=r.WorldTerrain(c);
                c.Good=WorldGood(c.Site);
                c.Garrison=c.Site switch
                {
                    WorldSite.Clearing=>0, WorldSite.City=>6+r.Roll(i,390,4),
                    WorldSite.Pass or WorldSite.Mountain=>4+r.Roll(i,391,2),
                    WorldSite.Bandits=>2+r.Roll(i,392,2), _=>1+r.Roll(i,393,3)
                };
                r.Cells.Add(c);
            }

            // Each row has one player slot and n-1 distinct AI slots. Identity
            // shuffling never changes a clearing's exits or its gathering sites.
            var seats=new int[n];
            for(int row=0;row<12;row++)
                for(int i=0;i<n;i++)
                {
                    int id=input.ReadUInt16();
                    if(id<towns || id>=r.Cells.Count) throw new InvalidDataException("出生点超出地图");
                    if(row==r.LayoutIndex) seats[i]=id;
                }
            for(int i=n-1;i>1;i--)
            {
                int j=1+r.Roll(i,800,i);
                (seats[i],seats[j])=(seats[j],seats[i]);
            }
            (seats[0],seats[player])=(seats[player],seats[0]);
            r.SpreadWorldStarts(seats,player);
            for(int a=0;a<n;a++)
            {
                var c=r.Cells[seats[a]];
                if(c.Owner!=-1) throw new InvalidDataException("重复的出生点");
                c.Owner=a;
                string name=a<Nations.Length ? Nations[a] : r.AvailablePowerName(r.Cells[c.Links[0]].Name);
                r.Powers.Add(new RealmPower { Name=name,Capital=c.Id,Metal=400,Food=1200,Wood=900,Coins=200,Horses=10,Workers=4,Scouts=1,
                    Personality=r.Roll(a,103,8),HomeX=c.X,HomeY=c.Y });
            }
            r.SpreadOpeningCamps();
            r.Topic=r.Roll(0,50,towns);
            if (!r.ValidWorld() || input.BaseStream.Position!=bytes.Length)
                throw new InvalidDataException("全境路网数据不完整");
            r.Observe();
            r.Note(WorldNames[world]+" · 已备粮 1200、木 900、铁 400、钱 200、马 10。点农民后点资源采集，点击建造选址。");
            return r;
        }

        private static int WorldGood(WorldSite site) => site switch
        {
            WorldSite.Mine=>1, WorldSite.Market=>2, WorldSite.Ferry=>3,
            WorldSite.Lumber=>4, WorldSite.Pass=>5, _=>0
        };

        private MapKind WorldTerrain(Province c)
        {
            switch(c.Site)
            {
                case WorldSite.Ferry: return WorldIndex==3 ? MapKind.Islands : MapKind.Bay;
                case WorldSite.City: return MapKind.Luoyang;
                case WorldSite.Mountain: return MapKind.Qishan;
                case WorldSite.Pass: return MapKind.Ridge;
                case WorldSite.Lumber: return MapKind.Forest;
                case WorldSite.Farm: return MapKind.Guandu;
                case WorldSite.Mine: return MapKind.Plateau;
                default:
                    return WorldIndex switch
                    {
                        0=>MapKind.Valley,1=>MapKind.Oasis,3=>MapKind.River,
                        _=>c.Elevation>13 ? MapKind.Changban : (MapKind)Roll(c.Id,730,12)
                    };
            }
        }

        // Bit sets are compiled from the relief and resource footprints. A
        // snapshot remains playable without re-sampling a Unity mesh on load.
        public bool IsBuildable(int at,int x,int y)
        {
            if(!Sandbox || (uint)at>=Cells.Count || (uint)x>=Width || (uint)y>=WorldHeight) return false;
            var c=Cells[at];
            if(HasCampaignPlots && at==Local.Capital) return CampaignPlot(c,x,y);
            int u=x-c.X+FoundRadius, v=y-c.Y+FoundRadius;
            return c.BuildRows!=null && (uint)v<c.BuildRows.Length && (uint)u<=2*FoundRadius &&
                (c.BuildRows[v] & (1<<u))!=0;
        }

        bool SoundPath(float[] points)
        {
            if(points==null||points.Length==0)return true;
            if(points.Length<4||points.Length>2048||points.Length%2!=0)return false;
            for(int i=0;i<points.Length;i++)
                if(!Finite(points[i])||points[i]<0||points[i]>=(i%2==0?Width:WorldHeight))return false;
            return true;
        }
        public bool ValidWorld()
        {
            if(!Sandbox || (uint)WorldIndex>=Starts.Length || (uint)LayoutIndex>=12 ||
                (Width==CampaignWidth ? WorldIndex!=CampaignWorld || FoundRadius!=CampaignRadius || WorldDistanceScale!=5
                                     : Width!=1200 || FoundRadius!=Radii[WorldIndex]) ||
                (PowerLimit!=Limits[WorldIndex] && !(WorldIndex==CampaignWorld && PowerLimit==LegacyCampaignLimit)) ||
                WorldDistanceScale<0 || WorldDistanceScale>5 ||
                Cells==null || Powers==null || Jobs==null || Pending==null || Pacts==null || News==null || History==null ||
                Cells.Count!=7*Starts[WorldIndex]+Places[WorldIndex] || (uint)Topic>=Cells.Count ||
                Powers.Count<Starts[WorldIndex] || Powers.Count>PowerLimit || (uint)Player>=Powers.Count || Time<0) return false;
            bool Cell(int i)=>(uint)i<Cells.Count;
            bool Side(int i)=>(uint)i<Powers.Count;
            if(FrontTo < -1 || (HasLegacyFront && (!Cell(FrontTo) || !Cell(FrontFrom) ||
                (Defender!=-1&&!Side(Defender))))) return false;
            for(int i=0;i<Cells.Count;i++)
            {
                var c=Cells[i];
                if(c==null || c.Id!=i || (uint)c.X>=Width || (uint)c.Y>=WorldHeight || c.Links==null ||
                    c.Links.Length<2 || c.Links.Length>64 || (c.Owner!=-1 && !Side(c.Owner)) ||
                    (c.LastOwner!=-1 && !Side(c.LastOwner)) || (uint)c.Terrain>=12 ||
                    (uint)c.Site>(uint)WorldSite.Remnants || (uint)c.LastSite>(uint)WorldSite.Remnants ||
                    float.IsNaN(c.Elevation) || float.IsInfinity(c.Elevation)) return false;
                // JsonUtility round-trips an uninitialized array as []. Like
                // null, it means the legacy counter is still authoritative.
                if(c.OpeningHarvest!=null && c.OpeningHarvest.Length>0 && (c.OpeningHarvest.Length!=3 ||
                    Array.Exists(c.OpeningHarvest,n=>n<0 || n>GatherLimit))) return false;
                foreach(int j in c.Links)
                    if(!Cell(j) || j==i || Cells[j]?.Links==null || Array.IndexOf(Cells[j].Links,i)<0) return false;
                if(i<7*Starts[WorldIndex]) continue;
                if(c.ResourceXY==null || c.ResourceXY.Length!=6 || c.BuildRows==null ||
                    c.BuildRows.Length!=2*FoundRadius+1 || !Array.Exists(c.BuildRows,t=>t!=0)) return false;
                for(int j=0;j<6;j++) if((uint)c.ResourceXY[j]>=(j%2==0?Width:WorldHeight)) return false;
            }
            for(int a=0;a<Powers.Count;a++)
            {
                var f=Powers[a];
                if(f==null || !Cell(f.Capital) || (uint)f.HomeX>=Width || (uint)f.HomeY>=WorldHeight ||
                    (f.Active && Cells[f.Capital].Owner!=a)) return false;
                // No worker orders yet: both null and [] are valid save forms.
                if(f.Gathering!=null && f.Gathering.Length>0)
                {
                    if(Empire?f.Gathering.Length>Math.Max(4,f.Workers):f.Gathering.Length!=4) return false;
                    foreach(var task in f.Gathering)
                        if(task==null || task.Resource < -1 || task.Resource>2 ||
                            (task.Resource>=0 && task.Due<Time)) return false;
                }
            }
            foreach(var j in Jobs)
                if(j==null || !Side(j.Side) || !Cell(j.To) || !Cell(j.From) || j.Due<Time ||
                    (j.Kind=="move" && (!Cell(j.Next) || !Cell(j.At)))) return false;
            foreach(var p in Pacts) if(p==null || !Side(p.A) || !Side(p.B)) return false;
            if(CampaignPlots!=null && CampaignPlots.Length!=0)
            {
                if(!HasCampaignPlots || !ValidPlotMask(CampaignPlots)) return false;
                if(Local.Founded)
                {
                    var c=Cells[Local.Capital];
                    // The guest inherits a seat founded by WorldOpening on its own graded mask.
                    int u=Local.HomeX-c.X+FoundRadius,v=Local.HomeY-c.Y+FoundRadius;
                    bool inherited=LinkedWorld && Player==1 && c.BuildRows!=null &&
                        (uint)v<c.BuildRows.Length && (uint)u<=2*FoundRadius && (c.BuildRows[v]&(1<<u))!=0;
                    if(!inherited && !PalacePlot(c,Local.HomeX,Local.HomeY) && !RetiredPlot(Local.HomeX,Local.HomeY,true)) return false;
                }
            }
            if(LivingWorld)
            {
                var ids=new HashSet<int>();
                if(Buildings==null)return false;
                foreach(var b in Buildings)if(b==null||!ids.Add(b.Id))return false;
                foreach(var f in Powers)
                {
                    if(f.Town==null||f.Town.Count>2048)return false;
                    foreach(var b in f.Town)
                        if(b==null||(uint)b.X>=Width||(uint)b.Y>=WorldHeight||b.Id<0||b.Id>=NextBuildingId||
                            !ids.Add(b.Id)||(Array.IndexOf(Sites,b.Kind)<=0 && !(LinkedWorld && f==Powers[Peer] && IsClearing(b.Kind)))||b.Health<0||b.Health>100||
                            (f.Active&&!b.Ready&&(b.Due<Time||b.ClearDue>b.Due)))return false;
                    if(f.Gathering!=null)foreach(var t in f.Gathering)
                        if(!SoundPath(t.Path)||t.Arrive<t.Depart)return false;
                }
                foreach(var site in Cells)
                    if((uint)site.Borough>3 || site.Borough>0 && site.Capital ||
                       site.Roster!=null&&site.Roster.Exists(unit=>!Soldier(unit)))return false;
                foreach(var j in Jobs)if((j.Kind=="levy" && (!Soldier(j.Unit)||j.Number!=1)) || (j.Units!=null&&Array.Exists(j.Units,unit=>!Soldier(unit)))||
                    (uint)j.Formation>8||(uint)j.AttackWounds>=1000||(uint)j.DefenseWounds>=1000||!SoundPath(j.Track)||(j.Kind=="deploy"&&!Soldier(j.Unit))||
                    !Finite(j.Distance)||j.Distance<0)return false;
            }
            return (!Stewardship || ValidStewardship()) && ValidPawns() && ValidBuildings() && (!Empire || ValidEmpire());
        }
    }
}
