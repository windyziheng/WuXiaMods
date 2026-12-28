# QuickBattle（快速战斗）

为《侠客风云传》v1.0.3.1 战斗场景提供安全可控的**一键直接战胜 / 直接战败**快捷键：严格沿用游戏原版战斗结束链路，触发前弹出水墨圆角二次确认窗口，并支持在 F9 Mod 管理器中随时修改快捷键与各项开关。

## 核心特性

- **快捷键默认零冲突且可修改**：默认 **`F6` 直接战胜**、**`F7` 直接战败**；已接入核心模块 `HotkeyManager`（**F11**），注册为 `quickbattle.win` / `quickbattle.lose`，支持任意单键或 `Ctrl`/`Alt`/`Shift` 组合键、解绑禁用及全局冲突自动 1 对 1 原子互换。
- **水墨圆角二次确认弹窗**：青玉金（战胜）与朱红警示（战败）视觉清晰区分，实时显示当前回合数与我方/敌方存活人数，支持鼠标点击、`Enter` 确认与 `ESC`/右键/点击空白取消，弹出时自动拦截底层六角格鼠标射线，零误触。
- **100% 原版结算链路**：复刻 `BattleControl.ScheduleEndGame`（置 `UnitControl.bBattleOver` / `iWinFaction` → 调 `GameControlTB.BattleEnded(vicFactionID)`），完整触发战后胜负 BGM、战后剧情脚本、原版胜负结算界面、胜/败奖励与原场景返回。
- **动作排队与全场景门控**：仅在战斗进行中生效，自动屏蔽非战斗、布阵阶段、战中对话、战斗道具背包、已结算与 F9 管理器开启状态；若确认瞬间正处于攻击/移动动画中（`actionInProgress`），自动顺延至当前动作完成的首帧安全触发，杜绝协程卡死。
- **F9 热停用零残留**：停用后即刻关闭弹窗与可选角标并停止监听快捷键。

## 构建与调试

```powershell
# 编译负载
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickBattle\build.ps1

# REPL 调试命令
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickBattle\tools\Send-Cmd.ps1 "qb status"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickBattle\tools\Send-Cmd.ps1 "qb preview win"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickBattle\tools\Send-Cmd.ps1 "qb key win F6"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickBattle\tools\Send-Cmd.ps1 "qb selftest"
```
