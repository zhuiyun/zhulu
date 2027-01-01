using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zhulu.Editor
{
    // The Android editor image does not include the macOS platform extension.
    // Select the native Mac target at build time, including Linux cross-builds.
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
#if UNITY_STANDALONE_OSX
            UnityEditor.OSXStandalone.UserBuildSettings.architecture=OSArchitecture.ARM64;
#endif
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
#if UNITY_STANDALONE_OSX
            if(UnityEditor.OSXStandalone.UserBuildSettings.architecture!=OSArchitecture.ARM64)
                throw new InvalidOperationException("逐鹿的 macOS 应用仅支持 Apple 芯片，请使用 ARM64 构建");
#else
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.StandaloneOSX)
                throw new InvalidOperationException("请先切换至 macOS 构建目标");
#endif
            if(PlayerSettings.GetScriptingBackend(platform)!=ScriptingImplementation.Mono2x ||
                !PlayerSettings.resizableWindow || !PlayerSettings.macRetinaSupport)
                throw new InvalidOperationException("请先用逐鹿菜单生成 macOS 场景和窗口配置");
        }
    }
}
