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
    static void CheckActorSkin(HanModelAsset actor, Mesh mesh){
        var weights=mesh.boneWeights;
        Require(weights.Length==mesh.vertexCount && actor.BlendedSkin,"Missing weighted rig "+actor.name);
        int blended=0;
        foreach(var w in weights){
            Require(w.boneIndex0>=0 && w.boneIndex0<actor.Joints.Length &&
                    w.weight0>=w.weight1 && w.weight1>=0 && Math.Abs(w.weight0+w.weight1-1)<.00001f,
                    "Invalid skin on "+mesh.name);
            if(w.weight1==0)continue;
            Require(w.boneIndex1>=0 && w.boneIndex1<actor.Joints.Length && w.boneIndex1!=w.boneIndex0,
                    "Invalid sleeve or leg joint "+mesh.name);
            blended++;
        }
        Require(blended>40,"No joint blending on "+mesh.name);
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
    static void CheckMotion(HanModelAsset model){
        bool horse=model.Find("Trot")!=null;
        bool vehicle=model.Find("Move")!=null;
        bool field=model.name!="C_farmer" && model.name!="K_scout";
        if(field){
            var strike=model.Find("FieldStrike");
            Require(strike!=null && strike.Tracks.Length>0 && strike.Duration>=1.5f,"Missing contact clip "+model.name);
            foreach(var track in strike.Tracks){
                Require(track.Keys.Length==61,"Combat cadence "+model.name);
                foreach(var v in track.Keys){
                    float d=v.x*v.x+v.y*v.y+v.z*v.z;
                    Require(float.IsFinite(d+v.w),"Invalid combat pose "+model.name);
                    if(track.Kind==HanModelAsset.Channel.Rotation)
                        Require(Math.Abs(d+v.w*v.w-1)<.001f,"Non-unit quaternion "+model.name);
                    if(track.Kind==HanModelAsset.Channel.Scale)
                        Require(v.x>0 && v.y>0 && v.z>0,"Singular equipment scale "+model.name);
                }
            }
        }
        if(vehicle){
            Require(model.Find("Action")!=null,"Missing siege action "+model.name);
            return;
        }
        var soles=model.Soles;
        Require(soles.Length==(horse?4:2),"Incorrect sole count "+model.name);
        var mesh=model.Geometry;
        var support=soles.Select(s=>Enumerable.Range(0,mesh.vertexCount)
            .Where(i=>mesh.boneWeights[i].boneIndex0==s.Bone)
            .Select(i=>mesh.bindposes[s.Bone].MultiplyPoint3x4(mesh.vertices[i])).ToArray()).ToArray();
        var clips=new List<string>{"Idle","Rest",horse?"Trot":"Walk",horse?"Gallop":"Run",horse?"RideAttack":"Attack"};
        if(model.name=="C_farmer")clips.AddRange(new[]{"HoeHarvest","Build","Gather"});
        if(field)clips.Add("FieldStrike");
        if(model.name=="K_bow")clips.Add("DrawAndLoose");
        if(model.name=="K_pike")clips.Add("LungeThrust");
        float error=0;
        foreach(string name in clips){
            var clip=model.Find(name);
            Require(clip!=null && clip.Duration>0,model.name+" missing "+name);
            var pose=new System.Numerics.Matrix4x4[model.Joints.Length];
            for(int frame=0;frame<=120;frame++){
                for(int i=0;i<pose.Length;i++){
                    var offset=model.Joints[i].Offset;
                    var pos=new System.Numerics.Vector3(offset.x,offset.y,offset.z);
                    var rot=System.Numerics.Quaternion.Identity;
                    var scale=System.Numerics.Vector3.One;
                    foreach(var track in clip.Tracks){
                        if(track.Bone!=i)continue;
                        float f=frame*(track.Keys.Length-1)/120f;
                        int k=(int)f;
                        var a=track.Keys[k];var b=track.Keys[Math.Min(k+1,track.Keys.Length-1)];
                        if(track.Kind==HanModelAsset.Channel.Rotation)
                            rot=System.Numerics.Quaternion.Slerp(new(a.x,a.y,a.z,a.w),new(b.x,b.y,b.z,b.w),f-k);
                        else{
                            var v=System.Numerics.Vector3.Lerp(new(a.x,a.y,a.z),new(b.x,b.y,b.z),f-k);
                            if(track.Kind==HanModelAsset.Channel.Position)pos=v;else scale=v;
                        }
                    }
                    pose[i]=System.Numerics.Matrix4x4.CreateScale(scale)*System.Numerics.Matrix4x4.CreateFromQuaternion(rot)*
                        System.Numerics.Matrix4x4.CreateTranslation(pos);
                    int parent=model.Joints[i].Parent;
                    if(parent>=0)pose[i]*=pose[parent];
                    Require(float.IsFinite(pose[i].M42),model.name+" invalid pose "+name);
                }
                float min=float.MaxValue, estimate=float.MaxValue;
                for(int j=0;j<soles.Length;j++){
                    var m=pose[soles[j].Bone];
                    float Y(Vector3 p)=>p.x*m.M12+p.y*m.M22+p.z*m.M32+m.M42;
                    foreach(var point in support[j])min=Math.Min(min,Y(point));
                    foreach(var point in soles[j].Points)estimate=Math.Min(estimate,Y(point));
                }
                error=Math.Max(error,Math.Abs(estimate-min));
            }
        }
        Console.WriteLine($"{model.name} frames={clips.Count*121} max sole error={error:F6} faces={mesh.triangles.Length/3}");
        Require(error<.005f,"Foot contact error "+model.name);
    }
    public static void Run(string resources){
        int count=0,plants=0,upgrades=0,crowds=0;
        var actors=new HashSet<string>{ "K_guard","K_pike","K_bow","K_cavalry","K_breaker",
            "K_medic","C_farmer","K_scout","K_builder","K_palace" };
        int roles=actors.Count;
        var plantCosts=new Dictionary<string,long>();
        var bounds=new Dictionary<string,Bounds>();
        var paths=Directory.GetFiles(resources,"*.han3d",SearchOption.AllDirectories).OrderBy(p=>p).ToArray();
        foreach(string path in paths){
            var ctx=new AssetImportContext {assetPath=path};
            new HanModelImporter().OnImportAsset(ctx);
            var model=(HanModelAsset)ctx.Main;
            Geometry(model.Geometry);
            if(model.name is "C_farmer" or "K_guard" or "K_scout" or "K_pike" or "K_bow" or "K_cavalry" or "K_medic" or "K_breaker")
                CheckMotion(model);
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
                bool required=HanBuildingUpgrades.NeedsOverlay(model.name);
                Require((model.Upgrade2!=null)==required && (model.Upgrade3!=null)==required,
                    "Unexpected upgrade meshes for "+model.name);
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
                Require(actors.Remove(model.name),"Unexpected actor "+model.name);
                crowds++;
                Require(model.Crowd!=null && model.Crowd.triangles.Length<model.Geometry.triangles.Length,"Invalid crowd LOD "+model.name);
                Geometry(model.Crowd);
                CheckActorSkin(model,model.Geometry);
                CheckActorSkin(model,model.Crowd);
            }
        }
        Require(actors.Count==0,"Missing actors "+string.Join(", ",actors));
        Require(count==28+roles && plants==90 && upgrades==48 && crowds==roles,
            $"Resource counts changed: {count} entries, {plants} plants, {upgrades} upgrades, {crowds} actors");
        Require(bounds["base"].size.y>bounds["house"].size.y*1.7f,"Main hall and housing lost height hierarchy");
        Console.WriteLine($"PASS {count} actors/buildings, {plants} plant LODs, {upgrades} upgrades, {crowds} crowd LODs; production import and fracture geometry");
    }
}
