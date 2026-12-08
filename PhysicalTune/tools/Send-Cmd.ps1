<#
  Send-Cmd.ps1 - thin wrapper over the shared REPL client, pinned to this mod.
  Channel: Mods\PhysicalTune\cmd.txt -> logs\repl.txt (independent of other mods).
  Usage:  Send-Cmd.ps1 "phy status"
#>
param(
  [Parameter(Position = 0, Mandatory = $true)][string]$Command,
  [int]$TimeoutMs = 20000,
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $GameRoot 'Mods\Common\tools\Send-Cmd.ps1') -Mod PhysicalTune -Command $Command -TimeoutMs $TimeoutMs -GameRoot $GameRoot
