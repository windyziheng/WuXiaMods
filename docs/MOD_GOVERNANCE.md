# Mod 版本治理、作者署名与双轨更新规范

> 本文档定义 **WuXiaMods** 的版本管理、作者/贡献者署名规则、GitHub 主仓协作标准、游戏内一键更新机制，以及非 GitHub 三方 Mod 的 7 维兼容性检测标准。

---

## 一、作者署名与贡献者制度（单原作者 + 多贡献者）

为了保证每位开发者的长期署名权并避免构建脚本依赖本机操作系统用户名或磁盘路径，本框架实行严格的**单原作者 + 多贡献者**制度：

1. **本地主动配置署名（不入库）**：
   首次开发或维护 Mod 时，建议先在本机仓库根目录生成私密配置 `.wuxia-author.json`（已被 `.gitignore` 严格忽略，**严禁提交到 Git 或打包进 Release**）：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Set-AuthorProfile.ps1 `
     -Author "你的GitHub昵称" -Email "you@example.com" -Homepage "https://github.com/you"
   ```
   署名解析器 [`Resolve-Author.ps1`](../Common/tools/Resolve-Author.ps1) 按以下优先级解析署名（**绝不读取 OS 用户名或本机磁盘路径**）：
   `-Author` 显式参数 → 仓库根目录 `.wuxia-author.json` → 仓库局部 `git config user.name / user.email`。

2. **原作者不可篡改**：
   每个 Mod 在 `modinfo.txt` 中的 `author=` 仅允许填写**一位原始创作者**（禁止空值、占位词 `YourName`/`Unknown`、逗号多人合写或路径字符）。
   - 该 Mod 首次合入仓库并记录 `author=` 后，**原作者署名永久冻结**，后续优化或修复 PR 禁止改写原作者字段（`Test-ModMeta.ps1 -Diff` 自动拦截）。
   - 所有 16 个内置基础 Mod 在 v1.0.0 治理起点统一重置为 `version=1.0.0`、`author=MoChan`。

3. **贡献者追加流程**：
   当开发者为已有 Mod 提交功能增强、Bug 修复或适配 PR 时，请使用 [`Add-Contributor.ps1`](../Common/tools/Add-Contributor.ps1) 将本人追加至 `contributors=` 字段：
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Add-Contributor.ps1 -Mod QuickBattle
   ```
   游戏内 `F9` Mod 管理器详情页及更新清单均会并列展示「作者」与「贡献者」。

---

## 二、版本语义与 ABI 兼容性契约（Schema v2）

### 1. 框架级版本清单 (`Common/version.txt`)
仓库级 SDK 与套装版本号统一定义于 [`Common/version.txt`](../Common/version.txt)，并在构建与安装时同步为游戏侧的 `Mods\framework.txt`：
- `framework_version`：当前官方套件语义化版本（如 `1.0.0`，随 GitHub Release `v1.0.0` 递增）
- `api_version`：公共 SDK ABI 整数版本号（仅发生破坏性签名变更时递增）
- `min_supported_api`：当前框架最低兼容的旧版 ABI（淘汰过旧三方包时上调）
- `game_version`：基准测试游戏版本（`1.0.3.1`）
- `repo`：默认更新检查仓库（`windyziheng/WuXiaMods`）

### 2. Mod 元数据契约 (`modinfo.txt` Schema v2)
每个 Mod 目录下必须维护 `modinfo.txt`（格式参考 [`MOD_DEV_GUIDE.md`](MOD_DEV_GUIDE.md)）：
- 关键新增字段：
  - `contributors`：逗号分隔的贡献者名单（自动去重，不重复收录原作者）
  - `license`：开源协议（默认 `MIT`）
  - `min_api` / `max_api`：兼容的框架 ABI 上下限（`max_api` 省略表示暂不限上限）
  - `sdk_version`：编译时所依赖的公共层版本号（如 `1.0.0`）
  - `game_version`：经实测兼容的游戏版本号（支持 `1.0.3.*` 通配符）
  - `source_origin`：`builtin`（官方内置）/ `community`（社区 PR 集成）/ `third_party`（独立外部三方）
  - `update_repo`：（仅 `third_party` 可选）独立托管的 GitHub `owner/repo`，用于 `F9 → 检查更新` 探测新版提示
- **PE 编译期 ABI 指纹**：`build-payload.ps1` 与 `Build-ThirdPartyMod.ps1` 会在编译时写入 `[assembly: AssemblyVersion]`、`AssemblyFileVersion`、`AssemblyInformationalVersion` 与 `[assembly: AssemblyDescription("wuxiamod|id=...|ver=...|api=...|sdk=...")]`，`ModPackage.TryReadAssemblyStamp` 可在不加载进 `AppDomain` 的前提下纯只读核验 DLL 的真实 ABI 与宣称是否一致。
- **元数据静检守卫 (`Test-ModMeta.ps1`)**：校验所有 Mod 的 Schema 合法性、原作者不可篡改（`-Diff`），并对「源码已修改但 `version=` 未递增」给出提醒。

---

## 三、三方 Mod 双轨接入规范

| 维度 | 轨道 A：GitHub 主仓集成 (`source_origin=community`) | 轨道 B：非 GitHub 独立三方包 (`source_origin=third_party` / `data`) |
|---|---|---|
| **生成脚手架** | `New-Mod.ps1 -Name MyMod -Mode InRepo` | `New-Mod.ps1 -Name MyMod -Mode External -OutDir <目录>` |
| **分发方式** | 提交 Pull Request 合入 `windyziheng/WuXiaMods` 主仓 | 用 `Build-ThirdPartyMod.ps1` + `Pack-Mod.ps1` 打包 `.wuxiamod.zip` 与 `.sha256` 独立分发 |
| **玩家安装** | 随官方 Release 更新一键装入 / 自动升级 | 玩家在游戏内 **F9 → 导入 Mod**（或离线 `Import-Mod.ps1`）装入 |
| **自动更新** | 与官方 `builtin` Mod 一同通过 `F9 → 检查更新` 原子升级 | 不受主仓一键更新覆盖（若填写 `update_repo=owner/repo` 会顺带提示远端新版链接；本地/未填 `update_repo` 标为非 GitHub 来源） |
| **保护与卸载** | 受保护目录，禁止三方导入器覆盖或 F9 误卸载 | 可随时在 F9 一键「卸载 Mod」，支持覆盖升级并保留个人 `config.txt` |

---

## 四、GitHub Release 一键更新与网络容错

`ModManager`（`F9`）顶部栏新增 **「检查更新」**，核心逻辑由 `UpdateCore.cs`、`UpdateHelper.cs` 与 `UpdateUI.cs` 协同完成：

1. **为什么走隐藏 PowerShell 子进程**：
   游戏内建 Unity 4.6.9f1 Mono 缺乏 TLS 1.2 加密套件与现代根证书库；因此全部 HTTPS 请求与解压校验均在隐藏 `powershell.exe` 子进程中开启 TLS 1.2 异步执行，**主游戏线程零阻塞**，且自动继承系统代理并支持 `update_mirror`（仅接受 `https://` 前缀）。
