# ModManager 设计文档（内嵌游戏设置界面的 Mod 管理器）

> 目标：在游戏内（系统设置菜单）提供 Mod 管理界面，管理 **启停、加载顺序、优先级、
> 各 Mod 动态配置**，并提供日志/状态/自检等附加能力。工作区全部在 `Mods\` 下。
> 本文档是设计与契约说明；运行期事实取证见 `..\analysis\`。

## 1. 能力清单

| 能力 | 机制 | 生效时机 |
|---|---|---|
| 启用/停用 Mod | `Mods\manager.txt` 状态 + `Shim.dll` 启动跳过（停用项不载入，状态码 `9`） + 公共 Runner/Driver 门控（0.5s 轮询） | **即时**（启动停用=零内存零耗时，F9 勾选当场 `LiveLoad`；运行中停用=休眠并还原原版，下次重启不再载入） |
| 启用/停用**数据 Mod** | 优先级合并视图重建（`DataMod`，硬链接）+ 存活 `*DataManager.ReLoadFile()` 热重载 | **即时**（表格热切换实证；战斗/剧情一致性建议重启） |
| 导入/移除 Mod（含数据/代码/混合） | F9「导入 Mod」→系统文件夹/压缩包选择器（独立 STA 进程）→`ModPackage` / `DataMod`（目录或 `.wuxiamod`/`.rar`/`.zip`/`.7z`；zip 内置零依赖解析，rar/7z 通用工具链；数据载荷拷贝进 `Mods\Library\<id>`）/ `Uninstall` | 即时；覆盖升级保配置，失败保留对话框并反馈原因 |
| 数据 Mod 优先级 | 复用 manager.txt 整数优先级=重合裁决权（高者胜）；±/`mgr priority` 改后即时重建+热重载 | 即时 |
| 启动加载（未加载的 Mod） | 管理器在 Mono 域内 `Assembly.LoadFrom` + 反射调 `<ns>.Bootstrap.Run()` | 即时 |
| 加载顺序 | 重写 `Mods\mods.txt` 行序（保留注释），Shim 按行序加载 | 下次重启 |
| 优先级 | `manager.txt` 每 Mod 一个整数；"按优先级排序"= 稳定降序重排清单 | 排序即时写入，加载下次重启 |
| 动态配置 | `config.schema.txt` 声明键类型/范围/选项 → 界面编辑 → 写 `config.txt`（保留注释）→ 反射调目标 `ModEntry.Hooks.Configure()` 热重载 | 即时 |
| 附加 | 状态总览、日志尾查看、错误计数、REPL 全量命令、自检、热键开关面板 | — |

**自我保护（核心锁定）**：管理器自身为整个套件核心，前后端同步禁止停用、禁止移出清单、禁止修改优先级、禁止移动加载顺序；其余 Mod 上移/置顶或执行「按优先级排序」时始终将 `ModManager` 锁定在第 1 位。UI 层对应隐藏 `−`/`+`/`▲`/`▼`/移出按钮并使用不可点金色锁定勾选（直接手改文件不受限）。

## 2. 文件契约（全部纯文本，沿用现有管道风格）

### 2.1 `Mods\manager.txt`（新增，管理器唯一状态源）
```
# folder|enabled(0/1)|priority(int)
AutoMiniGame|1|0
AnswerHighlight|1|0
ModManager|1|100
```
缺省（`manager.txt` 无条目）先读 `Mods\<folder>\modinfo.txt` 中的 `default_enabled` / `default_priority`，仍缺失则回落为启用、`0`（核心 `ModManager` 恒为启用/`100`，`HotkeyManager` 恒为启用/`95`）。公共层 `ManagerState` 读写，写入保留注释行。

### 2.2 `Mods\<Mod>\config.schema.txt`（新增，可选；无则按键=值原始编辑）
```
# key|type|label|default|extra
enabled|bool|总开关|1|
hunt_point_cap|int|打猎分数上限|4000|0,100000,100
mode|enum|模式|a|a,b,c
color|color|高亮颜色|00FF00|
```
type ∈ `bool/int/float/string/enum/color`；extra：数值 `min,max[,step]`，enum 逗号选项。
公共层 `ConfigSchema` 解析 + `Normalize` 校验（越界钳制、enum 必须命中、color 6 位 hex）。

### 2.3 `Mods\<Mod>\modinfo.txt`（新增，可选，key=value）
- 展示元数据：`name / version / author / description`
- 仓库默认策略（入库，用户 `manager.txt` 可覆盖）：`default_enabled`（`0`/`1`，首次集成默认启停）、`default_priority`（整数，默认优先级 20\~100）、`load_phase`（`boot`/`title`/`scene`）

### 2.3b 数据 Mod 契约（`datamods-plan.md` §3.2）
- `Mods\Library\<id>\datamod.txt`：标记+元数据（source/modversion/gameversion/name/author/description/imported/bytes），**集中存放**于库目录；v1 遗留 `Mods\<id>\datamod.txt` 自动迁移。
- 重复导入守卫：同 id / 同源 → FAIL 并指引"直接启用或先移除"，对话框保留。
- `Mods\datamerge.txt`：全局合并账本 `V|<游戏版本>` + `F|<dest>|<src>|<id>` / `D|<dir>`；撤除只按账本。
- `Mods\Library\<id>\`：导入拷贝（gitignore，含游戏衍生资产，不入库）。
- 启停+优先级复用 `manager.txt`；数据 Mod 无 Runner/负载/顺序概念（UI 隐藏▲▼，保留优先级）。
- 多 Mod 重合按优先级降序逐文件裁决（导入自动优先级=-MB，数据量小者优先）；硬链接落盘，失败回退拷贝。

### 2.4 `Mods\mods.txt`（现有，行序=加载顺序）
管理器重写时保留头部注释块与尾部注释；条目按新顺序输出；条目间穿插的注释行归并到尾部注释块（`ModManifest.WriteOrder`）。

## 3. 公共层改动（编译进每个负载，`Mods\Common\src`）

| 文件 | 改动 |
|---|---|
| `ManagerState.cs`（新） | manager.txt 读写（`Load/Get/Set/IsEnabled`） |
| `ModManifest.cs`（新） | mods.txt 解析/保注释重写/增删条目（不依赖 UnityEngine） |
| `ConfigSchema.cs`（新） | schema 解析 + 值校验 |
| `ConfigFile.cs` | `Update(path, updates)`：原位改值、保留注释、补缺键 |
| `ModEntry.cs` | `public static ModHooks Hooks`（供跨程序集热重载）；启动时读门控：停用则 Runner 休眠、跳过 AfterAttach |
| `Runner.cs` | 每 0.5s 读门控；停用跳过 TickHook（命令通道保持活着）；状态翻转写 mod.log |
| `ReplCore.cs` | 新命令 `reload`（重跑 Configure）、`gate`（门控状态） |

**跨程序集协作原理**：每个负载自带一份公共类副本（静态不共享），管理器用反射按
程序集定位目标的 `WuxiaMod.ModEntry.Hooks.Configure` 委托并 `DynamicInvoke` —— 无需
目标配合改代码；门控则通过共享文件 `manager.txt` 天然跨程序集。

## 4. 管理器负载（`Mods\ModManager\src\Payload`）

| 文件 | 职责 |
|---|---|
| `Bootstrap.cs` | 薄壳 → ModEntry.Run |
| `ManagerConfig.cs` | 自身配置（hotkey=F9、日志行数、详细日志） |
| `ModRegistry.cs` | 扫描清单+目录 → ModRecord（加载/启用/优先级/元数据/状态） |
| `ModOps.cs` | 全部操作：启停/即时加载/热重载/改配置/排序/优先级/日志尾 |
| `ManagerUI.cs` | 面板布局与交互、系统菜单第 4 块木牌注入（系统设定之下）、热键、输入框提交 |
| `Commands.cs` | REPL `mgr …` 命令表 + `mgr selftest` |
| `FolderPicker.cs` | 独立 `powershell -STA` 系统文件夹/压缩包选择器 |
| `VanillaBugFix.cs` | 原版已知缺陷启动/运行期保护修复（`mgr vanillafix`） |
| `StartupBannerUI.cs` / `StartupReport.cs` | 主菜单五维启动健康提示弹窗（新增不兼容预警与新版可升级提示，见 §4.4） |
| `BugReportCore.cs` / `FeedbackHelper.cs` / `FeedbackCollector.cs` / `FeedbackUI.cs` | 开源 Bug 反馈入口与玩家授权脱敏诊断打包（见 §4.5） |
| `UpdateCore.cs` / `UpdateHelper.cs` / `UpdateUI.cs` | GitHub Release 异步检查、SHA-256 原子升级与非 GitHub 三方兼容预检模态窗（见 §4.6） |

### 4.1 界面（NGUI，1920×1080 设计空间，反射构建；v2 全屏重设计）
> 通用反射工厂与构件已沉淀到 Common（`Common\src\Ngui.cs`、`Common\src\UiKit.cs`），
> 用户验收清单与踩坑手册见 `Common\docs\ui-build-playbook.md`；本节只记管理器特有布局。
- **入口木牌**：插入到**系统设定之下**（第 4 位）——游戏第 4-6 块木牌的补间 `to`
  下移一个槽位；本牌取空出的槽位，复制锚点木牌的 sprite **pivot/尺寸/锚点**与
  SelectLbl 偏移（游戏靠 pivot 错落排布），并加同款 `TweenPosition`
  （Linear/Once/delay 0.2/duration 0.6/ignoreTimeScale，from y=257），
  在 Group 激活边沿 ResetToBeginning+PlayForward —— 与原菜单**同步滑入**。
  标签完整复制原样式：ChnieseFont 43 号 + Shadow(2,3) + 白→(0.82,0.796,0.678) 渐变
  + ShrinkContent。点击经 `UISystem.FormClose()`（游戏自己的关闭路径）**关掉原菜单**
  再开面板。
  **悬停选中圈**：游戏 `BtnSystemBaseOnHover` 按每个 SelectLogo 自身的
  `SelectBtn.m_iIndex` 匹配固定槽位（并给悬停木牌 +5x 微移）；木牌下移后须把
  index≥3 的标记同步下移 72（`Control.GameObject` 是属性不是字段），并为插入档板
  克隆 index3 的标记（继承其 pivot/锚点）接 onHover，含同款 ±5x 微移。
  **clone 复位**：UICamera 在 Group 失活时不补发 hover-leave，故 Open() 与 Group 激活边沿
  都强制隐藏 clone（镜像 SystemOpen 对自有 SelectLogo 的逐个 SetActive(false)），否则红圈常显。
  REPL `mgr hover entry|game<N> 0|1` 可无鼠标验证。
- **主面板全屏**（1920×1080，v6 水墨圆润布局；详见 `Common\docs\ui-build-playbook.md` §2/§3 P18\~P24）：
  - **背景与分区**：原设置纹理 uvRect 裁剪重组 + 中缝 2px 淡青竖分隔线；标题栏底线位于文字与工具钮正下方（`y=398`），绝不穿字压钮。
  - **左列（Mod 列表）**：顶栏含动态启停计数 + 圆角 `[导入数据]` / `[按优先级排]`；下方表头条（名称/启用/状态/顺序/优先级）；圆角整行底衬（选中青金微光 + 左侧金色胶囊竖条，悬停提亮，整行可点）；代码 Mod 与数据 Mod 间插柔和分组线；独立胶囊徽章（`[核心]`/`[数据]`）不挤压长名；96×96 超采样平滑朱砂红勾复选框（核心 `ModManager` 为不可点金色锁定态，`首位固定`/`固定`）；内置圆头胶囊滚动条。
  - **右列（双 Tab + 概览卡片 + 内容区）**：顶栏 `[动态配置 / 运行日志]` 双 Tab（数据 Mod 自动切为「数据详情」并隐藏日志 Tab，日志态右上固定 `[刷新 / 回顶部 / 到底部]`）；下方圆角半透明深墨概览卡片（Mod 名+版本左对齐、作者右对齐、`TopLeft` 限 3 行简介防撞、宽优先级槽与按类型智能显隐的操作钮）；
  - **动态配置与日志**：子选项 `└` 自动树状缩进配青色竖引导线；全 5 类控件（`bool`/`int·float`/`enum`/`color`/`string`）统一左/右基线对齐；数值行采用水墨圆润胶囊滑条（`UiKit.InkSlider`：深墨圆角槽 + 青玉流光胶囊进度 + 96×96 超采样鎏金青玉圆形滑钮，支持点击/拖拽与悬停高亮）；枚举项 `[ ◀ 值 ▶ ]` 双向切；颜色项附圆角实时色块预览；圆形脏值金点 + 高/低对比重置钮；一切改值原地刷新零回顶；日志区按 ≤18 行/2200 字分块渲染避开 Unity 65k 顶点上限并默认滚至最新；数据 Mod 详情页动态行高不撞行。
  - **精简底栏**：左区圆形状态色灯 + 单行 `ShrinkContent` 反馈栏，右中快捷提示，最右原生 `UISettingAtlas` 悬停发光「確定」按钮（`UI_install_04/05`）。
  - **导入弹窗**：大圆角面板（1400×440），标题留足顶边距与分隔线，无空格段首防 NGUI 折行，主绿次青双按钮。
- 排序机制：游戏所有界面共用 UI Root 单一 UIPanel（widget depth 排序）；
  管理器根级 widget 挂在**自己的 UIPanel**（depth=DepthBase）下，滚动子面板
  DepthBase+2/+3，行 widget DepthBase+4/5（保证射线拾取行优先于全屏背景碰撞体）。
  关闭=直接 Destroy 根（NGUI 原生 OnDisable/OnDestroy 清理 widget 与 draw call；
  手动 kill/strip 反而干扰游戏电影/淡入状态，已移除）。

### 4.2 分辨率适应（v4）
- UIRoot 为 **Constrained**（manual 1920×1080、minH 1080、maxH 1536、fitWidth+fitHeight）：
  16:9 任意分辨率可见设计空间恒为 1920×1080；非 16:9 会露出更多设计单位
  （1280×1024→1920×1536；1920×1200→1920×1200；1024×768→1920×1440；2560×1080→2560×1080）。
- 构建时用 UI 相机 pixels-per-world 实测可见设计空间 Wd×Hd，布局全参数化：
  横向 F=Wd/1920、列宽 K=ClipW/920、纵向 Hv=Hd/1080（Y(v)=v*Hv）；
  背景/标题带/横线铺满 Wd×Hd，底栏按 Wd 比例展开，滚动区高度随 Hv 伸缩。
- 分辨率变化（Screen.width/height 与构建时不同）→ Destroy 根并**原地重建**（保持打开状态）。
  实测：1280×720、1600×900、1920×1080、1280×1024、1920×1200、2560×1080、1024×768 面板均满屏、
  列对齐、无重叠（analysis/f7-panel-*.png、f8-panel-*.png；本地-only 截图，不入库）。
- **游戏侧已知现象**（非本 Mod 布局问题）：① 切换分辨率时游戏可能重播片头电影
  （UIMovie 覆盖层，含黑边），覆盖一切界面直到播放结束/按键跳过；② 超宽屏关闭面板后
  游戏淡入覆盖层可能残留一帧快照碎片。二者只影响游戏自身覆盖层，管理器打开时渲染正常。
- REPL：`mgr res <w> <h>` 切换分辨率、`mgr uiinfo` 查看实测设计空间、`mgr dcdump` 查看 draw call。

### 4.3 世界暂停与输入门控（v5，大地图）
- 机制（IL 实证）：`TOD_Time.Update`（世界时钟）与 `NpcCollider.ClickToMove`（地图点击）
  均在 `GameGlobal.m_bCFormOpen==true` 时早退；原生表单打开置 true 并向
  `PlayerStatus.m_strcFormName` 注册名字（ESC dispatch 用），关闭置 false 并除名。
- 管理器遵守同一契约：Open 置 true+注册 `cFormModManager`；Close 除名+按列表余量置 flag；
  打开期间每帧 self-heal；ESC 延迟一帧自关（避免与 PlayerStatus.Update 同帧竞态开菜单）。
- 实测：大地图 open 期间 hour 冻结、close 后恢复；`mgr world` 探针输出 flag/表单列表/时钟。
- 详见 `Common\docs\ui-build-playbook.md` P17。
- 左列：Mod 列表（加载顺序），每行=名称 + 状态 + 开/关 + ▲▼ + 优先级（无木牌底贴图）；
  点击行选中；底部"按优先级排序"。
- 右列：选中 Mod 元数据 + 配置编辑（bool 开关 / int·float ±步进+蓝色比例条 /
  enum 循环 / string·color 输入框，UIInput 失焦即提交）；SoftClip 滚动区自动扩容、无分页；
  "重载配置/查看日志/启动加载"按钮；日志视图显示目标 mod.log 尾部。
- 底部：操作反馈行 + "顺序变更下次重启生效"提示。

### 4.4 首次进入主菜单启动提示弹窗（`StartupBannerUI` + `StartupReport`）
- **触发时机**：游戏启动后严格等待开场忠告/Logo/片头（`UIMovie`）结束且主菜单（`GameGlobal.m_bUIStart == true` + `UIStart` 激活）稳定呈现 `0.4s` 后，每局仅触发一次（回主选单不重复弹出）。
- **定位与交互**：非阻塞水墨圆角卡片悬浮于屏幕右上角（不置 `m_bCFormOpen`，不阻挡点击主菜单，自动避让 `PerfBoost` F10 悬浮角标，多分辨率/窗口缩放热重建）；鼠标悬停自动暂停倒计时，支持右上角 `×` / 底部「知道了」手动关闭、按热键/离开主菜单自动销毁。
- **7 档倒计时与异常策略**（配置键 `startup_tip`，默认 `5秒`）：
  - `完全静默`：正常与异常均不弹出；
  - `不显示（仅报错5秒）`：正常不弹出；存在加载异常时兜底弹出并按 5 秒倒计时隐藏；
  - `3秒` / `5秒` / `10秒` / `30秒`：正常按档倒计时隐藏；存在加载异常时自动改为常驻直至手动关闭或按热键；
  - `常驻`：正常与异常均常驻直至手动关闭、打开管理器或离开主菜单。
- **四维启动健康上报**：汇总原生入口链（`Common\logs\native.txt`）、代码 Mod 载入态（区分正常运行与停用跳过状态码 `9`）、跨程序集本次启动托管异常（`WuxiaMod.Errors.Total`/`LastSummary`，无旧日志误报）及外部数据 Mod 联接态；异常态切换朱红警示皮肤，列出故障项、对应报错日志保存路径，并提供「打开管理器排查」按钮一键直达首个异常 Mod 的运行日志页。
- **REPL 调试**：`mgr banner [status|show|testfail|hide|click <node>]`。

### 4.5 问题反馈与玩家授权诊断打包（`FeedbackUI` + `BugReportCore`）
- **入口**：主面板右上角「问题反馈」与启动异常弹窗「反馈问题」直达，支持针对三方 Mod 展示原作者与主页。
- **可滚动下拉选择**：问题分类、关联 Mod 与存档选择均使用独立可滚动下拉弹窗，避免条目较多时来回翻切；存档条目展示游戏内元信息与**真实文件保存时间**。
- **隐私脱敏与安全存档快照**：仅在玩家明确勾选授权后采集配置、运行日志、经 `ModBus` 汇总的非核心诊断、1 帧隐屏抓图（隐藏浮层）与可选存档；可选「实时快捷存档」仅写入临时内存/诊断包，**绝不修改或覆盖任何玩家真实存档槽**。
- **纯托管打包与提交流程**：通过 `Common\src\ZipCreate.cs`（规避 Unity 4.6 Mono 缺失 `DeflateStream` 原生符号）输出至 `<游戏根>\BugReports\WuXiaMods-BugReport-*.zip`，自动复制 GitHub Issue 正文模板至剪贴板，提供「① 打开 GitHub 提交」与「② 打开压缩包目录」按钮。
- **REPL 调试**：`mgr feedback open|close|status|saves|preview|pack`。

### 4.6 GitHub Release 更新器与非 GitHub 兼容引擎（`UpdateCore` + `UpdateHelper` + `UpdateUI`）
- **异步 TLS 1.2 子进程**：Unity 4.6.9f1 Mono 缺少 TLS 1.2 与现代根证书库，因此检测（10s 超时）与下载解压（SHA-256 校验、系统代理、`https://` 镜像自动回退直连、API 403/429 自动回退 `/releases/latest` 重定向解析）均在隐藏 `powershell.exe` 子进程执行，主游戏线程零阻塞。
- **静默检查频次**：支持 `update_check` 配置为 `每日一次`（默认：成功 24 小时冷却、失败 1 小时退避）、`每次启动` 或 `关闭(仅手动)`。
- **安全增量落盘**：仅更新随官方 Release 发布的 `builtin` 与 `community` Mod、`Mod.dll`/`Shim.dll` 与离线攻略手册，自动备份 `mods.txt`/`framework.txt`/`release-manifest.json`，绝不覆盖 `config.txt`、`hotkeys.txt` 及 `source_origin=third_party` 目录；正在运行的 DLL 使用 `.old` 换名或 `.next` 暂存，由下次启动时 `Shim.cs` 自动清理与晋升。
- **7 维兼容预检与门控**：基于 `Common\src\CompatChecker.cs` 对非 GitHub 托管三方 Mod 检查 API/依赖/冲突/游戏版本/来源/数据叠加/运行态与 SDK 元数据；列表徽章新增 `[社区]`，详情页顶部嵌入兼容诊断卡片，严重 `不兼容` 项勾选启用前弹出 `ConfirmCompatModal` 二次确认。
- **REPL 调试**：`mgr update open|close|check|cancel|apply|mock|status`、`mgr compat [all|<id>]`。

