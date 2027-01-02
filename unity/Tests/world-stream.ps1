using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# Exercise the shipped ZCM1 packets and the actual scheduling and LOD methods.
# Replace only Unity's mesh upload and engine objects for this CPU-only test.
$ErrorActionPreference='Stop'
$assets=Join-Path $PSScriptRoot '../Assets'
$code=Join-Path $assets 'Scripts/Presentation/Visuals'
$members=foreach($file in 'CampaignArt','WorldArt') {
    $tree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$code/$file.cs"))
    $art=$tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'WorldArt' }
    foreach($node in $art.Members) {
        if($node -is [FieldDeclarationSyntax]) {
            $name=$node.Declaration.Variables[0].Identifier.ValueText
            if($name -in @('_campaignMeshes','_lowKeys','_silhouettes','_buildingSource','_nextBuilding','_loadedPacks','_campaignBounds','_wanted','_missing','_queue','Folder','_avenueSource','TileCount','_low','HeightUnit')) { $node.ToString() }
        } elseif($node -is [BaseTypeDeclarationSyntax] -and $node.Identifier.ValueText -in @('Vertex','Prototype','Job')) {
            $node.ToString()
        } elseif($node -is [MethodDeclarationSyntax] -and $node.Identifier.ValueText -in @('Open','ReadName','BackdropHeight','DecodeModels','CampaignMesh','UploadModels','UploadBuilding','BuildingMesh','Enqueue','ReleaseCampaignModels')) {
            $node.ToString()
        }
    }
}
$probe=@'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.IO.Compression;
using System.Text;
public class WorldArt {
    record struct Vector3(float x,float y,float z) { public static Vector3 zero=>default; }
    record struct Color32(byte r,byte g,byte b,byte a);
    struct Bounds {
        public Vector3 size,min,max;
        public Bounds(Vector3 span){size=span;min=max=default;}
        public Bounds(Vector3 center,Vector3 span){size=span;min=max=center;}
        public void Encapsulate(Vector3 v) {
            min=new(Math.Min(min.x,v.x),Math.Min(min.y,v.y),Math.Min(min.z,v.z));
            max=new(Math.Max(max.x,v.x),Math.Max(max.y,v.y),Math.Max(max.z,v.z));
            size=new(max.x-min.x,max.y-min.y,max.z-min.z);
        }
    }
    bool _sceneryValid;
    object _sceneryLand;
    class Mesh { public string name; public Bounds bounds; public bool destroyed; }
    class Avenue {public Avenue gameObject=>this; public void SetActive(bool active) {} }
    class Object {public static void Destroy(object m){ if(m is Mesh mesh) mesh.destroyed=true; }}
    class Debug {public static void LogWarning(string message)=>throw new Exception(message);}
    class Mathf {
        public static float Max(float a,float b)=>Math.Max(a,b);
        public static int Min(int a,int b)=>Math.Min(a,b);
        public static float Clamp(float n,float a,float b)=>Math.Clamp(n,a,b);
    }
    const float Step=5;
    Avenue _avenue;
    bool _avenueFitted;
    float _scale;
    static Mesh Upload(Prototype item,bool readable) {
        float x=float.PositiveInfinity,y=x,z=x,w=-x,h=-x,d=-x;
        foreach(var v in item.Vertices) {
            var p=v.Position;
            x=Math.Min(x,p.x);y=Math.Min(y,p.y);z=Math.Min(z,p.z);
            w=Math.Max(w,p.x);h=Math.Max(h,p.y);d=Math.Max(d,p.z);
        }
        return new Mesh {name=item.Key,bounds=new Bounds(new Vector3(w-x,h-y,d-z))};
    }
    /* source */
    void Frame(float zoom) {
        _scale=zoom;_wanted.Clear();_queue.Clear();_nextBuilding=null;
    }
    void Check(string path) {
        Prototype[] Pack(string id)=>DecodeModels(File.ReadAllBytes(Path.Combine(path,"CampaignModel_"+id+".bytes")));
        _low[0]=-512;_low[1]=256;_low[61]=512;_low[62]=1024;
        if(BackdropHeight(0,0)!=0 || BackdropHeight(10,10)!=.75f ||
           BackdropHeight(20,20)!=1.5f || BackdropHeight(30,30)!=2.75f ||
           BackdropHeight(2400,1600)!=0) throw new Exception("backdrop diagonal, water or edge");
        var batch=Pack("base");
        var all=Array.FindAll(batch,p=>!p.Key.EndsWith("Close"));
        var close=Array.FindAll(batch,p=>p.Key.EndsWith("Close"));
        if(close.Length!=7) throw new Exception("missing close tiers");
        if(all.Length!=32) throw new Exception("incomplete building set");
        Frame(60);
        foreach(var p in all) if(BuildingMesh(p.Key,1)!=null) throw new Exception("cold mesh");
        if(_queue.Count!=1 || _queue[0].ModelId!="@Village") throw new Exception("compact first");
        UploadModels("@Village",Pack("Village"));
        Frame(60);
        foreach(var p in all) if(BuildingMesh(p.Key,1)?.name!=p.Key+"Far") throw new Exception("decoding gap "+p.Key);
        if(_queue.Count!=1 || _queue[0].ModelId!="@base") throw new Exception("detail queue");
        UploadModels("@base",batch);
        for(int i=0;i<all.Length;i++) {
            Frame(60);
            foreach(var p in all) {
                var mesh=BuildingMesh(p.Key,1);
                if(mesh==null || mesh.destroyed || !_campaignBounds.ContainsKey(mesh)) throw new Exception("missing "+p.Key);
            }
            if(_nextBuilding==null || !UploadBuilding() || _campaignMeshes.Count!=i+1) throw new Exception("upload budget");
        }
        // Start at maximum zoom, then request the seven ordinary meshes
        // while their close counterparts are still resident.
        foreach(var p in close) {
            string id=p.Key.Substring(0,p.Key.Length-5);
            Frame(60);
            if(BuildingMesh(id,1)!=_campaignMeshes[p.Key] || _nextBuilding!=null)
                throw new Exception("close upload "+id);
            var span=_silhouettes[id].bounds.size;
            float width=id=="base"?span.x:Math.Max(span.x,Math.Max(span.y,span.z));
            float threshold=id=="base"?116:72;
            Frame((threshold-.1f)/width);
            if(BuildingMesh(id,1)!=_silhouettes[id] || _nextBuilding?.Key!=id || !UploadBuilding())
                throw new Exception("standard fallback "+id);
            if(BuildingMesh(id,1)!=_campaignMeshes[id]) throw new Exception("standard "+id);
            Frame((threshold+.1f)/width);
            if(BuildingMesh(id,1)!=_campaignMeshes[p.Key]) throw new Exception("close "+id);
        }
        foreach(float zoom in new[]{9.62f,10.88f}) {
            Frame(zoom);
            if(BuildingMesh("base",.56f*.72f)!=_campaignMeshes["base"] ||
                BuildingMesh("Market",.58f)!=_campaignMeshes["Market"])
                throw new Exception("opening view reduced city detail");
        }
        Frame(16);
        if(BuildingMesh("base",.56f*.72f)!=_campaignMeshes["baseClose"])
            throw new Exception("command view must show the detailed palace");
        Frame(1.25f);
        foreach(var p in all) if(BuildingMesh(p.Key,.56f)?.name!=p.Key+"Far") throw new Exception("low gap "+p.Key);
        if(_queue.Count!=1 || _queue[0].ModelId!="@Distant") throw new Exception("distant queue");
        UploadModels("@Distant",Pack("Distant"));
        var low=_campaignMeshes["baseLow"];
        foreach(float zoom in new[]{1.25f,5.55f,5.57f,8f,10.73f,10.75f,60f,8f,5f,1.25f}) {
            Frame(zoom);
            foreach(var p in all) {
                var mesh=BuildingMesh(p.Key,.56f);
                var size=_silhouettes[p.Key].bounds.size;
                float pixels=zoom*.56f*(p.Key=="base"?size.x:Math.Max(size.x,Math.Max(size.y,size.z)));
                string tier=p.Key=="base" ? (pixels<58?"Low":pixels<68?"Far":"") :
                    (pixels<20?"Low":pixels<44?"Far":"");
                if(mesh?.name!=p.Key+tier || mesh.destroyed) throw new Exception("LOD "+p.Key+" at "+zoom);
            }
            if(_queue.Count!=0 || _nextBuilding!=null) throw new Exception("warm view reloaded");
        }
        var palace=_campaignMeshes["base"];
        var far=_silhouettes["base"];
        ReleaseCampaignModels(false);
        Frame(60);
        foreach(var p in all) {
            var mesh=BuildingMesh(p.Key,1);
            if(mesh?.name!=p.Key+"Far" || mesh.destroyed || !_campaignBounds.ContainsKey(mesh)) throw new Exception("overview gap");
        }
        if(!palace.destroyed || !low.destroyed || far.destroyed) throw new Exception("overview lifetime");
        // A previously shipped 32-entry packet must remain usable.
        UploadModels("@base",all);
        Frame(60);
        if(BuildingMesh("base",1)!=far || _nextBuilding?.Key!="base" || !UploadBuilding() ||
           BuildingMesh("base",1)!=_campaignMeshes["base"]) throw new Exception("legacy fallback");
        ReleaseCampaignModels(true);
        if(!far.destroyed || _silhouettes.Count!=0 || _campaignBounds.Count!=0) throw new Exception("leaked meshes");
    }
    public static void Run(string path)=>new WorldArt().Check(path);
}
'@
Add-Type -TypeDefinition $probe.Replace('/* source */',($members -join "`n")) -CompilerOptions '/nowarn:0649,0414'
[WorldArt]::Run("$assets/Resources/ZhuluWorld/Stream")
Write-Host 'PASS backdrop heights, 32 building sets across three tiers and 7 additional close meshes, cold load, incremental uploads, 320 zoom checks, overview return and disposal'
