using System;
using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    internal sealed partial class WorldAtlasView
    {
        struct Hit
        {
            public int Id;
            public Rect Bounds;
            public Rect Body;
            public Vector2 Foot,World;
            // The projected box has up to six edges. Its vertical edges are
            // bounded by Body. The other two pairs clip off empty corners
            // when either the camera or the building has turned.
            public Vector2 NormalX,NormalZ;
            public float LimitX,LimitZ;
            static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y;
            static Vector2 Normal(Vector2 edge)
            {
                float length=(float)Math.Sqrt(edge.sqrMagnitude);
                return length<.0001f?Vector2.zero:new Vector2(-edge.y,edge.x)/length;
            }
            public void ProjectEdges(Vector2 x,Vector2 y,Vector2 z,float pad)
            {
                NormalX=Normal(x); NormalZ=Normal(z);
                LimitX=pad+Math.Abs(Dot(NormalX,y))+Math.Abs(Dot(NormalX,z));
                LimitZ=pad+Math.Abs(Dot(NormalZ,x))+Math.Abs(Dot(NormalZ,y));
            }
            public float Outside(Vector2 delta)=>Math.Max(0,Math.Max(
                Math.Abs(Dot(NormalX,delta))-LimitX,Math.Abs(Dot(NormalZ,delta))-LimitZ));
            public bool OnModel(Vector2 point,float scale)=>Body.Contains(point) &&
                Outside(AtlasBearing.Pixels(point-Body.center,scale))<=.0001f;
        }
        readonly List<GameObject> _contacts=new List<GameObject>();
        Mesh _contactMesh;
        Material _contactMaterial;
        int _contactCount;
        void PrepareContact()
        {
            if (_contactMesh==null)
            {
                var shader=Resources.Load<Shader>("ZhuluWorld/WorldContact");
                if(shader==null) return;
                _contactMaterial=new Material(shader){enableInstancing=true};
                _contactMesh=new Mesh {name="柔和接地影"};
                _contactMesh.vertices=new[]{new Vector3(-1,0,-1),new Vector3(1,0,-1),new Vector3(1,0,1),new Vector3(-1,0,1)};
                _contactMesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
                _contactMesh.triangles=new[]{0,2,1,0,3,2};
                _contactMesh.UploadMeshData(true);
            }
        }

        void Contact(Bounds b,Transform t,bool structure=false)
        {
            PrepareContact();
            if(_contactMesh==null) return;
            if(_contactCount==_contacts.Count)
            {
                var shadow=new GameObject("接地影"){layer=AtlasLayer};shadow.transform.SetParent(_root.transform,false);
                shadow.AddComponent<MeshFilter>().sharedMesh=_contactMesh;
                var renderer=shadow.AddComponent<MeshRenderer>();renderer.sharedMaterial=_contactMaterial;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                _contacts.Add(shadow);
            }
            var go=_contacts[_contactCount++];
            var size=Vector3.Scale(b.size,t.localScale);
            var gt=go.transform;
            var lp=t.localPosition+new Vector3(0,b.min.y*t.localScale.y+.015f,0);
            // Keep the soft contact under the projected eaves, slightly
            // away from the key light. Reuse the existing contact quad.
            if(structure) lp+=new Vector3(size.x*.11f,.016f,size.z*.09f);
            if (gt.localPosition!=lp) gt.localPosition=lp;
            if (gt.localRotation!=t.localRotation) gt.localRotation=t.localRotation;
            var ls=new Vector3(Mathf.Max(.7f*_realm.WorldUnit,size.x*.7f),1,Mathf.Max(.6f*_realm.WorldUnit,size.z*.65f));
            if (structure) ls=new Vector3(size.x*.87f,1,size.z*.84f);
            if (gt.localScale!=ls) gt.localScale=ls;
            if (!go.activeSelf) go.SetActive(true);
        }

        // IMGUI prepares a camera pass while displaying the preceding texture.
        // Keep picking, command lines and selection rings on the same frame as
        // the soldier, including the first frame after recruitment or a turn.
        sealed class UnitFrame
        {
            internal readonly List<Hit> Pawns=new();
            internal readonly List<Hit> Marchers=new();
            internal readonly List<RealmJob> Orders=new();
            internal readonly Dictionary<int,Vector2> Units=new();
            internal readonly Dictionary<RealmJob,Vector2> Columns=new();
            internal void Add(Hit hit)
            {
                Pawns.Add(hit);
                Units[hit.Id]=hit.World;
            }
            internal void Clear()
            {
                Pawns.Clear();Marchers.Clear();Orders.Clear();
                Units.Clear();Columns.Clear();
            }
        }
        UnitFrame _visibleUnits=new(),_nextUnits=new();
        List<Hit> _pawnHits=>_visibleUnits.Pawns;
        List<Hit> _marchHits=>_visibleUnits.Marchers;
        List<RealmJob> _marchOrders=>_visibleUnits.Orders;
        readonly List<Hit> _buildingHits=new List<Hit>();
        readonly List<(Hit Model,int Owner)> _enemyBuildings=new List<(Hit,int)>();
        readonly List<Hit> _siteHits=new List<Hit>();
        readonly List<Hit> _resourceHits=new List<Hit>();
        double _clock, _paintClock=-1;
        string _blueprint="base";
        int _pawnSelection=-1;
        readonly HashSet<int> _selectedPawnIds=new HashSet<int>(), _selectedBuildingIds=new HashSet<int>();
        readonly HashSet<int> _arrivalRings=new();
        RealmJob _markedAssault;
        bool _planning;
        public void SetSelections(IReadOnlyList<int> pawns,IReadOnlyList<int> buildings,RealmJob assault,bool planning)
        {
            bool changed=CopySelection(_selectedPawnIds,pawns);
            if(CopySelection(_selectedBuildingIds,buildings) || changed || planning!=_planning) _streamChanged=true;
            _planning=planning;

            // The order has changed to combat while the screen can still be
            // showing the final approach. Keep the rings only on those hits.
            // Never add a retired id to picking, commands or route rendering.
            if(assault!=null && (pawns.Count!=0 || buildings.Count!=0 || assault.Side!=_realm.Player || assault.LastExchange>0))
                assault=null;
            if(assault==_markedAssault)return;
            _markedAssault=assault;
            _arrivalRings.Clear();
            if(assault==null)return;
            for(int i=0;assault.Arrival(i) is WorldPawn p;i++)_arrivalRings.Add(p.Id);
        }

        internal bool ShowPawnRing(int id) => (_markedAssault!=null && _arrivalRings.Contains(id)) ||
            (_selectedPawnIds.Contains(id) && _realm.Pawn(id)!=null);

        // Called by IMGUI on layout, input and paint. Read the selection lists
        // by index to avoid boxed enumerators and rebuilding identical sets.
        static bool CopySelection(HashSet<int> current,IReadOnlyList<int> next)
        {
            bool same=current.Count==next.Count;
            for(int i=0;same && i<next.Count;i++) same=current.Contains(next[i]);
            if(same) return false;
            current.Clear();
            for(int i=0;i<next.Count;i++) current.Add(next[i]);
            return true;
        }
        public bool PawnVisible(int id) => _pawnHits.Exists(h=>h.Id==id && OnScreen(ScreenPoint(h.Foot),0));
        public bool BuildingVisible(int id)
        {
            // A rotated roof may still be visible when its pivot is below the viewport.
            foreach(var hit in _buildingHits)
                if(hit.Id==id && hit.Body.Overlaps(_requested)) return true;
            return false;
        }

        Hit ModelHit(int id,MeshFilter filter) => ModelHit(id,_art.ModelBounds(filter.sharedMesh),filter.transform);
        Hit ModelHit(int id,Bounds b,Transform t) =>
            ModelHit(id,b,t.localPosition,t.localRotation,t.localScale);
        Hit ModelHit(int id,Bounds b,Vector3 at,Quaternion rotation,Vector3 scale)
        {
            // The atlas projection is affine. Project the three half axes
            // once instead of fetching the transform for every box corner.
            var center=at+rotation*Vector3.Scale(b.center,scale);
            var half=Vector3.Scale(b.extents,scale);
            var mid=Project(new Vector2(center.x,-center.z),center.y);
            var span=Vector2.zero;
            Vector2 x=default,y=default,z=default;
            for(int i=0;i<3;i++)
            {
                var axis=rotation*(i==0?new Vector3(half.x,0,0):i==1?new Vector3(0,half.y,0):new Vector3(0,0,half.z));
                var offset=Project(new Vector2(center.x+axis.x,-center.z-axis.z),center.y+axis.y)-mid;
                var pixel=AtlasBearing.Pixels(offset,_scale);
                if(i==0)x=pixel;else if(i==1)y=pixel;else z=pixel;
                span.x+=Math.Abs(offset.x);
                span.y+=Math.Abs(offset.y);
            }
            var min=mid-span;
            var max=mid+span;
            var pad=AtlasBearing.Units(new Vector2(4,4),_scale);
            var rect=Rect.MinMaxRect(min.x-pad.x,min.y-pad.y,max.x+pad.x,max.y+pad.y);
            var size=Vector2.Max(rect.size,AtlasBearing.Units(new Vector2(52,52),_scale));
            var position=new Vector2(at.x,-at.z);
            var hit=new Hit {Id=id,Body=rect,Bounds=new Rect(rect.center-size*.5f,size),World=position,Foot=Project(position,at.y)};
            hit.ProjectEdges(x,y,z,4);
            return hit;
        }

        // At zero facing the silhouette relative to its foot is constant
        // across the search. Reuse the exact preview transform when loaded.
        internal Rect PreviewOffsets(string kind)
        {
            string name=BuildingModel(kind);
            float size=BuildingScale(kind);
            var mesh=_art?.MeshFor(name,size);
            if(mesh!=null)
            {
                var hit=ModelHit(-1,_art.ModelBounds(mesh),Vector3.zero,Quaternion.identity,ModelSize(name,size));
                var box=hit.Body;
                box.position-=hit.Foot;
                return box;
            }
            // The first request can precede the streamed model by a few frames.
            float r=kind=="base"?4.2f:RealmState.BuildingRadius(kind)+.4f;
            return new Rect(-r,-3.4f*r,2*r,4.4f*r);
        }

        internal bool PreviewObstructed(Rect area)
        {
            bool Overlap(List<Hit> hits)
            {
                foreach(var hit in hits)if(area.Overlaps(hit.Body))return true;
                return false;
            }
            return Overlap(_siteHits) || Overlap(_buildingHits) || Overlap(_resourceHits);
        }

        Hit BuildingHit(int id,MeshFilter filter)
        {
            var hit=ModelHit(id,filter);
            hit.Bounds=BuildingTarget(hit.Body,_scale);
            return hit;
        }

        // Touch padding is in HUD units. Keep the visible body separate so
        // adjacent targets always win over the invisible extension.
        static Rect BuildingTarget(Rect body,float scale)
        {
            var size=AtlasBearing.Pixels(new Vector2(body.width,body.height),scale);
            size=AtlasBearing.Units(new Vector2(Math.Max(76,size.x+36),Math.Max(76,size.y+36)),scale);
            return new Rect(body.center.x-size.x*.5f,body.center.y-size.y*.5f,size.x,size.y);
        }

        readonly List<Hit> _resourceLabels=new List<Hit>(3);
        readonly List<Hit> _buildingLabels=new List<Hit>();
        readonly List<Hit> _campLabels=new List<Hit>(1); // Unfounded, legacy saves only.
        readonly List<Hit> _siteLabels=new();
        void AddLabelHit(List<Hit> hits,int id,Vector2 screen,float width)
        {
            if(!OnScreen(screen,0)) return;
            var center=_center+AtlasBearing.Units(screen-_middle,_scale);
            var size=AtlasBearing.Units(new Vector2(width,26),_scale);
            hits.Add(new Hit {Id=id,Bounds=new Rect(center-size*.5f,size)});
        }

        int Pick(List<Hit> hits,Vector2 point,bool body=false)
        {
            float best=float.MaxValue;
            int found=-1;
            foreach (var h in hits)
            {
                if (!(body?h.OnModel(point,_scale):h.Bounds.Contains(point))) continue;
                var delta=point-h.Bounds.center;
                float distance=AtlasBearing.Pixels(delta,_scale).sqrMagnitude;
                if (distance<best) { best=distance; found=h.Id; }
            }
            return found;
        }
        // Resolve once across all targets. A real body wins over any padding.
        // Between padded hits use distance to the nearest edge, then the center.
        public (int Pawn,int Building,int Site,int Resource) PickTargets(Vector2 point) =>
            ResolveTargets(point,null,out _);

        (int Pawn,int Building,int Site,int Resource) ResolveTargets(Vector2 point,List<Hit> marches,out int member)
        {
            member=-1;
            if(_placing) return (-1,-1,-1,-1);
            int named=Pick(_buildingLabels,point);
            if(named>=0) return (-1,named,-1,-1);
            named=Pick(_campLabels,point);
            if(named<0)named=Pick(_siteLabels,point);
            if(named>=0) return (-1,-1,named,-1);
            named=Pick(_resourceLabels,point);
            if(named>=0) return (-1,-1,-1,named);

            int id=-1;
            List<Hit> winner=null;
            float bestEdge=float.MaxValue,bestCenter=float.MaxValue;
            bool exact=false;
            void Consider(List<Hit> hits)
            {
                foreach(var hit in hits)
                {
                    if(!hit.Bounds.Contains(point)) continue;
                    var rect=hit.Body;
                    var delta=point-rect.center;
                    var offset=AtlasBearing.Pixels(delta,_scale);
                    float outside=hit.Outside(offset);
                    bool body=rect.Contains(point) && outside<=.0001f;
                    if(!body && exact)continue;
                    float edge=body?0:AtlasBearing.Pixels(new Vector2(
                        Math.Max(0,Math.Abs(delta.x)-rect.width*.5f),
                        Math.Max(0,Math.Abs(delta.y)-rect.height*.5f)),_scale).sqrMagnitude;
                    edge=Math.Max(edge,outside*outside);
                    float center=offset.sqrMagnitude;
                    if(body==exact && (edge>bestEdge || (edge==bestEdge && center>=bestCenter))) continue;
                    winner=hits; id=hit.Id; exact=body; bestEdge=edge; bestCenter=center;
                }
            }
            Consider(_pawnHits);
            Consider(_buildingHits);
            Consider(_siteHits);
            Consider(_resourceHits);
            if(marches!=null)
            {
                Consider(marches);
                if(winner==marches)member=id;
            }
            return (winner==_pawnHits?id:-1,winner==_buildingHits?id:-1,
                    winner==_siteHits?id:-1,winner==_resourceHits?id:-1);
        }
        public int PickPawn(Vector2 point) => PickTargets(point).Pawn;
        public int PickSite(Vector2 point) => PickTargets(point).Site;
        public int PickBuilding(Vector2 point) => PickTargets(point).Building;
        public int PickResource(Vector2 point) => PickTargets(point).Resource;

        public int PickEnemyMarch(Vector2 point)
        {
            if(_placing || _realm==null || _realm.Jobs==null) return -1;
            var near=ResolveTargets(point,_marchHits,out int member);
            if(near.Pawn>=0 || near.Building>=0 || near.Site>=0 || near.Resource>=0)return -1;
            if(member<0 || !_marchHits[member].OnModel(point,_scale))
                foreach(var building in _enemyBuildings)
                    if(building.Model.OnModel(point,_scale))return -1;
            // The job list can change between rendering and touch-up. Resolve
            // by identity and recheck visibility instead of reusing its index.
            if(member>=0)
            {
                var target=_marchOrders[member];
                return target.Side!=_realm.Player && target.Number>0 && (target.Kind is "move" or "aid") &&
                    MarchVisible(target)?_realm.Jobs.IndexOf(target):-1;
            }
            // Distant armies are represented by a single map symbol.
            int best=-1;
            float bestD=38f*38f;
            for(int i=0;i<_realm.Jobs.Count;i++)
            {
                var j=_realm.Jobs[i];
                if(j.Side==_realm.Player || (j.Kind!="move" && j.Kind!="aid") || j.Number<=0 ||
                    !MarchVisible(j) || _marchOrders.Contains(j)) continue;
                var foot=WatchFoot(DisplayedMarch(j),out _);
                float d=AtlasBearing.Pixels(foot-point,_scale).sqrMagnitude;
                if(d<bestD){ bestD=d; best=i; }
            }
            return best;
        }

        public bool PickEnemyBuilding(Vector2 point,out int powerIdx,out int buildingId)
        {
            powerIdx=buildingId=-1;
            if(_placing || _realm==null || _realm.Powers==null) return false;
            if(Pick(_buildingLabels,point)>=0 || Pick(_campLabels,point)>=0 ||
                Pick(_siteLabels,point)>=0 || Pick(_resourceLabels,point)>=0) return false;
            bool exactOnly=Pick(_buildingHits,point,true)>=0 || Pick(_siteHits,point,true)>=0 ||
                           Pick(_pawnHits,point,true)>=0 || Pick(_resourceHits,point,true)>=0;
            float best=float.MaxValue;
            bool exact=false;
            foreach(var entry in _enemyBuildings)
            {
                var hit=entry.Model;
                if(!hit.Bounds.Contains(point)) continue;
                bool body=hit.OnModel(point,_scale);
                if(!body && (exactOnly || exact)) continue;
                int i=entry.Owner;
                if((uint)i>=_realm.Powers.Count || i==_realm.Player) continue;
                var f=_realm.Powers[i];
                if(!f.Active || f.Town==null || !InSight(f.Capital)) continue;
                float d=AtlasBearing.Pixels(hit.Body.center-point,_scale).sqrMagnitude;
                if(body==exact && d>=best) continue;
                bool valid=false;
                foreach(var b in f.Town)
                    if(b.Id==hit.Id && b.Ready && b.Health>0 && !RealmState.IsClearing(b.Kind))
                    { valid=true; break; }
                if(!valid) continue;
                best=d; exact=body; powerIdx=i; buildingId=hit.Id;
            }
            return powerIdx>=0;
        }

        // Test only visible meshes on touch. This catches a canopy above the
        // trunk without turning a move over hidden distant grass into work.
        public int PickClearable(Vector2 point)
        {
            if(_art==null || !_realm.CanOpenLand || Overview) return -1;
            int found=-1;
            float best=float.MaxValue;
            for(int i=0;i<_art.VisibleScenery;i++)
            {
                var filter=_art.VisibleProp(i);
                if(filter==null || filter.sharedMesh==null) continue;
                var pos=filter.transform.localPosition;
                int key=_realm.PickObstacle(pos.x,-pos.z);
                if(key<0 || Mathf.Abs(RealmState.PropX(key)-pos.x)>.126f ||
                    Mathf.Abs(RealmState.PropY(key)+pos.z)>.126f) continue;
                var hit=ModelHit(key,filter);
                if(!hit.Body.Contains(point)) continue;
                float score=AtlasBearing.Pixels(point-hit.Body.center,_scale).sqrMagnitude;
                if(score<best) {best=score;found=key;}
            }
            return found;
        }

        public bool TraversableGround(float x,float y)
        {
            if(_art==null || _realm.TerrainBlocked(x,y))return false;
            // Unloaded tiles have no renderer heights. Use the same immutable
            // terrain map as the host for both near and remote destinations.
            if(_realm.ActiveTerrain?.RoadCoverage!=null) return true;
            float h=_art.WalkingHeight(x,y,0);
            return h>=.12f&&Math.Abs(_art.WalkingHeight(x+1,y,h)-_art.WalkingHeight(x-1,y,h))<=3&&
                Math.Abs(_art.WalkingHeight(x,y+1,h)-_art.WalkingHeight(x,y-1,h))<=3;
        }

        public float[] Route(WorldPawn pawn,Vector2 target)
        {
            if (_art==null) return null;
            _realm.PawnPosition(pawn,_realm.Time,out float sx,out float sy);
            float ex=target.x,ey=target.y;
            return WorldRouting.Find(sx,sy,ex,ey,(x,y)=>
            {
                if (_realm.TerrainBlocked(x,y) || _realm.ForeignObstacle(x,y) || _realm.ObstacleAt(x,y)) return false;
                if (_realm.HasCampaignPlots && _realm.InCapitalFootprint(x,y)) return false;
                if(!TraversableGround(x,y))return false;
                bool endpoint=(x-ex)*(x-ex)+(y-ey)*(y-ey)<9;
                if (!endpoint)
                {
                    float radius=_realm.SiteRadius*.22f;
                    // A unit can start at the door of its previous destination.
                    // Let it leave that footprint without exempting nearby buildings.
                    bool Blocked(float bx,float by,float limit)
                    {
                        float d=(x-bx)*(x-bx)+(y-by)*(y-by);
                        if(d>=limit) return false;
                        float start=(sx-bx)*(sx-bx)+(sy-by)*(sy-by);
                        return start>=limit || d<start;
                    }
                    foreach (var b in _realm.Buildings)
                    {
                        if(RealmState.IsClearing(b.Kind) || b.Kind=="trap" || (b.Kind=="gate" && !b.Shut)) continue;
                        float clearance=_realm.Empire && _realm.HasCampaignPlots ? RealmState.BuildingRadius(b.Kind) : radius;
                        if(Blocked(b.X,b.Y,clearance*clearance)) return false;
                    }
                    if (_realm.Local.Founded && Blocked(_realm.Local.HomeX,_realm.Local.HomeY,radius*radius*3)) return false;
                }
                return true;
            },Mathf.Max(.4f,2*_realm.WorldUnit),_realm.Width,_realm.WorldHeight,_realm.ActiveTerrain,_realm.ClearCapital);
        }

        public Vector2 GroundPoint(Vector2 point)
        {
            Vector2 sample=Bearing.Inverse(point);
            for (int i=0;i<10;i++)
            {
                sample.x=Mathf.Clamp(sample.x,0,_realm.Width-.01f);
                sample.y=Mathf.Clamp(sample.y,0,_realm.WorldHeight-.01f);
                var next=Bearing.Inverse(new Vector2(point.x,point.y+Slope*Height(sample.x,sample.y,0)));
                if((next-sample).sqrMagnitude<.000001f) break;
                sample=next;
            }
            return new Vector2(Mathf.Clamp(sample.x,0,_realm.Width-.01f),
                Mathf.Clamp(sample.y,0,_realm.WorldHeight-.01f));
        }

        float BuildingScale(string kind)
        {
            if(kind=="base") return _realm.HasCampaignPlots
                ? (_realm.Empire ? WorldArt.KeepDisplayScale : 1f) : CapitalSize[_realm.WorldIndex];
            if(!_realm.Empire || !_realm.HasCampaignPlots) return _realm.SiteRadius*.045f;
            return WorldArt.PlotDisplayScale(kind);
        }

        readonly Dictionary<int,WorldBuilding> _visibleBuildings=new Dictionary<int,WorldBuilding>();
        void DirectBuildings()
        {
            _visibleBuildings.Clear();
            if (!_realm.DirectControl || !_art.Detailed || Overview) return;
            foreach (var b in _realm.Buildings)
            {
                if(b.ClearDue>0) continue;
                if(!Bearing.NearView(_requested,b.X,b.Y)) continue;
                var at=new Vector3(b.X,Height(b.X,b.Y,0),-b.Y);
                bool palace=b.Kind=="base" && _realm.HasCampaignPlots;
                float padding=Mathf.Max(80,(palace?18:7)*_scale);
                if (!OnScreen(ScreenPoint(Project(new Vector2(b.X,b.Y),at.y)),padding)) continue;
                int first=_used;
                float size=BuildingScale(b.Kind);
                Instance(BuildingModel(b.Kind),at,size*(b.Ready || palace ? 1 : .78f),PreviewFacing>=0&&b.Kind=="stakes"&&_selectedBuildingIds.Contains(b.Id)?PreviewFacing:b.Facing,true);
                if (_used>first)
                {
                    _visibleBuildings[b.Id]=b;
                    _buildingHits.Add(BuildingHit(b.Id,_instances[_used-1]));
                }
            }
        }

        public bool HasGroundRoute => _routeCount>0;

        // On capture the previous picking buffer still holds battle slots. The
        // new command card already belongs to the survivors. Follow their walk
        // from the handoff through the settling step, even while panning away.
        internal bool EnteringGarrison(WorldPawn p) =>
            p.Soldiers==0 && p.Order==WorldPawnOrder.Idle &&
            _actors.TryGetValue(p.Id,out var a) && a.Pawn==p && a.Occupation.InProgress(_clock);

        public Vector2 DisplayedPawn(WorldPawn p)
        {
            if(_visibleUnits.Units.TryGetValue(p.Id,out var at))return at;
            _realm.PawnPosition(p,_crossings.Clock(p,_clock),out float x,out float y);
            return new Vector2(x,y);
        }

        public Vector2 DisplayedMarch(RealmJob job)
        {
            if(_visibleUnits.Columns.TryGetValue(job,out var at))return at;
            _realm.FieldPosition(job,_crossings.Clock(job,_clock),out float x,out float y);
            return new Vector2(x,y);
        }

        public void DrawMarchCounts()
        {
            for(int i=0;i<_marchOrders.Count;i++)
            {
                var job=_marchOrders[i];
                if(job.Number<=0 || job.Side==_realm.Player || !MarchVisible(job) || _marchOrders.IndexOf(job)!=i)continue;
                var box=_marchHits[i].Body;
                for(int j=i+1;j<_marchOrders.Count;j++)
                    if(_marchOrders[j]==job && _marchHits[j].Body.yMin<box.yMin)box=_marchHits[j].Body;
                var at=ScreenPoint(new Vector2(box.center.x,box.yMin))-Vector2.up*12;
                if(OnScreen(at,0))Label(at,job.Number+" 人",new Color32(255,210,186,255));
            }
        }

        void DirectModels()
        {
            foreach (var p in _realm.Pawns)
            {
                _realm.PawnPosition(p,_crossings.Clock(p,_clock),out float x,out float y);
                Vector3 direction=default;
                if(p.Order==WorldPawnOrder.Attack && p.Soldiers>0 && (uint)p.TargetSite<_realm.Cells.Count &&
                    _realm.Cells[p.TargetSite].Garrison>0 && _realm.Cells[p.TargetSite].Owner!=_realm.Player)
                {
                    if(!_forming.ContainsKey(p.TargetSite))FormParty(_realm.Cells[p.TargetSite]);
                    if(_approaching.TryGetValue(p.Id,out var lane))
                    {
                        float left=LegLength(p)*(1-_realm.PawnProgress(p,_clock));
                        float t=CombatSlot.Approach(left,lane.Span);
                        if(t>0)
                        {
                            var point=Vector3.Lerp(lane.Start,lane.Stop,t);
                            x=point.x;y=-point.z;
                            direction=t>.96f?lane.Facing:Aim(lane.Start,lane.Stop,lane.Facing);
                        }
                    }
                }
                float regroup=-1;
                if(_actors.TryGetValue(p.Id,out var actor) && actor.Occupation.Active)
                {
                    var point=new Vector2(x,y);
                    if(actor.Pawn==p && actor.Occupation.Sample(_clock,ref point,out var toward,out float step))
                    {
                        if(step>0 && actor.Model.Root.activeSelf)
                        {
                            var previous=actor.Model.Root.transform.localPosition;
                            var delta=point-new Vector2(previous.x,-previous.z);
                            if(delta.sqrMagnitude>.000001f)toward=delta;
                        }
                        x=point.x;y=point.y;
                        direction=new Vector3(toward.x,0,-toward.y);
                        regroup=step;
                    }
                    else actor.Occupation=default;
                }
                float ground=_art.FootHeight(x,y,0);
                if (!OnScreen(ScreenPoint(Project(new Vector2(x,y),ground)),Mathf.Max(80,LocalScale*_scale*9f))) continue;
                DrawActor(p,x,y,ground,direction,regroup);
            }
        }

        void DirectOverlay()
        {
            foreach(var b in _realm.Buildings)
            {
                if(b.ClearDue<=0) continue;
                var point=ScreenPoint(PreviewFoot(new Vector2(b.X,b.Y)));
                if(!OnScreen(point,30)) continue;
                var worker=_realm.Pawn(b.Worker);
                bool walking=worker!=null && worker.Arrives>_realm.Time;
                GroundRing(point,Mathf.Max(9,_scale*(b.Kind=="clear"?6:1)),Gold,2);
                Label(point-Vector2.up*22,(walking?"赶路 ":"清障 ")+((walking?worker.Arrives:b.ClearDue)-_realm.Time)+"秒",Gold);
            }
            foreach (var hit in _pawnHits)
            {
                if(!ShowPawnRing(hit.Id))continue;
                var point=ScreenPoint(hit.Foot);
                GroundRing(point,Mathf.Max(12,_scale*(_art?.Scale??1)*1.5f),Jade,2.5f);
            }
            foreach (var hit in _buildingHits)
            {
                if(!_visibleBuildings.TryGetValue(hit.Id,out var b)) continue;
                if (b==null) continue;
                if (_selectedBuildingIds.Contains(b.Id)) GroundRing(ScreenPoint(hit.Foot),Mathf.Max(18,_scale*(_art?.Scale??1)*4),Jade,2.5f);
                if(b.Ready && _realm.Empire && _selectedBuildingIds.Contains(b.Id) && b.Kind=="tower"){
                    GroundRing(ScreenPoint(hit.Foot),16*_scale,Jade,2);
                    GroundRing(ScreenPoint(hit.Foot),8*_scale,Gold,2);
                }
                if(PreviewFacing>=0 && b.Kind=="stakes" && _selectedBuildingIds.Contains(b.Id))
                    DrawRotationGuides(new Vector2(b.X,b.Y),PreviewFacing,Mathf.Max(18,_scale*(_art?.Scale??1)*4),Gold);
                if(b.Ready && _realm.Empire && (ShowBuildingNames || _selectedBuildingIds.Contains(b.Id)))Label(ScreenPoint(hit.Foot)+Vector2.up*42,RealmState.WorldBuildName(b.Kind),Gold,true,buildingId:b.Id);
                if (b.Ready) continue;
                Label(ScreenPoint(hit.Foot)+Vector2.down*16,"施工 "+Math.Max(0,b.Due-_realm.Time)+"秒",Gold,buildingId:b.Id);
            }
            DrawRallyFlags();
        }

        void DrawRallyFlags()
        {
            if(!_realm.Empire || _realm.WatchWorld || Overview) return;
            foreach(var b in _realm.Buildings)
            {
                if(!b.Ready || !b.RallyEnabled) continue;
                var flagPos=ScreenPoint(PreviewFoot(new Vector2(b.RallyX,b.RallyY)));
                if(!OnScreen(flagPos,48)) continue;
                bool focused=_selectedBuildingIds.Contains(b.Id);
                if(focused)
                {
                    var homePos=ScreenPoint(PreviewFoot(new Vector2(b.X,b.Y)));
                    Line(homePos,flagPos,2f,new Color(Gold.r,Gold.g,Gold.b,.72f));
                }
                DrawRallyFlag(flagPos,focused,b.RallyGroup);
            }
        }

        void DrawRallyFlag(Vector2 foot,bool focused,int group)
        {
            float ring=Mathf.Clamp(_scale*.9f,7f,15f);
            GroundRing(foot,ring,focused?Gold:new Color(Gold.r,Gold.g,Gold.b,.75f),focused?2.2f:1.6f);
            float poleH=focused?34f:27f;
            Vector2 top=foot+Vector2.down*poleH;
            Line(foot,top,focused?3f:2.4f,new Color32(106,56,22,255));
            float wave=Mathf.Sin(Time.unscaledTime*4.2f+foot.x*.05f)*2.2f;
            float fw=focused?20f:16f, fh=focused?13f:11f;
            Vector2 tip=new Vector2(top.x+fw,top.y+fh*.5f+wave);
            Vector2 low=new Vector2(top.x,top.y+fh);
            Color cloth=new Color32(218,52,32,245);
            for(int i=0;i<=5;i++)
            {
                float t=i/5f;
                Vector2 left=Vector2.Lerp(top+Vector2.up*1,low,t);
                Vector2 right=Vector2.Lerp(top+Vector2.up*1,tip,t<.5f?t*2:1-(t-.5f)*2);
                Line(left,new Vector2(Mathf.Lerp(left.x,tip.x,1-Mathf.Abs(t-.5f)*1.9f),Mathf.Lerp(left.y,tip.y,.4f)),2.6f,cloth);
            }
            Line(top+Vector2.up*1,tip,1.8f,Gold);
            Line(tip,low,1.8f,Gold);
            Circle(top,focused?3.4f:2.6f,Gold,0);
            if(focused) Label(top+Vector2.down*14,group>0?$"集结点 · {group}队":"集结点",Gold,true);
        }
    }
}
