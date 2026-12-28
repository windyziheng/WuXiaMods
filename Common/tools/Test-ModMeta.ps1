<#
  Test-ModMeta.ps1 - Mod 版本号、作者署名与 Schema v2 元数据守卫（PS 5.1+）。

  验证规则：
    1. Common/version.txt 存在且 framework_version 为规范 SemVer，api_version / min_supported_api >= 1，repo 格式合法
    2. 全仓 mods.txt 内全部 Mod 与 Examples/HelloWuxia 的 modinfo.txt：
       - 必填字段齐全（id / name / version / author / description / kind / min_api / source_origin / default_enabled / default_priority / load_phase / entry_dll / entry_namespace）
       - id / entry_dll / entry_namespace 与 mods.txt 对齐
       - version 严格符合 SemVer (X.Y.Z[-pre])
       - 单原作者规范：author 非空、非占位词（WuxiaMod/WuXiaMods/WuxiaDeveloper/YourName/TODO）、禁含多人分隔符（,、;/|&）
       - contributors 若存在：逗号分隔去重且不得重复 author
       - source_origin=community 时须具备 https:// 主页、license 与 default_enabled=0（除非在核心/特许白名单）
       - requires / conflicts 格式合法、不自引用、不与核心模块冲突
    3. -Diff（可加 -Staged）：
       - 严格禁止篡改既有 Mod 的原作者 author=（仅允许首次从历史占位词迁移或显式 -AllowAuthorMigration）
       - 若某 Mod 的 src/ / config.schema.txt / data/ / events.txt 有代码或资产改动而 version 未较 HEAD 递增，给出 [WARN] 提醒
    4. -ModPath <目录>：单包校验模式（供 Build-ThirdPartyMod.ps1 / Pack-Mod.ps1 调用）

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-ModMeta.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-ModMeta.ps1 -Diff
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-ModMeta.ps1 -ModPath Examples\HelloWuxia
#>
param(
  [string]$RepoRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
  [string]$ModPath = '',
  [switch]$Diff,
  [switch]$Staged,
  [string]$BaseRef = 'HEAD',
  [switch]$AllowAuthorMigration
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd('\', '/')
$fails = New-Object System.Collections.Generic.List[string]
$warns = New-Object System.Collections.Generic.List[string]

function Add-Fail([string]$m) { $script:fails.Add($m) }
function Add-Warn([string]$m) { $script:warns.Add($m) }

function Read-KvLines([string[]]$lines) {
  $map = New-Object 'System.Collections.Generic.Dictionary[string, string]' ([StringComparer]::OrdinalIgnoreCase)
  foreach ($raw in $lines) {
    if ($null -eq $raw) { continue }
    $t = $raw.Trim()
    if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
    $eq = $t.IndexOf('=')
    if ($eq -le 0) { continue }
    $k = $t.Substring(0, $eq).Trim().ToLowerInvariant()
    $v = $t.Substring($eq + 1).Trim()
    $map[$k] = $v
  }
  return $map
}

function Read-KvFile([string]$path) {
  $lines = [System.IO.File]::ReadAllLines($path, [System.Text.Encoding]::UTF8)
  return (Read-KvLines $lines)
}

function Test-SemVer([string]$v) {
  if ([string]::IsNullOrWhiteSpace($v)) { return $false }
  return ($v.Trim() -match '^\d+\.\d+\.\d+(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$')
}

function Test-ValidAuthor([string]$a) {
  if ([string]::IsNullOrWhiteSpace($a)) { return $false }
  $t = $a.Trim()
  if ($t.Length -lt 2 -or $t.Length -gt 64) { return $false }
  if ($t -in @('WuxiaMod', 'WuXiaMods', 'WuxiaDeveloper', 'YourName', 'TODO', 'Unknown', 'Author')) { return $false }
  if ($t -match '[,、;/|&]') { return $false }
  if ($t -match '(?i)[A-Z]:\\|/Users/|\\Users\\') { return $false }
  return $true
}

function Test-Contributors([string]$raw, [string]$author, [string]$ctx) {
  if ([string]::IsNullOrWhiteSpace($raw)) { return }
  $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
  foreach ($part in $raw.Split(',')) {
    $c = $part.Trim()
    if ($c.Length -eq 0) { Add-Fail "$ctx -> contributors 包含空条目"; continue }
    if (-not (Test-ValidAuthor $c)) { Add-Fail "$ctx -> contributors 条目非法 '$c'"; continue }
    if ([string]::Equals($c, $author, [StringComparison]::OrdinalIgnoreCase)) {
      Add-Fail "$ctx -> contributors 不应重复原作者 '$author'"
    }
    if (-not $seen.Add($c)) {
      Add-Fail "$ctx -> contributors 存在重复条目 '$c'"
    }
  }
}

function Test-DepList([string]$raw, [string]$selfId, [string]$fieldName, [string]$ctx) {
  if ([string]::IsNullOrWhiteSpace($raw)) { return }
  foreach ($part in $raw.Split(',')) {
    $t = $part.Trim()
    if ($t.Length -eq 0) { continue }
    $m = [regex]::Match($t, '^([A-Za-z][A-Za-z0-9_.-]*)\s*(.*)$')
    if (-not $m.Success) { Add-Fail "$ctx -> $fieldName 语法非法 '$t'"; continue }
    $depId = $m.Groups[1].Value
    $cstr = $m.Groups[2].Value.Trim()
    if ([string]::Equals($depId, $selfId, [StringComparison]::OrdinalIgnoreCase)) {
      Add-Fail "$ctx -> $fieldName 禁止引用自身 '$selfId'"
    }
    if ($fieldName -eq 'conflicts' -and ($depId -in @('ModManager', 'HotkeyManager'))) {
      Add-Fail "$ctx -> 禁止声明与核心模块 '$depId' 互斥"
    }
    if ($fieldName -eq 'requires' -and $cstr) {
      if ($cstr -notmatch '^(>=|>|<=|<|==|=|\^|~|~=)?\s*v?\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
        Add-Fail "$ctx -> requires 版本约束非法 '$t'"
      }
    }
  }
}

function Test-ModInfoMap {
  param(
    [hashtable]$kvOrMap,
    [string]$expectedFolder,
    [string]$expectedDll,
    [string]$expectedNs,
    [string]$ctx,
    [bool]$isInRepo,
    [bool]$isExample
  )
  $kv = $kvOrMap
  $reqFields = @('id', 'name', 'version', 'author', 'description', 'kind', 'source_origin', 'default_enabled', 'default_priority', 'load_phase', 'entry_dll', 'entry_namespace')
  foreach ($rk in $reqFields) {
    if (-not $kv.ContainsKey($rk) -or [string]::IsNullOrWhiteSpace($kv[$rk])) {
      Add-Fail "$ctx -> 缺少必填字段 '$rk'"
    }
  }
  $id = if ($kv.ContainsKey('id')) { $kv['id'] } else { '' }
  if ($expectedFolder -and $id -and -not [string]::Equals($id, $expectedFolder, [StringComparison]::OrdinalIgnoreCase)) {
    Add-Fail "$ctx -> id='$id' 与目录 '$expectedFolder' 不一致"
  }
  $ver = if ($kv.ContainsKey('version')) { $kv['version'] } else { '' }
  if ($ver -and -not (Test-SemVer $ver)) {
    Add-Fail "$ctx -> version='$ver' 不符合 SemVer (X.Y.Z[-pre])"
  }
  $author = if ($kv.ContainsKey('author')) { $kv['author'] } else { '' }
  if (-not (Test-ValidAuthor $author)) {
    Add-Fail "$ctx -> author='$author' 非法（须单原作者且禁止占位词/多人拼接）"
  }
  if ($kv.ContainsKey('contributors')) {
    Test-Contributors $kv['contributors'] $author $ctx
  }

  $minApiRaw = if ($kv.ContainsKey('min_api')) { $kv['min_api'] } elseif ($kv.ContainsKey('api_version')) { $kv['api_version'] } else { '' }
  $minApi = 0
  if (-not $minApiRaw -or -not [int]::TryParse($minApiRaw, [ref]$minApi) -or $minApi -lt 1) {
    Add-Fail "$ctx -> 缺少有效 min_api (或 api_version) 整数 >= 1"
  }
  if ($kv.ContainsKey('max_api') -and $kv['max_api']) {
    $maxApi = 0
    if (-not [int]::TryParse($kv['max_api'], [ref]$maxApi) -or $maxApi -lt $minApi) {
      Add-Fail "$ctx -> max_api='$($kv['max_api'])' 无效或小于 min_api"
    }
  }

  $kind = if ($kv.ContainsKey('kind')) { $kv['kind'].ToLowerInvariant() } else { '' }
  if ($kind -notin @('code', 'data', 'hybrid')) {
    Add-Fail "$ctx -> kind='$kind' 必须为 code / data / hybrid"
  }

  $orig = if ($kv.ContainsKey('source_origin')) { $kv['source_origin'].ToLowerInvariant() } else { '' }
  if ($orig -notin @('builtin', 'community', 'third_party')) {
    Add-Fail "$ctx -> source_origin='$orig' 必须为 builtin / community / third_party"
  }
  if ($isInRepo -and -not $isExample -and $orig -eq 'third_party') {
    Add-Fail "$ctx -> 主仓内置清单 Mod 不应使用 source_origin=third_party（请用 builtin 或 community）"
  }
  if ($orig -eq 'community') {
    $hp = if ($kv.ContainsKey('homepage')) { $kv['homepage'] } else { '' }
    $lic = if ($kv.ContainsKey('license')) { $kv['license'] } else { '' }
    $de = if ($kv.ContainsKey('default_enabled')) { $kv['default_enabled'] } else { '' }
    if (-not ($hp -match '^https://')) { Add-Fail "$ctx -> community Mod 必须提供 https:// homepage" }
    if ([string]::IsNullOrWhiteSpace($lic)) { Add-Fail "$ctx -> community Mod 必须声明 license" }
    if ($de -ne '0') { Add-Warn "$ctx -> community Mod 建议 default_enabled=0" }
  }

  $phase = if ($kv.ContainsKey('load_phase')) { $kv['load_phase'].ToLowerInvariant() } else { '' }
  if ($phase -notin @('boot', 'title', 'scene')) {
    Add-Fail "$ctx -> load_phase='$phase' 必须为 boot / title / scene"
  }

  if ($expectedDll -and $kv.ContainsKey('entry_dll')) {
    $normDecl = ($expectedFolder + '\' + $kv['entry_dll'].Replace('/', '\')).ToLowerInvariant()
    $normMan  = $expectedDll.Replace('/', '\').ToLowerInvariant()
    if ($normDecl -ne $normMan) {
      Add-Fail "$ctx -> entry_dll='$($kv['entry_dll'])' 与 mods.txt '$expectedDll' 不一致"
    }
  }
  if ($expectedNs -and $kv.ContainsKey('entry_namespace') -and $kv['entry_namespace'] -ne $expectedNs) {
    Add-Fail "$ctx -> entry_namespace='$($kv['entry_namespace'])' 与 mods.txt '$expectedNs' 不一致"
  }

  if ($kv.ContainsKey('update_repo') -and $kv['update_repo']) {
    if ($kv['update_repo'] -notmatch '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$') {
      Add-Fail "$ctx -> update_repo='$($kv['update_repo'])' 格式须为 owner/repo"
    }
  }

  if ($kv.ContainsKey('requires')) { Test-DepList $kv['requires'] $id 'requires' $ctx }
  if ($kv.ContainsKey('conflicts')) { Test-DepList $kv['conflicts'] $id 'conflicts' $ctx }
}

# ── 模式 A：单包校验 (-ModPath) ────────────────────────────────────────────────
if (-not [string]::IsNullOrWhiteSpace($ModPath)) {
  $mp = [System.IO.Path]::GetFullPath($ModPath).TrimEnd('\', '/')
  if (-not (Test-Path -LiteralPath $mp -PathType Container)) { throw "目录不存在: $mp" }
  $infoPath = Join-Path $mp 'modinfo.txt'
  if (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) {
    Add-Fail "$mp -> 缺少 modinfo.txt"
  } else {
    $kv = Read-KvFile $infoPath
    $dirName = Split-Path -Leaf $mp
    Test-ModInfoMap -kvOrMap $kv -expectedFolder $dirName -expectedDll '' -expectedNs '' -ctx "$dirName/modinfo.txt" -isInRepo $false -isExample $false
  }

  Write-Output ("modmeta check (single): path=$mp fails=$($fails.Count) warns=$($warns.Count)")
  foreach ($w in $warns) { Write-Output "  [WARN] $w" }
  foreach ($f in $fails) { Write-Output "  [FAIL] $f" }
  if ($fails.Count -gt 0) { exit 1 }
  Write-Output '[PASS] third-party mod metadata check passed'
  exit 0
}

# ── 模式 B：全仓校验 ──────────────────────────────────────────────────────────
$verFile = Join-Path $RepoRoot 'Common\version.txt'
if (-not (Test-Path -LiteralPath $verFile -PathType Leaf)) {
  Add-Fail '缺少 Common/version.txt'
} else {
  $vkv = Read-KvFile $verFile
  if (-not $vkv.ContainsKey('framework_version') -or -not (Test-SemVer $vkv['framework_version'])) {
    Add-Fail "Common/version.txt framework_version 无效"
  }
  $apiN = 0; $minApiN = 0
  if (-not ($vkv.ContainsKey('api_version') -and [int]::TryParse($vkv['api_version'], [ref]$apiN) -and $apiN -ge 1)) {
    Add-Fail 'Common/version.txt api_version 须为 >= 1 的整数'
  }
  if (-not ($vkv.ContainsKey('min_supported_api') -and [int]::TryParse($vkv['min_supported_api'], [ref]$minApiN) -and $minApiN -ge 1 -and $minApiN -le $apiN)) {
    Add-Fail 'Common/version.txt min_supported_api 须为 1..api_version'
  }
  if (-not ($vkv.ContainsKey('repo') -and $vkv['repo'] -match '^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')) {
    Add-Fail 'Common/version.txt repo 格式须为 owner/repo'
  }
}

$manifestPath = Join-Path $RepoRoot 'mods.txt'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
  Add-Fail '缺少 mods.txt'
} else {
  $entries = New-Object System.Collections.Generic.List[object]
  foreach ($raw in [System.IO.File]::ReadAllLines($manifestPath, [System.Text.Encoding]::UTF8)) {
    $line = $raw.Trim()
    if ($line.Length -eq 0 -or $line.StartsWith('#')) { continue }
    $p = $line.Split('|')
    if ($p.Count -ne 3) { Add-Fail "mods.txt 行格式错误: $line"; continue }
    $entries.Add([PSCustomObject]@{ Folder = $p[0].Trim(); Dll = $p[1].Trim(); Ns = $p[2].Trim() })
  }

  foreach ($e in $entries) {
    $infoPath = Join-Path $RepoRoot "$($e.Folder)\modinfo.txt"
    if (-not (Test-Path -LiteralPath $infoPath -PathType Leaf)) {
      Add-Fail "$($e.Folder) 缺少 modinfo.txt"
      continue
    }
    $kv = Read-KvFile $infoPath
    Test-ModInfoMap -kvOrMap $kv -expectedFolder $e.Folder -expectedDll $e.Dll -expectedNs $e.Ns -ctx "$($e.Folder)/modinfo.txt" -isInRepo $true -isExample $false
  }

  # 校验 Examples/HelloWuxia
  $exInfo = Join-Path $RepoRoot 'Examples\HelloWuxia\modinfo.txt'
  if (Test-Path -LiteralPath $exInfo -PathType Leaf) {
    $ekv = Read-KvFile $exInfo
    Test-ModInfoMap -kvOrMap $ekv -expectedFolder 'HelloWuxia' -expectedDll '' -expectedNs '' -ctx 'Examples/HelloWuxia/modinfo.txt' -isInRepo $true -isExample $true
  }

  # -Diff 校验：原作者不可变 + 代码改动版本递增提醒
  if ($Diff) {
    $diffArgs = @('-C', $RepoRoot, '-c', 'core.quotepath=false', 'diff', '--name-only')
    if ($Staged) { $diffArgs += '--cached' }
    $prevEa = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $changed = @(& git @diffArgs 2>$null | Where-Object { $_ -and $_.Trim().Length -gt 0 })
    $ErrorActionPreference = $prevEa
    $touchedMods = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $modCodeChanged = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($cf in $changed) {
      $norm = $cf.Replace('\', '/')
      if ($norm -match '^([A-Za-z0-9_.-]+)/(src/|config\.schema\.txt$|data/|events\.txt$)') {
        [void]$modCodeChanged.Add($Matches[1])
      }
      if ($norm -match '^([A-Za-z0-9_.-]+)/modinfo\.txt$') {
        [void]$touchedMods.Add($Matches[1])
      }
    }

    foreach ($e in $entries) {
      $m = $e.Folder
      $infoRel = "$m/modinfo.txt"
      $prevEa2 = $ErrorActionPreference
      $ErrorActionPreference = 'Continue'
      $headText = & git -C $RepoRoot show "${BaseRef}:$infoRel" 2>$null
      $gitRc = $LASTEXITCODE
      $ErrorActionPreference = $prevEa2
      if ($gitRc -ne 0 -or -not $headText) { continue }
      $headKv = Read-KvLines ($headText -split '\r?\n')
      $curKv = Read-KvFile (Join-Path $RepoRoot "$m\modinfo.txt")

      $oldAuthor = if ($headKv.ContainsKey('author')) { $headKv['author'] } else { '' }
      $newAuthor = if ($curKv.ContainsKey('author')) { $curKv['author'] } else { '' }
      $isPlaceholderMigration = $oldAuthor -in @('WuxiaMod', 'WuXiaMods', 'WuxiaDeveloper', 'YourName')
      if (-not $AllowAuthorMigration -and $oldAuthor -and -not $isPlaceholderMigration -and
          -not [string]::Equals($oldAuthor, $newAuthor, [StringComparison]::OrdinalIgnoreCase)) {
        Add-Fail "$infoRel -> 原作者 author='$oldAuthor' 不可篡改为 '$newAuthor'（修改他人 Mod 请使用 Common\tools\Add-Contributor.ps1 追加 contributors=）"
      }

      if ($modCodeChanged.Contains($m)) {
        $oldVer = if ($headKv.ContainsKey('version')) { $headKv['version'] } else { '' }
        $newVer = if ($curKv.ContainsKey('version')) { $curKv['version'] } else { '' }
        if ($oldVer -and $oldVer -eq $newVer -and -not $isPlaceholderMigration) {
          Add-Warn "$m 代码/配置已改动但 modinfo.txt version 仍为 '$newVer'（发布前请记得递增版本号）"
        }
      }
    }
  }
}

Write-Output ("modmeta check: mods=$($entries.Count) fails=$($fails.Count) warns=$($warns.Count)")
foreach ($w in $warns) { Write-Output "  [WARN] $w" }
foreach ($f in $fails) { Write-Output "  [FAIL] $f" }
if ($fails.Count -gt 0) { exit 1 }
Write-Output '[PASS] all mod metadata checks passed'
exit 0
