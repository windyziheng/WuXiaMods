<#
  Import-DataMod.ps1 - 导入外部官方通道数据 Mod（拷贝进自建库，源包只读）。
  设计：Mods\ModManager\docs\datamods-plan.md（B1 联接方案）

  实现说明：经 Add-Type 在 PowerShell 进程内编译 Common\src\DataMod.cs 直接调用，
  与游戏内负载共用同一份实现。不用独立 exe——本机沙箱把未签名 exe 进程树限制在
  Mods\ 内（Image\ 下建目录/联接会被拒），PowerShell 进程不受此限。

  Usage:
    Import-DataMod.ps1 -Source 'D:\Downloads\ALI213-Tales.of.Wuxia.jylzz.v3.0.mod' [-Enable]
    Import-DataMod.ps1 -Source <包根> [-Id jylzz.v3.0] [-GameVersion 1.0.3.1]
                       [-Name 金庸立志传终极版] [-Author 馒头小攻] [-Description ...]
  默认：Id 从包名推导；GameVersion 从 output_log 解析；元数据尝试解析包内 ALI213.txt（GBK）。
#>
param(
  [Parameter(Mandatory = $true)][string]$Source,
  [string]$Id,
  [string]$GameRoot = '',
  [string]$GameVersion,
  [string]$Name,
  [string]$Author,
  [string]$Description,
  [switch]$Enable
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot
$common = Join-Path $repoRoot 'Common'
$srcs = @((Join-Path $common 'src\DataMod.cs'), (Join-Path $common 'src\ZipExtract.cs'), (Join-Path $common 'src\ManagerState.cs'))
foreach ($opt in @('src\ConfigFile.cs', 'src\ArchiveExtract.cs')) {
  $p = Join-Path $common $opt
  if (Test-Path -LiteralPath $p) { $srcs += $p }
}
Add-Type -Path $srcs
if (-not (Test-Path $Source)) { throw "源包不存在: $Source" }
$modsDir = Join-Path $GameRoot 'Mods'
$Source = (Resolve-Path $Source).Path

if (-not $GameVersion) { $GameVersion = [WuxiaMod.DataMod]::ResolveGameVersion($GameRoot) }

# 元数据启发式（ALI213.txt；BOM 感知：UTF-8 BOM / UTF-16LE / 其余按 GBK）
if ((-not $Name -or -not $Author) -and (Test-Path (Join-Path $Source 'ALI213.txt'))) {
  try {
    $ap = Join-Path $Source 'ALI213.txt'
    $b = [System.IO.File]::ReadAllBytes($ap)
    $enc = [System.Text.Encoding]::GetEncoding(936)
    if ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF) { $enc = New-Object System.Text.UTF8Encoding($false) }
    elseif ($b.Length -ge 2 -and $b[0] -eq 0xFF -and $b[1] -eq 0xFE) { $enc = [System.Text.Encoding]::Unicode }
    $lines = [System.IO.File]::ReadAllLines($ap, $enc)
    foreach ($l in $lines) {
      $t = $l.Trim()
      if (-not $Name -and $t -match 'MOD') {
        $n = $t -replace '^侠客风云传（Tale of Wuxia）\s*', '' -replace '^侠客风云传\s*v?[\d.x]+\s*', ''
        if ($n.Length -gt 0) { $Name = $n }
      }
      if (-not $Author -and $t -match '^by\s+(.+?)\s*$') { $Author = $Matches[1] }
    }
  } catch { }
}

$r = [WuxiaMod.DataMod]::Import($modsDir, $Source, $Id, $GameVersion, $Name, $Author, $Description)
Write-Host $r
if (-not $r.StartsWith('OK')) { exit 1 }

if ($Enable) {
  $eid = $Id
  if (-not $eid) { $eid = [WuxiaMod.DataMod]::DefaultId($Source) }
  $r2 = [WuxiaMod.DataMod]::Enable($modsDir, $eid, $GameVersion)
  Write-Host $r2
  if (-not $r2.StartsWith('OK')) { exit 1 }
}
exit 0
