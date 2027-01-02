using System;
using UnityEngine;
using Zhulu.Simulation;
#if ENABLE_INPUT_SYSTEM
using WorldTouch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using WorldPhase = UnityEngine.InputSystem.TouchPhase;
#else
using WorldPhase = UnityEngine.TouchPhase;
#endif

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private enum RealmTab { Land, Relations, Council, News }
        private RealmTab _tab;
        private RealmState _viewingRealm;
        private int _land, _originLand, _troopCount, _otherSide, _newsPage;
        private bool _choosingTarget, _historyTab, _showGoals;
        private int _declareAgainst = -1;
        private Vector2 _atlasCenter, _pointerStart, _initialCenter;
        private bool _grabbed, _moving;
        private float _cellSize = 85f;
        private static readonly Color MapInk = new Color32(68, 44, 34, 252);
        private static readonly Color MapEdge = new Color32(219, 185, 118, 255);
        private static readonly Color Unknown = new Color32(42, 65, 69, 255);
        private static readonly string[] Landforms = { "河谷", "山脊", "河网", "高原", "绿洲", "群岛", "林地", "海湾", "洛阳", "长坂坡", "官渡", "祁山" };
        private static readonly Color[] RegionPalette =
        {
            new Color32(105, 75, 68, 255), new Color32(58, 84, 118, 255), new Color32(92, 81, 109, 255),
            new Color32(121, 99, 60, 255), new Color32(100, 70, 86, 255), new Color32(71, 92, 108, 255)
        };

        private Vector2 AtlasPos(int at) => _realm.Sandbox ? WorldPoint(_realm.Cells[at]) :
            new Vector2(at % _realm.Width + .5f, at / _realm.Width + .5f);

        private void InspectLand(int at)
        {
            _placingCapital = _pickPower = false;
            _land = at;
            _tab = RealmTab.Land;
            var cell = _realm.Cells[at];
            if (!_choosingTarget && cell.Visible && cell.Owner == _realm.Player)
            {
                _originLand = at;
                _troopCount = Math.Max(1, cell.Garrison / 2);
            }
            else if (cell.Known && cell.LastOwner >= 0 && cell.LastOwner != _realm.Player)
                _otherSide = cell.LastOwner;
            _choosingTarget = false;
        }

        private void ZoomAtlas(float factor, Vector2 offset)
        {
            float next = _realm.Sandbox ? Mathf.Clamp(_cellSize * factor, WorldFit, MaxWorldScale)
                : Mathf.Clamp(_cellSize * factor, 24, 160);
            if (_realm.Sandbox && !StrategicView && next < WorldAtlasView.OverviewScale)
                RememberWorldView();
            _atlasCenter += _realm.Sandbox
                ? AtlasBearing.Units(offset,_cellSize)-AtlasBearing.Units(offset,next)
                : offset*(1f/_cellSize-1f/next);
            _cellSize = next;
            if (_realm.Sandbox && AtWorldOverview) FitWorld();
        }

        // The preview is the only movable target. Buildings never enter this state.
        private bool _dragPreview, _dragRotate;
        private Vector2 _previewAnchor;
        private void BeginAtlasDrag(Rect viewport,Vector2 p)
        {
            BeginTrace(p);
            _pointerStart=p;
            _initialCenter=_atlasCenter;
            _moving=false;
            _dragPreview=false;
            _dragRotate=false;
            if(_economyDetail || _worldBuildOpen)return;
            if (_realm.Sandbox && !StrategicView && _worldView!=null &&
                (_placingCapital || _detailStep==DetailStep.Facing) &&
                _worldView.HitRotationHandle(p-viewport.position))
            {
                _dragRotate=true;
                return;
            }
            if (!_placingCapital || !_realm.Sandbox || StrategicView || _worldView==null) return;
            var point=_atlasCenter+AtlasBearing.Units(p-viewport.center,_cellSize);
            _previewAnchor=_worldView.PreviewFoot(_candidate);
            _dragPreview=_worldView.HitPreview(point,_candidate,_cellSize);
        }

        private void ContinueAtlasDrag(Rect viewport,Vector2 p,bool touchReleased=false)
        {
            if(TraceDrag(p,touchReleased))return;
            // A finger can drift while lifting. Keep mouse and blueprint dragging precise.
            float slop=_realm.Sandbox && _atlasFinger>=0 && !_dragPreview && !_dragRotate ? 14f : 6f;
            if ((p-_pointerStart).sqrMagnitude>slop*slop) _moving=true;
            if (!_moving) return;
            if (_dragRotate && _worldView!=null)
            {
                int deg=_worldView.DragRotationDegrees(p-viewport.position);
                if(_detailStep==DetailStep.Facing) _facingPreview=deg;
                else { _buildFacing=deg; _buildRotating=true; }
                return;
            }
            if (!_dragPreview)
            {
                _atlasCenter=_initialCenter-(_realm.Sandbox ? AtlasBearing.Units(p-_pointerStart,_cellSize) : (p-_pointerStart)/_cellSize);
                return;
            }
            if (!_placingCapital || !AtlasAccepts(viewport,p) || _worldView==null) return;
            // Retain the grab offset even when the roof is dragged over a slope.
            var raw=_worldView.GroundPoint(_previewAnchor+AtlasBearing.Units(p-_pointerStart,_cellSize));
            SetPreviewCell(raw);
        }

        private void SetPreviewCell(Vector2 raw)
        {
            _candidate=new Vector2(Mathf.Clamp(Mathf.RoundToInt(raw.x),0,_realm.Width-1),
                Mathf.Clamp(Mathf.RoundToInt(raw.y),0,_realm.WorldHeight-1));
            _notice="";
        }

        private bool _atlasPinch;
        private bool _atlasUiGesture;
        private int _atlasFinger = -1;
        private float _atlasDistance;
        private Vector2 _atlasMid, _twistAxis;
        private bool _twisting, _rightDrag;
        private int _twistFinger;

        // A point under the fingers retains its ground position during a
        // simultaneous pan, twist and zoom. The simulation stays north-up.
        private void TurnAtlas(float degrees,Vector2 offset)
        {
            if(!_realm.Sandbox || _worldView==null || degrees==0) return;
            bool fit=AtWorldOverview;
            var old=MapBearing;
            var next=new AtlasBearing(old.Degrees+degrees,new Vector2(_realm.Width*.5f,_realm.WorldHeight*.5f));
            Vector2 Reproject(Vector2 point)
            {
                var ground=_worldView.GroundPoint(point);
                return point+(next.Forward(ground)-old.Forward(ground));
            }
            var finger=AtlasBearing.Units(offset,_cellSize);
            var projected=_atlasCenter+finger;
            var flat=old.Inverse(projected);
            bool outside=flat.x<0 || flat.x>_realm.Width || flat.y<0 || flat.y>_realm.WorldHeight;
            if(!fit) _atlasCenter=(outside ? next.Forward(flat) : Reproject(projected))-finger;
            if(_returnScale>0) _returnFocus=Reproject(_returnFocus);
            if(_peekScale>0) _peekFocus=Reproject(_peekFocus);
            _worldView.Bearing=next;
            if(fit) FitWorld();
        }

        private void TwistAtlas(int id,Vector2 axis,Vector2 offset)
        {
            if(_atlasDistance<=0 || _twistFinger!=id)
            {
                _twistAxis=axis;
                _twistFinger=id;
                _twisting=false;
                return;
            }
            float cross=_twistAxis.x*axis.y-_twistAxis.y*axis.x;
            float dot=_twistAxis.x*axis.x+_twistAxis.y*axis.y;
            float delta=(float)(Math.Atan2(cross,dot)*180/Math.PI);
            if(!_twisting && Math.Abs(delta)<2.5f) return;
            _twisting=true;
            _twistAxis=axis;
            TurnAtlas(delta,offset);
        }

        private void CancelAtlasInput()
        {
            DropGesture();
            _rightDrag = _twisting = _dragPreview = _dragRotate = _grabbed = _moving = _atlasPinch = _atlasUiGesture = false;
            _atlasFinger = -1;
            _atlasDistance = 0;
        }

        private void SelectAtlasPosition(Rect viewport, Vector2 p)
        {
            if(_realm.Sandbox && _economyDetail)
            {
                _economyDetail=false;
                CancelAtlasInput();
                return;
            }
            if(_realm.Sandbox && _worldBuildOpen)
            {
                OpenWorldBuild();
                MenuCue("close");
                return;
            }
            Vector2 cell = _atlasCenter + (_realm.Sandbox ? AtlasBearing.Units(p-viewport.center,_cellSize) : (p-viewport.center)/_cellSize);
            if (_realm.Sandbox)
            {
                // Round-trip error through IMGUI can put an exact corner a
                // fraction of a cell outside the map on ultra-wide displays.
                const float epsilon = .002f;
                var ground=MapBearing.Inverse(cell);
                if(ground.x < -epsilon || ground.x>_realm.Width+epsilon ||
                   ground.y < -epsilon || ground.y>_realm.WorldHeight+epsilon)
                {
                    // Raised terrain can project past any of the four edges.
                    if(_worldView==null) return;
                    var foot=_worldView.PreviewFoot(_worldView.GroundPoint(cell));
                    if((foot-cell).sqrMagnitude>.04f) return;
                }
                if (_realm.WatchWorld && _watchClean) { _watchClean=false; return; }
                if(InspectTerritory(cell))return;
                if (StrategicView) FocusWorldPoint(cell);
                else SelectWorldPosition(cell);
                return;
            }
            int x = Mathf.FloorToInt(cell.x), y = Mathf.FloorToInt(cell.y);
            int at = y * _realm.Width + x;
            if (x >= 0 && x < _realm.Width && y >= 0 && at < _realm.Cells.Count) InspectLand(at);
        }

        private void ClampAtlas()
        {
            if (_realm.Sandbox)
            {
                if (_cellSize < WorldFit) FitWorld();
                _cellSize = Mathf.Min(_cellSize, MaxWorldScale);
                // Clamp the point under the usable midpoint, not the viewport
                // edges. This keeps all four corners reachable on any display.
                var point=MapBearing.Inverse(WorldFocus);
                var bounded=new Vector2(Mathf.Clamp(point.x,0,_realm.Width),Mathf.Clamp(point.y,0,_realm.WorldHeight));
                if((point-bounded).sqrMagnitude>.000001f)
                {
                    var boundary=MapBearing.Forward(bounded);
                    var foot=_worldView?.PreviewFoot(bounded) ?? boundary;
                    WorldFocus=new Vector2(boundary.x,Mathf.Clamp(WorldFocus.y,Mathf.Min(foot.y,boundary.y),
                        Mathf.Max(foot.y,boundary.y)));
                }
                return;
            }
            _atlasCenter.x = Mathf.Clamp(_atlasCenter.x, .5f, _realm.Width - .5f);
            _atlasCenter.y = Mathf.Clamp(_atlasCenter.y, .5f, _realm.Cells.Count / _realm.Width - .5f);
        }

        private static Vector2 AtlasPointer(Vector2 screen)
        {
            return GUI.matrix.inverse.MultiplyPoint3x4(new Vector3(screen.x, Screen.height - screen.y, 0));
        }

        // Only the Android PR probe implements this. No logging in player builds.
        partial void ObserveAtlasTouch(string phase,int id,int count,Vector2 point);

        // Read real contacts once on repaint. Ignore the synthetic mouse events
        // during a pinch so the last finger cannot issue a district selection.
        private bool AtlasTouch(Rect viewport)
        {
#if ENABLE_INPUT_SYSTEM
            var touches = WorldTouch.activeTouches;
            int count = touches.Count;
            Vector2 At(int i) => AtlasPointer(touches[i].screenPosition);
            int id = count > 0 ? touches[0].touchId : -1;
            WorldPhase phase = count > 0 ? touches[0].phase : WorldPhase.Canceled;
#elif ENABLE_LEGACY_INPUT_MANAGER
            int count = Input.touchCount;
            Vector2 At(int i) => AtlasPointer(Input.GetTouch(i).position);
            int id = count > 0 ? Input.GetTouch(0).fingerId : -1;
            WorldPhase phase = count > 0 ? Input.GetTouch(0).phase : WorldPhase.Canceled;
#else
            int count = 0, id = -1;
            Vector2 At(int i) => default;
            WorldPhase phase = WorldPhase.Canceled;
#endif
            if (count == 0)
            {
                _atlasFinger = -1;
                _atlasPinch = false;
                _atlasUiGesture = false;
                _atlasDistance = 0;
                return false;
            }
            if (Event.current.type != EventType.Repaint) return true;
            _rightDrag = _grabbed = false;
            Vector2 p = At(0);
            ObserveAtlasTouch(phase.ToString(),id,count,p);
            if (phase == WorldPhase.Began && !AtlasAccepts(viewport,p,true)) _atlasUiGesture = true;
            if (count >= 2 && (!AtlasAccepts(viewport,p,true) || !AtlasAccepts(viewport,At(1),true))) _atlasUiGesture = true;
            if(count>=2 || phase==WorldPhase.Canceled)DropGesture();
            if(_atlasUiGesture)
            {
                // A button may already have armed Box, Path or Patrol before
                // this repaint sees its release. Only cancel a live stroke.
                if(_wheel || _stroke.Count!=0)DropGesture();
                _atlasFinger=-1;
                if(count==1 && (phase==WorldPhase.Ended || phase==WorldPhase.Canceled))
                {
                    _atlasUiGesture=_atlasPinch=false;
                    _atlasDistance=0;
                }
                return true;
            }
            if (count >= 2 || _atlasPinch)
            {
                _dragPreview=false;
                _atlasPinch = true;
                if (count != 2) { _atlasDistance = 0; return true; }
                Vector2 b = At(1);
                float distance = Vector2.Distance(p, b);
                var mid = (p + b) * .5f;
                if (!AtlasAccepts(viewport,p,true) || !AtlasAccepts(viewport,b,true) || distance < 14)
                {
                    _atlasDistance = 0;
                    return true;
                }
                if(_realm.Sandbox) TwistAtlas(id,b-p,_atlasMid-viewport.center);
                if (_atlasDistance > 0)
                {
                    ZoomAtlas(distance / _atlasDistance, _atlasMid - viewport.center);
                    if (!_realm.Sandbox || !AtWorldOverview)
                        _atlasCenter -= _realm.Sandbox ? AtlasBearing.Units(mid-_atlasMid,_cellSize) : (mid-_atlasMid)/_cellSize;
                }
                _atlasMid = mid;
                _atlasDistance = distance;
            }
            else if (phase == WorldPhase.Began && AtlasAccepts(viewport,p,true))
            {
                BeginAtlasDrag(viewport,p);
                _atlasFinger = id;
                _moving = false;
            }
            else if (id == _atlasFinger && phase != WorldPhase.Canceled)
            {
                ContinueAtlasDrag(viewport,p,phase==WorldPhase.Ended);
                if (phase==WorldPhase.Ended)
                {
                    FinishTrace(viewport);
                    if (!_moving && !_dragPreview && !_dragRotate && AtlasAccepts(viewport,p,true))
                        SelectAtlasPosition(viewport,_realm.Sandbox && !_placingCapital ? _pointerStart : p);
                    _dragPreview=false;
                    _dragRotate=false;
                    _atlasFinger=-1;
                }
            }
            ClampAtlas();
            return true;
        }

        private void AtlasInput(Rect viewport)
        {
            var ev = Event.current;
            // A drag that began on an IMGUI control belongs to that control up to release,
            // even when its last synthetic mouse event is now over the map.
            if (ev.isMouse && GUIUtility.hotControl != 0) return;
            if (AtlasTouch(viewport))
            {
                if (ev.isMouse && AtlasAccepts(viewport,ev.mousePosition,true)) ev.Use();
                return;
            }
            Vector2 p = ev.mousePosition;
            bool rotate=ev.button==1;
#if UNITY_STANDALONE_OSX
            // The secondary mouse button and Option-drag share one pivot.
            // Retain ownership if Option is released before the mouse button.
            rotate|=_rightDrag || (ev.button==0 && ev.alt && ev.type==EventType.MouseDown);
            if(!rotate)DesktopDrag(ev,p);
#endif
            if (_realm.Sandbox && rotate && ev.isMouse)
            {
                if(ev.type==EventType.MouseDown && AtlasAccepts(viewport,p,true))
                {
                    _rightDrag=true;
                    _pointerStart=p;
                    _grabbed=_dragPreview=false;
                }
                if(_rightDrag)
                {
                    if(ev.type==EventType.MouseDrag)
                    {
                        TurnAtlas((p.x-_pointerStart.x)*.35f,_worldFrame.center-viewport.center);
                        _pointerStart=p;
                        ClampAtlas();
                    }
                    if(ev.type==EventType.MouseUp) _rightDrag=false;
                    ev.Use();
                    return;
                }
            }
            if (ev.type == EventType.ScrollWheel && AtlasAccepts(viewport,p,true))
            {
#if UNITY_STANDALONE_OSX
                DesktopScroll(ev,p-viewport.center);
#else
                if (ev.delta.y != 0)
                    ZoomAtlas(ev.delta.y > 0 ? .8f : 1.25f, p - viewport.center);
#endif
                // If a wheel event arrives while dragging, subsequent deltas
                // must start at the new camera transform.
                if (_grabbed && !_dragPreview)
                {
                    ClampAtlas();
                    _initialCenter = _atlasCenter;
                    _pointerStart = p;
                    _moving = true;
                }
                ev.Use();
            }
            if (ev.type == EventType.MouseDown && ev.button == 0 && AtlasAccepts(viewport,p,true))
            {
                BeginAtlasDrag(viewport,p);
                _grabbed = true;
                _moving = false;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && _grabbed)
            {
                ContinueAtlasDrag(viewport,p);
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && _grabbed)
            {
                _grabbed = false;
#if UNITY_STANDALONE_OSX
                ContinueAtlasDrag(viewport,p,true);
#else
                ContinueAtlasDrag(viewport,p);
#endif
                FinishTrace(viewport);
                bool grabbedPreview=_dragPreview || _dragRotate;
                _dragPreview=false;
                _dragRotate=false;
                if (!_moving && !grabbedPreview && AtlasAccepts(viewport,p,true))
                {
                    SelectAtlasPosition(viewport, p);
                }
                ev.Use();
            }
            ClampAtlas();
        }

        private void MapFrame(Rect r, Color color, float size)
        {
            Box(r.x, r.y, r.width, size, color);
            Box(r.x, r.yMax - size, r.width, size, color);
            Box(r.x, r.y, size, r.height, color);
            Box(r.xMax - size, r.y, size, r.height, color);
        }

        private void DrawAtlas(Rect viewport)
        {
            if(_planning||!(_realm.Sandbox && Paused && !_realm.WatchWorld)) AtlasInput(viewport);
            if (Event.current.type != EventType.Repaint) return;
            Box(viewport.x, viewport.y, viewport.width, viewport.height, MapInk);
            if (_realm.Sandbox)
            {
                _worldView ??= new WorldAtlasView(_realm, Catalog);
                _worldView.HideWatchLabels=_watchClean;
                _worldView.ShowBuildingNames=_buildingNames;
                _worldView.BuildFacing=_buildFacing;
                _worldView.ShowRotationGuide=_placingCapital&&(_buildRotating||_buildFacing!=0);
                _worldView.PreviewFacing=_detailStep==DetailStep.Facing&&_panelId==_worldBuilding?_facingPreview:-1;
                _worldView.SetSelections(_worldSelectedPawns,_worldSelectedBuildings,_selectedAssault,_planning);
                _worldView.Draw(viewport, _atlasCenter, _cellSize, _land, _originLand, _placingCapital && !StrategicView, _candidate, _worldPawn, _realm.Time+_accumulator, _worldBlueprint);
                if(!_realm.WatchWorld)PaintTrace(viewport);
                return;
            }
            GUI.BeginGroup(viewport);
            try
            {
                Vector2 middle = viewport.size * .5f;
                foreach (var c in _realm.Cells)
                {
                    var at = middle + (AtlasPos(c.Id) - _atlasCenter) * _cellSize;
                    float s = _cellSize - 2;
                    var r = new Rect(at.x - s / 2, at.y - s / 2, s, s);
                    if (r.x > viewport.width || r.y > viewport.height || r.xMax < 0 || r.yMax < 0) continue;
                    int owner = c.Known ? c.LastOwner : -1;
                    Color tint = owner < 0 ? new Color32(62, 78, 76, 255) :
                        owner == _realm.Player ? new Color32(30, 102, 92, 255) : RegionPalette[owner % RegionPalette.Length];
                    if (!c.Visible) tint = c.Known ? Color.Lerp(tint, Unknown, .56f) : Unknown;
                    Box(r.x, r.y, r.width, r.height, tint);
                    if (c.Known && s>=45 && MapArt!=null)
                    {
                        Landscape(Inset(r,2),(int)c.Terrain);
                        Box(r.x+2,r.y+2,s-4,s-4,new Color(tint.r,tint.g,tint.b,c.Visible ? .16f : .8f));
                        float footer = s>=91 ? 41 : s>=64 ? 34 : 20;
                        Box(r.x+2,r.yMax-footer-2,s-4,footer,new Color(tint.r*.63f,tint.g*.63f,tint.b*.63f,.94f));
                    }
                    if (c.Id == _land) MapFrame(r, MapEdge, 2);
                    else if (c.Id == _originLand) MapFrame(r, new Color32(101, 222, 179, 255), 1);
                    if (c.Id == _realm.Topic) Box(r.x + 3, r.y + 3, s - 6, 3, MapEdge);
                if (c.Visible && c.CrisisUntil > _realm.Time)
                {
                    Box(r.x+2,r.y+2,21,21,new Color32(155,50,29,255));
                    Txt(r.x+2,r.y+2,21,21,"灾",13);
                }
                    if (!c.Known)
                    {
                        if (s > 54) Txt(r.x, at.y - 12, s, 24, c.Id == _realm.Topic ? "议题" : "雾", 13);
                        continue;
                    }
                    if (s >= 64)
                    {
                        string name = c.Name.Length * 12 > s - 4 ? c.Name.Substring(0, 3) : c.Name;
                        float top=r.yMax-(s>=91 ? 43 : 36);
                        Label(new Rect(r.x+2,top,s-4,18),name,13,Paper,TextAnchor.MiddleCenter);
                        string army=(c.Visible ? "" : "旧 ") + c.LastGarrison + " 队";
                        if(s>=91) army+=" "+RealmState.Goods[c.Good]+(c.LastRoad ? "·路" : "");
                        Label(new Rect(r.x+2,top+17,s-4,s>=91 ? 22:17),army,12,Gold,TextAnchor.MiddleCenter);
                    }
                    else Label(new Rect(r.x,r.yMax-22,s,20),c.LastGarrison.ToString(),12,Paper,TextAnchor.MiddleCenter);
                }
                foreach (var job in _realm.Jobs)
                {
                    if (job.Side != _realm.Player || job.Kind != "move") continue;
                    var pos = middle + (AtlasPos(job.At) - _atlasCenter) * _cellSize;
                    var next = AtlasPos(job.Next) - AtlasPos(job.At);
                    pos += next * (_cellSize * .36f);
                    Box(pos.x - 4, pos.y - 4, 8, 8, Color.white);
                }
            }
            finally { GUI.EndGroup(); }
        }

        private static string Remaining(long seconds)
        {
            if (seconds <= 0) return "未签";
            if (seconds < 60) return seconds + "秒";
            return seconds < 3600 ? (seconds + 59) / 60 + "分" : $"{seconds / 3600}时{seconds / 60 % 60}分";
        }

        private void Result(string error, string success)
        {
            _notice = string.IsNullOrEmpty(error) ? (Paused ? "已排队，继续时按顺序执行" : success) : error;
        }

        private void DrawDistrict(float x, float y, float width)
        {
            if (_realm.Sandbox && !_realm.Local.Founded) { DrawWorldStart(x, y, width); return; }
            var c = _realm.Cells[_land];
            var origin = _realm.Cells[_originLand];
            long now = _realm.Time;
            int ruler = c.Known ? c.LastOwner : -1;
            bool own = c.Visible && ruler == _realm.Player;
            string owner = ruler < 0 ? "中立" : _realm.Powers[ruler].Name;
            string title = c.Known ? $"{c.Name}   ·   {owner}   ·   驻军 {c.LastGarrison}" : $"第 {c.Id + 1} 区   ·   尚未探索";
            Txt(x, y, width, 28, title, 17);
            string info = c.Known ? $"{Landforms[(int)c.Terrain]}   {RealmState.Goods[c.Good]} {c.LastLevel}级" +
                (c.LastRoad ? "   道路" : "") + (!c.Visible ? "   旧报 " + Remaining(Math.Max(1, now - c.Seen)) + "前" : "")
                : "派遣部队探索，抵达前可能遇阻";
            if (_realm.Sandbox && c.Known)
            {
                info = c.Visible && c.Capital ? "首府" : RealmState.SiteName(c.LastSite);
                if (c.Visible && c.Owner == _realm.Player)
                    info += $"    {c.Level}级    民心 {c.Loyalty}" + (c.Loyalty < 30 ? " · 动荡" : "");
                if (c.LastRoad) info += "    已修路";
                if (!c.Visible) info += "    旧报 " + Remaining(Math.Max(1, now - c.Seen)) + "前";
            }
            bool crisis = c.Visible && c.CrisisUntil > now;
            if (crisis) info = Landforms[(int)c.Terrain] + " · " + RealmState.CrisisNames[c.Crisis] +
                (c.Crisis==1 ? " 减半产粮" : c.Crisis==2 ? " 通行延缓" : " 减半产铁") + " · " + Remaining(c.CrisisUntil-now);
            Txt(x, y + 29, width, 26, info, 14);
            float col = (width - 6) / 2;
            if (own && _land == _originLand)
            {
                var job = _realm.Jobs.Find(j => j.Side == _realm.Player && j.To == _land && j.Kind != "move" && j.Kind != "aid");
                Txt(x, y + 56, width, 27, job == null ?
                    (_realm.Sandbox ? WorldIncome(c) : "工程费用  ·  物资 / 金属") :
                    (_realm.Sandbox && job.Kind == "mine" ? "改良生产" : JobLabel(job.Kind)) + "  ·  剩余 " + Remaining(job.Due - now), 14);
                if (Btn(x, y + 87, col, 43, ProjectLabel("征募 +2", "raise", "30 / 5"))) Result(_realm.Build(_land, "raise"), "征募已排期");
                if (Btn(x + col + 6, y + 87, col, 43, ProjectLabel("修路", "road", "60 / 20"))) Result(_realm.Build(_land, "road"), "开始修路");
                if (Btn(x, y + 135, col, 43, ProjectLabel(_realm.Sandbox ? "改良" : "矿场", "mine", "80 / 30"))) Result(_realm.Build(_land, "mine"), _realm.Sandbox ? "开始改良生产" : "矿场升级中");
                if (Btn(x + col + 6, y + 135, col, 43,
                    crisis ? ProjectLabel("赈灾", "relief", "40 / 5") : ProjectLabel("共建", "project", "60 / 15")))
                    Result(_realm.Build(_land, crisis ? "relief" : "project"), crisis ? "已派出赈灾队" : "参加本期共建");
                if (Btn(x, y + 186, width, 46, _choosingTarget ? "请点地图选择目的地 · 取消" : "调动驻军", true))
                    _choosingTarget = !_choosingTarget;
                if (_realm.Sandbox && _realm.Local.Capital == c.Id)
                    GatherRow(x, y + 240, width);
                else Txt(x, y + 237, width, 24, "选择目的地，部队抵达后在大地图交战", 13);
                return;
            }
            int max = Math.Max(0, origin.Garrison - 1);
            _troopCount = Mathf.Clamp(_troopCount, max > 0 ? 1 : 0, max);
            Txt(x, y + 58, width, 27, $"出发  {origin.Name}   ·   可调 {max} 队", 15);
            float part = (width - 12) / 4;
            if (Btn(x, y + 88, part, 43, "−")) _troopCount = Math.Max(1, _troopCount - 1);
            if (Btn(x + part + 4, y + 88, part, 43, "半数")) _troopCount = Math.Max(1, max / 2);
            if (Btn(x + 2 * part + 8, y + 88, part, 43, "全部")) _troopCount = max;
            if (Btn(x + 3 * part + 12, y + 88, part, 43, "＋")) _troopCount = Math.Min(max, _troopCount + 1);
            if (Btn(x, y + 139, col, 46, $"调动 {_troopCount} 队", true))
            {
                string result = _realm.March(_originLand, _land, _troopCount);
                if (result == "") _realm.Observe();
                Result(result, "已出发 · 在战报查看进度");
            }
            if (Btn(x, y + 192, col, 43, own ? "改为出发地" : "返回出发地"))
            {
                _choosingTarget = false;
                InspectLand(own ? _land : _originLand);
                _atlasCenter = AtlasPos(_land);
            }
            if (ruler >= 0 && !own && Btn(x + col + 6, y + 192, col, 43, "与其外交"))
            {
                _otherSide = ruler;
                _tab = RealmTab.Relations;
            }
            Txt(x, y + 239, width, 24, "至少留守一队 · 亲自指挥需相邻且可见", 13);
            if (_realm.Sandbox) DrawSiteBenefits(c, x, y + 264, width);
        }

        private void CyclePower(int step)
        {
            _declareAgainst = -1;
            int count = _realm.Powers.Count;
            for (int i = 0; i < count; i++)
            {
                _otherSide = (_otherSide + step + count) % count;
                if (_otherSide != _realm.Player && _realm.Powers[_otherSide].Active) return;
            }
        }

        private void DrawRelations(float x, float y, float width)
        {
            if (_realm.Sandbox && _pickPower) { DrawWorldPowers(x, y, width); return; }
            if (_otherSide == _realm.Player || !_realm.Powers[_otherSide].Active) CyclePower(1);
            if (_realm.Sandbox && (_otherSide == _realm.Player || !_realm.Powers[_otherSide].Active))
            {
                Txt(x, y, width, 43, "暂无可交涉的其他势力", 16);
                return;
            }
            if (_realm.Sandbox && Btn(x, y + 265, width, 42, "查看全部势力"))
            {
                _declareAgainst = -1;
                _pickPower = true;
            }
            if (Btn(x, y, 54, 43, "上家")) CyclePower(-1);
            if (Btn(x + width - 54, y, 54, 43, "下家")) CyclePower(1);
            var power = _realm.Powers[_otherSide];
            var pact = _realm.Relation(_realm.Player, _otherSide);
            long now = _realm.Time;
            bool allied = _realm.Allied(_realm.Player, _otherSide);
            bool war = pact != null && pact.War > now;
            string trait = _realm.Sandbox ? RealmState.PersonalityName(power.Personality) : power.Minor ? "自治领" : "大国";
            Txt(x + 56, y, width - 112, 43, power.Name + " · " + trait, 16);
            Txt(x, y + 45, width, 27, war ? "交战中 · 剩余 " + Remaining(pact.War - now) :
                allied ? "已联合 · 共防时相邻友军自动支援" : "签约 10 金属 / 6 小时 · 停战与通行组成联合", 14);
            float col = (width-6)/2;
            void TreatyButton(int index, string key, string title, long until)
            {
                float top = y + 74 + index / 2 * 47;
                if (Btn(x+index%2*(col+6), top, col, 43, title + " · " + Remaining(until - now), selected: until > now))
                {
                    _declareAgainst = -1;
                    Result(_realm.Sign(_otherSide, key), "协定生效");
                }
            }
            TreatyButton(0, "trade", "贸易", pact?.Trade ?? 0);
            TreatyButton(1, "peace", "停战", pact?.Peace ?? 0);
            TreatyButton(2, "transit", "通行", pact?.Transit ?? 0);
            TreatyButton(3, "defense", "共防", pact?.Defense ?? 0);
            if (pact != null && pact.ReliefReady > now)
                Txt(x, y+168, width, 43, "援军整备 · " + Remaining(pact.ReliefReady-now), 15);
            else
            {
                if (Btn(x, y+168, col, 43, "增援对方 4 队")) Result(_realm.Sign(_otherSide,"aid"), "援军已出发");
                if (Btn(x+col+6, y+168, col, 43, "请援4队 · 15 金属")) Result(_realm.Sign(_otherSide,"request"), "盟军已出发");
            }
            if (!war && Btn(x,y+215,width,43,_declareAgainst==_otherSide ? "确认终止全部协定并宣战" : "宣战 · 6 小时", warm: _declareAgainst==_otherSide))
            {
                if (_declareAgainst != _otherSide) _declareAgainst = _otherSide;
                else
                {
                    _declareAgainst = -1;
                    Result(_realm.Sign(_otherSide,"war"),"已宣战，双边协定全部终止");
                }
            }
        }

        private void DrawCouncil(float x, float y, float width)
        {
            var f = _realm.Local;
            long now = _realm.Time;
            if (_showGoals)
            {
                Txt(x, y, width, 32, "逐鹿九州 · 达成目标后可继续征战", 16);
                void Goal(int index,int code,string title)
                {
                    string state=(_realm.Victories & code)!=0 ? "已达成" : "进行中";
                    Txt(x,y+38+index*41,width,36,title+" · "+state,15);
                }
                Goal(0,RealmState.TerritoryVictory,$"雄踞九州   领土 {_realm.DistrictsHeld()} / {_realm.MilitaryGoal()}");
                Goal(1,RealmState.LeagueVictory,$"诸侯盟主   通商盟友 {_realm.TradeAllies()} / 2");
                Goal(2,RealmState.CouncilVictory,"九州共主   七日声望领衔");
                Goal(3,RealmState.ProsperityVictory,"仓廪丰实   3000 粮 / 1200 铁");
                if (Btn(x,y+208,width,44,"返回议会")) _showGoals=false;
                return;
            }
            Txt(x, y, width, 30, _realm.Agenda + "   ·   本期声望 " + f.Score, 17);
            Txt(x, y + 30, width, 25, "占领议题区最久、共建或贸易各获一点", 14);
            Txt(x, y + 56, width, 26, "本期剩余 " + Remaining(RealmState.Session - now % RealmState.Session) +
                (f.Project ? "   ·   已共建" : "   ·   未共建"), 14);
            if(Btn(x,y+83,width,38,"查看四项胜利目标 · 每七日评议")) _showGoals=true;
            Txt(x, y + 122, width, 26, f.DelegateUntil > now ? "委托剩余 " + Remaining(f.DelegateUntil - now) : "首府自动管理  ·  委托六小时", 15);
            for (int i = 0; i < 4; i++)
            {
                float col = (width - 5) / 2;
                string title = i == 0 ? "收回委托" : i == 1 ? "优先建设" : i == 2 ? "议会共建" : "优先征募";
                if (Btn(x + i % 2 * (col + 5), y + 151 + i / 2 * 49, col, 44, title, selected: f.Policy == i))
                    Result(_realm.Delegate(i), i == 0 ? "已收回委托" : "已委托六小时，粮食预算 180，保留 80 粮");
            }
        }

        private static string JobLabel(string key) => key switch
        {
            "mine" => "矿场", "raise" => "征募", "road" => "修路", "project" => "共建", "aid" => "盟军支援", "relief" => "赈灾", _ => "行军"
        };

        private void DrawReports(float x, float y, float width)
        {
            if (Btn(x, y, width, 42, _historyTab ? "历届议会 · 切至近期战报" : "近期战报 · 切至历届议会"))
            {
                _historyTab = !_historyTab;
                _newsPage = 0;
            }
            var newest = _historyTab ? _realm.History : _realm.News;
            int jobs = 0;
            if (!_historyTab)
                foreach (var job in _realm.Jobs)
                    if (job.Side == _realm.Player || job.Kind == "aid" && job.To == _realm.Local.Capital) jobs++;
            int count = newest.Count + jobs;
            int pages = Math.Max(1, (count + 4) / 5);
            _newsPage = Math.Min(pages - 1, _newsPage);
            if (count == 0) Txt(x, y + 80, width, 32, "暂无记录");
            int row = 0;
            if (!_historyTab)
            {
                foreach (var j in _realm.Jobs)
                {
                    if (j.Side != _realm.Player && !(j.Kind=="aid" && j.To==_realm.Local.Capital)) continue;
                    int i = row++ - _newsPage * 5;
                    if (i < 0 || i >= 5) continue;
                    string place = j.Kind == "aid" ? (j.Side == _realm.Player ? "已出发" : "来援") :
                    _realm.Cells[j.To].Known ? _realm.Cells[j.To].Name : "未知地区";
                string label = JobLabel(j.Kind) + "  " + place + "  ·  " + Remaining(j.Due - _realm.Time);
                    Txt(x, y + 47 + i * 31, width, 29, label, 14);
                }
            }
            for (int i = 0; i < 5; i++)
            {
                int index = newest.Count - 1 - (_newsPage * 5 + i - jobs);
                if (index >= 0 && index < newest.Count) Txt(x, y + 47 + i * 31, width, 29, newest[index], 13);
            }
            if (_newsPage > 0 && Btn(x, y + 209, 86, 44, "较新")) _newsPage--;
            if (_newsPage + 1 < pages && Btn(x + width - 86, y + 209, 86, 44, "较早")) _newsPage++;
            Txt(x + 86, y + 209, width - 172, 44, $"{_newsPage + 1} / {pages}");
        }

        private void DrawRealm()
        {
            if (_realm?.Sandbox==true) DrawWorldHud();
        }
    }
}
