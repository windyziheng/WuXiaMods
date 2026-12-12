<#
  build-all.ps1 - 按 Mods\mods.txt 顺序一键编译全部代码 Mod 负载（可选同时构建并安装共用原生入口）。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-all.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-all.ps1 -Entry
    powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-all.ps1 -Entry -Tools
#>
param(
  [switch]$Entry,
  [switch]$Tools,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $GameRoot) {
  $GameRoot = Split-Path -Parent (Split-Path -Parent $common)
}
$modsDir  = Join-Path $GameRoot 'Mods'
$manifest = Join-Path $modsDir 'mods.txt'
$bp       = Join-Path $common 'build-payload.ps1'
$be       = Join-Path $common 'build-entry.ps1'

if (-not (Test-Path -LiteralPath $manifest)) {
  throw "manifest not found: $manifest"
}

$mods = @()
foreach ($raw in Get-Content -LiteralPath $manifest -Encoding UTF8) {
  $line = $raw.Trim()
  if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
  $p = $line.Split('|')
  if ($p.Count -eq 3 -and $p[0].Trim().Length -gt 0) {
    $mods += $p[0].Trim()
  }
}

"== build-all: $($mods.Count) mod(s) from mods.txt (GameRoot=$GameRoot) =="
$idx = 0
foreach ($m in $mods) {
  $idx++
  "[$idx/$($mods.Count)] $m"
  & $bp -Mod $m -GameRoot $GameRoot
  if ($LASTEXITCODE -ne 0) { throw "build-payload failed for $m (exit=$LASTEXITCODE)" }
}

if ($Entry -or $Tools) {
  "== build-entry =="
  if ($Tools) { & $be -Tools -GameRoot $GameRoot }
  else        { & $be -GameRoot $GameRoot }
  if ($LASTEXITCODE -ne 0) { throw "build-entry failed (exit=$LASTEXITCODE)" }
}

"== build-all complete ($($mods.Count) payloads built) =="
