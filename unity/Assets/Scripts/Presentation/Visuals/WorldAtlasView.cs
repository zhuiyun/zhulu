using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;
using Object = UnityEngine.Object;

namespace Zhulu.Presentation
{
    // Coordinates in the view plane grow right and down. Rotate the ground
    // before applying the elevation offset, so roofs always rise vertically.
    internal readonly struct AtlasBearing
    {
        public readonly float Degrees, Sin;
        readonly float cosine;
        readonly Vector2 pivot;
        public float Cos => Degrees==0 ? 1 : cosine;
        public AtlasBearing(float degrees,Vector2 center)
        {
            Degrees=degrees%360f;
            if(Degrees>180) Degrees-=360;
            if(Degrees<=-180) Degrees+=360;
            double radians=Degrees*Math.PI/180;
            Sin=(float)Math.Sin(radians);
            cosine=(float)Math.Cos(radians);
            pivot=center;
        }
        // Near the ground use a genuine orthographic aspect. At strategic zoom
        // retain the square overview. Both axes grow monotonically as we zoom.
        public static float VerticalScale(float zoom) =>
            zoom<=8f ? zoom : Math.Max(zoom*.565f,8f+(zoom-8f)*.44f);
        public static Vector2 Pixels(Vector2 d,float zoom) =>
            new Vector2(d.x*zoom,d.y*VerticalScale(zoom));
        public static Vector2 Units(Vector2 d,float zoom) =>
            new Vector2(d.x/zoom,d.y/VerticalScale(zoom));

        public Vector2 Forward(Vector2 p)
        {
            if(Degrees==0) return p;
            float x=p.x-pivot.x,y=p.y-pivot.y;
            return new Vector2(pivot.x+Cos*x-Sin*y,pivot.y+Sin*x+Cos*y);
        }
        public Vector2 Inverse(Vector2 p)
        {
            if(Degrees==0) return p;
            float x=p.x-pivot.x,y=p.y-pivot.y;
            return new Vector2(pivot.x+Cos*x+Sin*y,pivot.y-Sin*x+Cos*y);
        }
        public Vector2 Span(float w,float h) =>
            new Vector2(Math.Abs(Cos)*w+Math.Abs(Sin)*h,Math.Abs(Sin)*w+Math.Abs(Cos)*h);

        // The requested rectangle is already in rotated map units. Allow for
        // elevated terrain and overhanging roofs before the exact screen test.
        public bool NearView(Rect view,float x,float y)
        {
            var p=Forward(new Vector2(x,y));
            return Math.Abs(p.x-view.center.x)<=view.width*.5f+90 &&
                   Math.Abs(p.y-view.center.y)<=view.height*.5f+90;
        }
    }

    /// <summary>Isolated 3D strategic map. All interaction uses the same design projection as the RT.</summary>
    internal sealed partial class WorldAtlasView : IDisposable
    {
        private const int AtlasLayer = 30;
        public const float OverviewScale = 1.25f;
        private bool Overview => _scale < OverviewScale;
        // Keep enough side elevation at inspection zoom to read gates, terraces
        // and bridge arches instead of flattening every authored mesh into its roof.
        // Every HUD projection and ground pick uses the same value below.
        internal const float ProjectionSlope = 1.46f;
        private const float Slope = ProjectionSlope;
        private const float CameraHeight = 1550;
        private static readonly float Cosine = 1f / Mathf.Sqrt(1f + Slope * Slope);
        private static readonly Color Gold = new Color32(255,212,117,255);
        private static readonly Color Jade = new Color32(116,246,203,255);
        private static readonly Color Hostile = new Color32(255,136,96,255);
        private static readonly Color Neutral = new Color32(242,231,199,255);
        // 盟友与第三种资源是地图语义色，不是界面用色。
        private static readonly Color AlliedBlue = new Color32(150,212,250,255);
        private static readonly Color ResourceBlue = new Color32(196,216,250,255);
        private static readonly Color OldReport = new Color32(173,187,182,250);
        private static readonly Color Ink = new Color32(19,38,36,225);
        private static readonly string[] Resources3D = {"Food","Market","Market"};
        private static readonly string[] ResourceNames = {"粮食","铜钱","铜钱"};
        private static readonly float[] CapitalSize = {1.82f,1.25f,.97f,.67f,.57f};

        private RealmState _realm;
        internal void RefreshLinkedWorld(RealmState next)
        {
            _realm=next;
            _observed=-1;
        }
        private readonly bool[] _detail;
        private readonly List<MeshFilter> _instances = new List<MeshFilter>(64);
        private readonly List<MeshRenderer> _renderers = new List<MeshRenderer>(64);
        private readonly List<Rect> _captions = new List<Rect>(56);
        private readonly List<Province> _window = new List<Province>(48);
        private int _observed = -1, _siteSignature;
        private bool _streamChanged;
        private GameObject _root;
        private WorldArt _art;
        private Camera _camera;
        private RenderTexture _target;
        private Texture2D _buildArea;
        private GameObject _cityPreview;
        private Material _previewTint, _previewSource;
        private int _previewHome = -1, _previewRadius = -1, _previewBuildings = -1;
        private GUIStyle _style, _depositStyle;
        internal bool HideWatchLabels,ShowBuildingNames;
        internal int PreviewFacing=-1, BuildFacing;
        internal bool ShowRotationGuide;
        struct Ripple { public Vector2 Map; public Color Tint; public float Start; }
        readonly List<Ripple> _ripples=new List<Ripple>();
        Vector2 _rotateHandleScreen, _rotateCenterScreen;
        int _rotateGuideFrame=-1;
        internal void PushRipple(Vector2 mapPos,Color tint)
        {
            if(_ripples.Count>=12) _ripples.RemoveAt(0);
            _ripples.Add(new Ripple{Map=mapPos,Tint=tint,Start=Time.unscaledTime});
        }
        internal bool HitRotationHandle(Vector2 screenPos)
            => _rotateGuideFrame>=0 && Time.frameCount-_rotateGuideFrame<=2 && (screenPos-_rotateHandleScreen).sqrMagnitude<=34f*34f;
        internal int DragRotationDegrees(Vector2 screenPos)
        {
            Vector2 delta=screenPos-_rotateCenterScreen;
            if(delta.sqrMagnitude<36f) return PreviewFacing>=0?PreviewFacing:BuildFacing;
            // Undo the vertical foreshortening before undoing the camera turn.
            Vector2 mapDir=AtlasBearing.Units(delta,Mathf.Max(_scale,1f));
            float deg=Mathf.Atan2(-mapDir.x,mapDir.y)*Mathf.Rad2Deg-Bearing.Degrees;
            return ((Mathf.RoundToInt(deg)%360)+360)%360;
        }
        private double _watchMotion;
        private int _used, _signature, _selected, _origin;
        private int _worker = -1;
        private readonly bool[] _workersDrawn = new bool[4];
        private bool _disposed, _ready, _placing, _valid;
        private Vector2 _middle, _center, _candidate;
        private float _scale;
        private Rect _drawn, _requested;
        internal AtlasBearing Bearing;
        private AtlasBearing _drawnBearing, _requestedBearing;

        public bool HasArt => _art != null;

        public WorldAtlasView(RealmState realm,ArtCatalog catalog)
        {
            _realm = realm;
            if (catalog==null) catalog=Resources.Load<ArtCatalog>(ArtCatalog.FieldResource);
            if(catalog!=null && catalog.HanModelMaterial!=null)
            {
                _actorMaterial=new Material(catalog.HanModelMaterial){name="全境角色"};
                // Only the independent strategic camera bypasses the tactical fog cutoff.
                _actorMaterial.SetFloat("_FogStrength",0);
                _actorMaterial.SetFloat("_UnitFill",1);
            }
            _detail = new bool[realm.Cells.Count];
            try
            {
                // The tactical camera may still exist during a live front. Keep this entire
                // scene outside its frustum and use a dedicated layer for the atlas camera.
                _root = new GameObject(RealmState.WorldNames[realm.WorldIndex]) {layer=AtlasLayer};
                _root.transform.position = new Vector3(0,4096,0);
                _art = new WorldArt(realm.WorldIndex,_root.transform,catalog,Texture2D.whiteTexture,realm.Cells[realm.Local.Capital],realm.WorldUnit,realm.Width);

                var go = new GameObject("全境相机") {layer=AtlasLayer};
                go.transform.SetParent(_root.transform,false);
                go.transform.localRotation = Quaternion.LookRotation(new Vector3(0,-1,Slope),Vector3.up);
                _camera = go.AddComponent<Camera>();
                _camera.enabled = false;
                _camera.orthographic = true;
                _camera.cullingMask = 1 << AtlasLayer;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = new Color32(169,209,178,255);
                _camera.allowHDR = _camera.useOcclusionCulling = false;
                // RenderGraph must match the actual sample count even on GPUs without 2x MSAA.
                _camera.allowDynamicResolution = false;
                RenderPipelineManager.endCameraRendering += OnRendered;
            }
            catch (Exception e) { Fallback(e); }
        }

        private void OnRendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            (_visibleUnits,_nextUnits)=(_nextUnits,_visibleUnits);
            _drawn = _requested;
            _drawnBearing=_requestedBearing;
#if UNITY_STANDALONE_OSX
            _presented=null;
#endif
            _ready = true;
            _camera.enabled = false;
        }

        public Vector2 Project(Vector2 point,float elevation)
        {
            var projected=Bearing.Forward(point);
            projected.y-=Slope*elevation;
            return projected;
        }

