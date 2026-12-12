// Repl.cs - GiftAffinity REPL 调试与自检命令（gift ...）。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace GiftAffinity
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
            if (cmd != "gift" && cmd != "ga" && cmd != "giftaffinity") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";

            switch (sub)
            {
                case "status": return Status();
                case "list": return ListGifts(p.Length > 2 ? p[2] : null);
                case "layout": return RelayOverlay.DumpLayout();
                case "reload":
                    Config.Load();
                    RelayOverlay.MarkDirty();
                    return "reloaded config (" + Config.Summary() + ")";
                case "set":
                    {
                        if (p.Length < 4) return "usage: gift set <enabled|apply_talent|show_detail|show_selected|log> <0|1>";
                        string k = p[2].ToLowerInvariant();
                        string v = (p[3] == "1" || p[3].Equals("true", StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
                        Config.SetKey(k, v);
                        RelayOverlay.MarkDirty();
                        return "set " + k + "=" + v + " (" + Config.Summary() + ")";
                    }
                case "reset":
                    {
                        string[] keys = new string[] { "enabled", "apply_talent", "show_detail", "show_selected", "log" };
                        int n = 0;
                        for (int i = 0; i < keys.Length; i++) if (Config.RemoveKey(keys[i])) n++;
                        RelayOverlay.MarkDirty();
                        return "reset " + n + " keys (" + Config.Summary() + ")";
                    }
                case "teardown":
                    RelayOverlay.Teardown();
                    return "overlay torn down (driver will rebuild if relay open & enabled)";
                case "selftest": return SelfTest();
                default:
                    return "unknown gift subcommand: " + sub + "  (try: gift status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- GiftAffinity 驿站送礼好感显示 --",
                "gift status             - 门控/配置/驿站状态/当前选定侠客与标注数量",
                "gift list [npcId]       - 列出当前背包中对目标侠客有好感变化的全部礼物",
                "gift layout             - 输出驿站竹简与说明纸页控件坐标/深度",
                "gift reload             - 热重载 config.txt 并刷新标注",
                "gift set <key> <0|1>    - 动态修改配置项",
                "gift reset              - 重置全部配置项回默认",
                "gift selftest           - 自检（反射/天赋舍入公式/活体背包解析/叠加层往返）"
            });
        }

        static string Status()
        {
            Component relay = RelayOverlay.FindUIRelay();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("GiftAffinity status:");
            sb.AppendLine("  gate=" + (GiftDriver.IsGateEnabled ? "ON" : "OFF") + "  " + Config.Summary());
            sb.AppendLine("  cFormRelay=" + (relay != null ? "FOUND" : "ABSENT") +
                          "  bagActive=" + RelayOverlay.LastBagActive +
                          "  mainActive=" + RelayOverlay.LastMainActive +
                          "  overlayNodes=" + RelayOverlay.HasOverlayObjects);
            sb.AppendLine("  targetNpc=" + RelayOverlay.LastNpcId +
                          (string.IsNullOrEmpty(RelayOverlay.LastNpcName) ? "" : ("(" + RelayOverlay.LastNpcName + ")")) +
                          "  friendly=" + RelayOverlay.LastNpcFriendly +
                          "  talentMult=" + RelayOverlay.LastTalentMult.ToString("0.##") +
                          "  visibleBadges=" + RelayOverlay.LastVisibleBadges +
                          "  hoveredSlot=" + RelayOverlay.LastHoveredSlot);
            return sb.ToString().TrimEnd();
        }

        sealed class GiftRow
        {
            public string Name;
            public int Amount;
            public int Page;
            public int Slot;
            public GiftDelta Delta;
        }

        static string ListGifts(string npcArg)
        {
            Component relay = RelayOverlay.FindUIRelay();
            int npcId = -1;
            if (!string.IsNullOrEmpty(npcArg)) int.TryParse(npcArg.Trim(), out npcId);
            if (npcId <= 0 && relay != null) npcId = RelayOverlay.GetSelectedNpcId(relay);
            if (npcId <= 0) return "no target NPC selected (pass npcId or select a friend in cFormRelay)";

            IList list = null;
            if (relay != null) list = Ngui.Get(relay, "m_StoreItemList") as IList;
            if (list == null || list.Count == 0)
            {
                // 退回直接读 PlayerStatus.m_Instance.m_BackpackList
                Type ps = Util.Find("PlayerStatus");
                object inst = ps != null ? ps.GetField("m_Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null) : null;
                if (inst != null) list = Ngui.Get(inst, "m_BackpackList") as IList;
            }
            if (list == null) return "backpack list unavailable";

            List<GiftRow> hits = new List<GiftRow>();
            for (int i = 0; i < list.Count; i++)
            {
                object bp = list[i];
                if (bp == null) continue;
                object item = Ngui.Get(bp, "_ItemDataNode");
                if (item == null) continue;
                GiftDelta d = AffinityCalc.Compute(item, npcId);
                if (!d.HasChange) continue;
                GiftRow r = new GiftRow();
                r.Name = Ngui.Get(item, "m_strItemName") as string ?? "?";
                object amt = Ngui.Get(bp, "m_iAmount");
                r.Amount = amt is int ? (int)amt : 1;
                r.Page = i / 12 + 1;
                r.Slot = i % 12;
                r.Delta = d;
                hits.Add(r);
            }

            hits.Sort(delegate(GiftRow a, GiftRow b) { return b.Delta.DisplayValue.CompareTo(a.Delta.DisplayValue); });

            StringBuilder sb = new StringBuilder();
            string name = AffinityCalc.GetNpcName(npcId);
            float mult = AffinityCalc.GetTalentMultiplier(npcId);
            sb.AppendLine("Gifts with affinity change for #" + npcId + " " + name +
                          " (friendly=" + AffinityCalc.GetNpcFriendly(npcId) + ", mult=" + mult.ToString("0.##") + "): " + hits.Count);
            for (int i = 0; i < hits.Count; i++)
            {
                GiftRow r = hits[i];
                sb.AppendLine("  " + AffinityCalc.FormatSigned(r.Delta.DisplayValue).PadLeft(4) +
                              "  (raw " + AffinityCalc.FormatSigned(r.Delta.RawValue) + ")  " +
                              r.Name + " x" + r.Amount + "  [P" + r.Page + " slot" + r.Slot + "]");
            }
            return sb.ToString().TrimEnd();
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("gift selftest " + DateTime.Now.ToString("HH:mm:ss"));

            string refNote;
            bool refOk = AffinityCalc.ResolveTypes(out refNote);
            Check(sb, ref pass, ref warn, ref fail, "UIRelay/NpcDataManager/PlayerStatus 反射解析", refOk, refNote, false);

            // 验证原版 Mathf.RoundToInt 银行家舍入与负值缩放
            bool mathOk =
                AffinityCalc.ApplyScale(30, 1.0f) == 30 &&
                AffinityCalc.ApplyScale(30, 1.5f) == 45 &&
                AffinityCalc.ApplyScale(15, 1.5f) == 22 &&
                AffinityCalc.ApplyScale(20, 2.0f) == 40 &&
                AffinityCalc.ApplyScale(-50, 1.5f) == -75 &&
                AffinityCalc.ApplyScale(-50, 0.2f) == -10;
            Check(sb, ref pass, ref warn, ref fail, "天赋乘数与银行家舍入公式", mathOk,
                "30*1.5=45, 15*1.5=22, -50*1.5=-75, -50*0.2=-10", false);

            // 活体 NPC 数据探测（谷月轩 100015 男 / 沈湘芸 100035 女）
            string guyName = AffinityCalc.GetNpcName(100015);
            int guyG = AffinityCalc.GetNpcGender(100015);
            int sxyG = AffinityCalc.GetNpcGender(100035);
            Check(sb, ref pass, ref warn, ref fail, "NpcData 姓名与性别槽读取",
                !string.IsNullOrEmpty(guyName) && guyG == 0 && sxyG == 1,
                "100015=" + guyName + "(g=" + guyG + ") 100035(g=" + sxyG + ")", false);

            Component relay = RelayOverlay.FindUIRelay();
            if (relay != null && (RelayOverlay.LastBagActive || RelayOverlay.LastMainActive))
            {
                RelayOverlay.Teardown();
                bool torn = !RelayOverlay.HasOverlayObjects;
                RelayOverlay.Tick();
                bool rebuilt = RelayOverlay.HasOverlayObjects || RelayOverlay.LastNpcId <= 0;
                Check(sb, ref pass, ref warn, ref fail, "叠加层销毁→重建零残留往返",
                    torn && rebuilt, "torn=" + torn + " rebuilt=" + rebuilt + " visibleBadges=" + RelayOverlay.LastVisibleBadges, false);
            }
            else
            {
                Check(sb, ref pass, ref warn, ref fail, "叠加层销毁→重建零残留往返",
                    false, "skipped (cFormRelay inactive)", true);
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
