// Diagnostics.cs - shared exception capture + health statistics for every mod.
//
// Errors: a thread-safe ring buffer of the last 50 exceptions WITH stack traces,
// also persisted to logs\errors.log (mod.log keeps the one-line summary). The
// shared guards (ModEntry fatal, Runner tick/poll/command) record here, and the
// common REPL command `errors [n]` reads it back inside the game.
//
// Health: boot info + tick/command counters, rendered by the REPL command
// `health` together with the decoded native.txt status of the chain and the mod.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace WuxiaMod
{
    public static class Errors
    {
        sealed class Item
        {
            public string Time, Context, Type, Message, Stack;
        }

        static readonly object gate = new object();
        static readonly List<Item> items = new List<Item>();
        static int count;

        public static int Total { get { lock (gate) return count; } }

        public static void Record(string context, Exception e)
        {
            if (e == null) return;
            lock (gate)
            {
                count++;
                Item it = new Item();
                it.Time = DateTime.Now.ToString("HH:mm:ss.fff");
                it.Context = context ?? "?";
                it.Type = e.GetType().FullName;
                it.Message = e.Message;
                it.Stack = Trunc(e.StackTrace, 600);
                items.Add(it);
                if (items.Count > 50) items.RemoveAt(0);

                // persistent structured log (full stack), separate from mod.log
                try
                {
                    Directory.CreateDirectory(Mod.LogDir);
                    File.AppendAllText(Path.Combine(Mod.LogDir, "errors.log"),
                        it.Time + " [" + it.Context + "] " + it.Type + ": " + it.Message +
                        Environment.NewLine + it.Stack + Environment.NewLine + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch { }
            }
        }

        public static string Recent(int n)
        {
            lock (gate)
            {
                if (items.Count == 0) return "no exceptions recorded (total=" + count + ")";
                if (n <= 0) n = 10;
                int start = Math.Max(0, items.Count - n);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("exceptions recorded total=" + count + ", showing last " + (items.Count - start));
                for (int i = start; i < items.Count; i++)
                {
                    Item it = items[i];
                    sb.AppendLine(it.Time + " [" + it.Context + "] " + it.Type + ": " + it.Message);
                    if (!string.IsNullOrEmpty(it.Stack)) sb.AppendLine("   " + it.Stack.Replace("\n", "\n   "));
                }
                return sb.ToString();
            }
        }

        public static string LastSummary()
        {
            lock (gate)
            {
                if (items.Count == 0) return "none";
                Item it = items[items.Count - 1];
                return it.Time + " [" + it.Context + "] " + it.Type + ": " + Trunc(it.Message, 120);
            }
        }

        static string Trunc(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max) + "...";
        }
    }

    public static class Health
    {
        public static DateTime StartedAt;
        public static int Pid;
        public static string Mode = "?";
        public static int Ticks;
        public static int Commands;
        public static DateTime LastTick, LastCommand;

        public static string Report()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("mod=" + Mod.Name + " pid=" + Pid + " mode=" + Mode);
            sb.AppendLine("root=" + Mod.Root);
            double up = (DateTime.Now - StartedAt).TotalSeconds;
            sb.AppendLine("started=" + StartedAt.ToString("HH:mm:ss") + " uptime=" + up.ToString("F0") + "s");
            sb.AppendLine("ticks=" + Ticks + " lastTick=" + LastTick.ToString("HH:mm:ss.fff") +
                          " commands=" + Commands + " lastCommand=" + (Commands > 0 ? LastCommand.ToString("HH:mm:ss.fff") : "-"));

            GameObject go = null;
            try { go = GameObject.Find(Mod.Name + "Mod"); } catch { }
            sb.AppendLine("runner object=" + (go != null ? "found active=" + go.activeInHierarchy : "MISSING"));

            sb.AppendLine("errors recorded=" + Errors.Total + " last=" + Errors.LastSummary());
            sb.AppendLine("native: chain=" + Native(Path.Combine(Path.GetDirectoryName(Mod.Root), "Common\\logs\\native.txt")) +
                          " mod=" + Native(Path.Combine(Mod.LogDir, "native.txt")));
            sb.AppendLine("config.txt=" + (File.Exists(Path.Combine(Mod.Root, "config.txt")) ? "present" : "absent") +
                          " mode.txt=" + (File.Exists(Path.Combine(Mod.Root, "mode.txt")) ? "present" : "absent(default runner)"));
            return sb.ToString();
        }

        // decode the 8-byte native status file (status byte + call count)
        static string Native(string path)
        {
            try
            {
                if (!File.Exists(path)) return "absent";
                byte[] b = File.ReadAllBytes(path);
                if (b.Length < 8) return "short";
                return b[0] + " (calls=" + BitConverter.ToInt32(b, 4) + ")";
            }
            catch { return "unreadable"; }
        }
    }
}
