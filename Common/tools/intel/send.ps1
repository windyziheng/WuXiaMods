# send.ps1 - REPL client for intel gathering; archives full replies to
# Common\docs\intel\reverse\repl\ (local-only, gitignored).
param(
  [Parameter(Position=0, Mandatory=$true)][string]$Cmd,
  [string]$Mod = 'AnswerHighlight',
  [int]$Timeout = 30,
  [string]$Tag = '',
  [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'Resolve-GameRoot.ps1')
$root = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot
$cmdPath  = Join-Path $root "Mods\$Mod\cmd.txt"
$replPath = Join-Path $root "Mods\$Mod\logs\repl.txt"
$before = if (Test-Path $replPath) { (Get-Item $replPath).LastWriteTimeUtc } else { $null }
[System.IO.File]::WriteAllText($cmdPath, $Cmd.Trim() + "`n", (New-Object System.Text.UTF8Encoding($false)))
$deadline = [DateTime]::UtcNow.AddSeconds($Timeout)
$reply = $null
while ([DateTime]::UtcNow -lt $deadline) {
  Start-Sleep -Milliseconds 120
  if (Test-Path $replPath) {
    $now = (Get-Item $replPath).LastWriteTimeUtc
    if ($before -eq $null -or $now -gt $before) {
      Start-Sleep -Milliseconds 80
      $reply = [System.IO.File]::ReadAllText($replPath)
      break
    }
  }
}
if ($null -eq $reply) { Write-Output "TIMEOUT: $Cmd"; exit 1 }
$name = if ($Tag) { $Tag } else { ($Cmd -replace '[^\w\.\-]+','_') }
if ($name.Length -gt 80) { $name = $name.Substring(0,80) }
$archDir = Join-Path $root "Mods\Common\docs\intel\reverse\repl"
New-Item -ItemType Directory -Force -Path $archDir | Out-Null
$archive = Join-Path $archDir "$name.txt"
[System.IO.File]::WriteAllText($archive, $reply, (New-Object System.Text.UTF8Encoding($false)))
$show = $reply.Trim()
if ($show.Length -gt 400) { $show = $show.Substring(0,400) + "`n...[full reply: $archive]" }
Write-Output $show
