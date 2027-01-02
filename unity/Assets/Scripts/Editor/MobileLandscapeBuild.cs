using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Zhulu.Editor
{
    // The project generates its scene and player settings on a fresh checkout.
    // Apply the same policy to a direct Build Player as to the generated scene.
    public sealed class MobileLandscapeBuild : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            BuildTarget target = report.summary.platform;
            if (target == BuildTarget.Android || target == BuildTarget.iOS)
                Apply(target);
        }

        internal static void Apply(BuildTarget target)
        {
            // Enable both valid directions before clearing any previous ones.
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            // Background art and terrain can fill the window. ScreenLayout keeps
            // controls within reported insets even when the system bars reappear.
            PlayerSettings.SplashScreen.backgroundColor = new UnityEngine.Color32(13,96,101,255);
            PlayerSettings.runInBackground = false;
            if (target != BuildTarget.Android) return;
            // GameActivity can leave the Java UI thread waiting in
            // terminateNativeCode during window recreation and explicit quit.
            // Keep a single launcher and let UnityPlayerActivity own teardown.
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;
            PlayerSettings.Android.forceInternetPermission = true;
        }
    }
}
