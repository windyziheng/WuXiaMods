# 为 WuXiaMods 做出贡献

欢迎提交 Bug 反馈、攻略勘误、性能优化方案与全新 Mod！

---

## 一、提交新 Mod 的两种方式

| 途径 | 适用场景 | 做法 |
|---|---|---|
| **独立发布三方包（推荐用于实验/重度改写）** | 玩法魔改、实验性功能、第三方个人项目 | 使用 `New-Mod.ps1 -Mode External` 开发并用 `Pack-Mod.ps1` 打出 `.wuxiamod.zip`，玩家可在游戏中按 **F9 → 导入 Mod** 直接加载 |
| **提交 GitHub PR 合入主仓** | 通用性强、长期维护且契合整体体验的高质量 Mod | 使用 `New-Mod.ps1 -Mode InRepo` 开发并提交 Pull Request，通过审核后随官方发布包内置 |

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
4. **中文沟通与提交信息**：
   - 玩家可见的 UI 文本、配置名称（`config.schema.txt`）、文档与 Git Commit Message 请使用**简体中文**（专有名词、命令、标识符保留原文）。
5. **Markdown 文档兼容写法**：
   - 正文中表示范围或近似值的波浪号必须转义为 `\~`（如 `25\~30`、`1年9月初 \~ 4年8月底`），不要直接写 `~`；GitHub（GFM）会把成对的 `~` 或 `~~` 解析成删除线。
   - 只有确实需要删除线时才使用未转义的 `~~文本~~`；行内代码中的 `~` 无需转义。
   - 自动生成 Markdown 的脚本必须调用 `Common/tools/intel/md-escape.js` 的 `escapeLiteralTildes()`，避免重新引入未转义波浪号。

---

## 三、提 PR 前自检清单

在发起 PR 前，请本地跑通以下命令确保全部通过：

```powershell
# 1. 全仓构建 15+ 个 Mod、入口与工具
powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-all.ps1 -NoInstall
powershell -NoProfile -ExecutionPolicy Bypass -File Common\build-entry.ps1 -NoInstall -Tools

# 2. 运行离线契约测试
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Manager.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-DataMod.ps1 -SkipReal

# 3. 测试 Release 出包安全审计
powershell -NoProfile -ExecutionPolicy Bypass -File Export-Release.ps1 -Version test-pr
```
如修改了游戏内交互逻辑或 UI 界面，请附带实机测试结果与截图说明。
