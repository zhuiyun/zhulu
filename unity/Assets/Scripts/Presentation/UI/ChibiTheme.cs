using UnityEngine;

namespace Zhulu.Presentation
{
    // Menu controls and the repaint-only battle HUD share a face and a content offset.
    // Only menu controls participate in IMGUI input. Map gestures keep their own hit boxes.
    internal static class ChibiTheme
    {
        internal static readonly Color Ink = new Color32(54, 33, 20, 255);
        internal static readonly Color Porcelain = new Color32(255, 249, 234, 255);
        internal static readonly Color SeaGlass = new Color32(245, 231, 196, 255);
        internal static readonly Color PageGold = new Color32(236, 194, 114, 245);
        internal static readonly Color Lagoon = new Color32(94, 58, 35, 255);
        internal static readonly Color Veil = new Color32(92, 60, 38, 152);
        internal static readonly Color LagoonPanel = new Color32(94, 58, 35, 244);
        internal static readonly Color Edge = new Color32(154, 112, 68, 255);
        internal static readonly Color Muted = new Color32(114, 82, 54, 255);
        internal static readonly Color Gold = new Color32(142, 86, 30, 255);
        internal static readonly Color Pine = new Color32(46, 126, 102, 255);
        internal static readonly Color Danger = new Color32(178, 52, 36, 255);
        static readonly Color Jade = new Color32(56, 136, 112, 255);
        static readonly Color Cocoa = new Color32(66, 36, 18, 255);
        static readonly Color Amber = new Color32(228, 188, 122, 255);
        static readonly Color Tangerine = new Color32(214, 134, 46, 255);
        static readonly Color Vermilion = new Color32(178, 52, 36, 255);
        static readonly Color Shadow = new Color32(44, 20, 10, 96);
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
            disabled ? new Color32(96, 76, 58, 255) : active ? new Color32(62, 24, 12, 255) : Cocoa;

        // Only the lacquer and caption travel. Keep hit targets fixed.
        internal static float Control(Rect r, bool active = false, bool down = false,
            bool disabled = false, bool warm = false, bool selected = false)
        {
            float depth = Mathf.Min(4, r.height * .08f);
            float shift = down && !disabled ? depth * .75f : 0;
            if (Event.current.type != EventType.Repaint) return shift;
            float radius = Mathf.Min(18, Mathf.Min(r.width, r.height) * .36f);
            Color face = disabled ? new Color32(188, 166, 134, 255) :
                warm ? Vermilion : selected ? new Color32(68, 156, 126, 255) : active ? Tangerine : Amber;
            Color baseTone = disabled ? new Color32(114, 92, 68, 255) :
                warm ? new Color32(124, 30, 18, 255) : selected ? new Color32(34, 94, 76, 255) : new Color32(138, 92, 46, 255);
            if (!disabled) Fill(new Rect(r.x, r.y + 2, r.width, r.height), Shadow, radius);
            Fill(r, Cocoa, radius);
            Fill(new Rect(r.x+1.6f,r.y+1.6f,r.width-3.2f,r.height-3.2f),baseTone,radius-1.6f);
            var top = new Rect(r.x+2,r.y+2+shift,r.width-4,r.height-4-depth);
            float rim = selected && !disabled ? 2.6f : 1.3f;
            Fill(top, disabled ? face : selected ? new Color32(248,218,118,255) :
                new Color32(242,208,136,255),radius-2);
            var inner = new Rect(top.x+rim,top.y+rim,top.width-2*rim,top.height-2*rim);
            Fill(inner, shift>0 ? Color.Lerp(face,baseTone,.18f) : face,radius-2-rim);
            if (!disabled)
            {
                float sheen = inner.height*.38f;
                Fill(new Rect(inner.x+2,inner.y+1,inner.width-4,sheen),
                    new Color32(255,244,206,(byte)(down ? 24 : warm ? 38 : 66)),sheen*.5f);
                Fill(new Rect(inner.x+radius*.55f,inner.y+2,Mathf.Min(28,inner.width*.23f),2f),
                    new Color32(255,250,224,168),1f);
            }
            return shift;
        }

