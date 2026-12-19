// LoadAccelerator.cs - 三阶段跨硬件安全读条加速引擎（纯反射，零 IL 改写）。
//
// 为什么分三阶段（而非粗暴全全程 vSync=0, targetFrameRate=-1）：
//   阶段 1（I/O 与 ModHook 实时解密期，loadedLevelName == "Loading"）：
//     所有 .s/.pk 为加密未压缩包体，读盘同时需 CPU 实时解密。若此时空场景无上限狂飙 3000 FPS，
//     高配卡会产生明显显卡啸叫，双核老 CPU 反而会被主线程抢光算力拖慢加载。
//     因此本阶段温和限帧（双核 60 / 四核+ 120）+ 提升 backgroundLoadingPriority（双核 Normal / 四核+ High）。
//   阶段 2（场景已激活但全屏 UILoad 伪进度条仍在 1%/帧空转期）：
//     静音被遮罩完全盖住的非 UI 3D 相机（ShiauYauGuCamera / HighlightingCamera / Mirror Refl Camera）与 TasharenWater，
//     同时将限帧提到 180~240 FPS，让 ~70-100 帧伪进度条在 ~0.3s 内跑完（而非渲染 6.5 万对象拖成 7.5 秒）。
//     内置 25 秒超时兜底，绝不因异常留黑屏。
//   阶段 3（读条结束后的 MapData._StartDelayLoading 延迟流式加载 NPC 模型期）：
//     遮罩消失当帧立即 100% 恢复全部相机与帧率设置；若 78+ NPC 模型仍在从 19 个 Model*.pk 异步读取，
//     按磁盘/CPU 档位将 backgroundLoadingPriority 柔和降至 BelowNormal（HDD/双核降至 Low），抹平进图走路卡顿。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public enum LoadPhase { Idle = 0, IoLoading = 1, PostActiveSprint = 2, PostLoadSettling = 3 }

    public static class LoadAccelerator
    {
        public static LoadPhase Phase { get; private set; }
        public static bool IsActive { get { return Phase == LoadPhase.IoLoading || Phase == LoadPhase.PostActiveSprint; } }
        public static int LoadGeneration { get; private set; }
        public static void BumpGeneration() { LoadGeneration++; }
        public static string LastLoadSummary = "尚未记录切图加载";
        public static int TotalBoostedLoads { get; private set; }

        const float MaxMuteSeconds = 25f;

        static bool wasAnyLoading;
        static bool waterScannedThisLoad;

        static bool reflReady;
        static MethodInfo mIsLoading;
        static FieldInfo fGlobalLoading;
        static Type tUiLoad;
        static FieldInfo fUiLoadShow;
        static Type tMapData;
        static FieldInfo fDelayList;
        static Type tUICamera;
        static Type tTasharenWater;

        static bool savedGlobals;
        static ThreadPriority origBgPriority;
        static int origVSync;
        static int origTargetFps;

        static float loadT0;
        static float postActiveT0;
        static float muteT0;
        static string targetScene = "";
        static int mutedCamCountPeak;

        static readonly List<Camera> mutedCameras = new List<Camera>();
        static readonly List<MaskedCamera> maskedMainCameras = new List<MaskedCamera>();
        static readonly List<Behaviour> mutedWaters = new List<Behaviour>();

        class MaskedCamera
        {
            public Camera Cam;
            public int OrigMask;
            public CameraClearFlags OrigClear;
        }

        static void EnsureReflection()
        {
            if (reflReady) return;
            reflReady = true;
            Type tGame = Util.Find("Heluo.Wulin.Game");
            if (tGame != null) mIsLoading = Util.MethodByArity(tGame, "IsLoading", 0);
            Type tGg = Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null) fGlobalLoading = Util.FindField(tGg, "m_bLoading");
            tUiLoad = Util.Find("Heluo.Wulin.UI.UILoad");
            if (tUiLoad != null) fUiLoadShow = Util.FindField(tUiLoad, "m_bShow");
            tMapData = Util.Find("Heluo.Wulin.MapData");
            if (tMapData != null) fDelayList = Util.FindField(tMapData, "m_NpcConductDelayLoadList");
            tUICamera = Util.Find("UICamera");
            tTasharenWater = Util.Find("TasharenWater");
        }

        public static bool IsGameLoading()
        {
            EnsureReflection();
            if (mIsLoading != null)
            {
                try
                {
                    object r = mIsLoading.Invoke(null, null);
                    if (r is bool && (bool)r) return true;
                }
                catch { }
            }
            if (fGlobalLoading != null)
            {
                try
                {
                    object r = fGlobalLoading.GetValue(null);
                    if (r is bool && (bool)r) return true;
                }
                catch { }
            }
            return false;
        }

        public static bool IsLoadingCurtainShown()
        {
            EnsureReflection();
            if (tUiLoad == null || fUiLoadShow == null) return false;
            object layer = Util.GetLayer(tUiLoad);
            if (layer == null) return false;
            try { return (bool)fUiLoadShow.GetValue(layer); }
            catch { return false; }
        }

        public static int PendingDelayNpcCount()
        {
            EnsureReflection();
            if (tMapData == null || fDelayList == null) return 0;
            object md = Util.GetSingleton(tMapData);
            if (md == null) return 0;
            try
            {
                ICollection c = fDelayList.GetValue(md) as ICollection;
                return c != null ? c.Count : 0;
            }
            catch { return 0; }
        }

        public static void Tick(bool enabled)
        {
            EnsureReflection();
            bool loading = IsGameLoading();
            if (loading && !wasAnyLoading)
            {
                LoadGeneration++;
            }
            wasAnyLoading = loading;

            if (!enabled || !Config.Effective.LoadBoost)
            {
                if (Phase != LoadPhase.Idle || mutedCameras.Count > 0 || maskedMainCameras.Count > 0 || mutedWaters.Count > 0 || savedGlobals)
                    RestoreAll("disabled");
                return;
            }

            bool curtain = IsLoadingCurtainShown();
            string scene = "";
            try { scene = Application.loadedLevelName ?? ""; } catch { }
            float now = Time.realtimeSinceStartup;

            if (loading || curtain)
            {
                if (Phase == LoadPhase.Idle || Phase == LoadPhase.PostLoadSettling)
                {
                    BeginLoading(now, scene);
                }

                if (scene == "Loading")
                {
                    // 阶段 1：I/O 与解密期
                    Phase = LoadPhase.IoLoading;
                    QualitySettings.vSyncCount = 0;
                    Application.backgroundLoadingPriority = HardwareProfile.Cpu == CpuTier.Low
                        ? ThreadPriority.Normal
                        : ThreadPriority.High;
                    Application.targetFrameRate = HardwareProfile.Cpu == CpuTier.Low ? 60 : 120;
                }
                else
                {
                    // 阶段 2：目标场景已激活，但 UILoad 遮罩仍在覆盖（伪进度条空转期）
                    if (Phase != LoadPhase.PostActiveSprint)
                    {
                        Phase = LoadPhase.PostActiveSprint;
                        postActiveT0 = now;
                        muteT0 = now;
                        targetScene = scene;
                        if (loadT0 > 0f)
                            HardwareProfile.ObserveBigMapIo(scene, postActiveT0 - loadT0);
                    }

                    QualitySettings.vSyncCount = 0;
                    Application.backgroundLoadingPriority = HardwareProfile.Cpu == CpuTier.Low
                        ? ThreadPriority.Normal
                        : ThreadPriority.High;
                    Application.targetFrameRate = HardwareProfile.Cpu == CpuTier.Low ? 180 : 240;

                    if (curtain && (now - muteT0) < MaxMuteSeconds)
                    {
                        MuteWorldCamerasAndWater();
                    }
                    else
                    {
                        // 遮罩已退或超时兜底：立即恢复画面
                        RestoreMutedWorld();
                    }
                }
                return;
            }

            // 刚结束加载遮罩 -> 立即恢复 3D 相机与帧率控制，进入阶段 3（若仍有延迟 NPC 加载）
            if (Phase == LoadPhase.IoLoading || Phase == LoadPhase.PostActiveSprint)
            {
                RestoreMutedWorld();
                RestoreVSyncAndFps();

                float total = loadT0 > 0f ? (now - loadT0) : 0f;
                float io = (postActiveT0 > loadT0 && loadT0 > 0f) ? (postActiveT0 - loadT0) : total;
                float post = (postActiveT0 > loadT0 && loadT0 > 0f) ? (now - postActiveT0) : 0f;
                string sc = !string.IsNullOrEmpty(targetScene) ? targetScene : scene;
                TotalBoostedLoads++;
                LastLoadSummary = sc + " " + total.ToString("F2", CultureInfo.InvariantCulture) + "s (IO=" +
                    io.ToString("F2", CultureInfo.InvariantCulture) + "s, 激活后=" +
                    post.ToString("F2", CultureInfo.InvariantCulture) + "s, 静音相机=" + mutedCamCountPeak + ")";
                if (Config.Verbose) Log.Line("load boost done: " + LastLoadSummary);

                int pending = PendingDelayNpcCount();
                if (pending > 0)
                {
                    Phase = LoadPhase.PostLoadSettling;
                    ApplySettlingPriority();
                }
                else
                {
                    RestoreBgPriority();
                    Phase = LoadPhase.Idle;
                }
                return;
            }

            if (Phase == LoadPhase.PostLoadSettling)
            {
                int pending = PendingDelayNpcCount();
                if (pending > 0)
                {
                    ApplySettlingPriority();
                }
                else
                {
                    RestoreBgPriority();
                    Phase = LoadPhase.Idle;
                }
            }
        }

        static void BeginLoading(float now, string scene)
        {
            if (!savedGlobals)
            {
                origBgPriority = Application.backgroundLoadingPriority;
                origVSync = QualitySettings.vSyncCount;
                origTargetFps = Application.targetFrameRate;
                savedGlobals = true;
            }
            loadT0 = now;
            postActiveT0 = 0f;
            muteT0 = now;
            targetScene = scene == "Loading" ? "" : scene;
            mutedCamCountPeak = 0;
            waterScannedThisLoad = false;
            Phase = LoadPhase.IoLoading;
        }

        static void ApplySettlingPriority()
        {
            StorageTier st = HardwareProfile.EffectiveStorage(Config.Effective.StorageMode);
            if (st == StorageTier.Hdd || HardwareProfile.Cpu == CpuTier.Low)
                Application.backgroundLoadingPriority = ThreadPriority.Low;
            else
                Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
        }

        static bool IsMainCamera(Camera c)
        {
            if (c == null) return false;
            if (ReferenceEquals(c, Camera.main)) return true;
            try { return c.CompareTag("MainCamera"); }
            catch { return false; }
        }

        static bool HasMaskedCamera(Camera c)
        {
            for (int i = 0; i < maskedMainCameras.Count; i++)
                if (ReferenceEquals(maskedMainCameras[i].Cam, c)) return true;
            return false;
        }

        static void MuteWorldCamerasAndWater()
        {
            Camera[] cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                Camera c = cams[i];
                if (c == null || !c.enabled) continue;
                if (IsProtectedUiCamera(c)) continue;
                if (IsMainCamera(c))
                {
                    // 保持 MainCamera 启用，避免读条末帧过场协程读取 Camera.main 返回 null 抛 NRE 并滞留 NextClipList
                    if (!HasMaskedCamera(c))
                    {
                        MaskedCamera mc = new MaskedCamera();
                        mc.Cam = c;
                        mc.OrigMask = c.cullingMask;
                        mc.OrigClear = c.clearFlags;
                        maskedMainCameras.Add(mc);
                    }
                    c.cullingMask = 0;
                    c.clearFlags = CameraClearFlags.Nothing;
                    continue;
                }
                c.enabled = false;
                if (!mutedCameras.Contains(c)) mutedCameras.Add(c);
            }
            int mutedTotal = mutedCameras.Count + maskedMainCameras.Count;
            if (mutedTotal > mutedCamCountPeak) mutedCamCountPeak = mutedTotal;

            // 仅在进入目标场景激活期扫描一次 TasharenWater（切忌每帧 FindObjectsOfType 扫 6.5 万对象！）
            if (!waterScannedThisLoad && tTasharenWater != null)
            {
                waterScannedThisLoad = true;
                UnityEngine.Object[] ws = UnityEngine.Object.FindObjectsOfType(tTasharenWater);
                for (int i = 0; i < ws.Length; i++)
                {
                    Behaviour b = ws[i] as Behaviour;
                    if (b == null || !b.enabled) continue;
                    b.enabled = false;
                    if (!mutedWaters.Contains(b)) mutedWaters.Add(b);
                }
            }
        }

        static bool IsProtectedUiCamera(Camera c)
        {
            if (c == null) return true;
            string n = c.name ?? "";
            if (n == "WindowScaleBlack") return true;
            if (tUICamera != null && c.GetComponent(tUICamera) != null) return true;
            Transform root = c.transform != null ? c.transform.root : null;
            if (root != null)
            {
                string rn = root.name ?? "";
                if (rn == "UI Root" || rn == "UI_NGUI") return true;
            }
            // 层掩码仅包含 UI 层（Layer 5 / Layer 8 / Layer 31 等正交 UI 相机）不静音
            if (c.orthographic && n == "Camera") return true;
            return false;
        }

        static void RestoreMutedWorld()
        {
            for (int i = 0; i < maskedMainCameras.Count; i++)
            {
                MaskedCamera mc = maskedMainCameras[i];
                if (mc != null && mc.Cam != null)
                {
                    mc.Cam.cullingMask = mc.OrigMask;
                    mc.Cam.clearFlags = mc.OrigClear;
                }
            }
            maskedMainCameras.Clear();

            for (int i = 0; i < mutedCameras.Count; i++)
            {
                Camera c = mutedCameras[i];
                if (c != null) c.enabled = true;
            }
            mutedCameras.Clear();

            for (int i = 0; i < mutedWaters.Count; i++)
            {
                Behaviour b = mutedWaters[i];
                if (b != null) b.enabled = true;
            }
            mutedWaters.Clear();
        }

        static void RestoreVSyncAndFps()
        {
            if (!savedGlobals) return;
            QualitySettings.vSyncCount = origVSync;
            Application.targetFrameRate = origTargetFps;
            // 让 RenderOptimizer 紧接着接管玩家设定的 VSync / FPS 上限
            RenderOptimizer.MarkGlobalsDirty();
        }

        static void RestoreBgPriority()
        {
            if (!savedGlobals) return;
            Application.backgroundLoadingPriority = origBgPriority;
            savedGlobals = false;
        }

        public static void RestoreAll(string reason)
        {
            RestoreMutedWorld();
            RestoreVSyncAndFps();
            RestoreBgPriority();
            Phase = LoadPhase.Idle;
            if (Config.Verbose && !string.IsNullOrEmpty(reason))
                Log.Line("load boost restored (" + reason + ")");
        }
    }
}
