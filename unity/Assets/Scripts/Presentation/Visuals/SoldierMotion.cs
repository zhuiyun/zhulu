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

        public SoldierMotion(GameObject instance, AnimationClip[] imported, bool horse = false, bool industrial = false)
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

            _idle = Find("Idle", "Alert", "Idle_Gun");
            _move = Find("Trot", "Run", "Walk", "Walking", "Gallop") ?? _idle;
            _attack = Find("Idle_Gun_Shoot", "Run_swordAttack", "Rear", "Attack_Headbutt", "Alert") ?? _idle;
            _work = Find("Gather", "Interact") ?? _idle;
            _stride = horse ? 2.84f : industrial ? 3.15f : 3.1f;
        }

        public void Sample(bool moving, bool attack, bool working, float time, float distance, float phase)
        {
            AnimationClip clip = attack ? _attack : moving ? _move : working ? _work : _idle;
            if (clip == null || clip.length <= 0.001f) return;
            float seconds = attack ? Mathf.Clamp01(phase) * clip.length :
                moving ? distance / _stride : time;
            clip.SampleAnimation(_root, attack ? seconds : Mathf.Repeat(seconds, clip.length));
        }

        public static Transform Joint(GameObject root, string name)
        {
            foreach (var joint in root.GetComponentsInChildren<Transform>(true))
                if (joint.name == name) return joint;
            return null;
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

        public MountedRig(GameObject horse, GameObject rider, AnimationClip[] clips)
        {
            Rider = Object.Instantiate(rider, horse.transform.parent, false);
            Rider.name = "MountedRider";
            _idle = new SoldierMotion(Rider, clips);
            _idle.Sample(false, false, false, 0, 0, 0);
            EnvironmentPropPlacer.NormalizeHeight(Rider, 1.78f);
            _spine = SoldierMotion.Joint(horse, "Spine") ?? horse.transform;
            _seat = SoldierMotion.Joint(Rider, "Hips") ?? Rider.transform;
            _saddle = _spine.InverseTransformPoint(horse.transform.parent.TransformPoint(new Vector3(0, 1.62f, -0.07f)));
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
