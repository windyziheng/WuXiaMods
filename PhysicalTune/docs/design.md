# PhysicalTune 设计与取证

> 目标：找到更改养成模式下各行动体力消耗的方法，并做成**可动态调整**的 Mod。
> 需求（2026-12-08 用户确认）：**固定下限 0、上限 10，不允许玩家修改；不用倍率、无全局调整；
> 按大类统一调整（不细分到单个行动），每类一个调整项+重置按钮；商店保持 0 消耗不改动。**
> 结论：消耗来自数据表 `DevelopBtnData` 的 `iPhy` 列（内存节点字段 `m_iPhy`），
> 门槛与实际扣减共用该字段 → 按 `cost.<分类>` 覆盖改写该类节点即可，重置/停用逐节点还原。

## 1. 方案选择

| 方案 | 机制 | 判定 |
|---|---|---|
| 数据 Mod（官方 TextFiles 通道） | 覆盖 `Mods\<版本>\Config\TextFiles\DevelopBtnData.txt` 的 iPhy 列 | 静态改值可行，但每次调整要改文件+重载，无逐项 UI/重置语义；作为互补手段保留 |
| IL hook / detour | 挂钩 `PhysicalCheck`/`SetBtnEventValue` | 套件无 detour 基础设施，风险高，过度设计 |
| **内存节点改写（本 Mod）** | 反射遍历 `DevelopBtnDataManager` 节点，按 `cost.<分类>` 改写该类节点 `m_iPhy` | ✅ 门槛+扣减天然一致；F9 按类调整+重置即时生效；停用还原零残留；与数据 Mod 可叠加 |

## 2. 机制证据（IL 行号引自 `Common\analysis\ui-style\ilall-UIDevelop.txt`）

体力在代码中名为 **Physical**：`UIDevelop.m_iPhysical`（界面本地值）、`PlayerStatus.m_iPhysical`（存档值）。

| 环节 | 证据 |
|---|---|
| 体力门槛 | `PhysicalCheck(iPhy)` L4284-4300：`m_iPhysical < iPhy` → 提示 200048（体力不足）返回 false |
| **实际扣减** | `SetBtnEventValue()` L5935-5999：`m_iPhyType==0` → `m_iPhysical -= node.m_iPhy`（L5941-5948）；`==1` → `+=`（L5950-5962） |
| **生产结算扣减** | `SetInitialState()` L501-546：小游戏返回（`m_bBtnToSmallGame`）→ `GetDevelopBtnDataNode(PlayerStatus.m_iSmallGameBtnID)`（L514-519）→ `SetBtnEventValue`（L523-524）。`BtnOutputOnClick` L5493-5497 进小游戏前置位该 ID。**与门槛同一节点字段 → 全覆盖** |
| 上限钳制 | `SetPhysical()` L4302-4347：`m_iPhysical>10 → 10`；`<=0` 置 `m_bNoEnoughPhysical`、显示 0；血条 fillAmount=physical/10 |
| 打杂 | `BtnDazaOnClick` L4431-4457：`BtnData.m_iBtnID → GetDevelopBtnDataNode → PhysicalCheck(node.m_iPhy)` |
| 基本功 | `BtnBasicOnClick` L4581-4603：同上（20001-20005 先查属性满级） |
| 内功 | `BtnNeigongOnClick` L4720-4763：同上（先查 GetNeigongLv==10 满级） |
| 武艺 | `BtnRoutineOnClick` L4888-4914：同上 |
| 忘忧谷 | `BtnLotusOnClick` L4973-4990：同上（经 m_LotusBtnIDList 匹配） |
| 闲逛 | `BtnWanderOnClick` L5220-5239：同上（30001-30009 → 任务类型 4-12） |
| 生产门槛 | `BtnOutputOnClick` L5479-5487：`PhysicalCheck(node.m_iPhy)` 后 `SaveDevelopValue` 进小游戏 |
| 商店 | `OpenStor` L2903-2924：节点 80009 门槛（原版 iPhy=0）；`LessStorePhysical` L3075-3085 → SetBtnEventValue。**按需求不参与调整** |
| 驿站门槛 | `BtnNaimOnClick` 分支 6 L2453-2468：`GetDevelopBtnDataNode(80007) → PhysicalCheck(node.m_iPhy) → OpenRelay`；`UIRelay.ShowRelay` 本身无门槛（活体 IL 证实） |
| 驿站结算（硬编码） | `RelayEnd` L10281-10302：`m_iPhysical -= 4`。调用链（活体 `ilall UIRelay`）：`BtnLetterOnClick` L966-970 先关 `m_Group`，L1012-1026 仅 `m_iOpenType==0`（养成入口）调 `RelayEnd`；`BtnGiftsOnClick` L1228 同。→ 结算帧签名=面板关闭+体力恰 −4，Mod 据此补偿 +(4−X) 使实际消耗=设定值（默认 4） |
| 休息（硬编码） | `ReposeOnClick` L4225-4230：`m_iPhysical += 10`，不走数据表 → 不参与 |
| 事件奖励 | `SetTalkReward` 类型 22 L9099-9110：`m_iPhysical += 奖励值`（数据驱动奖励，非消耗） |
| 初始化/回写 | `Start` L252-264：从 PlayerStatus 读入，第 0 回合初始 10；`SaveDevelopValue` L8869-8870 回写 PlayerStatus |

