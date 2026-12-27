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
            if (key == "quiz") { CodexRenderQuiz.Render(route); return; }
            if (key == "cond") { RenderConditions(route); return; }
            if (key == "tal") { RenderTalents(route, snap); return; }
            if (key == "store") { RenderStores(route, snap); return; }
            if (key == "gift") { RenderGifts(route, snap); return; }
            RenderScene("dukang", route, snap);
        }

        static string SubSceneLabel(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            string c = code.Trim();
            if (string.Equals(c, "M0005", StringComparison.OrdinalIgnoreCase)) return "杜康村";
            if (string.Equals(c, "M0001", StringComparison.OrdinalIgnoreCase)) return "洛阳城内";
            if (string.Equals(c, "M0003", StringComparison.OrdinalIgnoreCase)) return "洛阳城外";
            if (string.Equals(c, "M0013", StringComparison.OrdinalIgnoreCase)) return "杭州城内";
            if (string.Equals(c, "M0025", StringComparison.OrdinalIgnoreCase)) return "龙井村";
            if (string.Equals(c, "M0028", StringComparison.OrdinalIgnoreCase)) return "灵隐寺";
            if (string.Equals(c, "M0019", StringComparison.OrdinalIgnoreCase)) return "成都城内";
            if (string.Equals(c, "M0031", StringComparison.OrdinalIgnoreCase)) return "忘忧谷";
            if (string.Equals(c, "endgame", StringComparison.OrdinalIgnoreCase)) return "终局回访";
            return c;
        }

        static bool EvalStepAtom(SaveSnapshot snap, string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            int colon = token.IndexOf(':');
            if (colon > 0)
            {
                string kind = token.Substring(0, colon).Trim().ToLowerInvariant();
                string val = token.Substring(colon + 1).Trim();
                if (val.Length == 0) return false;
                int id;
                if (kind == "title") return int.TryParse(val, out id) && snap.HasTitle(id);
                if (kind == "ev") return int.TryParse(val, out id) && snap.HasMovieEvent(id);
                if (kind == "ng") return int.TryParse(val, out id) && snap.NeigongLv(id) > 0;
                if (kind == "rt") return int.TryParse(val, out id) && snap.RoutineLv(id) > 0;
                if (kind == "q") return snap.HasQuest(val);
                if (kind == "col") return snap.HasCollection(val);
                if (kind == "dev") return int.TryParse(val, out id) && snap.HasDev(id);
                if (kind == "item") return int.TryParse(val, out id) && snap.OwnsItem(id);
                if (kind == "team") return int.TryParse(val, out id) && snap.HasCompanion(id);
                if (kind == "achi") return int.TryParse(val, out id) && snap.IsAchiOpen(id);
            }
            return snap.HasFlag(token);
        }

        // 支持逗号 AND、竖线 OR 及前缀 title:/ev:/q:/ng:/rt:/col:/dev:/item:/team:/achi:
        static bool EvalStepDone(SaveSnapshot snap, string flagExpr, string boxId)
        {
            if (snap == null || !snap.HasSave) return false;
            bool hasBoxes = false;
            if (!string.IsNullOrEmpty(boxId))
            {
                string[] boxes = boxId.Split(',');
                for (int i = 0; i < boxes.Length; i++)
                {
                    string bid = boxes[i].Trim();
                    if (bid.Length == 0) continue;
                    hasBoxes = true;
                    if (!snap.HasChest(bid)) return false;
                }
            }
            if (string.IsNullOrEmpty(flagExpr)) return hasBoxes;
            string[] clauses = flagExpr.Split(',');
            bool anyClause = false;
            for (int i = 0; i < clauses.Length; i++)
            {
                string clause = clauses[i].Trim();
                if (clause.Length == 0) continue;
                anyClause = true;
                string[] alts = clause.Split('|');
                bool ok = false;
                for (int j = 0; j < alts.Length; j++)
                {
                    string atom = alts[j].Trim();
                    if (atom.Length > 0 && EvalStepAtom(snap, atom)) { ok = true; break; }
                }
                if (!ok) return false;
            }
            return anyClause || hasBoxes;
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

            // 顶栏快速切换按钮（前期四城 + 忘忧谷 / 终局五线 + 动物伙伴）
            string[] qLbls = new string[] { "杜康", "洛阳", "杭州", "成都", "忘忧谷", "盟主线", "天王线", "龙王线", "东厂线", "大忠线", "动物伙伴" };
            string[] qIds = new string[] { "dukang", "luoyang", "hangzhou", "chengdu", "wangyou", "end_mengzhu", "end_tianwang", "end_longwang", "end_dongchang", "end_dazhong", "end_animals" };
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

            // 计算本场景已打勾支线数（读档时），以及 P1/P2/子场景筛选计数
            int doneSteps = 0, trackedSteps = 0, p1Count = 0, p2Count = 0;
            List<string> subKeys = new List<string>();
            Dictionary<string, int> subCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sc.Steps.Count; i++)
            {
                SceneStep st = sc.Steps[i];
                if (st.Priority == 1) p1Count++;
                else p2Count++;
                if (!string.IsNullOrEmpty(st.SubScene))
                {
                    int cnt;
                    if (!subCounts.TryGetValue(st.SubScene, out cnt)) subKeys.Add(st.SubScene);
                    subCounts[st.SubScene] = cnt + 1;
                }
                if (hasSave && (!string.IsNullOrEmpty(st.FlagId) || !string.IsNullOrEmpty(st.BoxId)))
                {
                    trackedSteps++;
                    if (EvalStepDone(snap, st.FlagId, st.BoxId)) doneSteps++;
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
                    warn = "【行前自检】四艺最低 " + minArt + "/40(见香儿) · 鉴定 " + app + "(30赎簪/70开箱) · 钱 " + snap.Money + " · 龙井村戌时封门!";
            }
            else if (hasSave && sc.Id == "luoyang" && snap.Round <= 30)
            {
                int savvy = snap.Prop(0, 4);
                warn = "【行前自检】悟性 " + savvy + "/100 · 金钱 " + snap.Money + "（学无敌极限流需鸡神功+悟性100，扫当铺建议带 2 万钱，出城找徐子骐拿金雁功）";
            }

            CodexUI.RenderBannerCard(sc.Name + "攻略", sc.Timing + "  |  " + sc.Overview, badge, ratio, warn);

            // 二级筛选条：重要程度（全部 / 关键必做 / 普通可选）+ 子场景筛选（如 M0001/M0003/M0013/M0025/M0028/endgame）
            string rawFlt = (route.Filter ?? "").Trim();
            List<string> fLbls = new List<string>();
            List<string> fVals = new List<string>();
            fLbls.Add("全部(" + sc.Steps.Count + ")"); fVals.Add("");
            if (p1Count > 0 && p2Count > 0)
            {
                fLbls.Add("关键必做(" + p1Count + ")"); fVals.Add("p1");
                fLbls.Add("普通可选(" + p2Count + ")"); fVals.Add("p2");
            }
            if (subKeys.Count > 1)
            {
                for (int i = 0; i < subKeys.Count; i++)
                {
                    string sk = subKeys[i];
                    fLbls.Add(SubSceneLabel(sk) + "(" + subCounts[sk] + ")");
                    fVals.Add(sk);
                }
            }
            string activeVal = "";
            for (int i = 0; i < fVals.Count; i++)
            {
                if (string.Equals(fVals[i], rawFlt, StringComparison.OrdinalIgnoreCase))
                {
                    activeVal = fVals[i];
                    break;
                }
            }
            if (fLbls.Count > 1)
            {
                CodexUI.RenderSubCategoryBar("分层/子场景", fLbls.ToArray(), fVals.ToArray(), activeVal, delegate(string v)
                {
                    NavRoute nr = route.Clone();
                    nr.Filter = v;
                    CodexUI.NavigateRoute(nr, false);
                });
            }

            int rendered = 0;
            for (int i = 0; i < sc.Steps.Count; i++)
            {
                SceneStep st = sc.Steps[i];
                if (string.Equals(activeVal, "p1", StringComparison.OrdinalIgnoreCase) && st.Priority != 1) continue;
                if (string.Equals(activeVal, "p2", StringComparison.OrdinalIgnoreCase) && st.Priority != 2) continue;
                if (!string.IsNullOrEmpty(activeVal) &&
                    !string.Equals(activeVal, "p1", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(activeVal, "p2", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(st.SubScene, activeVal, StringComparison.OrdinalIgnoreCase))
                    continue;
                rendered++;

                bool isDone = hasSave && EvalStepDone(snap, st.FlagId, st.BoxId);
                bool isUntracked = hasSave && string.IsNullOrEmpty(st.FlagId) && string.IsNullOrEmpty(st.BoxId) &&
                                   st.Tag != "入口" && st.Tag != "结局" && st.Tag != "分支";
                bool isP1 = st.Priority == 1;
                string subLbl = SubSceneLabel(st.SubScene);

                CodexUI.EnqueueRender(delegate
                {
                    int w = CodexUI.WorkW - 56;
                    int detLines = CodexUI.EstimateWrappedLines(st.Detail, w - 42, 16);
                    int h = CodexUI.MakeEven(Math.Max(118, 62 + detLines * 23 + 14));
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("Step_" + st.Index, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isDone ? new Color(0.032f, 0.118f, 0.098f, 0.90f)
                        : (isP1 ? CodexUI.CardBg : new Color(0.024f, 0.058f, 0.080f, 0.82f));
                    Color bd = isDone ? CodexUI.DoneBd : (st.Tag == "警示" ? CodexUI.FailBd : (isP1 ? CodexUI.CardBd : new Color(0.12f, 0.36f, 0.42f, 0.52f)));
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, 1, bd, 3);

                    float topY = h * 0.5f - 26f;
                    // 序号圆徽
                    Color numBg = isDone ? CodexUI.DoneBd : (st.Tag == "警示" ? CodexUI.FailBd : (isP1 ? CodexUI.Gold : CodexUI.TealBright));
                    UiKit.Circle(Ngui.Node("NumDot", card.transform, new Vector3(-w * 0.5f + 28f, topY, 0f)), numBg, 30, 4);
                    Ngui.Label(Ngui.Node("NumTx", card.transform, new Vector3(-w * 0.5f + 28f, topY, 0f)),
                        CodexUI.UiFont, isDone ? "成" : st.Index.ToString(), 16, new Color(0.02f, 0.06f, 0.08f, 1f), 5, "Center", "Center", false, 0);

                    // 优先级角标：关键必做（鎏金） vs 普通可选（青雾）
                    float px = -w * 0.5f + 50f;
                    string priTxt = isP1 ? "关键必做" : "普通可选";
                    int priW = 86;
                    CodexUI.DrawPill(card.transform, px + priW * 0.5f, topY, priW, 26, priTxt,
                        isP1 ? CodexUI.ProgBg : CodexUI.LockBg,
                        isP1 ? CodexUI.Gold : CodexUI.LockBd,
                        isP1 ? CodexUI.ProgTx : CodexUI.MutedText, 5);
                    px += priW + 8f;

                    // 子场景角标（洛阳城内/洛阳城外/杭州城内/龙井村/灵隐寺/终局回访等）
                    if (!string.IsNullOrEmpty(subLbl))
                    {
                        int subW = CodexUI.MakeEven(Mathf.Max(68, Mathf.RoundToInt(CodexUI.EstimateTextWidth(subLbl, 15)) + 18));
                        CodexUI.DrawPill(card.transform, px + subW * 0.5f, topY, subW, 26, subLbl,
                            new Color(0.04f, 0.13f, 0.16f, 0.90f), CodexUI.Teal, CodexUI.MistText, 5);
                        px += subW + 8f;
                    }

                    // 类型标签
                    Color tBg = st.Tag == "警示" ? CodexUI.FailBg : (st.Tag == "绝学" || st.Tag == "路线" || st.Tag == "神兵" ? CodexUI.ProgBg : CodexUI.LockBg);
                    Color tBd = st.Tag == "警示" ? CodexUI.FailBd : (st.Tag == "绝学" || st.Tag == "路线" || st.Tag == "神兵" ? CodexUI.Gold : CodexUI.TealBright);
                    Color tTx = st.Tag == "警示" ? CodexUI.FailTx : (st.Tag == "绝学" || st.Tag == "路线" || st.Tag == "神兵" ? CodexUI.ProgTx : CodexUI.MistText);
                    int tagW = 64;
                    CodexUI.DrawPill(card.transform, px + tagW * 0.5f, topY, tagW, 26, st.Tag, tBg, tBd, tTx, 5);
                    px += tagW + 10f;

                    float rightUsed = 22f + (!string.IsNullOrEmpty(st.LinkUri) ? 136f : 0f) + (isDone ? 96f : (isUntracked ? 116f : 0f));
                    int titleMaxW = Math.Max(180, Mathf.RoundToInt(w * 0.5f - rightUsed - px));
                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(px, topY, 0f)),
                        CodexUI.UiFont, st.Title, 20, isDone ? CodexUI.DoneTx : CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);
                    CodexUI.FitSingleLine(tl, titleMaxW, 28);

                    if (isDone)
                        CodexUI.DrawPill(card.transform, w * 0.5f - (!string.IsNullOrEmpty(st.LinkUri) ? 196f : 62f), topY, 84, 26, "已完成", CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);
                    else if (isUntracked)
                        CodexUI.DrawPill(card.transform, w * 0.5f - (!string.IsNullOrEmpty(st.LinkUri) ? 206f : 72f), topY, 104, 26, "无存档标记", CodexUI.LockBg, CodexUI.LockBd, CodexUI.MutedText, 6);

                    if (!string.IsNullOrEmpty(st.LinkUri))
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, topY, "关联详情 →", st.LinkUri, 6);

                    object dt = Ngui.Label(Ngui.Node("Detail", card.transform, new Vector3(-w * 0.5f + 20f, topY - 26f, 0f)),
                        CodexUI.UiFont, st.Detail, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - 42);
                    Ngui.Set(dt, "mEncoding", false);
                    Ngui.MarkChanged(dt);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }

            if (rendered == 0)
                CodexUI.RenderEmptyNotice("当前筛选下暂无步骤", "请切换上方「全部 / 关键必做 / 子场景」筛选标签。");
        }

        // ── 2. 专题速查（新手5铁律 / 180回合轴 / 毕业搭配 / 小游戏）──────────
        static void RenderRefGuides(NavRoute route)
        {
            List<RefGuideInfo> all = CodexData.RefGuides();
            string[] lbls = new string[all.Count];
            string[] vals = new string[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                string t = all[i].Title ?? "";
                int cut = t.IndexOf('（');
                if (cut > 0) t = t.Substring(0, cut);
                lbls[i] = t;
                vals[i] = all[i].Id;
            }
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
                    int descLines = CodexUI.EstimateWrappedLines(t.Desc, w - 36, 16);
                    int h = CodexUI.MakeEven(Math.Max(104, 54 + descLines * 23 + 14));
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("Tal_" + t.Id, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = activeNow ? new Color(0.044f, 0.145f, 0.125f, 0.94f) : CodexUI.CardBg;
                    Color bd = activeNow ? CodexUI.Gold : CodexUI.CardBd;
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, activeNow ? 2 : 1, bd, 3);

                    float topY = h * 0.5f - 24f;
                    CodexUI.DrawPill(card.transform, -w * 0.5f + 56f, topY, 78, 26, t.GroupName, CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);
                    Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(-w * 0.5f + 106f, topY, 0f)),
                        CodexUI.UiFont, t.Name, 20, activeNow ? CodexUI.Gold : CodexUI.Ivory, 6, "Left", "Left", false, 0);

                    if (activeNow)
                        CodexUI.DrawPill(card.transform, -w * 0.5f + 286f, topY, 106, 26, "本档已装备", CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);

                    string unlTxt = t.IsDefault ? "开局自带" : ("解锁：" + t.UnlockText);
                    int unlW = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(unlTxt, 16)) + 26, 110, 360));
                    CodexUI.DrawPill(card.transform, w * 0.5f - 18f - unlW * 0.5f, topY, unlW, 28, unlTxt,
                        t.IsDefault ? CodexUI.LockBg : CodexUI.ProgBg, t.IsDefault ? CodexUI.LockBd : CodexUI.Gold,
                        t.IsDefault ? CodexUI.MistText : CodexUI.ProgTx, 5);

                    object desc = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(-w * 0.5f + 18f, topY - 22f, 0f)),
                        CodexUI.UiFont, t.Desc, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - 36);
                    Ngui.Set(desc, "mEncoding", false);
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
                    string itemTxt = "商品：" + st.ItemsSummary;
                    int estLines = Math.Max(1, CodexUI.EstimateWrappedLines(itemTxt, w - 114, 16));
                    int h = CodexUI.MakeEven(Math.Max(114, 64 + estLines * 24 + 16));
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    GameObject card = Ngui.Node("St_" + st.StoreId, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = activeNow ? CodexUI.CardFocusBg : (isSinglesDay ? new Color(0.09f, 0.08f, 0.05f, 0.92f) : CodexUI.CardBg);
                    Color bd = activeNow ? CodexUI.DoneBd : (isSinglesDay ? CodexUI.Gold : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, (isSinglesDay || activeNow) ? 2 : 1, bd, 3);

                    float topY = h * 0.5f - 25f;
                    CodexUI.DrawGameIcon(card.transform, -w * 0.5f + 46f, 0f, 64, "item", st.Icon, "商", bd, 5);
                    float lx = -w * 0.5f + 92f;

                    object tl = Ngui.Label(Ngui.Node("Title", card.transform, new Vector3(lx, topY, 0f)),
                        CodexUI.UiFont, st.Name, 20, isSinglesDay ? CodexUI.Gold : CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(tl, "mEncoding", false);
                    CodexUI.FitSingleLine(tl, w - 260, 28);

                    if (activeNow)
                        CodexUI.DrawPill(card.transform, w * 0.5f - 82f, topY, 126, 28, "本回合在售!", CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);
                    else if (isSinglesDay)
                        CodexUI.DrawPill(card.transform, w * 0.5f - 82f, topY, 126, 28, "光棍节限定", CodexUI.ProgBg, CodexUI.Gold, CodexUI.ProgTx, 6);

                    object it = Ngui.Label(Ngui.Node("Items", card.transform, new Vector3(lx, topY - 26f, 0f)),
                        CodexUI.UiFont, itemTxt, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, w - 114);
                    Ngui.Set(it, "mEncoding", false);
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
                    int lineMaxW = string.IsNullOrEmpty(g.TopGiftIcon) ? (w - 118) : (w - 186);
                    string topStr = "最爱礼物：" + g.TopGifts;
                    string badStr = "忌讳雷区：" + g.AvoidGifts;
                    int topLines = CodexUI.EstimateWrappedLines(topStr, lineMaxW, 16);
                    int badLines = CodexUI.EstimateWrappedLines(badStr, lineMaxW, 16);
                    int h = CodexUI.MakeEven(Math.Max(114, 52 + topLines * 23 + 6 + badLines * 23 + 14));
                    float cy = CodexUI.AllocCursorY(h, 10f);
                    if (isFocus) CodexUI.MarkScrollFocusHere(cy);
                    GameObject card = Ngui.Node("Gift_" + g.NpcId, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                    Color bg = isFocus ? CodexUI.CardFocusBg : CodexUI.CardBg;
                    Color bd = isFocus ? CodexUI.CardFocusBd : (aff >= 100 ? CodexUI.DoneBd : CodexUI.CardBd);
                    UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, w, h, 10, bg, 2);
                    UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, w, h, 10, isFocus ? 2 : 1, bd, 3);

                    CodexUI.DrawAvatar(card.transform, -w * 0.5f + 48f, 0f, 72, g.QHead, g.NpcName,
                        aff >= 100 ? CodexUI.DoneBd : CodexUI.Gold, 4);

                    float topY = h * 0.5f - 26f;
                    float lx = -w * 0.5f + 98f;
                    object nmLbl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                        CodexUI.UiFont, g.NpcName, 21, CodexUI.Gold, 6, "Left", "Left", false, 0);
                    Ngui.Set(nmLbl, "mEncoding", false);
                    int grpW = CodexUI.MakeEven(Mathf.Max(88, Mathf.RoundToInt(CodexUI.EstimateTextWidth(g.Group, 16)) + 22));
                    CodexUI.DrawPill(card.transform, lx + CodexUI.EstimateTextWidth(g.NpcName, 21) + 14f + grpW * 0.5f, topY, grpW, 26, g.Group, CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);

                    if (hasSave)
                    {
                        string afTxt = aff < 0 ? "未结识" : ("好感 " + aff + "/100");
                        CondState cs = aff >= 100 ? CondState.Done : (aff >= 0 ? CondState.InProgress : CondState.Locked);
                        Color sb, sbd, st; CodexUI.GetStateColors(cs, out sb, out sbd, out st);
                        CodexUI.DrawPill(card.transform, w * 0.5f - (g.Group == "红颜" || g.Group == "孟尝好友" ? 210f : 76f), topY, 118, 28, afTxt, sb, sbd, st, 6);
                    }
                    if (g.Group == "红颜")
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, topY, "红颜进度 →", "codex://progress/heroine/" + g.NpcId, 6);
                    else if (g.Group == "孟尝好友")
                        CodexUI.DrawActionLink(card.transform, w * 0.5f - 16f, topY, "孟尝进度 →", "codex://progress/mengchang", 6);

                    if (!string.IsNullOrEmpty(g.TopGiftIcon))
                        CodexUI.DrawGameIcon(card.transform, w * 0.5f - 44f, -10f, 52, "item", g.TopGiftIcon, "礼", CodexUI.Gold, 5);

                    float yText = topY - 22f;
                    object top = Ngui.Label(Ngui.Node("Top", card.transform, new Vector3(lx, yText, 0f)),
                        CodexUI.UiFont, topStr, 16, CodexUI.DoneTx, 5, "TopLeft", "Left", true, lineMaxW);
                    Ngui.Set(top, "mEncoding", false);

                    object bad = Ngui.Label(Ngui.Node("Bad", card.transform, new Vector3(lx, yText - topLines * 23f - 6f, 0f)),
                        CodexUI.UiFont, badStr, 16, new Color(1.00f, 0.72f, 0.68f, 1f), 5, "TopLeft", "Left", true, lineMaxW);
                    Ngui.Set(bad, "mEncoding", false);

                    Ngui.Box(card, w, h, CodexUI.Style.Trigger);
                    CodexUI.WireMainScroll(card);
                });
            }
            if (focusIdx >= 0) CodexUI.RequestImmediateFocusFlush();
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

        static int MeasureCondHeight(ConditionInfo c, int cw)
        {
            if (c == null) return 124;
            int textW = cw - 94;
            int dLines = CodexUI.EstimateWrappedLines(c.Desc, textW, 16);
            string relTxt = string.IsNullOrEmpty(c.Related) ? "常见触发：通用战斗或招式/内功附带" : ("常见触发：" + c.Related);
            int rLines = CodexUI.EstimateWrappedLines(relTxt, textW, 16);
            return CodexUI.MakeEven(Math.Max(124, 52 + dLines * 22 + 8 + rLines * 22 + 14));
        }

        static void RenderCondPairRow(ConditionInfo a, ConditionInfo b, string focus)
        {
            CodexUI.EnqueueRender(delegate
            {
                int totalW = CodexUI.WorkW - 56;
                int gap = 14;
                int cw = CodexUI.MakeEven((totalW - gap) / 2);
                int h = Math.Max(MeasureCondHeight(a, cw), MeasureCondHeight(b, cw));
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

            float topY = h * 0.5f - 26f;
            // 原版战斗 Buff 图标（BattleUIAtlas c00001..c00027）
            CodexUI.DrawBattleSprite(card.transform, -cw * 0.5f + 40f, 0f, 52, c.Icon, c.Name, kBd, 5);

            float lx = -cw * 0.5f + 78f;
            object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                CodexUI.UiFont, c.Name, 20, kTx, 6, "Left", "Left", false, 0);
            Ngui.Set(nl, "mEncoding", false);
            CodexUI.FitSingleLine(nl, cw - 270, 28);

            CodexUI.DrawPill(card.transform, cw * 0.5f - 146f, topY, 64, 26, c.Kind, kBg, kBd, kTx, 5);
            CodexUI.DrawPill(card.transform, cw * 0.5f - 60f, topY, 96, 26, c.Turns, CodexUI.LockBg, CodexUI.Teal, CodexUI.MistText, 5);

            int textW = cw - 94;
            int dLines = CodexUI.EstimateWrappedLines(c.Desc, textW, 16);
            object dl = Ngui.Label(Ngui.Node("Desc", card.transform, new Vector3(lx, topY - 22f, 0f)),
                CodexUI.UiFont, c.Desc, 16, CodexUI.Ivory, 5, "TopLeft", "Left", true, textW);
            Ngui.Set(dl, "mEncoding", false);

            string relTxt = string.IsNullOrEmpty(c.Related) ? "常见触发：通用战斗或招式/内功附带" : ("常见触发：" + c.Related);
            object rl = Ngui.Label(Ngui.Node("Rel", card.transform, new Vector3(lx, topY - 22f - dLines * 22f - 8f, 0f)),
                CodexUI.UiFont, relTxt, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, textW);
            Ngui.Set(rl, "mEncoding", false);

            Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
            UiKit.AddRoundHover(card, bgR, bg, CodexUI.CardBgHover, bdR, bd, CodexUI.Gold);
            CodexUI.WireMainScroll(card);
        }
    }
}
