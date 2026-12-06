<#
  Test-Manager.ps1 - run the out-of-game manager contract tests (TestManager.exe).

  The exe is compiled from the pure common sources (ConfigFile/ManagerState/
  ModManifest/ConfigSchema) + builder\TestManager.cs. On some machines a CLR2
  entry exe crashes before Main when run from inside the Steam tree, so this
  runner copies it to a neutral temp dir first (the tests themselves only touch
  a scratch dir, never the real Mods tree).

  Usage:  pwsh -NoProfile -File Mods\Common\tools\Test-Manager.ps1
  Exit:   0 = all pass, 1 = failures
#>
param(
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $GameRoot 'Mods\Common\build\TestManager.exe'
if (-not (Test-Path $exe)) { throw "TestManager.exe not built: $exe" }
$neutral = Join-Path $env:TEMP ('wuxia-mgr-runner-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $neutral | Out-Null
try {
  Copy-Item $exe (Join-Path $neutral 'TestManager.exe') -Force
  & (Join-Path $neutral 'TestManager.exe')
  exit $LASTEXITCODE
}
finally {
  Remove-Item $neutral -Recurse -Force -ErrorAction SilentlyContinue
}