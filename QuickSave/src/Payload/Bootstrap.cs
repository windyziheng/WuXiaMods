// Bootstrap.cs - QuickSave 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 与 QuickStart/PhysicalTune 相同：不用门控 Tick，而用常开 Driver 自读 manager.txt 门控，
// 保证在 F9 管理器里停用本 Mod 时立即停止响应快捷键（本 Mod 不改游戏数值，无需还原态）。
using System;
using WuxiaMod;

namespace QuickSave
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\QuickSave", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    Driver.Ensure();
                    Log.Line("QuickSave ready (save=" + Config.KeyName(Config.SaveKey) +
                             " load=" + Config.KeyName(Config.LoadKey) + " slot=" + Config.Slot +
                             (Config.KeyConflict ? " [键位冲突!两键失效]" : "") + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
