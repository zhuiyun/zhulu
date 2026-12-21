using UnityEngine;
using static System.Math;

namespace Zhulu.Presentation
{
    // Four additional HUD actions. Coordinates below run from the top left of a 64 px tile.
    internal static class ChibiActionIcons
    {
        const int Size = 64, First = 12, Count = 4;
        const int Outline = 0x622B14, Shadow = 0x9E4613;
        static Texture2D _atlas;

        internal static void Release()
        {
            if (_atlas != null) { Object.Destroy(_atlas); _atlas = null; }
        }

        internal static void Draw(Rect r, int index)
        {
            int tile = index - First;
            if (tile < 0 || tile >= Count || Event.current.type != EventType.Repaint) return;
            if (_atlas == null) _atlas = Bake();
            Color previous = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(r, _atlas, new Rect((float)tile / Count, 0, 1f / Count, 1), true);
            GUI.color = previous;
        }

        static Texture2D Bake()
        {
            const int width = Count * Size;
            var pixels = new Color32[Size * width];
            for (int i = 0; i < Count; i++)
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                // Four subpixels smooth the silhouette. Keep the edge colour in the alpha gutter.
                int red = 0, green = 0, blue = 0, n = 0;
                for (int s = 0; s < 4; s++)
                {
                    float u = x + .25f + .5f * (s & 1), v = y + .25f + .5f * (s >> 1);
                    int c = i == 0 ? Map(u, v) : i == 3 ? Banner(u, v) : Arrow(u, v, i == 2);
                    if (c == 0) continue;
                    red += c >> 16;
                    green += (c >> 8) & 255;
                    blue += c & 255;
                    n++;
                }
                pixels[(Size - 1 - y) * width + i * Size + x] = n == 0
                    ? new Color32(98, 43, 20, 0)
                    : new Color32((byte)(red / n), (byte)(green / n), (byte)(blue / n), (byte)((255 * n + 2) / 4));
            }
            var atlas = new Texture2D(width, Size, TextureFormat.RGBA32, false, false) {
                name = "逐鹿 · 地图与战斗操作", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            atlas.SetPixels32(pixels);
            atlas.Apply(false, true);
            return atlas;
        }

        static float Length(float x, float y) => (float)Sqrt(x*x + y*y);

        static int Blend(int a, int b, float t)
        {
            if (t <= 0) return a;
            if (t >= 1) return b;
            int red = (int)((a >> 16) * (1 - t) + (b >> 16) * t);
            int green = (int)(((a >> 8) & 255) * (1 - t) + ((b >> 8) & 255) * t);
            int blue = (int)((a & 255) * (1 - t) + (b & 255) * t);
            return (red << 16) | (green << 8) | blue;
        }

        // Signed distance to an isosceles triangle with a vertical base at x=0.
        static float Triangle(float x, float y, float w, float h)
        {
            y = Abs(y);
            if (x < 0) return y < h ? -x : Length(x, y - h);
            float along = x*w - (y - h)*h;
            if (along < 0) return Length(x, y - h);
            if (along > w*w + h*h) return Length(x - w, y);
            return Max(-x, (h*x + w*(y - h)) / Length(w,h));
        }

        static float Shape(float x, float y, bool play)
        {
            if (play) return Triangle(x - 18, y - 30, 32, 18) - 6;
            float head = Triangle(27 - x, y - 24, 17, 14) - 5;
            float u = x - 34, v = y - 41;
            float stem = u < 0 ? Max(22 - x, Abs(y - 24) - 7)
                : v > .625f * u ? Length(u - 14.42f, v - 9) - 2.2f
                : Abs(Length(u, v) - 17) - 7 + Max(0, v + 4) * .37f;
            return Min(head, stem);
        }

        static int Arrow(float x, float y, bool play)
        {
            float d = Shape(x, y, play);
            if (d > 0)
            {
                float edge = Min(d, Shape(x, y - 3, play));
                return edge > 1.9f ? 0 : edge > .15f ? Outline : Shadow;
            }
            float light = .5f + (Shape(x - 1, y - 1, play) - d) * .36f;
            int rim = play ? Blend(0x007766, 0xCAFFEC, light) : Blend(0xD65806, 0xFFF9B6, light);
            int face = play ? Blend(0x4FFFE0, 0x00B498, (y - 9) / 40)
                            : Blend(0xFFF067, 0xFF8807, (y - 10) / 34);
            int color = Blend(rim, face, (-d - 2) / 2.2f);
            float shine = play ? Length((x - 18) * .54f, y - 13 - (x - 18) * .48f)
                               : Length((x - 20) * .55f, y - 15 + (x - 20) * .78f);
            return Blend(color, 0xFFFFE6, (2.2f - shine) * .65f);
        }

        static int Map(float x, float y)
        {
            // Folded parchment, green route and enamel pin.
            float pin = Min(Length(x - 36, y - 16) - 10, Triangle(y - 19, x - 36, 14, 7) - 2);
            if (pin < 1.8f)
            {
                if (pin > 0) return Outline;
                float hole = Length(x - 36, y - 16);
                if (hole < 4.5f) return hole < 3.4f ? 0xFFF4C2 : 0xAA2816;
                if (Length(x - 31, y - 10) < 1.7f) return 0xFFF5CC;
                return Blend(0xFF7841, 0xC5170B, (y - 7) / 16);
            }
            float u = x + (32 - x) * (y - 33) * .004f;
            int panel = u < 24 ? 0 : u < 41 ? 1 : 2;
            float t = (u - 7 - panel * 17) / 17;
            float v = y - (panel == 1 ? 13 + 7*t : 20 - 7*t);
            float edge = Min(Min(u - 7, 58 - u), Min(v, 34 - v));
            if (edge < -2.2f) return 0;
            if (edge < 0) return Outline;
            if (v > 31) return Shadow;
            if (edge < 1.8f || v > 29) return 0xFFB92B;
            if (Min(t,1-t) < .045f) return panel == 1 ? 0xB16825 : 0xFFFFCF;
            if (Abs(y - 37 - 4*(float)Sin(x*.22f)) < 2) return 0x278560;
            if (v < 4) return 0xFFFDC6;
            return Blend(0xFFEAB0, 0xCC791A, (panel == 1 ? .64f : .08f) + .38f * v / 31 - .25f*t);
        }

        static int Banner(float x, float y)
        {
            float finial = Length(x - 13, y - 10);
            if (finial < 7) return finial > 5.3f ? Outline :
                Blend(0xFFFAB0, 0xE36A03, Length(x - 11, y - 8) / 7);
            if (Abs(x - 13) < 5 && y > 8 && y < 59)
            {
                if (Abs(x - 13) > 3.4f || y > 57) return Outline;
                bool gold = y < 20 || Abs(y - 43) < 3 || y > 52;
                return Blend(gold ? 0xFFF471 : 0xEC9941, gold ? 0xEF7F06 : 0x964210, Abs(x - 11.7f) / 4);
            }
            float v = y - 12 + 3*(float)Sin((x - 17)*.14f);
            float edge = Min(Min(x - 16, 58 - x - Max(0, 10 - Abs(v - 15)*.68f)), Min(v, 30 - v));
            if (edge < -1.8f) return 0;
            if (edge < 0) return Outline;
            if (edge < 2.7f) return Blend(0xFFED76, 0xF39912, v/30);
            if (Abs(x - 32) + Abs(v - 15)*.78f < 7) return v < 15 ? 0xFFF5A0 : 0xFFC534;
            return Blend(0xFC4921, 0x9F0D0C, .36f - .42f*(float)Cos((x - 27)*.2f) + .25f*v/30);
        }
    }
}
