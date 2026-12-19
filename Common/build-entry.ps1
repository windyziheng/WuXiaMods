<#
  build-entry.ps1 - build and install the SHARED native entry (all mods use it).

  No hand-written machine code. Every binary is produced by a real toolchain:
    1. csc  : builder\Shim.cs  -> build\Shim.dll   (generic multi-mod bootstrap, .NET)
    2. ilasm: builder\Mod.il   -> build\Mod.dll    (native export _HelloWorld@0)
    3. Install-ModDll.ps1      -> adds Mod.dll + Shim.dll to the game root,
                                  preserving the pristine original as ModHook.dll.
  Shim reads Mods\mods.txt at startup and loads every listed mod payload (guarded).

  -Tools also rebuilds the diagnostic exes (MiniDebugger / TestDllHost / GameTools).

  The game is NEVER launched or killed here: it requires a Steamworks context, so
  restart it through Steam yourself after building. Then read
  Mods\Common\logs\native.txt (chain status 8 = ok) and each mod's logs\native.txt.

  Usage:
    pwsh -NoProfile -File Mods\Common\build-entry.ps1
    pwsh -NoProfile -File Mods\Common\build-entry.ps1 -NoInstall
    pwsh -NoProfile -File Mods\Common\build-entry.ps1 -Uninstall
    pwsh -NoProfile -File Mods\Common\build-entry.ps1 -Verify
    pwsh -NoProfile -File Mods\Common\build-entry.ps1 -Tools
#>
param(
  [switch]$NoInstall,
  [switch]$Uninstall,
  [switch]$Verify,
  [switch]$Tools,
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common  = Join-Path $GameRoot 'Mods\Common'
$csc     = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v3.5\csc.exe'
$ilasm   = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v2.0.50727\ilasm.exe'
$shim    = Join-Path $common 'build\Shim.dll'
$modDll  = Join-Path $common 'build\Mod.dll'
$install = Join-Path $common 'tools\Install-ModDll.ps1'

if ($Uninstall) { & $install -Action Uninstall -GameRoot $GameRoot; return }
if ($Verify)    { & $install -Action Verify    -GameRoot $GameRoot; return }

if (-not (Test-Path $csc))   { throw "C# compiler not found: $csc" }
if (-not (Test-Path $ilasm)) { throw "IL assembler not found: $ilasm" }
New-Item -ItemType Directory -Force (Split-Path $shim -Parent) | Out-Null

# 1. generic entry bootstrap (compiler-checked C#, cdecl Mono P/Invoke)
"== 1/2  csc -> Shim.dll (shared multi-mod bootstrap) =="
Remove-Item $shim -ErrorAction SilentlyContinue
& $csc /nologo /target:library /out:$shim (Join-Path $common 'builder\Shim.cs')
if (-not (Test-Path $shim)) { throw 'shim build failed' }

# 2. native export stub (ilasm produces the PE; relocations/alignment handled by tooling)
"== 2/2  ilasm -> Mod.dll =="
Remove-Item $modDll -ErrorAction SilentlyContinue
& $ilasm /nologo /dll /output:$modDll (Join-Path $common 'builder\Mod.il') | Out-Null
if (-not (Test-Path $modDll)) { throw 'ilasm build failed' }

"built: Shim.dll / Mod.dll (shared entry)"

if ($Tools) {
  "== tools  csc -> MiniDebugger.exe / TestDllHost.exe / GameTools.exe / TestManifest.exe / TestPayloads.exe / TestManager.exe =="
  $dbg   = Join-Path $common 'build\MiniDebugger.exe'
  $host_ = Join-Path $common 'build\TestDllHost.exe'
  $gt    = Join-Path $common 'build\GameTools.exe'
  $tm    = Join-Path $common 'build\TestManifest.exe'
  $tp    = Join-Path $common 'build\TestPayloads.exe'
  $tmgr  = Join-Path $common 'build\TestManager.exe'
  & $csc /nologo /platform:x86 "/out:$dbg"   (Join-Path $common 'builder\MiniDebugger.cs')
  & $csc /nologo /platform:x86 "/out:$host_" (Join-Path $common 'builder\TestDllHost.cs')
  & $csc /nologo /platform:x86 /r:System.Drawing.dll "/out:$gt" (Join-Path $common 'tools\gametools\GameTools.cs')
  & $csc /nologo "/out:$tm" "/r:$shim" (Join-Path $common 'builder\TestManifest.cs')
  & $csc /nologo "/out:$tp" (Join-Path $common 'builder\TestPayloads.cs')
  & $csc /nologo "/out:$tmgr" `
    (Join-Path $common 'src\ConfigFile.cs') `
    (Join-Path $common 'src\Hotkey.cs') `
    (Join-Path $common 'src\ManagerState.cs') `
    (Join-Path $common 'src\ModManifest.cs') `
    (Join-Path $common 'src\ConfigSchema.cs') `
    (Join-Path $common 'builder\TestManager.cs')
}

if ($NoInstall) { 'done (-NoInstall: artifacts built, not installed)'; return }

& $install -Action Install -GameRoot $GameRoot
