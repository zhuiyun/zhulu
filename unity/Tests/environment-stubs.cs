// CPU geometry surrogate. It executes production importer/bakers, not a GPU renderer.
using System;
using System.Collections.Generic;
using System.Linq;
namespace UnityEngine.Rendering { public enum IndexFormat { UInt16, UInt32 } }
namespace UnityEngine {
    public class Object { public string name; }
    public class ScriptableObject : Object { public static T CreateInstance<T>() where T:new()=>new T(); }
    public static class JsonUtility {
        public static T FromJson<T>(string text)=>System.Text.Json.JsonSerializer.Deserialize<T>(text,
            new System.Text.Json.JsonSerializerOptions { IncludeFields=true });
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public float sqrMagnitude=>x*x+y*y+z*z;
        public float magnitude=>MathF.Sqrt(sqrMagnitude);
        public Vector3 normalized=>magnitude<1e-10f ? zero : this/magnitude;
        public static Vector3 zero=>new(0,0,0);
        public static Vector3 one=>new(1,1,1);
        public static Vector3 up=>new(0,1,0);
        public static Vector3 right=>new(1,0,0);
        public static Vector3 forward=>new(0,0,1);
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator -(Vector3 a)=>new(-a.x,-a.y,-a.z);
        public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator *(float b,Vector3 a)=>a*b;
        public static Vector3 operator /(Vector3 a,float b)=>new(a.x/b,a.y/b,a.z/b);
        public static Vector3 Scale(Vector3 a,Vector3 b)=>new(a.x*b.x,a.y*b.y,a.z*b.z);
        public static Vector3 Min(Vector3 a,Vector3 b)=>new(MathF.Min(a.x,b.x),MathF.Min(a.y,b.y),MathF.Min(a.z,b.z));
        public static Vector3 Max(Vector3 a,Vector3 b)=>new(MathF.Max(a.x,b.x),MathF.Max(a.y,b.y),MathF.Max(a.z,b.z));
        public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Math.Clamp(t,0,1);
    }
    public struct Vector4 {
        public float x,y,z,w;
        public Vector4(float x,float y,float z,float w){this.x=x;this.y=y;this.z=z;this.w=w;}
        public float sqrMagnitude=>x*x+y*y+z*z+w*w;
    }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;}
    }
    public struct BoneWeight { public int boneIndex0,boneIndex1; public float weight0,weight1; }
    public struct Matrix4x4 { public Vector3 translation; public Vector3 MultiplyPoint3x4(Vector3 p)=>p+translation; public static Matrix4x4 Translate(Vector3 p)=>new(){translation=p}; }
    public struct Bounds {
        public Vector3 center,size;
        public Vector3 min=>center-size*.5f;
        public Vector3 max=>center+size*.5f;
        public Vector3 extents=>size*.5f;
        public Bounds(Vector3 center,Vector3 size){this.center=center;this.size=size;}
    }
    public static class Mathf {
        public const float PI=MathF.PI;
        public static float Sin(float a)=>MathF.Sin(a);
        public static float Cos(float a)=>MathF.Cos(a);
        public static float Sqrt(float a)=>MathF.Sqrt(a);
        public static float Abs(float a)=>MathF.Abs(a);
        public static float Atan2(float a,float b)=>MathF.Atan2(a,b);
        public static float Sign(float a)=>a>=0 ? 1 : -1;
        public static float Pow(float a,float b)=>MathF.Pow(a,b);
        public static float Min(float a,float b)=>MathF.Min(a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static float Max(float a,float b)=>MathF.Max(a,b);
        public static int Max(int a,int b)=>Math.Max(a,b);
        public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
        public static int Clamp(int a,int b,int c)=>Math.Clamp(a,b,c);
        public static float Clamp01(float a)=>Math.Clamp(a,0,1);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
        public static int FloorToInt(float a)=>(int)MathF.Floor(a);
        public static int CeilToInt(float a)=>(int)MathF.Ceiling(a);
        public static int RoundToInt(float a)=>(int)MathF.Round(a);
        public static float LinearToGammaSpace(float a)=>a<=.0031308f ? 12.92f*a : 1.055f*MathF.Pow(a,1/2.4f)-.055f;
    }
    public class Mesh : Object {
        public Rendering.IndexFormat indexFormat;
        public Vector3[] vertices=Array.Empty<Vector3>(),normals=Array.Empty<Vector3>();
        public Vector2[] uv=Array.Empty<Vector2>();
        public Color32[] colors32=Array.Empty<Color32>();
        public BoneWeight[] boneWeights=Array.Empty<BoneWeight>();
        public Matrix4x4[] bindposes=Array.Empty<Matrix4x4>();
        public int[] triangles=Array.Empty<int>();
        public Bounds bounds;
        public int vertexCount=>vertices.Length;
        public int subMeshCount=>1;
        readonly Dictionary<int,List<Vector4>> channels=new();
        public void SetVertices(List<Vector3> p)=>vertices=p.ToArray();
        public void SetNormals(List<Vector3> p)=>normals=p.ToArray();
        public void SetColors(List<Color32> c)=>colors32=c.ToArray();
        public void SetUVs(int channel,List<Vector2> data){if(channel!=0)throw new Exception("UV shape");uv=data.ToArray();}
        public void SetUVs(int channel,List<Vector4> data)=>channels[channel]=data.ToList();
        public void GetUVs(int channel,List<Vector4> data){data.Clear();if(channels.TryGetValue(channel,out var v))data.AddRange(v);}
        public void SetTriangles(List<int> t,int sub,bool recalculate=true){triangles=t.ToArray();if(recalculate)RecalculateBounds();}
        public uint GetIndexCount(int sub)=>(uint)triangles.Length;
        public void RecalculateBounds(){
            if(vertices.Length==0)return;
            var lo=vertices[0];var hi=lo;
            foreach(var p in vertices){lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);}
            bounds=new Bounds((lo+hi)*.5f,hi-lo);
        }
        public void RecalculateNormals(){
            normals=new Vector3[vertices.Length];
            for(int i=0;i<triangles.Length;i+=3){
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var n=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]).normalized;
                normals[a]+=n;normals[b]+=n;normals[c]+=n;
            }
            for(int i=0;i<normals.Length;i++)normals[i]=normals[i].normalized;
        }
    }
}
namespace UnityEditor.AssetImporters {
    [AttributeUsage(AttributeTargets.Class)]public sealed class ScriptedImporterAttribute:Attribute {public ScriptedImporterAttribute(int v,string ext){} }
    public abstract class ScriptedImporter { public abstract void OnImportAsset(AssetImportContext ctx); }
    public class AssetImportContext {
        public string assetPath;
        public UnityEngine.Object Main;
        public void AddObjectToAsset(string key,UnityEngine.Object asset){}
        public void SetMainObject(UnityEngine.Object asset)=>Main=asset;
    }
}
