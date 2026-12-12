// Util.cs - shared reflection helpers + FULL (non-truncating) value formatting.
//
// Unified from the two mods' former private copies (AnswerHighlight.Util and
// AutoMiniGame's MiniGameUtil/Commands helpers). The game's assemblies are
// decrypted in memory, so reflection over AppDomain assemblies reads live types.
// Formatting is complete (no 8-item cap) so whole databases can be catalogued;
// the filter overload of DescribeFields keeps a sanity cap for `search`.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace WuxiaMod
{
    public static class Util
    {
        public const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
                                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        public const BindingFlags Decl = BindingFlags.Public | BindingFlags.NonPublic |
                                         BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();

        // Find a type by full name, or by short name (case-insensitive suffix match).
        public static Type Find(string name)
        {
            if (name == null) return null;
            Type cached;
            if (typeCache.TryGetValue(name, out cached)) return cached;

            Type found = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { found = a.GetType(name, false); } catch { }
                if (found != null) break;
            }
            if (found == null)
            {
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] ts;
                    try { ts = a.GetTypes(); } catch { continue; }
                    foreach (Type t in ts)
                    {
                        if (t == null) continue;
                        if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) ||
                            (t.FullName != null && t.FullName.EndsWith("." + name, StringComparison.OrdinalIgnoreCase)))
                        { found = t; break; }
                    }
                    if (found != null) break;
                }
            }
            typeCache[name] = found;
            return found;
        }

        public static object GetSingleton(string typeName)
        {
            return GetSingleton(Find(typeName));
        }

        public static object GetSingleton(Type t)
        {
            if (t == null) return null;
            string[] names = new string[] { "Singleton", "Instance", "instance", "singleton", "m_Instance", "s_Instance", "m_instance", "Current" };
            foreach (string n in names)
            {
                PropertyInfo p = t.GetProperty(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (p != null && p.CanRead) { try { object v = p.GetValue(null, null); if (v != null) return v; } catch { } }
                FieldInfo f = t.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (f != null) { try { object v = f.GetValue(null); if (v != null) return v; } catch { } }
            }
            // last resort: any static field whose type is assignable to t
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (t.IsAssignableFrom(f.FieldType)) { try { object v = f.GetValue(null); if (v != null) return v; } catch { } }
            }
            return null;
        }

        static object cachedMgr;
        static Type tUiManager;
        static Type tUiLayer;
        static bool uiLayerChecked;
        static FieldInfo fMgrRoot;
        static FieldInfo fPlayingSmallGame;
        static bool smallGameChecked;
        static Transform cachedUiRoot;
        static float nextUiRootScan;
        static readonly Dictionary<Type, float> uiLayerMissUntil = new Dictionary<Type, float>();
        static int uiLayerMissChildCount = -1;
        static string uiLayerMissScene;

        static bool IsAlive(object o)
        {
            if (o == null) return false;
            UnityEngine.Object uo = o as UnityEngine.Object;
            if (uo != null) return uo != null;
            return !(o is UnityEngine.Object);
        }

        public static object Manager()
        {
            if (IsAlive(cachedMgr)) return cachedMgr;
            if (tUiManager == null) tUiManager = Find("Heluo.Wulin.UIManager");
            cachedMgr = GetSingleton(tUiManager);
            return cachedMgr;
        }

        // Fast cached UI Root Transform (~15 direct cForm* children). Avoids GameObject.Find("UI Root")
        // linear-scanning 65,000+ scene GameObjects in Hangzhou/Chengdu.
        public static Transform UiRootTransform()
        {
            if (cachedUiRoot != null) return cachedUiRoot;
            object mgr = Manager();
            if (mgr != null)
            {
                if (fMgrRoot == null) fMgrRoot = FindField(mgr.GetType(), "root");
                if (fMgrRoot != null)
                {
                    try
                    {
                        Component rootComp = fMgrRoot.GetValue(mgr) as Component;
                        if (rootComp != null) { cachedUiRoot = rootComp.transform; return cachedUiRoot; }
                    }
                    catch { }
                }
            }
            float now = 0f;
            try { now = Time.realtimeSinceStartup; } catch { }
            if (now >= nextUiRootScan)
            {
                nextUiRootScan = now + 1.0f;
                try
                {
                    GameObject go = GameObject.Find("UI Root");
                    if (go != null) cachedUiRoot = go.transform;
                }
                catch { }
            }
            return cachedUiRoot;
        }

        // Find a direct child of UI Root (e.g. "cFormRelay", "cFormDevelop", "cFormSystem") in O(15)
        // instead of GameObject.Find()'s O(65,000) full-scene scan.
        public static GameObject FindUiChild(string name)
        {
            return FindUiChild(name, true);
        }

        public static GameObject FindUiChild(string name, bool activeOnly)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Transform root = UiRootTransform();
            if (root != null)
            {
                Transform child = root.Find(name);
                if (child != null)
                {
                    GameObject go = child.gameObject;
                    if (!activeOnly || go.activeInHierarchy) return go;
                    return null;
                }
                return null;
            }
            return null;
        }

        static bool IsUiLayerType(Type t)
        {
            if (t == null) return false;
            if (!uiLayerChecked)
            {
                tUiLayer = Find("Heluo.Wulin.UILayer");
                uiLayerChecked = true;
            }
            return tUiLayer != null && tUiLayer.IsAssignableFrom(t);
        }

        static bool IsSmallGameActive()
        {
            if (!smallGameChecked)
            {
                Type gg = Find("Heluo.Wulin.GameGlobal");
                if (gg != null) fPlayingSmallGame = FindField(gg, "m_bPlayingSmallGame");
                smallGameChecked = true;
            }
            if (fPlayingSmallGame == null) return false;
            try { return (bool)fPlayingSmallGame.GetValue(null); } catch { return false; }
        }

        // UIManager is Dictionary<Type, UILayer>; some layers keep a null entry
        // (UIAlchemy) or live as a nested child under UI Root (UIPuzzleGame).
        // For UILayer types we NEVER fall back to a full-scene FindObjectOfType scan,
        // because in big maps (Hangzhou: 65,540 GameObjects) a single miss costs ~15-20ms!
        public static object GetLayer(Type layerType)
        {
            if (layerType == null) return null;
            object mgr = Manager();
            IDictionary d = mgr as IDictionary;
            bool inDict = false;
            if (d != null && d.Contains(layerType))
            {
                inDict = true;
                object v = d[layerType];
                if (IsAlive(v)) return v;
            }

            if (IsUiLayerType(layerType))
            {
                Transform root = UiRootTransform();
                if (root != null)
                {
                    int n = root.childCount;
                    string sc = "";
                    try { sc = Application.loadedLevelName ?? ""; } catch { }
                    if (n != uiLayerMissChildCount || sc != uiLayerMissScene)
                    {
                        uiLayerMissUntil.Clear();
                        uiLayerMissChildCount = n;
                        uiLayerMissScene = sc;
                    }
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { }
                    float until;
                    if (!inDict && uiLayerMissUntil.TryGetValue(layerType, out until) && now < until)
                        return null;

                    for (int i = 0; i < n; i++)
                    {
                        Transform c = root.GetChild(i);
                        if (c == null) continue;
                        Component comp = c.GetComponent(layerType);
                        if (comp != null) return comp;
                    }
                    // Nested UILayer fallback (e.g. UIPuzzleGame / UIAlchemy) scoped strictly to UI Root
                    if (inDict || IsSmallGameActive())
                    {
                        try
                        {
                            Component nested = root.GetComponentInChildren(layerType);
                            if (nested != null) return nested;
                        }
                        catch { }
                    }
                    if (!inDict) uiLayerMissUntil[layerType] = now + 0.5f;
                }
                return null;
            }

            object single = GetSingleton(layerType);
            if (IsAlive(single)) return single;
            try { return UnityEngine.Object.FindObjectOfType(layerType); } catch { return null; }
        }

        public static object ResolveTarget(string typeName)
        {
            Type t = Find(typeName);
            if (t == null) return null;
            if (typeof(Component).IsAssignableFrom(t) || typeof(GameObject).IsAssignableFrom(t))
            {
                object layer = GetLayer(t);
                if (layer != null) return layer;
                return UnityEngine.Object.FindObjectOfType(t);
            }
            return GetSingleton(t);
        }

        public static FieldInfo FindField(Type t, string name)
        {
            for (Type cur = t; cur != null && cur != typeof(object); cur = cur.BaseType)
            {
                FieldInfo f = cur.GetField(name, Decl);
                if (f != null) return f;
            }
            return null;
        }

        public static MethodInfo MethodByArity(Type t, string name, int argc)
        {
            if (t == null) return null;
            foreach (MethodInfo m in t.GetMethods(All))
            {
                if (m.Name != name) continue;
                if (m.GetParameters().Length == argc) return m;
            }
            return null;
        }

        // NGUI controls expose a GameObject property; Unity components have .gameObject.
        public static GameObject ControlGo(object control)
        {
            if (control == null) return null;
            PropertyInfo p = control.GetType().GetProperty("GameObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) { try { return p.GetValue(control, null) as GameObject; } catch { } }
            MethodInfo m = control.GetType().GetMethod("get_GameObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (m != null) { try { return m.Invoke(control, null) as GameObject; } catch { } }
            Component c = control as Component;
            if (c != null) return c.gameObject;
            return null;
        }

        // ---- full formatting (no 8-item cap) ----
        public static string Format(object v)
        {
            return Format(v, 3);
        }

        public static string Format(object v, int depth)
        {
            if (v == null) return "null";
            if (v is string) return "\"" + v + "\"";
            UnityEngine.Object uo = v as UnityEngine.Object;
            if (uo != null)
            {
                if (uo == null) return "<destroyed " + v.GetType().Name + ">";
                string extra = "";
                Component comp = v as Component;
                if (comp != null && comp.gameObject != null && !comp.gameObject.activeSelf) extra = "[inactive]";
                return v.GetType().Name + "(" + uo.name + ")" + extra;
            }
            if (depth <= 0) return v.GetType().Name + "{...}";
            IDictionary dd = v as IDictionary;
            if (dd != null)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(v.GetType().Name).Append("[").Append(dd.Count).Append("] {");
                int i = 0;
                foreach (DictionaryEntry e in dd)
                {
                    if (i++ > 0) sb.Append(", ");
                    sb.Append(Format(e.Key, depth - 1)).Append("=").Append(Format(e.Value, depth - 1));
                    if (i > 4000) { sb.Append(", ..."); break; }
                }
                sb.Append("}");
                return sb.ToString();
            }
            ICollection c = v as ICollection;
            if (c != null)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(v.GetType().Name).Append("[").Append(c.Count).Append("] {");
                int i = 0;
                foreach (object o in c)
                {
                    if (i++ > 0) sb.Append(", ");
                    sb.Append(Format(o, depth - 1));
                    if (i > 4000) { sb.Append(", ..."); break; }
                }
                sb.Append("}");
                return sb.ToString();
            }
            IFormattable fmt = v as IFormattable;
            if (fmt != null) return fmt.ToString(null, CultureInfo.InvariantCulture);
            return v.ToString();
        }

        // describe every field of an instance (walking base types), full values
        public static string DescribeFields(object inst, int depth)
        {
            if (inst == null) return "(null)\n";
            StringBuilder sb = new StringBuilder();
            Type t = inst.GetType();
            Stack<Type> chain = new Stack<Type>();
            for (Type cur = t; cur != null && cur != typeof(object); cur = cur.BaseType) chain.Push(cur);
            while (chain.Count > 0)
            {
                Type level = chain.Pop();
                FieldInfo[] fs;
                try { fs = level.GetFields(Decl); } catch { continue; }
                foreach (FieldInfo f in fs)
                {
                    string v;
                    try { v = Format(f.GetValue(inst), depth); }
                    catch (Exception e) { v = "<" + e.GetType().Name + ">"; }
                    sb.Append("  ").Append(level.Name).Append(".").Append(f.Name)
                      .Append(" (").Append(f.FieldType.Name).Append(") = ").AppendLine(v);
                }
            }
            return sb.ToString();
        }

        // filtered variant for `search <Type> <substr>` (keeps a sanity cap)
        public static string DescribeFields(object inst, string filter)
        {
            if (inst == null) return "(null)\n";
            StringBuilder sb = new StringBuilder();
            Type t = inst.GetType();
            Stack<Type> chain = new Stack<Type>();
            for (Type cur = t; cur != null && cur != typeof(object); cur = cur.BaseType) chain.Push(cur);

            int shown = 0;
            while (chain.Count > 0)
            {
                Type level = chain.Pop();
                FieldInfo[] fs;
                try { fs = level.GetFields(Decl); } catch { continue; }
                foreach (FieldInfo f in fs)
                {
                    if (filter != null && filter.Length > 0 &&
                        f.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 && !f.Name.StartsWith("m_"))
                        continue;
                    string v;
                    try { v = Format(f.GetValue(inst)); }
                    catch (Exception e) { v = "<" + e.GetType().Name + ">"; }
                    sb.AppendLine("  " + level.Name + "." + f.Name + " (" + f.FieldType.Name + ") = " + v);
                    shown++;
                    if (shown > 250) { sb.AppendLine("  ..."); return sb.ToString(); }
                }
            }
            return sb.ToString();
        }

        public static string Members(string typeName)
        {
            Type t = Find(typeName);
            if (t == null) return "type not found: " + typeName;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("type " + t.FullName + " : " + (t.BaseType != null ? t.BaseType.FullName : "?"));
            sb.AppendLine("-- fields --");
            foreach (FieldInfo f in t.GetFields(Decl))
                sb.AppendLine("  " + (f.IsStatic ? "static " : "") + f.FieldType.Name + " " + f.Name);
            sb.AppendLine("-- properties --");
            foreach (PropertyInfo pr in t.GetProperties(Decl))
                sb.AppendLine("  " + pr.PropertyType.Name + " " + pr.Name);
            sb.AppendLine("-- methods --");
            foreach (MethodInfo m in t.GetMethods(Decl))
            {
                if (m.IsSpecialName) continue;
                StringBuilder ps = new StringBuilder();
                foreach (ParameterInfo pi in m.GetParameters())
                {
                    if (ps.Length > 0) ps.Append(", ");
                    ps.Append(pi.ParameterType.Name).Append(' ').Append(pi.Name);
                }
                sb.AppendLine("  " + m.ReturnType.Name + " " + m.Name + "(" + ps + ")");
            }
            return sb.ToString();
        }

        public static object ConvertTo(Type t, string s)
        {
            if (t == typeof(string)) return s;
            if (t == typeof(int)) return int.Parse(s, CultureInfo.InvariantCulture);
            if (t == typeof(uint)) return uint.Parse(s, CultureInfo.InvariantCulture);
            if (t == typeof(float)) return float.Parse(s, CultureInfo.InvariantCulture);
            if (t == typeof(double)) return double.Parse(s, CultureInfo.InvariantCulture);
            if (t == typeof(long)) return long.Parse(s, CultureInfo.InvariantCulture);
            if (t == typeof(bool)) return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
            if (t.IsEnum) return Enum.Parse(t, s, true);
            if (s == "null") return null;
            return Convert.ChangeType(s, t, CultureInfo.InvariantCulture);
        }

        public static string[] SplitArgs(string line)
        {
            List<string> outp = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool quoted = false;
            foreach (char c in line)
            {
                if (c == '"') { quoted = !quoted; continue; }
                if (!quoted && (c == ' ' || c == '\t' || c == '\r' || c == '\n'))
                {
                    if (cur.Length > 0) { outp.Add(cur.ToString()); cur.Length = 0; }
                    continue;
                }
                cur.Append(c);
            }
            if (cur.Length > 0) outp.Add(cur.ToString());
            return outp.ToArray();
        }

        // ---- analysis output (per-mod analysis\ directory) ----
        public static string AnalysisDir { get { return Path.Combine(Mod.Root, "analysis"); } }

        public static void WriteAnalysis(string name, string text)
        {
            Directory.CreateDirectory(AnalysisDir);
            File.WriteAllText(Path.Combine(AnalysisDir, Sanitize(name)), text, Encoding.UTF8);
        }

        public static string Sanitize(string name)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            foreach (char c in name) sb.Append(Array.IndexOf(bad, c) >= 0 ? '_' : c);
            return sb.ToString();
        }
    }
}
