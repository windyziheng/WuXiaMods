// TestConfig.cs - MapSpeed 离线契约测试（无需游戏/Mono）。
// 由 tools\Test-Config.ps1 在中性临时目录编译运行：验证默认配置生成（=原版）、
// 边界钳制、模式/倍率归一、max<min 归一、注释保留、删键重置、
// Engine 纯函数公式（原版窗口/两模式目标/默认恒等/区间不变量）、
// 以及真实 config.schema.txt 的 F9 契约（类型/范围/步进/Normalize）。
// args[0] = 真实 Mod 目录（只读取 config.schema.txt）。exit 0 = all pass。
using System;
using System.Collections.Generic;
using System.IO;
using WuxiaMod;
using MapSpeed;

static class TestConfig
{
    static int pass = 0, fail = 0;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + "  (" + detail + ")");
        if (ok) pass++; else fail++;
    }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-4; }

    static int Main(string[] args)
    {
        // Mod.Init 以 exe 目录的父目录为 Mod 根（中性临时目录，不碰真实配置）
        Mod.Init(Path.Combine(Path.GetTempPath(), "mstest-fallback"));
        Console.WriteLine("Mod.Root=" + Mod.Root);
        string cfg = Path.Combine(Mod.Root, "config.txt");
        if (File.Exists(cfg)) File.Delete(cfg);

        // ── 默认配置 = 原版 ──
        Config.Load();
        Check("default file created", File.Exists(cfg), cfg);
        Check("defaults = vanilla", Config.Mode == Config.ModeMult && Near(Config.Mult, 1f) &&
              Near(Config.Min, 5f) && Near(Config.Max, 10f),
              "mode=" + Config.Mode + " mult=" + Config.Mult + " min=" + Config.Min + " max=" + Config.Max);

        // ── 边界钳制 ──
        Check("ClampMin low", Near(Config.ClampMin(0f), 1f), "" + Config.ClampMin(0f));
        Check("ClampMin high", Near(Config.ClampMin(99f), 15f), "" + Config.ClampMin(99f));
        Check("ClampMax low", Near(Config.ClampMax(1f), 5f), "" + Config.ClampMax(1f));
        Check("ClampMax high", Near(Config.ClampMax(99f), 30f), "" + Config.ClampMax(99f));

        // ── 模式/倍率归一 ──
        Check("NormMode english", Config.NormMode("multiplier") == Config.ModeMult &&
              Config.NormMode("bounds") == Config.ModeBounds, "aliases");
        Check("NormMode unknown", Config.NormMode("乱写") == null, "null");
        float mv;
        Check("TryParseMult 2.5x", Config.TryParseMult("2.5x", out mv) && Near(mv, 2.5f), "" + mv);
        Check("TryParseMult 2.5", Config.TryParseMult("2.5", out mv) && Near(mv, 2.5f), "" + mv);
        Check("TryParseMult 9x reject", !Config.TryParseMult("9x", out mv), "not an option");
        Check("ParseMult fallback", Near(Config.ParseMult("9x"), 1f), "default 1.0x");

        // ── 写配置往返 ──
        Config.SetKey("mode", "上下限");
        Config.SetKey("speed.min", "8");
        Config.SetKey("speed.max", "20");
        Check("set roundtrip", Config.Mode == Config.ModeBounds && Near(Config.Min, 8f) && Near(Config.Max, 20f),
              "mode=" + Config.Mode + " min=" + Config.Min + " max=" + Config.Max);

        // ── max<min 归一 ──
        Config.SetKey("speed.min", "15");
        Config.SetKey("speed.max", "5");
        Check("max<min -> max:=min", Near(Config.Max, 15f) && Near(Config.Min, 15f),
              "min=" + Config.Min + " max=" + Config.Max);

        Check("comments preserved", File.ReadAllText(cfg).Contains("# MapSpeed"), "header intact");

        // ── 删键重置 ──
        Check("RemoveKey existing", Config.RemoveKey("speed.min") && Near(Config.Min, 5f), "min back to 5");
        Check("RemoveKey missing", !Config.RemoveKey("mult"), "no override yet");
        Config.SetKey("log", "0");
        Check("log key parsed", !Config.Verbose, "verbose=" + Config.Verbose);

        // ── Engine 纯函数：原版公式窗口（含转世神童 q=120） ──
        Check("VanillaAdd window", Near(Engine.VanillaAdd(0), 0f) && Near(Engine.VanillaAdd(40), 0f) &&
              Near(Engine.VanillaAdd(41), 1f / 80f) && Near(Engine.VanillaAdd(100), 0.75f) &&
              Near(Engine.VanillaAdd(120), 1f) && Near(Engine.VanillaAdd(121), 0f),
              "q=0/40→0, 41→1/80, 100→0.75, 120→1, 121→0");

        // 倍率模式：整条曲线 ×mult
        float tb, ta;
        Engine.TargetsFor(Config.ModeMult, 2f, 5f, 10f, 100, out tb, out ta);
        Check("mult 2x q100", Near(tb, 10f) && Near(ta, 0.75f) && Near(tb * (1 + ta), 17.5f),
              "walk=10 dash=17.5");
        Engine.TargetsFor(Config.ModeMult, 0.5f, 5f, 10f, 120, out tb, out ta);
        Check("mult 0.5x q120", Near(tb, 2.5f) && Near(tb * (1 + ta), 5f), "walk=2.5 dash=5");

        // 上下限模式：步行=min，冲刺(q)=min+(max-min)×vanillaAdd(q)
        Engine.TargetsFor(Config.ModeBounds, 1f, 8f, 20f, 100, out tb, out ta);
        Check("bounds 8/20 q100", Near(tb, 8f) && Near(tb * (1 + ta), 17f), "walk=8 dash=17");
        Engine.TargetsFor(Config.ModeBounds, 1f, 8f, 20f, 120, out tb, out ta);
        Check("bounds 8/20 q120", Near(tb * (1 + ta), 20f), "dash=20=max");
        Engine.TargetsFor(Config.ModeBounds, 1f, 8f, 20f, 40, out tb, out ta);
        Check("bounds 8/20 q40", Near(tb * (1 + ta), 8f), "dash=8=min");

        // 默认恒等（两模式，各轻功点）
        bool identity = true;
        foreach (int q in new int[] { 0, 40, 60, 100, 120 })
        {
            Engine.TargetsFor(Config.ModeMult, 1f, 5f, 10f, q, out tb, out ta);
            if (!Near(tb, 5f) || !Near(ta, Engine.VanillaAdd(q))) identity = false;
            Engine.TargetsFor(Config.ModeBounds, 1f, 5f, 10f, q, out tb, out ta);
            if (!Near(tb, 5f) || !Near(ta, Engine.VanillaAdd(q))) identity = false;
        }
        Check("defaults identity (both modes)", identity, "q∈{0,40,60,100,120}");

        // 区间不变量：步行与满冲刺恒在 [min,max]
        bool rangeOk = true;
        foreach (float mn in new float[] { 1f, 5f, 15f })
            foreach (float mx in new float[] { 5f, 10f, 30f })
            {
                if (mx < mn) continue;
                foreach (int q in new int[] { 0, 40, 60, 100, 120 })
                {
                    Engine.TargetsFor(Config.ModeBounds, 1f, mn, mx, q, out tb, out ta);
                    float dash = tb * (1 + ta);
                    if (tb < mn - 1e-3 || tb > mx + 1e-3 || dash < mn - 1e-3 || dash > mx + 1e-3) rangeOk = false;
                }
            }
        Check("bounds range invariant", rangeOk, "min×max×q grid");

        // ── 真实 config.schema.txt 的 F9 契约（只读） ──
        if (args.Length > 0)
        {
            List<ConfigField> schema = ConfigSchema.Read(args[0]);
            Check("schema 5 fields", schema.Count == 5, "count=" + schema.Count);
            ConfigField fm = ConfigSchema.Find(schema, "mode");
            ConfigField fmult = ConfigSchema.Find(schema, "mult");
            ConfigField fmin = ConfigSchema.Find(schema, "speed.min");
            ConfigField fmax = ConfigSchema.Find(schema, "speed.max");
            Check("mode enum", fm != null && fm.Type == "enum" && fm.Options.Length == 2 &&
                  fm.Default == "倍率", "倍率,上下限");
            Check("mult enum 6 options", fmult != null && fmult.Type == "enum" &&
                  fmult.Options.Length == 6 && fmult.Default == "1.0x", "0.5x..3.0x");
            Check("min float range", fmin != null && fmin.Type == "float" && fmin.HasRange &&
                  Near(fmin.Min, 1f) && Near(fmin.Max, 15f) && Near(fmin.Step, 1f) && fmin.Default == "5", "1..15 step1");
            Check("max float range", fmax != null && fmax.Type == "float" && fmax.HasRange &&
                  Near(fmax.Min, 5f) && Near(fmax.Max, 30f) && Near(fmax.Step, 1f) && fmax.Default == "10", "5..30 step1");
            Check("Normalize float clamp", ConfigSchema.Normalize(fmin, "99") == "15" &&
                  ConfigSchema.Normalize(fmax, "1") == "5" && ConfigSchema.Normalize(fmax, "7.5") == "7.5", "invariant text");
            Check("Normalize enum canonical", ConfigSchema.Normalize(fm, "上下限") == "上下限" &&
                  ConfigSchema.Normalize(fmult, "2.5x") == "2.5x", "canonical option");
            Check("Normalize enum invalid null", ConfigSchema.Normalize(fmult, "9x") == null, "null (UI only cycles valid)");
        }

        Console.WriteLine("summary: " + pass + " pass, " + fail + " fail");
        return fail == 0 ? 0 : 1;
    }
}