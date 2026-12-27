using UnityEngine;

namespace Duello
{
    /// Hunt / orta cag tarzi seffaf arka planli, dovme demir cerceveli ve cam tup efektli UI sprite ureticisi.
    public static class UiArt
    {
        static Sprite _barFrame;
        static Sprite _cardBg;
        static Sprite _slotBg;
        static Sprite _arrowUp;
        static Sprite _huntHpFrame;
        static Sprite _huntHpFill;
        static Sprite _huntStaminaFrame;
        static Sprite _huntStaminaFill;
        static Sprite _huntTickTab;

        public static Sprite BarFrame => _barFrame ??= BuildFrameSprite(128, 32, new Color(0.1f, 0.09f, 0.08f, 0.88f), new Color(0.68f, 0.56f, 0.34f, 0.95f), 2);
        public static Sprite CardBg => _cardBg ??= BuildFrameSprite(128, 128, new Color(0.08f, 0.08f, 0.09f, 0.90f), new Color(0.62f, 0.50f, 0.30f, 0.85f), 2);
        public static Sprite SlotBg => _slotBg ??= BuildFrameSprite(64, 64, new Color(0.11f, 0.10f, 0.10f, 0.82f), new Color(0.45f, 0.38f, 0.26f, 0.75f), 2);
        public static Sprite ArrowUp => _arrowUp ??= BuildChevronArrow(48, 32);

        // Hunt tarzi seffaf arka planli, dovme demir + 3 bolmeli cam tup Can & Stamina barlari
        public static Sprite HuntHpFrame => _huntHpFrame ??= BuildTubeFrame(560, 32, 3, true);
        public static Sprite HuntHpFill => _huntHpFill ??= BuildGlassLiquid(256, 20, new Color(0.88f, 0.07f, 0.07f), new Color(0.42f, 0.02f, 0.02f));
        public static Sprite HuntStaminaFrame => _huntStaminaFrame ??= BuildTubeFrame(460, 18, 1, false);
        public static Sprite HuntStaminaFill => _huntStaminaFill ??= BuildGlassLiquid(256, 12, new Color(0.95f, 0.72f, 0.14f), new Color(0.55f, 0.36f, 0.04f));
        public static Sprite HuntTickTab => _huntTickTab ??= BuildFrameSprite(40, 22, new Color(0.12f, 0.11f, 0.10f, 0.92f), new Color(0.28f, 0.25f, 0.20f, 0.95f), 1);

        static Sprite BuildTubeFrame(int w, int h, int segments, bool bigCaps)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var clear = new Color(0, 0, 0, 0);
            var ironDark = new Color(0.11f, 0.10f, 0.09f, 0.96f);
            var ironMid = new Color(0.24f, 0.22f, 0.20f, 0.98f);
            var ironHi = new Color(0.38f, 0.35f, 0.31f, 0.98f);
            var slotBg = new Color(0.05f, 0.03f, 0.03f, 0.82f);

            int capW = bigCaps ? 18 : 12;
            int borderY = bigCaps ? 5 : 3;

            for (int y = 0; y < h; y++)
            {
                float ny = (y / (float)(h - 1)) * 2f - 1f; // -1..1
                float absY = Mathf.Abs(ny);

                for (int x = 0; x < w; x++)
                {
                    // Iki uctaki metal vida/kapak basliklari
                    if (x < capW || x >= w - capW)
                    {
                        int lx = x < capW ? x : (w - 1 - x);
                        bool isKnob = lx < (bigCaps ? 7 : 4) && absY < 0.72f;
                        bool isNeck = lx >= (bigCaps ? 7 : 4) && absY < 0.42f;
                        if (isKnob || isNeck)
                        {
                            float sh = Mathf.Lerp(0.6f, 1.25f, 1f - absY);
                            tex.SetPixel(x, y, new Color(ironMid.r * sh, ironMid.g * sh, ironMid.b * sh, 0.98f));
                        }
                        else tex.SetPixel(x, y, clear);
                        continue;
                    }

                    // Ana demir govde (yuvarlatilmis koseler)
                    int innerX = x - capW;
                    int innerW = w - capW * 2;
                    bool topOrBot = y < borderY || y >= h - borderY;
                    bool leftOrRight = innerX < 5 || innerX >= innerW - 5;

                    // 3 bolme ayraclari
                    bool isDivider = false;
                    if (segments > 1)
                    {
                        for (int s = 1; s < segments; s++)
                        {
                            int dx = Mathf.RoundToInt(innerW * (s / (float)segments));
                            if (Mathf.Abs(innerX - dx) <= 2) { isDivider = true; break; }
                        }
                    }

                    if (topOrBot || leftOrRight || isDivider)
                    {
                        bool rim = y == borderY - 1 || y == h - borderY;
                        tex.SetPixel(x, y, rim ? ironHi : (y == 0 || y == h - 1 ? ironDark : ironMid));
                    }
                    else
                    {
                        tex.SetPixel(x, y, slotBg);
                    }
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildGlassLiquid(int w, int h, Color bright, Color dark)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float wave = Mathf.PerlinNoise(x * 0.08f, y * 0.25f) * 0.28f;
                    var col = Color.Lerp(dark, bright, Mathf.Clamp01(0.45f + v * 0.55f + wave - 0.14f));
                    // Cam parlama seridi (ustte ince parlak cizgi)
                    if (v > 0.72f && v < 0.88f)
                        col = Color.Lerp(col, new Color(1f, 0.92f, 0.85f, 1f), 0.42f);
                    // Alt golge
                    if (v < 0.18f)
                        col *= 0.55f;
                    col.a = 0.96f;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }

        static Sprite BuildFrameSprite(int w, int h, Color fill, Color border, int bw)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool outer = x < bw || x >= w - bw || y < bw || y >= h - bw;
                    bool innerLine = !outer && (x == bw || x == w - bw - 1 || y == bw || y == h - bw - 1);
                    if (outer)
                    {
                        float shade = Mathf.Lerp(0.72f, 1.15f, y / (float)(h - 1));
                        tex.SetPixel(x, y, new Color(border.r * shade, border.g * shade, border.b * shade, border.a));
                    }
                    else if (innerLine)
                        tex.SetPixel(x, y, new Color(0f, 0f, 0f, 0.65f));
                    else
                    {
                        float v = y / (float)(h - 1);
                        float g = Mathf.Lerp(0.82f, 1.08f, v);
                        tex.SetPixel(x, y, new Color(fill.r * g, fill.g * g, fill.b * g, fill.a));
                    }
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(bw + 2, bw + 2, bw + 2, bw + 2));
        }

        static Sprite BuildChevronArrow(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                float ny = y / (float)(h - 1);
                for (int x = 0; x < w; x++)
                {
                    float nx = Mathf.Abs((x / (float)(w - 1)) * 2f - 1f);
                    float topEdge = 1f - nx;
                    float botEdge = 0.42f - nx * 0.85f;
                    bool inside = ny <= topEdge && ny >= botEdge && ny >= 0.05f;
                    tex.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        }
    }
}
