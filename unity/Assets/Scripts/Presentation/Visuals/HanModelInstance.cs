using System;
using UnityEngine;

namespace Zhulu.Presentation
{
    // Root owns world placement, orientation and scale. The first joint lives
    // below it, so authored motion never modifies simulation coordinates.
    internal sealed class HanModelInstance
    {
        internal GameObject Root { get; }
        internal Bounds RestBounds => _asset.Geometry.bounds;

        // SkinnedMeshRenderer.localBounds is padded for animation culling. Anchor
        // building effects to the actual mesh and the Build clip's root instead.
        internal Bounds GeometryBounds()
        {
            var pose = _bones[0].localToWorldMatrix * Matrix4x4.Translate(-_asset.Joints[0].Offset);
            var bounds = TransformBounds(RestBounds, pose);
            if (_upgrade != null && _upgrade.sharedMesh != null)
                bounds.Encapsulate(TransformBounds(_upgrade.sharedMesh.bounds, _upgrade.transform.localToWorldMatrix));
            return bounds;
        }

        private static Bounds TransformBounds(Bounds local, Matrix4x4 pose)
        {
            var min = local.min;
            var max = local.max;
            var bounds = new Bounds(pose.MultiplyPoint3x4(min), Vector3.zero);
            for (int mask = 1; mask < 8; mask++)
                bounds.Encapsulate(pose.MultiplyPoint3x4(new Vector3(
                    (mask & 1) == 0 ? min.x : max.x,
                    (mask & 2) == 0 ? min.y : max.y,
                    (mask & 4) == 0 ? min.z : max.z)));
            return bounds;
        }

        private readonly HanModelAsset _asset;
        private readonly Transform[] _bones;
        private readonly SkinnedMeshRenderer _renderer;
        private readonly Transform Grain, Tool;
        private readonly Vector3 _toolGrip;
        readonly int _spine=-1, _head=-1;
        private bool _crowd;
        private MeshFilter _upgrade;
        private MeshRenderer _upgradeRenderer;
        private HanModelAsset.Clip _active;
        private static readonly int StructuralDamage = Shader.PropertyToID("_StructuralDamage");
        private MaterialPropertyBlock _buildingBlock;
        private MeshRenderer _ruins;
        private Color _tint;
        private static readonly int TeamColor = Shader.PropertyToID("_TeamColor");

        internal static HanModelInstance Create(string id, Transform parent, Material material)
        {
            if (material == null || string.IsNullOrEmpty(id)) return null;
            var asset = Resources.Load<HanModelAsset>("Han3D/" + id);
            if (asset == null || asset.Geometry == null)
            {
                Debug.LogWarning("[Zhulu] Missing Han3D model " + id);
                return null;
            }
            return new HanModelInstance(asset, parent, material);
        }

        private HanModelInstance(HanModelAsset asset, Transform parent, Material material)
        {
            _asset = asset;
            Root = new GameObject(asset.name);
            Root.transform.SetParent(parent, false);
            _bones = new Transform[asset.Joints.Length];
            for (int i = 0; i < _bones.Length; i++)
            {
                var joint = asset.Joints[i];
                if(joint.Name=="Spine" || joint.Name=="Crew_Spine")_spine=i;
                if(joint.Name=="Head" || joint.Name=="Crew_Head") _head=i;
                var part = new GameObject(joint.Name).transform;
                part.SetParent(joint.Parent < 0 ? Root.transform : _bones[joint.Parent], false);
                part.localPosition = joint.Offset;
                _bones[i] = part;
            }
            if(asset.name=="C_farmer")
            {
                Grain=Bone("Shield");
                Tool=Bone("Blade");
                if(Tool!=null) _toolGrip=Tool.localPosition;
            }
            _renderer = Root.AddComponent<SkinnedMeshRenderer>();
            _renderer.sharedMesh = asset.Geometry;
            _renderer.sharedMaterial = material;
            _renderer.bones = _bones;
            _renderer.rootBone = Root.transform;
            _renderer.quality = asset.BlendedSkin ? SkinQuality.Bone2 : SkinQuality.Bone1;
            _renderer.updateWhenOffscreen = false;
            // Provide space around the rest pose for wheels, oars and raised arms.
            var bounds = RestBounds;
            bounds.Expand(Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * 1.60f);
            _renderer.localBounds = bounds;
        }

        internal void SetCrowd(bool reduced)
        {
            if (_crowd == reduced || _asset.Crowd == null) return;
            _crowd = reduced;
            // Only the mesh changes. Keep the live pose, attachments, faction
            // property block and the conservative animation bounds.
            var bounds = _renderer.localBounds;
            _renderer.sharedMesh = reduced ? _asset.Crowd : _asset.Geometry;
            _renderer.localBounds = bounds;
        }

