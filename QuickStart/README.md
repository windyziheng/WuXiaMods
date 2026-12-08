# 快速开局（QuickStart）

跳过启动开场动画直达主菜单；新游戏（手动捏人 + 选难度后）自动快进序章与杜康开场，
并打通**杜康村仇霸教程战**，停在教程战之后继续正常游戏。

## 两个独立开关（`config.txt` / F9 管理器）

| 键 | 默认 | 作用 |
|---|---|---|
| `intro` | 1 | 跳过启动→主菜单之间的非交互演出（Logo 片、片头、健康忠告）。0 = 原版播放 |
| `quickstart` | 1 | 新游戏（`BtnPlayerOkOnClick` 之后）自动快进 `M0026` 说书人序章 → 杜康村 `M0005` → 打通仇霸教程战 `210038`。0 = 原版流程 |
| `log` | 1 | 详细日志（`logs\mod.log`） |

两个开关互不影响；关掉对应开关即该功能完全不作。停用整个 Mod（F9）同样立即停手。

## 机制（活体实证）

- **开场**：`Heluo.Wulin.UI.UIMovie` 状态机 `m_bBoycott`(忠告) → `m_bLogo`(Logo 片) → `m_bStart`(片头)；
  `m_iWatch = PlayerPrefs("Movie")`（首启强制看）。跳过 = 停片 + 清标志 + `StartMovieEnd()` 的
  BGM/PlayerPrefs 收束 + 显示 `UIStart`（主菜单）并隐藏 `UIMovie`。
- **新开局**：`UIStart.BtnPlayerOkOnClick` → `Game.LoadScene("M0026")`；随后是战斗前的电影段
  （说书人/十三大盗，组 `22610001→22610002→10500001→10500003→10500002`）。
- **直接跳过电影（不播放）**：用游戏自带的跳过通道——`MovieEventMap.bJump = true` +
  `StartCoroutine(MovieEventMap.JumpMovieFadeOut())`（即游戏里按 F2 跳过的同一逻辑）。
  跳过后 `M0026` 直接转场到 `M0005`（杜康村）并继续跳过村内开场，**电影一帧都不播**。
  注：游戏 `Update` 里的 F2 路径还要求 `GameGlobal.m_bCanJumpMovie`，但直接调协程可绕过该门控。
- **自动通关**：仇霸战 `BattleControl.iLastBattleID = 210038`（= `105003` 复用）时
  `BattleControl.EndBattle(0)` 判玩家胜；胜利结算把 `10500004` 写入 `PlayerStatus.m_EventList`，
  作为"教程已过"的终点，随后停手（战后史刚对话照常）。

## REPL（`qs ...`）

```
qs status    - 解析/阶段/开关/当前场景/终点事件
qs intro     - 复位并在下一帧重新跳过开场
qs fire      - 手动强制开始快速开局驱动
qs reset     - 复位驱动状态（不动游戏）
qs reload    - 重读 config.txt
qs selftest  - 反射契约自检
```

## 构建 / 启用

```
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\build-payload.ps1 -Mod QuickStart
```

`Mods\mods.txt` 已含：`QuickStart|QuickStart\payload\QuickStart.dll|QuickStart`。
