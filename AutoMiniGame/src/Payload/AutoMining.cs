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
        static FieldInfo fStart, fWaitNext, fCheck, fAnswer, fEnd, fIcons, fBtnStart, fBtnClose, fGet, fAllGet, fOverTime, fEndBg;
        static Type tweenType;
        static FieldInfo fTweenAmount, fTweenDuration;
        static FieldInfo fBtnId;
        static MethodInfo mPress, mStart, mClose;
        static Type btnDataType;

        static bool ready;
        public static int MaxHits = 20;   // 命中多少次后停手，让游戏自身计时走完
        static int presses, misses;
        static int hitsThisRound;
        static bool roundPending;
        static float riseSince;
        static float closeAt = -1f;
        static string lastError = "";

        public static string Status()
        {
            return "auto mining: enabled=" + Enabled + " presses=" + presses + " misses=" + misses +
                   " ready=" + ready + (lastError.Length > 0 ? " lastError=" + lastError : "");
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
            fBtnStart = Field(type, "m_BtnStart");
            fBtnClose = Field(type, "m_BtnClose");
            fGet = Field(type, "m_iGet");
            fAllGet = Field(type, "m_iAllGet");
            fOverTime = Field(type, "m_fOverTime");
            fEndBg = Field(type, "m_EndBackground");

            mPress = Method(type, "GophersIconOnPress", 2);
            mStart = Method(type, "BtnStartOnClick", 1);
            mClose = Method(type, "BtnCloseOnClick", 1);

            tweenType = FindType("UITweener");
            if (tweenType != null)
            {
                // NGUI keeps the animation progress in mFactor (exposed as tweenFactor);
                // there is no "amount" member on UITweener
                fTweenAmount = Field(tweenType, "mFactor");
                fTweenDuration = Field(tweenType, "duration");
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
            if (!Enabled) return;
            if (!ready && type == null) Init();
            if (!ready) return;

            object layer;
            try { layer = Layer(); }
            catch (Exception e) { lastError = "layer: " + e.GetType().Name; return; }
            if (layer == null) { closeAt = -1f; Gate.Reset(); return; }
                // the open board (m_Group active) is the reliable "player entered" signal;
                // m_bStart alone misses develop mode (start button hidden) and re-entry.
                bool roundActive = MiniGameUtil.GroupActive(layer);
                if (Gate.IsDone(layer))
                {
                    // the game reuses the same UI object when the player re-enters, so a
                    // rising edge of the board-open signal means a fresh round is playable
                    if (roundActive && !prevRoundActive)
                    {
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
                // settled when the game's own end flag is set (or the result panel shows up)
                if ((bool)fEnd.GetValue(layer) || EndPanelVisible(layer))
                {
                    CloseIfDue(layer);
                    return;
                }
                Gate.Cancel();

                bool started = (bool)fStart.GetValue(layer);
                if (!started) hitsThisRound = 0;
                bool waitNext = (bool)fWaitNext.GetValue(layer);
                bool check = (bool)fCheck.GetValue(layer);

                // press the start button when the explanation panel is up; develop mode hides
                // it but opens the board, so start the round directly in that case.
                if (!started)
                {
                    object go = ControlGo(fBtnStart, layer);
                    if (go != null && ((GameObject)go).activeInHierarchy)
                    {
                        mStart.Invoke(layer, new object[] { go });
                        return;
                    }
                    if (MiniGameUtil.GroupActive(layer))
                    {
                        // only start a genuinely fresh round. If ore was already collected
                        // (m_iAllGet>0) the clock just expired (m_bStart dropped) and the game
                        // is about to show the result via SetNext->SetEnd; restarting here would
                        // loop forever. ReSetData zeroes m_iAllGet on close, so a real re-entry
                        // is fresh again.
                        int allGet = fAllGet != null ? (int)fAllGet.GetValue(layer) : 0;
                        if (allGet == 0) mStart.Invoke(layer, new object[] { null });
                        return;
                    }
                }

                // a round is waiting for input
                if ((waitNext || !started) && !check)
                {
                    if (!roundPending) { roundPending = true; riseSince = Time.time; }

                    int answer = (int)fAnswer.GetValue(layer);
                    if (answer < 0) return;
                    GameObject icon = FindIcon(layer, answer);
                    if (icon == null) return;

                    // the mole rises with a UITweener; hit it once the tween reaches
                    // the top (mFactor >= 0.48), with a game-time timeout so a missing
                    // tween never stalls the round even under timeScale speedup
                    if (!Risen(icon) && Time.time - riseSince < 1.2f) return;
                    if (presses < 10) Log.Line("mining: hit at factor=" + TweenFactor(icon).ToString("F2") +
                                               " t=" + (Time.time - riseSince).ToString("F2") + "s");

                    roundPending = false;
                    mPress.Invoke(layer, new object[] { icon, true });
                    presses++;
                    hitsThisRound++;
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

        static bool Risen(GameObject icon)
        {
            if (icon == null || tweenType == null || fTweenAmount == null) return true;
            Component tw = icon.GetComponent(tweenType);
            if (tw == null) return true;
            object v = fTweenAmount.GetValue(tw);
            if (!(v is float)) return true;
            float factor = (float)v;
            if (factor >= 0.48f) return true;
            // 加速模式下按当前帧步长提前保护，避免低帧率时一帧跨过 [0.48, 1.0) 缩回断连击
            if (SpeedControl.IsActive && fTweenDuration != null)
            {
                object dv = fTweenDuration.GetValue(tw);
                if (dv is float && (float)dv > 0.01f)
                {
                    float step = Time.deltaTime / (float)dv;
                    float safeThreshold = 0.85f - step * 1.5f;
                    if (safeThreshold < 0.15f) safeThreshold = 0.15f;
                    if (factor >= safeThreshold) return true;
                }
            }
            return false;
        }

        static float TweenFactor(GameObject icon)
        {
            if (icon == null || tweenType == null || fTweenAmount == null) return -1f;
            Component tw = icon.GetComponent(tweenType);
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
























