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
                "perf status               - 运行态总览（FPS/ms/预设/读条/裁剪/VAS）",
                "perf hw                   - 5 维硬件画像与 32 位 VAS 实时详情",
                "perf preset <名>          - 切换预设（auto/lossless/balanced/max_fps/low_spec/custom）",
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
                    LoadAccelerator.RestoreAll("repl restore");
                    SceneCuller.RestoreAll();
                    RenderOptimizer.RestoreAll();
                    FpsOverlay.Destroy();
                    return "restored all vanilla settings (re-applies on next reload/enable)";
                case "selftest":
                    return PerfSelfTest();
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
                          " AA=" + QualitySettings.antiAliasing +
                          " vSync=" + QualitySettings.vSyncCount +
                          " targetFPS=" + Application.targetFrameRate +
                          " maxDt=" + Time.maximumDeltaTime.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendLine("  RenderScene: waters=" + RenderOptimizer.ActiveWaterCount +
                          " ssao=" + RenderOptimizer.ActiveSsaoCount +
                          " terrains=" + RenderOptimizer.ActiveTerrainCount +
                          " depthFix=" + RenderOptimizer.DepthLeakClearedLastFrame +
                          " vasTrim=" + RenderOptimizer.VasPressureTrimActive);
            sb.AppendLine("  SceneCull  : lights=" + SceneCuller.CulledPointLights + "/" + SceneCuller.TotalPointLights +
                          " (staggered=" + SceneCuller.StaggeredLanterns + ")" +
                          " npcs=" + SceneCuller.CulledNpcs + "/" + SceneCuller.TotalTrackedNpcs);
            sb.AppendLine("  LoadBoost  : phase=" + LoadAccelerator.Phase +
                          " count=" + LoadAccelerator.TotalBoostedLoads +
                          " last=" + LoadAccelerator.LastLoadSummary);
            sb.AppendLine("  HUD        : visible=" + FpsOverlay.IsVisible +
                          " key=" + Config.HudKey +
                          (Config.KeyConflictNote.Length > 0 ? " [CONFLICT: " + Config.KeyConflictNote + "]" : " (无冲突)"));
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
            chk("Hotkey free of conflicts", Config.KeyConflictNote.Length == 0, Config.HudKey + (Config.KeyConflictNote.Length > 0 ? " " + Config.KeyConflictNote : " ok"));
            chk("PerfBoostDriver alive", GameObject.Find("PerfBoostDriver") != null, "gate=" + PerfDriver.IsGateEnabled);

            sb.AppendLine("perf selftest summary: " + pass + " pass, " + fail + " fail");
            return sb.ToString();
        }
    }
}
