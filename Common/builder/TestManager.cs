// TestManager.cs - out-of-game verification of the manager's file contracts:
// ManagerState roundtrip + comment preservation, ModManifest reorder keeping
// comments, ConfigSchema normalization, ConfigFile.Update in-place edits.
// Runs against a SCRATCH directory (never the real Mods tree).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using ModManager;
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
            ManagerState.Set(dir, "HotkeyManager", false, 1);
            ModState hkCoreDef = ManagerState.Get(dir, "HotkeyManager");
            Check("HotkeyManager core locked",
                  ManagerState.IsCoreMod("HotkeyManager") && ManagerState.IsEnabled(dir, "HotkeyManager") && hkCoreDef.Enabled && hkCoreDef.Priority == 95,
                  "en=" + hkCoreDef.Enabled + " prio=" + hkCoreDef.Priority);

            // ---- HotkeyCombo + HotkeyStore ----
            HotkeyCombo hkF1, hkMulti, hkNone, hkBadEsc, hkBadMouse;
            Check("hotkey combo parse/format",
                  HotkeyCombo.TryParse("alt + f1", out hkMulti) && hkMulti.ToSpec() == "Alt+F1" && hkMulti.ToDisplay() == "Alt + F1" &&
                  HotkeyCombo.TryParse("F1", out hkF1) && hkF1 != hkMulti &&
                  HotkeyCombo.TryParse("禁用", out hkNone) && hkNone.IsNone &&
                  !HotkeyCombo.TryParse("Escape", out hkBadEsc) &&
                  !HotkeyCombo.TryParse("Mouse0", out hkBadMouse),
                  "Alt+F1 distinct from F1; Esc/Mouse rejected");

            List<HotkeyActionDef> hkDefs = HotkeyCatalog.BuildDefaults();
            Dictionary<string, HotkeyCombo> hkMap = HotkeyStore.CreateDefaultMap(hkDefs);
            HashSet<HotkeyCombo> uniq = new HashSet<HotkeyCombo>();
            bool allUnique = true;
            foreach (HotkeyActionDef d in hkDefs)
                if (!hkMap[d.Id].IsNone && !uniq.Add(hkMap[d.Id])) { allUnique = false; break; }
            Check("hotkey catalog zero defaults conflict", hkDefs.Count == 16 && allUnique, "core+native=" + hkDefs.Count);

            // Declarative schema discovery + disappeared mod key release
            string discModsDir = Path.Combine(dir, "discmods");
            Directory.CreateDirectory(discModsDir);
            Directory.CreateDirectory(Path.Combine(discModsDir, "WuxiaCodex"));
            Directory.CreateDirectory(Path.Combine(discModsDir, "WuxiaMap"));
            File.WriteAllText(Path.Combine(discModsDir, "mods.txt"),
                "WuxiaCodex|WuxiaCodex\\payload\\WuxiaCodex.dll|WuxiaCodex\r\n" +
                "WuxiaMap|WuxiaMap\\payload\\WuxiaMap.dll|WuxiaMap\r\n");
            File.WriteAllText(Path.Combine(discModsDir, "WuxiaCodex\\config.schema.txt"),
                "toggle_key|hotkey|呼出快捷键|wuxiacodex.toggle|F1;打开/关闭武林通鉴;百科\r\n");
            File.WriteAllText(Path.Combine(discModsDir, "WuxiaMap\\config.schema.txt"),
                "toggle_key|hotkey|完整地图快捷键|wuxiamap.toggle|M;打开/关闭完整地图;地图\r\n");
            HotkeyCatalog.DiscoverModHotkeys(discModsDir, hkDefs);
            Check("hotkey schema declarative discovery",
                  hkDefs.Count == 18 &&
                  HotkeyCatalog.Find(hkDefs, "wuxiacodex.toggle") != null &&
                  HotkeyCatalog.Find(hkDefs, "wuxiamap.toggle") != null,
                  "discovered=" + hkDefs.Count);
            Directory.Delete(Path.Combine(discModsDir, "WuxiaCodex"), true);
            List<HotkeyActionDef> reducedDefs = HotkeyCatalog.BuildDefaults();
            HotkeyCatalog.DiscoverModHotkeys(discModsDir, reducedDefs);
            Check("hotkey removed mod drops binding",
                  reducedDefs.Count == 17 &&
                  HotkeyCatalog.Find(reducedDefs, "wuxiacodex.toggle") == null &&
                  HotkeyCatalog.Find(reducedDefs, "wuxiamap.toggle") != null,
                  "afterRemove=" + reducedDefs.Count);

            hkMap = HotkeyStore.CreateDefaultMap(hkDefs);

            // arrow key parse/format + MapMove preset switching + atomic swap with occupied keys
            HotkeyCombo kUp = HotkeyCombo.None, kDown = HotkeyCombo.None, kLeft = HotkeyCombo.None, kRight = HotkeyCombo.None;
            bool arrowsParsed = HotkeyCombo.TryParse("Up", out kUp) && kUp.Key == 273 && kUp.ToDisplay() == "方向键 ↑" &&
                                HotkeyCombo.TryParse("downarrow", out kDown) && kDown.Key == 274 &&
                                HotkeyCombo.TryParse("←", out kLeft) && kLeft.Key == 276 &&
                                HotkeyCombo.TryParse("RightArrow", out kRight) && kRight.Key == 275;
            Check("arrow keys parse/format", arrowsParsed, kUp.ToSpec() + "/" + kUp.ToDisplay());

            // Pre-occupy Up and test switching preset to "方向键" swaps cleanly with zero conflicts
            HotkeyStore.ApplySet(hkMap, hkDefs, "wuxiacodex.toggle", kUp);
            int presetChg;
            List<string> presetSwaps;
            string normArrow = HotkeyStore.ApplyMapMovePreset(hkMap, hkDefs, "arrows", out presetChg, out presetSwaps);
            HashSet<HotkeyCombo> postArrowUniq = new HashSet<HotkeyCombo>();
            bool postArrowValid = true;
            foreach (HotkeyActionDef d in hkDefs)
                if (!hkMap[d.Id].IsNone && !postArrowUniq.Add(hkMap[d.Id])) { postArrowValid = false; break; }
            Check("mapmove preset arrows atomic swap",
                  normArrow == "方向键" && hkMap["mapmove.up"] == kUp && hkMap["mapmove.down"] == kDown &&
                  hkMap["mapmove.left"] == kLeft && hkMap["mapmove.right"] == kRight &&
                  !hkMap["wuxiacodex.toggle"].IsNone && postArrowValid,
                  "codex->" + hkMap["wuxiacodex.toggle"].ToSpec());

            int offChg;
            List<string> offSwaps;
            HotkeyStore.ApplyMapMovePreset(hkMap, hkDefs, "关闭", out offChg, out offSwaps);
            Check("mapmove preset off unbinds cleanly",
                  hkMap["mapmove.up"].IsNone && hkMap["mapmove.down"].IsNone &&
                  hkMap["mapmove.left"].IsNone && hkMap["mapmove.right"].IsNone,
                  "offChg=" + offChg);
            HotkeyStore.ApplyResetAll(hkMap, hkDefs);

            // legacy 19-entry hotkeys.txt upgrade test (with F1 still bound cleanly)
            string legacyHkDir = Path.Combine(dir, "hkupgrade");
            Directory.CreateDirectory(legacyHkDir);
            File.WriteAllText(Path.Combine(legacyHkDir, "hotkeys.txt"), "wuxiacodex.toggle=W\r\n");
            List<string> upNotes;
            Dictionary<string, HotkeyCombo> upMap = HotkeyStore.LoadOrMigrate(legacyHkDir, hkDefs, out upNotes);
            Check("hotkeys.txt 19->23 upgrade dedup",
                  upMap["wuxiacodex.toggle"].Key == 119 && upMap["mapmove.up"].IsNone &&
                  upMap["mapmove.down"].Key == 115 && upMap["mapmove.left"].Key == 97 && upMap["mapmove.right"].Key == 100,
                  "upNotes=" + upNotes.Count);

            // atomic swap Mod <-> Native
            HotkeyCombo defCodex = hkMap["wuxiacodex.toggle"];
            HotkeyCombo defStatus = hkMap["native.player_status"];
            HotkeySwapResult sw1 = HotkeyStore.ApplySet(hkMap, hkDefs, "wuxiacodex.toggle", defStatus);
            Check("hotkey Mod<->Native atomic swap",
                  sw1.Success && sw1.SwappedWithId == "native.player_status" &&
                  hkMap["wuxiacodex.toggle"] == defStatus && hkMap["native.player_status"] == defCodex,
                  sw1.Message);

            // locked Esc rejection
            HotkeySwapResult escDeny = HotkeyStore.ApplySet(hkMap, hkDefs, "wuxiacodex.toggle", HotkeyCombo.EscapeLocked);
            Check("hotkey Esc overwrite refused", !escDeny.Success && escDeny.Message.IndexOf("Esc", StringComparison.Ordinal) >= 0, escDeny.Message);

            // roundtrip save + duplicate sanitization
            string hkModsDir = Path.Combine(dir, "hktest");
            Directory.CreateDirectory(hkModsDir);
            HotkeyStore.Save(hkModsDir, hkDefs, hkMap);
            List<string> warnNotes;
            Dictionary<string, HotkeyCombo> loadedMap = HotkeyStore.LoadOrMigrate(hkModsDir, hkDefs, out warnNotes);
            Check("hotkeys.txt roundtrip",
                  loadedMap["wuxiacodex.toggle"] == defStatus && loadedMap["native.player_status"] == defCodex,
                  "preserved swap");

            HotkeySwapResult rst1 = HotkeyStore.ApplyResetOne(loadedMap, hkDefs, "wuxiacodex.toggle");
            Check("hotkey reset triggers inverse swap",
                  rst1.Success && loadedMap["wuxiacodex.toggle"] == defCodex && loadedMap["native.player_status"] == defStatus,
                  "restored both");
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

            // ---- Dynamic Hotkey Registration + Unknown Keys Preservation ----
            string dynDir = Path.Combine(dir, "dynhk");
            Directory.CreateDirectory(dynDir);
            Directory.CreateDirectory(Path.Combine(dynDir, "WuxiaCodex"));
            File.WriteAllText(Path.Combine(dynDir, "mods.txt"), "WuxiaCodex|WuxiaCodex\\payload\\WuxiaCodex.dll|WuxiaCodex\r\n");
            File.WriteAllText(Path.Combine(dynDir, "WuxiaCodex\\config.schema.txt"),
                "toggle_key|hotkey|呼出快捷键|wuxiacodex.toggle|F1;打开/关闭武林通鉴;百科\r\n");
            File.WriteAllText(Path.Combine(dynDir, "hotkeys.txt"), "wuxiacodex.toggle=F1\r\nhello.latekey=Alt+L\r\n");
            List<HotkeyActionDef> dynDefs = HotkeyCatalog.BuildDefaults();
            HotkeyCatalog.DiscoverModHotkeys(dynDir, dynDefs);
            List<string> dynNotes;
            Dictionary<string, string> dynUnknown;
            Dictionary<string, HotkeyCombo> dynMap = HotkeyStore.LoadOrMigrate(dynDir, dynDefs, out dynNotes, out dynUnknown);
            Check("hotkeys unknown preserved on load",
                  dynUnknown.ContainsKey("hello.latekey") && dynUnknown["hello.latekey"] == "Alt+L",
                  "unknown=" + dynUnknown.Count);
            HotkeyStore.Save(dynDir, dynDefs, dynMap, dynUnknown);
            string savedTxt = File.ReadAllText(Path.Combine(dynDir, "hotkeys.txt"));
            Check("hotkeys unknown preserved across Save",
                  savedTxt.IndexOf("hello.latekey=Alt+L", StringComparison.Ordinal) >= 0, "persisted");

            string dynMsg1;
            bool dynAdded1 = HotkeyStore.RegisterDynamic(dynDefs, dynMap, dynUnknown,
                "hello.latekey", "示例动作", "测试动态注册认领", "HelloMod", "Alt+K", out dynMsg1);
            Check("dynamic hotkey reclaims saved binding",
                  dynAdded1 && dynMap["hello.latekey"].ToSpec() == "Alt+L" && !dynUnknown.ContainsKey("hello.latekey"),
                  dynMsg1);

            string dynMsg2;
            bool dynAdded2 = HotkeyStore.RegisterDynamic(dynDefs, dynMap, dynUnknown,
                "hello.conflict", "冲突动作", "默认键撞F1应降级", "HelloMod", "F1", out dynMsg2);
            Check("dynamic hotkey conflict degrades without stealing",
                  dynAdded2 && dynMap["hello.conflict"].IsNone && dynMap["wuxiacodex.toggle"].ToSpec() == "F1",
                  dynMsg2);

            // ---- ModBus isolation contracts ----
            ModBus.ResetForTest();
            bool ovA = true, ovB = true;
            int ovAClosed = 0, ovBClosed = 0;
            ModBus.RegisterOverlay("ModCore", true, delegate { return ovA; }, delegate { ovA = false; ovAClosed++; });
            ModBus.RegisterOverlay("ModOpt", false, delegate { return ovB; }, delegate { ovB = false; ovBClosed++; });
            bool busCoreOpen = ModBus.IsCoreOverlayOpen();
            bool busAnyOther = ModBus.IsAnyOverlayOpen("ModOpt");
            ModBus.CloseOtherOverlays("ModCore");
            bool busClosedOk = ovA && !ovB && ovAClosed == 0 && ovBClosed == 1 && !ModBus.IsAnyOverlayOpen("ModCore");
            ModBus.UnregisterOverlay("ModCore");
            bool busCoreUnregOk = !ModBus.IsCoreOverlayOpen();
            Check("modbus overlay exclusion & core guard", busCoreOpen && busAnyOther && busClosedOk && busCoreUnregOk,
                  "closedB=" + ovBClosed);

            bool bypassVal = false;
            ModBus.RegisterCaptureBypass("Faulty", delegate(bool b) { throw new InvalidOperationException("boom"); });
            ModBus.RegisterCaptureBypass("Perf", delegate(bool b) { bypassVal = b; });
            ModBus.SetCaptureBypass(true);
            bool bypassHit = bypassVal;
            ModBus.UnregisterCaptureBypass("Perf");
            bypassVal = false;
            ModBus.SetCaptureBypass(true);
            Check("modbus capture bypass & fault isolation", bypassHit && !bypassVal, "isolated");

            ModBus.SetHudReserve("PerfFps", "TopLeft", 48f);
            ModBus.SetHudReserve("OtherTop", "TopLeft", 20f);
            float tlAll = ModBus.GetHudReserve("TopLeft", null);
            float tlEx = ModBus.GetHudReserve("TopLeft", "OtherTop");
            float trOther = ModBus.GetHudReserve("TopRight", null);
            ModBus.ClearHudReserve("PerfFps");
            float tlAfter = ModBus.GetHudReserve("TopLeft", "OtherTop");
            Check("modbus hud reserve corner & exclusion",
                  tlAll == 68f && tlEx == 48f && trOther == 0f && tlAfter == 0f,
                  "tl=" + tlEx + " tr=" + trOther);

            string openedUri = "";
            ModBus.RegisterUriHandler("codex", delegate(string u) { openedUri = u; return true; });
            bool uriBefore = ModBus.HasUriHandler("codex") && ModBus.OpenUri("codex://tongjian/rank") && openedUri == "codex://tongjian/rank";
            ModBus.UnregisterUriHandler("codex");
            bool uriAfter = !ModBus.HasUriHandler("codex") && !ModBus.OpenUri("codex://tongjian/rank");
            Check("modbus uri handler unregister prevents resurrection", uriBefore && uriAfter, "resurrection-blocked");
            ModBus.ResetForTest();

            // ---- ModPackage: PE Check / Code & Hybrid Import / Upgrade Preserve / Lock Uninstall ----
            string pkgMods = Path.Combine(dir, "pkgmods");
            Directory.CreateDirectory(pkgMods);
            string selfAsm = Assembly.GetExecutingAssembly().Location;

            string badDll = Path.Combine(dir, "not_pe.dll");
            File.WriteAllText(badDll, "NOT_A_VALID_PE_FILE");
            string peReason;
            Check("pe validation rejects invalid dll", !ModPackage.ValidatePeManagedDll(badDll, out peReason), peReason);
            Check("pe validation accepts managed assembly", ModPackage.ValidatePeManagedDll(selfAsm, out peReason), peReason);

            // 1) Pure code third-party package + high min_api rejection
            string srcBadApi = Path.Combine(dir, "src_bad_api");
            Directory.CreateDirectory(Path.Combine(srcBadApi, "payload"));
            File.Copy(selfAsm, Path.Combine(srcBadApi, "payload\\BadApi.dll"), true);
            File.WriteAllText(Path.Combine(srcBadApi, "modinfo.txt"), "id=BadApi\r\nmin_api=99\r\n");
            string resBadApi = ModPackage.Import(pkgMods, srcBadApi, null, "1.0.3.1", false);
            Check("modpackage rejects high min_api", resBadApi.StartsWith("FAIL", StringComparison.Ordinal), resBadApi);

            // 2) Builtin overwrite refusal
            string builtinDir = Path.Combine(pkgMods, "BuiltinDemo");
            Directory.CreateDirectory(builtinDir);
            File.WriteAllText(Path.Combine(builtinDir, "modinfo.txt"), "name=Builtin\r\n");
            string srcOverwrite = Path.Combine(dir, "src_overwrite");
            Directory.CreateDirectory(Path.Combine(srcOverwrite, "payload"));
            File.Copy(selfAsm, Path.Combine(srcOverwrite, "payload\\BuiltinDemo.dll"), true);
            File.WriteAllText(Path.Combine(srcOverwrite, "modinfo.txt"), "id=BuiltinDemo\r\n");
            string resOv = ModPackage.Import(pkgMods, srcOverwrite, null, "1.0.3.1", false);
            Check("modpackage refuses overwriting builtin mod", resOv.StartsWith("FAIL", StringComparison.Ordinal), resOv);

            // 3) Valid third-party hybrid package (wrapped inside 1 extra folder)
            string srcHybOuter = Path.Combine(dir, "src_hyb_outer");
            string srcHyb = Path.Combine(srcHybOuter, "WrappedRoot");
            Directory.CreateDirectory(Path.Combine(srcHyb, "payload"));
            Directory.CreateDirectory(Path.Combine(srcHyb, "data_overlay\\Mods\\1.0.3.1\\Config\\TextFiles"));
            File.Copy(selfAsm, Path.Combine(srcHyb, "payload\\ThirdHyb.dll"), true);
            File.WriteAllText(Path.Combine(srcHyb, "modinfo.txt"),
                "id=ThirdHyb\r\nname=三方混合包\r\nversion=1.0.0\r\nauthor=Tester\r\nkind=hybrid\r\nentry_namespace=ThirdHyb\r\n");
            byte[] utf16Bom = new byte[] { 0xFF, 0xFE, 0x61, 0x00, 0x09, 0x00, 0x62, 0x00 };
            File.WriteAllBytes(Path.Combine(srcHyb, "data_overlay\\Mods\\1.0.3.1\\Config\\TextFiles\\FakeTable.txt"), utf16Bom);

            string resHyb = ModPackage.Import(pkgMods, srcHybOuter, null, "1.0.3.1", false);
            string installedHybDir = Path.Combine(pkgMods, "ThirdHyb");
            DataModRecord hybData = DataMod.ReadRecord(pkgMods, "ThirdHyb");
            Check("modpackage hybrid import & default disabled",
                  resHyb.StartsWith("OK", StringComparison.Ordinal) &&
                  ModManifest.Find(pkgMods, "ThirdHyb") != null &&
                  !ManagerState.IsEnabled(pkgMods, "ThirdHyb") &&
                  ModPackage.ReadModMeta(installedHybDir).SourceOrigin == "third_party" &&
                  hybData != null && hybData.OwnerMod == "ThirdHyb",
                  resHyb);

            // Simulate user edits config.txt and enables + changes priority, then upgrades
            File.WriteAllText(Path.Combine(installedHybDir, "config.txt"), "user_keep=999\r\n");
            ManagerState.Set(pkgMods, "ThirdHyb", true, 55);
            string resUpg = ModPackage.Import(pkgMods, srcHybOuter, null, "1.0.3.1", false);
            Dictionary<string, string> keptCfg = ConfigFile.Read(Path.Combine(installedHybDir, "config.txt"));
            ModState upgState = ManagerState.Get(pkgMods, "ThirdHyb");
            Check("modpackage upgrade preserves config & user state",
                  resUpg.StartsWith("OK", StringComparison.Ordinal) &&
                  keptCfg.ContainsKey("user_keep") && keptCfg["user_keep"] == "999" &&
                  upgState.Enabled && upgState.Priority == 55,
                  resUpg);

            // Uninstall while DLL is locked -> writes .pending-delete.txt and disables safely
            string lockedDll = Path.Combine(installedHybDir, "payload\\ThirdHyb.dll");
            string resLockUninst;
            using (FileStream fsLock = new FileStream(lockedDll, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                resLockUninst = ModPackage.Uninstall(pkgMods, "ThirdHyb", "1.0.3.1");
            }
            string pdPath = ModPackage.PendingDeletePath(pkgMods);
            Check("modpackage locked uninstall writes .pending-delete.txt",
                  resLockUninst.StartsWith("OK", StringComparison.Ordinal) &&
                  ModManifest.Find(pkgMods, "ThirdHyb") == null &&
                  !ManagerState.IsEnabled(pkgMods, "ThirdHyb") &&
                  DataMod.ReadRecord(pkgMods, "ThirdHyb") == null &&
                  File.Exists(pdPath) && File.ReadAllText(pdPath).IndexOf("ThirdHyb", StringComparison.Ordinal) >= 0,
                  resLockUninst);

            // ---- ZipCreate + ZipExtract Chinese UTF-8 roundtrip + Store/Deflate ----
            string zipOut = Path.Combine(dir, "feedback-test.zip");
            string zipUnpack = Path.Combine(dir, "feedback-unpack");
            byte[] pngStub = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4 };
            StringBuilder repSb = new StringBuilder(65536);
            for (int ri = 0; ri < 1200; ri++)
                repSb.Append("{\"row\":").Append(ri).Append(",\"scene\":\"杭州画舫\",\"status\":\"正常运行中\"},\r\n");
            string repText = repSb.ToString();
            byte[] repBytes = Encoding.UTF8.GetBytes(repText);
            byte[] oneByte = new byte[] { 0x42 };
            byte[] rndBytes = new byte[2048];
            new Random(12345).NextBytes(rndBytes);

            List<ZipEntryData> zEntries = new List<ZipEntryData>();
            zEntries.Add(new ZipEntryData { Path = "中文目录/测试文档.txt", Data = repBytes, ModifiedUtc = DateTime.UtcNow });
            zEntries.Add(new ZipEntryData { Path = "screenshots/shot.png", Data = pngStub, PreferStore = true, ModifiedUtc = DateTime.UtcNow });
            zEntries.Add(new ZipEntryData { Path = "bin/random.bin", Data = rndBytes, ModifiedUtc = DateTime.UtcNow });
            zEntries.Add(new ZipEntryData { Path = "one.txt", Data = oneByte, ModifiedUtc = DateTime.UtcNow });
            zEntries.Add(new ZipEntryData { Path = "empty.txt", Data = new byte[0], ModifiedUtc = DateTime.UtcNow });
            ZipCreate.Create(zipOut, zEntries);
            long zSize = new FileInfo(zipOut).Length;
            string exZip = ZipExtract.Extract(zipOut, zipUnpack);
            string rtTxt = File.Exists(Path.Combine(zipUnpack, "中文目录\\测试文档.txt"))
                ? File.ReadAllText(Path.Combine(zipUnpack, "中文目录\\测试文档.txt"), Encoding.UTF8) : "";
            byte[] rtPng = File.Exists(Path.Combine(zipUnpack, "screenshots\\shot.png"))
                ? File.ReadAllBytes(Path.Combine(zipUnpack, "screenshots\\shot.png")) : new byte[0];
            byte[] rtRnd = File.Exists(Path.Combine(zipUnpack, "bin\\random.bin"))
                ? File.ReadAllBytes(Path.Combine(zipUnpack, "bin\\random.bin")) : new byte[0];
            byte[] rtOne = File.Exists(Path.Combine(zipUnpack, "one.txt"))
                ? File.ReadAllBytes(Path.Combine(zipUnpack, "one.txt")) : new byte[0];
            bool rtEmpty = File.Exists(Path.Combine(zipUnpack, "empty.txt")) && new FileInfo(Path.Combine(zipUnpack, "empty.txt")).Length == 0;
            bool rndSame = rtRnd.Length == rndBytes.Length;
            for (int bi = 0; bi < rndBytes.Length && rndSame; bi++) if (rtRnd[bi] != rndBytes[bi]) rndSame = false;
            Check("zipcreate utf8 & managed deflate roundtrip",
                  exZip == "OK" && rtTxt == repText && rtPng.Length == pngStub.Length && rtPng[0] == 0x89 &&
                  rndSame && rtOne.Length == 1 && rtOne[0] == 0x42 && rtEmpty &&
                  zSize < (repBytes.Length / 4 + rndBytes.Length + 1024),
                  exZip + " raw=" + (repBytes.Length + rndBytes.Length) + " zip=" + zSize);

            // ---- BugReportCore: RedactText / DecodeNative / ReadTailUtf8 / IssueUrl / PackBundle ----
            string rawLog =
                "Root=H:\\Games\\Tale of Wuxia\\Mods\\ModManager\r\n" +
                "Prof=C:\\Users\\SecretPlayer\\AppData\\Local\\Temp\r\n" +
                "Alt=d:/users/张三测试/Desktop/shot.png\r\n" +
                "Steam=E:\\Steam\\userdata\\76561198123456789\\377530\\remote\\Save0.Save\r\n" +
                "SECRETPLAYER-PC\r\n";
            string red = BugReportCore.RedactText(rawLog, "H:\\Games\\Tale of Wuxia", "C:\\Users\\SecretPlayer", "SecretPlayer", "SECRETPLAYER-PC");
            bool redOk =
                red.IndexOf("<GAMEROOT>", StringComparison.Ordinal) >= 0 &&
                red.IndexOf("<USERPROFILE>", StringComparison.Ordinal) >= 0 &&
                red.IndexOf("<USER>", StringComparison.Ordinal) >= 0 &&
                red.IndexOf("<STEAMID>", StringComparison.Ordinal) >= 0 &&
                red.IndexOf("<MACHINE>", StringComparison.Ordinal) >= 0 &&
                red.IndexOf("SecretPlayer", StringComparison.OrdinalIgnoreCase) < 0 &&
                red.IndexOf("张三测试", StringComparison.Ordinal) < 0 &&
                red.IndexOf("76561198123456789", StringComparison.Ordinal) < 0 &&
                red.IndexOf("H:\\Games", StringComparison.OrdinalIgnoreCase) < 0;
            Check("bugreport privacy redaction", redOk, red.Replace("\r\n", " | "));

            byte[] natBytes = new byte[8 + Encoding.UTF8.GetByteCount("boom test")];
            natBytes[0] = 27;
            Buffer.BlockCopy(BitConverter.GetBytes(3), 0, natBytes, 4, 4);
            Buffer.BlockCopy(Encoding.UTF8.GetBytes("boom test"), 0, natBytes, 8, natBytes.Length - 8);
            string natDec = BugReportCore.DecodeNativeStatus(natBytes);
            Check("bugreport decode native.txt",
                  natDec.IndexOf("stage=27", StringComparison.Ordinal) >= 0 && natDec.IndexOf("boom test", StringComparison.Ordinal) >= 0,
                  natDec);

            string sharedLog = Path.Combine(dir, "locked_utf8.log");
            StringBuilder lsb = new StringBuilder();
            for (int li = 0; li < 200; li++) lsb.Append("第").Append(li).Append("行中文日志内容验证边界\r\n");
            File.WriteAllText(sharedLog, lsb.ToString(), Encoding.UTF8);
            string tailOut;
            bool tailTrunc;
            long tailTotal;
            using (FileStream hold = new FileStream(sharedLog, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                tailOut = BugReportCore.ReadTailUtf8(sharedLog, 250, out tailTrunc, out tailTotal);
            }
            Check("bugreport ReadTailUtf8 shared lock & boundary",
                  tailTrunc && tailTotal > 250 && tailOut.IndexOf('\uFFFD') < 0 && tailOut.IndexOf("第199行", StringComparison.Ordinal) >= 0,
                  "len=" + tailOut.Length + "/" + tailTotal);

            BugReportInput bri = new BugReportInput();
            bri.CategoryIndex = 2;
            bri.ModFolder = "ModManager";
            bri.ModDisplayName = "Mod 管理器 (ModManager)";
            bri.Title = "测试反馈标题";
            bri.Description = new string('测', 2000);
            bool urlTrunc;
            string ghUrl = BugReportCore.BuildGitHubIssueUrl(bri, bri.Description, "v1.0.3.1", out urlTrunc);
            Check("bugreport github url length guard & validation",
                  urlTrunc && ghUrl.Length <= BugReportCore.MaxIssueUrlLength &&
                  BugReportCore.IsSafeExternalUrl(ghUrl, true) &&
                  !BugReportCore.IsSafeExternalUrl("javascript:alert(1)", false) &&
                  !BugReportCore.IsSafeExternalUrl("https://evil.example.com/a", true),
                  "urlLen=" + ghUrl.Length);

            List<BugFileSpec> packSpecs = new List<BugFileSpec>();
            packSpecs.Add(new BugFileSpec { ZipPath = "logs/sample.log", CategoryCn = "运行日志", TextContent = rawLog, ApplyRedaction = true });
            packSpecs.Add(new BugFileSpec { ZipPath = "save/LiveSnapshot.Save", CategoryCn = "原始存档(.Save)", RawBytes = Encoding.UTF8.GetBytes("SecretPlayer_SavePayload"), ApplyRedaction = false });
            string bundleZip = Path.Combine(dir, "bundle.zip");
            string bundleDir = Path.Combine(dir, "bundle-unpack");
            BugPackResult bRes = BugReportCore.PackBundle(bundleZip, bri, packSpecs,
                BugReportCore.BuildIssueMarkdown(bri, "H:\\Games\\Tale of Wuxia", "", rawLog, packSpecs, "bundle.zip", 1024),
                BugReportCore.BuildReportJson(bri, "env", null, packSpecs, null, "bundle.zip"),
                null, "H:\\Games\\Tale of Wuxia", "C:\\Users\\SecretPlayer", "SecretPlayer", "MYPC");
            string exBundle = ZipExtract.Extract(bundleZip, bundleDir);
            string exMd = File.ReadAllText(Path.Combine(bundleDir, "ISSUE_REPORT.md"), Encoding.UTF8);
            string exJson = File.ReadAllText(Path.Combine(bundleDir, "report.json"), Encoding.UTF8);
            string exLog = File.ReadAllText(Path.Combine(bundleDir, "logs\\sample.log"), Encoding.UTF8);
            string exSave = File.ReadAllText(Path.Combine(bundleDir, "save\\LiveSnapshot.Save"), Encoding.UTF8);
            Check("bugreport PackBundle end-to-end",
                  bRes.Ok && exBundle == "OK" &&
                  exMd.IndexOf("SecretPlayer", StringComparison.Ordinal) < 0 &&
                  exJson.IndexOf("\"schema_version\": 1", StringComparison.Ordinal) >= 0 &&
                  exLog.IndexOf("<USERPROFILE>", StringComparison.Ordinal) >= 0 &&
                  exSave == "SecretPlayer_SavePayload",
                  "files=" + bRes.FileCount + " zip=" + bRes.ZipBytes);

            // ---- ModBus CollectDiagnostics isolation ----
            ModBus.ResetForTest();
            ModBus.RegisterDiagnostic("GoodMod", delegate { return "ok=1"; });
            ModBus.RegisterDiagnostic("BadMod", delegate { throw new Exception("diag fail"); });
            ModBus.RegisterDiagnostic("LongMod", delegate { return new string('Z', 500); });
            Dictionary<string, string> diagMap = ModBus.CollectDiagnostics(300);
            Check("modbus CollectDiagnostics isolation & cap",
                  diagMap.Count == 3 && diagMap["GoodMod"] == "ok=1" &&
                  diagMap["BadMod"].IndexOf("diagnostic provider error", StringComparison.Ordinal) >= 0 &&
                  diagMap["LongMod"].EndsWith("...[truncated]", StringComparison.Ordinal),
                  "count=" + diagMap.Count);
            ModBus.ResetForTest();

            // ---- SemVer & version constraint matching ----
            SemVer svA = default(SemVer), svB = default(SemVer), svPre = default(SemVer), svBad = default(SemVer);
            bool svParsed = SemVer.TryParse("v1.0.0", out svA) && SemVer.TryParse("1.2.3", out svB) &&
                            SemVer.TryParse("1.0.0-alpha.1", out svPre) && !SemVer.TryParse("not-a-ver", out svBad);
            Check("semver parse & prerelease compare",
                  svParsed && svB.CompareTo(svA) > 0 && svA.CompareTo(svPre) > 0,
                  "vA=" + svA + " vB=" + svB);
            Check("semver dependency range & game version",
                  SemVer.Satisfies(svB, ">=1.0.0 <2.0.0") && !SemVer.Satisfies(svB, "<1.2.0") &&
                  SemVer.MatchesGameVersion("1.0.3.*", "1.0.3.1") && !SemVer.MatchesGameVersion("1.0.2.*", "1.0.3.1"),
                  "range=ok gameMatch=ok");

            // ---- ModPackage Schema v2, community protection & PE stamp ----
            string v2Root = Path.Combine(dir, "TestV2Mod");
            Directory.CreateDirectory(v2Root);
            ModPackageInfo v2In = new ModPackageInfo();
            v2In.Id = "TestV2Mod";
            v2In.Name = "测试二期包";
            v2In.Version = "1.2.0";
            v2In.Author = "AuthorA";
            v2In.Contributors = "ContribB, ContribC";
            v2In.License = "MIT";
            v2In.Kind = "code";
            v2In.EntryDll = "payload\\TestV2Mod.dll";
            v2In.EntryNamespace = "TestV2Mod";
            v2In.MinApi = 1;
            v2In.HasMinApi = true;
            v2In.MaxApi = 2;
            v2In.SdkVersion = "1.0.0";
            v2In.GameVersion = "1.0.3.1";
            v2In.UpdateRepo = "example/testv2";
            string v2ModInfoPath = Path.Combine(v2Root, "modinfo.txt");
            ModPackage.WriteThirdPartyModInfo(v2ModInfoPath, v2In);
            ModMetaInfo v2Out = ModPackage.ReadModMeta(v2Root);
            Check("modpackage v2 meta preserve",
                  v2Out.Author == "AuthorA" && v2Out.Contributors == "ContribB, ContribC" &&
                  v2Out.License == "MIT" && v2Out.HasMinApi && v2Out.MinApi == 1 && v2Out.MaxApi == 2 &&
                  v2Out.SdkVersion == "1.0.0" && v2Out.GameVersion == "1.0.3.1" && v2Out.UpdateRepo == "example/testv2",
                  "author=" + v2Out.Author + " repo=" + v2Out.UpdateRepo);
            Check("modpackage community protected origin",
                  ModPackage.IsProtectedOrigin("builtin") && ModPackage.IsProtectedOrigin("community") &&
                  !ModPackage.IsProtectedOrigin("third_party"),
                  "builtin/community protected");

            string mgrDllPath = Environment.GetEnvironmentVariable("WUXIA_MGR_DLL");
            Dictionary<string, string> stampMap;
            int stampApi = 0;
            bool stampOk = !string.IsNullOrEmpty(mgrDllPath) && File.Exists(mgrDllPath) &&
                           ModPackage.TryReadAssemblyStamp(mgrDllPath, out stampMap) &&
                           stampMap.ContainsKey("id") && stampMap["id"] == "ModManager" &&
                           stampMap.ContainsKey("api") && int.TryParse(stampMap["api"], out stampApi) && stampApi >= 1;
            Check("modpackage PE ABI stamp scan", stampOk, "scanned=" + (!string.IsNullOrEmpty(mgrDllPath) ? Path.GetFileName(mgrDllPath) : "unset") + " api=" + stampApi);

            // ---- CompatChecker 7-dimension engine & upgrade preflight ----
            FrameworkEnv env = new FrameworkEnv();
            env.FrameworkVersion = "1.0.0";
            env.ApiVersion = 1;
            env.MinSupportedApi = 1;
            env.GameVersion = "1.0.3.1";

            List<ModCompatInput> cMods = new List<ModCompatInput>();
            ModCompatInput cHost = new ModCompatInput { Id = "ModManager", Name = "Mod管理器", Version = "1.0.0", Origin = "builtin", Enabled = true, Loaded = true, HasPayload = true, MinApi = 1, HasMinApi = true };
            ModCompatInput cAbiHigh = new ModCompatInput { Id = "TpAbiHigh", Name = "高API包", Version = "1.0.0", Origin = "third_party", Enabled = false, HasPayload = true, MinApi = 5, HasMinApi = true };
            ModCompatInput cDepBad = new ModCompatInput { Id = "TpDepBad", Name = "缺依赖包", Version = "1.0.0", Origin = "third_party", Enabled = false, HasPayload = true, MinApi = 1, HasMinApi = true, Requires = "MissingMod>=1.0.0, ModManager>=2.0.0", UpdateRepo = "user/depbad" };
            ModCompatInput cConflict = new ModCompatInput { Id = "TpConflict", Name = "冲突包", Version = "1.0.0", Origin = "third_party", Enabled = true, Loaded = true, HasPayload = true, MinApi = 1, HasMinApi = true, Conflicts = "ModManager", GameVersion = "1.0.2.0", NativeStatus = 21, RuntimeErrors = 2 };
            ModCompatInput cCleanLocal = new ModCompatInput { Id = "TpLocalOk", Name = "本地三方", Version = "1.0.0", Author = "ThirdDev", Origin = "third_party", Enabled = true, Loaded = true, HasPayload = true, MinApi = 1, HasMinApi = true, MaxApi = 1, SdkVersion = "1.0.0" };
            ModCompatInput cNoSdk = new ModCompatInput { Id = "TpNoSdk", Name = "缺SDK三方", Version = "1.0.0", Origin = "third_party", Enabled = false, HasPayload = true, MinApi = 1, HasMinApi = true };
            cMods.Add(cHost); cMods.Add(cAbiHigh); cMods.Add(cDepBad); cMods.Add(cConflict); cMods.Add(cCleanLocal); cMods.Add(cNoSdk);

            Dictionary<string, CompatReport> creps = CompatChecker.EvaluateAll(null, cMods, env);
            Check("compat min_api > framework error", creps["TpAbiHigh"].Worst == CompatSeverity.Error, creps["TpAbiHigh"].SummaryLine());
            Check("compat requires missing/version error", creps["TpDepBad"].Worst == CompatSeverity.Error, creps["TpDepBad"].SummaryLine());
            Check("compat conflicts/gamever/runtime findings",
                  creps["TpConflict"].Worst == CompatSeverity.Error && creps["TpConflict"].Findings.Count >= 3,
                  "findings=" + creps["TpConflict"].Findings.Count);
            Check("compat missing sdk meta warn",
                  creps["TpNoSdk"].Worst == CompatSeverity.Warn,
                  creps["TpNoSdk"].SummaryLine());
            Check("compat local non-github info badge",
                  creps["TpLocalOk"].Worst == CompatSeverity.Info && !creps["TpLocalOk"].IsGithubManaged,
                  creps["TpLocalOk"].SummaryLine());

            UpgradeTargetSpec upSpec = new UpgradeTargetSpec();
            upSpec.TargetFrameworkVersion = "1.2.0";
            upSpec.TargetApiVersion = 2;
            upSpec.TargetMinSupportedApi = 2;
            upSpec.TargetGameVersion = "1.0.3.1";
            upSpec.BreakingModIds.Add("TpDepBad");
            List<CompatReport> upReps = CompatChecker.EvaluateForUpgrade(null, cMods, env, upSpec);
            CompatReport upLocal = null, upDep = null;
            for (int i = 0; i < upReps.Count; i++)
            {
                if (upReps[i].ModId == "TpLocalOk") upLocal = upReps[i];
                if (upReps[i].ModId == "TpDepBad") upDep = upReps[i];
            }
            Check("compat upgrade preflight breaking warnings",
                  upLocal != null && upLocal.Worst == CompatSeverity.Error && upDep != null && upDep.Worst == CompatSeverity.Error,
                  "tpLocal=" + (upLocal != null ? upLocal.Worst.ToString() : "null"));

            // ---- UpdateCore JSON manifest, URL security, network fault tolerance & schedule ----
            Check("update URL & mirror whitelist security",
                  UpdateCore.IsSafeDownloadUrl("https://github.com/windyziheng/WuXiaMods/releases/download/v1.1.0/pkg.zip", "") &&
                  UpdateCore.IsSafeDownloadUrl("https://mirror.example.org/https://github.com/windyziheng/WuXiaMods/a.zip", "https://mirror.example.org/") &&
                  !UpdateCore.IsSafeDownloadUrl("http://github.com/windyziheng/WuXiaMods/a.zip", "") &&
                  !UpdateCore.IsSafeDownloadUrl("https://evil.example.com/a.zip", ""),
                  "whitelist=ok");
            Check("update offline/ratelimit/sha256 error classification",
                  UpdateCore.ClassifyError("OFFLINE", "").IndexOf("离线", StringComparison.Ordinal) >= 0 &&
                  UpdateCore.ClassifyError("RATE_LIMIT", "").IndexOf("受限", StringComparison.Ordinal) >= 0 &&
                  UpdateCore.ClassifyError("SHA256_MISMATCH", "abc").IndexOf("SHA-256", StringComparison.Ordinal) >= 0,
                  "errors classified");

            string updModsDir = Path.Combine(dir, "upd-mods");
            Directory.CreateDirectory(updModsDir);
            string chkTxt = Path.Combine(dir, "check.txt");
            string manJson = Path.Combine(dir, "manifest.json");
            File.WriteAllLines(chkTxt, new string[] {
                "ok=1",
                "tag=v1.1.0",
                "published_utc=2026-12-28T00:00:00Z",
                "html_url=https://github.com/windyziheng/WuXiaMods/releases/tag/v1.1.0",
                "zip_url=https://github.com/windyziheng/WuXiaMods/releases/download/v1.1.0/WuXiaMods-v1.1.0-Release.zip",
                "expected_sha256=" + new string('a', 64),
                "notes_b64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Release Notes Line 1")),
                "tp.TpDepBad=v2.0.0|https://github.com/user/depbad/releases/tag/v2.0.0|"
            }, Encoding.UTF8);
            File.WriteAllText(manJson, "{\"schema_version\":1,\"framework_version\":\"1.1.0\",\"api_version\":2,\"min_supported_api\":1,\"game_version\":\"1.0.3.1\",\"mods\":[{\"id\":\"ModManager\",\"name\":\"Mod管理器\",\"version\":\"1.1.0\",\"author\":\"MoChan\",\"source_origin\":\"builtin\"},{\"id\":\"CommunityNew\",\"name\":\"社区新Mod\",\"version\":\"1.0.0\",\"author\":\"Alice\",\"source_origin\":\"community\"}]}", Encoding.UTF8);
            UpdateCheckResult uRes = UpdateCore.ParseCheckOutput(chkTxt, manJson, env, cMods);
            Check("update ParseCheckOutput + MiniJson diff",
                  uRes.Ok && uRes.HasUpdate && uRes.RemoteFrameworkVersion == "1.1.0" &&
                  uRes.ModDiffs.Count == 2 && uRes.ModDiffs[0].DiffKind == "upgraded" &&
                  uRes.ModDiffs[1].DiffKind == "new" && uRes.ThirdPartyUpdates.Count == 1 && uRes.ThirdPartyUpdates[0].HasUpdate,
                  "diffs=" + uRes.ModDiffs.Count + " tpUpd=" + uRes.ThirdPartyUpdates.Count);

            DateTime nowUtc = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
            UpdateCore.SaveLastCheck(updModsDir, uRes, nowUtc);
            UpdateCore.MarkPendingRestart(updModsDir, "1.1.0");
            string cachedVer;
            bool cachedHasUpd;
            string pendVer = "";
            Check("update schedule cache & pending restart",
                  UpdateCore.TryReadCachedRemoteVersion(updModsDir, out cachedVer, out cachedHasUpd) &&
                  cachedVer == "1.1.0" && cachedHasUpd &&
                  !UpdateCore.ShouldAutoCheck(updModsDir, "off", nowUtc.AddHours(25)) &&
                  !UpdateCore.ShouldAutoCheck(updModsDir, "daily", nowUtc.AddHours(2)) &&
                  UpdateCore.ShouldAutoCheck(updModsDir, "daily", nowUtc.AddHours(25)) &&
                  UpdateCore.ShouldAutoCheck(updModsDir, "always", nowUtc.AddMinutes(1)) &&
                  UpdateCore.IsPendingRestart(updModsDir, out pendVer) && pendVer == "1.1.0",
                  "cached=" + cachedVer + " pending=" + pendVer);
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