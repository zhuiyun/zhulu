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
        internal static int Target(bool focused,bool liveWorld,bool dragging,bool saver)
        {
            if (!focused) return 10;
            if (liveWorld || dragging) return saver ? 20 : 30;
            return saver ? 10 : 15;
        }

        internal static bool ExpireAtlas(bool visible,double lastView,double now) =>
            !visible && now-lastView>=20;
    }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
    public sealed partial class RealmBootstrap
    {
        private int _previousRate, _currentRate;
        private double _interactiveUntil, _lastWorldView;
        private bool _powerActive;

        partial void BeginMobilePower()
        {
            _previousRate=_currentRate=Application.targetFrameRate;
            _powerActive=true;
            Application.lowMemory+=TrimAtlas;
            UpdateMobilePower(false);
        }

        private void TrimAtlas()
        {
            ClearWorldCards(true);
            if (_worldView!=null && _page!=Page.World) ReleaseWorldView();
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

        partial void UpdateMobilePower(bool worldRunning)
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
            if (focused && TouchingScreen()) _interactiveUntil=now+1.25;
            int target=MobilePowerPolicy.Target(focused,worldRunning && !Paused,
                now<_interactiveUntil || (world && !Paused && _realm.Pawns.Exists(p=>p.Arrives>_realm.Time)),_detail==1);
            if (_currentRate==target) return;
            Application.targetFrameRate=_currentRate=target;
        }

        partial void EndMobilePower()
        {
            if (!_powerActive) return;
            Application.lowMemory-=TrimAtlas;
            Application.targetFrameRate=_previousRate;
            _powerActive=false;
        }
    }
#endif
}