        private float Height(float x,float y,float fallback) => _art == null ? fallback : _art.Height(x,y,fallback);
        private RealmPower Founder(Province c)
        {
            if (!c.Capital || c.Owner < 0 || c.Owner >= _realm.Powers.Count) return null;
            var f = _realm.Powers[c.Owner];
            return f.Founded && f.Capital==c.Id && c.ResourceXY != null && c.ResourceXY.Length>=6 ? f : null;
        }

        private Vector3 WorldPos(Province c)
        {
            var f = Founder(c);
            if (f!=null) return new Vector3(f.HomeX,Height(f.HomeX,f.HomeY,c.Elevation),-f.HomeY);
            float y=_art!=null && (_art.Campaign || _art.ReadyAt(c.X,c.Y)) ? Height(c.X,c.Y,c.Elevation) : c.Elevation;
            return new Vector3(c.X,y,-c.Y);
        }

        public Vector2 SitePoint(Province c)
        {
            var pos = WorldPos(c);
            return Project(new Vector2(pos.x,-pos.z),pos.y);
        }

        public Vector2 ResourcePoint(Province c,int resource)
        {
            int i = resource*2;
            if (c.ResourceXY==null || i<0 || i+1>=c.ResourceXY.Length) return SitePoint(c);
            int x=c.ResourceXY[i], y=c.ResourceXY[i+1];
            return Project(new Vector2(x,y),Height(x,y,c.Elevation));
        }

        private Vector2 ScreenPoint(Vector2 design) => _middle + AtlasBearing.Pixels(design-_center,_scale);
        private bool OnScreen(Vector2 p,float padding) => p.x>=-padding && p.y>=-padding &&
            p.x<=_middle.x*2+padding && p.y<=_middle.y*2+padding;
        private bool Exists(int at) => (uint)at < (uint)_realm.Cells.Count;

        // Only active, large-enough models acquire a renderer. Every instance shares a
        // mesh and palette with the terrain decoration, never a cloned material.
        // Only adjust vertical proportions. Footprints and wall joints stay in world units.
        private Vector3 ModelSize(string name,float size)
        {
            // Preview, finished buildings and their projected hit shapes all
            // use this transform. Keep the side plots flush with their paths.
            float h=_art.Campaign && _realm.Empire ? name switch {
                "base"=>.82f, "Village"=>1.00f, "Barracks"=>.92f,
                "Infirmary" or "Arsenal" =>1.06f, "Market"=>.94f, "Farm"=>1.10f, _=>1f
            } : (_art.Campaign || !_realm.LivingWorld)?1f:name switch {
                "Beacon"=>1.16f,"Market" or "Bazaar"=>1.16f,"Pass" or "Checkpoint"=>1.24f,"Infirmary"=>.9f,
                "Chevaux"=>.63f,"Pitfall"=>.42f,"Rampart"=>.87f,_=>1f};
            return new Vector3(size,size*h,size);
        }
        private void Instance(string name,Vector3 point,float size,float yaw=0,bool building=false)
        {
            // Stream visible city and deposit packs beside the terrain request.
            // Buildings can stand on the visible overview triangles while the tile streams.
            bool ready=_art.ReadyAt(point.x,-point.z);
            if (!ready && (!_art.Campaign || !_art.Detailed)) return;
            Mesh mesh = _art.MeshFor(name,size);
            if ((!ready && !building) || mesh==null) return;
            MeshFilter slot;
            if (_used == _instances.Count)
            {
                var go=new GameObject("全境模型") {layer=AtlasLayer};
                go.transform.SetParent(_root.transform,false);
                slot=go.AddComponent<MeshFilter>();
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                _instances.Add(slot);
                _renderers.Add(renderer);
            }
            else slot=_instances[_used];
            // A pooled slot can switch between palette and vertex-colour meshes.
            var paint=_art.MaterialFor(mesh);
            if (_renderers[_used].sharedMaterial!=paint) _renderers[_used].sharedMaterial=paint;
            _used++;
            if (slot.sharedMesh!=mesh) slot.sharedMesh=mesh;
            var tr=slot.transform;
            if (tr.localPosition!=point) tr.localPosition=point;
            var rot=Quaternion.Euler(0,yaw,0);
            if (tr.localRotation!=rot) tr.localRotation=rot;
            var sc=ModelSize(name,size);
            if (tr.localScale!=sc) tr.localScale=sc;
            if (!slot.gameObject.activeSelf) slot.gameObject.SetActive(true);
            if(building && _art.Campaign && (name is "Pass" or "Checkpoint" or "City" or "base"))
            {
                var bounds=_art.ModelBounds(mesh);
                float half=bounds.extents.x*size*(name=="City"?.12f:name=="base"?.23f:.29f);
                Vector3 Threshold(float z) => point+rot*Vector3.Scale(
                    new Vector3(bounds.center.x,bounds.min.y,z),sc);
                _art.ProtectEntrance(Threshold(bounds.min.z),half);
                if(name is "Pass" or "Checkpoint") _art.ProtectEntrance(Threshold(bounds.max.z),half);
            }
            if (_contactCount<72 && name!="Rampart" && name!="Pitfall" && name!="Chevaux" && name!="Farm")
                Contact(_art.ModelBounds(slot.sharedMesh),tr,_art.Campaign && (building || name=="Market"));
        }

        private bool IsHome(Province c) => c.Owner==_realm.Player && _realm.Local.Capital==c.Id;

        private Vector3 WorkerPosition(Province c,int worker)
        {
            var pos=WorldPos(c);
            float s=LocalScale;
            float x=pos.x+(worker%2-.5f)*7f*s;
            float y=-pos.z+((c.Capital ? 9f : 2f)+worker/2*5f)*s;
            return new Vector3(x,Height(x,y,c.Elevation),-y);
        }

        private Vector2 WorkerPoint(Province c,int worker)
        {
            var pos=WorkerPosition(c,worker);
            return Project(new Vector2(pos.x,-pos.z),pos.y);
        }

        public int PickWorker(Vector2 point,float scale)
        {
            if (_placing || _art==null || !Exists(_realm.Local.Capital)) return -1;
            var home=_realm.Cells[_realm.Local.Capital];
            if (!IsHome(home)) return -1;
            int found=-1;
            float best=float.MaxValue;
            for(int i=0;i<Math.Min(4,_realm.Local.Workers);i++)
            {
                if (!_workersDrawn[i]) continue;
                Vector2 delta=(point-WorkerPoint(home,i))*scale+Vector2.up*(LocalScale*scale*2.5f);
                float width=Mathf.Max(19f,LocalScale*scale*2.5f), height=Mathf.Max(24f,LocalScale*scale*4f);
                float distance=delta.x*delta.x/(width*width)+delta.y*delta.y/(height*height);
                if (distance<=1 && distance<best) { found=i; best=distance; }
            }
            return found;
        }

        private float LocalScale => _realm.SiteRadius / 8f;
        private string BuildingModel(string kind) => kind=="base" && _realm.HasCampaignPlots
            ? "base" : RealmState.WorldBuildModel(kind);
        private int PlacementRadius => _blueprint=="base" ? _realm.FoundRadius : _realm.BuildRadius;
        private bool ShowCamp => _realm.DirectControl && !_placing && !_realm.Local.Founded &&
            !_realm.Buildings.Exists(b=>b.Kind=="base");

        // Keep the sheaf compact. The two roofed stalls sit between the
        // sheaf and a full buildable market in size (3.48 / 5.38 / 6.06).
        static float DepositScale(int slot,float localScale,bool campaign) =>
            campaign ? (slot==0 ? 1.21f : .58f) : localScale*(slot==1 ? 1.78f : 1.93f);

        private void HomeDetails(Province c,Vector3 pos)
        {
            if (c.ResourceXY == null || c.ResourceXY.Length<6) return;
            float s = LocalScale;
            if (_scale*s < .75f) return;
            for(int j=0;j<3;j++)
            {
                if (_realm.GatherLeftAt(c.Id,j)<=0) continue;
                int x=c.ResourceXY[2*j],y=c.ResourceXY[2*j+1];
                int beforeResource=_used;
                Instance(Resources3D[j],new Vector3(x,Height(x,y,c.Elevation),-y),DepositScale(j,s,_art.Campaign),j==0 ? -13 : j==1 ? 16 : -10);
                if (_used>beforeResource) _resourceHits.Add(ModelHit(j,_instances[_used-1]));
            }
            if (_placing || _realm.DirectControl || _realm.WatchWorld) return;
            int workers=Mathf.Clamp(_realm.Local.Workers,0,4);
            for (int i=0;i<=workers;i++)
            {
                bool scout=i==workers;
                if (scout && _realm.Local.Scouts<=0) break;
                var at=WorkerPosition(c,i);
                if(scout) at=WorkerPosition(c,1)+Vector3.right*7*s;
                int before=_used;
                Instance(scout?"Scout":"Farmer",at,1.61f*s,24-i*13);
                if(!scout) _workersDrawn[i]=_used>before;
            }
        }

        // Batched, terrain-following shade for the visible tree meshes. The
        // smaller footprint anchors the trunk, the wider one follows the sun.
        readonly List<Vector3> _shadePoints=new List<Vector3>(1632);
        readonly List<Vector2> _shadeUV=new List<Vector2>(1632);
        readonly List<int> _shadeFaces=new List<int>(5760);
        Mesh _shadeMesh;
        GameObject _shadeObject;

