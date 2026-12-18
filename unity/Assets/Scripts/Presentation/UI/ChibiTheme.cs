using UnityEngine;

namespace Zhulu.Presentation
{
    // One material language for menus, touch HUD controls and temporary dialogs.
    internal static class ChibiTheme
    {
        internal static readonly Color Ink = new Color32(26, 56, 57, 255);
        internal static readonly Color Cream = new Color32(241, 248, 235, 248);
        internal static readonly Color Honey = new Color32(151, 221, 193, 255);
        internal static readonly Color Mint = new Color32(115, 202, 179, 255);
        internal static readonly Color Edge = new Color32(63, 108, 105, 255);
        static Texture2D _icons;

        internal static void Fill(Rect r, Color color, float radius = 14)
        {
            if (r.width <= 0 || r.height <= 0) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        internal static void Surface(Rect r, bool selected = false, bool down = false, bool disabled = false)
        {
            float radius = Mathf.Min(16, r.height * .32f);
            Fill(new Rect(r.x, r.y + 3, r.width, r.height), new Color32(11, 38, 41, 65), radius);
            Fill(r, disabled ? new Color32(119, 139, 137, 255) : Edge, radius);
            float dy = down ? 3 : 0;
            var face = new Rect(r.x + 1.5f, r.y + 1.5f + dy, r.width - 3, r.height - 5 - dy);
            Fill(face, disabled ? new Color32(207, 217, 210, 255) : selected ? Honey : Cream, radius - 1);
            Fill(new Rect(face.x + 4, face.y + 2, face.width - 8, Mathf.Min(10, face.height * .24f)),
                new Color32(255, 255, 248, down ? (byte)30 : (byte)135), radius);
        }

        internal static readonly Color Porcelain=new Color32(255,251,229,255);
        internal static void ActionFace(Rect r,bool warm,bool held,bool selected=false)
        {
            float radius=Mathf.Min(15,r.height*.31f);
            Color face=warm ? new Color32(174,60,37,255) : new Color32(24,89,91,255);
            Color rim=warm ? new Color32(122,45,31,255) : new Color32(15,57,63,255);
            Fill(new Rect(r.x,r.y+2,r.width,r.height),new Color32(11,30,34,70),radius);
            Fill(r,selected ? new Color32(255,199,99,255) : rim,radius);
            float pad=selected?2.5f:1.25f;
            float shift=held?2:0;
            var inner=new Rect(r.x+pad,r.y+pad+shift,r.width-2*pad,r.height-2*pad-2-shift);
            Fill(inner,held?rim:face,radius-pad);
            Fill(new Rect(inner.x+5,inner.y+1,inner.width-10,2),new Color32(255,248,211,92),1);
        }

        internal static void Panel(Rect r)
        {
            Fill(new Rect(r.x, r.y + 4, r.width, r.height), new Color32(12, 40, 43, 72), 22);
            Fill(r, new Color32(61, 111, 106, 255), 22);
            Fill(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), Cream, 20);
        }

        internal static void Icon(Rect r, int index)
        {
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
            if (_icons == null || index < 0 || index > 11) return;
            // The generated transparent atlas has four columns and three rows.
            var color=GUI.color;
            GUI.color=Color.white;
            GUI.DrawTextureWithTexCoords(r, _icons,
                new Rect((index % 4) * .25f, 1f-((index/4==0?120:index/4==1?460:830)+340)/1280f, .25f, 340f/1280),true);
            GUI.color=color;
        }
    }
}
