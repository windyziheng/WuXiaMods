<#
  Install-ModDll.ps1 - 可逆、零破坏安装共用原生入口（Mod.dll + Shim.dll）。

  原则：
    * 永不损坏游戏原文件；原版 Mod.dll 逐字节保存为 ModHook.dll 与
      Mods\Common\backup\Mod.dll.original 并登记 SHA-256，运行期链式调用。
    * 仅新增两个入口文件（Mod.dll 导出壳 + Shim.dll 托管引导）。
    * 卸载严格校验并逐字节还原原版 Mod.dll，清理框架追加文件。
    * 游戏运行中被锁时支持无损改名替换，重启（需经 Steam 启动）即生效。

  用法：
    Install-ModDll.ps1 -Action Install [-GameRoot ...] [-BuildDir ...]
    Install-ModDll.ps1 -Action Uninstall [-GameRoot ...]
    Install-ModDll.ps1 -Action Verify [-GameRoot ...]
#>
param(
  [ValidateSet('Install', 'Uninstall', 'Verify')]
  [string]$Action = 'Install',
  [string]$GameRoot = '',
  [string]$BuildDir = '',
  [switch]$AllowCustomOriginal,
  [switch]$Interactive
)

$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$resolver = Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1'
if (-not (Test-Path -LiteralPath $resolver -PathType Leaf)) {
  $resolver = Join-Path (Split-Path -Parent $PSScriptRoot) 'installer\Resolve-GameRoot.ps1'
}
if (Test-Path -LiteralPath $resolver -PathType Leaf) {
  . $resolver
  $repoCandidate = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
  $GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoCandidate -Interactive:$Interactive
} elseif ([string]::IsNullOrWhiteSpace($GameRoot)) {
  throw '缺少 Resolve-GameRoot.ps1，且未指定 -GameRoot'
}

if ([string]::IsNullOrWhiteSpace($BuildDir)) {
  $BuildDir = Join-Path (Split-Path -Parent $PSScriptRoot) 'build'
}

$common    = Join-Path $GameRoot 'Mods\Common'
$live      = Join-Path $GameRoot 'Mod.dll'
$shim      = Join-Path $GameRoot 'Shim.dll'
$hook      = Join-Path $GameRoot 'ModHook.dll'
$backup    = Join-Path $common 'backup\Mod.dll.original'
$manifest  = Join-Path $common 'backup\Mod.dll.original.sha256'
$buildMod  = Join-Path $BuildDir 'Mod.dll'
$buildShim = Join-Path $BuildDir 'Shim.dll'

# Steam v1.0.3.1 官方原版 Mod.dll (AssetBundleHook) SHA-256
$SteamOriginalHash = 'a7b8afa5edcb953e6d7c47cac70ae93bda71cde2343455bd1dcc4dfe9b6b8e7f'

function Get-Sha256($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLower() }

# 检测某个 Mod.dll 是否为本框架生成的原生导出壳（绝不可当作游戏原版备份）
function Test-IsOurModDll($p) {
  if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { return $false }
  if ((Test-Path -LiteralPath $buildMod -PathType Leaf) -and ((Get-Sha256 $p) -eq (Get-Sha256 $buildMod))) {
    return $true
  }
  try {
    $bytes = [System.IO.File]::ReadAllBytes($p)
    if ($bytes.Length -lt 65536) {
      $ascii = [System.Text.Encoding]::ASCII.GetString($bytes)
      if ($ascii.Contains('Shim.dll') -or $ascii.Contains('Shim.Entry') -or $ascii.Contains('_HelloWorld@0')) {
        # 注：原版也有 _HelloWorld@0，但原版不含 Shim.dll / Shim.Entry
        if ($ascii.Contains('Shim.dll') -or $ascii.Contains('Shim.Entry')) { return $true }
      }
    }
  } catch { }
  return $false
}

function Get-ExpectedOriginalHash {
  if (Test-Path -LiteralPath $manifest -PathType Leaf) {
    $h = (Get-Content -LiteralPath $manifest -Raw -Encoding UTF8).Trim().ToLower()
    if ($h -match '^[0-9a-f]{64}$') { return $h }
  }
  return $SteamOriginalHash
}

