<#
  Publish-Guides.ps1 - 一键本地生成全攻略静态站点并推送 gh-pages（自动触发 Cloudflare Pages 部署），
                     可选同步更新 GitHub 仓库 cloudflare-pages Deployment 状态并验证线上可访问性。

  特性：
    * 全程在系统临时隔离目录构建与提交孤立分支，不改动主仓库工作区与当前分支
    * 自动探测仓库 Git 对象格式（sha256 / sha1）与远程地址，零本机路径硬编码
    * 自动探测系统 WinINET 代理（仅在未显式设置 HTTP_PROXY/HTTPS_PROXY 时用于 gh API）
    * 使用 UTF-8 无 BOM 文件向 GitHub Deployments API 传递中文描述，避免 PowerShell 管道乱码

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Publish-Guides.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Publish-Guides.ps1 -SkipPush
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Publish-Guides.ps1 -SkipDeployment -SkipVerify
#>
param(
  [string]$RepoRoot = '',
  [string]$Branch = 'gh-pages',
  [string]$Remote = 'origin',
  [string]$SiteUrl = 'https://wuxiamods.pages.dev/',
  [string]$Environment = 'cloudflare-pages',
  [string]$GhPath = '',
  [switch]$SkipPush,
  [switch]$SkipDeployment,
  [switch]$SkipVerify
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$commonDir = Split-Path -Parent $PSScriptRoot
if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent $commonDir }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')

$buildScript = Join-Path $PSScriptRoot 'Build-Guides.ps1'
if (-not (Test-Path -LiteralPath $buildScript -PathType Leaf)) {
  throw "未找到攻略构建脚本: $buildScript"
}

# 1. 读取仓库元信息（repo slug / git remote / HEAD / object-format / author）
$repoSlug = 'windyziheng/WuXiaMods'
$verFile = Join-Path $commonDir 'version.txt'
if (Test-Path -LiteralPath $verFile -PathType Leaf) {
  foreach ($raw in [System.IO.File]::ReadAllLines($verFile, [System.Text.Encoding]::UTF8)) {
    $t = $raw.Trim()
    if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
    $eq = $t.IndexOf('=')
    if ($eq -gt 0 -and $t.Substring(0, $eq).Trim().ToLowerInvariant() -eq 'repo') {
      $val = $t.Substring($eq + 1).Trim()
      if ($val) { $repoSlug = $val }
    }
  }
}

$remoteUrl = (& git -C $RepoRoot remote get-url $Remote 2>$null | Select-Object -First 1)
if (-not $SkipPush -and [string]::IsNullOrWhiteSpace($remoteUrl)) {
  throw "未找到 Git 远端 '$Remote' (仓库: $RepoRoot)"
}
$headBranch = (& git -C $RepoRoot rev-parse --abbrev-ref HEAD 2>$null | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($headBranch)) { $headBranch = 'master' }
$headSha = (& git -C $RepoRoot rev-parse --short HEAD 2>$null | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($headSha)) { $headSha = 'working-tree' }

$objFmt = (& git -C $RepoRoot rev-parse --show-object-format 2>$null | Select-Object -First 1)
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($objFmt)) { $objFmt = 'sha1' }
$objFmt = $objFmt.Trim().ToLowerInvariant()

$gitUserName  = (& git -C $RepoRoot config user.name 2>$null | Select-Object -First 1)
$gitUserEmail = (& git -C $RepoRoot config user.email 2>$null | Select-Object -First 1)

function Resolve-GhExecutable([string]$explicit) {
  if (-not [string]::IsNullOrWhiteSpace($explicit) -and (Test-Path -LiteralPath $explicit -PathType Leaf)) {
    return $explicit
  }
  $cmd = Get-Command 'gh' -ErrorAction SilentlyContinue
  if ($cmd -and $cmd.Source) { return $cmd.Source }
  $candidates = @(
    (Join-Path $env:USERPROFILE '.gemini\antigravity\bin\gh.cmd'),
    (Join-Path $env:USERPROFILE '.gemini\config\plugins\github\skills\github\scripts\gh.cmd')
  )
  foreach ($c in $candidates) {
    if (Test-Path -LiteralPath $c -PathType Leaf) { return $c }
  }
  return $null
}

