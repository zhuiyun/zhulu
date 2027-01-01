# Run the exact mobile scheduling code against a controllable clock and camera.
# This verifies frame targets and lifetimes. It cannot measure electrical power.
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../Assets'
$code=Get-Content "$root/Scripts/Presentation/Bootstrap/MobilePower.cs" -Raw
$driver=@'
namespace UnityEngine {
    public static class Application {
        public static bool isFocused=true;
        public static bool surfaceReleased;
        static int frameRate=-1;
        public static int targetFrameRate {
            get=>frameRate;
            set {
                if(surfaceReleased)throw new System.Exception("frame pacing after Android surface teardown");
                frameRate=value;
            }
        }
        public static event System.Action lowMemory;
        public static void Trim() => lowMemory?.Invoke();
    }
    public static class Time { public static double realtimeSinceStartupAsDouble; }
    public static class Input { public static int touchCount; public static bool GetMouseButton(int button)=>false; }
    public enum CameraClearFlags { Skybox, SolidColor }
    public class Camera { public int cullingMask=107; public CameraClearFlags clearFlags=CameraClearFlags.Skybox; }
    public class Rig {
        public Camera eye=new Camera();
        public bool enabled=true;
        public T GetComponent<T>() where T:class => eye as T;
    }
}
namespace Zhulu.Presentation {
    public sealed partial class RealmBootstrap {
        enum Page { Home, World, Pause }
        partial void BeginMobilePower();
        partial void UpdateMobilePower(bool worldRunning);
        partial void EndMobilePower();
        Page _page=Page.Home;
        Rig CameraController=new Rig();
        bool _background, Paused;
        int _detail=2;
        object _worldView;
        class Pawn { public long Arrives; }
        class Realm { public bool AllAI; public long Time=0; public System.Collections.Generic.List<Pawn> Pawns=new(); }
        Realm _realm=new Realm();
        void ClearWorldCards(bool force) {}
        void ReleaseWorldView()=>_worldView=null;
        static void Check(bool ok, string why) { if(!ok) throw new System.Exception(why); }
        public static void RunTest() {
            var app=new RealmBootstrap();
            var cam=app.CameraController.eye;
            app.BeginMobilePower();
            Check(Application.targetFrameRate==15,"menu should not draw the field");
            app._page=Page.World;
            app._worldView=new object();
            Input.touchCount=1;
            app.UpdateMobilePower(false);
            Check(Application.targetFrameRate==30,"gesture");
            Input.touchCount=0;
            Time.realtimeSinceStartupAsDouble=2;
            app.UpdateMobilePower(false);
            Check(Application.targetFrameRate==15,"map idle");
            app._realm.Pawns.Add(new Pawn {Arrives=10});
            app.UpdateMobilePower(false);
            Check(Application.targetFrameRate==30,"moving units must animate smoothly");
            app._realm.Pawns.Clear();
            app._page=Page.Pause;
            Time.realtimeSinceStartupAsDouble=6;
            app.UpdateMobilePower(false);
            Check(app._worldView!=null,"short pause lost tiles");
            Time.realtimeSinceStartupAsDouble=22;
            app.UpdateMobilePower(false);
            Check(app._worldView==null,"long pause retained tiles");
            app._realm.AllAI=true;
            app._worldView=new object();
            Time.realtimeSinceStartupAsDouble=60;
            app.UpdateMobilePower(false);
            Check(app._worldView!=null && Application.targetFrameRate==15,"paused map disappeared or kept animating");
            app._realm.AllAI=false;
            app._page=Page.World;
            app.UpdateMobilePower(true);
            Check(Application.targetFrameRate==30,"world resume");
            app._detail=1;
            app.UpdateMobilePower(true);
            Check(Application.targetFrameRate==20,"power saving");
            app.Paused=true;
            app.UpdateMobilePower(true);
            Check(Application.targetFrameRate==10,"power saving idle");
            app.Paused=false;
            app._background=true;
            app.UpdateMobilePower(false);
            Check(Application.targetFrameRate==10,"background");
            app._worldView=new object();
            Application.Trim();
            Check(app._worldView==null,"memory pressure");
            Application.surfaceReleased=true;
            app.EndMobilePower();
            app.EndMobilePower();
            app._background=false;
            app.UpdateMobilePower(true);
            app._worldView=new object();
            Application.Trim();
            Check(app._worldView!=null && Application.targetFrameRate==10,"inactive lifecycle");
            Application.surfaceReleased=false;
            var reopened=new RealmBootstrap();
            reopened.BeginMobilePower();
            Check(Application.targetFrameRate==15,"reopened scene retained background rate");
            reopened._page=Page.World;
            reopened.UpdateMobilePower(true);
            Check(Application.targetFrameRate==30,"reopened world");
            Application.surfaceReleased=true;
            reopened.EndMobilePower();
        }
    }
}
'@
Add-Type -TypeDefinition ("#define UNITY_ANDROID" + [Environment]::NewLine + $code + [Environment]::NewLine + $driver)
[Zhulu.Presentation.RealmBootstrap]::RunTest()

# Keep full-resolution assets out of the main scene. Verify each packet rather
# than measuring just the aggregate size of the installed resources.
$folder=Join-Path $root 'Resources/ZhuluWorld'
foreach($key in 'Terrain','Models'){
    if(Get-ChildItem -Path "$folder/$key*.bytes"){throw "Found retired monolithic $key data"}
}
$cases=@{ 'Tile'=@(80,'ZWT2'); 'Overview'=@(5,'ZWO2'); 'Model_'=@(68,'ZWM2') }
foreach($prefix in $cases.Keys) {
    $files=@(Get-ChildItem -Path "$folder/Stream/$prefix*.bytes")
    if($files.Count -ne $cases[$prefix][0]) {throw "Missing $prefix packets"}
    foreach($item in $files) {
        if($item.Length -gt 131072){throw "Packet exceeds 128 KiB $item"}
        $source=$item.OpenRead()
        $gzip=[IO.Compression.GZipStream]::new($source,[IO.Compression.CompressionMode]::Decompress)
        try {
            $reader=[IO.BinaryReader]::new($gzip)
            $magic=[Text.Encoding]::ASCII.GetString($reader.ReadBytes(4))
            if($magic -ne $cases[$prefix][1]){throw "Invalid signature on $item"}
            $gzip.CopyTo([IO.Stream]::Null)
        } finally { $gzip.Dispose(); $source.Dispose() }
    }
}
Write-Host 'PASS mobile frame policy, Android shutdown and relaunch, atlas expiry, 153 stream packets and size limits'
