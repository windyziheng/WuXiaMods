// Bootstrap.cs - GiftAffinity 入口（薄壳，公共脚手架在 Mods\Common\src）。
//
// 采用常开 GiftDriver 独立自读 manager.txt 门控，保证在 F9 管理器中
// 实时停用本 Mod 时即刻销毁全部驿站叠加标注控件，零残留。
using System;
using WuxiaMod;

namespace GiftAffinity
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\GiftAffinity", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    GiftDriver.Ensure();
                    RelayOverlay.MarkDirty();
                    Log.Line("GiftAffinity ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
