// WindowScale.cs - the window-scale / letterbox engine.
//
// Goal: while the game is WINDOWED (not fullscreen), let the window be any size
// within the game's supported resolution range - including MOUSE DRAG-RESIZE of the
// window border - scale the game image to fit the window centered (full image,
// correct aspect), and fill the rest with black.
//
// How it works (Unity 4.6 + NGUI):
//   * Drag-resize: Native.EnableResize adds WS_THICKFRAME to the game window so the
//     OS shows a sizing border; dragging it resizes the window and Unity follows the
//     new client size. Original window style is restored on disable / fullscreen.
//   * Explicit sizes: Screen.SetResolution(w,h,false) (REPL ws size / ws scale).
//     Sizes are clamped to the bounding box of Screen.resolutions (the same list the
//     game's own resolution dropdown is built from - verified via UISystem.Start IL).
//   * Every screen camera gets the SAME normalized viewport rect: the largest centered
//     rect whose aspect equals the game's design aspect (UIRoot manualWidth/manualHeight
//     = 16:9). A black clear-camera at the lowest depth paints the whole screen black
//     first, so the area outside the rect is black.
//   * UIRoot is switched to fitWidth=false / fitHeight=true (Constraint=FitHeight),
//     making activeHeight == manualHeight CONSTANT (verified live). With the 16:9 rect
//     this pins the NGUI design space to manualWidth x manualHeight (1920x1080) at every
//     window size, so the UI scales with the image instead of re-flowing. Original fit
//     flags are restored on disable / fullscreen.
//
// The letterbox is maintained every frame for whatever the current window size is, so
// drag-resize scales the image live; the mod never forces a size on its own.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WindowScale
{
    public static class Engine
    {
        static bool applied;
        static Camera blackCam;
        static readonly Dictionary<Camera, Rect> savedRects = new Dictionary<Camera, Rect>();
        static object uiRoot;
        static bool uirootSaved;
        static bool origFitW = true, origFitH = true;
        static Rect lastRect = new Rect(-1, -1, -1, -1);

        // drag-resize state
        static IntPtr hwnd;
        static bool resizeOn;
        static IntPtr origStyle;

        static int minW = 320, maxW = 7680, minH = 240, maxH = 4320;
        static int rangeCount = -1;
        static bool rangeReady;

        // ---------------------------------------------------------------- range

        static void EnsureRange()
        {
            if (rangeReady) return;
            rangeReady = true;
            // The window may be ANY size: a small absolute floor up to the monitor bounds.
            // Do NOT use Screen.resolutions' minimum as a floor - with the thick frame the
            // real client area is a few px smaller than the logical resolution, so clamping
            // to that minimum oscillates (and Screen.SetResolution would re-center the window).
            minW = 320; minH = 240;
            maxW = 0; maxH = 0;
            Resolution[] rs = Screen.resolutions;
            if (rs != null)
            {
                rangeCount = rs.Length;
                foreach (Resolution r in rs)
                {
                    if (r.width > maxW) maxW = r.width;
                    if (r.height > maxH) maxH = r.height;
                }
            }
            // Fill the whole monitor even if Unity's list omits the native ultrawide mode.
            int mw, mh;
            if (Native.MonitorSize(out mw, out mh))
            {
                if (mw > maxW) maxW = mw;
                if (mh > maxH) maxH = mh;
            }
            if (maxW < minW) maxW = 7680;
            if (maxH < minH) maxH = 4320;
        }

        public static string RangeText()
        {
            EnsureRange();
            return "supported range: W " + minW + ".." + maxW + "  H " + minH + ".." + maxH +
                   "  (" + (rangeCount < 0 ? 0 : rangeCount) + " modes)";
        }

        public static bool IsApplied { get { return applied; } }
        public static bool BlackPresent { get { return blackCam != null; } }
        public static bool ResizeOn { get { return resizeOn; } }
        public static float Aspect { get { return DesignAspect(); } }
        public static void GetRange(out int mnw, out int mxw, out int mnh, out int mxh)
        {
            EnsureRange(); mnw = minW; mxw = maxW; mnh = minH; mxh = maxH;
        }

        static void ClampSize(ref int w, ref int h)
        {
            EnsureRange();
            if (w < minW) w = minW; if (w > maxW) w = maxW;
            if (h < minH) h = minH; if (h > maxH) h = maxH;
        }

        // ---------------------------------------------------------------- size control

        public static string SetWindowSize(int w, int h)
        {
            if (Screen.fullScreen) return "refused: game is fullscreen (switch to windowed first)";
            if (w < 16 || h < 16) return "bad size";
            ClampSize(ref w, ref h);
            // Resize via Win32 keeping the window position (Screen.SetResolution re-centers).
            if (Screen.width != w || Screen.height != h)
                Native.ResizeWindow(w, h);
            Log.Line("window size -> " + w + "x" + h);
            return "window set to " + w + "x" + h + " (clamped to supported range)";
        }

        public static string SetScale(float f)
        {
            if (f <= 0.01f) return "scale must be > 0";
            int bw, bh; DesignSize(out bw, out bh);
            return SetWindowSize(Mathf.RoundToInt(bw * f), Mathf.RoundToInt(bh * f));
        }

        // ---------------------------------------------------------------- design aspect

        static object FindUIRoot()
        {
            if (uiRoot != null) return uiRoot;
            Type t = Ngui.T("UIRoot");
            if (t == null) return null;
            uiRoot = UnityEngine.Object.FindObjectOfType(t);
            return uiRoot;
        }

        // The game's own design resolution (UIRoot manualWidth/manualHeight = 1920x1080).
        // Not player-configurable: the image always keeps the game's native 16:9 ratio.
        public static void DesignSize(out int w, out int h)
        {
            w = 1920; h = 1080;
            object root = FindUIRoot();
            if (root != null)
            {
                object mw = Ngui.Get(root, "manualWidth");
                object mh = Ngui.Get(root, "manualHeight");
                if (mw is int && (int)mw > 0) w = (int)mw;
                if (mh is int && (int)mh > 0) h = (int)mh;
            }
        }

        static float DesignAspect()
        {
            int w, h; DesignSize(out w, out h);
            return w / (float)h;
        }

        // ---------------------------------------------------------------- active state

        // Driven by Driver (ModManager gate + windowed). Apply when active, else restore.
        public static void SetActive(bool active)
        {
            if (active)
            {
                ClampCurrentToRange();
                ApplyLetterbox();
            }
            else if (applied)
            {
                Restore();
            }
        }

        // Keep the window inside the allowed range WITHOUT moving it. Uses Win32 resize
        // (position-preserving) rather than Screen.SetResolution, which re-centers the
        // window in Unity 4.6 windowed mode and would fight the user moving it.
        static void ClampCurrentToRange()
        {
            EnsureRange();
            int cw = Screen.width, ch = Screen.height;
            if (cw >= minW && cw <= maxW && ch >= minH && ch <= maxH) return;
            int w = Mathf.Clamp(cw, minW, maxW), h = Mathf.Clamp(ch, minH, maxH);
            Native.ResizeWindow(w, h);
        }

        // ---------------------------------------------------------------- letterbox

        static void ApplyLetterbox()
        {
            int sw = Screen.width, sh = Screen.height;
            if (sw <= 0 || sh <= 0) return;

            float aspect = DesignAspect();
            float rw, rh;
            if (sw / (float)sh > aspect) { rh = sh; rw = sh * aspect; }
            else { rw = sw; rh = sw / aspect; }
            if (rw > sw) rw = sw; if (rh > sh) rh = sh;
            float ox = (sw - rw) * 0.5f, oy = (sh - rh) * 0.5f;
            Rect norm = new Rect(ox / sw, oy / sh, rw / sw, rh / sh);

            Camera[] cams = Camera.allCameras;
            float minDepth = float.MaxValue;
            foreach (Camera c in cams)
            {
                if (c == null || c == blackCam) continue;
                if (c.targetTexture != null) continue;
                if (c.depth < minDepth) minDepth = c.depth;
            }
            EnsureBlackCam(minDepth == float.MaxValue ? -100f : minDepth - 1f);

            foreach (Camera c in cams)
            {
                if (c == null || c == blackCam) continue;
                if (c.targetTexture != null) continue;
                if (!savedRects.ContainsKey(c)) savedRects[c] = c.rect;
                if (c.rect != norm) c.rect = norm;
            }
            CleanDeadCameras();

            OverrideUIRoot();
            EnsureDragResize();
            lastRect = norm;
            applied = true;
        }

        static void EnsureBlackCam(float depth)
        {
            if (blackCam == null)
            {
                GameObject go = new GameObject("WindowScaleBlack");
                UnityEngine.Object.DontDestroyOnLoad(go);
                blackCam = go.AddComponent<Camera>();
                blackCam.clearFlags = CameraClearFlags.SolidColor;
                blackCam.backgroundColor = Color.black;
                blackCam.cullingMask = 0;
                blackCam.orthographic = true;
                blackCam.orthographicSize = 1f;
                blackCam.nearClipPlane = -2f;
                blackCam.farClipPlane = 2f;
                blackCam.rect = new Rect(0, 0, 1, 1);
                blackCam.depth = depth;
                Log.Line("black clear-camera created");
            }
            if (blackCam.depth != depth) blackCam.depth = depth;
            if (blackCam.rect.width != 1f || blackCam.rect.height != 1f) blackCam.rect = new Rect(0, 0, 1, 1);
        }

        static void OverrideUIRoot()
        {
            object root = FindUIRoot();
            if (root == null) return;
            if (!uirootSaved)
            {
                object fw = Ngui.Get(root, "fitWidth");
                object fh = Ngui.Get(root, "fitHeight");
                origFitW = fw is bool ? (bool)fw : true;
                origFitH = fh is bool ? (bool)fh : true;
                uirootSaved = true;
            }
            object curW = Ngui.Get(root, "fitWidth");
            object curH = Ngui.Get(root, "fitHeight");
            if (!(curW is bool) || (bool)curW != false) Ngui.Set(root, "fitWidth", false);
            if (!(curH is bool) || (bool)curH != true) Ngui.Set(root, "fitHeight", true);
        }

        // ---------------------------------------------------------------- drag-resize

        static void EnsureDragResize()
        {
            if (hwnd == IntPtr.Zero) hwnd = Native.GameHwnd();
            if (hwnd == IntPtr.Zero) return;
            // Unity re-asserts the window style on SetResolution / window recreation,
            // which drops WS_THICKFRAME. Re-check every frame and re-apply when lost so
            // the sizing border survives resolution changes.
            if (resizeOn && Native.IsResizable(hwnd)) return;
            origStyle = Native.EnableResize(hwnd);
            bool first = !resizeOn;
            resizeOn = true;
            Log.Line("drag-resize " + (first ? "enabled" : "re-applied") + " (WS_THICKFRAME) hwnd=0x" + hwnd.ToInt64().ToString("X"));
        }

        static void DisableDragResize()
        {
            if (!resizeOn) return;
            if (hwnd != IntPtr.Zero) Native.RestoreStyle(hwnd, origStyle);
            resizeOn = false;
            Log.Line("drag-resize disabled (window style restored)");
        }

        static void CleanDeadCameras()
        {
            List<Camera> dead = null;
            foreach (KeyValuePair<Camera, Rect> kv in savedRects)
                if (kv.Key == null) { if (dead == null) dead = new List<Camera>(); dead.Add(kv.Key); }
            if (dead != null) foreach (Camera c in dead) savedRects.Remove(c);
        }

        // ---------------------------------------------------------------- restore

        public static void Restore()
        {
            foreach (KeyValuePair<Camera, Rect> kv in savedRects)
                if (kv.Key != null) kv.Key.rect = kv.Value;
            savedRects.Clear();
            if (blackCam != null) { UnityEngine.Object.Destroy(blackCam.gameObject); blackCam = null; }
            if (uirootSaved && uiRoot != null)
            {
                Ngui.Set(uiRoot, "fitWidth", origFitW);
                Ngui.Set(uiRoot, "fitHeight", origFitH);
            }
            uirootSaved = false;
            DisableDragResize();
            lastRect = new Rect(-1, -1, -1, -1);
            if (applied) Log.Line("letterbox restored");
            applied = false;
        }

        // ---------------------------------------------------------------- diagnostics

        public static string Status()
        {
            StringBuilder sb = new StringBuilder();
            int dw, dh; DesignSize(out dw, out dh);
            sb.AppendLine("WindowScale applied=" + applied +
                          "  fullscreen=" + Screen.fullScreen + "  resizeOn=" + resizeOn);
            sb.AppendLine("screen=" + Screen.width + "x" + Screen.height +
                          "  gameDesign=" + dw + "x" + dh);
            sb.AppendLine(RangeText());
            sb.AppendLine("designAspect=" + DesignAspect().ToString("0.####") +
                          "  letterboxRect=" + (applied ? lastRect.ToString() : "(none)"));
            object root = FindUIRoot();
            if (root != null)
                sb.AppendLine("UIRoot fitWidth=" + Ngui.Get(root, "fitWidth") + " fitHeight=" + Ngui.Get(root, "fitHeight") +
                              " activeHeight=" + Ngui.Get(root, "activeHeight") +
                              " (orig fit " + origFitW + "/" + origFitH + ")");
            sb.AppendLine("blackCam=" + (blackCam != null ? "yes depth=" + blackCam.depth : "no") +
                          "  trackedCams=" + savedRects.Count);
            return sb.ToString();
        }

        public static string Cams()
        {
            StringBuilder sb = new StringBuilder();
            Camera[] cams = Camera.allCameras;
            sb.AppendLine("active cameras = " + cams.Length);
            foreach (Camera c in cams)
            {
                if (c == null) continue;
                sb.AppendLine((c == blackCam ? "[BLACK] " : "") + c.name +
                              " depth=" + c.depth + " ortho=" + c.orthographic +
                              " clear=" + c.clearFlags + " mask=" + c.cullingMask +
                              " rect=" + c.rect + " pixel=" + c.pixelWidth + "x" + c.pixelHeight +
                              " rt=" + (c.targetTexture != null ? c.targetTexture.name : "null"));
            }
            return sb.ToString();
        }
    }
}
