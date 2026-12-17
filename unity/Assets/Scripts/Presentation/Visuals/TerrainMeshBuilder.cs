using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Coordinates and tap testing for the imported terrain tiles. No render mesh
    // doubles as a collider, so selecting a ford does not hit its riverbed.
    public static class TerrainMeshBuilder
    {
        public const float WaterY = -.35f, CellScale = 2f, HeightScale = 2f;
        public static Vector3 SimToWorld(FordMapSim map,Vec2 pos,long tick,float yOffset=0f)
            => new Vector3((float)pos.X*CellScale, Surface(map,pos,tick)+yOffset, (float)pos.Y*CellScale);
        public static Vec2 WorldToSim(Vector3 pos) => new Vec2(pos.x/CellScale,pos.z/CellScale);

        internal static float Surface(FordMapSim map,Vec2 pos,long tick)
        {
            int index=FordMapSim.Index(pos),x=index%FordMapSim.Width,y=index/FordMapSim.Width;
            var type=map.TerrainAt(x,y,tick);
            if(type==TerrainType.Water) return WaterY;
            if(type==TerrainType.Bridge)
            {
                // All three lanes follow the same arch. Interpolate along its
                // span only, so the outer lanes never sample water or cliffs.
                int next=pos.X<x ? x-1 : x+1;
                double here=map.SampleHeight(x,y,tick);
                double there=map.TerrainAt(next,y,tick)==TerrainType.Bridge
                    ? map.SampleHeight(next,y,tick) : 0.0;
                return (float)(here+(there-here)*System.Math.Abs(pos.X-x))*HeightScale;
            }
            if(type==TerrainType.Slope)
            {
                double dx=System.Math.Clamp(System.Math.Round((pos.X-x)*3),-1,1)/3;
                double dy=System.Math.Clamp(System.Math.Round((pos.Y-y)*3),-1,1)/3;
                return (float)map.SampleHeight(x+dx,y+dy,tick)*HeightScale;
            }
            return (float)map.SampleHeight(x,y,tick)*HeightScale;
        }

        public static bool Pick(FordMapSim map,long tick,Ray ray,float far,out Vec2 hit)
        {
            hit=default;
            if(ray.direction.y>=-.0001f) return false;
            // The tallest inaccessible ridge is below 11 world units.
            float start=Mathf.Max(0,(12-ray.origin.y)/ray.direction.y);
            float end=Mathf.Min(far,(-1-ray.origin.y)/ray.direction.y);
            float previous=start;
            for(float t=start;t<=end;t+=.22f)
            {
                Vector3 world=ray.GetPoint(t);
                Vec2 p=WorldToSim(world);
                if(FordMapSim.IsValid(p) && world.y<=Surface(map,p,tick))
                {
                    float hi=t,lo=previous;
                    for(int k=0;k<9;k++)
                    {
                        float mid=(lo+hi)*.5f;
                        world=ray.GetPoint(mid);
                        var sample=WorldToSim(world);
                        if(FordMapSim.IsValid(sample) && world.y<=Surface(map,sample,tick)) hi=mid;
                        else lo=mid;
                    }
                    hit=WorldToSim(ray.GetPoint(hi));
                    return true;
                }
                previous=t;
            }
            return false;
        }

        public static GameObject CreateTerrainObject(FordMapSim map,long tick, ArtCatalog art, MapKind region)
        {
            var root=new GameObject("BattlefieldTerrain");
            root.AddComponent<HanGround>().Place(map,tick,art,region);
            return root;
        }

        internal static Color ColorForTerrain(TerrainType type,MapKind region) => type switch
        {
            TerrainType.Road => new Color(.94f,.71f,.39f),
            TerrainType.Bridge => new Color(.85f,.69f,.52f),
            TerrainType.Slope => region==MapKind.Oasis ? new Color(.92f,.58f,.26f) : new Color(.54f,.57f,.29f),
            TerrainType.Forest => region==MapKind.Plateau ? new Color(.79f,.32f,.08f) : new Color(.13f,.40f,.19f),
            TerrainType.Mud => new Color(.52f,.33f,.18f),
            TerrainType.Ford => new Color(.41f,.86f,.72f),
            TerrainType.Water => new Color(.08f,.48f,.6f),
            TerrainType.Cliff => region==MapKind.Bay ? new Color(.73f,.29f,.16f) : new Color(.42f,.36f,.34f),
            _ => region switch {
                MapKind.Luoyang => new Color(.79f,.68f,.46f),
                MapKind.Changban => new Color(.72f,.69f,.29f),
                MapKind.Guandu => new Color(.53f,.68f,.32f),
                MapKind.Qishan => new Color(.57f,.63f,.53f),
                MapKind.Ridge => new Color(.44f,.59f,.36f),
                MapKind.River => new Color(.56f,.74f,.19f),
                MapKind.Plateau => new Color(.85f,.56f,.21f),
                MapKind.Oasis => new Color(.97f,.75f,.37f),
                MapKind.Islands => new Color(.28f,.68f,.36f),
                MapKind.Forest => new Color(.26f,.55f,.25f),
                MapKind.Bay => new Color(.62f,.65f,.21f),
                _ => new Color(.48f,.73f,.24f)
            }
        };
    }
}
