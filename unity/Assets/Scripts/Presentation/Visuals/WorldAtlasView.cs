using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Simulation;
using Object = UnityEngine.Object;

namespace Zhulu.Presentation
{
    /// <summary>Isolated 3D strategic map. All interaction uses the same design projection as the RT.</summary>
    internal sealed partial class WorldAtlasView : IDisposable
    {
        private const int AtlasLayer = 30, FogWidth = 300, FogHeight = 200;
        private const float Slope = .82f;
        private const float CameraHeight = 1550;
        private static readonly float Cosine = 1f / Mathf.Sqrt(1f + Slope * Slope);
        private static readonly Color Gold = new Color32(255,212,117,255);
        private static readonly Color Jade = new Color32(116,246,203,255);
        private static readonly Color Hostile = new Color32(255,136,96,255);
        private static readonly Color Neutral = new Color32(242,231,199,255);
        private static readonly Color OldReport = new Color32(173,187,182,250);
        private static readonly Color Ink = new Color32(19,38,36,225);
        private static readonly string[] Resources3D = {"Food","Wood","Ore"};
        private static readonly string[] ResourceNames = {"粮","木","铁"};
        private static readonly Color[] ResourceColors = {Gold, Jade, new Color32(196,216,250,255)};
        private static readonly float[] CapitalSize = {1.82f,1.25f,.97f,.67f,.57f};

        private readonly RealmState _realm;
        private readonly byte[] _visibility;
        private readonly bool[] _detail;
        private readonly List<MeshFilter> _instances = new List<MeshFilter>(64);
        private readonly HashSet<int> _revealBuckets=new HashSet<int>();
        private readonly List<Rect> _captions = new List<Rect>(56);
        private readonly List<Province> _discovered = new List<Province>(64);
        private readonly List<Province> _window = new List<Province>(48);
        private int _observed = -1, _siteSignature;
        private bool _streamChanged;
        private readonly Color32[] _fog = new Color32[FogWidth * FogHeight];
        private GameObject _root;
        private WorldArt _art;
        private Camera _camera;
        private RenderTexture _target;
        private Texture2D _fogTexture, _buildArea;
        private GameObject _cityPreview;
        private Material _previewTint;
        private int _previewHome = -1;
        private GUIStyle _style;
        private int _used, _signature, _selected, _origin;
        private int _worker = -1;
        private readonly bool[] _workersDrawn = new bool[4];
        private bool _disposed, _ready, _placing, _valid;
        private Vector2 _middle, _center, _candidate;
        private float _scale;
        private Rect _drawn, _requested;

        public bool HasArt => _art != null;

        public WorldAtlasView(RealmState realm,ArtCatalog catalog)
        {
            _realm = realm;
            if (catalog==null) catalog=Resources.Load<ArtCatalog>(ArtCatalog.FieldResource);
            if(catalog!=null && catalog.HanModelMaterial!=null)
            {
                _actorMaterial=new Material(catalog.HanModelMaterial){name="全境角色"};
                // This isolated camera sits 1550 units above its ground. Its
                // actors must not inherit the battlefield's 245-unit fog cutoff.
                _actorMaterial.SetFloat("_FogStrength",0);
            }
            _visibility = new byte[realm.Cells.Count];
            _detail = new bool[realm.Cells.Count];
            try
            {
                // The tactical camera may still exist during a live front. Keep this entire
                // scene outside its frustum and use a dedicated layer for the atlas camera.
                _root = new GameObject("九州全境") {layer=AtlasLayer};
                _root.transform.position = new Vector3(0,4096,0);
                _fogTexture = new Texture2D(FogWidth,FogHeight,TextureFormat.RGBA32,false,true)
                { name="全境探索", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear };
                _art = new WorldArt(realm.WorldIndex,_root.transform,catalog,_fogTexture,realm.Cells[realm.Local.Capital],realm.WorldUnit);

                var go = new GameObject("全境相机") {layer=AtlasLayer};
                go.transform.SetParent(_root.transform,false);
                go.transform.localRotation = Quaternion.LookRotation(new Vector3(0,-1,Slope),Vector3.up);
                _camera = go.AddComponent<Camera>();
                _camera.enabled = false;
                _camera.orthographic = true;
                _camera.cullingMask = 1 << AtlasLayer;
                _camera.nearClipPlane = 1f;
                _camera.farClipPlane = 3600f;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = Ink;
                _camera.allowHDR = _camera.useOcclusionCulling = false;
                // RenderGraph must match the actual sample count even on GPUs without 2x MSAA.
                _camera.allowMSAA = false;
                RenderPipelineManager.endCameraRendering += OnRendered;
            }
            catch (Exception e) { Fallback(e); }
        }

