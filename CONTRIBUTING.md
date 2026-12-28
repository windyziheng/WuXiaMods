# 为 WuXiaMods 做出贡献

欢迎提交 Bug 反馈、攻略勘误、性能优化方案与全新 Mod！

---

## 一、提交新 Mod 的两种方式

> 作者署名、版本号语义、ABI 兼容与双轨规则详阅 [**Mod 版本治理与双轨规范**](docs/MOD_GOVERNANCE.md)。

| 途径 | 适用场景 | 做法 |
|---|---|---|
| **独立发布三方包（推荐用于实验/重度改写）** | 玩法魔改、实验性功能、第三方个人项目 | 使用 `New-Mod.ps1 -Mode External` 开发并用 `Pack-Mod.ps1` 打出 `.wuxiamod.zip` 与 `.sha256`，玩家可在游戏中按 **F9 → 导入 Mod** 直接加载，接受 7 维兼容性预检 |
| **提交 GitHub PR 合入主仓** | 通用性强、长期维护且契合整体体验的高质量 Mod | 使用 `New-Mod.ps1 -Mode InRepo` 开发并提交 Pull Request（`source_origin=community`），通过审核后随官方 Release 一键更新同步下发 |

### 作者署名与贡献者纪律（单原作者 + 多贡献者）
1. 首次参与开发可先在仓库根目录配置本地 `.wuxia-author.json`（已 `.gitignore`，不入库、不依赖本机 OS 用户名）：
   `powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Set-AuthorProfile.ps1 -Author "<你的GitHub昵称>" -Email "<邮箱>"`
2. 每个 Mod 在 `modinfo.txt` 中的 `author=` **永久冻结为唯一原作者**，修改或优化他人 Mod **禁止改写 `author=`**，请用 `Common\tools\Add-Contributor.ps1 -Mod <目录名>` 追加到 `contributors=` 字段，并按需递增 `version=`。

---

## 二、合入主仓（PR）必须遵守的规范

1. **默认启停与防剧透分级原则**：
   - 凡涉及剧情/宝箱/题库/好感度等**剧透或作弊性质**，或者显著改变战斗/养成数值平衡的 Mod，`modinfo.txt` 中必须设置 **`default_enabled=0`**（默认停用），待玩家按 `F9` 自主选择开启。
   - 仅纯界面便利、渲染修复、无数值破坏的基础设施才允许考虑 `default_enabled=1`。
2. **快捷键接入规范**：
   - 凡需要响应键盘快捷键的新增 Mod，**必须**通过 `HotkeyClient.RegisterAction(...)` + `HotkeyClient.IsDown(...)` 注册，禁止直接手写配置文件快捷键或绕过 `HotkeyManager` 私自调 `Input.GetKeyDown`。
   - 弹出面板的 Mod 需正确接入 `HotkeyClient.RawKeyDown(KeyCode.Escape)`（支持鼠标右键同步返回）并注意 `m_bCFormOpen` 暂停契约。
3. **绝对无硬编码、无版权二进制、零侵入原版**：
   - 代码与脚本内**严禁**出现个人磁盘绝对路径（如 `H:\...`、`D:\...`）。
   - **严禁**提交任何 `.dll`、`.exe`、游戏原生纹理/立绘 PNG、未整理的原始题库/文本 dump（应先参考 `Common/docs/intel/README.md` 与 `.gitignore`）。
   - 严守 `.NET 3.5 / C# 3.0` 语法规范（避免 C# 4.0+ 特性）。
   - 非核心 Mod 之间禁止硬耦合，跨 Mod 协作请统一走公共 **`ModBus`** 软总线（并在提交前通过 `Test-Isolation.ps1` 静态守卫）；游戏进程内打包 `.zip` 必须使用纯托管 **`ZipCreate`**，禁用 `System.IO.Compression.DeflateStream`（Unity 4.6.9f1 Mono 缺失 `CreateZStream`）。
4. **中文沟通与提交信息**：
   - 玩家可见的 UI 文本、配置名称（`config.schema.txt`）、文档与 Git Commit Message 请使用**简体中文**（专有名词、命令、标识符保留原文）。
