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

        // ── 1. 武功收集（60，含实时等级）────────────────────────────────────────
        static void RenderCollectMA(NavRoute route, SaveSnapshot snap)
        {
            List<MartialArtInfo> all = CodexData.MartialArts();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string filter = focusId > 0 ? "" : (route.Filter ?? "");

            int got = 0;
            List<MartialArtInfo> shown = new List<MartialArtInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                bool has = snap.RoutineLv(all[i].Id) > 0;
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
                new string[] { "全部(" + all.Count + ")", "已习得(" + got + ")", "未收集(" + (all.Count - got) + ")", "刷新快照" },
                new string[] { "", "got", "miss", "__refresh" },
                filter, delegate(string v)
                {
                    if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("武功收集",
                "已习得武功亮显当前等级 Lv.X/10；点击右侧「查看攻略」直跳获取路径。",
                got + " / " + all.Count + " (" + Pct(got, all.Count) + ")", (float)got / Math.Max(1, all.Count), "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            for (int i = start; i < end; i += 2)
            {
                MartialArtInfo a = shown[i];
                MartialArtInfo b = (i + 1 < end) ? shown[i + 1] : null;
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "routine:" + a.Icon, a.Category, a.Name,
                    snap.RoutineLv(a.Id) > 0 ? ("已习 Lv." + snap.RoutineLv(a.Id) + "/10") : "未收集",
                    snap.RoutineLv(a.Id) > 0 ? CondState.Done : CondState.Locked,
                    a.SpecialAdd + " · " + CodexData.Trunc(a.Sources, 28),
                    "查看攻略 →", "codex://guide/ma/" + a.Id,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : ("routine:" + b.Icon), b == null ? "" : b.Category, b == null ? "" : b.Name,
                    b == null ? "" : (snap.RoutineLv(b.Id) > 0 ? ("已习 Lv." + snap.RoutineLv(b.Id) + "/10") : "未收集"),
                    b != null && snap.RoutineLv(b.Id) > 0 ? CondState.Done : CondState.Locked,
                    b == null ? "" : (b.SpecialAdd + " · " + CodexData.Trunc(b.Sources, 28)),
                    "查看攻略 →", b == null ? "" : ("codex://guide/ma/" + b.Id));
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 2. 内功收集（14，含等级与收益）──────────────────────────────────────
        static void RenderCollectNG(NavRoute route, SaveSnapshot snap)
        {
            List<NeigongInfo> all = CodexData.Neigongs();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string filter = focusId > 0 ? "" : (route.Filter ?? "");

            int got = 0;
            List<NeigongInfo> shown = new List<NeigongInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                bool has = snap.NeigongLv(all[i].Id) > 0;
                if (has) got++;
                if (filter == "got" && !has) continue;
                if (filter == "miss" && has) continue;
                if (all[i].Id == focusId) focusIdx = shown.Count;
                shown.Add(all[i]);
            }

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(14)", "已习得(" + got + ")", "未收集(" + (all.Count - got) + ")", "刷新快照" },
                new string[] { "", "got", "miss", "__refresh" },
                filter, delegate(string v)
                {
                    if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                }, 0, 1, null);

            CodexUI.RenderBannerCard("内功收集",
                "全 14 本主角内功实时习得等级与每次练功属性提升，点击直跳前置追踪或攻略。",
                got + " / " + all.Count + " (" + Pct(got, all.Count) + ")", (float)got / Math.Max(1, all.Count), "");

            for (int i = 0; i < shown.Count; i += 2)
            {
                NeigongInfo a = shown[i];
                NeigongInfo b = (i + 1 < shown.Count) ? shown[i + 1] : null;
                int lva = snap.NeigongLv(a.Id);
                int lvb = b != null ? snap.NeigongLv(b.Id) : 0;
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "neigong:" + a.Icon, "内功", a.Name,
                    lva > 0 ? ("已习 Lv." + lva + "/10") : "未收集",
                    lva > 0 ? CondState.Done : CondState.Locked,
                    "每次练功 " + a.TrainGain + " · " + CodexData.Trunc(a.Sources, 18),
                    string.IsNullOrEmpty(a.LinkProgress) ? "查看攻略 →" : "前置追踪 →",
                    string.IsNullOrEmpty(a.LinkProgress) ? ("codex://guide/ng/" + a.Id) : a.LinkProgress,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : ("neigong:" + b.Icon), "内功", b == null ? "" : b.Name,
                    lvb > 0 ? ("已习 Lv." + lvb + "/10") : "未收集",
                    lvb > 0 ? CondState.Done : CondState.Locked,
                    b == null ? "" : ("每次练功 " + b.TrainGain + " · " + CodexData.Trunc(b.Sources, 18)),
                    b != null && !string.IsNullOrEmpty(b.LinkProgress) ? "前置追踪 →" : "查看攻略 →",
                    b == null ? "" : (string.IsNullOrEmpty(b.LinkProgress) ? ("codex://guide/ng/" + b.Id) : b.LinkProgress));
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 3. 神兵与装备收集（209，三态：已持有 / 已学图纸可打铁 / 未收集）────
        static void RenderCollectEQ(NavRoute route, SaveSnapshot snap)
        {
            List<EquipInfo> all = CodexData.Equips();
            int focusId; int.TryParse(route.FocusId ?? "", out focusId);
            string filter = focusId > 0 ? "" : (route.Filter ?? "");

            int owned = 0, craftable = 0;
            List<EquipInfo> shown = new List<EquipInfo>();
            int focusIdx = -1;
            for (int i = 0; i < all.Count; i++)
            {
                EquipInfo e = all[i];
                bool own = snap.OwnsItem(e.Id);
                bool rec = !own && e.RecipeId > 0 && snap.HasAbility(e.RecipeId);
                if (own) owned++;
                else if (rec) craftable++;

                if (filter == "got" && !own) continue;
                if (filter == "rec" && !rec) continue;
                if (filter == "miss" && (own || rec)) continue;
                if (filter == "blank" && !e.IsBlank) continue;
                if (e.Id == focusId) focusIdx = shown.Count;
                shown.Add(e);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = focusIdx >= 0 ? (focusIdx / CodexUI.PageSize) : Math.Min(route.Page, totalPages - 1);
            if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(" + all.Count + ")", "已持有(" + owned + ")", "已学图纸(" + craftable + ")", "未收集(" + (all.Count - owned - craftable) + ")", "重铸胚子" },
                new string[] { "", "got", "rec", "miss", "blank" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.FocusId = ""; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p; nr.FocusId = "";
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("装备与图纸收集",
                "三态实时区分「已持有/穿戴中」「已学图纸可打铁(" + craftable + ")」「未收集」；点击直跳获取与打铁材料。",
                "已持 " + owned + " / " + all.Count, (float)owned / Math.Max(1, all.Count), "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            for (int i = start; i < end; i += 2)
            {
                EquipInfo a = shown[i];
                EquipInfo b = (i + 1 < end) ? shown[i + 1] : null;
                CondState sa = EqState(snap, a);
                CondState sb = b != null ? EqState(snap, b) : CondState.Locked;
                RenderPairCollectRow(
                    a.Id.ToString(), a.Id == focusId, "item:" + a.Icon, a.IsBlank ? (a.Category + "·胚") : a.Category, a.Name,
                    EqBadge(snap, a), sa,
                    CodexData.Trunc(a.Stats + " · " + a.Sources, 32),
                    "查看攻略 →", "codex://guide/eq/" + a.Id,
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, b == null ? "" : ("item:" + b.Icon), b == null ? "" : (b.IsBlank ? (b.Category + "·胚") : b.Category), b == null ? "" : b.Name,
                    b == null ? "" : EqBadge(snap, b), sb,
                    b == null ? "" : CodexData.Trunc(b.Stats + " · " + b.Sources, 32),
                    "查看攻略 →", b == null ? "" : ("codex://guide/eq/" + b.Id));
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
                    a.BoxType + "(" + a.Req + ") · " + CodexData.Trunc(a.Rewards, 26),
                    "城市攻略 →", MapToSceneUri(a.MapCode),
                    b == null ? null : b.BoxId, false, b == null ? "" : ("item:" + b.Icon), b == null ? "" : b.MapName, b == null ? "" : (b.BoxId + (b.IsHighValue ? " [宝]" : "")),
                    b == null ? "" : (ob ? "已开启" : (b.IsHighValue ? "未开·神装" : "未开启")),
                    ob ? CondState.Done : (b != null && b.IsHighValue ? CondState.InProgress : CondState.Locked),
                    b == null ? "" : (b.BoxType + "(" + b.Req + ") · " + CodexData.Trunc(b.Rewards, 26)),
                    "城市攻略 →", b == null ? "" : MapToSceneUri(b.MapCode));
            }
        }

        static string MapToSceneUri(string mapCode)
        {
            if (mapCode == "M0005") return "codex://guide/scene/dukang";
            if (mapCode == "M0001" || mapCode == "M0003") return "codex://guide/scene/luoyang";
            if (mapCode == "M0013" || mapCode == "M0025" || mapCode == "M0028") return "codex://guide/scene/hangzhou";
            if (mapCode == "M0019") return "codex://guide/scene/chengdu";
            if (mapCode == "M0030") return "codex://guide/scene/end_court";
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
                    CodexData.Trunc(a.Desc + " · " + a.Sources, 34), "", "",
                    b == null ? null : b.Id.ToString(), b != null && b.Id == focusId, "", b == null ? "" : (b.IsMaster ? "满百大师" : "剧情称号"), b == null ? "" : b.Name,
                    gb ? "已获得" : "未获得", gb ? CondState.Done : CondState.Locked,
                    b == null ? "" : CodexData.Trunc(b.Desc + " · " + b.Sources, 34), "", "");
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
        }

        // ── 7. 同伴与 5 只隐藏动物伙伴收集（38）─────────────────────────────────
        static void RenderCollectCompanions(NavRoute route, SaveSnapshot snap)
        {
            List<CompanionInfo> all = CodexData.Companions();
            string filter = route.Filter ?? "";
            int got = 0;
            List<CompanionInfo> shown = new List<CompanionInfo>();
            for (int i = 0; i < all.Count; i++)
            {
                bool has = snap.HasCompanion(all[i].CharId);
                if (has) got++;
                if (filter == "animal" && !all[i].IsAnimal) continue;
                if (filter == "got" && !has) continue;
                shown.Add(all[i]);
            }

            int totalPages = Math.Max(1, (shown.Count + CodexUI.PageSize - 1) / CodexUI.PageSize);
            int page = Math.Min(route.Page, totalPages - 1); if (page < 0) page = 0;

            CodexUI.BuildFilterToolbar(
                new string[] { "全部(" + all.Count + ")", "5只隐藏动物伙伴", "当前已入队(" + got + ")" },
                new string[] { "", "animal", "got" },
                filter, delegate(string v)
                {
                    NavRoute nr = route.Clone(); nr.Filter = v; nr.Page = 0;
                    CodexUI.NavigateRoute(nr, false);
                }, page, totalPages, delegate(int p)
                {
                    NavRoute nr = route.Clone(); nr.Page = p;
                    CodexUI.NavigateRoute(nr, false);
                });

            CodexUI.RenderBannerCard("同伴与动物伙伴",
                "大地图入队同伴与 5 只隐藏动物伙伴（鳄鱼佬二/白狼/小黑狼/小猴子/鸡师傅已置顶）。",
                "当前在队 " + got + " / " + all.Count, (float)got / Math.Max(1, all.Count), "");

            int start = page * CodexUI.PageSize;
            int end = Math.Min(shown.Count, start + CodexUI.PageSize);
            for (int i = start; i < end; i += 2)
            {
                CompanionInfo a = shown[i];
                CompanionInfo b = (i + 1 < end) ? shown[i + 1] : null;
                bool ga = snap.HasCompanion(a.CharId);
                bool gb = b != null && snap.HasCompanion(b.CharId);
                RenderPairCollectRow(
                    a.CharId.ToString(), false, "avatar:" + a.Portrait, a.IsAnimal ? "动物伙伴" : "江湖同伴", a.Name,
                    ga ? "已在队伍" : "未入队", ga ? CondState.Done : (a.IsAnimal ? CondState.InProgress : CondState.Locked),
                    CodexData.Trunc(a.Guide, 30), a.IsAnimal ? "动物攻略 →" : "", a.IsAnimal ? "codex://guide/scene/end_animals" : "",
                    b == null ? null : b.CharId.ToString(), false, b == null ? "" : ("avatar:" + b.Portrait), b == null ? "" : (b.IsAnimal ? "动物伙伴" : "江湖同伴"), b == null ? "" : b.Name,
                    gb ? "已在队伍" : "未入队", gb ? CondState.Done : (b != null && b.IsAnimal ? CondState.InProgress : CondState.Locked),
                    b == null ? "" : CodexData.Trunc(b.Guide, 30), b != null && b.IsAnimal ? "动物攻略 →" : "", b != null && b.IsAnimal ? "codex://guide/scene/end_animals" : "");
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
                    CodexData.Trunc(a.Explain, 30), "", "",
                    b == null ? null : b.Id.ToString(), false, b == null || string.IsNullOrEmpty(b.Image) ? "" : ("achi:" + b.Image), b == null ? "" : b.TypeName, b == null ? "" : b.Name,
                    tb, ob ? CondState.Done : CondState.Locked,
                    b == null ? "" : CodexData.Trunc(b.Explain, 30), "", "");
            }
        }

        // ── 通用高颜值双列收集卡片行（原生图标/结局图 + >=16px 清晰排版，单页最多 12 行 = 24 项）────
        static void RenderPairCollectRow(
            string idA, bool focA, string iconA, string catA, string titleA, string badgeA, CondState stA, string descA, string actLblA, string actUriA,
            string idB, bool focB, string iconB, string catB, string titleB, string badgeB, CondState stB, string descB, string actLblB, string actUriB)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap) / 2);
                int h = 104;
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
            int catW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(cat, 16)) + 20, 62, 114));
            CodexUI.DrawPill(card.transform, lx + catW * 0.5f, 22f, catW, 26, cat, CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);

            int badgeW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(badge, 16)) + 22, 86, 124));
            object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx + catW + 10f, 22f, 0f)),
                CodexUI.UiFont, title, 20, st == CondState.Done ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);
            Ngui.Set(tl, "mEncoding", false);
            CodexUI.FitSingleLine(tl, Math.Max(100, w - leftOff - catW - badgeW - 36), 28);

            CodexUI.DrawPill(card.transform, w * 0.5f - 14f - badgeW * 0.5f, 22f, badgeW, 28, badge, sBg, sBd, sTx, 6);

            object dl = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(lx, -20f, 0f)),
                CodexUI.UiFont, desc, 16, st == CondState.Done ? CodexUI.MistText : CodexUI.MutedText, 5, "Left", "Left", false, 0);
            Ngui.Set(dl, "mEncoding", false);
            CodexUI.FitSingleLine(dl, Math.Max(120, w - leftOff - (string.IsNullOrEmpty(actUri) ? 20 : 148)), 24);

            if (!string.IsNullOrEmpty(actUri) && !string.IsNullOrEmpty(actLbl))
                CodexUI.DrawActionLink(card.transform, w * 0.5f - 12f, -20f, actLbl, actUri, 6);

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