### 4.7 关键运行期事实（本轮 REPL 取证，`analysis\probe-*`）
- 设置链：齿轮 → `UISystem.SystemOpen` → 竹卷 6 木牌（继续游戏/人物状态/系统设定/
  加载进度/储存进度/回主选单）；"系统设定"=`GameSetting` 画面子面板。
- 按钮接线：`Control.add_OnClick(VoidDelegate)`（Control 是包装类，内含
  UIEventListener）；点击分发读 `SelectBtn.m_iIndex` → 自建按钮绕开它。
- `UIEventListener.Get(go).onClick`（VoidDelegate=void(GameObject)）可用；
  `UIInput`（label/validation/onSubmit/selected）可用 → 文本/颜色直接输入（数值行仅 ±步进+比例条）。
- 字体：UIFont `ChnieseFont`（动态 TTF wuxiaText/wuxiaName）；图集 23 个。
- UISystem 字段/IL、SystemBase/UISettingAtlas sprite、UIPanel/UILabel/UISprite/
  UIFont/UIInput 成员均已转储。

## 5. 验证

- 游戏外：`Common\build\TestPayloads.exe`（入口契约）+ `TestManifest.exe`（清单解析）+ `TestManager.exe`（73 项离线契约，含 `SemVer` / `CompatChecker` / `UpdateCore`）。
- 游戏内（重启后）：`mgr selftest`、`mgr list`、启停实测（高亮消失/恢复）、
  改色热重载、排序写盘核对、设置木牌与面板截图。
- 纪律：构建/安装后经 Steam 重启游戏；脚本不启动/强杀游戏。