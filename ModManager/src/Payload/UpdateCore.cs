// UpdateCore.cs - GitHub Release 检查、Manifest 解析、版本对比、网络容错分类与锁安全升级规划（.NET 3.5 / C# 3.0）。
//
// 纯 BCL 实现（零 Unity 依赖），同时编入 ModManager.dll 与 TestManager.exe。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WuxiaMod;

namespace ModManager
{
    public sealed class ModVersionDiff
    {
        public string Id = "";
        public string Name = "";
        public string Author = "";
        public string Contributors = "";
        public string Origin = "builtin";
        public string LocalVersion = "";
        public string RemoteVersion = "";
        public string DiffKind = "same"; // new | upgraded | same
    }

    public sealed class ThirdPartyUpdateItem
    {
        public string Id = "";
        public string Name = "";
        public string Repo = "";
        public string LocalVersion = "";
        public string RemoteVersion = "";
        public string HtmlUrl = "";
        public bool HasUpdate;
        public string Error = "";
    }

    public sealed class UpdateCheckResult
    {
        public bool Ok;
        public string ErrorCode = "";
        public string ErrorMessage = "";
        public string Repo = UpdateCore.DefaultRepo;
        public string LocalFrameworkVersion = "1.0.0";
        public string RemoteFrameworkVersion = "";
        public bool HasUpdate;
        public string PublishedUtc = "";
        public string HtmlUrl = "";
        public string ZipUrl = "";
        public string ShaUrl = "";
        public string ExpectedSha256 = "";
        public string ManifestUrl = "";
        public string ReleaseNotes = "";
        public int TargetApiVersion = ModPackage.FrameworkApiVersion;
        public int TargetMinSupportedApi = 1;
        public string TargetGameVersion = "";
        public string BreakingNotes = "";
        public readonly List<string> BreakingModIds = new List<string>();
        public readonly List<ModVersionDiff> ModDiffs = new List<ModVersionDiff>();
        public readonly List<ThirdPartyUpdateItem> ThirdPartyUpdates = new List<ThirdPartyUpdateItem>();
        public bool FromMock;
        public string CheckedUtc = "";
    }

    public sealed class UpdateApplyStatus
    {
        public string Stage = "idle"; // idle | running | done | failed | cancelled
        public int Percent;
        public string Message = "";
        public string ErrorCode = "";
        public bool NeedsRestart;
        public int LockedRenamedCount;
        public int PendingNextCount;
        public string BackupDir = "";
        public string AppliedVersion = "";
    }

    public static class UpdateCore
    {
        public const string DefaultRepo = "windyziheng/WuXiaMods";
        public const string DefaultReleasesPage = "https://github.com/windyziheng/WuXiaMods/releases";

        public static string UpdaterDir(string modsDir)
        {
            return Path.Combine(modsDir, ".updater");
        }

        public static string LastCheckPath(string modsDir)
        {
            return Path.Combine(UpdaterDir(modsDir), "last-check.txt");
        }

        public static string PendingRestartPath(string modsDir)
        {
            return Path.Combine(UpdaterDir(modsDir), "pending-restart.txt");
        }

        public static bool IsPendingRestart(string modsDir, out string targetVer)
        {
            targetVer = "";
            try
            {
                string p = PendingRestartPath(modsDir);
                if (!File.Exists(p)) return false;
                targetVer = File.ReadAllText(p, Encoding.UTF8).Trim();
                return true;
            }
            catch { return false; }
        }

