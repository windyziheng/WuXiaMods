<#
  New-Mod.ps1 - 快速创建符合 WuXiaMods 架构的标准 Mod 工程骨架。

  支持两种模式：
    -Mode InRepo   ：在当前仓库根下创建内置 Mod 目录（适合开发并提交 GitHub PR）
    -Mode External ：在任意目录创建独立三方 Mod 工程（可独立编译与打包为 .wuxiamod.zip 分发）

  用法：
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\New-Mod.ps1 -Name MyGreatMod -DisplayName "我的强力 Mod" -Mode External -OutDir "D:\WuxiaWork\MyGreatMod"
    powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\New-Mod.ps1 -Name MyHybridMod -Mode External -OutDir "D:\WuxiaWork\MyHybridMod" -Hybrid
#>
param(
  [Parameter(Mandatory = $true)][string]$Name,
  [string]$DisplayName = '',
  [string]$Author = '',
  [string]$Homepage = '',
  [string]$License = 'MIT',
  [string]$UpdateRepo = '',
  [ValidateSet('InRepo', 'External')]
  [string]$Mode = 'External',
  [string]$OutDir = '',
  [switch]$Hybrid,
  [switch]$Builtin
)
$ErrorActionPreference = 'Stop'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Resolve-Author.ps1')
$authorProf = Resolve-WuxiaAuthorProfile -RepoRoot $repoRoot -Author $Author -Homepage $Homepage -RequireAuthor
$Author = $authorProf.Author
$Homepage = $authorProf.Homepage

$fwVer = '1.0.0'; $fwApi = '1'; $fwGame = '1.0.3.1'; $fwRepo = 'windyziheng/WuXiaMods'
$verFile = Join-Path $repoRoot 'Common\version.txt'
if (Test-Path -LiteralPath $verFile -PathType Leaf) {
  foreach ($raw in [System.IO.File]::ReadAllLines($verFile, [System.Text.Encoding]::UTF8)) {
    $t = $raw.Trim(); if ($t.Length -eq 0 -or $t.StartsWith('#')) { continue }
    $eq = $t.IndexOf('='); if ($eq -le 0) { continue }
    $k = $t.Substring(0, $eq).Trim().ToLowerInvariant(); $v = $t.Substring($eq + 1).Trim()
    if ($k -eq 'framework_version' -and $v) { $fwVer = $v }
    elseif ($k -eq 'api_version' -and $v) { $fwApi = $v }
    elseif ($k -eq 'game_version' -and $v) { $fwGame = $v }
    elseif ($k -eq 'repo' -and $v) { $fwRepo = $v }
  }
}

if ($Name -notmatch '^[A-Za-z][A-Za-z0-9_.-]{1,40}$') {
  throw "非法的 Mod ID '$Name'（需以字母开头，仅含字母/数字/._-，长度 2~41）"
}
$reserved = @('Common','Library','ModManager','HotkeyManager','logs','payload','dist','Examples','docs')
if ($reserved -contains $Name) { throw "禁止使用系统保留名: $Name" }

if (-not $DisplayName) { $DisplayName = $Name }
$ns = ($Name -replace '[^A-Za-z0-9_]', '')
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

if ($Mode -eq 'InRepo') {
  $target = Join-Path $repoRoot $Name
} else {
  if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $target = Join-Path (Split-Path -Parent $repoRoot) $Name
  } else {
    $target = [System.IO.Path]::GetFullPath($OutDir)
  }
}

if (Test-Path -LiteralPath $target) { throw "目标目录已存在: $target" }

New-Item -ItemType Directory -Force (Join-Path $target 'src\Payload') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $target 'payload') | Out-Null
if ($Hybrid) {
  New-Item -ItemType Directory -Force (Join-Path $target 'data_overlay\Mods\1.0.3.1\Config\TextFiles') | Out-Null
}

$kind = if ($Hybrid) { 'hybrid' } else { 'code' }
$origin = if ($Mode -eq 'External') { 'third_party' } elseif ($Builtin) { 'builtin' } else { 'community' }
if ($origin -eq 'community' -and -not ($Homepage -match '^https://')) {
  $Homepage = "https://github.com/$fwRepo"
}
$actionId = ($ns.ToLowerInvariant()) + '.action'

