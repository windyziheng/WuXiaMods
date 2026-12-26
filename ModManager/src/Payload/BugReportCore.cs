// BugReportCore.cs - 开源 Bug 反馈核心纯逻辑层（零 Unity 依赖，.NET 3.5 / C# 3.0）。
//
// 职责：
//   * 问题分类元数据、GitHub Issue URL 构造与白名单安全校验（含 URL <=1600 字符截断保护）
//   * 确定性本地隐私脱敏（<USERPROFILE> / <USER> / <GAMEROOT> / <STEAMID>）
//   * native.txt 状态码译文、共享只读末尾日志截取（UTF-8 多字节安全边界）
//   * ISSUE_REPORT.md / report.json 结构化生成与诊断包 ZIP 组装
//   * 作为纯 BCL 代码同时编入 TestManager.exe 接受离线自动化契约测试
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WuxiaMod;

namespace ModManager
{
    public sealed class BugCategoryDef
    {
        public readonly string Id;
        public readonly string DisplayName;
        public readonly string GitHubLabel;

        public BugCategoryDef(string id, string displayName, string gitHubLabel)
        {
            Id = id;
            DisplayName = displayName;
            GitHubLabel = gitHubLabel;
        }
    }

    public sealed class BugReportInput
    {
        public int CategoryIndex;
        public string ModFolder = "__ALL__";
        public string ModDisplayName = "全部 / 框架通用";
        public string ModOrigin = "builtin";
        public string ModAuthor = "";
        public string ModHomepage = "";
        public string Title = "";
        public string Description = "";

        public bool IncludeEnv = true;
        public bool IncludeConfigs = true;
        public bool IncludeLogs = true;
        public bool IncludeStateSummary = true;
        public bool IncludeScreenshot = true;
        public bool IncludeRawSave = false;

        public string SelectedSaveId = "";
        public string SelectedSaveLabel = "";
        public string AttachedImagePath = "";
        public bool RedactPrivacy = true;
        public bool Authorized = false;
    }

    public sealed class BugFileSpec
    {
        public string ZipPath;
        public string CategoryCn;
        public long EstimatedBytes;
        public string TruncatedNote = "";
        public string SourcePath = "";
        public byte[] RawBytes;
        public string TextContent;
        public bool ApplyRedaction = true;
        public bool PreferStore = false;
        public DateTime ModifiedUtc = DateTime.UtcNow;
    }

    public sealed class BugPackResult
    {
        public bool Ok;
        public string ZipPath;
        public int FileCount;
        public long ZipBytes;
        public long RawBytes;
        public string IssueMarkdown;
        public string GitHubUrl;
        public bool UrlTruncated;
        public readonly List<string> Warnings = new List<string>();
        public string Error;
    }

    public static class BugReportCore
    {
        public const string RepoUrl = "https://github.com/windyziheng/WuXiaMods";
        public const string NewIssueBaseUrl = "https://github.com/windyziheng/WuXiaMods/issues/new";

        public const int MaxUnityLogBytes = 512 * 1024;
        public const int MaxErrorLogBytes = 256 * 1024;
        public const int MaxModLogBytes = 128 * 1024;
        public const int MaxAttachedImageBytes = 8 * 1024 * 1024;
        public const int MaxSaveBytes = 8 * 1024 * 1024;
        public const int MaxTotalRawBytes = 18 * 1024 * 1024;
        public const int MaxIssueUrlLength = 1600;

        public static readonly BugCategoryDef[] Categories = new BugCategoryDef[]
        {
            new BugCategoryDef("crash", "崩溃 / 报错", "bug"),
            new BugCategoryDef("visual", "画面 / 场景异常", "bug"),
            new BugCategoryDef("gameplay", "功能 / 剧情失效", "bug"),
            new BugCategoryDef("perf", "性能 / 卡顿", "performance"),
            new BugCategoryDef("codex", "攻略 / 数据勘误", "documentation"),
            new BugCategoryDef("hotkey", "快捷键 / 操作问题", "bug"),
            new BugCategoryDef("compat", "三方 Mod 兼容", "bug"),
            new BugCategoryDef("other", "其他 / 功能建议", "enhancement")
        };

