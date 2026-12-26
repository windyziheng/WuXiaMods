// Highlight.cs - paints the correct answer option(s) green in the Q&A UI.
//
// Reverse-engineered facts (see analysis/il-UIQuestion.txt):
//   * UIQuestion.m_BtnAnswerList : List<AnswerBtnNode>
//   * AnswerBtnNode.m_iAnswerType == 1  => CORRECT (BtnAnswerOnClick / ShowAnswer)
//   * AnswerBtnNode.m_BtnAnswer : Control (NGUI), .Text carries a "[RRGGBB]" code
//   * The game itself recolors via static TextParser.ChangeColor(text,"[RRGGBB]")
//     (hover = "[A50000]", normal = "[000000]"). We reuse that exact primitive.
//   * SetQuestionData SHUFFLES options randomly and copies m_iAnswerType from the
//     chosen QuestionBtnNode, so reading the runtime flag is always correct -
//     including the dynamic music quiz (忘忧谷 仙音) and movie-event questions.
//
// Because BtnAnswerOnHover resets colors on mouse events, we re-assert green every
// frame (only writing when the leading code is not already green, to avoid churn).
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using WuxiaMod;

namespace AnswerHighlight
{
    public static class Highlight
    {
        static Type tUIQuestion, tAnswerBtnNode, tControl, tTextParser, tGameGlobal, tUIStart;
        static FieldInfo fBtnAnswerList, fAnswerType, fBtnAnswer, fGroup, fUIStart, fUIDevelop, fLoading, fPlayerTalk, fMovie, fCFormOpen;
        static MethodInfo mChangeColor;
        static PropertyInfo pText;
        static bool inited, initFailed, globalChecked;

        public static int Applied;          // count of green re-assertions (status)
        public static string LastState = "idle";

        static string GreenCode { get { return "[" + Config.ColorHex + "]"; } }

