<#
  Import-Mod.ps1 - 统一三方 Mod 离线导入 / 列表 / 卸载命令行工具。
  支持三类包：纯代码（payload\*.dll）、官方通道数据包（Mods\<ver>\Config\TextFiles / Image）、混合包（代码+数据），
  支持文件夹与 .wuxiamod / .zip / .rar / .7z 压缩包。与游戏内 F9 管理器底层完全同源。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Import-Mod.ps1 -Source <包路径或zip> [-Enable]
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Import-Mod.ps1 -Action Uninstall -Id HelloWuxia
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Import-Mod.ps1 -Action List
#>
param(
  [ValidateSet('Import', 'Uninstall', 'List')]
  [string]$Action = 'Import',
  [string]$Source = '',
  [string]$Id = '',
  [string]$GameRoot = '',
  [string]$GameVersion = '',
  [switch]$Enable
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot

$common = Join-Path $repoRoot 'Common'
$modsDir = Join-Path $GameRoot 'Mods'
$srcs = @(
  (Join-Path $common 'src\ConfigFile.cs'),
  (Join-Path $common 'src\ManagerState.cs'),
  (Join-Path $common 'src\ModManifest.cs'),
  (Join-Path $common 'src\ZipExtract.cs'),
  (Join-Path $common 'src\ArchiveExtract.cs'),
  (Join-Path $common 'src\DataMod.cs'),
  (Join-Path $common 'src\ModPackage.cs')
)
Add-Type -Path $srcs

if (-not $GameVersion) { $GameVersion = [WuxiaMod.DataMod]::ResolveGameVersion($GameRoot) }

switch ($Action) {
  'List' {
    $entries = [WuxiaMod.ModManifest]::Read($modsDir)
    $dataList = [WuxiaMod.DataMod]::ListRecords($modsDir)
    "== 已安装代码 / 混合 Mod ($modsDir) =="
    foreach ($e in $entries) {
      $meta = [WuxiaMod.ModPackage]::ReadModMeta((Join-Path $modsDir $e.Folder))
      $st = [WuxiaMod.ManagerState]::Get($modsDir, $e.Folder)
      $orig = if ($meta.SourceOrigin) { $meta.SourceOrigin } else { 'builtin' }
      "  {0,-18} kind={1,-7} origin={2,-12} en={3} prio={4}" -f $e.Folder, $meta.Kind, $orig, ($st.Enabled -as [int]), $st.Priority
    }
    "== 数据包 / 混合关联数据 (Library) =="
    foreach ($d in $dataList) {
      $st = [WuxiaMod.DataMod]::Status($modsDir, $d.Id, $GameVersion)
      $own = if ($d.OwnerMod) { "owner=$($d.OwnerMod)" } else { 'standalone' }
      "  {0,-18} status={1,-12} {2} src={3}" -f $d.Id, $st, $own, $d.Source
    }
    exit 0
  }
  'Import' {
    if ([string]::IsNullOrWhiteSpace($Source)) { throw 'Action=Import 时必须提供 -Source' }
    if (-not (Test-Path -LiteralPath $Source)) { throw "源包不存在: $Source" }
    $Source = (Resolve-Path -LiteralPath $Source).Path
    $res = [WuxiaMod.ModPackage]::Import($modsDir, $Source, $Id, $GameVersion, [bool]$Enable)
    Write-Host $res
    if (-not $res.StartsWith('OK')) { exit 1 }
    exit 0
  }
  'Uninstall' {
    if ([string]::IsNullOrWhiteSpace($Id)) { throw 'Action=Uninstall 时必须提供 -Id' }
    $res = [WuxiaMod.ModPackage]::Uninstall($modsDir, $Id, $GameVersion)
    Write-Host $res
    if (-not $res.StartsWith('OK')) { exit 1 }
    exit 0
  }
}
