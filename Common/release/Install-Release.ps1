<#
  Install-Release.ps1 - 面向普通玩家的《侠客风云传》WuXiaMods 一键安装 / 升级 / 卸载 / 校验器。

  核心保证：
    * 原版游戏零破坏：首次安装自动校验并逐字节备份原版 Mod.dll 为 ModHook.dll 与
      Mods\Common\backup\Mod.dll.original，卸载 100% 精确还原。
    * 覆盖升级保配置：更新全部 16 个内置 Mod 运行产物时，严格保留玩家既有的
      config.txt、hotkeys.txt、manager.txt、Mods\Library 数据 Mod 以及已导入的三方 Mod。
    * 增量合并 mods.txt：不打乱玩家既有排序，仅补入新版本新增的内置 Mod。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Release.ps1 -Action Install
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Release.ps1 -Action Uninstall
    powershell -NoProfile -ExecutionPolicy Bypass -File installer\Install-Release.ps1 -Action Verify
#>
param(
  [ValidateSet('Install', 'Uninstall', 'Verify')]
  [string]$Action = 'Install',
  [string]$GameRoot = '',
  [switch]$AllowCustomOriginal,
  [switch]$NonInteractive
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$releaseRoot = Split-Path -Parent $PSScriptRoot
$payloadRoot = Join-Path $releaseRoot 'payload'
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')

$SteamOriginalHash = 'a7b8afa5edcb953e6d7c47cac70ae93bda71cde2343455bd1dcc4dfe9b6b8e7f'

function Get-Sha256($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLower() }

function Test-IsOurModDll($p, $buildModPath) {
  if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $false }
  if ($buildModPath -and (Test-Path -LiteralPath $buildModPath -PathType Leaf) -and ((Get-Sha256 $p) -eq (Get-Sha256 $buildModPath))) {
    return $true
  }
  try {
    $bytes = [System.IO.File]::ReadAllBytes($p)
    if ($bytes.Length -lt 65536) {
      $ascii = [System.Text.Encoding]::ASCII.GetString($bytes)
      if ($ascii.Contains('Shim.dll') -or $ascii.Contains('Shim.Entry')) { return $true }
    }
  } catch { }
  return $false
}

function Install-LockedSafe($src, $dst) {
  if (-not (Test-Path -LiteralPath $src -PathType Leaf)) { throw "安装包文件缺失: $src" }
  New-Item -ItemType Directory -Force (Split-Path -Parent $dst) | Out-Null
  try {
    Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
  } catch {
    $aside = "$dst.old"
    if (Test-Path -LiteralPath $aside) { Remove-Item -LiteralPath $aside -Force -ErrorAction SilentlyContinue }
    try {
      if (Test-Path -LiteralPath $dst -PathType Leaf) {
        Rename-Item -LiteralPath $dst -NewName (Split-Path $aside -Leaf) -ErrorAction Stop
      }
      Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
      Write-Host "  [提示] 检测到游戏正在运行，旧文件已换名为 $(Split-Path $aside -Leaf)，重启游戏后生效。" -ForegroundColor Yellow
    } catch {
      Copy-Item -LiteralPath $src -Destination "$dst.next" -Force -ErrorAction Stop
      Write-Host "  [提示] 检测到文件被锁定，已写入 $(Split-Path "$dst.next" -Leaf)，重启游戏后生效。" -ForegroundColor Yellow
    }
  }
}

function Resolve-TargetGameDir {
  param([string]$Explicit)
  if (-not [string]::IsNullOrWhiteSpace($Explicit)) {
    return Resolve-WuxiaGameRoot -GameRoot $Explicit -Interactive:(-not $NonInteractive)
  }
  $detected = $null
  try { $detected = Resolve-WuxiaGameRoot } catch { }
  if ($detected) {
    if (-not $NonInteractive) {
      Write-Host ''
      Write-Host "自动检测到《侠客风云传》游戏目录：$detected" -ForegroundColor Cyan
      $ans = Read-Host '按 [Enter] 直接使用该目录，或输入 N 手动选择文件夹'
      if ($ans -match '^[Nn]') {
        $picked = Invoke-WuxiaFolderPicker -Description '请选择《侠客风云传》游戏根目录（包含 wuxia.exe 的文件夹）'
        if ([string]::IsNullOrWhiteSpace($picked)) { throw '已取消操作。' }
        return Resolve-WuxiaGameRoot -GameRoot $picked
      }
    }
    return $detected
  }
  if ($NonInteractive) {
    throw '未能自动探测《侠客风云传》目录，请通过 -GameRoot 参数指定。'
  }
  Write-Host '未能自动探测游戏目录，请在弹出的窗口中选择游戏文件夹（含 wuxia.exe）…' -ForegroundColor Yellow
  return Resolve-WuxiaGameRoot -Interactive
}

