// Repl.cs - PerfBoost 诊断与调优命令集（通过 Mods\PerfBoost\tools\Send-Cmd.ps1 发送）。
using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace PerfBoost
{
    public static class Repl
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "perf status               - 运行态总览（FPS/ms/预设/负载平衡/裁剪/VAS）",
                "perf hw                   - 5 维硬件画像与 32 位 VAS 实时详情",
                "perf preset <名>          - 切换预设（auto/lossless/balanced/max_fps/low_spec/custom）",
                "perf balance [cmd]        - CPU/GPU 双向平衡 (status|auto|monitor|off|force_cpu N|force_gpu N|reset)",
                "perf set <key> <val>      - 修改单项配置并即时生效",
                "perf hud [on|off|toggle]  - 开关性能监控角标",
                "perf restore              - 临时强制还原原版参数（排查对比用）",
                "perf selftest             - 自检硬件探针/配置/热键冲突/核心模块"
            });
        }

        public static string ModCommand(string[] p)
        {
            if (p.Length == 0 || !p[0].Equals("perf", StringComparison.OrdinalIgnoreCase)) return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "status": return Status();
                case "hw": return HardwareProfile.FullReport(Config.Effective.StorageMode);
                case "preset":
                    if (p.Length < 3) return "usage: perf preset <auto|lossless|balanced|max_fps|low_spec|custom>";
                    string norm = Config.NormPreset(p[2]);
                    string disp = Config.PresetDisplayName(norm);
                    Config.SetAndSave("preset", disp);
                    RenderOptimizer.MarkAllDirty();
                    return "preset -> " + disp + " (" + Config.Summary() + ")";
                case "set":
                    if (p.Length < 4) return "usage: perf set <key> <value>";
                    Config.SetAndSave(p[2], p[3]);
                    RenderOptimizer.MarkAllDirty();
                    return "set " + p[2] + "=" + p[3] + " -> " + Config.Summary();
                case "hud":
                    bool next = !Config.ShowHud;
                    if (p.Length >= 3)
                    {
                        string v = p[2].ToLowerInvariant();
                        if (v == "on" || v == "1" || v == "true") next = true;
                        else if (v == "off" || v == "0" || v == "false") next = false;
                    }
                    Config.SetAndSave("show_hud", next ? "1" : "0");
                    return "hud -> " + (next ? "ON" : "OFF");
                case "restore":
                    AdaptiveBalancer.RestoreAll();
                    WorkloadProbe.Stop();
                    LoadAccelerator.RestoreAll("repl restore");
                    SceneCuller.ShutdownWorker();
                    SceneCuller.RestoreAll();
                    RenderOptimizer.RestoreAll();
                    FpsOverlay.Destroy();
                    return "restored all vanilla settings (re-applies on next reload/enable)";
                case "balance":
                    return HandleBalance(p);
                case "selftest":
                    return PerfSelfTest();
                case "diag":
                    return PerfDiag();
                case "census":
                    return PerfProbe.Census();
                case "ab":
                    return PerfProbe.Ab(p.Length > 2 ? p[2] : "reset");
                case "audit":
                    return PerfProbe.AuditSubScenes(p.Length > 2 ? p[2] : "");
                case "enter":
                    return PerfProbe.EnterPortal(p.Length > 2 ? p[2] : "0");
                case "exit":
                    return PerfProbe.ExitPortal(p.Length > 2 ? p[2] : "0");
                default:
                    return "unknown perf subcommand: " + sub + "\n" + ModHelp();
            }
        }

        static string Status()
        {
            HardwareProfile.PollMemory(true);
            StringBuilder sb = new StringBuilder();
            string sc = "";
            try { sc = Application.loadedLevelName ?? ""; } catch { }
            sb.AppendLine("PerfBoost status (gate=" + PerfDriver.IsGateEnabled + ", scene=" + sc + ")");
            sb.AppendLine("  FPS/ms     : " + FpsOverlay.CurrentFps.ToString("F1", CultureInfo.InvariantCulture) + " FPS (" +
                          FpsOverlay.CurrentMs.ToString("F1", CultureInfo.InvariantCulture) + " ms/f)");
            sb.AppendLine("  Hardware   : " + HardwareProfile.ShortSummary());
            sb.AppendLine("  Effective  : " + Config.Summary());
            sb.AppendLine("  QualityNow : shadowCascades=" + QualitySettings.shadowCascades +
                          " shadowDist=" + QualitySettings.shadowDistance.ToString("F0", CultureInfo.InvariantCulture) +
                          " pixelLights=" + QualitySettings.pixelLightCount +
                          " blend=" + QualitySettings.blendWeights +
                          " lod=" + QualitySettings.lodBias.ToString("F1", CultureInfo.InvariantCulture) +
                          " texLim=" + QualitySettings.masterTextureLimit +
                          " aniso=" + QualitySettings.anisotropicFiltering +
                          " AA=" + QualitySettings.antiAliasing +
                          " vSync=" + QualitySettings.vSyncCount +
                          " targetFPS=" + Application.targetFrameRate +
                          " maxDt=" + Time.maximumDeltaTime.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendLine("  Workload   : " + AdaptiveBalancer.StatusReport());
            sb.AppendLine("  RenderScene: waters=" + RenderOptimizer.ActiveWaterCount +
                          " waterOff=" + RenderOptimizer.FrustumCulledWaters +
                          " ssao=" + RenderOptimizer.ActiveSsaoCount +
                          " terrains=" + RenderOptimizer.ActiveTerrainCount +
                          " depthFix=" + RenderOptimizer.DepthLeakClearedLastFrame +
                          " skyIso=" + RenderOptimizer.SkyLayerIsolated +
                          " hlIdle=" + RenderOptimizer.HighlightIdleCulledLastFrame +
                          " vasTrim=" + RenderOptimizer.VasPressureTrimActive);
            sb.AppendLine("  SceneCull  : lights=" + SceneCuller.CulledPointLights + "/" + SceneCuller.TotalPointLights +
                          " (vLights=" + SceneCuller.VertexOffloadedLights + ", staggered=" + SceneCuller.StaggeredLanterns + ")" +
                          " npcs=" + SceneCuller.CulledNpcs + "/" + SceneCuller.TotalTrackedNpcs +
                          " indoor=" + SceneCuller.CulledIndoorRenderers + "/" + SceneCuller.TotalIndoorRenderers +
                          " worldRen=" + SceneCuller.CulledWorldRenderers + "/" + SceneCuller.TotalWorldRenderers +
                          " smallSh=" + SceneCuller.CulledSmallShadows +
                          " bgJobs=" + SceneCuller.BgCullJobsCompleted +
                          " anims=" + SceneCuller.CulledWorldAnims +
                          " ropes=" + SceneCuller.CulledRopeBodies +
                          " particles=" + SceneCuller.CulledParticles + "/" + SceneCuller.TotalParticles);
            sb.AppendLine("  LoadBoost  : phase=" + LoadAccelerator.Phase +
                          " count=" + LoadAccelerator.TotalBoostedLoads +
                          " last=" + LoadAccelerator.LastLoadSummary);
            sb.AppendLine("  HUD        : visible=" + FpsOverlay.IsVisible +
                          " key=" + HotkeyClient.GetDisplay("perfboost.hud") + " (统一热键管理)");
            return sb.ToString();
        }

        static string PerfSelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, fail = 0;
            Action<string, bool, string> chk = delegate(string name, bool ok, string detail)
            {
                if (ok) pass++; else fail++;
                sb.AppendLine((ok ? "[PASS] " : "[FAIL] ") + name + "  (" + detail + ")");
            };

            chk("HardwareProfile detected", HardwareProfile.Detected && HardwareProfile.ProcessorCount > 0, HardwareProfile.ShortSummary());
            chk("32-bit VAS readable", HardwareProfile.TotalVasMB >= 1024, HardwareProfile.UsedVasMB + "/" + HardwareProfile.TotalVasMB + " MB");
            chk("Config loaded & effective", Config.Effective != null, Config.Summary());
            chk("Hotkey bound or cleanly unbound", HotkeyClient.GetSpec("perfboost.hud").Length > 0, HotkeyClient.GetDisplay("perfboost.hud"));
            chk("PerfBoostDriver alive", GameObject.Find("PerfBoostDriver") != null, "gate=" + PerfDriver.IsGateEnabled);
            chk("WorkloadProbe active", WorkloadProbe.IsActive, WorkloadProbe.Summary());
            chk("AdaptiveBalancer ready", AdaptiveBalancer.IsReady, AdaptiveBalancer.StatusReport());
            string curSc = "";
            try { curSc = Application.loadedLevelName ?? ""; } catch { }
            if (curSc == "M0013")
            {
                chk("M0013 SkyLayer isolated", Config.Effective.CameraCull == "vanilla" || RenderOptimizer.SkyLayerIsolated,
                    "skyIso=" + RenderOptimizer.SkyLayerIsolated);
                chk("M0013 Indoor rooms indexed", SceneCuller.TotalIndoorRenderers > 0,
                    "culled=" + SceneCuller.CulledIndoorRenderers + "/" + SceneCuller.TotalIndoorRenderers);
                chk("M0013 World spatial culler active", SceneCuller.TotalWorldRenderers > 0 && SceneCuller.CulledWorldRenderers > 0,
                    "worldRen=" + SceneCuller.CulledWorldRenderers + "/" + SceneCuller.TotalWorldRenderers);
                int beforeBypass = SceneCuller.CulledWorldRenderers;
                SceneCuller.SetCaptureBypass(true);
                int duringBypass = SceneCuller.CulledWorldRenderers;
                SceneCuller.SetCaptureBypass(false);
                chk("M0013 SetCaptureBypass round-trip", beforeBypass > 0 && duringBypass == 0,
                    "before=" + beforeBypass + " bypass=" + duringBypass);
                int uiDc = SceneCuller.CountIndexedUiDrawCalls();
                chk("M0013 Zero UIDrawCall renderers indexed", uiDc == 0, "uiDrawCalls=" + uiDc);
                int overlaps = SceneCuller.CountIndoorWorldOverlaps();
                chk("M0013 Zero indoor/world component overlap", overlaps == 0,
                    "overlap=" + overlaps + " dedup=" + SceneCuller.DuplicateIndoorSkipped + " pass2=" + SceneCuller.Pass2RecoveredRenderers);
                chk("M0013 BgCuller worker alive", SceneCuller.IsBgWorkerAlive, "bgJobs=" + SceneCuller.BgCullJobsCompleted);
                chk("M0013 PointLight ForceVertex active", !AdaptiveBalancer.IsActiveMode || SceneCuller.TotalPointLights == 0 || SceneCuller.VertexOffloadedLights > 0,
                    "vLights=" + SceneCuller.VertexOffloadedLights + "/" + SceneCuller.TotalPointLights);
            }

            sb.AppendLine("perf selftest summary: " + pass + " pass, " + fail + " fail");
            return sb.ToString();
        }

        static string HandleBalance(string[] p)
        {
            string arg = p.Length > 2 ? p[2].Trim().ToLowerInvariant() : "status";
            if (arg == "status") return AdaptiveBalancer.StatusReport();
            if (arg == "auto" || arg == "monitor" || arg == "off")
            {
                string norm = Config.NormBalanceMode(arg);
                string disp = Config.BalanceModeDisplayName(norm);
                Config.SetAndSave("balance_mode", disp);
                AdaptiveBalancer.ResetManual();
                RenderOptimizer.MarkAllDirty();
                SceneCuller.InvalidateWorldCache();
                return "balance -> " + disp + " | " + AdaptiveBalancer.StatusReport();
            }
            if (arg == "force_cpu" || arg == "force_gpu")
            {
                int lvl = 1;
                if (p.Length > 3)
                {
                    int parsed;
                    if (int.TryParse(p[3], out parsed)) lvl = parsed;
                }
                if (arg == "force_cpu") AdaptiveBalancer.ForceLevels(lvl, 0);
                else AdaptiveBalancer.ForceLevels(0, lvl);
                return "balance forced -> " + AdaptiveBalancer.StatusReport();
            }
            if (arg == "reset")
            {
                AdaptiveBalancer.ResetManual();
                return "balance reset -> " + AdaptiveBalancer.StatusReport();
            }
            return "usage: perf balance [status|auto|monitor|off|force_cpu <0..2>|force_gpu <0..2>|reset]";
        }

        static string PerfDiag()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== PerfBoost M0013 Deep Diag ===");
            Type tGg = Util.Find("GameGlobal") ?? Util.Find("Heluo.Wulin.GameGlobal");
            if (tGg != null)
            {
                System.Reflection.FieldInfo fM = Util.FindField(tGg, "m_bMovie");
                System.Reflection.FieldInfo fH = Util.FindField(tGg, "m_bHouseInside");
                sb.AppendLine("GameGlobal: movie=" + (fM != null ? fM.GetValue(null) : "null") + " houseInside=" + (fH != null ? fH.GetValue(null) : "null"));
            }
            Type tSky = Util.Find("TOD_Sky");
            if (tSky != null)
            {
                Component c = UnityEngine.Object.FindObjectOfType(tSky) as Component;
                if (c != null)
                    sb.AppendLine("TOD_Sky: go=" + c.gameObject.name + " layer=" + c.gameObject.layer + " (" + LayerMask.LayerToName(c.gameObject.layer) + ") childTr=" + c.GetComponentsInChildren<Transform>(true).Length);
            }
            Camera mc = Camera.main;
            if (mc != null)
            {
                sb.AppendLine("MainCam: name=" + mc.name + " mask=" + mc.cullingMask + " path=" + mc.actualRenderingPath + " hdr=" + mc.hdr + " far=" + mc.farClipPlane);
                float[] lc = mc.layerCullDistances;
                if (lc != null)
                {
                    StringBuilder ls = new StringBuilder();
                    for (int i = 0; i < lc.Length; i++) if (lc[i] > 0f) ls.Append(i).Append(':').Append(lc[i].ToString("F0")).Append(' ');
                    sb.AppendLine("MainCam.layerCullDistances: " + ls.ToString());
                }
                MonoBehaviour[] mbs = mc.GetComponents<MonoBehaviour>();
                for (int i = 0; i < mbs.Length; i++)
                    if (mbs[i] != null) sb.AppendLine("  CamComp[" + i + "]: " + mbs[i].GetType().FullName + " enabled=" + mbs[i].enabled);
            }
            for (int i = 0; i < 32; i++)
            {
                string ln = LayerMask.LayerToName(i);
                if (!string.IsNullOrEmpty(ln)) sb.AppendLine("  Layer[" + i + "]=" + ln);
            }
            Renderer[] allRen = UnityEngine.Object.FindObjectsOfType<Renderer>();
            int activeRen = 0;
            int[] renByLayer = new int[32];
            for (int i = 0; i < allRen.Length; i++)
            {
                if (allRen[i] != null && allRen[i].enabled && allRen[i].gameObject.activeInHierarchy)
                {
                    activeRen++;
                    renByLayer[allRen[i].gameObject.layer]++;
                }
            }
            StringBuilder rl = new StringBuilder();
            for (int i = 0; i < 32; i++) if (renByLayer[i] > 0) rl.Append(i).Append(':').Append(renByLayer[i]).Append(' ');
            sb.AppendLine("ActiveRenderers=" + activeRen + "/" + allRen.Length + " byLayer=[" + rl.ToString() + "]");

            Type tHo = Util.Find("HighlightableObject");
            if (tHo != null)
            {
                UnityEngine.Object[] hs = UnityEngine.Object.FindObjectsOfType(tHo);
                System.Reflection.FieldInfo fO = Util.FindField(tHo, "once");
                System.Reflection.FieldInfo fF = Util.FindField(tHo, "flashing");
                System.Reflection.FieldInfo fC = Util.FindField(tHo, "constantly");
                System.Reflection.FieldInfo fT = Util.FindField(tHo, "transitionActive");
                int lit = 0;
                StringBuilder litNames = new StringBuilder();
                for (int i = 0; i < hs.Length; i++)
                {
                    Behaviour b = hs[i] as Behaviour;
                    if (b == null || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                    bool o = fO != null && (bool)fO.GetValue(b);
                    bool f = fF != null && (bool)fF.GetValue(b);
                    bool c = fC != null && (bool)fC.GetValue(b);
                    bool t = fT != null && (bool)fT.GetValue(b);
                    if (o || f || c || t) { lit++; if (lit <= 10) litNames.Append(b.gameObject.name).Append("(O=").Append(o).Append(",F=").Append(f).Append(",C=").Append(c).Append(",T=").Append(t).Append(") "); }
                }
                sb.AppendLine("Highlightables: total=" + hs.Length + " lit=" + lit + " -> " + litNames.ToString());
            }
            return sb.ToString();
        }
    }
}
