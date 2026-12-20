// Repl.cs - WindowScale REPL commands (ws ...) for live control / verification.
// The mod has no player-facing gameplay options: the image keeps the game's native
// 16:9 ratio and drag-resize is always on while enabled. Enable/disable is done in
// the ModManager. These commands are for precision sizing and diagnostics only.
using System;
using UnityEngine;
using WuxiaMod;

namespace WindowScale
{
    public static class Repl
    {
        public static string Execute(string line)
        {
            return ReplCore.Execute(line);
        }

        public static string ModCommand(string[] p)
        {
            string cmd = p[0].ToLowerInvariant();
            if (cmd != "ws" && cmd != "wscale" && cmd != "windowscale") return null;
            string sub = p.Length > 1 ? p[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "status": return Engine.Status();
                case "size":
                    {
                        if (p.Length < 4) return "usage: ws size <w> <h>";
                        int w, h;
                        if (!int.TryParse(p[2], out w) || !int.TryParse(p[3], out h)) return "bad numbers";
                        return Engine.SetWindowSize(w, h);
                    }
                case "scale":
                    {
                        if (p.Length < 3) return "usage: ws scale <factor>";
                        float f;
                        if (!float.TryParse(p[2], System.Globalization.NumberStyles.Float,
                                            System.Globalization.CultureInfo.InvariantCulture, out f)) return "bad factor";
                        return Engine.SetScale(f);
                    }
                case "fit":
                    {
                        int w, h; Engine.DesignSize(out w, out h);
                        return Engine.SetWindowSize(w, h);
                    }
                case "range": return Engine.RangeText();
                case "cams": return Engine.Cams();
                case "overlays": return OverlayFixer.Status();
                case "style": return Native.StyleInfo();
                case "restore": Engine.Restore(); return "restored (driver will re-apply if still enabled+windowed)";
                case "selftest": return SelfTest();
                default: return "unknown ws subcommand: " + sub + "  (try: ws status)";
            }
        }

        public static string ModHelp()
        {
            return string.Join("\n", new string[] {
                "-- WindowScale (no gameplay options; enable/disable in ModManager) --",
                "ws status              - screen/game-design/range/letterbox/drag state",
                "ws size <w> <h>        - set window size (windowed; clamped to supported range)",
                "ws scale <factor>      - scale window relative to the game design (16:9)",
                "ws fit                 - window = game design resolution (no black bars)",
                "ws range               - supported resolution bounding box",
                "ws cams                - list active cameras (depth/rect/pixel/clear/mask)",
                "ws overlays            - show world-to-NGUI overlay coordinate fixer state",
                "ws style               - window style + border hit-test (resizable check)",
                "ws restore             - force restore camera rects + UIRoot + window style",
                "ws selftest            - verification suite",
            });
        }

        static string SelfTest()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int pass = 0, warn = 0, fail = 0;
            sb.AppendLine("ws selftest " + DateTime.Now.ToString("HH:mm:ss"));

            int mnw, mxw, mnh, mxh;
            Engine.GetRange(out mnw, out mxw, out mnh, out mxh);
            int dw, dh; Engine.DesignSize(out dw, out dh);
            Check(sb, ref pass, ref warn, ref fail, "windowed mode", !Screen.fullScreen,
                  "fullscreen=" + Screen.fullScreen, Screen.fullScreen);
            Check(sb, ref pass, ref warn, ref fail, "supported range sane", mxw >= mnw && mxh >= mnh,
                  Engine.RangeText(), false);
            Check(sb, ref pass, ref warn, ref fail, "game design is 16:9", Mathf.Abs(dw / (float)dh - 16f / 9f) < 0.01f,
                  "design=" + dw + "x" + dh, false);
            Check(sb, ref pass, ref warn, ref fail, "black camera present when applied",
                  !Engine.IsApplied || Engine.BlackPresent, "applied=" + Engine.IsApplied + " black=" + Engine.BlackPresent, false);
            Check(sb, ref pass, ref warn, ref fail, "drag-resize on when applied",
                  !Engine.IsApplied || Engine.ResizeOn, "resizeOn=" + Engine.ResizeOn, false);
            Check(sb, ref pass, ref warn, ref fail, "overlay fixer status readable",
                  !string.IsNullOrEmpty(OverlayFixer.Status()),
                  OverlayFixer.Status().Replace("\r", "").Replace("\n", "; "), false);

            sb.AppendLine("summary: " + pass + " pass, " + warn + " warn, " + fail + " fail");
            return sb.ToString();
        }

        static void Check(System.Text.StringBuilder sb, ref int pass, ref int warn, ref int fail,
                          string name, bool ok, string detail, bool warnOnly)
        {
            if (ok) { pass++; sb.AppendLine("[PASS] " + name + "  (" + detail + ")"); }
            else if (warnOnly) { warn++; sb.AppendLine("[WARN] " + name + "  (" + detail + ")"); }
            else { fail++; sb.AppendLine("[FAIL] " + name + "  (" + detail + ")"); }
        }
    }
}
