# MapSpeed 设计文档（步行移速调节）

版本 1.0.0 · 2026-12-10 · 游戏 v1.0.3.1（Steam AppID 377530）
取证方式：活体 Mono REPL（ModManager 通道）IL 转储 + 原版数据表提取（数据 Mod 全停用）。
证据文件见 `..\analysis\`。

## 1. 调研结论：原版步行移速模型

### 1.1 控制器与字段（`analysis\ilall-PlayerController.txt`）

主角步行由 `PlayerController`（NavMeshAgent 点击移动）驱动，关键字段：

| 字段 | 含义 |
|---|---|
| `m_fBaseSpeed` | 步行基础速度（Start 硬编码 **5**） |
| `m_fAddSpeed` | 冲刺加成系数（Start 按轻功计算，∈[0,1]） |
| `m_fNowSpeed` / `m_fMoveSpeed` | 当前速度（UpdateMoveSpeed 每帧维护） |
| `m_fDecSpeed` | 松开左键时的回落差值（ClickToMove 鼠标抬起时 = now − base） |
| `m_fAddSpeedTime` / `m_fDecSpeedTime` | 加速/回落时长（Start 设 **0.5s**） |
| `m_Player` | NavMeshAgent（`speed` 每帧被写为 nowSpeed） |
| `m_fJumpSpeed` | 跳跃速度（=8，独立管线，本 Mod 不触碰） |

### 1.2 Start()（场景加载时，IL_0000–00C5）

```
q = PlayerStatus.m_Instance.GetPropert(1, 4)        // 轻功
m_fAddSpeed = 0
if (q > 40 && q <= 120) m_fAddSpeed = (q - 40) / 80f
m_fBaseSpeed = 5; m_fNowSpeed = m_fMoveSpeed = 5
m_fAddSpeedTime = m_fDecSpeedTime = 0.5
m_Player.speed = 5
```

### 1.3 UpdateMoveSpeed()（每帧）

- `m_fAddSpeedTime <= 0` 直接返回。
- 按住左键（`m_bMouseLDown`）：经过时间 t<0.5s 时 `now = base×(1+(t/0.5)×add)` 线性爬升；
  t≥0.5s 后 `now = base×(1+add)`。
- 松开：0.5s 内从 `base+dec` 线性回落到 base（dec<0.05 时直接吸附）。
- 速度变化时写 `m_fMoveSpeed`、`NavMeshAgent.speed = now`、
  `animation["run"].speed = now / base`（**动画比值自动同步**）。

### 1.4 轻功取值与上限（转世神童 → 120）

- `GetPropert(1,4)`（`analysis\il-PlayerStatus-GetPropert.txt`）：遍历属性组节点，
  返回 `Math.Min(m_iValue + 装备加成, m_iMax)`；type≠0 无装备加成。
  (1,4)=轻功 由 UIDevelop 按钮映射证实（20005轻功 → GetPropertyNodw(1,4)）。
- `BuildBasePropert`（`analysis\il-PlayerStatus-BuildBasePropert.txt`）：
  type1（基本功）全部节点 `m_iMax = 100`。
- **转世神童（天赋 217）**（`analysis\vanilla-TalentData-217.txt`）：
  效果三元组含 `56 0 20`，提示原文「所有属性上限120」。
- `GetTalentValue`（`analysis\il-PlayerStatus-GetTalentValue.txt`）：三天赋槽求和后，
  **iType∈[57,71] 或 99 时叠加 GetTalentValue(56)**。
- `UIStart.BtnPlayerOkOnClick`（创角确认，`analysis\il-UIStart-BtnPlayerOkOnClick.txt`，IL_07DD–0804）：
  `GetPropertyNodw(1,4).m_iMax += GetTalentValue(71)` → 转世神童档 100+20=**120**。
  另有 `AddTalentMaxValue(3/4, GetTalentValue(72/73))` 提升其余属性组上限。
- `AddPropertValue` 只把 m_iValue 钳制到现有 m_iMax，**不提升上限**——上限提升仅来自天赋。

> 用户修正记录：初版调研误判「轻功上限100 → q≤120 分支为死代码、原版最高 8.75」。
> 用户指出转世神童天赋下轻功可达 120，经上述证据链证实：**原版理论最高移速 = 5×(1+1) = 10**。

### 1.5 速度区间结论

| 量 | 值 |
|---|---|
| 最低（步行） | **5**（所有场景硬编码） |
| 最高（冲刺，轻功120+转世神童满按住） | **10** |
| 最高（普通上限100） | 8.75 |
| 轻功 ≤40 | 恒 5（无冲刺加成） |

### 1.6 改写安全性

- 速度参数（base/add/时长）**仅 Start() 写入**；`TalkStop`/`ResetNav`/`ReSetMoveDate` 等不触碰。
- 跳跃/OffMeshLink 用独立 `m_fJumpSpeed=8`；电影/对话/小游戏期间 Update 早退。
- 养成/战斗/标题场景无 `PlayerController.m_Instance`（战斗用 UnitTB_*）。
- 场景表（`analysis\vanilla-MapID.txt`）：M0000=大地图，M0001=洛阳城…；
  城镇等步行场景共用同一控制器 → **全步行场景生效**无需场景名判断。

## 2. 用户决策（2026-12-10 确认）

1. 两种互斥方式：**倍率**（0.5x\~3.0x 六档）与**上下限**。
2. 上下限语义 = **重映射 + 保留轻功缩放**：下限=步行，上限=冲刺封顶，轻功决定区间内落点。
3. 上下限区间 = 选项1（min 1\~15，max 5\~30），**步进 1**（用户批注「选项1，步进为1即可」）。
4. 生效范围 = **所有步行场景**。
5. 转世神童轻功上限 120（用户修正，已证实）→ 默认 max=10。

## 3. 公式

```
q = GetPropert(1,4)（每 tick 活读）
vanillaAdd(q) = (40 < q ≤ 120) ? (q−40)/80 : 0

