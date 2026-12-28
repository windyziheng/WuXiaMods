# QuickSave 快速存档 / 快速读档

快捷键一键存档、一键读档，**不弹原版存读档界面、无覆盖确认**，键位可在 F9 管理器里改（即时生效）。

- 默认 **F5 = 快速存档**，**F8 = 快速读档**，写入**专用快速槽位（默认第 20 槽，可配 1..20）**。
- 无头直调游戏自身存读档代码（`UISaveLoad.SaveData/LoadData`），经 Steam 云存储写盘，云同步天然一致。
- 战斗 / 电影 / 对话 / 小游戏 / 回合切换 / 结局 / 加载中 / 任何模态界面（含 F9 面板）打开时**安全禁用**，与原版 Esc 菜单同一门控。
- 标题界面允许快速读档（可关）；标题界面禁止存档。
- 屏幕提示（绿色成功 / 红色失败 / 灰色信息，约 2 秒）；详细日志可关。
- F9 管理器停用本 Mod → 快捷键立即停手（本 Mod 不改游戏数值，无需还原态）。

> ⚠️ **覆盖语义**：快速存档 = 无确认直接覆盖所选槽位。默认第 20 槽（最后一槽）以避开常用槽；
> 该槽在原版存档界面仍可见、可管理。**首次 F5 会覆盖槽内旧档**，请把快速槽位设到你不在乎的槽。

## 用法

命令行经 `Mods\QuickSave\tools\Send-Cmd.ps1 "qsl status"`（包装公共 REPL 客户端，通道 `Mods\QuickSave\cmd.txt` → `logs\repl.txt`）；下表为等价操作：

| 操作 | 方式 |
|---|---|
| 快速存档 | 游戏内按 **F5**（默认） |
| 快速读档 | 游戏内或标题按 **F8**（默认） |
| 改键 / 改槽位 | **F11** 快捷键管理（从 F9 配置页亦可一键跳转）录入任意单键或组合键；**F9** → 快速存档 → −/+ 改槽位（即时生效） |
| 命令行改键 | `qsl key <save\|load> <键名\|None\|reset>` |
| 命令行改槽 | `qsl slot <1..20> \| reset` |
| 状态 / 自检 | `qsl status` / `qsl selftest` |
| 手动触发 | `qsl save` / `qsl load`（走同一门控） |

快捷键已统一接入核心模块 `HotkeyManager`（**F11**），通过 `HotkeyClient.RegisterAction` 注册 `quicksave.save`（默认 `F5`）与 `quicksave.load`（默认 `F8`）：支持录入任意单键或 `Ctrl`/`Alt`/`Shift` 组合键，全局防冲突并自动 1 对 1 原子互换（保留键 `Esc` 不可占用）。

## 配置（`config.txt`，F9 可视化编辑）

| 键 | 类型 | 默认 | 说明 |
|---|---|---|---|
| `savekey` | hotkey | `quicksave.save`（默认 `F5`） | 跳转 F11 修改快速存档快捷键 |
| `loadkey` | hotkey | `quicksave.load`（默认 `F8`） | 跳转 F11 修改快速读档快捷键 |
| `slot` | int | 20 | 快速槽位 1..20（对应 Save0..19.Save） |
| `titleload` | bool | 1 | 标题界面允许快速读档 |
| `toast` | bool | 1 | 屏幕提示 |
| `log` | bool | 1 | 详细日志 |

## 机制与证据

调用契约经 **Phase 0 活体往返实证**（标题读档 → 养成存档 → 读档还原，零异常），
全文见 [analysis/phase0-findings.txt](analysis/phase0-findings.txt) 与同目录 `il-*.txt`：

- **存档** = 反射置 `UISaveLoad.m_iIndex = 槽位-1` → `SaveData()`。
  该方法不依赖表单激活/`m_iOpenType`、无确认弹窗：更新 `PlayerStatus.m_ManuallySaveTitleList[m_iIndex]`
  元数据 → `SetSaveData()` 刷新标签（对非激活控件安全）→ `SteamRemoteStorage.FileWrite` 双文件
  （`SaveTitle.SaveTitle` + `Save{N}.Save`）。IL：[il-UISaveLoad-SaveData.txt](analysis/il-UISaveLoad-SaveData.txt)。
