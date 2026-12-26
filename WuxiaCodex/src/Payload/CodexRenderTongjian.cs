// CodexRenderTongjian.cs - 第一部分「武林通鉴」原典路由与展柜渲染。
// 五字篇章统一体例：
//   * 武林高手榜（CodexRenderRank）
//   * 神兵利器谱（全新三列兵器阁陈列展柜 + 原生 Game.g_Item 道具图标 + 主角可用/NPC专属标注）
//   * 武学绝艺录（CodexRenderMartial）
//   * 天下门派志（原版 30 门派徽章 BattleUIAtlas 130001..130030 + 掌门写实立绘 + 徐氏评述）
//   * 江湖人物志（130 位群侠写实立绘 + 点击直入「人物详情」CodexRenderPersonDetail）
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderTongjian
    {
        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            if (snap == null) snap = SnapshotEngine.Get(false);
            string sub = string.IsNullOrEmpty(route.SubKey) ? "rank" : route.SubKey;

            if (sub == "weapons") { RenderWeapons(route, snap); return; }
            if (sub == "martial" || sub == "neigong") { CodexRenderMartial.Render(route, snap); return; }
            if (sub == "skills") { CodexRenderSkillBooks.Render(route, snap); return; }
            if (sub == "sects") { RenderSects(route, snap); return; }
            if (sub == "persons") { RenderPersons(route, snap); return; }
            if (sub == "person") { CodexRenderPersonDetail.Render(route, snap); return; }

            CodexRenderRank.Render(route, snap);
        }

        // ---------------------------------------------------------------- 神兵利器谱（三列珍宝展柜 + 原生游戏图标）

        static readonly string[] WeaponCatOrder = new string[] {
            "剑", "刀", "棍", "暗器", "短柄", "拳套", "双武", "琴", "护甲", "饰品", "双绝", "传奇", "无限制/特殊"
        };

        static string WeaponCatDisplay(string cat)
        {
            return cat == "无限制/特殊" ? "特殊" : cat;
        }

        static int WeaponCatRank(string cat)
        {
            if (string.IsNullOrEmpty(cat)) return 999;
            for (int i = 0; i < WeaponCatOrder.Length; i++)
                if (WeaponCatOrder[i] == cat) return i;
            return 500;
        }

        static void SplitWeaponFilter(string flt, out string scope, out string cat)
        {
            scope = "";
            cat = "";
            if (string.IsNullOrEmpty(flt)) return;
            if (flt == "sword") { cat = "剑"; return; }
            if (flt == "blade") { cat = "刀"; return; }
            if (flt == "gear") { cat = "护甲"; return; }
            if (flt == "other") { cat = "棍"; return; }
            int sep = flt.IndexOf(':');
            if (sep >= 0)
            {
                scope = flt.Substring(0, sep);
                cat = flt.Substring(sep + 1);
            }
            else
            {
                scope = flt;
            }
            if (scope != "" && scope != "xu" && scope != "player" && scope != "npc")
                scope = "";
        }

        static string CombineWeaponFilter(string scope, string cat)
        {
            return string.IsNullOrEmpty(cat) ? (scope ?? "") : ((scope ?? "") + ":" + cat);
        }

        static bool MatchWeaponScope(TongjianWeaponInfo w, string scope)
        {
            if (string.IsNullOrEmpty(scope)) return true;
            if (scope == "xu") return w.Tier == "徐氏点名";
            if (scope == "player") return w.PlayerUsable;
            if (scope == "npc") return !w.PlayerUsable;
            return true;
        }

        static bool HasWeaponCatInScope(List<TongjianWeaponInfo> all, string scope, string cat)
        {
            if (string.IsNullOrEmpty(cat)) return false;
            for (int i = 0; i < all.Count; i++)
                if (MatchWeaponScope(all[i], scope) && all[i].Category == cat) return true;
            return false;
        }

        static void RenderWeapons(NavRoute route, SaveSnapshot snap)
        {
            List<TongjianWeaponInfo> all = CodexData.TongjianWeapons();
            string scope, cat;
            SplitWeaponFilter(route.Filter ?? "", out scope, out cat);
            string focus = route.FocusId ?? "";
            bool hasSave = snap != null && snap.HasSave;

            if (!string.IsNullOrEmpty(focus))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    TongjianWeaponInfo w = all[i];
                    if (string.Equals(w.Name, focus, StringComparison.OrdinalIgnoreCase) || (w.ItemId > 0 && w.ItemId.ToString() == focus))
                    {
                        if (!MatchWeaponScope(w, scope)) scope = "";
                        if (!string.IsNullOrEmpty(cat) && w.Category != cat) cat = "";
                        break;
                    }
                }
            }

            int xuCount = 0, playerCount = 0, npcCount = 0;
            List<TongjianWeaponInfo> scopeList = new List<TongjianWeaponInfo>();
            Dictionary<string, int> catCounts = new Dictionary<string, int>();
            for (int i = 0; i < all.Count; i++)
            {
                TongjianWeaponInfo w = all[i];
                if (w.Tier == "徐氏点名") xuCount++;
                if (w.PlayerUsable) playerCount++; else npcCount++;
                if (!MatchWeaponScope(w, scope)) continue;
                scopeList.Add(w);
                string wc = string.IsNullOrEmpty(w.Category) ? "其他" : w.Category;
                if (!catCounts.ContainsKey(wc)) catCounts[wc] = 0;
                catCounts[wc]++;
            }

            if (!string.IsNullOrEmpty(cat) && (!catCounts.ContainsKey(cat) || catCounts[cat] == 0))
                cat = "";

            List<TongjianWeaponInfo> shown = new List<TongjianWeaponInfo>();
            int focusIdx = -1;
            for (int i = 0; i < scopeList.Count; i++)
            {
                TongjianWeaponInfo w = scopeList[i];
                if (!string.IsNullOrEmpty(cat) && w.Category != cat) continue;
                if (!string.IsNullOrEmpty(focus) &&
                    (string.Equals(w.Name, focus, StringComparison.OrdinalIgnoreCase) || (w.ItemId > 0 && w.ItemId.ToString() == focus)))
                {
                    focusIdx = shown.Count;
                }
                shown.Add(w);
            }

            const int perPage = 21; // 3列 × 7行，整整齐齐零残行
            int totalPages = Math.Max(1, (shown.Count + perPage - 1) / perPage);
            int page = focusIdx >= 0 ? (focusIdx / perPage) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            string activeFull = CombineWeaponFilter(scope, cat);
            string[] lbls = new string[] {
                "全部(" + all.Count + ")", "徐氏点名(" + xuCount + ")", "主角可用(" + playerCount + ")", "NPC专属/传说(" + npcCount + ")"
            };
            string[] vals = new string[] { "", "xu", "player", "npc" };
            CodexUI.BuildFilterToolbar(lbls, vals, scope, delegate(string v)
            {
                bool keepCat = !string.IsNullOrEmpty(cat) && HasWeaponCatInScope(all, v, cat);
                NavRoute nr = route.Clone(); nr.Filter = keepCat ? CombineWeaponFilter(v, cat) : v; nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.Filter = activeFull; nr.FocusId = ""; nr.Page = p;
                CodexUI.NavigateRoute(nr, false);
            });

            string bannerTitle = string.IsNullOrEmpty(cat) ? "神兵利器谱 · 徐子易兵器阁" : ("神兵利器谱 · " + WeaponCatDisplay(cat));
            CodexUI.RenderBannerCard(bannerTitle,
                "徐子易洛阳茶馆亲述：「榜上有名的兵器大多是铸剑山庄的手笔，如任浩然之幽冥、何未峰之白华、青霞子之松竹；另有乐山佛剑魔刀双绝传说。然天下第一兵器，却并非出自铸剑山庄之手……」",
                "陈列 " + shown.Count + " 件珍宝", 1f, "");

            List<string> cLbls = new List<string>();
            List<string> cVals = new List<string>();
            cLbls.Add("全部(" + scopeList.Count + ")");
            cVals.Add("");
            for (int i = 0; i < WeaponCatOrder.Length; i++)
            {
                string wc = WeaponCatOrder[i];
                int cnt;
                if (catCounts.TryGetValue(wc, out cnt) && cnt > 0)
                {
                    cLbls.Add(WeaponCatDisplay(wc) + "(" + cnt + ")");
                    cVals.Add(wc);
                }
            }
            foreach (KeyValuePair<string, int> kv in catCounts)
            {
                if (WeaponCatRank(kv.Key) >= 500 && kv.Value > 0)
                {
                    cLbls.Add(WeaponCatDisplay(kv.Key) + "(" + kv.Value + ")");
                    cVals.Add(kv.Key);
                }
            }
            CodexUI.RenderSubCategoryBar("品目细分：", cLbls.ToArray(), cVals.ToArray(), cat, delegate(string v)
            {
                NavRoute nr = route.Clone();
                nr.Filter = CombineWeaponFilter(scope, v);
                nr.FocusId = "";
                nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            });

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前分类暂无兵器珍品", "请切换上方分类标签浏览全部神兵利器。");
                return;
            }

            int start = page * perPage;
            int end = Math.Min(shown.Count, start + perPage);

            // 将本页「徐氏点名」镇榜神兵置入顶部三列「典藏竖版珍宝展柜」，其余陈列于三列「百兵展架」
            List<TongjianWeaponInfo> showcase = new List<TongjianWeaponInfo>();
            List<TongjianWeaponInfo> gallery = new List<TongjianWeaponInfo>();
            for (int i = start; i < end; i++)
            {
                TongjianWeaponInfo w = shown[i];
                if (w.Tier == "徐氏点名") showcase.Add(w);
                else gallery.Add(w);
            }

            if (showcase.Count > 0)
            {
                RenderSectionDivider("徐氏兵器篇 · 镇榜典藏", "徐子易原典亲口点名之名剑、双绝与奇书（带原生道具图鉴）");
                for (int i = 0; i < showcase.Count; i += 3)
                {
                    TongjianWeaponInfo a = showcase[i];
                    TongjianWeaponInfo b = (i + 1 < showcase.Count) ? showcase[i + 1] : null;
                    TongjianWeaponInfo c = (i + 2 < showcase.Count) ? showcase[i + 2] : null;
                    RenderShowcasePlaqueRow(a, b, c, hasSave, snap, focus);
                }
            }

            if (gallery.Count > 0)
            {
                if (showcase.Count > 0)
                    RenderSectionDivider("百兵珍宝陈列阁", "全游戏兵器、宝甲与奇珍饰品（均标明主角可用状态、属性特效与获取途径）");
                for (int i = 0; i < gallery.Count; i += 3)
                {
                    TongjianWeaponInfo a = gallery[i];
                    TongjianWeaponInfo b = (i + 1 < gallery.Count) ? gallery[i + 1] : null;
                    TongjianWeaponInfo c = (i + 2 < gallery.Count) ? gallery[i + 2] : null;
                    RenderArmoryGridRow(a, b, c, hasSave, snap, focus);
                }
            }

            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderSectionDivider(string title, string sub)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                float cy = CodexUI.AllocCursorY(38f, 6f);
                GameObject row = Ngui.Node("SecDiv_" + title, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                UiKit.RoundSolid(row.transform, "Dot", new Vector3(-cw * 0.5f + 8f, 0f, 0f), 6, 22, 3, CodexUI.Gold, 4);
                Ngui.Label(Ngui.Node("T", row.transform, new Vector3(-cw * 0.5f + 22f, 0f, 0f)),
                    CodexUI.UiFont, title, 20, CodexUI.Gold, 5, "Left", "Left", false, 0);
                float tw = CodexUI.EstimateTextWidth(title, 20) + 38f;
                object sl = Ngui.Label(Ngui.Node("S", row.transform, new Vector3(-cw * 0.5f + tw, -1f, 0f)),
                    CodexUI.UiFont, sub, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                CodexUI.FitSingleLine(sl, cw - (int)tw - 20, 24);
            });
        }

        // 三列「镇榜典藏竖版展柜」（图标居中陈列于深青玉光座，支持状态效果高亮区与完整典故/获取自动折行）
        static int MeasureShowcaseHeight(TongjianWeaponInfo w, int cw)
        {
            if (w == null) return 272;
            string stOwner = w.Stats + "  ·  " + w.Owner;
            int stLines = CodexUI.EstimateWrappedLines(stOwner, cw - 28, 16);
            int curH = 154 + stLines * 22 + 10;

            if (!string.IsNullOrEmpty(w.CondEffects))
            {
                string[] parts = w.CondEffects.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                int cTextH = 0;
                for (int i = 0; i < parts.Length; i++)
                    cTextH += CodexUI.EstimateWrappedLines(parts[i], cw - 44, 16) * 23 + 2;
                curH += (28 + cTextH + 8) + 8;
            }

            if (!string.IsNullOrEmpty(w.Comment))
            {
                int cmLines = CodexUI.EstimateWrappedLines(w.Comment, cw - 40, 16);
                curH += Math.Max(48, cmLines * 23 + 16) + 8;
            }

            if (!string.IsNullOrEmpty(w.Sources))
            {
                int srcLines = CodexUI.EstimateWrappedLines("获取：" + w.Sources, cw - 40, 16);
                curH += srcLines * 22 + 10;
            }

            return CodexUI.MakeEven(Math.Max(272, curH + 12));
        }

        static void RenderShowcasePlaqueRow(TongjianWeaponInfo a, TongjianWeaponInfo b, TongjianWeaponInfo c,
            bool hasSave, SaveSnapshot snap, string focus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap * 2) / 3);
                int h = Math.Max(MeasureShowcaseHeight(a, cw), Math.Max(MeasureShowcaseHeight(b, cw), MeasureShowcaseHeight(c, cw)));
                float cy = CodexUI.AllocCursorY(h, 12f);

                TongjianWeaponInfo[] arr = new TongjianWeaponInfo[] { a, b, c };
                for (int i = 0; i < 3; i++)
                {
                    if (arr[i] == null) continue;
                    float cx = -8f + (i - 1) * (cw + gap);
                    bool isFoc = !string.IsNullOrEmpty(focus) &&
                        (string.Equals(arr[i].Name, focus, StringComparison.OrdinalIgnoreCase) || (arr[i].ItemId > 0 && arr[i].ItemId.ToString() == focus));
                    if (isFoc) CodexUI.MarkScrollFocusHere(cy);
                    DrawShowcasePlaque(arr[i], cx, cy, cw, h, hasSave, snap, isFoc);
                }
            });
        }

        static void DrawShowcasePlaque(TongjianWeaponInfo w, float cx, float cy, int cw, int h, bool hasSave, SaveSnapshot snap, bool isFoc)
        {
            GameObject card = Ngui.Node("Plaque_" + w.Name, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            bool owned = hasSave && w.ItemId > 0 && snap.OwnsItem(w.ItemId);

            Color bg = owned ? new Color(0.05f, 0.16f, 0.13f, 0.95f) : new Color(0.09f, 0.08f, 0.04f, 0.94f);
            Color bd = isFoc ? CodexUI.Gold : (owned ? CodexUI.DoneBd : CodexUI.Gold);
            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 12, bg, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 12, 2, bd, 3);
            float topY = h * 0.5f;
            // 顶部鎏金装饰横梁
            UiKit.RoundSolid(card.transform, "TopTrim", new Vector3(0f, topY - 6f, 0f), cw - 40, 4, 2, bd, 4);

            // 左上角类别小标 + 右上角「主角可用 / NPC专属」核心标
            CodexUI.DrawPill(card.transform, -cw * 0.5f + 48f, topY - 28f, 72, 26, w.Category,
                CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);
            string useTxt = owned ? "主角已拥" : (w.PlayerUsable ? "主角可用" : "NPC/传说");
            Color uBg = owned ? CodexUI.DoneBg : (w.PlayerUsable ? new Color(0.05f, 0.19f, 0.18f, 0.92f) : new Color(0.22f, 0.11f, 0.08f, 0.92f));
            Color uBd = owned ? CodexUI.DoneBd : (w.PlayerUsable ? CodexUI.DoneBd : new Color(0.88f, 0.56f, 0.34f, 0.92f));
            Color uTx = owned ? CodexUI.DoneTx : (w.PlayerUsable ? CodexUI.DoneTx : CodexUI.ProgTx);
            CodexUI.DrawPill(card.transform, cw * 0.5f - 60f, topY - 28f, 96, 26, useTxt, uBg, uBd, uTx, 6);

            // 居中发光道具陈列座（原生 74x74 Game.g_Item 图标）
            UiKit.Circle(Ngui.Node("Aura", card.transform, new Vector3(0f, topY - 76f, 0f)),
                new Color(bd.r, bd.g, bd.b, 0.16f), 86, 3);
            CodexUI.DrawGameIcon(card.transform, 0f, topY - 76f, 72, "item", w.Icon, w.Category, bd, 5);

            // 居中器名 + 归属/数值
            object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(0f, topY - 134f, 0f)),
                CodexUI.UiFont, w.Name, 22, CodexUI.Gold, 6, "Center", "Center", false, 0);
            Ngui.Set(nl, "mEncoding", false);
            UiKit.Shadow(nl);
            CodexUI.FitSingleLine(nl, cw - 28, 30);

            string stOwner = w.Stats + "  ·  " + w.Owner;
            int stLines = CodexUI.EstimateWrappedLines(stOwner, cw - 28, 16);
            object stL = Ngui.Label(Ngui.Node("Stats", card.transform, new Vector3(-cw * 0.5f + 14f, topY - 154f, 0f)),
                CodexUI.UiFont, stOwner, 16, CodexUI.DoneTx, 5, "TopLeft", "Center", true, cw - 28);
            Ngui.Set(stL, "mEncoding", false);

            float curY = topY - 154f - stLines * 22f - 10f;

            // 状态效果高亮块（装备常驻 / 攻击触发 / 攻击附加）
            if (!string.IsNullOrEmpty(w.CondEffects))
            {
                string[] parts = w.CondEffects.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                int cTextH = 0;
                for (int i = 0; i < parts.Length; i++)
                    cTextH += CodexUI.EstimateWrappedLines(parts[i], cw - 44, 16) * 23 + 2;
                int condBoxH = CodexUI.MakeEven(28 + cTextH + 8);
                float cBoxCy = curY - condBoxH * 0.5f;
                UiKit.RoundSolid(card.transform, "CondBg", new Vector3(0f, cBoxCy, 0f), cw - 24, condBoxH, 8, new Color(0.095f, 0.074f, 0.022f, 0.94f), 4);
                UiKit.RoundFrame(card.transform, "CondBd", new Vector3(0f, cBoxCy, 0f), cw - 24, condBoxH, 8, 1, new Color(0.88f, 0.68f, 0.24f, 0.72f), 4);
                UiKit.RoundSolid(card.transform, "CondBar", new Vector3(-cw * 0.5f + 16f, cBoxCy, 0f), 3, Math.Max(14, condBoxH - 12), 1, CodexUI.Gold, 5);

                object cHdr = Ngui.Label(Ngui.Node("CondHdr", card.transform, new Vector3(-cw * 0.5f + 26f, curY - 15f, 0f)),
                    CodexUI.UiFont, "状态效果", 15, CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(cHdr, "mEncoding", false);

                float effY = curY - 28f;
                for (int i = 0; i < parts.Length; i++)
                {
                    object el = Ngui.Label(Ngui.Node("Cond_" + i, card.transform, new Vector3(-cw * 0.5f + 26f, effY, 0f)),
                        CodexUI.UiFont, parts[i], 16, new Color(1.00f, 0.90f, 0.58f, 1f), 6, "TopLeft", "Left", true, cw - 44);
                    Ngui.Set(el, "mEncoding", false);
                    effY -= CodexUI.EstimateWrappedLines(parts[i], cw - 44, 16) * 23 + 2;
                }
                curY -= condBoxH + 8f;
            }

            // 完整典故/介绍框（绝不截断）
            if (!string.IsNullOrEmpty(w.Comment))
            {
                int cmLines = CodexUI.EstimateWrappedLines(w.Comment, cw - 40, 16);
                int descBoxH = CodexUI.MakeEven(Math.Max(48, cmLines * 23 + 16));
                float dBoxCy = curY - descBoxH * 0.5f;
                UiKit.RoundSolid(card.transform, "DescBg", new Vector3(0f, dBoxCy, 0f), cw - 24, descBoxH, 8, new Color(0.015f, 0.044f, 0.060f, 0.88f), 4);
                object cm = Ngui.Label(Ngui.Node("Comment", card.transform, new Vector3(-cw * 0.5f + 20f, curY - 8f, 0f)),
                    CodexUI.UiFont, w.Comment, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 40);
                Ngui.Set(cm, "mEncoding", false);
                curY -= descBoxH + 8f;
            }

            if (!string.IsNullOrEmpty(w.Sources))
            {
                object srcL = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(-cw * 0.5f + 20f, curY, 0f)),
                    CodexUI.UiFont, "获取：" + w.Sources, 16, CodexUI.DoneTx, 5, "TopLeft", "Left", true, cw - 40);
                Ngui.Set(srcL, "mEncoding", false);
            }

            Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
            if (!string.IsNullOrEmpty(w.LinkUri))
            {
                string target = w.LinkUri;
                Ngui.Click(card, delegate { CodexUI.Navigate(target, true); });
            }
        }

        // 三列「百兵珍宝陈列阁」格子卡（左原生道具图标 + 右上名与主角可用标 + 状态效果高亮区 + 完整介绍/获取）
        static int MeasureArmoryHeight(TongjianWeaponInfo w, int cw)
        {
            if (w == null) return 184;
            int stLines = CodexUI.EstimateWrappedLines("[" + w.Category + "] " + w.Stats, cw - 102, 16);
            int owLines = CodexUI.EstimateWrappedLines(w.Tier + " · " + w.Owner, cw - 102, 16);
            int headerH = Math.Max(92, 42 + stLines * 22 + 4 + owLines * 22 + 10);

            int condH = 0;
            if (!string.IsNullOrEmpty(w.CondEffects))
            {
                string[] parts = w.CondEffects.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                int cTextH = 0;
                for (int i = 0; i < parts.Length; i++)
                    cTextH += CodexUI.EstimateWrappedLines(parts[i], cw - 40, 16) * 22 + 2;
                condH = 26 + cTextH + 8 + 8;
            }

            string descTxt = BuildArmoryDetailText(w);
            int infoLines = string.IsNullOrEmpty(descTxt) ? 1 : CodexUI.EstimateWrappedLines(descTxt, cw - 36, 16);
            int infoBoxH = Math.Max(50, infoLines * 22 + 16);

            return CodexUI.MakeEven(Math.Max(184, headerH + condH + infoBoxH + 14));
        }

        static string BuildArmoryDetailText(TongjianWeaponInfo w)
        {
            if (w == null) return "";
            bool hasCom = !string.IsNullOrEmpty(w.Comment);
            bool hasSrc = !string.IsNullOrEmpty(w.Sources) && !string.Equals(w.Sources, w.Comment, StringComparison.Ordinal);
            if (hasCom && hasSrc) return w.Comment + "\n获取：" + w.Sources;
            if (hasSrc) return "获取：" + w.Sources;
            return w.Comment ?? "";
        }

        static void RenderArmoryGridRow(TongjianWeaponInfo a, TongjianWeaponInfo b, TongjianWeaponInfo c,
            bool hasSave, SaveSnapshot snap, string focus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap * 2) / 3);
                int h = Math.Max(MeasureArmoryHeight(a, cw), Math.Max(MeasureArmoryHeight(b, cw), MeasureArmoryHeight(c, cw)));
                float cy = CodexUI.AllocCursorY(h, 10f);

                TongjianWeaponInfo[] arr = new TongjianWeaponInfo[] { a, b, c };
                for (int i = 0; i < 3; i++)
                {
                    if (arr[i] == null) continue;
                    float cx = -8f + (i - 1) * (cw + gap);
                    bool isFoc = !string.IsNullOrEmpty(focus) &&
                        (string.Equals(arr[i].Name, focus, StringComparison.OrdinalIgnoreCase) || (arr[i].ItemId > 0 && arr[i].ItemId.ToString() == focus));
                    if (isFoc) CodexUI.MarkScrollFocusHere(cy);
                    DrawArmoryTile(arr[i], cx, cy, cw, h, hasSave, snap, isFoc);
                }
            });
        }

        static void DrawArmoryTile(TongjianWeaponInfo w, float cx, float cy, int cw, int h, bool hasSave, SaveSnapshot snap, bool isFoc)
        {
            GameObject card = Ngui.Node("Tile_" + w.ItemId, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            bool owned = hasSave && w.ItemId > 0 && snap.OwnsItem(w.ItemId);
            bool eqp = hasSave && w.ItemId > 0 && snap.IsEquipped(w.ItemId);
            bool isTopTier = w.Tier == "绝世神兵" || w.Tier == "玄铁奇兵" || w.Tier == "绝世宝甲";

            Color bg = eqp ? new Color(0.06f, 0.21f, 0.16f, 0.96f) :
                       (owned ? new Color(0.045f, 0.140f, 0.115f, 0.93f) :
                       (isTopTier ? new Color(0.042f, 0.105f, 0.135f, 0.93f) : CodexUI.CardBg));
            Color bd = isFoc ? CodexUI.Gold : (eqp ? CodexUI.Gold : (owned ? CodexUI.DoneBd : (isTopTier ? CodexUI.Gold : CodexUI.CardBd)));

            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, (isFoc || eqp || isTopTier) ? 2 : 1, bd, 3);

            float topY = h * 0.5f;
            // 左上原生 62x62 道具图标
            CodexUI.DrawGameIcon(card.transform, -cw * 0.5f + 44f, topY - 46f, 62, "item", w.Icon, w.Category, bd, 5);

            float lx = -cw * 0.5f + 86f;
            object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY - 26f, 0f)),
                CodexUI.UiFont, w.Name, 20, (owned || isTopTier) ? CodexUI.Gold : CodexUI.Ivory, 6, "Left", "Left", false, 0);
            Ngui.Set(nl, "mEncoding", false);
            CodexUI.FitSingleLine(nl, cw - 196, 28);

            // 右上主角可用 / 已拥有 / 装备中标
            string tag = eqp ? "已装备" : (owned ? "已拥有" : (w.PlayerUsable ? "主角可用" : "NPC专属"));
            Color tBg = owned ? CodexUI.DoneBg : (w.PlayerUsable ? CodexUI.LockBg : new Color(0.22f, 0.11f, 0.08f, 0.90f));
            Color tBd = eqp ? CodexUI.Gold : (owned ? CodexUI.DoneBd : (w.PlayerUsable ? CodexUI.TealBright : new Color(0.86f, 0.56f, 0.34f, 0.90f)));
            Color tTx = owned ? CodexUI.DoneTx : (w.PlayerUsable ? CodexUI.MistText : CodexUI.ProgTx);
            CodexUI.DrawPill(card.transform, cw * 0.5f - 56f, topY - 26f, 88, 26, tag, tBg, tBd, tTx, 6);

            // 品类 + 属性（支持多行自动折行，绝不缩字）
            string statStr = "[" + w.Category + "] " + w.Stats;
            int stLines = CodexUI.EstimateWrappedLines(statStr, cw - 102, 16);
            object stL = Ngui.Label(Ngui.Node("Stat", card.transform, new Vector3(lx, topY - 44f, 0f)),
                CodexUI.UiFont, statStr, 16, CodexUI.DoneTx, 5, "TopLeft", "Left", true, cw - 102);
            Ngui.Set(stL, "mEncoding", false);

            float owTopY = topY - 44f - stLines * 22f - 4f;
            string owStr = w.Tier + " · " + w.Owner;
            int owLines = CodexUI.EstimateWrappedLines(owStr, cw - 102, 16);
            object owL = Ngui.Label(Ngui.Node("Owner", card.transform, new Vector3(lx, owTopY, 0f)),
                CodexUI.UiFont, owStr, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 102);
            Ngui.Set(owL, "mEncoding", false);

            int headerH = Math.Max(92, 42 + stLines * 22 + 4 + owLines * 22 + 10);
            float curY = topY - headerH;

            // 状态效果高亮区块
            if (!string.IsNullOrEmpty(w.CondEffects))
            {
                string[] parts = w.CondEffects.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                int cTextH = 0;
                for (int i = 0; i < parts.Length; i++)
                    cTextH += CodexUI.EstimateWrappedLines(parts[i], cw - 40, 16) * 22 + 2;
                int condH = CodexUI.MakeEven(26 + cTextH + 8);
                float cBoxCy = curY - condH * 0.5f;

                UiKit.RoundSolid(card.transform, "CondBg", new Vector3(0f, cBoxCy, 0f), cw - 20, condH, 8, new Color(0.092f, 0.072f, 0.022f, 0.94f), 4);
                UiKit.RoundFrame(card.transform, "CondBd", new Vector3(0f, cBoxCy, 0f), cw - 20, condH, 8, 1, new Color(0.86f, 0.66f, 0.24f, 0.68f), 4);
                UiKit.RoundSolid(card.transform, "CondBar", new Vector3(-cw * 0.5f + 14f, cBoxCy, 0f), 3, Math.Max(14, condH - 12), 1, CodexUI.Gold, 5);

                object cHdr = Ngui.Label(Ngui.Node("CondHdr", card.transform, new Vector3(-cw * 0.5f + 24f, curY - 14f, 0f)),
                    CodexUI.UiFont, "状态效果", 15, CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(cHdr, "mEncoding", false);

                float effY = curY - 26f;
                for (int i = 0; i < parts.Length; i++)
                {
                    object el = Ngui.Label(Ngui.Node("Cond_" + i, card.transform, new Vector3(-cw * 0.5f + 24f, effY, 0f)),
                        CodexUI.UiFont, parts[i], 16, new Color(1.00f, 0.90f, 0.58f, 1f), 6, "TopLeft", "Left", true, cw - 40);
                    Ngui.Set(el, "mEncoding", false);
                    effY -= CodexUI.EstimateWrappedLines(parts[i], cw - 40, 16) * 22 + 2;
                }
                curY -= condH + 8f;
            }

            // 下半暗墨介绍与获取途径完整框（填充至底部留 12px 边距）
            int srcBoxH = CodexUI.MakeEven(Math.Max(50, Mathf.FloorToInt(curY - (-h * 0.5f + 12f))));
            float srcBoxCy = curY - srcBoxH * 0.5f;
            UiKit.RoundSolid(card.transform, "SrcBg", new Vector3(0f, srcBoxCy, 0f), cw - 20, srcBoxH, 8, new Color(0.014f, 0.044f, 0.060f, 0.88f), 4);
            string detailTxt = BuildArmoryDetailText(w);
            object sl = Ngui.Label(Ngui.Node("Src", card.transform, new Vector3(-cw * 0.5f + 18f, curY - 8f, 0f)),
                CodexUI.UiFont, detailTxt, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 36);
            Ngui.Set(sl, "mEncoding", false);

            Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
            if (!string.IsNullOrEmpty(w.LinkUri))
            {
                string target = w.LinkUri;
                Ngui.Click(card, delegate { CodexUI.Navigate(target, true); });
            }
        }

        // ---------------------------------------------------------------- 天下门派志（原版 30 门派徽章 + 掌门写实立绘）

        static void RenderSects(NavRoute route, SaveSnapshot snap)
        {
            List<TongjianSectInfo> all = CodexData.TongjianSects();
            string flt = route.Filter ?? "";
            string focus = route.FocusId ?? "";

            string[] lbls = new string[] { "全部门派(" + all.Count + ")", "中原四大柱石", "名门与世家", "江湖隐世", "西域与奇门", "暗影与朝廷" };
            string[] vals = new string[] { "", "中原四大柱石", "名门与世家", "江湖隐世", "西域与奇门", "暗影与朝廷" };
            CodexUI.BuildFilterToolbar(lbls, vals, flt, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = "";
                CodexUI.NavigateRoute(nr, false);
            }, 0, 1, null);

            CodexUI.RenderBannerCard("天下门派志 · 徐子易论大势",
                "徐子易洛阳茶馆品茗论武：「少林、武当、华山、丐帮乃中原四大中流砥柱；另有青城、八卦、铸剑、天剑、绝刀、毒龙、霹雳各霸一方；而在各派之上，更有西域天龙教与潜伏暗处的天意城……」",
                all.Count + " 大门派势力", 1f, "");

            for (int i = 0; i < all.Count; i++)
            {
                TongjianSectInfo s = all[i];
                if (!string.IsNullOrEmpty(flt) && s.Camp != flt) continue;
                bool isFocus = !string.IsNullOrEmpty(focus) && string.Equals(s.Name, focus, StringComparison.OrdinalIgnoreCase);
                RenderSectCard(s, isFocus);
            }

            if (!string.IsNullOrEmpty(focus)) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderSectCard(TongjianSectInfo s, bool isFocus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                int lines = CodexUI.EstimateWrappedLines(s.Comment, cw - 190, 16);
                string notStr = "代表名宿：" + s.Notables;
                int notLines = CodexUI.EstimateWrappedLines(notStr, cw - 190, 16);
                int h = CodexUI.MakeEven(Math.Max(126, 56 + lines * 24 + 8 + notLines * 23 + 14));
                float cy = CodexUI.AllocCursorY(h, 10f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("Sect_" + s.SectId, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                Color accent = GetCampColor(s.Camp);
                Color bg = s.Camp == "中原四大柱石" ? new Color(0.05f, 0.13f, 0.16f, 0.93f) :
                           (s.Camp == "江湖隐世" ? new Color(0.05f, 0.15f, 0.13f, 0.93f) :
                           (s.Camp == "暗影与朝廷" ? new Color(0.13f, 0.06f, 0.08f, 0.92f) : CodexUI.CardBg));
                Color bd = isFocus ? CodexUI.Gold : accent;

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, isFocus ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Strip", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, accent, 4);

                // 原版官方门派徽章（BattleUIAtlas 130001..130030）+ 掌门/代表写实立绘！
                string crestSprite = (130001 + s.SectId).ToString();
                CodexUI.DrawBattleSprite(card.transform, -cw * 0.5f + 46f, 0f, 58, crestSprite, s.Name, accent, 5);
                CodexUI.DrawAvatar(card.transform, -cw * 0.5f + 116f, 0f, 66, s.Portrait, s.Leader, accent, 5);

                float lx = -cw * 0.5f + 164f;
                float topY = h * 0.5f - 26f;

                object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, s.Name, 22, CodexUI.Gold, 6, "Left", "Left", false, 0);
                UiKit.Shadow(nl);

                float nw = CodexUI.EstimateTextWidth(s.Name, 22) + 16f;
                int campW = CodexUI.MakeEven(Mathf.Max(96, Mathf.RoundToInt(CodexUI.EstimateTextWidth(s.Camp, 16)) + 24));
                CodexUI.DrawPill(card.transform, lx + nw + campW * 0.5f, topY, campW, 28, s.Camp,
                    new Color(accent.r * 0.22f, accent.g * 0.22f, accent.b * 0.22f, 0.92f), accent, CodexUI.Ivory, 5);

                int regW = CodexUI.MakeEven(Mathf.Max(76, Mathf.RoundToInt(CodexUI.EstimateTextWidth(s.Region, 16)) + 22));
                CodexUI.DrawPill(card.transform, lx + nw + campW + 10f + regW * 0.5f, topY, regW, 26, s.Region,
                    CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);

                if (!string.IsNullOrEmpty(s.LinkUri))
                    CodexUI.DrawActionLink(card.transform, cw * 0.5f - 20f, topY, "关联详情 →", s.LinkUri, 6);

                object body = Ngui.Label(Ngui.Node("Body", card.transform, new Vector3(lx, topY - 26f, 0f)),
                    CodexUI.UiFont, s.Comment, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 190);
                Ngui.Set(body, "mEncoding", false);
                Ngui.MarkChanged(body);

                object notL = Ngui.Label(Ngui.Node("Notables", card.transform, new Vector3(lx, topY - 26f - lines * 24f - 6f, 0f)),
                    CodexUI.UiFont, notStr, 16, CodexUI.DoneTx, 5, "TopLeft", "Left", true, cw - 190);
                Ngui.Set(notL, "mEncoding", false);
                Ngui.MarkChanged(notL);

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        static Color GetCampColor(string camp)
        {
            if (camp == "中原四大柱石") return CodexUI.Gold;
            if (camp == "江湖隐世") return CodexUI.DoneBd;
            if (camp == "西域与奇门") return new Color(0.86f, 0.56f, 0.34f, 0.92f);
            if (camp == "暗影与朝廷") return new Color(0.84f, 0.34f, 0.40f, 0.92f);
            return CodexUI.TealBright;
        }

        // ---------------------------------------------------------------- 江湖人物志（点击任意人物进入「人物详情」）

        static void RenderPersons(NavRoute route, SaveSnapshot snap)
        {
            List<TongjianPersonInfo> all = CodexData.TongjianPersons();
            string flt = route.Filter ?? "";
            string focus = route.FocusId ?? "";
            bool hasSave = snap != null && snap.HasSave;

            string[] lbls = new string[] { "全部", "徐氏亲评", "三绝艳", "红颜知己", "逍遥忘忧", "正道名宿", "天龙天意", "百晓生", "江湖群侠" };
            string[] vals = new string[] { "", "徐氏亲评", "天下三绝艳", "红颜知己", "逍遥忘忧", "正道名宿", "天龙天意", "百晓生与奇人", "江湖群侠" };
            CodexUI.BuildFilterToolbar(lbls, vals, flt, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = "";
                CodexUI.NavigateRoute(nr, false);
            }, 0, 1, null);

            List<TongjianPersonInfo> shown = new List<TongjianPersonInfo>();
            for (int i = 0; i < all.Count; i++)
            {
                TongjianPersonInfo p = all[i];
                if (!string.IsNullOrEmpty(flt))
                {
                    if (flt == "红颜知己")
                    {
                        if (p.Category != "红颜知己" && p.Name != "夜叉" && p.Name != "干达婆") continue;
                    }
                    else if (p.Category != flt) continue;
                }
                shown.Add(p);
            }

            CodexUI.RenderBannerCard("江湖人物志 · 人物与美人篇",
                "徐子易亲述：「只记值得记载之人——上追小虾米，近录群侠列传与『天下三绝艳』（夜叉、干达婆、萧潇）。」点击任意人物卡片可查看完整「人物详情」（含战斗属性、功体与全招式效果）！",
                string.IsNullOrEmpty(flt) ? ("收录 " + all.Count + " 位") : ("筛选 " + shown.Count + " / " + all.Count), 1f, "");

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前分类暂无人物", "请切换上方分类标签查看全部江湖人物。");
                return;
            }

            int idx = 0;
            while (idx < shown.Count)
            {
                TongjianPersonInfo cur = shown[idx];
                bool isFocus = !string.IsNullOrEmpty(focus) && string.Equals(cur.Name, focus, StringComparison.OrdinalIgnoreCase);
                bool isWide = !string.IsNullOrEmpty(cur.XuNote) || isFocus;

                if (isWide) { RenderPersonWideCard(cur, hasSave, snap, isFocus); idx++; }
                else
                {
                    TongjianPersonInfo next = (idx + 1 < shown.Count) ? shown[idx + 1] : null;
                    bool nextWide = next != null && (!string.IsNullOrEmpty(next.XuNote) ||
                        (!string.IsNullOrEmpty(focus) && string.Equals(next.Name, focus, StringComparison.OrdinalIgnoreCase)));
                    if (next == null || nextWide) { RenderPersonPairRow(cur, null, hasSave, snap); idx++; }
                    else { RenderPersonPairRow(cur, next, hasSave, snap); idx += 2; }
                }
            }

            if (!string.IsNullOrEmpty(focus)) CodexUI.RequestImmediateFocusFlush();
        }

        static void RenderPersonWideCard(TongjianPersonInfo p, bool hasSave, SaveSnapshot snap, bool isFocus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                string text = !string.IsNullOrEmpty(p.XuNote) ? p.XuNote : p.Bio;
                int lines = CodexUI.EstimateWrappedLines(text, cw - 138, 16);
                int h = CodexUI.MakeEven(Math.Max(114, 62 + Math.Max(2, lines) * 24));
                float cy = CodexUI.AllocCursorY(h, 10f);
                if (isFocus) CodexUI.MarkScrollFocusHere(cy);

                GameObject card = Ngui.Node("PerWide_" + p.NpcId, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                bool isBeauty = p.Category == "天下三绝艳";
                Color accent = isBeauty ? new Color(0.92f, 0.56f, 0.72f, 0.96f) : CodexUI.Gold;
                Color bg = isBeauty ? new Color(0.14f, 0.06f, 0.11f, 0.93f) : new Color(0.06f, 0.12f, 0.15f, 0.94f);
                Color bd = isFocus ? CodexUI.Gold : accent;

                RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
                RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, isFocus || isBeauty ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Strip", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, accent, 4);

                CodexUI.DrawAvatar(card.transform, -cw * 0.5f + 56f, 0f, 70, p.Portrait, p.Name, accent, 5);

                float lx = -cw * 0.5f + 108f;
                float topY = h * 0.5f - 26f;

                object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, p.Name, 22, accent, 6, "Left", "Left", false, 0);
                UiKit.Shadow(nl);

                float xCursor = lx + CodexUI.EstimateTextWidth(p.Name, 22) + 14f;
                if (!string.IsNullOrEmpty(p.Title) && !string.Equals(p.Title, p.Name, StringComparison.Ordinal))
                {
                    int tw = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(p.Title, 16)) + 24, 78, 168));
                    CodexUI.DrawPill(card.transform, xCursor + tw * 0.5f, topY, tw, 28, p.Title,
                        new Color(accent.r * 0.22f, accent.g * 0.22f, accent.b * 0.22f, 0.92f), accent, CodexUI.Ivory, 5);
                    xCursor += tw + 8f;
                }
                if (!string.IsNullOrEmpty(p.Sect) && !string.Equals(p.Sect, p.Title, StringComparison.Ordinal) && !string.Equals(p.Sect, p.Name, StringComparison.Ordinal))
                {
                    int sw = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(p.Sect, 16)) + 22, 72, 136));
                    CodexUI.DrawPill(card.transform, xCursor + sw * 0.5f, topY, sw, 26, p.Sect,
                        CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);
                }

                string detailUri = "codex://tongjian/person/" + p.NpcId;
                float rx = cw * 0.5f - 20f;
                CodexUI.DrawActionLink(card.transform, rx, topY, "人物详情 →", detailUri, 6);
                rx -= 136f;
                if (hasSave && p.NpcId > 0)
                {
                    int af = snap.Aff(p.NpcId);
                    if (af >= 0)
                    {
                        CodexUI.DrawPill(card.transform, rx - 48f, topY, 96, 28, "好感 " + af,
                            af >= 80 ? CodexUI.DoneBg : CodexUI.LockBg,
                            af >= 80 ? CodexUI.DoneBd : CodexUI.TealBright,
                            af >= 80 ? CodexUI.DoneTx : CodexUI.Ivory, 6);
                        rx -= 106f;
                    }
                }
                if (p.Rank > 0)
                {
                    CodexUI.DrawPill(card.transform, rx - 50f, topY, 100, 28, "高手 #" + p.Rank,
                        CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 6);
                }

                object body = Ngui.Label(Ngui.Node("Body", card.transform, new Vector3(lx, topY - 26f, 0f)),
                    CodexUI.UiFont, text, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 138);
                Ngui.Set(body, "mEncoding", false);
                Ngui.MarkChanged(body);

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
                CodexUI.WireMainScroll(card);
                Ngui.Click(card, delegate { CodexUI.Navigate(detailUri, true); });
            });
        }

        static void RenderPersonPairRow(TongjianPersonInfo a, TongjianPersonInfo b, bool hasSave, SaveSnapshot snap)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap) / 2);
                int lA = a != null ? CodexUI.EstimateWrappedLines(a.Bio, cw - 104, 16) : 1;
                int lB = b != null ? CodexUI.EstimateWrappedLines(b.Bio, cw - 104, 16) : 1;
                int h = CodexUI.MakeEven(Math.Max(104, 48 + Math.Max(lA, lB) * 22 + 28));
                float cy = CodexUI.AllocCursorY(h, 9f);
                DrawPersonMiniCard(a, -8f - (cw + gap) * 0.5f, cy, cw, h, hasSave, snap);
                if (b != null) DrawPersonMiniCard(b, -8f + (cw + gap) * 0.5f, cy, cw, h, hasSave, snap);
            });
        }

        static void DrawPersonMiniCard(TongjianPersonInfo p, float cx, float cy, int cw, int h, bool hasSave, SaveSnapshot snap)
        {
            GameObject card = Ngui.Node("PerMini_" + p.NpcId, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 10, CodexUI.CardBg, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 10, 1, CodexUI.CardBd, 3);

            CodexUI.DrawAvatar(card.transform, -cw * 0.5f + 44f, 0f, 62, p.Portrait, p.Name, CodexUI.TealBright, 5);

            float lx = -cw * 0.5f + 88f;
            float topY = h * 0.5f - 24f;
            object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                CodexUI.UiFont, p.Name, 20, CodexUI.Ivory, 6, "Left", "Left", false, 0);
            Ngui.Set(nl, "mEncoding", false);
            CodexUI.FitSingleLine(nl, 134, 28);

            string tag = !string.IsNullOrEmpty(p.Sect) ? p.Sect : p.Title;
            if (!string.IsNullOrEmpty(tag) && !string.Equals(tag, p.Name, StringComparison.Ordinal))
            {
                float nw = Mathf.Min(136f, CodexUI.EstimateTextWidth(p.Name, 20) + 12f);
                int sw = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(tag, 16)) + 20, 64, 122));
                CodexUI.DrawPill(card.transform, lx + nw + sw * 0.5f, topY, sw, 26, tag,
                    CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);
            }

            float rx = cw * 0.5f - 16f;
            Ngui.Label(Ngui.Node("Go", card.transform, new Vector3(rx, -h * 0.5f + 16f, 0f)),
                CodexUI.UiFont, "详情 →", 16, CodexUI.Gold, 6, "Right", "Right", false, 0);

            if (p.Rank > 0)
            {
                Ngui.Label(Ngui.Node("Rk", card.transform, new Vector3(rx, topY, 0f)),
                    CodexUI.UiFont, "#" + p.Rank, 17, CodexUI.Gold, 6, "Right", "Right", false, 0);
                rx -= 58f;
            }
            if (hasSave && p.NpcId > 0)
            {
                int af = snap.Aff(p.NpcId);
                if (af >= 0)
                {
                    Ngui.Label(Ngui.Node("Af", card.transform, new Vector3(rx, topY, 0f)),
                        CodexUI.UiFont, "好感" + af, 16, af >= 80 ? CodexUI.DoneTx : CodexUI.MistText, 5, "Right", "Right", false, 0);
                }
            }

            object bioL = Ngui.Label(Ngui.Node("Bio", card.transform, new Vector3(lx, topY - 22f, 0f)),
                CodexUI.UiFont, p.Bio, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 104);
            Ngui.Set(bioL, "mEncoding", false);

            Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, CodexUI.CardBg, CodexUI.CardBgHover, bdR, CodexUI.CardBd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
            string detailUri = "codex://tongjian/person/" + p.NpcId;
            Ngui.Click(card, delegate { CodexUI.Navigate(detailUri, true); });
        }
    }
}
