using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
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
        private const float Step=2.5f, Width=Columns*Step, Depth=Rows*Step;
        private const float HeightUnit=1f/256;
        private readonly Transform _root;
        private readonly Shader _shader;
        private readonly int _world;
        private readonly Texture2D _fog;
        private readonly Texture _groundAtlas;
        private Texture2D _grain;
        private Material _meadow;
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
        private Rect _view;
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
            public readonly short[] Heights=new short[Stride*(Rows+3)];
            public readonly float[] Surface=new float[FineRow*(FineY+1)];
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
            public readonly int TileId;
            public Job(int world,int tile)
            {
                TileId=tile; ModelId=null; Key=Folder+"Tile"+world+"_"+tile;
            }
            public Job(string id)
            {
                TileId=-1; ModelId=id; Key=Folder+"Model_"+id;
            }
        }

        // A completed request never retains a scene or a TextAsset. Closing the
        // atlas during IO is safe, including immediately reopening the same map.
        private sealed class Load
        {
            private static readonly Dictionary<string,Load> Active=new Dictionary<string,Load>();
            public readonly Job Job;
            public byte[] Bytes;
            public bool Ready;

            private Load(Job job) { Job=job; }

            public static Load Start(Job job)
            {
                if (Active.TryGetValue(job.Key,out var load)) return load;
                if (Active.Count>=RequestLimit) return null;
                load=new Load(job);
                Active.Add(job.Key,load);
                try { Resources.LoadAsync<TextAsset>(job.Key).completed+=load.Complete; }
                catch { Active.Remove(job.Key); throw; }
                return load;
            }

            private void Complete(AsyncOperation operation)
            {
                var source=((ResourceRequest)operation).asset as TextAsset;
                try { if (source!=null) Bytes=source.bytes; }
                finally
                {
                    Active.Remove(Job.Key);
                    Ready=true;
                    if (source!=null) Resources.UnloadAsset(source);
                }
            }
        }

        public float Scale { get; private set; }
        public Material ModelMaterial { get; private set; }
        public bool Detailed => _desired!=0;

        public WorldArt(int world,Transform root,ArtCatalog catalog,Texture2D fog,Zhulu.Simulation.Province home,float worldUnit=1)
        {
            _world=world; _home=home;
            _worldUnit=worldUnit;
            _root=root;
            _fog=fog;
            _groundAtlas=catalog!=null && catalog.TerrainMaterial!=null ? catalog.TerrainMaterial.GetTexture("_Atlas") : null;
            _shader=catalog!=null && catalog.WorldShader!=null
                ? catalog.WorldShader : Resources.Load<Shader>("ZhuluWorld/WorldMap");
            if (_shader==null || !_shader.isSupported)
                throw new InvalidOperationException("全境材质不可用");
            try { ReadOverview(); ReadRoads(); }
            catch { Dispose(); throw; }
        }

        public string SiteModel(int id) => (uint)id<_sites.Length ? _sites[id].Id : null;
        public float SiteYaw(int id) => (uint)id<_sites.Length ? _sites[id].Yaw : 0f;
        public float SiteScale(int id) => (uint)id<_sites.Length ? _sites[id].Size*_worldUnit : Scale;

        private static int Cell(float x,float y) =>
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
            foreach(var tile in _tiles)
            {
                if(tile==null) continue;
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
                float s=Mathf.Clamp((x-(id%4)*Width)/Step,0,Columns);
                float t=Mathf.Clamp((y-(id/4)*Depth)/Step,0,Rows);
                return FloorAt(_tiles[id],s*Step,t*Step);
            }
            if (x==(int)x && y==(int)y && _samples.TryGetValue((int)y*1200+(int)x,out float sample)) return sample;
            float gx=Mathf.Clamp(x/20,0,60), gy=Mathf.Clamp(y/20,0,40);
            int ix=Mathf.Min((int)gx,59), iy=Mathf.Min((int)gy,39);
            float tx=gx-ix, ty=gy-iy;
            return HeightUnit*Mathf.Lerp(Mathf.Lerp(_low[iy*61+ix],_low[iy*61+ix+1],tx),
                Mathf.Lerp(_low[(iy+1)*61+ix],_low[(iy+1)*61+ix+1],tx),ty);
        }

        // Order the 4 x 4 grid by distance to the actual viewport. The top edge
        // of a relief tile can project up to 38 units north of its footprint.
        public void BeginView(Rect view,float pixelsPerUnit)
        {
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
                if (!view.Overlaps(new Rect(x,y-40,Width,Depth+42))) continue;
                _visible|=1<<i;
                _distance[i]=(view.center-new Vector2(x+Width*.5f,y+Depth*.5f)).sqrMagnitude;
                int at=count++;
                while (at>0 && _distance[_ordered[at-1]]>_distance[i])
                {
                    _ordered[at]=_ordered[at-1];
                    at--;
                }
                _ordered[at]=i;
            }
            if (pixelsPerUnit>=1.20f && view.width<=650 && view.height<=430)
            {
                for (int j=0;j<Mathf.Min(TileLimit,count);j++)
                {
                    int id=_ordered[j];
                    _detailCount++;
                    _desired|=1<<id;
                    if (_tiles[id]==null) Enqueue(new Job(_world,id));
                    else _tiles[id].Stamp=_clock;
                }
            }
            for (int i=0;i<TileCount;i++)
            {
                bool fine=(_desired & (1<<i))!=0 && _tiles[i]!=null;
                if (_tiles[i]!=null) _tiles[i].Root.SetActive(fine);
                bool low=!fine && (_visible & (1<<i))!=0;
                if (low && _backdrop[i]==null)
                    _backdrop[i]=Place(_root,Ground(i,null,_permanent),_land);
                if (_backdrop[i]!=null) _backdrop[i].SetActive(low);
            }
        }

        // Player, candidate and strategic sites get first claim on the model budget.
        public Mesh MeshFor(string id)
        {
            if (!Detailed || string.IsNullOrEmpty(id)) return null;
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

        public void EndView()
        {
            // Scene props share a small reusable pool. No object is created for
            // a hidden decoration, and inactive filters don't pin evicted meshes.
            for (int order=0;order<TileCount && order<TileLimit;order++)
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
                    var point=WorldAtlasView.Project(new Vector2(prop.Position.x,-prop.Position.z),prop.Position.y);
                    if (!_view.Overlaps(new Rect(point.x-span,point.y-span,span*2,span*2))) continue;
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
            for (int i=_used;i<_props.Count;i++)
            {
                _props[i].gameObject.SetActive(false);
                _props[i].sharedMesh=null;
            }
            if (!Detailed && (_resident>0 || _models.Count>0)) TrimInactive();
        }

        private void Enqueue(Job job)
        {
            // A missing pack should not keep an otherwise idle view polling.
            if (!_missing.Contains(job.Key)) _queue.Add(job);
        }

        private void Schedule()
        {
            foreach (var job in _queue)
            {
                if (_pending.Count>=RequestLimit) break;
                bool loading=false;
                foreach (var request in _pending)
                    if (request.Job.Key==job.Key) { loading=true; break; }
                if (loading) continue;
                var next=Load.Start(job);
                if (next==null) break;
                _pending.Add(next);
            }
        }

        // Repaint calls this even for a stationary map. At most one finished
        // terrain or mesh is inflated and uploaded per frame. No idle redraws.
        public bool Pump()
        {
            if (_lastTick==Time.frameCount || (_pending.Count==0 && _queue.Count==0)) return false;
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
                    if (load.Bytes==null) throw new FileNotFoundException(job.Key);
                    if (job.TileId>=0) ReadTile(job.TileId,load.Bytes);
                    else ReadModel(job.ModelId,load.Bytes);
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
            var data=new MemoryStream(160*1024);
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
            paint.SetTexture("_FogTex",_fog);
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
            _meadow=new Material(_shader){name="林下草石"};
            _permanent.Add(_meadow);
            _meadow.SetTexture("_FogTex",_fog);
            _meadow.SetFloat("_Meadow",1);
            _meadow.SetFloat("_LightAmount",.45f);
            _land=Paint(input,"全境略图",.25f,_permanent);
            ModelMaterial=Paint(input,"全境设色",1f,_permanent,true);
            // A continuous water floor also covers relief exposed at the north
            // boundary and gaps while visible terrain chunks are being swapped.
            var sea=new Material(_shader){name="远海"};_permanent.Add(sea);
            sea.SetColor("_BaseColor",new Color(.12f,.48f,.57f));
            sea.SetTexture("_FogTex",_fog);sea.SetFloat("_LightAmount",0);sea.SetFloat("_Water",1);
            var plane=Build("全境水底",new[]{new Vector3(-60,-.16f,60),new Vector3(1260,-.16f,60),new Vector3(-60,-.16f,-860),new Vector3(1260,-.16f,-860)},
                new[]{Vector3.up,Vector3.up,Vector3.up,Vector3.up},new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one},new[]{0,1,2,2,1,3},_permanent,
                new[]{new Vector2(8,0),new Vector2(8,0),new Vector2(8,0),new Vector2(8,0)});
            Place(_root,plane,sea);
            int count=input.ReadUInt16();
            for(int i=0;i<count;i++)
            {
                int x=input.ReadUInt16(),y=input.ReadUInt16();
                _samples[y*1200+x]=input.ReadInt16()*HeightUnit;
            }
        }

        private static Mesh Build(string name,Vector3[] positions,Vector3[] normals,Vector2[] uv,int[] faces,List<Object> owner,Vector2[] depth=null)
        {
            var mesh=new Mesh {name=name};
            owner?.Add(mesh);
            mesh.vertices=positions;
            mesh.normals=normals;
            mesh.uv=uv;
            if(depth!=null) mesh.uv2=depth;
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

        private void ReadTile(int id,byte[] bytes)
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
            using var input=Open(bytes,"ZWT2");
            if (input.ReadByte()!=_world || input.ReadByte()!=id) throw new InvalidDataException("地形块序号错误");
            var tile=new Tile {Stamp=_clock,Props=new Decoration[input.ReadUInt16()]};
            try
            {
                for(int i=0;i<tile.Heights.Length;i++) tile.Heights[i]=input.ReadInt16();
                for(int i=0;i<tile.Props.Length;i++)
                {
                    tile.Props[i]=new Decoration {
                        Id=ReadName(input),
                        Position=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle()),
                        Yaw=input.ReadSingle(),
                        Scale=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle())
                    };
                }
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
                foreach(var prop in tile.Props) if(prop.Id=="Bridge" || prop.Id=="ArchBridge") tile.Bridges.Add(prop);
                var land=Paint(input,"山川与驿道",.29f,tile.Assets);
                var sea=Paint(input,"江海",0,tile.Assets);
                tile.Root=Place(_root,Ground(id,tile,tile.Assets),land);
                for(int i=0;i<tile.Props.Length;i++)
                {
                    var prop=tile.Props[i];
                    if(prop.Id is "Bridge" or "ArchBridge" or "Junk" or "Sampan") continue;
                    float x=prop.Position.x-id%4*Width,z=-prop.Position.z-id/4*Depth;
                    tile.Props[i].Position.y+=FloorAt(tile,x,z)-SampleGround(tile.Heights,x/Step,z/Step);
                }
                // Swap the backdrop and detail together at the next BeginView.
                tile.Root.SetActive(false);
                Place(tile.Root.transform,Water(id,tile,tile.Assets),sea);
                Roads(tile,id);
                BanksAndCliffs(tile,id);
                AddGroundCover(tile,id);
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

        // One small, static batch per resident tile. All cover is cosmetic and
        // excluded from the home clearing, resource approaches and water.
        private void AddGroundCover(Tile tile,int id)
        {
            float unit=Scale/_worldUnit;
            var rng=new System.Random(7021+id+_world*67);
            var verts=new List<Vector3>(8192);
            var colors=new List<Color32>(8192);
            float Rand() => (float)rng.NextDouble();
            var green=_world==1 ? new Color32(162,130,59,255) :
                _world==3 ? new Color32(44,116,82,255) : new Color32(76,116,52,255);
            var tip=_world==1 ? new Color32(243,206,119,255) : new Color32(180,204,85,255);
            void Fan(float x,float y,float size)
            {
                if (verts.Count>30000) return;
                float u=x-id%4*Width,v=y-id/4*Depth;
                if(u<0 || v<0 || u>=Width || v>=Depth) return;
                float h=FloorAt(tile,u,v);
                if(h<.13f) return;
                var offset=new Vector2(x-_home.X,y-_home.Y);
                if(offset.sqrMagnitude<unit*unit*100) return;
                var xy=_home.ResourceXY;
                if(xy!=null) for(int i=0;i+1<xy.Length;i+=2)
                {
                    var axis=new Vector2(xy[i]-_home.X,xy[i+1]-_home.Y);
                    float t=Mathf.Clamp01(Vector2.Dot(offset,axis)/Mathf.Max(.01f,axis.sqrMagnitude));
                    if((offset-axis*t).sqrMagnitude<unit*unit*2.25f) return;
                }
                var root=new Vector3(x,h-size*.08f,-y);
                var top=Color32.Lerp(green,tip,.45f+Rand()*.55f);
                for(int j=0;j<5;j++)
                {
                    float a=j*1.257f+Rand()*.35f;
                    var fwd=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var side=new Vector3(-fwd.z,0,fwd.x)*size*.15f;
                    var foot=root+fwd*size*.16f;
                    verts.Add(foot-side); verts.Add(foot+side);
                    verts.Add(root+fwd*size*(.39f+Rand()*.36f)+Vector3.up*size*(.6f+Rand()*.7f));
                    colors.Add(green);colors.Add(green);colors.Add(top);
                }
            }
            foreach(var prop in tile.Props)
            {
                if(prop.Id=="Bridge" || prop.Id=="ArchBridge" || prop.Id=="Junk" || prop.Id=="Sampan") continue;
                float phase=Rand()*6.28f;
                for(int j=0;j<5;j++)
                {
                    float a=phase+Rand()*2.7f;
                    float d=unit*(.8f+Rand()*2.7f);
                    Fan(prop.Position.x+Mathf.Cos(a)*d,-prop.Position.z+Mathf.Sin(a)*d,unit*(.27f+Rand()*.55f));
                }
            }
            if(verts.Count==0) return;
            var faces=new int[verts.Count];
            for(int i=0;i<faces.Length;i++) faces[i]=i;
            var mesh=new Mesh {name="草丛 "+id};
            tile.Assets.Add(mesh);
            mesh.SetVertices(verts);mesh.SetColors(colors);mesh.triangles=faces;
            mesh.RecalculateNormals();mesh.UploadMeshData(true);
            Place(tile.Root.transform,mesh,_meadow);
        }

        private static float SampleGround(short[] heights,float s,float t)
        {
            s=Mathf.Clamp(s,-1,Columns+1);t=Mathf.Clamp(t,-1,Rows+1);
            int x=Mathf.Min(Mathf.FloorToInt(s),Columns),y=Mathf.Min(Mathf.FloorToInt(t),Rows);
            int a=(y+1)*Stride+x+1;float u=s-x,v=t-y;
            return HeightUnit*Mathf.Lerp(Mathf.Lerp(heights[a],heights[a+1],u),Mathf.Lerp(heights[a+Stride],heights[a+Stride+1],u),v);
        }

        private Mesh Water(int id,Tile tile,List<Object> assets)
        {
            const int nx=Columns*2,ny=Rows*2,row=nx+1;
            var points=new Vector3[row*(ny+1)];var normals=new Vector3[points.Length];
            var uv=new Vector2[points.Length];var depth=new Vector2[points.Length];
            var faces=new int[nx*ny*6];int k=0;
            for(int y=0;y<=ny;y++) for(int x=0;x<=nx;x++)
            {
                int v=y*row+x;float s=x*.5f,t=y*.5f;
                float gx=id%4*Width+s*Step,gz=id/4*Depth+t*Step;
                float deep=Mathf.Clamp01(-tile.Surface[v]*1.6f);
                float swell=(Mathf.Sin(gx*.85f+gz*.45f)+Mathf.Sin(gz*1.63f-gx*.38f))*.027f*deep;
                points[v]=new Vector3(gx,swell,-gz);normals[v]=Vector3.up;
                uv[v]=new Vector2((16+x*1.6f)/416,1-(16+y*1.6f)/288);
                depth[v]=new Vector2(-tile.Surface[v],0);
                if(x==nx || y==ny) continue;
                if(tile.Surface[v]>.06f && tile.Surface[v+1]>.06f &&
                   tile.Surface[v+row]>.06f && tile.Surface[v+row+1]>.06f) continue;
                faces[k++]=v;faces[k++]=v+1;faces[k++]=v+row;
                faces[k++]=v+row;faces[k++]=v+1;faces[k++]=v+row+1;
            }
            Array.Resize(ref faces,k);
            return Build("水面 "+id,points,normals,uv,faces,assets,depth);
        }

        private Mesh Ground(int id,Tile tile,List<Object> assets)
        {
            bool fine=tile!=null;
            int nx=fine?Columns*2:Columns/8, ny=fine?Rows*2:Rows/8;
            int x0=id%4*nx,y0=id/4*ny;
            int row=nx+1,total=row*(ny+1),perimeter=2*(nx+ny);
            float spacing=fine?Step*.5f:Step*8;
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
                    h=tile.Surface[v]=Elevation(tile.Heights,id,x,y);
                    float dx=SampleGround(tile.Heights,x*.5f-1,y*.5f)-SampleGround(tile.Heights,x*.5f+1,y*.5f);
                    float dz=SampleGround(tile.Heights,x*.5f,y*.5f+1)-SampleGround(tile.Heights,x*.5f,y*.5f-1);
                    normals[v]=new Vector3(dx,Step*2,dz).normalized;
                    uv[v]=new Vector2((16+2*x)/512f,1-(16+2*y)/352f);
                }
                else
                {
                    h=_low[(y0+y)*61+x0+x]*HeightUnit;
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
            if(fine)
            {
                // Recalculate the interior normals on the final terraced relief.
                for(int y=1;y<ny;y++) for(int x=1;x<nx;x++)
                {
                    int v=y*row+x;
                    normals[v]=new Vector3(pts[v-1].y-pts[v+1].y,2*spacing,pts[v+row].y-pts[v-row].y).normalized;
                }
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
            _props.Clear();
            ModelMaterial=null;
        }
    }
}
