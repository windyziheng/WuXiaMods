// ModRegistry.cs - discover every mod and its live state.
//
// Sources: Mods\mods.txt (manifest order), Mods\manager.txt (enabled/priority),
// Mods\<folder>\payload\*.dll (existence), the running Mono domain (loaded?),
// Mods\<folder>\modinfo.txt (display metadata).
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using WuxiaMod;

namespace ModManager
{
    public sealed class ModRecord
    {
        public string Folder;
        public string Dll;            // relative to Mods\ (null if unknown)
        public string Ns;             // Bootstrap namespace
        public string Root;           // Mods\<folder>
        public bool InManifest;
        public int Order = -1;        // manifest position (0-based)
        public bool HasPayload;
        public bool Loaded;
        public Assembly Asm;
        public bool Enabled = true;
        public int Priority;
        public string Name;
        public string Version = "";
        public string Author = "";
        public string Description = "";

        public string Status
        {
            get
            {
                if (!HasPayload) return "missing";
                if (!Loaded) return "unloaded";
                return Enabled ? "running" : "dormant";
            }
        }

        public string StatusCn
        {
            get
            {
                switch (Status)
                {
                    case "missing": return "缺失";
                    case "unloaded": return "未加载";
                    case "running": return "运行中";
                    default: return "已停用";
                }
            }
        }
    }

    public static class ModRegistry
    {
        public static string ModsDir
        {
            get { return Directory.GetParent(Mod.Root).FullName; }
        }

        public static List<ModRecord> Scan()
        {
            List<ModRecord> list = new List<ModRecord>();
            Dictionary<string, ModState> state = ManagerState.Load(ModsDir);
            List<ManifestEntry> manifest = ModManifest.Read(ModsDir);
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < manifest.Count; i++)
            {
                ManifestEntry e = manifest[i];
                ModRecord r = NewRecord(e.Folder);
                r.InManifest = true;
                r.Order = i;
                r.Dll = e.Dll;
                r.Ns = e.Namespace;
                r.HasPayload = File.Exists(Path.Combine(ModsDir, e.Dll));
                Finish(r, state);
                list.Add(r);
                seen[e.Folder] = true;
            }

            // folders carrying a payload but absent from the manifest (offer 加入清单)
            try
            {
                foreach (string dir in Directory.GetDirectories(ModsDir))
                {
                    string folder = Path.GetFileName(dir);
                    if (seen.ContainsKey(folder)) continue;
                    string payloadDir = Path.Combine(dir, "payload");
                    if (!Directory.Exists(payloadDir)) continue;
                    string[] dlls = Directory.GetFiles(payloadDir, "*.dll");
                    if (dlls.Length == 0) continue;
                    ModRecord r = NewRecord(folder);
                    r.Dll = folder + "\\payload\\" + Path.GetFileName(dlls[0]);
                    r.Ns = Path.GetFileNameWithoutExtension(dlls[0]);
                    r.HasPayload = true;
                    Finish(r, state);
                    list.Add(r);
                }
            }
            catch { }
            return list;
        }

        public static ModRecord Find(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            foreach (ModRecord r in Scan())
                if (string.Equals(r.Folder, folder, StringComparison.OrdinalIgnoreCase)) return r;
            return null;
        }

        static ModRecord NewRecord(string folder)
        {
            ModRecord r = new ModRecord();
            r.Folder = folder;
            r.Root = Path.Combine(ModsDir, folder);
            r.Name = folder;
            return r;
        }

        static void Finish(ModRecord r, Dictionary<string, ModState> state)
        {
            ModState s;
            if (state.TryGetValue(r.Folder, out s))
            {
                r.Enabled = s.Enabled;
                r.Priority = s.Priority;
            }
            if (r.HasPayload && r.Dll != null) r.Asm = FindAsm(r.Dll);
            r.Loaded = r.Asm != null;
            try
            {
                string info = Path.Combine(r.Root, "modinfo.txt");
                if (File.Exists(info))
                {
                    Dictionary<string, string> kv = ConfigFile.Read(info);
                    string v;
                    if (kv.TryGetValue("name", out v) && v.Length > 0) r.Name = v;
                    if (kv.TryGetValue("version", out v)) r.Version = v;
                    if (kv.TryGetValue("author", out v)) r.Author = v;
                    if (kv.TryGetValue("description", out v)) r.Description = v;
                }
            }
            catch { }
        }

        // Match by file location first (exact), then by simple assembly name.
        static Assembly FindAsm(string dllRel)
        {
            string full = Path.GetFullPath(Path.Combine(ModsDir, dllRel));
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            foreach (Assembly a in all)
            {
                try
                {
                    string loc = a.Location;
                    if (!string.IsNullOrEmpty(loc) &&
                        string.Equals(Path.GetFullPath(loc), full, StringComparison.OrdinalIgnoreCase))
                        return a;
                }
                catch { }
            }
            string name = Path.GetFileNameWithoutExtension(dllRel);
            foreach (Assembly a in all)
            {
                try
                {
                    if (string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase)) return a;
                }
                catch { }
            }
            return null;
        }
    }
}