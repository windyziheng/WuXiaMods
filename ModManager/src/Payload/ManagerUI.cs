// ManagerUI.cs - 游戏内 Mod 管理器界面（水墨原生风格 v6）。
//
// 核心设计：
//   * 顶部标题带与左右分栏清清爽爽：横线置于标题与工具按钮正下方，绝不穿字压钮；中缝细青竖线分区
//   * 左列：Mod 计数 + [导入数据][按优先级排序] + 列头 + 整行悬停/选中卡片 + 代码/数据分组 + 独立徽章 + 可视滚动条
//   * 右列：[动态配置 / 运行日志] 双 Tab + 半透明深墨概览卡片（TopLeft 防撞简介 + 宽优先级槽 + 上下文操作钮）
//   * 配置区：子选项 └ 树状缩进与引导线、原生 UISettingAtlas 复选框与可点击/拖拽蓝玉滑条、枚举 ◀▶ 双向切、
//     颜色实时色块预览、脏值感知重置、原地刷新零回顶 + 可视滚动条
//   * 日志区：20 行分块渲染彻底规避 Unity 65k 顶点上限空白 Bug，打开自动滚至最新日志 + 刷新/顶/底按钮
//   * 底栏：单行状态色反馈 + 精简快捷提示 + 原生 UISettingAtlas 悬停发光「確定」按钮
//   * 完整保留多分辨率自适应、WindowScale letterbox 兼容、大地图世界暂停与 ESC 契约、系统菜单木牌滑入。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class ManagerUI
    {
        public static bool IsOpen;
        public static GameObject PanelRoot { get { return root; } }
        internal static WidgetStyle SharedButtonStyle() { return style; }

        // 可见设计空间（按 UI 相机实际 pixelRect 实测，兼容非 16:9 与 WindowScale letterbox）
        static float Wd = 1920f, Hd = 1080f;
        static float F = 1f, Hv = 1f, K = 1f;
        static float Half = 960f, ClipW = 920f;
        static float LX = -480f, RX = 480f;
        static float RowStepL = 62f, RowStepR = 58f;
        static float LeftCY = -26f, LeftH = 768f;
        static float RightCY = -97f, RightH = 626f;
        static float builtW, builtH;
        static float Y(float v) { return v * Hv; }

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
            if (Wd < 800f) Wd = 800f;
            if (Hd < 600f) Hd = 600f;
            Half = Wd / 2f;
            ClipW = Half - 40f;
            F = Wd / 1920f;
            Hv = Hd / 1080f;
            K = ClipW / 920f;
            LX = -Half / 2f; RX = Half / 2f;
            RowStepL = 62f * Hv; RowStepR = 58f * Hv;
            LeftH = 768f * Hv; LeftCY = -26f * Hv;
            RightH = 626f * Hv; RightCY = -97f * Hv;
        }

        // REPL 探针：表单打开契约状态 + 世界时钟
        public static string WorldInfo()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("cformOpen=").Append(CFormOpen());
            System.Collections.IList names = FormNames();
            sb.Append(" forms=[");
            if (names != null) foreach (object n in names) sb.Append(n).Append(',');
            sb.Append(']');
            try
            {
                GameObject go = GameObject.FindGameObjectWithTag("WorldTime");
                if (go == null) { sb.Append(" noWorldTimeTag"); return sb.ToString(); }
                sb.Append(" go=").Append(go.name);
                Component tt = go.GetComponent(Ngui.T("TOD_Time"));
                if (tt != null) sb.Append(" todTimeEnabled=").Append(((Behaviour)tt).enabled);
                Component sky = go.GetComponent(Ngui.T("TOD_Sky"));
                if (sky != null)
                {
                    object cycle = Ngui.Get(sky, "Cycle");
                    if (cycle != null) sb.Append(" hour=").Append(Ngui.Get(cycle, "Hour"));
                }
            }
            catch (Exception e) { sb.Append(" err=").Append(e.Message); }
            return sb.ToString();
        }

        public static string UiInfo()
        {
            GameObject r = GameObject.Find("UI Root");
            if (r != null) MeasureDesignSpace(r);
            return "screen=" + Screen.width + "x" + Screen.height +
                   " design=" + Wd.ToString("F0") + "x" + Hd.ToString("F0") +
                   " F=" + F.ToString("F2") + " Hv=" + Hv.ToString("F2") + " K=" + K.ToString("F2");
        }

        static bool built;
        static GameObject root;
        static int DepthBase = 100;
        static WidgetStyle style;
        static object uiFont;
        static Texture2D bgTex, checkTex, greenTex;
        static int uiLayer;

        static string selected;
        static bool logView;
        static string feedback = "就绪";
        static float nextRefresh;
        static int lastModCount = -1;
        static bool lastGroupActive;

        static GameObject leftContent, rightContent;
        static float leftMaxY, rightMaxY;
        static ScrollBarRef leftScrollBar, rightScrollBar;

        // 调色板
        static readonly Color Teal = UiKit.Teal;
        static readonly Color TealBright = UiKit.TealBright;
        static readonly Color Blue = UiKit.Blue;
        static readonly Color Gold = UiKit.Gold;
        static readonly Color Ink = UiKit.Ink;
        static readonly Color RowEven = new Color(0.02f, 0.05f, 0.07f, 0.24f);
        static readonly Color RowOdd = new Color(0.0f, 0.0f, 0.0f, 0.0f);
        static readonly Color RowHover = new Color(0.10f, 0.30f, 0.35f, 0.34f);
        static readonly Color RowSelected = new Color(0.12f, 0.36f, 0.40f, 0.50f);
        static readonly Color DimBorder = new Color(0.24f, 0.28f, 0.28f, 0.55f);
        static readonly Color DimText = new Color(0.50f, 0.54f, 0.52f, 0.80f);
        static readonly Color DangerBorder = new Color(0.68f, 0.26f, 0.24f, 0.90f);
        static readonly Color DangerText = new Color(0.98f, 0.72f, 0.70f, 1f);
        static readonly Color StateOn = new Color(0.45f, 0.92f, 0.52f, 1f);
        static readonly Color StateOff = new Color(0.60f, 0.62f, 0.60f, 1f);

        sealed class ModRow
        {
            public string Folder;
            public bool IsCore;
            public GameObject Node;
            public RoundRef BgRef;
            public GameObject SelAccent;
            public Color BaseBg;
            public bool Hovered;
            public object Name, Status, Prio;
            public GameObject Check;
        }

        sealed class CfgRow
        {
            public string Key;
            public ConfigField Field;
            public GameObject Node;
            public object ValueLabel;
            public RoundRef KeyFrameRef;
            public GameObject Check;
            public object Input;
            public UiKit.SliderRef Slider;
            public RoundRef SwatchRef;
            public GameObject DirtyDot;
            public GameObject ResetBtn;
            public RoundRef ResetFrameRef;
            public object ResetLabel;
            public bool WasSelected;
        }

        sealed class DataInfoRow
        {
            public GameObject Node;
            public object ValLabel;
        }

        // 已构建的代码 Mod 配置页缓存（按内存/32位VAS余量自适应 LRU 限额）
        sealed class CachedCfgPage
        {
            public string Folder;
            public GameObject PageRoot;
            public List<CfgRow> Rows = new List<CfgRow>();
            public float ContentHeight;
            public long SchemaStamp;
            public long LastAccessTick;
        }

        // 右侧异步分帧构建任务（支持 14ms 时间片、空页面+Loading 衔接、切页立即作废旧任务）
        sealed class DetailBuildJob
        {
            public int Seq;
            public ModRecord Record;
            public bool IsLog;
            public bool IsData;
            public bool PreserveScroll;
            public float SavedScrollY;
            public bool SkipFirstFrame;
            public bool Initialized;
            public GameObject PageRoot;
            public List<CfgRow> Rows;
            public List<string> Keys;
            public List<ConfigField> Schema;
            public Dictionary<string, string> Kv;
            public long SchemaStamp;
            public int NextRowIdx;
            public float CompatH;
            public Transform RowsHost;
            public Stopwatch WallTimer;
        }

        // 充裕档空闲微预热任务（每帧 <=6ms 隐藏态悄悄构建未缓存页，玩家一操作立即让路）
        sealed class PrewarmJob
        {
            public ModRecord Record;
            public GameObject PageRoot;
            public List<CfgRow> Rows;
            public List<string> Keys;
            public List<ConfigField> Schema;
            public Dictionary<string, string> Kv;
            public long SchemaStamp;
            public int NextRowIdx;
            public float CompatH;
            public Transform RowsHost;
        }

        // 重型数据 Mod 操作（先亮空页面/遮罩 Loading，下帧再执行重建与热重载，防双点卡死体感）
        sealed class DataOpJob
        {
            public string Message;
            public bool SkipFirstFrame;
            public Action Execute;
        }

        // 常驻复用的水墨青玉 Loading 占位层
        sealed class LoadingView
        {
            public GameObject Root;
            public GameObject Blocker;
            public Transform SpinnerTr;
            public object TextLabel;
            public bool Active;
        }

        static readonly List<ModRow> modRows = new List<ModRow>();
        static readonly List<CfgRow> cfgRows = new List<CfgRow>();
        static readonly List<GameObject> modNodes = new List<GameObject>();
        static readonly List<GameObject> detailNodes = new List<GameObject>();
        static readonly List<object> logChunks = new List<object>();
        static readonly List<DataInfoRow> dataInfoRows = new List<DataInfoRow>();

        static readonly Dictionary<string, CachedCfgPage> pageCache =
            new Dictionary<string, CachedCfgPage>(StringComparer.OrdinalIgnoreCase);
        static long cacheClock;
        static int cacheHits, cacheMisses;
        static GameObject activeDetailRoot;
        static bool activeDetailIsCached;
        static bool prewarmAllDone;
        static float nextPrewarmTick;
        static bool pendingInitialLoad;
        static bool initialLoadSkipFrame;
        static int detailJobSeq;
        static DetailBuildJob detailJob;
        static PrewarmJob prewarmJob;
        static DataOpJob dataOpJob;
        static LoadingView leftLoading, rightLoading;
        static bool demoLoadingActive;
        static long lastExternalStamp = -1L;
        static long lastSelectedCfgStamp = -1L;
        static int lastHotkeyRev = -1;
        static float lastOpenMs, lastDetailMs;
        static Stopwatch openTimer;

        static object feedbackDot, feedbackLabel, leftCountLabel, footerHintLabel;
        static object selNameLabel, descLabel, authorLabel, prioValLabel, prioLockedLabel;
        static GameObject prioMinusObj, prioPlusObj, prioValObj, prioLockedObj;
        static object tabCfgLabel, tabLogLabel;
        static GameObject tabCfgBar, tabLogBar, btnLogObj, logToolsObj, btnHotkeysObj;
        static GameObject btnReloadObj, btnLoadObj, btnManifestObj, btnUninstallObj;
        static object btnManifestLabel;
        static GameObject confirmUninstallModal;
        static GameObject btnUpdateObj, confirmCompatModal;
        static object btnUpdateLbl;
        static bool silentUpdateChecked;
        static GameObject entryBtn;
        static Component entryTween;
        static bool pendingEscClose;
        static GameObject logoClone;
        static bool logosDone;

        // ---------------------------------------------------------------- form-open 契约
        const string FormName = "cFormModManager";

        static System.Collections.IList FormNames()
        {
            Type ps = Util.Find("PlayerStatus");
            if (ps == null) return null;
            FieldInfo inf = ps.GetField("m_Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            object inst = inf != null ? inf.GetValue(null) : null;
            if (inst == null) return null;
            FieldInfo lf = inst.GetType().GetField("m_strcFormName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return lf != null ? lf.GetValue(inst) as System.Collections.IList : null;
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
            System.Collections.IList names = FormNames();
            if (names == null) return;
            if (add) { if (!names.Contains(FormName)) names.Add(FormName); }
            else names.Remove(FormName);
        }

        static bool CFormOpen()
        {
            Type gg = Util.Find("GameGlobal");
            if (gg == null) return false;
            FieldInfo f = gg.GetField("m_bCFormOpen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            object v = f != null ? f.GetValue(null) : null;
            return v is bool && (bool)v;
        }

        // ---------------------------------------------------------------- 生命周期

        public static void Tick()
        {
            try
            {
                if (!HotkeyClient.IsUIOpen() && HotkeyClient.IsDown("modmanager.toggle")) Toggle();
            }
            catch { }

            EnsureEntry();
            SyncEntryTween();
            StartupBannerUI.Tick();
            UpdateUI.TickBackground();
            if (!silentUpdateChecked && Time.realtimeSinceStartup >= 3.0f)
            {
                silentUpdateChecked = true;
                try
                {
                    if (UpdateCore.ShouldAutoCheck(ModRegistry.ModsDir, ManagerConfig.UpdateCheckMode, DateTime.UtcNow))
                        UpdateUI.TriggerCheck(true);
                }
                catch { }
            }

            if (built && root != null)
            {
                Transform urTr = Util.UiRootTransform();
                GameObject ur = urTr != null ? urTr.gameObject : null;
                if (ur != null) MeasureDesignSpace(ur);
                if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f)
                {
                    bool wasOpen = IsOpen;
                    TeardownPanelAll();
                    Log.Line("design space changed to " + Wd.ToString("F0") + "x" + Hd.ToString("F0") + "; rebuilding panel");
                    if (wasOpen) Open();
                }
            }
            if (!IsOpen) return;

            try
            {
                if (!HotkeyClient.IsUIOpen() && !HotkeyClient.IsCapturing() && HotkeyClient.RawKeyDown(KeyCode.Escape))
                {
                    if (confirmCompatModal != null) CloseConfirmCompatModal();
                    else if (confirmUninstallModal != null) CloseConfirmUninstallModal();
                    else if (UpdateUI.IsOpen) UpdateUI.HandleEscape();
                    else if (FeedbackUI.IsOpen) FeedbackUI.HandleEscape();
                    else if (importDialog != null) CloseImportDialog();
                    else if (dataOpJob == null) pendingEscClose = true;
                }
            }
            catch { }
            if (pendingEscClose)
            {
                pendingEscClose = false;
                Close();
                return;
            }
            if (!CFormOpen()) SetCFormOpen(true);
            System.Collections.IList hn = FormNames();
            if (hn != null && !hn.Contains(FormName)) hn.Add(FormName);
            if (!built || root == null)
            {
                TryBuildShell();
                return;
            }

            // 1. 平滑旋转 Loading 青玉圆环（无视游戏暂停/时停）
            TickLoadingSpinners();
            if (FeedbackUI.IsOpen) FeedbackUI.Tick();

            // 2. 执行排队的重型数据 Mod 操作（首帧已亮 Loading 遮罩，次帧执行）
            if (dataOpJob != null)
            {
                if (dataOpJob.SkipFirstFrame)
                {
                    dataOpJob.SkipFirstFrame = false;
                }
                else
                {
                    DataOpJob job = dataOpJob;
                    dataOpJob = null;
                    try { if (job.Execute != null) job.Execute(); }
                    catch (Exception e) { Errors.Record("mgr dataop", e); feedback = "操作异常：" + e.Message; }
                    SetLoading(rightLoading, false, null, false);
                    ClearPageCache();
                    RebuildModList(true);
                    RequestDetail(true, false);
                    UpdateFeedbackUi();
                }
                return;
            }

            // 3. 首次冷开 F9：Frame 0 已呈现干净空壳 + Loading，Frame 1 构建左侧列表与首屏详情
            if (pendingInitialLoad)
            {
                if (initialLoadSkipFrame)
                {
                    initialLoadSkipFrame = false;
                    return;
                }
                pendingInitialLoad = false;
                RebuildModList(false);
                SetLoading(leftLoading, false, null, false);
                RequestDetail(false, true);
                return;
            }

            // 4. 右侧详情分帧构建（14ms 时间片，全部完成且 ProcessText 排版后再原子亮出）
            if (detailJob != null)
            {
                TickDetailJob(false);
                return;
            }

            if (importDialog != null || FeedbackUI.IsOpen || UpdateUI.IsOpen)
            {
                if (importDialog != null)
                {
                    string pr = FolderPicker.Consume();
                    if (pr != null)
                    {
                        if (pr.Length > 0 && pr[0] == '!') feedback = "文件夹选择失败：" + pr.Substring(1);
                        else if (pr.Length == 0) feedback = "已取消选择";
                        else
                        {
                            importPath = pr;
                            if (importPathLabel != null)
                            {
                                Ngui.SetText(importPathLabel, pr);
                                Ngui.ProcessLabel(importPathLabel);
                            }
                            feedback = "已选择：" + pr;
                        }
                        UpdateFeedbackUi();
                    }
                }
                if (FeedbackUI.IsOpen || UpdateUI.IsOpen) return;
            }

            CommitInputs();

            // 5. 0.5 秒轻量指纹检查：无外部文件改动时 0 扫描、0 重绘
            float now = Time.realtimeSinceStartup;
            if (now >= nextRefresh)
            {
                nextRefresh = now + 0.5f;
                CheckExternalChanges();
            }

            // 6. 充裕内存档空闲微预热（每帧 <= 6ms 隐藏态预建未缓存代码 Mod 配置页）
            TickIdlePrewarm(now);
        }

        public static void OpenForMod(string folder, bool openLogTab)
        {
            if (!string.IsNullOrEmpty(folder)) selected = folder;
            logView = openLogTab;
            Open();
            if (!pendingInitialLoad && built && root != null)
            {
                RefreshSelection();
                RequestDetail(false, true);
            }
        }

        public static void OpenFeedback(string preselectedMod)
        {
            if (!IsOpen || !built || root == null)
            {
                Open();
                FlushPendingBuild();
            }
            if (root == null || uiFont == null) return;
            FeedbackUI.Open(root.transform, uiFont, style, checkTex, greenTex, Wd, Hd, F, K, Hv, DepthBase, preselectedMod);
        }

        public static void OpenUpdate()
        {
            if (!IsOpen || !built || root == null)
            {
                Open();
                FlushPendingBuild();
            }
            if (root == null || uiFont == null) return;
            UpdateUI.Open(root.transform, uiFont, style, Wd, Hd, F, K, Hv, DepthBase,
                delegate { RefreshLabels(); UpdateBtnVisual(); });
        }

        public static void SetVisibleForScreenshot(bool visible)
        {
            if (root != null && root.activeSelf != visible)
                root.SetActive(visible);
        }

        public static void Open()
        {
            StartupBannerUI.Dismiss();
            openTimer = Stopwatch.StartNew();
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
            catch (Exception e) { Log.Line("FormClose failed: " + e.Message); }

            ModBus.CloseOtherOverlays("ModManager");
            if (logoClone != null) logoClone.SetActive(false);
            IsOpen = true;
            demoLoadingActive = false;

            // 二次打开快速路径：面板已建且复用中 -> 校验内存预算并直接 <5ms 瞬开（不闪 Loading）
            if (built && root != null)
            {
                Transform urTr = Util.UiRootTransform();
                if (urTr != null) MeasureDesignSpace(urTr.gameObject);
                if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f)
                {
                    TeardownPanelAll();
                }
            }

            if (built && root != null)
            {
                EnforcePageCacheBudget(false);
                root.SetActive(true);
                SetLoading(leftLoading, false, null, false);
                SetLoading(rightLoading, false, null, false);
                RegisterForm(true);
                SetCFormOpen(true);
                CheckExternalChanges();
                SyncScrollBars();
                lastOpenMs = (float)openTimer.Elapsed.TotalMilliseconds;
                Log.Line("manager panel open (cached reuse) in " + lastOpenMs.ToString("F1", CultureInfo.InvariantCulture) + "ms | " + CacheStatus());
                return;
            }

            // 首次冷启动：先建轻量化外框壳层 + 左右空页面与 Loading 态（<15ms 立刻呈现）
            TryBuildShell();
            RegisterForm(true);
            SetCFormOpen(true);
            lastOpenMs = (float)openTimer.Elapsed.TotalMilliseconds;
            Log.Line("manager panel shell open in " + lastOpenMs.ToString("F1", CultureInfo.InvariantCulture) + "ms (async content queued)");
        }

        public static void Close()
        {
            IsOpen = false;
            pendingEscClose = false;
            demoLoadingActive = false;
            CloseImportDialog();
            CloseConfirmUninstallModal();
            CloseConfirmCompatModal();
            UpdateUI.Close();
            FeedbackUI.Close();
            CancelDetailJob();
            CancelPrewarmJob();
            dataOpJob = null;
            pendingInitialLoad = false;

            MemHeadroom hr; bool prewarm; bool keepPanel;
            int limit = ManagerConfig.EffectiveCacheBudget(true, out hr, out prewarm, out keepPanel);

            if (keepPanel && root != null)
            {
                EnforcePageCacheBudget(false);
                SetLoading(leftLoading, false, null, false);
                SetLoading(rightLoading, false, null, false);
                root.SetActive(false);
                Log.Line("manager panel hidden (kept alive, " + CacheStatus() + ")");
            }
            else
            {
                TeardownPanelAll();
                Log.Line("manager panel closed & released (limit=" + limit + ", " + MemProbe.Summary() + ")");
            }

            RegisterForm(false);
            System.Collections.IList names = FormNames();
            SetCFormOpen(names != null && names.Count > 0);
        }

        static void TeardownPanelAll()
        {
            CancelDetailJob();
            CancelPrewarmJob();
            ClearPageCache();
            HideActiveDetail(true);
            CloseImportDialog();
            CloseConfirmUninstallModal();
            CloseConfirmCompatModal();
            UpdateUI.Close();
            FeedbackUI.Close();
            if (root != null) SafeDestroy(root);
            root = null;
            built = false;
            btnUninstallObj = null;
            btnUpdateObj = null;
            btnUpdateLbl = null;
            leftLoading = null;
            rightLoading = null;
            leftContent = null;
            rightContent = null;
            leftScrollBar = null;
            rightScrollBar = null;
            modRows.Clear();
            modNodes.Clear();
            cfgRows.Clear();
            detailNodes.Clear();
            logChunks.Clear();
            dataInfoRows.Clear();
            pendingInitialLoad = false;
            lastExternalStamp = -1L;
            lastSelectedCfgStamp = -1L;
            Ngui.CleanHandlers();
        }

        public static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        // 供 REPL / 自检同步冲刷待办分帧构建任务
        public static void FlushPendingBuild()
        {
            if (!IsOpen) return;
            if (!built || root == null) TryBuildShell();
            if (pendingInitialLoad)
            {
                pendingInitialLoad = false;
                initialLoadSkipFrame = false;
                RebuildModList(false);
                SetLoading(leftLoading, false, null, false);
                RequestDetail(false, true);
            }
            int guard = 0;
            while (detailJob != null && guard++ < 64)
            {
                detailJob.SkipFirstFrame = false;
                TickDetailJob(true);
            }
        }

        public static GameObject FindInActiveDetail(string relPath)
        {
            if (activeDetailRoot == null || string.IsNullOrEmpty(relPath)) return null;
            return Ngui.FindUnder(activeDetailRoot.transform, relPath);
        }

        public static string CacheStatus()
        {
            MemHeadroom hr; bool prewarm; bool keepPanel;
            int limit = ManagerConfig.EffectiveCacheBudget(false, out hr, out prewarm, out keepPanel);
            return "pages=" + pageCache.Count + "/" + limit +
                   " hits=" + cacheHits + " miss=" + cacheMisses +
                   " prewarm=" + (prewarm ? (prewarmAllDone ? "done" : "on") : "off") +
                   " keepPanel=" + (keepPanel ? "1" : "0") +
                   " mode=" + ManagerConfig.PageCacheMode +
                   " " + MemProbe.Summary() +
                   " lastOpen=" + lastOpenMs.ToString("F1", CultureInfo.InvariantCulture) + "ms" +
                   " lastDetail=" + lastDetailMs.ToString("F1", CultureInfo.InvariantCulture) + "ms";
        }

        public static void ClearPageCache()
        {
            CancelPrewarmJob();
            List<CachedCfgPage> victims = new List<CachedCfgPage>(pageCache.Values);
            pageCache.Clear();
            for (int i = 0; i < victims.Count; i++)
            {
                CachedCfgPage cp = victims[i];
                if (cp == null || cp.PageRoot == null) continue;
                if (cp.PageRoot == activeDetailRoot)
                {
                    activeDetailIsCached = false;
                    continue;
                }
                SafeDestroy(cp.PageRoot);
            }
            prewarmAllDone = false;
            Ngui.CleanHandlers();
        }

        public static void DemoLoadingState(bool on, string msg)
        {
            if (!IsOpen || root == null || rightLoading == null) return;
            demoLoadingActive = on;
            if (on)
            {
                if (activeDetailRoot != null) activeDetailRoot.SetActive(false);
                SetLoading(rightLoading, true, string.IsNullOrEmpty(msg) ? "正在加载配置…" : msg, false);
            }
            else
            {
                SetLoading(rightLoading, false, null, false);
                if (activeDetailRoot != null) activeDetailRoot.SetActive(true);
            }
        }

        static void TryBuildShell()
        {
            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
            if (uiRoot == null) return;
            if (uiFont == null) uiFont = Ngui.FindUIFont("ChnieseFont");
            if (uiFont == null) return;

            if (style == null)
            {
                GameObject system = Util.FindUiChild("cFormSystem");
                if (system != null)
                {
                    uiLayer = system.layer;
                    Transform grp = system.transform.Find("Group");
                    if (grp != null)
                        foreach (Transform c in grp)
                            if (c.name == "BtnSystemBase") { style = Ngui.ReadButtonStyle(c.gameObject); break; }
                }
                if (style == null) style = new WidgetStyle();
            }
            if (uiLayer == 0) uiLayer = uiRoot.layer;
            if (bgTex == null) bgTex = Ngui.FindSettingsTexture();
            if (bgTex == null) return;
            if (checkTex == null) checkTex = LoadAsset("check.png");
            if (greenTex == null) greenTex = LoadAsset("btn-green.png");

            DepthBase = 100;
            try
            {
                Type pt = Ngui.T("UIPanel");
                Component rp = uiRoot.GetComponent(pt);
                System.Collections.IEnumerable ws = rp != null ? Ngui.Get(rp, "widgets") as System.Collections.IEnumerable : null;
                int max = 0;
                if (ws != null)
                    foreach (object w in ws)
                    {
                        object d = Ngui.Get(w, "mDepth");
                        if (d is int && (int)d > max) max = (int)d;
                    }
                if (max > 0) DepthBase = max + 10;
            }
            catch { }

            MeasureDesignSpace(uiRoot);
            builtW = Wd; builtH = Hd;

            Ngui.DepthOffset = DepthBase;
            BuildPanel(uiRoot.transform);
            built = true;
            pendingInitialLoad = true;
            initialLoadSkipFrame = true;
            Log.Line("manager shell built (DepthBase=" + DepthBase + " design=" +
                     Wd.ToString("F0") + "x" + Hd.ToString("F0") + ")");
        }

        static Texture2D LoadAsset(string name)
        {
            try
            {
                string p = Path.Combine(Mod.Root, "assets\\" + name);
                if (!File.Exists(p)) return null;
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                t.LoadImage(File.ReadAllBytes(p));
                t.name = "MgrAsset_" + name;
                return t;
            }
            catch (Exception e) { Log.Line("asset " + name + ": " + e.Message); return null; }
        }

        // ---------------------------------------------------------------- 基础包装

        static object Solid(GameObject go, Color c, int w, int h, int depth)
        {
            return UiKit.Solid(go, c, w, h, depth);
        }

        static GameObject Frame(Transform parent, string name, Vector3 pos, int size, int depth)
        {
            return UiKit.Frame(parent, name, pos, size, depth);
        }

        static GameObject FrameRect(Transform parent, string name, Vector3 pos, int w, int h, int depth)
        {
            return UiKit.FrameRect(parent, name, pos, w, h, depth);
        }

        static GameObject CheckBox(Transform parent, string name, Vector3 pos, bool on, int depth, Action<GameObject> click)
        {
            return UiKit.CheckBox(parent, name, pos, on, depth, click, style, checkTex);
        }

        static void SetCheck(GameObject box, bool on)
        {
            UiKit.SetCheck(box, on);
        }

        static GameObject GreenButton(Transform parent, string name, Vector3 pos, int w, int h, string text, int fontSize, Action<GameObject> click)
        {
            return UiKit.GreenButton(parent, name, pos, w, h, text, fontSize, click, uiFont, style);
        }

        static void Shadow(object label)
        {
            UiKit.Shadow(label);
        }

        static object Crop(Texture2D tex, GameObject go, Rect uv, int w, int h, int depth, Vector3 pos)
        {
            return UiKit.Crop(tex, go, uv, w, h, depth, pos);
        }

        // 先失活并断开父级再 Destroy，杜绝 Unity 帧末延迟销毁造成的新旧叠影中间态
        static void SafeDestroy(GameObject g)
        {
            if (g == null) return;
            g.SetActive(false);
            g.transform.parent = null;
            UnityEngine.Object.Destroy(g);
        }

        static void DestroyAll(List<GameObject> nodes)
        {
            for (int i = 0; i < nodes.Count; i++) SafeDestroy(nodes[i]);
            nodes.Clear();
        }

        static GameObject ScrollArea(Transform parent, string name, float cx, float cy, float h, int panelDepth, out GameObject content)
        {
            return UiKit.ScrollArea(parent, name, cx, cy, ClipW, h, panelDepth, style, out content);
        }

        static void ScrollBy(GameObject content, float ds, float maxY)
        {
            UiKit.ScrollBy(content, ds, maxY);
            SyncScrollBars();
        }

        static void SyncScrollBars()
        {
            if (leftScrollBar != null && leftContent != null)
                leftScrollBar.Sync(leftContent.transform.localPosition.y, leftMaxY);
            if (rightScrollBar != null && rightContent != null)
                rightScrollBar.Sync(rightContent.transform.localPosition.y, rightMaxY);
        }

        static void WireScroll(GameObject node, bool left)
        {
            Ngui.DragWire(node, delegate(GameObject g, Vector2 d)
            {
                ScrollBy(left ? leftContent : rightContent, d.y, left ? leftMaxY : rightMaxY);
            });
            Ngui.Scroll(node, delegate(GameObject g, float d)
            {
                ScrollBy(left ? leftContent : rightContent, -d * 300f, left ? leftMaxY : rightMaxY);
            });
        }

        public static void ScrollTest(bool left, float dy)
        {
            if (left) ScrollBy(leftContent, dy, leftMaxY);
            else ScrollBy(rightContent, dy, rightMaxY);
        }

        // ---------------------------------------------------------------- 主面板骨架

        static void BuildPanel(Transform parent)
        {
            root = Ngui.Node("cFormModManager", parent, Vector3.zero);
            root.layer = uiLayer;
            // 在隐藏态下完整构建主骨架，杜绝活跃态逐控件触发 NGUI 重算与半成品闪烁
            root.SetActive(false);
            Ngui.Panel(root, DepthBase);

            // 全屏原版水墨背景重组
            GameObject bg = Ngui.Node("Background", root.transform, Vector3.zero);
            Solid(bg, Ink, (int)Wd, (int)Hd, 0);
            Ngui.Box(bg, Wd, Hd, style != null && style.Trigger);
            Ngui.Click(bg, delegate { });
            Crop(bgTex, Ngui.Node("Body", root.transform, Vector3.zero), new Rect(0f, 0.1204f, 1f, 0.5463f), (int)Wd, (int)Hd, 0, Vector3.zero);
            Crop(bgTex, Ngui.Node("WoodTop", root.transform, Vector3.zero), new Rect(0f, 0.9907f, 1f, 0.0093f), (int)Wd, 10, 1, new Vector3(0, Hd / 2f - 5f, 0));
            Crop(bgTex, Ngui.Node("WoodBottom", root.transform, Vector3.zero), new Rect(0, 0, 1, 0.0093f), (int)Wd, 10, 1, new Vector3(0, -Hd / 2f + 5f, 0));
            Crop(bgTex, Ngui.Node("BandL", root.transform, Vector3.zero), new Rect(0f, 0.9352f, 0.3125f, 0.0556f), (int)(0.3125f * Wd), 60, 1, new Vector3(-0.34375f * Wd, Y(500), 0));
            Crop(bgTex, Ngui.Node("BandC1", root.transform, Vector3.zero), new Rect(0.3125f, 0.9352f, 0.1354f, 0.0556f), (int)(0.1875f * Wd), 60, 1, new Vector3(-0.09375f * Wd, Y(500), 0));
            Crop(bgTex, Ngui.Node("BandC2", root.transform, Vector3.zero), new Rect(0.5521f, 0.9352f, 0.1354f, 0.0556f), (int)(0.1875f * Wd), 60, 1, new Vector3(0.09375f * Wd, Y(500), 0));
            Crop(bgTex, Ngui.Node("BandR", root.transform, Vector3.zero), new Rect(0.6875f, 0.9352f, 0.3125f, 0.0556f), (int)(0.3125f * Wd), 60, 1, new Vector3(0.34375f * Wd, Y(500), 0));

            Rect line = new Rect(0f, 0.9278f, 1f, 0.0037f);
            Crop(bgTex, Ngui.Node("LineTop", root.transform, Vector3.zero), line, (int)Wd, 4, 1, new Vector3(0, Y(462), 0));
            // 标题栏底线置于文字与按钮正下方（y=398），绝不穿字压按钮
            Crop(bgTex, Ngui.Node("LineMidL", root.transform, Vector3.zero), line, (int)ClipW, 2, 1, new Vector3(LX, Y(398), 0));
            Crop(bgTex, Ngui.Node("LineMidR", root.transform, Vector3.zero), line, (int)ClipW, 2, 1, new Vector3(RX, Y(398), 0));
            Crop(bgTex, Ngui.Node("LineBottom", root.transform, Vector3.zero), line, (int)Wd, 4, 1, new Vector3(0, Y(-415), 0));
            // 左右中缝淡青竖线
            Solid(Ngui.Node("LineCenter", root.transform, new Vector3(0f, Y(22), 0f)),
                new Color(0.08f, 0.44f, 0.50f, 0.42f), 2, (int)(872f * Hv), 2);

            GameObject title = Ngui.Node("Title", root.transform, new Vector3(0, Y(500), 0));
            Shadow(Ngui.Label(title, uiFont, "Mod 管理器", 44, Gold, 4, "Center", "Center", false, 0));

            btnUpdateObj = UiKit.GhostButton(root.transform, "BtnUpdate", new Vector3(Half - 44f - 256f * K, Y(500), 0),
                (int)(164f * K), 38, "检查更新", 18, TealBright, Color.white,
                delegate { OpenUpdate(); }, uiFont, style);
            Transform uLblTr = btnUpdateObj != null ? btnUpdateObj.transform.Find("Label") : null;
            if (uLblTr != null) btnUpdateLbl = uLblTr.GetComponent(Ngui.T("UILabel"));
            UpdateBtnVisual();

            UiKit.GhostButton(root.transform, "BtnFeedback", new Vector3(Half - 44f - 82f * K, Y(500), 0),
                (int)(164f * K), 38, "问题反馈", 18, Gold, Gold,
                delegate { OpenFeedback(selected); }, uiFont, style);

            // ---- 左列标题栏（y=428）----
            GameObject lh = Ngui.Node("LeftHeader", root.transform, new Vector3(-Half + 34f, Y(428), 0));
            Shadow(Ngui.Label(lh, uiFont, "Mod 列表", 30, Gold, 4, "Left", "Left", false, 0));
            GameObject lc = Ngui.Node("LeftCount", root.transform, new Vector3(-Half + 186f * K, Y(426), 0));
            leftCountLabel = Ngui.Label(lc, uiFont, "", 18, new Color(0.66f, 0.76f, 0.74f), 4, "Left", "Left", false, 0);

            GreenButton(root.transform, "BtnImport", new Vector3(-254f * K, Y(428), 0), (int)(134f * K), 38, "导入 Mod", 18,
                delegate { OpenImportDialog(); });
            UiKit.GhostButton(root.transform, "BtnSort", new Vector3(-104f * K, Y(428), 0), (int)(146f * K), 38, "按优先级排", 18,
                Teal, Color.white, delegate { feedback = ModOps.SortByPriority(); RebuildModList(true); UpdateFeedbackUi(); }, uiFont, style);

            // 左列表头行（y=378）+ 淡分隔线（y=362）
            Color colHdr = new Color(0.62f, 0.73f, 0.73f, 0.90f);
            Ngui.Label(Ngui.Node("ColName", root.transform, new Vector3(LX - 426f * K, Y(378), 0)), uiFont, "名称", 16, colHdr, 4, "Left", "Left", false, 0);
            Ngui.Label(Ngui.Node("ColEn", root.transform, new Vector3(LX - 22f * K, Y(378), 0)), uiFont, "启用", 16, colHdr, 4, "Center", "Center", false, 0);
            Ngui.Label(Ngui.Node("ColSt", root.transform, new Vector3(LX + 84f * K, Y(378), 0)), uiFont, "状态", 16, colHdr, 4, "Center", "Center", false, 0);
            Ngui.Label(Ngui.Node("ColOrd", root.transform, new Vector3(LX + 215f * K, Y(378), 0)), uiFont, "顺序", 16, colHdr, 4, "Center", "Center", false, 0);
            Ngui.Label(Ngui.Node("ColPrio", root.transform, new Vector3(LX + 344f * K, Y(378), 0)), uiFont, "优先级", 16, colHdr, 4, "Center", "Center", false, 0);
            Solid(Ngui.Node("LeftSubLine", root.transform, new Vector3(LX, Y(362), 0)),
                new Color(0.08f, 0.42f, 0.48f, 0.35f), (int)(ClipW - 24f), 1, 2);

            // ---- 右列顶部双 Tab（动态配置 / 运行日志，y=428）----
            // 注意：绝不能把 alpha=0 的 UITexture 挂在 Label 的父节点上，NGUI 会把父 alpha 乘给子节点！
            GameObject tabCfg = Ngui.Node("TabConfig", root.transform, new Vector3(40f + 78f * K, Y(428), 0));
            RoundRef tabCfgBg = UiKit.RoundSolid(tabCfg.transform, "Bg", Vector3.zero, (int)(152f * K), 40, 8, new Color(0, 0, 0, 0), 3);
            tabCfgLabel = Ngui.Label(Ngui.Node("TabConfigLbl", tabCfg.transform, Vector3.zero), uiFont, "动态配置", 26, Gold, 5, "Center", "Center", false, 0);
            Shadow(tabCfgLabel);
            Ngui.Box(tabCfg, 152f * K, 40, style != null && style.Trigger);
            Ngui.Click(tabCfg, delegate { if (logView) { logView = false; RequestDetail(false, false); } });
            UiKit.AddRoundHover(tabCfg, tabCfgBg, new Color(0, 0, 0, 0), new Color(0.10f, 0.30f, 0.34f, 0.32f), null, Color.clear, Color.clear);
            tabCfgBar = UiKit.RoundSolid(root.transform, "TabConfigBar", new Vector3(40f + 78f * K, Y(401), 0), (int)(116f * K), 4, 2, Gold, 5).Root;

            // 保留节点名 BtnLog 以兼容既有 REPL/测试脚本（mgr uiclick BtnLog）
            btnLogObj = Ngui.Node("BtnLog", root.transform, new Vector3(40f + 244f * K, Y(428), 0));
            RoundRef tabLogBg = UiKit.RoundSolid(btnLogObj.transform, "Bg", Vector3.zero, (int)(152f * K), 40, 8, new Color(0, 0, 0, 0), 3);
            tabLogLabel = Ngui.Label(Ngui.Node("BtnLogLbl", btnLogObj.transform, Vector3.zero), uiFont, "运行日志", 26, new Color(0.68f, 0.72f, 0.70f), 5, "Center", "Center", false, 0);
            Shadow(tabLogLabel);
            Ngui.Box(btnLogObj, 152f * K, 40, style != null && style.Trigger);
            Ngui.Click(btnLogObj, delegate
            {
                ModRecord x = ModRegistry.Find(selected);
                if (x != null && x.Kind == "data") return;
                logView = !logView;
                RequestDetail(false, false);
            });
            UiKit.AddRoundHover(btnLogObj, tabLogBg, new Color(0, 0, 0, 0), new Color(0.10f, 0.30f, 0.34f, 0.32f), null, Color.clear, Color.clear);
            tabLogBar = UiKit.RoundSolid(root.transform, "TabLogBar", new Vector3(40f + 244f * K, Y(401), 0), (int)(116f * K), 4, 2, Gold, 5).Root;

            // 日志视图固定工具栏（置于右列标题栏右侧，滚到底部也随时可点）
            logToolsObj = Ngui.Node("LogTools", root.transform, new Vector3(Half - 44f, Y(428), 0));
            UiKit.GhostButton(logToolsObj.transform, "BtnLogRefresh", new Vector3(-212f * K, 0f, 0f), (int)(74f * K), 32, "刷新", 16,
                Teal, Color.white, delegate { RequestDetail(false, false); }, uiFont, style);
            UiKit.GhostButton(logToolsObj.transform, "BtnLogTop", new Vector3(-126f * K, 0f, 0f), (int)(78f * K), 32, "回顶部", 16,
                Teal, Color.white, delegate { UiKit.SetScroll(rightContent, 0f, rightMaxY); SyncScrollBars(); }, uiFont, style);
            UiKit.GhostButton(logToolsObj.transform, "BtnLogBottom", new Vector3(-39f * K, 0f, 0f), (int)(78f * K), 32, "到底部", 16,
                Teal, Color.white, delegate { UiKit.SetScroll(rightContent, rightMaxY, rightMaxY); SyncScrollBars(); }, uiFont, style);
            logToolsObj.SetActive(false);

            // 动态配置页右侧顶部快捷键管理直达按钮（与 LogTools 互斥同区）
            btnHotkeysObj = UiKit.GhostButton(root.transform, "BtnHotkeys", new Vector3(Half - 44f - 78f * K, Y(428), 0),
                (int)(156f * K), 36, "快捷键管理", 18, Teal, Gold,
                delegate { HotkeyClient.OpenUI(null); }, uiFont, style);

            // ---- 右列概览卡片（圆润半透明深墨底 + 1px 圆角淡青边，y=+388 .. +226）----
            float cardW = ClipW - 16f;
            int cardH = (int)(162f * Hv);
            GameObject card = Ngui.Node("MetaCard", root.transform, new Vector3(RX, Y(307), 0));
            UiKit.RoundSolid(card.transform, "CardBg", Vector3.zero, (int)cardW, cardH, 12, UiKit.CardBg, 2);
            UiKit.RoundFrame(card.transform, "MetaFrame", Vector3.zero, (int)cardW, cardH, 12, 1,
                new Color(0.08f, 0.48f, 0.54f, 0.52f), 3);

            // 卡片第 1 行（y=366）：Mod 名+版本（左） | 作者（右对齐，绝不与简介相撞）
            GameObject sn = Ngui.Node("SelName", root.transform, new Vector3(44f, Y(366), 0));
            selNameLabel = Ngui.Label(sn, uiFont, "", 26, Gold, 5, "Left", "Left", false, 0);
            Shadow(selNameLabel);
            Ngui.Set(selNameLabel, "mWidth", (int)(ClipW - 360f * K));
            Ngui.Set(selNameLabel, "mHeight", 34);
            Ngui.Set(selNameLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(selNameLabel);

            GameObject au = Ngui.Node("Author", root.transform, new Vector3(Half - 44f, Y(366), 0));
            authorLabel = Ngui.Label(au, uiFont, "", 16, new Color(0.68f, 0.74f, 0.72f), 5, "Right", "Right", false, 0);
            Ngui.Set(authorLabel, "mWidth", (int)(300f * K));
            Ngui.Set(authorLabel, "mHeight", 28);
            Ngui.Set(authorLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(authorLabel);

            // 卡片第 2 行（y=340，TopLeft 枢轴向下换行，限 3 行，彻底杜绝上撞作者/下撞控制行）
            GameObject ds = Ngui.Node("Desc", root.transform, new Vector3(44f, Y(340), 0));
            descLabel = Ngui.Label(ds, uiFont, "", 17, new Color(0.82f, 0.84f, 0.79f), 5, "TopLeft", "Left", true, (int)(ClipW - 88f));
            Ngui.Set(descLabel, "mEncoding", false);
            Ngui.Set(descLabel, "mMaxLineCount", 3);
            Ngui.MarkChanged(descLabel);

            // 卡片内细分隔线（y=276）
            Solid(Ngui.Node("MetaDiv", root.transform, new Vector3(RX, Y(276), 0)),
                new Color(0.08f, 0.42f, 0.48f, 0.30f), (int)(cardW - 36f), 1, 4);

            // 卡片第 3 行（y=250）：左侧加宽优先级控制（核心模块自动切为只读锁定标签）+ 右侧上下文操作钮
            Ngui.Label(Ngui.Node("PrioLbl", root.transform, new Vector3(44f, Y(250), 0)), uiFont, "优先级", 18,
                new Color(0.76f, 0.84f, 0.90f), 5, "Left", "Left", false, 0);
            prioMinusObj = UiKit.GhostButton(root.transform, "PrioMinus", new Vector3(128f * K, Y(250), 0), 32, 32, "−", 20,
                Teal, Color.white, delegate
                {
                    ModRecord x = ModRegistry.Find(selected);
                    if (x == null) return;
                    if (x.Kind == "data")
                    {
                        int nextP = x.Priority - 1;
                        string f = x.Folder;
                        QueueDataOp("正在重建合并视图并热重载数据表…", delegate { feedback = ModOps.SetPriority(f, nextP); });
                    }
                    else
                    {
                        feedback = ModOps.SetPriority(selected, x.Priority - 1);
                        RefreshLabels();
                    }
                }, uiFont, style);
            prioValObj = Ngui.Node("PrioVal", root.transform, new Vector3(184f * K, Y(250), 0));
            prioValLabel = Ngui.Label(prioValObj, uiFont, "0", 20, Color.white, 5, "Center", "Center", false, 0);
            Ngui.Set(prioValLabel, "mWidth", 72);
            Ngui.Set(prioValLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(prioValLabel);
            prioPlusObj = UiKit.GhostButton(root.transform, "PrioPlus", new Vector3(240f * K, Y(250), 0), 32, 32, "+", 20,
                Teal, Color.white, delegate
                {
                    ModRecord x = ModRegistry.Find(selected);
                    if (x == null) return;
                    if (x.Kind == "data")
                    {
                        int nextP = x.Priority + 1;
                        string f = x.Folder;
                        QueueDataOp("正在重建合并视图并热重载数据表…", delegate { feedback = ModOps.SetPriority(f, nextP); });
                    }
                    else
                    {
                        feedback = ModOps.SetPriority(selected, x.Priority + 1);
                        RefreshLabels();
                    }
                }, uiFont, style);

            prioLockedObj = Ngui.Node("PrioLocked", root.transform, new Vector3(114f * K, Y(250), 0));
            prioLockedLabel = Ngui.Label(prioLockedObj, uiFont, "核心固定（常驻启用 · 固定加载位）", 17,
                new Color(0.88f, 0.78f, 0.48f, 0.92f), 5, "Left", "Left", false, 0);
            prioLockedObj.SetActive(false);

            // 卡片右侧单 Mod 操作钮（按代码/数据 Mod 智能显隐）
            btnManifestObj = UiKit.GhostButton(root.transform, "BtnManifest", new Vector3(Half - 44f - 62f * K, Y(250), 0),
                (int)(124f * K), 34, "移出清单", 17, Teal, Color.white, delegate
                {
                    ModRecord x = ModRegistry.Find(selected);
                    if (x == null) return;
                    if (x.Kind == "data")
                    {
                        string f = x.Folder;
                        QueueDataOp("正在移除数据 Mod 并重建视图…", delegate { feedback = ModOps.DataRemove(f); });
                        return;
                    }
                    feedback = x.InManifest ? ModOps.RemoveFromManifest(selected) : ModOps.AddToManifest(selected);
                    ClearPageCache();
                    RebuildModList(true);
                    RequestDetail(false, false);
                    UpdateFeedbackUi();
                }, uiFont, style);
            Transform bml = btnManifestObj.transform.Find("BtnManifestLbl");
            if (bml != null) btnManifestLabel = bml.GetComponent(Ngui.T("UILabel"));

            btnReloadObj = UiKit.GhostButton(root.transform, "BtnReload", new Vector3(Half - 44f - 190f * K, Y(250), 0),
                (int)(112f * K), 34, "重载配置", 17, Teal, Color.white, delegate
                {
                    feedback = ModOps.ReloadConfig(selected);
                    RefreshLabels();
                }, uiFont, style);

            btnLoadObj = GreenButton(root.transform, "BtnLoad", new Vector3(Half - 44f - 310f * K, Y(250), 0),
                (int)(112f * K), 34, "启动加载", 17, delegate
                {
                    feedback = ModOps.LiveLoad(selected);
                    ClearPageCache();
                    RebuildModList(true);
                    RequestDetail(true, false);
                    UpdateFeedbackUi();
                });

            btnUninstallObj = UiKit.GhostButton(root.transform, "BtnUninstall", new Vector3(Half - 44f - 432f * K, Y(250), 0),
                (int)(112f * K), 34, "卸载 Mod", 17, DangerBorder, DangerText, delegate
                {
                    ModRecord x = ModRegistry.Find(selected);
                    if (x != null && x.Origin == "third_party" && x.Kind != "data")
                        OpenConfirmUninstallModal(x);
                }, uiFont, style);
            btnUninstallObj.SetActive(false);

            // ---- 可滚动内容区 + 内置可视滚动条 ----
            GameObject leftArea = ScrollArea(root.transform, "ModScroll", LX, LeftCY, LeftH, DepthBase + 2, out leftContent);
            GameObject rightArea = ScrollArea(root.transform, "CfgScroll", RX, RightCY, RightH, DepthBase + 3, out rightContent);
            Ngui.DragWire(leftArea, delegate(GameObject g, Vector2 d) { ScrollBy(leftContent, d.y, leftMaxY); });
            Ngui.Scroll(leftArea, delegate(GameObject g, float d) { ScrollBy(leftContent, -d * 300f, leftMaxY); });
            Ngui.DragWire(rightArea, delegate(GameObject g, Vector2 d) { ScrollBy(rightContent, d.y, rightMaxY); });
            Ngui.Scroll(rightArea, delegate(GameObject g, float d) { ScrollBy(rightContent, -d * 300f, rightMaxY); });

            Ngui.DepthOffset = DepthBase;
            leftScrollBar = UiKit.AttachScrollBar(leftArea, leftContent, ClipW, LeftH, style, delegate { return leftMaxY; });
            rightScrollBar = UiKit.AttachScrollBar(rightArea, rightContent, ClipW, RightH, style, delegate { return rightMaxY; });

            // ---- 精简底栏（y=-472）：左状态反馈 | 右中快捷提示 | 最右原生发光確定按钮 ----
            GameObject fbd = Ngui.Node("FeedbackDot", root.transform, new Vector3(-Half + 34f, Y(-472), 0));
            feedbackDot = UiKit.Circle(fbd, StateOn, 10, 4);

            float fbW = Mathf.Max(260f, Wd * 0.56f);
            GameObject fb = Ngui.Node("Feedback", root.transform, new Vector3(-Half + 54f, Y(-472), 0));
            feedbackLabel = Ngui.Label(fb, uiFont, feedback, 18, new Color(0.92f, 0.90f, 0.72f), 4, "Left", "Left", false, 0);
            Ngui.Set(feedbackLabel, "mEncoding", false);
            Ngui.Set(feedbackLabel, "mWidth", (int)fbW);
            Ngui.Set(feedbackLabel, "mHeight", 32);
            Ngui.Set(feedbackLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(feedbackLabel);

            GameObject hint = Ngui.Node("Hint", root.transform, new Vector3(0.32f * Wd, Y(-472), 0));
            footerHintLabel = Ngui.Label(hint, uiFont, ManagerConfig.HotkeyDisplay + " / ESC 关闭 · 滚轮/拖拽滚动 · 修改即时生效", 16,
                new Color(0.62f, 0.66f, 0.64f), 4, "Right", "Right", false, 0);
            lastHotkeyRev = HotkeyClient.GetRevision();

            UiKit.NativeConfirmButton(root.transform, "BtnClose", new Vector3(0.425f * Wd, Y(-472), 0),
                (int)(172f * F), 58, delegate { Close(); }, style, greenTex, uiFont);

            // ---- 左右两列常驻复用 Loading 占位层（独立高层 UIPanel，置顶于滚动区之上、导入弹窗之下）----
            leftLoading = BuildLoadingOverlay("LeftLoading", LX, LeftCY, ClipW, LeftH, DepthBase + 12, "正在加载 Mod 列表…");
            rightLoading = BuildLoadingOverlay("RightLoading", RX, RightCY, ClipW, RightH, DepthBase + 13, "正在加载配置…");
            SetLoading(leftLoading, true, "正在加载 Mod 列表…", false);
            SetLoading(rightLoading, true, "正在加载配置…", false);

            // 主壳层构建完毕 -> 原子亮出干净空壳 + 左右青玉 Loading 态（实际数据在下一帧分帧装入）
            UpdateFeedbackUi();
            root.SetActive(true);
        }

        static LoadingView BuildLoadingOverlay(string name, float cx, float cy, float areaW, float areaH, int panelDepth, string defaultText)
        {
            LoadingView lv = new LoadingView();
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                lv.Root = Ngui.Node(name, root.transform, Vector3.zero);
                Ngui.Panel(lv.Root, panelDepth);

                // 可选操作防连点透明遮罩（仅重型数据 Mod 操作期间激活）
                lv.Blocker = Ngui.Node("Blocker", lv.Root.transform, new Vector3(cx, cy, 0f));
                Ngui.Box(lv.Blocker, areaW, areaH, style != null && style.Trigger);
                Ngui.Click(lv.Blocker, delegate { });
                lv.Blocker.SetActive(false);

                // 居中柔和青玉水墨圆角胶囊
                GameObject pill = Ngui.Node("Pill", lv.Root.transform, new Vector3(cx, cy, 0f));
                int pw = 384, ph = 56;
                UiKit.RoundSolid(pill.transform, "Bg", Vector3.zero, pw, ph, 12, new Color(0.024f, 0.058f, 0.078f, 0.88f), 2);
                UiKit.RoundFrame(pill.transform, "Bd", Vector3.zero, pw, ph, 12, 1, new Color(0.16f, 0.62f, 0.68f, 0.72f), 3);

                // 左侧平滑旋转青玉加载环（28x28）
                GameObject sp = Ngui.Node("Spinner", pill.transform, new Vector3(-pw * 0.5f + 32f, 0f, 0f));
                object spTex = Ngui.Texture(sp, UiKit.SpinnerTex(), 28, 28, 4);
                if (spTex != null) Ngui.SetColor(spTex, TealBright);
                lv.SpinnerTr = sp.transform;

                // 右侧提示文案
                GameObject tl = Ngui.Node("Label", pill.transform, new Vector3(-pw * 0.5f + 56f, 0f, 0f));
                lv.TextLabel = Ngui.Label(tl, uiFont, defaultText, 19, new Color(0.90f, 0.95f, 0.94f, 0.98f), 5, "Left", "Left", false, 0);
                Ngui.Set(lv.TextLabel, "mEncoding", false);
                Ngui.Set(lv.TextLabel, "mWidth", pw - 74);
                Ngui.Set(lv.TextLabel, "mHeight", 32);
                Ngui.Set(lv.TextLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Shadow(lv.TextLabel);

                lv.Root.SetActive(false);
                lv.Active = false;
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
            return lv;
        }

        static void SetLoading(LoadingView lv, bool active, string text, bool blockInput)
        {
            if (lv == null || lv.Root == null) return;
            if (active && !string.IsNullOrEmpty(text) && lv.TextLabel != null)
                Ngui.SetText(lv.TextLabel, text);
            if (lv.Blocker != null && lv.Blocker.activeSelf != (active && blockInput))
                lv.Blocker.SetActive(active && blockInput);
            if (lv.Root.activeSelf != active)
                lv.Root.SetActive(active);
            lv.Active = active;
        }

        static void TickLoadingSpinners()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.1f) dt = 0.016f;
            float deg = -300f * dt;
            if (leftLoading != null && leftLoading.Active && leftLoading.SpinnerTr != null)
                leftLoading.SpinnerTr.Rotate(0f, 0f, deg);
            if (rightLoading != null && rightLoading.Active && rightLoading.SpinnerTr != null)
                rightLoading.SpinnerTr.Rotate(0f, 0f, deg);
        }

        static void QueueDataOp(string message, Action execute)
        {
            CancelDetailJob();
            CancelPrewarmJob();
            HideActiveDetail(false);
            SetLoading(rightLoading, true, message, true);
            dataOpJob = new DataOpJob();
            dataOpJob.Message = message;
            dataOpJob.SkipFirstFrame = true;
            dataOpJob.Execute = execute;
        }

        static void UpdateFeedbackUi()
        {
            if (feedbackLabel == null) return;
            Ngui.SetText(feedbackLabel, feedback ?? "");
            if (feedbackDot == null) return;
            string s = feedback ?? "";
            Color dotCol = new Color(0.45f, 0.90f, 0.55f);
            Color txtCol = new Color(0.90f, 0.90f, 0.76f);
            if (s.IndexOf("FAIL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("失败", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("ERROR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("refused", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                dotCol = new Color(0.95f, 0.38f, 0.35f);
                txtCol = new Color(0.98f, 0.74f, 0.72f);
            }
            else if (s.IndexOf("取消", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("已停用", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("请先", StringComparison.Ordinal) >= 0)
            {
                dotCol = new Color(0.95f, 0.80f, 0.35f);
                txtCol = new Color(0.95f, 0.88f, 0.65f);
            }
            Ngui.SetColor(feedbackDot, dotCol);
            Ngui.SetColor(feedbackLabel, txtCol);
        }

        // ---------------------------------------------------------------- 导入数据 Mod 弹窗

        static GameObject importDialog;
        static string importPath;
        static object importPathLabel;
        static readonly List<object> dialogParas = new List<object>();

        static void LayoutDialogParas()
        {
            float y = 62f;
            foreach (object p in dialogParas)
            {
                if (p == null) continue;
                object h = Ngui.Get(p, "mHeight");
                int hh = h is int ? (int)h : 0;
                if (hh <= 0) hh = 32;
                Component c = p as Component;
                if (c != null) c.transform.localPosition = new Vector3(-650f * F, y, 0);
                y -= hh + 14f;
            }
        }

        static void OpenImportDialog()
        {
            CloseImportDialog();
            if (root == null) return;
            importDialog = Ngui.Node("ImportDialog", root.transform, Vector3.zero);
            Ngui.Panel(importDialog, DepthBase + 30);
            Ngui.DepthOffset = DepthBase + 30;
            GameObject bg = Ngui.Node("DlgBg", importDialog.transform, Vector3.zero);
            Solid(bg, new Color(0f, 0f, 0f, 0.70f), (int)Wd, (int)Hd, 0);
            Ngui.Box(bg, Wd, Hd, style != null && style.Trigger);
            Ngui.Click(bg, delegate { });

            int dlgW = (int)(1400f * F);
            int dlgH = 440;
            GameObject panel = Ngui.Node("DlgPanel", importDialog.transform, new Vector3(0, Y(20), 0));
            UiKit.RoundSolid(panel.transform, "DlgFill", Vector3.zero, dlgW, dlgH, 14, Ink, 1);
            UiKit.RoundFrame(panel.transform, "DlgFrame", Vector3.zero, dlgW, dlgH, 14, 2, TealBright, 3);

            object dTitle = Ngui.Label(Ngui.Node("DlgTitle", panel.transform, new Vector3(0, 186, 0)), uiFont,
                "导入三方 Mod（代码 / 混合 / 数据包）", 28, Gold, 4, "Center", "Center", false, 0);
            Shadow(dTitle);
            Solid(Ngui.Node("DlgDiv", panel.transform, new Vector3(0, 158, 0)),
                new Color(0.08f, 0.45f, 0.50f, 0.55f), dlgW - 80, 2, 3);

            Ngui.Label(Ngui.Node("PathLbl", panel.transform, new Vector3(-646f * F, 114, 0)), uiFont,
                "包路径", 22, Color.white, 4, "Left", "Left", false, 0);
            GameObject host = Ngui.Node("PathShow", panel.transform, new Vector3(-64f * F, 114, 0));
            UiKit.RoundSolid(host.transform, "PathBg", Vector3.zero, (int)(756f * F), 44, 9, new Color(0.02f, 0.03f, 0.04f, 0.95f), 2);
            UiKit.RoundFrame(host.transform, "PathFrame", Vector3.zero, (int)(756f * F), 44, 9, 2, Teal, 3);
            GameObject pl = Ngui.Node("PathVal", host.transform, new Vector3(-366f * F, 10f, 0));
            importPathLabel = Ngui.Label(pl, uiFont, "（未选择）", 18, new Color(0.82f, 0.86f, 0.82f), 4,
                "TopLeft", "Left", true, (int)(732f * F));
            Ngui.Set(importPathLabel, "mEncoding", false);
            importPath = null;

            UiKit.GhostButton(panel.transform, "DlgPick", new Vector3(398f * F, 114, 0), (int)(150f * F), 44, "选择文件夹…", 18,
                Teal, Color.white, delegate
                {
                    if (FolderPicker.Pending) { feedback = "选择器已打开"; UpdateFeedbackUi(); return; }
                    FolderPicker.BeginPick("选择三方 Mod 包根目录（含 payload\\*.dll 或 Mods/Image 文件夹）",
                        Path.Combine(Mod.Root, "logs"));
                    feedback = "已打开文件夹选择器…";
                    UpdateFeedbackUi();
                }, uiFont, style);
            UiKit.GhostButton(panel.transform, "DlgPickFile", new Vector3(564f * F, 114, 0), (int)(150f * F), 44, "选择压缩包…", 18,
                Teal, Color.white, delegate
                {
                    if (FolderPicker.Pending) { feedback = "选择器已打开"; UpdateFeedbackUi(); return; }
                    FolderPicker.BeginPickFile("选择三方 Mod 压缩包（wuxiamod/zip/rar/7z）",
                        "WuXiaMods Mod包 (*.wuxiamod;*.zip;*.rar;*.7z)|*.wuxiamod;*.zip;*.rar;*.7z|所有文件 (*.*)|*.*",
                        Path.Combine(Mod.Root, "logs"));
                    feedback = "已打开压缩包选择器…";
                    UpdateFeedbackUi();
                }, uiFont, style);

            dialogParas.Clear();
            string[] paraTexts = new string[] {
                "【三类包支持】文件夹或 .wuxiamod / .zip / .rar / .7z 压缩包：① 代码 Mod（payload\\*.dll）；② 官方通道数据 Mod（Mods\\<版本>\\Config\\TextFiles 或 Image）；③ 混合 Mod（同时含代码与数据覆盖）。",
                "【安全默认】新导入的三方代码/混合 Mod 默认处于「停用」态并标注对应徽章，确认信息后在左侧勾选启用即可即时热加载（按 Esc 或点「卸载 Mod」可彻底清理）；同名升级自动保留你的 config.txt。",
                "【热键联动】若三方 Mod 注册了自定义快捷键，启用后会自动写入 Mods\\hotkeys.txt，可在「快捷键管理 (F11)」统一查看或改键互换，绝不抢占游戏与内置键位。",
            };
            for (int i = 0; i < paraTexts.Length; i++)
            {
                GameObject pn = Ngui.Node("DlgP" + (i + 1), panel.transform, new Vector3(-650f * F, 62f - i * 64f, 0));
                object plbl = Ngui.Label(pn, uiFont, paraTexts[i], 16, new Color(0.78f, 0.82f, 0.78f), 4,
                    "TopLeft", "Left", true, (int)(1300f * F));
                Ngui.Set(plbl, "mEncoding", false);
                Ngui.ProcessLabel(plbl);
                dialogParas.Add(plbl);
            }
            LayoutDialogParas();

            GreenButton(panel.transform, "DlgOk", new Vector3(-100f * F, -172, 0), 160, 48, "导入", 21,
                delegate
                {
                    if (string.IsNullOrEmpty(importPath))
                    {
                        feedback = "请先选择数据 Mod 包文件夹";
                        UpdateFeedbackUi();
                        return;
                    }
                    string pth = importPath.Trim();
                    CloseImportDialog();
                    QueueDataOp("正在导入并校验 Mod 包…", delegate { feedback = ModOps.ModImport(pth, false); });
                });
            UiKit.GhostButton(panel.transform, "DlgCancel", new Vector3(100f * F, -172, 0), 160, 48, "取消", 21,
                Teal, Color.white, delegate { CloseImportDialog(); }, uiFont, style);
            Ngui.CleanHandlers();
        }

        static void OpenConfirmUninstallModal(ModRecord r)
        {
            CloseConfirmUninstallModal();
            if (root == null || r == null) return;
            confirmUninstallModal = Ngui.Node("ConfirmUninstallModal", root.transform, Vector3.zero);
            Ngui.Panel(confirmUninstallModal, DepthBase + 35);
            Ngui.DepthOffset = DepthBase + 35;
            GameObject bg = Ngui.Node("Bg", confirmUninstallModal.transform, Vector3.zero);
            Solid(bg, new Color(0f, 0f, 0f, 0.72f), (int)Wd, (int)Hd, 0);
            Ngui.Box(bg, Wd, Hd, style != null && style.Trigger);
            Ngui.Click(bg, delegate { CloseConfirmUninstallModal(); });

            GameObject box = Ngui.Node("Box", confirmUninstallModal.transform, Vector3.zero);
            int bw = (int)(740f * F);
            int bh = 250;
            UiKit.RoundSolid(box.transform, "Fill", Vector3.zero, bw, bh, 14, Ink, 1);
            UiKit.RoundFrame(box.transform, "Fr", Vector3.zero, bw, bh, 14, 2, DangerBorder, 3);
            Shadow(Ngui.Label(Ngui.Node("Title", box.transform, new Vector3(0f, 82f, 0f)), uiFont,
                "确认卸载三方 Mod", 26, Gold, 5, "Center", "Center", false, 0));
            object msgLbl = Ngui.Label(Ngui.Node("Msg", box.transform, new Vector3(0f, 14f, 0f)), uiFont,
                "确定卸载「" + r.Name + "」(" + r.Folder + ")？将移出加载清单并移除其文件；若 DLL 正在运行，将在下次启动游戏时自动清理残留。",
                18, new Color(0.88f, 0.90f, 0.88f), 5, "Center", "Center", true, bw - 80);
            Ngui.Set(msgLbl, "mEncoding", false);
            Ngui.ProcessLabel(msgLbl);

            string targetFolder = r.Folder;
            UiKit.GhostButton(box.transform, "BtnOk", new Vector3(-96f * F, -76f, 0f), 148, 42, "确认卸载", 19,
                DangerBorder, DangerText, delegate
                {
                    CloseConfirmUninstallModal();
                    QueueDataOp("正在卸载三方 Mod…", delegate { feedback = ModOps.ModUninstall(targetFolder); });
                }, uiFont, style);
            UiKit.GhostButton(box.transform, "BtnCancel", new Vector3(96f * F, -76f, 0f), 148, 42, "取消", 19,
                Teal, Color.white, delegate { CloseConfirmUninstallModal(); }, uiFont, style);
            Ngui.CleanHandlers();
        }

        static void CloseConfirmUninstallModal()
        {
            if (confirmUninstallModal != null) SafeDestroy(confirmUninstallModal);
            confirmUninstallModal = null;
        }

        static void OpenConfirmCompatModal(ModRecord r, Action onForceEnable)
        {
            CloseConfirmCompatModal();
            if (root == null || r == null) return;
            confirmCompatModal = Ngui.Node("ConfirmCompatModal", root.transform, Vector3.zero);
            Ngui.Panel(confirmCompatModal, DepthBase + 35);
            Ngui.DepthOffset = DepthBase + 35;
            GameObject bg = Ngui.Node("Bg", confirmCompatModal.transform, Vector3.zero);
            Solid(bg, new Color(0f, 0f, 0f, 0.72f), (int)Wd, (int)Hd, 0);
            Ngui.Box(bg, Wd, Hd, style != null && style.Trigger);
            Ngui.Click(bg, delegate { CloseConfirmCompatModal(); });

            GameObject box = Ngui.Node("Box", confirmCompatModal.transform, Vector3.zero);
            int bw = (int)(820f * F);
            int bh = 360;
            UiKit.RoundSolid(box.transform, "Fill", Vector3.zero, bw, bh, 14, Ink, 1);
            UiKit.RoundFrame(box.transform, "Fr", Vector3.zero, bw, bh, 14, 2, DangerBorder, 3);
            Shadow(Ngui.Label(Ngui.Node("Title", box.transform, new Vector3(0f, 134f, 0f)), uiFont,
                "兼容性警告：仍要启用此 Mod？", 26, Gold, 5, "Center", "Center", false, 0));

            StringBuilder sb = new StringBuilder();
            sb.Append("「").Append(r.Name).Append("」(").Append(r.Folder).Append(") ");
            sb.Append(r.IsGithubManaged ? "存在兼容性冲突：" : "为非 GitHub 托管的本地三方 Mod，检测到严重兼容性风险：");
            if (r.Compat != null)
            {
                int cap = Math.Min(r.Compat.Findings.Count, 5);
                for (int i = 0; i < cap; i++)
                {
                    CompatFinding f = r.Compat.Findings[i];
                    sb.Append("\n• [").Append(f.Severity == CompatSeverity.Error ? "严重" : (f.Severity == CompatSeverity.Warn ? "注意" : "提示")).Append("] ");
                    sb.Append(f.Summary);
                    if (!string.IsNullOrEmpty(f.Detail)) sb.Append("（").Append(f.Detail).Append("）");
                }
            }
            object msgLbl = Ngui.Label(Ngui.Node("Msg", box.transform, new Vector3(0f, 18f, 0f)), uiFont,
                sb.ToString(), 17, new Color(0.90f, 0.92f, 0.88f), 5, "Center", "Left", true, bw - 84);
            Ngui.Set(msgLbl, "mEncoding", false);
            Ngui.ProcessLabel(msgLbl);

            UiKit.GhostButton(box.transform, "BtnOk", new Vector3(-110f * F, -130f, 0f), 176, 42, "仍强行启用", 19,
                DangerBorder, DangerText, delegate
                {
                    CloseConfirmCompatModal();
                    if (onForceEnable != null) onForceEnable();
                }, uiFont, style);
            UiKit.GhostButton(box.transform, "BtnCancel", new Vector3(110f * F, -130f, 0f), 148, 42, "取消", 19,
                Teal, Color.white, delegate { CloseConfirmCompatModal(); }, uiFont, style);
            Ngui.CleanHandlers();
        }

        static void CloseConfirmCompatModal()
        {
            if (confirmCompatModal != null) SafeDestroy(confirmCompatModal);
            confirmCompatModal = null;
        }

        static void UpdateBtnVisual()
        {
            if (btnUpdateObj == null) return;
            string pv;
            bool pending = UpdateCore.IsPendingRestart(ModRegistry.ModsDir, out pv);
            bool hasNew = UpdateUI.LastCheckResult != null && UpdateUI.LastCheckResult.HasUpdate;
            if (!hasNew && !pending)
            {
                string rem; bool remNew;
                if (UpdateCore.TryReadCachedRemoteVersion(ModRegistry.ModsDir, out rem, out remNew) && remNew)
                    hasNew = true;
            }
            string txt = pending ? "待重启生效" : (hasNew ? "发现新版本!" : "检查更新");
            Color col = pending ? new Color(0.55f, 0.96f, 0.62f) : (hasNew ? Gold : Color.white);
            Color bdr = pending ? new Color(0.35f, 0.85f, 0.55f) : (hasNew ? Gold : TealBright);
            if (btnUpdateLbl != null)
            {
                Ngui.SetText(btnUpdateLbl, txt);
                Ngui.SetColor(btnUpdateLbl, col);
            }
            Transform fr = btnUpdateObj.transform.Find("Frame");
            if (fr != null) UiKit.TintFrame(fr.gameObject, bdr);
        }

        static string OriginCn(string origin)
        {
            if (origin == "community") return "社区";
            if (origin == "third_party") return "三方";
            return "内置";
        }

        static string DisplayStatusCn(ModRecord r)
        {
            if (r != null && r.Compat != null)
            {
                if (r.Compat.Worst == CompatSeverity.Error) return "不兼容";
                if (r.Compat.Worst == CompatSeverity.Warn)
                    return (r.Status == "running" || r.Status == "linked") ? (r.StatusCn + "!") : "兼容注意";
            }
            return r != null ? r.StatusCn : "";
        }

        static Color DisplayStatusColor(ModRecord r)
        {
            if (r != null && r.Compat != null)
            {
                if (r.Compat.Worst == CompatSeverity.Error) return DangerText;
                if (r.Compat.Worst == CompatSeverity.Warn) return new Color(0.95f, 0.80f, 0.30f);
            }
            return StatusColor(r);
        }

        static float BuildCompatCardOffscreen(ModRecord r, Transform parent)
        {
            if (r == null || r.Compat == null || r.Compat.Findings.Count == 0) return 0f;
            CompatReport cr = r.Compat;
            bool isErr = cr.Worst == CompatSeverity.Error;
            bool isWarn = cr.Worst == CompatSeverity.Warn;
            string hdr = isErr ? "兼容性严重警告" : (isWarn ? "兼容性注意事项" : "来源与兼容提示");
            if (!r.IsGithubManaged) hdr += "（非 GitHub 托管三方 Mod）";

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < cr.Findings.Count; i++)
            {
                CompatFinding f = cr.Findings[i];
                if (i > 0) sb.Append('\n');
                string tag = f.Severity == CompatSeverity.Error ? "[严重] " : (f.Severity == CompatSeverity.Warn ? "[注意] " : "[提示] ");
                sb.Append(tag).Append(f.Summary);
                if (!string.IsNullOrEmpty(f.Detail)) sb.Append(" — ").Append(f.Detail);
            }

            float topY = RightH * 0.5f - 14f * Hv;
            int cardW = (int)(ClipW - 44f);
            GameObject card = Ngui.Node("CompatDiagCard", parent, new Vector3(-10f, 0f, 0f));
            object hl = Ngui.Label(Ngui.Node("Hdr", card.transform, new Vector3(-cardW * 0.5f + 16f, topY - 12f, 0f)),
                uiFont, hdr, 19, isErr ? DangerText : (isWarn ? Gold : TealBright), 6, "TopLeft", "Left", false, cardW - 32);
            Shadow(hl);
            object bl = Ngui.Label(Ngui.Node("Body", card.transform, new Vector3(-cardW * 0.5f + 16f, topY - 40f, 0f)),
                uiFont, sb.ToString(), 16, new Color(0.88f, 0.90f, 0.86f), 6, "TopLeft", "Left", true, cardW - 32);
            Ngui.Set(bl, "mEncoding", false);
            Ngui.ProcessLabel(bl);
            object bh = Ngui.Get(bl, "mHeight");
            int textH = bh is int && (int)bh >= 20 ? (int)bh : 20;
            int boxH = textH + 54;
            float centerY = topY - boxH * 0.5f;
            Color bgCol = isErr ? new Color(0.24f, 0.08f, 0.08f, 0.88f)
                : (isWarn ? new Color(0.22f, 0.17f, 0.06f, 0.86f) : new Color(0.06f, 0.16f, 0.22f, 0.82f));
            Color brdCol = isErr ? DangerBorder : (isWarn ? Gold : TealBright);
            UiKit.RoundSolid(card.transform, "Bg", new Vector3(0f, centerY, 0f), cardW, boxH, 10, bgCol, 3);
            UiKit.RoundFrame(card.transform, "Fr", new Vector3(0f, centerY, 0f), cardW, boxH, 10, 1, brdCol, 4);
            return boxH + 16f * Hv;
        }

        static void CloseImportDialog()
        {
            if (importDialog != null) SafeDestroy(importDialog);
            importDialog = null;
            importPathLabel = null;
            dialogParas.Clear();
        }

        public static string SetImportPath(string text)
        {
            if (importDialog == null) return "import dialog not open";
            importPath = text;
            if (importPathLabel != null) Ngui.SetText(importPathLabel, string.IsNullOrEmpty(text) ? "（未选择）" : text);
            return "import path set";
        }

        // ---------------------------------------------------------------- 左侧 Mod 列表

        static void RebuildModList(bool preserveScroll)
        {
            if (leftContent == null) return;
            float savedY = preserveScroll ? leftContent.transform.localPosition.y : 0f;

            leftContent.SetActive(false);
            Ngui.DepthOffset = DepthBase;
            DestroyAll(modNodes);
            modRows.Clear();
            List<ModRecord> all = ModRegistry.Scan();
            lastModCount = all.Count;
            lastExternalStamp = ModRegistry.ExternalStamp();

            int enabledCount = 0;
            for (int i = 0; i < all.Count; i++) if (all[i].Enabled) enabledCount++;
            if (leftCountLabel != null) Ngui.SetText(leftCountLabel, "（已启 " + enabledCount + " / 共 " + all.Count + "）");

            float cursorY = LeftH / 2f - 34f * Hv;
            bool dataGroupShown = false;

            for (int i = 0; i < all.Count; i++)
            {
                ModRecord r = all[i];
                string folder = r.Folder;
                bool isCore = ManagerState.IsCoreMod(folder);

                // 代码 Mod 与数据 Mod 之间插入柔和分组条
                if (r.Kind == "data" && !dataGroupShown)
                {
                    dataGroupShown = true;
                    cursorY -= 4f * Hv;
                    GameObject sep = Ngui.Node("DataGroupSep", leftContent.transform, new Vector3(0f, cursorY + 8f * Hv, 0f));
                    modNodes.Add(sep);
                    Solid(Ngui.Node("SepLineL", sep.transform, new Vector3(-310f * K, 0f, 0f)),
                        new Color(0.10f, 0.48f, 0.54f, 0.45f), (int)(220f * K), 1, 3);
                    Ngui.Label(Ngui.Node("SepLbl", sep.transform, new Vector3(-10f * K, 0f, 0f)), uiFont,
                        "数据 Mod（重合时高优先级胜）", 15, new Color(0.60f, 0.80f, 0.78f), 4, "Center", "Center", false, 0);
                    Solid(Ngui.Node("SepLineR", sep.transform, new Vector3(290f * K, 0f, 0f)),
                        new Color(0.10f, 0.48f, 0.54f, 0.45f), (int)(220f * K), 1, 3);
                    cursorY -= 40f * Hv;
                }

                ModRow row = new ModRow();
                row.Folder = folder;
                row.IsCore = isCore;
                row.BaseBg = (i % 2 == 0) ? RowEven : RowOdd;
                row.Node = Ngui.Node("ModRow" + i, leftContent.transform, new Vector3(0f, cursorY, 0f));
                modNodes.Add(row.Node);

                // 圆角整行交互底衬（点击任意空白选中 + Hover 提亮）
                GameObject rowBg = Ngui.Node("RowBg", row.Node.transform, new Vector3(-10f, 0f, 0f));
                row.BgRef = UiKit.RoundSolid(rowBg.transform, "Bg", Vector3.zero, (int)(ClipW - 44f), (int)(54f * Hv), 9, row.BaseBg, 2);
                Ngui.Box(rowBg, ClipW - 44f, 54f * Hv, style != null && style.Trigger);
                Ngui.Click(rowBg, delegate { SelectMod(folder); });
                WireScroll(rowBg, true);
                ModRow capturedRow = row;
                Ngui.HoverWire(rowBg, delegate(GameObject g, bool over)
                {
                    capturedRow.Hovered = over;
                    ApplyRowVisual(capturedRow);
                });

                // 选中态左侧金色圆润胶囊竖条
                row.SelAccent = UiKit.RoundSolid(row.Node.transform, "SelAccent", new Vector3(-ClipW * 0.5f + 22f, 0f, 0f), 6, (int)(38f * Hv), 3, Gold, 4).Root;
                row.SelAccent.SetActive(false);

                // 名称 + 胶囊徽章（核心 / 数据 / 混合 / 社区 / 三方）
                bool isCommunity = !isCore && r.Kind != "data" && r.Origin == "community";
                bool isThird = !isCore && r.Kind != "data" && r.Origin == "third_party";
                bool isHybrid = r.Kind == "hybrid";
                bool hasBadge = r.Kind == "data" || isCore || isThird || isCommunity || isHybrid;
                float nameW = hasBadge ? 270f * K : 334f * K;
                GameObject nm = Ngui.Node("Name", row.Node.transform, new Vector3(-426f * K, 0f, 0f));
                row.Name = Ngui.Label(nm, uiFont, r.Name, 23, Color.white, 5, "Left", "Left", false, 0);
                Shadow(row.Name);
                Ngui.Set(row.Name, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.Set(row.Name, "mWidth", (int)nameW);
                Ngui.Set(row.Name, "mHeight", 40);
                Ngui.MarkChanged(row.Name);
                Ngui.Box(nm, nameW, 44f, style != null && style.Trigger);
                BoxCollider nbc = nm.GetComponent<BoxCollider>();
                if (nbc != null) nbc.center = new Vector3(nameW * 0.5f, 0f, 0f);
                Ngui.Click(nm, delegate { SelectMod(folder); });
                WireScroll(nm, true);
                Ngui.HoverWire(nm, delegate(GameObject g, bool over)
                {
                    capturedRow.Hovered = over;
                    ApplyRowVisual(capturedRow);
                });

                if (hasBadge)
                {
                    string badgeText = "核心";
                    Color badgeBg = new Color(0.36f, 0.28f, 0.08f, 0.88f);
                    Color badgeBorder = Gold;
                    Color badgeTxt = new Color(1f, 0.92f, 0.64f);
                    if (r.Kind == "data")
                    {
                        badgeText = "数据";
                        badgeBg = new Color(0.05f, 0.30f, 0.36f, 0.88f);
                        badgeBorder = TealBright;
                        badgeTxt = new Color(0.78f, 0.97f, 0.97f);
                    }
                    else if (isHybrid)
                    {
                        badgeText = "混合";
                        badgeBg = new Color(0.18f, 0.22f, 0.38f, 0.90f);
                        badgeBorder = new Color(0.56f, 0.72f, 0.98f, 0.95f);
                        badgeTxt = new Color(0.86f, 0.92f, 1f);
                    }
                    else if (isCommunity)
                    {
                        badgeText = "社区";
                        badgeBg = new Color(0.08f, 0.26f, 0.22f, 0.88f);
                        badgeBorder = new Color(0.36f, 0.86f, 0.68f, 0.92f);
                        badgeTxt = new Color(0.80f, 0.98f, 0.90f);
                    }
                    else if (isThird)
                    {
                        badgeText = "三方";
                        badgeBg = new Color(0.10f, 0.22f, 0.34f, 0.88f);
                        badgeBorder = new Color(0.42f, 0.70f, 0.95f, 0.92f);
                        badgeTxt = new Color(0.82f, 0.92f, 1f);
                    }
                    GameObject bd = Ngui.Node("Badge", row.Node.transform, new Vector3(-118f * K, 0f, 0f));
                    UiKit.RoundSolid(bd.transform, "BdBg", Vector3.zero, (int)(56f * K), 24, 12, badgeBg, 4);
                    UiKit.RoundFrame(bd.transform, "BdFrame", Vector3.zero, (int)(56f * K), 24, 12, 1, badgeBorder, 5);
                    Ngui.Label(Ngui.Node("BdLbl", bd.transform, Vector3.zero), uiFont, badgeText, 14, badgeTxt, 6, "Center", "Center", false, 0);
                }

                // 启用复选框：核心模块使用不可点击的金色锁定勾选，禁止停用
                if (isCore)
                {
                    UiKit.LockedCheckBox(row.Node.transform, "ToggleLocked", new Vector3(-22f * K, 0f, 0f), 4);
                    row.Check = null;
                }
                else
                {
                    row.Check = CheckBox(row.Node.transform, "Toggle", new Vector3(-22f * K, 0f, 0f), r.Enabled, 4,
                        delegate
                        {
                            ModRecord x = ModRegistry.Find(folder);
                            if (x == null) return;
                            bool nextOn = !x.Enabled;
                            Action runToggle = delegate
                            {
                                if (x.Kind == "data" || x.Kind == "hybrid" || x.HasHybridData)
                                {
                                    string msg = x.Kind == "hybrid"
                                        ? (nextOn ? "正在启用混合 Mod 并重建数据视图…" : "正在停用混合 Mod 并重建数据视图…")
                                        : (nextOn ? "正在启用数据 Mod 并热重载数据表…" : "正在停用数据 Mod 并重建视图…");
                                    QueueDataOp(msg, delegate { feedback = ModOps.SetEnabled(folder, nextOn, true); });
                                    return;
                                }
                                feedback = ModOps.SetEnabled(folder, nextOn, true);
                                RefreshLabels();
                            };
                            if (nextOn && x.Compat != null && x.Compat.Worst == CompatSeverity.Error)
                            {
                                OpenConfirmCompatModal(x, runToggle);
                                return;
                            }
                            runToggle();
                        });
                    WireScroll(row.Check, true);
                }

                // 运行/链接状态
                GameObject st = Ngui.Node("Status", row.Node.transform, new Vector3(84f * K, 0f, 0f));
                row.Status = Ngui.Label(st, uiFont, DisplayStatusCn(r), 20, DisplayStatusColor(r), 5, "Center", "Center", false, 0);

                // 代码 Mod 加载顺序 ▲▼（核心模块固定首位，不显示顺序按钮）
                if (isCore)
                {
                    Ngui.Label(Ngui.Node("OrderFixed", row.Node.transform, new Vector3(215f * K, 0f, 0f)), uiFont,
                        "核心固定", 15, new Color(0.82f, 0.74f, 0.48f, 0.85f), 5, "Center", "Center", false, 0);
                }
                else if (r.Kind != "data")
                {
                    GameObject up = UiKit.GhostButton(row.Node.transform, "Up", new Vector3(194f * K, 0f, 0f), 32, 32, "▲", 15,
                        Teal, Gold, delegate { feedback = ModOps.Move(folder, "up"); RebuildModList(true); UpdateFeedbackUi(); }, uiFont, style);
                    WireScroll(up, true);
                    GameObject dn = UiKit.GhostButton(row.Node.transform, "Down", new Vector3(236f * K, 0f, 0f), 32, 32, "▼", 15,
                        Teal, Gold, delegate { feedback = ModOps.Move(folder, "down"); RebuildModList(true); UpdateFeedbackUi(); }, uiFont, style);
                    WireScroll(dn, true);
                }

                // 优先级（核心模块锁定显示“固定”）
                GameObject pr = Ngui.Node("Prio", row.Node.transform, new Vector3(344f * K, 0f, 0f));
                row.Prio = Ngui.Label(pr, uiFont, isCore ? "固定" : r.Priority.ToString(), isCore ? 16 : 20,
                    isCore ? new Color(0.82f, 0.74f, 0.48f, 0.85f) : new Color(0.88f, 0.90f, 0.88f), 5, "Center", "Center", false, 0);

                modRows.Add(row);
                cursorY -= RowStepL;
            }

            float contentH = (LeftH / 2f - cursorY) + 12f * Hv;
            leftMaxY = Mathf.Max(0f, contentH - LeftH);
            UiKit.SetScroll(leftContent, savedY, leftMaxY);
            RefreshSelection();
            leftContent.SetActive(true);
            SyncScrollBars();
            Ngui.CleanHandlers();
        }

        static void SelectMod(string folder)
        {
            if (string.Equals(selected, folder, StringComparison.OrdinalIgnoreCase) && !logView && detailJob == null) return;
            selected = folder;
            logView = false;
            RefreshSelection();
            RequestDetail(false, false);
        }

        static void ApplyRowVisual(ModRow row)
        {
            bool sel = string.Equals(row.Folder, selected, StringComparison.OrdinalIgnoreCase);
            Ngui.SetColor(row.Name, sel ? Gold : Color.white);
            if (row.SelAccent != null) row.SelAccent.SetActive(sel);
            if (row.BgRef != null)
            {
                Color c = sel ? RowSelected : (row.Hovered ? RowHover : row.BaseBg);
                row.BgRef.SetColor(c);
            }
        }

        static void RefreshSelection()
        {
            foreach (ModRow row in modRows) ApplyRowVisual(row);
        }

        static Color StatusColor(ModRecord r)
        {
            switch (r.Status)
            {
                case "running": return new Color(0.45f, 0.95f, 0.50f);
                case "linked": return new Color(0.45f, 0.95f, 0.50f);
                case "dormant":
                case "disabled":
                case "unlinked": return new Color(0.60f, 0.62f, 0.60f);
                case "unloaded": return new Color(0.95f, 0.80f, 0.30f);
                case "version-mismatch": return new Color(0.95f, 0.80f, 0.30f);
                default: return new Color(0.95f, 0.38f, 0.35f);
            }
        }

        // ---------------------------------------------------------------- 右侧详情 / 内存自适应页缓存 / 空页面 Loading 调度

        static void HideActiveDetail(bool forceDestroy)
        {
            if (activeDetailRoot == null) return;
            if (activeDetailIsCached && !forceDestroy)
            {
                activeDetailRoot.SetActive(false);
            }
            else
            {
                SafeDestroy(activeDetailRoot);
            }
            activeDetailRoot = null;
            activeDetailIsCached = false;
            cfgRows.Clear();
            detailNodes.Clear();
            logChunks.Clear();
            dataInfoRows.Clear();
        }

        static void CancelDetailJob()
        {
            if (detailJob == null) return;
            if (detailJob.PageRoot != null) SafeDestroy(detailJob.PageRoot);
            detailJob = null;
        }

        static void CancelPrewarmJob()
        {
            if (prewarmJob == null) return;
            if (prewarmJob.PageRoot != null) SafeDestroy(prewarmJob.PageRoot);
            prewarmJob = null;
        }

        static void EnforcePageCacheBudget(bool forcePoll)
        {
            MemHeadroom hr; bool allowPrewarm; bool keepPanel;
            int limit = ManagerConfig.EffectiveCacheBudget(forcePoll, out hr, out allowPrewarm, out keepPanel);
            if (!allowPrewarm) CancelPrewarmJob();

            if (limit <= 0)
            {
                if (pageCache.Count > 0)
                {
                    List<string> toDrop = new List<string>();
                    foreach (KeyValuePair<string, CachedCfgPage> kv in pageCache)
                    {
                        if (kv.Value.PageRoot == activeDetailRoot)
                        {
                            activeDetailIsCached = false;
                            toDrop.Add(kv.Key);
                        }
                        else
                        {
                            SafeDestroy(kv.Value.PageRoot);
                            toDrop.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < toDrop.Count; i++) pageCache.Remove(toDrop[i]);
                    prewarmAllDone = false;
                    Ngui.CleanHandlers();
                }
                return;
            }

            while (pageCache.Count > limit)
            {
                string victimKey = null;
                long oldest = long.MaxValue;
                foreach (KeyValuePair<string, CachedCfgPage> kv in pageCache)
                {
                    if (kv.Value.PageRoot == activeDetailRoot) continue;
                    if (kv.Value.LastAccessTick < oldest)
                    {
                        oldest = kv.Value.LastAccessTick;
                        victimKey = kv.Key;
                    }
                }
                if (victimKey == null) break;
                CachedCfgPage v = pageCache[victimKey];
                pageCache.Remove(victimKey);
                SafeDestroy(v.PageRoot);
                prewarmAllDone = false;
            }
        }

        static long SelectedConfigStamp(ModRecord r)
        {
            if (r == null || r.Kind == "data") return 0L;
            string cp = Path.Combine(r.Root, "config.txt");
            if (!File.Exists(cp)) return 0L;
            try
            {
                FileInfo fi = new FileInfo(cp);
                return fi.LastWriteTimeUtc.Ticks ^ (fi.Length * 397L);
            }
            catch { return 0L; }
        }

        static void UpdateMetaHeader(ModRecord r)
        {
            bool isData = r.Kind == "data";
            bool isCore = ManagerState.IsCoreMod(r.Folder);
            if (isData) logView = false;

            Ngui.SetText(tabCfgLabel, isData ? "数据详情" : "动态配置");
            Ngui.SetColor(tabCfgLabel, !logView ? Gold : new Color(0.66f, 0.70f, 0.68f));
            if (tabCfgBar != null) tabCfgBar.SetActive(!logView);
            if (btnLogObj != null) btnLogObj.SetActive(!isData);
            if (tabLogLabel != null) Ngui.SetColor(tabLogLabel, logView ? Gold : new Color(0.66f, 0.70f, 0.68f));
            if (tabLogBar != null) tabLogBar.SetActive(!isData && logView);
            if (logToolsObj != null) logToolsObj.SetActive(!isData && logView);
            if (btnHotkeysObj != null) btnHotkeysObj.SetActive(!(!isData && logView));

            Ngui.SetText(selNameLabel, r.Name + (r.Version.Length > 0 ? "  v" + r.Version : "") + " [" + OriginCn(r.Origin) + "]");
            string auText = r.Author.Length > 0 ? ("作者：" + r.Author) : "";
            if (!string.IsNullOrEmpty(r.Contributors))
                auText += (auText.Length > 0 ? " · 贡献：" : "贡献：") + r.Contributors;
            if (!string.IsNullOrEmpty(r.License))
                auText += (auText.Length > 0 ? " · " : "") + r.License;
            Ngui.SetText(authorLabel, auText);
            string descTxt = r.Description.Length > 0 ? r.Description : (isData ? "外部官方通道数据包（按优先级合并视图，源包只读）。" : "暂无简介");
            if (!string.IsNullOrEmpty(r.Homepage)) descTxt += "\n主页：" + r.Homepage;
            Ngui.SetText(descLabel, descTxt);
            Ngui.SetText(prioValLabel, r.Priority.ToString());
            if (prioMinusObj != null) prioMinusObj.SetActive(!isCore);
            if (prioPlusObj != null) prioPlusObj.SetActive(!isCore);
            if (prioValObj != null) prioValObj.SetActive(!isCore);
            if (prioLockedObj != null) prioLockedObj.SetActive(isCore);

            if (btnReloadObj != null) btnReloadObj.SetActive(!isData && r.Loaded);
            if (btnLoadObj != null) btnLoadObj.SetActive(!isData && !r.Loaded && r.HasPayload && r.Enabled);
            if (btnUninstallObj != null) btnUninstallObj.SetActive(!isCore && !isData && r.Origin == "third_party");
            if (btnManifestObj != null)
            {
                btnManifestObj.SetActive(!isCore);
                if (btnManifestLabel != null)
                {
                    Ngui.SetText(btnManifestLabel, isData ? "移除数据Mod" : (r.InManifest ? "移出清单" : "加入清单"));
                    Ngui.SetColor(btnManifestLabel, isData ? DangerText : Color.white);
                }
                Transform fr = btnManifestObj.transform.Find("Frame");
                if (fr != null) UiKit.TintFrame(fr.gameObject, isData ? DangerBorder : Teal);
            }
        }

        // 右侧切换总入口：命中缓存 <3ms 瞬切不闪 Loading；未命中当帧切空页面 + 青玉 Loading，分帧构建完毕后原子揭幕
        static void RequestDetail(bool preserveScroll, bool skipInitialDelay)
        {
            if (root == null || rightContent == null) return;
            Stopwatch sw = Stopwatch.StartNew();
            float savedY = preserveScroll ? rightContent.transform.localPosition.y : 0f;

            CancelDetailJob();

            List<ModRecord> all = ModRegistry.Scan();
            ModRecord r = null;
            for (int i = 0; i < all.Count; i++)
                if (string.Equals(all[i].Folder, selected, StringComparison.OrdinalIgnoreCase)) { r = all[i]; break; }
            if (r == null && all.Count > 0) { r = all[0]; selected = r.Folder; RefreshSelection(); }
            if (r == null)
            {
                HideActiveDetail(false);
                SetLoading(rightLoading, false, null, false);
                Ngui.SetText(selNameLabel, "（没有发现任何 Mod）");
                Ngui.SetText(authorLabel, "");
                Ngui.SetText(descLabel, "");
                return;
            }

            UpdateMetaHeader(r);
            lastSelectedCfgStamp = SelectedConfigStamp(r);

            bool isData = r.Kind == "data";

            // 1. 代码 Mod 配置页命中缓存 -> <3ms 零重建零 Loading 瞬切！
            if (!logView && !isData)
            {
                CachedCfgPage cached;
                if (pageCache.TryGetValue(r.Folder, out cached) && cached != null && cached.PageRoot != null)
                {
                    long curSchema = ConfigSchema.SchemaStamp(r.Root);
                    if (cached.SchemaStamp == curSchema)
                    {
                        HideActiveDetail(false);
                        SetLoading(rightLoading, false, null, false);
                        activeDetailRoot = cached.PageRoot;
                        activeDetailIsCached = true;
                        cached.LastAccessTick = ++cacheClock;
                        cfgRows.Clear();
                        cfgRows.AddRange(cached.Rows);
                        SyncCfgRowsValues(r);
                        activeDetailRoot.SetActive(true);
                        rightMaxY = Mathf.Max(0f, cached.ContentHeight - RightH);
                        UiKit.SetScroll(rightContent, savedY, rightMaxY);
                        SyncScrollBars();
                        cacheHits++;
                        lastDetailMs = (float)sw.Elapsed.TotalMilliseconds;
                        if (ManagerConfig.Verbose)
                            Log.Line("detail cache HIT: " + r.Folder + " (" + cfgRows.Count + " rows) in " + lastDetailMs.ToString("F2", CultureInfo.InvariantCulture) + "ms");
                        return;
                    }
                    else
                    {
                        pageCache.Remove(r.Folder);
                        SafeDestroy(cached.PageRoot);
                    }
                }
            }

            // 2. 未命中缓存 / 日志 Tab / 数据 Mod：当帧立即隐藏旧页（干净空页面）+ 显示上下文青玉 Loading
            cacheMisses++;
            HideActiveDetail(false);

            string loadingMsg = logView
                ? ("正在读取「" + r.Name + "」运行日志…")
                : (isData ? ("正在统计「" + r.Name + "」数据裁决…") : ("正在加载「" + r.Name + "」配置…"));
            SetLoading(rightLoading, true, loadingMsg, false);
            rightMaxY = 0f;
            UiKit.SetScroll(rightContent, 0f, 0f);
            SyncScrollBars();

            DetailBuildJob job = new DetailBuildJob();
            job.Seq = ++detailJobSeq;
            job.Record = r;
            job.IsLog = logView;
            job.IsData = isData;
            job.PreserveScroll = preserveScroll;
            job.SavedScrollY = savedY;
            job.SkipFirstFrame = !skipInitialDelay;
            job.WallTimer = sw;

            // 若目标 Mod 正好处于后台微预热中途，直接接管已建好的行，零浪费！
            if (!logView && !isData && prewarmJob != null &&
                string.Equals(prewarmJob.Record.Folder, r.Folder, StringComparison.OrdinalIgnoreCase))
            {
                job.Initialized = true;
                job.PageRoot = prewarmJob.PageRoot;
                job.Rows = prewarmJob.Rows;
                job.Keys = prewarmJob.Keys;
                job.Schema = prewarmJob.Schema;
                job.Kv = prewarmJob.Kv;
                job.SchemaStamp = prewarmJob.SchemaStamp;
                job.NextRowIdx = prewarmJob.NextRowIdx;
                job.CompatH = prewarmJob.CompatH;
                job.RowsHost = prewarmJob.RowsHost;
                prewarmJob = null;
            }
            detailJob = job;
        }

        static void TickDetailJob(bool flushAll)
        {
            if (detailJob == null) return;
            DetailBuildJob job = detailJob;
            if (!flushAll && job.SkipFirstFrame)
            {
                job.SkipFirstFrame = false;
                return;
            }

            Ngui.DepthOffset = DepthBase;

            // 日志视图：在隐藏容器内一次性构建 + 离屏 ProcessLabel 算完真实高度 + 滚到底部 -> 原子揭幕
            if (job.IsLog)
            {
                GameObject logRoot = Ngui.Node("LogPage_" + job.Record.Folder, rightContent.transform, Vector3.zero);
                logRoot.SetActive(false);
                float totalH = BuildLogChunksOffscreen(job.Record.Folder, logRoot.transform);
                detailJob = null;
                activeDetailRoot = logRoot;
                activeDetailIsCached = false;
                rightMaxY = Mathf.Max(0f, totalH - RightH);
                float targetY = job.PreserveScroll ? job.SavedScrollY : rightMaxY;
                UiKit.SetScroll(rightContent, targetY, rightMaxY);
                SetLoading(rightLoading, false, null, false);
                logRoot.SetActive(true);
                SyncScrollBars();
                Ngui.CleanHandlers();
                lastDetailMs = (float)job.WallTimer.Elapsed.TotalMilliseconds;
                return;
            }

            // 数据 Mod 详情页：隐藏容器内构建 + 缓存 MergeInfo + 离屏 ProcessLabel 一步定坐标 -> 原子揭幕
            if (job.IsData)
            {
                GameObject dataRoot = Ngui.Node("DataPage_" + job.Record.Folder, rightContent.transform, Vector3.zero);
                dataRoot.SetActive(false);
                float totalH = BuildDataInfoOffscreen(job.Record, dataRoot.transform);
                detailJob = null;
                activeDetailRoot = dataRoot;
                activeDetailIsCached = false;
                rightMaxY = Mathf.Max(0f, totalH - RightH);
                UiKit.SetScroll(rightContent, job.PreserveScroll ? job.SavedScrollY : 0f, rightMaxY);
                SetLoading(rightLoading, false, null, false);
                dataRoot.SetActive(true);
                SyncScrollBars();
                Ngui.CleanHandlers();
                lastDetailMs = (float)job.WallTimer.Elapsed.TotalMilliseconds;
                return;
            }

            // 代码 Mod 配置页：隐藏容器内按 14ms 单帧预算分片构建，全部建完后原子揭幕并按内存预算入缓存
            if (!job.Initialized)
            {
                InitCodeDetailJob(job);
            }

            Stopwatch frameSw = Stopwatch.StartNew();
            if (job.Keys.Count == 0)
            {
                Transform emptyParent = job.RowsHost != null ? job.RowsHost : job.PageRoot.transform;
                GameObject empty = Ngui.Node("EmptyCfg", emptyParent, new Vector3(0f, RightH * 0.5f - 80f * Hv, 0f));
                Ngui.Label(empty, uiFont, "此 Mod 暂无可调配置项", 22, new Color(0.65f, 0.70f, 0.68f), 5, "Center", "Center", false, 0);
            }
            else
            {
                Transform rowParent = job.RowsHost != null ? job.RowsHost : job.PageRoot.transform;
                while (job.NextRowIdx < job.Keys.Count)
                {
                    CfgRow row = BuildOneConfigRow(job.Record.Folder, rowParent, job.NextRowIdx,
                        job.Keys[job.NextRowIdx], job.Schema, job.Kv);
                    job.Rows.Add(row);
                    job.NextRowIdx++;
                    if (!flushAll && frameSw.ElapsedMilliseconds >= 14 && job.NextRowIdx < job.Keys.Count)
                        return; // 超出单帧 14ms 预算：保持空页面 + Loading 旋转，下帧继续
                }
            }

            // 全部行就绪 -> 按内存预算存入 LRU 缓存并原子显示
            float contentH = job.CompatH + (job.Keys.Count == 0 ? (job.CompatH > 0f ? 110f * Hv : RightH) : (job.Keys.Count * RowStepR + 24f * Hv));
            detailJob = null;

            MemHeadroom hr; bool allowPrewarm; bool keepPanel;
            int limit = ManagerConfig.EffectiveCacheBudget(false, out hr, out allowPrewarm, out keepPanel);
            bool storeCache = limit > 0;
            if (storeCache)
            {
                CachedCfgPage cp = new CachedCfgPage();
                cp.Folder = job.Record.Folder;
                cp.PageRoot = job.PageRoot;
                cp.Rows.AddRange(job.Rows);
                cp.ContentHeight = contentH;
                cp.SchemaStamp = job.SchemaStamp;
                cp.LastAccessTick = ++cacheClock;
                pageCache[job.Record.Folder] = cp;
            }

            activeDetailRoot = job.PageRoot;
            activeDetailIsCached = storeCache;
            cfgRows.Clear();
            cfgRows.AddRange(job.Rows);

            if (storeCache) EnforcePageCacheBudget(false);

            rightMaxY = Mathf.Max(0f, contentH - RightH);
            UiKit.SetScroll(rightContent, job.PreserveScroll ? job.SavedScrollY : 0f, rightMaxY);
            SetLoading(rightLoading, false, null, false);
            activeDetailRoot.SetActive(true);
            SyncScrollBars();
            Ngui.CleanHandlers();
            lastDetailMs = (float)job.WallTimer.Elapsed.TotalMilliseconds;
            if (ManagerConfig.Verbose)
                Log.Line("detail built: " + job.Record.Folder + " (" + job.Keys.Count + " rows, cached=" + storeCache + ") in " +
                         lastDetailMs.ToString("F1", CultureInfo.InvariantCulture) + "ms");
        }

        static void InitCodeDetailJob(DetailBuildJob job)
        {
            job.Initialized = true;
            job.PageRoot = Ngui.Node("CfgPage_" + job.Record.Folder, rightContent.transform, Vector3.zero);
            job.PageRoot.SetActive(false);
            job.CompatH = BuildCompatCardOffscreen(job.Record, job.PageRoot.transform);
            job.RowsHost = Ngui.Node("RowsHost", job.PageRoot.transform, new Vector3(0f, -job.CompatH, 0f)).transform;
            job.Rows = new List<CfgRow>();
            job.Kv = ReadKv(job.Record);
            job.Schema = ConfigSchema.Read(job.Record.Root);
            job.SchemaStamp = ConfigSchema.SchemaStamp(job.Record.Root);
            job.Keys = new List<string>();
            for (int i = 0; i < job.Schema.Count; i++) job.Keys.Add(job.Schema[i].Key);
            foreach (KeyValuePair<string, string> pair in job.Kv)
                if (!job.Keys.Contains(pair.Key)) job.Keys.Add(pair.Key);
            job.NextRowIdx = 0;
        }

        // 充裕内存档空闲微预热：F9 打开闲置时每帧 <=6ms 悄悄预建未缓存代码 Mod 配置页，交互零感知
        static void TickIdlePrewarm(float now)
        {
            if (prewarmAllDone || demoLoadingActive || importDialog != null) return;
            if (detailJob != null || dataOpJob != null || pendingInitialLoad) return;
            if (now < nextPrewarmTick) return;
            nextPrewarmTick = now + 0.08f;

            MemHeadroom hr; bool allowPrewarm; bool keepPanel;
            int limit = ManagerConfig.EffectiveCacheBudget(false, out hr, out allowPrewarm, out keepPanel);
            if (!allowPrewarm || limit <= 0 || pageCache.Count >= limit) return;

            if (prewarmJob == null)
            {
                ModRecord target = PickNextPrewarmTarget();
                if (target == null)
                {
                    prewarmAllDone = true;
                    return;
                }
                PrewarmJob pj = new PrewarmJob();
                pj.Record = target;
                pj.PageRoot = Ngui.Node("CfgPage_" + target.Folder, rightContent.transform, Vector3.zero);
                pj.PageRoot.SetActive(false);
                pj.CompatH = BuildCompatCardOffscreen(target, pj.PageRoot.transform);
                pj.RowsHost = Ngui.Node("RowsHost", pj.PageRoot.transform, new Vector3(0f, -pj.CompatH, 0f)).transform;
                pj.Rows = new List<CfgRow>();
                pj.Kv = ReadKv(target);
                pj.Schema = ConfigSchema.Read(target.Root);
                pj.SchemaStamp = ConfigSchema.SchemaStamp(target.Root);
                pj.Keys = new List<string>();
                for (int i = 0; i < pj.Schema.Count; i++) pj.Keys.Add(pj.Schema[i].Key);
                foreach (KeyValuePair<string, string> pair in pj.Kv)
                    if (!pj.Keys.Contains(pair.Key)) pj.Keys.Add(pair.Key);
                pj.NextRowIdx = 0;
                prewarmJob = pj;
            }

            Ngui.DepthOffset = DepthBase;
            Stopwatch sw = Stopwatch.StartNew();
            if (prewarmJob.Keys.Count == 0)
            {
                Transform emptyParent = prewarmJob.RowsHost != null ? prewarmJob.RowsHost : prewarmJob.PageRoot.transform;
                GameObject empty = Ngui.Node("EmptyCfg", emptyParent, new Vector3(0f, RightH * 0.5f - 80f * Hv, 0f));
                Ngui.Label(empty, uiFont, "此 Mod 暂无可调配置项", 22, new Color(0.65f, 0.70f, 0.68f), 5, "Center", "Center", false, 0);
            }
            else
            {
                Transform rowParent = prewarmJob.RowsHost != null ? prewarmJob.RowsHost : prewarmJob.PageRoot.transform;
                while (prewarmJob.NextRowIdx < prewarmJob.Keys.Count)
                {
                    CfgRow row = BuildOneConfigRow(prewarmJob.Record.Folder, rowParent, prewarmJob.NextRowIdx,
                        prewarmJob.Keys[prewarmJob.NextRowIdx], prewarmJob.Schema, prewarmJob.Kv);
                    prewarmJob.Rows.Add(row);
                    prewarmJob.NextRowIdx++;
                    if (sw.ElapsedMilliseconds >= 6 && prewarmJob.NextRowIdx < prewarmJob.Keys.Count)
                        return;
                }
            }

            CachedCfgPage cp = new CachedCfgPage();
            cp.Folder = prewarmJob.Record.Folder;
            cp.PageRoot = prewarmJob.PageRoot;
            cp.Rows.AddRange(prewarmJob.Rows);
            cp.ContentHeight = prewarmJob.CompatH + (prewarmJob.Keys.Count == 0 ? (prewarmJob.CompatH > 0f ? 110f * Hv : RightH) : (prewarmJob.Keys.Count * RowStepR + 24f * Hv));
            cp.SchemaStamp = prewarmJob.SchemaStamp;
            cp.LastAccessTick = ++cacheClock;
            pageCache[prewarmJob.Record.Folder] = cp;
            string doneName = prewarmJob.Record.Folder;
            int doneRows = prewarmJob.Keys.Count;
            prewarmJob = null;
            if (ManagerConfig.Verbose)
                Log.Line("idle prewarm cached: " + doneName + " (" + doneRows + " rows, cache=" + pageCache.Count + "/" + limit + ")");
        }

        // 优先预热配置行最多的代码 Mod（如 PerfBoost / AutoMiniGame），让最重页面也能首次即瞬切
        static ModRecord PickNextPrewarmTarget()
        {
            List<ModRecord> all = ModRegistry.Scan();
            ModRecord best = null;
            int bestScore = -1;
            for (int i = 0; i < all.Count; i++)
            {
                ModRecord r = all[i];
                if (r.Kind == "data") continue;
                if (pageCache.ContainsKey(r.Folder)) continue;
                if (string.Equals(r.Folder, selected, StringComparison.OrdinalIgnoreCase)) continue;
                int score = ConfigSchema.Read(r.Root).Count;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = r;
                }
            }
            return best;
        }

        // ---------------------------------------------------------------- 分块日志视图（离屏 ProcessLabel 一步排版，零次帧跳排）

        static float BuildLogChunksOffscreen(string folder, Transform parent)
        {
            string raw = ModOps.LogTail(folder, ManagerConfig.LogLines) ?? "";
            string[] lines = raw.Replace("\r\n", "\n").Split('\n');

            const int MaxLinesPerChunk = 18;
            const int MaxCharsPerChunk = 2200;
            StringBuilder buf = new StringBuilder();
            int chunkLines = 0;
            int chunkIndex = 0;
            float y = RightH * 0.5f - 20f * Hv;
            int textW = (int)(ClipW - 86f);

            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (chunkLines > 0 && (chunkLines >= MaxLinesPerChunk || buf.Length + ln.Length > MaxCharsPerChunk))
                {
                    AddLogChunkOffscreen(parent, buf.ToString(), chunkIndex++, ref y, textW);
                    buf.Length = 0;
                    chunkLines = 0;
                }
                if (chunkLines > 0) buf.Append('\n');
                buf.Append(ln);
                chunkLines++;
            }
            if (buf.Length > 0 || chunkIndex == 0)
            {
                AddLogChunkOffscreen(parent, buf.Length > 0 ? buf.ToString() : "（日志为空）", chunkIndex++, ref y, textW);
            }
            return (RightH * 0.5f - y) + 28f * Hv;
        }

        static void AddLogChunkOffscreen(Transform parent, string text, int idx, ref float y, int width)
        {
            GameObject node = Ngui.Node("LogChunk" + idx, parent, new Vector3(-426f * K, y, 0f));
            object lbl = Ngui.Label(node, uiFont, text, 16, new Color(0.84f, 0.87f, 0.82f), 5, "TopLeft", "Left", true, width);
            Ngui.Set(lbl, "mEncoding", false);
            Ngui.ProcessLabel(lbl);
            object h = Ngui.Get(lbl, "mHeight");
            int hh = h is int && (int)h > 0 ? (int)h : 24;
            logChunks.Add(lbl);
            y -= hh + 6f;
        }

        // ---------------------------------------------------------------- 单行配置控件构建（供分帧构建与空闲微预热共用）

        static CfgRow BuildOneConfigRow(string folder, Transform parent, int j, string key, List<ConfigField> schema, Dictionary<string, string> kv)
        {
            ConfigField f = ConfigSchema.Find(schema, key);
            string val;
            if (!kv.TryGetValue(key, out val)) val = f != null ? f.Default : "";
            float y = RightH * 0.5f - 32f * Hv - j * RowStepR;

            CfgRow row = new CfgRow();
            row.Key = key;
            row.Field = f;
            row.Node = Ngui.Node("CfgRow" + j, parent, new Vector3(0f, y, 0f));

            // 单 UITexture 原生 Sliced 圆角底衬 + Hover 提亮
            Color baseRowCol = (j % 2 == 0) ? RowEven : RowOdd;
            GameObject rbg = Ngui.Node("RowBg", row.Node.transform, new Vector3(-10f, 0f, 0f));
            RoundRef rbgRef = UiKit.RoundSolid(rbg.transform, "Bg", Vector3.zero, (int)(ClipW - 44f), (int)(50f * Hv), 8, baseRowCol, 2);
            Ngui.Box(rbg, ClipW - 44f, 50f * Hv, style != null && style.Trigger);
            UiKit.AddRoundHover(rbg, rbgRef, baseRowCol, RowHover, null, Color.clear, Color.clear);
            WireScroll(rbg, false);

            // 圆形脏值小金点（偏离默认值时点亮）
            row.DirtyDot = Ngui.Node("DirtyDot", row.Node.transform, new Vector3(-438f * K, 0f, 0f));
            UiKit.Circle(row.DirtyDot, Gold, 8, 6);

            // 识别子选项前缀 └ / ├：树状缩进 + 左侧青色竖引导线 + 柔和字色
            string rawLabel = f != null ? f.Label : key;
            bool isSub = rawLabel.StartsWith("└") || rawLabel.StartsWith("├");
            float labelX = isSub ? -404f * K : -426f * K;
            int labelW = isSub ? (int)(342f * K) : (int)(364f * K);
            int labelSize = isSub ? 20 : 23;
            Color labelCol = isSub ? new Color(0.82f, 0.90f, 0.88f) : Color.white;

            if (isSub)
            {
                Solid(Ngui.Node("SubGuide", row.Node.transform, new Vector3(-418f * K, 0f, 0f)),
                    new Color(0.08f, 0.52f, 0.58f, 0.55f), 2, (int)(54f * Hv), 4);
            }

            GameObject kl = Ngui.Node("Key", row.Node.transform, new Vector3(labelX, 0f, 0f));
            object kll = Ngui.Label(kl, uiFont, rawLabel, labelSize, labelCol, 5, "Left", "Left", false, 0);
            Shadow(kll);
            Ngui.Set(kll, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.Set(kll, "mWidth", labelW);
            Ngui.Set(kll, "mHeight", 40);
            Ngui.MarkChanged(kll);

            // 控件列统一左/右对齐基线（bool / int·float / enum / color / string 全部严格左齐于 ctrlLeft，
            // 非 bool 控件右侧统一对齐至 ctrlRight，紧邻 [重置] 按钮左侧留 19px 呼吸间距）
            float ctrlLeft = -28f * K;
            float ctrlRight = 312f * K;
            float ctrlSpan = ctrlRight - ctrlLeft;

            string type = f != null ? f.Type : "string";
            if (type == "bool")
            {
                bool on = ConfigFile.IsOn(val);
                // 40x40 复选框纹理内可见圆角方框半宽约 16px，中心置 ctrlLeft+16 使其左边框与其它控件严格齐平
                row.Check = CheckBox(row.Node.transform, "Toggle", new Vector3(ctrlLeft + 16f, 0f, 0f), on, 4,
                    delegate
                    {
                        ModRecord x = ModRegistry.Find(folder);
                        if (x == null) return;
                        Dictionary<string, string> cur = ReadKv(x);
                        string v;
                        bool now = cur.TryGetValue(key, out v) ? ConfigFile.IsOn(v) : (f != null && ConfigFile.IsOn(f.Default));
                        feedback = ModOps.SetConfig(folder, key, now ? "0" : "1");
                        RefreshSingleConfigRow(folder, key);
                    });
                WireScroll(row.Check, false);
                GameObject sl = Ngui.Node("StateLbl", row.Node.transform, new Vector3(ctrlLeft + 46f, 0f, 0f));
                row.ValueLabel = Ngui.Label(sl, uiFont, on ? "开" : "关", 22, on ? StateOn : StateOff, 5, "Left", "Left", false, 0);
            }
            else if (type == "int" || type == "float")
            {
                const float btnW = 34f;
                float valW = 72f * K;
                float miCenter = ctrlLeft + btnW * 0.5f;
                float valCenter = ctrlLeft + btnW + valW * 0.5f;
                float piCenter = ctrlLeft + btnW + valW + btnW * 0.5f;

                GameObject mi = UiKit.GhostButton(row.Node.transform, "Minus", new Vector3(miCenter, 0f, 0f), (int)btnW, 34, "−", 20,
                    Teal, Color.white, delegate { StepValue(folder, key, f, -1); }, uiFont, style);
                WireScroll(mi, false);

                GameObject vn = Ngui.Node("Val", row.Node.transform, new Vector3(valCenter, 0f, 0f));
                row.ValueLabel = Ngui.Label(vn, uiFont, val, 22, Color.white, 5, "Center", "Center", false, 0);
                Ngui.Set(row.ValueLabel, "mWidth", (int)valW);
                Ngui.Set(row.ValueLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.MarkChanged(row.ValueLabel);

                GameObject pi = UiKit.GhostButton(row.Node.transform, "Plus", new Vector3(piCenter, 0f, 0f), (int)btnW, 34, "+", 20,
                    Teal, Color.white, delegate { StepValue(folder, key, f, 1); }, uiFont, style);
                WireScroll(pi, false);

                float sliderLeft = ctrlLeft + btnW * 2f + valW + 14f * K;
                float trackW = Mathf.Max(80f, ctrlRight - sliderLeft);
                float sliderCenter = (sliderLeft + ctrlRight) * 0.5f;
                UiKit.SliderRef slider = UiKit.InkSlider(row.Node.transform, "Strip", new Vector3(sliderCenter, 0f, 0f),
                    (int)trackW, 4);
                row.Slider = slider;
                SetFill(row, val, f);

                GameObject strip = slider.Root;
                Ngui.Box(strip, trackW + 14f, 34f, style != null && style.Trigger);
                UiKit.SliderRef capturedSlider = slider;
                Action applySlider = delegate
                {
                    ApplySliderFromPointer(folder, key, f, capturedSlider);
                };
                Ngui.Click(strip, delegate { applySlider(); });
                Ngui.DragWire(strip, delegate { applySlider(); });
                Ngui.Scroll(strip, delegate(GameObject g, float d) { ScrollBy(rightContent, -d * 300f, rightMaxY); });
            }
            else if (type == "enum")
            {
                const float btnW = 34f;
                const float gap = 8f;
                GameObject prev = UiKit.GhostButton(row.Node.transform, "Prev", new Vector3(ctrlLeft + btnW * 0.5f, 0f, 0f), (int)btnW, 36, "◀", 15,
                    Teal, Gold, delegate { CycleEnum(folder, key, f, -1); }, uiFont, style);
                WireScroll(prev, false);

                int cyW = (int)Mathf.Max(120f, ctrlSpan - (btnW + gap) * 2f);
                GameObject cy = Ngui.Node("Cycle", row.Node.transform, new Vector3((ctrlLeft + ctrlRight) * 0.5f, 0f, 0f));
                Color cyBgNorm = new Color(0.03f, 0.08f, 0.11f, 0.72f);
                Color cyBgHov = new Color(0.08f, 0.24f, 0.29f, 0.88f);
                RoundRef cyBg = UiKit.RoundSolid(cy.transform, "Bg", Vector3.zero, cyW, 36, 8, cyBgNorm, 4);
                RoundRef cyFr = UiKit.RoundFrame(cy.transform, "CycleFrame", Vector3.zero, cyW, 36, 8, 2, Teal, 5);
                Ngui.Box(cy, cyW, 36, style != null && style.Trigger);
                Ngui.Click(cy, delegate { CycleEnum(folder, key, f, 1); });
                UiKit.AddRoundHover(cy, cyBg, cyBgNorm, cyBgHov, cyFr, Teal, TealBright);
                WireScroll(cy, false);
                GameObject cyl = Ngui.Node("CycleLbl", cy.transform, Vector3.zero);
                row.ValueLabel = Ngui.Label(cyl, uiFont, val, 20, Color.white, 6, "Center", "Center", false, 0);
                Ngui.Set(row.ValueLabel, "mWidth", cyW - 14);
                Ngui.Set(row.ValueLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.MarkChanged(row.ValueLabel);

                GameObject next = UiKit.GhostButton(row.Node.transform, "Next", new Vector3(ctrlRight - btnW * 0.5f, 0f, 0f), (int)btnW, 36, "▶", 15,
                    Teal, Gold, delegate { CycleEnum(folder, key, f, 1); }, uiFont, style);
                WireScroll(next, false);
            }
            else if (type == "color")
            {
                const float swW = 36f;
                const float gap = 10f;
                GameObject sw = Ngui.Node("Swatch", row.Node.transform, new Vector3(ctrlLeft + swW * 0.5f, 0f, 0f));
                row.SwatchRef = UiKit.RoundSolid(sw.transform, "SwatchBg", Vector3.zero, 32, 32, 8, ParseHexColor(val), 4);
                UiKit.RoundFrame(sw.transform, "SwatchFrame", Vector3.zero, (int)swW, 36, 8, 2, Teal, 5);

                float inLeft = ctrlLeft + swW + gap;
                int inW = (int)Mathf.Max(120f, ctrlRight - inLeft);
                GameObject vn = Ngui.Node("Val", row.Node.transform, new Vector3((inLeft + ctrlRight) * 0.5f, 0f, 0f));
                UiKit.RoundSolid(vn.transform, "ValBg", Vector3.zero, inW, 36, 8, new Color(0.02f, 0.04f, 0.05f, 0.92f), 4);
                RoundRef vfr = UiKit.RoundFrame(vn.transform, "ValFrame", Vector3.zero, inW, 36, 8, 2, Teal, 5);
                GameObject vl = Ngui.Node("ValLbl", vn.transform, Vector3.zero);
                row.ValueLabel = Ngui.Label(vl, uiFont, val, 21, Color.white, 6, "Center", "Center", false, 0);
                row.Input = Ngui.Input(vn, row.ValueLabel, "None", 16);
                Ngui.Box(vn, inW, 36, style != null && style.Trigger);
                UiKit.AddRoundHover(vn, null, Color.clear, Color.clear, vfr, Teal, TealBright);
                WireScroll(vn, false);
            }
            else if (type == "hotkey")
            {
                string actionId = f != null ? f.Default : key;
                val = HotkeyClient.GetDisplay(actionId);
                bool hkDirty = HotkeyClient.IsDirty(actionId);
                const float editBtnW = 74f;
                const float gap = 8f;
                int pillW = (int)Mathf.Max(120f, ctrlSpan - editBtnW - gap);
                float pillCx = ctrlLeft + pillW * 0.5f;

                GameObject pill = Ngui.Node("KeyPill", row.Node.transform, new Vector3(pillCx, 0f, 0f));
                UiKit.RoundSolid(pill.transform, "Bg", Vector3.zero, pillW, 36, 8, new Color(0.025f, 0.075f, 0.095f, 0.88f), 4);
                row.KeyFrameRef = UiKit.RoundFrame(pill.transform, "Fr", Vector3.zero, pillW, 36, 8, 2, hkDirty ? Gold : Teal, 5);
                row.ValueLabel = Ngui.Label(Ngui.Node("KeyLbl", pill.transform, Vector3.zero), uiFont, val, 19, Color.white, 6, "Center", "Center", false, 0);
                Ngui.Set(row.ValueLabel, "mEncoding", false);
                Ngui.Set(row.ValueLabel, "mWidth", pillW - 14);
                Ngui.Set(row.ValueLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.MarkChanged(row.ValueLabel);
                Ngui.Box(pill, pillW, 36, style != null && style.Trigger);
                Ngui.Click(pill, delegate { HotkeyClient.OpenUI(actionId); });
                WireScroll(pill, false);

                GameObject editBtn = UiKit.GhostButton(row.Node.transform, "EditKey",
                    new Vector3(ctrlRight - editBtnW * 0.5f, 0f, 0f), (int)editBtnW, 36, "修改", 18,
                    Teal, Gold, delegate { HotkeyClient.OpenUI(actionId); }, uiFont, style);
                WireScroll(editBtn, false);
            }
            else
            {
                int inW = (int)Mathf.Max(140f, ctrlSpan);
                GameObject vn = Ngui.Node("Val", row.Node.transform, new Vector3((ctrlLeft + ctrlRight) * 0.5f, 0f, 0f));
                UiKit.RoundSolid(vn.transform, "ValBg", Vector3.zero, inW, 36, 8, new Color(0.02f, 0.04f, 0.05f, 0.92f), 4);
                RoundRef vfr = UiKit.RoundFrame(vn.transform, "ValFrame", Vector3.zero, inW, 36, 8, 2, Teal, 5);
                GameObject vl = Ngui.Node("ValLbl", vn.transform, Vector3.zero);
                row.ValueLabel = Ngui.Label(vl, uiFont, val, 21, Color.white, 6, "Center", "Center", false, 0);
                row.Input = Ngui.Input(vn, row.ValueLabel, "None", 64);
                Ngui.Box(vn, inW, 36, style != null && style.Trigger);
                UiKit.AddRoundHover(vn, null, Color.clear, Color.clear, vfr, Teal, TealBright);
                WireScroll(vn, false);
            }

            if (type != "bool")
            {
                int rw = (int)(82f * K);
                GameObject rb = Ngui.Node("Reset", row.Node.transform, new Vector3(372f * K, 0f, 0f));
                Color rBgNorm = new Color(0.03f, 0.08f, 0.11f, 0.62f);
                Color rBgHov = new Color(0.08f, 0.24f, 0.29f, 0.88f);
                RoundRef rBg = UiKit.RoundSolid(rb.transform, "Bg", Vector3.zero, rw, 34, 8, rBgNorm, 4);
                RoundRef rFr = UiKit.RoundFrame(rb.transform, "ResetFrame", Vector3.zero, rw, 34, 8, 2, Teal, 5);
                object rLbl = Ngui.Label(Ngui.Node("ResetLbl", rb.transform, Vector3.zero), uiFont, "重置", 18, Color.white, 6, "Center", "Center", false, 0);
                Ngui.Box(rb, rw, 34, style != null && style.Trigger);
                Ngui.Click(rb, delegate { feedback = ModOps.ResetConfig(folder, key); RefreshSingleConfigRow(folder, key); });
                WireScroll(rb, false);

                row.ResetBtn = rb;
                row.ResetFrameRef = rFr;
                row.ResetLabel = rLbl;

                CfgRow capturedCfg = row;
                Ngui.HoverWire(rb, delegate(GameObject g, bool over)
                {
                    bool dirty = capturedCfg.DirtyDot != null && capturedCfg.DirtyDot.activeSelf;
                    rBg.SetColor(over ? rBgHov : rBgNorm);
                    rFr.SetColor(over ? (dirty ? Gold : TealBright) : (dirty ? Teal : DimBorder));
                });
            }

            UpdateDirtyVisual(row, val);
            return row;
        }

        static bool IsDirty(ConfigField f, string val)
        {
            if (f == null) return false;
            if (f.Type == "hotkey") return HotkeyClient.IsDirty(f.Default);
            if (string.IsNullOrEmpty(f.Default)) return false;
            string a = (val ?? "").Trim();
            string b = f.Default.Trim();
            if (f.Type == "bool") return ConfigFile.IsOn(a) != ConfigFile.IsOn(b);
            if (f.Type == "int" || f.Type == "float")
            {
                float xa, xb;
                if (float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out xa) &&
                    float.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out xb))
                    return Mathf.Abs(xa - xb) > 0.0001f;
            }
            return !string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static void UpdateDirtyVisual(CfgRow row, string val)
        {
            bool dirty = IsDirty(row.Field, val);
            if (row.DirtyDot != null) row.DirtyDot.SetActive(dirty);
            if (row.ResetFrameRef != null) row.ResetFrameRef.SetColor(dirty ? Teal : DimBorder);
            if (row.ResetLabel != null) Ngui.SetColor(row.ResetLabel, dirty ? Color.white : DimText);
        }

        static Color ParseHexColor(string hex)
        {
            try
            {
                string c = (hex ?? "").Trim().TrimStart('#').TrimStart('[').TrimEnd(']');
                if (c.Length == 6)
                {
                    int r = Convert.ToInt32(c.Substring(0, 2), 16);
                    int g = Convert.ToInt32(c.Substring(2, 2), 16);
                    int b = Convert.ToInt32(c.Substring(4, 2), 16);
                    return new Color(r / 255f, g / 255f, b / 255f, 1f);
                }
            }
            catch { }
            return Color.white;
        }

        // 数据 Mod 详情页（离屏 ProcessLabel 一步算出精确行高与坐标，彻底消除首帧假高度跳排）
        static float BuildDataInfoOffscreen(ModRecord r, Transform parent)
        {
            DataModRecord d = DataMod.ReadRecord(ModRegistry.ModsDir, r.Folder);
            string gv = ModRegistry.GameVersion();
            int[] mi = DataMod.MergeInfo(ModRegistry.ModsDir, r.Folder, gv);
            List<string[]> rows = new List<string[]>();
            rows.Add(new string[] { "类型", "官方通道数据 Mod（优先级合并视图，源包只读）" });
            rows.Add(new string[] { "状态", r.StatusCn + "（" + r.Status + "）" });
            rows.Add(new string[] { "包版本", d != null ? d.ModVersion : "?" });
            rows.Add(new string[] { "游戏版本", gv ?? "(未取到)" });
            rows.Add(new string[] { "数据量", d != null ? string.Format("{0:N1} MB", d.Bytes / 1048576.0) : "?" });
            rows.Add(new string[] { "优先级", r.Priority + "（重合裁决：高者胜；导入按数据量自动赋值）" });
            rows.Add(new string[] { "裁决", "胜出 " + mi[0] + " 文件 / 被更高优先级覆盖 " + mi[1] });
            rows.Add(new string[] { "源包", d != null && d.Source != null ? d.Source : "?" });
            rows.Add(new string[] { "库副本", "Mods\\Library\\" + r.Folder });
            rows.Add(new string[] { "生效", "启停/改优先级即时重建合并视图并热重载数据表；散图下次场景加载" });
            rows.Add(new string[] { "手动法", "不走本导入：txt 复制到 游戏根\\Mods\\<版本>\\Config\\TextFiles\\，Image 合并到 游戏根\\Image\\，重启生效" });
            rows.Add(new string[] { "注意", "战斗/剧情一致性建议重启；停用后读 Mod 期存档可能异常；移除=清视图+删库副本" });

            float compatH = BuildCompatCardOffscreen(r, parent);
            float y = RightH * 0.5f - 22f * Hv - compatH;
            for (int j = 0; j < rows.Count; j++)
            {
                GameObject node = Ngui.Node("DataInfo" + j, parent, new Vector3(0f, y, 0f));
                GameObject kl = Ngui.Node("Key", node.transform, new Vector3(-426f * K, 0f, 0f));
                object kll = Ngui.Label(kl, uiFont, rows[j][0], 21, Gold, 5, "TopLeft", "Left", false, 0);
                Shadow(kll);
                GameObject vl = Ngui.Node("Val", node.transform, new Vector3(-280f * K, 0f, 0f));
                object vll = Ngui.Label(vl, uiFont, rows[j][1], 19, new Color(0.86f, 0.88f, 0.82f), 5, "TopLeft", "Left", true, (int)(ClipW - 220f * K));
                Ngui.Set(vll, "mEncoding", false);
                Ngui.ProcessLabel(vll);
                object h = Ngui.Get(vll, "mHeight");
                int hh = h is int && (int)h >= 28 ? (int)h : 28;
                DataInfoRow dr = new DataInfoRow();
                dr.Node = node;
                dr.ValLabel = vll;
                dataInfoRows.Add(dr);
                y -= hh + 18f * Hv;
            }
            return (RightH * 0.5f - y) + 24f * Hv;
        }

        static void SetFill(CfgRow row, string val, ConfigField f)
        {
            if (row.Slider == null) return;
            float min = 0, max = 100, x;
            if (f != null && f.HasRange) { min = f.Min; max = f.Max; }
            if (!float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out x)) x = min;
            float ratio = max > min ? (x - min) / (max - min) : 0f;
            row.Slider.SetRatio(ratio);
        }

        static void ApplySliderFromPointer(string folder, string key, ConfigField f, UiKit.SliderRef slider)
        {
            if (f == null || slider == null || slider.Root == null) return;
            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
            Camera cam = uiRoot != null ? uiRoot.GetComponentInChildren<Camera>() : null;
            if (cam == null) return;
            Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
            Vector3 lp = slider.Root.transform.InverseTransformPoint(wp);
            float ratio = slider.RatioFromLocalX(lp.x);

            float min = f.HasRange ? f.Min : 0f;
            float max = f.HasRange ? f.Max : 100f;
            float step = f.Step > 0f ? f.Step : 1f;
            float raw = min + ratio * (max - min);
            float snapped = min + Mathf.Round((raw - min) / step) * step;
            snapped = Mathf.Clamp(snapped, min, max);

            string text = f.Type == "int"
                ? ((int)Mathf.Round(snapped)).ToString(CultureInfo.InvariantCulture)
                : snapped.ToString("0.###", CultureInfo.InvariantCulture);

            // 若值与当前已存值一致则跳过重复写盘（拖拽丝滑零卡顿）
            ModRecord r = ModRegistry.Find(folder);
            if (r != null)
            {
                Dictionary<string, string> cur = ReadKv(r);
                string oldV;
                if (!cur.TryGetValue(key, out oldV)) oldV = f.Default;
                if (string.Equals(oldV, text, StringComparison.OrdinalIgnoreCase)) return;
            }
            feedback = ModOps.SetConfig(folder, key, text);
            RefreshSingleConfigRow(folder, key);
        }

        static Dictionary<string, string> ReadKv(ModRecord r)
        {
            Dictionary<string, string> kv = new Dictionary<string, string>();
            try
            {
                string cp = Path.Combine(r.Root, "config.txt");
                if (File.Exists(cp)) kv = ConfigFile.Read(cp);
            }
            catch { }
            return kv;
        }

        static void StepValue(string folder, string key, ConfigField f, int dir)
        {
            ModRecord r = ModRegistry.Find(folder);
            if (r == null) return;
            Dictionary<string, string> kv = ReadKv(r);
            string v;
            if (!kv.TryGetValue(key, out v)) v = f != null ? f.Default : "0";
            float step = f != null ? f.Step : 1;
            float x;
            if (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x)) x = 0;
            x += dir * step;
            string text = f != null && f.Type == "int"
                ? ((int)Mathf.Round(x)).ToString(CultureInfo.InvariantCulture)
                : x.ToString("0.###", CultureInfo.InvariantCulture);
            feedback = ModOps.SetConfig(folder, key, text);
            RefreshSingleConfigRow(folder, key);
        }

        static void CycleEnum(string folder, string key, ConfigField f, int dir)
        {
            ModRecord x = ModRegistry.Find(folder);
            if (x == null || f == null || f.Options == null || f.Options.Length == 0) return;
            Dictionary<string, string> cur = ReadKv(x);
            string v;
            if (!cur.TryGetValue(key, out v)) v = f.Default;
            int idx = 0;
            for (int i = 0; i < f.Options.Length; i++)
                if (string.Equals(f.Options[i], v, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
            int next = (idx + dir + f.Options.Length) % f.Options.Length;
            feedback = ModOps.SetConfig(folder, key, f.Options[next]);
            RefreshSingleConfigRow(folder, key);
        }

        // ---------------------------------------------------------------- 精准局部刷新与轻量外部变更检测

        static void ApplyRowValue(CfgRow row, Dictionary<string, string> kv)
        {
            if (row == null) return;
            if (row.Input != null)
            {
                object s = Ngui.Get(row.Input, "selected");
                if (s is bool && (bool)s) return;
            }
            string v;
            if (!kv.TryGetValue(row.Key, out v)) v = row.Field != null ? row.Field.Default : "";
            if (row.Field != null && row.Field.Type == "hotkey")
            {
                string hkDisp = HotkeyClient.GetDisplay(row.Field.Default);
                bool hkDirty = HotkeyClient.IsDirty(row.Field.Default);
                Ngui.SetText(row.ValueLabel, hkDisp);
                if (row.KeyFrameRef != null) row.KeyFrameRef.SetColor(hkDirty ? Gold : Teal);
                UpdateDirtyVisual(row, hkDisp);
                return;
            }
            if (row.Field != null && row.Field.Type == "bool")
            {
                bool on = ConfigFile.IsOn(v);
                SetCheck(row.Check, on);
                Ngui.SetText(row.ValueLabel, on ? "开" : "关");
                Ngui.SetColor(row.ValueLabel, on ? StateOn : StateOff);
            }
            else
            {
                Ngui.SetText(row.ValueLabel, v);
                SetFill(row, v, row.Field);
                if (row.SwatchRef != null) row.SwatchRef.SetColor(ParseHexColor(v));
            }
            UpdateDirtyVisual(row, v);
        }

        static void SyncCfgRowsValues(ModRecord sel)
        {
            if (sel == null || logView || sel.Kind == "data") return;
            Dictionary<string, string> kv = ReadKv(sel);
            for (int i = 0; i < cfgRows.Count; i++) ApplyRowValue(cfgRows[i], kv);
        }

        // 单项配置改动后仅刷新对应的 1 行控件 + 底栏反馈（<15ms，0 次 ModRegistry.Scan）
        static void RefreshSingleConfigRow(string folder, string key)
        {
            if (root == null) return;
            ModRecord sel = ModRegistry.Find(folder);
            if (sel != null)
            {
                Dictionary<string, string> kv = ReadKv(sel);
                for (int i = 0; i < cfgRows.Count; i++)
                {
                    if (string.Equals(cfgRows[i].Key, key, StringComparison.OrdinalIgnoreCase))
                    {
                        if (cfgRows[i].Field != null && cfgRows[i].Field.Type == "hotkey")
                        {
                            SyncCfgRowsValues(sel);
                            lastHotkeyRev = HotkeyClient.GetRevision();
                            if (footerHintLabel != null)
                                Ngui.SetText(footerHintLabel, ManagerConfig.HotkeyDisplay + " / ESC 关闭 · 滚轮/拖拽滚动 · 修改即时生效");
                        }
                        else
                        {
                            ApplyRowValue(cfgRows[i], kv);
                        }
                        break;
                    }
                }
                if (string.Equals(folder, selected, StringComparison.OrdinalIgnoreCase))
                    lastSelectedCfgStamp = SelectedConfigStamp(sel);
                // 若修改了 ModManager 自身的缓存策略，立即动态调整内存缓存限额
                if (string.Equals(folder, Mod.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(key, "page_cache", StringComparison.OrdinalIgnoreCase))
                {
                    EnforcePageCacheBudget(true);
                }
            }
            UpdateFeedbackUi();
        }

        // 0.5s 轻量指纹检查：仅在外部文件（manager.txt/mods.txt/datamerge.txt 或当前 Mod config.txt）真有改动时才刷新
        static void CheckExternalChanges()
        {
            if (root == null || pendingInitialLoad || detailJob != null || dataOpJob != null) return;
            long ext = ModRegistry.ExternalStamp();
            bool extChanged = (ext != lastExternalStamp);
            ModRecord sel = ModRegistry.Find(selected);
            long cfgSt = SelectedConfigStamp(sel);
            bool cfgChanged = (cfgSt != lastSelectedCfgStamp);

            int hkRev = HotkeyClient.GetRevision();
            bool hkChanged = (hkRev != lastHotkeyRev);

            if (!extChanged && !cfgChanged && !hkChanged) return;
            if (hkChanged)
            {
                lastHotkeyRev = hkRev;
                if (footerHintLabel != null)
                    Ngui.SetText(footerHintLabel, ManagerConfig.HotkeyDisplay + " / ESC 关闭 · 滚轮/拖拽滚动 · 修改即时生效");
                if (sel != null) SyncCfgRowsValues(sel);
            }
            if (extChanged)
            {
                RefreshLabels();
            }
            else if (cfgChanged && sel != null)
            {
                lastSelectedCfgStamp = cfgSt;
                SyncCfgRowsValues(sel);
            }
        }

        static void RefreshLabels()
        {
            if (root == null) return;
            List<ModRecord> all = ModRegistry.Scan();
            lastExternalStamp = ModRegistry.ExternalStamp();
            if (all.Count != lastModCount) { ClearPageCache(); RebuildModList(true); RequestDetail(true, false); return; }

            int enabledCount = 0;
            for (int i = 0; i < all.Count; i++) if (all[i].Enabled) enabledCount++;
            if (leftCountLabel != null) Ngui.SetText(leftCountLabel, "（已启 " + enabledCount + " / 共 " + all.Count + "）");

            foreach (ModRow row in modRows)
            {
                ModRecord r = null;
                foreach (ModRecord x in all)
                    if (string.Equals(x.Folder, row.Folder, StringComparison.OrdinalIgnoreCase)) { r = x; break; }
                if (r == null) continue;
                Ngui.SetText(row.Status, DisplayStatusCn(r));
                Ngui.SetColor(row.Status, DisplayStatusColor(r));
                if (!row.IsCore)
                {
                    SetCheck(row.Check, r.Enabled);
                    if (row.Prio != null) Ngui.SetText(row.Prio, r.Priority.ToString());
                }
            }
            UpdateBtnVisual();

            ModRecord sel = null;
            foreach (ModRecord x in all)
                if (string.Equals(x.Folder, selected, StringComparison.OrdinalIgnoreCase)) { sel = x; break; }
            if (sel != null)
            {
                Ngui.SetText(prioValLabel, sel.Priority.ToString());
                lastSelectedCfgStamp = SelectedConfigStamp(sel);
                SyncCfgRowsValues(sel);
            }
            UpdateFeedbackUi();
        }

        static void CommitInputs()
        {
            foreach (CfgRow row in cfgRows)
            {
                if (row.Input == null) continue;
                object s = Ngui.Get(row.Input, "selected");
                bool sel = s is bool && (bool)s;
                if (row.WasSelected && !sel)
                {
                    string val = Ngui.Get(row.Input, "value") as string;
                    feedback = ModOps.SetConfig(selected, row.Key, val ?? "");
                    RefreshSingleConfigRow(selected, row.Key);
                    return;
                }
                row.WasSelected = sel;
            }
        }

        // ---------------------------------------------------------------- 系统菜单木牌入口（保持原版契约）

        static void EnsureEntry()
        {
            if (entryBtn != null) return;
            GameObject system = Util.FindUiChild("cFormSystem");
            if (system == null) return;
            Transform group = system.transform.Find("Group");
            if (group == null) return;

            List<Transform> btns = new List<Transform>();
            foreach (Transform c in group)
                if (c.name == "BtnSystemBase") btns.Add(c);
            if (btns.Count < 4) return;

            style = Ngui.ReadButtonStyle(btns[0].gameObject);
            if (style.Atlas == null || style.Font == null) return;

            Type tp = Ngui.T("TweenPosition");
            List<Transform> sorted = new List<Transform>(btns);
            sorted.Sort(delegate(Transform a, Transform b) { return ToY(tp, b).CompareTo(ToY(tp, a)); });
            Vector3 anchor = ToPos(tp, sorted[2]);
            float insertY = anchor.y - 72f;

            foreach (Transform b in btns)
            {
                Vector3 to = ToPos(tp, b);
                if (to.y < insertY + 1f)
                {
                    Vector3 shifted = new Vector3(to.x, to.y - 72f, to.z);
                    Component tw = tp != null ? b.GetComponent(tp) : null;
                    if (tw != null) Ngui.Set(tw, "to", shifted);
                    if (b.gameObject.activeInHierarchy) b.localPosition = shifted;
                }
            }

            Vector3 local = new Vector3(anchor.x, insertY, anchor.z);
            Vector3 fromLocal = new Vector3(local.x, 257f, local.z);

            entryBtn = Ngui.Node("ModManagerEntry", group, local);
            entryBtn.layer = btns[0].gameObject.layer;
            Ngui.DepthOffset = 0;
            object mySpr = Ngui.Sprite(entryBtn, style.Atlas, "set-paper", 380, 74, style.Depth);
            Type sprType = Ngui.T("UISprite");
            Component aspr = sprType != null ? sorted[2].GetComponent(sprType) : null;
            if (mySpr != null && aspr != null)
            {
                Ngui.Set(mySpr, "mPivot", Ngui.Get(aspr, "mPivot"));
                Ngui.Set(mySpr, "mWidth", Ngui.Get(aspr, "mWidth"));
                Ngui.Set(mySpr, "mHeight", Ngui.Get(aspr, "mHeight"));
                string[] anchors = new string[] { "leftAnchor", "rightAnchor", "topAnchor", "bottomAnchor" };
                foreach (string an in anchors)
                {
                    object src = Ngui.Get(aspr, an);
                    if (src == null) continue;
                    try
                    {
                        object dst = Activator.CreateInstance(src.GetType());
                        foreach (FieldInfo f in src.GetType().GetFields())
                            f.SetValue(dst, f.GetValue(src));
                        Ngui.Set(mySpr, an, dst);
                    }
                    catch { }
                }
                Ngui.MarkChanged(mySpr);
            }
            Ngui.Box(entryBtn, 380, 74, style.Trigger);
            if (mySpr != null)
            {
                int w = 380, h = 74;
                object ow = Ngui.Get(mySpr, "mWidth"); if (ow is int) w = (int)ow;
                object oh = Ngui.Get(mySpr, "mHeight"); if (oh is int) h = (int)oh;
                string pvn = Convert.ToString(Ngui.Get(mySpr, "mPivot"));
                float cx = pvn.Contains("Left") ? w / 2f : (pvn.Contains("Right") ? -w / 2f : 0f);
                float cy = pvn.Contains("Top") ? -h / 2f : (pvn.Contains("Bottom") ? h / 2f : 0f);
                BoxCollider bc = entryBtn.GetComponent<BoxCollider>();
                if (bc != null) { bc.size = new Vector3(w, h, 0); bc.center = new Vector3(cx, cy, 0); }
            }
            GameObject lbl = Ngui.Node("SelectLbl", entryBtn.transform, Vector3.zero);
            Transform albl = sorted[2].Find("SelectLbl");
            if (albl != null) lbl.transform.localPosition = albl.localPosition;
            object ll = Ngui.Label(lbl, style.Font, "Mod管理", 43, Color.white, style.Depth + 2, "Center", "Center", false, 0);
            Shadow(ll);
            Ngui.Set(ll, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.Set(ll, "mWidth", 218);
            Ngui.Set(ll, "mHeight", 44);
            Ngui.MarkChanged(ll);
            Ngui.Click(entryBtn, delegate { Open(); });

            if (tp != null)
            {
                entryTween = entryBtn.AddComponent(tp) as Component;
                Ngui.Set(entryTween, "from", fromLocal);
                Ngui.Set(entryTween, "to", local);
                Ngui.Set(entryTween, "delay", 0.2f);
                Ngui.Set(entryTween, "duration", 0.6f);
                Ngui.Set(entryTween, "ignoreTimeScale", true);
                Type mt = Ngui.T("UITweener");
                if (mt != null)
                {
                    Type me = mt.GetNestedType("Method");
                    Type st = mt.GetNestedType("Style");
                    if (me != null) { try { Ngui.Set(entryTween, "method", Enum.Parse(me, "Linear")); } catch { } }
                    if (st != null) { try { Ngui.Set(entryTween, "style", Enum.Parse(st, "Once")); } catch { } }
                }
                Behaviour bh = entryTween as Behaviour;
                if (bh != null) bh.enabled = false;
            }
            Log.Line("settings entry inserted below 系统设定 at y=" + insertY);
            ShiftSelectLogos(group, btns, local, tp);
        }

        static void ShiftSelectLogos(Transform group, List<Transform> btns, Vector3 entryLocal, Type tp)
        {
            if (logosDone) return;
            logosDone = true;
            try
            {
                object layer = Util.GetLayer(Util.Find("Heluo.Wulin.UI.UISystem"));
                if (layer == null) return;
                FieldInfo lf = layer.GetType().GetField("m_SelectLogoList",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                System.Collections.IList logos = lf != null ? lf.GetValue(layer) as System.Collections.IList : null;
                if (logos == null || logos.Count < 6) return;
                Type sbt = Ngui.T("SelectBtn");
                GameObject l3 = null;
                Vector3 btn3To = Vector3.zero;
                foreach (object c in logos)
                {
                    GameObject g = ControlGo(c);
                    if (g == null) continue;
                    int idx = SelectIndex(g, sbt);
                    if (idx >= 3) g.transform.localPosition += new Vector3(0, -72f, 0);
                    if (idx == 3) l3 = g;
                }
                foreach (Transform b in btns)
                    if (SelectIndex(b.gameObject, sbt) == 3) btn3To = ToPos(tp, b);
                if (l3 == null) return;
                Vector3 off = l3.transform.localPosition - btn3To;
                GameObject clone = (GameObject)UnityEngine.Object.Instantiate(l3);
                clone.name = "ModManagerSelectLogo";
                clone.transform.parent = group;
                clone.transform.localScale = l3.transform.localScale;
                clone.transform.localPosition = entryLocal + off;
                clone.SetActive(false);
                logoClone = clone;
                Ngui.HoverWire(entryBtn, delegate(GameObject g, bool over)
                {
                    if (logoClone == null || entryBtn == null) return;
                    float dx = over ? 5f : -5f;
                    logoClone.SetActive(over);
                    logoClone.transform.localPosition += new Vector3(dx, 0, 0);
                    entryBtn.transform.localPosition += new Vector3(dx, 0, 0);
                });
                Log.Line("select logos shifted by index; entry hover mark cloned");
            }
            catch (Exception e) { Log.Line("select logos: " + e.Message); }
        }

        static int SelectIndex(GameObject go, Type sbt)
        {
            if (sbt == null) return -1;
            Component sb = go.GetComponent(sbt);
            if (sb == null) return -1;
            object v = Ngui.Get(sb, "m_iIndex");
            return v is int ? (int)v : -1;
        }

        static GameObject ControlGo(object control)
        {
            if (control == null) return null;
            PropertyInfo p = control.GetType().GetProperty("GameObject",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) { try { return p.GetValue(control, null) as GameObject; } catch { } }
            FieldInfo f = control.GetType().GetField("gameObject",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(control) as GameObject : null;
        }

        static float ToY(Type tp, Transform t) { return ToPos(tp, t).y; }

        static Vector3 ToPos(Type tp, Transform t)
        {
            if (tp != null)
            {
                Component tw = t.GetComponent(tp);
                if (tw != null)
                {
                    object to = Ngui.Get(tw, "to");
                    if (to is Vector3) return (Vector3)to;
                }
            }
            return t.localPosition;
        }

        static void SyncEntryTween()
        {
            GameObject system = Util.FindUiChild("cFormSystem");
            bool active = false;
            if (system != null)
            {
                Transform g = system.transform.Find("Group");
                active = g != null && g.gameObject.activeSelf;
            }
            if (active && !lastGroupActive)
            {
                if (logoClone != null) logoClone.SetActive(false);
            }
            if (active && !lastGroupActive && entryTween != null)
            {
                try
                {
                    MethodInfo reset = entryTween.GetType().GetMethod("ResetToBeginning",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    MethodInfo play = entryTween.GetType().GetMethod("PlayForward",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    Behaviour bh = entryTween as Behaviour;
                    if (bh != null) bh.enabled = true;
                    if (reset != null) reset.Invoke(entryTween, null);
                    if (play != null) play.Invoke(entryTween, null);
                }
                catch (Exception e) { Log.Line("entry tween: " + e.Message); }
            }
            lastGroupActive = active;
        }
    }
}
