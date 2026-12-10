// Config.cs - QuickStart 配置：两个独立开关（跳开场 / 快速开局）+ 圣堂之力覆盖 + 详细日志。
//
// 无倍率、无全局调整。intro 只管"启动→主菜单"的非交互演出；
// quickstart 只管"新游戏（捏人+难度后）→ 杜康村 + 仇霸教程战"。
// temple 只管"捏人界面可用圣堂之力绝对值"（0..10）：无键=不覆盖（原版链路），
// 有键=覆盖为键值；重置=删键还原真实值。绝不写周目存档，通关累加原逻辑零干预。
// 任一开关关掉 = 该功能完全不作，游戏走原版流程；停用整 Mod 亦同。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WuxiaMod;

namespace QuickStart
{
    public static class Config
    {
        public static bool Intro = true;       // 跳过启动开场动画直达主菜单
        public static bool QuickStart = true;  // 新游戏直达杜康村并打通仇霸教程战
        public static bool Verbose = true;

        // 圣堂之力覆盖：HasTemple=false（无键）时完全不覆盖，走原版。
        public static bool HasTemple = false;
        public static int Temple = 0;          // 覆盖目标（仅 HasTemple 时有意义），固定 0..10

        public static string Path { get { return System.IO.Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Intro = ConfigFile.Bool(kv, "intro", true);
                QuickStart = ConfigFile.Bool(kv, "quickstart", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                string tv;
                int tval = 0;
                HasTemple = kv.TryGetValue("temple", out tv) &&
                            int.TryParse(tv.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out tval);
                Temple = HasTemple ? global::QuickStart.Temple.Clamp(tval) : 0;
                Log.Line("config: intro=" + Intro + " quickstart=" + QuickStart +
                         " temple=" + (HasTemple ? Temple.ToString() : "(无键=原版)") + " verbose=" + Verbose);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        // ── REPL/F9 写配置（ConfigFile.Update/Remove 原位改值保留注释，随后热重载） ──
        public static void SetTemple(int v)
        {
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd["temple"] = global::QuickStart.Temple.Clamp(v).ToString(CultureInfo.InvariantCulture);
            ConfigFile.Update(Path, upd);
            Load();
        }

        public static bool ResetTemple()
        {
            bool removed = ConfigFile.Remove(Path, "temple");
            Load();
            return removed;
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# QuickStart 快速开局\r\n" +
                    "# intro=1 跳过启动开场动画（Logo/片头/健康忠告）直达主菜单；0=原版播放\r\n" +
                    "# quickstart=1 新游戏（手动捏人+难度后）自动快进序章与杜康开场，并打通仇霸教程战；0=原版流程\r\n" +
                    "# temple=<0..10> 捏人界面可用圣堂之力绝对值；无此键=原版（不覆盖）。\r\n" +
                    "#   只改捏人临时数值，绝不写周目存档，通关累加照常；重置=删键还原真实值。\r\n" +
                    "#   在 F9 管理器调整（带重置按钮），或 qs temple <0..10> / qs temple reset。\r\n" +
                    "# log=1 详细日志\r\n" +
                    "intro=1\r\n" +
                    "quickstart=1\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
