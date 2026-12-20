using System.Collections.Generic;
using UnityEngine;

namespace DiceomancerGamepad.UI
{
    public enum XboxIcon
    {
        A,
        B,
        X,
        Y,
        LB,
        RB,
        LT,
        RT,
        LS,
        RS,
        DPad,
        DPadLR,
        DPadUD,
        Menu,
        View,
        DPadUp
    }

    /// <summary>
    /// Procedurally generates crisp, anti-aliased Xbox controller icon sprites
    /// so zero external asset bundles are required.
    /// </summary>
    public static class XboxIconFactory
    {
        private static readonly Dictionary<XboxIcon, Sprite> Cache = new Dictionary<XboxIcon, Sprite>();
        private static Sprite _focusFrameSprite;
        private static Sprite _pillBgSprite;
        private static Sprite _cursorSprite;
        private static Sprite _radialRingSprite;
        private static Sprite _circleBackdropSprite;

        // Authentic Xbox face button palette
        private static readonly Color ColorA = new Color(0.24f, 0.72f, 0.25f, 1f);
        private static readonly Color ColorB = new Color(0.86f, 0.23f, 0.23f, 1f);
        private static readonly Color ColorX = new Color(0.18f, 0.50f, 0.90f, 1f);
        private static readonly Color ColorY = new Color(0.94f, 0.73f, 0.08f, 1f);
        private static readonly Color ColorDarkBody = new Color(0.14f, 0.15f, 0.18f, 0.96f);
        private static readonly Color ColorBorderLight = new Color(0.92f, 0.94f, 0.98f, 0.95f);

        public static Sprite GetIcon(XboxIcon icon)
        {
            if (Cache.TryGetValue(icon, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Sprite created = icon switch
            {
                XboxIcon.A => BuildFaceButton(ColorA, "A"),
                XboxIcon.B => BuildFaceButton(ColorB, "B"),
                XboxIcon.X => BuildFaceButton(ColorX, "X"),
                XboxIcon.Y => BuildFaceButton(ColorY, "Y"),
                XboxIcon.LB => BuildPillButton("LB", false),
                XboxIcon.RB => BuildPillButton("RB", false),
                XboxIcon.LT => BuildPillButton("LT", true),
                XboxIcon.RT => BuildPillButton("RT", true),
                XboxIcon.LS => BuildStickButton("L"),
                XboxIcon.RS => BuildStickButton("R"),
                XboxIcon.DPad => BuildDPadIcon(true, true),
                XboxIcon.DPadLR => BuildDPadIcon(true, false),
                XboxIcon.DPadUD => BuildDPadIcon(false, true),
                XboxIcon.DPadUp => BuildDPadIcon(false, true, upOnly: true),
                XboxIcon.Menu => BuildMenuIcon(),
                XboxIcon.View => BuildViewIcon(),
                _ => BuildFaceButton(ColorA, "A")
            };

            Cache[icon] = created;
            return created;
        }

        public static Sprite GetFocusFrameSprite()
        {
            if (_focusFrameSprite != null) return _focusFrameSprite;

            const int size = 128;
            var tex = CreateTex(size, size);
            Color gold = new Color(1f, 0.84f, 0.24f, 1f);
            Color glow = new Color(1f, 0.92f, 0.55f, 0.35f);

            int cornerLen = 28;
            int thick = 6;
            int pad = 4;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool inOuter = x >= pad && x < size - pad && y >= pad && y < size - pad;
                    bool inInner = x >= pad + thick && x < size - pad - thick && y >= pad + thick && y < size - pad - thick;
                    bool onBorder = inOuter && !inInner;

                    bool nearLeft = x < pad + cornerLen;
                    bool nearRight = x >= size - pad - cornerLen;
                    bool nearBottom = y < pad + cornerLen;
                    bool nearTop = y >= size - pad - cornerLen;

                    bool isCorner = (nearLeft || nearRight) && (nearBottom || nearTop);

                    if (onBorder && isCorner)
                    {
                        tex.SetPixel(x, y, gold);
                    }
                    else if (onBorder && ((x == pad + 2 || x == size - pad - 3) || (y == pad + 2 || y == size - pad - 3)))
                    {
                        tex.SetPixel(x, y, glow);
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }

            tex.Apply();
            // 9-slice with 36px borders so corners stay sharp at any card/button size!
            _focusFrameSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(36, 36, 36, 36));
            return _focusFrameSprite;
        }

        public static Sprite GetPillBgSprite()
        {
            if (_pillBgSprite != null) return _pillBgSprite;

            const int w = 64, h = 64;
            var tex = CreateTex(w, h);
            float r = 16f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = SdRoundedBox(new Vector2(x - w * 0.5f + 0.5f, y - h * 0.5f + 0.5f), new Vector2(w * 0.5f - 2f, h * 0.5f - 2f), r);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    float border = Mathf.Clamp01(1.8f - Mathf.Abs(d + 1f));
                    Color body = new Color(0.08f, 0.09f, 0.12f, 0.88f * alpha);
                    Color edge = new Color(0.88f, 0.78f, 0.52f, 0.45f * border * alpha);
                    tex.SetPixel(x, y, Color.Lerp(body, edge, edge.a));
                }
            }

