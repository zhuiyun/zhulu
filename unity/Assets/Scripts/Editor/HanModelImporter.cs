using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Presentation;

namespace Zhulu.Editor
{
    // A .han3d source is one gzip-wrapped GLB produced by pack_han.py.
    // Read only single-skin models with at most two weights per vertex. All conversion happens
    // at import time, including baking surface parameters into a single draw.
    [ScriptedImporter(6, "han3d")]
    public sealed class HanModelImporter : ScriptedImporter
    {
#pragma warning disable 0649
        [Serializable] private class Document
        {
            public Node[] nodes;
            public Skin[] skins;
            public Shape[] meshes;
            public Surface[] materials;
            public AnimationData[] animations;
            public Accessor[] accessors;
            public View[] bufferViews;
        }
        [Serializable] private class Node { public string name; public float[] translation; public int[] children; }
        [Serializable] private class Skin { public int[] joints; }
        [Serializable] private class Shape { public Primitive[] primitives; }
        [Serializable] private class Primitive { public int indices, material; public Attributes attributes; }
        [Serializable] private class Attributes { public int POSITION, NORMAL, COLOR_0, JOINTS_0, WEIGHTS_0; }
        [Serializable] private class Surface { public string name; public Pbr pbrMetallicRoughness; }
        [Serializable] private class Pbr { public float metallicFactor, roughnessFactor; }
        [Serializable] private class AnimationData { public string name; public Binding[] channels; public Sampler[] samplers; }
        [Serializable] private class Binding { public int sampler; public Target target; }
        [Serializable] private class Target { public int node; public string path; }
        [Serializable] private class Sampler { public int input, output; public string interpolation; }
        [Serializable] private class View { public int byteOffset, byteLength, byteStride; }
        [Serializable] private class Accessor { public int bufferView, byteOffset, componentType, count; public string type; }
#pragma warning restore 0649

        private sealed class Buffer
        {
            public readonly Document Doc;
            public readonly byte[] Bytes;
            private readonly int _start;

            public Buffer(string path)
            {
                using (var input = File.OpenRead(path))
                using (var gz = new GZipStream(input, CompressionMode.Decompress))
                using (var stream = new MemoryStream())
                {
                    gz.CopyTo(stream);
                    Bytes = stream.ToArray();
                }
                Check(BitConverter.ToInt32(Bytes, 0) == 0x46546c67 && BitConverter.ToInt32(Bytes, 4) == 2 &&
                      BitConverter.ToInt32(Bytes, 8) == Bytes.Length && BitConverter.ToInt32(Bytes, 16) == 0x4e4f534a, "GLB header");
                int length = BitConverter.ToInt32(Bytes, 12);
                _start = 28 + length;
                Check(BitConverter.ToInt32(Bytes, _start - 4) == 0x004e4942 &&
                    BitConverter.ToInt32(Bytes, _start - 8) == Bytes.Length - _start, "GLB binary chunk");
                Doc = JsonUtility.FromJson<Document>(Encoding.UTF8.GetString(Bytes, 20, length));
                Check(Doc.skins.Length == 1 && Doc.meshes.Length == 1, "expected one rig and mesh");
            }

            public int At(int id, int count, int type, string shape, int width)
            {
                var a = Doc.accessors[id];
                var v = Doc.bufferViews[a.bufferView];
                Check(a.componentType == type && a.count == count && count > 0 && a.type == shape &&
                      v.byteStride == 0 && a.byteOffset >= 0 && v.byteOffset >= 0 &&
                      a.byteOffset + (long)count * width <= v.byteLength &&
                      _start + (long)v.byteOffset + v.byteLength <= Bytes.Length, "accessor " + id);
                return _start + v.byteOffset + a.byteOffset;
            }

            // Reflect X to keep the model's authored +Z facing and convert handedness.
            public Vector3 Point(int at) => new Vector3(-Float(at), Float(at+4), Float(at+8));
            public float Float(int at) => BitConverter.ToSingle(Bytes, at);
            public byte Srgb(int at)
            {
                float linear = BitConverter.ToUInt16(Bytes, at) / 65535f;
                return (byte)Mathf.Clamp(Mathf.RoundToInt(255f * Mathf.LinearToGammaSpace(linear)), 0, 255);
            }
        }

