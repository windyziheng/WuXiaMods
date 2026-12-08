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
                case "status": return Engine.Status();
                case "intro": { Engine.ResetState(); return "qs intro: will skip opening on next movie frame"; }
                case "fire": { Engine.Fire(); return "qs fire: quickstart driving forced (stage=driving)"; }
                case "reset": { Engine.ResetState(); return "qs reset: stage=idle, intro/battle flags cleared"; }
                case "reload":
                    {
                        Config.Load();
                        return "qs reload: intro=" + Config.Intro + " quickstart=" + Config.QuickStart;
                    }
                case "selftest": return Engine.SelfTest();
                default: return "unknown qs subcommand: " + sub + "  (try: qs status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- QuickStart 快速开局 --",
                "qs status    - 解析/阶段/开关/当前场景/终点事件",
                "qs intro     - 复位并在下一帧重新跳过开场",
                "qs fire      - 手动强制开始快速开局驱动",
                "qs reset     - 复位驱动状态（不动游戏）",
                "qs reload    - 重读 config.txt",
                "qs selftest  - 反射契约自检",
            });
        }
    }
}
