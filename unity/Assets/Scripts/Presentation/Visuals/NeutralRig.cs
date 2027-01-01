using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using Zhulu.Simulation;
using Object=UnityEngine.Object;

namespace Zhulu.Presentation
{
    // One skinned draw per actor. Skin-space tracks include the inverse bind
    // matrix, so the runtime joints are siblings with identity bind poses.
    internal sealed class NeutralRig
    {
        public const int Idle=0, Walk=1, Run=2, Hit=3, Fall=4, Action=5;
        sealed class Track
        {
            public int Frames;
            public float Duration,Stride;
            public Vector3[] Position,Left,Right;
            public Quaternion[] Rotation;
            public float[] Lift;
        }

        sealed class Asset
        {
            public int Users,Count;
            public Mesh Mesh;
            public Material Material;
            public Texture2D Paint,Normal;
            public Track[] Clips=new Track[6];

            static Vector3 Vec(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            static Texture2D Texture(BinaryReader r,bool linear)
            {
                var tex=new Texture2D(2,2,TextureFormat.RGB24,true,linear);
                if(!tex.LoadImage(r.ReadBytes(r.ReadInt32()),true)) throw new InvalidDataException("Neutral atlas");
                return tex;
            }

            public Asset(NeutralRole role)
            {
                var data=Resources.Load<TextAsset>("Neutral/"+role);
                using var stream=new MemoryStream(data.bytes);
                Resources.UnloadAsset(data);
                using var r=new BinaryReader(new GZipStream(stream,CompressionMode.Decompress));
                int n=r.ReadInt32(),indices=r.ReadInt32();
                Count=r.ReadInt32();
                var pos=new Vector3[n]; var norm=new Vector3[n]; var uv=new Vector2[n];
                var surface=new Vector3[n]; var skin=new BoneWeight[n];
                for(int i=0;i<n;i++)
                {
                    pos[i]=Vec(r); norm[i]=Vec(r);
                    uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                    surface[i]=Vec(r);
                    skin[i]=new BoneWeight {
                        boneIndex0=(int)r.ReadSingle(),boneIndex1=(int)r.ReadSingle(),
                        boneIndex2=(int)r.ReadSingle(),boneIndex3=(int)r.ReadSingle(),
                        weight0=r.ReadSingle(),weight1=r.ReadSingle(),weight2=r.ReadSingle(),weight3=r.ReadSingle()
                    };
                }
                var triangles=new int[indices];
                for(int i=0;i<indices;i++) triangles[i]=r.ReadUInt16();
                var bind=new Matrix4x4[Count];
                for(int i=0;i<Count;i++) bind[i]=Matrix4x4.identity;
                Mesh=new Mesh {name=role.ToString(),vertices=pos,normals=norm,uv=uv,
                    triangles=triangles,bindposes=bind,boneWeights=skin};
                Mesh.SetUVs(1,surface);
                Mesh.RecalculateTangents();
                Mesh.UploadMeshData(true);
                Paint=Texture(r,false); Normal=Texture(r,true);
                Material=new Material(Resources.Load<Shader>("Neutral/NeutralSkin"));
                Material.SetTexture("_Paint",Paint);
                Material.SetTexture("_Detail",Normal);
                for(int i=0;i<6;i++)
                {
                    var t=Clips[i]=new Track {Frames=r.ReadInt32(),Duration=r.ReadSingle(),Stride=r.ReadSingle()};
                    int length=(t.Frames+1)*Count;
                    t.Position=new Vector3[length]; t.Rotation=new Quaternion[length]; t.Lift=new float[t.Frames+1];
                    t.Right=new Vector3[t.Frames+1]; t.Left=new Vector3[t.Frames+1];
                    for(int f=0;f<=t.Frames;f++)
                    {
                        t.Right[f]=Vec(r); t.Left[f]=Vec(r);
                        t.Lift[f]=r.ReadSingle();
                        for(int j=f*Count;j<(f+1)*Count;j++)
                        {
                            t.Position[j]=Vec(r);
                            t.Rotation[j]=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        }
                    }
                }
            }
        }

        static readonly Dictionary<NeutralRole,Asset> Cache=new();
        readonly Asset asset;
        readonly Transform[] joints;
        public readonly NeutralRole Role;
        public readonly GameObject Root;
        public readonly float Scale;
        public float Duration(int clip) => asset.Clips[clip].Duration;