        private static void Check(bool condition, string field)
        {
            if (!condition) throw new InvalidDataException("Invalid Han3D " + field);
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var buffer = new Buffer(ctx.assetPath);
            var model = ScriptableObject.CreateInstance<HanModelAsset>();
            model.name = Path.GetFileNameWithoutExtension(ctx.assetPath);
            model.Joints = ReadJoints(buffer.Doc);
            model.Clips = ReadClips(buffer, model.Joints.Length);
            model.Geometry = ReadMesh(buffer, model.Joints, model.name, out model.BlendedSkin);
            model.Geometry.name = model.name + " mesh";
            ctx.AddObjectToAsset("mesh", model.Geometry);
            if (model.name.Length > 2 && model.name[1] == '_' && model.name[0] is 'C' or 'F' or 'I' or 'K')
            {
                model.Crowd = HanCrowdBake.Bake(model.Geometry);
                ctx.AddObjectToAsset("crowd", model.Crowd);
                RefinePortrait(model,buffer.Doc);
                BakeSoles(model);
            }
            model.Upgrade2 = HanBuildingUpgrades.Bake(model.name, false);
            model.Upgrade3 = HanBuildingUpgrades.Bake(model.name, true);
            var basis = model.Geometry.bounds;
            model.Ruins = HanRuins.Bake(model.name, basis);
            if (model.Ruins != null)
            {
                HanFractureBake.Bake(model.name, model.Geometry, basis);
                if (model.Upgrade2 != null) HanFractureBake.Bake(model.name, model.Upgrade2, basis);
                if (model.Upgrade3 != null) HanFractureBake.Bake(model.name, model.Upgrade3, basis);
                ctx.AddObjectToAsset("ruins", model.Ruins);
            }
            if (model.Upgrade2 != null) ctx.AddObjectToAsset("upgrade2", model.Upgrade2);
            if (model.Upgrade3 != null) ctx.AddObjectToAsset("upgrade3", model.Upgrade3);
            ctx.AddObjectToAsset("model", model);
            ctx.SetMainObject(model);
        }

        private static HanModelAsset.Joint[] ReadJoints(Document g)
        {
            var ids = g.skins[0].joints;
            var joints = new HanModelAsset.Joint[ids.Length];
            for (int j = 0; j < joints.Length; j++) joints[j].Parent = -1;
            for (int j = 0; j < joints.Length; j++)
            {
                var n = g.nodes[j];
                Check(ids[j] == j && (j == 0 || joints[j].Parent >= 0), "joint ordering");
                joints[j].Name = n.name;
                var p = n.translation;
                joints[j].Offset = new Vector3(-p[0], p[1], p[2]);
                if (n.children == null) continue;
                foreach (int child in n.children)
                {
                    Check(child > j && child < ids.Length && joints[child].Parent < 0, "parent");
                    joints[child].Parent = j;
                }
            }
            return joints;
        }

