// HotkeyUI.cs - 全屏水墨圆润快捷键统一管理界面（F11 / F9 入口一键呼出）。
//
// 严格遵循 Common\docs\ui-build-playbook.md (P1-P24)：
//   - 独立 UIPanel(depth = DepthBase) + 原生设置页纹理重组 + UiKit 圆角体系
//   - 全屏自适应 Wd/Hd (F/K/Hv)，分辨率/WindowScale 热变化自动销毁重建
//   - m_bCFormOpen + m_strcFormName="cFormHotkeyManager" 世界暂停与 ESC 延迟一帧关窗防穿透
//   - 居中实时组合键录键弹窗 + 撞键互换双行 1.5s 金色脉动高亮
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class HotkeyUI
    {
        public static bool IsOpen { get; private set; }

        const string FormName = "cFormHotkeyManager";

        // 设计空间度量
        static float Wd = 1920f, Hd = 1080f, Half = 960f;
        static float F = 1f, Hv = 1f, K = 1f;
        static float AreaW = 1840f, AreaH = 776f, AreaCY = -20f;
        static float RowW = 1780f, RowStep = 74f;
        static float builtW, builtH;
        static int DepthBase = 140;
        static int uiLayer;
        static object uiFont;
        static WidgetStyle style;
        static Texture2D bgTex;

        // UI 树节点
        static GameObject root;
        static GameObject content;
        static ScrollBarRef scrollBar;
        static float maxY;
        static string feedback = "点击任意键帽可直接录入新快捷键，撞键时自动 1 对 1 互换";
        static object feedbackDot, feedbackLabel, footerHintLabel, headerHookLabel;

        // 筛选与搜索状态
        static string activeFilter = "all";   // all / mod / native / custom
        static string searchQuery = "";
        static object searchInput;
        static string lastPolledSearch = "";
        static readonly Dictionary<string, TabBtnRef> filterTabs = new Dictionary<string, TabBtnRef>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, TabBtnRef> moveStyleBtns = new Dictionary<string, TabBtnRef>(StringComparer.OrdinalIgnoreCase);
        static RoundRef rclickBtnBg, rclickBtnFr;
        static object rclickBtnLbl;

        // 列表行缓存与互换高亮计时
        static readonly List<GameObject> listNodes = new List<GameObject>();
        static readonly List<ActionRowRef> rowRefs = new List<ActionRowRef>();
        static readonly Dictionary<string, float> highlightUntil = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        static string pendingFocusId;

        // 弹窗状态
        static GameObject captureModal;
        static object capturePreviewLbl, captureHintLbl;
        static string lastCapturePreviewText = "";
        static GameObject confirmResetModal;
        static int lastUiRevision = -1;

        // 面板状态流转
        static bool pendingEscClose;
        static bool returnToModManager;
        static bool closingViaKey;

        // 调色板
        static readonly Color Ink = UiKit.Ink;
        static readonly Color Teal = UiKit.Teal;
        static readonly Color TealBright = UiKit.TealBright;
        static readonly Color Gold = UiKit.Gold;
        static readonly Color CardEven = new Color(0.025f, 0.058f, 0.078f, 0.72f);
        static readonly Color CardOdd = new Color(0.018f, 0.044f, 0.062f, 0.56f);
        static readonly Color CardHover = new Color(0.065f, 0.175f, 0.215f, 0.84f);
        static readonly Color CardBorderNorm = new Color(0.08f, 0.36f, 0.42f, 0.45f);
        static readonly Color CardBorderSwap = new Color(0.98f, 0.84f, 0.42f, 0.96f);
        static readonly Color Mist = new Color(0.76f, 0.86f, 0.86f, 0.96f);
        static readonly Color DimBorder = new Color(0.24f, 0.28f, 0.28f, 0.55f);
        static readonly Color DimText = new Color(0.52f, 0.56f, 0.54f, 0.82f);
        static readonly Color DangerBd = new Color(0.76f, 0.32f, 0.28f, 0.92f);
        static readonly Color DangerTxt = new Color(0.98f, 0.76f, 0.72f, 1f);

        sealed class TabBtnRef
        {
            public string Key;
            public RoundRef BgRef;
            public RoundRef FrRef;
            public object Label;
        }

        sealed class ActionRowRef
        {
            public string Id;
            public HotkeyActionDef Def;
            public GameObject Node;
            public RoundRef BgRef;
            public RoundRef FrameRef;
            public Color BaseBg;
            public bool Hovered;
            public GameObject DirtyDot;
            public GameObject KeyBtn;
            public RoundRef KeyBgRef;
            public RoundRef KeyFrRef;
            public object KeyLbl;
            public GameObject ClearBtn;
            public GameObject ResetBtn;
            public RoundRef ResetFrRef;
            public object ResetLbl;
            public float YCenter;
        }

        static float Y(float y1080) { return y1080 * Hv; }

        static void MeasureDesignSpace(GameObject uiRoot)
        {
            Wd = 1920f; Hd = 1080f;
            try
            {
                Camera cam = uiRoot.GetComponentInChildren<Camera>();
                if (cam != null && cam.orthographic && cam.pixelHeight > 1f && uiRoot.transform.lossyScale.x > 1e-6f)
                {
                    float ppu = cam.pixelHeight / (2f * cam.orthographicSize);
                    float dpp = 1f / (ppu * uiRoot.transform.lossyScale.x);
                    Wd = cam.pixelWidth * dpp;
                    Hd = cam.pixelHeight * dpp;
                }
            }
            catch { }
            if (Wd < 800f) Wd = 800f;
            if (Hd < 600f) Hd = 600f;
            Half = Wd * 0.5f;
            F = Wd / 1920f;
            Hv = Hd / 1080f;
            AreaW = Wd - 64f;
            K = AreaW / 1840f;
            AreaH = 740f * Hv;
            AreaCY = -26f * Hv;
            RowW = AreaW - 44f;
            RowStep = 74f * Hv;
        }

        // ---- form-open 世界暂停契约 ----

        static IList FormNames()
        {
            try
            {
                Type ps = Util.Find("PlayerStatus");
                if (ps == null) return null;
                FieldInfo inf = ps.GetField("m_Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object inst = inf != null ? inf.GetValue(null) : null;
                if (inst == null) return null;
                FieldInfo lf = inst.GetType().GetField("m_strcFormName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                return lf != null ? lf.GetValue(inst) as IList : null;
            }
            catch { return null; }
        }

        static bool CFormOpen()
        {
            try
            {
                Type gg = Util.Find("GameGlobal");
                if (gg == null) return false;
                FieldInfo f = gg.GetField("m_bCFormOpen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object v = f != null ? f.GetValue(null) : null;
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        static void SetCFormOpen(bool open)
        {
            try
            {
                Type gg = Util.Find("GameGlobal");
                if (gg == null) return;
                FieldInfo f = gg.GetField("m_bCFormOpen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (f != null) f.SetValue(null, open);
            }
            catch { }
        }

        static void RegisterForm(bool add)
        {
            IList names = FormNames();
            if (names == null) return;
            if (add) { if (!names.Contains(FormName)) names.Add(FormName); }
            else names.Remove(FormName);
        }

        // ---- 跨程序集关闭/重开 ModManager ----

        static bool TryCloseModManagerIfOpen()
        {
            try
            {
                GameObject mgr = Util.FindUiChild("cFormModManager");
                if (mgr == null || !mgr.activeInHierarchy) return false;
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    Type t = null;
                    try { t = all[i].GetType("ModManager.ManagerUI", false); } catch { }
                    if (t == null) continue;
                    MethodInfo mc = t.GetMethod("Close", BindingFlags.Public | BindingFlags.Static);
                    if (mc != null)
                    {
                        mc.Invoke(null, null);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static void TryReopenModManager()
        {
            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    Type t = null;
                    try { t = all[i].GetType("ModManager.ManagerUI", false); } catch { }
                    if (t == null) continue;
                    MethodInfo mo = t.GetMethod("Open", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    if (mo != null)
                    {
                        mo.Invoke(null, null);
                        return;
                    }
                }
            }
            catch { }
        }

        static void CloseOtherModOverlays()
        {
            string[] typeNames = new string[] {
                "WuxiaCodex.CodexUI",
                "WuxiaMap.FullMapUI"
            };
            try
            {
                Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < all.Length; i++)
                {
                    for (int j = 0; j < typeNames.Length; j++)
                    {
                        Type t = null;
                        try { t = all[i].GetType(typeNames[j], false); } catch { }
                        if (t == null) continue;
                        PropertyInfo pOpen = t.GetProperty("IsOpen", BindingFlags.Public | BindingFlags.Static);
                        bool op = pOpen != null && (bool)pOpen.GetValue(null, null);
                        if (!op) continue;
                        MethodInfo mc = t.GetMethod("Close", BindingFlags.Public | BindingFlags.Static);
                        if (mc != null) mc.Invoke(null, null);
                    }
                }
            }
            catch { }
        }

        static void CloseNativeSystemIfOpen()
        {
            try
            {
                GameObject sys = Util.FindUiChild("cFormSystem");
                Transform grp = sys != null ? sys.transform.Find("Group") : null;
                if (grp != null && grp.gameObject.activeSelf)
                {
                    object layer = Util.GetLayer(Util.Find("Heluo.Wulin.UI.UISystem"));
                    if (layer != null)
                    {
                        MethodInfo fc = layer.GetType().GetMethod("FormClose",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (fc != null) fc.Invoke(layer, null);
                    }
                }
            }
            catch { }
        }

        // ---- 生命周期 ----

        public static void Toggle()
        {
            if (IsOpen)
            {
                closingViaKey = true;
                Close();
                closingViaKey = false;
            }
            else Open(null);
        }

        public static bool Open(string focusActionId)
        {
            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
            if (uiRoot == null || !uiRoot.activeInHierarchy)
            {
                Log.Line("HotkeyUI.Open denied: UI Root inactive (likely in battle)");
                return false;
            }

            bool fromMgr = TryCloseModManagerIfOpen();
            if (!IsOpen) returnToModManager = fromMgr;
            else if (fromMgr) returnToModManager = true;

            CloseOtherModOverlays();
            CloseNativeSystemIfOpen();

            pendingEscClose = false;
            pendingFocusId = focusActionId;
            if (!string.IsNullOrEmpty(focusActionId))
            {
                activeFilter = "all";
                searchQuery = "";
                lastPolledSearch = "";
                highlightUntil[focusActionId] = Time.realtimeSinceStartup + 2.2f;
            }

            IsOpen = true;
            BuildAll();
            if (!IsOpen) return false;

            RegisterForm(true);
            SetCFormOpen(true);

            if (!string.IsNullOrEmpty(pendingFocusId))
            {
                FocusActionRow(pendingFocusId);
                pendingFocusId = null;
            }
            Log.Line("HotkeyUI open (focus=" + (focusActionId ?? "none") + ")");
            return true;
        }

        public static void Close()
        {
            if (!IsOpen && root == null) return;
            if (HotkeyEngine.IsCapturing) HotkeyEngine.CancelCapture();
            CloseCaptureModalOnly();
            CloseConfirmResetModal();

            IsOpen = false;
            pendingEscClose = false;
            bool reopenMgr = returnToModManager && !closingViaKey;
            returnToModManager = false;

            Teardown();
            RegisterForm(false);
            IList names = FormNames();
            if (names == null || names.Count == 0) SetCFormOpen(false);
            Log.Line("HotkeyUI closed (reopenModMgr=" + reopenMgr + ")");

            if (reopenMgr) TryReopenModManager();
        }

        static void Teardown()
        {
            listNodes.Clear();
            rowRefs.Clear();
            filterTabs.Clear();
            moveStyleBtns.Clear();
            rclickBtnBg = null;
            rclickBtnFr = null;
            rclickBtnLbl = null;
            searchInput = null;
            scrollBar = null;
            content = null;
            captureModal = null;
            capturePreviewLbl = null;
            captureHintLbl = null;
            confirmResetModal = null;
            feedbackDot = null;
            feedbackLabel = null;
            footerHintLabel = null;
            headerHookLabel = null;

            if (root != null)
            {
                root.SetActive(false);
                root.transform.parent = null;
                UnityEngine.Object.Destroy(root);
                root = null;
            }
            Ngui.CleanHandlers();
        }

        public static void Tick()
        {
            if (!IsOpen) return;

            if (pendingEscClose)
            {
                pendingEscClose = false;
                Close();
                return;
            }

            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
            if (uiRoot == null || !uiRoot.activeInHierarchy)
            {
                Close();
                return;
            }

            // 分辨率 / WindowScale 热变化重建
            MeasureDesignSpace(uiRoot);
            if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f)
            {
                string keepFocus = HotkeyEngine.IsCapturing ? HotkeyEngine.CaptureActionId : null;
                BuildAll();
                if (keepFocus != null) BuildCaptureModal(keepFocus);
                return;
            }

            // 录键中实时更新预览文字；Esc 关弹窗由 HotkeyEngine 处理
            if (HotkeyEngine.IsCapturing)
            {
                if (capturePreviewLbl != null)
                {
                    string pv = HotkeyEngine.CapturePreview ?? "请按下新快捷键…";
                    if (pv != lastCapturePreviewText)
                    {
                        lastCapturePreviewText = pv;
                        Ngui.SetText(capturePreviewLbl, pv);
                    }
                }
            }
            else if (InputHook.RawGetKeyDown(27) || RightClickEsc.IsSyntheticEscThisFrame())
            {
                RightClickEsc.ConsumeEscThisFrame();
                if (confirmResetModal != null) CloseConfirmResetModal();
                else if (HotkeyEngine.IsCapturingOrCooling()) { }
                else if (IsSearchFocused()) BlurSearch();
                else pendingEscClose = true;
            }

            if (!CFormOpen()) SetCFormOpen(true);
            IList hn = FormNames();
            if (hn != null && !hn.Contains(FormName)) hn.Add(FormName);

            PollSearchBox();
            if (HotkeyRegistry.Revision != lastUiRevision && !HotkeyEngine.IsCapturing)
            {
                lastUiRevision = HotkeyRegistry.Revision;
                RebuildRows(true);
                if (headerHookLabel != null) Ngui.SetText(headerHookLabel, BuildHookSummaryText());
                UpdateFeedbackUi();
            }
            TickSwapHighlights();
        }

        // ---- 面板建造 ----

        static void BuildAll()
        {
            Teardown();

            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
            if (uiRoot == null) { IsOpen = false; return; }
            if (uiFont == null) uiFont = Ngui.FindUIFont("ChnieseFont");
            if (uiFont == null) { IsOpen = false; return; }

            if (style == null)
            {
                GameObject sys = Util.FindUiChild("cFormSystem");
                if (sys != null)
                {
                    uiLayer = sys.layer;
                    Transform grp = sys.transform.Find("Group");
                    if (grp != null)
                        foreach (Transform c in grp)
                            if (c.name == "BtnSystemBase") { style = Ngui.ReadButtonStyle(c.gameObject); break; }
                }
                if (style == null) style = new WidgetStyle();
            }
            if (uiLayer == 0) uiLayer = uiRoot.layer;
            if (bgTex == null) bgTex = Ngui.FindSettingsTexture();
            if (bgTex == null) { IsOpen = false; return; }

            DepthBase = 140;
            try
            {
                Type pt = Ngui.T("UIPanel");
                Component rp = uiRoot.GetComponent(pt);
                IEnumerable ws = rp != null ? Ngui.Get(rp, "widgets") as IEnumerable : null;
                int max = 0;
                if (ws != null)
                    foreach (object w in ws)
                    {
                        object d = Ngui.Get(w, "mDepth");
                        if (d is int && (int)d > max) max = (int)d;
                    }
                if (max > 0) DepthBase = max + 20;
            }
            catch { }

            MeasureDesignSpace(uiRoot);
            builtW = Wd; builtH = Hd;

            Ngui.DepthOffset = DepthBase;
            root = Ngui.Node(FormName, uiRoot.transform, Vector3.zero);
            root.layer = uiLayer;
            root.SetActive(false);
            Ngui.Panel(root, DepthBase);

            // 全屏遮罩 + 原版设置页背景裁剪重组
            GameObject bg = Ngui.Node("Background", root.transform, Vector3.zero);
            UiKit.Solid(bg, Ink, (int)Wd, (int)Hd, 0);
            Ngui.Box(bg, Wd, Hd, style != null && style.Trigger);
            Ngui.Click(bg, delegate { });

            UiKit.Crop(bgTex, Ngui.Node("Body", root.transform, Vector3.zero), new Rect(0f, 0.1204f, 1f, 0.5463f), (int)Wd, (int)Hd, 0, Vector3.zero);
            UiKit.Crop(bgTex, Ngui.Node("WoodTop", root.transform, Vector3.zero), new Rect(0f, 0.9907f, 1f, 0.0093f), (int)Wd, 10, 1, new Vector3(0, Hd / 2f - 5f, 0));
            UiKit.Crop(bgTex, Ngui.Node("WoodBottom", root.transform, Vector3.zero), new Rect(0, 0, 1, 0.0093f), (int)Wd, 10, 1, new Vector3(0, -Hd / 2f + 5f, 0));
            UiKit.Crop(bgTex, Ngui.Node("BandL", root.transform, Vector3.zero), new Rect(0f, 0.9352f, 0.3125f, 0.0556f), (int)(0.3125f * Wd), 60, 1, new Vector3(-0.34375f * Wd, Y(500), 0));
            UiKit.Crop(bgTex, Ngui.Node("BandC1", root.transform, Vector3.zero), new Rect(0.3125f, 0.9352f, 0.1354f, 0.0556f), (int)(0.1875f * Wd), 60, 1, new Vector3(-0.09375f * Wd, Y(500), 0));
            UiKit.Crop(bgTex, Ngui.Node("BandC2", root.transform, Vector3.zero), new Rect(0.5521f, 0.9352f, 0.1354f, 0.0556f), (int)(0.1875f * Wd), 60, 1, new Vector3(0.09375f * Wd, Y(500), 0));
            UiKit.Crop(bgTex, Ngui.Node("BandR", root.transform, Vector3.zero), new Rect(0.6875f, 0.9352f, 0.3125f, 0.0556f), (int)(0.3125f * Wd), 60, 1, new Vector3(0.34375f * Wd, Y(500), 0));

            Rect line = new Rect(0f, 0.9278f, 1f, 0.0037f);
            UiKit.Crop(bgTex, Ngui.Node("LineTop", root.transform, Vector3.zero), line, (int)Wd, 4, 1, new Vector3(0, Y(462), 0));
            UiKit.Crop(bgTex, Ngui.Node("LineTool", root.transform, Vector3.zero), line, (int)AreaW, 2, 1, new Vector3(0f, Y(368), 0));
            UiKit.Crop(bgTex, Ngui.Node("LineBottom", root.transform, Vector3.zero), line, (int)Wd, 4, 1, new Vector3(0, Y(-415), 0));

            GameObject title = Ngui.Node("Title", root.transform, new Vector3(0, Y(500), 0));
            UiKit.Shadow(Ngui.Label(title, uiFont, "快捷键管理", 42, Gold, 4, "Center", "Center", false, 0));

            // 顶栏右侧：原生钩子健康胶囊
            BuildHeaderStatusPill();

            // 工具条：4 个筛选 Tab + 搜索框 + 全部恢复默认
            BuildToolbar();

            // 滚动列表区
            GameObject area = UiKit.ScrollArea(root.transform, "HotkeyScroll", 0f, AreaCY, AreaW, AreaH, DepthBase + 2, style, out content);
            Ngui.DragWire(area, delegate(GameObject g, Vector2 d) { UiKit.ScrollBy(content, d.y, maxY); SyncScroll(); });
            Ngui.Scroll(area, delegate(GameObject g, float d) { UiKit.ScrollBy(content, -d * 300f, maxY); SyncScroll(); });
            Ngui.DepthOffset = DepthBase;
            scrollBar = UiKit.AttachScrollBar(area, content, AreaW, AreaH, style, delegate { return maxY; });

            // 底栏
            BuildFooter();

            lastUiRevision = HotkeyRegistry.Revision;
            RebuildRows(false);
            root.SetActive(true);
            SyncScroll();
        }

        static void BuildHeaderStatusPill()
        {
            float px = Half - 220f * K;
            GameObject pill = Ngui.Node("HookPill", root.transform, new Vector3(px, Y(498), 0));
            bool ok = InputHook.ProbePassed;
            Color bgCol = ok ? new Color(0.04f, 0.14f, 0.16f, 0.85f) : new Color(0.24f, 0.08f, 0.08f, 0.88f);
            Color bdCol = ok ? new Color(0.18f, 0.62f, 0.66f, 0.82f) : DangerBd;
            UiKit.RoundSolid(pill.transform, "Bg", Vector3.zero, (int)(360f * K), 32, 12, bgCol, 3);
            UiKit.RoundFrame(pill.transform, "Bd", Vector3.zero, (int)(360f * K), 32, 12, 1, bdCol, 4);
            headerHookLabel = Ngui.Label(Ngui.Node("Lbl", pill.transform, Vector3.zero), uiFont,
                BuildHookSummaryText(), 15, ok ? new Color(0.80f, 0.94f, 0.92f) : DangerTxt, 5, "Center", "Center", false, 0);
            Ngui.Set(headerHookLabel, "mEncoding", false);
        }

        static string BuildHookSummaryText()
        {
            string hs = InputHook.ProbePassed ? ("原生接管正常 (" + InputHook.Mode + ")") : "原生钩子降级（仅Mod热键生效）";
            return "共 " + HotkeyRegistry.Defs.Count + " 项 · " + hs;
        }

        static void BuildToolbar()
        {
            float ty = Y(416);
            float startX = -AreaW * 0.5f + 86f * K;
            string[][] tabs = new string[][] {
                new string[] { "all", "全部" },
                new string[] { "mod", "Mod 快捷键" },
                new string[] { "native", "游戏原生" },
                new string[] { "custom", "已自定义" }
            };
            float tabW = 152f * K;
            float gap = 14f * K;
            for (int i = 0; i < tabs.Length; i++)
            {
                string key = tabs[i][0];
                string lbl = tabs[i][1];
                float cx = startX + i * (tabW + gap);
                GameObject go = Ngui.Node("Tab_" + key, root.transform, new Vector3(cx, ty, 0));
                bool active = string.Equals(activeFilter, key, StringComparison.OrdinalIgnoreCase);
                Color bgNorm = active ? new Color(0.10f, 0.34f, 0.38f, 0.92f) : new Color(0.03f, 0.08f, 0.11f, 0.72f);
                Color frNorm = active ? Gold : Teal;
                RoundRef bgR = UiKit.RoundSolid(go.transform, "Bg", Vector3.zero, (int)tabW, 38, 10, bgNorm, 4);
                RoundRef frR = UiKit.RoundFrame(go.transform, "Fr", Vector3.zero, (int)tabW, 38, 10, 2, frNorm, 5);
                object lb = Ngui.Label(Ngui.Node("Lbl", go.transform, Vector3.zero), uiFont, lbl, 19,
                    active ? Gold : Color.white, 6, "Center", "Center", false, 0);
                UiKit.Shadow(lb);
                Ngui.Box(go, tabW, 38, style != null && style.Trigger);
                string capturedKey = key;
                Ngui.Click(go, delegate { SelectFilter(capturedKey); });

                TabBtnRef tr = new TabBtnRef();
                tr.Key = key;
                tr.BgRef = bgR;
                tr.FrRef = frR;
                tr.Label = lb;
                filterTabs[key] = tr;

                Ngui.HoverWire(go, delegate(GameObject g, bool over)
                {
                    bool act = string.Equals(activeFilter, capturedKey, StringComparison.OrdinalIgnoreCase);
                    bgR.SetColor(act ? new Color(0.12f, 0.38f, 0.42f, 0.96f) : (over ? new Color(0.07f, 0.22f, 0.26f, 0.88f) : new Color(0.03f, 0.08f, 0.11f, 0.72f)));
                    frR.SetColor(act ? Gold : (over ? TealBright : Teal));
                });
            }

            // 搜索框（位于中右）
            float searchCx = 250f * K;
            int searchW = (int)(360f * K);
            GameObject sb = Ngui.Node("SearchBox", root.transform, new Vector3(searchCx, ty, 0));
            UiKit.RoundSolid(sb.transform, "Bg", Vector3.zero, searchW, 38, 9, new Color(0.02f, 0.045f, 0.06f, 0.92f), 4);
            RoundRef sfr = UiKit.RoundFrame(sb.transform, "Fr", Vector3.zero, searchW, 38, 9, 2, Teal, 5);
            GameObject sl = Ngui.Node("Lbl", sb.transform, new Vector3(-searchW * 0.5f + 16f, 0f, 0f));
            object sLbl = Ngui.Label(sl, uiFont, searchQuery, 18, Color.white, 6, "Left", "Left", false, 0);
            Ngui.Set(sLbl, "mEncoding", false);
            Ngui.Set(sLbl, "mWidth", searchW - 84);
            Ngui.Set(sLbl, "mHeight", 32);
            Ngui.Set(sLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(sLbl);
            searchInput = Ngui.Input(sb, sLbl, "None", 32);
            Ngui.Set(searchInput, "label", sLbl);
            Ngui.Set(searchInput, "value", searchQuery);
            Ngui.Box(sb, searchW - 44f, 38, style != null && style.Trigger);
            UiKit.AddRoundHover(sb, null, Color.clear, Color.clear, sfr, Teal, TealBright);

            // 搜索框占位符 / 清空按钮
            GameObject clr = UiKit.GhostButton(root.transform, "BtnSearchClear",
                new Vector3(searchCx + searchW * 0.5f - 26f, ty, 0), 34, 30, "×", 18,
                DimBorder, Mist, delegate
                {
                    searchQuery = "";
                    lastPolledSearch = "";
                    if (searchInput != null) Ngui.Set(searchInput, "value", "");
                    RebuildRows(false);
                }, uiFont, style);

            GameObject sHint = Ngui.Node("SearchLbl", root.transform, new Vector3(searchCx - searchW * 0.5f - 14f, ty, 0));
            Ngui.Label(sHint, uiFont, "筛选", 18, Mist, 5, "Right", "Right", false, 0);

            // 全部恢复默认按钮
            UiKit.GhostButton(root.transform, "BtnResetAll",
                new Vector3(AreaW * 0.5f - 104f * K, ty, 0), (int)(172f * K), 38, "全部恢复默认", 18,
                DangerBd, DangerTxt, delegate { BuildConfirmResetModal(); }, uiFont, style);
        }

        static void BuildFooter()
        {
            GameObject fbd = Ngui.Node("FeedbackDot", root.transform, new Vector3(-Half + 34f, Y(-472), 0));
            feedbackDot = UiKit.Circle(fbd, new Color(0.45f, 0.90f, 0.55f), 10, 4);

            float fbW = Mathf.Max(260f, Wd * 0.52f);
            GameObject fb = Ngui.Node("Feedback", root.transform, new Vector3(-Half + 54f, Y(-472), 0));
            feedbackLabel = Ngui.Label(fb, uiFont, feedback, 18, new Color(0.92f, 0.90f, 0.72f), 4, "Left", "Left", false, 0);
            Ngui.Set(feedbackLabel, "mEncoding", false);
            Ngui.Set(feedbackLabel, "mWidth", (int)fbW);
            Ngui.Set(feedbackLabel, "mHeight", 32);
            Ngui.Set(feedbackLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(feedbackLabel);

            GameObject hint = Ngui.Node("Hint", root.transform, new Vector3(0.32f * Wd, Y(-472), 0));
            footerHintLabel = Ngui.Label(hint, uiFont, FooterHintText(), 16,
                new Color(0.62f, 0.66f, 0.64f), 4, "Right", "Right", false, 0);

            UiKit.NativeConfirmButton(root.transform, "BtnClose", new Vector3(0.425f * Wd, Y(-472), 0),
                (int)(172f * F), 58, delegate { Close(); }, style, null, uiFont);
            UpdateFeedbackUi();
        }

        static string FooterHintText()
        {
            string toggleStr = HotkeyRegistry.GetCombo("hotkeymanager.toggle").ToDisplay();
            string escStr = HotkeyRegistry.RightClickEscEnabled ? "ESC / 右键" : "ESC";
            return toggleStr + " / " + escStr + " 关闭 · 点击键帽录入新键 · 撞键自动互换";
        }

        // ---- 筛选 / 列表构建 ----

        static void SelectFilter(string key)
        {
            if (string.Equals(activeFilter, key, StringComparison.OrdinalIgnoreCase)) return;
            activeFilter = key;
            RefreshFilterTabVisuals();
            RebuildRows(false);
        }

        static void RefreshFilterTabVisuals()
        {
            foreach (KeyValuePair<string, TabBtnRef> kv in filterTabs)
            {
                bool active = string.Equals(activeFilter, kv.Key, StringComparison.OrdinalIgnoreCase);
                TabBtnRef t = kv.Value;
                if (t.BgRef != null) t.BgRef.SetColor(active ? new Color(0.10f, 0.34f, 0.38f, 0.92f) : new Color(0.03f, 0.08f, 0.11f, 0.72f));
                if (t.FrRef != null) t.FrRef.SetColor(active ? Gold : Teal);
                if (t.Label != null) Ngui.SetColor(t.Label, active ? Gold : Color.white);
            }
        }

        static bool MatchesFilter(HotkeyActionDef d)
        {
            if (d == null) return false;
            bool isNative = d.NativeKeyCode > 0;
            if (activeFilter == "mod" && isNative) return false;
            if (activeFilter == "native" && !isNative) return false;
            if (activeFilter == "custom" && !HotkeyRegistry.IsDirty(d.Id)) return false;

            string q = (searchQuery ?? "").Trim();
            if (q.Length == 0) return true;

            HotkeyCombo c = HotkeyRegistry.GetCombo(d.Id);
            return d.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   d.Description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   d.OwnerMod.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   d.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   c.ToDisplay().IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   c.ToSpec().IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static void RebuildRows(bool preserveScroll)
        {
            if (content == null) return;
            float savedY = content.transform.localPosition.y;

            for (int i = 0; i < listNodes.Count; i++)
            {
                if (listNodes[i] != null)
                {
                    listNodes[i].SetActive(false);
                    listNodes[i].transform.parent = null;
                    UnityEngine.Object.Destroy(listNodes[i]);
                }
            }
            listNodes.Clear();
            rowRefs.Clear();
            moveStyleBtns.Clear();
            rclickBtnBg = null;
            rclickBtnFr = null;
            rclickBtnLbl = null;

            Ngui.DepthOffset = DepthBase;
            float cursorY = AreaH * 0.5f - 28f * Hv;

            List<HotkeyActionDef> filtered = new List<HotkeyActionDef>();
            for (int i = 0; i < HotkeyRegistry.Defs.Count; i++)
                if (MatchesFilter(HotkeyRegistry.Defs[i])) filtered.Add(HotkeyRegistry.Defs[i]);

            if (filtered.Count == 0)
            {
                GameObject emp = Ngui.Node("EmptyMsg", content.transform, new Vector3(0f, 0f, 0f));
                listNodes.Add(emp);
                Ngui.Label(emp, uiFont, "当前筛选条件下没有匹配的快捷键条目", 22, Mist, 5, "Center", "Center", false, 0);
                maxY = 0f;
                UiKit.SetScroll(content, 0f, 0f);
                SyncScroll();
                return;
            }

            string lastCat = null;
            int rowIdx = 0;
            for (int i = 0; i < filtered.Count; i++)
            {
                HotkeyActionDef d = filtered[i];
                if (!string.Equals(lastCat, d.Category, StringComparison.Ordinal))
                {
                    lastCat = d.Category;
                    if (i > 0) cursorY -= 10f * Hv;
                    GameObject hdr = BuildCategoryHeader(lastCat, cursorY);
                    listNodes.Add(hdr);
                    cursorY -= 38f * Hv;
                }

                ActionRowRef r = BuildActionRow(d, rowIdx, cursorY - 22f * Hv);
                rowRefs.Add(r);
                listNodes.Add(r.Node);
                cursorY -= RowStep;
                rowIdx++;
            }

            float contentH = (AreaH * 0.5f - cursorY) + 18f * Hv;
            maxY = Mathf.Max(0f, contentH - AreaH);
            UiKit.SetScroll(content, preserveScroll ? savedY : 0f, maxY);
            SyncScroll();
            Ngui.CleanHandlers();
        }

        static GameObject BuildCategoryHeader(string cat, float y)
        {
            GameObject go = Ngui.Node("CatHdr_" + cat, content.transform, new Vector3(0f, y, 0f));
            string title = CategoryLabel(cat);
            UiKit.RoundSolid(go.transform, "Accent", new Vector3(-RowW * 0.5f + 8f, 0f, 0f), 6, 22, 3, Gold, 4);
            object lbl = Ngui.Label(Ngui.Node("Lbl", go.transform, new Vector3(-RowW * 0.5f + 22f, 0f, 0f)),
                uiFont, title, 18, Gold, 5, "Left", "Left", false, 0);
            UiKit.Shadow(lbl);
            if (cat == "mapmove")
            {
                float sepL = -RowW * 0.5f + 220f * K;
                float sepR = RowW * 0.5f - 326f * K;
                float sepW = sepR - sepL;
                if (sepW > 40f)
                    UiKit.Solid(Ngui.Node("Sep", go.transform, new Vector3((sepL + sepR) * 0.5f, 0f, 0f)),
                        new Color(0.09f, 0.44f, 0.50f, 0.36f), (int)sepW, 1, 3);
                BuildMapMoveStyleButtons(go.transform);
            }
            else
            {
                UiKit.Solid(Ngui.Node("Sep", go.transform, new Vector3(110f * K, 0f, 0f)),
                    new Color(0.09f, 0.44f, 0.50f, 0.36f), (int)(RowW - 260f * K), 1, 3);
            }
            return go;
        }

        static void BuildMapMoveStyleButtons(Transform parent)
        {
            Ngui.Label(Ngui.Node("StyleLbl", parent, new Vector3(RowW * 0.5f - 268f * K, 0f, 0f)),
                uiFont, "风格", 16, Mist, 5, "Right", "Right", false, 0);

            string[][] presets = new string[][] {
                new string[] { "PresetMove_WASD",   "WASD",   "WASD" },
                new string[] { "PresetMove_Arrows", "方向键", "方向键" },
                new string[] { "PresetMove_Off",    "关闭",   "关闭" }
            };
            float[] xs = new float[] { RowW * 0.5f - 218f * K, RowW * 0.5f - 132f * K, RowW * 0.5f - 46f * K };
            int bw = (int)(78f * K);

            for (int i = 0; i < presets.Length; i++)
            {
                string nodeName = presets[i][0];
                string styleKey = presets[i][1];
                string text = presets[i][2];
                GameObject btn = Ngui.Node(nodeName, parent, new Vector3(xs[i], 0f, 0f));
                bool act = string.Equals(HotkeyRegistry.MapMoveStyle, styleKey, StringComparison.Ordinal);
                Color bgCol = act ? new Color(0.10f, 0.34f, 0.38f, 0.92f) : new Color(0.03f, 0.08f, 0.11f, 0.72f);
                Color frCol = act ? Gold : Teal;
                RoundRef bgR = UiKit.RoundSolid(btn.transform, "Bg", Vector3.zero, bw, 28, 8, bgCol, 4);
                RoundRef frR = UiKit.RoundFrame(btn.transform, "Fr", Vector3.zero, bw, 28, 8, 2, frCol, 5);
                object lb = Ngui.Label(Ngui.Node("Lbl", btn.transform, Vector3.zero), uiFont, text, 16,
                    act ? Gold : Color.white, 6, "Center", "Center", false, 0);
                Ngui.Box(btn, bw, 28, style != null && style.Trigger);
                WireScroll(btn);

                TabBtnRef tr = new TabBtnRef();
                tr.Key = styleKey;
                tr.BgRef = bgR;
                tr.FrRef = frR;
                tr.Label = lb;
                moveStyleBtns[styleKey] = tr;

                string capturedStyle = styleKey;
                Ngui.Click(btn, delegate
                {
                    feedback = HotkeyRegistry.SetMapMoveStyle(capturedStyle);
                    float now = Time.realtimeSinceStartup;
                    highlightUntil["mapmove.up"] = now + 1.5f;
                    highlightUntil["mapmove.down"] = now + 1.5f;
                    highlightUntil["mapmove.left"] = now + 1.5f;
                    highlightUntil["mapmove.right"] = now + 1.5f;
                    UpdateFeedbackUi();
                    RefreshMoveStyleVisuals();
                    RefreshAllRows();
                });
                Ngui.HoverWire(btn, delegate(GameObject g, bool over)
                {
                    bool curAct = string.Equals(HotkeyRegistry.MapMoveStyle, capturedStyle, StringComparison.Ordinal);
                    bgR.SetColor(curAct ? new Color(0.12f, 0.38f, 0.42f, 0.96f) : (over ? new Color(0.07f, 0.22f, 0.26f, 0.88f) : new Color(0.03f, 0.08f, 0.11f, 0.72f)));
                    frR.SetColor(curAct ? Gold : (over ? TealBright : Teal));
                });
            }
        }

        static void RefreshMoveStyleVisuals()
        {
            foreach (KeyValuePair<string, TabBtnRef> kv in moveStyleBtns)
            {
                bool act = string.Equals(HotkeyRegistry.MapMoveStyle, kv.Key, StringComparison.Ordinal);
                TabBtnRef t = kv.Value;
                if (t.BgRef != null) t.BgRef.SetColor(act ? new Color(0.10f, 0.34f, 0.38f, 0.92f) : new Color(0.03f, 0.08f, 0.11f, 0.72f));
                if (t.FrRef != null) t.FrRef.SetColor(act ? Gold : Teal);
                if (t.Label != null) Ngui.SetColor(t.Label, act ? Gold : Color.white);
            }
        }

        static void ApplyRightClickBtnVisual(bool hovered)
        {
            if (rclickBtnBg == null || rclickBtnFr == null || rclickBtnLbl == null) return;
            bool on = HotkeyRegistry.RightClickEscEnabled;
            Ngui.SetText(rclickBtnLbl, on ? "右键等效：开" : "右键等效：关");
            if (on)
            {
                rclickBtnBg.SetColor(hovered ? new Color(0.10f, 0.34f, 0.38f, 0.95f) : new Color(0.05f, 0.22f, 0.26f, 0.90f));
                rclickBtnFr.SetColor(hovered ? Gold : TealBright);
                Ngui.SetColor(rclickBtnLbl, Color.white);
            }
            else
            {
                rclickBtnBg.SetColor(hovered ? new Color(0.10f, 0.14f, 0.16f, 0.88f) : new Color(0.03f, 0.05f, 0.07f, 0.78f));
                rclickBtnFr.SetColor(hovered ? TealBright : DimBorder);
                Ngui.SetColor(rclickBtnLbl, hovered ? Color.white : DimText);
            }
        }

        static string CategoryLabel(string cat)
        {
            switch (cat)
            {
                case "core": return "核心框架（常驻启用）";
                case "mod": return "玩法与界面 Mod 快捷键";
                case "mapmove": return "大地图八向移动";
                case "third_party": return "三方 Mod 快捷键";
                case "native_common": return "游戏原生 · 常规与探索快捷键";
                case "native_battle": return "游戏原生 · 战斗快捷键";
                default: return cat;
            }
        }

        static ActionRowRef BuildActionRow(HotkeyActionDef d, int rowIdx, float cy)
        {
            ActionRowRef r = new ActionRowRef();
            r.Id = d.Id;
            r.Def = d;
            r.YCenter = cy;
            r.BaseBg = (rowIdx % 2 == 0) ? CardEven : CardOdd;
            r.Node = Ngui.Node("HkRow_" + d.Id, content.transform, new Vector3(0f, cy, 0f));

            int rh = (int)(66f * Hv);
            GameObject rbg = Ngui.Node("RowBg", r.Node.transform, Vector3.zero);
            r.BgRef = UiKit.RoundSolid(rbg.transform, "Bg", Vector3.zero, (int)RowW, rh, 10, r.BaseBg, 2);
            r.FrameRef = UiKit.RoundFrame(rbg.transform, "Fr", Vector3.zero, (int)RowW, rh, 10, 1, CurrentRowBorder(d.Id), 3);
            Ngui.Box(rbg, RowW, rh, style != null && style.Trigger);
            ActionRowRef captured = r;
            Ngui.HoverWire(rbg, delegate(GameObject g, bool over)
            {
                captured.Hovered = over;
                captured.BgRef.SetColor(over ? CardHover : captured.BaseBg);
            });
            WireScroll(rbg);

            // 脏值金点
            r.DirtyDot = Ngui.Node("DirtyDot", r.Node.transform, new Vector3(-RowW * 0.5f + 16f, 0f, 0f));
            UiKit.Circle(r.DirtyDot, Gold, 8, 6);
            r.DirtyDot.SetActive(HotkeyRegistry.IsDirty(d.Id));

            // 动作名称
            float leftEdge = -RowW * 0.5f + 34f;
            float keyBtnX = RowW * 0.5f - 306f * K;
            int keyBtnW = (int)(228f * K);
            float keyBtnLeft = keyBtnX - keyBtnW * 0.5f;

            object nl = Ngui.Label(Ngui.Node("Name", r.Node.transform, new Vector3(leftEdge, 11f * Hv, 0f)),
                uiFont, d.Name, 21, d.Locked ? Gold : Color.white, 5, "Left", "Left", false, 0);
            UiKit.Shadow(nl);
            Ngui.Set(nl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.Set(nl, "mWidth", (int)(370f * K));
            Ngui.Set(nl, "mHeight", 28);
            Ngui.MarkChanged(nl);

            // 来源胶囊徽章（紧跟名称右侧，严格留隙防重叠）
            BuildOwnerBadge(r.Node.transform, d, leftEdge + 468f * K, 11f * Hv);

            // 说明文字（第 2 行，单行紧凑且右缘动态止于键帽左侧 24px 前）
            int descW = Math.Max(180, (int)(keyBtnLeft - 24f - leftEdge));
            object dl = Ngui.Label(Ngui.Node("Desc", r.Node.transform, new Vector3(leftEdge, -14f * Hv, 0f)),
                uiFont, d.Description, 16, Mist, 5, "Left", "Left", false, 0);
            Ngui.Set(dl, "mEncoding", false);
            Ngui.Set(dl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.Set(dl, "mWidth", descW);
            Ngui.Set(dl, "mHeight", 24);
            Ngui.MarkChanged(dl);

            // 右侧操作区：键帽按钮 + 解绑 + 重置
            GameObject kb = Ngui.Node("KeyBtn", r.Node.transform, new Vector3(keyBtnX, 0f, 0f));
            r.KeyBtn = kb;
            r.KeyBgRef = UiKit.RoundSolid(kb.transform, "Bg", Vector3.zero, keyBtnW, 40, 9, Color.black, 4);
            r.KeyFrRef = UiKit.RoundFrame(kb.transform, "Fr", Vector3.zero, keyBtnW, 40, 9, 2, Teal, 5);
            r.KeyLbl = Ngui.Label(Ngui.Node("Lbl", kb.transform, Vector3.zero), uiFont, "", 19, Color.white, 6, "Center", "Center", false, 0);
            Ngui.Set(r.KeyLbl, "mEncoding", false);
            Ngui.Set(r.KeyLbl, "mWidth", keyBtnW - 14);
            Ngui.Set(r.KeyLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(r.KeyLbl);
            WireScroll(kb);

            if (!d.Locked)
            {
                Ngui.Box(kb, keyBtnW, 40, style != null && style.Trigger);
                Ngui.Click(kb, delegate { OpenCaptureFor(d.Id); });
                Ngui.HoverWire(kb, delegate(GameObject g, bool over)
                {
                    ApplyKeyBtnColors(captured, over);
                });

                // 解绑按钮
                r.ClearBtn = UiKit.GhostButton(r.Node.transform, "Clear",
                    new Vector3(RowW * 0.5f - 134f * K, 0f, 0f), (int)(78f * K), 34, "解绑", 17,
                    Teal, Color.white, delegate
                    {
                        HotkeySwapResult res = HotkeyRegistry.Clear(d.Id);
                        OnActionMutated(res);
                    }, uiFont, style);
                WireScroll(r.ClearBtn);

                // 重置按钮
                int rw = (int)(78f * K);
                GameObject rb = Ngui.Node("Reset", r.Node.transform, new Vector3(RowW * 0.5f - 46f * K, 0f, 0f));
                r.ResetBtn = rb;
                Color rBgNorm = new Color(0.03f, 0.08f, 0.11f, 0.62f);
                Color rBgHov = new Color(0.08f, 0.24f, 0.29f, 0.88f);
                RoundRef rBg = UiKit.RoundSolid(rb.transform, "Bg", Vector3.zero, rw, 34, 8, rBgNorm, 4);
                r.ResetFrRef = UiKit.RoundFrame(rb.transform, "ResetFrame", Vector3.zero, rw, 34, 8, 2, Teal, 5);
                r.ResetLbl = Ngui.Label(Ngui.Node("ResetLbl", rb.transform, Vector3.zero), uiFont, "重置", 17, Color.white, 6, "Center", "Center", false, 0);
                Ngui.Box(rb, rw, 34, style != null && style.Trigger);
                Ngui.Click(rb, delegate
                {
                    HotkeySwapResult res = HotkeyRegistry.ResetOne(d.Id);
                    OnActionMutated(res);
                });
                WireScroll(rb);
                Ngui.HoverWire(rb, delegate(GameObject g, bool over)
                {
                    bool dirty = HotkeyRegistry.IsDirty(captured.Id);
                    rBg.SetColor(over ? rBgHov : rBgNorm);
                    captured.ResetFrRef.SetColor(over ? (dirty ? Gold : TealBright) : (dirty ? Teal : DimBorder));
                });
            }
            else
            {
                int rcw = (int)(164f * K);
                GameObject rcb = Ngui.Node("BtnRightClickEsc", r.Node.transform, new Vector3(RowW * 0.5f - 90f * K, 0f, 0f));
                rclickBtnBg = UiKit.RoundSolid(rcb.transform, "Bg", Vector3.zero, rcw, 34, 8, Color.black, 4);
                rclickBtnFr = UiKit.RoundFrame(rcb.transform, "Fr", Vector3.zero, rcw, 34, 8, 2, TealBright, 5);
                rclickBtnLbl = Ngui.Label(Ngui.Node("Lbl", rcb.transform, Vector3.zero), uiFont, "", 16, Color.white, 6, "Center", "Center", false, 0);
                Ngui.Box(rcb, rcw, 34, style != null && style.Trigger);
                WireScroll(rcb);
                Ngui.Click(rcb, delegate
                {
                    feedback = HotkeyRegistry.SetRightClickEsc(!HotkeyRegistry.RightClickEscEnabled);
                    ApplyRightClickBtnVisual(false);
                    UpdateFeedbackUi();
                    if (footerHintLabel != null) Ngui.SetText(footerHintLabel, FooterHintText());
                });
                Ngui.HoverWire(rcb, delegate(GameObject g, bool over) { ApplyRightClickBtnVisual(over); });
                ApplyRightClickBtnVisual(false);
            }

            ApplyRowState(r);
            return r;
        }

        static void BuildOwnerBadge(Transform parent, HotkeyActionDef d, float cx, float cy)
        {
            bool isNative = d.NativeKeyCode > 0;
            bool isCore = !isNative && ManagerState.IsCoreMod(d.OwnerMod);
            bool ownerOn = HotkeyRegistry.IsOwnerEnabled(d);

            string text;
            Color bgCol, bdCol, txtCol;
            if (isNative)
            {
                text = d.Locked ? "系统锁定" : "游戏原生";
                bgCol = d.Locked ? new Color(0.32f, 0.24f, 0.06f, 0.88f) : new Color(0.08f, 0.20f, 0.30f, 0.86f);
                bdCol = d.Locked ? Gold : new Color(0.36f, 0.60f, 0.88f, 0.85f);
                txtCol = d.Locked ? new Color(1f, 0.92f, 0.66f) : new Color(0.78f, 0.90f, 1.0f);
            }
            else if (isCore)
            {
                text = "核心 · " + d.OwnerMod;
                bgCol = new Color(0.34f, 0.26f, 0.07f, 0.90f);
                bdCol = Gold;
                txtCol = new Color(1f, 0.92f, 0.66f);
            }
            else if (!ownerOn)
            {
                text = d.OwnerMod + " (已停用)";
                bgCol = new Color(0.16f, 0.18f, 0.20f, 0.82f);
                bdCol = DimBorder;
                txtCol = DimText;
            }
            else
            {
                text = (d.Category == "third_party" ? "三方 · " : "Mod · ") + d.OwnerMod;
                bgCol = d.Category == "third_party" ? new Color(0.14f, 0.22f, 0.34f, 0.88f) : new Color(0.04f, 0.24f, 0.28f, 0.88f);
                bdCol = d.Category == "third_party" ? new Color(0.45f, 0.72f, 0.96f, 0.90f) : TealBright;
                txtCol = d.Category == "third_party" ? new Color(0.84f, 0.92f, 1.0f) : new Color(0.78f, 0.96f, 0.96f);
            }

            int bw = (int)(172f * K);
            GameObject bd = Ngui.Node("OwnerBadge", parent, new Vector3(cx, cy, 0f));
            UiKit.RoundSolid(bd.transform, "Bg", Vector3.zero, bw, 24, 12, bgCol, 4);
            UiKit.RoundFrame(bd.transform, "Fr", Vector3.zero, bw, 24, 12, 1, bdCol, 5);
            object bl = Ngui.Label(Ngui.Node("Lbl", bd.transform, Vector3.zero), uiFont, text, 14, txtCol, 6, "Center", "Center", false, 0);
            Ngui.Set(bl, "mEncoding", false);
            Ngui.Set(bl, "mWidth", bw - 10);
            Ngui.Set(bl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(bl);
        }

        static Color CurrentRowBorder(string actionId)
        {
            float until;
            if (highlightUntil.TryGetValue(actionId, out until) && Time.realtimeSinceStartup < until)
                return CardBorderSwap;
            return CardBorderNorm;
        }

        static void ApplyKeyBtnColors(ActionRowRef r, bool hovered)
        {
            if (r == null || r.Def == null) return;
            HotkeyCombo c = HotkeyRegistry.GetCombo(r.Id);
            bool dirty = HotkeyRegistry.IsDirty(r.Id);
            if (r.Def.Locked)
            {
                r.KeyBgRef.SetColor(new Color(0.22f, 0.17f, 0.06f, 0.86f));
                r.KeyFrRef.SetColor(Gold);
                Ngui.SetColor(r.KeyLbl, new Color(1f, 0.92f, 0.66f));
            }
            else if (c.IsNone)
            {
                r.KeyBgRef.SetColor(hovered ? new Color(0.08f, 0.16f, 0.19f, 0.88f) : new Color(0.02f, 0.04f, 0.05f, 0.88f));
                r.KeyFrRef.SetColor(hovered ? TealBright : DimBorder);
                Ngui.SetColor(r.KeyLbl, hovered ? Color.white : DimText);
            }
            else
            {
                r.KeyBgRef.SetColor(hovered ? new Color(0.08f, 0.25f, 0.30f, 0.94f) : new Color(0.03f, 0.10f, 0.13f, 0.92f));
                r.KeyFrRef.SetColor(hovered ? Gold : (dirty ? Gold : TealBright));
                Ngui.SetColor(r.KeyLbl, Color.white);
            }
        }

        static void ApplyRowState(ActionRowRef r)
        {
            if (r == null || r.Def == null) return;
            HotkeyCombo c = HotkeyRegistry.GetCombo(r.Id);
            bool dirty = HotkeyRegistry.IsDirty(r.Id);

            if (r.DirtyDot != null) r.DirtyDot.SetActive(dirty);
            if (r.FrameRef != null) r.FrameRef.SetColor(CurrentRowBorder(r.Id));

            string text = r.Def.Locked ? (c.ToDisplay() + "（系统锁定）") : c.ToDisplay();
            if (r.KeyLbl != null) Ngui.SetText(r.KeyLbl, text);
            ApplyKeyBtnColors(r, false);

            if (r.ClearBtn != null) r.ClearBtn.SetActive(!c.IsNone);
            if (r.ResetFrRef != null) r.ResetFrRef.SetColor(dirty ? Teal : DimBorder);
            if (r.ResetLbl != null) Ngui.SetColor(r.ResetLbl, dirty ? Color.white : DimText);
        }

        public static void RefreshAllRows()
        {
            if (!IsOpen || root == null) return;
            if (headerHookLabel != null) Ngui.SetText(headerHookLabel, BuildHookSummaryText());
            if (footerHintLabel != null) Ngui.SetText(footerHintLabel, FooterHintText());
            RefreshMoveStyleVisuals();
            ApplyRightClickBtnVisual(false);
            if (activeFilter == "custom")
            {
                RebuildRows(true);
                return;
            }
            for (int i = 0; i < rowRefs.Count; i++) ApplyRowState(rowRefs[i]);
        }

        // ---- 录键弹窗与全部重置确认弹窗 ----

        public static void OpenCaptureFor(string actionId)
        {
            HotkeyActionDef d = HotkeyRegistry.Find(actionId);
            if (d == null || d.Locked || !IsOpen || root == null) return;
            CloseConfirmResetModal();
            HotkeyEngine.BeginCapture(d.Id);
            BuildCaptureModal(d.Id);
        }

        static void BuildCaptureModal(string actionId)
        {
            CloseCaptureModalOnly();
            HotkeyActionDef d = HotkeyRegistry.Find(actionId);
            if (d == null || root == null) return;

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = DepthBase + 30;
            try
            {
                captureModal = Ngui.Node("CaptureModal", root.transform, Vector3.zero);
                Ngui.Panel(captureModal, DepthBase + 30);

                // 全屏半透明遮罩防底层穿点
                GameObject scrim = Ngui.Node("Scrim", captureModal.transform, Vector3.zero);
                UiKit.Solid(scrim, new Color(0.01f, 0.02f, 0.03f, 0.72f), (int)Wd, (int)Hd, 0);
                Ngui.Box(scrim, Wd, Hd, style != null && style.Trigger);
                Ngui.Click(scrim, delegate { });

                int mw = 600, mh = 310;
                GameObject card = Ngui.Node("Card", captureModal.transform, Vector3.zero);
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, mw, mh, 14, new Color(0.028f, 0.064f, 0.084f, 0.97f), 2);
                UiKit.RoundFrame(card.transform, "OuterFr", Vector3.zero, mw, mh, 14, 2, TealBright, 3);
                UiKit.RoundFrame(card.transform, "InnerFr", Vector3.zero, mw - 12, mh - 12, 11, 1, new Color(0.88f, 0.78f, 0.48f, 0.36f), 4);

                object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(0f, 108f, 0f)),
                    uiFont, "录入新快捷键：" + d.Name, 24, Gold, 5, "Center", "Center", false, 0);
                UiKit.Shadow(tl);
                Ngui.Set(tl, "mWidth", mw - 56);
                Ngui.Set(tl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.MarkChanged(tl);

                HotkeyCombo cur = HotkeyRegistry.GetCombo(d.Id);
                string curInfo = "当前：" + cur.ToDisplay() + "   ·   出厂默认：" + d.DefaultCombo.ToDisplay();
                object cl = Ngui.Label(Ngui.Node("CurInfo", card.transform, new Vector3(0f, 68f, 0f)),
                    uiFont, curInfo, 17, Mist, 5, "Center", "Center", false, 0);
                Ngui.Set(cl, "mEncoding", false);

                // 大号实时按键预览胶囊
                GameObject box = Ngui.Node("PreviewBox", card.transform, new Vector3(0f, 8f, 0f));
                UiKit.RoundSolid(box.transform, "Bg", Vector3.zero, 440, 66, 12, new Color(0.015f, 0.036f, 0.048f, 0.95f), 5);
                UiKit.RoundFrame(box.transform, "Fr", Vector3.zero, 440, 66, 12, 2, Gold, 6);
                lastCapturePreviewText = HotkeyEngine.CapturePreview ?? "请按下新快捷键…";
                capturePreviewLbl = Ngui.Label(Ngui.Node("Lbl", box.transform, Vector3.zero),
                    uiFont, lastCapturePreviewText, 25, Color.white, 7, "Center", "Center", false, 0);
                Ngui.Set(capturePreviewLbl, "mEncoding", false);

                captureHintLbl = Ngui.Label(Ngui.Node("RuleHint", card.transform, new Vector3(0f, -48f, 0f)),
                    uiFont, "支持单键或 Ctrl / Alt / Shift 组合 · 若新键已被占用将自动与原项互换 · Esc 取消",
                    15, new Color(0.70f, 0.80f, 0.80f), 5, "Center", "Center", false, 0);

                UiKit.GhostButton(card.transform, "BtnModalClear", new Vector3(-92f, -104f, 0f), 148, 38, "解绑此键", 18,
                    DangerBd, DangerTxt, delegate
                    {
                        HotkeyEngine.CancelCapture();
                        HotkeySwapResult res = HotkeyRegistry.Clear(d.Id);
                        OnActionMutated(res);
                    }, uiFont, style);

                UiKit.GhostButton(card.transform, "BtnModalCancel", new Vector3(92f, -104f, 0f), 148, 38, "取消 (Esc)", 18,
                    Teal, Color.white, delegate { HotkeyEngine.CancelCapture(); }, uiFont, style);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void CloseCaptureModalOnly()
        {
            capturePreviewLbl = null;
            captureHintLbl = null;
            lastCapturePreviewText = "";
            if (captureModal != null)
            {
                captureModal.SetActive(false);
                captureModal.transform.parent = null;
                UnityEngine.Object.Destroy(captureModal);
                captureModal = null;
            }
        }

        static void BuildConfirmResetModal()
        {
            CloseConfirmResetModal();
            if (root == null) return;

            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = DepthBase + 32;
            try
            {
                confirmResetModal = Ngui.Node("ConfirmResetModal", root.transform, Vector3.zero);
                Ngui.Panel(confirmResetModal, DepthBase + 32);

                GameObject scrim = Ngui.Node("Scrim", confirmResetModal.transform, Vector3.zero);
                UiKit.Solid(scrim, new Color(0.01f, 0.02f, 0.03f, 0.72f), (int)Wd, (int)Hd, 0);
                Ngui.Box(scrim, Wd, Hd, style != null && style.Trigger);
                Ngui.Click(scrim, delegate { });

                int mw = 520, mh = 236;
                GameObject card = Ngui.Node("Card", confirmResetModal.transform, Vector3.zero);
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, mw, mh, 14, new Color(0.032f, 0.064f, 0.082f, 0.97f), 2);
                UiKit.RoundFrame(card.transform, "OuterFr", Vector3.zero, mw, mh, 14, 2, DangerBd, 3);

                object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(0f, 64f, 0f)),
                    uiFont, "全部恢复出厂默认", 25, Gold, 5, "Center", "Center", false, 0);
                UiKit.Shadow(tl);
                Ngui.Label(Ngui.Node("Msg", card.transform, new Vector3(0f, 12f, 0f)),
                    uiFont, "确定将全部 Mod 与游戏原生快捷键重置为默认设置吗？\n本操作立即覆盖 Mods\\hotkeys.txt 且不可撤销。",
                    17, Mist, 5, "Center", "Center", true, mw - 60);

                UiKit.GhostButton(card.transform, "BtnResetConfirm", new Vector3(-92f, -66f, 0f), 152, 40, "确定恢复", 18,
                    DangerBd, DangerTxt, delegate
                    {
                        CloseConfirmResetModal();
                        int n = HotkeyRegistry.ResetAll();
                        feedback = n > 0 ? ("已全部恢复出厂默认（还原 " + n + " 项）") : "全部快捷键本就处于出厂默认状态";
                        UpdateFeedbackUi();
                        RefreshAllRows();
                    }, uiFont, style);

                UiKit.GreenButton(card.transform, "BtnResetCancel", new Vector3(92f, -66f, 0f), 152, 40, "取 消", 18,
                    delegate { CloseConfirmResetModal(); }, uiFont, style);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void CloseConfirmResetModal()
        {
            if (confirmResetModal != null)
            {
                confirmResetModal.SetActive(false);
                confirmResetModal.transform.parent = null;
                UnityEngine.Object.Destroy(confirmResetModal);
                confirmResetModal = null;
            }
        }

        public static void OnCaptureCancelled()
        {
            CloseCaptureModalOnly();
        }

        public static void OnCaptureCommitted(HotkeySwapResult res)
        {
            CloseCaptureModalOnly();
            OnActionMutated(res);
        }

        public static void OnActionMutated(HotkeySwapResult res)
        {
            if (res == null) return;
            feedback = res.Message;
            if (res.Success && res.Changed)
            {
                float now = Time.realtimeSinceStartup;
                if (!string.IsNullOrEmpty(res.ActionId)) highlightUntil[res.ActionId] = now + 1.6f;
                if (!string.IsNullOrEmpty(res.SwappedWithId)) highlightUntil[res.SwappedWithId] = now + 1.6f;
                if (HotkeyRegistry.BothCoreHotkeysUnbound())
                    feedback += "（注意：F9 与 F11 热键均已解绑，可随时由系统菜单进入恢复）";
            }
            UpdateFeedbackUi();
            RefreshAllRows();
        }

        public static void NotifyExternalResetAll(int changed)
        {
            feedback = "已重置全部快捷键为默认 (" + changed + " 项变动)";
            UpdateFeedbackUi();
            RefreshAllRows();
        }

        public static void NotifyExternalMessage(string msg)
        {
            feedback = msg ?? "";
            UpdateFeedbackUi();
            RefreshAllRows();
        }

        static void TickSwapHighlights()
        {
            if (highlightUntil.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            List<string> expired = null;
            foreach (KeyValuePair<string, float> kv in highlightUntil)
            {
                if (now >= kv.Value)
                {
                    if (expired == null) expired = new List<string>();
                    expired.Add(kv.Key);
                }
            }
            if (expired == null) return;
            for (int i = 0; i < expired.Count; i++)
            {
                highlightUntil.Remove(expired[i]);
                for (int j = 0; j < rowRefs.Count; j++)
                {
                    if (string.Equals(rowRefs[j].Id, expired[i], StringComparison.OrdinalIgnoreCase) && rowRefs[j].FrameRef != null)
                        rowRefs[j].FrameRef.SetColor(CardBorderNorm);
                }
            }
        }

        // ---- 搜索框 & 滚动辅助 ----

        static bool IsSearchFocused()
        {
            if (searchInput == null) return false;
            try
            {
                object s = Ngui.Get(searchInput, "selected");
                return s is bool && (bool)s;
            }
            catch { return false; }
        }

        static void BlurSearch()
        {
            if (searchInput == null) return;
            try { Ngui.Set(searchInput, "selected", false); } catch { }
        }

        static void PollSearchBox()
        {
            if (searchInput == null) return;
            try
            {
                string val = Ngui.Get(searchInput, "value") as string ?? "";
                if (!string.Equals(val, lastPolledSearch, StringComparison.Ordinal))
                {
                    lastPolledSearch = val;
                    searchQuery = val;
                    RebuildRows(false);
                }
            }
            catch { }
        }

        static void FocusActionRow(string actionId)
        {
            if (content == null || string.IsNullOrEmpty(actionId)) return;
            for (int i = 0; i < rowRefs.Count; i++)
            {
                if (!string.Equals(rowRefs[i].Id, actionId, StringComparison.OrdinalIgnoreCase)) continue;
                float topY = AreaH * 0.5f - 54f * Hv;
                float offset = Mathf.Max(0f, topY - rowRefs[i].YCenter);
                UiKit.SetScroll(content, offset, maxY);
                SyncScroll();
                return;
            }
        }

        static void WireScroll(GameObject node)
        {
            if (node == null) return;
            Ngui.DragWire(node, delegate(GameObject g, Vector2 d) { UiKit.ScrollBy(content, d.y, maxY); SyncScroll(); });
            Ngui.Scroll(node, delegate(GameObject g, float d) { UiKit.ScrollBy(content, -d * 300f, maxY); SyncScroll(); });
        }

        static void SyncScroll()
        {
            if (scrollBar != null && content != null)
                scrollBar.Sync(content.transform.localPosition.y, maxY);
        }

        static void UpdateFeedbackUi()
        {
            if (feedbackLabel == null) return;
            Ngui.SetText(feedbackLabel, feedback ?? "");
            if (feedbackDot == null) return;
            string s = feedback ?? "";
            Color dotCol = new Color(0.45f, 0.90f, 0.55f);
            Color txtCol = new Color(0.90f, 0.90f, 0.76f);
            if (s.IndexOf("不可", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("不支持", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("未知", StringComparison.Ordinal) >= 0)
            {
                dotCol = new Color(0.95f, 0.38f, 0.35f);
                txtCol = DangerTxt;
            }
            else if (s.IndexOf("互换", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("解绑", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("注意", StringComparison.Ordinal) >= 0)
            {
                dotCol = Gold;
                txtCol = new Color(0.98f, 0.90f, 0.60f);
            }
            Ngui.SetColor(feedbackDot, dotCol);
            Ngui.SetColor(feedbackLabel, txtCol);
        }

        // ---- REPL 自动化测试接口 ----

        public static string SetFilterCmd(string key)
        {
            string k = (key ?? "").Trim().ToLowerInvariant();
            if (k != "all" && k != "mod" && k != "native" && k != "custom")
                return "usage: hk filter <all|mod|native|custom>";
            activeFilter = k;
            if (IsOpen && root != null)
            {
                RefreshFilterTabVisuals();
                RebuildRows(false);
            }
            return "filter=" + activeFilter + " rows=" + rowRefs.Count;
        }

        public static string ClickNode(string relPath)
        {
            if (!IsOpen || root == null) return "hotkey ui not open";
            GameObject target = Ngui.FindUnder(root.transform, relPath);
            if (target == null) return "no node: " + relPath;
            target.SendMessage("OnClick", SendMessageOptions.DontRequireReceiver);
            return "clicked " + relPath;
        }

        public static void ScrollTest(float dy)
        {
            if (!IsOpen || content == null) return;
            UiKit.ScrollBy(content, dy, maxY);
            SyncScroll();
        }
    }
}
