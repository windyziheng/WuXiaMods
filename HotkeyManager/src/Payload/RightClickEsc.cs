// RightClickEsc.cs - 全局鼠标右键快捷返回（等效 ESC），含防拖拽误触、战斗/画作保护与 NGUI OnClick 屏蔽。
using System;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace HotkeyManager
{
    public static class RightClickEsc
    {
        const float DragThresholdSqr = 12f * 12f;

        public static long TotalTriggers { get; private set; }
        public static long TotalItemBlocks { get; private set; }
        public static bool UiGuardAttached { get; private set; }

        static int cachedFrame = -1;
        static bool pressed;
        static bool consumed;
        static bool battleBlockUp;
        static bool paintingBlockUp;
        static bool itemBlockUp;
        static int itemBlockPressFrame = -1;
        static Vector3 pressPos;
        static float maxDragSqr;
        static int syntheticEscFrame = -1;
        static int consumedEscFrame = -1;
        static int simPendingFrame = -1;

        // 反射缓存（懒解析）
        static bool resolvedGameTypes;
        static Type tGameGlobal, tUINGUI, tUnitControl, tGameControlTB, tUIDevelop, tControl;
        static FieldInfo fBattle, fLoading;
        static FieldInfo fUinguiInst, fUiUnitInfo, fUnitInfoIsOn;
        static FieldInfo fSelectedUnit, fHoveredUnit;
        static MethodInfo mPendingAbility, mPendingItem, mIsCursorOnUi;
        static FieldInfo fGamePainting;
        static MethodInfo mCtrlGetGo;

        static bool resolvedUiCam;
        static Type tUiCamera, tBoolDel;
        static FieldInfo fOnPress, fCurrentTouchId, fCurrentTouch, fClickNotif, fHoveredObject;
        static Delegate pressHookDel;
        static MethodInfo mOnUiPress;

        public static void EnsureFrame()
        {
            int f = Time.frameCount;
            if (cachedFrame == f) return;
            cachedFrame = f;

            if (simPendingFrame >= 0 && f >= simPendingFrame)
            {
                simPendingFrame = -1;
                if (HotkeyRegistry.RightClickEscEnabled && !IsLoadingNow() && !HotkeyEngine.IsCapturingOrCooling())
                {
                    if (IsHoveringItemNow())
                    {
                        TotalItemBlocks++;
                    }
                    else
                    {
                        syntheticEscFrame = f;
                        TotalTriggers++;
                    }
                }
            }

            if (Input.GetMouseButtonDown(1))
            {
                pressed = true;
                consumed = false;
                pressPos = Input.mousePosition;
                maxDragSqr = 0f;
                battleBlockUp = ShouldBlockRightClickInBattle();
                paintingBlockUp = IsPaintingQuizActive();
                itemBlockUp = (itemBlockPressFrame == f) || IsHoveringItemNow();
            }

            if (pressed && Input.GetMouseButton(1))
            {
                Vector3 d = Input.mousePosition - pressPos;
                float sq = d.sqrMagnitude;
                if (sq > maxDragSqr) maxDragSqr = sq;
            }

            if (Input.GetMouseButtonUp(1))
            {
                if (pressed)
                {
                    bool blockedByItem = itemBlockUp || IsHoveringItemNow();
                    if (HotkeyRegistry.RightClickEscEnabled &&
                        !consumed &&
                        maxDragSqr <= DragThresholdSqr &&
                        !battleBlockUp &&
                        !paintingBlockUp &&
                        !IsLoadingNow() &&
                        !HotkeyEngine.IsCapturingOrCooling())
                    {
                        if (blockedByItem)
                        {
                            TotalItemBlocks++;
                        }
                        else
                        {
                            syntheticEscFrame = f;
                            TotalTriggers++;
                        }
                    }
                    pressed = false;
                    consumed = false;
                    battleBlockUp = false;
                    paintingBlockUp = false;
                    itemBlockUp = false;
                }
            }
        }

        public static bool IsSyntheticEscThisFrame()
        {
            EnsureFrame();
            int f = Time.frameCount;
            return HotkeyRegistry.RightClickEscEnabled && syntheticEscFrame == f && consumedEscFrame != f;
        }

        // 供地图画布右键自动寻路等专属右键交互调用，防止松开时触发 ESC 返回
        public static void ConsumeCurrentPress()
        {
            EnsureFrame();
            consumed = true;
            consumedEscFrame = Time.frameCount;
        }

        // 供捕获窗口 / 置顶 Mod UI 调用，消费本帧合成 ESC，防止同帧穿透到下层窗体
        public static void ConsumeEscThisFrame()
        {
            consumedEscFrame = Time.frameCount;
        }

        // REPL 测试注入：预约下一完整帧触发一次等效 ESC（与 Unity Script 顺序无关）
        public static void SimulateOneClickForTest()
        {
            simPendingFrame = Time.frameCount + 1;
            consumedEscFrame = -1;
        }

        public static string Status()
        {
            EnsureUiPressGuard();
            GameObject hov = GetHoveredUiObject();
            return "enabled=" + (HotkeyRegistry.RightClickEscEnabled ? 1 : 0) +
                   " uiGuard=" + (UiGuardAttached ? "attached" : "detached") +
                   " triggers=" + TotalTriggers +
                   " itemBlocks=" + TotalItemBlocks +
                   " hoverItem=" + (IsHoveringItemNow() ? 1 : 0) +
                   " hovered=" + (hov != null ? hov.name : "none");
        }

        // ---- NGUI UICamera.onPress 右键点击通知屏蔽 ----

        public static void EnsureUiPressGuard()
        {
            try
            {
                if (!resolvedUiCam)
                {
                    resolvedUiCam = true;
                    tUiCamera = Ngui.T("UICamera");
                    if (tUiCamera != null)
                    {
                        BindingFlags bf = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                        fOnPress = tUiCamera.GetField("onPress", bf);
                        fCurrentTouchId = tUiCamera.GetField("currentTouchID", bf);
                        fCurrentTouch = tUiCamera.GetField("currentTouch", bf);
                        fHoveredObject = tUiCamera.GetField("hoveredObject", bf);
                        tBoolDel = tUiCamera.GetNestedType("BoolDelegate", BindingFlags.Public | BindingFlags.NonPublic);
                        Type tMot = tUiCamera.GetNestedType("MouseOrTouch", BindingFlags.Public | BindingFlags.NonPublic);
                        if (tMot != null)
                            fClickNotif = tMot.GetField("clickNotification", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        mOnUiPress = typeof(RightClickEsc).GetMethod("OnUiCameraPress", BindingFlags.Static | BindingFlags.NonPublic);
                        if (tBoolDel != null && mOnUiPress != null)
                            pressHookDel = Delegate.CreateDelegate(tBoolDel, mOnUiPress, false);
                    }
                }

                if (fOnPress == null || pressHookDel == null)
                {
                    UiGuardAttached = false;
                    return;
                }

                Delegate cur = fOnPress.GetValue(null) as Delegate;
                bool already = false;
                if (cur != null)
                {
                    Delegate[] list = cur.GetInvocationList();
                    for (int i = 0; i < list.Length; i++)
                    {
                        if (list[i].Method == mOnUiPress) { already = true; break; }
                    }
                }
                if (!already)
                {
                    Delegate combined = Delegate.Combine(pressHookDel, cur);
                    fOnPress.SetValue(null, combined);
                }
                UiGuardAttached = true;
            }
            catch
            {
                UiGuardAttached = false;
            }
        }

        static void OnUiCameraPress(GameObject go, bool state)
        {
            if (!state || !HotkeyRegistry.RightClickEscEnabled) return;
            try
            {
                if (fCurrentTouchId == null || fCurrentTouch == null || fClickNotif == null) return;
                object tid = fCurrentTouchId.GetValue(null);
                if (!(tid is int) || (int)tid != -2) return; // -2 == NGUI 鼠标右键

                if (IsPaintingQuizActive()) return;

                if (IsItemUiObject(go))
                {
                    itemBlockPressFrame = Time.frameCount;
                    if (pressed) itemBlockUp = true;
                    if (IsDirectRightClickUseItemWidget(go)) return;
                }

                object touch = fCurrentTouch.GetValue(null);
                if (touch != null)
                {
                    object noneVal = Enum.ToObject(fClickNotif.FieldType, 0); // ClickNotification.None
                    fClickNotif.SetValue(touch, noneVal);
                }
            }
            catch { }
        }

        static GameObject GetHoveredUiObject()
        {
            if (!resolvedUiCam) EnsureUiPressGuard();
            try
            {
                if (fHoveredObject != null)
                    return fHoveredObject.GetValue(null) as GameObject;
            }
            catch { }
            return null;
        }

        public static bool IsItemUiObject(GameObject go)
        {
            if (go == null) return false;
            Transform t = go.transform;
            for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
            {
                string n = t.name;
                if (string.IsNullOrEmpty(n)) continue;
                if (n == "LblItmeName" || n.StartsWith("LblItmeName", StringComparison.Ordinal)) return true;
                if (n == "OnItem") return true;
                if (n == "WeaponIcon" || n == "EquipIcon" || n == "AdornmentIcon") return true;
                if (n == "ItemNodeBase" || n.StartsWith("ItemNodeBase", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static bool IsDirectRightClickUseItemWidget(GameObject go)
        {
            if (go == null) return false;
            Transform t = go.transform;
            for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
            {
                string n = t.name;
                if (string.IsNullOrEmpty(n)) continue;
                if (n == "LblItmeName" || n.StartsWith("LblItmeName", StringComparison.Ordinal) || n == "OnItem")
                    return true;
            }
            return false;
        }

        public static bool IsHoveringItemNow()
        {
            return IsItemUiObject(GetHoveredUiObject());
        }

        // ---- 战斗与小游戏专属右键行为探测 ----

        static void EnsureGameTypes()
        {
            if (resolvedGameTypes) return;
            resolvedGameTypes = true;
            try
            {
                BindingFlags bfs = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                BindingFlags bfi = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                tGameGlobal = Util.Find("GameGlobal");
                if (tGameGlobal != null)
                {
                    fBattle = tGameGlobal.GetField("m_bBattle", bfs);
                    fLoading = tGameGlobal.GetField("m_bLoading", bfs);
                }

                tUINGUI = Util.Find("UINGUI");
                if (tUINGUI != null)
                {
                    fUinguiInst = tUINGUI.GetField("instance", bfs);
                    fUiUnitInfo = tUINGUI.GetField("uiUnitInfo", bfi);
                    Type tInfo = Util.Find("UINGUIUnitInfo");
                    if (tInfo != null) fUnitInfoIsOn = tInfo.GetField("isOn", bfi);
                }

                tUnitControl = Util.Find("UnitControl");
                if (tUnitControl != null)
                {
                    fSelectedUnit = tUnitControl.GetField("selectedUnit", bfs);
                    fHoveredUnit = tUnitControl.GetField("hoveredUnit", bfs);
                }

                Type tUnit = Util.Find("UnitTB");
                if (tUnit != null)
                {
                    mPendingAbility = tUnit.GetMethod("GetActiveAbilityPendingTarget", bfi);
                    mPendingItem = tUnit.GetMethod("GetActiveItemPendingTarget", bfi);
                }

                tGameControlTB = Util.Find("GameControlTB");
                if (tGameControlTB != null)
                    mIsCursorOnUi = tGameControlTB.GetMethod("IsCursorOnUI", bfs);

                tUIDevelop = Util.Find("Heluo.Wulin.UI.UIDevelop") ?? Util.Find("UIDevelop");
                if (tUIDevelop != null)
                    fGamePainting = tUIDevelop.GetField("m_GamePainting", bfi);

                tControl = Util.Find("Heluo.Wulin.Control") ?? Util.Find("Control");
                if (tControl != null)
                    mCtrlGetGo = tControl.GetMethod("get_GameObject", bfi) ?? tControl.GetProperty("GameObject", bfi).GetGetMethod(true);
            }
            catch { }
        }

        static bool IsLoadingNow()
        {
            EnsureGameTypes();
            try
            {
                if (fLoading != null)
                {
                    object v = fLoading.GetValue(null);
                    if (v is bool && (bool)v) return true;
                }
            }
            catch { }
            return false;
        }

        static bool ShouldBlockRightClickInBattle()
        {
            EnsureGameTypes();
            try
            {
                if (fBattle == null) return false;
                object vb = fBattle.GetValue(null);
                if (!(vb is bool) || !(bool)vb) return false;

                // 1. 悬停棋子右键弹出信息框（Tile.OnRightClick）或正在选择技能/道具目标（按下帧已退出目标态）
                bool unitInfoWasOn = false;
                if (fUinguiInst != null && fUiUnitInfo != null && fUnitInfoIsOn != null)
                {
                    object uin = fUinguiInst.GetValue(null);
                    if (uin != null)
                    {
                        object uinfo = fUiUnitInfo.GetValue(uin);
                        if (uinfo != null)
                        {
                            object vo = fUnitInfoIsOn.GetValue(uinfo);
                            unitInfoWasOn = vo is bool && (bool)vo;
                        }
                    }
                }

                bool pendingTarget = false;
                if (fSelectedUnit != null)
                {
                    object su = fSelectedUnit.GetValue(null);
                    if (su != null)
                    {
                        if (mPendingAbility != null)
                        {
                            object r = mPendingAbility.Invoke(su, null);
                            if (r is bool && (bool)r) pendingTarget = true;
                        }
                        if (!pendingTarget && mPendingItem != null)
                        {
                            object r = mPendingItem.Invoke(su, null);
                            if (r is bool && (bool)r) pendingTarget = true;
                        }
                    }
                }
                if (pendingTarget) return true;

                bool hoveredUnit = fHoveredUnit != null && fHoveredUnit.GetValue(null) != null;
                bool cursorOnUi = false;
                if (mIsCursorOnUi != null)
                {
                    object r = mIsCursorOnUi.Invoke(null, new object[] { Input.mousePosition });
                    if (r is bool && (bool)r) cursorOnUi = true;
                }

                if (!unitInfoWasOn && hoveredUnit && !cursorOnUi) return true;
            }
            catch { }
            return false;
        }

        public static bool IsPaintingQuizActive()
        {
            EnsureGameTypes();
            try
            {
                if (tUIDevelop == null || fGamePainting == null) return false;
                object uid = Util.ResolveTarget("Heluo.Wulin.UI.UIDevelop") ?? Util.ResolveTarget("UIDevelop");
                if (uid == null) return false;
                object ctrl = fGamePainting.GetValue(uid);
                if (ctrl == null) return false;
                GameObject go = ctrl as GameObject;
                if (go == null && mCtrlGetGo != null)
                    go = mCtrlGetGo.Invoke(ctrl, null) as GameObject;
                return go != null && go.activeInHierarchy;
            }
            catch { return false; }
        }
    }
}
