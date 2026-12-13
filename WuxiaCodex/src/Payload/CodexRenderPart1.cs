// CodexRenderPart1.cs - 第一部分：攻略与情报显示（含四城、忘忧谷、终局大地图全五线及全图鉴速查）。
// 离线/读档均可用；读档后自动在支线、武功、装备、人物送礼卡片上叠加实时达成/收集/好感角标。
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderPart1
    {
        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            string key = route.SubKey ?? "scene:dukang";
            if (key.StartsWith("scene:", StringComparison.OrdinalIgnoreCase))
            {
                RenderScene(key.Substring(6), route, snap);
                return;
            }
            if (key == "ref") { RenderRefGuides(route); return; }
            if (key == "cond") { RenderConditions(route); return; }
            if (key == "ma") { RenderMartialArts(route, snap); return; }
            if (key == "ng") { RenderNeigongs(route, snap); return; }
            if (key == "eq") { RenderEquips(route, snap); return; }
            if (key == "tal") { RenderTalents(route, snap); return; }
            if (key == "store") { RenderStores(route, snap); return; }
            if (key == "gift") { RenderGifts(route, snap); return; }
            RenderScene("dukang", route, snap);
        }

        // ── 1. 大场景与终局大地图全攻略 ────────────────────────────────────────
        static void RenderScene(string sceneId, NavRoute route, SaveSnapshot snap)
        {
            SceneInfo sc = CodexData.FindScene(sceneId);
            if (sc == null)
            {
                List<SceneInfo> all = CodexData.Scenes();
                if (all.Count > 0) sc = all[0];
            }
            if (sc == null)
            {
                CodexUI.RenderEmptyNotice("场景数据缺失", "请检查 Mods/WuxiaCodex/data/scenes.tsv 是否存在。");
                return;
            }

            // 顶栏快速切换按钮（前期四城 / 终局五线）
            string[] qLbls = new string[] { "杜康村", "洛阳城", "杭州城", "成都城", "忘忧谷", "盟主线", "天王线", "龙王线", "东厂大忠", "动物伙伴" };
            string[] qIds = new string[] { "dukang", "luoyang", "hangzhou", "chengdu", "wangyou", "end_mengzhu", "end_tianwang", "end_longwang", "end_court", "end_animals" };
            CodexUI.BuildFilterToolbar(qLbls, qIds, sc.Id, delegate(string v)
            {
                CodexUI.Navigate("codex://guide/scene/" + v, true);
            }, 0, 1, null);

            bool hasSave = snap != null && snap.HasSave;
            // 防剧透判定：未进入终局大地图（养成中 round < 175）且开启防剧透开关时折叠终局路线
            bool inEndgame = hasSave && (!snap.InDevelop && snap.Round >= 175 ||
                snap.SceneCode == "M0020" || snap.SceneCode == "M0030" || snap.SceneCode == "M0039" || snap.SceneCode == "M0026");
            if (sc.IsSpoiler && Config.SpoilerGuard && !inEndgame && !CodexUI.SpoilerOverride)
            {
                CodexUI.RenderSpoilerGate(sc.Name + "（" + sc.Timing + "）", delegate
                {
                    CodexUI.SpoilerOverride = true;
                    CodexUI.RefreshBody(false);
                });
                return;
            }

            // 计算本场景已打勾支线数（读档时）
            int doneSteps = 0, trackedSteps = 0;
            if (hasSave)
            {
                for (int i = 0; i < sc.Steps.Count; i++)
                {
                    SceneStep st = sc.Steps[i];
                    if (!string.IsNullOrEmpty(st.FlagId) || !string.IsNullOrEmpty(st.BoxId))
                    {
                        trackedSteps++;
                        if ((!string.IsNullOrEmpty(st.FlagId) && snap.HasFlag(st.FlagId)) ||
                            (!string.IsNullOrEmpty(st.BoxId) && snap.HasChest(st.BoxId)))
                            doneSteps++;
                    }
                }
            }

            string badge = (hasSave && trackedSteps > 0) ? ("已查完成 " + doneSteps + "/" + trackedSteps) : sc.Timing;
            float ratio = (hasSave && trackedSteps > 0) ? ((float)doneSteps / trackedSteps) : -1f;
            string warn = "";
            if (hasSave && sc.Id == "hangzhou" && snap.Round <= 73)
            {
                int minArt = Math.Min(Math.Min(snap.Prop(4, 0), snap.Prop(4, 1)), Math.Min(snap.Prop(4, 5), snap.Prop(4, 4)));
                int app = snap.Prop(3, 6);
                if (minArt < 40 || app < 70 || snap.Money < 10000)
                    warn = "【行前自检】当前琴棋书画最低 " + minArt + "/40 · 鉴定 " + app + "/70 · 金钱 " + snap.Money + "（建议达标后再进杭州！）";
            }
            else if (hasSave && sc.Id == "luoyang" && snap.Round <= 30)
            {
                int savvy = snap.Prop(0, 4);
                warn = "【行前自检】当前悟性 " + savvy + "/100 · 金钱 " + snap.Money + "（学无敌极限流需杜康鸡神功+悟性100，扫当铺建议带 2 万钱）";
            }

            CodexUI.RenderBannerCard(sc.Name + "攻略", sc.Timing + "  |  " + sc.Overview, badge, ratio, warn);

            for (int i = 0; i < sc.Steps.Count; i++)
            {
                SceneStep st = sc.Steps[i];
                bool isDone = hasSave && (
                    (!string.IsNullOrEmpty(st.FlagId) && snap.HasFlag(st.FlagId)) ||
                    (!string.IsNullOrEmpty(st.BoxId) && snap.HasChest(st.BoxId)));

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = 122;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("Step_" + st.Index, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isDone ? new Color(0.032f, 0.118f, 0.098f, 0.90f) : CodexUI.CardBg;
                    Color bd = isDone ? CodexUI.DoneBd : (st.Tag == "警示" ? CodexUI.FailBd : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, 1, bd, 3);

                    // 序号圆徽 + 分类标签
                    Color numBg = isDone ? CodexUI.DoneBd : (st.Tag == "警示" ? CodexUI.FailBd : CodexUI.TealBright);
                    UiKit.Circle(Ngui.Node("NumDot", card.transform, new Vector3(-w * 0.5f + 28f, 32f, 0f)), numBg, 30, 4);
                    Ngui.Label(Ngui.Node("NumTx", card.transform, new Vector3(-w * 0.5f + 28f, 32f, 0f)),
                        CodexUI.UiFont, isDone ? "成" : st.Index.ToString(), 16, new Color(0.02f, 0.06f, 0.08f, 1f), 5, "Center", "Center", false, 0);

                    Color tBg = st.Tag == "警示" ? CodexUI.FailBg : (st.Tag == "绝学" || st.Tag == "路线" ? CodexUI.ProgBg : CodexUI.LockBg);
                    Color tBd = st.Tag == "警示" ? CodexUI.FailBd : (st.Tag == "绝学" || st.Tag == "路线" ? CodexUI.Gold : CodexUI.TealBright);
                    Color tTx = st.Tag == "警示" ? CodexUI.FailTx : (st.Tag == "绝学" || st.Tag == "路线" ? CodexUI.ProgTx : CodexUI.MistText);
                    CodexUI.DrawPill(card.transform, -w * 0.5f + 90f, 32f, 74, 26, st.Tag, tBg, tBd, tTx, 5);

                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(-w * 0.5f + 138f, 32f, 0f)),
                        CodexUI.UiFont, st.Title, 20, isDone ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);
                    CodexUI.FitSingleLine(tl, w - 340, 28);

                    if (isDone)
                        CodexUI.DrawPill(card.transform, w * 0.5f - 216f, 32f, 88, 26, "已完成", CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);

                    if (!string.IsNullOrEmpty(st.LinkUri))
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, 32f, "关联详情 →", st.LinkUri, 6);

                    object dt = Ngui.Label(Ngui.Node("Detail", card.transform, new Vector3(-w * 0.5f + 20f, 8f, 0f)),
                        CodexUI.UiFont, st.Detail, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - 42);
                    Ngui.Set(dt, "mEncoding", false);
                    Ngui.Set(dt, "mMaxLineCount", 3);
                    Ngui.MarkChanged(dt);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 2. 专题速查（新手5铁律 / 180回合轴 / 全问答答案 / 毕业搭配 / 小游戏）──
        static void RenderRefGuides(NavRoute route)
        {
            List<RefGuideInfo> all = CodexData.RefGuides();
            string[] lbls = new string[all.Count];
            string[] vals = new string[all.Count];
            for (int i = 0; i < all.Count; i++) { lbls[i] = all[i].Title; vals[i] = all[i].Id; }
            string active = !string.IsNullOrEmpty(route.FocusId) ? route.FocusId : (string.IsNullOrEmpty(route.Filter) && all.Count > 0 ? all[0].Id : route.Filter);

            CodexUI.BuildFilterToolbar(lbls, vals, active, delegate(string v)
            {
                NavRoute nr = route.Clone();
                nr.Filter = v; nr.FocusId = v;
                CodexUI.NavigateRoute(nr, false);
            }, 0, 1, null);

            RefGuideInfo chosen = all.Count > 0 ? all[0] : null;
            for (int i = 0; i < all.Count; i++) if (all[i].Id == active) { chosen = all[i]; break; }
            if (chosen == null) return;

            CodexUI.RenderBannerCard(chosen.Title, "基于 v1.0.3.1 原版表与源码实测提炼，零废话、随查随用。", chosen.Paragraphs.Length + " 条要点", -1f, "");

            for (int i = 0; i < chosen.Paragraphs.Length; i++)
            {
                string para = chosen.Paragraphs[i];
                int idx = i;
                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int estLines = Math.Max(2, CodexUI.EstimateWrappedLines(para, w - 46, 17));
                    int h = Math.Max(74, estLines * 26 + 28);
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("RefPara_" + idx, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, CodexUI.CardBg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, 1, CodexUI.CardBd, 3);
                    UiKit.RoundSolid(card.transform, "Accent", new Vector3(-w * 0.5f + 6f, 0f, 0f), 4, h - 20, 2, CodexUI.TealBright, 4);

                    object l = Ngui.Label(Ngui.Node("Txt", card.transform, new Vector3(-w * 0.5f + 22f, h * 0.5f - 14f, 0f)),
                        CodexUI.UiFont, para, 17, CodexUI.Ivory, 5, "TopLeft", "Left", true, w - 46);
                    Ngui.Set(l, "mEncoding", false);
                    Ngui.MarkChanged(l);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 3. 全 60 武功招式图鉴 ───────────────────────────────────────────────
        static void RenderMartialArts(NavRoute route, SaveSnapshot snap)
        {
            List<MartialArtInfo> all = CodexData.MartialArts();
            string[] cats = new string[] { "", "拳掌", "指爪", "腿法", "剑法", "刀法", "棍法", "短柄", "暗器", "琴功", "双武" };
            string[] catLbls = new string[] { "全部(60)", "拳掌", "指爪", "腿法", "剑法", "刀法", "棍法", "短柄", "暗器", "琴功", "双武" };

            // 若有 FocusId，确保定位到所在页或解除分类过滤
            int focusId;
            int.TryParse(route.FocusId ?? "", out focusId);
            string filter = focusId > 0 ? "" : (route.Filter ?? "");

            List<MartialArtInfo> shown = new List<MartialArtInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (!string.IsNullOrEmpty(filter) && all[i].Category != filter) continue;
                if (all[i].Id == focusId) focusIdx = shown.Count;
                shown.Add(all[i]);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(catLbls, cats, filter, delegate(string v)
            {
                NavRoute nr = route.Clone();
                nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.Page = p; nr.FocusId = "";
                CodexUI.NavigateRoute(nr, false);
            });

            bool hasSave = snap != null && snap.HasSave;
            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);

            CodexUI.RenderBannerCard("武功招式图鉴" + (string.IsNullOrEmpty(filter) ? "" : (" · " + filter)),
                "全 60 门主角可习武功，含隐藏属性加成 %、招式伤害/内耗/CD 与完整获取链。",
                "本页 " + (start + 1) + "-" + end + " / 共 " + shown.Count, -1f, "");

            for (int i = start; i < end; i++)
            {
                MartialArtInfo m = shown[i];
                bool isFocus = (m.Id == focusId);
                int lv = hasSave ? snap.RoutineLv(m.Id) : 0;

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = 130;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    if (isFocus) CodexUI.MarkScrollFocusHere(cy);
                    GameObject card = Ngui.Node("Ma_" + m.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isFocus ? CodexUI.CardFocusBg : (lv > 0 ? new Color(0.032f, 0.112f, 0.100f, 0.90f) : CodexUI.CardBg);
                    Color bd = isFocus ? CodexUI.CardFocusBd : (lv > 0 ? CodexUI.DoneBd : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, isFocus ? 2 : 1, bd, 3);

                    CodexUI.DrawGameIcon(card.transform, -w * 0.5f + 46f, 0f, 64, "routine", m.Icon, m.Category, bd, 5);
                    float lx = -w * 0.5f + 92f;

                    CodexUI.DrawPill(card.transform, lx + 38f, 40f, 76, 26, m.Category, CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);
                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx + 86f, 40f, 0f)),
                        CodexUI.UiFont, m.Name, 21, lv > 0 ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);
                    float xCur = lx + 86f + CodexUI.EstimateTextWidth(m.Name, 21) + 14f;
                    int spW = CodexUI.MakeEven(Mathf.Max(120, Mathf.RoundToInt(CodexUI.EstimateTextWidth(m.SpecialAdd, 16)) + 24));
                    CodexUI.DrawPill(card.transform, xCur + spW * 0.5f, 40f, spW, 26, m.SpecialAdd, CodexUI.ProgBg, CodexUI.Gold, CodexUI.ProgTx, 5);
                    Ngui.Label(Ngui.Node("Tier", card.transform, new Vector3(xCur + spW + 14f, 40f, 0f)),
                        CodexUI.UiFont, "经验档 " + m.ExpTier + " · ID " + m.Id, 16, CodexUI.MutedText, 5, "Left", "Left", false, 0);

                    if (hasSave)
                    {
                        CodexUI.DrawPill(card.transform, w * 0.5f - (string.IsNullOrEmpty(m.LinkProgress) ? 72f : 212f), 40f, 106, 26,
                            lv > 0 ? ("已习 Lv." + lv) : "未习得",
                            lv > 0 ? CodexUI.DoneBg : CodexUI.LockBg, lv > 0 ? CodexUI.DoneBd : CodexUI.LockBd, lv > 0 ? CodexUI.DoneTx : CodexUI.MutedText, 6);
                    }
                    if (!string.IsNullOrEmpty(m.LinkProgress))
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, 40f, "前置追踪 →", m.LinkProgress, 6);

                    object sk = Ngui.Label(Ngui.Node("Skills", card.transform, new Vector3(lx, 14f, 0f)),
                        CodexUI.UiFont, "招式：" + m.Skills, 16, CodexUI.Ivory, 5, "TopLeft", "Left", true, w - 112);
                    Ngui.Set(sk, "mEncoding", false);
                    Ngui.Set(sk, "mMaxLineCount", 2);
                    Ngui.MarkChanged(sk);

                    object src = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(lx, -44f, 0f)),
                        CodexUI.UiFont, "获取：" + m.Sources, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(src, "mEncoding", false);
                    CodexUI.FitSingleLine(src, w - 112, 24);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 4. 全 14 本内功心法 ────────────────────────────────────────────────
        static void RenderNeigongs(NavRoute route, SaveSnapshot snap)
        {
            List<NeigongInfo> all = CodexData.Neigongs();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            bool hasSave = snap != null && snap.HasSave;

            CodexUI.BuildFilterToolbar(new string[] { "全部 14 本内功" }, new string[] { "" }, "", null, 0, 1, null);
            CodexUI.RenderBannerCard("内功心法图鉴",
                "全 14 本主角内功 Lv.1→Lv.10 累计收益总表；实测全部隐含通用词条「真元护体」（血>80%免内伤）。",
                hasSave ? ("已习 " + snap.NeigongLevels.Count + " / 14") : "共 14 本",
                hasSave ? (snap.NeigongLevels.Count / 14f) : -1f, "");

            for (int i = 0; i < all.Count; i++)
            {
                NeigongInfo n = all[i];
                bool isFocus = (n.Id == focusId);
                int lv = hasSave ? snap.NeigongLv(n.Id) : 0;

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = 126;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    if (isFocus) CodexUI.MarkScrollFocusHere(cy);
                    GameObject card = Ngui.Node("Ng_" + n.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isFocus ? CodexUI.CardFocusBg : (lv > 0 ? new Color(0.032f, 0.112f, 0.100f, 0.90f) : CodexUI.CardBg);
                    Color bd = isFocus ? CodexUI.CardFocusBd : (lv > 0 ? CodexUI.DoneBd : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, isFocus ? 2 : 1, bd, 3);

                    CodexUI.DrawGameIcon(card.transform, -w * 0.5f + 46f, 0f, 64, "neigong", n.Icon, "功", bd, 5);
                    float lx = -w * 0.5f + 92f;

                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx, 38f, 0f)),
                        CodexUI.UiFont, n.Name, 21, lv > 0 ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);
                    int mgW = CodexUI.MakeEven(Mathf.Max(280, Mathf.RoundToInt(CodexUI.EstimateTextWidth("满级总益：" + n.MaxGain, 16)) + 26));
                    CodexUI.DrawPill(card.transform, lx + CodexUI.EstimateTextWidth(n.Name, 21) + 16f + mgW * 0.5f, 38f, mgW, 26, "满级总益：" + n.MaxGain, CodexUI.ProgBg, CodexUI.Gold, CodexUI.ProgTx, 5);

                    if (hasSave)
                    {
                        CodexUI.DrawPill(card.transform, w * 0.5f - (string.IsNullOrEmpty(n.LinkProgress) ? 72f : 212f), 38f, 106, 26,
                            lv > 0 ? ("已习 Lv." + lv) : "未习得",
                            lv > 0 ? CodexUI.DoneBg : CodexUI.LockBg, lv > 0 ? CodexUI.DoneBd : CodexUI.LockBd, lv > 0 ? CodexUI.DoneTx : CodexUI.MutedText, 6);
                    }
                    if (!string.IsNullOrEmpty(n.LinkProgress))
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, 38f, "前置追踪 →", n.LinkProgress, 6);

                    object d = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(lx, 12f, 0f)),
                        CodexUI.UiFont, "功体：" + n.Desc, 16, CodexUI.Ivory, 5, "TopLeft", "Left", true, w - 112);
                    Ngui.Set(d, "mEncoding", false);
                    Ngui.Set(d, "mMaxLineCount", 2);
                    Ngui.MarkChanged(d);

                    object src = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(lx, -42f, 0f)),
                        CodexUI.UiFont, "获取：" + n.Sources, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(src, "mEncoding", false);
                    CodexUI.FitSingleLine(src, w - 112, 24);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 5. 全 209 神兵装备与打铁材料图鉴 ────────────────────────────────────
        static void RenderEquips(NavRoute route, SaveSnapshot snap)
        {
            List<EquipInfo> all = CodexData.Equips();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string filter = focusId > 0 ? "" : (route.Filter ?? "");

            string[] vals = new string[] { "", "weapon", "armor", "accessory", "blank", "craft" };
            string[] lbls = new string[] { "全部(209)", "武器(161)", "防具(22)", "饰品(26)", "防误卖胚子", "可打铁锻造" };

            List<EquipInfo> shown = new List<EquipInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                EquipInfo e = all[i];
                if (filter == "weapon" && e.Slot != "weapon") continue;
                if (filter == "armor" && e.Slot != "armor") continue;
                if (filter == "accessory" && e.Slot != "accessory") continue;
                if (filter == "blank" && !e.IsBlank) continue;
                if (filter == "craft" && e.RecipeId <= 0) continue;
                if (e.Id == focusId) focusIdx = shown.Count;
                shown.Add(e);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(lbls, vals, filter, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.Page = p; nr.FocusId = "";
                CodexUI.NavigateRoute(nr, false);
            });

            bool hasSave = snap != null && snap.HasSave;
            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);

            CodexUI.RenderBannerCard("神兵装备图鉴",
                "全 209 件武器、防具、饰品与打铁材料；标注重铸胚子防误卖及挖矿/大地图宝箱来源。",
                "本页 " + (start + 1) + "-" + end + " / 共 " + shown.Count, -1f, "");

            for (int i = start; i < end; i++)
            {
                EquipInfo e = shown[i];
                bool isFocus = (e.Id == focusId);
                bool own = hasSave && snap.OwnsItem(e.Id);
                bool hasRec = hasSave && e.RecipeId > 0 && snap.HasAbility(e.RecipeId);

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = string.IsNullOrEmpty(e.Materials) ? 108 : 132;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    if (isFocus) CodexUI.MarkScrollFocusHere(cy);
                    GameObject card = Ngui.Node("Eq_" + e.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isFocus ? CodexUI.CardFocusBg : (own ? new Color(0.032f, 0.112f, 0.100f, 0.90f) : CodexUI.CardBg);
                    Color bd = isFocus ? CodexUI.CardFocusBd : (own ? CodexUI.DoneBd : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, isFocus ? 2 : 1, bd, 3);

                    CodexUI.DrawGameIcon(card.transform, -w * 0.5f + 46f, 0f, 64, "item", e.Icon, e.Category, bd, 5);
                    float lx = -w * 0.5f + 92f;
                    float topY = h * 0.5f - 24f;
                    CodexUI.DrawPill(card.transform, lx + 36f, topY, 72, 26, e.Category, CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);
                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx + 82f, topY, 0f)),
                        CodexUI.UiFont, e.Name, 20, own ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);

                    if (e.IsBlank)
                        CodexUI.DrawPill(card.transform, lx + 82f + CodexUI.EstimateTextWidth(e.Name, 20) + 76f, topY, 126, 26, "重铸胚子·勿卖", CodexUI.FailBg, CodexUI.FailBd, CodexUI.FailTx, 5);

                    if (hasSave)
                    {
                        string stTxt = own ? (snap.IsEquipped(e.Id) ? "穿戴中" : "已持有") : (hasRec ? "已学图纸" : "未收集");
                        CondState cs = own ? CondState.Done : (hasRec ? CondState.InProgress : CondState.Locked);
                        Color sb, sbd, st; CodexUI.GetStateColors(cs, out sb, out sbd, out st);
                        CodexUI.DrawPill(card.transform, w * 0.5f - (string.IsNullOrEmpty(e.LinkScene) ? 72f : 210f), topY, 102, 26, stTxt, sb, sbd, st, 6);
                    }
                    if (!string.IsNullOrEmpty(e.LinkScene))
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, topY, "城市攻略 →", e.LinkScene, 6);

                    object stLbl = Ngui.Label(Ngui.Node("Stats", card.transform, new Vector3(lx, topY - 30f, 0f)),
                        CodexUI.UiFont, "属性：" + e.Stats + (e.BuyPrice > 0 ? ("  |  标价 " + e.BuyPrice + "钱") : ""),
                        16, CodexUI.Gold, 5, "Left", "Left", false, 0);
                    Ngui.Set(stLbl, "mEncoding", false);
                    CodexUI.FitSingleLine(stLbl, w - 112, 24);

                    object srcLbl = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(lx, topY - 58f, 0f)),
                        CodexUI.UiFont, "获取：" + e.Sources, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(srcLbl, "mEncoding", false);
                    CodexUI.FitSingleLine(srcLbl, w - 112, 24);

                    if (!string.IsNullOrEmpty(e.Materials))
                    {
                        object matLbl = Ngui.Label(Ngui.Node("Mat", card.transform, new Vector3(lx, topY - 84f, 0f)),
                            CodexUI.UiFont, "打铁配方(#" + e.RecipeId + ")：" + e.Materials, 16, new Color(0.70f, 0.92f, 0.98f, 1f), 5, "Left", "Left", false, 0);
                        Ngui.Set(matLbl, "mEncoding", false);
                        CodexUI.FitSingleLine(matLbl, w - 112, 24);
                    }

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 6. 全 25 天赋图鉴 ───────────────────────────────────────────────────
        static void RenderTalents(NavRoute route, SaveSnapshot snap)
        {
            List<TalentInfo> all = CodexData.Talents();
            string filter = route.Filter ?? "";
            CodexUI.BuildFilterToolbar(
                new string[] { "全部(25)", "工作型", "武学型", "性格型", "9大解锁天赋" },
                new string[] { "", "工作型", "武学型", "性格型", "unlock" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v;
                    CodexUI.NavigateRoute(nr, false);
                }, 0, 1, null);

            bool hasSave = snap != null && snap.HasSave;
            CodexUI.RenderBannerCard("天赋一览",
                "全 25 项开局与可解锁天赋，已实测核对数值上限与 9 项隐藏天赋的精确跨周目解锁门槛。",
                "共 25 项", -1f, "");

            for (int i = 0; i < all.Count; i++)
            {
                TalentInfo t = all[i];
                if (filter == "unlock" && t.IsDefault) continue;
                if (!string.IsNullOrEmpty(filter) && filter != "unlock" && t.GroupName != filter) continue;
                bool activeNow = hasSave && snap.HasTalent(t.Id);

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = 104;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("Tal_" + t.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = activeNow ? new Color(0.044f, 0.145f, 0.125f, 0.94f) : CodexUI.CardBg;
                    Color bd = activeNow ? CodexUI.Gold : CodexUI.CardBd;
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, activeNow ? 2 : 1, bd, 3);

                    CodexUI.DrawPill(card.transform, -w * 0.5f + 56f, 28f, 78, 26, t.GroupName, CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);
                    Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(-w * 0.5f + 106f, 28f, 0f)),
                        CodexUI.UiFont, t.Name, 20, activeNow ? CodexUI.Gold : CodexUI.Ivory, 6, "Left", "Left", false, 0);

                    if (activeNow)
                        CodexUI.DrawPill(card.transform, -w * 0.5f + 286f, 28f, 106, 26, "本档已装备", CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);

                    string unlTxt = t.IsDefault ? "开局自带" : ("解锁：" + t.UnlockText);
                    int unlW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(unlTxt, 16)) + 26, 110, 360));
                    CodexUI.DrawPill(card.transform, w * 0.5f - 18f - unlW * 0.5f, 28f, unlW, 28, unlTxt,
                        t.IsDefault ? CodexUI.LockBg : CodexUI.ProgBg, t.IsDefault ? CodexUI.LockBd : CodexUI.Gold,
                        t.IsDefault ? CodexUI.MistText : CodexUI.ProgTx, 5);

                    object desc = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(-w * 0.5f + 18f, 2f, 0f)),
                        CodexUI.UiFont, t.Desc, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - 36);
                    Ngui.Set(desc, "mEncoding", false);
                    Ngui.Set(desc, "mMaxLineCount", 2);
                    Ngui.MarkChanged(desc);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 7. 养成 10 期轮换商店与大地图黑市 ──────────────────────────────────
        static void RenderStores(NavRoute route, SaveSnapshot snap)
        {
            List<StoreInfo> all = CodexData.Stores();
            string filter = string.IsNullOrEmpty(route.Filter) ? "develop" : route.Filter;
            List<StoreInfo> shown = new List<StoreInfo>();
            for (int i = 0; i < all.Count; i++)
                if (filter == "all" || all[i].Kind == filter) shown.Add(all[i]);

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = Math.Min(route.Page, totalPages - 1); if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "养成 10 期轮换(含光棍节)", "大地图/城镇商店(57)", "全部商店(67)" },
                new string[] { "develop", "world", "all" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p;
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("商店与黑市",
                "养成 10 期轮换与大地图商店；三个光棍节(第12/72/132回合)仅开 1 回合，必买东方宝典/万年何首乌/残花宝鉴。",
                "共 " + shown.Count + " 处", -1f, "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            bool hasSave = snap != null && snap.HasSave;

            for (int i = start; i < end; i++)
            {
                StoreInfo st = shown[i];
                bool isSinglesDay = st.Name.IndexOf("光棍") >= 0 || (st.Rounds.Length == 1 && (st.Rounds[0] == 12 || st.Rounds[0] == 72 || st.Rounds[0] == 132));
                bool activeNow = hasSave && Array.IndexOf(st.Rounds, snap.Round) >= 0;

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = 114;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("St_" + st.StoreId, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = activeNow ? CodexUI.CardFocusBg : (isSinglesDay ? new Color(0.09f, 0.08f, 0.05f, 0.92f) : CodexUI.CardBg);
                    Color bd = activeNow ? CodexUI.DoneBd : (isSinglesDay ? CodexUI.Gold : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, (isSinglesDay || activeNow) ? 2 : 1, bd, 3);

                    CodexUI.DrawGameIcon(card.transform, -w * 0.5f + 46f, 0f, 64, "item", st.Icon, "商", bd, 5);
                    float lx = -w * 0.5f + 92f;

                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx, 32f, 0f)),
                        CodexUI.UiFont, st.Name, 20, isSinglesDay ? CodexUI.Gold : CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);
                    CodexUI.FitSingleLine(tl, w - 260, 28);

                    if (activeNow)
                        CodexUI.DrawPill(card.transform, w * 0.5f - 82f, 32f, 126, 28, "本回合在售!", CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);
                    else if (isSinglesDay)
                        CodexUI.DrawPill(card.transform, w * 0.5f - 82f, 32f, 126, 28, "光棍节限定", CodexUI.ProgBg, CodexUI.Gold, CodexUI.ProgTx, 6);

                    object it = Ngui.Label(Ngui.Node("Items", card.transform, new Vector3(lx, 6f, 0f)),
                        CodexUI.UiFont, "商品：" + st.ItemsSummary, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - 114);
                    Ngui.Set(it, "mEncoding", false);
                    Ngui.Set(it, "mMaxLineCount", 2);
                    Ngui.MarkChanged(it);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 8. 47 人送礼好感偏好速查 ────────────────────────────────────────────
        static void RenderGifts(NavRoute route, SaveSnapshot snap)
        {
            List<GiftPrefInfo> all = CodexData.Gifts();
            int focusNpc; int.TryParse(route.FocusId ?? "", out focusNpc);
            string filter = focusNpc > 0 ? "" : (route.Filter ?? "");

            List<GiftPrefInfo> shown = new List<GiftPrefInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (!string.IsNullOrEmpty(filter) && all[i].Group != filter) continue;
                if (all[i].NpcId == focusNpc) focusIdx = shown.Count;
                shown.Add(all[i]);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(47)", "红颜(14)", "孟尝好友(15)", "江湖侠友" },
                new string[] { "", "红颜", "孟尝好友", "江湖侠友" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                });

            bool hasSave = snap != null && snap.HasSave;
            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);

            CodexUI.RenderBannerCard("送礼好感偏好",
                "全 47 位可送礼角色原生好感增量（受性别系天赋缩放）；未列出物品送礼 +0 纯浪费。",
                "本页 " + (start + 1) + "-" + end + " / 共 " + shown.Count, -1f, "");

            for (int i = start; i < end; i++)
            {
                GiftPrefInfo g = shown[i];
                bool isFocus = (g.NpcId == focusNpc);
                int aff = hasSave ? snap.Aff(g.NpcId) : -2;

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int h = 114;
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    if (isFocus) CodexUI.MarkScrollFocusHere(cy);
                    GameObject card = Ngui.Node("Gift_" + g.NpcId, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isFocus ? CodexUI.CardFocusBg : CodexUI.CardBg;
                    Color bd = isFocus ? CodexUI.CardFocusBd : (aff >= 100 ? CodexUI.DoneBd : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, isFocus ? 2 : 1, bd, 3);

                    CodexUI.DrawAvatar(card.transform, -w * 0.5f + 48f, 0f, 72, g.QHead, g.NpcName,
                        aff >= 100 ? CodexUI.DoneBd : CodexUI.Gold, 4);

                    float lx = -w * 0.5f + 98f;
                    Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, 32f, 0f)),
                        CodexUI.UiFont, g.NpcName, 21, CodexUI.Gold, 6, "Left", "Left", false, 0);
                    int grpW = CodexUI.MakeEven(Mathf.Max(88, Mathf.RoundToInt(CodexUI.EstimateTextWidth(g.Group, 16)) + 22));
                    CodexUI.DrawPill(card.transform, lx + CodexUI.EstimateTextWidth(g.NpcName, 21) + 14f + grpW * 0.5f, 32f, grpW, 26, g.Group, CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);

                    if (hasSave)
                    {
                        string afTxt = aff < 0 ? "未结识" : ("好感 " + aff + "/100");
                        CondState cs = aff >= 100 ? CondState.Done : (aff >= 0 ? CondState.InProgress : CondState.Locked);
                        Color sb, sbd, st; CodexUI.GetStateColors(cs, out sb, out sbd, out st);
                        CodexUI.DrawPill(card.transform, w * 0.5f - (g.Group == "红颜" || g.Group == "孟尝好友" ? 210f : 76f), 32f, 118, 28, afTxt, sb, sbd, st, 6);
                    }
                    if (g.Group == "红颜")
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, 32f, "红颜进度 →", "codex://progress/heroine/" + g.NpcId, 6);
                    else if (g.Group == "孟尝好友")
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, 32f, "孟尝进度 →", "codex://progress/mengchang", 6);

                    if (!string.IsNullOrEmpty(g.TopGiftIcon))
                        CodexUI.DrawGameIcon(card.transform, w * 0.5f - 44f, -18f, 52, "item", g.TopGiftIcon, "礼", CodexUI.Gold, 5);

                    int lineMaxW = string.IsNullOrEmpty(g.TopGiftIcon) ? (w - 118) : (w - 186);
                    object top = Ngui.Label(Ngui.Node("Top", card.transform, new Vector3(lx, 0f, 0f)),
                        CodexUI.UiFont, "最爱礼物：" + g.TopGifts, 16, CodexUI.DoneTx, 5, "Left", "Left", false, 0);
                    Ngui.Set(top, "mEncoding", false);
                    CodexUI.FitSingleLine(top, lineMaxW, 24);

                    object bad = Ngui.Label(Ngui.Node("Bad", card.transform, new Vector3(lx, -30f, 0f)),
                        CodexUI.UiFont, "忌讳雷区：" + g.AvoidGifts, 16, new Color(1.00f, 0.72f, 0.68f, 1f), 5, "Left", "Left", false, 0);
                    Ngui.Set(bad, "mEncoding", false);
                    CodexUI.FitSingleLine(bad, lineMaxW, 24);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
        }

        // ── 8. 战斗状态效果（Buff / Debuff / 攻击特效 / 站位修正 / 功体派生） ──────
        static void RenderConditions(NavRoute route)
        {
            List<ConditionInfo> all = CodexData.Conditions();
            string flt = route.Filter ?? "";
            string focus = route.FocusId ?? "";

            List<ConditionInfo> shown = new List<ConditionInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                ConditionInfo c = all[i];
                bool isFoc = !string.IsNullOrEmpty(focus) &&
                    (string.Equals(c.Name, focus, StringComparison.OrdinalIgnoreCase) || c.Id.ToString() == focus);
                if (!isFoc && !string.IsNullOrEmpty(flt) && c.Kind != flt) continue;
                if (isFoc) focusIdx = shown.Count;
                shown.Add(c);
            }

            const int perPage = 24;
            int totalPages = Math.Max(1, (shown.Count + perPage - 1) / perPage);
            int page = focusIdx >= 0 ? (focusIdx / perPage) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            string[] lbls = new string[] { "全部状态(" + all.Count + ")", "增益 Buff", "减益 Debuff", "攻击特效", "站位修正", "功体派生" };
            string[] vals = new string[] { "", "增益", "减益", "特效", "站位", "功体" };
            CodexUI.BuildFilterToolbar(lbls, vals, flt, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.FocusId = ""; nr.Page = p;
                CodexUI.NavigateRoute(nr, false);
            });

            CodexUI.RenderBannerCard("战斗状态效果 · Buff 与 Debuff 速查",
                "完整收录原版 BattleCondition 全部增益、减益、攻击特效、站位修正与功体派生状态，配原版战斗状态图标、持续回合与常见触发招式。",
                shown.Count + " 种状态", 1f, "");

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前分类暂无状态词条", "请切换上方状态类型标签查看全部状态效果。");
                return;
            }

            int start = page * perPage;
            int end = Math.Min(shown.Count, start + perPage);
            for (int i = start; i < end; i += 2)
            {
                ConditionInfo a = shown[i];
                ConditionInfo b = (i + 1 < end) ? shown[i + 1] : null;
                RenderCondPairRow(a, b, focus);
            }

            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderCondPairRow(ConditionInfo a, ConditionInfo b, string focus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap) / 2);
                int h = 124;
                float cy = CodexUI.AllocCursorY(h, 10f);
                bool focA = !string.IsNullOrEmpty(focus) && (string.Equals(a.Name, focus, StringComparison.OrdinalIgnoreCase) || a.Id.ToString() == focus);
                bool focB = b != null && !string.IsNullOrEmpty(focus) && (string.Equals(b.Name, focus, StringComparison.OrdinalIgnoreCase) || b.Id.ToString() == focus);
                if (focA || focB) CodexUI.MarkScrollFocusHere(cy);
                DrawCondCard(a, -8f - (cw + gap) * 0.5f, cy, cw, h, focA);
                if (b != null) DrawCondCard(b, -8f + (cw + gap) * 0.5f, cy, cw, h, focB);
            });
        }

        static void DrawCondCard(ConditionInfo c, float cx, float cy, int cw, int h, bool isFoc)
        {
            GameObject card = Ngui.Node("Cond_" + c.Id, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            Color kBg, kBd, kTx;
            if (c.Kind == "增益") { kBg = CodexUI.DoneBg; kBd = CodexUI.DoneBd; kTx = CodexUI.DoneTx; }
            else if (c.Kind == "减益") { kBg = CodexUI.FailBg; kBd = CodexUI.FailBd; kTx = CodexUI.FailTx; }
            else if (c.Kind == "特效") { kBg = CodexUI.ProgBg; kBd = CodexUI.Gold; kTx = CodexUI.Gold; }
            else { kBg = CodexUI.LockBg; kBd = CodexUI.TealBright; kTx = CodexUI.MistText; }

            Color bg = isFoc ? CodexUI.CardFocusBg : CodexUI.CardBg;
            Color bd = isFoc ? CodexUI.Gold : kBd;
            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 10, bg, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 10, isFoc ? 2 : 1, bd, 3);
            UiKit.RoundSolid(card.transform, "Strip", new Vector3(-cw * 0.5f + 5f, 0f, 0f), 4, h - 18, 2, kBd, 4);

            // 原版战斗 Buff 图标（BattleUIAtlas c00001..c00027）
            CodexUI.DrawBattleSprite(card.transform, -cw * 0.5f + 40f, 14f, 52, c.Icon, c.Name, kBd, 5);

            float lx = -cw * 0.5f + 78f;
            object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, 34f, 0f)),
                CodexUI.UiFont, c.Name, 20, kTx, 6, "Left", "Left", false, 0);
            CodexUI.FitSingleLine(nl, cw - 270, 28);

            CodexUI.DrawPill(card.transform, cw * 0.5f - 146f, 34f, 64, 26, c.Kind, kBg, kBd, kTx, 5);
            CodexUI.DrawPill(card.transform, cw * 0.5f - 60f, 34f, 96, 26, c.Turns, CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);

            object dl = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(lx, 0f, 0f)),
                CodexUI.UiFont, CodexData.Trunc(c.Desc, 44), 16, CodexUI.Ivory, 5, "Left", "Left", false, 0);
            Ngui.Set(dl, "mEncoding", false);
            CodexUI.FitSingleLine(dl, cw - 94, 24);

            string relTxt = string.IsNullOrEmpty(c.Related) ? ("状态编号 #" + c.Id) : ("常见触发：" + c.Related);
            object rl = Ngui.Label(Ngui.Node("Rel", card.transform, new Vector3(lx, -34f, 0f)),
                CodexUI.UiFont, CodexData.Trunc(relTxt, 40), 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
            CodexUI.FitSingleLine(rl, cw - 94, 24);

            Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
        }
    }
}
