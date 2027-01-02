using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Zhulu.Presentation
{
    // ZCM1 prototypes and ZCP1 per-tile placements share one streaming queue with
    // the terrain. The overview holds neither detailed meshes nor instance arrays.
    internal sealed partial class WorldArt
    {
        [StructLayout(LayoutKind.Sequential,Pack=4)]
        struct Vertex
        {
            public Vector3 Position,Normal;
            public Color32 Color;
        }

        sealed class Prototype
        {
            public string Key;
            public Vertex[] Vertices;
            public int[] Indices;
            public Bounds Bounds;
        }

        sealed class PropGroup
        {
            public string Pack,Key,Mid,Far;
            public Decoration[] Items;
            public int Priority;
            public float HeightMargin;

            // Sorted once by the background decoder, never during a pan.
            public void IndexPositions()
            {
                if(Items.Length<128) return;
                Array.Sort(Items,(a,b)=>a.Position.x.CompareTo(b.Position.x));
                foreach(var item in Items)
                    HeightMargin=Math.Max(HeightMargin,Math.Abs(item.Position.y)*WorldAtlasView.ProjectionSlope);
            }

            public int LowerBound(float x)
            {
                int lo=0,hi=Items.Length;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(Items[mid].Position.x<x)lo=mid+1;else hi=mid;
                }
                return lo;
            }
        }

        static readonly VertexAttributeDescriptor[] Layout={
            new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
            new VertexAttributeDescriptor(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
            new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4)
        };
        readonly Dictionary<string,Mesh> _campaignMeshes=new Dictionary<string,Mesh>();
        readonly Dictionary<Mesh,Bounds> _campaignBounds=new Dictionary<Mesh,Bounds>();
        readonly HashSet<string> _loadedPacks=new HashSet<string>();
        Material _roadPaint,_stonePaint,_groundPaint,_waterPaint;
        Material _ridgePaint,_timberPaint,_archPaint;
        // The rendering footprint is independent of placement, pathfinding
        // and save data. Fit the first avenue slab to the same scaled gate.
        internal const float KeepDisplayScale=Zhulu.Simulation.RealmState.KeepScale*.72f;
        MeshFilter _avenue;
        float _capitalX,_capitalY,_avenueLength;
        bool _avenueFitted;
        internal bool CapitalBuilt { get; private set; }
        internal bool AvenueVisible => _avenue!=null && _avenue.gameObject.activeSelf;

        // Flight and contact geometry carries vertex colours and no palette UVs.
        Material _combatPaint;
        internal Material CombatMaterial => _combatPaint!=null ? _combatPaint :
            (_combatPaint=CampaignPaint("交锋",0,0));
        public Material MaterialFor(Mesh m) => _campaignBounds.ContainsKey(m) ? _stonePaint : ModelMaterial;
        internal Bounds ModelBounds(Mesh m) => _campaignBounds.TryGetValue(m,out var b) ? b : m.bounds;

        public void SetCapital(bool built,float x,float y,float length)
        {
            if (!Campaign) return;
            if (built!=CapitalBuilt || x!=_capitalX || y!=_capitalY || length!=_avenueLength)
            {
                _sceneryValid=false;
                CapitalBuilt=built;
                _capitalX=x;_capitalY=y;_avenueLength=length;
                _avenueFitted=false;
                if (_avenue!=null) _avenue.gameObject.SetActive(false);
                _groundPaint.SetVector("_KeepFootprint",new Vector4(x,y,built?1:0,length));
                _roadPaint.SetVector("_KeepFootprint",new Vector4(x,y,built?1:0,0));
            }
        }

        Material CampaignPaint(string name,float mode,float strength)
        {
            var m=new Material(_shader){name=name,enableInstancing=true};
            _permanent.Add(m);
            m.SetFloat("_GroundDetail",mode);
            m.SetFloat("_LightAmount",strength);
            m.SetFloat("_Meadow",1);
            m.SetFloat("_DetailScale",1);
            m.SetFloat("_MapScale",_mapScale);
            m.SetTexture("_Soil",_grain);
            return m;
        }

        // One linear repeat tile for the entire settlement. Red stores leaf
        // relief, green stores pebble relief and blue masks the pebble pigment.
        static Color32[] MeadowPixels(int size)
        {
            var pixels=new Color32[size*size];
            for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(128,128,0,255);
            var rng=new System.Random(71219);
            int Index(int x,int y) => (y&(size-1))*size+(x&(size-1));
            for(int i=0;i<335;i++)
            {
                int x=rng.Next(size),y=rng.Next(size),lean=rng.Next(-7,8);
                for(int k=-1;k<=1;k++)
                {
                    int length=rng.Next(10,23);
                    for(int j=0;j<length;j++)
                    {
                        int u=x+(lean+k*8)*j/length+j*j/(length*4),v=y-j;
                        int width=5-4*j/length;
                        for(int t=0;t<width;t++)
                        {
                            pixels[Index(u+t+2,v+3)].r=88;
                            pixels[Index(u+t,v)].r=(byte)(121+95*j/length);
                        }
                    }
                }
            }
            for(int i=0;i<370;i++)
            {
                int x=rng.Next(size),y=rng.Next(size),r=rng.Next(2,7);
                for(int v=-r;v<=r;v++)
                for(int u=-r;u<=r;u++)
                {
                    int d=u*u+2*v*v+u*v;
                    if(d>r*r) continue;
                    ref var p=ref pixels[Index(x+u,y+v)];
                    p.g=(byte)(d*4>3*r*r ? 84 : 144+(v-u)*40/r);
                    p.b=144;
                }
            }
            return pixels;
        }

        // Periodic, low-contrast soil for the terrain only. Interpolate
        // across both seams so the three world-space samples blend smoothly.
        static Color32[] FieldPixels(bool road)
        {
            const int n=512;
            var pixels=new Color32[n*n];
            var random=new System.Random(5908);
            for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(128,128,0,255);
            void Layer(int step,int amplitude)
            {
                int side=n/step;
                var knots=new int[side*side];
                for(int i=0;i<knots.Length;i++) knots[i]=random.Next(-amplitude,amplitude+1);
                int Knot(int x,int y) => knots[(y%side)*side+x%side];
                float Smooth(int i)
                {
                    float t=(float)(i%step)/step;
                    return t*t*(3-2*t);
                }
                for(int y=0;y<n;y++)
                {
                    int v=y/step;
                    float f=Smooth(y);
                    for(int x=0;x<n;x++)
                    {
                        int u=x/step;
                        float t=Smooth(x);
                        float a=Knot(u,v)*(1-t)+Knot(u+1,v)*t;
                        float b=Knot(u,v+1)*(1-t)+Knot(u+1,v+1)*t;
                        ref var pixel=ref pixels[y*n+x];
                        pixel.r=(byte)(pixel.r+(int)Math.Round(a+(b-a)*f));
                    }
                }
            }
            Layer(16,41);
            Layer(8,23);
            Layer(2,13);
            if(road)
            {
                // The road material uses the red channel at two frequencies.
                // Small broken clusters of sunlit pebbles, with a darker lip.
                for(int i=0;i<520;i++)
                {
                    int x=random.Next(n),y=random.Next(n);
                    for(int j=0;j<1+i%3;j++)
                    {
                        int cx=x+random.Next(-6,7),cy=y+random.Next(-4,5);
                        int r=random.Next(1,4);
                        for(int v=-r;v<=r;v++)
                        for(int u=-r-1;u<=r+1;u++)
                        {
                            if(u*u+2*v*v+u*v>r*r+1)continue;
                            ref var p=ref pixels[((cy+v)&(n-1))*n+((cx+u)&(n-1))];
                            p.r=(byte)(v<0?72:175+u*6);
                        }
                    }
                }
            }
            else
            {
                // Broad, curved grass strokes use the pre-existing soil mark
                // channel, independent of the high-frequency meadow texture.
                for(int i=0;i<1180;i++)
                {
                    int x=random.Next(n),y=random.Next(n);
                    for(int j=0;j<3;j++)
                    {
                        int length=random.Next(5,13);
                        for(int k=0;k<length;k++)
                        {
                            int u=x+(j-1)*(2+k*8/length)+k*k/(length*2);
                            int v=y-k;
                            for(int t=0;t<4-k*3/length;t++)
                            {
                                int idx=((v+1)&511)*n+((u+t+1)&511);
                                pixels[idx].g=87;
                                pixels[(v&511)*n+((u+t)&511)].g=(byte)(147+k*70/length);
                            }
                        }
                    }
                }
            }
            return pixels;
        }

        // Four trapezoids extend the painted horizon behind the skirts.
        // The centre stays open, so these triangles produce no fragments in
        // an inland close-up and never enter terrain or input queries.
        static (Vector3[] Points,int[] Faces) Horizon(float width,float depth)
        {
            float margin=(width+depth)*4;
            var points=new Vector3[8];
            var faces=new int[24];
            for(int i=0;i<4;i++)
            {
                float x=(i==1 || i==2) ? width : 0;
                float y=i>=2 ? depth : 0;
                points[i]=new Vector3(x,-.22f,-y);
                points[i+4]=new Vector3(x+(x==0?-margin:margin),-.22f,-y+(y==0?margin:-margin));
                int j=(i+1)&3,k=i*6;
                faces[k]=i;faces[k+1]=i+4;faces[k+2]=j;
                faces[k+3]=j;faces[k+4]=i+4;faces[k+5]=j+4;
            }
            return (points,faces);
        }

        // Split the visible area outside the map into at most four rectangles.
        // Top/bottom own the corners. Side panels stop at the actual coast.
        static (float X,float Y,float Width,float Depth) WindowBand(int side,float left,float top,
            float right,float bottom,float width,float depth)
        {
            // Include the projection of the floor at -.22 and subpixel rounding.
            left-=2;top-=2;right+=2;bottom+=2;
            if(side==0) bottom=Math.Min(bottom,0);
            else if(side==1) top=Math.Max(top,depth);
            else
            {
                top=Math.Max(top,0);
                bottom=Math.Min(bottom,depth);
                if(side==2)right=Math.Min(right,0);
                else left=Math.Max(left,width);
            }
            return right>left && bottom>top ? (left,top,right-left,bottom-top) : default;
        }

        void PrepareCampaign()
        {
            // The single overview is baked from the same Blender geometry. Keep
            // it readable while the detailed chunks are still on the worker.
            var data=Resources.Load<TextAsset>(Folder+"CampaignOverview");
            if (data==null) throw new FileNotFoundException("CampaignOverview");
            Texture2D tex;
            try
            {
                tex=new Texture2D(2,2,TextureFormat.RGB24,true,false)
                    {name="万里山河全图",anisoLevel=4,mipMapBias=-.35f,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};
                _permanent.Add(tex);
                if(!ImageConversion.LoadImage(tex,data.bytes,true)) throw new InvalidDataException(tex.name);
                _land.SetTexture("_BaseMap",tex);
                _land.SetFloat("_GroundDetail",0);
                _land.SetFloat("_LightAmount",0);
                _land.SetFloat("_QSurface",1);
#if UNITY_STANDALONE_OSX
                PrepareWindowSky(tex);
#else
                var paint=CampaignPaint("远山与云海",0,0);
                paint.SetFloat("_QSurface",5);
                paint.SetTexture("_BaseMap",tex);
                var ring=Horizon(4*Width,4*Depth);
                var normals=new Vector3[ring.Points.Length];
                for(int i=0;i<normals.Length;i++) normals[i]=Vector3.up;
                Place(_root,Build("山河远景",ring.Points,normals,null,ring.Faces,_permanent),paint);
#endif
            }
            finally { Resources.UnloadAsset(data); }
            // Keep point-sampled palette colours on buildable sites while giving
            // their roofs and timber the same lighting and grain as the capital.
            ModelMaterial.SetFloat("_QSurface",4);
            ModelMaterial.SetFloat("_GroundDetail",4);
            ModelMaterial.SetTexture("_Soil",_grain);
            _roadPaint=CampaignPaint("官道车辙",4,.7f);
            _roadPaint.SetFloat("_QSurface",3);
            _groundPaint=CampaignPaint("山河地表",3,.65f);
            _groundPaint.SetFloat("_QSurface",2);
            _groundPaint.SetTexture("_BaseMap",tex);
            Texture2D Soil(bool road)
            {
                var field=new Texture2D(512,512,TextureFormat.RGBA32,true,true)
                    {name=road?"土路":"草甸", filterMode=FilterMode.Trilinear,anisoLevel=4,
                     mipMapBias=-.28f,wrapMode=TextureWrapMode.Repeat};
                _permanent.Add(field);
                field.SetPixels32(FieldPixels(road));
                field.Apply(true,true);
                return field;
            }
            var soil=Soil(false);
            _groundPaint.SetTexture("_Soil",soil);
            _roadPaint.SetTexture("_Soil",Soil(true));
            const int side=512;
            var meadow=new Texture2D(side,side,TextureFormat.RGBA32,true,true)
                {name="平原与河滩",filterMode=FilterMode.Trilinear,anisoLevel=8,mipMapBias=-.35f,wrapMode=TextureWrapMode.Repeat};
            _permanent.Add(meadow);
            meadow.SetPixels32(MeadowPixels(side));
            meadow.Apply(true,true);
            _groundPaint.SetTexture("_GroundAtlas",meadow);
            _stonePaint=CampaignPaint("王城与山林",4,1);
            _stonePaint.SetFloat("_QSurface",4);
            Material Surface(string label,float kind)
            {
                var paint=CampaignPaint(label,4,1);
                paint.SetFloat("_QSurface",4);
                paint.SetFloat("_SurfaceKind",kind);
                paint.SetTexture("_Soil",soil);
                return paint;
            }
            _ridgePaint=Surface("山岩层理",1);
            _timberPaint=Surface("木桥板纹",2);
            _archPaint=Surface("拱桥石材",3);
            _waterPaint=CampaignPaint("江河",0,0);
            _waterPaint.SetFloat("_Water",1);
            _waterPaint.SetFloat("_Meadow",0);
            _waterPaint.SetTexture("_BaseMap",tex);
            _detailMaterial.SetFloat("_GroundDetail",4);
            _detailMaterial.SetTexture("_Soil",_grain);
            _detailMaterial.SetFloat("_DetailScale",1);
            _detailMaterial.SetFloat("_LightAmount",.45f);
        }

#if UNITY_STANDALONE_OSX
        // The Mac player reuses a frozen camera frame between map updates.
        // Composite the coastline in texture space on that same frame. A sky
        // renderer submitted to the scene could be culled on a Metal resize.
        Material _skyPaint;

        void PrepareWindowSky(Texture overview)
        {
            var shader=Resources.Load<Shader>("ZhuluWorld/WindowHorizon");
            if(shader==null || !shader.isSupported)throw new InvalidOperationException("全图云海材质不可用");
            _skyPaint=new Material(shader){name="远山与云海"};
            _permanent.Add(_skyPaint);
            _skyPaint.SetTexture("_BaseMap",overview);
            _skyPaint.SetTexture("_Soil",_grain);
            _skyPaint.SetFloat("_MapScale",_mapScale);
        }

        internal Material WindowSky(Rect frame,AtlasBearing bearing)
        {
            if(_skyPaint==null) return null;
            var center=bearing.Inverse(frame.center);
            var half=bearing.Span(frame.width,frame.height)*.5f;
            bool visible=false;
            for(int i=0;i<4 && !visible;i++)
                visible=WindowBand(i,center.x-half.x,center.y-half.y,
                    center.x+half.x,center.y+half.y,4*Width,4*Depth).Width>0;
            if(!visible) return null;
            var origin=bearing.Inverse(frame.center-Vector2.up*(.22f*WorldAtlasView.ProjectionSlope));
            _skyPaint.SetVector("_SkyOrigin",new Vector4(origin.x,origin.y,0,0));
            _skyPaint.SetVector("_SkySteps",new Vector4(bearing.Cos*frame.width,-bearing.Sin*frame.width,
                bearing.Sin*frame.height,bearing.Cos*frame.height));
            return _skyPaint;
        }
#endif

        // A sequential position, normal and sRGB colour is directly uploadable.
        // Unpack off the render thread including all index validation.
        static Prototype[] DecodeModels(byte[] data)
        {
            using var r=Open(data,"ZCM1");
            int count=r.ReadUInt16();
            if(count<1 || count>128 || !BitConverter.IsLittleEndian || Marshal.SizeOf<Vertex>()!=28)
                throw new InvalidDataException("模型数据布局不符");
            var group=new Prototype[count];
            for(int i=0;i<count;i++)
            {
                string id=ReadName(r);
                int n=r.ReadInt32(),m=r.ReadInt32();
                if(n<=0 || n>1000000 || m<=0 || m>1100000 || m%3!=0)
                    throw new InvalidDataException(id);
                var verts=MemoryMarshal.Cast<byte,Vertex>(r.ReadBytes(n*28).AsSpan()).ToArray();
                var indices=MemoryMarshal.Cast<byte,int>(r.ReadBytes(m*4).AsSpan()).ToArray();
                if(verts.Length!=n || indices.Length!=m) throw new EndOfStreamException(id);
                foreach(int k in indices) if((uint)k>=n) throw new InvalidDataException(id);
                // Picking, nameplates and contact shadows need the same extents
                // even after Android discards the CPU copy of the vertex buffer.
                var bounds=new Bounds(verts[0].Position,Vector3.zero);
                foreach(var vertex in verts) bounds.Encapsulate(vertex.Position);
                group[i]=new Prototype{Key=id,Vertices=verts,Indices=indices,Bounds=bounds};
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("模型包长度不符");
            return group;
        }

        static Mesh Upload(Prototype item,bool readable)
        {
            var m=new Mesh {name=item.Key,indexFormat=item.Vertices.Length>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            try
            {
                m.SetVertexBufferParams(item.Vertices.Length,Layout);
                m.SetVertexBufferData(item.Vertices,0,0,item.Vertices.Length);
                m.SetIndices(item.Indices,MeshTopology.Triangles,0,false);
                m.bounds=item.Bounds;
                m.UploadMeshData(!readable);
                return m;
            }
            catch { Object.Destroy(m);throw; }
        }

        // A single compact pack covers every building, even across tile seams.
        // Keep detailed prototypes in CPU memory only until their first GPU upload.
        readonly Dictionary<string,Mesh> _silhouettes=new Dictionary<string,Mesh>();
        readonly Dictionary<string,Prototype> _buildingSource=new Dictionary<string,Prototype>();
        readonly Dictionary<string,string> _lowKeys=new Dictionary<string,string>();
        Prototype _nextBuilding;

        Mesh BuildingMesh(string id,float size)
        {
            if(!_silhouettes.TryGetValue(id,out var far))
            {
                if(!_loadedPacks.Contains("@Village") && _wanted.Add("@Village"))
                    Enqueue(new Job("@Village"),true);
                if(!_missing.Contains(Folder+"CampaignModel_Village")) return null;
            }
            string close=null;
            if(far!=null)
            {
                var bounds=_campaignBounds[far].size;
                float span=id=="base" ? bounds.x : Mathf.Max(bounds.x,Mathf.Max(bounds.y,bounds.z));
                float pixels=span*size*_scale;
                if(pixels<(id=="base"?58f:20f))
                {
                    if(!_lowKeys.TryGetValue(id,out var key)) _lowKeys[id]=key=id+"Low";
                    return CampaignMesh("Distant",key) ?? far;
                }
                // Opening framing fits all three deposits. A keep at that
                // distance still has room to show its doors and timberwork.
                if(pixels<(id=="base"?68f:44f)) return far;
                // Avoid allocating keys per instance. A failed or missing close
                // mesh keeps the ordinary building available at every zoom.
                if(pixels>=(id=="base"?116f:72f))
                    close=id switch {
                        "base"=>"baseClose", "Village"=>"VillageClose", "Farm"=>"FarmClose",
                        "Market"=>"MarketClose", "Infirmary"=>"InfirmaryClose",
                        "Barracks"=>"BarracksClose", "Beacon"=>"BeaconClose", _=>null
                    };
            }
            if(close!=null)
            {
                if(_campaignMeshes.TryGetValue(close,out var detail)) return detail;
                if(_buildingSource.TryGetValue(close,out var pending))
                {
                    if(_nextBuilding==null) _nextBuilding=pending;
                    return _campaignMeshes.TryGetValue(id,out var ready) ? ready : far;
                }
            }
            if(_campaignMeshes.TryGetValue(id,out var near)) return near;
            if(!_loadedPacks.Contains("@base"))
            {
                if(_wanted.Add("@base")) Enqueue(new Job("@base"),true);
            }
            else if(_nextBuilding==null) _buildingSource.TryGetValue(id,out _nextBuilding);
            return far;
        }

        bool UploadBuilding()
        {
            var item=_nextBuilding;
            _nextBuilding=null;
            _buildingSource.Remove(item.Key);
            try
            {
                var mesh=Upload(item,false);
                // Rendering keys are tier-specific. Picking and QA use the plot identity.
                if(item.Key.EndsWith("Close",StringComparison.Ordinal))
                    mesh.name=item.Key.Substring(0,item.Key.Length-5);
                _campaignMeshes.Add(item.Key,mesh);
                _campaignBounds.Add(mesh,item.Bounds);
            }
            catch(Exception e)
            {
                Debug.LogWarning("保留远景建筑 "+item.Key+" · "+e.Message);
            }
            return true;
        }

        Vertex[] _avenueSource;
        void UploadModels(string pack,Prototype[] items)
        {
            if (_loadedPacks.Contains(pack)) return;
            if(pack=="@base")
            {
                foreach(var item in items) _buildingSource[item.Key]=item;
                _loadedPacks.Add(pack);
                return;
            }
            var added=new List<Mesh>();
            try
            {
                foreach(var item in items)
                {
                    bool avenue=item.Key=="Avenue";
                    var mesh=Upload(item,avenue);
                    added.Add(mesh);
                    if(pack=="@Village") _silhouettes.Add(item.Key.Substring(0,item.Key.Length-3),mesh);
                    else _campaignMeshes.Add(item.Key,mesh);
                    _campaignBounds.Add(mesh,item.Bounds);
                    if(avenue) _avenueSource=item.Vertices;
                }
                _sceneryValid=false;
                _loadedPacks.Add(pack);
            }
            catch
            {
                foreach(var m in added)
                {
                    if(pack=="@Village") _silhouettes.Clear();
                    else _campaignMeshes.Remove(m.name);
                    _campaignBounds.Remove(m);Object.Destroy(m);
                }
                throw;
            }
        }

        void ReleaseCampaignModels(bool closing)
        {
            _nextBuilding=null;
            _buildingSource.Clear();
            if(closing)
            {
                foreach(var mesh in _silhouettes.Values) Object.Destroy(mesh);
                _silhouettes.Clear();
            }
            if (_avenue!=null)
            {
                _avenue.gameObject.SetActive(false);
                Object.Destroy(_avenue.gameObject);
                _avenue=null;
            }
            foreach(var mesh in _campaignMeshes.Values) Object.Destroy(mesh);
            _sceneryValid=false; _sceneryLand=null;
            _campaignMeshes.Clear();_campaignBounds.Clear();_loadedPacks.Clear();
            if(_silhouettes.Count>0)
            {
                _loadedPacks.Add("@Village");
                foreach(var mesh in _silhouettes.Values) _campaignBounds.Add(mesh,mesh.bounds);
            }
            _avenueSource=null;_avenueFitted=false;
        }

        Mesh CampaignMesh(string pack,string key)
        {
            if (_campaignMeshes.TryGetValue(key,out var mesh)) return mesh;
            string id="@"+pack;
            if (!_loadedPacks.Contains(id) && _wanted.Add(id)) Enqueue(new Job(id));
            return null;
        }

        static void DecodeCampaignTile(Relief relief,int tile,byte[] props,byte[] ground,Zhulu.Simulation.Plains plains)
        {
            if (ground.Length!=FineRow*(FineY+1)*3) throw new InvalidDataException("地表颜色长度不符");
            if(plains!=null)
            {
                int ox=tile%4*FineX,oy=tile/4*FineY;
                for(int y=-1;y<=FineY+1;y++)for(int x=-1;x<=FineX+1;x++)
                {
                    int i=(y+1)*HaloRow+x+1;
                    int delta=plains.Delta(ox+x,oy+y);
                    relief.Bed[i]=(short)(relief.Bed[i]+delta);
                    // The spring bake already uses the final land height and slope.
                    if(plains.RoadCoverage!=null||(uint)x>FineX||(uint)y>FineY||delta==0)continue;
                    int c=(y*FineRow+x)*3;
                    float a=Math.Min(1,Math.Abs(delta)/512f);
                    for(int k=0;k<3;k++)ground[c+k]=(byte)(ground[c+k]*(1-a)+(k==0?141:k==1?177:89)*a);
                }
                foreach(var part in relief.Parts)
                {
                    if(part.Name.StartsWith("水面",StringComparison.Ordinal)||part.Name.StartsWith("驿道",StringComparison.Ordinal))continue;
                    for(int i=0;i<part.Vertices.Length;i++)
                    {
                        var p=part.Vertices[i];p.y+=plains.OffsetAt(p.x,-p.z);part.Vertices[i]=p;
                    }
                }
            }
            relief.Ground=ground;
            SculptLand(relief,tile,plains?.RoadCoverage);
            using var input=Open(props,"ZCP1");
            if (input.ReadByte()!=tile) throw new InvalidDataException("景物分区不符");
            int groups=input.ReadUInt16(),bridges=input.ReadUInt16();
            if (groups>128 || bridges>256) throw new InvalidDataException("景物组数超限");
            relief.Groups=new PropGroup[groups];
            for(int i=0;i<groups;i++)
            {
                string pack=ReadName(input),key=ReadName(input);
                int n=input.ReadInt32();
                if(n<1 || n>50000) throw new InvalidDataException(key);
                int priority=pack=="Bridges"?0:pack=="Ridges"?1:pack=="Canopy"?2:
                    key.StartsWith("Field",StringComparison.Ordinal)?3:4;
                var g=relief.Groups[i]=new PropGroup{Pack=pack,Key=key,Mid=key+"Mid",Far=key+"Far",
                    Priority=priority,Items=new Decoration[n]};
                for(int j=0;j<n;j++)
                    g.Items[j]=new Decoration{
                        Id=key,Position=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle()),
                        Yaw=input.ReadSingle(),Scale=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle())
                    };
            }
            if(plains!=null)foreach(var group in relief.Groups)
            {
                if(group.Priority==0)continue;
                for(int j=0;j<group.Items.Length;j++)
                {
                    var item=group.Items[j];
                    float shift=plains.OffsetAt(item.Position.x,-item.Position.z);
                    item.Position.y+=shift;
                    if(group.Priority==2)item.Scale.y*=.86f;
                    if(item.Id.StartsWith("Boulder",StringComparison.Ordinal))item.Scale.y*=.79f;
                    if(group.Priority==1&&!item.Id.StartsWith("Boulder",StringComparison.Ordinal)&&
                       (plains.RoadCoverage==null ? shift<-.125f : !plains.HasCrest(item.Position.x,-item.Position.z)))
                        item.Scale=Vector3.zero;
                    group.Items[j]=item;
                }
            }
            foreach(var group in relief.Groups) group.IndexPositions();
            if(bridges>0) ReadDecks(input,bridges,tile,relief);
            if(input.BaseStream.Position!=input.BaseStream.Length) throw new InvalidDataException("景物包长度不符");
        }

        // Turn measured centre lines into narrow walkable strips; the rails
        // and submerged pilings must never be mistaken for a deck.
        static void ReadDecks(BinaryReader input,int bridges,int tile,Relief relief)
        {
            var verts=new List<Vector3>();
            var tris=new List<ushort>();
            for(int i=0;i<bridges;i++)
            {
                int n=input.ReadUInt16();
                if(n<2 || n>512 || verts.Count+2*n>65535) throw new InvalidDataException("桥面采样不符");
                var line=new Vector3[n];var widths=new float[n];
                for(int j=0;j<n;j++)
                {
                    float x=input.ReadSingle(),y=input.ReadSingle(),h=input.ReadSingle();
                    widths[j]=input.ReadSingle();
                    line[j]=new Vector3(x,h,-y);
                }
                for(int j=0;j<n;j++)
                {
                    var dir=line[Math.Min(j+1,n-1)]-line[Math.Max(j-1,0)];
                    float r=widths[j]/Math.Max(.0001f,(float)Math.Sqrt(dir.x*dir.x+dir.z*dir.z));
                    var side=new Vector3(dir.z*r,0,-dir.x*r);
                    int k=verts.Count;
                    verts.Add(line[j]-side);verts.Add(line[j]+side);
                    if(j==0) continue;
                    tris.Add((ushort)(k-2));tris.Add((ushort)(k-1));tris.Add((ushort)k);
                    tris.Add((ushort)k);tris.Add((ushort)(k-1));tris.Add((ushort)(k+1));
                }
            }
            var deck=relief.Decks=new RoadSurface(verts.ToArray(),tris.Count/3,tile%4*600,tile/4*400,12.5f);
            for(int i=0;i<tris.Count;i+=3) deck.Add(i/3,tris[i],tris[i+1],tris[i+2]);
        }

        void ReadCampaignTile(int id,Relief relief)
        {
            var tile=new Tile {Stamp=_clock,Relief=relief};
            try
            {
                tile.Root=new GameObject("山河分区 "+id){layer=_root.gameObject.layer};
                tile.Root.SetActive(false);
                tile.Root.transform.SetParent(_root,false);
                foreach(var patch in relief.Patches)
                {
                    var mesh=Build(patch.Name,patch.Vertices,patch.Normals,null,
                        patch.Faces,tile.Assets,null,patch.Colors);
                    Place(tile.Root.transform,mesh,_groundPaint);
                }
                relief.Patches=null;
                UploadPart(tile,_waterPaint);
                _tiles[id]=tile;
                _resident++;
            }
            catch { tile.Release(); throw; }
        }

        void DrawAvenue()
        {
            if(_avenue!=null) _avenue.gameObject.SetActive(false);
            if(!CapitalBuilt || _avenueLength<12 ||
                !_view.Overlaps(new Rect(_capitalX-6,_capitalY-8,12,_avenueLength+12))) return;
            var mesh=CampaignMesh("Avenue","Avenue");
            if(mesh==null) return;
            if(!_avenueFitted)
            {
                // Do not fit to an overview sample while a neighbouring tile loads.
                for(int i=0;i<TileCount;i++)
                {
                    var box=new Rect(i%4*Width,i/4*Depth,Width,Depth);
                    if(box.Overlaps(new Rect(_capitalX-3,_capitalY+4,6,_avenueLength-4)) &&
                        (_tiles[i]==null || !_tiles[i].Root.activeSelf)) return;
                }
                var v=new Vertex[_avenueSource.Length];
                Array.Copy(_avenueSource,v,v.Length);
                for(int j=0;j<v.Length;j++)
                {
                    var p=v[j].Position;
                    p.x*=KeepDisplayScale;
                    p.z=-Mathf.LerpUnclamped(9.45f*KeepDisplayScale,_avenueLength,(-p.z-9.45f)/(30.30f-9.45f));
                    float x=p.x+_capitalX,y=_capitalY-p.z;
                    int id=Cell(x,y);
                    p.y+=FloorAt(_tiles[id],x-id%4*Width,y-id/4*Depth);
                    v[j].Position=p;
                }
                mesh.SetVertexBufferData(v,0,0,v.Length);
                mesh.RecalculateBounds();
                _campaignBounds[mesh]=mesh.bounds;
                mesh.UploadMeshData(false);
                _avenueFitted=true;
                _roadPaint.SetVector("_KeepFootprint",new Vector4(_capitalX,_capitalY,1,_avenueLength));
            }
            if(_avenue==null) _avenue=Place(_root,mesh,_stonePaint).GetComponent<MeshFilter>();
            _avenue.transform.localPosition=new Vector3(_capitalX,0,-_capitalY);
            _avenue.gameObject.SetActive(true);
        }

        const int InstanceLimit=640;
        readonly byte[] _propPass=new byte[InstanceLimit];
        internal bool IsCanopy(int index)=>_propPass[index]==2;
        internal bool IsRock(int index)=>_propPass[index]==1;

        bool _sceneryValid;
        Rect _sceneryView;
        AtlasBearing _sceneryBearing;
        float _sceneryScale;
        int _sceneryTiles,_sceneryCleared;
        Zhulu.Simulation.RealmState _sceneryLand;
        internal bool SceneryReused { get; private set; }

        // A tree may be outside a legal building plot but project across its
        // entrance. Record only the visible gate faces. Changing the gate list
        // must invalidate cached crowns even if no scenery was cleared.
        readonly List<(float X,float Ground,float Foot,float Half)> _entrances=new();
        int _entranceCount;
        internal void ProtectEntrance(Vector3 point,float halfWidth)
        {
            if(_scale<5) return;
            var at=_bearing.Forward(new Vector2(point.x,-point.z));
            var entry=(at.x,at.y,at.y-point.y*WorldAtlasView.ProjectionSlope,halfWidth);
            if(_entranceCount==_entrances.Count)
            {
                _entrances.Add(entry);
                _sceneryValid=false;
            }
            else if(_entrances[_entranceCount]!=entry)
            {
                _entrances[_entranceCount]=entry;
                _sceneryValid=false;
            }
            _entranceCount++;
        }

        float EntranceScale(Vector2 at,float foot,Mesh mesh,Vector3 scale)
        {
            var b=ModelBounds(mesh);
            // Bound the whole yawed crown, including off-centre branches.
            float x=(Math.Abs(b.center.x)+b.extents.x)*scale.x;
            float z=(Math.Abs(b.center.z)+b.extents.z)*scale.z;
            float radius=Math.Max(.01f,(float)Math.Sqrt(x*x+z*z));
            float rise=radius+Math.Max(0,b.center.y+b.extents.y)*scale.y*WorldAtlasView.ProjectionSlope;
            float factor=1;
            foreach(var door in _entrances)
            {
                if(at.y<=door.Ground) continue;
                float roomX=Math.Abs(at.x-door.X)-door.Half-.12f;
                float roomY=foot-door.Foot-.12f;
                // Clearing either axis is enough. Retain the tree and its
                // original anchor for gathering and the clearance tool.
                factor=Math.Min(factor,Math.Max(roomX/radius,roomY/rise));
            }
            return Math.Max(.18f,factor);
        }

        // Retain every tree, its trunk location and its clearance identity.
        // Limit the tallest crowns near a starting deposit from every bearing.
        readonly List<Vector2> _nearbyDeposits=new List<Vector2>(6);
        void FindDeposits()
        {
            _nearbyDeposits.Clear();
            if(LandState==null) return;
            foreach(var power in LandState.Powers)
            {
                if(!power.Active || (uint)power.Capital>=(uint)LandState.Cells.Count) continue;
                var xy=LandState.Cells[power.Capital].ResourceXY;
                if(xy==null) continue;
                for(int i=0;i+1<xy.Length;i+=2)
                {
                    float x=xy[i],y=xy[i+1];
                    if(x>=_view.xMin-18 && x<=_view.xMax+18 && y>=_view.yMin-18 && y<=_view.yMax+18)
                        _nearbyDeposits.Add(new Vector2(x,y));
                }
            }
        }

        float CrownScale(float x,float y)
        {
            float nearest=100;
            foreach(var p in _nearbyDeposits)
            {
                float u=x-p.x,v=y-p.y;
                nearest=Math.Min(nearest,u*u+v*v);
            }
            return nearest>=100 ? 1 : Math.Max(.42f,((float)Math.Sqrt(nearest)-2f)*.125f);
        }

        void DrawCampaign()
        {
            SceneryReused=false;
            if (!Detailed) { _sceneryValid=false; return; }
            DrawAvenue();
            if(_entrances.Count>_entranceCount)
            {
                _entrances.RemoveRange(_entranceCount,_entrances.Count-_entranceCount);
                _sceneryValid=false;
            }
            int loaded=0;
            for(int j=0;j<_detailCount;j++)
            {
                int tile=_ordered[j];
                if(_tiles[tile]!=null && _tiles[tile].Root.activeSelf)loaded|=1<<tile;
            }
            int cleared=LandState?.ClearedProps?.Count??0;
            // Actors keep animating without re-projecting all static scenery.
            // ClearedProps is append-only within a realm. Loading a save
            // replaces LandState. Incomplete packs must re-declare demand.
            if(_sceneryValid && _sceneryView==_projectedView && _sceneryScale==_scale &&
               _sceneryBearing.Degrees==_bearing.Degrees && _sceneryTiles==loaded &&
               _sceneryBearing.Forward(Vector2.zero)==_bearing.Forward(Vector2.zero) &&
               _sceneryLand==LandState && _sceneryCleared==cleared)
            {
                _used=_activeProps;
                SceneryReused=true;
                return;
            }
            _sceneryView=_projectedView; _sceneryScale=_scale; _sceneryBearing=_bearing;
            _sceneryLand=LandState; _sceneryTiles=loaded; _sceneryCleared=cleared;
            _sceneryValid=true;
            FindDeposits();
            // Bridges are guaranteed a slot before distant scenery. Detail is
            // chosen by projected object size, never by whether a finger is down.
            for(int pass=0;pass<5 && _used<InstanceLimit;pass++)
            {
                if(pass==4 && _scale<6) break;
                for(int order=0;order<_detailCount && _used<InstanceLimit;order++)
                {
                    var tile=_tiles[_ordered[order]];
                    if(tile==null || !tile.Root.activeSelf) continue;
                    foreach(var group in tile.Relief.Groups)
                    {
                        if(group.Priority!=pass || _used>=InstanceLimit) continue;
                        DrawGroup(group);
                    }
                }
            }
        }

        internal Zhulu.Simulation.RealmState LandState;
        internal MeshFilter VisibleProp(int index)=>_props[index];

        void DrawGroup(PropGroup group)
        {
            int pass=group.Priority;
            // Props are pooled. A mesh change can also change its surface.
            var paint=pass==1 ? _ridgePaint : group.Key=="ArchBridge" ? _archPaint :
                pass==0 && group.Key.StartsWith("Bridge",StringComparison.Ordinal) ? _timberPaint : _stonePaint;
            bool ready=_campaignMeshes.TryGetValue(group.Key,out var full);
            _campaignMeshes.TryGetValue(group.Mid,out var middle);
            _campaignMeshes.TryGetValue(group.Far,out var far);
            float pad=pass==0 ? 74 : pass==1 ? 24 : pass==2 ? 8 : pass==3 ? 7 : 1.6f;
            float x0=_projectedView.xMin-pad,x1=_projectedView.xMax+pad;
            float y0=_projectedView.yMin-pad,y1=_projectedView.yMax+pad;
            bool ridge=pass==1 && !group.Key.StartsWith("Boulder",StringComparison.Ordinal);
            int first=0,end=group.Items.Length;
            if(end>=128)
            {
                // Inverse projection of the padded viewport including elevation.
                float extra=pad*(Math.Abs(_bearing.Cos)+Math.Abs(_bearing.Sin))
                           +group.HeightMargin*Math.Abs(_bearing.Sin)+.01f;
                first=group.LowerBound(_view.xMin-extra);
                end=group.LowerBound(_view.xMax+extra);
            }
            for(int j=first;j<end && _used<InstanceLimit;j++)
            {
                var d=group.Items[j];
                if(d.Scale.x<=0)continue;
                float x=d.Position.x,y=-d.Position.z;
                var planar=_bearing.Forward(new Vector2(x,y));
                if(planar.x<x0 || planar.x>x1) continue;
                float projected=planar.y-WorldAtlasView.ProjectionSlope*d.Position.y;
                if(projected<y0 || projected>y1) continue;
                if(pass==2 && _nearbyDeposits.Count>0) d.Scale*=CrownScale(x,y);
                float pixels=_scale*Mathf.Max(d.Scale.x,d.Scale.z);
                if(pass==4 && pixels<3.6f) continue;
                if(pass==4 && (group.Key is "Shingle" or "Foreshore" or "ShoalA" or "ShoalB")
                    && Zhulu.Simulation.RealmState.SparseStone(x,y)) continue;
                if((pass==2 || pass==4 || pass==1 && !ridge) && LandState?.RemovedAt(x,y)==true) continue;
                if(pass>0 && CapitalBuilt)
                {
                    float u=Math.Abs(x-_capitalX),v=y-_capitalY;
                    if((u<5.6f && v>=-4.8f && v<6.2f) || (u<2.1f && v>5 && v<_avenueLength)) continue;
                }
                if(!ready)
                {
                    _sceneryValid=false;
                    CampaignMesh(group.Pack,group.Key);
                    break;
                }
                Mesh mesh=full;
                if(far!=null && pixels<(ridge?2.4f:pass==3?3.4f:4.8f)) mesh=far;
                else if(middle!=null && pixels<(ridge?6.8f:pass==2?13f:16f)) mesh=middle;
                if(pass==2 && _entranceCount>0)
                    d.Scale*=EntranceScale(planar,projected,mesh,d.Scale);
                if(_used==_props.Count)
                    _props.Add(Place(_root,mesh,paint).GetComponent<MeshFilter>());
                _propPass[_used]=(byte)pass;
                var slot=_props[_used++];
                if(slot.sharedMesh!=mesh)
                {
                    slot.sharedMesh=mesh;
                    var renderer=slot.GetComponent<MeshRenderer>();
                    if(renderer.sharedMaterial!=paint) renderer.sharedMaterial=paint;
                }
                var t=slot.transform;
                if(t.localPosition!=d.Position)t.localPosition=d.Position;
                var rotation=Quaternion.Euler(0,d.Yaw,0);
                if(t.localRotation!=rotation)t.localRotation=rotation;
                if(t.localScale!=d.Scale)t.localScale=d.Scale;
                if(!slot.gameObject.activeSelf) slot.gameObject.SetActive(true);
            }
        }
    }
}
