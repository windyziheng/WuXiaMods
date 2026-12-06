// Bootstrap.cs - AnswerHighlight entry point (thin).
//
// ALL generic scaffolding (root discovery, mode branch, runner, REPL core,
// logging, reflection, IL dump) lives in Mods\Common\src and is compiled into
// this payload by Common\build-payload.ps1. Only the Q&A-specific wiring remains
// here. The mod stays independent: own assembly, own config.txt, own logs.
using System;
using WuxiaMod;

namespace AnswerHighlight
{
    public static class Bootstrap
    {
        public static void Run()
        {
            // mod-specific REPL commands extend the shared command set
            ReplCore.Extension = Repl.ModCommand;
            ReplCore.ExtraHelp = Repl.ModHelp();

            ModEntry.Run(@"H:\SteamLibrary\steamapps\common\Tale of Wuxia\Mods\AnswerHighlight", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    Log.Line("enabled=" + Config.Enabled + " question=" + Config.Question +
                             " talk=" + Config.Talk + " autodump=" + Config.AutoDump);
                },
                Tick = delegate
                {
                    // highlight runs every frame so green survives the game's hover recolor;
                    // each highlighter is guarded separately so one failure never stops the other
                    try { Highlight.Tick(); }
                    catch (Exception e) { Errors.Record("highlight", e); Log.Line("highlight tick " + e.GetType().Name + ": " + e.Message); }
                    try { TalkHighlight.Tick(); }
                    catch (Exception e) { Errors.Record("talkhighlight", e); Log.Line("talkhighlight tick " + e.GetType().Name + ": " + e.Message); }
                },
                Command = Repl.Execute,
                AfterAttach = delegate
                {
                    if (Config.AutoDump)
                    {
                        try { QDump.RunAll(); }
                        catch (Exception e) { Errors.Record("autodump", e); Log.Line("autodump " + e.GetType().Name + ": " + e.Message); }
                    }
                },
            });
        }
    }
}
