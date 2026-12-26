// CodexData.cs - 分片 .tsv 懒加载数据层 + Q 版头像加载 + 跨三模块统一全局搜索索引（纯 C# 3.0）。
//
// 性能策略：
//   1. 所有 15 份分片 .tsv 严格按需懒加载，未打开 F4 零磁盘 I/O、零内存占用；
//   2. 单分片解析 < 3ms，总内存占用 < 2.5 MB；
//   3. 全局搜索索引在首次执行搜索时懒构建，支持中文关键词、拼音首字母简拼与 ID 匹配，
//      一次性聚合 Part 1（攻略/情报）、Part 2（关键进度）、Part 3（收集一览）结果。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public sealed class SceneInfo
    {
        public string Id, Group, Name, Pinyin, Timing, MapCodes, Overview;
        public bool IsSpoiler;
        public List<SceneStep> Steps = new List<SceneStep>();
    }

    public sealed class SceneStep
    {
        public string SceneId, Title, Tag, FlagId, BoxId, Detail, LinkUri, SubScene;
        public int Index, Priority;
    }

    public sealed class RefGuideInfo
    {
        public string Id, Title, Pinyin;
        public string[] Paragraphs = new string[0];
    }

    public sealed class MartialArtInfo
    {
        public int Id, ExpTier;
        public string Name, Pinyin, Category, Weapon, SpecialAdd, Skills, Sources, LinkProgress, Icon;
    }

    public sealed class NeigongInfo
    {
        public int Id, ExpTier;
        public string Name, Pinyin, TrainGain, PerLevel, Desc, Sources, LinkProgress, Icon;
    }

    public sealed class EquipInfo
    {
        public int Id, BuyPrice, RecipeId;
        public bool IsBlank;
        public string Name, Pinyin, Slot, Category, Stats, Materials, Sources, LinkScene, Icon;
    }

    public sealed class TacticInfo
    {
        public int Id, Cost, PreludeId, UnlockId, SkillGroup, SkillIdx, SkillNeed, NpcNeed;
        public int[] NpcIds = new int[0];
        public string Name, Pinyin, Desc, SkillName, NpcText, ConflictFlag, UnlockText, Icon;
    }

    public sealed class TalentInfo
    {
        public int Id, UnlockType, UnlockValue;
        public bool IsDefault;
        public string GroupName, Name, Pinyin, UnlockText, Desc;
    }

    public sealed class ChestInfo
    {
        public string BoxId, MapCode, MapName, BoxType, Req, Rewards, Icon;
        public bool IsHighValue;
    }

    public sealed class TitleInfo
    {
        public int Id;
        public bool IsMaster;
        public string Name, Pinyin, Desc, Sources;
    }

    public sealed class WanderDeadlineInfo
    {
        public int Id, RoundStart, RoundEnd;
        public bool IsPerm;
        public string Location, Title, Pinyin, Window, Tags, PrimaryNpc, Summary, Conditions;
        public string[] ReqFlags = new string[0];
    }

    public sealed class StoreInfo
    {
        public int StoreId;
        public string Kind, Name, DateRange, ItemsSummary, Icon;
        public int[] Rounds = new int[0];
    }

    public sealed class GiftPrefInfo
    {
        public int NpcId;
        public string NpcName, Pinyin, Group, QHead, TopGifts, AvoidGifts, TopGiftIcon;
    }

    public sealed class CompanionInfo
    {
        public int CharId;
        public bool IsAnimal;
        public string Name, Pinyin, Category, Guide, Portrait;
    }

    public sealed class AchiInfo
    {
        public int Id, Type, Count;
        public string TypeName, Name, Pinyin, Explain, Image;
    }

    public sealed class KofuRankInfo
    {
        public int Rank, Score, NpcId;
        public string Name, Pinyin, QHead, Sect, Intro;
    }

    public sealed class TongjianWeaponInfo
    {
        public int ItemId;
        public bool PlayerUsable;
        public string Name, Pinyin, Icon, Slot, Category, Tier, Owner, Stats, Comment, Sources, LinkUri, CondEffects;
    }

    public sealed class TongjianRoutineInfo
    {
        public int Id, BookId;
        public bool PlayerUsable;
        public string Name, Pinyin, Icon, WeaponType, Scaling, MovesPacked, Sources, LinkUri, BookIntro;
    }

    public sealed class TongjianNeigongInfo
    {
        public int Id, ExpTier, BookId;
        public bool PlayerUsable;
        public string Name, Pinyin, Icon, TrainGain, Effects, Sources, LinkUri, BookIntro;
    }

    public sealed class AbilityBookInfo
    {
        public int Id, CatId, PropGroup, PropIdx, ItemId;
        public string CatName, Group, Name, Pinyin, Icon, Desc, LinkUri;
    }

    public sealed class TongjianSectInfo
    {
        public int SectId;
        public string Name, Pinyin, Camp, Region, Leader, Portrait, Comment, Notables, LinkUri;
    }

    public sealed class TongjianPersonInfo
    {
        public int NpcId, Rank;
        public string Name, Pinyin, Portrait, Title, Sect, Category, XuNote, Bio, LinkUri;
    }

    public sealed class PersonBattleInfo
    {
        public int NpcId, CharId, Hp, Sp, Def, Crit, Dodge, Counter, Move, NeigongId;
        public string RankTier, NeigongName, NeigongEffects, RoutinesPacked;
    }

    public sealed class ConditionInfo
    {
        public int Id;
        public string Name, Pinyin, Icon, Kind, Turns, Desc, Related;
    }

    public sealed class HeroQuizInfo
    {
        public int Id, GroupId, QIndex, CorrectIndex;
        public string Category, Topic, Pinyin, AnswerHint, Analysis, LinkUri;
        public string Question, CorrectAnswer;
        public string[] Options = new string[0];
        public bool LiveLoaded;
    }

    public sealed class HeroineEventDef
    {
        public int HeroineNpcId, Seq, RoundStart, RoundEnd;
        public bool IsOptional;
        public string StepId, Title, Mode, DoneFlags, FailFlags, ReqFlags, ReqStats, ConflictFlags, ConflictText;
    }

    public sealed class SearchHit
    {
        public int Module;       // 4=武林通鉴(第一部分), 0=攻略情报(第二部分), 1=关键进度(第三部分), 2=收集一览(第四部分)
        public string Badge;     // 如 "武林高手" / "神兵谱" / "武学招式" / "内功心法" / "门派志" / "人物志" / "状态效果"
        public string Title;
        public string Subtitle;
        public string Uri;
        public string LiveTag;   // 读档时动态附加状态（如 "已拥有" / "第12名" / "好感 80"）
        public int LiveState;    // 0=无, 1=已达成/已收集, 2=进行中, 3=锁死/未收集
        public int Score;
    }

    public static class CodexData
    {
        static List<SceneInfo> scenes;
        static Dictionary<string, SceneInfo> sceneById;
        static List<RefGuideInfo> refGuides;
        static List<MartialArtInfo> martialArts;
        static List<NeigongInfo> neigongs;
        static List<EquipInfo> equips;
        static List<TacticInfo> tactics;
        static List<TalentInfo> talents;
        static List<ChestInfo> chests;
        static List<TitleInfo> titles;
        static List<WanderDeadlineInfo> wanders;
        static List<StoreInfo> stores;
        static List<GiftPrefInfo> gifts;
        static Dictionary<int, GiftPrefInfo> giftByNpc;
        static List<CompanionInfo> companions;
        static List<AchiInfo> achievements;
        static List<KofuRankInfo> kofuRanks;
        static List<TongjianWeaponInfo> tjWeapons;
        static List<TongjianRoutineInfo> tjRoutines;
        static Dictionary<int, TongjianRoutineInfo> tjRoutineById;
        static List<TongjianNeigongInfo> tjNeigongs;
        static Dictionary<int, TongjianNeigongInfo> tjNeigongById;
        static List<TongjianSectInfo> tjSects;
        static List<TongjianPersonInfo> tjPersons;
        static Dictionary<int, TongjianPersonInfo> tjPersonById;
        static Dictionary<int, PersonBattleInfo> personBattleByNpc;
        static List<ConditionInfo> conditions;
        static List<AbilityBookInfo> abilityBooks;
        static Dictionary<int, AbilityBookInfo> abilityBookById;
        static List<HeroQuizInfo> heroQuiz;
        static bool heroQuizLiveBound;
        static List<HeroineEventDef> heroineEvents;
        static Dictionary<int, List<HeroineEventDef>> heroineEventsByNpc;

        // 写实立绘 & 原生游戏图标缓存（BigHead / MapHead / Item / Neigong / AbilityBook / BattleUIAtlas）
        static readonly Dictionary<string, Texture2D> portraitCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, bool> portraitHalfFlag =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> portraitMiss =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Texture2D> iconCache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> iconMiss =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static FieldInfo bigHeadBundleField, mapHeadBundleField, itemBundleField, neigongBundleField, abilityBookBundleField, achievementBundleField;
        static MethodInfo bundleLoadMethod;
        static MethodInfo bundleContainsMethod;
        static bool bundleResolved;
        static object battleAtlasCache;
        static bool battleAtlasResolved;

        static string DataDir
        {
            get { return Path.Combine(Mod.Root, "data"); }
        }

        // ---------------------------------------------------------------- TSV 底层读取

        static List<string[]> ReadTsv(string file)
        {
            List<string[]> rows = new List<string[]>();
            try
            {
                string full = Path.Combine(DataDir, file);
                if (!File.Exists(full))
                {
                    Log.Line("codex data missing: " + full);
                    return rows;
                }
                string[] lines = File.ReadAllLines(full, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    if (string.IsNullOrEmpty(raw)) continue;
                    if (i == 0 && raw[0] == '\uFEFF') raw = raw.Substring(1);
                    if (raw.Length == 0 || raw[0] == '#') continue;
                    rows.Add(raw.Split('\t'));
                }
            }
            catch (Exception ex)
            {
                Log.Line("ReadTsv(" + file + ") failed: " + ex.Message);
            }
            return rows;
        }

        static string Col(string[] r, int idx)
        {
            return (r != null && idx >= 0 && idx < r.Length && r[idx] != null) ? r[idx].Trim() : "";
        }

        static int ColInt(string[] r, int idx, int def)
        {
            int v;
            return int.TryParse(Col(r, idx), out v) ? v : def;
        }

        static int[] ParseIntCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return new int[0];
            string[] parts = s.Split(',');
            List<int> list = new List<int>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                int v;
                if (int.TryParse(parts[i].Trim(), out v)) list.Add(v);
            }
            return list.ToArray();
        }

        static string[] ParseStrCsv(string s)
        {
            if (string.IsNullOrEmpty(s)) return new string[0];
            string[] parts = s.Split(',');
            List<string> list = new List<string>(parts.Length);
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list.ToArray();
        }

        // ---------------------------------------------------------------- 分片懒加载访问器

        public static List<SceneInfo> Scenes()
        {
            if (scenes != null) return scenes;
            scenes = new List<SceneInfo>();
            sceneById = new Dictionary<string, SceneInfo>(StringComparer.OrdinalIgnoreCase);
            List<string[]> rows = ReadTsv("scenes.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                SceneInfo s = new SceneInfo();
                s.Id = Col(r, 0);
                s.Group = Col(r, 1);
                s.Name = Col(r, 2);
                s.Pinyin = Col(r, 3);
                s.Timing = Col(r, 4);
                s.MapCodes = Col(r, 5);
                s.IsSpoiler = ColInt(r, 6, 0) != 0;
                s.Overview = Col(r, 7);
                scenes.Add(s);
                sceneById[s.Id] = s;
            }
            List<string[]> sRows = ReadTsv("scene_steps.tsv");
            for (int i = 0; i < sRows.Count; i++)
            {
                string[] r = sRows[i];
                SceneStep st = new SceneStep();
                st.SceneId = Col(r, 0);
                st.Index = ColInt(r, 1, i + 1);
                st.Title = Col(r, 2);
                st.Tag = Col(r, 3);
                st.FlagId = Col(r, 4);
                st.BoxId = Col(r, 5);
                st.Detail = Col(r, 6);
                st.LinkUri = Col(r, 7);
                st.Priority = ColInt(r, 8, 1);
                st.SubScene = Col(r, 9);
                SceneInfo owner;
                if (sceneById.TryGetValue(st.SceneId, out owner)) owner.Steps.Add(st);
            }
            return scenes;
        }

        public static SceneInfo FindScene(string id)
        {
            Scenes();
            if (string.IsNullOrEmpty(id) || sceneById == null) return null;
            if (string.Equals(id, "end_court", StringComparison.OrdinalIgnoreCase))
                id = "end_dongchang";
            SceneInfo s;
            return sceneById.TryGetValue(id, out s) ? s : null;
        }

        public static List<RefGuideInfo> RefGuides()
        {
            if (refGuides != null) return refGuides;
            refGuides = new List<RefGuideInfo>();
            List<string[]> rows = ReadTsv("guides_ref.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                RefGuideInfo g = new RefGuideInfo();
                g.Id = Col(r, 0);
                g.Title = Col(r, 1);
                g.Pinyin = Col(r, 2);
                string body = Col(r, 3);
                g.Paragraphs = string.IsNullOrEmpty(body) ? new string[0]
                    : body.Split(new string[] { "||" }, StringSplitOptions.RemoveEmptyEntries);
                refGuides.Add(g);
            }
            return refGuides;
        }

        public static List<MartialArtInfo> MartialArts()
        {
            if (martialArts != null) return martialArts;
            martialArts = new List<MartialArtInfo>();
            List<string[]> rows = ReadTsv("martial_arts.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                MartialArtInfo m = new MartialArtInfo();
                m.Id = ColInt(r, 0, 0);
                m.Name = Col(r, 1);
                m.Pinyin = Col(r, 2);
                m.Category = Col(r, 3);
                m.Weapon = Col(r, 4);
                m.SpecialAdd = Col(r, 5);
                m.ExpTier = ColInt(r, 6, 1);
                m.Skills = Col(r, 7);
                m.Sources = Col(r, 8);
                m.LinkProgress = Col(r, 9);
                m.Icon = Col(r, 10);
                martialArts.Add(m);
            }
            return martialArts;
        }

        public static List<NeigongInfo> Neigongs()
        {
            if (neigongs != null) return neigongs;
            neigongs = new List<NeigongInfo>();
            List<string[]> rows = ReadTsv("neigong.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                NeigongInfo n = new NeigongInfo();
                n.Id = ColInt(r, 0, 0);
                n.Name = Col(r, 1);
                n.Pinyin = Col(r, 2);
                n.ExpTier = ColInt(r, 3, 1);
                n.TrainGain = Col(r, 4);
                n.PerLevel = Col(r, 5);
                n.Desc = Col(r, 6);
                n.Sources = Col(r, 7);
                n.LinkProgress = Col(r, 8);
                n.Icon = Col(r, 9);
                neigongs.Add(n);
            }
            return neigongs;
        }

        public static List<EquipInfo> Equips()
        {
            if (equips != null) return equips;
            equips = new List<EquipInfo>();
            List<string[]> rows = ReadTsv("equipment.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                EquipInfo e = new EquipInfo();
                e.Id = ColInt(r, 0, 0);
                e.Name = Col(r, 1);
                e.Pinyin = Col(r, 2);
                e.Slot = Col(r, 3);
                e.Category = Col(r, 4);
                e.BuyPrice = ColInt(r, 5, 0);
                e.Stats = Col(r, 6);
                e.RecipeId = ColInt(r, 7, 0);
                e.Materials = Col(r, 8);
                e.IsBlank = ColInt(r, 9, 0) != 0;
                e.Sources = Col(r, 10);
                e.LinkScene = Col(r, 11);
                e.Icon = Col(r, 12);
                equips.Add(e);
            }
            return equips;
        }

        public static List<TacticInfo> Tactics()
        {
            if (tactics != null) return tactics;
            tactics = new List<TacticInfo>();
            List<string[]> rows = ReadTsv("tactics.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TacticInfo t = new TacticInfo();
                t.Id = ColInt(r, 0, 0);
                t.Name = Col(r, 1);
                t.Pinyin = Col(r, 2);
                t.Cost = ColInt(r, 3, 0);
                t.Desc = Col(r, 4);
                t.PreludeId = ColInt(r, 5, 0);
                t.UnlockId = ColInt(r, 6, 0);
                t.SkillGroup = ColInt(r, 7, -1);
                t.SkillIdx = ColInt(r, 8, -1);
                t.SkillNeed = ColInt(r, 9, 100);
                t.SkillName = Col(r, 10);
                t.NpcIds = ParseIntCsv(Col(r, 11));
                t.NpcNeed = ColInt(r, 12, 60);
                t.NpcText = Col(r, 13);
                t.ConflictFlag = Col(r, 14);
                t.UnlockText = Col(r, 15);
                t.Icon = Col(r, 16);
                tactics.Add(t);
            }
            return tactics;
        }

        public static List<TalentInfo> Talents()
        {
            if (talents != null) return talents;
            talents = new List<TalentInfo>();
            List<string[]> rows = ReadTsv("talents.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TalentInfo t = new TalentInfo();
                t.Id = ColInt(r, 0, 0);
                t.GroupName = Col(r, 1);
                t.Name = Col(r, 2);
                t.Pinyin = Col(r, 3);
                t.IsDefault = ColInt(r, 4, 0) != 0;
                t.UnlockType = ColInt(r, 5, 0);
                t.UnlockValue = ColInt(r, 6, 0);
                t.UnlockText = Col(r, 7);
                t.Desc = Col(r, 8);
                talents.Add(t);
            }
            return talents;
        }

        public static List<ChestInfo> Chests()
        {
            if (chests != null) return chests;
            chests = new List<ChestInfo>();
            List<string[]> rows = ReadTsv("chests.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                ChestInfo c = new ChestInfo();
                c.BoxId = Col(r, 0);
                c.MapCode = Col(r, 1);
                c.MapName = Col(r, 2);
                c.BoxType = Col(r, 3);
                c.Req = Col(r, 4);
                c.Rewards = Col(r, 5);
                c.IsHighValue = ColInt(r, 6, 0) != 0;
                c.Icon = Col(r, 7);
                chests.Add(c);
            }
            return chests;
        }

        public static List<TitleInfo> Titles()
        {
            if (titles != null) return titles;
            titles = new List<TitleInfo>();
            List<string[]> rows = ReadTsv("titles.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TitleInfo t = new TitleInfo();
                t.Id = ColInt(r, 0, 0);
                t.Name = Col(r, 1);
                t.Pinyin = Col(r, 2);
                t.IsMaster = ColInt(r, 3, 0) != 0;
                t.Desc = Col(r, 4);
                t.Sources = Col(r, 5);
                titles.Add(t);
            }
            return titles;
        }

        public static List<WanderDeadlineInfo> Wanders()
        {
            if (wanders != null) return wanders;
            wanders = new List<WanderDeadlineInfo>();
            List<string[]> rows = ReadTsv("wander_deadlines.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                WanderDeadlineInfo w = new WanderDeadlineInfo();
                w.Id = ColInt(r, 0, 0);
                w.Location = Col(r, 1);
                w.Title = Col(r, 2);
                w.Pinyin = Col(r, 3);
                w.RoundStart = ColInt(r, 4, 1);
                w.RoundEnd = ColInt(r, 5, 180);
                w.IsPerm = ColInt(r, 6, 0) != 0;
                w.Window = Col(r, 7);
                w.Tags = Col(r, 8);
                w.PrimaryNpc = Col(r, 9);
                w.Summary = Col(r, 10);
                w.Conditions = Col(r, 11);
                w.ReqFlags = ParseStrCsv(Col(r, 12));
                wanders.Add(w);
            }
            return wanders;
        }

        public static List<StoreInfo> Stores()
        {
            if (stores != null) return stores;
            stores = new List<StoreInfo>();
            List<string[]> rows = ReadTsv("stores.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                StoreInfo s = new StoreInfo();
                s.StoreId = ColInt(r, 0, 0);
                s.Kind = Col(r, 1);
                s.Name = Col(r, 2);
                s.Rounds = ParseIntCsv(Col(r, 3));
                s.DateRange = Col(r, 4);
                s.ItemsSummary = Col(r, 5);
                s.Icon = Col(r, 6);
                stores.Add(s);
            }
            return stores;
        }

        public static List<GiftPrefInfo> Gifts()
        {
            if (gifts != null) return gifts;
            gifts = new List<GiftPrefInfo>();
            giftByNpc = new Dictionary<int, GiftPrefInfo>();
            List<string[]> rows = ReadTsv("gifts_top.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                GiftPrefInfo g = new GiftPrefInfo();
                g.NpcId = ColInt(r, 0, 0);
                g.NpcName = Col(r, 1);
                g.Pinyin = Col(r, 2);
                g.Group = Col(r, 3);
                g.QHead = Col(r, 4);
                g.TopGifts = Col(r, 5);
                g.AvoidGifts = Col(r, 6);
                g.TopGiftIcon = Col(r, 7);
                gifts.Add(g);
                giftByNpc[g.NpcId] = g;
            }
            return gifts;
        }

        public static GiftPrefInfo FindGift(int npcId)
        {
            Gifts();
            GiftPrefInfo g;
            return (giftByNpc != null && giftByNpc.TryGetValue(npcId, out g)) ? g : null;
        }

        public static List<CompanionInfo> Companions()
        {
            if (companions != null) return companions;
            companions = new List<CompanionInfo>();
            List<string[]> rows = ReadTsv("companions.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                CompanionInfo c = new CompanionInfo();
                c.CharId = ColInt(r, 0, 0);
                c.Name = Col(r, 1);
                c.Pinyin = Col(r, 2);
                c.IsAnimal = ColInt(r, 3, 0) != 0;
                c.Category = Col(r, 4);
                c.Guide = Col(r, 5);
                c.Portrait = Col(r, 6);
                companions.Add(c);
            }
            return companions;
        }

        public static List<AchiInfo> Achievements()
        {
            if (achievements != null) return achievements;
            achievements = new List<AchiInfo>();
            List<string[]> rows = ReadTsv("achievements.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                AchiInfo a = new AchiInfo();
                a.Id = ColInt(r, 0, 0);
                a.Type = ColInt(r, 1, 0);
                a.TypeName = Col(r, 2);
                a.Name = Col(r, 3);
                a.Pinyin = Col(r, 4);
                a.Explain = Col(r, 5);
                a.Count = ColInt(r, 6, 1);
                a.Image = Col(r, 7);
                achievements.Add(a);
            }
            return achievements;
        }

        public static List<KofuRankInfo> KofuRanks()
        {
            if (kofuRanks != null) return kofuRanks;
            kofuRanks = new List<KofuRankInfo>();
            List<string[]> rows = ReadTsv("kofu_rank.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                KofuRankInfo k = new KofuRankInfo();
                k.Rank = ColInt(r, 0, i + 1);
                k.Score = ColInt(r, 1, 0);
                k.Name = Col(r, 2);
                k.Pinyin = Col(r, 3);
                k.NpcId = ColInt(r, 4, 0);
                k.QHead = Col(r, 5);
                k.Sect = Col(r, 6);
                k.Intro = Col(r, 7);
                kofuRanks.Add(k);
            }
            return kofuRanks;
        }

        public static List<TongjianWeaponInfo> TongjianWeapons()
        {
            if (tjWeapons != null) return tjWeapons;
            tjWeapons = new List<TongjianWeaponInfo>();
            List<string[]> rows = ReadTsv("tongjian_weapons.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TongjianWeaponInfo w = new TongjianWeaponInfo();
                w.ItemId = ColInt(r, 0, 0);
                w.Name = Col(r, 1);
                w.Pinyin = Col(r, 2);
                w.Icon = Col(r, 3);
                w.Slot = Col(r, 4);
                w.Category = Col(r, 5);
                w.Tier = Col(r, 6);
                w.PlayerUsable = ColInt(r, 7, 1) != 0;
                w.Owner = Col(r, 8);
                w.Stats = Col(r, 9);
                w.Comment = Col(r, 10);
                w.Sources = Col(r, 11);
                w.LinkUri = Col(r, 12);
                w.CondEffects = Col(r, 13);
                tjWeapons.Add(w);
            }
            return tjWeapons;
        }

        public static List<TongjianRoutineInfo> TongjianRoutines()
        {
            if (tjRoutines != null) return tjRoutines;
            tjRoutines = new List<TongjianRoutineInfo>();
            tjRoutineById = new Dictionary<int, TongjianRoutineInfo>();
            List<string[]> rows = ReadTsv("tongjian_routines.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TongjianRoutineInfo m = new TongjianRoutineInfo();
                m.Id = ColInt(r, 0, 0);
                m.Name = Col(r, 1);
                m.Pinyin = Col(r, 2);
                m.Icon = Col(r, 3);
                m.WeaponType = Col(r, 4);
                m.PlayerUsable = ColInt(r, 5, 0) != 0;
                m.Scaling = Col(r, 6);
                m.MovesPacked = Col(r, 7);
                m.Sources = Col(r, 8);
                m.LinkUri = Col(r, 9);
                m.BookIntro = Col(r, 10);
                m.BookId = ColInt(r, 11, 0);
                tjRoutines.Add(m);
                if (m.Id > 0) tjRoutineById[m.Id] = m;
            }
            return tjRoutines;
        }

        public static TongjianRoutineInfo FindTongjianRoutine(int id)
        {
            TongjianRoutines();
            TongjianRoutineInfo m;
            return (tjRoutineById != null && tjRoutineById.TryGetValue(id, out m)) ? m : null;
        }

        public static List<TongjianNeigongInfo> TongjianNeigongs()
        {
            if (tjNeigongs != null) return tjNeigongs;
            tjNeigongs = new List<TongjianNeigongInfo>();
            tjNeigongById = new Dictionary<int, TongjianNeigongInfo>();
            List<string[]> rows = ReadTsv("tongjian_neigongs.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TongjianNeigongInfo n = new TongjianNeigongInfo();
                n.Id = ColInt(r, 0, 0);
                n.Name = Col(r, 1);
                n.Pinyin = Col(r, 2);
                n.Icon = Col(r, 3);
                n.PlayerUsable = ColInt(r, 4, 0) != 0;
                n.ExpTier = ColInt(r, 5, 1);
                n.TrainGain = Col(r, 6);
                n.Effects = Col(r, 7);
                n.Sources = Col(r, 8);
                n.LinkUri = Col(r, 9);
                n.BookIntro = Col(r, 10);
                n.BookId = ColInt(r, 11, 0);
                tjNeigongs.Add(n);
                if (n.Id > 0) tjNeigongById[n.Id] = n;
            }
            return tjNeigongs;
        }

        public static TongjianNeigongInfo FindTongjianNeigong(int id)
        {
            TongjianNeigongs();
            TongjianNeigongInfo n;
            return (tjNeigongById != null && tjNeigongById.TryGetValue(id, out n)) ? n : null;
        }

        public static List<TongjianSectInfo> TongjianSects()
        {
            if (tjSects != null) return tjSects;
            tjSects = new List<TongjianSectInfo>();
            List<string[]> rows = ReadTsv("tongjian_sects.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TongjianSectInfo s = new TongjianSectInfo();
                s.SectId = ColInt(r, 0, 0);
                s.Name = Col(r, 1);
                s.Pinyin = Col(r, 2);
                s.Camp = Col(r, 3);
                s.Region = Col(r, 4);
                s.Leader = Col(r, 5);
                s.Portrait = Col(r, 6);
                s.Comment = Col(r, 7);
                s.Notables = Col(r, 8);
                s.LinkUri = Col(r, 9);
                tjSects.Add(s);
            }
            return tjSects;
        }

        public static List<TongjianPersonInfo> TongjianPersons()
        {
            if (tjPersons != null) return tjPersons;
            tjPersons = new List<TongjianPersonInfo>();
            tjPersonById = new Dictionary<int, TongjianPersonInfo>();
            List<string[]> rows = ReadTsv("tongjian_persons.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                TongjianPersonInfo p = new TongjianPersonInfo();
                p.NpcId = ColInt(r, 0, 0);
                p.Name = Col(r, 1);
                p.Pinyin = Col(r, 2);
                p.Portrait = Col(r, 3);
                p.Title = Col(r, 4);
                p.Sect = Col(r, 5);
                p.Rank = ColInt(r, 6, 0);
                p.Category = Col(r, 7);
                p.XuNote = Col(r, 8);
                p.Bio = Col(r, 9);
                p.LinkUri = Col(r, 10);
                tjPersons.Add(p);
                if (p.NpcId > 0) tjPersonById[p.NpcId] = p;
            }
            return tjPersons;
        }

        public static TongjianPersonInfo FindPerson(string idOrName)
        {
            if (string.IsNullOrEmpty(idOrName)) return null;
            List<TongjianPersonInfo> list = TongjianPersons();
            int id;
            if (int.TryParse(idOrName, out id) && tjPersonById != null)
            {
                TongjianPersonInfo byId;
                if (tjPersonById.TryGetValue(id, out byId)) return byId;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Name, idOrName, StringComparison.OrdinalIgnoreCase)) return list[i];
            }
            return null;
        }

        public static PersonBattleInfo FindPersonBattle(int npcId)
        {
            if (personBattleByNpc == null)
            {
                personBattleByNpc = new Dictionary<int, PersonBattleInfo>();
                List<string[]> rows = ReadTsv("person_battle.tsv");
                for (int i = 0; i < rows.Count; i++)
                {
                    string[] r = rows[i];
                    PersonBattleInfo b = new PersonBattleInfo();
                    b.NpcId = ColInt(r, 0, 0);
                    b.CharId = ColInt(r, 1, 0);
                    b.RankTier = Col(r, 2);
                    b.Hp = ColInt(r, 3, 0);
                    b.Sp = ColInt(r, 4, 0);
                    b.Def = ColInt(r, 5, 0);
                    b.Crit = ColInt(r, 6, 0);
                    b.Dodge = ColInt(r, 7, 0);
                    b.Counter = ColInt(r, 8, 0);
                    b.Move = ColInt(r, 9, 2);
                    b.NeigongId = ColInt(r, 10, 0);
                    b.NeigongName = Col(r, 11);
                    b.NeigongEffects = Col(r, 12);
                    b.RoutinesPacked = Col(r, 13);
                    if (b.NpcId > 0) personBattleByNpc[b.NpcId] = b;
                }
            }
            PersonBattleInfo res;
            return personBattleByNpc.TryGetValue(npcId, out res) ? res : null;
        }

        public static List<ConditionInfo> Conditions()
        {
            if (conditions != null) return conditions;
            conditions = new List<ConditionInfo>();
            List<string[]> rows = ReadTsv("conditions.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                ConditionInfo c = new ConditionInfo();
                c.Id = ColInt(r, 0, 0);
                c.Name = Col(r, 1);
                c.Pinyin = Col(r, 2);
                c.Icon = Col(r, 3);
                c.Kind = Col(r, 4);
                c.Turns = Col(r, 5);
                c.Desc = Col(r, 6);
                c.Related = Col(r, 7);
                conditions.Add(c);
            }
            return conditions;
        }

        public static List<AbilityBookInfo> AbilityBooks()
        {
            if (abilityBooks != null) return abilityBooks;
            abilityBooks = new List<AbilityBookInfo>();
            abilityBookById = new Dictionary<int, AbilityBookInfo>();
            List<string[]> rows = ReadTsv("ability_books.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                AbilityBookInfo b = new AbilityBookInfo();
                b.Id = ColInt(r, 0, 0);
                b.CatId = ColInt(r, 1, 0);
                b.CatName = Col(r, 2);
                b.Group = Col(r, 3);
                b.Name = Col(r, 4);
                b.Pinyin = Col(r, 5);
                b.Icon = Col(r, 6);
                b.PropGroup = ColInt(r, 7, -1);
                b.PropIdx = ColInt(r, 8, -1);
                b.ItemId = ColInt(r, 9, 0);
                b.Desc = Col(r, 10).Replace("\\n", "\n");
                b.LinkUri = Col(r, 11);
                abilityBooks.Add(b);
                if (b.Id > 0) abilityBookById[b.Id] = b;
            }
            return abilityBooks;
        }

        public static AbilityBookInfo FindAbilityBook(int id)
        {
            AbilityBooks();
            AbilityBookInfo b;
            return (abilityBookById != null && abilityBookById.TryGetValue(id, out b)) ? b : null;
        }

        public static List<HeroQuizInfo> HeroQuiz()
        {
            if (heroQuiz == null)
            {
                heroQuiz = new List<HeroQuizInfo>();
                List<string[]> rows = ReadTsv("hero_quiz.tsv");
                for (int i = 0; i < rows.Count; i++)
                {
                    string[] r = rows[i];
                    HeroQuizInfo q = new HeroQuizInfo();
                    q.Id = ColInt(r, 0, i + 1);
                    q.GroupId = ColInt(r, 1, 1200002);
                    q.QIndex = ColInt(r, 2, i);
                    q.Category = Col(r, 3);
                    q.Topic = Col(r, 4);
                    q.Pinyin = Col(r, 5);
                    q.AnswerHint = Col(r, 6);
                    q.Analysis = Col(r, 7);
                    q.LinkUri = Col(r, 8);
                    q.CorrectIndex = -1;
                    q.Question = "";
                    q.CorrectAnswer = q.AnswerHint;
                    heroQuiz.Add(q);
                }
            }
            if (!heroQuizLiveBound && heroQuiz.Count > 0)
            {
                heroQuizLiveBound = TryBindLiveHeroQuiz(heroQuiz);
            }
            return heroQuiz;
        }

        public static HeroQuizInfo FindHeroQuiz(int id)
        {
            List<HeroQuizInfo> list = HeroQuiz();
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id == id) return list[i];
            return null;
        }

        public static List<HeroineEventDef> HeroineEvents()
        {
            if (heroineEvents != null) return heroineEvents;
            heroineEvents = new List<HeroineEventDef>();
            heroineEventsByNpc = new Dictionary<int, List<HeroineEventDef>>();
            List<string[]> rows = ReadTsv("heroine_events.tsv");
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                HeroineEventDef e = new HeroineEventDef();
                e.HeroineNpcId = ColInt(r, 0, 0);
                e.Seq = ColInt(r, 1, i + 1);
                e.StepId = Col(r, 2);
                e.Title = Col(r, 3);
                e.Mode = Col(r, 4);
                e.RoundStart = ColInt(r, 5, 1);
                e.RoundEnd = ColInt(r, 6, 180);
                e.DoneFlags = Col(r, 7);
                e.FailFlags = Col(r, 8);
                e.ReqFlags = Col(r, 9);
                e.ReqStats = Col(r, 10);
                e.ConflictFlags = Col(r, 11);
                e.ConflictText = Col(r, 12);
                e.IsOptional = ColInt(r, 13, 0) != 0;
                heroineEvents.Add(e);
                List<HeroineEventDef> sub;
                if (!heroineEventsByNpc.TryGetValue(e.HeroineNpcId, out sub))
                {
                    sub = new List<HeroineEventDef>();
                    heroineEventsByNpc[e.HeroineNpcId] = sub;
                }
                sub.Add(e);
            }
            return heroineEvents;
        }

        public static List<HeroineEventDef> HeroineEventsFor(int npcId)
        {
            HeroineEvents();
            List<HeroineEventDef> sub;
            return (heroineEventsByNpc != null && heroineEventsByNpc.TryGetValue(npcId, out sub))
                ? sub : new List<HeroineEventDef>();
        }

        static string CleanQuizRuntimeText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = s.Replace("\r", "").Replace("\n", "").Trim();
            // 去除可能存在的 NGUI 颜色前缀
            while (t.Length >= 8 && t[0] == '[' && t[7] == ']') t = t.Substring(8);
            if (t.EndsWith("[-]", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 3);
            return t.Trim();
        }

        static object ReadMemberObj(object obj, string name)
        {
            if (obj == null) return null;
            const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            Type t = obj.GetType();
            FieldInfo f = t.GetField(name, BF);
            if (f != null) return f.GetValue(obj);
            PropertyInfo p = t.GetProperty(name, BF);
            if (p != null) return p.GetValue(obj, null);
            return null;
        }

        static bool TryBindLiveHeroQuiz(List<HeroQuizInfo> list)
        {
            const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            try
            {
                // 1. 优先直读内存中 QuestionDataManager 单例（与游戏运行时 100% 同源，自动兼容数据 Mod）
                Type mgrT = Util.Find("QuestionDataManager");
                object mgr = null;
                if (mgrT != null)
                {
                    FieldInfo fi = mgrT.GetField("m_Instance", BF) ?? mgrT.GetField("instance", BF);
                    if (fi != null) mgr = fi.GetValue(null);
                    if (mgr == null)
                    {
                        PropertyInfo pi = mgrT.GetProperty("Instance", BF) ?? mgrT.GetProperty("m_Instance", BF);
                        if (pi != null) mgr = pi.GetValue(null, null);
                    }
                    if (mgr == null) mgr = Util.GetSingleton(mgrT);
                    if (mgr == null)
                    {
                        Type gt = Util.Find("Game");
                        PropertyInfo gp = gt != null ? gt.GetProperty("QuestionData", BF) : null;
                        if (gp != null) mgr = gp.GetValue(null, null);
                    }
                }

                if (mgr != null)
                {
                    IList groups = ReadMemberObj(mgr, "m_QuestionGroupNodeeList") as IList;
                    if (groups == null) groups = ReadMemberObj(mgr, "m_QuestionGroupNodeList") as IList;
                    if (groups != null)
                    {
                        for (int gi = 0; gi < groups.Count; gi++)
                        {
                            object grp = groups[gi];
                            if (grp == null) continue;
                            object gidObj = ReadMemberObj(grp, "m_iQuestionGroupID");
                            int gid = gidObj is int ? (int)gidObj : 0;
                            if (gid != 1200002) continue;
                            IList qNodes = ReadMemberObj(grp, "m_QuestionNodeList") as IList;
                            if (qNodes == null || qNodes.Count == 0) continue;

                            int bound = 0;
                            for (int i = 0; i < list.Count; i++)
                            {
                                HeroQuizInfo hq = list[i];
                                if (hq.QIndex < 0 || hq.QIndex >= qNodes.Count) continue;
                                object qn = qNodes[hq.QIndex];
                                if (qn == null) continue;
                                string msg = CleanQuizRuntimeText(ReadMemberObj(qn, "m_strQuestionMsg") as string);
                                IList btns = ReadMemberObj(qn, "m_QuestionBtnList") as IList;
                                if (string.IsNullOrEmpty(msg) || btns == null || btns.Count == 0) continue;

                                string[] opts = new string[btns.Count];
                                int corIdx = -1;
                                string corTxt = "";
                                for (int bi = 0; bi < btns.Count; bi++)
                                {
                                    object bn = btns[bi];
                                    string optTxt = CleanQuizRuntimeText(bn != null ? (ReadMemberObj(bn, "m_strBtnName") as string) : "");
                                    opts[bi] = optTxt;
                                    object ansType = bn != null ? ReadMemberObj(bn, "m_iAnswerType") : null;
                                    if (ansType is int && (int)ansType == 1 && corIdx < 0)
                                    {
                                        corIdx = bi;
                                        corTxt = optTxt;
                                    }
                                }
                                hq.Question = msg;
                                hq.Options = opts;
                                hq.CorrectIndex = corIdx;
                                if (!string.IsNullOrEmpty(corTxt)) hq.CorrectAnswer = corTxt;
                                hq.LiveLoaded = true;
                                bound++;
                            }
                            if (bound > 0)
                            {
                                Log.Line("hero_quiz bound via QuestionDataManager: " + bound + "/" + list.Count);
                                return true;
                            }
                        }
                    }
                }

                // 2. 兜底：若管理器尚未初始化但 Game.ExtractTextFile 可调用，直接读 QuestionData 文本
                Type gameT = Util.Find("Game");
                if (gameT != null)
                {
                    MethodInfo em = null;
                    MethodInfo[] ms = gameT.GetMethods(BF);
                    for (int i = 0; i < ms.Length; i++)
                    {
                        if (ms[i].Name == "ExtractTextFile" && ms[i].GetParameters().Length == 1)
                        {
                            em = ms[i];
                            break;
                        }
                    }
                    FieldInfo gInstF = gameT.GetField("m_Instance", BF) ?? gameT.GetField("instance", BF);
                    object gInst = gInstF != null ? gInstF.GetValue(null) : null;
                    if (em != null && (em.IsStatic || gInst != null))
                    {
                        object res = em.Invoke(em.IsStatic ? null : gInst, new object[] { "QuestionData" });
                        string[] lines = res as string[];
                        if (lines == null && res is string)
                            lines = ((string)res).Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        if (lines != null && lines.Length > 0)
                        {
                            List<string[]> qRows = new List<string[]>();
                            for (int li = 0; li < lines.Length; li++)
                            {
                                string ln = lines[li];
                                if (string.IsNullOrEmpty(ln) || ln[0] == '#') continue;
                                if (!ln.StartsWith("1200002\t", StringComparison.Ordinal)) continue;
                                qRows.Add(ln.Split('\t'));
                            }
                            int bound = 0;
                            for (int i = 0; i < list.Count; i++)
                            {
                                HeroQuizInfo hq = list[i];
                                if (hq.QIndex < 0 || hq.QIndex >= qRows.Count) continue;
                                string[] cols = qRows[hq.QIndex];
                                if (cols.Length < 4) continue;
                                string msg = CleanQuizRuntimeText(cols[1]);
                                int optCount = (cols.Length - 2) / 2;
                                string[] opts = new string[optCount];
                                int corIdx = -1;
                                string corTxt = "";
                                for (int oi = 0; oi < optCount; oi++)
                                {
                                    string ot = CleanQuizRuntimeText(cols[2 + oi * 2]);
                                    opts[oi] = ot;
                                    int at;
                                    if (int.TryParse(cols[3 + oi * 2].Trim(), out at) && at == 1 && corIdx < 0)
                                    {
                                        corIdx = oi;
                                        corTxt = ot;
                                    }
                                }
                                hq.Question = msg;
                                hq.Options = opts;
                                hq.CorrectIndex = corIdx;
                                if (!string.IsNullOrEmpty(corTxt)) hq.CorrectAnswer = corTxt;
                                hq.LiveLoaded = true;
                                bound++;
                            }
                            if (bound > 0)
                            {
                                Log.Line("hero_quiz bound via ExtractTextFile: " + bound + "/" + list.Count);
                                return true;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Line("TryBindLiveHeroQuiz error: " + ex.Message);
            }
            return false;
        }

        // ---------------------------------------------------------------- 写实立绘 & 原生道具/内功/招式/状态图标加载

        static void ResolvePortraitBundles()
        {
            if (bundleResolved) return;
            bundleResolved = true;
            try
            {
                Type gameType = Util.Find("Game");
                if (gameType == null) return;
                const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                bigHeadBundleField = gameType.GetField("g_BigHeadBundle", BF);
                mapHeadBundleField = gameType.GetField("g_MapHeadBundle", BF);
                itemBundleField = gameType.GetField("g_Item", BF);
                neigongBundleField = gameType.GetField("g_NeigongBundle", BF);
                abilityBookBundleField = gameType.GetField("g_AbilityBook", BF);
                achievementBundleField = gameType.GetField("g_Achievement", BF);
                FieldInfo anyField = bigHeadBundleField ?? mapHeadBundleField ?? itemBundleField;
                if (anyField != null)
                {
                    Type bt = anyField.FieldType;
                    bundleLoadMethod = bt.GetMethod("Load",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(string) }, null);
                    bundleContainsMethod = bt.GetMethod("Contains",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(string) }, null);
                }
            }
            catch { }
        }

        public static Texture2D LoadGameIcon(string kind, string iconName)
        {
            if (string.IsNullOrEmpty(iconName)) return null;
            string key = kind + ":" + iconName;
            Texture2D cached;
            if (iconCache.TryGetValue(key, out cached))
            {
                if (cached != null) return cached;
                iconCache.Remove(key);
            }
            if (iconMiss.Contains(key)) return null;
            ResolvePortraitBundles();
            FieldInfo f = null;
            string prefix = "";
            if (kind == "item") { f = itemBundleField; prefix = "2dtexture/gameui/item/"; }
            else if (kind == "neigong") { f = neigongBundleField; prefix = "2dtexture/gameui/neigong/"; }
            else if (kind == "routine" || kind == "book") { f = abilityBookBundleField; prefix = "2dtexture/gameui/abilitybook/"; }
            else if (kind == "achi") { f = achievementBundleField; prefix = "2dtexture/gameui/achievement/"; }
            Texture2D tex = TryLoadFromBundle(f, prefix + iconName);
            if (tex == null && kind == "book")
                tex = TryLoadFromBundle(itemBundleField, "2dtexture/gameui/item/" + iconName);
            if (tex != null) { iconCache[key] = tex; return tex; }
            iconMiss.Add(key);
            return null;
        }

        static MethodInfo miAtlasGetSprite;
        static bool atlasGetSpriteResolved;

        public static object BattleUIAtlas()
        {
            if (battleAtlasResolved && battleAtlasCache != null) return battleAtlasCache;
            battleAtlasResolved = true;
            battleAtlasCache = Ngui.FindAtlas("BattleUIAtlas");
            return battleAtlasCache;
        }

        public static bool HasBattleSprite(string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName) || spriteName == "0") return false;
            object atlas = BattleUIAtlas();
            if (atlas == null) return false;
            try
            {
                if (!atlasGetSpriteResolved)
                {
                    atlasGetSpriteResolved = true;
                    miAtlasGetSprite = atlas.GetType().GetMethod("GetSprite",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new Type[] { typeof(string) }, null);
                }
                if (miAtlasGetSprite == null) return true;
                return miAtlasGetSprite.Invoke(atlas, new object[] { spriteName }) != null;
            }
            catch { return false; }
        }

        static string ExtractBasePortraitId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            int us = s.IndexOf('_');
            if (us > 0) s = s.Substring(0, us);
            if ((s.StartsWith("B") || s.StartsWith("b")) && s.Length > 1) s = s.Substring(1);
            return s;
        }

        static Texture2D TryLoadFromBundle(FieldInfo field, string assetPath)
        {
            if (field == null || bundleLoadMethod == null) return null;
            try
            {
                object bundle = field.GetValue(null);
                if (bundle == null) return null;
                if (bundleContainsMethod != null)
                {
                    object ok = bundleContainsMethod.Invoke(bundle, new object[] { assetPath });
                    if (ok is bool && !(bool)ok) return null;
                }
                return bundleLoadMethod.Invoke(bundle, new object[] { assetPath }) as Texture2D;
            }
            catch { return null; }
        }

        public static Texture2D LoadPortrait(string idOrKey, out bool isHalfBody)
        {
            isHalfBody = false;
            if (!Config.ShowPortraits || string.IsNullOrEmpty(idOrKey)) return null;

            string baseId = ExtractBasePortraitId(idOrKey);
            if (string.IsNullOrEmpty(baseId)) return null;

            Texture2D cached;
            if (portraitCache.TryGetValue(baseId, out cached))
            {
                if (cached != null)
                {
                    portraitHalfFlag.TryGetValue(baseId, out isHalfBody);
                    return cached;
                }
                portraitCache.Remove(baseId);
            }
            if (portraitMiss.Contains(baseId)) return null;

            ResolvePortraitBundles();

            // 1. 优先写实特写头像 g_BigHeadBundle（280x330，覆盖 110/113 榜单高手 + 全部红颜男好友）
            string bigKey = (idOrKey.StartsWith("B") || idOrKey.StartsWith("b")) ? idOrKey : ("B" + baseId);
            Texture2D tex = TryLoadFromBundle(bigHeadBundleField, "2dtexture/gameui/bighead/" + bigKey);
            if (tex != null)
            {
                portraitCache[baseId] = tex;
                portraitHalfFlag[baseId] = false;
                isHalfBody = false;
                return tex;
            }

            // 2. 兜底写实半身立绘 g_MapHeadBundle（600x600）
            tex = TryLoadFromBundle(mapHeadBundleField, "2dtexture/gameui/maphead/" + baseId);
            if (tex != null)
            {
                portraitCache[baseId] = tex;
                portraitHalfFlag[baseId] = true;
                isHalfBody = true;
                return tex;
            }

            portraitMiss.Add(baseId);
            return null;
        }

        public static void ClearCaches()
        {
            portraitCache.Clear();
            portraitHalfFlag.Clear();
            portraitMiss.Clear();
            iconCache.Clear();
            iconMiss.Clear();
        }

        // ---------------------------------------------------------------- 跨三模块统一全局搜索

        static int MatchScore(string q, string name, string py, string extra)
        {
            if (string.IsNullOrEmpty(q)) return 0;
            if (!string.IsNullOrEmpty(name))
            {
                if (string.Equals(name, q, StringComparison.OrdinalIgnoreCase)) return 100;
                int idx = name.IndexOf(q, StringComparison.OrdinalIgnoreCase);
                if (idx == 0) return 90;
                if (idx > 0) return 75;
            }
            if (!string.IsNullOrEmpty(py))
            {
                if (string.Equals(py, q, StringComparison.OrdinalIgnoreCase)) return 85;
                int idx = py.IndexOf(q, StringComparison.OrdinalIgnoreCase);
                if (idx == 0) return 72;
                if (idx > 0) return 55;
            }
            if (!string.IsNullOrEmpty(extra) && extra.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                return 35;
            return 0;
        }

        public static List<SearchHit> SearchAll(string rawQuery, SaveSnapshot snap)
        {
            List<SearchHit> hits = new List<SearchHit>();
            if (string.IsNullOrEmpty(rawQuery)) return hits;
            string q = rawQuery.Trim().ToLowerInvariant();
            if (q.Length == 0) return hits;

            bool hasSave = snap != null && snap.HasSave;

            // --- 第一部分：武林通鉴优先（高手榜 · 神兵利器谱 · 武学绝艺录 · 天下门派志 · 江湖人物志）---
            int rkSc = MatchScore(q, "武林高手榜 武林武功排名 排行榜 主角排名 武林通鉴", "wlgsbwlwgpmphbzjpmwltj", "排名 排行榜 战力 徐子易 百晓生");
            if (rkSc > 0)
            {
                SearchHit h = new SearchHit();
                h.Module = 4; h.Badge = "武林高手榜"; h.Title = "武林高手榜（原版互通总榜）";
                h.Subtitle = hasSave ? ("当前第 " + snap.KofuDisplayRank + " 名 · 战力 " + snap.KofuTotalScore + " 分") : "武林前十全宽展示，其余双列排布";
                h.Uri = hasSave ? "codex://tongjian/player" : "codex://tongjian/rank";
                h.LiveTag = hasSave ? ("第 " + snap.KofuDisplayRank + " 名") : "读档定位";
                h.LiveState = hasSave ? (snap.KofuDisplayRank <= 10 ? 1 : 2) : 0;
                h.Score = rkSc + 16;
                hits.Add(h);
            }

            List<TongjianWeaponInfo> twList = TongjianWeapons();
            for (int i = 0; i < twList.Count; i++)
            {
                TongjianWeaponInfo tw = twList[i];
                int sc = MatchScore(q, tw.Name, tw.Pinyin, tw.Tier + " " + tw.Owner + " " + tw.Stats + " " + tw.CondEffects + " " + tw.Sources);
                if (!string.IsNullOrEmpty(tw.CondEffects) && tw.CondEffects.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    sc = Math.Max(sc, 65);
                if (sc >= 50)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 4; h.Badge = "神兵·" + tw.Category; h.Title = tw.Name;
                    string baseLine = (tw.PlayerUsable ? "[主角可用] " : "[NPC/传说] ") + tw.Stats;
                    if (!string.IsNullOrEmpty(tw.CondEffects))
                        h.Subtitle = baseLine + "\n" + tw.CondEffects.Replace("||", "；") + (string.IsNullOrEmpty(tw.Sources) ? "" : ("\n获取：" + tw.Sources));
                    else
                        h.Subtitle = baseLine + (string.IsNullOrEmpty(tw.Sources) ? "" : (" · 获取：" + tw.Sources));
                    h.Uri = "codex://tongjian/weapons/" + tw.Name;
                    if (hasSave && tw.ItemId > 0)
                    {
                        bool own = snap.OwnsItem(tw.ItemId);
                        h.LiveTag = own ? "已拥有" : "未拥有";
                        h.LiveState = own ? 1 : 3;
                    }
                    h.Score = sc + (tw.Tier == "徐氏点名" ? 10 : 5);
                    hits.Add(h);
                }
            }

            List<TongjianRoutineInfo> trList = TongjianRoutines();
            for (int i = 0; i < trList.Count; i++)
            {
                TongjianRoutineInfo tr = trList[i];
                int sc = MatchScore(q, tr.Name, tr.Pinyin, tr.WeaponType + " " + tr.BookIntro + " " + tr.MovesPacked + " " + tr.Sources);
                if (sc >= 50)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 4; h.Badge = "武学·" + tr.WeaponType; h.Title = tr.Name;
                    h.Subtitle = (tr.PlayerUsable ? "[主角可学] " : "[NPC专属] ") + (!string.IsNullOrEmpty(tr.BookIntro) ? tr.BookIntro : tr.Sources);
                    h.Uri = "codex://tongjian/martial/" + tr.Name;
                    if (hasSave && tr.PlayerUsable)
                    {
                        int lv = snap.RoutineLv(tr.Id);
                        h.LiveTag = lv > 0 ? ("已习 Lv." + lv) : "未习得";
                        h.LiveState = lv > 0 ? 1 : 3;
                    }
                    else if (!tr.PlayerUsable) { h.LiveTag = "NPC专属"; h.LiveState = 2; }
                    h.Score = sc + (tr.PlayerUsable ? 6 : 2);
                    hits.Add(h);
                }
            }

            List<TongjianNeigongInfo> tnList = TongjianNeigongs();
            for (int i = 0; i < tnList.Count; i++)
            {
                TongjianNeigongInfo tn = tnList[i];
                int sc = MatchScore(q, tn.Name, tn.Pinyin, tn.BookIntro + " " + tn.Effects + " " + tn.Sources);
                if (sc >= 50)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 4; h.Badge = "内功心法"; h.Title = tn.Name;
                    h.Subtitle = (tn.PlayerUsable ? "[主角可学] " : "[NPC专属] ") + (!string.IsNullOrEmpty(tn.BookIntro) ? tn.BookIntro : tn.Effects);
                    h.Uri = "codex://tongjian/neigong/" + tn.Name;
                    if (hasSave && tn.PlayerUsable)
                    {
                        int lv = snap.NeigongLv(tn.Id);
                        h.LiveTag = lv > 0 ? ("已习 Lv." + lv) : "未习得";
                        h.LiveState = lv > 0 ? 1 : 3;
                    }
                    else if (!tn.PlayerUsable) { h.LiveTag = "NPC专属"; h.LiveState = 2; }
                    h.Score = sc + (tn.PlayerUsable ? 7 : 2);
                    hits.Add(h);
                }
            }

            List<AbilityBookInfo> abList = AbilityBooks();
            for (int i = 0; i < abList.Count; i++)
            {
                AbilityBookInfo ab = abList[i];
                int sc = MatchScore(q, ab.Name, ab.Pinyin, ab.CatName + " " + ab.Group + " " + ab.Desc);
                if (sc >= 55)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 4; h.Badge = "技艺·" + ab.CatName; h.Title = ab.Name;
                    h.Subtitle = ab.Group + " · " + ab.Desc.Replace("\n", " ");
                    h.Uri = "codex://tongjian/skills/" + ab.Id;
                    if (hasSave)
                    {
                        bool got = snap.HasAbility(ab.Id);
                        h.LiveTag = got ? "已解锁" : "未解锁";
                        h.LiveState = got ? 1 : 3;
                    }
                    h.Score = sc + 4;
                    hits.Add(h);
                }
            }

            List<TongjianSectInfo> tsList = TongjianSects();
            for (int i = 0; i < tsList.Count; i++)
            {
                TongjianSectInfo ts = tsList[i];
                int sc = MatchScore(q, ts.Name, ts.Pinyin, ts.Camp + " " + ts.Region + " " + ts.Leader + " " + ts.Notables);
                if (sc >= 50)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 4; h.Badge = "天下门派"; h.Title = ts.Name + "（" + ts.Camp + "）";
                    h.Subtitle = ts.Region + " · 代表：" + ts.Leader + " · " + ts.Notables;
                    h.Uri = "codex://tongjian/sects/" + ts.Name;
                    h.Score = sc + 8;
                    hits.Add(h);
                }
            }

            List<TongjianPersonInfo> tpList = TongjianPersons();
            for (int i = 0; i < tpList.Count; i++)
            {
                TongjianPersonInfo tp = tpList[i];
                int sc = MatchScore(q, tp.Name, tp.Pinyin, tp.Title + " " + tp.Sect + " " + tp.Category + " " + tp.XuNote);
                if (sc >= 55)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 4; h.Badge = tp.Rank > 0 ? ("人物·#" + tp.Rank) : "江湖人物"; h.Title = tp.Name + (string.IsNullOrEmpty(tp.Title) ? "" : (" · " + tp.Title));
                    h.Subtitle = tp.Sect + " · " + (!string.IsNullOrEmpty(tp.XuNote) ? tp.XuNote : tp.Bio);
                    h.Uri = "codex://tongjian/person/" + tp.NpcId;
                    if (hasSave && tp.NpcId > 0)
                    {
                        int af = snap.Aff(tp.NpcId);
                        if (af >= 0) { h.LiveTag = "好感 " + af; h.LiveState = af >= 80 ? 1 : 2; }
                    }
                    h.Score = sc + (tp.Category == "徐氏亲评" || tp.Category == "天下三绝艳" ? 8 : 3);
                    hits.Add(h);
                }
            }

            // --- Part 2: 关键进度快捷词条（高权重） ---
            string[][] progKeywords = new string[][] {
                new string[] { "主线结局·武林盟主/圣堂", "zxjjwlmzst", "盟主 救荆棘 掌门 圣堂", "codex://progress/ending/mengzhu", "主线进度" },
                new string[] { "主线结局·天王归来/安国侯", "zxjjtwglagh", "天王 香儿 安国侯", "codex://progress/ending/tianwang", "主线进度" },
                new string[] { "主线结局·龙王霸主/天下霸图", "zxjjlwbztxbt", "龙王 霸主 500名声 邪线", "codex://progress/ending/longwang", "主线进度" },
                new string[] { "主线结局·东厂线（诚王/宝藏王/开国功臣）", "zxjjdcxcwbzwkggc", "东厂 诚王 宝藏王 开国功臣 西域使节 紫兮衣兮", "codex://progress/ending/dongchang", "主线进度" },
                new string[] { "主线结局·大忠线（柯降龙/入朝为相）", "zxjjdzxkjlrcwx", "大忠 柯降龙 萧遥 宝藏王 入朝为相 紫兮衣兮", "codex://progress/ending/dazhong", "主线进度" },
                new string[] { "情圣结局与全14红颜进度", "qsjjqhy", "情圣 后宫 女主 好感 夜叉 沈澜 薇霓 仙音", "codex://progress/heroine/summary", "红颜进度" },
                new string[] { "再世孟尝（15位男性好友好感）", "zsmc", "孟尝 男好友 15人 酒馆 毒龙教", "codex://progress/mengchang", "孟尝进度" },
                new string[] { "凌波微步获取进度（11项硬前置）", "lbwb", "凌波 微步 小无相功 忘忧七贤 60013", "codex://progress/art/60013", "绝学进度" },
                new string[] { "辟邪剑法获取进度（求剑前置+零红颜）", "pxjf", "辟邪 自宫 求剑 铸剑 9009403 7920002 70052", "codex://progress/art/70052", "绝学进度" },
                new string[] { "六脉神剑获取进度（6基本功全满）", "lmsj", "六脉 剑湖宫 蓝婷 少商剑法 70012", "codex://progress/art/70012", "绝学进度" },
                new string[] { "降龙十八掌 / 无敌极限流 / 情意七剑 / 野球拳", "xlsbzwdjxlqyqjyqq", "降龙 无敌 情意 野球 小无相 九阳 北冥 洗髓", "codex://progress/art/70007", "绝学进度" },
                new string[] { "十四天书策略总控（含唯我毒尊互斥）", "sstswwdz", "天书 唯我毒尊 沈澜 互斥 策略", "codex://progress/tactic", "天书进度" },
                new string[] { "经典组合子结局进度", "jdzhjj", "合家团圆 共饮杜康 济世救人 东瀛浪客 欢喜冤家 剑侠情缘", "codex://progress/combo", "组合结局" },
                new string[] { "当前回合临期防错过雷达", "lqradar", "临期 倒计时 光棍节 防错过 过期", "codex://progress/radar", "防错过" },
                new string[] { "圣堂隐藏难度与9天赋解锁进度", "sttf", "圣堂 天赋 转世神童 天生废柴 前世情缘 双手情人", "codex://progress/temple", "圣堂天赋" }
            };
            for (int i = 0; i < progKeywords.Length; i++)
            {
                string[] pk = progKeywords[i];
                int sc = MatchScore(q, pk[0], pk[1], pk[2]);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 1; h.Badge = pk[4]; h.Title = pk[0];
                    h.Subtitle = pk[2]; h.Uri = pk[3];
                    h.LiveTag = hasSave ? "实时追踪" : "读档可用";
                    h.LiveState = hasSave ? 2 : 0;
                    h.Score = sc + 12;
                    hits.Add(h);
                }
            }

            // --- Part 1: 大场景与终局攻略 ---
            List<SceneInfo> scList = Scenes();
            for (int i = 0; i < scList.Count; i++)
            {
                SceneInfo s = scList[i];
                string extra = s.Timing + " " + s.Overview + " " + s.MapCodes;
                for (int k = 0; k < s.Steps.Count; k++)
                    extra += " " + s.Steps[k].Title + " " + s.Steps[k].SubScene;
                int sc = MatchScore(q, s.Name, s.Pinyin, extra);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 0; h.Badge = s.Group; h.Title = s.Name;
                    h.Subtitle = s.Timing + " · " + s.Steps.Count + "条分阶要点";
                    h.Uri = "codex://guide/scene/" + s.Id;
                    h.Score = sc + 10;
                    hits.Add(h);
                }
            }

            // --- 攻略情报：少年英雄会文考（支持题干、选项、正解、解析与简拼实时搜题） ---
            List<HeroQuizInfo> qzList = HeroQuiz();
            for (int i = 0; i < qzList.Count; i++)
            {
                HeroQuizInfo qz = qzList[i];
                string qTitle = !string.IsNullOrEmpty(qz.Question) ? qz.Question : qz.Topic;
                string ansText = !string.IsNullOrEmpty(qz.CorrectAnswer) ? qz.CorrectAnswer : qz.AnswerHint;
                string optJoined = (qz.Options != null && qz.Options.Length > 0) ? string.Join(" ", qz.Options) : "";
                string extra = qz.Topic + " " + qz.Category + " " + optJoined + " " + qz.Analysis + " " + (i + 1) + " 英雄会 文考";
                int sc = MatchScore(q, qTitle, qz.Pinyin, extra);
                if (!string.IsNullOrEmpty(ansText) && ansText.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                    sc = Math.Max(sc, 82);
                if (sc >= 35)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 0; h.Badge = "英雄会文考";
                    h.Title = "#" + qz.Id + " " + qTitle;
                    h.Subtitle = "正解：" + ansText + " · " + qz.Category + " · " + qz.Analysis;
                    h.Uri = "codex://guide/quiz/" + qz.Id;
                    h.LiveTag = qz.Category;
                    h.LiveState = 1;
                    h.Score = sc + 4;
                    hits.Add(h);
                }
            }

            // --- Part 1: 专题速查 ---
            List<RefGuideInfo> rgList = RefGuides();
            for (int i = 0; i < rgList.Count; i++)
            {
                RefGuideInfo g = rgList[i];
                string extra = string.Join(" ", g.Paragraphs);
                int sc = MatchScore(q, g.Title, g.Pinyin, extra);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 0; h.Badge = "专题攻略"; h.Title = g.Title;
                    h.Subtitle = g.Paragraphs.Length > 0 ? g.Paragraphs[0] : "";
                    h.Uri = "codex://guide/ref/" + g.Id;
                    h.Score = sc + 6;
                    hits.Add(h);
                }
            }

            // --- 第二部分：战斗状态效果（Buff/Debuff，去重后武功/内功/神兵由第一部分武林通鉴统一收录） ---
            List<ConditionInfo> cdList = Conditions();
            for (int i = 0; i < cdList.Count; i++)
            {
                ConditionInfo c = cdList[i];
                int sc = MatchScore(q, c.Name, c.Pinyin, c.Kind + " " + c.Desc + " " + c.Related);
                if (sc >= 50)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 0; h.Badge = "状态·" + c.Kind; h.Title = c.Name + "（" + c.Turns + "）";
                    h.Subtitle = c.Desc;
                    h.Uri = "codex://guide/cond/" + c.Name;
                    h.Score = sc + 6;
                    hits.Add(h);
                }
            }

            // --- Part 1 + Part 2: 人物送礼 & 好感 ---
            List<GiftPrefInfo> gfList = Gifts();
            for (int i = 0; i < gfList.Count; i++)
            {
                GiftPrefInfo g = gfList[i];
                int sc = MatchScore(q, g.NpcName, g.Pinyin, g.Group + " " + g.TopGifts);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 0; h.Badge = "送礼·" + g.Group; h.Title = g.NpcName;
                    h.Subtitle = "最爱：" + g.TopGifts;
                    h.Uri = "codex://guide/gift/" + g.NpcId;
                    if (hasSave)
                    {
                        int af = snap.Aff(g.NpcId);
                        h.LiveTag = af < 0 ? "未结识" : ("好感 " + af);
                        h.LiveState = af >= 100 ? 1 : (af >= 0 ? 2 : 3);
                    }
                    h.Score = sc + 3;
                    hits.Add(h);
                }
            }

            // --- Part 1/2: 十四天书 ---
            List<TacticInfo> tacList = Tactics();
            for (int i = 0; i < tacList.Count; i++)
            {
                TacticInfo t = tacList[i];
                int sc = MatchScore(q, t.Name, t.Pinyin, t.Desc + " " + t.NpcText + " " + t.SkillName);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 1; h.Badge = "天书策略"; h.Title = t.Name;
                    h.Subtitle = t.Desc + " · " + t.NpcText;
                    h.Uri = "codex://progress/tactic/" + t.Id;
                    if (hasSave)
                    {
                        bool got = snap.HasAbility(t.Id);
                        h.LiveTag = got ? "已习得" : "未习得";
                        h.LiveState = got ? 1 : 2;
                    }
                    h.Score = sc + 4;
                    hits.Add(h);
                }
            }

            // --- Part 3: 宝箱 / 称号 / 成就 ---
            List<ChestInfo> chList = Chests();
            for (int i = 0; i < chList.Count; i++)
            {
                ChestInfo c = chList[i];
                int sc = MatchScore(q, c.MapName + "宝箱 " + c.BoxId, "", c.Rewards);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 2; h.Badge = "宝箱·" + c.MapName; h.Title = c.BoxId + " (" + c.MapName + ")";
                    h.Subtitle = c.Rewards;
                    h.Uri = "codex://collect/chest/" + c.MapCode;
                    if (hasSave)
                    {
                        bool op = snap.HasChest(c.BoxId);
                        h.LiveTag = op ? "已开启" : "未开启";
                        h.LiveState = op ? 1 : 3;
                    }
                    h.Score = sc - 4;
                    hits.Add(h);
                }
            }

            List<TitleInfo> tiList = Titles();
            for (int i = 0; i < tiList.Count; i++)
            {
                TitleInfo t = tiList[i];
                int sc = MatchScore(q, t.Name, t.Pinyin, t.Desc);
                if (sc > 0)
                {
                    SearchHit h = new SearchHit();
                    h.Module = 2; h.Badge = "江湖称号"; h.Title = t.Name;
                    h.Subtitle = t.Desc + " · " + t.Sources;
                    h.Uri = "codex://collect/title/" + t.Id;
                    if (hasSave) { bool ok = snap.HasTitle(t.Id); h.LiveTag = ok ? "已获得" : "未获得"; h.LiveState = ok ? 1 : 3; }
                    h.Score = sc - 3;
                    hits.Add(h);
                }
            }

            hits.Sort(delegate(SearchHit a, SearchHit b)
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                return a.Module.CompareTo(b.Module);
            });

            if (hits.Count > 45) hits.RemoveRange(45, hits.Count - 45);
            return hits;
        }

        public static string Trunc(string s, int maxChars)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxChars) return s ?? "";
            return s.Substring(0, maxChars - 1) + "…";
        }
    }
}
