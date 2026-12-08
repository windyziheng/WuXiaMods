// TestConfig.cs - PhysicalTune 离线配置契约测试（无需游戏/Mono）。
// 由 tools\Test-Config.ps1 在中性临时目录编译运行：验证默认配置生成、
// 固定 0..10 钳制、分类归一（英文/中文别名）、注释保留、删键重置。
using System;
using System.IO;
using WuxiaMod;
using PhysicalTune;

static class TestConfig
{
    static int pass = 0, fail = 0;
    static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + "  (" + detail + ")");
        if (ok) pass++; else fail++;
    }

    static int Main()
    {
        // Mod.Init 以 exe 目录的父目录为 Mod 根（中性临时目录，不碰真实配置）
        Mod.Init(Path.Combine(Path.GetTempPath(), "phytest-fallback"));
        Console.WriteLine("Mod.Root=" + Mod.Root);
        string cfg = Path.Combine(Mod.Root, "config.txt");
        if (File.Exists(cfg)) File.Delete(cfg);

        Config.Load();
        Check("default file created", File.Exists(cfg), cfg);
        Check("default no cat costs", Config.CatCosts.Count == 0, "count=" + Config.CatCosts.Count);
        Check("fixed bounds 0..10", Config.CostMin == 0 && Config.CostMax == 10,
              Config.CostMin + ".." + Config.CostMax);

        Check("clamp low", Config.ClampCost(-5) == 0, "" + Config.ClampCost(-5));
        Check("clamp high", Config.ClampCost(99) == 10, "" + Config.ClampCost(99));
        Check("clamp mid", Config.ClampCost(7) == 7, "" + Config.ClampCost(7));

        Check("normcat english", Config.NormCat("neigong") == "neigong", "" + Config.NormCat("neigong"));
        Check("normcat chinese", Config.NormCat("内功") == "neigong", "" + Config.NormCat("内功"));
        Check("normcat alias 忘忧谷", Config.NormCat("忘忧谷") == "art", "" + Config.NormCat("忘忧谷"));
        Check("normcat unknown", Config.NormCat("store") == null, "store excluded");

        Config.SetKey("cost.neigong", "3");
        int cost;
        Check("cat cost set", Config.TryCatCost("neigong", out cost) && cost == 3, "cost=" + cost);
        Config.SetKey("cost.daza", "99");
        Check("load clamps to 10", Config.CatCosts["daza"] == 10, "" + Config.CatCosts["daza"]);
        Config.SetKey("cost.basic", "-3");
        Check("load clamps to 0", Config.CatCosts["basic"] == 0, "" + Config.CatCosts["basic"]);
        Config.SetKey("cost.unknown", "5");
        Check("unknown cat ignored", !Config.CatCosts.ContainsKey("unknown"), "");

        string text = File.ReadAllText(cfg);
        Check("comments preserved", text.Contains("# PhysicalTune"), "header comment intact");

        Check("RemoveKey existing", Config.RemoveKey("cost.neigong") && !Config.CatCosts.ContainsKey("neigong"), "");
        Check("RemoveKey missing", !Config.RemoveKey("cost.relay"), "");
        Check("reset leaves others", Config.CatCosts.ContainsKey("daza"), "daza override intact");

        // 非 cost 键不进分类表
        Config.SetKey("log", "0");
        Check("log key parsed", !Config.Verbose, "verbose=" + Config.Verbose);
        Check("log not a cat cost", !Config.CatCosts.ContainsKey("log"), "");

        Console.WriteLine("summary: " + pass + " pass, " + fail + " fail");
        return fail == 0 ? 0 : 1;
    }
}