function Enable-SystemProxyEnvIfNeeded {
  if (-not [string]::IsNullOrWhiteSpace($env:HTTPS_PROXY) -or -not [string]::IsNullOrWhiteSpace($env:HTTP_PROXY)) {
    return
  }
  try {
    $inet = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings' -ErrorAction SilentlyContinue
    if ($inet -and $inet.ProxyEnable -eq 1 -and -not [string]::IsNullOrWhiteSpace($inet.ProxyServer)) {
      $srv = [string]$inet.ProxyServer
      if ($srv -notmatch '^[a-zA-Z]+://') {
        $srv = "http://$srv"
      }
      $env:HTTP_PROXY = $srv
      $env:HTTPS_PROXY = $srv
    }
  } catch { }
}

$stage = Join-Path $env:TEMP ('wuxia-ghpages-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$depFile = Join-Path $env:TEMP ('wuxia-cfdep-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')
$stFile  = Join-Path $env:TEMP ('wuxia-cfst-'  + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')

try {
  Write-Host '== [1/4] 本地构建并校验静态全攻略手册 ==' -ForegroundColor Cyan
  New-Item -ItemType Directory -Force -Path $stage | Out-Null
  $outFile = Join-Path $stage 'index.html'
  $global:LASTEXITCODE = 0
  & $buildScript -RepoRoot $RepoRoot -OutFile $outFile
  if (-not (Test-Path -LiteralPath $outFile -PathType Leaf)) { throw "未生成输出文件: $outFile" }

  New-Item -ItemType File -Force -Path (Join-Path $stage '.nojekyll') | Out-Null
  $bytes = (Get-Item -LiteralPath $outFile).Length
  if ($bytes -lt 51200) { throw "生成的网页体积异常过小: $bytes bytes" }
  $html = [System.IO.File]::ReadAllText($outFile, [System.Text.Encoding]::UTF8)
  if ($html.IndexOf([char]1) -ge 0 -or $html.IndexOf([char]2) -ge 0 -or $html -match 'u0001(CODE|LINK)') {
    throw '检测到未还原的 Markdown 占位符'
  }
  $kb = [Math]::Round($bytes / 1024.0, 1)
  Write-Host "  校验通过: index.html=$bytes bytes (${kb} KB), .nojekyll=OK, 占位符=0" -ForegroundColor Green

  if ($SkipPush) {
    Write-Host ''
    Write-Host "[演练完成] -SkipPush 已生效，未推送至远端分支 '$Branch'。" -ForegroundColor Green
    return
  }

  Write-Host "== [2/4] 提交并推送孤立分支 $Remote/$Branch ($objFmt) ==" -ForegroundColor Cyan
  & git -C $stage init "--object-format=$objFmt" -b $Branch | Out-Null
  if ($LASTEXITCODE -ne 0) { throw 'git init 失败' }
  if (-not [string]::IsNullOrWhiteSpace($gitUserName))  { & git -C $stage config user.name  $gitUserName }
  if (-not [string]::IsNullOrWhiteSpace($gitUserEmail)) { & git -C $stage config user.email $gitUserEmail }

  & git -C $stage add index.html .nojekyll
  if ($LASTEXITCODE -ne 0) { throw 'git add 失败' }
  & git -C $stage commit -m "发布《侠客风云传》全攻略手册静态站点 (基于 $headBranch $headSha)" | Out-Null
  if ($LASTEXITCODE -ne 0) { throw 'git commit 失败' }
  $pubSha = (& git -C $stage rev-parse --short HEAD 2>$null | Select-Object -First 1)

  & git -C $stage push $remoteUrl "HEAD:refs/heads/$Branch" --force
  if ($LASTEXITCODE -ne 0) { throw "git push 至 $Remote/$Branch 失败" }
  Write-Host "  已推送 $Branch ($pubSha) -> Cloudflare Pages 将自动同步部署" -ForegroundColor Green

  if (-not $SkipDeployment) {
    Write-Host "== [3/4] 同步 GitHub Deployment ($Environment) ==" -ForegroundColor Cyan
    $gh = Resolve-GhExecutable $GhPath
    if (-not $gh) {
      Write-Host '  [提示] 未找到 gh CLI，已跳过 GitHub Deployment 状态同步（不影响 Cloudflare Pages 自动部署）。' -ForegroundColor Yellow
    } else {
      Enable-SystemProxyEnvIfNeeded
      $depObj = @{
        ref               = $Branch
        environment       = $Environment
        description       = "Cloudflare Pages 生产部署：《侠客风云传》全攻略手册 ($headBranch@$headSha)"
        auto_merge        = $false
        required_contexts = @()
      } | ConvertTo-Json -Compress
      [System.IO.File]::WriteAllText($depFile, $depObj, $utf8NoBom)

      $depRes = & $gh api -X POST "repos/$repoSlug/deployments" --input $depFile 2>&1
      if ($LASTEXITCODE -ne 0) {
        Write-Host "  [提示] 同步创建 Deployment 失败（不影响 Cloudflare Pages 部署）: $depRes" -ForegroundColor Yellow
      } else {
        $depId = ($depRes | ConvertFrom-Json).id
        $stObj = @{
          state           = 'success'
          environment     = $Environment
          environment_url = $SiteUrl
          description     = "已推送至 Cloudflare Pages（${kb} KB，基于 $headBranch $headSha）"
        } | ConvertTo-Json -Compress
        [System.IO.File]::WriteAllText($stFile, $stObj, $utf8NoBom)
        & $gh api -X POST "repos/$repoSlug/deployments/$depId/statuses" --input $stFile --jq '{id, state, environment, environment_url}' | Out-Host
        if ($LASTEXITCODE -ne 0) {
          Write-Host "  [提示] 更新 Deployment #$depId 状态失败（不影响站点部署）。" -ForegroundColor Yellow
        } else {
          Write-Host "  已更新 GitHub Deployment #$depId -> success ($SiteUrl)" -ForegroundColor Green
        }
      }
    }
  } else {
    Write-Host '== [3/4] 已按 -SkipDeployment 跳过 GitHub Deployment 同步 ==' -ForegroundColor Gray
  }

  if (-not $SkipVerify) {
    Write-Host "== [4/4] 校验线上站点 ($SiteUrl) ==" -ForegroundColor Cyan
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $resp = Invoke-WebRequest -Uri $SiteUrl -UseBasicParsing -TimeoutSec 20
    $liveHtml = [System.Text.Encoding]::UTF8.GetString($resp.RawContentStream.ToArray())
    $hasTitle = $liveHtml.Contains('《侠客风云传》全攻略手册')
    $hasBadPh = ($liveHtml -match 'u0001(CODE|LINK)')
    if ($resp.StatusCode -ne 200 -or -not $hasTitle -or $hasBadPh) {
      throw "线上页面校验异常: Status=$($resp.StatusCode) HasTitle=$hasTitle BadPlaceholder=$hasBadPh"
    }
    Write-Host "  线上核验通过: HTTP $($resp.StatusCode), $($resp.RawContentLength) bytes, 标题与内容完整" -ForegroundColor Green
  } else {
    Write-Host '== [4/4] 已按 -SkipVerify 跳过线上访问校验 ==' -ForegroundColor Gray
  }

  Write-Host ''
  Write-Host "[完成] 攻略站点已发布：$SiteUrl" -ForegroundColor Green
} finally {
  Remove-Item -LiteralPath $stage   -Recurse -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $depFile -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $stFile  -Force -ErrorAction SilentlyContinue
}
