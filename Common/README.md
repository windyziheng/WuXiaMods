# Mods\Common · 公共层（所有 Mod 共用的通用能力）

**全部 16 个内置 Mod**（Mod 管理器 / 快捷键管理 / 窗口缩放 / 性能优化 / 快速存档 / 快速开局 / 送礼好感显示 / 问答答案高亮 / 武林通鉴 / 江湖舆图 / 移速调节 / 体力调节 / 闲逛事件自选 / 城镇小游戏 / 小游戏自动化 / 快速战斗）的公共部分都摘在这里：
公共文档、原生入口链（含入口分支）、托管脚手架、构建管线与诊断工具。
**Mod 目录里只剩自己的玩法逻辑**，构建时把本层源码编译进各自负载。

## 目录

```
Mods\
  mods.txt                 Mod 清单（入口分支的唯一事实来源：目录|负载|命名空间；行序=加载顺序）
  manager.txt              管理器状态（目录|启用|优先级）：公共 Runner 门控依据
  Common\
    src\                   公共托管源码（编译进每个 Mod 负载）
      Mod.cs               Mod 上下文 / Log
      ConfigFile.cs        config.txt 解析/原位更新（纯文件逻辑）
      ManagerState.cs      manager.txt 读写（启停/优先级）
      ModManifest.cs       mods.txt 托管侧解析/保注释重写
      ConfigSchema.cs      config.schema.txt 解析 + 值校验
      ModEntry.cs          公共入口分支（mode.txt: log / types / runner）+ Hooks（热重载）
      Runner.cs            持久主循环 + cmd.txt REPL 轮询 + 管理器门控
      ReplCore.cs          公共 REPL 命令集（含 reload/gate；Mod 用 Extension/ExtraHelp 扩展）
      Util.cs              统一反射助手 + 全量格式化 + analysis 输出
      Ngui.cs              反射 NGUI widget 工厂（UI Mod 共享；深度/锚定/事件 wiring）
      UiKit.cs             通用 UI 构件（框/复选/绿钮/阴影/裁剪/滚动区；UI Mod 共享）
      IlDump.cs            IL 反汇编器
      TypeDump.cs          游戏类型面转储
      Diagnostics.cs       异常捕获（Errors→errors.log）+ 健康统计（Health）
    builder\               原生入口与诊断源码
      Mod.il               ilasm 原生导出壳（_HelloWorld@0）
      Shim.cs              csc 引导：链式保留原版 Hook + 按清单加载所有 Mod
      MiniDebugger.cs / TestDllHost.cs / TestManifest.cs / TestPayloads.cs / TestManager.cs
    tools\                 Send-Cmd.ps1(-Mod) / Get-ModLog.ps1(日志分析) / Test-ModHealth.ps1(体检)
                           Test-Manager.ps1(管理器文件契约测试) / Install-ModDll.ps1 / PE/程序集/模块检查 / gametools
      intel\              取证、提取与校验脚本（extract-codex.js / validate-intel.js / send.ps1 / dump-movies.ps1
                           / analyze-movies.js / movielib.js / gen-develop-catalog.js / trace-heroines.js
                           / trace-routes.js / audit-groups.js / check-graph.js）
    docs\                  architecture.md / troubleshooting.md / repl.md / ui-build-playbook.md
      intel\              轨道一：AI Agent 机读层 & 技术取证规格（入口见 AGENT_INDEX.md / README.md）
        AGENT_INDEX.md    AI Agent 极速路由、防幻觉红线、校验命令
        data\             10 份全量结构化 JSON 数据集 + schema.md（武功/内功/装备/天书/天赋/商店/宝箱/称号/闲逛/四城）
        martial-arts.md / equipment.md / tactics-and-titles.md / world-quests-and-stores.md
        overview.md / endings.md / heroines.md / gifts.md / talents.md / achievements.md
        develop-mechanics.md / events-catalog.md / routes-and-quests.md / minigames.md / qanda.md / ui-style.md
        reverse\          ⚠ 原始逆向证据（IL/电影转储/表 dump/REPL），仅本地、已 gitignore
      guides\             轨道二：面向真实玩家的通俗攻略库（README.md + 01~10 章节，标准 Markdown）
    build\                 构建产物（Mod.dll / Shim.dll / 诊断 exe）
    backup\                原版 Mod.dll + sha256（安装校验用）
    build-entry.ps1        构建+安装共用入口（-NoInstall / -Uninstall / -Verify / -Tools）
    build-payload.ps1      编译单个 Mod 负载（-Mod <名>）
```

