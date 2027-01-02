// Only included in Android probe builds. Requires an explicit launch extra.
using System.Collections;
using System.IO;
using UnityEngine;
using Zhulu.Simulation;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldArt
    {
        internal int ProbeGroundPatches
        {
            get
            {
                if(!ReadyAt(_capitalX,_capitalY)) return 0;
                int count=0;
                foreach(var filter in _tiles[Cell(_capitalX,_capitalY)].Root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh=filter.sharedMesh;
                    if(mesh!=null && mesh.name.StartsWith("山河地貌 ") &&
                        mesh.vertexCount==PatchRow*(PatchY+1)+2*(PatchX+PatchY)) count++;
                }
                return count;
            }
        }
        internal bool ProbeCapitalReady => ProbeGroundPatches==16 &&
            _tiles[Cell(_capitalX,_capitalY)].Relief.Parts.Count==0 && _campaignMeshes.ContainsKey("Green");
        internal bool ProbeSurfaceReady(Vector2 at) => ReadyAt(at.x,at.y) &&
            _tiles[Cell(at.x,at.y)].Relief.PendingRoads==0 &&
            _tiles[Cell(at.x,at.y)].Relief.Parts.Count==0;
        internal int ProbeResident => _resident;
        internal string ProbeStream => $"wanted={_detailCount} pending={_pending.Count} queued={_queue.Count} missing={_missing.Count}";
        internal bool ProbeBounded => _resident>0 && _resident<=TileLimit && _resident<TileCount;

        // The bridge centred on (1801.694, 667.888) lives in tile 7.
        // Its western third projects over tile 6. Check the actual planks on
        // both sides, as well as the mesh that should be visible to the player.
        internal bool ProbeCrossing => ProbeSurfaceReady(new Vector2(1796,671)) && ProbeSurfaceReady(new Vector2(1805,666)) &&
            Mathf.Abs(Height(1796.385f,670.641f,0)-1.197f)<.04f &&
            Mathf.Abs(Height(1804.88f,666.236f,0)-1.198f)<.04f &&
            _props.Exists(p=>p.gameObject.activeSelf && p.sharedMesh!=null &&
                p.sharedMesh.name=="Bridge" && Mathf.Abs(p.transform.localPosition.x-1801.694f)<.01f);
    }

    internal sealed partial class WorldAtlasView
    {
        internal string ProbeState => $"rt={_target?.width}x{_target?.height} msaa={_target?.antiAliasing} ready={_ready} pawns={_pawnHits.Count} actors={_actorsSeen.Count} resources={_resourceHits.Count} tiles={_art?.ProbeResident} capitalGround={_art?.ProbeGroundPatches} props={_art?.VisibleScenery} meshFaces={_art?.DetailFaces} sites={_siteHits.Count} names={_siteLabels.Count} campTags={_campLabels.Count} palace={_art?.CapitalBuilt} avenue={_art?.AvenueVisible} zoom={_scale:F3} drawn={_drawn} {_art?.ProbeStream}";
        internal bool ProbeReady => _ready && _art!=null && _art.ProbeBounded && _art.VisibleScenery>=3 && _art.DetailFaces>0 &&
            _actorsSeen.Count>=5 && _actorsSeen.Contains(0) && _pawnHits.Exists(h=>h.Id==0) &&
            _siteHits.Exists(h=>h.Id==_realm.Local.Capital) && _resourceHits.Count==3 && _campLabels.Count==0 && _realm.Local.Founded;
        // Authored bounds shared by the four keep LODs.
        private const float KeepWidth=18.61733f;
        private bool ProbeKeep(Mesh mesh)
        {
            if(mesh==null) return false;
            uint indices=mesh.GetIndexCount(0);
            float width=_scale*BuildingScale("base")*KeepWidth;
            if(width<58) return mesh.name=="baseLow" && indices==904*3;
            if(width<68) return mesh.name=="baseFar" && indices==1016*3;
            return mesh.name=="base" && indices==(width>=116?20512:5960)*3;
        }
        internal bool ProbePreview => _placing && _valid && _cityPreview!=null && _cityPreview.activeSelf &&
            _cityPreview.GetComponent<MeshFilter>().sharedMesh is Mesh preview && ProbeKeep(preview);
        internal bool ProbeCampPlan => _placing && _valid && _cityPreview!=null && _cityPreview.activeSelf &&
            _cityPreview.GetComponent<MeshFilter>().sharedMesh?.name=="Barracks";
        internal bool ProbeBarracks => ProbeRendered && !_placing && _instances.Exists(slot=>
            slot.gameObject.activeSelf && slot.sharedMesh?.name=="Barracks" &&
            slot.sharedMesh.GetIndexCount(0)==(_scale*BuildingScale("camp")*9f>=72?4556:3868)*3 && Mathf.Abs(slot.transform.localScale.x-BuildingScale("camp"))<.001f);
        internal bool ProbeBuiltSite(WorldBuilding site)
        {
            if(!ProbeRendered || _placing || !site.Ready || !BuildingVisible(site.Id)) return false;
            foreach(var slot in _instances)
            {
                if(!slot.gameObject.activeSelf || slot.sharedMesh?.name!=BuildingModel(site.Kind)) continue;
                var point=slot.transform.localPosition;
                if(Mathf.Abs(point.x-site.X)>.01f || Mathf.Abs(point.z+site.Y)>.01f) continue;
                if(Mathf.Abs(slot.transform.localScale.x-BuildingScale(site.Kind))<.001f) return true;
            }
            return false;
        }
        internal bool ProbeRendered => _ready && _art!=null && _drawn==_requested && _drawnBearing.Degrees==Bearing.Degrees &&
            _target!=null && _target.IsCreated() && _realm.Cells.TrueForAll(c=>c.Visible && c.Known);
        internal bool ProbeOverview => ProbeRendered && !_art.Detailed && _art.ProbeResident==0;
        internal bool ProbeEdge => ProbeRendered && _art.ProbeBounded && _art.ProbeSurfaceReady(new Vector2(12,12));
        internal bool ProbeBridge => ProbeRendered && _art.ProbeBounded && _art.ProbeCrossing;
        internal bool ProbeNeutral(Province site,string model)
        {
            if(model=="City" || model=="Checkpoint")
                foreach(var hit in _siteHits)
                    if(hit.Id==site.Id)
                        foreach(var tag in _siteLabels)
                            if(tag.Id==site.Id && tag.Bounds.Overlaps(hit.Body)) return false;
            return ProbeRendered && _art.ProbeBounded && site.Owner<0 &&
                _art.ProbeSurfaceReady(new Vector2(site.X,site.Y)) &&
                _neutralSites.TryGetValue(site.Id,out var slot) && slot.gameObject.activeSelf &&
                slot.sharedMesh!=null && slot.sharedMesh.name==model &&
                _siteHits.Exists(hit=>hit.Id==site.Id);
        }

        internal bool ProbeScenery(string key,Vector2 point)
        {
            if(!ProbeRendered || !_art.ProbeBounded || !_art.ProbeSurfaceReady(point)) return false;
            for(int i=0;i<_art.VisibleScenery;i++)
            {
                var slot=_art.VisibleProp(i);
                var pos=slot.transform.localPosition;
                if(slot.gameObject.activeSelf && slot.sharedMesh!=null && slot.sharedMesh.name==key &&
                    Vector2.Distance(point,new Vector2(pos.x,-pos.z))<.05f) return true;
            }
            return false;
        }

        internal bool ProbeCity => ProbeRendered && !_placing && _art.ProbeCapitalReady && _art.ProbeBounded &&
            _art.DetailFaces>0 && _siteHits.Exists(h=>h.Id==_realm.Local.Capital) && _campLabels.Count==0 &&
            _art.CapitalBuilt && _art.AvenueVisible && _instances.Exists(slot=>slot.gameObject.activeSelf &&
                ProbeKeep(slot.sharedMesh));

        internal Vector2 ProbeThreshold
        {
            get
            {
                var body=_siteHits.Find(h=>h.Id==_realm.Local.Capital).Body;
                return new Vector2(body.center.x,body.yMax);
            }
        }
        internal bool ThresholdVisible => ProbeCity && OnScreen(ScreenPoint(ProbeThreshold),-15);

        internal bool ProbeOrbit(float degrees)
        {
            if(!ProbeCity || Mathf.Abs(_drawnBearing.Degrees-degrees)>.01f) return false;
            var seat=WorldPos(_realm.Cells[_realm.Local.Capital]);
            foreach(var point in new[]{seat,seat+new Vector3(6,4,-2),seat+new Vector3(-3,1,5)})
            {
                var uv=_camera.WorldToViewportPoint(_root.transform.TransformPoint(point));
                var actual=new Vector2(uv.x*_middle.x*2,(1-uv.y)*_middle.y*2);
                var hud=ScreenPoint(Project(new Vector2(point.x,-point.z),point.y));
                if(uv.z<_camera.nearClipPlane || uv.z>_camera.farClipPlane ||
                    Vector2.Distance(actual,hud)>.5f) return false;
            }
            return true;
        }

        internal bool ProbeCoverage(Rect safe)
        {
            if(!ProbeOverview)return false;
            for(int i=0;i<4;i++)
            {
                var p=new Vector2((i&1)==0?0:_realm.Width,(i&2)==0?0:_realm.WorldHeight);
                if(!safe.Contains(ScreenPoint(Bearing.Forward(p))))return false;
            }
            return true;
        }

        // Read only the map render target. The HUD, markers, and letterbox
        // would otherwise hide a black, fogged, or missing world.
        internal bool ProbeTerrain(string name)
        {
            if(!ProbeRendered) return false;
            if (Mathf.Abs(_target.width-Screen.width)>1 || Mathf.Abs(_target.height-Screen.height)>1)
            {
                Debug.LogError($"MAP_FAIL scaled target {name}: {ProbeState} screen={Screen.width}x{Screen.height}");
                return false;
            }
            var old=RenderTexture.active;
            int w=_target.width, h=_target.height;
            var image=new Texture2D(w,h,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=_target;
                image.ReadPixels(new Rect(0,0,w,h),0,0,false);
                var pixels=image.GetPixels32();
                float x0=Mathf.Max(0,_drawn.xMin), y0=Mathf.Max(0,_drawn.yMin);
                float x1=Mathf.Min(_realm.Width,_drawn.xMax), y1=Mathf.Min(_realm.WorldHeight,_drawn.yMax);
                if(x1<=x0 || y1<=y0) return false;
                int lit=0, low=255, high=0, magenta=0, red=0, tile=0;
                for(int row=0;row<40;row++)
                for(int col=0;col<60;col++)
                {
                    float mx=Mathf.Lerp(x0,x1,(col+.5f)/60);
                    float my=Mathf.Lerp(y0,y1,(row+.5f)/40);
                    int x=Mathf.Clamp((int)((mx-_drawn.xMin)/_drawn.width*w),0,w-1);
                    int y=Mathf.Clamp((int)((_drawn.yMax-my)/_drawn.height*h),0,h-1);
                    var c=pixels[y*w+x];
                    int lum=(c.r*3+c.g*6+c.b)/10;
                    if(lum>10) lit++;
                    low=Mathf.Min(low,lum);
                    high=Mathf.Max(high,lum);
                    if(c.r>100 && c.r>c.g*1.55f && c.r>c.b*1.5f) red++;
                    if(c.b>c.r+14 && c.g>c.r+9) tile++;
                    if(c.r>230 && c.g<25 && c.b>230) magenta++;
                }
                Debug.Log($"MAP_PIXELS {name} lit={lit}/2400 range={low}-{high} shaderErrors={magenta}");
                if(name=="overview" || name=="overview-orbit" || name=="northwest" || name=="northwest-fixed")
                {
                    int clear=0;
                    for(int i=0;i<128;i++)
                    for(int side=0;side<4;side++)
                    {
                        int x=side<2 ? (side==0?2:w-3) : (i*w+w/2)/128;
                        int y=side<2 ? (i*h+h/2)/128 : (side==2?2:h-3);
                        var c=pixels[y*w+x];
                        if(Mathf.Abs(c.r-169)<=2 && Mathf.Abs(c.g-209)<=2 && Mathf.Abs(c.b-178)<=2)clear++;
                    }
                    Debug.Log($"MAP_HORIZON {name} clear={clear}/512");
                    if(clear>8) return false;
                }
                if(name=="northwest")
                {
                    // Compare a clear stretch of the west rim in map coordinates.
                    // The exterior can fill the whole display yet still leave
                    // a hard vertical edge where high-detail grass starts.
                    int x=Mathf.RoundToInt(-_drawn.xMin*w/_drawn.width);
                    int lowRow=Mathf.RoundToInt((_drawn.yMax-34)*h/_drawn.height);
                    int highRow=Mathf.RoundToInt((_drawn.yMax-7)*h/_drawn.height);
                    if(x<3 || x+2>=w || lowRow<0 || highRow>h || highRow-lowRow<32)return false;
                    int change=0;
                    for(int row=lowRow;row<highRow;row++)
                    {
                        var a=pixels[row*w+x-3];
                        var b=pixels[row*w+x+2];
                        change+=Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b);
                    }
                    float jump=change/(3f*(highRow-lowRow));
                    Debug.Log($"MAP_RIM {name} x={x} rows={highRow-lowRow} delta={jump:F3}");
                    if(jump>=6)return false;
                }
                if(name=="city-close")
                {
                    Debug.Log($"MAP_GATE vermilion={red} tile={tile} depth={_camera.nearClipPlane}/{_camera.farClipPlane}");
                    if(red<24 || tile<24 || high-low<90) return false;
                }
                return lit>1200 && high-low>=18 && magenta<24;
            }
            finally { RenderTexture.active=old; Object.Destroy(image); }
        }
        // Aim at the displayed model, without invoking the picking code.
        internal bool ProbeTouchCenter(bool site,int id,out Vector2 center)
        {
            foreach(var hit in site?_siteHits:_buildingHits)
                if(hit.Id==id){center=ScreenPoint(hit.Body.center);return true;}
            center=default;
            return false;
        }
        // Independent reference for the food sheaf and both stalls at north-up.
        // The model pack stores X/Y/Z bounds. Y contributes to the projected
        // height, and a rotated roof adds part of its depth to the width.
        static Vector2 OpeningDepositSize(int slot,float zoom)
        {
            double angle=(slot==0?13:slot==1?16:10)*System.Math.PI/180;
            float c=(float)System.Math.Cos(angle),s=(float)System.Math.Sin(angle);
            float width=slot==0?3.485f:5.376f;
            float depth=slot==0?3.073f:3.91f;
            float height=slot==0?2.105f:4.16f;
            return AtlasBearing.Pixels(new Vector2(width*c+depth*s,depth*c+width*s+ProjectionSlope*height),zoom)
                +new Vector2(8,8);
        }

        internal bool ProbeOpeningHits()
        {
            var home=_siteHits.Find(h=>h.Id==_realm.Local.Capital);
            Vector2 At(Hit hit,float x,float y)=>new Vector2(
                hit.Body.xMin+x*hit.Body.width,hit.Body.yMin+y*hit.Body.height);
            var size=AtlasBearing.Pixels(home.Body.size,_scale);
            // The keep uses a smaller display footprint than its reserved
            // construction plot. Test its displayed projection, outer touch
            // padding and both real targets independently at the opening yaw.
            float expected=KeepWidth*WorldArt.KeepDisplayScale*_scale+8;
            var target=AtlasBearing.Pixels(home.Bounds.size,_scale);
            int roof=PickSite(At(home,.46f,.24f)),gate=PickSite(At(home,.5f,.85f));
            Debug.Log($"MAP_PICK keep={size} zoom={_scale:F2} foot={home.Foot} expected={expected:F2} target={target} pins={roof}/{gate}/{home.Id}");
            if(Mathf.Abs(size.x-expected)>.5f || size.y<8*_scale ||
               Mathf.Abs(target.x-Mathf.Max(76,size.x+36))>.5f ||
               Mathf.Abs(target.y-Mathf.Max(76,size.y+36))>.5f ||
               roof!=home.Id || gate!=home.Id) return false;
            for(int i=0;i<3;i++)
            {
                var hit=_resourceHits.Find(h=>h.Id==i);
                var tag=_resourceLabels.Find(h=>h.Id==i);
                var body=AtlasBearing.Pixels(hit.Body.size,_scale);
                var pad=AtlasBearing.Pixels(hit.Bounds.size,_scale);
                var model=OpeningDepositSize(i,_scale);
                int left=PickResource(At(hit,.22f,.5f)),right=PickResource(At(hit,.78f,.5f));
                int label=PickResource(tag.Bounds.center);
                Debug.Log($"MAP_PICK deposit={i} body={body} expected={model} target={pad} label={tag.Bounds.center} pins={left}/{right}/{label}");
                if(Mathf.Abs(body.x-model.x)>.5f || Mathf.Abs(body.y-model.y)>.5f ||
                   Mathf.Abs(pad.x-Mathf.Max(52,body.x))>.5f || Mathf.Abs(pad.y-Mathf.Max(52,body.y))>.5f ||
                   tag.Bounds.width<=0 || tag.Bounds.center.y>=hit.Body.yMin ||
                   left!=i || right!=i || label!=i) return false;
            }
            Debug.Log("MAP_PICK roof=1 gate=1 deposits=3 edges=6 labels=3");
            return true;
        }

        internal bool ProbeOpening(Rect safe)
        {
            // ScreenPoint is local to the full-window viewport, including cutouts.
            bool InBounds(Hit hit) => safe.Contains(ScreenPoint(hit.Bounds.min)) &&
                safe.Contains(ScreenPoint(hit.Bounds.max));
            return _resourceLabels.Count==3 && _resourceLabels.TrueForAll(InBounds) &&
                _campLabels.Count==0 && _realm.Local.Founded && _siteHits.Exists(h=>h.Id==_realm.Local.Capital);
        }
        internal bool ProbeBone(int id,string clip,string bone,out Vector3 localPose)
        {
            localPose=Vector3.zero;
            if(!_actorsSeen.Contains(id) || !_actors.TryGetValue(id,out var a) || a.Clip!=clip ||
                !a.Model.Has(clip) || a.Model.Bone(bone)==null) return false;
            localPose=a.Model.Root.transform.InverseTransformPoint(a.Model.Bone(bone).position);
            return true;
        }
        internal string ProbeFight => $"clock={_clock:F2} actors={_actorsSeen.Count} effects={_effectVertices.Count}";
        internal bool ProbeMarch
        {
            get
            {
                if(!ProbeRendered || !_art.ProbeBounded || !_realm.WatchWorld) return false;
                foreach(var id in _actorsSeen)
                {
                    var actor=_actors[id];
                    var order=actor.March??actor.Battle;
                    if(order?.Kind=="move" && _realm.Jobs.Contains(order) &&
                        actor.Model.Root.activeInHierarchy) return true;
                }
                return false;
            }
        }

        internal bool ProbeAssault(RealmJob job,bool bow=false)
        {
            if(!ProbeRendered || !_fronts.ContainsKey(job.To))return false;
            foreach(var id in _actorsSeen)
            {
                var actor=_actors[id];
                if(actor.Battle==job && !actor.Defending && (!bow || actor.Role=="bow") && actor.Clip=="FieldStrike" &&
                    actor.Model.Root.activeInHierarchy)return true;
            }
            return false;
        }
        internal bool ProbeTransitions()
        {
            foreach(string key in new[]{"C_farmer","K_guard","K_pike","K_bow","K_medic","K_cavalry","K_scout","K_breaker"})
            {
                var rig=HanModelInstance.Create(key,_root.transform,_actorMaterial);
                if(rig==null) return false;
                try
                {
                    rig.Root.SetActive(false);
                    bool mounted=rig.Has("Trot"), engine=rig.Has("Move");
                    string gait=engine?"Move":mounted?"Gallop":key=="K_scout"?"Run":"Walk";
                    string action=engine?"Action":mounted?"RideAttack":key=="K_bow"?"DrawAndLoose":
                        key=="K_pike"?"LungeThrust":key=="C_farmer"?"Build":"Attack";
                    var bone=rig.Bone(mounted?"HoofFront_L":"Foot_L");
                    if(!engine && bone==null) return false;
                    rig.Animate("Idle",0,1);
                    string field=key=="C_farmer" || key=="K_scout"?action:"FieldStrike";
                    foreach(string clip in new[]{"Idle",gait,action,field,engine?"Idle":"Rest",gait})
                    {
                        if(!rig.Has(clip)) return false;
                        int job=key=="C_farmer" && clip=="Build"?2:-1;
                        var before=bone==null?Vector3.zero:bone.position;
                        rig.Animate(clip,0,0,job);
                        if(bone!=null && Vector3.Distance(before,bone.position)>.001f) return false;
                        for(int i=1;i<=36;i++)
                        {
                            rig.Animate(clip,i/36f,rig.Duration(clip)/36f,job);
                            if(engine) continue;
                            float y=rig.SoleHeight();
                            if(float.IsNaN(y) || Mathf.Abs(y)>.35f)
                            {
                                Debug.LogError($"MAP_FAIL {key} {clip} frame={i} sole={y}");
                                return false;
                            }
                        }
                    }
                    Debug.Log($"MAP_RIG {key} {gait} {action} transitions OK");
                }
                finally { Object.Destroy(rig.Root); }
            }
            return true;
        }

        internal Vector2 ProbeFarmer => _pawnHits.Find(h=>h.Id==0).Body.center;

    }

    public sealed partial class RealmBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CheckMapTestIntent()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent=activity.Call<AndroidJavaObject>("getIntent");
            if (!intent.Call<bool>("getBooleanExtra","worldProbe",false)) return;
            var app=UnityEngine.Object.FindFirstObjectByType<RealmBootstrap>();
            if(app!=null) app.StartCoroutine(app.TestCampaign());
