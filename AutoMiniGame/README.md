# AutoMiniGame · 侠客风云传小游戏自动收益

在 `Mods\AutoMiniGame\` 下的小游戏自动化 Mod。**不修改 `Assembly-CSharp.dll`、不修改存档、不替换任何游戏资源**；
全部自动化逻辑以托管插件方式运行在游戏自己的 Mono 域里，原生入口由**编译器工具链**产出（无手写机器码）。

**公共能力（入口链/入口分支/Runner/REPL/构建管线/通用文档）全部在 `Mods\Common`**，
本目录只有小游戏自动化自己的逻辑。安装纪律（只增不毁、官方通道、编译器产出、经 Steam 启动）见 `Mods\Common\README.md`。

## 功能与实测

九类小游戏（打铁/炼丹共用一套界面）。**涉及玩家决策的环节一律等玩家先操作**，Mod 只负责其后的执行：

| 小游戏 | 实现方式 | 玩家需先做 |
|---|---|---|
| 挖矿 Mining | 等地鼠升到顶点（`mFactor≥0.48`）再点中 `m_iAnswer` 正确矿位 | 无（界面出现即接管） |
| 采药 Herbs | 选剩余最多的药材建目标→点同类配对；**全部挖完立即结算，没挖完不提前结束**；加速支持 `20/10/5秒` 与 `一键全挖`（瞬间翻开全部 50 点并经原生 `RewardNodeCheck` + `EndGame` 拿满最高奖励） | 无 |
| 开宝箱 TreasureBox | 借合法宝箱开局，前 9 格归一后交游戏 `CheckEnd/SetEnd` 判胜 | 无 |
| 打猎 Hunt | `伤害=弓攻击+猎技×0.1`，一只猎物需 `ceil(HP/伤害)` 箭，每箭耗真实箭矢(100051)；优先最少箭目标、等升到一半再射；封顶 4000，箭耗尽由游戏结束 | **点弓开局** |
| 钓鱼 Fish | 等级档位→钓点概率→`m_aiFishID`→鱼饵校验；每条耗 1 鱼饵，用完自动换饵 | 到钓点（养成菜单进入则按河道类型回退） |
| 打铁/炼丹 Blacksmith/Alchemy | 棋盘感知选向+方向轮换（绝不连续重复；固定序列仅作兜底），**首次合成即停手**交游戏 `SetEnd(true)` 发奖 | **点配方**（此时扣材料） |
| 厨艺 Cooking | 每道菜盐/味精/辣椒补到 `m_iMaxX`，交游戏 `CookingCompleteCheck()` 判完成 | **点开始** |
| 花卉 Flower | 逐次挑值为 1 的正确养护事件（水/虫/肥/歌），次数耗尽交 `EndGame()` 发花礼 | **选花卡** |
| 拼图 Puzzle | 读 `PuzzleAnswer.m_iAnswerID` 把两盘 24 块摆成正确块，交游戏 `ClickEnd()` 判赢；多轮（`m_iIndex` 9→12）逐轮解 | 无（养成模式自动点"确定"开局） |
| 针灸提示 Acupuncture | 养成模式只把正确穴位指示点染绿（**纯视觉提示，绝不代点击**） | 无（仅提示） |
| **挖矿/打猎/采药加速** | 局内推进 `Time.timeScale` 把整局实时耗时压到 20/10/5 秒（挖矿/采药同步 `UITweener.ignoreTimeScale`，否则动画仍按真实时间跑→产出缩水）；采药另支持 `一键全挖` 档（瞬间挖开全部 50 点拿满 25 对最高奖）；`SpeedGuard` 常驻守卫在停用/暂停时还原 | 无（默认关闭） |

> 结算面板统一在出现后 **3 秒**自动关闭（`autoclose=1`），且**每个界面实例只关一次**；
> 玩家自己提前关闭则取消延时、不再重复点击（`CloseGate`，按实例绑定生命周期）。
> 收益与正常完美一局相当，不会无限刷：打猎封顶、钓鱼单轮一次、宝箱每次打开只判一次、打铁首次合成即停。

## 工作原理

注入链与入口分支是**公共机制**（清单 `Mods\mods.txt` 驱动，一份入口服务所有 Mod），
见 `Mods\Common\README.md` 与 `Mods\Common\docs\architecture.md`。本 Mod 的部分：

```
Shim.dll（公共入口）→ Mods\AutoMiniGame\payload\Payload.dll
  └→ Payload.Bootstrap.Run()（薄壳）→ 公共 ModEntry/Runner
       ├→ AutoPlay.Tick()   检测小游戏界面并按配置接管（9 类驱动，含拼图，本 Mod 逻辑）
       └→ REPL：本 Mod 命令表（auto/speed/mock/bag/books）+ 公共 ReplCore
