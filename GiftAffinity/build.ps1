<#
  build.ps1 - thin wrapper: compile the GiftAffinity payload via the COMMON build
  pipeline (Mods\Common\src + this mod's src\Payload -> payload\GiftAffinity.dll).

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\GiftAffinity\build.ps1
#>
param(
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
& (Join-Path $GameRoot 'Mods\Common\build-payload.ps1') -Mod GiftAffinity -GameRoot $GameRoot
