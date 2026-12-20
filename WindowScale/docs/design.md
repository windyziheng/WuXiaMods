# WindowScale 设计说明

> 目标：游戏**非全屏（窗口化）**时，窗口能像普通 Windows 窗口一样**用鼠标拖动拉伸**到任意大小
> （不超出显示器/支持分辨率范围），**实时缩放**；游戏画面按**游戏自身 16:9** **缩放居中、完整显示**，其余区域**置黑**。
> **无玩法配置项**：比例取游戏 `UIRoot` 设计分辨率（不开放调节），启用即支持鼠标拖拽；
> 在 **Mod 管理器**中启用/停用即可开关（停用精确还原），无独立面板。

## 1. 运行期事实（均经 REPL 实测 / IL 反汇编确认）

| 事实 | 证据 |
|---|---|
| Unity 4.6.9f1 + NGUI；UI 相机 ortho、depth=1、clearFlags=Depth、cullingMask=1(layer0) | `dump Camera` / `ws cams` |
| 游戏分辨率下拉框 = `Screen.resolutions` 去重（`WxH`） | `il UISystem Start` |
| 应用分辨率 = `Screen.SetResolution(res.width,res.height,fullscreen)` | `il UISystem SetGameSetting` |
| 本机支持范围（示例）W 1176..2560、H 664..1440（7 模式） | `ws range` |
| `UIRoot` = Constrained(1920x1080, fit both, minH1080 maxH1536) | `fields UIRoot` |
| `UIRoot.Update` 设 `localScale = 2/activeHeight` | `il UIRoot Update` |
| `fitWidth=false,fitHeight=true` → FitHeight → `activeHeight==manualHeight` 恒定 | `il UIRoot get_activeHeight/get_constraint` + 实测 |
| **Unity 跟随窗口客户区尺寸变化**（SetWindowPos 改窗口 → Screen.width/height 同步更新） | 实测：窗口 1400x900 → Screen 1394x871，letterbox 自适应 |
| `Process.MainWindowHandle` 在本 Unity 进程为 0 → 用 EnumWindows 按 PID 找窗口 | 实测 |

## 2. 方案

### 2.1 鼠标拖动拉伸（主要交互，标准 Windows 能力）
- Unity 4.6 窗口默认固定边框（无 `WS_THICKFRAME`），不能拖动。
- `Native.EnableResize`：`GetWindowLong(GWL_STYLE)` 保存原样式 → 置 `WS_THICKFRAME|WS_MAXIMIZEBOX`
  → `SetWindowPos(SWP_FRAMECHANGED)` 刷新边框。OS 即提供标准拉伸光标与拖动缩放。
- 拖动时 OS 改窗口尺寸，Unity 跟随客户区尺寸（已实测），`Engine.Tick` 每帧按当前 Screen 尺寸铺 letterbox → 实时缩放。
- **关键坑**：Unity 在启动初始化窗口及每次 `SetResolution` 时会**重置窗口样式**，抹掉 `WS_THICKFRAME`。
  因此 `EnsureDragResize` 每帧用 `Native.IsResizable` 复查，丢失即重设（`ws style` 可在进程内正确位宽下
  读样式 + `WM_NCHITTEST` 验证：底边=15/HTBOTTOM 即可拉伸）。只设一次会在切分辨率后失效。
- 停用/全屏时 `Native.RestoreStyle` 还原原样式（完全可逆）。
- HWND 经 EnumWindows + GetWindowThreadProcessId(==当前 PID) + IsWindowVisible 定位
  （`Process.MainWindowHandle` 在本 Unity 进程为 0）。
- 实测真实鼠标拖动底边：窗口 1286x1053 → 1286x1153，Screen 同步 1270x1114，letterbox 自适应
  （`shots\drag-resize-live.png`，上下大黑边、画面居中完整）。

