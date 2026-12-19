<#
  Test-DataMod.ps1 - 外部数据 Mod 能力离线回归（无需游戏运行；v2 优先级合并视图）。
  经 Add-Type 在 PowerShell 进程内调用 DataMod（与游戏内负载、Import/Set 包装同一实现）。
  A 部分：中性夹具，覆盖 导入/自动优先级/双Mod重合裁决/优先级翻转/启停重建/
          账本外内容拒绝/移除清场/源只读。
  B 部分：真实包往返（默认 jylzz v3.0；-SkipReal 跳过），结束态=已导入+停用。

  Usage:
    powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\tools\Test-DataMod.ps1
    ... -SkipReal   # 只跑夹具
  退出码：0=全过 1=有失败
#>
param(
  [string]$GameRoot = '',
  [string]$RealSource = '',
  [switch]$SkipReal
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-GameRoot.ps1')
$GameRoot = Resolve-WuxiaGameRoot -GameRoot $GameRoot -RepoRoot $repoRoot
$common = Join-Path $repoRoot 'Common'
$srcs = @((Join-Path $common 'src\DataMod.cs'), (Join-Path $common 'src\ZipExtract.cs'), (Join-Path $common 'src\ManagerState.cs'))
foreach ($opt in @('src\ConfigFile.cs', 'src\ArchiveExtract.cs')) {
  $p = Join-Path $common $opt
  if (Test-Path -LiteralPath $p) { $srcs += $p }
}
Add-Type -Path $srcs
if (-not $RealSource -and $env:WUXIA_REAL_DATAMOD_DIR) { $RealSource = $env:WUXIA_REAL_DATAMOD_DIR }

$script:pass = 0; $script:fail = 0
function Check([string]$name, [bool]$cond) {
  if ($cond) { $script:pass++; Write-Host "PASS  $name" }
  else { $script:fail++; Write-Host "FAIL  $name" -ForegroundColor Red }
}
function Arg([string[]]$a, [int]$i) {
  if ($i -ge $a.Count) { return $null }
  if ($a[$i] -eq '-') { return $null }
  return $a[$i]
}
function RunTool([string[]]$a) {
  try {
    switch ($a[0]) {
      'probe' {
        $lay = [WuxiaMod.DataMod]::ProbeLayout($a[1])
        if ($null -eq $lay) { return @{ Code = 1; Out = 'FAIL: 不是官方通道数据 Mod 包' } }
        $sb = New-Object System.Text.StringBuilder
        [void]$sb.AppendLine('OK: root=' + $lay.Root)
        [void]$sb.AppendLine('  version=' + $lay.VersionDirName + ' dir=' + $lay.VersionDir)
        for ($i = 0; $i -lt $lay.ImageNames.Count; $i++) {
          [void]$sb.AppendLine('  image=' + $lay.ImageNames[$i] + ' dir=' + $lay.ImageDirs[$i])
        }
        [void]$sb.AppendLine('  flat=' + $lay.FlatTextFiles.Count)
        [void]$sb.AppendLine('  defaultId=' + [WuxiaMod.DataMod]::DefaultId($a[1]))
        return @{ Code = 0; Out = $sb.ToString().Trim() }
      }
      'import'  { $r = [WuxiaMod.DataMod]::Import($a[1], $a[2], (Arg $a 3), (Arg $a 4), (Arg $a 5), (Arg $a 6), (Arg $a 7)) }
      'enable'  { $r = [WuxiaMod.DataMod]::Enable($a[1], $a[2], (Arg $a 3)) }
      'disable' { $r = [WuxiaMod.DataMod]::Disable($a[1], $a[2], (Arg $a 3)) }
      'remove'  { $r = [WuxiaMod.DataMod]::Remove($a[1], $a[2]) }
      'rebuild' { $r = [WuxiaMod.DataMod]::Rebuild($a[1], (Arg $a 2)) }
      'status' {
        $st = [WuxiaMod.DataMod]::Status($a[1], $a[2], (Arg $a 3))
        $code = 2; if ($st -eq 'linked' -or $st -eq 'unlinked') { $code = 0 }
        return @{ Code = $code; Out = $st }
      }
      'merge' {
        $mi = [WuxiaMod.DataMod]::MergeInfo($a[1], $a[2], (Arg $a 3))
        return @{ Code = 0; Out = ('won=' + $mi[0] + ' overridden=' + $mi[1]) }
      }
      default { return @{ Code = 1; Out = 'FAIL: 未知命令 ' + $a[0] } }
    }
    $code = 1
    if ($r.StartsWith('OK')) { $code = 0 } elseif ($r.StartsWith('WARN')) { $code = 2 }
    return @{ Code = $code; Out = $r }
  } catch {
    return @{ Code = 1; Out = ('FAIL: ' + $_.Exception.Message) }
  }
}
function HashManifest([string]$root) {
  Get-ChildItem $root -Recurse -File | Sort-Object FullName | ForEach-Object {
    '{0}|{1}' -f $_.FullName.Substring($root.Length), (Get-FileHash $_.FullName -Algorithm SHA256).Hash
  }
}
function ReadText([string]$p) {
  if (-not (Test-Path $p)) { return $null }
  return [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::Unicode)
}

# ═══ A. 夹具（双 Mod 重合 + 优先级） ═══
$buildDir = Join-Path $GameRoot 'Mods\Common\build'
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null
$tmp = Join-Path $buildDir ('datamod-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$big = Join-Path $tmp 'big'; $small = Join-Path $tmp 'small'
$game = Join-Path $tmp 'game'; $mods = Join-Path $game 'Mods'
foreach ($p in "$big\Mods\9.9.9\Config\TextFiles", "$big\Image\MapHead", "$small\Mods\9.9.9\Config\TextFiles", "$small\Image\MapHead", $mods) {
  New-Item -ItemType Directory -Force -Path $p | Out-Null
}
$utf16 = New-Object System.Text.UnicodeEncoding($false, $true)
[System.IO.File]::WriteAllText("$big\Mods\9.9.9\Config\TextFiles\Shared.txt", "BIG", $utf16)
[System.IO.File]::WriteAllText("$big\Mods\9.9.9\Config\TextFiles\BigOnly.txt", "B", $utf16)
[System.IO.File]::WriteAllBytes("$big\Image\MapHead\shared.png", [byte[]](1))
[System.IO.File]::WriteAllBytes("$big\Image\MapHead\big.png", [byte[]](3))
[System.IO.File]::WriteAllBytes("$big\Mods\9.9.9\bulk.bin", (New-Object byte[] 3145728))   # 3MB → 优先级 -3
[System.IO.File]::WriteAllText("$small\Mods\9.9.9\Config\TextFiles\Shared.txt", "SMALL", $utf16)
[System.IO.File]::WriteAllText("$small\Mods\9.9.9\Config\TextFiles\SmallOnly.txt", "S", $utf16)
[System.IO.File]::WriteAllBytes("$small\Image\MapHead\shared.png", [byte[]](2))
[System.IO.File]::WriteAllBytes("$small\Mods\9.9.9\bulk.bin", (New-Object byte[] 1048576))   # 1MB → 优先级 -1
[System.IO.File]::WriteAllText("$mods\manager.txt", "# header comment`r`nCodeMod|1|5`r`n", [System.Text.Encoding]::UTF8)
$hb = HashManifest $big; $hs = HashManifest $small
$mergeTxt = "$mods\9.9.9\Config\TextFiles\Shared.txt"
$mergePng = "$game\Image\MapHead\shared.png"
Write-Host "== A. 夹具测试 ($tmp) =="

$r = RunTool @('probe', $big)
Check 'A01 probe 识别布局' ($r.Code -eq 0 -and $r.Out -match 'version=9\.9\.9' -and $r.Out -match 'image=MapHead')

$r = RunTool @('import', $mods, $big, 'fbig', '9.9.9', '-', '-', '-')
Check 'A02 导入 big' ($r.Code -eq 0)
$r = RunTool @('import', $mods, $small, 'fsmall', '9.9.9', '-', '-', '-')
Check 'A03 导入 small' ($r.Code -eq 0)
$pb = [WuxiaMod.ManagerState]::Get($mods, 'fbig').Priority
$ps = [WuxiaMod.ManagerState]::Get($mods, 'fsmall').Priority
Check 'A04 自动优先级: 数据量大者低' ($pb -eq -3 -and $ps -eq -1)
$mgr = Get-Content "$mods\manager.txt" -Raw
Check 'A05 状态行新增且旧行/注释保留' ($mgr -match 'fbig\|0\|-3' -and $mgr -match 'fsmall\|0\|-1' -and $mgr -match 'CodeMod\|1\|5' -and $mgr -match '# header comment')

$r = RunTool @('enable', $mods, 'fbig', '9.9.9')
Check 'A06 启用 big' ($r.Code -eq 0)
Check 'A07 big 独占合并' ((ReadText $mergeTxt) -eq 'BIG' -and (Test-Path "$mods\9.9.9\Config\TextFiles\BigOnly.txt") -and ([System.IO.File]::ReadAllBytes($mergePng)[0] -eq 1))
$r = RunTool @('status', $mods, 'fbig', '9.9.9')
Check 'A08 big 状态 linked' ($r.Out -eq 'linked')

$r = RunTool @('enable', $mods, 'fsmall', '9.9.9')
Check 'A09 启用 small（双 Mod 共存）' ($r.Code -eq 0)
Check 'A10 重合小 Mod 胜（文本+图）' ((ReadText $mergeTxt) -eq 'SMALL' -and ([System.IO.File]::ReadAllBytes($mergePng)[0] -eq 2))
Check 'A11 非重合双方都在' ((Test-Path "$mods\9.9.9\Config\TextFiles\BigOnly.txt") -and (Test-Path "$mods\9.9.9\Config\TextFiles\SmallOnly.txt") -and (Test-Path "$game\Image\MapHead\big.png"))
$r = RunTool @('merge', $mods, 'fsmall', '9.9.9')
Check 'A12 small 裁决 won=4 over=0' ($r.Out -eq 'won=4 overridden=0')
$r = RunTool @('merge', $mods, 'fbig', '9.9.9')
Check 'A13 big 裁决 won=2 over=3' ($r.Out -eq 'won=2 overridden=3')

# 优先级翻转：big 提到 5 → big 胜
[WuxiaMod.ManagerState]::Set($mods, 'fbig', $true, 5)
$r = RunTool @('rebuild', $mods, '9.9.9')
Check 'A14 优先级翻转重建' ($r.Code -eq 0 -and (ReadText $mergeTxt) -eq 'BIG' -and ([System.IO.File]::ReadAllBytes($mergePng)[0] -eq 1))
[WuxiaMod.ManagerState]::Set($mods, 'fbig', $true, -3)
$r = RunTool @('rebuild', $mods, '9.9.9')
Check 'A15 翻回 small 胜' ($r.Code -eq 0 -and (ReadText $mergeTxt) -eq 'SMALL')

$r = RunTool @('disable', $mods, 'fsmall', '9.9.9')
Check 'A16 停用 small → big 接管重合' ($r.Code -eq 0 -and (ReadText $mergeTxt) -eq 'BIG' -and -not (Test-Path "$mods\9.9.9\Config\TextFiles\SmallOnly.txt"))
$r = RunTool @('enable', $mods, 'fsmall', '9.9.9')
Check 'A17 重启用 small 夺回' ($r.Code -eq 0 -and (ReadText $mergeTxt) -eq 'SMALL')

# 账本外内容拒绝
Set-Content "$mods\9.9.9\Config\TextFiles\sentinel.txt" 'keep me'
$r = RunTool @('rebuild', $mods, '9.9.9')
Check 'A18 账本外文件拒绝合并' ($r.Code -eq 1 -and $r.Out -match '非本能力文件' -and (Test-Path "$mods\9.9.9\Config\TextFiles\sentinel.txt"))
Remove-Item "$mods\9.9.9\Config\TextFiles\sentinel.txt" -Force
$r = RunTool @('rebuild', $mods, '9.9.9')
Check 'A19 清除后重建恢复' ($r.Code -eq 0 -and (ReadText $mergeTxt) -eq 'SMALL')

$r = RunTool @('remove', $mods, 'fbig')
Check 'A20 移除 big 清其文件' ($r.Code -eq 0 -and -not (Test-Path "$mods\9.9.9\Config\TextFiles\BigOnly.txt") -and -not (Test-Path "$game\Image\MapHead\big.png") -and -not (Test-Path "$mods\Library\fbig"))
Check 'A21 small 不受影响' ((ReadText $mergeTxt) -eq 'SMALL' -and (Test-Path "$mods\9.9.9\Config\TextFiles\SmallOnly.txt"))
$r = RunTool @('remove', $mods, 'fsmall')
Check 'A22 移除 small 全清' ($r.Code -eq 0 -and -not (Test-Path "$mods\9.9.9") -and -not (Test-Path "$game\Image\MapHead") -and -not (Test-Path "$mods\datamerge.txt"))
$mgr = Get-Content "$mods\manager.txt" -Raw
Check 'A23 状态行移除旧行保留' ($mgr -notmatch 'fbig' -and $mgr -notmatch 'fsmall' -and $mgr -match 'CodeMod\|1\|5')
Check 'A24 源包哈希全程不变' (((HashManifest $big) -join "`n") -eq ($hb -join "`n") -and ((HashManifest $small) -join "`n") -eq ($hs -join "`n"))

# ── 导入失败场景 ──
$r = RunTool @('import', $mods, $tmp, 'notpkg', '9.9.9', '-', '-', '-')
Check 'A26 非数据包目录拒绝' ($r.Code -eq 1 -and $r.Out -match '不是官方通道数据 Mod 包')
$r = RunTool @('import', $mods, $big, 'fbig2', '9.9.9', '-', '-', '-')
Check 'A27 重复导入拒绝(同包不同id仍建库)' ($r.Code -eq 0)   # 同包新 id 允许（库独立）
$r = RunTool @('import', $mods, $big, 'fbig2', '9.9.9', '-', '-', '-')
Check 'A28 同 id 重复导入拒绝' ($r.Code -eq 1 -and $r.Out -match '重复导入' -and $r.Out -match '移除')
$r = RunTool @('import', $mods, $big, 'fbig3', '9.9.9', '-', '-', '-')
Check 'A28b 同源不同 id 重复导入拒绝' ($r.Code -eq 1 -and $r.Out -match '该源已导入为 fbig2')
$r = RunTool @('import', $mods, $big, 'Library', '9.9.9', '-', '-', '-')
Check 'A29 保留 id 拒绝' ($r.Code -eq 1 -and $r.Out -match '无法生成合法 id')
$r = RunTool @('import', $mods, "$tmp\does-not-exist", 'ghost', '9.9.9', '-', '-', '-')
Check 'A30 源不存在拒绝' ($r.Code -eq 1)
New-Item -ItemType Directory -Force -Path "$mods\Library\residue" | Out-Null
$r = RunTool @('import', $mods, $small, 'residue', '9.9.9', '-', '-', '-')
Check 'A31 库残留拒绝' ($r.Code -eq 1 -and $r.Out -match '库目录已存在')
Remove-Item "$mods\Library\residue" -Recurse -Force
$r = RunTool @('remove', $mods, 'fbig2')
Check 'A32 失败场景后清场' ($r.Code -eq 0)
# 启用回滚：合并根放账本外文件 → enable 失败回退停用，外文件不动
$r = RunTool @('import', $mods, $small, 'fsmall', '9.9.9', '-', '-', '-')
Check 'A32b 重导入 fsmall 供回滚测试' ($r.Code -eq 0)
New-Item -ItemType Directory -Force -Path "$mods\9.9.9\Config\TextFiles" | Out-Null
Set-Content "$mods\9.9.9\Config\TextFiles\foreign.txt" 'foreign'
$r = RunTool @('enable', $mods, 'fsmall', '9.9.9')
Check 'A33 启用遇外文件回退停用' ($r.Code -eq 1 -and $r.Out -match '回退停用' -and (Test-Path "$mods\9.9.9\Config\TextFiles\foreign.txt"))
Check 'A34 回退后状态=停用' (-not [WuxiaMod.ManagerState]::IsEnabled($mods, 'fsmall'))
Remove-Item "$mods\9.9.9\Config\TextFiles\foreign.txt" -Force
$r = RunTool @('enable', $mods, 'fsmall', '9.9.9')
Check 'A35 清除外文件后启用成功' ($r.Code -eq 0)
$r = RunTool @('remove', $mods, 'fsmall')
$leftFiles = 0
if (Test-Path "$mods\9.9.9") { $leftFiles = (Get-ChildItem "$mods\9.9.9" -Recurse -File -ErrorAction SilentlyContinue).Count }
Check 'A36 终清场(账本外空目录保留)' ($r.Code -eq 0 -and $leftFiles -eq 0 -and -not (Test-Path "$mods\datamerge.txt"))
Remove-Item "$mods\9.9.9" -Recurse -Force -ErrorAction SilentlyContinue   # 清 A33 遗留空目录，供 flat 段干净起落

# ── 扁平变体（根目录 txt，无 Mods 树/无 Image） ──
$flat = Join-Path $tmp 'flat'
New-Item -ItemType Directory -Force -Path $flat | Out-Null
[System.IO.File]::WriteAllText("$flat\Shared.txt", "FLAT", $utf16)
[System.IO.File]::WriteAllText("$flat\FlatOnly.txt", "F", $utf16)
[System.IO.File]::WriteAllText("$flat\ALI213.txt", "decoy doc UTF8", (New-Object System.Text.UTF8Encoding($true)))
Set-Content "$flat\decoy.url" 'x'
$r = RunTool @('probe', $flat)
Check 'A38 flat probe 识别2表' ($r.Code -eq 0 -and $r.Out -match 'flat=2')
$r = RunTool @('import', $mods, $flat, 'fflat', '9.9.9', '-', '-', '-')
Check 'A39 flat 归一入库(排除说明文档)' ($r.Code -eq 0 -and (Test-Path "$mods\Library\fflat\Mods\flat\Config\TextFiles\Shared.txt") -and -not (Test-Path "$mods\Library\fflat\Mods\flat\Config\TextFiles\ALI213.txt"))
$r = RunTool @('enable', $mods, 'fflat', '9.9.9')
Check 'A40 flat 启用合并落标准路径' ($r.Code -eq 0 -and (ReadText "$mods\9.9.9\Config\TextFiles\Shared.txt") -eq 'FLAT' -and (Test-Path "$mods\9.9.9\Config\TextFiles\FlatOnly.txt"))
$r = RunTool @('import', $mods, $small, 'fsmall2', '9.9.9', '-', '-', '-')
$r = RunTool @('enable', $mods, 'fsmall2', '9.9.9')
Check 'A41 flat(0MB prio0) 胜 small(-1)' ($r.Code -eq 0 -and (ReadText "$mods\9.9.9\Config\TextFiles\Shared.txt") -eq 'FLAT')
$r = RunTool @('merge', $mods, 'fsmall2', '9.9.9')
Check 'A42 small 被 flat 覆盖1表' ($r.Out -match 'overridden=1')
$r = RunTool @('remove', $mods, 'fsmall2')
$r = RunTool @('remove', $mods, 'fflat')
Check 'A43 flat 清场' ($r.Code -eq 0 -and -not (Test-Path "$mods\9.9.9"))

# ── 压缩包导入（zip 内置解析 / 工具链 / 安全守卫） ──
function New-StoreZip([string]$path, [hashtable]$entries) {
  $ms = New-Object System.IO.MemoryStream
  $bw = New-Object System.IO.BinaryWriter($ms)
  $central = New-Object System.IO.MemoryStream
  $cw = New-Object System.IO.BinaryWriter($central)
  foreach ($k in $entries.Keys) {
    $data = [System.Text.Encoding]::UTF8.GetBytes($entries[$k])
    $name = [System.Text.Encoding]::UTF8.GetBytes($k)
    $offset = $ms.Position
    $bw.Write([uint32]0x04034b50); $bw.Write([uint16]20); $bw.Write([uint16]0x800); $bw.Write([uint16]0)
    $bw.Write([uint32]0); $bw.Write([uint32]0); $bw.Write([uint32]$data.Length); $bw.Write([uint32]$data.Length)
    $bw.Write([uint16]$name.Length); $bw.Write([uint16]0); $bw.Write($name); $bw.Write($data)
    $cw.Write([uint32]0x02014b50); $cw.Write([uint16]20); $cw.Write([uint16]20); $cw.Write([uint16]0x800); $cw.Write([uint16]0)
    $cw.Write([uint32]0); $cw.Write([uint32]0); $cw.Write([uint32]$data.Length); $cw.Write([uint32]$data.Length)
    $cw.Write([uint16]$name.Length); $cw.Write([uint16]0); $cw.Write([uint16]0); $cw.Write([uint16]0); $cw.Write([uint16]0)
    $cw.Write([uint32]0); $cw.Write([uint32]$offset); $cw.Write($name)
  }
  $cdPos = $ms.Position
  $central.Position = 0; $central.CopyTo($ms)
  $bw.Write([uint32]0x06054b50); $bw.Write([uint16]0); $bw.Write([uint16]0)
  $bw.Write([uint16]$entries.Count); $bw.Write([uint16]$entries.Count)
  $bw.Write([uint32]$central.Length); $bw.Write([uint32]$cdPos); $bw.Write([uint16]0)
  [System.IO.File]::WriteAllBytes($path, $ms.ToArray())
}
$zsrc = Join-Path $tmp 'zsrc'
New-Item -ItemType Directory -Force -Path "$zsrc\pkg\Mods\9.9.9\Config\TextFiles" | Out-Null
[System.IO.File]::WriteAllText("$zsrc\pkg\Mods\9.9.9\Config\TextFiles\ZOnly.txt", "Z", $utf16)
$zip1 = Join-Path $tmp 'nested.zip'
Compress-Archive -Path "$zsrc\pkg" -DestinationPath $zip1 -Force
$r = RunTool @('import', $mods, $zip1, 'fzip', '9.9.9', '-', '-', '-')
Check 'A45 zip(嵌套目录+deflate) 导入' ($r.Code -eq 0 -and (Test-Path "$mods\Library\fzip\Mods\9.9.9\Config\TextFiles\ZOnly.txt"))
$r = RunTool @('enable', $mods, 'fzip', '9.9.9')
Check 'A46 zip 启用合并' ($r.Code -eq 0 -and (ReadText "$mods\9.9.9\Config\TextFiles\ZOnly.txt") -eq 'Z')
$r = RunTool @('remove', $mods, 'fzip')
Check 'A47 zip 清场' ($r.Code -eq 0)
$zip2 = Join-Path $tmp 'store.zip'
New-StoreZip $zip2 @{ 'Mods/9.9.9/Config/TextFiles/SOnly.txt' = 'S' }
$r = RunTool @('import', $mods, $zip2, 'fzip2', '9.9.9', '-', '-', '-')
Check 'A48 zip(store 内置解析) 导入' ($r.Code -eq 0 -and (Test-Path "$mods\Library\fzip2\Mods\9.9.9\Config\TextFiles\SOnly.txt"))
$r = RunTool @('remove', $mods, 'fzip2')
$zip3 = Join-Path $tmp 'evil.zip'
New-StoreZip $zip3 @{ '../evil.txt' = 'x' }
$r = RunTool @('import', $mods, $zip3, 'fevil', '9.9.9', '-', '-', '-')
Check 'A49 zip-slip 拒绝' ($r.Code -eq 1 -and $r.Out -match '不安全路径' -and -not (Test-Path "$tmp\evil.txt"))
$bad = Join-Path $tmp 'bad.rar'
Set-Content $bad 'not an archive'
$r = RunTool @('import', $mods, $bad, 'fbad', '9.9.9', '-', '-', '-')
Check 'A50 坏压缩包拒绝' ($r.Code -eq 1 -and $r.Out -match 'FAIL')
Check 'A51 staging 无残留' (-not (Get-ChildItem "$mods\Library" -Directory -Filter '.staging-*' -ErrorAction SilentlyContinue))
# ── 遗留标记迁移（Mods\<id>\datamod.txt → Library\<id>\） ──
New-Item -ItemType Directory -Force -Path "$mods\legacy1" | Out-Null
Set-Content "$mods\legacy1\datamod.txt" "source=X`nmodversion=9.9.9`ngameversion=9.9.9`n"
$rec = [WuxiaMod.DataMod]::ReadRecord($mods, 'legacy1')
Check 'A53 遗留标记自动迁移' ($null -ne $rec -and (Test-Path "$mods\Library\legacy1\datamod.txt") -and -not (Test-Path "$mods\legacy1"))
$r = RunTool @('remove', $mods, 'legacy1')
Check 'A53b 迁移后可移除' ($r.Code -eq 0)
Remove-Item $tmp -Recurse -Force
Check 'A52 夹具清场' (-not (Test-Path $tmp))

# ═══ B. 真实包往返 ═══
if (-not $SkipReal -and (Test-Path $RealSource)) {
  Write-Host "== B. 真实包往返 ($RealSource) =="
  $realMods = Join-Path $GameRoot 'Mods'
  $id = 'jylzz.v3.0'
  if ($null -ne [WuxiaMod.DataMod]::ReadRecord($realMods, $id)) {
    $r = RunTool @('remove', $realMods, $id)
    Check 'B00 旧导入清场' ($r.Code -eq 0)
  }
  $ver = [WuxiaMod.DataMod]::ResolveGameVersion($GameRoot)
  Check 'B01 游戏版本解析' ($ver -match '^\d+\.\d+\.\d+\.\d+$')
  Check 'B02 游戏侧初始无占用' (-not (Test-Path "$realMods\$ver") -and -not (Test-Path "$GameRoot\Image\MapHead"))
  Write-Host '  计算源包哈希清单（911 文件）...'
  $hs2 = HashManifest $RealSource
  $rarJ = "$RealSource.rar"
  $hrJ = $null
  if (Test-Path $rarJ) { $hrJ = (Get-FileHash $rarJ -Algorithm SHA256).Hash }

  $import = Join-Path $common 'tools\Import-DataMod.ps1'
  if (Test-Path $rarJ) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $import -Source $rarJ -GameRoot $GameRoot | Out-Host
    Check 'B03 从 rar 导入成功' ($LASTEXITCODE -eq 0 -and (Test-Path "$realMods\Library\$id\datamod.txt"))
    Check 'B03b rar 哈希不变' ((Get-FileHash $rarJ -Algorithm SHA256).Hash -eq $hrJ)
  } else {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $import -Source $RealSource -GameRoot $GameRoot | Out-Host
    Check 'B03 导入成功' ($LASTEXITCODE -eq 0 -and (Test-Path "$realMods\Library\$id\datamod.txt"))
  }
  $pj = [WuxiaMod.ManagerState]::Get($realMods, $id).Priority
  Check 'B04 自动优先级=-145' ($pj -eq -145)
  $srcCount = (Get-ChildItem "$RealSource\Mods", "$RealSource\Image" -Recurse -File).Count
  $libCount = (Get-ChildItem "$realMods\Library\$id\Mods", "$realMods\Library\$id\Image" -Recurse -File -ErrorAction SilentlyContinue).Count
  Check 'B05 库副本文件数=源载荷' ($srcCount -eq $libCount)

  $set = Join-Path $common 'tools\Set-DataMod.ps1'
  & powershell -NoProfile -ExecutionPolicy Bypass -File $set -Id $id -Action enable -GameRoot $GameRoot | Out-Host
  Check 'B06 启用成功' ($LASTEXITCODE -eq 0)
  $n1 = 0; $n2 = 0
  if (Test-Path "$realMods\$ver") { $n1 = (Get-ChildItem "$realMods\$ver" -Recurse -File).Count }
  if (Test-Path "$GameRoot\Image\MapHead") { $n2 = (Get-ChildItem "$GameRoot\Image\MapHead" -Recurse -File).Count }
  $s1 = (Get-ChildItem "$RealSource\Mods\1.0.3.0" -Recurse -File).Count
  $s2 = (Get-ChildItem "$RealSource\Image\MapHead" -Recurse -File).Count
  Check 'B07 合并文件数=源载荷' ($n1 -eq $s1 -and $n2 -eq $s2)
  $ok8 = $false
  try {
    if (Test-Path "$realMods\$ver\Config\TextFiles\ItemData.txt") {
      $a = [System.IO.File]::ReadAllBytes("$realMods\$ver\Config\TextFiles\ItemData.txt")
      $b = [System.IO.File]::ReadAllBytes("$RealSource\Mods\1.0.3.0\Config\TextFiles\ItemData.txt")
      $ok8 = (($a -join ',') -eq ($b -join ','))
    }
  } catch { }
  Check 'B08 合并读 ItemData 字节一致' $ok8
  $r = RunTool @('status', $realMods, $id, $ver)
  Check 'B09 状态 linked' ($r.Out -eq 'linked')
  Check 'B10 源包哈希不变' (((HashManifest $RealSource) -join "`n") -eq ($hs2 -join "`n"))

  & powershell -NoProfile -ExecutionPolicy Bypass -File $set -Id $id -Action disable -GameRoot $GameRoot | Out-Host
  Check 'B11 停用清视图' ($LASTEXITCODE -eq 0 -and -not (Test-Path "$realMods\$ver") -and -not (Test-Path "$GameRoot\Image\MapHead"))
  Check 'B12 库副本保留待用' (Test-Path "$realMods\Library\$id\Mods\1.0.3.0\Config\TextFiles")
  $r = RunTool @('status', $realMods, $id, $ver)
  Check 'B13 状态=unlinked' ($r.Out -eq 'unlinked')

  # ── 真实扁平包（neigongkexiulian，仅 TextFiles，可选环境变量 WUXIA_REAL_FLAT_DIR） ──
  $flatSrc = if ($env:WUXIA_REAL_FLAT_DIR) { $env:WUXIA_REAL_FLAT_DIR } elseif ($RealSource) { Join-Path (Split-Path -Parent $RealSource) 'ALI213-Tale.of.Wuxia.v1.0.2.neigongkexiulian.mod' } else { '' }
  if ($flatSrc -and (Test-Path $flatSrc)) {
    $fid = 'v1.0.2.neigongkexiulian'
    if ($null -ne [WuxiaMod.DataMod]::ReadRecord($realMods, $fid)) {
      $r = RunTool @('remove', $realMods, $fid)
      Check 'B14 flat 旧导入清场' ($r.Code -eq 0)
    }
    & powershell -NoProfile -ExecutionPolicy Bypass -File $import -Source $(if (Test-Path "$flatSrc.rar") { "$flatSrc.rar" } else { $flatSrc }) -GameRoot $GameRoot | Out-Host
    Check 'B15 flat 从 rar 导入归一' ($LASTEXITCODE -eq 0 -and (Test-Path "$realMods\Library\$fid\Mods\flat\Config\TextFiles\NeigongUpValue.txt"))
    & powershell -NoProfile -ExecutionPolicy Bypass -File $set -Id $fid -Action enable -GameRoot $GameRoot | Out-Host
    Check 'B16 flat 启用3表落标准路径' ($LASTEXITCODE -eq 0 -and (Test-Path "$realMods\$ver\Config\TextFiles\NeigongUpValue.txt") -and (Test-Path "$realMods\$ver\Config\TextFiles\DevelopBtnData.txt") -and (Test-Path "$realMods\$ver\Config\TextFiles\RoutineExp.txt"))
    $okf = $false
    try {
      $a = [System.IO.File]::ReadAllBytes("$realMods\$ver\Config\TextFiles\NeigongUpValue.txt")
      $b = [System.IO.File]::ReadAllBytes("$flatSrc\NeigongUpValue.txt")
      $okf = (($a -join ',') -eq ($b -join ','))
    } catch { }
    Check 'B17 flat 合并字节一致' $okf
    & powershell -NoProfile -ExecutionPolicy Bypass -File $set -Id $fid -Action disable -GameRoot $GameRoot | Out-Host
    Check 'B18 flat 停用清视图' ($LASTEXITCODE -eq 0 -and -not (Test-Path "$realMods\$ver"))
  }
  Write-Host '  结束态：jylzz 与 flat 包均已导入+停用（活体验证时经管理器启用）'
} elseif (-not $SkipReal) {
  Write-Host "SKIP  真实包不存在: $RealSource"
}

Write-Host ''
Write-Host ("结果: PASS={0} FAIL={1}" -f $script:pass, $script:fail)
if ($script:fail -gt 0) { exit 1 } else { exit 0 }
