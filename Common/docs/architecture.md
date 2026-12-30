# 架构与实现说明（公共层）

> 本文档属于 `Mods\Common`，描述**所有 Mod 共用**的注入链、托管脚手架与运行期事实。
> 各 Mod 自己的玩法逻辑见其目录内的文档（如 `Common\docs\intel\minigames.md`、
> `Common\docs\intel\qanda.md`）。

## 1. 这个游戏为什么难改

静态分析一开始就撞墙：

| 现象 | 结论 |
|---|---|
| `wuxia_Data\Managed\Assembly-CSharp.dll` 没有 `MZ` 头，前 16 字节与其它三个游戏程序集一致 | 游戏自己的 4 个程序集全部被加密 |
| `Config\*.pk`、`Scenes\*.s` 前 16 字节彼此一致（另一套常量） | 资源/场景被同一套封装加密 |
| 用游戏自带 `mono.dll` 调 `mono_image_open` 打开 `Assembly-CSharp.dll` 返回 `status=3` | 解密不在 Mono 里，而在原生层 |
| `wuxia.exe` 内含完整 AES S-box；文件大小 %16 == 8 | 流模式封装，密钥运行时派生 |
| 扫描 1297 万个 16 字节窗口作候选密钥，0 命中 | 无法静态恢复密钥，放弃静态解密 |

所以高质量路线是：**在进程内运行自己的代码**，用反射读取已被游戏解密到内存的程序集。
解密由游戏自带的原生 `Mod.dll`（AssetBundleHook）在运行时完成——这正是必须保留它的原因。

## 2. 官方模组通道（借鉴 jylzz v3.0 确认）

游戏自带两条官方模组通道：

**A. 代码槽 `Mod.dll`**：游戏启动时 `LoadLibrary("Mod.dll")` 并调用唯一导出 `_HelloWorld@0`（`callCount=1`）。
它同时是资源包解密 Hook 的载体——换成不做 Hook 的 DLL，`包檔讀取失敗` 会从 1 次暴涨到 50 次、标题全黑。
因此代码模组必须**链式保留原版 Hook**。

**B. 数据覆盖 `Mods\<版本>\Config\TextFiles\*.txt`**：`Game.ExtractTextFile(name)` 的查找顺序（已反汇编确认）：
1. 散档优先：`{程序目录}Mods/{GameGlobal.m_strVersion}/Config/TextFiles/{name}.txt`，**UTF-16LE** 读入、按行切分，命中打 `Mod active`；
2. 否则从 `Game.g_TextFiles` 取资产 `"textfiles/"+name`。