        // Brass lip, carved wood/lacquer/jade face and a fixed lower rim. Only the face sinks on press.
        internal static float Jewel(Rect r, bool down, int tone, bool disabled = false, bool selected = false)
        {
            if (disabled) return Control(r, disabled:true);
            float shift = down ? 2 : 0;
            if (Event.current.type != EventType.Repaint) return shift;
            float radius = Mathf.Min(16, r.height * .38f);
            Color32 shade = tone == 1 ? new Color32(126,30,18,255) : tone == 2 ?
                new Color32(30,86,70,255) : new Color32(74,44,24,255);
            Color32 face = tone == 1 ? new Color32(182,54,36,255) : tone == 2 ?
                new Color32(56,136,112,255) : new Color32(116,76,46,255);
            Fill(r, new Color32(62,32,16,255), radius);
            r = new Rect(r.x+1.5f,r.y+1+shift,r.width-3,r.height-4-shift);
            Fill(r, selected ? new Color32(246,206,106,255) : new Color32(226,182,106,255), radius-1);
            r = new Rect(r.x+2,r.y+2,r.width-4,r.height-4);
            Fill(r, shade, radius-3);
            Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-4),face,radius-4);
            Fill(new Rect(r.x+5,r.y+1,r.width-10,r.height*.36f),new Color32(255,244,210,44),radius-5);
            Fill(new Rect(r.x+10,r.y+1,r.width-20,1.5f),new Color32(255,248,220,136),1);
            return shift;
        }

        internal static void ResourcePlate(Rect r)
        {
            Fill(r, new Color32(218,174,104,244), 14);
            Fill(new Rect(r.x+1.8f,r.y+1.8f,r.width-3.6f,r.height-3.6f),Lagoon,12);
        }

        // No raised edges on static resource readouts and save-slot rows.
        internal static void Info(Rect r)
        {
            float radius = Mathf.Min(11, r.height * .45f);
            Fill(r, new Color32(148, 106, 62, 248), radius);
            Fill(new Rect(r.x + 1.5f, r.y + 1.5f, r.width - 3, r.height - 3), SeaGlass, radius - 1.5f);
        }

        internal static void Panel(Rect r)
        {
            Fill(new Rect(r.x, r.y + 4, r.width, r.height), new Color32(46, 24, 12, 94), 20);
            Fill(r, new Color32(118, 76, 44, 255), 20);
            Fill(new Rect(r.x + 2.5f, r.y + 2.5f, r.width - 5, r.height - 5), SeaGlass, 18);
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
                Fill(new Rect(start - 4, mid - 4, travel + 8, 8), SeaGlass, 4);
                Fill(new Rect(start - 4, mid - 4, dx + 8, 8), Jade, 4);
                var thumb = new Rect(r.x + dx, mid - size * .5f, size, size);
                float offset = Control(thumb, true, GUIUtility.hotControl == id);
                Fill(new Rect(start + dx - 4, mid - 5 + offset, 8, 8), Amber, 4);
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
    // ---- 字号阶梯（只调整字号，不改动上面的任何颜色取值）----
    // 辅助档及以下换成调用方传入的开源黑体：楷体笔画细，小字和数字在手机上偏虚。
    internal static int Type(int size)
    {
        if (size <= 12) return 12;
        if (size < 15) return 14;
        if (size < 17) return 16;
        if (size < 19) return 18;
        return 20;
    }

    // 菜单按 920×490 缩放，1 个单位约等于 0.8 个逻辑像素，下限要 15 才够 12 个逻辑像素。
    // 26 号以上是结算与暂停页的展示标题，保持原值。
    internal static int MenuType(int size)
    {
        if (size > 26) return size;
        if (size <= 16) return 15;
        if (size < 19) return 18;
        if (size < 21) return 20;
        if (size <= 24) return 22;
        return 25;
    }

    // 字号只落在阶梯上。字体由调用方指定，主题不依赖菜单模块。
    internal static void SetFace(GUIStyle style, int size, bool menu = false, Font small = null)
    {
        int snapped = menu ? MenuType(size) : Type(size);
        style.fontSize = snapped;
        if (small != null && snapped <= 12) style.font = small;
    }
    }
}
