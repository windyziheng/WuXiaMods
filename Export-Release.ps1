<#
  Export-Release.ps1 - 仓库根一键导出面向普通玩家的 Release 安装包入口。
  实际构建、审计与打包逻辑见 Common\tools\Export-Release.ps1。

  用法：
    .\Export-Release.ps1 -Version 1.0.0
#>
param(
  [string]$Version = '1.0.0',
  [string]$GameRoot = '',
  [string]$OutDir = '',
  [switch]$SkipBuild,
  [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Common\tools\Export-Release.ps1') `
  -Version $Version -RepoRoot $PSScriptRoot -GameRoot $GameRoot -OutDir $OutDir `
  -SkipBuild:$SkipBuild -SkipTests:$SkipTests