**关键推论**：所有数据驱动行动的"能不能做"（PhysicalCheck）与"扣多少"（SetBtnEventValue，含生产返回路径）
读同一个 `DevelopBtnDataNode.m_iPhy` → 改节点字段即同时改门槛与扣减，语义一致、无旁路。

## 3. 数据表与节点（活体证实，2026-12-08，v1.0.3.1，全部数据 Mod 停用）

- 节点类型 `Heluo.Wulin.DevelopBtnDataNode` 字段面（REPL `members`）：
  `m_iBtnID, m_strMovie, m_RewardNodeList, m_iPhyType, m_iPhy, m_iMoodType, m_iMood, m_iLoopSwitch, m_iBtnType`。
  列映射：`bCondition4→m_iPhyType`、`iPhy→m_iPhy`、`bCondition5→m_iMoodType`、`iMood→m_iMood`（表头条件名与字段名不一致，按位置解析）。
- 管理器容器：`Game.DevelopBtnData`（静态属性）→ 实例内泛型 **List**（71 节点，`phy status` 实证）。
- 原版全表经 `call Game ExtractTextFile DevelopBtnData` 提取：`analysis\vanilla-DevelopBtnData-raw.txt`（原始 72 行，**本地-only 不入库**）、
  `analysis\vanilla-costs.txt`（id/remark/iPhy/iBtnType 摘要，入库）。**原版 ID 唯一**；
  重号（打杂 10001-10006 vs 内功 10001+）仅出现在数据 Mod（neigongkexiulian）新增行 → 覆盖支持 `cost.<btnType>.<id>` 消歧义。
- 原版消耗：打杂 2、基本功 5、闲逛 6、生产 3、技艺 3、内功 5（60001-60014，含凌波微步/九阳神功）、
  武艺 5（70001-70009+70014 双武）、驿站 3、商店 0、菜单按钮 0。
- 行动目录（显示名/分类/原版值）固化在 `src\Payload\Names.cs`（`phy list` 显示用）；
  引擎按节点实例的 `m_iBtnType`/`m_iBtnID` 分类，不依赖该目录（数据 Mod 新增内功行自动归入内功类）。

## 4. 实现设计（v3：大类统一绝对值）

```
Bootstrap.Run → ModEntry.Run(hooks)
  Configure = Config.Load + Driver.Ensure        （F9 热重载同路径）
  Tick = null                                    （不用门控 Tick）
  Command = Repl.Execute（phy ... + 公共 REPL）

Driver（常开 MonoBehaviour，WindowScale 同款模式）每 0.5s：
  读 manager.txt 门控
  启用 → Engine.ApplyAll()
  停用 → Engine.RestoreAll()（一次）

Engine.ApplyAll：
  反射解析 Game.DevelopBtnData → 节点容器（List/Dictionary 双形态）→ 字段 m_iPhy/m_iBtnID/m_iBtnType
  每节点（跳过商店 80009 与纯菜单按钮 80001-80006/80008）：
    首次见到 → 基线 Original=当前值
    当前值 != LastApplied → 外部改动（数据表热重载等）→ 重新基线
    target = cost.<分类> 覆盖（钳制 0..10）；无覆盖 → Original
    当前 != target → 写入
  清除已离表旧实例

Engine.RestoreAll：全部缓存节点写回 Original，清空状态。
```

- **配置**：仅 `cost.<分类>` 键（daza/basic/wander/output/art/neigong/routine/relay，+`log`）。
  无键=原版；边界 0..10 硬编码于 `Config.CostMin/CostMax`，schema `extra=0,10,1` 使管理器 −/+ 与
  输入校验同样钳制；REPL `phy set` 亦钳制（接受中文别名）。三处一致，玩家不可改边界。
