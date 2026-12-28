<#
  Export-Release.ps1 - 维护者一键构建、离线回归、生成攻略并导出 Release 安装包。

  产出：
    * dist\WuXiaMods-v<Version>-Release.zip
    * dist\WuXiaMods-v<Version>-Release.zip.sha256

  包内白名单结构：
    一键安装.bat / 一键卸载还原.bat / 侠客风云传全攻略手册.html / 使用说明.txt / LICENSE
    docs\guides\*.md
    installer\Install-Release.ps1, Resolve-GameRoot.ps1
    payload\Mod.dll, Shim.dll, Mods\mods.txt, Mods\<16个内置Mod运行时文件>

  安全卡点断言（任一项失败立即中止）：
    * 0 个 *.cs 源码
    * 0 个游戏原版二进制（ModHook.dll / Mod.dll.original / Assembly-CSharp.dll / UnityEngine.dll）
    * 0 个运行态日志/配置（logs/ / shots/ / config.txt / manager.txt / hotkeys.txt / *.pdb / *.exe）
    * 0 处开发者本机路径或私有工具引用

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Export-Release.ps1 -Version 1.0.0
#>
param(
  [string]$Version = '',
  [string]$RepoRoot = '',
  [string]$GameRoot = '',
  [string]$OutDir = '',
  [string]$BreakingNotes = '',
  [switch]$SkipBuild,
  [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$common = Split-Path -Parent $PSScriptRoot
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $RepoRoot

if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $RepoRoot 'dist' }
$OutDir = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force $OutDir | Out-Null

$manifestPath = Join-Path $RepoRoot 'mods.txt'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
  throw "未找到清单: $manifestPath"
}

$verFile = Join-Path $common 'version.txt'
$fwKv = @{}
if (Test-Path -LiteralPath $verFile -PathType Leaf) {
  foreach ($raw in [System.IO.File]::ReadAllLines($verFile, [System.Text.Encoding]::UTF8)) {
    $t = $raw.Trim(); if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
    $eq = $t.IndexOf('='); if ($eq -le 0) { continue }
    $fwKv[$t.Substring(0, $eq).Trim().ToLowerInvariant()] = $t.Substring($eq + 1).Trim()
  }
}
$fwVer    = if ($fwKv.ContainsKey('framework_version')) { $fwKv['framework_version'] } else { '1.0.0' }
$fwApi    = if ($fwKv.ContainsKey('api_version')) { [int]$fwKv['api_version'] } else { 1 }
$fwMinApi = if ($fwKv.ContainsKey('min_supported_api')) { [int]$fwKv['min_supported_api'] } else { 1 }
$fwGame   = if ($fwKv.ContainsKey('game_version')) { $fwKv['game_version'] } else { '1.0.3.1' }
$fwRepo   = if ($fwKv.ContainsKey('repo')) { $fwKv['repo'] } else { 'windyziheng/WuXiaMods' }
if ([string]::IsNullOrWhiteSpace($Version)) { $Version = $fwVer }
elseif ($Version -ne $fwVer) {
  throw "传入的 -Version ($Version) 与 Common\version.txt 中的 framework_version ($fwVer) 不一致；请先同步更新 Common\version.txt。"
}

