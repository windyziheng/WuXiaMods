# 硬核开发者与三方 Mod SDK 指南

> 本文档面向希望基于 **WuXiaMods** 架构编写全新 Mod 的开发者。无论你想**向本仓库提交 PR 成为社区集成 Mod (`community`)**，还是**独立编译发布 `.wuxiamod.zip` 给玩家按 F9 导入 (`third_party`)**，均可遵循同一套零耦合契约与版本治理规范（详见 [`MOD_GOVERNANCE.md`](MOD_GOVERNANCE.md)）。

---

## 一、运行原理与编译红线

1. **为什么必须在进程内以托管反射运行？**
   原版游戏程序集（`Assembly-CSharp.dll` 等）及 `.pk`/`.s` 资源包在磁盘上处于原生层 AES 流加密状态，无法做常规静态反编译修改；唯独在游戏启动加载后，原版 `Mod.dll` (`ModHook.dll`) 会把程序集解密进 Unity Mono 域。详见 [`Common/docs/architecture.md`](../Common/docs/architecture.md)。
2. **一拖多独立架构**
   `Shim.dll` 按 `Mods\mods.txt` 顺序依次向 Mono 域载入每个独立 Mod DLL，并反射调用 `<Namespace>.Bootstrap.Run()`。每个 Mod 把 `Common\src\*.cs` 编译进自己的 DLL，因此各 Mod 运行期静态状态、配置与日志完全隔离。
3. **硬性编译约束（务必牢记）**
   - 编译器为 **.NET Framework 3.5 (`csc.exe v3.5`) / Unity 4.6.9f1 (Mono)**。
   - **严禁使用 C# 4.0+ 语法**：禁用 `?.`、`??=`、`$""` 字符串插值、方法默认/命名参数、`=>` 表达式体属性、`nameof()`、`/unsafe`。
   - **严禁将个人本机路径写进代码**：`Bootstrap.cs` 中 `ModEntry.Run("<ModID>", ...)` 只传目录名即可，`Mod.FindRoot` 会自动从 DLL 路径向上推导。
   - **不要使用 Unity 5+ API**：目标引擎为 Unity 4.6.9f1 + 老版 NGUI。

---

## 二、快速上手：1 分钟生成标准 Mod 骨架

仓库提供统一脚手架工具 [`Common/tools/New-Mod.ps1`](../Common/tools/New-Mod.ps1)，建议先配置一次本地 `.wuxia-author.json`（不入库，无需每次手写 `-Author`）：

```powershell
# 0. 配置本地作者署名与邮箱（保存至仓库根目录 .wuxia-author.json，已被 .gitignore 忽略）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Set-AuthorProfile.ps1 `
  -Author YourGitHubName -Email you@example.com -Homepage https://github.com/you

# 1. 作为独立三方 Mod 工程开发（位于仓库外任意目录）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\New-Mod.ps1 `
  -Name MyMod -DisplayName "我的江湖增强" -Mode External -OutDir D:\WuxiaWork\MyMod

# 如果是代码 + 数据覆盖混合包，加 -Hybrid：
#   ... -Hybrid

# 2. 准备提交 GitHub PR 成为社区集成 Mod（默认写入 source_origin=community）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\New-Mod.ps1 `
  -Name MyMod -DisplayName "我的江湖增强" -Mode InRepo

