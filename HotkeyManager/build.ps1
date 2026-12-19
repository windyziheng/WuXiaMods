<#
  build.ps1 - compile the HotkeyManager payload via Mods\Common\build-payload.ps1
  Usage:
    powershell -NoProfile -ExecutionPolicy Bypass -File Mods\HotkeyManager\build.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $repoRoot 'Common\build-payload.ps1') -Mod HotkeyManager -RepoRoot $repoRoot -GameRoot $GameRoot