```

状态：链 → `Mods\Common\logs\native.txt`；本 Mod → `logs\native.txt`（8 = 成功）。

## 安装 / 构建 / 卸载

```powershell
# 构建本 Mod 负载 + 共用入口（包装 Common 管线；入口通常无需重建）
powershell -NoProfile -ExecutionPolicy Bypass -File "Mods\AutoMiniGame\build-all.ps1"
# 仅构建不安装
powershell -NoProfile -ExecutionPolicy Bypass -File "Mods\AutoMiniGame\build-all.ps1" -NoInstall
# 精确卸载共用入口：还原原版 Mod.dll，仅移除我们新增的文件
powershell -NoProfile -ExecutionPolicy Bypass -File "Mods\AutoMiniGame\build-all.ps1" -Uninstall
# 查看安装状态与哈希（等价于 Common\build-entry.ps1 -Verify）
powershell -NoProfile -ExecutionPolicy Bypass -File "Mods\AutoMiniGame\build-all.ps1" -Verify
```

**构建/安装后，请在 Steam 里完全退出游戏再重新启动**，然后看 `logs\native.txt`（`status=8` 即成功）。
脚本不会替你启动或结束游戏（直接启动会 `Steamworks is not initialized` 闪退）。
只重建本 Mod 负载：`Mods\Common\build-payload.ps1 -Mod AutoMiniGame`。

## 配置

`Mods\AutoMiniGame\config.txt`：

```ini
enabled=1        # 总开关

# ---- 有子选项的小游戏（子选项紧随其后）----
mining=1                # 挖矿
mining_speed_enabled=0  # 挖矿加速开关（0=关闭，1=开启；仅 mining=1 时生效）
mining_duration=原版    # 挖矿加速时长（原版 / 20秒 / 10秒 / 5秒；原版约 60~72 秒）
hunt=1                  # 打猎
hunt_speed_enabled=0    # 打猎加速开关（0=关闭，1=开启；仅 hunt=1 时生效）
hunt_duration=原版      # 打猎加速时长（原版 / 20秒 / 10秒 / 5秒；原版 90 秒）
hunt_point_cap=4000     # 打猎分数封顶（未到顶则由游戏自身计时结束）
fish=1                  # 钓鱼
fish_amount=10          # 钓鱼每局结算条数（每条消耗 1 个鱼饵）
acupuncture=1           # 针灸正确穴位绿色提示（纯视觉、不代点击）
acupuncture_color=00FF00  # 针灸提示颜色
herbs=1                 # 采药
herbs_speed_enabled=0   # 采药加速开关（0=关闭，1=开启；仅 herbs=1 时生效）
herbs_duration=原版     # 采药加速模式（原版 / 20秒 / 10秒 / 5秒 / 一键全挖）

# ---- 其它小游戏（无子选项）----
treasure=1       # 开宝箱
alchemy=1        # 打铁 / 炼丹（同一个 UIAlchemy）
cooking=1        # 厨艺
flower=1         # 花卉
puzzle=1         # 拼图（忘忧谷-丹青）

