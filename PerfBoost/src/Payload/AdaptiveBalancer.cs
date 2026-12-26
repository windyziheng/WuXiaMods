// AdaptiveBalancer.cs - 闭环双向 CPU <-> GPU 算力平衡状态机（带 3-4s 滑动窗口与迟滞死区）。
//
// 核心策略（严格保留用户显式配置，只在项值为跟随预设时参与调控）：
//   * CPU 限（CpuShiftLevel 1..2）：将中远距点光源改为 ForceVertex（GPU 顶点通道），动态收紧阴影距离与中小建筑投射，
//     在 GPU 仍空闲时同步开启全向各向异性过滤（0 DrawCall）补偿远处地砖/瓦片清晰度；
//   * GPU 限（GpuShiftLevel 1..2）：由空闲 CPU 暗号加速裁剪微物件、收缩粒子距、提升 Highlight/Bloom 降采样，
//     并在超压时释放各向异性过滤、降低逐像素光与核显贴图分辨率；
//   * 一切调节均随场景切换重置、过场电影/模态面板时冻结、F9 停用或切回 off/monitor 时 100% 精确还原原版。
using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public static class AdaptiveBalancer
    {
        public static bool IsReady { get; private set; }
        public static int CpuShiftLevel { get; private set; }
        public static int GpuShiftLevel { get; private set; }
        public static bool ManualForced { get; private set; }

        public static bool IsActiveMode
        {
            get { return Config.Effective != null && Config.Effective.BalanceMode == "auto"; }
        }

        public static bool WantForceAniso
        {
            get
            {
                return IsActiveMode &&
                       GpuShiftLevel == 0 &&
                       HardwareProfile.Gpu != GpuTier.LowIgpu &&
                       (!WorkloadProbe.GpuCounterAvailable || !WorkloadProbe.GpuSampleReady || WorkloadProbe.Gpu3dAdapterPct < 65f);
            }
        }

        public static bool WantDisableAniso
        {
            get { return IsActiveMode && GpuShiftLevel >= 1; }
        }

        static string lastScene = "";
        static float sceneEnteredAt;
        static float nextEvalAt;
        static float lastAdjustAt;
        static int lowStreak;
        static int highStreak;
        static bool lastAnisoForce;

        static readonly float[] fpsRing = new float[3];
        static int fpsRingIdx;
        static int fpsRingCount;

        static bool reflReady;
        static FieldInfo fGlobalMovie;

        static void EnsureReflection()
        {
            if (reflReady) return;
            reflReady = true;
            Type tGg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null) fGlobalMovie = Util.FindField(tGg, "m_bMovie");
        }

        static bool IsMovieOrModalUiOpen()
        {
            EnsureReflection();
            if (fGlobalMovie != null)
            {
                try { if ((bool)fGlobalMovie.GetValue(null)) return true; } catch { }
            }
            if (HotkeyClient.IsUIOpen()) return true;
            GameObject mgr = Util.FindUiChild("cFormModManager");
            if (mgr != null && mgr.activeInHierarchy) return true;
            return false;
        }

        public static void Tick(bool enabled)
        {
            IsReady = enabled;
            if (!enabled) return;

            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }
            float now = Time.realtimeSinceStartup;

            if (sc != lastScene)
            {
                lastScene = sc;
                sceneEnteredAt = now;
                CpuShiftLevel = 0;
                GpuShiftLevel = 0;
                ManualForced = false;
                lowStreak = 0;
                highStreak = 0;
                fpsRingIdx = 0;
                fpsRingCount = 0;
                lastAdjustAt = now;
                lastAnisoForce = WantForceAniso;
            }

            if (!IsActiveMode)
            {
                if (CpuShiftLevel != 0 || GpuShiftLevel != 0 || ManualForced)
                {
                    CpuShiftLevel = 0;
                    GpuShiftLevel = 0;
                    ManualForced = false;
                    RenderOptimizer.MarkAllDirty();
                    SceneCuller.InvalidateWorldCache();
                }
                return;
            }

            bool curAnisoForce = WantForceAniso;
            if (curAnisoForce != lastAnisoForce)
            {
                lastAnisoForce = curAnisoForce;
                RenderOptimizer.MarkGlobalsDirty();
            }

            if (ManualForced) return;
            if (LoadAccelerator.IsActive || sc == "Loading" || sc == "GameStart" || sc == "Develop") return;
            if (now - sceneEnteredAt < 3.5f) return;
            if (IsMovieOrModalUiOpen()) return;

            if (now < nextEvalAt) return;
            nextEvalAt = now + 1.0f;

            float curFps = FpsOverlay.CurrentFps;
            if (curFps <= 0.5f) return;

            fpsRing[fpsRingIdx] = curFps;
            fpsRingIdx = (fpsRingIdx + 1) % fpsRing.Length;
            if (fpsRingCount < fpsRing.Length) fpsRingCount++;
            if (fpsRingCount < 2) return;

            float sum = 0f;
            for (int i = 0; i < fpsRingCount; i++) sum += fpsRing[i];
            float avgFps = sum / fpsRingCount;

            float lowTarget = (HardwareProfile.Gpu == GpuTier.LowIgpu) ? 38f : 46f;
            if (Config.Effective.FpsCap > 0)
                lowTarget = Math.Min(lowTarget, Config.Effective.FpsCap - 4f);
            if (lowTarget < 24f) lowTarget = 24f;
            float recoverTarget = lowTarget + 12f;

            if (avgFps < lowTarget)
            {
                lowStreak++;
                highStreak = 0;
                if (lowStreak >= 3 && (now - lastAdjustAt) >= 3.5f)
                {
                    BottleneckKind eff = ResolveEffectiveBottleneck();
                    int prevCpu = CpuShiftLevel;
                    int prevGpu = GpuShiftLevel;

                    if (eff == BottleneckKind.CpuBound)
                    {
                        if (GpuShiftLevel > 0) GpuShiftLevel--;
                        else if (CpuShiftLevel == 0) CpuShiftLevel = 1;
                        else if (CpuShiftLevel == 1 && avgFps < lowTarget - 8f) CpuShiftLevel = 2;
                    }
                    else
                    {
                        if (CpuShiftLevel > 0) CpuShiftLevel--;
                        else if (GpuShiftLevel == 0) GpuShiftLevel = 1;
                        else if (GpuShiftLevel == 1 && avgFps < lowTarget - 8f) GpuShiftLevel = 2;
                    }

                    if (CpuShiftLevel != prevCpu || GpuShiftLevel != prevGpu)
                    {
                        lastAdjustAt = now;
                        lowStreak = 0;
                        RenderOptimizer.MarkAllDirty();
                        SceneCuller.InvalidateWorldCache();
                        if (Config.Verbose)
                            Log.Line("balance shift (" + eff + " avgFps=" + avgFps.ToString("F1", CultureInfo.InvariantCulture) +
                                     "): CpuShift=" + prevCpu + "->" + CpuShiftLevel + " GpuShift=" + prevGpu + "->" + GpuShiftLevel +
                                     " | " + WorkloadProbe.Summary());
                    }
                }
            }
            else if (avgFps >= recoverTarget)
            {
                highStreak++;
                lowStreak = 0;
                if (highStreak >= 6 && (now - lastAdjustAt) >= 8.0f)
                {
                    int prevCpu = CpuShiftLevel;
                    int prevGpu = GpuShiftLevel;
                    if (CpuShiftLevel > 0) CpuShiftLevel--;
                    else if (GpuShiftLevel > 0) GpuShiftLevel--;

                    if (CpuShiftLevel != prevCpu || GpuShiftLevel != prevGpu)
                    {
                        lastAdjustAt = now;
                        highStreak = 0;
                        RenderOptimizer.MarkAllDirty();
                        SceneCuller.InvalidateWorldCache();
                        if (Config.Verbose)
                            Log.Line("balance recover (avgFps=" + avgFps.ToString("F1", CultureInfo.InvariantCulture) +
                                     "): CpuShift=" + prevCpu + "->" + CpuShiftLevel + " GpuShift=" + prevGpu + "->" + GpuShiftLevel);
                    }
                }
            }
            else
            {
                lowStreak = 0;
                highStreak = 0;
            }
        }

        static BottleneckKind ResolveEffectiveBottleneck()
        {
            BottleneckKind b = WorkloadProbe.Bottleneck;
            if (b == BottleneckKind.CpuBound || b == BottleneckKind.GpuBound) return b;
            if (WorkloadProbe.GpuCounterAvailable && WorkloadProbe.GpuSampleReady)
            {
                if (WorkloadProbe.Gpu3dAdapterPct < 55f) return BottleneckKind.CpuBound;
                if (WorkloadProbe.Gpu3dAdapterPct > 75f) return BottleneckKind.GpuBound;
            }
            return (HardwareProfile.Gpu == GpuTier.LowIgpu || HardwareProfile.Pixels == PixelTier.HiDpi)
                ? BottleneckKind.GpuBound
                : BottleneckKind.CpuBound;
        }

        // ---- 算力双向置换策略查询 ----

        public static float GetPointLightPixelRadius()
        {
            if (!IsActiveMode) return 9999f;
            if (CpuShiftLevel >= 2) return 7f;
            if (CpuShiftLevel == 1) return 11f;
            return 18f;
        }

        public static float GetSmallShadowCut(bool shadowsOn)
        {
            if (!shadowsOn || !IsActiveMode) return 0f;
            if (CpuShiftLevel >= 2) return 5.5f;
            if (CpuShiftLevel == 1) return 3.0f;
            if (GpuShiftLevel >= 2) return 4.0f;
            return 0f;
        }

        public static int AdjustShadowDistance(int baseDist)
        {
            if (!IsActiveMode || baseDist <= 0 || Config.RawShadowDistance != "auto") return baseDist;
            if (CpuShiftLevel >= 2) return Math.Max(14, baseDist - 14);
            if (CpuShiftLevel == 1) return Math.Max(16, baseDist - 8);
            return baseDist;
        }

        public static int AdjustPixelLights(int baseLights)
        {
            if (!IsActiveMode || baseLights < 0 || Config.RawPixelLights != "auto") return baseLights;
            if (GpuShiftLevel >= 2) return 0;
            if (CpuShiftLevel >= 2 || GpuShiftLevel == 1) return Math.Min(baseLights, 1);
            return baseLights;
        }

        public static int AdjustTextureLimit(int baseLim)
        {
            if (!IsActiveMode || Config.RawTextureQuality != "auto") return baseLim;
            if (GpuShiftLevel >= 2 && HardwareProfile.Gpu == GpuTier.LowIgpu) return Math.Max(baseLim, 1);
            return baseLim;
        }

        public static string AdjustBloomMode(string baseMode)
        {
            if (!IsActiveMode || Config.RawBloomMode != "auto" || baseMode == "off" || baseMode == "vanilla") return baseMode;
            if (GpuShiftLevel >= 2) return "off";
            if (GpuShiftLevel == 1) return "cheap";
            return baseMode;
        }

        public static int AdjustHighlightDownsample(int baseDs)
        {
            if (!IsActiveMode || Config.RawHighlightMode != "auto") return baseDs;
            if (GpuShiftLevel >= 1) return Math.Max(baseDs, 4);
            return baseDs;
        }

        public static bool TryGetGpuMicroCull(out float rad, out float dist)
        {
            if (IsActiveMode && GpuShiftLevel == 1) { rad = 0.50f; dist = 28f; return true; }
            if (IsActiveMode && GpuShiftLevel >= 2) { rad = 0.72f; dist = 23f; return true; }
            rad = 0f;
            dist = 999f;
            return false;
        }

        public static int AdjustParticleCullDist(int baseDist)
        {
            if (!IsActiveMode) return baseDist;
            if (GpuShiftLevel >= 2) return Math.Max(18, baseDist - 16);
            if (GpuShiftLevel == 1) return Math.Max(22, baseDist - 10);
            return baseDist;
        }

        public static string StateSignature()
        {
            return (IsActiveMode ? "1" : "0") + "|" + CpuShiftLevel + "|" + GpuShiftLevel + "|" + (WantForceAniso ? "1" : "0");
        }

        // ---- 外部控制 / 测试钩子与完整还原 ----

        public static void ForceLevels(int cpu, int gpu)
        {
            ManualForced = true;
            CpuShiftLevel = Math.Max(0, Math.Min(2, cpu));
            GpuShiftLevel = Math.Max(0, Math.Min(2, gpu));
            lowStreak = 0;
            highStreak = 0;
            RenderOptimizer.MarkAllDirty();
            SceneCuller.InvalidateWorldCache();
        }

        public static void ResetManual()
        {
            ManualForced = false;
            CpuShiftLevel = 0;
            GpuShiftLevel = 0;
            lowStreak = 0;
            highStreak = 0;
            RenderOptimizer.MarkAllDirty();
            SceneCuller.InvalidateWorldCache();
        }

        public static void RestoreAll()
        {
            IsReady = false;
            CpuShiftLevel = 0;
            GpuShiftLevel = 0;
            ManualForced = false;
            lowStreak = 0;
            highStreak = 0;
            RenderOptimizer.MarkAllDirty();
            SceneCuller.InvalidateWorldCache();
        }

        public static string StatusReport()
        {
            string mode = Config.Effective != null ? Config.Effective.BalanceMode : "auto";
            string anisoStr = WantForceAniso ? "ForceEnable(GPU补偿)" : (WantDisableAniso ? "Disable(GPU降载)" : "原版/跟随");
            return "BalanceMode=" + mode +
                   " CpuShift=" + CpuShiftLevel + " GpuShift=" + GpuShiftLevel +
                   (ManualForced ? " [MANUAL]" : "") +
                   " | PointLightPixelR=" + GetPointLightPixelRadius().ToString("F0", CultureInfo.InvariantCulture) + "m" +
                   " SmallShCut=" + GetSmallShadowCut(Config.Effective.ShadowMode != "off").ToString("F1", CultureInfo.InvariantCulture) +
                   " Aniso=" + anisoStr +
                   " | " + WorkloadProbe.Summary();
        }
    }
}
