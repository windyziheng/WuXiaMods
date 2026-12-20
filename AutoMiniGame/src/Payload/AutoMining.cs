// AutoMining.cs - automatic perfect play for the mining mini-game (挖矿).
//
// Reverse engineered from the game's own IL:
//   PlayGophersIcon():  picks m_iAnswerIndex (ore) and m_iAnswer (button id),
//                       shows the ore sprite on the icon whose BtnData.m_iBtnID
//                       equals m_iAnswer, then waits for a press.
//   GophersIconOnPress(go, true):
//                       scoring; if go's BtnData.m_iBtnID == m_iAnswer the press
//                       counts (m_iGet/m_iAllGet grow, ore is added), otherwise
//                       the streak resets and 2 seconds are deducted.
//   Update():           m_bStart runs the clock; when it expires m_bStart = 0.
//   SetNext():          called from the hit animation; when m_bStart is false it
//                       calls SetEnd(), which is where rewards are granted
//                       (PlayerStatus.AddItem per ore + stat exp).
//
// So pressing the icon whose BtnData.m_iBtnID == m_iAnswer plays perfectly; one
// extra press after the clock expires is what actually ends the game and awards
// the loot.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AutoMining
    {
        public static bool Enabled;
        public static bool AutoClose = true;
        static bool prevRoundActive;
        static readonly CloseGate Gate = new CloseGate();

        const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        static Type type;
        static FieldInfo fStart, fWaitNext, fCheck, fAnswer, fEnd, fIcons, fHammerIcons, fBtnStart, fBtnClose, fGet, fAllGet, fOverTime, fEndBg, fHit;
        static Type tweenType, tweenPosType;
        static FieldInfo fTweenAmount, fTweenDuration, fTweenDelay, fTweenStyle, fTweenOnFinished, fTweenCallWhenFinished;
        static FieldInfo fBtnId;
        static MethodInfo mPress, mStart, mClose, mOnHitAniFinish;
        static Type btnDataType;

        static bool ready;
        public static int MaxHits = 20;   // 命中多少次后停手，让游戏自身计时走完
        static int presses, misses;
        static int hitsThisRound;
        static bool roundPending;
        static float riseSince;
        static float closeAt = -1f;
        static string lastError = "";

        static GameObject lastHitIcon;
        static float checkSinceReal = -1f;
        static bool wasCheck;
        static int lastPressFrame = -1;
        static int lastObservedGet;
        static int roundMaxStreak, roundStreakBreaks, roundDeadlockRepairs, totalDeadlockRepairs;
        static bool summaryLogged;

        public static string Status()
        {
            return "auto mining: enabled=" + Enabled + " presses=" + presses + " misses=" + misses +
                   " repairs=" + totalDeadlockRepairs + " ready=" + ready +
                   (lastError.Length > 0 ? " lastError=" + lastError : "");
        }

        static void Init()
        {
            ready = false;
            type = FindType("Heluo.Wulin.UI.UIMining");
            if (type == null) { lastError = "UIMining type not found"; return; }

            fStart = Field(type, "m_bStart");
            fWaitNext = Field(type, "m_bWaitNext");
            fCheck = Field(type, "m_bCheck");
            fAnswer = Field(type, "m_iAnswer");
            fEnd = Field(type, "m_bEnd");
            fIcons = Field(type, "m_GophersIconList");
            fHammerIcons = Field(type, "m_HammerIconList");
            fBtnStart = Field(type, "m_BtnStart");
            fBtnClose = Field(type, "m_BtnClose");
            fGet = Field(type, "m_iGet");
            fAllGet = Field(type, "m_iAllGet");
            fOverTime = Field(type, "m_fOverTime");
            fEndBg = Field(type, "m_EndBackground");
            fHit = Field(type, "m_bHit");

            mPress = Method(type, "GophersIconOnPress", 2);
            mStart = Method(type, "BtnStartOnClick", 1);
            mClose = Method(type, "BtnCloseOnClick", 1);
            mOnHitAniFinish = Method(type, "OnHitAniFinish", 0);

            tweenType = FindType("UITweener");
            tweenPosType = FindType("TweenPosition");
            if (tweenType != null)
            {
                // NGUI keeps the animation progress in mFactor (exposed as tweenFactor);
                // there is no "amount" member on UITweener
                fTweenAmount = Field(tweenType, "mFactor");
                fTweenDuration = Field(tweenType, "duration");
                fTweenDelay = Field(tweenType, "delay");
                fTweenStyle = Field(tweenType, "style");
                fTweenOnFinished = Field(tweenType, "onFinished");
                fTweenCallWhenFinished = Field(tweenType, "callWhenFinished");
            }
            btnDataType = FindType("Heluo.Wulin.UI.BtnData");
            if (btnDataType != null) fBtnId = Field(btnDataType, "m_iBtnID");

            ready = fStart != null && fWaitNext != null && fCheck != null && fAnswer != null &&
                    fIcons != null && mPress != null && mStart != null;
            if (!ready) lastError = "reflection incomplete";
        }

        static Type FindType(string name)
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
                {
                    if (m.Name == name && m.GetParameters().Length == args) return m;
                }
            }
            return null;
        }

        static object Layer()
        {
            // UIManager.Singleton is a Dictionary<Type, UILayer>
            Type um = FindType("Heluo.Wulin.UIManager");
            if (um == null) return null;
            object mgr = null;
            PropertyInfo p = um.GetProperty("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (p != null) { try { mgr = p.GetValue(null, null); } catch { } }
            if (mgr == null)
            {
                FieldInfo f = um.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (f != null) { try { mgr = f.GetValue(null); } catch { } }
            }
            IDictionary d = mgr as IDictionary;
            if (d == null || type == null) return null;
            return d.Contains(type) ? d[type] : null;
        }

        public static void Tick()
        {
            TickCore();
        }

        public static void LateTick()
        {
            TickCore();
        }

        static void ResetRoundStats()
        {
            roundPending = false;
            lastHitIcon = null;
            wasCheck = false;
            checkSinceReal = -1f;
            lastObservedGet = 0;
            roundMaxStreak = 0;
            roundStreakBreaks = 0;
            roundDeadlockRepairs = 0;
            summaryLogged = false;
        }

        static void TickCore()
        {
            if (!Enabled) return;
            if (!ready && type == null) Init();
            if (!ready) return;

            object layer;
            try { layer = Layer(); }
            catch (Exception e) { lastError = "layer: " + e.GetType().Name; return; }
            if (layer == null)
            {
                closeAt = -1f;
                prevRoundActive = false;
                ResetRoundStats();
                Gate.Reset();
                return;
            }
            // the open board (m_Group active) is the reliable "player entered" signal;
            // m_bStart alone misses develop mode (start button hidden) and re-entry.
            bool roundActive = MiniGameUtil.GroupActive(layer);
            if (Gate.IsDone(layer))
            {
                // the game reuses the same UI object when the player re-enters, so a
                // rising edge of the board-open signal means a fresh round is playable
                if (roundActive && !prevRoundActive)
                {
                    ResetRoundStats();
                    Gate.Rearm();
                    Log.Line("mining: new round on the same UI, gate re-armed");
                }
                else
                {
                    prevRoundActive = roundActive;
                    return;
                }
            }
            prevRoundActive = roundActive;

            try
            {
                bool ended = (bool)fEnd.GetValue(layer) || EndPanelVisible(layer);
                bool started = (bool)fStart.GetValue(layer);
                int allGet = fAllGet != null ? (int)fAllGet.GetValue(layer) : 0;
                int curGet = fGet != null ? (int)fGet.GetValue(layer) : 0;

                if (started || allGet > 0 || ended)
                {
                    if (curGet > roundMaxStreak) roundMaxStreak = curGet;
                    if (lastObservedGet > 0 && curGet == 0) roundStreakBreaks++;
                    lastObservedGet = curGet;
                }

                // settled when the game's own end flag is set (or the result panel shows up)
                if (ended)
                {
                    if (!summaryLogged)
                    {
                        summaryLogged = true;
                        Log.Line("mining: round summary hits=" + allGet +
                                 " maxStreak=" + roundMaxStreak +
                                 " streakBreaks=" + roundStreakBreaks +
                                 " repairs=" + roundDeadlockRepairs +
                                 " scale=" + SpeedControl.LastMiningScale.ToString("F2") + "x");
                    }
                    roundPending = false;
                    wasCheck = false;
                    checkSinceReal = -1f;
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                if (!started) hitsThisRound = 0;
                bool waitNext = (bool)fWaitNext.GetValue(layer);
                bool check = (bool)fCheck.GetValue(layer);
                float overTime = fOverTime != null ? (float)fOverTime.GetValue(layer) : 0f;

                // press the start button when the explanation panel is up; develop mode hides
                // it but opens the board, so start the round directly in that case.
                if (!started)
                {
                    object go = ControlGo(fBtnStart, layer);
                    if (go != null && ((GameObject)go).activeInHierarchy)
                    {
                        ResetRoundStats();
                        mStart.Invoke(layer, new object[] { go });
                        return;
                    }
                    if (MiniGameUtil.GroupActive(layer))
                    {
                        // only start a genuinely fresh round. If ore was already collected
                        // (m_iAllGet>0) or m_fOverTime>0 (0-hit timeout waiting for SetNext->SetEnd),
                        // do not restart an expiring round. ReSetData zeroes both on close.
                        if (allGet == 0 && overTime <= 0.001f)
                        {
                            ResetRoundStats();
                            mStart.Invoke(layer, new object[] { null });
                            return;
                        }
                    }
                }

                // 打击动画结束回调兜底看门狗：若锤子/打击动画已停而洞穴上升 tween 被 GophersIconOnPress 循环覆写关闭，立即修复
                if (waitNext && check && (started || allGet > 0 || overTime > 0.001f))
                {
                    if (!wasCheck) { wasCheck = true; checkSinceReal = Time.realtimeSinceStartup; }
                    if ((AllHitTweensDone(layer, lastHitIcon) && AnyRiseTweenDisabled(layer)) ||
                        (Time.realtimeSinceStartup - checkSinceReal > 1.5f && AnyRiseTweenDisabled(layer)))
                    {
                        RepairRiseTweens(layer);
                        checkSinceReal = Time.realtimeSinceStartup;
                    }
                }
                else
                {
                    wasCheck = false;
                    checkSinceReal = -1f;
                }

                // a round is waiting for input
                if ((waitNext || !started) && !check)
                {
                    if (lastPressFrame == Time.frameCount) return;
                    if (!roundPending) { roundPending = true; riseSince = Time.time; }

                    int answer = (int)fAnswer.GetValue(layer);
                    if (answer < 0) return;
                    GameObject icon = FindIcon(layer, answer);
                    if (icon == null) return;

                    // the mole rises with a UITweener; under speedup click immediately once
                    // m_iAnswer is spawned to avoid multi-frame overshoot breaking streak
                    if (!Risen(icon) && Time.time - riseSince < 1.2f) return;
                    if (presses < 10) Log.Line("mining: hit at factor=" + TweenFactor(icon).ToString("F2") +
                                               " t=" + (Time.time - riseSince).ToString("F2") + "s");

                    roundPending = false;
                    lastHitIcon = icon;
                    lastPressFrame = Time.frameCount;
                    mPress.Invoke(layer, new object[] { icon, true });
                    presses++;
                    hitsThisRound++;

                    // GophersIconOnPress 在同帧高倍速下可能同步回调 OnHitAniFinish 后又被后续循环禁用上升 tween
                    if ((bool)fCheck.GetValue(layer) && (bool)fWaitNext.GetValue(layer) &&
                        AllHitTweensDone(layer, icon) && AnyRiseTweenDisabled(layer))
                    {
                        RepairRiseTweens(layer);
                    }
                }
                else
                {
                    roundPending = false;
                }
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                lastError = inner.GetType().Name + ": " + inner.Message;
                Enabled = false;
            }
        }

        static object ControlGo(FieldInfo f, object layer)
        {
            if (f == null) return null;
            object control = f.GetValue(layer);
            if (control == null) return null;
            PropertyInfo p = control.GetType().GetProperty("GameObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return p.GetValue(control, null);
            MethodInfo m = control.GetType().GetMethod("get_GameObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return m != null ? m.Invoke(control, null) : null;
        }

        // the icon whose BtnData.m_iBtnID equals the answer id
        // true once the mole's rise tween has finished (or when no tween is found)
        static bool EndPanelVisible(object layer)
        {
            if (fEndBg != null) return MiniGameUtil.PanelActive(layer, fEndBg);
            return fEnd != null && (bool)fEnd.GetValue(layer);
        }

        static Component FindRiseTween(GameObject icon)
        {
            if (icon == null || tweenType == null) return null;
            Component[] tws = icon.GetComponents(tweenType);
            if (tws == null || tws.Length == 0) return null;
            if (tws.Length == 1) return tws[0];
            Component bestPos = null;
            Component bestDur = tws[0];
            float maxDur = -1f;
            for (int i = 0; i < tws.Length; i++)
            {
                Component tw = tws[i];
                if (tw == null) continue;
                if (bestPos == null && tweenPosType != null && tweenPosType.IsInstanceOfType(tw))
                    bestPos = tw;
                float d = TweenDuration(tw);
                if (d > maxDur) { maxDur = d; bestDur = tw; }
            }
            return bestPos ?? bestDur;
        }

        static float TweenDuration(Component tw)
        {
            if (tw == null || fTweenDuration == null) return 0f;
            object v = fTweenDuration.GetValue(tw);
            return v is float ? (float)v : 0f;
        }

        static bool AllHitTweensDone(object layer, GameObject hitIcon)
        {
            if (tweenType == null) return false;
            if (fHammerIcons != null)
            {
                IList hammers = fHammerIcons.GetValue(layer) as IList;
                if (hammers != null)
                {
                    for (int i = 0; i < hammers.Count; i++)
                    {
                        GameObject go = ControlGo(hammers[i]) as GameObject;
                        if (go == null || !go.activeInHierarchy) continue;
                        Component[] tws = go.GetComponents(tweenType);
                        for (int j = 0; j < tws.Length; j++)
                        {
                            Behaviour b = tws[j] as Behaviour;
                            if (b != null && b.enabled) return false;
                        }
                    }
                }
            }
            if (hitIcon != null && hitIcon.activeInHierarchy)
            {
                Component rise = FindRiseTween(hitIcon);
                Component[] tws = hitIcon.GetComponents(tweenType);
                for (int j = 0; j < tws.Length; j++)
                {
                    if (ReferenceEquals(tws[j], rise)) continue;
                    Behaviour b = tws[j] as Behaviour;
                    if (b != null && b.enabled) return false;
                }
            }
            return true;
        }

        static bool AnyRiseTweenDisabled(object layer)
        {
            if (fIcons == null || tweenType == null) return false;
            IList icons = fIcons.GetValue(layer) as IList;
            if (icons == null) return false;
            for (int i = 0; i < icons.Count; i++)
            {
                GameObject go = ControlGo(icons[i]) as GameObject;
                if (go == null) continue;
                Behaviour b = FindRiseTween(go) as Behaviour;
                if (b != null && !b.enabled) return true;
            }
            return false;
        }

        static void RepairRiseTweens(object layer)
        {
            if (mOnHitAniFinish != null)
            {
                try { mOnHitAniFinish.Invoke(layer, null); } catch { }
            }
            if (fIcons != null && tweenType != null)
            {
                IList icons = fIcons.GetValue(layer) as IList;
                if (icons != null)
                {
                    for (int i = 0; i < icons.Count; i++)
                    {
                        GameObject go = ControlGo(icons[i]) as GameObject;
                        if (go == null) continue;
                        Behaviour b = FindRiseTween(go) as Behaviour;
                        if (b != null && !b.enabled) b.enabled = true;
                    }
                }
            }
            roundDeadlockRepairs++;
            totalDeadlockRepairs++;
            Log.Line("mining: deadlock repaired (OnHitAniFinish re-run, roundRepairs=" + roundDeadlockRepairs + ")");
        }

        public static string Diagnose()
        {
            if (!ready && type == null) Init();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Status());
            sb.AppendLine("speedActive=" + SpeedControl.IsActive +
                          " scale=" + SpeedControl.CurrentScale.ToString("F2") + "x" +
                          " timeScale=" + Time.timeScale.ToString("F2") +
                          " deltaTime=" + Time.deltaTime.ToString("F4") +
                          " maxDt=" + Time.maximumDeltaTime.ToString("F4"));
            object layer = null;
            try { layer = Layer(); } catch { }
            if (layer == null)
            {
                sb.AppendLine("UIMining layer = null");
                return sb.ToString();
            }
            sb.AppendLine("round: group=" + MiniGameUtil.GroupActive(layer) +
                          " m_bStart=" + (fStart != null ? fStart.GetValue(layer) : "?") +
                          " m_bWaitNext=" + (fWaitNext != null ? fWaitNext.GetValue(layer) : "?") +
                          " m_bCheck=" + (fCheck != null ? fCheck.GetValue(layer) : "?") +
                          " m_bHit=" + (fHit != null ? fHit.GetValue(layer) : "?") +
                          " m_bEnd=" + (fEnd != null ? fEnd.GetValue(layer) : "?") +
                          " m_iGet=" + (fGet != null ? fGet.GetValue(layer) : "?") +
                          " m_iAllGet=" + (fAllGet != null ? fAllGet.GetValue(layer) : "?") +
                          " m_iAnswer=" + (fAnswer != null ? fAnswer.GetValue(layer) : "?") +
                          " m_fOverTime=" + (fOverTime != null ? ((float)fOverTime.GetValue(layer)).ToString("F2") : "?"));
            AppendFirstTweens(sb, "GophersIcon[0]", fIcons != null ? fIcons.GetValue(layer) as IList : null);
            AppendFirstTweens(sb, "HammerIcon[0]", fHammerIcons != null ? fHammerIcons.GetValue(layer) as IList : null);
            return sb.ToString();
        }

        static void AppendFirstTweens(StringBuilder sb, string label, IList list)
        {
            if (list == null || list.Count == 0 || tweenType == null)
            {
                sb.AppendLine(label + ": none");
                return;
            }
            GameObject go = ControlGo(list[0]) as GameObject;
            if (go == null) { sb.AppendLine(label + ": go=null"); return; }
            Component[] tws = go.GetComponents(tweenType);
            sb.AppendLine(label + " tweens=" + tws.Length + " active=" + go.activeInHierarchy);
            for (int i = 0; i < tws.Length; i++)
            {
                Component tw = tws[i];
                if (tw == null) continue;
                Behaviour b = tw as Behaviour;
                float dur = TweenDuration(tw);
                float del = fTweenDelay != null && fTweenDelay.GetValue(tw) is float ? (float)fTweenDelay.GetValue(tw) : 0f;
                object st = fTweenStyle != null ? fTweenStyle.GetValue(tw) : "?";
                float fac = fTweenAmount != null && fTweenAmount.GetValue(tw) is float ? (float)fTweenAmount.GetValue(tw) : -1f;
                IList onFin = fTweenOnFinished != null ? fTweenOnFinished.GetValue(tw) as IList : null;
                string cwf = fTweenCallWhenFinished != null ? (fTweenCallWhenFinished.GetValue(tw) as string ?? "") : "";
                sb.AppendLine("  [" + i + "] " + tw.GetType().Name +
                              " dur=" + dur.ToString("F3") +
                              " delay=" + del.ToString("F3") +
                              " style=" + st +
                              " en=" + (b != null ? b.enabled.ToString() : "?") +
                              " mFactor=" + fac.ToString("F3") +
                              " onFin=" + (onFin != null ? onFin.Count : 0) +
                              (cwf.Length > 0 ? " callWhenFinished=" + cwf : ""));
            }
        }

        static bool Risen(GameObject icon)
        {
            if (icon == null || tweenType == null || fTweenAmount == null) return true;
            if (SpeedControl.IsActive) return true;
            Component tw = FindRiseTween(icon);
            if (tw == null) return true;
            object v = fTweenAmount.GetValue(tw);
            if (!(v is float)) return true;
            return (float)v >= 0.48f;
        }

        static float TweenFactor(GameObject icon)
        {
            if (icon == null || tweenType == null || fTweenAmount == null) return -1f;
            Component tw = FindRiseTween(icon);
            if (tw == null) return -1f;
            object v = fTweenAmount.GetValue(tw);
            return v is float ? (float)v : -1f;
        }

        static GameObject FindIcon(object layer, int answer)
        {
            IList icons = fIcons.GetValue(layer) as IList;
            if (icons == null) return null;
            for (int i = 0; i < icons.Count; i++)
            {
                object control = icons[i];
                if (control == null) continue;
                GameObject go = ControlGo(control) as GameObject;
                if (go == null) continue;
                Component btn = btnDataType != null ? go.GetComponent(btnDataType) : null;
                if (btn == null || fBtnId == null) continue;
                if ((int)fBtnId.GetValue(btn) == answer) return go;
            }
            return null;
        }

        static object ControlGo(object control)
        {
            if (control == null) return null;
            PropertyInfo p = control.GetType().GetProperty("GameObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return p.GetValue(control, null);
            MethodInfo m = control.GetType().GetMethod("get_GameObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return m != null ? m.Invoke(control, null) : null;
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
























