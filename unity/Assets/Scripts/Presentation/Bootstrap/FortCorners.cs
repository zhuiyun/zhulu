using System.Collections.Generic;
using UnityEngine;
using Zhulu.Simulation;

namespace Zhulu.Presentation
{
    public sealed partial class BattleBootstrap
    {
        // A turn joins the end of one section to the side of its neighbor. Fill
        // only the missing half span. Never attach to the opening of a gate.
        private static bool IsFort(string kind) => kind is "wall" or "palisade" or "gate";

        private readonly struct FortPiece
        {
            public readonly string Kind;
            public readonly int Side;
            public readonly bool AlongX;
            public readonly Vector3 Center;
            public readonly SkinnedMeshRenderer Surface;

            public FortPiece(string kind,int side,int turns,Vector3 center,SkinnedMeshRenderer surface)
            {
                Kind=kind;
                Side=side;
                AlongX=(turns&1)!=0;
                Center=center;
                Surface=surface;
            }
        }

        private sealed class Corner
        {
            public readonly MeshFilter Filter;
            public readonly MeshRenderer Renderer;

            public Corner(Transform parent,Material material,bool preview)
            {
                var go=new GameObject("城防转角");
                go.transform.SetParent(parent,false);
                Filter=go.AddComponent<MeshFilter>();
                Renderer=go.AddComponent<MeshRenderer>();
                Renderer.sharedMaterial=material;
                if(preview) Renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // The placed index is populated by the visibility-filtered scene pass.
        // A preview can meet an existing wall without mutating the placed index.
        private readonly Dictionary<Vec2,FortPiece> _forts=new(), _plannedForts=new();
        private readonly List<Corner> _corners=new(), _plannedCorners=new();
        private MaterialPropertyBlock _cornerBlock;

        private void SyncCorners(bool preview)
        {
            var pieces=preview ? _plannedForts : _forts;
            var pool=preview ? _plannedCorners : _corners;
            int used=0;
            foreach(var entry in pieces)
            {
                var a=entry.Value;
                var p=entry.Key;
                for(int sign=-2;sign<=2;sign+=4)
                {
                    var end=new Vec2(p.X+(a.AlongX ? sign : 0),p.Y+(a.AlongX ? 0 : sign));
                    if(pieces.TryGetValue(end,out var b) || preview && _forts.TryGetValue(end,out b))
                        Join(b,a);
                    if(!preview) continue;
                    // The existing section may also be pointing into a new turn.
                    var flank=new Vec2(p.X+(a.AlongX ? 0 : sign),p.Y+(a.AlongX ? sign : 0));
                    if(_forts.TryGetValue(flank,out b)) Join(a,b);
                }
            }
            for(int i=used;i<pool.Count;i++)
                if(pool[i].Renderer.enabled) pool[i].Renderer.enabled=false;

            void Join(FortPiece turn,FortPiece incoming)
            {
                if(turn.Kind=="gate" || turn.Side!=incoming.Side || turn.AlongX==incoming.AlongX ||
                   turn.Surface==null || turn.Surface.sharedMesh==null) return;
                if(used==pool.Count) pool.Add(new Corner(preview ? _ghost.transform : _scene.transform,
                    preview ? Blueprint : Catalog.HanModelMaterial,preview));
                var corner=pool[used++];
                corner.Renderer.enabled=true;
                // The imported geometry is already in its completed bind pose.
                // A shared mesh needs neither duplicate bones nor animation sampling.
                var mesh=turn.Surface.sharedMesh;
                if(corner.Filter.sharedMesh!=mesh) corner.Filter.sharedMesh=mesh;
                float scale=TerrainMeshBuilder.CellScale*2/mesh.bounds.size.x;
                float inset=turn.Kind=="wall" ? .26f : .025f;
                var t=corner.Filter.transform;
                var center=Vector3.Lerp(turn.Center,incoming.Center,(1+inset)*.25f);
                center.y=turn.Center.y-mesh.bounds.min.y*scale;
                t.position=center;
                t.localRotation=CityGrowthVisuals.PlotRotation(turn.AlongX ? 1 : 0);
                t.localScale=new Vector3((1-inset)*.5f,.995f,1)*scale;
                if(preview) corner.Renderer.SetPropertyBlock(_tintBlock);
                else
                {
                    _cornerBlock??=new MaterialPropertyBlock();
                    turn.Surface.GetPropertyBlock(_cornerBlock);
                    corner.Renderer.SetPropertyBlock(_cornerBlock);
                }
            }
        }
    }
}
