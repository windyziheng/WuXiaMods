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
                "  codex click <Node/Path> - 触发百科浮窗内控件点击事件\n" +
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
                    NavRoute parsedNav = CodexUI.ParseUri(rest);
                    if (parsedNav == null || string.IsNullOrEmpty(parsedNav.ToUri()))
                        return "ERR invalid uri: " + rest;
                    CodexUI.Navigate(rest, true);
                    return "OK nav uri=" + CodexUI.CurrentRoute.ToUri() + " renderMs=" + CodexUI.LastRenderMs.ToString("F2");

                case "back":
                    CodexUI.GoBack();
                    return "OK back uri=" + CodexUI.CurrentRoute.ToUri();

                case "click":
                    if (string.IsNullOrEmpty(rest)) return "ERR usage: codex click <Node/Path>";
                    GameObject targetGo = Ngui.FindUnder(CodexUI.RootTransform, rest);
                    if (targetGo == null) return "ERR no node: " + rest;
                    Ngui.Press(targetGo);
                    return "OK clicked " + rest;

                case "search":
                    CodexUI.Search(rest);
                    return "OK search q=" + rest + " renderMs=" + CodexUI.LastRenderMs.ToString("F2");

                case "scroll":
                    float dy = 240f;
                    float parsedDy;
                    if (!string.IsNullOrEmpty(rest) && float.TryParse(rest, out parsedDy))
                        dy = parsedDy;
                    CodexUI.ScrollMain(dy);
                    return "OK scroll dy=" + dy + " maxY=" + CodexUI.MainMaxScrollY.ToString("F1");

                case "spoiler":
                    CodexUI.SpoilerOverride = (rest == "0" || rest == "off");
                    if (CodexUI.IsOpen) CodexUI.RefreshBody(false);
                    return "OK spoilerOverride=" + CodexUI.SpoilerOverride;

                case "expand":
                    if (string.IsNullOrEmpty(rest) || rest == "none" || rest == "clear")
                        CodexRenderPart2.ClearHeroineExpanded();
                    else if (rest == "all")
                    {
                        CodexRenderPart2.SetCardExpanded("60013", true);
                        CodexRenderPart2.SetCardExpanded("mc_chain_1", true);
                        CodexRenderPart2.SetCardExpanded("mc_chain_2", true);
                        CodexRenderPart2.SetCardExpanded("mc_chain_3", true);
                        CodexRenderPart2.SetCardExpanded("mc_chain_4", true);
                        CodexRenderPart2.SetCardExpanded("mengzhu", true);
                        CodexRenderPart2.SetCardExpanded("tianwang", true);
                        CodexRenderPart2.SetCardExpanded("longwang", true);
                        CodexRenderPart2.SetCardExpanded("dongchang", true);
                        CodexRenderPart2.SetCardExpanded("dazhong", true);
                        CodexRenderPart2.SetCardExpanded("yacha", true);
                        CodexRenderPart2.SetCardExpanded("special_beggar", true);
                    }
                    else
                    {
                        string[] ids = rest.Split(',');
                        for (int ii = 0; ii < ids.Length; ii++)
                        {
                            string idTok = ids[ii].Trim();
                            if (idTok.Length > 0) CodexRenderPart2.SetCardExpanded(idTok, true);
                        }
                    }
                    if (CodexUI.IsOpen) CodexUI.RefreshBodyKeepScroll();
                    return "OK expand=" + (string.IsNullOrEmpty(rest) ? "none" : rest);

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
            bool wasOpen = CodexUI.IsOpen;

            // 1. 数据分片加载完整性（含第一部分武林通鉴原典数据包 + 天书关键真值 + 人物去重）
            int nSc = CodexData.Scenes().Count;
            int nMa = CodexData.MartialArts().Count;
            int nNg = CodexData.Neigongs().Count;
            int nEq = CodexData.Equips().Count;
            List<TacticInfo> tactics = CodexData.Tactics();
            int nTa = tactics.Count;
            int nCh = CodexData.Chests().Count;
            int nAc = CodexData.Achievements().Count;
            int nRk = CodexData.KofuRanks().Count;
            int nWp = CodexData.TongjianWeapons().Count;
            int nRt = CodexData.TongjianRoutines().Count;
            int nNgAll = CodexData.TongjianNeigongs().Count;
            int nSt = CodexData.TongjianSects().Count;
            List<TongjianPersonInfo> persons = CodexData.TongjianPersons();
            int nPs = persons.Count;
            int nCd = CodexData.Conditions().Count;
            int nAb = CodexData.AbilityBooks().Count;

            int dupPs = 0;
            HashSet<int> seenNpc = new HashSet<int>();
            for (int i = 0; i < persons.Count; i++)
                if (!seenNpc.Add(persons[i].NpcId)) dupPs++;

            TacticInfo t12009 = null, t12011 = null, t12012 = null, t12014 = null;
            for (int i = 0; i < tactics.Count; i++)
            {
                TacticInfo ti = tactics[i];
                if (ti.Id == 12009) t12009 = ti;
                else if (ti.Id == 12011) t12011 = ti;
                else if (ti.Id == 12012) t12012 = ti;
                else if (ti.Id == 12014) t12014 = ti;
            }
            bool okTactics = t12009 != null && t12009.UnlockText.IndexOf("打铁", StringComparison.Ordinal) >= 0 &&
                             t12009.UnlockText.IndexOf("6002109", StringComparison.Ordinal) < 0 &&
                             t12011 != null && t12011.UnlockText.IndexOf("绘画", StringComparison.Ordinal) >= 0 &&
                             t12012 != null && t12012.UnlockText.IndexOf("采药", StringComparison.Ordinal) >= 0 &&
                                               t12012.UnlockText.IndexOf("医术", StringComparison.Ordinal) >= 0 &&
                             t12014 != null && t12014.UnlockText.IndexOf("不触发", StringComparison.Ordinal) >= 0 &&
                                               t12014.UnlockText.IndexOf("原版异常", StringComparison.Ordinal) >= 0;

            bool okData = nSc == 11 && nMa == 60 && nNg == 14 && nEq >= 208 && nTa == 14 && nCh == 111 && nAc == 164 &&
                          nRk == 113 && nWp >= 200 && nRt >= 210 && nNgAll >= 130 && nSt >= 20 && nPs == 128 &&
                          dupPs == 0 && okTactics && nCd >= 300 && nAb >= 370;

            SceneInfo lySc = CodexData.FindScene("luoyang");
            SceneInfo hzSc = CodexData.FindScene("hangzhou");
            SceneInfo dkSc = CodexData.FindScene("dukang");
            bool okSubScenes = lySc != null && hzSc != null && dkSc != null &&
                               CodexData.FindScene("end_dongchang") != null && CodexData.FindScene("end_dazhong") != null;
            if (okSubScenes)
            {
                bool hasM03 = false, hasM25 = false, hasM28 = false, dkP1 = false, dkP2 = false, hzNoCut = true;
                for (int i = 0; i < lySc.Steps.Count; i++) if (lySc.Steps[i].SubScene == "M0003") hasM03 = true;
                for (int i = 0; i < hzSc.Steps.Count; i++)
                {
                    if (hzSc.Steps[i].SubScene == "M0025") hasM25 = true;
                    if (hzSc.Steps[i].SubScene == "M0028") hasM28 = true;
                    if (hzSc.Steps[i].Title.IndexOf("金风镖局护院", StringComparison.Ordinal) >= 0 ||
                        hzSc.Steps[i].FlagId.IndexOf("300226", StringComparison.Ordinal) >= 0) hzNoCut = false;
                }
                for (int i = 0; i < dkSc.Steps.Count; i++)
                {
                    if (dkSc.Steps[i].Priority == 1) dkP1 = true;
                    if (dkSc.Steps[i].Priority == 2) dkP2 = true;
                }
                okSubScenes = hasM03 && hasM25 && hasM28 && dkP1 && dkP2 && hzNoCut;
            }

            ProgressSummaryBanner endBanner;
            List<ProgressCard> endCards = ProgressEvaluator.EvalEndings(SnapshotEngine.Get(false), out endBanner);
            bool okEndings = endCards.Count == 7;
            if (okEndings)
            {
                bool hasTwKey = false, hasLwKey = false, hasDcKey = false, hasDzKey = false, hasYcKey = false, hasBegKey = false;
                for (int i = 0; i < endCards.Count; i++)
                {
                    ProgressCard ec = endCards[i];
                    if (ec.HeroineSteps == null || ec.HeroineSteps.Count < 4) okEndings = false;
                    StringBuilder esb = new StringBuilder();
                    for (int ci = 0; ci < ec.Conds.Count; ci++) esb.Append(ec.Conds[ci].Label).Append(ec.Conds[ci].ValueText);
                    for (int si = 0; si < ec.HeroineSteps.Count; si++) esb.Append(ec.HeroineSteps[si].StepId).Append(ec.HeroineSteps[si].ReqSummary);
                    string etxt = esb.ToString();
                    if (ec.Id == "tianwang") hasTwKey = etxt.IndexOf("9009682", StringComparison.Ordinal) >= 0 && etxt.IndexOf("10013002", StringComparison.Ordinal) >= 0 && etxt.IndexOf("未走沈澜护花", StringComparison.Ordinal) >= 0 && etxt.IndexOf("7910027", StringComparison.Ordinal) < 0;
                    else if (ec.Id == "longwang") hasLwKey = etxt.IndexOf("2115016", StringComparison.Ordinal) >= 0 && etxt.IndexOf("10016003", StringComparison.Ordinal) >= 0;
                    else if (ec.Id == "dongchang") hasDcKey = etxt.IndexOf("9010103", StringComparison.Ordinal) >= 0 && etxt.IndexOf("10013004", StringComparison.Ordinal) >= 0;
                    else if (ec.Id == "dazhong") hasDzKey = etxt.IndexOf("9010103", StringComparison.Ordinal) >= 0 && etxt.IndexOf("7900014", StringComparison.Ordinal) >= 0;
                    else if (ec.Id == "yacha") hasYcKey = etxt.IndexOf("7800041", StringComparison.Ordinal) >= 0 && etxt.IndexOf("7800037", StringComparison.Ordinal) < 0;
                    else if (ec.Id == "special_beggar") hasBegKey = etxt.IndexOf("13", StringComparison.Ordinal) >= 0 && etxt.IndexOf("iChildEndPlay", StringComparison.Ordinal) >= 0;
                }
                okEndings = okEndings && hasTwKey && hasLwKey && hasDcKey && hasDzKey && hasYcKey && hasBegKey;
            }

            // 1a. 主角内功每次练功提升 + 全 14 红颜事件明细校验
            List<NeigongInfo> ngList = CodexData.Neigongs();
            bool okNgGain = ngList.Count == 14;
            Dictionary<int, NeigongInfo> ngMap = new Dictionary<int, NeigongInfo>();
            for (int i = 0; i < ngList.Count; i++)
            {
                ngMap[ngList[i].Id] = ngList[i];
                if (string.IsNullOrEmpty(ngList[i].TrainGain) || ngList[i].TrainGain.IndexOf("总增", StringComparison.Ordinal) >= 0)
                    okNgGain = false;
            }
            NeigongInfo ng1, ng4, ng8, ng14;
            if (!ngMap.TryGetValue(60001, out ng1) || ng1.TrainGain.IndexOf("气血+60", StringComparison.Ordinal) < 0) okNgGain = false;
            if (!ngMap.TryGetValue(60004, out ng4) || ng4.TrainGain.IndexOf("轻功经验+1500", StringComparison.Ordinal) < 0) okNgGain = false;
            if (!ngMap.TryGetValue(60008, out ng8) || ng8.TrainGain.IndexOf("毒术+4", StringComparison.Ordinal) < 0) okNgGain = false;
            if (!ngMap.TryGetValue(60014, out ng14) || ng14.TrainGain.IndexOf("气血+100", StringComparison.Ordinal) < 0) okNgGain = false;

            CodexRenderPart2.ClearHeroineExpanded();
            List<HeroineEventDef> hEv = CodexData.HeroineEvents();
            ProgressSummaryBanner hBanner;
            List<ProgressCard> hCards = ProgressEvaluator.EvalHeroines(SnapshotEngine.Get(false), out hBanner);
            bool okHeroineEv = hEv.Count >= 80 && hCards.Count == 14;
            bool okHeroineFold = hCards.Count == 14;
            for (int i = 0; i < hCards.Count; i++)
            {
                ProgressCard hc = hCards[i];
                if (hc.HeroineSteps == null || hc.HeroineSteps.Count == 0) okHeroineEv = false;
                int pick = CodexRenderPart2.PickCollapsedStepIndex(hc);
                if (pick < 0 || pick >= hc.HeroineSteps.Count || CodexRenderPart2.IsHeroineExpanded(hc.Id))
                    okHeroineFold = false;
            }
            ProgressSummaryBanner aBanner;
            List<ProgressCard> aCards = ProgressEvaluator.EvalKeyArts(SnapshotEngine.Get(false), out aBanner);
            bool okPixie = false, okLingbo = false;
            for (int i = 0; i < aCards.Count; i++)
            {
                ProgressCard ac = aCards[i];
                if (ac.Id == "70052" && ac.Conds != null && ac.Conds.Count >= 6)
                {
                    bool has9403Lbl = false, hasQiujianLbl = false, noRawIds = true;
                    for (int ci = 0; ci < ac.Conds.Count; ci++)
                    {
                        string lbl = ac.Conds[ci].Label;
                        if (lbl.IndexOf("劝齐丽", StringComparison.Ordinal) >= 0) has9403Lbl = true;
                        if (lbl.IndexOf("斑驳牢房", StringComparison.Ordinal) >= 0) hasQiujianLbl = true;
                        if (lbl.IndexOf("9009403", StringComparison.Ordinal) >= 0 || lbl.IndexOf("7920029", StringComparison.Ordinal) >= 0)
                            noRawIds = false;
                    }
                    okPixie = has9403Lbl && hasQiujianLbl && noRawIds;
                }
                else if (ac.Id == "60013" && ac.HeroineSteps != null && ac.HeroineSteps.Count == 12 && !CodexRenderPart2.IsHeroineExpanded("60013"))
                {
                    int pickLb = CodexRenderPart2.PickCollapsedStepIndex(ac);
                    StringBuilder lbAllTxt = new StringBuilder();
                    for (int si = 0; si < ac.HeroineSteps.Count; si++)
                        lbAllTxt.Append(ac.HeroineSteps[si].Title).Append(ac.HeroineSteps[si].ReqSummary).Append(ac.HeroineSteps[si].ConflictText);
                    string lbStr = lbAllTxt.ToString();
                    okLingbo = pickLb >= 0 && pickLb < 12 &&
                        lbStr.IndexOf("桃花扇", StringComparison.Ordinal) >= 0 &&
                        lbStr.IndexOf("分牠一口", StringComparison.Ordinal) >= 0 &&
                        lbStr.IndexOf("小无相功", StringComparison.Ordinal) >= 0 &&
                        lbStr.IndexOf("药王神针", StringComparison.Ordinal) >= 0 &&
                        lbStr.IndexOf("悲欢离合曲", StringComparison.Ordinal) >= 0 &&
                        lbStr.IndexOf("忘忧汇合前置", StringComparison.Ordinal) < 0;
                }
            }

            ProgressSummaryBanner mcBanner;
            List<ProgressCard> mcCards = ProgressEvaluator.EvalMengchang(SnapshotEngine.Get(false), false, out mcBanner);
            int mcChains = 0, mcNpcs = 0, mcChain1Steps = 0;
            bool okMcMeet = true, okMcChains = true;
            StringBuilder mcChain1Txt = new StringBuilder();
            for (int i = 0; i < mcCards.Count; i++)
            {
                ProgressCard mc = mcCards[i];
                if (mc.HeroineSteps != null && mc.HeroineSteps.Count >= 2)
                {
                    mcChains++;
                    if (CodexRenderPart2.IsHeroineExpanded(mc.Id) || CodexRenderPart2.PickCollapsedStepIndex(mc) < 0)
                        okMcChains = false;
                    if (mc.Id == "mc_chain_1")
                    {
                        mcChain1Steps = mc.HeroineSteps.Count;
                        for (int si = 0; si < mc.HeroineSteps.Count; si++)
                            mcChain1Txt.Append(mc.HeroineSteps[si].StepId).Append(mc.HeroineSteps[si].Title);
                    }
                }
                else if (mc.NpcId > 0)
                {
                    mcNpcs++;
                    if (string.IsNullOrEmpty(mc.MeetGuide)) okMcMeet = false;
                }
            }
            string mc1s = mcChain1Txt.ToString();
            bool okMengchang = mcChains == 4 && mcNpcs == 15 && mcChain1Steps == 8 && okMcChains && okMcMeet &&
                mc1s.IndexOf("9010005", StringComparison.Ordinal) >= 0 &&
                mc1s.IndexOf("8004041", StringComparison.Ordinal) >= 0 &&
                mc1s.IndexOf("7900003", StringComparison.Ordinal) >= 0 &&
                mc1s.IndexOf("M00180005", StringComparison.Ordinal) >= 0 &&
                mc1s.IndexOf("10016002", StringComparison.Ordinal) >= 0;

            List<CompanionInfo> comps = CodexData.Companions();
            bool hasEndYanyu = false, hasLaoEr = false, hasTempShiyi = false, hasOldYanyu = false;
            for (int i = 0; i < comps.Count; i++)
            {
                int cid = comps[i].CharId;
                if (cid == 10029903) hasEndYanyu = true;
                else if (cid == 91000402) hasLaoEr = true;
                else if (cid == 10006603) hasTempShiyi = true;
                else if (cid == 10029902) hasOldYanyu = true;
            }
            bool okComp = comps.Count == 36 && hasEndYanyu && hasLaoEr && !hasTempShiyi && !hasOldYanyu;

            // 1c. 神兵状态效果与全通鉴无省略校验
            List<TongjianWeaponInfo> wpList = CodexData.TongjianWeapons();
            int wpWithCond = 0;
            bool okWpCond = true, has600025 = false, has600024 = false, has600032 = false, has600010 = false, has600053 = false, has680015 = false;
            for (int i = 0; i < wpList.Count; i++)
            {
                TongjianWeaponInfo wp = wpList[i];
                if (!string.IsNullOrEmpty(wp.CondEffects)) wpWithCond++;
                if (wp.ItemId > 0 && ((wp.Comment != null && (wp.Comment.IndexOf("…", StringComparison.Ordinal) >= 0 || wp.Comment.IndexOf("...", StringComparison.Ordinal) >= 0))))
                    okWpCond = false;
                if (wp.ItemId == 600025)
                    has600025 = wp.CondEffects.IndexOf("通幽洞冥", StringComparison.Ordinal) >= 0 && wp.CondEffects.IndexOf("减伤10%", StringComparison.Ordinal) >= 0;
                else if (wp.ItemId == 600024)
                    has600024 = wp.CondEffects.IndexOf("睥睨天下", StringComparison.Ordinal) >= 0 && wp.CondEffects.IndexOf("暴击提升20%", StringComparison.Ordinal) >= 0;
                else if (wp.ItemId == 600032)
                    has600032 = wp.CondEffects.IndexOf("天火之力", StringComparison.Ordinal) >= 0 && wp.CondEffects.IndexOf("晕眩", StringComparison.Ordinal) >= 0;
                else if (wp.ItemId == 600010)
                    has600010 = wp.CondEffects.IndexOf("中毒", StringComparison.Ordinal) >= 0 && wp.CondEffects.IndexOf("持续5回合", StringComparison.Ordinal) >= 0;
                else if (wp.ItemId == 600053)
                    has600053 = wp.CondEffects.IndexOf("连斩", StringComparison.Ordinal) >= 0;
                else if (wp.ItemId == 680015)
                    has680015 = wp.CondEffects.IndexOf("醉意‧醉生梦死", StringComparison.Ordinal) >= 0 &&
                                wp.CondEffects.IndexOf("20%", StringComparison.Ordinal) >= 0 &&
                                wp.Comment.IndexOf("举杯销愁愁更愁", StringComparison.Ordinal) >= 0;
            }
            okWpCond = okWpCond && wpWithCond >= 125 && has600025 && has600024 && has600032 && has600010 && has600053 && has680015;

            List<KofuRankInfo> rkList = CodexData.KofuRanks();
            bool okRankFull = false;
            for (int i = 0; i < rkList.Count; i++)
            {
                if (rkList[i].NpcId == 100093)
                {
                    okRankFull = rkList[i].Intro.IndexOf("屈从于强者", StringComparison.Ordinal) >= 0 &&
                                 rkList[i].Intro.IndexOf("…", StringComparison.Ordinal) < 0;
                    break;
                }
            }

            bool okAuditClean = true;
            SceneInfo scHz = CodexData.FindScene("hangzhou");
            SceneInfo scLy = CodexData.FindScene("luoyang");
            SceneInfo scCd = CodexData.FindScene("chengdu");
            SceneInfo scAn = CodexData.FindScene("end_animals");
            SceneInfo scMz = CodexData.FindScene("end_mengzhu");
            if (scHz == null || scLy == null || scCd == null || scAn == null || scMz == null ||
                scCd.Steps.Count != 16 || scAn.Steps.Count != 5)
                okAuditClean = false;
            else
            {
                bool hzHasWudian = false, hzHasBaozi = false, hzHasZichi = false, hzHasSong = false;
                for (int i = 0; i < scHz.Steps.Count; i++)
                {
                    string title = scHz.Steps[i].Title ?? "";
                    string flag = scHz.Steps[i].FlagId ?? "";
                    string detail = scHz.Steps[i].Detail ?? "";
                    if (title.IndexOf("李微之", StringComparison.Ordinal) >= 0 || title.IndexOf("李徽之", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    if (flag.IndexOf("M00130006", StringComparison.Ordinal) >= 0 || flag.IndexOf("M00130007", StringComparison.Ordinal) >= 0 ||
                        flag.IndexOf("M00130008", StringComparison.Ordinal) >= 0 || flag.IndexOf("M00130414", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    if (detail.IndexOf("2-3-1-2-1", StringComparison.Ordinal) >= 0 || detail.IndexOf("2 - 3 - 1 - 2 - 1", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    string full = title + "\n" + detail;
                    if (full.IndexOf("无颠大师", StringComparison.Ordinal) >= 0) hzHasWudian = true;
                    if (full.IndexOf("15:14~16:14", StringComparison.Ordinal) >= 0) hzHasBaozi = true;
                    if (full.IndexOf("13:00~18:00", StringComparison.Ordinal) >= 0) hzHasZichi = true;
                    if (full.IndexOf("11:00~15:00", StringComparison.Ordinal) >= 0) hzHasSong = true;
                }
                if (!hzHasWudian || !hzHasBaozi || !hzHasZichi || !hzHasSong) okAuditClean = false;

                bool lyHasTianshanWin = false, lyHasWudangWin = false;
                for (int i = 0; i < scLy.Steps.Count; i++)
                {
                    string title = scLy.Steps[i].Title ?? "";
                    string flag = scLy.Steps[i].FlagId ?? "";
                    string detail = scLy.Steps[i].Detail ?? "";
                    if (title.IndexOf("问佛", StringComparison.Ordinal) >= 0 || title.IndexOf("铜矿", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    if (flag.IndexOf("M00011014", StringComparison.Ordinal) >= 0 || flag.IndexOf("M00010038", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    if (detail.IndexOf("答对5题", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    string full = title + "\n" + detail;
                    if (full.IndexOf("15:12~17:00", StringComparison.Ordinal) >= 0) lyHasTianshanWin = true;
                    if (full.IndexOf("13:20~17:50", StringComparison.Ordinal) >= 0) lyHasWudangWin = true;
                }
                if (!lyHasTianshanWin || !lyHasWudangWin) okAuditClean = false;

                bool cdStoryteller = false, cdTaoke = false;
                for (int i = 0; i < scCd.Steps.Count; i++)
                {
                    string title = scCd.Steps[i].Title ?? "";
                    string flag = scCd.Steps[i].FlagId ?? "";
                    string detail = scCd.Steps[i].Detail ?? "";
                    if (title.IndexOf("夏侯非", StringComparison.Ordinal) >= 0 || title.IndexOf("夫妻肺片", StringComparison.Ordinal) >= 0 ||
                        title.IndexOf("木牛流马", StringComparison.Ordinal) >= 0 || title.IndexOf("毒龙教", StringComparison.Ordinal) >= 0 ||
                        title.IndexOf("猪肝粥", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    if (flag.IndexOf("M00190021", StringComparison.Ordinal) >= 0 || flag.IndexOf("M00190035", StringComparison.Ordinal) >= 0 ||
                        flag.IndexOf("M00190031", StringComparison.Ordinal) >= 0 || flag.IndexOf("M00190061", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    if (detail.IndexOf("猪肝粥", StringComparison.Ordinal) >= 0 || detail.IndexOf("阿黑", StringComparison.Ordinal) >= 0)
                        okAuditClean = false;
                    string full = title + "\n" + detail;
                    if (full.IndexOf("说书人", StringComparison.Ordinal) >= 0 && full.IndexOf("西方极乐", StringComparison.Ordinal) >= 0)
                        cdStoryteller = true;
                    if (full.IndexOf("饕客", StringComparison.Ordinal) >= 0 && full.IndexOf("7~15:30", StringComparison.Ordinal) >= 0)
                        cdTaoke = true;
                }
                if (!cdStoryteller || !cdTaoke) okAuditClean = false;

                bool anMutex = false;
                for (int i = 0; i < scAn.Steps.Count; i++)
                {
                    string title = scAn.Steps[i].Title ?? "";
                    string detail = scAn.Steps[i].Detail ?? "";
                    string full = title + "\n" + detail;
                    if (full.IndexOf("阿黑", StringComparison.Ordinal) >= 0) okAuditClean = false;
                    if (full.IndexOf("互斥", StringComparison.Ordinal) >= 0 && full.IndexOf("九阳神功", StringComparison.Ordinal) >= 0)
                        anMutex = true;
                }
                if (!anMutex) okAuditClean = false;

                bool mzSnowCoat = false;
                for (int i = 0; i < scMz.Steps.Count; i++)
                {
                    string full = (scMz.Steps[i].Title ?? "") + "\n" + (scMz.Steps[i].Detail ?? "");
                    if (full.IndexOf("雪狼大衣", StringComparison.Ordinal) >= 0 &&
                        full.IndexOf("银雪狼皮", StringComparison.Ordinal) >= 0 &&
                        full.IndexOf("互斥", StringComparison.Ordinal) >= 0)
                        mzSnowCoat = true;
                }
                if (!mzSnowCoat) okAuditClean = false;
            }
            List<RefGuideInfo> refs = CodexData.RefGuides();
            bool qaFound = false;
            for (int i = 0; i < refs.Count; i++)
            {
                if (refs[i].Id == "qa_answers")
                {
                    qaFound = true;
                    string joined = string.Join("\n", refs[i].Paragraphs);
                    if (joined.IndexOf("灵相", StringComparison.Ordinal) >= 0 ||
                        joined.IndexOf("杭州·李微之", StringComparison.Ordinal) >= 0 ||
                        joined.IndexOf("2 - 3 - 1 - 2 - 1", StringComparison.Ordinal) >= 0 ||
                        joined.IndexOf("13~18点", StringComparison.Ordinal) < 0)
                        okAuditClean = false;
                    break;
                }
            }
            if (!qaFound) okAuditClean = false;
            bool ok60014Card = false;
            for (int i = 0; i < aCards.Count; i++)
            {
                if (aCards[i].Id == "60014")
                {
                    string sum = aCards[i].Summary ?? "";
                    ok60014Card = sum.IndexOf("雪狼大衣", StringComparison.Ordinal) >= 0 &&
                                  sum.IndexOf("怪鲶鱼", StringComparison.Ordinal) < 0;
                    break;
                }
            }
            if (!ok60014Card) okAuditClean = false;

            okData = okData && okSubScenes && okEndings && okNgGain && okHeroineEv && okHeroineFold && okPixie && okLingbo && okMengchang && okComp && okWpCond && okRankFull && okAuditClean;
            if (okData) pass++; else fail++;
            sb.AppendLine((okData ? "[PASS]" : "[FAIL]") + " DataPack: sc=" + nSc + "(sub=" + okSubScenes + ",end=" + okEndings + ",audit=" + okAuditClean + ") rank=" + nRk + "(rkFull=" + okRankFull + ") wp=" + nWp + "(cond=" + wpWithCond + ",ok=" + okWpCond + ") rt=" + nRt + " ng=" + nNgAll + " ab=" + nAb + " sect=" + nSt + " person=" + nPs + "(dup=" + dupPs + ") tactics=" + okTactics + " cond=" + nCd + " ngGain=" + okNgGain + " hEv=" + hEv.Count + "(" + okHeroineEv + ") hFold=" + okHeroineFold + " pixie=" + okPixie + " lingbo=" + okLingbo + " mengchang=" + okMengchang + " comp=" + comps.Count + "(" + okComp + ")");

            // 1b. 少年英雄会文考 125 题真值与解析校验
            List<HeroQuizInfo> hq = CodexData.HeroQuiz();
            int hqLive = 0, hqBad = 0;
            for (int i = 0; i < hq.Count; i++)
            {
                HeroQuizInfo q = hq[i];
                if (q.LiveLoaded) hqLive++;
                if (q.Options == null || q.Options.Length != 4 || q.CorrectIndex < 0 || q.CorrectIndex > 3 ||
                    string.IsNullOrEmpty(q.Question) || string.IsNullOrEmpty(q.Analysis))
                    hqBad++;
            }
            bool okQuiz = hq.Count == 125 && hqLive == 125 && hqBad == 0;
            if (okQuiz) pass++; else fail++;
            sb.AppendLine((okQuiz ? "[PASS]" : "[FAIL]") + " HeroQuiz: count=" + hq.Count + " liveLoaded=" + hqLive + " bad=" + hqBad);

            // 2. 快照引擎性能与指纹缓存命中
            SaveSnapshot s1 = SnapshotEngine.Get(true);
            SaveSnapshot s2 = SnapshotEngine.Get(false);
            bool okSnap = object.ReferenceEquals(s1, s2) && s1.CaptureMs < 50.0;
            if (okSnap) pass++; else fail++;
            sb.AppendLine((okSnap ? "[PASS]" : "[FAIL]") + " Snapshot: hasSave=" + s1.HasSave + " captureMs=" + s1.CaptureMs.ToString("F2") + "ms fpHit=" + object.ReferenceEquals(s1, s2));

            // 3. 统一搜索（中文 + 拼音简拼 + 文考题搜索）
            List<SearchHit> hLm = CodexData.SearchAll("lm", s1);
            List<SearchHit> hHz = CodexData.SearchAll("杭州", s1);
            List<SearchHit> hMc = CodexData.SearchAll("zsmc", s1);
            List<SearchHit> hQz = CodexData.SearchAll("我哪知道", s1);
            List<SearchHit> hQb = CodexData.SearchAll("七星镖阵", s1);
            List<SearchHit> h36 = CodexData.SearchAll("367", s1);
            List<SearchHit> hTydm = CodexData.SearchAll("通幽洞冥", s1);
            bool hitYmj = false;
            for (int i = 0; i < hTydm.Count; i++)
                if (hTydm[i].Title == "幽冥剑") { hitYmj = true; break; }
            bool okSearch = hLm.Count > 0 && hHz.Count > 0 && hMc.Count > 0 && hQz.Count > 0 && hQb.Count > 0 && h36.Count > 0 && hitYmj;
            if (okSearch) pass++; else fail++;
            sb.AppendLine((okSearch ? "[PASS]" : "[FAIL]") + " Search: lm=" + hLm.Count + " 杭州=" + hHz.Count + " zsmc=" + hMc.Count + " 我哪知道=" + hQz.Count + " 七星镖阵=" + hQb.Count + " 367=" + h36.Count + " 通幽洞冥->幽冥剑=" + hitYmj);

            // 4. 四大模块 Deep-Link 打开与渲染压力检验（五字武林通鉴全篇章 + 英雄会文考 + 人物详情 + 状态Buff + 进度/收集）
            string[] uris = new string[] {
                "codex://tongjian/rank",
                "codex://tongjian/player",
                "codex://tongjian/weapons",
                "codex://tongjian/weapons?filter=:剑",
                "codex://tongjian/martial",
                "codex://tongjian/martial?filter=rt_player:剑法",
                "codex://tongjian/neigong",
                "codex://tongjian/skills",
                "codex://tongjian/sects",
                "codex://tongjian/persons",
                "codex://tongjian/person/100014",
                "codex://tongjian/person/100001",
                "codex://guide/scene/hangzhou",
                "codex://guide/scene/luoyang?filter=M0003",
                "codex://guide/scene/hangzhou?filter=M0025",
                "codex://guide/scene/hangzhou?filter=M0028",
                "codex://guide/scene/chengdu",
                "codex://guide/scene/end_animals",
                "codex://guide/scene/end_dongchang",
                "codex://guide/scene/end_dazhong",
                "codex://guide/quiz",
                "codex://guide/quiz/107",
                "codex://guide/cond",
                "codex://progress/ending",
                "codex://progress/heroine",
                "codex://progress/heroine/100061",
                "codex://progress/art/60013",
                "codex://progress/art/60014",
                "codex://progress/art/70052",
                "codex://progress/tactic",
                "codex://progress/combo",
                "codex://collect/ma",
                "codex://collect/ma?filter=:剑法",
                "codex://collect/ng",
                "codex://collect/ng?filter=:养成奇遇",
                "codex://collect/eq?filter=:暗器",
                "codex://collect/comp"
            };
            double maxMs = 0;
            bool okNav = true;
            string navFailDetail = "";
            for (int i = 0; i < uris.Length; i++)
            {
                NavRoute exp = CodexUI.ParseUri(uris[i]);
                CodexUI.Open(uris[i]);
                if (CodexUI.LastRenderMs > maxMs) maxMs = CodexUI.LastRenderMs;
                NavRoute cur = CodexUI.CurrentRoute;
                bool matched = CodexUI.IsOpen && cur != null && exp != null &&
                               cur.Module == exp.Module &&
                               string.Equals(cur.SubKey, exp.SubKey, StringComparison.OrdinalIgnoreCase) &&
                               (string.IsNullOrEmpty(exp.Filter) || string.Equals(cur.Filter, exp.Filter, StringComparison.OrdinalIgnoreCase));
                if (!matched)
                {
                    okNav = false;
                    navFailDetail += " [" + uris[i] + "->" + (cur != null ? cur.ToUri() : "null") + "]";
                }
            }
            if (okNav) pass++; else fail++;
            sb.AppendLine((okNav ? "[PASS]" : "[FAIL]") + " UI Nav(" + uris.Length + " routes): maxRenderMs=" + maxMs.ToString("F2") + "ms" + navFailDetail);

            // 5. 内存余量
            MemHeadroom hr = MemProbe.Poll(true);
            bool okMem = hr != MemHeadroom.Tight;
            if (okMem) pass++; else fail++;
            sb.AppendLine((okMem ? "[PASS]" : "[WARN]") + " Memory: " + MemProbe.Summary());

            if (!wasOpen && CodexUI.IsOpen) CodexUI.Close();

            sb.Append("SelfTest Summary: " + pass + " pass, " + fail + " fail");
            return sb.ToString();
        }
    }
}