- **读档** = 置 `m_iIndex` → `LoadData()`。内建 `FileExists` 空槽守卫（不存在仅 Log 返回）；
  还原 PlayerStatus/GameGlobal/NPC 全量状态 → `PlayerStatus.m_bLoad=true`（豁免养成下一次自动档）→
  `Game.LoadScene(m_strSceneName)`。不激活任何表单。IL：[il-UISaveLoad-LoadData.txt](analysis/il-UISaveLoad-LoadData.txt)。
- **门控**沿用原版 Esc 菜单旗标集（`GameGlobal` 静态 bool：Movie/Battle/PlayerTalk/PlayingSmallGame/
  ChangeDevelopRound/UIEnd/CFormOpen/UIStart），另加 `Game.IsLoading()` 与读档进行中互斥。
  `LoadScene` 期间 `m_bCFormOpen=true`，`ToLoadScene` 完成分支清零（IL 实证），门控不会卡死。
- **加载完成信号** = `Game.IsLoading()`（SceneName 非空）转 false + 0.6s 稳定帧；30s 超时守卫强制复位。
  防御性收尾：仅当 `cFormSaveLoad/Group` 可见时调 `BtnCloseOnClick`（无头路径恒不触发）。
- **落盘校验**：存档后核对 Steam 存档目录中 `Save{N}.Save` 与 `SaveTitle.SaveTitle` 的 mtime
  （目录解析：注册表 SteamPath + `steam_autocloud.vdf` accountid + `SteamAPI.GetAppId()`，回退扫描 userdata）。
  未检测到落盘 → 红色"存档可能失败"提示；目录未解析 → 存档提示"未校验"、读档失败安全拒绝。
- **槽位卫生**：调用前后保存/恢复 `m_iIndex`，不污染原版存档界面选中态。

### 验收记录（2026-12-10，v1.0.3.1 活体）

- `qsl selftest` 10/10 PASS（反射契约/旗标/槽列表=20/键解析/目录解析）。
- **启动加载路径**：经 Steam 重启后清单自举 QuickSave（native.txt status=8 SUCCESS）。
- REPL 与真实按键 F5/F8 存读档往返：状态精确还原（year/month/money），落盘 mtime 校验通过，
  提示截图见本地 `shots/accept-save.png`、`shots/accept-loading.png`、`shots/final-save.png`（不入库）。
- **标题界面**：F5 被拒"标题界面无法存档"；F8 快速读档成功进入养成（titleload=1）。
- 改键热重载：`qsl key save F7` 后 F7 即存、F5 失效；reset 回 F5。
- 冲突（save==load）两键失效 + WARN；F9 面板打开时 F5 被拒"请先关闭当前界面(Esc)"；
  `mgr disable` 停手、`mgr enable` 恢复。
- 回归三件套：Test-ModHealth 51 pass / 0 fail（QuickSave 全绿）；7 个 Mod 活体 selftest 均 9/9；
  QuickSave 无异常记录。
- 已知环境备注：验收期间个别按键注入偶发不达（本机后台弹窗抢焦点所致，非 Mod 逻辑问题；
  每次按键前重新聚焦即稳定）。如你的环境某候选键无效，换候选键即可。

## 构建

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\QuickSave\build.ps1
# 经 Steam 重启游戏生效（清单 mods.txt 已含 QuickSave 行）
```

## 排障

| 现象 | 处理 |
|---|---|
| 按键无反应 | `qsl status` 看门控旗标与键位冲突；F9 确认 Mod 已启用；游戏窗口需在前台 |
| "存档可能失败" | 看 `qsl status` 存档目录是否解析；检查 Steam 云同步/磁盘 |
| "快速存档为空" | 该槽还没存过档，先 F5 |
| 标题 F8 无反应 | `titleload=0` 时禁用；或槽位为空 |
| 想找回被覆盖的槽 | Steam 云存档历史（Steam 客户端 → 属性 → 云存档）或本地备份 |