# 3. 为他人已有 Mod 提交 PR 优化时，严禁修改原作者 author=，使用助手追加贡献者：
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Add-Contributor.ps1 -Mod TargetMod
```

可直接参考仓库自带最小完整可运行范例：[`Examples/HelloWuxia/`](../Examples/HelloWuxia/README.md)。

---

## 三、三方 Mod 统一包规范（`WuxiaMod Package Spec v1`）

本框架的导入引擎 [`ModPackage.cs`](../Common/src/ModPackage.cs) 统一支持三类三方包（支持裸文件夹及 `.wuxiamod` / `.zip` / `.rar` / `.7z` 压缩包，并自动剥离最多两层多余压缩壳）：

| 类型 (`kind`) | 目录内容要求 | 导入落盘行为 |
|---|---|---|
| **代码 Mod (`code`)** | `payload\<Mod>.dll` + 推荐 `modinfo.txt` + 可选 `config.schema.txt` / `data\` / `assets\` / `events.txt` / `README.md` | 验证托管 PE 头与 `min_api` → 写入 `Mods\<id>\` → 登记 `mods.txt` → 默认写入 `manager.txt` 为停用（等待玩家 F9 勾选热加载） |
| **数据 Mod (`data`)** | `Mods\<版本>\Config\TextFiles\*.txt`（UTF-16LE）与/或 `Image\...`；或根目录扁平 UTF-16LE 表 txt；可附带 `modinfo.txt` 提供中文元信息 | 委托 `DataMod` 拷贝入 `Mods\Library\<id>\`，源包只读；启用时以同卷硬链接合并至游戏侧并热重载表格 |
| **混合 Mod (`hybrid`)** | 同时含代码负载 + `data_overlay\`（推荐放官方覆盖树 `data_overlay\Mods\...` / `Image\...`） | 代码进 `Mods\<id>\`，数据进 `Mods\Library\<id>\` 并绑定 `owner_mod=<id>`；在 F9 中合并为一个 `混合` 条目，勾选启停同步控制代码与数据视图 |

### `modinfo.txt` 完整契约字段（Schema v2）

```ini
id=HelloWuxia
name=示例 · 江湖问候
version=1.0.0
author=YourGitHubName          # 唯一原作者（首次提交后不可篡改；禁止占位词与多人逗号拼接）
contributors=                 # 可选：逗号分隔贡献者名单（用 Add-Contributor.ps1 追加）
license=MIT
description=一句话介绍该 Mod 的核心功能与开启条件。
kind=code                     # code | data | hybrid（缺省自动探测）
min_api=1                     # 要求框架最低 ABI 版本（当前 FrameworkApiVersion = 1）
# max_api=1                   # 可选：声明已知最高兼容 API（省略表示暂不限上限）
sdk_version=1.0.0             # 编译所依赖的公共层版本（源自 Common/version.txt）
game_version=1.0.3.1          # 经实测兼容的游戏版本（支持通配符如 1.0.3.*）
source_origin=third_party     # builtin | community | third_party（三方包导入器强制维持 third_party）
default_enabled=0             # 1=首次默认启用（仅零侵入基础设施），0=默认停用
default_priority=10           # 整数优先级（核心模块 95/100 不可抢占）
load_phase=scene              # boot | title | scene
entry_dll=payload\HelloWuxia.dll
entry_namespace=HelloWuxia
requires=PerfBoost            # 可选：前置 Mod 与 SemVer 约束，如 PerfBoost>=1.0.0
conflicts=SomeOtherMod        # 可选：逗号分隔的互斥 Mod ID
homepage=https://github.com/...
# update_repo=owner/repo      # 可选：独立发布三方包的 GitHub 仓库，供 F9 检查更新顺带探测新版
```

> 安全守则与 ABI 校验：`Build-ThirdPartyMod.ps1` 会自动将 `id`/`version`/`min_api`/`sdk_version` 编入程序集属性与 `wuxiamod|...` PE 指纹；导入器与 `CompatChecker` 会纯只读核验托管 PE 头、`min_api`/`max_api` 范围、前置/互斥依赖与游戏版本（不预先加载 DLL 至 `AppDomain`），并拒绝覆盖受保护的 `builtin` / `community` Mod；同 ID 三方包覆盖导入时**自动保留玩家的 `config.txt`、`logs\` 与启停优先级**；卸载运行期被 Mono 锁住的 DLL 时会自动停用并登记 `Mods\.pending-delete.txt`，由 `Shim.dll` 下次启动游戏前清空。

---

## 四、公共 SDK 核心能力速查（`WuxiaMod` 命名空间）

以下所有工具均已自动编入你的 Mod DLL，直接 `using WuxiaMod;` 即可使用：

### 1. 生命周期与热重载 (`ModEntry` / `ManagerState`)
- 在 `Bootstrap.Run()` 中调用 `ModEntry.Run("YourModId", new ModHooks { Configure = ..., Tick = ..., Command = ... })`。
- **`Configure` 会被 `ModManager` 在用户于 F9 修改配置后跨程序集 `DynamicInvoke` 热重载**！因此请将状态读取与参数重算集中在 `Configure`（避免重复创建 `GameObject` 单例）。
- 若需挂载常驻 `MonoBehaviour.Update()`，务必轮询 `ManagerState.IsEnabled(modsDir, Mod.Name)`，在玩家 F9 停用时立即收回 UI、停止干预并归还游戏原版状态。

### 2. 动态接入全局防冲突快捷键 (`HotkeyClient`)
**禁止**业务与三方 Mod 私自写快捷键配置或直接调 `Input.GetKeyDown` 抢键！请使用统一桥接：

```csharp
// 在 Configure 中注册（幂等；若玩家已在 hotkeys.txt 改过键则优先恢复，若默认键撞车自动安全降级为未绑定）
HotkeyClient.RegisterAction(
    "hellowuxia.toast",          // 唯一 actionId（建议 <modid>.<action>）
    "示例：江湖问候提示",        // F11 列表显示名
    "按下后触发一次自定义问候",  // 第二行详细说明
    "HelloWuxia",                // OwnerMod（必须与 Mod ID 一致以联动启停）
    "Alt+H");                    // 默认键位规格（支持 Ctrl+/Alt+/Shift+/F1..F12/A..Z/方向键 等）

