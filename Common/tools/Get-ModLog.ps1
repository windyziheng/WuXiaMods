<#
  Get-ModLog.ps1 - shared LOG ANALYSIS for the common entry and every mod.

  Decodes native.txt status bytes, tails/filters mod.log, counts error-like
  lines, shows the structured errors.log (stack traces), the REPL reply, and
  analyzes the game's own output_log.txt for known failure signatures.

  Usage:
    Get-ModLog.ps1                          # chain + all mods: native status + log summary/tail
    Get-ModLog.ps1 -Mod AutoMiniGame        # one mod
    Get-ModLog.ps1 -ErrorsOnly -Tail 20     # only error-like lines (+ errors.log tail)
    Get-ModLog.ps1 -Filter "armed|config"   # regex filter on log lines
    Get-ModLog.ps1 -Repl -Mod AnswerHighlight   # last REPL reply
    Get-ModLog.ps1 -Native                  # native status decode only
    Get-ModLog.ps1 -GameLog                 # also analyze wuxia_Data\output_log.txt
    Get-ModLog.ps1 -Mod AutoMiniGame -Follow    # live tail (Ctrl+C stops)
#>
param(
  [string]$Mod = '',
  [int]$Tail = 40,
  [string]$Filter = '',
  [switch]$ErrorsOnly,
  [switch]$Repl,
  [switch]$Native,
  [switch]$GameLog,
  [switch]$Follow,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot
$modsDir = Join-Path $GameRoot 'Mods'

# ---- native.txt status meanings (shared entry contract) ----
$StatusMeaning = @{
  0 = 'start'; 1 = 'hook loaded'; 2 = 'original hello called'; 3 = 'mono bound'
  5 = 'domain ok'; 7 = 'payload found / mods listed'; 8 = 'SUCCESS'; 9 = 'DISABLED (skipped at startup, F9 live-load ready)'
  21 = 'ModHook.dll load FAILED'; 23 = 'mono.dll load failed (normal outside the game)'
  25 = 'mono_domain_get returned null'; 26 = 'payload open / Bootstrap lookup FAILED'
  27 = 'bootstrap exception (see ERR note)'; 28 = 'no mods found (check mods.txt)'
}

function Get-ManifestMods {
  $list = @()
  $mf = Join-Path $modsDir 'mods.txt'
  if (Test-Path -LiteralPath $mf) {
    foreach ($raw in Get-Content -LiteralPath $mf) {
      $line = $raw.Trim()
      if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
      $p = $line.Split('|')
      if ($p.Count -eq 3) { $list += $p[0].Trim() }
    }
  } else {
    Get-ChildItem -LiteralPath $modsDir -Directory |
      Where-Object { Test-Path (Join-Path $_.FullName 'payload') } |
      ForEach-Object { $list += $_.Name }
  }
  return $list
}

function Show-Native($label, $path) {
  if (-not (Test-Path -LiteralPath $path)) { "  {0,-16} (absent - not run yet?)" -f $label; return }
  $b = [IO.File]::ReadAllBytes($path)
  if ($b.Length -lt 8) { "  {0,-16} (short file, {1} bytes)" -f $label, $b.Length; return }
  $s = [int]$b[0]; $c = [BitConverter]::ToInt32($b, 4)
  $meaning = 'unknown'
  if ($StatusMeaning.ContainsKey($s)) { $meaning = $StatusMeaning[$s] }
  "  {0,-16} status={1} calls={2}  {3}" -f $label, $s, $c, $meaning
  if ($b.Length -gt 8) {
    $extra = [Text.Encoding]::UTF8.GetString($b, 8, $b.Length - 8).Trim()
    if ($extra) { "    note: $extra" }
  }
}

function Show-ModLog($name) {
  $dir = Join-Path $modsDir $name
  "== $name =="
  Show-Native $name (Join-Path $dir 'logs\native.txt')
  if ($Native) { return }

  if ($Repl) {
    $rp = Join-Path $dir 'logs\repl.txt'
    if (Test-Path -LiteralPath $rp) { "  --- repl.txt (last reply) ---"; Get-Content -LiteralPath $rp -Raw }
    else { '  (no repl.txt yet)' }
    return
  }

  $log = Join-Path $dir 'logs\mod.log'
  if (-not (Test-Path -LiteralPath $log)) { '  (no mod.log yet)'; return }
  $lines = @(Get-Content -LiteralPath $log)
  $errPattern = 'FATAL|ERROR|Exception|failed|poll error|tick '
  $errs = @($lines | Where-Object { $_ -match $errPattern })
  "  log lines=$($lines.Count)  error-like=$($errs.Count)"
  if ($lines.Count -gt 0) {
    "  first: $($lines[0])"
    "  last : $($lines[$lines.Count - 1])"
  }
  $show = $lines
  if ($ErrorsOnly) { $show = $errs }
  if ($Filter) { $show = @($show | Where-Object { $_ -match $Filter }) }
  if ($show.Count -gt 0) {
    "  --- $(if ($ErrorsOnly) { 'errors' } elseif ($Filter) { 'filtered' } else { 'tail' }) (last $Tail) ---"
    $show | Select-Object -Last $Tail | ForEach-Object { "  $_" }
  } else { '  (nothing matches)' }

  $el = Join-Path $dir 'logs\errors.log'
  if ($ErrorsOnly -and (Test-Path -LiteralPath $el)) {
    "  --- errors.log (structured, last $Tail lines) ---"
    Get-Content -LiteralPath $el -Tail $Tail | ForEach-Object { "  $_" }
  }
}

function Show-GameLog {
  $gl = Join-Path $GameRoot 'wuxia_Data\output_log.txt'
  '== game output_log.txt =='
  if (-not (Test-Path -LiteralPath $gl)) { '  (absent - game never started?)'; return }
  $fi = Get-Item -LiteralPath $gl
  "  file: $($fi.Length) bytes, last write $($fi.LastWriteTime)"
  $lines = @(Get-Content -LiteralPath $gl)
  # \u5305\u6a94\u8b80\u53d6\u5931\u6557 = asset-load failure signature (traditional chars)
  $sigAsset = '\u5305\u6a94\u8b80\u53d6\u5931\u6557'
  $nAsset = @($lines | Where-Object { $_ -match $sigAsset }).Count
  $nSteam = @($lines | Where-Object { $_ -match 'Steamworks is not initialized' }).Count
  $nExc   = @($lines | Where-Object { $_ -match 'Exception' }).Count
  "  asset-load failures=$nAsset  steamworks-not-init=$nSteam  exception lines=$nExc"
  if ($nAsset -gt 5) { '  WARNING: many asset failures -> ModHook chain likely broken (Common\docs\troubleshooting.md #1)' }
  if ($nSteam -gt 0) { '  WARNING: game was started outside Steam (must launch through Steam)' }
  $idx = @()
  for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match 'Exception') { $idx += $i } }
  if ($idx.Count -gt 0) {
    '  --- last exception contexts ---'
    $idx | Select-Object -Last 5 | ForEach-Object {
      "  $($lines[$_])"
      $end = [Math]::Min($_ + 3, $lines.Count - 1)
      for ($j = $_ + 1; $j -le $end; $j++) { "      $($lines[$j])" }
    }
  }
  if (-not $ErrorsOnly) {
    "  --- tail $Tail ---"
    $lines | Select-Object -Last $Tail | ForEach-Object { "  $_" }
  }
}

# ---- main ----
if ($Follow) {
  if (-not $Mod) { throw '-Follow requires -Mod <name>' }
  $log = Join-Path $modsDir "$Mod\logs\mod.log"
  if (-not (Test-Path -LiteralPath $log)) {
    New-Item -ItemType Directory -Force (Split-Path $log -Parent) | Out-Null
    Set-Content -LiteralPath $log -Value ''
  }
  "following $log (Ctrl+C stops)"
  Get-Content -LiteralPath $log -Wait -Tail $Tail
  return
}

$names = if ($Mod) { @($Mod) } else { Get-ManifestMods }
if (-not $Mod) {
  '== chain (shared entry) =='
  Show-Native 'chain' (Join-Path $modsDir 'Common\logs\native.txt')
}
foreach ($n in $names) { Show-ModLog $n }
if ($GameLog) { Show-GameLog }
