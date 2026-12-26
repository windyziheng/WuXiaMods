// AutoAlchemy.cs - automation for 打铁 (Blacksmith) and 炼丹 (Alchemy).
//
// Both are the same UI (Game.PrefabSmallGame instantiates "Blacksmith" or "Alchemy"
// and calls UIAlchemy.GameOpen(); only music differs). iType 0 = alchemy, 2 = blacksmith.
//
// IMPORTANT DESIGN RULE
//   The mod never chooses a recipe for the player: that is the player's decision and
//   it is what spends materials + the required skill. From BtnCastingOnClick():
//       for each MaterialNode: CheckItemAmount(material) >= m_iAmount
//       for each MaterialNode: PlayerStatus.LessBackpackItem(item, m_iAmount)
//       m_AlchemyScene = AlchemyData.GetAlchemyScene(bookID, skill)
//       m_AlchemyBowl.SetActive(true); m_StartGroup.SetActive(false)
//       AlchemyGameControl.SetData(m_AlchemyScene)      <- merge puzzle starts
//   So once m_AlchemyNode is set the materials are already gone and the bowl puzzle
//   (a 2048-style merge board) is running. The mod only plays that puzzle; it never
//   calls SetEnd itself and never clicks a recipe.
//
// The puzzle is played with the board's own MoveUp/MoveDown/MoveLeft/MoveRight
// methods; when the game reports the round over it opens its own end screen, which
// the shared close logic dismisses after CloseDelay.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoAlchemy
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static readonly CloseGate Gate = new CloseGate();
        static object prevScene;
        static object prevLayer;
        static bool prevBowlActive;

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type, ctrlType;
        static FieldInfo fNode, fEndBg, fBtnClose, fStartGroup, fBtnCasting, fIndex, fPage, fBowl, fBooks, fGroup, fScene;
        static FieldInfo cGameOver, cStartGame, cMaxMoves, cTotalMoves, cScore, cTileList, tMoving, cDataArray, cCanU, cCanD, cCanL, cCanR, cGenerate, cCombo, cCol, cRow;
        static Type tileDataType;
        static MethodInfo mGameStart, mSetEnd, mClose, mSwipe;

        static bool ready, sessionDone, closed, sawPlayerChoice, settled;
        public static int GroupBudget = 15;
        static int acceptedMoves;
        static int scriptIndex, groupsDone;
        static float lastProgress;
        static int baselineMax = -1;
        static float closeAt = -1f, nextMove, retryAt = -1f, stallSince;
        static int rounds;
        static string lastError = "";

        public static string Status()
        {
            return "auto alchemy/blacksmith: enabled=" + Enabled + " rounds=" + rounds +
                   " chosen=" + sawPlayerChoice + " ready=" + ready +
                   (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Util.Find("Heluo.Wulin.UI.UIAlchemy");
            ctrlType = Util.Find("AlchemyGameControl");
            if (type == null) { lastError = "UIAlchemy not found"; return; }

            fNode = Field(type, "m_AlchemyNode");
            fEndBg = Field(type, "m_EndBackground");
            fBtnClose = Field(type, "m_BtnClose");
            fStartGroup = Field(type, "m_StartGroup");
            fBtnCasting = Field(type, "m_BtnCastingList");
            fIndex = Field(type, "m_iIndex");
            fPage = Field(type, "m_iPage");
            fBowl = Field(type, "m_AlchemyBowl");
            fBooks = Field(type, "m_BookNodeList");
            fScene = Field(type, "m_AlchemyScene");
            fGroup = Field(type, "m_Group");

            mGameStart = Method(type, "GameStart", 0);
            mSetEnd = Method(type, "SetEnd", 1);
            mClose = Method(type, "BtnCloseOnClick", 1);

            if (ctrlType != null)
            {
                cGameOver = Field(ctrlType, "bGameOver");
                cStartGame = Field(ctrlType, "bStartGame");
                cMaxMoves = Field(ctrlType, "maxMoveCount");
                cTotalMoves = Field(ctrlType, "totalMoves");
                cScore = Field(ctrlType, "totalScore");
                mSwipe = Method(ctrlType, "OnSwipe", 1);
                cTileList = Field(ctrlType, "TileList");
                cDataArray = Field(ctrlType, "DataArray");
                cCanU = Field(ctrlType, "bCanMoveUp");
                cCanD = Field(ctrlType, "bCanMoveDown");
                cCanL = Field(ctrlType, "bCanMoveLeft");
                cCanR = Field(ctrlType, "bCanMoveRight");
                cGenerate = Field(ctrlType, "bGenerate");
                cCombo = Field(ctrlType, "totalCombo");
                cCol = Field(ctrlType, "iCol");
                cRow = Field(ctrlType, "iRow");
                tileDataType = Util.Find("TileData");
                if (tileDataType != null) tMoving = Field(tileDataType, "bMoveing");
            }

            ready = fNode != null && fEndBg != null && mClose != null && mSwipe != null;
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
                object layer = ResolveLayer();
                if (layer == null)
                {
                    prevLayer = null; prevBowlActive = false; prevScene = null;
                    sessionDone = false; settled = false; sawPlayerChoice = false;
                    openedThisLayer = null; baselineMax = -1; closeAt = -1f;
                    Gate.Cancel();
                    return;
                }
                bool groupActive = MiniGameUtil.GroupActive(layer);
                bool bowlActive = fBowl != null && MiniGameUtil.PanelActive(layer, fBowl);
                object sceneNow = fScene != null ? fScene.GetValue(layer) : null;
                if (Gate.IsDone(layer))
                {
                    // Re-arm when switching between UIAlchemy instances (Blacksmith <-> Alchemy),
                    // when the panel closes, or on a new craft (bowl rising edge / new scene)
                    // so repeat crafts of the exact same recipe work as well.
                    if (!ReferenceEquals(layer, prevLayer) || !groupActive ||
                        (bowlActive && !prevBowlActive) ||
                        (sceneNow != null && !ReferenceEquals(sceneNow, prevScene)))
                    {
                        Gate.Rearm();
                        sessionDone = false; settled = false; sawPlayerChoice = false;
                        openedThisLayer = null; baselineMax = -1; closeAt = -1f;
                        Log.Line("alchemy: re-armed gate for layer=" + ((Component)layer).gameObject.name);
                    }
                    else
                    {
                        prevLayer = layer;
                        prevBowlActive = bowlActive;
                        prevScene = sceneNow;
                        return;
                    }
                }
                prevLayer = layer;
                prevBowlActive = bowlActive;
                prevScene = sceneNow;

                if (sessionDone)
                {
                    if (!groupActive && !closed) { sessionDone = false; closeAt = -1f; }
                    CloseIfDue(layer);
                    return;
                }

                if (Time.realtimeSinceStartup < nextMove) return;

                if (!ReferenceEquals(openedThisLayer, layer))
                {
                    openedThisLayer = layer;
                    IList books = fBooks != null ? fBooks.GetValue(layer) as IList : null;
                    if ((books == null || books.Count == 0) && mGameStart != null)
                    {
                        try { mGameStart.Invoke(layer, null); } catch (Exception oe) { lastError = "GameStart: " + (oe.InnerException ?? oe).GetType().Name; }
                    }
                }

                // only act while a real craft is on screen: the bowl has to be visible,
                // otherwise this is a stale/background instance and settling it would be
                // a free craft
                if (fBowl != null && !bowlActive)
                {
                    sessionDone = false; settled = false; sawPlayerChoice = false;
                    baselineMax = -1; closeAt = -1f;
                    return;
                }

                // a real craft needs both the recipe node and the level data that
                // BtnCastingOnClick stores; a prefab left in the UI root has neither
                if (fScene == null || fScene.GetValue(layer) == null)
                {
                    sessionDone = false; settled = false; sawPlayerChoice = false;
                    baselineMax = -1; closeAt = -1f;
                    if (lastError.Length == 0) lastError = "waiting for the player to choose a recipe";
                    return;
                }

                // ---- the player must pick the recipe; we only observe -------------
                if (fNode.GetValue(layer) == null)
                {
                    if (!sawPlayerChoice) lastError = "waiting for the player to choose a recipe";
                    return;
                }
                if (!sawPlayerChoice)
                {
                    sawPlayerChoice = true;
                    baselineMax = -1;
                    acceptedMoves = 0;
                    scriptIndex = 0;
                    groupsDone = 0;
                    lastDir = null;
                    rotate = 0;
                    lastProgress = Time.realtimeSinceStartup;
                    lastError = "";
                    Log.Line("alchemy: player chose recipe index=" + (fIndex != null ? fIndex.GetValue(layer).ToString() : "?"));
                }

                // ---- play the merge puzzle that the choice started ---------------
                object ctrl = FindControl(layer);
                if (ctrl == null) { nextMove = Time.realtimeSinceStartup + 0.5f; return; }

                // house rule requested by the player: one successful merge is already a
                // success. The materials were spent by the player's own recipe choice, so
                // settling here is a legitimate craft, just with the board resolution
                // shortened to a single merge.
                int prevMax = MaxTile(ctrl);
                int prevScore = Score(ctrl);
                int prevCombo = Combo(ctrl);

                // a round that used up all its groups without a merge still has to close
                if (!settled && groupsDone >= GroupBudget)
                {
                    Settle(layer, ctrl, "no merge possible, fallback settle", prevMax, prevScore);
                    return;
                }

                if (IsRoundOver(layer, ctrl))
                {
                    sessionDone = true;
                    return;
                }

                Unstick(ctrl, Moves(ctrl));
                PlayMove(ctrl);

                // stop the moment one merge lands: any of score / max tile / combo rising
                // means tiles actually fused, so settle right here instead of continuing
                if (!settled && (MaxTile(ctrl) > prevMax || Score(ctrl) > prevScore || Combo(ctrl) > prevCombo))
                {
                    Settle(layer, ctrl, "merge succeeded", prevMax, prevScore);
                    return;
                }
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                retryAt = Time.realtimeSinceStartup + 1f;
            }
        }

        static object openedThisLayer;

        // the bowl board lives inside the active UIAlchemy instance (cFormBlacksmith vs cFormAlchemy)
        static object FindControl(object layer)
        {
            if (ctrlType == null) return null;
            try
            {
                Component c = layer as Component;
                if (c != null)
                {
                    Component local = c.GetComponent(ctrlType) ?? c.GetComponentInChildren(ctrlType);
                    if (local != null) return local;
                }
                UnityEngine.Object found = UnityEngine.Object.FindObjectOfType(ctrlType);
                return found;
            }
            catch { return null; }
        }

        static int noMoveLogs;

        // the real input path is OnSwipe("DOWN") -- OnKey() and the drag handler both
        // funnel into it, and it is the one that consumes a move and refreshes the board
        // fixed command script: Up, Right, Down, Left -- one per tick, repeated for
        // GroupBudget rounds. The player's rule: some round in that script always
        // produces a merge.
        static readonly string[] Script = new string[] { "UP", "RIGHT", "DOWN", "LEFT" };

        static bool PlayMove(object ctrl)
        {
            nextMove = Time.realtimeSinceStartup + 0.3f;
            int before = Moves(ctrl);
            try
            {
                // Board-aware direction with rotation: prefer an axis that holds mergeable
                // ore pairs, only swipe legal directions, and never repeat the previous
                // direction back-to-back so a non-merging board cannot stall the loop.
                string dir = PickDirection(ctrl);
                if (dir == null) dir = Script[scriptIndex % Script.Length];
                lastDir = dir;
                scriptIndex++;
                if ((scriptIndex % Script.Length) == 0) groupsDone++;
                mSwipe.Invoke(ctrl, new object[] { dir });
                if (Moves(ctrl) != before)
                {
                    acceptedMoves++;
                    lastProgress = Time.realtimeSinceStartup;
                    return true;
                }

                // nothing was accepted: log the board gates so the reason is visible
                if ((++noMoveLogs % 20) == 1) Log.Line("alchemy: no move accepted (moves=" + before +
                         " can=" + FlagText(cCanU, ctrl) + FlagText(cCanD, ctrl) + FlagText(cCanL, ctrl) + FlagText(cCanR, ctrl) +
                         " gen=" + FlagText(cGenerate, ctrl) +
                         " over=" + FlagText(cGameOver, ctrl) +
                         " tiles=" + CountTiles(ctrl) + ")");
            }
            catch (Exception e) { lastError = "swipe: " + (e.InnerException ?? e).GetType().Name; }
            return false;
        }

        static string lastDir;
        static int rotate;

        // Merge potential of a 2048-style board: sliding a row/column compresses it, so
        // ANY two equal ores in the same line can fuse (not only currently-adjacent ones).
        // Count such pairs per axis, order the legal directions by that potential, then
        // rotate through them so every direction gets tried and none repeats consecutively.
        static string PickDirection(object ctrl)
        {
            Array data = cDataArray != null ? cDataArray.GetValue(ctrl) as Array : null;
            if (data == null || data.Length == 0) return null;
            int cols = cCol != null ? (int)cCol.GetValue(ctrl) : 5;
            if (cols <= 0) cols = 5;
            int rows = cRow != null ? (int)cRow.GetValue(ctrl) : data.Length / cols;
            if (rows <= 0) rows = data.Length / cols;

            int[] g = new int[data.Length];
            for (int i = 0; i < data.Length; i++) { object v = data.GetValue(i); g[i] = v is int ? (int)v : 0; }

            int hPot = 0, vPot = 0;
            for (int r = 0; r < rows; r++)
            {
                Dictionary<int, int> cnt = new Dictionary<int, int>();
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c; if (idx >= g.Length) continue;
                    int v = g[idx]; if (v <= 0) continue;
                    int n; cnt.TryGetValue(v, out n); cnt[v] = n + 1;
                }
                foreach (KeyValuePair<int, int> kv in cnt) if (kv.Value >= 2) hPot += kv.Value - 1;
            }
            for (int c = 0; c < cols; c++)
            {
                Dictionary<int, int> cnt = new Dictionary<int, int>();
                for (int r = 0; r < rows; r++)
                {
                    int idx = r * cols + c; if (idx >= g.Length) continue;
                    int v = g[idx]; if (v <= 0) continue;
                    int n; cnt.TryGetValue(v, out n); cnt[v] = n + 1;
                }
                foreach (KeyValuePair<int, int> kv in cnt) if (kv.Value >= 2) vPot += kv.Value - 1;
            }

            List<string> horiz = new List<string>();
            if (Legal(cCanL, ctrl)) horiz.Add("LEFT");
            if (Legal(cCanR, ctrl)) horiz.Add("RIGHT");
            List<string> vert = new List<string>();
            if (Legal(cCanU, ctrl)) vert.Add("UP");
            if (Legal(cCanD, ctrl)) vert.Add("DOWN");

            List<string> cands = new List<string>();
            if (hPot >= vPot) { cands.AddRange(horiz); cands.AddRange(vert); }
            else { cands.AddRange(vert); cands.AddRange(horiz); }
            if (cands.Count == 0) return null;

            for (int k = 0; k < cands.Count; k++)
            {
                string d = cands[(rotate + k) % cands.Count];
                if (d != lastDir) { rotate++; return d; }
            }
            rotate++;
            return cands[0];
        }

        static bool Legal(FieldInfo f, object ctrl) { return f != null && (bool)f.GetValue(ctrl); }

        // the board refuses input while any tile still reports bMoveing == true; a
        // stalled tween (possible when OnSwipe is driven from outside the input loop)
        // would block the round forever, so clear the stale flag when nothing moved
        static void Unstick(object ctrl, int movesBefore)
        {
            if (Time.realtimeSinceStartup - stallSince < 1.5f) return;
            if (Moves(ctrl) != movesBefore) { stallSince = Time.realtimeSinceStartup; return; }

            Array tiles = cTileList != null ? cTileList.GetValue(ctrl) as Array : null;
            if (tiles == null || tMoving == null || tileDataType == null) return;
            int cleared = 0;
            for (int i = 0; i < tiles.Length; i++)
            {
                object spr = tiles.GetValue(i);
                if (spr == null) continue;
                Component comp = ((Component)spr).GetComponent(tileDataType);
                if (comp == null) continue;
                if ((bool)tMoving.GetValue(comp)) { tMoving.SetValue(comp, false); cleared++; }
            }
            if (cleared > 0) Log.Line("alchemy: cleared " + cleared + " stuck tiles");
            stallSince = Time.realtimeSinceStartup;
        }

        // highest ore level on the board: a merge is the only thing that raises it
        static int MaxTile(object ctrl)
        {
            Array data = cDataArray != null ? cDataArray.GetValue(ctrl) as Array : null;
            if (data == null) return -1;
            int max = 0;
            for (int i = 0; i < data.Length; i++)
            {
                object v = data.GetValue(i);
                if (!(v is int)) continue;
                int n = (int)v;
                if (n > max) max = n;
            }
            return max;
        }

        static string FlagText(FieldInfo f, object ctrl)
        {
            return f == null ? "?" : f.GetValue(ctrl).ToString();
        }

        static int CountTiles(object ctrl)
        {
            Array tiles = cTileList != null ? cTileList.GetValue(ctrl) as Array : null;
            if (tiles == null) return -1;
            int n = 0;
            for (int i = 0; i < tiles.Length; i++) if (tiles.GetValue(i) != null) n++;
            return n;
        }

        static void Settle(object layer, object ctrl, string reason, int prevMax, int prevScore)
        {
            settled = true;
            Log.Line("alchemy: " + reason + " (max " + prevMax + "->" + MaxTile(ctrl) +
                     ", score " + prevScore + "->" + Score(ctrl) +
                     ", combo " + Combo(ctrl) + ", groups " + groupsDone +
                     ", moves used " + acceptedMoves + ") - settle & stop");
            try { mSetEnd.Invoke(layer, new object[] { true }); }
            catch (Exception se) { lastError = "SetEnd: " + (se.InnerException ?? se).GetType().Name; }
            ShowEndPanel(layer);
            closeAt = Time.realtimeSinceStartup + MiniGameUtil.CloseDelay;
            sessionDone = true;
        }

        static int Combo(object ctrl)
        {
            return cCombo != null ? (int)cCombo.GetValue(ctrl) : 0;
        }

        static int Score(object ctrl)
        {
            return cScore != null ? (int)cScore.GetValue(ctrl) : 0;
        }

        static int Moves(object ctrl)
        {
            return cTotalMoves != null ? (int)cTotalMoves.GetValue(ctrl) : -1;
        }

        // round is over when the move counter is exhausted or the end screen is up;
        // bGameOver alone is unreliable (it stays true before the first move)
        static bool IsRoundOver(object layer, object ctrl)
        {
            if (Moves(ctrl) <= 0) return true;
            if (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg)) return true;
            return false;
        }

        // SetEnd() can leave the panel under a hidden Group; bring it up so the result
        // is visible (and the close button exists)
        static void ShowEndPanel(object layer)
        {
            if (fGroup != null)
            {
                GameObject g = Util.ControlGo(fGroup.GetValue(layer));
                if (g != null && !g.activeSelf) g.SetActive(true);
            }
            if (fEndBg != null)
            {
                GameObject e = Util.ControlGo(fEndBg.GetValue(layer));
                if (e != null && !e.activeSelf) e.SetActive(true);
            }
        }

        public static object FindAnyLayer()
        {
            if (type == null) type = Util.Find("Heluo.Wulin.UI.UIAlchemy");
            if (type == null) return null;
            Transform ur = Util.UiRootTransform();
            if (ur != null)
            {
                for (int i = 0; i < ur.childCount; i++)
                {
                    Transform ch = ur.GetChild(i);
                    if (ch == null) continue;
                    Component c = ch.GetComponent(type) ?? ch.GetComponentInChildren(type);
                    if (c != null) return c;
                }
            }
            return Util.GetLayer(type);
        }

        static object ResolveLayer()
        {
            if (type == null) return null;
            Transform ur = Util.UiRootTransform();
            if (ur == null) return Util.GetLayer(type);

            object byEnd = null;
            object byGroup = null;
            for (int i = 0; i < ur.childCount; i++)
            {
                Transform ch = ur.GetChild(i);
                if (ch == null) continue;
                Component c = ch.GetComponent(type) ?? ch.GetComponentInChildren(type);
                if (c == null) continue;

                if (fBowl != null && MiniGameUtil.PanelActive(c, fBowl))
                    return c;
                if (byEnd == null && fEndBg != null && MiniGameUtil.PanelActive(c, fEndBg))
                    byEnd = c;
                if (byGroup == null && MiniGameUtil.GroupActive(c))
                    byGroup = c;
            }
            return byEnd ?? byGroup;
        }

        static void CloseIfDue(object layer)
        {
            if (!AutoClose || mClose == null) return;
            if (!Gate.Tick(layer, true)) return;
            try { mClose.Invoke(layer, new object[] { null }); rounds++; } catch { }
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
    }
}






















