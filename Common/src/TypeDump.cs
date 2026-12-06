// TypeDump.cs - shared dump of the game's type surface from inside the process.
//
// The game stores its assemblies encrypted on disk but keeps them decrypted in
// memory, so reflection is the only practical way to read the game's API.
// Selected by mode.txt=types in the shared entry branch (ModEntry).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace WuxiaMod
{
    public static class TypeDump
    {
        public static void Run()
        {
            string logDir = Log.LogDir;
            Directory.CreateDirectory(logDir);

            StringBuilder log = new StringBuilder();
            StreamWriter typesAll = null, typesGame = null;
            try
            {
                Assembly[] asms = AppDomain.CurrentDomain.GetAssemblies();
                log.AppendLine("assemblies = " + asms.Length);
                foreach (Assembly a in asms)
                {
                    try { log.AppendLine("  " + a.FullName); } catch { }
                }

                typesAll = new StreamWriter(Path.Combine(logDir, "types-all.txt"), false);
                typesGame = new StreamWriter(Path.Combine(logDir, "types-game.txt"), false);

                int gameTypes = 0, interesting = 0;
                foreach (Assembly a in asms)
                {
                    string name = "";
                    try { name = a.GetName().Name; } catch { continue; }
                    if (name != "Assembly-CSharp" && name != "Assembly-UnityScript" &&
                        name != "Assembly-CSharp-firstpass" && name != "Assembly-UnityScript-firstpass")
                        continue;

                    Type[] types;
                    try { types = a.GetTypes(); }
                    catch (ReflectionTypeLoadException ex) { types = NonNull(ex.Types); }
                    catch (Exception ex) { log.AppendLine("GetTypes " + name + ": " + ex.GetType().Name); continue; }

                    typesAll.WriteLine("==== " + name + " : " + types.Length + " types ====");
                    foreach (Type t in types)
                    {
                        if (t == null) continue;
                        gameTypes++;
                        string line = TypeLine(t);
                        typesAll.WriteLine(line);
                        if (IsInteresting(t))
                        {
                            interesting++;
                            typesGame.WriteLine("================ " + line);
                            DumpMembers(typesGame, t);
                            typesGame.WriteLine();
                        }
                    }
                }
                log.AppendLine("game types = " + gameTypes + "  interesting = " + interesting);
            }
            catch (Exception e)
            {
                log.AppendLine("FATAL " + e.GetType().FullName + ": " + e.Message);
            }
            finally
            {
                try { if (typesAll != null) typesAll.Close(); } catch { }
                try { if (typesGame != null) typesGame.Close(); } catch { }
                try { File.WriteAllText(Path.Combine(logDir, "payload.txt"), log.ToString(), Encoding.UTF8); } catch { }
            }
        }

        static Type[] NonNull(Type[] input)
        {
            List<Type> outp = new List<Type>();
            if (input != null) foreach (Type t in input) if (t != null) outp.Add(t);
            return outp.ToArray();
        }

        static string TypeLine(Type t)
        {
            string kind = t.IsInterface ? "interface" : t.IsEnum ? "enum" : t.IsValueType ? "struct" : "class";
            string b = "";
            try { if (t.BaseType != null) b = t.BaseType.FullName; } catch { }
            return "[" + kind + "] " + t.FullName + " : " + b;
        }

        static bool IsInteresting(Type t)
        {
            string n = t.Name ?? "";
            string f = t.FullName ?? "";
            string[] keys = new string[] { "SmallGame", "MiniGame", "Mining", "Fish", "Hunt", "Herbs", "GameBase", "UIManager", "Question", "Talk" };
            foreach (string k in keys)
            {
                if (n.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (f.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        static void DumpMembers(StreamWriter w, Type t)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                                       BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            try
            {
                foreach (FieldInfo f in t.GetFields(flags))
                    w.WriteLine("   field  " + f.FieldType.Name + " " + f.Name);
            }
            catch { }
            try
            {
                foreach (MethodInfo m in t.GetMethods(flags))
                {
                    if (m.IsSpecialName) continue;
                    StringBuilder ps = new StringBuilder();
                    foreach (ParameterInfo p in m.GetParameters())
                    {
                        if (ps.Length > 0) ps.Append(", ");
                        ps.Append(p.ParameterType.Name).Append(' ').Append(p.Name);
                    }
                    w.WriteLine("   method " + m.ReturnType.Name + " " + m.Name + "(" + ps + ")");
                }
            }
            catch { }
        }
    }
}
