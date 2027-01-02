using UnityEngine;

namespace Zhulu.Presentation
{
    // Tile order in Tools/orchard.svg. The last two rows contain illustrations.
    internal enum UiMark
    {
        ChevronUp=-2, None=-1, Flag, Play, Save, Network, Watch, Book, Gear, Close,
        Map, Home, Hammer, Pause, Swords, Shield, Retreat, Split,
        Formation, Orders, Party, Compass, Time, Grain, Coin, People,
        Lock, Check, Sun, Moon, Radar, Clear, Select, Fold, Flower=36, Army, Route, Patrol
    }

    // Menu controls and the repaint-only battle HUD share a face and a content offset.
    // Only menu controls participate in IMGUI input. Map gestures keep their own hit boxes.
    internal static class ChibiTheme
    {
        internal static readonly Color Ink = new Color32(72, 45, 38, 255);
        internal static readonly Color Porcelain = new Color32(255, 251, 239, 255);
        internal static readonly Color SeaGlass = new Color32(255, 246, 227, 255);
        internal static readonly Color PageGold = new Color32(245, 212, 175, 255);
        internal static readonly Color Lagoon = new Color32(88, 62, 52, 248);
        internal static readonly Color Veil = new Color32(53, 36, 43, 104);
        internal static readonly Color LagoonPanel = new Color32(89, 61, 53, 242);
        internal static readonly Color Edge = new Color32(182, 127, 88, 255);
        internal static readonly Color Muted = new Color32(118, 89, 74, 255);
        internal static readonly Color Gold = new Color32(156, 79, 33, 255);
        internal static readonly Color Pine = new Color32(26, 103, 87, 255);
        internal static readonly Color Danger = new Color32(174, 56, 43, 255);
        internal static readonly Color Coral = new Color32(191, 65, 53, 255);
        internal static readonly Color Mint = new Color32(216, 239, 220, 255);
        internal static readonly Color Peach = new Color32(251, 227, 206, 255);
        internal static readonly Color Rule = new Color32(183, 128, 87, 88);
        static readonly Color Track = new Color32(57, 151, 129, 255);
        static Texture2D _icons,_orchard;

        internal static void Release()
        {
            if(_orchard!=null)Object.Destroy(_orchard);
            if(_icons!=null)Object.Destroy(_icons);
            _icons=_orchard=null;
            foreach(var face in Faces.Values)Object.Destroy(face);
            Faces.Clear();
            FaceOrder.Clear();
#if UNITY_STANDALONE_OSX
            foreach(var mask in Plates.Values)Object.Destroy(mask);
            Plates.Clear();
#endif
        }

