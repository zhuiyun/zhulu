using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Each line is an art direction decision. Only load complete, authored GLB
    // files. Anchors use simulation coordinates so exploration can hide them.
    public sealed class HanScenery : MonoBehaviour
    {
        public const string Folder = "HanScenery/";

        public readonly struct Placement
        {
            public readonly string Model;
            public readonly int X, Y;
            public readonly float Size, Yaw, Depth;
            public readonly TerrainType Surface;
            public bool Border => Surface == TerrainType.Plain;

            public Placement(string name, int x, int y, float size, float yaw, float depth,
                TerrainType surface = TerrainType.Plain)
            {
                Model = Folder + name;
                X = x;
                Y = y;
                Size = size;
                Yaw = yaw;
                Depth = depth;
                Surface = surface;
            }
        }

        // Border art is seated just beyond the playable field. In-field trees
        // replace existing woodland slots. Water details are flat and passable.
        public static Placement[] Layout(MapKind region)
        {
            const TerrainType wood = TerrainType.Forest, water = TerrainType.Water, cliff = TerrainType.Cliff;
            switch (region)
            {
                case MapKind.Valley:
                    return new[] {
                        new Placement("cartoon-cherry-blossom-tree",0,16,6.6f,20,.28f),
                        new Placement("cartoon-cherry-blossom-tree",0,19,4.8f,103,.2f),
                        new Placement("cartoon-cherry-blossom-tree",84,31,5.1f,35,.22f),
                        new Placement("cartoon-cherry-blossom-tree",84,34,7,170,.32f),
                        new Placement("cartoon-cherry-blossom-tree",20,13,4.2f,-25,.1f,wood),
                        new Placement("cartoon-cherry-blossom-tree",64,13,4.3f,57,.1f,wood),
                        new Placement("cartoon-cherry-blossom-tree",36,32,4.6f,90,.12f,wood),
                        new Placement("cartoon-cherry-blossom-tree",48,32,4.3f,160,.12f,wood)
                    };
                case MapKind.Ridge:
                    return new[] {
                        new Placement("great-wall-section",14,50,19,90,1.2f),
                        new Placement("great-wall-section",70,0,19,270,1.2f),
                        new Placement("cartoon-pine-tree",27,18,5.3f,40,.65f,cliff),
                        new Placement("cartoon-pine-tree",57,32,4.8f,105,.6f,cliff),
                        new Placement("cartoon-pine-tree",36,32,4.3f,10,.18f,wood),
                        new Placement("cartoon-pine-tree",48,32,4.1f,40,.12f,wood)
                    };
                case MapKind.River:
                    return new[] {
                        new Placement("wooden-sampan-boat",27,50,4.6f,-22,.35f),
                        new Placement("wooden-sampan-boat",57,0,4.7f,144,.37f),
                        new Placement("cartoon-willow-tree",20,13,4.3f,20,.18f,wood),
                        new Placement("cartoon-willow-tree",64,13,4.5f,170,.18f,wood),
                        new Placement("cattail-reeds-clump",24,18,1.15f,58,.36f,water),
                        new Placement("cattail-reeds-clump",60,18,1.2f,254,.4f,water),
                        new Placement("cattail-reeds-clump",30,31,1.1f,7,.4f,water),
                        new Placement("cattail-reeds-clump",54,31,1.3f,72,.4f,water)
                    };
                case MapKind.Plateau:
                    return new[] {
                        new Placement("rice-terrace-field-diorama",15,50,21,180,5.3f),
                        new Placement("rice-terrace-field-diorama",65,0,19,0,4.8f),
                        new Placement("cartoon-autumn-tree",20,13,4.3f,22,.2f,wood),
                        new Placement("cartoon-autumn-tree",64,13,4,101,.2f,wood),
                        new Placement("cartoon-autumn-tree",27,30,5.7f,300,.6f,cliff),
                        new Placement("cartoon-autumn-tree",57,18,5.1f,50,.55f,cliff)
                    };
                case MapKind.Oasis:
                    return new[] {
                        new Placement("low-poly-desert-oasis",9,50,18,190,1.8f),
                        new Placement("low-poly-desert-oasis",75,0,18,20,1.8f),
                        new Placement("desert-sandstone-rock",0,23,8,80,1.5f),
                        new Placement("desert-sandstone-rock",0,26,5,240,1),
                        new Placement("desert-sandstone-rock",84,21,5.5f,33,.95f),
                        new Placement("desert-sandstone-rock",84,25,9,60,1.7f)
                    };
                case MapKind.Islands:
                    return new[] {
                        new Placement("low-poly-island",27,0,12,16,1.25f),
                        new Placement("low-poly-island",57,50,15,198,1.45f),
                        new Placement("pink-water-lily",22,16,1.45f,32,.08f,water),
                        new Placement("pink-water-lily",62,16,1.15f,138,.07f,water),
                        new Placement("pink-water-lily",31,34,1.6f,235,.09f,water),
                        new Placement("pink-water-lily",53,34,1.3f,314,.08f,water)
                    };
                case MapKind.Forest:
                    return new[] {
                        new Placement("low-poly-forest-scene",33,0,24,0,3.6f),
                        new Placement("low-poly-forest-scene",55,50,21,180,3.1f),
                        new Placement("bamboo-grove-cluster",20,13,5.5f,44,.3f,wood),
                        new Placement("bamboo-grove-cluster",64,13,5.3f,229,.3f,wood),
                        new Placement("bamboo-grove-cluster",36,32,5.4f,16,.3f,wood),
                        new Placement("bamboo-grove-cluster",48,32,5.6f,163,.3f,wood),
                        new Placement("bamboo-grove-cluster",38,20,4.7f,7,.25f,wood)
                    };
                case MapKind.Bay:
                    return new[] {
                        new Placement("desert-rock-spire",34,50,13,189,2.9f),
                        new Placement("desert-rock-spire",50,50,11,202,2.6f),
                        new Placement("rocky-waterfall",42,50,19,180,2.1f),
                        new Placement("rocky-waterfall",42,0,18,0,2.1f),
                        new Placement("desert-rock-spire",35,0,10,52,2.3f),
                        new Placement("desert-rock-spire",49,0,12,28,2.6f)
                    };
                case MapKind.Luoyang:
                    return new[] {
                        new Placement("chinese-paifang-archway",42,0,13,0,.45f),
                        new Placement("chinese-paifang-archway",42,50,13,180,.45f),
                        new Placement("low-poly-pagoda",0,20,11,90,.42f),
                        new Placement("low-poly-pagoda",84,30,11,270,.42f)
                    };
                case MapKind.Changban:
                    return new[] {
                        new Placement("mountain-valley-landscape",63,50,30,180,6.8f),
                        new Placement("mountain-valley-landscape",21,0,28,0,6.3f),
                        new Placement("low-poly-maple-tree",20,13,4.4f,176,.12f,wood),
                        new Placement("low-poly-maple-tree",64,13,4.5f,55,.13f,wood),
                        new Placement("low-poly-maple-tree",0,32,5.3f,238,.24f),
                        new Placement("low-poly-maple-tree",84,32,4.8f,6,.23f)
                    };
                case MapKind.Guandu:
                    return new[] {
                        new Placement("grassy-hill-terrain",39,50,22,180,5),
                        new Placement("grassy-hill-terrain",45,0,24,0,5.5f),
                        new Placement("wheat-sheaf",0,17,2.3f,155,.18f),
                        new Placement("wheat-sheaf",0,18,1.85f,32,.16f),
                        new Placement("wheat-sheaf",84,32,2.4f,194,.18f),
                        new Placement("wheat-sheaf",84,33,2,47,.14f)
                    };
                case MapKind.Qishan:
                    return new[] {
                        new Placement("great-wall-of-china-diorama",26,0,20,0,3.8f),
                        new Placement("great-wall-of-china-diorama",58,50,20,180,3.8f),
                        new Placement("low-poly-snowy-pine-tree",27,16,6.1f,11,.65f,cliff),
                        new Placement("low-poly-snowy-pine-tree",57,34,5.8f,190,.6f,cliff),
                        new Placement("low-poly-snowy-pine-tree",36,32,4.8f,25,.3f,wood),
                        new Placement("low-poly-snowy-pine-tree",48,32,4.6f,242,.28f,wood)
                    };
                default: throw new ArgumentOutOfRangeException(nameof(region));
            }
        }

        // Resolve an authored interior anchor to the nearest compatible slot.
        // Ignore units and buildings so private information never changes placement.
        public static bool TryAnchor(FordMapSim map, in Placement p, long tick, out Vec2 point)
        {
            point = new Vec2(p.X,p.Y);
            if (p.Model==Folder+"wooden-sampan-boat")
            {
                // The river winds with the seed. Moor outside the board at the
                // nearest wet edge tile, never on a rock or on the marching road.
                for (int distance=0;distance<=6;distance++)
                for (int side=-1;side<=1;side+=2)
                {
                    int x=p.X+distance*side;
                    if (map.TerrainAt(x,p.Y,tick)!=TerrainType.Water) continue;
                    point=new Vec2(x,p.Y);
                    return true;
                }
                return false;
            }
            if (p.Border) return FordMapSim.IsValid(point) &&
                (p.X==0 || p.Y==0 || p.X==FordMapSim.Width-1 || p.Y==FordMapSim.Height-1);

            int best = int.MaxValue;
            for (int y=p.Y-7; y<=p.Y+7; y++)
            for (int x=p.X-7; x<=p.X+7; x++)
            {
                if (x<2 || y<2 || x>=FordMapSim.Width-2 || y>=FordMapSim.Height-2) continue;
                int cost = (x-p.X)*(x-p.X)+(y-p.Y)*(y-p.Y);
                if (cost>=best || map.TerrainAt(x,y,tick)!=p.Surface) continue;
                bool safe = true, bank = false;
                for (int j=y-1; j<=y+1; j++)
                for (int i=x-1; i<=x+1; i++)
                {
                    var t=map.TerrainAt(i,j,tick);
                    if (t==TerrainType.Bridge || t==TerrainType.Road || t==TerrainType.Ford) safe=false;
                    if (p.Surface==TerrainType.Cliff && t!=TerrainType.Cliff) safe=false;
                    if (t!=TerrainType.Water) bank=true;
                }
                if (!safe || (p.Surface==TerrainType.Water && !bank)) continue;
                point = new Vec2(x,y);
                best = cost;
            }
            return best!=int.MaxValue;
        }

        private readonly List<(GameObject Model, Vector3 Outward)> _rim =
            new List<(GameObject, Vector3)>();
        private readonly HashSet<int> _held = new HashSet<int>();
        private Camera _camera;
        internal Material OwnedVegetationMaterial;
        private void OnDestroy() { if(OwnedVegetationMaterial!=null) Destroy(OwnedVegetationMaterial); }
        private const int East = FordMapSim.Width-1, North = FordMapSim.Height-1;

        internal bool Occupied(int x,int y) => _held.Contains(y*FordMapSim.Width+x);

        private readonly Dictionary<string,GameObject> _prefabs = new Dictionary<string,GameObject>();

        // Reserve the same slots before drawing any random scenery. Resources.Load
        // stays behind exploration and camera culling, including for border art.
        internal void Plan(MapKind region, FordMapSim map, ArtCatalog catalog, long tick, EnvironmentPropPlacer plan)
        {
            if (catalog.Landmarks==null || catalog.Landmarks.Length==0) return;
            foreach (var item in Layout(region))
            {
                if (Array.IndexOf(catalog.Landmarks,item.Model)<0 || !TryAnchor(map,item,tick,out Vec2 at)) continue;
                if (!item.Border)
                {
                    int x=(int)at.X, y=(int)at.Y;
                    if (Occupied(x,y)) continue;
                    for (int j=y-1; j<=y+1; j++)
                    for (int i=x-1; i<=x+1; i++)
                        _held.Add(j*FordMapSim.Width+i);
                }

                string species=HanVegetation.Landmark(item.Model);
                if (species==null) plan.AddLandmark(item,at);
                else
                {
                    // New plant roots are already seated; old landscape sinking
                    // offsets would bury short reeds or the bottom of a tree.
                    var position=TerrainMeshBuilder.SimToWorld(map,at,tick);
                    if (item.Surface==TerrainType.Water) position.y=TerrainMeshBuilder.WaterY;
                    plan.AddVegetation(species,position,item.Yaw,item.Size,species=="Reed");
                }
            }
        }

        internal GameObject Create(MapKind region,FordMapSim map,long tick,Placement item,Vec2 at)
        {
            if (!_prefabs.TryGetValue(item.Model,out var prefab))
            {
                prefab=Resources.Load<GameObject>(item.Model);
                _prefabs.Add(item.Model,prefab);
                if (prefab==null) Debug.LogWarning("[Zhulu] Missing landmark " + item.Model);
            }
            if (prefab==null) return null;
            // Keep the fog anchor on the map even when its model lies outside.
            var anchor = new GameObject(region+"_"+prefab.name);
            anchor.transform.SetParent(transform,false);
            Vector3 pos=TerrainMeshBuilder.SimToWorld(map,at,tick);
            if (item.Surface==TerrainType.Water || map.TerrainAt(at.X,at.Y,tick)==TerrainType.Water)
                pos.y=TerrainMeshBuilder.WaterY;
            anchor.transform.position=pos;
            var model=Instantiate(prefab,pos,Quaternion.Euler(0,item.Yaw,0),anchor.transform);
            EnvironmentPropPlacer.NormalizeScale(model,item.Size);
            var parts=model.GetComponentsInChildren<Renderer>(true);
            if (parts.Length==0) return anchor;

            var bounds=parts[0].bounds;
            foreach (var part in parts)
            {
                bounds.Encapsulate(part.bounds);
                part.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Vector3 center=pos;
            if (item.Border)
            {
                Vector3 normal = item.X==0 ? Vector3.left : item.X==East ? Vector3.right :
                    item.Y==0 ? Vector3.back : Vector3.forward;
                center.x+=normal.x*bounds.extents.x;
                center.z+=normal.z*bounds.extents.z;
                if (item.Size>7)
                {
                    // A broad landscape can straddle a cliff and a valley.
                    // Rest its cut-away base on the lowest adjoining rim tile.
                    int span=(int)((normal.x==0 ? bounds.extents.x : bounds.extents.z) /
                        TerrainMeshBuilder.CellScale);
                    for(int i=-span;i<=span;i++)
                    {
                        var sample=new Vec2(at.X+(normal.x==0 ? i : 0),
                            at.Y+(normal.z==0 ? i : 0));
                        if (FordMapSim.IsValid(sample))
                            pos.y=Mathf.Min(pos.y,TerrainMeshBuilder.SimToWorld(map,sample,tick).y);
                    }
                }
                _rim.Add((model,normal));
            }
            model.transform.position += new Vector3(center.x-bounds.center.x,
                pos.y-item.Depth-bounds.min.y,center.z-bounds.center.z);
            return anchor;
        }

        // Avoid framing the camera from behind a large gate or mountain. The fog
        // parent still controls visibility of the whole landmark independently.
        private void LateUpdate()
        {
            if (_camera==null) _camera=Camera.main;
            if (_camera==null) return;
            Vector3 eye=_camera.transform.position;
            for (int i=_rim.Count-1;i>=0;i--)
            {
                var entry=_rim[i];
                if (entry.Model==null) { _rim.RemoveAt(i); continue; }
                var offset=eye-entry.Model.transform.parent.position;
                bool visible=offset.x*entry.Outward.x+offset.z*entry.Outward.z<=0;
                if (entry.Model.activeSelf!=visible) entry.Model.SetActive(visible);
            }
        }
    }
}
