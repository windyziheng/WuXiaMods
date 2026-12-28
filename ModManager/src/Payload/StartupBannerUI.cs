// StartupBannerUI.cs - 游戏启动首次进入主菜单后的右上角非阻塞水墨圆角提示弹窗。
//
// 职责与契约：
//   1. 严格等待开场忠告/Logo/片头（UIMovie）结束且主菜单（UIStart + GameGlobal.m_bUIStart）真正显示后，
//      稳定延迟 0.4s 仅触发一次（每局启动只弹一次，回主选单不重复弹出）。
//   2. 严格遵守用户 7 档配置（ManagerConfig.StartupTipSeconds）：
//        -2 (完全静默)             -> 正常/异常均不显示
//         0 (不显示（仅报错5秒）)   -> 正常不显示；存在加载异常时兜底弹出并按 5 秒倒计时隐藏
//      3/5/10/30 (秒)              -> 正常按设定倒计时隐藏；存在加载异常时自动改为常驻直至手动关闭/按热键
//        -1 (常驻)                 -> 正常/异常均常驻直至手动关闭、打开管理器或离开主菜单
//   3. 非阻塞悬浮于右上角（不置 GameGlobal.m_bCFormOpen，不阻挡点击主菜单），鼠标悬停卡片自动暂停倒计时，
//      支持手动关闭（× / 关闭按钮）、一键打开管理器（异常态直达首个报错 Mod 日志页）、以及分辨率热重建。
using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class StartupBannerUI
    {
        public static bool IsVisible { get { return root != null; } }
        public static bool HandledOnce { get { return handledOnce; } }
        public static StartupReport LastReport { get { return lastReport; } }

        static bool handledOnce;
        static float mainMenuSeenAt = -1f;
        const float SettleDelay = 0.40f;

        static GameObject root;
        static GameObject cardNode;
        static GameObject progressFillGo;
        static object progressFillWidget;
        static object timerLabel;
        static float cardW, cardH;
        static float progressMaxW;
        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;
        static float builtRightReserve;

        static StartupReport activeReport;
        static StartupReport lastReport;
        static bool previewMode;
        static float totalSeconds;       // <= 0 表示常驻
        static float remainingSeconds;
        static float lastTickTime;
        static bool isHoverPaused;
        static int lastDisplayedSec = -999;
        static bool lastDisplayedHover;

        // 反射缓存（主菜单与开场动画精确检测）
        static bool reflReady;
        static Type tGameGlobal, tGame, tUIStart, tUIMovie;
        static FieldInfo fUIStart, fMovieGlobal;
        static MethodInfo mIsLoading;
        static FieldInfo fStartGroup;
        static FieldInfo fMovieBStart, fMovieBLogo, fMovieBBoycott, fMovieImg, fLogoImg, fStartImg;

        // 水墨双皮肤色板（健康青玉金 / 异常朱红琥珀）
        static readonly Color ShadowCol = new Color(0f, 0f, 0f, 0.46f);
        static readonly Color BodyBg = new Color(0.028f, 0.064f, 0.084f, 0.94f);
        static readonly Color SubCardBg = new Color(0.018f, 0.042f, 0.058f, 0.86f);
        static readonly Color Ivory = new Color(0.95f, 0.97f, 0.96f, 1f);
        static readonly Color Mist = new Color(0.76f, 0.87f, 0.88f, 0.96f);
        static readonly Color Muted = new Color(0.54f, 0.66f, 0.68f, 0.92f);
        static readonly Color Gold = UiKit.Gold;

        static readonly Color OkOuter = new Color(0.16f, 0.68f, 0.72f, 0.95f);
        static readonly Color OkInner = new Color(0.88f, 0.78f, 0.48f, 0.30f);
        static readonly Color OkHeadBg = new Color(0.055f, 0.170f, 0.195f, 0.56f);
        static readonly Color OkDot = new Color(0.42f, 0.94f, 0.54f, 1f);
        static readonly Color OkTrack = new Color(0.05f, 0.16f, 0.20f, 0.85f);
        static readonly Color OkFill = new Color(0.24f, 0.84f, 0.86f, 0.96f);

        static readonly Color ErrOuter = new Color(0.90f, 0.36f, 0.28f, 0.96f);
        static readonly Color ErrInner = new Color(0.96f, 0.66f, 0.36f, 0.36f);
        static readonly Color ErrHeadBg = new Color(0.27f, 0.070f, 0.070f, 0.62f);
        static readonly Color ErrDot = new Color(0.98f, 0.36f, 0.28f, 1f);
        static readonly Color ErrText = new Color(1.00f, 0.82f, 0.78f, 1f);
        static readonly Color ErrLogCol = new Color(0.96f, 0.80f, 0.48f, 1f);
        static readonly Color ErrTrack = new Color(0.22f, 0.08f, 0.08f, 0.85f);
        static readonly Color ErrFill = new Color(0.96f, 0.52f, 0.32f, 0.96f);

        // ---------------------------------------------------------------- 公开生命周期

        public static void Tick()
        {
            float now = Time.realtimeSinceStartup;

            // 已在展示态：同步悬停暂停、倒计时、离开主菜单/开 F9 自动关闭与分辨率热重建
            if (root != null)
            {
                if (ManagerUI.IsOpen)
                {
                    Dismiss();
                    return;
                }
                if (!previewMode && !IsMainMenuVisible())
                {
                    Dismiss();
                    return;
                }

                // 分辨率 / WindowScale / 右上角其他 HUD 预留变化时原地重建
                Transform urTr = Util.UiRootTransform();
                if (urTr != null)
                {
                    float nw, nh;
                    MeasureDesignSpace(urTr.gameObject, out nw, out nh);
                    float rr = ModBus.GetHudReserve("TopRight", "ModManager.StartupBanner");
                    if (Mathf.Abs(nw - builtW) > 1f || Mathf.Abs(nh - builtH) > 1f || Mathf.Abs(rr - builtRightReserve) > 1f)
                    {
                        RebuildVisual();
                        return;
                    }
                }

                // 悬停暂停 + 倒计时推进（不受 Time.timeScale 影响）
                if (totalSeconds > 0f)
                {
                    bool hover = IsPointerOverCard();
                    isHoverPaused = hover;
                    float dt = now - lastTickTime;
                    if (dt < 0f || dt > 0.5f) dt = 0f;
                    lastTickTime = now;

                    if (!hover)
                    {
                        remainingSeconds -= dt;
                        if (remainingSeconds <= 0f)
                        {
                            Dismiss();
                            return;
                        }
                    }
                    UpdateTimerVisual();
                }
                return;
            }

            // 尚未触发过：静静等待首次进入主菜单
            if (handledOnce) return;
            if (ManagerUI.IsOpen) return;

            if (!IsMainMenuVisible())
            {
                mainMenuSeenAt = -1f;
                return;
            }

            if (mainMenuSeenAt < 0f)
            {
                mainMenuSeenAt = now;
                return;
            }

            if (now - mainMenuSeenAt < SettleDelay) return;

            // 首次进入主菜单并稳定：采集四维健康报告并按 7 档策略决策是否展示
            handledOnce = true;
            StartupReport report = StartupReport.Collect();
            lastReport = report;
            Log.Line("startup check: " + report.ShortLogSummary() + " | mode=" + ManagerConfig.StartupTipRaw);

            int mode = ManagerConfig.StartupTipSeconds;
            if (mode == -2)
            {
                Log.Line("startup banner suppressed (完全静默)");
                return;
            }

            float showSec;
            if (!report.HasIssues)
            {
                if (mode == 0)
                {
                    Log.Line("startup banner skipped (不显示且无启动异常)");
                    return;
                }
                showSec = mode < 0 ? -1f : (float)mode;
            }
            else
            {
                // 存在异常：不显示档兜底 5 秒；其余倒计时/常驻档一律常驻直至手动关闭或按热键
                showSec = (mode == 0) ? 5f : -1f;
            }

            ShowInternal(report, showSec, false);
        }

        public static void Dismiss()
        {
            if (root != null)
            {
                try { UnityEngine.Object.Destroy(root); } catch { }
                root = null;
            }
            cardNode = null;
            progressFillGo = null;
            progressFillWidget = null;
            timerLabel = null;
            activeReport = null;
            previewMode = false;
            isHoverPaused = false;
            Ngui.CleanHandlers();
        }

        // 供 REPL `mgr banner show / testfail` 随时预览（不受仅首次限制）
        public static string Preview(bool demoFailure)
        {
            StartupReport r = demoFailure ? StartupReport.BuildDemoFailure() : StartupReport.Collect();
            lastReport = r;
            int mode = ManagerConfig.StartupTipSeconds;
            float sec;
            if (r.HasIssues) sec = (mode == 0) ? 5f : -1f;
            else sec = (mode > 0) ? (float)mode : (mode == -1 ? -1f : 5f);
            ShowInternal(r, sec, true);
            return "banner shown (" + (demoFailure ? "demo-failure" : "live") +
                   ", " + r.ShortLogSummary() + ", countdown=" + (sec > 0f ? sec.ToString("0") + "s" : "pinned") + ")";
        }

        public static string StatusText()
        {
            StartupReport r = lastReport ?? StartupReport.Collect();
            return "visible=" + IsVisible +
                   " handledOnce=" + handledOnce +
                   " mainMenu=" + IsMainMenuVisible() +
                   " config=" + ManagerConfig.StartupTipRaw + "(" + ManagerConfig.StartupTipSeconds + ")" +
                   " remaining=" + (IsVisible ? (totalSeconds > 0f ? remainingSeconds.ToString("F1", CultureInfo.InvariantCulture) + "s" : "pinned") : "-") +
                   " report=(" + r.ShortLogSummary() + ")";
        }

        // ---------------------------------------------------------------- 构建与渲染

        static void ShowInternal(StartupReport report, float countdownSec, bool isPreview)
        {
            Dismiss();
            activeReport = report;
            previewMode = isPreview;
            totalSeconds = countdownSec;
            remainingSeconds = countdownSec;
            lastTickTime = Time.realtimeSinceStartup;
            isHoverPaused = false;
            lastDisplayedSec = -999;
            lastDisplayedHover = false;
            RebuildVisual();
        }

        static void RebuildVisual()
        {
            if (activeReport == null) return;
            if (root != null)
            {
                try { UnityEngine.Object.Destroy(root); } catch { }
                root = null;
            }
            cardNode = null;
            progressFillGo = null;
            progressFillWidget = null;
            timerLabel = null;

            Transform urTr = Util.UiRootTransform();
            GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
            if (uiRoot == null) return;

            object font = Ngui.FindUIFont("ChnieseFont");
            if (font == null) return;

            MeasureDesignSpace(uiRoot, out Wd, out Hd);
            builtW = Wd;
            builtH = Hd;
            builtRightReserve = ModBus.GetHudReserve("TopRight", "ModManager.StartupBanner");

            WidgetStyle style = ManagerUI.SharedButtonStyle();
            int depthBase = FindSafeDepth(uiRoot);
            int savedDepth = Ngui.DepthOffset;
            Ngui.DepthOffset = depthBase;

            try
            {
                bool isErr = activeReport.HasIssues;
                string hk = ManagerConfig.HotkeyDisplay;

                int shownIssues = isErr ? Math.Min(4, activeReport.Issues.Count) : 0;
                bool hasMore = isErr && activeReport.Issues.Count > 4;
                int extraRows = shownIssues + (hasMore ? 1 : 0);

                cardW = isErr ? 618f : 572f;
                if (cardW > Wd - 48f) cardW = Mathf.Max(420f, Wd - 48f);

                float headerH = 44f;
                float detailBoxH = isErr ? (18f + extraRows * 26f) : 0f;
                cardH = isErr ? (182f + detailBoxH) : 170f;

                root = new GameObject("cFormModManagerStartupBanner");
                root.layer = uiRoot.layer;
                root.transform.parent = uiRoot.transform;
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;

                // 独立 UIPanel（遵守 Playbook P1/P10，不污染游戏共享 batch，销毁即清零 DrawCall）
                Type pt = Ngui.T("UIPanel");
                if (pt != null)
                {
                    Component panel = root.AddComponent(pt);
                    Ngui.Set(panel, "mDepth", depthBase);
                }

                float topMargin = 24f + builtRightReserve;
                float rightMargin = 24f;
                Vector3 cardPos = new Vector3(
                    Wd * 0.5f - rightMargin - cardW * 0.5f,
                    Hd * 0.5f - topMargin - cardH * 0.5f,
                    0f);

                cardNode = Ngui.Node("Card", root.transform, cardPos);
                int cw = (int)cardW;
                int ch = (int)cardH;

                // 1. 柔和投影 + 圆角水墨底 + 外/内双描边
                UiKit.RoundSolid(cardNode.transform, "Shadow", new Vector3(0f, -3f, 0f), cw + 12, ch + 12, 14, ShadowCol, 0);
                GameObject bg = Ngui.Node("CardBg", cardNode.transform, Vector3.zero);
                UiKit.RoundSolid(bg.transform, "Fill", Vector3.zero, cw, ch, 12, BodyBg, 1);
                UiKit.RoundFrame(bg.transform, "OuterFrame", Vector3.zero, cw, ch, 12, 2, isErr ? ErrOuter : OkOuter, 2);
                UiKit.RoundFrame(bg.transform, "InnerFrame", Vector3.zero, cw - 6, ch - 6, 10, 1, isErr ? ErrInner : OkInner, 3);
                // 吸收卡片自身点击防止误穿到主菜单（不遮挡卡片外区域）
                Ngui.Box(bg, cw, ch, style != null && style.Trigger);

                // 2. 顶部标题带
                float headY = ch * 0.5f - headerH * 0.5f - 4f;
                UiKit.RoundSolid(cardNode.transform, "HeadBg", new Vector3(0f, headY, 0f), cw - 10, (int)headerH, 9,
                    isErr ? ErrHeadBg : OkHeadBg, 2);

                float leftX = -cw * 0.5f + 22f;
                float rightX = cw * 0.5f - 20f;

                GameObject dot = Ngui.Node("StatusDot", cardNode.transform, new Vector3(leftX + 5f, headY, 0f));
                UiKit.Circle(dot, isErr ? ErrDot : OkDot, 11, 5);

                string titleText = isErr
                    ? ("Mod 启动检测到异常（" + activeReport.Issues.Count + " 项）")
                    : "Mod 管理器已就绪";
                GameObject titleGo = Ngui.Node("Title", cardNode.transform, new Vector3(leftX + 20f, headY, 0f));
                object titleLbl = Ngui.Label(titleGo, font, titleText, 21, isErr ? ErrText : Gold, 5, "Left", "Left", false, 0);
                UiKit.Shadow(titleLbl);

                // 右上角 [×] 关闭按钮
                GameObject closeX = Ngui.Node("BtnCloseX", cardNode.transform, new Vector3(rightX - 14f, headY, 0f));
                Color xBgNorm = new Color(0.04f, 0.09f, 0.11f, 0.55f);
                Color xBgHov = new Color(0.55f, 0.14f, 0.14f, 0.90f);
                Color xFrNorm = isErr ? ErrOuter : UiKit.Teal;
                Color xFrHov = new Color(0.98f, 0.45f, 0.36f, 1f);
                RoundRef xBg = UiKit.RoundSolid(closeX.transform, "Bg", Vector3.zero, 28, 28, 7, xBgNorm, 4);
                RoundRef xFr = UiKit.RoundFrame(closeX.transform, "Fr", Vector3.zero, 28, 28, 7, 1, xFrNorm, 5);
                Ngui.Label(Ngui.Node("Lbl", closeX.transform, new Vector3(0f, 1f, 0f)), font, "×", 20, Ivory, 6, "Center", "Center", false, 0);
                Ngui.Box(closeX, 34, 34, style != null && style.Trigger);
                Ngui.Click(closeX, delegate { Dismiss(); });
                UiKit.AddRoundHover(closeX, xBg, xBgNorm, xBgHov, xFr, xFrNorm, xFrHov);

                // 倒计时 / 常驻 状态徽章（位于 × 左侧）
                GameObject tmGo = Ngui.Node("TimerLbl", cardNode.transform, new Vector3(rightX - 38f, headY, 0f));
                timerLabel = Ngui.Label(tmGo, font, FormatTimerText(), 16, isErr ? ErrLogCol : Mist, 5, "Right", "Right", false, 0);

                // 3. 主体信息区
                float cursorY = headY - headerH * 0.5f - 22f;
                int contentW = cw - 44;

                if (!isErr)
                {
                    // 行 1：快捷键胶囊键帽 + 引导文案
                    int keyW = Math.Max(46, hk.Length * 13 + 22);
                    GameObject cap = Ngui.Node("KeyCap", cardNode.transform, new Vector3(leftX + keyW * 0.5f, cursorY, 0f));
                    UiKit.RoundSolid(cap.transform, "Bg", Vector3.zero, keyW, 28, 7, new Color(0.05f, 0.22f, 0.25f, 0.92f), 4);
                    UiKit.RoundFrame(cap.transform, "Fr", Vector3.zero, keyW, 28, 7, 1, Gold, 5);
                    object capLbl = Ngui.Label(Ngui.Node("Lbl", cap.transform, Vector3.zero), font, hk, 18, Gold, 6, "Center", "Center", false, 0);
                    Ngui.Set(capLbl, "mEncoding", false);

                    GameObject guideGo = Ngui.Node("Guide", cardNode.transform, new Vector3(leftX + keyW + 10f, cursorY, 0f));
                    object guideLbl = Ngui.Label(guideGo, font, "按下快捷键随时打开 Mod 管理界面", 19, Ivory, 5, "Left", "Left", false, 0);
                    SetSingleLineShrink(guideLbl, contentW - keyW - 10, 28);

                    // 行 2：启动健康简报（若本地缓存已探测到 GitHub 新版本则顺带轻提示）
                    cursorY -= 32f;
                    string summaryTxt = activeReport.SummaryLine(hk);
                    Color summaryCol = Mist;
                    string cachedRem; bool cachedHasUpd;
                    if (UpdateCore.TryReadCachedRemoteVersion(ModRegistry.ModsDir, out cachedRem, out cachedHasUpd) && cachedHasUpd)
                    {
                        summaryTxt = "发现框架新版 v" + cachedRem + "（按 " + hk + " 点「检查更新」可一键升级）";
                        summaryCol = Gold;
                    }
                    GameObject sumGo = Ngui.Node("Summary", cardNode.transform, new Vector3(leftX, cursorY, 0f));
                    object sumLbl = Ngui.Label(sumGo, font, summaryTxt, 17, summaryCol, 5, "Left", "Left", false, 0);
                    Ngui.Set(sumLbl, "mEncoding", false);
                    SetSingleLineShrink(sumLbl, contentW, 26);
                }
                else
                {
                    // 异常汇总行
                    GameObject sumGo = Ngui.Node("Summary", cardNode.transform, new Vector3(leftX, cursorY, 0f));
                    object sumLbl = Ngui.Label(sumGo, font, activeReport.SummaryLine(hk), 18, Ivory, 5, "Left", "Left", false, 0);
                    Ngui.Set(sumLbl, "mEncoding", false);
                    SetSingleLineShrink(sumLbl, contentW, 26);

                    // 内嵌异常明细暗墨卡片（遵循 P24：无空格【名称】前缀防 NGUI 异常折行）
                    float boxTop = cursorY - 18f;
                    float boxCY = boxTop - detailBoxH * 0.5f;
                    UiKit.RoundSolid(cardNode.transform, "ErrBoxBg", new Vector3(0f, boxCY, 0f), contentW, (int)detailBoxH, 8, SubCardBg, 3);
                    UiKit.RoundFrame(cardNode.transform, "ErrBoxFr", new Vector3(0f, boxCY, 0f), contentW, (int)detailBoxH, 8, 1,
                        new Color(0.86f, 0.34f, 0.26f, 0.45f), 4);

                    float rowY = boxTop - 20f;
                    int innerW = contentW - 22;
                    for (int i = 0; i < shownIssues; i++)
                    {
                        StartupIssue it = activeReport.Issues[i];
                        string line = "【" + it.DisplayName + "】" + it.Detail;
                        GameObject ig = Ngui.Node("Issue" + i, cardNode.transform, new Vector3(leftX + 11f, rowY, 0f));
                        object il = Ngui.Label(ig, font, line, 16, ErrText, 5, "Left", "Left", false, 0);
                        Ngui.Set(il, "mEncoding", false);
                        SetSingleLineShrink(il, innerW, 24);
                        rowY -= 26f;
                    }
                    if (hasMore)
                    {
                        int rest = activeReport.Issues.Count - shownIssues;
                        GameObject mg = Ngui.Node("IssueMore", cardNode.transform, new Vector3(leftX + 11f, rowY, 0f));
                        object ml = Ngui.Label(mg, font, "…另有 " + rest + " 项异常，请打开管理器查看完整日志", 15, Mist, 5, "Left", "Left", false, 0);
                        Ngui.Set(ml, "mEncoding", false);
                        SetSingleLineShrink(ml, innerW, 22);
                    }

                    // 报错日志路径行（遵循 P9：mEncoding=false 防中括号吞字）
                    float logY = boxTop - detailBoxH - 22f;
                    GameObject lg = Ngui.Node("LogPath", cardNode.transform, new Vector3(leftX, logY, 0f));
                    object ll = Ngui.Label(lg, font, activeReport.LogHintLine(), 16, ErrLogCol, 5, "Left", "Left", false, 0);
                    Ngui.Set(ll, "mEncoding", false);
                    SetSingleLineShrink(ll, contentW, 24);
                }

                // 4. 底部操作栏（一键打开管理器 + 异常态反馈问题 + 手动关闭 + 辅助说明）
                float btnY = -ch * 0.5f + 29f;
                int openW = isErr ? 166 : 168;
                string openText = isErr ? ("打开管理器 (" + hk + ")") : ("立即打开 (" + hk + ")");
                string targetFolder = isErr ? activeReport.FirstIssueFolder : null;
                bool targetLogTab = isErr && activeReport.FirstIssueOpenLogTab;

                UiKit.GreenButton(cardNode.transform, "BtnOpenMgr",
                    new Vector3(leftX + openW * 0.5f, btnY, 0f), openW, 32, openText, 16,
                    delegate
                    {
                        Dismiss();
                        if (isErr && !string.IsNullOrEmpty(targetFolder))
                            ManagerUI.OpenForMod(targetFolder, targetLogTab);
                        else
                            ManagerUI.Open();
                    }, font, style);

                float nextX = leftX + openW + 8f;
                if (isErr)
                {
                    int fbW = 94;
                    UiKit.GhostButton(cardNode.transform, "BtnFeedback",
                        new Vector3(nextX + fbW * 0.5f, btnY, 0f), fbW, 32,
                        "反馈问题", 16, Gold, Gold,
                        delegate
                        {
                            Dismiss();
                            ManagerUI.OpenFeedback(targetFolder);
                        }, font, style);
                    nextX += fbW + 8f;
                }

                int clsW = isErr ? 68 : 84;
                UiKit.GhostButton(cardNode.transform, "BtnDismiss",
                    new Vector3(nextX + clsW * 0.5f, btnY, 0f), clsW, 32,
                    isErr ? "关闭" : "知道了", 16, isErr ? ErrOuter : UiKit.Teal, Ivory,
                    delegate { Dismiss(); }, font, style);

                GameObject subTip = Ngui.Node("SubTip", cardNode.transform, new Vector3(rightX, btnY, 0f));
                Ngui.Label(subTip, font, isErr ? "F9 内可查日志/反馈" : "系统设定菜单亦可进入",
                    14, Muted, 5, "Right", "Right", false, 0);

                // 5. 底部倒计时细进度条（仅倒计时模式显示）
                if (totalSeconds > 0f)
                {
                    progressMaxW = cw - 24f;
                    float barY = -ch * 0.5f + 6f;
                    UiKit.Solid(Ngui.Node("ProgTrack", cardNode.transform, new Vector3(0f, barY, 0f)),
                        isErr ? ErrTrack : OkTrack, (int)progressMaxW, 3, 4);

                    progressFillGo = Ngui.Node("ProgFill", cardNode.transform, new Vector3(0f, barY, 0f));
                    progressFillWidget = UiKit.Solid(progressFillGo, isErr ? ErrFill : OkFill, (int)progressMaxW, 3, 5);
                    UpdateProgressVisual();
                }

                lastDisplayedSec = -999;
                lastDisplayedHover = false;
                UpdateTimerVisual();
            }
            finally
            {
                Ngui.DepthOffset = savedDepth;
            }
        }

        static string FormatTimerText()
        {
            if (totalSeconds <= 0f) return "常驻";
            if (isHoverPaused) return "悬停暂停";
            int sec = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            return sec + "s 后隐藏";
        }

        static void UpdateTimerVisual()
        {
            if (totalSeconds <= 0f) return;
            UpdateProgressVisual();
            int sec = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            if (sec != lastDisplayedSec || isHoverPaused != lastDisplayedHover)
            {
                lastDisplayedSec = sec;
                lastDisplayedHover = isHoverPaused;
                if (timerLabel != null) Ngui.SetText(timerLabel, FormatTimerText());
            }
        }

        static void UpdateProgressVisual()
        {
            if (progressFillGo == null || progressFillWidget == null || totalSeconds <= 0f) return;
            float ratio = Mathf.Clamp01(remainingSeconds / totalSeconds);
            int w = Mathf.Max(2, Mathf.RoundToInt(progressMaxW * ratio));
            Ngui.Set(progressFillWidget, "mWidth", w);
            progressFillGo.transform.localPosition = new Vector3(-progressMaxW * 0.5f + w * 0.5f, -cardH * 0.5f + 6f, 0f);
            Ngui.MarkChanged(progressFillWidget);
        }

        // ---------------------------------------------------------------- 主菜单检测与坐标辅助

        static void EnsureRefl()
        {
            if (reflReady) return;
            reflReady = true;
            try
            {
                tGameGlobal = Util.Find("GameGlobal");
                tGame = Util.Find("Heluo.Wulin.Game");
                tUIStart = Util.Find("Heluo.Wulin.UI.UIStart");
                tUIMovie = Util.Find("Heluo.Wulin.UI.UIMovie");

                if (tGameGlobal != null)
                {
                    fUIStart = Util.FindField(tGameGlobal, "m_bUIStart");
                    fMovieGlobal = Util.FindField(tGameGlobal, "m_bMovie");
                }
                if (tGame != null) mIsLoading = Util.MethodByArity(tGame, "IsLoading", 0);
                if (tUIStart != null) fStartGroup = Util.FindField(tUIStart, "m_Group");
                if (tUIMovie != null)
                {
                    fMovieBStart = Util.FindField(tUIMovie, "m_bStart");
                    fMovieBLogo = Util.FindField(tUIMovie, "m_bLogo");
                    fMovieBBoycott = Util.FindField(tUIMovie, "m_bBoycott");
                    fMovieImg = Util.FindField(tUIMovie, "m_MovieImage");
                    fLogoImg = Util.FindField(tUIMovie, "m_LogoImage");
                    fStartImg = Util.FindField(tUIMovie, "m_StartImage");
                }
            }
            catch { }
        }

        public static bool IsMainMenuVisible()
        {
            EnsureRefl();
            try
            {
                // 1. 加载场景期间绝不触发
                string sc = Application.loadedLevelName;
                if (sc == "Loading") return false;
                if (mIsLoading != null && tGame != null)
                {
                    object game = Util.GetSingleton(tGame);
                    if (game != null && (bool)mIsLoading.Invoke(game, null)) return false;
                }

                // 2. 开场忠告 / Logo / 片头播放期间绝不提前触发
                if (fMovieGlobal != null)
                {
                    object mv = fMovieGlobal.GetValue(null);
                    if (mv is bool && (bool)mv) return false;
                }
                if (IsOpeningMoviePlaying()) return false;

                // 3. 主菜单旗标与 UIStart 层双重确认可见
                if (fUIStart != null)
                {
                    object us = fUIStart.GetValue(null);
                    if (!(us is bool) || !(bool)us) return false;
                }
                if (tUIStart != null)
                {
                    object layer = Util.GetLayer(tUIStart);
                    if (layer == null) return false;
                    Component comp = layer as Component;
                    if (comp != null && !comp.gameObject.activeInHierarchy) return false;
                    if (fStartGroup != null)
                    {
                        GameObject ggo = Util.ControlGo(fStartGroup.GetValue(layer));
                        if (ggo != null && !ggo.activeInHierarchy) return false;
                    }
                }
                return true;
            }
            catch { return false; }
        }

        static bool IsOpeningMoviePlaying()
        {
            if (tUIMovie == null) return false;
            try
            {
                object movie = Util.GetLayer(tUIMovie);
                if (movie == null) return false;
                Component comp = movie as Component;
                if (comp != null && !comp.gameObject.activeInHierarchy) return false;
                if (ReadBool(movie, fMovieBBoycott) || ReadBool(movie, fMovieBLogo) || ReadBool(movie, fMovieBStart))
                    return true;
                if (IsControlActive(movie, fMovieImg) || IsControlActive(movie, fLogoImg) || IsControlActive(movie, fStartImg))
                    return true;
            }
            catch { }
            return false;
        }

        static bool ReadBool(object obj, FieldInfo fi)
        {
            if (obj == null || fi == null) return false;
            try { object v = fi.GetValue(obj); return v is bool && (bool)v; }
            catch { return false; }
        }

        static bool IsControlActive(object obj, FieldInfo fi)
        {
            if (obj == null || fi == null) return false;
            try
            {
                GameObject go = Util.ControlGo(fi.GetValue(obj));
                return go != null && go.activeInHierarchy;
            }
            catch { return false; }
        }

        static bool IsPointerOverCard()
        {
            if (cardNode == null) return false;
            try
            {
                Transform urTr = Util.UiRootTransform();
                GameObject uiRoot = urTr != null ? urTr.gameObject : GameObject.Find("UI Root");
                Camera cam = uiRoot != null ? uiRoot.GetComponentInChildren<Camera>() : null;
                if (cam == null) return false;
                Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
                Vector3 lp = cardNode.transform.InverseTransformPoint(wp);
                return Mathf.Abs(lp.x) <= cardW * 0.5f && Mathf.Abs(lp.y) <= cardH * 0.5f;
            }
            catch { return false; }
        }

        static void MeasureDesignSpace(GameObject uiRoot, out float w, out float h)
        {
            w = 1920f; h = 1080f;
            try
            {
                Camera cam = uiRoot.GetComponentInChildren<Camera>();
                if (cam != null && cam.orthographic)
                {
                    float ppu = cam.pixelHeight / (2f * cam.orthographicSize);
                    float dpp = 1f / (ppu * uiRoot.transform.lossyScale.x);
                    w = cam.pixelWidth * dpp;
                    h = cam.pixelHeight * dpp;
                }
            }
            catch { }
            if (w < 800f) w = 800f;
            if (h < 600f) h = 600f;
        }

        static int FindSafeDepth(GameObject uiRoot)
        {
            int max = 40;
            try
            {
                Type pt = Ngui.T("UIPanel");
                if (pt != null)
                {
                    Component rp = uiRoot.GetComponent(pt);
                    System.Collections.IEnumerable ws = rp != null ? Ngui.Get(rp, "widgets") as System.Collections.IEnumerable : null;
                    if (ws != null)
                    {
                        foreach (object w in ws)
                        {
                            object d = Ngui.Get(w, "mDepth");
                            if (d is int && (int)d > max) max = (int)d;
                        }
                    }
                }
            }
            catch { }
            return max + 14;
        }

        static void SetSingleLineShrink(object lbl, int w, int h)
        {
            if (lbl == null) return;
            try
            {
                Ngui.Set(lbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                Ngui.Set(lbl, "mMaxLineCount", 1);
                Ngui.Set(lbl, "mWidth", Math.Max(40, w));
                Ngui.Set(lbl, "mHeight", h);
                Ngui.MarkChanged(lbl);
            }
            catch { }
        }
    }
}