$GameRoot = Resolve-TargetGameDir -Explicit $GameRoot
$common    = Join-Path $GameRoot 'Mods\Common'
$live      = Join-Path $GameRoot 'Mod.dll'
$shim      = Join-Path $GameRoot 'Shim.dll'
$hook      = Join-Path $GameRoot 'ModHook.dll'
$backup    = Join-Path $common 'backup\Mod.dll.original'
$shaRecord = Join-Path $common 'backup\Mod.dll.original.sha256'
$pkgMod    = Join-Path $payloadRoot 'Mod.dll'
$pkgShim   = Join-Path $payloadRoot 'Shim.dll'

function Get-ExpectedHash {
  if (Test-Path -LiteralPath $shaRecord -PathType Leaf) {
    $h = (Get-Content -LiteralPath $shaRecord -Raw -Encoding UTF8).Trim().ToLower()
    if ($h -match '^[0-9a-f]{64}$') { return $h }
  }
  return $SteamOriginalHash
}

if ($Action -eq 'Verify') {
  $exp = Get-ExpectedHash
  Write-Host "游戏目录: $GameRoot" -ForegroundColor Cyan
  foreach ($p in @($live, $shim, $hook, $backup)) {
    if (Test-Path -LiteralPath $p -PathType Leaf) {
      $h = Get-Sha256 $p
      $tag = if ($h -eq $exp) { '原版 Hook' } elseif (Test-IsOurModDll $p $pkgMod) { '框架入口壳' } else { '框架引导' }
      "  {0,-18} {1,8} bytes  {2,-10} {3}" -f (Split-Path $p -Leaf), (Get-Item -LiteralPath $p).Length, $tag, $h.Substring(0, 12)
    } else {
      "  {0,-18} (未安装)" -f (Split-Path $p -Leaf)
    }
  }
  return
}

if ($Action -eq 'Uninstall') {
  Write-Host ''
  Write-Host "正在卸载 WuXiaMods 框架并还原原版入口 ($GameRoot)..." -ForegroundColor Yellow
  $exp = Get-ExpectedHash
  $src = if (Test-Path -LiteralPath $hook -PathType Leaf) { $hook } elseif (Test-Path -LiteralPath $backup -PathType Leaf) { $backup } else { throw '找不到原版 ModHook.dll 或 Mod.dll.original，无法安全还原。' }
  $actHash = Get-Sha256 $src
  if ($actHash -ne $exp) {
    throw "原版备份哈希校验失败 (实际=$actHash, 期望=$exp)，已中止还原以免损坏游戏。"
  }
  Install-LockedSafe $src $live
  foreach ($rm in @($shim, "$live.old", $hook)) {
    if (Test-Path -LiteralPath $rm) {
      try { Remove-Item -LiteralPath $rm -Force -ErrorAction Stop }
      catch { Write-Host "  [提示] $rm 正被占用，退出游戏后可手动删除。" -ForegroundColor Yellow }
    }
  }
  Write-Host ''
  Write-Host '[完成] 已逐字节还原游戏原版 Mod.dll！个人配置、已装三方 Mod 与存档未改动。' -ForegroundColor Green
  return
}

# ---- Install ----
Write-Host ''
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '  WuXiaMods 《侠客风云传》Mod 框架 · 一键安装' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host "  游戏目录 : $GameRoot"

$running = Get-Process -Name 'wuxia' -ErrorAction SilentlyContinue
if ($running) {
  Write-Host '  [提醒] 检测到《侠客风云传》正在运行，将采用安全换名模式，安装完成后请通过 Steam 重启游戏。' -ForegroundColor Yellow
}

