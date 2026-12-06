// ReplCore.cs - the shared in-game REPL command set (reflection / IL / scene / UI).
//
// Every mod's REPL dispatcher forwards here. A mod registers its own commands via
//   ReplCore.Extension = delegate(string[] p) { ... return null to fall through ... }
//   ReplCore.ExtraHelp = "mod-specific help lines"
// so `help` lists common + mod commands and unknown commands reach the common set.
// All output goes through the per-mod logs\repl.txt channel (see Runner).
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace WuxiaMod
{
    public static class ReplCore
    {
        // Mod-specific command table; return null for "not mine, try common".
        public static Func<string[], string> Extension;
        public static string ExtraHelp = "";

        public static string Execute(string line)
        {
            string[] p = Util.SplitArgs(line);
            if (p.Length == 0) return "empty";

            if (Extension != null)
            {
                string r = Extension(p);
                if (r != null) return r;
            }

            string cmd = p[0].ToLowerInvariant();
            switch (cmd)
            {
                case "help": return Help();
                case "scene": return SceneInfo();
                case "types": return Types(p.Length > 1 ? p[1] : "");
                case "members": return p.Length > 1 ? Util.Members(p[1]) : "usage: members <Type>";
                case "ui": return UiList();
                case "fields": return p.Length > 1 ? Fields(p[1]) : "usage: fields <Type>";
                case "dump": return p.Length > 1 ? Dump(p[1]) : "usage: dump <Type>";
                case "get": return p.Length > 2 ? GetValue(p[1], p[2]) : "usage: get <Type> <field>";
                case "set": return p.Length > 2 ? SetValue(p[1], p[2], p.Length > 3 ? p[3] : "") : "usage: set <Type> <field> <val>";
                case "call": return CallMethod(p);
                case "search": return p.Length > 1 ? SearchFields(p[1], p.Length > 2 ? p[2] : "") : "usage: search <Type> <substr>";
                case "objects": return Objects(p.Length > 1 ? p[1] : "");
                case "openui": return p.Length > 1 ? OpenUi(p[1]) : "usage: openui <Type>";
                case "shot": return Screenshot(p.Length > 1 ? p[1] : "shots/game.png");
                case "tree": return TreeCommand(p);
                case "il": return IlCommand(p);
                case "ilfile": return IlCommand(p);
                case "ilall": return IlAllCommand(p);
                case "health": return Health.Report();
                case "errors": return Errors.Recent(p.Length > 1 ? int.Parse(p[1]) : 10);
                case "selftest": return SelfTest();
                case "reload": return ReloadConfig();
                case "gate": return GateInfo();
                case "textures": return Textures(p.Length > 1 ? p[1] : "", p.Length > 2 ? int.Parse(p[2]) : 200);
                case "savetex": return SaveTex(p);
                case "fonts": return Fonts();
                case "atlas": return AtlasCommand(p);
                case "log": return ReadLog(p.Length > 1 ? p[1] : "logs/mod.log", p.Length > 2 ? int.Parse(p[2]) : 40);
                default: return "unknown: " + cmd + "  (try: help)";
            }
        }

        public static string Help()
        {
            string common = string.Join("\n", new string[] {
                "scene                     - active scene + build index",
                "types <substr>            - list type full names containing substr",
                "members <Type>            - list members of a type",
                "ui                        - list UIManager dictionary (Type -> layer)",
                "fields <Type>             - dump all fields (with values) of the live instance",
                "dump <Type>               - fields + properties with values",
                "get <Type> <field>        - read a field",
                "set <Type> <field> <val>  - write a field (int/float/bool/string)",
                "call <Type> <method> [args...] - invoke a method",
                "search <Type> <substr>    - find fields whose name contains substr",
                "objects [substr]          - list GameObjects (incl. inactive)",
                "tree <name> [depth]       - dump a GameObject hierarchy",
                "openui <Type>             - UIManager.Get<T>()",
                "shot [path]               - screenshot (written at end of frame)",
                "il/ilfile <Type> <Method> - disassemble (ilfile writes logs\\il-*.txt)",
                "ilall <Type>              - disassemble every method (logs\\ilall-*.txt)",
                "health                    - mod/runner health + native status",
                "errors [n]                - last n captured exceptions with stacks (default 10)",
                "selftest                  - in-game verification suite (PASS/WARN/FAIL)",
                "reload                    - re-run this mod's Configure (hot config reload)",
                "gate                      - manager gate state (enabled/disabled in manager.txt)",
                "textures [substr] [limit] - list loaded Texture2D (name/size/format/readable)",
                "savetex <name> <path>     - export a loaded texture to PNG (RT fallback if non-readable)",
                "fonts                     - list loaded Font assets (dynamic/bitmap, size)",
                "atlas [name]              - list UI atlases, or dump one atlas's sprite rects",
                "log [path] [lines]        - tail a log file",
            });
            if (ExtraHelp != null && ExtraHelp.Length > 0) return common + "\n" + ExtraHelp;
            return common;
        }

        // ---------------------------------------------------------------- basic

        static string SceneInfo()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("scene = " + Application.loadedLevelName + "  index=" + Application.loadedLevel);
            sb.AppendLine("unity=" + Application.unityVersion + " screen=" + Screen.width + "x" + Screen.height);
            GameObject[] roots = UnityEngine.Object.FindObjectsOfType<GameObject>();
            sb.AppendLine("GameObjects loaded = " + roots.Length);
            return sb.ToString();
        }

        static string Types(string substr)
        {
            List<string> hits = new List<string>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] ts;
                try { ts = a.GetTypes(); } catch { continue; }
                foreach (Type t in ts)
                {
                    if (t == null) continue;
                    string n = t.FullName ?? t.Name;
                    if (substr.Length == 0 || n.IndexOf(substr, StringComparison.OrdinalIgnoreCase) >= 0)
                        hits.Add(n);
                }
            }
            hits.Sort(StringComparer.OrdinalIgnoreCase);
            if (hits.Count > 600) { hits.RemoveRange(600, hits.Count - 600); hits.Add("... truncated"); }
            return string.Join("\n", hits.ToArray());
        }

        // ---------------------------------------------------------------- UIManager

        static string UiList()
        {
            object mgr = Util.Manager();
            if (mgr == null) return "UIManager singleton not found";
            IDictionary d = mgr as IDictionary;
            if (d == null) return "UIManager is not a dictionary (it is " + mgr.GetType().FullName + ")";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("UIManager entries = " + d.Count);
            foreach (DictionaryEntry e in d)
            {
                object layer = e.Value;
                string state = "?";
                Component comp0 = layer as Component;
                if (comp0 != null)
                {
                    GameObject g = comp0.gameObject;
                    state = (g != null && g.activeSelf ? "active" : "inactive") +
                            (g != null ? " name=" + g.name : "");
                }
                sb.AppendLine("  " + ((Type)e.Key).FullName + "  ->  " + (layer == null ? "null" : layer.GetType().Name + "  " + state));
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- fields

        static string Fields(string typeName)
        {
            object inst = Util.ResolveTarget(typeName);
            if (inst == null) return "no live instance for " + typeName;
            return "instance: " + inst.GetType().FullName + "\n" + Util.DescribeFields(inst, 3);
        }

        static string Dump(string typeName)
        {
            object inst = Util.ResolveTarget(typeName);
            if (inst == null) return "no live instance for " + typeName;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("instance: " + inst.GetType().FullName);
            sb.Append(Util.DescribeFields(inst, 3));
            sb.AppendLine("-- properties --");
            Type t = inst.GetType();
            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                string v;
                try { v = p.CanRead ? Util.Format(p.GetValue(inst, null)) : "(write-only)"; }
                catch (Exception e) { v = "<" + e.GetType().Name + ">"; }
                sb.AppendLine("  " + p.PropertyType.Name + " " + p.Name + " = " + v);
            }
            return sb.ToString();
        }

        static string SearchFields(string typeName, string substr)
        {
            object inst = Util.ResolveTarget(typeName);
            if (inst == null) return "no live instance for " + typeName;
            return Util.DescribeFields(inst, substr);
        }

        static string GetValue(string typeName, string fieldName)
        {
            object inst = Util.ResolveTarget(typeName);
            if (inst == null) return "no live instance for " + typeName;
            FieldInfo f = Util.FindField(inst.GetType(), fieldName);
            if (f == null) return "field not found: " + fieldName;
            return f.Name + " = " + Util.Format(f.GetValue(inst));
        }

        static string SetValue(string typeName, string fieldName, string value)
        {
            Type t = Util.Find(typeName);
            if (t == null) return "type not found: " + typeName;
            object inst = Util.ResolveTarget(typeName);
            FieldInfo f = Util.FindField(t, fieldName);
            if (f == null) return "field not found: " + fieldName;
            if (inst == null && !f.IsStatic) return "no live instance for " + typeName;
            object converted = Util.ConvertTo(f.FieldType, value);
            f.SetValue(inst, converted);   // null instance is fine for a static field
            return f.Name + " := " + Util.Format(f.GetValue(inst));
        }

        static string CallMethod(string[] p)
        {
            if (p.Length < 3) return "usage: call <Type> <method> [args...]";
            string typeName = p[1];
            string methodName = p[2];
            object inst = Util.ResolveTarget(typeName);
            if (inst == null) return "no live instance for " + typeName;

            string[] raw = new string[Math.Max(0, p.Length - 3)];
            Array.Copy(p, 3, raw, 0, raw.Length);

            MethodInfo best = null;
            object[] args = null;
            foreach (MethodInfo m in inst.GetType().GetMethods(Util.All))
            {
                if (m.Name != methodName) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length != raw.Length) continue;
                object[] conv = new object[ps.Length];
                bool ok = true;
                for (int i = 0; i < ps.Length; i++)
                {
                    try { conv[i] = raw[i] == "null" && !ps[i].ParameterType.IsValueType ? null : Util.ConvertTo(ps[i].ParameterType, raw[i]); }
                    catch { ok = false; break; }
                }
                if (!ok) continue;
                best = m; args = conv; break;
            }
            if (best == null) return "no overload of " + methodName + " with " + raw.Length + " args";

            object result = best.Invoke(inst, args);
            return methodName + "() -> " + Util.Format(result);
        }

        // ---------------------------------------------------------------- diagnostics

        // The game captures its own frame, so z-order never hides what it renders.
        static string Screenshot(string path)
        {
            string full = path;
            if (!Path.IsPathRooted(full)) full = Path.Combine(Mod.Root, path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            try
            {
                Application.CaptureScreenshot(full);
                return "CaptureScreenshot queued: " + full + " (written at end of frame)";
            }
            catch (Exception e)
            {
                return "CaptureScreenshot failed: " + e.GetType().Name + " " + e.Message;
            }
        }

        static string ReadLog(string path, int lines)
        {
            string full = Path.IsPathRooted(path) ? path : Path.Combine(Mod.Root, path);
            if (!File.Exists(full)) return "no such file: " + full;
            string[] all = File.ReadAllLines(full);
            int start = Math.Max(0, all.Length - lines);
            StringBuilder sb = new StringBuilder();
            for (int i = start; i < all.Length; i++) sb.AppendLine(all[i]);
            return full + " (last " + (all.Length - start) + " of " + all.Length + " lines)\n" + sb;
        }

        // ---------------------------------------------------------------- IL

        static string IlCommand(string[] p)
        {
            if (p.Length < 3) return "usage: il <Type> <Method> | ilfile <Type> <Method>";
            Type t = Util.Find(p[1]);
            if (t == null) return "type not found: " + p[1];
            string text = IlDump.Dump(t, p[2]);
            if (p[0].ToLowerInvariant() == "ilfile")
            {
                string dir = Path.Combine(Mod.Root, "logs");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "il-" + t.Name + "-" + p[2] + ".txt");
                File.WriteAllText(file, text, Encoding.UTF8);
                return "wrote " + file + " (" + text.Length + " chars)";
            }
            return text;
        }

        static string IlAllCommand(string[] p)
        {
            if (p.Length < 2) return "usage: ilall <Type>";
            Type t = Util.Find(p[1]);
            if (t == null) return "type not found: " + p[1];
            string text = IlDump.DumpAll(t);
            string dir = Path.Combine(Mod.Root, "logs");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "ilall-" + t.Name + ".txt");
            File.WriteAllText(file, text, Encoding.UTF8);
            return "wrote " + file + " (" + text.Length + " chars)";
        }

        // ---------------------------------------------------------------- self test

        // In-game verification suite: proves the capabilities every mod relies on
        // actually work in the live process (reflection surface, IL bytes, logging,
        // config, REPL channel). WARN = environment-dependent, FAIL = broken core.
        static string SelfTest()
        {
            StringBuilder sb = new StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("selftest mod=" + Mod.Name + " " + DateTime.Now.ToString("HH:mm:ss"));

            // 1. game assemblies visible (decrypted in memory)
            int gameTypes = 0;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = "";
                try { n = a.GetName().Name; } catch { continue; }
                if (n != "Assembly-CSharp") continue;
                try { gameTypes += a.GetTypes().Length; } catch { }
            }
            Check(sb, ref pass, ref warn, ref fail, "reflection: Assembly-CSharp types visible", gameTypes > 0, "count=" + gameTypes, false);

            // 2. UIManager type + singleton (singleton may legitimately be null very early)
            Type um = Util.Find("Heluo.Wulin.UIManager");
            Check(sb, ref pass, ref warn, ref fail, "UIManager type found", um != null, um != null ? um.FullName : "missing", false);
            object mgr = Util.Manager();
            Check(sb, ref pass, ref warn, ref fail, "UIManager singleton live", mgr != null, mgr != null ? "ok" : "null (too early in boot?)", true);

            // 3. scene readable
            string scene = null;
            try { scene = Application.loadedLevelName; } catch { }
            Check(sb, ref pass, ref warn, ref fail, "scene readable", scene != null, "scene=" + scene, false);

            // 4. IL disassembly of a known game method returns real opcodes
            string il = null;
            Type t = Util.Find("TextParser");
            if (t != null) il = IlDump.Dump(t, "ChangeColor");
            if (il == null || il.IndexOf("IL_") < 0)
            {
                t = Util.Find("Heluo.Wulin.Game");
                if (t != null) il = IlDump.Dump(t, "LoadScene");
            }
            bool ilOk = il != null && il.IndexOf("IL_") >= 0;
            Check(sb, ref pass, ref warn, ref fail, "IL dump yields real opcodes", ilOk, ilOk ? "IL_ present" : "no IL from TextParser.ChangeColor / Game.LoadScene", false);

            // 5. log channel writable
            bool logOk = false;
            try
            {
                Log.Line("selftest log probe " + DateTime.Now.ToString("HH:mm:ss.fff"));
                logOk = File.Exists(Path.Combine(Mod.LogDir, "mod.log"));
            }
            catch { }
            Check(sb, ref pass, ref warn, ref fail, "log channel writable", logOk, "logs\\mod.log", false);

            // 6. config present (mods write a default on first run)
            Check(sb, ref pass, ref warn, ref fail, "config.txt present", File.Exists(Path.Combine(Mod.Root, "config.txt")), Mod.Root, true);

            // 7. runner object alive
            GameObject go = null;
            try { go = GameObject.Find(Mod.Name + "Mod"); } catch { }
            Check(sb, ref pass, ref warn, ref fail, "runner GameObject active", go != null && go.activeInHierarchy, Mod.Name + "Mod", false);

            // 8. REPL channel: this reply itself proves it
            Check(sb, ref pass, ref warn, ref fail, "REPL channel alive", true, "this reply", false);

            sb.AppendLine("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static void Check(StringBuilder sb, ref int pass, ref int warn, ref int fail,
                          string name, bool ok, string detail, bool warnOnly)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else if (warnOnly) { warn++; sb.AppendLine("[WARN] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }

        // ---------------------------------------------------------------- manager support

        // Hot config reload: re-run the mod's own Configure hook (re-reads config.txt).
        // The ModManager normally invokes this cross-assembly via ModEntry.Hooks;
        // the REPL command is the manual/fallback channel.
        static string ReloadConfig()
        {
            if (ModEntry.Hooks == null || ModEntry.Hooks.Configure == null)
                return "no Configure hook registered";
            try
            {
                ModEntry.Hooks.Configure();
                Log.Line("config reloaded via REPL");
                return "config reloaded (" + Mod.Name + ")";
            }
            catch (Exception e)
            {
                Errors.Record("reload", e);
                return "reload failed: " + e.GetType().Name + ": " + e.Message;
            }
        }

        static string GateInfo()
        {
            try
            {
                string modsDir = Directory.GetParent(Mod.Root).FullName;
                ModState s = ManagerState.Get(modsDir, Mod.Name);
                return "gate: " + (s.Enabled ? "ENABLED" : "DISABLED") +
                       "  priority=" + s.Priority + "  (manager.txt)";
            }
            catch (Exception e) { return "gate read failed: " + e.GetType().Name + ": " + e.Message; }
        }

        // ---------------------------------------------------------------- asset inspection
        // Texture/font/atlas inspection for UI work: assets live decrypted in memory
        // (the .pk bundles on disk are encrypted), so reflection is the only reader.

        static string Textures(string substr, int limit)
        {
            UnityEngine.Object[] all;
            try { all = Resources.FindObjectsOfTypeAll(typeof(Texture2D)); }
            catch (Exception e) { return "FindObjectsOfTypeAll failed: " + e.GetType().Name; }
            List<string> hits = new List<string>();
            int total = 0;
            foreach (UnityEngine.Object o in all)
            {
                Texture2D t = o as Texture2D;
                if (t == null) continue;
                total++;
                string n = t.name ?? "";
                if (substr.Length > 0 && n.IndexOf(substr, StringComparison.OrdinalIgnoreCase) < 0) continue;
                hits.Add(n + "  " + t.width + "x" + t.height + "  " + t.format +
                         "  mip=" + t.mipmapCount + "  readable=" + IsReadable(t));
            }
            hits.Sort(StringComparer.OrdinalIgnoreCase);
            if (hits.Count > limit) { hits.RemoveRange(limit, hits.Count - limit); hits.Add("... truncated"); }
            return "Texture2D loaded total=" + total + ", matching=" + hits.Count + "\n" + string.Join("\n", hits.ToArray());
        }

        // Unity 4.x has no public isReadable; read the private m_IsReadable field.
        static bool IsReadable(Texture2D t)
        {
            FieldInfo f = Util.FindField(t.GetType(), "m_IsReadable");
            if (f != null) { try { return (bool)f.GetValue(t); } catch { } }
            return false;
        }

        static string SaveTex(string[] p)
        {
            if (p.Length < 3) return "usage: savetex <textureName> <path.png>";
            UnityEngine.Object[] all;
            try { all = Resources.FindObjectsOfTypeAll(typeof(Texture2D)); }
            catch (Exception e) { return "FindObjectsOfTypeAll failed: " + e.GetType().Name; }
            Texture2D tex = null;
            foreach (UnityEngine.Object o in all)
            {
                Texture2D t = o as Texture2D;
                if (t != null && string.Equals(t.name, p[1], StringComparison.OrdinalIgnoreCase)) { tex = t; break; }
            }
            if (tex == null) return "texture not found: " + p[1];

            string full = p[2];
            if (!Path.IsPathRooted(full)) full = Path.Combine(Mod.Root, full);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            byte[] png;
            bool viaRt = false;
            if (IsReadable(tex))
            {
                png = tex.EncodeToPNG();
            }
            else
            {
                // non-readable GPU texture: blit through a temporary RenderTexture
                viaRt = true;
                RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                RenderTexture prev = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                Texture2D tmp = new Texture2D(tex.width, tex.height, TextureFormat.ARGB32, false);
                tmp.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                tmp.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                png = tmp.EncodeToPNG();
                UnityEngine.Object.Destroy(tmp);
            }
            File.WriteAllBytes(full, png);
            return "wrote " + full + " (" + png.Length + " bytes, " + tex.width + "x" + tex.height +
                   ", readable=" + IsReadable(tex) + (viaRt ? ", via RenderTexture blit" : "") + ")";
        }

        static string Fonts()
        {
            UnityEngine.Object[] all;
            try { all = Resources.FindObjectsOfTypeAll(typeof(Font)); }
            catch (Exception e) { return "FindObjectsOfTypeAll failed: " + e.GetType().Name; }
            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (UnityEngine.Object o in all)
            {
                Font f = o as Font;
                if (f == null) continue;
                n++;
                string tex = "";
                try { if (f.material != null && f.material.mainTexture != null) tex = " tex=" + f.material.mainTexture.name; } catch { }
                sb.AppendLine(f.name + "  dynamic=" + f.dynamic + "  fontSize=" + f.fontSize + tex);
            }
            return "Font assets loaded = " + n + "\n" + sb;
        }

        // NGUI lives in Assembly-CSharp (encrypted on disk), so atlas inspection is
        // pure reflection: no compile-time reference to NGUI types.
        static string AtlasCommand(string[] p)
        {
            Type atlasType = Util.Find("UIAtlas");
            if (atlasType == null) return "UIAtlas type not found (NGUI not loaded?)";
            UnityEngine.Object[] all;
            try { all = Resources.FindObjectsOfTypeAll(atlasType); }
            catch (Exception e) { return "FindObjectsOfTypeAll failed: " + e.GetType().Name; }
            PropertyInfo texProp = atlasType.GetProperty("texture", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo spritesField = Util.FindField(atlasType, "mSprites");

            if (p.Length < 2)
            {
                StringBuilder sb = new StringBuilder();
                int n = 0;
                foreach (UnityEngine.Object o in all)
                {
                    if (o == null) continue;
                    n++;
                    int count = -1;
                    try { IList l = spritesField != null ? spritesField.GetValue(o) as IList : null; if (l != null) count = l.Count; } catch { }
                    string tex = "";
                    try
                    {
                        Texture2D t = texProp != null ? texProp.GetValue(o, null) as Texture2D : null;
                        if (t != null) tex = t.name + " " + t.width + "x" + t.height;
                    }
                    catch { }
                    sb.AppendLine(o.name + "  sprites=" + count + "  tex=" + tex);
                }
                return "UIAtlas loaded = " + n + "\n" + sb;
            }

            object atlas = null;
            foreach (UnityEngine.Object o in all)
            {
                if (o != null && string.Equals(o.name, p[1], StringComparison.OrdinalIgnoreCase)) { atlas = o; break; }
            }
            if (atlas == null) return "atlas not found: " + p[1];
            IList sprites = spritesField != null ? spritesField.GetValue(atlas) as IList : null;
            if (sprites == null) return "mSprites is null on " + p[1];
            StringBuilder sb2 = new StringBuilder();
            sb2.AppendLine("atlas " + p[1] + "  sprites=" + sprites.Count);
            int shown = 0;
            foreach (object s in sprites)
            {
                if (s == null) continue;
                Type st = s.GetType();
                string name = Convert.ToString(Util.FindField(st, "name").GetValue(s));
                int x = (int)Util.FindField(st, "x").GetValue(s);
                int y = (int)Util.FindField(st, "y").GetValue(s);
                int w = (int)Util.FindField(st, "width").GetValue(s);
                int h = (int)Util.FindField(st, "height").GetValue(s);
                sb2.AppendLine("  " + name + "  rect=" + x + "," + y + "," + w + "," + h);
                if (++shown >= 400) { sb2.AppendLine("  ... truncated"); break; }
            }
            return sb2.ToString();
        }

        // ---------------------------------------------------------------- GameObjects

        // "tree <name with spaces> [depth]" - the depth is the last token when numeric
        static string TreeCommand(string[] p)
        {
            if (p.Length < 2) return "usage: tree <name> [depth]";
            int depth = 3;
            int last = p.Length - 1;
            int parsed;
            if (last >= 2 && int.TryParse(p[last], out parsed)) { depth = parsed; last--; }
            StringBuilder name = new StringBuilder();
            for (int i = 1; i <= last; i++)
            {
                if (name.Length > 0) name.Append(' ');
                name.Append(p[i]);
            }
            return Tree(name.ToString(), depth);
        }

        // dump a GameObject hierarchy (finds the object even when inactive)
        static string Tree(string name, int maxDepth)
        {
            UnityEngine.Object[] all;
            try { all = Resources.FindObjectsOfTypeAll(typeof(GameObject)); }
            catch (Exception e) { return "enumeration failed: " + e.GetType().Name; }

            GameObject root = null;
            foreach (UnityEngine.Object o in all)
            {
                GameObject g = o as GameObject;
                if (g == null) continue;
                if (string.Equals(g.name, name, StringComparison.OrdinalIgnoreCase)) { root = g; break; }
            }
            if (root == null)
            {
                foreach (UnityEngine.Object o in all)
                {
                    GameObject g = o as GameObject;
                    if (g != null && g.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) { root = g; break; }
                }
            }
            if (root == null) return "no GameObject matching '" + name + "'";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("root: " + root.name + " active=" + root.activeInHierarchy + " children=" + root.transform.childCount);
            Walk(root.transform, 0, maxDepth, sb);
            return sb.ToString();
        }

        static void Walk(Transform t, int depth, int maxDepth, StringBuilder sb)
        {
            if (depth > maxDepth) return;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform c = t.GetChild(i);
                sb.Append(new string(' ', depth * 2));
                sb.Append("- ").Append(c.name);
                if (!c.gameObject.activeSelf) sb.Append("  [inactive]");
                sb.AppendLine();
                Walk(c, depth + 1, maxDepth, sb);
            }
        }

        static string Objects(string substr)
        {
            UnityEngine.Object[] all;
            try { all = Resources.FindObjectsOfTypeAll(typeof(GameObject)); }
            catch (Exception e) { return "FindObjectsOfTypeAll failed: " + e.GetType().Name; }

            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (UnityEngine.Object o in all)
            {
                GameObject g = o as GameObject;
                if (g == null) continue;
                if (substr.Length > 0 && g.name.IndexOf(substr, StringComparison.OrdinalIgnoreCase) < 0) continue;
                sb.AppendLine("  " + g.name + "   activeSelf=" + g.activeSelf +
                              " activeInHierarchy=" + g.activeInHierarchy +
                              " children=" + g.transform.childCount);
                if (++n >= 200) { sb.AppendLine("  ..."); break; }
            }
            return "objects matching '" + substr + "' = " + n + "\n" + sb;
        }

        // UIManager.Get<T>() is generic: close it over the requested layer type.
        static string OpenUi(string typeName)
        {
            Type layerType = Util.Find(typeName);
            if (layerType == null) return "type not found: " + typeName;
            object mgr = Util.Manager();
            if (mgr == null) return "UIManager.Singleton is null";

            MethodInfo generic = null;
            foreach (MethodInfo m in mgr.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (m.Name == "Get" && m.IsGenericMethodDefinition) { generic = m; break; }
            }
            if (generic == null) return "UIManager.Get<T> not found";

            object layer;
            try
            {
                MethodInfo closed = generic.MakeGenericMethod(layerType);
                layer = closed.Invoke(mgr, null);
            }
            catch (Exception e)
            {
                Exception inner = e.InnerException ?? e;
                return "Get<" + layerType.Name + "> threw " + inner.GetType().Name + ": " + inner.Message;
            }
            if (layer == null) return "Get<" + layerType.Name + "> returned null";

            Component comp = layer as Component;
            string state = comp != null && comp.gameObject != null
                ? ("go=" + comp.gameObject.name + " active=" + comp.gameObject.activeInHierarchy)
                : "not a Component";
            return "Get<" + layerType.Name + "> -> " + layer.GetType().FullName + "  " + state + "\n" +
                   "UIManager entries now = " + DictCount();
        }

        static int DictCount()
        {
            object mgr = Util.Manager();
            IDictionary d = mgr as IDictionary;
            return d == null ? -1 : d.Count;
        }
    }
}
