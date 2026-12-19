using System;
using System.IO;
using System.IO.Compression;

namespace Zhulu.Simulation
{
    // Coarse, immutable height deltas plus placement and water bits. Meshes stay streamed.
    public sealed class Plains
    {
        const int Columns=961,Rows=641,Offset=4+Columns*Rows*2,Plane=2400*1600/8;
        readonly byte[] data=new byte[Offset+Plane*2];
        public Plains(byte[] bytes)
        {
            using var stream=new GZipStream(new MemoryStream(bytes,false),CompressionMode.Decompress);
            for(int at=0;at<data.Length;)
            {
                int n=stream.Read(data,at,data.Length-at);
                if(n<=0)throw new InvalidDataException("地形数据不完整");
                at+=n;
            }
            if(BitConverter.ToInt32(data,0)!=0x31504c5a||stream.ReadByte()!=-1)
                throw new InvalidDataException("地形版本不匹配");
        }
        public int Delta(int x,int y)=>BitConverter.ToInt16(data,4+2*(Math.Clamp(y,0,Rows-1)*Columns+Math.Clamp(x,0,Columns-1)));
        public float OffsetAt(float x,float y)
        {
            float u=x*.4f,v=y*.4f;int i=(int)u,j=(int)v;
            u-=i;v-=j;
            return (u+v<=1 ? Delta(i,j)*(1-u-v)+Delta(i+1,j)*u+Delta(i,j+1)*v :
                Delta(i+1,j+1)*(u+v-1)+Delta(i+1,j)*(1-v)+Delta(i,j+1)*(1-u))/512f;
        }
        public bool Test(int x,int y,bool water)
        {
            if((uint)x>=2400||(uint)y>=1600)return false;
            int bit=y*2400+x;
            return (data[Offset+(water?Plane:0)+(bit>>3)]&(1<<(bit&7)))!=0;
        }
    }
    public sealed partial class RealmState
    {
        [NonSerialized] private Plains _landscape;
        public Plains Landscape => _landscape;
        public void AttachLandscape(Plains plains) => _landscape=plains;
        public bool Flooded(float x,float y)=>LivingWorld&&Landscape!=null&&Landscape.Test((int)x,(int)y,true);
        public bool ForeignObstacle(float x,float y)
        {
            if(!LivingWorld)return false;
            foreach(var f in Powers)
            {
                if(!f.Active||f==Local||Math.Abs(x-f.HomeX)>40||Math.Abs(y-f.HomeY)>40)continue;
                if(InsideWalls(x-f.HomeX,y-f.HomeY))return true;
                if(f.Town!=null)foreach(var b in f.Town)
                    if(b.Health>0&&b.Kind!="trap"&&b.Kind!="gate"&&Math.Max(Math.Abs(x-b.X),Math.Abs(y-b.Y))<BuildingRadius(b.Kind))return true;
            }
            return false;
        }
    }
}
