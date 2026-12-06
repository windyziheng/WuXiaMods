# legacy/ — 已弃用的早期实现（仅存档，勿用）

这里保存的是重构前探索阶段的产物。它们已被 **编译器产出的成熟方案** 取代
（`Mods\Common\builder\Shim.cs` + `Mods\Common\builder\Mod.il`，由 csc + ilasm 生成）。
保留它们只为记录排查历程，**当前构建与安装完全不依赖这里的任何文件**。

| 文件 | 当年用途 | 为何弃用 |
|---|---|---|
| `BuildProxyDll.cs` / `.exe` | 手工逐字节发射 x86 机器码生成代理 PE（含 `--probe/--chain/--loader` 诊断模式） | 手写 PE 的重定位/对齐/调用约定全靠手算，导致基址冲突、DllMain 死锁、黑屏；现由 ilasm 产 PE，工具链保证正确性 |
| `BuildModDll.cs` | 更早期的单入口 DLL 生成器（含工作线程实验） | 同上，且线程方案在加载器锁内崩溃 |
| `IlasmShim.il` | ilasm 原生导出的最小验证原型 | 已并入正式的 `Mod.il` |
| `cryptprobe/` | 尝试静态解密游戏 `.pk`/程序集 | 密钥运行时派生，12,976,088 候选密钥扫描 0 命中，静态解密不可行 |
| `mono-probe/` | 验证游戏外 mono 能否解密程序集 | 证实不能（status=3），转向运行时注入 |
| `Test-Keystream.ps1` / `Find-Bytes.ps1` | 密钥流/字节模式搜索实验 | 静态解密路线放弃后无用 |

## 关键教训（详见 `../../Common/docs/troubleshooting.md`）

1. **不要手写机器码 PE**：用真正的工具链（csc/ilasm）。本环境无 C 编译器，
   ilasm 的 `.export` 原生导出 + csc 编译的 C# 引导是最稳的组合。
2. **DllMain 里不要 LoadLibrary**：会在加载器锁内死锁。把实际工作放在导出函数里。
3. **mono 嵌入 API 是 cdecl**（反汇编 `mono_domain_get` 以 `ret` 结尾确认）。
4. **游戏必须经 Steam 启动**：直接跑 wuxia.exe 会 `Steamworks is not initialized` 闪退。
5. **不要反复直接启动/强杀游戏**：会把 Steam 的 steamwebhelper 拖垮。