        public static BugCategoryDef GetCategory(int index)
        {
            if (index < 0 || index >= Categories.Length) return Categories[0];
            return Categories[index];
        }

        // ---------------------------------------------------------------- 隐私脱敏（无正则回溯，纯确定性替换）

        public static string RedactText(string text, string gameRoot, string userProfile, string userName, string machineName)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string s = text;

            if (!IsBlank(gameRoot))
            {
                string gr = gameRoot.Trim().TrimEnd('\\', '/');
                if (gr.Length >= 3)
                {
                    s = ReplaceOrdinalIgnoreCase(s, gr.Replace('/', '\\'), "<GAMEROOT>");
                    s = ReplaceOrdinalIgnoreCase(s, gr.Replace('\\', '/'), "<GAMEROOT>");
                }
            }

            if (!IsBlank(userProfile))
            {
                string up = userProfile.Trim().TrimEnd('\\', '/');
                if (up.Length >= 3)
                {
                    s = ReplaceOrdinalIgnoreCase(s, up.Replace('/', '\\'), "<USERPROFILE>");
                    s = ReplaceOrdinalIgnoreCase(s, up.Replace('\\', '/'), "<USERPROFILE>");
                }
            }

            s = RedactUsersSegments(s);
            s = RedactSteamUserdataSegments(s);

            if (!IsBlank(userName) && userName.Trim().Length >= 3)
            {
                string u = userName.Trim();
                s = ReplaceOrdinalIgnoreCase(s, "\\" + u + "\\", "\\<USER>\\");
                s = ReplaceOrdinalIgnoreCase(s, "/" + u + "/", "/<USER>/");
            }

            if (!IsBlank(machineName) && machineName.Trim().Length >= 4)
            {
                string m = machineName.Trim();
                s = ReplaceOrdinalIgnoreCase(s, m, "<MACHINE>");
            }

            return s;
        }

        static string RedactUsersSegments(string s)
        {
            return RedactAfterToken(s, "\\users\\", "/", false, "<USER>", delegate(string sep)
            {
                return RedactAfterToken(sep, "/users/", "\\", false, "<USER>", null);
            });
        }

        static string RedactSteamUserdataSegments(string s)
        {
            string step1 = RedactAfterToken(s, "\\userdata\\", "/", true, "<STEAMID>", null);
            return RedactAfterToken(step1, "/userdata/", "\\", true, "<STEAMID>", null);
        }

        static string RedactAfterToken(string s, string token, string altStopSep, bool digitsOnly, string replacement,
            Func<string, string> nextPass)
        {
            int pos = 0;
            StringBuilder sb = null;
            int len = s.Length;
            int tokLen = token.Length;

            while (pos < len)
            {
                int idx = s.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    if (sb != null) sb.Append(s, pos, len - pos);
                    break;
                }

                int segStart = idx + tokLen;
                int segEnd = segStart;
                while (segEnd < len)
                {
                    char c = s[segEnd];
                    if (c == '\\' || c == '/' || c == '\r' || c == '\n' || c == '"' || c == '\'' || c == '>' || c == '|')
                        break;
                    if (digitsOnly && (c < '0' || c > '9'))
                        break;
                    if (!digitsOnly && char.IsWhiteSpace(c))
                        break;
                    segEnd++;
                }

                bool validSeg = segEnd > segStart;
                if (digitsOnly && (segEnd - segStart) < 3) validSeg = false;
                if (validSeg)
                {
                    string seg = s.Substring(segStart, segEnd - segStart);
                    if (seg == replacement || seg == "<USERPROFILE>" || seg == "<GAMEROOT>")
                        validSeg = false;
                }

                if (!validSeg)
                {
                    if (sb != null) sb.Append(s, pos, segStart - pos);
                    pos = segStart;
                    continue;
                }

                if (sb == null) sb = new StringBuilder(len);
                sb.Append(s, pos, segStart - pos);
                sb.Append(replacement);
                pos = segEnd;
            }

