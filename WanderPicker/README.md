# WanderPicker（闲逛事件自选）

为《侠客风云传》v1.0.3.1 养成模式提供原生态水墨圆角风格的**闲逛事件自选面板**：在不改动游戏任何资源与原版交互路径的前提下，让玩家在点击养成界面的任意闲逛地点后，直观预览当前所有满足触发条件的闲逛事件、关键人物 Q 版头像与结局/路线关联标签，自由选择触发或无损返回。

## 核心特性

- **沿用原版交互路径**：养成界面 → 点击「闲逛」→ 原版 9 处地点按钮（保留原版置灰提示）→ 点击地点后弹出事件自选浮窗；选中事件后严格按原版链路执行体力检测、成就记录、师父好感 -1、体力/心情结算、按钮收起动效与对话进入。
- **零成本取消**：按 `ESC`、右键、点击右上角「返回」或点击遮罩空白处即可关闭面板，**不扣除体力与师父好感**，且不会穿透弹出系统菜单。
- **关键人物 Q 版头像**：直接运行时读取游戏自带 `DevelopQHead` 资源，展示 1 个主人物大头像（带人物名签）与 0~3 个辅人物小头像，并已剔除无名群演头像。
- **结局/路线多标签与视觉分级**：全量内置 208 条闲逛事件标注，对 91 条结局/路线硬相关事件及 8 条纯好感支线给出颜色分级的圆角多标签胶囊（主线路线 / 女主结局 / 组合结局 / 阻断警告 / 仅好感加成），支持结局优先排序。
- **F9 实时配置与热停用**：支持 F9 Mod 管理器动态切换各项开关；停用后即刻还原全部原版按钮委托，零残留。

## 文件结构

- `modinfo.txt`：Mod 元数据（供 F9 管理器展示）
- `config.txt` / `config.schema.txt`：可热重载配置与 F9 界面契约
- `events.txt`：全部 208 条闲逛事件标题、Q 版头像、多标签、简述与主人物名表（纯文本 UTF-8，可直接自定义调整）
- `src/Payload/`：纯反射 C# 3.0 负载源码（`Bootstrap.cs` / `Config.cs` / `EventCatalog.cs` / `WanderHook.cs` / `PickerUI.cs` / `Repl.cs`）

## 构建与调试

```powershell
# 编译负载
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\WanderPicker\build.ps1

# REPL 调试命令
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\WanderPicker\tools\Send-Cmd.ps1 "wander status"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\WanderPicker\tools\Send-Cmd.ps1 "wander list"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\WanderPicker\tools\Send-Cmd.ps1 "wander selftest"
```
