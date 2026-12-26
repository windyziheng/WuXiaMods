// PerfDriver.cs - 常驻驱动器（自读 manager.txt 门控，停用当帧 100% 精确还原全部原版渲染/灯光/NPC/加载参数）。
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public class PerfDriver : MonoBehaviour
    {
        float nextGateCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static bool IsGateEnabled { get; private set; }

        public static void Ensure()
        {
            if (GameObject.Find("PerfBoostDriver") != null) return;
            GameObject go = new GameObject("PerfBoostDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PerfDriver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = (modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true) && Config.Enabled;
            }
            catch { gateEnabled = Config.Enabled; }
            IsGateEnabled = gateEnabled;
            if (gateEnabled)
            {
                WorkloadProbe.EnsureStarted();
                ModBus.RegisterCaptureBypass("PerfBoost", SceneCuller.SetCaptureBypass);
            }
        }

        void Update()
        {
            FpsOverlay.SampleFrame();

            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    gateEnabled = ManagerState.IsEnabled(modsDir, Mod.Name) && Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }
                catch
                {
                    gateEnabled = Config.Enabled;
                    IsGateEnabled = gateEnabled;
                }

                if (gateEnabled && !wasEnabled)
                {
                    Log.Line("gate: ENABLED - applying PerfBoost (" + Config.Summary() + ")");
                    WorkloadProbe.EnsureStarted();
                    ModBus.RegisterCaptureBypass("PerfBoost", SceneCuller.SetCaptureBypass);
                    LoadAccelerator.BumpGeneration();
                    RenderOptimizer.MarkAllDirty();
                }
                else if (!gateEnabled && wasEnabled)
                {
                    Log.Line("gate: DISABLED - restoring all vanilla rendering/culling/loading states");
                    ModBus.UnregisterCaptureBypass("PerfBoost");
                    ModBus.ClearHudReserve("PerfBoost.Fps");
                    AdaptiveBalancer.RestoreAll();
                    WorkloadProbe.Stop();
                    LoadAccelerator.RestoreAll("mod disabled");
                    SceneCuller.ShutdownWorker();
                    SceneCuller.RestoreAll();
                    RenderOptimizer.RestoreAll();
                    FpsOverlay.Destroy();
                }
                wasEnabled = gateEnabled;
            }

            if (!gateEnabled) return;

            try { WorkloadProbe.SampleMainThread(); }
            catch (Exception e) { Errors.Record("perf.probe", e); }

            try { LoadAccelerator.Tick(true); }
            catch (Exception e) { Errors.Record("perf.load", e); Log.Line("load tick " + e.GetType().Name + ": " + e.Message); }

            try { AdaptiveBalancer.Tick(true); }
            catch (Exception e) { Errors.Record("perf.balance", e); Log.Line("balance tick " + e.GetType().Name + ": " + e.Message); }

            try { RenderOptimizer.Tick(true); }
            catch (Exception e) { Errors.Record("perf.render", e); Log.Line("render tick " + e.GetType().Name + ": " + e.Message); }

            try { SceneCuller.Tick(true); }
            catch (Exception e) { Errors.Record("perf.cull", e); Log.Line("cull tick " + e.GetType().Name + ": " + e.Message); }

            try { PollHudHotkey(); }
            catch (Exception e) { Errors.Record("perf.key", e); }

            try { FpsOverlay.Tick(Config.ShowHud && !LoadAccelerator.IsActive); }
            catch (Exception e) { Errors.Record("perf.hud", e); Log.Line("hud tick " + e.GetType().Name + ": " + e.Message); }
        }

        void OnDestroy()
        {
            ModBus.UnregisterCaptureBypass("PerfBoost");
            ModBus.ClearHudReserve("PerfBoost.Fps");
            WorkloadProbe.Stop();
            SceneCuller.ShutdownWorker();
        }

        void OnApplicationQuit()
        {
            WorkloadProbe.Stop();
            SceneCuller.ShutdownWorker();
        }

        void LateUpdate()
        {
            if (!gateEnabled) return;
            try { RenderOptimizer.LateTick(true); }
            catch (Exception e) { Errors.Record("perf.late", e); }
        }

        static void PollHudHotkey()
        {
            if (!HotkeyClient.IsDown("perfboost.hud")) return;
            // F9 / F11 / 百科 / 全屏地图等模态面板开启时不响应，避免干扰配置界面
            if (ModBus.IsAnyOverlayOpen(null)) return;

            bool next = !Config.ShowHud;
            Config.SetAndSave("show_hud", next ? "1" : "0");
            if (Config.Verbose) Log.Line("hud toggled by " + HotkeyClient.GetSpec("perfboost.hud") + " -> " + (next ? "ON" : "OFF"));
        }
    }
}
