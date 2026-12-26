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
        static readonly HashSet<string> expandedHeroines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static bool IsHeroineExpanded(string id)
        {
            return !string.IsNullOrEmpty(id) && expandedHeroines.Contains(id);
        }

        public static void ClearHeroineExpanded()
        {
            expandedHeroines.Clear();
        }

        public static void SetCardExpanded(string id, bool expanded)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (expanded) expandedHeroines.Add(id);
            else expandedHeroines.Remove(id);
        }

        public static int PickCollapsedStepIndex(ProgressCard c)
        {
            if (c == null || c.HeroineSteps == null || c.HeroineSteps.Count == 0) return -1;
            List<HeroineStepItem> steps = c.HeroineSteps;

            if (c.OverallState != CondState.Done)
            {
                for (int i = 0; i < steps.Count; i++)
                {
                    HeroineStepItem st = steps[i];
                    if (st.State == HeroineStepState.Missed || (st.State == HeroineStepState.Conflict && !st.IsUpstreamCascade))
                        return i;
                }
                for (int i = 0; i < steps.Count; i++)
                {
                    if (steps[i].State == HeroineStepState.Conflict) return i;
                }
            }

            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].State == HeroineStepState.AvailableNow && steps[i].IsUrgent) return i;
            }
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].State == HeroineStepState.AvailableNow) return i;
            }
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].State == HeroineStepState.InWindowBlocked) return i;
            }
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i].State == HeroineStepState.Upcoming) return i;
            }
            return steps.Count - 1;
        }

        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            string key = string.IsNullOrEmpty(route.SubKey) ? "ending" : route.SubKey;
            bool hasSave = snap != null && snap.HasSave;

            // 顶栏子工具条：一键刷新存档快照 + 面板专属筛选器（heroine 有档时延后至筛选后构建以反映全局展开状态）
            bool onlyUnmax = string.Equals(route.Filter, "unmax", StringComparison.OrdinalIgnoreCase);
            if (key == "mengchang" && !hasSave)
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
            else if (key == "heroine" && !hasSave)
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "全部 14 红颜", "情圣 10 女主", "4 特殊红颜", "当前可做", "错过/冲突", "刷新快照" },
                    new string[] { "", "std", "special", "can_now", "broken", "__refresh" },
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
            else if (key != "heroine" && key != "mengchang" && key != "ending")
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

            // 红颜子筛选
            if (key == "heroine" && !string.IsNullOrEmpty(route.Filter))
            {
                List<ProgressCard> flt = new List<ProgressCard>();
                for (int i = 0; i < cards.Count; i++)
                {
                    ProgressCard pc = cards[i];
                    int nid = pc.NpcId;
                    bool isSpec = (nid == 100011 || nid == 100033 || nid == 990031 || nid == 100029);
                    if (route.Filter == "std" && isSpec) continue;
                    if (route.Filter == "special" && !isSpec) continue;
                    if (route.Filter == "can_now")
                    {
                        if (pc.OverallState == CondState.Done || (pc.StepsAvailable <= 0 && pc.StepsBlocked <= 0)) continue;
                    }
                    else if (route.Filter == "broken")
                    {
                        if (pc.OverallState == CondState.Done && pc.StepsConflict <= 0 && pc.StepsMissed <= 0) continue;
                        if (pc.StepsMissed <= 0 && pc.StepsConflict <= 0 && pc.OverallState != CondState.Failed) continue;
                    }
                    flt.Add(pc);
                }
                if (route.Filter == "can_now")
                {
                    flt.Sort(delegate(ProgressCard a, ProgressCard b)
                    {
                        int cmp = b.StepsAvailable.CompareTo(a.StepsAvailable);
                        return cmp != 0 ? cmp : b.StepsBlocked.CompareTo(a.StepsBlocked);
                    });
                }
                cards = flt;
            }

            if (key == "heroine" || key == "mengchang" || key == "ending")
            {
                int collapsibleCount = 0;
                int expandedCount = 0;
                List<string> visibleIds = new List<string>();
                for (int i = 0; i < cards.Count; i++)
                {
                    ProgressCard pc = cards[i];
                    if (pc.HeroineSteps != null && pc.HeroineSteps.Count > 1)
                    {
                        collapsibleCount++;
                        visibleIds.Add(pc.Id);
                        if (expandedHeroines.Contains(pc.Id)) expandedCount++;
                    }
                }
                bool allExp = (collapsibleCount > 0 && expandedCount >= collapsibleCount);
                if (key == "heroine")
                {
                    CodexUI.BuildFilterToolbar(
                        new string[] { "全部 14 红颜", "情圣 10 女主", "4 特殊红颜", "当前可做", "错过/冲突", allExp ? "全部折叠" : "全部展开", "刷新快照" },
                        new string[] { "", "std", "special", "can_now", "broken", allExp ? "__collapse_all" : "__expand_all", "__refresh" },
                        route.Filter ?? "",
                        delegate(string v)
                        {
                            if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                            if (v == "__expand_all")
                            {
                                for (int vi = 0; vi < visibleIds.Count; vi++) expandedHeroines.Add(visibleIds[vi]);
                                CodexUI.RefreshBodyKeepScroll();
                                return;
                            }
                            if (v == "__collapse_all")
                            {
                                expandedHeroines.Clear();
                                CodexUI.RefreshBodyKeepScroll();
                                return;
                            }
                            NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = "";
                            CodexUI.NavigateRoute(nr, false);
                        }, 0, 1, null);
                }
                else if (key == "ending")
                {
                    CodexUI.BuildFilterToolbar(
                        new string[] { allExp ? "折叠全部路线" : "展开全部路线", "立即刷新存档快照（读档后自动同步）" },
                        new string[] { allExp ? "__collapse_all" : "__expand_all", "__refresh" },
                        "",
                        delegate(string v)
                        {
                            if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                            if (v == "__expand_all")
                            {
                                for (int vi = 0; vi < visibleIds.Count; vi++) expandedHeroines.Add(visibleIds[vi]);
                                CodexUI.RefreshBodyKeepScroll();
                                return;
                            }
                            if (v == "__collapse_all")
                            {
                                for (int vi = 0; vi < visibleIds.Count; vi++) expandedHeroines.Remove(visibleIds[vi]);
                                CodexUI.RefreshBodyKeepScroll();
                                return;
                            }
                        }, 0, 1, null);
                }
                else
                {
                    CodexUI.BuildFilterToolbar(
                        new string[] { "全部 15 位男性好友", "仅看未满 100 好友", allExp ? "折叠事件链" : "展开全部事件链", "立即刷新存档快照" },
                        new string[] { "", "unmax", allExp ? "__collapse_all" : "__expand_all", "__refresh" },
                        route.Filter ?? "",
                        delegate(string v)
                        {
                            if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                            if (v == "__expand_all")
                            {
                                for (int vi = 0; vi < visibleIds.Count; vi++) expandedHeroines.Add(visibleIds[vi]);
                                CodexUI.RefreshBodyKeepScroll();
                                return;
                            }
                            if (v == "__collapse_all")
                            {
                                for (int vi = 0; vi < visibleIds.Count; vi++) expandedHeroines.Remove(visibleIds[vi]);
                                CodexUI.RefreshBodyKeepScroll();
                                return;
                            }
                            NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = "";
                            CodexUI.NavigateRoute(nr, false);
                        }, 0, 1, null);
                }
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

            // 再世孟尝：顶部 4 张硬条件倒推链卡片全宽可折叠展示，下方 15 位好友双列紧凑卡片展示结识方法与好感度！
            if (key == "mengchang")
            {
                List<ProgressCard> npcCards = new List<ProgressCard>();
                for (int i = 0; i < cards.Count; i++)
                {
                    ProgressCard pc = cards[i];
                    if (pc.HeroineSteps != null && pc.HeroineSteps.Count > 0)
                        RenderHeroineProgressCard(pc, route.FocusId, snap);
                    else if (pc.NpcId > 0)
                        npcCards.Add(pc);
                    else
                        RenderFullProgressCard(pc, route.FocusId);
                }

                string npcHdrTitle = onlyUnmax
                    ? ("未满 100 的男性好友（共 " + npcCards.Count + " 位 · 附结识方法 · 点击卡片跳最爱礼物）")
                    : ("15 位男性好友 · 结识方法与好感度（点击卡片直接跳转最爱礼物）");
                CodexUI.RenderSubGroupHeader("mengchang_npcs", npcHdrTitle, "", null);

                if (npcCards.Count == 0)
                {
                    CodexUI.RenderEmptyNotice("恭喜！15 位男性好友已全部达到 100 生死之交", "可核对上方 4 条硬性剧情链是否全部完成。");
                }
                else
                {
                    for (int i = 0; i < npcCards.Count; i += 2)
                    {
                        ProgressCard left = npcCards[i];
                        ProgressCard right = (i + 1 < npcCards.Count) ? npcCards[i + 1] : null;
                        RenderAffinityPairRow(left, right);
                    }
                }
                if (!string.IsNullOrEmpty(route.FocusId)) CodexUI.RequestImmediateFocusFlush();
                return;
            }

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].HeroineSteps != null && cards[i].HeroineSteps.Count > 0)
                    RenderHeroineProgressCard(cards[i], route.FocusId, snap);
                else
                    RenderFullProgressCard(cards[i], route.FocusId);
            }
            if (!string.IsNullOrEmpty(route.FocusId)) CodexUI.RequestImmediateFocusFlush();
        }

        // 双列好感与结识卡片行（再世孟尝 15 位男好友 · 上半头像好感与礼物偏好，下半全宽展示精确结识方法）
        static void RenderAffinityPairRow(ProgressCard left, ProgressCard right)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int colGap = 14;
                int cardW = CodexUI.MakeEven((totalW - colGap) / 2);
                int meetLinesL = string.IsNullOrEmpty(left.MeetGuide) ? 0 : CodexUI.EstimateWrappedLines("结识：" + left.MeetGuide, cardW - 32, 15);
                int meetLinesR = (right != null && !string.IsNullOrEmpty(right.MeetGuide)) ? CodexUI.EstimateWrappedLines("结识：" + right.MeetGuide, cardW - 32, 15) : 0;
                int meetLines = Math.Max(2, Math.Max(meetLinesL, meetLinesR));
                int h = CodexUI.MakeEven(96 + meetLines * 20 + 14);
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

            float topY = h * 0.5f;
            CodexUI.DrawAvatar(card.transform, -w * 0.5f + 44f, topY - 46f, 64, c.AvatarQHead, c.AvatarChar, sBd, 4);

            float lx = -w * 0.5f + 88f;
            object nmLbl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY - 22f, 0f)),
                CodexUI.UiFont, c.Title, 20, c.OverallState == CondState.Done ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);
            Ngui.Set(nmLbl, "mEncoding", false);

            int bw = CodexUI.MakeEven(Mathf.Max(90, Mathf.RoundToInt(CodexUI.EstimateTextWidth(c.Badge, 15)) + 20));
            float nameEnd = lx + Math.Max(60f, CodexUI.EstimateTextWidth(c.Title, 20)) + 12f;
            CodexUI.DrawPill(card.transform, nameEnd + bw * 0.5f, topY - 22f, bw, 24, c.Badge, sBg, sBd, sTx, 5);
            CodexUI.DrawActionLink(card.transform, w * 0.5f - 14f, topY - 22f, "送礼 →", c.ActionUri, 6);

            // 实时好感进度条 + 精确数值
            Color barCol = c.OverallState == CondState.Done ? CodexUI.DoneBd : (c.LiveAff >= 60 ? CodexUI.Gold : CodexUI.TealBright);
            CodexUI.DrawProgressBar(card.transform, lx, topY - 48f, w - 204, 9, c.ProgressRatio, barCol, 5);
            object numLbl = Ngui.Label(Ngui.Node("Num", card.transform, new Vector3(w * 0.5f - 16f, topY - 48f, 0f)),
                CodexUI.UiFont, c.RatioText, 16, sTx, 6, "Right", "Right", false, 0);
            Ngui.Set(numLbl, "mEncoding", false);

            object sub = Ngui.Label(Ngui.Node("Sub", card.transform, new Vector3(lx, topY - 72f, 0f)),
                CodexUI.UiFont, "偏好：" + c.Summary, 15, CodexUI.Gold, 5, "Left", "Left", false, 0);
            Ngui.Set(sub, "mEncoding", false);
            CodexUI.FitSingleLine(sub, w - 108, 22);

            if (!string.IsNullOrEmpty(c.MeetGuide))
            {
                UiKit.Solid(Ngui.Node("Div", card.transform, new Vector3(0f, topY - 90f, 0f)), CodexUI.DividerCol, w - 28, 1, 4);
                Color meetCol = c.LiveAff < 0 ? new Color(1.00f, 0.88f, 0.56f, 1f) : CodexUI.MistText;
                object meetLbl = Ngui.Label(Ngui.Node("Meet", card.transform, new Vector3(-w * 0.5f + 16f, topY - 98f, 0f)),
                    CodexUI.UiFont, "结识：" + c.MeetGuide, 15, meetCol, 5, "TopLeft", "Left", true, w - 32);
                Ngui.Set(meetLbl, "mEncoding", false);
            }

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

        static void GetStepColors(HeroineStepItem st, out Color rowBg, out Color barCol, out Color badgeBg, out Color badgeBd, out Color badgeTx)
        {
            switch (st.State)
            {
                case HeroineStepState.Done:
                    rowBg = new Color(0.032f, 0.125f, 0.104f, 0.88f);
                    barCol = CodexUI.DoneBd;
                    badgeBg = CodexUI.DoneBg; badgeBd = CodexUI.DoneBd; badgeTx = CodexUI.DoneTx;
                    break;
                case HeroineStepState.AvailableNow:
                    if (st.IsUrgent)
                    {
                        rowBg = new Color(0.110f, 0.145f, 0.088f, 0.94f);
                        barCol = new Color(0.98f, 0.68f, 0.24f, 1f);
                        badgeBg = new Color(0.32f, 0.18f, 0.05f, 0.95f);
                        badgeBd = new Color(0.98f, 0.72f, 0.28f, 0.96f);
                        badgeTx = new Color(1.00f, 0.93f, 0.70f, 1f);
                    }
                    else
                    {
                        rowBg = new Color(0.042f, 0.158f, 0.146f, 0.92f);
                        barCol = CodexUI.TealBright;
                        badgeBg = new Color(0.06f, 0.28f, 0.25f, 0.94f);
                        badgeBd = CodexUI.TealBright;
                        badgeTx = new Color(0.84f, 0.99f, 0.94f, 1f);
                    }
                    break;
                case HeroineStepState.InWindowBlocked:
                    rowBg = new Color(0.095f, 0.090f, 0.052f, 0.90f);
                    barCol = CodexUI.Gold;
                    badgeBg = CodexUI.ProgBg; badgeBd = CodexUI.ProgBd; badgeTx = CodexUI.ProgTx;
                    break;
                case HeroineStepState.Missed:
                case HeroineStepState.Conflict:
                    rowBg = new Color(0.135f, 0.048f, 0.054f, 0.92f);
                    barCol = CodexUI.FailBd;
                    badgeBg = CodexUI.FailBg; badgeBd = CodexUI.FailBd; badgeTx = CodexUI.FailTx;
                    break;
                default: // Upcoming
                    rowBg = new Color(0.024f, 0.062f, 0.084f, 0.76f);
                    barCol = CodexUI.LockBd;
                    badgeBg = CodexUI.LockBg; badgeBd = CodexUI.LockBd; badgeTx = CodexUI.LockTx;
                    break;
            }
        }

        // 红颜全流程事件时间轴卡片（起止回合 · 地点 · 门槛前置 · 冲突断链 · 当前可做与剩余回合）
        static void RenderHeroineProgressCard(ProgressCard c, string focusId, SaveSnapshot snap)
        {
            bool isFocus = !string.IsNullOrEmpty(focusId) && string.Equals(c.Id, focusId, StringComparison.OrdinalIgnoreCase);

            CodexUI.EnqueueRender(delegate
            {
                bool hideSpoiler = c.IsSpoiler && !isFocus && !CodexUI.SpoilerOverride;
                int w = CodexUI.WorkW - 56;
                int innerW = w - 36;
                int bodyTextW = innerW - 44;

                int condHeadRows = (!hideSpoiler && c.Conds.Count > 0) ? ((c.Conds.Count + 1) / 2) : 0;
                bool hasEndArt = !hideSpoiler && !string.IsNullOrEmpty(c.EndingImage);
                bool hasIconSpec = !hideSpoiler && !hasEndArt && !string.IsNullOrEmpty(c.IconSpec);
                int leftWReserve = hasEndArt ? 128 : 114;
                string sumTextRaw = hideSpoiler ? "此条目含后期剧情剧透，详细事件流程与结局画卷已默认折叠。" : c.Summary;
                int sumLines = CodexUI.EstimateWrappedLines(sumTextRaw, w - leftWReserve - 16, 16);
                bool multiSum = !hideSpoiler && sumLines >= 2;
                int sumExtra = multiSum ? 18 : 0;
                int minHdrH = hasEndArt ? 156 : (c.Conds.Count > 0 ? 114 : 98);
                int headerH = hideSpoiler ? 124 : Math.Max(minHdrH, 104 + sumExtra + condHeadRows * 28 + 10);

                // 预先计算可见事件行精准高度（默认折叠仅显示下一步或断链关键一步，杜绝截断或重叠）
                int totalSteps = hideSpoiler ? 0 : c.HeroineSteps.Count;
                bool canCollapse = !hideSpoiler && totalSteps > 1;
                bool isExpanded = !canCollapse || expandedHeroines.Contains(c.Id);
                List<int> visibleIdx = new List<int>();
                if (!hideSpoiler && totalSteps > 0)
                {
                    if (isExpanded)
                    {
                        for (int i = 0; i < totalSteps; i++) visibleIdx.Add(i);
                    }
                    else
                    {
                        int pick = PickCollapsedStepIndex(c);
                        if (pick >= 0 && pick < totalSteps) visibleIdx.Add(pick);
                    }
                }

                int visCount = visibleIdx.Count;
                int[] rowHeights = new int[visCount];
                int[] reqHeights = new int[visCount];
                string[] confDisplays = new string[visCount];
                int sumStepsH = 0;

                if (!hideSpoiler)
                {
                    for (int vi = 0; vi < visCount; vi++)
                    {
                        HeroineStepItem st = c.HeroineSteps[visibleIdx[vi]];
                        bool showReq = !string.IsNullOrEmpty(st.ReqSummary) && st.ReqSummary != "无前置门槛";
                        int rH = 0;
                        if (showReq)
                        {
                            int rLines = CodexUI.EstimateWrappedLines("前置/门槛：" + st.ReqSummary, bodyTextW, 16);
                            rH = rLines * 22 + 4;
                        }
                        reqHeights[vi] = rH;

                        string cDisp = "";
                        if ((st.State == HeroineStepState.Conflict) && !string.IsNullOrEmpty(st.TriggeredReason))
                            cDisp = "【断链原因】" + st.TriggeredReason + (string.IsNullOrEmpty(st.ConflictText) ? "" : ("  |  要点：" + st.ConflictText));
                        else if (!string.IsNullOrEmpty(st.ConflictText))
                            cDisp = "【冲突/要点】" + st.ConflictText;
                        confDisplays[vi] = cDisp;

                        int cH = 0;
                        if (!string.IsNullOrEmpty(cDisp))
                        {
                            int cLines = CodexUI.EstimateWrappedLines(cDisp, bodyTextW, 16);
                            cH = cLines * 22 + 4;
                        }
                        int rowH = CodexUI.MakeEven(34 + rH + cH + 10);
                        rowHeights[vi] = rowH;
                        sumStepsH += rowH + 6;
                    }
                }

                int timelineHdrH = hideSpoiler ? 0 : 38;
                int h = CodexUI.MakeEven(headerH + timelineHdrH + sumStepsH + 14);
                float cy = CodexUI.AllocCursorY(h, 14f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy + h * 0.5f - 146f);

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

                // ── 顶部头区（画卷贴顶，不垂直悬浮）──
                float lx;
                int leftReserve;
                if (hasEndArt)
                {
                    int scrollH = 138;
                    int scrollW = 80;
                    CodexUI.DrawEndingArt(card.transform, -w * 0.5f + 18f + scrollW * 0.5f, h * 0.5f - 82f, scrollW, scrollH, c.EndingImage, c.AvatarChar, sBd, 4, false);
                    lx = -w * 0.5f + 112f;
                    leftReserve = 128;
                }
                else if (hasIconSpec)
                {
                    CodexUI.DrawTypedIcon(card.transform, -w * 0.5f + 50f, h * 0.5f - 48f, 68, c.IconSpec, c.AvatarChar, sBd, 4);
                    lx = -w * 0.5f + 98f;
                    leftReserve = 114;
                }
                else
                {
                    CodexUI.DrawAvatar(card.transform, -w * 0.5f + 50f, h * 0.5f - 48f, 68, c.AvatarQHead, c.AvatarChar, sBd, 4);
                    lx = -w * 0.5f + 98f;
                    leftReserve = 114;
                }

                float titleY = h * 0.5f - 28f;
                int actW = string.IsNullOrEmpty(c.ActionUri) ? 0
                    : CodexUI.MakeEven(Mathf.Max(104, Mathf.RoundToInt(CodexUI.EstimateTextWidth(c.ActionLabel, 16)) + 26));
                float badgeRight = actW > 0 ? (w * 0.5f - 16f - actW - 12f) : (w * 0.5f - 18f);
                int bdgW = 0;
                if (!string.IsNullOrEmpty(c.Badge))
                {
                    bdgW = CodexUI.MakeEven(Mathf.Max(110, Mathf.RoundToInt(CodexUI.EstimateTextWidth(c.Badge, 16)) + 24));
                    CodexUI.DrawPill(card.transform, badgeRight - bdgW * 0.5f, titleY, bdgW, 28, c.Badge, sBg, sBd, sTx, 6);
                }
                if (!string.IsNullOrEmpty(c.RatioText))
                {
                    object rLbl = Ngui.Label(Ngui.Node("RatioTx", card.transform, new Vector3(badgeRight - bdgW - 14f, titleY, 0f)),
                        CodexUI.UiFont, c.RatioText, 16, sTx, 6, "Right", "Right", false, 0);
                    Ngui.Set(rLbl, "mEncoding", false);
                }
                if (actW > 0)
                    CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, titleY, c.ActionLabel, c.ActionUri, 6);

                object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx, titleY, 0f)),
                    CodexUI.UiFont, c.Title, 22, c.OverallState == CondState.Done ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(tl, "mEncoding", false);
                UiKit.Shadow(tl);

                string stepKind = string.IsNullOrEmpty(c.StepsLabel) ? "关键事件" : c.StepsLabel;
                float stepPillX = lx + CodexUI.EstimateTextWidth(c.Title, 22) + 14f;
                string stepRatioTxt = stepKind + " " + c.StepsDone + "/" + c.HeroineSteps.Count +
                    (c.StepsAvailable > 0 ? (" · 可做" + c.StepsAvailable) : "");
                int spW = CodexUI.MakeEven(Mathf.Max(104, Mathf.RoundToInt(CodexUI.EstimateTextWidth(stepRatioTxt, 15)) + 20));
                if (stepPillX + spW < badgeRight - bdgW - 130f)
                {
                    CodexUI.DrawPill(card.transform, stepPillX + spW * 0.5f, titleY, spW, 26, stepRatioTxt,
                        new Color(0.05f, 0.14f, 0.18f, 0.92f), CodexUI.TealBright, CodexUI.MistText, 5);
                }

                if (multiSum)
                {
                    object sum = Ngui.Label(Ngui.Node("Sum", card.transform, new Vector3(lx, h * 0.5f - 48f, 0f)),
                        CodexUI.UiFont, sumTextRaw, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - leftReserve - 16);
                    Ngui.Set(sum, "mEncoding", false);
                }
                else
                {
                    object sum = Ngui.Label(Ngui.Node("Sum", card.transform, new Vector3(lx, h * 0.5f - 58f, 0f)),
                        CodexUI.UiFont, sumTextRaw, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(sum, "mEncoding", false);
                    CodexUI.FitSingleLine(sum, w - leftReserve, 24);
                }

                Color barFill = c.OverallState == CondState.Done ? CodexUI.DoneBd :
                                (c.OverallState == CondState.Failed ? CodexUI.FailBd : CodexUI.Gold);
                CodexUI.DrawProgressBar(card.transform, lx, h * 0.5f - (80f + sumExtra), w - leftReserve, 8, c.ProgressRatio, barFill, 5);

                if (hideSpoiler)
                {
                    GameObject spBtn = Ngui.Node("SpoilerBtn", card.transform, new Vector3(lx + 86f, h * 0.5f - 104f, 0f));
                    UiKit.RoundSolid(spBtn.transform, "Bg", Vector3.zero, 172, 28, 7, CodexUI.ProgBg, 6);
                    UiKit.RoundFrame(spBtn.transform, "Bd", Vector3.zero, 172, 28, 7, 1, CodexUI.Gold, 7);
                    object spTx = Ngui.Label(Ngui.Node("Tx", spBtn.transform, Vector3.zero),
                        CodexUI.UiFont, "展开防剧透 →", 16, CodexUI.ProgTx, 8, "Center", "Center", false, 0);
                    Ngui.Set(spTx, "mEncoding", false);
                    Ngui.Box(spBtn, 172, 28, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(spBtn);
                    Ngui.Click(spBtn, delegate { CodexUI.SpoilerOverride = true; CodexUI.RefreshBody(false); });
                }
                else
                {
                    // 头区摘要条件网格（好感/完结标记/特殊互斥，28px紧凑行高）
                    if (c.Conds.Count > 0)
                    {
                        float condStartY = h * 0.5f - (104f + sumExtra);
                        int condSpanW = w - leftReserve;
                        bool singleCond = c.Conds.Count == 1;
                        int colW = singleCond ? condSpanW : (condSpanW - 14) / 2;
                        for (int idx = 0; idx < c.Conds.Count; idx++)
                        {
                            CondItem ci = c.Conds[idx];
                            int rIdx = idx / 2;
                            int cIdx = idx % 2;
                            float cx = lx + cIdx * (colW + 14f);
                            float cyRow = condStartY - rIdx * 28f;

                            Color cb, cbd, ct;
                            CodexUI.GetStateColors(ci.State, out cb, out cbd, out ct);
                            UiKit.Circle(Ngui.Node("Dot_" + idx, card.transform, new Vector3(cx + 6f, cyRow, 0f)), cbd, 10, 5);

                            object cl = Ngui.Label(Ngui.Node("CL_" + idx, card.transform, new Vector3(cx + 18f, cyRow, 0f)),
                                CodexUI.UiFont, ci.Label, 16, ci.State == CondState.Done ? CodexUI.MistText : CodexUI.Ivory, 5, "Left", "Left", false, 0);
                            Ngui.Set(cl, "mEncoding", false);
                            int clMaxW = ci.Ratio >= 0f ? (colW - 210) : (singleCond ? 220 : (colW - 240));
                            CodexUI.FitSingleLine(cl, Math.Max(90, clMaxW), 22);

                            if (ci.Ratio >= 0f)
                                CodexUI.DrawProgressBar(card.transform, cx + colW - 186f, cyRow, 60, 7, ci.Ratio, cbd, 5);

                            object cv = Ngui.Label(Ngui.Node("CV_" + idx, card.transform, new Vector3(cx + colW - 4f, cyRow, 0f)),
                                CodexUI.UiFont, ci.ValueText, 16, ct, 5, "Right", "Right", false, 0);
                            Ngui.Set(cv, "mEncoding", false);
                            CodexUI.FitSingleLine(cv, ci.Ratio >= 0f ? 120 : 220, 22);
                        }
                    }

                    // ── 事件全流程明细区 ──
                    float secTopY = h * 0.5f - headerH;
                    float innerLeft = -w * 0.5f + 18f;
                    UiKit.Solid(Ngui.Node("SecDiv", card.transform, new Vector3(0f, secTopY, 0f)), CodexUI.DividerCol, innerW, 2, 4);

                    int btnW = 0;
                    if (canCollapse)
                    {
                        string toggleTxt = isExpanded ? "收起流程 ▲" : ("展开全部 " + totalSteps + " 步 ▼");
                        btnW = CodexUI.MakeEven(Mathf.Max(116, Mathf.RoundToInt(CodexUI.EstimateTextWidth(toggleTxt, 15)) + 26));
                        GameObject tBtn = Ngui.Node("BtnToggle", card.transform, new Vector3(w * 0.5f - 18f - btnW * 0.5f, secTopY - 19f, 0f));
                        Color bgN = isExpanded ? new Color(0.11f, 0.28f, 0.32f, 0.94f) : new Color(0.06f, 0.19f, 0.23f, 0.92f);
                        Color bgH = new Color(0.13f, 0.36f, 0.42f, 0.98f);
                        Color bdN = isExpanded ? CodexUI.Gold : CodexUI.TealBright;
                        Color txC = isExpanded ? CodexUI.Gold : CodexUI.Ivory;
                        RoundRef bgR = UiKit.RoundSolid(tBtn.transform, "Bg", Vector3.zero, btnW, 26, 13, bgN, 6);
                        RoundRef bdR = UiKit.RoundFrame(tBtn.transform, "Bd", Vector3.zero, btnW, 26, 13, 1, bdN, 7);
                        object btnLbl = Ngui.Label(Ngui.Node("Lbl", tBtn.transform, Vector3.zero),
                            CodexUI.UiFont, toggleTxt, 15, txC, 8, "Center", "Center", false, 0);
                        Ngui.Set(btnLbl, "mEncoding", false);
                        Ngui.Box(tBtn, btnW, 26, CodexUI.Style.Trigger);
                        UiKit.AddRoundHover(tBtn, bgR, bgN, bgH, bdR, bdN, CodexUI.Gold);
                        CodexUI.WireMainScroll(tBtn);
                        string capId = c.Id;
                        Ngui.Click(tBtn, delegate
                        {
                            if (expandedHeroines.Contains(capId)) expandedHeroines.Remove(capId);
                            else expandedHeroines.Add(capId);
                            CodexUI.RefreshBodyKeepScroll();
                        });
                    }

                    string nowStr = (snap != null && snap.HasSave && snap.Round > 0 && snap.Round <= 180)
                        ? ("当前：第 " + snap.Round + "/180 回合 (" + ProgressEvaluator.ShortCnDate(snap.Round) + ")")
                        : (snap != null && snap.HasSave ? ("当前：" + snap.SceneCn) : "");
                    int nowW = 0;
                    if (!string.IsNullOrEmpty(nowStr))
                    {
                        float nowRightX = canCollapse ? (w * 0.5f - 18f - btnW - 12f) : (w * 0.5f - 20f);
                        object nowLbl = Ngui.Label(Ngui.Node("NowRound", card.transform, new Vector3(nowRightX, secTopY - 19f, 0f)),
                            CodexUI.UiFont, nowStr, 16, CodexUI.MistText, 5, "Right", "Right", false, 0);
                        Ngui.Set(nowLbl, "mEncoding", false);
                        nowW = Math.Min(250, Mathf.RoundToInt(CodexUI.EstimateTextWidth(nowStr, 16)) + 14);
                        CodexUI.FitSingleLine(nowLbl, 250, 24);
                    }

                    string secTxt;
                    Color secCol;
                    if (isExpanded)
                    {
                        secTxt = stepKind + "全流程（共 " + totalSteps + " 步 · 起止回合 · 前置门槛 · 冲突点）";
                        secCol = CodexUI.Gold;
                    }
                    else
                    {
                        HeroineStepItem focusSt = visCount > 0 ? c.HeroineSteps[visibleIdx[0]] : null;
                        if (focusSt != null && (focusSt.State == HeroineStepState.Conflict || focusSt.State == HeroineStepState.Missed))
                        {
                            secTxt = stepKind + " · 断链步骤（已折叠，共 " + totalSteps + " 步）";
                            secCol = CodexUI.FailTx;
                        }
                        else if (c.OverallState == CondState.Done)
                        {
                            secTxt = stepKind + " · 已达成（已折叠，共 " + totalSteps + " 步）";
                            secCol = CodexUI.DoneTx;
                        }
                        else
                        {
                            secTxt = stepKind + " · 下一步（已折叠，已完成 " + c.StepsDone + "/" + totalSteps + " 步）";
                            secCol = CodexUI.Gold;
                        }
                    }
                    object secTitle = Ngui.Label(Ngui.Node("SecTitle", card.transform, new Vector3(innerLeft + 4f, secTopY - 19f, 0f)),
                        CodexUI.UiFont, secTxt, 16, secCol, 5, "Left", "Left", false, 0);
                    Ngui.Set(secTitle, "mEncoding", false);
                    CodexUI.FitSingleLine(secTitle, Math.Max(180, innerW - (canCollapse ? btnW + 20 : 0) - nowW), 24);

                    float curRowTop = secTopY - 38f;
                    for (int vi = 0; vi < visCount; vi++)
                    {
                        int stIdx = visibleIdx[vi];
                        HeroineStepItem st = c.HeroineSteps[stIdx];
                        int rowH = rowHeights[vi];
                        float rowCy = curRowTop - rowH * 0.5f;

                        Color rBg, rBar, pBg, pBd, pTx;
                        GetStepColors(st, out rBg, out rBar, out pBg, out pBd, out pTx);

                        GameObject rowGo = Ngui.Node("Step_" + stIdx, card.transform, new Vector3(0f, rowCy, 0f));
                        UiKit.RoundSolid(rowGo.transform, "Bg", Vector3.zero, innerW, rowH, 8, rBg, 4);
                        UiKit.Solid(Ngui.Node("Bar", rowGo.transform, new Vector3(-innerW * 0.5f + 4f, 0f, 0f)), rBar, 4, Math.Max(14, rowH - 12), 5);

                        float rLeft = -innerW * 0.5f;
                        float rRight = innerW * 0.5f;
                        float line1Y = rowH * 0.5f - 18f;

                        object seqLbl = Ngui.Label(Ngui.Node("Seq", rowGo.transform, new Vector3(rLeft + 14f, line1Y, 0f)),
                            CodexUI.UiFont, st.Seq.ToString("00"), 16, rBar, 6, "Left", "Left", false, 0);
                        Ngui.Set(seqLbl, "mEncoding", false);

                        int modeW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(st.Mode, 15)) + 18, 86, 152));
                        CodexUI.DrawPill(rowGo.transform, rLeft + 40f + modeW * 0.5f, line1Y, modeW, 24, st.Mode,
                            new Color(0.04f, 0.11f, 0.14f, 0.92f), new Color(0.20f, 0.48f, 0.54f, 0.72f), CodexUI.MistText, 5);

                        int pillW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(st.StatusBadge, 15)) + 22, 126, 184));
                        CodexUI.DrawPill(rowGo.transform, rRight - 10f - pillW * 0.5f, line1Y, pillW, 26, st.StatusBadge, pBg, pBd, pTx, 6);

                        Color winCol = st.State == HeroineStepState.Missed ? CodexUI.FailTx :
                                       (st.State == HeroineStepState.AvailableNow ? CodexUI.DoneTx :
                                       (st.State == HeroineStepState.InWindowBlocked ? CodexUI.Gold : CodexUI.MistText));
                        float winRight = rRight - 10f - pillW - 12f;
                        object winLbl = Ngui.Label(Ngui.Node("Win", rowGo.transform, new Vector3(winRight, line1Y, 0f)),
                            CodexUI.UiFont, st.WindowText, 16, winCol, 6, "Right", "Right", false, 0);
                        Ngui.Set(winLbl, "mEncoding", false);
                        CodexUI.FitSingleLine(winLbl, 250, 22);

                        float titleX = rLeft + 40f + modeW + 10f;
                        int titleMaxW = Math.Max(140, (int)(winRight - 264f - titleX));
                        Color titleCol = st.State == HeroineStepState.Done ? CodexUI.DoneTx :
                                         ((st.State == HeroineStepState.Missed || st.State == HeroineStepState.Conflict) ? CodexUI.FailTx : CodexUI.Ivory);
                        string stHeading = st.Title;
                        object stepTl = Ngui.Label(Ngui.Node("Title", rowGo.transform, new Vector3(titleX, line1Y, 0f)),
                            CodexUI.UiFont, stHeading, 17, titleCol, 6, "Left", "Left", false, 0);
                        Ngui.Set(stepTl, "mEncoding", false);
                        CodexUI.FitSingleLine(stepTl, titleMaxW, 24);

                        float yText = rowH * 0.5f - 34f;
                        float bodyLeftX = rLeft + 30f;
                        if (reqHeights[vi] > 0)
                        {
                            Color reqCol = st.State == HeroineStepState.InWindowBlocked ? new Color(1.00f, 0.88f, 0.56f, 1f) : CodexUI.MistText;
                            object reqLbl = Ngui.Label(Ngui.Node("Req", rowGo.transform, new Vector3(bodyLeftX, yText, 0f)),
                                CodexUI.UiFont, "前置/门槛：" + st.ReqSummary, 16, reqCol, 6, "TopLeft", "Left", true, bodyTextW);
                            Ngui.Set(reqLbl, "mEncoding", false);
                            yText -= reqHeights[vi];
                        }
                        if (!string.IsNullOrEmpty(confDisplays[vi]))
                        {
                            Color confCol = st.State == HeroineStepState.Conflict ? CodexUI.FailTx : new Color(0.96f, 0.82f, 0.52f, 0.96f);
                            object confLbl = Ngui.Label(Ngui.Node("Conf", rowGo.transform, new Vector3(bodyLeftX, yText, 0f)),
                                CodexUI.UiFont, confDisplays[vi], 16, confCol, 6, "TopLeft", "Left", true, bodyTextW);
                            Ngui.Set(confLbl, "mEncoding", false);
                        }

                        curRowTop -= (rowH + 6f);
                    }
                }

                Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }
    }
}
