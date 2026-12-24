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
            public int Id,Power;
            public WorldBuilding Building;
            public AtlasVolume Volume;
            public Rect Bounds;
            public Rect Body;
            public Vector2 Foot;
        }
        readonly List<GameObject> _contacts=new List<GameObject>();
        Mesh _contactMesh;
        Material _contactMaterial;
        int _contactCount;
        void Contact(MeshFilter model) => Contact(model.sharedMesh.bounds,model.transform);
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

        void Contact(Bounds b,Transform t)
        {
            if(_scale*LocalScale<3 && _scale<4) return;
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
            if (gt.localPosition!=lp) gt.localPosition=lp;
            if (gt.localRotation!=t.localRotation) gt.localRotation=t.localRotation;
            var ls=new Vector3(Mathf.Max(.7f*_realm.WorldUnit,size.x*.7f),1,Mathf.Max(.6f*_realm.WorldUnit,size.z*.65f));
            if (gt.localScale!=ls) gt.localScale=ls;
            if (!go.activeSelf) go.SetActive(true);
        }

        readonly List<Hit> _pawnHits=new List<Hit>();
        readonly List<Hit> _buildingHits=new List<Hit>();
        readonly List<Hit> _townHits=new List<Hit>();
        readonly List<Hit> _buildingLabels=new List<Hit>();
        readonly List<Hit> _siteHits=new List<Hit>();
        readonly List<Hit> _resourceHits=new List<Hit>();
        double _clock, _paintClock=-1;
        string _blueprint="base";
        int _pawnSelection=-1;
        readonly HashSet<int> _selectedPawnIds=new HashSet<int>(), _selectedBuildingIds=new HashSet<int>();
        public void SetSelections(IReadOnlyList<int> pawns,IReadOnlyList<int> buildings)
        {
            bool changed=CopySelection(_selectedPawnIds,pawns);
            if(CopySelection(_selectedBuildingIds,buildings) || changed) _streamChanged=true;
        }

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
            // Only instances intersecting this viewport enter the list. A visible
            // roof still counts when its ground pivot is beyond the lower edge.
            foreach(var hit in _buildingHits) if(hit.Id==id) return true;
            return false;
        }

        AtlasVolume Volume(Bounds bounds,Vector3 at,Quaternion rotation,Vector3 scale)
        {
            var right=rotation*Vector3.right;
            var center=at+rotation*Vector3.Scale(bounds.center,scale);
            var r=Vector3.Scale(bounds.extents,scale);
            return new AtlasVolume(Project(new Vector2(center.x,-center.z),center.y),
                Bearing.Cos*right.x+Bearing.Sin*right.z,Bearing.Sin*right.x-Bearing.Cos*right.z,
                r.x,r.z,Slope*r.y,_scale);
        }

        Hit ModelHit(int id,MeshFilter filter) => ModelHit(id,filter.sharedMesh.bounds,filter.transform);
        Hit ModelHit(int id,Bounds b,Transform t)
        {
            var at=t.localPosition;
            var shape=Volume(b,at,t.localRotation,t.localScale);
            return new Hit {Id=id,Volume=shape,Body=shape.Body,Bounds=shape.Bounds,
                Foot=Project(new Vector2(at.x,-at.z),at.y)};
        }

        readonly List<Hit> _resourceLabels=new List<Hit>(3);
        readonly List<Hit> _campLabels=new List<Hit>(1);
        void AddLabelHit(List<Hit> hits,int id,Vector2 screen,float width)
        {
            if(!OnScreen(screen,0)) return;
            var center=_center+AtlasBearing.Units(screen-_middle,_scale);
            var size=AtlasBearing.Units(new Vector2(width,26),_scale);
            hits.Add(new Hit {Id=id,Bounds=new Rect(center-size*.5f,size)});
        }

        bool Nearest(List<Hit> hits,Vector2 point,bool body,ref float best,ref Hit winner)
        {
            bool changed=false;
            foreach(var h in hits)
            {
                if(!(body?h.Body:h.Bounds).Contains(point)) continue;
                if(h.Volume.Body.width>0 && !h.Volume.Contains(point,body)) continue;
                float score=AtlasBearing.Pixels(point-h.Bounds.center,_scale).sqrMagnitude;
                if(score>=best) continue;
                best=score; winner=h; changed=true;
            }
            return changed;
        }

        int Pick(List<Hit> hits,Vector2 point,bool body=false)
        {
            float best=float.MaxValue;
            Hit winner=default;
            return Nearest(hits,point,body,ref best,ref winner) ? winner.Id : -1;
        }

        // Resolve all static targets together. A tiny target's touch margin
        // cannot displace another building's body or a visible text label.
        List<Hit> PickStructure(Vector2 point,out Hit winner,bool exact=false)
        {
            winner=default;
            if(_placing) return null;
            float best=float.MaxValue;
            if(Nearest(_buildingLabels,point,false,ref best,ref winner)) return _buildingHits;
            if(Nearest(_campLabels,point,false,ref best,ref winner)) return _siteHits;
            if(Nearest(_resourceLabels,point,false,ref best,ref winner)) return _resourceHits;
            for(int pass=0;pass<(exact?1:2);pass++)
            {
                List<Hit> result=null;
                if(Nearest(_buildingHits,point,pass==0,ref best,ref winner)) result=_buildingHits;
                if(Nearest(_townHits,point,pass==0,ref best,ref winner)) result=_townHits;
                if(Nearest(_siteHits,point,pass==0,ref best,ref winner)) result=_siteHits;
                if(Nearest(_resourceHits,point,pass==0,ref best,ref winner)) result=_resourceHits;
                if(result!=null) return result;
            }
            return null;
        }

        public int PickPawn(Vector2 point)
        {
            if(_placing || Pick(_buildingLabels,point)>=0 || Pick(_campLabels,point)>=0 || Pick(_resourceLabels,point)>=0) return -1;
            int body=Pick(_pawnHits,point,true);
            if(body>=0) return body;
            return PickStructure(point,out _,true)!=null ? -1 : Pick(_pawnHits,point);
        }
        public int PickEnemyMarch(Vector2 point)
        {
            if(_placing || _realm==null || _realm.Jobs==null) return -1;
            int best=-1;
            // The caller already supplies a map projection, not a GUI pixel.
            if(PickStructure(point,out _,true)!=null) return -1;
            float bestD=24f*24f;
            for(int i=0;i<_realm.Jobs.Count;i++)
            {
                var j=_realm.Jobs[i];
                if(j.Side==_realm.Player || (j.Kind!="move" && j.Kind!="aid") || j.Number<=0) continue;
                if(!MarchVisible(j)) continue;
                _realm.FieldPosition(j,_clock,out float mx,out float my);
                var foot=WatchFoot(new Vector2(mx,my),out _);
                float d=AtlasBearing.Pixels(foot-point,_scale).sqrMagnitude;
                if(d<bestD){ bestD=d; best=i; }
            }
            return best;
        }

        public bool PickEnemyBuilding(Vector2 point,out int powerIdx,out int buildingId)
        {
            powerIdx=buildingId=-1;
            if(PickStructure(point,out var hit)!=_townHits || (uint)hit.Power>=_realm.Powers.Count) return false;
            var f=_realm.Powers[hit.Power];
            if(!f.Active || hit.Power==_realm.Player || !InSight(f.Capital) ||
                hit.Building.Health<=0 || !hit.Building.Ready || f.Town==null || !f.Town.Contains(hit.Building)) return false;
            powerIdx=hit.Power;
            buildingId=hit.Id;
            return true;
        }

        public int PickBuilding(Vector2 point) =>
            PickStructure(point,out var hit)==_buildingHits ? hit.Id : -1;
        public int PickSiteTarget(Vector2 point) =>
            PickStructure(point,out var hit,true)==_siteHits ? hit.Id : -1;
        public int PickSite(Vector2 point) =>
            PickStructure(point,out var hit)==_siteHits ? hit.Id : -1;
        public int PickResource(Vector2 point) =>
            PickStructure(point,out var hit)==_resourceHits ? hit.Id : -1;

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
                if(!hit.Volume.Contains(point,true)) continue;
                float score=AtlasBearing.Pixels(point-hit.Body.center,_scale).sqrMagnitude;
                if(score<best) {best=score;found=key;}
            }
            return found;
        }

        public bool TraversableGround(float x,float y)
        {
            if(_art==null)return false;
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
                if (_realm.Flooded(x,y) || _realm.ForeignObstacle(x,y) || _realm.ObstacleAt(x,y)) return false;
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
            },Mathf.Max(.4f,2*_realm.WorldUnit),_realm.Width,_realm.WorldHeight);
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
                ? (_realm.Empire ? RealmState.KeepScale : 1f) : CapitalSize[_realm.WorldIndex];
            if(!_realm.Empire || !_realm.HasCampaignPlots) return _realm.SiteRadius*.045f;
            return RealmState.SiteScale(kind);
        }

        void DirectBuildings()
        {
            foreach(var b in _realm.Buildings)
            {
                if(b.ClearDue>0 || b.Health<=0 || RealmState.IsClearing(b.Kind) ||
                    !AtlasVolume.MayOverlap(Bearing,_requested,b.X,b.Y,24)) continue;
                var at=new Vector3(b.X,Height(b.X,b.Y,0),-b.Y);
                bool palace=b.Kind=="base" && _realm.HasCampaignPlots;
                int first=_used;
                float size=BuildingScale(b.Kind)*(b.Ready || palace ? 1 : .78f);
                int yaw=PreviewFacing>=0 && b.Kind=="stakes" && _selectedBuildingIds.Contains(b.Id) ? PreviewFacing : b.Facing;
                Instance(BuildingModel(b.Kind),at,size,yaw,true);
                if (_used<=first) continue;
                var hit=ModelHit(b.Id,_instances[first]);
                hit.Building=b;
                _buildingHits.Add(hit);
            }
        }

        void DirectModels()
        {
            foreach (var p in _realm.Pawns)
            {
                _realm.PawnPosition(p,_clock,out float x,out float y);
                if(!AtlasVolume.MayOverlap(Bearing,_requested,x,y,Mathf.Max(12,80/_scale))) continue;
                float ground=_art.FootHeight(x,y,0);
                if (!OnScreen(ScreenPoint(Project(new Vector2(x,y),ground)),Mathf.Max(80,LocalScale*_scale*9f))) continue;
                DrawActor(p,x,y,ground);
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
                if (!_selectedPawnIds.Contains(hit.Id)) continue;
                var p=_realm.Pawn(hit.Id);
                if (p==null) continue;
                var point=ScreenPoint(hit.Foot);
                GroundRing(point,Mathf.Max(12,_scale*(_art?.Scale??1)*1.5f),Jade,2.5f);
            }
            foreach (var hit in _buildingHits)
            {
                var b=hit.Building;
                if (b==null) continue;
                if (_selectedBuildingIds.Contains(b.Id)) GroundRing(ScreenPoint(hit.Foot),Mathf.Max(18,_scale*(_art?.Scale??1)*4),Jade,2.5f);
                if(b.Ready && _realm.Empire && _selectedBuildingIds.Contains(b.Id) && b.Kind=="tower"){
                    GroundRing(ScreenPoint(hit.Foot),16*_scale,Jade,2);
                    GroundRing(ScreenPoint(hit.Foot),8*_scale,Gold,2);
                }
                if(PreviewFacing>=0 && b.Kind=="stakes" && _selectedBuildingIds.Contains(b.Id))
                    DrawRotationGuides(new Vector2(b.X,b.Y),PreviewFacing,Mathf.Max(18,_scale*(_art?.Scale??1)*4),Gold);
                if(b.Ready && (!_realm.Empire || !ShowBuildingNames && !_selectedBuildingIds.Contains(b.Id))) continue;
                string title=b.Ready ? RealmState.WorldBuildName(b.Kind) : "施工 "+Math.Max(0,b.Due-_realm.Time)+"秒";
                var anchor=ScreenPoint(hit.Body.center);
                anchor.y=Mathf.Max(11,ScreenPoint(hit.Body.min).y-13);
                Label(anchor,title,Gold,true);
                AddLabelHit(_buildingLabels,b.Id,anchor,14*title.Length+31);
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
