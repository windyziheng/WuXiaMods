# 故障排查记录（公共层）

> 本文档属于 `Mods\Common`，适用于**所有 Mod** 共用的注入链。
> 各 Mod 玩法自身的问题见其目录内文档。

## 1. 黑屏 / 全屏无画面

### 症状

`wuxia_Data\output_log.txt` 里出现大量：

```
包檔讀取失敗 !! ( TextFiles ) 未包檔
包檔讀取失敗 !! ( SmallGame ) 未包檔
...（约 50 条）
NullReferenceException: Object reference not set to an instance of an object
  at MovieEventMap.LoadMovieFormAssetBundle (...)
```

### 原因

游戏自带的资源包 hook 在**原始 `Mod.dll` 的 DllMain** 里。代理 DLL 若没能把它链上，
`Game.g_TextFiles` 就是 `null`，所有配置表读不到 → 黑屏。

### 根因（手写 PE 时代的两类错误，现已由工具链消除）

**坑 A：`DllMain` 里做链式加载会死锁**

早期代理让 `DllMain` 和导出函数共用同一段代码，游戏一 `LoadLibrary("Mod.dll")`
就在加载器锁内执行 `LoadLibraryA("mono.dll")` → 死锁，游戏卡在启动。

**坑 B：镜像基址被占用 + 手算重定位不完整**

手工生成的 PE 重定位/对齐全靠手算。基址 `0x61A00000` 被占用后镜像被搬走，
绝对地址修正不完整 → DLL 一加载就跑飞，hook 没装上、`native.txt` 完全没生成。

### 最终方案：编译器产出（ilasm + csc），彻底告别手写机器码

环境无 C/C++ 编译器，只有 `csc` 与 `ilasm`。成熟组合：

- `Common\builder\Mod.il` 用 ilasm `.export [1] as _HelloWorld@0` 产出带原生导出的 PE，
  **重定位/对齐/导出表由工具链保证**（消除坑 B）。
- `Common\builder\Shim.cs` 用 csc 编译 C# 引导；实际工作在导出函数里做，
  `DllMain` 由 mscoree 安全初始化 CLR，**不在加载器锁内 LoadLibrary**（消除坑 A）。
- mono P/Invoke 用 `CallingConvention.Cdecl`（反汇编 `mono_domain_get` 以 `ret` 结尾确认）。
- `Mod.dll` 转发到 `Shim.dll`，CLR 从游戏根（appbase）纯探测解析，无需预加载。
- .NET Framework CLR 与 Unity Mono 在进程内共存，已实测稳定（`status=8`、自动挖矿成功）。

> 手写 PE 生成器与各类实验已归档到 `AutoMiniGame\legacy/`，当前构建（`Common\build-entry.ps1`）完全不依赖它们。

## 2. 游戏启动即闪退（不是 mod 的问题）

`output_log.txt` 尾部：

```
InvalidOperationException: Steamworks is not initialized.
  at Steamworks.SteamApps.GetCurrentGameLanguage ()
  at Heluo.Wulin.Main.CreateProtect ()
  at Heluo.Wulin.Main.Awake ()
```

**这个游戏必须由 Steam 启动**。直接双击 `wuxia.exe` 会因为拿不到 Steamworks 上下文而在
`Main.Awake()` 抛异常退出。测试时必须从 Steam 库启动。

## 3. 状态文件 `native.txt`（链 + 每个 Mod 各一份）

格式：`[0..3] status`、`[4..7] callCount`（各 4 字节小端）。

| 位置 | 含义 |
|---|---|
| `Mods\Common\logs\native.txt` | **共用入口链**进度（Hook/mono/清单阶段） |
| `Mods\<Mod名>\logs\native.txt` | **该 Mod** 的负载加载进度（8 = 其 Bootstrap.Run 已执行） |

| status | 含义 |
|---|---|
| 0..8 | 正常推进到该阶段，**8 = 全流程成功** |
| 9 | 启动期按 `manager.txt` / `default_enabled=0` 跳过载入（正常休眠，可在 F9 勾选即时热载） |
| 21 | 加载 `ModHook.dll` 失败 |
| 23 | 加载 `mono.dll` 失败（游戏外跑测试宿主时会看到，属正常） |
| 25 | `mono_domain_get` 返回空 |
| 26 | 打开负载 DLL / 找 `<ns>.Bootstrap` 失败（见各 Mod 的 native.txt） |
| 27 | 引导抛异常（详见 native.txt 末尾追加的 `ERR ...` 文本） |
| 28 | 清单为空 / 没找到任何 Mod（检查 `Mods\mods.txt`） |

清单里缺 DLL 的 Mod 会被跳过，并在链日志追加 `SKIP <名> (missing ...)` 文本行。

## 4. 诊断工具（`Common\build\`，由 `build-entry.ps1 -Tools` 重建）

- `MiniDebugger.exe <exe> <log> [秒]`：自带的最小调试器，
  以 `DEBUG_ONLY_THIS_PROCESS` 启动目标并记录每个异常的 code / 地址 / 所属模块+偏移，
  第一次机会异常用 `DBG_CONTINUE` 继续，便于观察被"吞掉"的故障。
