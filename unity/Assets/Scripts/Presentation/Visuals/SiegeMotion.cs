using System;
using System.Collections.Generic;
using UnityEngine;

namespace Zhulu.Presentation
{
    // Rotate original mesh nodes only. Ram wheels have corner pivots and
    // need a translation correction to turn about the axle.
    internal sealed class SiegeMotion
    {
        sealed class Part
        {
            internal Transform Node;
            internal Vector3 Origin, Offset;
            internal Quaternion Rest;
            internal float Radius;

            internal Part(Transform node)
            {
                Node=node;
                Origin=node.localPosition;
                Rest=node.localRotation;
                var filter=node.GetComponentInChildren<MeshFilter>(true);
                if(filter!=null && filter.sharedMesh!=null)
                {
                    Bounds b=filter.sharedMesh.bounds;
                    var center=filter.transform.TransformPoint(b.center);
                    Offset=node.parent.InverseTransformPoint(center)-Origin;
                    Radius=filter.transform.TransformVector(Vector3.up * b.extents.y).magnitude;
                }
            }
        }

        readonly List<Part> _wheels=new();
        readonly Part _beam, _arrow, _ram;
        internal SiegeMotion(GameObject model)
        {
            foreach(var t in model.GetComponentsInChildren<Transform>(true))
            {
                if(t.name.StartsWith("wheel",StringComparison.OrdinalIgnoreCase)) _wheels.Add(new Part(t));
                else if(t.name=="catapult") _beam=new Part(t);
                else if(t.name=="ram") _ram=new Part(t);
                else if(t.name=="arrow") _arrow=new Part(t);
            }
        }

        internal void Pose(float distance,float phase)
        {
            foreach(var wheel in _wheels)
            {
                if(wheel.Radius<.001f) continue;
                var spin=Quaternion.AngleAxis(Mathf.Repeat(distance/wheel.Radius,2*Mathf.PI)*Mathf.Rad2Deg,Vector3.forward);
                wheel.Node.localRotation=spin*wheel.Rest;
                wheel.Node.localPosition=wheel.Origin+wheel.Offset-spin*wheel.Offset;
            }
            float release=Mathf.SmoothStep(0,1,phase/.22f);
            float recoil=release*(1-Mathf.SmoothStep(0,1,(phase-.27f)/.73f));
            if(_beam!=null) _beam.Node.localRotation=Quaternion.Euler(0,0,96*recoil)*_beam.Rest;
            if(_ram!=null) _ram.Node.localPosition=_ram.Origin+Vector3.left*(.38f*recoil);
            if(_arrow!=null)
            {
                bool onTrack=phase<.16f || phase>.82f;
                if(_arrow.Node.gameObject.activeSelf!=onTrack) _arrow.Node.gameObject.SetActive(onTrack);
                _arrow.Node.localPosition=_arrow.Origin+(phase<.16f ? Vector3.left*(phase*3) : Vector3.zero);
            }
        }
    }
}