        internal void SetTeam(Color tint)
        {
            var block = new MaterialPropertyBlock();
            tint.a = 1;
            _tint = tint;
            block.SetColor(TeamColor, tint);
            if (_ruins != null) _ruins.SetPropertyBlock(block);
            if (_buildingBlock != null)
            {
                _buildingBlock.SetColor(TeamColor, tint);
                block = _buildingBlock;
            }
            _renderer.SetPropertyBlock(block);
            if (_upgradeRenderer != null) _upgradeRenderer.SetPropertyBlock(block);
        }

        internal void ApplyUpgrade(int level)
        {
            var mesh = level >= 3 ? _asset.Upgrade3 : level == 2 ? _asset.Upgrade2 : null;
            if (_upgrade == null)
            {
                if (mesh == null) return;
                var detail = new GameObject("Building upgrade");
                detail.transform.SetParent(Root.transform, false);
                _upgrade = detail.AddComponent<MeshFilter>();
                _upgradeRenderer = detail.AddComponent<MeshRenderer>();
                _upgradeRenderer.sharedMaterial = _renderer.sharedMaterial;
                var block = new MaterialPropertyBlock();
                _renderer.GetPropertyBlock(block);
                _upgradeRenderer.SetPropertyBlock(block);
            }
            _upgrade.sharedMesh = mesh;
            _upgradeRenderer.enabled = mesh != null;
        }

        // The block is retained only by damaged buildings. Neither the mesh nor the
        // material is cloned, and restoring an undamaged state clears both renderers.
        internal void SetStructuralDamage(float stage, float sway, bool distantRuin = false)
        {
            if (_asset.Ruins == null) return;
            if (_buildingBlock == null)
            {
                _buildingBlock = new MaterialPropertyBlock();
                _renderer.GetPropertyBlock(_buildingBlock);
            }
            _buildingBlock.SetVector(StructuralDamage, new Vector4(stage, sway, 0, 0));
            _renderer.SetPropertyBlock(_buildingBlock);
            _renderer.enabled = !distantRuin;
            if (_upgradeRenderer != null)
            {
                _upgradeRenderer.SetPropertyBlock(_buildingBlock);
                _upgradeRenderer.enabled = !distantRuin && _upgrade.sharedMesh != null;
            }
            if (stage >= .96f && _ruins == null)
            {
                var part = new GameObject("残垣");
                part.transform.SetParent(Root.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = _asset.Ruins;
                _ruins = part.AddComponent<MeshRenderer>();
                _ruins.sharedMaterial = _renderer.sharedMaterial;
                var paint = new MaterialPropertyBlock();
                paint.SetColor(TeamColor, _tint);
                _ruins.SetPropertyBlock(paint);
            }
            if (_ruins != null) _ruins.enabled = stage >= .96f;
        }

        internal bool Has(string clip) => _asset.Find(clip) != null;
        internal float Duration(string clip) => _asset.Find(clip)?.Duration ?? 0;
        internal Transform Bone(string name)
        {
            for (int i = 0; i < _bones.Length; i++)
                if (_asset.Joints[i].Name == name) return _bones[i];
            return null;
        }

        private static Quaternion Rotation(Vector4 k) => new Quaternion(k.x, k.y, k.z, k.w);

        internal void WorkProps(int resource)
        {
            // C_farmer uses the common Shield socket for the sheaf of rice.
            if(Grain!=null) Grain.localScale=resource==0 ? Vector3.one : Vector3.one*.001f;
            if(Tool==null) return;
            if(resource<0) { Tool.localRotation=Quaternion.identity; return; }
            // The farmer's pick is gripped near the head in the bind pose.
            // Slide the haft through the closed hand on the downstroke and
            // direct the cutting edge forward instead of across the chest.
            var root=Root.transform;
            var hand=root.InverseTransformPoint(Tool.parent.position);
            float swing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.19f,.69f,hand.y));
            float pitch=Mathf.Lerp(-14,resource==1 ? 87 : 119,swing);
            float sweep=resource==1 ? Mathf.Lerp(42,-16,swing) : -9;
            Tool.rotation=root.rotation*Quaternion.AngleAxis(sweep,Vector3.up)*
                Quaternion.AngleAxis(pitch,Vector3.right)*Quaternion.AngleAxis(-90,Vector3.up);
            Tool.position=Tool.parent.TransformPoint(_toolGrip)+Tool.up*(swing*.37f*root.localScale.y);
        }

