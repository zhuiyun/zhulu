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
            renderer.updateWhenOffscreen=false;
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
        Vector3[] fromPosition;
        Quaternion[] fromRotation;
        Vector3 fromLeft,fromRight;
        int previous=-1;
        float blendAge=1;

        public void Sample(int clip,float seconds,float distance,float elapsed=0)
        {
            // If interrupted during a turn or attack, start from the displayed
            // pose and the same foot supports that placed the body last frame.
            if(previous>=0 && previous!=clip)
            {
                fromPosition??=new Vector3[joints.Length];
                fromRotation??=new Quaternion[joints.Length];
                fromLeft=left; fromRight=right;
                for(int j=0;j<joints.Length;j++)
                {
                    fromPosition[j]=joints[j].localPosition;
                    fromRotation[j]=joints[j].localRotation;
                }
                blendAge=0;
            }
            previous=clip;
            blendAge+=elapsed;
            float mix=Mathf.SmoothStep(0,1,blendAge/(clip==Action ? .09f : .15f));
            var t=asset.Clips[clip];
            float phase=t.Stride>0 ? Mathf.Repeat(distance/(Scale*t.Stride),1) :
                clip==Idle ? Mathf.Repeat(seconds/t.Duration,1) : Mathf.Clamp01(seconds/t.Duration);
            SamplePhase=phase;
            float frame=phase*t.Frames;
            int f=Mathf.Min((int)frame,t.Frames-1);
            float blend=frame-f;
            right=Vector3.Lerp(t.Right[f],t.Right[f+1],blend);
            left=Vector3.Lerp(t.Left[f],t.Left[f+1],blend);
            if(mix<1)
            {
                right=Vector3.Lerp(fromRight,right,mix);
                left=Vector3.Lerp(fromLeft,left,mix);
            }
            var lift=Vector3.up*Mathf.Lerp(t.Lift[f],t.Lift[f+1],blend);
            for(int j=0;j<joints.Length;j++)
            {
                int i=f*joints.Length+j,k=i+joints.Length;
                var position=Vector3.Lerp(t.Position[i],t.Position[k],blend)+lift;
                var rotation=Quaternion.Slerp(t.Rotation[i],t.Rotation[k],blend);
                joints[j].localPosition=mix<1 ? Vector3.Lerp(fromPosition[j],position,mix) : position;
                joints[j].localRotation=mix<1 ? Quaternion.Slerp(fromRotation[j],rotation,mix) : rotation;
            }
        }
    }
}
