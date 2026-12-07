// AutoPuzzle.cs - auto-clear the develop-mode jigsaw puzzle (忘忧谷-丹青 拼图, UIPuzzleGame).
//
// Reverse-engineered from Heluo.Wulin.UI.UIPuzzleGame IL (docs/minigames.md §10):
//   * two 3x4 grids (m_QuestionLeftList / m_QuestionRightList), 24 tiles total (indices
//     0-23). Tile sprites 0-11 live in m_AtlasLeft's UIAtlas, 12-23 in m_AtlasRight's.
//   * each slot's QuestionGridNode.m_QuestionGrid GameObject carries a UISprite (the tile
//     currently shown) + a PuzzleAnswer { m_iAnswerID = the slot's CORRECT tile, m_bRight }.
//   * GetGridIndex() scrambles tiles across both grids; m_bRight = (shown == m_iAnswerID).
//   * player input = QuestionLeftOnPress: press a slot to swap its tile with the cursor
//     (m_UISprite); press an empty slot to place the cursor tile, then ClickEnd().
//   * ClickEnd(): win iff EVERY left+right slot m_bRight. On win: m_bGameStart=false;
//     m_iIndex<9 or ==12 -> show m_LabelEnd + PlayerStatus.m_iGameResult=1 (clear);
//     m_iIndex 9..11   -> m_iIndex++, AddIndex/SetAtlas/ResetGrid (next picture round).
//   * Update(): timer m_fOverTime = 100 + GetPropert(4,4)/5; expiry -> lose (m_iGameResult=0).
//     We NEVER touch the timer; we solve well inside it.
//   * m_LabelEnd click (LabelEndOnClick) hides the board + Game.PrefabSmallGameEnd().
//
// Strategy: once a round is live (m_bGameStart), place every slot's CORRECT tile
// (atlas by answer<12, spriteName=answer) and set m_bRight=true, clear the cursor, then call
// the game's own ClickEnd() -> perfect clear. Re-arm on m_iIndex change / m_bGameStart rising
// edge so multi-round (9->12) puzzles are solved round by round. Auto-close the end label
// after the uniform delay (autoclose), once per instance.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoPuzzle
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        public static bool Verbose = true;

        static Type tPuzzle, tGridNode, tAnswer, tUISprite, tUIAtlas;
        static FieldInfo fGroup, fLeft, fRightList, fAtlasLeft, fAtlasRight, fCursor,
                         fGameStart, fQuit, fIndex, fLabelEnd, fGrid, fAnswerID, fRight, fBtnStart;
        static MethodInfo mClickEnd, mLabelEnd, mBtnStart;
        static bool inited, initFailed;

        static readonly CloseGate Gate = new CloseGate();
        static bool solved;
        static bool prevStart;
        static int prevIndex = -1;

        public static int Clears;
        public static string LastState = "idle";

        public static string Status()
        {
            return "auto puzzle: enabled=" + Enabled + " clears=" + Clears + " state=" + LastState;
        }

        public static void Tick()
        {
            if (!Enabled) { LastState = "disabled"; return; }
            try { Apply(); }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                if (Verbose) Log.Line("puzzle " + inner.GetType().Name + ": " + inner.Message);
            }
        }

        static void EnsureInit()
        {
            if (inited || initFailed) return;
            tPuzzle = Util.Find("Heluo.Wulin.UI.UIPuzzleGame");
            tGridNode = Util.Find("Heluo.Wulin.UI.QuestionGridNode");
            tAnswer = Util.Find("Heluo.Wulin.UI.PuzzleAnswer");
            tUISprite = Util.Find("UISprite");
            tUIAtlas = Util.Find("UIAtlas");
            if (tPuzzle == null || tGridNode == null || tAnswer == null || tUISprite == null || tUIAtlas == null)
            { initFailed = true; Log.Line("puzzle init: type missing"); return; }

            fGroup = Util.FindField(tPuzzle, "m_Group");
            fLeft = Util.FindField(tPuzzle, "m_QuestionLeftList");
            fRightList = Util.FindField(tPuzzle, "m_QuestionRightList");
            fAtlasLeft = Util.FindField(tPuzzle, "m_AtlasLeft");
            fAtlasRight = Util.FindField(tPuzzle, "m_AtlasRight");
            fCursor = Util.FindField(tPuzzle, "m_UISprite");
            fGameStart = Util.FindField(tPuzzle, "m_bGameStart");
            fQuit = Util.FindField(tPuzzle, "m_bQuit");
            fIndex = Util.FindField(tPuzzle, "m_iIndex");
            fLabelEnd = Util.FindField(tPuzzle, "m_LabelEnd");
            fGrid = Util.FindField(tGridNode, "m_QuestionGrid");
            fAnswerID = Util.FindField(tAnswer, "m_iAnswerID");
            fRight = Util.FindField(tAnswer, "m_bRight");
            mClickEnd = Util.MethodByArity(tPuzzle, "ClickEnd", 0);
            mLabelEnd = Util.MethodByArity(tPuzzle, "LabelEndOnClick", 1);
            fBtnStart = Util.FindField(tPuzzle, "m_BtnStart");
            mBtnStart = Util.MethodByArity(tPuzzle, "BtnStartOnClick", 1);

            if (fLeft == null || fRightList == null || fAtlasLeft == null || fAtlasRight == null ||
                fGameStart == null || fIndex == null || fGrid == null || fAnswerID == null ||
                fRight == null || mClickEnd == null)
            { initFailed = true; Log.Line("puzzle init: member missing"); return; }
            inited = true;
            Log.Line("puzzle init ok");
        }

        static void Apply()
        {
            EnsureInit();
            if (!inited) return;

            object layer = Util.GetLayer(tPuzzle);
            if (layer == null) { Gate.Reset(); solved = false; prevStart = false; prevIndex = -1; LastState = "no UIPuzzleGame"; return; }
            if (!MiniGameUtil.PanelActive(layer, fGroup)) { Gate.Reset(); LastState = "board hidden"; return; }

            // result label shown -> auto-close once after the uniform delay
            if (MiniGameUtil.PanelActive(layer, fLabelEnd))
            {
                if (AutoClose && mLabelEnd != null && Gate.Tick(layer, true))
                {
                    try { mLabelEnd.Invoke(layer, new object[] { null }); } catch { }
                    if (Verbose) Log.Line("puzzle: end label dismissed");
                }
                LastState = "end label";
                return;
            }
            Gate.Cancel();

            bool start = (bool)fGameStart.GetValue(layer);
            int index = (int)fIndex.GetValue(layer);
            if (start && (!prevStart || index != prevIndex)) solved = false;   // new round
            prevStart = start; prevIndex = index;

            if (!start)
            {
                // the start (确定) button is showing: click it to begin the round (develop-mode
                // auto-start, same as mining/herbs). During the start animation it is hidden,
                // so this fires only once per round.
                GameObject btn = Util.ControlGo(fBtnStart != null ? fBtnStart.GetValue(layer) : null);
                if (btn != null && btn.activeInHierarchy && mBtnStart != null)
                {
                    mBtnStart.Invoke(layer, new object[] { null });
                    LastState = "auto-start";
                    return;
                }
                LastState = "waiting start";
                return;
            }
            if (fQuit != null && (bool)fQuit.GetValue(layer)) { LastState = "quit"; return; }
            if (solved) { LastState = "solved round " + index; return; }

            Solve(layer);
            solved = true;
            Clears++;
            LastState = "solved round " + index + " -> ClickEnd";
            if (Verbose) Log.Line("puzzle: placed all correct tiles, ClickEnd (round " + index + ")");
        }

        static void Solve(object layer)
        {
            object atlasLeft = AtlasOf(layer, fAtlasLeft);
            object atlasRight = AtlasOf(layer, fAtlasRight);
            PlaceList(layer, fLeft, atlasLeft, atlasRight);
            PlaceList(layer, fRightList, atlasLeft, atlasRight);
            // empty the cursor so no stray tile is held
            object cursor = fCursor != null ? fCursor.GetValue(layer) : null;
            if (cursor != null) { Ngui.Set(cursor, "atlas", null); Ngui.Set(cursor, "spriteName", ""); }
            mClickEnd.Invoke(layer, null);
        }

        static void PlaceList(object layer, FieldInfo listField, object atlasLeft, object atlasRight)
        {
            IList list = listField.GetValue(layer) as IList;
            if (list == null) return;
            foreach (object node in list)
            {
                if (node == null) continue;
                object ctrl = fGrid.GetValue(node);
                GameObject go = Util.ControlGo(ctrl);
                if (go == null) continue;
                Component spr = go.GetComponent(tUISprite);
                Component ans = go.GetComponent(tAnswer);
                if (spr == null || ans == null) continue;
                int answer = (int)fAnswerID.GetValue(ans);
                object atlas = answer < 12 ? atlasLeft : atlasRight;
                Ngui.Set(spr, "atlas", atlas);
                Ngui.Set(spr, "spriteName", answer.ToString());
                Ngui.MarkChanged(spr);
                fRight.SetValue(ans, true);
            }
        }

        static object AtlasOf(object layer, FieldInfo f)
        {
            GameObject go = Util.ControlGo(f.GetValue(layer));
            return go != null ? go.GetComponent(tUIAtlas) : null;
        }
    }
}
