// Runner.cs - shared persistent in-game driver (one per mod payload).
//
// Update() runs the mod's tick hook every frame and polls <ModRoot>\cmd.txt
// every 0.2s for a REPL command, writing the reply to logs\repl.txt. The command
// channel is per-mod, so mods never see each other's commands.
using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace WuxiaMod
{
    public class Runner : MonoBehaviour
    {
        // Set by Mod.AttachRunner before the component is added. Static state is
        // per-assembly: each mod payload compiles its own copy of this class.
        public static Action TickHook;
        public static Func<string, string> CommandHandler;

        float nextPoll;
        int executed;

        // Manager gate: Mods\manager.txt says whether this mod may tick. Polled
        // every 0.5s so the ModManager can suspend/resume a mod live. The command
        // channel stays alive while gated (diagnostics + manager control).
        bool gated;
        bool gateInitialized;
        float nextGateCheck;
        string modsDir;

        void Awake()
        {
            try
            {
                if (modsDir == null && Mod.Root != null) modsDir = Directory.GetParent(Mod.Root).FullName;
                if (modsDir != null) gated = !ManagerState.IsEnabled(modsDir, Mod.Name);
                gateInitialized = true;
            }
            catch { }
        }

        void Update()
        {
            Health.Ticks++;
            Health.LastTick = DateTime.Now;

            if (Time.realtimeSinceStartup >= nextGateCheck)
            {
                nextGateCheck = Time.realtimeSinceStartup + 0.5f;
                try
                {
                    if (modsDir == null) modsDir = Directory.GetParent(Mod.Root).FullName;
                    bool newGated = !ManagerState.IsEnabled(modsDir, Mod.Name);
                    if (!gateInitialized)
                    {
                        gated = newGated;
                        gateInitialized = true;
                    }
                    else if (newGated != gated)
                    {
                        gated = newGated;
                        Log.Line("manager gate: " + (gated ? "DISABLED (tick suspended)" : "ENABLED (tick resumed)"));
                    }
                }
                catch { }
            }

            if (!gated && TickHook != null)
            {
                try { TickHook(); }
                catch (Exception e) { Errors.Record("tick", e); Log.Line("tick " + e.GetType().Name + ": " + e.Message); }
            }

            if (Time.realtimeSinceStartup < nextPoll) return;
            nextPoll = Time.realtimeSinceStartup + 0.2f;
            try { Poll(); }
            catch (Exception e) { Errors.Record("poll", e); Log.Line("poll error " + e.GetType().Name + ": " + e.Message); }
        }

        void Poll()
        {
            string cmdPath = Path.Combine(Mod.Root, "cmd.txt");
            if (!File.Exists(cmdPath)) return;

            string text;
            try { text = File.ReadAllText(cmdPath, Encoding.UTF8); }
            catch { return; }

            if (text.Length == 0 || text[text.Length - 1] != '\n') return;   // still being written

            try { File.Delete(cmdPath); } catch { }

            string command = text.Trim();
            if (command.Length == 0) return;

            executed++;
            Health.Commands++;
            Health.LastCommand = DateTime.Now;
            string result;
            try
            {
                result = CommandHandler != null ? CommandHandler(command) : "no command handler registered";
            }
            catch (Exception e)
            {
                Errors.Record("command: " + command, e);
                result = "ERROR " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace;
            }
            Log.Repl(result + "\n");
            Log.Line("#" + executed + " " + command + "  =>  " +
                     (result.Length > 160 ? result.Substring(0, 160).Replace("\n", " | ") : result.Replace("\n", " | ")));
        }
    }
}