if (-not (Test-Path -LiteralPath $pkgMod -PathType Leaf) -or -not (Test-Path -LiteralPath $pkgShim -PathType Leaf)) {
  throw "安装包不完整：缺少 payload\Mod.dll 或 payload\Shim.dll"
}

$expHash = Get-ExpectedHash
if (-not (Test-Path -LiteralPath $backup -PathType Leaf)) {
  $seed = $null
  $seedHash = $SteamOriginalHash
  if ((Test-Path -LiteralPath $hook -PathType Leaf) -and -not (Test-IsOurModDll $hook $pkgMod)) {
    $hh = Get-Sha256 $hook
    if ($hh -eq $expHash -or $AllowCustomOriginal) {
      $seed = $hook; $seedHash = $hh
    } elseif (-not $NonInteractive) {
      Write-Host "[提示] 发现现有 ModHook.dll 与 Steam v1.0.3.1 哈希不同 ($hh)。" -ForegroundColor Yellow
      $ans = Read-Host '若确认这是你的正版原版 Hook，请输入 Y 备份继续，其他键中止'
      if ($ans -match '^[Yy]') { $seed = $hook; $seedHash = $hh }
    }
  } elseif ((Test-Path -LiteralPath $live -PathType Leaf) -and -not (Test-IsOurModDll $live $pkgMod)) {
    $lh = Get-Sha256 $live
    if ($lh -eq $SteamOriginalHash) {
      $seed = $live; $seedHash = $lh
    } else {
      $msg = "检测到当前游戏 Mod.dll ($lh) 与 Steam v1.0.3.1 原版不同（可能是 WeGame/凤凰等其他正版渠道）。"
      if ($AllowCustomOriginal) {
        Write-Host "[兼容备份] $msg" -ForegroundColor Yellow
        $seed = $live; $seedHash = $lh
      } elseif (-not $NonInteractive) {
        Write-Host "[提示] $msg" -ForegroundColor Yellow
        $ans = Read-Host '确认这是未改动过的正版 Mod.dll 吗？输入 Y 备份并安装，其他键取消'
        if ($ans -match '^[Yy]') { $seed = $live; $seedHash = $lh }
      } else {
        throw $msg
      }
    }
  }
  if (-not $seed) {
    throw "未找到未修改的游戏原版 Mod.dll 或 ModHook.dll，无法安全备份，安装已中止。"
  }
  New-Item -ItemType Directory -Force (Split-Path -Parent $backup) | Out-Null
  Copy-Item -LiteralPath $seed -Destination $backup -Force
  Set-Content -LiteralPath $shaRecord -Value $seedHash -Encoding UTF8
  $expHash = $seedHash
  Write-Host "  [1/3] 已备份游戏原版 Hook -> Mods\Common\backup\Mod.dll.original" -ForegroundColor Gray
}

if ((Get-Sha256 $backup) -ne $expHash) {
  throw "原版备份校验失败，拒绝覆盖游戏目录！"
}
if (-not (Test-Path -LiteralPath $hook -PathType Leaf)) {
  Copy-Item -LiteralPath $backup -Destination $hook -Force
} elseif ((Get-Sha256 $hook) -ne $expHash) {
  throw "ModHook.dll 与备份原版不符，拒绝覆盖！"
}

Install-LockedSafe $pkgMod $live
Install-LockedSafe $pkgShim $shim
Write-Host '  [2/3] 已安装共用引导入口（Mod.dll + Shim.dll）' -ForegroundColor Gray

# 增量部署 Mods\<Mod>（绝不覆盖玩家既有 config.txt / hotkeys.txt / manager.txt / Library / 三方 Mod）
$srcModsRoot = Join-Path $payloadRoot 'Mods'
$dstModsRoot = Join-Path $GameRoot 'Mods'
New-Item -ItemType Directory -Force $dstModsRoot | Out-Null

foreach ($metaFile in @('framework.txt', 'release-manifest.json')) {
  $mp = Join-Path $srcModsRoot $metaFile
  if (Test-Path -LiteralPath $mp -PathType Leaf) {
    Copy-Item -LiteralPath $mp -Destination (Join-Path $dstModsRoot $metaFile) -Force
  }
}