function Install-File($src, $dst) {
  if (-not (Test-Path -LiteralPath $src -PathType Leaf)) { throw "找不到源文件: $src" }
  try {
    Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
  } catch {
    $aside = "$dst.old"
    if (Test-Path -LiteralPath $aside) { Remove-Item -LiteralPath $aside -Force -ErrorAction SilentlyContinue }
    Rename-Item -LiteralPath $dst -NewName (Split-Path $aside -Leaf) -ErrorAction Stop
    Copy-Item -LiteralPath $src -Destination $dst -Force
    "  (检测到游戏正在运行：旧文件已临时改名为 $(Split-Path $aside -Leaf)，请通过 Steam 重启游戏)"
  }
}

function Remove-IfPresent($p) {
  if (Test-Path -LiteralPath $p) {
    try { Remove-Item -LiteralPath $p -Force -ErrorAction Stop; "  已移除 $p" }
    catch { "  暂无法删除 $p（正被游戏占用，退出游戏后可安全删除）" }
  }
}

function Do-Install {
  if (-not (Test-Path -LiteralPath $buildMod -PathType Leaf) -or -not (Test-Path -LiteralPath $buildShim -PathType Leaf)) {
    throw "未找到构建产物 Mod.dll / Shim.dll（BuildDir=$BuildDir），请先运行 build-entry.ps1"
  }

  $expectedHash = Get-ExpectedOriginalHash

  if (-not (Test-Path -LiteralPath $backup -PathType Leaf)) {
    $seed = $null
    $seedHash = $SteamOriginalHash

    if ((Test-Path -LiteralPath $hook -PathType Leaf) -and -not (Test-IsOurModDll $hook)) {
      $hh = Get-Sha256 $hook
      if ($hh -eq $expectedHash) {
        $seed = $hook; $seedHash = $hh
      } elseif ($AllowCustomOriginal) {
        $seed = $hook; $seedHash = $hh
      } elseif ($Interactive) {
        Write-Host "[提示] 检测到游戏目录已有 ModHook.dll，但 SHA-256 与 Steam v1.0.3.1 原版不同 ($hh)。" -ForegroundColor Yellow
        $ans = Read-Host '若这是你的正版原版 Hook（非第三方壳），输入 Y 备份并继续，其他键取消'
        if ($ans -match '^[Yy]') { $seed = $hook; $seedHash = $hh }
      }
    } elseif ((Test-Path -LiteralPath $live -PathType Leaf) -and -not (Test-IsOurModDll $live)) {
      $lh = Get-Sha256 $live
      if ($lh -eq $SteamOriginalHash) {
        $seed = $live; $seedHash = $lh
      } else {
        $noteMsg = "当前游戏 Mod.dll 哈希为 $lh，与 Steam v1.0.3.1 原版 ($SteamOriginalHash) 不同（可能是 WeGame/凤凰等渠道版本）。"
        if ($AllowCustomOriginal) {
          Write-Host "[兼容模式] $noteMsg 将记录该哈希作为你的原版备份。" -ForegroundColor Yellow
          $seed = $live; $seedHash = $lh
        } elseif ($Interactive) {
          Write-Host "[提示] $noteMsg" -ForegroundColor Yellow
          $ans = Read-Host '确认这是未改动过的正版 Mod.dll 并备份吗？输入 Y 继续，其他键中止'
          if ($ans -match '^[Yy]') { $seed = $live; $seedHash = $lh }
        } else {
          throw "$noteMsg`n若确认这是你的正版原版 Mod.dll，请加参数 -AllowCustomOriginal 或 -Interactive 重新运行。"
        }
      }
    }

    if (-not $seed) {
      throw "未能建立原版 Mod.dll 备份：需要未修改的游戏原版 Mod.dll 或 ModHook.dll（Steam v1.0.3.1 期望哈希 $SteamOriginalHash）。"
    }
    New-Item -ItemType Directory -Force (Split-Path -Parent $backup) | Out-Null
    Copy-Item -LiteralPath $seed -Destination $backup -Force
    Set-Content -LiteralPath $manifest -Value $seedHash -Encoding UTF8
    $expectedHash = $seedHash
    "  已建立原版备份: Mods\Common\backup\Mod.dll.original (sha256=$($seedHash.Substring(0, 12))...)"
  }

  $backupHash = Get-Sha256 $backup
  if ($backupHash -ne $expectedHash) {
    throw "原版备份 Mod.dll.original 哈希校验失败 (实际=$backupHash, 期望=$expectedHash)，为保护游戏文件拒绝安装"
  }

  if (-not (Test-Path -LiteralPath $hook -PathType Leaf)) {
    Copy-Item -LiteralPath $backup -Destination $hook -Force
    "  已保留原版钩子 -> ModHook.dll"
  } elseif ((Get-Sha256 $hook) -ne $expectedHash) {
    throw "游戏根 ModHook.dll 哈希与备份记录不符，拒绝覆盖"
  }

  Install-File $buildMod  $live
  Install-File $buildShim $shim
  "installed: Mod.dll + Shim.dll -> $GameRoot"
}

