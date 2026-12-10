<#
  build.ps1 - thin wrapper: compile the QuickSave payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\QuickSave.dll).

  The shared native entry (Mod.dll/Shim.dll) is built/installed separately with
  Mods\Common\build-entry.ps1; it loads every mod listed in Mods\mods.txt.

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickSave\build.ps1
#>
param(
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $GameRoot 'Mods\Common\build-payload.ps1') -Mod QuickSave -GameRoot $GameRoot
