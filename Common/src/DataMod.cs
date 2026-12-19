// DataMod.cs - 外部官方通道数据 Mod 的导入/启停/多 Mod 优先级合并（v2）。
//
// 属于 COMMON 层：纯 .NET（不依赖 UnityEngine），同时编入各负载与离线 CLI
// （builder\DataModTool.cs）。设计见 ModManager\docs\datamods-plan.md。
//
// v2 合并视图（多数据 Mod 共存）：
//   启用集合按 manager.txt 优先级降序（同优先级按 id 升序）逐文件裁决：
//   相对路径重合时优先级高者胜出（导入时自动按数据量赋优先级：越大越低，
//   故重合时数据量小的 Mod 优先）。胜出文件以**同卷硬链接**落入游戏侧合并目录
//   （Mods\<游戏版本>\ 与 Image\<子目录>\，真实目录树）；硬链接失败回退拷贝。
//   启停/改优先级/导入移除后重建合并视图；全局账本 Mods\datamerge.txt 记录
//   本能力创建的每个文件/目录，撤除只按账本、绝不触碰账本外内容。
//
// 核心不变量（无侵入性硬保证）：
//   1. 源包只读：Import 仅从源包拷贝到 Mods\Library\<id>\，绝不写源包。
//   2. 只增不毁：合并根目录若含账本外文件 → 拒绝合并；游戏原文件永不触碰。
//   3. 撤除按账本：文件逐条删、目录仅空删（非递归）；reparse point 一律跳过。
//   4. 硬链接/拷贝都指向库副本内容；库副本删除前必先撤合并视图。
//
// 文件契约：
//   Mods\<id>\datamod.txt   标记+元数据（key=value，含 bytes=载荷字节数）
//   Mods\datamerge.txt      合并账本：V|<游戏版本> 头 + F|< dest>|<src>|<id> / D|<dir>
//   Mods\<id>\links.txt     v1 联接账本（仅遗留清理读取）
//   Mods\Library\<id>\      导入时拷贝的包副本（Mods\ 与 Image\ 两棵树）
//   Mods\manager.txt        启停+优先级复用 ManagerState（数据 Mod 无 Runner 门控）
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WuxiaMod
{
    // 包布局探测结果：官方通道数据 Mod = Mods\<版本>\Config\TextFiles + 可选 Image\<子目录>；
    // 或扁平变体：包根（或根\TextFiles、根\Config\TextFiles）直接放 UTF-16LE 表 txt。
    public sealed class DataModLayout
    {
        public string Root;                 // 包根（源包或库副本）
        public string VersionDirName;       // 如 "1.0.3.0"；扁平变体导入后归一为 "flat"
        public string VersionDir;           // 绝对路径 <root>\Mods\<版本>
        public List<string> ImageNames;     // Image 一级子目录名（如 MapHead）
        public List<string> ImageDirs;      // 对应绝对路径
        public List<string> FlatTextFiles;  // 扁平变体：表 txt 绝对路径（导入时归一进标准树）
    }

    public sealed class DataModRecord
    {
        public string Id;
        public string Source;               // 源包绝对路径（仅记录出处，运行期不依赖）
        public string ModVersion;           // 包内版本目录名
        public string GameVersion;          // 导入时的游戏版本（可空；Enable 时可覆盖）
        public string Name;
        public string Version;
        public string Author;
        public string Description;
        public string Imported;             // UTC ISO
        public long Bytes;                  // 载荷字节数（自动优先级依据）
        public string MarkerDir;            // Mods\<id>
        public string LibraryDir;           // Mods\Library\<id>
    }

    // 合并计划中的一条文件裁决。
    public sealed class DataFilePlan
    {
        public string Rel;        // 相对合并根的路径（Mods 树相对版本目录；Image 树相对 Image）
        public bool IsImage;
        public string Src;        // 胜出源文件（库内绝对路径）
        public string Id;         // 提供者
        public bool Won;          // 该提供者是否胜出（否则被更高优先级覆盖）
    }

    public static class DataMod
    {
        // ── 路径 ────────────────────────────────────────────────
        public static string LibraryRoot(string modsDir)
        {
            return Path.Combine(modsDir, "Library");
        }

        public static string MarkerPath(string modsDir, string id)
        {
            // 标记集中存放：与库副本同目录（Mods\Library\<id>\datamod.txt），
            // 不在 Mod 仓库根目录散放数据 Mod 目录。
            return Path.Combine(Path.Combine(LibraryRoot(modsDir), id), "datamod.txt");
        }

        // v1 遗留标记位置（Mods\<id>\datamod.txt）→ 自动迁移到集中位置。
        static string LegacyMarkerPath(string modsDir, string id)
        {
            return Path.Combine(Path.Combine(modsDir, id), "datamod.txt");
        }

        static void MigrateLegacyMarker(string modsDir, string id)
        {
            try
            {
                string legacy = LegacyMarkerPath(modsDir, id);
                if (!File.Exists(legacy)) return;
                string now = MarkerPath(modsDir, id);
                if (File.Exists(now)) { File.Delete(legacy); }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(now));
                    File.Move(legacy, now);
                }
                string legacyDir = Path.GetDirectoryName(legacy);
                if (Directory.Exists(legacyDir) && Directory.GetFileSystemEntries(legacyDir).Length == 0)
                    Directory.Delete(legacyDir, false);
            }
            catch { }
        }

        public static string LinksPath(string modsDir, string id)
        {
            return Path.Combine(Path.Combine(modsDir, id), "links.txt");
        }

        public static string MergeLedgerPath(string modsDir)
        {
            return Path.Combine(modsDir, "datamerge.txt");
        }

        // ── 布局探测 ────────────────────────────────────────────
        // 返回 null = 不是官方通道数据 Mod 包。多个版本目录时取排序第一个。
        public static DataModLayout ProbeLayout(string root)
        {
            if (string.IsNullOrEmpty(root)) return null;
            root = Path.GetFullPath(root);
            string mods = Path.Combine(root, "Mods");
            DataModLayout lay = new DataModLayout();
            lay.Root = root;
            lay.ImageNames = new List<string>();
            lay.ImageDirs = new List<string>();
            lay.FlatTextFiles = new List<string>();
            if (Directory.Exists(mods))
            {
                List<string> vers = new List<string>();
                foreach (string dir in Directory.GetDirectories(mods))
                {
                    if (IsReparsePoint(dir)) continue;
                    if (Directory.Exists(Path.Combine(dir, "Config\\TextFiles")))
                        vers.Add(dir);
                }
                vers.Sort(StringComparer.OrdinalIgnoreCase);
                if (vers.Count > 0)
                {
                    lay.VersionDir = vers[0];
                    lay.VersionDirName = Path.GetFileName(vers[0]);
                }
            }
            string image = Path.Combine(root, "Image");
            if (Directory.Exists(image))
            {
                List<string> names = new List<string>(Directory.GetDirectories(image));
                names.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string dir in names)
                {
                    if (IsReparsePoint(dir)) continue;
                    lay.ImageNames.Add(Path.GetFileName(dir));
                    lay.ImageDirs.Add(dir);
                }
            }
            // 扁平变体：无标准版本树时，收根/根\TextFiles/根\Config\TextFiles 下的 UTF-16LE 表 txt
            // （说明文档如 ALI213.txt 为 UTF-8/GBK，凭 BOM 排除）。
            if (lay.VersionDir == null)
            {
                List<string> dirs = new List<string>();
                dirs.Add(root);
                dirs.Add(Path.Combine(root, "TextFiles"));
                dirs.Add(Path.Combine(root, "Config\\TextFiles"));
                foreach (string d in dirs)
                {
                    if (!Directory.Exists(d)) continue;
                    List<string> fs = new List<string>(Directory.GetFiles(d, "*.txt"));
                    fs.Sort(StringComparer.OrdinalIgnoreCase);
                    foreach (string f in fs)
                        if (IsUtf16Le(f)) lay.FlatTextFiles.Add(Path.GetFullPath(f));
                }
            }
            if (lay.VersionDir == null && lay.ImageNames.Count == 0 && lay.FlatTextFiles.Count == 0) return null;
            return lay;
        }

        // UTF-16LE BOM（FF FE）= 官方通道表文件签名。
        public static bool IsUtf16Le(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                    return fs.Length >= 2 && fs.ReadByte() == 0xFF && fs.ReadByte() == 0xFE;
            }
            catch { return false; }
        }

        // 默认 id：包目录名净化；ALI213 命名惯例去前后缀。
        public static string DefaultId(string sourceRoot)
        {
            string name = Path.GetFileName(Path.GetFullPath(sourceRoot).TrimEnd('\\'));
            foreach (string ext in new string[] { ".rar", ".zip", ".7z" })
                if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - ext.Length);
            const string prefix = "ALI213-Tales.of.Wuxia.";
            const string prefix2 = "ALI213-Tale.of.Wuxia.";
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                name = name.Substring(prefix.Length);
            else if (name.StartsWith(prefix2, StringComparison.OrdinalIgnoreCase))
                name = name.Substring(prefix2.Length);
            if (name.EndsWith(".mod", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return SanitizeId(name);
        }

        public static string SanitizeId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            StringBuilder sb = new StringBuilder();
            foreach (char c in raw)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                    (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-')
                    sb.Append(c);
                else sb.Append('-');
            }
            string id = sb.ToString().Trim('-', '.', '_');
            if (id.Length == 0) return null;
            // 保留名：避免与套件目录/游戏通道冲突
            string lower = id.ToLowerInvariant();
            if (lower == "library" || lower == "common" || lower == "modmanager" ||
                lower == "hotkeymanager" || lower == "logs" || lower == "payload") return null;
            return id;
        }

        // 自动优先级：数据量越大优先级越低（沿用 manager.txt 整数优先级，高者胜重合）。
        public static int AutoPriority(long bytes)
        {
            long mb = bytes / 1048576;
            if (mb > 100000) mb = 100000;
            return -(int)mb;
        }

        // ── 记录读写 ────────────────────────────────────────────
        public static DataModRecord ReadRecord(string modsDir, string id)
        {
            MigrateLegacyMarker(modsDir, id);
            string marker = MarkerPath(modsDir, id);
            if (!File.Exists(marker)) return null;
            DataModRecord r = new DataModRecord();
            r.Id = id;
            r.MarkerDir = Path.Combine(LibraryRoot(modsDir), id);
            r.LibraryDir = r.MarkerDir;
            r.Name = id;
            foreach (string raw in File.ReadAllLines(marker, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                if (k == "source") r.Source = v;
                else if (k == "modversion") r.ModVersion = v;
                else if (k == "gameversion") r.GameVersion = v;
                else if (k == "name" && v.Length > 0) r.Name = v;
                else if (k == "version") r.Version = v;
                else if (k == "author") r.Author = v;
                else if (k == "description") r.Description = v;
                else if (k == "imported") r.Imported = v;
                else if (k == "bytes") { long b; if (long.TryParse(v, out b)) r.Bytes = b; }
            }
            return r;
        }

        // 列出全部数据 Mod（集中存放于 Mods\Library\<id>\datamod.txt；含遗留迁移）。
        public static List<DataModRecord> ListRecords(string modsDir)
        {
            List<DataModRecord> list = new List<DataModRecord>();
            if (!Directory.Exists(modsDir)) return list;
            // 遗留标记先迁移（Mods\<id>\datamod.txt → Library\<id>\）
            try
            {
                foreach (string dir in Directory.GetDirectories(modsDir))
                {
                    if (IsReparsePoint(dir)) continue;
                    string id = Path.GetFileName(dir);
                    if (string.Equals(id, "Library", StringComparison.OrdinalIgnoreCase)) continue;
                    if (File.Exists(LegacyMarkerPath(modsDir, id))) MigrateLegacyMarker(modsDir, id);
                }
            }
            catch { }
            string libRoot = LibraryRoot(modsDir);
            if (!Directory.Exists(libRoot)) return list;
            List<string> dirs = new List<string>(Directory.GetDirectories(libRoot));
            dirs.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in dirs)
            {
                if (IsReparsePoint(dir)) continue;
                string id = Path.GetFileName(dir);
                if (id.StartsWith(".staging-", StringComparison.Ordinal)) continue;
                DataModRecord r = ReadRecord(modsDir, id);
                if (r != null) list.Add(r);
            }
            return list;
        }

        static void WriteRecord(string modsDir, DataModRecord r)
        {
            Directory.CreateDirectory(r.MarkerDir);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 外部数据 Mod 标记（由 DataMod 导入生成；勿手改 source 以外的键）");
            sb.AppendLine("source=" + (r.Source ?? ""));
            sb.AppendLine("modversion=" + (r.ModVersion ?? ""));
            sb.AppendLine("gameversion=" + (r.GameVersion ?? ""));
            sb.AppendLine("name=" + (r.Name ?? r.Id));
            sb.AppendLine("version=" + (r.Version ?? ""));
            sb.AppendLine("author=" + (r.Author ?? ""));
            sb.AppendLine("description=" + (r.Description ?? ""));
            sb.AppendLine("imported=" + (r.Imported ?? ""));
            sb.AppendLine("bytes=" + r.Bytes);
            File.WriteAllText(MarkerPath(modsDir, r.Id), sb.ToString(), Encoding.UTF8);
        }

        // ── 导入（源包只读 → 库副本 + 自动优先级；支持 rar/zip/7z 压缩包） ───
        public static string Import(string modsDir, string sourceRoot, string id,
            string gameVersion, string name, string author, string description)
        {
            modsDir = Path.GetFullPath(modsDir);
            string staged = null;
            string archive = null;
            if (File.Exists(sourceRoot) && IsArchivePath(sourceRoot))
            {
                archive = Path.GetFullPath(sourceRoot);
                staged = Path.Combine(LibraryRoot(modsDir), ".staging-" + DateTime.UtcNow.Ticks);
                string ex = ExtractArchive(archive, staged);
                if (!ex.StartsWith("OK", StringComparison.Ordinal))
                {
                    TryDeleteTree(staged);
                    return ex;
                }
                string root = FindPackageRoot(staged);
                if (root == null)
                {
                    TryDeleteTree(staged);
                    return "FAIL: 压缩包内未找到官方通道数据 Mod 布局（Mods\\<版本>\\Config\\TextFiles / 扁平表 txt / Image）";
                }
                sourceRoot = root;
            }
            else if (!Directory.Exists(sourceRoot))
            {
                return "FAIL: 源不存在（目录或 rar/zip/7z 压缩包）：" + sourceRoot;
            }
            try
            {
                return ImportCore(modsDir, sourceRoot, id, gameVersion, name, author, description, archive);
            }
            finally
            {
                if (staged != null) TryDeleteTree(staged);
            }
        }

        static void TryDeleteTree(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        static string ImportCore(string modsDir, string sourceRoot, string id,
            string gameVersion, string name, string author, string description, string archive)
        {
            modsDir = Path.GetFullPath(modsDir);
            DataModLayout lay = ProbeLayout(sourceRoot);
            if (lay == null)
                return "FAIL: 不是官方通道数据 Mod 包（需 Mods\\<版本>\\Config\\TextFiles 或 Image\\<子目录>）：" + sourceRoot;
            if (string.IsNullOrEmpty(id)) id = DefaultId(archive ?? sourceRoot);
            id = SanitizeId(id);
            if (id == null) return "FAIL: 无法生成合法 id";
            DataModRecord dup = ReadRecord(modsDir, id);
            if (dup != null)
                return "FAIL: 重复导入：id " + id + " 已存在（源 " + (dup.Source ?? "?") + "，当前" +
                    (ManagerState.IsEnabled(modsDir, id) ? "启用" : "停用") +
                    "）。无需重导：直接勾选启用；确需重导先移除（F9 移除数据Mod / mgr datamod remove " + id + "）。";
            string srcNorm = NormalPath(archive ?? sourceRoot);
            foreach (DataModRecord other in ListRecords(modsDir))
                if (other.Source != null && string.Equals(NormalPath(other.Source), srcNorm, StringComparison.OrdinalIgnoreCase))
                    return "FAIL: 重复导入：该源已导入为 " + other.Id + "，无需多份。直接启用 " + other.Id +
                        "；确需独立副本先移除旧导入或更换源。";

            string lib = Path.Combine(LibraryRoot(modsDir), id);
            if (Directory.Exists(lib))
                return "FAIL: 库目录已存在（残留？先 remove）：" + lib;

            int files = 0;
            long bytes = 0;
            string srcMods = Path.Combine(lay.Root, "Mods");
            if (Directory.Exists(srcMods))
                CopyTree(srcMods, Path.Combine(lib, "Mods"), ref files, ref bytes);
            string srcImage = Path.Combine(lay.Root, "Image");
            if (Directory.Exists(srcImage))
                CopyTree(srcImage, Path.Combine(lib, "Image"), ref files, ref bytes);
            // 扁平变体归一：表 txt 落入标准树 Mods\flat\Config\TextFiles\（合并引擎零改动）
            if (lay.FlatTextFiles.Count > 0)
            {
                string dst = Path.Combine(lib, "Mods\\flat\\Config\\TextFiles");
                Directory.CreateDirectory(dst);
                foreach (string f in lay.FlatTextFiles)
                {
                    string to = Path.Combine(dst, Path.GetFileName(f));
                    File.Copy(f, to, false);
                    File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(f));
                    files++;
                    bytes += new FileInfo(f).Length;
                }
            }

            DataModRecord r = new DataModRecord();
            r.Id = id;
            r.Source = archive ?? lay.Root;
            r.ModVersion = lay.VersionDirName ?? (lay.FlatTextFiles.Count > 0 ? "flat" : "");
            r.GameVersion = gameVersion ?? "";
            r.Name = (name != null && name.Length > 0) ? name : id;
            r.Version = "";
            r.Author = author ?? "";
            r.Description = description ?? "";
            r.Imported = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            r.Bytes = bytes;
            r.MarkerDir = Path.Combine(modsDir, id);
            r.LibraryDir = lib;
            WriteRecord(modsDir, r);
            int prio = AutoPriority(bytes);
            ManagerState.Set(modsDir, id, false, prio);   // 导入默认停用；数据量越大优先级越低

            return string.Format("OK: 已导入 {0}（{1} 文件 / {2:N1} MB，自动优先级 {3}）→ Library\\{0}；默认停用",
                id, files, bytes / 1048576.0, prio);
        }

        static void CopyTree(string src, string dst, ref int files, ref long bytes)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                File.Copy(f, to, false);
                File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(f));
                files++;
                bytes += new FileInfo(f).Length;
            }
            foreach (string d in Directory.GetDirectories(src))
                CopyTree(d, Path.Combine(dst, Path.GetFileName(d)), ref files, ref bytes);
        }

        // ── 合并计划（优先级裁决，不落盘） ───────────────────────
        // 启用集合按优先级降序、同优先级 id 升序；逐相对路径首见者胜。
        public static List<DataFilePlan> CollectPlan(string modsDir, string gameVersion)
        {
            List<DataFilePlan> plan = new List<DataFilePlan>();
            if (string.IsNullOrEmpty(gameVersion)) return plan;
            List<DataModRecord> enabled = new List<DataModRecord>();
            foreach (DataModRecord r in ListRecords(modsDir))
                if (ManagerState.IsEnabled(modsDir, r.Id) && Directory.Exists(r.LibraryDir))
                    enabled.Add(r);
            enabled.Sort(delegate(DataModRecord a, DataModRecord b)
            {
                int pa = ManagerState.Get(modsDir, a.Id).Priority;
                int pb = ManagerState.Get(modsDir, b.Id).Priority;
                if (pa != pb) return pb.CompareTo(pa);
                return string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            });
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (DataModRecord r in enabled)
            {
                DataModLayout lay = ProbeLayout(r.LibraryDir);
                if (lay == null) continue;
                if (lay.VersionDir != null)
                    AddTree(plan, seen, lay.VersionDir, false, r.Id);
                string img = Path.Combine(r.LibraryDir, "Image");
                if (Directory.Exists(img))
                    AddTree(plan, seen, img, true, r.Id);
            }
            return plan;
        }

        static void AddTree(List<DataFilePlan> plan, Dictionary<string, bool> seen,
            string baseDir, bool isImage, string id)
        {
            string prefix = Path.GetFullPath(baseDir).TrimEnd('\\') + "\\";
            foreach (string f in Directory.GetFiles(baseDir, "*", SearchOption.AllDirectories))
            {
                string full = Path.GetFullPath(f);
                if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string rel = full.Substring(prefix.Length);
                string key = (isImage ? "I:" : "M:") + rel;
                bool won = !seen.ContainsKey(key);
                if (won) seen[key] = true;
                DataFilePlan p = new DataFilePlan();
                p.Rel = rel; p.IsImage = isImage; p.Src = full; p.Id = id; p.Won = won;
                plan.Add(p);
            }
        }

        static string mergeInfoStamp;
        static Dictionary<string, int[]> mergeInfoCache = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);

        static string ComputeMergeStamp(string modsDir, string gameVersion)
        {
            long t1 = 0, t2 = 0;
            try
            {
                string p1 = MergeLedgerPath(modsDir);
                if (File.Exists(p1)) { FileInfo fi = new FileInfo(p1); t1 = fi.LastWriteTimeUtc.Ticks ^ (fi.Length * 131L); }
            }
            catch { }
            try
            {
                string p2 = Path.Combine(modsDir, "manager.txt");
                if (File.Exists(p2)) { FileInfo fi = new FileInfo(p2); t2 = fi.LastWriteTimeUtc.Ticks ^ (fi.Length * 131L); }
            }
            catch { }
            return (modsDir ?? "") + "|" + (gameVersion ?? "") + "|" + t1 + "|" + t2;
        }

        public static void InvalidateMergeCache()
        {
            mergeInfoStamp = null;
            mergeInfoCache.Clear();
        }

        // 某 Mod 的裁决统计：won=胜出文件数，overridden=被更高优先级覆盖数（按账本/状态时间戳缓存，避免重复递归扫盘）。
        public static int[] MergeInfo(string modsDir, string id, string gameVersion)
        {
            string stamp = ComputeMergeStamp(modsDir, gameVersion);
            if (!string.Equals(stamp, mergeInfoStamp, StringComparison.Ordinal))
            {
                mergeInfoCache.Clear();
                foreach (DataFilePlan p in CollectPlan(modsDir, gameVersion))
                {
                    int[] arr;
                    if (!mergeInfoCache.TryGetValue(p.Id, out arr))
                    {
                        arr = new int[2];
                        mergeInfoCache[p.Id] = arr;
                    }
                    if (p.Won) arr[0]++; else arr[1]++;
                }
                mergeInfoStamp = stamp;
            }
            int[] hit;
            if (!string.IsNullOrEmpty(id) && mergeInfoCache.TryGetValue(id, out hit))
                return new int[] { hit[0], hit[1] };
            return new int[] { 0, 0 };
        }

        // ── 合并账本 ────────────────────────────────────────────
        public static List<string[]> ReadMerge(string modsDir, out string ledgerVersion)
        {
            ledgerVersion = null;
            List<string[]> entries = new List<string[]>();
            string path = MergeLedgerPath(modsDir);
            if (!File.Exists(path)) return entries;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('|');
                if (p[0] == "V" && p.Length >= 2) { ledgerVersion = p[1]; continue; }
                if ((p[0] == "F" && p.Length >= 4) || (p[0] == "D" && p.Length >= 2))
                    entries.Add(p);
            }
            return entries;
        }

        static void WriteMerge(string modsDir, string gameVersion, List<string[]> entries)
        {
            string path = MergeLedgerPath(modsDir);
            if (entries.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# DataMod 合并账本：V|<游戏版本>；F|<dest>|<src>|<id>；D|<dir>。只记录本能力创建的路径");
            sb.AppendLine("V|" + gameVersion);
            foreach (string[] e in entries)
                sb.AppendLine(string.Join("|", e));
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        // ── 撤除合并视图（只按账本） ────────────────────────────
        static List<string> TeardownMerge(string modsDir)
        {
            List<string> problems = new List<string>();
            string gv;
            List<string[]> entries = ReadMerge(modsDir, out gv);
            // ExtractTextFile 的 FileStream 不 Dispose（实证：管理器无流字段，句柄属
            // 待终结垃圾）→ 撤除前强制 GC+终结，释放读句柄，避免 sharing violation。
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            List<string> dirs = new List<string>();
            foreach (string[] e in entries)
            {
                if (e[0] == "F")
                {
                    try
                    {
                        if (!File.Exists(e[1])) continue;
                        if (IsReparsePoint(e[1])) { problems.Add("reparse，跳过：" + e[1]); continue; }
                        DeleteWithRetry(e[1], problems);
                    }
                    catch (Exception ex) { problems.Add(e[1] + " → " + ex.Message); }
                }
                else dirs.Add(e[1]);
            }
            dirs.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
            foreach (string d in dirs)
            {
                try
                {
                    if (!Directory.Exists(d)) continue;
                    if (IsReparsePoint(d)) { problems.Add("reparse 目录，跳过：" + d); continue; }
                    Directory.Delete(d, false);   // 仅空删；非空=有账本外内容，保留
                }
                catch { /* 非空目录保留 */ }
            }
            // v1 遗留联接清理：合并根若仍是联接，按旧账本双校验撤除。
            string gameRoot = Path.GetFullPath(Path.Combine(modsDir, ".."));
            List<string> roots = new List<string>();
            if (gv != null) roots.Add(Path.Combine(modsDir, gv));
            foreach (DataModRecord r in ListRecords(modsDir))
            {
                DataModLayout lay = ProbeLayout(r.LibraryDir);
                if (lay == null) continue;
                foreach (string n in lay.ImageNames) roots.Add(Path.Combine(gameRoot, "Image\\" + n));
            }
            foreach (string root in roots)
            {
                if (!IsReparsePoint(root)) continue;
                bool removed = false;
                foreach (DataModRecord r in ListRecords(modsDir))
                    foreach (string[] l in ReadLinks(modsDir, r.Id))
                        if (string.Equals(l[0], root, StringComparison.OrdinalIgnoreCase))
                        {
                            try { RemoveJunctionVerified(l[0], l[1]); removed = true; }
                            catch (Exception ex) { problems.Add(root + " → " + ex.Message); }
                        }
                if (!removed) problems.Add("遗留联接无账本对应，保留：" + root);
            }
            return problems;
        }

        // 游戏可能对表文件持常开读句柄（sharing violation）：短重试；仍失败则保留并记账告警。
        static void DeleteWithRetry(string path, List<string> problems)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try { File.Delete(path); return; }
                catch (IOException)
                {
                    if (attempt == 2) { problems.Add(path + " → 句柄占用，保留"); return; }
                    System.Threading.Thread.Sleep(300);
                }
                catch (Exception ex) { problems.Add(path + " → " + ex.Message); return; }
            }
        }

        // ── 重建合并视图 ────────────────────────────────────────
        public static string Rebuild(string modsDir, string gameVersion)
        {
            modsDir = Path.GetFullPath(modsDir);
            if (string.IsNullOrEmpty(gameVersion))
                return "FAIL: 未知游戏版本，无法重建合并视图";
            string gameRoot = Path.GetFullPath(Path.Combine(modsDir, ".."));
            List<DataFilePlan> plan = CollectPlan(modsDir, gameVersion);

            // 只增不毁预检：合并根若含账本外文件 → 拒绝。
            string gvOld;
            List<string[]> old = ReadMerge(modsDir, out gvOld);
            Dictionary<string, bool> oldFiles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] e in old) if (e[0] == "F") oldFiles[e[1]] = true;
            List<string> roots = new List<string>();
            roots.Add(Path.Combine(modsDir, gameVersion));
            Dictionary<string, bool> imageRoots = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (DataFilePlan p in plan)
                if (p.IsImage)
                {
                    string sub = p.Rel.Split('\\')[0];
                    imageRoots[Path.Combine(gameRoot, "Image\\" + sub)] = true;
                }
            foreach (string kv in imageRoots.Keys) roots.Add(kv);
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                if (IsReparsePoint(root)) continue;   // 遗留联接，Teardown 处理
                foreach (string f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    if (!oldFiles.ContainsKey(Path.GetFullPath(f)))
                        return "FAIL: 合并根含非本能力文件，拒绝合并（只增不毁）：" + f;
            }

            List<string> problems = TeardownMerge(modsDir);
            if (problems.Count > 0)
                return "WARN: 旧视图撤除不完全，保留账本待人工检查：" + string.Join("；", problems.ToArray());

            List<string[]> ledger = new List<string[]>();
            Dictionary<string, bool> dirsMade = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            int files = 0, copies = 0, overrides = 0;
            try
            {
                foreach (DataFilePlan p in plan)
                {
                    if (!p.Won) { overrides++; continue; }
                    string destRoot = p.IsImage ? gameRoot + "\\Image" : Path.Combine(modsDir, gameVersion);
                    string dest = Path.Combine(destRoot, p.Rel);
                    string dir = Path.GetDirectoryName(dest);
                    EnsureDirChain(dir, dirsMade, ledger);
                    if (File.Exists(dest))
                    {
                        if (!oldFiles.ContainsKey(dest))
                            throw new IOException("合并目标存在账本外文件，拒绝覆盖: " + dest);
                        File.Delete(dest);   // 账本内旧文件（Teardown 已删，双保险）
                    }
                    if (CreateHardLinkOrCopy(dest, p.Src)) files++;
                    else copies++;
                    ledger.Add(new string[] { "F", dest, p.Src, p.Id });
                }
            }
            catch (Exception ex)
            {
                WriteMerge(modsDir, gameVersion, ledger);
                return "FAIL: 合并重建中断（账本已记已建部分）：" + ex.Message;
            }
            WriteMerge(modsDir, gameVersion, ledger);
            InvalidateMergeCache();
            int enabledCount = 0;
            foreach (DataModRecord r in ListRecords(modsDir))
                if (ManagerState.IsEnabled(modsDir, r.Id)) enabledCount++;
            return string.Format("OK: 合并视图重建（{0} 文件硬链接 / {1} 拷贝回退 / {2} 重合被覆盖；启用 {3} 个数据 Mod）",
                files, copies, overrides, enabledCount);
        }

        static void EnsureDirChain(string dir, Dictionary<string, bool> made, List<string[]> ledger)
        {
            if (string.IsNullOrEmpty(dir) || made.ContainsKey(dir)) return;
            string parent = Path.GetDirectoryName(dir);
            EnsureDirChain(parent, made, ledger);
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
                made[dir] = true;
                ledger.Add(new string[] { "D", dir });
            }
            else made[dir] = true;
        }

        // ── 启用 / 停用 / 移除 ──────────────────────────────────
        public static string Enable(string modsDir, string id, string gameVersion)
        {
            modsDir = Path.GetFullPath(modsDir);
            DataModRecord r = ReadRecord(modsDir, id);
            if (r == null) return "FAIL: 未导入：" + id;
            if (string.IsNullOrEmpty(gameVersion)) gameVersion = r.GameVersion;
            if (!Directory.Exists(r.LibraryDir))
                return "FAIL: 库副本缺失：" + r.LibraryDir;
            if (string.IsNullOrEmpty(gameVersion))
                return "FAIL: 未知游戏版本（传 gameVersion 或导入时记录）";
            ManagerState.Set(modsDir, id, true, ManagerState.Get(modsDir, id).Priority);
            string rb = Rebuild(modsDir, gameVersion);
            if (!rb.StartsWith("OK", StringComparison.Ordinal))
            {
                ManagerState.Set(modsDir, id, false, ManagerState.Get(modsDir, id).Priority);
                string rb2 = Rebuild(modsDir, gameVersion);   // 恢复一致视图
                return "FAIL: 启用后合并失败已回退停用：" + rb +
                    (rb2.StartsWith("OK", StringComparison.Ordinal) ? "" : " | 恢复异常：" + rb2);
            }
            int[] mi = MergeInfo(modsDir, id, gameVersion);
            return string.Format("OK: {0} 已启用（胜出 {1} 文件 / 被覆盖 {2}）；{3}", id, mi[0], mi[1], rb.Substring(4));
        }

        public static string Disable(string modsDir, string id)
        {
            return Disable(modsDir, id, null);
        }

        public static string Disable(string modsDir, string id, string gameVersion)
        {
            modsDir = Path.GetFullPath(modsDir);
            DataModRecord r = ReadRecord(modsDir, id);
            if (r == null) return "FAIL: 未导入：" + id;
            string gv = gameVersion;
            if (string.IsNullOrEmpty(gv))
                gv = ResolveGameVersion(Path.GetFullPath(Path.Combine(modsDir, "..")));
            string gvOld;
            ReadMerge(modsDir, out gvOld);
            if (string.IsNullOrEmpty(gv)) gv = gvOld;
            if (string.IsNullOrEmpty(gv)) gv = r.GameVersion;
            ManagerState.Set(modsDir, id, false, ManagerState.Get(modsDir, id).Priority);
            string rb = Rebuild(modsDir, gv);
            if (!rb.StartsWith("OK", StringComparison.Ordinal)) return "WARN: 停用已写状态但合并重建异常：" + rb;
            return string.Format("OK: {0} 已停用；{1}", id, rb.Substring(4));
        }

        // 移除：停用（重建）+ 删库副本 + 删标记目录 + 清状态行。
        public static string Remove(string modsDir, string id)
        {
            modsDir = Path.GetFullPath(modsDir);
            DataModRecord r = ReadRecord(modsDir, id);
            if (r == null) return "FAIL: 未导入：" + id;
            string dis = Disable(modsDir, id);
            if (dis.StartsWith("WARN", StringComparison.Ordinal)) return dis;
            if (Directory.Exists(r.LibraryDir))
            {
                if (IsReparsePoint(r.LibraryDir)) return "FAIL: 库目录是链接，拒绝删除：" + r.LibraryDir;
                Directory.Delete(r.LibraryDir, true);
            }
            if (Directory.Exists(r.MarkerDir))
            {
                if (IsReparsePoint(r.MarkerDir)) return "FAIL: 标记目录是链接，拒绝删除：" + r.MarkerDir;
                Directory.Delete(r.MarkerDir, true);
            }
            ManagerState.Remove(modsDir, id);
            return "OK: 已移除 " + id + "（合并视图/库副本/标记/状态行全清；源包未动）";
        }

        // ── 状态 ────────────────────────────────────────────────
        // 返回码：linked / unlinked / broken / version-mismatch / no-library / absent
        public static string Status(string modsDir, string id, string gameVersion)
        {
            modsDir = Path.GetFullPath(modsDir);
            DataModRecord r = ReadRecord(modsDir, id);
            if (r == null) return "absent";
            if (!Directory.Exists(r.LibraryDir)) return "no-library";
            bool enabled = ManagerState.IsEnabled(modsDir, id);
            if (!enabled) return "unlinked";
            string gv;
            List<string[]> entries = ReadMerge(modsDir, out gv);
            if (gv == null) return "broken";
            if (!string.IsNullOrEmpty(gameVersion) &&
                !string.Equals(gv, gameVersion, StringComparison.OrdinalIgnoreCase))
                return "version-mismatch";
            foreach (string[] e in entries)
            {
                if (e[0] != "F" || !string.Equals(e[3], id, StringComparison.OrdinalIgnoreCase)) continue;
                if (!File.Exists(e[1])) return "broken";
                if (!File.Exists(e[2])) return "broken";   // 库源悬空
            }
            return "linked";
        }

        static string NormalPath(string p)
        {
            return Path.GetFullPath(p).TrimEnd('\\');
        }

        // ── 压缩包导入（rar/zip/7z；外部解压工具，源压缩包只读） ───
        public static bool IsArchivePath(string p)
        {
            string e = Path.GetExtension(p ?? "").ToLowerInvariant();
            return e == ".rar" || e == ".zip" || e == ".7z";
        }

        // 通用解压工具链（开源跨环境）：
        //   0) 环境变量 WUXIA_MOD_EXTRACTOR 指定 exe（便携/自定义安装）；
        //   1) PATH 跨平台命令名（7z/unrar/unar/bsdtar/bz/WinRAR…）；
        //   2) Windows 注册表卸载信息里的安装目录（任意盘符/便携注册）；
        //   3) 各平台常见安装路径兜底。
        // 按扩展名偏好序逐候选试错降级；zip 先走内置纯托管解析（ZipExtract）。
        sealed class ToolCand
        {
            public string Kind;
            public string Exe;
        }

        static List<string> regInstallDirs;

        static List<string> RegistryInstallDirs()
        {
            if (regInstallDirs != null) return regInstallDirs;
            regInstallDirs = new List<string>();
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return regInstallDirs;
            try
            {
                string[] roots = new string[] {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                };
                foreach (string root in roots)
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root))
                        if (k != null) CollectInstallDirs(k);
                }
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(roots[0]))
                    if (k != null) CollectInstallDirs(k);
            }
            catch { }
            return regInstallDirs;
        }

        static void CollectInstallDirs(Microsoft.Win32.RegistryKey root)
        {
            foreach (string sub in root.GetSubKeyNames())
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = root.OpenSubKey(sub))
                    {
                        if (k == null) continue;
                        string dn = k.GetValue("DisplayName") as string;
                        if (dn == null) continue;
                        if (dn.IndexOf("7-Zip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            dn.IndexOf("WinRAR", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            dn.IndexOf("Bandizip", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string loc = k.GetValue("InstallLocation") as string;
                            if (string.IsNullOrEmpty(loc)) loc = k.GetValue("DisplayIcon") as string;
                            if (!string.IsNullOrEmpty(loc))
                            {
                                loc = loc.Trim('"');
                                int comma = loc.IndexOf(',');
                                if (comma > 0) loc = loc.Substring(0, comma);
                                string dir = Path.GetDirectoryName(loc);
                                if (!string.IsNullOrEmpty(dir)) regInstallDirs.Add(dir);
                            }
                        }
                    }
                }
                catch { }
            }
        }

        static string Which(string name)
        {
            try
            {
                bool win = Environment.OSVersion.Platform == PlatformID.Win32NT;
                ProcessStartInfo psi = new ProcessStartInfo(win ? "where.exe" : "which", name);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode == 0)
                    {
                        foreach (string line in o.Split('\n'))
                        {
                            string first = line.Trim();
                            if (first.Length > 0 && File.Exists(first)) return first;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        static string ResolveTool(string kind)
        {
            string env = Environment.GetEnvironmentVariable("WUXIA_MOD_EXTRACTOR");
            if (!string.IsNullOrEmpty(env) && File.Exists(env))
            {
                string bn = Path.GetFileNameWithoutExtension(env).ToLowerInvariant();
                if (KindOfName(bn) == kind) return env;
            }
            string[] names;
            string[] winPaths;
            string[] nixPaths;
            if (kind == "7z")
            {
                names = new string[] { "7z", "7za" };
                winPaths = new string[] { @"C:\Program Files\7-Zip\7z.exe", @"C:\Program Files (x86)\7-Zip\7z.exe" };
                nixPaths = new string[] { "/usr/bin/7z", "/usr/local/bin/7z", "/opt/homebrew/bin/7z" };
            }
            else if (kind == "unrar")
            {
                names = new string[] { "unrar" };
                winPaths = new string[] { @"C:\Program Files\WinRAR\UnRAR.exe", @"C:\Program Files (x86)\WinRAR\UnRAR.exe" };
                nixPaths = new string[] { "/usr/bin/unrar", "/usr/local/bin/unrar", "/opt/homebrew/bin/unrar" };
            }
            else if (kind == "unar")
            {
                names = new string[] { "unar" };
                winPaths = new string[] { };
                nixPaths = new string[] { "/usr/bin/unar", "/usr/local/bin/unar", "/opt/homebrew/bin/unar" };
            }
            else if (kind == "winrar")
            {
                names = new string[] { "WinRAR" };
                winPaths = new string[] { @"C:\Program Files\WinRAR\WinRAR.exe", @"C:\Program Files (x86)\WinRAR\WinRAR.exe" };
                nixPaths = new string[] { };
            }
            else if (kind == "bz")
            {
                names = new string[] { "bz", "Bandizip" };
                winPaths = new string[] { @"C:\Program Files\Bandizip\bz.exe", @"C:\Program Files (x86)\Bandizip\bz.exe" };
                nixPaths = new string[] { };
            }
            else // bsdtar
            {
                names = new string[] { "bsdtar", "tar" };
                winPaths = new string[] { };
                nixPaths = new string[] { "/usr/bin/bsdtar", "/usr/bin/tar", "/usr/local/bin/bsdtar" };
            }
            foreach (string n in names)
            {
                string w = Which(n);
                if (w != null) return w;
            }
            foreach (string dir in RegistryInstallDirs())
            {
                foreach (string n in names)
                {
                    string p = Path.Combine(dir, n + ".exe");
                    if (File.Exists(p)) return p;
                }
            }
            bool win2 = Environment.OSVersion.Platform == PlatformID.Win32NT;
            foreach (string p in win2 ? winPaths : nixPaths)
                if (File.Exists(p)) return p;
            return null;
        }

        static string KindOfName(string bn)
        {
            if (bn.StartsWith("7z", StringComparison.Ordinal)) return "7z";
            if (bn == "unrar") return "unrar";
            if (bn == "unar") return "unar";
            if (bn == "winrar") return "winrar";
            if (bn == "bz" || bn == "bandizip") return "bz";
            if (bn == "bsdtar" || bn == "tar") return "bsdtar";
            return null;
        }

        static List<ToolCand> CandidateTools(string ext)
        {
            string[] order;
            if (ext == ".rar") order = new string[] { "unrar", "unar", "7z", "bz", "winrar", "bsdtar" };
            else if (ext == ".7z") order = new string[] { "7z", "bz", "bsdtar", "unar" };
            else order = new string[] { "7z", "bz", "bsdtar", "winrar" };
            List<ToolCand> list = new List<ToolCand>();
            string env = Environment.GetEnvironmentVariable("WUXIA_MOD_EXTRACTOR");
            if (!string.IsNullOrEmpty(env) && File.Exists(env))
            {
                string k = KindOfName(Path.GetFileNameWithoutExtension(env).ToLowerInvariant());
                if (k != null) list.Add(new ToolCand { Kind = k, Exe = env });
            }
            foreach (string k in order)
            {
                string exe = ResolveTool(k);
                if (exe == null) continue;
                bool dup = false;
                foreach (ToolCand t in list) if (t.Exe == exe) dup = true;
                if (!dup) list.Add(new ToolCand { Kind = k, Exe = exe });
            }
            return list;
        }

        static string BuildArgs(string kind, string archive, string staging)
        {
            if (kind == "7z") return "x -y -o\"" + staging + "\" \"" + archive + "\"";
            if (kind == "bz") return "x -y -o:\"" + staging + "\" \"" + archive + "\"";
            if (kind == "unar") return "-f -o \"" + staging + "\" \"" + archive + "\"";
            if (kind == "bsdtar") return "-xf \"" + archive + "\" -C \"" + staging + "\"";
            return "x -y \"" + archive + "\" \"" + staging + "\\\"";   // unrar / winrar
        }

        // 解压到 staging（保留目录结构）；zip 先内置解析，其余按工具链降级。
        public static string ExtractArchive(string archive, string staging)
        {
            Directory.CreateDirectory(staging);
            string ext = Path.GetExtension(archive).ToLowerInvariant();
            List<string> errors = new List<string>();
            if (ext == ".zip")
            {
                string zr = ZipExtract.Extract(archive, staging);
                if (zr == "OK" && Directory.GetFileSystemEntries(staging).Length > 0)
                    return "OK: 内置 zip 解析";
                if (zr.StartsWith("FAIL: zip 内不安全路径", StringComparison.Ordinal)) return zr;
                errors.Add(zr);
                ClearDir(staging);
            }
            foreach (ToolCand t in CandidateTools(ext))
            {
                string output;
                int code = RunExe(t.Exe, BuildArgs(t.Kind, archive, staging), out output);
                if (code == 0 && Directory.GetFileSystemEntries(staging).Length > 0)
                    return "OK: " + t.Kind + " (" + Path.GetFileName(t.Exe) + ")";
                errors.Add(t.Kind + " exit=" + code + " " + Tail(output, 200));
                ClearDir(staging);
            }
            return "FAIL: 无法解压 " + ext + "（" + string.Join("；", errors.ToArray()) +
                "）。对策：安装 7-Zip/WinRAR/Bandizip/unar 任一；或设环境变量 WUXIA_MOD_EXTRACTOR 指向解压 exe；或改封装为 zip（内置可解）";
        }

        static void ClearDir(string dir)
        {
            try
            {
                foreach (string f in Directory.GetFiles(dir)) File.Delete(f);
                foreach (string d in Directory.GetDirectories(dir)) Directory.Delete(d, true);
            }
            catch { }
        }

        static string Tail(string s, int n)
        {
            if (s == null) return "";
            s = s.Trim();
            return s.Length <= n ? s : s.Substring(s.Length - n);
        }

        static int RunExe(string exe, string args, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string so = p.StandardOutput.ReadToEnd();
                string se = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = (so + " " + se).Trim();
                return p.ExitCode;
            }
        }

        // 压缩包常多套一层目录：根探测失败时向下最多两层找包根。
        public static string FindPackageRoot(string dir)
        {
            if (ProbeLayout(dir) != null) return Path.GetFullPath(dir);
            List<string> level = new List<string>(Directory.GetDirectories(dir));
            for (int depth = 0; depth < 2; depth++)
            {
                List<string> next = new List<string>();
                foreach (string d in level)
                {
                    if (ProbeLayout(d) != null) return Path.GetFullPath(d);
                    try { next.AddRange(Directory.GetDirectories(d)); }
                    catch { }
                }
                level = next;
            }
            return null;
        }

        // ── 游戏版本解析（离线） ────────────────────────────────
        // output_log 启动段有一行裸版本号（实测 "1.0.3.1"）。游戏运行时持有写锁，
        // 必须 FileShare.ReadWrite 打开；读不到返回 null（调用方回退记录值/活体反射）。
        public static string ResolveGameVersion(string gameRoot)
        {
            string log = Path.Combine(gameRoot, "wuxia_Data\\output_log.txt");
            try
            {
                using (FileStream fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        string t = line.Trim();
                        if (IsVersionString(t)) return t;
                    }
                }
            }
            catch { }
            return null;
        }

        static bool IsVersionString(string s)
        {
            if (s.Length < 7 || s.Length > 15) return false;
            int dots = 0;
            foreach (char c in s)
            {
                if (c == '.') dots++;
                else if (c < '0' || c > '9') return false;
            }
            return dots == 3 && s[0] != '.' && s[s.Length - 1] != '.';
        }

        // ── 硬链接（同卷零拷贝；失败回退拷贝） ───────────────────
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        // 返回 true=硬链接，false=拷贝回退。
        static bool CreateHardLinkOrCopy(string dest, string src)
        {
            if (CreateHardLinkW(dest, src, IntPtr.Zero)) return true;
            File.Copy(src, dest, true);
            File.SetLastWriteTimeUtc(dest, File.GetLastWriteTimeUtc(src));
            return false;
        }

        // ── Junction P/Invoke（v1 遗留清理 + 诊断） ──────────────
        const uint GENERIC_READ = 0x80000000;
        const uint FILE_SHARE_ALL = 0x00000007;
        const uint OPEN_EXISTING = 3;
        const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
        const uint FSCTL_GET_REPARSE_POINT = 0x000900A8;
        const uint IO_REPARSE_TAG_MOUNT_POINT = 0xA0000003;
        const uint FILE_ATTRIBUTE_REPARSE_POINT = 0x400;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr hDevice, uint dwIoControlCode,
            IntPtr lpInBuffer, uint nInBufferSize, IntPtr lpOutBuffer, uint nOutBufferSize,
            out uint lpBytesReturned, IntPtr lpOverlapped);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool RemoveDirectoryW(string lpPathName);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string lpFileName);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr hObject);

        public static bool IsReparsePoint(string path)
        {
            uint a = GetFileAttributesW(path);
            return a != 0xFFFFFFFF && (a & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        }

        static IntPtr OpenReparse(string path, uint access)
        {
            IntPtr h = CreateFileW(path, access, FILE_SHARE_ALL, IntPtr.Zero, OPEN_EXISTING,
                FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
            if (h == new IntPtr(-1))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFileW: " + path);
            return h;
        }

        // 读链接目标（仅 mount point；返回不带 \??\ 前缀的绝对路径，失败 null）。
        public static string GetReparseTarget(string path)
        {
            IntPtr h;
            try { h = OpenReparse(path, GENERIC_READ); }
            catch { return null; }
            try
            {
                int size = 16384;
                IntPtr buf = Marshal.AllocHGlobal(size);
                try
                {
                    uint returned;
                    if (!DeviceIoControl(h, FSCTL_GET_REPARSE_POINT, IntPtr.Zero, 0, buf, (uint)size, out returned, IntPtr.Zero))
                        return null;
                    if (returned < 16) return null;
                    uint tag = (uint)Marshal.ReadInt32(buf, 0);
                    if (tag != IO_REPARSE_TAG_MOUNT_POINT) return null;
                    ushort subOff = (ushort)Marshal.ReadInt16(buf, 8);
                    ushort subLen = (ushort)Marshal.ReadInt16(buf, 10);
                    if (16 + subOff + subLen > returned) return null;
                    byte[] bytes = new byte[subLen];
                    Marshal.Copy(new IntPtr(buf.ToInt64() + 16 + subOff), bytes, 0, subLen);
                    string s = Encoding.Unicode.GetString(bytes);
                    if (s.StartsWith("\\??\\", StringComparison.Ordinal)) s = s.Substring(4);
                    // 防御：个别过滤驱动会插入 Global\ 前缀（实证见 CreateJunction 注释）
                    if (s.StartsWith("Global\\", StringComparison.OrdinalIgnoreCase)) s = s.Substring(7);
                    return s;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { CloseHandle(h); }
        }

        // 建目录联接（v1 遗留/诊断用）：linkPath 必须尚不存在；targetDir 必须存在。
        // 实证：本机沙箱过滤驱动会改写未签名进程直接 FSCTL_SET_REPARSE_POINT 的目标
        // （插入 \??\Global\ 前缀），故经系统自带 mklink（签名）建链，再读回校验。
        public static void CreateJunction(string linkPath, string targetDir)
        {
            linkPath = Path.GetFullPath(linkPath);
            targetDir = Path.GetFullPath(targetDir).TrimEnd('\\');
            if (!Directory.Exists(targetDir))
                throw new DirectoryNotFoundException("链接目标不存在: " + targetDir);
            if (Directory.Exists(linkPath) || File.Exists(linkPath))
                throw new IOException("链接路径已存在: " + linkPath);
            string parent = Path.GetDirectoryName(linkPath);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            string output;
            int code = RunCmd("/c mklink /J \"" + linkPath + "\" \"" + targetDir + "\"", out output);
            if (code != 0 || !IsReparsePoint(linkPath))
            {
                if (Directory.Exists(linkPath) && !IsReparsePoint(linkPath))
                    try { Directory.Delete(linkPath, false); } catch { }
                throw new IOException("mklink 失败 (exit=" + code + "): " + linkPath + " | " + output);
            }
            string t = GetReparseTarget(linkPath);
            if (t == null || !string.Equals(NormalPath(t), NormalPath(targetDir), StringComparison.OrdinalIgnoreCase))
                throw new IOException("联接目标读回不符: " + linkPath + " → " + (t ?? "?"));
        }

        // 双校验删除：必须是 reparse point 且目标一致；RemoveDirectoryW 不触碰目标内容。
        // 删除被过滤驱动拒绝时回退系统 rmdir（不带 /s，仅删链接本身）。
        public static void RemoveJunctionVerified(string linkPath, string expectedTarget)
        {
            linkPath = Path.GetFullPath(linkPath);
            if (!IsReparsePoint(linkPath))
                throw new IOException("不是 reparse point，拒绝删除: " + linkPath);
            string actual = GetReparseTarget(linkPath);
            if (actual == null ||
                !string.Equals(NormalPath(actual), NormalPath(expectedTarget), StringComparison.OrdinalIgnoreCase))
                throw new IOException("链接目标与账本不符，拒绝删除: " + linkPath + " → " + (actual ?? "?"));
            if (!RemoveDirectoryW(linkPath))
            {
                int err = Marshal.GetLastWin32Error();
                if (err != 5) throw new Win32Exception(err, "RemoveDirectoryW: " + linkPath);
                string output;
                int code = RunCmd("/c rmdir \"" + linkPath + "\"", out output);
                if (code != 0 || Directory.Exists(linkPath))
                    throw new IOException("rmdir 回退失败 (exit=" + code + "): " + linkPath + " | " + output);
            }
        }

        // v1 遗留账本读取（仅清理用）。
        public static List<string[]> ReadLinks(string modsDir, string id)
        {
            List<string[]> links = new List<string[]>();
            string path = LinksPath(modsDir, id);
            if (!File.Exists(path)) return links;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('|');
                if (p.Length >= 2) links.Add(new string[] { p[0], p[1], p.Length > 2 ? p[2] : "" });
            }
            return links;
        }

        static int RunCmd(string arguments, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", arguments);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string so = p.StandardOutput.ReadToEnd();
                string se = p.StandardError.ReadToEnd();
                p.WaitForExit();
                output = (so + " " + se).Trim();
                return p.ExitCode;
            }
        }
    }
}
