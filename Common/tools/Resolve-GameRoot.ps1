<#
  Resolve-GameRoot.ps1 - 自动解析《侠客风云传》(Tale of Wuxia) 游戏根目录。

  用法（在其他脚本中 dot-source 引入）：
    . (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
    $GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot [-Interactive] [-SaveLocal]
#>

function Test-WuxiaGameRoot {
  param([string]$Path)
  if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
  try {
    if (-not (Test-Path -LiteralPath $Path -PathType Container)) { return $false }
    $exe = Join-Path $Path 'wuxia.exe'
    $unity = Join-Path $Path 'wuxia_Data\Managed\UnityEngine.dll'
    return (Test-Path -LiteralPath $exe -PathType Leaf) -and (Test-Path -LiteralPath $unity -PathType Leaf)
  } catch {
    return $false
  }
}

function Normalize-WuxiaPath {
  param([string]$Path)
  if ([string]::IsNullOrWhiteSpace($Path)) { return '' }
  return [System.IO.Path]::GetFullPath($Path.Trim()).TrimEnd('\', '/')
}

function Get-SteamLibraryCandidates {
  $libs = New-Object System.Collections.Generic.List[string]
  $seen = New-Object System.Collections.Generic.HashSet[string] ([StringComparer]::OrdinalIgnoreCase)

  $addLib = {
    param([string]$p)
    if ([string]::IsNullOrWhiteSpace($p)) { return }
    $norm = $p.Replace('\\', '\').Replace('/', '\').Trim().TrimEnd('\')
    if ($norm -and $seen.Add($norm)) { [void]$libs.Add($norm) }
  }

  $regPaths = @(
    @{ Key = 'HKCU:\Software\Valve\Steam'; Val = 'SteamPath' },
    @{ Key = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Val = 'InstallPath' },
    @{ Key = 'HKLM:\SOFTWARE\Valve\Steam'; Val = 'InstallPath' }
  )
  foreach ($rp in $regPaths) {
    try {
      if (Test-Path $rp.Key) {
        $v = (Get-ItemProperty -Path $rp.Key -Name $rp.Val -ErrorAction SilentlyContinue).($rp.Val)
        if ($v) { & $addLib $v }
      }
    } catch { }
  }

  $baseLibs = @($libs.ToArray())
  foreach ($root in $baseLibs) {
    $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf -PathType Leaf) {
      try {
        foreach ($line in Get-Content -LiteralPath $vdf -Encoding UTF8 -ErrorAction SilentlyContinue) {
          if ($line -match '"path"\s+"([^"]+)"') {
            & $addLib $Matches[1]
          }
        }
      } catch { }
    }
  }

  $cands = New-Object System.Collections.Generic.List[string]
  foreach ($lib in $libs) {
    [void]$cands.Add((Join-Path $lib 'steamapps\common\Tale of Wuxia'))
    $acf = Join-Path $lib 'steamapps\appmanifest_377530.acf'
    if (Test-Path -LiteralPath $acf -PathType Leaf) {
      try {
        foreach ($line in Get-Content -LiteralPath $acf -Encoding UTF8 -ErrorAction SilentlyContinue) {
          if ($line -match '"installdir"\s+"([^"]+)"') {
            [void]$cands.Add((Join-Path $lib ("steamapps\common\" + $Matches[1])))
            break
          }
        }
      } catch { }
    }
  }

  # 常见盘符目录兜底扫描
  try {
    foreach ($drv in [System.IO.DriveInfo]::GetDrives()) {
      if ($drv.DriveType -ne [System.IO.DriveType]::Fixed -or -not $drv.IsReady) { continue }
      $r = $drv.RootDirectory.FullName.TrimEnd('\')
      [void]$cands.Add("$r\SteamLibrary\steamapps\common\Tale of Wuxia")
      [void]$cands.Add("$r\Program Files (x86)\Steam\steamapps\common\Tale of Wuxia")
      [void]$cands.Add("$r\Program Files\Steam\steamapps\common\Tale of Wuxia")
      [void]$cands.Add("$r\Games\Tale of Wuxia")
      [void]$cands.Add("$r\Tale of Wuxia")
      $wg = "$r\WeGameApps\rail_apps"
      if (Test-Path -LiteralPath $wg -PathType Container) {
        Get-ChildItem -LiteralPath $wg -Directory -Filter '*Wuxia*' -ErrorAction SilentlyContinue | ForEach-Object {
          [void]$cands.Add($_.FullName)
        }
      }
    }
  } catch { }

  return $cands
}

function Invoke-WuxiaFolderPicker {
  param([string]$Description = '请选择《侠客风云传》游戏根目录（含 wuxia.exe）')
  $tmp = Join-Path $env:TEMP ('wuxia-pick-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.txt')
  try {
    if ([System.Threading.Thread]::CurrentThread.ApartmentState -eq [System.Threading.ApartmentState]::STA) {
      Add-Type -AssemblyName System.Windows.Forms
      $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
      $dlg.Description = $Description
      $dlg.ShowNewFolderButton = $false
      if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
        return $dlg.SelectedPath
      }
      return $null
    } else {
      $escapedDesc = $Description.Replace("'", "''")
      $escapedTmp = $tmp.Replace("'", "''")
      $cmd = "Add-Type -AssemblyName System.Windows.Forms; `$d = New-Object System.Windows.Forms.FolderBrowserDialog; `$d.Description = '$escapedDesc'; `$d.ShowNewFolderButton = `$false; if (`$d.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) { [System.IO.File]::WriteAllText('$escapedTmp', `$d.SelectedPath, [System.Text.Encoding]::UTF8) }"
      & powershell.exe -NoProfile -Sta -ExecutionPolicy Bypass -Command $cmd | Out-Null
      if (Test-Path -LiteralPath $tmp) {
        return ([System.IO.File]::ReadAllText($tmp, [System.Text.Encoding]::UTF8)).Trim()
      }
      return $null
    }
  } finally {
    Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
  }
}

function Save-WuxiaLocalConfig {
  param([string]$RepoRoot, [string]$GameRoot)
  if ([string]::IsNullOrWhiteSpace($RepoRoot) -or -not (Test-Path -LiteralPath $RepoRoot)) { return }
  try {
    $cfgPath = Join-Path $RepoRoot '.wuxia-local.json'
    $json = (@{ gameRoot = $GameRoot } | ConvertTo-Json)
    [System.IO.File]::WriteAllText($cfgPath, $json, (New-Object System.Text.UTF8Encoding($false)))
  } catch { }
}

function Resolve-WuxiaGameRoot {
  param(
    [string]$GameRoot = '',
    [string]$RepoRoot = '',
    [switch]$Interactive,
    [switch]$SaveLocal
  )

  # 1. 显式传入 -GameRoot
  if (-not [string]::IsNullOrWhiteSpace($GameRoot)) {
    $norm = Normalize-WuxiaPath $GameRoot
    if (-not (Test-WuxiaGameRoot $norm)) {
      throw "指定的游戏目录无效（缺少 wuxia.exe 或 wuxia_Data\Managed\UnityEngine.dll）：$norm"
    }
    if ($SaveLocal -and $RepoRoot) { Save-WuxiaLocalConfig -RepoRoot $RepoRoot -GameRoot $norm }
    return $norm
  }

  # 2. 环境变量 WUXIA_GAME_ROOT
  if (-not [string]::IsNullOrWhiteSpace($env:WUXIA_GAME_ROOT)) {
    $norm = Normalize-WuxiaPath $env:WUXIA_GAME_ROOT
    if (Test-WuxiaGameRoot $norm) { return $norm }
  }

  # 3. 本地缓存 <RepoRoot>\.wuxia-local.json
  if (-not [string]::IsNullOrWhiteSpace($RepoRoot)) {
    $localCfg = Join-Path $RepoRoot '.wuxia-local.json'
    if (Test-Path -LiteralPath $localCfg -PathType Leaf) {
      try {
        $obj = Get-Content -LiteralPath $localCfg -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($obj -and $obj.gameRoot) {
          $norm = Normalize-WuxiaPath $obj.gameRoot
          if (Test-WuxiaGameRoot $norm) { return $norm }
        }
      } catch { }
    }
  }

  # 4. 原地模式：RepoRoot 直接放在 <GameRoot>\Mods 下
  if (-not [string]::IsNullOrWhiteSpace($RepoRoot)) {
    $parent = Split-Path -Parent (Normalize-WuxiaPath $RepoRoot)
    if (Test-WuxiaGameRoot $parent) { return $parent }
  }

  # 5. Steam 注册表 / libraryfolders.vdf / 盘符扫描
  foreach ($cand in (Get-SteamLibraryCandidates)) {
    if (Test-WuxiaGameRoot $cand) {
      $norm = Normalize-WuxiaPath $cand
      if ($SaveLocal -and $RepoRoot) { Save-WuxiaLocalConfig -RepoRoot $RepoRoot -GameRoot $norm }
      return $norm
    }
  }

  # 6. 交互弹窗选择
  if ($Interactive) {
    $picked = Invoke-WuxiaFolderPicker -Description '未自动找到《侠客风云传》，请选择游戏根目录（包含 wuxia.exe 的文件夹）'
    if (-not [string]::IsNullOrWhiteSpace($picked)) {
      $norm = Normalize-WuxiaPath $picked
      if (Test-WuxiaGameRoot $norm) {
        if ($SaveLocal -and $RepoRoot) { Save-WuxiaLocalConfig -RepoRoot $RepoRoot -GameRoot $norm }
        return $norm
      }
      throw "所选目录不是有效的《侠客风云传》根目录（缺少 wuxia.exe 或 wuxia_Data\Managed\UnityEngine.dll）：$norm"
    }
  }

  throw "未能自动找到《侠客风云传》游戏目录。请通过参数 -GameRoot '<游戏路径>' 或环境变量 WUXIA_GAME_ROOT 指定包含 wuxia.exe 的目录。"
}