        static void Art(Rect r,int x,int y,int columns,bool mirror,float opacity,bool flipY=false)
        {
            if(Event.current.type!=EventType.Repaint || r.width<=0 || r.height<=0)return;
            if(_orchard==null)
            {
                var asset=Resources.Load<TextAsset>("UI/Orchard");
                if(asset==null)return;
                var t=new Texture2D(2,2,TextureFormat.RGBA32,true,false)
                    {name="逐鹿 · 桃花与军令",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                bool loaded=ImageConversion.LoadImage(t,asset.bytes,true);
                Resources.UnloadAsset(asset);
                if(!loaded){Object.Destroy(t);return;}
                _orchard=t;
            }
            var tint=GUI.color;
            try
            {
                GUI.color=new Color32(255,255,255,(byte)(255*opacity));
                // Inset the source by a texel to keep adjacent tiles out.
                float u=x/8f+1f/1152, w=columns/8f-2f/1152;
                float v=(5-y)/6f+1f/864, h=1f/6-2f/864;
                GUI.DrawTextureWithTexCoords(r,_orchard,new Rect(mirror?u+w:u,flipY?v+h:v,
                    mirror?-w:w,flipY?-h:h),true);
            }
            finally {GUI.color=tint;}
        }
        internal static void Mark(Rect r,UiMark mark,float opacity=1)
        {
            if(mark==UiMark.None)return;
            bool up=mark==UiMark.ChevronUp;
            int tile=(int)(up?UiMark.Fold:mark);
            Art(r,tile%8,tile/8,1,false,opacity,up);
        }
        internal static void Branch(Rect r,bool right=false,float opacity=1) => Art(r,0,4,4,right,opacity);
        internal static void Hills(Rect r,float opacity=.28f) => Art(r,0,5,8,false,opacity);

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

        internal static Color Caption(bool active=false,bool disabled=false) =>
            disabled ? new Color32(125,110,99,255) : active ? Pine : Ink;

        internal static Color ButtonText(bool primary,bool disabled,bool caution,bool selected) =>
            disabled ? Caption(false,true) : selected ? Pine : caution ? Danger : primary ? Porcelain : Ink;

        // A face is one quad even under a fractional safe-area transform. Three
        // independently rasterised cap/inlay quads used to leave a one-pixel slit.
        // Quantise aspect, never the layout or the pointer rectangle.
        static readonly System.Collections.Generic.Dictionary<int,Texture2D> Faces = new();
        static readonly System.Collections.Generic.Queue<int> FaceOrder = new();

        static Color32 Mix(Color32 a, Color32 b, float f) => new Color32(
            (byte)(a.r+(b.r-a.r)*f+.5f),(byte)(a.g+(b.g-a.g)*f+.5f),
            (byte)(a.b+(b.b-a.b)*f+.5f),255);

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
            float radius=card?10:Mathf.Min(25,w*.27f);
            // Resting controls have a light wash. The only saturated surface
            // is the primary action. A slim baseline survives greyscale mode.
            var top=disabled?new Color32(238,232,221,255):selected?new Color32(227,245,228,255):
                alert?new Color32(255,239,225,255):action?new Color32(212,80,60,255):new Color32(255,252,241,255);
            var bottom=disabled?top:selected?new Color32(198,232,215,255):
                alert?new Color32(255,215,195,255):action?new Color32(183,57,47,255):new Color32(253,235,211,255);
            var data=new Color32[w*h];
            for(int y=0;y<h;y++)
            {
                float t=y/99f,dy=Mathf.Min(y,h-1-y)+.5f;
                var body=Mix(top,bottom,t);
                if(pressed)body=Mix(body,new Color32(107,68,49,255),.13f);
                for(int x=0;x<w;x++)
                {
                    float dx=Mathf.Min(x,w-1-x)+.5f;
                    float a=Mathf.Max(0,radius-dx),b=Mathf.Max(0,radius-dy);
                    float edge=radius-(float)System.Math.Sqrt(a*a+b*b);
                    var c=body;
                    if(selected && y>=95 && dx>w*.22f)c=new Color32(49,139,113,255);
                    c.a=(byte)(255*Mathf.Clamp01(edge+.5f)+.5f);
                    data[(h-1-y)*w+x]=c;
                }
            }
            var skin=new Texture2D(w,h,TextureFormat.RGBA32,true,false)
                {name="OrchardFace", filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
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
                    GUI.color=new Color32(89,48,30,48);
                    GUI.DrawTexture(new Rect(r.x,r.y+1.25f,r.width,r.height),skin);
                }
                GUI.color=Color.white;
                r.y+=shift;
                r.height-=shift;
                GUI.DrawTexture(r,skin);
            }
            finally { GUI.color=old; }
            return shift;
        }
        internal static void Shadow(Rect r,float radius)
        {
            Fill(new Rect(r.x-2,r.y+2,r.width+4,r.height+3),new Color32(62,35,30,25),radius+2);
            Fill(new Rect(r.x,r.y+2,r.width,r.height),new Color32(62,35,30,44),radius);
        }

        // Cocoa is reserved for short overlays carrying light text.
        internal static void ResourcePlate(Rect r)
        {
            Shadow(r,14);
            Fill(r,LagoonPanel,14);
        }

        internal static void Info(Rect r) => Fill(r,new Color32(248,229,204,255),Mathf.Min(10,r.height*.42f));

        internal static void Panel(Rect r)
        {
            Shadow(r,18);
            Fill(r,SeaGlass,18);
        }

        internal static void Toolbar(Rect r)
        {
            Shadow(r,16);
            Fill(r,new Color32(255,249,232,249),16);
        }

        internal static void Switch(Rect r,bool enabled,bool held)
        {
            float radius=r.height*.5f;
            Fill(r,enabled?Track:new Color32(179,163,143,255),radius);
            float x=r.x+(enabled?r.width-r.height:0);
            Fill(new Rect(x+2,r.y+2,r.height-4,r.height-4),held?Peach:Porcelain,radius-2);
            if(enabled)Mark(new Rect(x+3,r.y+3,r.height-6,r.height-6),UiMark.Check);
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
                Fill(new Rect(start-3,mid-3,travel+6,6),new Color32(225,206,182,255),3);
                Fill(new Rect(start-3,mid-3,dx+6,6),Track,3);
                float radius=GUIUtility.hotControl==id?13:11;
                var thumb=new Rect(start+dx-radius,mid-radius,radius*2,radius*2);
                Fill(new Rect(thumb.x,thumb.y+1,thumb.width,thumb.height),new Color32(69,40,34,70),radius);
                Fill(thumb,Porcelain,radius);
                Fill(new Rect(start+dx-6,mid-6,12,12),Track,6);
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
    // 字号阶梯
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
