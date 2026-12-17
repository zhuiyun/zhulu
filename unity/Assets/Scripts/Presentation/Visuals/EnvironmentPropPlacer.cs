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
            internal float Yaw, Size;
            internal GameObject Prefab, Instance;
            internal HanScenery.Placement Landmark;
            internal string Name;
            internal bool Missing;
        }

        internal readonly GameObject Root = new GameObject("EnvironmentProps");
        private readonly List<Slot> _slots = new List<Slot>();
        private readonly List<Slot> _pending = new List<Slot>();
        private readonly HanScenery _scenery;
        private readonly FordMapSim _map;
        private readonly MapKind _region;
        private readonly long _tick;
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

        // Bridges are queued first because they also supply the visible road deck.
        internal EnvironmentPropPlacer(FordMapSim map, ArtCatalog catalog, uint seed, long tick,
            MapKind region = MapKind.Valley)
        {
            _map=map;
            _tick=tick;
            _region=region;
            if (catalog==null) return;
            _scenery=Root.AddComponent<HanScenery>();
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
                    if (t == TerrainType.Forest && catalog.Trees != null && catalog.Trees.Length > 0 && rng.NextDouble() < 0.68)
                    {
                        var prefab = catalog.Trees[rng.Next(catalog.Trees.Length)];
                        if (prefab == null) continue;
                        double ox = (rng.NextDouble() - 0.5) * 1.4;
                        double oy = (rng.NextDouble() - 0.5) * 1.4;
                        Vector3 pos = TerrainMeshBuilder.SimToWorld(map, new Vec2(x + ox, y + oy), tick);
                        Add(prefab,pos,(float)(rng.NextDouble()*360.0),(float)(4.2 + rng.NextDouble() * 2.6));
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
        internal void Refresh(Color32[] fog,HashSet<int> occupied,Plane[] frustum)
        {
            _pending.Clear();
            _next=0;
            foreach (var s in _slots)
            {
                if (s.Missing) continue;
                bool known=s.Cell<0 || (fog[s.Cell].r!=0 && !occupied.Contains(s.Cell));
                if (!known)
                {
                    if (s.Instance!=null && s.Instance.activeSelf) s.Instance.SetActive(false);
                    continue;
                }
                float margin=s.Size==0 ? 10f : s.Size;
                if (s.Instance!=null) margin+=6*TerrainMeshBuilder.CellScale;
                var box=new Bounds(s.Position,Vector3.one*(2*margin));
                if (!GeometryUtility.TestPlanesAABB(frustum,box))
                {
                    if (s.Instance!=null)
                    {
                        s.Instance.SetActive(false);
                        Object.Destroy(s.Instance);
                        s.Instance=null;
                    }
                    continue;
                }
                if (s.Instance==null) _pending.Add(s);
                else if (!s.Instance.activeSelf) s.Instance.SetActive(true);
            }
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
                if (s.Landmark.Model!=null)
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
                if (!s.Missing) HanStyle.Paint(s.Instance,ink,Color.white,false);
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
