// Bootstrap.cs - TownMiniGame（城镇小游戏）入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 采用常开 TownMiniGameDriver 独立自读 manager.txt 门控，保证在 F9 管理器中
// 实时停用本 Mod 时即刻还原全部注入对话选项与 SmallGame 耗时配置，零残留。
using System;
using WuxiaMod;

namespace TownMiniGame
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run("TownMiniGame", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    TownMiniGameDriver.Ensure();
                    Log.Line("TownMiniGame ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