# ---- 通用 ----
autoclose=1      # 结算面板出现后 3 秒自动关闭
log=1            # 详细日志
debug_hunt_autostart=0  # 调试：打猎自动开局（正常游玩保持 0）
```

另支持公共 `mode.txt` 入口分支（log/types/runner，见 Common 文档）。

## 日志与调试

| 路径 | 内容 |
|---|---|
| `logs\native.txt` | 本 Mod 负载加载进度（8 字节：步骤号+调用次数，8=正常） |
| `logs\mod.log` | 运行日志（配置、接管、错误） |
| `logs\repl.txt` | 游戏内 REPL 返回 |
| `shots\` | 调试截图 |

游戏内 REPL：`tools\Send-Cmd.ps1 "命令"`（包装公共客户端；通道 `cmd.txt` → `logs\repl.txt`）。
公共命令（scene/ui/fields/get/set/call/il/shot/tree/…）见 `Mods\Common\docs\repl.md`；本 Mod 专属：

| 命令 | 作用 |
|---|---|
| `auto mining\|herbs\|hunt\|fish\|treasure\|alchemy\|cooking\|flower\|puzzle\|acupuncture\|all on\|off\|status` | 手动开关（`puzzle` 与 `acupuncture` 同在此表） |
| `speed [status\|on\|off\|reset\|mining <on\|off\|原版\|20\|10\|5>\|hunt <on\|off\|原版\|20\|10\|5>\|herbs <on\|off\|原版\|20\|10\|5\|一键全挖>]` | 挖矿/打猎/采药各自加速开关、即时切档与采药一键全挖 |
| `mock hunt\|flower\|alchemy [配方序号]\|cooking\|herbs\|mining` | 仅测试：模拟玩家前置选择，触发对应驱动（正常游玩仍等玩家） |
| `bag [limit]` / `books [limit] [filter]` | 背包 / 能力书列表 |
| `call Game LoadScene Mining` | 直接打开小游戏（仅测试；正式游玩请走游戏内入口） |

日志分析与验证（公共）：`Mods\Common\tools\Get-ModLog.ps1`（错误过滤/实时跟踪）、
`Test-ModHealth.ps1`（一键体检）；游戏内 `health` / `errors` / `selftest` 命令。
异常含堆栈持久化在 `logs\errors.log`。

## 目录结构（只剩本 Mod 自己的东西）

```
Mods\AutoMiniGame\
  config.txt / mode.txt   运行配置 / 入口分支
  build-all.ps1           包装 Common 构建管线（负载+共用入口）
  payload\Payload.dll     托管负载（公共 src + 本 Mod src 编译产物）
  src\Payload\            Bootstrap(薄壳)/AutoPlay/SpeedControl(挖矿打猎采药加速+常驻还原守卫)/9 类驱动/AcupunctureHint(针灸提示)/AutoPuzzle(拼图)/CloseGate/Commands(专属命令)
                          （MiniGameUtil 助手类在 AutoHerbs.cs 内）
  tools\Send-Cmd.ps1      包装公共 REPL 客户端
  ..\Common\docs\intel\minigames.md   小游戏机制资料（公共情报库）
  legacy\                 已弃用的手写 PE/解密实验（仅存档）
  logs\ shots\ analysis\  运行日志、截图与分析导出
```

公共入口源码/工具/备份/构建产物在 `Mods\Common\`（builder/tools/backup/build）。

## 参考

- 公共架构与排查：`Mods\Common\docs\architecture.md`、`Mods\Common\docs\troubleshooting.md`。
- 安装纪律与官方数据通道范式：`ALI213-Tales.of.Wuxia.jylzz.v3.0.mod`（纯数据覆盖、只增不毁、版本对应）。
- 本 Mod 的逆向资料与已验证事实：`Common\docs\intel\minigames.md`。
