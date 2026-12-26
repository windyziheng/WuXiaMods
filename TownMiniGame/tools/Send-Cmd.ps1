<#
  Send-Cmd.ps1 - send one REPL command to TownMiniGame inside a running game.
  Channel: Mods\TownMiniGame\cmd.txt -> logs\repl.txt (independent of other mods).
#>
param(
  [Parameter(Mandatory = $true)][string]$Command,
  [int]$TimeoutMs = 4000,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$modDir = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent $modDir
& (Join-Path $repoRoot 'Common\tools\Send-Cmd.ps1') -Mod TownMiniGame -Command $Command -TimeoutMs $TimeoutMs -GameRoot $GameRoot
