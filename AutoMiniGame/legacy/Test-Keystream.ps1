<#
  Test-Keystream.ps1 - known-plaintext attack on the game's assembly wrapper.

  All plain .NET assemblies in wuxia_Data\Managed share an identical 0x80-byte
  DOS header/stub. Assuming the four encrypted game assemblies use the same
  linker, their first 0x80 plaintext bytes are known, which yields the first
  0x80 keystream bytes. This script tests whether the keystream repeats with a
  small period, which would let us decrypt (and re-encrypt) whole files.
#>
param(
  [string]$GameRoot = 'H:\SteamLibrary\steamapps\common\Tale of Wuxia',
  [string]$Target   = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Target) { $Target = Join-Path $GameRoot 'wuxia_Data\Managed\Assembly-CSharp.dll' }

$plain = [System.IO.File]::ReadAllBytes((Join-Path $GameRoot 'wuxia_Data\Managed\mscorlib.dll'))
$stub  = $plain[0..127]          # identical across all plain assemblies

$enc = [System.IO.File]::ReadAllBytes($Target)
$ks = New-Object byte[] 128
for ($i = 0; $i -lt 128; $i++) { $ks[$i] = [byte]($enc[$i] -bxor $stub[$i]) }

'Keystream[0..127] (XOR of ciphertext with known DOS stub):'
'  ' + (($ks | ForEach-Object { '{0:X2}' -f $_ }) -join ' ')

function Test-Period([int]$L) {
  # decrypt first 4096 bytes assuming keystream[i] = ks[i % L]
  $n = [Math]::Min(4096, $enc.Length)
  $out = New-Object byte[] $n
  for ($i = 0; $i -lt $n; $i++) {
    $k = $ks[$i % $L]      # valid only for (i % L) < 128
    $out[$i] = [byte]($enc[$i] -bxor $k)
  }
  $printable = 0
  for ($i = 128; $i -lt $n; $i++) { $c = $out[$i]; if (($c -ge 32 -and $c -lt 127) -or $c -eq 0) { $printable++ } }
  $ratio = [Math]::Round(100.0 * $printable / ($n - 128), 1)

  $sig = ''
  if ($n -gt 0x84) { $sig = [System.Text.Encoding]::ASCII.GetString($out, 0x80, 4) }

  # look for structure anywhere in the decrypted window
  $text = [System.Text.Encoding]::GetEncoding(28591).GetString($out)
  $marks = @()
  foreach ($m in '.text', '.rsrc', '.reloc', 'PE', 'BSJB', 'mscorlib') {
    if ($text.Contains($m)) { $marks += $m }
  }
  'PERIOD {0,-5} printable(nonzero)={1,5}%  Sig@0x80={2,-6} marks=[{3}]' -f $L, $ratio, ($sig -replace '[^\x20-\x7E]', '.'), ($marks -join ',')
  '  head: ' + (($out[0x80..0x8F] | ForEach-Object { '{0:X2}' -f $_ }) -join ' ')
}

''
'--- period tests (decrypt bytes 0x80..0xFFF with keystream[i % L]) ---'
foreach ($L in 128, 64, 256, 512, 1024, 2048, 4096) { Test-Period $L }
