<#
  Test-ModHealth.ps1 - one-shot VERIFICATION / doctor for the shared entry + all mods.

  Static checks (always):
    * game-root entry files + pristine-original hash discipline
    * installed entry matches the latest build
    * manifest consistency (every listed payload DLL exists)
    * payload entry contracts (<ns>.Bootstrap.Run + common scaffolding, via TestPayloads.exe)
    * build freshness (payload newer than its sources)
    * native.txt status decode (chain + each mod)
    * recent FATAL/ERROR lines in mod.log / errors.log
    * game output_log.txt failure signatures
  Live checks (when the game is running, or forced with -Live):
    * REPL `health` and `selftest` per mod through the common Send-Cmd client

  Exit code: 0 = all pass, 1 = warnings, 2 = failures.
  Usage:
    Test-ModHealth.ps1
    Test-ModHealth.ps1 -Live        # force REPL checks even if process not detected
    Test-ModHealth.ps1 -SkipLive
#>
param(
  [switch]$Live,
  [switch]$SkipLive,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot

$common  = Join-Path $repoRoot 'Common'
$modsDir = Join-Path $GameRoot 'Mods'
$backupShaFile = Join-Path $modsDir 'Common\backup\Mod.dll.original.sha256'
$OriginalHash = if (Test-Path -LiteralPath $backupShaFile) { (Get-Content -LiteralPath $backupShaFile -Raw).Trim().ToLower() } else { 'a7b8afa5edcb953e6d7c47cac70ae93bda71cde2343455bd1dcc4dfe9b6b8e7f' }
$script:pass = 0; $script:warn = 0; $script:fail = 0

function Report($ok, $name, $detail, $warnOnly) {
  if ($ok) {
    $script:pass++
    if ($detail) { "[PASS] $name - $detail" } else { "[PASS] $name" }
  } elseif ($warnOnly) {
    $script:warn++
    "[WARN] $name - $detail"
  } else {
    $script:fail++
    "[FAIL] $name - $detail"
  }
}

function Get-Sha256($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLower() }

$StatusMeaning = @{
  8 = 'SUCCESS'; 9 = 'DISABLED (skipped at startup, F9 live-load ready)'
  21 = 'ModHook.dll load FAILED'; 23 = 'mono.dll load failed (normal outside game)'
  25 = 'mono_domain_get null'; 26 = 'payload open / Bootstrap lookup FAILED'
  27 = 'bootstrap exception (see ERR note)'; 28 = 'no mods found (check mods.txt)'
}

function Get-NativeInfo($path) {
  if (-not (Test-Path -LiteralPath $path)) { return $null }
  $b = [IO.File]::ReadAllBytes($path)
  if ($b.Length -lt 8) { return $null }
  $note = ''
  if ($b.Length -gt 8) { $note = [Text.Encoding]::UTF8.GetString($b, 8, $b.Length - 8).Trim() }
  return @{ Status = [int]$b[0]; Calls = [BitConverter]::ToInt32($b, 4); Note = $note }
}

# ---- manifest ----
$entries = @()
$mf = Join-Path $modsDir 'mods.txt'
if (Test-Path -LiteralPath $mf) {
  foreach ($raw in Get-Content -LiteralPath $mf) {
    $line = $raw.Trim()
    if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
    $p = $line.Split('|')
    if ($p.Count -eq 3) { $entries += ,@($p[0].Trim(), $p[1].Trim(), $p[2].Trim()) }
  }
}
Report ($entries.Count -gt 0) 'manifest' "$(if (Test-Path -LiteralPath $mf) { "$($entries.Count) mod(s) listed" } else { 'mods.txt absent (fallback scan would be used)' })" ($entries.Count -eq 0)

'== 1. game-root entry files =='
$hook = Join-Path $GameRoot 'ModHook.dll'
$backup = Join-Path $common 'backup\Mod.dll.original'
Report (Test-Path -LiteralPath $hook) 'ModHook.dll present' 'original hook (chain-loaded)' $false
if (Test-Path -LiteralPath $hook) {
  Report ((Get-Sha256 $hook) -eq $OriginalHash) 'ModHook.dll is pristine original' (Get-Sha256 $hook).Substring(0, 12) $false
}
Report (Test-Path -LiteralPath $backup) 'pristine backup present' 'Common\backup\Mod.dll.original' $false
foreach ($f in @('Mod.dll', 'Shim.dll')) {
  $liveP = Join-Path $GameRoot $f
  $buildP = Join-Path $common "build\$f"
  if (-not (Test-Path -LiteralPath $liveP)) { Report $false "$f installed" 'absent - run build-entry.ps1' $false; continue }
  if (Test-Path -LiteralPath $buildP) {
    Report ((Get-Sha256 $liveP) -eq (Get-Sha256 $buildP)) "$f matches latest build" 'installed == Common\build' $true
  } else {
    Report $true "$f installed" 'no build copy to compare' $false
  }
}

'== 2. manifest payloads + entry contracts =='
$tp = Join-Path $common 'build\TestPayloads.exe'
$tpArgs = @()
foreach ($e in $entries) {
  $dll = Join-Path $modsDir $e[1]
  Report (Test-Path -LiteralPath $dll) "payload exists: $($e[0])" $e[1] $false
  if (Test-Path -LiteralPath $dll) { $tpArgs += $dll; $tpArgs += $e[2] }
}
if ($tpArgs.Count -gt 0) {
  if (Test-Path -LiteralPath $tp) {
    $out = & $tp @tpArgs 2>&1
    $code = $LASTEXITCODE
    $out | ForEach-Object { "  $_" }
    Report ($code -eq 0) 'payload entry contracts (Bootstrap.Run + common scaffolding)' "TestPayloads exit=$code" $false
  } else {
    Report $false 'TestPayloads.exe available' 'run build-entry.ps1 -Tools' $true
  }
}

'== 3. build freshness =='
foreach ($e in $entries) {
  $name = $e[0]
  $dll = Join-Path $modsDir $e[1]
  if (-not (Test-Path -LiteralPath $dll)) { continue }
  $srcDirs = @((Join-Path $common 'src'), (Join-Path $modsDir "$name\src\Payload"))
  $newest = Get-ChildItem -LiteralPath $srcDirs -Filter *.cs -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
  if ($newest) {
    $fresh = (Get-Item -LiteralPath $dll).LastWriteTime -ge $newest.LastWriteTime
    Report $fresh "payload up to date: $name" "dll=$((Get-Item -LiteralPath $dll).LastWriteTime) newest src=$($newest.Name) $($newest.LastWriteTime)" $true
  }
}

'== 4. runtime status (native.txt) =='
$chain = Get-NativeInfo (Join-Path $common 'logs\native.txt')
if ($chain) {
  $meaning = 'unknown'; if ($StatusMeaning.ContainsKey($chain.Status)) { $meaning = $StatusMeaning[$chain.Status] }
  Report ($chain.Status -eq 8) 'chain status' "status=$($chain.Status) ($meaning) calls=$($chain.Calls)$(if ($chain.Note) { " note=$($chain.Note)" })" $false
} else {
  Report $false 'chain status' 'no native.txt yet - game not started since install?' $true
}
$disabledAtStartup = @{}
foreach ($e in $entries) {
  $ni = Get-NativeInfo (Join-Path $modsDir "$($e[0])\logs\native.txt")
  if ($ni) {
    $meaning = 'unknown'; if ($StatusMeaning.ContainsKey($ni.Status)) { $meaning = $StatusMeaning[$ni.Status] }
    if ($ni.Status -eq 9) { $disabledAtStartup[$e[0]] = $true }
    Report ($ni.Status -eq 8 -or $ni.Status -eq 9) "mod status: $($e[0])" "status=$($ni.Status) ($meaning)$(if ($ni.Note) { " note=$($ni.Note)" })" $false
  } else {
    Report $false "mod status: $($e[0])" 'no native.txt yet' $true
  }
}

'== 5. recent errors in logs =='
foreach ($e in $entries) {
  $name = $e[0]
  $log = Join-Path $modsDir "$name\logs\mod.log"
  if (Test-Path -LiteralPath $log) {
    $recent = @(Get-Content -LiteralPath $log -Tail 200)
    $errs = @($recent | Where-Object { $_ -match 'FATAL|ERROR' })
    if ($errs.Count -gt 0) {
      Report $false "no FATAL/ERROR in last 200 log lines: $name" "$($errs.Count) found; last: $($errs[$errs.Count - 1])" $true
    } else {
      Report $true "no FATAL/ERROR in last 200 log lines: $name" '' $false
    }
  }
  $el = Join-Path $modsDir "$name\logs\errors.log"
  if (Test-Path -LiteralPath $el) {
    $lastBlocks = @(Get-Content -LiteralPath $el -Tail 6)
    Report $false "errors.log present: $name" 'structured exceptions recorded; last lines below' $true
    $lastBlocks | ForEach-Object { "    $_" }
  }
}
$gl = Join-Path $GameRoot 'wuxia_Data\output_log.txt'
if (Test-Path -LiteralPath $gl) {
  $lines = @(Get-Content -LiteralPath $gl)
  $nAsset = @($lines | Where-Object { $_ -match '\u5305\u6a94\u8b80\u53d6\u5931\u6557' }).Count
  $nSteam = @($lines | Where-Object { $_ -match 'Steamworks is not initialized' }).Count
  Report ($nAsset -le 5) 'game asset-load failures <= 5' "count=$nAsset (many => ModHook chain broken)" ($nAsset -gt 0)
  Report ($nSteam -eq 0) 'game started through Steam' "steamworks-not-init lines=$nSteam" $false
} else {
  Report $false 'game output_log.txt' 'absent - game never started?' $true
}

'== 6. live REPL checks =='
# Get-Process can be hidden by the hosting sandbox; GameTools finds the window
# via EnumWindows, so use it as a fallback detection.
$proc = Get-Process -Name wuxia -ErrorAction SilentlyContinue
$detected = [bool]$proc
if (-not $detected) {
  $gt = Join-Path $common 'build\GameTools.exe'
  if (Test-Path -LiteralPath $gt) {
    $info = & $gt info 2>&1
    if ($LASTEXITCODE -eq 0 -and "$info" -match 'hwnd=') { $detected = $true }
  }
}
$doLive = (-not $SkipLive) -and ($Live -or $detected)
if ($doLive) {
  foreach ($e in $entries) {
    $name = $e[0]
    if ($disabledAtStartup.ContainsKey($name)) {
      Report $true "live REPL : $name" 'disabled at startup (skipped, F9 live-load ready)' $false
      continue
    }
    foreach ($cmd in @('health', 'selftest')) {
      $reply = & (Join-Path $common 'tools\Send-Cmd.ps1') -Mod $name -Command $cmd -TimeoutMs 20000 -GameRoot $GameRoot
      "  --- $name : $cmd ---"
      $reply | ForEach-Object { "  $_" }
      if ("$reply" -match '^TIMEOUT') {
        Report $false "live $cmd : $name" 'TIMEOUT (game busy, hung, or mod not loaded)' $true
      } elseif ($cmd -eq 'selftest') {
        if ("$reply" -notmatch 'summary:') {
          Report $false "live selftest : $name" 'command not recognized - old payload still loaded; restart via Steam to activate the new build' $true
        } else {
          $nFail = ([regex]::Matches("$reply", '\[FAIL\]')).Count
          $nWarn = ([regex]::Matches("$reply", '\[WARN\]')).Count
          Report ($nFail -eq 0) "live selftest : $name" "$nFail fail, $nWarn warn" ($nFail -eq 0 -and $nWarn -gt 0)
        }
      } else {
        if ("$reply" -match 'mod=' -and "$reply" -match 'ticks=') {
          Report $true "live health : $name" 'reply received' $false
        } else {
          Report $false "live health : $name" 'command not recognized - old payload still loaded; restart via Steam to activate the new build' $true
        }
      }
    }
  }
} else {
  if ($SkipLive) { '  skipped (-SkipLive)' }
  else { '  game not detected - live checks skipped (start through Steam, or force with -Live)' }
}

''
"summary: $($script:pass) pass, $($script:warn) warn, $($script:fail) fail"
if ($script:fail -gt 0) { exit 2 }
if ($script:warn -gt 0) { exit 1 }
exit 0
