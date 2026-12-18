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
            public Vector2 Foot;
        }
        readonly List<GameObject> _contacts=new List<GameObject>();
        Mesh _contactMesh;
        Material _contactMaterial;
        int _contactCount;
        void Contact(MeshFilter model) => Contact(model.sharedMesh.bounds,model.transform);
        void Contact(Bounds b,Transform t)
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
            go.transform.localPosition=t.localPosition+new Vector3(0,b.min.y*t.localScale.y+.015f,0);
            go.transform.localRotation=t.localRotation;
            go.transform.localScale=new Vector3(Mathf.Max(.7f*_realm.WorldUnit,size.x*.7f),1,Mathf.Max(.6f*_realm.WorldUnit,size.z*.65f));
            go.SetActive(true);
        }

        readonly List<Hit> _pawnHits=new List<Hit>();
        readonly List<Hit> _buildingHits=new List<Hit>();
        readonly List<Hit> _siteHits=new List<Hit>();
        readonly List<Hit> _resourceHits=new List<Hit>();
        double _clock, _paintClock=-1;
        string _blueprint="base";
        int _pawnSelection=-1;
        readonly HashSet<int> _selectedPawnIds=new HashSet<int>(), _selectedBuildingIds=new HashSet<int>();
        public void SetSelections(IReadOnlyList<int> pawns,IReadOnlyList<int> buildings)
        {
            if(!_selectedPawnIds.SetEquals(pawns) || !_selectedBuildingIds.SetEquals(buildings)) _streamChanged=true;
            _selectedPawnIds.Clear(); _selectedBuildingIds.Clear();
            foreach (int id in pawns) _selectedPawnIds.Add(id);
            foreach (int id in buildings) _selectedBuildingIds.Add(id);
        }
        public bool PawnVisible(int id) => _pawnHits.Exists(h=>h.Id==id && OnScreen(ScreenPoint(h.Foot),0));
        public bool BuildingVisible(int id) => _buildingHits.Exists(h=>h.Id==id && OnScreen(ScreenPoint(h.Foot),0));

        Hit ModelHit(int id,MeshFilter filter) => ModelHit(id,filter.sharedMesh.bounds,filter.transform);
        Hit ModelHit(int id,Bounds b,Transform t)
        {
            Vector2 min=new Vector2(float.MaxValue,float.MaxValue), max=-min;
            for (int i=0;i<8;i++)
            {
                var v=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                var q=t.localPosition+t.localRotation*Vector3.Scale(v,t.localScale);
                var p=Project(new Vector2(q.x,-q.z),q.y);
                min=Vector2.Min(min,p); max=Vector2.Max(max,p);
            }
            var at=t.localPosition;
            float padding=4/_scale;
            var rect=Rect.MinMaxRect(min.x-padding,min.y-padding,max.x+padding,max.y+padding);
            float minTouch=42/_scale;
            var size=Vector2.Max(rect.size,new Vector2(minTouch,minTouch));
            return new Hit {Id=id,Body=rect,Bounds=new Rect(rect.center-size*.5f,size),Foot=Project(new Vector2(at.x,-at.z),at.y)};
        }

        readonly List<Hit> _resourceLabels=new List<Hit>(3);
        readonly List<Hit> _campLabels=new List<Hit>(1);
        void AddLabelHit(List<Hit> hits,int id,Vector2 screen,float width)
        {
            if(!OnScreen(screen,0)) return;
            var center=_center+(screen-_middle)/_scale;
            var size=new Vector2(width,26)/_scale;
            hits.Add(new Hit {Id=id,Bounds=new Rect(center-size*.5f,size)});
        }

        static int Pick(List<Hit> hits,Vector2 point,bool body=false)
        {
            float best=float.MaxValue;
            int found=-1;
            foreach (var h in hits)
            {
                if (!(body?h.Body:h.Bounds).Contains(point)) continue;
                var delta=point-h.Bounds.center;
                float distance=delta.sqrMagnitude;
                if (distance<best) { best=distance; found=h.Id; }
            }
            return found;
        }
        public int PickPawn(Vector2 point)
        {
            if(_placing || Pick(_campLabels,point)>=0 || Pick(_resourceLabels,point)>=0) return -1;
            int body=Pick(_pawnHits,point,true);
            if(body>=0) return body;
            // A nearby unit's enlarged touch target must not steal a tap on a
            // visibly drawn building or resource, especially the main city.
            if(Pick(_buildingHits,point,true)>=0 || Pick(_siteHits,point,true)>=0 || Pick(_resourceHits,point,true)>=0) return -1;
            return Pick(_pawnHits,point);
        }
        public int PickBuilding(Vector2 point)
        {
            if (_placing) return -1;
            int body=Pick(_buildingHits,point,true);
            if (body>=0 || Pick(_siteHits,point,true)>=0) return body;
            return Pick(_buildingHits,point);
        }
        public int PickSite(Vector2 point) {
            if(_placing) return -1;
            int label=Pick(_campLabels,point);
            return label>=0 ? label : Pick(_siteHits,point);
        }
        public int PickResource(Vector2 point) {
            if(_placing || Pick(_campLabels,point)>=0) return -1;
            int label=Pick(_resourceLabels,point);
            if (label>=0) return label;
            int body=Pick(_resourceHits,point,true);
            if (body>=0 || Pick(_siteHits,point,true)>=0 || Pick(_buildingHits,point,true)>=0) return body;
            return Pick(_resourceHits,point);
        }

        public float[] Route(WorldPawn pawn,Vector2 target)
        {
            if (_art==null) return null;
            _realm.PawnPosition(pawn,_realm.Time,out float sx,out float sy);
            float ex=target.x,ey=target.y;
            return WorldRouting.Find(sx,sy,ex,ey,(x,y)=>
            {
                if (_realm.HasCampaignPlots && _realm.InCapitalFootprint(x,y)) return false;
                float h=_art.WalkingHeight(x,y,0);
                if (h<.12f || Math.Abs(_art.WalkingHeight(x+1,y,h)-_art.WalkingHeight(x-1,y,h))>3 ||
                    Math.Abs(_art.WalkingHeight(x,y+1,h)-_art.WalkingHeight(x,y-1,h))>3) return false;
                bool endpoint=(x-ex)*(x-ex)+(y-ey)*(y-ey)<9;
                if (!endpoint)
                {
                    float radius=_realm.SiteRadius*.22f;
                    foreach (var b in _realm.Buildings)
                        if ((x-b.X)*(x-b.X)+(y-b.Y)*(y-b.Y)<radius*radius) return false;
                    if (_realm.Local.Founded && (x-_realm.Local.HomeX)*(x-_realm.Local.HomeX)+(y-_realm.Local.HomeY)*(y-_realm.Local.HomeY)<radius*radius*3) return false;
                }
                return true;
            },Mathf.Max(.4f,2*_realm.WorldUnit),_realm.Width,_realm.WorldHeight);
        }

        public Vector2 GroundPoint(Vector2 point)
        {
            float x=Mathf.Clamp(point.x,0,_realm.Width-.01f);
            float y=Mathf.Clamp(point.y,0,_realm.WorldHeight-.01f);
            for (int i=0;i<10;i++)
            {
                float next=Mathf.Clamp(point.y+Slope*Height(x,y,0),0,_realm.WorldHeight-.01f);
                if(Mathf.Abs(next-y)<.001f) return new Vector2(x,next);
                y=next;
            }
            return new Vector2(x,y);
        }

        float BuildingScale(string kind) => kind=="base"
            ? (_realm.HasCampaignPlots ? 1f : CapitalSize[_realm.WorldIndex]) : _realm.SiteRadius*.045f;

        void DirectModels()
        {
            BeginActors();
            if (!_realm.DirectControl || !_art.Detailed || Overview) return;
            foreach (var b in _realm.Buildings)
            {
                var at=new Vector3(b.X,Height(b.X,b.Y,0),-b.Y);
                bool palace=b.Kind=="base" && _realm.HasCampaignPlots;
                float padding=palace?Mathf.Max(80,18*_scale):80;
                if (!OnScreen(ScreenPoint(Project(new Vector2(b.X,b.Y),at.y)),padding)) continue;
                int first=_used;
                float size=BuildingScale(b.Kind);
                Instance(BuildingModel(b.Kind),at,size*(b.Ready || palace ? 1 : .78f));
                if (_used>first) _buildingHits.Add(ModelHit(b.Id,_instances[_used-1]));
            }
            foreach (var p in _realm.Pawns)
            {
                _realm.PawnPosition(p,_clock,out float x,out float y);
                float ground=_art.WalkingHeight(x,y,0);
                if (!OnScreen(ScreenPoint(Project(new Vector2(x,y),ground)),80)) continue;
                DrawActor(p,x,y,ground);
            }
        }

        void DirectOverlay()
        {
            foreach (var hit in _pawnHits)
            {
                if (!_selectedPawnIds.Contains(hit.Id)) continue;
                var p=_realm.Pawn(hit.Id);
                if (p==null) continue;
                var point=ScreenPoint(hit.Foot);
                Circle(point,Mathf.Max(12,_scale*(_art?.Scale??1)*1.5f),Jade,2.5f);
            }
            foreach (var hit in _buildingHits)
            {
                var b=_realm.Buildings.Find(q=>q.Id==hit.Id);
                if (b==null) continue;
                if (_selectedBuildingIds.Contains(b.Id)) Circle(ScreenPoint(hit.Foot),Mathf.Max(18,_scale*(_art?.Scale??1)*4),Jade,2.5f);
                if (b.Ready) continue;
                Label(ScreenPoint(hit.Foot)+Vector2.down*16,"施工 "+Math.Max(0,b.Due-_realm.Time)+"秒",Gold);
            }
        }
    }
}
