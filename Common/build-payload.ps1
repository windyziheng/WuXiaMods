<#
  build-payload.ps1 - 编译单个 Mod 的托管负载（公共脚手架 + Mod 业务源码）。

  支持原地编译（源码位于 <GameRoot>\Mods）与异地独立仓库编译（git clone 到任意目录）：
    * 公共源码：$RepoRoot\Common\src\*.cs
    * Mod 源码：$ModDir\src\Payload\*.cs（由 -Mod 或 -ModPath 指定）
    * 仅只读引用：$GameRoot\wuxia_Data\Managed\UnityEngine.dll

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-payload.ps1 -Mod QuickSave
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-payload.ps1 -Mod QuickSave -Deploy
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-payload.ps1 -ModPath D:\MyMods\HelloWuxia -Deploy
#>
param(
  [string]$Mod = '',
  [string]$ModPath = '',
  [string]$RepoRoot = '',
  [string]$GameRoot = '',
  [string]$OutDir = '',
  [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common = $PSScriptRoot
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

function Read-KvSmall([string]$path) {
  $map = @{}
  if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $map }
  foreach ($raw in [System.IO.File]::ReadAllLines($path, [System.Text.Encoding]::UTF8)) {
    $t = $raw.Trim()
    if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
    $eq = $t.IndexOf('=')
    if ($eq -le 0) { continue }
    $map[$t.Substring(0, $eq).Trim().ToLowerInvariant()] = $t.Substring($eq + 1).Trim()
  }
  return $map
}

function Esc-Cs([string]$s) {
  if ($null -eq $s) { return '' }
  return $s.Replace('\', '\\').Replace('"', '\"')
}

. (Join-Path $common 'tools\Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $RepoRoot

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v3.5\csc.exe'
$managed = Join-Path $GameRoot 'wuxia_Data\Managed'
if (-not (Test-Path -LiteralPath $csc)) { throw "未找到 .NET 3.5 编译器: $csc" }
if (-not (Test-Path -LiteralPath (Join-Path $managed 'UnityEngine.dll'))) {
  throw "未找到游戏程序集: $(Join-Path $managed 'UnityEngine.dll')"
}

if ([string]::IsNullOrWhiteSpace($ModPath)) {
  if ([string]::IsNullOrWhiteSpace($Mod)) { throw '必须提供 -Mod <名称> 或 -ModPath <目录>' }
  $modDir = Join-Path $RepoRoot $Mod
} else {
  $modDir = [System.IO.Path]::GetFullPath($ModPath).TrimEnd('\', '/')
  if ([string]::IsNullOrWhiteSpace($Mod)) { $Mod = Split-Path -Leaf $modDir }
}
if (-not (Test-Path -LiteralPath $modDir -PathType Container)) { throw "Mod 目录不存在: $modDir" }

$payloadSrc = Join-Path $modDir 'src\Payload'
if (-not (Test-Path -LiteralPath $payloadSrc -PathType Container)) {
  throw "未找到 Mod 负载源码目录: $payloadSrc"
}

# 从 modinfo.txt 或 RepoRoot\mods.txt 推导输出相对路径（payload\*.dll）
$relDll = $null
$infoPath = Join-Path $modDir 'modinfo.txt'
$modId = $Mod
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
  }
}

$manifest = Join-Path $RepoRoot 'mods.txt'
if (-not $relDll -and [string]::IsNullOrWhiteSpace($ModPath) -and (Test-Path -LiteralPath $manifest -PathType Leaf)) {
  foreach ($raw in Get-Content -LiteralPath $manifest -Encoding UTF8) {
    $line = $raw.Trim()
    if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
    $parts = $line.Split('|')
    if ($parts.Count -eq 3 -and $parts[0].Trim() -eq $Mod) {
      $entryRel = $parts[1].Trim().Replace('/', '\')
      $prefix = "$Mod\"
      if ($entryRel.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        $relDll = $entryRel.Substring($prefix.Length)
      }
      break
    }
  }
}
if (-not $relDll) { $relDll = "payload\$modId.dll" }

if ($OutDir) {
  $out = Join-Path ([System.IO.Path]::GetFullPath($OutDir)) (Split-Path -Leaf $relDll)
} else {
  $out = Join-Path $modDir $relDll
}
New-Item -ItemType Directory -Force (Split-Path -Parent $out) | Out-Null

$fwKv = Read-KvSmall (Join-Path $common 'version.txt')
$fwVer  = if ($fwKv.ContainsKey('framework_version')) { $fwKv['framework_version'] } else { '1.0.0' }
$fwApi  = if ($fwKv.ContainsKey('api_version')) { $fwKv['api_version'] } else { '1' }
$fwGame = if ($fwKv.ContainsKey('game_version')) { $fwKv['game_version'] } else { '1.0.3.1' }

$miKv = Read-KvSmall $infoPath
$modVer    = if ($miKv.ContainsKey('version') -and $miKv['version']) { $miKv['version'] } else { '1.0.0' }
$modAuthor = if ($miKv.ContainsKey('author') -and $miKv['author']) { $miKv['author'] } else { 'Unknown' }
$modOrig   = if ($miKv.ContainsKey('source_origin') -and $miKv['source_origin']) { $miKv['source_origin'] } else { 'builtin' }
$modApi    = if ($miKv.ContainsKey('min_api') -and $miKv['min_api']) { $miKv['min_api'] } elseif ($miKv.ContainsKey('api_version') -and $miKv['api_version']) { $miKv['api_version'] } else { $fwApi }
$modSdk    = if ($miKv.ContainsKey('sdk_version') -and $miKv['sdk_version']) { $miKv['sdk_version'] } else { $fwVer }
$modGame   = if ($miKv.ContainsKey('game_version') -and $miKv['game_version']) { $miKv['game_version'] } else { $fwGame }

$asmVerNum = '1.0.0.0'
if ($modVer -match '^(\d+)\.(\d+)\.(\d+)') {
  $asmVerNum = "$($Matches[1]).$($Matches[2]).$($Matches[3]).0"
}
$stampText = "wuxiamod|id=$modId|ver=$modVer|api=$modApi|sdk=$modSdk|game=$modGame|origin=$modOrig"

"== csc -> $modId payload (common + mod sources, ver=$modVer, author=$modAuthor) =="
$commonSrc = Get-ChildItem -LiteralPath (Join-Path $common 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
$modSrc = Get-ChildItem -LiteralPath $payloadSrc -Filter '*.cs' | ForEach-Object { $_.FullName }
if ($modSrc.Count -eq 0) { throw "未找到任何 C# 源文件: $payloadSrc" }

$asmInfoPath = Join-Path $env:TEMP ("WuxiaAsmInfo-" + [guid]::NewGuid().ToString('N').Substring(0, 8) + ".g.cs")
$asmInfoCs = @"
using System.Reflection;
[assembly: AssemblyTitle("$(Esc-Cs $modId)")]
[assembly: AssemblyProduct("WuXiaMods")]
[assembly: AssemblyCompany("$(Esc-Cs $modAuthor)")]
[assembly: AssemblyVersion("$asmVerNum")]
[assembly: AssemblyFileVersion("$asmVerNum")]
[assembly: AssemblyInformationalVersion("$(Esc-Cs ($modVer + '+sdk.' + $modSdk + '.api.' + $modApi))")]
[assembly: AssemblyDescription("$(Esc-Cs $stampText)")]
"@
[System.IO.File]::WriteAllText($asmInfoPath, $asmInfoCs, (New-Object System.Text.UTF8Encoding($false)))

try {
  $sources = @($commonSrc) + @($modSrc) + @($asmInfoPath)
  Remove-Item -LiteralPath $out -ErrorAction SilentlyContinue
  & $csc /nologo /target:library "/out:$out" "/r:$managed\UnityEngine.dll" $sources
  if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $out)) { throw "负载编译失败: $modId" }
} finally {
  Remove-Item -LiteralPath $asmInfoPath -Force -ErrorAction SilentlyContinue
}
"built: $out"

if ($Deploy) {
  $gameMods = Join-Path $GameRoot 'Mods'
  $dstModDir = Join-Path $gameMods $modId
  $sameDir = [string]::Equals(
    [System.IO.Path]::GetFullPath($modDir).TrimEnd('\'),
    [System.IO.Path]::GetFullPath($dstModDir).TrimEnd('\'),
    [StringComparison]::OrdinalIgnoreCase
  )
  if (-not $sameDir) {
    $dstPayloadDir = Join-Path $dstModDir (Split-Path -Parent $relDll)
    New-Item -ItemType Directory -Force $dstPayloadDir | Out-Null
    Copy-Item -LiteralPath $out -Destination (Join-Path $dstModDir $relDll) -Force

    foreach ($single in @('modinfo.txt', 'config.schema.txt', 'events.txt')) {
      $sp = Join-Path $modDir $single
      if (Test-Path -LiteralPath $sp -PathType Leaf) {
        Copy-Item -LiteralPath $sp -Destination (Join-Path $dstModDir $single) -Force
      }
    }
    foreach ($sub in @('assets', 'data')) {
      $sd = Join-Path $modDir $sub
      if (Test-Path -LiteralPath $sd -PathType Container) {
        $td = Join-Path $dstModDir $sub
        New-Item -ItemType Directory -Force $td | Out-Null
        Copy-Item -Path (Join-Path $sd '*') -Destination $td -Recurse -Force
      }
    }
    "deployed: $dstModDir (config.txt & logs preserved)"
  }
}
