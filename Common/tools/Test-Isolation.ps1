<#
  Test-Isolation.ps1 - 静态架构隔离防退化守卫。

  规则：
    1. 全部非核心功能 Mod（14 个）代码中，严禁引用/反射/探测任何其他非核心 Mod 的
       名称、命名空间或私有 UI/驱动节点名（如 cFormWuxiaCodex / PerfBoostHud / CodexUI 等）。
    2. 核心 Mod（ModManager / HotkeyManager）与公共层 Common\src 代码中，严禁硬编码
       任何非核心 Mod 名称、私有 UI 节点名或专属动作名；所有跨 Mod 协作须走 Common\ModBus
       或 config.schema.txt 声明式发现。
#>
param(
  [string]$RepoRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
)
$ErrorActionPreference = 'Stop'

$manifest = Join-Path $RepoRoot 'mods.txt'
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
  throw "mods.txt not found: $manifest"
}

$coreMods = @('ModManager', 'HotkeyManager')
$allMods = New-Object System.Collections.Generic.List[string]
foreach ($raw in Get-Content -LiteralPath $manifest -Encoding UTF8) {
  $line = $raw.Trim()
  if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
  $parts = $line.Split('|')
  if ($parts.Count -eq 3 -and $parts[0].Trim()) {
    $allMods.Add($parts[0].Trim())
  }
}

$nonCoreMods = @($allMods | Where-Object { $coreMods -notcontains $_ })
$privateUiTokens = @(
  'cFormWuxiaCodex',
  'cFormWuxiaMap',
  'cFormQuickBattle',
  'cFormWanderPicker',
  'PerfBoostHud',
  'WuxiaMapHud',
  'WuxiaMapMini',
  'QuickBattleOverlay',
  'SceneCuller',
  'CodexUI',
  'FullMapUI'
)
$coreUiTokens = @(
  'cFormModManager',
  'cFormHotkeyManager',
  'ModManager\.ManagerUI',
  'HotkeyManager\.HotkeyUI'
)

$violations = New-Object System.Collections.Generic.List[string]
$filesChecked = 0

function Check-File([string]$path, [string]$owner, [string[]]$forbiddenMods, [string[]]$forbiddenTokens) {
  $script:filesChecked++
  $rel = $path.Substring($RepoRoot.TrimEnd('\').Length + 1)
  $ln = 0
  $modPat = ($forbiddenMods | ForEach-Object { [regex]::Escape($_) }) -join '|'
  $tokPat = ($forbiddenTokens | ForEach-Object { $_ }) -join '|'
  foreach ($raw in [System.IO.File]::ReadAllLines($path)) {
    $ln++
    $t = $raw.Trim()
    if ($t.StartsWith('//') -or $t.StartsWith('*') -or $t.StartsWith('/*')) { continue }
    $idx = $t.IndexOf('//')
    if ($idx -gt 0 -and -not ($t.Substring(0, $idx) -match 'https?://')) {
      $t = $t.Substring(0, $idx)
    }
    if ($modPat -and ($t -match "\b($modPat)\b")) {
      $violations.Add("$owner | ${rel}:$ln -> forbidden mod reference '$($Matches[1])': $($raw.Trim())")
    }
    if ($tokPat -and ($t -match "\b($tokPat)\b")) {
      $violations.Add("$owner | ${rel}:$ln -> forbidden private symbol '$($Matches[1])': $($raw.Trim())")
    }
  }
}

# 1. Non-core mods must not reference any other non-core mod OR core UI internals
foreach ($m in $nonCoreMods) {
  $srcDir = Join-Path $RepoRoot "$m\src"
  if (-not (Test-Path -LiteralPath $srcDir -PathType Container)) { continue }
  $others = @($nonCoreMods | Where-Object { $_ -ne $m })
  $forbiddenToks = @()
  foreach ($tok in $privateUiTokens) {
    if ($tok -match "^(cForm)?$m" -or ($m -eq 'WuxiaCodex' -and $tok -eq 'CodexUI') -or
        ($m -eq 'WuxiaMap' -and $tok -eq 'FullMapUI') -or
        ($m -eq 'PerfBoost' -and ($tok -eq 'PerfBoostHud' -or $tok -eq 'SceneCuller'))) {
      continue
    }
    $forbiddenToks += $tok
  }
  $forbiddenToks += $coreUiTokens
  Get-ChildItem -LiteralPath $srcDir -Recurse -File -Filter '*.cs' | Where-Object {
    $_.FullName -notmatch '\\(backup|legacy)\\'
  } | ForEach-Object {
    Check-File $_.FullName $m $others $forbiddenToks
  }
}

# 2. Core mods & Common\src must not hardcode any non-core mod names or private symbols
foreach ($c in @('Common', 'ModManager', 'HotkeyManager')) {
  $srcDir = if ($c -eq 'Common') { Join-Path $RepoRoot 'Common\src' } else { Join-Path $RepoRoot "$c\src" }
  if (-not (Test-Path -LiteralPath $srcDir -PathType Container)) { continue }
  Get-ChildItem -LiteralPath $srcDir -Recurse -File -Filter '*.cs' | ForEach-Object {
    Check-File $_.FullName $c $nonCoreMods $privateUiTokens
  }
}

Write-Output ("isolation check: files=$filesChecked nonCore=$($nonCoreMods.Count) violations=$($violations.Count)")
foreach ($v in $violations) {
  Write-Output ("  [FAIL] $v")
}
if ($violations.Count -gt 0) { exit 1 }
Write-Output '[PASS] all mods are strictly decoupled and isolated'
exit 0
