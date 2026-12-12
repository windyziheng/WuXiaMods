// TestManager.cs - out-of-game verification of the manager's file contracts:
// ManagerState roundtrip + comment preservation, ModManifest reorder keeping
// comments, ConfigSchema normalization, ConfigFile.Update in-place edits.
// Runs against a SCRATCH directory (never the real Mods tree).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using WuxiaMod;

static class TestManager
{
    static int pass, fail;

    static void Check(string name, bool ok, string detail)
    {
        if (ok) { pass++; Console.WriteLine("[PASS] " + name + "  (" + detail + ")"); }
        else { fail++; Console.WriteLine("[FAIL] " + name + "  (" + detail + ")"); }
    }

    // Install the resolver BEFORE any test code is JIT-compiled: Main only
    // touches System types, then calls Run() (JIT-ed at call time, hook active).
    // Only UnityEngine is resolved from the game's Managed dir - NEVER framework
    // names (Unity ships its own mscorlib/System copies there; loading those
    // instead of the framework's crashes the CLR).
    // Install the resolver BEFORE any test code is JIT-compiled: Main only
    // touches System types, then calls Run() (JIT-ed at call time, hook active).
    // Only UnityEngine is resolved from the game's Managed dir - NEVER framework
    // names (Unity ships its own mscorlib/System copies there; loading those
    // instead of the framework's crashes the CLR).
    // NOTE: on some machines a CLR2 entry exe crashes before Main when its file
    // lives inside the Steam tree (environment quirk, unrelated to this code);
    // tools\Test-Manager.ps1 runs it from a neutral temp dir to sidestep that.
    static int Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs a)
        {
            try
            {
                string name = new AssemblyName(a.Name).Name;
                if (name != "UnityEngine") return null;
                string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\..\\.."));
                string p = Path.Combine(root, "wuxia_Data\\Managed\\" + name + ".dll");
                if (File.Exists(p)) return Assembly.LoadFrom(p);
            }
            catch { }
            return null;
        };
        return Run();
    }

    static int Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wuxia-mgr-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        try
        {
            // ---- ManagerState ----
            File.WriteAllText(Path.Combine(dir, "manager.txt"),
                "# header comment\r\nA|1|5\r\n\r\nB|0|-2\r\n# tail\r\n");
            Dictionary<string, ModState> map = ManagerState.Load(dir);
            Check("state load", map.Count == 2 && map["A"].Enabled && map["A"].Priority == 5 && !map["B"].Enabled && map["B"].Priority == -2,
                  "A=1/5 B=0/-2");
            Check("state default", ManagerState.IsEnabled(dir, "C") && ManagerState.Get(dir, "C").Priority == 0, "missing=enabled/0");
            ManagerState.Set(dir, "B", true, 7);
            string[] lines = File.ReadAllLines(Path.Combine(dir, "manager.txt"));
            bool keptComments = false, updated = false;
            foreach (string l in lines)
            {
                if (l.StartsWith("#")) keptComments = true;
                if (l == "B|1|7") updated = true;
            }
            Check("state set preserves comments", keptComments && updated && ManagerState.Get(dir, "B").Enabled, "B|1|7");
            ManagerState.Set(dir, "C", false, 3);
            Check("state append", !ManagerState.IsEnabled(dir, "C") && ManagerState.Get(dir, "C").Priority == 3, "C added");
            ManagerState.Remove(dir, "C");
            Check("state remove", ManagerState.IsEnabled(dir, "C"), "C back to default");

            // ---- modinfo.txt defaults + manager.txt override precedence ----
            string modOffDir = Path.Combine(dir, "ModDefaultOff");
            Directory.CreateDirectory(modOffDir);
            File.WriteAllText(Path.Combine(modOffDir, "modinfo.txt"),
                "name=测试停用Mod\r\ndefault_enabled=0\r\ndefault_priority=35\r\nload_phase=scene\r\n");
            ModState defOff = ManagerState.Get(dir, "ModDefaultOff");
            Check("modinfo default_enabled=0 & priority",
                  !ManagerState.IsEnabled(dir, "ModDefaultOff") && !defOff.Enabled && defOff.Priority == 35,
                  "en=" + defOff.Enabled + " prio=" + defOff.Priority);
            ManagerState.Set(dir, "ModDefaultOff", true, 50);
            ModState ovOn = ManagerState.Get(dir, "ModDefaultOff");
            Check("manager.txt overrides modinfo",
                  ManagerState.IsEnabled(dir, "ModDefaultOff") && ovOn.Enabled && ovOn.Priority == 50,
                  "en=" + ovOn.Enabled + " prio=" + ovOn.Priority);
            ManagerState.Remove(dir, "ModDefaultOff");
            Check("remove falls back to modinfo",
                  !ManagerState.IsEnabled(dir, "ModDefaultOff") && ManagerState.Get(dir, "ModDefaultOff").Priority == 35,
                  "back to off/35");
            ModState coreDef = ManagerState.Get(dir, "ModManager");
            Check("ModManager core default",
                  ManagerState.IsEnabled(dir, "ModManager") && coreDef.Enabled && coreDef.Priority == 100,
                  "en=" + coreDef.Enabled + " prio=" + coreDef.Priority);
            string libDataDir = Path.Combine(Path.Combine(dir, "Library"), "SampleDataMod");
            Directory.CreateDirectory(libDataDir);
            File.WriteAllText(Path.Combine(libDataDir, "datamod.txt"), "name=SampleData\r\n");
            Check("library datamod default disabled",
                  !ManagerState.IsEnabled(dir, "SampleDataMod") && !ManagerState.Get(dir, "SampleDataMod").Enabled,
                  "en=" + ManagerState.Get(dir, "SampleDataMod").Enabled);

            // ---- ModManifest ----
            File.WriteAllText(Path.Combine(dir, "mods.txt"),
                "# header 1\r\n# header 2\r\nA|A\\payload\\A.dll|A\r\nB|B\\payload\\B.dll|B\r\nC|C\\payload\\C.dll|C\r\n# tail comment\r\n");
            List<ManifestEntry> order = ModManifest.Read(dir);
            Check("manifest read", order.Count == 3 && order[0].Folder == "A" && order[2].Namespace == "C", "3 entries");
            // move C to top
            ManifestEntry c = order[2];
            order.RemoveAt(2);
            order.Insert(0, c);
            ModManifest.WriteOrder(dir, order);
            List<ManifestEntry> after = ModManifest.Read(dir);
            string[] raw = File.ReadAllLines(Path.Combine(dir, "mods.txt"));
            Check("manifest reorder", after[0].Folder == "C" && after[1].Folder == "A" && after[2].Folder == "B", "C,A,B");
            Check("manifest comments kept", raw[0] == "# header 1" && raw[1] == "# header 2" && raw[raw.Length - 1] == "# tail comment",
                  "header+tail intact");
            ManifestEntry e = new ManifestEntry();
            e.Folder = "D"; e.Dll = "D\\payload\\D.dll"; e.Namespace = "D";
            ModManifest.Add(dir, e);
            Check("manifest add", ModManifest.Find(dir, "D") != null && ModManifest.Read(dir).Count == 4, "D appended");
            ModManifest.Remove(dir, "D");
            Check("manifest remove", ModManifest.Find(dir, "D") == null && ModManifest.Read(dir).Count == 3, "D dropped");

            // ---- ConfigSchema ----
            File.WriteAllText(Path.Combine(dir, "config.schema.txt"),
                "# schema\r\nenabled|bool|总开关|1|\r\ncap|int|上限|4000|0,10000,100\r\nmode|enum|模式|a|a,b,c\r\ncol|color|颜色|00FF00|\r\nname|string|名称|x|\r\n");
            List<ConfigField> fields = ConfigSchema.Read(dir);
            Check("schema read", fields.Count == 5 && fields[1].HasRange && fields[1].Max == 10000 && fields[1].Step == 100,
                  "5 fields, range+step");
            ConfigField fi = ConfigSchema.Find(fields, "cap");
            Check("normalize int clamp", ConfigSchema.Normalize(fi, "99999") == "10000" && ConfigSchema.Normalize(fi, "-5") == "0",
                  "clamp to range");
            Check("normalize int bad", ConfigSchema.Normalize(fi, "abc") == null, "rejected");
            ConfigField fm = ConfigSchema.Find(fields, "mode");
            Check("normalize enum", ConfigSchema.Normalize(fm, "B") == "b" && ConfigSchema.Normalize(fm, "z") == null, "canonical/reject");
            ConfigField fc = ConfigSchema.Find(fields, "col");
            Check("normalize color", ConfigSchema.Normalize(fc, "[00ff00]") == "00FF00" && ConfigSchema.Normalize(fc, "12345") == null,
                  "hex ok/short rejected");
            ConfigField fb = ConfigSchema.Find(fields, "enabled");
            Check("normalize bool", ConfigSchema.Normalize(fb, "on") == "1" && ConfigSchema.Normalize(fb, "OFF") == "0" && ConfigSchema.Normalize(fb, "2") == null,
                  "on/off/reject");

            // ---- ConfigFile.Update ----
            string cfg = Path.Combine(dir, "config.txt");
            File.WriteAllText(cfg, "# comment\r\nenabled=1\r\ncap=4000\r\n# mid comment\r\nmode=a\r\n");
            Dictionary<string, string> upd = new Dictionary<string, string>();
            upd["cap"] = "500";
            upd["newkey"] = "hello";
            ConfigFile.Update(cfg, upd);
            Dictionary<string, string> kv = ConfigFile.Read(cfg);
            string[] cfgLines = File.ReadAllLines(cfg);
            Check("config update in place", kv["cap"] == "500" && kv["enabled"] == "1" && kv["newkey"] == "hello", "cap=500 +newkey");
            Check("config comments kept", cfgLines[0] == "# comment" && cfgLines[3] == "# mid comment", "comments intact");
        }
        catch (Exception ex)
        {
            fail++;
            Console.WriteLine("[FAIL] exception: " + ex);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
        Console.WriteLine("summary: " + pass + " pass, " + fail + " fail");
        return fail == 0 ? 0 : 1;
    }
}