<#
  Send-Cmd.ps1 - thin wrapper over the shared REPL client, pinned to this mod.
  Channel: Mods\WanderPicker\cmd.txt -> logs\repl.txt (independent of other mods).
  Usage:  Send-Cmd.ps1 "wander status"
#>
param(
  [Parameter(Position = 0, Mandatory = $true)][string]$Command,
  [int]$TimeoutMs = 20000,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
& (Join-Path $repoRoot 'Common\tools\Send-Cmd.ps1') -Mod WanderPicker -Command $Command -TimeoutMs $TimeoutMs -GameRoot $GameRoot
