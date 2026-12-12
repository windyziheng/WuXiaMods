// ManagerConfig.cs - ModManager 自身配置（含内存感知页缓存策略）。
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
        public static KeyCode Hotkey = KeyCode.F9;        // 面板开关热键
        public static string PageCacheMode = "auto";      // auto / force_on / off
        public static int LogLines = 200;                 // 日志视图载入行数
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
                string pc;
                if (kv.TryGetValue("page_cache", out pc)) PageCacheMode = NormPageCache(pc);
                else PageCacheMode = "auto";

                LogLines = ConfigFile.Int(kv, "log_lines", LogLines);
                Verbose = ConfigFile.Bool(kv, "log", Verbose);
                if (LogLines < 20) LogLines = 20;
                if (LogLines > 1000) LogLines = 1000;
                Log.Line("config: hotkey=" + Hotkey + " pageCache=" + PageCacheMode + " logLines=" + LogLines);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        public static string NormPageCache(string raw)
        {
            string v = (raw ?? "").Trim().ToLowerInvariant();
            if (v.IndexOf("关") >= 0 || v == "off" || v == "0" || v == "false" || v == "low") return "off";
            if (v.IndexOf("强制") >= 0 || v.IndexOf("高") >= 0 || v == "force_on" || v == "on" || v == "1" || v == "high") return "force_on";
            return "auto";
        }

        // 结合系统可用物理内存与 32 位进程 VAS 余量计算当前生效的页缓存上限、空闲预热与面板常驻策略。
        public static int EffectiveCacheBudget(bool forceMemPoll, out MemHeadroom headroom, out bool allowPrewarm, out bool keepPanelAlive)
        {
            headroom = MemProbe.Poll(forceMemPoll);
            if (PageCacheMode == "off")
            {
                allowPrewarm = false;
                keepPanelAlive = false;
                return 0;
            }
            if (PageCacheMode == "force_on")
            {
                allowPrewarm = true;
                keepPanelAlive = true;
                return 16;
            }
            // auto：按内存与 32 位 VAS 余量三档自适应
            if (headroom == MemHeadroom.Ample)
            {
                allowPrewarm = true;
                keepPanelAlive = true;
                return 16;
            }
            if (headroom == MemHeadroom.Normal)
            {
                allowPrewarm = false;
                keepPanelAlive = true;
                return 4;
            }
            allowPrewarm = false;
            keepPanelAlive = false;
            return 0;
        }

        static void SaveDefault(string path)
        {
            try
            {
                File.WriteAllText(path,
                    "# ModManager settings\r\n" +
                    "# panel toggle hotkey (Unity KeyCode name)\r\n" +
                    "hotkey=F9\r\n" +
                    "# 配置页缓存策略：自动（按内存余量） / 强制开启（高缓存） / 关闭（极省内存）\r\n" +
                    "page_cache=自动（按内存余量）\r\n" +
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
