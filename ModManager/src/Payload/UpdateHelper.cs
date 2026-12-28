// UpdateHelper.cs - 异步隐藏 PowerShell 5.1 TLS 1.2 GitHub 更新探测、下载校验与锁安全落盘器（.NET 3.5 / C# 3.0）。
//
// 遵循零主线程卡顿契约：Unity 4.6 Mono 缺少 TLS 1.2 与根证书库，因此全部网络与 Zip 解压均在
// 隐藏 powershell.exe (WindowStyle=Hidden, CreateNoWindow=true) 子进程中完成，主帧仅轮询状态文件。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using WuxiaMod;

namespace ModManager
{
    public static class UpdateHelper
    {
        static Process checkProc;
        static string checkOutFile, checkManifestFile, checkScriptFile;
        static bool checkPending;
        static bool checkSilent;
        static string checkRepo = UpdateCore.DefaultRepo;

        static Process applyProc;
        static string applyProgressFile, applyResultFile, applyScriptFile;
        static string applyStageDir, applyDownloadDir;
        static bool applyPending;
        static string applyModsDir = "";
        static string applyTargetVer = "";

        public static bool CheckPending { get { return checkPending; } }
        public static bool ApplyPending { get { return applyPending; } }

        static string UpdaterRoot(string modsDir)
        {
            string d = UpdateCore.UpdaterDir(modsDir);
            Directory.CreateDirectory(d);
            return d;
        }

        static string EscPs(string s)
        {
            return (s ?? "").Replace("'", "''");
        }

