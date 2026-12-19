using System;
using System.IO;

namespace Zhulu.Simulation
{
    public sealed partial class RealmState
    {
        // Keep the original ZLW1 site tables for AI, old maps and old saves.
        // Only the human seat needs the expanded town envelope and new palace.
        const int TownRadius = 28;
        const int PalaceRows = 2*CampaignRadius+1;
        const int TownRows = 2*TownRadius+1;
        const int PlotWords = PalaceRows+2*TownRows;
        public int[] CampaignPlots;
        public bool HasCampaignPlots => Width == CampaignWidth && CampaignPlots?.Length == PlotWords;
        public int BuildRadius => HasCampaignPlots && Local.Founded ? TownRadius : FoundRadius;

        public void InstallCampaignPlots(byte[] bytes)
        {
            const int header=7, record=6+PlotWords*4;
            if (!Sandbox || Width!=CampaignWidth || WorldIndex!=CampaignWorld || Time!=0 || Local.Founded ||
                bytes==null || bytes.Length!=header+12*record || (uint)LayoutIndex>=12)
                throw new InvalidDataException("王城地块数据不匹配");
            using var reader=new BinaryReader(new MemoryStream(bytes,false));
            if (reader.ReadUInt32()!=0x3150435a || reader.ReadByte()!=12 ||
                reader.ReadByte()!=CampaignRadius || reader.ReadByte()!=TownRadius)
                throw new InvalidDataException("王城地块版本无效");
            reader.BaseStream.Position=header+LayoutIndex*record;
            var home=Cells[Local.Capital];
            if (reader.ReadUInt16()!=home.Id || reader.ReadUInt16()!=home.X || reader.ReadUInt16()!=home.Y)
                throw new InvalidDataException("王城出生位置不匹配");
            var mask=new int[PlotWords];
            for(int i=0;i<mask.Length;i++) mask[i]=reader.ReadInt32();
            if (!ValidPlotMask(mask)) throw new InvalidDataException("王城地块范围无效");
            CampaignPlots=mask;
        }

        static bool ValidPlotMask(int[] mask)
        {
            if(mask.Length!=PlotWords || (mask[CampaignRadius] & (1<<CampaignRadius))==0) return false;
            for(int i=0;i<PalaceRows;i++) if(((uint)mask[i]>>PalaceRows)!=0) return false;
            bool any=false;
            for(int i=PalaceRows;i<PlotWords;i+=2)
            {
                if(((uint)mask[i+1]>>(TownRows-32))!=0) return false;
                any|=mask[i]!=0 || mask[i+1]!=0;
            }
            return any;
        }

        // The south gate faces decreasing Unity Z, i.e. increasing atlas Y.
        // End the paved avenue before the first deposit across its path.
        public float CapitalAvenueLength(float x,float y)
        {
            var deposits=Cells[Local.Capital].ResourceXY;
            float length=30.3f;
            if(deposits!=null)
                for(int i=0;i+1<deposits.Length;i+=2)
                    if(Math.Abs(deposits[i]-x)<6 && deposits[i+1]>y)
                        length=Math.Min(length,deposits[i+1]-y-3);
            return Math.Max(12,length);
        }

        // Two immutable one-bit planes, shared with the renderer through the
        // realm instance. Reattach from Resources on restore, never serialize them.
        [NonSerialized] private byte[] _openPlots;
        public bool FreePlacement => HasCampaignPlots && _openPlots!=null;
        const int PlaneBytes=CampaignWidth*CampaignHeight/8;

        public void AttachOpenPlots(byte[] data)
        {
            const int end=4+2*PlaneBytes;
            if(data==null || data.Length<end || data[0]!='Z' || data[1]!='O' || data[2]!='P' ||
                !(data[3]=='1' && data.Length==end || data[3]=='2' && data.Length>=end+4 &&
                  (data.Length-end)%4==0 && BitConverter.ToInt32(data,end)==(data.Length-end-4)/4))
                throw new InvalidDataException("全境地块数据无效");
            _openPlots=data;
        }

