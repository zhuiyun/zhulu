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
    /// The world map's render assets. The camera owner owns the scene objects.
    /// A world keeps only its own terrain and one shared mesh per prop type.
    /// </summary>
    internal sealed class WorldArt : IDisposable
    {
        private const string Path = "ZhuluWorld/";
        private const int Width = 481, HeightRows = 321;
        private const float Step = 2.5f;
        private readonly Dictionary<string,Mesh> _models = new Dictionary<string,Mesh>();
        private readonly List<Object> _owned = new List<Object>();
        private readonly float[] _height = new float[Width * HeightRows];
        private readonly Shader _shader;
        private Site[] _sites;
        private Decoration[] _decor;
        private float _lastScale = -1;

        private struct Decoration
        {
            public MeshRenderer Renderer;
            public float MinimumScale;
        }

        private struct Site
        {
            public string Id;
            public float Yaw, Size;
        }

        public float Scale { get; private set; }
        public Material ModelMaterial { get; private set; }

        public WorldArt(int world,Transform root,ArtCatalog catalog)
        {
            _shader = catalog != null && catalog.WorldShader != null ? catalog.WorldShader : Resources.Load<Shader>(Path + "WorldMap");
            if (_shader == null || !_shader.isSupported)
                throw new InvalidOperationException("全境材质不可用");
            try
            {
                for(int i=0;i<2;i++)
                    ReadModels(i,catalog != null && catalog.WorldModels?.Length > i ? catalog.WorldModels[i] : null);
                ReadTerrain(world,root,catalog != null && catalog.WorldTerrain?.Length > world ? catalog.WorldTerrain[world] : null);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public Mesh MeshFor(string id) => id != null && _models.TryGetValue(id,out var mesh) ? mesh : null;
        public string SiteModel(int cell) => (uint)cell < (uint)_sites.Length ? _sites[cell].Id : null;
        public float SiteYaw(int cell) => (uint)cell < (uint)_sites.Length ? _sites[cell].Yaw : 0f;
        public float SiteScale(int cell) => (uint)cell < (uint)_sites.Length ? _sites[cell].Size : Scale;

        // Small props are already represented in the hand-painted ground.
        // Avoid submitting their full-detail meshes at overview scale. Unity
        // frustum-culls the remaining scenery using the board camera.
        public void SetDetail(float pixelsPerUnit)
        {
            if (Mathf.Approximately(_lastScale,pixelsPerUnit)) return;
            _lastScale = pixelsPerUnit;
            foreach (var prop in _decor)
            {
                bool show = pixelsPerUnit >= prop.MinimumScale;
                if (prop.Renderer.enabled != show) prop.Renderer.enabled = show;
            }
        }

        // Same diagonal and triangle interpolation as the foundation mask in
        // pack_world_rules.py. x,y are board coordinates before camera projection.
        public float Height(float x,float y)
        {
            float s = Mathf.Clamp(x/Step,0,Width-1);
            float t = Mathf.Clamp(y/Step,0,HeightRows-1);
            int i = Mathf.Min((int)s,Width-2);
            int j = Mathf.Min((int)t,HeightRows-2);
            int a = j*Width+i;
            float u = s-i, v = t-j;
            return u+v <= 1
                ? _height[a]*(1-u-v)+_height[a+1]*u+_height[a+Width]*v
                : _height[a+Width+1]*(u+v-1)+_height[a+1]*(1-v)+_height[a+Width]*(1-u);
        }

        private T Own<T>(T value) where T : Object
        {
            _owned.Add(value);
            return value;
        }

        private static BinaryReader Open(TextAsset source,string id,string signature)
        {
            bool temporary = source == null;
            if (temporary) source = Resources.Load<TextAsset>(Path + id);
            if (source == null) throw new FileNotFoundException(Path+id);
            var bytes = source.bytes;
            if (temporary) Resources.UnloadAsset(source);
            // Inflate once. Face decoding then uses memory reads instead of
            // crossing into the decompressor for each vertex component.
            using var packed = new MemoryStream(bytes,false);
            using var gzip = new GZipStream(packed,CompressionMode.Decompress);
            var data = new MemoryStream(2 * 1024 * 1024);
            gzip.CopyTo(data);
            data.Position = 0;
            var reader = new BinaryReader(data,Encoding.ASCII);
            if (Encoding.ASCII.GetString(reader.ReadBytes(4)) == signature) return reader;
            reader.Dispose();
            throw new InvalidDataException(id);
        }

        private static string ReadName(BinaryReader input) =>
            Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));

        private Material Paint(BinaryReader input,string name,float light,bool palette=false)
        {
            int length = input.ReadInt32();
            if (length <= 0 || length > 1_000_000) throw new InvalidDataException(name);
            var tex = Own(new Texture2D(2,2,TextureFormat.RGB24,!palette,false) {name=name});
            if (!ImageConversion.LoadImage(tex,input.ReadBytes(length),true))
                throw new InvalidDataException(name);
            tex.filterMode = palette ? FilterMode.Point : FilterMode.Trilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var paint = Own(new Material(_shader) {name=name,enableInstancing=palette});
            paint.SetTexture("_BaseMap",tex);
            paint.SetFloat("_LightAmount",light);
            return paint;
        }

        private Mesh Build(string name,Vector3[] vertices,Vector3[] normals,Vector2[] uv,int[] triangles)
        {
            var mesh = Own(new Mesh {name=name});
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.UploadMeshData(true);
            return mesh;
        }

        private void ReadModels(int part,TextAsset packed)
        {
            using var input = Open(packed,"Models"+part,"ZWM1");
            int units = input.ReadUInt16();
            int count = input.ReadUInt16();
            if (part == 0) ModelMaterial = Paint(input,"全境设色",1f,true);
            for (int i=0;i<count;i++)
            {
                string name = ReadName(input);
                int points = input.ReadUInt16(), faces = input.ReadUInt16();
                var positions = new Vector3[points];
                for (int j=0;j<points;j++)
                    positions[j] = new Vector3(input.ReadInt16(),input.ReadInt16(),input.ReadInt16()) / units;
                // Only the compact source shares vertices across color or normal
                // seams. Split them for the GPU so timber, roofs and cliff faces
                // retain their flat illumination and exact palette samples.
                int corners = faces*3;
                var vertices = new Vector3[corners];
                var normals = new Vector3[corners];
                var uv = new Vector2[corners];
                var triangles = new int[corners];
                for (int j=0;j<corners;j+=3)
                {
                    var a = vertices[j] = positions[input.ReadUInt16()];
                    var b = vertices[j+1] = positions[input.ReadUInt16()];
                    var c = vertices[j+2] = positions[input.ReadUInt16()];
                    int tile = input.ReadUInt16();
                    var normal = Vector3.Cross(b-a,c-a);
                    float magnitude = normal.magnitude;
                    if (magnitude > 0) normal /= magnitude;
                    normals[j] = normals[j+1] = normals[j+2] = normal;
                    uv[j] = uv[j+1] = uv[j+2] = new Vector2((tile%64+.5f)/64,(tile/64+.5f)/64);
                    triangles[j] = j;
                    triangles[j+1] = j+1;
                    triangles[j+2] = j+2;
                }
                _models.Add(name,Build(name,vertices,normals,uv,triangles));
            }
        }

        private static GameObject Place(Transform parent,Mesh mesh,Material paint)
        {
            if (mesh == null) throw new InvalidDataException("全境模型缺失");
            var go = new GameObject(mesh.name) {layer=parent.gameObject.layer};
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = paint;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        private void ReadTerrain(int world,Transform root,TextAsset packed)
        {
            using var input = Open(packed,"Terrain"+world,"ZWT1");
            if (input.ReadByte() != world) throw new InvalidDataException("全境地形序号不符");
            Scale = input.ReadSingle();
            _sites = new Site[input.ReadUInt16()];
            int props = input.ReadUInt16();
            for (int i=0;i<_height.Length;i++) _height[i] = input.ReadInt16()/256f;
            for (int i=0;i<_sites.Length;i++)
                _sites[i] = new Site {Id=ReadName(input),Yaw=input.ReadSingle(),Size=input.ReadSingle()};

            _decor = new Decoration[props];
            for (int i=0;i<props;i++)
            {
                var mesh = MeshFor(ReadName(input));
                var item = Place(root,mesh,ModelMaterial).transform;
                item.localPosition = new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                item.localRotation = Quaternion.Euler(0,input.ReadSingle(),0);
                item.localScale = new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                var size = mesh.bounds.size;
                float extent = Mathf.Max(size.x*item.localScale.x,size.z*item.localScale.z);
                // Bridges must remain legible even when the valleys disappear.
                bool bridge = mesh.name=="Bridge" || mesh.name=="ArchBridge";
                _decor[i] = new Decoration {
                    Renderer=item.GetComponent<MeshRenderer>(),
                    MinimumScale=bridge ? 0 : 11f/Mathf.Max(extent,.01f)
                };
            }

            var earth = Paint(input,"山川与驿道",.29f);
            var sea = Paint(input,"江海",0f);
            // Four strips keep every mesh below the 16-bit index limit. Heights
            // and lighting at the common rows are computed from the same grid.
            for (int first=0;first<HeightRows-1;first+=80)
                Place(root,GroundStrip(first),earth);
            var points = new[] {Vector3.zero,new Vector3(1200,0,0),new Vector3(0,0,-800),new Vector3(1200,0,-800)};
            var up = Vector3.up;
            var water = Build("水面",points,new[] {up,up,up,up},
                new[] {Vector2.up,Vector2.one,Vector2.zero,Vector2.right},new[] {0,1,2,2,1,3});
            Place(root,water,sea);
        }

        private Mesh GroundStrip(int first)
        {
            const int rows = 80;
            var vertices = new Vector3[(rows+1)*Width];
            var uv = new Vector2[vertices.Length];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[rows*(Width-1)*6];
            int triangle = 0;
            for (int y=first;y<=first+rows;y++)
            for (int x=0;x<Width;x++)
            {
                int index = y*Width+x;
                int v = index-first*Width;
                vertices[v] = new Vector3(x*Step,_height[index],-y*Step);
                uv[v] = new Vector2((float)x/(Width-1),1f-(float)y/(HeightRows-1));
                float dx = _height[x==0 ? index : index-1]-_height[x==Width-1 ? index : index+1];
                float dz = _height[y==HeightRows-1 ? index : index+Width]-_height[y==0 ? index : index-Width];
                normals[v] = new Vector3(dx,Step*2,dz).normalized;
                if (x==Width-1 || y==first+rows) continue;
                triangles[triangle++] = v;
                triangles[triangle++] = v+1;
                triangles[triangle++] = v+Width;
                triangles[triangle++] = v+Width;
                triangles[triangle++] = v+1;
                triangles[triangle++] = v+Width+1;
            }
            return Build("地形 "+first,vertices,normals,uv,triangles);
        }

        public void Dispose()
        {
            for (int i=_owned.Count-1;i>=0;i--)
                if (_owned[i] != null) Object.Destroy(_owned[i]);
            _owned.Clear();
            _models.Clear();
            ModelMaterial = null;
        }
    }
}
