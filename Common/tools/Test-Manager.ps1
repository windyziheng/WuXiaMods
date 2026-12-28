<#
  Test-Manager.ps1 - 在中性临时目录运行离线管理器/快捷键/三方包契约测试 (TestManager.exe)。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Manager.ps1
#>
param(
  [string]$RepoRoot = '',
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$exe = Join-Path $RepoRoot 'Common\build\TestManager.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "TestManager.exe 尚未编译，请先运行 Common\build-entry.ps1 -Tools ($exe)" }
$neutral = Join-Path $env:TEMP ('wuxia-mgr-runner-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $neutral | Out-Null
$prevMgrDll = $env:WUXIA_MGR_DLL
try {
  $env:WUXIA_MGR_DLL = Join-Path $RepoRoot 'ModManager\payload\ModManager.dll'
  Copy-Item -LiteralPath $exe -Destination (Join-Path $neutral 'TestManager.exe') -Force
  & (Join-Path $neutral 'TestManager.exe')
  exit $LASTEXITCODE
}
finally {
  $env:WUXIA_MGR_DLL = $prevMgrDll
  Remove-Item -LiteralPath $neutral -Recurse -Force -ErrorAction SilentlyContinue
}