## 入口链（一份入口服务所有 Mod）

```
游戏启动 → LoadLibrary("Mod.dll") → _HelloWorld@0
  Mod.dll (ilasm 壳) → Shim.dll (csc 引导)
    ├→ ModHook.dll（原版资源解密 Hook，字节级保留）
    └→ 读 Mods\mods.txt，逐个载入（每个 Mod 独立守卫）：
         Mods\ModManager\payload\ModManager.dll           → ModManager.Bootstrap.Run()
         Mods\AutoMiniGame\payload\Payload.dll            → Payload.Bootstrap.Run()
         Mods\AnswerHighlight\payload\AnswerHighlight.dll → AnswerHighlight.Bootstrap.Run()
```

- 每个 Mod 的 `Bootstrap.Run()` 是薄壳，调公共 `ModEntry.Run`：发现根目录 → 加载各自配置 →
  `mode.txt` 分支（log/types/runner）→ 挂公共 `Runner`（每帧 Tick + REPL 轮询）。
- 状态：链 → `Common\logs\native.txt`；各 Mod → `Mods\<名>\logs\native.txt`（8 = 成功）。
- 详见 `docs\architecture.md`、`docs\troubleshooting.md`、`docs\repl.md`。

## 构建

```powershell
# 单个 Mod 负载（公共 src + Mod src → 各自 payload）
pwsh -NoProfile -File Mods\Common\build-payload.ps1 -Mod AnswerHighlight
pwsh -NoProfile -File Mods\Common\build-payload.ps1 -Mod AutoMiniGame
# 共用原生入口（改了 Shim/清单机制才需要）
pwsh -NoProfile -File Mods\Common\build-entry.ps1            # 构建+安装
pwsh -NoProfile -File Mods\Common\build-entry.ps1 -Verify    # 哈希+运行状态
pwsh -NoProfile -File Mods\Common\build-entry.ps1 -Uninstall # 精确还原原版
```

Mod 目录下的 `build.ps1` / `build-all.ps1` 是上述管线的便捷包装。
**构建/安装后经 Steam 完全退出并重启游戏**（脚本绝不启动/强杀游戏）。

## 日志分析 / 异常排查 / 验证

```powershell
# 一键体检（静态检查 + 游戏在运行时自动 REPL 实测；退出码 0/1/2 = 过/警告/失败）
pwsh -NoProfile -File Mods\Common\tools\Test-ModHealth.ps1
# 日志分析（native 状态解码、错误过滤、errors.log 堆栈、游戏日志签名、实时跟踪）
pwsh -NoProfile -File Mods\Common\tools\Get-ModLog.ps1 -ErrorsOnly
pwsh -NoProfile -File Mods\Common\tools\Get-ModLog.ps1 -GameLog
# 游戏内（经 Send-Cmd）：health 健康报告 / errors 最近异常 / selftest 验证套件
pwsh -NoProfile -File Mods\Common\tools\Send-Cmd.ps1 -Mod AutoMiniGame "selftest"
```

公共守卫（入口致命错误、每帧 tick、轮询、命令执行）捕获的异常自动进
`Errors` 环形缓冲并持久化到各 Mod `logs\errors.log`（含堆栈）。
排查流程与工具细节见 `docs\troubleshooting.md` 第 4/5 节。

## 安装纪律（沿用 ALI213 jylzz v3.0 范式）

1. **只增不毁**：原版 `Mod.dll` 逐字节保留（`ModHook.dll` + `backup\`），运行时链式加载；卸载精确还原。
2. **用官方通道**：代码走 `Mod.dll` 槽；私有文件放 `Mods\<名>\`，不与游戏扫描的 `Mods\<版本>\` 冲突。
3. **编译器产出，不猜**：PE 由 ilasm 生成、引导由 csc 校验；关键事实经反汇编/实测确认。
4. **经 Steam 启动**：游戏需要 Steamworks 上下文。

## 新增一个 Mod（三步）

1. 建 `Mods\<新Mod>\src\Payload\`，写薄壳 `Bootstrap.cs`（填 `ModHooks`：Configure/Tick/Command）与玩法逻辑；
   反射/REPL/日志直接用命名空间 `WuxiaMod` 下的公共类（`Mod` / `Log` / `ReplCore` / `Util` 等，见 `src\`）。
2. `Mods\mods.txt` 加一行：`<新Mod>|<新Mod>\payload\<dll名>|<命名空间>`。
3. `build-payload.ps1 -Mod <新Mod>` 编译；入口无需改动（清单驱动）。
