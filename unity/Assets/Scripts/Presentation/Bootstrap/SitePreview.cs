using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        public Material PaintedScenery, Blueprint;
        private GameObject _ghost;
        private string _planKind;
        private Renderer[] _ghostParts;
        private LineRenderer _boundary;
        private MaterialPropertyBlock _tintBlock;
        private Vec2 _ghostPosition;
        private bool _canPlace;
        private const int RingSegments=48;

        private void ClearPreview()
        {
            if(_ghost!=null) { _ghost.SetActive(false); Destroy(_ghost); }
            _ghost=null;
            _planKind=null;
            _ghostParts=null;
            _boundary=null;
        }

        private void PreviewSite()
        {
            if(!IsPlaying || !_input.HasBuildPreview || Catalog==null || Blueprint==null)
            {
                if(_ghost!=null) ClearPreview();
                return;
            }

            var state=Host.State;
            string kind=_input.PreviewKind;
            Vec2 at=_input.PreviewPosition;
            bool ok=_input.PreviewValid;
            bool create=_planKind!=kind || _ghost==null;
            if(create)
            {
                ClearPreview();
                _ghost=new GameObject("选址 · "+kind);
                _ghost.transform.SetParent(_scene.transform,false);
                _planKind=kind;
                var model=CityGrowthVisuals.PlaceHanModel(_ghost.transform,kind,PlayerSide,1,Catalog.HanModelMaterial)?.Root;
                if(model==null)
                {
                    var prefab=Catalog.GetBuildingPrefab(state.Config.Era,PlayerSide,kind,state.Players[PlayerSide].Faction);
                    if(prefab==null) { ClearPreview(); return; }
                    model=Instantiate(prefab,_ghost.transform);
                    CityGrowthVisuals.PlaceModel(model,kind,PlayerSide);
                }
                foreach(var collider in model.GetComponentsInChildren<Collider>()) collider.enabled=false;
                _ghostParts=model.GetComponentsInChildren<Renderer>(true);
                foreach(var part in _ghostParts)
                {
                    part.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    var materials=part.sharedMaterials;
                    for(int i=0;i<materials.Length;i++) materials[i]=Blueprint;
                    part.sharedMaterials=materials;
                }
                _boundary=_ghost.AddComponent<LineRenderer>();
                _boundary.useWorldSpace=true;
                _boundary.sharedMaterial=Catalog.Markers;
                _boundary.loop=true;
                _boundary.positionCount=RingSegments;
                _boundary.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            float width=Mathf.Clamp(CameraController.Distance*.005f,.09f,.52f);
            _boundary.startWidth=_boundary.endWidth=width;
            if(create || _canPlace!=ok)
            {
                _canPlace=ok;
                Color color=ok ? new Color32(60,255,156,255) : new Color32(255,77,53,255);
                _boundary.startColor=_boundary.endColor=color;
                color.a=.64f;
                _tintBlock??=new MaterialPropertyBlock();
                _tintBlock.SetColor("_Tint",color);
                foreach(var part in _ghostParts) part.SetPropertyBlock(_tintBlock);
            }
            if(!create && _ghostPosition.Equals(at)) return;
            _ghostPosition=at;
            _ghost.transform.position=TerrainMeshBuilder.SimToWorld(Host.Map,at,state.Tick,.08f);
            float radius=(float)FordEconomySim.BuildRadius(kind);
            for(int i=0;i<RingSegments;i++)
            {
                float a=2*Mathf.PI*i/RingSegments;
                var p=new Vec2(System.Math.Clamp(at.X+radius*Mathf.Cos(a),0,84),System.Math.Clamp(at.Y+radius*Mathf.Sin(a),0,50));
                _boundary.SetPosition(i,TerrainMeshBuilder.SimToWorld(Host.Map,p,state.Tick,.14f));
            }
        }
    }
}
