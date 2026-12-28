<#
  Resolve-Author.ps1 - 统一解析本地 Mod 作者署名、邮箱与可选主页。

  解析优先级（绝不读取 OS 用户名或本机磁盘路径）：
    1. 显式命令行参数（-Author / -Email / -Homepage）
    2. 仓库根目录 .wuxia-author.json（由 Set-AuthorProfile.ps1 生成，不入库）
    3. 仓库局部 git config user.name / user.email
#>

function Get-WuxiaAuthorProfilePath {
  param([string]$RepoRoot = '')
  if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
  }
  return (Join-Path ([System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')) '.wuxia-author.json')
}

function Test-WuxiaValidAuthorName {
  param([string]$Name)
  if ([string]::IsNullOrWhiteSpace($Name)) { return $false }
  $t = $Name.Trim()
  if ($t.Length -lt 2 -or $t.Length -gt 64) { return $false }
  if ($t -in @('WuxiaMod', 'WuXiaMods', 'WuxiaDeveloper', 'YourName', 'TODO', 'Unknown', 'Author', 'Admin', 'Administrator')) {
    return $false
  }
  if ($t -match '[,、;/|&]') { return $false }
  if ($t -match '(?i)[A-Z]:\\|/Users/|\\Users\\') { return $false }
  return $true
}

function Resolve-WuxiaAuthorProfile {
  param(
    [string]$RepoRoot = '',
    [string]$Author = '',
    [string]$Email = '',
    [string]$Homepage = '',
    [switch]$RequireAuthor
  )
  if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
  }
  $RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

  $outAuthor = if ($Author) { $Author.Trim() } else { '' }
  $outEmail = if ($Email) { $Email.Trim() } else { '' }
  $outHomepage = if ($Homepage) { $Homepage.Trim() } else { '' }
  $source = if ($outAuthor) { 'param' } else { '' }

  $profilePath = Get-WuxiaAuthorProfilePath -RepoRoot $RepoRoot
  if (Test-Path -LiteralPath $profilePath -PathType Leaf) {
    try {
      $raw = [System.IO.File]::ReadAllText($profilePath, [System.Text.Encoding]::UTF8)
      $obj = $raw | ConvertFrom-Json
      if ($obj) {
        if (-not $outAuthor -and $obj.author) {
          $outAuthor = ([string]$obj.author).Trim()
          if ($outAuthor) { $source = '.wuxia-author.json' }
        }
        if (-not $outEmail -and $obj.email) { $outEmail = ([string]$obj.email).Trim() }
        if (-not $outHomepage -and $obj.homepage) { $outHomepage = ([string]$obj.homepage).Trim() }
      }
    } catch {
      Write-Warning "解析 $profilePath 失败: $($_.Exception.Message)"
    }
  }

  if (-not $outAuthor -or -not $outEmail) {
    try {
      if (-not $outAuthor) {
        $gn = (& git -C $RepoRoot config user.name 2>$null)
        if ($LASTEXITCODE -eq 0 -and $gn) {
          $cand = ([string]$gn).Trim()
          if (Test-WuxiaValidAuthorName $cand) {
            $outAuthor = $cand
            if (-not $source) { $source = 'git config' }
          }
        }
      }
      if (-not $outEmail) {
        $ge = (& git -C $RepoRoot config user.email 2>$null)
        if ($LASTEXITCODE -eq 0 -and $ge) {
          $outEmail = ([string]$ge).Trim()
        }
      }
    } catch { }
  }

  if ($RequireAuthor -and -not (Test-WuxiaValidAuthorName $outAuthor)) {
    throw "未找到有效作者署名（禁止空值、占位词或多人分隔符）。请先运行 Common\tools\Set-AuthorProfile.ps1 设置本地署名，或通过 -Author 参数显式传入。"
  }

  return [PSCustomObject]@{
    Author      = $outAuthor
    Email       = $outEmail
    Homepage    = $outHomepage
    Source      = $source
    ProfilePath = $profilePath
  }
}
