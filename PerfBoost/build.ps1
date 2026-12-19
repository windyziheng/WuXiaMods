<#
  build.ps1 - thin wrapper: compile the PerfBoost payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\PerfBoost.dll).

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\PerfBoost\build.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $repoRoot 'Common\build-payload.ps1') -Mod PerfBoost -RepoRoot $repoRoot -GameRoot $GameRoot
