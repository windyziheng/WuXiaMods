<#
  Send-Cmd.ps1 - thin wrapper over the shared REPL client, pinned to PerfBoost.
  Channel: Mods\PerfBoost\cmd.txt -> logs\repl.txt (independent of other mods).
  Usage:  Send-Cmd.ps1 "perf status"
#>
param(
  [Parameter(Position = 0, Mandatory = $true)][string]$Command,
  [int]$TimeoutMs = 20000,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
& (Join-Path $repoRoot 'Common\tools\Send-Cmd.ps1') -Mod PerfBoost -Command $Command -TimeoutMs $TimeoutMs -GameRoot $GameRoot