2. **多级容错**：
   - 自动检测策略支持 `每日一次`（默认：成功冷却 24 小时，失败退避 1 小时不反复刷请求）、`每次启动` 与 `关闭(仅手动)`；
   - 镜像节点连接失败时自动回退 GitHub 直连；
   - GitHub API 403/429 限流时自动回退请求 `https://github.com/windyziheng/WuXiaMods/releases/latest` 重定向解析最新 tag；
   - 离线 / DNS 异常 / 10 秒连接超时 / 404 未发版 / SHA-256 校验失败 / 取消操作均返回清晰的中文状态说明，且保留「打开 Release 页」浏览器直达入口。
3. **下载白名单与原子安装**：
   - 仅允许 `https://` 的 GitHub Releases / `objects.githubusercontent.com` / 玩家明确配置的 `https://` 镜像下载；
   - 强制比对 `.zip.sha256` / `WuXiaMods-manifest.json` 校验和，以及验证包内 `payload\Mod.dll`、`Shim.dll` 与 `mods.txt` 完整结构；
   - 更新前自动备份 `mods.txt` / `framework.txt` / `release-manifest.json` 至 `Mods\.updater\backup\`，绝不覆盖任何个人 `config.txt`、`hotkeys.txt`、`manager.txt` 及 `source_origin=third_party` 目录；
   - 若正在运行中的 DLL 被 Windows 锁定，使用 `.old` 换名或 `.next` 暂存，标记重启待生效，并在下次从 Steam 启动时由 `Shim.cs` `FlushPendingDeletes` 自动清理旧文件并晋升 `.next`。

---

## 五、非 GitHub 三方 Mod 7 维兼容性检查引擎 (`CompatChecker`)

所有本地 Mod 在 F9 打开或执行「检查更新」时都会接受 [`CompatChecker.cs`](../Common/src/CompatChecker.cs) 的 7 维只读预检：

1. **框架 API ABI（`min_api` / `max_api` / `min_supported_api` / PE 指纹）**：检测是否需要高于当前（或拟升级目标版本）框架的 API，或已被新版本淘汰。
2. **前置与互斥关系（`requires` / `conflicts`）**：解析逗号分隔的约束（如 `ModManager>=1.0.0`），识别缺失前置、版本不满足、前置未启用或与已启用 Mod 互斥。
3. **游戏版本匹配（`game_version`）**：对比实测 `GameGlobal.m_strVersion` 与声明区间（支持 `1.0.3.*`、`>=1.0.3.0`）。
4. **来源溯源（GitHub vs 本地三方）**：未通过官方 Git PR 集成且未声明 `update_repo` 的本地包，会在列表与详情卡标注非 GitHub 托管提示。
5. **外部数据 Mod 覆盖冲突**：扫描合并账本，提示官方通道文件数量、跨版本不匹配（`version-mismatch`）与被更高优先级包覆盖情况。
6. **运行期健康状态**：汇总 `native.txt` 非正常状态码与本次启动 `Errors` 异常累计。
7. **SDK 元数据完整度**：外部代码 Mod 若缺少 `min_api` 或 `sdk_version` 声明，给出跨版本 ABI 不可严格保证的注意提示。

当用户尝试启用判定为 **`不兼容`（`CompatSeverity.Error`）** 的 Mod 时，F9 管理器会弹出二次确认窗展示详细原因，允许取消或显式点击「仍强行启用」；已启用的严重不兼容项也会同步出现在启动健康弹窗中提醒排查。
