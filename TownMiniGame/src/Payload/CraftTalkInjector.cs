// CraftTalkInjector.cs - 四城铁匠铺/药铺对话注入打铁与炼丹入口、费用/时间延迟结算、金钱拦截与无损拉起/还原。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace TownMiniGame
{
    public enum CraftKind
    {
        None = 0,
        Blacksmith = 1,
        Alchemy = 2
    }

    public static class CraftTalkInjector
    {
        public const int DevelopBtnAlchemy = 40005;
        public const int DevelopBtnBlacksmith = 40006;

        static readonly string[] TargetTowns = new string[] {
            "M0005", // 杜康村
            "M0001", // 洛阳城
            "M0013", // 杭州城
            "M0019", // 成都城
        };

        // ButtonType=3 商店 ID -> 工种映射（全量覆盖四城所有来访阶段与任务态，排除杂货/黑市/药膳等非目标商铺）
        static readonly HashSet<int> BlacksmithStores = new HashSet<int> {
            1100014, // 杜康村铁匠老板 / 洛阳铁匠老板（含铜矿任务态 10039001）
            1100036, // 洛阳铁匠铺冗余 ID 兜底
            1100021, // 杭州徐铁匠
            1120010, // 成都铁匠老板
        };

        static readonly HashSet<int> AlchemyStores = new HashSet<int> {
            5100002, // 杜康村李郎中
            1100011, // 洛阳药铺老板
            1100020, // 杭州药店老板
            1120008, // 成都药铺老板
        };

        static readonly string[] ChineseSlotPrefix = new string[] {
            "一、", "二、", "三、", "四、"
        };

        // ---- 反射缓存 ----
        static bool resolved;
        static bool resolveOk;

        static Type tGameGlobal, tGame, tPlayerStatus, tUITalk, tUIMapMessage, tUIAlchemy, tControl, tUIEventListener, tUILabel;
        static Type tPlayerController, tTodSky, tTodTime, tVoidDelegate;

        static FieldInfo fPlayerTalk, fBattle, fMovie, fPlayingSmallGame, fCFormOpen, fUIDevelop;
        static FieldInfo fSmallGameBundle, fPSInstance, fDevelopBtnList, fNowTime, fMoney, fTreasureBoxId, fSpecialGame, fBtnToSmallGame;
        static FieldInfo fBtnId, fBtnStatus;
        static FieldInfo fTalkMovie, fTalkSelect, fTalkIndex, fTalkButtonType, fTalkTypeNode, fTalkGo, fTalkClickBack;
        static FieldInfo fLeftList, fRightList, fNoPaintedList;
        static FieldInfo fMapTalkNodeList, fImageDirection, fButtonNodeList, fBtnType, fBtnArg;
        static FieldInfo fControlListener, fListenerOnClick, fTodCycle, fCycleHour, fCycleDay, fTodSkyTime;
        static FieldInfo fAlchGroup, fAlchStartGroup, fAlchBowl, fAlchEndBg;

        static PropertyInfo pControlText, pLabelWidth, pLabelPrintedSize, pGameMapTalkData;
        static MethodInfo mGameIsLoading, mPrefabSmallGame, mGetBookIDList, mLessMoney;
        static MethodInfo mTalkResetData, mTalkSetMsg, mTalkResetVisible, mTalkSetIcon;
        static MethodInfo mMapMsgSetMsg, mAlchClose, mTodCheckRange;
        static MethodInfo mGetMapTalkTypeNode, mListenerGet, mPlayerTalkStop;
        static MethodInfo mOnInjectedClick;

        // ---- 当前对话注入状态（同时最多 1 处） ----
        sealed class InjectedSlotState
        {
            public bool Active;
            public string Signature = "";
            public CraftKind Kind;
            public int StoreId;
            public int SlotIndex;
            public object TalkLayer;
            public object TalkNode;
            public object SlotControl;
            public GameObject SlotGo;
            public object Listener;
            public Delegate OrigOnClick;
            public Delegate InjectedDelegate;
            public int OrigWidth;
            public Vector3 OrigColliderSize;
        }

        // ---- 城镇开炉延迟结算会话（仅选方开炉后才扣除金钱与推进城镇时间，退出不扣） ----
        sealed class CraftSessionState
        {
            public bool Active;
            public CraftKind Kind;
            public int CostMoney;
            public int CostMinutes;
            public string ExpectedFormName = "";
            public bool SeenOpen;
            public bool CraftStarted;
        }

        static readonly InjectedSlotState injected = new InjectedSlotState();
        static readonly CraftSessionState session = new CraftSessionState();

        public static int TotalLaunches { get; private set; }
        public static int TotalSettled { get; private set; }
        public static int TotalCancelledFree { get; private set; }
        public static string LastState { get; private set; }
        public static string LastLaunchInfo { get; private set; }

        static CraftTalkInjector()
        {
            LastState = "idle";
            LastLaunchInfo = "none";
        }

        public static bool HasInjectedSlot
        {
            get { return injected.Active; }
        }

        public static bool HasActiveSession
        {
            get { return session.Active; }
        }

        public static void OnSceneChanged()
        {
            RestoreInjectedSlot(false);
            session.Active = false;
            session.SeenOpen = false;
            session.CraftStarted = false;
            LastState = "scene-changed";
        }

        public static void OnConfigChanged()
        {
            // 若玩家刚关闭了打铁或炼丹开关，立即撤除不再符合条件的选项；
            // 若改了费用/时间，刷新当前对话选项文本的括号金额/时间显示。
            if (injected.Active)
            {
                if (!CanOfferCraft(injected.Kind))
                    RestoreInjectedSlot(true);
                else
                    RefreshInjectedLabel();
            }
        }

        public static void Teardown()
        {
            RestoreInjectedSlot(true);
            session.Active = false;
            session.SeenOpen = false;
            session.CraftStarted = false;
            LastState = "disabled";
        }

        public static bool EnsureResolved()
        {
            if (resolved) return resolveOk;
            try
            {
                tGameGlobal = Util.Find("Heluo.Wulin.GameGlobal") ?? Util.Find("GameGlobal");
                tGame = Util.Find("Heluo.Wulin.Game");
                tPlayerStatus = Util.Find("Heluo.Wulin.PlayerStatus");
                tUITalk = Util.Find("Heluo.Wulin.UI.UITalk");
                tUIMapMessage = Util.Find("Heluo.Wulin.UI.UIMapMessage") ?? Util.Find("UIMapMessage");
                tUIAlchemy = Util.Find("Heluo.Wulin.UI.UIAlchemy") ?? Util.Find("UIAlchemy");
                tControl = Util.Find("Heluo.Wulin.Control");
                tUIEventListener = Util.Find("UIEventListener");
                tUILabel = Util.Find("UILabel");
                tPlayerController = Util.Find("Heluo.Wulin.PlayerController") ?? Util.Find("PlayerController");
                tTodSky = Util.Find("TOD_Sky");
                tTodTime = Util.Find("TOD_Time");

                if (tGameGlobal != null)
                {
                    fPlayerTalk = Util.FindField(tGameGlobal, "m_bPlayerTalk");
                    fBattle = Util.FindField(tGameGlobal, "m_bBattle");
                    fMovie = Util.FindField(tGameGlobal, "m_bMovie");
                    fPlayingSmallGame = Util.FindField(tGameGlobal, "m_bPlayingSmallGame");
                    fCFormOpen = Util.FindField(tGameGlobal, "m_bCFormOpen");
                    fUIDevelop = Util.FindField(tGameGlobal, "m_bUIDevelop");
                }

                if (tGame != null)
                {
                    mGameIsLoading = Util.MethodByArity(tGame, "IsLoading", 0);
                    mPrefabSmallGame = Util.MethodByArity(tGame, "PrefabSmallGame", 1);
                    fSmallGameBundle = Util.FindField(tGame, "g_SmallGame");
                    pGameMapTalkData = tGame.GetProperty("MapTalkData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }

                if (tPlayerStatus != null)
                {
                    fPSInstance = Util.FindField(tPlayerStatus, "m_Instance");
                    fDevelopBtnList = Util.FindField(tPlayerStatus, "m_DevelopBtnStatusList");
                    fNowTime = Util.FindField(tPlayerStatus, "m_fNowTime");
                    fMoney = Util.FindField(tPlayerStatus, "m_iMoney");
                    fTreasureBoxId = Util.FindField(tPlayerStatus, "m_strTreasureBoxID");
                    fSpecialGame = Util.FindField(tPlayerStatus, "m_iSpecialGame");
                    fBtnToSmallGame = Util.FindField(tPlayerStatus, "m_bBtnToSmallGame");
                    mGetBookIDList = Util.MethodByArity(tPlayerStatus, "GetBookIDList", 2);
                    mLessMoney = Util.MethodByArity(tPlayerStatus, "LessMoney", 1);
                }

                if (tUITalk != null)
                {
                    fTalkMovie = Util.FindField(tUITalk, "m_bMovie");
                    fTalkSelect = Util.FindField(tUITalk, "m_bSelect");
                    fTalkIndex = Util.FindField(tUITalk, "m_iIndex");
                    fTalkButtonType = Util.FindField(tUITalk, "m_iButtonType");
                    fTalkTypeNode = Util.FindField(tUITalk, "m_MapTalkTypeNode");
                    fTalkGo = Util.FindField(tUITalk, "m_go");
                    fTalkClickBack = Util.FindField(tUITalk, "m_ClickBack");
                    fLeftList = Util.FindField(tUITalk, "m_LabelSelectLeftList");
                    fRightList = Util.FindField(tUITalk, "m_LabelSelectRightList");
                    fNoPaintedList = Util.FindField(tUITalk, "m_SelectNoPaintedList");
                    mTalkResetData = Util.MethodByArity(tUITalk, "ReSetData", 0);
                    mTalkSetMsg = Util.MethodByArity(tUITalk, "SetTalkMsg", 1);
                    mTalkResetVisible = Util.MethodByArity(tUITalk, "ReSetVisible", 0);
                    mTalkSetIcon = Util.MethodByArity(tUITalk, "SetIconAndManager", 0);
                }

                if (tUIMapMessage != null)
                    mMapMsgSetMsg = Util.MethodByArity(tUIMapMessage, "SetMsg", 1);

                if (tUIAlchemy != null)
                {
                    fAlchGroup = Util.FindField(tUIAlchemy, "m_Group");
                    fAlchStartGroup = Util.FindField(tUIAlchemy, "m_StartGroup");
                    fAlchBowl = Util.FindField(tUIAlchemy, "m_AlchemyBowl");
                    fAlchEndBg = Util.FindField(tUIAlchemy, "m_EndBackground");
                    mAlchClose = Util.MethodByArity(tUIAlchemy, "BtnCloseOnClick", 1);
                }

                if (tControl != null)
                {
                    pControlText = tControl.GetProperty("Text", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    fControlListener = Util.FindField(tControl, "listener");
                }

                if (tUIEventListener != null)
                {
                    fListenerOnClick = Util.FindField(tUIEventListener, "onClick");
                    mListenerGet = tUIEventListener.GetMethod("Get", BindingFlags.Public | BindingFlags.Static);
                    tVoidDelegate = tUIEventListener.GetNestedType("VoidDelegate", BindingFlags.Public | BindingFlags.NonPublic);
                }

                if (tUILabel != null)
                {
                    pLabelWidth = tUILabel.GetProperty("width", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                    pLabelPrintedSize = tUILabel.GetProperty("printedSize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                }

                if (tPlayerController != null)
                    mPlayerTalkStop = Util.MethodByArity(tPlayerController, "TalkStop", 0);

                if (tTodSky != null)
                    fTodCycle = Util.FindField(tTodSky, "Cycle");

                if (tTodTime != null)
                {
                    fTodSkyTime = Util.FindField(tTodTime, "skyTime");
                    mTodCheckRange = Util.MethodByArity(tTodTime, "CheckTimeRange", 0);
                }

                mOnInjectedClick = typeof(CraftTalkInjector).GetMethod("OnInjectedOptionClick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                if (tGameGlobal != null && tGame != null && tPlayerStatus != null && tUITalk != null &&
                    tControl != null && tUIEventListener != null && tUILabel != null)
                {
                    resolved = true;
                    resolveOk = fPlayerTalk != null && mPrefabSmallGame != null && fDevelopBtnList != null &&
                                fTalkSelect != null && fTalkTypeNode != null && fListenerOnClick != null &&
                                tVoidDelegate != null && mOnInjectedClick != null && pControlText != null &&
                                pLabelWidth != null && pLabelPrintedSize != null && mTalkResetData != null;
                    return resolveOk;
                }
            }
            catch (Exception e)
            {
                Errors.Record("townminigame.resolve", e);
                Log.Line("TownMiniGame resolve error: " + e.GetType().Name + ": " + e.Message);
            }
            return false;
        }

        // ---- 规则与状态查询 ----

        public static string CurrentScene()
        {
            try { return Application.loadedLevelName ?? ""; } catch { return ""; }
        }

        public static bool IsTargetTownScene(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return false;
            for (int i = 0; i < TargetTowns.Length; i++)
            {
                if (string.Equals(scene, TargetTowns[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string TownDisplayName(string scene)
        {
            if (string.Equals(scene, "M0005", StringComparison.OrdinalIgnoreCase)) return "杜康村";
            if (string.Equals(scene, "M0001", StringComparison.OrdinalIgnoreCase)) return "洛阳城";
            if (string.Equals(scene, "M0013", StringComparison.OrdinalIgnoreCase)) return "杭州城";
            if (string.Equals(scene, "M0019", StringComparison.OrdinalIgnoreCase)) return "成都城";
            return scene ?? "";
        }

        public static int GetPlayerMoney()
        {
            if (!EnsureResolved() || fPSInstance == null || fMoney == null) return 0;
            try
            {
                object ps = fPSInstance.GetValue(null);
                if (ps == null) return 0;
                object v = fMoney.GetValue(ps);
                return v is int ? (int)v : 0;
            }
            catch { return 0; }
        }

        public static float GetTownHour()
        {
            EnsureResolved();
            try
            {
                GameObject wt = GameObject.FindGameObjectWithTag("WorldTime");
                if (wt != null && tTodSky != null && fTodCycle != null)
                {
                    Component sky = wt.GetComponent(tTodSky);
                    if (sky != null)
                    {
                        object cycle = fTodCycle.GetValue(sky);
                        if (cycle != null)
                        {
                            if (fCycleHour == null) fCycleHour = Util.FindField(cycle.GetType(), "Hour");
                            if (fCycleHour != null) return Convert.ToSingle(fCycleHour.GetValue(cycle));
                        }
                    }
                }
                if (fPSInstance != null && fNowTime != null)
                {
                    object ps = fPSInstance.GetValue(null);
                    if (ps != null) return Convert.ToSingle(fNowTime.GetValue(ps));
                }
            }
            catch { }
            return -1f;
        }

        public static bool IsDevelopSkillUnlocked(int btnId)
        {
            if (!EnsureResolved() || fPSInstance == null || fDevelopBtnList == null) return false;
            try
            {
                object ps = fPSInstance.GetValue(null);
                if (ps == null) return false;
                IList list = fDevelopBtnList.GetValue(ps) as IList;
                if (list == null) return false;
                for (int i = 0; i < list.Count; i++)
                {
                    object node = list[i];
                    if (node == null) continue;
                    if (fBtnId == null) fBtnId = Util.FindField(node.GetType(), "m_iBtnID");
                    if (fBtnStatus == null) fBtnStatus = Util.FindField(node.GetType(), "m_bStatus");
                    if (fBtnId == null || fBtnStatus == null) return false;
                    object idObj = fBtnId.GetValue(node);
                    if (idObj is int && (int)idObj == btnId)
                    {
                        object stObj = fBtnStatus.GetValue(node);
                        return stObj is bool && (bool)stObj;
                    }
                }
            }
            catch (Exception e) { Errors.Record("townminigame.unlock", e); }
            return false;
        }

        public static bool CanOfferCraft(CraftKind kind)
        {
            if (kind == CraftKind.Blacksmith)
                return Config.EnableBlacksmith && IsDevelopSkillUnlocked(DevelopBtnBlacksmith);
            if (kind == CraftKind.Alchemy)
                return Config.EnableAlchemy && IsDevelopSkillUnlocked(DevelopBtnAlchemy);
            return false;
        }

        public static int GetRecipeCount(CraftKind kind)
        {
            if (!EnsureResolved() || fPSInstance == null || mGetBookIDList == null) return -1;
            try
            {
                object ps = fPSInstance.GetValue(null);
                if (ps == null) return -1;
                int sub = kind == CraftKind.Blacksmith ? 6 : 5;
                IList books = mGetBookIDList.Invoke(ps, new object[] { 1, sub }) as IList;
                return books != null ? books.Count : 0;
            }
            catch { return -1; }
        }

        public static CraftKind ClassifyStore(int storeId)
        {
            if (BlacksmithStores.Contains(storeId)) return CraftKind.Blacksmith;
            if (AlchemyStores.Contains(storeId)) return CraftKind.Alchemy;
            return CraftKind.None;
        }

        public static CraftKind MatchShopCraftKind(object mapTalkNode, out int matchedStoreId)
        {
            matchedStoreId = 0;
            if (mapTalkNode == null) return CraftKind.None;
            if (fButtonNodeList == null) fButtonNodeList = Util.FindField(mapTalkNode.GetType(), "m_MapTalkButtonNodeList");
            if (fButtonNodeList == null) return CraftKind.None;
            IList btns = fButtonNodeList.GetValue(mapTalkNode) as IList;
            if (btns == null) return CraftKind.None;

            for (int i = 0; i < btns.Count; i++)
            {
                object btn = btns[i];
                if (btn == null) continue;
                if (fBtnType == null) fBtnType = Util.FindField(btn.GetType(), "m_iButtonType");
                if (fBtnArg == null) fBtnArg = Util.FindField(btn.GetType(), "m_strBArg");
                if (fBtnType == null || fBtnArg == null) continue;

                object btypeObj = fBtnType.GetValue(btn);
                if (!(btypeObj is int) || (int)btypeObj != 3) continue;

                string arg = fBtnArg.GetValue(btn) as string;
                if (string.IsNullOrEmpty(arg)) continue;
                int sid;
                if (!int.TryParse(arg.Trim(), out sid)) continue;

                CraftKind kind = ClassifyStore(sid);
                if (kind != CraftKind.None)
                {
                    matchedStoreId = sid;
                    return kind;
                }
            }
            return CraftKind.None;
        }

        // ---- 主帧 Tick ----

        public static void Tick()
        {
            if (!EnsureResolved()) return;

            // 先推进进行中的开炉延迟结算会话（不受 m_bPlayerTalk=false 短路影响）
            if (session.Active)
                TickCraftSession();

            // 快路径：未对话且未保留注入状态时仅读取 1 个静态 bool
            bool inPlayerTalk = ReadStaticBool(fPlayerTalk);
            if (!inPlayerTalk)
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = session.Active ? ("session:" + session.Kind) : "idle";
                return;
            }

            string scene = CurrentScene();
            if (!IsTargetTownScene(scene))
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = "skip:scene(" + scene + ")";
                return;
            }

            if (ReadStaticBool(fUIDevelop) || ReadStaticBool(fBattle) || ReadStaticBool(fPlayingSmallGame) || ReadStaticBool(fMovie))
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = "skip:state";
                return;
            }

            object talkLayer = Util.GetLayer(tUITalk);
            if (!IsLayerUsable(talkLayer))
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = "skip:no-talk-layer";
                return;
            }

            bool isSelect = ReadBool(talkLayer, fTalkSelect);
            bool isTalkMovie = ReadBool(talkLayer, fTalkMovie);
            if (!isSelect || isTalkMovie)
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = isTalkMovie ? "skip:talk-movie" : "skip:not-select";
                return;
            }

            object node;
            IList btns;
            int dir;
            if (!TryGetCurrentTalkNode(talkLayer, out node, out btns, out dir))
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = "skip:no-node";
                return;
            }

            int storeId;
            CraftKind kind = MatchShopCraftKind(node, out storeId);
            if (kind == CraftKind.None)
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = "skip:non-target-talk";
                return;
            }

            if (!CanOfferCraft(kind))
            {
                if (injected.Active) RestoreInjectedSlot(true);
                LastState = "locked-or-disabled(" + kind + ",store=" + storeId + ")";
                return;
            }

            string sig = scene + "|" + node.GetHashCode() + "|" + kind + "|" + storeId + "|" + btns.Count;
            if (injected.Active && string.Equals(injected.Signature, sig, StringComparison.Ordinal))
            {
                if (injected.SlotGo != null && !injected.SlotGo.activeInHierarchy)
                {
                    RestoreInjectedSlot(false);
                }
                else
                {
                    LastState = "active(" + kind + ",store=" + storeId + ",slot=" + injected.SlotIndex + ")";
                    return;
                }
            }

            if (injected.Active) RestoreInjectedSlot(true);
            InjectIntoTalk(talkLayer, node, btns, dir, kind, storeId, sig);
        }

        static bool TryGetCurrentTalkNode(object talkLayer, out object node, out IList btns, out int dir)
        {
            node = null;
            btns = null;
            dir = 0;
            object ttn = fTalkTypeNode.GetValue(talkLayer);
            if (ttn == null) return false;
            if (fMapTalkNodeList == null) fMapTalkNodeList = Util.FindField(ttn.GetType(), "m_MapTalkNodeList");
            if (fMapTalkNodeList == null) return false;
            IList nodes = fMapTalkNodeList.GetValue(ttn) as IList;
            int idx = 0;
            try { object idxObj = fTalkIndex.GetValue(talkLayer); if (idxObj is int) idx = (int)idxObj; } catch { }
            if (nodes == null || idx < 0 || idx >= nodes.Count) return false;

            node = nodes[idx];
            if (node == null) return false;
            if (fImageDirection == null) fImageDirection = Util.FindField(node.GetType(), "m_iImageDirection");
            if (fButtonNodeList == null) fButtonNodeList = Util.FindField(node.GetType(), "m_MapTalkButtonNodeList");
            if (fImageDirection == null || fButtonNodeList == null) return false;

            object dirObj = fImageDirection.GetValue(node);
            dir = dirObj is int ? (int)dirObj : 0;
            btns = fButtonNodeList.GetValue(node) as IList;
            return btns != null;
        }

        static IList SelectListForDirection(object talkLayer, int dir)
        {
            FieldInfo fi = dir == 0 ? fLeftList : (dir == 1 ? fRightList : (dir == 2 ? fNoPaintedList : null));
            return fi != null ? (fi.GetValue(talkLayer) as IList) : null;
        }

        static void InjectIntoTalk(object talkLayer, object node, IList btns, int dir, CraftKind kind, int storeId, string sig)
        {
            IList uiSlots = SelectListForDirection(talkLayer, dir);
            int origCount = btns.Count;
            if (uiSlots == null || origCount < 0 || origCount >= uiSlots.Count)
            {
                LastState = "skip:no-free-slot(dir=" + dir + ",count=" + origCount + ")";
                return;
            }

            object slotCtrl = uiSlots[origCount];
            GameObject slotGo = Util.ControlGo(slotCtrl);
            if (slotCtrl == null || slotGo == null)
            {
                LastState = "skip:null-slot";
                return;
            }

            object listener = GetEventListener(slotCtrl, slotGo);
            if (listener == null)
            {
                LastState = "skip:no-listener";
                return;
            }

            Delegate origClick = fListenerOnClick.GetValue(listener) as Delegate;
            Delegate hookedClick = Delegate.CreateDelegate(tVoidDelegate, mOnInjectedClick);
            if (hookedClick == null)
            {
                LastState = "skip:delegate-create-failed";
                return;
            }

            Component labelComp = slotGo.GetComponent(tUILabel);
            BoxCollider bc = slotGo.GetComponent(typeof(BoxCollider)) as BoxCollider;

            injected.Active = true;
            injected.Signature = sig;
            injected.Kind = kind;
            injected.StoreId = storeId;
            injected.SlotIndex = origCount;
            injected.TalkLayer = talkLayer;
            injected.TalkNode = node;
            injected.SlotControl = slotCtrl;
            injected.SlotGo = slotGo;
            injected.Listener = listener;
            injected.OrigOnClick = origClick;
            injected.InjectedDelegate = hookedClick;
            injected.OrigWidth = 1160;
            if (labelComp != null)
            {
                try { object wObj = pLabelWidth.GetValue(labelComp, null); if (wObj is int) injected.OrigWidth = (int)wObj; } catch { }
            }
            injected.OrigColliderSize = bc != null ? bc.size : Vector3.zero;

            fListenerOnClick.SetValue(listener, hookedClick);
            slotGo.SetActive(true);
            RefreshInjectedLabel();

            LastState = "injected(" + kind + ",store=" + storeId + ",dir=" + dir + ",slot=" + origCount + ")";
            if (Config.Verbose) Log.Line(LastState);
        }

        static void RefreshInjectedLabel()
        {
            if (!injected.Active || injected.SlotGo == null || injected.SlotControl == null) return;
            Component labelComp = tUILabel != null ? injected.SlotGo.GetComponent(tUILabel) : null;
            BoxCollider bc = injected.SlotGo.GetComponent(typeof(BoxCollider)) as BoxCollider;
            if (labelComp != null && pLabelWidth != null)
                try { pLabelWidth.SetValue(labelComp, 1160, null); } catch { }

            string labelText = BuildOptionText(injected.SlotIndex, injected.Kind);
            pControlText.SetValue(injected.SlotControl, labelText, null);

            if (labelComp != null && pLabelWidth != null && pLabelPrintedSize != null)
            {
                try
                {
                    Ngui.ProcessLabel(labelComp);
                    object psObj = pLabelPrintedSize.GetValue(labelComp, null);
                    if (psObj is Vector2)
                    {
                        Vector2 ps = (Vector2)psObj;
                        int w = Mathf.CeilToInt(ps.x);
                        if (w < 40) w = 40;
                        pLabelWidth.SetValue(labelComp, w + 2, null);
                        if (bc != null)
                            bc.size = new Vector3(ps.x, ps.y, 0f);
                    }
                }
                catch { }
            }
        }

        static string BuildOptionText(int slotIndex, CraftKind kind)
        {
            string prefix = (slotIndex >= 0 && slotIndex < ChineseSlotPrefix.Length)
                ? ChineseSlotPrefix[slotIndex]
                : ((slotIndex + 1) + "、");
            string body = kind == CraftKind.Blacksmith ? "借用铁炉打铁" : "借用丹炉炼丹";
            int cost = Config.GetCraftCostMoney(kind);
            int mins = Config.GetCraftTimeMinutes(kind);
            if (cost <= 0 && mins <= 0)
                return prefix + body + "。";
            string suffix = "";
            if (cost > 0) suffix += cost + "钱";
            if (cost > 0 && mins > 0) suffix += "·";
            if (mins > 0) suffix += mins + "分钟";
            return prefix + body + "（" + suffix + "）。";
        }

        static object GetEventListener(object slotCtrl, GameObject slotGo)
        {
            object l = null;
            if (fControlListener != null)
            {
                try { l = fControlListener.GetValue(slotCtrl); } catch { }
            }
            if (l == null && mListenerGet != null && slotGo != null)
            {
                try { l = mListenerGet.Invoke(null, new object[] { slotGo }); } catch { }
            }
            return l;
        }

        // ---- 还原与点击拦截 ----

        public static void RestoreInjectedSlot(bool hideSlot)
        {
            if (!injected.Active) return;
            try
            {
                if (injected.Listener != null && fListenerOnClick != null)
                {
                    try
                    {
                        Delegate cur = fListenerOnClick.GetValue(injected.Listener) as Delegate;
                        if (cur == injected.InjectedDelegate)
                            fListenerOnClick.SetValue(injected.Listener, injected.OrigOnClick);
                    }
                    catch { }
                }
                if (injected.SlotGo != null)
                {
                    Component labelComp = tUILabel != null ? injected.SlotGo.GetComponent(tUILabel) : null;
                    if (labelComp != null && pLabelWidth != null)
                    {
                        try { pLabelWidth.SetValue(labelComp, 1160, null); } catch { }
                    }
                    BoxCollider bc = injected.SlotGo.GetComponent(typeof(BoxCollider)) as BoxCollider;
                    if (bc != null && injected.OrigColliderSize.sqrMagnitude > 0.01f)
                    {
                        try { bc.size = injected.OrigColliderSize; } catch { }
                    }
                    if (hideSlot)
                    {
                        if (injected.SlotControl != null && pControlText != null)
                        {
                            try { pControlText.SetValue(injected.SlotControl, "", null); } catch { }
                        }
                        injected.SlotGo.SetActive(false);
                    }
                }
            }
            catch (Exception e) { Errors.Record("townminigame.restore", e); }
            finally
            {
                injected.Active = false;
                injected.Signature = "";
                injected.Kind = CraftKind.None;
                injected.StoreId = 0;
                injected.TalkLayer = null;
                injected.TalkNode = null;
                injected.SlotControl = null;
                injected.SlotGo = null;
                injected.Listener = null;
                injected.OrigOnClick = null;
                injected.InjectedDelegate = null;
            }
        }

        public static void OnInjectedOptionClick(GameObject go)
        {
            if (!injected.Active || injected.SlotGo != go)
            {
                Log.Line("OnInjectedOptionClick called in stale state; ignoring");
                return;
            }

            Delegate origClick = injected.OrigOnClick;
            CraftKind kind = injected.Kind;
            object expectedTalk = injected.TalkLayer;
            object expectedNode = injected.TalkNode;

            object liveNode = null;
            IList btns;
            int dir;
            bool nodeMatch = IsLayerUsable(expectedTalk) &&
                             ReadBool(expectedTalk, fTalkSelect) &&
                             TryGetCurrentTalkNode(expectedTalk, out liveNode, out btns, out dir) &&
                             object.ReferenceEquals(liveNode, expectedNode);

            RestoreInjectedSlot(true);

            if (!TownMiniGameDriver.IsGateEnabled || !CanOfferCraft(kind) || !nodeMatch)
            {
                if (origClick != null)
                {
                    try { origClick.DynamicInvoke(new object[] { go }); } catch { }
                }
                return;
            }

            LaunchCraftGame(kind, true);
        }

        // ---- 安全拉起与延迟扣费/扣时会话 ----

        public static string LaunchCraftGame(CraftKind kind, bool closeActiveTalk)
        {
            if (kind == CraftKind.None) return "invalid craft kind";
            if (!EnsureResolved()) return "unresolved runtime types";

            try
            {
                if (closeActiveTalk)
                    CloseActiveTalkCleanly();

                if (mGameIsLoading != null && Convert.ToBoolean(mGameIsLoading.Invoke(null, null)))
                    return LastLaunchInfo = "denied:loading";
                if (ReadStaticBool(fBattle) || ReadStaticBool(fMovie) || ReadStaticBool(fPlayingSmallGame))
                    return LastLaunchInfo = "denied:busy(battle/movie/smallgame)";
                if (fSmallGameBundle != null && fSmallGameBundle.GetValue(null) == null)
                    return LastLaunchInfo = "denied:g_SmallGame-null";

                int costMoney = Config.GetCraftCostMoney(kind);
                int costMinutes = Config.GetCraftTimeMinutes(kind);
                int curMoney = GetPlayerMoney();
                if (costMoney > 0 && curMoney < costMoney)
                {
                    string tip = "金钱不足（" + (kind == CraftKind.Blacksmith ? "打铁" : "炼丹") +
                                 "需 " + costMoney + " 钱，当前仅 " + curMoney + " 钱）";
                    ShowMapMessage(tip);
                    LastLaunchInfo = "denied:insufficient-money(" + curMoney + "<" + costMoney + ")";
                    if (Config.Verbose) Log.Line(LastLaunchInfo);
                    return LastLaunchInfo;
                }

                // 拉起前同步城镇当前时钟到 PlayerStatus.m_fNowTime (+0h)，保证不选配方退出时时间原封不动。
                SyncPlayerNowTimeFromWorld();

                object ps = fPSInstance != null ? fPSInstance.GetValue(null) : null;
                if (ps != null)
                {
                    if (fTreasureBoxId != null) fTreasureBoxId.SetValue(ps, "");
                    if (fSpecialGame != null) fSpecialGame.SetValue(ps, 0);
                    if (fBtnToSmallGame != null) fBtnToSmallGame.SetValue(ps, false);
                }

                string gameName = kind == CraftKind.Blacksmith ? "Blacksmith" : "Alchemy";
                fCFormOpen.SetValue(null, true);
                bool ok = Convert.ToBoolean(mPrefabSmallGame.Invoke(null, new object[] { gameName }));
                if (!ok)
                {
                    fCFormOpen.SetValue(null, false);
                    return LastLaunchInfo = "failed:PrefabSmallGame(" + gameName + ") returned false";
                }

                session.Active = true;
                session.Kind = kind;
                session.CostMoney = costMoney;
                session.CostMinutes = costMinutes;
                session.ExpectedFormName = kind == CraftKind.Blacksmith ? "cFormBlacksmith" : "cFormAlchemy";
                session.SeenOpen = true;
                session.CraftStarted = false;

                TotalLaunches++;
                LastLaunchInfo = "launched:" + gameName + " scene=" + CurrentScene() +
                                 " pendingCost=" + costMoney + "$/" + costMinutes + "m recipes=" + GetRecipeCount(kind);
                if (Config.Verbose) Log.Line(LastLaunchInfo);
                return LastLaunchInfo;
            }
            catch (Exception e)
            {
                try { if (fCFormOpen != null) fCFormOpen.SetValue(null, false); } catch { }
                Errors.Record("townminigame.launch", e);
                return LastLaunchInfo = "error:" + e.GetType().Name + ":" + e.Message;
            }
        }

        static object FindSessionCraftLayer(string expectedFormName)
        {
            if (tUIAlchemy == null) return null;
            Transform ur = Util.UiRootTransform();
            if (ur != null)
            {
                for (int i = 0; i < ur.childCount; i++)
                {
                    Transform ch = ur.GetChild(i);
                    if (ch == null) continue;
                    if (!string.IsNullOrEmpty(expectedFormName) &&
                        ch.gameObject.name.IndexOf(expectedFormName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Component c = ch.GetComponent(tUIAlchemy) ?? ch.GetComponentInChildren(tUIAlchemy);
                        if (c != null) return c;
                    }
                }
                for (int i = 0; i < ur.childCount; i++)
                {
                    Transform ch = ur.GetChild(i);
                    if (ch == null) continue;
                    Component c = ch.GetComponent(tUIAlchemy) ?? ch.GetComponentInChildren(tUIAlchemy);
                    if (c != null && IsControlActive(c, fAlchGroup)) return c;
                }
            }
            return Util.GetLayer(tUIAlchemy);
        }

        static bool IsControlActive(object layer, FieldInfo field)
        {
            if (layer == null || field == null) return false;
            try
            {
                GameObject go = Util.ControlGo(field.GetValue(layer));
                return go != null && go.activeInHierarchy;
            }
            catch { return false; }
        }

        static void TickCraftSession()
        {
            if (!session.Active) return;

            object layer = FindSessionCraftLayer(session.ExpectedFormName);
            bool cFormOpen = ReadStaticBool(fCFormOpen);
            bool groupActive = IsControlActive(layer, fAlchGroup);
            if (cFormOpen || groupActive) session.SeenOpen = true;

            if (layer != null && groupActive)
            {
                bool bowlActive = IsControlActive(layer, fAlchBowl);
                bool endBgActive = IsControlActive(layer, fAlchEndBg);
                bool startGroupActive = IsControlActive(layer, fAlchStartGroup);

                if (bowlActive || endBgActive)
                    session.CraftStarted = true;

                // 若玩家在同一炉灶界面连续返选配方开炉，前一次已在炉面结束并切回选方时先结算一次
                if (session.CraftStarted && !bowlActive && !endBgActive && startGroupActive)
                {
                    SettleCraftCost(session.Kind, session.CostMoney, session.CostMinutes);
                    session.CraftStarted = false;
                }
            }

            if (session.SeenOpen && !cFormOpen && (layer == null || !groupActive))
            {
                bool started = session.CraftStarted;
                CraftKind k = session.Kind;
                int money = session.CostMoney;
                int mins = session.CostMinutes;

                session.Active = false;
                session.SeenOpen = false;
                session.CraftStarted = false;

                if (!started)
                {
                    TotalCancelledFree++;
                    LastLaunchInfo = "cancelled-no-recipe(" + k + "):0$/0m";
                    if (Config.Verbose) Log.Line(LastLaunchInfo);
                }
                else
                {
                    SettleCraftCost(k, money, mins);
                }
            }
        }

        static void SettleCraftCost(CraftKind kind, int costMoney, int costMinutes)
        {
            try
            {
                if (costMoney > 0) DeductPlayerMoney(costMoney);
                if (costMinutes > 0) AdvanceTownTimeAfterExit(costMinutes / 60f);

                TotalSettled++;
                LastLaunchInfo = "settled(" + kind + "):-" + costMoney + "$,-" + costMinutes + "m";
                if (Config.Verbose) Log.Line(LastLaunchInfo);

                if (costMoney > 0 || costMinutes > 0)
                {
                    string name = kind == CraftKind.Blacksmith ? "打铁" : "炼丹";
                    string msg = name + "完成：";
                    if (costMoney > 0) msg += "花费 " + costMoney + " 钱";
                    if (costMoney > 0 && costMinutes > 0) msg += "，";
                    if (costMinutes > 0) msg += "经过 " + costMinutes + " 分钟";
                    ShowMapMessage(msg);
                }
            }
            catch (Exception e)
            {
                Errors.Record("townminigame.settle", e);
            }
        }

        static void DeductPlayerMoney(int amount)
        {
            if (amount <= 0 || fPSInstance == null) return;
            object ps = fPSInstance.GetValue(null);
            if (ps == null) return;
            if (mLessMoney != null)
            {
                mLessMoney.Invoke(ps, new object[] { amount });
                return;
            }
            if (fMoney != null)
            {
                int cur = (int)fMoney.GetValue(ps);
                int next = cur - amount;
                if (next < 0) next = 0;
                fMoney.SetValue(ps, next);
            }
        }

        public static bool CloseActiveCraftWindow()
        {
            if (!EnsureResolved() || tUIAlchemy == null || mAlchClose == null) return false;
            Transform ur = Util.UiRootTransform();
            if (ur == null) return false;
            for (int i = 0; i < ur.childCount; i++)
            {
                Transform ch = ur.GetChild(i);
                if (ch == null) continue;
                Component c = ch.GetComponent(tUIAlchemy) ?? ch.GetComponentInChildren(tUIAlchemy);
                if (c != null && IsControlActive(c, fAlchGroup))
                {
                    try { mAlchClose.Invoke(c, new object[] { null }); return true; }
                    catch { }
                }
            }
            return false;
        }

        static void ShowMapMessage(string text)
        {
            if (string.IsNullOrEmpty(text) || tUIMapMessage == null || mMapMsgSetMsg == null) return;
            try
            {
                object mm = Util.GetLayer(tUIMapMessage);
                if (mm == null)
                {
                    Transform ur = Util.UiRootTransform();
                    if (ur != null)
                    {
                        for (int i = 0; i < ur.childCount; i++)
                        {
                            Transform ch = ur.GetChild(i);
                            if (ch == null) continue;
                            mm = ch.GetComponent(tUIMapMessage) ?? ch.GetComponentInChildren(tUIMapMessage);
                            if (mm != null) break;
                        }
                    }
                }
                if (mm != null) mMapMsgSetMsg.Invoke(mm, new object[] { text });
            }
            catch (Exception e) { Errors.Record("townminigame.toast", e); }
        }

        static void CloseActiveTalkCleanly()
        {
            object talkLayer = Util.GetLayer(tUITalk);
            if (IsLayerUsable(talkLayer))
            {
                if (fTalkSelect != null) fTalkSelect.SetValue(talkLayer, false);
                if (fTalkButtonType != null) fTalkButtonType.SetValue(talkLayer, -1);
                if (mTalkResetData != null) mTalkResetData.Invoke(talkLayer, null);
            }
            try
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player != null && tPlayerController != null && mPlayerTalkStop != null)
                {
                    Component pc = player.GetComponent(tPlayerController);
                    if (pc != null) mPlayerTalkStop.Invoke(pc, null);
                }
            }
            catch { }
        }

        static void SyncPlayerNowTimeFromWorld()
        {
            if (fPSInstance == null || fNowTime == null) return;
            object ps = fPSInstance.GetValue(null);
            if (ps == null) return;
            float hour = GetTownHour();
            if (hour >= 0f)
            {
                while (hour >= 24f) hour -= 24f;
                fNowTime.SetValue(ps, hour);
            }
        }

        static void AdvanceTownTimeAfterExit(float addHours)
        {
            if (addHours <= 0f) return;
            try
            {
                float curHour = GetTownHour();
                if (curHour < 0f) return;
                float nextHour = curHour + addHours;
                int dayDelta = 0;
                while (nextHour >= 24f)
                {
                    nextHour -= 24f;
                    dayDelta++;
                }

                object ps = fPSInstance != null ? fPSInstance.GetValue(null) : null;
                if (ps != null && fNowTime != null)
                    fNowTime.SetValue(ps, nextHour);

                GameObject wt = GameObject.FindGameObjectWithTag("WorldTime");
                if (wt != null)
                {
                    if (tTodSky != null && fTodCycle != null)
                    {
                        Component sky = wt.GetComponent(tTodSky);
                        if (sky != null)
                        {
                            object cycle = fTodCycle.GetValue(sky);
                            if (cycle != null)
                            {
                                if (fCycleHour == null) fCycleHour = Util.FindField(cycle.GetType(), "Hour");
                                if (fCycleHour != null) fCycleHour.SetValue(cycle, nextHour);
                                if (dayDelta > 0)
                                {
                                    if (fCycleDay == null) fCycleDay = Util.FindField(cycle.GetType(), "Day");
                                    if (fCycleDay != null)
                                    {
                                        int curDay = Convert.ToInt32(fCycleDay.GetValue(cycle));
                                        fCycleDay.SetValue(cycle, curDay + dayDelta);
                                    }
                                }
                            }
                        }
                    }
                    if (tTodTime != null)
                    {
                        Component todTime = wt.GetComponent(tTodTime);
                        if (todTime != null)
                        {
                            if (fTodSkyTime != null) fTodSkyTime.SetValue(todTime, nextHour);
                            if (mTodCheckRange != null) mTodCheckRange.Invoke(todTime, null);
                        }
                    }
                }
            }
            catch (Exception e) { Errors.Record("townminigame.advanceTime", e); }
        }

        // ---- 查询 MapTalkManager / 测试辅助 ----

        public static CraftKind ProbeTalkGroup(string groupId, out int ordIndex, out int storeId, out int btnCount, out int imgDir)
        {
            ordIndex = -1;
            storeId = 0;
            btnCount = 0;
            imgDir = -1;
            if (!EnsureResolved() || pGameMapTalkData == null || string.IsNullOrEmpty(groupId))
                return CraftKind.None;

            try
            {
                object mgr = pGameMapTalkData.GetValue(null, null);
                if (mgr == null) return CraftKind.None;
                if (mGetMapTalkTypeNode == null) mGetMapTalkTypeNode = Util.MethodByArity(mgr.GetType(), "GetMapTalkTypeNode", 1);
                if (mGetMapTalkTypeNode == null) return CraftKind.None;
                object ttn = mGetMapTalkTypeNode.Invoke(mgr, new object[] { groupId });
                if (ttn == null) return CraftKind.None;
                if (fMapTalkNodeList == null) fMapTalkNodeList = Util.FindField(ttn.GetType(), "m_MapTalkNodeList");
                IList nodes = fMapTalkNodeList != null ? (fMapTalkNodeList.GetValue(ttn) as IList) : null;
                if (nodes == null) return CraftKind.None;

                for (int i = 0; i < nodes.Count; i++)
                {
                    object n = nodes[i];
                    if (n == null) continue;
                    int sid;
                    CraftKind k = MatchShopCraftKind(n, out sid);
                    if (k != CraftKind.None)
                    {
                        ordIndex = i;
                        storeId = sid;
                        IList bs = fButtonNodeList != null ? (fButtonNodeList.GetValue(n) as IList) : null;
                        btnCount = bs != null ? bs.Count : 0;
                        if (fImageDirection == null) fImageDirection = Util.FindField(n.GetType(), "m_iImageDirection");
                        object dObj = fImageDirection != null ? fImageDirection.GetValue(n) : null;
                        imgDir = dObj is int ? (int)dObj : 0;
                        return k;
                    }
                }
            }
            catch { }
            return CraftKind.None;
        }

        public static string PreviewTalkGroup(string groupId)
        {
            if (!EnsureResolved() || string.IsNullOrEmpty(groupId)) return "unresolved";
            object talkLayer = Util.GetLayer(tUITalk);
            if (talkLayer == null) return "no UITalk layer";
            if (mTalkSetMsg == null) return "UITalk.SetTalkMsg missing";

            int ord, sid, bcnt, dir;
            CraftKind kind = ProbeTalkGroup(groupId, out ord, out sid, out bcnt, out dir);
            try
            {
                GameObject talkGo = Util.ControlGo(talkLayer);
                if (talkGo != null) talkGo.SetActive(true);
                if (fTalkClickBack != null)
                {
                    GameObject cbGo = Util.ControlGo(fTalkClickBack.GetValue(talkLayer));
                    if (cbGo != null) cbGo.SetActive(true);
                }
                if (fPlayerTalk != null) fPlayerTalk.SetValue(null, true);
                if (fTalkSelect != null) fTalkSelect.SetValue(talkLayer, false);
                mTalkSetMsg.Invoke(talkLayer, new object[] { groupId });

                if (ord > 0 && fTalkIndex != null && mTalkSetIcon != null)
                {
                    if (mTalkResetVisible != null) mTalkResetVisible.Invoke(talkLayer, null);
                    fTalkIndex.SetValue(talkLayer, ord);
                    mTalkSetIcon.Invoke(talkLayer, null);
                }
                return "previewing " + groupId + " ord=" + ord + " kind=" + kind + " store=" + sid + " dir=" + dir;
            }
            catch (Exception e)
            {
                Errors.Record("townminigame.preview", e);
                return "preview error: " + e.Message;
            }
        }

        public static bool TriggerInjectedClickForTest()
        {
            if (!injected.Active || injected.SlotGo == null) return false;
            OnInjectedOptionClick(injected.SlotGo);
            return true;
        }

        // ---- 小工具 ----

        static bool ReadStaticBool(FieldInfo fi)
        {
            if (fi == null) return false;
            try { object v = fi.GetValue(null); return v is bool && (bool)v; }
            catch { return false; }
        }

        static bool ReadBool(object obj, FieldInfo fi)
        {
            if (obj == null || fi == null) return false;
            try { object v = fi.GetValue(obj); return v is bool && (bool)v; }
            catch { return false; }
        }

        static bool IsLayerUsable(object layer)
        {
            if (layer == null) return false;
            UnityEngine.Object uo = layer as UnityEngine.Object;
            if (uo != null && uo == null) return false;
            Component c = layer as Component;
            if (c != null && c.gameObject != null && !c.gameObject.activeInHierarchy) return false;
            return true;
        }
    }
}
