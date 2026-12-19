// CodexRenderQuiz.cs - 「攻略情报 · 少年英雄会文考全解」（125题原版题库 + 四选项正解绿标 + 原创深度解析）。
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderQuiz
    {
        public static void Render(NavRoute route)
        {
            List<HeroQuizInfo> all = CodexData.HeroQuiz();
            string flt = route.Filter ?? "";
            int focusId = 0;
            if (!string.IsNullOrEmpty(route.FocusId)) int.TryParse(route.FocusId, out focusId);

            // 若携带精确题号跳转且当前分类筛选未包含它，自动回到全部视图以保证一定定位成功
            if (focusId > 0 && !string.IsNullOrEmpty(flt))
            {
                bool inFlt = false;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].Id == focusId && string.Equals(all[i].Category, flt, StringComparison.Ordinal))
                    { inFlt = true; break; }
                }
                if (!inFlt) flt = "";
            }

            List<HeroQuizInfo> shown = new List<HeroQuizInfo>();
            int focusIdx = -1;
            int liveCount = 0;
            for (int i = 0; i < all.Count; i++)
            {
                HeroQuizInfo q = all[i];
                if (q.LiveLoaded) liveCount++;
                if (!string.IsNullOrEmpty(flt) && !string.Equals(q.Category, flt, StringComparison.Ordinal)) continue;
                if (focusId > 0 && q.Id == focusId) focusIdx = shown.Count;
                shown.Add(q);
            }

            const int perPage = 15;
            int totalPages = Math.Max(1, (shown.Count + perPage - 1) / perPage);
            int page = focusIdx >= 0 ? (focusIdx / perPage) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            string[] lbls = new string[] { "全部(" + all.Count + ")", "江湖掌故", "诗词猜人", "武学典故", "兵器经脉", "兵法彩蛋" };
            string[] vals = new string[] { "", "江湖掌故", "诗词猜人", "武学典故", "兵器经脉", "兵法彩蛋" };
            CodexUI.BuildFilterToolbar(lbls, vals, flt, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.FocusId = ""; nr.Page = p;
                CodexUI.NavigateRoute(nr, false);
            });

            string bannerDesc = (liveCount > 0
                ? ("已直读游戏原版 QuestionData 题库组 1200002（" + liveCount + "/" + all.Count + " 题实同步）；")
                : "离线降级模式（显示考点摘要与正解，进入游戏后自动同步完整原题干与四选项）；") +
                "3年12月初选拔(R136)→12月底华山(R140)抽10题，全对文试第1武试仅打1场决赛，夺冠四选一：金蚕宝衣/傲天神剑图/飞瀑连环指/醉棍；考场将随机打乱选项，请按文字内容识记。" +
                "注：旧版 1200001(140题) 未在现行华山赛程启用，洛阳白马寺 1200003 为问佛 5 题。";

            CodexUI.RenderBannerCard("少年英雄会文考全解（华山文试现行 125 题）",
                bannerDesc, shown.Count + " 题", all.Count > 0 ? (float)liveCount / all.Count : 1f, "");

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前分类暂无题目", "请点击「全部」查看 125 道少年英雄会文考题与解析。");
                return;
            }

            int start = page * perPage;
            int end = Math.Min(shown.Count, start + perPage);
            for (int i = start; i < end; i++)
            {
                HeroQuizInfo item = shown[i];
                bool isFoc = (focusId > 0 && item.Id == focusId);
                RenderQuizCard(item, isFoc);
            }

            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderQuizCard(HeroQuizInfo q, bool isFocus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                string qText = !string.IsNullOrEmpty(q.Question) ? q.Question : ("【考点摘要】" + q.Topic);
                string anaText = "【解析】" + (string.IsNullOrEmpty(q.Analysis) ? q.Topic : q.Analysis);

                int textW = cw - 48;
                int qLines = CodexUI.EstimateWrappedLines(qText, textW, 18);
                int qH = qLines * 27 + 6;

                bool hasOpts = q.Options != null && q.Options.Length > 0;
                int optRows = hasOpts ? ((q.Options.Length + 1) / 2) : 1;
                int optRowH = 38;
                int optsBlockH = optRows * optRowH + Math.Max(0, optRows - 1) * 8;

                int anaW = cw - 72;
                int anaLines = CodexUI.EstimateWrappedLines(anaText, anaW, 16);
                int anaH = Math.Max(46, anaLines * 24 + 18);

                int cardH = CodexUI.MakeEven(48 + qH + 10 + optsBlockH + 12 + anaH + 18);
                float cy = CodexUI.AllocCursorY(cardH, 12f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("Quiz_" + q.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                Color bg = isFocus ? CodexUI.CardFocusBg : CodexUI.CardBg;
                Color bd = isFocus ? CodexUI.Gold : new Color(0.14f, 0.48f, 0.54f, 0.72f);
                RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, cardH, 12, bg, 2);
                RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, cardH, 12, isFocus ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 4, cardH - 22, 2,
                    isFocus ? CodexUI.Gold : CodexUI.DoneBd, 4);

                float lx = -cw * 0.5f + 24f;
                float curY = cardH * 0.5f - 24f;

                // 顶行：题号 + 分类徽章 + 考点简称 + 可选关联通鉴按钮
                CodexUI.DrawPill(card.transform, lx + 34f, curY, 68, 26, "#" + q.Id.ToString("D3"),
                    CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 5);
                CodexUI.DrawPill(card.transform, lx + 122f, curY, 92, 26, q.Category,
                    CodexUI.LockBg, CodexUI.TealBright, CodexUI.Ivory, 5);

                float linkReserve = !string.IsNullOrEmpty(q.LinkUri) ? 148f : 16f;
                object topicLbl = Ngui.Label(Ngui.Node("Topic", card.transform, new Vector3(lx + 180f, curY, 0f)),
                    CodexUI.UiFont, q.Topic, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                Ngui.Set(topicLbl, "mEncoding", false);
                CodexUI.FitSingleLine(topicLbl, (int)Math.Max(120, cw - 204 - linkReserve), 24);

                if (!string.IsNullOrEmpty(q.LinkUri))
                {
                    string target = q.LinkUri;
                    UiKit.GhostButton(card.transform, "Jump", new Vector3(cw * 0.5f - 76f, curY, 0f), 124, 28,
                        "相关通鉴 →", 16, CodexUI.Gold, CodexUI.Gold, delegate
                        {
                            CodexUI.Navigate(target, true);
                        }, CodexUI.UiFont, CodexUI.Style);
                }

                // 题干区
                curY -= 24f;
                object ql = Ngui.Label(Ngui.Node("QText", card.transform, new Vector3(lx, curY, 0f)),
                    CodexUI.UiFont, qText, 18, CodexUI.Ivory, 5, "TopLeft", "Left", true, textW);
                Ngui.Set(ql, "mEncoding", false);
                curY -= (qH + 8f);

                // 四选项区（2x2 栅格，正解翡翠绿高亮）
                if (hasOpts)
                {
                    int colGap = 14;
                    int optW = CodexUI.MakeEven((textW - colGap) / 2);
                    for (int oi = 0; oi < q.Options.Length; oi++)
                    {
                        int row = oi / 2;
                        int col = oi % 2;
                        float ox = lx + optW * 0.5f + col * (optW + colGap);
                        float oy = curY - optRowH * 0.5f - row * (optRowH + 8f);
                        bool isCor = (oi == q.CorrectIndex) ||
                            (q.CorrectIndex < 0 && string.Equals((q.Options[oi] ?? "").Trim(), (q.AnswerHint ?? "").Trim(), StringComparison.Ordinal));
                        Color oBg = isCor ? CodexUI.DoneBg : new Color(0.028f, 0.074f, 0.096f, 0.90f);
                        Color oBd = isCor ? CodexUI.DoneBd : new Color(0.14f, 0.42f, 0.48f, 0.48f);
                        Color oTx = isCor ? CodexUI.DoneTx : CodexUI.MistText;

                        GameObject oBox = Ngui.Node("Opt_" + oi, card.transform, new Vector3(ox, oy, 0f));
                        UiKit.RoundSolid(oBox.transform, "Bg", Vector3.zero, optW, optRowH, 8, oBg, 4);
                        UiKit.RoundFrame(oBox.transform, "Bd", Vector3.zero, optW, optRowH, 8, isCor ? 2 : 1, oBd, 5);
                        string prefix = (isCor ? "✓ " : "") + ((char)('A' + oi)) + ". ";
                        string suffix = isCor ? "  【正解】" : "";
                        object ol = Ngui.Label(Ngui.Node("Lbl", oBox.transform, new Vector3(-optW * 0.5f + 14f, 0f, 0f)),
                            CodexUI.UiFont, prefix + q.Options[oi] + suffix, 16, oTx, 6, "Left", "Left", false, 0);
                        Ngui.Set(ol, "mEncoding", false);
                        CodexUI.FitSingleLine(ol, optW - 26, 28);
                    }
                }
                else
                {
                    float oy = curY - optRowH * 0.5f;
                    GameObject oBox = Ngui.Node("OptOffline", card.transform, new Vector3(lx + textW * 0.5f, oy, 0f));
                    UiKit.RoundSolid(oBox.transform, "Bg", Vector3.zero, textW, optRowH, 8, CodexUI.DoneBg, 4);
                    UiKit.RoundFrame(oBox.transform, "Bd", Vector3.zero, textW, optRowH, 8, 2, CodexUI.DoneBd, 5);
                    object ol = Ngui.Label(Ngui.Node("Lbl", oBox.transform, new Vector3(-textW * 0.5f + 14f, 0f, 0f)),
                        CodexUI.UiFont, "✓ 标准答案：" + q.AnswerHint + "（进入游戏后自动显示完整原题与四选项）",
                        16, CodexUI.DoneTx, 6, "Left", "Left", false, 0);
                    Ngui.Set(ol, "mEncoding", false);
                    CodexUI.FitSingleLine(ol, textW - 26, 28);
                }

                curY -= (optsBlockH + 12f);

                // 解析框
                GameObject anaBox = Ngui.Node("AnaBox", card.transform, new Vector3(0f, curY - anaH * 0.5f, 0f));
                UiKit.RoundSolid(anaBox.transform, "Bg", Vector3.zero, textW, anaH, 8, new Color(0.082f, 0.068f, 0.036f, 0.90f), 4);
                UiKit.RoundFrame(anaBox.transform, "Bd", Vector3.zero, textW, anaH, 8, 1, new Color(0.62f, 0.50f, 0.24f, 0.55f), 5);
                object al = Ngui.Label(Ngui.Node("Lbl", anaBox.transform, new Vector3(-textW * 0.5f + 12f, anaH * 0.5f - 9f, 0f)),
                    CodexUI.UiFont, anaText, 16, new Color(0.96f, 0.91f, 0.78f, 1f), 6, "TopLeft", "Left", true, anaW);
                Ngui.Set(al, "mEncoding", false);

                Ngui.Box(card, cw, cardH, CodexUI.Style.Trigger);
                UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
                CodexUI.WireMainScroll(card);
            });
        }
    }
}
