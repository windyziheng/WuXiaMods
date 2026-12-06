<#
  Get-PEInfo.ps1 - minimal PE inspector (sections, imports, exports, delayed imports).
  Usage:
    powershell -NoProfile -ExecutionPolicy Bypass -File Get-PEInfo.ps1 -Path <binary>
#>
param([Parameter(Mandatory=$true)][string]$Path)

$Path = (Resolve-Path $Path).Path
$bytes = [System.IO.File]::ReadAllBytes($Path)
$enc = [System.Text.Encoding]::GetEncoding(28591)

if (-not ($bytes[0] -eq 0x4D -and $bytes[1] -eq 0x5A)) { "NOT A PE FILE (no MZ)"; return }

$lfanew = [BitConverter]::ToInt32($bytes, 0x3C)
if ($enc.GetString($bytes, $lfanew, 4) -ne 'PE' + [char]0 + [char]0) { "BAD PE SIGNATURE"; return }

$machine   = [BitConverter]::ToUInt16($bytes, $lfanew + 4)
$nSections = [BitConverter]::ToUInt16($bytes, $lfanew + 6)
$timeStamp = [BitConverter]::ToUInt32($bytes, $lfanew + 8)
$optSize   = [BitConverter]::ToUInt16($bytes, $lfanew + 20)
$optStart  = $lfanew + 24
$magic     = [BitConverter]::ToUInt16($bytes, $optStart)
$is64      = ($magic -eq 0x20B)
$imageBase = if ($is64) { [BitConverter]::ToUInt64($bytes, $optStart + 24) } else { [BitConverter]::ToUInt32($bytes, $optStart + 28) }
$entryRva  = [BitConverter]::ToUInt32($bytes, $optStart + 16)
$sizeOfImg = [BitConverter]::ToUInt32($bytes, $optStart + 56)
$ddStart   = $optStart + $(if ($is64) { 112 } else { 96 })

"FILE        : $Path"
"Size        : $($bytes.Length)"
"Machine     : 0x{0:X4}" -f $machine
"TimeStamp   : {0}" -f ([DateTimeOffset]::FromUnixTimeSeconds($timeStamp).ToString('u'))
"ImageBase   : 0x{0:X}" -f $imageBase
"EntryPoint  : 0x{0:X}" -f $entryRva
"SizeOfImage : 0x{0:X}" -f $sizeOfImg

$secStart = $optStart + $optSize
$sects = @()
""; "SECTIONS:"
for ($i = 0; $i -lt $nSections; $i++) {
  $o = $secStart + $i * 40
  $name = $enc.GetString($bytes, $o, 8).Trim([char]0)
  $vsize = [BitConverter]::ToUInt32($bytes, $o + 8)
  $vaddr = [BitConverter]::ToUInt32($bytes, $o + 12)
  $rawsize = [BitConverter]::ToUInt32($bytes, $o + 16)
  $rawptr = [BitConverter]::ToUInt32($bytes, $o + 20)
  $chars = [BitConverter]::ToUInt32($bytes, $o + 36)
  $sects += [pscustomobject]@{ Name=$name; VAddr=$vaddr; VSize=$vsize; RawPtr=$rawptr; RawSize=$rawsize; Chars=$chars }
  "  {0,-9} VA=0x{1:X8} VSize=0x{2:X8} Raw=0x{3:X8} RawSize=0x{4:X8}" -f $name, $vaddr, $vsize, $rawptr, $rawsize
}

function RvaToOffset([uint32]$rva) {
  foreach ($s in $sects) {
    if ($rva -ge $s.VAddr -and $rva -lt ($s.VAddr + [Math]::Max($s.VSize, $s.RawSize))) { return [int]($rva - $s.VAddr + $s.RawPtr) }
  }
  return -1
}
function Read-CString([int]$off) {
  if ($off -lt 0 -or $off -ge $bytes.Length) { return '' }
  $end = $off
  while ($end -lt $bytes.Length -and $bytes[$end] -ne 0) { $end++ }
  return $enc.GetString($bytes, $off, $end - $off)
}

