// Config.cs - QuickStart 配置：两个独立开关（跳开场 / 快速开局）+ 详细日志。
//
// 无倍率、无全局调整。intro 只管"启动→主菜单"的非交互演出；
// quickstart 只管"新游戏（捏人+难度后）→ 杜康村 + 仇霸教程战"。
// 任一开关关掉 = 该功能完全不作，游戏走原版流程；停用整 Mod 亦同。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace QuickStart
{
    public static class Config
    {
        public static bool Intro = true;       // 跳过启动开场动画直达主菜单
        public static bool QuickStart = true;  // 新游戏直达杜康村并打通仇霸教程战
        public static bool Verbose = true;

        public static string Path { get { return System.IO.Path.Combine(Mod.Root, "config.txt"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(Path)) SaveDefault();
                Dictionary<string, string> kv = ConfigFile.Read(Path);
                Intro = ConfigFile.Bool(kv, "intro", true);
                QuickStart = ConfigFile.Bool(kv, "quickstart", true);
                Verbose = ConfigFile.Bool(kv, "log", true);
                Log.Line("config: intro=" + Intro + " quickstart=" + QuickStart + " verbose=" + Verbose);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        static void SaveDefault()
        {
            try
            {
                File.WriteAllText(Path,
                    "# QuickStart 快速开局\r\n" +
                    "# intro=1 跳过启动开场动画（Logo/片头/健康忠告）直达主菜单；0=原版播放\r\n" +
                    "# quickstart=1 新游戏（手动捏人+难度后）自动快进序章与杜康开场，并打通仇霸教程战；0=原版流程\r\n" +
                    "# log=1 详细日志\r\n" +
                    "intro=1\r\n" +
                    "quickstart=1\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
