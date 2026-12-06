<#
  build-payload.ps1 - compile ONE mod's managed payload from the shared sources.

  Every payload = Mods\Common\src\*.cs (generic capability) + Mods\<Mod>\src\Payload\*.cs
  (mod-specific logic only). The output DLL name is taken from the mod manifest
  (Mods\mods.txt), so the manifest is the single source of truth for the entry chain.

  Usage:
    pwsh -NoProfile -File Mods\Common\build-payload.ps1 -Mod AutoMiniGame
    pwsh -NoProfile -File Mods\Common\build-payload.ps1 -Mod AnswerHighlight
#>
param(
  [Parameter(Mandatory = $true)][string]$Mod,
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common   = Join-Path $GameRoot 'Mods\Common'
$modDir   = Join-Path $GameRoot "Mods\$Mod"
$csc      = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v3.5\csc.exe'
$managed  = Join-Path $GameRoot 'wuxia_Data\Managed'
$manifest = Join-Path $GameRoot 'Mods\mods.txt'

if (-not (Test-Path $csc))    { throw "C# compiler not found: $csc" }
if (-not (Test-Path $modDir)) { throw "mod directory not found: $modDir" }

# output path from the manifest (folder|payload rel path|namespace)
$out = $null
if (Test-Path $manifest) {
  foreach ($raw in Get-Content $manifest) {
    $line = $raw.Trim()
    if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
    $parts = $line.Split('|')
    if ($parts.Count -eq 3 -and $parts[0].Trim() -eq $Mod) {
      $out = Join-Path (Join-Path $GameRoot 'Mods') $parts[1].Trim()
      break
    }
  }
}
if (-not $out) { $out = Join-Path $modDir "payload\$Mod.dll" }

New-Item -ItemType Directory -Force (Split-Path $out -Parent) | Out-Null

"== csc -> $Mod payload (common + mod sources) =="
$sources = @(
  Get-ChildItem (Join-Path $common 'src') -Filter *.cs | ForEach-Object { $_.FullName }
  Get-ChildItem (Join-Path $modDir 'src\Payload') -Filter *.cs | ForEach-Object { $_.FullName }
)
Remove-Item $out -ErrorAction SilentlyContinue
& $csc /nologo /target:library /out:$out /r:"$managed\UnityEngine.dll" $sources
if (-not (Test-Path $out)) { throw "payload build failed: $Mod" }
"built: $out"
