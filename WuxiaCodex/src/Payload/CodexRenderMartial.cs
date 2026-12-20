// CodexRenderMartial.cs - 第一部分「武林通鉴 · 武学绝艺录」（全游戏武功招式 + 内功心法效果总览）。
//
// 特性：
//   * 完整收录游戏全部武功招式（60 门主角可学 + 152 门 NPC 专属绝技）与全部内功心法（14 门主角可学 + 122 门 NPC 专属功体）
//   * 清晰标出「主角可学」（读档后亮显已习 Lv.X/10 或运功中）vs「NPC 专属」
//   * 使用游戏内置招式图标（Game.g_AbilityBook）与内功图标（Game.g_NeigongBundle）
//   * 展示每一式的伤害、耗内、冷却、攻击范围与附加状态效果，以及全部内功功体词条
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderMartial
    {
        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            if (snap == null) snap = SnapshotEngine.Get(false);
            bool hasSave = snap.HasSave;
            bool isNgMode = string.Equals(route.SubKey, "neigong", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(route.Filter, "ng_all", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(route.Filter, "ng_player", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(route.Filter, "ng_npc", StringComparison.OrdinalIgnoreCase);

            string flt = route.Filter ?? "";
            if (string.IsNullOrEmpty(flt)) flt = isNgMode ? "ng_all" : "rt_player";

            List<TongjianRoutineInfo> allRt = CodexData.TongjianRoutines();
            List<TongjianNeigongInfo> allNg = CodexData.TongjianNeigongs();

            string[] lbls = new string[] {
                "主角招式(60)", "全部招式(" + allRt.Count + ")", "NPC专属招式",
                "主角内功(14)", "全部内功(" + allNg.Count + ")", "NPC专属内功"
            };
            string[] vals = new string[] { "rt_player", "rt_all", "rt_npc", "ng_player", "ng_all", "ng_npc" };

            if (flt.StartsWith("ng_"))
                RenderNeigongs(route, snap, hasSave, allNg, lbls, vals, flt);
            else
                RenderRoutines(route, snap, hasSave, allRt, lbls, vals, flt);
        }

        static void RenderRoutines(NavRoute route, SaveSnapshot snap, bool hasSave, List<TongjianRoutineInfo> all,
            string[] tLbls, string[] tVals, string flt)
        {
            string focus = route.FocusId ?? "";
            if (!string.IsNullOrEmpty(focus))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    TongjianRoutineInfo m = all[i];
                    if (string.Equals(m.Name, focus, StringComparison.OrdinalIgnoreCase) || m.Id.ToString() == focus)
                    {
                        if (!m.PlayerUsable && flt == "rt_player") flt = "rt_npc";
                        else if (m.PlayerUsable && flt == "rt_npc") flt = "rt_player";
                        break;
                    }
                }
            }
            List<TongjianRoutineInfo> shown = new List<TongjianRoutineInfo>();
            int focusIdx = -1;

            for (int i = 0; i < all.Count; i++)
            {
                TongjianRoutineInfo m = all[i];
                bool matchFocus = !string.IsNullOrEmpty(focus) &&
                    (string.Equals(m.Name, focus, StringComparison.OrdinalIgnoreCase) || m.Id.ToString() == focus);
                if (!matchFocus)
                {
                    if (flt == "rt_player" && !m.PlayerUsable) continue;
                    if (flt == "rt_npc" && m.PlayerUsable) continue;
                }
                if (matchFocus) focusIdx = shown.Count;
                shown.Add(m);
            }

            const int perPage = 16;
            int totalPages = Math.Max(1, (shown.Count + perPage - 1) / perPage);
            int page = focusIdx >= 0 ? (focusIdx / perPage) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(tLbls, tVals, flt, delegate(string v)
            {
                NavRoute nr = CodexUI.ParseUri(v.StartsWith("ng_") ? "codex://tongjian/neigong" : "codex://tongjian/martial");
                nr.Filter = v; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.Filter = flt; nr.FocusId = ""; nr.Page = p;
                CodexUI.NavigateRoute(nr, false);
            });

            CodexUI.RenderBannerCard("武学绝艺录 · 招式篇",
                "徐子易《武学篇》融合人物状态页原版「武艺书」功法总纲与逐式式解：完整收录 60 门主角可学套路与 152 门 NPC 专属绝技，逐式列出伤害、耗内、冷却、攻击范围、附加状态与招式出处。",
                shown.Count + " 门招式", 1f, "");

            int start = page * perPage;
            int end = Math.Min(shown.Count, start + perPage);
            for (int i = start; i < end; i++)
            {
                TongjianRoutineInfo m = shown[i];
                bool isFocus = !string.IsNullOrEmpty(focus) &&
                    (string.Equals(m.Name, focus, StringComparison.OrdinalIgnoreCase) || m.Id.ToString() == focus);
                RenderFullRoutineCard(m, hasSave, snap, isFocus);
            }

            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderFullRoutineCard(TongjianRoutineInfo m, bool hasSave, SaveSnapshot snap, bool isFocus)
        {
            CodexUI.EnqueueRender(delegate
            {
                string[] moves = string.IsNullOrEmpty(m.MovesPacked)
                    ? new string[0]
                    : m.MovesPacked.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                int cw = CodexUI.WorkW - 56;
                string bookIntro = m.BookIntro ?? "";
                bool hasBookIntro = !string.IsNullOrEmpty(bookIntro);
                int introW = cw - 134;
                int introLines = hasBookIntro ? Math.Max(1, CodexUI.EstimateWrappedLines("【武艺书】" + bookIntro, introW, 16)) : 0;
                int introBlockH = hasBookIntro ? (introLines * 24 + 14) : 0;

                // 预先计算每式行高（含武艺书逐式式解时自动舒展为双行）
                int[] moveHeights = new int[moves.Length];
                int[] moveLoreLines = new int[moves.Length];
                string[] moveLores = new string[moves.Length];
                int totalMovesH = 0;
                int loreW = cw - 92;
                for (int i = 0; i < moves.Length; i++)
                {
                    string[] f = moves[i].Split('^');
                    string lore = f.Length > 7 ? f[7].Trim() : "";
                    moveLores[i] = lore;
                    if (!string.IsNullOrEmpty(lore))
                    {
                        int ll = Math.Max(1, CodexUI.EstimateWrappedLines("式解：" + lore, loreW, 16));
                        moveLoreLines[i] = ll;
                        moveHeights[i] = 36 + ll * 22 + 8;
                    }
                    else
                    {
                        moveLoreLines[i] = 0;
                        moveHeights[i] = 34;
                    }
                    totalMovesH += moveHeights[i] + 6;
                }
                if (moves.Length == 0) totalMovesH = 36;

                int headerH = 88 + introBlockH;
                int h = headerH + totalMovesH + 10;
                float cy = CodexUI.AllocCursorY(h, 10f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("TjRt_" + m.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                int lv = (hasSave && m.PlayerUsable) ? snap.RoutineLv(m.Id) : 0;
                bool learned = lv > 0;
                bool bookUnlocked = hasSave && m.BookId > 0 && snap.HasMartialBook(m.BookId);

                Color bg = learned ? new Color(0.045f, 0.145f, 0.115f, 0.94f) :
                           (m.PlayerUsable ? CodexUI.CardBg : new Color(0.055f, 0.068f, 0.095f, 0.88f));
                Color bd = isFocus ? CodexUI.Gold : (learned ? CodexUI.DoneBd : (m.PlayerUsable ? CodexUI.TealBright : new Color(0.55f, 0.42f, 0.34f, 0.72f)));

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, (isFocus || learned) ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, bd, 4);

                float topY = h * 0.5f - 28f;
                CodexUI.DrawGameIcon(card.transform, -cw * 0.5f + 46f, topY - 12f, 58, "routine", m.Icon, m.WeaponType, bd, 5);

                float lx = -cw * 0.5f + 88f;
                object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, m.Name, 22, learned ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(nl, "mEncoding", false);
                UiKit.Shadow(nl);

                float xCur = lx + CodexUI.EstimateTextWidth(m.Name, 22) + 14f;
                // 兵器分类徽章
                int wtW = CodexUI.MakeEven(Mathf.Max(68, Mathf.RoundToInt(CodexUI.EstimateTextWidth(m.WeaponType, 16)) + 20));
                CodexUI.DrawPill(card.transform, xCur + wtW * 0.5f, topY, wtW, 26, m.WeaponType, CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);
                xCur += wtW + 8f;

                // 明确标清：主角已习 Lv.X / 武艺书已录 / 主角可学 / NPC 专属
                string ownTxt = learned ? ("主角已习 Lv." + lv + "/10") :
                                (bookUnlocked ? "武艺书已录" : (m.PlayerUsable ? "主角可学" : "NPC专属"));
                int ownW = CodexUI.MakeEven(Mathf.Max(88, Mathf.RoundToInt(CodexUI.EstimateTextWidth(ownTxt, 16)) + 24));
                Color oBg = (learned || bookUnlocked) ? CodexUI.DoneBg : (m.PlayerUsable ? new Color(0.05f, 0.19f, 0.18f, 0.92f) : new Color(0.20f, 0.11f, 0.08f, 0.90f));
                Color oBd = (learned || bookUnlocked) ? CodexUI.DoneBd : (m.PlayerUsable ? CodexUI.DoneBd : new Color(0.86f, 0.56f, 0.34f, 0.90f));
                Color oTx = (learned || bookUnlocked) ? CodexUI.DoneTx : (m.PlayerUsable ? CodexUI.DoneTx : CodexUI.ProgTx);
                CodexUI.DrawPill(card.transform, xCur + ownW * 0.5f, topY, ownW, 26, ownTxt, oBg, oBd, oTx, 6);

                if (m.PlayerUsable && !string.IsNullOrEmpty(m.Scaling))
                {
                    float scRight = cw * 0.5f - (string.IsNullOrEmpty(m.LinkUri) ? 20f : 162f);
                    int scMaxW = (int)(scRight - (xCur + ownW + 14f));
                    if (scMaxW > 60)
                    {
                        object scL = Ngui.Label(Ngui.Node("Sc", card.transform, new Vector3(xCur + ownW + 14f, topY, 0f)),
                            CodexUI.UiFont, "加成：" + m.Scaling, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                        Ngui.Set(scL, "mEncoding", false);
                        CodexUI.FitSingleLine(scL, scMaxW, 24);
                    }
                }

                if (!string.IsNullOrEmpty(m.LinkUri))
                    CodexUI.DrawActionLink(card.transform, cw * 0.5f - 20f, topY, "进度/收集 →", m.LinkUri, 6);

                // 来源 / 代表使用者行
                object srcL = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(lx, topY - 28f, 0f)),
                    CodexUI.UiFont, (m.PlayerUsable ? "获取途径：" : "") + m.Sources, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                Ngui.Set(srcL, "mEncoding", false);
                CodexUI.FitSingleLine(srcL, cw - 114, 24);

                // 合并原版「武艺书」功法总纲介绍（暖古籍金边摘录条，绝不截断）
                float curTop = topY - 52f;
                if (hasBookIntro)
                {
                    int boxW = cw - 108;
                    int boxH = introBlockH - 6;
                    float boxCy = curTop - boxH * 0.5f;
                    UiKit.RoundSolid(card.transform, "BkBg", new Vector3(lx + boxW * 0.5f, boxCy, 0f), boxW, boxH, 7, new Color(0.085f, 0.095f, 0.088f, 0.86f), 4);
                    UiKit.RoundSolid(card.transform, "BkBar", new Vector3(lx + 4f, boxCy, 0f), 3, Math.Max(14, boxH - 10), 1, CodexUI.Gold, 5);
                    object bl = Ngui.Label(Ngui.Node("BkIntro", card.transform, new Vector3(lx + 14f, curTop - 5f, 0f)),
                        CodexUI.UiFont, "【武艺书】" + bookIntro, 16, new Color(0.95f, 0.90f, 0.76f, 0.98f), 6, "TopLeft", "Left", true, introW);
                    Ngui.Set(bl, "mEncoding", false);
                    curTop -= introBlockH + 2f;
                }

                // 逐式招式效果行（含原生技能图标 + 合并武艺书式解）
                string[] ord = new string[] { "一式", "二式", "三式", "四式" };
                for (int i = 0; i < moves.Length; i++)
                {
                    string[] f = moves[i].Split('^');
                    string mName = f.Length > 0 ? f[0] : "";
                    string mDmg = f.Length > 1 ? f[1] : "-";
                    string mAp = f.Length > 2 ? f[2] : "0";
                    string mCd = f.Length > 3 ? f[3] : "0";
                    string mRng = f.Length > 4 ? f[4] : "";
                    string mEff = f.Length > 5 ? f[5] : "";
                    string mIcon = f.Length > 6 ? f[6] : "";
                    string mLore = moveLores[i];
                    int mh = moveHeights[i];
                    float rowCy = curTop - mh * 0.5f;
                    float topLineY = string.IsNullOrEmpty(mLore) ? rowCy : (curTop - 18f);

                    UiKit.RoundSolid(card.transform, "MvBg_" + i, new Vector3(0f, rowCy, 0f), cw - 36, mh, 6, new Color(0.015f, 0.048f, 0.066f, 0.88f), 4);
                    float mvTextX = -cw * 0.5f + 28f;
                    if (!string.IsNullOrEmpty(mIcon) && mIcon != "0" && CodexData.HasBattleSprite(mIcon))
                    {
                        CodexUI.DrawBattleSprite(card.transform, -cw * 0.5f + 36f, topLineY, 26, mIcon, "", bd, 5);
                        mvTextX = -cw * 0.5f + 56f;
                    }
                    object ml = Ngui.Label(Ngui.Node("MvN_" + i, card.transform, new Vector3(mvTextX, topLineY, 0f)),
                        CodexUI.UiFont, (i < ord.Length ? ord[i] : ("式" + (i + 1))) + "·" + mName, 16, CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(ml, "mEncoding", false);
                    CodexUI.FitSingleLine(ml, 214, 24);

                    object sl = Ngui.Label(Ngui.Node("MvS_" + i, card.transform, new Vector3(-cw * 0.5f + 282f, topLineY, 0f)),
                        CodexUI.UiFont, "伤害 " + mDmg + " | 内力 " + mAp + " | CD " + mCd + " | " + mRng,
                        16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(sl, "mEncoding", false);
                    CodexUI.FitSingleLine(sl, 476, 24);

                    bool hasEff = !string.IsNullOrEmpty(mEff) && mEff != "纯伤直击";
                    object el = Ngui.Label(Ngui.Node("MvE_" + i, card.transform, new Vector3(cw * 0.5f - 28f, topLineY, 0f)),
                        CodexUI.UiFont, "状态：" + (hasEff ? mEff : "无附加状态"), 16, hasEff ? CodexUI.Gold : CodexUI.MutedText, 6, "Right", "Right", false, 0);
                    Ngui.Set(el, "mEncoding", false);
                    CodexUI.FitSingleLine(el, Math.Max(220, cw - 792), 24);

                    if (!string.IsNullOrEmpty(mLore))
                    {
                        object ll = Ngui.Label(Ngui.Node("MvLore_" + i, card.transform, new Vector3(mvTextX, topLineY - 16f, 0f)),
                            CodexUI.UiFont, "式解：" + mLore, 16, new Color(0.84f, 0.79f, 0.66f, 0.96f), 5, "TopLeft", "Left", true, loreW);
                        Ngui.Set(ll, "mEncoding", false);
                    }

                    curTop -= mh + 6f;
                }

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        static void RenderNeigongs(NavRoute route, SaveSnapshot snap, bool hasSave, List<TongjianNeigongInfo> all,
            string[] tLbls, string[] tVals, string flt)
        {
            string focus = route.FocusId ?? "";
            if (!string.IsNullOrEmpty(focus))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    TongjianNeigongInfo n = all[i];
                    if (string.Equals(n.Name, focus, StringComparison.OrdinalIgnoreCase) || n.Id.ToString() == focus)
                    {
                        if (!n.PlayerUsable && flt == "ng_player") flt = "ng_npc";
                        else if (n.PlayerUsable && flt == "ng_npc") flt = "ng_player";
                        break;
                    }
                }
            }
            List<TongjianNeigongInfo> shown = new List<TongjianNeigongInfo>();
            int focusIdx = -1;

            for (int i = 0; i < all.Count; i++)
            {
                TongjianNeigongInfo n = all[i];
                bool matchFocus = !string.IsNullOrEmpty(focus) &&
                    (string.Equals(n.Name, focus, StringComparison.OrdinalIgnoreCase) || n.Id.ToString() == focus);
                if (!matchFocus)
                {
                    if (flt == "ng_player" && !n.PlayerUsable) continue;
                    if (flt == "ng_npc" && n.PlayerUsable) continue;
                }
                if (matchFocus) focusIdx = shown.Count;
                shown.Add(n);
            }

            const int perPage = 18;
            int totalPages = Math.Max(1, (shown.Count + perPage - 1) / perPage);
            int page = focusIdx >= 0 ? (focusIdx / perPage) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(tLbls, tVals, flt, delegate(string v)
            {
                NavRoute nr = CodexUI.ParseUri(v.StartsWith("ng_") ? "codex://tongjian/neigong" : "codex://tongjian/martial");
                nr.Filter = v; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.Filter = flt; nr.FocusId = ""; nr.Page = p;
                CodexUI.NavigateRoute(nr, false);
            });

            CodexUI.RenderBannerCard("武学绝艺录 · 内功篇",
                "收录 14 门主角可学内功（含武艺书介绍）与 122 门 NPC 专属功体，标注每次练功属性提升（Lv.1~9 恒定，总增随修炼次数而异）与功体效果。",
                shown.Count + " 门内功", 1f, "");

            int start = page * perPage;
            int end = Math.Min(shown.Count, start + perPage);
            for (int i = start; i < end; i++)
            {
                TongjianNeigongInfo n = shown[i];
                bool isFocus = !string.IsNullOrEmpty(focus) &&
                    (string.Equals(n.Name, focus, StringComparison.OrdinalIgnoreCase) || n.Id.ToString() == focus);
                RenderFullNeigongCard(n, hasSave, snap, isFocus);
            }

            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderFullNeigongCard(TongjianNeigongInfo n, bool hasSave, SaveSnapshot snap, bool isFocus)
        {
            CodexUI.EnqueueRender(delegate
            {
                string[] effLines = string.IsNullOrEmpty(n.Effects) ? new string[] { "无功体说明" } : n.Effects.Split('；');
                int cw = CodexUI.WorkW - 56;
                string bookIntro = n.BookIntro ?? "";
                bool hasBookIntro = !string.IsNullOrEmpty(bookIntro);
                int introW = cw - 140;
                int introLines = hasBookIntro ? Math.Max(1, CodexUI.EstimateWrappedLines("【心法书】" + bookIntro, introW, 16)) : 0;
                int introBlockH = hasBookIntro ? (introLines * 24 + 14) : 0;
                int h = Math.Max(114, 78 + introBlockH + effLines.Length * 26);
                float cy = CodexUI.AllocCursorY(h, 10f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("TjNg_" + n.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                int lv = (hasSave && n.PlayerUsable) ? snap.NeigongLv(n.Id) : 0;
                bool active = hasSave && n.Id == snap.ActiveNeigongId;
                bool learned = lv > 0;
                bool bookUnlocked = hasSave && n.BookId > 0 && snap.HasMartialBook(n.BookId);

                Color bg = active ? new Color(0.06f, 0.20f, 0.16f, 0.95f) :
                           (learned ? new Color(0.045f, 0.140f, 0.115f, 0.93f) :
                           (n.PlayerUsable ? CodexUI.CardBg : new Color(0.055f, 0.068f, 0.095f, 0.88f)));
                Color bd = isFocus ? CodexUI.Gold : (active ? CodexUI.Gold : (learned ? CodexUI.DoneBd : (n.PlayerUsable ? CodexUI.TealBright : new Color(0.55f, 0.42f, 0.34f, 0.72f))));

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, (isFocus || active || learned) ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, bd, 4);

                float topY = h * 0.5f - 26f;
                CodexUI.DrawGameIcon(card.transform, -cw * 0.5f + 48f, topY - 22f, 60, "neigong", n.Icon, "功", bd, 5);

                float lx = -cw * 0.5f + 94f;
                object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, n.Name, 22, (active || learned) ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(nl, "mEncoding", false);
                UiKit.Shadow(nl);

                float xCur = lx + CodexUI.EstimateTextWidth(n.Name, 22) + 14f;
                string ownTxt = active ? ("运功中 Lv." + lv + "/10") :
                                (learned ? ("主角已习 Lv." + lv + "/10") :
                                (bookUnlocked ? "武艺书已录" : (n.PlayerUsable ? "主角可学" : "NPC专属")));
                int ownW = CodexUI.MakeEven(Mathf.Max(88, Mathf.RoundToInt(CodexUI.EstimateTextWidth(ownTxt, 16)) + 24));
                Color oBg = (learned || bookUnlocked) ? CodexUI.DoneBg : (n.PlayerUsable ? new Color(0.05f, 0.19f, 0.18f, 0.92f) : new Color(0.20f, 0.11f, 0.08f, 0.90f));
                Color oBd = active ? CodexUI.Gold : (mBoolCol(n.PlayerUsable));
                Color oTx = (learned || bookUnlocked) ? CodexUI.DoneTx : (n.PlayerUsable ? CodexUI.DoneTx : CodexUI.ProgTx);
                CodexUI.DrawPill(card.transform, xCur + ownW * 0.5f, topY, ownW, 26, ownTxt, oBg, oBd, oTx, 6);

                if (n.PlayerUsable && !string.IsNullOrEmpty(n.TrainGain))
                {
                    float gRight = cw * 0.5f - (string.IsNullOrEmpty(n.LinkUri) ? 20f : 162f);
                    int gMaxW = (int)(gRight - (xCur + ownW + 14f));
                    if (gMaxW > 60)
                    {
                        object gL = Ngui.Label(Ngui.Node("Gain", card.transform, new Vector3(xCur + ownW + 14f, topY, 0f)),
                            CodexUI.UiFont, "每次练功：" + n.TrainGain, 16, new Color(0.84f, 0.94f, 0.88f, 1f), 5, "Left", "Left", false, 0);
                        Ngui.Set(gL, "mEncoding", false);
                        CodexUI.FitSingleLine(gL, gMaxW, 24);
                    }
                }

                if (!string.IsNullOrEmpty(n.LinkUri))
                    CodexUI.DrawActionLink(card.transform, cw * 0.5f - 20f, topY, "进度/收集 →", n.LinkUri, 6);

                float ey = topY - 26f;
                if (hasBookIntro)
                {
                    int boxW = cw - 114;
                    int boxH = introBlockH - 6;
                    float boxCy = ey - boxH * 0.5f;
                    UiKit.RoundSolid(card.transform, "BkBg", new Vector3(lx + boxW * 0.5f, boxCy, 0f), boxW, boxH, 7, new Color(0.085f, 0.095f, 0.088f, 0.86f), 4);
                    UiKit.RoundSolid(card.transform, "BkBar", new Vector3(lx + 4f, boxCy, 0f), 3, Math.Max(14, boxH - 10), 1, CodexUI.Gold, 5);
                    object bl = Ngui.Label(Ngui.Node("BkIntro", card.transform, new Vector3(lx + 14f, ey - 5f, 0f)),
                        CodexUI.UiFont, "【心法书】" + bookIntro, 16, new Color(0.95f, 0.90f, 0.76f, 0.98f), 6, "TopLeft", "Left", true, introW);
                    Ngui.Set(bl, "mEncoding", false);
                    ey -= introBlockH + 8f;
                }
                else
                {
                    ey -= 4f;
                }

                for (int i = 0; i < effLines.Length; i++)
                {
                    string ln = effLines[i].Trim();
                    if (ln.Length == 0) continue;
                    object el = Ngui.Label(Ngui.Node("Ef_" + i, card.transform, new Vector3(lx, ey, 0f)),
                        CodexUI.UiFont, "• " + ln, 16, CodexUI.Ivory, 5, "Left", "Left", false, 0);
                    Ngui.Set(el, "mEncoding", false);
                    CodexUI.FitSingleLine(el, cw - 114, 24);
                    ey -= 26f;
                }

                object srcL = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(lx, -h * 0.5f + 18f, 0f)),
                    CodexUI.UiFont, (n.PlayerUsable ? "获取途径：" : "") + n.Sources, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                Ngui.Set(srcL, "mEncoding", false);
                CodexUI.FitSingleLine(srcL, cw - 114, 24);

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        static Color mBoolCol(bool usable)
        {
            return usable ? CodexUI.DoneBd : new Color(0.86f, 0.56f, 0.34f, 0.90f);
        }
    }
}
