// UpdateUI.cs - 「检查更新与三方兼容预检」水墨模态窗（.NET 3.5 / C# 3.0）。
//
// 布局：
//   * 独立高层 UIPanel（DepthBase + 28），响应分辨率与 WindowScale letterbox 变化
//   * 顶部版本卡：当前套件版本/API vs GitHub 最新 Release 版本、发布时间与网络/镜像状态
//   * 左半滚动区：Release 更新日志 + 逐 Mod 版本变动清单（新增 / 升级 / 保持 + 原作者/贡献者）
//   * 右半滚动区：非 GitHub 集成三方 Mod 兼容性预检表（7 维推演 + 独立三方 update_repo 提示）
//   * 进度条与中文容错提示区 + 底栏操作钮（重新检测 / 打开 Release 页 / 取消 / 一键更新 / 关闭）
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class UpdateUI
    {
        public static bool IsOpen { get { return root != null; } }
        public static UpdateCheckResult LastCheckResult { get { return lastResult; } }
        public static UpdateApplyStatus LastApplyStatus { get { return applyStatus; } }

        static GameObject root;
        static Transform hostParent;
        static object font;
        static WidgetStyle btnStyle;
        static float Wd, Hd, F, K, Hv;
        static int DepthBase;
        static float modalColW = 760f, modalScrollH = 540f;

        static UpdateCheckResult lastResult;
        static UpdateApplyStatus applyStatus = new UpdateApplyStatus();
        static readonly List<CompatReport> previewCompat = new List<CompatReport>();

        static GameObject leftContent, rightContent;
        static ScrollBarRef leftSb, rightSb;
        static float leftMaxY, rightMaxY;
        static readonly List<GameObject> leftNodes = new List<GameObject>();
        static readonly List<GameObject> rightNodes = new List<GameObject>();

        static object hdrLocalLbl, hdrRemoteLbl, hdrMetaLbl;
        static object statusLbl, progTextLbl, statusDot;
        static GameObject progFillGo;
        static object progFillWidget;
        static float progTrackW;
        static GameObject btnCheckObj, btnApplyObj, btnCancelObj, btnBrowserObj, btnCloseObj;
        static object btnApplyLbl;
        static Action onStateChanged;

        static readonly Color Ink = UiKit.Ink;
        static readonly Color CardBg = UiKit.CardBg;
        static readonly Color Teal = UiKit.Teal;
        static readonly Color TealBright = UiKit.TealBright;
        static readonly Color Gold = UiKit.Gold;
        static readonly Color OkCol = new Color(0.45f, 0.95f, 0.55f);
        static readonly Color WarnCol = new Color(0.96f, 0.80f, 0.34f);
        static readonly Color ErrCol = new Color(0.98f, 0.44f, 0.38f);
        static readonly Color MistCol = new Color(0.76f, 0.86f, 0.86f);

        public static void Open(Transform managerRoot, object uiFont, WidgetStyle style,
            float wd, float hd, float f, float k, float hv, int depthBase, Action stateCallback)
        {
            Close();
            if (managerRoot == null || uiFont == null) return;
            hostParent = managerRoot;
            font = uiFont;
            btnStyle = style;
            Wd = wd; Hd = hd; F = f; K = k; Hv = hv;
            DepthBase = depthBase;
            onStateChanged = stateCallback;

            RecomputePreviewCompat();
            BuildModal();
            if (lastResult == null && !UpdateHelper.CheckPending && !UpdateHelper.ApplyPending)
            {
                TriggerCheck(false);
            }
            else
            {
                RefreshContents();
            }
        }

        public static void Close()
        {
            if (root != null)
            {
                root.SetActive(false);
                root.transform.parent = null;
                UnityEngine.Object.Destroy(root);
                root = null;
            }
            leftNodes.Clear();
            rightNodes.Clear();
            leftContent = rightContent = null;
            leftSb = rightSb = null;
            hdrLocalLbl = hdrRemoteLbl = hdrMetaLbl = null;
            statusLbl = progTextLbl = progFillWidget = btnApplyLbl = statusDot = null;
            progFillGo = btnCheckObj = btnApplyObj = btnCancelObj = btnBrowserObj = btnCloseObj = null;
        }

        public static void HandleEscape()
        {
            if (UpdateHelper.ApplyPending)
            {
                CancelApplyFromUi();
                return;
            }
            Close();
        }

        public static string TriggerCheck(bool silent)
        {
            if (UpdateHelper.CheckPending) return "正在检测更新中";
            if (UpdateHelper.ApplyPending) return "正在下载更新包中";
            List<ModRecord> all = ModRegistry.Scan();
            List<ModCompatInput> tpWithRepo = new List<ModCompatInput>();
            string modsDir = ModRegistry.ModsDir;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Origin == "third_party" && CompatChecker.IsValidRepoSlug(all[i].UpdateRepo))
                    tpWithRepo.Add(ModRegistry.ToCompatInput(modsDir, all[i]));
            }
            string err;
            bool started = UpdateHelper.BeginCheck(modsDir, UpdateCore.DefaultRepo, ManagerConfig.UpdateMirror, tpWithRepo, silent, out err);
            if (!started)
            {
                UpdateCheckResult failRes = new UpdateCheckResult();
                failRes.Ok = false;
                failRes.LocalFrameworkVersion = CompatChecker.ReadFrameworkEnv(modsDir, ModRegistry.GameVersion()).FrameworkVersion;
                failRes.ErrorCode = "HTTP_ERR";
                failRes.ErrorMessage = err ?? "启动检测失败";
                lastResult = failRes;
                if (IsOpen) RefreshContents();
                return failRes.ErrorMessage;
            }
            if (IsOpen)
            {
                applyStatus = new UpdateApplyStatus();
                RefreshContents();
            }
            return "started check";
        }

        public static string InjectMockResult(string remoteVer, int targetApi, int minSupportedApi)
        {
            string modsDir = ModRegistry.ModsDir;
            FrameworkEnv env = CompatChecker.ReadFrameworkEnv(modsDir, ModRegistry.GameVersion());
            List<ModRecord> all = ModRegistry.Scan();

            UpdateCheckResult r = new UpdateCheckResult();
            r.Ok = true;
            r.FromMock = true;
            r.Repo = UpdateCore.DefaultRepo;
            r.LocalFrameworkVersion = env.FrameworkVersion;
            r.RemoteFrameworkVersion = UpdateCore.NormalizeTagVersion(remoteVer);
            SemVer lv, rv;
            r.HasUpdate = SemVer.TryParse(r.LocalFrameworkVersion, out lv) && SemVer.TryParse(r.RemoteFrameworkVersion, out rv)
                ? rv.CompareTo(lv) > 0 : true;
            r.PublishedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            r.HtmlUrl = UpdateCore.DefaultReleasesPage;
            r.TargetApiVersion = targetApi > 0 ? targetApi : env.ApiVersion;
            r.TargetMinSupportedApi = minSupportedApi > 0 ? minSupportedApi : env.MinSupportedApi;
            r.TargetGameVersion = env.GameVersion;
            r.ReleaseNotes = "【模拟演练 Release Notes】\n• 升级核心 SDK ABI 与热更新安全机制\n• 优化非 GitHub 三方 Mod 兼容检查";

            for (int i = 0; i < all.Count; i++)
            {
                ModRecord m = all[i];
                if (m.Origin != "builtin" && m.Origin != "community") continue;
                ModVersionDiff d = new ModVersionDiff();
                d.Id = m.Folder;
                d.Name = m.Name;
                d.Author = m.Author;
                d.Contributors = m.Contributors;
                d.Origin = m.Origin;
                d.LocalVersion = m.Version;
                d.RemoteVersion = r.RemoteFrameworkVersion;
                d.DiffKind = string.Equals(d.LocalVersion, d.RemoteVersion, StringComparison.OrdinalIgnoreCase) ? "same" : "upgraded";
                r.ModDiffs.Add(d);
            }

            lastResult = r;
            RecomputePreviewCompat();
            if (IsOpen) RefreshContents();
            if (onStateChanged != null) onStateChanged();
            return "mock injected: remote=v" + r.RemoteFrameworkVersion + " api=" + r.TargetApiVersion +
                   " minApi=" + r.TargetMinSupportedApi + " compatPreview=" + previewCompat.Count;
        }

        public static string TriggerApply(string localZipOverride)
        {
            if (UpdateHelper.ApplyPending) return "正在更新中";
            string gameRoot = Directory.GetParent(ModRegistry.ModsDir).FullName;
            string err;
            bool ok = UpdateHelper.BeginApply(gameRoot, ModRegistry.ModsDir, lastResult, ManagerConfig.UpdateMirror, localZipOverride, out err);
            if (!ok)
            {
                applyStatus = new UpdateApplyStatus();
                applyStatus.Stage = "failed";
                applyStatus.Message = err ?? "更新启动失败";
                if (IsOpen) RefreshContents();
                return applyStatus.Message;
            }
            applyStatus = new UpdateApplyStatus();
            applyStatus.Stage = "running";
            applyStatus.Percent = 2;
            applyStatus.Message = "正在准备下载并校验更新包…";
            if (IsOpen) RefreshContents();
            return "started apply";
        }

        static void CancelApplyFromUi()
        {
            applyStatus = UpdateHelper.CancelApply();
            if (IsOpen) RefreshContents();
        }

        public static void TickBackground()
        {
            if (UpdateHelper.CheckPending)
            {
                bool wasSilent;
                string modsDir = ModRegistry.ModsDir;
                FrameworkEnv env = CompatChecker.ReadFrameworkEnv(modsDir, ModRegistry.GameVersion());
                List<ModRecord> all = ModRegistry.Scan();
                List<ModCompatInput> inputs = new List<ModCompatInput>(all.Count);
                for (int i = 0; i < all.Count; i++) inputs.Add(ModRegistry.ToCompatInput(modsDir, all[i]));
                UpdateCheckResult res = UpdateHelper.PollCheck(modsDir, env, inputs, out wasSilent);
                if (res != null)
                {
                    lastResult = res;
                    RecomputePreviewCompat();
                    if (res.Ok)
                    {
                        Log.Line("update check ok: local=" + res.LocalFrameworkVersion + " remote=" + res.RemoteFrameworkVersion + " hasUpdate=" + res.HasUpdate);
                    }
                    else
                    {
                        Log.Line("update check failed (" + res.ErrorCode + "): " + res.ErrorMessage);
                    }
                    if (IsOpen) RefreshContents();
                    if (onStateChanged != null) onStateChanged();
                }
            }

            if (UpdateHelper.ApplyPending)
            {
                UpdateApplyStatus st;
                bool stillRunning = UpdateHelper.PollApplyProgress(out st);
                applyStatus = st;
                if (IsOpen) UpdateProgressVisualOnly();
                if (!stillRunning)
                {
                    Log.Line("update apply finished: stage=" + st.Stage + " msg=" + st.Message);
                    ModRegistry.Invalidate();
                    RecomputePreviewCompat();
                    if (IsOpen) RefreshContents();
                    if (onStateChanged != null) onStateChanged();
                }
            }
        }

        static void RecomputePreviewCompat()
        {
            previewCompat.Clear();
            string modsDir = ModRegistry.ModsDir;
            FrameworkEnv curEnv = CompatChecker.ReadFrameworkEnv(modsDir, ModRegistry.GameVersion());
            List<ModRecord> all = ModRegistry.Scan();
            List<ModCompatInput> inputs = new List<ModCompatInput>(all.Count);
            for (int i = 0; i < all.Count; i++)
                inputs.Add(ModRegistry.ToCompatInput(modsDir, all[i]));

            UpgradeTargetSpec spec = new UpgradeTargetSpec();
            if (lastResult != null && lastResult.Ok && !string.IsNullOrEmpty(lastResult.RemoteFrameworkVersion))
            {
                spec.TargetFrameworkVersion = lastResult.RemoteFrameworkVersion;
                spec.TargetApiVersion = lastResult.TargetApiVersion > 0 ? lastResult.TargetApiVersion : curEnv.ApiVersion;
                spec.TargetMinSupportedApi = lastResult.TargetMinSupportedApi > 0 ? lastResult.TargetMinSupportedApi : curEnv.MinSupportedApi;
                spec.TargetGameVersion = !string.IsNullOrEmpty(lastResult.TargetGameVersion) ? lastResult.TargetGameVersion : curEnv.GameVersion;
                spec.BreakingNotes = lastResult.BreakingNotes;
                spec.BreakingModIds.AddRange(lastResult.BreakingModIds);
            }
            else
            {
                spec.TargetFrameworkVersion = curEnv.FrameworkVersion;
                spec.TargetApiVersion = curEnv.ApiVersion;
                spec.TargetMinSupportedApi = curEnv.MinSupportedApi;
                spec.TargetGameVersion = curEnv.GameVersion;
            }
            previewCompat.AddRange(CompatChecker.EvaluateForUpgrade(modsDir, inputs, curEnv, spec));
        }

        // ---------------------------------------------------------------- UI 构建

        static void BuildModal()
        {
            if (hostParent == null) return;
            root = Ngui.Node("UpdateModal", hostParent, Vector3.zero);
            root.SetActive(false);
            Ngui.Panel(root, DepthBase + 28);
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = DepthBase + 28;
            try
            {
                GameObject dim = Ngui.Node("DimBg", root.transform, Vector3.zero);
                UiKit.Solid(dim, new Color(0f, 0f, 0f, 0.72f), (int)Wd, (int)Hd, 0);
                Ngui.Box(dim, Wd, Hd, btnStyle != null && btnStyle.Trigger);
                Ngui.Click(dim, delegate { });

                float modalW = Mathf.Min(Wd - 80f, 1680f * F);
                float modalH = Mathf.Min(Hd - 70f, 920f * Hv);
                GameObject panel = Ngui.Node("Panel", root.transform, Vector3.zero);
                UiKit.RoundSolid(panel.transform, "Bg", Vector3.zero, (int)modalW, (int)modalH, 14, Ink, 1);
                UiKit.RoundFrame(panel.transform, "Frame", Vector3.zero, (int)modalW, (int)modalH, 14, 2, TealBright, 3);

                // 顶部标题与版本对比卡
                float topY = modalH * 0.5f - 36f * Hv;
                UiKit.Shadow(Ngui.Label(Ngui.Node("Title", panel.transform, new Vector3(-modalW * 0.5f + 36f * K, topY, 0f)),
                    font, "检查更新与三方兼容预检", 30, Gold, 5, "Left", "Left", false, 0));

                UiKit.GhostButton(panel.transform, "BtnCloseX", new Vector3(modalW * 0.5f - 34f, topY, 0f), 36, 36, "×", 22,
                    Teal, Gold, delegate { HandleEscape(); }, font, btnStyle);

                float cardY = topY - 64f * Hv;
                int cardW = (int)(modalW - 64f);
                int cardH = (int)(78f * Hv);
                GameObject topCard = Ngui.Node("VersionCard", panel.transform, new Vector3(0f, cardY, 0f));
                UiKit.RoundSolid(topCard.transform, "Bg", Vector3.zero, cardW, cardH, 10, CardBg, 2);
                UiKit.RoundFrame(topCard.transform, "Fr", Vector3.zero, cardW, cardH, 10, 1, Teal, 3);

                hdrLocalLbl = Ngui.Label(Ngui.Node("LocalVer", topCard.transform, new Vector3(-cardW * 0.5f + 22f, 14f * Hv, 0f)),
                    font, "", 20, Color.white, 5, "Left", "Left", false, 0);
                hdrRemoteLbl = Ngui.Label(Ngui.Node("RemoteVer", topCard.transform, new Vector3(-cardW * 0.5f + 22f, -15f * Hv, 0f)),
                    font, "", 20, Gold, 5, "Left", "Left", false, 0);
                hdrMetaLbl = Ngui.Label(Ngui.Node("MetaInfo", topCard.transform, new Vector3(cardW * 0.5f - 22f, 0f, 0f)),
                    font, "", 16, MistCol, 5, "Right", "Right", true, (int)(cardW * 0.45f));

                // 中部左右双栏（左：更新内容与逐 Mod 变化；右：非 GitHub 三方 Mod 兼容预检）
                float midTopY = cardY - cardH * 0.5f - 18f * Hv;
                float progY = -modalH * 0.5f + 104f * Hv;
                float scrollH = Mathf.Max(220f, midTopY - progY - 62f * Hv);
                float colW = (modalW - 88f) * 0.5f;
                modalColW = colW;
                modalScrollH = scrollH;
                float leftX = -colW * 0.5f - 12f;
                float rightX = colW * 0.5f + 12f;
                float hdrY = midTopY - 12f * Hv;
                float scrollCY = hdrY - 18f * Hv - scrollH * 0.5f;

                UiKit.Shadow(Ngui.Label(Ngui.Node("LeftHdr", panel.transform, new Vector3(leftX - colW * 0.5f + 6f, hdrY, 0f)),
                    font, "Release 说明与逐 Mod 版本变动", 20, Gold, 5, "Left", "Left", false, 0));
                UiKit.Shadow(Ngui.Label(Ngui.Node("RightHdr", panel.transform, new Vector3(rightX - colW * 0.5f + 6f, hdrY, 0f)),
                    font, "非 GitHub 集成三方 Mod 兼容性预检", 20, Gold, 5, "Left", "Left", false, 0));

                UiKit.RoundSolid(panel.transform, "LeftPaneBg", new Vector3(leftX, scrollCY, 0f), (int)colW, (int)scrollH, 10, CardBg, 2);
                UiKit.RoundFrame(panel.transform, "LeftPaneFr", new Vector3(leftX, scrollCY, 0f), (int)colW, (int)scrollH, 10, 1, Teal, 3);
                UiKit.RoundSolid(panel.transform, "RightPaneBg", new Vector3(rightX, scrollCY, 0f), (int)colW, (int)scrollH, 10, CardBg, 2);
                UiKit.RoundFrame(panel.transform, "RightPaneFr", new Vector3(rightX, scrollCY, 0f), (int)colW, (int)scrollH, 10, 1, Teal, 3);

                GameObject leftArea = UiKit.ScrollArea(panel.transform, "UpdateLeftScroll", leftX, scrollCY, colW - 8f, scrollH - 8f, DepthBase + 30, btnStyle, out leftContent);
                GameObject rightArea = UiKit.ScrollArea(panel.transform, "UpdateRightScroll", rightX, scrollCY, colW - 8f, scrollH - 8f, DepthBase + 31, btnStyle, out rightContent);
                Ngui.DragWire(leftArea, delegate(GameObject g, Vector2 d) { UiKit.ScrollBy(leftContent, d.y, leftMaxY); if (leftSb != null) leftSb.Sync(leftContent.transform.localPosition.y, leftMaxY); });
                Ngui.Scroll(leftArea, delegate(GameObject g, float d) { UiKit.ScrollBy(leftContent, -d * 260f, leftMaxY); if (leftSb != null) leftSb.Sync(leftContent.transform.localPosition.y, leftMaxY); });
                Ngui.DragWire(rightArea, delegate(GameObject g, Vector2 d) { UiKit.ScrollBy(rightContent, d.y, rightMaxY); if (rightSb != null) rightSb.Sync(rightContent.transform.localPosition.y, rightMaxY); });
                Ngui.Scroll(rightArea, delegate(GameObject g, float d) { UiKit.ScrollBy(rightContent, -d * 260f, rightMaxY); if (rightSb != null) rightSb.Sync(rightContent.transform.localPosition.y, rightMaxY); });

                Ngui.DepthOffset = DepthBase + 30;
                leftSb = UiKit.AttachScrollBar(leftArea, leftContent, colW - 8f, scrollH - 8f, btnStyle, delegate { return leftMaxY; });
                rightSb = UiKit.AttachScrollBar(rightArea, rightContent, colW - 8f, scrollH - 8f, btnStyle, delegate { return rightMaxY; });
                Ngui.DepthOffset = DepthBase + 28;

                // 进度条与状态区
                progTrackW = modalW - 84f;
                GameObject pHost = Ngui.Node("ProgressRow", panel.transform, new Vector3(0f, progY + 20f * Hv, 0f));
                UiKit.RoundSolid(pHost.transform, "Track", Vector3.zero, (int)progTrackW, 12, 6, new Color(0.05f, 0.14f, 0.18f, 0.90f), 4);
                RoundRef pFill = UiKit.RoundSolid(pHost.transform, "Fill", new Vector3(-progTrackW * 0.5f, 0f, 0f), 2, 12, 6, TealBright, 5);
                progFillGo = pFill.Root;
                progFillWidget = pFill.Widgets.Count > 0 ? pFill.Widgets[0] : null;
                if (progFillWidget != null)
                    Ngui.Set(progFillWidget, "pivot", Enum.Parse(Ngui.T("UIWidget").GetNestedType("Pivot"), "Left"));

                statusDot = UiKit.Circle(Ngui.Node("StatusDot", panel.transform, new Vector3(-modalW * 0.5f + 44f, progY - 8f * Hv, 0f)), OkCol, 10, 5);
                statusLbl = Ngui.Label(Ngui.Node("StatusLbl", panel.transform, new Vector3(-modalW * 0.5f + 62f, progY - 8f * Hv, 0f)),
                    font, "", 17, MistCol, 5, "Left", "Left", false, 0);
                Ngui.Set(statusLbl, "mWidth", (int)(modalW - 220f));
                Ngui.Set(statusLbl, "mHeight", 28);
                Ngui.Set(statusLbl, "mOverflow", Enum.Parse(Ngui.T("UILabel").GetNestedType("Overflow"), "ShrinkContent"));
                progTextLbl = Ngui.Label(Ngui.Node("ProgPct", panel.transform, new Vector3(modalW * 0.5f - 42f, progY - 8f * Hv, 0f)),
                    font, "", 17, Gold, 5, "Right", "Right", false, 0);

                // 底栏操作钮
                float footY = -modalH * 0.5f + 40f * Hv;
                btnCheckObj = UiKit.GhostButton(panel.transform, "BtnRecheck", new Vector3(-modalW * 0.5f + 108f * K, footY, 0f),
                    (int)(140f * K), 40, "重新检测", 18, Teal, Color.white, delegate { TriggerCheck(false); }, font, btnStyle);
                btnBrowserObj = UiKit.GhostButton(panel.transform, "BtnOpenRelease", new Vector3(-modalW * 0.5f + 278f * K, footY, 0f),
                    (int)(168f * K), 40, "打开 Release 页 ↗", 17, Teal, Gold, delegate
                    {
                        string url = (lastResult != null && !string.IsNullOrEmpty(lastResult.HtmlUrl))
                            ? lastResult.HtmlUrl : UpdateCore.DefaultReleasesPage;
                        string err;
                        if (!FeedbackHelper.OpenUrl(url, true, out err))
                        {
                            applyStatus = new UpdateApplyStatus { Stage = "failed", Message = err ?? "打开浏览器失败" };
                            UpdateProgressVisualOnly();
                        }
                    }, font, btnStyle);

                btnCancelObj = UiKit.GhostButton(panel.transform, "BtnCancelApply", new Vector3(modalW * 0.5f - 410f * K, footY, 0f),
                    (int)(130f * K), 40, "取消下载", 18, new Color(0.86f, 0.34f, 0.30f), new Color(1f, 0.80f, 0.78f),
                    delegate { CancelApplyFromUi(); }, font, btnStyle);
                btnCancelObj.SetActive(false);

                btnApplyObj = UiKit.GhostButton(panel.transform, "BtnApplyUpdate", new Vector3(modalW * 0.5f - 246f * K, footY, 0f),
                    (int)(172f * K), 42, "一键更新", 19, Gold, Gold, delegate { TriggerApply(null); }, font, btnStyle);
                Transform bal = btnApplyObj.transform.Find("BtnApplyUpdateLbl");
                if (bal != null) btnApplyLbl = bal.GetComponent(Ngui.T("UILabel"));

                btnCloseObj = UiKit.GhostButton(panel.transform, "BtnClose", new Vector3(modalW * 0.5f - 96f * K, footY, 0f),
                    (int)(110f * K), 40, "关闭", 18, Teal, Color.white, delegate { HandleEscape(); }, font, btnStyle);

                root.SetActive(true);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
        }

        static void RefreshContents()
        {
            if (root == null) return;
            string modsDir = ModRegistry.ModsDir;
            FrameworkEnv env = CompatChecker.ReadFrameworkEnv(modsDir, ModRegistry.GameVersion());
            string pendingVer;
            bool pendingRestart = UpdateCore.IsPendingRestart(modsDir, out pendingVer);

            Ngui.SetText(hdrLocalLbl, "当前版本：v" + env.FrameworkVersion + "（API v" + env.ApiVersion + "，游戏 v" + env.GameVersion + "）");
            if (UpdateHelper.CheckPending)
            {
                Ngui.SetText(hdrRemoteLbl, "最新版本：正在连接 GitHub Releases 检测…");
                Ngui.SetColor(hdrRemoteLbl, Gold);
                Ngui.SetText(hdrMetaLbl, string.IsNullOrEmpty(ManagerConfig.UpdateMirror) ? "直连 GitHub（继承系统代理）" : "镜像模式：" + ManagerConfig.UpdateMirror);
            }
            else if (pendingRestart)
            {
                Ngui.SetText(hdrRemoteLbl, "更新状态：v" + (string.IsNullOrEmpty(pendingVer) ? "?" : pendingVer) + " 已落盘就绪，请经 Steam 重启游戏生效");
                Ngui.SetColor(hdrRemoteLbl, OkCol);
                Ngui.SetText(hdrMetaLbl, "个人配置 / 快捷键 / 三方 Mod 已完整保留");
            }
            else if (lastResult == null)
            {
                Ngui.SetText(hdrRemoteLbl, "最新版本：尚未检测");
                Ngui.SetColor(hdrRemoteLbl, MistCol);
                Ngui.SetText(hdrMetaLbl, "仓库：" + UpdateCore.DefaultRepo);
            }
            else if (!lastResult.Ok)
            {
                Ngui.SetText(hdrRemoteLbl, "检测失败：" + lastResult.ErrorCode);
                Ngui.SetColor(hdrRemoteLbl, ErrCol);
                Ngui.SetText(hdrMetaLbl, "可点击「打开 Release 页」手工下载覆盖");
            }
            else
            {
                string tagTag = lastResult.HasUpdate ? ("发现新版：v" + lastResult.RemoteFrameworkVersion) : ("已是最新版：v" + lastResult.RemoteFrameworkVersion);
                if (lastResult.FromMock) tagTag += " [模拟验收]";
                Ngui.SetText(hdrRemoteLbl, tagTag + "（目标 API v" + lastResult.TargetApiVersion + "，最低兼容 v" + lastResult.TargetMinSupportedApi + "）");
                Ngui.SetColor(hdrRemoteLbl, lastResult.HasUpdate ? Gold : OkCol);
                Ngui.SetText(hdrMetaLbl, !string.IsNullOrEmpty(lastResult.PublishedUtc) ? ("发布于 " + lastResult.PublishedUtc) : ("仓库 " + lastResult.Repo));
            }

            RebuildLeftPane();
            RebuildRightPane();
            UpdateProgressVisualOnly();
            UpdateActionButtons(pendingRestart);
            Ngui.CleanHandlers();
        }

        static void RebuildLeftPane()
        {
            if (leftContent == null) return;
            DestroyAll(leftNodes);
            Ngui.DepthOffset = DepthBase + 30;
            float colW = modalColW - 28f;
            float scrollH = modalScrollH - 8f;
            float y = scrollH * 0.5f - 20f * Hv;
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = DepthBase + 30;

            try
            {
                if (lastResult == null || !lastResult.Ok)
                {
                    string hint = UpdateHelper.CheckPending ? "正在从 GitHub 拉取最新发布清单，请稍候…"
                        : (lastResult != null ? lastResult.ErrorMessage : "点击左下「重新检测」获取 GitHub Release 版本信息。");
                    AddBlock(leftContent.transform, leftNodes, "LeftInfo", hint, 17, lastResult != null && !lastResult.Ok ? ErrCol : MistCol, colW, ref y);
                }
                else
                {
                    string notes = string.IsNullOrEmpty(lastResult.ReleaseNotes) ? "（该 Release 未附带文本更新说明）" : lastResult.ReleaseNotes;
                    AddBlock(leftContent.transform, leftNodes, "Notes", notes, 16, MistCol, colW, ref y);
                    y -= 6f;
                    if (lastResult.ModDiffs.Count > 0)
                    {
                        AddBlock(leftContent.transform, leftNodes, "DiffHdr", "── 逐 Mod 版本变化（" + lastResult.ModDiffs.Count + " 项）──", 17, Gold, colW, ref y);
                        for (int i = 0; i < lastResult.ModDiffs.Count; i++)
                        {
                            ModVersionDiff d = lastResult.ModDiffs[i];
                            string tag = d.DiffKind == "new" ? "[新增] " : (d.DiffKind == "upgraded" ? "[升级] " : "[不变] ");
                            Color c = d.DiffKind == "new" ? OkCol : (d.DiffKind == "upgraded" ? Gold : new Color(0.68f, 0.72f, 0.70f));
                            string verStr = d.DiffKind == "new" ? ("-> v" + d.RemoteVersion) : ("v" + d.LocalVersion + " -> v" + d.RemoteVersion);
                            string line = tag + d.Name + " (" + d.Id + ")  " + verStr;
                            if (!string.IsNullOrEmpty(d.Author)) line += "  · 作者 " + d.Author;
                            if (!string.IsNullOrEmpty(d.Contributors)) line += " (贡献 " + d.Contributors + ")";
                            AddBlock(leftContent.transform, leftNodes, "Diff" + i, line, 15, c, colW, ref y);
                        }
                    }
                }
            }
            finally { Ngui.DepthOffset = prevOff; }

            float contentH = (scrollH * 0.5f - y) + 20f;
            leftMaxY = Mathf.Max(0f, contentH - scrollH);
            UiKit.SetScroll(leftContent, 0f, leftMaxY);
            if (leftSb != null) leftSb.Sync(0f, leftMaxY);
        }

        static void RebuildRightPane()
        {
            if (rightContent == null) return;
            DestroyAll(rightNodes);
            float colW = modalColW - 28f;
            float scrollH = modalScrollH - 8f;
            float y = scrollH * 0.5f - 20f * Hv;
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = DepthBase + 31;

            try
            {
                if (previewCompat.Count == 0)
                {
                    AddBlock(rightContent.transform, rightNodes, "NoThirdParty",
                        "未检测到非 GitHub 主仓集成的三方或外部数据 Mod。\n所有已安装内置/社区 Mod 均随主仓安全原子更新。",
                        16, OkCol, colW, ref y);
                }
                else
                {
                    for (int i = 0; i < previewCompat.Count; i++)
                    {
                        CompatReport r = previewCompat[i];
                        string sevTag = r.Worst == CompatSeverity.Error ? "[严重不兼容] "
                            : (r.Worst == CompatSeverity.Warn ? "[兼容注意] " : "[预计兼容] ");
                        Color col = r.Worst == CompatSeverity.Error ? ErrCol
                            : (r.Worst == CompatSeverity.Warn ? WarnCol : OkCol);
                        string ghTag = r.IsGithubManaged ? "（含独立 update_repo）" : "（非 GitHub 本地源，更新不会覆盖）";
                        AddBlock(rightContent.transform, rightNodes, "CompatHdr" + i, sevTag + r.ModId + " " + ghTag, 16, col, colW, ref y);
                        for (int j = 0; j < r.Findings.Count; j++)
                        {
                            CompatFinding f = r.Findings[j];
                            AddBlock(rightContent.transform, rightNodes, "CompatF" + i + "_" + j,
                                "  • " + f.Summary + "：" + f.Detail, 14, new Color(0.82f, 0.86f, 0.84f), colW, ref y);
                        }
                        y -= 6f;
                    }
                }

                if (lastResult != null && lastResult.ThirdPartyUpdates.Count > 0)
                {
                    AddBlock(rightContent.transform, rightNodes, "TpUpdHdr", "── 独立三方 GitHub 更新检查 ──", 16, Gold, colW, ref y);
                    for (int i = 0; i < lastResult.ThirdPartyUpdates.Count; i++)
                    {
                        ThirdPartyUpdateItem tp = lastResult.ThirdPartyUpdates[i];
                        string txt = tp.Name + " (" + tp.Repo + "): ";
                        Color col = MistCol;
                        if (!string.IsNullOrEmpty(tp.Error)) { txt += tp.Error; col = WarnCol; }
                        else if (tp.HasUpdate) { txt += "发现新版 v" + tp.RemoteVersion + "（当前 v" + tp.LocalVersion + "）"; col = Gold; }
                        else { txt += "已最新 v" + tp.RemoteVersion; col = OkCol; }
                        AddBlock(rightContent.transform, rightNodes, "TpUpd" + i, txt, 15, col, colW, ref y);
                    }
                }
            }
            finally { Ngui.DepthOffset = prevOff; }

            float contentH = (scrollH * 0.5f - y) + 20f;
            rightMaxY = Mathf.Max(0f, contentH - scrollH);
            UiKit.SetScroll(rightContent, 0f, rightMaxY);
            if (rightSb != null) rightSb.Sync(0f, rightMaxY);
        }

        static void AddBlock(Transform parent, List<GameObject> bucket, string name, string text, int size, Color col, float width, ref float y)
        {
            GameObject go = Ngui.Node(name, parent, new Vector3(-width * 0.5f, y, 0f));
            bucket.Add(go);
            object lbl = Ngui.Label(go, font, text, size, col, 5, "TopLeft", "Left", true, (int)width);
            Ngui.Set(lbl, "mEncoding", false);
            Ngui.ProcessLabel(lbl);
            object h = Ngui.Get(lbl, "mHeight");
            int hh = h is int && (int)h > 0 ? (int)h : 22;
            y -= hh + 8f;
        }

        static void UpdateProgressVisualOnly()
        {
            if (root == null) return;
            int pct = Math.Max(0, Math.Min(100, applyStatus.Percent));
            if (progFillGo != null && progFillWidget != null)
            {
                int w = Math.Max(2, (int)(progTrackW * (pct / 100f)));
                Ngui.Set(progFillWidget, "mWidth", w);
                Ngui.MarkChanged(progFillWidget);
            }
            string msg = applyStatus.Message;
            Color dc = MistCol;
            if (applyStatus.Stage == "running") dc = Gold;
            else if (applyStatus.Stage == "done") dc = OkCol;
            else if (applyStatus.Stage == "failed") dc = ErrCol;
            else if (applyStatus.Stage == "cancelled") dc = WarnCol;
            else if (lastResult != null && !lastResult.Ok)
            {
                dc = ErrCol;
                msg = lastResult.ErrorMessage;
            }
            else if (lastResult != null && lastResult.Ok)
            {
                dc = lastResult.HasUpdate ? Gold : OkCol;
                msg = lastResult.HasUpdate
                    ? ("已就绪：点击右下「一键更新」升级至 v" + lastResult.RemoteFrameworkVersion + "（自动校验 SHA-256 并保留全部个人配置）")
                    : "当前已是最新版本；无需更新。";
            }
            else if (UpdateHelper.CheckPending)
            {
                dc = Gold;
                msg = "正在连接 GitHub 检测最新版本（超时上限 10 秒）…";
            }
            else
            {
                msg = "就绪。";
            }

            if (statusDot != null) Ngui.SetColor(statusDot, dc);
            if (statusLbl != null)
            {
                Ngui.SetText(statusLbl, msg ?? "");
                Ngui.SetColor(statusLbl, dc == MistCol ? MistCol : dc);
            }
            if (progTextLbl != null)
                Ngui.SetText(progTextLbl, UpdateHelper.ApplyPending || applyStatus.Stage == "done" ? (pct + "%") : "");
        }

        static void UpdateActionButtons(bool pendingRestart)
        {
            if (btnCancelObj != null) btnCancelObj.SetActive(UpdateHelper.ApplyPending);
            if (btnCheckObj != null) btnCheckObj.SetActive(!UpdateHelper.ApplyPending && !UpdateHelper.CheckPending);
            bool canApply = !UpdateHelper.ApplyPending && !UpdateHelper.CheckPending && !pendingRestart &&
                            lastResult != null && lastResult.Ok && lastResult.HasUpdate && !string.IsNullOrEmpty(lastResult.ZipUrl);
            if (btnApplyObj != null)
            {
                btnApplyObj.SetActive(!UpdateHelper.ApplyPending);
                if (btnApplyLbl != null)
                {
                    Ngui.SetText(btnApplyLbl, pendingRestart ? "已就绪·请重启" : "一键更新");
                    Ngui.SetColor(btnApplyLbl, canApply ? Gold : (pendingRestart ? OkCol : new Color(0.50f, 0.54f, 0.52f)));
                }
                BoxCollider bc = btnApplyObj.GetComponent<BoxCollider>();
                if (bc != null) bc.enabled = canApply;
            }
        }

        static void DestroyAll(List<GameObject> nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i] != null) UnityEngine.Object.Destroy(nodes[i]);
            nodes.Clear();
        }
    }
}
