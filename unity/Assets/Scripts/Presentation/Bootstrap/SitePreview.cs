using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        public Material PaintedScenery, Blueprint;
        private sealed class PreviewPiece
        {
            public GameObject Root;
            public Renderer[] Parts;
            public SkinnedMeshRenderer Surface;
            public Vec2 Position;
            public int Turns=-1;
        }

        private GameObject _ghost;
        private string _planKind;
        private readonly List<PreviewPiece> _previewPieces=new();
        private int _shownPieces;
        private LineRenderer _boundary;
        private MaterialPropertyBlock _tintBlock;
        private bool _canPlace;
        private const int RingSegments=48;

        private void ClearPreview()
        {
            if(_ghost!=null) { _ghost.SetActive(false); Destroy(_ghost); }
            _ghost=null;
            _planKind=null;
            _previewPieces.Clear();
            _plannedForts.Clear();
            _plannedCorners.Clear();
            _shownPieces=0;
            _boundary=null;
        }

        private PreviewPiece CreatePiece(string kind)
        {
            var plot=new GameObject("地块");
            plot.transform.SetParent(_ghost.transform,false);
            var model=CityGrowthVisuals.PlaceHanModel(plot.transform,kind,PlayerSide,1,Catalog.HanModelMaterial)?.Root;
            if(model==null)
            {
                var state=Host.State;
                var prefab=Catalog.Fallback().GetBuildingPrefab(state.Config.Era,PlayerSide,kind,state.Players[PlayerSide].Faction);
                if(prefab==null) return null;
                model=Instantiate(prefab,plot.transform);
                CityGrowthVisuals.PlaceModel(model,kind,PlayerSide);
            }
            foreach(var collider in model.GetComponentsInChildren<Collider>()) collider.enabled=false;
            var parts=model.GetComponentsInChildren<Renderer>(true);
            foreach(var part in parts)
            {
                part.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                var materials=part.sharedMaterials;
                for(int i=0;i<materials.Length;i++) materials[i]=Blueprint;
                part.sharedMaterials=materials;
            }
            return new PreviewPiece { Root=plot, Parts=parts, Surface=model.GetComponent<SkinnedMeshRenderer>() };
        }

        private void PreviewSite(bool sceneChanged)
        {
            if(IsSpectating || !IsPlaying || Catalog==null || Blueprint==null || _input.PreviewKind==null)
            {
                if(_ghost!=null) ClearPreview();
                return;
            }

            string kind=_input.PreviewKind;
            if(_planKind!=kind) ClearPreview();
            int count=_input.PreviewCount;
            if(count==0)
            {
                // Keep the same pool through repeated orders and brief invalid drags.
                if(_ghost!=null && _ghost.activeSelf) _ghost.SetActive(false);
                return;
            }
            bool create=_ghost==null;
            if(create)
            {
                _ghost=new GameObject("选址 · "+kind);
                _ghost.transform.SetParent(_scene.transform,false);
                _planKind=kind;
                _boundary=_ghost.AddComponent<LineRenderer>();
                _boundary.useWorldSpace=true;
                _boundary.sharedMaterial=Catalog.Markers;
                _boundary.loop=true;
                _boundary.positionCount=RingSegments;
                _boundary.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            bool dirty=create || !_ghost.activeSelf || count!=_shownPieces;
            if(!_ghost.activeSelf) _ghost.SetActive(true);
            float width=Mathf.Clamp(CameraController.Distance*.005f,.09f,.52f);
            _boundary.startWidth=_boundary.endWidth=width;
            bool recolor=create || _canPlace!=_input.PreviewValid;
            if(recolor)
            {
                _canPlace=_input.PreviewValid;
                Color color=_canPlace ? new Color32(60,255,156,255) : new Color32(255,77,53,255);
                _boundary.startColor=_boundary.endColor=color;
                color.a=.64f;
                _tintBlock??=new MaterialPropertyBlock();
                _tintBlock.SetColor("_Tint",color);
            }

            for(int i=count;i<_shownPieces;i++) _previewPieces[i].Root.SetActive(false);
            for(int i=0;i<count;i++)
            {
                if(i==_previewPieces.Count)
                {
                    var next=CreatePiece(kind);
                    if(next==null) { ClearPreview(); return; }
                    _previewPieces.Add(next);
                }
                var piece=_previewPieces[i];
                if(!piece.Root.activeSelf) piece.Root.SetActive(true);
                if(recolor || i>=_shownPieces)
                    foreach(var part in piece.Parts) part.SetPropertyBlock(_tintBlock);
                var point=_input.PreviewPoint(i);
                int turns=_input.PreviewTurns(i);
                if(piece.Turns==turns && piece.Position.Equals(point)) continue;
                piece.Position=point;
                piece.Turns=turns;
                piece.Root.transform.position=TerrainMeshBuilder.SimToWorld(Host.Map,point,Host.State.Tick,.08f);
                piece.Root.transform.localRotation=CityGrowthVisuals.PlotRotation(turns);
                dirty=true;
            }
            _shownPieces=count;
            if(IsFort(kind) && (dirty || recolor || sceneChanged))
            {
                _plannedForts.Clear();
                for(int i=0;i<count;i++)
                {
                    var piece=_previewPieces[i];
                    _plannedForts[piece.Position]=new FortPiece(kind,PlayerSide,piece.Turns,piece.Root.transform.position,piece.Surface);
                }
                SyncCorners(true);
            }
            // Mark the active endpoint once, instead of stacking a ring on every wall.
            if(dirty) DrawPlotRing(_previewPieces[count-1],kind);
        }

        private void DrawPlotRing(PreviewPiece piece,string kind)
        {
            float radius=(float)FordEconomySim.BuildRadius(kind);
            float facing=(PlayerSide==0 ? 0f : Mathf.PI)-piece.Turns*Mathf.PI*.5f;
            for(int i=0;i<RingSegments;i++)
            {
                float a=facing+2*Mathf.PI*i/RingSegments;
                float r=i==0 ? radius*1.26f : radius;
                var p=new Vec2(System.Math.Clamp(piece.Position.X+r*Mathf.Cos(a),0,FordMapSim.Width-1),
                    System.Math.Clamp(piece.Position.Y+r*Mathf.Sin(a),0,FordMapSim.Height-1));
                _boundary.SetPosition(i,TerrainMeshBuilder.SimToWorld(Host.Map,p,Host.State.Tick,.14f));
            }
        }
    }
}