        private void OnRendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            _drawn = _requested;
            _ready = true;
            _camera.enabled = false;
        }

        public static Vector2 Project(Vector2 point,float elevation) =>
            new Vector2(point.x,point.y - Slope * elevation);

        private float Height(float x,float y,float fallback) => _art == null ? fallback : _art.Height(x,y,fallback);
        private int Owner(Province c) => c.Visible ? c.Owner : c.LastOwner;
        private static WorldSite Site(Province c) => c.Visible ? c.Site : c.LastSite;

        private RealmPower Founder(Province c)
        {
            if (!c.Visible || !c.Capital || c.Owner < 0 || c.Owner >= _realm.Powers.Count) return null;
            var f = _realm.Powers[c.Owner];
            return f.Founded && f.Capital==c.Id && c.ResourceXY != null && c.ResourceXY.Length>=6 ? f : null;
        }

        private Vector3 WorldPos(Province c)
        {
            var f = Founder(c);
            return f == null ? new Vector3(c.X,c.Elevation,-c.Y)
                : new Vector3(f.HomeX,Height(f.HomeX,f.HomeY,c.Elevation),-f.HomeY);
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

        private Vector2 ScreenPoint(Vector2 design) => _middle + (design-_center)*_scale;
        private bool OnScreen(Vector2 p,float padding) => p.x>=-padding && p.y>=-padding &&
            p.x<=_middle.x*2+padding && p.y<=_middle.y*2+padding;
        private bool Exists(int at) => (uint)at < (uint)_realm.Cells.Count;

        private void UpdateFog()
        {
            Array.Clear(_fog,0,_fog.Length);
            float radius = _art.Scale / _realm.WorldUnit * 16;
            foreach (var cell in _discovered)
            {
                int reveal = _visibility[cell.Id];
                if (reveal==0) continue;
                float cx=cell.X*.25f-.5f, cy=cell.Y*.25f-.5f;
                int x0=Mathf.Max(0,Mathf.FloorToInt(cx-radius)), x1=Mathf.Min(FogWidth-1,Mathf.CeilToInt(cx+radius));
                int y0=Mathf.Max(0,Mathf.FloorToInt(cy-radius)), y1=Mathf.Min(FogHeight-1,Mathf.CeilToInt(cy+radius));
                for (int y=y0;y<=y1;y++)
                    for (int x=x0;x<=x1;x++)
                    {
                        int at = y*FogWidth+x;
                        float d2=((x-cx)*(x-cx)+(y-cy)*(y-cy))/(radius*radius);
                        byte value=(byte)(reveal*Mathf.Clamp01((1-d2)*1.5f));
                        if (value > _fog[at].r) _fog[at]=new Color32(value,0,0,255);
                    }
            }
            _revealBuckets.Clear();
            foreach(var pawn in _realm.Pawns)
            {
                _realm.PawnPosition(pawn,_realm.Time,out float px,out float py);
                int bucket=(int)(py/12)*100+(int)(px/12);
                if(pawn.Kind!=WorldPawnKind.Scout && !_revealBuckets.Add(bucket)) continue;
                float cx=px*.25f,cy=py*.25f,r=pawn.Kind==WorldPawnKind.Scout?13.5f:6f;
                for(int y=Mathf.Max(0,(int)(cy-r));y<=Mathf.Min(FogHeight-1,(int)(cy+r));y++)
                    for(int x=Mathf.Max(0,(int)(cx-r));x<=Mathf.Min(FogWidth-1,(int)(cx+r));x++)
                    {
                        int at=y*FogWidth+x;
                        byte value=(byte)(255*Mathf.Clamp01((1-((x-cx)*(x-cx)+(y-cy)*(y-cy))/(r*r))*2));
                        if(value>_fog[at].r) _fog[at]=new Color32(value,0,0,255);
                    }
            }
            _fogTexture.SetPixels32(_fog);
            _fogTexture.Apply(false,false);
        }

        // Only active, large-enough models acquire a renderer. Every instance shares a
        // mesh and palette with the terrain decoration, never a cloned material.
        private void Instance(string name,Vector3 point,float size,float yaw=0)
        {
            if (!_art.ReadyAt(point.x,-point.z)) return;
            Mesh mesh = _art.MeshFor(name);
            if (mesh==null) return;
            MeshFilter slot;
            if (_used == _instances.Count)
            {
                var go=new GameObject("全境模型") {layer=AtlasLayer};
                go.transform.SetParent(_root.transform,false);
                slot=go.AddComponent<MeshFilter>();
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=_art.ModelMaterial;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                _instances.Add(slot);
            }
            else slot=_instances[_used];
            _used++;
            slot.sharedMesh=mesh;
            slot.transform.localPosition=point;
            slot.transform.localRotation=Quaternion.Euler(0,yaw,0);
            slot.transform.localScale=Vector3.one*size;
            if (!slot.gameObject.activeSelf) slot.gameObject.SetActive(true);
            Contact(slot);
        }

        private bool IsHome(Province c) => c.Visible && c.Owner==_realm.Player && _realm.Local.Capital==c.Id;

        private Vector3 WorkerPosition(Province c,int worker)
        {
            var pos=WorldPos(c);
            float s=_art?.Scale??1f;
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
                Vector2 delta=(point-WorkerPoint(home,i))*scale+Vector2.up*(_art.Scale*scale*2.5f);
                float width=Mathf.Max(19f,_art.Scale*scale*2.5f), height=Mathf.Max(24f,_art.Scale*scale*4f);
                float distance=delta.x*delta.x/(width*width)+delta.y*delta.y/(height*height);
                if (distance<=1 && distance<best) { found=i; best=distance; }
            }
            return found;
        }

