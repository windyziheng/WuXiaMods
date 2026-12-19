<#
  build-all.ps1 - AutoMiniGame 一键构建包装脚本（通过 Common 流水线）。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File AutoMiniGame\build-all.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File AutoMiniGame\build-all.ps1 -NoInstall
    powershell -NoProfile -ExecutionPolicy Bypass -File AutoMiniGame\build-all.ps1 -Uninstall
    powershell -NoProfile -ExecutionPolicy Bypass -File AutoMiniGame\build-all.ps1 -Verify
#>
param(
  [switch]$NoInstall,
  [switch]$Uninstall,
  [switch]$Verify,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$modDir   = $PSScriptRoot
$repoRoot = Split-Path -Parent $modDir
$common   = Join-Path $repoRoot 'Common'

if ($Uninstall) { & (Join-Path $common 'build-entry.ps1') -Uninstall -RepoRoot $repoRoot -GameRoot $GameRoot; return }
if ($Verify)    { & (Join-Path $common 'build-entry.ps1') -Verify    -RepoRoot $repoRoot -GameRoot $GameRoot; return }

& (Join-Path $common 'build-payload.ps1') -Mod AutoMiniGame -RepoRoot $repoRoot -GameRoot $GameRoot
& (Join-Path $common 'build-entry.ps1') -NoInstall:$NoInstall -RepoRoot $repoRoot -GameRoot $GameRoot
