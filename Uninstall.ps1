<#
  Uninstall.ps1 - 安全卸载 WuXiaMods 注入入口并还原原版 Mod.dll。

  默认仅移除框架入口（Mod.dll 壳、Shim.dll、ModHook.dll）并逐字节还原原版 Mod.dll，
  严格保留玩家个人配置（config.txt / hotkeys.txt / manager.txt）、已导入三方 Mod 与游戏存档。
  若是在独立目录编译部署且希望连带删除游戏 Mods\ 下的已部署文件，可加 -Purge。
#>
param(
  [string]$GameRoot = '',
  [switch]$Purge,
  [switch]$Interactive
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$repoRoot = $PSScriptRoot
. (Join-Path $repoRoot 'Common\tools\Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot -Interactive:$Interactive

Write-Host "== 正在还原《侠客风云传》原版入口 ($GameRoot) ==" -ForegroundColor Yellow
& (Join-Path $repoRoot 'Common\tools\Install-ModDll.ps1') -Action Uninstall -GameRoot $GameRoot -BuildDir (Join-Path $repoRoot 'Common\build')

if ($Purge) {
  $gameMods = [System.IO.Path]::GetFullPath((Join-Path $GameRoot 'Mods')).TrimEnd('\')
  $normRepo = [System.IO.Path]::GetFullPath($repoRoot).TrimEnd('\')
  if ([string]::Equals($gameMods, $normRepo, [StringComparison]::OrdinalIgnoreCase)) {
    Write-Host '[跳过 -Purge] 当前仓库直接位于游戏 Mods 目录内，为保护源码已跳过删除 Mods 目录。' -ForegroundColor Yellow
  } else {
    $mf = Join-Path $repoRoot 'mods.txt'
    if (Test-Path -LiteralPath $mf) {
      foreach ($raw in Get-Content -LiteralPath $mf -Encoding UTF8) {
        $line = $raw.Trim()
        if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
        $p = $line.Split('|')
        if ($p.Count -ne 3) { continue }
        $dir = Join-Path $gameMods $p[0].Trim()
        if (Test-Path -LiteralPath $dir -PathType Container) {
          Remove-Item -LiteralPath (Join-Path $dir 'payload') -Recurse -Force -ErrorAction SilentlyContinue
        }
      }
    }
    Write-Host '[完成] 已清理部署到游戏目录的 Mod 负载（个人配置与三方包保留）。' -ForegroundColor Green
  }
}
