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
        private readonly HanModelAsset _asset;
        private readonly Transform[] _bones;
        private readonly SkinnedMeshRenderer _renderer;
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