# 1. modinfo.txt (Schema v2)
$modinfo = @"
id=$Name
name=$DisplayName
version=1.0.0
author=$Author
license=$License
description=基于 WuXiaMods SDK 创建的 Mod（支持 F9 启停、热配置重载与 F11 统一快捷键）。
kind=$kind
min_api=$fwApi
sdk_version=$fwVer
game_version=$fwGame
source_origin=$origin
default_enabled=0
default_priority=10
load_phase=scene
entry_dll=payload\$Name.dll
entry_namespace=$ns
"@ + "`r`n"
if ($Homepage) { $modinfo += "homepage=$Homepage`r`n" }
if ($UpdateRepo) { $modinfo += "update_repo=$UpdateRepo`r`n" }
[System.IO.File]::WriteAllText((Join-Path $target 'modinfo.txt'), $modinfo, $utf8NoBom)

# 2. config.schema.txt
$schema = @"
# $Name 配置声明（F9 动态渲染）
enabled|bool|总开关|1
banner_text|string|示例提示文案|江湖路远，有缘再会！|max=40
hotkey|hotkey|功能快捷键|$actionId
log|bool|详细运行日志|0
"@
[System.IO.File]::WriteAllText((Join-Path $target 'config.schema.txt'), $schema, $utf8NoBom)

# 3. Bootstrap.cs (严格 C# 3.0)
$bootCs = @"
using System;
using WuxiaMod;

namespace $ns
{
    public static class Bootstrap
    {
        public static void Run()
        {
            ReplCore.Extension = Driver.ModCommand;
            ReplCore.ExtraHelp = Driver.ModHelp();

            ModEntry.Run("$Name", new ModHooks
            {
                Configure = delegate
                {
                    Config.Load();
                    HotkeyClient.RegisterAction(
                        "$actionId",
                        "$DisplayName · 触发动作",
                        "由 $Name 注册的自定义快捷键动作",
                        "$Name",
                        "Alt+J");
                    Driver.Ensure();
                    Log.Line("$Name ready (" + Config.Summary() + ")");
                },
                Tick = null,
                Command = ReplCore.Execute,
            });
        }
    }
}
"@
[System.IO.File]::WriteAllText((Join-Path $target 'src\Payload\Bootstrap.cs'), $bootCs, $utf8NoBom)

# 4. Config.cs
$cfgCs = @"
using System.Collections.Generic;
using System.IO;
using WuxiaMod;

namespace $ns
{
    public static class Config
    {
        public static bool Enabled = true;
        public static string BannerText = "江湖路远，有缘再会！";
        public static bool Verbose = false;

        public static void Load()
        {
            string path = Path.Combine(Mod.Root, "config.txt");
            if (!File.Exists(path))
            {
                File.WriteAllText(path,
                    "# $Name config\r\nenabled=1\r\nbanner_text=江湖路远，有缘再会！\r\nlog=0\r\n");
            }
            Dictionary<string, string> kv = ConfigFile.Read(path);
            Enabled = ConfigFile.Bool(kv, "enabled", true);
            string bt;
            if (kv.TryGetValue("banner_text", out bt) && bt.Trim().Length > 0) BannerText = bt.Trim();
            Verbose = ConfigFile.Bool(kv, "log", false);
        }

        public static string Summary()
        {
            return "en=" + (Enabled ? 1 : 0) + " key=" + HotkeyClient.GetSpec("$actionId");
        }
    }
}
"@
[System.IO.File]::WriteAllText((Join-Path $target 'src\Payload\Config.cs'), $cfgCs, $utf8NoBom)

# 5. Driver.cs
$drvCs = @"
using System;
using System.IO;
using UnityEngine;
using WuxiaMod;

namespace $ns
{
    public sealed class Driver : MonoBehaviour
    {
        static Driver instance;
        static string modsDir;
        bool lastAllowed = true;
        int lastGateFrame = -999;

