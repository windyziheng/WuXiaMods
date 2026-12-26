<#
  build.ps1 - thin wrapper: compile the TownMiniGame payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\TownMiniGame.dll).

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\TownMiniGame\build.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $repoRoot 'Common\build-payload.ps1') -Mod TownMiniGame -RepoRoot $repoRoot -GameRoot $GameRoot
