<#
  Dump-Assembly.ps1
  Reflection-only dump of a Unity managed assembly: types, methods, fields, properties.
  Read-only analysis helper for the Tale of Wuxia (侠客风云传) auto mini-game mod.

  Usage:
    powershell -NoProfile -ExecutionPolicy Bypass -File Dump-Assembly.ps1 -Assembly <dll> -OutFile <txt>
#>
param(
  [Parameter(Mandatory=$true)][string]$Assembly,
  [Parameter(Mandatory=$true)][string]$OutFile,
  [string]$ManagedDir = ''
)

$ErrorActionPreference = 'Stop'
$Assembly = (Resolve-Path $Assembly).Path
if (-not $ManagedDir) { $ManagedDir = Split-Path $Assembly -Parent }
$ManagedDir = (Resolve-Path $ManagedDir).Path

$script:dirs = @($ManagedDir, (Join-Path (Split-Path $Assembly -Parent) '..'), 'H:\SteamLibrary\steamapps\common\Tale of Wuxia')
$resolver = {
  param($s, $e)
  $name = ($e.Name -split ',')[0]
  foreach ($d in $script:dirs) {
    $cand = Join-Path $d "$name.dll"
    if (Test-Path $cand) { return [System.Reflection.Assembly]::ReflectionOnlyLoadFrom($cand) }
  }
  return $null
}
[AppDomain]::CurrentDomain.add_ReflectionOnlyAssemblyResolve($resolver)

$asm = [System.Reflection.Assembly]::ReflectionOnlyLoadFrom($Assembly)

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("ASSEMBLY: " + $asm.FullName)
[void]$sb.AppendLine("REFERENCES:")
foreach ($r in $asm.GetReferencedAssemblies()) { [void]$sb.AppendLine("  " + $r.FullName) }
[void]$sb.AppendLine("")

try { $types = $asm.GetTypes() }
catch {
  $types = $_.Exception.InnerException.Types | Where-Object { $_ -ne $null }
}

$flags = [System.Reflection.BindingFlags]'Public,NonPublic,Static,Instance,DeclaredOnly'
foreach ($t in ($types | Sort-Object FullName)) {
  $kind = if ($t.IsInterface) { 'interface' } elseif ($t.IsEnum) { 'enum' } elseif ($t.IsValueType) { 'struct' } elseif ($t.IsAbstract -and $t.IsSealed) { 'static class' } elseif ($t.IsAbstract) { 'abstract class' } else { 'class' }
  $base = if ($t.BaseType) { $t.BaseType.FullName } else { '' }
  [void]$sb.AppendLine(("=== [{0}] {1} : {2}" -f $kind, $t.FullName, $base))

  if ($t.IsEnum) {
    try { foreach ($f in $t.GetFields([System.Reflection.BindingFlags]'Public,Static')) { [void]$sb.AppendLine("    {0} = {1}" -f $f.Name, [int64]$f.GetRawConstantValue()) } } catch {}
    [void]$sb.AppendLine("")
    continue
  }

  try {
    foreach ($f in $t.GetFields($flags)) {
      [void]$sb.AppendLine(("  field  {0} {1}" -f $f.FieldType.Name, $f.Name))
    }
    foreach ($p in $t.GetProperties($flags)) {
      [void]$sb.AppendLine(("  prop   {0} {1}" -f $p.PropertyType.Name, $p.Name))
    }
    foreach ($m in $t.GetMethods($flags)) {
      if ($m.IsSpecialName) { continue }
      $ps = ($m.GetParameters() | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '
      [void]$sb.AppendLine(("  method {0} {1}({2})" -f $m.ReturnType.Name, $m.Name, $ps))
    }
    foreach ($c in $t.GetConstructors($flags)) {
      $ps = ($c.GetParameters() | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '
      [void]$sb.AppendLine(("  ctor   .ctor({0})" -f $ps))
    }
  } catch {
    [void]$sb.AppendLine("  !! member enumeration failed: " + $_.Exception.Message)
  }
  [void]$sb.AppendLine("")
}

[System.IO.File]::WriteAllText($OutFile, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Output ("WROTE {0} ({1} types, {2} bytes)" -f $OutFile, $types.Count, (Get-Item $OutFile).Length)
