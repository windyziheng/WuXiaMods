// CodexRenderRank.cs - 第一部分「武林通鉴 · 武林高手榜」一张表直览（与原版完全互通）。
//
// 布局规范：
//   * 整张总榜不拆分多页，一张表一镜到底滚动浏览（支持一键「定位主角」瞬间滚至主角所在行）
//   * 武林前十（#1~#10）独占整行全宽尊荣卡：
//       - 前三名（#1 状元金 / #2 榜眼银 / #3 探花铜）
//       - #4~#10 武林前十（青玉高亮全宽卡）
//       - 主角进入前十时自然独占整行全宽（翡翠鎏金「主角 · 武林前十/前三/天下第一」）
//   * 其余上榜高手（#11 及以后，包含十名之外的主角）采用双列紧凑排版（两个一行，消除残行空缺）：
//       - 主角位于 #11 及以后时仍享有翡翠鎏金双层边框、鎏金名次章与实时分差高亮
//   * 人物头像统一加载游戏内置写实立绘（BigHead 优先 + MapHead 兜底）
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderRank
    {
        static readonly Color Rank1Bg = new Color(0.18f, 0.14f, 0.04f, 0.94f);
        static readonly Color Rank1Bd = new Color(0.98f, 0.84f, 0.36f, 1.00f);
        static readonly Color Rank1Tx = new Color(1.00f, 0.94f, 0.68f, 1.00f);

        static readonly Color Rank2Bg = new Color(0.10f, 0.14f, 0.17f, 0.93f);
        static readonly Color Rank2Bd = new Color(0.76f, 0.86f, 0.92f, 0.96f);
        static readonly Color Rank2Tx = new Color(0.92f, 0.96f, 1.00f, 1.00f);

        static readonly Color Rank3Bg = new Color(0.16f, 0.10f, 0.06f, 0.93f);
        static readonly Color Rank3Bd = new Color(0.86f, 0.56f, 0.32f, 0.96f);
        static readonly Color Rank3Tx = new Color(0.98f, 0.84f, 0.68f, 1.00f);

        static readonly Color Top10Bg = new Color(0.045f, 0.138f, 0.170f, 0.93f);
        static readonly Color Top10Bd = new Color(0.26f, 0.80f, 0.84f, 0.94f);
        static readonly Color Top10Tx = new Color(0.86f, 0.98f, 0.98f, 1.00f);

        static readonly Color PlayerBg = new Color(0.06f, 0.22f, 0.17f, 0.96f);
        static readonly Color PlayerBd = new Color(0.96f, 0.84f, 0.40f, 1.00f);
        static readonly Color PlayerTx = new Color(0.98f, 0.96f, 0.82f, 1.00f);

        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            if (snap == null) snap = SnapshotEngine.Get(false);
            bool hasSave = snap.HasSave;
            List<KofuLiveRow> board = snap.LiveKofuBoard;
            string sub = string.IsNullOrEmpty(route.SubKey) ? "rank" : route.SubKey;
            string filter = route.Filter ?? "";
            string focusName = route.FocusId ?? "";
            bool jumpToPlayer = (sub == "player" || string.Equals(filter, "locate", StringComparison.OrdinalIgnoreCase));

            // 一张表快捷定位/筛选工具条（不分页，全榜直览）
            string activeChip = jumpToPlayer ? "player" : (filter == "top10" ? "top10" : "all");
            string[] tLbls = hasSave
                ? new string[] { "武林总榜(" + board.Count + "人 · 一张表)", "定位主角", "仅看武林前十", "刷新排名" }
                : new string[] { "武林总榜(" + board.Count + "人 · 一张表)", "仅看武林前十" };
            string[] tVals = hasSave
                ? new string[] { "all", "player", "top10", "__refresh" }
                : new string[] { "all", "top10" };

            CodexUI.BuildFilterToolbar(tLbls, tVals, activeChip, delegate(string v)
            {
                if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                if (v == "player") { CodexUI.Navigate("codex://tongjian/player", false); return; }
                NavRoute nr = CodexUI.ParseUri("codex://tongjian/rank");
                if (v == "top10") nr.Filter = "top10";
                CodexUI.NavigateRoute(nr, false);
            }, 0, 1, null);

            // 顶部主角实时战力总览 & 徐子易官方 7 项评定拆解卡
            RenderPlayerRankHeroCard(snap, hasSave, board.Count);

            List<KofuLiveRow> shown = new List<KofuLiveRow>(board.Count);
            for (int i = 0; i < board.Count; i++)
            {
                KofuLiveRow r = board[i];
                if (filter == "top10" && r.Rank > 10) continue;
                shown.Add(r);
            }

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前榜单暂无数据", "请检查 WuxiaCodex/data/kofu_rank.tsv 是否完整。");
                return;
            }

            // 核心规则：仅前十名（#1~#10）独占整行全宽；#11 及以后（含前十之外的主角）统一双列两两排布，零残行！
            int idx = 0;
            while (idx < shown.Count)
            {
                KofuLiveRow cur = shown[idx];
                bool isFocusCur = !string.IsNullOrEmpty(focusName) &&
                    (string.Equals(cur.Name, focusName, StringComparison.OrdinalIgnoreCase) || (cur.NpcId > 0 && cur.NpcId.ToString() == focusName));
                bool isFullRow = cur.Rank <= 10;

                if (isFullRow)
                {
                    bool scrollHere = (jumpToPlayer && cur.IsPlayer) || isFocusCur;
                    RenderFullWidthRankRow(cur, scrollHere, isFocusCur, snap);
                    idx++;
                }
                else
                {
                    KofuLiveRow next = (idx + 1 < shown.Count) ? shown[idx + 1] : null;
                    bool nextFull = next != null && next.Rank <= 10;
                    bool scrollCur = (jumpToPlayer && cur.IsPlayer) || isFocusCur;
                    if (next == null || nextFull)
                    {
                        RenderRankPairRow(cur, null, isFocusCur, false, scrollCur, snap);
                        idx++;
                    }
                    else
                    {
                        bool isFocusNext = !string.IsNullOrEmpty(focusName) &&
                            (string.Equals(next.Name, focusName, StringComparison.OrdinalIgnoreCase) || (next.NpcId > 0 && next.NpcId.ToString() == focusName));
                        bool scrollRow = scrollCur || (jumpToPlayer && next.IsPlayer) || isFocusNext;
                        RenderRankPairRow(cur, next, isFocusCur, isFocusNext, scrollRow, snap);
                        idx += 2;
                    }
                }
            }

            // 需要定位主角或指定高手时，立即展开到目标行并滚动到位（零等待！）
            if (jumpToPlayer || !string.IsNullOrEmpty(focusName))
                CodexUI.RequestImmediateFocusFlush();
        }

        // 顶部主角实时名次 & 官方 7 项评分拆解卡
        static void RenderPlayerRankHeroCard(SaveSnapshot s, bool hasSave, int totalCount)
        {
            CodexUI.EnqueueRender(delegate
            {
                int w = CodexUI.WorkW - 56;
                int h = hasSave ? 152 : 104;
                float cy = CodexUI.AllocCursorY(h, 12f);
                GameObject card = Ngui.Node("RankHero", CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 12,
                    hasSave ? new Color(0.040f, 0.128f, 0.144f, 0.94f) : new Color(0.036f, 0.088f, 0.112f, 0.90f), 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 12, 1, CodexUI.Gold, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-w * 0.5f + 6f, 0f, 0f), 5, h - 22, 2, CodexUI.Gold, 4);

                if (!hasSave)
                {
                    CodexUI.DrawAvatar(card.transform, -w * 0.5f + 54f, 0f, 70, "B100134", "徐", CodexUI.Gold, 5);
                    float olx = -w * 0.5f + 104f;
                    Ngui.Label(Ngui.Node("T", card.transform, new Vector3(olx, 20f, 0f)),
                        CodexUI.UiFont, "武林高手榜 · 徐子易评定", 24, CodexUI.Gold, 6, "Left", "Left", false, 0);
                    object os = Ngui.Label(Ngui.Node("S", card.transform, new Vector3(olx, -18f, 0f)),
                        CodexUI.UiFont, "与游戏原版排名完全互通（武林前十全宽尊荣展示，其余双列排布）。加载存档后即实时计算主角战力并插入总榜！",
                        17, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    CodexUI.FitSingleLine(os, w - 130, 26);
                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                    return;
                }

                // 左侧主角写实立绘（y=24, size=70 -> 底边 -11, 与底部公式条顶边 -29 留足 18px 呼吸间距）
                CodexUI.DrawAvatar(card.transform, -w * 0.5f + 54f, 24f, 70, "B100014",
                    string.IsNullOrEmpty(s.PlayerName) ? "侠" : s.PlayerName, CodexUI.Gold, 5);

                float lx = -w * 0.5f + 106f;
                string rankTitle;
                if (s.KofuDisplayRank == 1) rankTitle = "天下第一（第 1 名 / " + totalCount + "）";
                else if (s.KofuOfficialRank == 101 && s.KofuDisplayRank > 113) rankTitle = "百名之外（榜外第 " + s.KofuDisplayRank + " 名）";
                else rankTitle = "第 " + s.KofuDisplayRank + " 名 / 共 " + totalCount + " 人";

                object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx, 42f, 0f)),
                    CodexUI.UiFont, (string.IsNullOrEmpty(s.PlayerName) ? "东方未明" : s.PlayerName) + "  ·  " + rankTitle,
                    24, CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(tl, "mEncoding", false);
                UiKit.Shadow(tl);
                CodexUI.FitSingleLine(tl, w - 490, 32);

                // 右上：综合战力分 + 一键定位主角
                CodexUI.DrawPill(card.transform, w * 0.5f - 266f, 42f, 174, 30, "战力 " + s.KofuTotalScore + " 分",
                    CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);
                CodexUI.DrawActionLink(card.transform, w * 0.5f - 18f, 42f, "定位主角位置 →", "codex://tongjian/player", 6);

                string rivalLine;
                if (s.KofuDisplayRank == 1)
                    rivalLine = "徐子易贺曰：阁下已成武功天下第一，堪为武林至尊，超越龙王（60000分）！";
                else if (!string.IsNullOrEmpty(s.KofuAheadName))
                {
                    int gap = Math.Max(1, s.KofuAheadScore - s.KofuTotalScore);
                    rivalLine = "排名在你前面的是：" + s.KofuAheadName + "（" + s.KofuAheadScore + " 分），再提升 " + gap + " 分即可反超！";
                }
                else
                    rivalLine = "当前与游戏原版徐子易武功排名实时互通。";

                object rv = Ngui.Label(Ngui.Node("Rival", card.transform, new Vector3(lx, 6f, 0f)),
                    CodexUI.UiFont, rivalLine, 17, CodexUI.Ivory, 5, "Left", "Left", false, 0);
                Ngui.Set(rv, "mEncoding", false);
                CodexUI.FitSingleLine(rv, w - 134, 26);

                // 底部官方 7 项评分构成拆解条（100% 源自 UITalk IL）
                string breakdown = "官方评分：" +
                    "基本功×10=" + s.KofuScoreBasic +
                    " · 气血×2=" + s.KofuScoreHp +
                    " · 攻击×10=" + s.KofuScoreAtk +
                    " · 防御×5=" + s.KofuScoreDef +
                    " · 武学×5=" + s.KofuScoreWx +
                    " · 实战×10=" + s.KofuScoreSz +
                    " · 武功总级×250=" + s.KofuScoreRout;

                UiKit.RoundSolid(card.transform, "FormulaBg", new Vector3(0f, -46f, 0f), w - 32, 34, 8, new Color(0.018f, 0.056f, 0.072f, 0.88f), 4);
                object fl = Ngui.Label(Ngui.Node("Formula", card.transform, new Vector3(-w * 0.5f + 26f, -46f, 0f)),
                    CodexUI.UiFont, breakdown, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                Ngui.Set(fl, "mEncoding", false);
                CodexUI.FitSingleLine(fl, w - 52, 24);

                Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
                Ngui.Click(card, delegate { CodexUI.Navigate("codex://tongjian/person/100014", true); });
            });
        }

        // 全宽尊荣卡（专供：武林前十 #1~#10）
        static string BuildRankSubText(KofuLiveRow r, SaveSnapshot snap, bool compact)
        {
            string sub = !string.IsNullOrEmpty(r.Intro) ? r.Intro : (!string.IsNullOrEmpty(r.Sect) ? r.Sect : (compact ? "武林成名高手" : "武林群侠榜成名高手"));
            if (r.IsPlayer && snap != null && !string.IsNullOrEmpty(snap.KofuAheadName))
            {
                int gap = Math.Max(1, snap.KofuAheadScore - r.Score);
                sub = (compact ? "当前实时名次 · 距「" : "当前存档实时名次 · 距超越前一名「") + snap.KofuAheadName + (compact ? "」差 " : "」还差 ") + gap + " 分";
            }
            return sub;
        }

        static void RenderFullWidthRankRow(KofuLiveRow r, bool scrollFocus, bool isFocus, SaveSnapshot snap)
        {
            CodexUI.EnqueueRender(delegate
            {
                int w = CodexUI.WorkW - 56;
                bool isTop3OrPlayer = r.Rank <= 3 || r.IsPlayer;
                string subTxt = BuildRankSubText(r, snap, false);
                int introW = w - 420;
                int introLines = CodexUI.EstimateWrappedLines(subTxt, introW, 16);
                int minH = isTop3OrPlayer ? 96 : 88;
                int h = CodexUI.MakeEven(Math.Max(minH, 52 + introLines * 23 + 14));
                float cy = CodexUI.AllocCursorY(h, 9f);
                if (scrollFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("RankWide_" + r.Rank, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                Color bg, bd, tx, medalCol;
                string tierBadge;
                GetTierVisual(r, out bg, out bd, out tx, out medalCol, out tierBadge);
                if (isFocus)
                {
                    bg = CodexUI.CardFocusBg;
                    bd = CodexUI.CardFocusBd;
                }

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 11, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 11, 2, bd, 3);
                UiKit.RoundSolid(card.transform, "Strip", new Vector3(-w * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, medalCol, 4);

                // 左侧名次大勋章（外环发光）+ 写实立绘（居中于行高）
                DrawRankMedal(card.transform, -w * 0.5f + 48f, 0f, isTop3OrPlayer ? 54 : 48, r.Rank, medalCol, r.IsPlayer);
                CodexUI.DrawAvatar(card.transform, -w * 0.5f + 118f, 0f, isTop3OrPlayer ? 66 : 60, r.QHead, r.Name, bd, 5);

                float lx = -w * 0.5f + 166f;
                float topY = h * 0.5f - 25f;
                int nameFont = isTop3OrPlayer ? 24 : 22;
                object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, r.Name, nameFont, tx, 6, "Left", "Left", false, 0);
                Ngui.Set(nl, "mEncoding", false);
                UiKit.Shadow(nl);

                // 动态紧贴姓名排布身份徽章与门派标签（去重：门派与人名相同时不重复渲染）
                float nameW = Mathf.Max(88f, CodexUI.EstimateTextWidth(r.Name, nameFont) + 18f);
                int badgeW = CodexUI.MakeEven(Mathf.Max(98, Mathf.RoundToInt(CodexUI.EstimateTextWidth(tierBadge, 16)) + 26));
                float bx = lx + nameW + badgeW * 0.5f;
                CodexUI.DrawPill(card.transform, bx, topY, badgeW, 28, tierBadge,
                    new Color(medalCol.r * 0.24f, medalCol.g * 0.24f, medalCol.b * 0.24f, 0.94f), bd, tx, 6);

                if (!string.IsNullOrEmpty(r.Sect) && !string.Equals(r.Sect, r.Name, StringComparison.Ordinal))
                {
                    int sw = CodexUI.MakeEven(Mathf.Max(84, Mathf.RoundToInt(CodexUI.EstimateTextWidth(r.Sect, 16)) + 24));
                    CodexUI.DrawPill(card.transform, bx + badgeW * 0.5f + 10f + sw * 0.5f, topY, sw, 26, r.Sect,
                        CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);
                }

                // 右侧：战力评分 + 以 60000 龙王为基准的实力条
                object scLbl = Ngui.Label(Ngui.Node("Score", card.transform, new Vector3(w * 0.5f - 22f, topY, 0f)),
                    CodexUI.UiFont, r.Score + " 分", isTop3OrPlayer ? 23 : 21, tx, 6, "Right", "Right", false, 0);
                UiKit.Shadow(scLbl);
                CodexUI.DrawProgressBar(card.transform, w * 0.5f - 232f, topY - 30f, 210, 9, Math.Min(1f, r.Score / 60000f), medalCol, 5);

                object introL = Ngui.Label(Ngui.Node("Intro", card.transform, new Vector3(lx, topY - 22f, 0f)),
                    CodexUI.UiFont, subTxt, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, introW);
                Ngui.Set(introL, "mEncoding", false);

                Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
                int targetNpc = r.IsPlayer ? 100014 : r.NpcId;
                if (targetNpc > 0)
                {
                    string uri = "codex://tongjian/person/" + targetNpc;
                    Ngui.Click(card, delegate { CodexUI.Navigate(uri, true); });
                }
            });
        }

        // 双列紧凑行（专供：#11 及以后所有上榜高手，两两成行，简介完整折行绝不截断）
        static void RenderRankPairRow(KofuLiveRow a, KofuLiveRow b, bool focA, bool focB, bool scrollHere, SaveSnapshot snap)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap) / 2);
                int introW = cw - 150;
                int lA = a != null ? CodexUI.EstimateWrappedLines(BuildRankSubText(a, snap, true), introW, 16) : 1;
                int lB = b != null ? CodexUI.EstimateWrappedLines(BuildRankSubText(b, snap, true), introW, 16) : 1;
                int h = CodexUI.MakeEven(Math.Max(92, 50 + Math.Max(lA, lB) * 23 + 14));
                float cy = CodexUI.AllocCursorY(h, 9f);
                if (scrollHere) CodexUI.MarkScrollFocusHere(cy);
                float lx = -8f - (cw + gap) * 0.5f;
                float rx = -8f + (cw + gap) * 0.5f;

                DrawMiniRankCard(a, lx, cy, cw, h, focA, snap);
                if (b != null) DrawMiniRankCard(b, rx, cy, cw, h, focB, snap);
            });
        }

        static void DrawMiniRankCard(KofuLiveRow r, float cx, float cy, int w, int h, bool isFocus, SaveSnapshot snap)
        {
            GameObject card = Ngui.Node("Rank_" + r.Rank, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            Color bg, bd, tx, medalCol;
            string tierBadge;
            GetTierVisual(r, out bg, out bd, out tx, out medalCol, out tierBadge);
            if (isFocus && !r.IsPlayer) { bg = CodexUI.CardFocusBg; bd = CodexUI.Gold; }

            bool emph = r.IsPlayer || isFocus;
            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, emph ? 2 : 1, bd, 3);
            if (emph)
                UiKit.RoundSolid(card.transform, "Strip", new Vector3(-w * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, medalCol, 4);

            DrawRankMedal(card.transform, -w * 0.5f + 36f, 0f, 44, r.Rank, medalCol, r.IsPlayer);
            CodexUI.DrawAvatar(card.transform, -w * 0.5f + 92f, 0f, 58, r.QHead, r.Name, emph ? bd : CodexUI.CardBd, 5);

            float lx = -w * 0.5f + 132f;
            float topY = h * 0.5f - 24f;
            object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                CodexUI.UiFont, r.Name, 20, tx, 6, "Left", "Left", false, 0);
            Ngui.Set(nl, "mEncoding", false);
            if (r.IsPlayer) UiKit.Shadow(nl);
            CodexUI.FitSingleLine(nl, 146, 28);

            float xCursor = lx + Mathf.Min(148f, CodexUI.EstimateTextWidth(r.Name, 20) + 14f);
            float scoreLimitX = w * 0.5f - 122f;

            if (r.IsPlayer)
            {
                int pw = CodexUI.MakeEven(Mathf.RoundToInt(CodexUI.EstimateTextWidth("主角 · 当前所在", 16)) + 22);
                CodexUI.DrawPill(card.transform, xCursor + pw * 0.5f, topY, pw, 26, "主角 · 当前所在",
                    new Color(PlayerBd.r * 0.24f, PlayerBd.g * 0.24f, PlayerBd.b * 0.24f, 0.94f), PlayerBd, PlayerTx, 6);
                xCursor += pw + 8f;
            }
            if (!string.IsNullOrEmpty(r.Sect) && !string.Equals(r.Sect, r.Name, StringComparison.Ordinal))
            {
                int sw = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(r.Sect, 16)) + 22, 68, 128));
                if (xCursor + sw <= scoreLimitX)
                {
                    CodexUI.DrawPill(card.transform, xCursor + sw * 0.5f, topY, sw, 26, r.Sect,
                        CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);
                }
            }

            Ngui.Label(Ngui.Node("Score", card.transform, new Vector3(w * 0.5f - 16f, topY, 0f)),
                CodexUI.UiFont, r.Score + " 分", 19, r.IsPlayer ? PlayerTx : CodexUI.MistText, 6, "Right", "Right", false, 0);

            string sub = BuildRankSubText(r, snap, true);
            object il = Ngui.Label(Ngui.Node("Intro", card.transform, new Vector3(lx, topY - 22f, 0f)),
                CodexUI.UiFont, sub, 16, r.IsPlayer ? CodexUI.DoneTx : CodexUI.MistText, 5, "TopLeft", "Left", true, w - 150);
            Ngui.Set(il, "mEncoding", false);

            Ngui.Box(card, w, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
            int targetNpc = r.IsPlayer ? 100014 : r.NpcId;
            if (targetNpc > 0)
            {
                string uri = "codex://tongjian/person/" + targetNpc;
                Ngui.Click(card, delegate { CodexUI.Navigate(uri, true); });
            }
        }

        // 名次圆章：外辉光(depth 3) + 亮色金属环(depth 4) + 深墨内盘(depth 5) + 名次数字(depth 6)
        static void DrawRankMedal(Transform parent, float cx, float cy, int size, int rank, Color col, bool isPlayer)
        {
            Color rimCol = isPlayer ? PlayerBd : col;
            UiKit.Circle(Ngui.Node("MedalGlow", parent, new Vector3(cx, cy, 0f)),
                new Color(rimCol.r, rimCol.g, rimCol.b, 0.24f), size + 4, 3);
            UiKit.Circle(Ngui.Node("MedalRim", parent, new Vector3(cx, cy, 0f)),
                rimCol, size, 4);
            UiKit.Circle(Ngui.Node("MedalIn", parent, new Vector3(cx, cy, 0f)),
                new Color(0.02f, 0.055f, 0.075f, 0.96f), size - 6, 5);
            string txt = rank <= 99 ? ("#" + rank) : rank.ToString();
            Ngui.Label(Ngui.Node("MedalTx", parent, new Vector3(cx, cy, 0f)),
                CodexUI.UiFont, txt, size >= 48 ? 18 : 16, rimCol, 6, "Center", "Center", false, 0);
        }

        static void GetTierVisual(KofuLiveRow r, out Color bg, out Color bd, out Color tx, out Color medal, out string badge)
        {
            if (r.IsPlayer)
            {
                bg = PlayerBg; bd = PlayerBd; tx = PlayerTx; medal = PlayerBd;
                if (r.Rank == 1) badge = "主角 · 天下第一";
                else if (r.Rank <= 3) badge = "主角 · 天下前三";
                else if (r.Rank <= 10) badge = "主角 · 武林前十";
                else badge = "主角 · 当前所在";
                return;
            }
            if (r.Rank == 1) { bg = Rank1Bg; bd = Rank1Bd; tx = Rank1Tx; medal = Rank1Bd; badge = "天下第一 · 状元"; return; }
            if (r.Rank == 2) { bg = Rank2Bg; bd = Rank2Bd; tx = Rank2Tx; medal = Rank2Bd; badge = "天下前三 · 榜眼"; return; }
            if (r.Rank == 3) { bg = Rank3Bg; bd = Rank3Bd; tx = Rank3Tx; medal = Rank3Bd; badge = "天下前三 · 探花"; return; }
            if (r.Rank <= 10) { bg = Top10Bg; bd = Top10Bd; tx = Top10Tx; medal = Top10Bd; badge = "武林前十"; return; }
            bg = CodexUI.CardBg; bd = CodexUI.CardBd; tx = CodexUI.Ivory; medal = CodexUI.TealBright; badge = "江湖榜 #" + r.Rank;
        }
    }
}
