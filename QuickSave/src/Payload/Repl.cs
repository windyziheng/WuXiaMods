// Repl.cs - QuickSave REPL 命令（qsl ...）：状态/手动触发/改键/改槽/自检。
// 前缀用 qsl（QuickStart 已占 qs；REPL 通道按 Mod 隔离，前缀仅为辨识度）。
using System;
using System.Globalization;
using System.Text;
using WuxiaMod;

namespace QuickSave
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
            if (cmd != "qsl" && cmd != "quicksave") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "status": return Engine.Status();
                case "save": return Engine.TrySave() ?? "save: 冷却中（1.5s 内重复触发被忽略）";
                case "load": return Engine.TryLoad() ?? "load: 冷却中（1.5s 内重复触发被忽略）";
                case "slot": return SlotCommand(p);
                case "key": return KeyCommand(p);
                case "reload":
                    Config.Load();
                    return "qsl reload: save=" + HotkeyClient.GetDisplay("quicksave.save") +
                           " load=" + HotkeyClient.GetDisplay("quicksave.load") + " slot=" + Config.Slot;
                case "selftest": return Engine.SelfTest();
                default: return "unknown qsl subcommand: " + sub + "  (try: qsl status)";
            }
        }

        // qsl slot [<1..20>|reset|status]
        static string SlotCommand(string[] p)
        {
            string arg = p.Length > 2 ? p[2].ToLowerInvariant() : "status";
            if (arg == "status") return "slot=" + Config.Slot + " (Save" + (Config.Slot - 1) + ".Save)";
            if (arg == "reset" || arg == "off" || arg == "clear")
            {
                bool removed = Config.RemoveKey("slot");
                return "qsl slot reset: 键已" + (removed ? "删除" : "本就未设置") + "，回默认 " + Config.SlotDefault;
            }
            int v;
            if (!int.TryParse(arg, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                return "usage: qsl slot <1..20> | reset | status";
            int clamped = Config.ClampSlot(v);
            Config.SetSlot(clamped);
            return "qsl slot=" + clamped + (clamped != v ? " (clamp from " + v + ")" : "") +
                   "：快速存档/读档指向 Save" + (clamped - 1) + ".Save（覆盖语义，无确认）";
        }

        // qsl key <save|load> <组合键|None|reset>
        static string KeyCommand(string[] p)
        {
            if (p.Length < 3) return "usage: qsl key <save|load> <键名|Alt+F1|None|reset>";
            string which = p[2].ToLowerInvariant();
            if (which != "save" && which != "load") return "usage: qsl key <save|load> <键名|Alt+F1|None|reset>";
            string actionId = which == "save" ? "quicksave.save" : "quicksave.load";
            string arg = p.Length > 3 ? p[3] : "status";
            if (arg.ToLowerInvariant() == "status")
                return actionId + "=" + HotkeyClient.GetDisplay(actionId);
            if (arg.ToLowerInvariant() == "reset")
                return HotkeyClient.ResetBinding(actionId);
            return HotkeyClient.SetBinding(actionId, arg);
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- QuickSave 快速存档/读档 --",
                "qsl status   - 键位/槽位/门控旗标/状态机/存档目录/槽位文件",
                "qsl save     - 手动触发快速存档（走同一门控）",
                "qsl load     - 手动触发快速读档（走同一门控）",
                "qsl slot <1..20> | reset - 快速槽位（覆盖语义，无确认）",
                "qsl key <save|load> <键名|Alt+F1|None|reset> - 改快捷键（统一防冲突互换）",
                "qsl reload   - 重读 config.txt",
                "qsl selftest - 反射契约/键位/槽位/目录解析自检",
            });
        }
    }
}
