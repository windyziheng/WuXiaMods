<#
  Send-Cmd.ps1 - send one REPL command to HotkeyManager.
  Channel: Mods\HotkeyManager\cmd.txt -> logs\repl.txt
  Usage:  Send-Cmd.ps1 "hk list"
#>
param(
  [Parameter(Position = 0, Mandatory = $true)][string]$Command,
  [int]$TimeoutMs = 20000,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
& (Join-Path $repoRoot 'Common\tools\Send-Cmd.ps1') -Mod HotkeyManager -Command $Command -TimeoutMs $TimeoutMs -GameRoot $GameRoot
