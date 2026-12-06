// ModEntry.cs - the shared managed entry branch (入口分支) for every mod.
//
// The native chain (Mod.dll -> Shim.dll) invokes <ModNamespace>.Bootstrap.Run();
// each mod's Bootstrap is a thin wrapper that calls ModEntry.Run with its hooks.
// Everything generic happens here:
//   1. discover the mod root            (Mod.Init)
//   2. let the mod load its config      (hooks.Configure)
//   3. branch on mode.txt               (log / types / runner)
//   4. attach the shared Runner         (hooks.Tick + hooks.Command)
//   5. optional post-attach work        (hooks.AfterAttach)
// A fatal error anywhere is logged, never thrown back into the game.
using System;
using System.IO;

namespace WuxiaMod
{
    // The mod-specific pieces plugged into the shared entry.
    public sealed class ModHooks
    {
        public Action Configure;               // load config + startup log line
        public Action AfterAttach;             // optional work after the runner is attached
        public Action Tick;                    // per-frame mod logic (guarded by Runner)
        public Func<string, string> Command;   // REPL dispatcher (mod commands + ReplCore)
    }

    public static class ModEntry
    {
        // The live hooks of THIS payload. Public so the ModManager can reach across
        // assemblies (reflection) and re-run Configure for hot config reload.
        public static ModHooks Hooks;

        public static void Run(string fallbackRoot, ModHooks hooks)
        {
            try
            {
                Mod.Init(fallbackRoot);
                Hooks = hooks;
                if (hooks != null && hooks.Configure != null) hooks.Configure();

                string mode = Mod.ReadMode();
                Health.StartedAt = DateTime.Now;
                Health.Pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                Health.Mode = mode;
                Log.Line("Bootstrap.Run pid=" + Health.Pid + " mod=" + Mod.Name + " mode=" + mode);

                switch (mode)
                {
                    case "log":
                        Log.Line("mode=log: bridge works, nothing else attempted");
                        break;
                    case "types":
                        TypeDump.Run();
                        break;
                    default:
                        Mod.AttachRunner(hooks != null ? hooks.Tick : null,
                                         hooks != null ? hooks.Command : null);
                        // Manager gate at startup: a disabled mod still gets its Runner
                        // (dormant) so the ModManager can re-enable it live; only the
                        // optional post-attach work is skipped while gated.
                        bool startupEnabled = true;
                        try
                        {
                            string modsDir = Directory.GetParent(Mod.Root).FullName;
                            startupEnabled = ManagerState.IsEnabled(modsDir, Mod.Name);
                        }
                        catch { }
                        if (!startupEnabled)
                            Log.Line("startup gate: disabled in manager.txt - runner dormant (enable via ModManager)");
                        if (startupEnabled && hooks != null && hooks.AfterAttach != null) hooks.AfterAttach();
                        break;
                }
            }
            catch (Exception e)
            {
                Errors.Record("entry", e);
                Log.Line("Bootstrap FATAL " + e.GetType().FullName + ": " + e.Message + "\n" + e.StackTrace);
            }
        }
    }
}
