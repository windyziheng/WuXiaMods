## 变更说明
请简要描述本 PR 修改了哪些模块或新增了什么 Mod：

## 关联 Issue（如有）
Closes #

## 提交前自检清单
- [ ] 已确认不包含任何本机绝对路径（`C:\Users\...\Tale of Wuxia` 等）、个人日志或游戏版权资产（`.dll`/`.exe`/原版图表 dump）
- [ ] 新增代码严格遵守 `.NET 3.5 / C# 3.0` 与 `Unity 4.6.9f1` 约束
- [ ] 涉及剧透或作弊/改平衡的新 Mod 在 `modinfo.txt` 中设置了 `default_enabled=0`
- [ ] 快捷键全部通过 `HotkeyClient.RegisterAction` + `HotkeyClient.IsDown` 接入，未私自抢键
- [ ] 修改已有 Mod 时未篡改原 `author=` 字段；贡献者已通过 `Common\tools\Add-Contributor.ps1` 追加至 `contributors=` 并按需递增 `version=`
- [ ] 新增 `community` Mod 具备 `min_api` / `sdk_version` / `license` / `https://` 主页与 `default_enabled=0`
- [ ] 已运行 `build-all.ps1 -NoInstall`、`Test-Manager.ps1`、`Test-DataMod.ps1 -SkipReal`、`Test-Isolation.ps1`、`Test-ModMeta.ps1 -Diff` 与 `Test-Docs.ps1 -Diff` 全部通过（且已按提醒同步对应文档）
- [ ] （UI/玩法改动）已在 Steam 原版游戏中实机截图或验证无异常
