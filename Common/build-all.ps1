<#
  build-all.ps1 - 按 Mods\mods.txt 顺序一键编译全部内置代码 Mod 负载。

  支持原地模式（在 <GameRoot>\Mods）与异地模式（独立 clone 仓库 → 加 -Deploy 自动部署到游戏目录）：
    * 编译 mods.txt 中全部 16 个内置 Mod 负载
    * -Entry：连带编译并安装共用原生入口（Shim.dll + Mod.dll）
    * -Deploy：同步运行产物到 <GameRoot>\Mods，同时严格保留玩家既有 config.txt / hotkeys.txt / manager.txt / 三方 Mod

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-all.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-all.ps1 -Entry
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-all.ps1 -Entry -Deploy
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-all.ps1 -NoInstall
#>
param(
  [switch]$Entry,
  [switch]$Tools,
  [switch]$Deploy,
  [switch]$NoInstall,
  [switch]$AllowCustomOriginal,
  [switch]$Interactive,
  [string]$RepoRoot = '',
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common = $PSScriptRoot
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

. (Join-Path $common 'tools\Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $RepoRoot -Interactive:$Interactive

$manifest = Join-Path $RepoRoot 'mods.txt'
$bp       = Join-Path $common 'build-payload.ps1'
$be       = Join-Path $common 'build-entry.ps1'

if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
  throw "未找到 Mod 清单: $manifest"
}

$entries = @()
foreach ($raw in Get-Content -LiteralPath $manifest -Encoding UTF8) {
  $line = $raw.Trim()
  if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
  $p = $line.Split('|')
  if ($p.Count -eq 3 -and $p[0].Trim().Length -gt 0) {
    $entries += ,@($p[0].Trim(), $p[1].Trim(), $p[2].Trim(), $line)
  }
}

$gameModsDir = [System.IO.Path]::GetFullPath((Join-Path $GameRoot 'Mods')).TrimEnd('\')
$isOutOfTree = -not [string]::Equals($RepoRoot, $gameModsDir, [StringComparison]::OrdinalIgnoreCase)
$doDeploy = $Deploy -or ($isOutOfTree -and -not $NoInstall)

"== build-all: $($entries.Count) mod(s) (RepoRoot=$RepoRoot, GameRoot=$GameRoot, Deploy=$doDeploy) =="
$idx = 0
foreach ($e in $entries) {
  $idx++
  $m = $e[0]
  "[$idx/$($entries.Count)] $m"
  & $bp -Mod $m -RepoRoot $RepoRoot -GameRoot $GameRoot -Deploy:$doDeploy
  if ($LASTEXITCODE -ne 0) { throw "build-payload failed for $m (exit=$LASTEXITCODE)" }
}

if (-not $NoInstall) {
  $verSrc = Join-Path $common 'version.txt'
  if (Test-Path -LiteralPath $verSrc -PathType Leaf) {
    New-Item -ItemType Directory -Force $gameModsDir | Out-Null
    Copy-Item -LiteralPath $verSrc -Destination (Join-Path $gameModsDir 'framework.txt') -Force
    "deployed: framework.txt"
  }
}

if ($doDeploy -and $isOutOfTree) {
  New-Item -ItemType Directory -Force $gameModsDir | Out-Null
  $dstManifest = Join-Path $gameModsDir 'mods.txt'
  if (-not (Test-Path -LiteralPath $dstManifest -PathType Leaf)) {
    Copy-Item -LiteralPath $manifest -Destination $dstManifest -Force
    "deployed: mods.txt ($($entries.Count) entries)"
  } else {
    # 增量合并：保留玩家既有顺序与已安装三方 Mod，仅追加新版本缺失的内置 Mod
    $existingLines = [System.IO.File]::ReadAllLines($dstManifest, [System.Text.Encoding]::UTF8)
    $have = New-Object System.Collections.Generic.HashSet[string] ([StringComparer]::OrdinalIgnoreCase)
    foreach ($raw in $existingLines) {
      $t = $raw.Trim()
      if ($t.Length -eq 0 -or $t[0] -eq '#') { continue }
      $ps = $t.Split('|')
      if ($ps.Count -eq 3) { [void]$have.Add($ps[0].Trim()) }
    }
    $added = New-Object System.Collections.Generic.List[string]
    foreach ($e in $entries) {
      if ($have.Add($e[0])) { [void]$added.Add($e[3]) }
    }
    if ($added.Count -gt 0) {
      $merged = New-Object System.Collections.Generic.List[string]
      $merged.AddRange($existingLines)
      foreach ($al in $added) { [void]$merged.Add($al) }
      [System.IO.File]::WriteAllLines($dstManifest, $merged.ToArray(), (New-Object System.Text.UTF8Encoding($false)))
      "merged mods.txt: +$($added.Count) new entry(ies)"
    } else {
      "mods.txt already up to date (user order preserved)"
    }
  }
}

if ($Entry -or $Tools) {
  "== build-entry =="
  & $be -Tools:$Tools -NoInstall:$NoInstall -AllowCustomOriginal:$AllowCustomOriginal -Interactive:$Interactive -RepoRoot $RepoRoot -GameRoot $GameRoot
  if ($LASTEXITCODE -ne 0) { throw "build-entry failed (exit=$LASTEXITCODE)" }
}

"== build-all complete ($($entries.Count) payloads built) =="
