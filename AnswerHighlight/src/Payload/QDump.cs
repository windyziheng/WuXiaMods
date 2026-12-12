// QDump.cs - generic, FULL dump of the Q&A data managers, UI structure and IL.
// Runs inside the game's Mono domain where the encrypted assemblies/data are
// already decrypted. Writes everything to Mods\AnswerHighlight\analysis\ so the
// complete question catalogue can be built offline. No field names are assumed:
// every field of every node is expanded.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace AnswerHighlight
{
    public static class QDump
    {
        static readonly string[] ManagerTypes = new string[] {
            "Heluo.Wulin.QuestionDataManager",
            "Heluo.Wulin.QuestionMenuManager",
            "Heluo.Wulin.TalkManager",
            "Heluo.Wulin.MapTalkManager",
            "Heluo.Wulin.MoodTalkManager",
            "Heluo.Wulin.ValleyDataManager",
        };

        static readonly string[] NodeTypes = new string[] {
            "Heluo.Wulin.QuestionNode",
            "Heluo.Wulin.QuestionGroupNode",
            "Heluo.Wulin.QuestionBtnNode",
            "Heluo.Wulin.QuestionRewardNode",
            "Heluo.Wulin.QuestionMenuNode",
            "Heluo.Wulin.UI.AnswerBtnNode",
            "Heluo.Wulin.UI.QuestionGridNode",
            "Heluo.Wulin.UI.SelectBtnNode",
            "Heluo.Wulin.TalkNode",
            "Heluo.Wulin.TalkButtonNode",
            "Heluo.Wulin.MapTalkNode",
            "Heluo.Wulin.MapTalkButtonNode",
            "Heluo.Wulin.MoodTalkNode",
        };

        static readonly string[] UiTypes = new string[] {
            "Heluo.Wulin.UI.UIQuestion",
            "Heluo.Wulin.UI.UITalk",
            "Heluo.Wulin.UI.SelectBtn",
            "Heluo.Wulin.TalkBnt",
            "Heluo.Wulin.UI.PuzzleAnswer",
        };

        public static string RunAll()
        {
            StringBuilder summary = new StringBuilder();
            summary.AppendLine("QDump " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            summary.AppendLine("scene=" + Application.loadedLevelName);

            foreach (string n in ManagerTypes) Safe(summary, "manager " + n, delegate { DumpManagerData(n); });
            foreach (string n in NodeTypes) Safe(summary, "members " + n, delegate { Util.WriteAnalysis("members-" + Short(n) + ".txt", Util.Members(n)); });
            foreach (string n in UiTypes) Safe(summary, "members " + n, delegate { Util.WriteAnalysis("members-" + Short(n) + ".txt", Util.Members(n)); });

            // IL of the data loaders and the question UI (answer logic lives here)
            Safe(summary, "il QuestionDataManager", delegate { DumpAllIl("Heluo.Wulin.QuestionDataManager"); });
            Safe(summary, "il UIQuestion", delegate { DumpAllIl("Heluo.Wulin.UI.UIQuestion"); });
            Safe(summary, "il QuestionMenuManager", delegate { DumpAllIl("Heluo.Wulin.QuestionMenuManager"); });

            Util.WriteAnalysis("dump-summary.txt", summary.ToString());
            Log.Line("QDump.RunAll done -> analysis/dump-summary.txt");
            return summary.ToString();
        }

        delegate void Action();
        static void Safe(StringBuilder sb, string label, Action a)
        {
            try { a(); sb.AppendLine("OK   " + label); }
            catch (Exception e) { sb.AppendLine("FAIL " + label + " : " + e.GetType().Name + " " + e.Message); }
        }

        static string Short(string full)
        {
            int i = full.LastIndexOf('.');
            return i >= 0 ? full.Substring(i + 1) : full;
        }

        // Full expansion of a manager's static + instance data (all list elements).
        public static string DumpManagerData(string typeName)
        {
            Type t = Util.Find(typeName);
            if (t == null) { Util.WriteAnalysis("data-" + Short(typeName) + ".txt", "type not found: " + typeName); return "type not found"; }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("==== " + t.FullName + " ====");

            sb.AppendLine("-- static fields --");
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                object v = null;
                try { v = f.GetValue(null); } catch (Exception e) { sb.AppendLine("  " + f.Name + " <" + e.GetType().Name + ">"); continue; }
                sb.AppendLine("  " + f.FieldType.Name + " " + f.Name + " = " + Util.Format(v, 1));
                ExpandCollection(sb, v, "    ", 2);
            }

            object inst = Util.GetSingleton(t);
            if (inst != null)
            {
                sb.AppendLine("-- instance fields (" + inst.GetType().Name + ") --");
                sb.Append(Util.DescribeFields(inst, 1));
                foreach (FieldInfo f in inst.GetType().GetFields(Util.All))
                {
                    object v = null;
                    try { v = f.GetValue(inst); } catch { continue; }
                    ExpandCollection(sb, v, "    ", 2);
                }
            }
            else sb.AppendLine("(no live singleton instance)");

            Util.WriteAnalysis("data-" + Short(typeName) + ".txt", sb.ToString());
            return "wrote data-" + Short(typeName) + ".txt (" + sb.Length + " chars)";
        }

        // expand a collection fully, describing each element's fields
        static void ExpandCollection(StringBuilder sb, object v, string indent, int depth)
        {
            if (v == null || depth <= 0) return;
            if (v is string) return;
            IDictionary dd = v as IDictionary;
            if (dd != null)
            {
                int i = 0;
                foreach (DictionaryEntry e in dd)
                {
                    sb.AppendLine(indent + "[" + Util.Format(e.Key, 0) + "] =>");
                    DescribeNode(sb, e.Value, indent + "  ", depth - 1);
                    if (++i > 5000) { sb.AppendLine(indent + "..."); break; }
                }
                return;
            }
            ICollection c = v as ICollection;
            if (c != null && !(v is UnityEngine.Object))
            {
                int i = 0;
                foreach (object o in c)
                {
                    sb.AppendLine(indent + "[" + i + "] =>");
                    DescribeNode(sb, o, indent + "  ", depth - 1);
                    if (++i > 5000) { sb.AppendLine(indent + "..."); break; }
                }
            }
        }

        static void DescribeNode(StringBuilder sb, object o, string indent, int depth)
        {
            if (o == null) { sb.AppendLine(indent + "(null)"); return; }
            if (o is string || o is int || o is float || o is bool || o is long || o is double)
            { sb.AppendLine(indent + Util.Format(o, 0)); return; }
            if (o is UnityEngine.Object) { sb.AppendLine(indent + Util.Format(o, 0)); return; }
            Type t = o.GetType();
            sb.AppendLine(indent + t.Name);
            foreach (FieldInfo f in t.GetFields(Util.Decl))
            {
                object fv = null;
                try { fv = f.GetValue(o); } catch { continue; }
                sb.AppendLine(indent + "  " + f.FieldType.Name + " " + f.Name + " = " + Util.Format(fv, 1));
                if (depth > 0) ExpandCollection(sb, fv, indent + "      ", depth - 1);
            }
        }

        public static void DumpAllIl(string typeName)
        {
            Type t = Util.Find(typeName);
            if (t == null) { Util.WriteAnalysis("il-" + Short(typeName) + ".txt", "type not found: " + typeName); return; }
            string text = IlDump.DumpAll(t);
            Util.WriteAnalysis("il-" + Short(typeName) + ".txt", text);
        }

        public static string DumpIl(string typeName, string method)
        {
            Type t = Util.Find(typeName);
            if (t == null) return "type not found: " + typeName;
            string text = IlDump.Dump(t, method);
            Util.WriteAnalysis("il-" + Short(typeName) + "-" + method + ".txt", text);
            return text;
        }

        // Extract a raw text file through the game's own loader (full, no truncation).
        public static string ExtractText(string name)
        {
            Type game = Util.Find("Heluo.Wulin.Game");
            if (game == null) return "Game type not found";
            object g = Util.GetSingleton(game);
            MethodInfo m = Util.MethodByArity(game, "ExtractTextFile", 1);
            if (m == null) return "ExtractTextFile method not found";
            object result = m.Invoke(g, new object[] { name });
            StringBuilder sb = new StringBuilder();
            if (result is string[])
            {
                string[] arr = (string[])result;
                sb.AppendLine("# lines=" + arr.Length);
                foreach (string s in arr) sb.AppendLine(s);
            }
            else if (result is string) sb.AppendLine((string)result);
            else sb.AppendLine(Util.Format(result, 2));
            Util.WriteAnalysis("textfile-" + name + ".txt", sb.ToString());
            return "wrote textfile-" + name + ".txt (" + sb.Length + " chars)";
        }

        static object FV(object o, string field)
        {
            if (o == null) return null;
            FieldInfo f = Util.FindField(o.GetType(), field);
            return f != null ? f.GetValue(o) : null;
        }

        // Full catalogue: walk every group -> question -> answer button, recording
        // the question text, each option text and its m_iAnswerType (1 = correct).
        public static string Catalog()
        {
            Type mgrT = Util.Find("Heluo.Wulin.QuestionDataManager");
            object mgr = Util.GetSingleton(mgrT);
            if (mgr == null) return "QuestionDataManager singleton not found";
            IList groups = FV(mgr, "m_QuestionGroupNodeeList") as IList;
            if (groups == null) return "m_QuestionGroupNodeeList is null";

            StringBuilder sb = new StringBuilder();
            StringBuilder tsv = new StringBuilder();
            tsv.AppendLine("group\tqindex\tquestion\toption\tanswerType\tcorrect");
            int totalQ = 0, totalCorrect = 0;

            foreach (object g in groups)
            {
                int gid = (int)FV(g, "m_iQuestionGroupID");
                IList questions = FV(g, "m_QuestionNodeList") as IList;
                int qcount = questions != null ? questions.Count : 0;
                sb.AppendLine("==================================================");
                sb.AppendLine("GROUP " + gid + "  (" + qcount + " questions)");
                sb.AppendLine("==================================================");
                if (questions == null) continue;
                int qi = 0;
                foreach (object q in questions)
                {
                    string msg = FV(q, "m_strQuestionMsg") as string;
                    IList btns = FV(q, "m_QuestionBtnList") as IList;
                    sb.AppendLine();
                    sb.AppendLine("[Q" + qi + "] " + msg);
                    int ai = 0, correctHere = 0;
                    if (btns != null)
                    {
                        foreach (object b in btns)
                        {
                            string name = FV(b, "m_strBtnName") as string;
                            int type = 0;
                            try { type = (int)FV(b, "m_iAnswerType"); } catch { }
                            bool correct = type == 1;
                            if (correct) { correctHere++; totalCorrect++; }
                            string letter = ai < 26 ? ((char)('A' + ai)).ToString() : ai.ToString();
                            sb.AppendLine("    " + letter + ") " + name + (correct ? "   <== CORRECT" : "") + "   (type=" + type + ")");
                            // tsv: one row per option
                            StringBuilder row = new StringBuilder();
                            row.Append(gid).Append('\t').Append(qi).Append('\t').Append(msg).Append('\t')
                               .Append(name).Append('\t').Append(type).Append('\t').Append(correct ? "1" : "0");
                            tsv.AppendLine(row.ToString());
                            ai++;
                        }
                    }
                    sb.AppendLine("    -> correct count = " + correctHere);
                    totalQ++;
                    qi++;
                }
            }
            sb.AppendLine();
            sb.AppendLine("TOTAL questions = " + totalQ + ", correct options = " + totalCorrect);
            Util.WriteAnalysis("catalog.txt", sb.ToString());
            Util.WriteAnalysis("catalog.tsv", tsv.ToString());
            return "wrote catalog.txt + catalog.tsv : " + totalQ + " questions, " + totalCorrect + " correct options";
        }

        // Scalar formatter: primitives/enums show real values, collections show counts.
        static string FmtScalar(object v)
        {
            if (v == null) return "null";
            if (v is string) return "\"" + v + "\"";
            UnityEngine.Object uo = v as UnityEngine.Object;
            if (uo != null) return (uo == null) ? "null" : uo.name;
            System.Collections.ICollection col = v as System.Collections.ICollection;
            if (col != null) return v.GetType().Name + "[" + col.Count + "]";
            return Util.Format(v, 1);
        }

        // Dump the full movie-event graph (groups -> nodes), focusing on option
        // nodes (iOption1..4) so the music-quiz / talk Q&A branches can be analysed.
        public static string DumpMovie()
        {
            Type memT = Util.Find("MovieEventMap");
            if (memT == null) return "MovieEventMap type not found";
            object mem = UnityEngine.Object.FindObjectOfType(memT);
            if (mem == null) return "no MovieEventMap in scene";
            IList groups = FV(mem, "movieEventGroupList") as IList;
            if (groups == null) return "movieEventGroupList null";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("movieEventGroupList count = " + groups.Count);
            string[] nodeKeys = new string[] { "GroupID", "NodeID", "strEventName", "mEventnType",
                "mTextOutType", "iTextOrder", "NextNodeID", "TriggerNodeID",
                "iOption1", "iOption2", "iOption3", "iOption4", "strSoundName", "strActorName" };
            int gi = 0;
            foreach (object g in groups)
            {
                sb.AppendLine();
                sb.AppendLine("######## GROUP[" + gi + "] " + (g == null ? "null" : g.GetType().Name));
                if (g == null) { gi++; continue; }
                foreach (FieldInfo f in g.GetType().GetFields(Util.Decl))
                {
                    object v = null; try { v = f.GetValue(g); } catch { }
                    if (v is IList) { sb.AppendLine("  " + f.Name + " : List[" + ((IList)v).Count + "]"); }
                    else sb.AppendLine("  " + f.Name + " = " + FmtScalar(v));
                }
                // expand any node list
                foreach (FieldInfo f in g.GetType().GetFields(Util.Decl))
                {
                    object v = null; try { v = f.GetValue(g); } catch { continue; }
                    IList list = v as IList;
                    if (list == null || v is string) continue;
                    int ni = 0;
                    foreach (object node in list)
                    {
                        if (node == null) { ni++; continue; }
                        Type nt = node.GetType();
                        if (nt.Name != "MovieEventNode") { ni++; continue; }
                        StringBuilder line = new StringBuilder();
                        line.Append("  node[").Append(ni).Append("] ");
                        foreach (FieldInfo nf in nt.GetFields(Util.Decl))
                        {
                            object nv = null; try { nv = nf.GetValue(node); } catch { }
                            line.Append(nf.Name).Append('=').Append(FmtScalar(nv)).Append("  ");
                        }
                        sb.AppendLine(line.ToString());
                        ni++;
                    }
                }
                gi++;
            }
            Util.WriteAnalysis("movie-events.txt", sb.ToString());
            return "wrote movie-events.txt (" + groups.Count + " groups, " + sb.Length + " chars)";
        }

        // Resolve a possibly-numeric StringTable id to its display text.
        static string Str(object v)
        {
            string s = v as string;
            if (s == null) return Util.Format(v, 0);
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
                        if (r != null) return s + "=>" + r;
                    }
                }
                catch { }
            }
            return s;
        }

        static void DumpTalkType(StringBuilder sb, object ttn, string indent)
        {
            if (ttn == null) { sb.AppendLine(indent + "(talk node null)"); return; }
            sb.AppendLine(indent + "TalkGroupID = " + FV(ttn, "m_iTalkGroupID"));
            IList nodes = FV(ttn, "m_TalkNodeList") as IList;
            if (nodes == null) { sb.AppendLine(indent + "(no TalkNodeList)"); return; }
            int i = 0;
            foreach (object tn in nodes)
            {
                IList rw = FV(tn, "m_TalkRewardNodeList") as IList;
                sb.AppendLine(indent + "TalkNode[" + i + "] order=" + FV(tn, "m_iOrder") +
                              " npcNameID=" + FV(tn, "m_iNpcNameID") +
                              " rewards=" + (rw != null ? rw.Count : 0) +
                              " nextQuest=" + FV(tn, "m_iNextQuestID") +
                              " manager=" + Str(FV(tn, "m_strManager")));
                IList btns = FV(tn, "m_TalkButtonNodeList") as IList;
                if (btns != null)
                {
                    int j = 0;
                    foreach (object b in btns)
                    {
                        sb.AppendLine(indent + "   btn[" + j + "] name=" + Str(FV(b, "m_strButtonName")) +
                                      " type=" + FV(b, "m_iButtonType") + " arg=" + FV(b, "m_strBArg"));
                        j++;
                    }
                }
                i++;
            }
        }

        static void DumpLabels(StringBuilder sb, object layer, string field)
        {
            IList list = FV(layer, field) as IList;
            if (list == null) return;
            Type ctrl = Util.Find("Heluo.Wulin.Control");
            PropertyInfo pText = ctrl != null ? ctrl.GetProperty("Text", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) : null;
            int i = 0;
            foreach (object c in list)
            {
                GameObject go = Util.ControlGo(c);
                string txt = pText != null ? (pText.GetValue(c, null) as string) : null;
                sb.AppendLine("   " + field + "[" + i + "] active=" + (go != null && go.activeInHierarchy) + " text=" + (txt ?? "?"));
                i++;
            }
        }

        // Deep dump of the LIVE talk Q&A state (cultivation UIDevelop + big-map UITalk).
        public static string DumpTalk()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DumpTalk " + DateTime.Now.ToString("HH:mm:ss"));

            Type udT = Util.Find("Heluo.Wulin.UI.UIDevelop");
            object ud = Util.GetLayer(udT);
            if (ud != null)
            {
                sb.AppendLine("==== UIDevelop (cultivation) ====");
                sb.AppendLine("m_bSelect=" + FV(ud, "m_bSelect") + " m_bTalk=" + FV(ud, "m_bTalk") +
                              " m_iTalkIndex=" + FV(ud, "m_iTalkIndex") + " m_bLotusEven=" + FV(ud, "m_bLotusEven") +
                              " m_bWanderEven=" + FV(ud, "m_bWanderEven"));
                DumpTalkType(sb, FV(ud, "m_TalkTypeNode"), "  ");
                DumpLabels(sb, ud, "m_LblBtnSelectLeftList");
                DumpLabels(sb, ud, "m_LblBtnSelectRightList");
                DumpLabels(sb, ud, "m_LblBtSelectLeftDownList");
                DumpLabels(sb, ud, "m_LblBtnSelectRightUpList");
            }

            Type utT = Util.Find("Heluo.Wulin.UI.UITalk");
            object ut = Util.GetLayer(utT);
            if (ut != null)
            {
                sb.AppendLine("==== UITalk (big-map) ====");
                sb.AppendLine("m_bMovie=" + FV(ut, "m_bMovie") + " m_bSelect=" + FV(ut, "m_bSelect") +
                              " m_iIndex=" + FV(ut, "m_iIndex") + " m_strNpcID=" + FV(ut, "m_strNpcID"));
                DumpTalkType(sb, FV(ut, "m_MapTalkTypeNode"), "  ");
                DumpLabels(sb, ut, "m_SelectNoPaintedList");
                DumpLabels(sb, ut, "m_LabelSelectLeftList");
                DumpLabels(sb, ut, "m_LabelSelectRightList");
            }

            Type memT = Util.Find("MovieEventMap");
            if (memT != null)
            {
                object mem = UnityEngine.Object.FindObjectOfType(memT);
                if (mem != null)
                {
                    sb.AppendLine("==== MovieEventMap.talkOptionMen ====");
                    object men = FV(mem, "talkOptionMen");
                    if (men != null)
                    {
                        sb.AppendLine("  GroupID=" + FV(men, "GroupID") + " NodeID=" + FV(men, "NodeID") +
                                      " iTextOrder=" + FV(men, "iTextOrder") +
                                      " iOption1=" + FV(men, "iOption1") + " iOption2=" + FV(men, "iOption2") +
                                      " iOption3=" + FV(men, "iOption3") + " iOption4=" + FV(men, "iOption4"));
                    }
                    else sb.AppendLine("  (null)");
                }
            }

            Util.WriteAnalysis("talk-live.txt", sb.ToString());
            return sb.ToString();
        }

        // Dump one talk group by id (resolved text) - to verify success/failure branches.
        public static string TalkGroup(string idStr)
        {
            int id;
            if (!int.TryParse(idStr, out id)) return "usage: talkgroup <int id>";
            Type tmT = Util.Find("Heluo.Wulin.TalkManager");
            object tm = Util.GetSingleton(tmT);
            MethodInfo m = Util.MethodByArity(tmT, "GetTalkTypeNode", 1);
            if (tm == null || m == null) return "TalkManager.GetTalkTypeNode not found";
            object ttn = m.Invoke(tm, new object[] { id });
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("TalkGroup " + id);
            DumpTalkType(sb, ttn, "  ");
            Util.WriteAnalysis("talkgroup-" + id + ".txt", sb.ToString());
            return sb.ToString();
        }

        // Exhaustive scan of ALL talk databases for Q&A nodes (multiple routing
        // options). For each, analyse every option's destination response and detect
        // the correct answer with the same rules the Mod uses. Writes a full catalogue
        // plus a list of unclassified multi-option nodes that may need a new rule.
        public static string ScanQA()
        {
            StringBuilder sb = new StringBuilder();
            StringBuilder unclassified = new StringBuilder();
            int totalNodes = 0, qaNodes = 0, classified = 0;

            ScanManager(sb, unclassified, "Heluo.Wulin.TalkManager", "TalkTypeNodeList",
                        "m_TalkNodeList", "m_TalkButtonNodeList", "m_iTalkGroupID",
                        ref totalNodes, ref qaNodes, ref classified);
            ScanManager(sb, unclassified, "Heluo.Wulin.MapTalkManager", "m_MapTalkTypeNodeList",
                        "m_MapTalkNodeList", "m_MapTalkButtonNodeList", "m_strTalkGroupID",
                        ref totalNodes, ref qaNodes, ref classified);

            sb.AppendLine();
            sb.AppendLine("==== SUMMARY ====");
            sb.AppendLine("multi-option nodes = " + totalNodes + ", detected Q&A = " + qaNodes + ", classified = " + classified);
            Util.WriteAnalysis("qa-scan.txt", sb.ToString());
            Util.WriteAnalysis("qa-unclassified.txt", unclassified.ToString());
            return "scan done: " + totalNodes + " multi-option nodes, " + qaNodes + " Q&A, " + classified +
                   " classified -> qa-scan.txt / qa-unclassified.txt";
        }

        delegate void RefAction();
        static void ScanManager(StringBuilder sb, StringBuilder unc, string mgrName, string listField,                                string nodesField, string btnField, string idField,
                                ref int totalNodes, ref int qaNodes, ref int classified)
        {
            Type mgrT = Util.Find(mgrName);
            object mgr = Util.GetSingleton(mgrT);
            IList groups = FV(mgr, listField) as IList;
            sb.AppendLine();
            sb.AppendLine("################ " + mgrName + " (" + (groups != null ? groups.Count : 0) + " groups) ################");
            if (groups == null) return;

            foreach (object g in groups)
            {
                object gid = FV(g, idField);
                IList nodes = FV(g, nodesField) as IList;
                if (nodes == null) continue;
                int ni = 0;
                foreach (object tn in nodes)
                {
                    IList btns = FV(tn, btnField) as IList;
                    ni++;
                    if (btns == null || btns.Count < 2) continue;
                    // count routing-to-talk options
                    int routing = 0;
                    foreach (object b in btns)
                    {
                        string arg = FV(b, "m_strBArg") as string;
                        if (!string.IsNullOrEmpty(arg)) routing++;
                    }
                    if (routing < 2) continue;
                    totalNodes++;

                    string rule;
                    int correct = TalkHighlight.Detect(btns, out rule);
                    string q = Str(FV(tn, "m_strManager"));
                    sb.AppendLine();
                    sb.AppendLine("[" + mgrName.Substring(mgrName.LastIndexOf('.') + 1) + " group=" + gid + " node=" + (ni - 1) + "] " + q);
                    for (int i = 0; i < btns.Count; i++)
                    {
                        object b = btns[i];
                        string name = Str(FV(b, "m_strButtonName"));
                        string arg = FV(b, "m_strBArg") as string;
                        string dest = TalkHighlight.DestFirstText(arg);
                        string destShort = dest != null && dest.Length > 40 ? dest.Substring(0, 40) : dest;
                        sb.AppendLine("   opt" + i + (i == correct ? " <== CORRECT" : "") + " " + name +
                                      "  (type=" + FV(b, "m_iButtonType") + " arg=" + arg + ") -> " + destShort);
                    }
                    sb.AppendLine("   rule=" + rule + " correct=" + correct);
                    if (correct >= 0) { qaNodes++; classified++; }
                    else
                    {
                        unc.AppendLine("[group=" + gid + " node=" + (ni - 1) + "] " + q);
                        for (int i = 0; i < btns.Count; i++)
                        {
                            object b = btns[i];
                            unc.AppendLine("   opt" + i + " " + Str(FV(b, "m_strButtonName")) +
                                           " (type=" + FV(b, "m_iButtonType") + " arg=" + FV(b, "m_strBArg") + ") -> " +
                                           TalkHighlight.DestFirstText(FV(b, "m_strBArg") as string));
                        }
                    }
                }
            }
        }

        // Close a test quiz overlay without granting rewards (deactivate its root).
        public static string CloseQuestion()        {
            Type t = Util.Find("Heluo.Wulin.UI.UIQuestion");
            object layer = Util.GetLayer(t);
            if (layer == null) return "no UIQuestion";
            FieldInfo fg = Util.FindField(t, "m_Group");
            if (fg != null)
            {
                GameObject go = Util.ControlGo(fg.GetValue(layer));
                if (go != null) go.SetActive(false);
            }
            Type gg = Util.Find("Heluo.Wulin.GameGlobal");
            if (gg != null)
            {
                FieldInfo fb = Util.FindField(gg, "m_bCFormOpen");
                if (fb != null) fb.SetValue(null, false);
            }
            return "question overlay closed";
        }
    }
}
