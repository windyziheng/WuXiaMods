<#
  Send-Cmd.ps1 - send one command to ANY mod's in-game REPL and print the reply.
  Shared client: each mod has its own channel Mods\<Mod>\cmd.txt -> logs\repl.txt.

  Usage:
    Send-Cmd.ps1 -Mod AutoMiniGame "ui"
    Send-Cmd.ps1 -Mod AnswerHighlight "highlight status"
  (Mod wrappers exist at Mods\<Mod>\tools\Send-Cmd.ps1 for convenience.)
#>
param(
  [Parameter(Position = 0, Mandatory = $true)][string]$Command,
  [Parameter(Mandatory = $true)][string]$Mod,
  [int]$TimeoutMs = 20000,
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)
$ErrorActionPreference = 'Stop'
$cmdPath  = Join-Path $GameRoot "Mods\$Mod\cmd.txt"
$replPath = Join-Path $GameRoot "Mods\$Mod\logs\repl.txt"

$before = $null
if (Test-Path $replPath) { $before = (Get-Item $replPath).LastWriteTimeUtc }

# the payload requires a trailing newline to know the command is complete
[System.IO.File]::WriteAllText($cmdPath, $Command.Trim() + "`n", (New-Object System.Text.UTF8Encoding($false)))

$deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
while ([DateTime]::UtcNow -lt $deadline) {
  Start-Sleep -Milliseconds 120
  if (-not (Test-Path $replPath)) { continue }
  $now = (Get-Item $replPath).LastWriteTimeUtc
  if ($before -eq $null -or $now -gt $before) {
    Start-Sleep -Milliseconds 60
    Get-Content $replPath -Raw
    return
  }
}
"TIMEOUT waiting for reply to: $Command"
