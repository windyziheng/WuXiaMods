# 游戏内 REPL（公共命令 + Mod 扩展）

每个 Mod 有**独立**的命令通道：写 `Mods\<Mod名>\cmd.txt`（以换行结尾），
负载里的公共 `Runner` 每 0.2s 轮询一次，把结果写到 `Mods\<Mod名>\logs\repl.txt`。

客户端（公共）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\tools\Send-Cmd.ps1 -Mod AutoMiniGame "ui"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\tools\Send-Cmd.ps1 -Mod AnswerHighlight "highlight status"
# 各 Mod 目录下有固定 -Mod 的便捷包装：Mods\<Mod名>\tools\Send-Cmd.ps1 "命令"
```

## 公共命令（`Common\src\ReplCore.cs`，所有 Mod 都有）

| 命令 | 作用 |
|---|---|
| `help` | 公共命令 + 本 Mod 专属命令一览 |
| `scene` | 当前场景 + 构建索引 + GameObject 数 |
| `types <substr>` | 列出全名含 substr 的类型（上限 600） |
| `members <Type>` | 类型的字段/属性/方法清单 |
| `ui` | UIManager 字典（Type → 层实例/激活状态） |
| `fields <Type>` | 存活实例的全部字段实时值（全量格式化） |
| `dump <Type>` | 字段 + 属性实时值 |
| `get <Type> <field>` | 读字段 |
| `set <Type> <field> <val>` | 写字段（int/float/bool/string/enum） |
| `call <Type> <method> [args...]` | 调方法（按参数个数匹配重载，`null` 可传引用类型） |
| `search <Type> <substr>` | 按名字过滤字段（约 250 条上限；`m_` 前缀字段恒显示） |
| `objects [substr]` | 列 GameObject（含未激活，上限 200） |
| `tree <name> [depth]` | GameObject 层级树（名字可含空格，末位数字为深度） |
| `openui <Type>` | 调 `UIManager.Get<T>()` 打开界面 |
| `shot [path]` | 截图（帧末写盘；相对路径基于本 Mod 目录） |
| `il <Type> <Method>` | 反汇编方法体（内存中已解密的真实 IL） |
| `ilfile <Type> <Method>` | 同上并写 `logs\il-<Type>-<Method>.txt` |
| `ilall <Type>` | 反汇编全部方法，写 `logs\ilall-<Type>.txt` |
| `health` | 本 Mod 运行健康报告：pid/mode/uptime/tick 与命令计数、Runner 对象状态、已记录异常数、链与本 Mod 的 native 状态 |
| `errors [n]` | 最近 n 条被公共守卫捕获的异常（含堆栈，默认 10；持久化在 `logs\errors.log`） |
| `selftest` | 游戏内验证套件：反射面/UIManager/场景/IL 反汇编/日志通道/配置/Runner/REPL 逐项 PASS/WARN/FAIL |
| `reload` | 重跑本 Mod 的 `Configure` 挂钩（热重载 config.txt；ModManager 改配置后自动调用） |
| `gate` | 本 Mod 的管理器门控状态（manager.txt 的 enabled/priority） |
| `textures [substr] [limit]` | 列内存中已解密的 Texture2D（名字/尺寸/格式/readable）——UI 取证 |
| `savetex <name> <path>` | 导出指定贴图为 PNG（非 readable 走 RenderTexture blit 回退） |
| `fonts` | 列 Font 资产（dynamic/字号/图集） |
| `atlas [name]` | 列 NGUI 图集；带名字则导出 sprite 名与矩形（换肤对齐用） |
| `log [path] [lines]` | tail 日志文件（默认 `logs/mod.log` 40 行） |

## Mod 专属命令（16 个内置 Mod 命令前缀一览）

- **ModManager**：`mgr list/open/close/toggle/enable/disable/load/reload/set/get/reset/priority/move/sort/add/remove/info/log/selftest/world`、`mgr enable <mod> [force]`、`mgr compat [all|<id>]`、`mgr update open|close|check|cancel|apply|mock|status`、`mgr import|uninstall`、`mgr feedback open|close|status|saves|preview|pack`、`mgr banner`、`mgr flush|cache|cacheclear`、`mgr loadingdemo`、`mgr vanillafix`、`mgr datamod …` 及 UI 调试子命令（`res/uiinfo/dcdump/scroll/hover/uidbg/entrydbg/uiclick/dlgpath`）—— 见 `ModManager/README.md`。
- **HotkeyManager**：`hk list|get|set|clear|reset|rclick|movestyle|move|open|close|filter|capture|cancel|hook|skip|selftest` —— 见 `HotkeyManager/README.md`。
- **WindowScale**：`ws status|size|scale|fit|range|cams|overlays|style|restore|selftest` —— 见 `WindowScale/README.md`。
- **PerfBoost**：`perf status|hw|preset|balance|set|hud|restore|selftest` —— 见 `PerfBoost/README.md`。
- **QuickSave**：`qsl status|save|load|key|slot|selftest` —— 见 `QuickSave/README.md`。
- **QuickStart**：`qs status|intro|fire|reset|temple|reload|selftest` —— 见 `QuickStart/README.md`。
- **GiftAffinity**：`gift status|list|selftest` —— 见 `GiftAffinity/README.md`。
- **AnswerHighlight**：`highlight`、`talk`、`dumpq`、`catalog`、`scanqa`、`dumptalk`、`talkgroup`、`dumpmovie`、`dumpdata`、`textfile`、`closeq`；其 `il/ilfile/ilall` 覆写为写 `analysis\` —— 见 `AnswerHighlight/README.md`。
- **WuxiaCodex**：`codex status|open|close|nav|back|click|search|scroll|spoiler|snap|selftest` —— 见 `WuxiaCodex/README.md`。
- **WuxiaMap**：`map status|scan|capture|open|close|mini|zoom|focus|filter|orient|nav|goto|offmesh|selftest` —— 见 `WuxiaMap/README.md`。
- **MapSpeed**：`speed status|mode|mult|min|max|reset|reload|restore|selftest` —— 见 `MapSpeed/README.md`。
- **PhysicalTune**：`phy status|list|dev|set|reset|reload|restore|selftest` —— 见 `PhysicalTune/README.md`。
- **WanderPicker**：`wander status|list|open|close|scroll|reload|set|reset|selftest` —— 见 `WanderPicker/README.md`。
- **TownMiniGame**：`craft status|check|time|talk|click|open|close|reload|set|reset|selftest` —— 见 `TownMiniGame/README.md`。
- **AutoMiniGame**：`auto <mining|herbs|hunt|fish|treasure|alchemy|cooking|flower|puzzle|acupuncture|all> on|off|status`、`speed [status|on|off|reset|mining …|hunt …|herbs …]`（含采药一键全挖）、`mock …`、`bag`、`books` —— 见 `AutoMiniGame/README.md`。
- **QuickBattle**：`qb status|preview|key|selftest` —— 见 `QuickBattle/README.md`。

## 扩展契约（新 Mod 如何挂自己的命令）

公共命令集通过两个静态挂钩扩展（每个负载自带一份副本，互不干扰）：

```csharp
ReplCore.Extension = MyCommands.ModCommand;  // string[](已分词参数) → string；返回 null = 交给公共命令
ReplCore.ExtraHelp = MyCommands.ModHelp();   // help 末尾追加的专属命令行
```

Mod 的 `Bootstrap.Run()` 里注册一次即可；`Runner` 轮询到的命令经
`ModHooks.Command → Mod 命令表 → ReplCore` 依次分发。
