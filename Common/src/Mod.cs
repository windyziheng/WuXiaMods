// Mod.cs - shared mod context: root discovery, logging, config-file parsing.
//
// Part of the COMMON layer (Mods\Common\src). These sources are compiled INTO
// every mod payload by Common\build-payload.ps1, so each mod assembly carries its
// own copy and mods stay fully independent at runtime (own config, own logs,
// own GameObject/Update loop). No mod-specific knowledge lives here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace WuxiaMod
{
    // Per-mod context. Init() is called once by ModEntry.Run before anything else.
    public static class Mod
    {
        public static string Root;   // this mod's directory (Mods\<Name>)
        public static string Name;   // mod folder name

        public static string LogDir { get { return Path.Combine(Root, "logs"); } }

        public static void Init(string fallbackRoot)
        {
            Root = FindRoot(fallbackRoot);
            try { Name = new DirectoryInfo(Root).Name; }
            catch { Name = "Mod"; }
        }

        // The payload sits in Mods\<Name>\payload\, so the mod root is the parent
        // of the assembly's directory. Falls back to BaseDirectory\Mods\<Name>.
        static string FindRoot(string fallback)
        {
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    DirectoryInfo d = new DirectoryInfo(Path.GetDirectoryName(loc));
                    if (d != null && d.Parent != null) return d.Parent.FullName;
                }
            }
            catch { }
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(fallback))
                {
                    if (Path.IsPathRooted(fallback)) return fallback;
                    if (!string.IsNullOrEmpty(baseDir))
                        return Path.Combine(Path.Combine(baseDir, "Mods"), fallback);
                }
                string asmName = Assembly.GetExecutingAssembly().GetName().Name;
                if (!string.IsNullOrEmpty(baseDir) && !string.IsNullOrEmpty(asmName))
                    return Path.Combine(Path.Combine(baseDir, "Mods"), asmName);
            }
            catch { }
            return fallback;
        }

        // mode.txt selects the shared entry branch (see ModEntry):
        //   log    -> just prove the bridge works
        //   types  -> dump the game's type surface
        //   runner -> normal operation (default when absent)
        public static string ReadMode()
        {
            try
            {
                string p = Path.Combine(Root, "mode.txt");
                if (File.Exists(p)) return File.ReadAllText(p).Trim().ToLowerInvariant();
            }
            catch { }
            return "runner";
        }

        // Create the persistent GameObject and attach the shared Runner with the
        // mod's per-frame tick and REPL dispatcher.
        public static void AttachRunner(Action tick, Func<string, string> command)
        {
            Runner.TickHook = tick;
            Runner.CommandHandler = command;
            UnityEngine.GameObject go = new UnityEngine.GameObject(Name + "Mod");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            Log.Line("Runner attached (" + Name + "Mod)");
        }
    }

    // Thread-safe file logger, one channel per mod (logs\mod.log / logs\repl.txt).
    public static class Log
    {
        static readonly object gate = new object();

        public static string LogDir { get { return Mod.LogDir; } }

        public static void Line(string text)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(LogDir);
                    File.AppendAllText(Path.Combine(LogDir, "mod.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void Repl(string text)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(LogDir);
                    File.WriteAllText(Path.Combine(LogDir, "repl.txt"), text, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    // ConfigFile (key=value parsing/updating) lives in ConfigFile.cs - pure file
    // logic, no UnityEngine dependency, so out-of-game harnesses can use it.
}
