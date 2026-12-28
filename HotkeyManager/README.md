# HotkeyManager（快捷键管理）

框架常驻**核心模块**（与 `ModManager` 并列：默认强制启用、不可停用、优先级 95 锁定、固定于加载序列第 2 位），统一纳管游戏原生硬编码快捷键与框架所有 Mod 快捷键。

## 核心特性

1. **双域统一管理（`Mods\hotkeys.txt` 单一事实来源）**
   - 覆盖 9 项 Mod 热键、`4` 项大地图八向移动热键（`mapmove.up/down/left/right`）与 10 项游戏原生热键（含锁定保留的 `Esc`），共 23 项。
   - 首次启动自动无损迁移旧版各 Mod `config.txt` 中的自定义按键。
2. **鼠标右键快捷返回（等效 ESC）**
   - 默认开启（可在 F9 `HotkeyManager` 配置页或 F11 `Esc` 行右侧开关切换）。
   - 全局接管 `UICamera.onPress` 抑制右键误触 NGUI 按钮 `OnClick`，并内置 12px 防拖拽阈值，同时兼容保留战斗右键查信息/取消选目标、养成画作题右键提交、江湖舆图画布右键寻路及右键拖拽镜头。
3. **大地图八向移动（`WASD` / `方向键` / `关闭`）**
   - 在大地图及所有 3D 城镇探索场景根据主相机朝向提供归一化八向移动，自动联动原版轻功冲刺渐变与 `MapSpeed` 移速配置；支持 F9 / F11 一键切换 `WASD` / `方向键` / `关闭` 风格，对话/过场/弹窗/战斗自动安全停走。
4. **多键组合录入 + 精确修饰键匹配**
   - 默认呼出快捷键 `F11`（也可在 F9 Mod 管理器右上「快捷键管理」一键进入）。
   - 点击任意条目键帽弹出实时录键窗，直接按下新快捷键即可完成绑定，支持单键、方向键及 `Ctrl` / `Alt` / `Shift` 组合（如 `Alt+F1`、`Ctrl+Shift+M`）。
   - 运行时严格校验修饰键掩码：按下 `Alt+F1` 时绝不会误触单键 `F1`。
5. **全局严格防冲突 + 自动 1 对 1 互换**
   - 全表非空键位严格唯一；若新键位已被其他动作（含原生键 ↔ Mod 键 ↔ 移动键）占用，自动执行**原子互换**并高亮提示双方新键位。
   - `Esc` 为系统全局返回/关窗/系统菜单/战斗取消保留键，列表锁定展示，不可被占用或互换。
6. **原生游戏按键底层接管（`InputHook`）**
   - 通过 Mono `mono_add_internal_call`（附 `mono_compile_method` 5 字节相对跳转兜底）接管 `UnityEngine.Input.GetKeyDownInt / GetKeyInt / GetKeyUpInt`，在游戏代码零修改前提下实现原生按键重映射、组合键支持及录键防误触隔离。
7. **统一剧情与对话跳过（`Q` 键 / `StorySkipController`）**
   - 默认开启（配置键 `story_skip=1`），同步接管原生过场电影跳过门控（`m_bCanJumpMovie`），并支持在大地图与养成模式按 `Q` 快速跳过对话直至结束或遇到多分支选项点（内置多级选项队列防死锁与回调重入保护）。

## REPL 诊断命令（通道 `Mods\HotkeyManager\cmd.txt`）

- `hk list [all|mod|native|custom]`：查看全局快捷键绑定表
- `hk get <id>` / `hk set <id> <combo>` / `hk clear <id>` / `hk reset <id|all>`
- `hk rclick [on|off|status|sim]`：查询/开关右键等效 ESC 或模拟触发一次
- `hk movestyle <WASD|方向键|关闭>`：切换大地图八向移动风格预设
- `hk move [status|sim <vx> <vz> <frames>]`：查询移动控制器状态或模拟连续帧八向位移
- `hk open [id]` / `hk close` / `hk filter <all|mod|native|custom>`
- `hk capture <id>` / `hk cancel`
- `hk hook`：查看原生按键钩子状态（模式、探针、命中/重映射计数）
- `hk skip [status|on|off]`：触发跳过当前剧情/对话，或查询/开关增强跳过
- `hk selftest`：端到端契约自检
