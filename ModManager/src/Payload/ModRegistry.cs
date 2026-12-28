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
        public string Kind = "code";  // code = DLL 负载；data = 外部官方通道数据 Mod（联接）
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
        public string Contributors = "";
        public string License = "";
        public string Description = "";
        public string LoadPhase = ""; // boot / title / scene（来自 modinfo.txt）
        public string Origin = "builtin"; // builtin | community | third_party
        public string Homepage = "";
        public string UpdateRepo = "";
        public int MinApi = 1;
        public bool HasMinApi;
        public int MaxApi;
        public string SdkVersion = "";
        public string GameVersionDecl = "";
        public string Requires = "";
        public string Conflicts = "";
        public bool HasHybridData;
        public string Source;         // data：源包出处（仅展示）
        public string DataState;      // data：DataMod.Status 结果码
        public string DataModVersion = "";
        public CompatReport Compat;

        public bool IsGithubManaged
        {
            get
            {
                if (Origin == "builtin" || Origin == "community") return true;
                return CompatChecker.IsValidRepoSlug(UpdateRepo);
            }
        }

        public string Status
        {
            get
            {
                if (Kind == "data") return DataState ?? "absent";
                if (!HasPayload) return "missing";
                if (!Loaded) return Enabled ? "unloaded" : "disabled";
                return Enabled ? "running" : "dormant";
            }
        }

        public string StatusCn
        {
            get
            {
                if (Kind == "data")
                {
                    switch (Status)
                    {
                        case "linked": return "已链接";
                        case "unlinked": return "未链接";
                        case "version-mismatch": return "版本不符";
                        case "no-library": return "库缺失";
                        case "broken": return "链接异常";
                        default: return "缺失";
                    }
                }
                switch (Status)
                {
                    case "missing": return "缺失";
                    case "unloaded": return "未加载";
                    case "running": return "运行中";
                    case "disabled": return "已停用";
                    default: return "已停用";
                }
            }
        }
    }

    public static class ModRegistry
    {
        static List<ModRecord> cachedList;
        static long cachedStamp = -1L;
        static Dictionary<string, Assembly> asmByPath;
        static Dictionary<string, Assembly> asmByName;
        static int asmCountSnapshot = -1;

        public static string ModsDir
        {
            get { return Directory.GetParent(Mod.Root).FullName; }
        }

        public static void Invalidate()
        {
            cachedList = null;
            cachedStamp = -1L;
        }

        public static void InvalidateAssemblies()
        {
            asmByPath = null;
            asmByName = null;
            asmCountSnapshot = -1;
            Invalidate();
        }

        static long FileStamp(string path)
        {
            if (!File.Exists(path)) return 0L;
            try
            {
                FileInfo fi = new FileInfo(path);
                return fi.LastWriteTimeUtc.Ticks ^ (fi.Length * 397L);
            }
            catch { return 0L; }
        }

        // 轻量状态指纹（仅 stat 3 个核心索引文件 + 当前已加载程序集数量，< 0.05ms）
        public static long ExternalStamp()
        {
            string dir = ModsDir;
            long h = 17L;
            h = h * 31L + FileStamp(Path.Combine(dir, "mods.txt"));
            h = h * 31L + FileStamp(Path.Combine(dir, "manager.txt"));
            h = h * 31L + FileStamp(Path.Combine(dir, "datamerge.txt"));
            try { h = h * 31L + AppDomain.CurrentDomain.GetAssemblies().Length; } catch { }
            return h;
        }

        static void EnsureAsmIndex()
        {
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            if (asmByPath != null && asmCountSnapshot == all.Length) return;
            asmCountSnapshot = all.Length;
            asmByPath = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
            asmByName = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < all.Length; i++)
            {
                Assembly a = all[i];
                try
                {
                    string loc = a.Location;
                    if (!string.IsNullOrEmpty(loc)) asmByPath[Path.GetFullPath(loc)] = a;
                }
                catch { }
                try
                {
                    string n = a.GetName().Name;
                    if (!string.IsNullOrEmpty(n) && !asmByName.ContainsKey(n)) asmByName[n] = a;
                }
                catch { }
            }
        }

        public static List<ModRecord> Scan()
        {
            long stamp = ExternalStamp();
            if (cachedList != null && stamp == cachedStamp)
                return cachedList;

            EnsureAsmIndex();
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
                    if (DataMod.IsReparsePoint(dir)) continue;   // 版本目录联接等，防穿透
                    string folder = Path.GetFileName(dir);
                    if (seen.ContainsKey(folder)) continue;
                    string payloadDir = Path.Combine(dir, "payload");
                    if (!Directory.Exists(payloadDir)) continue;
                    string[] dlls = Directory.GetFiles(payloadDir, "*.dll");
                    if (dlls.Length == 0) continue;
                    ModMetaInfo meta = ModPackage.ReadModMeta(dir);
                    string chosenRel = (meta.EntryDll.Length > 0 && File.Exists(Path.Combine(dir, meta.EntryDll)))
                        ? meta.EntryDll
                        : ("payload\\" + Path.GetFileName(dlls[0]));
                    string chosenNs = meta.EntryNamespace.Length > 0
                        ? meta.EntryNamespace
                        : Path.GetFileNameWithoutExtension(chosenRel);
                    ModRecord r = NewRecord(folder);
                    r.Dll = folder + "\\" + chosenRel;
                    r.Ns = chosenNs;
                    r.HasPayload = true;
                    Finish(r, state);
                    list.Add(r);
                    seen[folder] = true;
                }
            }
            catch { }

            // 外部官方通道数据 Mod（datamod.txt 标记目录；启停=联接建撤，见 DataMod）
            try
            {
                string gv = GameVersion();
                foreach (DataModRecord d in DataMod.ListRecords(ModsDir))
                {
                    if (!string.IsNullOrEmpty(d.OwnerMod))
                    {
                        ModRecord host = null;
                        for (int hi = 0; hi < list.Count; hi++)
                            if (string.Equals(list[hi].Folder, d.OwnerMod, StringComparison.OrdinalIgnoreCase)) { host = list[hi]; break; }
                        if (host != null)
                        {
                            host.Kind = "hybrid";
                            host.HasHybridData = true;
                            host.Source = d.Source;
                            host.DataState = DataMod.Status(ModsDir, d.Id, gv);
                            host.DataModVersion = d.ModVersion ?? "";
                            continue;
                        }
                    }
                    if (seen.ContainsKey(d.Id)) continue;
                    ModRecord r = NewRecord(d.Id);
                    r.Kind = "data";
                    r.Origin = "third_party";
                    r.HasPayload = false;
                    r.Name = d.Name;
                    r.Version = d.Version ?? "";
                    r.Author = d.Author ?? "";
                    r.Description = d.Description ?? "";
                    r.Source = d.Source;
                    r.DataState = DataMod.Status(ModsDir, d.Id, gv);
                    r.DataModVersion = d.ModVersion ?? "";
                    ModState s;
                    if (state.TryGetValue(d.Id, out s)) { r.Enabled = s.Enabled; r.Priority = s.Priority; }
                    else { r.Enabled = false; r.Priority = 0; }
                    list.Add(r);
                    seen[d.Id] = true;
                }
            }
            catch { }

            EvaluateCompatAll(list);
            cachedList = list;
            cachedStamp = stamp;
            return list;
        }

        static void EvaluateCompatAll(List<ModRecord> list)
        {
            try
            {
                string modsDir = ModsDir;
                FrameworkEnv env = CompatChecker.ReadFrameworkEnv(modsDir, GameVersion());
                List<ModCompatInput> inputs = new List<ModCompatInput>(list.Count);
                for (int i = 0; i < list.Count; i++)
                    inputs.Add(ToCompatInput(modsDir, list[i]));
                Dictionary<string, CompatReport> reports = CompatChecker.EvaluateAll(modsDir, inputs, env);
                for (int i = 0; i < list.Count; i++)
                {
                    CompatReport cr;
                    if (reports.TryGetValue(list[i].Folder, out cr)) list[i].Compat = cr;
                }
            }
            catch { }
        }

        public static ModCompatInput ToCompatInput(string modsDir, ModRecord r)
        {
            ModCompatInput m = new ModCompatInput();
            m.Id = r.Folder;
            m.Name = r.Name;
            m.Version = r.Version;
            m.Author = r.Author;
            m.Contributors = r.Contributors;
            m.Origin = r.Origin;
            m.Kind = r.Kind;
            m.Enabled = r.Enabled;
            m.Loaded = r.Loaded;
            m.HasPayload = r.HasPayload;
            m.DllPath = (r.HasPayload && !string.IsNullOrEmpty(r.Dll)) ? Path.Combine(modsDir, r.Dll) : "";
            m.LoadedAsm = r.Asm;
            m.MinApi = r.MinApi;
            m.HasMinApi = r.HasMinApi;
            m.MaxApi = r.MaxApi;
            m.SdkVersion = r.SdkVersion;
            m.GameVersion = r.GameVersionDecl;
            m.UpdateRepo = r.UpdateRepo;
            m.Requires = r.Requires;
            m.Conflicts = r.Conflicts;
            m.DataState = r.DataState;
            m.DataModVersion = r.DataModVersion;
            m.NativeStatus = ReadModNativeCode(r.Root);
            m.RuntimeErrors = ReadAsmErrorsCount(r.Asm);
            return m;
        }

        static int ReadModNativeCode(string modRoot)
        {
            try
            {
                string p = Path.Combine(modRoot, "logs\\native.txt");
                if (!File.Exists(p)) return -1;
                byte[] b = File.ReadAllBytes(p);
                return b.Length >= 8 ? b[0] : -1;
            }
            catch { return -1; }
        }

        static int ReadAsmErrorsCount(Assembly asm)
        {
            if (asm == null) return 0;
            try
            {
                Type et = asm.GetType("WuxiaMod.Errors", false);
                PropertyInfo pt = et != null ? et.GetProperty("Total", BindingFlags.Public | BindingFlags.Static) : null;
                if (pt != null)
                {
                    object v = pt.GetValue(null, null);
                    if (v is int) return (int)v;
                }
            }
            catch { }
            return 0;
        }

        // 游戏版本（GameGlobal.m_strVersion，静态字段反射；进程内缓存）。
        static string gameVersion;
        public static string GameVersion()
        {
            if (gameVersion != null) return gameVersion.Length > 0 ? gameVersion : null;
            string v = null;
            try
            {
                Type t = Util.Find("GameGlobal");
                if (t != null)
                {
                    FieldInfo f = t.GetField("m_strVersion", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (f != null) v = f.GetValue(null) as string;
                }
            }
            catch { }
            gameVersion = v ?? "";
            return v;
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
            else
            {
                ModState def = ManagerState.DefaultOf(ModsDir, r.Folder);
                r.Enabled = def.Enabled;
                r.Priority = def.Priority;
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
                    if (kv.TryGetValue("version", out v)) r.Version = v.Trim();
                    if (kv.TryGetValue("author", out v)) r.Author = v.Trim();
                    if (kv.TryGetValue("contributors", out v)) r.Contributors = v.Trim();
                    if (kv.TryGetValue("license", out v)) r.License = v.Trim();
                    if (kv.TryGetValue("description", out v)) r.Description = v;
                    if (kv.TryGetValue("load_phase", out v)) r.LoadPhase = v.Trim();
                    if (kv.TryGetValue("source_origin", out v))
                    {
                        string o = v.Trim().ToLowerInvariant();
                        if (o == "third_party" || o == "community" || o == "builtin") r.Origin = o;
                    }
                    if (kv.TryGetValue("homepage", out v)) r.Homepage = v.Trim();
                    if (kv.TryGetValue("update_repo", out v)) r.UpdateRepo = v.Trim();
                    if (kv.TryGetValue("sdk_version", out v)) r.SdkVersion = v.Trim();
                    if (kv.TryGetValue("game_version", out v)) r.GameVersionDecl = v.Trim();
                    int parsedInt;
                    if (kv.TryGetValue("min_api", out v) && int.TryParse(v.Trim(), out parsedInt) && parsedInt > 0)
                    {
                        r.MinApi = parsedInt; r.HasMinApi = true;
                    }
                    else if (kv.TryGetValue("api_version", out v) && int.TryParse(v.Trim(), out parsedInt) && parsedInt > 0)
                    {
                        r.MinApi = parsedInt; r.HasMinApi = true;
                    }
                    if (kv.TryGetValue("max_api", out v) && int.TryParse(v.Trim(), out parsedInt) && parsedInt > 0)
                        r.MaxApi = parsedInt;
                    if (kv.TryGetValue("requires", out v)) r.Requires = v.Trim();
                    if (kv.TryGetValue("conflicts", out v)) r.Conflicts = v.Trim();
                    if (kv.TryGetValue("kind", out v) && string.Equals(v.Trim(), "hybrid", StringComparison.OrdinalIgnoreCase) && r.HasPayload)
                        r.Kind = "hybrid";
                }
            }
            catch { }
        }

        // Match by cached file location first (O(1)), then by simple assembly name (O(1)).
        static Assembly FindAsm(string dllRel)
        {
            EnsureAsmIndex();
            string full = Path.GetFullPath(Path.Combine(ModsDir, dllRel));
            Assembly hit;
            if (asmByPath != null && asmByPath.TryGetValue(full, out hit)) return hit;
            string name = Path.GetFileNameWithoutExtension(dllRel);
            if (asmByName != null && asmByName.TryGetValue(name, out hit)) return hit;
            return null;
        }
    }
}