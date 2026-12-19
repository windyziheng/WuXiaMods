# HelloWuxia — 官方三方 Mod 示例

本目录是随 **WuXiaMods** 提供的最小可运行三方 Mod 范本，用于演示如何不修改框架任何源码而独立构建、注册动态快捷键并打包分发。

> 注意：本示例默认**不会**随主框架自动安装进游戏；你可以自行编译打包后，通过游戏内 **F9 → 导入 Mod** 体验完整导入与卸载流程。

## 展示能力
- `modinfo.txt`：声明 `kind=code`、`api_version=1`、`source_origin=third_party`、`default_enabled=0`。
- `config.schema.txt`：声明开关、文案与 `hotkey` 类型配置，在 F9 管理器中自动生成交互控件并实时热重载。
- `HotkeyClient.RegisterAction(...)`：动态向核心模块 `HotkeyManager` (F11) 注册自定义快捷键 `hellowuxia.toast`（默认 `Alt+H`），撞键自动降级绝不抢占玩家原有按键。
- `ReplCore.Extension`：扩展 `hello` 调试命令。

## 编译与打包

```powershell
# 1. 编译并校验证书契约
powershell -NoProfile -ExecutionPolicy Bypass -File Examples\HelloWuxia\build.ps1

# 2. 打包为可分发的 .wuxiamod.zip
powershell -NoProfile -ExecutionPolicy Bypass -File Common\tools\Pack-Mod.ps1 -ModPath Examples\HelloWuxia
```

产物位于 `Examples\HelloWuxia\dist\HelloWuxia-v1.0.0.wuxiamod.zip`，可在游戏内 F9 点击「导入 Mod → 选择压缩包」直接导入。
