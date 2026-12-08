// ManagerUI.cs - the in-game manager, styled after the game's OWN settings page
// (GameSetting), full window. v3 layout:
//   * zoned header rows with real spacing (section titles / mod name+priority /
//     wrapped description), no control overlaps
//   * left mod list and right config/log are SCROLLABLE clipped sub-panels
//     (drag + mouse wheel) so future mods/config keys just extend the content
//   * aligned columns; bottom bar = feedback | sort | actions | game's 确定 close
//
// Ordering: the game renders all forms through the single UIPanel on UI Root
// (widget depth). Our root-level widgets sit at DepthBase (= max game depth+10);
// the two scroll sub-panels sit at DepthBase+2/+3 and clip their own content.
//
// Settings entry: 7th plank inserted below 系统设定 (game planks 4-6 shift down),
// same TweenPosition slide-in, copied pivot/anchors/label style; opening closes
// the system menu via the game's own UISystem.FormClose.
using System;
using System.Collections.Generic;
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

        // Visible design space is measured at build time (UIRoot is Constrained
        // 1920x1080 fit-both, so odd aspects expose more design units per axis).
        static float Wd = 1920f, Hd = 1080f;   // visible design width/height
        static float F = 1f, Hv = 1f, K = 1f;  // horizontal / vertical / column scale
        static float Half = 960f, ClipW = 920f;
        static float LX = -500f, RX = 500f;
        static float RowStepL = 72f, RowStepR = 64f;
        static float LeftCY = 13f, LeftH = 786f;
        static float RightCY = -57.5f, RightH = 645f;
        static float builtW, builtH;   // design space at build time (not Screen.*)
        static float Y(float v) { return v * Hv; }

        // UIRoot is Constrained (1920x1080, fit both, minH 1080 maxH 1536): odd
        // aspects expose MORE design units on one axis. Measure via the UI camera
        // pixels-per-world-unit so the layout adapts to any resolution/aspect.
        static void MeasureDesignSpace(GameObject uiRoot)
        {
            Wd = 1920f; Hd = 1080f;
            try
            {
                Camera cam = uiRoot.GetComponentInChildren<Camera>();
                if (cam != null && cam.orthographic)
                {
                    // Use the camera's ACTUAL pixel rect, not Screen.*: under a letterbox
                    // (WindowScale mod) the UI camera renders into a centered sub-rect, so
                    // Screen.width/height would over-state the visible design space and push
                    // bottom-bar buttons (e.g. the 确定/close at 0.425*Wd) into the black bars.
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
            RowStepL = 72f * Hv; RowStepR = 64f * Hv;
            LeftH = 786f * Hv; LeftCY = 13f * Hv;
            RightH = 645f * Hv; RightCY = -57.5f * Hv;
        }

        // REPL probe: form-open contract state + world clock (big-map pause check)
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

        static readonly Color Teal = UiKit.Teal;
        static readonly Color Blue = UiKit.Blue;
        static readonly Color Gold = UiKit.Gold;
        static readonly Color Ink = UiKit.Ink;
        static readonly Color GreenOuter = UiKit.GreenOuter;
        static readonly Color GreenInner = UiKit.GreenInner;

        sealed class ModRow
        {
            public string Folder;
            public GameObject Node;
            public object Name, Status, Prio;
            public GameObject Check;
        }
        sealed class CfgRow
        {
            public string Key;
            public ConfigField Field;
            public GameObject Node;
            public object ValueLabel;
            public GameObject Check;
            public object Input;
            public object Fill;
            public bool WasSelected;
        }

        static readonly List<ModRow> modRows = new List<ModRow>();
        static readonly List<CfgRow> cfgRows = new List<CfgRow>();
        static readonly List<GameObject> modNodes = new List<GameObject>();
        static readonly List<GameObject> detailNodes = new List<GameObject>();
        static object feedbackLabel, logLabel, selNameLabel, descLabel, authorLabel, prioValLabel;
        static GameObject entryBtn;
        static Component entryTween;
        static bool pendingEscClose;
        static GameObject logoClone;
        static bool logosDone;

        // ---------------------------------------------------------------- form-open contract
        // The game pauses the world clock (TOD_Time.Update) and blocks map clicks
        // (NpcCollider.ClickToMove) while GameGlobal.m_bCFormOpen is true; every
        // native form also registers its name in PlayerStatus.m_strcFormName so ESC
        // (PlayerStatus.EscCloseOneForm) pops it instead of opening the system menu.
        // Mirror that contract exactly while the manager is open.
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

        // ---------------------------------------------------------------- lifecycle

        public static void Tick()
        {
            try { if (Input.GetKeyDown(ManagerConfig.Hotkey)) Toggle(); }
            catch { }

            EnsureEntry();
            SyncEntryTween();

            if (built)
            {
                // Rebuild only when the visible DESIGN space changes, not on every
                // Screen-size change: under the WindowScale letterbox the design space
                // stays 1920x1080 while the window is drag-resized, so rebuilding each
                // frame would flicker. MeasureDesignSpace uses the camera pixel rect.
                GameObject ur = GameObject.Find("UI Root");
                if (ur != null) MeasureDesignSpace(ur);
                if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f)
                {
                    // Design space changed: rebuild in place. Staying open matters: the
                    // game restarts its title movie on resize when no form is open, and
                    // that movie overlay then covers everything until a keypress.
                    bool wasOpen = IsOpen;
                    if (root != null) UnityEngine.Object.Destroy(root);
                    root = null;
                    built = false;
                    Log.Line("design space changed to " + Wd.ToString("F0") + "x" + Hd.ToString("F0") + "; rebuilding panel");
                    if (wasOpen) TryBuild();
                }
            }
            if (!IsOpen) return;
            // ESC closes the import dialog first, else the manager. Defer the close
            // one frame so PlayerStatus.Update still sees our registered name this
            // frame (EscCloseOneForm no-ops on it) and does not open the system menu.
            try
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (importDialog != null) CloseImportDialog();
                    else pendingEscClose = true;
                }
            }
            catch { }
            if (pendingEscClose)
            {
                pendingEscClose = false;
                Close();
                return;
            }
            // self-heal: native FormClose / scene loads may clear the flag or list
            if (!CFormOpen()) SetCFormOpen(true);
            System.Collections.IList hn = FormNames();
            if (hn != null && !hn.Contains(FormName)) hn.Add(FormName);
            if (!built) { TryBuild(); return; }
            if (root == null) { built = false; return; }

            // 文件夹选择器结果（独立 STA 线程回调消费）+ 段落每帧重排
            if (importDialog != null)
            {
                LayoutDialogParas();
                string pr = FolderPicker.Consume();
                if (pr != null)
                {
                    if (pr.Length > 0 && pr[0] == '!') feedback = "文件夹选择失败：" + pr.Substring(1);
                    else if (pr.Length == 0) feedback = "已取消选择";
                    else
                    {
                        importPath = pr;
                        if (importPathLabel != null) Ngui.SetText(importPathLabel, pr);
                        feedback = "已选择：" + pr;
                    }
                }
            }

            CommitInputs();
            if (Time.realtimeSinceStartup >= nextRefresh)
            {
                nextRefresh = Time.realtimeSinceStartup + 0.5f;
                RefreshLabels();
            }
        }

        public static void Open()
        {
            try
            {
                // the game's own close path keeps UISystem state consistent; only
                // run it when the menu is actually open (a stray FormClose from the
                // title screen triggers the game's portrait fade and blocks input)
                GameObject sys = GameObject.Find("cFormSystem");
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
            // the cloned hover mark must not survive into the next menu open:
            // UICamera sends no hover-leave when the Group deactivates, and
            // SystemOpen only resets the game's own SelectLogo list.
            if (logoClone != null) logoClone.SetActive(false);
            IsOpen = true;
            // always rebuild: close destroys the root so no stale NGUI draw-call
            // geometry can survive between opens or across resolution changes
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            built = false;
            TryBuild();
            RegisterForm(true);
            SetCFormOpen(true);
            Log.Line("manager panel open");
        }

        public static void Close()
        {
            IsOpen = false;
            // NGUI-native teardown: destroying the active root runs OnDisable /
            // OnDestroy on every widget & panel, removing them from draw calls.
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            built = false;
            importDialog = null;      // 对话框随 root 销毁，清引用
            importPathLabel = null;
            importPath = null;
            RegisterForm(false);
            System.Collections.IList names = FormNames();
            SetCFormOpen(names != null && names.Count > 0);
            Log.Line("manager panel close");
        }

        public static void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        static void TryBuild()
        {
            GameObject uiRoot = GameObject.Find("UI Root");
            if (uiRoot == null) return;
            uiFont = Ngui.FindUIFont("ChnieseFont");
            if (uiFont == null) return;
            GameObject system = GameObject.Find("cFormSystem");
            if (system != null)
            {
                uiLayer = system.layer;
                Transform grp = system.transform.Find("Group");
                if (grp != null)
                    foreach (Transform c in grp)
                        if (c.name == "BtnSystemBase") { style = Ngui.ReadButtonStyle(c.gameObject); break; }
            }
            if (style == null) style = new WidgetStyle();
            bgTex = Ngui.FindSettingsTexture();
            if (bgTex == null) return;
            checkTex = LoadAsset("check.png");
            greenTex = LoadAsset("btn-green.png");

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

            // measure the visible design space through the UI camera
            MeasureDesignSpace(uiRoot);
            builtW = Wd; builtH = Hd;

            Ngui.DepthOffset = DepthBase;
            BuildPanel(uiRoot.transform);
            built = true;
            Log.Line("manager panel built (DepthBase=" + DepthBase + " design=" +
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

        // ---------------------------------------------------------------- primitives

        // Primitives live in the shared Common layer (UiKit/Ngui) so other UI mods
        // reuse the same proven recipes; these wrappers bind manager state.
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

        static void DestroyAll(List<GameObject> nodes)
        {
            foreach (GameObject g in nodes) if (g != null) UnityEngine.Object.Destroy(g);
            nodes.Clear();
        }

        static GameObject ScrollArea(Transform parent, string name, float cx, float cy, float h, int panelDepth, out GameObject content)
        {
            return UiKit.ScrollArea(parent, name, cx, cy, ClipW, h, panelDepth, style, out content);
        }

        static void ScrollBy(GameObject content, float ds, float maxY)
        {
            UiKit.ScrollBy(content, ds, maxY);
        }

        // forward drag/wheel from row colliders to their scroll area
        static void WireScroll(GameObject node, bool left)
        {
            UiKit.WireScroll(node, left ? leftContent : rightContent,
                delegate { return left ? leftMaxY : rightMaxY; });
        }

        // REPL verification hook for the scroll areas
        public static void ScrollTest(bool left, float dy)
        {
            if (left) ScrollBy(leftContent, dy, leftMaxY);
            else ScrollBy(rightContent, dy, rightMaxY);
        }

        // ---------------------------------------------------------------- panel

        static void BuildPanel(Transform parent)
        {
            root = Ngui.Node("cFormModManager", parent, Vector3.zero);
            root.layer = uiLayer;
            // Own UIPanel: root-level widgets must NOT join the game's shared UI Root
            // panel (their geometry lingers in its draw-call batches after close /
            // resolution rebuilds). Our panel's draw calls die with the root.
            Ngui.Panel(root, DepthBase);

            // full-window background rebuilt from the settings texture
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
            Crop(bgTex, Ngui.Node("LineMidL", root.transform, Vector3.zero), line, (int)ClipW, 3, 1, new Vector3(LX, Y(425), 0));
            Crop(bgTex, Ngui.Node("LineMidR", root.transform, Vector3.zero), line, (int)ClipW, 3, 1, new Vector3(RX, Y(425), 0));
            Crop(bgTex, Ngui.Node("LineBottom", root.transform, Vector3.zero), line, (int)Wd, 4, 1, new Vector3(0, Y(-415), 0));

            GameObject title = Ngui.Node("Title", root.transform, new Vector3(0, Y(500), 0));
            Shadow(Ngui.Label(title, uiFont, "Mod 管理器", 44, Gold, 4, "Center", "Center", false, 0));

            // ---- header zone (half-row gap under the top rule; spaced rows) ----
            GameObject lh = Ngui.Node("LeftHeader", root.transform, new Vector3(LX, Y(425), 0));
            Shadow(Ngui.Label(lh, uiFont, "Mod 列表（加载顺序）", 32, Gold, 4, "Center", "Center", false, 0));
            GreenButton(root.transform, "BtnImport", new Vector3(LX + 330f * K, Y(425), 0), (int)(150f * K), 40, "导入数据Mod", 18,
                delegate { OpenImportDialog(); });
            GameObject rh = Ngui.Node("RightHeader", root.transform, new Vector3(RX, Y(425), 0));
            Shadow(Ngui.Label(rh, uiFont, "动态配置", 32, Gold, 4, "Center", "Center", false, 0));

            GameObject sn = Ngui.Node("SelName", root.transform, new Vector3(40, Y(370), 0));
            selNameLabel = Ngui.Label(sn, uiFont, "", 26, Color.white, 4, "Left", "Left", false, 0);
            Shadow(selNameLabel);
            Ngui.Set(selNameLabel, "mWidth", (int)(ClipW - 280f));
            Ngui.Set(selNameLabel, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
            Ngui.MarkChanged(selNameLabel);

            GameObject pl = Ngui.Node("PrioLbl", root.transform, new Vector3(Half - 200f * F, Y(370), 0));
            Ngui.Label(pl, uiFont, "优先级", 20, new Color(0.8f, 0.85f, 0.95f), 4, "Center", "Center", false, 0);
            GameObject pm = Frame(root.transform, "PrioMinus", new Vector3(Half - 148f * F, Y(370), 0), 32, 4);
            Ngui.Box(pm, 32, 32, style != null && style.Trigger);
            Ngui.Click(pm, delegate
            {
                ModRecord x = ModRegistry.Find(selected);
                if (x != null) feedback = ModOps.SetPriority(selected, x.Priority - 1);
                RefreshLabels();
            });
            Ngui.Label(Ngui.Node("PrioMinusLbl", pm.transform, Vector3.zero), uiFont, "−", 20, Color.white, 5, "Center", "Center", false, 0);
            GameObject pv = Ngui.Node("PrioVal", root.transform, new Vector3(Half - 112f * F, Y(370), 0));
            prioValLabel = Ngui.Label(pv, uiFont, "0", 20, Color.white, 4, "Center", "Center", false, 0);
            GameObject pp = Frame(root.transform, "PrioPlus", new Vector3(Half - 76f * F, Y(370), 0), 32, 4);
            Ngui.Box(pp, 32, 32, style != null && style.Trigger);
            Ngui.Click(pp, delegate
            {
                ModRecord x = ModRegistry.Find(selected);
                if (x != null) feedback = ModOps.SetPriority(selected, x.Priority + 1);
                RefreshLabels();
            });
            Ngui.Label(Ngui.Node("PrioPlusLbl", pp.transform, Vector3.zero), uiFont, "+", 20, Color.white, 5, "Center", "Center", false, 0);

            GameObject au = Ngui.Node("Author", root.transform, new Vector3(40, Y(340), 0));
            authorLabel = Ngui.Label(au, uiFont, "", 16, new Color(0.7f, 0.72f, 0.68f), 4, "Left", "Left", false, 0);
            GameObject ds = Ngui.Node("Desc", root.transform, new Vector3(40, Y(305), 0));
            descLabel = Ngui.Label(ds, uiFont, "", 18, new Color(0.8f, 0.8f, 0.75f), 4, "Left", "Left", true, (int)(ClipW - 80f));
            Ngui.Set(descLabel, "mEncoding", false);

            // ---- scrollable content zones ----
            GameObject leftArea = ScrollArea(root.transform, "ModScroll", LX, LeftCY, LeftH, DepthBase + 2, out leftContent);
            GameObject rightArea = ScrollArea(root.transform, "CfgScroll", RX, RightCY, RightH, DepthBase + 3, out rightContent);
            Ngui.DragWire(leftArea, delegate(GameObject g, Vector2 d) { ScrollBy(leftContent, d.y, leftMaxY); });
            Ngui.Scroll(leftArea, delegate(GameObject g, float d) { ScrollBy(leftContent, -d * 300f, leftMaxY); });
            Ngui.DragWire(rightArea, delegate(GameObject g, Vector2 d) { ScrollBy(rightContent, d.y, rightMaxY); });
            Ngui.Scroll(rightArea, delegate(GameObject g, float d) { ScrollBy(rightContent, -d * 300f, rightMaxY); });

            // ---- bottom bar (no overlaps; spreads with the visible width) ----
            float fbW = Mathf.Max(200f, (-0.13f * Wd - 110f * F) - (-Half + 20f) - 20f);
            GameObject fb = Ngui.Node("Feedback", root.transform, new Vector3(-Half + 20f, Y(-440), 0));
            feedbackLabel = Ngui.Label(fb, uiFont, feedback, 16, new Color(0.95f, 0.9f, 0.6f), 4, "TopLeft", "Left", true, (int)fbW);
            Ngui.Set(feedbackLabel, "mEncoding", false);

            GreenButton(root.transform, "BtnSort", new Vector3(-0.13f * Wd, Y(-470), 0), (int)(220f * F), 52, "按优先级排序", 20,
                delegate { feedback = ModOps.SortByPriority(); RebuildModList(); });
            GreenButton(root.transform, "BtnReload", new Vector3(0.03125f * Wd, Y(-470), 0), (int)(170f * F), 52, "重载配置", 19,
                delegate { feedback = ModOps.ReloadConfig(selected); RefreshLabels(); });
            GreenButton(root.transform, "BtnLog", new Vector3(0.13f * Wd, Y(-470), 0), (int)(170f * F), 52, "查看日志", 19,
                delegate { logView = !logView; RebuildDetail(); });
            GreenButton(root.transform, "BtnLoad", new Vector3(0.229f * Wd, Y(-470), 0), (int)(170f * F), 52, "启动加载", 19,
                delegate { feedback = ModOps.LiveLoad(selected); RebuildDetail(); RefreshLabels(); });
            GreenButton(root.transform, "BtnManifest", new Vector3(0.328f * Wd, Y(-470), 0), (int)(170f * F), 52, "移出清单", 19,
                delegate
                {
                    ModRecord x = ModRegistry.Find(selected);
                    if (x == null) return;
                    if (x.Kind == "data") feedback = ModOps.DataRemove(selected);
                    else feedback = x.InManifest ? ModOps.RemoveFromManifest(selected) : ModOps.AddToManifest(selected);
                    RebuildModList();
                    RebuildDetail();
                });
            if (greenTex != null)
            {
                GameObject close = Ngui.Node("BtnClose", root.transform, new Vector3(0.425f * Wd, Y(-470), 0));
                Ngui.Texture(close, greenTex, (int)(164f * F), 62, 4);
                Ngui.Box(close, 164f * F, 62, style != null && style.Trigger);
                Ngui.Click(close, delegate { Close(); });
            }
            else
            {
                GreenButton(root.transform, "BtnClose", new Vector3(0.425f * Wd, Y(-470), 0), (int)(164f * F), 62, "关闭", 24, delegate { Close(); });
            }
            GameObject hint = Ngui.Node("Hint", root.transform, new Vector3(0, Y(-435), 0));
            Ngui.Label(hint, uiFont, "启用/停用/配置即时生效 · 数据Mod重合按优先级裁决(导入按数据量自动赋值) · 顺序下次重启生效 · 列表/配置区可滑动", 15,
                new Color(0.65f, 0.65f, 0.6f), 4, "Center", "Center", false, (int)(Wd - 80f));

            RebuildModList();
            RebuildDetail();
        }

        // ---------------------------------------------------------------- import dialog

        static GameObject importDialog;
        static string importPath;
        static object importPathLabel;
        static readonly List<object> dialogParas = new List<object>();

        // 段落动态排布：按 UILabel 实际打印高度顺次下落，段间 16 设计单位留白。
        // 段落排布：块高取 UILabel.mHeight（ResizeHeight 下的实际打印高度；
        // 注意 processedText 不含换行符，不能用来数行）。段间留白 14 设计单位。
        // 对话框打开期间每帧重排：动态字体二次换行会改变 mHeight，每帧重排自动收敛。
        static void LayoutDialogParas()
        {
            float y = 40f;
            foreach (object p in dialogParas)
            {
                if (p == null) continue;
                object h = Ngui.Get(p, "mHeight");
                int hh = h is int ? (int)h : 0;
                if (hh <= 0) hh = 32;   // 尚未打印：先用保守值，下一帧收敛
                Component c = p as Component;
                if (c != null) c.transform.localPosition = new Vector3(-650f * F, y, 0);
                y -= hh + 14f;
            }
        }

        static void OpenImportDialog()
        {
            CloseImportDialog();
            if (root == null) return;
            // 独立 UIPanel：滚动子面板(depth+2/+3)的 draw call 恒高于根面板 widget，
            // 对话框必须自挂更高 depth 的面板才能盖住列表/配置区。
            importDialog = Ngui.Node("ImportDialog", root.transform, Vector3.zero);
            Ngui.Panel(importDialog, DepthBase + 30);
            Ngui.DepthOffset = DepthBase + 30;
            GameObject bg = Ngui.Node("DlgBg", importDialog.transform, Vector3.zero);
            Solid(bg, new Color(0f, 0f, 0f, 0.65f), (int)Wd, (int)Hd, 0);
            Ngui.Box(bg, Wd, Hd, style != null && style.Trigger);
            Ngui.Click(bg, delegate { });
            GameObject panel = FrameRect(importDialog.transform, "DlgPanel", new Vector3(0, Y(40), 0), (int)(1400f * F), 380, 2);
            GameObject fill = Ngui.Node("DlgFill", panel.transform, Vector3.zero);
            Solid(fill, Ink, (int)(1400f * F), 380, 1);
            Ngui.Label(Ngui.Node("DlgTitle", panel.transform, new Vector3(0, 170, 0)), uiFont,
                "导入数据 Mod（官方通道数据包）", 28, Gold, 2, "Center", "Center", false, 0);
            Ngui.Label(Ngui.Node("PathLbl", panel.transform, new Vector3(-640f * F, 90, 0)), uiFont,
                "包路径", 22, Color.white, 2, "Left", "Left", false, 0);
            GameObject host = Ngui.Node("PathShow", panel.transform, new Vector3(-60f * F, 90, 0));
            Solid(host, Color.black, (int)(760f * F), 44, 2);
            FrameRect(host.transform, "PathFrame", Vector3.zero, (int)(760f * F), 44, 2);
            // 路径文本左对齐：节点置于条内左缘+padding（TopLeft 枢轴），不再居中
            GameObject pl = Ngui.Node("PathVal", host.transform, new Vector3(-370f * F, 18f, 0));
            importPathLabel = Ngui.Label(pl, uiFont, "（未选择）", 18, new Color(0.8f, 0.85f, 0.8f), 3,
                "TopLeft", "Left", true, (int)(740f * F));
            Ngui.Set(importPathLabel, "mEncoding", false);
            importPath = null;
            GreenButton(panel.transform, "DlgPick", new Vector3(400f * F, 90, 0), (int)(150f * F), 44, "选择文件夹…", 19,
                delegate
                {
                    if (FolderPicker.Pending) { feedback = "选择器已打开"; return; }
                    FolderPicker.BeginPick("选择数据 Mod 包根目录（含 Mods 或 Image 文件夹）",
                        System.IO.Path.Combine(Mod.Root, "logs"));
                    feedback = "已打开文件夹选择器…";
                });
            GreenButton(panel.transform, "DlgPickFile", new Vector3(565f * F, 90, 0), (int)(150f * F), 44, "选择压缩包…", 19,
                delegate
                {
                    if (FolderPicker.Pending) { feedback = "选择器已打开"; return; }
                    FolderPicker.BeginPickFile("选择数据 Mod 压缩包（rar/zip/7z）",
                        "Mod 压缩包 (*.rar;*.zip;*.7z)|*.rar;*.zip;*.7z|所有文件 (*.*)|*.*",
                        System.IO.Path.Combine(Mod.Root, "logs"));
                    feedback = "已打开压缩包选择器…";
                });
            // 描述分三段独立标签：段间留白，下一帧按实际打印高度动态排布（防固定槽位溢出）
            dialogParas.Clear();
            string[] paraTexts = new string[] {
                "支持格式：目录或 rar/zip/7z 压缩包。包内为 Mods\\<版本>\\Config\\TextFiles\\*.txt（UTF-16LE、Tab 分隔）与/或 Image\\<子目录>\\…png；或根目录直接放表 txt（纯 TextFiles 包）。",
                "导入与启停：只读拷贝进 Mods\\Library\\<id>（源不动）；按数据量自动赋优先级（越大越低），重合文件优先级高者胜；F9 勾选即启停（硬链接合并 + 数据表热重载）；战斗/剧情一致性建议重启。",
                "手动安装（不走本导入）：将包内 Mods\\<版本>\\Config\\TextFiles 下 txt 复制到 游戏根\\Mods\\<游戏版本>\\Config\\TextFiles\\（目录不存在则新建）；Image 下各子目录合并复制到 游戏根\\Image\\ 同名子目录；重启游戏生效。卸载=删除这些新增文件/目录（勿动原版 .pk 与 exe）。手动文件不受本管理器接管。",
            };
            for (int i = 0; i < paraTexts.Length; i++)
            {
                GameObject pn = Ngui.Node("DlgP" + (i + 1), panel.transform, new Vector3(-650f * F, 40f - i * 60f, 0));
                object plbl = Ngui.Label(pn, uiFont, paraTexts[i], 16, new Color(0.78f, 0.8f, 0.76f), 2,
                    "TopLeft", "Left", true, (int)(1300f * F));
                Ngui.Set(plbl, "mEncoding", false);
                dialogParas.Add(plbl);
            }
            GreenButton(panel.transform, "DlgOk", new Vector3(-100f * F, -150, 0), 160, 52, "导入", 22,
                delegate
                {
                    if (string.IsNullOrEmpty(importPath)) feedback = "请先选择数据 Mod 包文件夹";
                    else feedback = ModOps.DataImport(importPath.Trim(), null, null, null, null);
                    if (feedback.StartsWith("OK", StringComparison.Ordinal))
                    {
                        CloseImportDialog();
                        RebuildModList();
                        RebuildDetail();
                    }
                    // 失败保留对话框：反馈行显示原因，可重选/重试
                });
            GreenButton(panel.transform, "DlgCancel", new Vector3(100f * F, -150, 0), 160, 52, "取消", 22,
                delegate { CloseImportDialog(); });
            Ngui.CleanHandlers();
        }

        static void CloseImportDialog()
        {
            if (importDialog != null) UnityEngine.Object.Destroy(importDialog);
            importDialog = null;
            importPathLabel = null;
            dialogParas.Clear();
        }

        // UI 调试/无头通道：直接设定待导入路径（配合 mgr uiclick ImportDialog/DlgPanel/DlgOk）。
        public static string SetImportPath(string text)
        {
            if (importDialog == null) return "import dialog not open";
            importPath = text;
            if (importPathLabel != null) Ngui.SetText(importPathLabel, string.IsNullOrEmpty(text) ? "（未选择）" : text);
            return "import path set";
        }

        // ---------------------------------------------------------------- mod list

        static void RebuildModList()
        {
            Ngui.DepthOffset = DepthBase;   // rows must outrank the root background collider
            DestroyAll(modNodes);
            modRows.Clear();
            List<ModRecord> all = ModRegistry.Scan();
            lastModCount = all.Count;

            for (int i = 0; i < all.Count; i++)
            {
                ModRecord r = all[i];
                string folder = r.Folder;
                float y = LeftH / 2f - 36f * Hv - i * RowStepL;
                ModRow row = new ModRow();
                row.Folder = folder;
                row.Node = Ngui.Node("ModRow" + i, leftContent.transform, new Vector3(0, y, 0));
                modNodes.Add(row.Node);

                GameObject nm = Ngui.Node("Name", row.Node.transform, new Vector3(-Half + 40f - LX, 0, 0));
                row.Name = Ngui.Label(nm, uiFont, r.Kind == "data" ? r.Name + "〔数据〕" : r.Name, 26, Color.white, 5, "Left", "Left", false, 0);
                Shadow(row.Name);
                Ngui.Set(row.Name, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.Set(row.Name, "mWidth", (int)(260f * K));
                Ngui.Set(row.Name, "mHeight", 44);
                Ngui.MarkChanged(row.Name);
                Ngui.Box(nm, 260f * K, 48, style != null && style.Trigger);
                Ngui.Click(nm, delegate { selected = folder; logView = false; RebuildDetail(); RefreshSelection(); });
                WireScroll(nm, true);

                row.Check = CheckBox(row.Node.transform, "Toggle", new Vector3(-60f * K, 0, 0), r.Enabled, 4,
                    delegate
                    {
                        ModRecord x = ModRegistry.Find(folder);
                        if (x != null) feedback = ModOps.SetEnabled(folder, !x.Enabled);
                        RefreshLabels();
                    });
                WireScroll(row.Check, true);

                GameObject st = Ngui.Node("Status", row.Node.transform, new Vector3(30f * K, 0, 0));
                row.Status = Ngui.Label(st, uiFont, r.StatusCn, 22, StatusColor(r), 5, "Left", "Left", false, 0);

                if (r.Kind != "data")
                {
                    GameObject up = Frame(row.Node.transform, "Up", new Vector3(150f * K, 0, 0), 36, 4);
                    Ngui.Box(up, 36, 36, style != null && style.Trigger);
                    Ngui.Click(up, delegate { feedback = ModOps.Move(folder, "up"); RebuildModList(); });
                    Ngui.Label(Ngui.Node("UpLbl", up.transform, Vector3.zero), uiFont, "▲", 18, Gold, 5, "Center", "Center", false, 0);
                    WireScroll(up, true);
                    GameObject dn = Frame(row.Node.transform, "Down", new Vector3(200f * K, 0, 0), 36, 4);
                    Ngui.Box(dn, 36, 36, style != null && style.Trigger);
                    Ngui.Click(dn, delegate { feedback = ModOps.Move(folder, "down"); RebuildModList(); });
                    Ngui.Label(Ngui.Node("DownLbl", dn.transform, Vector3.zero), uiFont, "▼", 18, Gold, 5, "Center", "Center", false, 0);
                    WireScroll(dn, true);
                }

                // 优先级对数据 Mod 有意义（重合裁决权），照常显示
                GameObject pr = Ngui.Node("Prio", row.Node.transform, new Vector3(260f * K, 0, 0));
                row.Prio = Ngui.Label(pr, uiFont, "P:" + r.Priority, 22, Color.white, 5, "Left", "Left", false, 0);

                modRows.Add(row);
            }
            leftMaxY = Mathf.Max(0f, all.Count * RowStepL + 20f * Hv - LeftH);
            if (leftContent != null) leftContent.transform.localPosition = Vector3.zero;
            RefreshSelection();
            Ngui.CleanHandlers();
        }

        static void RefreshSelection()
        {
            foreach (ModRow row in modRows)
            {
                bool sel = string.Equals(row.Folder, selected, StringComparison.OrdinalIgnoreCase);
                Ngui.SetColor(row.Name, sel ? Gold : Color.white);
            }
        }

        static Color StatusColor(ModRecord r)
        {
            switch (r.Status)
            {
                case "running": return new Color(0.45f, 0.95f, 0.45f);
                case "linked": return new Color(0.45f, 0.95f, 0.45f);
                case "dormant": return new Color(0.62f, 0.62f, 0.62f);
                case "unlinked": return new Color(0.62f, 0.62f, 0.62f);
                case "unloaded": return new Color(0.95f, 0.8f, 0.3f);
                case "version-mismatch": return new Color(0.95f, 0.8f, 0.3f);
                default: return new Color(0.95f, 0.35f, 0.3f);
            }
        }

        // ---------------------------------------------------------------- detail

        static void RebuildDetail()
        {
            Ngui.DepthOffset = DepthBase;
            DestroyAll(detailNodes);
            cfgRows.Clear();
            logLabel = null;
            if (root == null) return;

            List<ModRecord> all = ModRegistry.Scan();
            ModRecord r = null;
            foreach (ModRecord x in all)
                if (string.Equals(x.Folder, selected, StringComparison.OrdinalIgnoreCase)) { r = x; break; }
            if (r == null && all.Count > 0) { r = all[0]; selected = r.Folder; RefreshSelection(); }
            if (r == null)
            {
                Ngui.SetText(selNameLabel, "（没有发现任何 Mod）");
                Ngui.SetText(descLabel, "");
                return;
            }
            string folder = r.Folder;
            Ngui.SetText(selNameLabel, r.Name + (r.Version.Length > 0 ? "  v" + r.Version : ""));
            Ngui.SetText(authorLabel, r.Author);
            Ngui.SetText(descLabel, r.Description);
            Ngui.SetText(prioValLabel, r.Priority.ToString());
            GameObject bm = GameObject.Find("BtnManifest");
            if (bm != null)
            {
                Transform bl = bm.transform.Find("BtnManifestLbl");
                if (bl != null)
                {
                    Component lc = bl.GetComponent(Ngui.T("UILabel"));
                    Ngui.SetText(lc, r.Kind == "data" ? "移除数据Mod" : (r.InManifest ? "移出清单" : "加入清单"));
                }
            }
            GameObject blog = GameObject.Find("BtnLog");
            if (blog != null)
            {
                Transform bl2 = blog.transform.Find("BtnLogLbl");
                if (bl2 != null) Ngui.SetText(bl2.GetComponent(Ngui.T("UILabel")), logView ? "返回配置" : "查看日志");
            }

            float contentH;
            if (logView)
            {
                GameObject lg = Ngui.Node("LogView", rightContent.transform, new Vector3(40f - RX, RightH / 2f - 20f * Hv, 0));
                logLabel = Ngui.Label(lg, uiFont, ModOps.LogTail(folder, ManagerConfig.LogLines), 16,
                    new Color(0.85f, 0.85f, 0.8f), 5, "TopLeft", "Left", true, (int)(ClipW - 80f));
                Ngui.Set(logLabel, "mEncoding", false);
                detailNodes.Add(lg);
                contentH = 4000f;   // provisional; RefreshLabels re-clamps from printed height
            }
            else
            {
                contentH = BuildConfigRows(r);
            }
            rightMaxY = Mathf.Max(0f, contentH - RightH);
            if (rightContent != null) rightContent.transform.localPosition = Vector3.zero;
            Ngui.CleanHandlers();
        }

        static float BuildConfigRows(ModRecord r)
        {
            if (r.Kind == "data") return BuildDataInfoRows(r);
            string folder = r.Folder;
            Dictionary<string, string> kv = ReadKv(r);
            List<ConfigField> schema = ConfigSchema.Read(r.Root);
            List<string> keys = new List<string>();
            foreach (ConfigField f in schema) keys.Add(f.Key);
            foreach (KeyValuePair<string, string> pair in kv)
                if (!keys.Contains(pair.Key)) keys.Add(pair.Key);

            for (int j = 0; j < keys.Count; j++)
            {
                string key = keys[j];
                ConfigField f = ConfigSchema.Find(schema, key);
                string val;
                if (!kv.TryGetValue(key, out val)) val = f != null ? f.Default : "";
                float y = RightH / 2f - 32f * Hv - j * RowStepR;

                CfgRow row = new CfgRow();
                row.Key = key;
                row.Field = f;
                row.Node = Ngui.Node("CfgRow" + j, rightContent.transform, new Vector3(0, y, 0));
                detailNodes.Add(row.Node);

                // all left-aligned text in the right column shares one left edge
                // (region left + 20), same as the meta rows and the log view
                GameObject kl = Ngui.Node("Key", row.Node.transform, new Vector3(40f - RX, 0, 0));
                object kll = Ngui.Label(kl, uiFont, f != null ? f.Label : key, 24, Color.white, 5, "Left", "Left", false, 0);
                Shadow(kll);
                Ngui.Set(kll, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.Set(kll, "mWidth", (int)(360f * K));
                Ngui.Set(kll, "mHeight", 44);
                Ngui.MarkChanged(kll);

                string type = f != null ? f.Type : "string";
                if (type == "bool")
                {
                    row.Check = CheckBox(row.Node.transform, "Toggle", new Vector3(60f * K, 0, 0), ConfigFile.IsOn(val), 4,
                        delegate
                        {
                            ModRecord x = ModRegistry.Find(folder);
                            if (x == null) return;
                            Dictionary<string, string> cur = ReadKv(x);
                            string v;
                            bool now = cur.TryGetValue(key, out v) && ConfigFile.IsOn(v);
                            feedback = ModOps.SetConfig(folder, key, now ? "0" : "1");
                            RebuildDetail();
                        });
                    WireScroll(row.Check, false);
                    GameObject sl = Ngui.Node("StateLbl", row.Node.transform, new Vector3(140f * K, 0, 0));
                    row.ValueLabel = Ngui.Label(sl, uiFont, ConfigFile.IsOn(val) ? "开" : "关", 24, Color.white, 5, "Left", "Left", false, 0);
                }
                else if (type == "int" || type == "float")
                {
                    GameObject mi = Frame(row.Node.transform, "Minus", new Vector3(20f * K, 0, 0), 36, 4);
                    Ngui.Box(mi, 36, 36, style != null && style.Trigger);
                    Ngui.Click(mi, delegate { StepValue(folder, key, f, -1); });
                    Ngui.Label(Ngui.Node("MinusLbl", mi.transform, Vector3.zero), uiFont, "−", 20, Color.white, 5, "Center", "Center", false, 0);
                    WireScroll(mi, false);
                    GameObject vn = Ngui.Node("Val", row.Node.transform, new Vector3(100f * K, 0, 0));
                    row.ValueLabel = Ngui.Label(vn, uiFont, val, 24, Color.white, 5, "Center", "Center", false, 0);
                    GameObject pi = Frame(row.Node.transform, "Plus", new Vector3(180f * K, 0, 0), 36, 4);
                    Ngui.Box(pi, 36, 36, style != null && style.Trigger);
                    Ngui.Click(pi, delegate { StepValue(folder, key, f, 1); });
                    Ngui.Label(Ngui.Node("PlusLbl", pi.transform, Vector3.zero), uiFont, "+", 20, Color.white, 5, "Center", "Center", false, 0);
                    WireScroll(pi, false);
                    GameObject strip = Ngui.Node("Strip", row.Node.transform, new Vector3(280f * K, 0, 0));
                    Solid(strip, Color.black, (int)(120f * K), 10, 4);
                    GameObject fill = Ngui.Node("Fill", strip.transform, new Vector3(-60f * K, 0, 0));
                    row.Fill = Solid(fill, Blue, 1, 10, 5);
                    SetFill(row, val, f);
                }
                else if (type == "enum")
                {
                    GameObject cy = FrameRect(row.Node.transform, "Cycle", new Vector3(140f * K, 0, 0), (int)(200f * K), 40, 4);
                    Ngui.Box(cy, 200f * K, 40, style != null && style.Trigger);
                    Ngui.Click(cy, delegate
                    {
                        ModRecord x = ModRegistry.Find(folder);
                        if (x == null) return;
                        Dictionary<string, string> cur = ReadKv(x);
                        string v;
                        cur.TryGetValue(key, out v);
                        feedback = ModOps.SetConfig(folder, key, NextOption(f, v));
                        RebuildDetail();
                    });
                    WireScroll(cy, false);
                    GameObject cyl = Ngui.Node("CycleLbl", cy.transform, Vector3.zero);
                    row.ValueLabel = Ngui.Label(cyl, uiFont, val, 20, Color.white, 5, "Center", "Center", false, 0);
                }
                else
                {
                    GameObject vn = Ngui.Node("Val", row.Node.transform, new Vector3(140f * K, 0, 0));
                    Solid(vn, Color.black, (int)(260f * K), 40, 4);
                    FrameRect(vn.transform, "ValFrame", Vector3.zero, (int)(260f * K), 40, 4);
                    GameObject vl = Ngui.Node("ValLbl", vn.transform, Vector3.zero);
                    row.ValueLabel = Ngui.Label(vl, uiFont, val, 22, Color.white, 5, "Center", "Center", false, 0);
                    row.Input = Ngui.Input(vn, row.ValueLabel, "None", 64);
                    Ngui.Box(vn, 260f * K, 40, style != null && style.Trigger);
                    WireScroll(vn, false);
                }
                // 单项重置按钮（数值/枚举/文本行；bool 开关自身即两态直切，不需要重置）：
                // 删除该键 → 回到 schema 默认/隐式默认 + 热重载
                if (type != "bool")
                {
                    GameObject rb = FrameRect(row.Node.transform, "Reset", new Vector3(400f * K, 0, 0), (int)(100f * K), 40, 4);
                    Ngui.Box(rb, 100f * K, 40, style != null && style.Trigger);
                    Ngui.Click(rb, delegate { feedback = ModOps.ResetConfig(folder, key); RebuildDetail(); });
                    Ngui.Label(Ngui.Node("ResetLbl", rb.transform, Vector3.zero), uiFont, "重置", 20, Color.white, 5, "Center", "Center", false, 0);
                    WireScroll(rb, false);
                }
                cfgRows.Add(row);
            }
            return keys.Count * RowStepR + 20f * Hv;
        }

        // 数据 Mod 详情页：只读信息行（无动态配置；启停=联接建撤）
        static float BuildDataInfoRows(ModRecord r)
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
            rows.Add(new string[] { "手动法", "不走本导入：txt 复制到 游戏根\\Mods\\<游戏版本>\\Config\\TextFiles\\，Image 子目录合并到 游戏根\\Image\\，重启生效；卸载删新增文件（详见文档）" });
            rows.Add(new string[] { "注意", "战斗/剧情一致性建议重启；停用后读 Mod 期存档可能异常；移除=清视图+删库副本" });
            for (int j = 0; j < rows.Count; j++)
            {
                float y = RightH / 2f - 32f * Hv - j * RowStepR;
                GameObject node = Ngui.Node("DataInfo" + j, rightContent.transform, new Vector3(0, y, 0));
                detailNodes.Add(node);
                GameObject kl = Ngui.Node("Key", node.transform, new Vector3(40f - RX, 0, 0));
                object kll = Ngui.Label(kl, uiFont, rows[j][0], 24, Color.white, 5, "Left", "Left", false, 0);
                Shadow(kll);
                Ngui.Set(kll, "mWidth", 150);
                Ngui.Set(kll, "mHeight", 44);
                Ngui.MarkChanged(kll);
                GameObject vl = Ngui.Node("Val", node.transform, new Vector3(200f - RX, 0, 0));
                object vll = Ngui.Label(vl, uiFont, rows[j][1], 20, new Color(0.85f, 0.87f, 0.8f), 5, "TopLeft", "Left", true, (int)(ClipW - 240f));
                Ngui.Set(vll, "mEncoding", false);
            }
            return rows.Count * RowStepR + 20f * Hv;
        }

        static void SetFill(CfgRow row, string val, ConfigField f)
        {
            if (row.Fill == null) return;
            float min = 0, max = 100, x;
            if (f != null && f.HasRange) { min = f.Min; max = f.Max; }
            if (!float.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)) x = min;
            float ratio = max > min ? (x - min) / (max - min) : 0;
            if (ratio < 0) ratio = 0;
            if (ratio > 1) ratio = 1;
            int w = Math.Max(1, (int)(120f * K * ratio));
            Ngui.Set(row.Fill, "mWidth", w);
            Component fc = row.Fill as Component;
            if (fc != null) fc.transform.localPosition = new Vector3(-60f * K + w / 2f, 0, 0);
            Ngui.MarkChanged(row.Fill);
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
            if (!float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)) x = 0;
            x += dir * step;
            string text = f != null && f.Type == "int"
                ? ((int)x).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : x.ToString(System.Globalization.CultureInfo.InvariantCulture);
            feedback = ModOps.SetConfig(folder, key, text);
            RebuildDetail();
        }

        static string NextOption(ConfigField f, string current)
        {
            if (f == null || f.Options == null || f.Options.Length == 0) return current;
            for (int i = 0; i < f.Options.Length; i++)
                if (string.Equals(f.Options[i], current, StringComparison.OrdinalIgnoreCase))
                    return f.Options[(i + 1) % f.Options.Length];
            return f.Options[0];
        }

        // ---------------------------------------------------------------- refresh

        static void RefreshLabels()
        {
            if (root == null) return;
            List<ModRecord> all = ModRegistry.Scan();
            if (all.Count != lastModCount) { RebuildModList(); RebuildDetail(); return; }

            foreach (ModRow row in modRows)
            {
                ModRecord r = null;
                foreach (ModRecord x in all)
                    if (string.Equals(x.Folder, row.Folder, StringComparison.OrdinalIgnoreCase)) { r = x; break; }
                if (r == null) continue;
                Ngui.SetText(row.Status, r.StatusCn);
                Ngui.SetColor(row.Status, StatusColor(r));
                SetCheck(row.Check, r.Enabled);
                if (row.Prio != null) Ngui.SetText(row.Prio, "P:" + r.Priority);
            }

            ModRecord sel = null;
            foreach (ModRecord x in all)
                if (string.Equals(x.Folder, selected, StringComparison.OrdinalIgnoreCase)) { sel = x; break; }
            if (logView && logLabel != null)
            {
                object lh = Ngui.Get(logLabel, "mHeight");
                if (lh is int)
                {
                    rightMaxY = Mathf.Max(0f, (int)lh + 40f * Hv - RightH);
                    ScrollBy(rightContent, 0f, rightMaxY);   // re-clamp after bounds change
                }
            }
            if (sel != null)
            {
                Ngui.SetText(prioValLabel, sel.Priority.ToString());
                if (!logView)
                {
                    Dictionary<string, string> kv = ReadKv(sel);
                    foreach (CfgRow row in cfgRows)
                    {
                        if (row.Input != null)
                        {
                            object s = Ngui.Get(row.Input, "selected");
                            if (s is bool && (bool)s) continue;
                        }
                        string v;
                        if (!kv.TryGetValue(row.Key, out v)) v = row.Field != null ? row.Field.Default : "";
                        if (row.Field != null && row.Field.Type == "bool")
                        {
                            SetCheck(row.Check, ConfigFile.IsOn(v));
                            Ngui.SetText(row.ValueLabel, ConfigFile.IsOn(v) ? "开" : "关");
                        }
                        else
                        {
                            Ngui.SetText(row.ValueLabel, v);
                            SetFill(row, v, row.Field);
                        }
                    }
                }
            }
            Ngui.SetText(feedbackLabel, feedback);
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
                    RebuildDetail();
                    return;
                }
                row.WasSelected = sel;
            }
        }

        // ---------------------------------------------------------------- settings entry

        static void EnsureEntry()
        {
            if (entryBtn != null) return;
            GameObject system = GameObject.Find("cFormSystem");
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
            Vector3 anchor = ToPos(tp, sorted[2]);           // 系统设定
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

        // The game's hover marks (m_SelectLogoList) are matched by each logo's OWN
        // SelectBtn.m_iIndex and sit at fixed slots; shifting planks down without
        // shifting the marks makes hover circles land one row off. Shift every mark
        // with index>=3 down one slot and give our plank a cloned mark on onHover
        // (with the game's +5x hover nudge for parity).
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
                    if (idx == 3) l3 = g;   // clone the slot-3 mark: same pivot/anchors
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
            GameObject system = GameObject.Find("cFormSystem");
            bool active = false;
            if (system != null)
            {
                Transform g = system.transform.Find("Group");
                active = g != null && g.gameObject.activeSelf;
            }
            if (active && !lastGroupActive)
            {
                // mirror SystemOpen: reset hover marks on every menu open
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