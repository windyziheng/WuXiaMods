<#
  Test-Docs.ps1 - 文档规范、GitHub 渲染兼容性与代码↔文档同步静态守卫。

  检查项：
    1. GFM 波浪号转义：正文中成对裸单 ~（非 ~~ 删除线、非 \~ 转义、非代码内）会误渲染为删除线
    2. 相对链接规范：禁止反斜杠 \；目标必须存在；目标必须已被 git 追踪（防止链接到 .gitignore 本地产物造成 GitHub 404）
    3. 隐私与过期地址：拦截常见开发者本机绝对路径与旧仓库地址 github.com/WuXiaMods
    4. CLI 兼容性：禁止在 .md 中写 pwsh（Windows 10/11 默认仅自带 powershell 5.1）
    5. 目录/清单一致性：
       - mods.txt 中每个 Mod 须有 README.md 与 config.schema.txt
       - README.md 须覆盖全部内置 Mod 名与默认启停计数
       - Common/README.md 须列出全部 Common/src/*.cs 与 Common/tools/*.ps1
       - Common/docs/repl.md 须覆盖全部内置 Mod 名
       - 关键测试断言数（TestManager.cs / Test-DataMod.ps1）与文档声明一致
    6. 可选变更联动提示（-Diff）：根据 git 改动文件自动列出提交前应同步检查的文档清单

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Docs.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Docs.ps1 -Diff
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Docs.ps1 -Diff -Staged
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Docs.ps1 -FixTildes
#>
param(
  [string]$RepoRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
  [switch]$Diff,
  [switch]$Staged,
  [switch]$FixTildes
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path.TrimEnd('\')
$fails = New-Object System.Collections.Generic.List[string]
$warns = New-Object System.Collections.Generic.List[string]

function Add-Fail([string]$msg) { $script:fails.Add($msg) }
function Add-Warn([string]$msg) { $script:warns.Add($msg) }

function Get-TrackedFiles([string]$pattern) {
  $args = @('-C', $RepoRoot, '-c', 'core.quotepath=false', 'ls-files', '--cached', '--others', '--exclude-standard')
  if ($pattern) { $args += $pattern }
  $out = & git @args
  if ($LASTEXITCODE -ne 0) { throw "git ls-files failed (exit=$LASTEXITCODE)" }
  return @($out | Where-Object { $_ -and $_.Trim().Length -gt 0 } | Select-Object -Unique)
}

function Strip-InlineCode([string]$line) {
  return ($line -replace '`[^`]*`', '')
}

function Escape-SingleTildesOnLine([string]$line) {
  # 保留行内代码段与 ~~ 删除线，仅转义裸单 ~
  $sb = New-Object System.Text.StringBuilder
  $n = $line.Length
  $i = 0
  while ($i -lt $n) {
    if ($line[$i] -eq '`') {
      $end = $i
      while ($end -lt $n -and $line[$end] -eq '`') { $end++ }
      $runLen = $end - $i
      $closeEnd = -1
      $k = $end
      while ($k -lt $n) {
        if ($line[$k] -eq '`') {
          $m = $k
          while ($m -lt $n -and $line[$m] -eq '`') { $m++ }
          if (($m - $k) -eq $runLen) { $closeEnd = $m; break }
          $k = $m
        } else {
          $k++
        }
      }
      if ($closeEnd -ge 0) {
        [void]$sb.Append($line.Substring($i, $closeEnd - $i))
        $i = $closeEnd
        continue
      }
      [void]$sb.Append($line.Substring($i, $end - $i))
      $i = $end
      continue
    }
    if ($line[$i] -eq '~') {
      $isDouble = (($i + 1 -lt $n -and $line[$i + 1] -eq '~') -or ($i -gt 0 -and $line[$i - 1] -eq '~'))
      $bs = 0
      for ($p = $i - 1; $p -ge 0 -and $line[$p] -eq '\'; $p--) { $bs++ }
      if (-not $isDouble -and ($bs % 2) -eq 0) {
        [void]$sb.Append('\~')
        $i++
        continue
      }
    }
    [void]$sb.Append($line[$i])
    $i++
  }
  return $sb.ToString()
}

# ── 0. 收集 tracked 文件清单 ──────────────────────────────────────────────────
$allTracked = Get-TrackedFiles ''
$trackedSet = @{}
foreach ($tf in $allTracked) {
  $trackedSet[$tf.Replace('\', '/').ToLowerInvariant()] = $true
}
$mdFiles = @($allTracked | Where-Object { $_ -like '*.md' })
$textTargets = New-Object System.Collections.Generic.List[string]
foreach ($m in $mdFiles) { $textTargets.Add($m) }
$releaseTxt = 'Common/release/使用说明.txt'
if (Test-Path -LiteralPath (Join-Path $RepoRoot $releaseTxt) -PathType Leaf) {
  $textTargets.Add($releaseTxt)
}

# ── 1~4. 逐文件扫描 Markdown 规范、链接、泄漏与 pwsh ─────────────────────────
$leakPatterns = @(
  @{ Name = 'old GitHub URL'; Regex = 'github\.com/WuXiaMods\b' },
  @{ Name = 'local Steam path'; Regex = '(?i)[A-Z]:\\SteamLibrary\\' },
  @{ Name = 'local Download path'; Regex = '(?i)[A-Z]:\\Download\\' },
  @{ Name = 'local Users path'; Regex = '(?i)C:\\Users\\(?!\.\.\.|<)[A-Za-z0-9_.-]+\\' },
  @{ Name = 'private marker'; Regex = 'WuxiaPrivate|\byuque\b' }
)

$tildesFixed = 0
$linksChecked = 0
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

foreach ($rel in $textTargets) {
  $full = Join-Path $RepoRoot $rel
  $isMd = $rel -like '*.md'
  $dir = [System.IO.Path]::GetDirectoryName($full)
  $rawText = [System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8)
  $hasTrailingNl = $rawText.EndsWith("`n")
  $eol = if ($rawText.Contains("`r`n")) { "`r`n" } else { "`n" }
  $lines = [System.Text.RegularExpressions.Regex]::Split($rawText, '\r?\n')
  if ($hasTrailingNl -and $lines.Length -gt 0 -and $lines[$lines.Length - 1] -eq '') {
    $lines = $lines[0..($lines.Length - 2)]
  }
  $inFence = $false
  $changed = $false

  for ($i = 0; $i -lt $lines.Length; $i++) {
    $raw = $lines[$i]
    $ln = $i + 1

    # 围栏代码块切换（仍检查泄漏/旧 URL 与 pwsh）
    if ($isMd -and $raw -match '^\s*```') {
      $inFence = -not $inFence
      continue
    }

    # 3. 隐私路径与过期仓库地址（围栏内外均检查）
    foreach ($lp in $leakPatterns) {
      if ($raw -match $lp.Regex) {
        Add-Fail "LEAK($($lp.Name)) | ${rel}:$ln -> $($raw.Trim())"
      }
    }

    # 4. pwsh 检查（仅 .md，跳过引用“禁用 pwsh”这类说明行）
    if ($isMd -and $raw -match '(?<![A-Za-z0-9_])pwsh(?![A-Za-z0-9_])') {
      $isPolicyNote = (-not $inFence) -and ($raw -match '禁用|不要|避免|替代|改为|默认仅自带|vs')
      if (-not $isPolicyNote) {
        Add-Fail "PWSH | ${rel}:$ln -> use 'powershell -NoProfile -ExecutionPolicy Bypass'"
      }
    }

    if (-not $isMd -or $inFence) { continue }

    $noCode = Strip-InlineCode $raw

    # 1. GFM 单波浪号成对检测
    $single = $noCode -replace '~~', '' -replace '\\~', ''
    if (([regex]::Matches($single, '~')).Count -ge 2) {
      if ($FixTildes) {
        $lines[$i] = Escape-SingleTildesOnLine $raw
        $changed = $true
        $tildesFixed++
      } else {
        Add-Fail "TILDE | ${rel}:$ln -> unescaped '~' pair renders as strikethrough on GitHub (run -FixTildes)"
      }
    }

    # 2. 相对 Markdown 链接校验
    foreach ($m in [regex]::Matches($noCode, '!?\[[^\]]*\]\(([^)#]+)(?:#[^)]*)?\)')) {
      $target = $m.Groups[1].Value.Trim()
      if ($target.Length -eq 0 -or $target -match '^(https?|mailto|file|codex):') { continue }
      $linksChecked++
      if ($target.Contains('\')) {
        Add-Fail "LINK_SLASH | ${rel}:$ln -> use '/' instead of '\' in link '$target'"
        continue
      }
      $abs = [System.IO.Path]::GetFullPath((Join-Path $dir $target))
      if (-not (Test-Path -LiteralPath $abs)) {
        Add-Fail "LINK_MISSING | ${rel}:$ln -> '$target'"
      } elseif ($abs.StartsWith($RepoRoot, [StringComparison]::OrdinalIgnoreCase)) {
        $targetRel = $abs.Substring($RepoRoot.Length + 1).Replace('\', '/').ToLowerInvariant()
        if (-not $trackedSet.ContainsKey($targetRel)) {
          Add-Fail "LINK_UNTRACKED | ${rel}:$ln -> '$target' (gitignored/untracked, 404 on GitHub)"
        }
      }
    }
  }

  if ($changed) {
    $outText = ($lines -join $eol) + $(if ($hasTrailingNl) { $eol } else { '' })
    [System.IO.File]::WriteAllText($full, $outText, $utf8NoBom)
  }
}

# ── 5. 结构与事实一致性校验 ───────────────────────────────────────────────────
$manifestPath = Join-Path $RepoRoot 'mods.txt'
$mods = New-Object System.Collections.Generic.List[string]
$defEnabled = 0
$defDisabled = 0
foreach ($raw in Get-Content -LiteralPath $manifestPath -Encoding UTF8) {
  $line = $raw.Trim()
  if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
  $parts = $line.Split('|')
  if ($parts.Count -eq 3 -and $parts[0].Trim()) {
    $id = $parts[0].Trim()
    $mods.Add($id)
    $modDir = Join-Path $RepoRoot $id
    if (-not (Test-Path -LiteralPath (Join-Path $modDir 'README.md') -PathType Leaf)) {
      Add-Fail "MOD_DOC | $id is missing README.md"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $modDir 'config.schema.txt') -PathType Leaf)) {
      Add-Fail "MOD_SCHEMA | $id is missing config.schema.txt"
    }
    $infoPath = Join-Path $modDir 'modinfo.txt'
    if (Test-Path -LiteralPath $infoPath -PathType Leaf) {
      $infoTxt = [System.IO.File]::ReadAllText($infoPath, [System.Text.Encoding]::UTF8)
      if ($infoTxt -match '(?m)^default_enabled\s*=\s*1\b') { $defEnabled++ }
      elseif ($infoTxt -match '(?m)^default_enabled\s*=\s*0\b') { $defDisabled++ }
      else { Add-Warn "MOD_META | $id modinfo.txt missing default_enabled" }
    } else {
      Add-Fail "MOD_META | $id is missing modinfo.txt"
    }
  }
}

# 5a. 根 README.md 覆盖全部 Mod 与启停数量
$rootReadme = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'README.md'), [System.Text.Encoding]::UTF8)
foreach ($id in $mods) {
  if ($rootReadme -notmatch [regex]::Escape($id)) {
    Add-Fail "ROOT_README | missing Mod '$id'"
  }
}
if ($rootReadme -notmatch ("内置\s*" + $mods.Count + "\s*个\s*Mod")) {
  Add-Fail "ROOT_README | count mismatch (expected 内置 $($mods.Count) 个 Mod)"
}
if ($rootReadme -notmatch ("默认启用\s*\*\*" + $defEnabled + "\s*个") -or $rootReadme -notmatch ("\*\*" + $defDisabled + "\s*个\s*Mod\s*均默认停用")) {
  Add-Warn "ROOT_README | verify default enabled/disabled counts (expected $defEnabled enabled / $defDisabled disabled)"
}

# 5b. Common/README.md 覆盖全部 Common/src/*.cs 与 Common/tools/*.ps1
$commonReadme = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'Common/README.md'), [System.Text.Encoding]::UTF8)
$srcFiles = @(Get-ChildItem -LiteralPath (Join-Path $RepoRoot 'Common/src') -File -Filter '*.cs')
foreach ($sf in $srcFiles) {
  if ($commonReadme -notmatch [regex]::Escape($sf.Name)) {
    Add-Fail "COMMON_README | missing Common/src/$($sf.Name)"
  }
}
$toolFiles = @(Get-ChildItem -LiteralPath (Join-Path $RepoRoot 'Common/tools') -File -Filter '*.ps1')
foreach ($tf in $toolFiles) {
  if ($commonReadme -notmatch [regex]::Escape($tf.Name)) {
    Add-Fail "COMMON_README | missing Common/tools/$($tf.Name)"
  }
}

# 5c. Common/docs/repl.md 覆盖全部内置 Mod
$replDoc = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'Common/docs/repl.md'), [System.Text.Encoding]::UTF8)
foreach ($id in $mods) {
  if ($replDoc -notmatch ("\*\*" + [regex]::Escape($id) + "\*\*")) {
    Add-Fail "REPL_DOC | Common/docs/repl.md missing Mod '$id'"
  }
}

# 5d. 测试断言数与文档声明核对
$tmCs = Join-Path $RepoRoot 'Common/builder/TestManager.cs'
if (Test-Path -LiteralPath $tmCs -PathType Leaf) {
  $tmLines = [System.IO.File]::ReadAllLines($tmCs, [System.Text.Encoding]::UTF8)
  $tmCount = @($tmLines | Where-Object { $_ -match '\bCheck\(' -and $_ -notmatch 'static\s+void\s+Check\(' }).Count
  foreach ($docCheck in @(
    @{ Path = 'docs/BUILD_GUIDE.md'; Pat = '核心契约回归（(\d+)\s*项断言）' },
    @{ Path = 'ModManager/README.md'; Pat = 'Test-Manager\.ps1[^\r\n]*?(\d+)\s*项' },
    @{ Path = 'Common/docs/architecture.md'; Pat = 'TestManager\.exe`，(\d+)\s*项' }
  )) {
    $txt = [System.IO.File]::ReadAllText((Join-Path $RepoRoot $docCheck.Path), [System.Text.Encoding]::UTF8)
    $m = [regex]::Match($txt, $docCheck.Pat)
    if ($m.Success -and $m.Groups[1].Success -and [int]$m.Groups[1].Value -ne $tmCount) {
      Add-Fail "ASSERT_COUNT | $($docCheck.Path) claims TestManager=$($m.Groups[1].Value), actual=$tmCount"
    }
  }
}

$tdPs = Join-Path $RepoRoot 'Common/tools/Test-DataMod.ps1'
if (Test-Path -LiteralPath $tdPs -PathType Leaf) {
  $tdRaw = [System.IO.File]::ReadAllText($tdPs, [System.Text.Encoding]::UTF8)
  $tdCount = [regex]::Matches($tdRaw, '(?m)^\s*Check\s').Count
  $bgTxt = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'docs/BUILD_GUIDE.md'), [System.Text.Encoding]::UTF8)
  $m2 = [regex]::Match($bgTxt, '合并视图回归（(\d+)\s*项断言）')
  if ($m2.Success -and [int]$m2.Groups[1].Value -ne $tdCount) {
    Add-Fail "ASSERT_COUNT | docs/BUILD_GUIDE.md claims Test-DataMod=$($m2.Groups[1].Value), actual=$tdCount"
  }
}

# ── 6. 变更联动提醒（-Diff） ──────────────────────────────────────────────────
$syncReminders = New-Object System.Collections.Generic.List[string]
if ($Diff) {
  $diffArgs = @('-C', $RepoRoot, '-c', 'core.quotepath=false', 'diff', '--name-only')
  if ($Staged) { $diffArgs += '--cached' }
  $changedFiles = @(& git @diffArgs | Where-Object { $_ -and $_.Trim().Length -gt 0 })
  $touched = @{}
  foreach ($cf in $changedFiles) { $touched[$cf.Replace('\', '/')] = $true }
  function Need-Doc([string]$trigger, [string[]]$docs) {
    $missing = @($docs | Where-Object { -not $touched.ContainsKey($_) })
    if ($missing.Count -gt 0) {
      $script:syncReminders.Add("$trigger -> check: $($missing -join ', ')")
    }
  }

  $changedSet = @($touched.Keys)
  if ($changedSet | Where-Object { $_ -eq 'mods.txt' }) {
    Need-Doc 'mods.txt changed' @('README.md', 'Common/README.md', 'Common/docs/repl.md', 'docs/PLAYER_GUIDE.md', 'CONTRIBUTING.md')
  }
  if ($changedSet | Where-Object { $_ -like 'Common/src/*.cs' }) {
    Need-Doc 'Common/src changed' @('Common/README.md', 'Common/docs/architecture.md', 'docs/MOD_DEV_GUIDE.md')
  }
  if ($changedSet | Where-Object { $_ -like 'Common/tools/*.ps1' }) {
    Need-Doc 'Common/tools changed' @('Common/README.md', 'Common/docs/architecture.md')
  }
  if ($changedSet | Where-Object { $_ -eq 'Common/builder/TestManager.cs' -or $_ -eq 'Common/tools/Test-DataMod.ps1' }) {
    Need-Doc 'Test suite changed' @('docs/BUILD_GUIDE.md', 'ModManager/README.md', 'Common/docs/architecture.md')
  }
  if ($changedSet | Where-Object { $_ -match '^ModManager/src/Payload/(Feedback|BugReport)' }) {
    Need-Doc 'Bug feedback code changed' @('ModManager/README.md', 'ModManager/docs/design.md', 'docs/PLAYER_GUIDE.md', 'Common/release/使用说明.txt')
  }
  if ($changedSet | Where-Object { $_ -eq 'Common/version.txt' -or $_ -match '^ModManager/src/Payload/Update' -or $_ -eq 'Common/src/CompatChecker.cs' }) {
    Need-Doc 'Version/Updater/Compat changed' @('docs/MOD_GOVERNANCE.md', 'ModManager/README.md', 'ModManager/docs/design.md', 'docs/PLAYER_GUIDE.md', 'Common/release/使用说明.txt')
  }
  $modChanged = @($changedSet | ForEach-Object {
    if ($_ -match '^([A-Za-z0-9_]+)/(src|modinfo\.txt|config\.schema\.txt)') { $Matches[1] }
  } | Where-Object { $mods -contains $_ } | Select-Object -Unique)
  foreach ($mc in $modChanged) {
    Need-Doc "$mc code/schema changed" @("$mc/README.md")
  }
  if ($changedSet | Where-Object { $_ -like 'Common/docs/guides/*' -or $_ -like 'Common/docs/intel/*' }) {
    $syncReminders.Add('intel/guides changed -> run: node Common\tools\intel\validate-intel.js')
  }
}

# ── 输出汇总 ──────────────────────────────────────────────────────────────────
Write-Output ("doc check: files=$($textTargets.Count) md=$($mdFiles.Count) mods=$($mods.Count) (en=$defEnabled dis=$defDisabled) links=$linksChecked tildesFixed=$tildesFixed fails=$($fails.Count) warns=$($warns.Count)")
foreach ($w in $warns) { Write-Output ("  [WARN] $w") }
foreach ($f in $fails) { Write-Output ("  [FAIL] $f") }
if ($Diff) {
  Write-Output ("sync reminders: $($syncReminders.Count)")
  foreach ($r in $syncReminders) { Write-Output ("  [TODO] $r") }
}

if ($fails.Count -gt 0) { exit 1 }
Write-Output '[PASS] all documentation checks passed'
exit 0
