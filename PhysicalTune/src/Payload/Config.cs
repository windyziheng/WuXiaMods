// Config.cs - PhysicalTune 配置：按大类统一调整体力消耗（固定 0..10，不可改边界）。
//
// 无倍率、无全局调整、不细分到单个行动。每个大类一个键：cost.<分类>=<消耗>，
// 仅在用户调整过时存在；无键 = 沿用数据表当前值（原版或数据 Mod 改后的值）。
// 重置 = 删键（F9 单项重置按钮 / phy reset / mgr reset），该类全部行动随即还原。
// 商店 80009 固定 0 消耗，永不调整。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WuxiaMod;

namespace PhysicalTune
{
    public static class Config
    {
        public const int CostMin = 0;    // 体力消耗下限（固定，不允许修改）
        public const int CostMax = 10;   // 体力消耗上限（固定，不允许修改；体力上限即 10）
        public const int StoreId = 80009; // 商店：保持 0 消耗，不参与调整

        public static bool Verbose = true;
        // key: 分类（daza/basic/wander/output/art/neigong/routine/relay）；value: 该类统一消耗
        public static readonly Dictionary<string, int> CatCosts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public static readonly string[] Categories =
            { "daza", "basic", "wander", "output", "art", "neigong", "routine", "relay" };

        // 中文别名（REPL 友好）
        public static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "打杂", "daza" }, { "基本功", "basic" }, { "闲逛", "wander" }, { "生产", "output" },
            { "技艺", "art" }, { "忘忧谷", "art" }, { "内功", "neigong" }, { "武艺", "routine" },
            { "招式", "routine" }, { "驿站", "relay" },
        };

        public static string Path { get { return System.IO.Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Verbose = ConfigFile.Bool(kv, "log", true);
                CatCosts.Clear();
                foreach (KeyValuePair<string, string> e in kv)
                {
                    if (!e.Key.StartsWith("cost.", StringComparison.Ordinal)) continue;
                    string cat = NormCat(e.Key.Substring(5));
                    if (cat == null) continue;
                    int v;
                    if (int.TryParse(e.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                        CatCosts[cat] = ClampCost(v);
                }
                Log.Line("config: catCosts=" + CatCosts.Count + " (固定范围 " + CostMin + ".." + CostMax + ")");
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        // 分类归一：英文键或中文别名 → 标准分类；未知返回 null。
        public static string NormCat(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return null;
            foreach (string c in Categories)
                if (string.Equals(c, s, StringComparison.OrdinalIgnoreCase)) return c;
            string alias;
            if (Aliases.TryGetValue(s, out alias)) return alias;
            return null;
        }

        public static int ClampCost(int v)
        {
            if (v < CostMin) v = CostMin;
            if (v > CostMax) v = CostMax;
            return v;
        }

        public static bool TryCatCost(string cat, out int cost)
        {
            return CatCosts.TryGetValue(cat ?? "", out cost);
        }

        // ── REPL 写配置（ConfigFile.Update/Remove 原位改值保留注释，随后热重载） ──
        public static void SetKey(string key, string value)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd[key.ToLowerInvariant()] = value;
            ConfigFile.Update(Path, upd);
            Load();
        }

        public static bool RemoveKey(string key)
        {
            bool removed = ConfigFile.Remove(Path, key);
            Load();
            return removed;
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# PhysicalTune 养成体力消耗调节（按大类统一调整，固定范围 0..10）\r\n" +
                    "# 无键 = 原版消耗；在 F9 管理器按类调整（每类带重置按钮），或用 phy set <分类> <0..10>。\r\n" +
                    "# 分类：daza打杂 basic基本功 wander闲逛 output生产 art技艺 neigong内功 routine武艺 relay驿站\r\n" +
                    "# 例：cost.neigong=3 把全部内功修炼消耗改为 3；重置该类即删除该键、还原数据表当前值。\r\n" +
                    "# 商店(80009)固定 0 消耗，不参与调整。\r\n" +
                    "# 详细日志\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