### 2.2 窗口大小（任意、钳制、保持位置）
- **改尺寸一律用 Win32 `SetWindowPos`（`Native.ResizeWindow`），不用 `Screen.SetResolution`**。
  **关键坑**：Unity 4.6 窗口化下 `Screen.SetResolution` 会把窗口**强制居中**；若每帧用它钳制，
  用户移动窗口就会被不断拉回屏幕中央，且尺寸来回跳（"不断更改缩放"）。`ResizeWindow` 读取当前
  `GetWindowRect` 原点并以该原点 `SetWindowPos`，**保持窗口位置**；并按 `GetWindowRect-GetClientRect`
  差值补偿粗边框+标题栏，使客户区精确落到目标尺寸（否则最小值钳制会振荡）。
- 范围：**下限=绝对小值 320x240**（不用 `Screen.resolutions` 最小值——粗边框使真实客户区比逻辑分辨率
  小几像素，按它钳最小会振荡）；**上限=窗口所在显示器实际尺寸**（`MonitorFromWindow`+`GetMonitorInfoW`
  的 rcMonitor）。Unity 4.6 分辨率列表可能不含原生超宽模式（3440x1440 只列到 2560x1440），用显示器
  边界才能最大化铺满 3440（实测 3440x1369 工作区，画面 16:9 居中、左右黑边，`shots\maximized-3440.png`）。
- `ClampCurrentToRange` 每帧仅在越界（<320x240 或 >显示器）时用 `ResizeWindow` 钳回，**不移动窗口**。
  实测：移动到 (120,90)/(200,150) 后位置与尺寸长时间稳定；`ws size 300 200` → 钳到 320x240 且位置不变、不振荡。

### 2.3 黑边（letterbox）
- 设计比例 `aspect = UIRoot.manualWidth/manualHeight`（16:9）。
- 目标视口 = 窗口内最大居中矩形，比例=aspect；归一化 rect 设给每个**渲染到屏幕**（targetTexture==null）的相机。
- 黑色清屏相机 `WindowScaleBlack`：depth=min(游戏相机)-1、SolidColor 黑、cullingMask=0、rect 全屏，最先渲染涂黑。
- 每帧仅在 rect 变化时写相机；新相机自动纳入；销毁相机清除记录。

### 2.4 UI 不重排（关键）
- `fitWidth=false,fitHeight=true`（FitHeight）→ `activeHeight=manualHeight=1080` 恒定，`localScale=2/1080`。
- 配合 16:9 视口，NGUI 设计空间恒为 1920x1080 → 全部 UI 随画面整体缩放，位置/裁剪不变。
- 记录原 fit 标志，停用/全屏还原。

### 2.5 激活 / 还原（无玩法配置项）
- 设计比例/基准直接读游戏 `UIRoot.manualWidth/manualHeight`（1920x1080），**不作为配置开放**；
  拖拽缩放为 Mod 固有行为，**无 drag 开关**；钳制恒开。配置仅留 `log` 诊断开关。
- 启停由 **Mod 管理器门控**（manager.txt）。公共 Runner 停用时挂起 TickHook，无法触发还原，
  故用独立常驻 `Driver`（非门控 MonoBehaviour，0.5s 读 manager.txt）：
  `active = 门控启用 && !Screen.fullScreen` → `Engine.SetActive`；active 维护 letterbox+拖动边框，
  否则 `Restore()`（相机原 rect、销毁黑相机、还原 UIRoot fit、还原窗口样式）。
- 实测：ModManager 停用 → applied=False/resizeOn=False/blackCam=no/UIRoot fit 还原；启用 → 重新应用。
- 不强行每帧改窗口尺寸（除越界钳制），不与游戏分辨率设置打架。

## 3. 关联修复：ModManager 底部「確定」按钮不可见
- 根因：`ManagerUI.MeasureDesignSpace` 用 `Screen.width/height` 算设计空间；letterbox 下 UI 相机只渲染
  居中子矩形，超宽时 Screen.width(2560) > 实际可见设计宽(1920)，底部按钮（確定 在 `0.425*Wd`）被排到黑边里 → 不可见。
