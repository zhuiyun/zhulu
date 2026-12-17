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
            public Vector2 Foot;
        }
        readonly List<GameObject> _contacts=new List<GameObject>();
        Mesh _contactMesh;
        Material _contactMaterial;
        int _contactCount;
        void Contact(MeshFilter model)
        {
            if (_contactMesh==null)
            {
                var shader=Resources.Load<Shader>("ZhuluWorld/WorldContact");
                if(shader==null) return;
                _contactMaterial=new Material(shader){enableInstancing=true};
                _contactMaterial.SetTexture("_FogTex",_fogTexture);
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
            var go=_contacts[_contactCount++];var t=model.transform;var b=model.sharedMesh.bounds;
            var size=Vector3.Scale(b.size,t.localScale);
            go.transform.localPosition=t.localPosition+new Vector3(0,.045f,0);
            go.transform.localRotation=t.localRotation;
            go.transform.localScale=new Vector3(Mathf.Max(.7f,size.x*.7f),1,Mathf.Max(.6f,size.z*.65f));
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
        { _selectedPawnIds.Clear(); _selectedBuildingIds.Clear(); foreach (int id in pawns) _selectedPawnIds.Add(id); foreach (int id in buildings) _selectedBuildingIds.Add(id); }
        public bool PawnVisible(int id) => _pawnHits.Exists(h=>h.Id==id && OnScreen(ScreenPoint(h.Foot),0));
        public bool BuildingVisible(int id) => _buildingHits.Exists(h=>h.Id==id && OnScreen(ScreenPoint(h.Foot),0));

        Hit ModelHit(int id,MeshFilter filter)
        {
            var b=filter.sharedMesh.bounds;
            Vector2 min=new Vector2(float.MaxValue,float.MaxValue), max=-min;
            for (int i=0;i<8;i++)
            {
                var v=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                var t=filter.transform;
                var q=t.localPosition+t.localRotation*Vector3.Scale(v,t.localScale);
                var p=Project(new Vector2(q.x,-q.z),q.y);
                min=Vector2.Min(min,p); max=Vector2.Max(max,p);
            }
            var at=filter.transform.localPosition;
            float padding=4/_scale;
            var rect=Rect.MinMaxRect(min.x-padding,min.y-padding,max.x+padding,max.y+padding);
            float minTouch=42/_scale;
            var size=Vector2.Max(rect.size,new Vector2(minTouch,minTouch));
            return new Hit {Id=id,Bounds=new Rect(rect.center-size*.5f,size),Foot=Project(new Vector2(at.x,-at.z),at.y)};
        }

        static int Pick(List<Hit> hits,Vector2 point)
        {
            float best=float.MaxValue;
            int found=-1;
            foreach (var h in hits)
            {
                if (!h.Bounds.Contains(point)) continue;
                var delta=point-h.Bounds.center;
                float distance=delta.sqrMagnitude;
                if (distance<best) { best=distance; found=h.Id; }
            }
            return found;
        }
        public int PickPawn(Vector2 point) => _placing?-1:Pick(_pawnHits,point);
        public int PickBuilding(Vector2 point) => _placing?-1:Pick(_buildingHits,point);
        public int PickSite(Vector2 point) => _placing?-1:Pick(_siteHits,point);
        public int PickResource(Vector2 point) => _placing?-1:Pick(_resourceHits,point);

        public float[] Route(WorldPawn pawn,Vector2 target)
        {
            _realm.PawnPosition(pawn,_realm.Time,out float sx,out float sy);
            float ex=target.x,ey=target.y;
            return WorldRouting.Find(sx,sy,ex,ey,(x,y)=>
            {
                float h=Height(x,y,0);
                if (h<.12f || Math.Abs(Height(x+1,y,h)-Height(x-1,y,h))>3 || Math.Abs(Height(x,y+1,h)-Height(x,y-1,h))>3) return false;
                bool endpoint=(x-ex)*(x-ex)+(y-ey)*(y-ey)<9;
                if (!endpoint)
                {
                    float radius=_realm.FoundRadius*.22f;
                    foreach (var b in _realm.Buildings)
                        if ((x-b.X)*(x-b.X)+(y-b.Y)*(y-b.Y)<radius*radius) return false;
                    if (_realm.Local.Founded && (x-_realm.Local.HomeX)*(x-_realm.Local.HomeX)+(y-_realm.Local.HomeY)*(y-_realm.Local.HomeY)<radius*radius*3) return false;
                }
                return true;
            });
        }

        public Vector2 GroundPoint(Vector2 point)
        {
            float y=point.y;
            for (int i=0;i<10;i++) y=point.y+Slope*Height(point.x,y,0);
            return new Vector2(point.x,Mathf.Clamp(y,0,799.99f));
        }

        void DirectModels()
        {
            if (!_realm.DirectControl || !_art.Detailed) return;
            float s=_art.Scale;
            foreach (var b in _realm.Buildings)
            {
                var at=new Vector3(b.X,Height(b.X,b.Y,0),-b.Y);
                if (!OnScreen(ScreenPoint(Project(new Vector2(b.X,b.Y),at.y)),80)) continue;
                int first=_used;
                Instance(RealmState.WorldBuildModel(b.Kind),at,_realm.FoundRadius*(b.Ready?.045f:.028f));
                if (_used>first) _buildingHits.Add(ModelHit(b.Id,_instances[_used-1]));
            }
            foreach (var p in _realm.Pawns)
            {
                _realm.PawnPosition(p,_clock,out float x,out float y);
                float ground=Height(x,y,0);
                if (!OnScreen(ScreenPoint(Project(new Vector2(x,y),ground)),80)) continue;
                string model=p.Kind==WorldPawnKind.Farmer?"Farmer":p.Kind==WorldPawnKind.Scout?"Scout":"Guard";
                int count=p.Kind==WorldPawnKind.Army?Math.Min(12,_realm.PawnSoldiers(p)):1;
                float yaw=p.Arrives>_clock?Mathf.Atan2(p.ToX-p.FromX,-(p.ToY-p.FromY))*Mathf.Rad2Deg:24;
                for (int i=0;i<count;i++)
                {
                    float dx=count>1?(i%4-1.5f)*2.3f*s:0, dy=count>1?(i/4)*2.5f*s:0;
                    int first=_used;
                    Instance(model,new Vector3(x+dx,Height(x+dx,y+dy,ground),-y-dy),s*2.05f,yaw);
                    if (_used>first) _pawnHits.Add(ModelHit(p.Id,_instances[_used-1]));
                }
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
                if (p.Arrives>_clock)
                {
                    var end=ScreenPoint(Project(new Vector2(p.ToX,p.ToY),Height(p.ToX,p.ToY,0)));
                    Line(point,end,1.5f,new Color32(160,242,192,160));
                    Circle(end,6,Jade,2);
                }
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
