// Copied into the staged Android project for PRs only. Requires an explicit launch extra.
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
        internal bool ProbeBounded => _resident>0 && _resident<=TileLimit && _resident<TileCount;

        // The bridge centred on (1801.694, 667.888) lives in tile 7.
        // Its western third projects over tile 6. Check the actual planks on
        // both sides, as well as the mesh that should be visible to the player.
        internal bool ProbeCrossing => ReadyAt(1796,671) && ReadyAt(1805,666) &&
            Mathf.Abs(Height(1796.385f,670.641f,0)-1.197f)<.04f &&
            Mathf.Abs(Height(1804.88f,666.236f,0)-1.198f)<.04f &&
            _props.Exists(p=>p.gameObject.activeSelf && p.sharedMesh!=null &&
                p.sharedMesh.name=="Bridge" && Mathf.Abs(p.transform.localPosition.x-1801.694f)<.01f);
    }

    internal sealed partial class WorldAtlasView
    {
        internal string ProbeState => $"rt={_target?.width}x{_target?.height} msaa={_target?.antiAliasing} ready={_ready} pawns={_pawnHits.Count} actors={_actorsSeen.Count} resources={_resourceHits.Count} tiles={_art?.ProbeResident} capitalGround={_art?.ProbeGroundPatches} props={_art?.VisibleScenery} meshFaces={_art?.DetailFaces} sites={_siteHits.Count} palace={_art?.CapitalBuilt} avenue={_art?.AvenueVisible} zoom={_scale:F3} drawn={_drawn}";
        internal bool ProbeReady => _ready && _art!=null && _art.ProbeBounded && _art.VisibleScenery>=3 && _art.DetailFaces>0 &&
            _actorsSeen.Count>=5 && _actorsSeen.Contains(0) && _pawnHits.Exists(h=>h.Id==0) &&
            _siteHits.Exists(h=>h.Id==_realm.Local.Capital) && _resourceHits.Count==3 && _campLabels.Count==0 && _realm.Local.Founded;
        private bool ProbeKeep(Mesh mesh) => mesh!=null &&
            (_scale>=5f ? mesh.name=="base" && mesh.GetIndexCount(0)>900000 :
                           mesh.name=="baseFar" && mesh.GetIndexCount(0)<105000);
        internal bool ProbePreview => _placing && _valid && _cityPreview!=null && _cityPreview.activeSelf &&
            _cityPreview.GetComponent<MeshFilter>().sharedMesh is Mesh preview && ProbeKeep(preview);
        internal bool ProbeCampPlan => _placing && _valid && _cityPreview!=null && _cityPreview.activeSelf &&
            _cityPreview.GetComponent<MeshFilter>().sharedMesh?.name=="Barracks";
        internal bool ProbeBarracks => ProbeRendered && !_placing && _instances.Exists(slot=>
            slot.gameObject.activeSelf && slot.sharedMesh?.name=="Barracks" &&
            slot.sharedMesh.GetIndexCount(0)>30000 && Mathf.Abs(slot.transform.localScale.x-RealmState.SiteScale("camp"))<.001f);
        internal bool ProbeBuiltSite(WorldBuilding site)
        {
            if(!ProbeRendered || _placing || !site.Ready || !BuildingVisible(site.Id)) return false;
            foreach(var slot in _instances)
            {
                if(!slot.gameObject.activeSelf || slot.sharedMesh?.name!=BuildingModel(site.Kind)) continue;
                var point=slot.transform.localPosition;
                if(Mathf.Abs(point.x-site.X)>.01f || Mathf.Abs(point.z+site.Y)>.01f) continue;
                if(Mathf.Abs(slot.transform.localScale.x-RealmState.SiteScale(site.Kind))<.001f) return true;
            }
            return false;
        }
        internal bool ProbeRendered => _ready && _art!=null && _drawn==_requested && _drawnBearing.Degrees==Bearing.Degrees &&
            _target!=null && _target.IsCreated() && _realm.Cells.TrueForAll(c=>c.Visible && c.Known);
        internal bool ProbeOverview => ProbeRendered && !_art.Detailed && _art.ProbeResident==0;
        internal bool ProbeEdge => ProbeRendered && _art.ProbeBounded && _art.ReadyAt(12,12);
        internal bool ProbeBridge => ProbeRendered && _art.ProbeBounded && _art.ProbeCrossing;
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
            return ProbeOverview && safe.Contains(ScreenPoint(Vector2.zero)) &&
                safe.Contains(ScreenPoint(new Vector2(_realm.Width,_realm.WorldHeight)));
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
                if(name=="city-close")
                {
                    Debug.Log($"MAP_GATE vermilion={red} tile={tile} depth={_camera.nearClipPlane}/{_camera.farClipPlane}");
                    if(red<24 || tile<24 || high-low<90) return false;
                }
                return lit>1200 && high-low>=18 && magenta<24;
            }
            finally { RenderTexture.active=old; Object.Destroy(image); }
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
        internal bool ProbeTransitions()
        {
            foreach(string key in new[]{"C_farmer","K_guard","K_pike","K_bow","K_medic","K_cavalry","K_scout","K_ram","K_breaker"})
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
                    foreach(string clip in new[]{"Idle",gait,action,engine?"Idle":"Rest",gait})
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

        internal bool ProbeCombat()
        {
            var rig=HanModelInstance.Create("K_guard",_root.transform,_actorMaterial);
            if(rig==null) return false;
            try
            {
                rig.Root.SetActive(false);
                var unit=new SimUnit {Id=5,Kind="guard",Engaged=true};
                var motion=new HanUnitMotion(rig,unit,0);
                var foot=rig.Bone("Foot_L");
                var hand=rig.Bone("Hand_R");
                if(foot==null || hand==null) return false;
                float travel=0,attack=0;
                Vector3 start=Vector3.zero;
                for(int j=0;j<40;j++)
                {
                    bool moving=j<20;
                    motion.Advance(unit,moving,moving?.05f:0,.05f,100+j);
                    motion.Sample(unit,moving,j*.05f,moving?10:(j-20)*.04f,120,10,10,100+j);
                    var pose=rig.Root.transform.InverseTransformPoint((moving?foot:hand).position);
                    if(j==0 || j==20) start=pose;
                    if(moving) travel=Mathf.Max(travel,Vector3.Distance(start,pose));
                    else attack=Mathf.Max(attack,Vector3.Distance(start,pose));
                }
                Debug.Log($"MAP_COMBAT guard foot={travel} hand={attack}");
                return travel>.1f && attack>.1f;
            }
            finally { Object.Destroy(rig.Root); }
        }

        internal Vector2 ProbeFarmer => _pawnHits.Find(h=>h.Id==0).Body.center;

    }

    public sealed partial class RtsInputController
    {
        // Keep the automatic director from changing the camera mid-sample.
        internal void ProbeManualCamera() => TakeCamera();
        internal void ProbeNextView() => SpectatorButton("watchView",false);
    }

    public sealed partial class BattleBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CheckMapTestIntent()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent=activity.Call<AndroidJavaObject>("getIntent");
            if (!intent.Call<bool>("getBooleanExtra","worldProbe",false)) return;
            var app=UnityEngine.Object.FindFirstObjectByType<BattleBootstrap>();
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
                if(name.StartsWith("site-") || name=="camp-close" || name=="camp-orbit" || name=="march-plan" || name=="command-wheel" || name=="army-filter" || name=="barracks" || name=="training" || name=="build-grid" || name=="home" || name=="capital-menu" || name=="stone-arch" || name=="wheat" || name=="city-close" || name=="city-orbit" || name=="city-framed" || name=="home-return" || name=="overview" || name=="crossing")
                    File.WriteAllBytes(Path.Combine(Application.persistentDataPath,name+".jpg"),image.EncodeToJPG(92));
                if(name=="camp-close" || name=="camp-orbit" || name=="city-close" || name=="stone-arch")
                    return GroundFillsDisplay(image,name);
                return !checkBattle || CheckWatchPixels(image,name);
            }
            finally { RenderTexture.active=old; Destroy(image); }
        }

        // Terrain uploads, the offscreen camera and IMGUI complete on
        // different frames. Let the frame reach the display before capture.
        static IEnumerator WaitForMapFrame(System.Func<bool> ready)
        {
            float until=Time.realtimeSinceStartup+90;
            do { yield return new WaitForEndOfFrame(); }
            while(!ready() && Time.realtimeSinceStartup<until);
            yield return new WaitForEndOfFrame();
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
            foreach(var role in RealmState.Units)
            {
                int voices=role switch {"farmer"=>4,"ram" or "breaker"=>2,_=>3};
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
                _realm.WorldIndex!=map || _realm.Powers.Count!=72 || _realm.PowerLimit!=108 ||
                _realm.Width!=2400 || _realm.WorldHeight!=1600 || _realm.FoundRadius!=14 ||
                _realm.SiteRadius!=5 || _realm.LayoutIndex!=6 || PlayerSide!=0 ||
                !_realm.HasCampaignPlots || _realm.Cells.Exists(c=>!c.Known || !c.Visible))
            { Debug.LogError("MAP_FAIL campaign "+_notice); yield break; }
            Debug.Log($"MAP_ENTRY {map} name={RealmState.WorldNames[map]} powers={_realm.Powers.Count} limit={_realm.PowerLimit}");
            // SwiftShader may compile the first Vulkan pipeline synchronously.
            float until=started+(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Vulkan ? 420 : 90);
            // Do not consume the limited deposits while the emulator compiles shaders.
            while ((_worldView==null || !_worldView.ProbeReady) && Time.realtimeSinceStartup<until)
            {
                _skipResumeDelta=true;
                yield return null;
            }
            Debug.Log($"MAP_LOAD {map} api={SystemInfo.graphicsDeviceType} elapsed={Time.realtimeSinceStartup-started:F2}s");
            if(_worldView==null || !_worldView.ProbeReady)
            { Debug.LogError($"MAP_FAIL {map} {_worldView?.ProbeState}"); yield break; }
            yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame();
            CaptureMapFrame($"world-{map}");
            var safe=new Rect(-_worldViewport.x,70-_worldViewport.y,W,H-70);
            if(!_worldView.ProbeOpening(safe)) { Debug.LogError("MAP_FAIL hidden resource or camp"); yield break; }
            Debug.Log($"MAP_VIEW {map} {_worldView.ProbeState}");
            if(!_worldView.ProbeTransitions()) { Debug.LogError("MAP_FAIL rig transitions"); yield break; }
            if(!_worldView.ProbeCombat()) { Debug.LogError("MAP_FAIL combat"); yield break; }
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
            Tap(GatherPoint(_realm.Cells[_realm.Local.Capital],2));
            if(_realm.WorkerResource(0)!=2) { Debug.LogError("MAP_FAIL mine "+map+" "+_notice); yield break; }
            var farmer=_realm.Pawn(0);
            var iron=_realm.Local.Coins;
            var food=_realm.Local.Food;
            var wood=_realm.Local.Coins;
            SelectWorldPawn(1); GatherResource(0);
            SelectWorldPawn(2); GatherResource(1);
            if(_realm.WorkerResource(1)!=0 || _realm.WorkerResource(2)!=1)
            { Debug.LogError("MAP_FAIL field or timber "+_notice); yield break; }
            SelectWorldPawn(0);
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
            TurnAtlas(57,_worldFrame.center-_worldViewport.center);
            yield return WaitForMapFrame(()=>_worldView.ProbeOrbit(57));
            if(!CheckMapShot("city-orbit",_worldView.ProbeOrbit(57))) yield break;
            TurnAtlas(-MapBearing.Degrees,_worldFrame.center-_worldViewport.center);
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

            // Use the same zoom/drag path as pinch and pointer input. Keep an
            // idle farmer selected so any accidental move order is observable.
            SelectWorldPawn(0);
            long order=farmer.Started;
            ZoomAtlas(WorldFit/_cellSize,Vector2.zero);
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            if(!AtWorldOverview || !_worldView.ProbeCoverage(safe))
            { Debug.LogError("MAP_FAIL gesture overview "+_worldView.ProbeState); yield break; }
            var northWest=new Vector2(33,32);
            Tap(northWest);
            if(StrategicView || Vector2.Distance(WorldFocus,northWest)>.05f)
            { Debug.LogError("MAP_FAIL focus "+WorldFocus); yield break; }
            var corner=new Vector2(12,12);
            BeginAtlasDrag(_worldViewport,_worldFrame.center);
            ContinueAtlasDrag(_worldViewport,_worldFrame.center+AtlasBearing.Pixels(northWest-corner,_cellSize));
            ClampAtlas();
            CancelAtlasInput();
            yield return WaitForMapFrame(()=>_worldView.ProbeEdge);
            if(!CheckMapShot("northwest",_worldView.ProbeEdge && Vector2.Distance(WorldFocus,corner)<.05f &&
                !_placingCapital && _realm.Buildings.Count==0 && _realm.Local.Founded &&
                _realm.Local.HomeX==(int)target.x && _realm.Local.HomeY==(int)target.y &&
                _worldPawn==0 && farmer.Started==order &&
                farmer.Order==WorldPawnOrder.Idle)) yield break;

            // Navigate across the map and pan over a real tile seam at a
            // closer zoom, without clearing the selected worker.
            ToggleWorldOverview();
            yield return WaitForMapFrame(()=>_worldView.ProbeOverview);
            var westBank=new Vector2(1787,671);
            var crossing=new Vector2(1801,667);
            Tap(westBank);
            float zoom=Mathf.Min(_worldFrame.width/51,_worldFrame.height/34);
            ZoomAtlas(zoom/_cellSize,_worldFrame.center-_worldViewport.center);
            BeginAtlasDrag(_worldViewport,_worldFrame.center);
            ContinueAtlasDrag(_worldViewport,_worldFrame.center+AtlasBearing.Pixels(westBank-crossing,_cellSize));
            ClampAtlas();
            CancelAtlasInput();
            yield return WaitForMapFrame(()=>_worldView.ProbeBridge);
            if(!CheckMapShot("crossing",_worldView.ProbeBridge && Vector2.Distance(WorldFocus,crossing)<.05f &&
                _worldPawn==0 && farmer.Started==order && farmer.Order==WorldPawnOrder.Idle)) yield break;
            WorldHome();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("home-return",_worldView.ProbeCity)) yield break;
            // Same settlement and view transform as pinch zoom, with a whole
            // building shot before the gate fills the frame at maximum zoom.
            // Deselect through the ordinary HUD path after verifying order retention.
            ClearWorldSelection();
            var seatPoint=WorldPoint(_realm.Cells[_realm.Local.Capital]);
            var anchor=_worldFrame.center-_worldViewport.center;
            ZoomAtlas(Mathf.Min(_worldFrame.width/26f,_worldFrame.height/25f)/_cellSize,anchor);
            WorldFocus=seatPoint-Vector2.up*2f;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("city-framed",_worldView.ProbeCity)) yield break;
            ZoomAtlas(MaxWorldScale*1.01f/_cellSize,anchor);
            // At maximum zoom leave room for the threshold and the first road slabs.
            WorldFocus=seatPoint-Vector2.up*2.88f;
            ClampAtlas();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!CheckMapShot("city-close",_worldView.ProbeOrbit(0) && Mathf.Approximately(_cellSize,MaxWorldScale))) yield break;
            // Inspect the authored full meshes, never a replacement scene.
            foreach(var spot in new[] {
                (shot:"wheat",mesh:"FieldFarm",at:new Vector2(1497.82f,528.674f),height:3.5f,width:15f),
                (shot:"stone-arch",mesh:"ArchBridge",at:new Vector2(1341.172f,600.993f),height:2f,width:23f) })
            {
                bool arch=spot.shot=="stone-arch";
                if(arch) TurnAtlas(-63,anchor);
                ZoomAtlas(Mathf.Min(_worldFrame.width,_worldFrame.height)/spot.width/_cellSize,anchor);
                WorldFocus=MapBearing.Forward(spot.at)-Vector2.up*(spot.height*WorldAtlasView.ProjectionSlope);
                ClampAtlas();
                yield return WaitForMapFrame(()=>_worldView.ProbeScenery(spot.mesh,spot.at));
                if(!CheckMapShot(spot.shot,_worldView.ProbeScenery(spot.mesh,spot.at))) yield break;
                if(arch) TurnAtlas(63,anchor);
            }
            WorldHome();
            yield return WaitForMapFrame(()=>_worldView.ProbeCity);
            if(!_worldView.ProbeCity){Debug.LogError("MAP_FAIL build backdrop");yield break;}
            OpenWorldBuild();
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("build-grid");
            if(!_worldBuildOpen || !_empirePanel || !_empireAtlas || AtlasAccepts(_worldViewport,_worldViewport.center))
            { Debug.LogError("MAP_FAIL construction UI"); yield break; }
            OpenWorldBuild();
            InspectLand(_realm.Local.Capital);
            _worldSiteSelected=true;
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("capital-menu");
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
            TurnAtlas(57,anchor);
            yield return WaitForMapFrame(()=>_worldView.ProbeBarracks);
            if(!CheckMapShot("camp-orbit",_worldView.ProbeBarracks && _worldView.BuildingVisible(barracks.Id) &&
                Mathf.Abs(MapBearing.Degrees-57)<.01f)) yield break;
            TurnAtlas(-MapBearing.Degrees,anchor);
            yield return WaitForMapFrame(()=>_worldView.ProbeBarracks);
            _worldBuilding=barracks.Id;
            yield return new WaitForEndOfFrame();
            CaptureMapFrame("training");
            if(_panelId!=barracks.Id){Debug.LogError("MAP_FAIL training panel");yield break;}
            EmpireClose();
            // Stage the same live campaign, never create a separate demo map.
            yield return new WaitForEndOfFrame();
            if(_realm.Enlist(_realm.Player,barracks.Id,0,2)!="" ||
               _realm.Enlist(_realm.Player,barracks.Id,2,1)!="")
            { Debug.LogError("MAP_FAIL mixed troop training"); yield break; }
            barracks.RallyGroup=2;
            _realm.Advance(RealmState.Seconds[0]);
            var saved=JsonUtility.ToJson(new SaveGame { World=true,Realm=_realm,Side=PlayerSide });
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
            ContinueAtlasDrag(_worldViewport,wheelPoint+new Vector2(0,68));
            if(!_wheel||WheelSector()!=2){Debug.LogError("MAP_FAIL all-army wheel");yield break;}
            FinishTrace(_worldViewport);
            if(_worldSelectedPawns.Count<3){Debug.LogError("MAP_FAIL recruit selection");yield break;}
            BeginAtlasDrag(_worldViewport,wheelPoint);
            yield return new WaitForSecondsRealtime(.45f);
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
            var field=_realm;
            var destination=field.Cells.Find(c=>c.Owner<0 && !c.Capital && c.Site!=WorldSite.Clearing);
            if(destination==null){Debug.LogError("MAP_FAIL field target");yield break;}
            destination.Garrison=2;
            int sent=0;
            long arrival=field.Time;
            foreach(var unit in field.Pawns)
            {
                if(unit.Kind!=WorldPawnKind.Army || field.PawnSoldiers(unit)!=1)continue;
                if(field.MovePawn(unit.Id,destination.X+4,destination.Y,destination.Id)!="")continue;
                arrival=System.Math.Max(arrival,unit.Arrives);
                if(++sent==4)break;
            }
            if(sent!=4){Debug.LogError("MAP_FAIL field muster");yield break;}
            field.Advance(arrival-field.Time+1);
            if(field.InBattle || Host!=null || _page!=Page.World ||
                !field.Jobs.Exists(j=>j.To==destination.Id && j.Side==field.Player && j.ContactTime>0))
            {Debug.LogError("MAP_FAIL field contact");yield break;}
            _cellSize=24;
            WorldFocus=_worldView.PreviewFoot(new Vector2(destination.X+3,destination.Y));
            ClampAtlas();
            for(int frame=0;frame<16;frame++){_skipResumeDelta=true;yield return new WaitForEndOfFrame();}
            CaptureMapFrame("field-contact");
            field.Advance(2);
            if(field!=_realm || _page!=Page.World || Host!=null || field.InBattle || destination.Owner!=field.Player)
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
            _room=Config(0);
            _ready=true;
            using(var guest=new LanLink(false,"127.0.0.1",_pin))
            {
                float deadline=Time.realtimeSinceStartup+30;
                while(!(_link.Online && guest.Online) && Time.realtimeSinceStartup<deadline)yield return null;
                if(!guest.Online){Debug.LogError("MAP_FAIL linked socket");yield break;}
                _started=true;
                SendSnapshot();
                string packet=null;
                while((packet=guest.Latest())==null && Time.realtimeSinceStartup<deadline)yield return null;
                if(packet==null || !packet.StartsWith("Z99")){Debug.LogError("MAP_FAIL linked frame");yield break;}
                var remote=JsonUtility.FromJson<AtlasFrame>(packet.Substring(3)).State;
                remote.CopyTerrain(_realm);remote.SwapSeat();
                if(!remote.ValidWorld()||remote.Player==_realm.Player || !guest.Send("O"+JsonUtility.ToJson(
                    new RealmState.AtlasOrder{Op="train",A=7,B=1,Id=-1})))
                {Debug.LogError("MAP_FAIL linked role");yield break;}
                int workers=remote.Local.Workers;
                while(_realm.Powers[1].Workers==workers && Time.realtimeSinceStartup<deadline)yield return null;
                if(_realm.Powers[1].Workers!=workers+1||Host!=null||_page!=Page.World)
                {Debug.LogError("MAP_FAIL linked production");yield break;}
                yield return new WaitForEndOfFrame();
                CaptureMapFrame("linked-world");
                Debug.Log("MAP_LINK authority=host players=2 training=guest");
            }
            Debug.Log($"MAP_PASS {map} {_worldView.ProbeState}");
            yield return TestSpectator();
        }

        // PR only. Exercise the real presenter, simulation and loopback transport.
        IEnumerator TestSpectator()
        {
            static MatchConfig WatchConfig() => new MatchConfig {
                AiMask = 3, LayoutVersion = FordGameHost.CurrentLayoutVersion,
                Factions = new[] { RealmState.Nations[0], RealmState.Nations[1] }
            };

            Leave();
            yield return new WaitForSecondsRealtime(1);
            EnterWatchMenu();
            yield return new WaitForEndOfFrame();
            CaptureWatch("lobby");
            if(_page!=Page.WorldSetup || !_watchOpening) { Debug.LogError("MAP_FAIL wrong spectator entry"); yield break; }
            _seedField="2718";
            BeginCampaign();
            if(!IsSpectating || Host!=null || _page!=Page.World || _realm?.WatchWorld!=true ||
                !_realm.AllAI || _realm.DirectControl || _realm.Powers.Count!=72 || !_realm.HasCampaignPlots)
            { Debug.LogError("MAP_FAIL spectator must share campaign atlas"); yield break; }
            // Advance while the actual world clock is running, then freeze the shot.
            Paused=false;
            _realm.Advance(900-_realm.Time);
            Paused=true;
            yield return new WaitForEndOfFrame();
            WatchNextConflict();
            yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame();
            if(_worldView==null || !_worldView.HasArt || !CaptureWatch("world-march")) yield break;
            Paused=false;
            _realm.Advance(300);
            Paused=true;
            if(_realm.Clashes.Count==0) { Debug.LogError("MAP_FAIL no campaign battle"); yield break; }
            ToggleWorldOverview();
            yield return new WaitForSecondsRealtime(1);
            yield return new WaitForEndOfFrame();
            if(!CaptureWatch("world-overview")) yield break;
            WatchNextConflict();
            _mixProbe.StartTake("spectator");
            Paused=false;
            yield return new WaitForSecondsRealtime(5);
            _mixProbe.FinishTake();
            Leave();
            yield return null;
            // The separate LAN transport still needs its own read-only checks.
            var watch = WatchConfig();
            watch.Mode = MatchMode.Points;
            watch.Map = MapKind.Guandu;
            watch.InitialArmy = 36;
            watch.Seed = 2718;
            Debug.Log($"WATCH_START api={SystemInfo.graphicsDeviceType} screen={Screen.width}x{Screen.height}");
            BeginAiWatch(watch,false);
            if (!IsLocalSpectator || !SpectatorOmniscient || Host == null)
            { Debug.LogError("MAP_FAIL spectator startup "+_notice); yield break; }

            _input.ProbeManualCamera();
            // Separate first-use shader compilation from the running clock check.
            yield return new WaitForEndOfFrame();
            float timeout = Time.realtimeSinceStartup+45;
            while (Host.State.Tick < 15 && Time.realtimeSinceStartup < timeout) yield return null;
            Paused = true;
            long tick = Host.State.Tick;
            if (tick < 15 || Issue(new SimCommand {Type=CommandType.Stop}) != "观战期间不能下令")
            { Debug.LogError("MAP_FAIL spectator clock or input"); yield break; }
            foreach (int view in new[] { -1, 0, 1 })
            {
                if(view>=0) _input.ProbeNextView();
                yield return null;
                yield return new WaitForEndOfFrame();
                int visible=0;
                foreach (var u in Host.State.Units)
                    if (u.Hp>0 && (view<0 || u.Side==view || Host.IsVisible(view,u.Pos))) ++visible;
                if (tick!=Host.State.Tick || _actors.Count!=visible || visible==0 ||
                    _visualPerspective!=view || _input.PlayerSide!=System.Math.Max(0,view))
                { Debug.LogError($"MAP_FAIL spectator view {view} visible {visible} actors {_actors.Count}"); yield break; }
                var focus=TerrainMeshBuilder.WorldToSim(CameraController.Pivot);
                bool framed=view<0 ? CameraController.IsStrategicZoom : Host.IsVisible(view,focus);
                Debug.Log($"WATCH_CAMERA view={view} focus={focus} distance={CameraController.Distance:F1} framed={framed}");
                if(!CaptureWatch(view<0 ? "all" : view==0 ? "west" : "east")) yield break;
                if(!framed) { Debug.LogError("MAP_FAIL spectator camera "+view); yield break; }
            }
            SetSpectatorPerspective(-1);
            Paused=false;
            OpenAudience(WatchAll,watch,"127.0.0.1");
            using (var audience = new SpectatorLink(false,"127.0.0.1",_watchPin))
            {
                timeout = Time.realtimeSinceStartup + 45;
                bool received = false;
                while (Time.realtimeSinceStartup < timeout)
                {
                    string message = audience.Latest();
                    if (message != null)
                    {
                        var packet=JsonUtility.FromJson<WatchFrame>(message);
                        if (packet!=null && packet.Count==1 && packet.Started && packet.Playing &&
                            packet.Policy==WatchAll && packet.Session==_watchId &&
                            FordGameHost.ValidSpectatorView(packet.State,watch,tick+1,WatchAll))
                        { received = true; break; }
                    }
                    yield return null;
                }
                if (!received)
                { Debug.LogError("MAP_FAIL spectator loopback "+audience.Status); yield break; }
            }
            Debug.Log($"WATCH_PASS 3 views, read-only controls, paused tick {tick}, TCP live tick {Host.State.Tick}");
            Leave();
            yield return new WaitForSecondsRealtime(1);

            // Sample deployment and two deterministic battle instants through the real scene.
            // Step the match in short batches. This measures units, not FPS.
            var siege = WatchConfig();
            siege.Mode = MatchMode.Siege;
            siege.Map = MapKind.Changban;
            siege.Seed = 2718;
            siege.InitialArmy = 60;
            siege.Difficulty = siege.Defender = 1;
            siege.Personality = 0;
            siege.Era = Era.Kingdom;
            BeginAiWatch(siege, false);
            if (Host == null || !SpectatorOmniscient)
            { Debug.LogError("MAP_FAIL spectator siege "+_notice); yield break; }
            Paused = true;
            // Assert the full deployment before casualties, then every live actor in combat.
            foreach (int target in new[] { 120, 240, 326 })
            {
                while (Host.State.Tick < target && Host.State.Winner == -2)
                {
                    for (int step=0; step<10 && Host.State.Tick<target && Host.State.Winner==-2; step++)
                        Host.Step();
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                int alive=0, vehicles=0, engaged=0, engines=0;
                foreach (var u in Host.State.Units)
                {
                    if (u.Hp<=0) continue;
                    bool vehicle = u.Role==UnitRole.Cart || u.Role==UnitRole.Boat;
                    ++alive;
                    if (vehicle) ++vehicles;
                    if (!u.Engaged) continue;
                    ++engaged;
                    if (vehicle) ++engines;
                }
                Debug.Log($"WATCH_SCALE tick {Host.State.Tick} actors {_actors.Count} alive {alive} vehicles {vehicles} engaged {engaged} engagedVehicles {engines}");
                if (Host.State.Tick!=target || _actors.Count!=alive || alive<1 ||
                    (target==120 && alive<120) || (target>=240 && engaged==0))
                { Debug.LogError("MAP_FAIL spectator siege at "+target); yield break; }
                if(target!=240 && !CaptureWatch(target==120 ? "crowd" : "fight")) yield break;
            }
            Leave();
            yield return new WaitForSecondsRealtime(1);
            yield return TestGrandBattle();
        }

        // Pick a cluster once, outside the measured window. A map-wide average
        // can put the camera on empty ground between two separate fights.
        int FocusGrandBattle()
        {
            var units=Host.State.Units;
            int best=0;
            Vec2 focus=default;
            foreach(var center in units)
            {
                if(center.Hp<=0 || !center.Engaged) continue;
                int count=0;
                double x=0,y=0;
                foreach(var u in units)
                {
                    if(u.Hp<=0 || !u.Engaged || Vec2.Distance(center.Pos,u.Pos)>5) continue;
                    ++count;
                    x+=u.Pos.X;
                    y+=u.Pos.Y;
                }
                if(count<=best) continue;
                best=count;
                focus=new Vec2(x/count,y/count);
            }
            if(best>0) CameraController.Focus(TerrainMeshBuilder.SimToWorld(Host.Map,focus,Host.State.Tick),45);
            return best;
        }

        int GrandModels()
        {
            int count=0;
            foreach(var actor in _actors.Values) if(actor.DetailedModelVisible) ++count;
            return count;
        }

        IEnumerator TestGrandBattle()
        {
            const int fightTick=405;
            var end=new WaitForEndOfFrame();
            BeginGrandBattle();
            if(Host==null || !IsLocalSpectator || !SpectatorOmniscient || Broadcasting ||
                !FordGameHost.IsGrandBattle(Host.State.Config) || TimeScale!=1 || Host.State.Tick!=0)
            { Debug.LogError("MAP_FAIL grand startup "+_notice); yield break; }
            _input.ProbeManualCamera();
            Paused=true;
            var state=Host.State;
            foreach(string phase in new[] {"opening","battle","close"})
            {
                bool close=phase=="close";
                if(phase=="battle")
                {
                    // Only time Step() itself. Yield between batches so the Android
                    // player can still service input, upload assets and draw frames.
                    long startTick=state.Tick, total=0, worst=0;
                    while(state.Tick<fightTick && state.Winner==-2)
                    {
                        long batch=Stopwatch.GetTimestamp();
                        for(int i=0;i<16 && state.Tick<fightTick && state.Winner==-2;i++)
                        {
                            long start=Stopwatch.GetTimestamp();
                            Host.Step();
                            long cost=Stopwatch.GetTimestamp()-start;
                            total+=cost;
                            worst=System.Math.Max(worst,cost);
                            if(Stopwatch.GetTimestamp()-batch>=Stopwatch.Frequency/10) break;
                        }
                        yield return null;
                    }
                    long steps=state.Tick-startTick;
                    if(state.Tick!=fightTick || steps<=0)
                    { Debug.LogError($"MAP_FAIL grand simulation {startTick}->{state.Tick}"); yield break; }
                    double ms=1000.0/Stopwatch.Frequency;
                    Debug.Log($"WATCH_GRAND STEP ticks={startTick}->{state.Tick} steps={steps} totalMs={total*ms:F2} meanMs={total*ms/steps:F3} maxMs={worst*ms:F3}");
                }

                int cluster=close ? FocusGrandBattle() : 0;
                yield return null;
                yield return end;
                if(close)
                {
                    // Allow the budgeted 3D model queue to fill. The camera move,
                    // warm-up and PNG readback are all outside the live FPS window.
                    int visible=0,stable=0;
                    for(int i=0;i<40;i++)
                    {
                        int next=GrandModels();
                        stable=next==visible ? stable+1 : 0;
                        visible=next;
                        if(visible>=Mathf.Min(20,cluster) && stable>=2) break;
                        yield return null;
                        yield return end;
                    }
                    if(cluster==0 || GrandModels()<Mathf.Min(20,cluster))
                    { Debug.LogError($"MAP_FAIL grand models cluster={cluster} visible={GrandModels()}"); yield break; }
                }

                int west=0,east=0,engaged=0,visibleFighters=0;
                foreach(var u in state.Units)
                {
                    if(u.Hp<=0) continue;
                    if(u.Side==0) ++west;
                    if(u.Side==1) ++east;
                    if(!u.Engaged) continue;
                    ++engaged;
                    if(close && _actors.TryGetValue(u.Id,out var actor) && actor.DetailedModelVisible)
                        ++visibleFighters;
                }
                if((close && visibleFighters==0) || _actors.Count!=west+east || _visualTick!=state.Tick || CameraController.IsStrategicZoom==close ||
                    (phase=="opening" ? west!=200 || east!=200 || state.Units.Count!=400 : engaged==0))
                { Debug.LogError($"MAP_FAIL grand {phase} tick={state.Tick} west={west} east={east} engaged={engaged} actors={_actors.Count}"); yield break; }
                Debug.Log($"WATCH_GRAND SHOT {phase} tick={state.Tick} west={west} east={east} engaged={engaged} actors={_actors.Count} models={GrandModels()} visibleFighters={visibleFighters} cluster={cluster} distance={CameraController.Distance:F1}");
                if(!CaptureWatch("grand-"+phase)) yield break;
                yield return null;
                yield return end;

                // CI uses Android SwiftShader. These are short 1x end-of-frame
                // intervals including Update, rendering and frame pacing. They
                // are neither isolated GPU times nor a physical device FPS target.
                var intervals=new double[32];
                int frames=0,firstFrame=Time.frameCount;
                long firstTick=state.Tick;
                long heap=System.GC.GetTotalMemory(false);
                int collections=System.GC.CollectionCount(0);
                Paused=false;
                double elapsed=0,worstMs=0;
                var clock=Stopwatch.StartNew();
                do
                {
                    yield return null;
                    yield return end;
                    double now=clock.Elapsed.TotalMilliseconds;
                    intervals[frames++]=now-elapsed;
                    worstMs=System.Math.Max(worstMs,now-elapsed);
                    elapsed=now;
                } while(frames<8 || (state.Tick==firstTick && frames<intervals.Length));
                clock.Stop();
                Paused=true;
                long heapAfter=System.GC.GetTotalMemory(false);
                int gc=System.GC.CollectionCount(0)-collections;
                if(state.Tick<=firstTick || !IsPlaying || _visualTick!=state.Tick || elapsed<=0 ||
                    Time.frameCount-firstFrame!=frames || CameraController.IsStrategicZoom==close ||
                    (close && GrandModels()==0))
                { Debug.LogError($"MAP_FAIL grand live {phase} ticks={firstTick}->{state.Tick} frames={frames}"); yield break; }
                string perFrame=string.Join(",",System.Array.ConvertAll(intervals,
                    v=>v.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)),0,frames);
                double tickRate=1000.0*(state.Tick-firstTick)/elapsed;
                Debug.Log($"WATCH_GRAND LIVE {phase} api={SystemInfo.graphicsDeviceType} screen={Screen.width}x{Screen.height} "+
                    $"requestedSpeed=1 ticks={firstTick}->{state.Tick} simulationTicksPerSecond={tickRate:F2} "+
                    $"frames={frames} fps={1000*frames/elapsed:F2} meanMs={elapsed/frames:F2} maxMs={worstMs:F2} "+
                    $"managedBytes={heap}->{heapAfter} gc0={gc} frameMs=[{perFrame}]");
            }
            // Separate from the timed 200v200 live interval above.
            _mixProbe.StartTake("battle");
            Paused=false;
            yield return new WaitForSecondsRealtime(5);
            _mixProbe.FinishTake();
            Leave();
            _mixProbe.Detach();
            Debug.Log("MAP_DONE");
        }

        private static bool CaptureWatch(string view) => CaptureMapFrame("watch-"+view,view!="lobby");
    }
}