        // The clip resamples the spine before each additive recoil. The
        // planted feet and the world-space simulation anchor stay untouched.
        internal void Recoil(float amount)
        {
            if(_spine<0 || amount<=0)return;
            var bone=_bones[_spine];
            bone.localRotation=Quaternion.Euler(-16*amount,7*amount,4*amount)*bone.localRotation;
        }

        internal float SoleHeight()
        {
            if (_asset.Soles==null || _asset.Soles.Length==0) return RestBounds.min.y;
            var inverse=Root.transform.worldToLocalMatrix;
            float y=float.PositiveInfinity;
            foreach(var sole in _asset.Soles)
            {
                var pose=inverse*_bones[sole.Bone].localToWorldMatrix;
                foreach(var point in sole.Points) y=Mathf.Min(y,pose.MultiplyPoint3x4(point).y);
            }
            return y;
        }

        struct Pose { public Vector3 Position,Scale; public Quaternion Rotation; }
        Pose[] _source;
        float _blendAge=1;
        string _previous;
        int _previousJob=-1;

        // Capture the displayed pose only on a transition, including an
        // interrupted one. Always sample the target at its true simulation time.
        internal void Animate(string clip,float phase,float elapsed,int job=-1)
        {
            if(_previous!=null && (_previous!=clip || job!=_previousJob))
            {
                _source??=new Pose[_bones.Length];
                for(int i=0;i<_bones.Length;i++)
                    _source[i]=new Pose{Position=_bones[i].localPosition,Scale=_bones[i].localScale,Rotation=_bones[i].localRotation};
                _blendAge=0;
            }
            _previous=clip;
            _previousJob=job;
            // An omitted channel must blend to bind pose, never to last frame's
            // intermediate transform. Reset once more on the final blend step.
            float duration=clip=="Attack" || clip=="RideAttack" || clip=="FieldStrike" ||
                clip=="DrawAndLoose" || clip=="LungeThrust" || clip=="Action" ? .085f :
                clip=="Rest" || clip=="Idle" ? .19f : .14f;
            if(_blendAge<duration) _active=null;
            Sample(clip,phase);
            if(job>=0) WorkProps(job);
            _blendAge+=Mathf.Max(0,elapsed);
            if(_blendAge>=duration || _source==null) return;
            float mix=Mathf.SmoothStep(0,1,_blendAge/duration);
            for(int i=0;i<_bones.Length;i++)
            {
                var bone=_bones[i];
                bone.localPosition=Vector3.Lerp(_source[i].Position,bone.localPosition,mix);
                bone.localScale=Vector3.Lerp(_source[i].Scale,bone.localScale,mix);
                bone.localRotation=Quaternion.Slerp(_source[i].Rotation,bone.localRotation,mix);
            }
        }

        internal void Sample(string clip, float normalizedTime)
        {
            var next = _asset.Find(clip);
            if (next == null) return;
            if (_active != next)
            {
                // Restore channels omitted from the next clip, e.g. the scale of
                // the construction root and temporary projectile visibility.
                for (int j = 0; j < _bones.Length; j++)
                {
                    _bones[j].localPosition = _asset.Joints[j].Offset;
                    _bones[j].localRotation = Quaternion.identity;
                    // Unit head tracks rotate but never key scale. Set the
                    // rounder bind silhouette once on clip entry. HorseHead,
                    // equipment visibility and building tracks are untouched.
                    // The fall clips land on the original head contour.
                    // Animate blends into that contact pose on entry.
                    _bones[j].localScale = j==_head && clip!="Death" && clip!="Fall"
                        ? new Vector3(1.125f,1.04f,1.09f) : Vector3.one;
                }
                _active = next;
            }
            if(Tool!=null)
            {
                Tool.localPosition=_toolGrip;
                WorkProps(-1);
            }
            float t = Mathf.Clamp01(normalizedTime);
            foreach (var track in next.Tracks)
            {
                var target = _bones[track.Bone];
                var keys = track.Keys;
                float frame = t * (keys.Length - 1);
                int a = (int)frame, b = Math.Min(a + 1, keys.Length - 1);
                float mix = frame - a;
                if (track.Kind == HanModelAsset.Channel.Rotation)
                    target.localRotation = Quaternion.SlerpUnclamped(Rotation(keys[a]), Rotation(keys[b]), mix);
                else
                {
                    Vector3 v = Vector3.LerpUnclamped(keys[a], keys[b], mix);
                    if (track.Kind == HanModelAsset.Channel.Position) target.localPosition = v;
                    else target.localScale = v;
                }
            }
        }
    }
}
