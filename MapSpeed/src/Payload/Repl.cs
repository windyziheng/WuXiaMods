// Repl.cs - MapSpeed REPL 命令（speed ...）：两种互斥方式的动态调整与验证。
// 配置写入走 ConfigFile.Update/Remove（保留注释）+ 热重载，与 F9 管理器调整/重置等价。
using System;
using System.Globalization;
using System.Text;
using WuxiaMod;

namespace MapSpeed
{
    public static class Repl
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        public static string ModCommand(string[] p)
        {
            string cmd = p[0].ToLowerInvariant();
            if (cmd != "speed" && cmd != "mapspeed" && cmd != "ms") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "status": return Engine.Status();
                case "mode":
                    {
                        if (p.Length < 3) return "usage: speed mode <倍率|上下限>  (别名 multiplier/bounds)";
                        string m = Config.NormMode(p[2]);
                        if (m == null) return "unknown mode: " + p[2] + "  (倍率|上下限)";
                        Config.SetKey("mode", m);
                        int n = Engine.Apply();
                        return "mode=" + m + "，applied " + n + " changes";
                    }
                case "mult":
                    {
                        if (p.Length < 3) return "usage: speed mult <0.5|1.0|1.5|2.0|2.5|3.0>  (可带x后缀；仅 mode=倍率 时生效)";
                        float v;
                        if (!Config.TryParseMult(p[2], out v))
                            return "bad mult: " + p[2] + "  (只接受 0.5x/1.0x/1.5x/2.0x/2.5x/3.0x)";
                        Config.SetKey("mult", Config.MultText(v));
                        int n = Engine.Apply();
                        return "mult=" + Config.MultText(v) + "（mode=" + Config.Mode + "），applied " + n + " changes";
                    }
                case "min":
                    {
                        if (p.Length < 3) return "usage: speed min <1..15>  (步行速度；仅 mode=上下限 时生效)";
                        float v = Config.ParseFloat(p[2], float.NaN);
                        if (float.IsNaN(v)) return "bad min: " + p[2];
                        v = Config.ClampMin(v);
                        Config.SetKey("speed.min", v.ToString("0.##", CultureInfo.InvariantCulture));
                        int n = Engine.Apply();
                        return "speed.min=" + v.ToString("0.##") + "（范围 " + Config.MinFloor + ".." + Config.MinCeil +
                               "，mode=" + Config.Mode + "），applied " + n + " changes";
                    }
                case "max":
                    {
                        if (p.Length < 3) return "usage: speed max <5..30>  (冲刺封顶；仅 mode=上下限 时生效)";
                        float v = Config.ParseFloat(p[2], float.NaN);
                        if (float.IsNaN(v)) return "bad max: " + p[2];
                        v = Config.ClampMax(v);
                        Config.SetKey("speed.max", v.ToString("0.##", CultureInfo.InvariantCulture));
                        int n = Engine.Apply();
                        return "speed.max=" + v.ToString("0.##") + "（范围 " + Config.MaxFloor + ".." + Config.MaxCeil +
                               "，mode=" + Config.Mode + "），applied " + n + " changes";
                    }
                case "reset":
                    {
                        string what = p.Length > 2 ? p[2].ToLowerInvariant() : "all";
                        if (what == "all")
                        {
                            int removed = 0;
                            foreach (string k in new string[] { "mode", "mult", "speed.min", "speed.max" })
                                if (Config.RemoveKey(k)) removed++;
                            Engine.Apply();
                            return "reset all: removed " + removed + " keys（全部回默认=原版）";
                        }
                        string key;
                        switch (what)
                        {
                            case "mode": key = "mode"; break;
                            case "mult": key = "mult"; break;
                            case "min": key = "speed.min"; break;
                            case "max": key = "speed.max"; break;
                            default: return "usage: speed reset [mode|mult|min|max|all]";
                        }
                        bool ok = Config.RemoveKey(key);
                        Engine.Apply();
                        return ok ? "reset " + key + "（回默认）" : "no such override: " + key;
                    }
                case "reload":
                    Config.Load();
                    return "config reloaded, applied " + Engine.Apply() + " changes";
                case "restore":
                    {
                        int n = Engine.Restore();
                        return "restored " + n + "（原版参数；启用中驱动器会重新应用）";
                    }
                case "selftest": return SelfTest();
                default: return "unknown speed subcommand: " + sub + "  (try: speed status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- MapSpeed 步行移速调节（大地图/城镇；倍率 或 上下限 二选一） --",
                "speed status           - 配置/门控/轻功/当前与目标速度参数",
                "speed mode <倍率|上下限> - 切换调整方式（互斥）",
                "speed mult <0.5..3.0>  - 倍率（0.5x/1.0x/1.5x/2.0x/2.5x/3.0x，mode=倍率 时生效）",
                "speed min <1..15>      - 最低移速·步行（mode=上下限 时生效）",
                "speed max <5..30>      - 最高移速·冲刺封顶（mode=上下限 时生效）",
                "speed reset [mode|mult|min|max|all] - 重置（删键回默认=原版）",
                "speed reload           - 重读 config.txt 并应用",
                "speed restore          - 立即写回原版参数（启用中驱动器会重新应用）",
                "speed selftest         - 自检",
            });
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("speed selftest " + DateTime.Now.ToString("HH:mm:ss"));

            Check(sb, ref pass, ref warn, ref fail, "PlayerController/PlayerStatus 反射解析", Engine.Resolve(),
                  Engine.ResolveNote, false);

            string detail;
            bool rt = Engine.FieldRoundTrip(out detail);
            Check(sb, ref pass, ref warn, ref fail, "m_fBaseSpeed 可写往返", rt, detail, !Engine.PcPresent);

            // 原版公式逐点复刻（含转世神童 q=120 与 q≤40 死区）
            bool formulaOk =
                Math.Abs(Engine.VanillaAdd(0)) < 1e-4 &&
                Math.Abs(Engine.VanillaAdd(40)) < 1e-4 &&
                Math.Abs(Engine.VanillaAdd(41) - 1f / 80f) < 1e-4 &&
                Math.Abs(Engine.VanillaAdd(100) - 0.75f) < 1e-4 &&
                Math.Abs(Engine.VanillaAdd(120) - 1f) < 1e-4 &&
                Math.Abs(Engine.VanillaAdd(121)) < 1e-4;
            Check(sb, ref pass, ref warn, ref fail, "原版加成公式 (40,120] 窗口", formulaOk,
                  "q=0/40→0, 41→1/80, 100→0.75, 120→1, 121→0", false);

            // 默认配置恒等：目标==原版（不改游戏数据）
            bool identity = true;
            foreach (int q in new int[] { 0, 40, 60, 100, 120 })
            {
                float tb, ta;
                Engine.TargetsFor(Config.ModeMult, Config.DefaultMult, Config.DefaultMin, Config.DefaultMax, q, out tb, out ta);
                if (Math.Abs(tb - 5f) > 1e-4 || Math.Abs(ta - Engine.VanillaAdd(q)) > 1e-4) identity = false;
                Engine.TargetsFor(Config.ModeBounds, Config.DefaultMult, Config.DefaultMin, Config.DefaultMax, q, out tb, out ta);
                if (Math.Abs(tb - 5f) > 1e-4 || Math.Abs(ta - Engine.VanillaAdd(q)) > 1e-4) identity = false;
            }
            Check(sb, ref pass, ref warn, ref fail, "默认配置恒等（两模式=原版）", identity,
                  "mult=1.0x / min=5 max=10 对 q∈{0,40,60,100,120}", false);

            // 上下限模式：步行与满冲刺恒在 [min,max] 内（min≤max 时）
            bool rangeOk = true;
            foreach (float mn in new float[] { 1f, 5f, 15f })
                foreach (float mx in new float[] { 5f, 10f, 30f })
                {
                    if (mx < mn) continue;
                    foreach (int q in new int[] { 0, 40, 60, 100, 120 })
                    {
                        float tb, ta;
                        Engine.TargetsFor(Config.ModeBounds, 1f, mn, mx, q, out tb, out ta);
                        float dash = tb * (1f + ta);
                        if (tb < mn - 1e-3 || tb > mx + 1e-3 || dash < mn - 1e-3 || dash > mx + 1e-3) rangeOk = false;
                    }
                }
            Check(sb, ref pass, ref warn, ref fail, "上下限模式速度恒在 [min,max]", rangeOk,
                  "min∈{1,5,15} × max∈{5,10,30} × q∈{0,40,60,100,120}", false);

            // 配置归一契约
            bool normOk =
                Config.NormMode("multiplier") == Config.ModeMult &&
                Config.NormMode("bounds") == Config.ModeBounds &&
                Config.NormMode("乱写") == null &&
                Math.Abs(Config.ParseMult("2.5x") - 2.5f) < 1e-4 &&
                Math.Abs(Config.ParseMult("2.5") - 2.5f) < 1e-4 &&
                Math.Abs(Config.ParseMult("9x") - Config.DefaultMult) < 1e-4 &&
                Math.Abs(Config.ClampMin(0f) - 1f) < 1e-4 &&
                Math.Abs(Config.ClampMin(99f) - 15f) < 1e-4 &&
                Math.Abs(Config.ClampMax(1f) - 5f) < 1e-4 &&
                Math.Abs(Config.ClampMax(99f) - 30f) < 1e-4;
            Check(sb, ref pass, ref warn, ref fail, "配置归一（模式别名/倍率枚举/边界钳制）", normOk, "纯函数契约", false);

            sb.AppendLine("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int warn, ref int fail,
                          string name, bool ok, string detail, bool warnOnly)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else if (warnOnly) { warn++; sb.AppendLine("[WARN] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }
    }
}