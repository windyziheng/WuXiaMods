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
        public static KeyCode Hotkey = KeyCode.F9;          // 面板开关热键
        public static string StartupTipRaw = "5秒";       // 主菜单启动提示倒计时标准值
        // 启动提示时长约定：-2=完全静默（报错也不弹），0=不显示（报错兜底5秒），3/5/10/30=正常倒计时秒数（报错常驻），-1=常驻
        public static int StartupTipSeconds = 5;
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
                string st;
                if (kv.TryGetValue("startup_tip", out st))
                    StartupTipRaw = NormStartupTip(st, out StartupTipSeconds);
                else
                {
                    StartupTipRaw = "5秒";
                    StartupTipSeconds = 5;
                }
                string pc;
                if (kv.TryGetValue("page_cache", out pc)) PageCacheMode = NormPageCache(pc);
                else PageCacheMode = "auto";

                LogLines = ConfigFile.Int(kv, "log_lines", LogLines);
                Verbose = ConfigFile.Bool(kv, "log", Verbose);
                if (LogLines < 20) LogLines = 20;
                if (LogLines > 1000) LogLines = 1000;
                Log.Line("config: hotkey=" + Hotkey + " startupTip=" + StartupTipRaw + "(" + StartupTipSeconds + ") pageCache=" + PageCacheMode + " logLines=" + LogLines);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        public static string NormStartupTip(string raw, out int seconds)
        {
            string v = (raw ?? "").Trim().ToLowerInvariant();
            if (v.IndexOf("静默") >= 0 || v == "silent" || v == "mute" || v == "never" || v == "-2")
            {
                seconds = -2;
                return "完全静默";
            }
            if (v.IndexOf("不显示") >= 0 || v == "off" || v == "none" || v == "hide" || v == "0")
            {
                seconds = 0;
                return "不显示（仅报错5秒）";
            }
            if (v.IndexOf("常驻") >= 0 || v == "stay" || v == "always" || v == "pin" || v == "-1")
            {
                seconds = -1;
                return "常驻";
            }
            if (v == "3秒" || v == "3s" || v == "3") { seconds = 3; return "3秒"; }
            if (v == "10秒" || v == "10s" || v == "10") { seconds = 10; return "10秒"; }
            if (v == "30秒" || v == "30s" || v == "30") { seconds = 30; return "30秒"; }
            seconds = 5;
            return "5秒";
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
                    "# 主菜单启动提示倒计时：完全静默 / 不显示（仅报错5秒） / 3秒 / 5秒 / 10秒 / 30秒 / 常驻\r\n" +
                    "startup_tip=5秒\r\n" +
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