        // Roads were widened after the first free-placement build. Retired
        // centres are for validation and completion only, never new orders.
        bool RetiredPlot(int x,int y,bool palace)
        {
            if(!FreePlacement || _openPlots[3]!='2' ||
                (uint)x>=CampaignWidth || (uint)y>=CampaignHeight) return false;
            int bit=y*CampaignWidth+x+(palace?0:CampaignWidth*CampaignHeight);
            const int start=8+2*PlaneBytes;
            int lo=0,hi=(_openPlots.Length-start)/4;
            while(lo<hi)
            {
                int mid=lo+(hi-lo)/2;
                int old=BitConverter.ToInt32(_openPlots,start+mid*4);
                if(old==bit) return true;
                if(old<bit) lo=mid+1; else hi=mid;
            }
            return false;
        }

        bool TerrainAllows(int x,int y,bool palace)
        {
            if(!FreePlacement || (uint)x>=CampaignWidth || (uint)y>=CampaignHeight) return false;
            int bit=y*CampaignWidth+x;
            return (_openPlots[4+(palace?0:PlaneBytes)+(bit>>3)] & (1<<(bit&7)))!=0;
        }

        bool PalacePlot(Province c,int x,int y)
        {
            if(TerrainAllows(x,y,true)) return true;
            // Retain the original graded sites and saved coordinates.
            int i=x-c.X+CampaignRadius,j=y-c.Y+CampaignRadius;
            return (uint)i<PalaceRows && (uint)j<PalaceRows && (CampaignPlots[j]&(1<<i))!=0;
        }

        bool OtherSeatAt(int x,int y,bool palace)
        {
            int gap=palace?14:4;
            foreach(var f in Powers)
            {
                if(f==Local || !f.Active) continue;
                var origin=Cells[f.Capital];
                int cx=f.Founded?f.HomeX:origin.X,cy=f.Founded?f.HomeY:origin.Y;
                if(Math.Abs(x-cx)<=gap && Math.Abs(y-cy)<=gap) return true;
            }
            return false;
        }

        bool CampaignPlot(Province c,int x,int y)
        {
            int dx=x-c.X, dy=y-c.Y, radius=BuildRadius;
            if(!Local.Founded) return PalacePlot(c,x,y);
            int i=dx+radius,j=dy+radius;
            bool original=(uint)i<TownRows && (uint)j<TownRows && dx*dx+dy*dy<=radius*radius &&
                (CampaignPlots[PalaceRows+2*j+i/32] & (1<<(i%32)))!=0;
            if(!original && !TerrainAllows(x,y,false) && !SafeFoundation(x,y) && !(LivingWorld&&Landscape?.Test(x,y,false)==true)) return false;
            int ax=Math.Abs(x-Local.HomeX), south=y-Local.HomeY;
            // Include building clearance around towers, steps and the road shoulders.
            if(Empire ? ax<=7 && south>=-6 && south<=8 : ax<=10 && south>=-9 && south<=11) return false;
            if(ax<=4 && south>=(Empire?6:10) && south<=CapitalAvenueLength(Local.HomeX,Local.HomeY)+1) return false;
            return true;
        }

        bool CapitalLocation(out int x,out int y)
        {
            x=y=0;
            if(!HasCampaignPlots) return false;
            if(Local.Founded) {x=Local.HomeX; y=Local.HomeY; return true;}
            if(Buildings!=null)
                foreach(var b in Buildings)
                    if(b.Kind=="base") {x=b.X; y=b.Y; return true;}
            return false;
        }

        public bool InCapitalFootprint(float x,float y) =>
            CapitalLocation(out int cx,out int cy) && InsideWalls(x-cx,y-cy);

        float WallScale => Empire ? KeepScale : 1f;
        float WallHalfWidth => 9.65f*WallScale;
        float WallNorth => -8.45f*WallScale;
        float WallSouth => 10.25f*WallScale;
        bool InsideWalls(float x,float y) => Math.Abs(x)<=WallHalfWidth && y>=WallNorth && y<=WallSouth;

        public void CapitalApproach(ref float x,ref float y)
        {
            if(!CapitalLocation(out int cx,out int cy) || !InsideWalls(x-cx,y-cy)) return;
            x=Math.Clamp(x,cx-1.15f,cx+1.15f);
            y=cy+WallSouth+1f;
        }