5. **Markdown 与 GitHub（GFM）文档规范**（均由 `Common\tools\Test-Docs.ps1` 自动校验）：
   - **波浪号转义**：正文中表示范围或近似值的波浪号必须转义为 `\~`（如 `25\~30`、`1年9月初 \~ 4年8月底`），不要直接写 `~`；GFM 会把成对 `~` 或 `~~` 解析成删除线。只有确实需要删除线时才用 `~~文本~~`；行内代码内无需转义。自动生成脚本须调用 `Common/tools/intel/md-escape.js` 的 `escapeLiteralTildes()`；存量单 `~` 可用 `Test-Docs.ps1 -FixTildes` 自动转义。
   - **链接规范**：相对路径一律使用正斜杠 **`/`**（禁用 `\`），且目标文件**必须已被 Git 追踪**——严禁链接到 `.gitignore` 本地产物（如 `reverse/`、`analysis/`、`shots/`），避免 GitHub 404。
   - **CLI 兼容**：文档命令统一写 `powershell -NoProfile -ExecutionPolicy Bypass -File ...`，避免写 `pwsh`（Win10/11 默认仅自带 PowerShell 5.1）。
   - **隐私与地址**：严禁出现本机绝对路径、私有标记或过期仓库地址；克隆地址统一为 `https://github.com/windyziheng/WuXiaMods.git`。
   - **数字口径**：涉及装备总数/可获取数、断言数、Mod 数量等统计时，与脚本/数据源保持一致（如装备写明 `209 项（208 可获取）`）。

---

## 三、改代码 → 必更文档联动矩阵

> 提交前可跑 `Test-Docs.ps1 -Diff`（或 `-Diff -Staged`），脚本会按 `git diff` 自动提醒本表中的待检文档。

| 变更内容 | 必查 / 必更文档 |
|---|---|
| 修改某内置 Mod 的功能 / 配置 / 快捷键 / REPL | `<Mod>/README.md`；若改了默认键位、核心能力或面向小白的体验，同步 `README.md`、`Common/release/使用说明.txt`、`docs/PLAYER_GUIDE.md`、`Common/docs/repl.md` |
| 新增 / 移除 Mod（改 `mods.txt`） | `README.md`（总表与启停计数）、`Common/README.md`、`Common/docs/repl.md`、`docs/PLAYER_GUIDE.md`、`CONTRIBUTING.md`、新 Mod 的 `README.md` + `config.schema.txt` |
| 新增 / 修改 `Common/src/*.cs` 公共 SDK | `Common/README.md`、`Common/docs/architecture.md`；涉及外部开发契约（如 `ModBus` / `HotkeyClient` / `ZipCreate`）同步 `docs/MOD_DEV_GUIDE.md` |
| 新增 / 修改 `Common/tools/*.ps1` 工具脚本 | `Common/README.md`、`Common/docs/architecture.md` |
| 增删离线测试断言（`TestManager.cs` / `Test-DataMod.ps1`） | `docs/BUILD_GUIDE.md`、`ModManager/README.md`、`Common/docs/architecture.md` |
| 修改 `ModManager` 问题反馈 / 诊断打包 / 启动弹窗 | `ModManager/README.md`、`ModManager/docs/design.md`、`docs/PLAYER_GUIDE.md`、`Common/release/使用说明.txt` |
| 修改 `Common/docs/guides/` 或 `intel/` | 运行 `node Common\tools\intel\validate-intel.js`（及核对 `Build-Guides.ps1` 渲染） |
| 修改 `Common/version.txt` / `Update*` / `CompatChecker` | `docs/MOD_GOVERNANCE.md`、`ModManager/README.md`、`ModManager/docs/design.md`、`docs/PLAYER_GUIDE.md`、`Common/release/使用说明.txt` |

---

## 四、提 PR 前自检清单

在发起 PR 前，请本地跑通以下命令确保全部通过：

```powershell
# 1. 全仓构建 16 个内置 Mod、入口与工具
powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-all.ps1 -NoInstall
powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1 -NoInstall -Tools

# 2. 运行离线契约、隔离守卫与文档规范守卫（含 git diff 联动提醒）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Manager.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-DataMod.ps1 -SkipReal
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Isolation.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-ModMeta.ps1 -Diff
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Docs.ps1 -Diff

# 3. 测试 Release 出包安全审计（若改动 guides/intel，再加跑 node Common\tools\intel\validate-intel.js）
powershell -NoProfile -ExecutionPolicy Bypass -File Export-Release.ps1 -Version test-pr
```
如修改了游戏内交互逻辑或 UI 界面，请附带实机测试结果与截图说明。
