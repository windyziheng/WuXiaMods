// ManagerConfig.cs - ModManager's own settings (config.txt, schema-declared).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using WuxiaMod;

namespace ModManager
{
    public static class ManagerConfig
    {
        public static KeyCode Hotkey = KeyCode.F9;  // toggles the in-game panel
        public static int LogLines = 200;           // lines loaded into scrollable log view
        public static bool Verbose = true;

        public static void Load()
        {
            try
            {
                string path = Path.Combine(Mod.Root, "config.txt");
                if (!File.Exists(path)) SaveDefault(path);
                Dictionary<string, string> kv = ConfigFile.Read(path);
                string hk;
                if (kv.TryGetValue("hotkey", out hk))
                {
                    try { Hotkey = (KeyCode)Enum.Parse(typeof(KeyCode), hk.Trim(), true); }
                    catch { Log.Line("unknown hotkey '" + hk + "', keeping " + Hotkey); }
                }
                LogLines = ConfigFile.Int(kv, "log_lines", LogLines);
                Verbose = ConfigFile.Bool(kv, "log", Verbose);
                if (LogLines < 20) LogLines = 20;
                if (LogLines > 1000) LogLines = 1000;
                Log.Line("config: hotkey=" + Hotkey + " logLines=" + LogLines);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        static void SaveDefault(string path)
        {
            try
            {
                File.WriteAllText(path,
                    "# ModManager settings\r\n" +
                    "# panel toggle hotkey (Unity KeyCode name)\r\n" +
                    "hotkey=F9\r\n" +
                    "# lines loaded into the scrollable log view\r\n" +
                    "log_lines=200\r\n" +
                    "# verbose log lines\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}