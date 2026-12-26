// FpsOverlay.cs - 轻量水墨青玉圆角性能监控悬浮角标（FPS | ms | 32位VAS | 当前场景与档位）。
//
// 设计遵守 Mods\Common\docs\ui-build-playbook.md：
//   * 宽/高/圆角半径全偶数（476x38, r=10），杜绝 1px 水平接缝；
//   * 全部 UILabel 关闭 mEncoding（防止 NGUI 把 [F10] 当透明标签吞掉）；
//   * 默认关闭（show_hud=0），F10（避开原版与全部已装 Mod 热键）或 F9 管理器实时切换；
//   * 自动挂载 UI Root（战斗中自动切至 UI_NGUI/Camera），停用当帧彻底销毁零残留。
using System;
using System.Globalization;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public static class FpsOverlay
    {
        public static bool IsVisible { get { return root != null && root.activeInHierarchy; } }
        public static float CurrentFps { get; private set; }
        public static float CurrentMs { get; private set; }

        const int MinPillW = 540;
        const int PillH = 38;
        const int PillR = 10;
        const int PadRight = 18;
        const float LeftFpsOffset = 34f;
        const float GapBetweenLabels = 12f;

        static GameObject root;
        static GameObject pillGo;
        static GameObject fpsGo;
        static GameObject infoGo;
        static Transform mountedParent;
        static object fpsComp;
        static object infoComp;
        static RoundRef bgRef;
        static RoundRef bdRef;
        static RoundRef dotRef;
        static int curPillW = MinPillW;
        static object uiFont;
        static float Wd = 1920f, Hd = 1080f;
        static float builtW, builtH;

        static int sampleFrames;
        static float sampleStart;
        static float nextUiRefresh;
        static float nextParentProbe;

        static readonly Color PillBg = new Color(0.024f, 0.056f, 0.072f, 0.86f);
        static readonly Color PillBd = new Color(0.18f, 0.64f, 0.68f, 0.72f);
        static readonly Color ColGood = new Color(0.32f, 0.92f, 0.62f, 1f);
        static readonly Color ColMid = new Color(0.96f, 0.80f, 0.34f, 1f);
        static readonly Color ColLow = new Color(0.98f, 0.42f, 0.34f, 1f);
        static readonly Color ColMist = new Color(0.84f, 0.91f, 0.92f, 0.96f);

        public static void SampleFrame()
        {
            float now = Time.realtimeSinceStartup;
            if (sampleStart <= 0f) { sampleStart = now; sampleFrames = 0; }
            sampleFrames++;
            float dt = now - sampleStart;
            if (dt >= 0.30f)
            {
                CurrentFps = sampleFrames / dt;
                CurrentMs = CurrentFps > 0.01f ? (1000f / CurrentFps) : 0f;
                sampleStart = now;
                sampleFrames = 0;
            }
        }

        public static void Tick(bool show)
        {
            // 任意全屏 Mod 模态浮窗打开时自动暂隐角标，关闭即自动恢复，避免遮挡顶部栏
            if (show && ModBus.IsAnyOverlayOpen(null)) show = false;

            if (!show)
            {
                if (root != null) Destroy();
                return;
            }

            float now = Time.realtimeSinceStartup;

            // 检查挂载宿主（主世界 UI Root 或战斗 UI_NGUI/Camera）
            if (root == null || mountedParent == null || !mountedParent.gameObject.activeInHierarchy)
            {
                if (now >= nextParentProbe)
                {
                    nextParentProbe = now + 0.35f;
                    Transform host = FindActiveUiHost();
                    if (host != null) Build(host);
                }
                return;
            }

            // 窗口缩放热适应
            MeasureDesignSpace(mountedParent);
            if (Mathf.Abs(Wd - builtW) > 2f || Mathf.Abs(Hd - builtH) > 2f)
            {
                Transform host = mountedParent;
                Build(host);
                return;
            }

            if (now < nextUiRefresh) return;
            nextUiRefresh = now + 0.30f;
            UpdateText();
            ModBus.SetHudReserve("PerfBoost.Fps", "TopLeft", PillH + 10f);
        }

        static Transform FindActiveUiHost()
        {
            Transform ur = Util.UiRootTransform();
            if (ur != null && ur.gameObject != null && ur.gameObject.activeInHierarchy)
                return ur;
            // 战斗场景 UI Root 失活，回退到 UI_NGUI/Camera
            try
            {
                GameObject ngui = GameObject.Find("UI_NGUI");
                if (ngui != null && ngui.activeInHierarchy)
                {
                    Transform cam = ngui.transform.Find("Camera");
                    return cam != null ? cam : ngui.transform;
                }
            }
            catch { }
            return null;
        }

        static void MeasureDesignSpace(Transform host)
        {
            Wd = 1920f; Hd = 1080f;
            if (host == null) return;
            try
            {
                Camera cam = host.GetComponent<Camera>();
                if (cam == null && host.root != null)
                    cam = host.root.gameObject.GetComponentInChildren<Camera>();
                float s = host.lossyScale.x;
                if (cam != null && cam.orthographic && cam.pixelHeight > 1f && s > 1e-6f)
                {
                    float ppu = cam.pixelHeight / (2f * cam.orthographicSize);
                    float dpp = 1f / (ppu * s);
                    Wd = cam.pixelWidth * dpp;
                    Hd = cam.pixelHeight * dpp;
                }
            }
            catch { }
            if (Wd < 800f) Wd = 800f;
            if (Hd < 600f) Hd = 600f;
        }

        static void Build(Transform host)
        {
            Destroy();
            if (host == null) return;
            if (uiFont == null) uiFont = Ngui.FindUIFont("ChnieseFont");
            if (uiFont == null) return;

            MeasureDesignSpace(host);
            builtW = Wd;
            builtH = Hd;
            mountedParent = host;

            int layer = host.gameObject.layer;
            int prevOff = Ngui.DepthOffset;
            Ngui.DepthOffset = 0;
            try
            {
                // 保持 UIPanel 根节点在原点，子容器 Pill 负责定位（与 QuickBattle/ModManager 保持一致，避免 UIPanel 偏移影响 Label）
                root = Ngui.Node("PerfBoostHud", host, Vector3.zero);
                Ngui.Panel(root, 480);

                int maxW = MaxPillWidth();
                curPillW = MinPillW;
                if (curPillW > maxW) curPillW = maxW;

                float px = -Wd * 0.5f + 16f + curPillW * 0.5f;
                float py = Hd * 0.5f - 14f - PillH * 0.5f;
                pillGo = Ngui.Node("Pill", root.transform, new Vector3(px, py, 0f));

                bgRef = UiKit.RoundSolid(pillGo.transform, "Bg", Vector3.zero, curPillW, PillH, PillR, PillBg, 10);
                bdRef = UiKit.RoundFrame(pillGo.transform, "Bd", Vector3.zero, curPillW, PillH, PillR, 2, PillBd, 12);

                // 左侧状态圆点（10x10 r=4 全偶数）
                dotRef = UiKit.RoundSolid(pillGo.transform, "Dot", new Vector3(-curPillW * 0.5f + 18f, 0f, 0f), 10, 10, 4, ColGood, 14);

                // FPS 主数值标签（保存 UILabel 组件句柄，不做 ResizeFreely 外的 width/height 强写）
                fpsGo = Ngui.Node("FpsVal", pillGo.transform, new Vector3(-curPillW * 0.5f + LeftFpsOffset, 0f, 0f));
                fpsComp = Ngui.Label(fpsGo, uiFont, "-- FPS · --ms", 18, ColGood, 16, "Left", "Left", false, 0);
                if (fpsComp != null)
                {
                    Ngui.Set(fpsComp, "mEncoding", false);
                    ApplyCrispShadow(fpsComp);
                }

                // 详细信息（32位VAS | CPU/GPU负载 | 场景与档位）
                infoGo = Ngui.Node("Info", pillGo.transform, new Vector3(-curPillW * 0.5f + 196f, 0f, 0f));
                infoComp = Ngui.Label(infoGo, uiFont, "", 16, ColMist, 16, "Left", "Left", false, 0);
                if (infoComp != null)
                {
                    Ngui.Set(infoComp, "mEncoding", false);
                    ApplyCrispShadow(infoComp);
                }

                SetLayerRecursive(root, layer);
            }
            finally
            {
                Ngui.DepthOffset = prevOff;
            }
            UpdateText();
            ModBus.SetHudReserve("PerfBoost.Fps", "TopLeft", PillH + 10f);
        }

        static int MaxPillWidth()
        {
            int maxW = ((int)(Wd - 32f)) & ~1;
            return maxW < 240 ? 240 : maxW;
        }

        static float MeasureLabelWidth(object lbl, string text, int fontSize)
        {
            if (lbl != null)
            {
                try
                {
                    Ngui.ProcessLabel(lbl);
                    object psObj = Ngui.Get(lbl, "printedSize");
                    if (psObj is Vector2)
                    {
                        Vector2 ps = (Vector2)psObj;
                        if (ps.x > 1f) return ps.x;
                    }
                }
                catch { }
            }
            if (string.IsNullOrEmpty(text)) return 0f;
            float w = 0f;
            for (int i = 0; i < text.Length; i++)
                w += text[i] > 127 ? fontSize * 1.05f : fontSize * 0.56f;
            return w;
        }

        static void SyncPillLayout(float fpsW, float infoW)
        {
            if (pillGo == null || root == null) return;
            float infoX = LeftFpsOffset + Mathf.Max(136f, Mathf.Ceil(fpsW)) + GapBetweenLabels;
            int needed = (int)Mathf.Ceil(infoX + infoW + PadRight);
            int maxW = MaxPillWidth();
            int minW = Math.Min(MinPillW, maxW);
            int targetW = ((needed + 15) / 16) * 16;
            if ((targetW & 1) != 0) targetW++;
            if (targetW < minW) targetW = minW;
            if (targetW > maxW) targetW = maxW;

            if (targetW > curPillW || curPillW - targetW >= 48)
            {
                if (targetW != curPillW)
                {
                    curPillW = targetW;
                    float px = -Wd * 0.5f + 16f + curPillW * 0.5f;
                    float py = Hd * 0.5f - 14f - PillH * 0.5f;
                    pillGo.transform.localPosition = new Vector3(px, py, 0f);

                    int layer = root.layer;
                    int prevOff = Ngui.DepthOffset;
                    Ngui.DepthOffset = 0;
                    try
                    {
                        if (bgRef != null && bgRef.Root != null) UnityEngine.Object.Destroy(bgRef.Root);
                        if (bdRef != null && bdRef.Root != null) UnityEngine.Object.Destroy(bdRef.Root);
                        bgRef = UiKit.RoundSolid(pillGo.transform, "Bg", Vector3.zero, curPillW, PillH, PillR, PillBg, 10);
                        bdRef = UiKit.RoundFrame(pillGo.transform, "Bd", Vector3.zero, curPillW, PillH, PillR, 2, PillBd, 12);
                        if (bgRef != null && bgRef.Root != null) SetLayerRecursive(bgRef.Root, layer);
                        if (bdRef != null && bdRef.Root != null) SetLayerRecursive(bdRef.Root, layer);
                    }
                    finally
                    {
                        Ngui.DepthOffset = prevOff;
                    }
                }
            }

            float halfW = curPillW * 0.5f;
            if (dotRef != null && dotRef.Root != null)
                dotRef.Root.transform.localPosition = new Vector3(-halfW + 18f, 0f, 0f);
            if (fpsGo != null)
                fpsGo.transform.localPosition = new Vector3(-halfW + LeftFpsOffset, 0f, 0f);
            if (infoGo != null)
                infoGo.transform.localPosition = new Vector3(-halfW + infoX, 0f, 0f);
        }

        static void ApplyCrispShadow(object lbl)
        {
            if (lbl == null) return;
            Type lt = Ngui.T("UILabel");
            if (lt != null)
            {
                Type ef = lt.GetNestedType("Effect");
                if (ef != null) { try { Ngui.Set(lbl, "mEffectStyle", Enum.Parse(ef, "Shadow")); } catch { } }
            }
            Ngui.Set(lbl, "mEffectColor", new Color(0f, 0f, 0f, 0.92f));
            Ngui.Set(lbl, "mEffectDistance", new Vector2(1.5f, 1.5f));
            Ngui.MarkChanged(lbl);
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        static void UpdateText()
        {
            if (fpsComp == null || infoComp == null) return;

            float fps = CurrentFps;
            float ms = CurrentMs;
            Color c = fps >= 50f ? ColGood : (fps >= 30f ? ColMid : ColLow);

            string fpsStr = fps > 0.1f
                ? (fps.ToString("F0", CultureInfo.InvariantCulture) + " FPS · " + ms.ToString("F1", CultureInfo.InvariantCulture) + "ms")
                : "-- FPS · --ms";
            Ngui.SetText(fpsComp, fpsStr);
            Ngui.SetColor(fpsComp, c);
            if (dotRef != null) dotRef.SetColor(c);

            float vasUsedG = HardwareProfile.UsedVasMB / 1024f;
            float vasTotG = HardwareProfile.TotalVasMB / 1024f;
            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }
            string scTag = ShortSceneLabel(sc);
            string presetTag = Config.PresetDisplayName(Config.Preset);
            string vasWarn = HardwareProfile.VasWarning ? "!" : "";
            string workTag = "";
            if (WorkloadProbe.IsActive && WorkloadProbe.CpuSampleReady)
            {
                workTag = " | CPU " + WorkloadProbe.MainThreadCpuPct.ToString("F0", CultureInfo.InvariantCulture) + "%";
                if (WorkloadProbe.GpuCounterAvailable && WorkloadProbe.GpuSampleReady)
                    workTag += " · GPU " + WorkloadProbe.Gpu3dAdapterPct.ToString("F0", CultureInfo.InvariantCulture) + "%(" + WorkloadProbe.BottleneckShortLabel() + ")";
                else
                    workTag += "(" + WorkloadProbe.BottleneckShortLabel() + ")";
            }

            string infoStr = "| VAS " + vasUsedG.ToString("F1", CultureInfo.InvariantCulture) + "/" +
                             vasTotG.ToString("F1", CultureInfo.InvariantCulture) + "G" + vasWarn +
                             workTag + " | " + scTag + "·" + presetTag;
            Ngui.SetText(infoComp, infoStr);
            Ngui.SetColor(infoComp, HardwareProfile.VasWarning ? ColLow : ColMist);

            float fpsW = MeasureLabelWidth(fpsComp, fpsStr, 18);
            float infoW = MeasureLabelWidth(infoComp, infoStr, 16);
            SyncPillLayout(fpsW, infoW);
        }

        static string ShortSceneLabel(string s)
        {
            if (s == "M0013") return "杭州";
            if (s == "M0019") return "成都";
            if (s == "M0001") return "洛阳";
            if (s == "M0005") return "杜康村";
            if (s == "M0010") return "铸剑山庄";
            if (s == "M0006") return "少林";
            if (s == "M0007") return "武当";
            if (s == "M0031") return "忘忧谷";
            if (s == "M0033") return "洛阳地宫";
            if (s == "M0000") return "大地图";
            if (s == "Develop") return "养成";
            if (s == "GameStart") return "标题";
            if (string.IsNullOrEmpty(s)) return "-";
            return s;
        }

        public static void Destroy()
        {
            ModBus.ClearHudReserve("PerfBoost.Fps");
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null;
            pillGo = null;
            fpsGo = null;
            infoGo = null;
            mountedParent = null;
            fpsComp = null;
            infoComp = null;
            bgRef = null;
            bdRef = null;
            dotRef = null;
        }
    }
}
