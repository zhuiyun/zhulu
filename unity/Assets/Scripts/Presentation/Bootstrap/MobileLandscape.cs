#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using UnityEngine;

namespace Zhulu.Presentation
{
    internal static class MobileLandscape
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.orientation = ScreenOrientation.AutoRotation;
        }
    }
}
#endif