倍率   ：base' = 5×mult          add' = vanillaAdd(q)
上下限 ：base' = min             add' = (max−min)/min × vanillaAdd(q)
```

- 倍率：速度 = 原版×mult（动画比值 now/base 不变）。
- 上下限：步行=min；冲刺(q) = min+(max−min)×vanillaAdd(q)；
  q=120→max，q=100→min+0.75(max−min)，q≤40→min。
- 默认（1.0x / 5 / 10）两模式均与原版逐点一致 → 零写入。
- 校验：min∈[1,15]、max∈[5,30] 钳制；max<min → max:=min（记日志）；
  mult 仅接受 6 个枚举值（TryParseMult）。

## 4. 架构（PhysicalTune 模板）

| 文件 | 职责 |
|---|---|
| `src\Payload\Bootstrap.cs` | 薄壳 → ModEntry.Run；Configure=Config.Load+Driver.Ensure；Tick=null |
| `src\Payload\Config.cs` | 键 mode/mult/speed.min/speed.max/log；归一；SetKey/RemoveKey（ConfigFile 原位改值保留注释） |
| `src\Payload\Driver.cs` | 常开 MonoBehaviour，0.5s 读 manager.txt 门控：启用→Apply；停用翻转→Restore 一次 |
| `src\Payload\Engine.cs` | 反射重写 base/add；base 变化按 ratio 同步 now/dec/move/agent.speed；Status/FieldRoundTrip |
| `src\Payload\Repl.cs` | speed 命令族 + selftest |
| `config.schema.txt` | F9 契约：mode/mult 枚举循环，min/max float ±1+比例条+输入框，各行重置按钮 |
| `tools\Test-Config.ps1` + `TestConfig.cs` | 离线契约（配置/公式/schema，34 项） |

**为什么不用门控 Tick**：公共 Runner 停用时挂起 TickHook 会冻结已改写的参数；
常开 Driver 保证停用瞬间写回原版（WindowScale/PhysicalTune 同款）。

**同步规则**（WriteTargets）：base 变化时 `ratio = base'/base`，
`now' = now×ratio`、`dec' = dec×ratio`、`move' = now'`、`agent.speed = now'`
（base≤0.01 兜底 now'=base'、dec'=0）；仅 add 变化（轻功升级）不需要同步，
原版下一帧 ramp 自然采用。目标==当前（eps=1e-3）零写入。

**自愈**：场景加载 Start() 重置后 ≤0.5s 重新应用；轻功中途变化自动跟随
（优于原版仅 Start 读一次）。

## 5. 边缘情况

