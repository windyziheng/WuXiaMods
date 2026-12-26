// Bootstrap.cs - ModManager entry point (thin).
//
// ALL generic scaffolding lives in Mods\Common\src and is compiled into this
// payload by Common\build-payload.ps1. Only the manager-specific wiring remains.
using System;
using WuxiaMod;

namespace ModManager
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Commands.ModCommand;
            ReplCore.ExtraHelp = Commands.ModHelp();
            ModBus.RegisterOverlay("ModManager", true, delegate { return ManagerUI.IsOpen; }, ManagerUI.Close);

            ModEntry.Run("ModManager", new ModHooks
            {
                Configure = ManagerConfig.Load,
                Tick = delegate { ManagerUI.Tick(); VanillaBugFix.Tick(); },
                Command = Commands.Execute,
            });
        }
    }
}