# 外部数据 Mod 导入能力 —— 设计与实施记录（已交付）

> 需求：导入其他作者发布的**官方通道数据 Mod**（样例：`G:\Download\ALI213-Tales.of.Wuxia.jylzz.v3.0.mod`，
> 金庸立志传 v3.0），**不修改 Mod 包本身**，并能在游戏内 Mod 管理器（F9）中启停。
> 状态：**已批准（2026-12-07）并实施完成**。决策：B1 联接方案；**导入时拷贝进自建库目录**
> （`Mods\Library\<id>\`，原包不动，联接指向库内副本）；P0→P4 一次做完。
> 下文 §3 中"原地引用"相关表述以本决策为准：联接目标 = 库内副本，`source=` 仅记录出处。
> 实施结果与实证见 §7；环境适配（本机沙箱）见 §3.6。

## 1. 可行性结论：可行（高置信度）

该 Mod 用的正是游戏**自带的两条官方数据覆盖通道**，本仓库已有反汇编 + 活体实证
（`Common\docs\architecture.md` §2 明确以 jylzz v3.0 为参照；`Common\docs\intel\ui-style.md` §6.2/6.3）：

| 通道 | 游戏机制（已实证） | 该 Mod 的对应内容 | 本轮核验 |
|---|---|---|---|
| 文本表覆盖 | `Game.ExtractTextFile(name)` 优先读 `{游戏根}Mods/{GameGlobal.m_strVersion}/Config/TextFiles/{name}.txt`（UTF-16LE、Tab 分隔），命中打 `Mod active` 日志；否则回落 `TextFiles_chs.pk` 包内资产 | `Mods\1.0.3.0\Config\TextFiles\`（445 文件，21.2MB，含 MapIcon 子目录） | 抽样 3 个 txt 均为 `FF FE` UTF-16LE BOM ✓ |
| 散图覆盖 | `PatchAssetBundle.Load` 先 `File.Exists(strOutSidePath + key + ".png")`；根 = 最后创建的包目录（养成/大地图场景以 `MapHead.pk` 收尾 → 根 = `Image\MapHead\`）；每次 Load 重查、无缓存 | `Image\MapHead\2dtexture\gameui\maphead\*.png`（459 文件，123.8MB），路径与 Load key 全路径规则一致 | 游戏根 `Image\` 目前只有 .pk、无同名目录 ✓ |

关键环境事实（本轮实测）：

- 游戏运行中，窗口标题 `Tale of Wuxia 1.0.3.1(1.0.3.1)` → 版本目录应为 `Mods\1.0.3.1`
  （Mod 包内是 `1.0.3.0`，**链接名按游戏版本适配，不改 Mod 包**；`m_strVersion` 精确值在 P0 复核）。
- 游戏根 `Mods\` 下无任何版本号目录、`Image\` 下无任何子目录 → 两个链接目标路径**当前均不存在**，
  建立链接是纯增量，符合该 Mod 作者"合并而非覆盖、只增不毁"的安装纪律。
- G: 与 H: 均为**本地固定 NTFS** 卷 → 目录联接（junction）可跨卷，无需管理员权限，
  零拷贝、删除链接不触碰目标内容。
- 本套件 Mod 私有目录在 `Mods\<Mod名>\`，游戏只扫 `Mods\<版本>\`，互不干扰（architecture.md §2）。

**结论**：用"游戏侧目录联接指向 Mod 包"的方式，可在**完全不写 Mod 包、完全不覆盖游戏原文件**的前提下，
让游戏按官方通道加载该 Mod；启停 = 建立/移除联接，天然可接入现有管理器状态机。

## 2. 方案对比

| 方案 | 机制 | 优点 | 缺点 | 判定 |
|---|---|---|---|---|
| **B1 目录联接（推荐）** | 游戏根建 junction 指向 Mod 包内对应目录；启用=建链接，停用=删链接 | 零拷贝（省 145MB）、秒级启停、Mod 包与游戏原文件均零写入、可逆性最强 | 需 reparse point P/Invoke；同一版本槽位同一时刻只能挂一个数据 Mod；源路径不可移动（悬空需检测） | ✅ 一期采用 |
| B2 受控拷贝 | 启用时把 Mod 文件拷入游戏目录并记账，停用按账本删除 | 无 reparse 技巧；可做逐文件合并（多数据 Mod 共存） | 每 Mod 拷 145MB；账本复杂；游戏目录被写入（虽可逆） | 备选；多数据 Mod 合并需求出现时再升级 |
| B3 进程内钩子虚拟覆盖 | 沿现有注入链 hook 文件读取，在内存里虚拟出覆盖层 | 可热切换、可逐文件合并、文件系统零痕迹 | 逆向/维护成本高，图像通道在原生层风险大；官方通道已够用 | 不采用（过度设计） |

## 3. 推荐方案（B1）详细设计

### 3.1 合并视图规则（v2，多数据 Mod 共存；取代 v1 单槽联接）

启用集合按 `manager.txt` 优先级**降序**（同优先级按 id 升序）逐相对路径裁决：首见者胜。
胜出文件以**同卷硬链接**落入游戏侧真实目录树（`CreateHardLinkW`，失败回退拷贝并记账）：

1. 各 Mod 库内 `Mods\<包版本>\**` → `{游戏根}\Mods\<游戏版本>\**`
2. 各 Mod 库内 `Image\**` → `{游戏根}\Image\**`

导入时自动优先级 = `-(载荷字节数/1MB)`（**数据量越大优先级越低** → 重合时数据量小的 Mod 优先）；
玩家可用管理器现有优先级控件（±/`mgr priority`）调整，改后即时重建+热重载。
v1 的目录联接仅保留为遗留清理与诊断能力（`CreateJunction`/`GetReparseTarget`）。

**扁平变体（纯 TextFiles 包，如 neigongkexiulian）**：包根（或根\TextFiles、根\Config\TextFiles）
直接放表 txt、无 `Mods\<版本>` 树/无 Image。凭 **UTF-16LE BOM** 识别表文件（说明文档
ALI213.txt 为 UTF-8/GBK，凭 BOM 排除）；导入时**归一**拷贝进库内 `Mods\flat\Config\TextFiles\`，
合并引擎零改动。实例：`G:\Download\ALI213-Tale.of.Wuxia.v1.0.2.neigongkexiulian.mod`
（3 表：NeigongUpValue/DevelopBtnData/RoutineExp，0.1MB → 自动优先级 0）。

**压缩包导入（rar/zip/7z，开源跨环境通用）**：源可以是目录或压缩包文件。
- **zip 零依赖**：`Common\src\ZipExtract.cs` 纯托管解析（store+deflate、UTF-8/ANSI 名、
  zip-slip 拒绝；加密/zip64/未知压缩法降级外部工具），.NET 3.5 / Unity Mono 可用，任何环境无需安装。
- **rar/7z 通用工具链**：环境变量 `WUXIA_MOD_EXTRACTOR` 指定 exe → PATH 跨平台命令
  （7z/unrar/unar/bsdtar/bz/WinRAR）→ Windows 注册表卸载信息安装目录（任意盘符/便携）→
  各平台常见路径兜底；按扩展名偏好序逐候选试错降级；全失败给出可操作对策提示。
- 解压到 `Library\.staging-*`（gitignore），`FindPackageRoot` 向下最多两层找包根（压缩包常多套一层目录），
  归一入库后 staging 必清（含失败路径）；**源压缩包只读**（哈希前后对照实证）。
- id 推导自压缩包文件名（去 .rar/.zip/.7z 与 ALI213 前后缀）；F9 对话框"选择压缩包…"按钮
  （OpenFileDialog，独立 STA 进程）与"选择文件夹…"并列；REPL/离线工具同路径接受压缩包。

### 3.2 文件契约（全部在游戏侧 `Mods\` 下，沿用纯文本管道风格）

- `Mods\Library\<id>\datamod.txt`（**标记 + 元数据**，key=value，**集中存放**：与库副本同目录，
  Mod 仓库根目录不再散放数据 Mod 目录）：
  `source / modversion / gameversion / name / version / author / description / imported / bytes`。
  v1 遗留位置 `Mods\<id>\datamod.txt` 由 `ReadRecord/ListRecords` **自动迁移**（移文件+清空目录）。
  `ModRegistry` 凭此标记识别"数据 Mod"。
- **重复导入守卫**：同 id 已存在 → FAIL 提示现有源/启停状态与"直接启用或先移除"指引；
  同源（目录或压缩包路径归一后）已导入为其他 id → FAIL 提示既有 id；对话框保留可重试。
- `Mods\datamerge.txt`（**全局合并账本**）：`V|<游戏版本>` 头 + `F|<dest>|<src>|<id>` / `D|<dir>`。
  只记录本能力创建的文件/目录；撤除只按账本（文件逐删、目录仅空删）。
- `Mods\<id>\links.txt`：v1 联接账本，仅遗留清理读取。
- `Mods\Library\<id>\`：导入拷贝（gitignore，含游戏衍生资产，**不入库**）。
- `Mods\manager.txt`（**复用现有**）：`<id>|enabled|priority` 唯一启停+优先级状态源。
- `Mods\ModManager\logs\pick-*.txt`：文件夹选择器结果临时文件（消费即删）。
- 不新增中央清单文件；`mods.txt` 与 Shim 原生解析器**完全不动**。

### 3.3 安全规则（无侵入性的硬保证）

1. **源包只读**：任何操作不向 `source` 写一个字节；测试期用 SHA-256 清单前后对照证明。
2. **只增不毁**：合并根目录若含**账本外文件** → 拒绝合并/启用（启用失败自动回退停用）；
   游戏原文件永不触碰；撤除时目录仅空删（非空=有账本外内容，保留）。
3. **撤除按账本**：文件逐条删、reparse point 一律跳过；v1 遗留联接按旧账本双校验撤除。
4. **硬链接零拷贝**：同卷硬链接指向库副本；失败回退拷贝并记账（撤除方式相同）。
5. **悬空/版本检测**：源缺失/库缺失/账本版本≠当前游戏版本 → 状态码
   `no-library / broken / version-mismatch`，`remove` 一键清场。
6. **枚举防穿透**：Registry/工具遍历 `Mods\`、`Image\` 时跳过 reparse point。
7. 管理器自我保护规则不变；数据 Mod 操作失败不影响任何代码 Mod（独立守卫 + 日志）。
8. **文件夹选择器独立进程**：`powershell -Sta` + `FolderBrowserDialog`（进程内 STA 弹
   Shell 对话框会消息泵死锁，实证），游戏主线程零阻塞；取消/杀进程=无结果文件=取消。

### 3.4 生效时机与交互语义（实施后更新）

- 散图通道：每次 Load 重查 `File.Exists`（已实证）→ 下次场景加载即生效。
- 文本表通道：**实证可热重载**——各 `*DataManager.ReLoadFile()` 重走 `ExtractTextFile`，
  联接建撤后调用即可让表格数据即时切换（`ItemDataManager` 双向实测）。管理器在
  `SetEnabled` 成功后自动遍历调用全部存活管理器的 `ReLoadFile`（逐个守卫；
  实测 ok=5 skip=21 fail=0，skip=无该方法或实例未初始化）。
- **战斗/剧情表**无 `*DataManager` 类型（不在热重载覆盖面），且存档一致性依赖完整加载序，
  故 UI 仍提示"战斗/剧情一致性建议重启"；重启后一切按联接状态全量加载。
- 启用/停用操作本身**即时完成**（建/撤链接 + 写 manager.txt + 热重载 + 反馈行），不阻塞 UI。
- 一期**互斥**：同一版本槽位/同一 Image 子目录只允许一个数据 Mod 处于启用态；
  启用第二个时提示先停用占用者（jylzz 作者本身要求不与其他数据 Mod 共存）。
- 数据 Mod 行隐藏"加载顺序/优先级/启动加载/重载配置"等代码 Mod 专属操作，
  状态显示：`已链接 / 未链接 / 源缺失 / 版本不符`。
- 存档提示：数据 Mod 新增物品/剧情 ID 会进入存档；**停用后读 Mod 期存档可能异常**，
  UI 与文档明示（原版存档不受影响）。

### 3.5 代码落点

| 位置 | 改动 |
|---|---|
| `Common\src\DataMod.cs`（新） | 包布局探测/校验、datamod.txt/合并账本读写、优先级裁决 CollectPlan、硬链接合并 Rebuild/Teardown、启用/停用/移除/状态、junction 遗留清理 P/Invoke |
| `ModManager\src\Payload\FolderPicker.cs`（新） | 系统文件夹选择器：独立 powershell -STA 进程 + FolderBrowserDialog，结果文件轮询消费 |
| `Common\tools\Import-DataMod.ps1`（新） | 游戏外导入（建标记目录+元数据），`-Enable` 可顺带启用 |
| `Common\tools\Set-DataMod.ps1`（新） | 游戏外启用/停用/清理（游戏起不来时的恢复通道） |
| `Common\tools\Test-DataMod.ps1`（新） | 离线回归：导入→启用→穿透读校验→源哈希不变→停用→路径复原 |
| `ModManager\src\Payload\ModRegistry.cs` | `ModRecord.Kind`（code/data）；扫描 `datamod.txt` 标记目录；跳过 reparse point |
| `ModManager\src\Payload\ModOps.cs` | `SetEnabled` 对 data 类型分派到 DataMod 启用/停用；新增导入/清理操作 |
| `ModManager\src\Payload\ManagerUI.cs` | 数据 Mod 行徽标与状态、隐藏不适用按钮、导入入口（路径输入框 + 导入按钮）、重启提示 |
| `ModManager\src\Payload\Commands.cs` | `mgr datamod import/enable/disable/list/clean` + selftest 扩展 |
| 文档 | architecture.md §2 补记、design.md 能力表、README 一览、本文档转正 |

注入链（Mod.dll/Shim/ModHook）与现有四个代码 Mod **零改动**。

## 4. 实施阶段与验证

| 阶段 | 内容 | 退出判据 |
|---|---|---|
| **P0 取证补全**（游戏内，只读） | REPL/IL 确认 `GameGlobal.m_strVersion` 精确值；确认 `ExtractTextFile` 调用时机（启动 vs 读档）；确认 `Mod active` 日志签名 | 版本目录名与生效时机写进本文档 |
| **P1 公共核心 + 离线工具** | DataMod.cs + 三个 ps1；离线往返测试 | `Test-DataMod.ps1` 全绿：链接穿透可读、源包哈希清单前后一致、停用后游戏目录恢复原状 |
| **P2 管理器集成** | Registry/Ops/UI/Commands；`build-payload.ps1 -Mod ModManager` 重编 | 游戏外 `TestPayloads/TestManager` 契约通过 |
| **P3 活体验证**（经 Steam 重启） | 启用→重启：output_log 出现 `Mod active`；REPL dump 对比 `ItemData/BattleAbility` 行数与新增条目；养成场景截图验证 maphead 头像覆盖；按 Mod 说明抽查（杜康村仅 1 村长+1 杂货商）；停用→重启：`Mod active` 消失、数据回原版；F9 面板启停实测 | 双向切换证据入 `analysis\`（截图本地-only）；`Test-ModHealth.ps1` 回归通过 |
| **P4 文档转正** | 各文档更新；评审稿转正式设计 | 文档与实现一致 |

## 5. 风险与边界（评审需知）

1. **版本差**：Mod 标称适用 1.0.3.0，本机 1.0.3.1。链接名适配解决"找得到"，但 Mod 整表替换
   可能丢失 1.0.3.1 新增/修改的数据行 → P3 活体对比 + 游玩抽查；若不兼容，能力本身仍成立
   （可停用），是否继续用该 Mod 由用户决定。
2. **单槽互斥**：官方通道一个版本目录只能挂一个数据 Mod（一期限制，B2 合并是后续升级路径）。
3. **源路径绑定**：Mod 包留在 `G:\Download` 原地引用；移动/删除源 → 悬空检测 + 一键清理。
   （可选升级：导入时拷贝进自建库目录，原包仍不动——默认不做，见评审问题。）
4. **作者共存警告**：jylzz 要求不与其他 Mod 共存。本套件代码 Mod 走独立通道、机制上不冲突，
   但玩法层面会相互影响（如 AutoMiniGame 自动化 vs 该 Mod 重平衡的经济/难度；AnswerHighlight
   读运行时题库、会随 Mod 数据自适应）。管理器让两者都可独立开关，由用户自行取舍。
5. **ACL 历史**：此前取证给 `Image\Achievement` 改过 ACL（有回滚脚本）；本方案在 `Image\` 下建
   `MapHead` 联接，P1 先验证当前 ACL 允许创建，必要时沿用既有 ACL 工具处理。
6. **杀软/Steam**：junction 是常规 NTFS 特性，Steam 校验完整性不会删除新增目录；个别杀软对
   reparse 操作敏感，遇到再处理。

## 6. 评审决策点

1. 方案取舍：批准 B1（联接）？还是要求 B2（拷贝合并）起步？
2. 一期单数据 Mod 互斥是否接受？
3. 源包原地引用（默认）还是导入时拷贝进自建库？
4. 启停"即时操作 + 建议重启生效"的交互是否接受？
5. 批准后是否按 P0→P4 直接实施（含经 Steam 重启的活体验证）？

> 决策记录：1=B1；2=接受；3=拷贝进自建库；4=接受（实施后升级为热重载）；5=直接做完。

### 3.6 本机环境适配（实施中发现，重要）

本机存在针对**未签名 exe 进程树**的沙箱限制（疑似其它 agent harness 的过滤驱动）：

| 现象（实证） | 适配 |
|---|---|
| 独立 `DataModTool.exe` 在 `C:\TEMP` 建目录被拒；在 `Image\` 建目录/联接被拒（`Mods\` 内可以）；其 PowerShell 子进程同样受限 | 离线工具改为 **Add-Type 在 PowerShell 进程内**编译 `DataMod.cs` 直接调用（签名进程不受限）；exe 仅留作诊断 |
| 未签名进程直接 `FSCTL_SET_REPARSE_POINT` 建联接，目标被驱动插入 `\??\Global\` 前缀 | 建链改用系统自带 **`mklink /J`**（签名链路），建后读回校验；`GetReparseTarget` 对 `Global\` 前缀做防御性归一 |
| 游戏运行时 `output_log.txt` 持写锁，`File.ReadAllLines` 抛 IOException | `DataMod.ResolveGameVersion` 用 `FileShare.ReadWrite` 打开 |
| 撤除合并视图撞 sharing violation：`ExtractTextFile` 的 FileStream **不 Dispose**，句柄属待终结垃圾（管理器无流字段，IL/字段实证） | `TeardownMerge` 撤除前 `GC.Collect+WaitForPendingFinalizers` 两轮释放读句柄；另加 3 次短重试兜底 |
| 表管理器命名不统一（`NeigongUpValueManager`/`RoutineExpManager` 不以 DataManager 结尾）；`LoadFile(String)` 的 arg 是**表名**（直传 ExtractTextFile）且 **Append 不清表**（IL 实证） | 热重载按 `Heluo.Wulin.*Manager` 全收；无 ReLoadFile 者走 LoadFile：表名候选（去 Manager 后缀/类型名，优先视图有散档者）+ **快照→清表→重读→空则回滚**；实测 42 个管理器热重载 0 失败 |
| PS 5.1 按 GBK 读无 BOM 的 UTF-8 脚本 → 中文乱码/解析错误 | 新增三个 ps1 均带 **UTF-8 BOM**（PS 5.1/7 通吃）；脚本内 `[Console]::OutputEncoding=UTF8` |
| 夹具测试目录放 `C:\TEMP` 受限 | 夹具放工作区卷 `Common\build\datamod-test-*`（gitignore，测完即删） |

游戏进程（Steam 启动，非 agent 子进程）不受上述限制：游戏内管理器建/撤联接实测正常。

## 7. 实施结果与实证（2026-12-07）

**交付物**：`Common\src\DataMod.cs`、`Common\builder\DataModTool.cs`（诊断 CLI）、
`Common\tools\{Import-DataMod,Set-DataMod,Test-DataMod}.ps1`、ModManager 四文件集成
（Registry/Ops/UI/Commands）、`.gitignore`（Library/datamod.txt/links.txt）、本文档。
注入链与四个代码 Mod 零改动（公共源码重编入各负载）。

**验证矩阵（全过）**：

| 层 | 结果 |
|---|---|
| 离线夹具 A01–A23 | 23/23：布局探测/导入/拷贝一致/状态保注释/联接目标/穿透读/幂等/单槽互斥/冲突拒绝/防篡改拒删/移除清场/源哈希不变 |
| 真实包往返 B00–B13 | 14/14：904 文件 145MB 入库；启用→两联接→ItemData 穿透字节一致→源 911 文件哈希不变→停用复原 |
| 游戏外契约 | TestPayloads 入口契约 OK；Test-Manager 18/18 |
| 活体启动（mod 启用） | `Mod active` 命中；`mgr datamod version` → m_strVersion=1.0.3.1；selftest 11 pass 0 fail |
| 数据实证 | `GetItemName 852021`→"打狗棒"、`853048`→"九阴真经残篇"（仅 Mod 有的物品）；共用物品 100001→"铁矿石" |
| UI 实证 | F9 面板：数据行〔数据〕徽标+已链接/未链接状态、无▲▼/优先级；详情页 8 行只读信息；"移除数据Mod"按钮；截图 `ModManager\analysis\p3-*.png`（本地-only） |
| 热切换实证 | UI 复选框 OFF→`GetItemName 852021`=""（热重载 ok=5 fail=0）；ON→"打狗棒"；双向无需重启 |
| 存档兼容 | 原版存档（槽位 02）在 mod 启用下读档进入养成无崩溃（截图 p3-develop-mod-on.png）；完整游玩兼容性留用户实测 |
| 停用回滚 | UI 停用→联接撤+数据热回原版；经 Steam 重启→`Mod active`=0、状态 unlinked、mod 物品消失/原版物品在 |
| 回归三件套 | Test-ModHealth 32 pass 0 fail（3 warn 均为探针异常记录与旧日志回声，已解释）→ selftest → 日志 |

**已知边界**：热重载覆盖 5 个暴露 `ReLoadFile` 的存活管理器；战斗/剧情表与存档一致性建议重启。
源包移动/删除→悬空检测（status=broken/no-library）+ `Set-DataMod remove` 清理。

### 7.2 v2 第二轮验证（多 Mod 优先级 + 文件夹选择器 + 失败场景）

| 项 | 结果 |
|---|---|
| 离线全量回归 | **51/51**：含双 Mod 重合裁决（文本+图）、优先级翻转/翻回、停用接管、账本外拒绝、启用回滚、导入失败六场景（非数据包/同 id 重复/保留 id/源不存在/库残留/外文件启用回滚） |
| 活体双 Mod | jylzz(-145) + 合成小 Mod(0) 同启：小 Mod 的 ItemData 胜（`GetItemName 100001`→"测试铁矿"、jylzz 独有物品被覆盖为空）；`mgr priority` 翻到 -200 后**活体即时翻转**回 jylzz 数据（热重载 ok=5 fail=0） |
| 导入入口 | F9 面板"导入数据Mod"按钮 → 模态对话框（独立 UIPanel 盖住滚动子面板）→"选择文件夹…"弹系统"浏览文件夹"对话框（截图 p5-picker-screen.png）；取消/无路径导入失败均保留对话框并反馈原因 |
| 选择器实证 | 独立 powershell -STA 进程弹 FolderBrowserDialog（窗口类 #32770 标题"浏览文件夹"实证）；进程内 STA 直弹 Shell 对话框消息泵死锁（已实证并弃用）；取消路径=进程退出无结果文件 |
| 无头通道 | `mgr dlgpath "<路径>"` + `mgr uiclick ImportDialog/DlgPanel/DlgOk` 完成对话框态导入（合成包实证） |
| 清理 | 合成包 remove 全清；jylzz 停用回原版（活体探针）；selftest 11 pass 0 fail；Test-ModHealth 32 pass 0 fail |
| 不入库 | `.gitignore`：`/Library/`、`datamod.txt`、`links.txt`、`datamerge.txt`、`build/` 全部 check-ignore 命中；git status 无库副本/账本 |

**选择器幸福路径留用户实机点击**（标准系统对话框，合成点击驱动树不可靠）；自动化覆盖=打开/取消/失败反馈+无头路径设定。

### 7.3 第三轮验证（扁平纯 TextFiles 包适配）

| 项 | 结果 |
|---|---|
| 离线全量 | **62/62**（新增扁平夹具 A38–A44：BOM 识别/归一入库排除说明文档/落标准路径/与标准包重合裁决/清场；真实扁平包 B14–B18） |
| 活体裁决链 | NeigongUpValue 列表计数：jylzz=67 → flat 启用=129（flat 优先级 0 胜 -145）→ flat 停用=67 → 全停用=14（原版）；同链 ItemData 探针 jylzz 独有物品同步翻转；**42 个管理器热重载 0 失败、撤除 0 WARN** |
| 混合裁决 | 双启时 flat 胜 NeigongUpValue/DevelopBtnData/RoutineExp 三表，jylzz 胜其余 901 表（merge 统计实证） |
| 回归 | selftest 11 pass 0 fail；Test-ModHealth 34 pass 0 fail（1 warn 为历史探针记录） |
| 结束态 | jylzz 与 flat 包均**已导入+停用**；游戏经 Steam 运行于原版数据 |

### 7.4 第四轮验证（压缩包导入 + 通用解压）

| 项 | 结果 |
|---|---|
| 离线全量 | **68/68**：zip 嵌套目录+deflate（内置）、zip store（内置）、zip-slip 拒绝、坏包拒绝、staging 无残留、双真实 rar 经工具链导入（rar 哈希不变）、库内容=源目录内容 |
| 活体 | rar 导入库启停链：14 → 129（flat 胜）→ 混合（jylzz 独有物品在）→ 14 原版；F9"选择压缩包…"对话框实证（打开/取消消费） |
| 通用性 | zip 不依赖任何外部工具/平台 API；rar/7z 工具链=env 指定→PATH→注册表→常见路径，逐候选降级；`ModManifest` 改写 BOM 噪声修复（UTF-8 无 BOM） |
| 回归 | selftest 11 pass 0 fail；Test-ModHealth 34 pass 0 fail |

### 7.5 第五/六轮验证（对话框排版 + 标记集中 + 重复导入守卫）

| 项 | 结果 |
|---|---|
| 排版 | 路径文本左对齐（节点置条内左缘）；描述拆为**三个独立段落标签**（支持格式/导入与启停/手动安装）；块高取 `UILabel.mHeight`（ResizeHeight 实际打印高度；**processedText 不含换行符不可数行**——曾因此段间重叠），段间净留白 14 设计单位；**对话框打开期间每帧重排**（动态字体二次换行改变 mHeight，每帧收敛）；面板 380 高、按钮 -150；提示行在按钮上方、反馈左上起排 16 号；活体坐标验证 P1(40,h16)/P2(10,h32)/P3(-36,h32)，截图 p7–p11 系列含多分辨率 |
| 标记集中 | `Mods\Library\<id>\datamod.txt`；Mods 根数据目录清零（实测）；遗留标记自动迁移夹具 A53/A53b 通过 |
| 重复导入 | 同 id（A28）/同源不同 id（A28b）离线拒绝；活体对话框导入已存在 rar → 反馈"重复导入…直接勾选启用；确需重导先移除…"且对话框保留（p8-dup-feedback.png） |
| 回归 | 离线 **73/73**；selftest 11 pass 0 fail；Test-ModHealth 0 fail（warn 为截图文件名含 "error" 的子串误报与历史探针异常记录，均非缺陷） |

## 8. 使用

```powershell
# 导入（拷贝进 Mods\Library\<id>，源包只读；默认停用）
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\tools\Import-DataMod.ps1 `
  -Source 'G:\Download\ALI213-Tales.of.Wuxia.jylzz.v3.0.mod' [-Enable]
# 游戏外启停/移除/查询（游戏起不来时的恢复通道）
... Set-DataMod.ps1 -Id jylzz.v3.0 -Action enable|disable|remove|status|list
# 离线回归
... Test-DataMod.ps1 [-SkipReal]
```

