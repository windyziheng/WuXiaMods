<#
  Pack-Mod.ps1 - 将任意代码 / 数据 / 混合 Mod 目录白名单打包为可分发的 .wuxiamod.zip。

  仅打入运行时文件（payload\*.dll、modinfo.txt、config.schema.txt、events.txt、
  data\、assets\、data_overlay\、Mods\、Image\、README.md），自动剔除 src\、logs\、
  config.txt、*.ps1 与本地分析/临时文件；生成标准 DEFLATE zip，支持游戏内零依赖解压。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Pack-Mod.ps1 -ModPath Examples\HelloWuxia
#>
param(
  [Parameter(Mandatory = $true)][string]$ModPath,
  [string]$OutDir = '',
  [string]$Version = ''
)
$ErrorActionPreference = 'Stop'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$ModPath = [System.IO.Path]::GetFullPath($ModPath).TrimEnd('\', '/')
if (-not (Test-Path -LiteralPath $ModPath -PathType Container)) { throw "Mod 目录不存在: $ModPath" }

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
& (Join-Path $PSScriptRoot 'Test-ModMeta.ps1') -RepoRoot $repoRoot -ModPath $ModPath
if ($LASTEXITCODE -ne 0) { throw "打包中止：modinfo.txt 未通过元数据守卫校验 ($ModPath)" }

$fwVer = '1.0.0'; $fwApi = '1'; $fwGame = '1.0.3.1'
$verFile = Join-Path $repoRoot 'Common\version.txt'
if (Test-Path -LiteralPath $verFile -PathType Leaf) {
  foreach ($raw in [System.IO.File]::ReadAllLines($verFile, [System.Text.Encoding]::UTF8)) {
    $t = $raw.Trim(); if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
    $eq = $t.IndexOf('='); if ($eq -le 0) { continue }
    $k = $t.Substring(0, $eq).Trim().ToLowerInvariant(); $v = $t.Substring($eq + 1).Trim()
    if ($k -eq 'framework_version' -and $v) { $fwVer = $v }
    elseif ($k -eq 'api_version' -and $v) { $fwApi = $v }
    elseif ($k -eq 'game_version' -and $v) { $fwGame = $v }
  }
}

$modId = Split-Path -Leaf $ModPath
$ver = $Version
$infoPath = Join-Path $ModPath 'modinfo.txt'
if (Test-Path -LiteralPath $infoPath -PathType Leaf) {
  foreach ($raw in Get-Content -LiteralPath $infoPath -Encoding UTF8) {
    $line = $raw.Trim()
    if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
    $eq = $line.IndexOf('=')
    if ($eq -le 0) { continue }
    $k = $line.Substring(0, $eq).Trim().ToLowerInvariant()
    $v = $line.Substring($eq + 1).Trim()
    if ($k -eq 'id' -and $v) { $modId = $v }
    elseif ($k -eq 'version' -and $v -and -not $ver) { $ver = $v }
  }
}
if (-not $ver) { $ver = '1.0.0' }

if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $ModPath 'dist' }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force $OutDir | Out-Null

$zipName = "$modId-v$ver.wuxiamod.zip"
$zipPath = Join-Path $OutDir $zipName
Remove-Item -LiteralPath $zipPath -ErrorAction SilentlyContinue

$stage = Join-Path $env:TEMP ('wuxia-pack-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $stage | Out-Null
try {
  $copied = 0
  foreach ($single in @('modinfo.txt', 'config.schema.txt', 'events.txt', 'README.md')) {
    $sp = Join-Path $ModPath $single
    if (Test-Path -LiteralPath $sp -PathType Leaf) {
      Copy-Item -LiteralPath $sp -Destination (Join-Path $stage $single) -Force
      $copied++
    }
  }
  foreach ($sub in @('payload', 'data', 'assets', 'data_overlay', 'Mods', 'Image')) {
    $sd = Join-Path $ModPath $sub
    if (Test-Path -LiteralPath $sd -PathType Container) {
      $td = Join-Path $stage $sub
      New-Item -ItemType Directory -Force $td | Out-Null
      Copy-Item -Path (Join-Path $sd '*') -Destination $td -Recurse -Force
      $copied++
    }
  }
  # 支持纯文本表扁平数据包
  Get-ChildItem -LiteralPath $ModPath -Filter '*.txt' -File -ErrorAction SilentlyContinue | ForEach-Object {
    if ($_.Name -notin @('config.txt','cmd.txt','mode.txt','modinfo.txt','config.schema.txt','events.txt')) {
      Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $stage $_.Name) -Force
      $copied++
    }
  }

  # 清理多余临时文件（如 .old / .next / .gitkeep / logs）
  Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object {
    $_.Extension -in @('.old','.next','.log','.pdb','.cs') -or $_.Name -eq 'config.txt'
  } | Remove-Item -Force -ErrorAction SilentlyContinue

  if ($copied -eq 0) { throw "未在 $ModPath 中发现可打包的 Mod 运行时文件" }

  # 确保打包副本含当前 sdk_version / min_api 基准（不篡改作者已手填的声明）
  $stagedInfo = Join-Path $stage 'modinfo.txt'
  if (Test-Path -LiteralPath $stagedInfo -PathType Leaf) {
    $rawInfo = [System.IO.File]::ReadAllText($stagedInfo, [System.Text.Encoding]::UTF8)
    $addLines = New-Object System.Collections.Generic.List[string]
    if ($rawInfo -notmatch '(?m)^(min_api|api_version)\s*=') { [void]$addLines.Add("min_api=$fwApi") }
    if ($rawInfo -notmatch '(?m)^sdk_version\s*=') { [void]$addLines.Add("sdk_version=$fwVer") }
    if ($rawInfo -notmatch '(?m)^game_version\s*=') { [void]$addLines.Add("game_version=$fwGame") }
    if ($addLines.Count -gt 0) {
      $sep = if ($rawInfo.EndsWith("`n")) { '' } else { "`r`n" }
      [System.IO.File]::WriteAllText($stagedInfo, $rawInfo + $sep + ($addLines.ToArray() -join "`r`n") + "`r`n", $utf8NoBom)
    }
  }

  [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
  $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLower()
  [System.IO.File]::WriteAllText("$zipPath.sha256", "$hash *$zipName`r`n", $utf8NoBom)
  $len = (Get-Item -LiteralPath $zipPath).Length
  Write-Host "OK: 已打包分发包 -> $zipPath ($len bytes, sha256=$($hash.Substring(0,12)))" -ForegroundColor Green
} finally {
  Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
