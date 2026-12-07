// Bootstrap.cs - WindowScale entry point (thin).
//
// Generic scaffolding lives in Mods\Common\src (compiled into this payload). The mod
// has no player-facing gameplay options: it keeps the game's native 16:9 ratio and
// always supports mouse drag-resize while enabled. Enable/disable is done in the
// ModManager; a small always-on Driver ties the letterbox to that gate (so disabling
// cleanly restores the window). REPL is for precision sizing / diagnostics only.
using System;
using WuxiaMod;

namespace WindowScale
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\WindowScale", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    Driver.Ensure();   // always-on; reads the ModManager gate itself
                    Log.Line("WindowScale ready (game 16:9 letterbox + mouse drag-resize; enable/disable in ModManager)");
                },
                // Per-frame logic runs in Driver (not the gated Runner tick) so that
                // disabling the mod restores the window instead of freezing the effect.
                Tick = null,
                Command = Repl.Execute,
            });
        }
    }
}
