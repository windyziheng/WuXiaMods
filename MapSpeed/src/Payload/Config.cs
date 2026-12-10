// Config.cs - MapSpeed 配置：两种互斥的步行移速调整方式。
//
//   mode=倍率   ：整条轻功速度曲线 × mult（0.5x/1.0x/1.5x/2.0x/2.5x/3.0x，默认 1.0x）
//   mode=上下限 ：重映射速度区间 [speed.min, speed.max]，保留轻功缩放
//                 步行=min；冲刺(q)=min+(max-min)×vanillaAdd(q)；轻功120达max、≤40只有min
//                 默认 min=5 max=10 = 原版行为（原版步行5，满轻功120冲刺10）
//
// 无键 = 默认值（=原版）。重置 = 删键（F9 单项重置 / speed reset / mgr reset）。
// 校验：min∈[1,15]、max∈[5,30]（步进1，F9 ±按钮）；max<min 时归一 max:=min。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WuxiaMod;

namespace MapSpeed
{
    public static class Config
    {
        // ── 固定边界（调研结论，见 docs/design.md；用户已决策区间与步进） ──
        public const float MinFloor = 1f;    // 最低移速可调下限
        public const float MinCeil = 15f;    // 最低移速可调上限
        public const float MaxFloor = 5f;    // 最高移速可调下限
        public const float MaxCeil = 30f;    // 最高移速可调上限
        public const float DefaultMin = 5f;  // 原版步行速度
        public const float DefaultMax = 10f; // 原版理论最高（转世神童+轻功120满按住）
        public const float VanillaBase = 5f; // PlayerController.Start 硬编码基础移速

        public const string ModeMult = "倍率";
        public const string ModeBounds = "上下限";

        // 倍率只接受这 6 个枚举值（与 F9 schema 一致）
        public static readonly float[] MultOptions = { 0.5f, 1.0f, 1.5f, 2.0f, 2.5f, 3.0f };
        public const float DefaultMult = 1.0f;

        public static string Mode = ModeMult;
        public static float Mult = DefaultMult;
        public static float Min = DefaultMin;
        public static float Max = DefaultMax;
        public static bool Verbose = true;

        public static string Path { get { return System.IO.Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Verbose = ConfigFile.Bool(kv, "log", true);

                string v;
                Mode = kv.TryGetValue("mode", out v) ? (NormMode(v) ?? ModeMult) : ModeMult;
                Mult = kv.TryGetValue("mult", out v) ? ParseMult(v) : DefaultMult;
                Min = kv.TryGetValue("speed.min", out v) ? ClampMin(ParseFloat(v, DefaultMin)) : DefaultMin;
                Max = kv.TryGetValue("speed.max", out v) ? ClampMax(ParseFloat(v, DefaultMax)) : DefaultMax;
                if (Max < Min)
                {
                    Log.Line("config: max(" + Max.ToString("0.##") + ") < min(" + Min.ToString("0.##") + ") -> max:=min");
                    Max = Min;
                }
                Log.Line("config: mode=" + Mode + " mult=" + MultText(Mult) +
                         " min=" + Min.ToString("0.##") + " max=" + Max.ToString("0.##"));
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        // ── 归一化（REPL 与 selftest 共用） ──

        // 模式归一：中文标准值或英文别名；未知返回 null。
        public static string NormMode(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length == 0) return null;
            if (s == ModeMult || string.Equals(s, "multiplier", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "mult", StringComparison.OrdinalIgnoreCase)) return ModeMult;
            if (s == ModeBounds || string.Equals(s, "bounds", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "clamp", StringComparison.OrdinalIgnoreCase)) return ModeBounds;
            return null;
        }

        // 倍率解析：接受 "2.5x"/"2.5"/"2.5X"；必须命中 6 个枚举值，否则回退默认 1.0x。
        public static float ParseMult(string s)
        {
            float v;
            return TryParseMult(s, out v) ? v : DefaultMult;
        }

        public static bool TryParseMult(string s, out float v)
        {
            s = (s ?? "").Trim();
            if (s.EndsWith("x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 1);
            float parsed = ParseFloat(s, float.NaN);
            foreach (float opt in MultOptions)
                if (Math.Abs(parsed - opt) < 0.001f) { v = opt; return true; }
            v = DefaultMult;
            return false;
        }

        public static string MultText(float v)
        {
            return v.ToString("0.0", CultureInfo.InvariantCulture) + "x";
        }

        public static float ParseFloat(string s, float fallback)
        {
            float v;
            if (float.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return fallback;
        }

        public static float ClampMin(float v)
        {
            if (v < MinFloor) v = MinFloor;
            if (v > MinCeil) v = MinCeil;
            return v;
        }

        public static float ClampMax(float v)
        {
            if (v < MaxFloor) v = MaxFloor;
            if (v > MaxCeil) v = MaxCeil;
            return v;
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
                    "# MapSpeed 步行移速调节（大地图/城镇等全部步行场景；养成/战斗/小游戏不受影响）\r\n" +
                    "# 两种互斥方式（mode）：\r\n" +
                    "#   倍率   = 整条轻功速度曲线 × mult（0.5x/1.0x/1.5x/2.0x/2.5x/3.0x）\r\n" +
                    "#   上下限 = 步行=speed.min，冲刺封顶=speed.max，轻功决定区间内落点（120达上限，≤40只有下限）\r\n" +
                    "# 无键 = 默认 = 原版（步行5，满轻功冲刺10）。在 F9 管理器调整（每行带重置按钮），或用 speed 命令。\r\n" +
                    "# 原版参考：轻功q>40时冲刺=5×(1+(q-40)/80)；轻功上限100（转世神童天赋120）。\r\n" +
                    "# 例：mode=倍率 + mult=2.0x → 步行10、满冲刺20；mode=上下限 + speed.min=8 + speed.max=20。\r\n" +
                    "# 详细日志\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}