$entries = @()
foreach ($raw in Get-Content -LiteralPath $manifestPath -Encoding UTF8) {
  $line = $raw.Trim()
  if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
  $p = $line.Split('|')
  if ($p.Count -eq 3 -and $p[0].Trim().Length -gt 0) {
    $entries += ,@($p[0].Trim(), $p[1].Trim().Replace('/', '\'), $p[2].Trim())
  }
}
if ($entries.Count -eq 0) { throw 'mods.txt 清单为空' }

# ── 1. 全量编译（不安装到开发者主机） ──────────────────────
if (-not $SkipBuild) {
  '== [1/5] 全量编译 16 个 Mod 负载与原生入口 =='
  & (Join-Path $common 'build-all.ps1') -NoInstall -RepoRoot $RepoRoot -GameRoot $GameRoot
  if ($LASTEXITCODE -ne 0) { throw 'build-all 失败' }
  & (Join-Path $common 'build-entry.ps1') -NoInstall -Tools -RepoRoot $RepoRoot -GameRoot $GameRoot
  if ($LASTEXITCODE -ne 0) { throw 'build-entry -Tools 失败' }
}

# ── 2. 离线契约回归检验 ──────────────────────────────────────
if (-not $SkipTests) {
  '== [2/5] 运行全套离线契约测试 =='
  & (Join-Path $PSScriptRoot 'Test-Manager.ps1') -RepoRoot $RepoRoot -GameRoot $GameRoot
  if ($LASTEXITCODE -ne 0) { throw 'Test-Manager 失败' }

  & (Join-Path $PSScriptRoot 'Test-DataMod.ps1') -SkipReal -GameRoot $GameRoot
  if ($LASTEXITCODE -ne 0) { throw 'Test-DataMod 失败' }

  & (Join-Path $PSScriptRoot 'Test-Isolation.ps1') -RepoRoot $RepoRoot
  if ($LASTEXITCODE -ne 0) { throw 'Test-Isolation 失败' }

  & (Join-Path $PSScriptRoot 'Test-ModMeta.ps1') -RepoRoot $RepoRoot
  if ($LASTEXITCODE -ne 0) { throw 'Test-ModMeta 失败' }

  & (Join-Path $PSScriptRoot 'Test-Docs.ps1') -RepoRoot $RepoRoot
  if ($LASTEXITCODE -ne 0) { throw 'Test-Docs 失败' }

  $neutral = Join-Path $env:TEMP ('wuxia-reltest-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
  New-Item -ItemType Directory -Force $neutral | Out-Null
  $prevManaged = $env:WUXIA_MANAGED_DIR
  try {
    # TestManifest 在模拟 root (仅复制 mods.txt + modinfo.txt) 运行
    $tmExe = Join-Path $common 'build\TestManifest.exe'
    $shimDll = Join-Path $common 'build\Shim.dll'
    Copy-Item -LiteralPath $tmExe -Destination (Join-Path $neutral 'TestManifest.exe') -Force
    Copy-Item -LiteralPath $shimDll -Destination (Join-Path $neutral 'Shim.dll') -Force
    $mockRoot = Join-Path $neutral 'mockroot'
    New-Item -ItemType Directory -Force (Join-Path $mockRoot 'Mods') | Out-Null
    Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $mockRoot 'Mods\mods.txt') -Force
    foreach ($e in $entries) {
      $mi = Join-Path $RepoRoot ($e[0] + '\modinfo.txt')
      if (Test-Path -LiteralPath $mi) {
        $md = Join-Path $mockRoot ('Mods\' + $e[0])
        New-Item -ItemType Directory -Force $md | Out-Null
        Copy-Item -LiteralPath $mi -Destination (Join-Path $md 'modinfo.txt') -Force
      }
    }
    & (Join-Path $neutral 'TestManifest.exe') $mockRoot | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'TestManifest 校验失败' }

    # TestPayloads 校验全部 16 个内置负载
    $tpExe = Join-Path $common 'build\TestPayloads.exe'
    Copy-Item -LiteralPath $tpExe -Destination (Join-Path $neutral 'TestPayloads.exe') -Force
    $env:WUXIA_MANAGED_DIR = Join-Path $GameRoot 'wuxia_Data\Managed'
    $tpArgs = @()
    foreach ($e in $entries) {
      $dll = Join-Path $RepoRoot $e[1]
      if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw "缺少编译产物 DLL: $dll" }
      $tpArgs += $dll; $tpArgs += $e[2]
    }
    & (Join-Path $neutral 'TestPayloads.exe') @tpArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'TestPayloads 校验失败' }
  } finally {
    $env:WUXIA_MANAGED_DIR = $prevManaged
    Remove-Item -LiteralPath $neutral -Recurse -Force -ErrorAction SilentlyContinue
  }
}

