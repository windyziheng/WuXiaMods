// PickerUI.cs - 养成模式闲逛事件自选水墨圆角浮窗（UiKit v6 风格）。
//
// 视觉与交互要点：
//   * 全屏半透明墨色遮罩（点击空白无损返回）+ 居中双框水墨青玉圆角浮窗（自动适配 16:9 / 非 16:9）
//   * 顶栏：地点玉牌 + 32px 金字阴影主标题 + 事件数/结局数胶囊 + 快捷切地点横排胶囊 + 返回按钮
//   * 主体：自适应高度（1~2条紧凑、3~4条双排、5+条滚动画布+胶囊滚动条）的 2 列宽松卡片网格
//   * 卡片：1 个大主 Q 版头像（110x110 + 金/青边 + 底部人物名签）+ 0~3 个小辅头像（44~52px）
//           + 25px 醒目暖白/鎏金阴影标题（单行自适应防折行）+ 分色圆角多标签胶囊 + 简述提示 + 悬停高光
//   * 契约：注册 cFormWanderPicker 与 GameGlobal.m_bCFormOpen，ESC 延迟一帧关闭不穿透系统菜单，
//           右键/返回按钮/点击遮罩均零消耗取消。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WanderPicker
{
    public static class PickerUI
    {
        public static bool IsOpen { get; private set; }
        public static LocInfo CurrentLoc { get; private set; }
        public static int CurrentCandidateCount { get { return currentCandidates != null ? currentCandidates.Count : 0; } }

        const string FormName = "cFormWanderPicker";

        static GameObject root;
        static Component currentUid;
        static List<Candidate> currentCandidates;
        static GameObject scrollContent;
        static ScrollBarRef scrollBar;
        static float maxScrollY;
        static int openFrame;
        static bool pendingEscClose;

        // 设计空间度量（沿用 ManagerUI 相机实测公式，同时跟踪物理分辨率变化）
        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;
        static int builtScreenW, builtScreenH;
        static int uiLayer;
        static object uiFont;
        static WidgetStyle style;

        // 布局常量（固定浮窗基准尺寸 1360x786，切地点高度严格恒定；不同分辨率下按安全视口等比适配）
        const int ModalW = 1360;
        const int FixedModalH = 786;
        const int CardW = 614;
        const int CardH = 174;
        const int ColGap = 20;
        const int RowGap = 14;
        const int TopPad = 14;
        const int BotPad = 14;
        const int FooterH = 54;

        // 色板（与 ModManager 水墨青玉金体系严格统一）
        static readonly Color ScrimCol = new Color(0.010f, 0.024f, 0.034f, 0.72f);
        static readonly Color ShadowHalo = new Color(0.0f, 0.0f, 0.0f, 0.48f);
        static readonly Color ModalBg = new Color(0.030f, 0.066f, 0.086f, 0.96f);
        static readonly Color HeaderBg = new Color(0.052f, 0.138f, 0.168f, 0.38f);
        static readonly Color FooterBg = new Color(0.022f, 0.050f, 0.066f, 0.74f);
        static readonly Color DividerCol = new Color(0.14f, 0.54f, 0.58f, 0.42f);
        static readonly Color GoldHairline = new Color(0.88f, 0.78f, 0.48f, 0.38f);
        static readonly Color Teal = UiKit.Teal;
        static readonly Color TealBright = UiKit.TealBright;
        static readonly Color Gold = UiKit.Gold;
        static readonly Color Ivory = new Color(0.96f, 0.97f, 0.96f, 1f);
        static readonly Color MistText = new Color(0.76f, 0.86f, 0.87f, 0.96f);
        static readonly Color MutedText = new Color(0.58f, 0.70f, 0.72f, 0.92f);

        // 卡片分态色
        static readonly Color CardNormBg = new Color(0.038f, 0.082f, 0.108f, 0.84f);
        static readonly Color CardNormHov = new Color(0.086f, 0.208f, 0.248f, 0.95f);
        static readonly Color CardNormBd = new Color(0.11f, 0.44f, 0.49f, 0.68f);
        static readonly Color CardNormBdHov = new Color(0.24f, 0.74f, 0.80f, 0.96f);

        static readonly Color CardEndBg = new Color(0.056f, 0.114f, 0.138f, 0.90f);
        static readonly Color CardEndHov = new Color(0.110f, 0.232f, 0.258f, 0.97f);
        static readonly Color CardEndBd = new Color(0.84f, 0.72f, 0.40f, 0.82f);
        static readonly Color CardEndBdHov = new Color(0.98f, 0.88f, 0.56f, 1.0f);

        static readonly Color CardWarnBg = new Color(0.095f, 0.080f, 0.082f, 0.92f);
        static readonly Color CardWarnHov = new Color(0.165f, 0.140f, 0.132f, 0.97f);
        static readonly Color CardWarnBd = new Color(0.92f, 0.42f, 0.26f, 0.88f);
        static readonly Color CardWarnBdHov = new Color(1.00f, 0.58f, 0.36f, 1.0f);

        static readonly Color CardAffBg = new Color(0.042f, 0.094f, 0.118f, 0.86f);
        static readonly Color CardAffHov = new Color(0.090f, 0.215f, 0.255f, 0.96f);
        static readonly Color CardAffBd = new Color(0.26f, 0.60f, 0.66f, 0.72f);

        // 标签色板（5 大语义分级）
        static readonly Color TagRouteBg = new Color(0.56f, 0.13f, 0.15f, 0.95f);
        static readonly Color TagRouteBd = new Color(0.96f, 0.44f, 0.38f, 0.96f);
        static readonly Color TagRouteTx = new Color(1.00f, 0.95f, 0.88f, 1f);

        static readonly Color TagHeroBg = new Color(0.46f, 0.14f, 0.30f, 0.94f);
        static readonly Color TagHeroBd = new Color(0.92f, 0.48f, 0.68f, 0.94f);
        static readonly Color TagHeroTx = new Color(1.00f, 0.94f, 0.97f, 1f);

        static readonly Color TagComboBg = new Color(0.44f, 0.30f, 0.08f, 0.94f);
        static readonly Color TagComboBd = new Color(0.94f, 0.78f, 0.36f, 0.95f);
        static readonly Color TagComboTx = new Color(1.00f, 0.96f, 0.84f, 1f);

        static readonly Color TagWarnBg = new Color(0.62f, 0.18f, 0.06f, 0.96f);
        static readonly Color TagWarnBd = new Color(1.00f, 0.56f, 0.24f, 1.00f);
        static readonly Color TagWarnTx = new Color(1.00f, 0.96f, 0.84f, 1f);

        static readonly Color TagAffBg = new Color(0.11f, 0.26f, 0.30f, 0.90f);
        static readonly Color TagAffBd = new Color(0.44f, 0.74f, 0.78f, 0.86f);
        static readonly Color TagAffTx = new Color(0.86f, 0.97f, 0.98f, 1f);

        // 剩余回合紧迫度 5 级色板（朱红预警 / 琥珀橙 / 鎏金 / 雾青 / 淡灰青长期有效）
        static readonly Color RemCritBg = new Color(0.64f, 0.12f, 0.10f, 0.96f);
        static readonly Color RemCritBd = new Color(1.00f, 0.44f, 0.36f, 1.00f);
        static readonly Color RemCritTx = new Color(1.00f, 0.96f, 0.90f, 1.00f);

        static readonly Color RemUrgBg = new Color(0.56f, 0.24f, 0.06f, 0.95f);
        static readonly Color RemUrgBd = new Color(1.00f, 0.62f, 0.26f, 0.98f);
        static readonly Color RemUrgTx = new Color(1.00f, 0.95f, 0.84f, 1.00f);

        static readonly Color RemSoonBg = new Color(0.40f, 0.28f, 0.08f, 0.92f);
        static readonly Color RemSoonBd = new Color(0.92f, 0.78f, 0.40f, 0.92f);
        static readonly Color RemSoonTx = new Color(1.00f, 0.96f, 0.84f, 1.00f);

        static readonly Color RemNormBg = new Color(0.08f, 0.24f, 0.28f, 0.88f);
        static readonly Color RemNormBd = new Color(0.30f, 0.68f, 0.74f, 0.82f);
        static readonly Color RemNormTx = new Color(0.86f, 0.96f, 0.98f, 1.00f);

        static readonly Color RemPermBg = new Color(0.06f, 0.14f, 0.17f, 0.78f);
        static readonly Color RemPermBd = new Color(0.24f, 0.44f, 0.48f, 0.62f);
        static readonly Color RemPermTx = new Color(0.66f, 0.78f, 0.80f, 0.94f);

        // ---------------------------------------------------------------- form-open 契约（P17 防穿透）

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

        // ---------------------------------------------------------------- 公开生命周期

        public static void Open(Component uid, LocInfo loc, List<Candidate> candidates)
        {
            if (uid == null || loc == null || candidates == null || candidates.Count == 0 ||
                !WanderHook.IsLocationUnlocked(uid, loc.BtnId))
            {
                Close();
                return;
            }

            ModBus.CloseOtherOverlays("WanderPicker");
            currentUid = uid;
            CurrentLoc = loc;
            currentCandidates = candidates;
            pendingEscClose = false;
            openFrame = Time.frameCount;
            IsOpen = true;

            Rebuild();
            RegisterForm(true);
            SetCFormOpen(true);

            if (Config.Verbose)
                Log.Line("picker open: " + loc.Name + " (" + candidates.Count + " candidates)");
        }

        public static void Refresh()
        {
            if (!IsOpen || CurrentLoc == null) return;
            Component uid = WanderHook.FindActiveUIDevelop();
            if (uid == null || !WanderHook.IsLocationUnlocked(uid, CurrentLoc.BtnId)) { Close(); return; }
            EventCatalog.Load(false);
            List<Candidate> cands = WanderHook.QueryCandidates(uid, CurrentLoc.IType, false);
            if (cands.Count == 0) { Close(); return; }
            ModBus.CloseOtherOverlays("WanderPicker");
            currentUid = uid;
            currentCandidates = cands;
            Rebuild();
        }

        public static void Close()
        {
            bool wasOpen = IsOpen;
            IsOpen = false;
            pendingEscClose = false;
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            scrollContent = null;
            scrollBar = null;
            maxScrollY = 0f;
            currentUid = null;
            CurrentLoc = null;
            currentCandidates = null;

            RegisterForm(false);
            IList names = FormNames();
            SetCFormOpen(names != null && names.Count > 0);

            if (wasOpen && Config.Verbose) Log.Line("picker close");
        }

        public static void ScrollTest(float dy)
        {
            if (!IsOpen || scrollContent == null) return;
            UiKit.ScrollBy(scrollContent, dy, maxScrollY);
            if (scrollBar != null) scrollBar.Sync(scrollContent.transform.localPosition.y, maxScrollY);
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

            // 自动退出保护：离开养成界面、事件已启动或打开 F9 管理器时自动收起
            Component uid = WanderHook.FindActiveUIDevelop();
            if (uid == null || WanderHook.IsUIDevelopBusy(uid))
            {
                Close();
                return;
            }
            if (ModBus.IsAnyOverlayOpen("WanderPicker"))
            {
                Close();
                return;
            }

            // ESC 延迟一帧关闭（P17），确保不穿透唤出原版 cFormSystem（受统一录键状态保护）
            try
            {
                if (!HotkeyClient.IsCapturing() && HotkeyClient.RawKeyDown(KeyCode.Escape))
                {
                    pendingEscClose = true;
                }
            }
            catch { }

            if (!CFormOpen()) SetCFormOpen(true);
            IList hn = FormNames();
            if (hn != null && !hn.Contains(FormName)) hn.Add(FormName);

            // 分辨率/窗口缩放热变化时立即重建适配
            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : null;
            if (uiRoot != null)
            {
                MeasureDesignSpace(uiRoot);
                if (Mathf.Abs(Wd - builtW) > 1f || Mathf.Abs(Hd - builtH) > 1f ||
                    Screen.width != builtScreenW || Screen.height != builtScreenH)
                {
                    Rebuild();
                    return;
                }
            }

            if (root == null) { Close(); return; }

            if (scrollBar != null && scrollContent != null)
                scrollBar.Sync(scrollContent.transform.localPosition.y, maxScrollY);
        }

        // ---------------------------------------------------------------- 构建浮窗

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
        }

        static int ComputeDepthBase(GameObject uiRoot)
        {
            int depthBase = 120;
            try
            {
                Type pt = Ngui.T("UIPanel");
                Component rp = uiRoot.GetComponent(pt);
                IEnumerable ws = rp != null ? Ngui.Get(rp, "widgets") as IEnumerable : null;
                int max = 0;
                if (ws != null)
                {
                    foreach (object w in ws)
                    {
                        object d = Ngui.Get(w, "mDepth");
                        if (d is int && (int)d > max) max = (int)d;
                    }
                }
                if (max + 20 > depthBase) depthBase = max + 20;
            }
            catch { }
            return depthBase;
        }

        static void Rebuild()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            scrollContent = null;
            scrollBar = null;
            maxScrollY = 0f;

            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : null;
            if (uiRoot == null) return;
            uiFont = Ngui.FindUIFont("ChnieseFont");
            if (uiFont == null) { Log.Line("PickerUI: ChnieseFont missing"); return; }

            GameObject devGo = GameObject.Find("cFormDevelop");
            uiLayer = devGo != null ? devGo.layer : uiRoot.layer;

            if (style == null)
            {
                GameObject sys = GameObject.Find("cFormSystem");
                if (sys != null)
                {
                    Transform grp = sys.transform.Find("Group");
                    if (grp != null)
                        foreach (Transform c in grp)
                            if (c.name == "BtnSystemBase") { style = Ngui.ReadButtonStyle(c.gameObject); break; }
                }
                if (style == null) style = new WidgetStyle();
            }

            MeasureDesignSpace(uiRoot);
            builtW = Wd; builtH = Hd;
            builtScreenW = Screen.width; builtScreenH = Screen.height;

            int depthBase = ComputeDepthBase(uiRoot);
            int prevOffset = Ngui.DepthOffset;
            Ngui.DepthOffset = depthBase;
            try
            {
                BuildTree(uiRoot.transform, depthBase);
                SetLayerRecursive(root, uiLayer);
            }
            finally
            {
                Ngui.DepthOffset = prevOffset;
            }
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        sealed class LocTabInfo
        {
            public LocInfo Loc;
            public int Count;
            public int EndingCount;
        }

        static void BuildTree(Transform uiRoot, int depthBase)
        {
            root = Ngui.Node(FormName, uiRoot, Vector3.zero);
            Ngui.Panel(root, depthBase);

            // 全屏暗墨遮罩（点击空白关闭，零消耗返回）
            GameObject scrim = Ngui.Node("Scrim", root.transform, Vector3.zero);
            UiKit.Solid(scrim, ScrimCol, (int)Wd + 40, (int)Hd + 40, 0);
            Ngui.Box(scrim, Wd + 40f, Hd + 40f, style != null && style.Trigger);
            Ngui.Click(scrim, delegate
            {
                if (Time.frameCount > openFrame) Close();
            });

            // 收集顶部快捷切地点信息（仅含按游戏进度已解锁且有可触发事件的地点 + 当前地点）
            List<LocTabInfo> locTabs = new List<LocTabInfo>();
            if (Config.QuickLocTabs && currentUid != null)
            {
                Dictionary<int, bool> unlockMap = WanderHook.GetLocationUnlockMap(currentUid);
                for (int i = 0; i < WanderHook.Locations.Length; i++)
                {
                    LocInfo li = WanderHook.Locations[i];
                    bool unlocked;
                    if (!unlockMap.TryGetValue(li.BtnId, out unlocked) || !unlocked) continue;
                    List<Candidate> lc = li.IType == CurrentLoc.IType
                        ? currentCandidates
                        : WanderHook.QueryCandidates(currentUid, li.IType, false);
                    if (lc.Count == 0 && li.IType != CurrentLoc.IType) continue;
                    int endCnt = 0;
                    for (int j = 0; j < lc.Count; j++)
                        if (lc[j].Meta != null && lc[j].Meta.IsHardEnding()) endCnt++;
                    LocTabInfo ti = new LocTabInfo();
                    ti.Loc = li;
                    ti.Count = lc.Count;
                    ti.EndingCount = endCnt;
                    locTabs.Add(ti);
                }
            }

            bool showTabs = Config.QuickLocTabs && locTabs.Count > 1;
            int headerH = showTabs ? 124 : 78;

            // 固定浮窗基准高度（切换任意地点不跳动），内部滚动区与多分辨率安全区自动等比适配
            int count = currentCandidates.Count;
            int rows = (count + 1) / 2;
            int totalContentH = TopPad + rows * CardH + Math.Max(0, rows - 1) * RowGap + BotPad;
            int modalH = FixedModalH;
            int scrollH = modalH - headerH - FooterH;
            if ((scrollH & 1) != 0) scrollH--;

            // 按当前真实视口可用安全区等比缩放（左右/顶部留边与底部养成工具栏高度均按 Hd/Wd 等比换算，全分辨率与长宽比零裁切）
            float sidePad = Mathf.Max(24f, Wd * (40f / 1920f));
            float topSafePad = Mathf.Max(24f, Hd * (45f / 1080f));
            float botBarPad = Mathf.Max(90f, Hd * (165f / 1080f));
            float usableW = Mathf.Max(320f, Wd - sidePad * 2f);
            float usableH = Mathf.Max(240f, Hd - topSafePad - botBarPad);
            float scale = Mathf.Min(usableW / ModalW, usableH / modalH);
            if (scale > 1.0f) scale = 1.0f;
            if (scale < 0.40f) scale = 0.40f;
            float topSafe = Hd * 0.5f - topSafePad;
            float botSafe = -Hd * 0.5f + botBarPad;
            float modalY = (topSafe + botSafe) * 0.5f;
            GameObject modal = Ngui.Node("ModalBox", root.transform, new Vector3(0f, modalY, 0f));
            modal.transform.localScale = new Vector3(scale, scale, 1f);

            // 浮窗外投影 + 主体圆角底板 + 吞点击碰撞体
            UiKit.RoundSolid(modal.transform, "DropShadow", new Vector3(0f, -4f, 0f), ModalW + 18, modalH + 18, 22, ShadowHalo, 1);
            RoundRef bodyRef = UiKit.RoundSolid(modal.transform, "ModalBody", Vector3.zero, ModalW, modalH, 16, ModalBg, 2);
            Ngui.Box(bodyRef.Root, ModalW, modalH, style != null && style.Trigger);
            Ngui.Click(bodyRef.Root, delegate { });

            float topY = modalH * 0.5f;
            float botY = -modalH * 0.5f;

            // 顶部青墨底带与底部信息底带
            UiKit.RoundSolid(modal.transform, "HeaderBand", new Vector3(0f, topY - headerH * 0.5f - 2f, 0f),
                ModalW - 10, headerH - 4, 13, HeaderBg, 3);
            UiKit.RoundSolid(modal.transform, "FooterBand", new Vector3(0f, botY + FooterH * 0.5f + 2f, 0f),
                ModalW - 10, FooterH - 4, 13, FooterBg, 3);

            // 双层圆角边框（外青玉 + 内金丝）
            UiKit.RoundFrame(modal.transform, "OuterFrame", Vector3.zero, ModalW, modalH, 16, 2, TealBright, 4);
            UiKit.RoundFrame(modal.transform, "InnerGold", Vector3.zero, ModalW - 8, modalH - 8, 13, 1, GoldHairline, 4);

            // 顶/底分隔细线
            UiKit.Solid(Ngui.Node("HeaderLine", modal.transform, new Vector3(0f, topY - headerH, 0f)),
                DividerCol, ModalW - 44, 2, 5);
            UiKit.Solid(Ngui.Node("FooterLine", modal.transform, new Vector3(0f, botY + FooterH, 0f)),
                DividerCol, ModalW - 44, 2, 5);

            // ---- 顶栏第一行：地点玉牌 + 大号金字标题 + 统计胶囊 + 返回钮 ----
            float row1Y = topY - 39f;
            float leftEdge = -ModalW * 0.5f + 28f;
            float rightEdge = ModalW * 0.5f - 28f;

            // 「闲逛」玉章胶囊
            UiKit.RoundSolid(modal.transform, "LocBadgeBg", new Vector3(leftEdge + 38f, row1Y, 0f), 76, 32, 10,
                new Color(0.08f, 0.30f, 0.34f, 0.94f), 5);
            UiKit.RoundFrame(modal.transform, "LocBadgeBd", new Vector3(leftEdge + 38f, row1Y, 0f), 76, 32, 10, 1, TealBright, 6);
            Ngui.Label(Ngui.Node("LocBadgeLbl", modal.transform, new Vector3(leftEdge + 38f, row1Y, 0f)),
                uiFont, "闲逛", 18, Ivory, 7, "Center", "Center", false, 0);

            // 34px 醒目鎏金阴影地点标题
            object titleLbl = Ngui.Label(Ngui.Node("LocTitle", modal.transform, new Vector3(leftEdge + 90f, row1Y + 1f, 0f)),
                uiFont, CurrentLoc.Name, 34, Gold, 7, "Left", "Left", false, 0);
            UiKit.Shadow(titleLbl);

            // 可触发数 + 结局关键数统计
            int curEndings = 0;
            for (int i = 0; i < count; i++)
                if (currentCandidates[i].Meta != null && currentCandidates[i].Meta.IsHardEnding()) curEndings++;

            float statX = leftEdge + 90f + EstimateTextWidth(CurrentLoc.Name, 34) + 22f;
            string statStr = "当前可触发 " + count + " 项";
            if (curEndings > 0) statStr += "   ·   含 " + curEndings + " 项结局/路线关键";
            int statW = MakeEven(Mathf.RoundToInt(EstimateTextWidth(statStr, 18)) + 30);
            UiKit.RoundSolid(modal.transform, "StatBg", new Vector3(statX + statW * 0.5f, row1Y, 0f), statW, 30, 14,
                new Color(0.03f, 0.10f, 0.13f, 0.78f), 5);
            UiKit.RoundFrame(modal.transform, "StatBd", new Vector3(statX + statW * 0.5f, row1Y, 0f), statW, 30, 14, 1,
                curEndings > 0 ? new Color(0.84f, 0.72f, 0.42f, 0.62f) : new Color(0.14f, 0.48f, 0.54f, 0.55f), 6);
            Ngui.Label(Ngui.Node("StatLbl", modal.transform, new Vector3(statX + statW * 0.5f, row1Y, 0f)),
                uiFont, statStr, 18, curEndings > 0 ? new Color(0.95f, 0.87f, 0.62f, 1f) : MistText, 7,
                "Center", "Center", false, 0);

            // 右上角「返回」按钮
            UiKit.GhostButton(modal.transform, "BtnReturn", new Vector3(rightEdge - 68f, row1Y, 0f), 136, 40,
                "返回  ESC", 19, TealBright, Ivory, delegate { Close(); }, uiFont, style);

            // 顶栏当前历法与回合胶囊（开启剩余回合显示时展示，与左侧统计胶囊与右侧返回钮保留安全间距）
            if (Config.ShowRemainingRounds && currentUid != null)
            {
                int curR = WanderHook.GetCurrentRound(currentUid);
                int maxR = WanderHook.GetMaxCultivationRound();
                string dateTxt = WanderHook.FormatCurrentDate(currentUid);
                string roundStr = (string.IsNullOrEmpty(dateTxt) ? "" : (dateTxt + "  ·  ")) +
                                  "第 " + curR + " / " + maxR + " 回合";
                int roundW = MakeEven(Mathf.RoundToInt(EstimateTextWidth(roundStr, 17)) + 28);
                float roundRight = rightEdge - 136f - 16f;
                float statRight = statX + statW;
                if (roundRight - roundW > statRight + 16f)
                {
                    float roundCX = roundRight - roundW * 0.5f;
                    UiKit.RoundSolid(modal.transform, "RoundBg", new Vector3(roundCX, row1Y, 0f), roundW, 30, 14,
                        new Color(0.03f, 0.10f, 0.13f, 0.82f), 5);
                    UiKit.RoundFrame(modal.transform, "RoundBd", new Vector3(roundCX, row1Y, 0f), roundW, 30, 14, 1,
                        new Color(0.18f, 0.58f, 0.64f, 0.66f), 6);
                    Ngui.Label(Ngui.Node("RoundLbl", modal.transform, new Vector3(roundCX, row1Y, 0f)),
                        uiFont, roundStr, 17, MistText, 7, "Center", "Center", false, 0);
                }
            }

            // ---- 顶栏第二行：快捷切地点横排胶囊 ----
            if (showTabs)
            {
                float tabY = topY - 96f;
                float cursorX = leftEdge;
                for (int i = 0; i < locTabs.Count; i++)
                {
                    LocTabInfo ti = locTabs[i];
                    bool isCur = ti.Loc.IType == CurrentLoc.IType;
                    bool hasEnd = ti.EndingCount > 0;
                    string txt = ti.Loc.Name + " (" + ti.Count + ")";
                    int pillW = MakeEven(Mathf.Max(96, Mathf.RoundToInt(EstimateTextWidth(txt, 17)) + (hasEnd ? 34 : 24)));
                    if (cursorX + pillW > rightEdge) break;

                    float cx = cursorX + pillW * 0.5f;
                    GameObject pill = Ngui.Node("LocTab_" + ti.Loc.IType, modal.transform, new Vector3(cx, tabY, 0f));
                    Color bgN = isCur ? new Color(0.16f, 0.34f, 0.34f, 0.96f) : new Color(0.03f, 0.10f, 0.13f, 0.80f);
                    Color bgH = isCur ? bgN : new Color(0.08f, 0.24f, 0.28f, 0.94f);
                    Color bdN = isCur ? Gold : new Color(0.14f, 0.48f, 0.54f, 0.72f);
                    Color bdH = isCur ? Gold : TealBright;

                    RoundRef pBg = UiKit.RoundSolid(pill.transform, "Bg", Vector3.zero, pillW, 34, 16, bgN, 5);
                    RoundRef pBd = UiKit.RoundFrame(pill.transform, "Bd", Vector3.zero, pillW, 34, 16, isCur ? 2 : 1, bdN, 6);

                    float lblOff = hasEnd ? 6f : 0f;
                    if (hasEnd)
                    {
                        UiKit.Circle(Ngui.Node("EndDot", pill.transform, new Vector3(-pillW * 0.5f + 13f, 0f, 0f)),
                            Gold, 8, 7);
                    }
                    Ngui.Label(Ngui.Node("Lbl", pill.transform, new Vector3(lblOff, 0f, 0f)),
                        uiFont, txt, 17, isCur ? Gold : Ivory, 7, "Center", "Center", false, 0);

                    if (!isCur)
                    {
                        Ngui.Box(pill, pillW, 34, style != null && style.Trigger);
                        UiKit.AddRoundHover(pill, pBg, bgN, bgH, pBd, bdN, bdH);
                        LocInfo targetLoc = ti.Loc;
                        Ngui.Click(pill, delegate
                        {
                            if (Input.GetMouseButtonUp(1)) return;
                            SwitchLocation(targetLoc);
                        });
                    }
                    cursorX += pillW + 10f;
                }
            }

            // ---- 中部滚动卡片区 ----
            float scrollCY = (topY - headerH + botY + FooterH) * 0.5f;
            float scrollW = ModalW - 24f;
            GameObject scrollArea = UiKit.ScrollArea(modal.transform, "CardsScroll", 0f, scrollCY,
                scrollW, scrollH, depthBase + 2, style, out scrollContent);

            maxScrollY = Mathf.Max(0f, totalContentH - scrollH);
            Func<float> getMaxY = delegate { return maxScrollY; };
            UiKit.WireScroll(scrollArea, scrollContent, getMaxY);

            scrollBar = UiKit.AttachScrollBar(scrollArea, scrollContent, scrollW, scrollH, style, getMaxY);

            // 布局全部候选卡片（单条水平居中，多条标准双列网格）
            float topCardY = scrollH * 0.5f - TopPad - CardH * 0.5f;
            float rowPitch = CardH + RowGap;
            float gridShiftX = maxScrollY > 1f ? -10f : 0f;
            float colOffset = (CardW + ColGap) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                Candidate cand = currentCandidates[i];
                int r = i / 2;
                int c = i % 2;
                float cx = (count == 1) ? 0f : ((c == 0 ? -colOffset : colOffset) + gridShiftX);
                float cy = topCardY - r * rowPitch;
                BuildCard(scrollContent.transform, cand, i, new Vector3(cx, cy, 0f), getMaxY);
            }

            if (scrollBar != null) scrollBar.Sync(0f, maxScrollY);

            // ---- 底栏：实时体力状态 + 操作提示 ----
            float footY = botY + FooterH * 0.5f;
            int curPhy = WanderHook.GetCurrentPhysical(currentUid);
            int reqPhy = WanderHook.GetRequiredPhysical(CurrentLoc.BtnId);
            bool enoughPhy = curPhy >= reqPhy;

            Color dotCol = enoughPhy ? new Color(0.42f, 0.90f, 0.56f, 1f) : new Color(0.98f, 0.54f, 0.28f, 1f);
            UiKit.Circle(Ngui.Node("PhyDot", modal.transform, new Vector3(leftEdge + 6f, footY, 0f)), dotCol, 10, 6);

            string phyStr = enoughPhy
                ? ("当前体力：" + curPhy + " / 10   （本次闲逛消耗 " + reqPhy + " 体力，师父好感 -1）")
                : ("体力不足：当前 " + curPhy + " / 10   （本次闲逛需要 " + reqPhy + " 体力，当前仅供预览）");
            Ngui.Label(Ngui.Node("PhyLbl", modal.transform, new Vector3(leftEdge + 22f, footY, 0f)),
                uiFont, phyStr, 17, enoughPhy ? MistText : new Color(1.0f, 0.72f, 0.44f, 1f), 6, "Left", "Left", false, 0);

            string hintStr = maxScrollY > 1f
                ? "左键点击卡片触发  ·  滚轮/拖拽翻页  ·  ESC / 右键 / 点空白无损返回"
                : "左键点击卡片触发  ·  ESC / 右键 / 点空白无损返回";
            Ngui.Label(Ngui.Node("HintLbl", modal.transform, new Vector3(rightEdge, footY, 0f)),
                uiFont, hintStr, 16, MutedText, 6, "Right", "Right", false, 0);
        }

        static void SwitchLocation(LocInfo targetLoc)
        {
            if (targetLoc == null) return;
            Component uid = WanderHook.FindActiveUIDevelop();
            if (uid == null) { Close(); return; }
            if (!WanderHook.IsLocationUnlocked(uid, targetLoc.BtnId)) return;
            EventCatalog.Load(false);
            List<Candidate> cands = WanderHook.QueryCandidates(uid, targetLoc.IType, false);
            if (cands.Count == 0) return;
            ModBus.CloseOtherOverlays("WanderPicker");
            currentUid = uid;
            CurrentLoc = targetLoc;
            currentCandidates = cands;
            Rebuild();
        }

        // ---------------------------------------------------------------- 单张事件卡片构建

        static void BuildCard(Transform parent, Candidate cand, int idx, Vector3 pos, Func<float> getMaxY)
        {
            EventEntry meta = cand.Meta ?? new EventEntry();
            bool hasWarn = meta.HasWarningTag();
            bool isEnd = meta.IsHardEnding();
            bool isAff = meta.IsAffinityOnly();

            GameObject card = Ngui.Node("Card_" + cand.EventId, parent, pos);

            Color bgN = hasWarn ? CardWarnBg : (isEnd ? CardEndBg : (isAff ? CardAffBg : CardNormBg));
            Color bgH = hasWarn ? CardWarnHov : (isEnd ? CardEndHov : (isAff ? CardAffHov : CardNormHov));
            Color bdN = hasWarn ? CardWarnBd : (isEnd ? CardEndBd : (isAff ? CardAffBd : CardNormBd));
            Color bdH = hasWarn ? CardWarnBdHov : (isEnd ? CardEndBdHov : CardNormBdHov);

            RoundRef bgRef = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, CardW, CardH, 12, bgN, 2);
            RoundRef bdRef = UiKit.RoundFrame(card.transform, "Frame", Vector3.zero, CardW, CardH, 12, isEnd ? 2 : 1, bdN, 3);

            // 结局/警示卡片左侧竖向高亮饰条
            if (isEnd || hasWarn)
            {
                Color accentCol = hasWarn ? new Color(0.98f, 0.44f, 0.24f, 0.96f) : Gold;
                UiKit.RoundSolid(card.transform, "AccentBar", new Vector3(-CardW * 0.5f + 7f, 0f, 0f), 6, CardH - 26, 3, accentCol, 4);
            }

            // ---- 左侧人物 Q 版头像区（1 大为主 + 0~3 小为辅）----
            string[] avs = meta.Avatars != null ? meta.Avatars : new string[0];
            bool hasSubAvatars = avs.Length > 1;

            float primX = -CardW * 0.5f + 69f; // -238
            float primY = 14f;
            BuildAvatarBox(card.transform, "PrimaryAv", new Vector3(primX, primY, 0f), 108,
                avs.Length > 0 ? avs[0] : null,
                new Rect(0.02f, 0.04f, 0.96f, 0.94f),
                isEnd ? Gold : TealBright, 2, 12, 4);

            // 主人物名签胶囊（锚定在大头像正下方，与右侧底行时间条严格同一基线 y=-60）
            if (!string.IsNullOrEmpty(meta.PrimaryName))
            {
                float nameY = -60f;
                UiKit.RoundSolid(card.transform, "PNameBg", new Vector3(primX, nameY, 0f), 104, 24, 8,
                    new Color(0.020f, 0.052f, 0.070f, 0.94f), 6);
                UiKit.RoundFrame(card.transform, "PNameBd", new Vector3(primX, nameY, 0f), 104, 24, 8, 1,
                    isEnd ? new Color(0.86f, 0.75f, 0.44f, 0.78f) : new Color(0.16f, 0.54f, 0.60f, 0.72f), 7);
                object nl = Ngui.Label(Ngui.Node("PNameLbl", card.transform, new Vector3(primX, nameY, 0f)),
                    uiFont, meta.PrimaryName, 15, isEnd ? new Color(0.98f, 0.90f, 0.64f, 1f) : Ivory, 8,
                    "Center", "Center", false, 0);
                FitSingleLine(nl, 96, 22);
            }

            // 副人物小头像竖列（0~3 个）
            if (hasSubAvatars)
            {
                int subCount = Math.Min(3, avs.Length - 1);
                float subX = -CardW * 0.5f + 154f; // -153
                int subSize = subCount == 1 ? 52 : (subCount == 2 ? 48 : 44);
                float pitch = subCount == 2 ? 58f : 49f;
                float startY = subCount == 1 ? 14f : (subCount == 2 ? 36f : 50f);

                for (int s = 0; s < subCount; s++)
                {
                    float sy = startY - s * pitch;
                    BuildAvatarBox(card.transform, "SubAv_" + s, new Vector3(subX, sy, 0f), subSize,
                        avs[s + 1],
                        new Rect(0.06f, 0.16f, 0.88f, 0.82f),
                        new Color(0.16f, 0.56f, 0.62f, 0.82f), 1, 8, 4);
                }
            }

            // ---- 右侧信息区（全宽大号标题 + 多标签胶囊 + 简述 + 底部剩余回合与截止时间条）----
            float textLeft = hasSubAvatars ? (-CardW * 0.5f + 190f) : (-CardW * 0.5f + 138f);
            float textRight = CardW * 0.5f - 18f;
            int textW = (int)(textRight - textLeft);

            // 醒目标题独占全宽（26px 暖白/鎏金阴影 + 单行自适应缩放防截断，彻底避免与时间标签挤占）
            string titleText = string.IsNullOrEmpty(meta.Title) ? ("闲逛事件 #" + cand.EventId) : meta.Title;
            Color titleCol = hasWarn ? new Color(1.00f, 0.88f, 0.72f, 1f) : (isEnd ? new Color(1.00f, 0.94f, 0.72f, 1f) : Ivory);
            object titleLbl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(textLeft, 58f, 0f)),
                uiFont, titleText, 26, titleCol, 7, "Left", "Left", false, 0);
            FitSingleLine(titleLbl, textW, 36);
            ApplyTitleShadow(titleLbl, isEnd);

            // 多标签圆角胶囊（支持 1~2 行自动排布）
            float nextY = 20f;
            int usedTagRows = 0;
            if (meta.Tags != null && meta.Tags.Length > 0)
            {
                float curX = textLeft;
                float tagY = 22f;
                int tagRows = 1;
                const int tagH = 24;
                const int tagGapX = 8;
                const int tagGapY = 28;

                for (int t = 0; t < meta.Tags.Length; t++)
                {
                    string rawTag = meta.Tags[t];
                    if (string.IsNullOrEmpty(rawTag)) continue;
                    TagKind kind = EventCatalog.ClassifyTag(rawTag);
                    bool isWarnTag = kind == TagKind.Warning;
                    string dispTag = (rawTag[0] == '\u26A0') ? rawTag.Substring(1) : rawTag;
                    int extraBadge = isWarnTag ? 18 : 0;
                    int tw = MakeEven(Mathf.Max(54, Mathf.RoundToInt(EstimateTextWidth(dispTag, 15)) + 22 + extraBadge));
                    if (curX + tw > textRight && curX > textLeft)
                    {
                        if (tagRows >= 2) break;
                        tagRows++;
                        curX = textLeft;
                        tagY -= tagGapY;
                    }

                    Color tBg, tBd, tTx;
                    GetTagColors(kind, out tBg, out tBd, out tTx);

                    float tx = curX + tw * 0.5f;
                    UiKit.RoundSolid(card.transform, "TagBg_" + t, new Vector3(tx, tagY, 0f), tw, tagH, 11, tBg, 5);
                    UiKit.RoundFrame(card.transform, "TagBd_" + t, new Vector3(tx, tagY, 0f), tw, tagH, 11, 1, tBd, 6);
                    if (isWarnTag)
                    {
                        UiKit.Circle(Ngui.Node("TagWarnDot_" + t, card.transform, new Vector3(curX + 13f, tagY, 0f)),
                            new Color(1.0f, 0.80f, 0.30f, 1f), 14, 7);
                        Ngui.Label(Ngui.Node("TagWarnBang_" + t, card.transform, new Vector3(curX + 13f, tagY, 0f)),
                            uiFont, "!", 13, new Color(0.28f, 0.06f, 0.02f, 1f), 8, "Center", "Center", false, 0);
                        Ngui.Label(Ngui.Node("TagLbl_" + t, card.transform, new Vector3(tx + 8f, tagY, 0f)),
                            uiFont, dispTag, 15, tTx, 7, "Center", "Center", false, 0);
                    }
                    else
                    {
                        Ngui.Label(Ngui.Node("TagLbl_" + t, card.transform, new Vector3(tx, tagY, 0f)),
                            uiFont, dispTag, 15, tTx, 7, "Center", "Center", false, 0);
                    }

                    curX += tw + tagGapX;
                }
                usedTagRows = tagRows;
                nextY = tagY - 19f;
            }
            else
            {
                // 无标签事件：简述居上留白均衡
                nextY = 24f;
            }

            // 简述 / 条件提示（最多两行；2 行标签且开启底部时间条时收为 1 行，确保零碰撞）
            if (Config.ShowSubtitle && !string.IsNullOrEmpty(meta.Note))
            {
                int maxNoteLines = (usedTagRows >= 2 && Config.ShowRemainingRounds) ? 1 : (nextY < -10f ? 1 : 2);
                object subLbl = Ngui.Label(Ngui.Node("Note", card.transform, new Vector3(textLeft, nextY, 0f)),
                    uiFont, meta.Note, 16, MistText, 7, "TopLeft", "Left", true, textW - 6);
                Ngui.Set(subLbl, "mMaxLineCount", maxNoteLines);
                Ngui.MarkChanged(subLbl);
            }

            // 底部时间条（与左侧主人物名签 y=-60 同一水平基线）：剩余回合紧迫胶囊 + 截止历法回合文本
            if (Config.ShowRemainingRounds)
            {
                float timeY = -60f;
                string remText, dlText;
                Color rBg, rBd, rTx, dlCol;
                bool isLastTurn = !cand.IsPermanent && cand.RemainingRounds <= 1;
                GetRemainingBadgeStyle(cand, out remText, out dlText, out rBg, out rBd, out rTx, out dlCol);

                int dotExtra = isLastTurn ? 14 : 0;
                int remW = MakeEven(Mathf.Max(78, Mathf.RoundToInt(EstimateTextWidth(remText, 15)) + 20 + dotExtra));
                float remCX = textLeft + remW * 0.5f;
                UiKit.RoundSolid(card.transform, "RemBg", new Vector3(remCX, timeY, 0f), remW, 24, 11, rBg, 6);
                UiKit.RoundFrame(card.transform, "RemBd", new Vector3(remCX, timeY, 0f), remW, 24, 11, isLastTurn ? 2 : 1, rBd, 7);
                if (isLastTurn)
                {
                    UiKit.Circle(Ngui.Node("RemDot", card.transform, new Vector3(textLeft + 13f, timeY, 0f)),
                        new Color(1.00f, 0.86f, 0.36f, 1.0f), 8, 8);
                    Ngui.Label(Ngui.Node("RemLbl", card.transform, new Vector3(remCX + 6f, timeY, 0f)),
                        uiFont, remText, 15, rTx, 8, "Center", "Center", false, 0);
                }
                else
                {
                    Ngui.Label(Ngui.Node("RemLbl", card.transform, new Vector3(remCX, timeY, 0f)),
                        uiFont, remText, 15, rTx, 8, "Center", "Center", false, 0);
                }

                if (!string.IsNullOrEmpty(dlText))
                {
                    float dlX = textLeft + remW + 10f;
                    int dlMaxW = Math.Max(80, (int)(textRight - dlX - 88f)); // 右侧为悬停「点击触发 ▶」预留安全间距
                    object dlLbl = Ngui.Label(Ngui.Node("DeadlineLbl", card.transform, new Vector3(dlX, timeY, 0f)),
                        uiFont, dlText, 15, dlCol, 7, "Left", "Left", false, 0);
                    FitSingleLine(dlLbl, dlMaxW, 22);
                }
            }

            // 悬停右下角触发提示（闲置隐藏，与时间条同基线、右对齐不重叠；叶节点 SetActive 严格合规 P18）
            GameObject hoverCue = Ngui.Node("HoverCue", card.transform, new Vector3(textRight, -60f, 0f));
            Ngui.Label(hoverCue, uiFont, "点击触发 ▶", 14, Gold, 8, "Right", "Right", false, 0);
            hoverCue.SetActive(false);

            // 交互挂载：碰撞体 + 悬停高光 + 滚轮/拖拽透传 + 左键触发
            Ngui.Box(card, CardW, CardH, style != null && style.Trigger);
            Ngui.HoverWire(card, delegate(GameObject g, bool over)
            {
                bgRef.SetColor(over ? bgH : bgN);
                bdRef.SetColor(over ? bdH : bdN);
                if (hoverCue != null) hoverCue.SetActive(over);
            });
            UiKit.WireScroll(card, scrollContent, getMaxY);

            Candidate captured = cand;
            LocInfo capturedLoc = CurrentLoc;
            Ngui.Click(card, delegate
            {
                if (Input.GetMouseButtonUp(1)) return;
                if (Time.frameCount <= openFrame) return;
                WanderHook.TriggerEvent(currentUid, capturedLoc.BtnId, captured);
            });
        }

        static void BuildAvatarBox(Transform parent, string name, Vector3 pos, int size, string qName,
            Rect uvRect, Color borderCol, int borderThick, int radius, int baseDepth)
        {
            GameObject box = Ngui.Node(name, parent, pos);
            int inner = size - 4;
            // 深墨头像底座
            UiKit.RoundSolid(box.transform, "Pedestal", Vector3.zero, size, size, radius,
                new Color(0.016f, 0.040f, 0.056f, 0.92f), baseDepth);

            Texture2D tex = EventCatalog.LoadQHead(qName);
            if (tex != null)
            {
                GameObject img = Ngui.Node("Portrait", box.transform, Vector3.zero);
                object wt = Ngui.Texture(img, tex, inner, inner, baseDepth + 1);
                if (wt != null)
                {
                    Ngui.Set(wt, "mRect", uvRect);
                    Ngui.MarkChanged(wt);
                }
            }
            else
            {
                // 纹理不可用时的雅致占位符
                Ngui.Label(Ngui.Node("Fallback", box.transform, Vector3.zero),
                    uiFont, "侠", size / 2, new Color(0.32f, 0.56f, 0.60f, 0.65f), baseDepth + 1,
                    "Center", "Center", false, 0);
            }

            // 圆角外框
            UiKit.RoundFrame(box.transform, "Rim", Vector3.zero, size, size, radius, borderThick, borderCol, baseDepth + 2);
        }

        // ---------------------------------------------------------------- 文字与颜色辅助

        static void FitSingleLine(object lbl, int maxW, int maxH)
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

        static void ApplyTitleShadow(object lbl, bool warmGold)
        {
            if (lbl == null) return;
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ef = lt.GetNestedType("Effect");
                if (ef != null) { try { Ngui.Set(lbl, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            }
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.96f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(2f, 2f));
            Ngui.Set(lbl, "mApplyGradient", true);
            Ngui.Set(lbl, "mGradientTop", Color.white);
            Ngui.Set(lbl, "mGradientBottom", warmGold
                ? new Color(0.92f, 0.82f, 0.52f, 1f)
                : new Color(0.84f, 0.90f, 0.92f, 1f));
            Ngui.MarkChanged(lbl);
        }

        static void GetTagColors(TagKind kind, out Color bg, out Color bd, out Color tx)
        {
            switch (kind)
            {
                case TagKind.Route:
                    bg = TagRouteBg; bd = TagRouteBd; tx = TagRouteTx; break;
                case TagKind.Warning:
                    bg = TagWarnBg; bd = TagWarnBd; tx = TagWarnTx; break;
                case TagKind.Combo:
                    bg = TagComboBg; bd = TagComboBd; tx = TagComboTx; break;
                case TagKind.AffinityOnly:
                    bg = TagAffBg; bd = TagAffBd; tx = TagAffTx; break;
                default:
                    bg = TagHeroBg; bd = TagHeroBd; tx = TagHeroTx; break;
            }
        }

        static void GetRemainingBadgeStyle(Candidate cand, out string text, out string deadlineText,
            out Color bg, out Color bd, out Color tx, out Color dlCol)
        {
            string dl = (cand != null && !string.IsNullOrEmpty(cand.DeadlineText)) ? cand.DeadlineText : "第四年八月底";
            if (cand == null || cand.IsPermanent || cand.RemainingRounds <= 0)
            {
                text = "长期有效";
                deadlineText = "持续至" + dl;
                bg = RemPermBg; bd = RemPermBd; tx = RemPermTx;
                dlCol = MutedText;
                return;
            }
            deadlineText = "截止：" + dl;
            if (cand.RemainingRounds <= 1)
            {
                text = "最后1回合";
                bg = RemCritBg; bd = RemCritBd; tx = RemCritTx;
                dlCol = new Color(1.00f, 0.72f, 0.64f, 1.0f);
                return;
            }
            text = "剩 " + cand.RemainingRounds + " 回合";
            if (cand.RemainingRounds <= 3)
            {
                bg = RemUrgBg; bd = RemUrgBd; tx = RemUrgTx;
                dlCol = new Color(1.00f, 0.80f, 0.54f, 1.0f);
            }
            else if (cand.RemainingRounds <= 8)
            {
                bg = RemSoonBg; bd = RemSoonBd; tx = RemSoonTx;
                dlCol = new Color(0.95f, 0.87f, 0.60f, 0.98f);
            }
            else
            {
                bg = RemNormBg; bd = RemNormBd; tx = RemNormTx;
                dlCol = MistText;
            }
        }

        static float EstimateTextWidth(string s, int fontSize)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch <= 0x7F) w += fontSize * 0.56f;
                else if (ch == '·' || ch == '（' || ch == '）') w += fontSize * 0.72f;
                else w += fontSize * 1.02f;
            }
            return w;
        }

        static int MakeEven(int v)
        {
            return (v & 1) != 0 ? v + 1 : v;
        }
    }
}
