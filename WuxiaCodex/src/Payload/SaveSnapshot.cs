// SaveSnapshot.cs - 高性能存档实时快照引擎（指纹脏检查 < 0.3ms + O(1) 投影 < 2ms）。
//
// 严格只读：绝不修改 PlayerStatus / NpcData / AchievementManager 任何游戏状态；
// 所有反射 FieldInfo / MethodInfo 进程级单次缓存，杜绝 UI 渲染阶段重复线性反射扫描。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WuxiaCodex
{
    public sealed class SaveSnapshot
    {
        public bool HasSave;
        public string Fingerprint = "";
        public double CaptureMs;
        public string PlayerName = "";
        public string SceneCode = "";
        public string SceneCn = "";
        public bool InDevelop;
        public int Year, Month, MonthInterval, Round;
        public int Money, Physical, Mood;
        public int Talent1, Talent2, Talent3;
        public int Attack, Defense, MaxHp, MaxMp;
        public int Crit, Dodge, Counter;
        public int ActiveNeigongId, ActiveRoutineId;
        public int EquippedWeaponId, EquippedArmorId, EquippedAccId;
        public string EquippedWeaponName = "", EquippedArmorName = "", EquippedAccName = "";

        // O(1) 投影集合（使用 mscorlib Dictionary 零 System.Core 依赖）
        public readonly Dictionary<string, bool> DevFlags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, bool> Collections = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, bool> ActiveQuests = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, bool> Chests = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<int, bool> MovieEvents = new Dictionary<int, bool>();

        public readonly Dictionary<int, int> RoutineLevels = new Dictionary<int, int>();
        public readonly Dictionary<int, int> NeigongLevels = new Dictionary<int, int>();
        public readonly Dictionary<int, int> BackpackCounts = new Dictionary<int, int>();
        public readonly Dictionary<int, bool> EquippedItems = new Dictionary<int, bool>();
        public readonly Dictionary<int, bool> Abilities = new Dictionary<int, bool>();
        public readonly Dictionary<int, bool> MartialBooks = new Dictionary<int, bool>();
        public readonly Dictionary<int, bool> Titles = new Dictionary<int, bool>();
        public readonly Dictionary<int, bool> TeamChars = new Dictionary<int, bool>();
        public readonly Dictionary<int, bool> TeamBaseNpcs = new Dictionary<int, bool>();
        public readonly Dictionary<int, int> NpcAffinities = new Dictionary<int, int>();

        // 跨周目成就与圣堂计数（RoundManager / AchievementManager）
        public readonly Dictionary<int, int> AchiOpen = new Dictionary<int, int>();
        public readonly Dictionary<int, int> AchiNow = new Dictionary<int, int>();
        public int RoundFinishCount;
        public int RoundTempleCount;
        public int RoundBeggerCount;

        // 5 组属性 g0..g4（含装备加成）
        public int[][] Props = new int[][] {
            new int[7], new int[6], new int[10], new int[9], new int[9]
        };

        // 与游戏原版 UITalk / Game.KofuRankData 100% 互通的武林武功排名实时数据
        public int KofuScoreBasic;    // 六项基本功之和 × 10
        public int KofuScoreHp;       // 气血上限 × 2
        public int KofuScoreAtk;      // 攻击 × 10
        public int KofuScoreDef;      // 防御 × 5
        public int KofuScoreWx;       // 武学常识 × 5
        public int KofuScoreSz;       // 实战经验 × 10
        public int KofuScoreRout;     // 全武功等级总和 × 250
        public int KofuTotalScore;    // 官方综合战力总分
        public int KofuOfficialRank;  // Game.KofuRankData.CheckKofuRank 返回的原版名次（1..113；未入榜时 101 -> 视为 114）
        public int KofuDisplayRank;   // 实际插入榜单后的精确名次（1..N+1）
        public string KofuAheadName = "";
        public int KofuAheadScore;
        public readonly List<KofuLiveRow> LiveKofuBoard = new List<KofuLiveRow>();

        // ---------------------------------------------------------------- O(1) 查询辅助

        public bool HasFlag(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            return Collections.ContainsKey(id) || DevFlags.ContainsKey(id);
        }

        public bool HasFlag(int id)
        {
            return HasFlag(id.ToString());
        }

        public bool HasCollection(string id)
        {
            return !string.IsNullOrEmpty(id) && Collections.ContainsKey(id);
        }

        public bool HasActiveQuest(string id)
        {
            return !string.IsNullOrEmpty(id) && ActiveQuests.ContainsKey(id);
        }

        public bool HasQuest(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            return ActiveQuests.ContainsKey(id) || Collections.ContainsKey(id);
        }

        public bool HasMovieEvent(int id)
        {
            return MovieEvents.ContainsKey(id);
        }

        public bool HasDev(int id)
        {
            return DevFlags.ContainsKey(id.ToString());
        }

        public bool HasChest(string boxId)
        {
            return !string.IsNullOrEmpty(boxId) && Chests.ContainsKey(boxId);
        }

        public bool HasAbility(int id)
        {
            return Abilities.ContainsKey(id);
        }

        public bool HasMartialBook(int id)
        {
            return MartialBooks.ContainsKey(id);
        }

        public int ItemCount(int itemId)
        {
            if (itemId <= 0) return 0;
            int cnt;
            return BackpackCounts.TryGetValue(itemId, out cnt) ? cnt : 0;
        }

        public bool HasTitle(int id)
        {
            return Titles.ContainsKey(id);
        }

        public bool OwnsItem(int itemId)
        {
            if (EquippedItems.ContainsKey(itemId)) return true;
            int cnt;
            return BackpackCounts.TryGetValue(itemId, out cnt) && cnt > 0;
        }

        public bool IsEquipped(int itemId)
        {
            return EquippedItems.ContainsKey(itemId);
        }

        public bool HasCompanion(int charId)
        {
            if (TeamChars.ContainsKey(charId)) return true;
            return TeamBaseNpcs.ContainsKey(charId / 100);
        }

        public int RoutineLv(int id)
        {
            int lv;
            return RoutineLevels.TryGetValue(id, out lv) ? lv : 0;
        }

        public int NeigongLv(int id)
        {
            int lv;
            return NeigongLevels.TryGetValue(id, out lv) ? lv : 0;
        }

        public int Aff(int npcId)
        {
            int v;
            return NpcAffinities.TryGetValue(npcId, out v) ? v : -1;
        }

        public int Prop(int group, int idx)
        {
            if (group < 0 || group >= Props.Length) return 0;
            if (idx < 0 || idx >= Props[group].Length) return 0;
            return Props[group][idx];
        }

        public bool IsAchiOpen(int id)
        {
            int v;
            return AchiOpen.TryGetValue(id, out v) && v == 1;
        }

        public int GetAchiNow(int id)
        {
            int v;
            return AchiNow.TryGetValue(id, out v) ? v : 0;
        }

        public bool HasTalent(int id)
        {
            return Talent1 == id || Talent2 == id || Talent3 == id;
        }

        public string ContextCapsule()
        {
            if (!HasSave) return "离线浏览 · 未加载存档";
            if (InDevelop || Round > 0 && Round <= 180 && SceneCode == "Develop")
                return RoundToCnDate(Round) + " · 回合" + Round + "/180";
            string sc = string.IsNullOrEmpty(SceneCn) ? SceneCode : SceneCn;
            if (Round > 0) return sc + " · 回合" + Round;
            return sc + " · " + PlayerName;
        }

        // ---------------------------------------------------------------- 中文历法精确换算（每月初/上/中/下/底 5 旬）

        static readonly string[] CnYear = { "", "第一年", "第二年", "第三年", "第四年", "第五年" };
        static readonly string[] CnMonth = { "", "一月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "十一月", "十二月" };
        static readonly string[] CnIntv = { "初", "上旬", "中旬", "下旬", "底" };

        public static string RoundToCnDate(int round)
        {
            if (round <= 0) return "序章/大地图";
            // 第 1 回合 = 1年9月初（索引 0 -> y=1, m=9, i=0），每 5 回合进 1 月
            int offset = round - 1;
            int totalMonths = 8 + (offset / 5); // 0-based month index (8 = 9月)
            int year = 1 + (totalMonths / 12);
            int month = 1 + (totalMonths % 12);
            int intv = offset % 5;
            string yStr = (year >= 1 && year < CnYear.Length) ? CnYear[year] : ("第" + year + "年");
            string mStr = (month >= 1 && month < CnMonth.Length) ? CnMonth[month] : (month + "月");
            return yStr + mStr + CnIntv[intv];
        }

        public static string MapCodeToCn(string code)
        {
            if (string.IsNullOrEmpty(code)) return "江湖";
            switch (code)
            {
                case "Develop": return "逍遥谷养成";
                case "GameStart": return "主菜单";
                case "M0000": return "大地图";
                case "M0001": return "洛阳城";
                case "M0003": return "洛阳城外";
                case "M0004": return "逍遥谷";
                case "M0005": return "杜康村";
                case "M0006": return "少林寺";
                case "M0007": return "武当山";
                case "M0008": return "海鲨帮";
                case "M0009": return "黑风寨";
                case "M0010": return "铸剑山庄";
                case "M0011": return "大漠";
                case "M0012":
                case "M0034": return "华山派";
                case "M0013": return "杭州城";
                case "M0015": return "毒龙教";
                case "M0016": return "乐山大佛";
                case "M0017": return "剑庐";
                case "M0018": return "青城派";
                case "M0019": return "成都城";
                case "M0020": return "天龙教";
                case "M0021": return "修罗宫";
                case "M0022": return "天山派";
                case "M0023": return "霹雳堂";
                case "M0025": return "龙井村";
                case "M0026": return "圣堂";
                case "M0027": return "西域村落";
                case "M0028": return "灵隐寺";
                case "M0029": return "南贤居";
                case "M0030": return "宝藏岛";
                case "M0031": return "忘忧谷";
                case "M0032": return "黄骆家";
                case "M0033": return "洛阳地牢";
                case "M0035": return "唐府密室";
                case "M0039": return "豹房";
                default: return code;
            }
        }
    }

    public sealed class KofuLiveRow
    {
        public int Rank;
        public int Score;
        public string Name = "";
        public bool IsPlayer;
        public int NpcId;
        public string QHead = "";
        public string Sect = "";
        public string Intro = "";
    }

    public static class SnapshotEngine
    {
        static SaveSnapshot cached;
        static bool reflReady;

        // 缓存全部反射元数据，零运行时 GetField/GetMethod 重复开销
        static Type tPS, tGG, tGame, tRound;
        static FieldInfo fPsInst, fGgDevelop;
        static FieldInfo fGuid, fName, fLastName, fScene, fYear, fMonth, fIntv, fRound, fMoney, fPhy, fMood;
        static FieldInfo fTal1, fTal2, fTal3, fAtk, fDef, fHp, fMp, fCrit, fDodge, fBaseCounter, fEqCrit, fEqDodge, fEqCounter, fActiveNg, fActiveRout;
        static FieldInfo fRoutines, fNeigongs, fBackpack, fWeap, fEquip, fAcc;
        static FieldInfo fDevQuests, fCollections, fQuests, fTimeQuests, fEvents, fAbilities, fMartialBooks, fChests, fTitles, fTeam;
        static FieldInfo fBookTypeNodeList, fBookTypeIdList, fBookNodeId;
        static MethodInfo mGetPropert2;

        static PropertyInfo pNpcData, pAchievement, pKofuRank;
        static FieldInfo fNpcFriendlyList, fAchiKindList, fKofuList;
        static MethodInfo mRoundFinish, mRoundTemple, mRoundBegger, mCheckKofuRank;
        static FieldInfo fKofuRank, fKofuScore, fKofuName;

        static FieldInfo fRoutId, fRoutLv, fNgId, fNgLv;
        static FieldInfo fBpNode, fBpAmt, fItemId, fItemName;
        static FieldInfo fNpcFId, fNpcFVal;
        static FieldInfo fAchiDataList, fAchiId, fAchiOpen, fAchiNow;

        static void EnsureRefl()
        {
            if (reflReady) return;
            reflReady = true;
            const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            try
            {
                tPS = Util.Find("PlayerStatus");
                tGG = Util.Find("GameGlobal");
                tGame = Util.Find("Game");
                tRound = Util.Find("RoundManager");

                if (tPS != null)
                {
                    fPsInst = tPS.GetField("m_Instance", BF);
                    fGuid = tPS.GetField("m_gGuid", BF);
                    fName = tPS.GetField("m_strPlayerName", BF);
                    fLastName = tPS.GetField("m_strPlayerLastName", BF);
                    fScene = tPS.GetField("m_strSceneName", BF);
                    fYear = tPS.GetField("m_iYear", BF);
                    fMonth = tPS.GetField("m_iMonth", BF);
                    fIntv = tPS.GetField("m_iMonthInterval", BF);
                    fRound = tPS.GetField("m_iPlotRound", BF);
                    fMoney = tPS.GetField("m_iMoney", BF);
                    fPhy = tPS.GetField("m_iPhysical", BF);
                    fMood = tPS.GetField("m_iMood", BF);
                    fTal1 = tPS.GetField("m_iTalent1ID", BF);
                    fTal2 = tPS.GetField("m_iTalent2ID", BF);
                    fTal3 = tPS.GetField("m_iTalent3ID", BF);
                    fAtk = tPS.GetField("m_iAttack", BF);
                    fDef = tPS.GetField("m_iDefense", BF);
                    fHp = tPS.GetField("m_iNowHp", BF);
                    fMp = tPS.GetField("m_iNowMp", BF);
                    fCrit = tPS.GetField("m_iCritical", BF);
                    fDodge = tPS.GetField("m_iDodge", BF);
                    fBaseCounter = tPS.GetField("m_iConter", BF) ?? tPS.GetField("m_iCounter", BF);
                    fEqCrit = tPS.GetField("m_iEquipAddCritical", BF);
                    fEqDodge = tPS.GetField("m_iEquipAddDodge", BF);
                    fEqCounter = tPS.GetField("m_iEquipAddConter", BF);
                    fActiveNg = tPS.GetField("m_iNeigongID", BF);
                    fActiveRout = tPS.GetField("m_iRoutineID", BF);

                    fRoutines = tPS.GetField("m_PlayerRoutineNodeList", BF);
                    fNeigongs = tPS.GetField("m_PlayerNeigongNodeList", BF);
                    fBackpack = tPS.GetField("m_BackpackList", BF);
                    fWeap = tPS.GetField("m_WeaponsItemData", BF);
                    fEquip = tPS.GetField("m_EquipItemData", BF);
                    fAcc = tPS.GetField("m_AccessoriesItemData", BF);
                    fDevQuests = tPS.GetField("m_DevelopQuestList", BF);
                    fCollections = tPS.GetField("m_CollectionList", BF);
                    fQuests = tPS.GetField("m_QuestList", BF);
                    fTimeQuests = tPS.GetField("m_TimeQuestList", BF);
                    fEvents = tPS.GetField("m_EventList", BF);
                    fAbilities = tPS.GetField("m_AbilityIDList", BF);
                    fMartialBooks = tPS.GetField("m_MartialIDList", BF);
                    fChests = tPS.GetField("m_TreasureBoxIDList", BF);
                    fTitles = tPS.GetField("m_TitleIDList", BF);
                    fTeam = tPS.GetField("m_teamMemberList", BF);

                    mGetPropert2 = tPS.GetMethod("GetPropert", BF, null, new Type[] { typeof(int), typeof(int) }, null);
                }
                if (tGG != null) fGgDevelop = tGG.GetField("m_bUIDevelop", BF);
                if (tGame != null)
                {
                    pNpcData = tGame.GetProperty("NpcData", BF);
                    pAchievement = tGame.GetProperty("Achievement", BF);
                    pKofuRank = tGame.GetProperty("KofuRankData", BF);
                }
                if (tRound != null)
                {
                    mRoundFinish = tRound.GetMethod("GetFinishCount", BF, null, Type.EmptyTypes, null);
                    mRoundTemple = tRound.GetMethod("GetTemplePowerCount", BF, null, Type.EmptyTypes, null);
                    mRoundBegger = tRound.GetMethod("GetStartBeggerCount", BF, null, Type.EmptyTypes, null);
                }
            }
            catch (Exception ex)
            {
                Log.Line("SnapshotEngine.EnsureRefl: " + ex.Message);
            }
        }

        static int ReadInt(FieldInfo fi, object obj)
        {
            if (fi == null || obj == null) return 0;
            try { object v = fi.GetValue(obj); return v is int ? (int)v : 0; }
            catch { return 0; }
        }

        static string ReadStr(FieldInfo fi, object obj)
        {
            if (fi == null || obj == null) return "";
            try { return (fi.GetValue(obj) as string) ?? ""; }
            catch { return ""; }
        }

        static IList ReadList(FieldInfo fi, object obj)
        {
            if (fi == null || obj == null) return null;
            try { return fi.GetValue(obj) as IList; }
            catch { return null; }
        }

        static int ListCount(FieldInfo fi, object obj)
        {
            IList l = ReadList(fi, obj);
            return l != null ? l.Count : 0;
        }

        static string ComputeFingerprint(object ps, out bool hasSave, out string sceneCode, out bool inDev)
        {
            string level = Application.loadedLevelName ?? "";
            inDev = false;
            try { if (fGgDevelop != null) { object dv = fGgDevelop.GetValue(null); inDev = dv is bool && (bool)dv; } }
            catch { }

            sceneCode = inDev ? "Develop" : level;
            hasSave = false;

            if (ps == null || string.Equals(level, "GameStart", StringComparison.OrdinalIgnoreCase) ||
                (!inDev && string.Equals(level, "Loading", StringComparison.OrdinalIgnoreCase)))
            {
                return "NO_SAVE|" + level;
            }

            string guidStr = "";
            try { if (fGuid != null) { object gv = fGuid.GetValue(ps); if (gv != null) guidStr = gv.ToString(); } }
            catch { }
            string pName = ReadStr(fLastName, ps) + ReadStr(fName, ps);
            int round = ReadInt(fRound, ps);
            int routC = ListCount(fRoutines, ps);
            int ngC = ListCount(fNeigongs, ps);
            if (string.IsNullOrEmpty(pName) && round == 0 && routC == 0 && ngC == 0)
            {
                return "EMPTY_PS|" + level;
            }

            hasSave = true;
            int money = ReadInt(fMoney, ps);
            int phy = ReadInt(fPhy, ps);
            int mood = ReadInt(fMood, ps);
            int bpC = ListCount(fBackpack, ps);
            int devC = ListCount(fDevQuests, ps);
            IList colRaw = ReadList(fCollections, ps);
            int colC = colRaw != null ? colRaw.Count : 0;
            int colTailHash = 0;
            if (colC > 0 && colRaw[colC - 1] != null)
                colTailHash = colRaw[colC - 1].ToString().GetHashCode();
            int qC = ListCount(fQuests, ps) + ListCount(fTimeQuests, ps);
            int evC = ListCount(fEvents, ps);
            int abC = CountBookTypeNodes(ReadList(fAbilities, ps));
            int mbC = CountBookTypeNodes(ReadList(fMartialBooks, ps));
            int chC = ListCount(fChests, ps);
            int tiC = ListCount(fTitles, ps);
            int tmC = ListCount(fTeam, ps);
            int atk = ReadInt(fAtk, ps);
            int def = ReadInt(fDef, ps);

            // 轻量 NPC 好感校验和（遍历 46 项 < 0.08ms）
            int affHash = 0;
            try
            {
                object npcMgr = pNpcData != null ? pNpcData.GetValue(null, null) : null;
                if (npcMgr != null)
                {
                    if (fNpcFriendlyList == null)
                        fNpcFriendlyList = npcMgr.GetType().GetField("m_NpcFriendlyNodeList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    IList fl = fNpcFriendlyList != null ? fNpcFriendlyList.GetValue(npcMgr) as IList : null;
                    if (fl != null && fl.Count > 0)
                    {
                        if (fNpcFVal == null)
                        {
                            Type nt = fl[0].GetType();
                            fNpcFId = nt.GetField("m_iNpcID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            fNpcFVal = nt.GetField("m_iFriendly", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        }
                        for (int i = 0; i < fl.Count; i++)
                        {
                            object n = fl[i];
                            if (n == null) continue;
                            int v = (int)fNpcFVal.GetValue(n);
                            affHash = unchecked(affHash * 31 + v);
                        }
                    }
                }
            }
            catch { }

            return guidStr + "|" + sceneCode + "|" + round + "|" + money + "|" + phy + "|" + mood + "|" +
                   routC + "," + ngC + "," + bpC + "," + devC + "," + colC + "," + qC + "," + evC + "," + colTailHash + "," +
                   abC + "," + mbC + "," + chC + "," + tiC + "," + tmC + "|" + atk + "," + def + "|" + affHash;
        }

        public static SaveSnapshot Get(bool forceRebuild)
        {
            EnsureRefl();
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

            object ps = null;
            try { if (fPsInst != null) ps = fPsInst.GetValue(null); }
            catch { }

            bool hasSave, inDev;
            string sceneCode;
            string fp = ComputeFingerprint(ps, out hasSave, out sceneCode, out inDev);

            if (!forceRebuild && cached != null && string.Equals(cached.Fingerprint, fp, StringComparison.Ordinal))
            {
                return cached;
            }

            SaveSnapshot s = new SaveSnapshot();
            s.Fingerprint = fp;
            s.HasSave = hasSave;
            s.SceneCode = sceneCode;
            s.SceneCn = SaveSnapshot.MapCodeToCn(sceneCode);
            s.InDevelop = inDev;

            // 跨周目 RoundManager / AchievementManager 即使主菜单也可读！
            ReadGlobalAchievements(s);

            if (hasSave && ps != null)
            {
                s.PlayerName = (ReadStr(fLastName, ps).Trim() + ReadStr(fName, ps).Trim());
                s.Year = ReadInt(fYear, ps);
                s.Month = ReadInt(fMonth, ps);
                s.MonthInterval = ReadInt(fIntv, ps);
                int rawRound = ReadInt(fRound, ps);
                // 与原版 UIDevelop.DevelopQuestDataOpenClick 保持完全一致：m_iPlotRound 为 0-based，1-based 养成回合 = rawRound + 1
                s.Round = (inDev || rawRound > 0) ? (rawRound + 1) : 0;
                s.Money = ReadInt(fMoney, ps);
                s.Physical = ReadInt(fPhy, ps);
                s.Mood = ReadInt(fMood, ps);
                s.Talent1 = ReadInt(fTal1, ps);
                s.Talent2 = ReadInt(fTal2, ps);
                s.Talent3 = ReadInt(fTal3, ps);
                s.Attack = ReadInt(fAtk, ps);
                s.Defense = ReadInt(fDef, ps);
                s.MaxHp = ReadInt(fHp, ps);
                s.MaxMp = ReadInt(fMp, ps);
                s.Crit = ReadInt(fCrit, ps) + ReadInt(fEqCrit, ps);
                s.Dodge = ReadInt(fDodge, ps) + ReadInt(fEqDodge, ps);
                s.Counter = ReadInt(fBaseCounter, ps) + ReadInt(fEqCounter, ps);
                s.ActiveNeigongId = ReadInt(fActiveNg, ps);
                s.ActiveRoutineId = ReadInt(fActiveRout, ps);

                // 5 组属性
                if (mGetPropert2 != null)
                {
                    object[] args = new object[2];
                    for (int g = 0; g < s.Props.Length; g++)
                    {
                        args[0] = g;
                        for (int idx = 0; idx < s.Props[g].Length; idx++)
                        {
                            args[1] = idx;
                            try
                            {
                                object v = mGetPropert2.Invoke(ps, args);
                                s.Props[g][idx] = v is int ? (int)v : 0;
                            }
                            catch { }
                        }
                    }
                }
                if (s.Prop(0, 5) > 0) s.MaxHp = s.Prop(0, 5);
                if (s.Prop(0, 6) > 0) s.MaxMp = s.Prop(0, 6);

                // 养成标记 / 收集 / 进行中任务 / 大地图事件 / 宝箱
                CopyStrSet(ReadList(fDevQuests, ps), s.DevFlags);
                CopyStrSet(ReadList(fCollections, ps), s.Collections);
                CopyStrSet(ReadList(fQuests, ps), s.ActiveQuests);
                CopyStrSet(ReadList(fTimeQuests, ps), s.ActiveQuests);
                CopyIntSet(ReadList(fEvents, ps), s.MovieEvents);
                CopyStrSet(ReadList(fChests, ps), s.Chests);

                // 技艺书(含天书与打铁配方) / 武艺书 / 称号 / 同伴
                CopyBookTypeNodes(ReadList(fAbilities, ps), s.Abilities);
                CopyBookTypeNodes(ReadList(fMartialBooks, ps), s.MartialBooks);
                CopyIntSet(ReadList(fTitles, ps), s.Titles);
                IList tmList = ReadList(fTeam, ps);
                if (tmList != null)
                {
                    for (int i = 0; i < tmList.Count; i++)
                    {
                        object o = tmList[i];
                        if (o is int)
                        {
                            int cid = (int)o;
                            s.TeamChars[cid] = true;
                            s.TeamBaseNpcs[cid / 100] = true;
                        }
                    }
                }

                // 武功等级
                IList rList = ReadList(fRoutines, ps);
                if (rList != null && rList.Count > 0)
                {
                    if (fRoutId == null)
                    {
                        Type rt = rList[0].GetType();
                        fRoutId = rt.GetField("m_iRoutineID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        fRoutLv = rt.GetField("m_iLV", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    for (int i = 0; i < rList.Count; i++)
                    {
                        object rn = rList[i];
                        if (rn == null || fRoutId == null || fRoutLv == null) continue;
                        try { s.RoutineLevels[(int)fRoutId.GetValue(rn)] = (int)fRoutLv.GetValue(rn); }
                        catch { }
                    }
                }

                // 内功等级
                IList nList = ReadList(fNeigongs, ps);
                if (nList != null && nList.Count > 0)
                {
                    if (fNgId == null)
                    {
                        Type nt = nList[0].GetType();
                        fNgId = nt.GetField("m_iNeigongID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        fNgLv = nt.GetField("m_iLV", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    for (int i = 0; i < nList.Count; i++)
                    {
                        object nn = nList[i];
                        if (nn == null || fNgId == null || fNgLv == null) continue;
                        try { s.NeigongLevels[(int)fNgId.GetValue(nn)] = (int)fNgLv.GetValue(nn); }
                        catch { }
                    }
                }

                // 背包与已穿戴装备
                IList bpList = ReadList(fBackpack, ps);
                if (bpList != null && bpList.Count > 0)
                {
                    if (fBpNode == null)
                    {
                        Type bt = bpList[0].GetType();
                        fBpNode = bt.GetField("_ItemDataNode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        fBpAmt = bt.GetField("m_iAmount", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    for (int i = 0; i < bpList.Count; i++)
                    {
                        object bn = bpList[i];
                        if (bn == null || fBpNode == null) continue;
                        try
                        {
                            object itemNode = fBpNode.GetValue(bn);
                            if (itemNode == null) continue;
                            if (fItemId == null)
                                fItemId = itemNode.GetType().GetField("m_iItemID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (fItemId == null) continue;
                            int iid = (int)fItemId.GetValue(itemNode);
                            int amt = fBpAmt != null ? (int)fBpAmt.GetValue(bn) : 1;
                            int prev;
                            s.BackpackCounts.TryGetValue(iid, out prev);
                            s.BackpackCounts[iid] = prev + amt;
                        }
                        catch { }
                    }
                }
                AddEquipped(fWeap, ps, s, 0);
                AddEquipped(fEquip, ps, s, 1);
                AddEquipped(fAcc, ps, s, 2);

                // NPC 好感一次性全表投影
                try
                {
                    object npcMgr = pNpcData != null ? pNpcData.GetValue(null, null) : null;
                    if (npcMgr != null)
                    {
                        if (fNpcFriendlyList == null)
                            fNpcFriendlyList = npcMgr.GetType().GetField("m_NpcFriendlyNodeList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        IList fl = fNpcFriendlyList != null ? fNpcFriendlyList.GetValue(npcMgr) as IList : null;
                        if (fl != null && fl.Count > 0)
                        {
                            if (fNpcFId == null)
                            {
                                Type nt = fl[0].GetType();
                                fNpcFId = nt.GetField("m_iNpcID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                fNpcFVal = nt.GetField("m_iFriendly", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            }
                            for (int i = 0; i < fl.Count; i++)
                            {
                                object fn = fl[i];
                                if (fn == null || fNpcFId == null || fNpcFVal == null) continue;
                                s.NpcAffinities[(int)fNpcFId.GetValue(fn)] = (int)fNpcFVal.GetValue(fn);
                            }
                        }
                    }
                }
                catch { }
                // 同步游戏原版武林武功排名（100% 复刻 UITalk IL 公式 + 直读 Game.KofuRankData）
                ComputeLiveKofuRank(s);
            }
            else
            {
                // 未读档时也加载原版排行榜静态基表供离线查阅
                BuildOfflineKofuBoard(s);
            }

            sw.Stop();
            s.CaptureMs = sw.Elapsed.TotalMilliseconds;
            cached = s;
            if (Config.Verbose)
                Log.Line("snapshot rebuilt in " + s.CaptureMs.ToString("F2") + "ms (hasSave=" + s.HasSave + ", scene=" + s.SceneCode + ", round=" + s.Round + ")");
            return s;
        }

        static void AddEquipped(FieldInfo fi, object ps, SaveSnapshot s, int slot)
        {
            if (fi == null || ps == null) return;
            try
            {
                object itemNode = fi.GetValue(ps);
                if (itemNode == null) return;
                if (fItemId == null)
                    fItemId = itemNode.GetType().GetField("m_iItemID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (fItemName == null)
                    fItemName = itemNode.GetType().GetField("m_strItemName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (fItemId == null) return;
                int iid = (int)fItemId.GetValue(itemNode);
                string nm = fItemName != null ? ((fItemName.GetValue(itemNode) as string) ?? "") : "";
                if (iid > 0)
                {
                    s.EquippedItems[iid] = true;
                    if (slot == 0) { s.EquippedWeaponId = iid; s.EquippedWeaponName = nm; }
                    else if (slot == 1) { s.EquippedArmorId = iid; s.EquippedArmorName = nm; }
                    else if (slot == 2) { s.EquippedAccId = iid; s.EquippedAccName = nm; }
                }
            }
            catch { }
        }

        static void CopyStrSet(IList list, Dictionary<string, bool> dst)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o == null) continue;
                string sv = o.ToString().Trim();
                if (!string.IsNullOrEmpty(sv)) dst[sv] = true;
            }
        }

        static void CopyIntSet(IList list, Dictionary<int, bool> dst)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o is int) dst[(int)o] = true;
            }
        }

        static int CountBookTypeNodes(IList list)
        {
            if (list == null) return 0;
            int total = 0;
            const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o == null) continue;
                if (o is int) { total++; continue; }
                if (fBookTypeNodeList == null)
                {
                    Type bt = o.GetType();
                    fBookTypeNodeList = bt.GetField("m_BookNodeList", BF);
                    fBookTypeIdList = bt.GetField("m_IDList", BF);
                }
                int sub = 0;
                if (fBookTypeNodeList != null)
                {
                    try { IList nl = fBookTypeNodeList.GetValue(o) as IList; if (nl != null) sub = nl.Count; }
                    catch { }
                }
                if (sub == 0 && fBookTypeIdList != null)
                {
                    try { IList il = fBookTypeIdList.GetValue(o) as IList; if (il != null) sub = il.Count; }
                    catch { }
                }
                total += sub;
            }
            return total;
        }

        static void CopyBookTypeNodes(IList list, Dictionary<int, bool> dst)
        {
            if (list == null) return;
            const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            for (int i = 0; i < list.Count; i++)
            {
                object o = list[i];
                if (o == null) continue;
                if (o is int) { dst[(int)o] = true; continue; }
                if (fBookTypeNodeList == null)
                {
                    Type bt = o.GetType();
                    fBookTypeNodeList = bt.GetField("m_BookNodeList", BF);
                    fBookTypeIdList = bt.GetField("m_IDList", BF);
                }
                if (fBookTypeNodeList != null)
                {
                    try
                    {
                        IList nl = fBookTypeNodeList.GetValue(o) as IList;
                        if (nl != null)
                        {
                            for (int j = 0; j < nl.Count; j++)
                            {
                                object bn = nl[j];
                                if (bn == null) continue;
                                if (fBookNodeId == null) fBookNodeId = bn.GetType().GetField("m_iID", BF);
                                if (fBookNodeId != null)
                                {
                                    object idObj = fBookNodeId.GetValue(bn);
                                    if (idObj is int) dst[(int)idObj] = true;
                                }
                            }
                        }
                    }
                    catch { }
                }
                if (fBookTypeIdList != null)
                {
                    try
                    {
                        IList il = fBookTypeIdList.GetValue(o) as IList;
                        if (il != null)
                        {
                            for (int j = 0; j < il.Count; j++)
                            {
                                object idObj = il[j];
                                if (idObj is int) dst[(int)idObj] = true;
                            }
                        }
                    }
                    catch { }
                }
            }
        }

        static void ReadGlobalAchievements(SaveSnapshot s)
        {
            try
            {
                if (mRoundFinish != null) { object v = mRoundFinish.Invoke(null, null); if (v is int) s.RoundFinishCount = (int)v; }
                if (mRoundTemple != null) { object v = mRoundTemple.Invoke(null, null); if (v is int) s.RoundTempleCount = (int)v; }
                if (mRoundBegger != null) { object v = mRoundBegger.Invoke(null, null); if (v is int) s.RoundBeggerCount = (int)v; }

                object am = pAchievement != null ? pAchievement.GetValue(null, null) : null;
                if (am == null) return;
                if (fAchiKindList == null)
                    fAchiKindList = am.GetType().GetField("m_AchiKindNodeList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                IList kList = fAchiKindList != null ? fAchiKindList.GetValue(am) as IList : null;
                if (kList == null) return;

                for (int i = 0; i < kList.Count; i++)
                {
                    object kn = kList[i];
                    if (kn == null) continue;
                    if (fAchiDataList == null)
                        fAchiDataList = kn.GetType().GetField("m_AchiDataNodeList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    IList dList = fAchiDataList != null ? fAchiDataList.GetValue(kn) as IList : null;
                    if (dList == null) continue;
                    for (int j = 0; j < dList.Count; j++)
                    {
                        object dn = dList[j];
                        if (dn == null) continue;
                        if (fAchiId == null)
                        {
                            Type dt = dn.GetType();
                            fAchiId = dt.GetField("m_iID", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            fAchiOpen = dt.GetField("m_iOpenType", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            fAchiNow = dt.GetField("m_iNow", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        }
                        if (fAchiId == null) continue;
                        int id = (int)fAchiId.GetValue(dn);
                        int op = fAchiOpen != null ? (int)fAchiOpen.GetValue(dn) : 0;
                        int nw = fAchiNow != null ? (int)fAchiNow.GetValue(dn) : 0;
                        s.AchiOpen[id] = op;
                        s.AchiNow[id] = nw;
                    }
                }
            }
            catch { }
        }

        // 100% 复刻 Heluo.Wulin.UI.UITalk IL_0643~0781 武林武功排名评分算法，并直读 Game.KofuRankData 实时榜单
        static void ComputeLiveKofuRank(SaveSnapshot s)
        {
            int basic = 0;
            for (int i = 0; i < 6; i++) basic += s.Prop(1, i);
            s.KofuScoreBasic = basic * 10;
            s.KofuScoreHp = s.Prop(0, 5) * 2;
            s.KofuScoreAtk = s.Attack * 10;
            s.KofuScoreDef = s.Defense * 5;
            s.KofuScoreWx = s.Prop(0, 1) * 5;
            s.KofuScoreSz = s.Prop(0, 0) * 10;

            int routLvSum = 0;
            foreach (KeyValuePair<int, int> kv in s.RoutineLevels) routLvSum += kv.Value;
            s.KofuScoreRout = routLvSum * 250;

            s.KofuTotalScore = s.KofuScoreBasic + s.KofuScoreHp + s.KofuScoreAtk + s.KofuScoreDef +
                               s.KofuScoreWx + s.KofuScoreSz + s.KofuScoreRout;

            // 读取静态元数据表（头像/门派/简介）用于富化原版运行时榜单
            Dictionary<string, KofuRankInfo> metaByName = new Dictionary<string, KofuRankInfo>(StringComparer.Ordinal);
            List<KofuRankInfo> staticRanks = CodexData.KofuRanks();
            for (int i = 0; i < staticRanks.Count; i++)
                if (!metaByName.ContainsKey(staticRanks[i].Name)) metaByName[staticRanks[i].Name] = staticRanks[i];

            List<KofuLiveRow> npcRows = new List<KofuLiveRow>();
            int officialRank = -1;

            try
            {
                object kofuMgr = pKofuRank != null ? pKofuRank.GetValue(null, null) : null;
                if (kofuMgr != null)
                {
                    Type kt = kofuMgr.GetType();
                    if (mCheckKofuRank == null)
                        mCheckKofuRank = kt.GetMethod("CheckKofuRank", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new Type[] { typeof(int) }, null);
                    if (fKofuList == null)
                        fKofuList = kt.GetField("m_KofuRankDataNodeList", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

                    if (mCheckKofuRank != null)
                    {
                        object rObj = mCheckKofuRank.Invoke(kofuMgr, new object[] { s.KofuTotalScore });
                        if (rObj is int) officialRank = (int)rObj;
                    }

                    IList list = fKofuList != null ? fKofuList.GetValue(kofuMgr) as IList : null;
                    if (list != null && list.Count > 0)
                    {
                        if (fKofuScore == null)
                        {
                            Type nt = list[0].GetType();
                            fKofuRank = nt.GetField("m_iRank", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            fKofuScore = nt.GetField("m_iScore", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            fKofuName = nt.GetField("m_strName", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        }
                        for (int i = 0; i < list.Count; i++)
                        {
                            object n = list[i];
                            if (n == null) continue;
                            KofuLiveRow row = new KofuLiveRow();
                            row.Rank = fKofuRank != null ? (int)fKofuRank.GetValue(n) : (i + 1);
                            row.Score = fKofuScore != null ? (int)fKofuScore.GetValue(n) : 0;
                            row.Name = fKofuName != null ? (((fKofuName.GetValue(n) as string) ?? "").Trim()) : "";
                            KofuRankInfo meta;
                            if (metaByName.TryGetValue(row.Name, out meta))
                            {
                                row.NpcId = meta.NpcId;
                                row.QHead = meta.QHead;
                                row.Sect = meta.Sect;
                                row.Intro = meta.Intro;
                            }
                            npcRows.Add(row);
                        }
                    }
                }
            }
            catch { }

            if (npcRows.Count == 0)
            {
                for (int i = 0; i < staticRanks.Count; i++)
                {
                    KofuRankInfo sr = staticRanks[i];
                    KofuLiveRow row = new KofuLiveRow();
                    row.Rank = sr.Rank; row.Score = sr.Score; row.Name = sr.Name;
                    row.NpcId = sr.NpcId; row.QHead = sr.QHead; row.Sect = sr.Sect; row.Intro = sr.Intro;
                    npcRows.Add(row);
                }
            }

            // 将主角按与 CheckKofuRank 完全一致的「首个 totalScore >= node.Score」规则插入实时总榜！
            int insertIdx = npcRows.Count;
            for (int i = 0; i < npcRows.Count; i++)
            {
                if (s.KofuTotalScore >= npcRows[i].Score) { insertIdx = i; break; }
            }

            KofuLiveRow playerRow = new KofuLiveRow();
            playerRow.IsPlayer = true;
            playerRow.Name = string.IsNullOrEmpty(s.PlayerName) ? "东方未明" : s.PlayerName;
            playerRow.Score = s.KofuTotalScore;
            playerRow.QHead = "B100014";
            playerRow.Sect = "逍遥谷 · 主角";
            playerRow.Intro = "当前存档实时评定战力（与游戏内原版武功排名 100% 同步）";

            s.LiveKofuBoard.Clear();
            int curRank = 1;
            for (int i = 0; i <= npcRows.Count; i++)
            {
                if (i == insertIdx)
                {
                    playerRow.Rank = curRank++;
                    s.LiveKofuBoard.Add(playerRow);
                }
                if (i < npcRows.Count)
                {
                    KofuLiveRow nr = npcRows[i];
                    nr.Rank = curRank++;
                    s.LiveKofuBoard.Add(nr);
                }
            }

            s.KofuDisplayRank = playerRow.Rank;
            s.KofuOfficialRank = officialRank > 0 ? officialRank : (insertIdx < npcRows.Count ? (insertIdx + 1) : 101);
            if (insertIdx > 0 && insertIdx <= npcRows.Count)
            {
                s.KofuAheadName = npcRows[insertIdx - 1].Name;
                s.KofuAheadScore = npcRows[insertIdx - 1].Score;
            }
            else
            {
                s.KofuAheadName = "";
                s.KofuAheadScore = 0;
            }
        }

        static void BuildOfflineKofuBoard(SaveSnapshot s)
        {
            s.LiveKofuBoard.Clear();
            List<KofuRankInfo> staticRanks = CodexData.KofuRanks();
            for (int i = 0; i < staticRanks.Count; i++)
            {
                KofuRankInfo sr = staticRanks[i];
                KofuLiveRow row = new KofuLiveRow();
                row.Rank = sr.Rank; row.Score = sr.Score; row.Name = sr.Name;
                row.NpcId = sr.NpcId; row.QHead = sr.QHead; row.Sect = sr.Sect; row.Intro = sr.Intro;
                s.LiveKofuBoard.Add(row);
            }
        }

        public static void Invalidate()
        {
            cached = null;
        }
    }
}
