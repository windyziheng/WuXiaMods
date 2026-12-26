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

            ModEntry.Run("QuickSave", new ModHooks
            {
                Configure = delegate
                {
                    HotkeyClient.RegisterAction("quicksave.save", "快速存档",
                        "写入快速存档 Mod 指定的专用手动存档槽位", "QuickSave", "F5");
                    HotkeyClient.RegisterAction("quicksave.load", "快速读档",
                        "读取快速存档 Mod 指定的专用手动存档槽位", "QuickSave", "F8");
                    Config.Load();
                    Driver.Ensure();
                    Log.Line("QuickSave ready (save=" + HotkeyClient.GetSpec("quicksave.save") +
                             " load=" + HotkeyClient.GetSpec("quicksave.load") + " slot=" + Config.Slot + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
