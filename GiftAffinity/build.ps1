<#
  build.ps1 - thin wrapper: compile the GiftAffinity payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\GiftAffinity.dll).

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\GiftAffinity\build.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $repoRoot 'Common\build-payload.ps1') -Mod GiftAffinity -RepoRoot $repoRoot -GameRoot $GameRoot
