// CompatChecker.cs - 非 GitHub 集成三方 Mod 7 维兼容性检测引擎（.NET 3.5 / C# 3.0）。
//
// 纯 BCL 实现（零 Unity 依赖、零非核心 Mod 硬编码，符合 Test-Isolation 规范），
// 同时编入 ModManager.dll 与 TestManager.exe 接受离线单元测试。
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace WuxiaMod
{
    public enum CompatSeverity
    {
        Ok = 0,
        Info = 1,
        Warn = 2,
        Error = 3
    }

    public sealed class CompatFinding
    {
        public CompatSeverity Severity;
        public string Code = "";
        public string Summary = "";
        public string Detail = "";
    }

    public sealed class CompatReport
    {
        public string ModId = "";
        public string Origin = "builtin";
        public string Kind = "code";
        public bool IsGithubManaged;
        public CompatSeverity Worst = CompatSeverity.Ok;
        public readonly List<CompatFinding> Findings = new List<CompatFinding>();

        public void Add(CompatSeverity sev, string code, string summary, string detail)
        {
            CompatFinding f = new CompatFinding();
            f.Severity = sev;
            f.Code = code ?? "";
            f.Summary = summary ?? "";
            f.Detail = detail ?? "";
            Findings.Add(f);
            if ((int)sev > (int)Worst) Worst = sev;
        }

        public string SummaryLine()
        {
            if (Findings.Count == 0) return "兼容正常";
            for (int i = 0; i < Findings.Count; i++)
            {
                if (Findings[i].Severity == Worst && !string.IsNullOrEmpty(Findings[i].Summary))
                    return Findings[i].Summary;
            }
            return Findings[0].Summary;
        }
    }

    public sealed class FrameworkEnv
    {
        public string FrameworkVersion = "1.0.0";
        public int ApiVersion = ModPackage.FrameworkApiVersion;
        public int MinSupportedApi = 1;
        public string GameVersion = "1.0.3.1";
    }

    public sealed class ModCompatInput
    {
        public string Id = "";
        public string Name = "";
        public string Version = "";
        public string Author = "";
        public string Contributors = "";
        public string Origin = "builtin";   // builtin | community | third_party
        public string Kind = "code";        // code | data | hybrid
        public bool Enabled;
        public bool Loaded;
        public bool HasPayload;
        public string DllPath = "";         // absolute path to payload DLL (if any)
        public Assembly LoadedAsm;          // optional running assembly
        public int MinApi = 1;
        public bool HasMinApi;
        public int MaxApi;                  // 0 = unbounded
        public string SdkVersion = "";
        public string GameVersion = "";
        public string UpdateRepo = "";
        public string Requires = "";
        public string Conflicts = "";
        public string DataState = "";
        public string DataModVersion = "";
        public int NativeStatus = -1;
        public int RuntimeErrors;
    }

    public sealed class UpgradeTargetSpec
    {
        public string TargetFrameworkVersion = "1.0.0";
        public int TargetApiVersion = ModPackage.FrameworkApiVersion;
        public int TargetMinSupportedApi = 1;
        public string TargetGameVersion = "";
        public string BreakingNotes = "";
        public readonly List<string> BreakingModIds = new List<string>();
    }

    public static class CompatChecker
    {
        public static FrameworkEnv ReadFrameworkEnv(string modsDir, string liveGameVersion)
        {
            FrameworkEnv env = new FrameworkEnv();
            if (!string.IsNullOrEmpty(liveGameVersion)) env.GameVersion = liveGameVersion.Trim();
            try
            {
                if (!string.IsNullOrEmpty(modsDir))
                {
                    string[] cands = new string[] {
                        Path.Combine(modsDir, "framework.txt"),
                        Path.Combine(Path.Combine(modsDir, "Common"), "version.txt")
                    };
                    for (int i = 0; i < cands.Length; i++)
                    {
                        if (!File.Exists(cands[i])) continue;
                        Dictionary<string, string> kv = ConfigFile.Read(cands[i]);
                        string v;
                        if (kv.TryGetValue("framework_version", out v) && v.Trim().Length > 0) env.FrameworkVersion = v.Trim();
                        int n;
                        if (kv.TryGetValue("api_version", out v) && int.TryParse(v.Trim(), out n) && n > 0) env.ApiVersion = n;
                        if (kv.TryGetValue("min_supported_api", out v) && int.TryParse(v.Trim(), out n) && n > 0) env.MinSupportedApi = n;
                        if (string.IsNullOrEmpty(liveGameVersion) && kv.TryGetValue("game_version", out v) && v.Trim().Length > 0)
                            env.GameVersion = v.Trim();
                        break;
                    }
                }
            }
            catch { }
            return env;
        }

        public static Dictionary<string, CompatReport> EvaluateAll(string modsDir, IList<ModCompatInput> mods, FrameworkEnv env)
        {
            Dictionary<string, CompatReport> results = new Dictionary<string, CompatReport>(StringComparer.OrdinalIgnoreCase);
            if (mods == null) return results;
            if (env == null) env = ReadFrameworkEnv(modsDir, null);

            Dictionary<string, ModCompatInput> index = new Dictionary<string, ModCompatInput>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mods.Count; i++)
            {
                ModCompatInput m = mods[i];
                if (m != null && !string.IsNullOrEmpty(m.Id) && !index.ContainsKey(m.Id))
                    index[m.Id] = m;
            }

            // 预收集数据覆盖计划，识别多数据包文件覆盖重合
            Dictionary<string, int> lostCounts = null;
            Dictionary<string, string> winnerIds = null;
            if (!string.IsNullOrEmpty(modsDir))
                ComputeDataOverlaps(modsDir, env.GameVersion, out lostCounts, out winnerIds);

            for (int i = 0; i < mods.Count; i++)
            {
                ModCompatInput m = mods[i];
                if (m == null || string.IsNullOrEmpty(m.Id)) continue;
                CompatReport r = EvaluateOne(m, index, env, lostCounts, winnerIds);
                results[m.Id] = r;
            }
            return results;
        }

        public static List<CompatReport> EvaluateForUpgrade(string modsDir, IList<ModCompatInput> mods, FrameworkEnv currentEnv, UpgradeTargetSpec target)
        {
            List<CompatReport> outList = new List<CompatReport>();
            if (mods == null || target == null) return outList;

            FrameworkEnv nextEnv = new FrameworkEnv();
            nextEnv.FrameworkVersion = string.IsNullOrEmpty(target.TargetFrameworkVersion)
                ? (currentEnv != null ? currentEnv.FrameworkVersion : "1.0.0")
                : target.TargetFrameworkVersion;
            nextEnv.ApiVersion = target.TargetApiVersion > 0
                ? target.TargetApiVersion
                : (currentEnv != null ? currentEnv.ApiVersion : ModPackage.FrameworkApiVersion);
            nextEnv.MinSupportedApi = target.TargetMinSupportedApi > 0
                ? target.TargetMinSupportedApi
                : (currentEnv != null ? currentEnv.MinSupportedApi : 1);
            nextEnv.GameVersion = !string.IsNullOrEmpty(target.TargetGameVersion)
                ? target.TargetGameVersion
                : (currentEnv != null ? currentEnv.GameVersion : "1.0.3.1");

            Dictionary<string, ModCompatInput> index = new Dictionary<string, ModCompatInput>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < mods.Count; i++)
                if (mods[i] != null && !string.IsNullOrEmpty(mods[i].Id) && !index.ContainsKey(mods[i].Id))
                    index[mods[i].Id] = mods[i];

            for (int i = 0; i < mods.Count; i++)
            {
                ModCompatInput m = mods[i];
                if (m == null || string.IsNullOrEmpty(m.Id)) continue;
                bool isExternal = IsExternalThirdParty(m);
                bool isExplicitBreaking = ContainsOrdinalIgnoreCase(target.BreakingModIds, m.Id);
                if (!isExternal && !isExplicitBreaking) continue;

                CompatReport r = new CompatReport();
                r.ModId = m.Id;
                r.Origin = m.Origin;
                r.Kind = m.Kind;
                r.IsGithubManaged = IsGithubManagedMod(m);

                if (isExplicitBreaking)
                {
                    r.Add(CompatSeverity.Error, "UPGRADE_BREAKING",
                        "目标版本声明破坏性不兼容",
                        "目标框架清单将「" + m.Id + "」列为不兼容变更项：" +
                        (string.IsNullOrEmpty(target.BreakingNotes) ? "请更新或停用该 Mod 后再升级。" : target.BreakingNotes));
                }

                CheckApiCompatibility(m, nextEnv, r, true);
                CheckSdkCompatibility(m, nextEnv, r);
                CheckGameCompatibility(m, nextEnv, r);
                CheckDepsAndConflicts(m, index, r);
                if (r.Findings.Count == 0)
                {
                    r.Add(CompatSeverity.Ok, "UPGRADE_OK", "预计兼容新版",
                        "符合目标框架 API v" + nextEnv.ApiVersion + "（SDK v" + nextEnv.FrameworkVersion + "）兼容条件。");
                }
                outList.Add(r);
            }
            return outList;
        }

        static CompatReport EvaluateOne(ModCompatInput m, Dictionary<string, ModCompatInput> index, FrameworkEnv env,
            Dictionary<string, int> lostCounts, Dictionary<string, string> winnerIds)
        {
            CompatReport r = new CompatReport();
            r.ModId = m.Id;
            r.Origin = string.IsNullOrEmpty(m.Origin) ? "builtin" : m.Origin;
            r.Kind = string.IsNullOrEmpty(m.Kind) ? "code" : m.Kind;
            r.IsGithubManaged = IsGithubManagedMod(m);

            // 维度 1：框架 API 范围
            CheckApiCompatibility(m, env, r, false);

            // 维度 2：DLL 二进制与 SDK ABI（仅 code / hybrid）
            if (r.Kind != "data")
            {
                CheckBinaryAndAbi(m, env, r);
                CheckSdkCompatibility(m, env, r);
            }

            // 维度 3：游戏本体版本适配（code game_version 与 data 版本）
            CheckGameCompatibility(m, env, r);

            // 维度 4：前置依赖与互斥（requires / conflicts）
            CheckDepsAndConflicts(m, index, r);

            // 维度 5：数据表 / 资源覆盖重合
            if (lostCounts != null && lostCounts.ContainsKey(m.Id))
            {
                int cnt = lostCounts[m.Id];
                string win = (winnerIds != null && winnerIds.ContainsKey(m.Id)) ? winnerIds[m.Id] : "";
                if (cnt > 0)
                {
                    r.Add(CompatSeverity.Warn, "DATA_OVERLAP",
                        "数据被更高优先级 Mod 覆盖 (" + cnt + " 文件)",
                        "有 " + cnt + " 个覆盖文件在合并裁决中被更高优先级的「" + win + "」取代；如需保留本 Mod 数据请提高优先级。");
                }
            }

            // 维度 6：非 GitHub 来源与元数据完整度
            CheckOriginAndMeta(m, r);

            return r;
        }

        static bool IsExternalThirdParty(ModCompatInput m)
        {
            return string.Equals(m.Origin, "third_party", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(m.Kind, "data", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsGithubManagedMod(ModCompatInput m)
        {
            if (string.Equals(m.Origin, "builtin", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(m.Origin, "community", StringComparison.OrdinalIgnoreCase)) return true;
            return IsValidRepoSlug(m.UpdateRepo);
        }

        public static bool IsValidRepoSlug(string repo)
        {
            if (string.IsNullOrEmpty(repo)) return false;
            string t = repo.Trim();
            int slash = t.IndexOf('/');
            if (slash <= 0 || slash >= t.Length - 1) return false;
            if (t.IndexOf('/', slash + 1) >= 0) return false;
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                          (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.' || c == '/';
                if (!ok) return false;
            }
            return true;
        }

        static void CheckApiCompatibility(ModCompatInput m, FrameworkEnv env, CompatReport r, bool forUpgrade)
        {
            if (m.HasMinApi && m.MinApi > env.ApiVersion)
            {
                r.Add(CompatSeverity.Error, "API_TOO_NEW",
                    "需要更高框架 API v" + m.MinApi,
                    (forUpgrade ? "目标" : "当前") + "框架 API 为 v" + env.ApiVersion + "，该 Mod 要求至少 API v" + m.MinApi + "，建议升级框架后再启用。");
            }
            if (m.MaxApi > 0 && m.MaxApi < env.ApiVersion)
            {
                r.Add(CompatSeverity.Error, "MAX_API_EXCEEDED",
                    "最高仅支持 API v" + m.MaxApi,
                    "该 Mod 声明仅适配到 API v" + m.MaxApi + "，与" + (forUpgrade ? "目标" : "当前") + " API v" + env.ApiVersion + " 不兼容，请联系原作者更新。");
            }
            if (m.HasMinApi && m.MinApi > 0 && m.MinApi < env.MinSupportedApi)
            {
                r.Add(CompatSeverity.Error, "API_DEPRECATED",
                    "旧版 API v" + m.MinApi + " 已停止支持",
                    (forUpgrade ? "目标" : "当前") + "框架最低支持 API v" + env.MinSupportedApi + "，该三方 Mod 所基于的旧版接口已被淘汰。");
            }
            if (IsExternalThirdParty(m) && m.Kind != "data" && (!m.HasMinApi || string.IsNullOrEmpty(m.SdkVersion)))
            {
                r.Add(CompatSeverity.Warn, "META_SDK_MISSING",
                    "未声明 SDK / API 兼容范围",
                    "该外部代码 Mod 未在 modinfo.txt 中声明完整的 min_api / sdk_version，无法严格保证跨版本 ABI 兼容。");
            }
        }

        static void CheckSdkCompatibility(ModCompatInput m, FrameworkEnv env, CompatReport r)
        {
            if (string.IsNullOrEmpty(m.SdkVersion)) return;
            SemVer modSdk, envSdk;
            if (SemVer.TryParse(m.SdkVersion, out modSdk) && SemVer.TryParse(env.FrameworkVersion, out envSdk))
            {
                if (modSdk.Major != envSdk.Major)
                {
                    r.Add(CompatSeverity.Warn, "SDK_MAJOR_DRIFT",
                        "基于旧主版本 SDK v" + modSdk.ToString() + " 编译",
                        "该 Mod 编译自 SDK v" + modSdk.ToString() + "，与当前主框架 v" + envSdk.ToString() + " 跨主版本，建议重新编译并验证。");
                }
            }
        }

        static void CheckBinaryAndAbi(ModCompatInput m, FrameworkEnv env, CompatReport r)
        {
            if (m.HasPayload && !string.IsNullOrEmpty(m.DllPath) && File.Exists(m.DllPath))
            {
                string peReason;
                if (!ModPackage.ValidatePeManagedDll(m.DllPath, out peReason))
                {
                    r.Add(CompatSeverity.Error, "PE_INVALID",
                        "负载 DLL 校验异常",
                        peReason);
                    return;
                }

                Dictionary<string, string> stamp;
                if (ModPackage.TryReadAssemblyStamp(m.DllPath, out stamp))
                {
                    string sApi;
                    int binApi;
                    if (stamp.TryGetValue("api", out sApi) && int.TryParse(sApi, out binApi))
                    {
                        if (binApi > env.ApiVersion)
                        {
                            r.Add(CompatSeverity.Error, "ABI_MISMATCH",
                                "DLL 内嵌 API v" + binApi + " 高于当前框架",
                                "二进制实际编入的公共 SDK 为 API v" + binApi + "，高于当前框架 API v" + env.ApiVersion + "。");
                        }
                        else if (binApi < env.MinSupportedApi)
                        {
                            r.Add(CompatSeverity.Error, "ABI_MISMATCH",
                                "DLL 内嵌旧版 ABI v" + binApi + " 不兼容",
                                "二进制编入的 SDK API v" + binApi + " 低于框架最低要求 v" + env.MinSupportedApi + "。");
                        }
                    }
                }
            }

            if (m.Loaded && m.LoadedAsm != null)
            {
                try
                {
                    Type modEntry = m.LoadedAsm.GetType("WuxiaMod.ModEntry", false);
                    FieldInfo hooksField = modEntry != null ? modEntry.GetField("Hooks", BindingFlags.Public | BindingFlags.Static) : null;
                    if (modEntry == null || hooksField == null)
                    {
                        r.Add(CompatSeverity.Error, "ABI_MISMATCH",
                            "缺少公共 ModEntry.Hooks 契约",
                            "已加载程序集不包含标准 WuxiaMod.ModEntry.Hooks 入口，热重载与托管门控将失效。");
                    }
                }
                catch { }
            }

            if (m.NativeStatus == 26 || m.NativeStatus == 27)
            {
                r.Add(CompatSeverity.Error, "RUNTIME_ERROR",
                    "启动原生加载失败 (状态码 " + m.NativeStatus + ")",
                    "原生引导阶段无法找到 Bootstrap.Run 或运行报错，详见该 Mod 的 logs\\native.txt。");
            }
            if (m.RuntimeErrors > 0)
            {
                r.Add(CompatSeverity.Error, "RUNTIME_ERROR",
                    "本次运行捕获 " + m.RuntimeErrors + " 次托管异常",
                    "运行期公共守卫捕获到异常，请打开「运行日志」或 logs\\errors.log 查看堆栈详情。");
            }
        }

        static void CheckGameCompatibility(ModCompatInput m, FrameworkEnv env, CompatReport r)
        {
            if (m.Kind != "data" && !string.IsNullOrEmpty(m.GameVersion) && !string.IsNullOrEmpty(env.GameVersion))
            {
                if (!SemVer.MatchesGameVersion(m.GameVersion, env.GameVersion))
                {
                    r.Add(CompatSeverity.Warn, "GAME_VER_MISMATCH",
                        "适配游戏版本 " + m.GameVersion + " ≠ 当前 " + env.GameVersion,
                        "该 Mod 声明适配游戏版本 " + m.GameVersion + "，而当前游戏为 " + env.GameVersion + "，部分反射字段可能存在版本差异。");
                }
            }

            if (m.Kind == "data" || m.Kind == "hybrid")
            {
                if (m.DataState == "broken" || m.DataState == "no-library" || m.DataState == "version-mismatch")
                {
                    r.Add(CompatSeverity.Error, "DATA_BROKEN",
                        "数据资源状态异常 (" + m.DataState + ")",
                        "外部数据包目录缺失、链接损坏或合并账本版本不符，请停用重连或移除后重新导入。");
                }
                if (!string.IsNullOrEmpty(m.DataModVersion) &&
                    !string.Equals(m.DataModVersion, "flat", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(env.GameVersion) &&
                    !SemVer.MatchesGameVersion(m.DataModVersion, env.GameVersion))
                {
                    r.Add(CompatSeverity.Warn, "DATA_VER_MISMATCH",
                        "数据包版本 " + m.DataModVersion + " ≠ 游戏 " + env.GameVersion,
                        "该数据 Mod 基于游戏 " + m.DataModVersion + " 制作，跨版本启用整表替换时可能覆盖或丢失 " + env.GameVersion + " 新增数据行。");
                }
            }
        }

        static void CheckDepsAndConflicts(ModCompatInput m, Dictionary<string, ModCompatInput> index, CompatReport r)
        {
            if (!string.IsNullOrEmpty(m.Requires))
            {
                string[] parts = m.Requires.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string depId, constraint;
                    if (!SemVer.ParseDependencyToken(parts[i], out depId, out constraint)) continue;
                    if (string.Equals(depId, m.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    ModCompatInput dep;
                    if (!index.TryGetValue(depId, out dep))
                    {
                        r.Add(CompatSeverity.Error, "REQ_MISSING",
                            "缺少前置 Mod：" + depId,
                            "该 Mod 依赖「" + parts[i].Trim() + "」，但当前尚未安装 " + depId + "。");
                        continue;
                    }
                    if (!string.IsNullOrEmpty(constraint))
                    {
                        SemVer actualVer;
                        if (!SemVer.TryParse(dep.Version, out actualVer) || !SemVer.Satisfies(actualVer, constraint))
                        {
                            r.Add(CompatSeverity.Error, "REQ_VERSION",
                                "前置版本不满足：" + parts[i].Trim(),
                                "前置「" + dep.Id + "」当前版本为 " + (string.IsNullOrEmpty(dep.Version) ? "未知" : dep.Version) + "，不满足要求 " + constraint + "。");
                            continue;
                        }
                    }
                    if (!dep.Enabled)
                    {
                        r.Add(CompatSeverity.Warn, "REQ_DISABLED",
                            "前置 Mod 未启用：" + depId,
                            "已安装前置「" + dep.Id + "」，但当前处于停用状态，启用本 Mod 前请先勾选启用它。");
                    }
                }
            }

            if (!string.IsNullOrEmpty(m.Conflicts))
            {
                string[] cparts = m.Conflicts.Split(',');
                for (int i = 0; i < cparts.Length; i++)
                {
                    string cf = cparts[i].Trim();
                    if (cf.Length == 0 || string.Equals(cf, m.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    ModCompatInput other;
                    if (!index.TryGetValue(cf, out other)) continue;
                    if (other.Enabled)
                    {
                        r.Add(CompatSeverity.Error, "CONFLICT_ACTIVE",
                            "与已启用的 " + other.Id + " 互斥",
                            "本 Mod 声明与「" + other.Id + "」冲突且对方正在启用，请停用其中一个避免游戏异常。");
                    }
                    else
                    {
                        r.Add(CompatSeverity.Info, "CONFLICT_INSTALLED",
                            "声明与 " + other.Id + " 互斥（当前未同启）",
                            "双方声明互斥，切勿同时勾选启用。");
                    }
                }
            }
        }

        static void CheckOriginAndMeta(ModCompatInput m, CompatReport r)
        {
            if (IsExternalThirdParty(m) && !IsValidRepoSlug(m.UpdateRepo))
            {
                r.Add(CompatSeverity.Info, "NON_GITHUB_LOCAL",
                    "非 GitHub 集成三方源（需手动更新）",
                    "此 Mod 未合入 WuXiaMods GitHub 主仓且未配置独立 update_repo，一键更新不会覆盖它，需自行向原作者获取新版。");
            }

            bool isExt = IsExternalThirdParty(m);
            SemVer tmp;
            if (string.IsNullOrEmpty(m.Author))
            {
                r.Add(isExt ? CompatSeverity.Warn : CompatSeverity.Info, "META_INCOMPLETE",
                    "缺少原作者署名",
                    "modinfo.txt 未填写 author 字段。");
            }
            if (string.IsNullOrEmpty(m.Version) || !SemVer.TryParse(m.Version, out tmp))
            {
                r.Add(isExt ? CompatSeverity.Warn : CompatSeverity.Info, "META_INCOMPLETE",
                    string.IsNullOrEmpty(m.Version) ? "缺少版本号声明" : ("非规范版本号：" + m.Version),
                    "modinfo.txt 的 version 推荐使用规范三段式（如 1.0.0）以便版本与依赖校验。");
            }
        }

        static void ComputeDataOverlaps(string modsDir, string gameVersion,
            out Dictionary<string, int> lostCounts, out Dictionary<string, string> winnerIds)
        {
            lostCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            winnerIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                List<DataFilePlan> plan = DataMod.CollectPlan(modsDir, gameVersion);
                if (plan == null || plan.Count == 0) return;

                Dictionary<string, string> winByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < plan.Count; i++)
                {
                    if (!plan[i].Won) continue;
                    string key = (plan[i].IsImage ? "I|" : "M|") + plan[i].Rel;
                    winByPath[key] = plan[i].Id;
                }
                for (int i = 0; i < plan.Count; i++)
                {
                    if (plan[i].Won) continue;
                    int prev = 0;
                    lostCounts.TryGetValue(plan[i].Id, out prev);
                    lostCounts[plan[i].Id] = prev + 1;
                    if (!winnerIds.ContainsKey(plan[i].Id))
                    {
                        string key = (plan[i].IsImage ? "I|" : "M|") + plan[i].Rel;
                        string w;
                        if (winByPath.TryGetValue(key, out w)) winnerIds[plan[i].Id] = w;
                    }
                }
            }
            catch { }
        }

        static bool ContainsOrdinalIgnoreCase(List<string> list, string target)
        {
            if (list == null || string.IsNullOrEmpty(target)) return false;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], target, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
