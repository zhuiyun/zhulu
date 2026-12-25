using UnityEngine;

namespace Zhulu.Presentation
{
    // All rects are physical window pixels, bottom left origin. Only IMGUI flips Y.
    internal static class ScreenLayout
    {
        private static int _width, _height, _refresh, _frame = -1;
        private static ScreenOrientation _orientation;
        private static Rect _reported, _usable;
        public static int Revision { get; private set; }

        public static Rect Current
        {
            get
            {
                // Share the same sample across input, layout and repaint. Screen.cutouts
                // returns an array, so do not ask for a new one on every GUI event.
                int frame = Time.frameCount;
                if (frame == _frame) return _usable;
                _frame = frame;
                int w = Screen.width, h = Screen.height;
                var safe = Screen.safeArea;
                // Treat invalid reports consistently. NaN would otherwise compare
                // unequal every frame and continually cancel an active gesture.
                if (!Valid(safe)) safe = default;
                var orientation = Screen.orientation;
                bool changed = w != _width || h != _height || safe != _reported || orientation != _orientation;
                if (!changed && frame < _refresh) return _usable;
                _refresh = frame + 60;
                _width = w;
                _height = h;
                _orientation = orientation;
                _reported = safe;
                var next = Resolve(w, h, safe, Screen.cutouts, Application.isMobilePlatform);
                if (changed || next != _usable) Revision++;
                _usable = next;
                return next;
            }
        }

        private static bool Valid(Rect r) => r.width > 0 && r.height > 0 &&
            !float.IsInfinity(r.xMax) && !float.IsInfinity(r.yMax) &&
            !float.IsNaN(r.xMax) && !float.IsNaN(r.yMax);

        private static Rect Intersect(Rect a, Rect b) =>
            Rect.MinMaxRect(Mathf.Max(a.xMin, b.xMin), Mathf.Max(a.yMin, b.yMin),
                Mathf.Min(a.xMax, b.xMax), Mathf.Min(a.yMax, b.yMax));

        // Use the largest unobstructed side of an inset camera, notch or reported
        // dividing hinge. Never guess a hinge just from the window aspect ratio.
        private static Rect Avoid(Rect area, Rect cutout)
        {
            if (!Valid(cutout)) return area;
            var hole = Intersect(area, cutout);
            if (!Valid(hole)) return area;

            Rect best = default;
            void Consider(float left, float bottom, float right, float top)
            {
                if ((right - left) * (top - bottom) > best.width * best.height)
                    best = Rect.MinMaxRect(left, bottom, right, top);
            }
            Consider(area.xMin, area.yMin, hole.xMin, area.yMax);
            Consider(hole.xMax, area.yMin, area.xMax, area.yMax);
            Consider(area.xMin, area.yMin, area.xMax, hole.yMin);
            Consider(area.xMin, hole.yMax, area.xMax, area.yMax);
            return best;
        }

        public static Rect Resolve(int width, int height, Rect safe, Rect[] cutouts, bool mobile)
        {
            if (width <= 0 || height <= 0) return default;
            var window = new Rect(0, 0, width, height);
            var area = Valid(safe) ? Intersect(safe, window) : window;
            if (!Valid(area)) area = window;
            if (mobile)
            {
                // Some immersive windows report no insets while edge gestures stay
                // active. Keep a minimum gutter without adding it twice to system bars.
                float side = Mathf.Min(width, height);
                float back = Mathf.Ceil(side * .035f);
                var touch = Rect.MinMaxRect(back, Mathf.Ceil(side * .045f), width - back,
                    height - Mathf.Ceil(side * .0125f));
                var padded = Intersect(area, touch);
                if (Valid(padded)) area = padded;
            }
            if (cutouts != null)
                foreach (var cutout in cutouts) area = Avoid(area, cutout);
            return area;
        }

        public static float MenuScale(Rect safe)
        {
            float fit=Mathf.Min(safe.width/920f,safe.height/490f);
#if UNITY_STANDALONE_OSX
            // Keep small windows usable, then show more map before scaling
            // the controls up for Retina. The physical viewport stays full-size.
            return Mathf.Min(fit,Mathf.Max(1,Mathf.Min(safe.width/1280,safe.height/720)));
#else
            return fit;
#endif
        }
        public static float SidePanelWidth(float width) => Mathf.Clamp(width * .38f, 348, 454);
        public static Rect AtlasViewport(float width, float height) =>
            new Rect(10, 61, width - SidePanelWidth(width) - 41, height - 154);
        public static Rect WorldViewport(Rect safe, float scale, int width, int height) =>
            new Rect(-safe.x / scale, -(height - safe.yMax) / scale, width / scale, height / scale);
    }
}
