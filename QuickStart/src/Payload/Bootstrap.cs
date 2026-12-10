// Bootstrap.cs - QuickStart 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 与 PhysicalTune 相同：不用门控 Tick，而用常开 Driver 自读 manager.txt 门控，
// 保证在 F9 管理器里停用本 Mod 时立即完全停手（开场/快速开局都不作）。
using System;
using WuxiaMod;

namespace QuickStart
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\QuickStart", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    Driver.Ensure();
                    Log.Line("QuickStart ready (intro=" + Config.Intro + " quickstart=" + Config.QuickStart +
                             " temple=" + (Config.HasTemple ? Config.Temple.ToString() : "原版") + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