# ── 3. 白名单装配打包临时目录 ────────────────────────────────
'== [3/5] 装配白名单 Release 目录结构 =='
$stage = Join-Path $env:TEMP ('wuxia-release-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force $stage | Out-Null

try {
  # 根级入口与说明书
  foreach ($rf in @('一键安装.bat', '一键卸载还原.bat', '使用说明.txt')) {
    Copy-Item -LiteralPath (Join-Path $common ("release\$rf")) -Destination (Join-Path $stage $rf) -Force
  }
  $lic = Join-Path $RepoRoot 'LICENSE'
  if (Test-Path -LiteralPath $lic -PathType Leaf) {
    Copy-Item -LiteralPath $lic -Destination (Join-Path $stage 'LICENSE') -Force
  }

  # 生成离线全攻略 HTML 手册 & 拷贝原始 Markdown 备份
  $guideHtml = Join-Path $stage '侠客风云传全攻略手册.html'
  & (Join-Path $PSScriptRoot 'Build-Guides.ps1') -RepoRoot $RepoRoot -OutFile $guideHtml
  if (-not (Test-Path -LiteralPath $guideHtml -PathType Leaf)) {
    throw '离线攻略 HTML 生成失败'
  }
  $docsDst = Join-Path $stage 'docs'
  New-Item -ItemType Directory -Force $docsDst | Out-Null
  Copy-Item -Path (Join-Path $RepoRoot 'Common\docs\guides\*.md') -Destination $docsDst -Force

  # 安装器脚本
  $instDst = Join-Path $stage 'installer'
  New-Item -ItemType Directory -Force $instDst | Out-Null
  Copy-Item -LiteralPath (Join-Path $common 'release\Install-Release.ps1') -Destination (Join-Path $instDst 'Install-Release.ps1') -Force
  Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1') -Destination (Join-Path $instDst 'Resolve-GameRoot.ps1') -Force

  # 原生入口产物
  $payRoot = Join-Path $stage 'payload'
  New-Item -ItemType Directory -Force $payRoot | Out-Null
  Copy-Item -LiteralPath (Join-Path $common 'build\Mod.dll')  -Destination (Join-Path $payRoot 'Mod.dll')  -Force
  Copy-Item -LiteralPath (Join-Path $common 'build\Shim.dll') -Destination (Join-Path $payRoot 'Shim.dll') -Force

  # 16 个内置 Mod 运行资产白名单
  $modsPayRoot = Join-Path $payRoot 'Mods'
  New-Item -ItemType Directory -Force $modsPayRoot | Out-Null
  Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $modsPayRoot 'mods.txt') -Force
  if (Test-Path -LiteralPath $verFile -PathType Leaf) {
    Copy-Item -LiteralPath $verFile -Destination (Join-Path $modsPayRoot 'framework.txt') -Force
  }
  $manifestMods = New-Object System.Collections.Generic.List[object]

  foreach ($e in $entries) {
    $modName = $e[0]
    $srcMod = Join-Path $RepoRoot $modName
    $dstMod = Join-Path $modsPayRoot $modName
    New-Item -ItemType Directory -Force $dstMod | Out-Null

    $dllSrc = Join-Path $RepoRoot $e[1]
    $dllSub = Split-Path -Parent $e[1]
    $dllDstDir = Join-Path $modsPayRoot $dllSub
    New-Item -ItemType Directory -Force $dllDstDir | Out-Null
    Copy-Item -LiteralPath $dllSrc -Destination (Join-Path $modsPayRoot $e[1]) -Force

    foreach ($single in @('modinfo.txt', 'config.schema.txt', 'events.txt', 'README.md')) {
      $sp = Join-Path $srcMod $single
      if (Test-Path -LiteralPath $sp -PathType Leaf) {
        Copy-Item -LiteralPath $sp -Destination (Join-Path $dstMod $single) -Force
      }
    }
    foreach ($sub in @('assets', 'data')) {
      $sd = Join-Path $srcMod $sub
      if (Test-Path -LiteralPath $sd -PathType Container) {
        $td = Join-Path $dstMod $sub
        New-Item -ItemType Directory -Force $td | Out-Null
        Copy-Item -Path (Join-Path $sd '*') -Destination $td -Recurse -Force
      }
    }

    $miPath = Join-Path $srcMod 'modinfo.txt'
    $mkv = @{}
    if (Test-Path -LiteralPath $miPath -PathType Leaf) {
      foreach ($raw in [System.IO.File]::ReadAllLines($miPath, [System.Text.Encoding]::UTF8)) {
        $t = $raw.Trim(); if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
        $eq = $t.IndexOf('='); if ($eq -le 0) { continue }
        $mkv[$t.Substring(0, $eq).Trim().ToLowerInvariant()] = $t.Substring($eq + 1).Trim()
      }
    }
    $mApi = $fwApi
    $rawMApi = if ($mkv.ContainsKey('min_api')) { $mkv['min_api'] } elseif ($mkv.ContainsKey('api_version')) { $mkv['api_version'] } else { '' }
    if ($rawMApi) { [void][int]::TryParse($rawMApi, [ref]$mApi) }
    $manifestMods.Add([ordered]@{
      id            = $modName
      name          = if ($mkv.ContainsKey('name') -and $mkv['name']) { $mkv['name'] } else { $modName }
      version       = if ($mkv.ContainsKey('version') -and $mkv['version']) { $mkv['version'] } else { $Version }
      author        = if ($mkv.ContainsKey('author')) { $mkv['author'] } else { '' }
      contributors  = if ($mkv.ContainsKey('contributors')) { $mkv['contributors'] } else { '' }
      source_origin = if ($mkv.ContainsKey('source_origin') -and $mkv['source_origin']) { $mkv['source_origin'] } else { 'builtin' }
      kind          = if ($mkv.ContainsKey('kind') -and $mkv['kind']) { $mkv['kind'] } else { 'code' }
      min_api       = $mApi
    })
  }

  $zipName = "WuXiaMods-v$Version-Release.zip"
  $publishedUtc = [DateTime]::UtcNow.ToString('o')
  $relManifestObj = [ordered]@{
    schema_version    = 1
    framework_version = $Version
    api_version       = $fwApi
    min_supported_api = $fwMinApi
    game_version      = $fwGame
    repo              = $fwRepo
    release_asset     = $zipName
    sha256_asset      = "$zipName.sha256"
    release_sha256    = ''
    release_bytes     = 0
    published_utc     = $publishedUtc
    breaking_notes    = $BreakingNotes
    mods              = $manifestMods.ToArray()
  }
  [System.IO.File]::WriteAllText((Join-Path $modsPayRoot 'release-manifest.json'), ($relManifestObj | ConvertTo-Json -Depth 4) + "`r`n", $utf8NoBom)

  # ── 4. 出包安全与完整性审计断言 ────────────────────────────
  '== [4/5] 执行出包安全与完整性审计 =='
  $allFiles = Get-ChildItem -LiteralPath $stage -Recurse -File
  $allDirs  = Get-ChildItem -LiteralPath $stage -Recurse -Directory

  $csFiles = @($allFiles | Where-Object { $_.Extension -eq '.cs' })
  if ($csFiles.Count -gt 0) { throw "审计失败：Release 包内不允许包含源码 *.cs ($($csFiles[0].FullName))" }

  $badNames = @('ModHook.dll', 'Mod.dll.original', 'Mod.dll.original.sha256', 'Assembly-CSharp.dll', 'UnityEngine.dll', 'config.txt', 'manager.txt', 'hotkeys.txt', '.wuxia-author.json')
  $badExts  = @('.pdb', '.exe', '.ilk', '.old', '.next', '.log')
  foreach ($f in $allFiles) {
    if ($badNames -contains $f.Name) { throw "审计失败：禁止出现运行态/原版文件 $($f.FullName)" }
    if ($badExts  -contains $f.Extension.ToLowerInvariant()) { throw "审计失败：禁止出现文件类型 $($f.FullName)" }
  }
  $badDirs = @('logs', 'shots', 'Library', 'backup', 'analysis', 'reverse', 'src', 'acl-recovery', '.updater')
  foreach ($d in $allDirs) {
    if ($badDirs -contains $d.Name) { throw "审计失败：禁止出现目录 $($d.FullName)" }
  }

  $textFiles = $allFiles | Where-Object { $_.Extension -in @('.ps1','.bat','.txt','.md','.html','.tsv','.json') }
  $auditPat = '(?i)(?:[A-Z]:\\SteamLibrary\\|[A-Z]:\\Download\\|C:\\Users\\(?!\.\.\.|<)[A-Za-z0-9_.-]+\\|WuxiaPrivate|\byuque\b)'
  $leakHits = $textFiles | Select-String -Pattern $auditPat -SimpleMatch:$false
  if ($leakHits) {
    $first = $leakHits | Select-Object -First 1
    throw "审计失败：发现硬编码本机路径或私有引用 $($first.Path):$($first.LineNumber)"
  }

  foreach ($e in $entries) {
    $dllCheck = Join-Path $modsPayRoot $e[1]
    $miCheck  = Join-Path $modsPayRoot ($e[0] + '\modinfo.txt')
    if (-not (Test-Path -LiteralPath $dllCheck -PathType Leaf)) { throw "审计失败：缺少负载 $dllCheck" }
    if (-not (Test-Path -LiteralPath $miCheck  -PathType Leaf)) { throw "审计失败：缺少 modinfo $miCheck" }
  }
  $codexTsv = @(Get-ChildItem -LiteralPath (Join-Path $modsPayRoot 'WuxiaCodex\data') -Filter '*.tsv' -File).Count
  $mapTsv   = @(Get-ChildItem -LiteralPath (Join-Path $modsPayRoot 'WuxiaMap\data') -Filter '*.tsv' -File).Count
  $mgrPng   = @(Get-ChildItem -LiteralPath (Join-Path $modsPayRoot 'ModManager\assets') -Filter '*.png' -File).Count
  $wpEvt    = Test-Path -LiteralPath (Join-Path $modsPayRoot 'WanderPicker\events.txt') -PathType Leaf
  if ($codexTsv -lt 20 -or $mapTsv -lt 5 -or $mgrPng -lt 2 -or -not $wpEvt) {
    throw "审计失败：数据资产不完整 (WuxiaCodex=$codexTsv, WuxiaMap=$mapTsv, ModManagerAssets=$mgrPng, WanderPickerEvents=$wpEvt)"
  }
  Write-Host "  审计通过: $($entries.Count) Mods, WuxiaCodex=$codexTsv tsv, WuxiaMap=$mapTsv tsv, 0 *.cs, 0 leaks" -ForegroundColor Green

  # ── 5. 打包压缩、SHA-256 与 GitHub Release 清单 ─────────────
  '== [5/5] 打包 Zip、SHA-256 与 WuXiaMods-manifest.json =='
  $zipPath = Join-Path $OutDir $zipName
  $shaPath = "$zipPath.sha256"
  $distManifestPath = Join-Path $OutDir 'WuXiaMods-manifest.json'
  Remove-Item -LiteralPath $zipPath, $shaPath, $distManifestPath -ErrorAction SilentlyContinue

  [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $false)
  $hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLower()
  $zipBytes = (Get-Item -LiteralPath $zipPath).Length
  [System.IO.File]::WriteAllText($shaPath, "$hash *$zipName`r`n", $utf8NoBom)

  $relManifestObj.release_sha256 = $hash
  $relManifestObj.release_bytes = $zipBytes
  [System.IO.File]::WriteAllText($distManifestPath, ($relManifestObj | ConvertTo-Json -Depth 4) + "`r`n", $utf8NoBom)

  $mb = [Math]::Round($zipBytes / 1048576.0, 2)
  Write-Host ''
  Write-Host "OK: 发布包已导出 -> $zipPath (${mb} MB)" -ForegroundColor Green
  Write-Host "    SHA-256      -> $hash"
  Write-Host "    校验文件     -> $shaPath"
  Write-Host "    更新清单     -> $distManifestPath"
} finally {
  Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