        void AddShade(float x,float y,float rx,float ry,int steps)
        {
            for(int j=0;j<=steps;j++)
            for(int i=0;i<=steps;i++)
            {
                float u=(float)i/steps,v=(float)j/steps;
                float a=x+(2*u-1)*rx,b=y+(2*v-1)*ry;
                float h=_art.CanopyFloor(a,b);
                int n=_shadePoints.Count;
                _shadePoints.Add(new Vector3(a,h+.027f,-b));
                _shadeUV.Add(new Vector2(u,v));
                if(i==0 || j==0 || h<.06f) continue;
                int prev=n-steps-1;
                if(_shadePoints[prev].y<.087f || _shadePoints[prev-1].y<.087f ||
                   _shadePoints[n-1].y<.087f) continue;
                _shadeFaces.Add(prev-1); _shadeFaces.Add(prev); _shadeFaces.Add(n-1);
                _shadeFaces.Add(n-1); _shadeFaces.Add(prev); _shadeFaces.Add(n);
            }
        }

        // A rotated ellipse describes the extent of the outcrop. Its vertices
        // and diagonal still follow the terrain grid, so it cannot span a gully
        // as a floating dark card. Reuse the same draw call as the tree shade.
        const int RockShadeVertices=10240;
        void AddRockShade(float x,float y,float rx,float ry,float c,float s)
        {
            const float pitch=WorldArt.LandPitch;
            float w=Math.Abs(c)*rx+Math.Abs(s)*ry,h=Math.Abs(s)*rx+Math.Abs(c)*ry;
            int left=Mathf.FloorToInt((x-w)/pitch),right=Mathf.CeilToInt((x+w)/pitch);
            int top=Mathf.FloorToInt((y-h)/pitch),bottom=Mathf.CeilToInt((y+h)/pitch);
            int row=right-left+1;
            if(_shadePoints.Count+row*(bottom-top+1)>RockShadeVertices)return;
            for(int j=top;j<=bottom;j++)
            for(int i=left;i<=right;i++)
            {
                float a=i*pitch,b=j*pitch;
                float u=((a-x)*c+(b-y)*s)/rx,v=((b-y)*c-(a-x)*s)/ry;
                float floor=_art.CanopyFloor(a,b);
                int n=_shadePoints.Count;
                _shadePoints.Add(new Vector3(a,floor+.027f,-b));
                _shadeUV.Add(new Vector2(.5f+.5f*u,.5f+.5f*v));
                if(i==left || j==top)continue;
                int prev=n-row;
                if(_shadePoints[prev].y<.087f || _shadePoints[n-1].y<.087f)continue;
                if(_shadePoints[prev-1].y>=.087f)
                {
                    _shadeFaces.Add(prev-1);_shadeFaces.Add(prev);_shadeFaces.Add(n-1);
                }
                if(floor>=.06f)
                {
                    _shadeFaces.Add(n-1);_shadeFaces.Add(prev);_shadeFaces.Add(n);
                }
            }
        }

