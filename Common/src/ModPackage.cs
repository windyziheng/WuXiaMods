// ModPackage.cs - 统一三方 Mod（代码/数据/混合）探测、校验、导入、升级与卸载（纯 .NET 3.5）。
//
// 契约规范（WuxiaMod Package Spec v1，详见 docs\MOD_DEV_GUIDE.md）：
//   1. code   ：含 modinfo.txt（可选） + payload\*.dll（及可选 config.schema.txt / data\ / assets\ / events.txt / README.md）
//   2. data   ：官方通道 Mods\<ver>\Config\TextFiles\*.txt 与/或 Image\... 或扁平 UTF-16LE 表 txt（委托 DataMod）
//   3. hybrid ：同时含代码 payload 与数据子树（data_overlay\ 或 Mods\<ver>\ / Image\）
//
// 安全不变量：
//   - 两阶段暂存落盘（Mods\.staging-<ticks>），任何失败自动回滚不留半截状态
//   - 无锁 PE 静态校验，不向运行中的 Mono AppDomain 预载未知 DLL
//   - 覆盖升级保留玩家 config.txt 与 logs\，DLL 被锁自动走 .old 改名替换或提示重启生效
//   - 卸载仅限 source_origin=third_party 或 data 类型，彻底保护核心模块与内置 Mod
//   - DLL 被当前游戏锁住无法删除时，先停用并登记 Mods\.pending-delete.txt，下次启动由 Shim 清理
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace WuxiaMod
{
    public sealed class ModPackageInfo
    {
        public string Id = "";
        public string Kind = "code"; // code | data | hybrid
        public string Name = "";
        public string Version = "";
        public string Author = "";
        public string Description = "";
        public string EntryDll = "";
        public string EntryNamespace = "";
        public string MinApiStr = "";
        public int MinApi = 1;
        public bool HasMinApi;
        public int MaxApi;
        public string SdkVersion = "";
        public string GameVersion = "";
        public string Contributors = "";
        public string License = "";
        public string UpdateRepo = "";
        public bool DefaultEnabled = false;
        public int DefaultPriority = 0;
        public string LoadPhase = "scene";
        public string Requires = "";
        public string Conflicts = "";
        public string Homepage = "";
        public string SourceOrigin = "";
        public bool Core = false;
        public string PackageRoot = "";
        public string DataRoot = "";
    }

    public sealed class ModMetaInfo
    {
        public string Id = "";
        public string Kind = "code";
        public string SourceOrigin = "";
        public string Author = "";
        public string Contributors = "";
        public string License = "";
        public string Version = "";
        public string Homepage = "";
        public string UpdateRepo = "";
        public string SdkVersion = "";
        public string GameVersion = "";
        public string Requires = "";
        public string Conflicts = "";
        public string EntryDll = "";
        public string EntryNamespace = "";
        public int MinApi = 1;
        public bool HasMinApi;
        public int MaxApi;
        public bool Core = false;
    }

    public static class ModPackage
    {
        public const int FrameworkApiVersion = 1;

        public static bool IsProtectedOrigin(string origin)
        {
            return !string.Equals((origin ?? "").Trim(), "third_party", StringComparison.OrdinalIgnoreCase);
        }

        public static string PendingDeletePath(string modsDir)
        {
            return Path.Combine(modsDir, ".pending-delete.txt");
        }

        public static ModMetaInfo ReadModMeta(string modRoot)
        {
            ModMetaInfo m = new ModMetaInfo();
            if (string.IsNullOrEmpty(modRoot)) return m;
            string info = Path.Combine(modRoot, "modinfo.txt");
            if (!File.Exists(info)) return m;
            try
            {
                Dictionary<string, string> kv = ConfigFile.Read(info);
                string v;
                if (kv.TryGetValue("id", out v)) m.Id = v.Trim();
                if (kv.TryGetValue("kind", out v) && v.Length > 0) m.Kind = v.Trim().ToLowerInvariant();
                if (kv.TryGetValue("source_origin", out v)) m.SourceOrigin = v.Trim().ToLowerInvariant();
                if (kv.TryGetValue("author", out v)) m.Author = v.Trim();
                if (kv.TryGetValue("contributors", out v)) m.Contributors = v.Trim();
                if (kv.TryGetValue("license", out v)) m.License = v.Trim();
                if (kv.TryGetValue("version", out v)) m.Version = v.Trim();
                if (kv.TryGetValue("homepage", out v)) m.Homepage = v.Trim();
                if (kv.TryGetValue("update_repo", out v)) m.UpdateRepo = v.Trim();
                if (kv.TryGetValue("sdk_version", out v)) m.SdkVersion = v.Trim();
                if (kv.TryGetValue("game_version", out v)) m.GameVersion = v.Trim();
                if (kv.TryGetValue("requires", out v)) m.Requires = v.Trim();
                if (kv.TryGetValue("conflicts", out v)) m.Conflicts = v.Trim();
                if (kv.TryGetValue("entry_dll", out v)) m.EntryDll = v.Trim().Replace('/', '\\');
                if (kv.TryGetValue("entry_namespace", out v)) m.EntryNamespace = v.Trim();
                if (kv.TryGetValue("core", out v)) m.Core = ParseBool(v, false);
                if (kv.TryGetValue("min_api", out v))
                {
                    int n;
                    if (int.TryParse(v.Trim(), out n) && n > 0) { m.MinApi = n; m.HasMinApi = true; }
                }
                else if (kv.TryGetValue("api_version", out v))
                {
                    int n2;
                    if (int.TryParse(v.Trim(), out n2) && n2 > 0) { m.MinApi = n2; m.HasMinApi = true; }
                }
                if (kv.TryGetValue("max_api", out v))
                {
                    int mx;
                    if (int.TryParse(v.Trim(), out mx) && mx > 0) m.MaxApi = mx;
                }
            }
            catch { }
            return m;
        }

        // 纯只读从托管 PE 中提取编译期写入的 "wuxiamod|id=...|ver=...|api=..." 指纹，零 AppDomain 加载风险。
        public static bool TryReadAssemblyStamp(string dllPath, out Dictionary<string, string> stamp)
        {
            stamp = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath)) return false;
            try
            {
                byte[] bytes = File.ReadAllBytes(dllPath);
                string found = FindStampUtf8(bytes);
                if (found == null) found = FindStampUtf16(bytes);
                if (found == null) return false;
                string[] parts = found.Split('|');
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = parts[i].Substring(0, eq).Trim();
                    string val = parts[i].Substring(eq + 1).Trim();
                    if (k.Length > 0) stamp[k] = val;
                }
                return stamp.ContainsKey("id") && stamp.ContainsKey("api");
            }
            catch { return false; }
        }

        static string FindStampUtf8(byte[] bytes)
        {
            byte[] pat = Encoding.ASCII.GetBytes("wuxiamod|id=");
            int limit = bytes.Length - pat.Length;
            for (int i = 0; i <= limit; i++)
            {
                bool match = true;
                for (int j = 0; j < pat.Length; j++)
                {
                    if (bytes[i + j] != pat[j]) { match = false; break; }
                }
                if (!match) continue;
                int end = i;
                int maxEnd = Math.Min(bytes.Length, i + 256);
                while (end < maxEnd && bytes[end] >= 0x20 && bytes[end] < 0x7F) end++;
                string candidate = Encoding.UTF8.GetString(bytes, i, end - i);
                if (candidate.IndexOf("|api=", StringComparison.Ordinal) > 0) return candidate;
            }
            return null;
        }

        static string FindStampUtf16(byte[] bytes)
        {
            byte[] pat = Encoding.Unicode.GetBytes("wuxiamod|id=");
            int limit = bytes.Length - pat.Length;
            for (int i = 0; i <= limit; i++)
            {
                bool match = true;
                for (int j = 0; j < pat.Length; j++)
                {
                    if (bytes[i + j] != pat[j]) { match = false; break; }
                }
                if (!match) continue;
                int end = i;
                int maxEnd = Math.Min(bytes.Length - 1, i + 512);
                while (end + 1 < maxEnd && bytes[end + 1] == 0 && bytes[end] >= 0x20 && bytes[end] < 0x7F) end += 2;
                string candidate = Encoding.Unicode.GetString(bytes, i, end - i);
                if (candidate.IndexOf("|api=", StringComparison.Ordinal) > 0) return candidate;
            }
            return null;
        }

        // 探测给定目录或压缩包解压根的三方 Mod 结构。非合法包返回 null。
        public static ModPackageInfo Probe(string dir, string sourceNameForDefaultId)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string root = FindPackageRoot(dir);
            if (root == null) return null;

            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string infoPath = Path.Combine(root, "modinfo.txt");
            if (File.Exists(infoPath))
            {
                try { kv = ConfigFile.Read(infoPath); } catch { }
            }

            string explicitKind = Get(kv, "kind").ToLowerInvariant();
            string entryDll = Get(kv, "entry_dll").Replace('/', '\\');
            string resolvedDll = ResolvePayloadDll(root, entryDll);
            bool hasCode = resolvedDll != null;

            string dataOverlay = Path.Combine(root, "data_overlay");
            string dataRoot = Directory.Exists(dataOverlay) ? dataOverlay : root;
            DataModLayout dataLay = DataMod.ProbeLayout(dataRoot);
            bool hasData = dataLay != null;

            string kind;
            if (explicitKind == "code" || explicitKind == "data" || explicitKind == "hybrid")
            {
                if ((explicitKind == "code" || explicitKind == "hybrid") && !hasCode) return null;
                if ((explicitKind == "data" || explicitKind == "hybrid") && !hasData) return null;
                kind = explicitKind;
            }
            else if (hasCode && hasData) kind = "hybrid";
            else if (hasCode) kind = "code";
            else if (hasData) kind = "data";
            else return null;

            ModPackageInfo info = new ModPackageInfo();
            info.PackageRoot = root;
            info.Kind = kind;
            info.DataRoot = hasData ? dataRoot : "";

            string rawId = Get(kv, "id");
            if (rawId.Length == 0) rawId = DataMod.DefaultId(sourceNameForDefaultId ?? root);
            info.Id = DataMod.SanitizeId(rawId) ?? "";

            info.Name = Get(kv, "name");
            if (info.Name.Length == 0) info.Name = info.Id;
            info.Version = Get(kv, "version");
            info.Author = Get(kv, "author");
            info.Contributors = Get(kv, "contributors");
            info.License = Get(kv, "license");
            info.Description = Get(kv, "description");
            info.LoadPhase = Get(kv, "load_phase");
            if (info.LoadPhase.Length == 0) info.LoadPhase = "scene";
            info.Requires = Get(kv, "requires");
            info.Conflicts = Get(kv, "conflicts");
            info.Homepage = Get(kv, "homepage");
            info.UpdateRepo = Get(kv, "update_repo");
            info.SdkVersion = Get(kv, "sdk_version");
            info.GameVersion = Get(kv, "game_version");
            info.SourceOrigin = Get(kv, "source_origin").ToLowerInvariant();
            if (info.SourceOrigin.Length == 0) info.SourceOrigin = "third_party";
            info.Core = ParseBool(Get(kv, "core"), false);

            int minApi;
            string rawApi = Get(kv, "min_api");
            if (rawApi.Length == 0) rawApi = Get(kv, "api_version");
            info.HasMinApi = int.TryParse(rawApi, out minApi) && minApi > 0;
            info.MinApi = info.HasMinApi ? minApi : 1;
            int maxApi;
            if (int.TryParse(Get(kv, "max_api"), out maxApi) && maxApi > 0) info.MaxApi = maxApi;

            string rawEn = Get(kv, "default_enabled");
            info.DefaultEnabled = ParseBool(rawEn, false);

            int defPrio;
            info.DefaultPriority = int.TryParse(Get(kv, "default_priority"), out defPrio) ? defPrio : 0;

            if (hasCode)
            {
                info.EntryDll = MakeRelative(root, resolvedDll);
                info.EntryNamespace = Get(kv, "entry_namespace");
                if (info.EntryNamespace.Length == 0)
                    info.EntryNamespace = Path.GetFileNameWithoutExtension(resolvedDll);
            }
            return info;
        }

        static string FindPackageRoot(string dir)
        {
            string unwrapped = ArchiveExtract.UnwrapSingleRoot(dir, 2);
            if (HasAnyModContent(unwrapped)) return unwrapped;
            if (HasAnyModContent(dir)) return Path.GetFullPath(dir);
            return null;
        }

        static bool HasAnyModContent(string dir)
        {
            if (ResolvePayloadDll(dir, null) != null) return true;
            if (Directory.Exists(Path.Combine(dir, "data_overlay")) &&
                DataMod.ProbeLayout(Path.Combine(dir, "data_overlay")) != null) return true;
            if (DataMod.ProbeLayout(dir) != null) return true;
            return false;
        }

        static string ResolvePayloadDll(string root, string entryDllRel)
        {
            if (!string.IsNullOrEmpty(entryDllRel))
            {
                if (entryDllRel.Contains("..") || Path.IsPathRooted(entryDllRel)) return null;
                string cand = Path.Combine(root, entryDllRel);
                if (File.Exists(cand)) return Path.GetFullPath(cand);
                return null;
            }
            string payloadDir = Path.Combine(root, "payload");
            if (!Directory.Exists(payloadDir)) return null;
            string[] dlls = Directory.GetFiles(payloadDir, "*.dll");
            if (dlls.Length == 0) return null;
            Array.Sort(dlls, StringComparer.OrdinalIgnoreCase);
            return Path.GetFullPath(dlls[0]);
        }

        // 纯只读 PE 托管头校验：确认文件是有效的 .NET DLL，且不将外部程序集加载进当前域。
        public static bool ValidatePeManagedDll(string dllPath, out string reason)
        {
            reason = "ok";
            if (!File.Exists(dllPath)) { reason = "DLL 不存在"; return false; }
            try
            {
                using (FileStream fs = new FileStream(dllPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 128) { reason = "文件过小，不是有效 DLL"; return false; }
                    ushort mz = br.ReadUInt16();
                    if (mz != 0x5A4D) { reason = "缺少 MZ 头，不是有效 Windows DLL"; return false; }
                    fs.Position = 0x3C;
                    uint lfanew = br.ReadUInt32();
                    if (lfanew + 24 + 232 > (uint)fs.Length) { reason = "PE 头越界"; return false; }
                    fs.Position = lfanew;
                    uint peSig = br.ReadUInt32();
                    if (peSig != 0x00004550) { reason = "缺少 PE\\0\\0 签名"; return false; }
                    fs.Position = lfanew + 24;
                    ushort magic = br.ReadUInt16();
                    long ddBase;
                    if (magic == 0x10B) ddBase = lfanew + 24 + 96;       // PE32
                    else if (magic == 0x20B) ddBase = lfanew + 24 + 112; // PE32+
                    else { reason = "未知 PE OptionalHeader Magic=0x" + magic.ToString("X"); return false; }

                    long clrEntry = ddBase + 14 * 8; // IMAGE_DIRECTORY_ENTRY_COM_DESCRIPTOR
                    if (clrEntry + 8 > fs.Length) { reason = "缺少 CLR 数据目录"; return false; }
                    fs.Position = clrEntry;
                    uint clrRva = br.ReadUInt32();
                    uint clrSize = br.ReadUInt32();
                    if (clrRva == 0 || clrSize < 72)
                    {
                        reason = "不是有效的 .NET 托管 DLL（缺少 CLR Metadata 头；原生 C++ Hook 请勿作为托管负载导入）";
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                reason = "读取 PE 头失败: " + ex.Message;
                return false;
            }
        }

        // 统一导入三方 Mod（支持代码/数据/混合，支持文件夹及 .zip/.wuxiamod/.rar/.7z）。
        public static string Import(string modsDir, string sourcePath, string idOverride,
            string gameVersion, bool enableAfterImport)
        {
            if (string.IsNullOrEmpty(modsDir)) return "FAIL: modsDir 为空";
            if (string.IsNullOrEmpty(sourcePath)) return "FAIL: 包路径为空";
            modsDir = Path.GetFullPath(modsDir);

            string staged = null;
            string archive = null;
            string probeSource = sourcePath;
            string defaultIdHint = sourcePath;

            if (File.Exists(sourcePath) && ArchiveExtract.IsArchivePath(sourcePath))
            {
                archive = Path.GetFullPath(sourcePath);
                defaultIdHint = archive;
                staged = Path.Combine(modsDir, ".staging-" + DateTime.UtcNow.Ticks);
                string ex = ArchiveExtract.Extract(archive, staged);
                if (!ex.StartsWith("OK", StringComparison.Ordinal))
                {
                    TryDeleteTree(staged);
                    return ex;
                }
                probeSource = staged;
            }
            else if (!Directory.Exists(sourcePath))
            {
                return "FAIL: 源不存在（需文件夹或 .wuxiamod/.zip/.rar/.7z 压缩包）：" + sourcePath;
            }

            try
            {
                ModPackageInfo pkg = Probe(probeSource, defaultIdHint);
                if (pkg == null)
                    return "FAIL: 未识别为有效的 WuXiaMods 三方包（需要 payload\\*.dll 或官方通道数据 Mods\\<版本>\\Config\\TextFiles / Image）";

                if (!string.IsNullOrEmpty(idOverride))
                {
                    string cleanOverride = DataMod.SanitizeId(idOverride);
                    if (cleanOverride == null) return "FAIL: 非法 Mod ID：" + idOverride;
                    pkg.Id = cleanOverride;
                }
                if (string.IsNullOrEmpty(pkg.Id))
                    return "FAIL: 无法推导合法 Mod ID（仅允许字母/数字/._-，且不能为系统保留名）";

                if (pkg.HasMinApi && pkg.MinApi > FrameworkApiVersion)
                    return string.Format("FAIL: Mod「{0}」需要框架 API v{1}，当前框架为 v{2}，请先升级 WuXiaMods 框架",
                        pkg.Name, pkg.MinApi, FrameworkApiVersion);
                if (pkg.MaxApi > 0 && pkg.MaxApi < FrameworkApiVersion)
                    return string.Format("FAIL: Mod「{0}」最高仅适配框架 API v{1}，当前框架已为 v{2}",
                        pkg.Name, pkg.MaxApi, FrameworkApiVersion);

                if (ManagerState.IsCoreMod(pkg.Id))
                    return "FAIL: 禁止覆盖核心模块：" + pkg.Id;

                if (pkg.Kind == "data")
                {
                    string dr = DataMod.Import(modsDir, pkg.DataRoot, pkg.Id, gameVersion, pkg.Name, pkg.Author, pkg.Description, archive ?? sourcePath);
                    if (dr.StartsWith("OK", StringComparison.Ordinal) && enableAfterImport && !string.IsNullOrEmpty(gameVersion))
                    {
                        string en = DataMod.Enable(modsDir, pkg.Id, gameVersion);
                        return dr + " | " + en;
                    }
                    return dr;
                }

                // 代码或混合 Mod 导入
                string srcDll = Path.Combine(pkg.PackageRoot, pkg.EntryDll);
                string peErr;
                if (!ValidatePeManagedDll(srcDll, out peErr))
                    return "FAIL: 负载校验未通过：" + peErr;

                string targetDir = Path.Combine(modsDir, pkg.Id);
                bool isUpgrade = false;
                ModState prevState = null;
                if (Directory.Exists(targetDir))
                {
                    ModMetaInfo existMeta = ReadModMeta(targetDir);
                    if (IsProtectedOrigin(existMeta.SourceOrigin))
                        return "FAIL: 目标目录「" + pkg.Id + "」属于官方内置或社区集成 Mod，拒绝通过三方包接口覆盖";
                    isUpgrade = true;
                    prevState = ManagerState.Get(modsDir, pkg.Id);
                }

                // 若该 ID 先前作为待清理项挂起，移除待删标记
                RemovePendingDelete(modsDir, pkg.Id);

                Directory.CreateDirectory(targetDir);
                bool lockedDllReplacedLater = false;
                string dstDll = Path.Combine(targetDir, pkg.EntryDll);
                Directory.CreateDirectory(Path.GetDirectoryName(dstDll));
                if (!CopyFileWithLockFallback(srcDll, dstDll, out lockedDllReplacedLater))
                    return "FAIL: 复制负载 DLL 失败（被占用且无法换名）：" + dstDll;

                CopyOptionalRuntime(pkg.PackageRoot, targetDir, pkg.EntryDll);
                WriteThirdPartyModInfo(Path.Combine(targetDir, "modinfo.txt"), pkg);

                // 确保 manifests 注册完整
                ManifestEntry me = new ManifestEntry();
                me.Folder = pkg.Id;
                me.Dll = pkg.Id + "\\" + pkg.EntryDll;
                me.Namespace = pkg.EntryNamespace;
                ModManifest.Add(modsDir, me);

                // 混合 Mod 同步导入数据树（快照并恢复玩家既有启停与优先级）
                string hybridNote = "";
                if (pkg.Kind == "hybrid")
                {
                    if (isUpgrade && DataMod.ReadRecord(modsDir, pkg.Id) != null)
                        DataMod.Remove(modsDir, pkg.Id);
                    string dataRes = DataMod.Import(modsDir, pkg.DataRoot, pkg.Id, gameVersion, pkg.Name, pkg.Author, pkg.Description, archive ?? sourcePath);
                    if (!dataRes.StartsWith("OK", StringComparison.Ordinal))
                        hybridNote = "（数据部分提示：" + dataRes + "）";
                    else
                        DataMod.SetOwnerMod(modsDir, pkg.Id, pkg.Id);
                }

                // 状态裁决：首次导入默认停用（除非调用方明确 enableAfterImport），升级保持玩家既有启停与优先级
                if (isUpgrade && prevState != null)
                {
                    ManagerState.Set(modsDir, pkg.Id, prevState.Enabled, prevState.Priority);
                }
                else
                {
                    int initPrio = pkg.DefaultPriority;
                    if (pkg.Kind == "hybrid" && initPrio == 0)
                    {
                        ModState ds = ManagerState.Get(modsDir, pkg.Id);
                        if (ds != null) initPrio = ds.Priority;
                    }
                    ManagerState.Set(modsDir, pkg.Id, enableAfterImport, initPrio);
                }
                if (pkg.Kind == "hybrid" && ManagerState.IsEnabled(modsDir, pkg.Id) && !string.IsNullOrEmpty(gameVersion))
                {
                    string enData = DataMod.Enable(modsDir, pkg.Id, gameVersion);
                    if (!enData.StartsWith("OK", StringComparison.Ordinal)) hybridNote += " | " + enData;
                }

                string depWarn = CheckDependenciesWarning(modsDir, pkg);
                string op = isUpgrade ? "已升级" : "已导入";
                string stateHint = isUpgrade
                    ? (lockedDllReplacedLater ? "；新 DLL 写入 .next，重启游戏后生效" : "；保留既有 config.txt")
                    : (enableAfterImport ? "；已立即启用" : "；默认停用（请在 F9 勾选启用）");

                return string.Format("OK: {0}{1}（{2}，id={3}）{4}{5}{6}",
                    op, pkg.Name, pkg.Kind == "hybrid" ? "混合 Mod" : "三方代码 Mod", pkg.Id,
                    stateHint, hybridNote, depWarn);
            }
            catch (Exception ex)
            {
                return "FAIL: 导入异常 " + ex.GetType().Name + ": " + ex.Message;
            }
            finally
            {
                if (staged != null) TryDeleteTree(staged);
            }
        }

        public static string Uninstall(string modsDir, string id, string gameVersion)
        {
            if (string.IsNullOrEmpty(modsDir) || string.IsNullOrEmpty(id))
                return "FAIL: 参数无效";
            modsDir = Path.GetFullPath(modsDir);
            if (ManagerState.IsCoreMod(id))
                return "FAIL: 核心模块不可卸载：" + id;

            string modDir = Path.Combine(modsDir, id);
            bool hasDir = Directory.Exists(modDir);
            DataModRecord dataRec = DataMod.ReadRecord(modsDir, id);

            if (!hasDir && dataRec != null)
                return DataMod.Remove(modsDir, id);

            if (!hasDir)
                return "FAIL: 未找到 Mod：" + id;

            ModMetaInfo meta = ReadModMeta(modDir);
            if (IsProtectedOrigin(meta.SourceOrigin))
                return "FAIL: 「" + id + "」为官方内置或社区集成 Mod，不允许卸载（请用停用或移出清单）";

            // 1. 移除清单与状态（并先把 modinfo default_enabled 改为 0 防回落误启）
            ModManifest.Remove(modsDir, id);
            ManagerState.Remove(modsDir, id);

            string dataNote = "";
            if (dataRec != null)
            {
                string dr = DataMod.Remove(modsDir, id);
                dataNote = " | 数据视图已清理（" + dr + "）";
            }

            // 2. 尝试立即删除目录；若 DLL 正在游戏域运行被锁，记录进 .pending-delete.txt 由下次启动 Shim 清理
            if (TryDeleteTreeStrict(modDir))
            {
                RemovePendingDelete(modsDir, id);
                return "OK: 已彻底卸载三方 Mod「" + id + "」" + dataNote;
            }

            // 删除被锁时强制保留禁用态以免卸载期间误运行
            ManagerState.Set(modsDir, id, false, 0);
            AppendPendingDelete(modsDir, id);
            return "OK: 「" + id + "」已移出清单并停用（DLL 正被游戏占用，剩余文件将在下次启动游戏时自动清理）" + dataNote;
        }

        static string ExtractDepIdToken(string raw)
        {
            string s = (raw ?? "").Trim();
            int cut = 0;
            while (cut < s.Length)
            {
                char ch = s[cut];
                bool ok = (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                          (ch >= '0' && ch <= '9') || ch == '_' || ch == '-' || ch == '.';
                if (!ok) break;
                cut++;
            }
            return cut > 0 ? s.Substring(0, cut) : "";
        }

        static string CheckDependenciesWarning(string modsDir, ModPackageInfo pkg)
        {
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(pkg.Requires))
            {
                foreach (string raw in pkg.Requires.Split(','))
                {
                    string dep = ExtractDepIdToken(raw);
                    if (dep.Length == 0) continue;
                    string depDir = Path.Combine(modsDir, dep);
                    bool exists = Directory.Exists(depDir) || DataMod.ReadRecord(modsDir, dep) != null;
                    if (!exists) sb.Append(" [注意: 缺少前置 Mod " + raw.Trim() + "]");
                    else if (!ManagerState.IsEnabled(modsDir, dep)) sb.Append(" [提示: 前置 Mod " + dep + " 当前未启用]");
                }
            }
            if (!string.IsNullOrEmpty(pkg.Conflicts))
            {
                foreach (string raw in pkg.Conflicts.Split(','))
                {
                    string cf = ExtractDepIdToken(raw);
                    if (cf.Length == 0) continue;
                    bool exists = Directory.Exists(Path.Combine(modsDir, cf)) || DataMod.ReadRecord(modsDir, cf) != null;
                    if (exists && ManagerState.IsEnabled(modsDir, cf))
                        sb.Append(" [警告: 与已启用的 " + cf + " 声明互斥]");
                }
            }
            return sb.ToString();
        }

        public static void WriteThirdPartyModInfo(string dstPath, ModPackageInfo pkg)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("id=" + pkg.Id);
            sb.AppendLine("name=" + (string.IsNullOrEmpty(pkg.Name) ? pkg.Id : pkg.Name));
            if (!string.IsNullOrEmpty(pkg.Version)) sb.AppendLine("version=" + pkg.Version);
            if (!string.IsNullOrEmpty(pkg.Author)) sb.AppendLine("author=" + pkg.Author);
            if (!string.IsNullOrEmpty(pkg.Contributors)) sb.AppendLine("contributors=" + pkg.Contributors);
            if (!string.IsNullOrEmpty(pkg.License)) sb.AppendLine("license=" + pkg.License);
            if (!string.IsNullOrEmpty(pkg.Description)) sb.AppendLine("description=" + pkg.Description);
            sb.AppendLine("kind=" + pkg.Kind);
            if (pkg.HasMinApi) sb.AppendLine("min_api=" + pkg.MinApi);
            if (pkg.MaxApi > 0) sb.AppendLine("max_api=" + pkg.MaxApi);
            if (!string.IsNullOrEmpty(pkg.SdkVersion)) sb.AppendLine("sdk_version=" + pkg.SdkVersion);
            if (!string.IsNullOrEmpty(pkg.GameVersion)) sb.AppendLine("game_version=" + pkg.GameVersion);
            sb.AppendLine("source_origin=third_party");
            sb.AppendLine("default_enabled=" + (pkg.DefaultEnabled ? "1" : "0"));
            sb.AppendLine("default_priority=" + pkg.DefaultPriority);
            sb.AppendLine("load_phase=" + (string.IsNullOrEmpty(pkg.LoadPhase) ? "scene" : pkg.LoadPhase));
            sb.AppendLine("entry_dll=" + pkg.EntryDll);
            sb.AppendLine("entry_namespace=" + pkg.EntryNamespace);
            if (!string.IsNullOrEmpty(pkg.Requires)) sb.AppendLine("requires=" + pkg.Requires);
            if (!string.IsNullOrEmpty(pkg.Conflicts)) sb.AppendLine("conflicts=" + pkg.Conflicts);
            if (!string.IsNullOrEmpty(pkg.Homepage)) sb.AppendLine("homepage=" + pkg.Homepage);
            if (!string.IsNullOrEmpty(pkg.UpdateRepo)) sb.AppendLine("update_repo=" + pkg.UpdateRepo);
            File.WriteAllText(dstPath, sb.ToString(), new UTF8Encoding(false));
        }

        static void CopyOptionalRuntime(string srcRoot, string dstRoot, string entryDllRel)
        {
            string entryName = Path.GetFileName(entryDllRel);
            string srcPayload = Path.Combine(srcRoot, "payload");
            string dstPayload = Path.Combine(dstRoot, "payload");
            if (Directory.Exists(srcPayload))
            {
                Directory.CreateDirectory(dstPayload);
                foreach (string f in Directory.GetFiles(srcPayload))
                {
                    string fn = Path.GetFileName(f);
                    if (string.Equals(fn, entryName, StringComparison.OrdinalIgnoreCase)) continue;
                    string to = Path.Combine(dstPayload, fn);
                    bool nextUsed;
                    CopyFileWithLockFallback(f, to, out nextUsed);
                }
            }

            foreach (string single in new string[] { "config.schema.txt", "events.txt", "README.md" })
            {
                string sp = Path.Combine(srcRoot, single);
                if (File.Exists(sp)) File.Copy(sp, Path.Combine(dstRoot, single), true);
            }

            foreach (string sub in new string[] { "data", "assets" })
            {
                string sd = Path.Combine(srcRoot, sub);
                if (Directory.Exists(sd)) CopyTreeOverwrite(sd, Path.Combine(dstRoot, sub));
            }
        }

        static void CopyTreeOverwrite(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                File.Copy(f, to, true);
                File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(f));
            }
            foreach (string d in Directory.GetDirectories(src))
                CopyTreeOverwrite(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        static bool CopyFileWithLockFallback(string src, string dst, out bool wroteNext)
        {
            wroteNext = false;
            try
            {
                File.Copy(src, dst, true);
                return true;
            }
            catch
            {
                try
                {
                    string old = dst + ".old";
                    if (File.Exists(old)) try { File.Delete(old); } catch { }
                    if (File.Exists(dst)) File.Move(dst, old);
                    File.Copy(src, dst, true);
                    return true;
                }
                catch
                {
                    try
                    {
                        File.Copy(src, dst + ".next", true);
                        wroteNext = true;
                        return true;
                    }
                    catch { return false; }
                }
            }
        }

        static void AppendPendingDelete(string modsDir, string id)
        {
            string p = PendingDeletePath(modsDir);
            List<string> items = new List<string>();
            if (File.Exists(p)) items.AddRange(File.ReadAllLines(p, Encoding.UTF8));
            bool found = false;
            foreach (string s in items)
                if (string.Equals(s.Trim(), id, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
            if (!found) items.Add(id);
            File.WriteAllLines(p, items.ToArray(), new UTF8Encoding(false));
        }

        static void RemovePendingDelete(string modsDir, string id)
        {
            string p = PendingDeletePath(modsDir);
            if (!File.Exists(p)) return;
            List<string> kept = new List<string>();
            foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
            {
                string t = raw.Trim();
                if (t.Length == 0 || string.Equals(t, id, StringComparison.OrdinalIgnoreCase)) continue;
                kept.Add(t);
            }
            if (kept.Count == 0) File.Delete(p);
            else File.WriteAllLines(p, kept.ToArray(), new UTF8Encoding(false));
        }

        static bool TryDeleteTreeStrict(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return true;
                if (DataMod.IsReparsePoint(path)) return false;
                Directory.Delete(path, true);
                return !Directory.Exists(path);
            }
            catch { return false; }
        }

        static void TryDeleteTree(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        static string MakeRelative(string root, string full)
        {
            string p = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            string f = Path.GetFullPath(full);
            return f.StartsWith(p, StringComparison.OrdinalIgnoreCase) ? f.Substring(p.Length) : Path.GetFileName(f);
        }

        static string Get(Dictionary<string, string> kv, string k)
        {
            string v;
            return kv != null && kv.TryGetValue(k, out v) && v != null ? v.Trim() : "";
        }

        static bool ParseBool(string raw, bool fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            string s = raw.Trim().ToLowerInvariant();
            if (s == "1" || s == "true" || s == "on" || s == "yes") return true;
            if (s == "0" || s == "false" || s == "off" || s == "no") return false;
            return fallback;
        }
    }
}
