<#
  Build-Guides.ps1 - 零外部依赖将 Common\docs\guides\01..10 编译为离线单文件 HTML 攻略手册。

  特性：
    * 纯 PowerShell 5.1 驱动，无 Node / Python / CDN 依赖，断网双击即可流畅阅读
    * 支持深青水墨（默认）与宣纸护眼双主题切换
    * 左侧十章导航 + 当前章二级/三级小节大纲 + 移动端折叠抽屉
    * 全书毫秒级关键词检索与片段高亮跳转；跨章相对 .md 链接自动重映射为页内切换

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Build-Guides.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Build-Guides.ps1 -OutFile "_site\index.html"
#>
param(
  [string]$RepoRoot = '',
  [string]$OutFile = '',
  [string]$Title = '《侠客风云传》全攻略手册 · WuXiaMods'
)
$ErrorActionPreference = 'Stop'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

if (-not $RepoRoot) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')
$guidesDir = Join-Path (Join-Path (Join-Path $RepoRoot 'Common') 'docs') 'guides'
if (-not (Test-Path -LiteralPath $guidesDir -PathType Container)) {
  throw "攻略目录不存在: $guidesDir"
}

if ([string]::IsNullOrWhiteSpace($OutFile)) {
  $OutFile = Join-Path (Join-Path $RepoRoot 'dist') '侠客风云传全攻略手册.html'
}
$OutFile = [System.IO.Path]::GetFullPath($OutFile)
New-Item -ItemType Directory -Force (Split-Path -Parent $OutFile) | Out-Null

function HtmlEncode([string]$s) {
  if ($null -eq $s) { return '' }
  return [System.Net.WebUtility]::HtmlEncode($s)
}

function Strip-InlineEscapes([string]$s) {
  if ($null -eq $s) { return '' }
  # 仅还原为避免 GFM 删除线误判而加的反斜杠转义，用于目录/搜索纯文本
  return $s.Replace('\~', '~')
}

