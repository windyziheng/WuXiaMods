// Repl.cs - QuickBattle REPL 调试与自检命令（qb ...）。
using System;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace QuickBattle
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
            if (cmd != "qb" && cmd != "quickbattle" && cmd != "battle") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";

            switch (sub)
            {
                case "status": return Status();
                case "preview":
                    {
                        string mode = p.Length > 2 ? p[2].ToLowerInvariant() : "win";
                        bool isWin = mode != "lose" && mode != "fail" && mode != "defeat";
                        BattleSnapshot snap = BattleEngine.Probe();
                        if (!snap.CanTrigger) return "cannot open preview: " + snap.DenyReason;
                        ConfirmUI.Open(isWin, snap);
                        return "opened confirm modal (" + (isWin ? "WIN" : "LOSE") + ")";
                    }
                case "close":
                    ConfirmUI.Close();
                    return "confirm modal closed";
                case "win":
                    ConfirmUI.Close();
                    return BattleEngine.QueueOutcome(true) ? "triggered quick battle VICTORY" : ("denied: " + BattleEngine.Probe().DenyReason);
                case "lose":
                    ConfirmUI.Close();
                    return BattleEngine.QueueOutcome(false) ? "triggered quick battle DEFEAT" : ("denied: " + BattleEngine.Probe().DenyReason);
                case "key":
                    {
                        if (p.Length < 4) return "usage: qb key <win|lose> <combo|None>";
                        string which = p[2].ToLowerInvariant();
                        string actionId = which == "win" ? "quickbattle.win" : (which == "lose" ? "quickbattle.lose" : null);
                        if (actionId == null) return "usage: qb key <win|lose> <combo|None>";
                        string msg = HotkeyClient.SetBinding(actionId, p[3]);
                        ConfirmUI.DestroyHint();
                        return msg + " (" + Config.Summary() + ")";
                    }
                case "set":
                    {
                        if (p.Length < 4) return "usage: qb set <enabled|confirm|show_hint|log> <0|1>";
                        string k = p[2].ToLowerInvariant();
                        string v = (p[3] == "1" || p[3].Equals("true", StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
                        Config.SetKey(k, v);
                        ConfirmUI.DestroyHint();
                        return "set " + k + "=" + v + " (" + Config.Summary() + ")";
                    }
                case "reload":
                    Config.Load();
                    ConfirmUI.DestroyHint();
                    return "reloaded (" + Config.Summary() + ")";
                case "reset":
                    {
                        string[] keys = new string[] { "enabled", "confirm", "show_hint", "log" };
                        int n = 0;
                        for (int i = 0; i < keys.Length; i++) if (Config.RemoveKey(keys[i])) n++;
                        HotkeyClient.ResetBinding("quickbattle.win");
                        HotkeyClient.ResetBinding("quickbattle.lose");
                        ConfirmUI.DestroyHint();
                        return "reset " + n + " keys (" + Config.Summary() + ")";
                    }
                case "selftest": return SelfTest();
                default:
                    return "unknown qb subcommand: " + sub + "  (try: qb status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- QuickBattle 战斗快捷胜负 --",
                "qb status                 - 门控/快捷键/当前战斗快照与确认框状态",
                "qb preview <win|lose>     - 战斗中弹出战胜或战败确认窗口（便于验收）",
                "qb close                  - 关闭当前确认窗口",
                "qb win / qb lose          - 立即执行直接战胜或直接战败",
                "qb key <win|lose> <Key>   - 修改战胜/战败快捷键（如 F6/F7/None）",
                "qb set <key> <0|1>        - 动态修改开关（enabled/confirm/show_hint/log）",
                "qb reload / qb reset      - 热重载或重置配置",
                "qb selftest               - 全量自检（反射/按键解析/冲突保护/战斗挂载）"
            });
        }

        static string Status()
        {
            BattleSnapshot snap = BattleEngine.Probe();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("QuickBattle status:");
            sb.AppendLine("  gate=" + (QuickBattleDriver.IsGateEnabled ? "ON" : "OFF") + "  " + Config.Summary());
            sb.AppendLine("  modalOpen=" + ConfirmUI.IsOpen +
                          (ConfirmUI.IsOpen ? (" (" + (ConfirmUI.PendingWin ? "WIN" : "LOSE") + ")") : "") +
                          "  hintVisible=" + ConfirmUI.HasHint +
                          "  pending=" + BattleEngine.HasPendingOutcome);
            if (snap.InBattle)
            {
                sb.AppendLine("  battle=ACTIVE id=" + snap.BattleId + " round=" + snap.Round +
                              " ally=" + snap.AllyAlive + " enemy=" + snap.EnemyAlive +
                              " canTrigger=" + snap.CanTrigger +
                              (snap.CanTrigger ? "" : (" (" + snap.DenyReason + ")")));
            }
            else
            {
                sb.AppendLine("  battle=INACTIVE (" + snap.DenyReason + ")");
            }
            return sb.ToString().TrimEnd();
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("qb selftest " + DateTime.Now.ToString("HH:mm:ss"));

            string refNote;
            bool refOk = BattleEngine.ResolveTypes(out refNote);
            Check(sb, ref pass, ref warn, ref fail, "BattleControl/GameControlTB/UnitControl/UINGUI 反射解析",
                refOk, refNote, false);

            HotkeyCombo k1, k2, kBad1, kBad2, kNone;
            bool keyOk =
                HotkeyCombo.TryParse("F6", out k1) && k1.Key == (int)KeyCode.F6 &&
                HotkeyCombo.TryParse("Alt+F7", out k2) && k2.Mods == HotkeyMods.Alt && k2.Key == (int)KeyCode.F7 &&
                HotkeyCombo.TryParse("None", out kNone) && kNone.IsNone &&
                !HotkeyCombo.TryParse("Escape", out kBad1) &&
                !HotkeyCombo.TryParse("Mouse0", out kBad2);
            Check(sb, ref pass, ref warn, ref fail, "统一快捷键解析与禁键守卫（允许F6/Alt+F7/None，禁止Escape/鼠标键）",
                keyOk, "F6/Alt+F7/None ok; Escape/Mouse0 rejected", false);

            string wSpec = HotkeyClient.GetSpec("quickbattle.win");
            string lSpec = HotkeyClient.GetSpec("quickbattle.lose");
            bool distinctOk = wSpec == "None" || lSpec == "None" || !string.Equals(wSpec, lSpec, StringComparison.OrdinalIgnoreCase);
            Check(sb, ref pass, ref warn, ref fail, "当前快捷键无冲突",
                distinctOk, "win=" + wSpec + " lose=" + lSpec, false);

            BattleSnapshot snap = BattleEngine.Probe();
            if (snap.CanTrigger)
            {
                Transform mount; Camera cam; int layer;
                bool mountOk = ConfirmUI.FindBattleMount(out mount, out cam, out layer);
                ConfirmUI.Open(true, snap);
                bool opened = ConfirmUI.IsOpen;
                ConfirmUI.Close();
                bool closed = !ConfirmUI.IsOpen;
                Check(sb, ref pass, ref warn, ref fail, "战斗 UI_NGUI 确认弹窗打开→关闭往返",
                    mountOk && opened && closed,
                    "mount=" + (mount != null ? mount.name : "null") + " layer=" + layer + " round=" + snap.Round, false);
            }
            else
            {
                Check(sb, ref pass, ref warn, ref fail, "战斗 UI_NGUI 确认弹窗往返",
                    false, "skipped (" + snap.DenyReason + ")", true);
            }

            sb.Append("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int warn, ref int fail,
            string name, bool ok, string detail, bool soft)
        {
            string tag = ok ? "PASS" : (soft ? "WARN" : "FAIL");
            if (ok) pass++; else if (soft) warn++; else fail++;
            sb.AppendLine("  [" + tag + "] " + name + " — " + detail);
        }
    }
}
