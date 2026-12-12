# PerfBoost · 跨硬件自适应性能优化 Mod

面向不同 CPU / GPU / 内存 / 硬盘 / 分辨率设备的无侵入性能优化 Mod（纯反射、零 Harmony、不修改游戏原文件，F9 管理器实时热调，停用当帧 100% 还原原版状态）。

## 核心特性

1. **5 维正交硬件画像与 `智能适配`（默认预设）**
   - 规避 Unity 4.6 DX9 将新显卡显存截断上报为 `3072 MB` 的陷阱，分别对 **CPU 核心/代际、GPU 型号（核显/中端/高端独显）、屏幕像素填充量（768p/1080p/2K-4K）、系统内存与 32 位虚拟地址空间(VAS)、磁盘快慢（SSD/HDD）** 进行正交分级。
   - 高配独显 + 常规分辨率：保留高贴图/Bloom/AA，专注砍 CPU DrawCall 冗余；
   - 核显 / 轻薄本：针对性降 GPU 填充率（关 SSAO/AA、Bloom 轻量、水面极速）并默认 `60 FPS` 控温防降频；
   - 2K / 3440×1440 / 4K 高分屏：自动启用半分辨率 SSAO、关 Bloom HDR、降采样交互描边，释放 75% RenderTexture 显存与 32 位 VAS；
   - 低内存（`≤6GB` / 32 位系统）：自动半分辨率贴图防止换页与 32 位 OOM 闪退。
2. **三阶段硬件安全读条加速（无损）**
   - 阶段 1（I/O 与 `ModHook.dll` 实时解密期）：温和限帧（双核 60 / 四核+ 120）+ 自适应 `backgroundLoadingPriority`，杜绝高配卡空页啸叫与双核 CPU 线程饥饿；
   - 阶段 2（场景已激活但全屏 `UILoad` 伪进度条仍在 1%/帧空转期）：静音被遮盖的非 UI 3D 相机与水面，240 FPS 快速跑完伪进度条（内置 25s 超时兜底）；
   - 阶段 3（进图后 `MapData._StartDelayLoading` 延迟加载 78+ NPC 模型期）：立即恢复全部相机与帧率设置，并按 SSD/HDD 自动平缓后台加载优先级，消除机械盘进图走路卡顿。
3. **引擎级 Bug 修复与无损裁剪**
   - 修复原版 `SSAOEffectDepthCutoff.OnDisable()` 遗忘清除 `Camera.depthTextureMode`（`DepthNormals`）导致的整场景双倍 CPU 提交 Bug；
   - 杭州/成都远距点光源按视角距离裁剪（带迟滞防闪烁），并错峰打散 200+ 盏灯笼的 `OminLightSwitvh.time` 消除每 2 秒同帧齐发卡顿；
   - 远距非剧情 NPC 开启离屏蒙皮/动画裁剪并暂停视口外 `NpcCollider` 每帧射线；剧情过场（`m_bMovie`）期间自动临时全还原；
   - `Time.maximumDeltaTime = 0.06s` 防止弱 CPU 低帧触发物理步长雪崩；
   - Win32 `GlobalMemoryStatusEx` 实时监测 32 位进程 VAS 占用，接近上限时自动缩减高内存 RenderTexture。
4. **可选实时性能角标（默认关闭）**
   - 默认快捷键 **`F10`**（已避开原版键位、F5/F8 快速存读档、F6/F7 快速战斗、F9 管理器与 F12 Steam 截图），可在 F9 管理器中自定义并带自动跨 Mod 冲突检测。

## 构建与常用 REPL

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\PerfBoost\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\PerfBoost\tools\Send-Cmd.ps1 "perf status"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\PerfBoost\tools\Send-Cmd.ps1 "perf hw"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\PerfBoost\tools\Send-Cmd.ps1 "perf preset max_fps"
```
