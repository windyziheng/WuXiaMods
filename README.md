# WuXiaMods

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

《侠客风云传》（*Tale of Wuxia*）模块化 Mod 套件：**共用注入链 + 游戏内管理器 + 独立功能 Mod + 逆向实证支撑的公共工具与文档**。

A modular mod suite for *Tale of Wuxia* (Unity 4.6 / NGUI): one shared injection chain, an in-game mod manager, independent gameplay mods, and a common reflection/IL/diagnostics toolchain backed by cited reverse-engineering evidence.

> 粉丝自制学习/研究项目，与游戏官方无关。**仓库不分发任何游戏资产**（见[版权与声明](#版权与声明)）。

---

## 特性

- **一条共用注入链**：`Mod.dll → Shim.dll → ModHook.dll(游戏原始 hook) → Mono 嵌入 API`，按清单优先级顺序只加载**已启用**的 Mod 负载（停用项启动期跳过、状态码 `9`，零内存/轮询占用；F9 勾选时当场即时热载，无需重启）；入口分支、日志、REPL、反射/IL、诊断全部公共化。
- **Mod 相互独立**：独立程序集 / 配置 / 日志 / 开关；关掉或删除任意一个不影响其余。
- **游戏内管理器**（`ModManager`）：设置菜单第 4 块木牌（系统设定之下）或 **F9** 进入；启停 / 加载顺序 / 优先级 / 配置热重载 / 内存感知页缓存 / 日志查看 / 自检。
- **窗口缩放**（`WindowScale`）：窗口化下支持像普通 Windows 窗口一样拖拽边框任意拉伸，画面严格保持原版 16:9 比例缩放居中并黑边填充；全屏模式零介入，停用自动还原窗口样式。
- **性能优化**（`PerfBoost`）：跨硬件 5 维自适应引擎（CPU / GPU / 内存与 32 位 VAS / 硬盘 / 分辨率智能适配），涵盖三阶段无损读条加速、SSAO 深度缓冲泄漏修复、远距点光源与非剧情 NPC 裁剪及可选 F10 实时性能角标，停用即精确还原。
- **快速开局**（`QuickStart`）：可选跳过启动开场动画直达主菜单、新游戏自动快进序章/杜康开场并打通仇霸教程战，及捏人圣堂之力临时覆盖（不写周目存档），停用即回原版。
- **外部数据 Mod 导入**：其他作者的官方通道数据包（标准 `Mods\<版本>` 树、**纯 TextFiles 扁平包**、或 **rar/zip/7z 压缩包**；zip 内置零依赖解析，rar/7z 通用工具链自动发现）经 F9"导入数据Mod"（系统文件夹/文件选择器）或 `Import-DataMod.ps1` / `mgr datamod import` 导入自建库（源只读、不入库）；多 Mod 共存按优先级逐文件裁决（导入按数据量自动赋值，小者优先），F9 勾选即启停（硬链接合并视图 + 数据表热重载）；设计见 [datamods-plan](ModManager/docs/datamods-plan.md)。
- **小游戏自动化**（`AutoMiniGame`）：挖矿 / 采药 / 打猎 / 钓鱼 / 宝箱 / 打铁炼丹 / 厨艺 / 花卉 / 拼图**九类**自动游玩，另含针灸提示（纯视觉、不代点击）与挖矿/打猎**整局加速**（原版 / 20 / 10 / 5 秒，局内 timeScale，默认关闭）。
- **答案高亮**（`AnswerHighlight`）：文考与对话（含仙音乐曲问答）正确答案绿色高亮，悬停重着色对抗。
- **体力调节**（`PhysicalTune`）：养成模式体力消耗按大类统一调整（打杂/基本功/闲逛/生产/技艺/内功/武艺/驿站，固定 0..10），F9 每类独立调整+重置按钮，即时生效，停用自动还原；商店保持 0 消耗不参与。
- **移速调节**（`MapSpeed`）：大地图/城镇等全部步行场景的主角移速，**倍率**（0.5x~3.0x 六档）或**上下限**（步行 1~15 / 冲刺 5~30，步进 1）二选一互斥；保留轻功缩放（轻功 120 达冲刺上限，支持转世神童天赋），默认=原版，即时生效，停用还原；养成/战斗/小游戏不受影响。
- **快速存档/读档**（`QuickSave`）：F5 一键存档、F8 一键读档（键位/槽位 F9 可改，即时生效），无头直调游戏存读档代码写入专用快速槽（默认第 20 槽），战斗/电影/对话/小游戏/加载中安全禁用，落盘校验+屏幕提示。
- **闲逛事件自选**（`WanderPicker`）：沿用养成模式原版「闲逛」9 处地点按钮路径，点击任意可触发地点后弹出固定高度水墨圆角自选浮窗（多分辨率安全区等比适配，切地点零跳动），展示 1~4 个关键人物 Q 版头像（一大为主、至多三小为辅）、5 色分级的结局/路线多标签（全量 208 条事件标注）与**剩余回合及中文截止回合提示**（5 级紧迫配色 + 顶栏历法回合，默认开启可关），支持顶部快捷切地点、ESC/右键零消耗返回、F9 热重载配置与停用即时还原原版。
- **送礼好感显示**（`GiftAffinity`）：在养成/大地图驿站挑选礼物时，直接在有好感度变化的礼物竹简下方标注精确好感增减数值（极喜鎏金 `≥+50` / 喜爱青玉 `+1~+49` / 厌恶朱红 `<0`，无变化不标注），严格复刻首匹配规则与性别系天赋缩放（风流倜傥/臭味相投/前世情缘/人见人爱/双手情人），悬停展示天赋明细与当前好感，主界面已选礼物同步刷新，自动隔离战斗选道具与寄信模式，停用零残留。
- **快速战斗**（`QuickBattle`）：在战斗场景通过可修改快捷键（默认 `F6` 直接战胜、`F7` 直接战败，F9 管理器可随时切换或禁用）触发水墨圆角二次确认窗口（区分青玉战胜 / 朱红战败配色并显示回合与双方存活人数，支持 `Enter` 确认与 `ESC`/右键取消），严格沿用原版 `GameControlTB.BattleEnded` 结算链路，完整触发战后剧情、奖励与原场景返回，动作进行中自动安全顺延，非战斗/布阵/对话/F9 界面自动屏蔽。
- **武林通鉴**（`WuxiaCodex`）：默认停用（防剧透）、启用后按 **`F1`** 呼出的满屏原生水墨活百科（F9 提供全中文配置项），以徐子易原典体例与统一五字篇章为第一优先：**一·武林通鉴**（**武林高手榜**原版互通单表/前十与主角全宽、**神兵利器谱**三列展柜配原生道具图标并标主角可用、**武学绝艺录**全 212 招式+136 内功效果含 NPC 专属、**百工技艺典**373 门技艺书含实时解锁态、**天下门派志**配官方门派徽章、**江湖人物志**统一写实立绘并支持点击展开含实时/战斗面板的**人物详情**）、**二·攻略情报**（大场景与终局五线、**416 种战斗状态 Buff/Debuff 速查**、必看专题、天赋、商店、送礼偏好，与武林通鉴严格去重）、**三·关键进度 8 大面板**与**四·收集一览**，支持全模块统一中文/简拼搜索与双向互跳。
- **江湖舆图**（`WuxiaMap`）：默认启用，提供**常驻水墨圆角迷你小地图**（默认左上角、自动避让原版时辰表与 PerfBoost 角标、独立缩放、左键点击展开完整地图）与 **`M` 键满屏本场景完整地图**（覆盖大地图与全部 3D 城镇/门派探索场景）；基于一次性正交航拍 + `NavMesh` 可行走路网融合生成 1:1 零偏移底图，完整标注**关键任务人物、地点名称、商店位置、小游戏触发点（含背包工具检测）、宝箱位置（含开/未开与可选剧透）及快捷路径/出入口**，支持指针缩放、拖拽平移、图例筛选、指南针导航与原生 `NavMeshAgent` 点击自动寻路，停用零残留。
- **公共取证工具链**：REPL（反射 / IL 反汇编 / 场景 / UI 树 / 纹理导出）、日志分析、异常环缓冲、健康自检、安装校验。
- **UI 风格分析文档**：三档立绘 / 材质隐喻 / 调色板 / 资源覆盖机制，全部结论带引用证据，服务后续 UI 调整类 Mod。

## Mod 一览（按默认优先级与加载顺序排列）

> **首次集成默认策略**：仅默认启用 **5 个零玩法侵入/探索便利基础设施**（`ModManager` / `WindowScale` / `PerfBoost` / `QuickSave` / `WuxiaMap`）；凡涉及剧透、隐藏数值揭露、跳剧情或玩法/难度改造的 9 个 Mod 均**默认停用**（启动期跳过加载，零启动耗时与零内存占用），玩家随时按 **F9** 勾选即可**即时热载生效**，无需重启游戏。

| 顺序 | 优先级 | 激活时机 | 首次默认 | 目录 | 说明 | 文档 |
|---:|---:|---|---|---|---|---|
| — | — | 公共层 | 必选 | [`Common/`](Common/README.md) | 公共层：入口链源码与构建、Runner/REPL/反射/IL 脚手架、诊断与安装工具、**双轨知识库（AI 机读情报 + 玩家通俗攻略）** | [架构](Common/docs/architecture.md) · [AI 情报库](Common/docs/intel/AGENT_INDEX.md) · [**玩家攻略**](Common/docs/guides/README.md) |
| 1 | 100 | 启动首帧 | **启用（核心）** | [`ModManager/`](ModManager/README.md) | 内嵌 Mod 管理器（F9），核心总控、热启停与即时热载 | [设计](ModManager/docs/design.md) |
| 2 | 90 | 启动首帧 | **启用** | [`WindowScale/`](WindowScale/README.md) | 窗口化鼠标拖拽缩放 + 16:9 居中黑边（全屏零介入） | [README](WindowScale/README.md) |
| 3 | 85 | 启动首帧 | **启用** | [`PerfBoost/`](PerfBoost/README.md) | 5 维跨硬件自适应性能优化 + 三阶段无损读条加速 + F10 角标 | [README](PerfBoost/README.md) |
| 4 | 75 | 主菜单就绪 | **启用** | [`QuickSave/`](QuickSave/README.md) | 快捷键快速存档/读档（F5/F8 可改，专用快速槽，不按键零影响） | [README](QuickSave/README.md) |
| 5 | 70 | 启动首帧 | 停用 | [`QuickStart/`](QuickStart/README.md) | 跳过开场动画 + 快速开局直达杜康村与仇霸战 + 圣堂之力临时覆盖 | [README](QuickStart/README.md) |
| 6 | 60 | 玩法懒激活 | 停用 | [`GiftAffinity/`](GiftAffinity/README.md) | 驿站送礼好感显示（竹简精准数值签牌、天赋换算、悬停明细，停用零残留） | [README](GiftAffinity/README.md) |
| 7 | 55 | 玩法懒激活 | 停用 | [`AnswerHighlight/`](AnswerHighlight/README.md) | 文考与对话问答正确答案高亮 | [README](AnswerHighlight/README.md) |
| 8 | 50 | 玩法懒激活 | 停用 | [`WuxiaCodex/`](WuxiaCodex/README.md) | 武林通鉴（F1 满屏活百科：武林高手榜/神兵利器谱/武学绝艺录/百工技艺典/天下门派志/江湖人物志 + 攻略与状态Buff + 关键进度结局挂画 + 收集一览） | [README](WuxiaCodex/README.md) · [设计](Common/docs/codex-mod-design.md) |
| 9 | 48 | 探索场景激活 | **启用** | [`WuxiaMap/`](WuxiaMap/README.md) | 江湖舆图（左上角水墨小地图 + M 键满屏完整舆图：一次性航拍融合路网、6 大类全量标注、滚轮缩放、图例筛选与原生自动寻路） | [README](WuxiaMap/README.md) |
| 10 | 45 | 玩法懒激活 | 停用 | [`MapSpeed/`](MapSpeed/README.md) | 步行移速调节（倍率 0.5x~3.0x 或上下限 1~15/5~30 二选一，停用还原） | [设计](MapSpeed/docs/design.md) |
| 11 | 40 | 玩法懒激活 | 停用 | [`PhysicalTune/`](PhysicalTune/README.md) | 养成体力消耗按大类调节（0..10，每类调整+重置，停用还原） | [设计](PhysicalTune/docs/design.md) |
| 12 | 35 | 玩法懒激活 | 停用 | [`WanderPicker/`](WanderPicker/README.md) | 养成模式闲逛事件自选（沿用原版入口、Q 版主副头像、结局多标签、剩余回合预警） | [README](WanderPicker/README.md) |
| 13 | 25 | 玩法懒激活 | 停用 | [`AutoMiniGame/`](AutoMiniGame/README.md) | 九类小游戏自动化 + 针灸提示 + 挖矿/打猎加速 | [小游戏机制](Common/docs/intel/minigames.md) |
| 14 | 20 | 玩法懒激活 | 停用 | [`QuickBattle/`](QuickBattle/README.md) | 快速战斗（快捷键直接战胜/战败、胜败双主题二次确认弹窗、原版完整结算） | [README](QuickBattle/README.md) |

## 目录结构

```
Mods/
├─ Common/               # 公共层
│  ├─ src/               #   公共托管源码（Mod/Log/Config/Runner/ReplCore/Util/IlDump/…）
│  ├─ builder/           #   入口链源码（Mod.il / Shim.cs / 测试宿主）
│  ├─ tools/             #   PowerShell 工具 + GameTools + intel/ 情报取证脚本
│  ├─ docs/              #   架构 / 排障 / REPL / UI 验收手册
│  │  ├─ intel/          #     轨道一：AI Agent 机读 JSON（data/）+ 逆向机制规格书
│  │  └─ guides/         #     轨道二：面向真实玩家的通俗攻略库（01~10，标准 Markdown）
│  └─ analysis/          #   UI 风格取证（文本/IL 入库；像素仅本地）
├─ ModManager/           # 管理器 Mod（src / docs / assets）
├─ AutoMiniGame/         # 自动化 Mod（src / docs / legacy 历史探针源码）
├─ AnswerHighlight/      # 高亮 Mod（src / docs）
├─ mods.txt              # Mod 清单：目录|负载|命名空间，行序 = 加载顺序
├─ LICENSE / .gitignore
└─ README.md
```

## 环境要求

- Windows 10/11 + Steam 版《侠客风云传》**v1.0.3.1**（Unity 4.6.9f1）。
- PowerShell 5.1+（运行构建/工具脚本）。
- 构建需 .NET Framework 3.5 的 `csc.exe` 与 `ilasm.exe`（Windows 自带 / SDK）。
- 游戏目录需存在**原始 hook DLL**：安装脚本会将其原样保留为 `ModHook.dll` 并链式加载（哈希校验见[架构文档](Common/docs/architecture.md)）。该二进制属游戏侧文件，**本仓库不携带**。

## 快速开始

```powershell
# 1) 一键构建全部 Mod 负载 + 共用原生入口（首次集成推荐）
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-all.ps1 -Entry

# 如仅重编单个 Mod：
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-payload.ps1 -Mod PerfBoost

# 2) 经 Steam 重启游戏（不要直接杀进程/拉起 exe，Steamworks 上下文会失效）

# 3) 验证
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-entry.ps1 -Verify
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\ModManager\tools\Send-Cmd.ps1 "mgr selftest"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\tools\Test-ModHealth.ps1
```

首次启动仅自动载入 `ModManager`、`WindowScale`、`PerfBoost`、`QuickSave`、`WuxiaMap` 五个无侵入基础/探索 Mod；游戏内按 **F9** 打开管理器即可按需一键启用其余玩法 Mod（即时热载生效，无需重启）。

## 运行时文件与仓库边界

**入库**：源码、构建脚本、工具、文档、整理后的游戏情报文档、UI 风格取证文本/IL（`Common/analysis/ui-style/`）、`mods.txt` 清单、`config.schema.txt` 配置模板、管理器自制小资产（`ModManager/assets/`）。

**不入库**（见 [.gitignore](.gitignore)，本地保留或可再生）：

| 类别 | 例子 | 原因 |
|---|---|---|
| 运行时状态/日志 | `logs/`、`shots/`、`cmd.txt`、`mode.txt`、`manager.txt`、`config.txt` | 运行期再生；`config.txt` 为用户本地配置 |
| 构建产物 | `payload/*.dll`、`Common/build/`、`*.exe` | 构建脚本可再生 |
| 游戏原二进制 | `Common/backup/`、`ModHook.dll` | 游戏侧文件，不重新分发 |
| 游戏衍生内容 | 截图、解包纹理/立绘 PNG、对话/题库数据 dump、`AnswerHighlight` 的 IL/数据表/电影转储、`Common/docs/intel/reverse/` | 版权归原作/逆向产物；仅本地留证 |
| 机器本地产物 | `Common/acl-recovery/` | 与本机 ACL 绑定 |

**入库的是"整理后的机制描述"**（[情报库](Common/docs/intel/README.md) 的文档、[取证工具](Common/tools/intel)），
**原始证据仅本地**：截图/像素证据、IL 反汇编全文、电影节点转储、原版数据表 dump、REPL 回执——全部在 `.gitignore` 内，
用 `Common/tools/intel/` 的脚本可再生（命令见 [情报库 README](Common/docs/intel/README.md#证据与复现)）。
题库扫描可用 `AnswerHighlight` 的 `scanqa` 命令再生。

## 公共工具

| 工具 | 用途 |
|---|---|
| `Common/tools/Send-Cmd.ps1` | 向运行中 Mod 的 REPL 发命令（`cmd.txt` 通道） |
| `Common/tools/Get-ModLog.ps1` | 聚合/过滤各 Mod 日志、原生状态、游戏 output_log |
| `Common/tools/Test-ModHealth.ps1` | 静态检查 + 活体 health/selftest 回归（exit 0/1/2） |
| `Common/tools/Install-ModDll.ps1` | 入口安装/卸载，原始 hook 哈希校验 |
| `Common/tools/Import-DataMod.ps1` | 导入外部官方通道数据 Mod（拷贝进自建库，源包只读） |
| `Common/tools/Set-DataMod.ps1` | 数据 Mod 游戏外启停/移除/查询（恢复通道） |
| `Common/tools/Test-DataMod.ps1` | 数据 Mod 离线回归（夹具 + 真实包往返） |
| `Common/tools/Get-PEInfo.ps1` / `Dump-Assembly.ps1` / `Get-GameModules.ps1` | PE/托管装配/模块勘察 |
| `Common/tools/gametools/` | 窗口焦点/截图辅助（合成点击受前台抢占限制，优先 REPL） |

REPL 公共命令：`help / scene / types / members / ui / fields / dump / get / set / call / search / objects / openui / shot / tree / il / ilfile / ilall / health / errors / selftest / reload / gate / textures / savetex / fonts / atlas / log`，详见 [REPL 文档](Common/docs/repl.md)。

## 开发与验证

- 改公共源码后：`build-payload.ps1` 重编**每个**负载（公共源码按程序集编入，保持 Mod 独立），经 Steam 重启生效。
- 回归三件套：`Test-ModHealth.ps1` → REPL `selftest` → `Get-ModLog.ps1 -ErrorsOnly`。
- 安装/卸载保持可逆：入口安装前校验原始 hook 哈希；卸载恢复原文件。
- 提交/推送仅由维护者明确发起；运行时产物与游戏衍生内容不得入库。
- 语言约定：commit message 与代码/文档内部注释尽量使用**简体中文**（专有名词、命令、标识符保留原文）；存量英文注释随改动逐步迁移。

## 版权与声明

- 本项目为粉丝自制学习/研究项目，**与河洛工作室及游戏发行方无关联**，未获官方背书。
- 《侠客风云传》游戏本体、美术、纹理、立绘、截图、对话与题库文本的版权归原权利人所有；**本仓库不包含上述任何内容**，亦不携带游戏侧二进制（`ModHook.dll` 等）。
- 仓库内逆向笔记（IL/字段 dump）仅用于互操作与学习研究，请勿用于侵权用途。
- 自研代码与文档以 [MIT](LICENSE) 许可发布；该许可**不覆盖**任何游戏内容。

## 许可证

[MIT](LICENSE) © 2026 WuXiaMods contributors
