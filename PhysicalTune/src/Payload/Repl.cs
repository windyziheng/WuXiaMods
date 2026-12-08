// Repl.cs - PhysicalTune REPL 命令（phy ...）：按大类动态调整与验证。
// 配置写入走 ConfigFile.Update/Remove（保留注释）+ 热重载，与 F9 管理器按类调整/重置等价。
using System;
using System.Globalization;
using System.Text;
using WuxiaMod;

namespace PhysicalTune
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
            if (cmd != "phy" && cmd != "physical" && cmd != "tili") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "status": return Engine.Status();
                case "list": return Engine.List(p.Length > 2 ? p[2] : null);
                case "dev": return Engine.DevPhysical();
                case "set":
                    {
                        if (p.Length < 4) return "usage: phy set <分类> <0..10>   (daza/basic/wander/output/art/neigong/routine/relay，可用中文)";
                        string cat = Config.NormCat(p[2]);
                        if (cat == null) return "unknown cat: " + p[2] + "  (" + string.Join(",", Config.Categories) + ")";
                        int cost;
                        if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out cost))
                            return "bad cost";
                        Config.SetKey("cost." + cat, Config.ClampCost(cost).ToString(CultureInfo.InvariantCulture));
                        int n = Engine.ApplyAll();
                        return "cost." + cat + "=" + Config.ClampCost(cost) + "（范围固定 " +
                               Config.CostMin + ".." + Config.CostMax + "），applied " + n + " changes";
                    }
                case "reset":
                    {
                        if (p.Length < 3) return "usage: phy reset <分类|all>";
                        if (p[2].ToLowerInvariant() == "all")
                        {
                            int removed = 0;
                            foreach (string k in new System.Collections.Generic.List<string>(Config.CatCosts.Keys))
                                if (Config.RemoveKey("cost." + k)) removed++;
                            Engine.ApplyAll();
                            return "reset all: removed " + removed + " category overrides";
                        }
                        string cat = Config.NormCat(p[2]);
                        if (cat == null) return "unknown cat: " + p[2];
                        bool ok = Config.RemoveKey("cost." + cat);
                        Engine.ApplyAll();
                        return ok ? "reset cost." + cat + "（该类还原数据表当前值）" : "no such override: cost." + cat;
                    }
                case "reload":
                    Config.Load();
                    return "config reloaded, applied " + Engine.ApplyAll() + " changes";
                case "restore":
                    {
                        int n = Engine.RestoreAll();
                        return "restored " + n + " nodes (driver will re-apply if still enabled)";
                    }
                case "selftest": return SelfTest();
                default: return "unknown phy subcommand: " + sub + "  (try: phy status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- PhysicalTune 养成体力消耗调节（按大类统一，固定 0..10） --",
                "phy status             - 解析/应用状态 + 当前分类覆盖",
                "phy list [分类|ID|名]  - 全部行动：原值/当前/目标（daza basic wander output art neigong routine relay）",
                "phy dev                - 养成界面实时体力（UIDevelop/PlayerStatus）",
                "phy set <分类> <0..10> - 大类统一消耗（英文键或中文：打杂/基本功/闲逛/生产/技艺/内功/武艺/驿站）",
                "phy reset <分类|all>   - 重置大类/全部（删键，还原数据表当前值）",
                "phy reload             - 重读 config.txt 并应用",
                "phy restore            - 立即还原原值（启用中驱动器会重新应用）",
                "phy selftest           - 自检",
            });
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("phy selftest " + DateTime.Now.ToString("HH:mm:ss"));

            Check(sb, ref pass, ref warn, ref fail, "DevelopBtnDataManager 解析", Engine.Resolve(),
                  Engine.ResolveNote, false);
            Check(sb, ref pass, ref warn, ref fail, "节点数量 > 0", Engine.NodeCount > 0,
                  "nodes=" + Engine.NodeCount, false);
            string detail;
            Check(sb, ref pass, ref warn, ref fail, "m_iPhy 字段可写往返", Engine.FieldRoundTrip(out detail),
                  detail, false);
            // 无覆盖时目标==原值（不改游戏数据）；目标值恒在固定范围内。
            bool identity = true, rangeOk = true;
            foreach (object node in Engine.Nodes())
            {
                int cur = Engine.PhyOf(node);
                int target = Engine.TargetFor(node, cur);
                if (target < Config.CostMin || target > Config.CostMax) rangeOk = false;
                int cost;
                if (!Config.TryCatCost(Engine.Category(node), out cost) && target != cur)
                    identity = false;
            }
            Check(sb, ref pass, ref warn, ref fail, "目标值在固定范围 " + Config.CostMin + ".." + Config.CostMax,
                  rangeOk, "全部节点", false);
            Check(sb, ref pass, ref warn, ref fail, "无覆盖即原值", identity, "未调整的大类不受影响", false);
            // 商店永不调整
            bool storeSafe = true;
            foreach (object node in Engine.Nodes())
                if (Engine.IdOf(node) == Config.StoreId && Engine.IsAdjustable(node)) storeSafe = false;
            Check(sb, ref pass, ref warn, ref fail, "商店(80009)排除", storeSafe, "固定 0 消耗", false);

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