            string res = sb != null ? sb.ToString() : s;
            return nextPass != null ? nextPass(res) : res;
        }

        public static string ReplaceOrdinalIgnoreCase(string source, string find, string replacement)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(find)) return source;
            int pos = 0;
            StringBuilder sb = null;
            while (pos < source.Length)
            {
                int idx = source.IndexOf(find, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    if (sb != null) sb.Append(source, pos, source.Length - pos);
                    break;
                }
                if (sb == null) sb = new StringBuilder(source.Length);
                sb.Append(source, pos, idx - pos);
                sb.Append(replacement);
                pos = idx + find.Length;
            }
            return sb != null ? sb.ToString() : source;
        }

        // ---------------------------------------------------------------- native.txt 状态解码与共享读日志

        public static string NativeStatusMeaning(int stage)
        {
            switch (stage)
            {
                case 0: return "start（原生入口刚启动）";
                case 1: return "hook loaded（ModHook.dll 已加载）";
                case 2: return "original hello called（原版导出已透传）";
                case 3: return "mono bound（Mono 导出绑定完成）";
                case 5: return "domain ok（Mono 域已就绪）";
                case 7: return "payload found / mods listed（已定位负载清单）";
                case 8: return "SUCCESS（加载链完整成功）";
                case 9: return "DISABLED（启动期跳过，支持 F9 热加载）";
                case 21: return "ModHook.dll load FAILED（原版备份缺失或损坏）";
                case 23: return "mono.dll load failed（非游戏进程或 Mono 未初始化）";
                case 25: return "mono_domain_get returned null（Mono 域尚未建立）";
                case 26: return "payload open / Bootstrap lookup FAILED（找不到负载 DLL 或入口方法）";
                case 27: return "bootstrap exception（托管启动抛异常，见附加错因）";
                case 28: return "no mods found（mods.txt 为空或缺失）";
                default: return "unknown stage (" + stage + ")";
            }
        }

        public static string DecodeNativeStatus(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "(native.txt 不存在或为空)";
            if (bytes.Length < 8) return "(native.txt 字节过短: " + bytes.Length + " bytes)";
            int stage = bytes[0];
            int calls = BitConverter.ToInt32(bytes, 4);
            StringBuilder sb = new StringBuilder();
            sb.Append("stage=").Append(stage).Append(" calls=").Append(calls)
              .Append(" | ").Append(NativeStatusMeaning(stage));
            if (bytes.Length > 8)
            {
                string extra = Encoding.UTF8.GetString(bytes, 8, bytes.Length - 8).Trim('\0', '\r', '\n', ' ');
                if (extra.Length > 0) sb.Append(" | note=").Append(extra);
            }
            return sb.ToString();
        }

        public static string ReadTailUtf8(string filePath, int maxBytes, out bool truncated, out long totalBytes)
        {
            truncated = false;
            totalBytes = 0;
            if (IsBlank(filePath) || !File.Exists(filePath)) return "";

            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            {
                totalBytes = fs.Length;
                if (totalBytes == 0) return "";
                int take = totalBytes > maxBytes ? maxBytes : (int)totalBytes;
                long offset = totalBytes - take;
                if (offset > 0)
                {
                    truncated = true;
                    fs.Seek(offset, SeekOrigin.Begin);
                }
                byte[] buf = new byte[take];
                int readTotal = 0;
                while (readTotal < take)
                {
                    int n = fs.Read(buf, readTotal, take - readTotal);
                    if (n <= 0) break;
                    readTotal += n;
                }
                int skip = 0;
                if (truncated)
                {
                    // Skip leading UTF-8 continuation bytes (10xxxxxx) at cut boundary to prevent garbled glyphs
                    while (skip < readTotal && skip < 3 && (buf[skip] & 0xC0) == 0x80)
                        skip++;
                }
                string text = Encoding.UTF8.GetString(buf, skip, Math.Max(0, readTotal - skip));
                if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
                if (!truncated) return text;
                string head = string.Format(CultureInfo.InvariantCulture,
                    "[日志已截取末尾 {0:F1} KB / 原文件总计 {1:F1} KB]\r\n",
                    (readTotal - skip) / 1024.0, totalBytes / 1024.0);
                return head + text;
            }
        }

        // ---------------------------------------------------------------- Markdown / JSON / URL 构造

        public static string BuildIssueMarkdown(BugReportInput input, string envSummaryBrief,
            string modSummaryTable, string errorExcerpt, IList<BugFileSpec> packedFiles,
            string zipFileName, long zipBytes)
        {
            BugReportInput cfg = input ?? new BugReportInput();
            BugCategoryDef cat = GetCategory(cfg.CategoryIndex);
            string title = IsBlank(cfg.Title) ? "（请填写问题标题）" : cfg.Title.Trim();
            string desc = IsBlank(cfg.Description)
                ? "1. 触发前所在场景与操作：\n2. 实际看到的异常现象：\n3. 是否必现："
                : cfg.Description.Trim();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("### 问题概述");
            sb.Append("- **问题分类**：").AppendLine(cat.DisplayName);
            sb.Append("- **关联 Mod**：").Append(IsBlank(cfg.ModDisplayName) ? "全部 / 框架通用" : cfg.ModDisplayName);
            if (!IsBlank(cfg.ModFolder) && cfg.ModFolder != "__ALL__" && cfg.ModFolder != "__UNKNOWN__")
                sb.Append(" (`").Append(cfg.ModFolder).Append("`)");
            if (string.Equals(cfg.ModOrigin, "third_party", StringComparison.OrdinalIgnoreCase))
                sb.Append(" [三方 Mod]");
            sb.AppendLine();
            sb.Append("- **简短标题**：").AppendLine(title);
            sb.AppendLine();
            sb.AppendLine("### 复现步骤与现象描述");
            sb.AppendLine(desc);
            sb.AppendLine();
            sb.AppendLine("### 运行环境摘要");
            sb.AppendLine(IsBlank(envSummaryBrief) ? "- （未采集环境配置）" : envSummaryBrief.TrimEnd());
            sb.AppendLine();
            if (!IsBlank(modSummaryTable))
            {
                sb.AppendLine("### Mod 状态一览");
                sb.AppendLine(modSummaryTable.TrimEnd());
                sb.AppendLine();
            }
            if (!IsBlank(errorExcerpt))
            {
                sb.AppendLine("### 最近错误日志节选");
                sb.AppendLine("```text");
                sb.AppendLine(errorExcerpt.TrimEnd());
                sb.AppendLine("```");
                sb.AppendLine();
            }
            sb.AppendLine("### 诊断附件清单");
            if (!IsBlank(zipFileName))
            {
                sb.Append("- **本地诊断包**：`").Append(zipFileName).Append("` (")
                  .Append(FormatSize(zipBytes)).Append("，共 ")
                  .Append(packedFiles != null ? packedFiles.Count : 0).AppendLine(" 个文件)");
            }
            else
            {
                sb.AppendLine("- **本地诊断包**：未打包（纯文字反馈）");
            }
            sb.Append("- **隐私脱敏**：").AppendLine(cfg.RedactPrivacy ? "已开启（已替换用户名 / 本机路径 / SteamID）" : "未开启");
            sb.Append("- **包含内容**：")
              .Append(cfg.IncludeEnv ? "[✓]系统配置 " : "[ ]系统配置 ")
              .Append(cfg.IncludeConfigs ? "[✓]Mod配置 " : "[ ]Mod配置 ")
              .Append(cfg.IncludeLogs ? "[✓]运行日志 " : "[ ]运行日志 ")
              .Append(cfg.IncludeStateSummary ? "[✓]存档状态摘要 " : "[ ]存档状态摘要 ")
              .Append(cfg.IncludeScreenshot ? "[✓]游戏截图 " : "[ ]游戏截图 ")
              .Append(cfg.IncludeRawSave ? "[✓]原始存档(.Save)" : "[ ]原始存档")
              .AppendLine();
            if (!IsBlank(zipFileName))
                sb.AppendLine("> 请将资源管理器中生成的上述 `.zip` 文件直接拖入本 Issue 编辑框即可。");
            return sb.ToString();
        }

        public static string BuildReportJson(BugReportInput input, string envSummaryBrief,
            IList<string[]> modStates, IList<BugFileSpec> packedFiles, IList<string> warnings, string zipFileName)
        {
            BugReportInput cfg = input ?? new BugReportInput();
            BugCategoryDef cat = GetCategory(cfg.CategoryIndex);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.Append("  \"schema_version\": 1,").AppendLine();
            sb.Append("  \"generated_utc\": ").Append(JsonStr(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))).AppendLine(",");
            sb.Append("  \"privacy_redacted\": ").Append(cfg.RedactPrivacy ? "true" : "false").AppendLine(",");
            sb.Append("  \"bundle_name\": ").Append(JsonStr(zipFileName ?? "")).AppendLine(",");
            sb.Append("  \"category\": ").Append(JsonStr(cat.Id)).AppendLine(",");
            sb.Append("  \"category_label\": ").Append(JsonStr(cat.DisplayName)).AppendLine(",");
            sb.Append("  \"github_label\": ").Append(JsonStr(cat.GitHubLabel)).AppendLine(",");
            sb.Append("  \"target_mod\": ").Append(JsonStr(cfg.ModFolder ?? "")).AppendLine(",");
            sb.Append("  \"target_mod_name\": ").Append(JsonStr(cfg.ModDisplayName ?? "")).AppendLine(",");
            sb.Append("  \"target_mod_origin\": ").Append(JsonStr(cfg.ModOrigin ?? "")).AppendLine(",");
            sb.Append("  \"title\": ").Append(JsonStr(cfg.Title ?? "")).AppendLine(",");
            sb.Append("  \"description\": ").Append(JsonStr(cfg.Description ?? "")).AppendLine(",");
            sb.Append("  \"environment_brief\": ").Append(JsonStr(envSummaryBrief ?? "")).AppendLine(",");

            sb.AppendLine("  \"mods\": [");
            if (modStates != null)
            {
                for (int i = 0; i < modStates.Count; i++)
                {
                    string[] m = modStates[i];
                    if (m == null || m.Length < 6) continue;
                    sb.Append("    {\"folder\": ").Append(JsonStr(m[0]))
                      .Append(", \"name\": ").Append(JsonStr(m[1]))
                      .Append(", \"version\": ").Append(JsonStr(m[2]))
                      .Append(", \"origin\": ").Append(JsonStr(m[3]))
                      .Append(", \"kind\": ").Append(JsonStr(m[4]))
                      .Append(", \"status\": ").Append(JsonStr(m[5]))
                      .Append("}");
                    sb.AppendLine(i + 1 < modStates.Count ? "," : "");
                }
            }
            sb.AppendLine("  ],");

            sb.AppendLine("  \"warnings\": [");
            if (warnings != null)
            {
                for (int i = 0; i < warnings.Count; i++)
                {
                    sb.Append("    ").Append(JsonStr(warnings[i] ?? ""));
                    sb.AppendLine(i + 1 < warnings.Count ? "," : "");
                }
            }
            sb.AppendLine("  ],");

            sb.AppendLine("  \"files\": [");
            if (packedFiles != null)
            {
                for (int i = 0; i < packedFiles.Count; i++)
                {
                    BugFileSpec f = packedFiles[i];
                    sb.Append("    {\"path\": ").Append(JsonStr(f.ZipPath))
                      .Append(", \"category\": ").Append(JsonStr(f.CategoryCn ?? ""))
                      .Append(", \"bytes\": ").Append(f.RawBytes != null ? f.RawBytes.Length : (int)f.EstimatedBytes)
                      .Append(", \"note\": ").Append(JsonStr(f.TruncatedNote ?? ""))
                      .Append("}");
                    sb.AppendLine(i + 1 < packedFiles.Count ? "," : "");
                }
            }
            sb.AppendLine("  ]");
            sb.Append("}");
            return sb.ToString();
        }

        public static string BuildGitHubIssueUrl(BugReportInput input, string fullMarkdown, string envSummaryBrief, out bool bodyTruncated)
        {
            bodyTruncated = false;
            BugReportInput cfg = input ?? new BugReportInput();
            BugCategoryDef cat = GetCategory(cfg.CategoryIndex);

            string modTag = (!IsBlank(cfg.ModFolder) && cfg.ModFolder != "__ALL__" && cfg.ModFolder != "__UNKNOWN__")
                ? ("[" + cfg.ModFolder + "] ") : "";
            string rawTitle = IsBlank(cfg.Title) ? "请简要描述遇到的问题" : cfg.Title.Trim();
            if (rawTitle.Length > 72) rawTitle = rawTitle.Substring(0, 72);
            string fullTitle = "[Bug]" + modTag + " " + rawTitle;

            string basePrefix = NewIssueBaseUrl
                + "?template=bug_report.md"
                + "&labels=" + EscapeDataLong(cat.GitHubLabel)
                + "&title=" + EscapeDataLong(fullTitle)
                + "&body=";

            string candidateBody = IsBlank(fullMarkdown) ? "" : fullMarkdown;
            if (candidateBody.Length > 900)
            {
                bodyTruncated = true;
            }
            else
            {
                string fullUrl = basePrefix + EscapeDataLong(candidateBody);
                if (fullUrl.Length <= MaxIssueUrlLength)
                    return fullUrl;
                bodyTruncated = true;
            }

            string shortBody = "> 完整问题描述、环境与日志摘要已自动复制到剪贴板！\n"
                + "> 请直接在此框按 `Ctrl+V` 粘贴替换，并将文件夹中选中的诊断包 `.zip` 拖入此处。\n\n"
                + "- **问题分类**：" + cat.DisplayName + "\n"
                + "- **关联 Mod**：" + (IsBlank(cfg.ModDisplayName) ? "全部 / 框架通用" : cfg.ModDisplayName) + "\n";
            if (!IsBlank(envSummaryBrief))
            {
                string briefLine = envSummaryBrief.Replace("\r", "").Split('\n')[0];
                if (briefLine.Length <= 140) shortBody += briefLine + "\n";
            }

            string shortUrl = basePrefix + EscapeDataLong(shortBody);
            if (shortUrl.Length <= MaxIssueUrlLength)
                return shortUrl;

            // Ultra-short fallback if user title itself had many multibyte chars
            string miniBody = "> 请按 Ctrl+V 粘贴剪贴板中的完整 Issue 报告，并拖入本地诊断包 .zip。";
            string miniUrl = basePrefix + EscapeDataLong(miniBody);
            if (miniUrl.Length <= MaxIssueUrlLength)
                return miniUrl;

            return NewIssueBaseUrl + "?template=bug_report.md&labels=" + EscapeDataLong(cat.GitHubLabel);
        }

        public static bool IsSafeExternalUrl(string url, bool requireMainRepo)
        {
            if (IsBlank(url)) return false;
            string u = url.Trim();
            if (!u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
            for (int i = 0; i < u.Length; i++)
            {
                char c = u[i];
                if (c <= ' ' || c == '"' || c == '\'' || c == '<' || c == '>' || c == '|') return false;
            }
            if (requireMainRepo)
            {
                if (!u.StartsWith(RepoUrl + "/", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(u, RepoUrl, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        public static BugPackResult PackBundle(string outputZipPath, BugReportInput input,
            IList<BugFileSpec> specs, string issueMarkdown, string reportJson,
            IList<string> warnings, string gameRoot, string userProfile, string userName, string machineName)
        {
            BugPackResult res = new BugPackResult();
            res.ZipPath = outputZipPath;
            if (warnings != null)
            {
                for (int i = 0; i < warnings.Count; i++)
                    if (!IsBlank(warnings[i])) res.Warnings.Add(warnings[i]);
            }

            try
            {
                BugReportInput cfg = input ?? new BugReportInput();
                List<ZipEntryData> zipEntries = new List<ZipEntryData>();
                List<BugFileSpec> finalSpecs = new List<BugFileSpec>();
                long totalRaw = 0;

                if (specs != null)
                {
                    for (int i = 0; i < specs.Count; i++)
                    {
                        BugFileSpec spec = specs[i];
                        if (spec == null || IsBlank(spec.ZipPath)) continue;

                        byte[] data = spec.RawBytes;
                        if (data == null && spec.TextContent != null)
                        {
                            string txt = cfg.RedactPrivacy && spec.ApplyRedaction
                                ? RedactText(spec.TextContent, gameRoot, userProfile, userName, machineName)
                                : spec.TextContent;
                            data = Encoding.UTF8.GetBytes(txt);
                        }
                        if (data == null) continue;

                        if (totalRaw + data.Length > MaxTotalRawBytes)
                        {
                            res.Warnings.Add("超出诊断包总体积上限，已跳过：" + spec.ZipPath + " (" + FormatSize(data.Length) + ")");
                            continue;
                        }

                        totalRaw += data.Length;
                        spec.RawBytes = data;
                        spec.EstimatedBytes = data.Length;
                        finalSpecs.Add(spec);

                        ZipEntryData ze = new ZipEntryData();
                        ze.Path = spec.ZipPath;
                        ze.Data = data;
                        ze.ModifiedUtc = spec.ModifiedUtc;
                        ze.PreferStore = spec.PreferStore;
                        zipEntries.Add(ze);
                    }
                }

                string mdFinal = cfg.RedactPrivacy
                    ? RedactText(issueMarkdown ?? "", gameRoot, userProfile, userName, machineName)
                    : (issueMarkdown ?? "");
                string jsonFinal = cfg.RedactPrivacy
                    ? RedactText(reportJson ?? "{}", gameRoot, userProfile, userName, machineName)
                    : (reportJson ?? "{}");

                byte[] mdBytes = Encoding.UTF8.GetBytes(mdFinal);
                byte[] jsonBytes = Encoding.UTF8.GetBytes(jsonFinal);
                totalRaw += mdBytes.Length + jsonBytes.Length;

                ZipEntryData zeMd = new ZipEntryData();
                zeMd.Path = "ISSUE_REPORT.md";
                zeMd.Data = mdBytes;
                zeMd.ModifiedUtc = DateTime.UtcNow;
                zipEntries.Insert(0, zeMd);

                ZipEntryData zeJson = new ZipEntryData();
                zeJson.Path = "report.json";
                zeJson.Data = jsonBytes;
                zeJson.ModifiedUtc = DateTime.UtcNow;
                zipEntries.Insert(1, zeJson);

                ZipCreate.Create(outputZipPath, zipEntries);

                FileInfo fi = new FileInfo(outputZipPath);
                res.Ok = fi.Exists;
                res.FileCount = zipEntries.Count;
                res.RawBytes = totalRaw;
                res.ZipBytes = fi.Exists ? fi.Length : 0;
                res.IssueMarkdown = mdFinal;

                bool urlTrunc;
                res.GitHubUrl = BuildGitHubIssueUrl(cfg, mdFinal, "", out urlTrunc);
                res.UrlTruncated = urlTrunc;
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Error = ex.GetType().Name + ": " + ex.Message;
            }
            return res;
        }

        // ---------------------------------------------------------------- 小工具

        public static string EscapeDataLong(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            const int Chunk = 4096;
            if (s.Length <= Chunk) return Uri.EscapeDataString(s);
            StringBuilder sb = new StringBuilder(s.Length * 2);
            for (int i = 0; i < s.Length; i += Chunk)
            {
                int len = Math.Min(Chunk, s.Length - i);
                sb.Append(Uri.EscapeDataString(s.Substring(i, len)));
            }
            return sb.ToString();
        }

        public static string JsonStr(string s)
        {
            if (s == null) return "null";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("F2", CultureInfo.InvariantCulture) + " MB";
        }

        public static bool IsBlank(string s)
        {
            return string.IsNullOrEmpty(s) || s.Trim().Length == 0;
        }
    }
}
