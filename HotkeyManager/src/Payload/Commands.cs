// Commands.cs - HotkeyManager REPL 调试与自动化验证命令（hk ...）。
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class Commands
    {
        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- HotkeyManager 全局快捷键管理 (hk) --",
                "hk list [all|mod|native|custom] - 查看全局快捷键绑定表",
                "hk get <id>                      - 查询指定动作当前绑定与状态",
                "hk set <id> <combo|None>         - 设置快捷键（支持 Alt+F1 等组合，冲突自动互换）",
                "hk clear <id>                    - 解绑指定快捷键",
                "hk reset <id|all>                - 重置单项或全部快捷键为出厂默认",
                "hk rclick [on|off|status|sim]    - 查询/开关鼠标右键快捷返回（sim 模拟点击）",
                "hk skip [status|on|off]          - 触发跳过当前剧情/对话或查询/开关增强跳过",
                "hk movestyle <WASD|方向键|关闭>  - 一键切换大地图八向移动风格",
                "hk move [status|sim <vx> <vz> n] - 查询八向移动状态或模拟连续帧位移",
                "hk hook                          - 查看原生按键钩子状态与探针计数",
                "hk open [id] / hk close          - 打开或关闭快捷键管理面板（可定位到条目）",
                "hk filter <all|mod|native|custom>- 切换面板分类筛选",
                "hk capture <id> / hk cancel      - 触发或取消指定条目的实时录键弹窗",
                "hk uiclick <relPath>             - 无鼠标测试点击面板控件",
                "hk scroll <dy>                   - 滚动主列表",
                "hk selftest                      - 端到端契约与防冲突互换自检"
            });
        }

        public static string ModCommand(string[] p)
        {
            string cmd = p[0].ToLowerInvariant();
            if (cmd != "hk" && cmd != "hotkey" && cmd != "hotkeys") return null;

            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "list";
            switch (sub)
            {
                case "list": return ListCmd(p.Length > 2 ? p[2].ToLowerInvariant() : "all");
                case "get": return p.Length > 2 ? GetCmd(p[2]) : "usage: hk get <action_id>";
                case "set": return p.Length > 3 ? SetCmd(p[2], JoinTail(p, 3)) : "usage: hk set <action_id> <combo|None>";
                case "clear":
                    {
                        if (p.Length <= 2) return "usage: hk clear <action_id>";
                        HotkeySwapResult cr = HotkeyRegistry.Clear(p[2]);
                        if (HotkeyUI.IsOpen) HotkeyUI.OnActionMutated(cr);
                        return cr.Message;
                    }
                case "reset": return ResetCmd(p.Length > 2 ? p[2] : "all");
                case "rclick": return RClickCmd(p.Length > 2 ? p[2].ToLowerInvariant() : "status");
                case "skip": return SkipCmd(p.Length > 2 ? p[2].ToLowerInvariant() : "run");
                case "movestyle": return p.Length > 2 ? MoveStyleCmd(JoinTail(p, 2)) : ("style=" + HotkeyRegistry.MapMoveStyle);
                case "move": return MoveCmd(p);
                case "hook": return InputHook.Status();
                case "open": return HotkeyUI.Open(p.Length > 2 ? p[2] : null) ? "hotkey ui opened" : "hotkey ui open denied (UI Root unavailable)";
                case "close": HotkeyUI.Close(); return "hotkey ui closed";
                case "filter": return p.Length > 2 ? HotkeyUI.SetFilterCmd(p[2]) : "usage: hk filter <all|mod|native|custom>";
                case "capture": return CaptureCmd(p.Length > 2 ? p[2] : "");
                case "cancel": HotkeyEngine.CancelCapture(); return "capture cancelled";
                case "uiclick": return p.Length > 2 ? HotkeyUI.ClickNode(p[2]) : "usage: hk uiclick <relPath>";
                case "scroll":
                    {
                        float dy = p.Length > 2 ? float.Parse(p[2]) : 200f;
                        HotkeyUI.ScrollTest(dy);
                        return "scrolled " + dy;
                    }
                case "selftest": return SelfTest();
                default: return "unknown hk subcommand: " + sub + "  (try: hk list)";
            }
        }

        static string JoinTail(string[] p, int start)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < p.Length; i++)
            {
                if (i > start) sb.Append(' ');
                sb.Append(p[i]);
            }
            return sb.ToString();
        }

        static string ListCmd(string filter)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("hotkeys=" + HotkeyRegistry.Defs.Count + " rev=" + HotkeyRegistry.Revision + "  " + InputHook.Status());
            for (int i = 0; i < HotkeyRegistry.Defs.Count; i++)
            {
                HotkeyActionDef d = HotkeyRegistry.Defs[i];
                bool isNative = d.NativeKeyCode > 0;
                bool isDirty = HotkeyRegistry.IsDirty(d.Id);
                if (filter == "mod" && isNative) continue;
                if (filter == "native" && !isNative) continue;
                if (filter == "custom" && !isDirty) continue;

                HotkeyCombo c = HotkeyRegistry.GetCombo(d.Id);
                string flags = d.Locked ? " [LOCK]" : (isDirty ? " *" : "");
                sb.AppendLine("  " + Pad(d.Id, 28) + Pad(c.ToSpec(), 18) + Pad(d.OwnerMod, 14) + d.Name + flags);
            }
            return sb.ToString().TrimEnd();
        }

        static string GetCmd(string id)
        {
            HotkeyActionDef d = HotkeyRegistry.Find(id);
            if (d == null) return "unknown action: " + id;
            HotkeyCombo c = HotkeyRegistry.GetCombo(d.Id);
            return d.Id + "  spec=" + c.ToSpec() + "  display=" + c.ToDisplay() +
                   "  default=" + d.DefaultCombo.ToSpec() + "  dirty=" + HotkeyRegistry.IsDirty(d.Id) +
                   "  locked=" + d.Locked + "  owner=" + d.OwnerMod +
                   "  ownerEnabled=" + HotkeyRegistry.IsOwnerEnabled(d);
        }

        static string SetCmd(string id, string spec)
        {
            HotkeyCombo combo;
            if (!HotkeyCombo.TryParse(spec, out combo))
                return "FAIL invalid combo: " + spec;
            HotkeySwapResult r = HotkeyRegistry.Set(id, combo);
            if (HotkeyUI.IsOpen) HotkeyUI.OnActionMutated(r);
            return (r.Success ? "OK: " : "FAIL: ") + r.Message;
        }

        static string ResetCmd(string arg)
        {
            if (string.Equals(arg, "all", StringComparison.OrdinalIgnoreCase))
            {
                int n = HotkeyRegistry.ResetAll();
                if (HotkeyUI.IsOpen) HotkeyUI.NotifyExternalResetAll(n);
                return "reset all done (" + n + " changed)";
            }
            HotkeySwapResult r = HotkeyRegistry.ResetOne(arg);
            if (HotkeyUI.IsOpen) HotkeyUI.OnActionMutated(r);
            return (r.Success ? "OK: " : "FAIL: ") + r.Message;
        }

        static string RClickCmd(string arg)
        {
            if (arg == "on" || arg == "1")
            {
                string msg = HotkeyRegistry.SetRightClickEsc(true);
                if (HotkeyUI.IsOpen) HotkeyUI.NotifyExternalMessage(msg);
                return msg + " | " + RightClickEsc.Status();
            }
            if (arg == "off" || arg == "0")
            {
                string msg = HotkeyRegistry.SetRightClickEsc(false);
                if (HotkeyUI.IsOpen) HotkeyUI.NotifyExternalMessage(msg);
                return msg + " | " + RightClickEsc.Status();
            }
            if (arg == "sim")
            {
                RightClickEsc.SimulateOneClickForTest();
                return "simulated RMB->ESC on frame=" + Time.frameCount + " (" + RightClickEsc.Status() + ")";
            }
            return RightClickEsc.Status();
        }

        static string SkipCmd(string arg)
        {
            if (arg == "status") return StorySkipController.Status();
            if (arg == "on" || arg == "1")
            {
                string msg = HotkeyRegistry.SetStorySkip(true);
                if (HotkeyUI.IsOpen) HotkeyUI.NotifyExternalMessage(msg);
                return msg + " | " + StorySkipController.Status();
            }
            if (arg == "off" || arg == "0")
            {
                string msg = HotkeyRegistry.SetStorySkip(false);
                if (HotkeyUI.IsOpen) HotkeyUI.NotifyExternalMessage(msg);
                return msg + " | " + StorySkipController.Status();
            }
            return StorySkipController.TriggerSkip("repl") + " | " + StorySkipController.Status();
        }

        static string MoveStyleCmd(string rawStyle)
        {
            string msg = HotkeyRegistry.SetMapMoveStyle(rawStyle);
            if (HotkeyUI.IsOpen) HotkeyUI.NotifyExternalMessage(msg);
            return msg;
        }

        static string MoveCmd(string[] p)
        {
            string sub = p.Length > 2 ? p[2].ToLowerInvariant() : "status";
            if (sub == "sim")
            {
                if (p.Length < 6) return "usage: hk move sim <vx> <vz> <frames>";
                int vx, vz, frames;
                if (!int.TryParse(p[3], out vx) || !int.TryParse(p[4], out vz) || !int.TryParse(p[5], out frames))
                    return "FAIL invalid integers";
                return MapMoveController.StartSim(vx, vz, frames);
            }
            return MapMoveController.Status();
        }

        static string CaptureCmd(string id)
        {
            if (string.IsNullOrEmpty(id)) return "usage: hk capture <action_id>";
            if (!HotkeyUI.IsOpen && !HotkeyUI.Open(id)) return "cannot open hotkey ui";
            HotkeyUI.OpenCaptureFor(id);
            return "capture modal opened for " + id;
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;

            Check(sb, ref pass, ref fail, "defs >= 16", HotkeyRegistry.Defs.Count >= 16, "count=" + HotkeyRegistry.Defs.Count);
            Check(sb, ref pass, ref fail, "hotkeymanager.core", ManagerState.IsCoreMod("HotkeyManager") && ManagerState.CorePriority("HotkeyManager") == 95,
                  "core=true prio=" + ManagerState.CorePriority("HotkeyManager"));
            Check(sb, ref pass, ref fail, "driver alive", GameObject.Find("HotkeyManagerDriver") != null, "DontDestroyOnLoad");
            RightClickEsc.EnsureUiPressGuard();
            Check(sb, ref pass, ref fail, "right-click Esc guard", RightClickEsc.UiGuardAttached, RightClickEsc.Status());
            Check(sb, ref pass, ref fail, "story-skip reflect", StorySkipController.EnsureResolved(), StorySkipController.Status());
            Check(sb, ref pass, ref fail, "story-skip option-guard", StorySkipController.OptionGuardReady, StorySkipController.Status());
            StorySkipController.SyncNativeGate();
            Check(sb, ref pass, ref fail, "native m_bCanJumpMovie sync",
                  StorySkipController.IsNativeCanJumpMovie() == HotkeyRegistry.StorySkipEnabled,
                  "m_bCanJumpMovie=" + StorySkipController.IsNativeCanJumpMovie() + " enabled=" + HotkeyRegistry.StorySkipEnabled);

            GameObject goBag = null, goEq = null, goStore = null, goClose = null;
            bool itemGuardOk = false;
            try
            {
                goBag = new GameObject("LblItmeName");
                goEq = new GameObject("WeaponIcon");
                goStore = new GameObject("ItemNodeBase");
                goClose = new GameObject("BtnClose");
                itemGuardOk = RightClickEsc.IsItemUiObject(goBag) &&
                              RightClickEsc.IsItemUiObject(goEq) &&
                              RightClickEsc.IsItemUiObject(goStore) &&
                              !RightClickEsc.IsItemUiObject(goClose);
            }
            finally
            {
                if (goBag != null) UnityEngine.Object.DestroyImmediate(goBag);
                if (goEq != null) UnityEngine.Object.DestroyImmediate(goEq);
                if (goStore != null) UnityEngine.Object.DestroyImmediate(goStore);
                if (goClose != null) UnityEngine.Object.DestroyImmediate(goClose);
            }
            Check(sb, ref pass, ref fail, "right-click item hover guard", itemGuardOk, "LblItmeName/WeaponIcon/ItemNodeBase/BtnClose");

            if (InputHook.ProbePassed)
                Check(sb, ref pass, ref fail, "native InputHook probe", true, InputHook.Mode);
            else
            {
                warn++;
                sb.AppendLine("[WARN] native InputHook probe failed -> " + InputHook.Mode + " (" + InputHook.LastError + ")");
            }

            // 全局零重复校验
            HashSet<HotkeyCombo> seen = new HashSet<HotkeyCombo>();
            bool dup = false;
            string dupDesc = "";
            for (int i = 0; i < HotkeyRegistry.Defs.Count; i++)
            {
                HotkeyCombo c = HotkeyRegistry.GetCombo(HotkeyRegistry.Defs[i].Id);
                if (c.IsNone) continue;
                if (!seen.Add(c)) { dup = true; dupDesc = HotkeyRegistry.Defs[i].Id + "=" + c.ToSpec(); break; }
            }
            Check(sb, ref pass, ref fail, "global zero conflicts", !dup, dup ? dupDesc : "all unique");

            // Esc 锁定拒绝测试
            HotkeyCombo bad;
            HotkeySwapResult escSet = HotkeyRegistry.Set("native.system_esc", new HotkeyCombo(HotkeyMods.None, 283));
            bool escParseBlocked = !HotkeyCombo.TryParse("Esc", out bad);
            Check(sb, ref pass, ref fail, "Esc locked guard", !escSet.Success && escParseBlocked, escSet.Message);

            // 组合键 + 防冲突互换往返实测（使用隔离临时动态动作 + 核心原生动作，零依赖非核心 Mod）
            const string tmpA = "_selftest.mod_a";
            const string tmpB = "_selftest.mod_b";
            HotkeyCombo oldStatus = HotkeyRegistry.GetCombo("native.player_status");
            HotkeyRegistry.RegisterDynamic(tmpA, "自检测试动作 A", "临时隔离测试项", "HotkeyManager", "Alt+F2");
            HotkeyRegistry.RegisterDynamic(tmpB, "自检测试动作 B", "临时隔离测试项", "HotkeyManager", "Alt+F3");
            HotkeyCombo oldA = HotkeyRegistry.GetCombo(tmpA);
            HotkeyCombo oldB = HotkeyRegistry.GetCombo(tmpB);
            try
            {
                HotkeySwapResult s1 = HotkeyRegistry.Set(tmpA, oldB);
                bool swapOk = s1.Success &&
                              HotkeyRegistry.GetCombo(tmpA) == oldB &&
                              HotkeyRegistry.GetCombo(tmpB) == oldA;
                Check(sb, ref pass, ref fail, "Mod<->Mod atomic swap", swapOk, s1.Message);

                HotkeyCombo altF1;
                bool pOk = HotkeyCombo.TryParse("alt + f1", out altF1) && altF1.ToSpec() == "Alt+F1";
                HotkeySwapResult s2 = HotkeyRegistry.Set(tmpA, altF1);
                Check(sb, ref pass, ref fail, "multi-key Alt+F1", pOk && s2.Success && HotkeyRegistry.GetCombo(tmpA) == altF1,
                      HotkeyRegistry.GetCombo(tmpA).ToDisplay());

                HotkeySwapResult s3 = HotkeyRegistry.Set("native.player_status", altF1);
                bool nativeSwapOk = s3.Success &&
                                    HotkeyRegistry.GetCombo("native.player_status") == altF1 &&
                                    HotkeyRegistry.GetCombo(tmpA) == oldStatus;
                Check(sb, ref pass, ref fail, "Native<->Mod swap", nativeSwapOk, s3.Message);

                string prevStyle = HotkeyRegistry.MapMoveStyle;
                HotkeyRegistry.SetMapMoveStyle("方向键");
                bool arrowOk = HotkeyRegistry.GetCombo("mapmove.up").Key == 273 &&
                               HotkeyRegistry.GetCombo("mapmove.up").ToDisplay() == "方向键 ↑";
                HotkeyRegistry.SetMapMoveStyle("关闭");
                bool offOk = !HotkeyRegistry.MapMoveEnabled && HotkeyRegistry.GetCombo("mapmove.up").IsNone;
                HotkeyRegistry.SetMapMoveStyle(prevStyle);
                Check(sb, ref pass, ref fail, "MapMove preset WASD/Arrows/Off", arrowOk && offOk && HotkeyRegistry.GetCombo("mapmove.up").Key == 119,
                      "up=" + HotkeyRegistry.GetCombo("mapmove.up").ToSpec() + " style=" + HotkeyRegistry.MapMoveStyle);
            }
            finally
            {
                // 按顺序无损还原并注销临时动作
                HotkeyRegistry.Set("native.player_status", oldStatus);
                HotkeyRegistry.Set(tmpB, oldB);
                HotkeyRegistry.Set(tmpA, oldA);
                HotkeyRegistry.UnregisterDynamic(tmpA, false);
                HotkeyRegistry.UnregisterDynamic(tmpB, true);
            }

            bool restoredOk = HotkeyRegistry.Find(tmpA) == null &&
                              HotkeyRegistry.Find(tmpB) == null &&
                              HotkeyRegistry.GetCombo("native.player_status") == oldStatus;
            Check(sb, ref pass, ref fail, "selftest roundtrip restore", restoredOk, "clean");

            sb.AppendLine("selftest summary: " + pass + " PASS, " + warn + " WARN, " + fail + " FAIL");
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int fail, string name, bool ok, string detail)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }

        static string Pad(string s, int w)
        {
            if (s == null) s = "";
            return s.Length >= w ? (s + " ") : (s + new string(' ', w - s.Length));
        }
    }
}
