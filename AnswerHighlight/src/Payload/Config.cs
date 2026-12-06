// Config.cs - AnswerHighlight-specific settings (parsed by the shared ConfigFile).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace AnswerHighlight
{
    public static class Config
    {
        public static bool Enabled = true;     // master switch for highlighting
        public static bool Verbose = true;     // log lines
        public static bool AutoDump = false;   // dump Q&A database on startup (investigation)
        public static bool Question = true;    // highlight UIQuestion quizzes (文考, both modes)
        public static bool Talk = true;        // highlight talk/dialogue quizzes (incl. 仙音 music)
        public static string ColorHex = "00FF00"; // green highlight color (NGUI [RRGGBB])

        public static void Load()
        {
            try
            {
                string path = Path.Combine(Mod.Root, "config.txt");
                if (!File.Exists(path)) { SaveDefault(path); return; }
                Dictionary<string, string> kv = ConfigFile.Read(path);
                Enabled  = ConfigFile.Bool(kv, "enabled", Enabled);
                Verbose  = ConfigFile.Bool(kv, "log", Verbose);
                AutoDump = ConfigFile.Bool(kv, "autodump", AutoDump);
                Question = ConfigFile.Bool(kv, "question", Question);
                Talk     = ConfigFile.Bool(kv, "talk", Talk);
                string c;
                if (kv.TryGetValue("color", out c))
                {
                    c = c.Trim().TrimStart('[').TrimEnd(']');
                    if (c.Length == 6) ColorHex = c.ToUpperInvariant();
                }
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        static void SaveDefault(string path)
        {
            try
            {
                File.WriteAllText(path,
                    "# Tale of Wuxia answer-highlight mod (AnswerHighlight)\r\n" +
                    "# 1 = on, 0 = off\r\n" +
                    "enabled=1\r\n" +
                    "question=1\r\n" +
                    "talk=1\r\n" +
                    "color=00FF00\r\n" +
                    "log=1\r\n" +
                    "autodump=0\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
