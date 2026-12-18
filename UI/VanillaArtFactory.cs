using UnityEngine;

namespace DiceomancerGamepad.UI
{
    /// <summary>
    /// Generates hand-crafted sprites matching Diceomancer's warm parchment,
    /// golden-orange border, and dark-brown ink outline aesthetic.
    /// </summary>
    public static class VanillaArtFactory
    {
        public static readonly Color InkDark = new Color(0.23f, 0.14f, 0.09f, 1f);        // #3B2417
        public static readonly Color BorderOrange = new Color(0.95f, 0.60f, 0.14f, 1f);   // #F29924
        public static readonly Color AccentOrange = new Color(0.94f, 0.48f, 0.12f, 1f);   // #F07A1F
        public static readonly Color PaperCream = new Color(0.98f, 0.96f, 0.92f, 1f);     // #FAF5EB
        public static readonly Color HeaderTaupe = new Color(0.92f, 0.89f, 0.86f, 1f);    // #EBE3DB
        public static readonly Color SubPanelPeach = new Color(0.99f, 0.92f, 0.88f, 1f);  // #FCEBE0
        public static readonly Color MutedBrown = new Color(0.55f, 0.44f, 0.36f, 1f);     // #8C705C

        private static Sprite _cardSprite;
        private static Sprite _subPanelSprite;
        private static Sprite _headerSprite;
        private static Sprite _buttonNormalSprite;
        private static Sprite _buttonHoverSprite;
        private static Sprite _checkboxOffSprite;
        private static Sprite _checkboxOnSprite;
        private static Sprite _sliderTrackSprite;
        private static Sprite _sliderFillSprite;
        private static Sprite _sliderKnobSprite;
        private static Sprite _topSLIconSprite;
        private static Sprite _topSLMapIconSprite;
        private static Sprite _pauseGamepadNormal;
        private static Sprite _pauseGamepadHover;
        private static Sprite _speechBubbleSprite;
        private static Sprite _promptRibbonSprite;

        public static Sprite GetVanillaCardSprite()
        {
            if (_cardSprite != null) return _cardSprite;
            const int s = 128;
            var tex = NewTex(s, s);
            float half = s * 0.5f - 2f;

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - s * 0.5f, y + 0.5f - s * 0.5f);
                    float dOuter = SdRoundBox(p, new Vector2(half, half), 18f);
                    float alpha = Mathf.Clamp01(0.5f - dOuter);
                    if (alpha <= 0.001f) { tex.SetPixel(x, y, Color.clear); continue; }

