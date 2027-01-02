using System;
using System.IO;
using System.IO.Compression;

namespace Zhulu.Simulation
{
    // The raster stores province IDs, never a snapshot of their owners.
    public sealed class TerritoryMap
    {
        public readonly int Width,Height;
        public readonly byte[] Pixels;
        public readonly int[] Area, Owner;
        public readonly bool[] Visible;
        public bool Fog { get; private set; }

        // Independent map intelligence. Never seed the notebook from omniscient play.
        public void Observe(RealmState r,bool fog)
        {
            if(fog&&!Fog)Array.Fill(Owner,-2);
            Fog=fog;
            Array.Fill(Visible,!fog);
            void Reveal(int id)
            {
                if((uint)id>=Visible.Length)return;
                Visible[id]=true;
                foreach(int n in r.Neighbors(id))Visible[n]=true;
            }
            if(fog)
            {
                foreach(var c in r.Cells)if(c.Owner==r.Player)Reveal(c.Id);
                foreach(var j in r.Jobs)if(j.Side==r.Player&&j.Kind=="move")Reveal(j.At);
                if(r.DirectControl&&r.Pawns!=null)foreach(var p in r.Pawns)
                {
                    r.PawnPosition(p,r.Time,out float x,out float y);
                    Reveal(ProvinceAt(x,y));
                }
            }
            foreach(var c in r.Cells)
            {
                if(Visible[c.Id])Owner[c.Id]=c.Owner;
                else if(Owner[c.Id]==r.Player)Owner[c.Id]=-2;
            }
        }

        public TerritoryMap(byte[] packet,int count)
        {
            using var zip=new GZipStream(new MemoryStream(packet),CompressionMode.Decompress);
            using var input=new BinaryReader(zip);
            if(input.ReadUInt32()!=0x3152545a)throw new InvalidDataException("版图版本不匹配");
            Width=input.ReadUInt16();Height=input.ReadUInt16();
            if(Width!=1200||Height!=800||input.ReadUInt16()!=count||count>=1024)
                throw new InvalidDataException("版图与地图不匹配");
            Pixels=input.ReadBytes(Width*Height*4);
            if(Pixels.Length!=Width*Height*4||zip.ReadByte()!=-1)throw new InvalidDataException("版图数据不完整");
            Area=new int[count];Owner=new int[count];Visible=new bool[count];
            for(int i=0;i<Pixels.Length;i+=4)
            {
                int id=Pixels[i]+256*Pixels[i+1];
                if(id>count || Pixels[i+2]+256*Pixels[i+3]>count)throw new InvalidDataException("版图编号越界");
                if(id>0)Area[id-1]+=4;
            }
        }

        public int ProvinceAt(float x,float y)
        {
            if(!(x>=0&&y>=0&&x<Width*2&&y<Height*2))return -1;
            int i=((int)y/2*Width+(int)x/2)*4;
            return Pixels[i]+256*Pixels[i+1]-1;
        }

        public struct Census
        {
            public int Area, Sites, Towns, Troops, Population, Score;
        }

        public void Count(RealmState r,Census[] totals)
        {
            Array.Clear(totals,0,totals.Length);
            var books=r.CampaignAccounts(Fog);
            foreach(var c in r.Cells)
            {
                if(Owner[c.Id]<0)continue;
                ref var t=ref totals[Owner[c.Id]];
                t.Area+=Area[c.Id];t.Sites++;
                if(!Visible[c.Id])continue;
                t.Troops+=c.Garrison;
                if(c.Borough>0)t.Towns++;
            }
            foreach(var j in r.Jobs)
                if((!Fog||j.Side==r.Player)&&(j.Kind=="move"||j.Kind=="aid"||j.Kind=="deploy"))totals[j.Side].Troops+=j.Number;
            if(r.DirectControl && r.Pawns!=null)
                foreach(var p in r.Pawns)totals[r.Player].Troops+=p.Soldiers;
            if(!Fog && r.LinkedWorld && r.PeerPawns!=null)
                foreach(var p in r.PeerPawns)totals[r.Peer].Troops+=p.Soldiers;
            for(int i=0;i<r.Powers.Count;i++)
            {
                if(Fog&&i!=r.Player)continue;
                var f=r.Powers[i];ref var t=ref totals[i];
                t.Population=r.Stewardship?r.Headcount(i):t.Troops+f.Workers+f.Scouts;
                t.Score=r.Stewardship?books[i]?.Prosperity??0:
                    t.Troops*4+t.Sites*6+t.Towns*10+f.Tier*12+(f.Coins+f.Food)/100;
            }
        }
    }
}
