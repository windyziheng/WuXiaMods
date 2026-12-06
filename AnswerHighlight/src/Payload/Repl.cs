// Repl.cs - AnswerHighlight-specific REPL commands (Q&A dumps + highlight switch).
// The common reflection/IL/scene/UI commands live in WuxiaMod.ReplCore
// (Mods\Common\src\ReplCore.cs); this table is registered as ReplCore.Extension
// and only handles what is specific to this mod. il/ilfile/ilall are overridden
// to write the mod's analysis\ files (full Q&A investigation output).
using System;
using WuxiaMod;

namespace AnswerHighlight
{
    public static class Repl
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        // Mod command table; returning null falls through to the common commands.
        public static string ModCommand(string[] p)
        {
            switch (p[0].ToLowerInvariant())
            {
                case "il":
                case "ilfile": return p.Length >= 3 ? QDump.DumpIl(p[1], p[2]) : "usage: il <Type> <Method>";
                case "ilall": if (p.Length >= 2) { QDump.DumpAllIl(p[1]); return "wrote il-" + p[1] + ".txt"; } return "usage: ilall <Type>";
                case "dumpq": return QDump.RunAll();
                case "dumpdata": return p.Length >= 2 ? QDump.DumpManagerData(p[1]) : "usage: dumpdata <Type>";
                case "textfile": return p.Length >= 2 ? QDump.ExtractText(p[1]) : "usage: textfile <name>";
                case "catalog": return QDump.Catalog();
                case "scanqa": return QDump.ScanQA();
                case "dumpmovie": return QDump.DumpMovie();
                case "dumptalk": return QDump.DumpTalk();
                case "talkgroup": return p.Length >= 2 ? QDump.TalkGroup(p[1]) : "usage: talkgroup <id>";
                case "talk": return TalkHighlight.Status();
                case "closeq": return QDump.CloseQuestion();
                case "highlight": return HighlightCommand(p);
                default: return null;   // not ours: try the common command set
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- AnswerHighlight --",
                "highlight on|off|status   - master highlight switch",
                "talk                      - talk-highlight status",
                "dumpq                     - FULL Q&A database + structure + IL dump",
                "dumpdata <Type>           - full expansion of a manager's data",
                "textfile <name>           - extract a raw game text file (full)",
                "catalog / scanqa          - Q&A catalogue / full talk-library scan",
                "dumptalk / talkgroup <id> - live talk state / one talk group",
                "dumpmovie                 - big-map movie event graph",
                "closeq                    - close the test question panel (no reward)",
                "il/ilfile/ilall           - override: write analysis\\ files",
            });
        }

        static string HighlightCommand(string[] p)
        {
            string arg = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            if (arg == "on") Config.Enabled = true;
            else if (arg == "off") Config.Enabled = false;
            return Highlight.Status();
        }
    }
}