- **按类 UI**：`config.schema.txt` 8 个 int 项（大类标签+包含行动提示，默认=原版该类**实际**消耗；
  驿站默认 4=结算硬编码值，而非门槛列的 3）。
  ModManager 配置面板**数值/枚举/文本行新增"重置"按钮**（本次公共增强；bool 开关两态直切不需要重置）：
  `ModOps.ResetConfig` 删键 + 热重载；int/float 行进度条左移压缩给重置按钮腾位。REPL 等价：`mgr reset <folder> <key>`。
- **驿站补偿**：`Engine.TickRelayWatch` 逐帧跟踪 UIRelay.m_Group 开关与 UIDevelop.m_iPhysical；
  结算帧（prev 开→cur 关 且 差值恰 4 且 openType==0）且 cost.relay=X 已设置时补偿 +(4−X) 并调 SetPhysical 刷新；
  未设置不补偿（原版门槛 3/消耗 4）。门槛节点 80007 由 ApplyAll 同步为 X。门控翻转时 ResetRelayWatch 防误判。
- **动态性**：F9 −/+ → `ModOps.SetConfig` 写键 + `Hooks.Configure` 热重载 → 下一轮（≤0.5s）应用；
  重置 → 删键 + 热重载 → 该类还原。`phy set/reset` 同路径。
- **可逆性**：停用（F9/manager.txt）→ 常开 Driver 立即还原；删除 Mod → 重启后无残留（不写游戏文件/存档）。
- **与数据 Mod 叠加**：基线取内存当前值，数据表热重载换节点后自动重新基线；重置/停用只还原到本 Mod 介入前的值。

## 5. 验证记录

- **离线（2026-12-08）**：
  - `Common\build\TestPayloads.exe`：5 个负载入口契约全 OK（含 PhysicalTune v3）。
  - `tools\Test-Config.ps1`：20 项配置契约全 PASS（默认无覆盖/固定边界/钳制/分类归一含中文别名/注释保留/删键重置）。
  - `Common\tools\Test-ModHealth.ps1`：静态部分全 PASS（40 pass / 1 warn 为既有 COM 记录 / 0 fail）。
- **活体（2026-12-08，v1 设计阶段，游戏经 Steam 运行）**：
  - `phy status`：resolve OK，nodes=71，container=list，btnTypeField=yes。
  - `phy selftest`：6/6 PASS（含 m_iPhy 可写往返 2→3→2）。
  - `phy list`：原版 71 节点全量核对（`analysis\vanilla-developbtndata.txt`）。
  - `members DevelopBtnDataNode` / `call Game ExtractTextFile DevelopBtnData`：节点字段面与原版全表取证。
  - `ilfile UIMining BtnCloseOnClick` / `ilall UIMining`：小游戏类**不含**体力扣减 → 追至 `SetInitialState` 生产返回路径（§2）。
  - `ilfile UIRelay ShowRelay`：驿站门槛在 `BtnNaimOnClick`（节点 80007），UIRelay 内无门槛。
- **活体（v3 大类设计，2026-12-08 21:13-21:18，pid=10156）**：全过，详见 `analysis\v3-live-verification.txt`。
  - `phy selftest` 6/6；tracked=63（71−商店−7 菜单按钮）。
  - `phy set neigong 3` → 14 节点 5→3；`phy set 打杂 0` → 6 节点 2→0（中文别名）。
  - `mgr reset PhysicalTune cost.neigong`（=F9 重置按钮同路径）→ 回 5；`phy reset all` → 全还原。
  - 门控双向：disable 后 cur==orig（还原）、enable 后重新应用。
  - **F9 面板真实用户操作**：驿站行 −/+ 步进（3→…→2）与该行"重置"按钮点击均生效
    （ModManager mod.log 21:14:46-56）；截图 `ModManager\shots\phytune-v3-panel.png`（本地-only）。
  - **端到端扣减实测**：cost.basic=2 时用户点击软功，体力 10→8（原版应扣 5），用户确认"确实消耗了2点"。
- **活体（v3.1 驿站补偿 + bool 无重置，2026-12-08 21:25-21:28）**：全过。
  - UI 树实证：`tree CfgRow8`（log/bool）= Key/Toggle/StateLbl **无 Reset**；`tree CfgRow7`（relay/int）含 Reset。
  - 预置 cost.relay=1，用户驿站传书一次：mod.log `relay settle: vanilla -4 compensated +3 -> effective 1`；
    体力 10→9（净扣 1，原版应扣 4）；门槛节点 orig=3 cur=1。
  - `phy reset relay` → 门槛回 3、键删除（显示回 schema 默认 4）。
  - 回归 40 pass / 0 fail；调用链证据 `analysis\ilall-UIRelay.txt`。
