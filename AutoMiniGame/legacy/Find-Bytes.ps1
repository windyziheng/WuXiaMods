<#
  Find-Bytes.ps1 - fast targeted string search inside large binary files.
  Scans once for a set of patterns (Latin1 / UTF-16LE) and prints context.
#>
param(
  [Parameter(Mandatory=$true)][string]$Path,
  [Parameter(Mandatory=$true)][string[]]$Patterns,
  [int]$Context = 80,
  [int]$MaxHits = 5,
  [switch]$Utf16
)

$Path = (Resolve-Path $Path).Path
$bytes = [System.IO.File]::ReadAllBytes($Path)
$latin = [System.Text.Encoding]::GetEncoding(28591)

if ($Utf16) {
  $hay = [System.Text.Encoding]::Unicode.GetString($bytes)
} else {
  $hay = $latin.GetString($bytes)
}

foreach ($p in $Patterns) {
  $idx = 0; $hits = 0
  while ($true) {
    $i = $hay.IndexOf($p, $idx, [StringComparison]::Ordinal)
    if ($i -lt 0) { break }
    $start = [Math]::Max(0, $i - $Context)
    $len = [Math]::Min($p.Length + $Context * 2, $hay.Length - $start)
    $ctx = $hay.Substring($start, $len) -replace '[^\x20-\x7E]', '.'
    if ($Utf16) { $ctx = $hay.Substring($start, $len) -replace '[^\x20-\x7E\u4e00-\u9fff]', '.' }
    "HIT '{0}' @0x{1:X} : {2}" -f $p, $i, $ctx
    $hits++; $idx = $i + $p.Length
    if ($hits -ge $MaxHits) { "  ... (stopped at $MaxHits hits)"; break }
  }
  if ($hits -eq 0) { "MISS '$p'" }
}
