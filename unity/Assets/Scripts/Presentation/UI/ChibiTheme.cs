using UnityEngine;

namespace Zhulu.Presentation
{
    // Menu controls and the repaint-only battle HUD share a face and a content offset.
    // Only menu controls participate in IMGUI input. Battle gestures keep their own hit boxes.
    internal static class ChibiTheme
    {
        internal static readonly Color Ink = new Color32(26, 56, 57, 255);
        internal static readonly Color Porcelain = new Color32(255, 251, 229, 255);
        internal static readonly Color SeaGlass = new Color32(137, 218, 193, 255);
        internal static readonly Color PageGold = new Color32(245, 199, 126, 245);
        internal static readonly Color Lagoon = new Color32(13, 96, 101, 255);
        internal static readonly Color Veil = new Color32(12, 99, 111, 158);
        internal static readonly Color LagoonPanel = new Color32(13, 96, 101, 242);
        internal static readonly Color Edge = new Color32(63, 108, 105, 255);
        internal static readonly Color Muted = new Color32(34, 73, 69, 255);
        internal static readonly Color Gold = new Color32(112, 57, 16, 255);
        internal static readonly Color Pine = new Color32(12, 77, 67, 255);
        internal static readonly Color Danger = new Color32(135, 37, 23, 255);
        static readonly Color Jade = new Color32(24, 89, 91, 255);
        static readonly Color Cocoa = new Color32(81, 36, 18, 255);
        static readonly Color Amber = new Color32(255, 201, 102, 255);
        static readonly Color Tangerine = new Color32(255, 144, 35, 255);
        static readonly Color Vermilion = new Color32(169, 47, 26, 255);
        static readonly Color Shadow = new Color32(50, 19, 9, 94);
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
            disabled ? new Color32(68, 49, 36, 255) : active ? new Color32(65, 22, 7, 255) : Cocoa;

        // Only the lacquer and caption travel. Keep hit targets fixed.
        internal static float Control(Rect r, bool active = false, bool down = false,
            bool disabled = false, bool warm = false, bool selected = false)
        {
            float depth = Mathf.Min(4, r.height * .08f);
            float shift = down && !disabled ? depth * .75f : 0;
            if (Event.current.type != EventType.Repaint) return shift;
            float radius = Mathf.Min(21, Mathf.Min(r.width, r.height) * .39f);
            Color face = disabled ? new Color32(204, 157, 100, 255) :
                warm ? Vermilion : selected ? new Color32(255, 126, 25, 255) : active ? Tangerine : Amber;
            Color baseTone = disabled ? new Color32(109, 80, 54, 255) :
                warm || selected || active ? new Color32(158, 53, 12, 255) : new Color32(178, 91, 26, 255);
            if (!disabled) Fill(new Rect(r.x, r.y + 2, r.width, r.height), Shadow, radius);
            Fill(r, Cocoa, radius);
            Fill(new Rect(r.x+1.6f,r.y+1.6f,r.width-3.2f,r.height-3.2f),baseTone,radius-1.6f);
            var top = new Rect(r.x+2,r.y+2+shift,r.width-4,r.height-4-depth);
            float rim = selected && !disabled ? 3 : 1.3f;
            Fill(top, disabled ? face : selected ? new Color32(255,245,116,255) :
                new Color32(255,220,122,255),radius-2);
            var inner = new Rect(top.x+rim,top.y+rim,top.width-2*rim,top.height-2*rim);
            Fill(inner, shift>0 ? Color.Lerp(face,baseTone,.18f) : face,radius-2-rim);
            if (!disabled)
            {
                float sheen = inner.height*.41f;
                Fill(new Rect(inner.x+2,inner.y+1,inner.width-4,sheen),
                    new Color32(255,239,153,(byte)(down ? 27 : warm ? 40 : 79)),sheen*.5f);
                Fill(new Rect(inner.x+radius*.55f,inner.y+2,Mathf.Min(28,inner.width*.23f),2.5f),
                    new Color32(255,251,208,194),1.25f);
            }
            return shift;
        }

        // Gold lip, enamel face and a fixed lower rim. Only the face sinks on press.
        internal static float Jewel(Rect r, bool down, int tone, bool disabled = false, bool selected = false)
        {
            if (disabled) return Control(r, disabled:true);
            float shift = down ? 2 : 0;
            if (Event.current.type != EventType.Repaint) return shift;
            float radius = Mathf.Min(22, r.height * .46f);
            Color32 shade = tone == 1 ? new Color32(158,61,3,255) : tone == 2 ?
                new Color32(18,65,136,255) : new Color32(4,68,49,255);
            Color32 face = tone == 1 ? new Color32(224,102,6,255) : tone == 2 ?
                new Color32(30,120,197,255) : new Color32(11,117,79,255);
            Fill(r, new Color32(75,34,16,255), radius);
            r = new Rect(r.x+1.5f,r.y+1+shift,r.width-3,r.height-4-shift);
            Fill(r, selected ? new Color32(255,235,102,255) : new Color32(255,201,68,255), radius-1);
            r = new Rect(r.x+2,r.y+2,r.width-4,r.height-4);
            Fill(r, shade, radius-3);
            Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-4),face,radius-4);
            Fill(new Rect(r.x+5,r.y+1,r.width-10,r.height*.36f),new Color32(255,245,198,52),radius-5);
            Fill(new Rect(r.x+10,r.y+1,r.width-20,1.5f),new Color32(255,251,213,160),1);
            return shift;
        }

        internal static void ResourcePlate(Rect r)
        {
            Fill(r, new Color32(248,183,77,238), 14);
            Fill(new Rect(r.x+1.5f,r.y+1.5f,r.width-3,r.height-3),Lagoon,13);
        }

        // No raised edges on static resource readouts and save-slot rows.
        internal static void Info(Rect r)
        {
            float radius = Mathf.Min(11, r.height * .5f);
            Fill(r, new Color32(19, 111, 104, 250), radius);
            Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), SeaGlass, radius - 1);
        }

        internal static void Panel(Rect r)
        {
            Fill(new Rect(r.x, r.y + 4, r.width, r.height), new Color32(16, 106, 103, 84), 22);
            Fill(r, Amber, 22);
            Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), SeaGlass, 20);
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
