// CodexUI.cs - 「武林通鉴」(WuxiaCodex) 满屏原生水墨核心界面、统一搜索路由与分帧渐进渲染器。
//
// 视觉与性能规范：
//   * 参照 ModManager 采用 100% 满屏原生水墨布局（UiKit.FindSettingsTexture 四段标题带 + 响应式 Wd×Hd），多分辨率满屏无黑边；
//   * 顶栏四模块：一·攻略情报 / 二·关键进度 / 三·收集一览 / 四·武林排名 + 全局简拼搜索 + 16 步历史栈 + 存档/名次胶囊；
//   * 注册 cFormWuxiaCodex + GameGlobal.m_bCFormOpen，ESC 延迟一帧关闭不穿透系统菜单（P17）；
//   * 性能友好：分帧渐进建卡（6 卡/帧）、单页分页上限（24 项）、指纹快照零重复扫反射、MemProbe 内存感知。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public sealed class NavRoute
    {
        public int Module;         // 0=攻略情报, 1=关键进度, 2=收集一览, 3=全局搜索, 4=武林排名
        public string SubKey = ""; // 如 "scene:hangzhou", "ma", "heroine", "chest", "all", "player"
        public string FocusId = "";
        public string Filter = "";
        public int Page;
        public string SearchQuery = "";

        public NavRoute Clone()
        {
            NavRoute r = new NavRoute();
            r.Module = Module; r.SubKey = SubKey; r.FocusId = FocusId;
            r.Filter = Filter; r.Page = Page; r.SearchQuery = SearchQuery;
            return r;
        }

        public string ToUri()
        {
            if (Module == 3) return "codex://search/" + SearchQuery;
            string m = Module == 4 ? "tongjian" : (Module == 0 ? "guide" : (Module == 1 ? "progress" : "collect"));
            string sub = (SubKey != null && SubKey.StartsWith("scene:", StringComparison.Ordinal))
                ? ("scene/" + SubKey.Substring(6))
                : (SubKey ?? "");
            string uri = "codex://" + m + "/" + sub;
            if (!string.IsNullOrEmpty(FocusId)) uri += "/" + FocusId;
            return uri;
        }
    }

    public static class CodexUI
    {
        public static bool IsOpen { get; private set; }
        public static NavRoute CurrentRoute { get { return curRoute; } }

        const string FormName = "cFormWuxiaCodex";
        public const int PageSize = 24;

        // 动态满屏布局维度（按真实视口 Wd x Hd 计算，兼容 16:9 / 16:10 / 4:3 / 5:4 / 21:9）
        public static int SidebarW = 276;
        public static int WorkW = 1580;
        public static int WorkH = 776;

        // 统一水墨青玉金调色板（与 ModManager 严格同源）
        public static readonly Color InkWash = new Color(0.016f, 0.038f, 0.052f, 0.56f);
        public static readonly Color RibbonBg = new Color(0.024f, 0.068f, 0.088f, 0.84f);
        public static readonly Color SideBg = new Color(0.016f, 0.044f, 0.060f, 0.72f);
        public static readonly Color FooterBg = new Color(0.014f, 0.036f, 0.050f, 0.86f);
        public static readonly Color DividerCol = new Color(0.14f, 0.52f, 0.58f, 0.44f);
        public static readonly Color GoldHairline = new Color(0.88f, 0.78f, 0.48f, 0.36f);

        public static readonly Color Teal = UiKit.Teal;
        public static readonly Color TealBright = UiKit.TealBright;
        public static readonly Color Gold = UiKit.Gold;
        public static readonly Color Ivory = new Color(0.96f, 0.97f, 0.96f, 1f);
        public static readonly Color MistText = new Color(0.78f, 0.88f, 0.90f, 0.96f);
        public static readonly Color MutedText = new Color(0.58f, 0.70f, 0.74f, 0.92f);

        // 4 态语义色板（青绿已达成 / 鎏金进行中 / 雾青未到窗 / 朱红锁死预警）
        public static readonly Color DoneBg = new Color(0.06f, 0.24f, 0.19f, 0.92f);
        public static readonly Color DoneBd = new Color(0.24f, 0.78f, 0.58f, 0.92f);
        public static readonly Color DoneTx = new Color(0.78f, 0.99f, 0.88f, 1f);

        public static readonly Color ProgBg = new Color(0.26f, 0.20f, 0.07f, 0.92f);
        public static readonly Color ProgBd = new Color(0.90f, 0.76f, 0.38f, 0.92f);
        public static readonly Color ProgTx = new Color(1.00f, 0.94f, 0.76f, 1f);

        public static readonly Color LockBg = new Color(0.06f, 0.14f, 0.18f, 0.88f);
        public static readonly Color LockBd = new Color(0.28f, 0.52f, 0.58f, 0.75f);
        public static readonly Color LockTx = new Color(0.72f, 0.84f, 0.88f, 0.96f);

        public static readonly Color FailBg = new Color(0.36f, 0.09f, 0.09f, 0.94f);
        public static readonly Color FailBd = new Color(0.96f, 0.36f, 0.30f, 0.96f);
        public static readonly Color FailTx = new Color(1.00f, 0.86f, 0.84f, 1f);

        public static readonly Color CardBg = new Color(0.028f, 0.070f, 0.094f, 0.86f);
        public static readonly Color CardBgHover = new Color(0.066f, 0.172f, 0.212f, 0.95f);
        public static readonly Color CardBd = new Color(0.12f, 0.46f, 0.52f, 0.68f);
        public static readonly Color CardFocusBg = new Color(0.068f, 0.154f, 0.180f, 0.96f);
        public static readonly Color CardFocusBd = new Color(0.94f, 0.82f, 0.46f, 0.98f);

        // 运行时节点与状态
        static GameObject root;
        static GameObject topBarNode;
        static GameObject topBarDynamicNode;
        static GameObject sidebarRoot;
        static GameObject sideScrollContent;
        static ScrollBarRef sideScrollBar;
        static float sideMaxScrollY;

        static GameObject workRoot;
        static GameObject toolbarNode;
        static GameObject mainScrollArea;
        static GameObject mainScrollContent;
        static ScrollBarRef mainScrollBar;
        static float mainMaxScrollY;
        static object footerLeftLbl;
        static object footerHintLbl;
        static int lastHotkeyRev = -1;

        static object searchInputComp;
        static object searchPlaceholderLbl;
        static RoundRef searchBoxBdRef;
        static string lastPolledSearch = "";
        static float searchDebounceTimer = -1f;
        static int stripSlashFrames = 0;

        static NavRoute curRoute = DefaultRoute();
        static readonly List<NavRoute> history = new List<NavRoute>();
        static SaveSnapshot currentSnap;

        static readonly Queue<Action> pendingRenderSteps = new Queue<Action>();
        static float cursorY;
        static float scrollFocusY = -1f;
        static bool immediateFocusFlush;
        static bool allowSpoilerOverride;

        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;
        static int builtScreenW, builtScreenH;
        static float contentCenterY;
        static float contentHeight;
        static float toolbarY;
        static float ribbonY;
        static int uiLayer;
        static int depthBase;
        public static object UiFont;
        public static WidgetStyle Style;

        static bool pendingEscClose;
        static int openFrame;
        public static double LastRenderMs;

        static NavRoute DefaultRoute()
        {
            NavRoute r = new NavRoute();
            r.Module = 4; r.SubKey = "rank";
            return r;
        }

        // ---------------------------------------------------------------- P17 Form-Open 契约

        static IList FormNames()
        {
            Type ps = Util.Find("PlayerStatus");
            if (ps == null) return null;
            FieldInfo inf = ps.GetField("m_Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            object inst = inf != null ? inf.GetValue(null) : null;
            if (inst == null) return null;
            FieldInfo lf = inst.GetType().GetField("m_strcFormName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return lf != null ? lf.GetValue(inst) as IList : null;
        }

        static bool CFormOpen()
        {
            Type gg = Util.Find("GameGlobal");
            if (gg == null) return false;
            FieldInfo f = gg.GetField("m_bCFormOpen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            object v = f != null ? f.GetValue(null) : null;
            return v is bool && (bool)v;
        }

        static void SetCFormOpen(bool open)
        {
            Type gg = Util.Find("GameGlobal");
            if (gg == null) return;
            FieldInfo f = gg.GetField("m_bCFormOpen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (f != null) f.SetValue(null, open);
        }

        static void RegisterForm(bool add)
        {
            IList names = FormNames();
            if (names == null) return;
            if (add) { if (!names.Contains(FormName)) names.Add(FormName); }
            else names.Remove(FormName);
        }

        // ---------------------------------------------------------------- 生命周期

        public static void Open(string uri)
        {
            MemProbe.Poll(false);
            currentSnap = SnapshotEngine.Get(false);

            if (!string.IsNullOrEmpty(uri))
            {
                NavRoute parsed = ParseUri(uri);
                if (parsed != null) curRoute = parsed;
            }
            else if (!IsOpen)
            {
                AutoSmartDefaultRoute();
            }

            pendingEscClose = false;
            openFrame = Time.frameCount;
            IsOpen = true;

            RebuildAll();
            RegisterForm(true);
            SetCFormOpen(true);

            if (Config.Verbose)
                Log.Line("codex open uri=" + curRoute.ToUri() + " " + MemProbe.Summary());
        }

        static void AutoSmartDefaultRoute()
        {
            if (string.IsNullOrEmpty(curRoute.SubKey))
            {
                curRoute = ParseUri("codex://tongjian/rank");
            }
        }

        public static void Close()
        {
            bool was = IsOpen;
            IsOpen = false;
            pendingEscClose = false;
            pendingRenderSteps.Clear();

            if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            root = null;
            topBarNode = null;
            topBarDynamicNode = null;
            sidebarRoot = null;
            sideScrollContent = null;
            sideScrollBar = null;
            workRoot = null;
            toolbarNode = null;
            mainScrollArea = null;
            mainScrollContent = null;
            mainScrollBar = null;
            footerLeftLbl = null;
            footerHintLbl = null;
            searchInputComp = null;
            searchPlaceholderLbl = null;
            searchBoxBdRef = null;
            lastPolledSearch = "";
            searchDebounceTimer = -1f;
            stripSlashFrames = 0;
            CodexRenderSkillBooks.ClearScrollRefs();

            Ngui.CleanHandlers();
            if (Config.CacheMode == "off" || (Config.CacheMode != "on" && MemProbe.Poll(false) == MemHeadroom.Tight))
                CodexData.ClearCaches();

            RegisterForm(false);
            IList names = FormNames();
            SetCFormOpen(names != null && names.Count > 0);
            if (was && Config.Verbose) Log.Line("codex close");
        }

        public static void OnConfigChanged()
        {
            if (!IsOpen) return;
            allowSpoilerOverride = false;
            RebuildAll();
        }

        // ---------------------------------------------------------------- Deep-Link URI 路由与 16 步历史栈

        public static void Navigate(string uri, bool pushHistory)
        {
            NavRoute next = ParseUri(uri);
            if (next != null) NavigateRoute(next, pushHistory);
        }

        public static void ReloadSnapshotAndRefresh(bool resetScroll)
        {
            currentSnap = SnapshotEngine.Get(true);
            if (IsOpen) RefreshBody(resetScroll);
        }

        static void ClearSearchBoxState()
        {
            lastPolledSearch = "";
            searchDebounceTimer = -1f;
            if (searchInputComp != null)
            {
                try { Ngui.Set(searchInputComp, "value", ""); } catch { }
            }
            if (searchPlaceholderLbl != null)
            {
                Component c = searchPlaceholderLbl as Component;
                if (c != null && !c.gameObject.activeSelf && !IsSearchInputFocused())
                    c.gameObject.SetActive(true);
            }
        }

        public static void NavigateRoute(NavRoute next, bool pushHistory)
        {
            if (next == null) return;
            if (pushHistory && curRoute != null)
            {
                if (history.Count == 0 || history[history.Count - 1].ToUri() != curRoute.ToUri())
                {
                    history.Add(curRoute.Clone());
                    if (history.Count > 16) history.RemoveAt(0);
                }
            }
            curRoute = next;
            allowSpoilerOverride = false;
            currentSnap = SnapshotEngine.Get(false);

            if (curRoute.Module != 3)
                ClearSearchBoxState();

            if (!IsOpen) { Open(null); return; }
            RefreshBody(true);
        }

        public static void GoBack()
        {
            if (history.Count == 0) return;
            NavRoute prev = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            curRoute = prev;
            currentSnap = SnapshotEngine.Get(false);
            if (curRoute.Module != 3)
                ClearSearchBoxState();
            if (IsOpen) RefreshBody(true);
        }

        public static void Search(string keyword)
        {
            NavRoute r = new NavRoute();
            r.Module = 3;
            r.SearchQuery = (keyword ?? "").Trim();
            r.SubKey = "search";
            NavigateRoute(r, curRoute.Module != 3);
        }

        public static void ScrollMain(float dy)
        {
            if (!IsOpen) return;
            if (mainScrollArea != null && !mainScrollArea.activeSelf && CodexRenderSkillBooks.ScrollBy(dy))
                return;
            if (mainScrollContent == null) return;
            UiKit.ScrollBy(mainScrollContent, dy, mainMaxScrollY);
            if (mainScrollBar != null) mainScrollBar.Sync(mainScrollContent.transform.localPosition.y, mainMaxScrollY);
        }

        public static NavRoute ParseUri(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string s = raw.Trim();
            if (s.StartsWith("codex://", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(8);
            string qFilter = "";
            int qIdx = s.IndexOf('?');
            if (qIdx >= 0)
            {
                string qs = s.Substring(qIdx + 1);
                s = s.Substring(0, qIdx);
                string[] qps = qs.Split('&');
                for (int qi = 0; qi < qps.Length; qi++)
                {
                    int eqIdx = qps[qi].IndexOf('=');
                    if (eqIdx > 0 && string.Equals(qps[qi].Substring(0, eqIdx).Trim(), "filter", StringComparison.OrdinalIgnoreCase))
                        qFilter = qps[qi].Substring(eqIdx + 1).Trim();
                }
            }
            string[] parts = s.Split('/');
            if (parts.Length == 0) return null;

            NavRoute r = new NavRoute();
            string head = parts[0].ToLowerInvariant();
            if (head == "search")
            {
                r.Module = 3; r.SubKey = "search";
                r.SearchQuery = parts.Length > 1 ? parts[1] : "";
                if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter;
                return r;
            }
            if (head == "tongjian" || head == "tj" || head == "p0")
            {
                r.Module = 4;
                r.SubKey = parts.Length > 1 ? parts[1].ToLowerInvariant() : "rank";
                r.FocusId = parts.Length > 2 ? parts[2] : "";
                if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter;
                return r;
            }
            if (head == "rank" || head == "p4")
            {
                r.Module = 4;
                string rkSub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "rank";
                if (rkSub == "all") rkSub = "rank";
                else if (rkSub == "top10" || rkSub == "top3") { r.Filter = "top10"; rkSub = "rank"; }
                r.SubKey = rkSub;
                r.FocusId = parts.Length > 2 ? parts[2] : "";
                if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter;
                return r;
            }
            if (head == "guide" || head == "p1")
            {
                string cat = parts.Length > 1 ? parts[1].ToLowerInvariant() : "scene";
                string id = parts.Length > 2 ? parts[2] : "";
                // 武林通鉴优先去重：原 guide/ma|ng|eq 链接自动重定向至第一部分「武林通鉴」
                if (cat == "ma") { r.Module = 4; r.SubKey = "martial"; r.FocusId = id; if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter; return r; }
                if (cat == "ng") { r.Module = 4; r.SubKey = "neigong"; r.FocusId = id; if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter; return r; }
                if (cat == "eq") { r.Module = 4; r.SubKey = "weapons"; r.FocusId = id; if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter; return r; }
                r.Module = 0;
                if (cat == "scene") r.SubKey = "scene:" + (string.IsNullOrEmpty(id) ? "dukang" : id);
                else { r.SubKey = cat; r.FocusId = id; }
                if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter;
                return r;
            }
            if (head == "progress" || head == "p2")
            {
                r.Module = 1;
                r.SubKey = parts.Length > 1 ? parts[1].ToLowerInvariant() : "ending";
                r.FocusId = parts.Length > 2 ? parts[2] : "";
                if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter;
                return r;
            }
            if (head == "collect" || head == "p3")
            {
                r.Module = 2;
                r.SubKey = parts.Length > 1 ? parts[1].ToLowerInvariant() : "ma";
                r.FocusId = parts.Length > 2 ? parts[2] : "";
                if (r.SubKey == "chest" && !string.IsNullOrEmpty(r.FocusId) && r.FocusId.StartsWith("M", StringComparison.OrdinalIgnoreCase))
                    r.Filter = r.FocusId.ToUpperInvariant();
                if (!string.IsNullOrEmpty(qFilter) && string.IsNullOrEmpty(r.Filter)) r.Filter = qFilter;
                return r;
            }
            return null;
        }

        // ---------------------------------------------------------------- Tick

        public static void Tick()
        {
            if (!IsOpen) return;

            if (pendingEscClose)
            {
                pendingEscClose = false;
                Close();
                return;
            }

            GameObject mgr = Util.FindUiChild("cFormModManager");
            if (mgr != null && mgr.activeInHierarchy) { Close(); return; }
            if (HotkeyClient.IsUIOpen()) { Close(); return; }

            if (pendingRenderSteps.Count > 0)
            {
                int budget = 6;
                while (budget-- > 0 && pendingRenderSteps.Count > 0)
                {
                    Action step = pendingRenderSteps.Dequeue();
                    try { step(); }
                    catch (Exception ex) { Errors.Record("codex.step", ex); }
                }
                FinishCursorScrollSync();
            }

            PollSearchInput();

            bool inputFocused = IsSearchInputFocused();
            try
            {
                if (!inputFocused && HotkeyClient.RawKeyDown(KeyCode.Slash))
                {
                    stripSlashFrames = 2;
                    FocusSearchInput();
                }
                else if (HotkeyClient.RawKeyDown(KeyCode.Escape))
                {
                    HotkeyClient.ConsumeRightClickEsc();
                    if (inputFocused) BlurSearchInput();
                    else pendingEscClose = true;
                }
                else if (inputFocused && (HotkeyClient.RawKeyDown(KeyCode.Return) || HotkeyClient.RawKeyDown(KeyCode.KeypadEnter)))
                {
                    searchDebounceTimer = -1f;
                    string val = ReadSearchText().Trim();
                    if (!string.IsNullOrEmpty(val)) Search(val);
                    BlurSearchInput();
                }
            }
            catch { }

            int hkRev = HotkeyClient.GetRevision();
            if (hkRev != lastHotkeyRev)
            {
                lastHotkeyRev = hkRev;
                if (footerHintLbl != null)
                    Ngui.SetText(footerHintLbl, HotkeyClient.GetDisplay("wuxiacodex.toggle") + " 开关 · / 搜索 · 滚轮/拖拽滚动 · ESC 关闭");
            }

            if (!CFormOpen()) SetCFormOpen(true);
            IList hn = FormNames();
            if (hn != null && !hn.Contains(FormName)) hn.Add(FormName);

            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : null;
            if (uiRoot != null)
            {
                MeasureDesignSpace(uiRoot);
                if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f ||
                    Screen.width != builtScreenW || Screen.height != builtScreenH)
                {
                    RebuildAll();
                    return;
                }
            }

            if (root == null) { Close(); return; }
            if (mainScrollBar != null && mainScrollContent != null)
                mainScrollBar.Sync(mainScrollContent.transform.localPosition.y, mainMaxScrollY);
            if (sideScrollBar != null && sideScrollContent != null)
                sideScrollBar.Sync(sideScrollContent.transform.localPosition.y, sideMaxScrollY);
            CodexRenderSkillBooks.SyncScrollBar();
        }

        static bool IsSearchInputFocused()
        {
            if (searchInputComp == null) return false;
            try
            {
                Type inpT = Ngui.T("UIInput");
                FieldInfo sel = inpT != null ? inpT.GetField("selection", BindingFlags.Public | BindingFlags.Static) : null;
                return sel != null && object.ReferenceEquals(sel.GetValue(null), searchInputComp);
            }
            catch { return false; }
        }

        static void FocusSearchInput()
        {
            if (searchInputComp == null) return;
            try { Ngui.Set(searchInputComp, "isSelected", true); } catch { }
        }

        static void BlurSearchInput()
        {
            if (searchInputComp == null) return;
            try { Ngui.Set(searchInputComp, "isSelected", false); } catch { }
        }

        static string ReadSearchText()
        {
            if (searchInputComp == null) return "";
            try { object v = Ngui.Get(searchInputComp, "value"); return (v as string) ?? ""; }
            catch { return ""; }
        }

        static void PollSearchInput()
        {
            if (searchInputComp == null) return;
            if (stripSlashFrames > 0)
            {
                stripSlashFrames--;
                string raw = ReadSearchText();
                if (raw.StartsWith("/", StringComparison.Ordinal))
                {
                    string fixedStr = raw.Substring(1).TrimStart();
                    try { Ngui.Set(searchInputComp, "value", fixedStr); } catch { }
                    stripSlashFrames = 0;
                }
            }
            string cur = ReadSearchText().Trim();
            if (searchPlaceholderLbl != null)
            {
                Component c = searchPlaceholderLbl as Component;
                if (c != null)
                {
                    bool showPh = cur.Length == 0 && !IsSearchInputFocused();
                    if (c.gameObject.activeSelf != showPh) c.gameObject.SetActive(showPh);
                }
            }
            if (!string.Equals(cur, lastPolledSearch, StringComparison.Ordinal))
            {
                lastPolledSearch = cur;
                searchDebounceTimer = 0.16f;
            }
            if (searchDebounceTimer > 0f)
            {
                searchDebounceTimer -= Time.unscaledDeltaTime;
                if (searchDebounceTimer <= 0f)
                {
                    searchDebounceTimer = -1f;
                    if (lastPolledSearch.Length > 0) Search(lastPolledSearch);
                    else if (curRoute.Module == 3)
                    {
                        if (history.Count > 0) GoBack();
                        else Navigate("codex://tongjian/rank", false);
                    }
                }
            }
        }

        // ---------------------------------------------------------------- 全屏水墨骨架构建

        static void MeasureDesignSpace(GameObject uiRoot)
        {
            Wd = 1920f; Hd = 1080f;
            try
            {
                Camera cam = uiRoot.GetComponentInChildren<Camera>();
                if (cam != null && cam.orthographic)
                {
                    float ppu = cam.pixelHeight / (2f * cam.orthographicSize);
                    float dpp = 1f / (ppu * uiRoot.transform.lossyScale.x);
                    Wd = cam.pixelWidth * dpp;
                    Hd = cam.pixelHeight * dpp;
                }
            }
            catch { }
            if (Wd < 1024f) Wd = 1024f;
            if (Hd < 640f) Hd = 640f;
        }

        static void ResolveFontAndStyle(GameObject uiRoot)
        {
            uiLayer = uiRoot.layer;
            if (UiFont == null)
            {
                UiFont = Ngui.FindUIFont("Font_Default");
                if (UiFont == null)
                {
                    Type lt = Ngui.T("UILabel");
                    if (lt != null)
                    {
                        UnityEngine.Object[] all = Resources.FindObjectsOfTypeAll(lt);
                        for (int i = 0; i < all.Length; i++)
                        {
                            object f = Ngui.Get(all[i], "mFont");
                            if (f != null) { UiFont = f; break; }
                        }
                    }
                }
            }
            if (Style == null)
            {
                Style = new WidgetStyle();
                Style.Font = UiFont;
                Style.Trigger = true;
            }
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        static void RebuildAll()
        {
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            pendingRenderSteps.Clear();

            if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            root = null;

            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : null;
            if (uiRoot == null) { Close(); return; }

            MeasureDesignSpace(uiRoot);
            ResolveFontAndStyle(uiRoot);
            builtW = Wd; builtH = Hd;
            builtScreenW = Screen.width; builtScreenH = Screen.height;

            // 满屏自适应布局尺寸计算（与 ModManager 完全一致的全屏占比）
            float topBandH = 66f;
            float ribbonH = 58f;
            float footH = 66f;
            float padX = 24f;
            SidebarW = MakeEven(Mathf.Clamp(Mathf.RoundToInt(Wd * 0.156f), 256, 308));
            WorkW = MakeEven(Mathf.Max(680, Mathf.RoundToInt(Wd - padX * 2f - SidebarW - 18f)));
            contentHeight = Hd - topBandH - ribbonH - footH - 18f;
            if (contentHeight < 400f) contentHeight = 400f;
            ribbonY = Hd * 0.5f - topBandH - ribbonH * 0.5f - 4f;
            float contentTop = ribbonY - ribbonH * 0.5f - 8f;
            float contentBot = -Hd * 0.5f + footH + 6f;
            contentHeight = contentTop - contentBot;
            contentCenterY = (contentTop + contentBot) * 0.5f;
            toolbarY = contentTop - 24f;
            WorkH = MakeEven(Mathf.Max(320, Mathf.RoundToInt(contentHeight - 52f)));

            depthBase = Math.Max(Ngui.MaxPanelDepth() + 20, 420);
            Ngui.DepthOffset = 0;

            root = Ngui.Node(FormName, uiRoot.transform, Vector3.zero);
            Ngui.Panel(root, depthBase);

            // 1. 满屏原生水墨底图（复用游戏设置页纹理 + 4 段标题带避开烘焙字，找不到时自动退回深墨青玉底）
            GameObject bg = Ngui.Node("Background", root.transform, Vector3.zero);
            UiKit.Solid(bg, UiKit.Ink, MakeEven((int)Wd + 8), MakeEven((int)Hd + 8), 0);
            Ngui.Box(bg, Wd + 8, Hd + 8, Style.Trigger);
            Ngui.Click(bg, delegate { });

            Texture2D bgTex = Ngui.FindSettingsTexture();
            float titleY = Hd * 0.5f - 36f;
            if (bgTex != null)
            {
                UiKit.Crop(bgTex, Ngui.Node("BodyTex", root.transform, Vector3.zero), new Rect(0f, 0.1204f, 1f, 0.5463f), (int)Wd, (int)Hd, 1, Vector3.zero);
                UiKit.Solid(Ngui.Node("InkVeil", root.transform, Vector3.zero), InkWash, MakeEven((int)Wd), MakeEven((int)Hd), 2);
                UiKit.Crop(bgTex, Ngui.Node("WoodTop", root.transform, Vector3.zero), new Rect(0f, 0.9907f, 1f, 0.0093f), (int)Wd, 10, 3, new Vector3(0f, Hd * 0.5f - 5f, 0f));
                UiKit.Crop(bgTex, Ngui.Node("WoodBot", root.transform, Vector3.zero), new Rect(0f, 0f, 1f, 0.0093f), (int)Wd, 10, 3, new Vector3(0f, -Hd * 0.5f + 5f, 0f));
                UiKit.Crop(bgTex, Ngui.Node("BandL", root.transform, Vector3.zero), new Rect(0f, 0.9352f, 0.3125f, 0.0556f), (int)(0.3125f * Wd), 60, 3, new Vector3(-0.34375f * Wd, titleY, 0f));
                UiKit.Crop(bgTex, Ngui.Node("BandC1", root.transform, Vector3.zero), new Rect(0.3125f, 0.9352f, 0.1354f, 0.0556f), (int)(0.1875f * Wd), 60, 3, new Vector3(-0.09375f * Wd, titleY, 0f));
                UiKit.Crop(bgTex, Ngui.Node("BandC2", root.transform, Vector3.zero), new Rect(0.5521f, 0.9352f, 0.1354f, 0.0556f), (int)(0.1875f * Wd), 60, 3, new Vector3(0.09375f * Wd, titleY, 0f));
                UiKit.Crop(bgTex, Ngui.Node("BandR", root.transform, Vector3.zero), new Rect(0.6875f, 0.9352f, 0.3125f, 0.0556f), (int)(0.3125f * Wd), 60, 3, new Vector3(0.34375f * Wd, titleY, 0f));
                Rect lineUv = new Rect(0f, 0.9278f, 1f, 0.0037f);
                UiKit.Crop(bgTex, Ngui.Node("LineTop", root.transform, Vector3.zero), lineUv, (int)Wd, 4, 4, new Vector3(0f, Hd * 0.5f - 68f, 0f));
                UiKit.Crop(bgTex, Ngui.Node("LineBot", root.transform, Vector3.zero), lineUv, (int)Wd, 4, 4, new Vector3(0f, -Hd * 0.5f + footH, 0f));
            }
            else
            {
                UiKit.Solid(Ngui.Node("LineTop", root.transform, new Vector3(0f, Hd * 0.5f - 68f, 0f)), DividerCol, MakeEven((int)Wd), 2, 4);
                UiKit.Solid(Ngui.Node("LineBot", root.transform, new Vector3(0f, -Hd * 0.5f + footH, 0f)), DividerCol, MakeEven((int)Wd), 2, 4);
            }

            // 满屏主标题：「武林通鉴」（与 Mod 管理器同等级居中金字）
            object mainTitle = Ngui.Label(Ngui.Node("MainTitle", root.transform, new Vector3(0f, titleY, 0f)),
                UiFont, "武林通鉴", 40, Gold, 8, "Center", "Center", false, 0);
            UiKit.Shadow(mainTitle);

            // 副导航底带 & 左侧边栏底衬 & 中缝青玉竖线
            UiKit.Solid(Ngui.Node("RibbonWash", root.transform, new Vector3(0f, ribbonY, 0f)), RibbonBg, MakeEven((int)Wd), MakeEven((int)ribbonH), 3);
            UiKit.Solid(Ngui.Node("RibbonDiv", root.transform, new Vector3(0f, ribbonY - ribbonH * 0.5f, 0f)), DividerCol, MakeEven((int)Wd - 24), 2, 5);

            float sideCx = -Wd * 0.5f + padX + SidebarW * 0.5f;
            UiKit.RoundSolid(root.transform, "SideWash", new Vector3(sideCx, contentCenterY, 0f), SidebarW, MakeEven((int)contentHeight), 10, SideBg, 3);
            UiKit.RoundFrame(root.transform, "SideBd", new Vector3(sideCx, contentCenterY, 0f), SidebarW, MakeEven((int)contentHeight), 10, 1, new Color(0.12f, 0.44f, 0.50f, 0.40f), 4);
            UiKit.Solid(Ngui.Node("MidDiv", root.transform, new Vector3(-Wd * 0.5f + padX + SidebarW + 9f, contentCenterY, 0f)),
                DividerCol, 2, MakeEven((int)contentHeight - 8), 4);
            UiKit.Solid(Ngui.Node("FootWash", root.transform, new Vector3(0f, -Hd * 0.5f + footH * 0.5f, 0f)), FooterBg, MakeEven((int)Wd), MakeEven((int)footH - 2), 3);

            // 2. 构建导航栏、底栏与内容体
            BuildTopBar();
            BuildFooter();
            RefreshBody(false);

            SetLayerRecursive(root, uiLayer);
            sw.Stop();
            LastRenderMs = sw.Elapsed.TotalMilliseconds;
        }

        static void BuildTopBar()
        {
            if (topBarNode != null) { topBarNode.SetActive(false); UnityEngine.Object.Destroy(topBarNode); }
            topBarNode = Ngui.Node("TopBar", root.transform, new Vector3(0f, ribbonY, 0f));

            float rightEdge = Wd * 0.5f - 26f;
            int capW = MakeEven(Mathf.Clamp(Mathf.RoundToInt(Wd * 0.180f), 260, 344));
            float capCx = rightEdge - capW * 0.5f;

            // 持久化统一全局搜索框（独立挂载于 topBarNode，切页/防抖搜索时不销毁，确保绝不丢失输入焦点）
            int searchW = MakeEven(Mathf.Clamp(Mathf.RoundToInt(Wd * 0.175f), 240, 336));
            float searchCx = capCx - capW * 0.5f - 14f - searchW * 0.5f;
            GameObject sBox = Ngui.Node("SearchBox", topBarNode.transform, new Vector3(searchCx, 0f, 0f));
            UiKit.RoundSolid(sBox.transform, "Bg", Vector3.zero, searchW, 38, 19, new Color(0.016f, 0.044f, 0.060f, 0.94f), 10);
            searchBoxBdRef = UiKit.RoundFrame(sBox.transform, "Bd", Vector3.zero, searchW, 38, 19, curRoute.Module == 3 ? 2 : 1,
                curRoute.Module == 3 ? Gold : TealBright, 11);
            Ngui.Label(Ngui.Node("Icon", sBox.transform, new Vector3(-searchW * 0.5f + 22f, 0f, 0f)),
                UiFont, "搜", 16, Gold, 12, "Center", "Center", false, 0);

            GameObject inpGo = Ngui.Node("Input", sBox.transform, new Vector3(-searchW * 0.5f + 40f, 0f, 0f));
            object inpLbl = Ngui.Label(inpGo, UiFont, curRoute.Module == 3 ? curRoute.SearchQuery : "", 17, Ivory, 13, "Left", "Left", false, 0);
            Ngui.Set(inpLbl, "mEncoding", false);
            Ngui.Set(inpLbl, "mWidth", searchW - 78);
            Ngui.Set(inpLbl, "mHeight", 30);
            Ngui.MarkChanged(inpLbl);
            Ngui.Box(inpGo, searchW - 70, 36f, Style.Trigger);
            BoxCollider ibc = inpGo.GetComponent<BoxCollider>();
            if (ibc != null) ibc.center = new Vector3((searchW - 78) * 0.5f, 0f, 0f);
            searchInputComp = Ngui.Input(inpGo, inpLbl, "None", 28);
            if (searchInputComp != null && curRoute.Module == 3)
            {
                Ngui.Set(searchInputComp, "value", curRoute.SearchQuery);
                lastPolledSearch = curRoute.SearchQuery;
            }

            searchPlaceholderLbl = Ngui.Label(Ngui.Node("Placeholder", sBox.transform, new Vector3(-searchW * 0.5f + 42f, 0f, 0f)),
                UiFont, "搜神兵/门派/人物/文考/攻略", 16, MutedText, 12, "Left", "Left", false, 0);
            FitSingleLine(searchPlaceholderLbl, searchW - 76, 26);
            if (curRoute.Module == 3 && !string.IsNullOrEmpty(curRoute.SearchQuery))
                ((Component)searchPlaceholderLbl).gameObject.SetActive(false);

            GameObject clrBtn = Ngui.Node("ClearSearch", sBox.transform, new Vector3(searchW * 0.5f - 18f, 0f, 0f));
            Ngui.Label(clrBtn, UiFont, "×", 20, MutedText, 13, "Center", "Center", false, 0);
            Ngui.Box(clrBtn, 26, 26, Style.Trigger);
            Ngui.Click(clrBtn, delegate
            {
                ClearSearchBoxState();
                if (curRoute.Module == 3)
                {
                    if (history.Count > 0) GoBack();
                    else Navigate("codex://tongjian/rank", false);
                }
            });

            BuildTopBarDynamic();
        }

        static void BuildTopBarDynamic()
        {
            if (topBarNode == null) return;
            if (topBarDynamicNode != null) { topBarDynamicNode.SetActive(false); UnityEngine.Object.Destroy(topBarDynamicNode); }
            topBarDynamicNode = Ngui.Node("Dynamic", topBarNode.transform, Vector3.zero);

            float leftEdge = -Wd * 0.5f + 26f;
            float rightEdge = Wd * 0.5f - 26f;

            // 左侧返回历史钮
            bool canBack = history.Count > 0;
            Color backBd = canBack ? Gold : new Color(0.22f, 0.36f, 0.40f, 0.55f);
            Color backTx = canBack ? Gold : MutedText;
            GameObject backBtn = UiKit.GhostButton(topBarDynamicNode.transform, "BtnBack", new Vector3(leftEdge + 46f, 0f, 0f), 92, 38,
                "← 返回", 17, backBd, backTx, delegate { if (history.Count > 0) GoBack(); }, UiFont, Style);
            if (!canBack)
            {
                BoxCollider bc = backBtn.GetComponent<BoxCollider>();
                if (bc != null) bc.enabled = false;
            }

            // 四大核心模块 Tab（武林通鉴为第一部分，其余依次顺延）：武林通鉴 / 攻略情报 / 关键进度 / 收集一览
            int[] tabMods = new int[] { 4, 0, 1, 2 };
            string[] tabLabels = new string[] { "武林通鉴", "攻略情报", "关键进度", "收集一览" };
            string[] tabDefaultUris = new string[] {
                "codex://tongjian/rank",
                "codex://guide/scene/dukang",
                "codex://progress/ending",
                "codex://collect/ma"
            };
            float tabW = 148f;
            float tabStartX = leftEdge + 186f;
            for (int i = 0; i < 4; i++)
            {
                int modId = tabMods[i];
                bool active = (curRoute.Module == modId);
                float cx = tabStartX + i * (tabW + 12f);
                GameObject tab = Ngui.Node("MainTab_" + modId, topBarDynamicNode.transform, new Vector3(cx, 0f, 0f));
                Color bgN = active ? new Color(0.09f, 0.28f, 0.33f, 0.96f) : new Color(0.03f, 0.08f, 0.11f, 0.72f);
                Color bgH = active ? bgN : new Color(0.07f, 0.20f, 0.24f, 0.88f);
                Color bdN = active ? Gold : new Color(0.14f, 0.48f, 0.54f, 0.62f);
                Color bdH = active ? Gold : TealBright;
                RoundRef bgR = UiKit.RoundSolid(tab.transform, "Bg", Vector3.zero, (int)tabW, 42, 11, bgN, 10);
                RoundRef bdR = UiKit.RoundFrame(tab.transform, "Bd", Vector3.zero, (int)tabW, 42, 11, active ? 2 : 1, bdN, 11);
                if (active)
                    UiKit.RoundSolid(tab.transform, "Underline", new Vector3(0f, -19f, 0f), 58, 4, 2, Gold, 12);
                object tl = Ngui.Label(Ngui.Node("Lbl", tab.transform, Vector3.zero),
                    UiFont, tabLabels[i], 20, active ? Gold : Ivory, 13, "Center", "Center", false, 0);
                if (active) UiKit.Shadow(tl);
                Ngui.Box(tab, tabW, 42, Style.Trigger);
                UiKit.AddRoundHover(tab, bgR, bgN, bgH, bdR, bdN, bdH);
                string targetUri = tabDefaultUris[i];
                Ngui.Click(tab, delegate
                {
                    if (curRoute.Module == modId) return;
                    Navigate(targetUri, true);
                });
            }

            // 右侧：存档/排名上下文胶囊
            bool hasSave = currentSnap != null && currentSnap.HasSave;
            int capW = MakeEven(Mathf.Clamp(Mathf.RoundToInt(Wd * 0.180f), 260, 344));
            float capCx = rightEdge - capW * 0.5f;
            GameObject ctxGo = Ngui.Node("SaveCapsule", topBarDynamicNode.transform, new Vector3(capCx, 0f, 0f));
            Color ctxBg = hasSave ? new Color(0.05f, 0.17f, 0.16f, 0.92f) : new Color(0.04f, 0.09f, 0.12f, 0.82f);
            Color ctxBd = hasSave ? DoneBd : LockBd;
            RoundRef ctxBgR = UiKit.RoundSolid(ctxGo.transform, "Bg", Vector3.zero, capW, 38, 19, ctxBg, 10);
            RoundRef ctxBdR = UiKit.RoundFrame(ctxGo.transform, "Bd", Vector3.zero, capW, 38, 19, 1, ctxBd, 11);
            UiKit.Circle(Ngui.Node("Dot", ctxGo.transform, new Vector3(-capW * 0.5f + 18f, 0f, 0f)), hasSave ? DoneBd : MutedText, 10, 12);
            string ctxText = currentSnap != null ? currentSnap.ContextCapsule() : "离线浏览";
            if (hasSave && currentSnap.KofuDisplayRank > 0)
                ctxText += " · 第" + currentSnap.KofuDisplayRank + "名";
            object ctxLbl = Ngui.Label(Ngui.Node("Lbl", ctxGo.transform, new Vector3(-capW * 0.5f + 32f, 0f, 0f)),
                UiFont, ctxText, 16, hasSave ? DoneTx : MistText, 12, "Left", "Left", false, 0);
            Ngui.Set(ctxLbl, "mEncoding", false);
            FitSingleLine(ctxLbl, capW - 44, 26);
            Ngui.Box(ctxGo, capW, 38, Style.Trigger);
            UiKit.AddRoundHover(ctxGo, ctxBgR, ctxBg, CardBgHover, ctxBdR, ctxBd, Gold);
            Ngui.Click(ctxGo, delegate
            {
                currentSnap = SnapshotEngine.Get(true);
                if (currentSnap.HasSave) Navigate("codex://tongjian/player", true);
                else RefreshBody(true);
            });

            if (searchBoxBdRef != null)
            {
                Color sCol = curRoute.Module == 3 ? Gold : TealBright;
                searchBoxBdRef.SetColor(sCol);
            }
        }

        static void BuildFooter()
        {
            float footY = -Hd * 0.5f + 33f;
            GameObject foot = Ngui.Node("Footer", root.transform, new Vector3(0f, footY, 0f));
            footerLeftLbl = Ngui.Label(Ngui.Node("Breadcrumb", foot.transform, new Vector3(-Wd * 0.5f + 28f, 0f, 0f)),
                UiFont, "", 17, MistText, 12, "Left", "Left", false, 0);
            Ngui.Set(footerLeftLbl, "mEncoding", false);

            // 右下原生风格关闭按钮（参照 ModManager 確定/关闭位）+ 快捷键提示
            UiKit.GreenButton(foot.transform, "BtnCloseFoot", new Vector3(Wd * 0.5f - 96f, 0f, 0f), 136, 42,
                "关 闭", 19, delegate { Close(); }, UiFont, Style);

            footerHintLbl = Ngui.Label(Ngui.Node("Hints", foot.transform, new Vector3(Wd * 0.5f - 186f, 0f, 0f)),
                UiFont, HotkeyClient.GetDisplay("wuxiacodex.toggle") + " 开关 · / 搜索 · 滚轮/拖拽滚动 · ESC 关闭",
                16, MistText, 12, "Right", "Right", false, 0);
            lastHotkeyRev = HotkeyClient.GetRevision();
        }

        static void UpdateFooterText()
        {
            if (footerLeftLbl == null) return;
            string modName = curRoute.Module == 4 ? "武林通鉴" :
                             (curRoute.Module == 0 ? "攻略情报" :
                             (curRoute.Module == 1 ? "关键进度" :
                             (curRoute.Module == 2 ? "收集一览" : "全局搜索")));
            string subCn = SubKeyToCn(curRoute);
            string snapInfo = currentSnap != null ? ("快照 " + currentSnap.CaptureMs.ToString("F1") + "ms") : "";
            string txt = "位置：" + modName + " › " + subCn + "    |    " + snapInfo + " · " + MemProbe.Summary();
            Ngui.SetText(footerLeftLbl, txt);
        }

        static string SubKeyToCn(NavRoute r)
        {
            if (r == null) return "";
            if (r.Module == 3) return "搜索「" + (r.SearchQuery ?? "") + "」";
            string k = r.SubKey ?? "";
            if (r.Module == 4)
            {
                if (k == "player") return "武林高手榜 · 定位主角";
                if (k == "weapons") return "神兵利器谱";
                if (k == "martial" || k == "neigong") return "武学绝艺录";
                if (k == "skills") return "百工技艺典";
                if (k == "sects") return "天下门派志";
                if (k == "persons") return "江湖人物志";
                if (k == "person")
                {
                    TongjianPersonInfo pi = CodexData.FindPerson(r.FocusId);
                    return pi != null ? ("人物详情 · " + pi.Name) : "人物详情";
                }
                return "武林高手榜";
            }
            if (k.StartsWith("scene:"))
            {
                SceneInfo sc = CodexData.FindScene(k.Substring(6));
                return sc != null ? sc.Name : k;
            }
            if (k == "ref") return "必看专题";
            if (k == "quiz") return "英雄会文考";
            if (k == "cond") return "状态效果";
            if (k == "ma") return "武功招式";
            if (k == "ng") return "内功心法";
            if (k == "eq") return "神兵装备";
            if (k == "tal") return "天赋一览";
            if (k == "store") return "商店货单";
            if (k == "gift") return "送礼偏好";
            if (k == "ending") return "主线结局";
            if (k == "heroine") return "情圣与红颜";
            if (k == "mengchang") return "再世孟尝";
            if (k == "art") return "顶级绝学";
            if (k == "tactic") return "十四天书";
            if (k == "combo") return "组合结局";
            if (k == "radar") return "临期雷达";
            if (k == "temple") return "圣堂与天赋";
            if (k == "chest") return "大地图宝箱";
            if (k == "title") return "江湖称号";
            if (k == "comp") return "同伴与动物";
            if (k == "achi") return "成就与历练";
            return k;
        }

        public static void RefreshBody(bool rebuildTopBar)
        {
            RefreshBodyInternal(rebuildTopBar, -1f);
        }

        public static void RefreshBodyKeepScroll()
        {
            float savedY = (mainScrollContent != null) ? mainScrollContent.transform.localPosition.y : -1f;
            RefreshBodyInternal(false, savedY);
        }

        static void RefreshBodyInternal(bool rebuildTopBar, float restoreScrollY)
        {
            if (root == null) return;
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            pendingRenderSteps.Clear();
            cursorY = 0f;
            scrollFocusY = restoreScrollY;
            immediateFocusFlush = (restoreScrollY > 0f);
            currentSnap = SnapshotEngine.Get(false);
            Ngui.CleanHandlers();

            if (rebuildTopBar) BuildTopBarDynamic();
            BuildSidebar();
            BuildWorkspaceShell();

            if (curRoute.Module == 3) RenderGlobalSearch();
            else if (curRoute.Module == 4) CodexRenderTongjian.Render(curRoute, currentSnap);
            else if (curRoute.Module == 0) CodexRenderPart1.Render(curRoute, currentSnap);
            else if (curRoute.Module == 1) CodexRenderPart2.Render(curRoute, currentSnap);
            else if (curRoute.Module == 2) CodexRenderPart3.Render(curRoute, currentSnap);

            int initBudget = immediateFocusFlush ? 90 : 14;
            while (initBudget-- > 0 && pendingRenderSteps.Count > 0)
            {
                Action step = pendingRenderSteps.Dequeue();
                try { step(); }
                catch (Exception ex) { Errors.Record("codex.initstep", ex); }
            }
            FinishCursorScrollSync();
            UpdateFooterText();
            SetLayerRecursive(root, uiLayer);
            sw.Stop();
            LastRenderMs = sw.Elapsed.TotalMilliseconds;
        }

        // ---------------------------------------------------------------- 左侧导航栏（标题精简版）

        static void BuildSidebar()
        {
            if (sidebarRoot != null) { sidebarRoot.SetActive(false); UnityEngine.Object.Destroy(sidebarRoot); }
            float sideCx = -Wd * 0.5f + 24f + SidebarW * 0.5f;
            sidebarRoot = Ngui.Node("Sidebar", root.transform, new Vector3(sideCx, contentCenterY, 0f));

            float h = contentHeight - 8f;
            GameObject area = UiKit.ScrollArea(sidebarRoot.transform, "SideScroll", 0f, 0f, SidebarW - 6f, h, depthBase + 2, Style, out sideScrollContent);
            sideScrollBar = UiKit.AttachScrollBar(area, sideScrollContent, SidebarW - 6f, h, Style, delegate { return sideMaxScrollY; });
            UiKit.WireScroll(area, sideScrollContent, delegate { return sideMaxScrollY; });

            float y = h * 0.5f - 24f;
            bool hasSave = currentSnap != null && currentSnap.HasSave;

            if (curRoute.Module == 4 || curRoute.Module == 3)
            {
                AddSideHeader(ref y, "武林通鉴 · 徐子易著");
                int totRank = currentSnap != null ? currentSnap.LiveKofuBoard.Count : 113;
                bool isRankPage = curRoute.Module == 4 && (curRoute.SubKey == "rank" || curRoute.SubKey == "player" || curRoute.SubKey == "all" || string.IsNullOrEmpty(curRoute.SubKey));
                AddSideItem(ref y, "武林高手榜", totRank + "人", isRankPage, "codex://tongjian/rank");
                AddSideItem(ref y, "神兵利器谱", CodexData.TongjianWeapons().Count + "件", curRoute.Module == 4 && curRoute.SubKey == "weapons", "codex://tongjian/weapons");
                int totArt = CodexData.TongjianRoutines().Count + CodexData.TongjianNeigongs().Count;
                bool isArtPage = curRoute.Module == 4 && (curRoute.SubKey == "martial" || curRoute.SubKey == "neigong");
                AddSideItem(ref y, "武学绝艺录", totArt + "门", isArtPage, "codex://tongjian/martial");
                AddSideItem(ref y, "百工技艺典", CountAbilityBooksBadge(currentSnap), curRoute.Module == 4 && curRoute.SubKey == "skills", "codex://tongjian/skills");
                AddSideItem(ref y, "天下门派志", CodexData.TongjianSects().Count + "派", curRoute.Module == 4 && curRoute.SubKey == "sects", "codex://tongjian/sects");
                bool isPerPage = curRoute.Module == 4 && (curRoute.SubKey == "persons" || curRoute.SubKey == "person");
                AddSideItem(ref y, "江湖人物志", CodexData.TongjianPersons().Count + "人", isPerPage, "codex://tongjian/persons");
            }
            else if (curRoute.Module == 0)
            {
                AddSideHeader(ref y, "大场景与终局攻略");
                List<SceneInfo> scs = CodexData.Scenes();
                for (int i = 0; i < scs.Count; i++)
                {
                    SceneInfo sc = scs[i];
                    string key = "scene:" + sc.Id;
                    string badge = sc.Group == "终局大地图" ? "终局" : (sc.Steps.Count + "项");
                    if (hasSave && IsSceneCodeMatch(sc.MapCodes, currentSnap.SceneCode))
                        badge = "当前";
                    AddSideItem(ref y, sc.Name, badge, curRoute.Module == 0 && curRoute.SubKey == key,
                        "codex://guide/scene/" + sc.Id);
                }
                y -= 8f;
                AddSideHeader(ref y, "实操机制与速查");
                AddSideItem(ref y, "必看专题", CodexData.RefGuides().Count + "篇", curRoute.Module == 0 && curRoute.SubKey == "ref", "codex://guide/ref");
                AddSideItem(ref y, "英雄会文考", CodexData.HeroQuiz().Count + "题", curRoute.Module == 0 && curRoute.SubKey == "quiz", "codex://guide/quiz");
                AddSideItem(ref y, "状态效果", CodexData.Conditions().Count + "种", curRoute.Module == 0 && curRoute.SubKey == "cond", "codex://guide/cond");
                AddSideItem(ref y, "天赋一览", "25", curRoute.Module == 0 && curRoute.SubKey == "tal", "codex://guide/tal");
                AddSideItem(ref y, "商店货单", "67", curRoute.Module == 0 && curRoute.SubKey == "store", "codex://guide/store");
                AddSideItem(ref y, "送礼偏好", "47", curRoute.Module == 0 && curRoute.SubKey == "gift", "codex://guide/gift");
            }
            else if (curRoute.Module == 1)
            {
                AddSideHeader(ref y, "关键进度预览");
                AddSideItem(ref y, "主线结局", "6线·全结局", curRoute.SubKey == "ending", "codex://progress/ending");
                AddSideItem(ref y, "情圣与红颜", "14人", curRoute.SubKey == "heroine", "codex://progress/heroine");
                AddSideItem(ref y, "再世孟尝", "15男", curRoute.SubKey == "mengchang", "codex://progress/mengchang");
                AddSideItem(ref y, "顶级绝学", "9组", curRoute.SubKey == "art", "codex://progress/art");
                AddSideItem(ref y, "十四天书", "14本", curRoute.SubKey == "tactic", "codex://progress/tactic");
                AddSideItem(ref y, "组合结局", "6组", curRoute.SubKey == "combo", "codex://progress/combo");
                AddSideItem(ref y, "临期雷达", "防漏", curRoute.SubKey == "radar", "codex://progress/radar");
                AddSideItem(ref y, "圣堂与天赋", "跨周目", curRoute.SubKey == "temple", "codex://progress/temple");
            }
            else if (curRoute.Module == 2)
            {
                AddSideHeader(ref y, "游戏收集一览");
                AddSideItem(ref y, "武功招式", CountOwnedMaBadge(currentSnap), curRoute.SubKey == "ma", "codex://collect/ma");
                AddSideItem(ref y, "内功心法", CountOwnedNgBadge(currentSnap), curRoute.SubKey == "ng", "codex://collect/ng");
                AddSideItem(ref y, "神兵装备", CountOwnedEquipBadge(currentSnap), curRoute.SubKey == "eq", "codex://collect/eq");
                AddSideItem(ref y, "十四天书", CountOwnedTacticBadge(currentSnap), curRoute.SubKey == "tactic", "codex://collect/tactic");
                AddSideItem(ref y, "大地图宝箱", CountOwnedChestBadge(currentSnap), curRoute.SubKey == "chest", "codex://collect/chest");
                AddSideItem(ref y, "江湖称号", CountOwnedTitleBadge(currentSnap), curRoute.SubKey == "title", "codex://collect/title");
                AddSideItem(ref y, "同伴与动物", CountOwnedCompBadge(currentSnap), curRoute.SubKey == "comp", "codex://collect/comp");
                AddSideItem(ref y, "成就与历练", CountAchiBadge(currentSnap), curRoute.SubKey == "achi", "codex://collect/achi");
            }

            float contentH = (h * 0.5f - y) + 20f;
            sideMaxScrollY = Mathf.Max(0f, contentH - h);
            if (sideScrollBar != null) sideScrollBar.Sync(0f, sideMaxScrollY);
        }

        static bool IsSceneCodeMatch(string mapCodes, string curCode)
        {
            if (string.IsNullOrEmpty(mapCodes) || string.IsNullOrEmpty(curCode)) return false;
            string[] toks = mapCodes.Split(',');
            for (int i = 0; i < toks.Length; i++)
                if (string.Equals(toks[i].Trim(), curCode, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string CountOwnedMaBadge(SaveSnapshot s)
        {
            List<MartialArtInfo> all = CodexData.MartialArts();
            if (s == null || !s.HasSave) return all.Count.ToString();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.RoutineLv(all[i].Id) > 0) c++;
            return c + "/" + all.Count;
        }

        static string CountOwnedNgBadge(SaveSnapshot s)
        {
            List<NeigongInfo> all = CodexData.Neigongs();
            if (s == null || !s.HasSave) return all.Count.ToString();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.NeigongLv(all[i].Id) > 0) c++;
            return c + "/" + all.Count;
        }

        static string CountOwnedChestBadge(SaveSnapshot s)
        {
            List<ChestInfo> all = CodexData.Chests();
            if (s == null || !s.HasSave) return all.Count.ToString();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.HasChest(all[i].BoxId)) c++;
            return c + "/" + all.Count;
        }

        static string CountOwnedTitleBadge(SaveSnapshot s)
        {
            List<TitleInfo> all = CodexData.Titles();
            if (s == null || !s.HasSave) return all.Count.ToString();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.HasTitle(all[i].Id)) c++;
            return c + "/" + all.Count;
        }

        static string CountOwnedEquipBadge(SaveSnapshot s)
        {
            if (s == null || !s.HasSave) return "209";
            List<EquipInfo> all = CodexData.Equips();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.OwnsItem(all[i].Id)) c++;
            return c + "/" + all.Count;
        }

        static string CountOwnedTacticBadge(SaveSnapshot s)
        {
            if (s == null || !s.HasSave) return "14";
            List<TacticInfo> all = CodexData.Tactics();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.HasAbility(all[i].Id)) c++;
            return c + "/" + all.Count;
        }

        static string CountOwnedCompBadge(SaveSnapshot s)
        {
            List<CompanionInfo> all = CodexData.Companions();
            if (s == null || !s.HasSave) return all.Count.ToString();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.HasCompanion(all[i].CharId)) c++;
            return c + "/" + all.Count;
        }

        static string CountAchiBadge(SaveSnapshot s)
        {
            if (s == null) return "164";
            List<AchiInfo> all = CodexData.Achievements();
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.IsAchiOpen(all[i].Id)) c++;
            return c + "/" + all.Count;
        }

        static string CountAbilityBooksBadge(SaveSnapshot s)
        {
            List<AbilityBookInfo> all = CodexData.AbilityBooks();
            if (s == null || !s.HasSave) return all.Count + "卷";
            int c = 0;
            for (int i = 0; i < all.Count; i++) if (s.HasAbility(all[i].Id)) c++;
            return c + "/" + all.Count;
        }

        static void AddSideHeader(ref float y, string text)
        {
            int halfW = SidebarW / 2;
            Ngui.Label(Ngui.Node("SideHdr", sideScrollContent.transform, new Vector3(-halfW + 22f, y, 0f)),
                UiFont, text, 17, Gold, 4, "Left", "Left", false, 0);
            y -= 34f;
        }

        static void AddSideItem(ref float y, string title, string badge, bool active, string uri)
        {
            int w = MakeEven(SidebarW - 32);
            const int ih = 44;
            GameObject item = Ngui.Node("SideItem", sideScrollContent.transform, new Vector3(-6f, y, 0f));
            Color bgN = active ? new Color(0.08f, 0.25f, 0.29f, 0.94f) : new Color(0.03f, 0.07f, 0.09f, 0.45f);
            Color bgH = active ? bgN : new Color(0.06f, 0.16f, 0.20f, 0.78f);
            Color bdN = active ? Gold : new Color(0.12f, 0.40f, 0.46f, 0.32f);
            Color bdH = active ? Gold : TealBright;

            RoundRef bgR = UiKit.RoundSolid(item.transform, "Bg", Vector3.zero, w, ih, 9, bgN, 3);
            RoundRef bdR = UiKit.RoundFrame(item.transform, "Bd", Vector3.zero, w, ih, 9, 1, bdN, 4);
            if (active)
                UiKit.RoundSolid(item.transform, "Bar", new Vector3(-w * 0.5f + 5f, 0f, 0f), 4, 26, 2, Gold, 5);

            object tl = Ngui.Label(Ngui.Node("Lbl", item.transform, new Vector3(-w * 0.5f + 16f, 0f, 0f)),
                UiFont, title, 19, active ? Gold : Ivory, 5, "Left", "Left", false, 0);
            Ngui.Set(tl, "mEncoding", false);
            FitSingleLine(tl, w - 88, 28);

            if (!string.IsNullOrEmpty(badge))
            {
                Color bCol = badge == "当前" ? DoneTx : (active ? Gold : MistText);
                Ngui.Label(Ngui.Node("Badge", item.transform, new Vector3(w * 0.5f - 12f, 0f, 0f)),
                    UiFont, badge, 16, bCol, 5, "Right", "Right", false, 0);
            }

            Ngui.Box(item, w, ih, Style.Trigger);
            UiKit.AddRoundHover(item, bgR, bgN, bgH, bdR, bdN, bdH);
            UiKit.WireScroll(item, sideScrollContent, delegate { return sideMaxScrollY; });
            string captured = uri;
            Ngui.Click(item, delegate { Navigate(captured, true); });

            y -= 50f;
        }

        // ---------------------------------------------------------------- 右侧满屏主工作区

        static void BuildWorkspaceShell()
        {
            CodexRenderSkillBooks.ClearScrollRefs();
            if (workRoot != null) { workRoot.SetActive(false); UnityEngine.Object.Destroy(workRoot); }
            float leftStart = -Wd * 0.5f + 24f + SidebarW + 18f;
            float workCx = leftStart + WorkW * 0.5f;
            workRoot = Ngui.Node("Workspace", root.transform, new Vector3(workCx, contentCenterY, 0f));

            toolbarNode = Ngui.Node("Toolbar", workRoot.transform, new Vector3(0f, contentHeight * 0.5f - 24f, 0f));
            mainScrollArea = UiKit.ScrollArea(workRoot.transform, "MainScroll", 0f, -26f, WorkW, WorkH, depthBase + 4, Style, out mainScrollContent);
            mainScrollBar = UiKit.AttachScrollBar(mainScrollArea, mainScrollContent, WorkW, WorkH, Style, delegate { return mainMaxScrollY; });
            UiKit.WireScroll(mainScrollArea, mainScrollContent, delegate { return mainMaxScrollY; });

            cursorY = WorkH * 0.5f - 14f;
            mainMaxScrollY = 0f;
        }

        public static Transform RootTransform { get { return root != null ? root.transform : null; } }
        public static Transform ToolbarParent { get { return toolbarNode != null ? toolbarNode.transform : null; } }
        public static Transform MainContentParent { get { return mainScrollContent != null ? mainScrollContent.transform : null; } }
        public static float MainMaxScrollY { get { return mainMaxScrollY; } }
        public static float ContentHeight { get { return contentHeight; } }
        public static int DepthBase { get { return depthBase; } }

        public static void ApplyLayer(GameObject go)
        {
            SetLayerRecursive(go, uiLayer);
        }

        // 供独立分栏工作区（如「百工技艺典」双栏线装阅览阁）接管完整右侧工作区
        public static Transform AcquireCustomWorkspace()
        {
            if (toolbarNode != null) toolbarNode.SetActive(false);
            if (mainScrollArea != null) mainScrollArea.SetActive(false);
            if (workRoot == null) return null;
            GameObject custom = Ngui.Node("CustomWorkspace", workRoot.transform, Vector3.zero);
            return custom.transform;
        }

        public static void EnqueueRender(Action step)
        {
            if (step != null) pendingRenderSteps.Enqueue(step);
        }

        public static float AllocCursorY(float height, float gap)
        {
            float cy = cursorY - height * 0.5f;
            cursorY -= (height + gap);
            return cy;
        }

        public static void RequestImmediateFocusFlush()
        {
            immediateFocusFlush = true;
        }

        public static void MarkScrollFocusHere(float cardCenterY)
        {
            if (scrollFocusY < 0f)
                scrollFocusY = Mathf.Max(0f, (WorkH * 0.5f - cardCenterY) - 160f);
        }

        static void FinishCursorScrollSync()
        {
            if (mainScrollContent == null) return;
            float totalH = (WorkH * 0.5f - cursorY) + 22f;
            mainMaxScrollY = Mathf.Max(0f, totalH - WorkH);
            if (scrollFocusY >= 0f && (pendingRenderSteps.Count == 0 || mainMaxScrollY >= scrollFocusY))
            {
                UiKit.SetScroll(mainScrollContent, scrollFocusY, mainMaxScrollY);
                if (pendingRenderSteps.Count == 0) scrollFocusY = -1f;
            }
            if (mainScrollBar != null)
                mainScrollBar.Sync(mainScrollContent.transform.localPosition.y, mainMaxScrollY);
            SetLayerRecursive(mainScrollContent, uiLayer);
        }

        public static void WireMainScroll(GameObject go)
        {
            if (go != null && mainScrollContent != null)
                UiKit.WireScroll(go, mainScrollContent, delegate { return mainMaxScrollY; });
        }

        public static void BuildFilterToolbar(string[] labels, string[] values, string activeVal, Action<string> onSelect,
            int curPage, int totalPages, Action<int> onPage)
        {
            if (toolbarNode == null) return;
            float x = -WorkW * 0.5f + 16f;
            for (int i = 0; i < labels.Length; i++)
            {
                string lbl = labels[i];
                string val = values[i];
                bool act = string.Equals(activeVal ?? "", val ?? "", StringComparison.OrdinalIgnoreCase);
                int w = MakeEven(Mathf.Max(78, Mathf.RoundToInt(EstimateTextWidth(lbl, 17)) + 28));
                if (x + w > WorkW * 0.5f - (totalPages > 1 ? 220f : 16f)) break;

                GameObject chip = Ngui.Node("Chip_" + i, toolbarNode.transform, new Vector3(x + w * 0.5f, 0f, 0f));
                Color bgN = act ? new Color(0.11f, 0.34f, 0.38f, 0.96f) : new Color(0.03f, 0.08f, 0.11f, 0.80f);
                Color bgH = act ? bgN : new Color(0.07f, 0.21f, 0.25f, 0.92f);
                Color bdN = act ? Gold : new Color(0.14f, 0.46f, 0.52f, 0.62f);
                RoundRef bgR = UiKit.RoundSolid(chip.transform, "Bg", Vector3.zero, w, 36, 17, bgN, 4);
                RoundRef bdR = UiKit.RoundFrame(chip.transform, "Bd", Vector3.zero, w, 36, 17, 1, bdN, 5);
                Ngui.Label(Ngui.Node("Lbl", chip.transform, Vector3.zero),
                    UiFont, lbl, 17, act ? Gold : MistText, 6, "Center", "Center", false, 0);
                Ngui.Box(chip, w, 36, Style.Trigger);
                UiKit.AddRoundHover(chip, bgR, bgN, bgH, bdR, bdN, Gold);
                string capV = val;
                Ngui.Click(chip, delegate { if (onSelect != null) onSelect(capV); });
                x += w + 8f;
            }

            if (totalPages > 1)
            {
                float rx = WorkW * 0.5f - 24f;
                UiKit.GhostButton(toolbarNode.transform, "PageNext", new Vector3(rx - 23f, 0f, 0f), 46, 36,
                    "▶", 17, curPage + 1 < totalPages ? TealBright : MutedText, curPage + 1 < totalPages ? Ivory : MutedText,
                    delegate { if (curPage + 1 < totalPages && onPage != null) onPage(curPage + 1); }, UiFont, Style);
                Ngui.Label(Ngui.Node("PageInfo", toolbarNode.transform, new Vector3(rx - 90f, 0f, 0f)),
                    UiFont, (curPage + 1) + " / " + totalPages, 17, Gold, 6, "Center", "Center", false, 0);
                UiKit.GhostButton(toolbarNode.transform, "PagePrev", new Vector3(rx - 157f, 0f, 0f), 46, 36,
                    "◀", 17, curPage > 0 ? TealBright : MutedText, curPage > 0 ? Ivory : MutedText,
                    delegate { if (curPage > 0 && onPage != null) onPage(curPage - 1); }, UiFont, Style);
            }
        }

        // ---------------------------------------------------------------- 全局搜索视图

        static void RenderGlobalSearch()
        {
            string q = curRoute.SearchQuery ?? "";
            BuildFilterToolbar(
                new string[] { "热搜：排名", "幽冥剑", "佛剑", "逍遥谷", "三绝艳", "六脉", "辟邪", "凌波", "杭州", "龙王" },
                new string[] { "排名", "幽冥剑", "佛剑", "逍遥谷", "三绝艳", "六脉", "辟邪", "凌波", "杭州", "龙王" },
                q,
                delegate(string kw)
                {
                    if (searchInputComp != null) Ngui.Set(searchInputComp, "value", kw);
                    lastPolledSearch = kw;
                    Search(kw);
                },
                0, 1, null);

            List<SearchHit> hits = CodexData.SearchAll(q, currentSnap);
            RenderBannerCard("全局搜索：「" + q + "」",
                "一次性聚合检索 [武林通鉴] · [攻略情报] · [关键进度] · [收集一览]，支持中文与首字母简拼。",
                hits.Count + " 条命中", hits.Count > 0 ? 1f : 0f, "");

            if (hits.Count == 0)
            {
                RenderEmptyNotice("未找到与「" + q + "」相关的词条", "可尝试输入简拼（如 pm 查排名、lm 查六脉、px 查辟邪、lb 查凌波、hz 查杭州、zsmc 查再世孟尝）。");
                return;
            }

            for (int i = 0; i < hits.Count; i++)
            {
                SearchHit h = hits[i];
                EnqueueRender(delegate
                {
                    int w = WorkW - 56;
                    int titleW = Math.Max(220, w - 450);
                    int subW = Math.Max(240, w - 128);
                    int titleLines = EstimateWrappedLines(h.Title, titleW, 20);
                    int subLines = EstimateWrappedLines(h.Subtitle, subW, 16);
                    int cardH = MakeEven(Math.Max(86, 20 + titleLines * 26 + 8 + subLines * 23 + 16));
                    float cy = AllocCursorY(cardH, 10f);

                    GameObject card = Ngui.Node("HitCard", mainScrollContent.transform, new Vector3(-8f, cy, 0f));
                    RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, cardH, 10, CardBg, 2);
                    RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, cardH, 10, 1, CardBd, 3);

                    float topY = cardH * 0.5f - 24f;
                    string modName = h.Module == 4 ? "武林通鉴" : (h.Module == 0 ? "攻略情报" : (h.Module == 1 ? "关键进度" : "收集一览"));
                    Color mBg = h.Module == 0 ? LockBg : (h.Module == 1 ? ProgBg : (h.Module == 2 ? DoneBg : new Color(0.22f, 0.14f, 0.04f, 0.92f)));
                    Color mBd = h.Module == 0 ? TealBright : (h.Module == 1 ? Gold : (h.Module == 2 ? DoneBd : Gold));
                    Color mTx = h.Module == 0 ? MistText : (h.Module == 1 ? ProgTx : (h.Module == 2 ? DoneTx : Gold));
                    DrawPill(card.transform, -w * 0.5f + 68f, topY, 108, 28, modName, mBg, mBd, mTx, 5);
                    DrawPill(card.transform, -w * 0.5f + 194f, topY, 124, 28, h.Badge,
                        new Color(0.05f, 0.14f, 0.18f, 0.9f), Teal, MistText, 5);

                    if (titleLines <= 1)
                    {
                        object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(-w * 0.5f + 268f, topY, 0f)),
                            UiFont, h.Title, 20, Ivory, 6, "Left", "Left", false, 0);
                        Ngui.Set(tl, "mEncoding", false);
                    }
                    else
                    {
                        object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(-w * 0.5f + 268f, topY + 12f, 0f)),
                            UiFont, h.Title, 20, Ivory, 6, "TopLeft", "Left", true, titleW);
                        Ngui.Set(tl, "mEncoding", false);
                    }

                    if (!string.IsNullOrEmpty(h.LiveTag))
                    {
                        Color lb, lbd, lt;
                        GetStateColors(h.LiveState == 1 ? CondState.Done : (h.LiveState == 2 ? CondState.InProgress : CondState.Locked), out lb, out lbd, out lt);
                        DrawPill(card.transform, w * 0.5f - 84f, topY, 132, 28, h.LiveTag, lb, lbd, lt, 6);
                    }

                    float subTopY = cardH * 0.5f - (20f + titleLines * 26f + 6f);
                    object sub = Ngui.Label(Ngui.Node("Sub", card.transform, new Vector3(-w * 0.5f + 18f, subTopY, 0f)),
                        UiFont, h.Subtitle, 16, MistText, 5, "TopLeft", "Left", true, subW);
                    Ngui.Set(sub, "mEncoding", false);

                    Ngui.Label(Ngui.Node("Go", card.transform, new Vector3(w * 0.5f - 20f, -cardH * 0.5f + 20f, 0f)),
                        UiFont, "直达 →", 16, Gold, 6, "Right", "Right", false, 0);

                    Ngui.Box(card, w, cardH, Style.Trigger);
                    UiKit.AddRoundHover(card, bgR, CardBg, CardBgHover, bdR, CardBd, Gold);
                    WireMainScroll(card);
                    string uri = h.Uri;
                    Ngui.Click(card, delegate { Navigate(uri, true); });
                });
            }
        }

        // ---------------------------------------------------------------- 共享高颜值 UI 原语

        public static void RenderBannerCard(string title, string subtitle, string counterText, float ratio, string warning)
        {
            RenderBannerCard(title, subtitle, counterText, ratio, warning, "");
        }

        public static void RenderBannerCard(string title, string subtitle, string counterText, float ratio, string warning, string bannerArt)
        {
            EnqueueRender(delegate
            {
                bool hasWarn = !string.IsNullOrEmpty(warning);
                bool hasArt = !string.IsNullOrEmpty(bannerArt);
                int w = WorkW - 56;
                int leftPad = hasArt ? 104 : 22;
                int subLines = EstimateWrappedLines(subtitle, w - leftPad - 30, 16);
                bool multiSub = subLines >= 2;
                int h = (multiSub ? MakeEven(Math.Max(124, 60 + subLines * 24 + 22)) : (hasArt ? 116 : 94)) + (hasWarn ? 32 : 0);
                float cy = AllocCursorY(h, 12f);
                GameObject card = Ngui.Node("Banner", mainScrollContent.transform, new Vector3(-8f, cy, 0f));

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 12, new Color(0.036f, 0.112f, 0.138f, 0.90f), 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 12, 1, Gold, 3);
                UiKit.RoundSolid(card.transform, "LeftBar", new Vector3(-w * 0.5f + 6f, 0f, 0f), 5, h - 22, 2, Gold, 4);

                if (hasArt)
                {
                    int artH = MakeEven(Math.Min(h - 20, 122));
                    int artW = MakeEven(Mathf.RoundToInt(artH * 0.58f));
                    DrawEndingArt(card.transform, -w * 0.5f + 56f, 0f, artW, artH, bannerArt, "终", Gold, 5, false);
                }

                float topY = h * 0.5f - 26f;
                object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(-w * 0.5f + leftPad, topY, 0f)),
                    UiFont, title, 24, Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(tl, "mEncoding", false);
                UiKit.Shadow(tl);
                FitSingleLine(tl, w - leftPad - 236, 32);

                if (!string.IsNullOrEmpty(counterText))
                {
                    int cwPill = MakeEven(Mathf.Max(156, Mathf.RoundToInt(EstimateTextWidth(counterText, 16)) + 26));
                    DrawPill(card.transform, w * 0.5f - 18f - cwPill * 0.5f, topY, cwPill, 30, counterText,
                        new Color(0.08f, 0.24f, 0.28f, 0.94f), Gold, Gold, 6);
                }

                if (multiSub)
                {
                    object sub = Ngui.Label(Ngui.Node("Sub", card.transform, new Vector3(-w * 0.5f + leftPad, topY - 24f, 0f)),
                        UiFont, subtitle, 16, MistText, 5, "TopLeft", "Left", true, w - leftPad - 26);
                    Ngui.Set(sub, "mEncoding", false);
                }
                else
                {
                    object sub = Ngui.Label(Ngui.Node("Sub", card.transform, new Vector3(-w * 0.5f + leftPad, topY - 34f, 0f)),
                        UiFont, subtitle, 17, MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(sub, "mEncoding", false);
                    FitSingleLine(sub, w - leftPad - 24, 26);
                }

                float barY = -h * 0.5f + (hasWarn ? 38f : 14f);
                if (ratio >= 0f)
                    DrawProgressBar(card.transform, -w * 0.5f + leftPad, barY, w - leftPad - 22, 8, ratio, TealBright, 5);

                if (hasWarn)
                {
                    object wl = Ngui.Label(Ngui.Node("Warn", card.transform, new Vector3(-w * 0.5f + leftPad, -h * 0.5f + 18f, 0f)),
                        UiFont, warning, 16, new Color(1.00f, 0.78f, 0.52f, 1f), 6, "Left", "Left", false, 0);
                    Ngui.Set(wl, "mEncoding", false);
                    FitSingleLine(wl, w - leftPad - 22, 24);
                }

                Ngui.Box(card, w, h, Style.Trigger);
                WireMainScroll(card);
            });
        }

        public static void RenderEmptyNotice(string title, string desc)
        {
            EnqueueRender(delegate
            {
                float cy = AllocCursorY(156f, 12f);
                int w = WorkW - 56;
                GameObject card = Ngui.Node("EmptyNotice", mainScrollContent.transform, new Vector3(-8f, cy, 0f));
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, 156, 12, CardBg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, 156, 12, 1, Teal, 3);
                Ngui.Label(Ngui.Node("T", card.transform, new Vector3(0f, 28f, 0f)),
                    UiFont, title, 24, Gold, 5, "Center", "Center", false, 0);
                object d = Ngui.Label(Ngui.Node("D", card.transform, new Vector3(0f, -20f, 0f)),
                    UiFont, desc, 17, MistText, 5, "Center", "Center", true, w - 160);
                Ngui.Set(d, "mEncoding", false);
                Ngui.MarkChanged(d);
            });
        }

        public static void RenderSpoilerGate(string title, Action onReveal)
        {
            EnqueueRender(delegate
            {
                float cy = AllocCursorY(168f, 12f);
                int w = WorkW - 56;
                GameObject card = Ngui.Node("SpoilerGate", mainScrollContent.transform, new Vector3(-8f, cy, 0f));
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, 168, 12, new Color(0.08f, 0.06f, 0.06f, 0.92f), 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, 168, 12, 1, Gold, 3);
                Ngui.Label(Ngui.Node("T", card.transform, new Vector3(0f, 40f, 0f)),
                    UiFont, "防剧透折叠：「" + title + "」", 23, Gold, 5, "Center", "Center", false, 0);
                Ngui.Label(Ngui.Node("D", card.transform, new Vector3(0f, 4f, 0f)),
                    UiFont, "当前尚未进入终局大地图（可在 F9 管理器中关闭防剧透，或点击下方按钮临时展开本页）。",
                    17, MistText, 5, "Center", "Center", false, 0);
                UiKit.GreenButton(card.transform, "BtnReveal", new Vector3(0f, -44f, 0f), 216, 40,
                    "临时展开查看攻略", 17, delegate { if (onReveal != null) onReveal(); }, UiFont, Style);
            });
        }

        public static bool SpoilerOverride { get { return allowSpoilerOverride; } set { allowSpoilerOverride = value; } }

        public static void DrawPill(Transform parent, float cx, float cy, int w, int h, string text, Color bg, Color bd, Color tx, int depth)
        {
            w = MakeEven(w); h = MakeEven(Math.Max(26, h));
            int r = Math.Min(h / 2, 13);
            UiKit.RoundSolid(parent, "PillBg", new Vector3(cx, cy, 0f), w, h, r, bg, depth);
            UiKit.RoundFrame(parent, "PillBd", new Vector3(cx, cy, 0f), w, h, r, 1, bd, depth + 1);
            object l = Ngui.Label(Ngui.Node("PillTx", parent, new Vector3(cx, cy, 0f)),
                UiFont, text, 16, tx, depth + 2, "Center", "Center", false, 0);
            Ngui.Set(l, "mEncoding", false);
            FitSingleLine(l, w - 8, h - 2);
        }

        public static void DrawProgressBar(Transform parent, float leftX, float cy, int w, int h, float ratio, Color fillCol, int depth)
        {
            w = MakeEven(Math.Max(20, w));
            h = MakeEven(Math.Max(6, h));
            int r = h / 2;
            float cx = leftX + w * 0.5f;
            UiKit.RoundSolid(parent, "BarBg", new Vector3(cx, cy, 0f), w, h, r, new Color(0.015f, 0.050f, 0.068f, 0.92f), depth);
            float clamped = Mathf.Clamp01(ratio);
            int fw = MakeEven(Mathf.RoundToInt(w * clamped));
            if (fw >= 6)
                UiKit.RoundSolid(parent, "BarFill", new Vector3(leftX + fw * 0.5f, cy, 0f), fw, h, r, fillCol, depth + 1);
            UiKit.RoundFrame(parent, "BarBd", new Vector3(cx, cy, 0f), w, h, r, 1, new Color(0.14f, 0.44f, 0.50f, 0.55f), depth + 2);
        }

        public static void DrawAvatar(Transform parent, float cx, float cy, int size, string qhead, string fallbackChar, Color rimCol, int depth)
        {
            size = MakeEven(size);
            int r = Math.Min(12, size / 5);
            GameObject box = Ngui.Node("Avatar", parent, new Vector3(cx, cy, 0f));
            UiKit.RoundSolid(box.transform, "Pedestal", Vector3.zero, size, size, r, new Color(0.016f, 0.044f, 0.060f, 0.94f), depth);

            bool isHalfBody;
            Texture2D tex = CodexData.LoadPortrait(qhead, out isHalfBody);
            if (tex != null)
            {
                GameObject img = Ngui.Node("Img", box.transform, Vector3.zero);
                object wt = Ngui.Texture(img, tex, size - 4, size - 4, depth + 1);
                if (wt != null)
                {
                    // BigHead (280x330) 精准取面部 280x280 正方；MapHead (600x600) 取上半身肖像居中
                    Ngui.Set(wt, "mRect", isHalfBody
                        ? new Rect(0.16f, 0.34f, 0.68f, 0.64f)
                        : new Rect(0.00f, 0.12f, 1.00f, 0.85f));
                    Ngui.MarkChanged(wt);
                }
            }
            else
            {
                UiKit.Circle(Ngui.Node("Seal", box.transform, Vector3.zero),
                    new Color(rimCol.r * 0.25f, rimCol.g * 0.25f, rimCol.b * 0.25f, 0.85f), size - 10, depth + 1);
                string ch = string.IsNullOrEmpty(fallbackChar) ? "侠" : fallbackChar.Substring(0, 1);
                object l = Ngui.Label(Ngui.Node("Ch", box.transform, Vector3.zero),
                    UiFont, ch, Math.Max(18, size / 2 - 2), Gold, depth + 2, "Center", "Center", false, 0);
                UiKit.Shadow(l);
            }
            UiKit.RoundFrame(box.transform, "Rim", Vector3.zero, size, size, r, 2, rimCol, depth + 3);
        }

        // 游戏原生道具/内功/招式图标绘制（Game.g_Item / g_NeigongBundle / g_AbilityBook）
        public static void DrawGameIcon(Transform parent, float cx, float cy, int size, string kind, string iconName, string fallbackChar, Color rimCol, int depth)
        {
            size = MakeEven(size);
            int r = Math.Min(12, size / 5);
            GameObject box = Ngui.Node("Icon_" + kind, parent, new Vector3(cx, cy, 0f));
            // 原版招式/内功贴图为纯白透明线描（原版 UIStatus 设为黑色落于宣纸）；道具贴图为彩色神兵，配深墨青玉底托
            bool isInkScroll = (kind == "routine" || kind == "neigong");
            Color pedCol = isInkScroll ? new Color(0.88f, 0.83f, 0.72f, 0.96f) : new Color(0.015f, 0.044f, 0.060f, 0.94f);
            UiKit.RoundSolid(box.transform, "Pedestal", Vector3.zero, size, size, r, pedCol, depth);

            Texture2D tex = CodexData.LoadGameIcon(kind, iconName);
            if (tex != null)
            {
                GameObject img = Ngui.Node("Img", box.transform, Vector3.zero);
                int maxSpan = size - 6;
                int tw = maxSpan, th = maxSpan;
                if (tex.width > 0 && tex.height > 0 && tex.width != tex.height)
                {
                    float asp = (float)tex.width / tex.height;
                    if (asp > 1f) th = Math.Max(12, Mathf.RoundToInt(maxSpan / asp));
                    else tw = Math.Max(12, Mathf.RoundToInt(maxSpan * asp));
                }
                object wt = Ngui.Texture(img, tex, tw, th, depth + 1);
                if (isInkScroll && wt != null)
                    Ngui.SetColor(wt, new Color(0.14f, 0.10f, 0.07f, 1f));
            }
            else
            {
                UiKit.Circle(Ngui.Node("Seal", box.transform, Vector3.zero),
                    new Color(rimCol.r * 0.25f, rimCol.g * 0.25f, rimCol.b * 0.25f, 0.85f), size - 10, depth + 1);
                string ch = string.IsNullOrEmpty(fallbackChar) ? "器" : fallbackChar.Substring(0, 1);
                object l = Ngui.Label(Ngui.Node("Ch", box.transform, Vector3.zero),
                    UiFont, ch, Math.Max(16, size / 2 - 2), Gold, depth + 2, "Center", "Center", false, 0);
                UiKit.Shadow(l);
            }
            UiKit.RoundFrame(box.transform, "Rim", Vector3.zero, size, size, r, 2, rimCol, depth + 3);
        }

        // 游戏原生 BattleUIAtlas 精灵绘制（战斗状态 c00001..c00027 / 门派徽章 130001..130030）
        public static void DrawBattleSprite(Transform parent, float cx, float cy, int size, string spriteName, string fallbackChar, Color rimCol, int depth)
        {
            size = MakeEven(size);
            int r = Math.Min(10, size / 5);
            GameObject box = Ngui.Node("Sp_" + spriteName, parent, new Vector3(cx, cy, 0f));
            UiKit.RoundSolid(box.transform, "Pedestal", Vector3.zero, size, size, r, new Color(0.016f, 0.046f, 0.062f, 0.94f), depth);

            if (CodexData.HasBattleSprite(spriteName))
            {
                object atlas = CodexData.BattleUIAtlas();
                GameObject sp = Ngui.Node("Spr", box.transform, Vector3.zero);
                Ngui.Sprite(sp, atlas, spriteName, size - 6, size - 6, depth + 1);
            }
            else
            {
                string ch = string.IsNullOrEmpty(fallbackChar) ? "状" : fallbackChar.Substring(0, 1);
                Ngui.Label(Ngui.Node("Ch", box.transform, Vector3.zero),
                    UiFont, ch, Math.Max(16, size / 2 - 2), rimCol, depth + 2, "Center", "Center", false, 0);
            }
            UiKit.RoundFrame(box.transform, "Rim", Vector3.zero, size, size, r, 1, rimCol, depth + 3);
        }

        // 游戏原生结局图 / 成就图绘制（Game.g_Achievement -> 2dtexture/gameui/achievement/<AchiID>，自动按原图比例居中裁切零拉伸）
        public static void DrawEndingArt(Transform parent, float cx, float cy, int w, int h, string achiImage, string fallbackChar, Color rimCol, int depth, bool dimmed)
        {
            w = MakeEven(w); h = MakeEven(h);
            int r = 9;
            GameObject box = Ngui.Node("EndArt_" + (achiImage ?? ""), parent, new Vector3(cx, cy, 0f));
            UiKit.RoundSolid(box.transform, "Pedestal", Vector3.zero, w, h, r, new Color(0.015f, 0.042f, 0.058f, 0.95f), depth);

            Texture2D tex = CodexData.LoadGameIcon("achi", achiImage);
            if (tex != null)
            {
                GameObject img = Ngui.Node("Img", box.transform, Vector3.zero);
                int iw = w - 4, ih = h - 4;
                object wt = Ngui.Texture(img, tex, iw, ih, depth + 1);
                if (wt != null)
                {
                    float texAspect = tex.height > 0 ? ((float)tex.width / tex.height) : 1.6f;
                    float boxAspect = ih > 0 ? ((float)iw / ih) : 1.6f;
                    Rect uv = new Rect(0f, 0f, 1f, 1f);
                    if (texAspect > boxAspect * 1.02f)
                    {
                        float frac = boxAspect / texAspect;
                        uv = new Rect((1f - frac) * 0.5f, 0f, frac, 1f);
                    }
                    else if (texAspect < boxAspect * 0.98f)
                    {
                        float frac = texAspect / boxAspect;
                        // 立轴结局图偏上裁切（0.68），始终保留人物面部与主景构图
                        uv = new Rect(0f, (1f - frac) * 0.68f, 1f, frac);
                    }
                    Ngui.Set(wt, "mRect", uv);
                    if (dimmed) Ngui.SetColor(wt, new Color(0.62f, 0.68f, 0.72f, 0.92f));
                    Ngui.MarkChanged(wt);
                }
            }
            else
            {
                string ch = string.IsNullOrEmpty(fallbackChar) ? "终" : fallbackChar.Substring(0, 1);
                object l = Ngui.Label(Ngui.Node("Ch", box.transform, Vector3.zero),
                    UiFont, ch, 22, Gold, depth + 2, "Center", "Center", false, 0);
                UiKit.Shadow(l);
            }
            UiKit.RoundFrame(box.transform, "Rim", Vector3.zero, w, h, r, 2, rimCol, depth + 3);
        }

        // 统一按前缀分发图标绘制（routine:/neigong:/item:/sprite:/avatar:/achi:）
        public static void DrawTypedIcon(Transform parent, float cx, float cy, int size, string spec, string fallbackChar, Color rimCol, int depth)
        {
            if (string.IsNullOrEmpty(spec))
            {
                DrawAvatar(parent, cx, cy, size, "", fallbackChar, rimCol, depth);
                return;
            }
            int col = spec.IndexOf(':');
            if (col <= 0)
            {
                DrawAvatar(parent, cx, cy, size, spec, fallbackChar, rimCol, depth);
                return;
            }
            string kind = spec.Substring(0, col);
            string val = spec.Substring(col + 1);
            if (kind == "routine" || kind == "neigong" || kind == "item" || kind == "book")
                DrawGameIcon(parent, cx, cy, size, kind, val, fallbackChar, rimCol, depth);
            else if (kind == "sprite")
                DrawBattleSprite(parent, cx, cy, size, val, fallbackChar, rimCol, depth);
            else if (kind == "achi")
                DrawEndingArt(parent, cx, cy, size, size, val, fallbackChar, rimCol, depth, false);
            else
                DrawAvatar(parent, cx, cy, size, val, fallbackChar, rimCol, depth);
        }

        // 技艺书展卷台大幅插画绘制（自动按贴图原生宽高比等比缩放，零拉伸；宣纸秘籍自动墨描染色）
        public static void DrawBookIllustration(Transform parent, float cx, float cy, int boxW, int boxH, string spec, string fallbackChar, Color rimCol, int depth, bool dimmed)
        {
            boxW = MakeEven(boxW); boxH = MakeEven(boxH);
            string kind = "book", val = spec ?? "";
            int col = val.IndexOf(':');
            if (col > 0) { kind = val.Substring(0, col); val = val.Substring(col + 1); }

            bool isInkScroll = (kind == "routine" || kind == "neigong");
            GameObject box = Ngui.Node("BookIllust", parent, new Vector3(cx, cy, 0f));
            Color pedCol = isInkScroll ? new Color(0.88f, 0.83f, 0.72f, 0.96f) : new Color(0.018f, 0.048f, 0.064f, 0.96f);
            UiKit.RoundSolid(box.transform, "Ped", Vector3.zero, boxW, boxH, 12, pedCol, depth);

            if (kind == "sprite")
            {
                if (CodexData.HasBattleSprite(val))
                {
                    object atlas = CodexData.BattleUIAtlas();
                    int spSz = MakeEven(Math.Min(boxW, boxH) - 22);
                    Ngui.Sprite(Ngui.Node("Spr", box.transform, Vector3.zero), atlas, val, spSz, spSz, depth + 1);
                }
                else
                {
                    string ch = string.IsNullOrEmpty(fallbackChar) ? "艺" : fallbackChar.Substring(0, 1);
                    object l = Ngui.Label(Ngui.Node("Ch", box.transform, Vector3.zero),
                        UiFont, ch, 40, Gold, depth + 2, "Center", "Center", false, 0);
                    UiKit.Shadow(l);
                }
            }
            else
            {
                Texture2D tex = CodexData.LoadGameIcon(kind, val);
                if (tex != null)
                {
                    int maxW = boxW - 14, maxH = boxH - 14;
                    int tw = maxW, th = maxH;
                    if (tex.width > 0 && tex.height > 0)
                    {
                        float asp = (float)tex.width / tex.height;
                        float boxAsp = (float)maxW / Math.Max(1, maxH);
                        if (asp > boxAsp) th = Math.Max(20, Mathf.RoundToInt(maxW / asp));
                        else tw = Math.Max(20, Mathf.RoundToInt(maxH * asp));
                    }
                    object wt = Ngui.Texture(Ngui.Node("Img", box.transform, Vector3.zero), tex, tw, th, depth + 1);
                    if (wt != null)
                    {
                        if (isInkScroll) Ngui.SetColor(wt, new Color(0.14f, 0.10f, 0.07f, dimmed ? 0.68f : 1f));
                        else if (dimmed) Ngui.SetColor(wt, new Color(0.76f, 0.80f, 0.84f, 0.94f));
                    }
                }
                else
                {
                    string ch = string.IsNullOrEmpty(fallbackChar) ? "艺" : fallbackChar.Substring(0, 1);
                    object l = Ngui.Label(Ngui.Node("Ch", box.transform, Vector3.zero),
                        UiFont, ch, 40, Gold, depth + 2, "Center", "Center", false, 0);
                    UiKit.Shadow(l);
                }
            }
            UiKit.RoundFrame(box.transform, "Rim", Vector3.zero, boxW, boxH, 12, 2, rimCol, depth + 3);
        }

        public static void DrawActionLink(Transform parent, float rightX, float cy, string label, string uri, int depth)
        {
            if (string.IsNullOrEmpty(label) || string.IsNullOrEmpty(uri)) return;
            int w = MakeEven(Mathf.Max(104, Mathf.RoundToInt(EstimateTextWidth(label, 16)) + 26));
            GameObject btn = Ngui.Node("LinkBtn", parent, new Vector3(rightX - w * 0.5f, cy, 0f));
            Color bgN = new Color(0.06f, 0.20f, 0.24f, 0.90f);
            Color bgH = new Color(0.12f, 0.36f, 0.42f, 0.98f);
            RoundRef bgR = UiKit.RoundSolid(btn.transform, "Bg", Vector3.zero, w, 30, 14, bgN, depth);
            RoundRef bdR = UiKit.RoundFrame(btn.transform, "Bd", Vector3.zero, w, 30, 14, 1, TealBright, depth + 1);
            Ngui.Label(Ngui.Node("Lbl", btn.transform, Vector3.zero),
                UiFont, label, 16, Gold, depth + 2, "Center", "Center", false, 0);
            Ngui.Box(btn, w, 30, Style.Trigger);
            UiKit.AddRoundHover(btn, bgR, bgN, bgH, bdR, TealBright, Gold);
            WireMainScroll(btn);
            string captured = uri;
            Ngui.Click(btn, delegate { Navigate(captured, true); });
        }

        public static void RenderSubCategoryBar(string headerLabel, string[] labels, string[] values, string activeVal, Action<string> onSelect)
        {
            if (labels == null || values == null || labels.Length == 0) return;
            EnqueueRender(delegate
            {
                int cw = WorkW - 56;
                int innerW = cw - 32;
                const int chipH = 30;
                const int gapX = 8;
                const int gapY = 8;
                int headerTagW = MakeEven(Mathf.Max(78, Mathf.RoundToInt(EstimateTextWidth(headerLabel, 16)) + 10));

                int[] chipWs = new int[labels.Length];
                int[] chipRow = new int[labels.Length];
                float[] chipRelX = new float[labels.Length];

                int row = 0;
                float x = headerTagW;
                for (int i = 0; i < labels.Length; i++)
                {
                    int wChip = MakeEven(Mathf.Max(70, Mathf.RoundToInt(EstimateTextWidth(labels[i], 16)) + 24));
                    if (x + wChip > innerW && x > 0f)
                    {
                        row++;
                        x = 0f;
                    }
                    chipWs[i] = wChip;
                    chipRow[i] = row;
                    chipRelX[i] = x + wChip * 0.5f;
                    x += wChip + gapX;
                }

                int rowCount = row + 1;
                int h = MakeEven(rowCount * chipH + (rowCount - 1) * gapY + 20);
                float cy = AllocCursorY(h, 10f);

                GameObject bar = Ngui.Node("SubCatBar", MainContentParent, new Vector3(-8f, cy, 0f));
                UiKit.RoundSolid(bar.transform, "Bg", Vector3.zero, cw, h, 10, new Color(0.024f, 0.068f, 0.088f, 0.90f), 2);
                UiKit.RoundFrame(bar.transform, "Bd", Vector3.zero, cw, h, 10, 1, new Color(0.14f, 0.44f, 0.50f, 0.65f), 3);

                float leftEdge = -innerW * 0.5f;
                float topRowY = h * 0.5f - 10f - chipH * 0.5f;

                object hdrLbl = Ngui.Label(Ngui.Node("HdrLbl", bar.transform, new Vector3(leftEdge, topRowY, 0f)),
                    UiFont, headerLabel, 16, Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(hdrLbl, "mEncoding", false);

                for (int i = 0; i < labels.Length; i++)
                {
                    string v = values[i];
                    bool act = string.Equals(activeVal ?? "", v ?? "", StringComparison.Ordinal);
                    int wChip = chipWs[i];
                    float cx = leftEdge + chipRelX[i];
                    float ry = topRowY - chipRow[i] * (chipH + gapY);

                    GameObject chip = Ngui.Node("SubChip_" + i, bar.transform, new Vector3(cx, ry, 0f));
                    Color bgN = act ? new Color(0.12f, 0.36f, 0.40f, 0.96f) : new Color(0.032f, 0.090f, 0.118f, 0.86f);
                    Color bgH = act ? bgN : new Color(0.075f, 0.22f, 0.27f, 0.94f);
                    Color bdN = act ? Gold : new Color(0.15f, 0.46f, 0.54f, 0.65f);
                    RoundRef bgR = UiKit.RoundSolid(chip.transform, "Bg", Vector3.zero, wChip, chipH, 15, bgN, 6);
                    RoundRef bdR = UiKit.RoundFrame(chip.transform, "Bd", Vector3.zero, wChip, chipH, 15, 1, bdN, 7);
                    object cl = Ngui.Label(Ngui.Node("Lbl", chip.transform, Vector3.zero),
                        UiFont, labels[i], 16, act ? Gold : MistText, 8, "Center", "Center", false, 0);
                    Ngui.Set(cl, "mEncoding", false);
                    Ngui.Box(chip, wChip, chipH, Style.Trigger);
                    UiKit.AddRoundHover(chip, bgR, bgN, bgH, bdR, bdN, Gold);
                    WireMainScroll(chip);
                    string capV = v;
                    Ngui.Click(chip, delegate { if (onSelect != null) onSelect(capV); });
                }

                Ngui.Box(bar, cw, h, Style.Trigger);
                WireMainScroll(bar);
            });
        }

        public static void RenderSubGroupHeader(string key, string titleText, string quickBtnLabel, Action onQuickClick)
        {
            EnqueueRender(delegate
            {
                int cw = WorkW - 56;
                const int h = 34;
                float cy = AllocCursorY(h, 6f);
                GameObject row = Ngui.Node("SubHdr_" + key, MainContentParent, new Vector3(-8f, cy, 0f));

                UiKit.RoundSolid(row.transform, "Dot", new Vector3(-cw * 0.5f + 8f, 0f, 0f), 6, 20, 3, Gold, 4);
                object tl = Ngui.Label(Ngui.Node("T", row.transform, new Vector3(-cw * 0.5f + 22f, 0f, 0f)),
                    UiFont, titleText, 19, Gold, 5, "Left", "Left", false, 0);
                Ngui.Set(tl, "mEncoding", false);

                if (!string.IsNullOrEmpty(quickBtnLabel) && onQuickClick != null)
                {
                    int qw = MakeEven(Mathf.Max(92, Mathf.RoundToInt(EstimateTextWidth(quickBtnLabel, 15)) + 22));
                    GameObject qBtn = Ngui.Node("Only_" + key, row.transform, new Vector3(cw * 0.5f - 10f - qw * 0.5f, 0f, 0f));
                    Color bgN = new Color(0.045f, 0.145f, 0.175f, 0.88f);
                    Color bgH = new Color(0.095f, 0.28f, 0.33f, 0.96f);
                    RoundRef bgR = UiKit.RoundSolid(qBtn.transform, "Bg", Vector3.zero, qw, 26, 13, bgN, 6);
                    RoundRef bdR = UiKit.RoundFrame(qBtn.transform, "Bd", Vector3.zero, qw, 26, 13, 1, TealBright, 7);
                    object ql = Ngui.Label(Ngui.Node("Lbl", qBtn.transform, Vector3.zero),
                        UiFont, quickBtnLabel, 15, Ivory, 8, "Center", "Center", false, 0);
                    Ngui.Set(ql, "mEncoding", false);
                    Ngui.Box(qBtn, qw, 26, Style.Trigger);
                    UiKit.AddRoundHover(qBtn, bgR, bgN, bgH, bdR, TealBright, Gold);
                    WireMainScroll(qBtn);
                    Action capAct = onQuickClick;
                    Ngui.Click(qBtn, delegate { capAct(); });
                }
            });
        }

        public static void GetStateColors(CondState st, out Color bg, out Color bd, out Color tx)
        {
            switch (st)
            {
                case CondState.Done: bg = DoneBg; bd = DoneBd; tx = DoneTx; break;
                case CondState.Failed: bg = FailBg; bd = FailBd; tx = FailTx; break;
                case CondState.Locked: bg = LockBg; bd = LockBd; tx = LockTx; break;
                default: bg = ProgBg; bd = ProgBd; tx = ProgTx; break;
            }
        }

        public static void FitSingleLine(object lbl, int maxW, int maxH)
        {
            if (lbl == null) return;
            Ngui.Set(lbl, "mWidth", maxW);
            Ngui.Set(lbl, "mHeight", maxH);
            Ngui.Set(lbl, "mMaxLineCount", 1);
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ov = lt.GetNestedType("Overflow");
                if (ov != null)
                {
                    try { Ngui.Set(lbl, "mOverflow", Enum.Parse(ov, "ShrinkContent")); }
                    catch { }
                }
            }
            Ngui.MarkChanged(lbl);
        }

        public static float EstimateTextWidth(string s, int fontSize)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch <= 0x7F) w += fontSize * 0.56f;
                else w += fontSize * 1.02f;
            }
            return w;
        }

        public static int EstimateWrappedLines(string s, int maxWidth, int fontSize)
        {
            if (string.IsNullOrEmpty(s) || maxWidth <= 20) return 1;
            float effW = Math.Max(20f, maxWidth * 0.88f);
            int total = 0;
            int segStart = 0;
            for (int i = 0; i <= s.Length; i++)
            {
                if (i == s.Length || s[i] == '\n')
                {
                    if (i == segStart)
                    {
                        if (i < s.Length) total += 1;
                    }
                    else
                    {
                        string seg = s.Substring(segStart, i - segStart);
                        float w = EstimateTextWidth(seg, fontSize);
                        total += Math.Max(1, (int)Math.Ceiling(w / effW));
                    }
                    segStart = i + 1;
                }
            }
            return Math.Max(1, total);
        }

        public static int MakeEven(int v)
        {
            return (v & 1) != 0 ? v + 1 : v;
        }
    }
}
