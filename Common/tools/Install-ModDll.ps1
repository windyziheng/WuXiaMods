<#
  Install-ModDll.ps1 - mature, additive, reversible install for the SHARED entry.

  Design borrowed from the ALI213 jylzz mod's install discipline:
    * never destroy original game content; the pristine Mod.dll is preserved
      byte-for-byte (as ModHook.dll and in Common\backup\) and chain-loaded at runtime.
    * install only ADDS our two files (Mod.dll entry stub + Shim.dll bootstrap).
    * uninstall restores the original exactly and removes only what we added.
    * the game is never killed; a locked Mod.dll is swapped by rename, and the
      user restarts through Steam (the game requires a Steamworks context).

  The game loads Mod.dll and calls its single export _HelloWorld@0. Our Mod.dll
  (ilasm-produced) forwards that call to Shim.dll (csc-compiled), which loads the
  original hook and then runs EVERY manifest mod's payload inside the game's Mono
  domain (Mods\mods.txt; each mod guarded independently).

  Usage:
    Install-ModDll.ps1                 # install (default)
    Install-ModDll.ps1 -Action Uninstall
    Install-ModDll.ps1 -Action Verify
#>
param(
  [ValidateSet('Install', 'Uninstall', 'Verify')]
  [string]$Action = 'Install',
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia'
)

$ErrorActionPreference = 'Stop'
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force

$common    = Join-Path $GameRoot 'Mods\Common'
$live      = Join-Path $GameRoot 'Mod.dll'
$shim      = Join-Path $GameRoot 'Shim.dll'
$hook      = Join-Path $GameRoot 'ModHook.dll'
$backup    = Join-Path $common 'backup\Mod.dll.original'
$manifest  = Join-Path $common 'backup\Mod.dll.original.sha256'
$buildMod  = Join-Path $common 'build\Mod.dll'
$buildShim = Join-Path $common 'build\Shim.dll'

# SHA-256 of the pristine game Mod.dll (AssetBundleHook). Used to guarantee we
# never mistake a previously-installed build for the original.
$OriginalHash = 'a7b8afa5edcb953e6d7c47cac70ae93bda71cde2343455bd1dcc4dfe9b6b8e7f'

function Get-Sha256($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLower() }

# Copy src -> dst. If dst is locked (game running), rename it aside first so the
# new file can take its place; the running process keeps its already-loaded image.
function Install-File($src, $dst) {
  if (-not (Test-Path -LiteralPath $src)) { throw "source missing: $src" }
  try {
    Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
  } catch {
    $aside = "$dst.old"
    if (Test-Path -LiteralPath $aside) { Remove-Item -LiteralPath $aside -Force }
    Rename-Item -LiteralPath $dst -NewName (Split-Path $aside -Leaf) -ErrorAction Stop
    Copy-Item -LiteralPath $src -Destination $dst -Force
    "  (running game detected: previous file renamed to $(Split-Path $aside -Leaf))"
  }
}

function Remove-IfPresent($p) {
  if (Test-Path -LiteralPath $p) {
    try { Remove-Item -LiteralPath $p -Force -ErrorAction Stop; "  removed $p" }
    catch { "  could not remove $p (in use); it will be removable after the game exits" }
  }
}

