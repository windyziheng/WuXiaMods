// Repl.cs - QuickStart REPL 命令（qs ...）：状态/手动触发/自检。
using System;
using System.Text;
using WuxiaMod;

namespace QuickStart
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
            if (cmd != "qs" && cmd != "quickstart" && cmd != "kuaikai") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "status": return Engine.Status() + "\n" + Temple.Status();
                case "intro": { Engine.ResetState(); return "qs intro: will skip opening on next movie frame"; }
                case "fire": { Engine.Fire(); return "qs fire: quickstart driving forced (stage=driving)"; }
                case "reset": { Engine.ResetState(); return "qs reset: stage=idle, intro/battle flags cleared"; }
                case "temple": return TempleCommand(p);
                case "reload":
                    {
                        Config.Load();
                        return "qs reload: intro=" + Config.Intro + " quickstart=" + Config.QuickStart +
                               " temple=" + (Config.HasTemple ? Config.Temple.ToString() : "(无键=原版)");
                    }
                case "selftest": return Engine.SelfTest() + "\n" + Temple.SelfTest();
                default: return "unknown qs subcommand: " + sub + "  (try: qs status)";
            }
        }

        // qs temple [<0..10>|reset|status]：圣堂之力覆盖（无键=原版）。
        static string TempleCommand(string[] p)
        {
            string arg = p.Length > 2 ? p[2].ToLowerInvariant() : "status";
            if (arg == "status") return Temple.Status();
            if (arg == "reset" || arg == "off" || arg == "clear")
            {
                bool removed = Config.ResetTemple();
                Temple.RestoreIfApplied();
                return "qs temple reset: 键已" + (removed ? "删除" : "本就未设置") + "，还原真实值（通关累加不受影响）";
            }
            int v;
            if (!int.TryParse(arg, out v))
                return "usage: qs temple <0..10> | reset | status";
            int clamped = Temple.Clamp(v);
            Config.SetTemple(clamped);
            return "qs temple=" + clamped + (clamped != v ? " (clamp from " + v + ")" : "") +
                   "：捏人界面生效（下次进入或当前界面下一帧覆盖）";
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- QuickStart 快速开局 --",
                "qs status    - 解析/阶段/开关/当前场景/终点事件 + 圣堂之力状态",
                "qs intro     - 复位并在下一帧重新跳过开场",
                "qs fire      - 手动强制开始快速开局驱动",
                "qs reset     - 复位驱动状态（不动游戏）",
                "qs temple <0..10> - 捏人界面圣堂之力绝对值覆盖（无键=原版）",
                "qs temple reset   - 删键还原真实值（通关累加不受影响）",
                "qs temple status  - 圣堂之力基线/当前/锁定数",
                "qs reload    - 重读 config.txt",
                "qs selftest  - 反射契约自检（含圣堂之力）",
            });
        }
    }
}
