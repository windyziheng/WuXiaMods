// Bootstrap.cs - AutoMiniGame entry point (thin).
//
// ALL generic scaffolding (root discovery, mode branch log/types/runner, runner,
// REPL core, logging, reflection, IL dump, type dump) lives in Mods\Common\src
// and is compiled into this payload by Common\build-payload.ps1. Only the
// mini-game-specific wiring remains here. The mod stays independent: own
// assembly, own config.txt/mode.txt, own logs.
using System;
using WuxiaMod;

namespace Payload
{
    public static class Bootstrap
    {
        public static void Run()
        {
            // mod-specific REPL commands extend the shared command set
            ReplCore.Extension = Commands.ModCommand;
            ReplCore.ExtraHelp = Commands.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\AutoMiniGame", new ModHooks
            {
                Configure = delegate
                {
                    AutoPlay.LoadConfig();
                    SpeedGuard.Ensure();
                },
                Tick = AutoPlay.Tick,
                Command = Commands.Execute,
            });
        }
    }
}
