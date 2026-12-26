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
//   * Explicit sizes / clamping use Win32 SetWindowPos (keeps window position).
//   * Every screen camera (plus disabled battle CameraControl.actionCam) gets the
//     SAME normalized viewport rect: the largest centered rect matching the game's
//     16:9 design aspect. A black clear-camera paints the letterbox bars black.
//   * All active UIRoot instances (both UI Root and battle UI_NGUI) are switched to
//     fitWidth=false / fitHeight=true so activeHeight == manualHeight stays constant.
//   * When any camera rect changes, NGUI anchors/onScreenResize are notified.
//   * OverlayFixer corrects world-to-NGUI projected overlays in Driver.LateUpdate.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WindowScale
{
    public static class Engine
    {
        struct FitState
        {
            public bool OrigFitW;
            public bool OrigFitH;
        }

        static bool applied;
        static Camera blackCam;
        static readonly Dictionary<Camera, Rect> savedRects = new Dictionary<Camera, Rect>();
        static readonly Dictionary<Component, FitState> savedRoots = new Dictionary<Component, FitState>();
        static readonly List<Component> rootScratch = new List<Component>();
        static readonly List<Camera> deadCams = new List<Camera>();
        static readonly List<Component> deadRoots = new List<Component>();
        static Rect lastRect = new Rect(-1, -1, -1, -1);

        // Zero-alloc camera scratch + throttled UIRoot/Win32 housekeeping
        static Camera[] camScratch = new Camera[16];
        static int cachedDesignW = 1920, cachedDesignH = 1080;
        static int lastSyncSw, lastSyncSh, lastSyncCamCount = -1, lastSyncLevel = -999;
        static float nextSlowHousekeep;
        static int lastLateCamCount = -1, lastLateSw, lastLateSh, lastLateLevel = -999;
        static float nextLatePoll;
        static FieldInfo fGlobalBattle;
        static bool battleRefChecked;

        static bool IsBattleActive()
        {
            if (!battleRefChecked)
            {
                battleRefChecked = true;
                Type gg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
                if (gg != null) fGlobalBattle = Util.FindField(gg, "m_bBattle");
            }
            if (fGlobalBattle == null) return false;
            try { return (bool)fGlobalBattle.GetValue(null); } catch { return false; }
        }

        // Cached reflection handles for UIRoot.list / Broadcast / UICamera.onScreenResize / CameraControl
        static bool nguiRefInited;
        static FieldInfo fUiRootList;
        static MethodInfo mUiRootBroadcast;
        static FieldInfo fOnScreenResize;
        static bool camCtrlRefInited;
        static Type tCamControl;
        static FieldInfo fCamCtrlInst;
        static FieldInfo fCamCtrlMain;
        static FieldInfo fCamCtrlAction;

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
        public static Rect LastRect { get { return lastRect; } }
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

        // ---------------------------------------------------------------- multi-UIRoot & design aspect

        static void EnsureNguiRefs()
        {
            if (nguiRefInited) return;
            nguiRefInited = true;
            Type rt = Ngui.T("UIRoot");
            if (rt != null)
            {
                fUiRootList = Util.FindField(rt, "list");
                mUiRootBroadcast = Util.MethodByArity(rt, "Broadcast", 1);
            }
            Type ct = Ngui.T("UICamera");
            if (ct != null)
                fOnScreenResize = Util.FindField(ct, "onScreenResize");
        }

        static List<Component> GetAllUIRoots()
        {
            rootScratch.Clear();
            EnsureNguiRefs();
            if (fUiRootList != null)
            {
                try
                {
                    IList l = fUiRootList.GetValue(null) as IList;
                    if (l != null)
                    {
                        for (int i = 0; i < l.Count; i++)
                        {
                            Component c = l[i] as Component;
                            if (c != null) rootScratch.Add(c);
                        }
                    }
                }
                catch { }
            }
            if (rootScratch.Count == 0)
            {
                Type rt = Ngui.T("UIRoot");
                if (rt != null)
                {
                    try
                    {
                        UnityEngine.Object[] found = UnityEngine.Object.FindObjectsOfType(rt);
                        if (found != null)
                        {
                            for (int i = 0; i < found.Length; i++)
                            {
                                Component c = found[i] as Component;
                                if (c != null) rootScratch.Add(c);
                            }
                        }
                    }
                    catch { }
                }
            }
            return rootScratch;
        }

        public static void DesignSize(out int w, out int h)
        {
            w = 1920; h = 1080;
            List<Component> roots = GetAllUIRoots();
            for (int i = 0; i < roots.Count; i++)
            {
                Component root = roots[i];
                if (root == null) continue;
                object mw = Ngui.Get(root, "manualWidth");
                object mh = Ngui.Get(root, "manualHeight");
                if (mw is int && (int)mw > 0 && mh is int && (int)mh > 0)
                {
                    w = (int)mw;
                    h = (int)mh;
                    return;
                }
            }
        }

        static float DesignAspect()
        {
            if (lastSyncCamCount < 0) DesignSize(out cachedDesignW, out cachedDesignH);
            return cachedDesignW / (float)cachedDesignH;
        }

        static int FetchAllCameras()
        {
            int cnt = Camera.allCamerasCount;
            if (camScratch.Length < cnt + 4)
                camScratch = new Camera[Math.Max(16, cnt + 8)];
            return Camera.GetAllCameras(camScratch);
        }

        // ---------------------------------------------------------------- active state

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

        static void ClampCurrentToRange()
        {
            EnsureRange();
            int cw = Screen.width, ch = Screen.height;
            if (cw >= minW && cw <= maxW && ch >= minH && ch <= maxH) return;
            int w = Mathf.Clamp(cw, minW, maxW), h = Mathf.Clamp(ch, minH, maxH);
            Native.ResizeWindow(w, h);
        }

        // ---------------------------------------------------------------- letterbox

        static Rect ComputeTargetRect()
        {
            int sw = Screen.width, sh = Screen.height;
            if (sw <= 0 || sh <= 0) return new Rect(0, 0, 1, 1);

            float aspect = DesignAspect();
            float rw, rh;
            if (sw / (float)sh > aspect) { rh = sh; rw = sh * aspect; }
            else { rw = sw; rh = sw / aspect; }
            if (rw > sw) rw = sw; if (rh > sh) rh = sh;
            float ox = (sw - rw) * 0.5f, oy = (sh - rh) * 0.5f;
            return new Rect(ox / sw, oy / sh, rw / sw, rh / sh);
        }

        static bool ApplyRectToCamera(Camera c, Rect norm)
        {
            if (c == null || c == blackCam) return false;
            if (c.targetTexture != null) return false;
            if (!savedRects.ContainsKey(c)) savedRects[c] = c.rect;
            if (c.rect != norm)
            {
                c.rect = norm;
                return true;
            }
            return false;
        }

        static void ApplyToBattleControlCameras(Rect norm, ref bool rectChanged)
        {
            if (!camCtrlRefInited)
            {
                camCtrlRefInited = true;
                tCamControl = Util.Find("CameraControl");
                if (tCamControl != null)
                {
                    fCamCtrlInst = Util.FindField(tCamControl, "instance");
                    fCamCtrlMain = Util.FindField(tCamControl, "mainCam");
                    fCamCtrlAction = Util.FindField(tCamControl, "actionCam");
                }
            }
            if (fCamCtrlInst == null) return;
            try
            {
                UnityEngine.Object inst = fCamCtrlInst.GetValue(null) as UnityEngine.Object;
                if (inst == null) return;
                if (fCamCtrlMain != null)
                {
                    Camera mc = fCamCtrlMain.GetValue(inst) as Camera;
                    if (ApplyRectToCamera(mc, norm)) rectChanged = true;
                }
                if (fCamCtrlAction != null)
                {
                    Camera ac = fCamCtrlAction.GetValue(inst) as Camera;
                    if (ApplyRectToCamera(ac, norm)) rectChanged = true;
                }
            }
            catch { }
        }

        static void ApplyLetterbox()
        {
            int sw = Screen.width, sh = Screen.height;
            if (sw <= 0 || sh <= 0) return;

            int camCount = FetchAllCameras();
            int curLevel = Application.loadedLevel;
            float now = Time.realtimeSinceStartup;
            bool needFullHousekeep = !applied || sw != lastSyncSw || sh != lastSyncSh ||
                                     camCount != lastSyncCamCount || curLevel != lastSyncLevel ||
                                     now >= nextSlowHousekeep;

            if (needFullHousekeep)
            {
                DesignSize(out cachedDesignW, out cachedDesignH);
                lastSyncSw = sw;
                lastSyncSh = sh;
                lastSyncCamCount = camCount;
                lastSyncLevel = curLevel;
                nextSlowHousekeep = now + 1.0f;
            }

            Rect norm = ComputeTargetRect();
            bool needBlack = (Mathf.Abs(norm.x) > 1e-4f || Mathf.Abs(norm.y) > 1e-4f ||
                              Mathf.Abs(norm.width - 1f) > 1e-4f || Mathf.Abs(norm.height - 1f) > 1e-4f);
            bool rectChanged = (lastRect != norm);

            if (!applied || rectChanged || needFullHousekeep)
            {
                float minDepth = float.MaxValue;
                for (int i = 0; i < camCount; i++)
                {
                    Camera c = camScratch[i];
                    if (c == null || c == blackCam) continue;
                    if (c.targetTexture != null) continue;
                    if (c.depth < minDepth) minDepth = c.depth;
                }
                EnsureBlackCam(minDepth == float.MaxValue ? -100f : minDepth - 1f, needBlack);

                for (int i = 0; i < camCount; i++)
                {
                    if (ApplyRectToCamera(camScratch[i], norm)) rectChanged = true;
                }
                ApplyToBattleControlCameras(norm, ref rectChanged);

                if (needFullHousekeep || rectChanged)
                {
                    CleanDeadCameras();
                    OverrideUIRoots();
                    EnsureDragResize();
                }
                if (rectChanged) NotifyNguiResize();
            }
            lastRect = norm;
            applied = true;
        }

        // Re-assert camera rects after Update/Coroutines so newly enabled cameras (such as
        // battle CameraControl.actionCam) get letterboxed in the very same frame.
        public static void EnforceCameraRectsLate()
        {
            if (!applied) return;
            Rect norm = lastRect;
            if (norm.width <= 0f || norm.height <= 0f) return;

            int sw = Screen.width, sh = Screen.height;
            int camCount = Camera.allCamerasCount;
            int curLevel = Application.loadedLevel;
            float now = Time.realtimeSinceStartup;
            if (sw == lastLateSw && sh == lastLateSh && camCount == lastLateCamCount &&
                curLevel == lastLateLevel && !IsBattleActive() && now < nextLatePoll)
                return;
            lastLateSw = sw; lastLateSh = sh; lastLateCamCount = camCount; lastLateLevel = curLevel;
            nextLatePoll = now + 0.5f;

            bool rectChanged = false;
            int n = FetchAllCameras();
            for (int i = 0; i < n; i++)
            {
                if (ApplyRectToCamera(camScratch[i], norm)) rectChanged = true;
            }
            ApplyToBattleControlCameras(norm, ref rectChanged);
            if (rectChanged) NotifyNguiResize();
        }

        static void NotifyNguiResize()
        {
            EnsureNguiRefs();
            if (mUiRootBroadcast != null)
            {
                try { mUiRootBroadcast.Invoke(null, new object[] { "UpdateAnchors" }); }
                catch { }
            }
            if (fOnScreenResize != null)
            {
                try
                {
                    Delegate del = fOnScreenResize.GetValue(null) as Delegate;
                    if (del != null) del.DynamicInvoke(null);
                }
                catch { }
            }
        }

        static void EnsureBlackCam(float depth, bool needBlack)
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
            if (blackCam.enabled != needBlack) blackCam.enabled = needBlack;
            if (blackCam.depth != depth) blackCam.depth = depth;
            if (blackCam.rect.width != 1f || blackCam.rect.height != 1f) blackCam.rect = new Rect(0, 0, 1, 1);
        }

        static void OverrideUIRoots()
        {
            List<Component> roots = GetAllUIRoots();
            for (int i = 0; i < roots.Count; i++)
            {
                Component root = roots[i];
                if (root == null) continue;
                if (!savedRoots.ContainsKey(root))
                {
                    object fw = Ngui.Get(root, "fitWidth");
                    object fh = Ngui.Get(root, "fitHeight");
                    FitState fs = new FitState
                    {
                        OrigFitW = fw is bool ? (bool)fw : true,
                        OrigFitH = fh is bool ? (bool)fh : true
                    };
                    savedRoots[root] = fs;
                }
                object curW = Ngui.Get(root, "fitWidth");
                object curH = Ngui.Get(root, "fitHeight");
                if (!(curW is bool) || (bool)curW != false) Ngui.Set(root, "fitWidth", false);
                if (!(curH is bool) || (bool)curH != true) Ngui.Set(root, "fitHeight", true);
            }
            CleanDeadRoots();
        }

        // ---------------------------------------------------------------- drag-resize

        static void EnsureDragResize()
        {
            if (hwnd == IntPtr.Zero) hwnd = Native.GameHwnd();
            if (hwnd == IntPtr.Zero) return;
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
            if (savedRects.Count == 0) return;
            deadCams.Clear();
            foreach (KeyValuePair<Camera, Rect> kv in savedRects)
                if (kv.Key == null) deadCams.Add(kv.Key);
            for (int i = 0; i < deadCams.Count; i++) savedRects.Remove(deadCams[i]);
            deadCams.Clear();
        }

        static void CleanDeadRoots()
        {
            if (savedRoots.Count == 0) return;
            deadRoots.Clear();
            foreach (KeyValuePair<Component, FitState> kv in savedRoots)
                if (kv.Key == null) deadRoots.Add(kv.Key);
            for (int i = 0; i < deadRoots.Count; i++) savedRoots.Remove(deadRoots[i]);
            deadRoots.Clear();
        }

        // ---------------------------------------------------------------- restore

        public static void Restore()
        {
            bool anyCamRestored = false;
            foreach (KeyValuePair<Camera, Rect> kv in savedRects)
            {
                if (kv.Key != null)
                {
                    if (kv.Key.rect != kv.Value) anyCamRestored = true;
                    kv.Key.rect = kv.Value;
                }
            }
            savedRects.Clear();
            if (blackCam != null) { UnityEngine.Object.Destroy(blackCam.gameObject); blackCam = null; }
            foreach (KeyValuePair<Component, FitState> kv in savedRoots)
            {
                if (kv.Key != null)
                {
                    Ngui.Set(kv.Key, "fitWidth", kv.Value.OrigFitW);
                    Ngui.Set(kv.Key, "fitHeight", kv.Value.OrigFitH);
                }
            }
            savedRoots.Clear();
            OverlayFixer.ClearCache();
            if (anyCamRestored) NotifyNguiResize();
            DisableDragResize();
            lastRect = new Rect(-1, -1, -1, -1);
            lastSyncCamCount = -1;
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
            List<Component> roots = GetAllUIRoots();
            sb.AppendLine("UIRoots tracked=" + savedRoots.Count + " active=" + roots.Count);
            for (int i = 0; i < roots.Count; i++)
            {
                Component root = roots[i];
                if (root == null) continue;
                FitState fs;
                string origStr = savedRoots.TryGetValue(root, out fs) ? (" orig=" + fs.OrigFitW + "/" + fs.OrigFitH) : "";
                sb.AppendLine("  [" + root.name + "] fitWidth=" + Ngui.Get(root, "fitWidth") +
                              " fitHeight=" + Ngui.Get(root, "fitHeight") +
                              " activeHeight=" + Ngui.Get(root, "activeHeight") + origStr);
            }
            sb.AppendLine("blackCam=" + (blackCam != null ? "yes depth=" + blackCam.depth : "no") +
                          "  trackedCams=" + savedRects.Count);
            sb.AppendLine(OverlayFixer.Status());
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
