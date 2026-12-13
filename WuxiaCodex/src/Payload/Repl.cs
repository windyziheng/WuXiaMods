// Repl.cs - WuxiaCodex 调试、实机测试与自动化自检 REPL 扩展。
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class Repl
    {
        public static string Execute(string cmd)
        {
            return ReplCore.Execute(cmd);
        }

        public static string ModHelp()
        {
            return
                "  codex status            - 查看百科当前状态、路由、快照耗时与内存余量\n" +
                "  codex open [uri]        - 打开百科（可选 Deep-Link，如 codex://progress/art/60013）\n" +
                "  codex close             - 关闭百科浮窗\n" +
                "  codex nav <uri>         - 跳转任意三模块 Deep-Link URI\n" +
                "  codex back              - 沿历史栈返回上一步\n" +
                "  codex search <kw>       - 执行统一跨模块搜索（支持中文与简拼）\n" +
                "  codex scroll <dy>       - 滚动主内容区\n" +
                "  codex spoiler <0|1>     - 临时开关终局防剧透折叠\n" +
                "  codex snap              - 强制刷新并打印存档快照摘要与性能耗时\n" +
                "  codex selftest          - 全自动端到端校验（数据完整性/搜索/快照/三模块/内存）";
        }

        public static string ModCommand(string[] parts)
        {
            if (parts == null || parts.Length == 0 || !string.Equals(parts[0], "codex", StringComparison.OrdinalIgnoreCase))
                return null;
            string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
            string rest = "";
            if (parts.Length > 2)
            {
                StringBuilder rb = new StringBuilder();
                for (int i = 2; i < parts.Length; i++)
                {
                    if (i > 2) rb.Append(' ');
                    rb.Append(parts[i]);
                }
                rest = rb.ToString().Trim();
            }

            switch (sub)
            {
                case "":
                case "status":
                    return "WuxiaCodex open=" + CodexUI.IsOpen +
                           " uri=" + (CodexUI.CurrentRoute != null ? CodexUI.CurrentRoute.ToUri() : "") +
                           " renderMs=" + CodexUI.LastRenderMs.ToString("F2") +
                           " cfg=(" + Config.Summary() + ") " + MemProbe.Summary();

                case "open":
                    CodexUI.Open(string.IsNullOrEmpty(rest) ? null : rest);
                    return "OK open uri=" + CodexUI.CurrentRoute.ToUri() + " renderMs=" + CodexUI.LastRenderMs.ToString("F2");

                case "close":
                    CodexUI.Close();
                    return "OK closed";

                case "nav":
                    if (string.IsNullOrEmpty(rest)) return "ERR usage: codex nav <uri>";
                    CodexUI.Navigate(rest, true);
                    return "OK nav uri=" + CodexUI.CurrentRoute.ToUri() + " renderMs=" + CodexUI.LastRenderMs.ToString("F2");

                case "back":
                    CodexUI.GoBack();
                    return "OK back uri=" + CodexUI.CurrentRoute.ToUri();

                case "search":
                    CodexUI.Search(rest);
                    return "OK search q=" + rest + " renderMs=" + CodexUI.LastRenderMs.ToString("F2");

                case "scroll":
                    float dy = 240f;
                    float.TryParse(rest, out dy);
                    CodexUI.ScrollMain(dy);
                    return "OK scroll dy=" + dy + " maxY=" + CodexUI.MainMaxScrollY.ToString("F1");

                case "spoiler":
                    CodexUI.SpoilerOverride = (rest == "0" || rest == "off");
                    if (CodexUI.IsOpen) CodexUI.RefreshBody(false);
                    return "OK spoilerOverride=" + CodexUI.SpoilerOverride;

                case "snap":
                    SaveSnapshot s = SnapshotEngine.Get(true);
                    SaveSnapshot s2 = SnapshotEngine.Get(false); // 测指纹命中
                    return "hasSave=" + s.HasSave + " scene=" + s.SceneCode + "(" + s.SceneCn + ")" +
                           " round=" + s.Round + " (" + SaveSnapshot.RoundToCnDate(s.Round) + ")" +
                           " kofuRank=#" + s.KofuDisplayRank + "(official=" + s.KofuOfficialRank + ",score=" + s.KofuTotalScore + ",ahead=" + s.KofuAheadName + ")" +
                           " routines=" + s.RoutineLevels.Count + " neigongs=" + s.NeigongLevels.Count +
                           " abilityBooks=" + s.Abilities.Count + " martialBooks=" + s.MartialBooks.Count +
                           " chests=" + s.Chests.Count + " titles=" + s.Titles.Count +
                           " affCount=" + s.NpcAffinities.Count +
                           " captureMs=" + s.CaptureMs.ToString("F2") + "ms cacheHit=" + object.ReferenceEquals(s, s2);

                case "selftest":
                    return RunSelfTest();

                default:
                    return "ERR unknown subcommand: " + sub;
            }
        }

        static string RunSelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, fail = 0;

            // 1. 数据分片加载完整性（含第一部分武林通鉴原典数据包）
            int nSc = CodexData.Scenes().Count;
            int nMa = CodexData.MartialArts().Count;
            int nNg = CodexData.Neigongs().Count;
            int nEq = CodexData.Equips().Count;
            int nTa = CodexData.Tactics().Count;
            int nCh = CodexData.Chests().Count;
            int nAc = CodexData.Achievements().Count;
            int nRk = CodexData.KofuRanks().Count;
            int nWp = CodexData.TongjianWeapons().Count;
            int nRt = CodexData.TongjianRoutines().Count;
            int nNgAll = CodexData.TongjianNeigongs().Count;
            int nSt = CodexData.TongjianSects().Count;
            int nPs = CodexData.TongjianPersons().Count;
            int nCd = CodexData.Conditions().Count;
            int nAb = CodexData.AbilityBooks().Count;
            bool okData = nSc == 10 && nMa == 60 && nNg == 14 && nEq >= 208 && nTa == 14 && nCh == 111 && nAc == 164 &&
                          nRk == 113 && nWp >= 200 && nRt >= 180 && nNgAll >= 100 && nSt >= 20 && nPs >= 100 && nCd >= 300 && nAb >= 370;
            if (okData) pass++; else fail++;
            sb.AppendLine((okData ? "[PASS]" : "[FAIL]") + " DataPack: rank=" + nRk + " wp=" + nWp + " rt=" + nRt + " ng=" + nNgAll + " ab=" + nAb + " sect=" + nSt + " person=" + nPs + " cond=" + nCd);

            // 2. 快照引擎性能与指纹缓存命中
            SaveSnapshot s1 = SnapshotEngine.Get(true);
            SaveSnapshot s2 = SnapshotEngine.Get(false);
            bool okSnap = object.ReferenceEquals(s1, s2) && s1.CaptureMs < 50.0;
            if (okSnap) pass++; else fail++;
            sb.AppendLine((okSnap ? "[PASS]" : "[FAIL]") + " Snapshot: hasSave=" + s1.HasSave + " captureMs=" + s1.CaptureMs.ToString("F2") + "ms fpHit=" + object.ReferenceEquals(s1, s2));

            // 3. 统一搜索（中文 + 拼音简拼）
            List<SearchHit> hLm = CodexData.SearchAll("lm", s1);
            List<SearchHit> hHz = CodexData.SearchAll("杭州", s1);
            List<SearchHit> hMc = CodexData.SearchAll("zsmc", s1);
            bool okSearch = hLm.Count > 0 && hHz.Count > 0 && hMc.Count > 0;
            if (okSearch) pass++; else fail++;
            sb.AppendLine((okSearch ? "[PASS]" : "[FAIL]") + " Search: lm=" + hLm.Count + " 杭州=" + hHz.Count + " zsmc=" + hMc.Count);

            // 4. 四大模块 Deep-Link 打开与渲染压力检验（五字武林通鉴全篇章 + 人物详情 + 状态Buff + 进度/收集）
            string[] uris = new string[] {
                "codex://tongjian/rank",
                "codex://tongjian/player",
                "codex://tongjian/weapons",
                "codex://tongjian/martial",
                "codex://tongjian/neigong",
                "codex://tongjian/skills",
                "codex://tongjian/sects",
                "codex://tongjian/persons",
                "codex://tongjian/person/100014",
                "codex://tongjian/person/100001",
                "codex://guide/scene/hangzhou",
                "codex://guide/cond",
                "codex://progress/heroine",
                "codex://progress/art/60013",
                "codex://collect/ma"
            };
            double maxMs = 0;
            bool okNav = true;
            for (int i = 0; i < uris.Length; i++)
            {
                CodexUI.Open(uris[i]);
                if (CodexUI.LastRenderMs > maxMs) maxMs = CodexUI.LastRenderMs;
                if (!CodexUI.IsOpen) okNav = false;
            }
            if (okNav) pass++; else fail++;
            sb.AppendLine((okNav ? "[PASS]" : "[FAIL]") + " UI Nav(" + uris.Length + " routes): maxRenderMs=" + maxMs.ToString("F2") + "ms");

            // 5. 内存余量
            MemHeadroom hr = MemProbe.Poll(true);
            bool okMem = hr != MemHeadroom.Tight;
            if (okMem) pass++; else fail++;
            sb.AppendLine((okMem ? "[PASS]" : "[WARN]") + " Memory: " + MemProbe.Summary());

            sb.Append("SelfTest Summary: " + pass + " pass, " + fail + " fail");
            return sb.ToString();
        }
    }
}
