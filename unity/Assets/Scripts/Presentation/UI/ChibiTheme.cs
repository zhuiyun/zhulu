using UnityEngine;

namespace Zhulu.Presentation
{
    // Menu controls and the repaint-only battle HUD share a face and a content offset.
    // Only menu controls participate in IMGUI input. Battle gestures keep their own hit boxes.
    internal static class ChibiTheme
    {
        internal static readonly Color Ink = new Color32(26, 56, 57, 255);
        internal static readonly Color Porcelain = new Color32(255, 251, 229, 255);
        internal static readonly Color Cream = new Color32(241, 248, 235, 248);
        internal static readonly Color Edge = new Color32(63, 108, 105, 255);
        internal static readonly Color Muted = new Color32(67, 91, 89, 255);
        internal static readonly Color Gold = new Color32(128, 74, 20, 255);
        internal static readonly Color Pine = new Color32(21, 99, 75, 255);
        internal static readonly Color Danger = new Color32(157, 49, 32, 255);
        static readonly Color Jade = new Color32(24, 89, 91, 255);
        static readonly Color JadeEdge = new Color32(15, 57, 63, 255);
        static readonly Color Cinnabar = new Color32(174, 60, 37, 255);
        static readonly Color RedEdge = new Color32(122, 45, 31, 255);
        static readonly Color Selection = new Color32(255, 199, 99, 255);
        static readonly Color Disabled = new Color32(207, 217, 210, 255);
        static readonly Color DisabledEdge = new Color32(119, 139, 137, 255);
        static readonly Color Shadow = new Color32(11, 38, 41, 65);
        static Texture2D _icons;

        internal static void Fill(Rect r, Color color, float radius = 14)
        {
            if (r.width <= 0 || r.height <= 0 || Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        // A drag over a neighbour must not light it up. Allocate an ID even for a disabled
        // control so a state change between press and release cannot redirect the gesture.
        internal static bool Tap(Rect r, bool enabled, out bool down)
        {
            int id = GUIUtility.GetControlID(0x5142544e, FocusType.Passive, r);
            var e = Event.current;
            enabled &= GUI.enabled;
            bool inside = r.Contains(e.mousePosition);
            bool click = false;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (e.button != 0 || !inside || GUIUtility.hotControl != 0) break;
                    if (enabled) GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (e.button != 0 || GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0;
                    click = enabled && inside;
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) e.Use();
                    break;
            }
            if ((!enabled || e.rawType == EventType.Ignore) && GUIUtility.hotControl == id)
                GUIUtility.hotControl = 0;
            down = enabled && inside && GUIUtility.hotControl == id;
            return click;
        }

        internal static Color Caption(bool active = false, bool disabled = false) =>
            disabled ? Muted : active ? Porcelain : Ink;

        // Keep all targets stationary. Move their contents by the returned amount only.
        internal static float Control(Rect r, bool active = false, bool down = false,
            bool disabled = false, bool warm = false, bool selected = false)
        {
            float shift = down && !disabled ? 2 : 0;
            if (Event.current.type != EventType.Repaint) return shift;
            bool dark = !disabled && (active || selected || warm);
            Color rim = disabled ? DisabledEdge : !dark ? Edge : warm ? RedEdge : JadeEdge;
            Color fill = disabled ? Disabled : !dark ? Cream : down ? rim : warm ? Cinnabar : Jade;
            float radius = Mathf.Min(16, Mathf.Min(r.width, r.height) * .32f);
            if (!disabled) Fill(new Rect(r.x, r.y + 3, r.width, r.height), Shadow, radius);
            bool ring = selected && !disabled;
            Fill(r, ring ? Selection : rim, radius);
            float pad = ring ? 2.5f : 1.5f;
            var face = new Rect(r.x + pad, r.y + pad + shift, r.width - 2 * pad,
                r.height - 2 * pad - (disabled ? 0 : 2) - shift);
            Fill(face, fill, radius - pad);
            if (!disabled)
            {
                float shine = dark ? 2 : Mathf.Min(10, face.height * .24f);
                Fill(new Rect(face.x + 4, face.y + (dark ? 1 : 2), face.width - 8, shine),
                    new Color32(255, 253, 232, (byte)(down ? 30 : dark ? 92 : 135)), shine * .5f);
            }
            return shift;
        }

        // No raised edges on static resource readouts and save-slot rows.
        internal static void Info(Rect r)
        {
            float radius = Mathf.Min(11, r.height * .5f);
            Fill(r, new Color32(44, 84, 81, 230), radius);
            Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), Cream, radius - 1);
        }

        internal static void Panel(Rect r)
        {
            Fill(new Rect(r.x, r.y + 4, r.width, r.height), new Color32(12, 40, 43, 72), 22);
            Fill(r, Edge, 22);
            Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), Cream, 20);
        }

        internal static float Slider(Rect r, float value)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(0x51534c44, FocusType.Passive, r);
            float size = Mathf.Min(32, r.height - 4);
            float start = r.x + size * .5f, travel = Mathf.Max(1, r.width - size);
            var type = e.GetTypeForControl(id);
            bool begin = type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)
                && GUI.enabled && GUIUtility.hotControl == 0;
            if (begin) GUIUtility.hotControl = id;
            if (GUIUtility.hotControl == id)
            {
                if (e.rawType == EventType.Ignore || !GUI.enabled) GUIUtility.hotControl = 0;
                else if (begin || type == EventType.MouseDrag || (type == EventType.MouseUp && e.button == 0))
                {
                    float next = Mathf.Clamp01((e.mousePosition.x - start) / travel);
                    if (next != value) GUI.changed = true;
                    value = next;
                    if (type == EventType.MouseUp) GUIUtility.hotControl = 0;
                    e.Use();
                }
            }
            if (e.type == EventType.Repaint)
            {
                float mid = r.center.y, dx = Mathf.Clamp01(value) * travel;
                Fill(new Rect(start - 6, mid - 6, travel + 12, 12), Edge, 6);
                Fill(new Rect(start - 4, mid - 4, travel + 8, 8), Cream, 4);
                Fill(new Rect(start - 4, mid - 4, dx + 8, 8), Jade, 4);
                var thumb = new Rect(r.x + dx, mid - size * .5f, size, size);
                float offset = Control(thumb, true, GUIUtility.hotControl == id);
                Fill(new Rect(start + dx - 4, mid - 5 + offset, 8, 8), Porcelain, 4);
            }
            return value;
        }

        internal static void Icon(Rect r, int index)
        {
            if (index < 0 || Event.current.type != EventType.Repaint) return;
            if (index >= 12)
            {
                ChibiActionIcons.Draw(r, index);
                return;
            }
            if (_icons == null)
            {
                // Decode the original RGBA atlas once. Keep mobile texture import
                // settings and GPU compression out of the HUD icon path.
                var source=Resources.Load<TextAsset>("UI/ChibiIcons");
                if(source!=null)
                {
                    var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,false)
                        {name="Q版界面图标",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                    if(ImageConversion.LoadImage(texture,source.bytes,true)) _icons=texture;
                    else { Object.Destroy(texture); Debug.LogError("[Zhulu] HUD icon atlas could not be decoded"); }
                    Resources.UnloadAsset(source);
                }
            }
            if (_icons == null) return;
            // The generated transparent atlas has four columns and three rows.
            var color=GUI.color;
            GUI.color=Color.white;
            GUI.DrawTextureWithTexCoords(r, _icons,
                new Rect((index % 4) * .25f, 1f-((index/4==0?120:index/4==1?460:830)+340)/1280f, .25f, 340f/1280),true);
            GUI.color=color;
        }
    }
}
