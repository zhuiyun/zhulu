using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor.AssetImporters;
using Zhulu.Editor;
using Zhulu.Presentation;

public static class EnvironmentProbe {
    static void Require(bool value,string why){if(!value)throw new Exception(why);}
    static void Geometry(Mesh mesh){
        Require(mesh.vertexCount>2 && mesh.triangles.Length%3==0,"Empty mesh "+mesh.name);
        Require(mesh.vertices.All(p=>float.IsFinite(p.sqrMagnitude)),"Non-finite geometry "+mesh.name);
        Require(mesh.triangles.All(i=>i>=0 && i<mesh.vertexCount),"Invalid index "+mesh.name);
    }
    static void Fracture(Mesh mesh){
        var a=new List<Vector4>();var b=new List<Vector4>();mesh.GetUVs(1,a);mesh.GetUVs(2,b);
        Require(a.Count==mesh.vertexCount && b.Count==mesh.vertexCount,"Missing fracture stream "+mesh.name);
        Require(a.All(p=>p.w>0 && p.w<=1 && float.IsFinite(p.sqrMagnitude)) &&
                b.All(p=>float.IsFinite(p.sqrMagnitude)),"Invalid fracture stream "+mesh.name);
        var t=mesh.triangles;
        for(int i=0;i<t.Length;i+=3)
            Require(a[t[i]].Equals(a[t[i+1]]) && a[t[i]].Equals(a[t[i+2]]) &&
                b[t[i]].Equals(b[t[i+1]]) && b[t[i]].Equals(b[t[i+2]]),"Split fracture triangle "+mesh.name);
    }
    public static void Run(string resources){
        int count=0,plants=0,upgrades=0,crowds=0;
        var plantCosts=new Dictionary<string,long>();
        var bounds=new Dictionary<string,Bounds>();
        var paths=Directory.GetFiles(resources,"*.han3d",SearchOption.AllDirectories).OrderBy(p=>p).ToArray();
        foreach(string path in paths){
            var ctx=new AssetImportContext {assetPath=path};
            new HanModelImporter().OnImportAsset(ctx);
            var model=(HanModelAsset)ctx.Main;
            Geometry(model.Geometry);
            Require(model.Joints.Length==model.Geometry.bindposes.Length,"Bind pose mismatch "+model.name);
            if(path.Contains("HanVegetation")){
                plants++;
                Require(model.Find("Wind")!=null && model.Ruins==null && model.Crowd==null,"Bad plant import "+model.name);
                int cut=model.name.LastIndexOf("_L",StringComparison.Ordinal);
                string family=model.name.Substring(0,cut);
                long cost=model.Geometry.triangles.Length;
                Require(!plantCosts.TryGetValue(family,out long previous) || cost<=previous,"Plant LOD got more expensive "+model.name);
                plantCosts[family]=cost;
                continue;
            }
            count++;
            bounds.Add(model.name,model.Geometry.bounds);
            if(model.Ruins!=null){
                Require(model.Find("Build")!=null,"Lost construction clip "+model.name);
                Geometry(model.Ruins);Fracture(model.Geometry);
                var basis=model.Geometry.bounds;
                float radius=MathF.Max(basis.extents.x,basis.extents.z)+.001f;
                foreach(var extra in new[]{model.Upgrade2,model.Upgrade3}){
                    if(extra==null)continue;
                    upgrades++;Geometry(extra);Fracture(extra);
                    var offset=extra.bounds.center-basis.center;
                    Require(MathF.Abs(offset.x)+extra.bounds.extents.x<=radius &&
                        MathF.Abs(offset.z)+extra.bounds.extents.z<=radius,"Upgrade outside footprint "+model.name);
                }
                if(model.Upgrade2!=null)Require(model.Upgrade3.vertexCount>model.Upgrade2.vertexCount,"Upgrade lost progression "+model.name);
            }else{
                crowds++;
                Require(model.Crowd!=null && model.Crowd.triangles.Length<model.Geometry.triangles.Length,"Invalid crowd LOD "+model.name);
                Geometry(model.Crowd);
            }
        }
        Require(count==94 && plants==90 && upgrades==48 && crowds==66,"Resource counts changed");
        Require(bounds["base"].size.y>bounds["house"].size.y*1.7f,"Main hall and housing lost height hierarchy");
        Console.WriteLine($"PASS {count} actors/buildings, {plants} plant LODs, {upgrades} upgrades, {crowds} crowd LODs; production import and fracture geometry");
    }
}
