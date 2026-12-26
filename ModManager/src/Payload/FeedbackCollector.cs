// FeedbackCollector.cs - 运行态诊断资源采集、实时只读内存存档快照与 1 帧无遮挡截屏。
//
// 严格遵循：
//   * 模块零耦合约束（Test-Isolation.ps1）：全部通过 ModRegistry.Scan() 与 ModBus 动态发现，
//     绝不硬编码任何非核心 Mod 名称或私有类型/节点名
//   * 存档只读安全：绝不调用 UISaveLoad.SaveData 或 SteamRemoteStorage.FileWrite；
//     实时快照仅在内存中组装 SavePlayerDataNode 并序列化，零篡改玩家任何槽位
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public sealed class SaveSlotEntry
    {
        public string Id;           // "__LIVE__" or file name (e.g. "Save0.Save")
        public string FileName;
        public string DisplayLabel;
        public string ShortLabel;
        public string RealTimeText;
        public string Source;       // "实时内存快照" | "Steam 云存档" | "本地存档"
        public long EstimatedBytes;
        public bool IsLiveSnapshot;
    }

    public sealed class FeedbackCaptureHost : MonoBehaviour
    {
        static FeedbackCaptureHost instance;
        bool busy;

        public static bool IsBusy { get { return instance != null && instance.busy; } }

        static FeedbackCaptureHost EnsureHost()
        {
            if (instance != null) return instance;
            GameObject go = new GameObject("ModManagerFeedbackHost");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<FeedbackCaptureHost>();
            return instance;
        }

        public static bool StartCapture(Action hideUi, Action showUi, Action<byte[], string> done)
        {
            FeedbackCaptureHost h = EnsureHost();
            if (h.busy) return false;
            h.busy = true;
            h.StartCoroutine(h.CaptureRoutine(hideUi, showUi, done));
            return true;
        }

        IEnumerator CaptureRoutine(Action hideUi, Action showUi, Action<byte[], string> done)
        {
            byte[] png = null;
            string err = null;
            bool hidden = false;
            try
            {
                if (hideUi != null) { hideUi(); hidden = true; }
            }
            catch (Exception ex) { err = ex.GetType().Name + ": " + ex.Message; }

            if (err == null)
            {
                yield return null; // 等待 1 帧让界面完全隐去并重绘真实游戏画面
                yield return new WaitForEndOfFrame();

                try
                {
                    int w = Screen.width;
                    int h = Screen.height;
                    if (w > 16 && h > 16)
                    {
                        Texture2D tex = null;
                        try
                        {
                            tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                            tex.Apply(false, false);
                            png = tex.EncodeToPNG();
                        }
                        finally
                        {
                            if (tex != null) UnityEngine.Object.Destroy(tex);
                        }
                    }
                    else
                    {
                        err = "无效屏幕尺寸 " + w + "x" + h;
                    }
                }
                catch (Exception ex)
                {
                    err = ex.GetType().Name + ": " + ex.Message;
                }
            }

            if (hidden && showUi != null)
            {
                try { showUi(); } catch { }
            }
            busy = false;

            if (done != null)
            {
                try { done(png, err); }
                catch (Exception ex) { Errors.Record("feedback capture done", ex); }
            }
        }
    }

    public static class FeedbackCollector
    {
        public static string GameRoot
        {
            get
            {
                try
                {
                    DirectoryInfo p = Directory.GetParent(ModRegistry.ModsDir);
                    if (p != null) return p.FullName;
                }
                catch { }
                return AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        public static string BugReportsDir
        {
            get { return Path.Combine(GameRoot, "BugReports"); }
        }

        // ---------------------------------------------------------------- 实时快捷存档门控与内存快照

        public static bool CanCaptureLiveSnapshot(out string reason)
        {
            reason = null;
            try
            {
                Type tPs = Util.Find("PlayerStatus");
                if (tPs == null) { reason = "游戏主程序未就绪"; return false; }
                object ps = ReadStaticField(tPs, "m_Instance");
                if (ps == null) { reason = "尚未进入游戏存档"; return false; }

                Type tGame = Util.Find("Heluo.Wulin.Game");
                if (tGame != null)
                {
                    object g = Util.GetSingleton(tGame);
                    MethodInfo mLoad = Util.MethodByArity(tGame, "IsLoading", 0);
                    if (g != null && mLoad != null)
                    {
                        object v = mLoad.Invoke(g, null);
                        if (v is bool && (bool)v) { reason = "场景加载中"; return false; }
                    }
                }

                Type tGg = Util.Find("GameGlobal");
                if (tGg != null)
                {
                    if (ReadStaticBool(tGg, "m_bUIStart")) { reason = "当前处于主菜单"; return false; }
                    if (ReadStaticBool(tGg, "m_bMovie")) { reason = "当前处于剧情演出中"; return false; }
                    if (ReadStaticBool(tGg, "m_bBattle")) { reason = "当前处于战斗中"; return false; }
                    if (ReadStaticBool(tGg, "m_bPlayerTalk")) { reason = "当前处于人物对话中"; return false; }
                    if (ReadStaticBool(tGg, "m_bPlayingSmallGame")) { reason = "当前处于小游戏中"; return false; }
                    if (ReadStaticBool(tGg, "m_bChangeDevelopRound")) { reason = "养成回合切换中"; return false; }
                    if (ReadStaticBool(tGg, "m_bUIEnd")) { reason = "当前处于结局画面"; return false; }
                }

                IList forms = ReadField(ps, "m_strcFormName") as IList;
                if (forms != null)
                {
                    for (int i = 0; i < forms.Count; i++)
                    {
                        string fn = forms[i] as string;
                        if (string.IsNullOrEmpty(fn)) continue;
                        if (fn == "cFormModManager") continue;
                        reason = "游戏内其他弹窗(" + fn + ")打开中";
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return false;
            }
        }

        static readonly string[] SaveDirectFields = new string[]
        {
            "m_strPlayerName", "m_strPlayerLastName", "m_PlayerIconID", "m_iMoney", "m_strModelName",
            "m_fTalkRange", "m_fStopRange", "m_fWalkRange",
            "m_iNowTime", "m_fDir", "m_fNowTime",
            "m_iFre", "m_iTalent1ID", "m_iTalent2ID", "m_iTalent3ID",
            "m_iPlayBout", "m_iMonth", "m_iMonthInterval", "m_iYear", "m_iSeason",
            "m_iPhysical", "m_iMood", "m_iPlotRound",
            "m_iAttack", "m_iDefense", "m_iCritical", "m_iDodge", "m_iConter",
            "m_iDefendCritical", "m_iDefendConter",
            "m_iEquipAddReal", "m_iEquipAddWushu", "m_iEquipAddEthics", "m_iEquipAddReputation",
            "m_iEquipAddSavvy", "m_iEquipAddHp", "m_iEquipAddMp", "m_iEquipAddAttack",
            "m_iEquipAddDefense", "m_iEquipAddCritical", "m_iEquipAddDodge", "m_iEquipAddConter",
            "m_iEquipDefendCritical", "m_iEquipDefendConter", "m_iEquipAddBuff",
            "m_PropertyGroupsNodeList", "m_BackpackList", "m_CollectionList",
            "m_QuestList", "m_EventList", "m_TitleIDList", "m_iTitleID", "m_iRoutineID",
            "m_PlayerRoutineNodeList", "m_PlayerNeigongNodeList", "m_iNeigongID",
            "m_DevelopQuestList", "m_LotusBtnIDList", "m_DevelopBtnStatusList",
            "m_YearCourdeNodeList", "m_MartialIDList", "m_AbilityIDList",
            "m_TreasureBoxIDList", "m_StoreDataNodeList",
            "m_iMusicIndex", "m_teamMemberList", "m_TimeQuestList",
            "m_iBattleDifficulty", "m_gGuid", "m_iAutomaticIndex", "m_iAutomaticDIndex"
        };

        public static byte[] BuildLiveSnapshotSaveBytes(out string error)
        {
            error = null;
            string reason;
            if (!CanCaptureLiveSnapshot(out reason))
            {
                error = reason ?? "当前状态不允许创建实时快照";
                return null;
            }
            try
            {
                Type tPs = Util.Find("PlayerStatus");
                Type tGg = Util.Find("GameGlobal");
                Type tNode = Util.Find("SavePlayerDataNode");
                Type tJsonWriter = Util.Find("JsonFx.Json.JsonWriter");
                if (tPs == null || tGg == null || tNode == null || tJsonWriter == null)
                {
                    error = "缺少游戏存档序列化类型";
                    return null;
                }
                object ps = ReadStaticField(tPs, "m_Instance");
                if (ps == null) { error = "PlayerStatus 实例为空"; return null; }

                object node = Activator.CreateInstance(tNode);
                SetField(node, "m_strVersion", ReadStaticField(tGg, "m_strSaveVersion"));

                for (int i = 0; i < SaveDirectFields.Length; i++)
                {
                    string fn = SaveDirectFields[i];
                    SetField(node, fn, ReadField(ps, fn));
                }

                // 大地图时钟：仅读取赋值到 node，不改写 PlayerStatus
                try
                {
                    GameObject wt = GameObject.FindGameObjectWithTag("WorldTime");
                    if (wt != null)
                    {
                        Component sky = wt.GetComponent(Ngui.T("TOD_Sky"));
                        if (sky != null)
                        {
                            object cycle = Ngui.Get(sky, "Cycle");
                            if (cycle != null)
                            {
                                object hr = Ngui.Get(cycle, "Hour");
                                if (hr != null) SetField(node, "m_fNowTime", hr);
                            }
                        }
                    }
                }
                catch { }

                // 场景名与养成中临时数值（只读 cFormDevelop，不修改游戏状态）
                string scene = Application.loadedLevelName ?? "";
                bool isDev = ReadStaticBool(tGg, "m_bUIDevelop");
                if (isDev)
                {
                    scene = "Develop";
                    try
                    {
                        GameObject[] forms = GameObject.FindGameObjectsWithTag("cForm");
                        if (forms != null)
                        {
                            Type tDev = Util.Find("Heluo.Wulin.UI.UIDevelop");
                            for (int i = 0; i < forms.Length; i++)
                            {
                                if (forms[i] != null && forms[i].name == "cFormDevelop" && tDev != null)
                                {
                                    Component dev = forms[i].GetComponent(tDev);
                                    if (dev != null)
                                    {
                                        string[] devKeys = { "m_iMonth", "m_iMonthInterval", "m_iYear", "m_iSeason", "m_iPlotRound", "m_iMood", "m_iPhysical" };
                                        for (int k = 0; k < devKeys.Length; k++)
                                        {
                                            object dv = ReadField(dev, devKeys[k]);
                                            if (dv != null) SetField(node, devKeys[k], dv);
                                        }
                                    }
                                    break;
                                }
                            }
                        }
                    }
                    catch { }
                }
                SetField(node, "m_strSceneName", scene);

                // 主角当前坐标（对齐 UISaveLoad.SaveData 的 M0033 特判）
                try
                {
                    GameObject player = GameObject.FindWithTag("Player");
                    if (player != null)
                    {
                        Vector3 p = player.transform.localPosition;
                        SetField(node, "m_fNowX", p.x);
                        SetField(node, "m_fNowY", p.y);
                        SetField(node, "m_fNowZ", p.z);
                    }
                    if (Application.loadedLevelName == "M0033")
                    {
                        SetField(node, "m_fNowX", 2821.86f);
                        SetField(node, "m_fNowY", 13.6247f);
                        SetField(node, "m_fNowZ", 3101.25f);
                    }
                }
                catch { }

                // 室内环境光
                SetField(node, "m_bInOutSideHouse", ReadStaticBool(tGg, "m_bHouseInside"));
                object ab = ReadStaticField(tGg, "m_InSideAbLi");
                if (ab is Color)
                {
                    Color c = (Color)ab;
                    SetField(node, "m_fInSideAbLi_r", c.r);
                    SetField(node, "m_fInSideAbLi_g", c.g);
                    SetField(node, "m_fInSideAbLi_b", c.b);
                    SetField(node, "m_fInSideAbLi_a", c.a);
                }

                // 已装备道具 ID
                SetField(node, "m_iWeaponsID", ReadEquippedId(ps, "m_WeaponsItemData"));
                SetField(node, "m_iEquipID", ReadEquippedId(ps, "m_EquipItemData"));
                SetField(node, "m_iAccessoriesID", ReadEquippedId(ps, "m_AccessoriesItemData"));

                // NPC 好感度列表
                try
                {
                    Type tGame = Util.Find("Heluo.Wulin.Game");
                    if (tGame != null)
                    {
                        PropertyInfo pNpc = tGame.GetProperty("NpcData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        object npcMgr = pNpc != null ? pNpc.GetValue(null, null) : null;
                        if (npcMgr != null)
                        {
                            MethodInfo mList = npcMgr.GetType().GetMethod("GetNpcFriendlyNodeList", Util.All);
                            if (mList != null)
                                SetField(node, "m_NpcFriendlyNodeList", mList.Invoke(npcMgr, null));
                        }
                    }
                }
                catch { }

                MethodInfo mSer = tJsonWriter.GetMethod("Serialize",
                    BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(object) }, null);
                if (mSer == null) mSer = tJsonWriter.GetMethod("Serialize", Util.All);
                if (mSer == null) { error = "未找到 JsonWriter.Serialize"; return null; }

                string json = mSer.Invoke(null, new object[] { node }) as string;
                if (BugReportCore.IsBlank(json)) { error = "快照序列化结果为空"; return null; }
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                if (bytes.Length > BugReportCore.MaxSaveBytes)
                {
                    error = "实时快照体积超限：" + BugReportCore.FormatSize(bytes.Length);
                    return null;
                }
                return bytes;
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException ?? ex;
                error = inner.GetType().Name + ": " + inner.Message;
                return null;
            }
        }

        static int ReadEquippedId(object ps, string itemFieldName)
        {
            try
            {
                object item = ReadField(ps, itemFieldName);
                if (item == null) return 0;
                object id = ReadField(item, "m_iItemID");
                return id is int ? (int)id : 0;
            }
            catch { return 0; }
        }

        // ---------------------------------------------------------------- Steam 云 / 本地存档枚举与只读读取

        static Type tSteamRemote;
        static MethodInfo mSteamExists, mSteamSize, mSteamRead, mSteamTimestamp;
        static bool steamResolved;

        static void EnsureSteamApi()
        {
            if (steamResolved) return;
            steamResolved = true;
            try
            {
                tSteamRemote = Util.Find("Steamworks.SteamRemoteStorage") ?? Util.Find("SteamRemoteStorage");
                if (tSteamRemote != null)
                {
                    mSteamExists = tSteamRemote.GetMethod("FileExists", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
                    mSteamSize = tSteamRemote.GetMethod("GetFileSize", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
                    mSteamRead = tSteamRemote.GetMethod("FileRead", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string), typeof(byte[]), typeof(int) }, null);
                    mSteamTimestamp = tSteamRemote.GetMethod("GetFileTimestamp", BindingFlags.Public | BindingFlags.Static, null, new Type[] { typeof(string) }, null);
                }
            }
            catch { }
        }

        static bool ProbeSaveFile(string fileName, out string source, out int size, out string fileTimeText)
        {
            source = null;
            size = 0;
            fileTimeText = "";
            EnsureSteamApi();
            if (mSteamExists != null && mSteamSize != null)
            {
                try
                {
                    object ex = mSteamExists.Invoke(null, new object[] { fileName });
                    if (ex is bool && (bool)ex)
                    {
                        object sz = mSteamSize.Invoke(null, new object[] { fileName });
                        if (sz is int && (int)sz > 0)
                        {
                            source = "Steam 云存档";
                            size = (int)sz;
                            if (mSteamTimestamp != null)
                            {
                                try
                                {
                                    object tsObj = mSteamTimestamp.Invoke(null, new object[] { fileName });
                                    long ts = tsObj is long ? (long)tsObj : (tsObj is int ? (long)(int)tsObj : 0L);
                                    if (ts > 0)
                                    {
                                        DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts).ToLocalTime();
                                        fileTimeText = dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                                    }
                                }
                                catch { }
                            }
                            return true;
                        }
                    }
                }
                catch { }
            }

            try
            {
                string local = Path.Combine(Path.Combine(GameRoot, "Config\\SaveData"), fileName);
                if (File.Exists(local))
                {
                    FileInfo fi = new FileInfo(local);
                    if (fi.Length > 0 && fi.Length <= BugReportCore.MaxSaveBytes)
                    {
                        source = "本地存档";
                        size = (int)fi.Length;
                        fileTimeText = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static byte[] ReadExistingSaveBytes(string fileName, out string source, out string error)
        {
            source = null;
            error = null;
            if (BugReportCore.IsBlank(fileName)) { error = "未指定存档文件名"; return null; }

            EnsureSteamApi();
            if (mSteamExists != null && mSteamSize != null && mSteamRead != null)
            {
                try
                {
                    object ex = mSteamExists.Invoke(null, new object[] { fileName });
                    if (ex is bool && (bool)ex)
                    {
                        object szObj = mSteamSize.Invoke(null, new object[] { fileName });
                        int sz = szObj is int ? (int)szObj : 0;
                        if (sz > BugReportCore.MaxSaveBytes)
                        {
                            error = "存档体积过大：" + BugReportCore.FormatSize(sz);
                            return null;
                        }
                        if (sz > 0)
                        {
                            byte[] buf = new byte[sz];
                            object readObj = mSteamRead.Invoke(null, new object[] { fileName, buf, sz });
                            int got = readObj is int ? (int)readObj : sz;
                            if (got > 0 && got < sz)
                            {
                                byte[] trimmed = new byte[got];
                                Buffer.BlockCopy(buf, 0, trimmed, 0, got);
                                buf = trimmed;
                            }
                            if (got > 0)
                            {
                                source = "Steam 云存档";
                                return buf;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    error = "Steam 云存档读取失败：" + ex.Message;
                }
            }

            try
            {
                string local = Path.Combine(Path.Combine(GameRoot, "Config\\SaveData"), fileName);
                if (File.Exists(local))
                {
                    FileInfo fi = new FileInfo(local);
                    if (fi.Length > BugReportCore.MaxSaveBytes)
                    {
                        error = "本地存档体积过大：" + BugReportCore.FormatSize(fi.Length);
                        return null;
                    }
                    source = "本地存档";
                    return File.ReadAllBytes(local);
                }
            }
            catch (Exception ex)
            {
                error = "本地存档读取失败：" + ex.Message;
                return null;
            }

            if (error == null) error = "未找到存档：" + fileName;
            return null;
        }

        public static List<SaveSlotEntry> ListAvailableSaves(out string liveUnavailableReason)
        {
            List<SaveSlotEntry> list = new List<SaveSlotEntry>();
            if (CanCaptureLiveSnapshot(out liveUnavailableReason))
            {
                SaveSlotEntry live = new SaveSlotEntry();
                live.Id = "__LIVE__";
                live.FileName = "LiveSnapshot.Save";
                live.Source = "实时内存快照";
                live.IsLiveSnapshot = true;
                live.EstimatedBytes = 180 * 1024;
                live.RealTimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                live.DisplayLabel = "★ 实时临时存档快照（仅打包 · 不覆盖任何真实存档）";
                live.ShortLabel = live.DisplayLabel;
                list.Add(live);
            }

            object ps = null;
            IList manualTitles = null, autoTitles = null, autoDTitles = null;
            try
            {
                Type tPs = Util.Find("PlayerStatus");
                ps = tPs != null ? ReadStaticField(tPs, "m_Instance") : null;
                if (ps != null)
                {
                    manualTitles = ReadField(ps, "m_ManuallySaveTitleList") as IList;
                    autoTitles = ReadField(ps, "m_AutomaticSaveTitleList") as IList;
                    autoDTitles = ReadField(ps, "m_AutomaticDSaveTitleList") as IList;
                }
            }
            catch { }

            AddSlotRange(list, "Save", ".Save", "手动槽 ", 1, 20, manualTitles);
            AddSlotRange(list, "AutomaticSave", ".Save", "自动槽 ", 1, 10, autoTitles);
            AddSlotRange(list, "AutomaticDSave", ".Save", "养成自动 ", 1, 10, autoDTitles);
            return list;
        }

        static void AddSlotRange(List<SaveSlotEntry> list, string prefix, string ext, string labelPrefix,
            int displayBase, int count, IList titles)
        {
            for (int i = 0; i < count; i++)
            {
                string fn = prefix + i + ext;
                string src;
                int sz;
                string fileTimeText;
                if (!ProbeSaveFile(fn, out src, out sz, out fileTimeText)) continue;

                SaveSlotEntry e = new SaveSlotEntry();
                e.Id = fn;
                e.FileName = fn;
                e.Source = src;
                e.EstimatedBytes = sz;
                string metaRealTime;
                string meta = FormatSaveTitleMeta(titles, i, out metaRealTime);
                e.RealTimeText = !string.IsNullOrEmpty(metaRealTime) ? metaRealTime : (fileTimeText ?? "");
                string srcShort = src == "Steam 云存档" ? "Steam云" : "本地";
                e.ShortLabel = labelPrefix + (i + displayBase) + (meta.Length > 0 ? " · " + meta : "") + " [" + srcShort + "]";
                e.DisplayLabel = labelPrefix + (i + displayBase) +
                    (meta.Length > 0 ? " · " + meta : "") +
                    (e.RealTimeText.Length > 0 ? " · " + e.RealTimeText : "") +
                    " [" + srcShort + "]";
                list.Add(e);
            }
        }

        static string CleanMeta(object raw)
        {
            string s = raw as string;
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r", "").Replace("\n", "").Trim();
        }

        static string FormatSaveTitleMeta(IList titles, int idx, out string realTimeText)
        {
            realTimeText = "";
            if (titles == null || idx < 0 || idx >= titles.Count) return "";
            try
            {
                object node = titles[idx];
                if (node == null) return "";
                object have = ReadField(node, "m_bHaveData");
                if (have is bool && !(bool)have) return "";
                string yr = CleanMeta(ReadField(node, "m_strYear"));
                string mo = CleanMeta(ReadField(node, "m_strMonth"));
                string tm = CleanMeta(ReadField(node, "m_strTime"));
                string pl = CleanMeta(ReadField(node, "m_strPlaceName"));
                string name = CleanMeta(ReadField(node, "m_strPlayerName"));
                string ty = CleanMeta(ReadField(node, "m_strTrueYear")).Replace('/', '-');
                string tt = CleanMeta(ReadField(node, "m_strTrueTime")).Replace('：', ':');

                if (ty.Length > 0 && tt.Length > 0) realTimeText = ty + " " + tt;
                else if (ty.Length > 0) realTimeText = ty;
                else if (tt.Length > 0) realTimeText = tt;

                StringBuilder sb = new StringBuilder();
                if (name.Length > 0) sb.Append(name);
                if (yr.Length > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append("第").Append(yr).Append("年"); }
                if (mo.Length > 0) sb.Append(mo);
                else if (tm.Length > 0) { if (sb.Length > 0) sb.Append(' '); sb.Append(tm); }
                if (pl.Length > 0 && sb.Length < 22) { if (sb.Length > 0) sb.Append('·'); sb.Append(pl); }
                return sb.ToString();
            }
            catch { return ""; }
        }

        // ---------------------------------------------------------------- 清单预估与正式打包

        public static List<BugFileSpec> BuildPreview(BugReportInput input)
        {
            BugReportInput cfg = input ?? new BugReportInput();
            List<BugFileSpec> list = new List<BugFileSpec>();

            // 汇总文件始终包含
            list.Add(MakeStubSpec("ISSUE_REPORT.md", "汇总", 3 * 1024, "Issue Markdown 模板"));
            list.Add(MakeStubSpec("report.json", "汇总", 4 * 1024, "结构化诊断索引"));

            if (cfg.IncludeEnv)
            {
                list.Add(MakeStubSpec("env/system_info.txt", "系统配置", 3 * 1024, "硬件/VAS/画质/摄像机"));
                AddIfFileExists(list, "env/TaleOfWuxia.ini", "系统配置",
                    Path.Combine(GameRoot, "launch\\TaleOfWuxia.ini"), 64 * 1024);
            }

            if (cfg.IncludeConfigs)
            {
                list.Add(MakeStubSpec("configs/mod_inventory.txt", "Mod 配置", 3 * 1024, "全部 Mod 清单与运行态"));
                AddIfFileExists(list, "configs/mods.txt", "Mod 配置", Path.Combine(ModRegistry.ModsDir, "mods.txt"), 64 * 1024);
                AddIfFileExists(list, "configs/manager.txt", "Mod 配置", Path.Combine(ModRegistry.ModsDir, "manager.txt"), 64 * 1024);
                AddIfFileExists(list, "configs/hotkeys.txt", "Mod 配置", Path.Combine(ModRegistry.ModsDir, "hotkeys.txt"), 64 * 1024);
                AddIfFileExists(list, "configs/datamerge.txt", "Mod 配置", Path.Combine(ModRegistry.ModsDir, "datamerge.txt"), 64 * 1024);

                List<ModRecord> mods = ModRegistry.Scan();
                for (int i = 0; i < mods.Count; i++)
                {
                    ModRecord m = mods[i];
                    AddIfFileExists(list, "configs/mods/" + m.Folder + "/modinfo.txt", "Mod 配置",
                        Path.Combine(m.Root, "modinfo.txt"), 32 * 1024);
                    AddIfFileExists(list, "configs/mods/" + m.Folder + "/config.txt", "Mod 配置",
                        Path.Combine(m.Root, "config.txt"), 64 * 1024);
                    AddIfFileExists(list, "configs/mods/" + m.Folder + "/datamod.txt", "Mod 配置",
                        Path.Combine(m.Root, "datamod.txt"), 32 * 1024);
                }

                Dictionary<string, string> busDiag = ModBus.CollectDiagnostics(16384);
                if (busDiag.Count > 0)
                    list.Add(MakeStubSpec("configs/bus_diagnostics.txt", "Mod 配置", busDiag.Count * 1024, "ModBus 运行态摘要"));
            }

            if (cfg.IncludeLogs)
            {
                AddIfFileExists(list, "logs/native_status.txt", "运行日志",
                    Path.Combine(ModRegistry.ModsDir, "Common\\logs\\native.txt"), 4096);
                AddIfFileExists(list, "logs/mod_host.log", "运行日志",
                    Path.Combine(GameRoot, "Mod.host.log"), 64 * 1024);
                AddIfFileExists(list, "logs/unity_output_log.txt", "运行日志",
                    Path.Combine(GameRoot, "wuxia_Data\\output_log.txt"), BugReportCore.MaxUnityLogBytes);

                List<ModRecord> mods = ModRegistry.Scan();
                for (int i = 0; i < mods.Count; i++)
                {
                    ModRecord m = mods[i];
                    AddIfFileExists(list, "logs/mods/" + m.Folder + "/errors.log", "运行日志",
                        Path.Combine(m.Root, "logs\\errors.log"), BugReportCore.MaxErrorLogBytes);
                    AddIfFileExists(list, "logs/mods/" + m.Folder + "/mod.log", "运行日志",
                        Path.Combine(m.Root, "logs\\mod.log"), BugReportCore.MaxModLogBytes);
                }
            }

            if (cfg.IncludeStateSummary)
            {
                list.Add(MakeStubSpec("save/runtime_state.json", "存档状态摘要", 4 * 1024, "只读游戏现场/任务与事件 ID"));
                list.Add(MakeStubSpec("save/save_slots.txt", "存档状态摘要", 2 * 1024, "存档槽位目录（不含正文）"));
            }

            if (cfg.IncludeScreenshot)
            {
                list.Add(MakeStubSpec("screenshots/game_capture.png", "游戏截图", 450 * 1024, "隐藏管理器 1 帧抓取当前画面"));
                if (!BugReportCore.IsBlank(cfg.AttachedImagePath) && File.Exists(cfg.AttachedImagePath))
                {
                    string safeImg = Path.GetFileName(cfg.AttachedImagePath);
                    AddIfFileExists(list, "screenshots/attached_" + safeImg, "附加图片",
                        cfg.AttachedImagePath, BugReportCore.MaxAttachedImageBytes);
                }
            }

            if (cfg.IncludeRawSave && !BugReportCore.IsBlank(cfg.SelectedSaveId))
            {
                if (cfg.SelectedSaveId == "__LIVE__")
                {
                    list.Add(MakeStubSpec("save/LiveSnapshot.Save", "原始存档(.Save)", 180 * 1024, "临时内存快照（不覆盖真实存档）"));
                }
                else
                {
                    string src;
                    int sz;
                    string ftime;
                    if (ProbeSaveFile(cfg.SelectedSaveId, out src, out sz, out ftime))
                        list.Add(MakeStubSpec("save/" + cfg.SelectedSaveId, "原始存档(.Save)", sz, src));
                }
            }

            return list;
        }

        public static BugPackResult ExecutePack(BugReportInput input, byte[] capturedScreenshotPng)
        {
            BugReportInput cfg = input ?? new BugReportInput();
            List<BugFileSpec> specs = new List<BugFileSpec>();
            List<string> warnings = new List<string>();
            string envBrief = "";
            string modSummaryTable = "";
            string errorExcerpt = "";
            List<string[]> modJsonRows = new List<string[]>();

            try
            {
                List<ModRecord> mods = ModRegistry.Scan();
                envBrief = BuildEnvBrief();
                modSummaryTable = BuildModSummaryTable(mods, modJsonRows);

                if (cfg.IncludeEnv)
                {
                    specs.Add(MakeTextSpec("env/system_info.txt", "系统配置", BuildSystemInfoFull(), true));
                    TryReadTextSpec(specs, "env/TaleOfWuxia.ini", "系统配置",
                        Path.Combine(GameRoot, "launch\\TaleOfWuxia.ini"), 64 * 1024, true, warnings);
                }

                if (cfg.IncludeConfigs)
                {
                    specs.Add(MakeTextSpec("configs/mod_inventory.txt", "Mod 配置", BuildModInventoryFull(mods), true));
                    TryReadTextSpec(specs, "configs/mods.txt", "Mod 配置",
                        Path.Combine(ModRegistry.ModsDir, "mods.txt"), 128 * 1024, true, warnings);
                    TryReadTextSpec(specs, "configs/manager.txt", "Mod 配置",
                        Path.Combine(ModRegistry.ModsDir, "manager.txt"), 128 * 1024, true, warnings);
                    TryReadTextSpec(specs, "configs/hotkeys.txt", "Mod 配置",
                        Path.Combine(ModRegistry.ModsDir, "hotkeys.txt"), 128 * 1024, true, warnings);
                    TryReadTextSpec(specs, "configs/datamerge.txt", "Mod 配置",
                        Path.Combine(ModRegistry.ModsDir, "datamerge.txt"), 128 * 1024, true, warnings);

                    for (int i = 0; i < mods.Count; i++)
                    {
                        ModRecord m = mods[i];
                        TryReadTextSpec(specs, "configs/mods/" + m.Folder + "/modinfo.txt", "Mod 配置",
                            Path.Combine(m.Root, "modinfo.txt"), 32 * 1024, true, warnings);
                        TryReadTextSpec(specs, "configs/mods/" + m.Folder + "/config.txt", "Mod 配置",
                            Path.Combine(m.Root, "config.txt"), 64 * 1024, true, warnings);
                        TryReadTextSpec(specs, "configs/mods/" + m.Folder + "/datamod.txt", "Mod 配置",
                            Path.Combine(m.Root, "datamod.txt"), 32 * 1024, true, warnings);
                    }

                    Dictionary<string, string> busDiag = ModBus.CollectDiagnostics(16384);
                    if (busDiag.Count > 0)
                    {
                        StringBuilder bsb = new StringBuilder();
                        foreach (KeyValuePair<string, string> kv in busDiag)
                        {
                            bsb.Append("=== ").Append(kv.Key).AppendLine(" ===");
                            bsb.AppendLine(kv.Value);
                            bsb.AppendLine();
                        }
                        specs.Add(MakeTextSpec("configs/bus_diagnostics.txt", "Mod 配置", bsb.ToString(), true));
                    }
                }

                if (cfg.IncludeLogs)
                {
                    StringBuilder nsb = new StringBuilder();
                    string commonNative = Path.Combine(ModRegistry.ModsDir, "Common\\logs\\native.txt");
                    nsb.Append("Common\t").AppendLine(ReadNativeDecoded(commonNative));
                    for (int i = 0; i < mods.Count; i++)
                    {
                        string np = Path.Combine(mods[i].Root, "logs\\native.txt");
                        if (File.Exists(np))
                            nsb.Append(mods[i].Folder).Append('\t').AppendLine(ReadNativeDecoded(np));
                    }
                    specs.Add(MakeTextSpec("logs/native_status.txt", "运行日志", nsb.ToString(), true));

                    TryReadTextSpec(specs, "logs/mod_host.log", "运行日志",
                        Path.Combine(GameRoot, "Mod.host.log"), 64 * 1024, true, warnings);
                    TryReadTextSpec(specs, "logs/unity_output_log.txt", "运行日志",
                        Path.Combine(GameRoot, "wuxia_Data\\output_log.txt"), BugReportCore.MaxUnityLogBytes, true, warnings);

                    for (int i = 0; i < mods.Count; i++)
                    {
                        ModRecord m = mods[i];
                        string ep = Path.Combine(m.Root, "logs\\errors.log");
                        if (File.Exists(ep))
                        {
                            string errTxt = TryReadTextSpec(specs, "logs/mods/" + m.Folder + "/errors.log", "运行日志",
                                ep, BugReportCore.MaxErrorLogBytes, true, warnings);
                            bool isTarget = string.Equals(m.Folder, cfg.ModFolder, StringComparison.OrdinalIgnoreCase);
                            if (!BugReportCore.IsBlank(errTxt) && (isTarget || BugReportCore.IsBlank(errorExcerpt)))
                            {
                                string header = "[" + m.Folder + "/errors.log]\n";
                                errorExcerpt = header + (errTxt.Length > 1000 ? errTxt.Substring(errTxt.Length - 1000) : errTxt);
                            }
                        }
                        TryReadTextSpec(specs, "logs/mods/" + m.Folder + "/mod.log", "运行日志",
                            Path.Combine(m.Root, "logs\\mod.log"), BugReportCore.MaxModLogBytes, true, warnings);
                    }
                }

                if (cfg.IncludeStateSummary)
                {
                    specs.Add(MakeTextSpec("save/runtime_state.json", "存档状态摘要", BuildRuntimeStateJson(), true));
                    specs.Add(MakeTextSpec("save/save_slots.txt", "存档状态摘要", BuildSaveSlotsListing(), true));
                }

                if (cfg.IncludeScreenshot)
                {
                    if (capturedScreenshotPng != null && capturedScreenshotPng.Length > 0)
                    {
                        specs.Add(MakeBytesSpec("screenshots/game_capture.png", "游戏截图", capturedScreenshotPng, false, true));
                    }
                    else
                    {
                        warnings.Add("未能抓取当前游戏画面截图（可能处于不可抓图帧）");
                    }

                    if (!BugReportCore.IsBlank(cfg.AttachedImagePath))
                    {
                        TryReadAttachedImage(specs, cfg.AttachedImagePath, warnings);
                    }
                }

                if (cfg.IncludeRawSave)
                {
                    if (BugReportCore.IsBlank(cfg.SelectedSaveId))
                    {
                        warnings.Add("已勾选原始存档但未选择存档槽位");
                    }
                    else if (cfg.SelectedSaveId == "__LIVE__")
                    {
                        string liveErr;
                        byte[] liveBytes = BuildLiveSnapshotSaveBytes(out liveErr);
                        if (liveBytes != null && liveBytes.Length > 0)
                        {
                            specs.Add(MakeBytesSpec("save/LiveSnapshot.Save", "原始存档(.Save)", liveBytes, false, false));
                        }
                        else
                        {
                            warnings.Add("实时快捷存档快照未生成：" + (liveErr ?? "未知原因"));
                        }
                    }
                    else
                    {
                        string saveSrc, saveErr;
                        byte[] saveBytes = ReadExistingSaveBytes(cfg.SelectedSaveId, out saveSrc, out saveErr);
                        if (saveBytes != null && saveBytes.Length > 0)
                        {
                            specs.Add(MakeBytesSpec("save/" + cfg.SelectedSaveId, "原始存档(.Save)", saveBytes, false, false));
                        }
                        else
                        {
                            warnings.Add("读取原始存档失败（" + cfg.SelectedSaveId + "）：" + (saveErr ?? "空文件"));
                        }
                    }
                }

                Directory.CreateDirectory(BugReportsDir);
                string zipName = "WuXiaMods-BugReport-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip";
                string zipPath = Path.Combine(BugReportsDir, zipName);

                // 估算压缩前体积并在 ISSUE_REPORT.md 中使用同一套文件列表
                long approxRaw = 0;
                for (int i = 0; i < specs.Count; i++) approxRaw += specs[i].EstimatedBytes;
                string md = BugReportCore.BuildIssueMarkdown(cfg, envBrief, modSummaryTable, errorExcerpt, specs, zipName, approxRaw);
                string json = BugReportCore.BuildReportJson(cfg, envBrief, modJsonRows, specs, warnings, zipName);

                string userProf = "";
                try { userProf = Environment.GetEnvironmentVariable("USERPROFILE") ?? ""; } catch { }
                string userName = "";
                try { userName = Environment.UserName ?? ""; } catch { }
                string machine = "";
                try { machine = Environment.MachineName ?? ""; } catch { }

                BugPackResult result = BugReportCore.PackBundle(zipPath, cfg, specs, md, json, warnings,
                    GameRoot, userProf, userName, machine);
                if (result.Ok)
                {
                    // 用真实压缩包大小重写 Issue Markdown 文本以供玩家复制粘贴（保持与打包前一致清单）
                    string finalMd = BugReportCore.BuildIssueMarkdown(cfg, envBrief, modSummaryTable,
                        cfg.RedactPrivacy ? BugReportCore.RedactText(errorExcerpt, GameRoot, userProf, userName, machine) : errorExcerpt,
                        specs, zipName, result.ZipBytes);
                    if (cfg.RedactPrivacy)
                        finalMd = BugReportCore.RedactText(finalMd, GameRoot, userProf, userName, machine);
                    result.IssueMarkdown = finalMd;
                    bool urlTrunc;
                    result.GitHubUrl = BugReportCore.BuildGitHubIssueUrl(cfg, finalMd,
                        cfg.RedactPrivacy ? BugReportCore.RedactText(envBrief, GameRoot, userProf, userName, machine) : envBrief,
                        out urlTrunc);
                    result.UrlTruncated = urlTrunc;
                }
                return result;
            }
            catch (Exception ex)
            {
                BugPackResult failRes = new BugPackResult();
                failRes.Ok = false;
                failRes.Error = ex.GetType().Name + ": " + ex.Message;
                return failRes;
            }
        }

        // ---------------------------------------------------------------- 环境与状态正文构建

        public static string BuildEnvBrief()
        {
            string gv = ModRegistry.GameVersion() ?? "?";
            string sv = "";
            string lang = "";
            try
            {
                Type tGg = Util.Find("GameGlobal");
                if (tGg != null)
                {
                    sv = (ReadStaticField(tGg, "m_strSaveVersion") as string) ?? "";
                    object l = ReadStaticField(tGg, "m_iLanguage");
                    if (l != null) lang = l.ToString();
                }
            }
            catch { }

            string memText = "";
            try
            {
                MemProbe.Poll(true);
                memText = MemProbe.Summary();
            }
            catch { }

            string scene = Application.loadedLevelName ?? "?";
            string res = Screen.width + "x" + Screen.height + (Screen.fullScreen ? " 全屏" : " 窗口化");
            StringBuilder sb = new StringBuilder();
            sb.Append("- **游戏版本**：`").Append(gv).Append("`");
            if (sv.Length > 0) sb.Append(" (存档版本 `").Append(sv).Append("`)");
            if (lang.Length > 0) sb.Append(" · 语言=").Append(lang);
            sb.AppendLine();
            sb.Append("- **显示与场景**：").Append(res).Append(" · 当前场景 `").Append(scene).AppendLine("`");
            sb.Append("- **硬件与内存**：").Append(SystemInfo.graphicsDeviceName ?? "?").Append(" (VRAM ")
              .Append(SystemInfo.graphicsMemorySize).Append(" MB) · ").Append(SystemInfo.operatingSystem ?? "?");
            if (memText.Length > 0) sb.Append(" · ").Append(memText);
            sb.AppendLine();
            return sb.ToString();
        }

        static string BuildSystemInfoFull()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== Hardware & OS ===");
            sb.AppendLine("OS: " + SystemInfo.operatingSystem);
            sb.AppendLine("CPU: " + SystemInfo.processorType + " (" + SystemInfo.processorCount + " cores)");
            sb.AppendLine("SystemMemoryMB: " + SystemInfo.systemMemorySize);
            sb.AppendLine("GPU: " + SystemInfo.graphicsDeviceName + " | Vendor=" + SystemInfo.graphicsDeviceVendor + " | Version=" + SystemInfo.graphicsDeviceVersion);
            sb.AppendLine("VRAM_MB: " + SystemInfo.graphicsMemorySize + " | ShaderLevel=" + SystemInfo.graphicsShaderLevel);
            sb.AppendLine();

            sb.AppendLine("=== Memory / 32-bit VAS ===");
            try
            {
                MemHeadroom hr = MemProbe.Poll(true);
                sb.AppendLine(MemProbe.Summary());
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "UsedVasMB={0} AvailVasMB={1} TotalVasMB={2} AvailPhysMB={3} TotalPhysMB={4} Tier={5}\r\n",
                    MemProbe.UsedVasMB, MemProbe.AvailVasMB, MemProbe.TotalVasMB,
                    MemProbe.AvailPhysMB, MemProbe.TotalPhysMB, MemProbe.HeadroomCn(hr));
            }
            catch (Exception ex) { sb.AppendLine("MemProbe error: " + ex.Message); }
            sb.AppendLine();

            sb.AppendLine("=== Screen & Quality ===");
            sb.AppendLine("Screen: " + Screen.width + "x" + Screen.height + " fullScreen=" + Screen.fullScreen +
                          " dpi=" + Screen.dpi + " targetFrameRate=" + Application.targetFrameRate);
            sb.AppendLine("UnityVersion: " + Application.unityVersion + " | LoadedScene: " + Application.loadedLevelName);
            try
            {
                sb.AppendLine("QualityLevel: " + QualitySettings.GetQualityLevel() + " | vSyncCount=" + QualitySettings.vSyncCount +
                              " | AA=" + QualitySettings.antiAliasing + " | masterTextureLimit=" + QualitySettings.masterTextureLimit +
                              " | shadowDistance=" + QualitySettings.shadowDistance + " | particleRaycastBudget=" + QualitySettings.particleRaycastBudget);
            }
            catch { }
            sb.AppendLine();

            sb.AppendLine("=== GameGlobal Flags ===");
            try
            {
                Type tGg = Util.Find("GameGlobal");
                if (tGg != null)
                {
                    string[] ggKeys = { "m_strVersion", "m_strSaveVersion", "m_iLanguage", "m_bSSAO", "m_bToneMapping",
                        "m_bUIStart", "m_bBattle", "m_bMovie", "m_bPlayerTalk", "m_bUIDevelop", "m_bCFormOpen", "m_bHouseInside" };
                    for (int i = 0; i < ggKeys.Length; i++)
                        sb.AppendLine(ggKeys[i] + " = " + (ReadStaticField(tGg, ggKeys[i]) ?? "null"));
                }
            }
            catch { }
            sb.AppendLine();

            sb.AppendLine("=== Active Cameras ===");
            try
            {
                Camera[] cams = Camera.allCameras;
                if (cams != null)
                {
                    for (int i = 0; i < cams.Length; i++)
                    {
                        Camera c = cams[i];
                        if (c == null) continue;
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "Camera[{0}] name={1} enabled={2} depth={3} far={4:F1} near={5:F2} rect={6} cullingMask=0x{7:X8}\r\n",
                            i, c.name, c.enabled, c.depth, c.farClipPlane, c.nearClipPlane, c.rect, c.cullingMask);
                    }
                }
            }
            catch { }
            return sb.ToString();
        }

        static string BuildModSummaryTable(List<ModRecord> mods, List<string[]> jsonRows)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("| # | 文件夹 | 名称 | 来源 | 类型 | 状态 | 优先级 |");
            sb.AppendLine("|---|---|---|---|---|---|---|");
            for (int i = 0; i < mods.Count; i++)
            {
                ModRecord m = mods[i];
                string org = m.Origin == "third_party" ? "三方" : "内置";
                sb.Append("| ").Append(m.Order >= 0 ? (m.Order + 1).ToString() : "-")
                  .Append(" | `").Append(m.Folder).Append('`')
                  .Append(" | ").Append(m.Name)
                  .Append(m.Version.Length > 0 ? (" v" + m.Version) : "")
                  .Append(" | ").Append(org)
                  .Append(" | ").Append(m.Kind)
                  .Append(" | ").Append(m.StatusCn)
                  .Append(" | ").Append(m.Priority).AppendLine(" |");
                if (jsonRows != null)
                    jsonRows.Add(new string[] { m.Folder, m.Name, m.Version, m.Origin, m.Kind, m.Status });
            }
            return sb.ToString();
        }

        static string BuildModInventoryFull(List<ModRecord> mods)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("GameVersion: " + (ModRegistry.GameVersion() ?? "?"));
            sb.AppendLine("TotalMods: " + mods.Count);
            sb.AppendLine();
            for (int i = 0; i < mods.Count; i++)
            {
                ModRecord m = mods[i];
                long dllBytes = 0;
                string dllTime = "-";
                try
                {
                    if (!string.IsNullOrEmpty(m.Dll))
                    {
                        string dp = Path.Combine(ModRegistry.ModsDir, m.Dll);
                        if (File.Exists(dp))
                        {
                            FileInfo fi = new FileInfo(dp);
                            dllBytes = fi.Length;
                            dllTime = fi.LastWriteTimeUtc.ToString("yyyy-MM-dd HH:mm:ssZ", CultureInfo.InvariantCulture);
                        }
                    }
                }
                catch { }
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "[{0}] {1} | name={2} | ver={3} | origin={4} | kind={5} | enabled={6} | status={7} | loaded={8} | prio={9} | phase={10} | dll={11} bytes ({12})\r\n",
                    m.Order >= 0 ? (m.Order + 1).ToString() : "-",
                    m.Folder, m.Name, m.Version, m.Origin, m.Kind, m.Enabled, m.Status, m.Loaded,
                    m.Priority, m.LoadPhase, dllBytes, dllTime);
            }
            return sb.ToString();
        }

        static string BuildRuntimeStateJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.Append("  \"scene\": ").Append(BugReportCore.JsonStr(Application.loadedLevelName ?? "")).AppendLine(",");
            Type tGg = Util.Find("GameGlobal");
            sb.Append("  \"game_version\": ").Append(BugReportCore.JsonStr((tGg != null ? ReadStaticField(tGg, "m_strVersion") as string : null) ?? "")).AppendLine(",");
            sb.Append("  \"save_version\": ").Append(BugReportCore.JsonStr((tGg != null ? ReadStaticField(tGg, "m_strSaveVersion") as string : null) ?? "")).AppendLine(",");
            sb.Append("  \"in_develop\": ").Append(tGg != null && ReadStaticBool(tGg, "m_bUIDevelop") ? "true" : "false").AppendLine(",");
            sb.Append("  \"in_battle\": ").Append(tGg != null && ReadStaticBool(tGg, "m_bBattle") ? "true" : "false").AppendLine(",");
            sb.Append("  \"in_movie\": ").Append(tGg != null && ReadStaticBool(tGg, "m_bMovie") ? "true" : "false").AppendLine(",");
            sb.Append("  \"in_talk\": ").Append(tGg != null && ReadStaticBool(tGg, "m_bPlayerTalk") ? "true" : "false").AppendLine(",");
            sb.Append("  \"in_small_game\": ").Append(tGg != null && ReadStaticBool(tGg, "m_bPlayingSmallGame") ? "true" : "false").AppendLine(",");
            sb.Append("  \"in_house_inside\": ").Append(tGg != null && ReadStaticBool(tGg, "m_bHouseInside") ? "true" : "false").AppendLine(",");

            Type tPs = Util.Find("PlayerStatus");
            object ps = tPs != null ? ReadStaticField(tPs, "m_Instance") : null;
            sb.Append("  \"has_player_status\": ").Append(ps != null ? "true" : "false").AppendLine(",");

            if (ps != null)
            {
                AppendJsonInt(sb, "year", ReadField(ps, "m_iYear"));
                AppendJsonInt(sb, "month", ReadField(ps, "m_iMonth"));
                AppendJsonInt(sb, "month_interval", ReadField(ps, "m_iMonthInterval"));
                AppendJsonInt(sb, "play_bout", ReadField(ps, "m_iPlayBout"));
                AppendJsonInt(sb, "now_time", ReadField(ps, "m_iNowTime"));
                AppendJsonInt(sb, "money", ReadField(ps, "m_iMoney"));
                AppendJsonInt(sb, "battle_difficulty", ReadField(ps, "m_iBattleDifficulty"));

                try
                {
                    GameObject player = GameObject.FindWithTag("Player");
                    if (player != null)
                    {
                        Vector3 p = player.transform.localPosition;
                        sb.AppendFormat(CultureInfo.InvariantCulture, "  \"player_pos\": [{0:F2}, {1:F2}, {2:F2}],\r\n", p.x, p.y, p.z);
                    }
                }
                catch { }

                AppendJsonStringList(sb, "open_forms", ReadField(ps, "m_strcFormName") as IList);
                AppendJsonCountAndIds(sb, "quests", ReadField(ps, "m_QuestList") as IList, "m_strQuestID");
                AppendJsonCountAndIds(sb, "events", ReadField(ps, "m_EventList") as IList, "m_iEventID");
                AppendJsonCountAndIds(sb, "develop_quests", ReadField(ps, "m_DevelopQuestList") as IList, null);
                AppendJsonCountAndIds(sb, "treasure_boxes", ReadField(ps, "m_TreasureBoxIDList") as IList, null);
                AppendJsonCountAndIds(sb, "team_members", ReadField(ps, "m_teamMemberList") as IList, null);
            }
            sb.AppendLine("  \"schema\": \"runtime_state.v1\"");
            sb.Append("}");
            return sb.ToString();
        }

        static string BuildSaveSlotsListing()
        {
            string reason;
            List<SaveSlotEntry> list = ListAvailableSaves(out reason);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("LiveSnapshotEligible: " + (reason == null ? "YES" : "NO (" + reason + ")"));
            sb.AppendLine("DetectedExistingSlots: " + list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                SaveSlotEntry e = list[i];
                sb.AppendLine(e.FileName + " | " + e.Source + " | " + BugReportCore.FormatSize(e.EstimatedBytes) + " | " + e.DisplayLabel);
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 内部通用工具

        static BugFileSpec MakeStubSpec(string zipPath, string cat, long estBytes, string note)
        {
            BugFileSpec s = new BugFileSpec();
            s.ZipPath = zipPath;
            s.CategoryCn = cat;
            s.EstimatedBytes = estBytes;
            s.TruncatedNote = note ?? "";
            return s;
        }

        static BugFileSpec MakeTextSpec(string zipPath, string cat, string text, bool redact)
        {
            byte[] b = Encoding.UTF8.GetBytes(text ?? "");
            BugFileSpec s = new BugFileSpec();
            s.ZipPath = zipPath;
            s.CategoryCn = cat;
            s.TextContent = text ?? "";
            s.EstimatedBytes = b.Length;
            s.ApplyRedaction = redact;
            return s;
        }

        static BugFileSpec MakeBytesSpec(string zipPath, string cat, byte[] data, bool redact, bool preferStore)
        {
            BugFileSpec s = new BugFileSpec();
            s.ZipPath = zipPath;
            s.CategoryCn = cat;
            s.RawBytes = data;
            s.EstimatedBytes = data != null ? data.Length : 0;
            s.ApplyRedaction = redact;
            s.PreferStore = preferStore;
            return s;
        }

        static void AddIfFileExists(List<BugFileSpec> list, string zipPath, string cat, string path, int maxBytes)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                FileInfo fi = new FileInfo(path);
                long est = fi.Length > maxBytes ? maxBytes : fi.Length;
                string note = fi.Length > maxBytes
                    ? ("截取末尾 " + BugReportCore.FormatSize(maxBytes) + " / 原 " + BugReportCore.FormatSize(fi.Length))
                    : "";
                BugFileSpec s = MakeStubSpec(zipPath, cat, est, note);
                s.SourcePath = path;
                list.Add(s);
            }
            catch { }
        }

        static string TryReadTextSpec(List<BugFileSpec> list, string zipPath, string cat, string path, int maxBytes,
            bool redact, List<string> warnings)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                bool trunc;
                long total;
                string txt = BugReportCore.ReadTailUtf8(path, maxBytes, out trunc, out total);
                BugFileSpec s = MakeTextSpec(zipPath, cat, txt, redact);
                s.SourcePath = path;
                if (trunc) s.TruncatedNote = "已截取末尾（原 " + BugReportCore.FormatSize(total) + "）";
                try { s.ModifiedUtc = new FileInfo(path).LastWriteTimeUtc; } catch { }
                list.Add(s);
                return txt;
            }
            catch (Exception ex)
            {
                if (warnings != null) warnings.Add("读取文件失败 " + zipPath + ": " + ex.Message);
                return "";
            }
        }

        static void TryReadAttachedImage(List<BugFileSpec> specs, string path, List<string> warnings)
        {
            try
            {
                if (!File.Exists(path)) { warnings.Add("附加图片不存在：" + Path.GetFileName(path)); return; }
                FileInfo fi = new FileInfo(path);
                if (fi.Length == 0 || fi.Length > BugReportCore.MaxAttachedImageBytes)
                {
                    warnings.Add("附加图片体积无效或超 8 MB 限制：" + Path.GetFileName(path));
                    return;
                }
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".png" && ext != ".jpg" && ext != ".jpeg")
                {
                    warnings.Add("不支持的附加图片格式：" + ext);
                    return;
                }
                byte[] b = File.ReadAllBytes(path);
                specs.Add(MakeBytesSpec("screenshots/attached_" + Path.GetFileName(path), "附加图片", b, false, true));
            }
            catch (Exception ex)
            {
                warnings.Add("读取附加图片失败：" + ex.Message);
            }
        }

        static string ReadNativeDecoded(string path)
        {
            try
            {
                if (!File.Exists(path)) return "(absent)";
                byte[] b;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int len = (int)Math.Min(fs.Length, 4096);
                    b = new byte[len];
                    int off = 0;
                    while (off < len)
                    {
                        int n = fs.Read(b, off, len - off);
                        if (n <= 0) break;
                        off += n;
                    }
                    if (off != len) Array.Resize(ref b, off);
                }
                return BugReportCore.DecodeNativeStatus(b);
            }
            catch (Exception ex) { return "(read error: " + ex.Message + ")"; }
        }

        static object ReadStaticField(Type t, string name)
        {
            if (t == null) return null;
            FieldInfo fi = Util.FindField(t, name);
            if (fi == null) return null;
            try { return fi.GetValue(null); } catch { return null; }
        }

        static bool ReadStaticBool(Type t, string name)
        {
            object v = ReadStaticField(t, name);
            return v is bool && (bool)v;
        }

        static object ReadField(object obj, string name)
        {
            if (obj == null) return null;
            FieldInfo fi = Util.FindField(obj.GetType(), name);
            if (fi == null) return null;
            try { return fi.GetValue(obj); } catch { return null; }
        }

        static void SetField(object obj, string name, object val)
        {
            if (obj == null) return;
            FieldInfo fi = Util.FindField(obj.GetType(), name);
            if (fi == null) return;
            try { fi.SetValue(obj, val); } catch { }
        }

        static void AppendJsonInt(StringBuilder sb, string key, object val)
        {
            int iv = val is int ? (int)val : 0;
            sb.Append("  \"").Append(key).Append("\": ").Append(iv).AppendLine(",");
        }

        static void AppendJsonStringList(StringBuilder sb, string key, IList list)
        {
            sb.Append("  \"").Append(key).Append("\": [");
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(BugReportCore.JsonStr(list[i] != null ? list[i].ToString() : ""));
                }
            }
            sb.AppendLine("],");
        }

        static void AppendJsonCountAndIds(StringBuilder sb, string key, IList list, string elemField)
        {
            int count = list != null ? list.Count : 0;
            sb.Append("  \"").Append(key).Append("_count\": ").Append(count).AppendLine(",");
            sb.Append("  \"").Append(key).Append("_sample\": [");
            if (list != null)
            {
                int limit = Math.Min(count, 60);
                for (int i = 0; i < limit; i++)
                {
                    if (i > 0) sb.Append(", ");
                    object el = list[i];
                    object val = elemField != null && el != null ? ReadField(el, elemField) : el;
                    sb.Append(BugReportCore.JsonStr(val != null ? val.ToString() : ""));
                }
            }
            sb.AppendLine("],");
        }
    }
}
