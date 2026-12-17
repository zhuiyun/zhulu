using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    // Plan the random stream once, independent of the player's scouting route.
    // Only a visible slot owns an instance. The scene root owns all their lifetimes.
    public sealed class EnvironmentPropPlacer
    {
        private sealed class Slot
        {
            internal int Cell;
            internal Vector3 Position;
            internal float Yaw, Size, Distance;
            internal GameObject Prefab, Instance;
            internal HanScenery.Placement Landmark;
            internal string Name, Species;
            internal int Lod=1;
            internal bool GroundCover;
            internal bool Missing;
        }

        internal readonly GameObject Root = new GameObject("EnvironmentProps");
        private readonly List<Slot> _slots = new List<Slot>();
        private readonly List<Slot> _pending = new List<Slot>();
        private readonly HanScenery _scenery;
        private readonly FordMapSim _map;
        private readonly MapKind _region;
        private readonly long _tick;
        private readonly Material _vegetationMaterial;
        private int _next, _lastFrame = -1;

        private void Add(GameObject prefab,Vector3 pos,float yaw,float size,string name=null,
            HanScenery.Placement landmark=default)
        {
            Vec2 at=TerrainMeshBuilder.WorldToSim(pos);
            _slots.Add(new Slot {
                Cell=FordMapSim.IsValid(at) ? FordMapSim.Index(at) : -1,
                Position=pos, Yaw=yaw, Size=size, Prefab=prefab, Name=name, Landmark=landmark
            });
        }

        internal void AddLandmark(HanScenery.Placement item,Vec2 at) =>
            Add(null,TerrainMeshBuilder.SimToWorld(_map,at,_tick),item.Yaw,item.Size,landmark:item);

        internal void AddVegetation(string species,Vector3 pos,float yaw,float size,bool ground=false)
        {
            Add(null,pos,yaw,size);
            var slot=_slots[_slots.Count-1];
            slot.Species=species;
            slot.GroundCover=ground;
        }

        private bool ClearGround(int x,int y,int radius=1)
        {
            for (int j=y-radius;j<=y+radius;j++)
            for (int i=x-radius;i<=x+radius;i++)
                if (_map.TerrainAt(i,j,_tick) is TerrainType.Road or TerrainType.Bridge or TerrainType.Ford)
                    return false;
            return true;
        }

        private bool Bank(int x,int y)
        {
            for (int j=y-1;j<=y+1;j++)
            for (int i=x-1;i<=x+1;i++)
                if (_map.TerrainAt(i,j,_tick)==TerrainType.Water) return true;
            return false;
        }

        // Bridges are queued first because they also supply the visible road deck.
        internal EnvironmentPropPlacer(FordMapSim map, ArtCatalog catalog, uint seed, long tick,
            MapKind region = MapKind.Valley)
        {
            _map=map;
            _tick=tick;
            _region=region;
            if (catalog==null) return;
            _scenery=Root.AddComponent<HanScenery>();
            if (catalog.HanModelMaterial!=null)
            {
                _vegetationMaterial=new Material(catalog.HanModelMaterial) {name="植被风动"};
                _vegetationMaterial.SetVector("_VegetationWind",new Vector4(.025f,.75f,0,0));
                _scenery.OwnedVegetationMaterial=_vegetationMaterial;
            }
            var rng = new System.Random((int)(seed ^ 0x517CC1B7u));

            // 1. Place realistic stone arch bridges on the simulated river crossings
            if (catalog.StoneArchBridge != null)
            {
                foreach (int row in map.BridgeRows)
                {
                    foreach (int col in new[] { 27, 57 })
                    {
                        if (map.TerrainAt(col, row, tick) != TerrainType.Bridge) continue;
                        // The path between the parapets occupies only |z| < .15 in
                        // the source mesh. Its wider masonry base is not walkable.
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(col, row), tick, -0.8f);
                        Add(catalog.StoneArchBridge,pos,0,0,$"Bridge_{col}_{row}");
                    }
                }
            }

            _scenery.Plan(region,map,catalog,tick,this);

            // 2. Scatter forests, boulders and cliff outcrops with deterministic variation
            for (int y = 2; y < FordMapSim.Height - 2; y += 2)
            {
                for (int x = 2; x < FordMapSim.Width - 2; x += 2)
                {
                    if (_scenery.Occupied(x,y)) continue;
                    TerrainType t = map.TerrainAt(x, y, tick);
                    if (t == TerrainType.Forest && ClearGround(x,y,2) && rng.NextDouble() < 0.68)
                    {
                        string family=region is MapKind.Ridge or MapKind.Qishan ? "Pine" :
                            region==MapKind.Forest ? "Bamboo" : Bank(x,y) ? "Willow" : "Broadleaf";
                        int variant=rng.Next(3);
                        double ox = (rng.NextDouble() - 0.5) * .65;
                        double oy = (rng.NextDouble() - 0.5) * .65;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x + ox, y + oy), tick);
                        AddVegetation(family+(variant==0 ? "" : "_"+(variant+1)),pos,
                            (float)(rng.NextDouble()*360.0),(float)(4.2 + rng.NextDouble() * 2.6));
                    }
                    else if (t == TerrainType.Cliff && catalog.Cliffs != null && catalog.Cliffs.Length > 0 && rng.NextDouble() < 0.45)
                    {
                        var prefab = catalog.Cliffs[rng.Next(catalog.Cliffs.Length)];
                        if (prefab == null) continue;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x, y), tick, -0.4f);
                        Add(prefab,pos,(float)(rng.NextDouble()*360.0),(float)(5.5 + rng.NextDouble() * 3.0));
                    }
                    else if (t == TerrainType.Mud && catalog.Boulders != null && catalog.Boulders.Length > 0 && rng.NextDouble() < 0.14)
                    {
                        var prefab = catalog.Boulders[rng.Next(catalog.Boulders.Length)];
                        if (prefab == null) continue;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x, y), tick, -0.1f);
                        Add(prefab,pos,(float)(rng.NextDouble()*360.0),(float)(1.6 + rng.NextDouble() * 1.1));
                    }
                }
            }

            // A separate deterministic stream keeps tree locations stable when
            // ground cover changes. Decoration never changes simulation collision.
            var grass=new System.Random((int)(seed^0x349C7D2Bu));
            for (int y=2;y<FordMapSim.Height-2;y+=2)
            for (int x=2;x<FordMapSim.Width-2;x+=2)
            {
                var terrain=map.TerrainAt(x,y,tick);
                if (_scenery.Occupied(x,y) || !ClearGround(x,y) ||
                    terrain is not (TerrainType.Plain or TerrainType.Forest or TerrainType.Mud) || grass.NextDouble()>.46) continue;
                string family=Bank(x,y) ? "Reed" : terrain==TerrainType.Forest ?
                    (grass.Next(3)==0 ? "Shrub" : "Fern") :
                    new[] {"GrassShort","GrassTall","Meadow"}[grass.Next(3)];
                int variant=grass.Next(3);
                var at=new Vec2(x+(grass.NextDouble()-.5)*.65,y+(grass.NextDouble()-.5)*.65);
                float size=family=="Reed" ? 1.6f : family=="Shrub" ? 1.4f : .85f;
                AddVegetation(family+(variant==0 ? "" : "_"+(variant+1)),
                    TerrainMeshBuilder.SimToWorld(map,at,tick),(float)(grass.NextDouble()*360),
                    size*(float)(.8+grass.NextDouble()*.4),true);
            }

            // 3. Distant horizon mountain peaks framing the valley for epic scale
            if (catalog.MountainPeak != null &&
                region is MapKind.Ridge or MapKind.Plateau or MapKind.Changban or MapKind.Qishan)
            {
                Vector3[] peaks =
                {
                    new Vector3(-28f, -1f, 22f), new Vector3(-22f, -1f, 84f),
                    new Vector3(196f, -1f, 18f), new Vector3(192f, -1f, 86f),
                    new Vector3(84f, -2f, 128f), new Vector3(36f, -2f, 132f), new Vector3(132f, -2f, 130f)
                };
                for (int i = 0; i < peaks.Length; i++)
                {
                    Add(catalog.MountainPeak,peaks[i],i*53f,34f+(i%3)*10f,$"HorizonPeak_{i}");
                }
            }
        }

        // A new camera or fog snapshot supersedes the queue immediately. Keep
        // recently visible props for another six cells to absorb small pans.
        internal void Refresh(Color32[] fog,HashSet<int> occupied,Plane[] frustum,Camera camera=null)
        {
            _pending.Clear();
            _next=0;
            int trees=0,cover=0,close=0;
            if (camera!=null)
            {
                foreach (var s in _slots)
                    s.Distance=Vector3.Distance(camera.transform.position,s.Position);
                _slots.Sort((a,b)=>(a.Species==null ? -1 : a.Distance)
                    .CompareTo(b.Species==null ? -1 : b.Distance));
            }
            foreach (var s in _slots)
            {
                if (s.Missing) continue;
                bool known=s.Cell<0 || (fog[s.Cell].r!=0 && !occupied.Contains(s.Cell));
                // Clear entire plots including a plant's crown, not only its center.
                if (known && s.Species!=null && s.Cell>=0)
                {
                    int radius=s.GroundCover ? 1 : 2, x=s.Cell%FordMapSim.Width,y=s.Cell/FordMapSim.Width;
                    for (int j=y-radius;j<=y+radius;j++)
                    for (int i=x-radius;i<=x+radius;i++)
                        if (i>=0 && i<FordMapSim.Width && j>=0 && j<FordMapSim.Height &&
                            occupied.Contains(j*FordMapSim.Width+i)) known=false;
                }
                if (!known)
                {
                    if(s.Species!=null) Drop(s);
                    else if(s.Instance!=null) s.Instance.SetActive(false);
                    continue;
                }
                float margin=s.Size==0 ? 10f : s.Size;
                if (s.Instance!=null) margin+=6*TerrainMeshBuilder.CellScale;
                var box=new Bounds(s.Position,Vector3.one*(2*margin));
                float distance=camera==null ? 55 : s.Distance;
                bool budget=s.Species==null || (s.GroundCover ? cover<96 && distance<65 : trees<128);
                if (!budget || !GeometryUtility.TestPlanesAABB(frustum,box))
                {
                    Drop(s);
                    continue;
                }
                if (s.Species!=null)
                {
                    if (s.GroundCover) cover++; else trees++;
                    int lod=distance<28 && close<12 ? 0 : distance<68 ? 1 : 2;
                    if (lod==0) close++;
                    // Small camera movements should not constantly swap LOD resources.
                    if (s.Instance!=null && s.Lod==1 && distance>25 && distance<72) lod=1;
                    s.Lod=lod;
                    if (s.Instance!=null && s.Instance.GetComponent<HanVegetation>().Lod!=lod)
                        _pending.Add(s);
                }
                if (s.Instance==null) _pending.Add(s);
                else if (!s.Instance.activeSelf) s.Instance.SetActive(true);
            }
        }

        private static void Drop(Slot slot)
        {
            if (slot.Instance==null) return;
            slot.Instance.SetActive(false);
            Object.Destroy(slot.Instance);
            slot.Instance=null;
        }

        // SyncScene can run twice on the launch frame. Limit work across both
        // calls, and yield after a slow synchronous GLB load.
        internal void Pump(Material ink,int limit)
        {
            if (_next>=_pending.Count || _lastFrame==Time.frameCount) return;
            _lastFrame=Time.frameCount;
            double until=Time.realtimeSinceStartupAsDouble+.002;
            while (_next<_pending.Count && limit-->0)
            {
                var s=_pending[_next++];
                if (s.Species!=null)
                {
                    if (s.Instance==null)
                        s.Instance=HanVegetation.Create(s.Species,s.Lod,Root.transform,s.Position,s.Yaw,s.Size,_vegetationMaterial);
                    else s.Instance.GetComponent<HanVegetation>().SetLod(s.Lod);
                    s.Missing=s.Instance==null;
                }
                else if (s.Landmark.Model!=null)
                {
                    s.Instance=_scenery.Create(_region,_map,_tick,s.Landmark,TerrainMeshBuilder.WorldToSim(s.Position));
                    s.Missing=s.Instance==null;
                }
                else
                {
                    s.Instance=Object.Instantiate(s.Prefab,s.Position,Quaternion.Euler(0,s.Yaw,0),Root.transform);
                    if (s.Name!=null) s.Instance.name=s.Name;
                    if (s.Size==0) s.Instance.transform.localScale=new Vector3(10.1f,3.8f,18f);
                    else NormalizeScale(s.Instance,s.Size);
                }
                if (!s.Missing && s.Species==null) HanStyle.Paint(s.Instance,ink,Color.white,false);
                if (Time.realtimeSinceStartupAsDouble>=until) break;
            }
        }

        public static void NormalizeHeight(GameObject instance, float targetHeight)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            if (bounds.size.y <= 0.001f) return;
            float ratio = targetHeight / bounds.size.y;
            float feet = bounds.min.y - instance.transform.position.y;
            instance.transform.localScale *= ratio;
            instance.transform.position -= Vector3.up * (feet * ratio);
        }

        public static void NormalizeScale(GameObject instance, float targetMaxExtent)
        {
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            float maxDim = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (maxDim > 0.001f)
            {
                float scale = targetMaxExtent / maxDim;
                instance.transform.localScale *= scale;
                // Re-seat bottom of mesh onto ground plane
                Bounds scaled = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) scaled.Encapsulate(renderers[i].bounds);
                float lift = instance.transform.position.y - scaled.min.y;
                instance.transform.position += Vector3.up * lift;
            }
        }
    }

}