- `TestDllHost.exe <dll> [导出名] [预加载dll] [日志]`：在游戏外验证 DLL 能否加载、
  导出能否调用（mono 相关阶段在游戏外会以 status=23 结束，属预期）。
- `TestManifest.exe <游戏根>`：游戏外单测 `Shim.Entry.ReadManifest`（清单解析/回退扫描）。
- `TestPayloads.exe <dll> <命名空间> [...]`：游戏外反射校验负载入口契约（`<ns>.Bootstrap.Run` + 公共类）。
- `GameTools.exe shot <png>`：截取游戏窗口。
- REPL：`Common\tools\Send-Cmd.ps1 -Mod <名> "命令"`（写 `Mods\<名>\cmd.txt` 读 `logs\repl.txt`）。
- `Get-ModLog.ps1`：日志分析（见下节）。
- `Test-ModHealth.ps1`：一键体检/验证（见下节）。
- 游戏内 **F9 → 问题反馈**（或启动报错弹窗「反馈问题」）：在玩家明确授权后一键采集脱敏配置/日志/1 帧隐屏截图/可选临时快照存档，输出 `.zip` 至 `<游戏根目录>\BugReports\` 并复制 GitHub Issue 模板。

## 5. 日志分析与验证工具（公共，排查首选）

**日志分析 `tools\Get-ModLog.ps1`**：

```powershell
Get-ModLog.ps1                        # 链 + 所有 Mod：native 状态解码 + 日志摘要/尾部
Get-ModLog.ps1 -Mod AutoMiniGame -ErrorsOnly   # 只看错误行 + errors.log（含堆栈）
Get-ModLog.ps1 -Filter "armed|config" # 正则过滤
Get-ModLog.ps1 -Repl -Mod AnswerHighlight      # 最近一次 REPL 回复
Get-ModLog.ps1 -GameLog               # 分析游戏 output_log.txt（包檔讀取失敗/Steamworks/异常计数与上下文）
Get-ModLog.ps1 -Mod AutoMiniGame -Follow       # 实时跟踪（Ctrl+C 停止）
```

日志通道：`mod.log`（一行式运行日志）、`errors.log`（公共守卫捕获的异常**含堆栈**，
由 `WuxiaMod.Errors` 写入；游戏内用 `errors [n]` 查看）、`repl.txt`（REPL 回复）、
`native.txt`（8 字节状态 + 追加的 SKIP/ERR 注记，状态写入会保留注记）。

**一键体检 `tools\Test-ModHealth.ps1`**（退出码 0=全过 / 1=有警告 / 2=有失败）：

```powershell
Test-ModHealth.ps1            # 静态检查 + 游戏在运行时自动做 REPL 实测
Test-ModHealth.ps1 -Live      # 强制 REPL 实测
Test-ModHealth.ps1 -SkipLive  # 只做静态检查
```

静态：入口文件与原版哈希纪律、安装与最新构建一致、清单完整性、负载入口契约
（TestPayloads）、构建新鲜度（负载比源码新）、native 状态、近期 FATAL/ERROR、
游戏日志失败签名。实测（游戏运行时）：逐 Mod 发 `health` 与 `selftest` 并判定结果；
若回复"unknown"说明运行中的进程还是旧负载——**经 Steam 重启后才生效**。

**推荐排查顺序**：`Test-ModHealth.ps1` 定位层面 → `Get-ModLog.ps1 -ErrorsOnly` 看细节 →
游戏内 `selftest` / `errors` / `health` 实测 → 仍无头绪再用 `MiniDebugger.exe` 记录原生异常。

> 注意：宿主沙箱可能让 `Get-Process` 看不到游戏进程；体检脚本会用 `GameTools.exe info`
> （EnumWindows 窗口探测）兜底判断游戏是否在运行。`.old` 后缀文件是游戏运行期间
> 改名换入的旧镜像，游戏退出后可删（卸载脚本清理 Mod.dll.old；Shim.dll.old 如有残留需手动删除）。

## 6. 排查时请勿重复做的事

- 不要反复用 `Start-Process wuxia.exe` 直接启动/强杀，容易把 Steam 的 `steamwebhelper` 拖垮
  （表现为 "Steamwebhelper 未响应" + "Steam 注册表项当前不可写" 对话框）。
  如果要恢复：`steam.exe -shutdown` → 强杀残留 `steam`/`steamwebhelper` → 重新启动 Steam。
- 不要把 `ModHook.dll` 从游戏根目录移走或删除（它是原始 hook 的字节级备份，运行时被链式加载）。
- 游戏根目录的正确状态是三个文件并存：`Mod.dll`（ilasm 入口壳）、`Shim.dll`（csc 引导）、
  `ModHook.dll`（原版 hook）。用 `Common\build-entry.ps1 -Verify` 可核对哈希与运行状态。
- 卸载用 `Common\build-entry.ps1 -Uninstall`：精确还原原版 `Mod.dll`、只移除我们新增的文件，不动任何游戏资源。
- 禁用单个 Mod：在游戏内 **F9** 取消勾选（写入 `manager.txt` 统一门控，立即休眠且下次启动跳过加载，状态码 `9`），或离线 `mgr disable <Mod>` / 删除其负载 DLL 与 `Mods\mods.txt` 对应行，其它 Mod 不受影响。
