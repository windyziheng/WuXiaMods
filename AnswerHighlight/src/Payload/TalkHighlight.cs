// TalkHighlight.cs - green highlight for talk-based Q&A (cultivation UIDevelop and
// big-map UITalk), including the dynamic 忘忧谷 仙音 music quiz.
//
// Reverse-engineered fact (analysis/talk-live.txt, music quiz group 7000023):
//   The answer options are TalkButtonNode { m_strButtonName, m_iButtonType, m_strBArg }.
//   m_strBArg is the branch destination (next talk group / quest). For a quiz, ALL
//   wrong options share ONE failure destination, while the single CORRECT option has
//   a UNIQUE success destination. The game assigns the success branch to whichever
//   tune was randomly played, so "the option whose m_strBArg is the odd one out" is
//   always the correct answer - no hardcoded answers needed.
//
//   e.g. 日之曲->7000028, 月之曲->7000027, 星之曲->7000028, 辰之曲->7000028
//        => 月之曲 (unique arg 7000027 = "很好，你果然有些天份") is correct this round.
//        (7000028 = "不对不对，看来你今天没有很用心在听" = failure.)
//
// We only fire when the pattern is unambiguous: >=3 options, exactly one unique arg
// and a shared majority arg. Ordinary 2-choice dialogue does not match.
//
// Rendering: talk option labels do NOT honour inline [RRGGBB] codes, so we tint the
// UILabel.color directly. Original colors are saved and restored for every non-correct
// / hidden label, so a reused label never leaks green into the next question, and
// turning the mod off restores the original look.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace AnswerHighlight
{
    public static class TalkHighlight
    {
        static Type tControl, tTextParser;
        static PropertyInfo pText;
        static MethodInfo mChangeColor;
        static bool inited, initFailed;

        struct SavedLabel
        {
            public Color OrigColor;
            public string OrigText;
            public string PaintedText;
        }

        static readonly Dictionary<object, SavedLabel> saved = new Dictionary<object, SavedLabel>();

        public static int Applied;
        public static string LastState = "idle";

        static string GreenCode { get { return "[" + Config.ColorHex + "]"; } }

        static readonly string[] DevelopLabelLists = new string[] {
            "m_LblBtnSelectLeftList", "m_LblBtnSelectRightList",
            "m_LblBtSelectLeftDownList", "m_LblBtnSelectRightUpList" };
        static readonly string[] TalkLabelLists = new string[] {
            "m_LabelSelectLeftList", "m_LabelSelectRightList", "m_SelectNoPaintedList" };

        public static void Tick()
        {
            if (!Config.Enabled || !Config.Talk) { RestoreAll(); LastState = "disabled"; return; }
            if (Highlight.IsTitleOrLoading())
            {
                if (saved.Count > 0) RestoreAll();
                LastState = "idle(title/loading)";
                return;
            }
            if (Highlight.IsExplorationIdle())
            {
                if (saved.Count > 0) RestoreAll();
                LastState = "idle(explore)";
                return;
            }
            try
            {
                EnsureInit();
                if (!inited) return;
                bool any = false;
                int n = 0;
                { bool a; n += ApplyDevelop(out a); any |= a; }
                { bool a; n += ApplyTalk(out a); any |= a; }
                if (!any) RestoreAll();
                LastState = "painted=" + n;
            }
            catch (Exception e)
            {
                if (Config.Verbose) Log.Line("talkhighlight " + e.GetType().Name + ": " + e.Message);
            }
        }

        static void EnsureInit()
        {
            if (inited || initFailed) return;
            tControl = Util.Find("Heluo.Wulin.Control");
            tTextParser = Util.Find("TextParser");
            if (tControl == null || tTextParser == null) { initFailed = true; return; }
            pText = tControl.GetProperty("Text", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            mChangeColor = Util.MethodByArity(tTextParser, "ChangeColor", 2);
            if (pText == null || mChangeColor == null) { initFailed = true; return; }
            inited = true;
            Log.Line("talkhighlight init ok");
        }

        static object FV(object o, string f)
        {
            if (o == null) return null;
            FieldInfo fi = Util.FindField(o.GetType(), f);
            return fi != null ? fi.GetValue(o) : null;
        }

        static Type tDevelop, tTalk;

        static int ApplyDevelop(out bool selecting)
        {
            selecting = false;
            if (tDevelop == null) tDevelop = Util.Find("Heluo.Wulin.UI.UIDevelop");
            object layer = Util.GetLayer(tDevelop);
            if (layer == null) return 0;
            object sel = FV(layer, "m_bSelect");
            if (!(sel is bool) || !(bool)sel) return 0;
            selecting = true;
            object ttn = FV(layer, "m_TalkTypeNode");
            IList nodes = FV(ttn, "m_TalkNodeList") as IList;
            int idx = 0;
            try { idx = (int)FV(layer, "m_iTalkIndex"); } catch { }
            if (nodes == null || idx < 0 || idx >= nodes.Count) return 0;
            IList btns = FV(nodes[idx], "m_TalkButtonNodeList") as IList;
            int correct = CachedCorrect(btns);
            return PaintLabels(layer, DevelopLabelLists, correct);
        }

        static int ApplyTalk(out bool selecting)
        {
            selecting = false;
            if (tTalk == null) tTalk = Util.Find("Heluo.Wulin.UI.UITalk");
            object layer = Util.GetLayer(tTalk);
            if (layer == null) return 0;
            object sel = FV(layer, "m_bSelect");
            if (!(sel is bool) || !(bool)sel) return 0;
            selecting = true;
            object ttn = FV(layer, "m_MapTalkTypeNode");
            IList nodes = FV(ttn, "m_MapTalkNodeList") as IList;
            int idx = 0;
            try { idx = (int)FV(layer, "m_iIndex"); } catch { }
            if (nodes == null || idx < 0 || idx >= nodes.Count) return 0;
            IList btns = FV(nodes[idx], "m_MapTalkButtonNodeList") as IList;
            int correct = CachedCorrect(btns);
            return PaintLabels(layer, TalkLabelLists, correct);
        }

        // index of the option whose m_strBArg is unique among a shared majority
        static int UniqueArgIndex(IList btns)
        {
            if (btns == null || btns.Count < 3) return -1;
            List<string> args = new List<string>();
            foreach (object b in btns) args.Add((FV(b, "m_strBArg") as string) ?? "");
            Dictionary<string, int> counts = new Dictionary<string, int>();
            foreach (string a in args)
            {
                if (a.Length == 0) continue;
                int c; counts.TryGetValue(a, out c); counts[a] = c + 1;
            }
            int uniqueCount = 0, uniqueIndex = -1; bool hasMajority = false;
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (a.Length == 0) continue;
                int c = counts[a];
                if (c >= 2) hasMajority = true;
                if (c == 1) { uniqueCount++; uniqueIndex = i; }
            }
            if (hasMajority && uniqueCount == 1) return uniqueIndex;
            return -1;
        }

        // Combined correct-option detection:
        //  (1) music-quiz pattern: one unique branch arg among a shared majority;
        //  (2) knowledge Q&A pattern: each option branches to a distinct response talk;
        //      the CORRECT one's response opens with praise ("不错/很好/正是…"), the
        //      WRONG ones open with a correction ("那是…/不对/错了…"). Highlight only
        //      when exactly one option is clearly the praised (success) response.
        static int CorrectIndex(IList btns)
        {
            string rule;
            return Detect(btns, out rule);
        }

        // public detector reused by the catalogue scanner; reports which rule fired
        public static int Detect(IList btns, out string rule)
        {
            int u = UniqueArgIndex(btns);
            if (u >= 0) { rule = "unique-arg"; return u; }
            int s = SuccessResponseIndex(btns);
            rule = s >= 0 ? "success-response" : "none";
            return s;
        }

        // cache by option signature so reflection-heavy classification runs only
        // when the options actually change (music quiz args change per tune -> recompute)
        static string lastSig; static int lastCorrect;
        static int CachedCorrect(IList btns)
        {
            if (btns == null) return -1;
            StringBuilder sb = new StringBuilder();
            foreach (object b in btns)
                sb.Append(FV(b, "m_iButtonType")).Append(':').Append(FV(b, "m_strBArg")).Append('|');
            string sig = sb.ToString();
            if (sig == lastSig) return lastCorrect;
            int c = CorrectIndex(btns);
            lastSig = sig; lastCorrect = c;
            return c;
        }

        // Strong markers are unambiguous confirmations/rejections -> match anywhere.
        // Weak markers (不错/那是/很好…) also occur in ordinary descriptive dialogue,
        // so they only count near the START of the response (a praise/correction opener).
        static readonly string[] StrongSuccess = new string[] {
            "答对", "对得好", "正是", "答案是", "猜对", "孺子可教", "果然有", "用心记住", "很好，你", "说得对", "答得对", "答得不错", "说得好", "有些天份", "有些天赋", "道题", "真是厉害", "书没白念" };
        static readonly string[] WeakSuccess = new string[] { "不错", "很好", "对了", "妙极", "好极", "然也", "正确", "没错" };
        static readonly string[] StrongFail = new string[] {
            "答错", "猜错", "很抱歉", "稍嫌不足", "不行不行", "程度还不够", "更适合", "更合适", "不觉得", "非也", "差矣", "谬矣", "胡说", "乱讲", "岂有此理", "休要胡言", "你猜错", "可惜", "天份稍嫌", "你骗我", "敷衍", "你去吧", "一派胡言", "太让为师失望" };
        static readonly string[] WeakFail = new string[] { "那是", "不对", "错了" };

        static string Head(string s, int n) { return s.Length <= n ? s : s.Substring(0, n); }

        static int SuccessResponseIndex(IList btns)
        {
            if (btns == null || btns.Count < 2) return -1;
            int successCount = 0, successIndex = -1, failCount = 0, classified = 0;
            for (int i = 0; i < btns.Count; i++)
            {
                object b = btns[i];
                string arg = FV(b, "m_strBArg") as string;
                if (string.IsNullOrEmpty(arg)) continue;
                string first = DestNodeText(arg, 0);
                if (first == null) continue;
                classified++;
                string head = Head(first, 12);
                bool fail = ContainsAny(first, StrongFail) || ContainsAny(head, WeakFail);
                bool succ = ContainsAny(first, StrongSuccess) || ContainsAny(head, WeakSuccess);
                if (fail) failCount++;
                if (succ && !fail) { successCount++; successIndex = i; }
            }
            // A real Q&A has BOTH a praised correct response and rejected wrong ones.
            // Navigation dialogue (all informational) has no rejection -> not highlighted.
            if (successCount == 1 && failCount >= 1 && classified >= 2) return successIndex;

            // Pass 2: quizzes where node[0] echoes the player's own choice and the NPC's
            // praise/rejection sits at node[1] (e.g. 2083001 月饼的来历, 8001053..8001056 沈湘芸四季曲).
            if (successCount == 0 && failCount == 0 && btns.Count >= 3)
            {
                int sc2 = 0, si2 = -1, fc2 = 0, cls2 = 0;
                for (int i = 0; i < btns.Count; i++)
                {
                    object b = btns[i];
                    string arg = FV(b, "m_strBArg") as string;
                    if (string.IsNullOrEmpty(arg)) continue;
                    string second = DestNodeText(arg, 1);
                    if (second == null) continue;
                    cls2++;
                    string head = Head(second, 12);
                    bool fail = ContainsAny(second, StrongFail) || ContainsAny(head, WeakFail);
                    bool succ = ContainsAny(second, StrongSuccess) || ContainsAny(head, WeakSuccess);
                    if (fail) fc2++;
                    if (succ && !fail) { sc2++; si2 = i; }
                }
                if (sc2 == 1 && fc2 >= btns.Count - 1 && cls2 >= 3) return si2;
            }
            return -1;
        }

        static bool ContainsAny(string s, string[] markers)
        {
            foreach (string m in markers) if (s.IndexOf(m, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // resolved text of the first talk node of the destination talk group.
        // Tries TalkManager (cultivation, int id) then MapTalkManager (big-map, string id).
        public static string DestFirstText(string arg)
        {
            return DestNodeText(arg, 0);
        }

        public static string DestNodeText(string arg, int nodeIndex)
        {
            if (string.IsNullOrEmpty(arg) || nodeIndex < 0) return null;
            if (arg.IndexOf('|') >= 0)
            {
                string[] parts = arg.Split('|');
                foreach (string p in parts)
                {
                    string r = DestNodeText(p, nodeIndex);
                    if (r != null) return r;
                }
                return null;
            }
            string r2 = DestNodeTextVia("Heluo.Wulin.TalkManager", "GetTalkTypeNode", arg, true, nodeIndex);
            if (r2 != null) return r2;
            return DestNodeTextVia("Heluo.Wulin.MapTalkManager", "GetMapTalkTypeNode", arg, false, nodeIndex);
        }

        static string DestNodeTextVia(string mgrName, string method, string arg, bool intKey, int nodeIndex)
        {
            try
            {
                Type tmT = Util.Find(mgrName);
                object tm = Util.GetSingleton(tmT);
                MethodInfo m = Util.MethodByArity(tmT, method, 1);
                if (tm == null || m == null) return null;
                object key;
                if (intKey) { int id; if (!int.TryParse(arg, out id)) return null; key = id; }
                else key = arg;
                object ttn = m.Invoke(tm, new object[] { key });
                IList nodes = FV(ttn, "m_TalkNodeList") as IList;
                if (nodes == null) nodes = FV(ttn, "m_MapTalkNodeList") as IList;
                if (nodes == null || nodeIndex < 0 || nodeIndex >= nodes.Count) return null;
                string raw = FV(nodes[nodeIndex], "m_strManager") as string;
                return ResolveString(raw);
            }
            catch { return null; }
        }

        static string ResolveString(string s)
        {
            if (s == null) return null;
            int id;
            if (int.TryParse(s, out id))
            {
                try
                {
                    Type stm = Util.Find("Heluo.Wulin.StringTableManager");
                    object mgr = Util.GetSingleton(stm);
                    MethodInfo m = Util.MethodByArity(stm, "GetString", 1);
                    if (mgr != null && m != null)
                    {
                        string r = m.Invoke(mgr, new object[] { id }) as string;
                        if (r != null) return r;
                    }
                }
                catch { }
            }
            return s;
        }

        static string StripColorTag(string s)
        {
            if (s != null && s.Length >= 8 && s[0] == '[' && s[7] == ']')
            {
                for (int i = 1; i <= 6; i++)
                {
                    char c = s[i];
                    bool hex = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
                    if (!hex) return s;
                }
                return s.Substring(8);
            }
            return s;
        }

        static bool SupportsEncoding(object control)
        {
            object uiLabel = FV(control, "label");
            if (uiLabel == null) return true;
            Type lt = uiLabel.GetType();
            PropertyInfo pEnc = lt.GetProperty("supportEncoding", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (pEnc != null && pEnc.CanRead)
            {
                try { object v = pEnc.GetValue(uiLabel, null); if (v is bool) return (bool)v; }
                catch { }
            }
            FieldInfo fEnc = Util.FindField(lt, "mEncoding");
            if (fEnc != null)
            {
                try { object v = fEnc.GetValue(uiLabel); if (v is bool) return (bool)v; }
                catch { }
            }
            return true;
        }

        // color the correct option green; restore every other active option.
        // correct < 0 means "no quiz pattern": restore all (plain dialogue).
        static int PaintLabels(object layer, string[] listFields, int correct)
        {
            Color gc = GreenColor;
            string green = GreenCode;
            int painted = 0;
            foreach (string lf in listFields)
            {
                IList labels = FV(layer, lf) as IList;
                if (labels == null) continue;
                for (int i = 0; i < labels.Count; i++)
                {
                    object label = labels[i];
                    if (label == null) continue;
                    GameObject go = Util.ControlGo(label);
                    bool active = go != null && go.activeInHierarchy;
                    if (active && i == correct)
                    {
                        string text = pText.GetValue(label, null) as string;
                        string body = StripColorTag(text);
                        SavedLabel st;
                        if (!saved.TryGetValue(label, out st))
                        {
                            st.OrigColor = GetColor(label);
                            st.OrigText = text;
                            st.PaintedText = null;
                        }
                        else if (StripColorTag(st.OrigText) != body)
                        {
                            st.OrigText = text;
                            st.PaintedText = null;
                        }

                        SetLabelColor(label, gc);
                        if (!string.IsNullOrEmpty(text) && SupportsEncoding(label))
                        {
                            if (!text.StartsWith(green, StringComparison.Ordinal))
                            {
                                string nt = mChangeColor.Invoke(null, new object[] { text, green }) as string;
                                if (nt != null)
                                {
                                    pText.SetValue(label, nt, null);
                                    st.PaintedText = nt;
                                }
                            }
                            else
                            {
                                st.PaintedText = text;
                            }
                        }
                        saved[label] = st;
                        painted++; Applied++;
                    }
                    else
                    {
                        Restore(label);   // not correct (or hidden): put original back
                    }
                }
            }
            return painted;
        }

        static void Restore(object label)
        {
            SavedLabel st;
            if (label != null && saved.TryGetValue(label, out st))
            {
                SetLabelColor(label, st.OrigColor);
                if (st.PaintedText != null && st.OrigText != null)
                {
                    try
                    {
                        string cur = pText.GetValue(label, null) as string;
                        if (cur == st.PaintedText)
                            pText.SetValue(label, st.OrigText, null);
                    }
                    catch { }
                }
                saved.Remove(label);
            }
        }

        static void RestoreAll()
        {
            if (saved.Count == 0) return;
            List<object> keys = new List<object>(saved.Keys);
            foreach (object k in keys) Restore(k);
        }

        static Color GreenColor
        {
            get
            {
                string h = Config.ColorHex;
                try
                {
                    float r = Convert.ToInt32(h.Substring(0, 2), 16) / 255f;
                    float g = Convert.ToInt32(h.Substring(2, 2), 16) / 255f;
                    float b = Convert.ToInt32(h.Substring(4, 2), 16) / 255f;
                    return new Color(r, g, b, 1f);
                }
                catch { return new Color(0f, 1f, 0f, 1f); }
            }
        }

        static PropertyInfo ColorProp(object uiLabel)
        {
            return uiLabel.GetType().GetProperty("color", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        }

        static Color GetColor(object control)
        {
            object uiLabel = FV(control, "label");
            if (uiLabel != null)
            {
                PropertyInfo pc = ColorProp(uiLabel);
                if (pc != null && pc.CanRead) { try { return (Color)pc.GetValue(uiLabel, null); } catch { } }
            }
            return Color.white;
        }

        static void SetLabelColor(object control, Color c)
        {
            object uiLabel = FV(control, "label");
            if (uiLabel == null) return;
            PropertyInfo pc = ColorProp(uiLabel);
            if (pc != null && pc.CanWrite) { try { pc.SetValue(uiLabel, c, null); } catch { } }
        }

        public static string Status()
        {
            return "talk enabled=" + Config.Enabled + " state=" + LastState + " appliedTotal=" + Applied + " tracked=" + saved.Count;
        }
    }
}
