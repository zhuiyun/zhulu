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
        static readonly Color Track = new Color32(46, 126, 102, 255);
        static readonly Color Amber = new Color32(228, 188, 122, 255);
        static Texture2D _icons;

        internal static void Fill(Rect r, Color color, float radius = 14)
        {
            if (r.width <= 0 || r.height <= 0 || Event.current.type != EventType.Repaint) return;
#if UNITY_STANDALONE_OSX
            var old=GUI.color;
            try { GUI.color=color; GUI.DrawTexture(r,Plate(r,radius)); }
            finally { GUI.color=old; }
#else
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
#endif
        }

#if UNITY_STANDALONE_OSX
        // Use the plain textured path for both names and panel backgrounds on Metal.
        // Cache a small family of alpha masks to avoid a texture per label or zoom.
        static readonly System.Collections.Generic.Dictionary<int,Texture2D> Plates = new();
        static Texture2D Plate(Rect r,float radius)
        {
            if(radius<.5f || r.width<2 || r.height<2)return Texture2D.whiteTexture;
            float height=Mathf.Min(r.width,r.height);
            int ratio=Mathf.Min(32,Mathf.FloorToInt(Mathf.Max(r.width,r.height)/height*2+.5f));
            int round=Mathf.Min(16,Mathf.Max(1,Mathf.FloorToInt(32*radius/height+.5f)));
            bool tall=r.height>r.width;
            int density=height>=100 && ratio<=8?4:1;
            int key=density*8192+(tall?4096:0)+ratio*32+round;
            if(Plates.TryGetValue(key,out var cached) && cached!=null)return cached;
            int w=density*(tall?32:16*ratio),h=density*(tall?16*ratio:32);
            round*=density;
            var data=new Color32[w*h];
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                float a=Mathf.Max(0,round-Mathf.Min(x,w-1-x)-.5f);
                float b=Mathf.Max(0,round-Mathf.Min(y,h-1-y)-.5f);
                float alpha=Mathf.Clamp01(round+.5f-(float)System.Math.Sqrt(a*a+b*b));
                data[y*w+x]=new Color32(255,255,255,(byte)(255*alpha));
            }
            var mask=new Texture2D(w,h,TextureFormat.RGBA32,false,false)
                {filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            mask.SetPixels32(data);
            mask.Apply(false,true);
            return Plates[key]=mask;
        }
