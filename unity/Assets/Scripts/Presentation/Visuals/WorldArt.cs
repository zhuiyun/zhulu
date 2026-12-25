using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Zhulu.Presentation
{
    /// <summary>
    /// A permanent lightweight overview, plus a bounded cache of independently
    /// compressed terrain patches and models. All Unity object work is main-thread.
    /// Only the current view can request content. Panning discards stale queue entries.
    /// </summary>
    internal sealed partial class WorldArt : IDisposable
    {
        private const string Folder = "ZhuluWorld/Stream/";
        private const int TileCount=16, TileLimit=6, ModelLimit=24, RequestLimit=2;
        private const int Columns=120, Rows=80, Stride=Columns+3;
        private readonly float _mapScale;
        private float Step => 2.5f*_mapScale;
        private float Width => Columns*Step;
        private float Depth => Rows*Step;
        private const float HeightUnit=1f/256;
        // Bridge ends and railings can overhang the patch that owns the mesh.
        private const float BridgeMargin=14f;
        private readonly Transform _root;
        private readonly Shader _shader;
        private readonly int _world;
        internal bool Campaign => _world==4 && _mapScale==2;
        private readonly Texture _groundAtlas;
        private Texture2D _grain;
        private Material _detailMaterial;
        private readonly float _worldUnit;
        private readonly Zhulu.Simulation.Province _home;
        internal int VisibleScenery => _used;
        private readonly Tile[] _tiles=new Tile[TileCount];
        private readonly GameObject[] _backdrop=new GameObject[TileCount];
        private readonly List<Object> _permanent=new List<Object>();
        private readonly Dictionary<int,float> _samples=new Dictionary<int,float>();
        private readonly Dictionary<string,Model> _models=new Dictionary<string,Model>();
        private readonly HashSet<string> _wanted=new HashSet<string>();
        private readonly HashSet<string> _missing=new HashSet<string>();
        private readonly List<MeshFilter> _props=new List<MeshFilter>();
        private readonly List<Load> _pending=new List<Load>(RequestLimit);
        private readonly List<Job> _queue=new List<Job>(TileLimit+ModelLimit);
        private readonly int[] _ordered=new int[TileCount];
        private readonly float[] _distance=new float[TileCount];
        private readonly short[] _low=new short[61*41];
        private Material _land;
        private Site[] _sites;
        private Rect _view, _projectedView;
        private AtlasBearing _bearing;
        private float _scale;
        private int _detailCount, _clock, _visible, _desired, _resident, _used;
        private int _lastTick=-1;

        private struct Site
        {
            public string Id;
            public float Yaw,Size;
        }

        private struct Decoration
        {
            public string Id;
            public Vector3 Position,Scale;
            public float Yaw;
        }

        private sealed class Tile
        {
            public int Stamp,DetailFaces;
            public GameObject Root;
            public readonly List<Object> Assets=new List<Object>(6);
            public Relief Relief;
            public Decoration[] Props;
            public readonly List<Decoration> Bridges=new List<Decoration>();
            public void Release()
            {
                if (Root!=null) { Root.SetActive(false); Object.Destroy(Root); }
                Free(Assets);
            }
        }

        private sealed class Model
        {
            public Mesh Mesh;
            public int Stamp;
        }

        private readonly struct Job
        {
            public readonly string Key,ModelId;
            public readonly int World,TileId;
            public Job(int world,int tile,bool campaign)
            {
                World=world; TileId=tile; ModelId=null; Key=Folder+(campaign?"CampaignProps":"Tile")+world+"_"+tile;
            }
            public Job(string id)
            {
                World=-1; TileId=-1; ModelId=id; Key=Folder+(id[0]=='@'?"CampaignModel_"+id.Substring(1):"Model_"+id);
            }
        }

        // A tile owns one slot through the paint request, the relief request
        // and decompression. Never share its mutable upload queue across views.
        // Neither the worker nor the callbacks retain the scene when it closes.
        private sealed class Load
        {
            private static readonly HashSet<string> Active=new HashSet<string>();
            public readonly Job Job;
            private readonly float _mapScale;
            public byte[] Bytes;
            private byte[] _ground;
            private Zhulu.Simulation.Plains _plains;
            public Task<Prototype[]> Batch;
            public Task<Relief> Decoded;
            public Exception Error;
            public bool Ready => Batch!=null ? Batch.IsCompleted : Decoded!=null ? Decoded.IsCompleted :
                Error!=null || (Job.TileId<0 && Bytes!=null);

            private Load(Job job,float scale) { Job=job; _mapScale=scale; }

            public static Load Start(Job job,float scale,Zhulu.Simulation.Plains plains)
            {
                lock (Active)
                    if (Active.Count>=RequestLimit || !Active.Add(job.Key)) return null;
                var load=new Load(job,scale){_plains=plains};
                try { Resources.LoadAsync<TextAsset>(job.Key).completed+=load.Complete; }
                catch (Exception error) { load.Error=error; load.Release(); }
                return load;
            }

            private void Release()
            {
                lock (Active) Active.Remove(Job.Key);
            }

            private void Complete(AsyncOperation operation)
            {
                try
                {
                    var source=((ResourceRequest)operation).asset as TextAsset;
                    if (source==null) throw new FileNotFoundException(Job.Key);
                    byte[] data;
                    try { data=source.bytes; }
                    finally { Resources.UnloadAsset(source); }
                    if (Job.TileId<0 && Job.ModelId[0]=='@')
                    {
                        Batch=Task.Run(() =>
                        {
                            try { return DecodeModels(data); }
                            catch (Exception error) { Error=error; return null; }
                            finally { Release(); }
                        });
                        return;
                    }
                    if (Job.TileId<0) Bytes=data;
                    else if (Bytes==null)
                    {
                        Bytes=data;
                        string key=Folder+(_mapScale==2?"CampaignGround":"Relief")+Job.World+"_"+Job.TileId;
                        Resources.LoadAsync<TextAsset>(key).completed+=Complete;
                        return;
                    }
                    else
                    {
                        if (_mapScale==2 && _ground==null)
                        {
                            _ground=data;
                            Resources.LoadAsync<TextAsset>(Folder+"Relief"+Job.World+"_"+Job.TileId).completed+=Complete;
                            return;
                        }
                        Decoded=Task.Run(() =>
                        {
                            try
                            {
                                var relief=DecodeRelief(data,Job.World,Job.TileId,_mapScale,_plains?.RoadCoverage!=null);
                                if (_ground!=null) DecodeCampaignTile(relief,Job.TileId,Bytes,_ground,_plains);
                                return relief;
                            }
                            catch (Exception error) { Error=error; return null; }
                            finally { Release(); }
                        });
                        return;
                    }
                }
                catch (Exception error) { Error=error; }
                Release();
            }
        }

        public float Scale { get; private set; }
        public Material ModelMaterial { get; private set; }
        public bool Detailed => _desired!=0;

        public WorldArt(int world,Transform root,ArtCatalog catalog,Texture2D fog,Zhulu.Simulation.Province home,float worldUnit=1,int worldWidth=1200)
        {
            _world=world; _home=home;
            _worldUnit=worldUnit;
            _mapScale=worldWidth/1200f;
            _root=root;

            _groundAtlas=catalog!=null && catalog.TerrainMaterial!=null ? catalog.TerrainMaterial.GetTexture("_Atlas") : null;
            _shader=catalog!=null && catalog.WorldShader!=null
                ? catalog.WorldShader : Resources.Load<Shader>("ZhuluWorld/WorldMap");
            if (_shader==null || !_shader.isSupported)
                throw new InvalidOperationException("全境材质不可用");
            try { ReadOverview(); }
            catch { Dispose(); throw; }
        }

        public string SiteModel(int id) => (uint)id<_sites.Length ? _sites[id].Id : null;
        public float SiteYaw(int id) => (uint)id<_sites.Length ? _sites[id].Yaw : 0f;
        public float SiteScale(int id) => (uint)id<_sites.Length ? _sites[id].Size*_worldUnit : Scale;

        private int Cell(float x,float y) =>
            Mathf.Clamp((int)(x/Width),0,3)+4*Mathf.Clamp((int)(y/Depth),0,3);

        public bool ReadyAt(float x,float y)
        {
            int id=Cell(x,y);
            return (_desired & (1<<id))!=0 && _tiles[id]!=null && _tiles[id].Root.activeSelf;
        }

        // Exact gather points are available even before their visible terrain arrives.
        // Fine terrain reproduces the same triangle diagonal as the buildability mask.
        public float Height(float x,float y,float fallback)
        {
            if (Campaign)
            {
                int id=Cell(x,y), col=id%4, row=id/4;
                float u=x-col*Width,v=y-row*Depth;
                float height=ReadyAt(x,y) ? FloorAt(_tiles[id],u,v) : OverviewHeight(x,y);
                if (!Detailed) return height;
                // Sample only the owner and active neighbours within reach. The
                // deck can arrive before the terrain under its far abutment.
                int x0=u<BridgeMargin && col>0 ? col-1 : col;
                int x1=u>Width-BridgeMargin && col<3 ? col+1 : col;
                int y0=v<BridgeMargin && row>0 ? row-1 : row;
                int y1=v>Depth-BridgeMargin && row<3 ? row+1 : row;
                for (int j=y0;j<=y1;j++)
                for (int i=x0;i<=x1;i++)
                {
                    int at=j*4+i;
                    if ((_desired & (1<<at))==0) continue;
                    var tile=_tiles[at];
                    if (tile?.Relief.Decks!=null && tile.Root.activeSelf)
                        height=tile.Relief.Decks.Sample(x,-y,height);
                }
                return height;
            }
            foreach(var tile in _tiles)
            {
                if(tile==null || !tile.Root.activeSelf) continue;
                foreach(var bridge in tile.Bridges)
                {
                    if(!_models.TryGetValue(bridge.Id,out var model)) continue;
                    var relative=Quaternion.Euler(0,-bridge.Yaw,0)*(new Vector3(x,0,-y)-new Vector3(bridge.Position.x,0,bridge.Position.z));
                    var bounds=model.Mesh.bounds;
                    if(Mathf.Abs(relative.x-bounds.center.x*bridge.Scale.x)<bounds.extents.x*bridge.Scale.x*.85f &&
                        Mathf.Abs(relative.z-bounds.center.z*bridge.Scale.z)<bounds.extents.z*bridge.Scale.z*.85f)
                        return Mathf.Max(.25f,bridge.Position.y+(bounds.center.y+bounds.extents.y*.45f)*bridge.Scale.y);
                }
            }
            if (ReadyAt(x,y))
            {
                int id=Cell(x,y);
                return FloorAt(_tiles[id],x-id%4*Width,y-id/4*Depth);
            }
            return OverviewHeight(x,y);
        }

        private float OverviewHeight(float x,float y)
        {
            // The overview and its resource samples remain in atlas units.
            x/=_mapScale; y/=_mapScale;
            if (x==(int)x && y==(int)y && _samples.TryGetValue((int)y*1200+(int)x,out float sample)) return sample;
            float gx=Mathf.Clamp(x/20,0,60), gy=Mathf.Clamp(y/20,0,40);
            int ix=Mathf.Min((int)gx,59), iy=Mathf.Min((int)gy,39);
            float tx=gx-ix, ty=gy-iy;
            return HeightUnit*Mathf.Lerp(Mathf.Lerp(_low[iy*61+ix],_low[iy*61+ix+1],tx),
                Mathf.Lerp(_low[(iy+1)*61+ix],_low[(iy+1)*61+ix+1],tx),ty);
        }

        // Order the 4 x 4 grid by distance to the actual viewport. The top edge
        // of the highest peaks projects over 42 units north of its footprint.
        public void BeginView(Rect screen,float pixelsPerUnit,AtlasBearing bearing)
        {
            _bearing=bearing;
            _projectedView=screen;
            var span=bearing.Span(screen.width,screen.height);
            var view=new Rect(bearing.Inverse(screen.center)-span*.5f,span);
#if UNITY_STANDALONE_OSX
            FitWindowBands(view);
#endif
            _queue.Clear();
            _wanted.Clear();
            _clock++;
            _view=view;
            _scale=pixelsPerUnit;
            _detailCount=_visible=_desired=_used=0;
            int count=0;
            for(int i=0;i<TileCount;i++)
            {
                float x=(i%4)*Width, y=(i/4)*Depth;
                var projected=bearing.Forward(new Vector2(x+Width*.5f,y+Depth*.5f));
                var bounds=bearing.Span(Width,Depth);
                // Separating axes of the rotated frustum and the tile. Expand
                // toward the terrain under elevated peaks, even facing south.
                bool visible=view.Overlaps(new Rect(x-48,y-48,Width+96,Depth+96)) &&
                    screen.Overlaps(new Rect(projected.x-bounds.x*.5f,projected.y-bounds.y*.5f-48,
                        bounds.x,bounds.y+50));
                if (visible) _visible|=1<<i;
                // At close range a bridge end can be the only visible part of a
                // neighbour. Allow two more units north for its projected height,
                // without displacing visible terrain or fetching overview detail.
                else if (!Campaign || pixelsPerUnit<WorldAtlasView.OverviewScale ||
                    !view.Overlaps(new Rect(x-BridgeMargin,y-BridgeMargin-2,
                        Width+2*BridgeMargin,Depth+2*BridgeMargin+2))) continue;
                bool centerTile=visible && view.center.x>=x && view.center.x<x+Width && view.center.y>=y && view.center.y<y+Depth;
                _distance[i]=centerTile ? -1f : visible ? (view.center-new Vector2(x+Width*.5f,y+Depth*.5f)).sqrMagnitude
                    : float.PositiveInfinity;
                int at=count++;
                while (at>0 && _distance[_ordered[at-1]]>_distance[i])
                {
                    _ordered[at]=_ordered[at-1];
                    at--;
                }
                _ordered[at]=i;
            }
            if (pixelsPerUnit>=WorldAtlasView.OverviewScale)
            {
                for (int j=0;j<Mathf.Min(TileLimit,count);j++)
                {
                    int id=_ordered[j];
                    _detailCount++;
                    _desired|=1<<id;
                    if (_tiles[id]==null) Enqueue(new Job(_world,id,Campaign),j==0);
                    else _tiles[id].Stamp=_clock;
                }
            }
            for (int i=0;i<TileCount;i++)
            {
                bool fine=(_desired & (1<<i))!=0 && _tiles[i]!=null &&
                    (!Campaign || !_tiles[i].Relief.WaitingForRoads);
                if (_tiles[i]!=null) _tiles[i].Root.SetActive(fine);
                bool low=!fine && (_visible & (1<<i))!=0;
                if (low && _backdrop[i]==null)
                    _backdrop[i]=Place(_root,Ground(i,null,_permanent),_land);
                if (_backdrop[i]!=null) _backdrop[i].SetActive(low);
            }
        }

        // Player, candidate and strategic sites get first claim on the model budget.
        readonly Dictionary<string,string> _lowKeys=new Dictionary<string,string>();
        Mesh StructureMesh(string id,string pack,string key,bool low)
        {
            if(!_lowKeys.TryGetValue(id,out string small)) _lowKeys[id]=small=id+"Low";
            var selected=low?CampaignMesh("Distant",small):CampaignMesh(pack,key);
            if(selected!=null) return selected;
            // Keep the previous level visible while the new pack streams.
            if(_campaignMeshes.TryGetValue(low?key:small,out var previous)) return previous;
            if(id=="base" && _campaignMeshes.TryGetValue(key=="base"?"baseFar":"base",out previous))
                return previous;
            return low && _missing.Contains(Folder+"CampaignModel_Distant")?CampaignMesh(pack,key):null;
        }

        public Mesh MeshFor(string id,float size=1)
        {
            if (!Detailed || string.IsNullOrEmpty(id)) return null;
            if (Campaign && id=="base")
            {
                // Keep the tiered palace, gate towers and roof details at close range.
                // While a zoom requests another bundle, keep the current silhouette on screen.
                float width=_scale*size*18.62f;
                bool near=width>=112f;
                return StructureMesh(id,near?"base":"Village",near?"base":"baseFar",width<58f);
            }
            if (Campaign && (id is "Village" or "Barracks" or "Farm" or "Market" or "Infirmary" or
                "Arsenal" or "Rampart" or "Pass" or "Beacon" or "Chevaux" or "Pitfall" or
                "City" or "Hamlet" or "Granary" or "Bazaar" or "Checkpoint" or "Stable" or
                "Mine" or "Lumber" or "Ferry" or "Harbor" or "Ruins" or "Mountain" or
                "Bandits" or "Stronghold" or "Pirates" or "Nomads" or "Refugees" or
                "Uprising" or "Revolt" or "Remnants"))
                return StructureMesh(id,"Village",id,_scale*size<9f);
            // Deposits are dynamic. Reuse the plant bundle without baking them into tile scatter.
            if (Campaign && (id=="Food" || id=="Wood" || id=="Ore")) return CampaignMesh("Herbs",id);
            bool first=!_wanted.Contains(id);
            if (first)
            {
                if (_wanted.Count>=ModelLimit) return null;
                _wanted.Add(id);
            }
            if (_models.TryGetValue(id,out var model))
            {
                model.Stamp=_clock;
                return model.Mesh;
            }
            if (first) Enqueue(new Job(id));
            return null;
        }

        int _activeProps;
        public void EndView()
        {
            if (Campaign) { DrawCampaign(); UpdateMeadow(); }
            // Scene props share a small reusable pool. No object is created for
            // a hidden decoration, and inactive filters don't pin evicted meshes.
            for (int order=0;!Campaign && order<TileCount && order<TileLimit;order++)
            {
                if (order>=_detailCount) break;
                int i=_ordered[order];
                if ((_desired & (1<<i))==0) break;
                if (_tiles[i]==null) continue;
                foreach (var prop in _tiles[i].Props)
                {
                    if (_used>=128) break;
                    float size=Mathf.Max(prop.Scale.x,prop.Scale.z);
                    float span=size*12;
                    bool bridge=prop.Id=="Bridge" || prop.Id=="ArchBridge";
                    if (!bridge && span*_scale<11) continue;
                    var point=_bearing.Forward(new Vector2(prop.Position.x,-prop.Position.z));
                    point.y-=WorldAtlasView.ProjectionSlope*prop.Position.y;
                    if (!_projectedView.Overlaps(new Rect(point.x-span,point.y-span,span*2,span*2))) continue;
                    var mesh=MeshFor(prop.Id);
                    if (mesh==null) continue;
                    var extent=mesh.bounds.size;
                    if (!bridge && Mathf.Max(extent.x*prop.Scale.x,extent.z*prop.Scale.z)*_scale<11) continue;
                    if (_used==_props.Count)
                        _props.Add(Place(_root,mesh,ModelMaterial).GetComponent<MeshFilter>());
                    var slot=_props[_used++];
                    slot.sharedMesh=mesh;
                    var t=slot.transform;
                    t.localPosition=prop.Position;
                    t.localRotation=Quaternion.Euler(0,prop.Yaw,0);
                    t.localScale=prop.Scale;
                    slot.gameObject.SetActive(true);
                }
            }
            for (int i=_used;i<_activeProps;i++)
            {
                _props[i].gameObject.SetActive(false);
                _props[i].sharedMesh=null;
            }
            _activeProps=_used;
            if (!Detailed) TrimInactive();
        }

        private void Enqueue(Job job,bool urgent=false)
        {
            // A missing pack should not keep an otherwise idle view polling.
            if (_missing.Contains(job.Key)) return;
            if (urgent) _queue.Insert(0,job);
            else _queue.Add(job);
        }

        private void Schedule(string completed=null)
        {
            foreach (var job in _queue)
            {
                if (_pending.Count>=RequestLimit) break;
                if (job.Key==completed) continue;
                bool loading=false;
                foreach (var request in _pending)
                    if (request.Job.Key==job.Key) { loading=true; break; }
                if (loading) continue;
                var next=Load.Start(job,_mapScale,LandState?.Landscape);
                if (next==null) break;
                _pending.Add(next);
            }
        }

        // Repaint calls this even for a stationary map. Upload terrain with its
        // water, then at most one more submesh on each available frame.
        public bool Pump()
        {
            if (_lastTick==Time.frameCount) return false;
            _lastTick=Time.frameCount;
            for (int i=0;i<_pending.Count;i++)
            {
                var load=_pending[i];
                if (!load.Ready) continue;
                _pending.RemoveAt(i--);
                Job job=load.Job;
                if (job.TileId>=0 ? (_desired & (1<<job.TileId))==0 : !_wanted.Contains(job.ModelId))
                    continue;
                try
                {
                    if (load.Error!=null) throw load.Error;
                    if (job.TileId>=0) ReadTile(job.TileId,load.Bytes,load.Decoded.GetAwaiter().GetResult());
                    else if (load.Batch!=null) UploadModels(job.ModelId,load.Batch.GetAwaiter().GetResult());
                    else ReadModel(job.ModelId,load.Bytes);
                    // Refill the freed slot immediately, especially on a slow
                    // frame. BeginView will rebuild demand on the next repaint.
                    Schedule(job.Key);
                    return true;
                }
                catch(Exception error)
                {
                    _missing.Add(job.Key);
                    _queue.RemoveAll(item=>item.Key==job.Key);
                    Debug.LogWarning("已保留全境缩略图 "+job.Key+" · "+error.Message);
                    break;
                }
            }
            Schedule();
            for (int i=0;i<_detailCount;i++)
            {
                var tile=_tiles[_ordered[i]];
                // _ordered[0.._detailCount) is the current demand. Keep pumping
                // staged tiles even while their overview is still on screen.
                if (tile==null || tile.Relief.Parts.Count==0) continue;
                try { UploadSurfaceBatch(tile); }
                catch(Exception error)
                {
                    // Keep the ground and water usable on a failed detail upload.
                    tile.Relief.Parts.Clear();
                    Debug.LogWarning("已保留地形和水面 "+_ordered[i]+" · "+error.Message);
                }
                return true;
            }
            return false;
        }

        private void DropTile(int id)
        {
            _tiles[id].Release();
            _tiles[id]=null;
            _resident--;
        }

        private bool DropOldestModel()
        {
            string remove=null;
            int oldest=int.MaxValue;
            foreach (var pair in _models)
                if (!_wanted.Contains(pair.Key) && pair.Value.Stamp<oldest)
                {
                    oldest=pair.Value.Stamp;
                    remove=pair.Key;
                }
            if (remove==null) return false;
            Object.Destroy(_models[remove].Mesh);
            _models.Remove(remove);
            return true;
        }

        private void TrimInactive()
        {
            for(int i=0;i<TileCount;i++)
                if (_tiles[i]!=null && (_desired & (1<<i))==0) DropTile(i);
            while (DropOldestModel()) { }
            ReleaseCampaignModels();
        }

        private static void Free(List<Object> assets)
        {
            for(int i=assets.Count-1;i>=0;i--)
                if (assets[i]!=null) Object.Destroy(assets[i]);
            assets.Clear();
        }

        private static BinaryReader Open(byte[] bytes,string signature)
        {
            using var packed=new MemoryStream(bytes,false);
            using var gzip=new GZipStream(packed,CompressionMode.Decompress);
            // Relief packets expand by roughly 1.5–1.7x. Reserve once to avoid
            // repeated large buffer copies during a fast pan.
            var data=new MemoryStream(Math.Max(160*1024,bytes.Length*2));
            gzip.CopyTo(data);
            data.Position=0;
            var input=new BinaryReader(data,Encoding.ASCII);
            if (Encoding.ASCII.GetString(input.ReadBytes(4))==signature) return input;
            input.Dispose();
            throw new InvalidDataException(signature);
        }

        private static string ReadName(BinaryReader input) =>
            Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));

        private Material Paint(BinaryReader input,string name,float light,List<Object> assets,bool palette=false)
        {
            int length=input.ReadInt32();
            if (length<=0 || length>1_000_000) throw new InvalidDataException(name);
            var tex=new Texture2D(2,2,TextureFormat.RGB24,!palette,false) {name=name};
            assets.Add(tex);
            if (!ImageConversion.LoadImage(tex,input.ReadBytes(length),true))
                throw new InvalidDataException(name);
            tex.filterMode=palette ? FilterMode.Point : FilterMode.Trilinear;
            tex.wrapMode=TextureWrapMode.Clamp;
            var paint=new Material(_shader) {name=name,enableInstancing=palette};
            assets.Add(paint);
            paint.SetTexture("_BaseMap",tex);
            paint.SetFloat("_MapScale",_mapScale);
            paint.SetFloat("_LightAmount",light);
            paint.SetFloat("_GroundDetail",!palette && light>0 ? (_groundAtlas!=null ? 1 : 2) : 0);
            if (!palette && light>0) paint.SetTexture("_Soil",_grain);
            paint.SetFloat("_Water",!palette && light==0 ? 1 : 0);
            paint.SetFloat("_DetailScale",1/_worldUnit);
            if(_groundAtlas!=null) paint.SetTexture("_GroundAtlas",_groundAtlas);
            return paint;
        }

        private void ReadOverview()
        {
            var id=Folder+"Overview"+_world;
            var source=Resources.Load<TextAsset>(id);
            if (source==null) throw new FileNotFoundException(id);
            byte[] bytes;
            try { bytes=source.bytes; }
            finally { Resources.UnloadAsset(source); }
            using var input=Open(bytes,"ZWO2");
            if (input.ReadByte()!=_world) throw new InvalidDataException(id);
            Scale=input.ReadSingle()*_worldUnit;
            _sites=new Site[input.ReadUInt16()];
            for(int i=0;i<_sites.Length;i++)
                _sites[i]=new Site {Id=ReadName(input),Yaw=input.ReadSingle(),Size=input.ReadSingle()};
            for(int i=0;i<_low.Length;i++) _low[i]=input.ReadInt16();
            _grain=BuildSoil();
            _detailMaterial=new Material(_shader){name="河岸、驿道与草石"};
            _permanent.Add(_detailMaterial);
            _detailMaterial.SetFloat("_MapScale",_mapScale);
            _detailMaterial.SetFloat("_Meadow",1);
            _detailMaterial.SetFloat("_LightAmount",.45f);
            _land=Paint(input,"全境略图",.25f,_permanent);
            ModelMaterial=Paint(input,"全境设色",1f,_permanent,true);
            if (Campaign) PrepareCampaign();
            // A continuous water floor also covers relief exposed at the north
            // boundary and gaps while visible terrain chunks are being swapped.
            var sea=new Material(_shader){name="远海"};_permanent.Add(sea);
            sea.SetColor("_BaseColor",new Color(.12f,.48f,.57f));
            sea.SetFloat("_LightAmount",0);sea.SetFloat("_Water",1);
            sea.SetFloat("_MapScale",_mapScale);
            float edge=Campaign ? 0 : 60*_mapScale, east=4*Width+edge, south=4*Depth+edge;
            var plane=Build("全境水底",new[]{new Vector3(-edge,-.16f,0),new Vector3(east,-.16f,0),new Vector3(-edge,-.16f,-south),new Vector3(east,-.16f,-south)},
                new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up},new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one},new[]{0,1,2,2,1,3},_permanent,
                new[]{new Vector2(8,0),new Vector2(8,0),new Vector2(8,0),new Vector2(8,0)});
            Place(_root,plane,sea);
            if(!Campaign)
            {
                // Keep northern border margin blended with inland terrain so close tilt never exposes blue sea.
                var northApron=new Material(_shader){name="北疆延展"};_permanent.Add(northApron);
                northApron.SetColor("_BaseColor",new Color32(150,174,126,255));
                northApron.SetFloat("_LightAmount",0);northApron.SetFloat("_Water",0);
                var apronMesh=Build("北疆延展面",new[]{new Vector3(-edge,-.12f,edge),new Vector3(east,-.12f,edge),new Vector3(-edge,-.12f,0),new Vector3(east,-.12f,0)},
                    new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up},new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one},new[]{0,1,2,2,1,3},_permanent);
                Place(_root,apronMesh,northApron);
            }
            int count=input.ReadUInt16();
            for(int i=0;i<count;i++)
            {
                int x=input.ReadUInt16(),y=input.ReadUInt16();
                _samples[y*1200+x]=input.ReadInt16()*HeightUnit;
            }
        }

        private static Mesh Build(string name,Vector3[] positions,Vector3[] normals,Vector2[] uv,int[] faces,List<Object> owner,Vector2[] depth=null,Color32[] colors=null)
        {
            var mesh=new Mesh {name=name};
            owner?.Add(mesh);
            mesh.vertices=positions;
            mesh.normals=normals;
            if(uv!=null) mesh.uv=uv;
            if(depth!=null) mesh.uv2=depth;
            if(colors!=null) mesh.colors32=colors;
            mesh.triangles=faces;
            mesh.UploadMeshData(true);
            return mesh;
        }

        private void ReadModel(string id,byte[] bytes)
        {
            if (_models.ContainsKey(id)) return;
            if (_models.Count>=ModelLimit && !DropOldestModel()) return;
            using var input=Open(bytes,"ZWM2");
            int units=input.ReadUInt16();
            if (units<=0 || ReadName(input)!=id) throw new InvalidDataException(id);
            int count=input.ReadUInt16(),corners=input.ReadUInt16()*3;
            if (corners>65535 || corners==0) throw new InvalidDataException(id);
            var points=new Vector3[count];
            for(int i=0;i<count;i++)
                points[i]=new Vector3(input.ReadInt16(),input.ReadInt16(),input.ReadInt16())/units;
            var vertices=new Vector3[corners];
            var normals=new Vector3[corners];
            var uv=new Vector2[corners];
            var triangles=new int[corners];
            for(int j=0;j<corners;j+=3)
            {
                var a=vertices[j]=points[input.ReadUInt16()];
                var b=vertices[j+1]=points[input.ReadUInt16()];
                var c=vertices[j+2]=points[input.ReadUInt16()];
                int tile=input.ReadUInt16();
                var normal=Vector3.Cross(b-a,c-a);
                float magnitude=normal.magnitude;
                if (magnitude>0) normal/=magnitude;
                normals[j]=normals[j+1]=normals[j+2]=normal;
                uv[j]=uv[j+1]=uv[j+2]=new Vector2((tile%64+.5f)/64,(tile/64+.5f)/64);
                triangles[j]=j;
                triangles[j+1]=j+1;
                triangles[j+2]=j+2;
            }
            _models.Add(id,new Model {Mesh=Build(id,vertices,normals,uv,triangles,null), Stamp=_clock});
        }

        private static GameObject Place(Transform root,Mesh mesh,Material material)
        {
            var go=new GameObject(mesh.name) {layer=root.gameObject.layer};
            go.transform.SetParent(root,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return go;
        }

        private void ReadTile(int id,byte[] bytes,Relief relief)
        {
            if (_tiles[id]!=null) return;
            if (_resident>=TileLimit)
            {
                int victim=-1;
                for(int i=0;i<TileCount;i++)
                    if (_tiles[i]!=null && (_desired & (1<<i))==0 &&
                        (victim<0 || _tiles[i].Stamp<_tiles[victim].Stamp)) victim=i;
                if (victim<0) return;
                DropTile(victim);
            }
            if (Campaign)
            {
                ReadCampaignTile(id,relief);
                return;
            }
            using var input=Open(bytes,"ZWT2");
            if (input.ReadByte()!=_world || input.ReadByte()!=id) throw new InvalidDataException("地形块序号错误");
            var tile=new Tile {Stamp=_clock,Relief=relief,Props=new Decoration[input.ReadUInt16()]};
            try
            {
                // Legacy ZWT2 paint packs include the superseded coarse heights.
                input.BaseStream.Seek(Stride*(Rows+3)*sizeof(short),SeekOrigin.Current);
                float clearingRadius=9*_mapScale;
                int count=0;
                for(int i=0;i<tile.Props.Length;i++)
                {
                    var prop=new Decoration {
                        Id=ReadName(input),
                        Position=new Vector3(input.ReadSingle()*_mapScale,input.ReadSingle(),input.ReadSingle()*_mapScale),
                        Yaw=input.ReadSingle(),
                        Scale=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle())
                    };
                    if (prop.Id is "Bridge" or "ArchBridge")
                    {
                        prop.Scale.x*=_mapScale;
                        prop.Scale.z*=_mapScale;
                        tile.Bridges.Add(prop);
                    }
                    else if (!(prop.Id is "Junk" or "Sampan"))
                    {
                        float x=prop.Position.x,y=-prop.Position.z;
                        // Match the Blender home clearing and the planted root depth.
                        if (_mapScale>1 && new Vector2(x-_home.X,y-_home.Y).sqrMagnitude<=clearingRadius*clearingRadius) continue;
                        prop.Position.y=FloorAt(tile,x-id%4*Width,y-id/4*Depth)-.045f*Mathf.Max(prop.Scale.x,prop.Scale.z);
                    }
                    tile.Props[count++]=prop;
                }
                if (count!=tile.Props.Length) Array.Resize(ref tile.Props,count);
                // Enlarge the canopy only where the original planting and
                // projected crown both clear the opening and its work lanes.
                for(int i=0;i<tile.Props.Length;i++)
                {
                    var prop=tile.Props[i];
                    if(!(prop.Id is "Pine" or "Maple" or "Bamboo" or "Willow" or "Peach")) continue;
                    var offset=new Vector2(prop.Position.x-_home.X,-prop.Position.z-_home.Y);
                    float unit=Scale/_worldUnit;
                    if(offset.sqrMagnitude>unit*unit*900) continue;
                    float clearance=offset.magnitude-unit*11.5f;
                    var xy=_home.ResourceXY;
                    if(xy!=null) for(int j=0;j+1<xy.Length;j+=2)
                    {
                        var axis=new Vector2(xy[j]-_home.X,xy[j+1]-_home.Y);
                        float t=Mathf.Clamp01(Vector2.Dot(axis,offset)/Mathf.Max(.01f,axis.sqrMagnitude));
                        clearance=Mathf.Min(clearance,(offset-axis*t).magnitude-3.6f*unit);
                    }
                    float radius=3.8f*Mathf.Max(prop.Scale.x,prop.Scale.z);
                    tile.Props[i].Scale*=Mathf.Clamp(clearance/Mathf.Max(.01f,radius),1,1.62f);
                }
                var land=Paint(input,"山川与驿道",.29f,tile.Assets);
                var sea=Paint(input,"江海",0,tile.Assets);
                tile.Root=Place(_root,Ground(id,tile,tile.Assets),land);
                // Swap the backdrop and detail together at the next BeginView.
                tile.Root.SetActive(false);
                UploadPart(tile,sea);
                _tiles[id]=tile;
                _resident++;
            }
            catch { tile.Release(); throw; }
        }

        // Packed repeatable variation, gravel and hand-shaped grass marks.
        // One mipmapped detail texture shared by all tiles, including the overview.
        private Texture2D BuildSoil()
        {
            const int n=256;
            var noise=new Texture2D(n,n,TextureFormat.RGBA32,true,true)
                {name="砂砾与草纹",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Repeat};
            _permanent.Add(noise);
            var rng=new System.Random(5908);
            var colors=new Color32[n*n];
            for(int i=0;i<colors.Length;i++)
                colors[i]=new Color32((byte)rng.Next(256),128,0,255);
            void Mark(int x,int y,byte tone,byte stone)
            {
                int i=(y&255)*n+(x&255);
                colors[i].g=tone;
                colors[i].b=stone;
            }
            for(int i=0;i<530;i++)
            {
                int x=rng.Next(n),y=rng.Next(n);
                if(i<160)
                {
                    int r=rng.Next(1,4);
                    for(int u=-r;u<=r;u++) for(int v=-r;v<=r;v++)
                        if(u*u+v*v*2<=r*r) Mark(x+u,y+v,(byte)(v<0?203:62),175);
                }
                else for(int blade=-1;blade<=1;blade++)
                {
                    int len=rng.Next(2,6);
                    for(int j=0;j<len;j++) Mark(x+blade*j/2,y-j,(byte)(j==0?47:184),0);
                }
            }
            noise.SetPixels32(colors);
            noise.Apply(true,true);
            return noise;
        }

        private Mesh Ground(int id,Tile tile,List<Object> assets)
        {
            bool fine=tile!=null;
            int nx=fine?FineX:Columns/8, ny=fine?FineY:Rows/8;
            int x0=id%4*nx,y0=id/4*ny;
            int row=fine?FineRow:nx+1,total=row*(ny+1),perimeter=2*(nx+ny);
            float spacing=fine?Pitch:Step*8;
            var bed=tile?.Relief.Bed;
            var pts=new Vector3[total+perimeter];
            var normals=new Vector3[pts.Length];
            var uv=new Vector2[pts.Length];
            var indices=new int[6*(nx*ny+perimeter)];
            int k=0;
            for(int y=0;y<=ny;y++)
            for(int x=0;x<=nx;x++)
            {
                int v=y*row+x;
                float h;
                if (fine)
                {
                    // The one-sample apron gives identical normals across tile boundaries.
                    int at=(y+1)*HaloRow+x+1;
                    h=bed[at]/512f;
                    float dx=(bed[at-1]-bed[at+1])/512f;
                    float dz=(bed[at+HaloRow]-bed[at-HaloRow])/512f;
                    normals[v]=new Vector3(dx,spacing*2,dz).normalized;
                    uv[v]=new Vector2((16+2*x)/512f,1-(16+2*y)/352f);
                }
                else
                {
                    h=_low[(y0+y)*61+x0+x]*HeightUnit;
                    if (Campaign) h=Mathf.Max(0,h);
                    uv[v]=new Vector2((x0+x)/60f,1-(y0+y)/40f);
                    normals[v]=Vector3.up;
                }
                pts[v]=new Vector3((x0+x)*spacing,h,-(y0+y)*spacing);
                if (x==nx || y==ny) continue;
                indices[k++]=v;
                indices[k++]=v+1;
                indices[k++]=v+row;
                indices[k++]=v+row;
                indices[k++]=v+1;
                indices[k++]=v+row+1;
            }
            // Thin edge skirts cover differences between coarse and fine tessellation.
            int Edge(int t)
            {
                if (t<nx) return t;
                t-=nx;
                if (t<ny) return t*row+nx;
                t-=ny;
                if (t<nx) return ny*row+nx-t;
                return (ny-(t-nx))*row;
            }
            for(int i=0;i<perimeter;i++)
            {
                int j=(i+1)%perimeter, a=Edge(i),b=Edge(j);
                int c=total+i,d=total+j;
                pts[c]=new Vector3(pts[a].x,-3,pts[a].z);
                uv[c]=uv[a];
                normals[c]=normals[a];
                indices[k++]=a;indices[k++]=b;indices[k++]=c;
                indices[k++]=c;indices[k++]=b;indices[k++]=d;
            }
            return Build((fine?"地形 ":"略图 ")+id,pts,normals,uv,indices,assets);
        }

        public void Dispose()
        {
            _pending.Clear();
            _queue.Clear();
            _desired=0;
            _wanted.Clear();
            TrimInactive();
            Free(_permanent);
            _activeProps=0;
            _props.Clear();
            ModelMaterial=null;
        }
    }
}
