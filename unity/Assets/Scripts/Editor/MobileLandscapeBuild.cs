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
                Apply();
        }

        internal static void Apply()
        {
            // Enable both valid directions before clearing any previous ones.
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.Android.forceInternetPermission = true;
        }
    }
}