        internal static bool IsTitleOrLoading()
        {
            string sc = Application.loadedLevelName ?? "";
            if (string.Equals(sc, "GameStart", StringComparison.OrdinalIgnoreCase)) return true;

            if (!globalChecked)
            {
                globalChecked = true;
                tGameGlobal = Util.Find("GameGlobal");
                if (tGameGlobal != null)
                {
                    fUIStart = Util.FindField(tGameGlobal, "m_bUIStart");
                    fUIDevelop = Util.FindField(tGameGlobal, "m_bUIDevelop");
                    fLoading = Util.FindField(tGameGlobal, "m_bLoading");
                    fPlayerTalk = Util.FindField(tGameGlobal, "m_bPlayerTalk");
                    fMovie = Util.FindField(tGameGlobal, "m_bMovie");
                    fCFormOpen = Util.FindField(tGameGlobal, "m_bCFormOpen");
                }
                tUIStart = Util.Find("Heluo.Wulin.UI.UIStart");
            }

            bool inDev = false;
            if (fUIDevelop != null)
            {
                try { object v = fUIDevelop.GetValue(null); inDev = v is bool && (bool)v; }
                catch { }
            }

            bool inLoading = false;
            if (fLoading != null)
            {
                try { object v = fLoading.GetValue(null); inLoading = v is bool && (bool)v; }
                catch { }
            }

            if (inLoading) return true;
            if (!inDev && string.Equals(sc, "Loading", StringComparison.OrdinalIgnoreCase)) return true;

            if (!inDev && fUIStart != null)
            {
                try
                {
                    object v = fUIStart.GetValue(null);
                    if (v is bool && (bool)v)
                    {
                        if (tUIStart == null) tUIStart = Util.Find("Heluo.Wulin.UI.UIStart");
                        object uiStart = Util.GetLayer(tUIStart);
                        GameObject go = Util.ControlGo(uiStart);
                        if (go != null && go.activeInHierarchy) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        internal static bool IsExplorationIdle()
        {
            if (!globalChecked) IsTitleOrLoading();
            if (fUIDevelop == null || fPlayerTalk == null || fMovie == null) return false;
            try
            {
                if (fUIDevelop.GetValue(null) is bool && (bool)fUIDevelop.GetValue(null)) return false;
                if (fPlayerTalk.GetValue(null) is bool && (bool)fPlayerTalk.GetValue(null)) return false;
                if (fMovie.GetValue(null) is bool && (bool)fMovie.GetValue(null)) return false;
                if (fCFormOpen != null && fCFormOpen.GetValue(null) is bool && (bool)fCFormOpen.GetValue(null)) return false;
                return true;
            }
            catch { return false; }
        }

        public static void Tick()
        {
            if (!Config.Enabled || !Config.Question) { LastState = "disabled"; return; }
            if (IsTitleOrLoading()) { LastState = "idle(title/loading)"; return; }
            if (IsExplorationIdle()) { LastState = "idle(explore)"; return; }
            try { Apply(); }
            catch (Exception e)
            {
                if (Config.Verbose) Log.Line("highlight " + e.GetType().Name + ": " + e.Message);
            }
        }

        static void EnsureInit()
        {
            if (inited || initFailed) return;
            tUIQuestion = Util.Find("Heluo.Wulin.UI.UIQuestion");
            tAnswerBtnNode = Util.Find("Heluo.Wulin.UI.AnswerBtnNode");
            tControl = Util.Find("Heluo.Wulin.Control");
            tTextParser = Util.Find("TextParser");
            if (tUIQuestion == null || tAnswerBtnNode == null || tControl == null || tTextParser == null)
            { initFailed = true; Log.Line("highlight init: type missing"); return; }

            fBtnAnswerList = Util.FindField(tUIQuestion, "m_BtnAnswerList");
            fGroup = Util.FindField(tUIQuestion, "m_Group");
            fAnswerType = Util.FindField(tAnswerBtnNode, "m_iAnswerType");
            fBtnAnswer = Util.FindField(tAnswerBtnNode, "m_BtnAnswer");
            mChangeColor = Util.MethodByArity(tTextParser, "ChangeColor", 2);
            pText = tControl.GetProperty("Text", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

            if (fBtnAnswerList == null || fAnswerType == null || fBtnAnswer == null || mChangeColor == null || pText == null)
            { initFailed = true; Log.Line("highlight init: member missing"); return; }
            inited = true;
            Log.Line("highlight init ok (green=" + GreenCode + ")");
        }

        static void Apply()
        {
            EnsureInit();
            if (!inited) return;

            object layer = Util.GetLayer(tUIQuestion);
            if (layer == null) { LastState = "no UIQuestion"; return; }

            // only when the question panel root is showing
            if (fGroup != null)
            {
                GameObject ggo = Util.ControlGo(fGroup.GetValue(layer));
                if (ggo == null || !ggo.activeInHierarchy) { LastState = "panel hidden"; return; }
            }

            IList btns = fBtnAnswerList.GetValue(layer) as IList;
            if (btns == null || btns.Count == 0) { LastState = "no buttons"; return; }

            string green = GreenCode;
            int correct = 0, painted = 0;
            foreach (object abn in btns)
            {
                if (abn == null) continue;
                object btn = fBtnAnswer.GetValue(abn);
                if (btn == null) continue;
                GameObject bgo = Util.ControlGo(btn);
                if (bgo == null || !bgo.activeInHierarchy) continue;   // option not shown

                int type = 0;
                try { type = (int)fAnswerType.GetValue(abn); } catch { }
                if (type != 1) continue;
                correct++;

                string text = pText.GetValue(btn, null) as string;
                if (string.IsNullOrEmpty(text)) continue;
                if (text.StartsWith(green, StringComparison.Ordinal)) continue; // already green

                string nt = mChangeColor.Invoke(null, new object[] { text, green }) as string;
                if (nt != null) { pText.SetValue(btn, nt, null); painted++; Applied++; }
            }
            LastState = "correct=" + correct + " painted=" + painted;
        }

        public static string Status()
        {
            return "question enabled=" + (Config.Enabled && Config.Question) + " color=" + GreenCode +
                   " state=" + LastState + " appliedTotal=" + Applied;
        }
    }
}