        public NeutralRig(NeutralRole role,Transform parent,float scale)
        {
            Role=role;
            Scale=scale;
            if(!Cache.TryGetValue(role,out var a)) Cache[role]=a=new Asset(role);
            asset=a; a.Users++;
            Root=new GameObject(role.ToString()){layer=parent.gameObject.layer};
            Root.transform.SetParent(parent,false);
            Root.transform.localScale=Vector3.one*scale;
            joints=new Transform[a.Count];
            for(int i=0;i<a.Count;i++)
            {
                joints[i]=new GameObject("Joint "+i).transform;
                joints[i].SetParent(Root.transform,false);
            }
            var renderer=Root.AddComponent<SkinnedMeshRenderer>();
            renderer.updateWhenOffscreen=true;
            renderer.quality=SkinQuality.Bone4;
            renderer.sharedMesh=a.Mesh;
            renderer.sharedMaterial=a.Material;
            renderer.bones=joints;
            renderer.rootBone=Root.transform;
            renderer.localBounds=new Bounds(Vector3.up*1.5f,new Vector3(9,6,9));
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            Sample(Idle,0,0);
        }

        public void Release()
        {
            if(Root!=null) { Root.SetActive(false); Object.Destroy(Root); }
            if(--asset.Users!=0) return;
            Cache.Remove(Role);
            Object.Destroy(asset.Mesh); Object.Destroy(asset.Material);
            Object.Destroy(asset.Paint); Object.Destroy(asset.Normal);
        }

        // Sole samples come from the weighted mesh, including boot thickness.
        // Use the higher support requirement. Airborne frames retain their lift.
        Vector3 right,left;
        public float Support(Vector3 pos,Quaternion rotation,WorldArt world)
        {
            float Offset(Vector3 sole)
            {
                var p=pos+rotation*(sole*Scale);
                float h=world.FootHeight(p.x,-p.z,pos.y);
                return h-p.y;
            }
            float delta=Mathf.Max(Offset(left),Offset(right))+Scale*Mathf.Min(left.y,right.y);
            return Mathf.Clamp(delta,-.12f*Scale,.22f*Scale);
        }

        // Ground offset lives on the skeleton, never on the simulation root.
        internal float SamplePhase { get; private set; }
        struct Pose { public Vector3 Position; public Quaternion Rotation; }
        Pose[] previous;
        int lastClip=-1;
        float transition=1,walkPhase,lastDistance;
        Vector3 previousLeft,previousRight;

        public void Sample(int clip,float seconds,float distance,float elapsed=-1)
        {
            if(elapsed<0) transition=1;
            else if(lastClip>=0 && lastClip!=clip)
            {
                previous??=new Pose[joints.Length];
                for(int j=0;j<joints.Length;j++)
                    previous[j]=new Pose {Position=joints[j].localPosition,Rotation=joints[j].localRotation};
                previousLeft=left;previousRight=right;
                transition=0;
            }
            // The six campaign rigs use skin-space head joint 5.
            // Ease back to its authored shape before the headdress touches
            // down. Keep the original sampled contacts, sole and root tracks.
            const int head=5;
            if(joints.Length>head && (lastClip<0 || lastClip==Fall || clip==Fall))
            {
                float round=clip==Fall?1-Mathf.SmoothStep(0,1,Mathf.Clamp01(seconds/(.32f*Duration(Fall)))):1;
                joints[head].localScale=new Vector3(1+.115f*round,1,1+.065f*round);
            }
            lastClip=clip;
            float duration=clip==Hit || clip==Fall ? .055f : clip==Action ? .085f : .13f;
            transition=Mathf.Min(1,transition+Mathf.Max(0,elapsed)/duration);
            float mix=Mathf.SmoothStep(0,1,transition);
            var t=asset.Clips[clip];
            if(t.Stride>0)
            {
                if(elapsed<0)walkPhase=0;
                else walkPhase=Mathf.Repeat(walkPhase+
                    ActorMotion.Cycles(distance-lastDistance,Scale*t.Stride,elapsed,t.Duration),1);
            }
            lastDistance=distance;
            float phase=t.Stride>0 ? walkPhase :
                clip==Idle ? Mathf.Repeat(seconds/t.Duration,1) : Mathf.Clamp01(seconds/t.Duration);
            SamplePhase=phase;
            float frame=phase*t.Frames;
            int f=Mathf.Min((int)frame,t.Frames-1);
            float blend=frame-f;
            right=Vector3.Lerp(t.Right[f],t.Right[f+1],blend);
            left=Vector3.Lerp(t.Left[f],t.Left[f+1],blend);
            if(transition<1)
            {
                left=Vector3.Lerp(previousLeft,left,mix);
                right=Vector3.Lerp(previousRight,right,mix);
            }
            var lift=Vector3.up*Mathf.Lerp(t.Lift[f],t.Lift[f+1],blend);
            for(int j=0;j<joints.Length;j++)
            {
                int i=f*joints.Length+j,k=i+joints.Length;
                var position=Vector3.Lerp(t.Position[i],t.Position[k],blend)+lift;
                var rotation=Quaternion.Slerp(t.Rotation[i],t.Rotation[k],blend);
                joints[j].localPosition=transition<1?Vector3.Lerp(previous[j].Position,position,mix):position;
                joints[j].localRotation=transition<1?Quaternion.Slerp(previous[j].Rotation,rotation,mix):rotation;
            }
        }
    }
}
