using System;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private bool _placingCapital, _pickPower;
        private int _powerPage;
        private Vector2 _candidate;
        private WorldAtlasView _worldView;
        private Rect _worldViewport, _worldFrame;
        private Vector2 _returnFocus;
        private bool _hasReturnFocus;
        // The campaign uses one north-up command view. The fitted atlas is
        // a separate navigation screen, with only a location to restore.
        private static float CommandScale => 16f;
        private Texture2D _campaignPreview;
        private int _previewWorld=-1;
        private string _worldName;

        private static void LoadOpenPlots(RealmState world,bool fresh=false)
        {
            if(!world.HasCampaignPlots)return;
            if((fresh||world.LivingWorld)&&world.Landscape==null)
            {
                var plains=Resources.Load<TextAsset>("ZhuluWorld/LivingPlains");
                if(plains==null)throw new System.IO.InvalidDataException("缺少平原数据");
                try {world.AttachLandscape(new Plains(plains.bytes));}
                finally {Resources.UnloadAsset(plains);}
            }
            if(world.FreePlacement)return;
            var map=Resources.Load<TextAsset>("ZhuluWorld/OpenPlots");
            if(map==null) throw new System.IO.InvalidDataException("缺少全境建设地块");
            try { world.AttachOpenPlots(map.bytes); }
            finally { Resources.UnloadAsset(map); }
            var land=Resources.Load<TextAsset>("ZhuluWorld/Clearance");
            if(land==null) throw new System.IO.InvalidDataException("缺少开垦地图");
            try { world.AttachClearance(land.bytes); }
            finally { Resources.UnloadAsset(land); }
        }

        private void RerollWorld()
        {
            // A seed also determines the set of clearings. Ensure reroll changes the player's location.
            if (!uint.TryParse(_seedField, out uint previous)) previous = Seed;
            uint next = (uint)UnityEngine.Random.Range(1, int.MaxValue);
            if (next % 12 == previous % 12) next++;
            _seedField = next.ToString();
            _notice = "";
        }

        partial void ClearWorldCards(bool force)
        {
            if(!force && (_page==Page.WorldSetup || _page==Page.World && _radarOpen))return;
            if(_campaignPreview!=null) Destroy(_campaignPreview);
            _campaignPreview=null;
            _previewWorld=-1;
        }

        // The lobby and radar use the same unannotated, north-up terrain.
        private Texture2D WorldCard(int map)
        {
            if(_previewWorld!=map && Event.current.type==EventType.Repaint)
            {
                ClearWorldCards(true);
                _previewWorld=map;
                var source=Resources.Load<TextAsset>("ZhuluWorld/Card"+map);
                if(source!=null)
                {
                    var image=new Texture2D(2,2,TextureFormat.RGB24,false) {wrapMode=TextureWrapMode.Clamp};
                    try
                    {
                        if(ImageConversion.LoadImage(image,source.bytes,true)) _campaignPreview=image;
                    }
                    finally
                    {
                        Resources.UnloadAsset(source);
                        if(_campaignPreview==null) Destroy(image);
                    }
                }
            }
            return _previewWorld==map?_campaignPreview:null;
        }

        private void DrawCampaignMap(Rect view)
        {
            var image=WorldCard(RealmState.CampaignWorld);
            if(image!=null)GUI.DrawTexture(view,image,ScaleMode.ScaleAndCrop);
            Box(view.x,view.y,view.width,view.height,new Color32(12,28,35,46));
        }

        private bool StartWorld()
        {
            string nameError = _watchOpening ? "" : RealmState.NameProblem(_worldName);
            if (nameError != "") { _notice = nameError; return false; }
            try
            {
                var bytes = Resources.Load<TextAsset>("ZhuluWorld/Map" + RealmState.CampaignWorld);
                if (bytes == null)
                {
                    _notice = "万里山河地图文件缺失，请检查安装包";
                    return false;
                }
                RealmState world;
                try { world = RealmState.CreateWorld(Seed, RealmState.CampaignWorld, 0, Era.Kingdom, _difficulty, bytes.bytes); }
                finally { Resources.UnloadAsset(bytes); }
                if (world == null || !world.ValidWorld())
                {
                    _notice = "万里山河数据不完整，请检查安装包";
                    return false;
                }
                var plots = Resources.Load<TextAsset>("ZhuluWorld/CampaignPlots");
                if (plots == null)
                {
                    _notice = "万里山河建设地块缺失，请检查安装包";
                    return false;
                }
                try { world.InstallCampaignPlots(plots.bytes); }
                finally { Resources.UnloadAsset(plots); }
                LoadOpenPlots(world,true);
                if(_watchOpening)
                {
                    world.AllAI=world.WatchWorld=true;
                    _watchRole=WatchRole.Campaign;
                }
                else
                {
                    nameError = world.SetOpeningName(_worldName);
                    if (nameError != "") { _notice = nameError; return false; }
                    PlayerPrefs.SetString("zhulu.world.name", world.Local.Name);

                }
                world.StartLivingWorld();
                world.StartStewardship();
                _realm = world;
                _worldWorker = -1;

                Paused = false;
                TimeScale = 1;
                return true;
            }
            catch (Exception e)
            {
                _notice = "载入地图失败 · " + e.Message;
                return false;
            }
        }

        private void ReleaseWorldView()
        {
            _worldView?.Dispose();
            _worldView = null;
            CancelAtlasInput();
        }

        // IMGUI draws over the full display. Place the subject in the usable area
        // below the HUD, including on folded screens where these centres differ.
        private Vector2 WorldFocus
        {
            get => _atlasCenter + AtlasBearing.Units(_worldFrame.center-_worldViewport.center,_cellSize);
            set => _atlasCenter = value + AtlasBearing.Units(_worldViewport.center-_worldFrame.center,_cellSize);
        }

        // Projected relief and roofs can extend above the northern map edge.
        private AtlasBearing MapBearing => _worldView?.Bearing ?? default;
        private float WorldFit
        {
            get
            {
                var span=MapBearing.Span(_realm.Width,_realm.WorldHeight);
                return Mathf.Min(_worldFrame.width/(span.x+24f),_worldFrame.height/(span.y+112f));
            }
        }
        private bool AtWorldOverview => _cellSize <= WorldFit * 1.0001f;
        private bool StrategicView => _cellSize < WorldAtlasView.OverviewScale;

        private void ResizeAtlas(Rect viewport)
        {
            var frame = new Rect(8, 74, W - 16, H - 82);
            if (_worldViewport == viewport && _worldFrame == frame) return;
            var previous = _worldFrame;
            bool sameWorld = _viewingRealm == _realm && _realm.Sandbox;
            bool overview = AtWorldOverview;
            var focus = WorldFocus;
            _worldViewport = viewport;
            _worldFrame = frame;
            if (!sameWorld || previous.width <= 0 || previous.height <= 0) return;

            // Resizing changes map coverage, never the command lens.
            if (overview) FitWorld();
            else
            {
                _cellSize = CommandScale;
                WorldFocus = focus;
            }
        }

        // Only a fit request recentres the atlas. Subsequent drags must remain
        // free to inspect either axis without changing the chosen magnification.
        private void FitWorld()
        {
            _cellSize = WorldFit;
            WorldFocus = new Vector2(_realm.Width*.5f, _realm.WorldHeight*.5f);
        }

        private void RememberWorldView()
        {
            _returnFocus = WorldFocus;
            _hasReturnFocus = true;
        }

        private void ToggleWorldOverview()
        {
            CancelAtlasInput();
            _worldBuildOpen = false;
            if (!AtWorldOverview)
            {
                RememberWorldView();
                FitWorld();
            }
            else if (_hasReturnFocus)
            {
                _cellSize = CommandScale;
                WorldFocus = _returnFocus;
            }
            else FrameHome(_realm.Cells[_realm.Local.Capital]);
            ClampAtlas();
        }

        // A strategic tap navigates only. Even a previously selected army or a
        // pending construction must not receive an order at overview scale.
        private void FocusWorldPoint(Vector2 point)
        {
            _cellSize = CommandScale;
            WorldFocus = point;
            ClampAtlas();
        }

        private Vector2 WorldPoint(Province c)
        {
            if (_worldView != null) return _worldView.SitePoint(c);
            var point = new Vector2(c.X, c.Y);
            if (c.Visible && c.Capital && c.Owner >= 0)
            {
                var f = _realm.Powers[c.Owner];
                if (f.Founded && f.Capital == c.Id) point = new Vector2(f.HomeX, f.HomeY);
            }
            return point-new Vector2(0,WorldAtlasView.ProjectionSlope*c.Elevation);
        }

        private Vector2 GatherPoint(Province c, int index)
        {
            if (_worldView != null) return _worldView.ResourcePoint(c, index);
            return new Vector2(c.ResourceXY[index*2],c.ResourceXY[index*2+1]-WorldAtlasView.ProjectionSlope*c.Elevation);
        }

        // A repeatable working view. Center the raised keep, not its ground
        // contact, with room for the gate and the nearby order targets.
        private void FocusCapital(Vector2 foot)
        {
            _cellSize=CommandScale;
            WorldFocus=foot-new Vector2(0,4.7f);
            ClampAtlas();
        }

        private void WorldHome()
        {
            CancelAtlasInput();
            _placingCapital=_choosingTarget=false;
            int home=_realm.Local.Capital;
            InspectLand(home);
            _worldView ??= new WorldAtlasView(_realm,Catalog);
            if(_realm.Local.Founded || _realm.FreePlacement)
            {
                var build=_realm.Buildings.Find(b=>b.Kind=="base");
                if(build!=null || _realm.Local.Founded)
                {
                    var position=build!=null ? _worldView.PreviewFoot(new Vector2(build.X,build.Y)) :
                        WorldPoint(_realm.Cells[home]);
                    FocusCapital(position);
                    return;
                }
            }
            FrameHome(_realm.Cells[home]);
        }

        private void FrameHome(Province c)
        {
            _cellSize=CommandScale;
            var city=WorldPoint(c);
            // Position the opening clearing within the usable area. On a
            // short screen the deposits may be farther apart than one frame.
            // Show as many as fit while keeping the build site within reach.
            float rise=AtlasBearing.VerticalScale(_cellSize);
            float roof=74, bottom=H-(_placingCapital ? 82 : 6);
            float edge=Mathf.Min((_realm.FoundRadius+.5f)*rise,(bottom-roof)*.5f);
            float low=roof+edge, high=bottom-edge;
            float target=(roof+bottom)*.5f+(_placingCapital?0:rise*3);
            var slot=new Vector2[3];
            float left=44,right=W-44;
            for(int j=0;j<slot.Length;j++)
            {
                slot[j]=AtlasBearing.Pixels(GatherPoint(c,j)-city,_cellSize);
                left=Mathf.Max(left,44-slot[j].x);
                right=Mathf.Min(right,W-44-slot[j].x);
            }
            float x=left<=right ? Mathf.Clamp(W*.5f,left,right) : W*.5f;
            float y=Mathf.Clamp(target,low,high), best=float.NegativeInfinity;
            void TryCenter(float at)
            {
                at=Mathf.Clamp(at,low,high);
                float score=-Mathf.Abs(target-at);
                foreach(var d in slot)
                {
                    // Prefer enough room above each stall for its resource label.
                    if(d.x+x<40 || d.x+x>W-40 || d.y+at<100 || d.y+at>bottom-6)continue;
                    score+=4*H;
                    if(d.y+at>=roof+rise*6 && d.y+at<=bottom-18)score+=H;
                }
                if(score>best){best=score;y=at;}
            }
            TryCenter(target);
            foreach(var d in slot)
            {
                TryCenter(101-d.y);
                TryCenter(roof+rise*6+1-d.y);
                TryCenter(bottom-19-d.y);
                TryCenter(bottom-7-d.y);
            }
            _atlasCenter=city+AtlasBearing.Units(_worldViewport.center-new Vector2(x,y),_cellSize);
            ClampAtlas();
        }

        private void BeginSettlement()
        {
            ChooseWorldBlueprint("base");
        }

        private void SelectWorldPosition(Vector2 point)
        {
            if (_realm.WatchWorld) { InspectWatchPoint(point); return; }
            _selectedAssault=null;
            _pendingSite=-1;_gatherPick=false;
            var home=_realm.Cells[_realm.Local.Capital];
            var raw=_worldView?.GroundPoint(point) ?? point+new Vector2(0,WorldAtlasView.ProjectionSlope*home.Elevation);
            if(_planning){
                int actor=_worldView?.PickPawn(point)??-1;
                if(actor>=0&&_realm.Pawn(actor)?.Kind==WorldPawnKind.Army)SelectWorldPawn(actor);
                else PlanMark(raw);
                return;
            }
            if(_rallyFacilities!=null){
                int changed=0;
                foreach(var b in _realm.Buildings)
                    if(b.Ready&&Array.IndexOf(_rallyFacilities,b.Id)>=0&&raw.x>=0&&raw.y>=0&&raw.x<_realm.Width&&raw.y<_realm.WorldHeight){
                        b.RallyX=raw.x;b.RallyY=raw.y;b.RallyEnabled=true;_realm.ReportOrder("rally",b.Id,1,raw.x,raw.y);changed++;
                    }
                _rallyFacilities=null;
                _notice=changed>0?"已插旗设置集结点 · "+changed+" 座":"集结点无效";
                if(changed>0){_worldView?.PushRipple(raw,Gold);WorldAck("rally");AutoSave();}
                return;
            }
            if (_placingCapital)
            {
                SetPreviewCell(raw);
                return;
            }
            if(_worldAction==WorldAction.Shift || _worldAction==WorldAction.ConfirmShift)
            {
                PreviewWorldShift(raw,false);
                return;
            }
            if(_worldAction!=WorldAction.Normal) { CloseWorldOrders(); return; }
            _ordersOpen=false;
            var pawn=_realm.Pawn(_worldPawn);
            var (hit,building,site,resource)=_worldView?.PickTargets(point) ?? (-1,-1,-1,-1);
            if (pawn!=null && pawn.Kind==WorldPawnKind.Army)
            {
                if(_attackMoveMode)
                {
                    _attackMoveMode=false;
                    AttackMoveWorldParty(raw);
                    return;
                }
                int enemyJob=_worldView?.PickEnemyMarch(point) ?? -1;
                if(enemyJob>=0)
                {
                    ChaseEnemyWorldParty(enemyJob);
                    return;
                }
                if(_worldView!=null && _worldView.PickEnemyBuilding(point,out int ep,out int eb))
                {
                    AttackEnemyBuilding(ep,eb);
                    return;
                }
                if(site>=0 && _realm.Cells[site].Owner!=_realm.Player &&
                    _worldView.InSight(site))
                {
                    AttackWorldSite(site);
                    return;
                }
            }
            if (hit>=0 && (pawn?.Kind!=WorldPawnKind.Army || _realm.Pawn(hit)?.Kind!=WorldPawnKind.Farmer)) { _worldHalf.Clear(); SelectWorldPawn(hit); return; }
            if (pawn!=null && pawn.Kind==WorldPawnKind.Army)
            {
                if (site>=0 && _realm.Cells[site].Owner!=_realm.Player) AttackWorldSite(site);
                else SendWorldParty(raw);
                return;
            }
            // A short tap on empty terrain dismisses management. Never
            // convert that same tap into a tree-clearing or gathering order.
            if((_worldBuilding>=0 || _worldSiteSelected) && pawn==null && building<0 && site<0)
            { EmpireClose();return; }
            if (resource>=0)
            {
                if(pawn?.Kind==WorldPawnKind.Farmer) { GatherResource(resource); return; }
                _notice="居民自动分工。先选农民，再点资源可指定采集目标";
                return;
            }
            if(building<0)
            {
                var task=_realm.Buildings.Find(b=>b.ClearDue>0 && (b.X-raw.x)*(b.X-raw.x)+(b.Y-raw.y)*(b.Y-raw.y)<1.5f);
                if(task!=null) building=task.Id;
            }
            if (building>=0)
            {
                _worldHalf.Clear();
                bool all=DoubleWorldTap(building,1);
                var selected=_realm.Buildings.Find(b=>b.Id==building);
                if(selected?.Kind=="base") WorldHome();
                _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
                if (selected!=null) foreach (var b in _realm.Buildings)
                    if (b.Id==building || (all && b.Kind==selected.Kind && (b.X-selected.X)*(b.X-selected.X)+(b.Y-selected.Y)*(b.Y-selected.Y)<=1600 &&
                        (_worldView?.BuildingVisible(b.Id)??false))) _worldSelectedBuildings.Add(b.Id);
                _worldBuilding=building; _worldPawn=_worldWorker=-1; _worldSiteSelected=false;
                MenuCue(all?"group":"select");
                return;
            }
            if(site>=0 && _realm.Cells[site].Owner==_realm.Player)
            {
                if(site==home.Id && !_realm.Local.Founded && !_realm.Buildings.Exists(b=>b.Kind=="base"))
                {
                    ChooseWorldBlueprint("base");
                    return;
                }
                _worldHalf.Clear();
                if(site==home.Id && _realm.Local.Founded) WorldHome();
                InspectLand(site); _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear();
                _worldPawn=_worldWorker=_worldBuilding=-1; _worldSiteSelected=true; _worldBuildOpen=false;
                SelectCue(); return;
            }
            if (pawn!=null)
            {
                if(site<0 && pawn.Kind==WorldPawnKind.Farmer && _realm.CanOpenLand && _cellSize>=4)
                {
                    int key=_worldView?.PickClearable(point) ?? -1;
                    if(key>=0) { ClearWithFarmer(pawn,key); return; }
                }
                if (site>=0 && pawn.Kind==WorldPawnKind.Army)
                {
                    AttackWorldSite(site);
                }
                else
                {
                    SendWorldParty(raw);
                }
                return;
            }
            if (site<0 && _realm.CanOpenLand && _cellSize>=4)
            {
                int key=_worldView?.PickClearable(point) ?? -1;
                if(key>=0)
                {
                    var helper=_realm.Pawns.Find(q=>q.Kind==WorldPawnKind.Farmer && q.Order==WorldPawnOrder.Idle)
                        ?? _realm.Pawns.Find(q=>q.Kind==WorldPawnKind.Farmer);
                    if(helper!=null) { ClearWithFarmer(helper,key); return; }
                }
            }
            if (site>=0)
            {
                _worldHalf.Clear();
                InspectLand(site); _worldSelectedPawns.Clear(); _worldSelectedBuildings.Clear(); _worldBuilding=-1; _worldSiteSelected=true;
                _notice=""; return;
            }
            ClearWorldSelection();
        }

        private static Vector2 FormationOffset(int kind,int index,int count)
        {
            int cols=kind==0?Math.Min(4,count):kind==2?1:kind==3?count:(int)Math.Ceiling(Math.Sqrt(count));
            int rows=(count+cols-1)/cols;
            var delta=new Vector2(index%cols-(cols-1)*.5f,index/cols-(rows-1)*.5f);
            if(kind==4||kind==5){
                float wing=((index+1)/2)*(index%2==0?1f:-1f);
                delta=new Vector2(wing,(kind==4?1:-1)*(Math.Abs(wing)-count*.125f));
            }
            if(kind==6){
                float angle=2*(float)Math.PI*index/count;
                delta=new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*(count/(2*(float)Math.PI)+.5f);
            }
            if(kind==7)delta*=1.8f;
            if(kind==8){
                cols=(count+1)/2;
                delta=new Vector2(index%cols-(cols-1)*.5f,index/cols-.5f);
            }
            return delta;
        }

        // Distances are in the same model units as WorldAtlasView.LocalScale.
        // Allow room for a horse or cart to turn without giving every other
        // rank in a mixed force the width of its largest member.
        private float MarchPitch(int index)
        {
            var pawn=index<_worldSelectedPawns.Count ? _realm.Pawn(_worldSelectedPawns[index]) : null;
            float span=pawn?.Troop switch { "cavalry"=>3.2f, "breaker"=>5.2f, _=>1.65f };
            return _realm.SiteRadius/8f*span;
        }

        private static void SpaceRanks(Vector2[] slots,float[] pitch,bool across)
        {
            float first=float.MaxValue;
            foreach(var slot in slots)first=Math.Min(first,across?slot.x:slot.y);
            // Non-circular patterns use consecutive rows and columns. Each
            // axis is packed by the widest footprint in that rank.
            var bands=new float[slots.Length];
            for(int i=0;i<slots.Length;i++)
            {
                int k=Mathf.RoundToInt((across?slots[i].x:slots[i].y)-first);
                bands[k]=Math.Max(bands[k],pitch[i]);
            }
            float cursor=0;
            for(int i=0;i<bands.Length;i++)
            {
                float span=bands[i];
                bands[i]=cursor+span*.5f;
                cursor+=span;
            }
            for(int i=0;i<slots.Length;i++)
            {
                int k=Mathf.RoundToInt((across?slots[i].x:slots[i].y)-first);
                if(across)slots[i].x=bands[k];
                else slots[i].y=bands[k];
            }
        }

        private Vector2[] WorldMoveTargets(Vector2 point,int count,bool pursuing=false,bool rally=false)
        {
            var slots=new Vector2[count];
            if(count==0)return slots;
            if(count>1)
            {
                int kind=_formationKind;
                var pitch=new float[count];
                float largest=0;
                for(int i=0;i<count;i++)
                {
                    slots[i]=FormationOffset(kind==7?1:kind,i,count);
                    // A direct pursuit must still converge on the marked
                    // column. Only free movement uses standing clearances.
                    pitch[i]=pursuing?1.8f*_realm.WorldUnit:MarchPitch(i);
                    if(kind==7)pitch[i]*=1.8f;
                    largest=Math.Max(largest,pitch[i]);
                }
                if(kind==6)
                {
                    for(int i=0;i<count;i++)slots[i]*=largest;
                }
                else
                {
                    SpaceRanks(slots,pitch,true);
                    SpaceRanks(slots,pitch,false);
                    if(kind==0||kind==1||kind==7||kind==8)
                    {
                        int cols=kind==0?Math.Min(4,count):kind==8?(count+1)/2:(int)Math.Ceiling(Math.Sqrt(count));
                        int tail=count%cols;
                        if(tail!=0)
                        {
                            float adjust=(slots[cols-1].x-slots[tail-1].x)*.5f;
                            for(int i=count-tail;i<count;i++)slots[i].x+=adjust;
                        }
                    }
                }
                if(kind>0)
                {
                    // Turn the assembled ranks once, after spacing mixed
                    // units. Their world destinations are the order data.
                    var bearing=new AtlasBearing(MapBearing.Degrees-_formationFacing,Vector2.zero);
                    for(int i=0;i<count;i++)
                    {
                        var s=slots[i];
                        slots[i]=new Vector2(bearing.Cos*s.x+bearing.Sin*s.y,bearing.Cos*s.y-bearing.Sin*s.x);
                    }
                }
            }

            // Translate a formation as a whole at the border. Clamping each
            // rank independently used to put several soldiers on one spot.
            float left=slots[0].x,right=left,top=slots[0].y,bottom=top;
            foreach(var slot in slots)
            {
                left=Math.Min(left,slot.x);right=Math.Max(right,slot.x);
                top=Math.Min(top,slot.y);bottom=Math.Max(bottom,slot.y);
            }
            float w=_realm.Width-.1f,h=_realm.WorldHeight-.1f;
            float fit=Math.Min(1,Math.Min(w/Math.Max(.1f,right-left),h/Math.Max(.1f,bottom-top)));
            float dx=(right-left)*fit,dy=(bottom-top)*fit;
            float x=Mathf.Clamp(point.x-dx*.5f,0,Math.Max(0,w-dx));
            float y=Mathf.Clamp(rally?point.y:point.y-dy*.5f,0,Math.Max(0,h-dy));
            for(int i=0;i<count;i++)
                slots[i]=new Vector2(x+(slots[i].x-left)*fit,y+(slots[i].y-top)*fit);
            return slots;
        }

        private string DispatchCount => _acceptedOrders.Count==_worldSelectedPawns.Count
            ? _acceptedOrders.Count.ToString() : $"{_acceptedOrders.Count}/{_worldSelectedPawns.Count}";

        private void PlayChargeAudio()
        {
            Soundscape.Fx("rush",.64f,0,"march");
            foreach(int id in _acceptedOrders)
                if(_realm.Pawn(id)?.Troop=="cavalry"){ Soundscape.Fx("neigh",.52f,0,"march"); break; }
            WorldAck("attack",_acceptedOrders);
        }

        private void AttackMoveWorldParty(Vector2 point)
        {
            SendWorldParty(point,attackMove:true);
            if(_acceptedOrders.Count>0)
            {
                PlayChargeAudio();
                _worldView?.PushRipple(point,new Color32(255,148,58,255));
                _notice="攻移 · 已派 "+DispatchCount+" 人推进，遇敌自动接战";
            }
        }

        private void ChaseEnemyWorldParty(int jobIndex)
        {
            if(jobIndex<0 || jobIndex>=_realm.Jobs.Count) return;
            var j=_realm.Jobs[jobIndex];
            _realm.FieldPosition(j,_realm.Time,out float ex,out float ey);
            var target=new Vector2(ex,ey);
            SendWorldParty(target,objective:FieldTarget.Column(j.Side,j.From,j.To));
            if(_acceptedOrders.Count>0)
            {
                PlayChargeAudio();
                _worldView?.PushRipple(target,new Color32(238,94,76,255));
                _notice=$"追击拦截 · 已派 {DispatchCount} 人追击 {_realm.Powers[j.Side].Name} 部队（{j.Number} 人）";
            }
        }

        private void AttackEnemyBuilding(int powerIdx,int buildingId)
        {
            if(powerIdx<0 || powerIdx>=_realm.Powers.Count) return;
            var foe=_realm.Powers[powerIdx];
            var b=foe.Town?.Find(q=>q.Id==buildingId && q.Ready && q.Health>0);
            if(b==null) return;
            _acceptedOrders.Clear();
            int count=_worldSelectedPawns.Count;
            for(int i=0;i<count;i++)
            {
                int id=_worldSelectedPawns[i];
                var p=_realm.Pawn(id);
                if(p==null || p.Kind!=WorldPawnKind.Army) continue;
                _realm.PawnPosition(p,_realm.Time,out float px,out float py);
                float dx=px-b.X, dy=py-b.Y, dist=Mathf.Sqrt(dx*dx+dy*dy);
                float stand=Mathf.Max(1.8f,RealmState.UnitSiegeRange(p.Troop)+RealmState.BuildingRadius(b.Kind)-0.7f);
                float ang=dist>0.1f?Mathf.Atan2(dy,dx):(i*0.9f);
                var goal=new Vector2(b.X+Mathf.Cos(ang)*stand,b.Y+Mathf.Sin(ang)*stand);
                if(!MoveWorldPawn(id,goal,objective:FieldTarget.Structure(powerIdx,buildingId)))continue;
                _acceptedOrders.Add(id);
            }
            if(_acceptedOrders.Count>0)
            {
                PlayChargeAudio();
                _worldView?.PushRipple(new Vector2(b.X,b.Y),new Color32(238,94,76,255));
                _notice=$"攻拆建筑 · 已派 {DispatchCount} 人攻击 {foe.Name} 的{RealmState.WorldBuildName(b.Kind)}";
            }
        }

        private void AttackWorldSite(int site)
        {
            if(!_worldView.InSight(site)){_notice="目标不在视野内";return;}
            _realm.FieldPoint(site,out float x,out float y);
            SendWorldParty(new Vector2(x,y),site);
            if(_acceptedOrders.Count>0)
                _notice="已派 "+_acceptedOrders.Count+" 人进攻"+_realm.Cells[site].Name+
                    (_acceptedOrders.Count<_worldSelectedPawns.Count?" · 部分士兵未出发":"");
        }

        private void SendWorldParty(Vector2 point,int site=-1,bool attackMove=false,FieldTarget objective=default)
        {
            _acceptedOrders.Clear();
            int count=_worldSelectedPawns.Count;
            var goals=site<0 ? WorldMoveTargets(point,count,objective.Kind!=FieldTarget.Type.None) : null;
            for(int i=0;i<count;i++)
            {
                int id=_worldSelectedPawns[i];
                if(!MoveWorldPawn(id,goals==null?point:goals[i],site,attackMove,objective))continue;
                _acceptedOrders.Add(id);
                var soldier=_realm.Pawn(id);
                if(soldier?.Kind==WorldPawnKind.Army && soldier.Formation!=_formationKind && count>1){
                    soldier.Formation=_formationKind;
                    _realm.ReportOrder("formation",id,_formationKind);
                }
            }
            // A charge has its own ripple and voice. Do not acknowledge it
            // once as an ordinary walk and again as a combat order.
            if(attackMove || objective.Kind!=FieldTarget.Type.None)return;
            if(_acceptedOrders.Count>0)
            {
                _worldView?.PushRipple(point,site<0?new Color32(78,224,168,255):new Color32(238,94,76,255));
                if(site<0 && count>1)
                    _notice=_acceptedOrders.Count==count ? $"已下令 {count} 人移动" :
                        $"已下令 {DispatchCount} 人移动 · {count-_acceptedOrders.Count} 人未出发";
            }
            WorldAck(site<0?"move":"attack",_acceptedOrders);
        }

        private bool MoveWorldPawn(int id,Vector2 target,int site=-1,bool attackMove=false,FieldTarget objective=default)
        {
            var p=_realm.Pawn(id);
            if (p==null) return false;
            _realm.CapitalApproach(ref target.x,ref target.y);
            var route=_worldView?.Route(p,target);
            if (route==null) { _notice="此处没有可通行路线，请避开水面、陡坡和建筑"; return false; }
            string error=_realm.MarchPawn(id,target.x,target.y,site,route,attackMove,objective);
            if(error=="") MarkWorldAssignment(p);
            _notice=error==""?"已下达移动命令":error;
            return error=="";
        }

        private void ClearWithFarmer(WorldPawn farmer,int key)
        {
            float x=RealmState.PropX(key),y=RealmState.PropY(key);
            _realm.PawnPosition(farmer,_realm.Time,out float sx,out float sy);
            float angle=Mathf.Atan2(sy-y,sx-x);
            float size=_realm.ObjectSize(key);
            float reach=size<0?Mathf.Min(2.3f,.8f-size*.6f):.85f;
            for(int i=0;i<8;i++)
            {
                float a=angle+(i%2==0?1:-1)*((i+1)/2)*(float)Math.PI/4;
                var at=new Vector2(x+reach*Mathf.Cos(a),y+reach*Mathf.Sin(a));
                if(_realm.ObstacleAt(at.x,at.y) || _realm.InCapitalFootprint(at.x,at.y)) continue;
                var route=_worldView?.Route(farmer,at);
                if(route==null) continue;
                string error=_realm.SendFarmerToClear(farmer.Id,key,route);
                _notice=error!=""?error:size==0?"农民前往除草":size>0?"农民前往伐木":"农民前往清石";
                if(error==""){WorldAck(size==0?"grass":size>0?"tree":"stone",new[]{farmer.Id});AutoSave();}
                else MenuCue("reject");
                return;
            }
            MenuCue("reject");
            _notice="农民无法到达，请先打通道路";
        }

        private void GatherResource(int resource)
        {
            var pawn=_realm.Pawn(_worldPawn);
            if (pawn==null || pawn.Kind!=WorldPawnKind.Farmer) { _notice="请先点选农民"; return; }
            string error="";
            _acceptedOrders.Clear();
            foreach (int id in _worldSelectedPawns)
            {
                var selected=_realm.Pawn(id);
                if (selected?.Kind==WorldPawnKind.Farmer)
                {
                    if (_realm.WorkerResource(selected.Worker)==resource && selected.Order==WorldPawnOrder.Gather) continue;
                    _realm.GatherTarget(selected.Worker,resource,out float gx,out float gy);
                    var target=new Vector2(gx,gy);
                    var route=_worldView?.Route(selected,target);
                    if (route==null) { error="农民找不到通往资源的路线"; continue; }
                    string issue=_realm.AssignWorker(selected.Worker,resource,route);
                    if (issue!="") error=issue;else _acceptedOrders.Add(id);
                }
            }
            if(_acceptedOrders.Count>0)WorldAck(resource==0?"grain":"coin",_acceptedOrders);
            else if(error!="")MenuCue("reject");
            _notice=error!="" ? error : "所选农民前往"+(resource==0?"采粮":"收钱")+" · 抵达后持续采集";
        }

        private void GatherRow(float x, float y, float width)
        {
            float part = (width - 10) / 3;
            for (int i = 0; i < 3; i++)
            {
                var f = _realm.Local;
                int left = _realm.GatherLeft(i);
                string title = i==0?"采粮 +40":"铜钱 +15";
                if (left <= 0) title = title.Substring(0, 2) + " · 已采尽";
                bool needed = i == 0 ? f.Food < RealmState.FoundFood : i == 1 ? f.Wood < RealmState.FoundWood :
                    f.Metal < RealmState.FoundIron;
                if (Btn(x + (part + 5) * i, y, part, 42, title, !f.Founded && needed, disabled: left <= 0))
                    GatherResource(i);
                Label(new Rect(x + (part + 5) * i, y + 42, part, 23),
                    "剩余 " + left * (i == 0 ? 40 : i == 1 ? 30 : 15), 13, Paper, TextAnchor.MiddleCenter);
            }
        }

        private void DrawWorldStart(float x, float y, float width)
        {
            var f = _realm.Local;
            if (_land != f.Capital && !_placingCapital)
            {
                var c = _realm.Cells[_land];
                Txt(x, y, width, 36, c.Known ? c.Name + " · " + (c.Visible && c.Capital ? "首府" : RealmState.SiteName(c.LastSite)) : "这片区域还未探索", 18);
                if (c.Known)
                {
                    Txt(x, y + 40, width, 28, (c.LastOwner < 0 ? "中立" : _realm.Powers[c.LastOwner].Name)
                        + "    驻军 " + c.LastGarrison + (c.Visible ? "" : "    上次侦察"), 16);
                    DrawSiteBenefits(c, x, y + 78, width);
                }
                Txt(x, y + 164, width, 34, "建城后可以招募军队、争夺据点。", 16);
                if (Btn(x, y + 209, width, 46, "返回出生地 · 采集建城", true)) WorldHome();
                return;
            }

            Txt(x, y, width, 30, $"出生空地    农民 {f.Workers}    斥候 {f.Scouts}", 18);
            Label(new Rect(x, y + 31, width, 27), "建城所需    " + (_realm.Empire?"免费":RealmState.FoundCost), 16, Gold, TextAnchor.MiddleLeft);
            GatherRow(x, y + 65, width);
            if (!_placingCapital)
            {
                bool enough = f.Food >= RealmState.FoundFood && f.Wood >= RealmState.FoundWood && f.Metal >= RealmState.FoundIron;
                if (Btn(x, y + 137, width, 36, _realm.Empire ? "空闲复工" : "自动采集")) AssignOpeningWorkers();
                Txt(x, y + 176, width, 26, _realm.FoundShortage(), 14);
                if (Btn(x, y + 207, width, 46, enough ? "建造主城 · 选择位置" : "预览主城位置", true)) BeginSettlement();
                Txt(x, y + 258, width, 28, "也可点选农民，单独安排采集。", 14);
                return;
            }

            int cx = (int)_candidate.x, cy = (int)_candidate.y;
            string reason = _realm.CanFound(cx, cy);
            bool allowed = string.IsNullOrEmpty(reason);
            Txt(x, y + 135, width, 28, $"城址  ({cx}, {cy})     {(_realm.FreePlacement ? "全图空地可建" : "可建半径 "+_realm.FoundRadius)}", 15);
            Label(new Rect(x, y + 163, width, 29), allowed ? "位置可用 · 确认后建城" : reason, 14,
                allowed ? ChibiTheme.Pine : ChibiTheme.Danger, TextAnchor.MiddleLeft);
            float part = (width - 15) / 4;
            for (int i = 0; i < 4; i++)
            {
                string direction = i == 0 ? "向西" : i == 1 ? "向东" : i == 2 ? "向北" : "向南";
                if (!Btn(x + (part + 5) * i, y + 198, part, 40, direction)) continue;
                _candidate += new Vector2(i == 0 ? -1 : i == 1 ? 1 : 0, i == 2 ? -1 : i == 3 ? 1 : 0);
                _notice = "";
            }
            if (Btn(x, y + 247, width * .31f, 47, "取消"))
            {
                _notice = "";
                WorldHome();
                _worldWorker = -1;
            }
            if (Btn(x + width * .31f + 6, y + 247, width * .69f - 6, 47, "确认建城", active: true, disabled: !allowed))
            {
                ConfirmSettlement();
            }
        }

        bool _repeatBuild;
        private void ConfirmSettlement()
        {
            if (!_placingCapital) return;
            string error=_realm.PlaceWorldBuilding(_worldBlueprint,(int)_candidate.x,(int)_candidate.y,_buildFacing);
            if (error!="") { MenuCue("reject");_notice=error; return; }
            _placingCapital=_repeatBuild&&_worldBlueprint!="base";
            CancelAtlasInput();
            _notice=RealmState.IsClearing(_worldBlueprint)?"已开始开垦":RealmState.WorldBuildName(_worldBlueprint)+"已开始自动建设";
            AutoSave();
        }

        private void AssignOpeningWorkers()
        {
            if (_realm.Empire)
            {
                int sent = _realm.EmployIdle();
                _notice = sent > 0 ? $"已派出 {sent} 人采集" : "没有空闲农民或可达资源";
                return;
            }
            bool assigned = false;
            for (int i = 0; i < Math.Min(4, _realm.Local.Workers); i++)
            {
                int resource = i % 3;
                if (_realm.GatherLeft(resource) <= 0) continue;
                string error = _realm.AssignWorker(i, resource);
                if (error != "") { _notice = error; return; }
                assigned = true;
            }
            _notice = assigned ? "已开始采集 · 点选农民可指定目标" : "出生地资源已采尽，请争夺周边资源据点";
        }

        private void DrawWorldHeader(float x, float y, float width)
        {
            var f = _realm.Local;
            long t = _realm.CalendarSeconds;
            int alive = 0;
            foreach (var p in _realm.Powers) if (p.Active) alive++;
            Label(new Rect(x, y, width, 23),
                $"{RealmState.WorldNames[_realm.WorldIndex]}   {f.Name}   第 {t / 86400 + 1} 日 {t / 3600 % 24:00}:{t / 60 % 60:00}   势力 {alive} / {Math.Max(_realm.FoundingLimit,_realm.Powers.Count)}",
                16, Gold, TextAnchor.MiddleLeft);
            Txt(x, y + 23, width, 23,
                $"粮食 {f.Food}    铜钱 {f.Coins}", 15);
        }

        private void DrawSiteBenefits(Province c, float x, float y, float width)
        {
            if (!c.Known) return;
            if (!c.Visible)
            {
                Txt(x, y, width, 28, "上次侦察结果，派兵接近可获得最新情报。", 14);
                return;
            }
            if (c.Capital || (c.Owner >= 0 && !_realm.Powers[c.Owner].Founded && _realm.Powers[c.Owner].Capital == c.Id))
            {
                Txt(x, y, width, 28, "出生地和首府受保护，可争夺周边据点。", 14);
                return;
            }
            if (c.Site == WorldSite.Clearing)
            {
                Txt(x, y, width, 28, "空地无首夺奖励。", 14);
                return;
            }
            string reward = c.Looted ? "本处首夺奖励已领取" : "首夺    " + CompactStock(_realm.CampaignReward(c.Site));
            Label(new Rect(x, y, width, 25), reward, 14, Gold, TextAnchor.MiddleLeft);
            Txt(x, y + 26, width, 25, _realm.Stewardship?_realm.SiteProspect(c):WorldIncome(c), 14);
        }

        private static string CompactStock(string stock) => stock.Replace(" · ", " ").Replace("粮 ", "粮")
            .Replace("木 ", "木").Replace("铁 ", "铁").Replace("战马 ", "马").Replace("铜钱 ", "钱").Replace("图纸 ", "图");

        private static string WorldIncome(Province c)
        {
            if (c.Capital) return "继续采集或调兵，攻占邻近据点可获取资源";
            if (c.Site == WorldSite.Mine)
                return c.Harvest >= RealmState.MineLimit ? "铁矿已采尽" :
                    $"每五分钟铁 +6，剩余 {RealmState.MineLimit - c.Harvest} 轮";
            return RealmState.SiteIncome(c.Site);
        }

        private string ProjectLabel(string label, string kind, string legacy)
        {
            if (!_realm.Sandbox) return label + "  ·  " + (kind=="raise" ? _realm.BuildCostText(_realm.Player,kind) : legacy);
            string cost = _realm.BuildCostText(_realm.Player, kind);
            return label + "  " + CompactStock(cost);
        }

        private void DrawWorldPowers(float x, float y, float width)
        {
            // Keep the list usable when dozens of new factions have joined.
            int total = 0;
            for (int i = 0; i < _realm.Powers.Count; i++)
                if (i != _realm.Player && _realm.Powers[i].Active) total++;
            const int pageSize = 10;
            int pages = Math.Max(1, (total + pageSize - 1) / pageSize);
            _powerPage = Mathf.Clamp(_powerPage, 0, pages - 1);
            Txt(x, y, width, 32, $"其他势力  {total}      第 {_powerPage + 1} / {pages} 页", 16);
            int n = 0;
            for (int i = 0; i < _realm.Powers.Count; i++)
            {
                var power = _realm.Powers[i];
                if (!power.Active || i == _realm.Player) continue;
                int slot = n++ - _powerPage * pageSize;
                if (slot < 0 || slot >= pageSize) continue;
                float col = (width - 6) * .5f;
                string label = power.Name + " · " + RealmState.PersonalityName(power.Personality);
                if (!Btn(x + slot % 2 * (col + 6), y + 35 + slot / 2 * 45, col, 41, label, selected: i == _otherSide)) continue;
                _otherSide = i;
                _pickPower = false;
                _declareAgainst = -1;
                return;
            }
            float step = (width - 12) / 3;
            if (Btn(x, y + 265, step, 42, "上一页")) _powerPage = (_powerPage + pages - 1) % pages;
            if (Btn(x + step + 6, y + 265, step, 42, "下一页")) _powerPage = (_powerPage + 1) % pages;
            if (Btn(x + 2 * (step + 6), y + 265, step, 42, "返回")) _pickPower = false;
        }
    }
}