`AbilityBookDataManager.LoadFile` 等按 **Tab 分隔**解析，`#` 开头为注释。jylzz 正是纯用这条通道做数据 Mod
（`Mods\1.0.3.0\Config\TextFiles\` + `Image\`），**只增不毁、版本对应**。代码类 Mod 走 A 通道；
私有文件放 `Mods\<Mod名>\`（游戏只扫 `Mods\<版本>\`，互不干扰）。

**B 通道的导入/启停能力（DataMod，2026-12-07 交付，v2 多 Mod 优先级合并）**：外部数据 Mod 包经
F9「导入 Mod」（统一支持代码/数据/混合包；系统文件/压缩包选择器为独立 STA 进程）或 `Common\tools\Import-DataMod.ps1` /
`mgr datamod import` 导入 `Mods\Library\<id>\`（源包只读拷贝，自动优先级=-MB）。
启用集合按 manager.txt 优先级降序逐文件裁决（重合时数据量小者胜），胜出文件以同卷硬链接
落入 `Mods\<游戏版本>\` 与 `Image\<子目录>\` 真实目录树；全局账本 `Mods\datamerge.txt`
记录创建路径，撤除只按账本（账本外内容拒绝触碰）。启停/改优先级即时重建并调用存活
`*DataManager.ReLoadFile()` 热重载表格（实证双向即时）；战斗/剧情一致性建议重启。
散图通道见 `intel\ui-style.md` §6.2（每次 Load 重查 File.Exists）。设计与实证：
`ModManager\docs\datamods-plan.md`；离线工具 `tools\{Import-DataMod,Set-DataMod,Test-DataMod}.ps1`。

## 3. 注入链（编译器产出，无手写机器码；一份入口服务所有 Mod）

```
游戏 ─LoadLibrary("Mod.dll")─► Mod.dll  (ilasm 产 PE，仅原生导出壳)
                                  └─ _HelloWorld@0 转发到 [Shim]Shim.Entry.Run()
                                       │  Shim.dll (csc 编译的 C#，.NET CLR 与 Unity Mono 共存)
                                       ├─ LoadLibrary("ModHook.dll")   原版 Hook（字节级原版），装资源解密钩子
                                       ├─ 调用原版 _HelloWorld@0
                                       ├─ FlushPendingDeletes()        清理卸载时被 Mono 锁定的三方目录 & 应用 .next 升级
                                       ├─ mono 嵌入 API(cdecl) 绑定游戏 Mono 域
                                       └─ 读 Mods\mods.txt 清单，逐个载入每个 Mod 的负载：
                                            Mods\<Mod>\payload\<dll> → <命名空间>.Bootstrap.Run()
                                            （每个 Mod 独立守卫：缺失跳过、出错不影响其它 Mod）
```

**清单 `Mods\mods.txt`**（入口分支的唯一事实来源）：

```
# 一行一个 Mod： <目录名>|<相对 Mods\ 的负载路径>|<Bootstrap 命名空间>
ModManager|ModManager\payload\ModManager.dll|ModManager
HotkeyManager|HotkeyManager\payload\HotkeyManager.dll|HotkeyManager
AutoMiniGame|AutoMiniGame\payload\Payload.dll|Payload
AnswerHighlight|AnswerHighlight\payload\AnswerHighlight.dll|AnswerHighlight
```

- 顺序 = 加载顺序（默认与各 Mod `modinfo.txt` 中的 `default_priority` 降序对齐）；注释 `#` 开头；缺 DLL 的条目自动跳过（在链日志记 `SKIP`）。
- **三段式加载时机**：`Shim.dll` 启动时按 `manager.txt`（用户覆盖）→ `modinfo.txt`（`default_enabled`）→ 默认 `1` 裁决（`ModManager` 与 `HotkeyManager` 两个核心模块恒启用）；已停用 Mod 直接跳过 DLL 载入（`logs\native.txt` 记状态码 `9`，零启动耗时与零 32 位 VAS 占用），玩家在 F9 勾选时再由 `ModOps.LiveLoad()` 当场热载生效；已启用 Mod 业务层按 `boot`/`title`/`scene` 懒初始化。
- 没有清单文件时，Shim 回退为扫描 `Mods\*\payload\*.dll`（命名空间 = DLL 文件名）。
- `builder\TestManifest.cs`（`build\TestManifest.exe`）可在游戏外单测清单解析与启动启停裁决。

**为什么用 ilasm + csc 而不是手写 PE**（环境无 C/C++ 编译器，只有 csc/ilasm）：

- `ilasm` 的 `.export [1] as _HelloWorld@0` 让托管程序集带原生导出（VTable fixup），
  PE 的重定位/对齐/导出表全部由工具链生成，**杜绝手算偏移/对齐/调用约定错误**。
- 引导逻辑写在 `Shim.cs`（C#），由 csc 编译校验；mono P/Invoke 用 `CallingConvention.Cdecl`
  （反汇编 `mono_domain_get` 以 `ret` 结尾确认是 cdecl）。
- `Mod.il` 只是转发壳，引用 `Shim.dll`；CLR 从游戏根目录（appbase）纯探测即可解析，无需预加载。
- 实际工作在**导出函数**里做，`DllMain` 由 mscoree 安全初始化 CLR——**不在加载器锁内 LoadLibrary**，避免死锁。

早期手写 PE 方案（`AutoMiniGame\legacy\BuildProxyDll.cs`）踩过的坑（基址冲突、DllMain 死锁、16 字节对齐、RVA/VA 混淆）
已全部由工具链消除。详见 `docs/troubleshooting.md` 与 `AutoMiniGame\legacy\README.md`。

**路径稳健性**：`Shim.cs` 用 `AppDomain.CurrentDomain.BaseDirectory`（=游戏根）拼绝对路径，
不烘焙绝对路径；`ModHook.dll` 与各负载随目录移动无需重编译原生层。

## 4. 托管侧（公共脚手架 + Mod 挂钩）

公共源码在 `Mods\Common\src\`，由 `build-payload.ps1` **编译进每个 Mod 的负载**
（每个程序集自带一份副本，静态状态互不共享——Mod 之间因此完全独立：独立配置、独立日志、独立开关）：

| 文件 | 职责 |
|---|---|
| `Mod.cs` | Mod 上下文（根目录发现）、`Log`（mod.log/repl.txt） |
| `ConfigFile.cs` | 从 Mod.cs 拆出的纯文件逻辑：key=value 解析、`Read/Update/Bool/Int/IsOn`（详见 §7） |
| `ModEntry.cs` | **公共入口分支**：`mode.txt` 选择 `log`（只证桥接）/ `types`（类型面转储）/ `runner`（默认，挂主循环） |
| `Runner.cs` | 持久 `GameObject` + `Update()`：每帧跑 Mod 的 `Tick` 挂钩，每 0.2s 轮询本 Mod 的 `cmd.txt` |
| `ReplCore.cs` | 公共 REPL 命令集（反射/IL/场景/UI），Mod 用 `Extension`/`ExtraHelp` 挂自己的命令 |
| `Util.cs` | 统一反射助手（Find/GetSingleton/GetLayer/…）+ 全量值格式化 + analysis 输出 |
| `IlDump.cs` | IL 反汇编器（内存中程序集已解密，`GetMethodBody().GetILAsByteArray()` 拿真实 IL） |
| `TypeDump.cs` | 游戏类型面转储（`mode.txt=types`） |
| `Diagnostics.cs` | 异常捕获（`Errors` 环形缓冲 + `logs\errors.log` 含堆栈）与运行健康统计（`Health`）；公共守卫自动记录，REPL `errors/health/selftest` 读取 |
| `ManagerState.cs` | `manager.txt` 读写（`ModState`：enabled/priority），Runner 门控依据 |
| `ModManifest.cs` | `mods.txt` 解析/保注释重写（`ManifestEntry`），入口分支的唯一事实来源 |
| `ConfigSchema.cs` | `config.schema.txt` 解析与值校验（`ConfigField`/`ConfigSchema`），供管理器渲染配置 UI |
| `Ngui.cs` | 反射 NGUI widget 工厂（`WidgetStyle`：深度/锚定/事件 wiring），UI Mod 共享 |
| `UiKit.cs` | 通用 UI 构件（框/复选/绿钮/阴影/裁剪/滚动区），UI Mod 共享 |
| `DataMod.cs` | 外部数据 Mod 导入：布局识别/记录/逐文件裁决（`DataModLayout`/`DataModRecord`/`DataFilePlan`），支持混合 Mod `owner_mod` 关联 |
| `ArchiveExtract.cs` | 通用归档探测、多工具解压回退与多余单层外壳剥壳（`.wuxiamod`/`.zip`/`.rar`/`.7z`） |
| `ZipExtract.cs` | zip 内置零依赖解析（store+deflate，含 zip-slip 路径穿越防护） |
| `ZipCreate.cs` | 纯托管 ZIP 写入器（Store + RFC 1951 Deflate，规避 Unity 4.6 Mono 缺失 `CreateZStream`） |
| `MemProbe.cs` | 32 位进程 VAS / 内存余量探测（供缓存淘汰与贴图降采样） |
| `ModBus.cs` | 非核心 Mod 跨程序集解耦总线（浮层注册/隐屏抓图避让/角落留白/URI 路由/诊断采集） |
| `ModPackage.cs` | 统一三方 Mod（`code`/`data`/`hybrid`）探测、无锁 PE 与 ABI 指纹校验、保护 `builtin`/`community` 目录、暂存导入/保配置升级与卸载延迟清理 |
| `SemVer.cs` | 纯 `.NET 3.5` 语义化版本解析、区间匹配与游戏版本通配符对比 |
| `CompatChecker.cs` | 非 GitHub 三方 Mod 7 维只读兼容性检测引擎与升级预检推演 |
| `Hotkey.cs` / `HotkeyClient.cs` | 全局快捷键唯一注册表、`Mods\hotkeys.txt` 持久化（含未知三方键保留）及跨程序集动态注册 `HotkeyClient.RegisterAction` |

每个 Mod 只保留**自己的** `Bootstrap.cs`（薄壳，填 `ModHooks`）、`config.txt` 解析映射与玩法逻辑：

```
<Mod>.Bootstrap.Run()
  └─ ModEntry.Run(fallbackRoot, hooks)          ← 公共入口分支
       ├─ Mod.Init()          发现 Mod 根目录
       ├─ hooks.Configure()   Mod 自己的配置加载
       ├─ mode.txt 分支       log / types / runner
       └─ Mod.AttachRunner(hooks.Tick, hooks.Command)
            └─ Runner.Update()
                 ├─ hooks.Tick()      Mod 的每帧逻辑（自动化驱动 / 高亮）
                 └─ 轮询 cmd.txt      hooks.Command → Mod 命令表 → ReplCore 公共命令
```

### 游戏内 REPL 与 IL 反汇编

无反编译器/调试器时，REPL 是主要开发手段：在运行中的游戏里查类型、读字段实时值、调方法、反汇编方法体。
公共命令见 `docs/repl.md`；各 Mod 的专属命令在其 README。**全部玩法驱动都据此逆向而来**。

## 5. 关键运行期事实（均经实测/反汇编确认）

| 事实 | 影响 |
|---|---|
| `UIManager` 是 `Dictionary<Type, UILayer>`，`Singleton` 静态 | `dict[typeof(UIMining)]` 直接拿界面实例 |
| `Game.LoadScene("Mining")` 等 11 个名字走 `PrefabSmallGame` 实例化预制体而非切场景 | 标题界面可直接开小游戏测试 |
| 小游戏类在 `Heluo.Wulin.UI`；`BtnData` 也在该命名空间 | 反射查 BtnID 的正确路径 |
| mono 嵌入 API 为 **cdecl** | `Shim.cs` P/Invoke 用 Cdecl |
| 打铁/炼丹共用 `UIAlchemy`（`iType` 0/2），书来自 `GetBookIDList(1,5)/(1,6)` | 一套驱动覆盖两玩法 |
| 钓鱼钓点由 `RiverData.m_iRiverType` → `SetValleyData` 决定 | 养成菜单进入时按河道类型回退 |
| 挖矿地鼠上升进度在 `UITweener.mFactor`，**顶点=0.5** | 命中时机阈值 0.48 |
| 游戏必须经 Steam 启动 | 直接跑 wuxia.exe 会 Steamworks 未初始化闪退 |

## 6. 工具清单（`Mods\Common\`）

| 工具 | 用途 |
|---|---|
| `builder\Shim.cs` | 原生入口引导（csc 编译，cdecl mono P/Invoke，清单驱动多 Mod） |
| `builder\Mod.il` | 原生导出壳（ilasm 汇编，`.export _HelloWorld@0`） |
| `builder\TestDllHost.cs` | 游戏外验证 DLL 加载/导出调用 |
| `builder\TestManifest.cs` | 游戏外单测清单解析（manifest/回退扫描两种模式） |
| `builder\TestPayloads.cs` | 游戏外反射校验各负载的入口契约（`<ns>.Bootstrap.Run` + 公共脚手架） |
| `builder\MiniDebugger.cs` | 最小调试器：记录游戏进程每个异常的 code/地址/模块 |
| `tools\gametools\GameTools.cs` | 窗口截图（shot=屏幕 BitBlt 按窗口矩形裁剪；printshot=PrintWindow）与键鼠注入 |
| `tools\Get-PEInfo.ps1` / `Dump-Assembly.ps1` / `Get-GameModules.ps1` | PE/程序集/模块检查 |
| `tools\Send-Cmd.ps1` | 游戏内 REPL 客户端（`-Mod <名>` 选通道） |
| `tools\Get-ModLog.ps1` | 日志分析：native 解码/错误过滤/errors.log/游戏日志签名/实时跟踪 |
| `tools\Test-ModHealth.ps1` | 一键体检验证：静态检查 + 游戏运行时 REPL 实测（health/selftest） |
| `tools\Install-ModDll.ps1` | 安装/卸载/校验（哈希校验、增量可逆、不杀游戏；备份缺失时从游戏侧原始文件回种）。原版 Mod.dll SHA-256：`a7b8afa5edcb953e6d7c47cac70ae93bda71cde2343455bd1dcc4dfe9b6b8e7f` |
| `tools\Test-Manager.ps1` | 管理器文件契约测试（从中性目录运行，验证 manager.txt/mods.txt/hotkeys.txt/ModPackage/ModBus/ZipCreate/SemVer/CompatChecker/UpdateCore 等 73 项断言） |
| `tools\Test-Isolation.ps1` | 非核心 Mod 零耦合隔离静态守卫（防止跨 Mod 私下硬引用） |
| `tools\Test-ModMeta.ps1` | Mod 版本号、单原作者不可变与 Schema v2 元数据守卫（含 `Set-AuthorProfile.ps1` / `Add-Contributor.ps1` / `Resolve-Author.ps1` 署名治理工具链） |
| `tools\Test-Docs.ps1` | 文档规范、GFM `~` 转义、链接可达性、隐私泄漏、目录/断言数一致性与 `-Diff` 联动提醒守卫 |
| `tools\Advance-Dialogue.ps1` | 实机验证辅助：推进游戏内对话节点 |
| `tools\Import-DataMod.ps1` / `Set-DataMod.ps1` / `Test-DataMod.ps1` | 外部数据 Mod 导入 / 游戏外启停 / 离线回归（夹具 + 真实包往返） |
| `tools\Import-Mod.ps1` | 统一三方 Mod 离线导入/卸载/列表（支持代码/数据/混合包，与游戏内 F9 同源） |
| `tools\New-Mod.ps1` / `Build-ThirdPartyMod.ps1` / `Pack-Mod.ps1` | 三方 Mod 开发者 SDK：骨架生成 / 仓库外独立编译校验 / 打 `.wuxiamod.zip` 分发包 |
| `tools\Resolve-GameRoot.ps1` | 游戏目录自动发现（命令行/环境变量/本地缓存/原地目录/Steam 注册表与 VDF/图形选框） |
| `tools\Build-Guides.ps1` / `tools\Publish-Guides.ps1` / `tools\Export-Release.ps1` | 零依赖生成单文件离线全攻略手册 HTML / 一键构建并推送 `gh-pages`（Cloudflare Pages）且同步 GitHub Deployment 状态 / 一键构建+审计导出小白 Release 包 |
| `tools\intel\` | 情报取证脚本：`send.ps1`(REPL 客户端)、`dump-movies.ps1`、`analyze-movies.js`、`movielib.js`、`gen-develop-catalog.js`、`trace-heroines.js`、`trace-routes.js`、`audit-groups.js`、`check-graph.js`（证据落 `docs\intel\reverse\`，仅本地） |
| `build-all.ps1` | 按 `mods.txt` 一键编译全部 Mod 负载（`-Entry` 构建并安装入口，`-Tools` 重建工具，`-Deploy` 异地增量同步） |
| `build-entry.ps1` | 构建+安装共用原生入口（`-Tools` 连带重建诊断与契约单测 exe） |
| `build-payload.ps1` | 编译单个 Mod 负载（公共 src + Mod src，支持 `-ModPath` 外部目录与 `-Deploy`） |

> 已弃用的手写 PE 生成器、静态解密实验等归档在 `AutoMiniGame\legacy/`（仅存档，构建不依赖）。

## 7. 内嵌 Mod 管理器、统一快捷键中心与三方扩展协作

管理器负载在 `Mods\ModManager\`（设计见其 `docs\design.md`），快捷键中心在 `Mods\HotkeyManager\`（核心模块 `priority=95`）；公共层提供统一共享契约：

| 文件 | 职责 |
|---|---|
| `ManagerState.cs` | `Mods\manager.txt`（`folder\|enabled\|priority`）读写；用户覆盖优先，缺省自动回落至 `Mods\<folder>\modinfo.txt` 的 `default_enabled`/`default_priority`（无则 `1/0`，`ModManager=1/100`、`HotkeyManager=1/95` 强制锁定）；写保留注释 |
| `ModManifest.cs` | `mods.txt` 托管侧解析/保注释重写/增删（行序=加载顺序；Shim 的原生解析器不变） |
| `ConfigSchema.cs` | `config.schema.txt`（`key\|type\|label\|default\|extra`）解析 + `Normalize` 校验（钳制/enum/color/hotkey） |
| `ConfigFile.cs` | 从 Mod.cs 拆出的纯文件逻辑：`Read/Update/Bool/Int/IsOn`；`Update` 原位改值保留注释 |
| `ModPackage.cs` | 三方 Mod 统一生命周期：`code/data/hybrid` 探测、PE 校验、暂存导入、保配置升级与卸载延迟清理 |
| `HotkeyClient.cs` | 跨程序集委托绑定 `HotkeyManager.HotkeyBridge`，提供统一 `IsDown`/`RawKeyDown`/`RegisterAction` 动态注册（未绑定/晚加载键位于 `hotkeys.txt` 原样保留，防撞键自动降级） |

运行期协作（每个负载自带公共类副本、静态不共享的前提下）：

- **门控**：`Runner.Update` 每 0.5s 读 `manager.txt`；停用→跳过 `TickHook`（命令通道仍活，
  便于诊断与恢复）；状态翻转写 mod.log。`ModEntry.Run` 启动时也读门控：停用则 Runner
  休眠、跳过 `AfterAttach` —— 因此**启用/停用双向即时**，无需重启。
- **热重载**：`ModEntry.Hooks` 公开本负载的挂钩；管理器跨程序集反射取目标
  `WuxiaMod.ModEntry.Hooks.Configure` 委托并 `DynamicInvoke`（回退通道：目标 cmd.txt 的
  `reload` 命令，公共 ReplCore 新增）。
- **即时加载**：管理器在 Mono 域内 `Assembly.LoadFrom(payload)` + 反射 `<ns>.Bootstrap.Run()`，
  未加载的 Mod 可当场拉起。
- **顺序/优先级**：重写 mods.txt（下次重启生效）；优先级存 manager.txt，"按优先级排序"
  做稳定降序重排。

游戏外验证：`builder\TestManager.cs`（`build\TestManager.exe`，73 项文件契约；
经 `tools\Test-Manager.ps1` 从中性目录运行）+ `TestPayloads.exe`（入口契约）+ `tools\Test-Isolation.ps1`（零耦合静态守卫）+ `tools\Test-ModMeta.ps1`（原作者与版本元数据守卫）+ `tools\Test-Docs.ps1`（文档规范守卫）。
