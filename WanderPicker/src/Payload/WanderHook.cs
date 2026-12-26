// WanderHook.cs - 常开驱动器 + UIDevelop 闲逛地点按钮安全挂钩 + 100% 原版事件触发管线。
//
// 设计原则：
//   * 独立 MonoBehaviour（WanderDriver）每帧驱动 PickerUI，每 0.5s 自读 manager.txt 门控
//   * 启用时仅替换 UIDevelop.m_BtnWanderist 中 9 处地点按钮的 UIEventListener.onClick 委托，
//     保留原版 BtnOnHover、原版 WanderBtnMaskCheck 置灰表现与全部按钮布局
//   * 停用或切换关闭时立即把所有按钮的 onClick 还原为原版委托，零残留
//   * 玩家选择具体事件后，按原版 UIDevelop.BtnWanderOnClick (IL_01C8..IL_02CA) 逐句复刻执行：
//     PhysicalCheck → QuestCheckAchievement → 师父好感-1提示与扣减 → ReSetVisible → 状态标记
//     → SetBtnEventValue → m_BtnBackground 动效/音效 → SetTalkScene(chosenNode)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace WanderPicker
{
    public sealed class LocInfo
    {
        public readonly int BtnId;
        public readonly int IType;
        public readonly string Name;

        public LocInfo(int btnId, int iType, string name)
        {
            BtnId = btnId;
            IType = iType;
            Name = name;
        }
    }

    public sealed class Candidate
    {
        public int EventId;
        public object QuestNode;
        public EventEntry Meta;
        public int OriginalIndex;
        // 剩余回合元数据（基于 UIDevelop.m_iPlotRound + 1 与 cond 7 闭区间截止回合精确计算）
        public int CurrentRound;
        public int EndRound;         // 0 表示无回合窗上限
        public int RemainingRounds;  // -1 表示长期有效（无 cond 7 或截止回合 ≥ 养成最大回合）
        public bool IsPermanent;
        public string DeadlineText;  // 如 "2年2月底"，长期有效为空
    }

    public class WanderDriver : MonoBehaviour
    {
        float nextGateCheck;
        bool gateEnabled;
        bool wasEnabled;
        string modsDir;

        public static bool IsGateEnabled { get; private set; }

        public static void Ensure()
        {
            if (GameObject.Find("WanderPickerDriver") != null) return;
            GameObject go = new GameObject("WanderPickerDriver");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<WanderDriver>();
        }

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                gateEnabled = (modsDir != null ? ManagerState.IsEnabled(modsDir, Mod.Name) : true) && Config.Enabled;
            }
            catch { gateEnabled = Config.Enabled; }
            IsGateEnabled = gateEnabled;
        }

        void Update()
        {
            try
            {
                PickerUI.Tick();
            }
            catch (Exception e)
            {
                Errors.Record("picker.tick", e);
                Log.Line("picker tick " + e.GetType().Name + ": " + e.Message);
            }

            if (Time.realtimeSinceStartup < nextGateCheck) return;
            nextGateCheck = Time.realtimeSinceStartup + 0.5f;

            try
            {
                if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                bool mgrOn = ManagerState.IsEnabled(modsDir, Mod.Name);
                gateEnabled = mgrOn && Config.Enabled;
                IsGateEnabled = gateEnabled;
            }
            catch
            {
                gateEnabled = Config.Enabled;
                IsGateEnabled = gateEnabled;
            }

            try
            {
                if (gateEnabled)
                {
                    if (!wasEnabled)
                    {
                        Log.Line("gate: ENABLED - installing wander hooks");
                        ModBus.RegisterOverlay("WanderPicker", false, delegate { return PickerUI.IsOpen; }, PickerUI.Close);
                    }
                    WanderHook.Sync();
                }
                else if (wasEnabled || WanderHook.HookedCount > 0 || PickerUI.IsOpen)
                {
                    Log.Line("gate: DISABLED - restoring vanilla wander handlers");
                    ModBus.UnregisterOverlay("WanderPicker");
                    PickerUI.Close();
                    WanderHook.RestoreAll();
                }
                wasEnabled = gateEnabled;
            }
            catch (Exception e)
            {
                Errors.Record("driver", e);
                Log.Line("driver " + e.GetType().Name + ": " + e.Message);
            }
        }

        void OnDestroy()
        {
            ModBus.UnregisterOverlay("WanderPicker");
        }
    }

    public static class WanderHook
    {
        public static readonly LocInfo[] Locations = new LocInfo[]
        {
            new LocInfo(30001, 4,  "逍遥谷"),
            new LocInfo(30002, 5,  "森林"),
            new LocInfo(30003, 6,  "湖畔"),
            new LocInfo(30004, 7,  "忘忧谷"),
            new LocInfo(30005, 8,  "城镇"),
            new LocInfo(30006, 9,  "市集"),
            new LocInfo(30007, 10, "酒馆"),
            new LocInfo(30008, 11, "茶馆"),
            new LocInfo(30009, 12, "格斗场")
        };

        sealed class HookSlot
        {
            public GameObject Go;
            public Component Listener;
            public Delegate Original;
        }

        static readonly Dictionary<int, HookSlot> hooks = new Dictionary<int, HookSlot>();
        static Delegate ourThunk;
        static FieldInfo onClickField;
        static Type uiDevelopType;
        static Type btnDataType;
        static Type uiTweenerType;
        static Type uiPlaySoundType;
        static bool typesResolved;

        public static int HookedCount { get { return hooks.Count; } }

        public static LocInfo FindLocByBtnId(int btnId)
        {
            for (int i = 0; i < Locations.Length; i++)
                if (Locations[i].BtnId == btnId) return Locations[i];
            return null;
        }

        public static LocInfo FindLocByIType(int iType)
        {
            for (int i = 0; i < Locations.Length; i++)
                if (Locations[i].IType == iType) return Locations[i];
            return null;
        }

        // 读取 UIDevelop.m_BtnWanderist 各按钮当前激活状态（用 activeSelf：父级 WanderGround 闲置时通常为 inactive）
        public static Dictionary<int, bool> ReadWanderButtonActiveMap(Component uid)
        {
            Dictionary<int, bool> map = new Dictionary<int, bool>();
            if (uid == null) return map;
            try
            {
                IList list = Ngui.Get(uid, "m_BtnWanderist") as IList;
                if (list == null) return map;
                for (int i = 0; i < list.Count; i++)
                {
                    GameObject go = ControlToGameObject(list[i]);
                    if (go == null) continue;
                    int btnId = ReadBtnId(go);
                    if (btnId <= 0) continue;
                    map[btnId] = go.activeSelf;
                }
            }
            catch { }
            return map;
        }

        // 按原版 PlayerStatus.m_DevelopBtnStatusList 读取闲逛总开关（80008）及 9 处地点（30001..30009）实时解锁状态
        public static Dictionary<int, bool> GetLocationUnlockMap(Component uid)
        {
            Dictionary<int, bool> map = new Dictionary<int, bool>();
            Dictionary<int, bool> seen = new Dictionary<int, bool>();
            for (int i = 0; i < Locations.Length; i++)
                map[Locations[i].BtnId] = false;

            bool masterSeen = false;
            bool masterUnlocked = true;

            try
            {
                object ps = GetPlayerStatus();
                IList statusList = ps != null ? (Ngui.Get(ps, "m_DevelopBtnStatusList") as IList) : null;
                if (statusList != null)
                {
                    for (int i = 0; i < statusList.Count; i++)
                    {
                        object node = statusList[i];
                        if (node == null) continue;
                        object idObj = Ngui.Get(node, "m_iBtnID");
                        object stObj = Ngui.Get(node, "m_bStatus");
                        if (!(idObj is int)) continue;
                        int btnId = (int)idObj;
                        bool st = stObj is bool && (bool)stObj;

                        if (btnId == 80008)
                        {
                            masterSeen = true;
                            masterUnlocked = st;
                        }
                        else if (map.ContainsKey(btnId))
                        {
                            map[btnId] = st;
                            seen[btnId] = true;
                        }
                    }
                }
            }
            catch { }

            if (masterSeen && !masterUnlocked)
            {
                for (int i = 0; i < Locations.Length; i++)
                    map[Locations[i].BtnId] = false;
                return map;
            }

            if (seen.Count < Locations.Length && uid != null)
            {
                Dictionary<int, bool> btnActive = ReadWanderButtonActiveMap(uid);
                for (int i = 0; i < Locations.Length; i++)
                {
                    int id = Locations[i].BtnId;
                    if (!seen.ContainsKey(id))
                    {
                        bool act;
                        if (btnActive.TryGetValue(id, out act)) map[id] = act;
                    }
                }
            }

            return map;
        }

        public static bool IsLocationUnlocked(Component uid, int btnId)
        {
            if (FindLocByBtnId(btnId) == null) return false;
            Dictionary<int, bool> map = GetLocationUnlockMap(uid);
            bool unlocked;
            return map.TryGetValue(btnId, out unlocked) && unlocked;
        }

        public static LocInfo FindLocByQuery(string q)
        {
            if (string.IsNullOrEmpty(q)) return null;
            string t = q.Trim();
            int num;
            if (int.TryParse(t, out num))
            {
                for (int i = 0; i < Locations.Length; i++)
                    if (Locations[i].IType == num || Locations[i].BtnId == num) return Locations[i];
            }
            for (int i = 0; i < Locations.Length; i++)
                if (Locations[i].Name == t || Locations[i].Name.IndexOf(t) >= 0) return Locations[i];
            return null;
        }

        public static bool ResolveTypes(out string note)
        {
            if (!typesResolved)
            {
                typesResolved = true;
                uiDevelopType = Util.Find("Heluo.Wulin.UI.UIDevelop");
                btnDataType = Util.Find("BtnData");
                uiTweenerType = Ngui.T("UITweener");
                uiPlaySoundType = Ngui.T("UIPlaySound");

                Type lt = Ngui.T("UIEventListener");
                if (lt != null)
                {
                    onClickField = lt.GetField("onClick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    Type vd = lt.GetNestedType("VoidDelegate", BindingFlags.Public | BindingFlags.NonPublic);
                    MethodInfo thunk = typeof(WanderHook).GetMethod("OnWanderBtnClick", BindingFlags.Static | BindingFlags.NonPublic);
                    if (vd != null && thunk != null)
                        ourThunk = Delegate.CreateDelegate(vd, thunk);
                }
            }

            List<string> missing = new List<string>();
            if (uiDevelopType == null) missing.Add("UIDevelop");
            if (btnDataType == null) missing.Add("BtnData");
            if (onClickField == null) missing.Add("UIEventListener.onClick");
            if (ourThunk == null) missing.Add("VoidDelegate");
            if (Util.Find("Game") == null) missing.Add("Game");
            if (Util.Find("PlayerStatus") == null) missing.Add("PlayerStatus");

            if (missing.Count == 0)
            {
                note = "UIDevelop + BtnData + UIEventListener.onClick + Game + PlayerStatus";
                return true;
            }
            note = "missing: " + string.Join(", ", missing.ToArray());
            return false;
        }

        // 查找当前激活的养成主界面组件 Heluo.Wulin.UI.UIDevelop
        public static Component FindActiveUIDevelop()
        {
            string dummy;
            if (!ResolveTypes(out dummy)) return null;
            object layer = Util.GetLayer(uiDevelopType);
            Component c = layer as Component;
            if (c != null && c.gameObject != null && c.gameObject.activeInHierarchy) return c;
            GameObject go = Util.FindUiChild("cFormDevelop");
            if (go == null || !go.activeInHierarchy) return null;
            return go.GetComponent(uiDevelopType);
        }

        static GameObject ControlToGameObject(object ctrl)
        {
            if (ctrl == null) return null;
            object g = Ngui.Get(ctrl, "GameObject");
            if (g is GameObject) return (GameObject)g;
            g = Ngui.Get(ctrl, "gameObject");
            return g as GameObject;
        }

        public static void Sync()
        {
            string dummy;
            if (!ResolveTypes(out dummy)) return;

            // 清理已被销毁的旧按钮引用
            if (hooks.Count > 0)
            {
                List<int> dead = null;
                foreach (KeyValuePair<int, HookSlot> kv in hooks)
                {
                    if (kv.Value.Go == null || kv.Value.Listener == null)
                    {
                        if (dead == null) dead = new List<int>();
                        dead.Add(kv.Key);
                    }
                }
                if (dead != null)
                    for (int i = 0; i < dead.Count; i++) hooks.Remove(dead[i]);
            }

            Component uid = FindActiveUIDevelop();
            if (uid == null) return;

            ReconcileVanillaQuestFlags(GetDoneQuestList());

            IList list = Ngui.Get(uid, "m_BtnWanderist") as IList;
            if (list == null || list.Count == 0) return;

            Type listenerType = Ngui.T("UIEventListener");
            if (listenerType == null) return;

            int installed = 0;
            for (int i = 0; i < list.Count; i++)
            {
                GameObject go = ControlToGameObject(list[i]);
                if (go == null) continue;
                Component listener = go.GetComponent(listenerType);
                if (listener == null) continue;

                Delegate cur = onClickField.GetValue(listener) as Delegate;
                if (Delegate.Equals(cur, ourThunk)) continue;

                int iid = go.GetInstanceID();
                HookSlot slot;
                if (!hooks.TryGetValue(iid, out slot))
                {
                    slot = new HookSlot();
                    slot.Go = go;
                    slot.Listener = listener;
                    slot.Original = cur;
                    hooks[iid] = slot;
                }
                else
                {
                    slot.Go = go;
                    slot.Listener = listener;
                    if (cur != null && !Delegate.Equals(cur, ourThunk)) slot.Original = cur;
                }

                onClickField.SetValue(listener, ourThunk);
                installed++;
            }

            if (installed > 0 && Config.Verbose)
                Log.Line("hooked " + installed + " wander location buttons (total=" + hooks.Count + ")");
        }

        public static int RestoreAll()
        {
            int restored = 0;
            if (onClickField != null)
            {
                foreach (KeyValuePair<int, HookSlot> kv in hooks)
                {
                    HookSlot s = kv.Value;
                    if (s.Listener != null)
                    {
                        try
                        {
                            onClickField.SetValue(s.Listener, s.Original);
                            restored++;
                        }
                        catch { }
                    }
                }
            }
            hooks.Clear();
            return restored;
        }

        // ---------------------------------------------------------------- 点击拦截入口

        static void OnWanderBtnClick(GameObject go)
        {
            try
            {
                // 与原版 BtnWanderOnClick IL_0000 一致：忽略右键
                if (Input.GetMouseButtonUp(1)) return;
                if (go == null) return;

                // 若门控已关，无损透传回原版委托
                if (!WanderDriver.IsGateEnabled || !Config.Enabled)
                {
                    ForwardOriginal(go);
                    return;
                }

                Component uid = FindActiveUIDevelop();
                if (uid == null)
                {
                    ForwardOriginal(go);
                    return;
                }

                if (IsUIDevelopBusy(uid)) return;

                int btnId = ReadBtnId(go);
                LocInfo loc = FindLocByBtnId(btnId);
                if (loc == null)
                {
                    ForwardOriginal(go);
                    return;
                }
                if (!IsLocationUnlocked(uid, loc.BtnId)) return;

                EventCatalog.Load(false);
                List<Candidate> cands = QueryCandidates(uid, loc.IType, false);
                if (cands.Count == 0)
                {
                    // 原版空地点提示 StringTable(210016)
                    string emptyMsg = GetStringTable(210016);
                    if (!string.IsNullOrEmpty(emptyMsg)) InvokeUIDevelop(uid, "SetMessage", new object[] { emptyMsg });
                    return;
                }

                if (cands.Count == 1 && Config.SkipSingle)
                {
                    Log.Line("skip_single: triggering only candidate #" + cands[0].EventId + " at " + loc.Name);
                    TriggerEvent(uid, loc.BtnId, cands[0]);
                    return;
                }

                PickerUI.Open(uid, loc, cands);
            }
            catch (Exception ex)
            {
                Errors.Record("wander.click", ex);
                Log.Line("OnWanderBtnClick error: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        static void ForwardOriginal(GameObject go)
        {
            if (go == null) return;
            HookSlot slot;
            if (hooks.TryGetValue(go.GetInstanceID(), out slot) && slot.Original != null)
            {
                try { slot.Original.DynamicInvoke(new object[] { go }); }
                catch (Exception ex) { Log.Line("forward original failed: " + ex.Message); }
            }
        }

        public static bool IsUIDevelopBusy(Component uid)
        {
            if (uid == null) return true;
            return BoolField(uid, "m_bOnEven") ||
                   BoolField(uid, "m_bRoundEnd") ||
                   BoolField(uid, "m_bNoEnoughPhysical") ||
                   BoolField(uid, "m_bOverScene") ||
                   BoolField(uid, "m_bMsgRoundEnd");
        }

        public static int GetCurrentPhysical(Component uid)
        {
            if (uid == null) return 0;
            object v = Ngui.Get(uid, "m_iPhysical");
            return v is int ? (int)v : 0;
        }

        public static int GetRequiredPhysical(int btnId)
        {
            object btnNode = GetDevelopBtnDataNode(btnId);
            if (btnNode == null) return 6;
            object v = Ngui.Get(btnNode, "m_iPhy");
            return v is int ? (int)v : 6;
        }

        // ---------------------------------------------------------------- 养成历法与剩余回合计算（IL 实证：每月5旬，共180回合）

        static readonly string[] YearNames = new string[] { "", "第一年", "第二年", "第三年", "第四年", "第五年" };
        static readonly string[] MonthNames = new string[]
        {
            "", "一月", "二月", "三月", "四月", "五月", "六月",
            "七月", "八月", "九月", "十月", "十一月", "十二月"
        };
        static readonly string[] IntervalNames = new string[] { "初", "上旬", "中旬", "下旬", "底" };

        // 读取当前 1-based 养成回合（与 UIDevelop.DevelopQuestDataOpenClick 中 m_iPlotRound + 1 口径完全一致）
        public static int GetCurrentRound(Component uid)
        {
            if (uid == null) return 1;
            object v = Ngui.Get(uid, "m_iPlotRound");
            int r0 = v is int ? (int)v : 0;
            return r0 + 1;
        }

        // 读取养成总回合上限（Game.DevelopPlot.m_PlotNodeList.Count，默认 180）
        public static int GetMaxCultivationRound()
        {
            try
            {
                object plotMgr = GetGameStaticProp("DevelopPlot");
                if (plotMgr != null)
                {
                    IList list = Ngui.Get(plotMgr, "m_PlotNodeList") as IList;
                    if (list != null && list.Count > 0) return list.Count;
                }
            }
            catch { }
            return 180;
        }

        static string FormatCalendar(int year, int month, int interval)
        {
            string ys = (year >= 1 && year < YearNames.Length) ? YearNames[year] : ("第" + year + "年");
            string ms = (month >= 1 && month < MonthNames.Length) ? MonthNames[month] : (month + "月");
            string ivs = (interval >= 0 && interval < IntervalNames.Length) ? IntervalNames[interval] : "";
            return ys + ms + ivs;
        }

        // 将 1-based 回合号换算为中文养成历法日期（第1回合=第一年九月初，第180回合=第四年八月底）
        public static string FormatRoundDate(int round)
        {
            if (round < 1) return "";
            int idx = round - 1;
            int monthOff = idx / 5;
            int iv = idx % 5;
            int absMonth = 8 + monthOff; // 0-based: 8=九月
            int year = 1 + (absMonth / 12);
            int month = (absMonth % 12) + 1;
            return FormatCalendar(year, month, iv);
        }

        // 读取当前养成历法展示文本（优先用 UIDevelop 实机字段，回退按回合换算）
        public static string FormatCurrentDate(Component uid)
        {
            if (uid != null)
            {
                object yObj = Ngui.Get(uid, "m_iYear");
                object mObj = Ngui.Get(uid, "m_iMonth");
                object iObj = Ngui.Get(uid, "m_iMonthInterval");
                if (yObj is int && mObj is int && iObj is int)
                {
                    int y = (int)yObj, m = (int)mObj, iv = (int)iObj;
                    if (y >= 1 && m >= 1 && m <= 12 && iv >= 0 && iv < IntervalNames.Length)
                        return FormatCalendar(y, m, iv);
                }
            }
            return FormatRoundDate(GetCurrentRound(uid));
        }

        // 解析事件节点的 cond==7 闭区间，计算精确剩余回合（含本回合；1=最后1回合；-1=长期有效）
        public static void PopulateRemainingRounds(Candidate cand, int currentRound, int maxRound)
        {
            if (cand == null) return;
            cand.CurrentRound = currentRound;
            cand.EndRound = 0;
            cand.RemainingRounds = -1;
            cand.IsPermanent = true;
            cand.DeadlineText = "";

            if (cand.QuestNode == null) return;
            try
            {
                IList conds = Ngui.Get(cand.QuestNode, "m_OpenConditionNodeList") as IList;
                if (conds == null || conds.Count == 0) return;

                int tightestEnd = int.MaxValue;
                bool hasCond7 = false;
                for (int i = 0; i < conds.Count; i++)
                {
                    object cn = conds[i];
                    if (cn == null) continue;
                    object cObj = Ngui.Get(cn, "m_iOpenCondition");
                    if (!(cObj is int) || (int)cObj != 7) continue;

                    string v2 = Ngui.Get(cn, "m_strOpenConditionValue2") as string;
                    int endR;
                    if (!string.IsNullOrEmpty(v2) && int.TryParse(v2.Trim(), out endR) && endR > 0)
                    {
                        hasCond7 = true;
                        if (endR < tightestEnd) tightestEnd = endR;
                    }
                }

                if (!hasCond7 || tightestEnd == int.MaxValue)
                {
                    cand.DeadlineText = FormatRoundDate(maxRound);
                    return;
                }
                cand.EndRound = tightestEnd;
                if (tightestEnd >= maxRound)
                {
                    cand.IsPermanent = true;
                    cand.RemainingRounds = -1;
                    cand.DeadlineText = FormatRoundDate(maxRound);
                }
                else
                {
                    int rem = tightestEnd - currentRound + 1;
                    if (rem < 1) rem = 1;
                    cand.IsPermanent = false;
                    cand.RemainingRounds = rem;
                    cand.DeadlineText = FormatRoundDate(tightestEnd);
                }
            }
            catch { }
        }

        static bool BoolField(object o, string name)
        {
            object v = Ngui.Get(o, name);
            return v is bool && (bool)v;
        }

        static int ReadBtnId(GameObject go)
        {
            if (go == null || btnDataType == null) return 0;
            Component bd = go.GetComponent(btnDataType);
            if (bd == null) return 0;
            object v = Ngui.Get(bd, "m_iBtnID");
            return v is int ? (int)v : 0;
        }

        // ---------------------------------------------------------------- 候选事件精确筛选（原版 IL_00F9..IL_0197）

        public static List<Candidate> QueryCandidates(Component uid, int iType)
        {
            return QueryCandidates(uid, iType, true);
        }

        public static List<Candidate> QueryCandidates(Component uid, int iType, bool requireUnlocked)
        {
            List<Candidate> result = new List<Candidate>();
            if (uid == null) return result;
            if (requireUnlocked)
            {
                LocInfo loc = FindLocByIType(iType);
                if (loc == null || !IsLocationUnlocked(uid, loc.BtnId)) return result;
            }

            try
            {
                object questMgr = GetGameStaticProp("DevelopQuestData");
                if (questMgr == null) return result;

                MethodInfo getList = questMgr.GetType().GetMethod("GetDevelopQuestList",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new Type[] { typeof(int) }, null);
                if (getList == null) return result;

                IList rawList = getList.Invoke(questMgr, new object[] { iType }) as IList;
                if (rawList == null || rawList.Count == 0) return result;

                MethodInfo openClick = uid.GetType().GetMethod("DevelopQuestDataOpenClick",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (openClick == null) return result;

                IList doneList = GetDoneQuestList();
                ReconcileVanillaQuestFlags(doneList);
                int curRound = GetCurrentRound(uid);
                int maxRound = GetMaxCultivationRound();

                for (int i = 0; i < rawList.Count; i++)
                {
                    object node = rawList[i];
                    if (node == null) continue;
                    object okObj = openClick.Invoke(uid, new object[] { node });
                    if (!(okObj is bool) || !(bool)okObj) continue;

                    object idObj = Ngui.Get(node, "m_iEventID");
                    if (!(idObj is int)) continue;
                    int eventId = (int)idObj;

                    if (doneList != null && (doneList.Contains(eventId) || (eventId == 7900127 && doneList.Contains(7900131)))) continue;

                    Candidate c = new Candidate();
                    c.EventId = eventId;
                    c.QuestNode = node;
                    c.Meta = EventCatalog.GetOrFallback(eventId, node);
                    c.OriginalIndex = result.Count;
                    PopulateRemainingRounds(c, curRound, maxRound);
                    result.Add(c);
                }

                if (Config.EndingFirst && result.Count > 1)
                {
                    result.Sort(delegate(Candidate a, Candidate b)
                    {
                        int ta = a.Meta != null ? a.Meta.SortTier() : 2;
                        int tb = b.Meta != null ? b.Meta.SortTier() : 2;
                        if (ta != tb) return ta.CompareTo(tb);
                        int ra = (!a.IsPermanent && a.RemainingRounds > 0) ? a.RemainingRounds : int.MaxValue;
                        int rb = (!b.IsPermanent && b.RemainingRounds > 0) ? b.RemainingRounds : int.MaxValue;
                        if (ra != rb) return ra.CompareTo(rb);
                        return a.OriginalIndex.CompareTo(b.OriginalIndex);
                    });
                }
            }
            catch (Exception ex)
            {
                Errors.Record("wander.query", ex);
                Log.Line("QueryCandidates(" + iType + ") error: " + ex.Message);
            }
            return result;
        }

        // 统计全部 9 处地点当前可触发条数（未解锁地点恒为 0）
        public static Dictionary<int, int> CountAllLocations(Component uid)
        {
            Dictionary<int, int> map = new Dictionary<int, int>();
            Dictionary<int, bool> unlockMap = GetLocationUnlockMap(uid);
            for (int i = 0; i < Locations.Length; i++)
            {
                LocInfo loc = Locations[i];
                bool unlocked;
                if (!unlockMap.TryGetValue(loc.BtnId, out unlocked) || !unlocked)
                {
                    map[loc.IType] = 0;
                    continue;
                }
                List<Candidate> c = QueryCandidates(uid, loc.IType, false);
                map[loc.IType] = c.Count;
            }
            return map;
        }

        // ---------------------------------------------------------------- 精确复刻原版触发链路（IL_01C8..IL_02CA）

        public static bool TriggerEvent(Component uid, int btnId, Candidate cand)
        {
            if (cand == null || cand.QuestNode == null) return false;
            PickerUI.Close();

            if (uid == null) uid = FindActiveUIDevelop();
            if (uid == null || IsUIDevelopBusy(uid)) return false;
            if (!IsLocationUnlocked(uid, btnId))
            {
                Log.Line("TriggerEvent blocked: location locked btnId=" + btnId);
                return false;
            }

            try
            {
                // 1. 取按钮数据并写入 UIDevelop.m_DevelopBtnDataNode
                object btnNode = GetDevelopBtnDataNode(btnId);
                if (btnNode == null)
                {
                    Log.Line("TriggerEvent aborted: missing DevelopBtnDataNode for btnId=" + btnId);
                    return false;
                }
                Ngui.Set(uid, "m_DevelopBtnDataNode", btnNode);

                // 2. 原版体力检测（若体力不足会自动弹出原版提示并返回 false）
                object phyObj = Ngui.Get(btnNode, "m_iPhy");
                int reqPhy = phyObj is int ? (int)phyObj : 6;
                object phyOk = InvokeUIDevelop(uid, "PhysicalCheck", new object[] { reqPhy });
                if (!(phyOk is bool) || !(bool)phyOk)
                {
                    Log.Line("TriggerEvent rejected by PhysicalCheck (req=" + reqPhy + ")");
                    return false;
                }

                // 3. 成就记录（仅对最终选定事件执行）
                InvokeQuestAchievement(cand.EventId.ToString(), 1);

                // 4. 师父无瑕子（100017）好感 -1 提示与扣减
                string fmt = GetStringTable(200064);
                string masterName = GetNpcName(100017);
                if (!string.IsNullOrEmpty(fmt) && !string.IsNullOrEmpty(masterName))
                {
                    string msg = string.Format(fmt, masterName, "1");
                    InvokeUIDevelop(uid, "SetMessage", new object[] { msg });
                }
                SetNpcFriendly(100017, -1);

                // 5. 原版收起菜单、扣体力/算属性、播动效音效、进对话
                InvokeUIDevelop(uid, "ReSetVisible", null);
                Ngui.Set(uid, "m_bWanderEven", true);
                InvokeUIDevelop(uid, "ReSetBtnSelectBox", null);
                Ngui.Set(uid, "m_bBtnBackgrounPlay", true);
                Ngui.Set(uid, "m_ShowBelowProperty", true);
                InvokeUIDevelop(uid, "SetBtnEventValue", null);

                // m_BtnBackground UITweener.Play(false) + UIPlaySound.Play()
                object btnBgCtrl = Ngui.Get(uid, "m_BtnBackground");
                GameObject bgGo = ControlToGameObject(btnBgCtrl);
                if (bgGo != null)
                {
                    if (uiTweenerType != null)
                    {
                        Component tw = bgGo.GetComponent(uiTweenerType);
                        if (tw != null)
                        {
                            MethodInfo pm = uiTweenerType.GetMethod("Play",
                                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                                null, new Type[] { typeof(bool) }, null);
                            if (pm != null) pm.Invoke(tw, new object[] { false });
                        }
                    }
                    if (uiPlaySoundType != null)
                    {
                        Component snd = bgGo.GetComponent(uiPlaySoundType);
                        if (snd != null)
                        {
                            MethodInfo sm = uiPlaySoundType.GetMethod("Play",
                                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                                null, Type.EmptyTypes, null);
                            if (sm != null) sm.Invoke(snd, null);
                        }
                    }
                }

                // 6. 进入选定事件对话场景
                InvokeUIDevelop(uid, "SetTalkScene", new object[] { cand.QuestNode });

                string title = cand.Meta != null ? cand.Meta.Title : ("#" + cand.EventId);
                Log.Line("triggered wander event #" + cand.EventId + " [" + title + "] (btnId=" + btnId + ")");
                return true;
            }
            catch (Exception ex)
            {
                Errors.Record("wander.trigger", ex);
                Log.Line("TriggerEvent error: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        // ---------------------------------------------------------------- 游戏反射辅助

        static object GetGameStaticProp(string propName)
        {
            Type gt = Util.Find("Game");
            if (gt == null) return null;
            PropertyInfo pi = gt.GetProperty(propName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (pi != null) return pi.GetValue(null, null);
            FieldInfo fi = gt.GetField(propName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return fi != null ? fi.GetValue(null) : null;
        }

        static object GetDevelopBtnDataNode(int btnId)
        {
            object mgr = GetGameStaticProp("DevelopBtnData");
            if (mgr == null) return null;
            MethodInfo mi = mgr.GetType().GetMethod("GetDevelopBtnDataNode",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[] { typeof(int) }, null);
            return mi != null ? mi.Invoke(mgr, new object[] { btnId }) : null;
        }

        static string GetStringTable(int id)
        {
            object st = GetGameStaticProp("StringTable");
            if (st == null) return "";
            MethodInfo mi = st.GetType().GetMethod("GetString",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[] { typeof(int) }, null);
            object res = mi != null ? mi.Invoke(st, new object[] { id }) : null;
            return res as string ?? "";
        }

        static string GetNpcName(int npcId)
        {
            object nd = GetGameStaticProp("NpcData");
            if (nd == null) return "";
            MethodInfo mi = nd.GetType().GetMethod("GetNpcName",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[] { typeof(int) }, null);
            object res = mi != null ? mi.Invoke(nd, new object[] { npcId }) : null;
            return res as string ?? "";
        }

        static void SetNpcFriendly(int npcId, int delta)
        {
            object nd = GetGameStaticProp("NpcData");
            if (nd == null) return;
            MethodInfo mi = nd.GetType().GetMethod("SetNpcFriendly",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[] { typeof(int), typeof(int) }, null);
            if (mi != null) mi.Invoke(nd, new object[] { npcId, delta });
        }

        static object GetPlayerStatus()
        {
            Type ps = Util.Find("PlayerStatus");
            if (ps == null) return null;
            FieldInfo fi = ps.GetField("m_Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return fi != null ? fi.GetValue(null) : null;
        }

        static IList GetDoneQuestList()
        {
            object ps = GetPlayerStatus();
            if (ps == null) return null;
            return Ngui.Get(ps, "m_DevelopQuestList") as IList;
        }

        // 原版 DevelopQuestData.txt 漏存 7900127/7900129，若已完成领奖对话 7900131 则兜底补齐
        static void ReconcileVanillaQuestFlags(IList doneList)
        {
            if (doneList == null || !doneList.Contains(7900131)) return;
            List<string> added = null;
            if (!doneList.Contains(7900127))
            {
                doneList.Add(7900127);
                if (added == null) added = new List<string>();
                added.Add("7900127");
            }
            if (!doneList.Contains(7900129))
            {
                doneList.Add(7900129);
                if (added == null) added = new List<string>();
                added.Add("7900129");
            }
            if (added != null)
                Log.Line("[WanderHook] 检测到 7900131 已完成，补齐原版漏存标记: " + string.Join(", ", added.ToArray()));
        }

        static void InvokeQuestAchievement(string eventIdStr, int val)
        {
            object ps = GetPlayerStatus();
            if (ps == null) return;
            MethodInfo mi = ps.GetType().GetMethod("QuestCheckAchievement",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, new Type[] { typeof(string), typeof(int) }, null);
            if (mi != null) mi.Invoke(ps, new object[] { eventIdStr, val });
        }

        static object InvokeUIDevelop(Component uid, string methodName, object[] args)
        {
            if (uid == null) return null;
            Type t = uid.GetType();
            MethodInfo mi = null;
            if (args == null || args.Length == 0)
            {
                mi = t.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                    null, Type.EmptyTypes, null);
            }
            else
            {
                MethodInfo[] all = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].Name != methodName) continue;
                    ParameterInfo[] ps = all[i].GetParameters();
                    if (ps.Length == args.Length) { mi = all[i]; break; }
                }
            }
            return mi != null ? mi.Invoke(uid, args) : null;
        }
    }
}