        public static bool BeginCheck(string modsDir, string repo, string mirror, IList<ModCompatInput> thirdPartyWithRepo, bool silent, out string error)
        {
            error = null;
            if (checkPending) { error = "正在检查更新，请稍候…"; return false; }
            if (applyPending) { error = "正在下载安装更新，请稍候…"; return false; }
            try
            {
                string work = UpdaterRoot(modsDir);
                string stamp = DateTime.UtcNow.Ticks.ToString();
                checkRepo = string.IsNullOrEmpty(repo) ? UpdateCore.DefaultRepo : repo.Trim();
                checkSilent = silent;
                checkScriptFile = Path.Combine(work, "check-" + stamp + ".ps1");
                checkOutFile = Path.Combine(work, "check-out-" + stamp + ".txt");
                checkManifestFile = Path.Combine(work, "check-manifest-" + stamp + ".json");

                StringBuilder tpArr = new StringBuilder();
                if (thirdPartyWithRepo != null)
                {
                    int cap = 0;
                    for (int i = 0; i < thirdPartyWithRepo.Count && cap < 5; i++)
                    {
                        ModCompatInput m = thirdPartyWithRepo[i];
                        if (m == null || !CompatChecker.IsValidRepoSlug(m.UpdateRepo)) continue;
                        if (tpArr.Length > 0) tpArr.Append(',');
                        tpArr.Append("'" + EscPs(m.Id + "|" + m.UpdateRepo.Trim()) + "'");
                        cap++;
                    }
                }

                string ps = BuildCheckScript(checkRepo, mirror ?? "", checkOutFile, checkManifestFile, tpArr.ToString());
                File.WriteAllText(checkScriptFile, ps, new UTF8Encoding(true));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + checkScriptFile + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                checkProc = Process.Start(psi);
                checkPending = checkProc != null;
                if (!checkPending) { error = "无法启动后台更新检测进程"; CleanupCheckFiles(); return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                CleanupCheckFiles();
                return false;
            }
        }

        public static UpdateCheckResult PollCheck(string modsDir, FrameworkEnv currentEnv, IList<ModCompatInput> localMods, out bool isSilentResult)
        {
            isSilentResult = checkSilent;
            if (!checkPending) return null;
            try
            {
                if (checkProc != null && !checkProc.HasExited) return null;
            }
            catch { }

            checkPending = false;
            UpdateCheckResult res = null;
            try
            {
                res = UpdateCore.ParseCheckOutput(checkOutFile, checkManifestFile, currentEnv, localMods);
                res.Repo = checkRepo;
                UpdateCore.SaveLastCheck(modsDir, res, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                res = new UpdateCheckResult();
                res.Ok = false;
                res.LocalFrameworkVersion = currentEnv != null ? currentEnv.FrameworkVersion : "1.0.0";
                res.ErrorCode = "HTTP_ERR";
                res.ErrorMessage = UpdateCore.ClassifyError("HTTP_ERR", ex.Message);
            }
            finally
            {
                CleanupCheckFiles();
            }
            return res;
        }

        public static void CancelCheck()
        {
            try { if (checkProc != null && !checkProc.HasExited) checkProc.Kill(); } catch { }
            checkPending = false;
            CleanupCheckFiles();
        }

        static void CleanupCheckFiles()
        {
            try { if (checkProc != null) checkProc.Dispose(); } catch { }
            checkProc = null;
            TryDelFile(checkScriptFile);
            TryDelFile(checkOutFile);
            TryDelFile(checkManifestFile);
            checkScriptFile = checkOutFile = checkManifestFile = null;
        }

        public static bool BeginApply(string gameRoot, string modsDir, UpdateCheckResult target, string mirror, string localZipOverride, out string error)
        {
            error = null;
            if (applyPending) { error = "正在执行更新，请勿重复操作"; return false; }
            if (string.IsNullOrEmpty(gameRoot) || !Directory.Exists(gameRoot)) { error = "游戏根目录无效"; return false; }
            if (string.IsNullOrEmpty(localZipOverride))
            {
                if (target == null || string.IsNullOrEmpty(target.ZipUrl))
                {
                    error = "当前 Release 未提供可下载安装包，请点击「打开 Release 页」手动下载。";
                    return false;
                }
                if (!UpdateCore.IsSafeDownloadUrl(target.ZipUrl, mirror))
                {
                    error = UpdateCore.ClassifyError("UNSAFE_URL", target.ZipUrl);
                    return false;
                }
            }
            else if (!File.Exists(localZipOverride))
            {
                error = "本地测试包不存在：" + localZipOverride;
                return false;
            }

            try
            {
                string work = UpdaterRoot(modsDir);
                string stamp = DateTime.UtcNow.Ticks.ToString();
                applyModsDir = modsDir;
                applyTargetVer = target != null ? target.RemoteFrameworkVersion : "";
                applyScriptFile = Path.Combine(work, "apply-" + stamp + ".ps1");
                applyProgressFile = Path.Combine(work, "progress-" + stamp + ".txt");
                applyResultFile = Path.Combine(work, "apply-result-" + stamp + ".txt");
                applyDownloadDir = Path.Combine(work, "download-" + stamp);
                applyStageDir = Path.Combine(work, "staging-" + stamp);

                string ps = BuildApplyScript(
                    gameRoot, modsDir,
                    target != null ? (target.ZipUrl ?? "") : "",
                    target != null ? (target.ShaUrl ?? "") : "",
                    target != null ? (target.ExpectedSha256 ?? "") : "",
                    mirror ?? "",
                    applyTargetVer,
                    target != null ? (target.LocalFrameworkVersion ?? "1.0.0") : "1.0.0",
                    localZipOverride ?? "",
                    applyDownloadDir, applyStageDir, applyProgressFile, applyResultFile);
                File.WriteAllText(applyScriptFile, ps, new UTF8Encoding(true));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + applyScriptFile + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                applyProc = Process.Start(psi);
                applyPending = applyProc != null;
                if (!applyPending) { error = "无法启动后台下载安装进程"; CleanupApplyTemp(false); return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                CleanupApplyTemp(false);
                return false;
            }
        }

        public static bool PollApplyProgress(out UpdateApplyStatus st)
        {
            st = new UpdateApplyStatus();
            if (!applyPending) return false;
            ReadProgressSnapshot(applyProgressFile, st);
            st.Stage = "running";
            try
            {
                if (applyProc != null && !applyProc.HasExited) return true;
            }
            catch { }

            applyPending = false;
            st = ReadApplyResult(applyResultFile);
            if (st.Stage == "done" && st.NeedsRestart)
                UpdateCore.MarkPendingRestart(applyModsDir, !string.IsNullOrEmpty(st.AppliedVersion) ? st.AppliedVersion : applyTargetVer);
            CleanupApplyTemp(true);
            return false;
        }

        public static UpdateApplyStatus CancelApply()
        {
            try { if (applyProc != null && !applyProc.HasExited) applyProc.Kill(); } catch { }
            applyPending = false;
            CleanupApplyTemp(true);
            UpdateApplyStatus st = new UpdateApplyStatus();
            st.Stage = "cancelled";
            st.Message = UpdateCore.ClassifyError("CANCELLED", "");
            st.ErrorCode = "CANCELLED";
            return st;
        }

        static void ReadProgressSnapshot(string path, UpdateApplyStatus st)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                Dictionary<string, string> kv = ConfigFile.Read(path);
                string v;
                int pct;
                if (kv.TryGetValue("percent", out v) && int.TryParse(v, out pct)) st.Percent = Math.Max(0, Math.Min(100, pct));
                if (kv.TryGetValue("message", out v)) st.Message = v;
            }
            catch { }
        }

        static UpdateApplyStatus ReadApplyResult(string path)
        {
            UpdateApplyStatus st = new UpdateApplyStatus();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                st.Stage = "failed";
                st.ErrorCode = "HTTP_ERR";
                st.Message = UpdateCore.ClassifyError("HTTP_ERR", "后台安装进程提前退出");
                return st;
            }
            try
            {
                Dictionary<string, string> kv = ConfigFile.Read(path);
                string ok;
                if (kv.TryGetValue("ok", out ok) && ok == "1")
                {
                    st.Stage = "done";
                    st.Percent = 100;
                    string v;
                    if (kv.TryGetValue("message", out v)) st.Message = v;
                    if (kv.TryGetValue("applied_version", out v)) st.AppliedVersion = v;
                    if (kv.TryGetValue("backup_dir", out v)) st.BackupDir = v;
                    int n;
                    if (kv.TryGetValue("renamed_old", out v) && int.TryParse(v, out n)) st.LockedRenamedCount = n;
                    if (kv.TryGetValue("pending_next", out v) && int.TryParse(v, out n)) st.PendingNextCount = n;
                    st.NeedsRestart = st.LockedRenamedCount > 0 || st.PendingNextCount > 0 ||
                                      (kv.TryGetValue("needs_restart", out v) && v == "1");
                    return st;
                }
                st.Stage = "failed";
                kv.TryGetValue("error_code", out st.ErrorCode);
                string msg = "";
                kv.TryGetValue("error_msg", out msg);
                st.Message = UpdateCore.ClassifyError(st.ErrorCode, msg);
            }
            catch (Exception ex)
            {
                st.Stage = "failed";
                st.ErrorCode = "HTTP_ERR";
                st.Message = UpdateCore.ClassifyError("HTTP_ERR", ex.Message);
            }
            return st;
        }