        public static void Ensure()
        {
            if (instance != null) return;
            modsDir = Directory.GetParent(Mod.Root).FullName;
            GameObject go = new GameObject("${ns}Driver");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Driver>();
        }

        bool IsAllowed()
        {
            if (!Config.Enabled) return false;
            if (Time.frameCount - lastGateFrame >= 30 || lastGateFrame < 0)
            {
                lastGateFrame = Time.frameCount;
                try { lastAllowed = string.IsNullOrEmpty(modsDir) || ManagerState.IsEnabled(modsDir, Mod.Name); }
                catch { lastAllowed = true; }
            }
            return lastAllowed;
        }

        void Update()
        {
            try
            {
                if (!IsAllowed()) return;
                if (HotkeyClient.IsDown("$actionId"))
                {
                    Log.Line("$Name triggered: " + Config.BannerText);
                }
            }
            catch (Exception ex)
            {
                Errors.Record("${ns}.tick", ex);
            }
        }

        public static string ModCommand(string[] p)
        {
            if (p.Length == 0) return null;
            if (!string.Equals(p[0], "${ns}".ToLowerInvariant(), StringComparison.OrdinalIgnoreCase)) return null;
            return "$Name alive (" + Config.Summary() + ")";
        }

        public static string ModHelp()
        {
            return "-- $Name --\n${ns} - 查看 Mod 运行状态";
        }
    }
}
"@
[System.IO.File]::WriteAllText((Join-Path $target 'src\Payload\Driver.cs'), $drvCs, $utf8NoBom)

# 6. build.ps1 / package.ps1 / README.md
if ($Mode -eq 'InRepo') {
  $buildScript = @"
param([string]`$GameRoot = '')
`$ErrorActionPreference = 'Stop'
`$repoRoot = Split-Path -Parent `$PSScriptRoot
& (Join-Path `$repoRoot 'Common\build-payload.ps1') -Mod $Name -RepoRoot `$repoRoot -GameRoot `$GameRoot
"@
} else {
  $repoEscaped = $repoRoot.Replace("'", "''")
  $buildScript = @"
param(
  [string]`$SdkRepo = '$repoEscaped',
  [string]`$GameRoot = '',
  [switch]`$Deploy
)
`$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath `$SdkRepo)) { throw "未找到 WuXiaMods SDK 仓库: `$SdkRepo，请通过 -SdkRepo 指定" }
& (Join-Path `$SdkRepo 'Common\tools\Build-ThirdPartyMod.ps1') -ModPath `$PSScriptRoot -RepoRoot `$SdkRepo -GameRoot `$GameRoot -Deploy:`$Deploy
"@
  $packScript = @"
param(
  [string]`$SdkRepo = '$repoEscaped',
  [string]`$OutDir = ''
)
`$ErrorActionPreference = 'Stop'
& (Join-Path `$SdkRepo 'Common\tools\Pack-Mod.ps1') -ModPath `$PSScriptRoot -OutDir `$OutDir
"@
  [System.IO.File]::WriteAllText((Join-Path $target 'package.ps1'), $packScript, $utf8NoBom)
}
[System.IO.File]::WriteAllText((Join-Path $target 'build.ps1'), $buildScript, $utf8NoBom)

$readme = @"
# $DisplayName ($Name)

- **作者**：$Author
- **类型**：$kind
- **依赖框架**：WuXiaMods (API v1)

## 快速构建与安装

``````powershell
.\build.ps1 [-Deploy]
``````

## 打包为分发包 (.wuxiamod.zip)

$(if ($Mode -eq 'External') { "``````powershell`n.\package.ps1`n``````" } else { "运行仓库工具 ``Common\tools\Pack-Mod.ps1 -ModPath $Name``。" })

生成压缩包后，玩家可在游戏内按 **F9 → 导入 Mod → 选择压缩包** 直接导入并勾选启用。
"@
[System.IO.File]::WriteAllText((Join-Path $target 'README.md'), $readme, $utf8NoBom)

Write-Host "OK: 已创建 Mod 骨架 -> $target (mode=$Mode, kind=$kind)" -ForegroundColor Green