        void UpdateCanopyShade()
        {
            _shadePoints.Clear(); _shadeUV.Clear(); _shadeFaces.Clear();
            if(_realm.HasCampaignPlots && _scale>=12f)
            {
                int left=48;
                for(int i=0;i<_art.VisibleScenery && left>0;i++)
                {
                    bool rock=_art.IsRock(i);
                    if(!rock && !_art.IsCanopy(i)) continue;
                    var prop=_art.VisibleProp(i);
                    var t=prop.transform;
                    var size=Vector3.Scale(_art.ModelBounds(prop.sharedMesh).size,t.localScale);
                    var pos=t.localPosition;
                    if(rock)
                    {
                        float rx=size.x*.72f,ry=size.z*.78f;
                        if(!OnScreen(ScreenPoint(Project(new Vector2(pos.x,-pos.z),pos.y)),(rx+ry)*_scale)) continue;
                        var axis=t.localRotation*Vector3.right;
                        AddRockShade(pos.x+rx*.16f,-pos.z-ry*.16f,rx,ry,axis.x,-axis.z);
                        continue;
                    }
                    float r=Mathf.Clamp((size.x+size.z)*.33f,.42f,3f);
                    if(!OnScreen(ScreenPoint(Project(new Vector2(pos.x,-pos.z),pos.y)),r*_scale)) continue;
                    float floor=_art.CanopyFloor(pos.x,-pos.z);
                    if(floor<.12f || Mathf.Abs(floor-pos.y)>.65f) continue;
                    AddShade(pos.x+r*.32f,-pos.z-r*.26f,r,r*.87f,4);
                    AddShade(pos.x,-pos.z,r*.4f,r*.4f,2);
                    left--;
                }
            }
            if(_shadeFaces.Count==0)
            {
                if(_shadeObject!=null) _shadeObject.SetActive(false);
                return;
            }
            if(_shadeMesh==null)
            {
                PrepareContact();
                if(_contactMaterial==null) return;
                _shadeMesh=new Mesh{name="山石与林下接地影"};
                _shadeMesh.MarkDynamic();
                _shadeObject=new GameObject(_shadeMesh.name){layer=AtlasLayer};
                _shadeObject.transform.SetParent(_root.transform,false);
                _shadeObject.AddComponent<MeshFilter>().sharedMesh=_shadeMesh;
                var renderer=_shadeObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=_contactMaterial;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            _shadeMesh.Clear();
            _shadeMesh.SetVertices(_shadePoints);
            _shadeMesh.SetUVs(0,_shadeUV);
            _shadeMesh.SetTriangles(_shadeFaces,0);
            _shadeObject.SetActive(true);
        }

        // Only the suffix of the renderer and shadow pools belongs to moving units.
        int _staticModels, _staticContacts;
        private void BuildScene()
        {
            _art.LandState=_realm;
            _art.SetCapital(_realm.HasCampaignPlots && _realm.Local.Founded,_realm.Local.HomeX,_realm.Local.HomeY,
                _realm.HasCampaignPlots ? _realm.CapitalAvenueLength(_realm.Local.HomeX,_realm.Local.HomeY) : 0);
            _art.BeginView(_requested,_scale,Bearing);
            _window.Clear();
            if (!Overview)
            {
                // Reject offscreen land before sampling streamed heights and bridge decks.
                float padding=Mathf.Max(40,24/_scale);
                foreach (var c in _realm.Cells)
                {
                    if(!InSight(c.Id))continue;
                    var seat=Founder(c);
                    float sx=seat?.HomeX ?? c.X, sy=seat?.HomeY ?? c.Y;
                    var planar=Bearing.Forward(new Vector2(sx,sy));
                    if (planar.x<_requested.xMin-padding || planar.x>_requested.xMax+padding ||
                        planar.y<_requested.yMin-padding || planar.y>_requested.yMax+padding+64) continue;
                    if (OnScreen(ScreenPoint(SitePoint(c)),padding*_scale)) _window.Add(c);
                }
            }
            UpdatePreview();
            _neutralSites.Clear();
            _battleSites.Clear();
            _used=0; _contactCount=0;
            _buildingHits.Clear(); _enemyBuildings.Clear(); _siteHits.Clear(); _resourceHits.Clear();
            Array.Clear(_workersDrawn,0,_workersDrawn.Length);
            Array.Clear(_detail,0,_detail.Length);
            // Deposits remain at their original coordinates after remote founding.
            if(_art.Detailed && !Overview && _realm.DirectControl && Exists(_realm.Local.Capital))
            {
                var origin=_realm.Cells[_realm.Local.Capital];
                if(IsHome(origin) && OnScreen(ScreenPoint(Project(new Vector2(origin.X,origin.Y),origin.Elevation)),48*_scale))
                    HomeDetails(origin,WorldPos(origin));
            }
            // Near the end of an epic game a full overview could expose 700+ models.
            // Prioritize the local view, then occupied/known places. Distant sites retain pins.
            for(int pass=0;_art.Detailed && pass<2;pass++) foreach(var c in _window)
            {
                bool home=IsHome(c), priority=home||c.Id==_selected||c.Id==_origin;
                if ((pass==0)!=priority) continue;
                float sc=_art.Scale;
                if (!priority && (_used>=140 || sc*_scale<.89f)) continue;
                Vector2 pixel=ScreenPoint(SitePoint(c));
                bool founding=Founder(c)!=null;
                bool palace=home || (founding && _realm.HasCampaignPlots);
                float modelPadding=palace ? Mathf.Max(36*sc,40) : 23*sc;
                if (!OnScreen(pixel,modelPadding*_scale)) continue;
                var pos=WorldPos(c);
                if (home && !_realm.DirectControl) HomeDetails(c,pos);
                var site=c.Site;
                if (site==WorldSite.Clearing && !founding)
                {
                    if (home && ShowCamp)
                    {
                        int start=_used;
                        Instance("Village",pos,.9f*LocalScale,-12);
                        if (_used>start)
                        {
                            _detail[c.Id]=true;
                            _siteHits.Add(BuildingHit(c.Id,_instances[_used-1]));
                        }
                    }
                    continue;
                }
                string model;
                float size, yaw;
                if (site==WorldSite.Clearing || (site==WorldSite.City && founding))
                {
                    model=palace ? BuildingModel("base") : "City";
                    size=palace ? BuildingScale("base") : CapitalSize[_realm.WorldIndex];
                    yaw=palace?(Founder(c)?.HomeFacing??0):0;
                }
                else
                {
                    model=site.ToString();
                    string authored=_art.SiteModel(c.Id);
                    if (site==WorldSite.Ferry && authored=="Harbor") model=authored;
                    bool original=authored==model;
                    size=original ? _art.SiteScale(c.Id)*1.45f : sc*2.15f;
                    yaw=original ? _art.SiteYaw(c.Id) : 0;
                }
                if (size<=0) continue;
                int before=_used;
                // Keep the authored scale, yaw and site identity, including after capture.
                string meshId=_art.Campaign ? model switch {
                    "Village"=>"Hamlet", "Farm"=>"Granary", "Market"=>"Bazaar",
                    "Pass"=>"Checkpoint", _=>model
                } : model;
                Instance(meshId,pos,size,yaw,true);
                _detail[c.Id]=_used>before;
                if (_used>before) _siteHits.Add(BuildingHit(c.Id,_instances[_used-1]));
                if(_used>before && !founding)_battleSites[c.Id]=_instances[_used-1];
                if(_used>before && c.Owner<0 && _realm.Sandbox && !founding && _scale*LocalScale>=3)
                    _neutralSites[c.Id]=_instances[_used-1];
                if (_scale*size>5f && c.Owner>=0 && _used<144 && !c.Capital)
                {
                    float x=pos.x-4.6f*size, y=-pos.z+3.8f*size;
                    Instance(c.Owner==_realm.Player?"Claim":"Banners",
                        new Vector3(x,Height(x,y,pos.y),-y),size*.97f,yaw);
                }
            }
            DirectBuildings();
            if(_realm.LivingWorld && _art.Detailed && !Overview) DrawTowns();
            _art.PrepareGardens(_realm.Buildings,ShowCamp);
            _art.EndView();
            if(!_art.SceneryReused) UpdateCanopyShade();
        }

        private void Rebuild(bool sceneChanged)
        {
            int priorUsed=_used, priorContacts=_contactCount;
            if(sceneChanged)
            {
                BuildScene();
                _staticModels=_used;
                _staticContacts=_contactCount;
            }
            _used=_staticModels;
            _contactCount=_staticContacts;
            _nextUnits.Clear();
            BeginActors();
            if (_art.Detailed && !Overview)
            {
                if(_realm.DirectControl) DirectModels();
                if(_realm.WatchWorld || _realm.LivingWorld || _realm.DirectControl) WatchModels();
            }
            NeutralModels();
            EndActors();
            for(int i=_used;i<priorUsed;i++)
            {
                _instances[i].gameObject.SetActive(false);
                _instances[i].sharedMesh=null;
            }

            for(int i=_contactCount;i<priorContacts;i++) _contacts[i].SetActive(false);
        }

        // Render the actual city footprint on the sampled relief. Grid feedback uses
        // the saved legality mask, so a terrain edge cannot turn green accidentally.
        // Use the same walking surface for rendering, clipping, labels and camera follow.
        internal Vector2 WatchFoot(Vector2 location,out float height)
        {
            height=_art==null ? 0 : _art.FootHeight(location.x,location.y,0);
            return Project(location,height);
        }

        internal bool WatchInView(Vector2 location,float padding,out float height)
        {
            var foot=WatchFoot(location,out height);
            return OnScreen(ScreenPoint(foot),padding);
        }

        public Vector2 PreviewFoot(Vector2 location) =>
            Project(location,Height(location.x,location.y,0));

        public bool HitPreview(Vector2 point,Vector2 location,float zoom)
        {
            if (!_placing) return false;
            if (AtlasBearing.Pixels(point-PreviewFoot(location),zoom).sqrMagnitude<=26*26) return true;
            if (_cityPreview==null || !_cityPreview.activeSelf) return false;
            var mesh=_cityPreview.GetComponent<MeshFilter>();
            return mesh.sharedMesh!=null && ModelHit(-1,mesh).Bounds.Contains(point);
        }

        private void UpdatePreview()
        {
            if (_cityPreview!=null)
            {
                _cityPreview.SetActive(false);
                _cityPreview.GetComponent<MeshFilter>().sharedMesh=null;
            }
            if (RealmState.IsClearing(_blueprint) || !_placing || Overview || !Exists(_realm.Local.Capital)) return;
            var c=_realm.Cells[_realm.Local.Capital];
            int x=(int)_candidate.x, y=(int)_candidate.y;
            if (!IsHome(c) || !_art.ReadyAt(x,y)) return;
            var model=_art.MeshFor(BuildingModel(_blueprint),BuildingScale(_blueprint));
            if (model==null) return;
            if (_cityPreview==null)
            {
                _cityPreview=new GameObject("城址预览") {layer=AtlasLayer};
                _cityPreview.transform.SetParent(_root.transform,false);
                _cityPreview.AddComponent<MeshFilter>();
                var renderer=_cityPreview.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var paint=_art.MaterialFor(model);
            if (_previewSource!=paint || _previewTint==null)
            {
                if (_previewTint!=null) Object.Destroy(_previewTint);
                _previewSource=paint;
                _previewTint=new Material(paint);
                _cityPreview.GetComponent<MeshRenderer>().sharedMaterial=_previewTint;
            }
            _cityPreview.GetComponent<MeshFilter>().sharedMesh=model;
            _previewTint.SetColor("_BaseColor",_valid ? (_realm.Survey(_blueprint,x,y).Count>0 ? Gold : new Color(.56f,1f,.95f)) : new Color(1f,.51f,.38f));
            _cityPreview.transform.localPosition=new Vector3(x,Height(x,y,c.Elevation),-y);
            _cityPreview.transform.localRotation=Quaternion.Euler(0,BuildFacing,0);
            _cityPreview.transform.localScale=ModelSize(BuildingModel(_blueprint),BuildingScale(_blueprint));
            _cityPreview.SetActive(true);
        }

        private void HighlightArea(Province c)
        {
            int radius=PlacementRadius, n=radius*2+1;
            if (_buildArea==null || _previewHome!=c.Id || _previewRadius!=radius || _previewBuildings!=_realm.Buildings.Count)
            {
                if (_buildArea!=null) Object.Destroy(_buildArea);
                _previewHome=c.Id;
                _previewRadius=radius;
                _previewBuildings=_realm.Buildings.Count;
                _buildArea=new Texture2D(n,n,TextureFormat.RGBA32,false)
                    {name="可建区域",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                var mask=new Color32[n*n];
                // Texture origin is lower left. Map coordinates grow southwards.
                for (int j=-radius;j<=radius;j++)
                    for (int i=-radius;i<=radius;i++)
                        if (i*i+j*j<=radius*radius)
                            mask[(radius-j)*n+radius+i]=_realm.IsFreePlot(c.Id,c.X+i,c.Y+j)
                                ? new Color32(93,248,184,41) : new Color32(217,61,39,73);
                _buildArea.SetPixels32(mask);
                _buildArea.Apply(false,true);
            }
            Vector2 pt=ScreenPoint(Project(new Vector2(c.X,c.Y),c.Elevation));
            float side=_scale*n;
            var matrix=GUI.matrix;
            try
            {
                ApplyGroundTransform(pt,Bearing.Degrees);
                GUI.DrawTexture(new Rect(pt.x-side*.5f,pt.y-side*.5f,side,side),_buildArea);
            }
            finally { GUI.matrix=matrix; }
        }

        private void PrepareTarget(Rect viewport)
        {
            // The GUI uses design units. Match its physical pixel rectangle even on
            // ultrawide devices. Zooming changes the frustum, never the framebuffer.
            int limit=SystemInfo.maxTextureSize;
            int width = Mathf.Clamp(Mathf.RoundToInt(viewport.width*Mathf.Abs(GUI.matrix.m00)),64,limit);
            int height = Mathf.Clamp(Mathf.RoundToInt(viewport.height*Mathf.Abs(GUI.matrix.m11)),64,limit);
            if (_target!=null && _target.width==width && _target.height==height && _target.IsCreated()) return;
            ReleaseTarget();
            var desc=new RenderTextureDescriptor(width,height,RenderTextureFormat.ARGB32,24)
                {useMipMap=false,autoGenerateMips=false,useDynamicScale=false,msaaSamples=2};
            desc.msaaSamples=Mathf.Clamp(SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc),1,2);
            _target=new RenderTexture(desc)
                {name="全境画面",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            if (!_target.Create())
            {
                _target.antiAliasing=1;
                if (!_target.Create()) throw new InvalidOperationException("地图画面初始化失败");
            }
            _camera.allowMSAA=_target.antiAliasing>1;
            _camera.targetTexture=_target;
            _requested=default;
        }

        private void UpdateView(Rect viewport)
        {
            if(_art!=null)UpdateTerritories();
            PrepareTarget(viewport);
            bool changed=_requested.width<=0;
            // The simulation publishes ownership and settlement changes in Observe.
            // No per-pixel visibility texture or per-frame fog upload is required.
            if (changed || _observed!=_realm.ObservationVersion)
            {
                _observed=_realm.ObservationVersion;
                _siteSignature=0;
                foreach(var cell in _realm.Cells)
                {
                    _siteSignature=unchecked(_siteSignature*31+(int)cell.Site*191+cell.Owner);
                    if (cell.Capital) _siteSignature=unchecked(_siteSignature*31+cell.Id);
                }
            }
            int sig=unchecked(_siteSignature*37+paletteFrame*991+_selected*739+_origin*127+(_placing?1:0));
            if (_placing) sig=unchecked(sig*37+_blueprint.GetHashCode()+_candidate.GetHashCode()+(_valid?1:0)+BuildFacing*31);
            sig=unchecked(sig*397+PreviewFacing);
            sig=unchecked(sig*31+(_realm.DirectControl?1:0)+(_realm.WatchWorld?2:0)+(Fog?4:0));
            if (Exists(_realm.Local.Capital))
                for(int j=0;j<3;j++) sig=unchecked(sig*31+_realm.GatherLeft(j));
            // Reproject the last frame while the render pipeline prepares the next;
            // a static position needs no continuous camera, buffers or scene traversal.
            var size=AtlasBearing.Units(viewport.size,_scale);
            var request=new Rect(_center-size*.5f,size);
            // A moving viewport invalidates stale work before another upload.
            // Labels and gestures remain live even on the low-detail backdrop.
            bool closeActors=_scale*LocalScale>=16 && _actorsSeen.Count>0;
            bool animate=!Overview && _realm.DirectControl && Math.Abs(_clock-_paintClock)>(closeActors?.015:.032) &&
                (_locals.Count>0 || _actors.Count>0 || _realm.Pawns.Exists(p=>p.Arrives>_realm.Time) || _realm.Buildings.Exists(b=>!b.Ready));
            if (_realm.WatchWorld && !Overview && Math.Abs(_clock-_paintClock)>(closeActors?.015:.05)) animate=true;
            if (!Overview) sig=unchecked(sig*31+_realm.Pawns.Count*13+_realm.Buildings.Count*7+(int)_realm.Time);
            bool sceneChanged=changed || _signature!=sig || request!=_requested ||
                _requestedBearing.Degrees!=Bearing.Degrees || _streamChanged;
            if (sceneChanged || animate)
            {
                _signature=sig;
                _paintClock=_clock;
                _requested=request;
                _requestedBearing=Bearing;
                _camera.orthographicSize=size.y*.5f*Cosine;
                _camera.aspect=size.x/(size.y*Cosine);
                // A target texture can override the camera's automatic aspect. A fixed
                // frustum matches the horizontal and vertical scales used for picking.
                var halfWidth=size.x*.5f;
                var halfHeight=_camera.orthographicSize;
                // Project both map limits onto the camera axis. A safe-area offset
                // can put the centre outside the map on a narrow folded display.
                const float reliefAllowance=128;
                float radius=Bearing.Span(_realm.Width,_realm.WorldHeight).y*.5f;
                float along=_center.y-_realm.WorldHeight*.5f;
                float nearOffset=Cosine*((along-radius)*Slope-reliefAllowance);
                float farOffset=Cosine*((along+radius)*Slope+reliefAllowance);
                float depth=Mathf.Max(CameraHeight/Cosine,64-nearOffset);
                // Include the visible horizon even when the fitted, rotated
                // map is narrower than the physical screen. At the gate a
                // window-sized depth range also keeps the paving precise.
                if (_art.Campaign || _scale>=9f)
                {
                    float reach=halfHeight*Slope+reliefAllowance/Cosine;
                    depth=reach+64f;
                    nearOffset=-reach;
                    farOffset=reach;
                }
                float height=depth*Cosine;
                _camera.nearClipPlane=Mathf.Max(1,depth+nearOffset-32);
                _camera.farClipPlane=depth+farOffset+32;
                _camera.projectionMatrix=Matrix4x4.Ortho(-halfWidth,halfWidth,-halfHeight,halfHeight,
                    _camera.nearClipPlane,_camera.farClipPlane);
                var center=Bearing.Inverse(_center);
                var direction=new Vector3(-Bearing.Sin*Slope,-1,Bearing.Cos*Slope);
                _camera.transform.localRotation=Quaternion.LookRotation(direction,Vector3.up);
                _camera.transform.localPosition=new Vector3(center.x,0,-center.y)-direction*height;
                // Include entire overhanging models in the cull when the view
                // fits inside a single building. The raster projection and hit
                // testing still use the exact viewport.
                if(_scale>=9f)
                    _camera.cullingMatrix=Matrix4x4.Ortho(-halfWidth-12,halfWidth+12,
                        -halfHeight-12,halfHeight+12,_camera.nearClipPlane,_camera.farClipPlane)
                        *_camera.worldToCameraMatrix;
                else _camera.ResetCullingMatrix();
                Rebuild(sceneChanged);
                _camera.enabled=true;
            }
            // Advance after registering the latest viewport even during a long
            // drag. Newly prepared assets are swapped in on the next repaint.
            _streamChanged=_art.Pump();
            if (_ready)
            {
                var anchor=ScreenPoint(Bearing.Forward(_drawnBearing.Inverse(_drawn.center)));
                // Submit the actual on-screen rectangle. Scaling the GUI group by
                // VerticalScale/zoom clips its top and bottom on Android IMGUI.
                var extent=AtlasBearing.Pixels(_drawn.size,_scale);
                var view=new Rect(anchor-extent*.5f,extent);
                // A smaller or rotated stale frame would expose the GUI clear colour along its edges.
                // Retain it for the one repaint before the destination is rendered.
                var screen=new Rect(Vector2.zero,viewport.size);
                if(view.xMin>.01f || view.yMin>.01f || view.xMax<screen.xMax-.01f ||
                    view.yMax<screen.yMax-.01f || Bearing.Degrees!=_drawnBearing.Degrees)
                {
                    GUI.DrawTexture(screen,PresentedTarget(),ScaleMode.ScaleAndCrop,false);
                    return;
                }
                var matrix=GUI.matrix;
                try
                {
                    // The camera already rendered the current aspect. Only a stale
                    // texture during a turn needs S * R * inverse(S) around its pivot.
                    float turn=Bearing.Degrees-_drawnBearing.Degrees;
                    if(turn!=0f)
                    {
                        ApplyGroundTransform(anchor,turn);
                        var pivot=new Vector3(anchor.x,anchor.y,0);
                        GUI.matrix=GUI.matrix*Matrix4x4.Translate(pivot)*
                            Matrix4x4.Scale(new Vector3(1,_scale/AtlasBearing.VerticalScale(_scale),1))*
                            Matrix4x4.Translate(-pivot);
                    }
                    GUI.DrawTexture(view,PresentedTarget(),ScaleMode.StretchToFill,false);
                }
                finally { GUI.matrix=matrix; }
            }
        }

        internal bool DrawPausedFrame(Rect screen)
        {
            if(!_ready || _target==null || !_target.IsCreated()) return false;
            GUI.DrawTexture(screen,PresentedTarget(),ScaleMode.ScaleAndCrop,false);
            return true;
        }

        private static void Paint(Rect rect,Color color,float rounded=0)
        {
            ChibiTheme.Fill(rect,color,rounded);
        }

        private static void Line(Vector2 p,Vector2 q,float thickness,Color color)
        {
            Vector2 dir=q-p;
            float len=dir.magnitude;
            if (len<.05f) return;
            var old=GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg,p);
            Paint(new Rect(p.x,p.y-thickness/2,len,thickness),color);
            GUI.matrix=old;
        }

        // Rotate in map space first. Compressing before rotation would move
        // the streamed frame and the placement grid off their shared anchor.
        private void ApplyGroundTransform(Vector2 anchor,float degrees)
        {
            float ratio=AtlasBearing.VerticalScale(_scale)/_scale;
            if(ratio==1f && degrees==0) return;
            var pivot=new Vector3(anchor.x,anchor.y,0);
            GUI.matrix=GUI.matrix*Matrix4x4.Translate(pivot)*
                Matrix4x4.Scale(new Vector3(1,ratio,1))*
                Matrix4x4.Rotate(Quaternion.Euler(0,0,degrees))*Matrix4x4.Translate(-pivot);
        }

        private float PlacementFootprint(string kind) => kind=="base"
            ? (_realm.HasCampaignPlots ? 10f : CapitalSize[_realm.WorldIndex]*5)
            : _realm.SiteRadius*.22f;

        // Tick marks, arrow, drag target and placement framing share one radius.
        // Keep the handle reachable even at the minimum and maximum zoom.
        private static float RotationRing(float footprintPx,float zoom)
        {
            float ratio=AtlasBearing.VerticalScale(zoom)/zoom;
            return Mathf.Clamp(Mathf.Max(footprintPx*1.35f,zoom*2.6f),36f/ratio,Mathf.Min(132,92f/ratio));
        }

        internal Vector2 RotationReach(string kind,float zoom)
        {
            float r=RotationRing(PlacementFootprint(kind)*zoom,zoom);
            return AtlasBearing.Pixels(Vector2.one*(r*ArrowLength/zoom),zoom);
        }

        private const float ArrowLength=1.32f;

        private void DrawRotationGuides(Vector2 mapCenter,float degrees,float footprintPx,Color accent)
        {
            float elev=Height(mapCenter.x,mapCenter.y,0);
            Vector2 center=ScreenPoint(Project(mapCenter,elev));
            if(!OnScreen(center,120)) return;
            float r=RotationRing(footprintPx,_scale);
            float worldR=r/_scale;
            Color guideSoft=new Color(1f,.94f,.68f,.45f);
            Color guideMain=new Color(1f,.96f,.52f,.95f);
            GroundRing(center,r,guideSoft,1.5f);
            // Cardinal & 45-degree reference ticks in map space so they follow camera rotation and tilt.
            for(int deg=0;deg<360;deg+=45)
            {
                float a=deg*Mathf.Deg2Rad;
                Vector2 dir=new Vector2(-Mathf.Sin(a),Mathf.Cos(a));
                bool cardinal=deg%90==0;
                Vector2 inner=ScreenPoint(Project(mapCenter+dir*(worldR*(cardinal?.78f:.88f)),elev));
                Vector2 outer=ScreenPoint(Project(mapCenter+dir*(worldR*(cardinal?1.12f:1.04f)),elev));
                Line(inner,outer,cardinal?2f:1.2f,deg==0?Jade:guideSoft);
            }
            // 0-degree baseline reference ray.
            Vector2 baseEnd=ScreenPoint(Project(mapCenter+new Vector2(0,worldR),elev));
            Line(center,baseEnd,1.2f,new Color(Jade.r,Jade.g,Jade.b,.45f));
            // Active facing axis + perpendicular alignment line + arrowhead.
            float rad=degrees*Mathf.Deg2Rad;
            Vector2 fwd=new Vector2(-Mathf.Sin(rad),Mathf.Cos(rad));
            Vector2 right=new Vector2(Mathf.Cos(rad),Mathf.Sin(rad));
            Vector2 leftPt=ScreenPoint(Project(mapCenter-right*(worldR*.92f),elev));
            Vector2 rightPt=ScreenPoint(Project(mapCenter+right*(worldR*.92f),elev));
            Line(leftPt,rightPt,1.5f,new Color(accent.r,accent.g,accent.b,.55f));
            Vector2 backPt=ScreenPoint(Project(mapCenter-fwd*(worldR*.65f),elev));
            Vector2 tip=ScreenPoint(Project(mapCenter+fwd*(worldR*ArrowLength),elev));
            Line(backPt,tip,2.6f,guideMain);
            Vector2 screenDir=(tip-center).normalized;
            if(screenDir.sqrMagnitude>.01f)
            {
                Vector2 perp=new Vector2(-screenDir.y,screenDir.x);
                Line(tip,tip-screenDir*10+perp*5.5f,2.4f,guideMain);
                Line(tip,tip-screenDir*10-perp*5.5f,2.4f,guideMain);
                // Draggable golden handle at the tip of the facing ray.
                Circle(tip,8.5f,Ink,0);
                Circle(tip,6.2f,guideMain,0);
                _rotateCenterScreen=center;
                _rotateHandleScreen=tip;
                _rotateGuideFrame=Time.frameCount;
                // A radial offset would put the wide caption over an east-
                // or west-facing drag handle. Leave a full line above/below it.
                var caption=tip+new Vector2(screenDir.x*14,screenDir.y<-.1f?-23:23);
                Label(caption,$"{Mathf.RoundToInt(degrees)%360}°",guideMain,true);
            }
        }

        private void DrawRipples()
        {
            if(_ripples.Count==0) return;
            float now=Time.unscaledTime;
            for(int i=_ripples.Count-1;i>=0;i--)
            {
                float age=now-_ripples[i].Start;
                if(age>.48f){ _ripples.RemoveAt(i); continue; }
                float t=age/.48f;
                var p=ScreenPoint(PreviewFoot(_ripples[i].Map));
                if(!OnScreen(p,40)) continue;
                Color c=_ripples[i].Tint;
                c.a=(1-t)*.92f;
                GroundRing(p,Mathf.Lerp(6f,30f,t),c,Mathf.Lerp(3f,1.1f,t));
            }
        }

        private void GroundRing(Vector2 center,float radius,Color tint,float stroke)
        {
            var old=GUI.matrix;
            try
            {
                ApplyGroundTransform(center,0);
                Circle(center,radius,tint,stroke);
            }
            finally { GUI.matrix=old; }
        }

        private static void Circle(Vector2 center,float radius,Color color,float thickness)
        {
            var r=new Rect(center.x-radius,center.y-radius,2*radius,2*radius);
            if(thickness==0) ChibiTheme.Fill(r,color,radius);
            else GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,thickness,radius);
        }

        private void Label(Vector2 center,string name,Color color,bool necessary=false,int siteId=-1,int buildingId=-1)
        {
            if (string.IsNullOrEmpty(name) || !OnScreen(center,0)) return;
            int fontSize=14;
            // 奶白胶囊（70% 不透明）配深褐文字，不再用深色底压住地图。
            // 阵营色只留在左侧的小色块上。
            Color labelCloth = new Color32(255,251,229,179), labelInk = new Color32(81,36,18,255);
            float width=LabelWidth(name);
            var rect=new Rect(center.x-width*.5f,center.y-10,width,20);
            if (!necessary)
            {
                if (_captions.Count>55 || rect.x<0 || rect.xMax>_middle.x*2 || rect.y<0 || rect.yMax>_middle.y*2) return;
                foreach (var other in _captions) if (other.Overlaps(rect)) return;
            }
            _captions.Add(rect);
            if(siteId>=0)AddLabelHit(_siteLabels,siteId,center,width);
            if(buildingId>=0)AddLabelHit(_buildingLabels,buildingId,center,width);
            Paint(rect,labelCloth,5);
            Paint(new Rect(rect.x+6,rect.y+5,10,10),color,3);
            _style??=new GUIStyle(GUI.skin.label)
            {
                alignment=TextAnchor.MiddleCenter, font=GameSkin.Font,
                clipping=TextClipping.Clip, wordWrap=false, richText=false,
                padding=new RectOffset(0,0,0,0)
            };
            // NameFlag uses the small body face. Do not inherit it after an overview.
            _style.font=GameSkin.Font;
            ChibiTheme.SetFace(_style,fontSize,small:GameSkin.Body);
            _style.normal.textColor=labelInk;
            GUI.Label(new Rect(rect.x+18,rect.y,rect.width-20,rect.height),name,_style);
        }

        // The wheat and coin icons carry the same meaning as the stock bar.
        // Keep an independent face so a flag or a viewport change cannot alter it.
        private void DepositLabel(Vector2 center,int id,bool depleted)
        {
            if(!OnScreen(center,0))return;
            float width=depleted?102:60;
            var plate=new Rect(center.x-width*.5f,center.y-11,width,22);
            _captions.Add(plate);
            if(!depleted)AddLabelHit(_resourceLabels,id,center,width);
            Paint(plate,new Color32(255,251,229,218),6);
            ChibiTheme.Icon(new Rect(plate.x+2,plate.y+1,20,20),id==0?0:3);
            _depositStyle??=new GUIStyle(GUI.skin.label)
            {
                alignment=TextAnchor.MiddleCenter, font=GameSkin.Body, fontSize=14,
                clipping=TextClipping.Clip, wordWrap=false, richText=false, padding=new RectOffset()
            };
            _depositStyle.normal.textColor=depleted?new Color32(109,94,78,255):new Color32(81,36,18,255);
            GUI.Label(new Rect(plate.x+21,plate.y,width-22,plate.height),
                depleted?ResourceNames[id]+"已采尽":ResourceNames[id],_depositStyle);
        }

        private void Connections()
        {
            foreach (var c in _art==null ? _realm.Cells : _window)
            {
                if (c.Links==null || c.Id!=_selected && c.Id!=_origin &&
                    (c.Owner!=_realm.Player || c.ResourceXY==null || c.ResourceXY.Length<6)) continue;
                Vector2 src=ScreenPoint(SitePoint(c));
                if (!OnScreen(src,200)) continue;
                foreach(int id in c.Links)
                {
                    if (!Exists(id)) continue;
                    var other=_realm.Cells[id];
                    Vector2 dest=ScreenPoint(SitePoint(other));
                    Vector2 off=(dest-src).normalized*8;
                    if ((dest-src).sqrMagnitude<324) continue;
                    var line=c.Id==_selected ? new Color32(255,218,139,204) : new Color32(128,226,204,166);
                    Line(src+off,dest-off,3,new Color32(27,42,33,157));
                    Line(src+off,dest-off,1.25f,line);
                }
            }
        }

        private static float LabelWidth(string text) => 14*text.Length+31;

        // In the north-up view the approach and the garrison stand in front of
        // the building. Reserve the space above its roof and strength bar even
        // after capture so the label and its touch target stay in one place.
        private static Vector2 SiteCaption(Rect body,Vector2 foot,float width,Vector2 viewport)
        {
            float half=Mathf.Min(width*.5f+3,viewport.x*.5f);
            float x=Mathf.Clamp(body.center.x,half,viewport.x-half);
            float top=Mathf.Min(body.y-16,foot.y-48);
            if(top>=84) return new Vector2(x,top);

            // The roof is under the HUD. Prefer the side with room, keeping
            // the full 26-unit hit box away from both the door and the bar.
            float left=Mathf.Min(body.x,foot.x-21)-half-4;
            float right=Mathf.Max(body.xMax,foot.x+21)+half+4;
            float y=Mathf.Max(84,body.y+12);
            if(right+half<=viewport.x && (left<half || x<=viewport.x*.5f))return new Vector2(right,y);
            if(left>=half)return new Vector2(left,y);
            return new Vector2(x,Mathf.Max(84,body.yMax+16));
        }

        private void Pin(Province c,bool priority)
        {
            if(!InSight(c.Id))return;
            Vector2 p=ScreenPoint(SitePoint(c));
            if (!OnScreen(p,12)) return;
            bool focus=c.Id==_selected;
            int owner=c.Owner;
            WorldSite kind=c.Site;
            bool own=owner==_realm.Player;
            if (kind==WorldSite.Clearing && owner<0 && !focus) return;
            if (kind==WorldSite.Clearing && own && IsHome(c) && _realm.Buildings.Exists(b=>b.Kind=="base")) return;
            bool outlaws=kind==WorldSite.Mountain || kind==WorldSite.Bandits || kind==WorldSite.Stronghold ||
                kind==WorldSite.Pirates;
            bool stale=Fog && !c.Visible && c.Known;
            Color color=_realm.WatchWorld ? WatchColor(owner) : own ? Jade : (outlaws || owner>=0) ? Hostile : Neutral;
            if (!_realm.WatchWorld && owner>=0 && !own && _realm.Allied(_realm.Player,owner))
                color=AlliedBlue;
            if(owner>=0&&Layer!=MapLayer.Natural)color=WatchColor(owner);
            if(stale) color=Color.Lerp(color,Neutral,.62f);
            if (!_realm.DirectControl && c.Id==_realm.Topic) Circle(p,8,Gold,1.25f);
            if ((focus || c.Id==_origin) && !_realm.DirectControl)
            {
                float rad=Mathf.Clamp(_scale*(_art?.Scale??1)*5.9f,10,40);
                Circle(p,rad+1.5f,Ink,4);
                Circle(p,rad,focus?Gold:Jade,2);
            }
            if (IsHome(c) && ShowCamp && _detail[c.Id] && _ready)
            {
                var tag=p-Vector2.up*(6*LocalScale*AtlasBearing.VerticalScale(_scale)+14);
                Label(tag,"营地 · 点此建城",Jade,true);
                AddLabelHit(_campLabels,c.Id,tag,139);
                return;
            }
            if (!_detail[c.Id] || !_ready)
            {
                Circle(p,5.8f,Ink,0);
                Circle(p,3.9f,color,0);
            }
            if (!priority && _scale*(_art?.Scale??1)<1.55f) return;
            if (IsHome(c) && !c.Capital && _scale*(_art?.Scale??1)<4f) return;
            bool isSeat=c.Capital;
            string title=kind==WorldSite.Clearing && own && !isSeat ? "出生地" : c.Name;
            if(c.Borough>0)title+=" · "+c.Borough+"级分城";
            if (!_realm.DirectControl && c.Id==_realm.Topic) title="议题 · "+title;
            if (stale) title+=" · 旧报";
            if (_realm.HasCampaignPlots && isSeat && (IsHome(c) || Founder(c)!=null) && _detail[c.Id])
            {
                // Leave the golden roof and the archway visible. Keep the title above
                // the projected building while preserving the original click bounds.
                var anchor=p-Vector2.up*(13.5f*AtlasBearing.VerticalScale(_scale)+13);
                foreach(var hit in _siteHits)
                    if(hit.Id==c.Id)
                    {
                        anchor=ScreenPoint(new Vector2(hit.Body.center.x,hit.Body.yMin))-Vector2.up*16;
                        break;
                    }
                if(owner>=0&&_scale>=3&&_realm.Powers[owner].Name!=c.Name)title=_realm.Powers[owner].Name+" · "+title;
                if (OnScreen(anchor,0)) Label(anchor,title,focus?Gold:color,focus,c.Id);
                return;
            }
            string text=isSeat && owner>=0 && _realm.Powers[owner].CustomName ? title : HanStyle.Text(title);
            float width=LabelWidth(text);
            var caption=p+Vector2.up*15f;
            if(_detail[c.Id] && (_realm.HasCampaignPlots || kind is WorldSite.Pass or WorldSite.City))
            {
                foreach(var hit in _siteHits)
                {
                    if(hit.Id!=c.Id) continue;
                    var a=ScreenPoint(hit.Body.min);
                    var b=ScreenPoint(hit.Body.max);
                    caption=SiteCaption(new Rect(a,b-a),p,width,_middle*2);
                    break;
                }
            }
            if (owner>=0 && _detail[c.Id] && _scale*(_art?.Scale??1)>=(isSeat?3f:5f))
                NameFlag(p+new Vector2(-Mathf.Clamp(_scale*(_art?.Scale??1)*7,24,80),-24),
                    _realm.Powers[owner].CustomName ? _realm.Powers[owner].Name : HanStyle.Text(_realm.Powers[owner].Name),color,
                    new Rect(caption.x-width*.5f,caption.y-13,width,26));
            Label(caption,text,focus?Gold:color,focus,c.Id);
        }

        // A projected name-bearing pennant shares the city's world anchor, remains
        // readable at mobile resolution, and needs no per-faction texture or material.
        private void NameFlag(Vector2 basePoint,string name,Color color,Rect caption)
        {
            float width=Mathf.Clamp(name.Length*12+18,48,126);
            var cloth=new Rect(basePoint.x,basePoint.y-44,width,27);
            if(cloth.Overlaps(caption))
            {
                float left=caption.xMin-width-6;
                basePoint.x=left>=0 ? left : caption.xMax+6;
                if(basePoint.x+width>_middle.x*2)return;
                cloth.x=basePoint.x;
            }
            Paint(new Rect(basePoint.x-2,basePoint.y-49,3,52),Gold);
            Paint(cloth,Gold,2);
            Paint(new Rect(cloth.x+1,cloth.y+1,width-2,25),new Color32(27,65,59,255),2);
            _style??=new GUIStyle(GUI.skin.label) {font=GameSkin.Font,richText=false,wordWrap=false,
                clipping=TextClipping.Clip,padding=new RectOffset(0,0,0,0)};
            _style.alignment=TextAnchor.MiddleCenter;
            ChibiTheme.SetFace(_style,12,small:GameSkin.Body);
            _style.normal.textColor=color;
            GUI.Label(cloth,name,_style);
            _captions.Add(cloth);
        }

        // Use the same legs and arrival times as RealmOrders. No tactical match is created.
        private Color WatchColor(int side) => side<0 ? Neutral :
            Color.HSVToRGB(Mathf.Repeat(side*.618034f+.46f,1),.63f,1);

        private void WatchOverlay()
        {
            if(Overview&&!Fog) foreach(var f in _realm.Powers)
            {
                if(!f.Active) continue;
                var p=ScreenPoint(SitePoint(_realm.Cells[f.Capital]));
                if(!OnScreen(p,4)) continue;
                Circle(p,4,Ink,0);
                Circle(p,f.Founded ? 3 : 2,WatchColor(_realm.Cells[f.Capital].Owner),0);
            }
            foreach(var job in _realm.Jobs)
            {
                if(job.Kind!="move"||!MarchVisible(job)) continue;
                var a=ScreenPoint(SitePoint(_realm.Cells[job.At]));
                var b=ScreenPoint(SitePoint(_realm.Cells[job.Next]));
                var point=Vector2.Lerp(a,b,_realm.MarchProgress(job,_clock));
                if(job.Track!=null&&job.Track.Length>=4)
                {
                    _realm.FieldPosition(job,_clock,out float mx,out float my);
                    point=ScreenPoint(WatchFoot(new Vector2(mx,my),out _));
                }
                if(!OnScreen(point,16)) continue;
                var color=WatchColor(job.Side);
                if(Layer==MapLayer.Army&&(!Fog||job.Side==_realm.Player))
                {
                    if(job.Track!=null&&job.Track.Length>=4)
                    {
                        var last=ScreenPoint(PreviewFoot(new Vector2(job.Track[0],job.Track[1])));
                        int step=2*Math.Max(1,job.Track.Length/128);
                        for(int k=2;k<job.Track.Length-1;k+=step)
                        {
                            var next=ScreenPoint(PreviewFoot(new Vector2(job.Track[k],job.Track[k+1])));
                            Line(last,next,1.5f,color);last=next;
                        }
                    }
                    else Line(point,b,1.5f,color);
                    if(job.ContactTime>0)Circle(point,9,Hostile,2);
                }
                else if(!Fog&&!Overview&&(job.Track==null||job.Track.Length==0)) Line(point,b,1.5f,color);
                Circle(point,Overview ? 2.5f : 4,color,0);
                if(!Overview)
                {
                    long eta=Math.Max(0,job.Due-_realm.Time);
                    string tag=_realm.Powers[job.Side].Name+" · 兵力 "+job.Number+(job.ContactTime>0?"":eta>0?" · "+eta+"秒":"");
                    Label(point+Vector2.down*15,tag,color);
                    if(job.ContactTime>0 && Exists(job.To))
                    {
                        string cue=_realm.CombatSummary(job,_realm.Cells[job.To]);
                        if(cue!="") Label(point+Vector2.down*35,cue,Gold,true);
                    }
                }
            }
            for(int i=_realm.Clashes.Count-1;i>=0;i--)
            {
                var c=_realm.Clashes[i];
                if(_clock-c.Tick>180) break;
                if(!InSight(c.Site))continue;
                var point=ScreenPoint(SitePoint(_realm.Cells[c.Site]));
                if(!OnScreen(point,20)) continue;
                Circle(point,Overview ? 6 : 13,Hostile,2);
                if(!Overview) Label(point+Vector2.up*34,
                    _realm.Powers[c.Side].Name+(c.Owner==c.Side ? " 攻下 " : " 受阻 ")+c.Sent+" 对 "+c.Defenders,Gold,true);
            }
        }

        private void Overlay()
        {
            _captions.Clear(); _resourceLabels.Clear(); _campLabels.Clear(); _siteLabels.Clear(); _buildingLabels.Clear();countryNames.Clear();
            if (_realm.WatchWorld && HideWatchLabels) return;
            StrategicLabels();
            if(!_placing&&Map!=null)
            {
                if(Layer==MapLayer.Army){WatchOverlay();return;}
                if(Layer==MapLayer.Resources)return;
            }
            Province home=Exists(_realm.Local.Capital)?_realm.Cells[_realm.Local.Capital]:null;
            if (_realm.WatchWorld)
            {
                WatchOverlay();
                if (Overview) return;
            }
            if (Overview)
            {
                // Pins for several hundred provinces would cover roads and rivers.
                if (home!=null)
                {
                    var p=ScreenPoint(SitePoint(home));
                    if (OnScreen(p,0))
                    {
                        Circle(p,7,Ink,0);
                        Circle(p,5,Jade,0);
                        Label(p-Vector2.up*18,_realm.Local.Founded ? "主城" : "营地",Jade,true);
                    }
                }
                if (Exists(_selected) && _selected!=_realm.Local.Capital)
                    Pin(_realm.Cells[_selected],true);
                return;
            }
            if (!_placing && !_realm.DirectControl && !_realm.WatchWorld) Connections();
            DrawRipples();
            if (_realm.DirectControl) DirectOverlay();
            if (home!=null && IsHome(home) && home.ResourceXY!=null && home.ResourceXY.Length>=6)
            {
                if (!_placing)
                    for(int i=0;i<Math.Min(4,_realm.Local.Workers);i++)
                    {
                        if (!_workersDrawn[i]) continue;
                        var at=ScreenPoint(WorkerPoint(home,i));
                        if (!OnScreen(at,0)) continue;
                        if (i==_worker)
                        {
                            Circle(at,Mathf.Max(10,_scale*LocalScale*2.2f),Gold,2);
                            int task=_realm.WorkerResource(i);
                            Label(at+Vector2.up*17,"农民 "+(i+1)+(task<0 ? " · 待命" : " · "+ResourceNames[task]),Gold,true);
                        }
                    }
                if (_placing && !_realm.FreePlacement) HighlightArea(home);
                if (_placing || _scale*LocalScale>=.75f)
                {
                    for (int j=0;j<3;j++)
                    {
                        var p=ScreenPoint(ResourcePoint(home,j));
                        if (!OnScreen(p,0)) continue;
                        bool depleted=_realm.GatherLeftAt(home.Id,j)<=0;
                        foreach(var hit in _resourceHits)
                            if(hit.Id==j) { p.y=ScreenPoint(hit.Body.min).y-13; break; }
                        DepositLabel(p,j,depleted);
                    }
                }
                if (_placing)
                {
                    Vector2 a=ScreenPoint(Project(new Vector2(home.X,home.Y),home.Elevation));
                    Vector2 b=ScreenPoint(Project(_candidate,Height(_candidate.x,_candidate.y,home.Elevation)));
                    bool clear=RealmState.IsClearing(_blueprint);
                    bool occupied=_valid && _realm.Survey(_blueprint,(int)_candidate.x,(int)_candidate.y).Count>0;
                    Color tint=_valid?(occupied?Gold:Jade):Hostile;
                    float radius=PlacementRadius*_scale;
                    if(!_realm.FreePlacement)
                    {
                        GroundRing(a,radius+1,Ink,4);
                        GroundRing(a,radius,Gold,2);
                    }
                    float footprint=(clear?RealmState.ClearRadius(_blueprint):PlacementFootprint(_blueprint))*_scale;
                    GroundRing(b,Mathf.Max(8,footprint),tint,2.5f);
                    if(!clear && ShowRotationGuide) DrawRotationGuides(_candidate,BuildFacing,footprint,tint);
                    Line(b-Vector2.right*7,b+Vector2.right*7,2,tint);
                    Line(b-Vector2.up*7,b+Vector2.up*7,2,tint);
                    var tag=b-Vector2.up*Mathf.Clamp(footprint+26,34,115);
                    if(!clear && _cityPreview!=null && _cityPreview.activeSelf)
                    {
                        var mesh=_cityPreview.GetComponent<MeshFilter>();
                        if(mesh!=null && mesh.sharedMesh!=null)
                        {
                            var body=ModelHit(-1,mesh).Body;
                            float above=ScreenPoint(body.min).y-15;
                            float below=ScreenPoint(body.max).y+15;
                            if(above>=76)tag.y=above;
                            else if(below<=_middle.y*2-89)tag.y=below;
                            else tag.y=76;
                        }
                    }
                    if(!ShowRotationGuide || clear)
                        Label(tag,_valid?(clear?"开垦范围":occupied?"先清障再建造":"拖动选址"):"拖动调整",tint,true);
                    return;
                }
            }
            if (Exists(_selected)) Pin(_realm.Cells[_selected],true);
            if (_origin!=_selected && Exists(_origin)) Pin(_realm.Cells[_origin],true);
            foreach(var cell in _art==null ? _realm.Cells : _window)
                if (cell.Id!=_selected && cell.Id!=_origin)
                    Pin(cell,false);
            if(_realm.WatchWorld) return;
            foreach(var job in _realm.Jobs)
            {
                if(_realm.DirectControl) continue;
                if (job.Side!=_realm.Player || job.Kind!="move" || !Exists(job.At) || !Exists(job.Next)) continue;
                Vector2 src=ScreenPoint(SitePoint(_realm.Cells[job.At]));
                Vector2 dest=ScreenPoint(SitePoint(_realm.Cells[job.Next]));
                Line(src,dest,2,Jade);
                var p=Vector2.Lerp(src,dest,.38f);
                Circle(p,5,Gold,0);
                Label(p+Vector2.down*15,"行军 "+job.Number,Gold);
            }
        }

        public void Draw(Rect viewport,Vector2 center,float scale,int selected,int origin,bool placing,Vector2 candidate,int worker=-1,double clock=0,string blueprint="base")
        {
            if (_disposed || Event.current.type!=EventType.Repaint || viewport.width<1 || viewport.height<1) return;
            _middle=viewport.size*.5f;
            _center=center;
            _scale=Mathf.Clamp(scale,.01f,120);
            _selected=selected;
            _origin=origin;
            _worker=-1; _pawnSelection=worker;
            if(clock>_clock) _watchMotion+=Time.unscaledDeltaTime;
            _clock=clock; _blueprint=blueprint;
            _placing=placing;
            _candidate=candidate;
            _valid=placing && string.IsNullOrEmpty(_realm.CanBuildWorld(blueprint,(int)candidate.x,(int)candidate.y));
            GUI.BeginGroup(viewport);
            try
            {
                Paint(new Rect(Vector2.zero,viewport.size),new Color32(188,201,126,255));
                if (_art!=null)
                {
                    try { UpdateView(viewport); }
                    catch(Exception e) { Fallback(e); }
                }
                if(_realm.LivingWorld && _art!=null && Event.current.type==EventType.Repaint) DrawSky(viewport.size);
                _rotateGuideFrame=-1;
                Overlay();
                if (_art==null) Label(new Vector2(_middle.x,13),"三维地图加载失败，已切换简图",Gold,true);
            }
            finally { GUI.EndGroup(); }
        }

#if UNITY_STANDALONE_OSX
        RenderTexture _framed, _presented;
#endif
        RenderTexture PresentedTarget()
        {
#if UNITY_STANDALONE_OSX
            if(_presented!=null && _presented.IsCreated()) return _presented;
            // Use the bearing that produced the pixels, including the single
            // repaint where the camera request is newer than the texture.
            var material=_art.WindowSky(_drawn,_drawnBearing);
            if(material==null) return _presented=_target;
            if(_framed==null)
            {
                var desc=_target.descriptor;
                desc.depthBufferBits=0;
                desc.msaaSamples=1;
                _framed=new RenderTexture(desc){name="全境与云海",wrapMode=TextureWrapMode.Clamp};
            }
            var previous=RenderTexture.active;
            try { Graphics.Blit(_target,_framed,material,0); }
            finally { RenderTexture.active=previous; }
            return _presented=_framed;
#else
            return _target;
#endif
        }

        private void ReleaseTarget()
        {
#if UNITY_STANDALONE_OSX
            _presented=null;
            if(_framed!=null)
            {
                _framed.Release();
                Object.Destroy(_framed);
                _framed=null;
            }
#endif
            _ready=false;
            if (_camera!=null) { _camera.enabled=false; _camera.targetTexture=null; }
            if (_target!=null)
            {
                _target.Release();
                Object.Destroy(_target);
                _target=null;
            }
        }

        private void Fallback(Exception e)
        {
            Debug.LogWarning("全境地图资源载入失败，切换简图。"+e);
            ReleaseArt();
        }

        private void ReleaseArt()
        {
            RenderPipelineManager.endCameraRendering-=OnRendered;
            ReleaseTarget();
            if (_root!=null) { _root.SetActive(false); Object.Destroy(_root); _root=null; }
            _camera=null;
            _instances.Clear();_renderers.Clear();
            foreach(var local in _locals.Values) local.Rig.Release();
            _locals.Clear(); _neutralSites.Clear(); _battleSites.Clear();
            _actors.Clear();_routes.Clear();ClearCombat();
            if(_actorMaterial!=null) Object.Destroy(_actorMaterial);
            _actorMaterial=null;
            if(_routeMaterial!=null) Object.Destroy(_routeMaterial);
            _routeMaterial=null;
            _contacts.Clear();
            if(_shadeMesh!=null) Object.Destroy(_shadeMesh);
            _shadeMesh=null;
            _shadeObject=null;
            if(_contactMaterial!=null) Object.Destroy(_contactMaterial);
            if(_contactMesh!=null) Object.Destroy(_contactMesh);
            _contactMaterial=null; _contactMesh=null;
            _art?.Dispose();
            _art=null;
            if (_previewTint!=null) { Object.Destroy(_previewTint); _previewTint=null; }
            if (_buildArea!=null) { Object.Destroy(_buildArea); _buildArea=null; }
            _cityPreview=null; _previewSource=null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed=true;
            if(provinces!=null)Object.Destroy(provinces);
            if(heraldry!=null)Object.Destroy(heraldry);
            ReleaseArt();
        }
    }
}
