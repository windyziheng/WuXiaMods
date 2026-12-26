// AutoFish.cs - automatic play for the fishing mini-game (钓鱼), following the
// game's own rules for both which fish may bite and what it costs.
//
// Selection (GetGameLv / GetFish / CheckFish):
//   m_iLv        = PlayerStatus.GetPropert(3, 2) / 10                     (0..11)
//   probability  = m_ValleyDataNode.m_Probability{m_iLv+1}
//   roll         = Random.Range(0, 51); band = first i with roll < list[i]
//   fishId       = m_aiFishID[band]; when 0 the game substitutes
//                  PlayerStatus.m_iSpecialGame (event fish, e.g. 怪鱼)
//   bait gate    = node.m_iBaitType 1/2/3 needs bait 100105 / 100106 / 100265
//
// Cost (GetFish, right after a successful catch):
//   PlayerStatus.LessBackpackItem(Game.ItemData.GetItemDataNode(m_iBaitID), 1)
//   if PlayerStatus.CheckItemAmount(m_iBaitID) == 0 -> m_iBaitID = -1
//
// Therefore one caught fish spends exactly one bait of the equipped kind, a fish
// whose bait type does not match can never be caught, and when a bait stack runs
// dry the driver switches to another bait the character actually owns.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoFish
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static readonly CloseGate Gate = new CloseGate();
        public static int AmountPerRound = 10;
        // used only when the game provides no valley (develop-menu entry point)
        public static int ValleyFallback = 1;

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        // FishDataNode.m_iBaitType -> required bait item id (from CheckFish)
        const int BaitType1 = 100105, BaitType2 = 100106, BaitType3 = 100265;
        // fishing rod item ids (SelectRodBait treats these as rods, not bait)
        static readonly int[] RodIds = new int[] { 100102, 100103, 100104 };

        static Type type, valleyType, fishNodeType, fishMgrType, statusType, itemNodeType, itemMgrType, riverType;
        static FieldInfo fStart, fEnd, fItemList, fClose, fLv, fBaitId, fValley, fAiFishId, fEndBg, fRiverType, fFishAmount,
                         fGift, fBaitType, fSpecialGame, fBackpack, fItemId, fItemType;
        static MethodInfo mGameStart, mAddReward, mEndGame, mClose, mSetValley,
                          mCheckAmount, mLessItem, mGetItemNode, mGetFishNode, mGetPropert;

        static bool ready, doneThisRound, sessionDone, prevRoundStarted;
        static int granted, baitsUsed;
        static float closeAt = -1f, retryAt = -1f;
        static string lastError = "";

        public static string Status()
        {
            return "auto fish: enabled=" + Enabled + " granted=" + granted + " baits=" + baitsUsed +
                   " ready=" + ready + (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Util.Find("Heluo.Wulin.UI.UIFish");
            valleyType = Util.Find("Heluo.Wulin.ValleyDataNode");
            fishNodeType = Util.Find("Heluo.Wulin.FishDataNode");
            fishMgrType = Util.Find("Heluo.Wulin.FishDataManager");
            statusType = Util.Find("Heluo.Wulin.PlayerStatus");
            itemNodeType = Util.Find("Heluo.Wulin.ItemDataNode");
            itemMgrType = Util.Find("Heluo.Wulin.ItemDataManager");
            riverType = Util.Find("RiverData");
            if (riverType != null) fRiverType = riverType.GetField("m_iRiverType", F);
            if (type == null || valleyType == null || fishNodeType == null || fishMgrType == null)
            { lastError = "types missing"; return; }

            fStart = Field(type, "m_bStart");
            fEnd = Field(type, "m_bEnd");
            fItemList = Field(type, "m_ItemList");
            fClose = Field(type, "m_BtnClose");
            fEndBg = Field(type, "m_EndBackground");
            fLv = Field(type, "m_iLv");
            fBaitId = Field(type, "m_iBaitID");
            fValley = Field(type, "m_ValleyDataNode");
            fAiFishId = Field(type, "m_aiFishID");
            fFishAmount = Field(type, "m_iFishAmount");

            fGift = Field(fishNodeType, "m_iGiftID");
            fBaitType = Field(fishNodeType, "m_iBaitType");
            if (statusType != null)
            {
                fSpecialGame = statusType.GetField("m_iSpecialGame", F);
                fBackpack = statusType.GetField("m_BackpackList", F);
                mCheckAmount = Util.MethodByArity(statusType, "CheckItemAmount", 1);
                mLessItem = Util.MethodByArity(statusType, "LessBackpackItem", 2);
                mGetPropert = Util.MethodByArity(statusType, "GetPropert", 2);
            }
            if (itemNodeType != null)
            {
                fItemId = Field(itemNodeType, "m_iItemID");
                fItemType = Field(itemNodeType, "m_iItemType");
            }
            mGetItemNode = Util.MethodByArity(itemMgrType, "GetItemDataNode", 1);

            mGameStart = Method(type, "GameStart", 0);
            mAddReward = Method(type, "AddReward", 1);
            mEndGame = Method(type, "EndGame", 0);
            mClose = Method(type, "BtnCloseOnClick", 1);
            mSetValley = Method(type, "SetValleyData", 1);
            mGetFishNode = Util.MethodByArity(fishMgrType, "GetFishDataNode", 1);

            ready = fStart != null && fEnd != null && fGift != null && mGameStart != null &&
                    mAddReward != null && mEndGame != null && fAiFishId != null;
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
                if (layer == null) { doneThisRound = false; sessionDone = false; closeAt = -1f; return; }
                bool roundStarted = fStart != null && (bool)fStart.GetValue(layer);
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player re-enters, so a
                    // rising edge of m_bStart means a brand new round may be played
                    if (roundStarted && !prevRoundStarted)
                    {
                        Gate.Rearm();
                        doneThisRound = false;
                        sessionDone = false;
                        Log.Line("fish: new round on the same UI, gate re-armed");
                    }
                    else
                    {
                        prevRoundStarted = roundStarted;
                        return;
                    }
                }
                prevRoundStarted = roundStarted;

                if (sessionDone)
                {
                    bool settled = (fEnd != null && (bool)fEnd.GetValue(layer)) ||
                                    (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg));
                    if (!settled)
                    {
                        // the settled result was dismissed by hand: the round is over. Mark
                        // the instance done so the driver does not re-draw / re-grant (or
                        // auto-restart via GameStart) from the leftover state. A new round
                        // re-arms on the m_bStart rising edge above.
                        sessionDone = false; doneThisRound = false; closeAt = -1f; Gate.MarkDone(layer); return;
                    }
                    CloseIfDue(layer);
                    return;
                }

                if ((bool)fEnd.GetValue(layer) || (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg)))
                {
                    sessionDone = true;
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                if (!(bool)fStart.GetValue(layer)) { mGameStart.Invoke(layer, null); return; }
                if (doneThisRound) return;

                // entering the fishing game from the develop menu leaves
                // m_ValleyDataNode null (only a map spot sets it); fall back to a real
                // valley so the draw has a probability table to use
                if (fValley.GetValue(layer) == null && mSetValley != null)
                {
                    int valleyId = RiverValleyId();
                    mSetValley.Invoke(layer, new object[] { valleyId });
                    if (fValley.GetValue(layer) == null)
                    {
                        lastError = "no fishing spot available";
                        retryAt = Time.realtimeSinceStartup + 2f;
                        return;
                    }
                    Log.Line("fish: game left m_ValleyDataNode empty (develop-menu entry), using river type " + valleyId);
                }

                int wanted = Math.Max(1, AmountPerRound);
                int added = 0;

                for (int i = 0; i < wanted; i++)
                {
                    int bait = EnsureBait(layer);
                    if (bait < 0) { lastError = "no bait left"; break; }

                    object node = DrawFish(layer, bait);
                    if (node == null)
                    {
                        int alt = PickBait(layer, bait);
                        if (alt < 0) { lastError = "no catchable fish for current spot+bait+level"; break; }
                        fBaitId.SetValue(layer, alt);
                        bait = alt;
                        node = DrawFish(layer, bait);
                        if (node == null) break;
                    }

                    int gift = (int)fGift.GetValue(node);
                    if (gift <= 0) continue;

                    ConsumeBait(layer, bait);       // one fish = one bait
                    mAddReward.Invoke(layer, new object[] { gift });
                    added++;
                }

                if (added == 0) { retryAt = Time.realtimeSinceStartup + 3f; return; }

                if (fFishAmount != null)
                {
                    int prevFish = 0;
                    try { prevFish = (int)fFishAmount.GetValue(layer); } catch { }
                    try { fFishAmount.SetValue(layer, prevFish + added); } catch { }
                }
                granted += added;
                lastError = "";
                doneThisRound = true;
                mEndGame.Invoke(layer, null);
                sessionDone = true;
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                retryAt = Time.realtimeSinceStartup + 1f;
            }
        }

        // ---------------------------------------------------------------- bait

        static int EnsureBait(object layer)
        {
            int bait = fBaitId != null ? (int)fBaitId.GetValue(layer) : -1;
            if (bait > 0 && Amount(bait) > 0) return bait;

            int alt = PickBait(layer, -1);
            if (alt > 0) { fBaitId.SetValue(layer, alt); return alt; }
            return -1;
        }

        // bait the character owns (item type 7, excluding rods), preferring one that
        // has at least one legal fish for the current level / spot
        static int PickBait(object layer, int exclude)
        {
            List<int> candidates = new List<int>();
            try
            {
                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                if (status == null || fBackpack == null) return -1;
                IList bag = fBackpack.GetValue(status) as IList;
                if (bag == null) return -1;

                for (int i = 0; i < bag.Count; i++)
                {
                    object backpackNode = bag[i];
                    if (backpackNode == null) continue;
                    FieldInfo f = backpackNode.GetType().GetField("_ItemDataNode", F);
                    object item = f != null ? f.GetValue(backpackNode) : null;
                    if (item == null || fItemId == null || fItemType == null) continue;
                    int id = (int)fItemId.GetValue(item);
                    int itemType = (int)fItemType.GetValue(item);
                    if (itemType != 7) continue;
                    if (Array.IndexOf(RodIds, id) >= 0) continue;
                    if (id == exclude) continue;
                    if (Amount(id) <= 0) continue;
                    if (!candidates.Contains(id)) candidates.Add(id);
                }
            }
            catch (Exception e) { lastError = "bait scan: " + e.GetType().Name; return -1; }

            // first pass: a bait that can actually catch something here
            for (int i = 0; i < candidates.Count; i++)
                if (DrawFish(layer, candidates[i]) != null) return candidates[i];

            return candidates.Count > 0 ? candidates[0] : -1;
        }

        // the fishing UI carries RiverData on the water areas; ValleyOnClick() feeds its
        // m_iRiverType straight into SetValleyData(), so that value is the valley the
        // player would get by clicking that water in develop mode
        static int RiverValleyId()
        {
            try
            {
                if (riverType != null && fRiverType != null)
                {
                    UnityEngine.Object river = UnityEngine.Object.FindObjectOfType(riverType);
                    if (river != null) return (int)fRiverType.GetValue(river);
                }
            }
            catch { }
            return ValleyFallback;
        }

        static int Amount(int itemId)
        {
            try
            {
                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                if (status == null || mCheckAmount == null) return 0;
                object v = mCheckAmount.Invoke(status, new object[] { itemId });
                return v is int ? (int)v : 0;
            }
            catch { return 0; }
        }

        // mirrors GetFish(): spend one bait, clear the equipment when the stack is empty
        static void ConsumeBait(object layer, int baitId)
        {
            try
            {
                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                object itemNode = ItemNode(baitId);
                if (status != null && itemNode != null && mLessItem != null)
                    mLessItem.Invoke(status, new object[] { itemNode, 1 });
                baitsUsed++;
                if (Amount(baitId) <= 0) fBaitId.SetValue(layer, -1);
            }
            catch (Exception e) { lastError = "bait consume: " + e.GetType().Name; }
        }

        static object ItemNode(int itemId)
        {
            try
            {
                object mgr = null;
                PropertyInfo p = itemMgrType != null ? itemMgrType.GetProperty("ItemData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) : null;
                if (p != null) mgr = p.GetValue(null, null);
                if (mgr == null && itemMgrType != null)
                {
                    FieldInfo f = itemMgrType.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (f != null) mgr = f.GetValue(null);
                }
                if (mgr == null || mGetItemNode == null) return null;
                return mGetItemNode.Invoke(mgr, new object[] { itemId });
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- draw

        // one draw following GetFish()/CheckFish() rules with the given bait
        static object DrawFish(object layer, int baitId)
        {
            object valley = fValley.GetValue(layer);
            if (valley == null) { lastError = "no fishing spot (m_ValleyDataNode is null)"; return null; }

            int[] ai = fAiFishId.GetValue(layer) as int[];
            if (ai == null || ai.Length == 0) return null;

            int lv = fLv != null ? (int)fLv.GetValue(layer) : 0;
            if (lv < 0) lv = 0;
            if (lv > 11) lv = 11;

            FieldInfo probsField = valleyType.GetField("m_Probability" + (lv + 1), F);
            IList probs = probsField != null ? probsField.GetValue(valley) as IList : null;
            if (probs == null || probs.Count == 0) return null;

            int special = fSpecialGame != null ? SpecialGameId() : 0;

            for (int attempt = 0; attempt < 24; attempt++)
            {
                int roll = UnityEngine.Random.Range(0, 51);
                int band = -1;
                for (int i = 0; i < probs.Count; i++)
                    if (roll < (int)probs[i]) { band = i; break; }
                if (band < 0 || band >= ai.Length) continue;

                int fishId = ai[band];
                if (fishId == 0)
                {
                    if (special == 0) continue;   // event slot without an event
                    fishId = special;
                }

                object node = GetFishNode(fishId);
                if (node == null) continue;

                int baitType = fBaitType != null ? (int)fBaitType.GetValue(node) : 0;
                if (baitType != 0 && !BaitMatches(baitType, baitId)) continue;
                return node;
            }
            return null;
        }

        static int SpecialGameId()
        {
            try
            {
                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                if (status == null || fSpecialGame == null) return 0;
                return (int)fSpecialGame.GetValue(status);
            }
            catch { return 0; }
        }

        static bool BaitMatches(int baitType, int baitId)
        {
            if (baitType == 1) return baitId == BaitType1;
            if (baitType == 2) return baitId == BaitType2;
            if (baitType == 3) return baitId == BaitType3;
            return true;
        }

        static object GetFishNode(int fishId)
        {
            try
            {
                object mgr = Util.GetSingleton("Heluo.Wulin.FishDataManager");
                if (mgr == null || mGetFishNode == null) return null;
                return mGetFishNode.Invoke(mgr, new object[] { fishId });
            }
            catch { return null; }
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
}



















