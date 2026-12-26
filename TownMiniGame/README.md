# TownMiniGame（城镇小游戏）

## 功能概览

1. **四城铁匠铺 / 药铺打铁炼丹入口（默认关闭）**
   - 仅当存档**养成模式已解锁**对应技艺（打铁 `40006` / 炼丹 `40005`）且 Mod 已开启时生效。
   - 覆盖场景与店铺：
     - **杜康村（`M0005`）**：铁匠老板（打铁）、李郎中（炼丹）
     - **洛阳（`M0001`）**：铁匠老板（含铜矿任务线）、药铺老板
     - **杭州（`M0013`）**：徐铁匠、药店老板
     - **成都（`M0019`）**：铁匠老板、药铺老板
   - **独立收费与耗时**（F9 Mod 管理器可调，打铁/炼丹分开配置）：
     - 打铁默认：`15` 分钟、`1000` 钱
     - 炼丹默认：`20` 分钟、`500` 钱
   - **金钱不足拦截**：对话点击入口时若身上金钱不足，直接关闭对话并弹出提示，不进入小游戏也不扣费。
   - **零成本取消**：进入炉灶界面后若未选配方直接关闭退出，**不消耗金钱也不消耗城镇时间**；仅实际选定配方开炉后，才在结算退出时扣除金钱并推进城镇时辰。
   - **与 AutoMiniGame 联动**：支持与小游戏自动化 Mod 协同自动完成消消乐炉灶。

2. **大地图小游戏耗时调节**
   - 在 F9 Mod 管理器启用「自定义大地图小游戏耗时」后，可分别设置大地图 **挖矿（Mining）、采药（Herbs）、打猎（Hunt）、钓鱼（Fish）** 的城镇时间消耗（分钟，滑条步进 1 分钟）。
   - 默认值与原版实测保持一致：**挖矿 `18` 分钟（`0.3h`）、采药 `30` 分钟（`0.5h`）、打猎 `18` 分钟（`0.3h`）、钓鱼 `12` 分钟（`0.2h`）**。
   - 关闭开关或停用本 Mod 后即时恢复各场景原版 `SmallGame.m_fAddTime` 设定，零残留。

## 构建与调试

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\TownMiniGame\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\TownMiniGame\tools\Send-Cmd.ps1 "craft status"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\TownMiniGame\tools\Send-Cmd.ps1 "craft check"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\TownMiniGame\tools\Send-Cmd.ps1 "craft time"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\TownMiniGame\tools\Send-Cmd.ps1 "craft selftest"
```
