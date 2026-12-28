<#
  Set-AuthorProfile.ps1 - 保存本地 Mod 作者署名、邮箱与可选主页到 .wuxia-author.json（已加入 .gitignore，不提交）。

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Set-AuthorProfile.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Set-AuthorProfile.ps1 -Author Alice -Email alice@example.com -Homepage https://github.com/alice -SyncGit
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Set-AuthorProfile.ps1 -Show
#>
param(
  [string]$Author = '',
  [string]$Email = '',
  [string]$Homepage = '',
  [string]$RepoRoot = '',
  [switch]$SyncGit,
  [switch]$Show
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$common = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $common }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

. (Join-Path $PSScriptRoot 'Resolve-Author.ps1')
$profilePath = Get-WuxiaAuthorProfilePath -RepoRoot $RepoRoot

if ($Show) {
  $cur = Resolve-WuxiaAuthorProfile -RepoRoot $RepoRoot
  Write-Host "配置文件: $profilePath (exists=$(Test-Path -LiteralPath $profilePath -PathType Leaf))"
  Write-Host "解析来源: $(if ($cur.Source) { $cur.Source } else { '(未配置)' })"
  Write-Host "作者署名: $($cur.Author)"
  Write-Host "邮箱地址: $($cur.Email)"
  Write-Host "主页链接: $($cur.Homepage)"
  exit 0
}

$existing = Resolve-WuxiaAuthorProfile -RepoRoot $RepoRoot
if ([string]::IsNullOrWhiteSpace($Author)) {
  $promptHint = if ($existing.Author) { "作者署名（直接回车保持 '$($existing.Author)'）" } else { '请输入作者署名（单人署名，不可包含逗号/斜杠）' }
  $inA = Read-Host $promptHint
  $Author = if ([string]::IsNullOrWhiteSpace($inA)) { $existing.Author } else { $inA.Trim() }
}
if (-not (Test-WuxiaValidAuthorName $Author)) {
  throw "非法的作者署名 '$Author'：长度需在 2~64，不能是占位词（如 WuxiaMod/YourName），不能包含多人分隔符或本地路径。"
}

if ([string]::IsNullOrWhiteSpace($Email) -and -not $PSBoundParameters.ContainsKey('Email')) {
  $promptE = if ($existing.Email) { "作者邮箱（用于 git 提交/Co-authored-by，回车保持 '$($existing.Email)'，可选）" } else { '请输入作者邮箱（用于 git 提交/Co-authored-by，可直接回车跳过）' }
  $inE = Read-Host $promptE
  $Email = if ([string]::IsNullOrWhiteSpace($inE)) { $existing.Email } else { $inE.Trim() }
}
if ($Email -and $Email -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') {
  throw "邮箱格式无效: $Email"
}

if ([string]::IsNullOrWhiteSpace($Homepage) -and -not $PSBoundParameters.ContainsKey('Homepage')) {
  $promptH = if ($existing.Homepage) { "作者/Mod 默认主页（回车保持 '$($existing.Homepage)'，可选 https://）" } else { '请输入作者/Mod 默认主页（如 https://github.com/<name>，可直接回车跳过）' }
  $inH = Read-Host $promptH
  $Homepage = if ([string]::IsNullOrWhiteSpace($inH)) { $existing.Homepage } else { $inH.Trim() }
}
if ($Homepage -and $Homepage -notmatch '^https://') {
  throw "主页 URL 必须以 https:// 开头: $Homepage"
}

$obj = [ordered]@{
  author      = $Author.Trim()
  email       = if ($Email) { $Email.Trim() } else { '' }
  homepage    = if ($Homepage) { $Homepage.Trim() } else { '' }
  updated_utc = [DateTime]::UtcNow.ToString('o')
}
$json = $obj | ConvertTo-Json -Depth 3
[System.IO.File]::WriteAllText($profilePath, $json + "`r`n", $utf8NoBom)
Write-Host "OK: 已保存本地作者配置 -> $profilePath（已由 .gitignore 忽略，不会提交到 git）" -ForegroundColor Green

if ($SyncGit) {
  & git -C $RepoRoot config user.name $obj.author
  if ($LASTEXITCODE -ne 0) { throw 'git config user.name 失败' }
  if ($obj.email) {
    & git -C $RepoRoot config user.email $obj.email
    if ($LASTEXITCODE -ne 0) { throw 'git config user.email 失败' }
  }
  Write-Host "OK: 已同步到本仓库局部 git config (user.name=$($obj.author), user.email=$($obj.email))" -ForegroundColor Cyan
}
