// UiKit.cs - shared NGUI widget builders for UI mods (Common layer).
//
// Encodes the layout/interaction recipes proven by ModManager's in-game
// settings-style panel:
//   * cached solid white texture (zero Texture2D leaks)
//   * procedural SDF 9-slice rounded rectangles & borders (aspect-ratio-independent,
//     uniform circular corners at any width/height, runtime tintable via RoundRef)
//   * supersampled 96x96 rounded checkbox with smooth calligraphic cinnabar checkmark
//     (+ core-locked gold variant)
//   * native UISettingAtlas sliders & hover-glow confirm buttons (with safe fallbacks)
//   * game-style label shadow/gradient, uvRect texture crops, hover tinting, and
//     clipped drag/wheel scroll areas with rounded capsule scrollbars.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace WuxiaMod
{
    // Handle for a 9-slice rounded solid or 8-slice rounded frame so colors can be
    // dynamically updated (hover, selected, dirty/default state) with zero rebuilds.
    public sealed class RoundRef
    {
        public GameObject Root;
        public readonly List<object> Widgets = new List<object>();

        public void SetColor(Color c)
        {
            for (int i = 0; i < Widgets.Count; i++)
                if (Widgets[i] != null) Ngui.SetColor(Widgets[i], c);
        }
    }

    public sealed class ScrollBarRef
    {
        public GameObject Root;
        public GameObject Track;
        public GameObject Thumb;
        public GameObject ThumbTop, ThumbMid, ThumbBot;
        public object ThumbTopW, ThumbMidW, ThumbBotW;
        public float TrackHeight;
        public float ViewHeight;
        public float MinThumbHeight = 36f;

        public void SetThumbColor(Color c)
        {
            if (ThumbTopW != null) Ngui.SetColor(ThumbTopW, c);
            if (ThumbMidW != null) Ngui.SetColor(ThumbMidW, c);
            if (ThumbBotW != null) Ngui.SetColor(ThumbBotW, c);
        }

        public void Sync(float scrollY, float maxY)
        {
            if (Root == null) return;
            bool show = maxY > 1f;
            if (Root.activeSelf != show) Root.SetActive(show);
            if (!show || Thumb == null || ThumbMidW == null) return;

            float total = ViewHeight + maxY;
            float ratio = total > 0f ? Mathf.Clamp01(ViewHeight / total) : 1f;
            float thumbH = Mathf.Max(MinThumbHeight, TrackHeight * ratio);
            if (thumbH > TrackHeight) thumbH = TrackHeight;
            int ih = ((int)thumbH) & ~1;
            if (ih < 12) ih = 12;

            float travel = Mathf.Max(0f, TrackHeight - ih);
            float t = maxY > 0f ? Mathf.Clamp01(scrollY / maxY) : 0f;
            float cy = (TrackHeight - ih) * 0.5f - t * travel;
            Thumb.transform.localPosition = new Vector3(0f, cy, 0f);

            int cap = 4;
            int midH = Math.Max(2, ih - cap * 2);
            Ngui.Set(ThumbMidW, "mHeight", midH);
            Ngui.MarkChanged(ThumbMidW);
            if (ThumbTop != null) ThumbTop.transform.localPosition = new Vector3(0f, midH * 0.5f + cap * 0.5f, 0f);
            if (ThumbBot != null) ThumbBot.transform.localPosition = new Vector3(0f, -(midH * 0.5f + cap * 0.5f), 0f);
        }
    }

    public static class UiKit
    {
        // Palette sampled from the game's GameSetting page (see ui-style.md §3).
        public static readonly Color Teal = new Color(0.055f, 0.430f, 0.485f, 1f);
        public static readonly Color TealBright = new Color(0.14f, 0.64f, 0.70f, 1f);
        public static readonly Color Blue = new Color(0.396f, 0.557f, 0.906f, 1f);
        public static readonly Color Gold = new Color(0.88f, 0.78f, 0.48f, 1f);
        public static readonly Color Ink = new Color(0.04f, 0.07f, 0.09f, 1f);
        public static readonly Color CardBg = new Color(0.025f, 0.055f, 0.075f, 0.64f);
        public static readonly Color GreenOuter = new Color(0.15f, 0.37f, 0.25f, 1f);
        public static readonly Color GreenInner = new Color(0.09f, 0.24f, 0.16f, 1f);
        public static readonly Color GreenHoverOuter = new Color(0.22f, 0.52f, 0.35f, 1f);
        public static readonly Color GreenHoverInner = new Color(0.14f, 0.36f, 0.24f, 1f);

        static Texture2D whiteTex;
        static Texture2D circleTex;
        static Texture2D spinnerTex;
        static readonly Dictionary<int, Texture2D> roundFillCache = new Dictionary<int, Texture2D>();
        static readonly Dictionary<int, Texture2D> roundBorderCache = new Dictionary<int, Texture2D>();
        static Texture2D checkOffTex, checkOnTex, checkLockedTex;
        static Texture2D sliderFillTex, sliderThumbTex;
        static object settingAtlas;

        // ---------------------------------------------------------------- procedural SDF textures

        static Texture2D WhiteTex()
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                whiteTex.hideFlags = HideFlags.HideAndDontSave;
                Color[] px = new Color[] { Color.white, Color.white, Color.white, Color.white };
                whiteTex.SetPixels(px);
                whiteTex.Apply();
            }
            return whiteTex;
        }

        // Smooth 32x32 anti-aliased white circle (tinted via mColor for dots/badges).
        public static Texture2D CircleTex()
        {
            if (circleTex != null) return circleTex;
            const int S = 32;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            float c = (S - 1) * 0.5f;
            float r = S * 0.5f - 1.5f;
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = x - c, dy = y - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float a = Mathf.Clamp01(0.5f - dist / 1.4f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }
            t.SetPixels(px);
            t.Apply();
            circleTex = t;
            return circleTex;
        }

        // Signed distance to axis-aligned rounded box centered at origin with half-extents (hx, hy) and radius r.
        static float SdfRoundBox(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - (hx - r);
            float qy = Mathf.Abs(py) - (hy - r);
            float ox = qx > 0f ? qx : 0f;
            float oy = qy > 0f ? qy : 0f;
            float outside = Mathf.Sqrt(ox * ox + oy * oy);
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - r;
        }

        // Distance from point P to segment AB, plus parameter t in [0, 1] along AB.
        static float DistSegment(float px, float py, float ax, float ay, float bx, float by, out float t)
        {
            float abx = bx - ax, aby = by - ay;
            float lenSq = abx * abx + aby * aby;
            t = lenSq > 1e-6f ? Mathf.Clamp01(((px - ax) * abx + (py - ay) * aby) / lenSq) : 0f;
            float cx = ax + t * abx;
            float cy = ay + t * aby;
            float dx = px - cx, dy = py - cy;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        // Distance from point P to quadratic Bezier (A, B, C) via 12-segment polyline + parameter t.
        static float DistQuadBezier(float px, float py, float ax, float ay, float bx, float by, float cx, float cy, out float bestT)
        {
            const int Steps = 14;
            float minD = 1e9f;
            bestT = 0f;
            float prevX = ax, prevY = ay;
            for (int i = 1; i <= Steps; i++)
            {
                float u1 = (float)i / Steps;
                float inv = 1f - u1;
                float curX = inv * inv * ax + 2f * inv * u1 * bx + u1 * u1 * cx;
                float curY = inv * inv * ay + 2f * inv * u1 * by + u1 * u1 * cy;
                float segT;
                float d = DistSegment(px, py, prevX, prevY, curX, curY, out segT);
                if (d < minD)
                {
                    minD = d;
                    bestT = ((i - 1) + segT) / Steps;
                }
                prevX = curX;
                prevY = curY;
            }
            return minD;
        }

        // 48x48 抗锯齿青玉渐变缺口圆环贴图（供 Loading 态平滑旋转，白色通道可经 mColor 自由着色）。
        public static Texture2D SpinnerTex()
        {
            if (spinnerTex != null) return spinnerTex;
            const int S = 48;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            float c = (S - 1) * 0.5f;
            float outerR = 20.5f;
            float innerR = 15.0f;
            float midR = (outerR + innerR) * 0.5f;
            float halfW = (outerR - innerR) * 0.5f;
            // 弧长 275 度（从 0 到 275° 渐变显影，头部带圆润端点）
            float arcRad = 275f * Mathf.Deg2Rad;
            float headX = midR * Mathf.Cos(arcRad);
            float headY = midR * Mathf.Sin(arcRad);

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = x - c, dy = y - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float ringSdf = Mathf.Abs(dist - midR) - halfW;
                    float ringA = Mathf.Clamp01(0.5f - ringSdf / 1.35f);

                    float ang = Mathf.Atan2(dy, dx);
                    if (ang < 0f) ang += Mathf.PI * 2f;

                    float a = 0f;
                    if (ang <= arcRad)
                    {
                        float tGrad = ang / arcRad;
                        a = ringA * (0.06f + 0.94f * tGrad * tGrad);
                    }
                    // 头部圆帽平滑收口
                    float hdx = dx - headX, hdy = dy - headY;
                    float capDist = Mathf.Sqrt(hdx * hdx + hdy * hdy) - halfW;
                    float capA = Mathf.Clamp01(0.5f - capDist / 1.35f);
                    if (capA > a) a = capA;

                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            }
            t.SetPixels(px);
            t.Apply();
            spinnerTex = t;
            return spinnerTex;
        }

        // 原生 UITexture Sliced 九宫格专用 SDF 实心圆角贴图：尺寸 (2*b+6)x(2*b+6)，1:1 像素精准圆角且零双线性渗色。
        static Texture2D RoundFillTexFor(int r, int b)
        {
            int key = (r << 8) | b;
            Texture2D cached;
            if (roundFillCache.TryGetValue(key, out cached) && cached != null) return cached;

            int s = b * 2 + 6;
            Texture2D t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[s * s];
            float c = (s - 1) * 0.5f;
            float half = s * 0.5f - 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float d = SdfRoundBox(x - c, y - c, half, half, (float)r);
                    float a = Mathf.Clamp01(0.5f - d / 1.15f);
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            t.SetPixels(px);
            t.Apply();
            roundFillCache[key] = t;
            return t;
        }

        // 原生 UITexture Sliced 九宫格专用 SDF 空心圆角边框贴图（中心全透明，配合 centerType=Invisible）。
        static Texture2D RoundBorderTexFor(int r, int b, int thickness)
        {
            int th = Mathf.Clamp(thickness, 1, Math.Max(1, r - 1));
            int key = (r << 12) | (b << 4) | th;
            Texture2D cached;
            if (roundBorderCache.TryGetValue(key, out cached) && cached != null) return cached;

            int s = b * 2 + 6;
            Texture2D t = new Texture2D(s, s, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[s * s];
            float c = (s - 1) * 0.5f;
            float half = s * 0.5f - 0.5f;
            float innerHalf = half - (float)th;
            float innerR = Mathf.Max(0f, (float)r - (float)th);
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = x - c, dy = y - c;
                    float dOut = SdfRoundBox(dx, dy, half, half, (float)r);
                    float dIn = SdfRoundBox(dx, dy, innerHalf, innerHalf, innerR);
                    float aOut = Mathf.Clamp01(0.5f - dOut / 1.15f);
                    float aIn = Mathf.Clamp01(0.5f - dIn / 1.15f);
                    float a = Mathf.Clamp01(aOut * (1f - aIn));
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            t.SetPixels(px);
            t.Apply();
            roundBorderCache[key] = t;
            return t;
        }

        // Supersampled 96x96 rounded checkbox textures (unchecked / checked vermilion / locked core gold).
        static void EnsureCheckTextures()
        {
            if (checkOffTex != null && checkOnTex != null && checkLockedTex != null) return;
            checkOffTex = BuildCheckTex(false, false);
            checkOnTex = BuildCheckTex(true, false);
            checkLockedTex = BuildCheckTex(true, true);
        }

        static Color AlphaOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA <= 1e-5f) return new Color(0f, 0f, 0f, 0f);
            float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA;
            float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA;
            float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA;
            return new Color(r, g, b, outA);
        }

        static float CheckStrokeAlpha(float x, float y, out float sheen)
        {
            // Left downward stroke (25, 50) -> (42, 31) with smooth brush weight
            float t1;
            float d1 = DistSegment(x, y, 25f, 51f, 42f, 30f, out t1);
            float r1 = Mathf.Lerp(4.6f, 5.8f, t1);
            float sdf1 = d1 - r1;

            // Right sweeping upward calligraphic curve (42, 30) -> control (56, 48) -> tip (74, 69)
            float t2;
            float d2 = DistQuadBezier(x, y, 42f, 30f, 55f, 47f, 74f, 69f, out t2);
            float r2 = Mathf.Lerp(5.8f, 3.3f, t2 * t2);
            float sdf2 = d2 - r2;

            float sdf = Mathf.Min(sdf1, sdf2);
            sheen = Mathf.Clamp01((-sdf) / 4.2f);
            return Mathf.Clamp01(0.5f - sdf / 1.45f);
        }

        static Texture2D BuildCheckTex(bool isChecked, bool isLocked)
        {
            const int S = 96;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];

            float c = (S - 1) * 0.5f;
            float boxHalf = 38f;
            float boxR = 14f;
            float borderW = 4.6f;

            // Box palette
            Color bgTop = isLocked
                ? new Color(0.11f, 0.12f, 0.10f, 0.80f)
                : (isChecked ? new Color(0.06f, 0.21f, 0.24f, 0.88f) : new Color(0.03f, 0.09f, 0.12f, 0.74f));
            Color bgBot = isLocked
                ? new Color(0.07f, 0.08f, 0.07f, 0.84f)
                : (isChecked ? new Color(0.03f, 0.13f, 0.16f, 0.92f) : new Color(0.02f, 0.06f, 0.08f, 0.80f));
            Color bdTop = isLocked
                ? new Color(0.68f, 0.58f, 0.34f, 0.85f)
                : (isChecked ? new Color(0.16f, 0.66f, 0.72f, 1f) : new Color(0.10f, 0.50f, 0.56f, 0.92f));
            Color bdBot = isLocked
                ? new Color(0.46f, 0.39f, 0.23f, 0.85f)
                : (isChecked ? new Color(0.08f, 0.44f, 0.50f, 1f) : new Color(0.05f, 0.33f, 0.39f, 0.92f));

            // Checkmark palette: refined Chinese cinnabar vermilion (or muted gold when core-locked)
            Color ckCore = isLocked ? new Color(0.84f, 0.73f, 0.44f, 1f) : new Color(0.90f, 0.28f, 0.23f, 1f);
            Color ckHi = isLocked ? new Color(0.95f, 0.86f, 0.58f, 1f) : new Color(0.99f, 0.48f, 0.38f, 1f);

            for (int y = 0; y < S; y++)
            {
                float grad = Mathf.Clamp01((float)y / (S - 1));
                Color bgCol = Color.Lerp(bgBot, bgTop, grad);
                Color bdCol = Color.Lerp(bdBot, bdTop, grad);
                for (int x = 0; x < S; x++)
                {
                    float dx = x - c, dy = y - c;
                    float dOut = SdfRoundBox(dx, dy, boxHalf, boxHalf, boxR);
                    float dIn = SdfRoundBox(dx, dy, boxHalf - borderW, boxHalf - borderW, Mathf.Max(2f, boxR - borderW));

                    float aOut = Mathf.Clamp01(0.5f - dOut / 1.5f);
                    float aIn = Mathf.Clamp01(0.5f - dIn / 1.5f);

                    Color col = new Color(0f, 0f, 0f, 0f);
                    // Fill interior
                    if (aIn > 0f)
                        col = AlphaOver(col, new Color(bgCol.r, bgCol.g, bgCol.b, bgCol.a * aIn));
                    // Rounded border rim
                    float aBd = Mathf.Clamp01(aOut * (1f - aIn * 0.92f));
                    if (aBd > 0f)
                        col = AlphaOver(col, new Color(bdCol.r, bdCol.g, bdCol.b, bdCol.a * aBd));

                    // Smooth calligraphic checkmark + soft drop shadow
                    if (isChecked)
                    {
                        float dummySheen;
                        float shA = CheckStrokeAlpha(x, y + 3.2f, out dummySheen);
                        if (shA > 0f)
                            col = AlphaOver(col, new Color(0f, 0f, 0f, 0.42f * shA));

                        float sheen;
                        float ckA = CheckStrokeAlpha(x, y, out sheen);
                        if (ckA > 0f)
                        {
                            Color stroke = Color.Lerp(ckCore, ckHi, sheen * 0.55f * (0.4f + 0.6f * grad));
                            col = AlphaOver(col, new Color(stroke.r, stroke.g, stroke.b, ckA));
                        }
                    }

                    px[y * S + x] = col;
                }
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        // Runtime lookup for the game's own settings UIAtlas (no game art redistributed).
        public static object TrySettingAtlas()
        {
            if (settingAtlas != null)
            {
                UnityEngine.Object uo = settingAtlas as UnityEngine.Object;
                if (uo != null) return settingAtlas;
                settingAtlas = null;
            }
            settingAtlas = Ngui.FindAtlas("UISettingAtlas");
            return settingAtlas;
        }

        // ---------------------------------------------------------------- basic & rounded primitives

        public static object Solid(GameObject go, Color c, int w, int h, int depth)
        {
            object widget = Ngui.Texture(go, WhiteTex(), w, h, depth);
            if (widget != null) Ngui.SetColor(widget, c);
            return widget;
        }

        public static object Circle(GameObject go, Color c, int size, int depth)
        {
            object widget = Ngui.Texture(go, CircleTex(), size, size, depth);
            if (widget != null) Ngui.SetColor(widget, c);
            return widget;
        }

        // 单 GameObject 原生 UITexture Sliced 九宫格实心圆角框（9 倍减负、零接缝、精准等比圆角）。
        public static RoundRef RoundSolid(Transform parent, string name, Vector3 pos, int w, int h, int radius, Color color, int depth)
        {
            if ((w & 1) != 0) w++;
            if ((h & 1) != 0) h++;
            int r = Math.Min(radius, Math.Min(w / 2, h / 2));
            if (r < 2) r = 2;
            int b = (w >= 2 * (r + 1) && h >= 2 * (r + 1)) ? (r + 1) : r;

            RoundRef rf = new RoundRef();
            rf.Root = Ngui.Node(name, parent, pos);
            Texture2D tex = RoundFillTexFor(r, b);
            object wt = Ngui.Texture(rf.Root, tex, w, h, depth);
            if (wt != null)
            {
                Ngui.SetSlicedTexture(wt, new Vector4(b, b, b, b), false);
                Ngui.SetColor(wt, color);
                rf.Widgets.Add(wt);
            }
            return rf;
        }

        // 单 GameObject 原生 UITexture Sliced 九宫格空心圆角边框（8 倍减负、centerType=Invisible）。
        public static RoundRef RoundFrame(Transform parent, string name, Vector3 pos, int w, int h, int radius, int thickness, Color color, int depth)
        {
            if ((w & 1) != 0) w++;
            if ((h & 1) != 0) h++;
            int r = Math.Min(radius, Math.Min(w / 2, h / 2));
            if (r < 3) r = 3;
            int b = (w >= 2 * (r + 1) && h >= 2 * (r + 1)) ? (r + 1) : r;

            RoundRef rf = new RoundRef();
            rf.Root = Ngui.Node(name, parent, pos);
            Texture2D tex = RoundBorderTexFor(r, b, thickness);
            object wt = Ngui.Texture(rf.Root, tex, w, h, depth);
            if (wt != null)
            {
                Ngui.SetSlicedTexture(wt, new Vector4(b, b, b, b), true);
                Ngui.SetColor(wt, color);
                rf.Widgets.Add(wt);
            }
            return rf;
        }

        // Legacy rectangular helpers upgraded to rounded borders for soft aesthetics.
        public static GameObject Frame(Transform parent, string name, Vector3 pos, int size, int depth)
        {
            return FrameRect(parent, name, pos, size, size, depth);
        }

        public static GameObject FrameRect(Transform parent, string name, Vector3 pos, int w, int h, int depth)
        {
            return FrameRectColored(parent, name, pos, w, h, depth, Teal, 2);
        }

        public static GameObject FrameRectColored(Transform parent, string name, Vector3 pos, int w, int h, int depth, Color color, int thickness)
        {
            int r = Math.Min(8, Math.Min(w, h) / 3);
            if (r < 4) r = 4;
            return RoundFrame(parent, name, pos, w, h, r, thickness, color, depth).Root;
        }

        public static void TintFrame(GameObject frame, Color color)
        {
            if (frame == null) return;
            Type tt = Ngui.T("UITexture");
            if (tt == null) return;
            Component self = frame.GetComponent(tt);
            if (self != null) Ngui.SetColor(self, color);
            foreach (Transform ch in frame.transform)
            {
                Component w = ch.GetComponent(tt);
                if (w != null) Ngui.SetColor(w, color);
            }
        }

        public static void AddHoverTint(GameObject colliderNode, object targetWidget, Color normal, Color hover)
        {
            if (colliderNode == null || targetWidget == null) return;
            Ngui.HoverWire(colliderNode, delegate(GameObject g, bool over)
            {
                Ngui.SetColor(targetWidget, over ? hover : normal);
            });
        }

        public static void AddRoundHover(GameObject colliderNode, RoundRef bgRef, Color bgNorm, Color bgHover,
            RoundRef frameRef, Color frameNorm, Color frameHover)
        {
            if (colliderNode == null) return;
            Ngui.HoverWire(colliderNode, delegate(GameObject g, bool over)
            {
                if (bgRef != null) bgRef.SetColor(over ? bgHover : bgNorm);
                if (frameRef != null) frameRef.SetColor(over ? frameHover : frameNorm);
            });
        }

        // ---------------------------------------------------------------- controls

        // Supersampled 96x96 rounded checkbox with smooth calligraphic cinnabar checkmark.
        public static GameObject CheckBox(Transform parent, string name, Vector3 pos, bool on, int depth,
            Action<GameObject> click, WidgetStyle style, Texture2D checkTex)
        {
            EnsureCheckTextures();
            GameObject go = Ngui.Node(name, parent, pos);
            object tex = Ngui.Texture(go, on ? checkOnTex : checkOffTex, 40, 40, depth);
            Ngui.Box(go, 46, 44, style != null && style.Trigger);
            if (click != null) Ngui.Click(go, click);
            if (tex != null) AddHoverTint(go, tex, Color.white, new Color(1.14f, 1.14f, 1.14f, 1f));
            return go;
        }

        // Core-locked checkbox (non-interactive muted-gold rounded checkmark).
        public static GameObject LockedCheckBox(Transform parent, string name, Vector3 pos, int depth)
        {
            EnsureCheckTextures();
            GameObject go = Ngui.Node(name, parent, pos);
            Ngui.Texture(go, checkLockedTex, 40, 40, depth);
            return go;
        }

        public static void SetCheck(GameObject box, bool on)
        {
            if (box == null) return;
            EnsureCheckTextures();
            Type tt = Ngui.T("UITexture");
            Component tex = tt != null ? box.GetComponent(tt) : null;
            if (tex != null)
            {
                Ngui.SetTexture(tex, on ? checkOnTex : checkOffTex);
                return;
            }
            Type st = Ngui.T("UISprite");
            Component spr = st != null ? box.GetComponent(st) : null;
            if (spr != null) Ngui.SetSprite(spr, on ? "UI_install_02" : "UI_install_03");
        }

        // Native jade-green "確定" button with hover glow (UI_install_04 -> UI_install_05).
        public static GameObject NativeConfirmButton(Transform parent, string name, Vector3 pos, int w, int h,
            Action<GameObject> click, WidgetStyle style, Texture2D fallbackTex, object fallbackFont)
        {
            object atlas = TrySettingAtlas();
            if (atlas != null)
            {
                GameObject go = Ngui.Node(name, parent, pos);
                object spr = Ngui.Sprite(go, atlas, "UI_install_04", w, h, 4);
                Ngui.Box(go, w, h, style != null && style.Trigger);
                Ngui.Click(go, click);
                if (spr != null)
                {
                    Ngui.HoverWire(go, delegate(GameObject g, bool over)
                    {
                        Ngui.SetSprite(spr, over ? "UI_install_05" : "UI_install_04");
                    });
                }
                return go;
            }
            if (fallbackTex != null)
            {
                GameObject go = Ngui.Node(name, parent, pos);
                object tex = Ngui.Texture(go, fallbackTex, w, h, 4);
                Ngui.Box(go, w, h, style != null && style.Trigger);
                Ngui.Click(go, click);
                if (tex != null) AddHoverTint(go, tex, Color.white, new Color(1.15f, 1.2f, 1.15f, 1f));
                return go;
            }
            return GreenButton(parent, name, pos, w, h, "確定", 24, click, fallbackFont, style);
        }

        // 水墨青玉鎏金圆角滑条引用（支持动态设置比例、悬停高亮与指针坐标精确映射）
        public sealed class SliderRef
        {
            public GameObject Root;
            public GameObject FillGo;
            public object FillWidget;
            public GameObject ThumbGo;
            public object ThumbWidget;
            public RoundRef FrameRef;
            public float TrackWidth;
            public float TravelPad;

            public void SetRatio(float ratio)
            {
                ratio = Mathf.Clamp01(ratio);
                float half = TrackWidth * 0.5f;
                float leftX = -half + TravelPad;
                float rightX = half - TravelPad;
                float knobX = Mathf.Lerp(leftX, rightX, ratio);

                if (ThumbGo != null)
                    ThumbGo.transform.localPosition = new Vector3(knobX, 0f, 0f);

                if (FillGo != null && FillWidget != null)
                {
                    float fillStart = -half + 1f;
                    float fillW = knobX - fillStart;
                    if (ratio <= 0.001f || fillW < 3f)
                    {
                        if (FillGo.activeSelf) FillGo.SetActive(false);
                    }
                    else
                    {
                        if (!FillGo.activeSelf) FillGo.SetActive(true);
                        int w = Mathf.Max(4, Mathf.RoundToInt(fillW));
                        Ngui.Set(FillWidget, "mWidth", w);
                        FillGo.transform.localPosition = new Vector3(fillStart + w * 0.5f, 0f, 0f);
                        Ngui.MarkChanged(FillWidget);
                    }
                }
            }

            public float RatioFromLocalX(float localX)
            {
                float half = TrackWidth * 0.5f;
                float leftX = -half + TravelPad;
                float rightX = half - TravelPad;
                float span = rightX - leftX;
                return span > 1f ? Mathf.Clamp01((localX - leftX) / span) : 0f;
            }
        }

        static void EnsureSliderTextures()
        {
            if (sliderFillTex == null) sliderFillTex = BuildSliderFillTex();
            if (sliderThumbTex == null) sliderThumbTex = BuildSliderThumbTex();
        }

        // 32x24 胶囊流光青玉进度填充纹理（Sliced 水平拉伸，左右两端恒为平滑半圆帽）
        static Texture2D BuildSliderFillTex()
        {
            const int W = 32;
            const int H = 24;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[W * H];

            float cx = (W - 1) * 0.5f;
            float cy = (H - 1) * 0.5f;
            float hx = cx - 1f;
            float hy = cy - 1f;
            float r = hy;

            Color cTop = new Color(0.42f, 0.93f, 0.89f, 1f);
            Color cMid = new Color(0.14f, 0.72f, 0.74f, 1f);
            Color cBot = new Color(0.06f, 0.44f, 0.50f, 1f);

            for (int y = 0; y < H; y++)
            {
                float v = (float)y / (H - 1);
                Color grad = v >= 0.52f
                    ? Color.Lerp(cMid, cTop, (v - 0.52f) / 0.48f)
                    : Color.Lerp(cBot, cMid, v / 0.52f);
                for (int x = 0; x < W; x++)
                {
                    float d = SdfRoundBox(x - cx, y - cy, hx, hy, r);
                    float a = Mathf.Clamp01(0.5f - d / 1.2f);
                    px[y * W + x] = new Color(grad.r, grad.g, grad.b, a);
                }
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        // 96x96 超采样抗锯齿鎏金青玉圆形滑钮（含柔和投影、暖金外环、深墨内嵌槽、青玉球面高光）
        static Texture2D BuildSliderThumbTex()
        {
            const int S = 96;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];

            float c = (S - 1) * 0.5f;
            float rOuter = 36f;
            float rGoldIn = 28.5f;
            float rCore = 24.5f;

            Color goldTop = new Color(0.95f, 0.85f, 0.56f, 1f);
            Color goldBot = new Color(0.62f, 0.49f, 0.24f, 1f);
            Color grooveCol = new Color(0.03f, 0.14f, 0.18f, 1f);
            Color jadeTop = new Color(0.32f, 0.86f, 0.84f, 1f);
            Color jadeBot = new Color(0.06f, 0.38f, 0.44f, 1f);
            Color sheenCol = new Color(0.84f, 0.99f, 0.97f, 1f);

            for (int y = 0; y < S; y++)
            {
                float grad = Mathf.Clamp01((y - (c - rOuter)) / (2f * rOuter));
                Color gCol = Color.Lerp(goldBot, goldTop, grad);
                Color jCol = Color.Lerp(jadeBot, jadeTop, grad);

                for (int x = 0; x < S; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    Color col = new Color(0f, 0f, 0f, 0f);

                    // 1. 柔和下坠阴影
                    float sdx = dx;
                    float sdy = dy + 4.5f;
                    float sDist = Mathf.Sqrt(sdx * sdx + sdy * sdy);
                    float sA = Mathf.Clamp01(1f - Mathf.Max(0f, sDist - (rOuter - 4f)) / 10f);
                    if (sA > 0f)
                        col = AlphaOver(col, new Color(0f, 0f, 0f, 0.44f * sA * sA));

                    // 2. 暖金外环
                    float aOuter = Mathf.Clamp01(0.5f - (dist - rOuter) / 1.5f);
                    if (aOuter > 0f)
                        col = AlphaOver(col, new Color(gCol.r, gCol.g, gCol.b, aOuter));

                    // 3. 深墨内嵌细沟（增强金边与青玉核对比度）
                    float aGroove = Mathf.Clamp01(0.5f - (dist - rGoldIn) / 1.4f);
                    if (aGroove > 0f)
                        col = AlphaOver(col, new Color(grooveCol.r, grooveCol.g, grooveCol.b, aGroove));

                    // 4. 青玉球心 + 上半月镜面高光 + 中心微光点
                    float aCore = Mathf.Clamp01(0.5f - (dist - rCore) / 1.4f);
                    if (aCore > 0f)
                    {
                        float hdx = dx + 4f;
                        float hdy = dy - 7f;
                        float hDist = Mathf.Sqrt(hdx * hdx + hdy * hdy);
                        float spec = Mathf.Clamp01(1f - hDist / 17f);
                        spec = spec * spec * 0.42f;

                        float dot = Mathf.Clamp01(1f - dist / 7.5f);
                        dot = dot * dot * 0.55f;

                        Color coreC = Color.Lerp(jCol, sheenCol, Mathf.Clamp01(spec + dot));
                        col = AlphaOver(col, new Color(coreC.r, coreC.g, coreC.b, aCore));
                    }

                    px[y * S + x] = col;
                }
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        // 水墨圆润胶囊滑条（深墨圆角槽 + 青玉流光进度 + 鎏金青玉滑钮 + 悬停微放大高亮）
        public static SliderRef InkSlider(Transform parent, string name, Vector3 pos, int w, int depth)
        {
            EnsureSliderTextures();
            GameObject strip = Ngui.Node(name, parent, pos);

            const int trackH = 10;
            const int trackR = 5;
            Color trackBg = new Color(0.02f, 0.08f, 0.11f, 0.90f);
            Color frameNorm = new Color(0.11f, 0.48f, 0.54f, 0.78f);
            Color frameHov = new Color(0.24f, 0.84f, 0.88f, 1.00f);

            RoundSolid(strip.transform, "TrackBg", Vector3.zero, w, trackH, trackR, trackBg, depth);
            RoundRef frameRef = RoundFrame(strip.transform, "TrackFrame", Vector3.zero, w, trackH, trackR, 1, frameNorm, depth + 1);

            GameObject fillGo = Ngui.Node("Fill", strip.transform, Vector3.zero);
            object fillW = Ngui.Texture(fillGo, sliderFillTex, 10, trackH - 2, depth + 2);
            if (fillW != null)
            {
                try
                {
                    Type bt = fillW.GetType();
                    PropertyInfo mp = bt.GetProperty("type", BindingFlags.Public | BindingFlags.Instance);
                    FieldInfo mf = bt.GetField("mType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    Type et = mp != null ? mp.PropertyType : (mf != null ? mf.FieldType : null);
                    if (et != null)
                    {
                        object sliced = Enum.Parse(et, "Sliced");
                        if (mp != null) mp.SetValue(fillW, sliced, null);
                        else if (mf != null) mf.SetValue(fillW, sliced);
                    }
                    Ngui.Set(fillW, "mBorder", new Vector4(10f, 0f, 10f, 0f));
                    Ngui.MarkChanged(fillW);
                }
                catch { }
            }

            GameObject thumbGo = Ngui.Node("Thumb", strip.transform, Vector3.zero);
            object thumbW = Ngui.Texture(thumbGo, sliderThumbTex, 22, 22, depth + 3);

            SliderRef sr = new SliderRef();
            sr.Root = strip;
            sr.FillGo = fillGo;
            sr.FillWidget = fillW;
            sr.ThumbGo = thumbGo;
            sr.ThumbWidget = thumbW;
            sr.FrameRef = frameRef;
            sr.TrackWidth = w;
            sr.TravelPad = 8.5f;

            Ngui.HoverWire(strip, delegate(GameObject g, bool over)
            {
                if (frameRef != null) frameRef.SetColor(over ? frameHov : frameNorm);
                if (fillW != null) Ngui.SetColor(fillW, over ? new Color(1.10f, 1.15f, 1.15f, 1f) : Color.white);
                if (thumbW != null) Ngui.SetColor(thumbW, over ? new Color(1.14f, 1.14f, 1.08f, 1f) : Color.white);
                if (thumbGo != null) thumbGo.transform.localScale = over ? new Vector3(1.12f, 1.12f, 1f) : Vector3.one;
            });

            return sr;
        }

        // Legacy wrapper kept for source compatibility.
        public static GameObject NativeSliderTrack(Transform parent, string name, Vector3 pos, int w, int h, int depth, out object fillWidget)
        {
            SliderRef sr = InkSlider(parent, name, pos, w, depth);
            fillWidget = sr.FillWidget;
            return sr.Root;
        }

        // Rounded jade-green primary action button with shadowed label & smooth hover tint.
        public static GameObject GreenButton(Transform parent, string name, Vector3 pos, int w, int h,
            string text, int fontSize, Action<GameObject> click, object font, WidgetStyle style)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            int r = Math.Min(9, h / 3);
            RoundRef bgRef = RoundSolid(go.transform, "Bg", Vector3.zero, w, h, r, GreenInner, 4);
            RoundRef frRef = RoundFrame(go.transform, "Frame", Vector3.zero, w, h, r, 2, GreenOuter, 5);
            GameObject lbl = Ngui.Node(name + "Lbl", go.transform, Vector3.zero);
            object ll = Ngui.Label(lbl, font, text, fontSize, Color.white, 6, "Center", "Center", false, 0);
            Shadow(ll);
            Ngui.Box(go, w, h, style != null && style.Trigger);
            Ngui.Click(go, click);
            AddRoundHover(go, bgRef, GreenInner, GreenHoverInner, frRef, GreenOuter, GreenHoverOuter);
            return go;
        }

        // Rounded bordered secondary action button with translucent ink fill & hover highlight.
        public static GameObject GhostButton(Transform parent, string name, Vector3 pos, int w, int h,
            string text, int fontSize, Color borderColor, Color textColor, Action<GameObject> click, object font, WidgetStyle style)
        {
            GameObject go = Ngui.Node(name, parent, pos);
            int r = Math.Min(9, Math.Min(w, h) / 3);
            if (r < 6) r = 6;
            Color bgNorm = new Color(0.03f, 0.08f, 0.11f, 0.68f);
            Color bgHov = new Color(0.08f, 0.24f, 0.29f, 0.88f);
            RoundRef bgRef = RoundSolid(go.transform, "Bg", Vector3.zero, w, h, r, bgNorm, 4);
            RoundRef frRef = RoundFrame(go.transform, "Frame", Vector3.zero, w, h, r, 2, borderColor, 5);
            GameObject lbl = Ngui.Node(name + "Lbl", go.transform, Vector3.zero);
            Ngui.Label(lbl, font, text, fontSize, textColor, 6, "Center", "Center", false, 0);
            Ngui.Box(go, w, h, style != null && style.Trigger);
            Ngui.Click(go, click);
            Color hovBorder = new Color(
                Mathf.Min(1f, borderColor.r + 0.16f),
                Mathf.Min(1f, borderColor.g + 0.20f),
                Mathf.Min(1f, borderColor.b + 0.20f), 1f);
            AddRoundHover(go, bgRef, bgNorm, bgHov, frRef, borderColor, hovBorder);
            return go;
        }

        public static void Shadow(object label)
        {
            Type lt = Ngui.T("UILabel");
            if (lt == null) return;
            Type ef = lt.GetNestedType("Effect");
            if (ef != null) { try { Ngui.Set(label, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            Ngui.Set(label, "mEffectColor", new Color(0, 0, 0, 1));
            Ngui.Set(label, "mEffectDistance", new Vector2(2, 3));
            Ngui.Set(label, "mApplyGradient", true);
            Ngui.Set(label, "mGradientTop", Color.white);
            Ngui.Set(label, "mGradientBottom", new Color(0.82f, 0.796f, 0.678f, 1f));
            Ngui.MarkChanged(label);
        }

        public static object Crop(Texture2D tex, GameObject go, Rect uv, int w, int h, int depth, Vector3 pos)
        {
            object t = Ngui.Texture(go, tex, w, h, depth);
            Ngui.Set(t, "mRect", uv);
            Ngui.MarkChanged(t);
            go.transform.localPosition = pos;
            return t;
        }

        // ---------------------------------------------------------------- scroll area & capsule scrollbar

        public static GameObject ScrollArea(Transform parent, string name, float cx, float cy, float w, float h,
            int panelDepth, WidgetStyle style, out GameObject content)
        {
            GameObject area = Ngui.Node(name, parent, new Vector3(cx, cy, 0));
            object panel = Ngui.Panel(area, panelDepth);
            Type pt = Ngui.T("UIPanel");
            if (pt != null)
            {
                FieldInfo mf = pt.GetField("mClipping", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                Type cl = mf != null ? mf.FieldType : pt.GetNestedType("Clipping");
                if (cl != null)
                {
                    object soft = Enum.Parse(cl, "SoftClip");
                    PropertyInfo cp = pt.GetProperty("clipping", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (cp != null && cp.CanWrite) { try { cp.SetValue(panel, soft, null); } catch { } }
                    if (mf != null) mf.SetValue(panel, soft);
                }
            }
            Ngui.Set(panel, "mClipRange", new Vector4(0, 0, w, h));
            Ngui.Set(panel, "mClipSoftness", new Vector2(12, 12));
            content = Ngui.Node(name + "Content", area.transform, Vector3.zero);
            Solid(area, new Color(0, 0, 0, 0), (int)w, (int)h, 1);
            Ngui.Box(area, w, h, style != null && style.Trigger);
            return area;
        }

        // Rounded capsule scrollbar hosted inside ScrollArea.
        public static ScrollBarRef AttachScrollBar(GameObject scrollArea, GameObject content, float clipW, float clipH,
            WidgetStyle style, Func<float> getMaxY)
        {
            ScrollBarRef sb = new ScrollBarRef();
            int trackH = ((int)Mathf.Max(40f, clipH - 32f)) & ~1;
            sb.TrackHeight = trackH;
            sb.ViewHeight = clipH;

            sb.Root = Ngui.Node("ScrollBar", scrollArea.transform, new Vector3(clipW * 0.5f - 18f, 0f, 0f));
            sb.Track = Ngui.Node("Track", sb.Root.transform, Vector3.zero);
            RoundSolid(sb.Track.transform, "TrackBg", Vector3.zero, 8, trackH, 4, new Color(0.03f, 0.14f, 0.17f, 0.50f), 10);
            Ngui.Box(sb.Track, 22f, trackH, style != null && style.Trigger);

            // 3-piece vertical rounded capsule thumb (top semicircle + stretch mid + bottom semicircle)
            sb.Thumb = Ngui.Node("Thumb", sb.Root.transform, Vector3.zero);
            Color thumbNorm = new Color(0.28f, 0.64f, 0.66f, 0.85f);
            Color thumbHov = new Color(0.88f, 0.78f, 0.48f, 0.95f);
            Texture2D ctex = CircleTex();

            sb.ThumbTop = Ngui.Node("CapT", sb.Thumb.transform, Vector3.zero);
            sb.ThumbTopW = Ngui.Texture(sb.ThumbTop, ctex, 8, 4, 11);
            Ngui.Set(sb.ThumbTopW, "mRect", new Rect(0f, 0.5f, 1f, 0.5f));
            Ngui.SetColor(sb.ThumbTopW, thumbNorm);

            sb.ThumbMid = Ngui.Node("Mid", sb.Thumb.transform, Vector3.zero);
            sb.ThumbMidW = Solid(sb.ThumbMid, thumbNorm, 8, 40, 11);

            sb.ThumbBot = Ngui.Node("CapB", sb.Thumb.transform, Vector3.zero);
            sb.ThumbBotW = Ngui.Texture(sb.ThumbBot, ctex, 8, 4, 11);
            Ngui.Set(sb.ThumbBotW, "mRect", new Rect(0f, 0f, 1f, 0.5f));
            Ngui.SetColor(sb.ThumbBotW, thumbNorm);

            Ngui.HoverWire(sb.Track, delegate(GameObject g, bool over)
            {
                sb.SetThumbColor(over ? thumbHov : thumbNorm);
            });

            Action jumpToPointer = delegate
            {
                float maxY = getMaxY();
                if (maxY <= 0f || content == null) return;
                GameObject uiRoot = GameObject.Find("UI Root");
                Camera cam = uiRoot != null ? uiRoot.GetComponentInChildren<Camera>() : null;
                if (cam == null) return;
                Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
                Vector3 lp = sb.Track.transform.InverseTransformPoint(wp);
                float t = Mathf.Clamp01((trackH * 0.5f - lp.y) / trackH);
                SetScroll(content, t * maxY, maxY);
                sb.Sync(content.transform.localPosition.y, maxY);
            };
            Ngui.Click(sb.Track, delegate { jumpToPointer(); });
            Ngui.DragWire(sb.Track, delegate { jumpToPointer(); });
            Ngui.Scroll(sb.Track, delegate(GameObject g, float d)
            {
                float maxY = getMaxY();
                ScrollBy(content, -d * 300f, maxY);
                if (content != null) sb.Sync(content.transform.localPosition.y, maxY);
            });
            sb.Root.SetActive(false);
            return sb;
        }

        public static void ScrollBy(GameObject content, float ds, float maxY)
        {
            if (content == null) return;
            Vector3 p = content.transform.localPosition;
            p.y = Mathf.Clamp(p.y + ds, 0f, maxY);
            content.transform.localPosition = p;
        }

        public static void SetScroll(GameObject content, float y, float maxY)
        {
            if (content == null) return;
            Vector3 p = content.transform.localPosition;
            p.y = Mathf.Clamp(y, 0f, maxY);
            content.transform.localPosition = p;
        }

        public static void WireScroll(GameObject node, GameObject content, Func<float> maxY)
        {
            Ngui.DragWire(node, delegate(GameObject g, Vector2 d) { ScrollBy(content, d.y, maxY()); });
            Ngui.Scroll(node, delegate(GameObject g, float d) { ScrollBy(content, -d * 300f, maxY()); });
        }

        public static Texture2D LoadPng(string path)
        {
            try
            {
                if (!System.IO.File.Exists(path)) return null;
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                t.LoadImage(System.IO.File.ReadAllBytes(path));
                t.name = "UiKit_" + System.IO.Path.GetFileName(path);
                return t;
            }
            catch { return null; }
        }
    }
}
