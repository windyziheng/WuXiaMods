// Bootstrap.cs - PhysicalTune 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 与 WindowScale 相同：不用门控 Tick，而用常开 Driver 自读 manager.txt 门控，
// 保证在 F9 管理器里停用本 Mod 时立即还原全部体力消耗原值（而不是冻结效果）。
using System;
using WuxiaMod;

namespace PhysicalTune
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\PhysicalTune", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    Driver.Ensure();
                    Log.Line("PhysicalTune ready (养成体力消耗按大类统一调节 0..10; catCosts=" + Config.CatCosts.Count + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
