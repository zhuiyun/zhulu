using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// Each batch reuses the original tile topology. On GLES the transforms are
    /// baked into a reusable mesh only when the set of visible chunks changes.
    public sealed class HanGround : MonoBehaviour
    {
        private sealed class Batch
        {
            internal Mesh Model;
            internal Material Ink;
            internal readonly List<Matrix4x4> Poses = new List<Matrix4x4>(256);
            internal Mesh Combined;
            internal bool Baked;
            private CombineInstance[] _items;

            internal void Bake()
            {
                Baked = false;
                if (!Model.isReadable || Poses.Count < 2) return;
                if (Combined == null)
                    Combined = new Mesh { name = "逐鹿地块", indexFormat = IndexFormat.UInt32 };
                else Combined.Clear();
                // A rock tile has two submeshes. Both already use the same
                // terrain paint, so retain all faces in the combined draw.
                int parts = Model.subMeshCount;
                int count = Poses.Count * parts;
                if (_items == null || _items.Length != count) _items = new CombineInstance[count];
                for (int i = 0; i < Poses.Count; ++i)
                    for (int sub = 0; sub < parts; ++sub)
                        _items[i * parts + sub] = new CombineInstance { mesh = Model, subMeshIndex = sub, transform = Poses[i] };
                Combined.CombineMeshes(_items, true, true);
                Baked = true;
            }
        }

        private readonly List<Batch> _batches = new List<Batch>();
        private readonly Dictionary<(int, TerrainType), Batch> _tail = new Dictionary<(int,TerrainType), Batch>();
        private readonly Dictionary<TerrainType,Material> _inks = new Dictionary<TerrainType, Material>();
        private readonly Mesh[] _pieces = new Mesh[7];

        private const int Margin=4, Span=8;
        private readonly struct Tile
        {
            internal readonly int Piece;
            internal readonly TerrainType Type;
            internal readonly Matrix4x4 Pose;
            internal Tile(int piece,TerrainType type,Matrix4x4 pose)
            {
                Piece=piece;
                Type=type;
                Pose=pose;
            }
        }

        private sealed class Chunk
        {
            internal int X,Y;
            internal Bounds Bounds;
            internal bool Visible;
            internal List<Tile> Tiles;
        }

        private readonly List<Chunk> _chunks=new List<Chunk>();
        private readonly Stack<List<Tile>> _pool=new Stack<List<Tile>>();
        private FordMapSim _map;
        private MapKind _region;
        private long _tick;
        private bool _arches, _instanced;
        private int _used;

        private static void Arrange(List<Tile> tiles,int piece,TerrainType type,Vector3 centre,Vector3 size,float yaw=0) =>
            tiles.Add(new Tile(piece,type,Matrix4x4.TRS(centre,Quaternion.Euler(0,yaw,0),size)));

        private void Submit(in Tile tile)
        {
            var key=(tile.Piece,tile.Type);
            if(!_tail.TryGetValue(key,out var batch) || batch.Poses.Count==256)
            {
                if(_used==_batches.Count) _batches.Add(new Batch());
                batch=_batches[_used++];
                batch.Model=_pieces[tile.Piece];
                batch.Ink=_inks[tile.Type];
                _tail[key]=batch;
            }
            batch.Poses.Add(tile.Pose);
        }

        private void FinishTile(List<Tile> tiles,int x,int y,int scale,FordMapSim map,long tick,TerrainType type)
        {
            int radius=scale/2;
            for(int u=-radius;u<=radius;u++)
            for(int v=-radius;v<=radius;v++)
            {
                var p=new Vec2(x+(double)u/scale,y+(double)v/scale);
                var top=TerrainMeshBuilder.SimToWorld(map,p,tick);
                const float floor=-1.2f;
                float depth=top.y-floor;
                float side=TerrainMeshBuilder.CellScale/scale;
                Arrange(tiles,0,type,new Vector3(top.x,floor,top.z),new Vector3(side,depth,side));
            }
        }

        public void Place(FordMapSim map,long tick,ArtCatalog art,MapKind region)
        {
            if(art==null || art.LandTiles?.Length!=_pieces.Length || art.TerrainMaterial==null || art.WaterMaterial==null)
                throw new InvalidOperationException("地景目录不完整，请在编辑器中重新生成战场。");
            for(int i=0;i<_pieces.Length;i++)
            {
                _pieces[i]=art.LandTiles[i]?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
                if(_pieces[i]==null) throw new InvalidOperationException("缺少原始地块 "+i);
            }
            // GLES 3.0 drivers can advertise instancing with just 256 uniform
            // vectors. Unity's transform arrays then fail at GLSL link time,
            // before the first draw. A smaller C# list alone cannot fix that.
            _instanced = SystemInfo.supportsInstancing && SystemInfo.graphicsDeviceType != GraphicsDeviceType.OpenGLES3;
            foreach(TerrainType type in Enum.GetValues(typeof(TerrainType)))
            {
                bool water=type==TerrainType.Water;
                var ink=new Material(water ? art.WaterMaterial : art.TerrainMaterial);
                ink.enableInstancing=_instanced;
                if(!water)
                {
                    ink.SetColor("_BaseColor",TerrainMeshBuilder.ColorForTerrain(type,region));
                    Vector4 patch=type switch {
                        TerrainType.Cliff => new Vector4(0,0,.72f,0),
                        TerrainType.Bridge => new Vector4(0,0,.76f,0),
                        TerrainType.Forest => new Vector4(.5f,0,.72f,0),
                        TerrainType.Road or TerrainType.Mud => new Vector4(.5f,.5f,.66f,0),
                        TerrainType.Ford => new Vector4(0,0,.41f,0),
                        _ when region==MapKind.Oasis => new Vector4(.5f,.5f,.49f,0),
                        _ => new Vector4(0,.5f,.62f,0)
                    };
                    ink.SetVector("_Patch",patch);
                }
                _inks.Add(type,ink);
            }
            _map=map;
            _tick=tick;
            _region=region;
            _arches=art.StoneArchBridge!=null;
            // Only bounds are resident before the first camera view. Include the
            // four-cell decorative border and the full cliff-to-riverbed height.
            float width=Span*TerrainMeshBuilder.CellScale;
            for(int y=-Margin;y<FordMapSim.Height+Margin;y+=Span)
            for(int x=-Margin;x<FordMapSim.Width+Margin;x+=Span)
            {
                var center=new Vector3((x+(Span-1)*.5f)*TerrainMeshBuilder.CellScale,4,
                    (y+(Span-1)*.5f)*TerrainMeshBuilder.CellScale);
                _chunks.Add(new Chunk {X=x,Y=y,Bounds=new Bounds(center,new Vector3(width+2,16,width+2))});
            }
        }

        // Reuse the storage of departing chunks. Repack by material only when
        // crossing a chunk boundary to retain large instanced batches at overview.
        internal void SetView(Plane[] planes)
        {
            bool changed=false;
            foreach(var chunk in _chunks)
            {
                bool visible=GeometryUtility.TestPlanesAABB(planes,chunk.Bounds);
                if(visible==chunk.Visible) continue;
                changed=true;
                chunk.Visible=visible;
                if(visible) continue;
                chunk.Tiles.Clear();
                _pool.Push(chunk.Tiles);
                chunk.Tiles=null;
            }
            if(!changed) return;
            _tail.Clear();
            for(int i=0;i<_used;i++) _batches[i].Poses.Clear();
            _used=0;
            foreach(var chunk in _chunks)
            {
                if(!chunk.Visible) continue;
                if(chunk.Tiles==null)
                {
                    chunk.Tiles=_pool.Count>0 ? _pool.Pop() : new List<Tile>(Span*Span+32);
                    Build(chunk,_map,_tick,_region);
                }
                foreach(var tile in chunk.Tiles) Submit(tile);
            }
            if (!_instanced)
                for (int i = 0; i < _used; ++i) _batches[i].Bake();
        }

        private void Build(Chunk chunk,FordMapSim map,long tick,MapKind region)
        {
            var tiles=chunk.Tiles;
            for(int y=chunk.Y;y<chunk.Y+Span && y<FordMapSim.Height+Margin;y++)
            for(int x=chunk.X;x<chunk.X+Span && x<FordMapSim.Width+Margin;x++)
            {
                int u=Mathf.Clamp(x,0,FordMapSim.Width-1), v=Mathf.Clamp(y,0,FordMapSim.Height-1);
                var type=map.TerrainAt(u,v,tick);
                Vector3 top=TerrainMeshBuilder.SimToWorld(map,new Vec2(u,v),tick);
                top.x=x*TerrainMeshBuilder.CellScale;
                top.z=y*TerrainMeshBuilder.CellScale;
                if(type==TerrainType.Water)
                {
                    // Original water surface is 0.05 below its local pivot.
                    Arrange(tiles,1,type,top+Vector3.up*.05f,new Vector3(2,1,2));
                    continue;
                }
                if(x!=u || y!=v)
                {
                    Arrange(tiles,0,type,new Vector3(top.x,-1.2f,top.z),new Vector3(2,top.y+1.2f,2));
                    continue;
                }
                if(type==TerrainType.Bridge && _arches)
                {
                    if(map.HasWater)
                        Arrange(tiles,1,TerrainType.Water,new Vector3(top.x,TerrainMeshBuilder.WaterY+.05f,top.z),new Vector3(2,1,2));
                    else
                        Arrange(tiles,0,TerrainType.Cliff,new Vector3(top.x,-1.2f,top.z),new Vector3(2,.91f,2));
                    continue;
                }
                FinishTile(tiles,x,y,type==TerrainType.Slope ? 3 : 1,map,tick,type);
                if(type==TerrainType.Road && (x+y)%4==1)
                {
                    bool cross=map.TerrainAt(x+1,y,tick)==TerrainType.Road;
                    if(region==MapKind.Luoyang || region==MapKind.Qishan || region==MapKind.Guandu)
                        Arrange(tiles,3,TerrainType.Bridge,top+Vector3.up*.006f,new Vector3(1.98f,.68f,1.72f),cross?0:90);
                    else Arrange(tiles,2,type,top+Vector3.up*.034f,new Vector3(1.79f,.55f,1.79f),cross?90:0);
                }
                if(type==TerrainType.Forest && (x+3*y)%7==0)
                    Arrange(tiles,4,type,top,new Vector3(1.7f,1,1.7f),x*37);
                if(type==TerrainType.Mud && (x+7*y)%5==1)
                    Arrange(tiles,5,type,top,new Vector3(1.65f,.8f,1.6f),y*53);
                if(type==TerrainType.Ford && (x+5*y)%3==1)
                    Arrange(tiles,6,TerrainType.Bridge,top,new Vector3(1.45f,1,1.45f),x*45);
            }
        }

        internal void Draw()
        {
            for(int i=0;i<_used;i++)
            {
                var batch=_batches[i];
                var draw=new RenderParams(batch.Ink){ shadowCastingMode=ShadowCastingMode.Off,
                    receiveShadows=true, lightProbeUsage=LightProbeUsage.Off };
                if (batch.Baked)
                {
                    Graphics.RenderMesh(draw, batch.Combined, 0, Matrix4x4.identity);
                    continue;
                }
                for(int sub=0;sub<batch.Model.subMeshCount;sub++)
                {
                    if(_instanced)
                        Graphics.RenderMeshInstanced(draw,batch.Model,sub,batch.Poses);
                    else
                        foreach(var pose in batch.Poses) Graphics.RenderMesh(draw,batch.Model,sub,pose);
                }
            }
        }

        private void OnDestroy()
        {
            foreach (var batch in _batches) if (batch.Combined != null) Destroy(batch.Combined);
            foreach(var mat in _inks.Values) Destroy(mat);
        }
    }
}
