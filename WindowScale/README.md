# WindowScale · 窗口缩放

窗口化时让游戏窗口像**普通 Windows 窗口一样用鼠标拖动边框/角拉伸**到任意大小
（不超出显示器与支持分辨率范围），**实时缩放**；游戏画面按**游戏自身 16:9 比例**
**缩放居中、完整显示**，其余区域**置黑**（letterbox）。

- **无玩法配置项**：画面比例直接取游戏 `UIRoot` 的设计分辨率（1920×1080），不开放调节；
  启用即支持鼠标拖拽缩放。**在 Mod 管理器中启用/停用本 Mod 即可开关**（停用会精确还原窗口）。
- 只在**窗口化**（非全屏）时生效；切回全屏自动还原。
- 无论窗口多大/多宽（含 3440 带鱼屏最大化），游戏画面（含全部 UI）始终完整、不变形、不重排。
- 独立 Mod：自己的日志，经公共入口链加载，不影响其它 Mod。

## 用法
- **鼠标拖动**：窗口化且启用后，直接拖窗口边框/四角缩放；画面实时 letterbox 居中。
- **最大化**：可铺满整块显示器（超宽屏画面 16:9 居中、左右黑边）。
- **开关**：Mod 管理器 → 窗口缩放 → 启用/停用。
- 配置区仅一个「详细日志」诊断开关，无其它选项。

### REPL（精确设置 / 验证，`Mods\WindowScale\tools\Send-Cmd.ps1`）
```
ws status              屏幕/游戏设计比例/范围/letterbox/拖动 状态
ws size <w> <h>        设置窗口大小（窗口化；钳制到支持范围）
ws scale <factor>      相对游戏设计分辨率缩放（保持 16:9）
ws fit                 窗口=游戏设计分辨率（无黑边）
ws range               支持的分辨率范围
ws cams                列出活动相机
ws style               窗口样式 + 边框命中测试（验证可拉伸）
ws restore             强制还原相机视口 + UIRoot + 窗口样式
ws selftest            验证套件
```

## 原理（详见 `docs\design.md`）
1. **拖动拉伸**：Win32 给窗口加 `WS_THICKFRAME`（标准 Windows 可拉伸边框）；Unity 切分辨率会重置样式，
   故每帧复查补回。OS 处理拖动，Unity 跟随客户区尺寸。
2. **范围与位置**：下限=绝对小值 320×240，上限=窗口所在**显示器实际尺寸**（超宽屏可最大化铺满 3440）。
   改尺寸/钳制一律用 Win32 `SetWindowPos` **保持窗口位置**——不用 `Screen.SetResolution`（它在 Unity 4.6
   窗口化下会强制居中，导致"移动窗口被拉回中央、尺寸来回跳"）。粗边框按客户区差值补偿，避免最小值振荡。
3. **黑边**：每个屏幕相机同一归一化视口 = 窗口内最大的、比例=游戏设计比例的居中矩形；
   最低 depth 的黑色清屏相机涂黑其余区域。
4. **UI 不重排**：`UIRoot` 切 FitHeight 使设计空间恒定，UI 随画面整体缩放。停用还原。
5. **开关还原**：独立的常驻 Driver 读 Mod 管理器门控；停用时还原相机视口/UIRoot/窗口样式。

## 构建 / 安装
```
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\WindowScale\build.ps1
```
入口无需改动（清单驱动，已在 `Mods\mods.txt` 注册）。**构建后经 Steam 完全退出并重启游戏**。
脚本绝不启动/强杀游戏。

## 验证
- `ws selftest`：窗口化/范围/游戏16:9/黑相机/拖动 5 项。
- `Mods\Common\tools\Test-ModHealth.ps1`：一键体检。
- 截图：`shots\drag-resize-live.png`（拖动 letterbox）、`shots\maximized-3440.png`（带鱼屏最大化）、
  `shots\size-1280x1024.png`（上下黑边）、`shots\mgr-ultrawide-fixed.png`（ModManager 確定按钮可见）。

## 关联修复
ModManager 的 `MeasureDesignSpace` 改用 UI 相机**实际 pixelRect**（而非 Screen.*）计算设计空间，
并按设计空间变化触发重建。修复 letterbox 下（尤其超宽）底部「確定」等按钮被排到黑边里不可见的问题。
