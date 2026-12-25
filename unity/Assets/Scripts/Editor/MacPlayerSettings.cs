using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zhulu.Editor
{
    // One player with native slices for Intel and Apple silicon. Keep the
    // standalone backend and texture choices out of the Android build.
    public sealed class MacPlayerSettings : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if(report.summary.platform==BuildTarget.StandaloneOSX)
                Validate();
        }

        internal static void Apply()
        {
            var platform=NamedBuildTarget.Standalone;
            PlayerSettings.SetApplicationIdentifier(platform,"com.zhuiyun.zhulu");
            PlayerSettings.SetScriptingBackend(platform,ScriptingImplementation.Mono2x);
            PlayerSettings.SetArchitecture(platform,2); // Universal
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneOSX,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneOSX,new[]{GraphicsDeviceType.Metal});
            PlayerSettings.defaultIsNativeResolution=false;
            PlayerSettings.fullScreenMode=FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth=1280;
            PlayerSettings.defaultScreenHeight=720;
            PlayerSettings.resizableWindow=true;
            PlayerSettings.allowFullscreenSwitch=true;
            PlayerSettings.macRetinaSupport=true;
            // Keep a LAN host's authoritative clock alive across app switches.
            PlayerSettings.runInBackground=true;
            Validate();
        }

        static void Validate()
        {
            var platform=NamedBuildTarget.Standalone;
            if(PlayerSettings.GetArchitecture(platform)!=2 ||
                PlayerSettings.GetScriptingBackend(platform)!=ScriptingImplementation.Mono2x ||
                !PlayerSettings.resizableWindow || !PlayerSettings.macRetinaSupport)
                throw new InvalidOperationException("请先用逐鹿菜单生成 macOS 通用版场景和窗口配置");
        }
    }
}