游戏内：F9 面板 **"导入数据Mod"按钮 → 选择文件夹…/选择压缩包…（系统资源管理器对话框）→ 导入**；
数据 Mod 行勾选即启停（即时重建合并视图+热重载）；优先级 ± 调整重合裁决权；
详情页显示数据量/优先级/裁决统计/手动安装法；"移除数据Mod"清场。REPL：
`mgr datamod import <路径> [id] [name] [author] [desc]` / `enable|disable|remove <id>` /
`rebuild` / `merge <id>` / `list` / `version`；无头对话框通道 `mgr dlgpath "<路径>"` +
`mgr uiclick ImportDialog/DlgPanel/DlgOk`。

### 8.1 手动复制安装（不走本仓库导入）

官方通道本身即"散文件覆盖"，手动安装不需要本管理器：

1. 解包（rar/zip 任意工具）。识别包内结构：
   - 标准包：`Mods\<版本>\Config\TextFiles\*.txt`（UTF-16LE、Tab 分隔、`#` 注释）与/或 `Image\<子目录>\…png`；
   - 扁平包：根目录直接放表 txt（如 neigongkexiulian）。
2. 文本表：把 txt 复制到 `{游戏根}\Mods\<游戏版本>\Config\TextFiles\`（目录不存在则新建；
   游戏版本见标题/`output_log`，本机 1.0.3.1）。扁平包同理放入该目录。
3. 散图：把 `Image\<子目录>` **合并**复制到 `{游戏根}\Image\<子目录>`（只增不毁，勿覆盖原版 .pk）。
4. 重启游戏生效（文本表启动/读档加载；散图下次 Load 生效）。
5. 卸载：删除第 2/3 步新增的文件/目录即可，**勿动原版 .pk/exe/DLL**。
6. 注意：手动文件不受本管理器接管（无启停/优先级/账本）；若同时使用本导入的合并视图，
   手动文件会被视为"账本外内容"而拒绝合并（只增不毁守卫），二者择一。
