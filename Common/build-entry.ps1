<#
  build-entry.ps1 - 构建并安装共用原生入口（Shim.dll + Mod.dll）。

  纯编译器产物，零手写机器码：
    1. csc  : Common\builder\Shim.cs -> Common\build\Shim.dll
    2. ilasm: Common\builder\Mod.il  -> Common\build\Mod.dll
    3. Install-ModDll.ps1            -> 安装至游戏根目录并安全备份原版为 ModHook.dll

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1 -NoInstall
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1 -Tools
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1 -Uninstall
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1 -Verify
#>
param(
  [switch]$NoInstall,
  [switch]$Uninstall,
  [switch]$Verify,
  [switch]$Tools,
  [switch]$AllowCustomOriginal,
  [switch]$Interactive,
  [string]$RepoRoot = '',
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common = $PSScriptRoot
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

. (Join-Path $common 'tools\Resolve-GameRoot.ps1')

$install = Join-Path $common 'tools\Install-ModDll.ps1'
$shim    = Join-Path $common 'build\Shim.dll'
$modDll  = Join-Path $common 'build\Mod.dll'

if ($Uninstall) { & $install -Action Uninstall -GameRoot $GameRoot -BuildDir (Join-Path $common 'build') -Interactive:$Interactive; return }
if ($Verify)    { & $install -Action Verify    -GameRoot $GameRoot -BuildDir (Join-Path $common 'build'); return }

$csc   = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v3.5\csc.exe'
$ilasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v2.0.50727\ilasm.exe'
if (-not (Test-Path -LiteralPath $csc))   { throw "未找到 C# 编译器: $csc" }
if (-not (Test-Path -LiteralPath $ilasm)) { throw "未找到 IL 汇编器: $ilasm" }
New-Item -ItemType Directory -Force (Split-Path -Parent $shim) | Out-Null

# 1. 共用托管引导（csc 编译校验，cdecl Mono P/Invoke）
"== 1/2  csc -> Shim.dll (shared multi-mod bootstrap) =="
Remove-Item -LiteralPath $shim -ErrorAction SilentlyContinue
& $csc /nologo /target:library "/out:$shim" (Join-Path $common 'builder\Shim.cs')
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $shim)) { throw 'Shim.dll 构建失败' }

# 2. 原生导出壳（ilasm 产出 PE）
"== 2/2  ilasm -> Mod.dll =="
Remove-Item -LiteralPath $modDll -ErrorAction SilentlyContinue
& $ilasm /nologo /dll "/output:$modDll" (Join-Path $common 'builder\Mod.il') | Out-Null
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $modDll)) { throw 'Mod.dll 汇编失败' }

"built: $shim / $modDll"

if ($Tools) {
  "== tools csc -> MiniDebugger / TestDllHost / GameTools / TestManifest / TestPayloads / TestManager =="
  $dbg   = Join-Path $common 'build\MiniDebugger.exe'
  $host_ = Join-Path $common 'build\TestDllHost.exe'
  $gt    = Join-Path $common 'build\GameTools.exe'
  $tm    = Join-Path $common 'build\TestManifest.exe'
  $tp    = Join-Path $common 'build\TestPayloads.exe'
  $tmgr  = Join-Path $common 'build\TestManager.exe'

  & $csc /nologo /platform:x86 "/out:$dbg"   (Join-Path $common 'builder\MiniDebugger.cs')
  if ($LASTEXITCODE -ne 0) { throw 'MiniDebugger 编译失败' }
  & $csc /nologo /platform:x86 "/out:$host_" (Join-Path $common 'builder\TestDllHost.cs')
  if ($LASTEXITCODE -ne 0) { throw 'TestDllHost 编译失败' }
  & $csc /nologo /platform:x86 /r:System.Drawing.dll "/out:$gt" (Join-Path $common 'tools\gametools\GameTools.cs')
  if ($LASTEXITCODE -ne 0) { throw 'GameTools 编译失败' }
  & $csc /nologo "/out:$tm" "/r:$shim" (Join-Path $common 'builder\TestManifest.cs')
  if ($LASTEXITCODE -ne 0) { throw 'TestManifest 编译失败' }
  & $csc /nologo "/out:$tp" (Join-Path $common 'builder\TestPayloads.cs')
  if ($LASTEXITCODE -ne 0) { throw 'TestPayloads 编译失败' }

  $mgrSrcs = @(
    (Join-Path $common 'src\ConfigFile.cs'),
    (Join-Path $common 'src\Hotkey.cs'),
    (Join-Path $common 'src\ManagerState.cs'),
    (Join-Path $common 'src\ModManifest.cs'),
    (Join-Path $common 'src\ConfigSchema.cs'),
    (Join-Path $common 'src\ZipExtract.cs'),
    (Join-Path $common 'src\ZipCreate.cs')
  )
  foreach ($opt in @('src\ArchiveExtract.cs', 'src\DataMod.cs', 'src\ModPackage.cs', 'src\ModBus.cs', 'src\SemVer.cs', 'src\CompatChecker.cs', '..\ModManager\src\Payload\BugReportCore.cs', '..\ModManager\src\Payload\UpdateCore.cs')) {
    $op = Join-Path $common $opt
    if (Test-Path -LiteralPath $op) { $mgrSrcs += $op }
  }
  $mgrSrcs += (Join-Path $common 'builder\TestManager.cs')
  & $csc /nologo "/out:$tmgr" $mgrSrcs
  if ($LASTEXITCODE -ne 0) { throw 'TestManager 编译失败' }
}

if ($NoInstall) { 'done (-NoInstall: 已构建产物，未安装至游戏目录)'; return }

$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $RepoRoot -Interactive:$Interactive
& $install -Action Install -GameRoot $GameRoot -BuildDir (Join-Path $common 'build') -AllowCustomOriginal:$AllowCustomOriginal -Interactive:$Interactive
