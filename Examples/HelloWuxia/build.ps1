param(
  [string]$GameRoot = '',
  [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
& (Join-Path $repoRoot 'Common\tools\Build-ThirdPartyMod.ps1') -ModPath $PSScriptRoot -RepoRoot $repoRoot -GameRoot $GameRoot -Deploy:$Deploy
