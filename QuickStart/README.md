# 快速开局（QuickStart）

跳过启动开场动画直达主菜单；新游戏（手动捏人 + 选难度后）自动快进序章与杜康开场，
并打通**杜康村仇霸教程战**，停在教程战之后继续正常游戏。另可选覆盖捏人界面的**圣堂之力**数量。

## 配置（`config.txt` / F9 管理器）

| 键 | 默认 | 作用 |
|---|---|---|
| `intro` | 1 | 跳过启动→主菜单之间的非交互演出（Logo 片、片头、健康忠告）。0 = 原版播放 |
| `quickstart` | 1 | 新游戏（`BtnPlayerOkOnClick` 之后）自动快进 `M0026` 说书人序章 → 杜康村 `M0005` → 打通仇霸教程战 `210038`。0 = 原版流程 |
| `temple` | 无键 | 捏人界面可用**圣堂之力绝对值**（固定 `0..10`）。**无此键 = 不覆盖**（原版）；有键 = 覆盖为键值。F9 整数行带**重置按钮**（删键还原真实值） |
| `log` | 1 | 详细日志（`logs\mod.log`） |

`intro`/`quickstart` 两开关互不影响；`temple` 独立于二者，只受 Mod 启用 + 键存在门控。
关掉对应开关即该功能完全不作。停用整个 Mod（F9）同样立即停手并还原圣堂之力。

## 圣堂之力覆盖（`temple`）

- **真实值来源**：`UIStart.ShowCreatePlayerBackground()` 从 `RoundManager.GetTemplePowerCount()`
  （周目存档，**随通关递增**）读出真实值，写入 `m_iTemplePowerCount`（总预算）与
  `m_iNowTemplePowerCount`（剩余可用），清锁后 `UpdateTemple()` + `RandomValue()`。
- **只覆盖 UI 临时字段**：Mod 进入捏人界面时取基线（= 原生刚读出的真实值），把两个计数覆盖为 `X`，
  调 `UpdateTemple()`（按剩余点数算属性随机上限 `m_iMax=剩余*10+30`、`MaxHp=剩余*100+800`、
  `MaxMp=剩余*100+400`，刷新 10 个图标）+ `RandomValue()`（重随属性）。
- **绝不写周目存档**：不触碰 `RoundManager` / `PlayerPrefs` / 存档 → **通关累加原逻辑零干预**。
  本次捏人用 `X` 点只影响这一次的随机属性上限；通关后计数照常 +1，下次进入重取递增后的真实值再覆盖。
- **锁定/解锁不干预**：玩家锁定属性组 −1、解锁 +1（原生），剩余 = `X` − 已锁数。
- **还原**（重置/删键/停用）：总量 ← 基线，剩余 ← 当前剩余 + (基线 − X)，**保留已锁定的组**；
  若已锁数 > 真实预算（把 X 调到比真实还小且锁超了）→ 回退原生初始化（清锁、总 = 剩 = 真实值）。
- **上限 10**：圣堂之力图标固定 10 个，故 `X` 护栏 `0..10`（下限 0 为游戏自身下限）。
- **每次进入重取基线**：离开捏人界面即清状态，反复进出 / 下一周目都自动跟随真实值。

## 机制（活体实证）

- **开场**：`Heluo.Wulin.UI.UIMovie` 状态机 `m_bBoycott`(忠告) → `m_bLogo`(Logo 片) → `m_bStart`(片头)；
  `m_iWatch = PlayerPrefs("Movie")`（首启强制看）。跳过 = 停片 + 清标志 + `StartMovieEnd()` 的
  BGM/PlayerPrefs 收束 + 显示 `UIStart`（主菜单）并隐藏 `UIMovie`。
- **新开局**：`UIStart.BtnPlayerOkOnClick` → `Game.LoadScene("M0026")`；随后是战斗前的电影段
  （说书人/十三大盗，组 `22610001→22610002→10500001→10500003→10500002`）。
- **直接跳过电影（不播放）**：用游戏自带的跳过通道——`MovieEventMap.bJump = true` +
  `StartCoroutine(MovieEventMap.JumpMovieFadeOut())`（即游戏里按 F2 跳过的同一逻辑）。
  跳过后 `M0026` 直接转场到 `M0005`（杜康村）并继续跳过村内开场，**电影一帧都不播**。
  注：游戏 `Update` 里的原版 F2 路径还要求 `GameGlobal.m_bCanJumpMovie`，但直接调协程可绕过该门控（日常手动跳过剧情/对话现已由 `HotkeyManager` 的 `Q` 键统一接管并增强）。
- **自动通关**：仇霸战 `BattleControl.iLastBattleID = 210038`（= `105003` 复用）时
  `BattleControl.EndBattle(0)` 判玩家胜；胜利结算把 `10500004` 写入 `PlayerStatus.m_EventList`，
  作为"教程已过"的终点，随后停手（战后史刚对话照常）。

## REPL（`qs ...`）

客户端：`Mods\QuickStart\tools\Send-Cmd.ps1 "qs status"`（包装公共 REPL 客户端，通道 `Mods\QuickStart\cmd.txt` → `logs\repl.txt`）。

```
qs status         - 解析/阶段/开关/当前场景/终点事件 + 圣堂之力状态
qs intro          - 复位并在下一帧重新跳过开场
qs fire           - 手动强制开始快速开局驱动
qs reset          - 复位驱动状态（不动游戏）
qs temple <0..10> - 捏人界面圣堂之力绝对值覆盖（无键=原版）
qs temple reset   - 删键还原真实值（通关累加不受影响）
qs temple status  - 圣堂之力基线/当前/锁定数
qs reload         - 重读 config.txt
qs selftest       - 反射契约自检（含圣堂之力）
```

## 构建 / 启用

```
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-payload.ps1 -Mod QuickStart
```

`Mods\mods.txt` 已含：`QuickStart|QuickStart\payload\QuickStart.dll|QuickStart`。