#endif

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
            disabled ? new Color32(74, 57, 44, 255) : active ? new Color32(73, 28, 9, 255) : new Color32(86, 37, 14, 255);

        // A face is one quad even under a fractional safe-area transform. Three
        // independently rasterised cap/inlay quads used to leave a one-pixel slit.
        // Quantise aspect, never the layout or the pointer rectangle.
        static readonly System.Collections.Generic.Dictionary<int,Texture2D> Faces = new();
        static readonly System.Collections.Generic.Queue<int> FaceOrder = new();

        static Color32 Mix(Color32 a, Color32 b, float f) => new Color32(
            (byte)(a.r+(b.r-a.r)*f+.5f),(byte)(a.g+(b.g-a.g)*f+.5f),
            (byte)(a.b+(b.b-a.b)*f+.5f),255);

        static bool Shine(float x,float y,float cx,float cy,float rx,float ry,float slope)
        {
            float i=(x-cx)/rx, j=(y-cy+(x-cx)*slope)/ry;
            return i*i+j*j<1;
        }

        static Texture2D Face(Rect r,int state)
        {
            bool card = r.height>110;
            int step=r.width>r.height*3 ? 25 : 5;
            int w=Mathf.Min(800,Mathf.Max(55,step*Mathf.FloorToInt(100*r.width/r.height/step+.5f)));
            const int h=100;
            int key=state*2048+(card?1024:0)+w;
            if(Faces.TryGetValue(key,out var cached) && cached!=null) return cached;
            bool pressed=(state&1)!=0, selected=(state&2)!=0, disabled=(state&4)!=0;
            bool action=(state&8)!=0, alert=(state&16)!=0;
            float radius=card?15:Mathf.Min(34,w*.34f);
            var data=new Color32[w*h];
            for(int y=0;y<h;y++)
            {
                float t=y/99f,dy=Mathf.Min(y,h-1-y)+.5f;
                var top=new Color32(255,239,134,255);
                var bottom=alert ? new Color32(255,132,65,255) : action ? new Color32(255,145,27,255) : new Color32(255,163,40,255);
                var body=Mix(top,bottom,t*t*(3-2*t));
                for(int x=0;x<w;x++)
                {
                    float dx=Mathf.Min(x,w-1-x)+.5f;
                    float a=Mathf.Max(0,radius-dx),b=Mathf.Max(0,radius-dy);
                    float edge=radius-(float)System.Math.Sqrt(a*a+b*b);
                    float rim=card?edge*2.7f:edge;
                    var c=body;
                    if(t<.37f+.07f*(float)System.Math.Sin(Mathf.Min(50,dx)*.032f))
                        c=Mix(c,new Color32(255,255,212,255),.44f);
                    if(rim<12)c=new Color32(252,135,26,255);
                    if(rim<9)c=new Color32(255,216,77,255);
                    if(y>(card?92:77) && rim<16)c=new Color32(239,117,23,255);
                    if(y>(card?93:82) && rim<12)c=new Color32(200,78,14,255);
                    if(rim<4.7f)c=new Color32(114,44,13,255);
                    if(y<(card?5:14) && rim>8)c=new Color32(255,251,185,255);
                    float sx=card?x*2:x, sy=card?y*2:y;
                    if(Shine(sx,sy,23,18,11,5,.52f) || Shine(sx,sy,12,30,3,4,.1f) ||
                       Shine(sx,sy,(card?2:1)*w-16,20,4,5,-.2f)) c=new Color32(255,255,237,255);
                    if(alert && rim>=5 && rim<11)c=new Color32(169,55,21,255);
                    if(selected)
                    {
                        if(rim>=5 && rim<12)c=new Color32(255,255,226,255);
                        if(rim>=12 && rim<16)c=new Color32(168,61,12,255);
                        if(dx<(card?6:12) && System.Math.Abs(y-48)<11-dx/2)c=new Color32(127,44,11,255);
                    }
                    if(pressed)c=Mix(c,new Color32(212,90,10,255),.29f);
                    if(disabled)c=Mix(c,new Color32(195,185,164,255),rim<5?.53f:.90f);
                    c.a=(byte)(255*Mathf.Clamp01(edge+.5f)+.5f);
                    data[(h-1-y)*w+x]=c;
                }
            }
            var skin=new Texture2D(w,h,TextureFormat.RGBA32,true,false)
                {name="Peach", filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            skin.SetPixels32(data);
            skin.Apply(true,true);
            if(Faces.Count>=64)
            {
                int oldest=FaceOrder.Dequeue();
                Object.Destroy(Faces[oldest]);
                Faces.Remove(oldest);
            }
            FaceOrder.Enqueue(key);
            return Faces[key]=skin;
        }

        internal static float Control(Rect r, bool active=false, bool down=false,
            bool disabled=false, bool warm=false, bool selected=false) =>
            Jewel(r,down,warm?2:active?1:0,disabled,selected);

        internal static float Jewel(Rect r,bool down,int tone,bool disabled=false,bool selected=false)
        {
            disabled |= !GUI.enabled;
            float shift=down && !disabled ? Mathf.Min(2,r.height*.07f) : 0;
            if(Event.current.type!=EventType.Repaint || r.width<=0 || r.height<=0)return shift;
            int state=disabled?4:(down?1:0)|(selected?2:0)|(tone==1?8:tone==2?16:0);
            var skin=Face(r,state);
            var old=GUI.color;
            try
            {
                if(!disabled)
                {
                    GUI.color=new Color32(71,34,10,86);
                    GUI.DrawTexture(new Rect(r.x,r.y+2,r.width,r.height),skin);
                }
                GUI.color=Color.white;
                r.y+=shift;
                r.height-=shift;
                GUI.DrawTexture(r,skin);
            }
            finally { GUI.color=old; }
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
                Fill(new Rect(start - 6, mid - 6, travel + 12, 12), Caption(), 6);
                Fill(new Rect(start - 4, mid - 4, travel + 8, 8), PageGold, 4);
                Fill(new Rect(start - 4, mid - 4, dx + 8, 8), Track, 4);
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
