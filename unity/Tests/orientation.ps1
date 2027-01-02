# Desktop C# branch checks only. These stand-ins do not emulate a device or the Unity build pipeline.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot '../Assets/Scripts'
$builder = Get-Content -LiteralPath (Join-Path $dir 'Editor/MobileLandscapeBuild.cs') -Raw
$entry = Get-Content -LiteralPath (Join-Path $dir 'Editor/ZhuluArtSetupMenu.cs') -Raw
$startup = Get-Content -LiteralPath (Join-Path $dir 'Presentation/Bootstrap/MobileLandscape.cs') -Raw
$legacy = Join-Path $PSScriptRoot '../../android/AndroidManifest.xml'
$standalone=Get-Content -LiteralPath (Join-Path $dir 'Editor/MacPlayerSettings.cs') -Raw
foreach ($required in 'UserBuildSettings.architecture=OSArchitecture.ARM64','UserBuildSettings.architecture!=OSArchitecture.ARM64','GraphicsDeviceType.Metal','ScriptingImplementation.Mono2x',
                       'macRetinaSupport=true','resizableWindow=true','fullScreenMode=FullScreenMode.Windowed',
                       'PlayerSettings.runInBackground=true','BuildTarget.StandaloneOSX') {
    if (!$standalone.Contains($required)) { throw "Mac player setting missing: $required" }
}
$previousVersion = 7
if (Test-Path -LiteralPath $legacy) {
    [xml]$manifest = Get-Content -LiteralPath $legacy -Raw
    $previousVersion = [int]$manifest.manifest.GetAttribute('versionCode','http://schemas.android.com/apk/res/android')
}
if ($entry -notmatch 'PlayerSettings\.Android\.bundleVersionCode\s*=\s*(\d+)\s*;' -or
    [int]$Matches[1] -le $previousVersion) {
    throw "Unity versionCode must be greater than the previous Android build ($previousVersion)"
}
if ($entry -notmatch 'void BuildAndroidCI\(\)\s*=>\s*BuildCampaign\(BuildTarget.Android\)' -or
    $entry -notmatch 'MobileModelTextures.Prepare\(\);\s*CreateCampaignScene\(\);\s*MobileModelTextures.Validate\(\)' -or
    $entry -notmatch 'if\(target==BuildTarget.Android \|\| target==BuildTarget.iOS\) MobileLandscapeBuild.Apply\(target\)') {
    throw 'Scene or CI build no longer uses the landscape policy'
}
$harness = @'
using System;
using System.Reflection;
namespace UnityEditor {
    public enum BuildTarget { StandaloneWindows64, Android, iOS }
    public enum UIOrientation { Portrait, AutoRotation }
    [Flags] public enum AndroidApplicationEntry { Activity=1, GameActivity=2 }
    public static class PlayerSettings {
        public static class SplashScreen { public static UnityEngine.Color32 backgroundColor; }
        public static class Android {
            public static AndroidApplicationEntry applicationEntry = AndroidApplicationEntry.GameActivity;
            public static bool forceInternetPermission, startInFullscreen, renderOutsideSafeArea;
        }
        public static bool runInBackground;
        public static bool allowedAutorotateToLandscapeLeft, allowedAutorotateToLandscapeRight;
        public static bool allowedAutorotateToPortrait = true, allowedAutorotateToPortraitUpsideDown = true;
        public static UIOrientation defaultInterfaceOrientation;
    }
}
namespace UnityEditor.Build {
    public interface IPreprocessBuildWithReport {
        int callbackOrder {get;}
        void OnPreprocessBuild(Reporting.BuildReport report);
    }
}
namespace UnityEditor.Build.Reporting {
    public class Summary {public BuildTarget platform;}
    public class BuildReport {public Summary summary = new Summary();}
}
namespace UnityEngine {
    public struct Color32 { public Color32(byte r,byte g,byte b,byte a) {} }
    public enum ScreenOrientation { Portrait, AutoRotation }
    public enum RuntimeInitializeLoadType { BeforeSceneLoad }
    public class RuntimeInitializeOnLoadMethodAttribute : Attribute {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) {}
    }
    public static class Screen {
        public static bool autorotateToLandscapeLeft, autorotateToLandscapeRight;
        public static bool autorotateToPortrait = true, autorotateToPortraitUpsideDown = true;
        public static ScreenOrientation orientation;
    }
}
'@
foreach ($config in @('Android','iOS','Editor','Desktop')) {
    $symbols = switch ($config) {
        'Android' {"#define UNITY_ANDROID"}
        'iOS'     {"#define UNITY_IOS"}
        'Editor'  {"#define UNITY_ANDROID`n#define UNITY_EDITOR"}
        'Desktop' {''}
    }
    $source = @"
$symbols
namespace Probe$config {
    $harness
    namespace BuildCheck {
        $builder
    }
    namespace StartupCheck {
        $startup
    }
}
"@
    $types = Add-Type -TypeDefinition $source -PassThru
    $hook = $types | Where-Object Name -eq 'MobileLandscapeBuild'
    $settings = $types | Where-Object Name -eq 'PlayerSettings'
    $android = $types | Where-Object Name -eq 'Android'
    $reportType = $types | Where-Object Name -eq 'BuildReport'
    $report = [Activator]::CreateInstance($reportType)
    $mobile = $config -in @('Android','iOS')
    if ($mobile) { $report.summary.platform=$config }
    ([Activator]::CreateInstance($hook)).OnPreprocessBuild($report)
    if ($settings::allowedAutorotateToLandscapeLeft -ne $mobile -or $settings::allowedAutorotateToLandscapeRight -ne $mobile -or
        $settings::allowedAutorotateToPortrait -eq $mobile -or $settings::allowedAutorotateToPortraitUpsideDown -eq $mobile -or
        ($settings::defaultInterfaceOrientation -eq 'AutoRotation') -ne $mobile) {throw "Build flags $config"}
    $androidBuild = $config -eq 'Android'
    if ($android::startInFullscreen -ne $androidBuild -or $android::renderOutsideSafeArea -ne $androidBuild -or
        $android::forceInternetPermission -ne $androidBuild) {throw "Android flags $config"}
    $expected = if ($androidBuild) { 'Activity' } else { 'GameActivity' }
    if ($android::applicationEntry.ToString() -ne $expected) { throw "Unexpected launcher for $config" }
    $boot = $types | Where-Object Name -eq 'MobileLandscape'
    if ([bool]$boot -ne $mobile) {throw "Startup compile guard $config"}
    if ($mobile) {
        $method = $boot.GetMethod('Apply',[Reflection.BindingFlags]'NonPublic,Static')
        if ($method.GetCustomAttributes($false).Count -eq 0) {throw 'Missing startup callback'}
        $method.Invoke($null,$null)
        $screen = $types | Where-Object Name -eq 'Screen'
        if (!$screen::autorotateToLandscapeLeft -or !$screen::autorotateToLandscapeRight -or $screen::autorotateToPortrait -or
            $screen::autorotateToPortraitUpsideDown -or $screen::orientation -ne 'AutoRotation') {throw "Runtime flags $config"}
    }
    "PASS $config (C# stand-ins) mobile policy active=$mobile"
}
