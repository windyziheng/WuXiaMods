// AutoHunt.cs - automatic play for the hunting mini-game (打猎), following the
// game's own numbers instead of inventing them.
//
// Formulas taken from the game's IL:
//   SetBowData()      m_iArrowAmount = PlayerStatus.CheckItemAmount(100051)   (real arrow stock)
//                     m_ItemBowList  = backpack items with m_iItemType == 5, except 100051
//   BtnBowOnClick()   equips the chosen bow -> m_BowDataNode (+ sprite names)
//   GetPlayerLv()     hunting skill = PlayerStatus.GetPropert(3, 1) -> m_iLevel (0..11)
//   ReloadArrow()     HuntArrow.m_iAtk = m_BowDataNode.m_iAtk + (int)(huntSkill * 0.1)
//                     HuntArrow.m_fMoveSpeed = m_BowDataNode.m_iSpeed
//   ProduceAnimal()   HuntAnimal.m_iHp = AnimalDataNode.m_iAnimalHp
//   Fire()            m_iUseArrowAmount++; remaining = m_iArrowAmount - used;
//                     remaining == 0 -> EndGame()  (running out of arrows ends the round)
//   OnTriggerStay2D() arrow hit: m_iHp -= HuntArrow.m_iAtk; m_iHp <= 0 -> dead,
//                     SetRewardItem(), PlayHitEnd() -> UIHunt.SetReward(item, animal, point)
//
// So one animal needs ceil(hp / damage) arrows, every shot spends one arrow, the
// reload time of the equipped bow paces the shots, and the round stops when the
// player's arrows run out (or when the score cap is reached).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoHunt
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static bool prevRoundActive;
        static readonly CloseGate Gate = new CloseGate();

        // stop shooting once the score reaches this value (0 = no cap)
        // debug only: pick a bow and start the round ourselves (never in normal play)
        public static bool DebugAutoStart = false;
        public static int PointCap = 4000;
        public static float MinShotInterval = 0.25f;
        // wait until the animal has risen about half way before shooting
        public static float AimDelay = 0.35f;
        public static float MaxRoundSeconds = 900f;

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type, animalType, bowNodeType, bowMgrType, statusType, itemNodeType;
        static FieldInfo fStart, fEnd, fOverTime, fProduce, fArrow, fArrowReady, fClose, fPoint,
                         fLessTime, fBowNode, fBtnBowList, fItemBowList, fUseArrow,
                         aDead, aHp, aItemId, aDataNode, dAnimalId, dPoint, aSpawnTime,
                         iNodeId, iNodeType, bBowAtk, bBowReload, bBowSpeed, fEndBg;
        static MethodInfo mSetReward, mClose, mSetBowData, mGameStart, mBtnBowOnClick, mFire,
                          aSetRewardItem, aAnimalLeave, aPlayHit;

        static bool ready, sessionDone, capped, started;
        static int kills, damage, arrowsAtStart;
        static float nextShot, roundStart;
        static float closeAt = -1f, retryAt = -1f;
        static string lastError = "";

        public static string Status()
        {
            return "auto hunt: enabled=" + Enabled + " kills=" + kills + " damage=" + damage +
                   " arrows=" + arrowsAtStart + " capped=" + capped + " ready=" + ready +
                   (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        public static void Init()
        {
            ready = false;
            type = Util.Find("Heluo.Wulin.UI.UIHunt");
            animalType = Util.Find("HuntAnimal");
            Type dataType = Util.Find("Heluo.Wulin.AnimalDataNode");
            bowNodeType = Util.Find("Heluo.Wulin.BowDataNode");
            bowMgrType = Util.Find("Heluo.Wulin.BowDataManager");
            statusType = Util.Find("Heluo.Wulin.PlayerStatus");
            itemNodeType = Util.Find("Heluo.Wulin.ItemDataNode");
            if (type == null || animalType == null || dataType == null || bowNodeType == null)
            { lastError = "types missing"; return; }

            fStart = Field(type, "m_bStart");
            fEnd = Field(type, "m_bEnd");
            fOverTime = Field(type, "m_fOverTime");
            fProduce = Field(type, "m_bProduce");
            fArrow = Field(type, "m_iArrowAmount");
            fArrowReady = Field(type, "m_bArrowReady");
            fClose = Field(type, "m_BtnClose");
            fPoint = Field(type, "m_iPoint");
            fLessTime = Field(type, "m_fLessTime");
            fEndBg = Field(type, "m_EndBackground");
            fEndBg = Field(type, "m_EndBackground");
            fBowNode = Field(type, "m_BowDataNode");
            fBtnBowList = Field(type, "m_BtnBowList");
            fItemBowList = Field(type, "m_ItemBowList");
            fUseArrow = Field(type, "m_iUseArrowAmount");

            aDead = Field(animalType, "m_bDead");
            aHp = Field(animalType, "m_iHp");
            aItemId = Field(animalType, "m_iItemID");
            aDataNode = Field(animalType, "m_AnimalDataNode");
            aSpawnTime = Field(animalType, "m_fDelayedTime");
            dAnimalId = Field(dataType, "m_iAnimalID");
            dPoint = Field(dataType, "m_ipoint");

            if (itemNodeType != null)
            {
                iNodeId = Field(itemNodeType, "m_iItemID");
                iNodeType = Field(itemNodeType, "m_iItemType");
            }
            bBowAtk = Field(bowNodeType, "m_iAtk");
            bBowReload = Field(bowNodeType, "m_fReload");
            bBowSpeed = Field(bowNodeType, "m_iSpeed");

            mSetReward = Method(type, "SetReward", 3);
            mClose = Method(type, "BtnCloseOnClick", 1);
            mSetBowData = Method(type, "SetBowData", 0);
            mGameStart = Method(type, "GameStart", 0);
            mBtnBowOnClick = Method(type, "BtnBowOnClick", 1);
            mFire = Method(type, "Fire", 0);

            aSetRewardItem = Method(animalType, "SetRewardItem", 0);
            aAnimalLeave = Method(animalType, "AnimalLeave", 0);
            aPlayHit = Method(animalType, "playHit", 0);

            ready = fStart != null && fEnd != null && mSetReward != null && fPoint != null &&
                    aDead != null && aHp != null && aItemId != null && aDataNode != null &&
                    dAnimalId != null && dPoint != null && aSetRewardItem != null && mFire != null;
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
                if (layer == null) { sessionDone = false; capped = false; started = false; closeAt = -1f; return; }
                bool roundActive = (bool)fStart.GetValue(layer);
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player re-enters, so a
                    // rising edge of the round-start signal means a fresh round is playable
                    if (roundActive && !prevRoundActive)
                    {
                        Gate.Rearm();
                        sessionDone = false; started = false; capped = false;
                        Log.Line("hunt: new round on the same UI, gate re-armed");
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
                    if (!MiniGameUtil.GroupActive(layer)) { sessionDone = false; capped = false; started = false; kills = 0; }
                    return;
                }

                if ((bool)fEnd.GetValue(layer) ||
                    (fEndBg != null && MiniGameUtil.PanelActive(layer, fEndBg)))
                {
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                // the bow choice is the player's decision (it picks the weapon and
                // his arrows); only?? in debug mode, otherwise wait for him
                if (!(bool)fStart.GetValue(layer))
                {
                    if (DebugAutoStart) { StartRound(layer); return; }
                    lastError = "waiting for the player to choose a bow";
                    return;
                }
                if (!started) { started = true; OnRoundStarted(layer); return; }
                lastError = "";

                int point = (int)fPoint.GetValue(layer);
                int used = fUseArrow != null ? (int)fUseArrow.GetValue(layer) : 0;
                int total = fArrow != null ? (int)fArrow.GetValue(layer) : 0;
                bool noArrows = total > 0 && used >= total;
                bool outOfTime = Time.time - roundStart > MaxRoundSeconds;

                if ((PointCap > 0 && point >= PointCap) || outOfTime || (noArrows && total > 0))
                {
                    // stop shooting only; never touch the round clock, the game ends it
                    if (!capped) { capped = true; Log.Line("hunt: stop shooting (point=" + point + ")"); }
                    return;
                }

                // the round keeps its own 90 s clock: if the cap is not reached the
                // game ends the round by itself; shot cadence uses game Time.time so
                // SpeedControl accelerates shooting in lockstep with the round clock
                if (Time.time < nextShot) return;
                Shoot(layer);
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                retryAt = Time.realtimeSinceStartup + 1f;
            }
        }

        // reproduce the game's own start sequence with the player's real bow/arrows
        static void StartRound(object layer)
        {
            if (mSetBowData != null) { try { mSetBowData.Invoke(layer, null); } catch { } }

            EquipBestBow(layer);

            object bow = fBowNode.GetValue(layer);
            if (bow == null) { lastError = "no bow equipped"; started = false; retryAt = Time.realtimeSinceStartup + 3f; return; }

            damage = (int)bBowAtk.GetValue(bow) + (int)(HuntSkill() * 0.1);

            if (mGameStart != null && bow != null)
            {
                try { mGameStart.Invoke(layer, null); }
                catch (Exception e) { lastError = "GameStart: " + Inner(e).GetType().Name; }
            }

            // if GameStart could not run (no bow sprites in this context), set the state
            // the same way it would
            if (!(bool)fStart.GetValue(layer))
            {
                fOverTime.SetValue(layer, Time.time + 90f);
                fStart.SetValue(layer, true);
                if (fProduce != null) fProduce.SetValue(layer, true);
                if (fLessTime != null) fLessTime.SetValue(layer, 0f);
            }

            arrowsAtStart = fArrow != null ? (int)fArrow.GetValue(layer) : 0;
            if (arrowsAtStart <= 0) { lastError = "no arrows (item 100051)"; started = false; retryAt = Time.realtimeSinceStartup + 3f; return; }

            roundStart = Time.time;
            nextShot = Time.time;
            capped = false;
            kills = 0;
            Log.Line("hunt: bow atk=" + bBowAtk.GetValue(bow) + " damage=" + damage +
                     " arrows=" + arrowsAtStart + " reload=" + bBowReload.GetValue(bow));
        }

        // the round was started by the player (he clicked a bow); read what the game set
        static void OnRoundStarted(object layer)
        {
            object bow = fBowNode.GetValue(layer);
            if (bow == null) { lastError = "no bow equipped"; started = false; return; }

            damage = (int)bBowAtk.GetValue(bow) + (int)(HuntSkill() * 0.1);
            arrowsAtStart = fArrow != null ? (int)fArrow.GetValue(layer) : 0;
            roundStart = Time.time;
            nextShot = Time.time;
            capped = false;
            kills = 0;
            lastError = "";
            Log.Line("hunt: player started, bow atk=" + bBowAtk.GetValue(bow) + " damage=" + damage +
                     " arrows=" + arrowsAtStart + " reload=" + bBowReload.GetValue(bow));
        }

        static Exception Inner(Exception e) { return e.InnerException ?? e; }

        // Bow ids the character owns: backpack items with m_iItemType == 5, minus the
        // arrow item 100051 (exactly the filter SetBowData applies).
        static List<int> OwnedBowIds()
        {
            List<int> ids = new List<int>();
            try
            {
                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                if (status == null || statusType == null || itemNodeType == null) return ids;
                FieldInfo bagField = statusType.GetField("m_BackpackList", F);
                IList bag = bagField != null ? bagField.GetValue(status) as IList : null;
                if (bag == null) return ids;
                for (int i = 0; i < bag.Count; i++)
                {
                    object node = bag[i];
                    if (node == null) continue;
                    FieldInfo f = node.GetType().GetField("_ItemDataNode", F);
                    object item = f != null ? f.GetValue(node) : null;
                    if (item == null) continue;
                    int id = (int)iNodeId.GetValue(item);
                    int itemType = (int)iNodeType.GetValue(item);
                    if (itemType != 5) continue;
                    if (id == 100051) continue;
                    if (!ids.Contains(id)) ids.Add(id);
                }
            }
            catch (Exception e) { Log.Line("hunt: bag scan " + Inner(e).GetType().Name); }
            return ids;
        }

        // pick the strongest bow the character owns and equip it the way
        // BtnBowOnClick does (m_BowDataNode + the two sprite names)
        static void EquipBestBow(object layer)
        {
            if (fBowNode.GetValue(layer) != null) return;

            List<int> owned = OwnedBowIds();
            if (owned.Count == 0) { Log.Line("hunt: no bow items in backpack"); return; }

            int bestId = -1, bestAtk = -1;
            for (int i = 0; i < owned.Count; i++)
            {
                object node = BowNode(owned[i]);
                if (node == null) continue;
                int atk = (int)bBowAtk.GetValue(node);
                if (atk > bestAtk) { bestAtk = atk; bestId = owned[i]; }
            }
            if (bestId < 0) { Log.Line("hunt: no usable bow (" + owned.Count + " owned)"); return; }

            object best = BowNode(bestId);
            fBowNode.SetValue(layer, best);
            FieldInfo standby = Field(type, "m_strBowStandbyName");
            FieldInfo ready = Field(type, "m_strBowReadyName");
            if (standby != null) standby.SetValue(layer, bestId.ToString() + "0");
            if (ready != null) ready.SetValue(layer, bestId.ToString() + "1");
            Log.Line("hunt: equipped bow " + bestId + " atk=" + bestAtk);
        }

        // legacy list-based bow pick (fallback for the SetBowData-rebuilt button list)
        static void EquipBestBowFromList(object layer)
        {
            IList bows = fItemBowList != null ? fItemBowList.GetValue(layer) as IList : null;
            IList buttons = fBtnBowList != null ? fBtnBowList.GetValue(layer) as IList : null;
            if (bows == null || bows.Count == 0) { EquipBestBow(layer); return; }

            int bestIndex = -1, bestAtk = -1;
            for (int i = 0; i < bows.Count; i++)
            {
                int itemId = BowItemId(bows[i]);
                if (itemId <= 0) continue;
                object node = BowNode(itemId);
                if (node == null) continue;
                int atk = (int)bBowAtk.GetValue(node);
                if (atk > bestAtk) { bestAtk = atk; bestIndex = i; }
            }
            if (bestIndex < 0) { Log.Line("hunt: no usable bow (scanned " + bows.Count + ")"); return; }

            if (buttons != null && mBtnBowOnClick != null)
            {
                for (int i = 0; i < buttons.Count; i++)
                {
                    GameObject go = Util.ControlGo(buttons[i]);
                    if (go == null) continue;
                    Type btnType = Util.Find("Heluo.Wulin.UI.BtnData");
                    Component btn = btnType != null ? go.GetComponent(btnType) : null;
                    if (btn == null) continue;
                    FieldInfo idField = btnType.GetField("m_iBtnID", F);
                    if (idField == null) continue;
                    if ((int)idField.GetValue(btn) != bestIndex) continue;
                    if (go.activeInHierarchy)
                    {
                        try { mBtnBowOnClick.Invoke(layer, new object[] { go }); } catch { }
                    }
                    break;
                }
            }
            if (fBowNode.GetValue(layer) == null)
            {
                // fall back to setting the node directly (no sprites/name side effects)
                int itemId = BowItemId(bows[bestIndex]);
                object node = BowNode(itemId);
                if (node != null) fBowNode.SetValue(layer, node);
            }
        }

        static int BowItemId(object backpackNode)
        {
            try
            {
                if (backpackNode == null) return -1;
                FieldInfo f = backpackNode.GetType().GetField("_ItemDataNode", F);
                object item = f != null ? f.GetValue(backpackNode) : null;
                return item != null && iNodeId != null ? (int)iNodeId.GetValue(item) : -1;
            }
            catch { return -1; }
        }

        static object BowNode(int itemId)
        {
            try
            {
                object mgr = Util.GetSingleton("Heluo.Wulin.BowDataManager");
                if (mgr == null) return null;
                MethodInfo m = Util.MethodByArity(bowMgrType, "GetBowDataNode", 1);
                return m != null ? m.Invoke(mgr, new object[] { itemId }) : null;
            }
            catch { return null; }
        }

        static int HuntSkill()
        {
            try
            {
                object status = Util.GetSingleton("Heluo.Wulin.PlayerStatus");
                if (status == null || statusType == null) return 0;
                MethodInfo m = Util.MethodByArity(statusType, "GetPropert", 2);
                if (m == null) return 0;
                object v = m.Invoke(status, new object[] { 3, 1 });
                return v is int ? (int)v : 0;
            }
            catch { return 0; }
        }

        // one arrow: spend it through the game, then apply the game's damage formula
        static void Shoot(object layer)
        {
            UnityEngine.Object[] all;
            try { all = UnityEngine.Object.FindObjectsOfType(animalType); }
            catch { return; }

            // prefer the animal that needs the fewest arrows, and only shoot one that
            // has already risen about half way
            object target = null;
            int bestShots = int.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                object animal = all[i];
                if (animal == null) continue;
                if (aDead != null && (bool)aDead.GetValue(animal)) continue;
                if (aDataNode.GetValue(animal) == null) continue;

                if (aSpawnTime != null)
                {
                    float born = (float)aSpawnTime.GetValue(animal);
                    if (Time.time - born < AimDelay) continue;
                }

                int curHp = (int)aHp.GetValue(animal);
                int shots = damage > 0 ? (curHp + damage - 1) / damage : int.MaxValue;
                if (shots < bestShots) { bestShots = shots; target = animal; }
            }
            if (target == null) return;

            try { mFire.Invoke(layer, null); }
            catch (Exception e) { lastError = "Fire: " + Inner(e).GetType().Name; }

            object bow = fBowNode.GetValue(layer);
            float reload = bow != null && bBowReload != null ? (float)bBowReload.GetValue(bow) : 0.5f;
            nextShot = Time.time + Math.Max(MinShotInterval, reload);

            int hp = (int)aHp.GetValue(target) - damage;
            aHp.SetValue(target, hp);
            if (hp > 0) return;

            // the game's kill path
            object data = aDataNode.GetValue(target);
            try { aSetRewardItem.Invoke(target, null); } catch { }
            int itemId = (int)aItemId.GetValue(target);
            if (itemId > 0 && mSetReward != null)
            {
                mSetReward.Invoke(layer, new object[] { itemId, (int)dAnimalId.GetValue(data), (int)dPoint.GetValue(data) });
                kills++;
            }
            if (aDead != null) aDead.SetValue(target, true);
            if (aPlayHit != null) { try { aPlayHit.Invoke(target, null); } catch { } }
            if (aAnimalLeave != null) { try { aAnimalLeave.Invoke(target, null); } catch { } }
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

























