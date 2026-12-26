<#
  Build-And-Install.ps1 - 进阶玩家一键编译与安装入口（零 IDE 依赖）。

  功能：
    1. 自动发现《侠客风云传》游戏根目录（支持 Steam 自动识别，或在异地克隆时弹窗指定）
    2. 使用系统自带 .NET 3.5 csc.exe + ilasm.exe 编译全部 16 个内置 Mod 与共用原生入口
    3. 增量部署到游戏根目录（保留玩家已有的 config.txt / hotkeys.txt / manager.txt / 三方 Mod）
    4. 安全备份原版 Mod.dll 为 ModHook.dll 并打印安装校验报告

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Build-And-Install.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Build-And-Install.ps1 -GameRoot "D:\Games\Tale of Wuxia"
#>
param(
  [string]$GameRoot = '',
  [switch]$NoEntry,
  [switch]$Tools,
  [switch]$AllowCustomOriginal,
  [switch]$Interactive
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$repoRoot = $PSScriptRoot
. (Join-Path $repoRoot 'Common\tools\Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot -Interactive:$Interactive -SaveLocal

Write-Host ''
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host '  WuXiaMods 《侠客风云传》Mod 框架 · 源码编译与一键安装' -ForegroundColor Cyan
Write-Host '============================================================' -ForegroundColor Cyan
Write-Host "  源码仓库 : $repoRoot"
Write-Host "  目标游戏 : $GameRoot"
Write-Host ''

$buildAll = Join-Path $repoRoot 'Common\build-all.ps1'
if ($NoEntry) {
  & $buildAll -RepoRoot $repoRoot -GameRoot $GameRoot -Deploy
} else {
  & $buildAll -Entry -Tools:$Tools -Deploy -AllowCustomOriginal:$AllowCustomOriginal -Interactive:$Interactive -RepoRoot $repoRoot -GameRoot $GameRoot
}
if ($LASTEXITCODE -ne 0) { throw "编译或部署失败 (exit=$LASTEXITCODE)" }

Write-Host ''
Write-Host '== 安装校验 ==' -ForegroundColor Green
& (Join-Path $repoRoot 'Common\tools\Install-ModDll.ps1') -Action Verify -GameRoot $GameRoot -BuildDir (Join-Path $repoRoot 'Common\build')

Write-Host ''
Write-Host '[完成] 请通过 Steam 启动《侠客风云传》！' -ForegroundColor Green
Write-Host '  - 游戏内按 F9 打开 Mod 管理器（启用/停用/配置热重载/导入三方 Mod）'
Write-Host '  - 游戏内按 F11 打开快捷键统一管理中心（支持多键组合，自动互换防冲突）'
Write-Host '  - 在 F9 中启用「武林通鉴」后，可按 F1 查阅内置攻略与实时存档进度'
Write-Host ''
