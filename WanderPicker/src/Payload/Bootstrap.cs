// Bootstrap.cs - WanderPicker 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 采用常开 WanderDriver 独立自读 manager.txt 门控，保证在 F9 管理器中
// 实时停用本 Mod 时即刻还原 9 处闲逛按钮的原版委托，零残留。
using System;
using WuxiaMod;

namespace WanderPicker
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\WanderPicker", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    EventCatalog.Load(false);
                    WanderDriver.Ensure();
                    if (PickerUI.IsOpen) PickerUI.Refresh();
                    Log.Line("WanderPicker ready (" + Config.Summary() + ", catalog=" + EventCatalog.Count + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
