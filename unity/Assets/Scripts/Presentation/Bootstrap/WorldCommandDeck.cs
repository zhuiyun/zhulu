using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class RealmBootstrap
    {
        private enum WorldAction { Normal, Merge, Orders, Maneuver, Store, Split, Recruit, Shift, ConfirmShift, Rally, Rejoin }
        private WorldAction _worldAction;
        private readonly int[] _worldCounts=new int[RealmState.MaxCommandGroups+1], _worldHighlights=new int[RealmState.MaxCommandGroups+1];
        private readonly int[] _worldAway=new int[RealmState.MaxCommandGroups+1];
        private int _orderGroupPage,_storePage,_rejoinPage;
        private readonly HashSet<int> _worldHalf=new HashSet<int>();
        private readonly HashSet<int> _worldMemberSet=new HashSet<int>();
        private int _worldStoreSlot;
        private int[] _worldSplit;
        private Vector2[] _worldTargets;
        private float _peekScale;
        private Vector2 _peekFocus;
        private double _peekSince=-1;
        private bool _homeInterrupted;
        private int _lastWorldCount=-1, _lastWorldNext=-1;

        int[] _rallyFacilities;
        bool _quickSelect,_subsetOnly,_attackMoveMode;
        private int _formationKind,_formationFacing,_pendingSite=-1;
        static readonly string[] RankHeadings={"正北","东北","正东","东南","正南","西南","正西","西北"};
        string RankHeading => RankHeadings[_formationFacing/45];
        Vector2 RankPreview(int kind,int index,int count)
        {
            var delta=FormationOffset(kind,index,count);
            return new AtlasBearing(_formationFacing,Vector2.zero).Forward(delta);
        }
        private bool _formation,_groups,_gatherPick,_wallChain,_inlineFormations;
        private Rect _overlayBlock;
        private readonly List<Rect> _hudBlocks=new List<Rect>();
        private void BlockHud(Rect r){ if(Event.current.type==EventType.Repaint) _hudBlocks.Add(r); }
        private bool _ordersOpen;
        const float SelectionRowHeight=46;
        int _memberPage;
        bool _membersOpen;
        int FirstMember(int count)
        {
            _memberPage=Mathf.Clamp(_memberPage,0,Math.Max(0,(count-1)/6));
            return 6*_memberPage;
        }

        // Unity can materialize a missing string as "" on restore. Match the
        // actor model for both forms of the original, untyped city guard.
        static string WorldTroop(WorldPawn p)=>string.IsNullOrEmpty(p.Troop)?"guard":p.Troop;
        private Rect CancelSelectionArea
        {
            get
            {
                var dock=DockArea;
                float row=_worldSelectedPawns.Count>1 ? SelectionRowHeight : 0;
                return new Rect(LeftHanded?dock.x:dock.xMax-120,dock.y-52-row,120,46);
            }
        }
        private Rect WorldOrderToggle => new Rect(LeftHanded?12:W-100,H-66,88,52);
        private Rect WorldCommandArea => new Rect(LeftHanded?12:W-444,H-202,432,128);
        private bool WorldCardsVisible => !_worldBuildOpen && !_placingCapital && !_worldSiteSelected &&
            _worldBuilding<0 && !StrategicView && _realm.Powers.Count>0 && _realm.Local.Founded &&
            (_worldPawn<0 || _realm.Pawn(_worldPawn)?.Kind==WorldPawnKind.Army);

        private bool WorldControlsBlock(Vector2 point) =>
            _peekScale>0 || (WorldCardsVisible && (WorldOrderToggle.Contains(point) || (_ordersOpen && (WorldCommandArea.Contains(point) ||
            _worldAction==WorldAction.Store || _worldAction==WorldAction.Split ||
            _worldAction==WorldAction.Recruit || _worldAction==WorldAction.Rally))));

        bool DrawingArmyRoute => _mapTool==MapTool.Path || _mapTool==MapTool.Patrol;
        bool ArmyOptions => !_ordersOpen && (_worldAction==WorldAction.Maneuver || DrawingArmyRoute ||
            _worldAction==WorldAction.Rally || _worldAction==WorldAction.Shift || _worldAction==WorldAction.ConfirmShift);

        void DismissArmyOptions()
        {
            if(!ArmyOptions)return;
            if(DrawingArmyRoute)DropGesture();
            if(_worldAction!=WorldAction.Normal)CloseWorldOrders();
            _notice="";
        }

        void ToggleArmyOptions()
        {
            if(ArmyOptions){DismissArmyOptions();return;}
            _membersOpen=_inlineFormations=_attackMoveMode=false;
            DropGesture();
            _worldAction=WorldAction.Maneuver;
            _notice="";
        }

        private void CloseWorldOrders()
        {
            _worldAction=WorldAction.Normal;
            _worldHalf.Clear();
            _worldSplit=null;
            _worldTargets=null;
        }

        private void CollapseWorldOrders()
        {
            _ordersOpen=false;
            CloseWorldOrders();
        }

        private void ResetWorldCommands()
        {
            _selectedAssault=null;
            LeavePlan();
            CollapseWorldOrders();
            _peekScale=0;
            _peekSince=-1;
            _homeInterrupted=false;
            _orderGroupPage=_storePage=_rejoinPage=0;
            _lastWorldCount=_lastWorldNext=-1;
        }

        // The long press borrows the camera, never the selection. The ordinary
        // tap always recentres the capital.
        private bool HandleWorldHome(bool click,bool down,bool pressed,bool interrupted)
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if(pressed && down)
            {
                _homeInterrupted=false;
                if(!_worldBuildOpen && !_placingCapital && _worldAction==WorldAction.Normal)
                    _peekSince=now;
            }
            // Sliding off, extra touches and system cancellation own the whole
            // press. Only treat pointer-cancel or multi-touch as an interruption;
            // do not let intermediate Layout/Repaint frames cancel a valid short tap.
            if(interrupted) _homeInterrupted=true;
            if(interrupted || (!down && !click))
            {
                if(interrupted || Event.current.type==EventType.MouseUp) _peekSince=-1;
                if(_peekScale>0 && (interrupted || !down))
                {
                    _cellSize=_peekScale;
                    WorldFocus=_peekFocus;
                    _peekScale=0;
                    CancelAtlasInput();
                    ClampAtlas();
                    return false;
                }
            }
            if(click && _peekScale>0)
            {
                _cellSize=_peekScale;
                WorldFocus=_peekFocus;
                _peekScale=0;
                _peekSince=-1;
                CancelAtlasInput();
                ClampAtlas();
                return false;
            }
            if(_homeInterrupted) return false;
            if(down && _peekSince>=0 && now-_peekSince>=.60 && _peekScale==0)
            {
                _peekFocus=WorldFocus;
                _peekScale=_cellSize;
                FrameHome(_realm.Cells[_realm.Local.Capital]);
            }
            if(!click) return false;
            _peekSince=-1;
            CollapseWorldOrders();
            return true;
        }

        // On contact a direct order replaces the pawns with a single battle.
        // Only follow an exact selection. A subset, another detachment or a
        // snapshot without arrival identities must never acquire extra troops.
        RealmJob _selectedAssault;
        RealmJob SelectedAssault()
        {
            int n=_worldSelectedPawns.Count;
            foreach(var j in _realm.Jobs)
            {
                if(j.Side!=_realm.Player || j.Kind!="move" || j.Arrival(n-1)==null || j.Arrival(n)!=null ||
                   (uint)j.To>=_realm.Cells.Count || _realm.Cells[j.To].Owner==_realm.Player || _realm.Cells[j.To].Garrison<=0)continue;
                int i=0;
                while(i<n && _worldSelectedPawns.Contains(j.Arrival(i).Id))i++;
                if(i==n)return j;
            }
            return null;
        }

        void FollowAssault()
        {
            var j=_selectedAssault;
            if(j==null)return;
            if(_worldPawn>=0 || _worldSelectedPawns.Count>0 || _worldBuilding>=0 || _worldSiteSelected ||
               _worldBuildOpen || _placingCapital || _planning || _groups || _rallyFacilities!=null ||
               j.Side!=_realm.Player || (uint)j.To>=_realm.Cells.Count)
            { _selectedAssault=null;return; }
            if(_realm.Jobs.Contains(j))return;
            _selectedAssault=null;
            if(_realm.Cells[j.To].Owner!=_realm.Player)return;
            for(int i=0;j.Occupant(i)!=null;i++)
            {
                var p=j.Occupant(i);
                if(p.Site==j.To && p.Kind==WorldPawnKind.Army && _realm.Pawn(p.Id)==p && _realm.PawnSoldiers(p)>0)
                    _worldSelectedPawns.Add(p.Id);
            }
            if(_worldSelectedPawns.Count>0)SyncWorldLeader();
        }

        string PartyActivity(WorldPawn lead,out bool moving,out bool guarding)
        {
            bool attacking=false,entering=false;
            moving=false;
            guarding=_worldSelectedPawns.Count>0;
            foreach(int id in _worldSelectedPawns)
            {
                var p=_realm.Pawn(id);
                if(p==null){guarding=false;continue;}
                attacking|=p.Order==WorldPawnOrder.Attack || p.ChaseSide>=0 || p.TargetBuilding>=0;
                moving|=p.Order==WorldPawnOrder.Move;
                guarding&=p.Soldiers==0 && p.Order==WorldPawnOrder.Idle && _realm.PawnSoldiers(p)>0;
                entering|=_worldView?.EnteringGarrison(p)==true;
            }
            moving|=attacking;
            return _attackMoveMode?"点地攻移":lead.Impact.Active(_realm.Time)?"交战中":
                lead.ChaseSide>=0?"追击中":attacking?"进攻中":lead.AttackMove?"攻移中":
                moving?"行军中":entering?"进驻中":guarding?"已驻防":"待命";
        }

        private void RefreshWorldRoster()
        {
            // When construction finishes the palace becomes a site. A
            // selected scaffold must not keep hiding the new army cards.
            if(_worldBuilding>=0 && !_realm.Buildings.Exists(b=>b.Id==_worldBuilding))
            {
                _worldBuilding=-1;
                _worldSelectedBuildings.Clear();
            }
            FollowAssault();
            if(_lastWorldCount==_realm.Pawns.Count && _lastWorldNext==_realm.NextPawnId) return;
            _lastWorldCount=_realm.Pawns.Count;
            _lastWorldNext=_realm.NextPawnId;
            if(_worldSelectedPawns.Count==0) return;
            _worldMemberSet.Clear();
            foreach(var p in _realm.Pawns) _worldMemberSet.Add(p.Id);
            var assault=_worldMemberSet.Contains(_worldPawn)?null:SelectedAssault();
            if(_worldSelectedPawns.RemoveAll(id=>!_worldMemberSet.Contains(id))==0) return;
            CloseWorldOrders();
            SyncWorldLeader();
            if(assault!=null && _worldPawn<0)
            {
                ClearWorldSelection();
                _selectedAssault=assault;
            }
        }

        // A single representative per accepted order, even for a mixed selection.
        // A tie goes to the first type to reach the largest count.
        readonly int[] _replyCounts=new int[RealmState.Units.Length];
        readonly int[] _replyIds=new int[RealmState.Units.Length];
        readonly HashSet<int> _replySelection=new HashSet<int>();
        readonly List<int> _acceptedOrders=new List<int>();
        void WorldAck(string evt,IList<int> recipients=null)
        {
            if(_realm==null||_realm.WatchWorld)return;
            recipients??=_worldSelectedPawns;
            if(recipients.Count==0){MenuCue("reject");return;}
            if(_hintStage==0 && (evt=="move" || evt=="attack") && _realm.Pawn(_worldPawn)?.Kind==WorldPawnKind.Army)
                _hintStage=1;
            bool pick=evt=="select";
            MenuCue(pick?(recipients.Count>1?"group":"select"):"order");
            Array.Clear(_replyCounts,0,_replyCounts.Length);
            _replySelection.Clear();
            foreach(int id in recipients)_replySelection.Add(id);
            int winner=-1,most=0;
            foreach(var p in _realm.Pawns)
            {
                if(!_replySelection.Contains(p.Id))continue;
                int slot=p.Kind==WorldPawnKind.Farmer?RealmState.FarmerUnit:
                    p.Kind==WorldPawnKind.Army?Array.IndexOf(RealmState.Units,WorldTroop(p)):-1;
                if(slot<0)continue;
                int count=++_replyCounts[slot];
                if(count==1)_replyIds[slot]=p.Id;
                if(count>most){most=count;winner=slot;}
            }
            if(winner>=0)Soundscape.Say(RealmState.Units[winner],_replyIds[winner],evt);
        }

        private void SyncWorldLeader()
        {
            _selectedAssault=null;
            _memberPage=0;_membersOpen=false;
            _worldPawn=_worldSelectedPawns.Count>0?_worldSelectedPawns[0]:-1;
            var p=_realm.Pawn(_worldPawn);
            _worldWorker=p?.Kind==WorldPawnKind.Farmer?p.Worker:-1;
        }

        private void FocusWorldLeader()
        {
            var p=_realm.Pawn(_worldPawn);
            if(p==null || _worldView==null) return;
            _cellSize=CommandScale;
            WorldFocus=_worldView.PreviewFoot(_worldView.DisplayedPawn(p));
            ClampAtlas();
        }

        private void ReadWorldCards()
        {
            Array.Clear(_worldCounts,0,_worldCounts.Length);
            Array.Clear(_worldHighlights,0,_worldHighlights.Length);
            Array.Clear(_worldAway,0,_worldAway.Length);
            _worldMemberSet.Clear();
            foreach(int id in _worldSelectedPawns) _worldMemberSet.Add(id);
            foreach(var p in _realm.Pawns)
            {
                if(_realm.PawnSoldiers(p)==0 || p.CommandGroup<0 || p.CommandGroup>RealmState.MaxCommandGroups) continue;
                if(p.Detached) { _worldAway[p.CommandGroup]++; continue; }
                _worldCounts[p.CommandGroup]++;
                if(_worldMemberSet.Contains(p.Id)) _worldHighlights[p.CommandGroup]++;
            }
        }

        private void PickWorldGroup(int slot)
        {
            _worldHalf.Clear();
            bool merge=_worldAction==WorldAction.Merge;
            bool locate=!merge && DoubleWorldTap(slot,2);
            if(!merge) _worldSelectedPawns.Clear();
            _worldMemberSet.Clear();
            foreach(int id in _worldSelectedPawns) _worldMemberSet.Add(id);
            bool remove=merge && _worldHighlights[slot]==_worldCounts[slot];
            foreach(var p in _realm.Pawns)
            {
                if(p.CommandGroup!=slot || p.Detached || _realm.PawnSoldiers(p)==0) continue;
                if(remove) _worldMemberSet.Remove(p.Id);
                else if(_worldMemberSet.Add(p.Id)) _worldSelectedPawns.Add(p.Id);
            }
            if(remove) _worldSelectedPawns.RemoveAll(id=>!_worldMemberSet.Contains(id));
            SyncWorldLeader();
            if(locate) FocusWorldLeader();
            if(!remove)WorldAck("select");
            _notice=_planning?"":"已选 "+_worldSelectedPawns.Count+" 人"+(merge?" · 点其他队卡增减，点完成退出":" · 再点队卡定位");
        }

        private void BeginNewGroup(int slot=0)
        {
            if(_worldSelectedPawns.Count==0)
            {
                foreach(var p in _realm.Pawns)
                    if(p.CommandGroup==0 && !p.Detached && p.Order==WorldPawnOrder.Idle && _realm.PawnSoldiers(p)>0)
                        _worldSelectedPawns.Add(p.Id);
                if(_worldSelectedPawns.Count==0){_notice="请先招募士兵或选中要编入的部队";return;}
                SyncWorldLeader();
            }
            if(slot==0)for(int i=1;i<=RealmState.MaxCommandGroups;i++)
                if(_worldCounts[i]==0 && _worldAway[i]==0){slot=i;break;}
            _groups=false;_ordersOpen=true;
            _worldStoreSlot=slot;
            _worldAction=slot==0?WorldAction.Orders:WorldAction.Store;
            _notice=slot==0?"队伍已满，请选择要调整的队伍":"确认编入 "+slot+" 队";
        }

        private void ChooseIdleArmy()
        {
            _worldHalf.Clear();
            var army=_realm.Pawns.FindAll(p=>!p.Detached && p.Order==WorldPawnOrder.Idle && _realm.PawnSoldiers(p)>0);
            if(army.Count==0) { _notice="当前没有空闲士兵"; return; }
            _worldSelectedPawns.Clear();
            foreach(var p in army) _worldSelectedPawns.Add(p.Id);
            SyncWorldLeader();
            WorldAck("select");
            _notice="已选空闲士兵 "+army.Count+" 人";
        }

        private void PickWorldHalf()
        {
            int count=_worldSelectedPawns.Count;
            if(count<2) return;
            int chosen=(count+1)/2;
            _worldSelectedPawns.RemoveRange(chosen,count-chosen);
            _worldHalf.Clear();
            _worldHalf.UnionWith(_worldSelectedPawns);
            SyncWorldLeader();
            _notice="选中 "+chosen+" 人 · 点地面出发，其余 "+(count-chosen)+" 人保留原令";
        }

        private void MarkWorldAssignment(WorldPawn p)
        {
            if(p!=null && _worldHalf.Remove(p.Id) && p.CommandGroup!=0)
                { p.Detached=true;_realm.ReportGroup(p); }
        }

        private void PreviewWorldSplit()
        {
            _worldSplit=_realm.PlanWorldGroups();
            if(_worldSplit.Length==0) { _notice="需要空队位和未编队的空闲士兵"; return; }
            _worldAction=WorldAction.Split;
        }

        private void PreviewWorldShift(Vector2 raw,bool rally)
        {
            int count=_worldSelectedPawns.Count;
            if(count==0) { CloseWorldOrders(); return; }
            var points=rally?WorldMoveTargets(raw,count,rally:true):new Vector2[count];
            Vector2 center=Vector2.zero;
            for(int i=0;i<count;i++)
            {
                var p=_realm.Pawn(_worldSelectedPawns[i]);
                if(_realm.PawnSoldiers(p)==0)
                {
                    _notice="军队已变化，请重新选择";
                    CloseWorldOrders();
                    return;
                }
                if(rally)continue;
                _realm.PawnPosition(p,_realm.Time,out float x,out float y);
                points[i]=new Vector2(x,y);
                center+=points[i];
            }
            if(!rally)
            {
                center=center/count;
                for(int i=0;i<count;i++)points[i]+=raw-center;
            }
            _worldTargets=points;
            _worldAction=rally?WorldAction.Rally:WorldAction.ConfirmShift;
            _notice=rally?"全队回到主城外集结":"金点为各人落位 · 点其他位置可调整阵心";
        }

        private void MarchWorldArmy()
        {
            int count=_worldSelectedPawns.Count;
            if(_worldTargets==null || _worldTargets.Length!=count) { CloseWorldOrders(); return; }
            var routes=new float[count][];
            for(int i=0;i<count;i++)
            {
                var p=_realm.Pawn(_worldSelectedPawns[i]);
                if(p==null) break;
                routes[i]=_worldView?.Route(p,_worldTargets[i]);
                if(routes[i]==null) break;
            }
            string error=_realm.MarchWorldFormation(_worldSelectedPawns,routes);
            if(error=="" && _worldHalf.Count>0)
                foreach(int id in _worldSelectedPawns) MarkWorldAssignment(_realm.Pawn(id));
            if(error=="")WorldAck(_worldAction==WorldAction.Rally?"rally":"move");else MenuCue("reject");
            _notice=error==""?"已派出 "+count+" 人":error+" · 全队保留原令";
            if(error=="" || _worldAction==WorldAction.Rally) CloseWorldOrders();
        }

        // Positions are resolved at tap time. Rotating the map before
        // resuming must not rotate a previously placed formation.
        sealed class MarchMark
        {
            public int[] Ids;
            public Vector2 Center;
            public Vector2[] Goals;
            public int PreviewId=-1;
            public Vector2 PreviewGoal;
            public float[] Preview;
        }
        readonly List<MarchMark> _marchPlan=new List<MarchMark>();
        int _previewMask,_blockedMark,_previewLeader=-1;
        string _previewSteps="";
        bool _planning;
        void LeavePlan()
        {
            if(_planning)_notice="";
            _planning=false;
            _marchPlan.Clear();
            _previewLeader=-1;
            CancelAtlasInput();
        }
        void BeginPlan()
        {
            if(!_realm.Paused||_realm.WatchWorld||_realm.AllAI||!_realm.Empire||!_realm.Local.Founded)return;
            LeavePlan();
            if(_realm.Pawn(_worldPawn)?.Kind!=WorldPawnKind.Army)ClearWorldSelection();
            CollapseWorldOrders();
            _groups=_quickSelect=_subsetOnly=_formation=false;
            _pendingSite=-1;
            _planning=true;
            _notice="";
        }
        void PlanMark(Vector2 center)
        {
            if(!_planning||!_realm.Paused||_realm.WatchWorld)return;
            if(_marchPlan.Count>=8){_notice="最多八个路标";return;}
            int n=_worldSelectedPawns.Count;
            if(n==0){_notice="请先选兵";return;}
            foreach(int id in _worldSelectedPawns)
                if(_realm.PawnSoldiers(_realm.Pawn(id))==0){_notice="请重新选兵";return;}
            var mark=new MarchMark{Ids=_worldSelectedPawns.ToArray(),Center=center,Goals=WorldMoveTargets(center,n)};
            _marchPlan.Add(mark);
            _previewLeader=-1;
            _notice="";
        }

        // Each soldier has a separate list of orders. In a mixed selection
        // show one real itinerary, never a line between two unrelated squads.
        // Marks are append-only until Undo removes the tail. Their predecessors
        // and formation offsets stay fixed while the game is paused.
        int PreviewMarch(int id,out int blocked,out string sequence)
        {
            if(id>=0 && id==_previewLeader)
            {
                blocked=_blockedMark;
                sequence=_previewSteps;
                return _previewMask;
            }
            blocked=0;
            sequence="";
            if(id<0 || _marchPlan.Count==0)return 0;
            var pawn=_realm.Pawn(id);
            if(pawn==null)return 0;
            _realm.PawnPosition(pawn,_realm.Time,out float x,out float y);
            int mask=0;
            for(int i=0;i<_marchPlan.Count;i++)
            {
                var mark=_marchPlan[i];
                int slot=Array.IndexOf(mark.Ids,id);
                if(slot<0)continue;
                mask|=1<<i;
                sequence+=(sequence.Length==0?"":" → ")+(i+1);
                mark.PreviewGoal=mark.Goals[slot];
                if(blocked!=0)continue;
                var goal=mark.PreviewGoal;
                if(mark.PreviewId!=id)
                {
                    mark.Preview=_realm.WaypointLeg(x,y,goal.x,goal.y,_worldView.TraversableGround);
                    mark.PreviewId=id;
                }
                if(mark.Preview==null)blocked=i+1;
                x=goal.x;y=goal.y;
            }
            _previewLeader=id;
            _blockedMark=blocked;
            _previewSteps=sequence;
            return _previewMask=mask;
        }
        void UndoMark()
        {
            if(!_planning || _marchPlan.Count==0)return;
            _marchPlan.RemoveAt(_marchPlan.Count-1);
            _previewLeader=-1;
            _notice=_marchPlan.Count==0?"已撤销全部路标":"已撤销上一个路标";
        }
        string CommitPlan()
        {
            if(!_planning||!_realm.Paused||_realm.WatchWorld||_realm.AllAI||
               _realm.Pending.Count!=0||_marchPlan.Count==0)return "当前无法执行";
            var paths=new Dictionary<int,List<float>>();
            foreach(var mark in _marchPlan)for(int i=0;i<mark.Ids.Length;i++){
                int id=mark.Ids[i];
                if(!paths.TryGetValue(id,out var path))paths[id]=path=new List<float>();
                path.Add(mark.Goals[i].x);path.Add(mark.Goals[i].y);
            }
            var ids=new List<int>(paths.Keys);
            ids.Sort();
            var marks=new float[ids.Count][];
            for(int i=0;i<ids.Count;i++)marks[i]=paths[ids[i]].ToArray();
            // Synchronous validation and atomic mobilization. Only the UI's
            // successful resume action can restart the campaign clock.
            _realm.Paused=false;
            try {return _realm.MarchWaypoints(ids,marks,_worldView.TraversableGround);}
            finally {_realm.Paused=true;}
        }

        enum MapTool { Pan, Box, Rope, Path, Patrol }
        MapTool _mapTool;
        bool _touchDragBox;
        bool _wheel;
        double _pressAt;
        Vector2 _tip;
        readonly List<Vector2> _stroke=new List<Vector2>();
        void DropGesture()
        {
            _wheel=false;_mapTool=MapTool.Pan;_stroke.Clear();_pressAt=double.PositiveInfinity;
        }
        bool CanTrace()=>!_planning&&!_economyDetail&&_realm.Sandbox&&_realm.Empire&&!_realm.WatchWorld&&!StrategicView&&
            !_groups&&!_formation&&!_inlineFormations&&!_gatherPick&&!_placingCapital&&!_worldBuildOpen&&_worldBuilding<0&&!_worldSiteSelected&&_worldView!=null&&
            _rallyFacilities==null&&!_ordersOpen&&_worldAction==WorldAction.Normal;
        bool CanCampRallyHold()
        {
            if(_planning || !_realm.Sandbox || !_realm.Empire || _realm.WatchWorld || StrategicView || _worldView==null) return false;
            if(_placingCapital || _worldBuildOpen || _ordersOpen || _economyDetail || _worldBuilding<0) return false;
            var b=_realm.Buildings.Find(q=>q.Id==_worldBuilding && q.Ready);
            return b!=null && (b.Kind=="camp" || b.Kind=="clinic" || b.Kind=="workshop");
        }
        void BeginTrace(Vector2 point)
        {
            _wheel=false;_tip=point;_stroke.Clear();
            if(!CanTrace() && !CanCampRallyHold()){DropGesture();return;}
            _pressAt=Time.realtimeSinceStartupAsDouble;
            if(CanTrace() && _mapTool!=MapTool.Pan)_stroke.Add(point);
        }
        bool TraceDrag(Vector2 point,bool touchReleased)
        {
            // On a slow frame, Android may already have delivered both ends of
            // a tap. Only a held contact can start the wheel or plant a flag.
            // A wheel already on screen still needs the final sector position.
            if((_moving||touchReleased)&&!_wheel&&_mapTool==MapTool.Pan)return false;
            // Selected barracks/clinic/workshop: long-press on map plants rally flag directly.
            if(!CanTrace() && CanCampRallyHold())
            {
                if((point-_pointerStart).sqrMagnitude>16f*16f){ DropGesture(); return false; }
                if(Time.realtimeSinceStartupAsDouble-_pressAt<.42) return false;
                var mapPt=_atlasCenter+AtlasBearing.Units(point-_worldViewport.center,_cellSize);
                var raw=_worldView.GroundPoint(mapPt);
                if(raw.x>=0 && raw.y>=0 && raw.x<_realm.Width && raw.y<_realm.WorldHeight)
                {
                    var b=_realm.Buildings.Find(q=>q.Id==_worldBuilding && q.Ready);
                    if(b!=null)
                    {
                        b.RallyX=raw.x;b.RallyY=raw.y;b.RallyEnabled=true;
                        _realm.ReportOrder("rally",b.Id,1,raw.x,raw.y);
                        _worldView.PushRipple(raw,new Color32(255,204,76,255));
                        WorldAck("rally"); AutoSave();
                        _notice="长按插旗 · 已设置集结点";
                    }
                }
                DropGesture(); _moving=true;
                return true;
            }
            if(!CanTrace()){DropGesture();return false;}
            _tip=point;
            if(_mapTool==MapTool.Pan&&!_wheel){
                // A finger can reach its first pan sample after the hold threshold.
                // Mouse drags have no stationary events while the button is down.
                if(_atlasFinger>=0 && (point-_pointerStart).sqrMagnitude>14f*14f)
                {
                    // A tap, a release-only sample, a held wheel or a second
                    // finger must never arm the optional drag selection.
                    if(!_touchDragBox)return false;
                    _mapTool=MapTool.Box;
                    _stroke.Add(_pointerStart);
                }
                else
                {
                    if(Time.realtimeSinceStartupAsDouble-_pressAt<.38)return false;
                    _wheel=true;
                }
            }
            if(!_wheel&&_stroke.Count>0&&_stroke.Count<160&&(point-_stroke[_stroke.Count-1]).sqrMagnitude>=100)
                _stroke.Add(point);
            _moving=true;
            return true;
        }
        static readonly string[] GroundWheel={"框选","空闲兵","全军","套索","清障"};
        static readonly string[] FarmerWheel={"框选","采集","全军","套索","空闲农","派闲农","定位"};
        static readonly string[] ArmyWheel={"框选","画路","全军","套索","巡逻","筛兵","驻守","回营"};
        string[] ContextWheel()
        {
            var kind=_realm.Pawn(_worldPawn)?.Kind;
            return kind==WorldPawnKind.Army?ArmyWheel:kind==WorldPawnKind.Farmer?FarmerWheel:GroundWheel;
        }

        // Keep the original press as the gesture origin even near the safe-area
        // boundary. Translate the whole palette together to avoid button overlap.
        int WheelSector()
        {
            Vector2 d=_tip-_pointerStart;
            if(d.sqrMagnitude<32*32)return -1;
            float x=Math.Abs(d.x),y=Math.Abs(d.y);
            if(y>x*.42f&&y<x*2.4f){
                int diagonal=d.y<0?(d.x>0?4:5):(d.x>0?7:6);
                if(diagonal<ContextWheel().Length)return diagonal;
            }
            return x>y?(d.x>0?1:3):(d.y>0?2:0);
        }

        readonly int[] _typeCount=new int[RealmState.Units.Length];
        readonly HashSet<int> _scope=new HashSet<int>();
        void CountArmy(bool subset,int choose=-1,List<int> result=null)
        {
            Array.Clear(_typeCount,0,_typeCount.Length);
            _scope.Clear();
            if(subset)foreach(int id in _worldSelectedPawns)_scope.Add(id);
            foreach(var p in _realm.Pawns){
                if(p.Kind!=WorldPawnKind.Army||_realm.PawnSoldiers(p)<=0||(subset&&!_scope.Contains(p.Id)))continue;
                int u=Array.IndexOf(RealmState.Units,WorldTroop(p));
                if(RealmState.Soldier(u))_typeCount[u]++;
                _typeCount[RealmState.FarmerUnit]++;
                if(choose==RealmState.FarmerUnit||choose==u)result?.Add(p.Id);
            }
        }
        void FilterArmy(int unit,bool subset)
        {
            if(_realm.WatchWorld||(uint)unit>=RealmState.Units.Length)return;
            var chosen=new List<int>();
            CountArmy(subset,unit,chosen);
            if(chosen.Count==0){_notice="没有可选士兵";return;}
            ClearWorldSelection();
            _worldSelectedPawns.AddRange(chosen);
            SyncWorldLeader();
            WorldAck("select");
            _notice="";
        }
        void SelectIdleFarmers()
        {
            var idle=_realm.Pawns.FindAll(p=>p.Kind==WorldPawnKind.Farmer&&p.Order==WorldPawnOrder.Idle);
            if(idle.Count==0){_notice="内政居民均在自动务农经商";return;}
            ClearWorldSelection();
            foreach(var worker in idle)_worldSelectedPawns.Add(worker.Id);
            SyncWorldLeader();
            WorldAck("select");
        }
        void PaintTrace(Rect view)
        {
            if(_wheel){
                var names=ContextWheel();
                float cx=Mathf.Clamp(_pointerStart.x,138,W-138);
                float cy=Mathf.Clamp(_pointerStart.y,164,H-96);
                int hotIdx=WheelSector();
                // Subtle center walnut-brass hub + directional flick guide dots
                ChibiTheme.Fill(new Rect(cx-16,cy-16,32,32),new Color32(94,58,35,215),16);
                ChibiTheme.Fill(new Rect(cx-13,cy-13,26,26),new Color32(226,182,106,230),13);
                ChibiTheme.Fill(new Rect(cx-9,cy-9,18,18),hotIdx>=0?new Color32(56,144,118,245):new Color32(245,231,196,235),9);
                if(hotIdx>=0){
                    var center=new Vector2(cx,cy);
                    for(int k=1;k<=4;k++){
                        var pt=center+(_tip-center)*(k/5f);
                        ChibiTheme.Fill(new Rect(pt.x-3,pt.y-3,6,6),new Color32(94,224,186,235),3);
                    }
                }
                for(int i=0;i<names.Length;i++){
                    float x=cx+(i==1||i==4||i==7?96:i==3||i==5||i==6?-96:0);
                    float y=cy+(i==2||i==6||i==7?68:i==0||i==4||i==5?-68:0);
                    bool hot=hotIdx==i;
                    ChibiTheme.Shadow(new Rect(x-39,y-21,78,42),12);
                    var r=new Rect(x-38,y-20,76,39);
                    ChibiTheme.Fill(r,hot?ChibiTheme.Pine:ChibiTheme.SeaGlass,14);

                    Label(r,names[i],17,hot?ChibiTheme.Porcelain:ChibiTheme.Ink,TextAnchor.MiddleCenter);
                }
                return;
            }
            if(_stroke.Count==0)return;
            if(_mapTool==MapTool.Box){
                var a=Vector2.Min(_pointerStart,_tip);var b=Vector2.Max(_pointerStart,_tip);
                float w=b.x-a.x, h=b.y-a.y;
                ChibiTheme.Fill(new Rect(a.x,a.y,w,h),new Color32(56,184,144,58),4);
                var rim=new Color32(94,234,188,238);
                ChibiTheme.Fill(new Rect(a.x,a.y,w,2.5f),rim,1);
                ChibiTheme.Fill(new Rect(a.x,b.y-2.5f,w,2.5f),rim,1);
                ChibiTheme.Fill(new Rect(a.x,a.y,2.5f,h),rim,1);
                ChibiTheme.Fill(new Rect(b.x-2.5f,a.y,2.5f,h),rim,1);
                return;
            }
            foreach(var v in _stroke){
                ChibiTheme.Fill(new Rect(v.x-4.5f,v.y-4.5f,9,9),new Color32(72,44,26,210),4.5f);
                ChibiTheme.Fill(new Rect(v.x-3.5f,v.y-3.5f,7,7),new Color32(246,206,106,255),3.5f);
            }
        }
        bool InsideTrace(Vector2 v)
        {
            if(_mapTool==MapTool.Box){
                var a=Vector2.Min(_pointerStart,_tip);var b=Vector2.Max(_pointerStart,_tip);
                return v.x>=a.x&&v.y>=a.y&&v.x<=b.x&&v.y<=b.y;
            }
            bool inside=false;
            for(int i=0,j=_stroke.Count-1;i<_stroke.Count;j=i++){
                var a=_stroke[i];var b=_stroke[j];
                if((a.y>v.y)!=(b.y>v.y)&&v.x<(b.x-a.x)*(v.y-a.y)/(b.y-a.y)+a.x)inside=!inside;
            }
            return inside;
        }
        void FinishTrace(Rect view)
        {
            if(!_wheel&&_mapTool==MapTool.Pan)return;
            if(!CanTrace()||!AtlasAccepts(view,_tip)){DropGesture();return;}
            if(_wheel){
                int sector=WheelSector();DropGesture();
                if(sector<0)return;
                if(sector==2){FilterArmy(RealmState.FarmerUnit,false);return;}
                var kind=_realm.Pawn(_worldPawn)?.Kind;
                if(kind!=WorldPawnKind.Army){
                    if(sector==1){
                        if(kind==WorldPawnKind.Farmer)_gatherPick=true;
                        else ChooseIdleArmy();
                        return;
                    }
                    if(sector==4){if(kind==WorldPawnKind.Farmer)SelectIdleFarmers();else ChooseWorldBlueprint("clear");return;}
                    if(sector==5){_notice="已派工 "+_realm.EmployIdle()+" 人";return;}
                    if(sector==6){FocusWorldLeader();return;}
                }
                if(sector==5){_groups=_quickSelect=_subsetOnly=true;return;}
                if(sector==6){
                    foreach(int id in _worldSelectedPawns)_realm.StopPawn(id);
                    _notice="所选军队已原地驻守";return;
                }
                if(sector==7){
                    var f=_realm.Local;
                    _ordersOpen=true;
                    PreviewWorldShift(new Vector2(f.HomeX,f.HomeY+(_realm.HasCampaignPlots?11.75f:_realm.SiteRadius)),true);
                    return;
                }
                if(sector==1 || sector==4)BeginArmyRoute(sector==4);
                else
                {
                    _mapTool=sector==0?MapTool.Box:MapTool.Rope;
                    _notice=sector==0?"拖动框选军队":"圈选军队";
                }
                return;
            }
            if(_stroke.Count<2){DropGesture();return;}
            if(DrawingArmyRoute){
                var marks=new List<Vector2>();
                int stride=Math.Max(1,(_stroke.Count+6)/7);
                for(int i=stride;i<_stroke.Count-1;i+=stride)marks.Add(_stroke[i]);
                marks.Add(_tip);
                var points=new float[_worldSelectedPawns.Count][];
                for(int i=0;i<points.Length;i++)points[i]=new float[marks.Count*2];
                for(int j=0;j<marks.Count;j++)
                {
                    var cell=_worldView.GroundPoint(_atlasCenter+AtlasBearing.Units(marks[j]-view.center,_cellSize));
                    var goals=WorldMoveTargets(cell,points.Length);
                    for(int i=0;i<points.Length;i++)
                    {
                        points[i][2*j]=goals[i].x;
                        points[i][2*j+1]=goals[i].y;
                    }
                }
                string error=_realm.MarchWaypoints(_worldSelectedPawns,points,_worldView.TraversableGround);
                if(error==""&&_mapTool==MapTool.Patrol)
                    foreach(int id in _worldSelectedPawns){ _realm.Pawn(id).Patrol=true;_realm.ReportOrder("patrol",id); }
                if(error=="")WorldAck(_mapTool==MapTool.Patrol?"patrol":"move");else MenuCue("reject");
                _notice=error==""?(_mapTool==MapTool.Patrol?"往返巡逻":"沿路线行军"):error;
            }else{
                var ids=new List<int>();
                foreach(var p in _realm.Pawns){
                    if(p.Kind!=WorldPawnKind.Army||_realm.PawnSoldiers(p)<=0)continue;
                    _realm.PawnPosition(p,_realm.Time,out float x,out float y);
                    var screen=view.center+AtlasBearing.Pixels(_worldView.PreviewFoot(new Vector2(x,y))-_atlasCenter,_cellSize);
                    if(InsideTrace(screen))ids.Add(p.Id);
                }
                if(ids.Count>0){ClearWorldSelection();_worldSelectedPawns.AddRange(ids);SyncWorldLeader();WorldAck("select");}
                _notice=ids.Count==0?"未圈中军队":"";
            }
            DropGesture();
        }

        // The pager has its own hit area next to the collapse button. A full
        // row of three groups must never occupy the way to the next page.
        bool TurnGroupPage(ref int page,int count)
        {
            int pages=Math.Max(1,(count+2)/3);
            page=Mathf.Clamp(page,0,pages-1);
            if(pages<=1)return false;
            var toggle=WorldOrderToggle;
            var r=new Rect(LeftHanded?toggle.xMax+8:toggle.x-136,toggle.y,128,toggle.height);
            BlockHud(r);
            if(!JewelButton(r.x,r.y,r.width,r.height,$"翻页 {page+1}/{pages}"))return false;
            page=(page+1)%pages;
            return true;
        }

        void BeginArmyRoute(bool patrol)
        {
            _attackMoveMode=false;
            _mapTool=patrol?MapTool.Patrol:MapTool.Path;
            _notice="";
        }

        void DrawShiftTargets(Rect panel,Rect dock)
        {
            if(_worldTargets==null || Event.current.type!=EventType.Repaint)return;
            foreach(var target in _worldTargets)
            {
                var p=_worldViewport.center+AtlasBearing.Pixels(_worldView.PreviewFoot(target)-_atlasCenter,_cellSize);
                if(p.x<7 || p.x>W-7 || p.y<76 || p.y>H-8 || panel.Contains(p) || dock.Contains(p))continue;
                ChibiTheme.Fill(new Rect(p.x-6,p.y-6,12,12),ChibiTheme.Ink,6);
                ChibiTheme.Fill(new Rect(p.x-4,p.y-4,8,8),ChibiTheme.Gold,4);
            }
        }

        // Keep movement and route commands next to the selected troops.
        // The separate group manager owns storage, merging and recruitment.
        bool DrawArmyOptions(Rect dock,int count)
        {
            var row=new Rect(dock.x,dock.y-74,dock.width,68);
            BlockHud(row);
            ChibiTheme.Toolbar(row);
            if(_worldAction==WorldAction.Maneuver)
            {
                int cols=count>1?5:3;
                float w=(row.width-12)/cols;
                bool Key(int col,string text,UiMark icon) =>
                    ActionItem(new Rect(row.x+6+col*w,row.y+5,w,58),text,icon,false,true);
                if(Key(0,"画路",UiMark.Route)){DismissArmyOptions();BeginArmyRoute(false);return true;}
                if(Key(1,"巡逻",UiMark.Patrol)){DismissArmyOptions();BeginArmyRoute(true);return true;}
                if(count>1)
                {
                    if(Key(2,"平移",UiMark.Map)){_worldAction=WorldAction.Shift;return true;}
                    if(Key(3,"定位",UiMark.Compass)){DismissArmyOptions();FocusWorldLeader();return true;}
                }
                if(Key(cols-1,"回营",UiMark.Home))
                {
                    var f=_realm.Local;
                    PreviewWorldShift(new Vector2(f.HomeX,f.HomeY+(_realm.HasCampaignPlots?11.75f:_realm.SiteRadius)),true);
                    if(_worldTargets!=null)_notice="";
                    return true;
                }
                return false;
            }
            bool home=_worldAction==WorldAction.Rally;
            bool confirm=!DrawingArmyRoute && _worldTargets!=null;
            if(!home && confirm)DrawShiftTargets(row,dock);
            string prompt=DrawingArmyRoute ? (_mapTool==MapTool.Patrol?"拖动画出往返巡逻路线":"拖动画出行军路线") :
                home?$"{count} 人回主城集结" : confirm?"保持队形 · 点地可调整":"保持队形 · 点地图定阵心";
            float controls=confirm?166:88;
            Label(new Rect(row.x+7,row.y+6,row.width-controls-11,56),prompt,15,ChibiTheme.Ink,TextAnchor.MiddleCenter);
            if(JewelButton(row.xMax-controls,row.y+9,76,50,"取消")){DismissArmyOptions();return true;}
            if(confirm && JewelButton(row.xMax-82,row.y+9,76,50,home?"回营":"移动",true))
            {MarchWorldArmy();return true;}
            return false;
        }

        private void DrawWorldOrders()
        {
            if(!WorldCardsVisible || _peekScale>0) return;
            var toggle=WorldOrderToggle;
            if(JewelButton(toggle.x,toggle.y,toggle.width,toggle.height,_ordersOpen?"收起":"编队",selected:_ordersOpen))
            {
                if(_ordersOpen) CollapseWorldOrders();
                else _ordersOpen=true;
                return;
            }
            if(!_ordersOpen) return;
            var r=WorldCommandArea;
            ChibiTheme.Panel(r);
            float pitch=(r.width-12)/4;
            float At(int i)=>r.x+9+pitch*(LeftHanded?3-i%4:i%4);
            bool Key(int i,string text,bool hot=false,bool disabled=false,bool selected=false) =>
                JewelButton(At(i),r.y+8+60*(i/4),pitch-6,52,text,hot,disabled,selected:selected);
            void Prompt(string text)
            {
                Label(new Rect(r.x+10,r.y+6,r.width-20,56),text,14,ChibiTheme.Ink,TextAnchor.MiddleCenter);
            }
            void Done(string error,string success)
            {
                CloseWorldOrders();
                _notice=error==""?success:error;
            }
            ReadWorldCards();
            int n=_worldSelectedPawns.Count;
            if(_worldAction==WorldAction.Store)
            {
                int slot=_worldStoreSlot;
                Prompt("编队 "+slot+" · 在队 "+_worldCounts[slot]+"，外派 "+_worldAway[slot]+"，选中 "+n+" 人，转入后离开原队");
                if(Key(5,"追加",true)) Done(_realm.SaveWorldGroup(slot,_worldSelectedPawns,true),"已加入 "+slot+" 队");
                if(Key(6,"替换")) Done(_realm.SaveWorldGroup(slot,_worldSelectedPawns,false),"已保存 "+slot+" 队");
                if(Key(7,"返回")) CloseWorldOrders();
                return;
            }
            if(_worldAction==WorldAction.Split)
            {
                var adds=new int[RealmState.MaxCommandGroups+1];
                for(int i=1;i<_worldSplit.Length;i+=2)
                    if(_worldSplit[i]>=1&&_worldSplit[i]<=RealmState.MaxCommandGroups) adds[_worldSplit[i]]++;
                string summary="空闲军队";
                for(int s=1;s<=RealmState.MaxCommandGroups;s++) if(adds[s]>0) summary+=$" · {s}队+{adds[s]}人";
                Prompt(summary);
                if(Key(5,"保存",true)) Done(_realm.ApplyWorldGroups(_worldSplit),"已分队 · 点击队卡选中，再点定位");
                if(Key(7,"返回")) CloseWorldOrders();
                return;
            }
            if(_worldAction==WorldAction.Recruit)
            {
                Prompt("主城招募 2 人 · "+_realm.BuildCostText(_realm.Player,"raise"));
                if(Key(5,"招募 +2",true))
                {
                    CloseWorldOrders();
                    Result(_realm.Build(_realm.Local.Capital,"raise"),"新兵训练中 · 完成后在主城待命");
                }
                if(Key(7,"返回")) CloseWorldOrders();
                return;
            }
            if(_worldAction==WorldAction.Shift || _worldAction==WorldAction.ConfirmShift || _worldAction==WorldAction.Rally)
            {
                bool home=_worldAction==WorldAction.Rally;
                if(!home)DrawShiftTargets(r,toggle);
                Prompt(home?$"召回 {n} 人 · 主城外集结":$"平移 {n} 人 · 点地面指定阵心，保持相对站位");
                if(Key(5,home?"回营":"移动",true,_worldTargets==null)) MarchWorldArmy();
                if(Key(7,"返回")) CloseWorldOrders();
                return;
            }
            if(_worldAction==WorldAction.Rejoin)
            {
                var awayList=new List<int>();
                for(int slot=1;slot<=RealmState.MaxCommandGroups;slot++) if(_worldAway[slot]>0) awayList.Add(slot);
                if(TurnGroupPage(ref _rejoinPage,awayList.Count))return;
                int first=_rejoinPage*3;
                for(int idx=0;idx<3 && first+idx<awayList.Count;idx++)
                {
                    int slot=awayList[first+idx];
                    if(Key(idx,slot+"队 · "+_worldAway[slot]))
                    {
                        _realm.RejoinWorldGroup(slot);
                        Done("",slot+" 队恢复整队选择 · 原令不变");
                    }
                }
                Label(new Rect(LeftHanded?At(6):At(4),r.y+68,pitch*3-6,50),
                    "点队号恢复外派成员 · 保留原令",14,ChibiTheme.Ink,TextAnchor.MiddleCenter);
                if(Key(7,"返回")) CloseWorldOrders();
                return;
            }
            if(_worldAction==WorldAction.Orders)
            {
                if(TurnGroupPage(ref _storePage,RealmState.MaxCommandGroups))return;
                int baseSlot=_storePage*3;
                for(int idx=0;idx<3;idx++)
                {
                    int slot=baseSlot+idx+1;
                    if(slot>RealmState.MaxCommandGroups) continue;
                    if(Key(idx,"存入 "+slot+" 队",disabled:n==0))
                    { _worldStoreSlot=slot; _worldAction=WorldAction.Store; }
                }
                if(Key(3,"快速分队")) PreviewWorldSplit();
                bool away=false;
                for(int s=1;s<=RealmState.MaxCommandGroups;s++) if(_worldAway[s]>0){away=true;break;}
                if(Key(4,away?"归队":"招募")){_rejoinPage=0;_worldAction=away?WorldAction.Rejoin:WorldAction.Recruit;}
                if(Key(5,"驻守",disabled:n==0))
                {
                    foreach(int id in _worldSelectedPawns) _realm.StopPawn(id);
                    Soundscape.Fx("brake",.62f,0,"march");
                    Done("","所选军队已原地驻守");
                }
                if(Key(6,"清选",disabled:n==0)) ClearWorldSelection();
                if(Key(7,"返回")) CloseWorldOrders();
                return;
            }
            bool merge=_worldAction==WorldAction.Merge;
            var activeGroups=new List<int>();
            for(int slot=1;slot<=RealmState.MaxCommandGroups;slot++)
                if(_worldCounts[slot]>0 || _worldAway[slot]>0) activeGroups.Add(slot);
            if(TurnGroupPage(ref _orderGroupPage,activeGroups.Count))return;
            int gStart=_orderGroupPage*3;
            for(int idx=0;idx<3;idx++)
            {
                if(gStart+idx>=activeGroups.Count)
                {
                    if(idx==0 && activeGroups.Count==0 && !merge && Key(0,"新建 1 队",disabled:n==0))
                    { _worldStoreSlot=1; _worldAction=WorldAction.Store; }
                    continue;
                }
                int slot=activeGroups[gStart+idx];
                int count=_worldCounts[slot];
                bool active=count>0 && _worldHighlights[slot]==count;
                int away=_worldAway[slot];
                string group=away>0?$"{slot}队 {count}·派{away}":$"{slot}队 · {count}";
                if(!Key(idx,group,active,count==0&&away==0&&(n==0||merge),active)) continue;
                if(count==0 && away>0)
                {
                    int prior=0;
                    for(int i=1;i<slot;i++)if(_worldAway[i]>0)prior++;
                    _rejoinPage=prior/3;
                    _worldAction=WorldAction.Rejoin;
                }
                else PickWorldGroup(slot);
            }
            if(Key(3,merge?"完成":"合选",merge)) _worldAction=merge?WorldAction.Normal:WorldAction.Merge;
            if(merge)
            {
                Label(new Rect(LeftHanded?At(7):At(4),r.y+68,pitch*4-6,50),
                    $"已选 {n} 人 · 点队卡增减，完成后下令",14,ChibiTheme.Ink,TextAnchor.MiddleCenter);
                return;
            }
            if(n==0)
            {
                if(Key(4,"选空闲")) ChooseIdleArmy();
                if(Key(5,"快速分队",true)) PreviewWorldSplit();
                if(Key(6,"招募")) _worldAction=WorldAction.Recruit;
            }
            else
            {
                if(n>1)
                {
                    if(Key(4,"半队 "+((n+1)/2))) PickWorldHalf();
                    if(Key(5,"平移")) _worldAction=WorldAction.Shift;
                }
                else
                {
                    int slot=_realm.Pawn(_worldPawn)?.CommandGroup??0;
                    if(Key(4,slot>0?"选同队":"选空闲")) { if(slot>0) PickWorldGroup(slot); else ChooseIdleArmy(); }
                    if(Key(5,"定位")) FocusWorldLeader();
                }
                if(Key(6,"回营"))
                {
                    var f=_realm.Local;
                    PreviewWorldShift(new Vector2(f.HomeX,f.HomeY+(_realm.HasCampaignPlots?11.75f:_realm.SiteRadius)),true);
                }
            }
            if(Key(7,"军令",true)){ _storePage=0;_worldAction=WorldAction.Orders; }
        }
    }
}
