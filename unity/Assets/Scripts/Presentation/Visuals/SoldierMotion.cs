using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Zhulu.Presentation
{
    // glTFast may attach a legacy Animation, or import clips as sub-assets.
    // Sample the original bones at a path-distance phase for either importer mode.
    internal sealed class SoldierMotion
    {
        private readonly GameObject _root;
        private readonly AnimationClip _idle, _move, _attack, _work;
        private readonly float _stride;
        private Transform _head;
        private Vector3 _headSize;
        internal const float HorseHeightScale = 0.90f;

        public SoldierMotion(GameObject instance, AnimationClip[] imported, bool horse = false)
        {
            var clips = new List<AnimationClip>(imported);
            _root = instance;
            var legacy = instance.GetComponentInChildren<Animation>(true);
            if (legacy != null)
            {
                legacy.playAutomatically = false;
                legacy.Stop();
                legacy.enabled = false;
                _root = legacy.gameObject;
                foreach (AnimationState track in legacy)
                    if (track.clip != null && !clips.Contains(track.clip)) clips.Add(track.clip);
            }
            var animator = instance.GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                animator.enabled = false;
                if (legacy == null) _root = animator.gameObject;
            }

            AnimationClip Find(params string[] names)
            {
                foreach (string name in names)
                    foreach (var clip in clips)
                        if (clip != null && (clip.name.Equals(name, StringComparison.OrdinalIgnoreCase) ||
                            clip.name.EndsWith("|" + name, StringComparison.OrdinalIgnoreCase))) return clip;
                return null;
            }

            _idle = Find("Idle", "Alert");
            _move = Find("Trot", "Run", "Walk", "Walking", "Gallop") ?? _idle;
            _attack = Find("Run_swordAttack", "Rear", "Attack_Headbutt", "Alert") ?? _idle;
            _work = Find("Gather", "Interact") ?? _idle;
            _stride = horse ? 2.84f : 3.1f;
        }

        // Apply once after normalising the standing pose. Each imported rig has
        // a different head pivot and helmet height. Leave the authored mesh,
        // root of the actor and world-space movement untouched.
        public void SetProportions(GameObject instance, GameObject prefab, ArtCatalog catalog)
        {
            Vector3 body, head;
            if (prefab == catalog.Worker || prefab == catalog.Bowman)
            {
                body = new Vector3(1.18f, .786f, 1.13f);
                head = new Vector3(2.42f, 2.84f, 2.42f);
            }
            else if (prefab == catalog.Pikeman)
            {
                body = new Vector3(1.17f, .82f, 1.10f);
                head = new Vector3(2.16f, 2.36f, 2.13f);
            }
            else if (prefab == catalog.EastGuard)
            {
                body = new Vector3(1.12f, .83f, 1.10f);
                head = new Vector3(1.75f, 2f, 1.75f);
            }
            else if (prefab == catalog.Warhorse)
            {
                body = new Vector3(1.13f, HorseHeightScale, 1.03f);
                head = Vector3.one * 1.18f;
            }
            else return;

            _head = Joint(instance, "Head") ?? Joint(instance, "head");
            if (_head == null) return;
            _headSize = Vector3.Scale(_head.localScale, head);
            _head.localScale = _headSize;
            instance.transform.localScale = Vector3.Scale(instance.transform.localScale, body);
            instance.transform.localPosition = Vector3.Scale(instance.transform.localPosition, body);
            foreach (var skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Bounds bounds = skin.localBounds;
                bounds.extents *= 1.45f;
                skin.localBounds = bounds;
            }
        }

        public void Sample(bool moving, bool attack, bool working, float time, float distance, float phase)
        {
            AnimationClip clip = attack ? _attack : moving ? _move : working ? _work : _idle;
            if (clip == null || clip.length <= 0.001f) return;
            float seconds = attack ? Mathf.Clamp01(phase) * clip.length :
                moving ? distance / _stride : time;
            clip.SampleAnimation(_root, attack ? seconds : Mathf.Repeat(seconds, clip.length));
            // Some of the GLBs key the head scale as well as its rotation.
            if (_head != null) _head.localScale = _headSize;
        }

        public static Transform Joint(GameObject root, string name)
        {
            foreach (var joint in root.GetComponentsInChildren<Transform>(true))
                if (joint.name == name) return joint;
            return null;
        }

        // These two meshes in guard.glb are each weighted entirely to one
        // grip. Reuse the untouched imports as rigid attachments, sharing the
        // mesh and material data without instantiating a second character.
        public static void EquipGuard(GameObject target, GameObject source, bool mounted)
        {
            if (source == null) return;
            Attach("main_hand_sword_old", "R", .46f, new Vector3(.04f, -.05f, .01f),
                Quaternion.Euler(-16f, 12f, 0));
            if (!mounted)
                Attach("shield_old", "L", .42f, new Vector3(-.09f, -.05f, .08f),
                    Quaternion.Euler(90f, -35f, 0));

            void Attach(string name, string side, float scale, Vector3 grip, Quaternion rotation)
            {
                Transform hand = Joint(target, "Hand_" + side);
                Transform pivot = Joint(source, "wep_pos_" + side);
                Transform item = Joint(source, name);
                if (hand == null || pivot == null || item == null) return;
                var skin = item.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (skin == null || skin.sharedMesh == null) return;
                Vector3 origin = skin.transform.InverseTransformPoint(pivot.position);
                var prop = new GameObject(name);
                prop.transform.SetParent(hand, false);
                prop.transform.localScale = Vector3.one * scale;
                prop.transform.localRotation = rotation;
                prop.transform.localPosition = grip - rotation * (origin * scale);
                prop.AddComponent<MeshFilter>().sharedMesh = skin.sharedMesh;
                prop.AddComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
            }
        }
    }

    internal sealed class Limb
    {
        private readonly Transform _top, _mid, _tip;

        public Limb(GameObject model, string top, string mid, string tip, string suffix)
        {
            _top = SoldierMotion.Joint(model, top + suffix);
            _mid = SoldierMotion.Joint(model, mid + suffix);
            _tip = SoldierMotion.Joint(model, tip + suffix);
        }

        public void Aim(Vector3 upper, Vector3 lower)
        {
            if (_top == null || _mid == null || _tip == null) return;
            _top.rotation = Quaternion.FromToRotation(_mid.position - _top.position, upper) * _top.rotation;
            _mid.rotation = Quaternion.FromToRotation(_tip.position - _mid.position, lower) * _mid.rotation;
        }

        public void Transfer(Limb source)
        {
            if (source._top == null || source._mid == null || source._tip == null) return;
            Aim(source._mid.position - source._top.position, source._tip.position - source._mid.position);
        }
    }

    // The two detailed armour rigs only include locomotion. Reuse the authored
    // guard motion for upper arms while keeping the destination skeleton lengths.
    internal sealed class ArmTransfer
    {
        private readonly SoldierMotion _motion;
        private readonly Limb[] _source = new Limb[2], _destination = new Limb[2];

        public ArmTransfer(GameObject model, GameObject reference, AnimationClip[] clips)
        {
            var proxy = Object.Instantiate(reference, model.transform, false);
            proxy.name = "MotionReference";
            foreach (var renderer in proxy.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            _motion = new SoldierMotion(proxy, clips);
            for (int i = 0; i < 2; i++)
            {
                string suffix = i == 0 ? "L" : "R";
                _source[i] = new Limb(proxy, "arm_upper_", "arm_lower_", "palm_", suffix);
                _destination[i] = new Limb(model, "UpperArm_", "LowerArm_", "Hand_", suffix);
            }
        }

        public void Sample(float phase)
        {
            _motion.Sample(false, true, false, 0, 0, phase);
            for (int i = 0; i < 2; i++) _destination[i].Transfer(_source[i]);
        }
    }

    internal sealed class MountedRig
    {
        public readonly GameObject Rider;
        private readonly Transform _spine, _seat;
        private readonly Vector3 _saddle;
        private readonly SoldierMotion _idle;
        private readonly Limb[] _legs = new Limb[2], _arms = new Limb[2];

        public MountedRig(GameObject horse, ArtCatalog catalog, Color tint)
        {
            Rider = Object.Instantiate(catalog.EastGuard, horse.transform.parent, false);
            Rider.name = "MountedRider";
            _idle = new SoldierMotion(Rider, catalog.ClipsFor(catalog.EastGuard));
            _idle.Sample(false, false, false, 0, 0, 0);
            EnvironmentPropPlacer.NormalizeHeight(Rider, 1.78f);
            _idle.SetProportions(Rider, catalog.EastGuard, catalog);
            if (catalog.EastGuard != catalog.MeleeReference)
                SoldierMotion.EquipGuard(Rider, catalog.MeleeReference, true);
            catalog.Dress(Rider, tint);
            _spine = SoldierMotion.Joint(horse, "Spine") ?? horse.transform;
            _seat = SoldierMotion.Joint(Rider, "Hips") ?? Rider.transform;
            _saddle = _spine.InverseTransformPoint(horse.transform.parent.TransformPoint(
                new Vector3(0, 1.62f * SoldierMotion.HorseHeightScale, -0.07f)));
            for (int i = 0; i < 2; i++)
            {
                string suffix = i == 0 ? "L" : "R";
                _legs[i] = new Limb(Rider, "UpperLeg_", "LowerLeg_", "Foot_", suffix);
                _arms[i] = new Limb(Rider, "UpperArm_", "LowerArm_", "Hand_", suffix);
            }
            Sync();
        }

        public void Sync()
        {
            _idle.Sample(false, false, false, 0, 0, 0);
            Transform root = Rider.transform;
            root.position += _spine.TransformPoint(_saddle) - _seat.position;
            for (int i = 0; i < 2; i++)
            {
                float sign = i == 0 ? -1 : 1;
                _legs[i].Aim(root.TransformDirection(new Vector3(sign*0.28f, -0.34f, 0.15f)),
                    root.TransformDirection(new Vector3(sign*0.02f, -0.44f, -0.14f)));
                _arms[i].Aim(root.TransformDirection(new Vector3(sign*0.07f, -0.27f, 0.14f)),
                    root.TransformDirection(new Vector3(-sign*0.14f, -0.04f, 0.23f)));
            }
        }
    }
}
