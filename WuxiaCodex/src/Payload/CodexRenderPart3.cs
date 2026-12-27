// CodexRenderPart3.cs - 第三部分：全游戏收集一览（读档实时生成，支持已收集/未收集过滤与三模块互跳）。
// 覆盖 8 大收集维度：武功60(含等级) / 内功14 / 装备209(三态：已持有/已学图纸/未收集) / 十四天书
//                 / 大地图宝箱111(按12城分计) / 江湖称号42 / 同伴与5动物伙伴 / 成就164与32江湖历练。
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderPart3
    {
        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            string key = string.IsNullOrEmpty(route.SubKey) ? "ma" : route.SubKey;
            bool hasSave = snap != null && snap.HasSave;

            // 成就页签读跨周目云存档，主菜单也可直接看；其余 7 项需加载存档
            if (!hasSave && key != "achi")
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "先看跨周目 164 成就", "前往攻略情报查指南" },
                    new string[] { "achi", "p1" },
                    "", delegate(string v)
                    {
                        if (v == "achi") CodexUI.Navigate("codex://collect/achi", false);
                        else CodexUI.Navigate("codex://guide/scene/dukang", true);
                    }, 0, 1, null);
                CodexUI.RenderEmptyNotice("请先进入游戏或加载存档后查看实时收集一览",
                    "「收集一览」会实时比对你的背包、穿戴栏、武功内功修为、已学打铁配方、111 个大地图宝箱开启记录与入队同伴。\n\n" +
                    "你可以先点击左侧「成就与历练」查看跨周目全 164 条成就达成率，或前往「攻略情报」浏览全指南与英雄会文考。");
                return;
            }

            if (snap == null) snap = SnapshotEngine.Get(false);

            if (key == "ma") RenderCollectMA(route, snap);
            else if (key == "ng") RenderCollectNG(route, snap);
            else if (key == "eq") RenderCollectEQ(route, snap);
            else if (key == "tactic") RenderCollectTactics(route, snap);
            else if (key == "chest") RenderCollectChests(route, snap);
            else if (key == "title") RenderCollectTitles(route, snap);
            else if (key == "comp") RenderCollectCompanions(route, snap);
            else RenderCollectAchi(route, snap);
        }

        static string Pct(int got, int total)
        {
            if (total <= 0) return "0%";
            return Mathf.RoundToInt(100f * got / total) + "%";
        }

        static readonly string[] MaCatOrder = new string[] {
            "拳掌", "指爪", "腿法", "剑法", "刀法", "棍法", "短柄", "暗器", "琴功", "双武"
        };

        static readonly string[] NgCatOrder = new string[] {
            "师门传承", "商店与城池", "养成奇遇", "终局大地图"
        };

        static string NgCategoryOf(int id)
        {
            if (id == 60001 || id == 60002 || id == 60010) return "师门传承";
            if (id == 60003 || id == 60004 || id == 60006) return "商店与城池";
            if (id == 60011 || id == 60012 || id == 60014) return "终局大地图";
            return "养成奇遇";
        }

        static readonly string[] EqCatOrder = new string[] {
            "剑", "刀", "棍", "暗器", "短柄", "拳套", "双武", "琴", "防具", "饰品", "无限制/特殊"
        };

        static string EqCatDisplay(string c)
        {
            return c == "无限制/特殊" ? "特殊" : c;
        }

        static int OrderIndex(string[] arr, string val)
        {
            if (string.IsNullOrEmpty(val)) return 999;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] == val) return i;
            return 500;
        }

        static void SplitStateCat(string flt, out string state, out string cat)
        {
            state = "";
            cat = "";
            if (string.IsNullOrEmpty(flt)) return;
            int sep = flt.IndexOf(':');
            if (sep >= 0)
            {
                state = flt.Substring(0, sep);
                cat = flt.Substring(sep + 1);
            }
            else
            {
                state = flt;
            }
        }

        static string CombineStateCat(string state, string cat)
        {
            return string.IsNullOrEmpty(cat) ? (state ?? "") : ((state ?? "") + ":" + cat);
        }

        static List<string> OrderedCategoryKeys(Dictionary<string, int> counts, string[] order)
        {
            List<string> keys = new List<string>();
            for (int i = 0; i < order.Length; i++)
            {
                int cnt;
                if (counts.TryGetValue(order[i], out cnt) && cnt > 0) keys.Add(order[i]);
            }
            foreach (KeyValuePair<string, int> kv in counts)
            {
                if (OrderIndex(order, kv.Key) >= 500 && kv.Value > 0) keys.Add(kv.Key);
            }
            return keys;
        }

        // ── 1. 武功收集（60，按 10 大流派细分 + 实时等级）──────────────────────
        static void RenderCollectMA(NavRoute route, SaveSnapshot snap)
        {
            List<MartialArtInfo> all = CodexData.MartialArts();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string state, cat;
            SplitStateCat(focusId > 0 ? "" : (route.Filter ?? ""), out state, out cat);
            if (state != "" && state != "got" && state != "miss") state = "";

            int gotTotal = 0;
            Dictionary<string, int> allCatTotal = new Dictionary<string, int>();
            Dictionary<string, int> allCatGot = new Dictionary<string, int>();
            Dictionary<string, int> stateCatCounts = new Dictionary<string, int>();
            List<MartialArtInfo> stateList = new List<MartialArtInfo>();

            for (int i = 0; i < all.Count; i++)
            {
                MartialArtInfo m = all[i];
                bool has = snap.RoutineLv(m.Id) > 0;
                if (has) gotTotal++;
                string mc = string.IsNullOrEmpty(m.Category) ? "其他" : m.Category;
                if (!allCatTotal.ContainsKey(mc)) { allCatTotal[mc] = 0; allCatGot[mc] = 0; }
                allCatTotal[mc]++;
                if (has) allCatGot[mc]++;

                if (state == "got" && !has) continue;
                if (state == "miss" && has) continue;
                stateList.Add(m);
                if (!stateCatCounts.ContainsKey(mc)) stateCatCounts[mc] = 0;
                stateCatCounts[mc]++;
            }

            if (!string.IsNullOrEmpty(cat) && (!stateCatCounts.ContainsKey(cat) || stateCatCounts[cat] == 0))
                cat = "";

            List<MartialArtInfo> shown = new List<MartialArtInfo>();
            for (int i = 0; i < stateList.Count; i++)
            {
                MartialArtInfo m = stateList[i];
                if (!string.IsNullOrEmpty(cat) && m.Category != cat) continue;
                shown.Add(m);
            }
            shown.Sort(delegate(MartialArtInfo a, MartialArtInfo b)
            {
                int ra = OrderIndex(MaCatOrder, a.Category);
                int rb = OrderIndex(MaCatOrder, b.Category);
                return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
            });

            int focusIdx = -1;
            if (focusId > 0)
            {
                for (int i = 0; i < shown.Count; i++)
                    if (shown[i].Id == focusId) { focusIdx = i; break; }
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            string activeFull = CombineStateCat(state, cat);
            CodexUI.BuildFilterToolbar(
                new string[] { "全部(" + all.Count + ")", "已习得(" + gotTotal + ")", "未收集(" + (all.Count - gotTotal) + ")", "刷新快照" },
                new string[] { "", "got", "miss", "__refresh" },
                state, delegate(string v)
                {
                    if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                    bool keepCat = false;
                    if (!string.IsNullOrEmpty(cat))
                    {
                        for (int i = 0; i < all.Count; i++)
                        {
                            bool h = snap.RoutineLv(all[i].Id) > 0;
                            if ((v == "" || (v == "got" && h) || (v == "miss" && !h)) && all[i].Category == cat) { keepCat = true; break; }
                        }
                    }
                    NavRoute nr = route.Clone(); nr.Filter = keepCat ? CombineStateCat(v, cat) : v; nr.FocusId = ""; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Filter = activeFull; nr.Page = p; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                });

            int bannerGot = string.IsNullOrEmpty(cat) ? gotTotal : (allCatGot.ContainsKey(cat) ? allCatGot[cat] : 0);
            int bannerTot = string.IsNullOrEmpty(cat) ? all.Count : (allCatTotal.ContainsKey(cat) ? allCatTotal[cat] : 0);
            CodexUI.RenderBannerCard(string.IsNullOrEmpty(cat) ? "武功收集" : ("武功收集 · " + cat),
                "已习得武功亮显当前等级 Lv.X/10，按拳掌/指爪/腿法/剑法/刀法/棍法/短柄/暗器/琴功/双武细分展示；点击「查看攻略」直跳获取路径。",
                bannerGot + " / " + bannerTot + " (" + Pct(bannerGot, bannerTot) + ")", (float)bannerGot / Math.Max(1, bannerTot), "");

            List<string> catKeys = OrderedCategoryKeys(stateCatCounts, MaCatOrder);
            List<string> cLbls = new List<string>();
            List<string> cVals = new List<string>();
            cLbls.Add("全部(" + stateList.Count + ")");
            cVals.Add("");
            for (int i = 0; i < catKeys.Count; i++)
            {
                string ck = catKeys[i];
                cLbls.Add(ck + "(" + stateCatCounts[ck] + ")");
                cVals.Add(ck);
            }
            CodexUI.RenderSubCategoryBar("流派细分：", cLbls.ToArray(), cVals.ToArray(), cat, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = CombineStateCat(state, v); nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            });

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前筛选下暂无武功条目", "请切换顶部收集状态或流派细分标签浏览。");
                return;
            }

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            bool grouped = string.IsNullOrEmpty(cat);
            string prevCat = "";
            for (int i = start; i < end; )
            {
                MartialArtInfo a = shown[i];
                string mc = string.IsNullOrEmpty(a.Category) ? "其他" : a.Category;
                if (grouped && mc != prevCat)
                {
                    int cg = allCatGot.ContainsKey(mc) ? allCatGot[mc] : 0;
                    int ct = allCatTotal.ContainsKey(mc) ? allCatTotal[mc] : 0;
                    string capCat = mc;
                    CodexUI.RenderSubGroupHeader("ma_" + mc, mc + " · 已习 " + cg + "/" + ct, "只看" + mc + " →", delegate
                    {
                        NavRoute nr = route.Clone(); nr.Filter = CombineStateCat(state, capCat); nr.FocusId = ""; nr.Page = 0;
                        CodexUI.NavigateRoute(nr, false);
                    });
                    prevCat = mc;
                }
                MartialArtInfo b = (i + 1 < end && (!grouped || (string.IsNullOrEmpty(shown[i + 1].Category) ? "其他" : shown[i + 1].Category) == mc))
                    ? shown[i + 1] : null;
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "routine:" + a.Icon, a.Category, a.Name,
                    snap.RoutineLv(a.Id) > 0 ? ("已习 Lv." + snap.RoutineLv(a.Id) + "/10") : "未收集",
                    snap.RoutineLv(a.Id) > 0 ? CondState.Done : CondState.Locked,
                    a.SpecialAdd + " · " + a.Sources,
                    "查看攻略 →", "codex://guide/ma/" + a.Id,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : ("routine:" + b.Icon), b == null ? "" : b.Category, b == null ? "" : b.Name,
                    b == null ? "" : (snap.RoutineLv(b.Id) > 0 ? ("已习 Lv." + snap.RoutineLv(b.Id) + "/10") : "未收集"),
                    b != null && snap.RoutineLv(b.Id) > 0 ? CondState.Done : CondState.Locked,
                    b == null ? "" : (b.SpecialAdd + " · " + b.Sources),
                    "查看攻略 →", b == null ? "" : ("codex://guide/ma/" + b.Id));
                i += (b != null ? 2 : 1);
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 2. 内功收集（14，按 获取阶段与来源 细分 + 实时等级与每次练功收益）────
        static void RenderCollectNG(NavRoute route, SaveSnapshot snap)
        {
            List<NeigongInfo> all = CodexData.Neigongs();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string state, cat;
            SplitStateCat(focusId > 0 ? "" : (route.Filter ?? ""), out state, out cat);
            if (state != "" && state != "got" && state != "miss") state = "";

            int gotTotal = 0;
            Dictionary<string, int> allCatTotal = new Dictionary<string, int>();
            Dictionary<string, int> allCatGot = new Dictionary<string, int>();
            Dictionary<string, int> stateCatCounts = new Dictionary<string, int>();
            List<NeigongInfo> stateList = new List<NeigongInfo>();

            for (int i = 0; i < all.Count; i++)
            {
                NeigongInfo n = all[i];
                bool has = snap.NeigongLv(n.Id) > 0;
                if (has) gotTotal++;
                string nc = NgCategoryOf(n.Id);
                if (!allCatTotal.ContainsKey(nc)) { allCatTotal[nc] = 0; allCatGot[nc] = 0; }
                allCatTotal[nc]++;
                if (has) allCatGot[nc]++;

                if (state == "got" && !has) continue;
                if (state == "miss" && has) continue;
                stateList.Add(n);
                if (!stateCatCounts.ContainsKey(nc)) stateCatCounts[nc] = 0;
                stateCatCounts[nc]++;
            }

            if (!string.IsNullOrEmpty(cat) && (!stateCatCounts.ContainsKey(cat) || stateCatCounts[cat] == 0))
                cat = "";

            List<NeigongInfo> shown = new List<NeigongInfo>();
            for (int i = 0; i < stateList.Count; i++)
            {
                NeigongInfo n = stateList[i];
                if (!string.IsNullOrEmpty(cat) && NgCategoryOf(n.Id) != cat) continue;
                shown.Add(n);
            }
            shown.Sort(delegate(NeigongInfo a, NeigongInfo b)
            {
                int ra = OrderIndex(NgCatOrder, NgCategoryOf(a.Id));
                int rb = OrderIndex(NgCatOrder, NgCategoryOf(b.Id));
                return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
            });

            int focusIdx = -1;
            if (focusId > 0)
            {
                for (int i = 0; i < shown.Count; i++)
                    if (shown[i].Id == focusId) { focusIdx = i; break; }
            }

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(" + all.Count + ")", "已习得(" + gotTotal + ")", "未收集(" + (all.Count - gotTotal) + ")", "刷新快照" },
                new string[] { "", "got", "miss", "__refresh" },
                state, delegate(string v)
                {
                    if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                    bool keepCat = false;
                    if (!string.IsNullOrEmpty(cat))
                    {
                        for (int i = 0; i < all.Count; i++)
                        {
                            bool h = snap.NeigongLv(all[i].Id) > 0;
                            if ((v == "" || (v == "got" && h) || (v == "miss" && !h)) && NgCategoryOf(all[i].Id) == cat) { keepCat = true; break; }
                        }
                    }
                    NavRoute nr = route.Clone(); nr.Filter = keepCat ? CombineStateCat(v, cat) : v; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                }, 0, 1, null);

            int bannerGot = string.IsNullOrEmpty(cat) ? gotTotal : (allCatGot.ContainsKey(cat) ? allCatGot[cat] : 0);
            int bannerTot = string.IsNullOrEmpty(cat) ? all.Count : (allCatTotal.ContainsKey(cat) ? allCatTotal[cat] : 0);
            CodexUI.RenderBannerCard(string.IsNullOrEmpty(cat) ? "内功收集" : ("内功收集 · " + cat),
                "全 14 本主角内功按师门传承 / 商店与城池 / 养成奇遇 / 终局大地图细分，展示实时等级与每次练功属性提升。",
                bannerGot + " / " + bannerTot + " (" + Pct(bannerGot, bannerTot) + ")", (float)bannerGot / Math.Max(1, bannerTot), "");

            List<string> catKeys = OrderedCategoryKeys(stateCatCounts, NgCatOrder);
            List<string> cLbls = new List<string>();
            List<string> cVals = new List<string>();
            cLbls.Add("全部(" + stateList.Count + ")");
            cVals.Add("");
            for (int i = 0; i < catKeys.Count; i++)
            {
                string ck = catKeys[i];
                cLbls.Add(ck + "(" + stateCatCounts[ck] + ")");
                cVals.Add(ck);
            }
            CodexUI.RenderSubCategoryBar("获取分类：", cLbls.ToArray(), cVals.ToArray(), cat, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = CombineStateCat(state, v); nr.FocusId = "";
                CodexUI.NavigateRoute(nr, false);
            });

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前筛选下暂无内功条目", "请切换顶部收集状态或分类标签浏览。");
                return;
            }

            bool grouped = string.IsNullOrEmpty(cat);
            string prevCat = "";
            for (int i = 0; i < shown.Count; )
            {
                NeigongInfo a = shown[i];
                string nca = NgCategoryOf(a.Id);
                if (grouped && nca != prevCat)
                {
                    int cg = allCatGot.ContainsKey(nca) ? allCatGot[nca] : 0;
                    int ct = allCatTotal.ContainsKey(nca) ? allCatTotal[nca] : 0;
                    string capCat = nca;
                    CodexUI.RenderSubGroupHeader("ng_" + nca, nca + " · 已习 " + cg + "/" + ct, "只看" + nca + " →", delegate
                    {
                        NavRoute nr = route.Clone(); nr.Filter = CombineStateCat(state, capCat); nr.FocusId = "";
                        CodexUI.NavigateRoute(nr, false);
                    });
                    prevCat = nca;
                }
                NeigongInfo b = (i + 1 < shown.Count && (!grouped || NgCategoryOf(shown[i + 1].Id) == nca)) ? shown[i + 1] : null;
                int lva = snap.NeigongLv(a.Id);
                int lvb = b != null ? snap.NeigongLv(b.Id) : 0;
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "neigong:" + a.Icon, nca, a.Name,
                    lva > 0 ? ("已习 Lv." + lva + "/10") : "未收集",
                    lva > 0 ? CondState.Done : CondState.Locked,
                    "每次练功 " + a.TrainGain + " · " + a.Sources,
                    string.IsNullOrEmpty(a.LinkProgress) ? "查看攻略 →" : "前置追踪 →",
                    string.IsNullOrEmpty(a.LinkProgress) ? ("codex://guide/ng/" + a.Id) : a.LinkProgress,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : ("neigong:" + b.Icon), b == null ? "" : NgCategoryOf(b.Id), b == null ? "" : b.Name,
                    lvb > 0 ? ("已习 Lv." + lvb + "/10") : "未收集",
                    lvb > 0 ? CondState.Done : CondState.Locked,
                    b == null ? "" : ("每次练功 " + b.TrainGain + " · " + b.Sources),
                    b != null && !string.IsNullOrEmpty(b.LinkProgress) ? "前置追踪 →" : "查看攻略 →",
                    b == null ? "" : (string.IsNullOrEmpty(b.LinkProgress) ? ("codex://guide/ng/" + b.Id) : b.LinkProgress));
                i += (b != null ? 2 : 1);
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 3. 神兵与装备收集（209，按 11 装备品目细分 + 三态持有/打铁识别）──
        static void RenderCollectEQ(NavRoute route, SaveSnapshot snap)
        {
            List<EquipInfo> all = CodexData.Equips();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string state, cat;
            SplitStateCat(focusId > 0 ? "" : (route.Filter ?? ""), out state, out cat);
            if (state != "" && state != "got" && state != "rec" && state != "miss" && state != "blank") state = "";

            int ownedTotal = 0, craftableTotal = 0;
            Dictionary<string, int> allCatTotal = new Dictionary<string, int>();
            Dictionary<string, int> allCatOwned = new Dictionary<string, int>();
            Dictionary<string, int> stateCatCounts = new Dictionary<string, int>();
            List<EquipInfo> stateList = new List<EquipInfo>();

            for (int i = 0; i < all.Count; i++)
            {
                EquipInfo e = all[i];
                bool own = snap.OwnsItem(e.Id);
                bool rec = !own && e.RecipeId > 0 && snap.HasAbility(e.RecipeId);
                if (own) ownedTotal++;
                else if (rec) craftableTotal++;

                string ec = string.IsNullOrEmpty(e.Category) ? "无限制/特殊" : e.Category;
                if (!allCatTotal.ContainsKey(ec)) { allCatTotal[ec] = 0; allCatOwned[ec] = 0; }
                allCatTotal[ec]++;
                if (own) allCatOwned[ec]++;

                if (state == "got" && !own) continue;
                if (state == "rec" && !rec) continue;
                if (state == "miss" && (own || rec)) continue;
                if (state == "blank" && !e.IsBlank) continue;
                stateList.Add(e);
                if (!stateCatCounts.ContainsKey(ec)) stateCatCounts[ec] = 0;
                stateCatCounts[ec]++;
            }

            if (!string.IsNullOrEmpty(cat) && (!stateCatCounts.ContainsKey(cat) || stateCatCounts[cat] == 0))
                cat = "";

            List<EquipInfo> shown = new List<EquipInfo>();
            for (int i = 0; i < stateList.Count; i++)
            {
                EquipInfo e = stateList[i];
                string ec = string.IsNullOrEmpty(e.Category) ? "无限制/特殊" : e.Category;
                if (!string.IsNullOrEmpty(cat) && ec != cat) continue;
                shown.Add(e);
            }
            shown.Sort(delegate(EquipInfo a, EquipInfo b)
            {
                string ca = string.IsNullOrEmpty(a.Category) ? "无限制/特殊" : a.Category;
                string cb = string.IsNullOrEmpty(b.Category) ? "无限制/特殊" : b.Category;
                int ra = OrderIndex(EqCatOrder, ca);
                int rb = OrderIndex(EqCatOrder, cb);
                return ra != rb ? ra.CompareTo(rb) : a.Id.CompareTo(b.Id);
            });

            int focusIdx = -1;
            if (focusId > 0)
            {
                for (int i = 0; i < shown.Count; i++)
                    if (shown[i].Id == focusId) { focusIdx = i; break; }
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            string activeFull = CombineStateCat(state, cat);
            CodexUI.BuildFilterToolbar(
                new string[] { "全部(" + all.Count + ")", "已持有(" + ownedTotal + ")", "已学图纸(" + craftableTotal + ")", "未收集(" + (all.Count - ownedTotal - craftableTotal) + ")", "重铸胚子" },
                new string[] { "", "got", "rec", "miss", "blank" },
                state, delegate(string v)
                {
                    bool keepCat = false;
                    if (!string.IsNullOrEmpty(cat))
                    {
                        for (int i = 0; i < all.Count; i++)
                        {
                            EquipInfo e = all[i];
                            string ec = string.IsNullOrEmpty(e.Category) ? "无限制/特殊" : e.Category;
                            if (ec != cat) continue;
                            bool own = snap.OwnsItem(e.Id);
                            bool rec = !own && e.RecipeId > 0 && snap.HasAbility(e.RecipeId);
                            if (v == "" || (v == "got" && own) || (v == "rec" && rec) || (v == "miss" && !own && !rec) || (v == "blank" && e.IsBlank))
                            { keepCat = true; break; }
                        }
                    }
                    NavRoute nr = route.Clone(); nr.Filter = keepCat ? CombineStateCat(v, cat) : v; nr.FocusId = ""; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Filter = activeFull; nr.Page = p; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                });

            int bannerOwned = string.IsNullOrEmpty(cat) ? ownedTotal : (allCatOwned.ContainsKey(cat) ? allCatOwned[cat] : 0);
            int bannerTot = string.IsNullOrEmpty(cat) ? all.Count : (allCatTotal.ContainsKey(cat) ? allCatTotal[cat] : 0);
            CodexUI.RenderBannerCard(string.IsNullOrEmpty(cat) ? "装备与图纸收集" : ("装备与图纸收集 · " + EqCatDisplay(cat)),
                "按剑/刀/棍/暗器/短柄/拳套/双武/琴/防具/饰品/特殊细分，三态实时区分「已持有」「已学图纸可打铁(" + craftableTotal + ")」「未收集」。",
                "已持 " + bannerOwned + " / " + bannerTot, (float)bannerOwned / Math.Max(1, bannerTot), "");

            List<string> catKeys = OrderedCategoryKeys(stateCatCounts, EqCatOrder);
            List<string> cLbls = new List<string>();
            List<string> cVals = new List<string>();
            cLbls.Add("全部(" + stateList.Count + ")");
            cVals.Add("");
            for (int i = 0; i < catKeys.Count; i++)
            {
                string ck = catKeys[i];
                cLbls.Add(EqCatDisplay(ck) + "(" + stateCatCounts[ck] + ")");
                cVals.Add(ck);
            }
            CodexUI.RenderSubCategoryBar("装备细分：", cLbls.ToArray(), cVals.ToArray(), cat, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = CombineStateCat(state, v); nr.FocusId = ""; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            });

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前筛选下暂无神兵装备", "请切换顶部持有状态或装备细分标签浏览。");
                return;
            }

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            bool grouped = string.IsNullOrEmpty(cat);
            string prevCat = "";
            for (int i = start; i < end; )
            {
                EquipInfo a = shown[i];
                string ca = string.IsNullOrEmpty(a.Category) ? "无限制/特殊" : a.Category;
                if (grouped && ca != prevCat)
                {
                    int co = allCatOwned.ContainsKey(ca) ? allCatOwned[ca] : 0;
                    int ct = allCatTotal.ContainsKey(ca) ? allCatTotal[ca] : 0;
                    string capCat = ca;
                    CodexUI.RenderSubGroupHeader("eq_" + ca, EqCatDisplay(ca) + " · 已持 " + co + "/" + ct, "只看" + EqCatDisplay(ca) + " →", delegate
                    {
                        NavRoute nr = route.Clone(); nr.Filter = CombineStateCat(state, capCat); nr.FocusId = ""; nr.Page = 0;
                        CodexUI.NavigateRoute(nr, false);
                    });
                    prevCat = ca;
                }
                EquipInfo b = (i + 1 < end && (!grouped || (string.IsNullOrEmpty(shown[i + 1].Category) ? "无限制/特殊" : shown[i + 1].Category) == ca))
                    ? shown[i + 1] : null;
                CondState sa = EqState(snap, a);
                CondState sb = b != null ? EqState(snap, b) : CondState.Locked;
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "item:" + a.Icon, a.IsBlank ? (EqCatDisplay(ca) + "·胚") : EqCatDisplay(ca), a.Name,
                    EqBadge(snap, a), sa,
                    a.Stats + (string.IsNullOrEmpty(a.Sources) ? "" : ("\n获取：" + a.Sources)),
                    "查看攻略 →", "codex://guide/eq/" + a.Id,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : ("item:" + b.Icon), b == null ? "" : (b.IsBlank ? (EqCatDisplay(ca) + "·胚") : EqCatDisplay(ca)), b == null ? "" : b.Name,
                    b == null ? "" : EqBadge(snap, b), sb,
                    b == null ? "" : (b.Stats + (string.IsNullOrEmpty(b.Sources) ? "" : ("\n获取：" + b.Sources))),
                    "查看攻略 →", b == null ? "" : ("codex://guide/eq/" + b.Id));
                i += (b != null ? 2 : 1);
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        static CondState EqState(SaveSnapshot s, EquipInfo e)
        {
            if (s.OwnsItem(e.Id)) return CondState.Done;
            if (e.RecipeId > 0 && s.HasAbility(e.RecipeId)) return CondState.InProgress;
            return CondState.Locked;
        }

        static string EqBadge(SaveSnapshot s, EquipInfo e)
        {
            if (s.IsEquipped(e.Id)) return "穿戴中";
            if (s.OwnsItem(e.Id)) return "已持有";
            if (e.RecipeId > 0 && s.HasAbility(e.RecipeId)) return "可打铁";
            return "未收集";
        }

        // ── 4. 十四天书收集 ─────────────────────────────────────────────────────
        static void RenderCollectTactics(NavRoute route, SaveSnapshot snap)
        {
            List<TacticInfo> all = CodexData.Tactics();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            int got = 0;
            bool hasFocus = false;
            for (int i = 0; i < all.Count; i++)
            {
                if (snap.HasAbility(all[i].Id)) got++;
                if (all[i].Id == focusId) hasFocus = true;
            }

            CodexUI.BuildFilterToolbar(
                new string[] { "全部 14 本天书", "跳转关键进度 · 天书总控" },
                new string[] { "", "p2" }, "",
                delegate(string v) { if (v == "p2") CodexUI.Navigate("codex://progress/tactic", true); },
                0, 1, null);

            CodexUI.RenderBannerCard("十四天书收集",
                "点击任意未习得天书可直达关键进度查看技能、好友与互斥状态。",
                got + " / " + all.Count + " (" + Pct(got, all.Count) + ")", (float)got / Math.Max(1, all.Count), "");

            for (int i = 0; i < all.Count; i += 2)
            {
                TacticInfo a = all[i];
                TacticInfo b = (i + 1 < all.Count) ? all[i + 1] : null;
                bool ga = snap.HasAbility(a.Id);
                bool gb = b != null && snap.HasAbility(b.Id);
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, a.Icon, a.Cost + "策略点", a.Name,
                    ga ? "已习得" : "未收集", ga ? CondState.Done : CondState.Locked,
                    a.Desc, "前置追踪 →", "codex://progress/tactic/" + a.Id,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : b.Icon, b == null ? "" : (b.Cost + "策略点"), b == null ? "" : b.Name,
                    gb ? "已习得" : "未收集", gb ? CondState.Done : CondState.Locked,
                    b == null ? "" : b.Desc, "前置追踪 →", b == null ? "" : ("codex://progress/tactic/" + b.Id));
            }
            if (hasFocus) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 5. 大地图宝箱收集（111，按城分计，未开神装直跳城市攻略！）────────────
        static void RenderCollectChests(NavRoute route, SaveSnapshot snap)
        {
            List<ChestInfo> all = CodexData.Chests();
            string filter = route.Filter ?? "";
            int totalGot = 0;
            for (int i = 0; i < all.Count; i++) if (snap.HasChest(all[i].BoxId)) totalGot++;

            string[] vals = new string[] { "", "miss", "M0005", "M0001", "M0013", "M0019", "M0030", "other" };
            string[] lbls = new string[] { "全部(111)", "未开启(" + (all.Count - totalGot) + ")", "杜康", "洛阳", "杭州", "成都", "宝藏岛", "其他地图" };

            List<ChestInfo> shown = new List<ChestInfo>();
            int shownGot = 0;
            for (int i = 0; i < all.Count; i++)
            {
                ChestInfo c = all[i];
                bool op = snap.HasChest(c.BoxId);
                if (filter == "miss" && op) continue;
                else if (filter == "other" && (c.MapCode == "M0005" || c.MapCode == "M0001" || c.MapCode == "M0003" || c.MapCode == "M0013" || c.MapCode == "M0019" || c.MapCode == "M0030")) continue;
                else if (!string.IsNullOrEmpty(filter) && filter != "miss" && filter != "other")
                {
                    if (filter == "M0001") { if (c.MapCode != "M0001" && c.MapCode != "M0003") continue; }
                    else if (c.MapCode != filter) continue;
                }
                if (op) shownGot++;
                shown.Add(c);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = Math.Min(route.Page, totalPages - 1); if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(lbls, vals, filter, delegate(string v)
            {
                NavRoute nr = route.Clone(); nr.Filter = v; nr.Page = 0;
                CodexUI.NavigateRoute(nr, false);
            }, page, totalPages, delegate(int p)
            {
                NavRoute nr = route.Clone(); nr.Page = p;
                CodexUI.NavigateRoute(nr, false);
            });

            CodexUI.RenderBannerCard("大地图宝箱",
                "当前筛选已开 " + shownGot + "/" + shown.Count + " · 高价值神装/秘籍/图纸宝箱标金，点击直跳对应城市攻略。",
                "已开 " + totalGot + " / 111",
                (float)totalGot / Math.Max(1, all.Count), "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            for (int i = start; i < end; i += 2)
            {
                ChestInfo a = shown[i];
                ChestInfo b = (i + 1 < end) ? shown[i + 1] : null;
                bool oa = snap.HasChest(a.BoxId);
                bool ob = b != null && snap.HasChest(b.BoxId);
                RenderPairCollectRow(
                    a.BoxId, false, "item:" + a.Icon, a.MapName, a.BoxId + (a.IsHighValue ? " [宝]" : ""),
                    oa ? "已开启" : (a.IsHighValue ? "未开·神装" : "未开启"),
                    oa ? CondState.Done : (a.IsHighValue ? CondState.InProgress : CondState.Locked),
                    a.BoxType + "(" + a.Req + ") · " + a.Rewards,
                    "城市攻略 →", MapToSceneUri(a.MapCode),
                    b == null ? null : b.BoxId, false, b == null ? "" : ("item:" + b.Icon), b == null ? "" : b.MapName, b == null ? "" : (b.BoxId + (b.IsHighValue ? " [宝]" : "")),
                    b == null ? "" : (ob ? "已开启" : (b.IsHighValue ? "未开·神装" : "未开启")),
                    ob ? CondState.Done : (b != null && b.IsHighValue ? CondState.InProgress : CondState.Locked),
                    b == null ? "" : (b.BoxType + "(" + b.Req + ") · " + b.Rewards),
                    "城市攻略 →", b == null ? "" : MapToSceneUri(b.MapCode));
            }
        }

        static string MapToSceneUri(string mapCode)
        {
            if (mapCode == "M0005") return "codex://guide/scene/dukang";
            if (mapCode == "M0001" || mapCode == "M0003") return "codex://guide/scene/luoyang";
            if (mapCode == "M0013" || mapCode == "M0025" || mapCode == "M0028") return "codex://guide/scene/hangzhou";
            if (mapCode == "M0019") return "codex://guide/scene/chengdu";
            if (mapCode == "M0030") return "codex://guide/scene/end_dongchang";
            return "codex://guide/scene/end_mengzhu";
        }

        // ── 6. 江湖称号收集（42）────────────────────────────────────────────────
        static void RenderCollectTitles(NavRoute route, SaveSnapshot snap)
        {
            List<TitleInfo> all = CodexData.Titles();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string filter = focusId > 0 ? "" : (route.Filter ?? "");
            int got = 0;
            int focusIdx = -1;
            List<TitleInfo> shown = new List<TitleInfo>();
            for (int i = 0; i < all.Count; i++)
            {
                bool has = snap.HasTitle(all[i].Id);
                if (has) got++;
                if (filter == "got" && !has) continue;
                if (filter == "miss" && has) continue;
                if (all[i].Id == focusId) focusIdx = shown.Count;
                shown.Add(all[i]);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(42)", "已获得(" + got + ")", "未获得(" + (all.Count - got) + ")" },
                new string[] { "", "got", "miss" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("江湖称号",
                "全 42 项称号；满 100 技艺/武艺大师称号自带 +10 名声，冲 500 名声非常实用。",
                got + " / " + all.Count + " (" + Pct(got, all.Count) + ")", (float)got / Math.Max(1, all.Count), "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            for (int i = start; i < end; i += 2)
            {
                TitleInfo a = shown[i];
                TitleInfo b = (i + 1 < end) ? shown[i + 1] : null;
                bool ga = snap.HasTitle(a.Id);
                bool gb = b != null && snap.HasTitle(b.Id);
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "", a.IsMaster ? "满百大师" : "剧情称号", a.Name,
                    ga ? "已获得" : "未获得", ga ? CondState.Done : CondState.Locked,
                    a.Desc + " · " + a.Sources, "", "",
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, "", b == null ? "" : (b.IsMaster ? "满百大师" : "剧情称号"), b == null ? "" : b.Name,
                    gb ? "已获得" : "未获得", gb ? CondState.Done : CondState.Locked,
                    b == null ? "" : (b.Desc + " · " + b.Sources), "", "");
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 7. 终局大地图入队同伴与 5 只隐藏动物伙伴收集（36，仅含队伍栏可入队角色）────
        static void RenderCollectCompanions(NavRoute route, SaveSnapshot snap)
        {
            List<CompanionInfo> all = CodexData.Companions();
            string filter = route.Filter ?? "";
            if (filter == "animal") filter = "隐藏动物伙伴";

            int got = 0, cntH = 0, cntR = 0, cntE = 0, cntA = 0;
            Dictionary<string, int> catTotal = new Dictionary<string, int>();
            Dictionary<string, int> catGot = new Dictionary<string, int>();
            List<CompanionInfo> shown = new List<CompanionInfo>();

            for (int i = 0; i < all.Count; i++)
            {
                CompanionInfo c = all[i];
                bool has = snap.HasCompanion(c.CharId);
                if (has) got++;
                string cat = string.IsNullOrEmpty(c.Category) ? (c.IsAnimal ? "隐藏动物伙伴" : "正派侠友") : c.Category;
                if (cat == "隐藏动物伙伴") cntA++;
                else if (cat == "红颜同伴") cntH++;
                else if (cat == "正派侠友") cntR++;
                else cntE++;

                if (!catTotal.ContainsKey(cat)) { catTotal[cat] = 0; catGot[cat] = 0; }
                catTotal[cat]++;
                if (has) catGot[cat]++;

                if (filter == "got" && !has) continue;
                if (!string.IsNullOrEmpty(filter) && filter != "got" && cat != filter) continue;
                shown.Add(c);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = Math.Min(route.Page, totalPages - 1); if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(" + all.Count + ")", "红颜同伴(" + cntH + ")", "正派侠友(" + cntR + ")", "邪派/龙王(" + cntE + ")", "动物伙伴(" + cntA + ")", "当前在队(" + got + ")" },
                new string[] { "", "红颜同伴", "正派侠友", "邪派/龙王同伴", "隐藏动物伙伴", "got" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Filter = filter; nr.Page = p;
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("终局大地图入队同伴与动物",
                "仅收录终局大地图可正式入队并显示在「状态栏 → 队伍」的 " + (cntH + cntR + cntE) + " 位江湖同伴与 " + cntA + " 只隐藏动物伙伴（不含黑风寨史义等过场临时助战）。",
                "当前在队 " + got + " / " + all.Count, (float)got / Math.Max(1, all.Count), "");

            if (shown.Count == 0)
            {
                CodexUI.RenderEmptyNotice("当前筛选下暂无在队同伴", "进入第四年终局大地图招募同伴/动物后，此处将实时亮显在队成员。");
                return;
            }

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            bool grouped = string.IsNullOrEmpty(filter);
            string prevCat = "";
            for (int i = start; i < end; )
            {
                CompanionInfo a = shown[i];
                string catA = string.IsNullOrEmpty(a.Category) ? (a.IsAnimal ? "隐藏动物伙伴" : "正派侠友") : a.Category;
                if (grouped && catA != prevCat)
                {
                    int cg = catGot.ContainsKey(catA) ? catGot[catA] : 0;
                    int ct = catTotal.ContainsKey(catA) ? catTotal[catA] : 0;
                    string capCat = catA;
                    string shortName = catA == "隐藏动物伙伴" ? "动物伙伴" : (catA == "邪派/龙王同伴" ? "邪派/龙王" : catA);
                    CodexUI.RenderSubGroupHeader("comp_" + catA, catA + " · 当前在队 " + cg + "/" + ct, "只看" + shortName + " →", delegate
                    {
                        NavRoute nr = route.Clone(); nr.Filter = capCat; nr.Page = 0;
                        CodexUI.NavigateRoute(nr, false);
                    });
                    prevCat = catA;
                }
                CompanionInfo b = null;
                if (i + 1 < end)
                {
                    CompanionInfo nb = shown[i + 1];
                    string catB = string.IsNullOrEmpty(nb.Category) ? (nb.IsAnimal ? "隐藏动物伙伴" : "正派侠友") : nb.Category;
                    if (!grouped || catB == catA) b = nb;
                }
                bool ga = snap.HasCompanion(a.CharId);
                bool gb = b != null && snap.HasCompanion(b.CharId);
                string catBDisp = b == null ? "" : (string.IsNullOrEmpty(b.Category) ? (b.IsAnimal ? "隐藏动物伙伴" : "正派侠友") : b.Category);
                RenderPairCollectRow(
                    a.CharId.ToString(), false, "avatar:" + a.Portrait, catA, a.Name,
                    ga ? "已在队伍" : "未入队", ga ? CondState.Done : (a.IsAnimal ? CondState.InProgress : CondState.Locked),
                    a.Guide, a.IsAnimal ? "动物攻略 →" : "", a.IsAnimal ? "codex://guide/scene/end_animals" : "",
                    b == null ? null : b.CharId.ToString(), false, b == null ? "" : ("avatar:" + b.Portrait), catBDisp, b == null ? "" : b.Name,
                    gb ? "已在队伍" : "未入队", gb ? CondState.Done : (b != null && b.IsAnimal ? CondState.InProgress : CondState.Locked),
                    b == null ? "" : b.Guide, b != null && b.IsAnimal ? "动物攻略 →" : "", b != null && b.IsAnimal ? "codex://guide/scene/end_animals" : "");
                i += (b != null ? 2 : 1);
            }
        }

        // ── 8. 全 164 成就与 32 江湖历练（跨周目 AchievementManager）─────────────
        static void RenderCollectAchi(NavRoute route, SaveSnapshot snap)
        {
            List<AchiInfo> all = CodexData.Achievements();
            string filter = route.Filter ?? "";
            int totalGot = 0;
            List<AchiInfo> shown = new List<AchiInfo>();
            for (int i = 0; i < all.Count; i++)
            {
                AchiInfo a = all[i];
                bool op = snap.IsAchiOpen(a.Id);
                if (op) totalGot++;
                if (filter == "0" && a.Type != 0) continue;
                if (filter == "1" && a.Type != 1) continue;
                if (filter == "2" && a.Type != 2) continue;
                if (filter == "miss" && op) continue;
                shown.Add(a);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = Math.Min(route.Page, totalPages - 1); if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(164)", "武林通鉴(31)", "侠客风云(101)", "江湖历练(32)", "仅看未达成" },
                new string[] { "", "0", "1", "2", "miss" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p;
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("成就与江湖历练",
                "跨周目云存档同步 · 全 164 条成就含 32 条江湖历练（累计型历练按存档 GUID 去重）。",
                totalGot + " / " + all.Count + " (" + Pct(totalGot, all.Count) + ")", (float)totalGot / Math.Max(1, all.Count), "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            for (int i = start; i < end; i += 2)
            {
                AchiInfo a = shown[i];
                AchiInfo b = (i + 1 < end) ? shown[i + 1] : null;
                bool oa = snap.IsAchiOpen(a.Id);
                bool ob = b != null && snap.IsAchiOpen(b.Id);
                string ta = oa ? "已达成" : (a.Count > 1 ? (snap.GetAchiNow(a.Id) + "/" + a.Count) : "未达成");
                string tb = b == null ? "" : (ob ? "已达成" : (b.Count > 1 ? (snap.GetAchiNow(b.Id) + "/" + b.Count) : "未达成"));

                RenderPairCollectRow(
                    a.Id.ToString(), false, string.IsNullOrEmpty(a.Image) ? "" : ("achi:" + a.Image), a.TypeName, a.Name, ta, oa ? CondState.Done : CondState.Locked,
                    a.Explain, "", "",
                    b == null ? null : b.Id.ToString(), false, b == null || string.IsNullOrEmpty(b.Image) ? "" : ("achi:" + b.Image), b == null ? "" : b.TypeName, b == null ? "" : b.Name,
                    tb, ob ? CondState.Done : CondState.Locked,
                    b == null ? "" : b.Explain, "", "");
            }
        }

        // ── 通用高颜值双列收集卡片行（原生图标/结局图 + >=16px 完整动态折行，绝不截断）────
        static int MeasureCollectCardHeight(int cw, string iconSpec, string desc, string actLbl, string actUri)
        {
            int leftOff = 20;
            if (!string.IsNullOrEmpty(iconSpec))
                leftOff = iconSpec.StartsWith("achi:") ? 84 : 90;
            int descW = Math.Max(140, cw - leftOff - 18);
            int descLines = CodexUI.EstimateWrappedLines(desc, descW, 16);
            bool hasAct = !string.IsNullOrEmpty(actUri) && !string.IsNullOrEmpty(actLbl);
            int minH = (!string.IsNullOrEmpty(iconSpec) && iconSpec.StartsWith("achi:")) ? 112 : 104;
            return Math.Max(minH, 50 + descLines * 23 + (hasAct ? 28 : 14));
        }

        static void RenderPairCollectRow(
            string idA, bool focA, string iconA, string catA, string titleA, string badgeA, CondState stA, string descA, string actLblA, string actUriA,
            string idB, bool focB, string iconB, string catB, string titleB, string badgeB, CondState stB, string descB, string actLblB, string actUriB)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap) / 2);
                int hA = MeasureCollectCardHeight(cw, iconA, descA, actLblA, actUriA);
                int hB = (idB != null) ? MeasureCollectCardHeight(cw, iconB, descB, actLblB, actUriB) : 104;
                int h = CodexUI.MakeEven(Math.Max(hA, hB));
                float cy = CodexUI.AllocCursorY(h, 10f);
                if (focA || focB) CodexUI.MarkScrollFocusHere(cy);

                float lx = -8f - (cw + gap) * 0.5f;
                float rx = -8f + (cw + gap) * 0.5f;
                DrawCollectCard(idA, focA, iconA, lx, cy, cw, h, catA, titleA, badgeA, stA, descA, actLblA, actUriA);
                if (idB != null)
                    DrawCollectCard(idB, focB, iconB, rx, cy, cw, h, catB, titleB, badgeB, stB, descB, actLblB, actUriB);
            });
        }

        static void DrawCollectCard(string id, bool isFocus, string iconSpec, float cx, float cy, int w, int h,
            string cat, string title, string badge, CondState st, string desc, string actLbl, string actUri)
        {
            GameObject card = Ngui.Node("Col_" + id, CodexUI.MainContentParent, new Vector3(cx, cy, 0f));
            Color sBg, sBd, sTx;
            CodexUI.GetStateColors(st, out sBg, out sBd, out sTx);

            Color bgN = isFocus ? CodexUI.CardFocusBg :
                        (st == CondState.Done ? new Color(0.030f, 0.112f, 0.096f, 0.90f) : CodexUI.CardBg);
            Color bdN = isFocus ? CodexUI.CardFocusBd :
                        (st == CondState.Done ? CodexUI.DoneBd : (st == CondState.InProgress ? CodexUI.Gold : CodexUI.CardBd));

            RoundRef bgR = UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bgN, 2);
            RoundRef bdR = UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, isFocus ? 2 : 1, bdN, 3);

            // 左侧状态竖条
            UiKit.RoundSolid(card.transform, "Strip", new Vector3(-w * 0.5f + 5f, 0f, 0f), 4, h - 18, 2,
                st == CondState.Done ? CodexUI.DoneBd : (st == CondState.InProgress ? CodexUI.Gold : CodexUI.LockBd), 4);

            int leftOff = 20;
            if (!string.IsNullOrEmpty(iconSpec))
            {
                if (iconSpec.StartsWith("achi:"))
                {
                    // 原版成就/结局图为 220x400 立轴画卷（比例 0.55），以 54x90 立轴框完整展示！
                    CodexUI.DrawEndingArt(card.transform, -w * 0.5f + 44f, 0f, 54, 90, iconSpec.Substring(5), title, bdN, 5, st != CondState.Done);
                    leftOff = 84;
                }
                else
                {
                    CodexUI.DrawTypedIcon(card.transform, -w * 0.5f + 48f, 0f, 64, iconSpec, title, bdN, 5);
                    leftOff = 90;
                }
            }

            float lx = -w * 0.5f + leftOff;
            float topY = h * 0.5f - 26f;
            int catW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(cat, 16)) + 20, 62, 114));
            CodexUI.DrawPill(card.transform, lx + catW * 0.5f, topY, catW, 26, cat, CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);

            int badgeW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(badge, 16)) + 22, 86, 124));
            object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx + catW + 10f, topY, 0f)),
                CodexUI.UiFont, title, 20, st == CondState.Done ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);
            Ngui.Set(tl, "mEncoding", false);
            CodexUI.FitSingleLine(tl, Math.Max(100, w - leftOff - catW - badgeW - 36), 28);

            CodexUI.DrawPill(card.transform, w * 0.5f - 14f - badgeW * 0.5f, topY, badgeW, 28, badge, sBg, sBd, sTx, 6);

            int descW = Math.Max(140, w - leftOff - 18);
            object dl = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(lx, topY - 22f, 0f)),
                CodexUI.UiFont, desc, 16, st == CondState.Done ? CodexUI.MistText : CodexUI.MutedText, 5, "TopLeft", "Left", true, descW);
            Ngui.Set(dl, "mEncoding", false);

            if (!string.IsNullOrEmpty(actUri) && !string.IsNullOrEmpty(actLbl))
                CodexUI.DrawActionLink(card.transform, w * 0.5f - 12f, -h * 0.5f + 16f, actLbl, actUri, 6);

            Ngui.Box(card, w, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bgN, CodexUI.CardBgHover, bdR, bdN, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
            if (!string.IsNullOrEmpty(actUri))
            {
                string u = actUri;
                Ngui.Click(card, delegate { CodexUI.Navigate(u, true); });
            }
        }
    }
}
