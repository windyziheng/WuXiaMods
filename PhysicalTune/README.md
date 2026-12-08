# PhysicalTune 体力调节

**按大类统一调整**《侠客风云传》养成模式各行动的体力消耗：固定范围 **0..10**（边界不可改），
F9 管理器里每个大类一个调整项 + **重置按钮**，改完即时生效；停用本 Mod 自动还原原版数值。
无倍率、无全局调整、不细分到单个行动。**商店保持 0 消耗，不参与调整。**

## 原理（逆向实证）

养成界面 `Heluo.Wulin.UI.UIDevelop` 的每个行动按钮点击时都走同一条数据链：

```
Game.DevelopBtnData.GetDevelopBtnDataNode(btnID) → DevelopBtnDataNode
PhysicalCheck(node.m_iPhy)   体力门槛（不够则弹"体力不足"）
SetBtnEventValue()           m_iPhyType==0 → m_iPhysical -= node.m_iPhy（实际扣减）
```

生产类行动在小游戏结束回到养成时，经 `SetInitialState` 用 `PlayerStatus.m_iSmallGameBtnID`
查**同一个节点**再走 `SetBtnEventValue` 扣减。门槛与扣减共用数据表节点字段 `m_iPhy`
（`TextFiles\DevelopBtnData.txt` 的 `iPhy` 列）→ 按大类改写该类节点的 `m_iPhy` 即可一致调整消耗，
无需 IL hook，不碰游戏文件、不碰存档；重置/停用按缓存原值逐一还原。
IL 证据与行号见 [docs/design.md](docs/design.md)。

## 覆盖的大类（8 项）

| 分类键 | 大类 | 包含行动 | 原版消耗 |
|---|---|---|---|
| `daza` | 打杂 | 打扫/挑水/砍柴/洗衣/泡茶/磨墨 | 2 |
| `basic` | 基本功 | 眼功/耳功/软功/硬功/轻功/内功 | 5 |
| `wander` | 闲逛 | 逍遥谷/森林/湖畔/忘忧谷/城镇/市集/酒馆/茶馆/格斗场 | 6 |
| `output` | 生产 | 挖矿/打猎/钓鱼/采药/炼丹/打铁/捉毒/下厨/花卉 | 3 |
| `art` | 技艺（忘忧谷） | 乐理/棋艺/毒术/医术/绘画/书法/酒艺/花卉 | 3 |
| `neigong` | 内功 | 逍遥心法/日月神功/东方宝典/残花宝鉴/河洛苍龙录/金雁功/虎啸功/五毒赤焰功/禅宗莲华功/小无相功/北冥神功/洗髓经/凌波微步/九阳神功 | 5 |
| `routine` | 武艺 | 拳掌/指爪/腿法/剑法/刀法/棍法/短柄/暗器/琴功/双武 | 5 |
| `relay` | 驿站 | 传书/送礼（实际消耗；原版结算硬编码 −4，Mod 在结算帧补偿使实际消耗=设定值） | 4 |

不参与：商店（固定 0）、休息（原版固定 +10 恢复）、纯菜单按钮（无消耗）。
数据 Mod 新增的内功行自动归入内功类统一调整。

## 安装

已随套件注册（`mods.txt` / `manager.txt`）。单独构建：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-payload.ps1 -Mod PhysicalTune
```

经 Steam 重启游戏后生效。默认无任何覆盖 = 原版消耗。

## 使用

### F9 管理器（推荐）

设置 → Mod 管理器 → PhysicalTune → 配置：8 个大类逐项列出，
每类 **−/+ 调整（0..10）**，右侧 **重置** 按钮删除该类覆盖、还原数据表当前值。
改完即时生效；**停用本 Mod 即还原全部原版消耗**。

### REPL 命令（`phy ...`）

```powershell
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy status"          # 状态 + 当前分类覆盖
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy list"            # 全部行动：原值/当前/目标
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy list 内功"       # 按分类/名称过滤
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy set neigong 3"   # 全部内功消耗改为 3
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy set 打杂 0"      # 打杂不耗体力（中文可用）
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy reset neigong"   # 重置内功类
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy reset all"       # 全部重置
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy dev"             # 养成界面实时体力（验证扣减）
Mods\PhysicalTune\tools\Send-Cmd.ps1 "phy selftest"        # 自检
```

`phy set/reset` 与 F9 按类调整/重置等价（都写 `config.txt` 的 `cost.<分类>` 键并热重载），重启后保持。

## 边界与共存

- **固定钳制 0..10**：配置/REPL/管理器三处一致；体力上限即 10，消耗 10 = 满体力才能做一次。
- **驿站实际消耗**：原版门槛 3、结算硬编码 −4（不对称）。本 Mod 的驿站项表示**实际消耗**（默认 4）：
  设定 X 时门槛节点同步为 X，并在结算帧（驿站面板关闭+体力恰 −4）补偿 +(4−X)，实际消耗恒等于 X；
  重置后恢复原版门槛 3/消耗 4。
- **与数据 Mod 共存**：以内存当前值为基线（数据表热重载后自动重新基线）；重置/停用只还原到
  "本 Mod 介入前"的值，不覆盖数据 Mod 的效果。
- **原版硬编码不改**：休息 +10、体力上限 10（`SetPhysical` 钳制）。

## 验证

- 离线：`tools\Test-Config.ps1`（20 项配置契约）+ `Common\build\TestPayloads.exe`（入口契约）。
- 活体：`phy selftest` + `phy list` + 实际点击行动对比 `phy dev` 前后体力；F9 停用后当前==原值。
  取证：`analysis\vanilla-costs.txt`（原版全表）、`analysis\il-*.txt`。

## 文档

- [设计、IL 证据与验证记录](docs/design.md)
