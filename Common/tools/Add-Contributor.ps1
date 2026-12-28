<#
  Add-Contributor.ps1 - 为既有 Mod 的 modinfo.txt 追加贡献者署名（严格保护原作者 author= 不可变）。

  规则：
    * 读取 .wuxia-author.json（或 -Author 参数）获得当前修改者署名
    * 严禁改动既有 modinfo.txt 的 author=（单原作者不可篡改）
    * 若本人即原作者则提示跳过；否则去重追加至 contributors= 字段

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Add-Contributor.ps1 -Mod QuickBattle
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Add-Contributor.ps1 -ModPath Examples\HelloWuxia -Author Alice
#>
param(
  [string]$Mod = '',
  [string]$ModPath = '',
  [string]$Author = '',
  [string]$RepoRoot = ''
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$common = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

. (Join-Path $PSScriptRoot 'Resolve-Author.ps1')
$prof = Resolve-WuxiaAuthorProfile -RepoRoot $RepoRoot -Author $Author -RequireAuthor

if ([string]::IsNullOrWhiteSpace($ModPath)) {
  if ([string]::IsNullOrWhiteSpace($Mod)) { throw '必须提供 -Mod <目录名> 或 -ModPath <目录>' }
  $ModPath = Join-Path $RepoRoot $Mod
}
$ModPath = [System.IO.Path]::GetFullPath($ModPath).TrimEnd('\', '/')
$infoPath = Join-Path $ModPath 'modinfo.txt'
if (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) {
  throw "未找到 modinfo.txt: $infoPath"
}

$rawText = [System.IO.File]::ReadAllText($infoPath, [System.Text.Encoding]::UTF8)
$eol = if ($rawText.Contains("`r`n")) { "`r`n" } else { "`n" }
$hasTrail = $rawText.EndsWith("`n")
$lines = [System.Text.RegularExpressions.Regex]::Split($rawText, '\r?\n')
if ($hasTrail -and $lines.Length -gt 0 -and $lines[$lines.Length - 1] -eq '') {
  $lines = $lines[0..($lines.Length - 2)]
}

$origAuthor = ''
$authorIdx = -1
$contribIdx = -1
$contribs = New-Object System.Collections.Generic.List[string]

for ($i = 0; $i -lt $lines.Length; $i++) {
  $t = $lines[$i].Trim()
  if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
  $eq = $t.IndexOf('=')
  if ($eq -le 0) { continue }
  $k = $t.Substring(0, $eq).Trim().ToLowerInvariant()
  $v = $t.Substring($eq + 1).Trim()
  if ($k -eq 'author') {
    $origAuthor = $v
    $authorIdx = $i
  } elseif ($k -eq 'contributors') {
    $contribIdx = $i
    foreach ($part in $v.Split(',')) {
      $c = $part.Trim()
      if ($c -and -not ($contribs -contains $c)) { [void]$contribs.Add($c) }
    }
  }
}

if (-not $origAuthor) {
  throw "$infoPath 缺少原作者字段 author=，请先修复。"
}

if ([string]::Equals($origAuthor, $prof.Author, [StringComparison]::OrdinalIgnoreCase)) {
  Write-Host "SKIP: 当前作者 '$($prof.Author)' 即为本 Mod 原作者（无需写入 contributors=）。" -ForegroundColor Yellow
  exit 0
}

$already = $false
foreach ($c in $contribs) {
  if ([string]::Equals($c, $prof.Author, [StringComparison]::OrdinalIgnoreCase)) { $already = $true; break }
}
if (-not $already) { [void]$contribs.Add($prof.Author) }

$newContribLine = 'contributors=' + ($contribs -join ',')
$outList = New-Object System.Collections.Generic.List[string]
for ($i = 0; $i -lt $lines.Length; $i++) {
  if ($i -eq $contribIdx) {
    [void]$outList.Add($newContribLine)
  } else {
    [void]$outList.Add($lines[$i])
    if ($contribIdx -lt 0 -and $i -eq $authorIdx) {
      [void]$outList.Add($newContribLine)
    }
  }
}
if ($contribIdx -lt 0 -and $authorIdx -lt 0) { [void]$outList.Add($newContribLine) }

$outText = ($outList.ToArray() -join $eol) + $(if ($hasTrail) { $eol } else { '' })
[System.IO.File]::WriteAllText($infoPath, $outText, $utf8NoBom)

Write-Host "OK: 已保留原作者 '$origAuthor'，$(if ($already) { '贡献者已存在' } else { '追加贡献者' }) '$($prof.Author)' -> $infoPath" -ForegroundColor Green
if ($prof.Email) {
  Write-Host "Git 协作尾注参考: Co-authored-by: $($prof.Author) <$($prof.Email)>" -ForegroundColor Cyan
}
