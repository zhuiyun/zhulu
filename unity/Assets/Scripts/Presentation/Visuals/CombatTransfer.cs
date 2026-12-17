using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Zhulu.Presentation
{
    // One non-rendered animation donor per battle. Only sample while a
    // visible unit needs a clip missing from its own GLB.
    internal sealed class CombatSource
    {
        internal readonly GameObject Root;
        internal readonly Transform Hips, Head;
        internal readonly Limb[] Limbs = new Limb[4];
        readonly Dictionary<string,AnimationClip> _clips = new(StringComparer.OrdinalIgnoreCase);
        readonly GameObject _sampleRoot;
        readonly float _stand;

        internal CombatSource(Transform parent,GameObject source,AnimationClip[] clips)
        {
            Root=Object.Instantiate(source,parent,false);
            Root.name="Combat motion reference";
            foreach(var view in Root.GetComponentsInChildren<Renderer>(true)) view.enabled=false;
            foreach(var clip in clips) Add(clip);
            var legacy=Root.GetComponentInChildren<Animation>(true);
            var animator=Root.GetComponentInChildren<Animator>(true);
            _sampleRoot=legacy!=null ? legacy.gameObject : animator!=null ? animator.gameObject : Root;
            if(legacy!=null)
            {
                legacy.Stop();
                legacy.enabled=false;
                foreach(AnimationState track in legacy) Add(track.clip);
            }
            if(animator!=null) animator.enabled=false;
            for(int i=0;i<2;i++)
            {
                string side=i==0 ? "l" : "r";
                Limbs[i]=new Limb(Root,"upperarm.","lowerarm.","hand.",side);
                Limbs[i+2]=new Limb(Root,"upperleg.","lowerleg.","foot.",side);
            }
            Hips=SoldierMotion.Joint(Root,"hips");
            Head=SoldierMotion.Joint(Root,"head");
            Sample("Idle",0);
            _stand=Height();
        }

        void Add(AnimationClip clip)
        {
            if(clip!=null) _clips[clip.name.Substring(clip.name.LastIndexOf('|')+1)]=clip;
        }
        float Height()=>Hips!=null ? Root.transform.InverseTransformPoint(Hips.position).y : 1;
        internal float Level => Mathf.Clamp(Height()/Mathf.Max(.01f,_stand),.10f,1.1f);
        internal bool Sample(string key,float phase)
        {
            if(!_clips.TryGetValue(key,out var clip)) return false;
            // Stay just before the end of a looping import when holding a pose.
            clip.SampleAnimation(_sampleRoot,Mathf.Min(.999f, Mathf.Clamp01(phase))*clip.length);
            return true;
        }
    }

    internal sealed class CombatTransfer
    {
        readonly Transform _root, _hips, _head;
        readonly Limb[] _target=new Limb[4];
        readonly CombatSource _source;
        readonly string _swing;
        readonly bool _mounted;

        internal CombatTransfer(GameObject model,CombatSource source,string kind,bool mounted)
        {
            _root=model.transform;
            _mounted=mounted;
            _source=source;
            _hips=SoldierMotion.Joint(model,"Hips");
            _head=SoldierMotion.Joint(model,"Head");
            _swing=kind switch {
                "pike" or "banner" => "2H_Melee_Attack_Stab",
                "tide" or "bow" => "2H_Ranged_Shooting",
                "ranger" or "scout" => "1H_Melee_Attack_Stab",
                "guard" => "1H_Melee_Attack_Chop",
                _ => "1H_Melee_Attack_Slice_Diagonal"
            };
            for(int i=0;i<2;i++)
            {
                string side=i==0 ? "L" : "R";
                _target[i]=new Limb(model,"UpperArm_","LowerArm_","Hand_",side);
                _target[i+2]=new Limb(model,"UpperLeg_","LowerLeg_","Foot_",side);
            }
        }

        internal bool Apply(float phase,bool braced=false,bool hit=false,bool falling=false)
        {
            string clip=falling ? "Death_A" : hit ? (braced ? "Block_Hit" : "Hit_A") : braced ? "Blocking" : _swing;
            if(!_source.Sample(clip,phase)) return false;
            Transform from=_source.Root.transform;
            if(!_mounted && _hips!=null && _head!=null && _source.Hips!=null && _source.Head!=null)
            {
                var up=_root.TransformDirection(from.InverseTransformDirection(_source.Head.position-_source.Hips.position));
                var lean=Quaternion.FromToRotation(_head.position-_hips.position,up);
                _hips.rotation=Quaternion.Slerp(Quaternion.identity,lean,falling ? 1 : .6f)*_hips.rotation;
                if(falling)
                {
                    var height=Vector3.Dot(_hips.position-_root.parent.position,Vector3.up);
                    _hips.position+=Vector3.up*(height*(_source.Level-1));
                }
            }
            int count=falling && !_mounted ? 4 : 2;
            for(int i=0;i<count;i++) _target[i].Transfer(_source.Limbs[i],from,_root);
            return true;
        }
    }
}