- 修复：改用相机**实际 pixelRect**（`cam.pixelWidth/pixelHeight`）算 ppu/Wd/Hd；正常满屏时 pixelRect==Screen，向后兼容。
- 重建触发改为**设计空间变化**（而非 Screen 尺寸）：letterbox 下设计空间恒 1920x1080，拖动缩放不再每帧重建面板（避免闪烁）。
- 实测：2560x1080 下 ModManager 面板完整 letterbox，底部「確定」及其余按钮全部可见（`shots\mgr-ultrawide-fixed.png`）。

## 4. 世界坐标到 NGUI 浮层映射纠偏（`OverlayFixer`）
- **根因**：游戏战斗血条（`UINGUIOverlay.Update`）、战斗飘字/暴击等 11 类特效（`UINGUIOverlay+<DamageOverlayRoutine>`）、战斗可行走格悬停框（`OnHoverTileEnter`）以及大地图/城内 NPC 头顶气泡与对话图标（`UIStringOverlay.Update/SetTalkImage/SetTalkForm`）全部采用：
  `localPos = worldCam.WorldToScreenPoint(worldPos) * uiRoot.pixelSizeAdjustment [+ offset]`。
  在 letterbox 下：`WorldToScreenPoint` 带有黑边起点像素偏移 `(pixelRect.x, pixelRect.y)`，且 `UIRoot.pixelSizeAdjustment` 按 `Screen.height`（而非相机 `pixelHeight`）计算缩放，导致高度/超宽窗口下血条、伤害数字、"暴击"提示与 NPC 气泡相对人物大幅偏移。
- **方案（`Driver.LateUpdate` 后置修正）**：
  1. **多 `UIRoot` + 隐藏相机全覆盖**：`WindowScale` 通过 `UIRoot.list` 同时接管主世界 `UI Root` 与战斗 `UI_NGUI`，并同步接管战斗期间平时 `enabled=false` 的特写相机 `CameraControl.actionCam`；相机 `rect` 变动时广播 `UIRoot.Broadcast("UpdateAnchors")` 并触发 `UICamera.onScreenResize`，使 `runOnlyOnce=true` 的 `UIAnchor` 即时重算。
  2. **逐帧重算**：`unitOverlays` 血条与 `UIStringOverlay.overlayList` 头顶文字直接用 `worldCam.WorldToViewportPoint(worldPos)` 映射回 letterbox 视口设计空间。
  3. **幂等纠偏**：`DamageOverlayRoutine` 飘字克隆（伤害/治疗/中毒/闪避/暴击/反击/连击/击杀回气/破防/内力不足/眩晕）、战斗格子悬停框 `HoverInfoBox`（跳过静态 HUD `TargetFace`）、以及 `SetTalkImage/SetTalkForm` 一次性头顶气泡均在保留 `localPosition.z` 的前提下做幂等坐标换算，并按 `Transform` 缓存已纠偏位置避免重复缩放（且跳过模板预制体）。
  4. **防御性光标同步**：若原版 `UICursor` 激活，同步按 `uiCamera.ScreenToViewportPoint` 映射到视口世界坐标。

## 5. 已知边界与联动排查
- 仅窗口化生效；全屏时 `ws size` 拒绝、拖动边框还原。
- 滑条/预设等图形控件已按需求移除；精确尺寸用 REPL，配置用 Mod 管理器。
- 游戏切分辨率可能重播片头覆盖层（游戏行为，公共 playbook P12）。
- 自研 Mod 排查同步修复：`HotkeyUI`（`F11`）与 `FpsOverlay`（`F10`）原本按 `Screen.width/height` 计算设计空间，在非 16:9 letterbox 下会缩放错位或飘出可视区域，已统一改为读取 UI 相机实际 `pixelWidth/pixelHeight`。

## 6. 证据
- `shots\drag-1394x871.png`：拖动拉伸后 16:9 画面居中、上下黑边。
- `shots\size-1280x1024.png`：5:4 上下黑边；`shots\size-2560x1080.png`：21:9 左右黑边。
- `shots\mgr-ultrawide-fixed.png`：超宽下 ModManager「確定」按钮可见。
- `ws selftest` 6 项 PASS、`ws overlays` 运行态校验；`Test-Manager.ps1`、`Test-ModHealth.ps1` 全绿。
