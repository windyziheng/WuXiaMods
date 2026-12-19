<#
  Send-Cmd.ps1 - 向任意 Mod 的游戏内 REPL 发送命令并等待 repl.txt 回包。
  支持通过 Resolve-GameRoot 自动发现游戏目录。
#>
param(
  [Parameter(Position = 0, Mandatory = $true)][string]$Command,
  [Parameter(Mandatory = $true)][string]$Mod,
  [int]$TimeoutMs = 20000,
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot

$cmdPath  = Join-Path $GameRoot "Mods\$Mod\cmd.txt"
$replPath = Join-Path $GameRoot "Mods\$Mod\logs\repl.txt"

$before = $null
if (Test-Path -LiteralPath $replPath) { $before = (Get-Item -LiteralPath $replPath).LastWriteTimeUtc }

[System.IO.File]::WriteAllText($cmdPath, $Command.Trim() + "`n", (New-Object System.Text.UTF8Encoding($false)))

$deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
while ([DateTime]::UtcNow -lt $deadline) {
  Start-Sleep -Milliseconds 120
  if (-not (Test-Path -LiteralPath $replPath)) { continue }
  $now = (Get-Item -LiteralPath $replPath).LastWriteTimeUtc
  if ($before -eq $null -or $now -gt $before) {
    Start-Sleep -Milliseconds 60
    Get-Content -LiteralPath $replPath -Raw
    return
  }
}
"TIMEOUT waiting for reply to: $Command"