// 在 Update() 中零分配触发：
if (HotkeyClient.IsDown("hellowuxia.toast")) { /* 触发逻辑 */ }
// 长按判定 / 抬起判定 / 读取用户当前改后的键名：
HotkeyClient.IsHeld("hellowuxia.toast");
HotkeyClient.GetDisplay("hellowuxia.toast");
```

如果配合 `config.schema.txt` 中的 `hotkey|hotkey|问候快捷键|hellowuxia.toast`，玩家在 F9 配置页也能直接看见该快捷键并一键跳转 F11 改键。

### 3. 配置与 Schema 声明 (`ConfigFile` & `ConfigSchema`)
在 Mod 根目录放 `config.schema.txt`，F9 Mod 管理器即可零 UI 代码自动生成交互表单并校验输入：
```ini
# key|type|label|default|extra
enabled|bool|总开关|1|
mult|float|倍率|1.5|0.5,3.0,0.5
style|enum|风格|水墨|水墨,极简
tint|color|高亮色|40FF60|
title|string|文案|你好江湖|max=32
hotkey|hotkey|快捷键|hellowuxia.toast|
```

### 4. 游戏内 UI 构建 (`UiKit` & `Ngui`)
- 遵循 [`Common/docs/ui-build-playbook.md`](../Common/docs/ui-build-playbook.md) 的 NGUI 面板、自适应坐标 `Wd/Hd (F/K/Hv)`、`m_bCFormOpen` 世界暂停与 `ESC` / 右键返程契约。
- `UiKit` 直接提供圆角底块 (`RoundSolid`)、圆角描边 (`RoundFrame`)、复选框 (`CheckBox`)、幽灵按钮 (`GhostButton`)、滑条、滚动条、阴影文字等。

### 5. 跨 Mod 软耦合总线、纯托管 Zip 与内存探针 (`ModBus` / `ZipCreate` / `MemProbe`)
- **`ModBus`**：非核心 Mod 禁止互相引用程序集或直接反射对方私有类。请统一使用 `ModBus` 提供的解耦契约：
  - 模态界面协调：`RegisterOverlay` / `CloseOtherOverlays` / `IsAnyOverlayOpen` / `IsCoreOverlayOpen`
  - 隐屏截图避让：`RegisterCaptureBypass` / `SetCaptureBypass`
  - 角落悬浮留白避让：`SetHudReserve` / `ClearHudReserve` / `GetHudReserve`
  - 跨 Mod 协议路由：`RegisterUriHandler` / `OpenUri`（如 `codex://...`）
  - 授权诊断信息采集：`RegisterDiagnostic` / `CollectDiagnostics`
- **`ZipCreate`**：在游戏进程内生成 `.zip`（如诊断打包）时必须使用纯托管 `ZipCreate.Create` / `CreateToBytes`；**严禁**在 Unity 4.6.9f1 Mono 中调用 `System.IO.Compression.DeflateStream`（运行时缺失 `MonoPosixHelper!CreateZStream`）。
- **`MemProbe`**：读取 32 位进程 VAS 余量以做内存感知缓存或贴图降采样（如 `WuxiaMap`、`WuxiaCodex`、`ModManager`）。

### 6. 反射、IL 逆向与游戏内 REPL (`Util` / `IlDump` / `ReplCore`)
- 通过 `ReplCore.Extension` 注入 Mod 专属 REPL 命令，然后无需重启游戏，用命令行向运行中的游戏发指令实时排查：
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Send-Cmd.ps1 -Mod HelloWuxia "hello"
  powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Send-Cmd.ps1 -Mod HelloWuxia "types *UI*"
  ```

---

## 五、外部编译、契约校验与打包发布全流程

以官方示例 [`Examples/HelloWuxia/`](../Examples/HelloWuxia/README.md) 为例：

```powershell
# 1. 编译仓库外 Mod 并通过 TestPayloads.exe 静态契约校验（加 -Deploy 可顺便部署测试）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Build-ThirdPartyMod.ps1 -ModPath Examples\HelloWuxia

# 2. 若提交主仓内置/社区 Mod，请额外运行零耦合隔离与元数据不可篡改守卫
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-Isolation.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Test-ModMeta.ps1 -Diff

# 3. 打出面向玩家分发的 .wuxiamod.zip 与 .sha256（自动白名单、不含源码与本地配置）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Pack-Mod.ps1 -ModPath Examples\HelloWuxia

# 4. 测试离线安装 / 卸载闭环（等价于游戏内 F9「导入 Mod」）
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Import-Mod.ps1 -Source Examples\HelloWuxia\dist\HelloWuxia-v1.0.0.wuxiamod.zip
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Import-Mod.ps1 -Action Uninstall -Id HelloWuxia
```

如果想让你的新 Mod 直接合入 **WuXiaMods** 主仓库，请阅读 [**开源贡献指南 (CONTRIBUTING.md)**](../CONTRIBUTING.md)。