        private float LocalScale => _realm.FoundRadius / 8f;
        private bool ShowCamp => _realm.DirectControl && !_placing && !_realm.Local.Founded &&
            !_realm.Buildings.Exists(b=>b.Kind=="base");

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
                Instance(Resources3D[j],new Vector3(x,Height(x,y,c.Elevation),-y),s*(j==1?1.78f:1.93f),j==0 ? -13 : j==1 ? 16 : -10);
                if (_used>beforeResource) _resourceHits.Add(ModelHit(j,_instances[_used-1]));
            }
            if (_placing || _realm.DirectControl) return;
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

        private void Rebuild()
        {
            _art.BeginView(_requested,_scale);
            _window.Clear();
            foreach(var c in _discovered)
                if (OnScreen(ScreenPoint(SitePoint(c)),Mathf.Max(24,36*_art.Scale*_scale)))
                    _window.Add(c);
            UpdatePreview();
            _used=0; _contactCount=0;
            _pawnHits.Clear(); _buildingHits.Clear(); _siteHits.Clear(); _resourceHits.Clear();
            Array.Clear(_workersDrawn,0,_workersDrawn.Length);
            Array.Clear(_detail,0,_detail.Length);
            // Near the end of an epic game a full overview could expose 700+ models.
            // Prioritize the local view, then occupied/known places. Distant sites retain pins.
            for(int pass=0;_art.Detailed && pass<2;pass++) foreach(var c in _window)
            {
                if (!c.Known && !c.Visible) continue;
                bool home=IsHome(c), priority=home||c.Id==_selected||c.Id==_origin;
                if ((pass==0)!=priority) continue;
                float sc=_art.Scale;
                if (!priority && (_used>=140 || sc*_scale<.89f)) continue;
                Vector2 pixel=ScreenPoint(SitePoint(c));
                if (!OnScreen(pixel,sc*_scale*(home?36:23))) continue;
                var pos=WorldPos(c);
                if (home) HomeDetails(c,pos);
                var site=Site(c);
                bool founding=Founder(c)!=null;
                if (site==WorldSite.Clearing && !founding)
                {
                    if (home && ShowCamp)
                    {
                        int start=_used;
                        Instance("Village",pos,.9f*LocalScale,-12);
                        if (_used>start)
                        {
                            _detail[c.Id]=true;
                            _siteHits.Add(ModelHit(c.Id,_instances[_used-1]));
                        }
                    }
                    continue;
                }
                string model;
                float size, yaw;
                if (site==WorldSite.Clearing || (site==WorldSite.City && founding))
                {
                    model="City"; size=CapitalSize[_realm.WorldIndex]; yaw=0;
                }
                else
                {
                    model=site.ToString();
                    string authored=_art.SiteModel(c.Id);
                    if (site==WorldSite.Ferry && authored=="Harbor") model=authored;
                    bool original=authored==model;
                    size=original ? _art.SiteScale(c.Id) : sc*1.65f;
                    yaw=original ? _art.SiteYaw(c.Id) : 0;
                }
                if (size<=0) continue;
                int before=_used;
                Instance(model,pos,size,yaw);
                _detail[c.Id]=_used>before;
                if (_used>before) _siteHits.Add(ModelHit(c.Id,_instances[_used-1]));
                if (_scale*size>5f && c.Visible && c.Owner>=0 && _used<144 && !c.Capital)
                {
                    float x=pos.x-4.6f*size, y=-pos.z+3.8f*size;
                    Instance(c.Owner==_realm.Player?"Claim":"Banners",
                        new Vector3(x,Height(x,y,pos.y),-y),size*.97f,yaw);
                }
            }
            DirectModels();
            EndActors();
            for(int i=_used;i<_instances.Count;i++)
            {
                _instances[i].gameObject.SetActive(false);
                _instances[i].sharedMesh=null;
            }
            for(int i=_contactCount;i<_contacts.Count;i++) _contacts[i].SetActive(false);
            _art.EndView();
        }

        // Render the actual city footprint on the sampled relief. Grid feedback uses
        // the saved legality mask, so a terrain edge cannot turn green accidentally.
        public Vector2 PreviewFoot(Vector2 location) =>
            Project(location,Height(location.x,location.y,0));

        public bool HitPreview(Vector2 point,Vector2 location,float zoom)
        {
            if (!_placing) return false;
            if (Vector2.Distance(point,PreviewFoot(location))*zoom<=26) return true;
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
            if (!_placing || !Exists(_realm.Local.Capital)) return;
            var c=_realm.Cells[_realm.Local.Capital];
            int x=(int)_candidate.x, y=(int)_candidate.y;
            if (!IsHome(c) || !_art.ReadyAt(x,y)) return;
            var model=_art.MeshFor(RealmState.WorldBuildModel(_blueprint));
            if (model==null) return;
            if (_cityPreview==null)
            {
                _cityPreview=new GameObject("城址预览") {layer=AtlasLayer};
                _cityPreview.transform.SetParent(_root.transform,false);
                _cityPreview.AddComponent<MeshFilter>();
                _previewTint=new Material(_art.ModelMaterial);
                var renderer=_cityPreview.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=_previewTint;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            _cityPreview.GetComponent<MeshFilter>().sharedMesh=model;
            _previewTint.SetColor("_BaseColor",_valid ? new Color(.56f,1f,.95f) : new Color(1f,.51f,.38f));
            _cityPreview.transform.localPosition=new Vector3(x,Height(x,y,c.Elevation),-y);
            _cityPreview.transform.localScale=Vector3.one*(_blueprint=="base"?CapitalSize[_realm.WorldIndex]:_realm.FoundRadius*.045f);
            _cityPreview.SetActive(true);
        }

        private void HighlightArea(Province c)
        {
            int radius=_realm.FoundRadius, n=radius*2+1;
            if (_buildArea==null || _previewHome!=c.Id)
            {
                if (_buildArea!=null) Object.Destroy(_buildArea);
                _previewHome=c.Id;
                _buildArea=new Texture2D(n,n,TextureFormat.RGBA32,false)
                    {name="可建区域",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                var mask=new Color32[n*n];
                // Texture origin is lower left. Map coordinates grow southwards.
                for (int j=-radius;j<=radius;j++)
                    for (int i=-radius;i<=radius;i++)
                        if (i*i+j*j<=radius*radius)
                            mask[(radius-j)*n+radius+i]=_realm.IsBuildable(c.Id,c.X+i,c.Y+j)
                                ? new Color32(93,248,184,41) : new Color32(217,61,39,73);
                _buildArea.SetPixels32(mask);
                _buildArea.Apply(false,true);
            }
            Vector2 pt=ScreenPoint(Project(new Vector2(c.X,c.Y),c.Elevation));
            float side=_scale*n;
            GUI.DrawTexture(new Rect(pt.x-side*.5f,pt.y-side*.5f,side,side),_buildArea);
        }

        private void PrepareTarget(Rect viewport)
        {
            float dpi = Mathf.Clamp(Mathf.Abs(GUI.matrix.m00),1,2f);
            float resolution=Mathf.Min(dpi,Mathf.Min(1920f/viewport.width,1080f/viewport.height));
            int width = Mathf.Max(64,Mathf.CeilToInt(viewport.width*resolution));
            int height = Mathf.Max(64,Mathf.CeilToInt(viewport.height*resolution));
            if (_target!=null && _target.width==width && _target.height==height && _target.IsCreated()) return;
            ReleaseTarget();
            _target = new RenderTexture(width,height,24,RenderTextureFormat.ARGB32)
            {
                name="全境画面", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear,
                useMipMap=false, autoGenerateMips=false, antiAliasing=1
            };
            if (!_target.Create()) throw new InvalidOperationException("地图画面初始化失败");
            _camera.targetTexture=_target;
            _requested=default;
        }

        private void UpdateView(Rect viewport)
        {
            PrepareTarget(viewport);
            bool changed=_requested.width<=0;
            // Observe is the only producer of visibility snapshots. Reuse the
            // discovered list until a new one arrives instead of polling the
            // entire world from every GUI repaint.
            if (changed || _observed!=_realm.ObservationVersion)
            {
                _observed=_realm.ObservationVersion;
                _siteSignature=0;
                _discovered.Clear();
                foreach(var cell in _realm.Cells)
                {
                    byte level=cell.Visible?(byte)255:cell.Known?(byte)116:(byte)0;
                    if (_visibility[cell.Id]!=level) changed=true;
                    _visibility[cell.Id]=level;
                    if (level==0) continue;
                    _discovered.Add(cell);
                    _siteSignature=unchecked(_siteSignature*31+(int)Site(cell)*191+Owner(cell));
                    if (cell.Visible && cell.Capital) _siteSignature=unchecked(_siteSignature*31+cell.Id);
                }
            }
            int sig=unchecked(_siteSignature*37+_selected*739+_origin*127+(_placing?1:0));
            if (_placing) sig=unchecked(sig*37+_blueprint.GetHashCode()+_candidate.GetHashCode()+(_valid?1:0));
            if (Exists(_realm.Local.Capital))
                for(int j=0;j<3;j++) sig=unchecked(sig*31+_realm.GatherLeft(j));
            if (changed || (int)_clock!=(int)_paintClock) UpdateFog();
            // Reproject the last frame while the render pipeline prepares the next;
            // a static position needs no continuous camera, buffers or scene traversal.
            var size=viewport.size/_scale;
            var request=new Rect(_center-size*.5f,size);
            // A moving viewport invalidates stale work before another upload.
            // Labels and gestures remain live even on the low-detail backdrop.
            bool animate=_realm.DirectControl && Math.Abs(_clock-_paintClock)>.032 &&
                (_actors.Count>0 || _realm.Pawns.Exists(p=>p.Arrives>_realm.Time) || _realm.Buildings.Exists(b=>!b.Ready));
            sig=unchecked(sig*31+_realm.Pawns.Count*13+_realm.Buildings.Count*7+(int)_realm.Time);
            if (changed || _signature!=sig || request!=_requested || _streamChanged || animate)
            {
                _signature=sig;
                _paintClock=_clock;
                _requested=request;
                _camera.orthographicSize=size.y*.5f*Cosine;
                _camera.aspect=size.x/(size.y*Cosine);
                // A target texture can override the camera's automatic aspect. A fixed
                // frustum ensures both screen axes use exactly the same design scale.
                var halfWidth=size.x*.5f;
                var halfHeight=_camera.orthographicSize;
                _camera.projectionMatrix=Matrix4x4.Ortho(-halfWidth,halfWidth,-halfHeight,halfHeight,
                    _camera.nearClipPlane,_camera.farClipPlane);
                _camera.transform.localPosition=new Vector3(_center.x,CameraHeight,-_center.y-CameraHeight*Slope);
                Rebuild();
                _camera.enabled=true;
            }
            // Advance after registering the latest viewport even during a long
            // drag. Newly prepared assets are swapped in on the next repaint.
            _streamChanged=_art.Pump();
            if (_ready)
            {
                var view=new Rect(ScreenPoint(_drawn.position),_drawn.size*_scale);
                GUI.DrawTexture(view,_target,ScaleMode.StretchToFill,false);
            }
        }

        private static void Paint(Rect rect,Color color,float rounded=0)
        {
            GUI.DrawTexture(rect,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,rounded);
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

        private static void Circle(Vector2 center,float radius,Color color,float thickness)
        {
            var r=new Rect(center.x-radius,center.y-radius,2*radius,2*radius);
            GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,thickness,radius);
        }

        private void Label(Vector2 center,string name,Color color,bool necessary=false)
        {
            if (string.IsNullOrEmpty(name) || !OnScreen(center,0)) return;
            int fontSize=necessary?14:13;
            float width=fontSize*name.Length+13;
            var rect=new Rect(center.x-width*.5f,center.y-10,width,20);
            if (!necessary)
            {
                if (_captions.Count>55 || rect.x<0 || rect.xMax>_middle.x*2 || rect.y<0 || rect.yMax>_middle.y*2) return;
                foreach (var other in _captions) if (other.Overlaps(rect)) return;
            }
            _captions.Add(rect);
            Paint(rect,Ink,5);
            _style??=new GUIStyle(GUI.skin.label)
            {
                alignment=TextAnchor.MiddleCenter, font=GameSkin.Font,
                clipping=TextClipping.Clip, wordWrap=false, richText=false,
                padding=new RectOffset(0,0,0,0)
            };
            _style.fontSize=fontSize;
            _style.normal.textColor=color;
            GUI.Label(rect,name,_style);
        }

        private void Connections()
        {
            foreach (var c in _art==null ? _realm.Cells : _window)
            {
                if (!c.Visible || c.Links==null || c.Id!=_selected && c.Id!=_origin &&
                    (c.Owner!=_realm.Player || c.ResourceXY==null || c.ResourceXY.Length<6)) continue;
                Vector2 src=ScreenPoint(SitePoint(c));
                if (!OnScreen(src,200)) continue;
                foreach(int id in c.Links)
                {
                    if (!Exists(id)) continue;
                    var other=_realm.Cells[id];
                    if (!other.Known && !other.Visible) continue;
                    Vector2 dest=ScreenPoint(SitePoint(other));
                    Vector2 off=(dest-src).normalized*8;
                    if ((dest-src).sqrMagnitude<324) continue;
                    var line=c.Id==_selected ? new Color32(255,218,139,204) : new Color32(128,226,204,166);
                    Line(src+off,dest-off,3,new Color32(27,42,33,157));
                    Line(src+off,dest-off,1.25f,line);
                }
            }
        }

        private void Pin(Province c,bool priority)
        {
            Vector2 p=ScreenPoint(SitePoint(c));
            if (!OnScreen(p,12)) return;
            bool focus=c.Id==_selected;
            if (!c.Known && !c.Visible)
            {
                if (focus) Label(p,"未探索",OldReport,true);
                return;
            }
            int owner=Owner(c);
            WorldSite kind=Site(c);
            bool own=owner==_realm.Player;
            if (kind==WorldSite.Clearing && owner<0 && !focus) return;
            bool outlaws=kind==WorldSite.Mountain || kind==WorldSite.Bandits || kind==WorldSite.Stronghold ||
                kind==WorldSite.Pirates;
            Color color=!c.Visible ? OldReport : own ? Jade : (outlaws || owner>=0) ? Hostile : Neutral;
            if (owner>=0 && !own && c.Visible && _realm.Allied(_realm.Player,owner))
                color=new Color32(150,212,250,255);
            if (c.Id==_realm.FrontTo) color=Hostile;
            if (!_realm.DirectControl && c.Id==_realm.Topic) Circle(p,8,Gold,1.25f);
            if ((focus || c.Id==_origin) && !_realm.DirectControl)
            {
                float rad=Mathf.Clamp(_scale*(_art?.Scale??1)*5.9f,10,40);
                Circle(p,rad+1.5f,Ink,4);
                Circle(p,rad,focus?Gold:Jade,2);
            }
            if (IsHome(c) && ShowCamp && _detail[c.Id] && _ready)
            {
                var tag=p-Vector2.up*(6*LocalScale*_scale+14);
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
            bool isSeat=c.Visible && c.Capital;
            string title;
            if (!c.Visible) title="旧 · "+RealmState.SiteName(c.LastSite);
            else if (isSeat && owner>=0) title=c.Name;
            else if (kind==WorldSite.Clearing) title=own ? "出生地" : c.Name;
            else title=c.Name;
            if (c.Id==_realm.FrontTo) title="交战 · "+title;
            else if (!_realm.DirectControl && c.Id==_realm.Topic) title="议题 · "+title;
            if (_scale>=3f && c.Visible && c.Garrison>0) title+=" "+c.Garrison;
            if (isSeat && owner>=0 && _detail[c.Id] && _scale*(_art?.Scale??1)>=3f)
                NameFlag(p+new Vector2(-Mathf.Clamp(_scale*(_art?.Scale??1)*7,24,80),-24),
                    _realm.Powers[owner].CustomName ? _realm.Powers[owner].Name : HanStyle.Text(_realm.Powers[owner].Name),color);
            Label(p+Vector2.up*15f,isSeat && owner>=0 && _realm.Powers[owner].CustomName ? title : HanStyle.Text(title),focus?Gold:color,focus);
        }

        // A projected name-bearing pennant shares the city's world anchor, remains
        // readable at mobile resolution, and needs no per-faction texture or material.
        private void NameFlag(Vector2 basePoint,string name,Color color)
        {
            float width=Mathf.Clamp(name.Length*12+18,48,126);
            var cloth=new Rect(basePoint.x,basePoint.y-44,width,27);
            Paint(new Rect(basePoint.x-2,basePoint.y-49,3,52),Gold);
            Paint(cloth,Gold,2);
            Paint(new Rect(cloth.x+1,cloth.y+1,width-2,25),new Color32(27,65,59,255),2);
            _style??=new GUIStyle(GUI.skin.label) {font=GameSkin.Font,richText=false,wordWrap=false,
                clipping=TextClipping.Clip,padding=new RectOffset(0,0,0,0)};
            _style.alignment=TextAnchor.MiddleCenter;
            _style.fontSize=12;
            _style.normal.textColor=color;
            GUI.Label(cloth,name,_style);
            _captions.Add(cloth);
        }

        private void Overlay()
        {
            _captions.Clear(); _resourceLabels.Clear(); _campLabels.Clear();
            Province home=Exists(_realm.Local.Capital)?_realm.Cells[_realm.Local.Capital]:null;
            if (!_placing && !_realm.DirectControl) Connections();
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
                            Circle(at,Mathf.Max(10,_scale*(_art?.Scale??1)*2.2f),Gold,2);
                            int task=_realm.WorkerResource(i);
                            Label(at+Vector2.up*17,"农民 "+(i+1)+(task<0 ? " · 待命" : " · "+ResourceNames[task]),Gold,true);
                        }
                    }
                if (_placing) HighlightArea(home);
                if (_placing || _scale*LocalScale>=.75f)
                {
                    for (int j=0;j<3;j++)
                    {
                        var p=ScreenPoint(ResourcePoint(home,j));
                        if (!OnScreen(p,0)) continue;
                        bool depleted=_realm.GatherLeftAt(home.Id,j)<=0;
                        foreach(var hit in _resourceHits)
                            if(hit.Id==j) { p.y=ScreenPoint(hit.Body.min).y-13; break; }
                        if(!depleted) AddLabelHit(_resourceLabels,j,p,36);
                        Label(p,ResourceNames[j]+(depleted?" · 已采尽":""),depleted?OldReport:ResourceColors[j],true);
                    }
                }
                if (_placing)
                {
                    Vector2 a=ScreenPoint(Project(new Vector2(home.X,home.Y),home.Elevation));
                    Vector2 b=ScreenPoint(Project(_candidate,Height(_candidate.x,_candidate.y,home.Elevation)));
                    Color tint=_valid?Jade:Hostile;
                    float radius=_realm.FoundRadius*_scale;
                    Circle(a,radius+1,Ink,4);
                    Circle(a,radius,Gold,2);
                    float footprint=(_blueprint=="base"?CapitalSize[_realm.WorldIndex]*5:_realm.FoundRadius*.22f)*_scale;
                    Circle(b,Mathf.Max(8,footprint),tint,2.5f);
                    Line(b-Vector2.right*7,b+Vector2.right*7,2,tint);
                    Line(b-Vector2.up*7,b+Vector2.up*7,2,tint);
                    Label(b-Vector2.up*Mathf.Clamp(footprint+26,34,115),_valid?"拖动选址":"不可建 · 拖动调整",tint,true);
                    return;
                }
            }
            if (Exists(_selected)) Pin(_realm.Cells[_selected],true);
            if (_origin!=_selected && Exists(_origin)) Pin(_realm.Cells[_origin],true);
            foreach(var cell in _art==null ? _realm.Cells : _window)
                if (cell.Id!=_selected && cell.Id!=_origin && (cell.Visible || cell.Known))
                    Pin(cell,false);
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
            _scale=Mathf.Clamp(scale,.1f,120);
            _selected=selected;
            _origin=origin;
            _worker=-1; _pawnSelection=worker; _clock=clock; _blueprint=blueprint;
            _placing=placing;
            _candidate=candidate;
            _valid=placing && string.IsNullOrEmpty(_realm.CanBuildWorld(blueprint,(int)candidate.x,(int)candidate.y));
            GUI.BeginGroup(viewport);
            try
            {
                Paint(new Rect(Vector2.zero,viewport.size),Ink);
                if (_art!=null)
                {
                    try { UpdateView(viewport); }
                    catch(Exception e) { Fallback(e); }
                }
                Overlay();
                if (_art==null) Label(new Vector2(_middle.x,13),"三维地图加载失败，已切换简图",Gold,true);
            }
            finally { GUI.EndGroup(); }
        }

        private void ReleaseTarget()
        {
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
            _instances.Clear();
            _actors.Clear();_routes.Clear();
            if(_actorMaterial!=null) Object.Destroy(_actorMaterial);
            _actorMaterial=null;
            if(_routeMaterial!=null) Object.Destroy(_routeMaterial);
            _routeMaterial=null;
            _contacts.Clear();
            if(_contactMaterial!=null) Object.Destroy(_contactMaterial);
            if(_contactMesh!=null) Object.Destroy(_contactMesh);
            _contactMaterial=null; _contactMesh=null;
            _art?.Dispose();
            _art=null;
            if (_fogTexture!=null) { Object.Destroy(_fogTexture); _fogTexture=null; }
            if (_previewTint!=null) { Object.Destroy(_previewTint); _previewTint=null; }
            if (_buildArea!=null) { Object.Destroy(_buildArea); _buildArea=null; }
            _cityPreview=null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed=true;
            ReleaseArt();
        }
    }
}
