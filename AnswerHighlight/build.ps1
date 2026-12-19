<#
  build.ps1 - thin wrapper: compile the AnswerHighlight payload via the COMMON
  build pipeline (Mods\Common\src + this mod's src\Payload -> payload\AnswerHighlight.dll).

  The shared native entry (Mod.dll/Shim.dll) is built/installed separately with
  Mods\Common\build-entry.ps1; it loads every mod listed in Mods\mods.txt.

  Usage:  pwsh -NoProfile -File Mods\AnswerHighlight\build.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& (Join-Path $repoRoot 'Common\build-payload.ps1') -Mod AnswerHighlight -RepoRoot $repoRoot -GameRoot $GameRoot
