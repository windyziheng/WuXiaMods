# 进阶玩家源码自编译与部署指南

> 适合希望获取 GitHub 最新开发代码、自行编译与调试的进阶玩家。**无需安装 Visual Studio**，只需 Windows 10/11 系统自带组件！

---

## 一、环境要求

- **操作系统**：Windows 10 / 11（64 位或 32 位均可）
- **游戏本体**：已安装正版《侠客风云传》（推荐 Steam v1.0.3.1；WeGame / 凤凰等其他正版渠道亦通过交互确认支持）
- **系统内置编译工具链**（Windows 默认自带，无需额外下载 IDE）：
  - `%WINDIR%\Microsoft.NET\Framework\v3.5\csc.exe`
  - `%WINDIR%\Microsoft.NET\Framework\v2.0.50727\ilasm.exe`
  - Windows PowerShell 5.1+（或 PowerShell 7+）

> 如果极少数精简版 Windows 缺少 `.NET 3.5` 目录，打开「控制面板 → 程序 → 启用或关闭 Windows 功能」，勾选 `.NET Framework 3.5 (包括 .NET 2.0 和 3.0)` 即可。

---

## 二、两种克隆目录方式（均无缝支持）

框架已将「源码仓库目录 (`RepoRoot`)」与「游戏安装目录 (`GameRoot`)」彻底解耦，你可以任选一种方式：

### 方式 A：独立目录克隆（推荐，仓库更干净）
```powershell
git clone https://github.com/windyziheng/WuXiaMods.git D:\Code\WuXiaMods
cd D:\Code\WuXiaMods
```
或者直接双击资源管理器中的 **`编译并安装.bat`**。

### 方式 B：直接克隆为游戏 `Mods` 目录（原地开发模式）
```powershell
git clone https://github.com/windyziheng/WuXiaMods.git "<你的游戏路径>\Mods"
```
构建脚本会自动检测到上级目录有 `wuxia.exe`，自动进入原地编译模式，无需多份拷贝。

---

## 三、常用构建与部署命令

所有脚本均通过 [`Common/tools/Resolve-GameRoot.ps1`](../Common/tools/Resolve-GameRoot.ps1) 按以下优先级自动寻找游戏路径：
`-GameRoot` 参数 → `$env:WUXIA_GAME_ROOT` 环境变量 → 本地 `.wuxia-local.json` → 原地父目录 → Steam 注册表与 `libraryfolders.vdf`（AppID `377530`）→ 常见磁盘路径 → 交互选框。

### 1. 一键全量编译并部署到游戏
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-And-Install.ps1
```
- 手动指定游戏目录（如 WeGame 或绿色自定义路径）：
  ```powershell
  .\Build-And-Install.ps1 -GameRoot "E:\Games\Tale of Wuxia" -AllowCustomOriginal
  ```
- 脚本会全量编译 `Mod.dll`、`Shim.dll` 与全部 16 个内置 Mod 负载，仅增量同步程序文件与必要数据表到游戏目录，**严格保留**玩家既有的 `config.txt`、`hotkeys.txt`、`manager.txt` 及已导入三方 Mod，同时增量合并 `mods.txt`。

### 2. 仅重编某一个 Mod（不重编全仓）
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\build-payload.ps1 -Mod QuickBattle -Deploy
```
- 如修改了 `Common\src\` 下的公共文件，请运行全量编译 `.\Build-And-Install.ps1`（因为每个 Mod 都将公共源码编译进各自独立 DLL 以实现完全隔离）。

### 3. 导出发给朋友的一键安装包（Release Zip）
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Export-Release.ps1 -Version 1.0.0
```
产物将生成于 `dist\WuXiaMods-v1.0.0-Release.zip`、`dist\WuXiaMods-v1.0.0-Release.zip.sha256` 与 `dist\WuXiaMods-manifest.json`（供游戏内一键更新读取版本差与 SHA-256 校验），zip 内含编译产物、白名单数据资产、`framework.txt` / `release-manifest.json`、小白双击安装器与单文件 `侠客风云传全攻略手册.html`。

### 4. 校验与卸载还原
```powershell
# 查看当前游戏内入口文件哈希与各 Mod 运行期加载状态（8=正常，9=启动停用跳过）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Install-ModDll.ps1 -Action Verify

# 卸载注入入口并精确还原原版 Mod.dll
powershell -NoProfile -ExecutionPolicy Bypass -File .\Uninstall.ps1
```

---

## 四、运行离线自动化回归测试

无需打开游戏，即可验证整个框架的文件契约、数据包合并、快捷键防冲突、版本/兼容引擎与三方导入闭环：

```powershell
# 1. 重编测试宿主（TestManager.exe / TestManifest.exe / TestPayloads.exe）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\build-entry.ps1 -NoInstall -Tools

# 2. 运行管理器/快捷键/版本兼容/更新安全核心契约回归（73 项断言）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Test-Manager.ps1

# 3. 运行外部数据 Mod 多包合并视图回归（74 项断言）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Test-DataMod.ps1 -SkipReal

# 4. 运行非核心 Mod 零耦合隔离静态守卫
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Test-Isolation.ps1

# 5. 运行 Mod 版本号、单原作者与 Schema v2 元数据守卫
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Test-ModMeta.ps1 -Diff

# 6. 运行文档规范、GFM 转义、链接可达性与变更联动守卫
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Test-Docs.ps1 -Diff
```

## 五、活体诊断与日志排错

通过 Steam 启动游戏后：
```powershell
# 一键健康体检（含活体 REPL 探活与异常检查）
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Test-ModHealth.ps1

# 只查看近期异常或 native 状态字节
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Get-ModLog.ps1 -ErrorsOnly

# 向运行中指定 Mod 的 REPL 发送交互指令
powershell -NoProfile -ExecutionPolicy Bypass -File .\Common\tools\Send-Cmd.ps1 -Mod ModManager "mgr list"
```