function Do-Uninstall {
  $expectedHash = Get-ExpectedOriginalHash
  $src = if (Test-Path -LiteralPath $hook -PathType Leaf) { $hook } elseif (Test-Path -LiteralPath $backup -PathType Leaf) { $backup } else { throw '找不到原版 ModHook.dll 或 Mod.dll.original，无法还原' }
  $actual = Get-Sha256 $src
  if ($actual -ne $expectedHash) {
    throw "还原源哈希校验失败 (实际=$actual, 期望=$expectedHash)，已中止还原以防止损坏游戏"
  }
  Install-File $src $live
  "已逐字节还原原版 Mod.dll (sha256=$($actual.Substring(0, 12))...)"
  Remove-IfPresent $shim
  Remove-IfPresent "$live.old"
  Remove-IfPresent $hook
  "uninstalled: 已彻底移除框架注入文件，游戏本体与个人存档未改动"
}

function Show-NativeStatus($label, $path) {
  if (Test-Path -LiteralPath $path -PathType Leaf) {
    $b = [IO.File]::ReadAllBytes($path)
    if ($b.Length -ge 8) { "  {0,-16} status={1} callCount={2}  (8=正常, 9=启动停用跳过)" -f $label, $b[0], [BitConverter]::ToInt32($b, 4) }
  } else {
    "  {0,-16} (尚无 native.txt，启动游戏后生成)" -f $label
  }
}

function Do-Verify {
  $expectedHash = Get-ExpectedOriginalHash
  "游戏目录 : $GameRoot"
  foreach ($p in @($live, $shim, $hook, $backup)) {
    if (Test-Path -LiteralPath $p -PathType Leaf) {
      $h = Get-Sha256 $p
      $tag = if ($h -eq $expectedHash) { '原版 Hook' } elseif (Test-IsOurModDll $p) { '框架入口壳' } else { '框架/已安装' }
      "  {0,-18} {1,8} bytes  {2,-10} {3}" -f (Split-Path $p -Leaf), (Get-Item -LiteralPath $p).Length, $tag, $h.Substring(0, 12)
    } else {
      "  {0,-18} (未找到)" -f (Split-Path $p -Leaf)
    }
  }
  "运行期加载状态:"
  Show-NativeStatus 'chain' (Join-Path $common 'logs\native.txt')
  $modsTxt = Join-Path $GameRoot 'Mods\mods.txt'
  if (Test-Path -LiteralPath $modsTxt -PathType Leaf) {
    foreach ($raw in Get-Content -LiteralPath $modsTxt -Encoding UTF8) {
      $line = $raw.Trim()
      if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
      $parts = $line.Split('|')
      if ($parts.Count -ne 3) { continue }
      $folder = $parts[0].Trim()
      Show-NativeStatus $folder (Join-Path $GameRoot "Mods\$folder\logs\native.txt")
    }
  }
}

switch ($Action) {
  'Install'   { Do-Install }
  'Uninstall' { Do-Uninstall }
  'Verify'    { Do-Verify }
}