        static void CleanupApplyTemp(bool deleteScripts)
        {
            try { if (applyProc != null) applyProc.Dispose(); } catch { }
            applyProc = null;
            TryDelDir(applyDownloadDir);
            TryDelDir(applyStageDir);
            TryDelFile(applyProgressFile);
            TryDelFile(applyResultFile);
            if (deleteScripts) TryDelFile(applyScriptFile);
            applyDownloadDir = applyStageDir = applyProgressFile = applyResultFile = applyScriptFile = null;
        }

        static void TryDelFile(string p)
        {
            try { if (!string.IsNullOrEmpty(p) && File.Exists(p)) File.Delete(p); } catch { }
        }

        static void TryDelDir(string d)
        {
            try { if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) Directory.Delete(d, true); } catch { }
        }

        // ---------------------------------------------------------------- PowerShell 5.1 后台脚本生成

        static string BuildCheckScript(string repo, string mirror, string outFile, string manifestFile, string tpArrayLiteral)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12");
            sb.AppendLine("$utf8 = New-Object System.Text.UTF8Encoding($false)");
            sb.AppendLine("$repo = '" + EscPs(repo) + "'");
            sb.AppendLine("$mirror = '" + EscPs(mirror) + "'");
            sb.AppendLine("$outPath = '" + EscPs(outFile) + "'");
            sb.AppendLine("$manPath = '" + EscPs(manifestFile) + "'");
            sb.AppendLine("$tpList = @(" + tpArrayLiteral + ")");
            sb.AppendLine(@"
function Resolve-Mirrored([string]$u, [string]$m) {
  if ([string]::IsNullOrWhiteSpace($m) -or $m -notmatch '^https://') { return $u }
  if ($u.StartsWith($m, [StringComparison]::OrdinalIgnoreCase)) { return $u }
  if (-not $m.EndsWith('/') -and -not $m.EndsWith('=')) { $m += '/' }
  return $m + $u
}
function Invoke-WebText([string]$url, [int]$timeoutMs) {
  $req = [System.Net.HttpWebRequest]::Create($url)
  $req.Method = 'GET'
  $req.Timeout = $timeoutMs
  $req.ReadWriteTimeout = $timeoutMs
  $req.UserAgent = 'WuXiaMods-Updater/1.0'
  $req.Accept = 'application/vnd.github+json'
  $req.Proxy = [System.Net.WebRequest]::GetSystemWebProxy()
  if ($req.Proxy) { $req.Proxy.Credentials = [System.Net.CredentialCache]::DefaultCredentials }
  $resp = $req.GetResponse()
  try {
    $sr = New-Object System.IO.StreamReader($resp.GetResponseStream(), [System.Text.Encoding]::UTF8)
    try { return $sr.ReadToEnd() } finally { $sr.Dispose() }
  } finally { $resp.Close() }
}
function Resolve-WebErrorCode($ex) {
  $cur = $ex
  while ($cur) {
    if ($cur -is [System.Net.WebException]) {
      if ($cur.Response -is [System.Net.HttpWebResponse]) {
        $sc = [int]$cur.Response.StatusCode
        if ($sc -eq 404) { return 'NO_RELEASE' }
        if ($sc -eq 403 -or $sc -eq 429) { return 'RATE_LIMIT' }
      }
      if ($cur.Status -eq [System.Net.WebExceptionStatus]::Timeout) { return 'TIMEOUT' }
      if ($cur.Status -eq [System.Net.WebExceptionStatus]::NameResolutionFailure -or $cur.Status -eq [System.Net.WebExceptionStatus]::ConnectFailure) { return 'OFFLINE' }
    }
    $cur = $cur.InnerException
  }
  return 'HTTP_ERR'
}
function Fetch-WithMirrorFallback([string]$rawUrl, [int]$timeoutMs) {
  $u = Resolve-Mirrored $rawUrl $mirror
  if ($u -ne $rawUrl) {
    try { return Invoke-WebText $u $timeoutMs } catch { }
  }
  return Invoke-WebText $rawUrl $timeoutMs
}
function Write-KV($dict) {
  $lines = New-Object System.Collections.Generic.List[string]
  foreach ($k in $dict.Keys) { $lines.Add(($k + '=' + $dict[$k])) }
  [System.IO.File]::WriteAllLines($outPath, $lines.ToArray(), $utf8)
}
$kv = [ordered]@{}
try {
  $apiUrl = 'https://api.github.com/repos/' + $repo + '/releases/latest'
  $jsonText = $null
  $rateFallbackTag = ''
  try {
    $jsonText = Invoke-WebText $apiUrl 10000
  } catch {
    $code = Resolve-WebErrorCode $_.Exception
    if ($code -eq 'RATE_LIMIT') {
      try {
        $req = [System.Net.HttpWebRequest]::Create('https://github.com/' + $repo + '/releases/latest')
        $req.Timeout = 10000
        $req.UserAgent = 'WuXiaMods-Updater/1.0'
        $req.Proxy = [System.Net.WebRequest]::GetSystemWebProxy()
        if ($req.Proxy) { $req.Proxy.Credentials = [System.Net.CredentialCache]::DefaultCredentials }
        $rp = $req.GetResponse()
        $finalUrl = $rp.ResponseUri.AbsoluteUri
        $rp.Close()
        if ($finalUrl -match '/releases/tag/([^/?#]+)$') { $rateFallbackTag = $Matches[1] }
      } catch { }
    }
    if (-not $rateFallbackTag) { throw }
  }

  $tag = ''; $htmlUrl = 'https://github.com/' + $repo + '/releases'; $pub = ''; $zipUrl = ''; $shaUrl = ''; $manUrl = ''; $notes = ''
  if ($jsonText) {
    $rel = $jsonText | ConvertFrom-Json
    $tag = [string]$rel.tag_name
    if ($rel.html_url) { $htmlUrl = [string]$rel.html_url }
    if ($rel.published_at) { $pub = [string]$rel.published_at }
    if ($rel.body) { $notes = [string]$rel.body }
    foreach ($a in $rel.assets) {
      $an = [string]$a.name
      $au = [string]$a.browser_download_url
      if ($an -match '\.zip$' -and -not $zipUrl) { $zipUrl = $au }
      elseif ($an -match '\.zip\.sha256$' -and -not $shaUrl) { $shaUrl = $au }
      elseif ($an -eq 'WuXiaMods-manifest.json' -and -not $manUrl) { $manUrl = $au }
    }
  } else {
    $tag = $rateFallbackTag
    $vClean = $tag.TrimStart('v','V')
    $htmlUrl = 'https://github.com/' + $repo + '/releases/tag/' + $tag
    $dlBase = 'https://github.com/' + $repo + '/releases/download/' + $tag + '/'
    $zipUrl = $dlBase + 'WuXiaMods-v' + $vClean + '-Release.zip'
    $shaUrl = $zipUrl + '.sha256'
    $manUrl = $dlBase + 'WuXiaMods-manifest.json'
  }

  if ($manUrl) {
    try {
      $manText = Fetch-WithMirrorFallback $manUrl 10000
      [System.IO.File]::WriteAllText($manPath, $manText, $utf8)
    } catch { }
  }

  $expSha = ''
  if ($shaUrl) {
    try {
      $shaText = Fetch-WithMirrorFallback $shaUrl 8000
      if ($shaText -match '([0-9a-fA-F]{64})') { $expSha = $Matches[1].ToLowerInvariant() }
    } catch { }
  }

  $kv['ok'] = '1'
  $kv['tag'] = $tag
  $kv['published_utc'] = $pub
  $kv['html_url'] = $htmlUrl
  $kv['zip_url'] = $zipUrl
  $kv['sha_url'] = $shaUrl
  $kv['expected_sha256'] = $expSha
  $kv['manifest_url'] = $manUrl
  if ($notes) {
    if ($notes.Length -gt 2000) { $notes = $notes.Substring(0, 2000) + '...' }
    $kv['notes_b64'] = [System.Convert]::ToBase64String($utf8.GetBytes($notes))
  }

  foreach ($tp in $tpList) {
    $ps = $tp.Split('|')
    if ($ps.Count -ne 2) { continue }
    $tpId = $ps[0]; $tpRepo = $ps[1]
    try {
      $tJson = Invoke-WebText ('https://api.github.com/repos/' + $tpRepo + '/releases/latest') 6000 | ConvertFrom-Json
      $kv['tp.' + $tpId] = ([string]$tJson.tag_name) + '|' + ([string]$tJson.html_url) + '|'
    } catch {
      $ec = Resolve-WebErrorCode $_.Exception
      $kv['tp.' + $tpId] = '||检查失败(' + $ec + ')'
    }
  }
} catch {
  $kv['ok'] = '0'
  $kv['error_code'] = Resolve-WebErrorCode $_.Exception
  $kv['error_msg'] = ($_.Exception.Message -replace '[\r\n]+', ' ')
}
Write-KV $kv
");
            return sb.ToString();
        }

