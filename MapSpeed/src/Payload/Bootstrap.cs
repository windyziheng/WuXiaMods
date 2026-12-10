// Bootstrap.cs - MapSpeed 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 与 PhysicalTune/WindowScale 相同：不用门控 Tick，而用常开 Driver 自读 manager.txt 门控，
// 保证在 F9 管理器里停用本 Mod 时立即还原原版移速参数（而不是冻结效果）。
using System;
using WuxiaMod;

namespace MapSpeed
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\MapSpeed", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    Driver.Ensure();
                    Log.Line("MapSpeed ready (步行移速调节 mode=" + Config.Mode +
                             " mult=" + Config.MultText(Config.Mult) +
                             " min=" + Config.Min.ToString("0.##") + " max=" + Config.Max.ToString("0.##") + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}