// BattleEngine.cs - 战斗状态探测、安全门控与 100% 原版胜负结算执行器。
//
// 依据原版 IL（BattleControl.ScheduleEndGame / GameControlTB.BattleEnded / UINGUI._OnBattleEnd）：
//   UnitControl.instance.bBattleOver = true;
//   UnitControl.instance.iWinFaction = vicFactionId;   // 0 = 玩家战胜, 1 = 玩家战败
//   GameControlTB.BattleEnded(vicFactionId);
//
// 触发后由游戏原版完整接管：
//   1. BattleControl.OnGameOver(vicFactionId)：播胜负 BGM + 执行战后剧情触发器（TriggerType 7/8）
//   2. UINGUI._OnBattleEnd(vicFactionId)：隐藏技能栏 → 等待战后对话结束 → 弹出原版胜负结算面板
//   3. 点击结算继续 → BattleControl.EndBattle(vicFactionId)：发放 m_iRewardID / m_iFailResultID 并返回原场景
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace QuickBattle
{
    public sealed class BattleSnapshot
    {
        public bool InBattle;
        public bool CanTrigger;
        public string DenyReason = "";
        public int BattleId;
        public int Round;
        public int PlayerFactionId;
        public int AllyAlive;
        public int EnemyAlive;
        public bool ActionInProgress;
        public bool IsPlacement;
        public bool IsBattleTalk;
    }

    public static class BattleEngine
    {
        static bool resolved;
        static Type tBattleControl;
        static Type tGameControlTB;
        static Type tUnitControl;
        static Type tUINGUI;
        static Type tGameGlobal;
        static Type tGame;

        static FieldInfo fBcInstance;
        static FieldInfo fGcInstance;
        static FieldInfo fGcBattleEnded;
        static FieldInfo fGcActionInProgress;
        static FieldInfo fGcRoundCounter;
        static FieldInfo fUcInstance;
        static FieldInfo fUiInstance;
        static FieldInfo fGgBattle;
        static FieldInfo fGgBattleTalk;

        static MethodInfo mIsLoading;
        static MethodInfo mBattleEnded;
        static MethodInfo mGetPlayerFactionID;
        static MethodInfo mIsPlacement;
        static MethodInfo mGetUnitsOfFaction;
        static MethodInfo mGetAllHostile;
        static MethodInfo mDisplayMsg;

        // 动作进行中时的延迟队列（0=无，1=待战胜，-1=待战败）
        static int pendingOutcome;
        static float pendingSince;
        const float MaxActionWaitSec = 2.5f;

        public static bool HasPendingOutcome { get { return pendingOutcome != 0; } }

        public static void ClearPending()
        {
            pendingOutcome = 0;
        }

        public static bool ResolveTypes(out string note)
        {
            if (!resolved)
            {
                resolved = true;
                tBattleControl = Util.Find("BattleControl");
                tGameControlTB = Util.Find("GameControlTB");
                tUnitControl = Util.Find("UnitControl");
                tUINGUI = Util.Find("UINGUI");
                tGameGlobal = Util.Find("GameGlobal");
                tGame = Util.Find("Game");

                BindingFlags stat = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                BindingFlags inst = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                BindingFlags both = stat | inst;

                if (tBattleControl != null) fBcInstance = tBattleControl.GetField("instance", stat);
                if (tGameControlTB != null)
                {
                    fGcInstance = tGameControlTB.GetField("instance", stat);
                    fGcBattleEnded = tGameControlTB.GetField("battleEnded", stat);
                    fGcActionInProgress = tGameControlTB.GetField("actionInProgress", stat);
                    fGcRoundCounter = tGameControlTB.GetField("roundCounter", stat);
                    mBattleEnded = tGameControlTB.GetMethod("BattleEnded", both, null, new Type[] { typeof(int) }, null);
                    mGetPlayerFactionID = tGameControlTB.GetMethod("GetPlayerFactionID", both, null, Type.EmptyTypes, null);
                    mIsPlacement = tGameControlTB.GetMethod("IsUnitPlacementState", both, null, Type.EmptyTypes, null);
                }
                if (tUnitControl != null)
                {
                    fUcInstance = tUnitControl.GetField("instance", stat);
                    mGetUnitsOfFaction = tUnitControl.GetMethod("GetAllUnitsOfFaction", both, null, new Type[] { typeof(int) }, null);
                    mGetAllHostile = tUnitControl.GetMethod("GetAllHostile", both, null, new Type[] { typeof(int) }, null);
                }
                if (tUINGUI != null)
                {
                    fUiInstance = tUINGUI.GetField("instance", stat);
                    mDisplayMsg = tUINGUI.GetMethod("OnDisplayMessage", inst, null, new Type[] { typeof(string) }, null);
                    if (mDisplayMsg == null)
                        mDisplayMsg = tUINGUI.GetMethod("DisplayMessage", both, null, new Type[] { typeof(string) }, null);
                }
                if (tGameGlobal != null)
                {
                    fGgBattle = tGameGlobal.GetField("m_bBattle", stat);
                    fGgBattleTalk = tGameGlobal.GetField("m_bBattleTalk", stat);
                }
                if (tGame != null)
                    mIsLoading = tGame.GetMethod("IsLoading", stat, null, Type.EmptyTypes, null);
            }

            List<string> missing = new List<string>();
            if (tBattleControl == null || fBcInstance == null) missing.Add("BattleControl.instance");
            if (tGameControlTB == null || fGcInstance == null || mBattleEnded == null) missing.Add("GameControlTB.BattleEnded");
            if (tUnitControl == null || fUcInstance == null) missing.Add("UnitControl.instance");
            if (tUINGUI == null || fUiInstance == null) missing.Add("UINGUI.instance");
            if (fGgBattle == null) missing.Add("GameGlobal.m_bBattle");

            if (missing.Count == 0)
            {
                note = "BattleControl + GameControlTB.BattleEnded + UnitControl + UINGUI + GameGlobal";
                return true;
            }
            note = "missing: " + string.Join(", ", missing.ToArray());
            return false;
        }

        public static bool IsInBattleQuick()
        {
            string s;
            if (!ResolveTypes(out s)) return false;
            try
            {
                if (!StaticBool(fGgBattle)) return false;
                UnityEngine.Object uo = fUiInstance.GetValue(null) as UnityEngine.Object;
                return uo != null;
            }
            catch { return false; }
        }

        public static Component GetLiveUINGUI()
        {
            string s;
            if (!ResolveTypes(out s)) return null;
            try { return fUiInstance.GetValue(null) as Component; }
            catch { return null; }
        }

        public static BattleSnapshot Probe()
        {
            BattleSnapshot snap = new BattleSnapshot();
            string note;
            if (!ResolveTypes(out note))
            {
                snap.DenyReason = "反射未就绪: " + note;
                return snap;
            }

            try
            {
                if (IsLoading())
                {
                    snap.DenyReason = "场景加载中";
                    return snap;
                }

                bool bFlag = StaticBool(fGgBattle);
                UnityEngine.Object bc = fBcInstance.GetValue(null) as UnityEngine.Object;
                UnityEngine.Object gc = fGcInstance.GetValue(null) as UnityEngine.Object;
                UnityEngine.Object uc = fUcInstance.GetValue(null) as UnityEngine.Object;
                UnityEngine.Object ui = fUiInstance.GetValue(null) as UnityEngine.Object;

                if (!bFlag || bc == null || gc == null || uc == null || ui == null)
                {
                    snap.DenyReason = "当前不在战斗中";
                    return snap;
                }

                snap.InBattle = true;
                snap.BattleId = IntField(bc, "iLastBattleID");
                snap.Round = StaticInt(fGcRoundCounter);
                snap.ActionInProgress = StaticBool(fGcActionInProgress);
                snap.IsBattleTalk = StaticBool(fGgBattleTalk);
                snap.IsPlacement = InvokeBool(mIsPlacement, gc);
                snap.PlayerFactionId = InvokeInt(mGetPlayerFactionID, gc, 0);

                // 统计存活我方与敌方单位数
                IList allies = InvokeList(mGetUnitsOfFaction, uc, snap.PlayerFactionId);
                IList foes = InvokeList(mGetAllHostile, uc, snap.PlayerFactionId);
                snap.AllyAlive = CountAlive(allies);
                snap.EnemyAlive = CountAlive(foes);

                // 已经结束/结算中
                if (StaticBool(fGcBattleEnded) || BoolField(uc, "bBattleOver") || BoolField(ui, "bBattleEnd"))
                {
                    snap.DenyReason = "战斗已进入结算";
                    return snap;
                }

                // 战斗布阵尚未完成
                if (snap.IsPlacement)
                {
                    snap.DenyReason = "布阵阶段中";
                    return snap;
                }

                // 战中剧情对话播放中
                if (snap.IsBattleTalk)
                {
                    snap.DenyReason = "战中对话进行中";
                    return snap;
                }

                // 战斗暂停/结束菜单或战斗道具背包开启中
                if (IsComponentFlagTrue(ui, "uiPauseMenu", "isOn"))
                {
                    snap.DenyReason = "暂停菜单已打开";
                    return snap;
                }
                GameObject overObj = FieldGameObject(ui, "uiGameOverMenu", "thisObj");
                if (overObj != null && overObj.activeInHierarchy)
                {
                    snap.DenyReason = "胜负界面已显示";
                    return snap;
                }
                GameObject relayBag = FieldControlGo(ui, "uiRelay", "m_BackpackGroup");
                if (relayBag != null && relayBag.activeInHierarchy)
                {
                    snap.DenyReason = "战斗道具栏开启中";
                    return snap;
                }

                // F9 Mod 管理器开启时不响应
                GameObject mgr = Util.FindUiChild("cFormModManager");
                if (mgr != null && mgr.activeInHierarchy)
                {
                    snap.DenyReason = "Mod 管理器已打开";
                    return snap;
                }

                snap.CanTrigger = true;
                return snap;
            }
            catch (Exception ex)
            {
                snap.DenyReason = "探测异常: " + ex.Message;
                return snap;
            }
        }

        // 发起直接战胜/战败（若正处于动作协程中，自动顺延到动作结束首帧执行，防卡协程）
        public static bool QueueOutcome(bool win)
        {
            BattleSnapshot snap = Probe();
            if (!snap.CanTrigger)
            {
                if (Config.Verbose) Log.Line("QueueOutcome denied: " + snap.DenyReason);
                if (snap.InBattle && snap.IsPlacement)
                    ShowBattleToast("请先完成布阵后再使用快速战斗");
                return false;
            }

            if (!snap.ActionInProgress)
                return ExecuteNow(win, snap);

            pendingOutcome = win ? 1 : -1;
            pendingSince = Time.realtimeSinceStartup;
            ShowBattleToast("等待当前动作结束后" + (win ? "直接战胜" : "直接战败") + "…");
            Log.Line("queued quick battle " + (win ? "WIN" : "LOSE") + " (waiting for actionInProgress=false)");
            return true;
        }

        public static void TickPending()
        {
            if (pendingOutcome == 0) return;

            BattleSnapshot snap = Probe();
            if (!snap.InBattle || (!snap.CanTrigger && !snap.ActionInProgress))
            {
                pendingOutcome = 0;
                return;
            }

            bool timedOut = (Time.realtimeSinceStartup - pendingSince) >= MaxActionWaitSec;
            if (!snap.ActionInProgress || timedOut)
            {
                bool win = pendingOutcome > 0;
                pendingOutcome = 0;
                ExecuteNow(win, snap);
            }
        }

        static bool ExecuteNow(bool win, BattleSnapshot snap)
        {
            try
            {
                object uc = fUcInstance.GetValue(null);
                object gc = fGcInstance.GetValue(null);
                if (uc == null || gc == null) return false;

                int vicFactionId = win ? snap.PlayerFactionId : (snap.PlayerFactionId == 0 ? 1 : 0);

                Ngui.Set(uc, "bBattleOver", true);
                Ngui.Set(uc, "iWinFaction", vicFactionId);
                mBattleEnded.Invoke(mBattleEnded.IsStatic ? null : gc, new object[] { vicFactionId });

                Log.Line("executed quick battle " + (win ? "VICTORY" : "DEFEAT") +
                         " (battleId=" + snap.BattleId + " round=" + snap.Round +
                         " vicFaction=" + vicFactionId + ")");
                return true;
            }
            catch (Exception ex)
            {
                Errors.Record("battle.exec", ex);
                Log.Line("ExecuteNow error: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        public static void ShowBattleToast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try
            {
                Component ui = GetLiveUINGUI();
                if (ui != null && mDisplayMsg != null)
                    mDisplayMsg.Invoke(mDisplayMsg.IsStatic ? null : (object)ui, new object[] { msg });
            }
            catch { }
        }

        // ---------------------------------------------------------------- 反射辅助

        static bool IsLoading()
        {
            if (mIsLoading == null) return false;
            try
            {
                object v = mIsLoading.Invoke(null, null);
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        static bool StaticBool(FieldInfo f)
        {
            if (f == null) return false;
            try { object v = f.GetValue(null); return v is bool && (bool)v; }
            catch { return false; }
        }

        static int StaticInt(FieldInfo f)
        {
            if (f == null) return 0;
            try { object v = f.GetValue(null); return v is int ? (int)v : 0; }
            catch { return 0; }
        }

        static bool BoolField(object o, string name)
        {
            object v = Ngui.Get(o, name);
            return v is bool && (bool)v;
        }

        static int IntField(object o, string name)
        {
            object v = Ngui.Get(o, name);
            return v is int ? (int)v : 0;
        }

        static bool InvokeBool(MethodInfo m, object target)
        {
            if (m == null) return false;
            try
            {
                object v = m.Invoke(m.IsStatic ? null : target, null);
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        static int InvokeInt(MethodInfo m, object target, int fallback)
        {
            if (m == null) return fallback;
            try
            {
                object v = m.Invoke(m.IsStatic ? null : target, null);
                return v is int ? (int)v : fallback;
            }
            catch { return fallback; }
        }

        static IList InvokeList(MethodInfo m, object target, int arg)
        {
            if (m == null) return null;
            try { return m.Invoke(m.IsStatic ? null : target, new object[] { arg }) as IList; }
            catch { return null; }
        }

        static int CountAlive(IList list)
        {
            if (list == null) return 0;
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                UnityEngine.Object uo = list[i] as UnityEngine.Object;
                if (uo == null) continue;
                object destroyed = Ngui.Get(uo, "destroyed");
                if (destroyed is bool && (bool)destroyed) continue;
                n++;
            }
            return n;
        }

        static bool IsComponentFlagTrue(object owner, string subField, string boolField)
        {
            object sub = Ngui.Get(owner, subField);
            if (sub == null) return false;
            UnityEngine.Object uo = sub as UnityEngine.Object;
            if (uo == null) return false;
            return BoolField(sub, boolField);
        }

        static GameObject FieldGameObject(object owner, string subField, string goField)
        {
            object sub = Ngui.Get(owner, subField);
            if (sub == null) return null;
            return Ngui.Get(sub, goField) as GameObject;
        }

        static GameObject FieldControlGo(object owner, string subField, string ctrlField)
        {
            object sub = Ngui.Get(owner, subField);
            if (sub == null) return null;
            object ctrl = Ngui.Get(sub, ctrlField);
            if (ctrl == null) return null;
            object g = Ngui.Get(ctrl, "GameObject");
            if (g is GameObject) return (GameObject)g;
            return Ngui.Get(ctrl, "gameObject") as GameObject;
        }
    }
}
