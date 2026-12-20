// Repl.cs - WanderPicker REPL 调试与自检命令（wander ...）。
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WanderPicker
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
            if (cmd != "wander" && cmd != "wp" && cmd != "wanderpicker") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";

            switch (sub)
            {
                case "status": return Status();
                case "list": return ListEvents(p.Length > 2 ? p[2] : null);
                case "open": return OpenCmd(p.Length > 2 ? p[2] : null);
                case "close":
                    PickerUI.Close();
                    return "picker closed";
                case "scroll":
                    {
                        float dy = p.Length > 2 ? ParseFloat(p[2], 240f) : 240f;
                        PickerUI.ScrollTest(dy);
                        return "scrolled by " + dy.ToString("0.#");
                    }
                case "reload":
                    Config.Load();
                    EventCatalog.Load(true);
                    if (PickerUI.IsOpen) PickerUI.Refresh();
                    return "reloaded config (" + Config.Summary() + ") + catalog (" + EventCatalog.Count + " events)";
                case "set":
                    {
                        if (p.Length < 4) return "usage: wander set <enabled|ending_first|skip_single|quick_loc_tabs|show_subtitle|show_remaining_rounds|log> <0|1>";
                        string k = p[2].ToLowerInvariant();
                        string v = (p[3] == "1" || p[3].Equals("true", StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
                        Config.SetKey(k, v);
                        if (PickerUI.IsOpen) PickerUI.Refresh();
                        return "set " + k + "=" + v + " (" + Config.Summary() + ")";
                    }
                case "reset":
                    {
                        string[] keys = new string[] { "enabled", "ending_first", "skip_single", "quick_loc_tabs", "show_subtitle", "show_remaining_rounds", "log" };
                        int n = 0;
                        for (int i = 0; i < keys.Length; i++) if (Config.RemoveKey(keys[i])) n++;
                        if (PickerUI.IsOpen) PickerUI.Refresh();
                        return "reset " + n + " keys (" + Config.Summary() + ")";
                    }
                case "restore":
                    {
                        PickerUI.Close();
                        int n = WanderHook.RestoreAll();
                        return "restored " + n + " wander buttons (driver will re-hook if enabled)";
                    }
                case "selftest": return SelfTest();
                default:
                    return "unknown wander subcommand: " + sub + "  (try: wander status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- WanderPicker 养成模式闲逛事件自选 --",
                "wander status             - 门控/挂钩数/养成界面体力/目录与弹窗状态",
                "wander list [地点|iType]  - 列出当前存档全部或指定地点可触发的闲逛事件",
                "wander open [地点|iType]  - 打开指定地点（或首个有事件地点）的自选浮窗",
                "wander close              - 关闭自选浮窗",
                "wander scroll <dy>        - 滚动当前浮窗（正数向下翻页）",
                "wander reload             - 热重载 config.txt 与 events.txt",
                "wander set <key> <0|1>    - 动态改配置（ending_first/skip_single/quick_loc_tabs/show_subtitle/show_remaining_rounds）",
                "wander reset              - 重置全部配置项回默认",
                "wander selftest           - 全量自检（目录校验/反射/头像加载/挂钩往返）"
            });
        }

        static string Status()
        {
            EventCatalog.Load(false);
            Component uid = WanderHook.FindActiveUIDevelop();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("WanderPicker status:");
            sb.AppendLine("  gate=" + (WanderDriver.IsGateEnabled ? "ON" : "OFF") + "  " + Config.Summary());
            sb.AppendLine("  catalog=" + EventCatalog.Count + " events  qheadBundle=" + (EventCatalog.IsBundleReady() ? "ready" : "absent"));
            sb.AppendLine("  hookedButtons=" + WanderHook.HookedCount + "  pickerOpen=" + PickerUI.IsOpen +
                          (PickerUI.IsOpen && PickerUI.CurrentLoc != null ? (" (" + PickerUI.CurrentLoc.Name + ", " + PickerUI.CurrentCandidateCount + " items)") : ""));
            if (uid != null)
            {
                sb.AppendLine("  cFormDevelop=ACTIVE  date=" + WanderHook.FormatCurrentDate(uid) +
                              " round=" + WanderHook.GetCurrentRound(uid) + "/" + WanderHook.GetMaxCultivationRound() +
                              "  physical=" + WanderHook.GetCurrentPhysical(uid) +
                              "/10  busy=" + WanderHook.IsUIDevelopBusy(uid));
                Dictionary<int, bool> unlockMap = WanderHook.GetLocationUnlockMap(uid);
                List<string> unlockedNames = new List<string>();
                for (int i = 0; i < WanderHook.Locations.Length; i++)
                {
                    LocInfo loc = WanderHook.Locations[i];
                    bool unlocked;
                    if (unlockMap.TryGetValue(loc.BtnId, out unlocked) && unlocked)
                        unlockedNames.Add(loc.Name);
                }
                sb.AppendLine("  unlockedLocations=" + (unlockedNames.Count > 0 ? string.Join(",", unlockedNames.ToArray()) : "none") +
                              " (" + unlockedNames.Count + "/" + WanderHook.Locations.Length + ")");
            }
            else
            {
                sb.AppendLine("  cFormDevelop=INACTIVE");
            }
            return sb.ToString().TrimEnd();
        }

        static string ListEvents(string filter)
        {
            Component uid = WanderHook.FindActiveUIDevelop();
            if (uid == null) return "not in develop scene (cFormDevelop inactive)";

            EventCatalog.Load(false);
            LocInfo single = !string.IsNullOrEmpty(filter) ? WanderHook.FindLocByQuery(filter) : null;
            if (!string.IsNullOrEmpty(filter) && single == null)
                return "unknown location: " + filter;

            StringBuilder sb = new StringBuilder();
            Dictionary<int, bool> unlockMap = WanderHook.GetLocationUnlockMap(uid);
            int total = 0;
            for (int i = 0; i < WanderHook.Locations.Length; i++)
            {
                LocInfo loc = WanderHook.Locations[i];
                if (single != null && loc.IType != single.IType) continue;

                bool unlocked;
                if (!unlockMap.TryGetValue(loc.BtnId, out unlocked) || !unlocked)
                {
                    sb.AppendLine("[" + loc.Name + " iType=" + loc.IType + " btn=" + loc.BtnId + "] [未解锁]");
                    continue;
                }

                List<Candidate> cands = WanderHook.QueryCandidates(uid, loc.IType, false);
                total += cands.Count;
                sb.AppendLine("[" + loc.Name + " iType=" + loc.IType + " btn=" + loc.BtnId + "] (" + cands.Count + "):");
                for (int j = 0; j < cands.Count; j++)
                {
                    Candidate c = cands[j];
                    EventEntry m = c.Meta;
                    string tags = (m != null && m.Tags.Length > 0) ? (" [" + string.Join(",", m.Tags) + "]") : "";
                    string rem = c.IsPermanent ? " [长期有效]" : (" [剩" + c.RemainingRounds + "回合 截止:" + c.DeadlineText + "]");
                    string avs = (m != null && m.Avatars.Length > 0) ? (" av=" + string.Join(",", m.Avatars)) : "";
                    sb.AppendLine("  #" + c.EventId + " " + (m != null ? m.Title : "?") + rem + tags + avs);
                }
            }
            sb.Append("total=" + total + " eligible stroll events");
            return sb.ToString();
        }

        static string OpenCmd(string locQuery)
        {
            Component uid = WanderHook.FindActiveUIDevelop();
            if (uid == null) return "not in develop scene (cFormDevelop inactive)";
            if (WanderHook.IsUIDevelopBusy(uid)) return "UIDevelop is busy (on event or round end)";

            EventCatalog.Load(false);
            Dictionary<int, bool> unlockMap = WanderHook.GetLocationUnlockMap(uid);
            LocInfo target = null;
            List<Candidate> cands = null;

            if (!string.IsNullOrEmpty(locQuery))
            {
                target = WanderHook.FindLocByQuery(locQuery);
                if (target == null) return "unknown location: " + locQuery;
                bool unlocked;
                if (!unlockMap.TryGetValue(target.BtnId, out unlocked) || !unlocked)
                    return target.Name + " 尚未解锁（按当前游戏进程未开放）";
                cands = WanderHook.QueryCandidates(uid, target.IType, false);
                if (cands.Count == 0) return target.Name + " has 0 eligible events right now";
            }
            else
            {
                for (int i = 0; i < WanderHook.Locations.Length; i++)
                {
                    LocInfo loc = WanderHook.Locations[i];
                    bool unlocked;
                    if (!unlockMap.TryGetValue(loc.BtnId, out unlocked) || !unlocked) continue;
                    List<Candidate> lc = WanderHook.QueryCandidates(uid, loc.IType, false);
                    if (lc.Count > 0) { target = loc; cands = lc; break; }
                }
                if (target == null) return "no unlocked location has eligible stroll events right now";
            }

            PickerUI.Open(uid, target, cands);
            return "opened " + target.Name + " (" + cands.Count + " events)";
        }

        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("wander selftest " + DateTime.Now.ToString("HH:mm:ss"));

            EventCatalog.Load(true);
            bool catCountOk = EventCatalog.Count == 208;
            Check(sb, ref pass, ref warn, ref fail, "events.txt 条目完整（208条）", catCountOk,
                "loaded=" + EventCatalog.Count, false);

            int badAv = 0, badTitle = 0, qingsheng = 0, hardEnd = 0, affOnly = 0;
            int cntRoute = 0, cntHero = 0, cntCombo = 0, cntWarn = 0, cntAffTag = 0;
            foreach (EventEntry e in EventCatalog.AllEntries())
            {
                if (string.IsNullOrEmpty(e.Title)) badTitle++;
                if (e.Avatars == null || e.Avatars.Length < 1 || e.Avatars.Length > 4) badAv++;
                if (e.Tags != null)
                {
                    for (int i = 0; i < e.Tags.Length; i++)
                    {
                        if (e.Tags[i] == "情圣") qingsheng++;
                        TagKind tk = EventCatalog.ClassifyTag(e.Tags[i]);
                        if (tk == TagKind.Route) cntRoute++;
                        else if (tk == TagKind.Heroine) cntHero++;
                        else if (tk == TagKind.Combo) cntCombo++;
                        else if (tk == TagKind.Warning) cntWarn++;
                        else if (tk == TagKind.AffinityOnly) cntAffTag++;
                    }
                }
                if (e.IsHardEnding()) hardEnd++;
                else if (e.IsAffinityOnly()) affOnly++;
            }
            Check(sb, ref pass, ref warn, ref fail, "目录质量与5色标签分级校验",
                badTitle == 0 && badAv == 0 && qingsheng == 0 && hardEnd == 91 && affOnly == 8 &&
                cntRoute > 0 && cntHero > 0 && cntCombo > 0 && cntWarn > 0 && cntAffTag == 8,
                "hardEnding=" + hardEnd + " affOnly=" + affOnly +
                " (route=" + cntRoute + " hero=" + cntHero + " combo=" + cntCombo + " warn=" + cntWarn + " aff=" + cntAffTag + ")", false);

            string refNote;
            bool refOk = WanderHook.ResolveTypes(out refNote);
            Check(sb, ref pass, ref warn, ref fail, "UIDevelop/Game/UIEventListener 反射解析", refOk, refNote, false);

            bool calOk = WanderHook.FormatRoundDate(1) == "第一年九月初" &&
                         WanderHook.FormatRoundDate(12) == "第一年十一月上旬" &&
                         WanderHook.FormatRoundDate(180) == "第四年八月底";
            Check(sb, ref pass, ref warn, ref fail, "养成历法换算校验（1/12/180回合）", calOk,
                "R1=" + WanderHook.FormatRoundDate(1) + " R12=" + WanderHook.FormatRoundDate(12) + " R180=" + WanderHook.FormatRoundDate(180), false);

            bool bundleOk = EventCatalog.IsBundleReady();
            Texture2D sample = bundleOk ? EventCatalog.LoadQHead("100021_02") : null;
            Check(sb, ref pass, ref warn, ref fail, "DevelopQHead 头像实时加载",
                sample != null && sample.width > 0,
                sample != null ? ("100021_02 -> " + sample.width + "x" + sample.height) : "bundle not loaded yet (non-develop scene)",
                !bundleOk);

            Component uid = WanderHook.FindActiveUIDevelop();
            if (uid != null)
            {
                int restored = WanderHook.RestoreAll();
                WanderHook.Sync();
                int hooked = WanderHook.HookedCount;
                Check(sb, ref pass, ref warn, ref fail, "9处闲逛按钮挂钩往返（还原→重挂）",
                    hooked == 9, "restored=" + restored + " rehooked=" + hooked, false);

                Dictionary<int, bool> unlockMap = WanderHook.GetLocationUnlockMap(uid);
                Dictionary<int, bool> btnActive = WanderHook.ReadWanderButtonActiveMap(uid);
                List<string> diffs = new List<string>();
                int matchCount = 0;
                for (int i = 0; i < WanderHook.Locations.Length; i++)
                {
                    LocInfo loc = WanderHook.Locations[i];
                    bool u = false;
                    bool b = false;
                    unlockMap.TryGetValue(loc.BtnId, out u);
                    if (!btnActive.TryGetValue(loc.BtnId, out b))
                    {
                        diffs.Add(loc.Name + "(btnMissing)");
                    }
                    else if (u != b)
                    {
                        diffs.Add(loc.Name + "(status=" + u + ",btn=" + b + ")");
                    }
                    else
                    {
                        matchCount++;
                    }
                }
                Check(sb, ref pass, ref warn, ref fail, "9处地点解锁状态与原版按钮一致",
                    diffs.Count == 0,
                    diffs.Count == 0 ? ("match=" + matchCount + "/9") : ("mismatch: " + string.Join(", ", diffs.ToArray())),
                    false);
            }
            else
            {
                Check(sb, ref pass, ref warn, ref fail, "9处闲逛按钮挂钩往返",
                    false, "skipped (cFormDevelop inactive)", true);
                Check(sb, ref pass, ref warn, ref fail, "9处地点解锁状态与原版按钮一致",
                    false, "skipped (cFormDevelop inactive)", true);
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

        static float ParseFloat(string s, float fb)
        {
            float v;
            return float.TryParse(s, out v) ? v : fb;
        }
    }
}
