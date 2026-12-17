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
        private MeshFilter _upgrade;
        private MeshRenderer _upgradeRenderer;
        private HanModelAsset.Clip _active;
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
                var part = new GameObject(joint.Name).transform;
                part.SetParent(joint.Parent < 0 ? Root.transform : _bones[joint.Parent], false);
                part.localPosition = joint.Offset;
                _bones[i] = part;
            }
            _renderer = Root.AddComponent<SkinnedMeshRenderer>();
            _renderer.sharedMesh = asset.Geometry;
            _renderer.sharedMaterial = material;
            _renderer.bones = _bones;
            _renderer.rootBone = Root.transform;
            _renderer.quality = SkinQuality.Bone1;
            _renderer.updateWhenOffscreen = false;
            // Provide space around the rest pose for wheels, oars and raised arms.
            var bounds = RestBounds;
            bounds.Expand(Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * 1.60f);
            _renderer.localBounds = bounds;
        }

        internal void SetTeam(Color tint)
        {
            var block = new MaterialPropertyBlock();
            tint.a = 1;
            block.SetColor(TeamColor, tint);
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

        internal bool Has(string clip) => _asset.Find(clip) != null;
        internal float Duration(string clip) => _asset.Find(clip)?.Duration ?? 0;
        internal Transform Bone(string name)
        {
            for (int i = 0; i < _bones.Length; i++)
                if (_asset.Joints[i].Name == name) return _bones[i];
            return null;
        }

        private static Quaternion Rotation(Vector4 k) => new Quaternion(k.x, k.y, k.z, k.w);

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
                    _bones[j].localScale = Vector3.one;
                }
                _active = next;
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