        public static void MarkPendingRestart(string modsDir, string targetVer)
        {
            try
            {
                Directory.CreateDirectory(UpdaterDir(modsDir));
                File.WriteAllText(PendingRestartPath(modsDir), (targetVer ?? "").Trim(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool ShouldAutoCheck(string modsDir, string mode, DateTime nowUtc)
        {
            if (string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(mode, "always", StringComparison.OrdinalIgnoreCase)) return true;

            // daily 默认策略：成功检查冷却 24 小时，失败退避冷却 1 小时（断网不刷请求）
            string p = LastCheckPath(modsDir);
            if (!File.Exists(p)) return true;
            try
            {
                Dictionary<string, string> kv = ConfigFile.Read(p);
                string ts;
                if (!kv.TryGetValue("checked_utc", out ts) || string.IsNullOrEmpty(ts)) return true;
                DateTime lastUtc;
                if (!DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out lastUtc))
                    return true;
                bool lastOk = !kv.ContainsKey("ok") || kv["ok"] == "1";
                double hours = (nowUtc - lastUtc).TotalHours;
                return lastOk ? (hours >= 24.0) : (hours >= 1.0);
            }
            catch { return true; }
        }

        public static void SaveLastCheck(string modsDir, UpdateCheckResult r, DateTime nowUtc)
        {
            try
            {
                Directory.CreateDirectory(UpdaterDir(modsDir));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("checked_utc=" + nowUtc.ToString("o", CultureInfo.InvariantCulture));
                sb.AppendLine("ok=" + (r != null && r.Ok ? "1" : "0"));
                if (r != null)
                {
                    if (!string.IsNullOrEmpty(r.RemoteFrameworkVersion)) sb.AppendLine("remote_version=" + r.RemoteFrameworkVersion);
                    if (!string.IsNullOrEmpty(r.ErrorCode)) sb.AppendLine("error_code=" + r.ErrorCode);
                    if (r.HasUpdate) sb.AppendLine("has_update=1");
                }
                File.WriteAllText(LastCheckPath(modsDir), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        public static bool TryReadCachedRemoteVersion(string modsDir, out string remoteVer, out bool hasUpdate)
        {
            remoteVer = "";
            hasUpdate = false;
            try
            {
                string p = LastCheckPath(modsDir);
                if (!File.Exists(p)) return false;
                Dictionary<string, string> kv = ConfigFile.Read(p);
                string ok;
                if (!kv.TryGetValue("ok", out ok) || ok != "1") return false;
                if (kv.TryGetValue("remote_version", out remoteVer)) remoteVer = remoteVer.Trim();
                string hu;
                hasUpdate = kv.TryGetValue("has_update", out hu) && hu == "1";
                if (hasUpdate && !string.IsNullOrEmpty(remoteVer))
                {
                    FrameworkEnv env = CompatChecker.ReadFrameworkEnv(modsDir, null);
                    SemVer lv, rv;
                    if (SemVer.TryParse(env.FrameworkVersion, out lv) && SemVer.TryParse(remoteVer, out rv))
                        hasUpdate = rv.CompareTo(lv) > 0;
                }
                return !string.IsNullOrEmpty(remoteVer);
            }
            catch { return false; }
        }

        public static bool IsSafeDownloadUrl(string url, string mirrorPrefix)
        {
            if (string.IsNullOrEmpty(url)) return false;
            string u = url.Trim();
            if (!u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
            if (u.IndexOf('\r') >= 0 || u.IndexOf('\n') >= 0 || u.IndexOf('"') >= 0) return false;

            if (!string.IsNullOrEmpty(mirrorPrefix))
            {
                string mp = mirrorPrefix.Trim();
                if (mp.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                    u.StartsWith(mp, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            string[] allowedPrefixes = new string[] {
                "https://github.com/windyziheng/WuXiaMods/",
                "https://api.github.com/repos/windyziheng/WuXiaMods/",
                "https://objects.githubusercontent.com/",
                "https://release-assets.githubusercontent.com/",
                "https://github-releases.githubusercontent.com/"
            };
            for (int i = 0; i < allowedPrefixes.Length; i++)
                if (u.StartsWith(allowedPrefixes[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string ApplyMirror(string rawUrl, string mirrorPrefix)
        {
            if (string.IsNullOrEmpty(rawUrl) || string.IsNullOrEmpty(mirrorPrefix)) return rawUrl ?? "";
            string u = rawUrl.Trim();
            string m = mirrorPrefix.Trim();
            if (!m.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return u;
            if (u.StartsWith(m, StringComparison.OrdinalIgnoreCase)) return u;
            if (!m.EndsWith("/", StringComparison.Ordinal) && !m.EndsWith("=", StringComparison.Ordinal))
                m += "/";
            return m + u;
        }

        public static string ClassifyError(string code, string detail)
        {
            string c = (code ?? "").Trim().ToUpperInvariant();
            string d = string.IsNullOrEmpty(detail) ? "" : ("（" + detail.Trim() + "）");
            if (c == "OFFLINE" || c == "DNS")
                return "无法连接 GitHub：当前可能处于离线环境、DNS 异常或需开启系统代理/镜像" + d;
            if (c == "TIMEOUT")
                return "连接 GitHub 超时：可稍后重试、切换网络或填写 GitHub 镜像加速前缀" + d;
            if (c == "RATE_LIMIT")
                return "GitHub API 访问次数暂时受限（403/429），可稍后再试或直接点击「打开 Release 页」下载" + d;
            if (c == "NO_RELEASE")
                return "远端仓库尚未发布任何正式 Release（404），请等待作者首次发版或使用源码构建" + d;
            if (c == "SHA256_MISMATCH")
                return "下载包 SHA-256 校验未通过，为防文件损坏或被篡改已自动中止并清理临时文件" + d;
            if (c == "BAD_PACKAGE")
                return "Release 压缩包结构不完整（缺少核心引导 Mod.dll / Shim.dll / mods.txt），已中止应用" + d;
            if (c == "CANCELLED")
                return "已取消更新，未对游戏目录做任何修改。";
            if (c == "UNSAFE_URL")
                return "下载地址未通过安全域名白名单校验，已拒绝下载" + d;
            return "更新操作失败" + d;
        }

        public static UpdateCheckResult ParseCheckOutput(string checkTxtPath, string manifestJsonPath,
            FrameworkEnv currentEnv, IList<ModCompatInput> localMods)
        {
            UpdateCheckResult r = new UpdateCheckResult();
            r.LocalFrameworkVersion = currentEnv != null ? currentEnv.FrameworkVersion : "1.0.0";
            r.CheckedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            r.HtmlUrl = DefaultReleasesPage;

            if (string.IsNullOrEmpty(checkTxtPath) || !File.Exists(checkTxtPath))
            {
                r.Ok = false;
                r.ErrorCode = "HTTP_ERR";
                r.ErrorMessage = ClassifyError("HTTP_ERR", "未生成检测结果文件");
                return r;
            }

            Dictionary<string, string> kv = ConfigFile.Read(checkTxtPath);
            string okStr;
            if (!kv.TryGetValue("ok", out okStr) || okStr != "1")
            {
                r.Ok = false;
                kv.TryGetValue("error_code", out r.ErrorCode);
                string rawErr;
                kv.TryGetValue("error_msg", out rawErr);
                r.ErrorMessage = ClassifyError(r.ErrorCode, rawErr);
                return r;
            }

            r.Ok = true;
            string v;
            if (kv.TryGetValue("tag", out v)) r.RemoteFrameworkVersion = NormalizeTagVersion(v);
            if (kv.TryGetValue("published_utc", out v)) r.PublishedUtc = v.Trim();
            if (kv.TryGetValue("html_url", out v) && v.Trim().Length > 0) r.HtmlUrl = v.Trim();
            if (kv.TryGetValue("zip_url", out v)) r.ZipUrl = v.Trim();
            if (kv.TryGetValue("sha_url", out v)) r.ShaUrl = v.Trim();
            if (kv.TryGetValue("expected_sha256", out v)) r.ExpectedSha256 = v.Trim().ToLowerInvariant();
            if (kv.TryGetValue("manifest_url", out v)) r.ManifestUrl = v.Trim();
            if (kv.TryGetValue("notes_b64", out v) && v.Trim().Length > 0)
            {
                try { r.ReleaseNotes = Encoding.UTF8.GetString(Convert.FromBase64String(v.Trim())); }
                catch { }
            }

            // 读取三方 GitHub 更新查询结果（可选）
            foreach (KeyValuePair<string, string> pair in kv)
            {
                if (!pair.Key.StartsWith("tp.", StringComparison.OrdinalIgnoreCase)) continue;
                string rest = pair.Key.Substring(3);
                // tp.<id>=remoteVer|htmlUrl|error
                string[] parts = (pair.Value ?? "").Split('|');
                if (parts.Length >= 1)
                {
                    ModCompatInput lm = FindLocalMod(localMods, rest);
                    ThirdPartyUpdateItem item = new ThirdPartyUpdateItem();
                    item.Id = rest;
                    item.Name = lm != null ? lm.Name : rest;
                    item.Repo = lm != null ? lm.UpdateRepo : "";
                    item.LocalVersion = lm != null ? lm.Version : "";
                    item.RemoteVersion = NormalizeTagVersion(parts[0]);
                    item.HtmlUrl = parts.Length > 1 ? parts[1].Trim() : "";
                    item.Error = parts.Length > 2 ? parts[2].Trim() : "";
                    SemVer lv, rv;
                    if (!string.IsNullOrEmpty(item.RemoteVersion) && SemVer.TryParse(item.RemoteVersion, out rv))
                    {
                        item.HasUpdate = !SemVer.TryParse(item.LocalVersion, out lv) || rv.CompareTo(lv) > 0;
                    }
                    r.ThirdPartyUpdates.Add(item);
                }
            }

            if (!string.IsNullOrEmpty(manifestJsonPath) && File.Exists(manifestJsonPath))
            {
                ApplyManifestJson(r, File.ReadAllText(manifestJsonPath, Encoding.UTF8), localMods);
            }

            SemVer curVer, remVer;
            if (SemVer.TryParse(r.LocalFrameworkVersion, out curVer) && SemVer.TryParse(r.RemoteFrameworkVersion, out remVer))
                r.HasUpdate = remVer.CompareTo(curVer) > 0;

            return r;
        }

        public static void ApplyManifestJson(UpdateCheckResult r, string json, IList<ModCompatInput> localMods)
        {
            if (r == null || string.IsNullOrEmpty(json)) return;
            object parsed = MiniJson.Deserialize(json);
            Dictionary<string, object> obj = parsed as Dictionary<string, object>;
            if (obj == null) return;

            string fw = JsonStr(obj, "framework_version");
            if (!string.IsNullOrEmpty(fw)) r.RemoteFrameworkVersion = NormalizeTagVersion(fw);
            int api = JsonInt(obj, "api_version", r.TargetApiVersion);
            if (api > 0) r.TargetApiVersion = api;
            int minApi = JsonInt(obj, "min_supported_api", r.TargetMinSupportedApi);
            if (minApi > 0) r.TargetMinSupportedApi = minApi;
            string gv = JsonStr(obj, "game_version");
            if (!string.IsNullOrEmpty(gv)) r.TargetGameVersion = gv;
            string sha = JsonStr(obj, "release_sha256");
            if (!string.IsNullOrEmpty(sha) && string.IsNullOrEmpty(r.ExpectedSha256)) r.ExpectedSha256 = sha.ToLowerInvariant();
            string bNotes = JsonStr(obj, "breaking_notes");
            if (!string.IsNullOrEmpty(bNotes)) r.BreakingNotes = bNotes;

            object bArrObj;
            if (obj.TryGetValue("breaking_mods", out bArrObj))
            {
                List<object> bArr = bArrObj as List<object>;
                if (bArr != null)
                {
                    for (int i = 0; i < bArr.Count; i++)
                    {
                        string bid = bArr[i] as string;
                        if (!string.IsNullOrEmpty(bid)) r.BreakingModIds.Add(bid);
                    }
                }
            }

            object modsObj;
            if (obj.TryGetValue("mods", out modsObj))
            {
                List<object> list = modsObj as List<object>;
                if (list != null)
                {
                    r.ModDiffs.Clear();
                    for (int i = 0; i < list.Count; i++)
                    {
                        Dictionary<string, object> mo = list[i] as Dictionary<string, object>;
                        if (mo == null) continue;
                        ModVersionDiff d = new ModVersionDiff();
                        d.Id = JsonStr(mo, "id");
                        d.Name = JsonStr(mo, "name");
                        if (string.IsNullOrEmpty(d.Name)) d.Name = d.Id;
                        d.Author = JsonStr(mo, "author");
                        d.Contributors = JsonStr(mo, "contributors");
                        d.Origin = JsonStr(mo, "source_origin");
                        if (string.IsNullOrEmpty(d.Origin)) d.Origin = "builtin";
                        d.RemoteVersion = NormalizeTagVersion(JsonStr(mo, "version"));

                        ModCompatInput lm = FindLocalMod(localMods, d.Id);
                        if (lm == null)
                        {
                            d.LocalVersion = "";
                            d.DiffKind = "new";
                        }
                        else
                        {
                            d.LocalVersion = lm.Version ?? "";
                            SemVer lv, rv;
                            if (SemVer.TryParse(d.LocalVersion, out lv) && SemVer.TryParse(d.RemoteVersion, out rv))
                                d.DiffKind = rv.CompareTo(lv) > 0 ? "upgraded" : "same";
                            else
                                d.DiffKind = !string.Equals(d.LocalVersion, d.RemoteVersion, StringComparison.OrdinalIgnoreCase) ? "upgraded" : "same";
                        }
                        r.ModDiffs.Add(d);
                    }
                }
            }
        }

        public static string NormalizeTagVersion(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "";
            string s = tag.Trim();
            if (s.Length > 0 && (s[0] == 'v' || s[0] == 'V')) s = s.Substring(1).Trim();
            return s;
        }

        static ModCompatInput FindLocalMod(IList<ModCompatInput> localMods, string id)
        {
            if (localMods == null || string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < localMods.Count; i++)
                if (localMods[i] != null && string.Equals(localMods[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return localMods[i];
            return null;
        }

        static string JsonStr(Dictionary<string, object> obj, string key)
        {
            object v;
            if (obj == null || !obj.TryGetValue(key, out v) || v == null) return "";
            return v as string ?? v.ToString();
        }

        static int JsonInt(Dictionary<string, object> obj, string key, int fallback)
        {
            object v;
            if (obj == null || !obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is long) return (int)(long)v;
            if (v is int) return (int)v;
            if (v is double) return (int)(double)v;
            int n;
            return int.TryParse(v.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : fallback;
        }

        // 零依赖纯 .NET 3.5 JSON 解析器
        static class MiniJson
        {
            public static object Deserialize(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                int idx = 0;
                return ParseValue(json, ref idx);
            }

            static void SkipWs(string s, ref int idx)
            {
                while (idx < s.Length)
                {
                    char c = s[idx];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') idx++;
                    else break;
                }
            }

            static object ParseValue(string s, ref int idx)
            {
                SkipWs(s, ref idx);
                if (idx >= s.Length) return null;
                char c = s[idx];
                if (c == '{') return ParseObject(s, ref idx);
                if (c == '[') return ParseArray(s, ref idx);
                if (c == '"') return ParseString(s, ref idx);
                if (c == 't' && s.Length - idx >= 4 && s.Substring(idx, 4) == "true") { idx += 4; return true; }
                if (c == 'f' && s.Length - idx >= 5 && s.Substring(idx, 5) == "false") { idx += 5; return false; }
                if (c == 'n' && s.Length - idx >= 4 && s.Substring(idx, 4) == "null") { idx += 4; return null; }
                return ParseNumber(s, ref idx);
            }

            static Dictionary<string, object> ParseObject(string s, ref int idx)
            {
                Dictionary<string, object> map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                idx++; // skip '{'
                while (idx < s.Length)
                {
                    SkipWs(s, ref idx);
                    if (idx < s.Length && s[idx] == '}') { idx++; return map; }
                    string key = ParseString(s, ref idx);
                    if (key == null) break;
                    SkipWs(s, ref idx);
                    if (idx < s.Length && s[idx] == ':') idx++;
                    object val = ParseValue(s, ref idx);
                    map[key] = val;
                    SkipWs(s, ref idx);
                    if (idx < s.Length && s[idx] == ',') { idx++; continue; }
                    if (idx < s.Length && s[idx] == '}') { idx++; return map; }
                    break;
                }
                return map;
            }

            static List<object> ParseArray(string s, ref int idx)
            {
                List<object> list = new List<object>();
                idx++; // skip '['
                while (idx < s.Length)
                {
                    SkipWs(s, ref idx);
                    if (idx < s.Length && s[idx] == ']') { idx++; return list; }
                    list.Add(ParseValue(s, ref idx));
                    SkipWs(s, ref idx);
                    if (idx < s.Length && s[idx] == ',') { idx++; continue; }
                    if (idx < s.Length && s[idx] == ']') { idx++; return list; }
                    break;
                }
                return list;
            }

            static string ParseString(string s, ref int idx)
            {
                SkipWs(s, ref idx);
                if (idx >= s.Length || s[idx] != '"') return null;
                idx++;
                StringBuilder sb = new StringBuilder();
                while (idx < s.Length)
                {
                    char c = s[idx++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && idx < s.Length)
                    {
                        char esc = s[idx++];
                        if (esc == '"' || esc == '\\' || esc == '/') sb.Append(esc);
                        else if (esc == 'b') sb.Append('\b');
                        else if (esc == 'f') sb.Append('\f');
                        else if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'u' && idx + 4 <= s.Length)
                        {
                            ushort code;
                            if (ushort.TryParse(s.Substring(idx, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                sb.Append((char)code);
                            idx += 4;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            static object ParseNumber(string s, ref int idx)
            {
                int start = idx;
                while (idx < s.Length)
                {
                    char c = s[idx];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') idx++;
                    else break;
                }
                string tok = s.Substring(start, idx - start);
                long lv;
                if (long.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
                double dv;
                if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
                return 0L;
            }
        }
    }
}