$modCount = 0
Get-ChildItem -LiteralPath $srcModsRoot -Directory | ForEach-Object {
  $modName = $_.Name
  $srcDir = $_.FullName
  $dstDir = Join-Path $dstModsRoot $modName
  New-Item -ItemType Directory -Force $dstDir | Out-Null

  $spay = Join-Path $srcDir 'payload'
  if (Test-Path -LiteralPath $spay -PathType Container) {
    $tpay = Join-Path $dstDir 'payload'
    New-Item -ItemType Directory -Force $tpay | Out-Null
    Get-ChildItem -LiteralPath $spay -File | ForEach-Object {
      Install-LockedSafe $_.FullName (Join-Path $tpay $_.Name)
    }
  }
  foreach ($sub in @('data', 'assets')) {
    $sd = Join-Path $srcDir $sub
    if (Test-Path -LiteralPath $sd -PathType Container) {
      $td = Join-Path $dstDir $sub
      New-Item -ItemType Directory -Force $td | Out-Null
      Copy-Item -Path (Join-Path $sd '*') -Destination $td -Recurse -Force
    }
  }
  foreach ($single in @('modinfo.txt', 'config.schema.txt', 'events.txt', 'README.md')) {
    $sp = Join-Path $srcDir $single
    if (Test-Path -LiteralPath $sp -PathType Leaf) {
      Copy-Item -LiteralPath $sp -Destination (Join-Path $dstDir $single) -Force
    }
  }
  $modCount++
}

# 增量合并 mods.txt（保排序、保三方、仅追加新内置）
$srcManifest = Join-Path $srcModsRoot 'mods.txt'
$dstManifest = Join-Path $dstModsRoot 'mods.txt'
if (-not (Test-Path -LiteralPath $dstManifest -PathType Leaf)) {
  Copy-Item -LiteralPath $srcManifest -Destination $dstManifest -Force
} else {
  $existingLines = [System.IO.File]::ReadAllLines($dstManifest, [System.Text.Encoding]::UTF8)
  $have = New-Object System.Collections.Generic.HashSet[string] ([StringComparer]::OrdinalIgnoreCase)
  foreach ($raw in $existingLines) {
    $t = $raw.Trim()
    if ($t.Length -eq 0 -or $t[0] -eq '#') { continue }
    $ps = $t.Split('|')
    if ($ps.Count -eq 3) { [void]$have.Add($ps[0].Trim()) }
  }
  $added = New-Object System.Collections.Generic.List[string]
  foreach ($raw in ([System.IO.File]::ReadAllLines($srcManifest, [System.Text.Encoding]::UTF8))) {
    $t = $raw.Trim()
    if ($t.Length -eq 0 -or $t[0] -eq '#') { continue }
    $ps = $t.Split('|')
    if ($ps.Count -eq 3 -and $have.Add($ps[0].Trim())) {
      [void]$added.Add($t)
    }
  }
  if ($added.Count -gt 0) {
    $merged = New-Object System.Collections.Generic.List[string]
    $merged.AddRange($existingLines)
    foreach ($al in $added) { [void]$merged.Add($al) }
    [System.IO.File]::WriteAllLines($dstManifest, $merged.ToArray(), (New-Object System.Text.UTF8Encoding($false)))
  }
}

Write-Host "  [3/3] 已部署/更新 $modCount 个内置 Mod（既有配置、快捷键、数据包与三方 Mod 均已保留）" -ForegroundColor Gray
Write-Host ''
Write-Host '[安装完成] 请务必通过 Steam 启动《侠客风云传》！' -ForegroundColor Green
Write-Host '  * 按 F9  ：打开 Mod 管理器（启停各 Mod / 修改参数 / 导入三方 Mod）'
Write-Host '  * 按 F11 ：打开快捷键统一管理中心（支持多键组合，撞键自动互换）'
Write-Host '  * 按 F1  ：在 F9 启用「武林通鉴」后，按 F1 查看实时攻略与存档收集进度'
Write-Host '  * 双击同目录「侠客风云传全攻略手册.html」可随时离线查阅十章全攻略并全文搜索'
Write-Host ''
