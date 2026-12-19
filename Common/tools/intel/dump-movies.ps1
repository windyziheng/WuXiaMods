param([string]$Root = '')
if (-not $Root) { $Root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) }
$send = Join-Path $Root 'Common\tools\intel\send.ps1'
$outDir = Join-Path $Root 'Common\docs\intel\reverse\movies'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$scenes = @('Develop','M0000','M0001','M0003','M0004','M0005','M0006','M0007','M0008','M0009','M0010','M0011','M0012','M0013','M0015','M0016','M0017','M0018','M0019','M0020','M0021','M0022','M0023','M0025','M0026','M0027','M0028','M0029','M0030','M0031','M0032','M0033','M0034','M0039')
$summary = @()
foreach ($s in $scenes) {
    $r1 = & powershell -NoProfile -ExecutionPolicy Bypass -File $send -Cmd "call MovieEventMap LoadSceneAllGroup $s" -Timeout 60 2>&1 | Out-String
    Start-Sleep -Milliseconds 300
    $r2 = & powershell -NoProfile -ExecutionPolicy Bypass -File $send -Cmd 'dumpmovie' -Timeout 120 2>&1 | Out-String
    $src = Join-Path $Root 'Mods\AnswerHighlight\analysis\movie-events.txt'
    $dst = Join-Path $outDir "$s.txt"
    if (Test-Path $src) { Copy-Item $src $dst -Force }
    $line = ($r2 -split "`n" | Where-Object { $_ -match 'wrote|no |null|error' } | Select-Object -First 1)
    $summary += "$s : $($line.Trim())"
    Write-Output "$s : $($line.Trim())"
}
$summary | Out-File (Join-Path $outDir '_summary.txt') -Encoding utf8
Write-Output 'DONE'
