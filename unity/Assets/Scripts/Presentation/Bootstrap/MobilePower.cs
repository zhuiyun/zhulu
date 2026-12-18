#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
#endif

namespace Zhulu.Presentation
{
    internal static class MobilePowerPolicy
    {
        // Frame-rate targets, not estimates of power consumption. Simulations
        // advance from elapsed time even at the lowest rendering frequency.
        internal static int Target(bool focused,bool liveBattle,bool dragging,bool saver)
        {
            if (!focused) return 10;
            if (liveBattle || dragging) return saver ? 20 : 30;
            return saver ? 10 : 15;
        }

        internal static bool ExpireAtlas(bool visible,double lastView,double now) =>
            !visible && now-lastView>=20;
    }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    public sealed partial class BattleBootstrap
    {
        private int _previousRate, _currentRate;
        private double _interactiveUntil, _lastWorldView;
        private Camera _fieldCamera;
        private int _fieldMask;
        private bool _rigWasEnabled, _cameraHidden, _powerActive;
        private CameraClearFlags _clearFlags;

        partial void BeginMobilePower()
        {
            _previousRate=_currentRate=Application.targetFrameRate;
            _powerActive=true;
            if (CameraController!=null)
            {
                _fieldCamera=CameraController.GetComponent<Camera>();
                _rigWasEnabled=CameraController.enabled;
                if (_fieldCamera!=null)
                {
                    _fieldMask=_fieldCamera.cullingMask;
                    _clearFlags=_fieldCamera.clearFlags;
                }
            }
            Application.lowMemory+=TrimAtlas;
            UpdateMobilePower(false);
        }

        private void TrimAtlas()
        {
            ClearWorldCards(true);
            if (_worldView!=null) ReleaseWorldView();
        }

        private static bool TouchingScreen()
        {
#if ENABLE_INPUT_SYSTEM
            return Touchscreen.current?.primaryTouch.press.isPressed==true ||
                   Mouse.current?.leftButton.isPressed==true;
#else
            return Input.touchCount!=0 || Input.GetMouseButton(0);
#endif
        }

        private void ShowFieldCamera(bool visible)
        {
            bool hide=!visible;
            if (_fieldCamera==null || _cameraHidden==hide) return;
            _cameraHidden=hide;
            // Keep a display camera for IMGUI, but skip battlefield culling, sky
            // and shadow casters. The atlas owns its separate render texture.
            _fieldCamera.cullingMask=visible ? _fieldMask : 0;
            _fieldCamera.clearFlags=visible ? _clearFlags : CameraClearFlags.SolidColor;
            if (CameraController!=null) CameraController.enabled=visible && _rigWasEnabled;
        }

        partial void UpdateMobilePower(bool battleVisible)
        {
            if (!_powerActive) return;
            double now=Time.realtimeSinceStartupAsDouble;
            bool focused=!_background && Application.isFocused;
            bool world=_page==Page.World && focused;
            // The spectator pause card still displays the camera's last frame.
            // Keep the idle frame visible, but do not request gameplay frame rates.
            if (world || (focused && _page==Page.Pause && _realm?.AllAI==true)) _lastWorldView=now;
            else if (_worldView!=null && MobilePowerPolicy.ExpireAtlas(world,_lastWorldView,now))
                TrimAtlas();
            ShowFieldCamera(battleVisible && !_background);
            if (focused && TouchingScreen()) _interactiveUntil=now+1.25;
            int target=MobilePowerPolicy.Target(focused,battleVisible && !Paused,
                now<_interactiveUntil || (world && !Paused && _realm.Pawns.Exists(p=>p.Arrives>_realm.Time)),_detail==1);
            if (_currentRate==target) return;
            Application.targetFrameRate=_currentRate=target;
        }

        partial void EndMobilePower()
        {
            if (!_powerActive) return;
            Application.lowMemory-=TrimAtlas;
            ShowFieldCamera(true);
            Application.targetFrameRate=_previousRate;
            _powerActive=false;
        }
    }
#endif
}
