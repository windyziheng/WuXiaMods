<#
  Set-DataMod.ps1 - 游戏外启用/停用/移除/查询外部数据 Mod（游戏起不来时的恢复通道）。
  经 Add-Type 在 PowerShell 进程内调用 DataMod（与游戏内同一实现；独立 exe 受本机
  沙箱限制不能在 Image\ 建链，见 Import-DataMod.ps1 头部说明）。

  Usage:
    Set-DataMod.ps1 -Id jylzz.v3.0 -Action enable|disable|remove|status|list
    Set-DataMod.ps1 -Id jylzz.v3.0 -Action enable -GameVersion 1.0.3.1
#>
param(
  [Parameter(Mandatory = $true)][string]$Id,
  [Parameter(Mandatory = $true)][ValidateSet('enable', 'disable', 'remove', 'status', 'list')][string]$Action,
  [string]$GameRoot = '',
  [string]$GameVersion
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
$modsDir = Join-Path $GameRoot 'Mods'

if ($Action -eq 'enable' -and -not $GameVersion) {
  $GameVersion = [WuxiaMod.DataMod]::ResolveGameVersion($GameRoot)
}

switch ($Action) {
  'list' {
    foreach ($rec in [WuxiaMod.DataMod]::ListRecords($modsDir)) {
      Write-Host ('{0}|{1}|{2}|{3}|{4}' -f $rec.Id, $rec.Name, $rec.ModVersion, [WuxiaMod.DataMod]::Status($modsDir, $rec.Id, $null), $rec.Source)
    }
    exit 0
  }
  'status' {
    $st = [WuxiaMod.DataMod]::Status($modsDir, $Id, $GameVersion)
    Write-Host $st
    if ($st -eq 'linked' -or $st -eq 'unlinked') { exit 0 } else { exit 2 }
  }
  'enable'  { $r = [WuxiaMod.DataMod]::Enable($modsDir, $Id, $GameVersion) }
  'disable' { $r = [WuxiaMod.DataMod]::Disable($modsDir, $Id) }
  'remove'  { $r = [WuxiaMod.DataMod]::Remove($modsDir, $Id) }
}
Write-Host $r
if ($r.StartsWith('OK')) { exit 0 }
if ($r.StartsWith('WARN')) { exit 2 }
exit 1
