// AutoCooking.cs - automatic play for the cooking mini-game (厨艺).
//
// From the game's IL:
//   BtnStartOnClick(go)      starts the round (m_bStart = 1)
//   CookingNode              m_iNowSalt / m_iMaxSalt, m_iNowMSG / m_iMaxMSG,
//                            m_iNowChili / m_iMaxChili, m_bComplete
//   CookingCompleteCheck(i)  a dish is perfect when all three "now" values equal
//                            their "max"; it then sets m_bComplete, m_iGet++ and,
//                            once every dish is complete, m_bStart = 0 + SetEnd()
//   SetEnd()                 grants the dishes through PlayerStatus.AddItem
//
// The seasoning buttons simply move m_iNowX towards m_iMaxX, so filling each dish
// to its own target and letting the game run its completion check is exactly a
// perfect session.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoCooking
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static bool prevRoundActive;
        static readonly CloseGate Gate = new CloseGate();

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type, nodeType;
        static FieldInfo fStart, fEnd, fEndBg, fBtnClose, fNodeList, fGet, fBtnStart, fBooks;
        static FieldInfo nSalt, nMaxSalt, nMsg, nMaxMsg, nChili, nMaxChili, nComplete;
        static MethodInfo mStartClick, mCompleteCheck, mClose;

        static bool ready, sessionDone;
        static float closeAt = -1f, retryAt = -1f;
        static int dishes;
        static string lastError = "";

        public static string Status()
        {
            return "auto cooking: enabled=" + Enabled + " dishes=" + dishes +
                   " ready=" + ready + (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Util.Find("Heluo.Wulin.UI.UICooking");
            nodeType = Util.Find("Heluo.Wulin.UI.UICooking+CookingNode");
            if (nodeType == null) nodeType = Util.Find("CookingNode");
            if (type == null || nodeType == null) { lastError = "types missing"; return; }

            fStart = Field(type, "m_bStart");
            fEnd = Field(type, "m_bEnd");
            fEndBg = Field(type, "m_EndBackground");
            fBtnClose = Field(type, "m_BtnClose");
            fNodeList = Field(type, "m_CookingNodeList");
            fGet = Field(type, "m_iGet");
            fBtnStart = Field(type, "m_BtnStart");
            fBooks = Field(type, "m_BookNodeList");

            nSalt = Field(nodeType, "m_iNowSalt");
            nMaxSalt = Field(nodeType, "m_iMaxSalt");
            nMsg = Field(nodeType, "m_iNowMSG");
            nMaxMsg = Field(nodeType, "m_iMaxMSG");
            nChili = Field(nodeType, "m_iNowChili");
            nMaxChili = Field(nodeType, "m_iMaxChili");
            nComplete = Field(nodeType, "m_bComplete");

            mStartClick = Method(type, "BtnStartOnClick", 1);
            mCompleteCheck = Method(type, "CookingCompleteCheck", 1);
            mClose = Method(type, "BtnCloseOnClick", 1);

            ready = fStart != null && fNodeList != null && mCompleteCheck != null &&
                    nSalt != null && nMaxSalt != null && nMsg != null && nMaxMsg != null &&
                    nChili != null && nMaxChili != null;
            if (!ready) lastError = "reflection incomplete";
        }

        public static void Tick()
        {
            if (!Enabled) return;
            if (!ready) { try { Init(); } catch (Exception ie) { lastError = "init " + ie.GetType().Name; } }
            if (!ready) return;
            if (Time.realtimeSinceStartup < retryAt) return;

            try
            {
                object layer = Util.GetLayer(type);
                if (layer == null) { sessionDone = false; return; }
                bool roundActive = (bool)fStart.GetValue(layer);
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player re-enters, so a
                    // rising edge of the round-start signal means a fresh round is playable
                    if (roundActive && !prevRoundActive)
                    {
                        Gate.Rearm();
                        sessionDone = false;
                        Log.Line("cooking: new round on the same UI, gate re-armed");
                    }
                    else
                    {
                        prevRoundActive = roundActive;
                        return;
                    }
                }
                prevRoundActive = roundActive;

                if (sessionDone)
                {
                    if (!MiniGameUtil.GroupActive(layer)) { sessionDone = false; closeAt = -1f; return; }
                    CloseIfDue(layer);
                    return;
                }

                if (IsEndShown(layer))
                {
                    sessionDone = true;
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                if (!(bool)fStart.GetValue(layer))
                {
                    // starting the round is the player's decision (it fixes the dishes);
                    // wait for it instead of pressing start ourselves
                    IList books = fBooks != null ? fBooks.GetValue(layer) as IList : null;
                    lastError = (books != null && books.Count == 0)
                        ? "no recipes (cooking books)"
                        : "waiting for the player to start cooking";
                    return;
                }
                lastError = "";

                IList nodes = fNodeList.GetValue(layer) as IList;
                if (nodes == null) return;

                for (int i = 0; i < nodes.Count; i++)
                {
                    object node = nodes[i];
                    if (node == null) continue;
                    if (nComplete != null && (bool)nComplete.GetValue(node)) continue;

                    // fill each dish to the target the recipe asks for
                    nSalt.SetValue(node, nMaxSalt.GetValue(node));
                    nMsg.SetValue(node, nMaxMsg.GetValue(node));
                    nChili.SetValue(node, nMaxChili.GetValue(node));

                    mCompleteCheck.Invoke(layer, new object[] { i });
                }
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                retryAt = Time.realtimeSinceStartup + 1f;
            }
        }

        static bool IsEndShown(object layer)
        {
            if (fEndBg == null) return false;
            GameObject go = Util.ControlGo(fEndBg.GetValue(layer));
            if (go != null && go.activeInHierarchy) return true;
            return fEnd != null && (bool)fEnd.GetValue(layer);
        }

        static FieldInfo Field(Type t, string name)
        {
            for (Type c = t; c != null; c = c.BaseType)
            {
                FieldInfo f = c.GetField(name, F | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        static MethodInfo Method(Type t, string name, int args)
        {
            for (Type c = t; c != null; c = c.BaseType)
            {
                foreach (MethodInfo m in c.GetMethods(F | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    if (m.Name == name && m.GetParameters().Length == args) return m;
            }
            return null;
        }
        // shared: dismiss the result panel once, after the uniform delay
        static void CloseIfDue(object layer)
        {
            if (!AutoClose || mClose == null) return;
            if (!Gate.Tick(layer, true)) return;
            try { mClose.Invoke(layer, new object[] { null }); dishes++; } catch { }
        }
    }
}

















