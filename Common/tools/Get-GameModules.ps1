<#
  Get-GameModules.ps1 - list modules of the 32-bit game process.
  Run this with 32-bit PowerShell:
    C:\Windows\SysWOW64\WindowsPowerShell\v1.0\powershell.exe -NoProfile -ExecutionPolicy Bypass -File Get-GameModules.ps1
#>
param([string]$ProcessName = 'wuxia', [string]$Filter = '')

$p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue
if (-not $p) { 'PROCESS NOT RUNNING'; return }

"pid = $($p.Id)  title = $($p.MainWindowTitle)"
$mods = $p.Modules
"module count = $($mods.Count)"
if ($Filter) { $mods = $mods | Where-Object { $_.ModuleName -like $Filter } }
$mods | Select-Object ModuleName, @{n='Base';e={ '0x' + $_.BaseAddress.ToInt64().ToString('X8') }}, @{n='Size';e={ '0x' + $_.ModuleMemorySize.ToString('X') }} | Format-Table -AutoSize | Out-String -Width 120
