<#
  build.ps1 - thin wrapper: compile the QuickBattle payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\QuickBattle.dll).

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickBattle\build.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $repoRoot 'Common\build-payload.ps1') -Mod QuickBattle -RepoRoot $repoRoot -GameRoot $GameRoot
