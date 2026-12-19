// CodexRenderPart2.cs - 第二部分：八大关键进度与条件达成实时预览仪表盘。
// 未读档时给出友好引导（圣堂与跨周目天赋面板例外，主菜单即可查看）；读档后基于 SaveSnapshot 实时渲染。
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderPart2
    {
        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            string key = string.IsNullOrEmpty(route.SubKey) ? "ending" : route.SubKey;
            bool hasSave = snap != null && snap.HasSave;

            // 顶栏子工具条：一键刷新存档快照 + 面板专属筛选器
            bool onlyUnmax = string.Equals(route.Filter, "unmax", StringComparison.OrdinalIgnoreCase);
            if (key == "mengchang")
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "全部 15 位男性好友", "仅看未满 100 好友", "立即刷新存档快照" },
                    new string[] { "", "unmax", "__refresh" },
                    route.Filter ?? "",
                    delegate(string v)
                    {
                        if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                        NavRoute nr = route.Clone(); nr.Filter = v;
                        CodexUI.NavigateRoute(nr, false);
                    }, 0, 1, null);
            }
            else if (key == "heroine")
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "全部 14 位红颜", "仅看情圣 10 女主", "仅看 4 位特殊红颜", "立即刷新存档快照" },
                    new string[] { "", "std", "special", "__refresh" },
                    route.Filter ?? "",
                    delegate(string v)
                    {
                        if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                        NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = "";
                        CodexUI.NavigateRoute(nr, false);
                    }, 0, 1, null);
            }
            else if (key == "art")
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "凌波微步", "辟邪剑法", "六脉神剑", "降龙掌", "无敌流", "情意七剑", "野球拳", "小无相", "三神功", "刷新" },
                    new string[] { "60013", "70052", "70012", "70007", "10709", "70013", "70002", "60010", "60014", "__refresh" },
                    route.FocusId ?? "",
                    delegate(string v)
                    {
                        if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                        NavRoute nr = route.Clone(); nr.FocusId = v;
                        CodexUI.NavigateRoute(nr, false);
                    }, 0, 1, null);
            }
            else
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "立即刷新存档快照（读档后自动同步）" },
                    new string[] { "__refresh" },
                    "",
                    delegate { CodexUI.ReloadSnapshotAndRefresh(true); },
                    0, 1, null);
            }

            if (!hasSave && key != "temple")
            {
                CodexUI.RenderEmptyNotice("请先进入游戏或加载存档后查看实时进度",
                    "「二 · 关键进度预览」会实时读取你当前存档的回合、属性、NPC 好感度、养成/收集标记与互斥状态。\n\n" +
                    "你现在可以先点击顶栏「一 · 攻略情报」提前查阅杜康/洛阳/杭州/成都及终局大地图攻略，或切换至左侧「圣堂与天赋」查看跨周目云存档进度！");
                return;
            }

            if (snap == null) snap = SnapshotEngine.Get(false);

            ProgressSummaryBanner banner;
            List<ProgressCard> cards;

            if (key == "ending") cards = ProgressEvaluator.EvalEndings(snap, out banner);
            else if (key == "heroine") cards = ProgressEvaluator.EvalHeroines(snap, out banner);
            else if (key == "mengchang") cards = ProgressEvaluator.EvalMengchang(snap, onlyUnmax, out banner);
            else if (key == "art") cards = ProgressEvaluator.EvalKeyArts(snap, out banner);
            else if (key == "tactic") cards = ProgressEvaluator.EvalTactics(snap, out banner);
            else if (key == "combo") cards = ProgressEvaluator.EvalCombos(snap, out banner);
            else if (key == "radar") cards = ProgressEvaluator.EvalRadar(snap, out banner);
            else cards = ProgressEvaluator.EvalTempleAndTalents(snap, out banner);

            // 红颜子筛选（改用 Badge 识别特殊红颜，因为标题已简化为纯角色名）
            if (key == "heroine" && !string.IsNullOrEmpty(route.Filter))
            {
                List<ProgressCard> flt = new List<ProgressCard>();
                for (int i = 0; i < cards.Count; i++)
                {
                    int nid = cards[i].NpcId;
                    bool isSpec = (nid == 100011 || nid == 100033 || nid == 990031 || nid == 100029);
                    if (route.Filter == "std" && isSpec) continue;
                    if (route.Filter == "special" && !isSpec) continue;
                    flt.Add(cards[i]);
                }
                cards = flt;
            }

            if (banner != null)
            {
                CodexUI.RenderBannerCard(banner.Title, banner.Subtitle, banner.CounterText, banner.Ratio, banner.WarningText, banner.BannerImage);
            }

            if (cards.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前筛选下无待完成项", "恭喜少侠，该项条件均已达标或暂无紧急待办！");
                return;
            }

            // 再世孟尝好友网格：首卡（4硬标记）全宽展示，其余 15 男采用优雅 2 列卡片紧凑排版！
            if (key == "mengchang")
            {
                RenderFullProgressCard(cards[0], route.FocusId);
                for (int i = 1; i < cards.Count; i += 2)
                {
                    ProgressCard left = cards[i];
                    ProgressCard right = (i + 1 < cards.Count) ? cards[i + 1] : null;
                    RenderAffinityPairRow(left, right);
                }
                return;
            }

            for (int i = 0; i < cards.Count; i++)
            {
                RenderFullProgressCard(cards[i], route.FocusId);
            }
            if (!string.IsNullOrEmpty(route.FocusId)) CodexUI.RequestImmediateFocusFlush();
        }

        // 双列紧凑好感卡片行（再世孟尝 15 位男好友一屏尽览，极度直观！）
        static void RenderAffinityPairRow(ProgressCard left, ProgressCard right)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int colGap = 14;
                int cardW = CodexUI.MakeEven((totalW - colGap) / 2);
                int h = 104;
                float cy = CodexUI.AllocCursorY(h, 10f);
                float leftCx = -8f - (cardW + colGap) * 0.5f;
                float rightCx = -8f + (cardW + colGap) * 0.5f;

                DrawAffinityMiniCard(left, leftCx, cy, cardW, h);
                if (right != null) DrawAffinityMiniCard(right, rightCx, cy, cardW, h);
            });
        }

        static void DrawAffinityMiniCard(ProgressCard c, float cx, float cy, int w, int h)
        {
            GameObject card = Ngui.Node("AffMini_" + c.Id, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            Color sBg, sBd, sTx;
            CodexUI.GetStateColors(c.OverallState, out sBg, out sBd, out sTx);

            Color bgN = c.OverallState == CondState.Done ? new Color(0.032f, 0.115f, 0.098f, 0.90f) : CodexUI.CardBg;
            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bgN, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, 1, c.OverallState == CondState.Done ? CodexUI.DoneBd : CodexUI.CardBd, 3);

            CodexUI.DrawAvatar(card.transform, -w * 0.5f + 46f, 0f, 70, c.AvatarQHead, c.AvatarChar, sBd, 4);

            float lx = -w * 0.5f + 92f;
            Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, 26f, 0f)),
                CodexUI.UiFont, c.Title, 20, c.OverallState == CondState.Done ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);

            int bw = CodexUI.MakeEven(Mathf.Max(92, Mathf.RoundToInt(CodexUI.EstimateTextWidth(c.Badge, 16)) + 20));
            CodexUI.DrawPill(card.transform, lx + 106f + bw * 0.5f, 26f, bw, 26, c.Badge, sBg, sBd, sTx, 5);
            CodexUI.DrawActionLink(card.transform, w * 0.5f - 14f, 26f, "送礼 →", c.ActionUri, 6);

            // 实时好感进度条 + 精确数值
            Color barCol = c.OverallState == CondState.Done ? CodexUI.DoneBd : (c.LiveAff >= 60 ? CodexUI.Gold : CodexUI.TealBright);
            CodexUI.DrawProgressBar(card.transform, lx, -2f, w - 208, 10, c.ProgressRatio, barCol, 5);
            Ngui.Label(Ngui.Node("Num", card.transform, new Vector3(w * 0.5f - 16f, -2f, 0f)),
                CodexUI.UiFont, c.RatioText, 16, sTx, 6, "Right", "Right", false, 0);

            object sub = Ngui.Label(Ngui.Node("Sub", card.transform, new Vector3(lx, -30f, 0f)),
                CodexUI.UiFont, c.Summary, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
            Ngui.Set(sub, "mEncoding", false);
            CodexUI.FitSingleLine(sub, w - 110, 24);

            Ngui.Box(card, w, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bgN, CodexUI.CardBgHover, bdR, c.OverallState == CondState.Done ? CodexUI.DoneBd : CodexUI.CardBd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
            string uri = c.ActionUri;
            Ngui.Click(card, delegate { if (!string.IsNullOrEmpty(uri)) CodexUI.Navigate(uri, true); });
        }

        // 标准全宽进度详情卡（带结局图/武功图标/立绘 + 总进度条 + 双列条件明细矩阵 + Deep-Link 跳转钮）
        static void RenderFullProgressCard(ProgressCard c, string focusId)
        {
            bool isFocus = !string.IsNullOrEmpty(focusId) && string.Equals(c.Id, focusId, StringComparison.OrdinalIgnoreCase);

            CodexUI.EnqueueRender(delegate
            {
                bool hideSpoiler = c.IsSpoiler && !isFocus && !CodexUI.SpoilerOverride;
                int w = CodexUI.WorkW - 56;
                int condRows = hideSpoiler ? 0 : (c.Conds.Count + 1) / 2;
                bool hasEndArt = !hideSpoiler && !string.IsNullOrEmpty(c.EndingImage);
                int headerH = hideSpoiler ? 116 : 94;
                int condH = condRows * 38;
                int minEndH = hasEndArt ? 156 : 0;
                int h = CodexUI.MakeEven(Math.Max(minEndH, headerH + condH + (condRows > 0 ? 16 : 8)));
                float cy = CodexUI.AllocCursorY(h, 11f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("Prog_" + c.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                Color sBg, sBd, sTx;
                CodexUI.GetStateColors(c.OverallState, out sBg, out sBd, out sTx);

                Color bg = isFocus ? CodexUI.CardFocusBg :
                           (c.OverallState == CondState.Done ? new Color(0.030f, 0.106f, 0.092f, 0.92f) :
                           (c.OverallState == CondState.Failed ? new Color(0.092f, 0.052f, 0.056f, 0.92f) : CodexUI.CardBg));
                Color bd = isFocus ? CodexUI.CardFocusBd :
                           (c.OverallState == CondState.Done ? CodexUI.DoneBd :
                           (c.OverallState == CondState.Failed ? CodexUI.FailBd : CodexUI.CardBd));

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 12, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 12, (isFocus || c.OverallState == CondState.Failed) ? 2 : 1, bd, 3);

                float topY = h * 0.5f - 46f;
                float lx;
                int leftReserve;
                if (hasEndArt)
                {
                    // 原版结局图为 220x400 立轴画卷（比例 0.55），以立轴比例全高展示于左侧，零裁切！
                    int scrollH = CodexUI.MakeEven(Math.Min(h - 24, 152));
                    int scrollW = CodexUI.MakeEven(Mathf.RoundToInt(scrollH * 0.58f));
                    CodexUI.DrawEndingArt(card.transform, -w * 0.5f + 20f + scrollW * 0.5f, 0f, scrollW, scrollH, c.EndingImage, c.AvatarChar, sBd, 4, false);
                    leftReserve = scrollW + 58;
                    lx = -w * 0.5f + scrollW + 38f;
                }
                else if (!string.IsNullOrEmpty(c.IconSpec))
                {
                    CodexUI.DrawTypedIcon(card.transform, -w * 0.5f + 48f, topY, 68, c.IconSpec, c.AvatarChar, sBd, 4);
                    leftReserve = 116;
                    lx = -w * 0.5f + 96f;
                }
                else
                {
                    CodexUI.DrawAvatar(card.transform, -w * 0.5f + 48f, topY, 68, c.AvatarQHead, c.AvatarChar, sBd, 4);
                    leftReserve = 116;
                    lx = -w * 0.5f + 96f;
                }

                // 动态计算右上跳转按钮 + 状态徽章宽度，保证严格 12px 间距零粘连
                int actW = string.IsNullOrEmpty(c.ActionUri) ? 0
                    : CodexUI.MakeEven(Mathf.Max(104, Mathf.RoundToInt(CodexUI.EstimateTextWidth(c.ActionLabel, 16)) + 26));
                float badgeRight = actW > 0 ? (w * 0.5f - 16f - actW - 12f) : (w * 0.5f - 18f);
                int bdgW = 0;
                if (!string.IsNullOrEmpty(c.Badge))
                {
                    bdgW = CodexUI.MakeEven(Mathf.Max(110, Mathf.RoundToInt(CodexUI.EstimateTextWidth(c.Badge, 16)) + 24));
                    CodexUI.DrawPill(card.transform, badgeRight - bdgW * 0.5f, topY + 20f, bdgW, 28, c.Badge, sBg, sBd, sTx, 6);
                }
                if (!string.IsNullOrEmpty(c.RatioText))
                {
                    object rLbl = Ngui.Label(Ngui.Node("RatioTx", card.transform, new Vector3(badgeRight - bdgW - 14f, topY + 20f, 0f)),
                        CodexUI.UiFont, c.RatioText, 16, sTx, 6, "Right", "Right", false, 0);
                    Ngui.Set(rLbl, "mEncoding", false);
                }
                if (actW > 0)
                    CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, topY + 20f, c.ActionLabel, c.ActionUri, 6);

                int rightUsed = (actW > 0 ? actW + 28 : 20) + bdgW + (string.IsNullOrEmpty(c.RatioText) ? 0 : 120);
                object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx, topY + 20f, 0f)),
                    CodexUI.UiFont, c.Title, 21, c.OverallState == CondState.Done ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(tl, "mEncoding", false);
                CodexUI.FitSingleLine(tl, Math.Max(160, w - leftReserve - rightUsed), 30);

                string sumText = hideSpoiler ? "此条目含后期剧情剧透，条件明细与结局画卷已默认折叠。" : c.Summary;
                object sum = Ngui.Label(Ngui.Node("Sum", card.transform, new Vector3(lx, topY - 12f, 0f)),
                    CodexUI.UiFont, sumText, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                Ngui.Set(sum, "mEncoding", false);
                CodexUI.FitSingleLine(sum, w - leftReserve, 24);

                // 总达成进度条
                Color barFill = c.OverallState == CondState.Done ? CodexUI.DoneBd :
                                (c.OverallState == CondState.Failed ? CodexUI.FailBd : CodexUI.Gold);
                CodexUI.DrawProgressBar(card.transform, lx, topY - 34f, w - leftReserve, 8, c.ProgressRatio, barFill, 5);

                if (hideSpoiler)
                {
                    GameObject spBtn = Ngui.Node("SpoilerBtn", card.transform, new Vector3(lx + 86f, topY - 58f, 0f));
                    UiKit.RoundSolid(spBtn.transform, "Bg", Vector3.zero, 172, 28, 7, CodexUI.ProgBg, 6);
                    UiKit.RoundFrame(spBtn.transform, "Bd", Vector3.zero, 172, 28, 7, 1, CodexUI.Gold, 7);
                    object spTx = Ngui.Label(Ngui.Node("Tx", spBtn.transform, Vector3.zero),
                        CodexUI.UiFont, "展开防剧透 →", 16, CodexUI.ProgTx, 8, "Center", "Center", false, 0);
                    Ngui.Set(spTx, "mEncoding", false);
                    Ngui.Box(spBtn, 172, 28, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(spBtn);
                    Ngui.Click(spBtn, delegate { CodexUI.SpoilerOverride = true; CodexUI.RefreshBody(false); });
                }

                // 双列条件明细网格（带立轴画卷时条件区同样优雅避让左侧画卷！）
                if (!hideSpoiler && c.Conds.Count > 0)
                {
                    float startY = topY - 64f;
                    float condLeftX = hasEndArt ? lx : (-w * 0.5f + 22f);
                    int condSpanW = hasEndArt ? (w - leftReserve) : (w - 44);
                    bool singleCond = c.Conds.Count == 1;
                    int colW = singleCond ? condSpanW : (condSpanW - 14) / 2;
                    for (int idx = 0; idx < c.Conds.Count; idx++)
                    {
                        CondItem ci = c.Conds[idx];
                        int row = idx / 2;
                        int col = idx % 2;
                        float cx = condLeftX + col * (colW + 14f);
                        float cyRow = startY - row * 38f;

                        Color cb, cbd, ct;
                        CodexUI.GetStateColors(ci.State, out cb, out cbd, out ct);

                        // 状态圆点 + 条件名 + 右侧实时值
                        UiKit.Circle(Ngui.Node("Dot_" + idx, card.transform, new Vector3(cx + 7f, cyRow, 0f)), cbd, 11, 5);

                        object cl = Ngui.Label(Ngui.Node("CL_" + idx, card.transform, new Vector3(cx + 22f, cyRow, 0f)),
                            CodexUI.UiFont, ci.Label, 16, ci.State == CondState.Done ? CodexUI.MistText : CodexUI.Ivory, 5, "Left", "Left", false, 0);
                        Ngui.Set(cl, "mEncoding", false);
                        int clMaxW = ci.Ratio >= 0f ? (colW - 228) : (singleCond ? 220 : (colW - 266));
                        CodexUI.FitSingleLine(cl, Math.Max(100, clMaxW), 24);

                        // 若有数值进度比（好感/属性），在中间画微型进度条
                        if (ci.Ratio >= 0f)
                        {
                            CodexUI.DrawProgressBar(card.transform, cx + colW - 202f, cyRow, 66, 8, ci.Ratio, cbd, 5);
                        }

                        object cv = Ngui.Label(Ngui.Node("CV_" + idx, card.transform, new Vector3(cx + colW - 4f, cyRow, 0f)),
                            CodexUI.UiFont, ci.ValueText, 16, ct, 5, "Right", "Right", false, 0);
                        Ngui.Set(cv, "mEncoding", false);
                        int cvMaxW = ci.Ratio >= 0f ? 128 : (singleCond ? Math.Max(260, colW - 240) : 240);
                        CodexUI.FitSingleLine(cv, cvMaxW, 24);

                        // 若该子条件带 Deep-Link（如跳礼物/跳攻略），整条可点！
                        if (!string.IsNullOrEmpty(ci.LinkUri))
                        {
                            GameObject hit = Ngui.Node("CondHit_" + idx, card.transform, new Vector3(cx + colW * 0.5f, cyRow, 0f));
                            Ngui.Box(hit, colW, 32, CodexUI.Style.Trigger);
                            CodexUI.WireMainScroll(hit);
                            string u = ci.LinkUri;
                            Ngui.Click(hit, delegate { CodexUI.Navigate(u, true); });
                        }
                    }
                }

                Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }
    }
}