            tex.Apply();
            _pillBgSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(20, 20, 20, 20));
            return _pillBgSprite;
        }

        public static Sprite GetRadialRingSprite()
        {
            if (_radialRingSprite != null) return _radialRingSprite;
            const int size = 128;
            var tex = CreateTex(size, size);
            Vector2 c = new Vector2(size * 0.5f, size * 0.5f);
            float outerR = 58f;
            float innerR = 45f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float outerA = Mathf.Clamp01(outerR + 0.8f - dist);
                    float innerA = Mathf.Clamp01(dist - (innerR - 0.8f));
                    float a = Mathf.Min(outerA, innerA);
                    tex.SetPixel(x, y, a > 0.001f ? new Color(1f, 1f, 1f, a) : Color.clear);
                }
            }
            tex.Apply();
            _radialRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _radialRingSprite;
        }

        public static Sprite GetCircleBackdropSprite()
        {
            if (_circleBackdropSprite != null) return _circleBackdropSprite;
            const int size = 128;
            var tex = CreateTex(size, size);
            Vector2 c = new Vector2(size * 0.5f, size * 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float a = Mathf.Clamp01(60f - dist);
                    if (a <= 0.001f) { tex.SetPixel(x, y, Color.clear); continue; }
                    float rim = Mathf.Clamp01(2.5f - Mathf.Abs(dist - 58f));
                    Color col = new Color(0.08f, 0.09f, 0.12f, 0.90f * a);
                    col = Color.Lerp(col, new Color(0.95f, 0.78f, 0.38f, 0.55f * a), rim);
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            _circleBackdropSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _circleBackdropSprite;
        }

        public static Sprite GetCursorSprite()
        {
            if (_cursorSprite != null) return _cursorSprite;

            const int size = 64;
            var tex = CreateTex(size, size);
            Vector2 c = new Vector2(size * 0.5f, size * 0.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float ring = Mathf.Clamp01(2.2f - Mathf.Abs(dist - 16f));
                    float outerDark = Mathf.Clamp01(3.8f - Mathf.Abs(dist - 16f));
                    float dot = Mathf.Clamp01(4.2f - dist);

                    Color col = Color.clear;
                    if (outerDark > 0f)
                        col = new Color(0.05f, 0.05f, 0.08f, 0.85f * outerDark);
                    if (ring > 0f)
                        col = Color.Lerp(col, new Color(1f, 0.88f, 0.35f, 1f), ring);
                    if (dot > 0f)
                        col = Color.Lerp(col, Color.white, dot);

                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            _cursorSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return _cursorSprite;
        }

        private static Sprite BuildFaceButton(Color mainColor, string letter)
        {
            const int size = 64;
            var tex = CreateTex(size, size);
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            float radius = size * 0.44f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                    float d = p.magnitude - radius;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    // Subtle glossy shading
                    float shade = Mathf.Clamp01(0.85f + (p.y / radius) * 0.22f);
                    Color fill = new Color(
                        Mathf.Clamp01(mainColor.r * shade),
                        Mathf.Clamp01(mainColor.g * shade),
                        Mathf.Clamp01(mainColor.b * shade),
                        alpha);

                    // Crisp dark rim + subtle inner highlight
                    if (d > -3.2f)
                    {
                        float rim = Mathf.Clamp01((d + 3.2f) / 1.5f);
                        fill = Color.Lerp(fill, new Color(0.08f, 0.09f, 0.11f, alpha), rim * 0.85f);
                    }

                    tex.SetPixel(x, y, fill);
                }
            }

            DrawString(tex, letter, size * 0.5f, size * 0.5f, 22f, 4.4f, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite BuildPillButton(string label, bool isTrigger)
        {
            const int w = 88, h = 56;
            var tex = CreateTex(w, h);
            Vector2 half = new Vector2(w * 0.44f, h * 0.40f);
            float r = isTrigger ? 18f : 14f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f);
                    float d = SdRoundedBox(p, half, r);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color col = ColorDarkBody;
                    if (isTrigger)
                    {
                        col = new Color(0.20f, 0.22f, 0.28f, 0.96f);
                    }
                    col.a *= alpha;

                    float border = Mathf.Clamp01(1.5f - Mathf.Abs(d + 1.8f));
                    col = Color.Lerp(col, new Color(ColorBorderLight.r, ColorBorderLight.g, ColorBorderLight.b, alpha), border * 0.85f);
                    tex.SetPixel(x, y, col);
                }
            }

            DrawString(tex, label, w * 0.5f, h * 0.5f, 18f, 3.4f, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite BuildStickButton(string letter)
        {
            const int size = 64;
            var tex = CreateTex(size, size);
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                    float dist = p.magnitude;
                    float outerAlpha = Mathf.Clamp01(27f - dist);
                    if (outerAlpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    Color col = ColorDarkBody;
                    col.a = outerAlpha * 0.96f;

                    float outerRing = Mathf.Clamp01(1.8f - Mathf.Abs(dist - 24.5f));
                    float innerRing = Mathf.Clamp01(1.5f - Mathf.Abs(dist - 17.5f));
                    col = Color.Lerp(col, new Color(0.88f, 0.90f, 0.95f, outerAlpha), Mathf.Max(outerRing * 0.9f, innerRing * 0.45f));
                    tex.SetPixel(x, y, col);
                }
            }

            DrawString(tex, letter, size * 0.5f, size * 0.5f, 18f, 3.6f, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite BuildDPadIcon(bool highlightLR, bool highlightUD, bool upOnly = false)
        {
            const int size = 64;
            var tex = CreateTex(size, size);
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                    float dH = SdRoundedBox(p, new Vector2(24f, 8.5f), 3f);
                    float dV = SdRoundedBox(p, new Vector2(8.5f, 24f), 3f);
                    float d = Mathf.Min(dH, dV);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    bool isHorizArm = Mathf.Abs(p.x) > 8.5f && Mathf.Abs(p.y) <= 8.5f;
                    bool isVertArm = Mathf.Abs(p.y) > 8.5f && Mathf.Abs(p.x) <= 8.5f;
                    Color col = ColorDarkBody;
                    if (isHorizArm && highlightLR) col = new Color(0.95f, 0.95f, 0.98f, 1f);
                    else if (isVertArm && highlightUD && (!upOnly || p.y > 0f)) col = new Color(0.95f, 0.95f, 0.98f, 1f);
                    else col = new Color(0.28f, 0.30f, 0.36f, 1f);

                    float border = Mathf.Clamp01(1.5f - Mathf.Abs(d + 1.2f));
                    col = Color.Lerp(col, new Color(0.08f, 0.09f, 0.12f, 1f), border * 0.7f);
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite BuildMenuIcon()
        {
            const int size = 64;
            var tex = CreateTex(size, size);
            DrawCircleBackground(tex, size);

            // Three horizontal hamburger bars
            DrawSegment(tex, new Vector2(20, 41), new Vector2(44, 41), 2.5f, Color.white);
            DrawSegment(tex, new Vector2(20, 32), new Vector2(44, 32), 2.5f, Color.white);
            DrawSegment(tex, new Vector2(20, 23), new Vector2(44, 23), 2.5f, Color.white);

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite BuildViewIcon()
        {
            const int size = 64;
            var tex = CreateTex(size, size);
            DrawCircleBackground(tex, size);

            // Overlapping two-window View symbol
            DrawRectOutline(tex, 19, 27, 34, 42, 2.2f, Color.white);
            DrawRectOutline(tex, 29, 20, 45, 35, 2.2f, Color.white);

            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void DrawCircleBackground(Texture2D tex, int size)
        {
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            float radius = size * 0.42f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center) - radius;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }
                    Color col = ColorDarkBody;
                    float border = Mathf.Clamp01(1.6f - Mathf.Abs(d + 1.6f));
                    col = Color.Lerp(col, ColorBorderLight, border * 0.85f);
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }
        }

        private static Texture2D CreateTex(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            return tex;
        }

        private static float SdRoundedBox(Vector2 p, Vector2 b, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - b + new Vector2(r, r);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - r;
        }

        private static void DrawRectOutline(Texture2D tex, float x0, float y0, float x1, float y1, float halfThick, Color color)
        {
            DrawSegment(tex, new Vector2(x0, y0), new Vector2(x1, y0), halfThick, color);
            DrawSegment(tex, new Vector2(x1, y0), new Vector2(x1, y1), halfThick, color);
            DrawSegment(tex, new Vector2(x1, y1), new Vector2(x0, y1), halfThick, color);
            DrawSegment(tex, new Vector2(x0, y1), new Vector2(x0, y0), halfThick, color);
        }

        private static void DrawString(Texture2D tex, string text, float cx, float cy, float charHeight, float strokeWidth, Color color)
        {
            float charWidth = charHeight * 0.68f;
            float spacing = charHeight * 0.26f;
            float totalW = text.Length * charWidth + (text.Length - 1) * spacing;
            float startX = cx - totalW * 0.5f;

            for (int i = 0; i < text.Length; i++)
            {
                float x = startX + i * (charWidth + spacing) + charWidth * 0.5f;
                DrawGlyph(tex, text[i], x, cy, charWidth * 0.5f, charHeight * 0.5f, strokeWidth * 0.5f, color);
            }
        }

        private static void DrawGlyph(Texture2D tex, char ch, float cx, float cy, float hw, float hh, float r, Color col)
        {
            switch (ch)
            {
                case 'A':
                    DrawSegment(tex, new Vector2(cx - hw, cy - hh), new Vector2(cx, cy + hh), r, col);
                    DrawSegment(tex, new Vector2(cx, cy + hh), new Vector2(cx + hw, cy - hh), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.58f, cy - hh * 0.25f), new Vector2(cx + hw * 0.58f, cy - hh * 0.25f), r * 0.9f, col);
                    break;
                case 'B':
                    DrawSegment(tex, new Vector2(cx - hw * 0.8f, cy - hh), new Vector2(cx - hw * 0.8f, cy + hh), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.8f, cy + hh), new Vector2(cx + hw * 0.45f, cy + hh), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.45f, cy + hh), new Vector2(cx + hw * 0.78f, cy + hh * 0.52f), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.78f, cy + hh * 0.52f), new Vector2(cx + hw * 0.40f, cy + hh * 0.05f), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.8f, cy + hh * 0.05f), new Vector2(cx + hw * 0.52f, cy + hh * 0.05f), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.52f, cy + hh * 0.05f), new Vector2(cx + hw * 0.85f, cy - hh * 0.48f), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.85f, cy - hh * 0.48f), new Vector2(cx + hw * 0.48f, cy - hh), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.8f, cy - hh), new Vector2(cx + hw * 0.48f, cy - hh), r, col);
                    break;
                case 'X':
                    DrawSegment(tex, new Vector2(cx - hw * 0.85f, cy + hh), new Vector2(cx + hw * 0.85f, cy - hh), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.85f, cy - hh), new Vector2(cx + hw * 0.85f, cy + hh), r, col);
                    break;
                case 'Y':
                    DrawSegment(tex, new Vector2(cx - hw * 0.9f, cy + hh), new Vector2(cx, cy + hh * 0.02f), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.9f, cy + hh), new Vector2(cx, cy + hh * 0.02f), r, col);
                    DrawSegment(tex, new Vector2(cx, cy + hh * 0.02f), new Vector2(cx, cy - hh), r, col);
                    break;
                case 'L':
                    DrawSegment(tex, new Vector2(cx - hw * 0.65f, cy + hh), new Vector2(cx - hw * 0.65f, cy - hh), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.65f, cy - hh), new Vector2(cx + hw * 0.75f, cy - hh), r, col);
                    break;
                case 'R':
                    DrawSegment(tex, new Vector2(cx - hw * 0.75f, cy - hh), new Vector2(cx - hw * 0.75f, cy + hh), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.75f, cy + hh), new Vector2(cx + hw * 0.45f, cy + hh), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.45f, cy + hh), new Vector2(cx + hw * 0.75f, cy + hh * 0.45f), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.75f, cy + hh * 0.45f), new Vector2(cx + hw * 0.40f, cy), r, col);
                    DrawSegment(tex, new Vector2(cx - hw * 0.75f, cy), new Vector2(cx + hw * 0.40f, cy), r, col);
                    DrawSegment(tex, new Vector2(cx + hw * 0.05f, cy), new Vector2(cx + hw * 0.80f, cy - hh), r, col);
                    break;
                case 'T':
                    DrawSegment(tex, new Vector2(cx - hw * 0.85f, cy + hh), new Vector2(cx + hw * 0.85f, cy + hh), r, col);
                    DrawSegment(tex, new Vector2(cx, cy + hh), new Vector2(cx, cy - hh), r, col);
                    break;
            }
        }

        private static void DrawSegment(Texture2D tex, Vector2 a, Vector2 b, float radius, Color col)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 2));
            int maxX = Mathf.Min(tex.width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 2));
            int maxY = Mathf.Min(tex.height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 2));

            Vector2 ab = b - a;
            float abLenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq);
                    float dist = Vector2.Distance(p, a + ab * t);
                    float alpha = Mathf.Clamp01(radius + 0.7f - dist);
                    if (alpha > 0.001f)
                    {
                        Color dst = tex.GetPixel(x, y);
                        float outA = Mathf.Max(dst.a, alpha * col.a);
                        Color blended = Color.Lerp(dst, col, alpha * col.a);
                        blended.a = outA;
                        tex.SetPixel(x, y, blended);
                    }
                }
            }
        }
    }
}