        private static Mesh ReadMesh(Buffer data, HanModelAsset.Joint[] joints, string id, out bool blended)
        {
            blended = false;
            var g = data.Doc;
            var primitives = g.meshes[0].primitives;
            int count = 0, indexCount = 0;
            foreach (var p in primitives)
            {
                count += g.accessors[p.attributes.POSITION].count;
                indexCount += g.accessors[p.indices].count;
            }
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color32[count];
            var parameters = new Vector2[count];
            var weights = new BoneWeight[count];
            var triangles = new int[indexCount];
            int first = 0, write = 0;
            foreach (var p in primitives)
            {
                var a = p.attributes;
                int n = g.accessors[a.POSITION].count;
                int pos = data.At(a.POSITION,n,5126,"VEC3",12), normal = data.At(a.NORMAL,n,5126,"VEC3",12);
                int color = data.At(a.COLOR_0,n,5123,"VEC4",8);
                int joint = data.At(a.JOINTS_0,n,5121,"VEC4",4), weight = data.At(a.WEIGHTS_0,n,5121,"VEC4",4);
                var material = g.materials[p.material];
                var pbr = material.pbrMetallicRoughness;
                var factors = new Vector2(pbr.metallicFactor,pbr.roughnessFactor);
                string label = material.name.Replace("Operator / ", "");
                byte dye = label is "Woven silk" or "Gloss lacquer" or "Red lacquer" ? (byte)255 :
                    label == "Glazed tile" ? (byte)96 : (byte)0;
                // These fortifications have no silk, lacquer or roof tiles.
                if (id is "wall" or "palisade" or "stakes" or "trap")
                    dye = label is "Masonry" or "Painted timber" ? (byte)100 : (byte)0;
                for (int i = 0; i < n; i++)
                {
                    int dest = first+i, c = color+8*i;
                    positions[dest] = data.Point(pos+12*i);
                    normals[dest] = data.Point(normal+12*i);
                    colors[dest] = new Color32(data.Srgb(c),data.Srgb(c+2),data.Srgb(c+4),dye);
                    parameters[dest] = factors;
                    int j = joint+4*i, w = weight+4*i;
                    int bone = data.Bytes[j], other = data.Bytes[j+1], a0 = data.Bytes[w], a1 = data.Bytes[w+1];
                    Check(bone < joints.Length && a0 >= a1 && a0+a1 == 255 && data.Bytes[w+2] == 0 &&
                        data.Bytes[w+3] == 0 && (a1 == 0 || other < joints.Length && other != bone), "two-weight skin");
                    blended |= a1 > 0;
                    weights[dest] = new BoneWeight {
                        boneIndex0 = bone, weight0 = a0/255f,
                        boneIndex1 = a1 == 0 ? 0 : other, weight1 = a1/255f
                    };
                }
                int size = g.accessors[p.indices].count;
                int start = data.At(p.indices,size,5123,"SCALAR",2);
                Check(size % 3 == 0, "triangle count");
                for (int i = 0; i < size; i += 3)
                {
                    int ia = BitConverter.ToUInt16(data.Bytes, start+2*i);
                    int ib = BitConverter.ToUInt16(data.Bytes, start+2*i+2);
                    int ic = BitConverter.ToUInt16(data.Bytes, start+2*i+4);
                    Check(ia < n && ib < n && ic < n, "index out of range");
                    triangles[write++] = first+ia;
                    triangles[write++] = first+ic;
                    triangles[write++] = first+ib;
                }
                // Smooth only small surface seams within one rigid part. Armour
                // edges, facial features and different joints stay independent.
                if (label is "Woven silk" or "Porcelain skin" or "Face | velvet skin" or "Brows and hair")
                {
                    var groups = new System.Collections.Generic.Dictionary<(Vector3,int),int>();
                    var links = new int[n];
                    var original = new Vector3[n];
                    Array.Copy(normals, first, original, 0, n);
                    for (int i=0; i<n; i++)
                    {
                        var key=(positions[first+i],weights[first+i].boneIndex0);
                        groups.TryGetValue(key,out links[i]);
                        groups[key]=i+1;
                    }
                    for (int i=0; i<n; i++)
                    {
                        var key=(positions[first+i],weights[first+i].boneIndex0);
                        Vector3 sum=Vector3.zero;
                        for(int j=groups[key]-1;j>=0;j=links[j]-1)
                            if(Vector3.Dot(original[i],original[j])>.8f) sum+=original[j];
                        if(sum.sqrMagnitude>.001f) normals[first+i]=sum.normalized;
                    }
                }
                first += n;
            }

            // Rest joints are translation-only. The inverse cumulative translation
            // is the bind matrix in the reflected mesh's local coordinates.
            var bind = new Matrix4x4[joints.Length];
            var origins = new Vector3[joints.Length];
            for (int j = 0; j < joints.Length; j++)
            {
                int parent = joints[j].Parent;
                origins[j] = joints[j].Offset + (parent < 0 ? Vector3.zero : origins[parent]);
                bind[j] = Matrix4x4.Translate(-origins[j]);
            }
            var mesh = new Mesh { indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.uv = parameters;
            mesh.bindposes = bind;
            mesh.boneWeights = weights;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Split paired, curved interior edges only. The opposite winding
        // must exist and neither neighbour may already have been split.
        // Keep open seams, rigid attachments and the distant mesh untouched.
        private static void RefinePortrait(HanModelAsset model,Document doc)
        {
            var mesh=model.Geometry;
            var p=new List<Vector3>(mesh.vertices);
            var n=new List<Vector3>(mesh.normals);
            var c=new List<Color32>(mesh.colors32);
            var w=new List<BoneWeight>(mesh.boneWeights);
            var uv=new List<Vector2>(mesh.uv);
            var faces=new List<int>(mesh.triangles);
            var used=new bool[faces.Count/3];
            int first=0, added=0;
            foreach(var part in doc.meshes[0].primitives)
            {
                int start=first;
                first+=doc.accessors[part.indices].count;
                var label=doc.materials[part.material].name.Replace("Operator / ","");
                if(label!="Face | velvet skin" && label!="Porcelain skin" &&
                    label!="Woven silk" && label!="Brows and hair") continue;
                int limit=added+(label=="Woven silk"?450:label=="Porcelain skin"?250:
                    label=="Brows and hair"?200:500);
                var edges=new Dictionary<(int,int),int>();
                for(int i=start;i<first;i++)
                {
                    int a=faces[i], b=faces[Next(i)];
                    var key=(a,b);
                    edges[key]=edges.ContainsKey(key)?-1:i;
                }
                for(int i=start;i<first && added<limit && added<1400;i++)
                {
                    if(used[i/3]) continue;
                    int a=faces[i], b=faces[Next(i)];
                    if(a==b || edges[(a,b)]!=i || !edges.TryGetValue((b,a),out int j) ||
                        j<=i || used[j/3] || i/3==j/3 || w[a].boneIndex0!=w[b].boneIndex0 ||
                        w[a].weight1>0 || w[b].weight1>0) continue;
                    Vector3 edge=p[b]-p[a];
                    float dot=Vector3.Dot(n[a],n[b]);
                    if(edge.sqrMagnitude<.0004f || dot<.68f || dot>.998f) continue;
                    // Midpoint of the endpoint tangent projections, bounded
                    // to keep the clothing close to its authored silhouette.
                    var offset=(n[b]*Vector3.Dot(edge,n[b])-n[a]*Vector3.Dot(edge,n[a]))*.125f;
                    if(offset.sqrMagnitude<1e-8f || offset.sqrMagnitude>.000036f) continue;
                    Vector3 middle=(p[a]+p[b])*.5f+offset;
                    if(!Safe(i,middle) || !Safe(j,middle)) continue;
                    int m=p.Count;
                    p.Add(middle); n.Add((n[a]+n[b]).normalized);
                    c.Add(new Color32((byte)((c[a].r+c[b].r)/2),(byte)((c[a].g+c[b].g)/2),
                        (byte)((c[a].b+c[b].b)/2),c[a].a));
                    w.Add(w[a]); uv.Add(uv[a]);
                    Split(i,m); Split(j,m); added++;
                }
            }
            if(added==0) return;
            var bind=mesh.bindposes;
            mesh.indexFormat=p.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16;
            mesh.vertices=p.ToArray(); mesh.normals=n.ToArray(); mesh.colors32=c.ToArray();
            mesh.uv=uv.ToArray(); mesh.boneWeights=w.ToArray(); mesh.bindposes=bind;
            mesh.triangles=faces.ToArray(); mesh.RecalculateBounds();

            int Next(int i)=>i%3==2?i-2:i+1;
            bool Safe(int i,Vector3 mid)
            {
                var a=p[faces[i]]; var b=p[faces[Next(i)]]; var tip=p[faces[Next(Next(i))]];
                var normal=Vector3.Cross(b-a,tip-a);
                float area=normal.sqrMagnitude;
                return area>1e-14f && Vector3.Dot(normal,Vector3.Cross(mid-a,tip-a))>.25f*area &&
                    Vector3.Dot(normal,Vector3.Cross(b-mid,tip-mid))>.25f*area;
            }
            void Split(int i,int m)
            {
                used[i/3]=true;
                faces.Add(m); faces.Add(faces[Next(i)]); faces.Add(faces[Next(Next(i))]);
                faces[Next(i)]=m;
            }
        }

        // Store the vertices supporting each sole at different heel/toe and
        // lateral angles once per asset. No runtime mesh readback or BakeMesh.
        private static void BakeSoles(HanModelAsset model)
        {
            var joints=model.Joints;
            bool mounted=Array.Exists(joints,j=>j.Name=="HoofFront_L");
            var soles=new System.Collections.Generic.List<HanModelAsset.Sole>();
            var mesh=model.Geometry;
            var points=mesh.vertices;
            var weights=mesh.boneWeights;
            var bind=mesh.bindposes;
            for(int i=0;i<joints.Length;i++)
            {
                string name=joints[i].Name;
                if(mounted ? !name.StartsWith("Hoof") : name!="Foot_L" && name!="Foot_R") continue;
                var local=new System.Collections.Generic.List<Vector3>();
                for(int j=0;j<points.Length;j++)
                    if(weights[j].boneIndex0==i) local.Add(bind[i].MultiplyPoint3x4(points[j]));
                if(local.Count==0) continue;
                var hull=new System.Collections.Generic.List<Vector3>();
                for(int x=-2;x<=2;x++)
                for(int z=-4;z<=4;z++)
                {
                    Vector3 axis=new Vector3(.35f*x,1,.35f*z);
                    Vector3 best=local[0];
                    foreach(var point in local)
                        if(Vector3.Dot(point,axis)<Vector3.Dot(best,axis)) best=point;
                    if(!hull.Contains(best)) hull.Add(best);
                }
                soles.Add(new HanModelAsset.Sole{Bone=i,Points=hull.ToArray()});
            }
            model.Soles=soles.ToArray();
        }

        private static HanModelAsset.Clip[] ReadClips(Buffer data, int bones)
        {
            var g = data.Doc;
            var clips = new HanModelAsset.Clip[g.animations.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                var animation = g.animations[i];
                var clip = new HanModelAsset.Clip { Name = animation.name, Tracks = new HanModelAsset.Track[animation.channels.Length] };
                for (int j = 0; j < clip.Tracks.Length; j++)
                {
                    var ch = animation.channels[j];
                    var sampler = animation.samplers[ch.sampler];
                    int n = g.accessors[sampler.input].count;
                    int start = data.At(sampler.input,n,5126,"SCALAR",4);
                    float duration = data.Float(start + 4*(n-1));
                    Check(n > 1 && duration > 0 && ch.target.node >= 0 && ch.target.node < bones &&
                          (j == 0 || Mathf.Abs(duration-clip.Duration) < .0001f) &&
                          (string.IsNullOrEmpty(sampler.interpolation) || sampler.interpolation == "LINEAR"), "sampler");
                    clip.Duration = duration;
                    var kind = ch.target.path switch
                    {
                        "translation" => HanModelAsset.Channel.Position,
                        "rotation" => HanModelAsset.Channel.Rotation,
                        "scale" => HanModelAsset.Channel.Scale,
                        _ => throw new InvalidDataException("Unsupported Han3D channel")
                    };
                    bool rot = kind == HanModelAsset.Channel.Rotation;
                    int stride = rot ? 16 : 12;
                    int at = data.At(sampler.output,n,5126,rot ? "VEC4" : "VEC3",stride);
                    var keys = new Vector4[n];
                    for (int k = 0; k < n; k++, at += stride)
                    {
                        Check(Mathf.Abs(data.Float(start+4*k) - k*duration/(n-1)) < .0001f, "nonuniform sampler");
                        float x = data.Float(at), y = data.Float(at+4), z = data.Float(at+8);
                        keys[k] = rot ? new Vector4(x,-y,-z,data.Float(at+12)) :
                            new Vector4(kind == HanModelAsset.Channel.Position ? -x : x,y,z,0);
                    }
                    clip.Tracks[j] = new HanModelAsset.Track { Bone = ch.target.node, Kind = kind, Keys = keys };
                }
                clips[i] = clip;
            }
            return clips;
        }
    }
}