        static string BuildApplyScript(string gameRoot, string modsDir, string zipUrl, string shaUrl, string expectedSha256,
            string mirror, string targetVer, string localVer, string localZipOverride,
            string downloadDir, string stageDir, string progressFile, string resultFile)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12");
            sb.AppendLine("Add-Type -AssemblyName System.IO.Compression.FileSystem");
            sb.AppendLine("$utf8 = New-Object System.Text.UTF8Encoding($false)");
            sb.AppendLine("$gameRoot = '" + EscPs(gameRoot) + "'");
            sb.AppendLine("$modsDir = '" + EscPs(modsDir) + "'");
            sb.AppendLine("$zipUrl = '" + EscPs(zipUrl) + "'");
            sb.AppendLine("$shaUrl = '" + EscPs(shaUrl) + "'");
            sb.AppendLine("$expSha = '" + EscPs(expectedSha256) + "'.ToLowerInvariant()");
            sb.AppendLine("$mirror = '" + EscPs(mirror) + "'");
            sb.AppendLine("$targetVer = '" + EscPs(targetVer) + "'");
            sb.AppendLine("$localVer = '" + EscPs(localVer) + "'");
            sb.AppendLine("$localZip = '" + EscPs(localZipOverride) + "'");
            sb.AppendLine("$dlDir = '" + EscPs(downloadDir) + "'");
            sb.AppendLine("$stageDir = '" + EscPs(stageDir) + "'");
            sb.AppendLine("$progPath = '" + EscPs(progressFile) + "'");
            sb.AppendLine("$resPath = '" + EscPs(resultFile) + "'");
            sb.AppendLine(@"
function Write-Prog([int]$pct, [string]$msg) {
  try {
    $txt = ""percent=$pct`r`nmessage=$($msg -replace '[\r\n]+',' ')`r`n""
    [System.IO.File]::WriteAllText($progPath, $txt, $utf8)
  } catch { }
}
function Resolve-Mirrored([string]$u, [string]$m) {
  if ([string]::IsNullOrWhiteSpace($m) -or $m -notmatch '^https://') { return $u }
  if ($u.StartsWith($m, [StringComparison]::OrdinalIgnoreCase)) { return $u }
  if (-not $m.EndsWith('/') -and -not $m.EndsWith('=')) { $m += '/' }
  return $m + $u
}
function Resolve-WebErrorCode($ex) {
  $cur = $ex
  while ($cur) {
    if ($cur -is [System.Net.WebException]) {
      if ($cur.Response -is [System.Net.HttpWebResponse]) {
        $sc = [int]$cur.Response.StatusCode
        if ($sc -eq 404) { return 'NO_RELEASE' }
        if ($sc -eq 403 -or $sc -eq 429) { return 'RATE_LIMIT' }
      }
      if ($cur.Status -eq [System.Net.WebExceptionStatus]::Timeout) { return 'TIMEOUT' }
      if ($cur.Status -eq [System.Net.WebExceptionStatus]::NameResolutionFailure -or $cur.Status -eq [System.Net.WebExceptionStatus]::ConnectFailure) { return 'OFFLINE' }
    }
    $cur = $cur.InnerException
  }
  return 'HTTP_ERR'
}
function Download-WithProgress([string]$url, [string]$dstFile) {
  $req = [System.Net.HttpWebRequest]::Create($url)
  $req.Method = 'GET'
  $req.Timeout = 15000
  $req.ReadWriteTimeout = 20000
  $req.UserAgent = 'WuXiaMods-Updater/1.0'
  $req.Proxy = [System.Net.WebRequest]::GetSystemWebProxy()
  if ($req.Proxy) { $req.Proxy.Credentials = [System.Net.CredentialCache]::DefaultCredentials }
  $resp = $req.GetResponse()
  try {
    $total = [long]$resp.ContentLength
    $inStream = $resp.GetResponseStream()
    $outStream = New-Object System.IO.FileStream($dstFile, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $lastReportMs = -500
    try {
      $buf = New-Object byte[] 32768
      [long]$done = 0
      while ($true) {
        if ($sw.Elapsed.TotalSeconds -gt 180) { throw (New-Object System.TimeoutException('下载超过 180 秒总超时')) }
        $read = $inStream.Read($buf, 0, $buf.Length)
        if ($read -le 0) { break }
        $outStream.Write($buf, 0, $read)
        $done += $read
        if (($sw.ElapsedMilliseconds - $lastReportMs) -ge 250) {
          $lastReportMs = $sw.ElapsedMilliseconds
          $dlMb = [Math]::Round($done / 1048576.0, 2)
          if ($total -gt 0) {
            $pct = [int][Math]::Min(75, [Math]::Max(5, [Math]::Round(5.0 + 70.0 * ($done / [double]$total))))
            $totMb = [Math]::Round($total / 1048576.0, 2)
            Write-Prog $pct ""正在下载更新包 ($dlMb / $totMb MB)…""
          } else {
            Write-Prog 30 ""正在下载更新包 ($dlMb MB)…""
          }
        }
      }
    } finally {
      $outStream.Dispose()
      $inStream.Dispose()
    }
  } finally { $resp.Close() }
}
$script:renamedOld = 0
$script:pendingNext = 0
function Install-LockedSafe([string]$src, [string]$dst) {
  New-Item -ItemType Directory -Force (Split-Path -Parent $dst) | Out-Null
  try {
    Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
  } catch {
    $aside = ""$dst.old""
    if (Test-Path -LiteralPath $aside) { Remove-Item -LiteralPath $aside -Force -ErrorAction SilentlyContinue }
    try {
      if (Test-Path -LiteralPath $dst -PathType Leaf) {
        Rename-Item -LiteralPath $dst -NewName (Split-Path $aside -Leaf) -ErrorAction Stop
      }
      Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
      $script:renamedOld++
    } catch {
      Copy-Item -LiteralPath $src -Destination ""$dst.next"" -Force -ErrorAction Stop
      $script:pendingNext++
    }
  }
}

$out = [ordered]@{}
try {
  New-Item -ItemType Directory -Force $dlDir, $stageDir | Out-Null
  $zipFile = Join-Path $dlDir 'release.zip'
  if ($localZip) {
    Write-Prog 30 '正在载入本地更新包…'
    Copy-Item -LiteralPath $localZip -Destination $zipFile -Force
  } else {
    Write-Prog 5 '正在连接 GitHub 下载更新包…'
    $dlUrl = Resolve-Mirrored $zipUrl $mirror
    try {
      Download-WithProgress $dlUrl $zipFile
    } catch {
      if ($dlUrl -ne $zipUrl) {
        Write-Prog 8 '镜像节点连接失败，自动回退 GitHub 直连…'
        Download-WithProgress $zipUrl $zipFile
      } else { throw }
    }
  }

  Write-Prog 78 '正在校验 SHA-256 完整性…'
  $actualSha = (Get-FileHash -LiteralPath $zipFile -Algorithm SHA256).Hash.ToLowerInvariant()
  if (-not $expSha -and $shaUrl -and -not $localZip) {
    try {
      $shaDl = Resolve-Mirrored $shaUrl $mirror
      $wc = New-Object System.Net.WebClient
      $wc.Encoding = [System.Text.Encoding]::UTF8
      $wc.Proxy = [System.Net.WebRequest]::GetSystemWebProxy()
      if ($wc.Proxy) { $wc.Proxy.Credentials = [System.Net.CredentialCache]::DefaultCredentials }
      $sTxt = $wc.DownloadString($shaDl)
      if ($sTxt -match '([0-9a-fA-F]{64})') { $expSha = $Matches[1].ToLowerInvariant() }
    } catch { }
  }
  if ($expSha -and $actualSha -ne $expSha) {
    $out['ok'] = '0'
    $out['error_code'] = 'SHA256_MISMATCH'
    $out['error_msg'] = ""expected=$expSha actual=$actualSha""
    throw 'SHA256 mismatch'
  }

  Write-Prog 84 '正在解压并验证包结构…'
  [System.IO.Compression.ZipFile]::ExtractToDirectory($zipFile, $stageDir)
  $pkgModDll  = Join-Path $stageDir 'payload\Mod.dll'
  $pkgShimDll = Join-Path $stageDir 'payload\Shim.dll'
  $pkgMods    = Join-Path $stageDir 'payload\Mods'
  $pkgMan     = Join-Path $pkgMods 'mods.txt'
  if (-not (Test-Path -LiteralPath $pkgModDll) -or -not (Test-Path -LiteralPath $pkgShimDll) -or -not (Test-Path -LiteralPath $pkgMan)) {
    $out['ok'] = '0'
    $out['error_code'] = 'BAD_PACKAGE'
    $out['error_msg'] = '缺少 payload\Mod.dll / Shim.dll / mods.txt'
    throw 'Bad release layout'
  }

  $hookPath = Join-Path $gameRoot 'ModHook.dll'
  $origBak  = Join-Path $modsDir 'Common\backup\Mod.dll.original'
  if (-not (Test-Path -LiteralPath $hookPath -PathType Leaf) -and -not (Test-Path -LiteralPath $origBak -PathType Leaf)) {
    $out['ok'] = '0'
    $out['error_code'] = 'BAD_PACKAGE'
    $out['error_msg'] = '未检测到原版 ModHook.dll 备份，为保安全中止覆盖'
    throw 'Original hook missing'
  }

  Write-Prog 90 '正在备份配置清单并增量更新文件…'
  $bakDir = Join-Path $modsDir ('.updater\backup\' + ($localVer -replace '[^A-Za-z0-9_.-]','_') + '-' + [DateTime]::UtcNow.ToString('yyyyMMddHHmmss'))
  New-Item -ItemType Directory -Force $bakDir | Out-Null
  foreach ($bf in @('mods.txt', 'framework.txt', 'release-manifest.json')) {
    $bp = Join-Path $modsDir $bf
    if (Test-Path -LiteralPath $bp -PathType Leaf) { Copy-Item -LiteralPath $bp -Destination (Join-Path $bakDir $bf) -Force }
  }

  Install-LockedSafe $pkgModDll  (Join-Path $gameRoot 'Mod.dll')
  Install-LockedSafe $pkgShimDll (Join-Path $gameRoot 'Shim.dll')

  foreach ($mf in @('framework.txt', 'release-manifest.json')) {
    $mp = Join-Path $pkgMods $mf
    if (Test-Path -LiteralPath $mp -PathType Leaf) { Copy-Item -LiteralPath $mp -Destination (Join-Path $modsDir $mf) -Force }
  }

  # 仅覆盖更新 Release 包内的官方/社区 Mod 目录；绝不覆盖任何 config.txt 与三方 Mod
  $updatedMods = 0
  Get-ChildItem -LiteralPath $pkgMods -Directory | ForEach-Object {
    $mn = $_.Name
    $dstMod = Join-Path $modsDir $mn
    $miExisting = Join-Path $dstMod 'modinfo.txt'
    if (Test-Path -LiteralPath $miExisting -PathType Leaf) {
      $miRaw = [System.IO.File]::ReadAllText($miExisting, $utf8)
      if ($miRaw -match '(?m)^source_origin\s*=\s*third_party\b') { return }
    }
    New-Item -ItemType Directory -Force $dstMod | Out-Null
    $spay = Join-Path $_.FullName 'payload'
    if (Test-Path -LiteralPath $spay -PathType Container) {
      $tpay = Join-Path $dstMod 'payload'
      New-Item -ItemType Directory -Force $tpay | Out-Null
      Get-ChildItem -LiteralPath $spay -File | ForEach-Object {
        Install-LockedSafe $_.FullName (Join-Path $tpay $_.Name)
      }
    }
    foreach ($sub in @('data', 'assets')) {
      $sd = Join-Path $_.FullName $sub
      if (Test-Path -LiteralPath $sd -PathType Container) {
        $td = Join-Path $dstMod $sub
        New-Item -ItemType Directory -Force $td | Out-Null
        Copy-Item -Path (Join-Path $sd '*') -Destination $td -Recurse -Force
      }
    }
    foreach ($single in @('modinfo.txt', 'config.schema.txt', 'events.txt', 'README.md')) {
      $sp = Join-Path $_.FullName $single
      if (Test-Path -LiteralPath $sp -PathType Leaf) { Copy-Item -LiteralPath $sp -Destination (Join-Path $dstMod $single) -Force }
    }
    $updatedMods++
  }

  # 同步离线攻略手册
  $guideSrc = Join-Path $stageDir '侠客风云传全攻略手册.html'
  if (Test-Path -LiteralPath $guideSrc -PathType Leaf) {
    $gDst = Join-Path $modsDir 'Common\docs\guides'
    New-Item -ItemType Directory -Force $gDst | Out-Null
    Copy-Item -LiteralPath $guideSrc -Destination (Join-Path $gDst '侠客风云传全攻略手册.html') -Force
  }

  # 增量合并 mods.txt（保持用户顺序与三方 Mod）
  $dstMan = Join-Path $modsDir 'mods.txt'
  if (-not (Test-Path -LiteralPath $dstMan -PathType Leaf)) {
    Copy-Item -LiteralPath $pkgMan -Destination $dstMan -Force
  } else {
    $existingLines = [System.IO.File]::ReadAllLines($dstMan, $utf8)
    $have = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($raw in $existingLines) {
      $t = $raw.Trim(); if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
      $ps = $t.Split('|'); if ($ps.Count -eq 3) { [void]$have.Add($ps[0].Trim()) }
    }
    $added = New-Object System.Collections.Generic.List[string]
    foreach ($raw in [System.IO.File]::ReadAllLines($pkgMan, $utf8)) {
      $t = $raw.Trim(); if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
      $ps = $t.Split('|'); if ($ps.Count -eq 3 -and $have.Add($ps[0].Trim())) { [void]$added.Add($t) }
    }
    if ($added.Count -gt 0) {
      $merged = New-Object System.Collections.Generic.List[string]
      $merged.AddRange($existingLines)
      foreach ($al in $added) { [void]$merged.Add($al) }
      [System.IO.File]::WriteAllLines($dstMan, $merged.ToArray(), $utf8)
    }
  }

  Write-Prog 100 '更新文件已就绪，请经 Steam 重启游戏生效！'
  $out['ok'] = '1'
  $out['applied_version'] = $targetVer
  $out['backup_dir'] = $bakDir
  $out['renamed_old'] = [string]$script:renamedOld
  $out['pending_next'] = [string]$script:pendingNext
  $out['needs_restart'] = if ($script:renamedOld -gt 0 -or $script:pendingNext -gt 0) { '1' } else { '1' }
  $out['message'] = ""已更新 $updatedMods 个内置/社区 Mod 至 v$targetVer（换名旧文件 $($script:renamedOld) 个，待切换 $($script:pendingNext) 个），个人配置与三方 Mod 已 100% 保留，请经 Steam 重启游戏生效！""
} catch {
  if (-not $out.Contains('ok')) {
    $out['ok'] = '0'
    $out['error_code'] = Resolve-WebErrorCode $_.Exception
    $out['error_msg'] = ($_.Exception.Message -replace '[\r\n]+', ' ')
  }
}
$lines = New-Object System.Collections.Generic.List[string]
foreach ($k in $out.Keys) { $lines.Add(($k + '=' + $out[$k])) }
[System.IO.File]::WriteAllLines($resPath, $lines.ToArray(), $utf8)
");
            return sb.ToString();
        }
    }
}
