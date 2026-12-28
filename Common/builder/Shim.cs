// Shim.cs - managed bootstrap for the game's single native mod slot.
// SHARED by ALL mods (part of Mods\Common, no mod names hardcoded here).
//
// Compiled with csc (compiler-checked), then linked into Mod.dll's native export
// via an ilasm stub. No hand-written machine code anywhere.
//
// What it does, mirroring the game's own mod entry contract:
//   1. LoadLibrary the ORIGINAL game hook (ModHook.dll) so asset bundles decrypt.
//   2. Call the original hook's _HelloWorld@0 if present.
//   3. Resolve the Mono embedding API from the already-loaded mono.dll (cdecl).
//   4. Read the mod manifest (Mods\mods.txt) and, for EVERY listed mod, open its
//      payload in the game's Mono domain and invoke <namespace>.Bootstrap.Run().
//      Each mod is fully guarded: a missing/failing mod never affects the others.
//      Without a manifest, falls back to scanning Mods\*\payload\*.dll
//      (namespace = DLL base name).
//
// Status bytes:
//   chain  -> Mods\Common\logs\native.txt   (8 = whole chain done)
//   mods   -> Mods\<name>\logs\native.txt   (8 = Bootstrap ran; 9 = disabled at startup, deferred to F9 live-load)
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace Shim
{
    public static class Entry
    {
        // ---- kernel32 ----
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr LoadLibraryA(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        // ---- mono embedding API (cdecl, verified by disassembling mono.dll) ----
        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_domain_get();
        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        static extern IntPtr mono_domain_assembly_open(IntPtr domain, string filename);
        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_assembly_get_image(IntPtr assembly);
        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        static extern IntPtr mono_class_from_name(IntPtr image, string ns, string name);
        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        static extern IntPtr mono_class_get_method_from_name(IntPtr klass, string name, int paramCount);
        [DllImport("mono.dll", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr mono_runtime_invoke(IntPtr method, IntPtr obj, IntPtr args, out IntPtr exc);

        static string Root;
        static string StatusPath;
        static Dictionary<string, bool> ManagerOverrides;

        // Called by the native export _HelloWorld@0 (ilasm stub forwards here).
        public static void Run()
        {
            Root = AppDomain.CurrentDomain.BaseDirectory;
            StatusPath = Path.Combine(Root, "Mods\\Common\\logs\\native.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StatusPath));
                ResetStatus(StatusPath);

                // 1. original hook (asset decryption). Keep its bytes untouched on disk.
                string hook = Path.Combine(Root, "ModHook.dll");
                IntPtr hHook = LoadLibraryA(hook);
                if (hHook == IntPtr.Zero) { Status(21); return; }

                // 2. original entry point, if any
                IntPtr pHello = GetProcAddress(hHook, "_HelloWorld@0");
                if (pHello != IntPtr.Zero)
                {
                    HelloFn fn = (HelloFn)Marshal.GetDelegateForFunctionPointer(pHello, typeof(HelloFn));
                    fn();
                }
                Status(2);

                // 3. mono is already loaded by the game; just bind the API
                IntPtr hMono = LoadLibraryA("mono.dll");
                if (hMono == IntPtr.Zero) { Status(23); return; }
                Status(3);

                IntPtr domain = mono_domain_get();
                if (domain == IntPtr.Zero) { Status(25); return; }
                Status(5);

                // 4. flush deferred uninstalls & upgrade .next payloads before loading
                FlushPendingDeletes(Root);

                // 5. load enabled manifest mods into the game's domain (guarded per mod;
                //    disabled mods are skipped here and live-loaded on demand in F9 ModManager)
                ManagerOverrides = LoadManagerOverrides(Root);
                string[][] mods = ReadManifest(Root);
                if (mods.Length == 0) { Status(28); return; }
                Status(7);
                foreach (string[] m in mods) LoadMod(m[0], m[1], m[2]);
                Status(8);
            }
            catch (Exception e)
            {
                try { File.AppendAllText(StatusPath, "\nERR " + e.GetType().Name + ": " + e.Message); } catch { }
                Status(27);
            }
        }

        static bool IsSafeFolderToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            string lower = token.ToLowerInvariant();
            if (lower == "common" || lower == "library" || lower == "modmanager" ||
                lower == "hotkeymanager" || lower == "dist" || lower == "examples") return false;
            for (int i = 0; i < token.Length; i++)
            {
                char c = token[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                          (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-';
                if (!ok) return false;
            }
            return !token.Contains("..");
        }

        static void FlushPendingDeletes(string root)
        {
            try
            {
                foreach (string rootOld in new string[] { Path.Combine(root, "Mod.dll.old"), Path.Combine(root, "Shim.dll.old") })
                {
                    try { if (File.Exists(rootOld)) File.Delete(rootOld); } catch { }
                }
                foreach (string rootNext in new string[] { Path.Combine(root, "Mod.dll.next"), Path.Combine(root, "Shim.dll.next") })
                {
                    try
                    {
                        if (File.Exists(rootNext))
                        {
                            string dstRoot = rootNext.Substring(0, rootNext.Length - 5);
                            if (File.Exists(dstRoot)) File.Delete(dstRoot);
                            File.Move(rootNext, dstRoot);
                        }
                    }
                    catch { }
                }
                string modsDir = Path.Combine(root, "Mods");
                try
                {
                    string pendingRestart = Path.Combine(modsDir, ".updater\\pending-restart.txt");
                    if (File.Exists(pendingRestart)) File.Delete(pendingRestart);
                }
                catch { }
                try
                {
                    if (Directory.Exists(modsDir))
                    {
                        foreach (string modSub in Directory.GetDirectories(modsDir))
                        {
                            string pDir = Path.Combine(modSub, "payload");
                            if (!Directory.Exists(pDir)) continue;
                            foreach (string oldDll in Directory.GetFiles(pDir, "*.dll.old"))
                            {
                                try { File.Delete(oldDll); } catch { }
                            }
                            foreach (string nextDll in Directory.GetFiles(pDir, "*.dll.next"))
                            {
                                try
                                {
                                    string dstDll = nextDll.Substring(0, nextDll.Length - 5);
                                    if (File.Exists(dstDll)) File.Delete(dstDll);
                                    File.Move(nextDll, dstDll);
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }

                string pendingFile = Path.Combine(modsDir, ".pending-delete.txt");
                if (!File.Exists(pendingFile)) return;
                List<string> remaining = new List<string>();
                foreach (string raw in File.ReadAllLines(pendingFile))
                {
                    string id = raw.Trim();
                    if (!IsSafeFolderToken(id)) continue;
                    string target = Path.Combine(modsDir, id);
                    if (!Directory.Exists(target)) continue;
                    if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                    {
                        ChainNote("WARN pending-delete skipped reparse point: " + id);
                        continue;
                    }
                    try
                    {
                        Directory.Delete(target, true);
                        ChainNote("CLEANED uninstalled mod dir: " + id);
                    }
                    catch (Exception ex)
                    {
                        remaining.Add(id);
                        ChainNote("WARN pending-delete deferred (" + id + "): " + ex.Message);
                    }
                }
                if (remaining.Count == 0) File.Delete(pendingFile);
                else File.WriteAllLines(pendingFile, remaining.ToArray());
            }
            catch { }
        }

        // 读取 Mods\manager.txt 中的显式启停覆盖（纯 System.IO，无 Unity 依赖）。
        public static Dictionary<string, bool> LoadManagerOverrides(string root)
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = Path.Combine(root, "Mods\\manager.txt");
                if (!File.Exists(path)) return map;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] p = line.Split('|');
                    if (p.Length < 2) continue;
                    string folder = p[0].Trim();
                    if (folder.Length == 0) continue;
                    map[folder] = p[1].Trim() != "0";
                }
            }
            catch { }
            return map;
        }

        static bool IsCoreMod(string folder)
        {
            return string.Equals(folder, "ModManager", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(folder, "HotkeyManager", StringComparison.OrdinalIgnoreCase);
        }

        // 启动启停裁决（与公共层 ManagerState.IsEnabled 严格同源）：
        //   1. 核心模块（ModManager / HotkeyManager）永远强制启用
        //   2. Mods\manager.txt 用户覆盖优先
        //   3. Mods\<folder>\modinfo.txt 的 default_enabled（缺省为 true）
        public static bool IsStartupEnabled(string root, string folder, Dictionary<string, bool> overrides)
        {
            if (IsCoreMod(folder)) return true;
            bool ov;
            if (overrides != null && overrides.TryGetValue(folder, out ov)) return ov;
            try
            {
                string info = Path.Combine(root, "Mods\\" + folder + "\\modinfo.txt");
                if (!File.Exists(info)) return true;
                foreach (string raw in File.ReadAllLines(info))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    if (!string.Equals(k, "default_enabled", StringComparison.OrdinalIgnoreCase)) continue;
                    string v = line.Substring(eq + 1).Trim().ToLowerInvariant();
                    if (v == "0" || v == "false" || v == "off" || v == "no") return false;
                    if (v == "1" || v == "true" || v == "on" || v == "yes") return true;
                }
            }
            catch { }
            return true;
        }

        // The mod list: { folder, payload path relative to Mods\, Bootstrap namespace }.
        // Manifest first (Mods\mods.txt, one "folder|dll|namespace" line per mod);
        // without it, scan Mods\*\payload\*.dll and use the DLL base name as namespace.
        // Public so the parsing can be unit-tested outside the game.
        public static string[][] ReadManifest(string root)
        {
            List<string[]> entries = new List<string[]>();
            string modsDir = Path.Combine(root, "Mods");
            string manifest = Path.Combine(modsDir, "mods.txt");

            if (File.Exists(manifest))
            {
                foreach (string raw in File.ReadAllLines(manifest))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    string[] parts = line.Split('|');
                    if (parts.Length != 3) continue;
                    string folder = parts[0].Trim();
                    string dll = parts[1].Trim();
                    string ns = parts[2].Trim();
                    if (folder.Length == 0 || dll.Length == 0 || ns.Length == 0) continue;
                    entries.Add(new string[] { folder, dll, ns });
                }
                return entries.ToArray();
            }

            if (!Directory.Exists(modsDir)) return new string[0][];
            foreach (string dir in Directory.GetDirectories(modsDir))
            {
                string payloadDir = Path.Combine(dir, "payload");
                if (!Directory.Exists(payloadDir)) continue;
                foreach (string dll in Directory.GetFiles(payloadDir, "*.dll"))
                {
                    string rel = Path.GetFileName(dir) + "\\payload\\" + Path.GetFileName(dll);
                    entries.Add(new string[] { Path.GetFileName(dir), rel, Path.GetFileNameWithoutExtension(dll) });
                }
            }
            return entries.ToArray();
        }

        // Load one payload into the same Mono domain and run its <ns>.Bootstrap.Run().
        // Never throws back to the caller; writes the mod's own native status
        // (8 = ok, 9 = disabled at startup) into Mods\<folder>\logs so it is diagnosable.
        static void LoadMod(string folder, string relDll, string ns)
        {
            string modRoot = Path.Combine(Root, "Mods\\" + folder);
            string statusPath = Path.Combine(modRoot, "logs\\native.txt");
            try
            {
                if (!IsStartupEnabled(Root, folder, ManagerOverrides))
                {
                    ChainNote("SKIP " + folder + " (disabled)");
                    if (Directory.Exists(modRoot))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(statusPath));
                        ResetStatus(statusPath);
                        ModStatus(statusPath, 9);
                    }
                    return;
                }

                string dll = Path.Combine(Root, "Mods\\" + relDll);
                try
                {
                    string nextDll = dll + ".next";
                    if (File.Exists(nextDll))
                    {
                        if (File.Exists(dll)) File.Delete(dll);
                        File.Move(nextDll, dll);
                        ChainNote("APPLIED upgraded payload: " + relDll);
                    }
                    string oldDll = dll + ".old";
                    if (File.Exists(oldDll)) File.Delete(oldDll);
                }
                catch { }
                if (!File.Exists(dll))
                {
                    // mod not installed / disabled by DLL removal: skip, note in chain log
                    ChainNote("SKIP " + folder + " (missing " + relDll + ")");
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(statusPath));
                ResetStatus(statusPath);

                IntPtr domain = mono_domain_get();
                if (domain == IntPtr.Zero) { ModStatus(statusPath, 25); return; }
                IntPtr asm = mono_domain_assembly_open(domain, dll);
                if (asm == IntPtr.Zero) { ModStatus(statusPath, 26); return; }
                IntPtr image = mono_assembly_get_image(asm);
                if (image == IntPtr.Zero) { ModStatus(statusPath, 26); return; }
                IntPtr klass = mono_class_from_name(image, ns, "Bootstrap");
                if (klass == IntPtr.Zero) { ModStatus(statusPath, 26); return; }
                IntPtr method = mono_class_get_method_from_name(klass, "Run", 0);
                if (method == IntPtr.Zero) { ModStatus(statusPath, 26); return; }
                ModStatus(statusPath, 7);

                IntPtr exc;
                mono_runtime_invoke(method, IntPtr.Zero, IntPtr.Zero, out exc);
                if (exc != IntPtr.Zero)
                {
                    ChainNote("ERR " + folder + " (unhandled managed exception in Bootstrap.Run)");
                    try { File.AppendAllText(statusPath, "\nERR unhandled managed exception in Bootstrap.Run"); } catch { }
                    ModStatus(statusPath, 27);
                    return;
                }
                ModStatus(statusPath, 8);
            }
            catch (Exception e)
            {
                try { File.AppendAllText(statusPath, "\nERR " + e.GetType().Name + ": " + e.Message); } catch { }
                ModStatus(statusPath, 27);
            }
        }

        static void ResetStatus(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        static void ChainNote(string text)
        {
            try { File.AppendAllText(StatusPath, "\n" + text); } catch { }
        }

        static void ModStatus(string path, byte code)
        {
            try { WriteStatus(path, code); }
            catch { }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void HelloFn();

        static void Status(byte code)
        {
            try { WriteStatus(StatusPath, code); }
            catch { }
        }

        // Write the 8-byte status header, PRESERVING any appended note text
        // (SKIP/ERR lines) so diagnostics survive later status updates.
        static void WriteStatus(string path, byte code)
        {
            byte[] tail = new byte[0];
            if (File.Exists(path))
            {
                byte[] old = File.ReadAllBytes(path);
                if (old.Length > 8)
                {
                    tail = new byte[old.Length - 8];
                    Array.Copy(old, 8, tail, 0, tail.Length);
                }
            }
            byte[] b = new byte[8 + tail.Length];
            b[0] = code;
            b[4] = 1; // call count
            Array.Copy(tail, 0, b, 8, tail.Length);
            File.WriteAllBytes(path, b);
        }
    }
}
