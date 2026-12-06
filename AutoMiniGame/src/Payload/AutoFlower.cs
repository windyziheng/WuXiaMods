// AutoFlower.cs - automatic play for the flower mini-game (花卉).
//
// From the game's IL:
//   BtnFlowerOnClick(go)  picks a flower card: shows the game group, then calls
//                         SetFlowerImage(BtnData.m_iBtnType)
//   SetFlowerImage(id)    sets m_FlowerDataNode (the flower data) and m_iCheckID
//   EndGame()             finds the BookNode whose m_iID == m_iCheckID, adds
//                         m_iSkillful proficiency and grants
//                         m_FlowerDataNode.m_strGiftItmeID through PlayerStatus.AddItem
//
// So choosing a flower card and letting the game end the round is the whole job;
// the reward comes from the flower's own gift entry.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoFlower
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static bool prevRoundActive;
        static readonly CloseGate Gate = new CloseGate();

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type, btnDataType;
        static FieldInfo fFlowerNode, fEndBg, fBtnClose, fBtnList, fEnd, fGameGroup, fStartGroup, fPlayerImage, fBookList, fBookId;
        static FieldInfo fWater, fPest, fFert, fSing, fWatering, fBtnEvent, fBtnDown, fBtnId;
        static FieldInfo fBtnType;
        static MethodInfo mFlowerClick, mEndGame, mClose, mSetFlowerImage, mEventClick;

        static bool ready, sessionDone;
        static float closeAt = -1f, nextAction, retryAt = -1f;
        static int flowers, answers;
        static string lastError = "";

        public static string Status()
        {
            return "auto flower: enabled=" + Enabled + " flowers=" + flowers + " answers=" + answers +
                   " ready=" + ready + (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Util.Find("Heluo.Wulin.UI.UIFlower");
            btnDataType = Util.Find("Heluo.Wulin.UI.BtnData");
            if (type == null) { lastError = "UIFlower not found"; return; }

            fFlowerNode = Field(type, "m_FlowerDataNode");
            fEndBg = Field(type, "m_EndBackground");
            fBtnClose = Field(type, "m_BtnClose");
            fBtnList = Field(type, "m_FlowerBtnNodeList");
            fEnd = Field(type, "m_bEnd");
            fGameGroup = Field(type, "m_GameGroup");
            fStartGroup = Field(type, "m_StartGroup");
            if (btnDataType != null) fBtnType = Field(btnDataType, "m_iBtnType");

            mFlowerClick = Method(type, "BtnFlowerOnClick", 1);
            mSetFlowerImage = Method(type, "SetFlowerImage", 1);
            fPlayerImage = Field(type, "m_PlayerImage");
            fBookList = Field(type, "m_BookNodeList");
            Type bookType = Util.Find("Heluo.Wulin.BookNode");
            if (bookType != null) fBookId = bookType.GetField("m_iID", F);

            Type flowerData = Util.Find("Heluo.Wulin.FlowerDataNode");
            if (flowerData != null)
            {
                fWater = Field(flowerData, "m_iWater");
                fPest = Field(flowerData, "m_iPest");
                fFert = Field(flowerData, "m_iFertilize");
                fSing = Field(flowerData, "m_iSingaSong");
            }
            fWatering = Field(type, "m_iWatering");
            fBtnEvent = Field(type, "m_BtnEventList");
            fBtnDown = Field(type, "m_bBtnDown");
            if (btnDataType != null)
            {
                fBtnId = Field(btnDataType, "m_iBtnID");
            }
            mEndGame = Method(type, "EndGame", 0);
            mEventClick = Method(type, "BtnEventOnClick", 1);
            mClose = Method(type, "BtnCloseOnClick", 1);

            ready = fFlowerNode != null && fEndBg != null && mEndGame != null && mEventClick != null;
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
                // The care screen (m_GameGroup) is raised only by BtnFlowerOnClick, which is
                // gated on a real mouse click; close (ReSetData) lowers it AND resets
                // m_iWatering to 2 while leaving m_FlowerDataNode set. So m_iWatering is NOT a
                // safe round signal (it re-fires on the game's own close -> infinite replay).
                // m_GameGroup active is the genuine "player picked a card this round" signal.
                bool roundActive = GameGroupActive(layer);
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player re-enters, so a
                    // rising edge of the round-start signal means a fresh round is playable
                    if (roundActive && !prevRoundActive)
                    {
                        Gate.Rearm();
                        sessionDone = false;
                        Log.Line("flower: new round on the same UI, gate re-armed");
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

                if (Time.realtimeSinceStartup < nextAction) return;

                // the flower card is the player's choice (it decides which flower is
                // grown); never pick one for them. m_FlowerDataNode survives close, so the
                // node alone is not enough — require the care screen the player's click raised.
                if (!GameGroupActive(layer) || fFlowerNode.GetValue(layer) == null)
                {
                    lastError = "waiting for the player to choose a flower";
                    return;
                }
                lastError = "";

                // answer the care events: BtnEventOnClick sets m_iAns from the flower's
                // own flag for that action, and only the flag == 1 action awards
                // +50 proficiency / +2 water level
                int remaining = fWatering != null ? (int)fWatering.GetValue(layer) : 0;
                if (remaining > 0)
                {
                    if (fBtnDown != null) fBtnDown.SetValue(layer, false);
                    int want = BestAction(layer);
                    if (want < 0) { nextAction = Time.realtimeSinceStartup + 0.6f; return; }
                    GameObject btn = FindEventButton(layer, want);
                    if (btn == null) { lastError = "event button " + want + " not found"; nextAction = Time.realtimeSinceStartup + 0.6f; return; }
                    mEventClick.Invoke(layer, new object[] { btn });
                    answers++;
                    nextAction = Time.realtimeSinceStartup + 0.8f;
                    return;
                }

                mEndGame.Invoke(layer, null);
                nextAction = Time.realtimeSinceStartup + 1f;
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                retryAt = Time.realtimeSinceStartup + 1f;
            }
        }

        // which care action this flower rewards: the one whose flag is 1
        static int BestAction(object layer)
        {
            object node = fFlowerNode.GetValue(layer);
            if (node == null) return -1;
            if (fWater != null && (int)fWater.GetValue(node) == 1) return 0;
            if (fPest != null && (int)fPest.GetValue(node) == 1) return 1;
            if (fFert != null && (int)fFert.GetValue(node) == 1) return 2;
            if (fSing != null && (int)fSing.GetValue(node) == 1) return 3;
            return -1;
        }

        static GameObject FindEventButton(object layer, int btnId)
        {
            IList list = fBtnEvent != null ? fBtnEvent.GetValue(layer) as IList : null;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                GameObject go = Util.ControlGo(list[i]);
                if (go == null) continue;
                Component btn = btnDataType != null ? go.GetComponent(btnDataType) : null;
                if (btn == null || fBtnId == null) continue;
                if ((int)fBtnId.GetValue(btn) == btnId) return go;
            }
            return null;
        }

        // choose the first book the character owns and show its flower
        static bool SelectFlower(object layer)
        {
            IList books = fBookList != null ? fBookList.GetValue(layer) as IList : null;
            if (books == null || books.Count == 0) { lastError = "no flower book"; return false; }
            if (mSetFlowerImage == null || fBookId == null) { lastError = "SetFlowerImage missing"; return false; }

            for (int i = 0; i < books.Count; i++)
            {
                object book = books[i];
                if (book == null) continue;
                int id = (int)fBookId.GetValue(book);
                if (id <= 0) continue;

                mSetFlowerImage.Invoke(layer, new object[] { id });
                SetActive(fStartGroup, layer, false);
                SetActive(fGameGroup, layer, true);
                SetActive(fPlayerImage, layer, true);
                lastError = "";
                Log.Line("flower: selected id=" + id);
                return true;
            }
            lastError = "no usable flower book";
            return false;
        }

        static void SetActive(FieldInfo field, object layer, bool on)
        {
            if (field == null) return;
            GameObject go = Util.ControlGo(field.GetValue(layer));
            if (go != null) go.SetActive(on);
        }

        // is the care screen showing? only a real card click (BtnFlowerOnClick) raises it
        static bool GameGroupActive(object layer)
        {
            return fGameGroup != null && MiniGameUtil.PanelActive(layer, fGameGroup);
        }

        static bool IsEndShown(object layer)
        {
            if (fEndBg != null)
            {
                GameObject go = Util.ControlGo(fEndBg.GetValue(layer));
                if (go != null && go.activeInHierarchy) return true;
            }
            return fEnd != null && (bool)fEnd.GetValue(layer);
        }

        static GameObject FirstActiveCard(object layer)
        {
            IList list = fBtnList != null ? fBtnList.GetValue(layer) as IList : null;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                GameObject go = Util.ControlGo(list[i]);
                if (go != null && go.activeInHierarchy) return go;
            }
            return null;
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
            try { mClose.Invoke(layer, new object[] { null }); flowers++; } catch { }
        }
    }
}




















