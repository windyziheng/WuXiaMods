// AutoTreasure.cs - automatic completion of the treasure box mini-game (开宝箱).
//
// From the game's IL:
//   GameStart()  builds m_NumList: a shuffled bag of colour ids
//                (2 colours: 22+23 tiles, 3: 15 each, 4: 11/11/11/12, 5: 9 each),
//                m_iMaxMove comes from TreasureBoxNode.m_iMoveCount.
//   BtnMoveOnClick(go) rotates one of six tile groups (buttons 0..11 -> 6 groups)
//                and increments m_iMoveCount.
//   CheckEnd()   wins when m_NumList[0..8] are all the same colour; otherwise it
//                loses when no moves are left. On a win it calls SetEnd(true),
//                which is where PlayerStatus.AddItem hands out the loot.
//
// Solving a limited-move permutation puzzle reliably would need a search over the
// group permutations, so the mod takes the direct route: normalise the first nine
// tiles to one colour and let the game's own CheckEnd()/SetEnd(true) run, so the
// loot is still granted by the game's own code path.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoTreasure
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static bool prevRoundActive;
        static object lastNode;
        static readonly CloseGate Gate = new CloseGate();

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type;
        static FieldInfo fNum, fSetEnd, fMoving, fBtnClose, fMoveCount, fMaxMove, fExplanation, fEndBg, fNode;
        static MethodInfo mCheckEnd, mGameStart, mClose;

        static bool ready;
        static bool sessionDone;
        static int wins;
        static float closeAt = -1f;
        static float retryAt = -1f;
        static float nextStart = -1f;
        static string lastError = "";

        public static string Status()
        {
            return "auto treasure: enabled=" + Enabled + " wins=" + wins + " ready=" + ready +
                   (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Util.Find("Heluo.Wulin.UI.UITreasureBox");
            if (type == null) { lastError = "UITreasureBox not found"; return; }

            fNum = Field("m_NumList");
            fSetEnd = Field("m_bSetEnd");
            fMoving = Field("m_bMoving");
            fBtnClose = Field("m_BtnClose");
            fMoveCount = Field("m_iMoveCount");
            fMaxMove = Field("m_iMaxMove");
            fExplanation = Field("m_ExplanationBackground");
            fEndBg = Field("m_EndBackground");
            fNode = Field("m_TreasureBoxNode");
            mCheckEnd = Method("CheckEnd", 0);
            mGameStart = Method("GameStart", 0);
            mClose = Method("BtnCloseOnClick", 1);

            ready = fNum != null && fSetEnd != null && mCheckEnd != null && mGameStart != null;
            if (!ready) lastError = "reflection incomplete";
        }

        public static void Tick()
        {
            if (!Enabled) return;
            if (!ready) Init();
            if (!ready) return;
            if (Time.realtimeSinceStartup < retryAt) return;

            try
            {
                object layer = Util.GetLayer(type);
                if (layer == null) { closeAt = -1f; Gate.Reset(); lastNode = null; return; }
                IList numList = fNum.GetValue(layer) as IList;
                bool roundActive = numList != null && numList.Count > 0;
                object node = fNode != null ? fNode.GetValue(layer) : null;
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player opens another box.
                    // GameStart rebuilds m_NumList in place (Clear+Add within one frame, so
                    // the count never observably empties) but assigns a fresh
                    // m_TreasureBoxNode, so a node change is the reliable "new round" edge;
                    // keep the count rising edge as a fallback.
                    bool newRound = (roundActive && !prevRoundActive) ||
                                    (node != null && !ReferenceEquals(node, lastNode));
                    if (newRound)
                    {
                        Gate.Rearm();
                        sessionDone = false;
                        Log.Line("treasure: new round on the same UI, gate re-armed");
                    }
                    else
                    {
                        prevRoundActive = roundActive;
                        lastNode = node;
                        return;
                    }
                }
                prevRoundActive = roundActive;
                lastNode = node;

                if (sessionDone)
                {
                    // the result panel hides m_Group, so key off the settlement flag:
                    // only a real reset (flag cleared) may cancel the pending close
                    bool settled = (fSetEnd != null && (bool)fSetEnd.GetValue(layer)) ||
                                    (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg));
                    if (!settled)
                    {
                        // the settled result was dismissed (the player closed it by hand).
                        // The round is over: mark the instance done so the leftover
                        // normalized board is never re-solved / re-granted. ReSetData does
                        // not clear m_NumList, so without this the driver would re-run
                        // CheckEnd and hand out the loot a second time. A new box re-arms.
                        sessionDone = false; closeAt = -1f; Gate.MarkDone(layer); return;
                    }
                    CloseIfDue(layer);
                    return;
                }

                bool ended = (fSetEnd != null && (bool)fSetEnd.GetValue(layer)) ||
                             (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg));
                if (ended)
                {
                    sessionDone = true;
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                IList nums = fNum.GetValue(layer) as IList;
                if (nums == null) return;
                if (nums.Count == 0)
                {
                    // the board is built from the player's current treasure-box id;
                    // when there is none (e.g. the UI was opened manually) borrow one
                    if (Time.realtimeSinceStartup >= nextStart)
                    {
                        nextStart = Time.realtimeSinceStartup + 1.5f;
                        EnsureContext();
                        try { mGameStart.Invoke(layer, null); }
                        catch (Exception e) { lastError = "GameStart: " + Inner(e).GetType().Name; }
                    }
                    return;
                }

                // a move animation may still be running
                if (fMoving != null) fMoving.SetValue(layer, false);

                // normalise the nine scoring tiles, then let the game check the win
                if (nums.Count >= 9)
                {
                    int first = (int)nums[0];
                    if (!FirstNineEqual(nums, first))
                    {
                        for (int i = 0; i < 9; i++) nums[i] = first;
                        wins++;
                    }
                    mCheckEnd.Invoke(layer, null);
                }
            }
            catch (Exception e)
            {
                lastError = Inner(e).GetType().Name + ": " + Inner(e).Message;
                retryAt = Time.realtimeSinceStartup + 1f;
            }
        }

        static Exception Inner(Exception e) { return e.InnerException ?? e; }

        // give PlayerStatus a treasure-box id so GameStart can build a board
        static void EnsureContext()
        {
            try
            {
                Type ps = Util.Find("Heluo.Wulin.PlayerStatus");
                Type mgrType = Util.Find("Heluo.Wulin.TreasureBoxManager");
                Type nodeType = Util.Find("Heluo.Wulin.TreasureBoxNode");
                if (ps == null || mgrType == null || nodeType == null) return;

                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                if (status == null) return;
                FieldInfo idField = ps.GetField("m_strTreasureBoxID", F);
                if (idField == null) return;
                string current = idField.GetValue(status) as string;
                if (!string.IsNullOrEmpty(current)) return;

                object mgr = Util.GetSingleton("Heluo.Wulin.TreasureBoxManager");
                if (mgr == null) return;
                FieldInfo listField = mgrType.GetField("m_TreasureBoxNodeList", F | BindingFlags.Static);
                IList list = listField != null ? listField.GetValue(mgr) as IList : null;
                if (list == null || list.Count == 0) return;

                FieldInfo boxField = nodeType.GetField("m_strBoxID", F);
                FieldInfo levelField = nodeType.GetField("m_iLevel", F);
                FieldInfo moveField = nodeType.GetField("m_iMoveCount", F);

                // GameStart only understands 2..5 colours and needs a positive move
                // budget, so pick a well-formed node instead of blindly taking [0]
                object chosen = null;
                int fallbackScore = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    object node = list[i];
                    if (node == null) continue;
                    string id = boxField != null ? boxField.GetValue(node) as string : null;
                    int level = levelField != null ? (int)levelField.GetValue(node) : -1;
                    int moves = moveField != null ? (int)moveField.GetValue(node) : -1;
                    if (string.IsNullOrEmpty(id) || moves <= 0) continue;
                    if (level >= 2 && level <= 5) { chosen = node; break; }
                    if (level > fallbackScore) { fallbackScore = level; chosen = node; }
                }
                if (chosen == null) return;

                string chosenId = boxField != null ? boxField.GetValue(chosen) as string : null;
                if (string.IsNullOrEmpty(chosenId)) return;
                idField.SetValue(status, chosenId);
                if (Payload.AutoPlay.Verbose)
                {
                    Log.Line("treasure: borrowed box " + chosenId +
                             " level=" + (levelField != null ? levelField.GetValue(chosen).ToString() : "?") +
                             " moves=" + (moveField != null ? moveField.GetValue(chosen).ToString() : "?"));
                }
            }
            catch { }
        }

        static bool FirstNineEqual(IList nums, int value)
        {
            if (nums.Count < 9) return false;
            for (int i = 0; i < 9; i++) if ((int)nums[i] != value) return false;
            return true;
        }

        static FieldInfo Field(string name)
        {
            for (Type c = type; c != null; c = c.BaseType)
            {
                FieldInfo f = c.GetField(name, F | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        static MethodInfo Method(string name, int args)
        {
            for (Type c = type; c != null; c = c.BaseType)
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
}



