                    Color col = PaperCream;
                    if (dOuter > -3.2f)
                    {
                        col = InkDark;
                    }
                    else if (dOuter > -11.5f)
                    {
                        col = BorderOrange;
                    }
                    else if (dOuter > -14.2f)
                    {
                        col = InkDark;
                    }

                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            _cardSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(26, 26, 26, 26));
            return _cardSprite;
        }

        public static Sprite GetVanillaSubPanelSprite()
        {
            if (_subPanelSprite != null) return _subPanelSprite;
            _subPanelSprite = BuildRoundedPanel(64, 64, 14f, SubPanelPeach, new Color(0.88f, 0.78f, 0.71f, 1f), 2.0f, 18);
            return _subPanelSprite;
        }

        public static Sprite GetVanillaHeaderBannerSprite()
        {
            if (_headerSprite != null) return _headerSprite;
            _headerSprite = BuildRoundedPanel(64, 64, 16f, HeaderTaupe, new Color(0.84f, 0.79f, 0.75f, 0.8f), 1.5f, 18);
            return _headerSprite;
        }

        public static Sprite GetVanillaPillButtonSprite(bool hover)
        {
            if (hover && _buttonHoverSprite != null) return _buttonHoverSprite;
            if (!hover && _buttonNormalSprite != null) return _buttonNormalSprite;

            Color bg = hover ? new Color(1f, 0.90f, 0.74f, 1f) : PaperCream;
            Color edge = hover ? AccentOrange : new Color(0.76f, 0.66f, 0.58f, 1f);
            var sp = BuildRoundedPanel(64, 48, 18f, bg, edge, 2.2f, 20);
            if (hover) _buttonHoverSprite = sp; else _buttonNormalSprite = sp;
            return sp;
        }

        public static Sprite GetVanillaCheckboxSprite(bool isOn)
        {
            if (isOn && _checkboxOnSprite != null) return _checkboxOnSprite;
            if (!isOn && _checkboxOffSprite != null) return _checkboxOffSprite;

            const int s = 48;
            var tex = NewTex(s, s);
            Color bg = isOn ? BorderOrange : Color.white;
            Color rim = isOn ? AccentOrange : InkDark;

            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - s * 0.5f, y + 0.5f - s * 0.5f);
                    float d = SdRoundBox(p, new Vector2(19f, 19f), 7f);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f) { tex.SetPixel(x, y, Color.clear); continue; }
                    Color col = d > -2.6f ? rim : bg;
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }

            if (isOn)
            {
                DrawStroke(tex, new Vector2(13f, 24f), new Vector2(21f, 15f), 3.0f, Color.white);
                DrawStroke(tex, new Vector2(21f, 15f), new Vector2(35f, 33f), 3.0f, Color.white);
            }

            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            if (isOn) _checkboxOnSprite = sp; else _checkboxOffSprite = sp;
            return sp;
        }

        public static Sprite GetVanillaSliderTrackSprite()
        {
            if (_sliderTrackSprite != null) return _sliderTrackSprite;
            _sliderTrackSprite = BuildRoundedPanel(64, 24, 9f, Color.white, InkDark, 2.2f, 10);
            return _sliderTrackSprite;
        }

        public static Sprite GetVanillaSliderFillSprite()
        {
            if (_sliderFillSprite != null) return _sliderFillSprite;
            _sliderFillSprite = BuildRoundedPanel(64, 24, 9f, AccentOrange, InkDark, 1.8f, 10);
            return _sliderFillSprite;
        }

        public static Sprite GetVanillaSliderKnobSprite()
        {
            if (_sliderKnobSprite != null) return _sliderKnobSprite;
            const int s = 48;
            var tex = NewTex(s, s);
            Vector2 c = new Vector2(s * 0.5f, s * 0.5f);
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                    float alpha = Mathf.Clamp01(19f - dist);
                    if (alpha <= 0.001f) { tex.SetPixel(x, y, Color.clear); continue; }
                    Color col = dist > 15.2f ? InkDark : (dist < 10f ? PaperCream : BorderOrange);
                    col.a = alpha;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            _sliderKnobSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            return _sliderKnobSprite;
        }

        /// <summary>
        /// Hand-drawn style circular rewind/SL arrow matching top-bar gear/book/card/scroll icons.
        /// </summary>
        public static Sprite GetTopBarSLIconSprite()
        {
            if (_topSLIconSprite != null) return _topSLIconSprite;
            const int s = 96;
            var tex = NewTex(s, s);
            Vector2 c = new Vector2(s * 0.5f, s * 0.5f);

            // Outer dark ink outline pass, then cream/orange fill pass
            DrawArc(tex, c, 24f, 40f, 320f, 7.6f, InkDark);
            DrawArc(tex, c, 24f, 40f, 320f, 4.4f, PaperCream);
            DrawArc(tex, c, 24f, 195f, 320f, 4.4f, AccentOrange);

            // Counter-clockwise arrow head at top-right (around 45 deg)
            Vector2 tip = c + new Vector2(Mathf.Cos(42f * Mathf.Deg2Rad), Mathf.Sin(42f * Mathf.Deg2Rad)) * 24f;
            Vector2 a1 = tip + new Vector2(13f, -2f);
            Vector2 a2 = tip + new Vector2(1f, 14f);
            DrawStroke(tex, tip, a1, 5.8f, InkDark);
            DrawStroke(tex, tip, a2, 5.8f, InkDark);
            DrawStroke(tex, tip, a1, 3.0f, AccentOrange);
            DrawStroke(tex, tip, a2, 3.0f, AccentOrange);

            // Center dot / clock hand motif for "time rewind"
            DrawCircle(tex, c, 6.2f, InkDark);
            DrawCircle(tex, c, 3.5f, AccentOrange);

            tex.Apply();
            _topSLIconSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            return _topSLIconSprite;
        }

        /// <summary>
        /// Hand-drawn style map-pin + return arrow icon for "SL & Return to Map (Re-pick Node)".
        /// </summary>
        public static Sprite GetTopBarSLMapIconSprite()
        {
            if (_topSLMapIconSprite != null) return _topSLMapIconSprite;
            const int s = 96;
            var tex = NewTex(s, s);

            // Folded parchment map card on the bottom-left
            DrawRoundedBoxFill(tex, new Vector2(44f, 42f), new Vector2(26f, 20f), 6f, InkDark);
            DrawRoundedBoxFill(tex, new Vector2(44f, 42f), new Vector2(21.5f, 15.5f), 4f, PaperCream);
            // Vertical fold crease lines
            DrawStroke(tex, new Vector2(36f, 27f), new Vector2(36f, 57f), 1.8f, MutedBrown);
            DrawStroke(tex, new Vector2(52f, 27f), new Vector2(52f, 57f), 1.8f, MutedBrown);

            // Dotted route on map
            DrawCircle(tex, new Vector2(29f, 38f), 2.8f, InkDark);
            DrawCircle(tex, new Vector2(44f, 45f), 2.8f, AccentOrange);

            // Bold orange return/undo curved arrow hovering at top-right
            Vector2 arcCenter = new Vector2(58f, 60f);
            DrawArc(tex, arcCenter, 15f, -25f, 165f, 6.2f, InkDark);
            DrawArc(tex, arcCenter, 15f, -25f, 165f, 3.4f, AccentOrange);

            // Arrowhead pointing left-down back to map
            Vector2 tip = arcCenter + new Vector2(Mathf.Cos(165f * Mathf.Deg2Rad), Mathf.Sin(165f * Mathf.Deg2Rad)) * 15f;
            Vector2 a1 = tip + new Vector2(11f, 5f);
            Vector2 a2 = tip + new Vector2(4f, 12f);
            DrawStroke(tex, tip, a1, 5.2f, InkDark);
            DrawStroke(tex, tip, a2, 5.2f, InkDark);
            DrawStroke(tex, tip, a1, 2.6f, PaperCream);
            DrawStroke(tex, tip, a2, 2.6f, PaperCream);

            tex.Apply();
            _topSLMapIconSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            return _topSLMapIconSprite;
        }

        /// <summary>
        /// Hand-drawn Xbox gamepad icon styled like PauseMenu's cute ladybug ReportBugButton!
        /// </summary>
        public static Sprite GetPauseGamepadSprite(bool hover)
        {
            if (hover && _pauseGamepadHover != null) return _pauseGamepadHover;
            if (!hover && _pauseGamepadNormal != null) return _pauseGamepadNormal;

            const int s = 96;
            var tex = NewTex(s, s);
            Color bodyColor = hover ? new Color(1f, 0.95f, 0.84f, 1f) : PaperCream;
            Color gripColor = hover ? BorderOrange : AccentOrange;

            // Gamepad silhouette: two grips + center bridge (outline first, then fill)
            Vector2 leftGrip = new Vector2(30f, 37f);
            Vector2 rightGrip = new Vector2(66f, 37f);
            Vector2 leftTop = new Vector2(33f, 52f);
            Vector2 rightTop = new Vector2(63f, 52f);

            // Dark ink silhouette
            DrawCircle(tex, leftGrip, 17f, InkDark);
            DrawCircle(tex, rightGrip, 17f, InkDark);
            DrawCircle(tex, leftTop, 17.5f, InkDark);
            DrawCircle(tex, rightTop, 17.5f, InkDark);
            DrawRoundedBoxFill(tex, new Vector2(48f, 52f), new Vector2(22f, 15.5f), 6f, InkDark);

            // Inner colored body
            DrawCircle(tex, leftGrip, 13f, gripColor);
            DrawCircle(tex, rightGrip, 13f, gripColor);
            DrawCircle(tex, leftTop, 13.5f, bodyColor);
            DrawCircle(tex, rightTop, 13.5f, bodyColor);
            DrawRoundedBoxFill(tex, new Vector2(48f, 52f), new Vector2(18f, 11.5f), 5f, bodyColor);

            // D-Pad on left
            DrawStroke(tex, new Vector2(26f, 52f), new Vector2(38f, 52f), 2.5f, InkDark);
            DrawStroke(tex, new Vector2(32f, 46f), new Vector2(32f, 58f), 2.5f, InkDark);

            // 4 tiny Xbox face dots on right (A green, B red, X blue, Y yellow)
            DrawCircle(tex, new Vector2(64f, 47f), 3.0f, new Color(0.24f, 0.72f, 0.25f, 1f)); // A
            DrawCircle(tex, new Vector2(69f, 52f), 3.0f, new Color(0.86f, 0.23f, 0.23f, 1f)); // B
            DrawCircle(tex, new Vector2(59f, 52f), 3.0f, new Color(0.18f, 0.50f, 0.90f, 1f)); // X
            DrawCircle(tex, new Vector2(64f, 57f), 3.0f, new Color(0.94f, 0.73f, 0.08f, 1f)); // Y

            // Center Xbox Guide dot
            DrawCircle(tex, new Vector2(48f, 55f), 4.0f, InkDark);
            DrawCircle(tex, new Vector2(48f, 55f), 2.2f, AccentOrange);

            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
            if (hover) _pauseGamepadHover = sp; else _pauseGamepadNormal = sp;
            return sp;
        }

        public static Sprite GetSpeechBubbleSprite()
        {
            if (_speechBubbleSprite != null) return _speechBubbleSprite;
            _speechBubbleSprite = BuildRoundedPanel(64, 48, 12f, PaperCream, InkDark, 2.4f, 14);
            return _speechBubbleSprite;
        }

        /// <summary>
        /// Hand-drawn parchment ribbon with dark ink outline + golden-orange inner trim
        /// for HUD prompt pills (RollNumber hint above Mana bar, Card-Top actions, LB overlay).
        /// </summary>
        public static Sprite GetVanillaPromptRibbonSprite()
        {
            if (_promptRibbonSprite != null) return _promptRibbonSprite;
            const int w = 96, h = 64;
            var tex = NewTex(w, h);
            Vector2 half = new Vector2(w * 0.5f - 2f, h * 0.5f - 2f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f);
                    float d = SdRoundBox(p, half, 18f);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f) { tex.SetPixel(x, y, Color.clear); continue; }

                    Color col = new Color(PaperCream.r, PaperCream.g, PaperCream.b, 0.96f);
                    if (d > -2.4f)
                    {
                        col = InkDark;
                    }
                    else if (d > -6.0f)
                    {
                        col = BorderOrange;
                    }
                    else if (d > -7.5f)
                    {
                        col = new Color(InkDark.r, InkDark.g, InkDark.b, 0.45f);
                    }
                    else
                    {
                        // Subtle warm top-to-bottom parchment gradient
                        float grad = Mathf.InverseLerp(-half.y, half.y, p.y);
                        col = Color.Lerp(SubPanelPeach, PaperCream, 0.45f + grad * 0.55f);
                        col.a = 0.97f;
                    }

                    col.a *= alpha;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            _promptRibbonSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(24, 24, 24, 24));
            return _promptRibbonSprite;
        }

        private static Sprite BuildRoundedPanel(int w, int h, float radius, Color fill, Color border, float borderThick, int slice)
        {
            var tex = NewTex(w, h);
            Vector2 half = new Vector2(w * 0.5f - 1.5f, h * 0.5f - 1.5f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f - w * 0.5f, y + 0.5f - h * 0.5f);
                    float d = SdRoundBox(p, half, radius);
                    float alpha = Mathf.Clamp01(0.5f - d);
                    if (alpha <= 0.001f) { tex.SetPixel(x, y, Color.clear); continue; }
                    Color col = d > -borderThick ? border : fill;
                    col.a *= alpha;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
        }

        private static Texture2D NewTex(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color[] clear = new Color[w * h];
            tex.SetPixels(clear);
            return tex;
        }

        private static float SdRoundBox(Vector2 p, Vector2 b, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x), Mathf.Abs(p.y)) - b + new Vector2(r, r);
            return Mathf.Min(Mathf.Max(q.x, q.y), 0f) + new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude - r;
        }

        private static void DrawCircle(Texture2D tex, Vector2 c, float radius, Color col)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - radius - 2));
            int maxX = Mathf.Min(tex.width - 1, Mathf.CeilToInt(c.x + radius + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - radius - 2));
            int maxY = Mathf.Min(tex.height - 1, Mathf.CeilToInt(c.y + radius + 2));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float a = Mathf.Clamp01(radius + 0.6f - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c));
                    if (a > 0.001f) BlendPixel(tex, x, y, col, a);
                }
            }
        }

        private static void DrawRoundedBoxFill(Texture2D tex, Vector2 c, Vector2 half, float r, Color col)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - half.x - 2));
            int maxX = Mathf.Min(tex.width - 1, Mathf.CeilToInt(c.x + half.x + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - half.y - 2));
            int maxY = Mathf.Min(tex.height - 1, Mathf.CeilToInt(c.y + half.y + 2));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = SdRoundBox(new Vector2(x + 0.5f, y + 0.5f) - c, half, r);
                    float a = Mathf.Clamp01(0.5f - d);
                    if (a > 0.001f) BlendPixel(tex, x, y, col, a);
                }
            }
        }

        private static void DrawArc(Texture2D tex, Vector2 c, float radius, float startDeg, float endDeg, float halfThick, Color col)
        {
            int steps = 90;
            Vector2 prev = c + new Vector2(Mathf.Cos(startDeg * Mathf.Deg2Rad), Mathf.Sin(startDeg * Mathf.Deg2Rad)) * radius;
            for (int i = 1; i <= steps; i++)
            {
                float ang = Mathf.Lerp(startDeg, endDeg, (float)i / steps) * Mathf.Deg2Rad;
                Vector2 cur = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
                DrawStroke(tex, prev, cur, halfThick, col);
                prev = cur;
            }
        }

        private static void DrawStroke(Texture2D tex, Vector2 a, Vector2 b, float radius, Color col)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 2));
            int maxX = Mathf.Min(tex.width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 2));
            int maxY = Mathf.Min(tex.height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 2));
            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                    float aVal = Mathf.Clamp01(radius + 0.6f - Vector2.Distance(p, a + ab * t));
                    if (aVal > 0.001f) BlendPixel(tex, x, y, col, aVal);
                }
            }
        }

        private static void BlendPixel(Texture2D tex, int x, int y, Color src, float alpha)
        {
            float a = src.a * alpha;
            Color dst = tex.GetPixel(x, y);
            float outA = a + dst.a * (1f - a);
            if (outA <= 0.0001f) return;
            Color res = (src * a + dst * dst.a * (1f - a)) / outA;
            res.a = outA;
            tex.SetPixel(x, y, res);
        }
    }
}