function Do-Install {
  # 备份缺失时从游戏侧原始文件回种（fresh clone 不携带游戏二进制）：
  # 优先已保留的 ModHook.dll，其次游戏根 Mod.dll（尚未安装过的原始状态）。
  if (-not (Test-Path -LiteralPath $backup)) {
    $seed = $null
    if ((Test-Path -LiteralPath $hook) -and (Get-Sha256 $hook) -eq $OriginalHash) { $seed = $hook }
    elseif ((Test-Path -LiteralPath $live) -and (Get-Sha256 $live) -eq $OriginalHash) { $seed = $live }
    if (-not $seed) { throw "pristine backup missing and no game-side original found (need ModHook.dll or unmodified Mod.dll matching $OriginalHash)" }
    New-Item -ItemType Directory -Force (Split-Path $backup -Parent) | Out-Null
    Copy-Item -LiteralPath $seed -Destination $backup -Force
    Set-Content -LiteralPath $manifest -Value $OriginalHash
    "  seeded pristine backup from $(Split-Path $seed -Leaf)"
  }
  if ((Get-Sha256 $backup) -ne $OriginalHash) { throw "backup hash mismatch - refusing to install (original may be corrupted)" }

  # Preserve the original as ModHook.dll (chain-loaded at runtime). Never overwrite
  # an existing ModHook.dll unless it is provably the pristine original.
  if (-not (Test-Path -LiteralPath $hook)) {
    Copy-Item -LiteralPath $backup -Destination $hook -Force
    "  preserved original -> ModHook.dll"
  } elseif ((Get-Sha256 $hook) -ne $OriginalHash) {
    throw "ModHook.dll is not the pristine original - refusing to touch it"
  }

  if (-not (Test-Path -LiteralPath $buildMod) -or -not (Test-Path -LiteralPath $buildShim)) {
    throw "build artifacts missing - run Common\build-entry.ps1 first"
  }

  Install-File $buildMod  $live
  Install-File $buildShim $shim
  "installed: Mod.dll (ilasm entry) + Shim.dll (csc shared bootstrap)"
  "next: restart the game THROUGH STEAM, then check Mods\Common\logs\native.txt (chain status 8 = ok)"
}

function Do-Uninstall {
  $src = if (Test-Path -LiteralPath $hook) { $hook } elseif (Test-Path -LiteralPath $backup) { $backup } else { throw "no original to restore (need ModHook.dll or backup)" }
  if ((Get-Sha256 $src) -ne $OriginalHash) { throw "restore source hash mismatch - aborting" }
  Install-File $src $live
  "restored original Mod.dll"
  Remove-IfPresent $shim
  Remove-IfPresent "$live.old"
  Remove-IfPresent $hook
  "uninstalled: only our added files were removed; game assets untouched"
  "next: restart the game THROUGH STEAM to load the original Mod.dll"
}

function Show-NativeStatus($label, $path) {
  if (Test-Path -LiteralPath $path) {
    $b = [IO.File]::ReadAllBytes($path)
    if ($b.Length -ge 8) { "  {0,-16} status={1} callCount={2}  (8 = ok, 9 = disabled/skipped)" -f $label, $b[0], [BitConverter]::ToInt32($b, 4) }
  } else {
    "  {0,-16} (no native.txt yet)" -f $label
  }
}

function Do-Verify {
  "game root : $GameRoot"
  foreach ($p in @($live, $shim, $hook, $backup)) {
    if (Test-Path -LiteralPath $p) {
      $h = Get-Sha256 $p
      $tag = if ($h -eq $OriginalHash) { 'ORIGINAL' } else { 'modified/ours' }
      "  {0,-12} {1,8} bytes  {2}  {3}" -f (Split-Path $p -Leaf), (Get-Item -LiteralPath $p).Length, $tag, $h.Substring(0, 12)
    } else {
      "  {0,-12} (absent)" -f (Split-Path $p -Leaf)
    }
  }
  "runtime status:"
  Show-NativeStatus 'chain' (Join-Path $common 'logs\native.txt')
  $modsTxt = Join-Path $GameRoot 'Mods\mods.txt'
  if (Test-Path -LiteralPath $modsTxt) {
    foreach ($raw in Get-Content -LiteralPath $modsTxt) {
      $line = $raw.Trim()
      if ($line.Length -eq 0 -or $line[0] -eq '#') { continue }
      $parts = $line.Split('|')
      if ($parts.Count -ne 3) { continue }
      $folder = $parts[0].Trim()
      Show-NativeStatus $folder (Join-Path $GameRoot "Mods\$folder\logs\native.txt")
    }
  }
}

switch ($Action) {
  'Install'   { Do-Install }
  'Uninstall' { Do-Uninstall }
  'Verify'    { Do-Verify }
}