#endif
        }

        // Sample the playfield away from the HUD. A visible toolbar or correct
        // actor count alone does not prove that the camera is outside the fog.
        static bool CheckWatchPixels(Texture2D image,string name)
        {
            var pixels=image.GetPixels32();
            int lit=0,low=255,high=0,magenta=0;
            for(int row=0;row<40;row++)
            for(int col=0;col<60;col++)
            {
                int x=(int)(image.width*(.22f+.56f*(col+.5f)/60));
                int y=(int)(image.height*(.25f+.5f*(row+.5f)/40));
                var c=pixels[y*image.width+x];
                int lum=(c.r*3+c.g*6+c.b)/10;
                if(lum>10) lit++;
                low=Mathf.Min(low,lum);
                high=Mathf.Max(high,lum);
                if(c.r>230 && c.g<25 && c.b>230) magenta++;
            }
            Debug.Log($"WATCH_PIXELS {name} lit={lit}/2400 range={low}-{high} shaderErrors={magenta}");
            if(lit>1200 && high-low>=18 && magenta<24) return true;
            Debug.LogError("MAP_FAIL spectator image "+name);
            return false;
        }

        // Probe the composited display, not only the off-screen camera. In the
        // broken close view the flat fallback colour occupied both outer bands.
        static bool GroundFillsDisplay(Texture2D image,string name)
        {
            var pixels=image.GetPixels32();
            for(int edge=0;edge<2;edge++)
            {
                int flat=0;
                for(int row=0;row<4;row++)
                {
                    int y=image.height*(9+row*2)/100;
                    if(edge!=0)y=image.height-1-y;
                    for(int col=0;col<64;col++)
                    {
                        int x=image.width*(col+8)/80;
                        var c=pixels[y*image.width+x];
                        if(Mathf.Abs(c.r-188)<=4 && Mathf.Abs(c.g-201)<=4 && Mathf.Abs(c.b-126)<=4)flat++;
                    }
                }
                Debug.Log($"MAP_COVER {name} edge={edge} fallback={flat}/256");
                if(flat>150)
                {
                    Debug.LogError($"MAP_FAIL clipped close viewport {name} edge={edge}");
                    return false;
                }
            }
            return true;
        }

        static bool CaptureMapFrame(string name,bool checkBattle=false)
        {
            var old=RenderTexture.active;
            var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=null;
                image.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
                image.Apply(false,false);
                File.WriteAllBytes(Path.Combine(Application.persistentDataPath,name+".png"),image.EncodeToPNG());
                if(name.StartsWith("neutral-") || name=="spring-ridge" || name=="river-junk" || name=="city-threshold" ||
                    name.StartsWith("site-") || name.StartsWith("field-") || name=="actor-close" || name=="camp-close" || name=="camp-orbit" || name=="march-plan" || name=="command-wheel" || name=="army-filter" || name=="barracks" || name=="training" || name=="build-grid" || name=="home" || name=="capital-menu" || name=="stone-arch" || name=="wheat" || name=="city-close" || name=="city-orbit" || name=="city-framed" || name=="home-return" || name=="overview" || name=="overview-orbit" || name=="crossing")
                    File.WriteAllBytes(Path.Combine(Application.persistentDataPath,name+".jpg"),image.EncodeToJPG(92));
                if(name=="camp-close" || name=="camp-orbit" || name=="city-close" || name=="city-threshold" || name=="stone-arch")
                    return GroundFillsDisplay(image,name);
                return !checkBattle || CheckWatchPixels(image,name);
            }
            finally { RenderTexture.active=old; Destroy(image); }
        }

        // Terrain uploads, the offscreen camera and IMGUI complete on
        // different frames. Let the frame reach the display before capture.
        IEnumerator WaitForMapFrame(System.Func<bool> ready,string opening=null)
        {
            // A new atlas can pay the same cold renderer cost as the first
            // campaign. Require the real marching actor, even on a slow GPU.
            float began=Time.realtimeSinceStartup;
            float until=began+(opening==null?180:420),next=began+30;
            int frame=Time.frameCount;
            do
            {
                yield return new WaitForEndOfFrame();
                if(opening!=null && Time.realtimeSinceStartup>=next)
                {
                    Debug.Log($"MAP_LOADING {opening} frames={Time.frameCount-frame} elapsed={Time.realtimeSinceStartup-began:F1} {_worldView?.ProbeState}");
                    next=Time.realtimeSinceStartup+30;
                }
            }
            while(!ready() && Time.realtimeSinceStartup<until);
            yield return new WaitForEndOfFrame();
        }

        string _probeTouch;
        partial void ObserveAtlasTouch(string phase,int id,int count,Vector2 point)
        {
            if(_probeTouch==null || _worldView==null)return;
            var cell=_atlasCenter+AtlasBearing.Units(point-_worldViewport.center,_cellSize);
            var (pawn,building,site,resource)=_worldView.PickTargets(cell);
            Debug.Log($"MAP_TOUCH {_probeTouch} phase={phase} finger={id} count={count} point={point} accepted={AtlasAccepts(_worldViewport,point)} owner={_atlasFinger} wheel={_wheel} moving={_moving} pawn={pawn} building={building} site={site} resource={resource}");
        }

        // The host sends a single touch through Android's input service. Using
        // viewport fractions also covers render targets capped below display size.
        bool RequestAndroidTap(string name,bool site,int id)
        {
            if(!_worldView.ProbeTouchCenter(site,id,out var center) ||
                !AtlasAccepts(_worldViewport,_worldViewport.position+center))
            {
                Debug.LogError($"MAP_FAIL {name} target obscured {center} {_worldView.ProbeState}");
                return false;
            }
            int x=Mathf.RoundToInt(10000*center.x/_worldViewport.width);
            int y=Mathf.RoundToInt(10000*center.y/_worldViewport.height);
            _probeTouch=name;
            Debug.Log($"MAP_TAP_REQUEST {name} {x} {y}");
            return true;
        }

        bool CheckMapShot(string name,bool ready)
        {
            if(!CaptureMapFrame(name))return false;
            if(ready && _worldView.ProbeTerrain(name))
            {
                Debug.Log($"MAP_SHOT {name} focus={WorldFocus} {_worldView.ProbeState}");
                return true;
            }
            Debug.LogError($"MAP_FAIL {name} focus={WorldFocus} {_worldView.ProbeState}");
            return false;
        }

        // Read live ownership each time. A nearby AI can take a village
        // between selecting it, loading the relief and capturing the frame.
        static Province NextNeutralShot(System.Collections.Generic.List<Province> cells,
            WorldSite kind,System.Collections.Generic.HashSet<int> visited)
        {
            Province place=null;
            float distance=float.MaxValue;
            foreach(var site in cells)
            {
                if(site.Owner>=0 || site.Site!=kind || !site.Visible || visited.Contains(site.Id))continue;
                float x=site.X-1341,y=site.Y-601,d=x*x+y*y;
                if(d>=distance)continue;
                distance=d;
                place=site;
            }
            if(place!=null)visited.Add(place.Id);
            return place;
        }

        static Province ReviewBattleTarget(RealmState field)
        {
            Province destination=null;
            float nearest=float.MaxValue;
            foreach(var site in field.Cells)
            {
                if(site.Owner>=0 || site.Capital || !site.Visible || site.Garrison!=2 ||
                   !(site.Site is WorldSite.City or WorldSite.Ruins or WorldSite.Village or WorldSite.Market or WorldSite.Farm) ||
                   field.TerrainBlocked(site.X+4,site.Y) || field.ObstacleAt(site.X+4,site.Y))continue;
                float dx=site.X-field.Local.HomeX,dy=site.Y-field.Local.HomeY;
                if(dx*dx+dy*dy>=nearest)continue;
                nearest=dx*dx+dy*dy;
                destination=site;
            }
            return destination;
        }

        WorldBuilding PlaceReviewSite(string kind)
        {
            var town=_realm.Local;
            for(int r=12;r<=27;r++)
            for(int delta=-r;delta<=r;delta++)
            for(int edge=0;edge<4;edge++)
            {
                int x=town.HomeX+(edge==0?r:edge==1?-r:delta);
                int y=town.HomeY+(edge==2?r:edge==3?-r:delta);
                if(_realm.PlaceWorldBuilding(kind,x,y)=="") return _realm.Buildings[_realm.Buildings.Count-1];
            }
            return null;
        }

        WorldAudioProbe _mixProbe;

        IEnumerator TestCampaign()
        {
            // Use the production actions. Never force the page, map index or player side.
            const int map=RealmState.CampaignWorld;
            yield return null;
            yield return new WaitForEndOfFrame();
            if(_page!=Page.Home || IsNetworked || InRealm)
            { Debug.LogError("MAP_FAIL home"); yield break; }
            _mixProbe=WorldAudioProbe.Attach();
            if(!_mixProbe) yield break;
            _mixProbe.StartTake("home");
            yield return new WaitForSecondsRealtime(5);
            _mixProbe.FinishTake();
            CaptureMapFrame("home");
            OpenSub(Page.Sound);
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("settings");
            _audioPage=1;
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("audio-levels");
            // The title screen is quiet with its music down. Record every
            // character separately through the production voice engine. Other
            // map tests below require independent, real player action cues.
            float musicLevel=SoundPrefs.Get("music");
            SoundPrefs.Set("music",0f);
            yield return new WaitForSecondsRealtime(.6f);
            int voiceIndex=0;
            for(int roleIndex=0;roleIndex<7;roleIndex++)
            {
                var role=RealmState.Units[roleIndex];
                int voices=role switch {"farmer"=>4,"breaker"=>2,_=>3};
                for(int id=0;id<voices;id++)
                {
                    _mixProbe.StartTake($"sample{voiceIndex++:D2}");
                    Soundscape.Say(role,id,"select");
                    yield return new WaitForSecondsRealtime(3.5f);
                    _mixProbe.FinishTake();
                }
            }
            foreach(NeutralRole role in System.Enum.GetValues(typeof(NeutralRole)))
            {
                if(role==NeutralRole.None) continue;
                _mixProbe.StartTake($"sample{voiceIndex++:D2}");
                Soundscape.Say(role.ToString(),0,"select");
                yield return new WaitForSecondsRealtime(3.5f);
                _mixProbe.FinishTake();
            }
            _audioPage=3;
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("voice-preview");
            foreach(var cue in new[]{("farmer","idle"),("medic","idle"),("announcer","coin")})
            {
                _mixProbe.StartTake("comic-"+cue.Item1);
                PreviewLine(cue.Item1,cue.Item2);
                yield return new WaitForSecondsRealtime(4.5f);
                _mixProbe.FinishTake();
            }
            SoundPrefs.Set("music",musicLevel);
            _audioPage=2;
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("audio-options");
            _audioPage=0;
            ReturnPage();
            OpenSub(Page.Help);
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("guide");
            ReturnPage();
            OpenShelf(false);
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("slots");
            ReturnPage();
            OpenCampaignSetup();
            if(_page!=Page.WorldSetup || IsNetworked || InRealm)
            { Debug.LogError("MAP_FAIL setup"); yield break; }
            _seedField="2718"; _worldName="云";
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("setup");
            float started=Time.realtimeSinceStartup;
            BeginCampaign();
            if(_page!=Page.World || IsNetworked || !InRealm || !_realm.Sandbox || !_realm.DirectControl ||
                _realm.WorldIndex!=map || _realm.Powers.Count!=72 || _realm.PowerLimit!=84 || _realm.FoundingLimit!=84 ||
                _realm.Width!=2400 || _realm.WorldHeight!=1600 || _realm.FoundRadius!=14 ||
                _realm.SiteRadius!=5 || _realm.LayoutIndex!=6 || _realm.Player!=0 ||
                !_realm.HasCampaignPlots || _realm.Cells.Exists(c=>!c.Known || !c.Visible))
            { Debug.LogError("MAP_FAIL campaign "+_notice); yield break; }
            Debug.Log($"MAP_ENTRY {map} name={RealmState.WorldNames[map]} powers={_realm.Powers.Count} limit={_realm.PowerLimit}");
            // SwiftShader can stall either backend during cold shader compilation.
            // Wait for a complete frame and log partial progress, without changing
            // the game clock, normal client rendering, or the overall CI deadline.
            float until=started+420,nextReport=started+30;
            int firstFrame=Time.frameCount;
            // Do not consume the limited deposits while the emulator compiles shaders.
            while ((_worldView==null || !_worldView.ProbeReady || !_worldView.ProbeCity) && Time.realtimeSinceStartup<until)
            {
                if(Time.realtimeSinceStartup>=nextReport)
                {
                    Debug.Log($"MAP_LOADING frames={Time.frameCount-firstFrame} {_worldView?.ProbeState}");
                    nextReport=Time.realtimeSinceStartup+30;
                }
                _skipResumeDelta=true;
                yield return null;
            }
            Debug.Log($"MAP_LOAD {map} api={SystemInfo.graphicsDeviceType} elapsed={Time.realtimeSinceStartup-started:F2}s");
            if(_worldView==null || !_worldView.ProbeReady || !_worldView.ProbeCity)
            { Debug.LogError($"MAP_FAIL {map} {_worldView?.ProbeState}"); yield break; }
            yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame();
            if(_cellSize!=16 || MapBearing.Degrees!=0)
            { Debug.LogError("MAP_FAIL campaign camera"); yield break; }
            Debug.Log($"MAP_FIXED zoom={_cellSize} bearing={MapBearing.Degrees} limit={_realm.FoundingLimit}");
            CaptureMapFrame($"world-{map}");
            var usable=ScreenLayout.Current;
            var holes=Screen.cutouts;
            Debug.Log($"MAP_DISPLAY {Screen.width}x{Screen.height} cutouts={holes?.Length??0} safe={Screen.safeArea} hud={usable}");
            if(holes!=null) foreach(var hole in holes)
            {
                Debug.Log($"MAP_CUTOUT {hole}");
                if(usable.Overlaps(hole))
                {Debug.LogError("MAP_FAIL cutout intersects controls");yield break;}
            }
            var safe=new Rect(-_worldViewport.x,70-_worldViewport.y,W,H-70);
            if(!_worldView.ProbeOpening(safe)) { Debug.LogError("MAP_FAIL hidden resource or camp"); yield break; }
            if(!_worldView.ProbeOpeningHits()) {Debug.LogError("MAP_FAIL projected bounds or target");yield break;}
            Debug.Log($"MAP_VIEW {map} {_worldView.ProbeState}");
            if(!_worldView.ProbeTransitions()) { Debug.LogError("MAP_FAIL rig transitions"); yield break; }
            void Tap(Vector2 point)
            {
                var pixel=_worldViewport.center+AtlasBearing.Pixels(point-_atlasCenter,_cellSize);
                if(AtlasAccepts(_worldViewport,pixel)) SelectAtlasPosition(_worldViewport,pixel);
            }
            for(int worker=0;worker<4;worker++)
                if(_realm.WorkerResource(worker)<0) { Debug.LogError("MAP_FAIL idle opening farmer "+worker);yield break; }
            Debug.Log("MAP_AUTOWORK opening=4");
            _mixProbe.StartTake("farmer");
            Tap(_worldView.ProbeFarmer);
            if(_worldPawn!=0) { Debug.LogError("MAP_FAIL farmer "+map); yield break; }
            // Let the representative finish before the next gesture. Three
            // consecutive orders in the same frame only play the last reply.
            yield return new WaitForSecondsRealtime(1.6f);
            Tap(GatherPoint(_realm.Cells[_realm.Local.Capital],2));
            if(_realm.WorkerResource(0)!=2) { Debug.LogError("MAP_FAIL mine "+map+" "+_notice); yield break; }
            var farmer=_realm.Pawn(0);
            var iron=_realm.Local.Coins;
            string motionFailure=null;
            for(int step=0;step<2;step++)
            {
                string clip=step==0?"Walk":"Build";
                string bone=step==0?"Foot_L":"Blade";
                if(step==1 && farmer.Arrives>_realm.Time) _realm.Advance(farmer.Arrives-_realm.Time);
                float change=0;
                // The first observed foot position may be mid-stride. Measure the
                // span across real rendered poses without changing the threshold.
                var poses=new System.Collections.Generic.List<Vector3>(32);
                int frames=0;
                for(int sample=0;sample<24 && change<.18f;sample++)
                {
                    _skipResumeDelta=true;
                    _accumulator+=.075;
                    yield return new WaitForEndOfFrame();
                    if(!_worldView.ProbeBone(0,clip,bone,out var pos)) continue;
                    foreach(var prior in poses)
                        change=Mathf.Max(change,Vector3.Distance(prior,pos));
                    poses.Add(pos);
                    if(frames==0 || change>=.18f)
                    {
                        int shot=step*2+(frames==0?0:1);
                        CaptureMapFrame($"motion-{shot}");
                    }
                    frames++;
                }
                Debug.Log($"MAP_MOTION {clip} {bone} displacement={change} frames={frames}");
                if(change<.18f)
                {
                    motionFailure+=$" {clip} span={change} frames={frames}";
                    Debug.LogWarning("MAP_MOTION pending failure"+motionFailure);
                }
            }
            _mixProbe.FinishTake();
            long due=_realm.Local.Gathering[0].Due;
            if(_realm.Time<due && _realm.Local.Coins==iron) _realm.Advance(due-_realm.Time);
            if(_realm.Local.Coins<=iron) { Debug.LogError("MAP_FAIL unpaid trade"); yield break; }
            Debug.Log($"MAP_TRADE coins={iron}->{_realm.Local.Coins}");
            var food=_realm.Local.Food;
            var wood=_realm.Local.Coins;
            SelectWorldPawn(1); GatherResource(0);
            SelectWorldPawn(2); GatherResource(1);
            if(_realm.WorkerResource(1)!=0 || _realm.WorkerResource(2)!=1)
            { Debug.LogError("MAP_FAIL field or timber "+_notice); yield break; }
            SelectWorldPawn(0);
            long finish=System.Math.Max(_realm.Pawn(1).Arrives,_realm.Pawn(2).Arrives)+RealmState.WorkerSeconds;
            if(finish>_realm.Time) _realm.Advance(finish-_realm.Time);
            float foodMotion=0,woodMotion=0;
            Vector3 firstFood=Vector3.zero,firstWood=Vector3.zero;
            bool sampled=false;
            // SwiftShader may present less than a frame per second. Sample
            // actual gameplay at 100 ms intervals to avoid aliasing the sickle cycle.
            int workFrames=0;
            for(int sample=0;sample<24 && (foodMotion<.14f || woodMotion<.14f);sample++)
            {
                _skipResumeDelta=true;
                _accumulator+=.1;
                yield return new WaitForEndOfFrame();
                if(!_worldView.ProbeBone(1,"HoeHarvest","Blade",out var f) ||
                   !_worldView.ProbeBone(2,"Attack","Blade",out var w)) continue;
                workFrames++;
                if(!sampled) {firstFood=f;firstWood=w;sampled=true;}
                foodMotion=Mathf.Max(foodMotion,Vector3.Distance(firstFood,f));
                woodMotion=Mathf.Max(woodMotion,Vector3.Distance(firstWood,w));
            }
            Debug.Log($"MAP_WORK food={food}->{_realm.Local.Food} coins={wood}->{_realm.Local.Coins} motion={foodMotion},{woodMotion} frames={workFrames}");
            if(foodMotion<.14f || woodMotion<.14f || food>=_realm.Local.Food || wood>=_realm.Local.Coins)
            { Debug.LogError("MAP_FAIL harvesting"); yield break; }
            // Observe an assigned worker at true camera scale. Match the
            // rig test's bounded time steps to avoid skipping a full swing.
            var priorCenter=_atlasCenter;
            float priorZoom=_cellSize;
            _realm.PawnPosition(_realm.Pawn(1),_realm.Time,out float fx,out float fy);
            _cellSize=MaxWorldScale;
            WorldFocus=_worldView.PreviewFoot(new Vector2(fx,fy));
            ClampAtlas();
            _skipResumeDelta=true;
            yield return new WaitForEndOfFrame();
            _mixProbe.StartTake("harvest");
            SelectWorldPawn(1);
            var captureStart=Time.realtimeSinceStartup;
            for(int frame=0;frame<120 && (frame<28 || Time.realtimeSinceStartup-captureStart<6);frame++)
            {
                _skipResumeDelta=true;
                _accumulator+=.125;
                yield return new WaitForEndOfFrame();
                _mixProbe.Picture();
            }
            _mixProbe.FinishTake();
            CaptureMapFrame("actor-close");
            _atlasCenter=priorCenter;
            _cellSize=priorZoom;
            SelectWorldPawn(0);
            _realm.StopPawn(0);
            yield return new WaitForSecondsRealtime(.5f);
            yield return new WaitForEndOfFrame();
            if(!_worldView.ProbeBone(0,"Idle","Foot_L",out _))
            { Debug.LogError("MAP_FAIL stop"); yield break; }
            var target=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY);
            var center=_atlasCenter;
            Vector2 Pixel(Vector2 v) => _worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(v)-center,_cellSize);
            if(!_realm.Local.Founded || _realm.Powers.Exists(f=>f.Active&&!f.Founded) ||
               _realm.CanBuildWorld("base",(int)target.x,(int)target.y)=="" || _placingCapital)
            { Debug.LogError("MAP_FAIL initial capitals "+map); yield break; }
            CaptureMapFrame($"preview-{map}");
            var city=Pixel(target);
            BeginAtlasDrag(_worldViewport,city);
            ContinueAtlasDrag(_worldViewport,city+Vector2.right*45);
            if(_dragPreview || _atlasCenter==center || _realm.Local.HomeX!=(int)target.x || _realm.Local.HomeY!=(int)target.y)
            { Debug.LogError("MAP_FAIL locked "+map); yield break; }
            CancelAtlasInput();
            // The actual palace mesh, gate road and hit target must survive
            // releasing every detail tile at full extent and streaming back in.
            WorldHome();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot($"city-{map}",_worldView.ProbeCity)) yield break;
            InspectBearing(57,_worldFrame.center-_worldViewport.center);
            yield return WaitForMapFrame(()=>_worldView.ProbeOrbit(57));
            if(!CheckMapShot("city-orbit",_worldView.ProbeOrbit(57))) yield break;
            InspectBearing(-MapBearing.Degrees,_worldFrame.center-_worldViewport.center);
            yield return WaitForMapFrame(()=>_worldView.ProbeOrbit(0));
            if(!_worldView.ProbeOrbit(0)) { Debug.LogError("MAP_FAIL return north"); yield break; }
            var townFocus=WorldFocus;
            var townScale=_cellSize;
            ToggleWorldOverview();
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            if(!CheckMapShot("overview",AtWorldOverview && _worldView.ProbeCoverage(safe))) yield break;
            ToggleWorldOverview();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("city-return",_worldView.ProbeCity && Mathf.Abs(_cellSize-townScale)<.001f &&
                Vector2.Distance(WorldFocus,townFocus)<.05f)) yield break;

            // The stopped farmer is still selected after the return trip.
            // A second slow selection would deselect him, letting the faction
            // name over the north-west corner consume the navigation tap.
            if(_worldPawn!=0 || !_worldSelectedPawns.Contains(0) || farmer.Order!=WorldPawnOrder.Idle)
            { Debug.LogError("MAP_FAIL overview lost farmer "+_worldPawn);yield break; }
            long order=farmer.Started;
            InspectZoom(WorldFit/_cellSize,Vector2.zero);
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            if(!AtWorldOverview || !_worldView.ProbeCoverage(safe))
            { Debug.LogError("MAP_FAIL gesture overview "+_worldView.ProbeState); yield break; }
            InspectBearing(31,Vector2.zero);
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            if(!CheckMapShot("overview-orbit",_worldView.ProbeCoverage(safe) &&
                Mathf.Abs(MapBearing.Degrees-31)<.01f)) yield break;
            InspectBearing(-MapBearing.Degrees,Vector2.zero);
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            if(!_worldView.ProbeCoverage(safe) || Mathf.Abs(MapBearing.Degrees)>.01f)
            {Debug.LogError("MAP_FAIL rotated overview return");yield break;}
            var northWest=new Vector2(33,32);
            Tap(northWest);
            if(StrategicView || _cellSize!=16 || MapBearing.Degrees!=0 || Vector2.Distance(WorldFocus,northWest)>.05f)
            { Debug.LogError($"MAP_FAIL focus {WorldFocus} farmer={_worldPawn} layer={_layerBar} highlighted={_worldView.Highlight}"); yield break; }
            Debug.Log($"MAP_NAV northwest={WorldFocus} farmer={_worldPawn}");
            var corner=new Vector2(12,12);
            BeginAtlasDrag(_worldViewport,_worldFrame.center);
            ContinueAtlasDrag(_worldViewport,_worldFrame.center+AtlasBearing.Pixels(northWest-corner,_cellSize));
            ClampAtlas();
            CancelAtlasInput();
            yield return WaitForMapFrame(()=>_worldView.ProbeEdge);
            if(!CheckMapShot("northwest-fixed",_worldView.ProbeEdge && _cellSize==16 && MapBearing.Degrees==0 &&
                Vector2.Distance(WorldFocus,corner)<.05f &&
                !_placingCapital && _realm.Buildings.Count==0 && _realm.Local.Founded &&
                _realm.Local.HomeX==(int)target.x && _realm.Local.HomeY==(int)target.y &&
                _worldPawn==0 && farmer.Started==order &&
                farmer.Order==WorldPawnOrder.Idle)) yield break;

            // The fixed play view cannot contain the full y=7..34 sample strip.
            // Reproduce the historical reference framing for the rim measurement
            // only after exercising overview navigation and dragging at 16.
            float rimScale=Mathf.Clamp(Mathf.Min(_worldFrame.width,_worldFrame.height)/68f,3f,18f);
            InspectZoom(rimScale/_cellSize,_worldFrame.center-_worldViewport.center);
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeEdge);
            if(!CheckMapShot("northwest",_worldView.ProbeEdge && Vector2.Distance(WorldFocus,corner)<.05f &&
                Mathf.Approximately(_cellSize,rimScale))) yield break;

            // Navigate across the map and pan over a real tile seam without
            // clearing the selected worker.
            ToggleWorldOverview();
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            var westBank=new Vector2(1787,671);
            var crossing=new Vector2(1801,667);
            Tap(westBank);
            if(_cellSize!=16 || MapBearing.Degrees!=0)
            { Debug.LogError("MAP_FAIL west bank command camera"); yield break; }
            float zoom=Mathf.Min(_worldFrame.width/51,_worldFrame.height/34);
            InspectZoom(zoom/_cellSize,_worldFrame.center-_worldViewport.center);
            BeginAtlasDrag(_worldViewport,_worldFrame.center);
            ContinueAtlasDrag(_worldViewport,_worldFrame.center+AtlasBearing.Pixels(westBank-crossing,_cellSize));
            ClampAtlas();
            CancelAtlasInput();
            yield return WaitForMapFrame(()=>_worldView.ProbeBridge);
            if(!CheckMapShot("crossing",_worldView.ProbeBridge && Vector2.Distance(WorldFocus,crossing)<.05f &&
                _worldPawn==0 && farmer.Started==order && farmer.Order==WorldPawnOrder.Idle)) yield break;
            WorldHome();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("home-return",_worldView.ProbeCity && Mathf.Abs(_cellSize-16)<.001f)) yield break;
            // Additional inspection views of the same settlement, with a whole
            // building shot before the gate fills the frame at maximum zoom.
            // Deselect through the ordinary HUD path after verifying order retention.
            ClearWorldSelection();
            var seatPoint=WorldPoint(_realm.Cells[_realm.Local.Capital]);
            var anchor=_worldFrame.center-_worldViewport.center;
            InspectZoom(Mathf.Min(_worldFrame.width/26f,_worldFrame.height/25f)/_cellSize,anchor);
            WorldFocus=seatPoint-Vector2.up*2f;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("city-framed",_worldView.ProbeCity)) yield break;
            InspectZoom(MaxWorldScale*1.01f/_cellSize,anchor);
            // Frame the south threshold and its approach independently of
            // the roof close-up and the actual Android tap on the keep.
            WorldFocus=_worldView.ProbeThreshold-Vector2.up*2.4f;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("city-threshold",_worldView.ThresholdVisible &&
                Mathf.Approximately(_cellSize,MaxWorldScale))) yield break;
            WorldFocus=seatPoint-Vector2.up*2.88f;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("city-close",_worldView.ProbeOrbit(0) && Mathf.Approximately(_cellSize,MaxWorldScale))) yield break;
            if(!RequestAndroidTap("capital",true,_realm.Local.Capital))yield break;
            yield return WaitForMapFrame(()=>_worldSiteSelected && _land==_realm.Local.Capital &&
                Mathf.Abs(_cellSize-16)<.001f && _worldView.ProbeCity);
            if(!_worldSiteSelected || _land!=_realm.Local.Capital || Mathf.Abs(_cellSize-16)>.001f ||
                !_worldView.ProbeCity)
            {Debug.LogError("MAP_FAIL Android capital tap "+_worldView.ProbeState);yield break;}
            _probeTouch=null;
            Debug.Log("MAP_TAP_PASS capital zoom=16");
            EmpireClose();
            yield return new WaitForEndOfFrame();
            // Inspect the authored full meshes, never a replacement scene.
            foreach(var spot in new[] {
                (shot:"river-junk",mesh:"Junk",at:new Vector2(2050,760),height:4f,width:20f),
                (shot:"spring-ridge",mesh:"CliffA",at:new Vector2(1308.548f,595.321f),height:8f,width:32f),
                (shot:"wheat",mesh:"FieldFarm",at:new Vector2(1497.82f,528.674f),height:3.5f,width:15f),
                (shot:"stone-arch",mesh:"ArchBridge",at:new Vector2(1341.172f,600.993f),height:2f,width:23f) })
            {
                bool arch=spot.shot=="stone-arch";
                if(arch) InspectBearing(-63,anchor);
                InspectZoom(Mathf.Min(_worldFrame.width,_worldFrame.height)/spot.width/_cellSize,anchor);
                WorldFocus=MapBearing.Forward(spot.at)-Vector2.up*(spot.height*WorldAtlasView.ProjectionSlope);
                ClampAtlas();
                yield return WaitForMapFrame(()=>_worldView.ProbeScenery(spot.mesh,spot.at));
                if(!CheckMapShot(spot.shot,_worldView.ProbeScenery(spot.mesh,spot.at))) yield break;
                if(arch) InspectBearing(63,anchor);
            }
            // Inspect real, unowned sites with their live garrisons. The four
            // names must resolve to neutral meshes, including the two aliases
            // whose source map IDs are shared with player structures.
            foreach(var entry in new[] {
                (shot:"neutral-hamlet",kind:WorldSite.Village,mesh:"Hamlet",height:1.27f),
                (shot:"neutral-city",kind:WorldSite.City,mesh:"City",height:1.72f),
                (shot:"neutral-camp",kind:WorldSite.Bandits,mesh:"Bandits",height:1.36f),
                (shot:"neutral-pass",kind:WorldSite.Pass,mesh:"Checkpoint",height:1.86f) })
            {
                var visited=new System.Collections.Generic.HashSet<int>();
                while(true)
                {
                    var place=NextNeutralShot(_realm.Cells,entry.kind,visited);
                    if(place==null){Debug.LogError($"MAP_FAIL no {entry.mesh} at {_realm.Time}");yield break;}
                    _cellSize=Mathf.Min(MaxWorldScale,Mathf.Min(_worldFrame.width,_worldFrame.height)/8.5f);
                    // The second pass recentres on the loaded relief. Only a real
                    // ownership change permits another target. A mesh, clipping
                    // or hit-test failure on a neutral site must still fail QA.
                    for(int pass=0;pass<2;pass++)
                    {
                        WorldFocus=_worldView.SitePoint(place)-Vector2.up*(entry.height*WorldAtlasView.ProjectionSlope);
                        ClampAtlas();
                        yield return WaitForMapFrame(()=>place.Owner>=0 || _worldView.ProbeNeutral(place,entry.mesh));
                        if(place.Owner>=0)break;
                        if(!_worldView.ProbeNeutral(place,entry.mesh))
                        {Debug.LogError($"MAP_FAIL {entry.mesh} id={place.Id} owner={place.Owner} {_worldView.ProbeState}");yield break;}
                    }
                    if(place.Owner>=0)
                    {
                        Debug.Log($"MAP_RESELECT {entry.mesh} id={place.Id} owner={place.Owner} time={_realm.Time}");
                        continue;
                    }
                    if(!CheckMapShot(entry.shot,_worldView.ProbeNeutral(place,entry.mesh)))yield break;
                    Debug.Log($"MAP_NEUTRAL {entry.mesh} id={place.Id} owner={place.Owner} garrison={place.Garrison}");
                    break;
                }
            }
            WorldHome();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!_worldView.ProbeCity){Debug.LogError("MAP_FAIL build backdrop");yield break;}
            OpenWorldBuild();
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("build-grid");
            if(!_worldBuildOpen || !_empireAtlas || _overlayBlock!=BuildDrawer ||
                BuildDrawer.width*BuildDrawer.height>W*H*.20f || AtlasAccepts(_worldViewport,_worldViewport.center))
            { Debug.LogError("MAP_FAIL construction UI"); yield break; }
            OpenWorldBuild();
            InspectLand(_realm.Local.Capital);
            _worldSiteSelected=true;
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("capital-menu");
            if(_overlayBlock!=DetailCard || AtlasAccepts(_worldViewport,DetailCard.center) ||
                !AtlasAccepts(_worldViewport,new Vector2(W*.5f,H*.40f)))
            { Debug.LogError("MAP_FAIL capital card hit area"); yield break; }
            EmpireClose();
            ShowMenu();
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("pause-menu");
            _page=_resume;
            yield return new WaitForEndOfFrame();
            ChooseWorldBlueprint("camp");
            var home=_realm.Local;
            int bestCamp=int.MaxValue;
            for(int dx=-18;dx<=18;dx++)
            for(int dy=-18;dy<=18;dy++)
            {
                int score=(dx-10)*(dx-10)+(dy-5)*(dy-5);
                if(score>=bestCamp || _realm.CanBuildWorld("camp",home.HomeX+dx,home.HomeY+dy)!="") continue;
                bestCamp=score;
                _candidate=new Vector2(home.HomeX+dx,home.HomeY+dy);
            }
            if(bestCamp==int.MaxValue){Debug.LogError("MAP_FAIL no camp plot");yield break;}
            _cellSize=MaxWorldScale;
            WorldFocus=_worldView.PreviewFoot(_candidate)-Vector2.up;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeCampPlan);
            if(!CheckMapShot("barracks-preview",_worldView.ProbeCampPlan)) yield break;
            _mixProbe.StartTake("construction");
            ConfirmSettlement();
            var barracks=_realm.Buildings.Find(b=>b.Kind=="camp");
            if(barracks==null){Debug.LogError("MAP_FAIL camp placement "+_notice);yield break;}
            for(int frame=0;frame<8;frame++)
            {
                _skipResumeDelta=true;
                _accumulator+=.2;
                yield return new WaitForEndOfFrame();
            }
            _realm.Advance(System.Math.Max(1,barracks.Due-_realm.Time));
            yield return WaitForMapFrame(()=>_worldView.ProbeBarracks);
            yield return new WaitForSecondsRealtime(1.5f);
            _mixProbe.FinishTake();
            if(!CheckMapShot("barracks",barracks.Ready && _worldView.ProbeBarracks)) yield break;
            if(!CheckMapShot("camp-close",_worldView.BuildingVisible(barracks.Id))) yield break;
            InspectBearing(57,anchor);
            yield return WaitForMapFrame(()=>_worldView.ProbeBarracks);
            if(!CheckMapShot("camp-orbit",_worldView.ProbeBarracks && _worldView.BuildingVisible(barracks.Id) &&
                Mathf.Abs(MapBearing.Degrees-57)<.01f)) yield break;
            EmpireClose();
            yield return new WaitForEndOfFrame();
            if(!RequestAndroidTap("barracks",false,barracks.Id))yield break;
            yield return WaitForMapFrame(()=>_worldBuilding==barracks.Id && _panelId==barracks.Id);
            if(_worldBuilding!=barracks.Id || _panelId!=barracks.Id || Mathf.Abs(MapBearing.Degrees-57)>.01f)
            {Debug.LogError("MAP_FAIL Android barracks tap "+_worldView.ProbeState);yield break;}
            _probeTouch=null;
            Debug.Log("MAP_TAP_PASS barracks bearing=57");
            CaptureMapFrame("training");
            EmpireClose();
            InspectBearing(-MapBearing.Degrees,anchor);
            yield return WaitForMapFrame(()=>_worldView.ProbeBarracks);
            // Stage the same live campaign, never create a separate demo map.
            yield return new WaitForEndOfFrame();
            if(_realm.Enlist(_realm.Player,barracks.Id,0,2)!="" ||
               _realm.Enlist(_realm.Player,barracks.Id,2,1)!="")
            { Debug.LogError("MAP_FAIL mixed troop training"); yield break; }
            barracks.RallyGroup=2;
            _realm.Advance(RealmState.Seconds[0]);
            var saved=JsonUtility.ToJson(new SaveGame { World=true,Realm=_realm,Side=_realm.Player });
            var copy=JsonUtility.FromJson<SaveGame>(saved).Realm;
            LoadOpenPlots(copy);
            if(!copy.ValidWorld() || copy.Reserved(copy.Player)!=2 ||
               !copy.Buildings.Exists(b=>b.Id==barracks.Id&&b.RallyGroup==2))
            { Debug.LogError("MAP_FAIL live queue save");yield break; }
            int trainTime=RealmState.Seconds[0]+RealmState.Seconds[2];
            copy.Advance(trainTime);
            _realm.Advance(trainTime);
            if(copy.Reserved(copy.Player)!=0 || copy.Pawns.FindAll(v=>v.CommandGroup==2).Count!=3 ||
               _realm.Pawns.FindAll(v=>v.CommandGroup==2).Count!=3)
            { Debug.LogError("MAP_FAIL duplicate or missing recruits");yield break; }
            Debug.Log("MAP_DISPATCH save=2 restored=3");
            // Same save, normal upgrade and placement rules. Site shots only
            // count when the correct rendered mesh is at the paid-for plot.
            ClearWorldSelection();
            var savedFocus=WorldFocus;
            int price=home.Tier<2?250:0;
            foreach(string kind in RealmState.Sites)
                if(kind!="base" && kind!="camp") price+=RealmState.Price(kind);
            for(int i=0;i<24 && home.Coins<price;i++) _realm.Advance(15);
            if(home.Coins<price || (home.Tier<2 && _realm.UpgradeTown(_realm.Player)!=""))
            { Debug.LogError("MAP_FAIL site funds or upgrade"); yield break; }
            foreach(string kind in RealmState.Sites)
            {
                if(kind=="base" || kind=="camp") continue;
                var site=PlaceReviewSite(kind);
                if(site==null) { Debug.LogError("MAP_FAIL no site "+kind); yield break; }
                _realm.Advance(System.Math.Max(1,site.Due-_realm.Time));
                WorldFocus=_worldView.PreviewFoot(new Vector2(site.X,site.Y))-Vector2.up*1.6f;
                ClampAtlas();
                yield return WaitForMapFrame(()=>_worldView.ProbeBuiltSite(site));
                if(!CheckMapShot("site-"+kind,_worldView.ProbeBuiltSite(site))) yield break;
            }
            WorldFocus=savedFocus;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeBarracks);
            var wheelPoint=_worldFrame.center;
            if(!AtlasAccepts(_worldViewport,wheelPoint))
            { Debug.LogError("MAP_FAIL map center blocked");yield break; }
            // Exercise production drag handlers. OS touch phases are covered
            // separately in world-hud.ps1. No fake OS touch events are sent.
            BeginAtlasDrag(_worldViewport,wheelPoint);
            yield return new WaitForSecondsRealtime(.45f);
            ContinueAtlasDrag(_worldViewport,wheelPoint);
            ContinueAtlasDrag(_worldViewport,wheelPoint+new Vector2(0,68));
            if(!_wheel||WheelSector()!=2){Debug.LogError("MAP_FAIL all-army wheel");yield break;}
            FinishTrace(_worldViewport);
            if(_worldSelectedPawns.Count<3){Debug.LogError("MAP_FAIL recruit selection");yield break;}
            BeginAtlasDrag(_worldViewport,wheelPoint);
            yield return new WaitForSecondsRealtime(.45f);
            ContinueAtlasDrag(_worldViewport,wheelPoint);
            ContinueAtlasDrag(_worldViewport,wheelPoint-new Vector2(96,68));
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("command-wheel");
            FinishTrace(_worldViewport);
            yield return new WaitForEndOfFrame();
            if(!_groups||!_quickSelect||!_subsetOnly){Debug.LogError("MAP_FAIL subset wheel");yield break;}
            CaptureMapFrame("army-filter");
            FilterArmy(2,true);
            if(_worldSelectedPawns.Count!=1||_realm.Pawn(_worldPawn)?.Troop!="bow")
            { Debug.LogError("MAP_FAIL bow subset");yield break; }
            Debug.Log("MAP_DISPATCH wheel=army filter=bow");
            Paused=true;
            BeginPlan();
            long planStart=_realm.Time;
            var archer=_realm.Pawn(_worldPawn);
            long held=archer.Started;
            PlanMark(new Vector2(barracks.X-2,barracks.Y+3));
            PlanMark(new Vector2(barracks.X+2,barracks.Y+3));
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("march-plan");
            UndoMark();
            if(!_planning||_marchPlan.Count!=1||_realm.Time!=planStart||archer.Started!=held)
            { Debug.LogError("MAP_FAIL paused orders");yield break; }
            LeavePlan();
            Paused=false;
            EmpireClose();
            Debug.Log("MAP_DISPATCH planning=2 undo=1");
            // Preserve the map evidence even if a motion check failed. The
            // Android job still fails and cannot emit MAP_PASS in this case.
            if(motionFailure!=null) { Debug.LogError("MAP_FAIL frozen"+motionFailure); yield break; }
            // The real campaign must retain its camera, simulation and host state throughout capture.
            // The first serialized province can be across the continent and
            // change hands before arrival. Use a nearby, non-hostile neutral
            // garrison in this same match to isolate one real 4 v 2 contact.
            var field=_realm;
            ClearWorldSelection();
            var destination=ReviewBattleTarget(field);
            if(destination==null){Debug.LogError("MAP_FAIL field target");yield break;}
            Debug.Log($"MAP_DEFENDERS id={destination.Id} owner={destination.Owner} garrison={destination.Garrison}");
            int sent=0;
            long arrival=field.Time;
            // Include the archer just trained in the player's own barracks.
            for(int pass=0;pass<2;pass++)foreach(var unit in field.Pawns)
            {
                if(unit.Kind!=WorldPawnKind.Army || field.PawnSoldiers(unit)!=1 ||
                   (unit.Troop=="bow")!=(pass==0) || unit.Order==WorldPawnOrder.Attack)continue;
                if(field.MovePawn(unit.Id,destination.X+4,destination.Y,destination.Id)!="")continue;
                arrival=System.Math.Max(arrival,unit.Arrives);
                if(++sent==4 || pass==0)break;
            }
            if(sent!=4){Debug.LogError("MAP_FAIL field muster");yield break;}
            field.Advance(arrival-field.Time);
            var assault=field.Jobs.Find(j=>j.Kind=="move" && j.To==destination.Id && j.Side==field.Player);
            if(assault==null || assault.Due!=field.Time+1 || assault.Number!=4 || destination.Owner>=0 || destination.Garrison!=2)
            {Debug.LogError("MAP_FAIL field approach "+destination.Id);yield break;}
            _accumulator=0;
            _cellSize=72;
            WorldFocus=_worldView.PreviewFoot(new Vector2(destination.X+4,destination.Y))-Vector2.up*1.2f;
            ClampAtlas();
            float wait=Time.realtimeSinceStartup+90;
            do
            {
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
            }while(!_worldView.ProbeAssault(assault) && Time.realtimeSinceStartup<wait);
            if(!_worldView.ProbeAssault(assault))
            {Debug.LogError("MAP_FAIL field assembly "+_worldView.ProbeState);yield break;}
            // Freeze only wall-clock catch-up. Sample the production camera,
            // uploaded rigs and flight mesh against the normal simulation clock.
            _mixProbe.StartTake("field");
            foreach(var pose in new[]{(time:.40,name:"field-ready"),(time:.67,name:"field-draw"),
                                       (time:.86,name:"field-shot"),(time:.99,name:"field-strike")})
            {
                _accumulator=pose.time;
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
                if(!_worldView.ProbeAssault(assault,true) || !CaptureMapFrame(pose.name))
                {Debug.LogError("MAP_FAIL "+pose.name);yield break;}
                Debug.Log("MAP_STRIKE "+pose.name+" bow=FieldStrike "+_worldView.ProbeFight);
            }
            field.Advance(1);
            _accumulator=.16;
            if(field.HasLegacyFront || _page!=Page.World || assault.LastExchange!=field.Time ||
                !field.Jobs.Contains(assault) || assault.ContactTime<=0)
            {Debug.LogError("MAP_FAIL field contact");yield break;}
            for(int frame=0;frame<4;frame++){_skipResumeDelta=true;yield return new WaitForEndOfFrame();}
            _mixProbe.FinishTake();
            CaptureMapFrame("field-contact");
            Debug.Log("MAP_STRIKE field-contact "+_worldView.ProbeFight);
            for(int round=0;round<5 && field.Jobs.Contains(assault);round++)field.Advance(2);
            _accumulator=0;
            if(field!=_realm || _page!=Page.World || field.HasLegacyFront || destination.Owner!=field.Player)
            {Debug.LogError("MAP_FAIL field capture");yield break;}
            Debug.Log("MAP_FIELD capture=world host=none");
            Leave();
            Seed=2718;_watchOpening=false;_worldName="房主";_difficulty=1;
            if(!StartWorld()){Debug.LogError("MAP_FAIL linked start");yield break;}
            _realm.StartLink();
            _page=Page.World;
            _atlasId=System.Guid.NewGuid().ToString("N");
            _pin="391275";
            _link=new LanLink(true,"127.0.0.1",_pin);
            _room=new AtlasRoom{Seed=Seed};
            _ready=true;
            // Wait for the new atlas before starting the socket clock. The
            // listening host cannot advance until a guest connects and starts.
            yield return WaitForMapFrame(()=>_worldView!=null && _worldView.ProbeCity,"linked");
            if(_worldView==null || !_worldView.ProbeCity || _realm.Time!=0)
            {Debug.LogError("MAP_FAIL linked opening "+_worldView?.ProbeState);yield break;}
            using(var guest=new LanLink(false,"127.0.0.1",_pin))
            {
                float deadline=Time.realtimeSinceStartup+30;
                while(!(_link.Online && guest.Online) && Time.realtimeSinceStartup<deadline)yield return null;
                if(!_link.Online || !guest.Online){Debug.LogError("MAP_FAIL linked socket");yield break;}
                _started=true;
                SendSnapshot();
                deadline=Time.realtimeSinceStartup+30;
                string packet=null;
                while((packet=guest.Latest())==null && Time.realtimeSinceStartup<deadline)yield return null;
                if(packet==null || !packet.StartsWith("Z01")){Debug.LogError("MAP_FAIL linked frame");yield break;}
                var initial=JsonUtility.FromJson<AtlasFrame>(packet.Substring(3));
                if(initial?.Session!=_atlasId || initial.State==null || !initial.State.LinkedWorld)
                {Debug.LogError("MAP_FAIL linked session");yield break;}
                var remote=initial.State;
                long initialTime=remote.Time;
                remote.CopyTerrain(_realm);remote.SwapSeat();
                int visitor=remote.Player;
                if(!remote.ValidWorld() || visitor!=_realm.Peer || visitor==_realm.Player)
                {Debug.LogError("MAP_FAIL linked role");yield break;}
                // Submit the order emitted by the same guest training code as
                // the player. A literal unit index once requested a scout.
                int workers=remote.Local.Workers;
                RealmState.AtlasOrder workerOrder=null;
                remote.Forward=value=>workerOrder=value;
                string error=remote.Enlist(visitor,-1,RealmState.FarmerUnit,1);
                remote.Forward=null;
                if(error!="" || workerOrder==null || workerOrder.Op!="train" || workerOrder.A!=RealmState.FarmerUnit ||
                   !guest.Send("O"+JsonUtility.ToJson(workerOrder)))
                {Debug.LogError($"MAP_FAIL linked training request side={visitor} error={error}");yield break;}
                // PumpNetwork publishes BEFORE Advance. A training completion
                // therefore needs another normal host tick and a TCP delivery.
                // Give each phase its own window, checking the result first in
                // case a single software-rendered frame took longer than that.
                deadline=Time.realtimeSinceStartup+30;
                while(_realm.Powers[visitor].Workers==workers && guest.Online && _link.Online &&
                      _page==Page.World && Time.realtimeSinceStartup<deadline)yield return null;
                int hostCount=_realm.Powers[visitor].Workers;
                if(hostCount!=workers+1 || !guest.Online || !_link.Online || _page!=Page.World)
                {Debug.LogError($"MAP_FAIL linked production side={visitor} before={workers} host={hostCount} time={_realm.Time}");yield break;}
                int received=workers;
                long deliveredTime=initialTime;
                deadline=Time.realtimeSinceStartup+30;
                while(guest.Online && _link.Online && _page==Page.World)
                {
                    packet=guest.Latest();
                    if(packet!=null && packet.StartsWith("Z01"))
                    {
                        var delivery=JsonUtility.FromJson<AtlasFrame>(packet.Substring(3));
                        if(delivery?.Session==_atlasId && delivery.State?.Peer==visitor &&
                           delivery.State.LinkedWorld && delivery.State.Time>initialTime)
                        {
                            deliveredTime=delivery.State.Time;
                            received=delivery.State.Powers[visitor].Workers;
                            if(received!=workers)break;
                        }
                    }
                    if(Time.realtimeSinceStartup>=deadline)break;
                    yield return null;
                }
                if(received!=hostCount || _page!=Page.World)
                {Debug.LogError($"MAP_FAIL linked delivery side={visitor} before={workers} host={hostCount} guest={received} ticks={initialTime}/{_realm.Time}/{deliveredTime}");yield break;}
                if(!guest.Online || !_link.Online || _worldView==null || !_worldView.ProbeCity ||
                    !CheckMapShot("linked-world",_realm.LinkedWorld))
                {Debug.LogError("MAP_FAIL linked camera "+_worldView?.ProbeState);yield break;}
                Debug.Log($"MAP_LINK authority=host players=2 training=guest workers={workers}->{hostCount} synced={received} ticks={initialTime}/{_realm.Time}/{deliveredTime}");
            }
            Debug.Log($"MAP_PASS {map} {_worldView.ProbeState}");
            yield return TestSpectator();
        }

        // PR only. Exercise the real presenter, simulation and loopback transport.
        IEnumerator TestSpectator()
        {
            Leave();
            yield return new WaitForSecondsRealtime(1);
            EnterWatchMenu();
            yield return new WaitForEndOfFrame();
            CaptureWatch("lobby");
            if(_page!=Page.WorldSetup || !_watchOpening) { Debug.LogError("MAP_FAIL wrong spectator entry"); yield break; }
            _seedField="2718";
            BeginCampaign();
            if(!IsSpectating || _page!=Page.World || _realm?.WatchWorld!=true ||
                !_realm.AllAI || _realm.DirectControl || _realm.Powers.Count!=72 || !_realm.HasCampaignPlots)
            { Debug.LogError("MAP_FAIL spectator must share campaign atlas"); yield break; }
            // Advance while the actual world clock is running, then freeze the shot.
            Paused=false;
            _realm.Advance(900-_realm.Time);
            Paused=true;
            yield return new WaitForEndOfFrame();
            WatchNextConflict();
            yield return WaitForMapFrame(()=>_worldView!=null && _worldView.ProbeMarch,"spectator");
            if(_worldView==null || !_worldView.ProbeMarch || !CaptureWatch("world-march"))
            {Debug.LogError("MAP_FAIL spectator army "+_worldView?.ProbeState);yield break;}
            Debug.Log("WATCH_MARCH live=1 "+_worldView.ProbeState);
            Paused=false;
            _realm.Advance(300);
            Paused=true;
            if(_realm.Clashes.Count==0) { Debug.LogError("MAP_FAIL no campaign battle"); yield break; }
            ToggleWorldOverview();
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            if(!_worldView.ProbeOverview || !CaptureWatch("world-overview"))
            {Debug.LogError("MAP_FAIL spectator overview "+_worldView.ProbeState);yield break;}
            WatchNextConflict();
            _mixProbe.StartTake("battle");
            Paused=false;
            yield return new WaitForSecondsRealtime(5);
            _mixProbe.FinishTake();
            _mixProbe.StartTake("spectator");
            Paused=false;
            yield return new WaitForSecondsRealtime(5);
            _mixProbe.FinishTake();
            Leave();
            yield return null;
            Debug.Log("WATCH_PASS campaign atlas");
            _mixProbe.Detach();
            Debug.Log("MAP_DONE");
        }

        private static bool CaptureWatch(string view) => CaptureMapFrame("watch-"+view,view!="lobby");
    }
}