| 情况 | 处理 |
|---|---|
| 标题/养成/战斗/小游戏 | m_Instance=null → 无操作 |
| 按住/回落中途改配 | now/dec 按 ratio 缩放，无跳变 |
| max<min | Load 归一 max:=min |
| 电影/对话（Update 早退） | 字段写入无害，恢复操作后生效 |
| 跳跃 | m_fJumpSpeed 独立，不受影响 |
| 高速副作用 | 动画过快（now/min）、NavMesh 转弯过冲；README 提示，不强制 |
| 反射目标缺失 | selftest FAIL + Errors.Record，Driver 异常守卫不影响其他 Mod |
| 队友/NPC | 仅主角控制器 |

## 6. 验证记录

### 6.1 离线（tools\Test-Config.ps1，2026-12-10）

**34 pass / 0 fail**：默认=原版、钳制、模式/倍率归一、max<min 修复、注释保留、
删键重置、原版窗口公式（q=0/40/41/100/120/121）、两模式目标值、默认恒等、
区间不变量网格、真实 schema 契约（5 字段/类型/范围/步进/Normalize）。

### 6.2 活体标题屏（pid 31568，mgr load MapSpeed 即时加载）

- `speed selftest`：5 PASS / 1 WARN（m_Instance=null 跳过字段往返，预期）/ 0 FAIL。
- 配置往返：mode=上下限 + min=8 + max=20 写入成功（注释保留）；
  mult=9x 拒绝；mode=乱写 拒绝；min=99→15、max=1→5 钳制；
  min=15+max=5 → max:=15 归一；reset all 删 3 键回默认。
- 门控：mgr disable → mod.log「gate: DISABLED - restore vanilla speed」；
  mgr enable →「gate: ENABLED - re-apply」；manager.txt 写入 MapSpeed|1|0。

### 6.3 回归三件套（2026-12-10 23:07）

- `Test-ModHealth.ps1`：**56 pass / 3 warn / 0 fail**。3 个 WARN 均预期：
  ① MapSpeed 经 mgr load 即时加载，native.txt 待下次 Steam 重启由 Shim 写入；
  ②③ ModManager 日志中 1 条探针 ERROR（调研期 `ilall` 嵌套类型名含 `<>` 非法路径字符，
  REPL 已知限制，非 Mod 缺陷）。
- 8 个 Mod 负载入口契约（TestPayloads）全过；MapSpeed 构建新鲜度通过；
  全部 Mod 活体 health/selftest 9 pass / 0 fail；游戏经 Steam 启动、资产加载失败 0。

### 6.4 活体步行场景（2026-12-10 23:09–23:11，用户读档进入 M0031，轻功 q=62）

 vanillaAdd(62)=0.275，原版步行 5 / 冲刺 6.375。

| 步骤 | 结果 |
|---|---|
| `speed selftest` | **6 pass / 0 warn / 0 fail**（含 m_fBaseSpeed 可写往返 5→5.5→5） |
| 默认恒等 | current base=5 add=0.275 == target，applied: YES，零写入 |
| 倍率 2.0x | base 5→**10**，now 5→10，dec 1.375→2.75（ratio 同步），agent.speed=10；满冲刺目标 **12.75**=6.375×2 |
| 上下限 min=8 max=20 | base=**8**，add=**0.413**=(12/8)×0.275，满冲刺 **11.3**=8+12×0.275；mult=2.0x 留档被忽略（互斥✓） |
| 门控停用 | ≤0.5s 还原 base=5 add=0.275 now=5 agent.speed=5；停用中 REPL 仍响应 |
| 门控启用 | ≤0.5s 重新应用 8/20 |
| **冲刺采样**（`analysis\live-dash-sample.txt`） | 按住左键 now 精确达 **11.3**（agent.speed 同步）；松开 dec=**3.3**=11.3−8，0.5s 回落至 8；全部中间值 ∈ [8,11.3] |
| reset all | 删 4 键回默认，current==target==原版（dec 按 ratio 同步 3.3→2.063） |
| `Get-ModLog -ErrorsOnly` | MapSpeed 零异常（其余 Mod 错误均为历史探针会话） |

- 场景加载自愈：用户 23:08:50 读档 Loading→M0031（QuickStart 日志佐证），Start() 重置后
  Driver 周期 Apply 恢复目标；与门控重启用同一代码路径（已实测 ≤0.5s）。
- F9 面板：schema 契约离线全过（5 字段/枚举循环/float ±1/重置按钮），渲染走 ModManager
  与 PhysicalTune 共用代码路径；用户可随时在 F9 → 移速调节 直接调参。
- 未实测项：转世神童 q=120 档（用户存档 q=62；公式与区间不变量已离线覆盖 q=120，
  活体公式逐点复刻 Start()，无分支差异）。