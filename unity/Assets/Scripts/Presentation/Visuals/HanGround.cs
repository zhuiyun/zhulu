using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    /// Each batch contains transforms of one imported Kenney mesh. Instances never
    /// own vertex/index buffers. Land and water use the original author topology.
    public sealed class HanGround : MonoBehaviour
    {
        private sealed class Batch
        {
            internal Mesh Model;
            internal Material Ink;
            internal readonly List<Matrix4x4> Poses = new List<Matrix4x4>(256);
        }

        private readonly List<Batch> _batches = new List<Batch>();
        private readonly Dictionary<(int, TerrainType), Batch> _tail = new Dictionary<(int,TerrainType), Batch>();
        private readonly Dictionary<TerrainType,Material> _inks = new Dictionary<TerrainType, Material>();
        private readonly Mesh[] _pieces = new Mesh[7];

        private void Arrange(int piece,TerrainType type,Vector3 centre,Vector3 size,float yaw=0)
        {
            var key=(piece,type);
            if(!_tail.TryGetValue(key,out var batch) || batch.Poses.Count==256)
            {
                batch=new Batch { Model=_pieces[piece], Ink=_inks[type] };
                _tail[key]=batch;
                _batches.Add(batch);
            }
            batch.Poses.Add(Matrix4x4.TRS(centre,Quaternion.Euler(0,yaw,0),size));
        }

        private void FinishTile(int x,int y,int scale,FordMapSim map,long tick,TerrainType type)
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
                Arrange(0,type,new Vector3(top.x,floor,top.z),new Vector3(side,depth,side));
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
            foreach(TerrainType type in Enum.GetValues(typeof(TerrainType)))
            {
                bool water=type==TerrainType.Water;
                var ink=new Material(water ? art.WaterMaterial : art.TerrainMaterial);
                ink.enableInstancing=SystemInfo.supportsInstancing;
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
            // Tile indices correspond to the seven unmodified source GLBs in HanGround.
            // Continue the shore below the distant gates, without changing
            // the simulation bounds, camera limits or ray-pickable area.
            const int margin=4;
            for(int y=-margin;y<FordMapSim.Height+margin;y++)
            for(int x=-margin;x<FordMapSim.Width+margin;x++)
            {
                int u=Mathf.Clamp(x,0,FordMapSim.Width-1), v=Mathf.Clamp(y,0,FordMapSim.Height-1);
                var type=map.TerrainAt(u,v,tick);
                Vector3 top=TerrainMeshBuilder.SimToWorld(map,new Vec2(u,v),tick);
                top.x=x*TerrainMeshBuilder.CellScale;
                top.z=y*TerrainMeshBuilder.CellScale;
                if(type==TerrainType.Water)
                {
                    // Original water surface is 0.05 below its local pivot.
                    Arrange(1,type,top+Vector3.up*.05f,new Vector3(2,1,2));
                    continue;
                }
                if(x!=u || y!=v)
                {
                    Arrange(0,type,new Vector3(top.x,-1.2f,top.z),new Vector3(2,top.y+1.2f,2));
                    continue;
                }
                if(type==TerrainType.Bridge && art.StoneArchBridge!=null)
                {
                    if(map.HasWater)
                        Arrange(1,TerrainType.Water,new Vector3(top.x,TerrainMeshBuilder.WaterY+.05f,top.z),new Vector3(2,1,2));
                    else
                        Arrange(0,TerrainType.Cliff,new Vector3(top.x,-1.2f,top.z),new Vector3(2,.91f,2));
                    continue;
                }
                FinishTile(x,y,type==TerrainType.Slope ? 3 : 1,map,tick,type);
                if(type==TerrainType.Road && (x+y)%4==1)
                {
                    bool cross=map.TerrainAt(x+1,y,tick)==TerrainType.Road;
                    if(region==MapKind.Luoyang || region==MapKind.Qishan || region==MapKind.Guandu)
                        Arrange(3,TerrainType.Bridge,top+Vector3.up*.006f,new Vector3(1.98f,.68f,1.72f),cross?0:90);
                    else Arrange(2,type,top+Vector3.up*.034f,new Vector3(1.79f,.55f,1.79f),cross?90:0);
                }
                if(type==TerrainType.Forest && (x+3*y)%7==0)
                    Arrange(4,type,top,new Vector3(1.7f,1,1.7f),x*37);
                if(type==TerrainType.Mud && (x+7*y)%5==1)
                    Arrange(5,type,top,new Vector3(1.65f,.8f,1.6f),y*53);
                if(type==TerrainType.Ford && (x+5*y)%3==1)
                    Arrange(6,TerrainType.Bridge,top,new Vector3(1.45f,1,1.45f),x*45);
            }
        }

        private void LateUpdate()
        {
            foreach(var batch in _batches)
            {
                var draw=new RenderParams(batch.Ink){ shadowCastingMode=ShadowCastingMode.Off,
                    receiveShadows=true, lightProbeUsage=LightProbeUsage.Off };
                for(int sub=0;sub<batch.Model.subMeshCount;sub++)
                {
                    if(SystemInfo.supportsInstancing)
                        Graphics.RenderMeshInstanced(draw,batch.Model,sub,batch.Poses);
                    else
                        foreach(var pose in batch.Poses) Graphics.RenderMesh(draw,batch.Model,sub,pose);
                }
            }
        }

        private void OnDestroy()
        {
            foreach(var mat in _inks.Values) Destroy(mat);
        }
    }
}