        bool CrossesWalls(float x,float y,float tx,float ty,int cx,int cy)
        {
            float start=0,end=1;
            bool Clip(float origin,float delta,float lo,float hi)
            {
                if(Math.Abs(delta)<.0001f) return origin>=lo && origin<=hi;
                float t0=(lo-origin)/delta, t1=(hi-origin)/delta;
                start=Math.Max(start,Math.Min(t0,t1));
                end=Math.Min(end,Math.Max(t0,t1));
                return start<=end;
            }
            return Clip(x-cx,tx-x,-WallHalfWidth,WallHalfWidth) && Clip(y-cy,ty-y,WallNorth,WallSouth);
        }

        // Direct orders (including automatic gathering) can precede the view's
        // full terrain path. Never leave a straight fallback through the keep.
        void RouteAroundCapital(WorldPawn p)
        {
            if(!CapitalLocation(out int cx,out int cy) || !CrossesWalls(p.FromX,p.FromY,p.ToX,p.ToY,cx,cy)) return;
            // Only four potential turns. An exact perimeter detour avoids a
            // second map-wide A* for distant orders and never exhausts a budget.
            float X(int i) => cx+((i&3)==0 || (i&3)==3 ? -10 : 10)*WallScale;
            float Y(int i) => cy+((i&3)<2 ? -9 : 11)*WallScale;
            double Dist(float x,float y) => Math.Sqrt(x*x+y*y);
            double best=double.MaxValue;
            int first=0,step=1,count=0;
            for(int i=0;i<4;i++)
            {
                if(CrossesWalls(p.FromX,p.FromY,X(i),Y(i),cx,cy)) continue;
                for(int dir=-1;dir<=1;dir+=2)
                {
                    for(int n=0;n<=2;n++)
                    {
                        int k=i+dir*n;
                        if(CrossesWalls(X(k),Y(k),p.ToX,p.ToY,cx,cy)) continue;
                        double length=Dist(X(i)-p.FromX,Y(i)-p.FromY)+20*n*WallScale+Dist(X(k)-p.ToX,Y(k)-p.ToY);
                        if(length>=best) continue;
                        best=length; first=i; step=dir; count=n+1;
                    }
                }
            }
            var route=new float[4+2*count];
            route[0]=p.FromX; route[1]=p.FromY;
            for(int n=0;n<count;n++)
            {
                route[2+2*n]=X(first+n*step);
                route[3+2*n]=Y(first+n*step);
            }
            route[route.Length-2]=p.ToX; route[route.Length-1]=p.ToY;
            SetPawnRoute(p.Id,route);
        }

        // Construction can begin while the workers are already on the move.
        // Keep their jobs and remaining deposits, moving only affected units.
        void ReserveCapital(int cx,int cy)
        {
            if(!HasCampaignPlots || !DirectControl) return;
            foreach(var p in Pawns)
            {
                PawnPosition(p,Time,out float x,out float y);
                bool covered=InsideWalls(x-cx,y-cy);
                if(!covered)
                {
                    if(p.Arrives<=Time) continue;
                    bool crosses=CrossesWalls(x,y,p.ToX,p.ToY,cx,cy);
                    if(p.Route!=null)
                        for(int i=2;i<p.Route.Length && !crosses;i+=2)
                            crosses=CrossesWalls(p.Route[i-2],p.Route[i-1],p.Route[i],p.Route[i+1],cx,cy);
                    if(!crosses) continue;
                }
                if(covered)
                {
                    p.X=cx+(p.Id%5-2)*1.05f;
                    p.Y=cy+WallSouth+1f+(p.Id/5%3)*1.1f;
                }
                else {p.X=x; p.Y=y;}
                float tx=p.ToX,ty=p.ToY;
                bool moving=p.Arrives>Time && p.Order!=WorldPawnOrder.Idle;
                p.FromX=p.ToX=p.X; p.FromY=p.ToY=p.Y;
                p.Route=null; p.RouteLength=0;
                p.Started=p.Arrives=Time;
                if(!moving) continue;
                SendPawn(p,tx,ty,p.Order,p.TargetSite);
                if(p.Order==WorldPawnOrder.Gather) Local.Gathering[p.Worker].Due=p.Arrives+WorkerSeconds;
            }
        }
    }
}
