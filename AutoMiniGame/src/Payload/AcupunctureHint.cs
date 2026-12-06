// AcupunctureHint.cs - VISUAL-ONLY hint for the develop-mode acupuncture (针灸) game.
//
// Recolors the CORRECT acupoint's indicator marker green so the player can see which
// point to press. It NEVER clicks, NEVER changes timers, NEVER plays for the player:
// the player still presses the point themselves (player-decision boundary preserved).
//
// Reverse-engineered from Heluo.Wulin.UI.UIDevelop IL (see docs/minigames.md §9):
//   * acupuncture is a SUB-GAME of UIDevelop (not a standalone UI layer). The board
//     shows when the current TalkNode.m_strImage == "Game2": SetText() activates
//     m_GameAcupuncture and sets m_bInGame = true. ("Game1" is the painting game.)
//   * m_ButtonAcupunctureList : List<Control>; each Control.GameObject carries a
//     BtnData (m_iBtnID) plus the marker widget (UISprite / UITexture). The buttons
//     have NO children, so the marker is a widget on the button GameObject itself.
//   * ButtonAcupunctureOnClick(go): the press is CORRECT iff
//        go.GetComponent<BtnData>().m_iBtnID ==
//        m_TalkTypeNode.m_TalkNodeList[m_iTalkIndex].m_iNpcNameID
//     (correct -> success quest branch; wrong -> failure talk branch).
//
// Strategy (mirrors AnswerHighlight.Highlight): every frame, force the correct
// marker green and restore any marker we previously painted that is no longer the
// answer. Only write when the color actually differs, to avoid churn. Non-answer
// markers are left to the game's own styling (hover etc.).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace Payload
{
    public static class AcupunctureHint
    {
        public static bool Enabled;
        public static string ColorHex = "00FF00";   // green highlight (RRGGBB)
        public static bool Verbose = true;

        static Type tDevelop, tTalkTypeNode, tTalkNode, tBtnData, tControl, tUISprite, tUITexture;
        static FieldInfo fGameAcup, fBtnList, fTalkTypeNode, fTalkIndex, fInGame,
                         fTalkNodeList, fNpcNameID, fBtnId, fSprite, fTexture;
        static bool inited, initFailed;

        public static int Painted;                  // total green assertions (status)
        public static string LastState = "idle";

        // markers we have painted green -> their original (pre-paint) color
        static readonly Dictionary<object, Color> painted = new Dictionary<object, Color>();

        static Color HintColor { get { return ParseHex(ColorHex); } }

        public static string Status()
        {
            return "acupuncture hint: enabled=" + Enabled + " color=#" + ColorHex +
                   " state=" + LastState + " paintedTotal=" + Painted;
        }

        public static void Tick()
        {
            if (!Enabled) { LastState = "disabled"; return; }
            try { Apply(); }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                if (Verbose) Log.Line("acupuncture hint " + inner.GetType().Name + ": " + inner.Message);
            }
        }

        static void EnsureInit()
        {
            if (inited || initFailed) return;
            tDevelop     = Util.Find("Heluo.Wulin.UI.UIDevelop");
            tTalkTypeNode = Util.Find("Heluo.Wulin.TalkTypeNode");
            tTalkNode    = Util.Find("Heluo.Wulin.TalkNode");
            tBtnData     = Util.Find("Heluo.Wulin.UI.BtnData");
            tControl     = Util.Find("Heluo.Wulin.Control");
            tUISprite    = Util.Find("UISprite");
            tUITexture   = Util.Find("UITexture");
            if (tDevelop == null || tTalkTypeNode == null || tTalkNode == null ||
                tBtnData == null || tControl == null)
            { initFailed = true; Log.Line("acupuncture hint init: type missing"); return; }

            fGameAcup     = Util.FindField(tDevelop, "m_GameAcupuncture");
            fBtnList      = Util.FindField(tDevelop, "m_ButtonAcupunctureList");
            fTalkTypeNode = Util.FindField(tDevelop, "m_TalkTypeNode");
            fTalkIndex    = Util.FindField(tDevelop, "m_iTalkIndex");
            fInGame       = Util.FindField(tDevelop, "m_bInGame");
            fTalkNodeList = Util.FindField(tTalkTypeNode, "m_TalkNodeList");
            fNpcNameID    = Util.FindField(tTalkNode, "m_iNpcNameID");
            fBtnId        = Util.FindField(tBtnData, "m_iBtnID");
            fSprite       = Util.FindField(tControl, "sprite");
            fTexture      = Util.FindField(tControl, "texture");

            if (fGameAcup == null || fBtnList == null || fTalkTypeNode == null ||
                fTalkIndex == null || fTalkNodeList == null || fNpcNameID == null || fBtnId == null)
            { initFailed = true; Log.Line("acupuncture hint init: member missing"); return; }
            inited = true;
            Log.Line("acupuncture hint init ok (green=#" + ColorHex + ")");
        }

        static void Apply()
        {
            EnsureInit();
            if (!inited) return;

            object layer = Util.GetLayer(tDevelop);
            if (layer == null) { painted.Clear(); LastState = "no UIDevelop"; return; }

            // only while the acupuncture board is actually showing
            GameObject panel = Util.ControlGo(fGameAcup.GetValue(layer));
            if (panel == null || !panel.activeInHierarchy) { RevertAll(); LastState = "board hidden"; return; }
            if (fInGame != null && !(bool)fInGame.GetValue(layer)) { RevertAll(); LastState = "not in game"; return; }

            // the correct acupoint id = current TalkNode.m_iNpcNameID
            object talkType = fTalkTypeNode.GetValue(layer);
            if (talkType == null) { RevertAll(); LastState = "no talk type"; return; }
            IList talkNodes = fTalkNodeList.GetValue(talkType) as IList;
            int idx = (int)fTalkIndex.GetValue(layer);
            if (talkNodes == null || idx < 0 || idx >= talkNodes.Count) { RevertAll(); LastState = "talk index oob"; return; }
            object talkNode = talkNodes[idx];
            if (talkNode == null) { RevertAll(); LastState = "null talk node"; return; }
            int correctId = (int)fNpcNameID.GetValue(talkNode);

            IList btns = fBtnList.GetValue(layer) as IList;
            if (btns == null || btns.Count == 0) { RevertAll(); LastState = "no buttons"; return; }

            // find the marker widget of the correct button
            object correctMarker = null;
            int matched = 0;
            foreach (object ctrl in btns)
            {
                if (ctrl == null) continue;
                GameObject bgo = Util.ControlGo(ctrl);
                if (bgo == null || !bgo.activeInHierarchy) continue;
                Component bd = bgo.GetComponent(tBtnData);
                if (bd == null) continue;
                int id = (int)fBtnId.GetValue(bd);
                if (id != correctId) continue;
                matched++;
                correctMarker = MarkerWidget(ctrl, bgo);
                break;
            }

            Color green = HintColor;
            int reverted = 0, paintedNow = 0;

            // restore any marker we painted before that is no longer the answer
            List<object> drop = new List<object>();
            foreach (KeyValuePair<object, Color> kv in painted)
            {
                if (ReferenceEquals(kv.Key, correctMarker)) continue;
                if (Alive(kv.Key)) { Ngui.SetColor(kv.Key, kv.Value); reverted++; }
                drop.Add(kv.Key);
            }
            foreach (object k in drop) painted.Remove(k);

            // force the correct marker green (re-assert; only write on change)
            if (correctMarker != null)
            {
                Color cur = GetColor(correctMarker);
                if (cur != green)
                {
                    if (!painted.ContainsKey(correctMarker)) painted[correctMarker] = cur;
                    Ngui.SetColor(correctMarker, green);
                    Painted++; paintedNow++;
                }
            }

            string markerInfo = " marker=none";
            if (correctMarker != null)
            {
                Color orig;
                string origStr = painted.TryGetValue(correctMarker, out orig) ? orig.ToString() : "?";
                markerInfo = " marker=" + correctMarker.GetType().Name + " orig=" + origStr;
            }
            LastState = "correctId=" + correctId + " matched=" + matched +
                        " painted=" + paintedNow + " reverted=" + reverted + markerInfo;
        }

        // the indicator marker is the UISprite (preferred) or UITexture on the button.
        static object MarkerWidget(object ctrl, GameObject bgo)
        {
            object w = fSprite != null ? fSprite.GetValue(ctrl) : null;
            if (w == null && fTexture != null) w = fTexture.GetValue(ctrl);
            if (w == null && tUISprite != null) { Component c = bgo.GetComponent(tUISprite); if (c != null) w = c; }
            if (w == null && tUITexture != null) { Component c = bgo.GetComponent(tUITexture); if (c != null) w = c; }
            return w;
        }

        static void RevertAll()
        {
            foreach (KeyValuePair<object, Color> kv in painted)
                if (Alive(kv.Key)) Ngui.SetColor(kv.Key, kv.Value);
            painted.Clear();
        }

        static bool Alive(object o)
        {
            UnityEngine.Object uo = o as UnityEngine.Object;
            if (uo != null) return uo != null;   // Unity fake-null check
            return o != null;
        }

        static Color GetColor(object widget)
        {
            object c = Ngui.Get(widget, "mColor");
            return c is Color ? (Color)c : Color.white;
        }

        static Color ParseHex(string hex)
        {
            try
            {
                string h = (hex ?? "").Trim().TrimStart('#');
                if (h.Length == 6)
                {
                    float r = Convert.ToInt32(h.Substring(0, 2), 16) / 255f;
                    float g = Convert.ToInt32(h.Substring(2, 2), 16) / 255f;
                    float b = Convert.ToInt32(h.Substring(4, 2), 16) / 255f;
                    return new Color(r, g, b, 1f);
                }
            }
            catch { }
            return new Color(0f, 1f, 0f, 1f);
        }
    }
}
