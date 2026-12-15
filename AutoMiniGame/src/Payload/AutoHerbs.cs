// AutoHerbs.cs - automatic perfect play for the herb picking mini-game (采药).
//
// From the game's IL:
//   BtnStartOnClick()  -> SetHerbsGameStart(): builds the round, sets m_bStart.
//   BtnHerbsOnClick(go): guarded by m_bStart / m_bCheck; stores the pressed
//                        button id in m_iIndex and plays the hoe animation.
//   CheckItem():       when m_bCheckItem is set, compares the pressed icon's
//                        item id with the item id of the icon whose ImageData
//                        index equals m_iOneSelect (the herb asked for);
//                        a match increments m_iRightCount.
//   Update():          when the clock expires it clears m_bStart and calls
//                        EndGame() itself, which is where rewards are granted.
//
// So the answer is: find the item id shown at m_iOneSelect, then press the hole
// whose item id matches it.
//
// Pacing (nextPress / emptySince) uses game Time.time, so SpeedControl's herbs
// speedup accelerates the presses in lockstep with the round clock and the
// UITweener animation chain; at 1.0x this is identical to real-time pacing.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoHerbs
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static bool prevRoundActive;
        static readonly CloseGate Gate = new CloseGate();

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type, nodeType, btnDataType, imageDataType;
        static FieldInfo fStart, fCheck, fCheckItem, fOneSelect, fRightCount, fNodeList, fBtnList,
                         fBtnStart, fBtnClose, fEnd, fItemIcon, fItemId, fNodeIndex, fImageIndex, fBtnId, fEndBg;
        static MethodInfo mClick, mStart, mClose, mEndGame;

        static bool ready;
        static int presses;
        static float closeAt = -1f;
        static float nextPress;
        static float emptySince = -1f;
        static string lastError = "";

        public static string Status()
        {
            return "auto herbs: enabled=" + Enabled + " presses=" + presses + " ready=" + ready +
                   (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Find("Heluo.Wulin.UI.UIHerbs");
            nodeType = Find("Heluo.Wulin.UI.HerbsIconNode");
            btnDataType = Find("Heluo.Wulin.UI.BtnData");
            imageDataType = Find("Heluo.Wulin.UI.ImageData");
            if (type == null || nodeType == null || btnDataType == null || imageDataType == null)
            { lastError = "types missing"; return; }

            fStart = Field(type, "m_bStart");
            fCheck = Field(type, "m_bCheck");
            fCheckItem = Field(type, "m_bCheckItem");
            fOneSelect = Field(type, "m_iOneSelect");
            fRightCount = Field(type, "m_iRightCount");
            fNodeList = Field(type, "m_ItemIconNodeList");
            fBtnList = Field(type, "m_BtnHerbsList");
            fBtnStart = Field(type, "m_BtnStart");
            fBtnClose = Field(type, "m_BtnClose");
            fEnd = Field(type, "m_bEnd");
            mClick = Method(type, "BtnHerbsOnClick", 1);
            mStart = Method(type, "BtnStartOnClick", 1);
            mClose = Method(type, "BtnCloseOnClick", 1);
            fEndBg = Field(type, "m_EndBackground");
            mEndGame = Method(type, "EndGame", 0);
            fEndBg = Field(type, "m_EndBackground");

            fItemIcon = Field(nodeType, "m_ItemIcon");
            fItemId = Field(nodeType, "m_iItemID");
            fNodeIndex = Field(nodeType, "m_iIndex");
            fImageIndex = Field(imageDataType, "m_iIndex");
            fBtnId = Field(btnDataType, "m_iBtnID");

            ready = fStart != null && fCheck != null && fCheckItem != null && fOneSelect != null &&
                    fNodeList != null && fBtnList != null && mClick != null && mStart != null &&
                    fItemIcon != null && fItemId != null && fImageIndex != null && fBtnId != null;
            if (!ready) lastError = "reflection incomplete";
        }

        public static void Tick()
        {
            if (!Enabled) return;
            if (!ready) Init();
            if (!ready) return;

            try
            {
                object layer = Util.GetLayer(type);
                if (layer == null) { closeAt = -1f; Gate.Reset(); return; }
                // the board being open (m_Group active) is the reliable "player entered the
                // herb game" signal. m_bStart alone misses develop mode (start button hidden)
                // and re-entry after a close, so key the round / re-arm off the open board.
                bool roundActive = MiniGameUtil.GroupActive(layer);
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player re-enters, so a
                    // rising edge of the board-open signal means a fresh round is playable
                    if (roundActive && !prevRoundActive)
                    {
                        Gate.Rearm();
                        Log.Line("herbs: new round on the same UI, gate re-armed");
                    }
                    else
                    {
                        prevRoundActive = roundActive;
                        return;
                    }
                }
                prevRoundActive = roundActive;

                if ((fEnd != null && (bool)fEnd.GetValue(layer)) ||
                    (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg)))
                {
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                // start button (the normal flow shows it)
                GameObject startGo = Util.ControlGo(fBtnStart.GetValue(layer));
                if (startGo != null && startGo.activeInHierarchy)
                {
                    mStart.Invoke(layer, new object[] { startGo });
                    return;
                }

                bool started = (bool)fStart.GetValue(layer);
                bool check = (bool)fCheck.GetValue(layer);
                bool checkItem = (bool)fCheckItem.GetValue(layer);
                // develop mode hides GameExplanation/BtnStart but opens the board; the player
                // already entered herbs, so start the round directly instead of waiting for a
                // start button that is not there.
                if (!started)
                {
                    if (roundActive) mStart.Invoke(layer, new object[] { null });
                    return;
                }
                if (check) return;

                // pace the presses in GAME time: each pick has to finish its animation,
                // and under SpeedControl the game clock/tweens run fast, so the cadence
                // accelerates in lockstep (same approach as AutoHunt's nextShot)
                if (Time.time < nextPress) return;

                // every hole dug: finish the round ourselves (do not end early otherwise)
                if (!checkItem && ActiveButtons(layer) == 0)
                {
                    if (emptySince < 0f) emptySince = Time.time;
                    else if (Time.time - emptySince > 0.6f && mEndGame != null)
                    {
                        emptySince = -1f;
                        mEndGame.Invoke(layer, null);
                    }
                    return;
                }
                emptySince = -1f;

                int oneSelect = (int)fOneSelect.GetValue(layer);
                bool matching;
                if (oneSelect < 0 && !checkItem) matching = false;        // defining pick
                else if (oneSelect >= 0 && !checkItem) matching = true;    // pair it up
                else return;                                               // comparison in flight

                GameObject button = ChooseButton(layer, matching);
                if (button == null) return;

                mClick.Invoke(layer, new object[] { button });
                presses++;
                nextPress = Time.time + 0.55f;
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                Enabled = false;
            }
        }

        // Herbs rules (from PlayResult / CheckItem IL):
        //   the first pick of a round defines the wanted herb (m_iOneSelect),
        //   the next pick must carry the same item id to score (m_bCheckItem),
        //   then PlayAlphaOut resets both and the cycle repeats.
        // Strategy: on the defining pick choose the most common remaining herb type,
        // then always answer with a hole of that type.
        static GameObject ChooseButton(object layer, bool matching)
        {
            IList buttons = fBtnList.GetValue(layer) as IList;
            IList nodes = fNodeList.GetValue(layer) as IList;
            if (buttons == null || nodes == null) return null;

            int targetItem = -1;
            if (matching)
            {
                int oneSelect = (int)fOneSelect.GetValue(layer);
                if (oneSelect < 0) return null;
                targetItem = ItemIdAtNodeIndex(nodes, oneSelect);
                if (targetItem < 0) return null;
            }

            List<GameObject> active = new List<GameObject>();
            List<int> items = new List<int>();
            for (int i = 0; i < buttons.Count; i++)
            {
                GameObject go = Util.ControlGo(buttons[i]);
                if (go == null || !go.activeInHierarchy) continue;
                Component btn = go.GetComponent(btnDataType);
                if (btn == null) continue;
                int btnId = (int)fBtnId.GetValue(btn);
                int item = ItemIdAtNodeIndex(nodes, btnId);
                if (item < 0) continue;
                if (matching && item != targetItem) continue;
                active.Add(go);
                items.Add(item);
            }
            if (active.Count == 0) return null;

            if (!matching)
            {
                // pick the type that appears most often so the follow-up can pair up
                int best = 0, bestCount = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    int c = 0;
                    for (int j = 0; j < items.Count; j++) if (items[j] == items[i]) c++;
                    if (c > bestCount) { bestCount = c; best = i; }
                }
                return active[best];
            }
            return active[0];
        }

        static int ItemIdAtNodeIndex(IList nodes, int imageIndex)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                object node = nodes[i];
                if (NodeImageIndex(node) == imageIndex) return (int)fItemId.GetValue(node);
            }
            return -1;
        }

        // item id shown at m_iOneSelect -> index of a hole that carries that item
        static int AnswerIndex(object layer)
        {
            int oneSelect = (int)fOneSelect.GetValue(layer);
            if (oneSelect < 0) return -1;
            IList nodes = fNodeList.GetValue(layer) as IList;
            if (nodes == null) return -1;

            int targetItem = ItemIdAtNodeIndex(nodes, oneSelect);
            if (targetItem < 0) return -1;
            return targetItem;
        }

        static int NodeImageIndex(object node)
        {
            object control = fItemIcon.GetValue(node);
            GameObject go = Util.ControlGo(control);
            if (go == null) return -1;
            Component img = go.GetComponent(imageDataType);
            if (img == null) return -1;
            return (int)fImageIndex.GetValue(img);
        }

        static int ActiveButtons(object layer)
        {
            IList buttons = fBtnList.GetValue(layer) as IList;
            if (buttons == null) return 0;
            int n = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                GameObject go = Util.ControlGo(buttons[i]);
                if (go != null && go.activeInHierarchy) n++;
            }
            return n;
        }

        static GameObject FindButton(object layer, int btnId)
        {
            IList buttons = fBtnList.GetValue(layer) as IList;
            if (buttons == null) return null;
            for (int i = 0; i < buttons.Count; i++)
            {
                GameObject go = Util.ControlGo(buttons[i]);
                if (go == null) continue;
                Component btn = go.GetComponent(btnDataType);
                if (btn == null) continue;
                if ((int)fBtnId.GetValue(btn) == btnId) return go;
            }
            return null;
        }

        static Type Find(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { Type t = a.GetType(name, false); if (t != null) return t; } catch { }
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
            try { mClose.Invoke(layer, new object[] { null }); } catch { }
        }
    }

    // MiniGameUtil - mini-game-specific helpers ONLY. All generic reflection
    // (Find/GetLayer/GetSingleton/MethodByArity/ControlGo) now lives in the common
    // layer (WuxiaMod.Util, Mods\Common\src\Util.cs) and drivers call it directly.
    public static class MiniGameUtil
    {
        // uniform delay before the result panel is dismissed
        public static float CloseDelay = 3f;

        // is the layer's root group currently showing? used to detect a fresh session
        public static bool PanelActive(object layer, FieldInfo field)
        {
            if (field == null || layer == null) return false;
            GameObject go = Util.ControlGo(field.GetValue(layer));
            return go != null && go.activeInHierarchy;
        }

        public static bool GroupActive(object layer)
        {
            if (layer == null) return false;
            try
            {
                FieldInfo f = null;
                for (Type c = layer.GetType(); c != null && f == null; c = c.BaseType)
                    f = c.GetField("m_Group", BindingFlags.Public | BindingFlags.NonPublic |
                                                BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (f == null) return true;      // no group field: assume open
                GameObject go = Util.ControlGo(f.GetValue(layer));
                return go != null && go.activeInHierarchy;
            }
            catch { return true; }
        }
    }
}




























