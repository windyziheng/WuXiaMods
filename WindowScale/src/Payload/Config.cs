// Config.cs - WindowScale has no player-facing gameplay options.
// The design ratio comes from the game (UIRoot 16:9); drag-resize is always on while
// the mod is enabled; enable/disable is done in the ModManager. Only a diagnostic log
// toggle remains.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WuxiaMod;

namespace WindowScale
{
    public static class Config
    {
        public static bool Verbose = true;

        public static void Load()
        {
            try
            {
                string path = Path.Combine(Mod.Root, "config.txt");
                if (!File.Exists(path)) { SaveDefault(path); return; }
                Dictionary<string, string> kv = ConfigFile.Read(path);
                Verbose = ConfigFile.Bool(kv, "log", Verbose);
            }
            catch (Exception e) { Log.Line("config load failed: " + e.GetType().Name + " " + e.Message); }
        }

        static void SaveDefault(string path)
        {
            try
            {
                File.WriteAllText(path,
                    "# Tale of Wuxia window-scale mod (WindowScale)\r\n" +
                    "# 无玩法配置项：画面比例取游戏自身 16:9，启用即支持鼠标拖拽缩放；\r\n" +
                    "# 在 Mod 管理器中启用/停用本 Mod 即可开关。\r\n" +
                    "log=1\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }
    }
}