function Format-InlineMarkdown([string]$raw, [hashtable]$FileToChapterId) {
  if ([string]::IsNullOrEmpty($raw)) { return '' }

  # 1. 先提取行内代码 `...` 为占位符，避免内部符号被加粗/链接规则误解析
  $codeTokens = New-Object System.Collections.Generic.List[string]
  $step1 = [regex]::Replace($raw, '`([^`]+)`', {
    param($m)
    $idx = $codeTokens.Count
    [void]$codeTokens.Add('<code>' + (HtmlEncode $m.Groups[1].Value) + '</code>')
    return "$([char]1)CODE$idx$([char]2)"
  })

  # 2. 提取 Markdown 链接 [text](href)
  $linkTokens = New-Object System.Collections.Generic.List[string]
  $step2 = [regex]::Replace($step1, '\[([^\]]+)\]\(([^)]+)\)', {
    param($m)
    $text = HtmlEncode $m.Groups[1].Value
    $href = $m.Groups[2].Value.Trim()
    $idx = $linkTokens.Count
    $filePart = ($href -split '#')[0]
    $leaf = [System.IO.Path]::GetFileName($filePart)
    if ($FileToChapterId.ContainsKey($leaf)) {
      $chId = $FileToChapterId[$leaf]
      [void]$linkTokens.Add("<a href=`"#$chId`" data-chapter=`"$chId`" class=`"ch-link`">$text</a>")
    } elseif ($href -match '^https?://') {
      $safeHref = HtmlEncode $href
      [void]$linkTokens.Add("<a href=`"$safeHref`" target=`"_blank`" rel=`"noopener noreferrer`">$text</a>")
    } elseif ($href.StartsWith('#')) {
      $safeHref = HtmlEncode $href
      [void]$linkTokens.Add("<a href=`"$safeHref`">$text</a>")
    } else {
      [void]$linkTokens.Add("<span class=`"ref-path`">$text</span>")
    }
    return "$([char]1)LINK$idx$([char]2)"
  })

  # 3. 转义剩余文本并应用粗体 / 删除线 / 斜体
  $esc = HtmlEncode $step2
  # Markdown 反斜杠转义：\~ 表示字面量波浪号，先换成实体，避免被删除线规则吞掉
  $esc = $esc.Replace('\~', '&#126;')
  $esc = [regex]::Replace($esc, '\*\*([^*]+)\*\*', '<strong>$1</strong>')
  $esc = [regex]::Replace($esc, '~~([^~]+)~~', '<del>$1</del>')
  $esc = [regex]::Replace($esc, '(?<![\\*\w])\*([^*]+)\*(?![\w*])', '<em>$1</em>')

  # 4. 还原链接与代码占位符
  $esc = [regex]::Replace($esc, "$([char]1)LINK(\d+)$([char]2)", {
    param($m)
    return $linkTokens[[int]$m.Groups[1].Value]
  })
  $esc = [regex]::Replace($esc, "$([char]1)CODE(\d+)$([char]2)", {
    param($m)
    return $codeTokens[[int]$m.Groups[1].Value]
  })
  return $esc
}

function Parse-TableRow([string]$line) {
  $t = $line.Trim()
  if ($t.StartsWith('|')) { $t = $t.Substring(1) }
  if ($t.EndsWith('|')) { $t = $t.Substring(0, $t.Length - 1) }
  $cells = $t.Split('|')
  $out = New-Object System.Collections.Generic.List[string]
  foreach ($c in $cells) { [void]$out.Add($c.Trim()) }
  return ,$out.ToArray()
}

function Convert-GuideMarkdown([string]$mdText, [string]$chId, [hashtable]$FileToChapterId) {
  $lines = $mdText -replace "`r`n", "`n" -split "`n"
  $sb = New-Object System.Text.StringBuilder
  $toc = New-Object System.Collections.Generic.List[object]
  $plain = New-Object System.Text.StringBuilder
  $secIdx = 0

  $i = 0
  $n = $lines.Count
  while ($i -lt $n) {
    $line = $lines[$i]
    $trim = $line.Trim()

    # 空行
    if ($trim.Length -eq 0) { $i++; continue }

    # 围栏代码块
    if ($trim -match '^```(.*)$') {
      $lang = $Matches[1].Trim()
      $i++
      $codeLines = New-Object System.Collections.Generic.List[string]
      while ($i -lt $n -and $lines[$i].Trim() -notmatch '^```') {
        [void]$codeLines.Add($lines[$i])
        [void]$plain.AppendLine($lines[$i])
        $i++
      }
      if ($i -lt $n) { $i++ }
      $cls = if ($lang) { " class=`"lang-$(HtmlEncode $lang)`"" } else { '' }
      [void]$sb.AppendLine("<pre><code$cls>" + (HtmlEncode ($codeLines -join "`n")) + "</code></pre>")
      continue
    }

    # 水平分割线
    if ($trim -match '^(-{3,}|\*{3,}|_{3,})$') {
      [void]$sb.AppendLine('<hr />')
      $i++
      continue
    }

    # 标题 H1 - H4
    if ($trim -match '^(#{1,4})\s+(.+)$') {
      $lvl = $Matches[1].Length
      $txt = $Matches[2].Trim()
      $secIdx++
      $aid = "sec-$chId-$secIdx"
      $inner = Format-InlineMarkdown $txt $FileToChapterId
      [void]$sb.AppendLine("<h$lvl id=`"$aid`">$inner</h$lvl>")
      [void]$plain.AppendLine($txt)
      if ($lvl -eq 2 -or $lvl -eq 3) {
        [void]$toc.Add(@{ id = $aid; level = $lvl; text = (Strip-InlineEscapes $txt) })
      }
      $i++
      continue
    }

    # 引用块
    if ($trim.StartsWith('>')) {
      $qLines = New-Object System.Collections.Generic.List[string]
      while ($i -lt $n -and $lines[$i].Trim().StartsWith('>')) {
        $ql = $lines[$i].Trim().Substring(1).TrimStart()
        [void]$qLines.Add($ql)
        [void]$plain.AppendLine($ql)
        $i++
      }
      $qHtml = ($qLines | ForEach-Object { Format-InlineMarkdown $_ $FileToChapterId }) -join '<br />'
      [void]$sb.AppendLine("<blockquote>$qHtml</blockquote>")
      continue
    }

    # GFM 表格
    if ($trim.StartsWith('|') -and ($i + 1 -lt $n) -and ($lines[$i + 1].Trim() -match '^\|?[\s:\-|]+\|[\s:\-|]*$')) {
      $headers = Parse-TableRow $trim
      $i += 2
      [void]$sb.AppendLine('<div class="table-wrap"><table><thead><tr>')
      foreach ($h in $headers) {
        [void]$sb.Append('<th>').Append((Format-InlineMarkdown $h $FileToChapterId)).Append('</th>')
        [void]$plain.Append($h).Append(' ')
      }
      [void]$plain.AppendLine('')
      [void]$sb.AppendLine('</tr></thead><tbody>')
      while ($i -lt $n -and $lines[$i].Trim().StartsWith('|')) {
        $row = Parse-TableRow $lines[$i].Trim()
        [void]$sb.Append('<tr>')
        for ($c = 0; $c -lt $headers.Count; $c++) {
          $cell = if ($c -lt $row.Count) { $row[$c] } else { '' }
          [void]$sb.Append('<td>').Append((Format-InlineMarkdown $cell $FileToChapterId)).Append('</td>')
          [void]$plain.Append($cell).Append(' ')
        }
        [void]$plain.AppendLine('')
        [void]$sb.AppendLine('</tr>')
        $i++
      }
      [void]$sb.AppendLine('</tbody></table></div>')
      continue
    }

    # 无序列表
    if ($trim -match '^[-*+]\s+(.+)$') {
      [void]$sb.AppendLine('<ul>')
      while ($i -lt $n -and $lines[$i].Trim() -match '^[-*+]\s+(.+)$') {
        $item = $Matches[1]
        [void]$plain.AppendLine($item)
        [void]$sb.AppendLine('<li>' + (Format-InlineMarkdown $item $FileToChapterId) + '</li>')
        $i++
      }
      [void]$sb.AppendLine('</ul>')
      continue
    }

    # 有序列表
    if ($trim -match '^\d+\.\s+(.+)$') {
      [void]$sb.AppendLine('<ol>')
      while ($i -lt $n -and $lines[$i].Trim() -match '^\d+\.\s+(.+)$') {
        $item = $Matches[1]
        [void]$plain.AppendLine($item)
        [void]$sb.AppendLine('<li>' + (Format-InlineMarkdown $item $FileToChapterId) + '</li>')
        $i++
      }
      [void]$sb.AppendLine('</ol>')
      continue
    }

    # 普通段落（合并连续非特殊行）
    $para = New-Object System.Collections.Generic.List[string]
    while ($i -lt $n) {
      $pt = $lines[$i].Trim()
      if ($pt.Length -eq 0 -or $pt -match '^```' -or $pt -match '^#{1,4}\s+' -or
          $pt.StartsWith('>') -or $pt.StartsWith('|') -or $pt -match '^[-*+]\s+' -or
          $pt -match '^\d+\.\s+' -or $pt -match '^(-{3,}|\*{3,}|_{3,})$') { break }
      [void]$para.Add($pt)
      [void]$plain.AppendLine($pt)
      $i++
    }
    $pHtml = ($para | ForEach-Object { Format-InlineMarkdown $_ $FileToChapterId }) -join '<br />'
    [void]$sb.AppendLine("<p>$pHtml</p>")
  }

  return @{
    html  = $sb.ToString()
    plain = (Strip-InlineEscapes $plain.ToString())
    toc   = $toc.ToArray()
  }
}

$mdFiles = @()
$readmePath = Join-Path $guidesDir 'README.md'
if (Test-Path -LiteralPath $readmePath -PathType Leaf) {
  $mdFiles += Get-Item -LiteralPath $readmePath
}
$numbered = Get-ChildItem -LiteralPath $guidesDir -Filter '*.md' -File |
  Where-Object { $_.Name -ne 'README.md' } |
  Sort-Object Name
$mdFiles += $numbered

$fileToChapterId = @{}
$idx = 0
foreach ($f in $mdFiles) {
  $chId = if ($f.Name -eq 'README.md') { 'ch-00' } elseif ($f.Name -match '^(\d{2})-') { "ch-$($Matches[1])" } else { "ch-$idx" }
  $fileToChapterId[$f.Name] = $chId
  $idx++
}

$chapters = New-Object System.Collections.Generic.List[object]
foreach ($f in $mdFiles) {
  $raw = [System.IO.File]::ReadAllText($f.FullName, $utf8NoBom)
  $chId = $fileToChapterId[$f.Name]
  $numLabel = if ($f.Name -eq 'README.md') { '总览' } elseif ($f.Name -match '^(\d{2})-') { $Matches[1] } else { '' }
  $titleLine = ($raw -split "`r?`n" | Where-Object { $_ -match '^#\s+(.+)$' } | Select-Object -First 1)
  $chTitle = if ($titleLine -and $titleLine -match '^#\s+(.+)$') { Strip-InlineEscapes ($Matches[1].Trim()) } else { [System.IO.Path]::GetFileNameWithoutExtension($f.Name) }
  $shortNav = if ($f.Name -eq 'README.md') { '攻略总览与使用方法' } else { ([System.IO.Path]::GetFileNameWithoutExtension($f.Name) -replace '^\d{2}-', '') }

  $parsed = Convert-GuideMarkdown -mdText $raw -chId $chId -FileToChapterId $fileToChapterId
  [void]$chapters.Add(@{
    id       = $chId
    num      = $numLabel
    navTitle = $shortNav
    title    = $chTitle
    filename = $f.Name
    html     = $parsed.html
    plain    = $parsed.plain
    toc      = $parsed.toc
  })
}

$jsonData = ($chapters.ToArray() | ConvertTo-Json -Depth 6 -Compress)
# 防止脚本内容中出现 </script> 意外闭合标签
$jsonData = $jsonData.Replace('</', '<\/')

$escapedTitle = HtmlEncode $Title

$htmlTemplate = @'
<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1.0" />
<title>__TITLE__</title>
<style>
  :root {
    --bg: #0c171b;
    --bg-panel: #112228;
    --bg-card: #152b32;
    --bg-hover: #1b3841;
    --border: #244f58;
    --text: #e3eceb;
    --text-muted: #98b4b2;
    --gold: #f0ca69;
    --teal: #38c9c2;
    --code-bg: #081014;
    --mark-bg: rgba(240, 202, 105, 0.34);
    --mark-fg: #fff4cc;
    --shadow: 0 8px 28px rgba(0,0,0,0.45);
  }
  body.light {
    --bg: #f6f1e6;
    --bg-panel: #efe7d6;
    --bg-card: #faf6ed;
    --bg-hover: #e5dac3;
    --border: #ccbda1;
    --text: #222d2e;
    --text-muted: #5a6a68;
    --gold: #9e6b0f;
    --teal: #0e7c7b;
    --code-bg: #ece3d0;
    --mark-bg: rgba(235, 179, 52, 0.42);
    --mark-fg: #3b2600;
    --shadow: 0 4px 18px rgba(60,40,10,0.10);
  }
  * { box-sizing: border-box; }
  html, body { margin: 0; padding: 0; height: 100%; font-family: "Microsoft YaHei", "PingFang SC", -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif; background: var(--bg); color: var(--text); }
  a { color: var(--teal); text-decoration: none; }
  a:hover { text-decoration: underline; }
  .layout { display: flex; min-height: 100vh; }
  .sidebar {
    width: 310px; flex-shrink: 0; background: var(--bg-panel); border-right: 1px solid var(--border);
    display: flex; flex-direction: column; position: sticky; top: 0; height: 100vh; overflow: hidden;
  }
  .brand { padding: 18px 18px 12px; border-bottom: 1px solid var(--border); }
  .brand h1 { margin: 0; font-size: 18px; color: var(--gold); letter-spacing: 0.5px; }
  .brand .sub { font-size: 12px; color: var(--text-muted); margin-top: 4px; line-height: 1.45; }
  .search-box { padding: 12px 14px; border-bottom: 1px solid var(--border); display: flex; gap: 6px; align-items: center; }
  .search-box input {
    flex: 1; padding: 7px 10px; border-radius: 7px; border: 1px solid var(--border);
    background: var(--bg); color: var(--text); font-size: 13px; outline: none;
  }
  .search-box input:focus { border-color: var(--teal); }
  .btn {
    border: 1px solid var(--border); background: var(--bg-card); color: var(--text);
    border-radius: 7px; padding: 6px 10px; font-size: 12px; cursor: pointer; white-space: nowrap;
  }
  .btn:hover { background: var(--bg-hover); border-color: var(--teal); }
  .nav-scroll { flex: 1; overflow-y: auto; padding: 10px 10px 24px; }
  .nav-item {
    display: flex; align-items: center; gap: 8px; width: 100%; text-align: left;
    padding: 9px 10px; margin-bottom: 4px; border-radius: 8px; border: 1px solid transparent;
    background: transparent; color: var(--text); cursor: pointer; font-size: 13.5px; line-height: 1.35;
  }
  .nav-item:hover { background: var(--bg-hover); }
  .nav-item.active { background: var(--bg-card); border-color: var(--teal); color: var(--gold); font-weight: 600; }
  .nav-num {
    display: inline-block; min-width: 34px; text-align: center; padding: 2px 5px; border-radius: 5px;
    font-size: 11px; background: rgba(56, 201, 194, 0.14); color: var(--teal); flex-shrink: 0;
  }
  .toc-box { margin: 4px 0 10px 14px; padding-left: 10px; border-left: 2px solid var(--border); }
  .toc-link {
    display: block; padding: 4px 6px; font-size: 12.5px; color: var(--text-muted); border-radius: 5px;
    white-space: nowrap; overflow: hidden; text-overflow: ellipsis;
  }
  .toc-link:hover { color: var(--text); background: var(--bg-hover); text-decoration: none; }
  .toc-link.lvl3 { padding-left: 18px; font-size: 12px; opacity: 0.9; }
  .main { flex: 1; min-width: 0; display: flex; flex-direction: column; }
  .topbar {
    position: sticky; top: 0; z-index: 20; background: var(--bg-panel); border-bottom: 1px solid var(--border);
    padding: 10px 24px; display: flex; align-items: center; justify-content: space-between; gap: 12px;
  }
  .tip-pill { font-size: 12.5px; color: var(--text-muted); }
  .tip-pill strong { color: var(--gold); }
  .topbar-actions { display: flex; gap: 8px; align-items: center; }
  .menu-toggle { display: none; }
  .content-wrap { max-width: 1040px; width: 100%; margin: 0 auto; padding: 24px 32px 64px; }
  .search-results {
    background: var(--bg-card); border: 1px solid var(--teal); border-radius: 12px; padding: 16px 20px;
    margin-bottom: 22px; box-shadow: var(--shadow);
  }
  .search-results h3 { margin: 0 0 12px; color: var(--gold); font-size: 15px; }
  .sr-item {
    padding: 10px 12px; border-radius: 8px; border: 1px solid var(--border); margin-bottom: 8px;
    cursor: pointer; background: var(--bg-panel);
  }
  .sr-item:hover { border-color: var(--teal); background: var(--bg-hover); }
  .sr-title { font-size: 13.5px; font-weight: 600; color: var(--gold); margin-bottom: 4px; }
  .sr-snip { font-size: 12.5px; color: var(--text-muted); line-height: 1.5; word-break: break-all; }
  article h1 { font-size: 26px; color: var(--gold); margin: 0 0 16px; padding-bottom: 10px; border-bottom: 2px solid var(--border); }
  article h2 { font-size: 20px; color: var(--gold); margin: 28px 0 12px; padding-left: 10px; border-left: 4px solid var(--teal); }
  article h3 { font-size: 16.5px; color: var(--teal); margin: 20px 0 8px; }
  article h4 { font-size: 15px; color: var(--text); margin: 16px 0 6px; }
  article p, article li { font-size: 14.5px; line-height: 1.75; }
  article ul, article ol { padding-left: 22px; }
  article blockquote {
    margin: 14px 0; padding: 10px 16px; border-left: 4px solid var(--gold);
    background: var(--bg-card); border-radius: 0 8px 8px 0; color: var(--text-muted); font-size: 13.5px; line-height: 1.65;
  }
  article code {
    font-family: Consolas, "Courier New", monospace; background: var(--code-bg);
    padding: 2px 6px; border-radius: 4px; font-size: 13px; color: var(--teal);
  }
  article pre {
    background: var(--code-bg); border: 1px solid var(--border); border-radius: 10px;
    padding: 14px 16px; overflow-x: auto; line-height: 1.55;
  }
  article pre code { background: none; padding: 0; color: var(--text); }
  .table-wrap { overflow-x: auto; margin: 14px 0; border-radius: 10px; border: 1px solid var(--border); }
  table { width: 100%; border-collapse: collapse; font-size: 13.5px; background: var(--bg-card); }
  th, td { padding: 8px 12px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: top; line-height: 1.55; }
  th { background: var(--bg-panel); color: var(--gold); font-weight: 600; white-space: nowrap; }
  tr:last-child td { border-bottom: none; }
  tr:hover td { background: var(--bg-hover); }
  hr { border: none; border-top: 1px solid var(--border); margin: 22px 0; }
  mark { background: var(--mark-bg); color: var(--mark-fg); padding: 1px 3px; border-radius: 3px; }
  .chapter-pager {
    display: flex; justify-content: space-between; gap: 12px; margin-top: 36px; padding-top: 18px; border-top: 1px solid var(--border);
  }
  @media (max-width: 900px) {
    .sidebar { position: fixed; left: -320px; z-index: 40; transition: left 0.2s ease; box-shadow: var(--shadow); }
    .sidebar.open { left: 0; }
    .menu-toggle { display: inline-block; }
    .content-wrap { padding: 18px 16px 48px; }
  }
</style>
</head>
<body>
<div class="layout">
  <aside class="sidebar" id="sidebar">
    <div class="brand">
      <h1>《侠客风云传》全攻略手册</h1>
      <div class="sub">WuXiaMods 离线整合版 · 数据对照游戏实机验证</div>
    </div>
    <div class="search-box">
      <input type="search" id="searchInput" placeholder="搜武功/人物/宝箱/结局..." />
      <button class="btn" id="clearSearchBtn" title="清空搜索">×</button>
    </div>
    <div class="nav-scroll" id="navList"></div>
  </aside>

  <main class="main">
    <div class="topbar">
      <div style="display:flex;align-items:center;gap:10px;">
        <button class="btn menu-toggle" id="menuBtn">☰ 目录</button>
        <div class="tip-pill">游戏内提示：按 <strong>F9</strong> 启用「武林通鉴」后，按 <strong>F1</strong> 可实时对照当前存档进度与数值</div>
      </div>
      <div class="topbar-actions">
        <button class="btn" id="themeBtn">☀ 宣纸浅色</button>
      </div>
    </div>

    <div class="content-wrap">
      <div id="searchPanel" class="search-results" style="display:none;"></div>
      <article id="articleRoot"></article>
      <div class="chapter-pager" id="pager"></div>
    </div>
  </main>
</div>

<script>
const CHAPTERS = __CHAPTERS_JSON__;
let activeId = (location.hash && location.hash.startsWith('#ch-')) ? location.hash.slice(1) : (CHAPTERS[0] ? CHAPTERS[0].id : '');
let activeQuery = '';

function escapeHtml(s) {
  return String(s).replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;');
}

function renderNav() {
  const nav = document.getElementById('navList');
  let out = '';
  for (const ch of CHAPTERS) {
    const isAct = ch.id === activeId;
    out += '<button class="nav-item' + (isAct ? ' active' : '') + '" onclick="selectChapter(\'' + ch.id + '\')">'
        + '<span class="nav-num">' + escapeHtml(ch.num || '导读') + '</span>'
        + '<span>' + escapeHtml(ch.navTitle) + '</span></button>';
    if (isAct && ch.toc && ch.toc.length > 0) {
      out += '<div class="toc-box">';
      for (const t of ch.toc) {
        out += '<a class="toc-link lvl' + t.level + '" href="#' + t.id + '" onclick="jumpAnchor(\'' + t.id + '\');return false;">'
            + escapeHtml(t.text) + '</a>';
      }
      out += '</div>';
    }
  }
  nav.innerHTML = out;
}

function highlightHtmlText(container, query) {
  if (!query || query.trim().length < 2) return;
  const terms = query.trim().split(/\s+/).filter(Boolean).map(t => t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
  if (!terms.length) return;
  const re = new RegExp('(' + terms.join('|') + ')', 'gi');
  const walker = document.createTreeWalker(container, NodeFilter.SHOW_TEXT, null);
  const nodes = [];
  let n;
  while ((n = walker.nextNode())) {
    if (n.parentElement && ['CODE', 'PRE', 'SCRIPT', 'STYLE', 'MARK'].includes(n.parentElement.tagName)) continue;
    if (re.test(n.nodeValue)) nodes.push(n);
    re.lastIndex = 0;
  }
  for (const textNode of nodes.slice(0, 120)) {
    const span = document.createElement('span');
    span.innerHTML = escapeHtml(textNode.nodeValue).replace(re, '<mark>$1</mark>');
    textNode.parentNode.replaceChild(span, textNode);
  }
}

function renderChapter(scrollTop) {
  const idx = Math.max(0, CHAPTERS.findIndex(c => c.id === activeId));
  const ch = CHAPTERS[idx];
  if (!ch) return;
  activeId = ch.id;
  const art = document.getElementById('articleRoot');
  art.innerHTML = ch.html;
  if (activeQuery) highlightHtmlText(art, activeQuery);

  const pager = document.getElementById('pager');
  let pHtml = '<div>';
  if (idx > 0) pHtml += '<button class="btn" onclick="selectChapter(\'' + CHAPTERS[idx - 1].id + '\')">← 上一章：' + escapeHtml(CHAPTERS[idx - 1].navTitle) + '</button>';
  pHtml += '</div><div>';
  if (idx + 1 < CHAPTERS.length) pHtml += '<button class="btn" onclick="selectChapter(\'' + CHAPTERS[idx + 1].id + '\')">下一章：' + escapeHtml(CHAPTERS[idx + 1].navTitle) + ' →</button>';
  pHtml += '</div>';
  pager.innerHTML = pHtml;

  renderNav();
  if (scrollTop) window.scrollTo({ top: 0, behavior: 'instant' });
}

function selectChapter(id, queryToFocus) {
  activeId = id;
  if (typeof queryToFocus === 'string') activeQuery = queryToFocus;
  try { history.replaceState(null, '', '#' + id); } catch (e) {}
  document.getElementById('sidebar').classList.remove('open');
  renderChapter(true);
  if (activeQuery) {
    const firstMark = document.querySelector('#articleRoot mark');
    if (firstMark) firstMark.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }
}

function jumpAnchor(aid) {
  document.getElementById('sidebar').classList.remove('open');
  const el = document.getElementById(aid);
  if (el) el.scrollIntoView({ behavior: 'smooth', block: 'start' });
}

function runSearch(q) {
  activeQuery = (q || '').trim();
  const panel = document.getElementById('searchPanel');
  if (activeQuery.length < 1) {
    panel.style.display = 'none';
    panel.innerHTML = '';
    renderChapter(false);
    return;
  }
  const terms = activeQuery.toLowerCase().split(/\s+/).filter(Boolean);
  const hits = [];
  for (const ch of CHAPTERS) {
    const low = (ch.title + '\n' + ch.plain).toLowerCase();
    if (!terms.every(t => low.includes(t))) continue;
    const pos = low.indexOf(terms[0]);
    const start = Math.max(0, pos - 40);
    const rawSnip = (ch.title + '\n' + ch.plain).slice(start, start + 140).replace(/\s+/g, ' ');
    hits.push({ ch, snip: rawSnip });
  }
  if (!hits.length) {
    panel.style.display = 'block';
    panel.innerHTML = '<h3>未找到包含「' + escapeHtml(activeQuery) + '」的攻略内容</h3>';
    return;
  }
  let html = '<h3>全书检索命中 ' + hits.length + ' 章（点击直达）</h3>';
  for (const h of hits) {
    let sn = escapeHtml(h.snip);
    for (const t of terms) {
      const re = new RegExp('(' + t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + ')', 'gi');
      sn = sn.replace(re, '<mark>$1</mark>');
    }
    html += '<div class="sr-item" onclick="selectChapter(\'' + h.ch.id + '\', ' + JSON.stringify(activeQuery) + ')">'
         + '<div class="sr-title">[' + escapeHtml(h.ch.num || '总览') + '] ' + escapeHtml(h.ch.navTitle) + '</div>'
         + '<div class="sr-snip">...' + sn + '...</div></div>';
  }
  panel.style.display = 'block';
  panel.innerHTML = html;
}

document.getElementById('searchInput').addEventListener('input', e => runSearch(e.target.value));
document.getElementById('clearSearchBtn').addEventListener('click', () => {
  document.getElementById('searchInput').value = '';
  runSearch('');
});
document.getElementById('menuBtn').addEventListener('click', () => {
  document.getElementById('sidebar').classList.toggle('open');
});
const themeBtn = document.getElementById('themeBtn');
function applyTheme(isLight) {
  document.body.classList.toggle('light', isLight);
  themeBtn.textContent = isLight ? '🌙 水墨深青' : '☀ 宣纸浅色';
  try { localStorage.setItem('wuxia_guide_light', isLight ? '1' : '0'); } catch (e) {}
}
themeBtn.addEventListener('click', () => applyTheme(!document.body.classList.contains('light')));
try { if (localStorage.getItem('wuxia_guide_light') === '1') applyTheme(true); } catch (e) {}

renderChapter(false);
</script>
</body>
</html>
'@

$finalHtml = $htmlTemplate.Replace('__TITLE__', $escapedTitle).Replace('__CHAPTERS_JSON__', $jsonData)
[System.IO.File]::WriteAllText($OutFile, $finalHtml, $utf8NoBom)
$sizeKb = [Math]::Round((Get-Item -LiteralPath $OutFile).Length / 1024.0, 1)
Write-Host "OK: 已生成离线全攻略手册 -> $OutFile ($($chapters.Count) 章, ${sizeKb} KB)" -ForegroundColor Green
