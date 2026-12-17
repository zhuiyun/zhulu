using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;
using Zhulu.Presentation;

namespace Zhulu.Editor
{
    // A .han3d source is one gzip-wrapped GLB produced by pack_han.py.
    // Read only the exporter’s rigid, single-skin subset. All conversion happens
    // at import time, including baking surface parameters into a single draw.
    [ScriptedImporter(4, "han3d")]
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
            model.Geometry = ReadMesh(buffer, model.Joints, model.name);
            model.Geometry.name = model.name + " mesh";
            ctx.AddObjectToAsset("mesh", model.Geometry);
            if (model.name.Length > 2 && model.name[1] == '_' && model.name[0] is 'C' or 'F' or 'I' or 'K')
            {
                model.Crowd = HanCrowdBake.Bake(model.Geometry);
                ctx.AddObjectToAsset("crowd", model.Crowd);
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

        private static Mesh ReadMesh(Buffer data, HanModelAsset.Joint[] joints, string id)
        {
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
                    int bone = data.Bytes[joint+4*i];
                    Check(bone < joints.Length && data.Bytes[weight+4*i] == 255, "rigid skin");
                    weights[dest] = new BoneWeight { boneIndex0 = bone, weight0 = 1 };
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