# --- imports ---
$impRva = [BitConverter]::ToUInt32($bytes, $ddStart + 1 * 8)
if ($impRva -ne 0) {
  ""; "IMPORTS:"
  $io = RvaToOffset $impRva
  $i = 0
  while ($true) {
    $d = $io + $i * 20
    if ($d + 20 -gt $bytes.Length) { break }
    $nameRva = [BitConverter]::ToUInt32($bytes, $d + 12)
    $firstThunk = [BitConverter]::ToUInt32($bytes, $d + 16)
    if ($nameRva -eq 0 -and $firstThunk -eq 0) { break }
    $dll = Read-CString (RvaToOffset $nameRva)
    $funcs = @()
    if ($firstThunk -ne 0) {
      $t = RvaToOffset $firstThunk
      $j = 0
      while ($t + $(if ($is64) {8} else {4}) -le $bytes.Length) {
        $v = if ($is64) { [BitConverter]::ToUInt64($bytes, $t + $j*8) } else { [uint64][BitConverter]::ToUInt32($bytes, $t + $j*4) }
        if ($v -eq 0) { break }
        $flag = if ($is64) { 0x8000000000000000 } else { 0x80000000 }
        if (($v -band $flag) -ne 0) { $funcs += ("ord#" + ($v -band 0xFFFF)) }
        else { $funcs += (Read-CString (RvaToOffset ([uint32]($v -band 0x7FFFFFFF))) + 2) }
        $j++
        if ($j -gt 4000) { break }
      }
    }
    "  {0}  ({1} funcs)" -f $dll, $funcs.Count
    if ($funcs.Count -le 40) { foreach ($f in $funcs) { "      $f" } }
    else { foreach ($f in ($funcs | Select-Object -First 12)) { "      $f" }; "      ..." }
    $i++
    if ($i -gt 200) { break }
  }
}

# --- delayed imports ---
$delayRva = [BitConverter]::ToUInt32($bytes, $ddStart + 13 * 8)
if ($delayRva -ne 0) {
  ""; "DELAY IMPORTS:"
  $do = RvaToOffset $delayRva
  $i = 0
  while ($true) {
    $d = $do + $i * 32
    if ($d + 32 -gt $bytes.Length) { break }
    $nameRva = [BitConverter]::ToUInt32($bytes, $d + 4)
    $attr = [BitConverter]::ToUInt32($bytes, $d + 0)
    if ($nameRva -eq 0 -and $attr -eq 0) { break }
    "  " + (Read-CString (RvaToOffset $nameRva))
    $i++
    if ($i -gt 200) { break }
  }
}

# --- exports ---
$expRva = [BitConverter]::ToUInt32($bytes, $ddStart + 0 * 8)
if ($expRva -ne 0) {
  ""; "EXPORTS:"
  $eo = RvaToOffset $expRva
  $nNames = [BitConverter]::ToUInt32($bytes, $eo + 24)
  $namesRva = [BitConverter]::ToUInt32($bytes, $eo + 32)
  $no = RvaToOffset $namesRva
  for ($i = 0; $i -lt $nNames; $i++) { "  " + (Read-CString (RvaToOffset ([BitConverter]::ToUInt32($bytes, $no + $i*4)))) }
}

# --- resources / manifest ---
""; "RESOURCE ENTRIES (type names, first 20):"
$rsrcRva = [BitConverter]::ToUInt32($bytes, $ddStart + 2 * 8)
if ($rsrcRva -ne 0) {
  $ro = RvaToOffset $rsrcRva
  $nNamed = [BitConverter]::ToUInt16($bytes, $ro + 12)
  $nId = [BitConverter]::ToUInt16($bytes, $ro + 14)
  $shown = 0
  for ($i = 0; $i -lt ($nNamed + $nId); $i++) {
    $e = $ro + 16 + $i * 8
    $nameField = [BitConverter]::ToUInt32($bytes, $e)
    if (($nameField -band 0x80000000) -ne 0) {
      $so = $ro + ($nameField -band 0x7FFFFFFF)
      $len = [BitConverter]::ToUInt16($bytes, $so)
      "  " + [System.Text.Encoding]::Unicode.GetString($bytes, $so + 2, $len * 2)
    } else { "  #$nameField" }
    $shown++; if ($shown -ge 20) { break }
  }
}
