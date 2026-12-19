<#
  Test-Config.ps1 - MapSpeed offline config/formula/schema regression (no game needed).
  Compiles TestConfig.cs + shared pure-file logic + this mod's Config.cs/Engine.cs
  in a neutral temp directory and runs it: default=vanilla, clamps, mode/mult
  normalization, max<min repair, comment preservation, key reset, speed formula
  (vanilla window incl. q=120, both modes, range invariant), real F9 schema contract.
  exit 0 = all pass.

  Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File Mods\MapSpeed\tools\Test-Config.ps1
#>
param(
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$modDir = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent $modDir
. (Join-Path $repoRoot 'Common\tools\Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v3.5\csc.exe'
if (-not (Test-Path $csc)) { throw "csc not found: $csc" }

$tmp = Join-Path $env:TEMP ("mstest-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
$build = Join-Path $tmp 'build'
New-Item -ItemType Directory -Force $build | Out-Null
$exe = Join-Path $build 'TestConfig.exe'

$sources = @(
  Get-ChildItem (Join-Path $repoRoot 'Common\src') -Filter *.cs | ForEach-Object { $_.FullName }
  (Join-Path $modDir 'src\Payload\Config.cs')
  (Join-Path $modDir 'src\Payload\Engine.cs')
  (Join-Path $modDir 'tools\TestConfig.cs')
)
$ref = Join-Path $GameRoot 'wuxia_Data\Managed\UnityEngine.dll'
& $csc /nologo /target:exe /out:$exe /r:$ref $sources
if (-not (Test-Path $exe)) { throw "compile failed" }

& $exe $modDir
$code = $LASTEXITCODE
Write-Output "TestConfig exit=$code"
# remove only the exact neutral temp dir created by this run
if ((Test-Path $tmp) -and $tmp.StartsWith($env:TEMP, [StringComparison]::OrdinalIgnoreCase)) {
  Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
exit $code