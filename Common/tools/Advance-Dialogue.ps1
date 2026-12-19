<#
  Advance-Dialogue.ps1 - 安全推进剧情与战后对话，直到玩家恢复自由控制或遇到对话分支选项。
  用法:
    Advance-Dialogue.ps1 [-Mode Input|Native] [-SkipMovie] [-TimeoutSec 60] [-ClickIntervalMs 220] [-GameRoot <path>]
#>
param(
    [ValidateSet('Native', 'Input')][string]$Mode = 'Native',
    [switch]$SkipMovie,
    [int]$TimeoutSec = 60,
    [int]$ClickIntervalMs = 220,
    [string]$GameRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot

$GameTools = Join-Path $GameRoot 'Mods\Common\build\GameTools.exe'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Invoke-Repl {
    param([string]$Mod, [string]$Cmd, [int]$TimeoutMs = 5000)
    $cmdPath = Join-Path $GameRoot "Mods\$Mod\cmd.txt"
    $replPath = Join-Path $GameRoot "Mods\$Mod\logs\repl.txt"
    $before = $null
    if (Test-Path -LiteralPath $replPath) {
        $before = (Get-Item -LiteralPath $replPath).LastWriteTimeUtc
    }
    [System.IO.File]::WriteAllText($cmdPath, $Cmd.Trim() + "`n", $Utf8NoBom)
    $deadline = [DateTime]::UtcNow.AddMilliseconds($TimeoutMs)
    while ([DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 60
        if (-not (Test-Path -LiteralPath $replPath)) { continue }
        $now = (Get-Item -LiteralPath $replPath).LastWriteTimeUtc
        if ($before -eq $null -or $now -gt $before) {
            Start-Sleep -Milliseconds 30
            return (Get-Content -LiteralPath $replPath -Raw -Encoding UTF8)
        }
    }
    return "TIMEOUT waiting for [$Mod]: $Cmd"
}

function Parse-Flag {
    param([string]$Text, [string]$Key, [bool]$Default = $false)
    if ($Text -match "(?i)\b$Key\s*=\s*(True|False)\b") {
        return ($Matches[1] -ieq 'True')
    }
    return $Default
}

function Get-ClientClickPoint {
    $info = & $GameTools info 2>&1 | Out-String
    if ($info -match 'client\s*=\s*(\d+)x(\d+)') {
        $w = [int]$Matches[1]
        $h = [int]$Matches[2]
        return @([int]($w * 0.45), [int]($h * 0.84), $w, $h)
    }
    return @(860, 900, 1910, 1070)
}

$clickPt = $null
if ($Mode -eq 'Input') {
    if (-not (Test-Path -LiteralPath $GameTools)) {
        throw "GameTools.exe not found: $GameTools"
    }
    $clickPt = Get-ClientClickPoint
    & $GameTools focus | Out-Null
}

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$actions = 0
$lastMovie = $false
$lastTalk = $false
$lastBattle = $false
$lastUiSelect = $false
$lastUiMovie = $false

while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
    $qs = Invoke-Repl -Mod 'QuickSave' -Cmd 'qsl status' -TimeoutMs 5000
    if ($qs -like 'TIMEOUT*') {
        Start-Sleep -Milliseconds 300
        continue
    }

    $inMovie = Parse-Flag -Text $qs -Key 'Movie' -Default $true
    $inTalk = Parse-Flag -Text $qs -Key 'PlayerTalk' -Default $true
    $inBattle = Parse-Flag -Text $qs -Key 'Battle' -Default $false
    $lastMovie = $inMovie
    $lastTalk = $inTalk
    $lastBattle = $inBattle

    if (-not $inMovie -and -not $inTalk -and -not $inBattle) {
        $elapsed = $sw.Elapsed.TotalSeconds.ToString('0.0')
        Write-Output "DONE: free-roam reached (actions=$actions, mode=$Mode, elapsed=${elapsed}s)"
        exit 0
    }

    if ($inBattle) {
        Write-Output "PAUSED: battle active (actions=$actions)"
        exit 3
    }

    $selRes = Invoke-Repl -Mod 'WuxiaMap' -Cmd 'get Heluo.Wulin.UI.UITalk m_bSelect' -TimeoutMs 3000
    $uiSelect = Parse-Flag -Text $selRes -Key 'm_bSelect' -Default $false
    $lastUiSelect = $uiSelect
    if ($uiSelect) {
        Write-Output "PAUSED: dialogue choice detected (m_bSelect=True, actions=$actions)"
        exit 2
    }

    $movRes = Invoke-Repl -Mod 'WuxiaMap' -Cmd 'get Heluo.Wulin.UI.UITalk m_bMovie' -TimeoutMs 3000
    $uiMovie = Parse-Flag -Text $movRes -Key 'm_bMovie' -Default $false
    $lastUiMovie = $uiMovie

    if ($uiMovie -or $inTalk) {
        if ($Mode -eq 'Input') {
            & $GameTools click $clickPt[0] $clickPt[1] --client --hold 75 --delay 50 | Out-Null
        } else {
            Invoke-Repl -Mod 'WuxiaMap' -Cmd 'call Heluo.Wulin.UI.UITalk ClickBackOnClick null' -TimeoutMs 3000 | Out-Null
        }
        $actions++
        Start-Sleep -Milliseconds $ClickIntervalMs
        continue
    }

    if ($inMovie -and $SkipMovie) {
        if ($Mode -eq 'Input') {
            & $GameTools focus | Out-Null
            & $GameTools key Q --hold 80 | Out-Null
        }
        $actions++
        Start-Sleep -Milliseconds 350
        continue
    }

    # Overworld/cutscene walk animation between lines
    Start-Sleep -Milliseconds 350
}

$elapsedTot = $sw.Elapsed.TotalSeconds.ToString('0.0')
Write-Output "TIMEOUT after ${elapsedTot}s (actions=$actions, Movie=$lastMovie, PlayerTalk=$lastTalk, Battle=$lastBattle, UITalk.m_bMovie=$lastUiMovie, UITalk.m_bSelect=$lastUiSelect)"
exit 1
