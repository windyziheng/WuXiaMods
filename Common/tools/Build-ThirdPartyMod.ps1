<#
  Build-ThirdPartyMod.ps1 - 编译仓库外（或 Examples 下）三方 Mod 工程并校验入口契约。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Build-ThirdPartyMod.ps1 -ModPath Examples\HelloWuxia
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Build-ThirdPartyMod.ps1 -ModPath D:\MyMods\HelloWuxia -Deploy
#>
param(
  [Parameter(Mandatory = $true)][string]$ModPath,
  [string]$RepoRoot = '',
  [string]$GameRoot = '',
  [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common = Split-Path -Parent $PSScriptRoot
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')
$ModPath  = [System.IO.Path]::GetFullPath($ModPath).TrimEnd('\', '/')

. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $RepoRoot

& (Join-Path $common 'build-payload.ps1') -ModPath $ModPath -RepoRoot $RepoRoot -GameRoot $GameRoot -Deploy:$Deploy
if ($LASTEXITCODE -ne 0) { throw "三方 Mod 编译失败 (exit=$LASTEXITCODE)" }

& (Join-Path $PSScriptRoot 'Test-ModMeta.ps1') -RepoRoot $RepoRoot -ModPath $ModPath
if ($LASTEXITCODE -ne 0) { throw "三方 Mod 元数据校验未通过 ($ModPath)" }

# 解析入口 DLL 与命名空间，调用 TestPayloads.exe 做反射契约检查
$infoPath = Join-Path $ModPath 'modinfo.txt'
$modId = Split-Path -Leaf $ModPath
$relDll = ''
$ns = ''
if (Test-Path -LiteralPath $infoPath -PathType Leaf) {
  foreach ($raw in Get-Content -LiteralPath $infoPath -Encoding UTF8) {
    $line = $raw.Trim()
    if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
    $eq = $line.IndexOf('=')
    if ($eq -le 0) { continue }
    $k = $line.Substring(0, $eq).Trim().ToLowerInvariant()
    $v = $line.Substring($eq + 1).Trim()
    if ($k -eq 'id' -and $v) { $modId = $v }
    elseif ($k -eq 'entry_dll' -and $v) { $relDll = $v.Replace('/', '\') }
    elseif ($k -eq 'entry_namespace' -and $v) { $ns = $v }
  }
}
if (-not $relDll) { $relDll = "payload\$modId.dll" }
if (-not $ns) { $ns = [System.IO.Path]::GetFileNameWithoutExtension($relDll) }
$dllFull = Join-Path $ModPath $relDll

$tp = Join-Path $common 'build\TestPayloads.exe'
if (-not (Test-Path -LiteralPath $tp -PathType Leaf)) {
  & (Join-Path $common 'build-entry.ps1') -NoInstall -Tools -RepoRoot $RepoRoot -GameRoot $GameRoot | Out-Null
}

$neutral = Join-Path $env:TEMP ('wuxia-tp-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $neutral | Out-Null
$prevManaged = $env:WUXIA_MANAGED_DIR
try {
  $env:WUXIA_MANAGED_DIR = Join-Path $GameRoot 'wuxia_Data\Managed'
  Copy-Item -LiteralPath $tp -Destination (Join-Path $neutral 'TestPayloads.exe') -Force
  & (Join-Path $neutral 'TestPayloads.exe') $dllFull $ns
  if ($LASTEXITCODE -ne 0) { throw "TestPayloads 契约检验未通过 ($dllFull, ns=$ns)" }
} finally {
  $env:WUXIA_MANAGED_DIR = $prevManaged
  Remove-Item -LiteralPath $neutral -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host "OK: 三方 Mod 编译与入口契约验证通过 -> $dllFull (ns=$ns)" -ForegroundColor Green
