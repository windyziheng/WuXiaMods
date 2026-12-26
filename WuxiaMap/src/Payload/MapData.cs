// MapData.cs - 静态 TSV 元数据加载、运行期游戏接口桥接、程序化 SDF 矢量标点图标与武林通鉴软联动。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace WuxiaMap
{
    public sealed class SceneMeta
    {
        public string MapCode;
        public string MapName;
        public int ChestCount;
        public string GuideUri;
    }

    public sealed class ChestMeta
    {
        public string BoxId;
        public string MapCode;
        public int BoxType;
        public string LockDesc;
        public bool IsHigh;
        public bool MoralWarn;
        public string Rewards;
    }

    public sealed class StoreMeta
    {
        public int StoreId;
        public string MapCode;
        public int NpcId;
        public string NpcName;
        public string Label;
        public string FeaturedItems;
    }

    public sealed class QuestNpcMeta
    {
        public string MapCode;
        public int NpcId;
        public string NpcName;
        public int Priority;
        public string QuestTitle;
        public string Summary;
        public string Reward;
        public string DoneFlag;
        public string CodexUri;
    }

    public sealed class LandmarkMeta
    {
        public string MapCode;
        public string Name;
        public int Tier; // 1=主城区/大门派, 2=细部建筑/摊位
        public float X;
        public float Z;
        public string Hint;
    }

    public static class MapData
    {
        static bool loaded;
        static readonly Dictionary<string, SceneMeta> scenes = new Dictionary<string, SceneMeta>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, ChestMeta> chests = new Dictionary<string, ChestMeta>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, StoreMeta> stores = new Dictionary<int, StoreMeta>();
        static readonly Dictionary<string, List<QuestNpcMeta>> questNpcsByMap = new Dictionary<string, List<QuestNpcMeta>>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, List<LandmarkMeta>> landmarksByMap = new Dictionary<string, List<LandmarkMeta>>(StringComparer.OrdinalIgnoreCase);

        // 游戏反射缓存
        static bool reflectInit;
        static Type tGame, tGameGlobal, tPlayerStatus, tPlayerController, tTODTime;
        static PropertyInfo piMapID, piNpcData;
        static MethodInfo miGetMapName, miGetNpcName, miGetBigHeadName, miIsLoading;
        static FieldInfo fiPsInst, fiTreasureList, fiCollectionList, fiEventList, fiFre, fiFormNames, fiTransferPos;
        static MethodInfo miCheckItemAmount, miCheckBow, miCheckRod, miCheckBait;
        static FieldInfo fiBigHeadBundle, fiMapHeadBundle;
        static MethodInfo miBundleLoad, miBundleContains;
        static readonly Dictionary<int, Texture2D> portraitCache = new Dictionary<int, Texture2D>();
        static readonly HashSet<int> portraitMiss = new HashSet<int>();

        // 程序化 SDF 高清标点贴图（HideAndDontSave，零外部依赖、零泄漏）
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        public static int SceneCount { get { EnsureLoaded(); return scenes.Count; } }
        public static int ChestMetaCount { get { EnsureLoaded(); return chests.Count; } }
        public static int StoreMetaCount { get { EnsureLoaded(); return stores.Count; } }
        public static int QuestNpcMetaCount
        {
            get
            {
                EnsureLoaded();
                int n = 0;
                foreach (KeyValuePair<string, List<QuestNpcMeta>> kv in questNpcsByMap) n += kv.Value.Count;
                return n;
            }
        }
        public static int LandmarkMetaCount
        {
            get
            {
                EnsureLoaded();
                int n = 0;
                foreach (KeyValuePair<string, List<LandmarkMeta>> kv in landmarksByMap) n += kv.Value.Count;
                return n;
            }
        }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            ReloadTables();
        }

        public static void ReloadTables()
        {
            scenes.Clear();
            chests.Clear();
            stores.Clear();
            questNpcsByMap.Clear();
            landmarksByMap.Clear();

            string dir = System.IO.Path.Combine(Mod.Root, "data");
            LoadScenes(System.IO.Path.Combine(dir, "scenes_map.tsv"));
            LoadChests(System.IO.Path.Combine(dir, "chests_map.tsv"));
            LoadStores(System.IO.Path.Combine(dir, "stores_map.tsv"));
            LoadQuestNpcs(System.IO.Path.Combine(dir, "quest_npcs.tsv"));
            LoadLandmarks(System.IO.Path.Combine(dir, "landmarks.tsv"));
        }

        static List<string[]> ReadTsv(string path)
        {
            List<string[]> rows = new List<string[]>();
            if (!File.Exists(path)) return rows;
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (string.IsNullOrEmpty(ln)) continue;
                    if (ln[0] == '\uFEFF') ln = ln.Substring(1);
                    if (ln.Length == 0 || ln[0] == '#') continue;
                    rows.Add(ln.Split('\t'));
                }
            }
            catch (Exception e) { Log.Line("ReadTsv failed (" + path + "): " + e.Message); }
            return rows;
        }

        static int ParseInt(string s, int def)
        {
            int v;
            return int.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        static float ParseFloat(string s, float def)
        {
            float v;
            return float.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        static void LoadScenes(string path)
        {
            List<string[]> rows = ReadTsv(path);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                if (r.Length < 2) continue;
                SceneMeta m = new SceneMeta();
                m.MapCode = r[0].Trim();
                m.MapName = r[1].Trim();
                m.ChestCount = r.Length > 2 ? ParseInt(r[2], 0) : 0;
                m.GuideUri = r.Length > 3 ? r[3].Trim() : "";
                if (!string.IsNullOrEmpty(m.MapCode)) scenes[m.MapCode] = m;
            }
        }

        static void LoadChests(string path)
        {
            List<string[]> rows = ReadTsv(path);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                if (r.Length < 7) continue;
                ChestMeta m = new ChestMeta();
                m.BoxId = r[0].Trim();
                m.MapCode = r[1].Trim();
                m.BoxType = ParseInt(r[2], 0);
                m.LockDesc = r[3].Trim();
                m.IsHigh = ParseInt(r[4], 0) != 0;
                m.MoralWarn = ParseInt(r[5], 0) != 0;
                m.Rewards = r[6].Trim();
                if (!string.IsNullOrEmpty(m.BoxId)) chests[m.BoxId] = m;
            }
        }

        static void LoadStores(string path)
        {
            List<string[]> rows = ReadTsv(path);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                if (r.Length < 6) continue;
                StoreMeta m = new StoreMeta();
                m.StoreId = ParseInt(r[0], 0);
                m.MapCode = r[1].Trim();
                m.NpcId = ParseInt(r[2], 0);
                m.NpcName = r[3].Trim();
                m.Label = r[4].Trim();
                m.FeaturedItems = r[5].Trim();
                if (m.StoreId > 0) stores[m.StoreId] = m;
            }
        }

        static void LoadQuestNpcs(string path)
        {
            List<string[]> rows = ReadTsv(path);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                if (r.Length < 7) continue;
                QuestNpcMeta m = new QuestNpcMeta();
                m.MapCode = r[0].Trim();
                m.NpcId = ParseInt(r[1], 0);
                m.NpcName = r[2].Trim();
                m.Priority = ParseInt(r[3], 2);
                m.QuestTitle = r[4].Trim();
                m.Summary = r[5].Trim();
                m.Reward = r[6].Trim();
                m.DoneFlag = r.Length > 7 ? r[7].Trim() : "";
                m.CodexUri = r.Length > 8 ? r[8].Trim() : "";
                if (string.IsNullOrEmpty(m.MapCode)) continue;
                List<QuestNpcMeta> list;
                if (!questNpcsByMap.TryGetValue(m.MapCode, out list))
                {
                    list = new List<QuestNpcMeta>();
                    questNpcsByMap[m.MapCode] = list;
                }
                list.Add(m);
            }
        }

        static void LoadLandmarks(string path)
        {
            List<string[]> rows = ReadTsv(path);
            for (int i = 0; i < rows.Count; i++)
            {
                string[] r = rows[i];
                if (r.Length < 5) continue;
                LandmarkMeta m = new LandmarkMeta();
                m.MapCode = r[0].Trim();
                m.Name = r[1].Trim();
                m.Tier = ParseInt(r[2], 1);
                m.X = ParseFloat(r[3], 0f);
                m.Z = ParseFloat(r[4], 0f);
                m.Hint = r.Length > 5 ? r[5].Trim() : "";
                if (string.IsNullOrEmpty(m.MapCode) || string.IsNullOrEmpty(m.Name)) continue;
                List<LandmarkMeta> list;
                if (!landmarksByMap.TryGetValue(m.MapCode, out list))
                {
                    list = new List<LandmarkMeta>();
                    landmarksByMap[m.MapCode] = list;
                }
                list.Add(m);
            }
        }

        // ---------------------------------------------------------------- 表查询

        public static SceneMeta GetSceneMeta(string mapCode)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(mapCode)) return null;
            SceneMeta m;
            return scenes.TryGetValue(mapCode, out m) ? m : null;
        }

        public static string GetSceneGuideUri(string mapCode)
        {
            SceneMeta m = GetSceneMeta(mapCode);
            return (m != null && !string.IsNullOrEmpty(m.GuideUri)) ? m.GuideUri : "";
        }

        public static ChestMeta GetChestMeta(string boxId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(boxId)) return null;
            ChestMeta m;
            return chests.TryGetValue(boxId, out m) ? m : null;
        }

        public static StoreMeta GetStoreMeta(int storeId)
        {
            EnsureLoaded();
            StoreMeta m;
            return stores.TryGetValue(storeId, out m) ? m : null;
        }

        public static QuestNpcMeta MatchQuestNpc(string mapCode, int npcId, string npcName)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(mapCode)) return null;
            List<QuestNpcMeta> list;
            if (!questNpcsByMap.TryGetValue(mapCode, out list)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                QuestNpcMeta q = list[i];
                if (q.NpcId > 0 && npcId == q.NpcId) return q;
            }
            if (!string.IsNullOrEmpty(npcName))
            {
                string clean = npcName.Trim();
                // 当现场已读出有效 NpcId 时，姓名兜底仅允许匹配未指定 NpcId(<=0) 的泛用条目，防止重名普通村民误标为任务 NPC
                for (int i = 0; i < list.Count; i++)
                {
                    QuestNpcMeta q = list[i];
                    if (npcId > 0 && q.NpcId > 0) continue;
                    if (string.Equals(q.NpcName, clean, StringComparison.Ordinal)) return q;
                }
                for (int i = 0; i < list.Count; i++)
                {
                    QuestNpcMeta q = list[i];
                    if (npcId > 0 && q.NpcId > 0) continue;
                    if (q.NpcName.Length >= 2 && clean.IndexOf(q.NpcName, StringComparison.Ordinal) >= 0) return q;
                }
            }
            return null;
        }

        public static List<LandmarkMeta> GetLandmarks(string mapCode)
        {
            EnsureLoaded();
            List<LandmarkMeta> list;
            if (!string.IsNullOrEmpty(mapCode) && landmarksByMap.TryGetValue(mapCode, out list))
                return list;
            return new List<LandmarkMeta>();
        }

        // ---------------------------------------------------------------- 原版运行期反射桥接

        static void EnsureReflect()
        {
            if (reflectInit) return;
            reflectInit = true;
            const BindingFlags BFS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            const BindingFlags BFI = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            tGame = Util.Find("Heluo.Wulin.Game") ?? Util.Find("Game");
            tGameGlobal = Util.Find("GameGlobal");
            tPlayerStatus = Util.Find("PlayerStatus");
            tPlayerController = Util.Find("PlayerController");
            tTODTime = Util.Find("TOD_Time");

            if (tGame != null)
            {
                piMapID = tGame.GetProperty("MapID", BFS);
                piNpcData = tGame.GetProperty("NpcData", BFS);
                miIsLoading = tGame.GetMethod("IsLoading", BFS);
                fiBigHeadBundle = tGame.GetField("g_BigHeadBundle", BFS);
                fiMapHeadBundle = tGame.GetField("g_MapHeadBundle", BFS);
                FieldInfo bf = fiBigHeadBundle ?? fiMapHeadBundle;
                if (bf != null)
                {
                    miBundleLoad = bf.FieldType.GetMethod("Load", BFI, null, new Type[] { typeof(string) }, null);
                    miBundleContains = bf.FieldType.GetMethod("Contains", BFI, null, new Type[] { typeof(string) }, null);
                }
            }

            Type tMapIdMgr = Util.Find("Heluo.Wulin.MapIDManager") ?? Util.Find("MapIDManager");
            if (tMapIdMgr != null) miGetMapName = tMapIdMgr.GetMethod("GetMapName", BFI);

            Type tNpcMgr = Util.Find("Heluo.Wulin.NpcDataManager") ?? Util.Find("NpcDataManager");
            if (tNpcMgr != null)
            {
                miGetNpcName = tNpcMgr.GetMethod("GetNpcName", BFI);
                miGetBigHeadName = tNpcMgr.GetMethod("GetBigHeadName", BFI);
            }

            if (tPlayerStatus != null)
            {
                fiPsInst = tPlayerStatus.GetField("m_Instance", BFS);
                fiTreasureList = tPlayerStatus.GetField("m_TreasureBoxIDList", BFI);
                fiCollectionList = tPlayerStatus.GetField("m_CollectionList", BFI);
                fiEventList = tPlayerStatus.GetField("m_EventList", BFI);
                fiFre = tPlayerStatus.GetField("m_iFre", BFI);
                fiFormNames = tPlayerStatus.GetField("m_strcFormName", BFI);
                fiTransferPos = tPlayerStatus.GetField("m_TransferPos", BFI);
                miCheckItemAmount = tPlayerStatus.GetMethod("CheckItemAmount", BFI, null, new Type[] { typeof(int) }, null);
                miCheckBow = tPlayerStatus.GetMethod("CheckBow", BFI, null, Type.EmptyTypes, null);
                miCheckRod = tPlayerStatus.GetMethod("CheckRod", BFI, null, Type.EmptyTypes, null);
                miCheckBait = tPlayerStatus.GetMethod("CheckBait", BFI, null, Type.EmptyTypes, null);
            }
        }

        public static bool IsExplorationScene(string levelName)
        {
            if (string.IsNullOrEmpty(levelName)) return false;
            if (levelName.Length >= 5 && (levelName[0] == 'M' || levelName[0] == 'm') && char.IsDigit(levelName[1]))
                return true;
            return false;
        }

        static readonly Dictionary<string, FieldInfo> globalBoolFieldCache =
            new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
        static string todTimeSearchedScene = "";
        static UnityEngine.Object cachedTodTime;
        static FieldInfo cachedTodInsideField;

        public static bool GetGlobalBool(string fieldName)
        {
            EnsureReflect();
            if (tGameGlobal == null || string.IsNullOrEmpty(fieldName)) return false;
            try
            {
                FieldInfo f;
                if (!globalBoolFieldCache.TryGetValue(fieldName, out f))
                {
                    f = tGameGlobal.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    globalBoolFieldCache[fieldName] = f;
                }
                if (f != null) { object v = f.GetValue(null); return v is bool && (bool)v; }
            }
            catch { }
            return false;
        }

        public static void SetGlobalBool(string fieldName, bool value)
        {
            EnsureReflect();
            if (tGameGlobal == null || string.IsNullOrEmpty(fieldName)) return;
            try
            {
                FieldInfo f;
                if (!globalBoolFieldCache.TryGetValue(fieldName, out f))
                {
                    f = tGameGlobal.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    globalBoolFieldCache[fieldName] = f;
                }
                if (f != null) f.SetValue(null, value);
            }
            catch { }
        }

        public static bool IsGameLoading()
        {
            // 注：GameGlobal.m_bNewLoading 在原版中是 setting/NpcDelayLoading（NPC 延迟分帧加载选项），并非切场景读条
            EnsureReflect();
            if (GetGlobalBool("m_bLoading")) return true;
            if (miIsLoading != null)
            {
                try { object v = miIsLoading.Invoke(null, null); if (v is bool && (bool)v) return true; }
                catch { }
            }
            return false;
        }

        public static string BlockedReason()
        {
            EnsureReflect();
            if (GetGlobalBool("m_bLoading")) return "m_bLoading";
            if (miIsLoading != null)
            {
                try { object v = miIsLoading.Invoke(null, null); if (v is bool && (bool)v) return "Game.IsLoading"; }
                catch { }
            }
            if (GetGlobalBool("m_bMovie")) return "m_bMovie";
            if (GetGlobalBool("m_bPlayerTalk")) return "m_bPlayerTalk";
            if (GetGlobalBool("m_bPlayingSmallGame")) return "m_bPlayingSmallGame";
            if (GetGlobalBool("m_bBattle")) return "m_bBattle";
            if (GetGlobalBool("m_bUIDevelop")) return "m_bUIDevelop";
            if (GetGlobalBool("m_bUIStart")) return "m_bUIStart";
            if (GetGlobalBool("m_bUIEnd")) return "m_bUIEnd";
            if (GetGlobalBool("m_bCFormOpen")) return "m_bCFormOpen";
            GameObject mgr = Util.FindUiChild("cFormModManager");
            if (mgr != null && mgr.activeInHierarchy) return "cFormModManager";
            GameObject codex = Util.FindUiChild("cFormWuxiaCodex");
            if (codex != null && codex.activeInHierarchy) return "cFormWuxiaCodex";
            return "";
        }

        public static bool IsBlockedForMinimap()
        {
            return !string.IsNullOrEmpty(BlockedReason());
        }

        public static bool IsHouseInsideFlag()
        {
            if (GetGlobalBool("m_bHouseInside")) return true;
            EnsureReflect();
            if (tTODTime != null)
            {
                try
                {
                    string sc = "";
                    try { sc = Application.loadedLevelName ?? ""; } catch { }
                    if (cachedTodTime == null && !string.Equals(todTimeSearchedScene, sc, StringComparison.Ordinal))
                    {
                        todTimeSearchedScene = sc;
                        GameObject sky = GameObject.FindGameObjectWithTag("WorldTime");
                        if (sky != null) cachedTodTime = sky.GetComponent(tTODTime);
                        if (cachedTodTime == null) cachedTodTime = UnityEngine.Object.FindObjectOfType(tTODTime);
                        if (cachedTodTime != null && cachedTodInsideField == null)
                            cachedTodInsideField = tTODTime.GetField("m_bInside", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    if (cachedTodTime != null && cachedTodInsideField != null)
                    {
                        object v = cachedTodInsideField.GetValue(cachedTodTime);
                        if (v is bool && (bool)v) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        public static object GetPlayerStatusInstance()
        {
            EnsureReflect();
            if (fiPsInst == null) return null;
            try { return fiPsInst.GetValue(null); } catch { return null; }
        }

        public static IList GetOpenFormNames()
        {
            object ps = GetPlayerStatusInstance();
            if (ps == null || fiFormNames == null) return null;
            try { return fiFormNames.GetValue(ps) as IList; } catch { return null; }
        }

        public static string GetMapName(string mapCode)
        {
            if (string.IsNullOrEmpty(mapCode)) return "";
            SceneMeta sm = GetSceneMeta(mapCode);
            if (sm != null && !string.IsNullOrEmpty(sm.MapName) && !string.Equals(sm.MapName, mapCode, StringComparison.OrdinalIgnoreCase))
                return sm.MapName;
            EnsureReflect();
            if (piMapID != null && miGetMapName != null)
            {
                try
                {
                    object mgr = piMapID.GetValue(null, null);
                    if (mgr != null)
                    {
                        string n = miGetMapName.Invoke(mgr, new object[] { mapCode }) as string;
                        if (!string.IsNullOrEmpty(n) && !string.Equals(n.Trim(), mapCode, StringComparison.OrdinalIgnoreCase))
                            return n.Trim();
                    }
                }
                catch { }
            }
            if (mapCode == "M0000") return "江湖大地图";
            if (mapCode == "M0035") return "东海孤岛/秘境";
            return mapCode;
        }

        public static int NormalizeNpcId(int npcId)
        {
            if (npcId >= 1000000) return npcId / 1000;
            return npcId;
        }

        public static string GetNpcName(int npcId)
        {
            if (npcId <= 0) return "";
            EnsureReflect();
            if (piNpcData != null && miGetNpcName != null)
            {
                try
                {
                    object mgr = piNpcData.GetValue(null, null);
                    if (mgr != null)
                    {
                        string n = miGetNpcName.Invoke(mgr, new object[] { npcId }) as string;
                        if (!string.IsNullOrEmpty(n)) return n.Trim();
                        int baseId = NormalizeNpcId(npcId);
                        if (baseId != npcId && baseId > 0)
                        {
                            n = miGetNpcName.Invoke(mgr, new object[] { baseId }) as string;
                            if (!string.IsNullOrEmpty(n)) return n.Trim();
                        }
                    }
                }
                catch { }
            }
            return "";
        }

        public static string GetNpcBigHead(int npcId)
        {
            if (npcId <= 0) return "";
            EnsureReflect();
            if (piNpcData != null && miGetBigHeadName != null)
            {
                try
                {
                    object mgr = piNpcData.GetValue(null, null);
                    if (mgr != null)
                    {
                        string n = miGetBigHeadName.Invoke(mgr, new object[] { npcId }) as string;
                        if (!string.IsNullOrEmpty(n)) return n.Trim();
                        int baseId = NormalizeNpcId(npcId);
                        if (baseId != npcId && baseId > 0)
                        {
                            n = miGetBigHeadName.Invoke(mgr, new object[] { baseId }) as string;
                            if (!string.IsNullOrEmpty(n)) return n.Trim();
                        }
                    }
                }
                catch { }
            }
            return "";
        }

        public static Texture2D LoadNpcPortrait(int npcId)
        {
            npcId = NormalizeNpcId(npcId);
            if (npcId <= 0) return null;
            Texture2D cached;
            if (portraitCache.TryGetValue(npcId, out cached))
            {
                if (cached != null) return cached;
                portraitCache.Remove(npcId);
            }
            if (portraitMiss.Contains(npcId)) return null;

            EnsureReflect();
            string head = GetNpcBigHead(npcId);
            if (string.IsNullOrEmpty(head)) { portraitMiss.Add(npcId); return null; }

            string key = head.Trim();
            int us = key.IndexOf('_');
            if (us > 0) key = key.Substring(0, us);
            string bigKey = (key.StartsWith("B") || key.StartsWith("b")) ? key : ("B" + key);
            string baseKey = (key.StartsWith("B") || key.StartsWith("b")) && key.Length > 1 ? key.Substring(1) : key;

            Texture2D tex = TryLoadFromBundle(fiBigHeadBundle, "2dtexture/gameui/bighead/" + bigKey);
            if (tex == null) tex = TryLoadFromBundle(fiMapHeadBundle, "2dtexture/gameui/maphead/" + baseKey);
            if (tex != null) { portraitCache[npcId] = tex; return tex; }
            portraitMiss.Add(npcId);
            return null;
        }

        static Texture2D TryLoadFromBundle(FieldInfo f, string assetPath)
        {
            if (f == null || miBundleLoad == null) return null;
            try
            {
                object b = f.GetValue(null);
                if (b == null) return null;
                if (miBundleContains != null)
                {
                    object ok = miBundleContains.Invoke(b, new object[] { assetPath });
                    if (ok is bool && !(bool)ok) return null;
                }
                return miBundleLoad.Invoke(b, new object[] { assetPath }) as Texture2D;
            }
            catch { return null; }
        }

        public static bool IsChestOpenedInSave(string boxId)
        {
            if (string.IsNullOrEmpty(boxId)) return false;
            string cleanBox = boxId.Trim();
            if (cleanBox.Length == 0) return false;
            object ps = GetPlayerStatusInstance();
            if (ps == null || fiTreasureList == null) return false;
            try
            {
                IList list = fiTreasureList.GetValue(ps) as IList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        string entry = list[i] as string;
                        if (!string.IsNullOrEmpty(entry) && string.Equals(entry.Trim(), cleanBox, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool HasCollectionFlag(string flag)
        {
            return HasListFlag(fiCollectionList, flag);
        }

        public static bool HasAnyQuestFlag(string csvFlags)
        {
            if (string.IsNullOrEmpty(csvFlags)) return false;
            string[] toks = csvFlags.Split(',');
            for (int i = 0; i < toks.Length; i++)
            {
                string f = toks[i].Trim();
                if (f.Length == 0) continue;
                if (HasListFlag(fiCollectionList, f) || HasListFlag(fiEventList, f))
                    return true;
            }
            return false;
        }

        static bool HasListFlag(FieldInfo listField, string flag)
        {
            if (string.IsNullOrEmpty(flag)) return false;
            string cleanFlag = flag.Trim();
            if (cleanFlag.Length == 0) return false;
            object ps = GetPlayerStatusInstance();
            if (ps == null || listField == null) return false;
            try
            {
                IList list = listField.GetValue(ps) as IList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        string entry = list[i] as string;
                        if (!string.IsNullOrEmpty(entry) && string.Equals(entry.Trim(), cleanFlag, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static int GetMapPhaseFre()
        {
            object ps = GetPlayerStatusInstance();
            if (ps == null || fiFre == null) return -1;
            try { object v = fiFre.GetValue(ps); return v is int ? (int)v : -1; }
            catch { return -1; }
        }

        public static int GetEventCount()
        {
            object ps = GetPlayerStatusInstance();
            if (ps == null) return 0;
            int total = 0;
            try
            {
                if (fiEventList != null) { IList el = fiEventList.GetValue(ps) as IList; if (el != null) total += el.Count; }
                if (fiCollectionList != null) { IList cl = fiCollectionList.GetValue(ps) as IList; if (cl != null) total += cl.Count; }
            }
            catch { }
            return total;
        }

        public static void CheckSmallGameTools(string gameName, out bool ready, out string statusText)
        {
            ready = true;
            statusText = "工具齐全，可直接游玩";
            object ps = GetPlayerStatusInstance();
            if (ps == null || string.IsNullOrEmpty(gameName)) return;
            try
            {
                if (string.Equals(gameName, "Mining", StringComparison.OrdinalIgnoreCase))
                {
                    int n = InvokeInt(ps, miCheckItemAmount, 100101);
                    ready = n > 0;
                    statusText = ready ? ("已有铲子 ×" + n + "，可直接挖矿") : "缺少铲子（商店购买后方可挖矿）";
                }
                else if (string.Equals(gameName, "Herbs", StringComparison.OrdinalIgnoreCase))
                {
                    int n = InvokeInt(ps, miCheckItemAmount, 100107);
                    ready = n > 0;
                    statusText = ready ? ("已有药锄 ×" + n + "，可直接采药") : "缺少药锄（商店购买后方可采药）";
                }
                else if (string.Equals(gameName, "Hunt", StringComparison.OrdinalIgnoreCase))
                {
                    int arrows = InvokeInt(ps, miCheckItemAmount, 100051);
                    bool bow = InvokeBool(ps, miCheckBow);
                    ready = bow && arrows > 0;
                    if (!bow && arrows <= 0) statusText = "缺少木弓与箭枝";
                    else if (!bow) statusText = "缺少猎弓（商店购买后方可打猎）";
                    else if (arrows <= 0) statusText = "缺少箭枝（商店补充后方可打猎）";
                    else statusText = "已备猎弓与箭枝 ×" + arrows + "，可直接打猎";
                }
                else if (string.Equals(gameName, "Fish", StringComparison.OrdinalIgnoreCase))
                {
                    bool rod = InvokeBool(ps, miCheckRod);
                    bool bait = InvokeBool(ps, miCheckBait);
                    ready = rod && bait;
                    if (!rod && !bait) statusText = "缺少钓竿与鱼饵";
                    else if (!rod) statusText = "缺少钓竿";
                    else if (!bait) statusText = "缺少鱼饵（蚯蚓/红虫）";
                    else statusText = "已备钓竿与鱼饵，可直接钓鱼";
                }
            }
            catch { }
        }

        static int InvokeInt(object target, MethodInfo mi, int arg)
        {
            if (target == null || mi == null) return 0;
            object r = mi.Invoke(target, new object[] { arg });
            return r is int ? (int)r : 0;
        }

        static bool InvokeBool(object target, MethodInfo mi)
        {
            if (target == null || mi == null) return false;
            object r = mi.Invoke(target, null);
            return r is bool && (bool)r;
        }

        // 原生 NavMeshAgent 自动寻路前往指定世界坐标（支持随时点击地面接管）
        public static bool StartAutoWalk(Vector3 targetWorld, out string message)
        {
            message = "";
            EnsureReflect();
            if (tPlayerController == null) { message = "当前场景不支持寻路"; return false; }
            try
            {
                const BindingFlags BFS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                const BindingFlags BFI = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                FieldInfo fiInst = tPlayerController.GetField("m_Instance", BFS);
                object pc = fiInst != null ? fiInst.GetValue(null) : null;
                if (pc == null) { message = "未找到主角控制器"; return false; }

                Component pcComp = pc as Component;
                if (pcComp == null) { message = "主角控制器无效"; return false; }

                FieldInfo fiAgent = tPlayerController.GetField("m_Player", BFI);
                NavMeshAgent agent = fiAgent != null ? fiAgent.GetValue(pc) as NavMeshAgent : pcComp.GetComponent<NavMeshAgent>();
                if (agent == null || !agent.enabled) { message = "当前主角寻路组件未激活"; return false; }

                NavMeshHit hit;
                Vector3 sampleSrc = targetWorld;
                if (!NavMesh.SamplePosition(sampleSrc, out hit, 22f, -1))
                {
                    sampleSrc.y = pcComp.transform.position.y;
                    if (!NavMesh.SamplePosition(sampleSrc, out hit, 35f, -1))
                    {
                        message = "目标附近无可通行路网（可能在室内或城外）";
                        return false;
                    }
                }

                // 同步设置 PlayerController 内部目标字段，确保跑步动画与 OffMeshLink 跳跃正常触发
                FieldInfo fiTarget = tPlayerController.GetField("m_Target", BFI);
                FieldInfo fiDest = tPlayerController.GetField("m_DestinationPosition", BFI);
                FieldInfo fiDist = tPlayerController.GetField("m_fDestinationDistance", BFI);
                FieldInfo fiOldDist = tPlayerController.GetField("m_fOldDestinationDistance", BFI);

                if (fiTarget != null) fiTarget.SetValue(pc, null);
                if (fiOldDist != null) fiOldDist.SetValue(pc, 0f);
                if (fiDest != null) fiDest.SetValue(pc, hit.position);
                if (fiDist != null)
                {
                    Vector3 ppos = pcComp.transform.position;
                    float d2 = Vector2.Distance(new Vector2(hit.position.x, hit.position.z), new Vector2(ppos.x, ppos.z));
                    fiDist.SetValue(pc, d2);
                }

                bool ok = agent.SetDestination(hit.position);
                if (!ok) { message = "寻路路径不可达"; return false; }
                message = "已开始自动寻路前往（点击地面可随时取消）";
                return true;
            }
            catch (Exception e)
            {
                message = "寻路启动失败: " + e.Message;
                return false;
            }
        }

        // 测试辅助：安全切入指定探索场景（先设有效出生坐标，绝不写玩家存档）
        public static bool GoToSceneForTest(string sceneName, Vector3 spawnPos, bool hasPos)
        {
            EnsureReflect();
            if (tGame == null) return false;
            try
            {
                SetGlobalBool("m_bUIDevelop", false);
                SetGlobalBool("m_bUIStart", false);
                if (hasPos)
                {
                    object ps = GetPlayerStatusInstance();
                    if (ps != null && fiTransferPos != null)
                        fiTransferPos.SetValue(ps, spawnPos);
                }
                MethodInfo miLoad = tGame.GetMethod("LoadScene", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (miLoad != null)
                {
                    miLoad.Invoke(null, new object[] { sceneName });
                    return true;
                }
            }
            catch (Exception e) { Log.Line("GoToSceneForTest failed: " + e.Message); }
            return false;
        }

        // 零硬依赖软联动：检查是否已加载 WuxiaCodex 并跳转到对应城市攻略/宝箱页
        public static bool IsCodexAvailable()
        {
            return Util.Find("WuxiaCodex.CodexUI") != null;
        }

        public static bool TryOpenCodex(string uri)
        {
            try
            {
                Type t = Util.Find("WuxiaCodex.CodexUI");
                if (t == null) return false;
                MethodInfo mi = t.GetMethod("Open", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
                if (mi == null) return false;
                mi.Invoke(null, new object[] { uri });
                return true;
            }
            catch { return false; }
        }

        public static void ClearRuntimeCaches()
        {
            portraitCache.Clear();
            portraitMiss.Clear();
        }

        // ---------------------------------------------------------------- 程序化高清 SDF 矢量图标库（64×64）

        public static Texture2D GetIcon(string key)
        {
            Texture2D tex;
            if (icons.TryGetValue(key, out tex) && tex != null) return tex;
            tex = BuildIcon(key);
            icons[key] = tex;
            return tex;
        }

        static Texture2D BuildIcon(string key)
        {
            const int S = 64;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Bilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            float c = (S - 1) * 0.5f;

            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float nx = (x - c) / (S * 0.5f); // -1..1
                    float ny = (y - c) / (S * 0.5f); // -1..1 (top = +1)
                    px[y * S + x] = SampleIconPixel(key, nx, ny);
                }
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        static Color AlphaOver(Color dst, Color src)
        {
            float sa = src.a;
            if (sa <= 0.0001f) return dst;
            float outA = sa + dst.a * (1f - sa);
            if (outA <= 0.0001f) return new Color(0f, 0f, 0f, 0f);
            float r = (src.r * sa + dst.r * dst.a * (1f - sa)) / outA;
            float g = (src.g * sa + dst.g * dst.a * (1f - sa)) / outA;
            float b = (src.b * sa + dst.b * dst.a * (1f - sa)) / outA;
            return new Color(r, g, b, outA);
        }

        static float SdCircle(float x, float y, float cx, float cy, float r)
        {
            float dx = x - cx, dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        static float SdBox(float x, float y, float cx, float cy, float hx, float hy)
        {
            float dx = Mathf.Abs(x - cx) - hx;
            float dy = Mathf.Abs(y - cy) - hy;
            float ox = dx > 0f ? dx : 0f;
            float oy = dy > 0f ? dy : 0f;
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax, pay = py - ay;
            float bax = bx - ax, bay = by - ay;
            float lenSq = bax * bax + bay * bay;
            float h = lenSq > 1e-6f ? Mathf.Clamp01((pax * bax + pay * bay) / lenSq) : 0f;
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        static float Aa(float d) { return Mathf.Clamp01(0.5f - d / 0.065f); }

        static Color BadgeBase(float x, float y, Color fillTop, Color fillBot, Color rim, float radius)
        {
            Color col = new Color(0f, 0f, 0f, 0f);
            float sh = SdCircle(x, y + 0.06f, 0f, 0f, radius + 0.04f);
            float shA = Mathf.Clamp01(1f - Mathf.Max(0f, sh) / 0.14f);
            if (shA > 0f) col = AlphaOver(col, new Color(0f, 0f, 0f, 0.45f * shA * shA));

            float dOuter = SdCircle(x, y, 0f, 0f, radius);
            float aOuter = Aa(dOuter);
            if (aOuter > 0f) col = AlphaOver(col, new Color(rim.r, rim.g, rim.b, aOuter));

            float dInner = SdCircle(x, y, 0f, 0f, radius - 0.11f);
            float aInner = Aa(dInner);
            if (aInner > 0f)
            {
                float t = Mathf.Clamp01((y + radius) / (2f * radius));
                Color g = Color.Lerp(fillBot, fillTop, t);
                col = AlphaOver(col, new Color(g.r, g.g, g.b, aInner));
            }
            return col;
        }

        static Color SampleIconPixel(string key, float x, float y)
        {
            // 1. 主角方向金白箭头（朝 +Y 向上，运行期按主角面朝角旋转）
            if (key == "player")
            {
                Color col = new Color(0f, 0f, 0f, 0f);
                // 柔和青金光晕底圈
                float halo = Mathf.Sqrt(x * x + y * y);
                float hA = Mathf.Clamp01(1f - halo / 0.92f);
                col = AlphaOver(col, new Color(0.98f, 0.88f, 0.46f, 0.32f * hA * hA));

                // 燕尾尖箭头（顶点 (0,0.74)，左翼 (-0.54,-0.56)，尾凹 (0,-0.22)，右翼 (0.54,-0.56)）
                bool insideArrow = false;
                float edgeDist = 1e9f;
                float ax = Mathf.Abs(x);
                // 左/右外斜边 (0, 0.74) -> (0.54, -0.56)
                edgeDist = Mathf.Min(edgeDist, SdSegment(ax, y, 0f, 0.74f, 0.54f, -0.56f));
                // 尾部凹边 (0.54, -0.56) -> (0, -0.22)
                edgeDist = Mathf.Min(edgeDist, SdSegment(ax, y, 0.54f, -0.56f, 0f, -0.22f));
                // 半平面判定
                float sOuter = (ax - 0f) * (-0.56f - 0.74f) - (y - 0.74f) * (0.54f - 0f); // <=0 inside
                float sTail = (ax - 0f) * (-0.56f - (-0.22f)) - (y - (-0.22f)) * (0.54f - 0f); // >=0 above tail
                insideArrow = (sOuter >= 0f && sTail <= 0f);
                float signedD = insideArrow ? -edgeDist : edgeDist;

                float aRim = Aa(signedD - 0.08f);
                if (aRim > 0f) col = AlphaOver(col, new Color(0.10f, 0.14f, 0.18f, 0.95f * aRim));
                float aFill = Aa(signedD + 0.01f);
                if (aFill > 0f)
                {
                    Color f = x < 0f ? new Color(1.00f, 0.97f, 0.82f, 1f) : new Color(0.95f, 0.80f, 0.34f, 1f);
                    col = AlphaOver(col, new Color(f.r, f.g, f.b, aFill));
                }
                return col;
            }

            // 2. 导航目标菱形标（脉冲金菱形）
            if (key == "waypoint")
            {
                Color col = new Color(0f, 0f, 0f, 0f);
                float dDia = Mathf.Abs(x) + Mathf.Abs(y) - 0.68f;
                float aRing = Aa(Mathf.Abs(dDia) - 0.10f);
                float aCore = Aa(Mathf.Abs(x) + Mathf.Abs(y) - 0.32f);
                if (aRing > 0f) col = AlphaOver(col, new Color(1.00f, 0.84f, 0.28f, aRing));
                if (aCore > 0f) col = AlphaOver(col, new Color(1.00f, 0.96f, 0.78f, aCore));
                return col;
            }

            // 3. 焦点脉冲光环
            if (key == "pulse")
            {
                float r = Mathf.Sqrt(x * x + y * y);
                float a = Aa(Mathf.Abs(r - 0.76f) - 0.09f);
                return new Color(1.00f, 0.86f, 0.36f, a);
            }

            // 4. 关键任务人物（鎏金底 + 清晰感叹号）
            if (key == "quest" || key == "quest_hi")
            {
                bool hi = key == "quest_hi";
                Color col = BadgeBase(x, y,
                    hi ? new Color(0.98f, 0.76f, 0.20f, 1f) : new Color(0.86f, 0.66f, 0.22f, 1f),
                    hi ? new Color(0.68f, 0.42f, 0.06f, 1f) : new Color(0.46f, 0.30f, 0.08f, 1f),
                    hi ? new Color(1.00f, 0.95f, 0.70f, 1f) : new Color(0.94f, 0.82f, 0.48f, 1f),
                    0.78f);
                float bar = SdBox(x, y, 0f, 0.16f, 0.11f, 0.30f);
                float dot = SdCircle(x, y, 0f, -0.36f, 0.13f);
                float aGly = Aa(Mathf.Min(bar, dot));
                if (aGly > 0f) col = AlphaOver(col, new Color(0.10f, 0.06f, 0.02f, aGly));
                return col;
            }

            // 5. 商店位置（翡翠青绿底 + 金钱币方孔）
            if (key == "store")
            {
                Color col = BadgeBase(x, y,
                    new Color(0.14f, 0.62f, 0.48f, 1f),
                    new Color(0.06f, 0.32f, 0.26f, 1f),
                    new Color(0.94f, 0.84f, 0.48f, 1f),
                    0.78f);
                float coin = SdCircle(x, y, 0f, 0f, 0.44f);
                float hole = SdBox(x, y, 0f, 0f, 0.15f, 0.15f);
                float ring = Mathf.Max(coin, -hole);
                float aC = Aa(ring);
                if (aC > 0f) col = AlphaOver(col, new Color(0.98f, 0.88f, 0.48f, aC));
                return col;
            }

            // 6. 小游戏触发点（青蓝圆章 + 工具十字/菱星）
            if (key.StartsWith("game_", StringComparison.Ordinal))
            {
                Color top = new Color(0.18f, 0.66f, 0.86f, 1f);
                Color bot = new Color(0.08f, 0.34f, 0.52f, 1f);
                if (key == "game_Mining") { top = new Color(0.76f, 0.56f, 0.28f, 1f); bot = new Color(0.42f, 0.28f, 0.12f, 1f); }
                else if (key == "game_Herbs") { top = new Color(0.28f, 0.74f, 0.36f, 1f); bot = new Color(0.12f, 0.40f, 0.18f, 1f); }
                else if (key == "game_Hunt") { top = new Color(0.84f, 0.38f, 0.28f, 1f); bot = new Color(0.48f, 0.16f, 0.12f, 1f); }
                Color col = BadgeBase(x, y, top, bot, new Color(0.92f, 0.96f, 0.98f, 1f), 0.78f);
                // 清晰双交叉工具/菱形图标
                float d1 = SdSegment(x, y, -0.34f, -0.34f, 0.34f, 0.34f) - 0.08f;
                float d2 = SdSegment(x, y, -0.34f, 0.34f, 0.34f, -0.34f) - 0.08f;
                float a = Aa(Mathf.Min(d1, d2));
                if (a > 0f) col = AlphaOver(col, new Color(0.98f, 0.98f, 0.96f, a));
                return col;
            }

            // 7. 宝箱位置（木箱/高奖亮金/扣道德红点/已开灰）
            if (key.StartsWith("chest", StringComparison.Ordinal))
            {
                bool opened = key == "chest_open";
                bool high = key == "chest_high";
                bool warn = key == "chest_warn";
                Color cTop = opened ? new Color(0.42f, 0.46f, 0.48f, 0.72f)
                    : (high ? new Color(1.00f, 0.84f, 0.26f, 1f) : new Color(0.86f, 0.64f, 0.24f, 1f));
                Color cBot = opened ? new Color(0.24f, 0.27f, 0.30f, 0.72f)
                    : (high ? new Color(0.76f, 0.48f, 0.08f, 1f) : new Color(0.54f, 0.34f, 0.10f, 1f));
                Color rim = opened ? new Color(0.62f, 0.66f, 0.68f, 0.75f)
                    : (warn ? new Color(0.98f, 0.34f, 0.30f, 1f) : new Color(1.00f, 0.94f, 0.72f, 1f));

                Color col = new Color(0f, 0f, 0f, 0f);
                float boxOut = SdBox(x, y, 0f, -0.02f, 0.66f, 0.52f);
                float aOut = Aa(boxOut);
                if (aOut > 0f) col = AlphaOver(col, new Color(rim.r, rim.g, rim.b, rim.a * aOut));

                float boxIn = SdBox(x, y, 0f, -0.02f, 0.54f, 0.40f);
                float aIn = Aa(boxIn);
                if (aIn > 0f)
                {
                    Color g = Color.Lerp(cBot, cTop, Mathf.Clamp01((y + 0.42f) / 0.84f));
                    col = AlphaOver(col, new Color(g.r, g.g, g.b, g.a * aIn));
                }
                // 箱盖中缝与金锁扣
                float seam = SdBox(x, y, 0f, 0.06f, 0.54f, 0.045f);
                float aSeam = Aa(seam);
                if (aSeam > 0f) col = AlphaOver(col, new Color(0.14f, 0.09f, 0.04f, (opened ? 0.5f : 0.9f) * aSeam));
                float lockB = SdBox(x, y, 0f, 0.04f, 0.11f, 0.14f);
                float aLock = Aa(lockB);
                if (aLock > 0f) col = AlphaOver(col, new Color(1.00f, 0.95f, 0.75f, (opened ? 0.5f : 1f) * aLock));
                // 道德警告红点
                if (warn && !opened)
                {
                    float dot = SdCircle(x, y, 0.54f, 0.46f, 0.22f);
                    float aDot = Aa(dot);
                    if (aDot > 0f) col = AlphaOver(col, new Color(0.98f, 0.24f, 0.22f, aDot));
                }
                return col;
            }

            // 8. 快捷路径：场景出入口（青碧箭头） / 同场景渡船传送 / 建筑门户 / 轻功跳点
            if (key == "exit" || key == "warp" || key == "door" || key == "jump")
            {
                Color top = key == "exit" ? new Color(0.18f, 0.84f, 0.82f, 1f)
                    : (key == "warp" ? new Color(0.26f, 0.68f, 0.98f, 1f)
                    : (key == "door" ? new Color(0.32f, 0.56f, 0.60f, 0.95f) : new Color(0.46f, 0.92f, 0.62f, 1f)));
                Color bot = new Color(top.r * 0.45f, top.g * 0.45f, top.b * 0.45f, top.a);
                Color rim = key == "door" ? new Color(0.76f, 0.88f, 0.90f, 0.92f) : new Color(0.90f, 1.00f, 0.98f, 1f);
                Color col = BadgeBase(x, y, top, bot, rim, key == "door" ? 0.68f : 0.78f);

                if (key == "door")
                {
                    // 小拱门轮廓
                    float arch = Mathf.Min(SdBox(x, y, 0f, -0.14f, 0.24f, 0.24f), SdCircle(x, y, 0f, 0.10f, 0.24f));
                    float aArch = Aa(arch);
                    if (aArch > 0f) col = AlphaOver(col, new Color(0.96f, 0.96f, 0.92f, aArch));
                }
                else
                {
                    // 箭头符号（向右上方指）
                    float shaft = SdSegment(x, y, -0.32f, -0.32f, 0.30f, 0.30f) - 0.085f;
                    float h1 = SdSegment(x, y, 0.32f, 0.32f, -0.02f, 0.32f) - 0.08f;
                    float h2 = SdSegment(x, y, 0.32f, 0.32f, 0.32f, -0.02f) - 0.08f;
                    float aArr = Aa(Mathf.Min(shaft, Mathf.Min(h1, h2)));
                    if (aArr > 0f) col = AlphaOver(col, new Color(0.04f, 0.14f, 0.18f, aArr));
                }
                return col;
            }

            // 9. 普通 NPC 小青点
            if (key == "npc_normal")
            {
                return BadgeBase(x, y,
                    new Color(0.60f, 0.80f, 0.84f, 0.90f),
                    new Color(0.32f, 0.50f, 0.56f, 0.90f),
                    new Color(0.90f, 0.96f, 0.96f, 0.85f),
                    0.56f);
            }

            // 10. 默认圆点
            return BadgeBase(x, y,
                new Color(0.88f, 0.78f, 0.48f, 1f),
                new Color(0.55f, 0.44f, 0.22f, 1f),
                Color.white,
                0.70f);
        }
    }
}
