// CodexRenderPersonDetail.cs - 「江湖人物志 · 人物详情」完整档案页。
//
// 内容：
//   * 写实大立绘 + 称号 + 门派 + 武林排名 + 存档实时好感度与入队状态 + 徐子易原典评述 + 原版生平
//   * 战斗面板（参考游戏战斗时可查看的人物详情信息）：
//       - 主角（东方未明）：根据当前存档实时加载气血/内力/攻击/防御/暴击/闪避/反击、当前装备、当前运功内功效果与全部已习武功招式效果！
//       - 任意江湖人物/队友：读取原版战斗档案（品阶/气血/内力/防御/暴闪反/移动 + 功体全部效果 + 战斗武功全招式伤害/耗内/CD/范围/附带状态效果），并叠加存档好感与已入队状态！
//   * 附带赠礼偏好速查（若收录于送礼偏好表），一屏纵览人物全部情报！
using System;
using System.Collections.Generic;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public static class CodexRenderPersonDetail
    {
        public static void Render(NavRoute route, SaveSnapshot snap)
        {
            if (snap == null) snap = SnapshotEngine.Get(false);
            bool hasSave = snap.HasSave;
            TongjianPersonInfo p = CodexData.FindPerson(route.FocusId);
            if (p == null)
            {
                CodexUI.BuildFilterToolbar(
                    new string[] { "← 返回江湖人物志", "武林高手榜" },
                    new string[] { "persons", "rank" }, "",
                    delegate(string v) { CodexUI.Navigate("codex://tongjian/" + v, false); }, 0, 1, null);
                CodexUI.RenderEmptyNotice("未找到该人物档案", "请从「江湖人物志」或「武林高手榜」选择一位人物查看详情。");
                return;
            }

            bool isPlayer = p.NpcId == 100014;
            PersonBattleInfo battle = CodexData.FindPersonBattle(p.NpcId);
            GiftPrefInfo gift = CodexData.FindGift(p.NpcId);

            // 顶部工具栏
            List<string> tl = new List<string>();
            List<string> tv = new List<string>();
            tl.Add("← 返回人物志"); tv.Add("codex://tongjian/persons");
            if (p.Rank > 0 || (isPlayer && hasSave))
            {
                tl.Add(isPlayer ? "高手榜中定位" : ("高手榜 #" + p.Rank));
                tv.Add(isPlayer ? "codex://tongjian/player" : ("codex://tongjian/rank/" + p.Name));
            }
            if (hasSave)
            {
                tl.Add("刷新存档数据"); tv.Add("__refresh");
            }
            CodexUI.BuildFilterToolbar(tl.ToArray(), tv.ToArray(), "", delegate(string v)
            {
                if (v == "__refresh") { CodexUI.ReloadSnapshotAndRefresh(true); return; }
                CodexUI.Navigate(v, true);
            }, 0, 1, null);

            // 1. 人物总览卡（大立绘 + 生平 + 徐氏评述 + 好感/入队）
            RenderHeroHeader(p, isPlayer, battle, hasSave, snap);

            // 2. 战斗实力与属性面板 + 功体 + 招式效果（主角读实时存档，NPC 读战斗档案+存档入队状态）
            if (isPlayer && hasSave)
                RenderLivePlayerCombat(snap);
            else
                RenderNpcCombat(p, battle, hasSave, snap);

            // 3. 赠礼偏好速查（若有）
            if (gift != null)
                RenderGiftStrip(gift, hasSave, snap);
        }

        static void RenderHeroHeader(TongjianPersonInfo p, bool isPlayer, PersonBattleInfo battle, bool hasSave, SaveSnapshot snap)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                string xu = p.XuNote ?? "";
                string bio = p.Bio ?? "";
                bool showBoth = !string.IsNullOrEmpty(xu) && !string.IsNullOrEmpty(bio) && !string.Equals(xu, bio, StringComparison.Ordinal);
                int xuLines = !string.IsNullOrEmpty(xu) ? CodexUI.EstimateWrappedLines(xu, cw - 178, 16) : 0;
                int bioLines = !string.IsNullOrEmpty(bio) ? CodexUI.EstimateWrappedLines((showBoth ? "【原版生平】" : "") + bio, cw - 178, 16) : 0;
                int h = CodexUI.MakeEven(Math.Max(164, 78 + (xuLines > 0 ? xuLines * 24 + 12 : 0) + ((showBoth || xuLines == 0) ? Math.Max(1, bioLines) * 24 + 10 : 0)));
                float cy = CodexUI.AllocCursorY(h, 12f);

                GameObject card = Ngui.Node("PersonHero", CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                Color accent = isPlayer ? CodexUI.DoneBd : (p.Category == "天下三绝艳" ? new Color(0.92f, 0.56f, 0.72f, 0.96f) : CodexUI.Gold);

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 12, new Color(0.042f, 0.118f, 0.146f, 0.94f), 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 12, 2, accent, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 22, 2, accent, 4);

                // 左侧大号写实立绘（110x110）
                CodexUI.DrawAvatar(card.transform, -cw * 0.5f + 74f, 0f, 110, p.Portrait, p.Name, accent, 5);

                float lx = -cw * 0.5f + 148f;
                float topY = h * 0.5f - 30f;
                string showName = (isPlayer && hasSave && !string.IsNullOrEmpty(snap.PlayerName)) ? snap.PlayerName : p.Name;

                object nl = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, showName, 26, CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(nl, "mEncoding", false);
                UiKit.Shadow(nl);

                float xCur = lx + CodexUI.EstimateTextWidth(showName, 26) + 16f;
                if (!string.IsNullOrEmpty(p.Title) && !string.Equals(p.Title, p.Name, StringComparison.Ordinal))
                {
                    int tw = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(p.Title, 16)) + 24, 80, 174));
                    CodexUI.DrawPill(card.transform, xCur + tw * 0.5f, topY, tw, 28, p.Title,
                        CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 5);
                    xCur += tw + 8f;
                }
                if (!string.IsNullOrEmpty(p.Sect) && !string.Equals(p.Sect, p.Title, StringComparison.Ordinal))
                {
                    int sw = CodexUI.MakeEven(Mathf.Clamp(Mathf.RoundToInt(CodexUI.EstimateTextWidth(p.Sect, 16)) + 22, 74, 144));
                    CodexUI.DrawPill(card.transform, xCur + sw * 0.5f, topY, sw, 28, p.Sect,
                        CodexUI.LockBg, CodexUI.TealBright, CodexUI.Ivory, 5);
                }

                // 右上角动态状态徽章（武林排名 + 存档好感 + 是否在队）
                float rx = cw * 0.5f - 20f;
                int dispRank = (isPlayer && hasSave && snap.KofuDisplayRank > 0) ? snap.KofuDisplayRank : p.Rank;
                if (dispRank > 0)
                {
                    CodexUI.DrawPill(card.transform, rx - 58f, topY, 116, 30, "高手榜 #" + dispRank,
                        CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 6);
                    rx -= 126f;
                }
                if (hasSave && !isPlayer && p.NpcId > 0)
                {
                    int af = snap.Aff(p.NpcId);
                    if (af >= 0)
                    {
                        CodexUI.DrawPill(card.transform, rx - 56f, topY, 112, 30, "好感 " + af + "/100",
                            af >= 80 ? CodexUI.DoneBg : CodexUI.LockBg,
                            af >= 80 ? CodexUI.DoneBd : CodexUI.TealBright,
                            af >= 80 ? CodexUI.DoneTx : CodexUI.Ivory, 6);
                        rx -= 122f;
                    }
                    bool inTeam = battle != null && snap.HasCompanion(battle.CharId);
                    if (inTeam)
                    {
                        CodexUI.DrawPill(card.transform, rx - 48f, topY, 96, 30, "已在队中",
                            CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);
                    }
                }
                else if (isPlayer && hasSave)
                {
                    CodexUI.DrawPill(card.transform, rx - 66f, topY, 132, 30, "实时存档同步",
                        CodexUI.DoneBg, CodexUI.DoneBd, CodexUI.DoneTx, 6);
                }

                // 中下部正文：徐子易原典评述 + 原版人物生平
                float textY = topY - 28f;
                if (!string.IsNullOrEmpty(xu))
                {
                    object xl = Ngui.Label(Ngui.Node("XuNote", card.transform, new Vector3(lx, textY, 0f)),
                        CodexUI.UiFont, xu, 16, CodexUI.ProgTx, 5, "TopLeft", "Left", true, cw - 176);
                    Ngui.Set(xl, "mEncoding", false);
                    Ngui.MarkChanged(xl);
                    textY -= (xuLines * 24 + 12);
                }
                if (showBoth || string.IsNullOrEmpty(xu))
                {
                    object bl = Ngui.Label(Ngui.Node("Bio", card.transform, new Vector3(lx, textY, 0f)),
                        CodexUI.UiFont, (showBoth ? "【原版生平】" : "") + bio, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 176);
                    Ngui.Set(bl, "mEncoding", false);
                    Ngui.MarkChanged(bl);
                }

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        // 主角实时存档战斗面板（动态读取当前存档属性、装备、功体与全部已习招式）
        static void RenderLivePlayerCombat(SaveSnapshot s)
        {
            int hpMax = s.Prop(0, 5) > 0 ? s.Prop(0, 5) : s.MaxHp;
            int mpMax = s.Prop(0, 6) > 0 ? s.Prop(0, 6) : s.MaxMp;
            string gearLine = "兵器：" + (string.IsNullOrEmpty(s.EquippedWeaponName) ? "空手" : s.EquippedWeaponName) +
                              "   |   防具：" + (string.IsNullOrEmpty(s.EquippedArmorName) ? "无" : s.EquippedArmorName) +
                              "   |   饰品：" + (string.IsNullOrEmpty(s.EquippedAccName) ? "无" : s.EquippedAccName);

            RenderStatsStrip("当前存档实时战斗面板 · 东方未明", "实时战力 " + s.KofuTotalScore + " 分",
                new string[] { "气血上限", "内力上限", "攻击", "防御", "暴击", "闪避", "反击" },
                new string[] { hpMax.ToString(), mpMax.ToString(), s.Attack.ToString(), s.Defense.ToString(), s.Crit + "%", s.Dodge + "%", s.Counter + "%" },
                gearLine);

            // 当前运功内功 + 已习内功列表
            if (s.NeigongLevels.Count > 0)
            {
                List<int> ngIds = new List<int>(s.NeigongLevels.Keys);
                ngIds.Sort(delegate(int a, int b)
                {
                    if (a == s.ActiveNeigongId) return -1;
                    if (b == s.ActiveNeigongId) return 1;
                    return s.NeigongLv(b).CompareTo(s.NeigongLv(a));
                });
                for (int i = 0; i < ngIds.Count; i++)
                {
                    int nid = ngIds[i];
                    TongjianNeigongInfo ng = CodexData.FindTongjianNeigong(nid);
                    if (ng == null) continue;
                    bool active = (nid == s.ActiveNeigongId);
                    RenderNeigongEffectCard(ng.Name, ng.Icon, ng.Effects,
                        (active ? "当前运功 · " : "已习内功 · ") + "Lv." + s.NeigongLv(nid) + "/10", active);
                }
            }

            // 当前存档全部已习武功招式及每式效果
            if (s.RoutineLevels.Count > 0)
            {
                List<int> rIds = new List<int>(s.RoutineLevels.Keys);
                rIds.Sort(delegate(int a, int b)
                {
                    if (a == s.ActiveRoutineId) return -1;
                    if (b == s.ActiveRoutineId) return 1;
                    return s.RoutineLv(b).CompareTo(s.RoutineLv(a));
                });
                for (int i = 0; i < rIds.Count; i++)
                {
                    int rid = rIds[i];
                    TongjianRoutineInfo rt = CodexData.FindTongjianRoutine(rid);
                    if (rt == null) continue;
                    bool active = (rid == s.ActiveRoutineId);
                    RenderRoutineMoveCard(rt.Name, rt.WeaponType, rt.Icon, rt.MovesPacked,
                        (active ? "当前装备 · " : "已习招式 · ") + "Lv." + s.RoutineLv(rid) + "/10", active);
                }
            }
            else
            {
                CodexUI.RenderEmptyNotice("尚未习得武功招式", "可在养成模式或拜师学艺后返回刷新查看实时招式效果。");
            }
        }

        // NPC / 队友战斗档案面板（参考游戏战斗中人物详情：天/地/人品阶 + 基础面板 + 功体效果 + 全部战斗招式）
        static void RenderNpcCombat(TongjianPersonInfo p, PersonBattleInfo b, bool hasSave, SaveSnapshot s)
        {
            if (b == null)
            {
                CodexUI.RenderEmptyNotice("该人物暂无战斗模板数据", "此人物主要以剧情/说书/隐世身份登场，未配置直接参战模板。");
                return;
            }

            bool inTeam = hasSave && s.HasCompanion(b.CharId);
            string badge = "品阶：" + b.RankTier + (inTeam ? " · 已入队" : "");
            RenderStatsStrip("战斗属性面板（参考战斗详情）", badge,
                new string[] { "气血", "内力", "防御", "暴击", "闪避", "反击", "移动" },
                new string[] { b.Hp.ToString(), b.Sp.ToString(), b.Def.ToString(), b.Crit + "%", b.Dodge + "%", b.Counter + "%", b.Move + "格" },
                "战斗角色编号 #" + b.CharId + " · 数据源自原版战斗配置表（BattleCharacterData / BattleNeigong / BattleAbility）");

            // 功体效果卡
            if (!string.IsNullOrEmpty(b.NeigongName))
            {
                TongjianNeigongInfo ng = CodexData.FindTongjianNeigong(b.NeigongId);
                RenderNeigongEffectCard(b.NeigongName, ng != null ? ng.Icon : "", b.NeigongEffects,
                    ng != null && ng.PlayerUsable ? "主角可学功体" : "专属战斗功体", true);
            }

            // 战斗武功招式卡
            if (!string.IsNullOrEmpty(b.RoutinesPacked))
            {
                string[] blocks = b.RoutinesPacked.Split(new string[] { "@@" }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < blocks.Length; i++)
                {
                    string[] parts = blocks[i].Split('#');
                    if (parts.Length < 3) continue;
                    string rtIcon = parts.Length > 3 ? parts[3] : "";
                    RenderRoutineMoveCard(parts[0], parts[1], rtIcon, parts[2], "战斗武功 #" + (i + 1), i == 0);
                }
            }
        }

        static void RenderStatsStrip(string title, string badge, string[] labels, string[] values, string footNote)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                int h = 132;
                float cy = CodexUI.AllocCursorY(h, 10f);
                GameObject card = Ngui.Node("BattleStats", CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, CodexUI.CardBg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, 1, CodexUI.TealBright, 3);

                Ngui.Label(Ngui.Node("T", card.transform, new Vector3(-cw * 0.5f + 20f, 44f, 0f)),
                    CodexUI.UiFont, title, 20, CodexUI.Gold, 6, "Left", "Left", false, 0);
                if (!string.IsNullOrEmpty(badge))
                {
                    int bw = CodexUI.MakeEven(Mathf.Max(110, Mathf.RoundToInt(CodexUI.EstimateTextWidth(badge, 16)) + 26));
                    CodexUI.DrawPill(card.transform, cw * 0.5f - 20f - bw * 0.5f, 44f, bw, 28, badge,
                        CodexUI.ProgBg, CodexUI.Gold, CodexUI.Gold, 6);
                }

                // 7 个等宽属性盒水平均布
                int n = Math.Min(labels.Length, values.Length);
                int gap = 10;
                int cellW = CodexUI.MakeEven((cw - 40 - gap * (n - 1)) / Math.Max(1, n));
                float startX = -cw * 0.5f + 20f + cellW * 0.5f;
                for (int i = 0; i < n; i++)
                {
                    float cx = startX + i * (cellW + gap);
                    UiKit.RoundSolid(card.transform, "Stat_" + i, new Vector3(cx, -2f, 0f), cellW, 54, 8, new Color(0.018f, 0.056f, 0.074f, 0.92f), 4);
                    UiKit.RoundFrame(card.transform, "StatBd_" + i, new Vector3(cx, -2f, 0f), cellW, 54, 8, 1, CodexUI.CardBd, 5);
                    Ngui.Label(Ngui.Node("SL_" + i, card.transform, new Vector3(cx, 12f, 0f)),
                        CodexUI.UiFont, labels[i], 16, CodexUI.MistText, 6, "Center", "Center", false, 0);
                    Ngui.Label(Ngui.Node("SV_" + i, card.transform, new Vector3(cx, -13f, 0f)),
                        CodexUI.UiFont, values[i], 19, CodexUI.Ivory, 6, "Center", "Center", false, 0);
                }

                if (!string.IsNullOrEmpty(footNote))
                {
                    object fn = Ngui.Label(Ngui.Node("Foot", card.transform, new Vector3(-cw * 0.5f + 20f, -46f, 0f)),
                        CodexUI.UiFont, footNote, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    CodexUI.FitSingleLine(fn, cw - 40, 24);
                }

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        static void RenderNeigongEffectCard(string name, string icon, string effects, string tag, bool highlight)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                string[] effLines = string.IsNullOrEmpty(effects) ? new string[] { "无额外功体词条" } : effects.Split('；');
                int textW = cw - 114;
                int effTotalH = 0;
                for (int i = 0; i < effLines.Length; i++)
                {
                    string ln = effLines[i].Trim();
                    if (ln.Length == 0) continue;
                    effTotalH += CodexUI.EstimateWrappedLines("• " + ln, textW, 16) * 23 + 4;
                }
                int h = CodexUI.MakeEven(Math.Max(94, 52 + effTotalH + 14));
                float cy = CodexUI.AllocCursorY(h, 10f);
                GameObject card = Ngui.Node("NgCard_" + name, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                Color bg = highlight ? new Color(0.045f, 0.140f, 0.145f, 0.94f) : CodexUI.CardBg;
                Color bd = highlight ? CodexUI.DoneBd : CodexUI.CardBd;
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, highlight ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, bd, 4);

                CodexUI.DrawGameIcon(card.transform, -cw * 0.5f + 46f, 0f, 56, "neigong", icon, "功", bd, 5);

                float lx = -cw * 0.5f + 90f;
                float topY = h * 0.5f - 24f;
                Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, "功体 · " + name, 20, highlight ? CodexUI.DoneTx : CodexUI.Gold, 6, "Left", "Left", false, 0);

                int tw = CodexUI.MakeEven(Mathf.Max(108, Mathf.RoundToInt(CodexUI.EstimateTextWidth(tag, 16)) + 24));
                CodexUI.DrawPill(card.transform, cw * 0.5f - 20f - tw * 0.5f, topY, tw, 28, tag,
                    highlight ? CodexUI.DoneBg : CodexUI.LockBg, bd, highlight ? CodexUI.DoneTx : CodexUI.MistText, 6);

                float curEy = topY - 22f;
                for (int i = 0; i < effLines.Length; i++)
                {
                    string ln = effLines[i].Trim();
                    if (ln.Length == 0) continue;
                    string txt = "• " + ln;
                    object el = Ngui.Label(Ngui.Node("E_" + i, card.transform, new Vector3(lx, curEy, 0f)),
                        CodexUI.UiFont, txt, 16, CodexUI.Ivory, 5, "TopLeft", "Left", true, textW);
                    Ngui.Set(el, "mEncoding", false);
                    curEy -= CodexUI.EstimateWrappedLines(txt, textW, 16) * 23 + 4;
                }

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        public static void RenderRoutineMoveCard(string routineName, string wType, string icon, string movesPacked, string badge, bool highlight)
        {
            CodexUI.EnqueueRender(delegate
            {
                string[] moves = string.IsNullOrEmpty(movesPacked)
                    ? new string[0]
                    : movesPacked.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                int cw = CodexUI.WorkW - 56;
                int h = 66 + Math.Max(1, moves.Length) * 36;
                float cy = CodexUI.AllocCursorY(h, 10f);
                GameObject card = Ngui.Node("RtCard_" + routineName, CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));

                Color bg = highlight ? new Color(0.055f, 0.135f, 0.165f, 0.94f) : CodexUI.CardBg;
                Color bd = highlight ? CodexUI.Gold : CodexUI.CardBd;
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 11, bg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 11, highlight ? 2 : 1, bd, 3);
                UiKit.RoundSolid(card.transform, "Bar", new Vector3(-cw * 0.5f + 6f, 0f, 0f), 5, h - 18, 2, bd, 4);

                float lx = -cw * 0.5f + 24f;
                if (!string.IsNullOrEmpty(icon))
                {
                    CodexUI.DrawGameIcon(card.transform, -cw * 0.5f + 46f, h * 0.5f - 28f, 42, "routine", icon, "武", bd, 5);
                    lx = -cw * 0.5f + 80f;
                }

                float topY = h * 0.5f - 28f;
                object rn = Ngui.Label(Ngui.Node("Name", card.transform, new Vector3(lx, topY, 0f)),
                    CodexUI.UiFont, routineName, 20, CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(rn, "mEncoding", false);

                float nw = CodexUI.EstimateTextWidth(routineName, 20) + 14f;
                if (!string.IsNullOrEmpty(wType))
                {
                    int wtW = CodexUI.MakeEven(Mathf.Max(70, Mathf.RoundToInt(CodexUI.EstimateTextWidth(wType, 16)) + 20));
                    CodexUI.DrawPill(card.transform, lx + nw + wtW * 0.5f, topY, wtW, 26, wType,
                        CodexUI.LockBg, CodexUI.TealBright, CodexUI.MistText, 5);
                }

                if (!string.IsNullOrEmpty(badge))
                {
                    int bw = CodexUI.MakeEven(Mathf.Max(104, Mathf.RoundToInt(CodexUI.EstimateTextWidth(badge, 16)) + 24));
                    CodexUI.DrawPill(card.transform, cw * 0.5f - 20f - bw * 0.5f, topY, bw, 28, badge,
                        highlight ? CodexUI.DoneBg : CodexUI.LockBg, bd, highlight ? CodexUI.DoneTx : CodexUI.Ivory, 6);
                }

                // 每式招式明细条：式序 + 招式名 + 伤害 + 耗内/CD + 范围 + 状态效果（可点跳状态百科）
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

                    float ry = topY - 38f - i * 36f;
                    UiKit.RoundSolid(card.transform, "MvBg_" + i, new Vector3(0f, ry, 0f), cw - 36, 30, 6, new Color(0.016f, 0.050f, 0.068f, 0.88f), 4);
                    float mvTextX = -cw * 0.5f + 28f;
                    if (!string.IsNullOrEmpty(mIcon) && mIcon != "0" && CodexData.HasBattleSprite(mIcon))
                    {
                        CodexUI.DrawBattleSprite(card.transform, -cw * 0.5f + 36f, ry, 26, mIcon, "", bd, 5);
                        mvTextX = -cw * 0.5f + 56f;
                    }
                    string leftTxt = (i < ord.Length ? ord[i] : ("第" + (i + 1) + "式")) + " · " + mName;
                    object ml = Ngui.Label(Ngui.Node("MvN_" + i, card.transform, new Vector3(mvTextX, ry, 0f)),
                        CodexUI.UiFont, leftTxt, 16, CodexUI.Ivory, 6, "Left", "Left", false, 0);
                    Ngui.Set(ml, "mEncoding", false);
                    CodexUI.FitSingleLine(ml, 218, 24);

                    string statTxt = "伤害 " + mDmg + " | 耗内 " + mAp + " | CD " + mCd + " | " + mRng;
                    object sl = Ngui.Label(Ngui.Node("MvS_" + i, card.transform, new Vector3(-cw * 0.5f + 286f, ry, 0f)),
                        CodexUI.UiFont, statTxt, 16, CodexUI.MistText, 5, "Left", "Left", false, 0);
                    Ngui.Set(sl, "mEncoding", false);
                    CodexUI.FitSingleLine(sl, 480, 24);

                    string effShow = "效果：" + (string.IsNullOrEmpty(mEff) ? "纯伤直击" : mEff);
                    Color effCol = (string.IsNullOrEmpty(mEff) || mEff == "纯伤直击") ? CodexUI.MutedText : CodexUI.Gold;
                    object el = Ngui.Label(Ngui.Node("MvE_" + i, card.transform, new Vector3(cw * 0.5f - 28f, ry, 0f)),
                        CodexUI.UiFont, effShow, 16, effCol, 6, "Right", "Right", false, 0);
                    Ngui.Set(el, "mEncoding", false);
                    CodexUI.FitSingleLine(el, Math.Max(220, cw - 800), 24);
                }

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }

        static void RenderGiftStrip(GiftPrefInfo g, bool hasSave, SaveSnapshot s)
        {
            CodexUI.EnqueueRender(delegate
            {
                int cw = CodexUI.WorkW - 56;
                string line = "最爱高好感礼物：" + g.TopGifts + (string.IsNullOrEmpty(g.AvoidGifts) ? "" : ("   |   避雷：" + g.AvoidGifts));
                int lines = CodexUI.EstimateWrappedLines(line, cw - 40, 16);
                int h = CodexUI.MakeEven(Math.Max(80, 44 + lines * 23 + 14));
                float cy = CodexUI.AllocCursorY(h, 10f);
                GameObject card = Ngui.Node("GiftStrip", CodexUI.MainContentParent, new Vector3(-8f, cy, 0f));
                UiKit.RoundSolid(card.transform, "Bg", Vector3.zero, cw, h, 10, CodexUI.CardBg, 2);
                UiKit.RoundFrame(card.transform, "Bd", Vector3.zero, cw, h, 10, 1, CodexUI.Teal, 3);

                float topY = h * 0.5f - 22f;
                object gt = Ngui.Label(Ngui.Node("T", card.transform, new Vector3(-cw * 0.5f + 20f, topY, 0f)),
                    CodexUI.UiFont, "送礼偏好速查（" + g.Group + "）", 18, CodexUI.Gold, 6, "Left", "Left", false, 0);
                Ngui.Set(gt, "mEncoding", false);
                CodexUI.DrawActionLink(card.transform, cw * 0.5f - 20f, topY, "送礼全表 →", "codex://guide/gift/" + g.NpcId, 6);

                object dl = Ngui.Label(Ngui.Node("D", card.transform, new Vector3(-cw * 0.5f + 20f, topY - 22f, 0f)),
                    CodexUI.UiFont, line, 16, CodexUI.MistText, 5, "TopLeft", "Left", true, cw - 40);
                Ngui.Set(dl, "mEncoding", false);

                Ngui.Box(card, cw, h, CodexUI.Style.Trigger);
                CodexUI.WireMainScroll(card);
            });
        }
    }
}
