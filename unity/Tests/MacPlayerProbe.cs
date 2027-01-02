// Staged for the Mac QA job only. Normal game launches never enter this probe.
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        internal bool MacTerrainReady(Vector2 point) =>
            _ready && _art!=null && _art.Detailed && _art.ReadyAt(point.x,point.y) &&
            _drawn==_requested && _drawnBearing.Degrees==Bearing.Degrees;

        internal bool MacLandscapeReady(string name,Vector2 point)
        {
            if(!MacTerrainReady(point))return false;
            for(int i=0;i<_art.VisibleScenery;i++)
            {
                var prop=_art.VisibleProp(i);
                var pos=prop.transform.localPosition;
                if(prop.gameObject.activeSelf && prop.sharedMesh?.name==name &&
                    Vector2.Distance(new Vector2(pos.x,-pos.z),point)<.05f) return true;
            }
            return false;
        }

        internal bool MacUnitsPresented(System.Collections.Generic.List<int> ids)
        {
            foreach(int id in ids)
            {
                if(!_visibleUnits.Units.ContainsKey(id) || !PawnVisible(id))return false;
                var pawn=_realm.Pawn(id);
                if(pawn==null || DisplayedPawn(pawn)!=_pawnHits.Find(h=>h.Id==id).World)return false;
            }
            return ids.Count>0;
        }

        internal Vector2 MacFacingHandle => _rotateHandleScreen;

        internal bool MacPreviewReady => _cityPreview!=null && _cityPreview.activeSelf &&
            _cityPreview.GetComponent<MeshFilter>().sharedMesh?.name=="Barracks";
        internal bool MacPreviewVisible() => MacPreviewReady &&
            !PreviewObstructed(ModelHit(-1,_cityPreview.GetComponent<MeshFilter>()).Body);

        internal bool MacCloseReady => _instances.Exists(s=>s.gameObject.activeSelf &&
            s.sharedMesh?.name=="base" && s.sharedMesh.GetIndexCount(0)==20512*3);

        internal bool MacDistrictReady(int house,int camp) =>
            BuildingVisible(house) && BuildingVisible(camp) && _instances.Exists(s=>
                s.gameObject.activeSelf && s.sharedMesh.name=="Village") && _instances.Exists(s=>
                s.gameObject.activeSelf && s.sharedMesh.name=="Barracks");

        internal void CheckMacCity(string shot)
        {
            var keep=_siteHits.Find(h=>h.Id==_realm.Local.Capital);
            Vector2 At(Hit h,float x,float y) => new Vector2(h.Body.xMin+x*h.Body.width,h.Body.yMin+y*h.Body.height);
            if(PickSite(At(keep,.46f,.24f))!=keep.Id || PickSite(At(keep,.5f,.85f))!=keep.Id || _resourceHits.Count!=3)
                throw new InvalidDataException("keep or deposits");
            Debug.Log($"MAC_VIEW {shot} centre={_center} zoom={_scale} bearing={_drawnBearing.Degrees} rt={_target.width}x{_target.height} aa={_target.antiAliasing}");
            foreach(var h in _resourceHits)
            {
                var tag=_resourceLabels.Find(t=>t.Id==h.Id);
                if(tag.Bounds.center.y>=h.Body.yMin || PickResource(tag.Bounds.center)!=h.Id ||
                    PickResource(At(h,.22f,.5f))!=h.Id || PickResource(At(h,.78f,.5f))!=h.Id)
                    throw new InvalidDataException("deposit pick "+h.Id);
            }
            for(int i=0;i<_used;i++)
            {
                var slot=_instances[i];
                var name=slot.sharedMesh.name;
                if(name!="base" && name!="Market" && name!="Food" && name!="Village" && name!="Barracks")continue;
                var span=Vector3.Scale(_art.ModelBounds(slot.sharedMesh).size,slot.transform.localScale);
                Debug.Log($"MAC_MODEL {shot} {name} at={slot.transform.localPosition} size={span} widthPx={span.x*_scale:F2}");
            }
        }

        // Test the rendered ink of both characters independently. A correctly
        // picked plate can still be blank after resizing a native Metal window.
        internal void CheckMacDeposits(Color32[] pixels,int width,int height,string shot)
        {
            if(_resourceLabels.Count!=3)throw new InvalidDataException("deposit count "+shot);
            float scale=width/(_middle.x*2);
            int minInk=int.MaxValue;
            foreach(var tag in _resourceLabels)
            {
                Vector2 at=ScreenPoint(tag.Bounds.center);
                if(PickResource(tag.Bounds.center)!=tag.Id)throw new InvalidDataException("deposit hit "+tag.Id);
                for(int glyph=0;glyph<2;glyph++)
                {
                    int ink=0;
                    int cx=Mathf.RoundToInt((at.x+3+14*glyph)*scale),cy=Mathf.RoundToInt(at.y*scale);
                    int r=Mathf.RoundToInt(7*scale);
                    for(int y=Math.Max(0,cy-r);y<Math.Min(height,cy+r);y++)
                    for(int x=Math.Max(0,cx-r);x<Math.Min(width,cx+r);x++)
                    {
                        Color32 c=pixels[(height-y-1)*width+x];
                        if(c.r<166 && c.g<135 && c.b<112)ink++;
                    }
                    if(ink<10)throw new InvalidDataException($"blank deposit {shot} tag={tag.Id} glyph={glyph} center={cx},{cy} ink={ink}");
                    minInk=Math.Min(minInk,ink);
                }
            }
            Debug.Log($"MAC_DEPOSITS {shot} labels=3 glyphs=6 minInk={minInk}");
        }

        internal bool MacEncounterReady(int site,WorldPawn[] force)
        {
            if(!_ready || _art==null || !_art.Detailed || _drawn!=_requested ||
               !_neutralSites.ContainsKey(site) || !_forming.ContainsKey(site))return false;
            foreach(var pawn in force)
                if(!_actorsSeen.Contains(pawn.Id) || !_approaching.ContainsKey(pawn.Id))return false;
            return true;
        }

        internal void CheckMacApproach(int frame,int site,WorldPawn[] force,RealmJob battle,
            int[] rigs,Vector3[] previous,ref float maxStep,ref float minGap,ref float handoff)
        {
            if(battle==null && !_forming.ContainsKey(site) || battle!=null && !_fronts.ContainsKey(site))
                throw new InvalidDataException("missing line "+frame);
            var front=battle==null?_forming[site].Center:_fronts[site].Center;
            var dir=battle==null?_forming[site].Facing:_fronts[site].Facing;
            int first=battle==null?0:_watchSlots.First(battle);
            for(int i=0;i<force.Length;i++)
            {
                var pawn=force[i];
                int id=battle==null?pawn.Id:first+i;
                if(!_actorsSeen.Contains(id) || !_actors.TryGetValue(id,out var actor) ||
                    !actor.Model.Root.activeInHierarchy || (battle==null ? actor.Pawn!=pawn :
                    battle.Arrival(i)!=pawn || actor.Battle!=battle || actor.Clip!="FieldStrike"))
                    throw new InvalidDataException($"lost rank {i} frame {frame} soldier {pawn.Id}");
                var root=actor.Model.Root;
                if(frame==0)rigs[i]=root.GetInstanceID();
                if(rigs[i]!=root.GetInstanceID())throw new InvalidDataException($"replaced rig {i} frame {frame}");
                var point=root.transform.localPosition;
                float gap=Vector3.Dot(front-point,dir);
                point.y=0;
                minGap=Mathf.Min(minGap,gap);
                if(frame>0)
                {
                    float d=Vector3.Distance(previous[i],point);
                    maxStep=Mathf.Max(maxStep,d);
                    if(battle!=null && _clock==battle.LegStart)handoff=Mathf.Max(handoff,d);
                }
                previous[i]=point;
            }
        }

        // The HUD already shows the battle card, but the render texture still
        // contains the final approach. Confirm the selection in the pixels
        // around each projected foot, independently of the roster assertion.
        internal void CheckMacContactRings(RealmJob battle,WorldPawn[] force,Texture2D image)
        {
            int first=_watchSlots.First(battle),minInk=int.MaxValue;
            float scale=image.width/(_middle.x*2);
            int r=Mathf.CeilToInt(18*scale);
            var pixels=image.GetPixels32();
            for(int i=0;i<force.Length;i++)
            {
                var at=_actors[first+i].Model.Root.transform.localPosition;
                var foot=ScreenPoint(Project(new Vector2(at.x,-at.z),at.y))*scale;
                int cx=Mathf.RoundToInt(foot.x),cy=Mathf.RoundToInt(foot.y),ink=0;
                for(int y=Math.Max(0,cy-r);y<Math.Min(image.height,cy+r);y++)
                for(int x=Math.Max(0,cx-r);x<Math.Min(image.width,cx+r);x++)
                {
                    var c=pixels[(image.height-y-1)*image.width+x];
                    if(c.g>190 && c.b>155 && c.g-c.r>60 && c.b-c.r>25)ink++;
                }
                if(ink<16)throw new InvalidDataException($"missing contact ring id={force[i].Id} at={foot} ink={ink}");
                minInk=Math.Min(minInk,ink);
            }
            Debug.Log($"MAC_CONTACT rings={force.Length} minInk={minInk}");
        }

        // Keep tracking model identities across rank replacements and the
        // final change of ownership, even when the same weapon appears twice.
        internal void CheckMacSurvivors(RealmJob job,int[] rigs,Vector3[] previous,
            ref float handoff,ref float step,ref int walking,bool final)
        {
            bool occupied=job.Occupant(0)!=null;
            int first=occupied ? 0 : _watchSlots.First(job);
            for(int i=0;i<job.Number;i++)
            {
                var pawn=job.Occupant(i);
                int key=pawn?.Id??first+i;
                if(!_actorsSeen.Contains(key) || !_actors.TryGetValue(key,out var actor) ||
                   !actor.Model.Root.activeInHierarchy ||
                   (occupied ? pawn==null || actor.Pawn!=pawn || actor.Battle!=null : actor.Battle!=job))
                    throw new InvalidDataException($"missing surviving rank={i} key={key} clock={_clock}");
                var root=actor.Model.Root;
                int source=Array.IndexOf(rigs,root.GetInstanceID());
                if(source<0)throw new InvalidDataException($"new survivor model rank={i} clock={_clock}");
                var pos=root.transform.localPosition;
                pos.y=0;
                float d=Vector3.Distance(previous[source],pos);
                previous[source]=pos;
                if(!occupied)continue;
                step=Math.Max(step,d);
                if(_clock==job.LastExchange)handoff=Math.Max(handoff,d);
                if(actor.Clip=="Walk")
                {
                    var at=new Vector2(pos.x,-pos.z);
                    if(_realm.TerrainBlocked(at.x,at.y) || _realm.ObstacleAt(at.x,at.y) ||
                       !PawnVisible(pawn.Id) || Vector2.Distance(DisplayedPawn(pawn),at)>.105f)
                        throw new InvalidDataException($"survivor off path rank={i} clock={_clock} at={at}");
                    walking++;
                }
                if(final && (actor.Occupation.Active || actor.Clip!="Idle" ||
                   Vector2.Distance(new Vector2(pos.x,-pos.z),new Vector2(pawn.X,pawn.Y))>.003f))
                    throw new InvalidDataException($"unsettled survivor rank={i} at={pos} clip={actor.Clip}");
            }
        }

        internal bool MacSiteCaptionClear(int site)
        {
            var plate=_siteLabels.Find(h=>h.Id==site).Bounds;
            var body=_siteHits.Find(h=>h.Id==site).Body;
            return plate.width>0 && body.width>0 && plate.yMax<body.yMin && PickSite(plate.center)==site;
        }

        internal Vector2 MacGuardPoint(int id)
        {
            var hit=_pawnHits.Find(h=>h.Id==id);
            if(!PawnVisible(id) || PickPawn(hit.Body.center)!=id)
                throw new InvalidDataException("survivor not selectable "+id);
            return hit.Body.center;
        }

        internal void LogMacSky() =>
            Debug.Log($"MAC_SKY composite={_presented!=null && _presented==_framed} view={_drawn} bearing={_drawnBearing.Degrees}");
        internal bool MacReady(bool overview) => _ready && _art!=null &&
            _drawn==_requested && _drawnBearing.Degrees==Bearing.Degrees &&
            _target!=null && _target.IsCreated() && (overview ? !_art.Detailed :
                _art.Detailed && _art.CapitalBuilt && _art.AvenueVisible && _art.DetailFaces>0 &&
                _siteHits.Exists(h=>h.Id==_realm.Local.Capital) && _art.VisibleScenery>0);
    }

    public sealed partial class RealmBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CheckMacArguments()
        {
            if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" ||
                !Array.Exists(Environment.GetCommandLineArgs(),arg=>arg=="-zhuluMacProbe"))return;
            string dir=Environment.GetEnvironmentVariable("ZHULU_MAC_PROBE_DIR");
            var app=UnityEngine.Object.FindFirstObjectByType<RealmBootstrap>();
            if(app==null || string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                Debug.LogError("MAC_FAIL bootstrap");
                Application.Quit(3);
                return;
            }
            app.StartCoroutine(app.CheckMacPlayer(dir));
        }

        static void MacAssert(bool valid,string reason)
        {
            if(!valid)throw new InvalidDataException(reason);
        }

        // IMGUI paints before the camera swaps its hit buffers. At end of frame
        // a second status query can already be correct while the visible title
        // is still wrong. Read the text ink, excluding the animated portrait.
        bool[] MacPartyInk(Texture2D image)
        {
            var dock=DockArea;
            float scale=image.width/W;
            int x0=Mathf.RoundToInt((dock.x+49)*scale),y0=Mathf.RoundToInt((dock.y+2)*scale);
            int w=Mathf.RoundToInt(151*scale),h=Mathf.RoundToInt(22*scale);
            var pixels=image.GetPixels32();
            var ink=new bool[w*h];
            int count=0;
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                var c=pixels[(image.height-1-y0-y)*image.width+x0+x];
                if(c.r<186 && c.g-c.r>14){ink[y*w+x]=true;count++;}
            }
            MacAssert(count>w*h/30,"missing party title");
            return ink;
        }

        static int MacTitleChanges(bool[] a,bool[] b)
        {
            MacAssert(a!=null && b!=null && a.Length==b.Length,"missing party title sample");
            int n=0;
            for(int k=0;k<a.Length;k++)if(a[k]!=b[k])n++;
            return n;
        }

        IEnumerator CheckMacPlayer(string dir)
        {
            var scenario=RunMacScenario(dir);
            while(true)
            {
                bool next;
                try { next=scenario.MoveNext(); }
                catch(Exception error)
                {
                    Debug.LogError("MAC_FAIL "+error);
                    Application.Quit(3);
                    yield break;
                }
                if(!next)break;
                yield return scenario.Current;
            }
            Debug.Log("MAC_PASS mode="+(Application.isBatchMode?"headless":"metal"));
            Application.Quit(0);
        }

        static void CheckMacPackets()
        {
            const string stream="ZhuluWorld/Stream/Campaign";
            int models=0;
            // Validate each packet so an extra model cannot mask a missing tier.
            foreach(var (group,expected) in new[]{
                ("base",39),("Village",32),("Distant",32),("Avenue",1),
                ("Bridges",8),("Canopy",33),("Ridges",30),("Herbs",49)})
            {
                var packet=Resources.Load<TextAsset>(stream+"Model_"+group);
                MacAssert(packet!=null,"missing model pack "+group);
                using(var input=new BinaryReader(new GZipStream(new MemoryStream(packet.bytes),CompressionMode.Decompress)))
                {
                    MacAssert(input.ReadUInt32()==0x314d435a,"invalid model pack "+group);
                    int count=input.ReadUInt16();
                    MacAssert(count==expected,$"campaign {group}: expected {expected}, got {count}");
                    models+=count;
                }
                Resources.UnloadAsset(packet);
            }
            foreach(string kind in new[]{"Ground4_","Props4_"})
                for(int i=0;i<16;i++)
                {
                    var packet=Resources.Load<TextAsset>(stream+kind+i);
                    MacAssert(packet!=null && packet.bytes.Length>16,"missing tile "+kind+i);
                    Resources.UnloadAsset(packet);
                }
            Debug.Log($"MAC_PACKETS meshes={models} ground=16 props=16");
            // Headless playback may have no audio device. Check the actual
            // imported resources here, leaving listener captures to Android.
            int takes=0;
            foreach(var bank in new[]{("farmer",30),("medic",38),("announcer",35)})
            {
                var clips=Resources.LoadAll<AudioClip>("ZhuluComic/"+bank.Item1);
                MacAssert(clips.Length==bank.Item2,"comic bank "+bank.Item1+" "+clips.Length);
                foreach(var clip in clips)
                {
                    MacAssert(clip!=null,"missing comic clip "+bank.Item1);
                    takes++;
                    Resources.UnloadAsset(clip);
                }
            }
            Debug.Log($"MAC_AUDIO comic={takes} banks=3");
        }

        void MacCapture(string dir,string name)
        {
            var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGBA32,false);
            try
            {
                image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                image.Apply();
                var data=image.GetPixels32();
                // The centre can be fully rendered while the entire tilted
                // perimeter still shows the camera clear colour after a resize.
                int uncovered=0;
                foreach(var p in data)
                    if(Math.Abs(p.r-169)<=1 && Math.Abs(p.g-209)<=1 && Math.Abs(p.b-178)<=1)
                        uncovered++;
                int samples=0,bright=0,magenta=0,low=255,high=0;
                for(int y=image.height/5;y<image.height*4/5;y+=13)
                    for(int x=image.width/5;x<image.width*4/5;x+=13)
                    {
                        var p=data[y*image.width+x];
                        int light=(p.r+p.g+p.b)/3;
                        low=Math.Min(low,light);
                        high=Math.Max(high,light);
                        if(light>20)bright++;
                        if(p.r>225 && p.g<20 && p.b>225)magenta++;
                        samples++;
                    }
                File.WriteAllBytes(Path.Combine(dir,name+".png"),image.EncodeToPNG());
                Debug.Log($"MAC_FRAME {name} size={image.width}x{image.height} lit={bright}/{samples} range={low}-{high} magenta={magenta}");
                Debug.Log($"MAC_BORDER {name} clear={uncovered}/{data.Length}");
                // A Metal frame can be bright, fully covered and still lose all
                // rounded UI plates. Test the seeded north overview in addition
                // to geometry coverage. The map and header have separate checks.
                if(name=="north" && image.width==1024 && image.height==640)
                {
                    int faces=0,plates=0;
                    for(int y=17;y<607;y++)
                    for(int x=91;x<1007;x++)
                    {
                        var p=data[(image.height-1-y)*image.width+x];
                        if(y<56 && x>730 && p.r>235 && p.g>218 && p.b>185 && p.r>p.b+9)faces++;
                        if(y>=90 && x<920 && p.r+p.g+p.b<270 && p.r<126 && p.g<126 && p.b<126)plates++;
                    }
                    Debug.Log($"MAC_PLATES paper={faces} nameplates={plates}");
                    MacAssert(faces>=3500 && plates>=20000,"missing control or place-name backplates");
                }
                if(name=="city" || name=="district-orbit" || name=="army")
                    _worldView.CheckMacDeposits(data,image.width,image.height,name);
                if(name!="home" && name!="resume")MacAssert(uncovered<data.Length/100,"exposed background "+name);
                MacAssert(samples>0 && bright>samples/2 && high-low>24 && magenta<samples/100+1,"frame "+name);
            }
            finally { Destroy(image); }
        }

        void MacPress(KeyCode key)
        {
            bool handled=DesktopInput(new Event{type=EventType.KeyDown,keyCode=key},false);
            DesktopInput(new Event{type=EventType.KeyUp,keyCode=key},false);
            MacAssert(handled,"shortcut "+key);
        }

        // Exercise real plots and construction so the side buildings are
        // checked independently of the two coin stalls in the opening view.
        int BuildMacSite(string kind,int dx)
        {
            int x0=_realm.Local.HomeX+dx,y0=_realm.Local.HomeY+3;
            for(int r=0;r<=7;r++)
            for(int y=y0-r;y<=y0+r;y++)
            for(int x=x0-r;x<=x0+r;x++)
            {
                if(Math.Max(Math.Abs(x-x0),Math.Abs(y-y0))!=r || _realm.CanBuildWorld(kind,x,y)!="") continue;
                MacAssert(_realm.PlaceWorldBuilding(kind,x,y)=="","place "+kind);
                var built=_realm.Buildings.Find(b=>b.Kind==kind && b.X==x && b.Y==y);
                _realm.Advance(Math.Max(1,built.Due-_realm.Time));
                MacAssert(built.Ready,"finish "+kind);
                Debug.Log($"MAC_BUILD {kind} at={x},{y} time={_realm.Time}");
                return built.Id;
            }
            throw new InvalidDataException("plot "+kind);
        }

        IEnumerator RunMacScenario(string dir)
        {
            yield return null; // Let Start load the actual preferences, menu and audio.
            _store=new SlotStore(Path.Combine(dir,"slots"));
            Debug.Log($"MAC_PLATFORM {Application.platform} {SystemInfo.operatingSystem} cpu={SystemInfo.processorType} graphics={SystemInfo.graphicsDeviceType}");
            MacAssert(Application.platform==RuntimePlatform.OSXPlayer && _page==Page.Home,"Mac menu");
            var symbols=Resources.Load<TextAsset>("UI/Orchard");
            MacAssert(symbols && symbols.bytes.Length>12000,"missing icon atlas");
            Resources.UnloadAsset(symbols);
            if(!Application.isBatchMode)
            {
                MacAssert(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Metal,"Metal");
                yield return new WaitForEndOfFrame();
                MacCapture(dir,"home");
                // Only the entry screens are captured. Never publish an address,
                // a live room code, or a room discovered on the local network.
                void Entry(string shot)
                {
                    MacAssert(_ip=="" && _pin=="" && _watchPin=="" && !IsNetworked &&
                        (_beacon==null || _beacon.Discovered().Count==0),"room information visible");
                    MacCapture(dir,shot);
                }
                OpenSub(Page.Sound);
                yield return new WaitForEndOfFrame();
                MacCapture(dir,"home-settings");
                MacPress(KeyCode.Escape);
                OpenSub(Page.Help);
                yield return new WaitForEndOfFrame();
                MacCapture(dir,"home-help");
                MacPress(KeyCode.Escape);
                OpenShelf(false);
                yield return new WaitForEndOfFrame();
                MacAssert(_slotTab==0 && !_savePage && !ShelfHasSaves(),"empty archive");
                MacCapture(dir,"home-slots");
                MacPress(KeyCode.Escape);
                MacAssert(_page==Page.Home,"menu return");
                OpenRoomBrowser();
                yield return new WaitForEndOfFrame();
                Entry("lan");
                OpenSub(Page.Watch);
                yield return new WaitForEndOfFrame();
                Entry("lan-view");
                SetupRoom();
                _seedField="2718";
                yield return new WaitForEndOfFrame();
                Entry("lan-host");
                MacPress(KeyCode.Escape);
                MacAssert(_page==Page.Watch,"host back to previous tab");
                MacPress(KeyCode.Escape);
                MacAssert(_page==Page.Network,"watch tab back to LAN");
                MacPress(KeyCode.Escape);
                MacAssert(_page==Page.Home && _beacon==null,"close LAN");
                EnterWatchMenu();
                _seedField="2718";
                yield return new WaitForEndOfFrame();
                MacCapture(dir,"watch-setup");
                OpenSub(Page.Watch);
                yield return new WaitForEndOfFrame();
                Entry("watch-join");
                MacPress(KeyCode.Escape);
                MacAssert(_page==Page.WorldSetup && _watchOpening && _beacon==null,"watch return to setup");
                MacPress(KeyCode.Escape);
                MacAssert(_page==Page.Home,"watch return home");
                Debug.Log("MAC_ENTRY home=ok lan=ok host=ok watch=ok back=ok");
            }
            CheckMacPackets();
            OpenCampaignSetup();
            _seedField="2718";
            _worldName="云";
            if(!Application.isBatchMode)
            {
                yield return new WaitForEndOfFrame();
                MacCapture(dir,"setup");
            }
            BeginCampaign();
            MacAssert(_page==Page.World && !IsNetworked && _realm!=null && _realm.DirectControl &&
                _realm.WorldIndex==RealmState.CampaignWorld && _realm.Width==2400 && _realm.WorldHeight==1600 &&
                _realm.Powers.Count==72 && _realm.FoundingLimit==84 && _realm.HasCampaignPlots && _realm.Local.Founded,"campaign "+_notice);
            var original=_realm;
            var start=_realm.Time;
            _realm.Advance(60);
            var saved=_realm.Time;
            MacAssert(saved>start && AutoSave(),"save "+_notice);
            string key=PlayerPrefs.GetString(LatestKey,"");
            LoadSlot(key,true);
            MacAssert(_page==Page.World && _realm!=null && _realm!=original && _realm.Time==saved &&
                _realm.ValidWorld() && _realm.DirectControl && _realm.Local.Name==original.Local.Name &&
                _realm.Local.Capital==original.Local.Capital,"restore "+_notice);
            Debug.Log($"MAC_CAMPAIGN 2400x1600 powers={_realm.Powers.Count} time={saved} restored={key}");
            if(Application.isBatchMode)yield break;

            int house=-1,camp=-1;
            foreach(string shot in new[]{"city","keep-close","orbit","overview","north","return","district","district-orbit"})
            {
                if(shot=="keep-close")
                {
                    _radarOpen=true;
                    yield return new WaitForEndOfFrame();
                    MacAssert(_radarOpen && !AtlasAccepts(_worldViewport,RadarArea.center) &&
                        !AtlasAccepts(_worldViewport,RadarArea.center,true),"radar leaked a move");
                    int allPins=_radar.Pins.Count;
                    MacAssert(_campaignPreview!=null && _previewWorld==_realm.WorldIndex &&
                        _radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Home) &&
                        _radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Foreign),"missing terrain or capitals");
                    MacCapture(dir,"radar");
                    _worldView.FogRequested=true;
                    for(int frame=0;frame<5;frame++)
                    {
                        _skipResumeDelta=true;
                        yield return new WaitForEndOfFrame();
                    }
                    MacAssert(_worldView.Map!=null && _worldView.Map.Fog && _radar.Pins.Count<allPins &&
                        _radar.Pins.Exists(p=>p.Type==AtlasRadar.Kind.Home) &&
                        _radar.Pins.TrueForAll(p=>_worldView.InSight(p.Site)),"radar exposed hidden positions");
                    Debug.Log($"MAC_RADAR open={allPins} fog={_radar.Pins.Count} terrain={_campaignPreview.width}x{_campaignPreview.height}");
                    MacCapture(dir,"radar-fog");
                    _worldView.FogRequested=false;
                    MacPress(KeyCode.Escape);
                    _layerMenu=true;
                    yield return new WaitForEndOfFrame();
                    MacAssert(!_radarOpen && _layerMenu && !AtlasAccepts(_worldViewport,_layerBar.center),
                        "layer controls overlapped a map action");
                    MacCapture(dir,"layers");
                    MacPress(KeyCode.Escape);
                    MacAssert(_page==Page.World && !_layerMenu,"map tray return");
                    MacPress(KeyCode.B);
                    yield return new WaitForEndOfFrame();
                    MacAssert(_worldBuildOpen && _overlayBlock==BuildDrawer && _empireAtlas &&
                        !AtlasAccepts(_worldViewport,BuildDrawer.center),"build drawer");
                    MacCapture(dir,"build");
                    _buildTab=2;
                    yield return new WaitForEndOfFrame();
                    MacAssert(AtlasAccepts(_worldViewport,_worldFrame.center,true) &&
                        !AtlasAccepts(_worldViewport,_worldFrame.center),"pan but do not issue orders");
                    MacCapture(dir,"build-defense");
                    _buildTab=1;
                    yield return new WaitForEndOfFrame();
                    MacCapture(dir,"build-military");
                    ChooseWorldBlueprint("camp");
                    _buildTab=0;
                    var suggested=_candidate;
                    for(int frame=0;frame<180;frame++)
                    {
                        _skipResumeDelta=true;
                        yield return new WaitForEndOfFrame();
                        if(frame>=5 && _worldView.MacPreviewReady)break;
                    }
                    var plotFoot=_worldView.PreviewFoot(suggested);
                    var plotPixel=_worldViewport.center+AtlasBearing.Pixels(plotFoot-_atlasCenter,_cellSize);
                    bool clear=_worldView.MacPreviewVisible();
                    Debug.Log($"MAC_PLOT x={suggested.x} y={suggested.y} visible={clear} px={plotPixel}");
                    MacCapture(dir,"camp-plot");
                    MacAssert(_placingCapital && _candidate==suggested && clear && _worldFrame.Contains(plotPixel) &&
                        !DockArea.Contains(plotPixel) && _realm.CanBuildWorld("camp",(int)suggested.x,(int)suggested.y)=="",
                        "obstructed or invalid barracks preview");
                    // A plot under the tray must be reachable without changing
                    // the camera. Drag the actual handle in the north-up view.
                    var previousCenter=_atlasCenter;
                    MacAssert(_cellSize==16 && MapBearing.Degrees==0,"building lens");
                    var foot=_worldView.PreviewFoot(suggested);
                    _atlasCenter=foot-AtlasBearing.Units(DockArea.center-_worldViewport.center,_cellSize);
                    _buildRotating=true;
                    RevealRotation();
                    var framed=_atlasCenter;
                    for(int frame=0;frame<12;frame++)
                    {
                        _skipResumeDelta=true;
                        yield return new WaitForEndOfFrame();
                    }
                    var handle=_worldViewport.position+_worldView.MacFacingHandle;
                    MacAssert(_worldFrame.Contains(handle) && AtlasAccepts(_worldViewport,handle,true) &&
                        !AtlasAccepts(_worldViewport,RotationBar.center,true),"covered rotation handle");
                    BeginAtlasDrag(_worldViewport,handle);
                    MacAssert(_dragRotate && !_dragPreview,"missed drawn handle");
                    var arrowCenter=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(suggested)-framed,_cellSize);
                    // With north locked, a drag towards screen-right is 270°.
                    ContinueAtlasDrag(_worldViewport,arrowCenter+new Vector2(115,0),true);
                    CancelAtlasInput();
                    for(int frame=0;frame<12;frame++)
                    {
                        _skipResumeDelta=true;
                        yield return new WaitForEndOfFrame();
                    }
                    MacAssert(_candidate==suggested && _atlasCenter==framed && _buildFacing==270 && _cellSize==16 && MapBearing.Degrees==0 &&
                        _worldView.MacPreviewReady,"wrong orientation or moved plot");
                    Debug.Log($"MAC_FACING bearing={MapBearing.Degrees} facing={_buildFacing} plot=retained");
                    MacCapture(dir,"camp-rotate");
                    MacPress(KeyCode.Escape);
                    MacAssert(_placingCapital && !_buildRotating && _buildFacing==270,"fold rotation bar");
                    MacPress(KeyCode.Escape);
                    MacAssert(!_placingCapital && !_worldBuildOpen,"cancel placement");
                    _atlasCenter=previousCenter;
                    OpenCapitalUpgrade();
                    yield return new WaitForEndOfFrame();
                    MacAssert(_detailStep==DetailStep.Upgrade && _overlayBlock==DetailCard,"upgrade action");
                    MacCapture(dir,"upgrade");
                    MacPress(KeyCode.Escape);
                    yield return new WaitForEndOfFrame();
                    MacAssert(_worldSiteSelected && _detailStep==DetailStep.Summary &&
                        !AtlasAccepts(_worldViewport,DetailCard.center) &&
                        AtlasAccepts(_worldViewport,new Vector2(W*.5f,H*.40f)),"capital footprint");
                    MacCapture(dir,"capital");
                    _training=true;
                    yield return new WaitForEndOfFrame();
                    MacCapture(dir,"farmers");
                    _economyDetail=_ledgerOpen=true;
                    yield return new WaitForEndOfFrame();
                    MacAssert(_training && _economyDetail && _hudBlocks.Contains(TreasuryCard) &&
                        !AtlasAccepts(_worldViewport,TreasuryCard.center,true),"ledger above recruitment");
                    MacCapture(dir,"ledger");
                    MacPress(KeyCode.Escape);
                    MacAssert(!_economyDetail && _training && _worldSiteSelected,"return from ledger");
                    MacPress(KeyCode.Escape);
                    MacPress(KeyCode.Escape);
                }
                if(shot=="keep-close")
                {
                    MacPress(KeyCode.H);
                    InspectZoom(3.1f,Vector2.zero);
                    WorldFocus+=new Vector2(0,2.8f);
                    ClampAtlas();
                }
                if(shot=="orbit")
                {
                    // Project each point using the same bearing and terrain height
                    // as the client. Wait for the actual high-detail mesh.
                    foreach(var view in new[]{
                        ("stone-arch","ArchBridge",1341.172f,600.993f,2f,26f,-63f),
                        ("timber","Bridge",1365.374f,556.740f,1.4f,23f,0f),
                        ("ridge","CliffA",1308.548f,595.321f,7f,15f,0f),
                        ("peak","PeakA",393.987f,464.075f,16.8f,23f,0f),
                        ("snow","SnowA",505.693f,766.589f,18.2f,25f,0f),
                        ("snow-orbit","SnowA",505.693f,766.589f,18.2f,25f,-118f),
                        ("cliff-face","CliffA",687.911f,484.901f,14.5f,24f,52f),
                        ("meadow","FieldFarm",1497.82f,528.674f,3.5f,18f,0f)})
                    {
                        var (label,model,x,y,h,span,angle)=view;
                        var at=new Vector2(x,y);
                        if(angle!=0)InspectBearing(angle,Vector2.zero);
                        InspectZoom(Mathf.Min(_worldFrame.width,_worldFrame.height)/span/_cellSize,Vector2.zero);
                        WorldFocus=MapBearing.Forward(at)-Vector2.up*(h*WorldAtlasView.ProjectionSlope);
                        ClampAtlas();
                        float until=Time.realtimeSinceStartup+45;
                        int stable=0;
                        while(stable<12)
                        {
                            _skipResumeDelta=true;
                            yield return new WaitForEndOfFrame();
                            MacAssert(Time.realtimeSinceStartup<until,"terrain timeout "+label);
                            stable=_worldView.MacLandscapeReady(model,at)?stable+1:0;
                        }
                        Debug.Log($"MAC_LAND {label} mesh={model} x={x} y={y} scale={_cellSize}");
                        MacCapture(dir,label);
                        if(angle!=0)InspectBearing(-angle,Vector2.zero);
                    }
                    var corner=new Vector2(12,12);
                    foreach(int angle in new[]{0,31})
                    {
                        if(angle!=0)InspectBearing(angle,Vector2.zero);
                        InspectZoom(6/_cellSize,Vector2.zero);
                        WorldFocus=MapBearing.Forward(corner);
                        ClampAtlas();
                        float until=Time.realtimeSinceStartup+45;
                        int stable=0;
                        while(stable<12)
                        {
                            _skipResumeDelta=true;
                            yield return new WaitForEndOfFrame();
                            MacAssert(Time.realtimeSinceStartup<until,"map rim timeout");
                            stable=_worldView.MacTerrainReady(corner)?stable+1:0;
                        }
                        MacCapture(dir,angle==0?"corner":"corner-orbit");
                        if(angle!=0)InspectBearing(-angle,Vector2.zero);
                    }
                    MacPress(KeyCode.H);
                }
                if(shot=="district")
                {
                    house=BuildMacSite("house",-10);
                    camp=BuildMacSite("camp",10);
                }
                bool district=shot.StartsWith("district",StringComparison.Ordinal);
                if(shot=="orbit" || shot=="district-orbit")InspectBearing(15,Vector2.zero);
                if(shot=="overview")
                {
                    MacPress(KeyCode.M);
                    Screen.SetResolution(1024,640,FullScreenMode.Windowed);
                }
                if(shot=="north")InspectBearing(-MapBearing.Degrees,Vector2.zero);
                if(shot=="return")MacPress(KeyCode.H);
                bool overview=shot=="overview" || shot=="north";
                float deadline=Time.realtimeSinceStartup+100;
                int ready=0;
                while(ready<6)
                {
                    // Frame load time varies between machines. Advance only via
                    // the explicit simulation steps above during these captures.
                    _skipResumeDelta=true;
                    yield return new WaitForEndOfFrame();
                    MacAssert(Time.realtimeSinceStartup<deadline,"frame timeout "+shot);
                    ready=_worldView!=null && _worldView.MacReady(overview) &&
                        (shot!="keep-close" || _worldView.MacCloseReady) &&
                        (!district || _worldView.MacDistrictReady(house,camp))?ready+1:0;
                }
                // LoadSlot changes the simulation immediately. WorldHud attaches
                // its camera during the next GUI pass. Test the rendered frame
                // with keyboard input live, including the resized district.
                if(shot=="city" || shot=="district")
                {
                    MacAssert(_viewingRealm==_realm && DesktopCameraReady && !AtWorldOverview &&
                        _cellSize==16 && MapBearing.Degrees==0,
                        $"initial lens {shot} zoom={_cellSize} bearing={MapBearing.Degrees} ready={DesktopCameraReady}");
                    var locked=WorldFocus;
                    MacPress(KeyCode.W); // Positive control. Released before a pan tick.
                    foreach(var lensKey in new[]{KeyCode.Q,KeyCode.E,KeyCode.N,KeyCode.Plus,KeyCode.Minus,
                        KeyCode.Equals,KeyCode.KeypadPlus,KeyCode.KeypadMinus})
                    {
                        var handled=DesktopInput(new Event{type=EventType.KeyDown,keyCode=lensKey},false);
                        DesktopInput(new Event{type=EventType.KeyUp,keyCode=lensKey},false);
                        MacAssert(!handled && MapBearing.Degrees==0 && _cellSize==16 && WorldFocus==locked,
                            $"locked lens {shot} {lensKey} handled={handled} zoom={_cellSize} bearing={MapBearing.Degrees} focus={WorldFocus}");
                    }
                    Debug.Log($"MAC_FIXED {shot} zoom={_cellSize} bearing={MapBearing.Degrees} limit={_realm.FoundingLimit}");
                }
                if(shot=="orbit" || shot=="overview")MacAssert(Mathf.Abs(MapBearing.Degrees-15)<.01f,"orbit");
                if(shot=="north")MacAssert(Mathf.Abs(MapBearing.Degrees)<.01f,"north");
                if(shot=="return")MacAssert(Mathf.Abs(_cellSize-16)<.01f && Mathf.Abs(MapBearing.Degrees)<.01f,"home");
                if(overview)
                {
                    MacAssert(OverviewHeader && (!CanReadMap || _layerBar.yMax<_worldFrame.yMin),"overview controls over map");
                    _worldView.LogMacSky();
                }
                if(shot=="keep-close")Debug.Log($"MAC_CLOSE base faces=20512 zoom={_cellSize:F2}");
                MacCapture(dir,shot);
                if(shot=="city" || shot=="district")_worldView.CheckMacCity(shot);
                if(shot=="district-orbit") InspectBearing(-MapBearing.Degrees,Vector2.zero);
            }

            // Repeat in the resized window with live facilities and queue. No
            // substitute artwork or mock orders are used for these frames.
            _worldBuilding=camp;
            _worldSelectedBuildings.Add(camp);
            yield return new WaitForEndOfFrame();
            MacAssert(_panelId==camp && _overlayBlock==TrainDrawer(6,false),"training drawer");
            MacCapture(dir,"recruit");
            _trainPicker=TrainPicker.Quantity;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"quantity");
            MacPress(KeyCode.Escape);
            MacAssert(_trainPicker==TrainPicker.None && _worldBuilding==camp,"quantity return");
            _trainPicker=TrainPicker.Group;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"rally-group");
            MacPress(KeyCode.Escape);
            MacAssert(_trainPicker==TrainPicker.None && _worldBuilding==camp,"group return");
            _trainCount=2;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"recruit-two");
            var result=_realm.TrainTogether(_worldSelectedBuildings,camp,0,_trainCount);
            MacAssert(result=="","training "+result);
            _skipResumeDelta=true;
            yield return new WaitForEndOfFrame();
            MacAssert(_overlayBlock==TrainDrawer(6,true),"training status");
            MacCapture(dir,"recruit-active");
            _queueOpen=true;
            _skipResumeDelta=true;
            yield return new WaitForEndOfFrame();
            MacAssert(ManagementSheet && !AtlasAccepts(_worldViewport,_worldFrame.center),"queue modality");
            MacCapture(dir,"queue");
            MacPress(KeyCode.Escape);
            MacAssert(!_queueOpen && _worldBuilding==camp,"return to training");
            MacPress(KeyCode.Escape);
            LeftHanded=true;
            _worldBuilding=house;
            _worldSelectedBuildings.Add(house);
            yield return new WaitForEndOfFrame();
            MacAssert(_overlayBlock==DetailCard && DetailCard.xMax<W/2,"left-hand building card");
            MacCapture(dir,"house-left");
            MacPress(KeyCode.Escape);
            // Open the context trays using the same selection path as a tap.
            // Escape from the build catalogue must restore the worker.
            var worker=_realm.Pawns.Find(p=>p.Kind==WorldPawnKind.Farmer);
            SelectWorldPawn(worker.Id);
            yield return new WaitForEndOfFrame();
            MacAssert(_worldPawn==worker.Id && _overlayBlock==DockArea &&
                !AtlasAccepts(_worldViewport,DockArea.center),"farmer commands");
            MacCapture(dir,"worker");
            OpenWorldBuild();
            yield return new WaitForEndOfFrame();
            MacPress(KeyCode.Escape);
            MacAssert(!_worldBuildOpen && _worldPawn==worker.Id,"return to worker");
            MacPress(KeyCode.Escape);
            LeftHanded=false;
            var scout=_realm.Pawns.Find(p=>p.Kind==WorldPawnKind.Scout);
            SelectWorldPawn(scout.Id);
            yield return new WaitForEndOfFrame();
            MacAssert(_worldPawn==scout.Id && _overlayBlock==DockArea &&
                !AtlasAccepts(_worldViewport,DockArea.center),"scout commands");
            MacCapture(dir,"scout");
            MacPress(KeyCode.Escape);
            MacAssert(_worldPawn<0 && _worldSelectedPawns.Count==0,"dismiss scout");
            _realm.Advance(20);
            FilterArmy(RealmState.FarmerUnit,false);
            MacAssert(_worldSelectedPawns.Count>0,"army selection");
            yield return new WaitForEndOfFrame();
            for(int i=0;i<20 && !_worldView.MacUnitsPresented(_worldSelectedPawns);i++)
            {
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
            }
            MacAssert(_worldSelectedPawns.Count>=7 && _worldView.MacUnitsPresented(_worldSelectedPawns),"missing visible recruits");
            Debug.Log($"MAC_PRESENTED selected={_worldSelectedPawns.Count} positions=ok");
            MacAssert(!_membersOpen && _overlayBlock==DockArea,"compact unit status");
            MacCapture(dir,"army");
            _membersOpen=true;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"members");
            MacPress(KeyCode.Escape);
            MacAssert(!_membersOpen && _worldSelectedPawns.Count>=5,"portrait return");
            MacPress(KeyCode.G);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"formation");
            MacPress(KeyCode.Escape);
            MacAssert(_worldSelectedPawns.Count>=5 && !_inlineFormations,"close formation");
            ToggleArmyOptions();
            yield return new WaitForEndOfFrame();
            MacAssert(ArmyOptions && !_ordersOpen && !AtlasAccepts(_worldViewport,
                new Vector2(DockArea.center.x,DockArea.y-30)),"maneuver controls leaked to map");
            MacCapture(dir,"orders");
            MacPress(KeyCode.Escape);
            MacAssert(!ArmyOptions && _worldSelectedPawns.Count>=7,"return from orders");
            BeginArmyRoute(true);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"patrol");
            MacPress(KeyCode.Escape);
            MacAssert(!DrawingArmyRoute && _worldSelectedPawns.Count>=7,"return from patrol");
            PreviewWorldShift(new Vector2(_realm.Local.HomeX,_realm.Local.HomeY+11.75f),true);
            _notice="";
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"recall");
            MacPress(KeyCode.Escape);
            MacAssert(!ArmyOptions && _worldTargets==null && _worldSelectedPawns.Count>=7,"return from recall");
            Debug.Log("MAC_PATH menu=ok patrol=ok recall=ok selection=kept");
            MacAssert(_worldSelectedPawns.TrueForAll(id=>RealmState.Soldier(
                Array.IndexOf(RealmState.Units,WorldTroop(_realm.Pawn(id))))),"restored soldier portraits");
            _groups=true;
            yield return new WaitForEndOfFrame();
            MacAssert(!AtlasAccepts(_worldViewport,_worldFrame.center),"group modality");
            MacCapture(dir,"groups-new");
            MacPress(KeyCode.Escape);
            int last=_worldSelectedPawns[4];
            for(int i=0;i<5;i++)
                MacAssert(_realm.SaveWorldGroup(i==4?10:i+1,new[]{_worldSelectedPawns[i]},false)=="","save group");
            MacPress(KeyCode.Escape);
            MacPress(KeyCode.Alpha0);
            MacAssert(_worldSelectedPawns.Count==1 && _worldPawn==last,"select tenth group");
            _ordersOpen=true;
            _orderGroupPage=1;
            yield return new WaitForEndOfFrame();
            MacAssert(_worldCounts[10]==1 && _orderGroupPage==1,"second group page");
            MacCapture(dir,"army-groups");
            MacPress(KeyCode.Escape);
            MacPress(KeyCode.Escape);
            _groups=true;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"groups");
            _quickSelect=true;
            yield return new WaitForEndOfFrame();
            MacAssert(!AtlasAccepts(_worldViewport,_worldFrame.center),"quick dispatch leaked to map");
            MacCapture(dir,"quick-dispatch");
            MacPress(KeyCode.Escape);
            MacAssert(_groups && !_quickSelect,"missing group return");
            MacPress(KeyCode.Escape);
            MacPress(KeyCode.Space);
            BeginPlan();
            long planClock=_realm.Time;
            MacPress(KeyCode.Alpha0);
            MacAssert(_planning && Paused && _worldPawn==last,"plan tenth group");
            var home=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY);
            var oldFocus=WorldFocus;
            WorldFocus=_worldView.PreviewFoot(home+new Vector2(0,5));
            // The first two destinations are clear, the other squad has
            // to turn around the house, and the keep itself is impassable.
            PlanMark(home+new Vector2(7,9));
            PlanMark(home+new Vector2(15,5));
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            MacAssert(_marchPlan.Count==2 && _realm.Time==planClock &&
                _previewMask==3 && _blockedMark==0 && _previewSteps=="1 → 2" &&
                !AtlasAccepts(_worldViewport,new Vector2(45,H-38)) &&
                MapBearing.Degrees==0 && _cellSize==16,"plan buttons or preview");
            MacCapture(dir,"march-plan");
            MacPress(KeyCode.Alpha1);
            MacAssert(_worldPawn!=last && _worldPawn>=0 && _worldSelectedPawns.Count==1,"switch team");
            PlanMark(home+new Vector2(-13,4));
            yield return new WaitForEndOfFrame();
            MacAssert(_previewMask==4 && _previewSteps=="3" && _blockedMark==0,"unrelated route joined");
            MacCapture(dir,"march-other");
            UndoMark();
            MacPress(KeyCode.Alpha0);
            PlanMark(home);
            yield return new WaitForEndOfFrame();
            MacAssert(_worldPawn==last && _previewMask==7 && _blockedMark==3 &&
                _marchPlan[2].Preview==null && _realm.Time==planClock,"blocked preview");
            MacCapture(dir,"march-blocked");
            UndoMark();
            Debug.Log("MAC_ROUTE lead=10 marks=1,2 other=1 mark=3 blocked=3");
            UndoMark();
            MacAssert(_marchPlan.Count==1 && _realm.Time==planClock,"plan undo");
            MacPress(KeyCode.Escape);
            MacAssert(!_planning && Paused && _marchPlan.Count==0,"plan cancel");
            MacPress(KeyCode.Space);
            WorldFocus=oldFocus;
            ClearWorldSelection();
            Debug.Log("MAC_PLAN group=10 marks=2 undo=1 discard=ok paused=ok");
            ShowMenu();
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"pause");
            OpenSub(Page.Sound);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"settings");
            MacPress(KeyCode.Escape);
            OpenSub(Page.Help);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"help");
            MacPress(KeyCode.Escape);
            OpenShelf(true);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"slots");
            MacPress(KeyCode.Escape);
            _retireConfirm=true;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"retire");
            MacPress(KeyCode.Escape);
            MacPress(KeyCode.Escape);
            MacAssert(_page==Page.World && !Paused && !_manualOutcome,"return to game");
            // Use the same absence and choice logic as the foreground callback.
            // The probe uses a temporary SlotStore and never a player's saves.
            long beforeRecovery=_realm.Time;
            AddAbsence(DateTime.UtcNow.AddSeconds(-73).Ticks,73);
            OfferRecoveryChoice();
            yield return new WaitForEndOfFrame();
            MacAssert(HasRecovery && !double.IsInfinity(_choiceUntil) && _debt==73,"recovery countdown");
            MacCapture(dir,"recovery");
            HoldRecovery(false);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"recovery-hold");
            HoldRecovery(true);
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"recovery-discard");
            MacAssert(_confirmDiscard && _realm.Time==beforeRecovery && _debt==73,"recovery advanced during choice");
            DiscardRemaining();
            MacAssert(!HasRecovery && !_confirmDiscard && !_suspendCatchUp,"recovery did not close");
            Debug.Log("MAC_RECOVERY seconds=73 hold=ok confirm=ok save=ok");
            MacPress(KeyCode.Space);
            ShowMenu();
            MacPress(KeyCode.Escape);
            MacAssert(_page==Page.World && Paused,"preserve existing pause");
            MacPress(KeyCode.Space);
            _manualOutcome=true;
            yield return new WaitForEndOfFrame();
            MacCapture(dir,"report");
            Debug.Log("MAC_UI compact=ok queue=ok back=ok hands=both");

            // Continue the same seeded match with the player's actual barracks.
            // Damage, approach, jobs, models and the camera all use game code.
            _manualOutcome=false;
            Paused=false;
            ClearWorldSelection();
            _notice="";
            MacAssert(_realm.Enlist(_realm.Player,camp,2,1)=="","train field archer");
            _realm.Advance(Math.Max(12,640-_realm.Time));
            Province target=null;
            float best=float.MaxValue;
            foreach(var c in _realm.Cells)
            {
                if(!c.Visible || c.Owner>=0 || c.Capital || c.Garrison!=2 ||
                    !(c.Site is WorldSite.City or WorldSite.Ruins or WorldSite.Village or WorldSite.Market or WorldSite.Farm) ||
                    _realm.TerrainBlocked(c.X,c.Y) || _realm.ObstacleAt(c.X,c.Y))continue;
                float dx=c.X-_realm.Local.HomeX,dy=c.Y-_realm.Local.HomeY;
                if(dx*dx+dy*dy>=best)continue;
                best=dx*dx+dy*dy;
                target=c;
            }
            MacAssert(target!=null,"battle target");
            _realm.FieldPoint(target.Id,out float tx,out float ty);
            int sent=0;
            long arrival=_realm.Time;
            for(int pass=0;pass<2;pass++)foreach(var p in _realm.Pawns)
            {
                if(p.Kind!=WorldPawnKind.Army || _realm.PawnSoldiers(p)!=1 || p.Order==WorldPawnOrder.Attack ||
                   (p.Troop=="bow")!=(pass==0))continue;
                if(_realm.MovePawn(p.Id,tx,ty,target.Id)!="")continue;
                arrival=Math.Max(arrival,p.Arrives);
                if(++sent==4 || pass==0)break;
            }
            var force=_realm.Pawns.FindAll(p=>p.Order==WorldPawnOrder.Attack && p.TargetSite==target.Id).ToArray();
            MacAssert(force.Length==4 && Array.Exists(force,p=>p.Troop=="bow") && arrival>_realm.Time+5,"muster");
            var archer=Array.Find(force,p=>p.Troop=="bow");
            MacAssert(_realm.SaveWorldGroup(10,new[]{archer.Id},false)=="","archer group");
            Debug.Log($"MAC_MUSTER site={target.Id} at={tx},{ty} sent={sent} arrival={arrival}");
            foreach(var p in force)_worldSelectedPawns.Add(p.Id);
            SyncWorldLeader();
            _realm.Advance(arrival-5-_realm.Time);
            _accumulator=0;
            MacAssert(MapBearing.Degrees==0 && _cellSize==16,"encounter command view");
            var center=new Vector2(tx+5.2f,ty+.5f);
            void FrameEncounter()
            {
                WorldFocus=_worldView.PreviewFoot(center)-Vector2.up*.85f;
                ClampAtlas();
            }
            FrameEncounter();
            float commandDeadline=Time.realtimeSinceStartup+60;
            for(int stable=0;stable<6;)
            {
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
                MacAssert(Time.realtimeSinceStartup<commandDeadline,"command view missing army");
                stable=_worldView.MacEncounterReady(target.Id,force)?stable+1:0;
                if(stable==2) FrameEncounter();
            }
            MacAssert(_cellSize==16 && MapBearing.Degrees==0 && _realm.Time==arrival-5,"command view changed");
            Debug.Log($"MAC_FIXED encounter zoom={_cellSize} bearing={MapBearing.Degrees} units={force.Length}");
            MacCapture(dir,"command-approach");
            var commandIds=Array.ConvertAll(force,p=>p.Id);
            string attackState=JsonUtility.ToJson(new SaveGame {World=true,Realm=_realm,Rate=1});
            // Keep the pose and clock for the separate high-resolution motion inspection.
            _cellSize=65;
            FrameEncounter();
            int stableFrames=0;
            float untilReady=Time.realtimeSinceStartup+60;
            while(stableFrames<10)
            {
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
                MacAssert(Time.realtimeSinceStartup<untilReady,"formation not visible");
                stableFrames=_worldView.MacEncounterReady(target.Id,force)?stableFrames+1:0;
                if(stableFrames==2)FrameEncounter();
            }
            float maxStep=0,minGap=float.MaxValue,handoff=-1;
            int[] rigs=new int[force.Length];
            var positions=new Vector3[force.Length];
            const int fps=24,frames=17*fps;
            float transfer=-1,walkStep=0;
            int occupation=-1,walkFrames=0,settled=-1;
            bool[] capturedTitle=null,enteringTitle=null;
            var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            RealmJob battle=null;
            try
            {
                for(int f=0;f<frames;f++)
                {
                    if(f>0 && f%fps==0)_realm.Advance(1);
                    _accumulator=(f%fps)/(double)fps;
                    _skipResumeDelta=true;
                    yield return new WaitForEndOfFrame();
                    if(f==5*fps)
                    {
                        battle=_realm.Jobs.Find(j=>j.Side==_realm.Player && j.To==target.Id && j.Kind=="move");
                        MacAssert(battle!=null && battle.Number==4 && battle.Due==arrival+1,"field transfer");
                    }
                    if(f>=5*fps && battle.Occupant(0)==null)
                        MacAssert(_selectedAssault==battle && _worldPawn<0 && _worldSelectedPawns.Count==0,
                            "battle card lost or stale pawn");
                    if(f<6*fps)_worldView.CheckMacApproach(f,target.Id,force,battle,rigs,positions,
                        ref maxStep,ref minGap,ref handoff);
                    if(f==6*fps)MacAssert(battle.LastExchange==_realm.Time && battle.ContactTime>0,"missing exchange");
                    if(f>=6*fps)
                    {
                        _worldView.CheckMacSurvivors(battle,rigs,positions,ref transfer,ref walkStep,ref walkFrames,f==frames-1);
                        if(occupation<0 && battle.Occupant(0)!=null)
                        {
                            occupation=f;
                            MacAssert(target.Owner==_realm.Player && target.Garrison==battle.Number &&
                                battle.LastExchange==_realm.Time,"occupation before capture");
                            MacCapture(dir,"victory");
                        }
                        if(occupation>=0)
                        {
                            string activity=PartyActivity(battle.Occupant(0),out _,out _);
                            if(activity=="已驻防" && settled<0)settled=f;
                            MacAssert(activity==(settled<0?"进驻中":"已驻防"),"reversed occupation status");
                        }
                        if(occupation>=0 && f==occupation+fps)
                        {
                            var guard=battle.Occupant(0);
                            int id=guard.Id;
                            MacAssert(_selectedAssault==null && _worldPawn==id && _worldSelectedPawns.Count==battle.Number &&
                                PartyActivity(guard,out _,out _)=="进驻中","survivor not selected during walk");
                            ClearWorldSelection();
                            SelectWorldPosition(_worldView.MacGuardPoint(id));
                            MacAssert(_worldPawn==id && _worldSelectedPawns.Contains(id),"select walking survivor");
                        }
                        if(occupation>=0 && f==occupation+fps+6)MacCapture(dir,"regroup");
                        if(f==frames-1)
                        {
                            MacAssert(PartyActivity(battle.Occupant(0),out _,out _)=="已驻防","stale garrison walk");
                            MacCapture(dir,"occupation");
                        }
                    }
                    if(f==fps)MacCapture(dir,"approach");
                    if(f==5*fps)MacCapture(dir,"formed");
                    if(f==5*fps+3)MacCapture(dir,"combat");
                    if(f==6*fps-1)MacCapture(dir,"strike");
                    if(f==6*fps+5)MacCapture(dir,"exchange");
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    image.Apply();
                    if(f==5*fps)_worldView.CheckMacContactRings(battle,force,image);
                    if(occupation>=0)
                    {
                        if(f==occupation)capturedTitle=MacPartyInk(image);
                        if(f==occupation+fps+6)enteringTitle=MacPartyInk(image);
                        if(f==frames-1)
                        {
                            int early=MacTitleChanges(capturedTitle,enteringTitle);
                            int late=MacTitleChanges(enteringTitle,MacPartyInk(image));
                            MacAssert(settled>occupation+fps && late>24 && early*5<late,
                                $"occupation title flashed early={early} final={late} settled={settled}");
                            Debug.Log($"MAC_GUARD_TITLE capture={occupation} settled={settled} early={early} final={late}");
                        }
                    }
                    File.WriteAllBytes(Path.Combine(dir,$"motion-{f:000}.jpg"),image.EncodeToJPG(90));
                }
            }
            finally { UnityEngine.Object.Destroy(image); }
            Debug.Log($"MAC_MOTION fps={fps} frames={frames} rigs={rigs.Length} gap={minGap:F4} step={maxStep:F4} handoff={handoff:F4}");
            MacAssert(minGap>0 && maxStep<.34f && handoff>=0 && handoff<.08f,"overshoot or snap");
            MacAssert(occupation>=0 && transfer>=0 && transfer<.01f && walkFrames>fps &&
                walkStep<.1f && _worldPawn==battle.Occupant(0).Id,"occupation transfer or jump");
            ClearWorldSelection();
            MacPress(KeyCode.Alpha0);
            var veteran=_realm.Pawn(_worldPawn);
            MacAssert(_worldSelectedPawns.Count==1 && veteran!=null && veteran.Troop=="bow" &&
                veteran.Site==target.Id && veteran.CommandGroup==10,"archer group lost on capture");
            Debug.Log($"MAC_OCCUPATION frame={occupation} survivors={battle.Number} walk={walkFrames} step={walkStep:F4} handoff={transfer:F4} pick=ok idle=ok group=10 selected=ok status=ok");
            ClearWorldSelection();

            Leave();
            yield return new WaitForEndOfFrame();
            MacAssert(_page==Page.Home && !string.IsNullOrEmpty(_homeSave),"resume entry");
            MacCapture(dir,"resume");
            OpenShelf(false);
            yield return new WaitForEndOfFrame();
            MacAssert(_slotTab==1 && !_savePage && ShelfHasSaves(),"auto saves hidden behind an empty tab");
            MacCapture(dir,"autosaves");
            MacPress(KeyCode.Escape);
            MacAssert(_page==Page.Home,"automatic shelf return");
            ContinueCampaign();
            MacAssert(_page==Page.World && _realm!=null && _realm.ValidWorld() &&
                _realm.DirectControl && _realm.Local.Name==original.Local.Name,"resume recent save");
            Debug.Log("MAC_TRAYS worker=left scout=right orders=ok continue=ok");

            // Check a real, non-combat line after loading the same campaign.
            // Keep the column interception and the preceding clip independent.
            ClearWorldSelection();
            Paused=false;
            _skipResumeDelta=true;
            yield return new WaitForEndOfFrame();
            MacPress(KeyCode.H);
            MacAssert(MapBearing.Degrees==0 && _cellSize==16,"march bearing");
            foreach(var guard in _realm.Pawns)
            {
                if(guard.Kind!=WorldPawnKind.Army || _realm.PawnSoldiers(guard)!=1 ||
                    WorldTroop(guard)!="guard" || guard.Order!=WorldPawnOrder.Idle)continue;
                _worldSelectedPawns.Add(guard.Id);
                if(_worldSelectedPawns.Count==5)break;
            }
            SyncWorldLeader();
            int shields=_worldSelectedPawns.Count;
            MacAssert(shields>=4,"not enough idle guards for march check: "+shields);
            _formationKind=3;
            var parade=new Vector2(_realm.Local.HomeX,_realm.Local.HomeY+13.75f);
            _cellSize=66;
            int loaded=0;
            float paradeDeadline=Time.realtimeSinceStartup+35;
            while(loaded<8)
            {
                WorldFocus=_worldView.PreviewFoot(parade)-Vector2.up*.8f;
                ClampAtlas();
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
                MacAssert(Time.realtimeSinceStartup<paradeDeadline,"march area not ready");
                loaded=_worldView.MacTerrainReady(parade)?loaded+1:0;
            }
            SendWorldParty(parade);
            MacAssert(_acceptedOrders.Count==shields,"partial shield line: "+_acceptedOrders.Count+" / "+shields);
            long assemble=_realm.Time;
            foreach(int id in _worldSelectedPawns)assemble=Math.Max(assemble,_realm.Pawn(id).Arrives);
            _realm.Advance(Math.Max(1,assemble-_realm.Time));
            _accumulator=0;
            _notice="";
            var slots=WorldMoveTargets(parade,shields);
            float clearance=float.MaxValue;
            for(int i=0;i<shields;i++)
            {
                var guard=_realm.Pawn(_worldSelectedPawns[i]);
                _realm.PawnPosition(guard,_realm.Time,out float gx,out float gy);
                MacAssert((new Vector2(gx,gy)-slots[i]).sqrMagnitude<.0025f,"wrong shield position "+i);
                if(i>0)clearance=Math.Min(clearance,slots[i].x-slots[i-1].x);
            }
            for(int i=0;i<16;i++)
            {
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
            }
            MacAssert(_worldView.MacUnitsPresented(_worldSelectedPawns) && clearance>=1,"stacked guards after march");
            MacCapture(dir,"shield-line");
            Debug.Log($"MAC_LINE visible={shields} spacing={clearance:F4} order=ok");
            // Only the QA runner repeats this attack. Use the game's save
            // reader, projection, animation and input targets at the ordinary
            // command scale without switching lenses during either recording.
            var replay=RecordCommandBattle(dir,attackState,target.Id,commandIds,center,arrival,occupation);
            while(replay.MoveNext())yield return replay.Current;
        }

        IEnumerator RecordCommandBattle(string dir,string state,int site,int[] ids,Vector2 center,long arrival,int capture)
        {
            RestoreSnapshot(JsonUtility.FromJson<SaveGame>(state),false,false);
            _skipResumeDelta=true;
            yield return new WaitForEndOfFrame();
            MacAssert(_realm.Time==arrival-5 && _worldView!=null,"restore command battle");
            ClearWorldSelection();
            var force=Array.ConvertAll(ids,id=>_realm.Pawn(id));
            foreach(var pawn in force)_worldSelectedPawns.Add(pawn.Id);
            SyncWorldLeader();
            float deadline=Time.realtimeSinceStartup+60;
            for(int ready=0;ready<8;)
            {
                WorldFocus=_worldView.PreviewFoot(center)-Vector2.up*.85f;
                ClampAtlas();
                _skipResumeDelta=true;
                yield return new WaitForEndOfFrame();
                MacAssert(Time.realtimeSinceStartup<deadline,"command battle loading");
                ready=_worldView.MacEncounterReady(site,force)?ready+1:0;
            }

            const int fps=24,frames=17*fps;
            var image=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            var rigs=new int[ids.Length];
            var positions=new Vector3[ids.Length];
            float step=0,gap=float.MaxValue,contact=-1,transfer=-1,walking=0;
            int walkFrames=0;
            RealmJob battle=null;
            try
            {
                for(int f=0;f<frames;f++)
                {
                    if(f>0 && f%fps==0)_realm.Advance(1);
                    _accumulator=(f%fps)/(double)fps;
                    _skipResumeDelta=true;
                    yield return new WaitForEndOfFrame();
                    MacAssert(_cellSize==16 && MapBearing.Degrees==0 && _realm.Time==arrival-5+f/fps,
                        "command lens or clock moved at "+f);
                    MacAssert(_worldView.MacSiteCaptionClear(site),"site name covers door or lost hit area at "+f);
                    if(f==5*fps)
                    {
                        battle=_realm.Jobs.Find(j=>j.Side==_realm.Player && j.To==site && j.Kind=="move");
                        MacAssert(battle!=null && battle.Number==ids.Length,"command contact");
                    }
                    if(f<6*fps)_worldView.CheckMacApproach(f,site,force,battle,rigs,positions,ref step,ref gap,ref contact);
                    else
                    {
                        _worldView.CheckMacSurvivors(battle,rigs,positions,ref transfer,ref walking,ref walkFrames,f==frames-1);
                        MacAssert((battle.Occupant(0)!=null)==(f>=capture),"capture time differs between views");
                        if(f==capture+fps+6 || f==frames-1)
                        {
                            MacAssert(_worldPawn==battle.Occupant(0).Id,"missing soldier selection");
                            _worldView.MacGuardPoint(_worldPawn);
                        }
                    }
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    image.Apply();
                    File.WriteAllBytes(Path.Combine(dir,$"motion-command-{f:000}.jpg"),image.EncodeToJPG(92));
                }
            }
            finally { UnityEngine.Object.Destroy(image); }
            MacAssert(gap>0 && step<.34f && contact>=0 && contact<.08f &&
                transfer>=0 && transfer<.01f && walkFrames>fps && walking<.1f,"command approach or occupation jump");
            Debug.Log($"MAC_COMMAND fps={fps} frames={frames} zoom={_cellSize} bearing={MapBearing.Degrees} capture={capture} label=clear pick=ok contact={contact:F4} transfer={transfer:F4}");
        }
    }
}
#endif
