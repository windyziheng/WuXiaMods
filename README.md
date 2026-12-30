# WuXiaMods — 《侠客风云传》开源 Mod 框架、整合套件与全攻略库

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

《侠客风云传》（*Tale of Wuxia*）开源模块化 Mod 框架：**共用零破坏注入链 + 游戏内 Mod 管理器 (`F9`) + 全局防冲突快捷键中心 (`F11`) + 16 个独立功能 Mod + 三方 Mod 统一导入接口 + 实测全攻略知识库**。

> 粉丝自制学习与互操作项目，与河洛工作室及游戏发行方无关联。**本仓库与发布包绝不携带任何游戏原版二进制或受版权保护的游戏资产**（见[版权与声明](#版权与声明)）。

---

## 请按你的使用场景选择入口

| 你属于哪类玩家 / 开发者？ | 推荐怎么用？ | 必看指南 |
|---|---|---|
| **1. 纯小白玩家**<br>（不想装编译环境，只想开箱即用 & 看攻略） | 前往 **GitHub Releases** 下载最新的 `WuXiaMods-vX.Y.Z-Release.zip`，解压后双击 **`一键安装.bat`** 即可；同目录 **`侠客风云传全攻略手册.html`** 双击直接看全攻略并全文检索。 | [**纯小白安装与使用指南**](docs/PLAYER_GUIDE.md)<br>[**在线全攻略手册**](https://wuxiamods.pages.dev/)<br>[**全攻略 Markdown 目录**](Common/docs/guides/README.md) |
| **2. 进阶玩家**<br>（希望拉取 GitHub 最新源码自己编译） | `git clone` 本仓库到**任意目录**（或直接放进 `<游戏目录>\Mods`），双击 **`编译并安装.bat`** 或运行 `.\Build-And-Install.ps1`；无需 Visual Studio，仅靠 Windows 自带组件全自动编译并增量部署。 | [**源码自编译与部署指南**](docs/BUILD_GUIDE.md) |
| **3. 硬核玩家 / Mod 作者**<br>（开发新 Mod、提交 PR 或制作三方 Mod 包） | 用 `New-Mod.ps1` 生成骨架：<br>• **提 PR 入库 (`community`)**：`Set-AuthorProfile.ps1` 配署名 → `New-Mod.ps1 -Mode InRepo` 提交 PR，随官方 Release 一同自动更新；<br>• **独立发布 (`third_party`)**：`Build-ThirdPartyMod.ps1` + `Pack-Mod.ps1` 打包 `.wuxiamod.zip`，玩家按 **F9 → 导入 Mod** 一键装入。 | [**硬核 Mod 开发与 SDK 指南**](docs/MOD_DEV_GUIDE.md)<br>[**版本署名与双轨治理规范**](docs/MOD_GOVERNANCE.md)<br>[**示例 Mod (HelloWuxia)**](Examples/HelloWuxia/README.md)<br>[**开源贡献指南**](CONTRIBUTING.md) |

---

## 核心架构亮点

- **共用零破坏注入链**：`Mod.dll`（`ilasm` 原生导出壳）→ `Shim.dll`（`csc` 托管引导）→ `ModHook.dll`（逐字节保留游戏原版资源解密 Hook）→ 按 `mods.txt` 清单顺序加载各独立托管负载。卸载时 100% 校验并还原原版 `Mod.dll`。
- **三段式零开销懒加载**：已停用 Mod 在游戏启动时直接跳过 DLL 加载（状态码 `9`，零耗时零 32 位虚拟内存占用）；游戏内按 `F9` 勾选时当场 `LiveLoad` 热加载生效，无需重启。
- **核心统一快捷键中心 (`HotkeyManager`, `F11`)**：全框架与游戏原生按键唯一协调器，支持多键组合（如 `Alt+F1`），全局防碰撞（改键冲突自动 1 对 1 原子互换），支持**三方 Mod 运行期动态注册热键**；附带鼠标右键等效 `ESC` 返回与大地图/城镇 `WASD` / 方向键八向移动。
- **统一三方 Mod 接入标准**：游戏内 `F9 → 导入 Mod` 及离线 CLI `Import-Mod.ps1` 统一支持**纯代码 Mod (`code`)**、**官方通道数据 Mod (`data`，v2 硬链接合并视图)** 与**混合 Mod (`hybrid`，代码+数据联动启停)**，支持文件夹及 `.wuxiamod` / `.zip` / `.rar` / `.7z` 压缩包，覆盖升级自动保留个人 `config.txt` 并支持一键彻底卸载。
- **内置 GitHub 一键更新与非 GitHub 7 维兼容预检**：按 `F9` 打开 Mod 管理器点击 **`检查更新`**，可一键下载经 **SHA-256** 校验的官方与社区 Mod 升级（100% 保留个人 `config.txt`、`hotkeys.txt` 与第三方包；支持 `https://` 镜像回退与离线容错），并对本地三方与外部数据 Mod 自动执行 7 维兼容性预检及 `不兼容` 风险弹窗提示；采用**单原作者（不可篡改）+ 多贡献者**署名治理（见 [治理规范](docs/MOD_GOVERNANCE.md)）。
- **仓库与游戏目录彻底解耦**：构建工具自动解析 Steam 注册表 / `libraryfolders.vdf`（AppID `377530`）定位游戏根目录，源码可存放于任意路径，编译产物不含任何开发者本机路径、OS 用户名或本地作者档案（`.wuxia-author.json`）。

---

## 内置 16 个 Mod 一览（按加载顺序与默认优先级）

> **默认策略说明**：首次安装仅默认启用 **6 个无侵入基础设施与探索便利 Mod**（2 个核心锁定模块 + 4 个基础体验增强）；凡涉及剧透、隐藏数值揭露或大幅降低游戏难度的 **10 个 Mod 均默认停用**（不占启动资源），进入游戏后随时按 **`F9`** 勾选即可即时热载生效！

| 顺序 | 名称 | 优先级 | 首次默认 | 快捷键 | 目录 | 功能简介 | 文档 |
|---:|---|---:|---|---|---|---|---|
| — | **公共层 SDK** | — | 必选公共层 | — | [`Common/`](Common/README.md) | 入口链、Runner/REPL/UIKit/HotkeyClient/ModBus/ModPackage/DataMod/ZipCreate SDK 与隔离守卫工具链 | [架构说明](Common/docs/architecture.md) |
| 1 | **Mod 管理器** | 100 | **启用（核心锁定）** | `F9` | [`ModManager/`](ModManager/README.md) | 游戏内 Mod 管理器：启停/热载、排序/优先级、配置热改、GitHub 一键检查更新与 7 维三方兼容预检、启动健康弹窗、授权脱敏 Bug 反馈打包、统一导入/卸载三方 Mod | [README](ModManager/README.md) · [设计](ModManager/docs/design.md) |
| 2 | **快捷键管理** | 95 | **启用（核心锁定）** | `F11` | [`HotkeyManager/`](HotkeyManager/README.md) | 全局快捷键统一管理与动态注册中心、右键等效 `ESC` 返回、`Q` 统一剧情/对话跳过、大地图/城镇八向键盘移动 | [README](HotkeyManager/README.md) |
| 3 | **窗口缩放** | 90 | **启用** | — | [`WindowScale/`](WindowScale/README.md) | 窗口化鼠标拖边框任意缩放，画面严格保持 16:9 居中显示，全屏模式零介入 | [README](WindowScale/README.md) |
| 4 | **性能优化** | 85 | **启用** | `F10` | [`PerfBoost/`](PerfBoost/README.md) | 5 维跨硬件自适应性能优化：无损读条加速、SSAO 内存泄漏修复、远距裁剪、F10 性能角标 | [README](PerfBoost/README.md) |
| 5 | **快速存档** | 75 | **启用** | `F5` / `F8` | [`QuickSave/`](QuickSave/README.md) | 快捷键静默写入/读取专用快速存档槽（默认第 20 槽，可配 1..20），危险状态自动屏蔽 | [README](QuickSave/README.md) |
| 6 | **快速开局** | 70 | 停用 | — | [`QuickStart/`](QuickStart/README.md) | 跳过开场动画直达主菜单；新游戏自动快进序章/杜康开场并打通仇霸战 + 圣堂之力临时覆盖 | [README](QuickStart/README.md) |
| 7 | **送礼好感显示** | 60 | 停用 | — | [`GiftAffinity/`](GiftAffinity/README.md) | 养成/驿站送礼竹简直接标注精确好感增减数值（按极喜/喜爱/厌恶分级）及天赋换算 | [README](GiftAffinity/README.md) |
| 8 | **问答答案高亮** | 55 | 停用 | — | [`AnswerHighlight/`](AnswerHighlight/README.md) | 文考 275 题 + 对话 237 题正确答案高亮，颜色可自定义 | [README](AnswerHighlight/README.md) |
| 9 | **武林通鉴** | 50 | 停用 | `F1` | [`WuxiaCodex/`](WuxiaCodex/README.md) | 《武林通鉴》满屏活百科：徐子易原典 6 篇、全大地图攻略与 416 状态 Buff、关键结局进度、收集一览 | [README](WuxiaCodex/README.md) |
| 10 | **江湖舆图** | 48 | **启用** | `M` | [`WuxiaMap/`](WuxiaMap/README.md) | 《江湖舆图》：左上角可缩放水墨小地图 + `M` 键全屏完整场景舆图，6 类标注与点击自动寻路 | [README](WuxiaMap/README.md) |
| 11 | **移速调节** | 45 | 停用 | — | [`MapSpeed/`](MapSpeed/README.md) | 大地图/城镇步行与冲刺移速调节（倍率或上下限模式），保留轻功与天赋缩放 | [README](MapSpeed/README.md) · [设计](MapSpeed/docs/design.md) |
| 12 | **体力调节** | 40 | 停用 | — | [`PhysicalTune/`](PhysicalTune/README.md) | 养成模式 8 大类体力消耗统一调节（0..10），支持按类微调与一键重置，即时生效 | [README](PhysicalTune/README.md) · [设计](PhysicalTune/docs/design.md) |
| 13 | **闲逛事件自选** | 35 | 停用 | — | [`WanderPicker/`](WanderPicker/README.md) | 养成模式「闲逛」事件自选：沿用原版入口、Q 版主副头像、结局标签、剩余回合预警 | [README](WanderPicker/README.md) |
| 14 | **城镇小游戏** | 30 | 停用 | — | [`TownMiniGame/`](TownMiniGame/README.md) | 养成解锁后于杜康村/洛阳/杭州/成都铁匠铺、药铺追加打铁与炼丹入口（分开配费/耗时、金钱不足拦截、取消选方零消耗），并支持自定义大地图挖矿/采药/打猎/钓鱼耗时 | [README](TownMiniGame/README.md) |
| 15 | **小游戏自动化** | 25 | 停用 | — | [`AutoMiniGame/`](AutoMiniGame/README.md) | 挖矿/采药/打猎/钓鱼/宝箱/打铁炼丹/厨艺/花卉/拼图九类全自动 + 针灸高亮 + 挖矿/打猎/采药加速 | [README](AutoMiniGame/README.md) · [机制](Common/docs/intel/minigames.md) |
| 16 | **快速战斗** | 20 | 停用 | `F6` / `F7` | [`QuickBattle/`](QuickBattle/README.md) | 战斗快速胜/败控制，水墨二次确认弹窗 + 原版完整结算剧情与奖励 | [README](QuickBattle/README.md) |

---

## 《侠客风云传》v1.0.3.1 实测全攻略库

> 🌐 **在线即点即看**：[**《侠客风云传》全攻略手册（Cloudflare Pages）**](https://wuxiamods.pages.dev/) — 无需下载，手机/电脑浏览器打开即可切换 01\~10 十章、深青/宣纸双主题与毫秒级全书检索；Release 安装包内同时附带一致的离线单文件 HTML。

以下攻略全部基于 Steam v1.0.3.1 游戏真实运行数据整理验证，通俗易懂且含常见误区避坑提醒（维护者使用 `.\Export-Release.ps1` 会自动打包为可离线全文搜索的单文件 HTML 手册）：

| 编号 | 篇章 | 核心内容 |
|---:|---|---|
| 总览 | [**攻略导读与新手五条铁律**](Common/docs/guides/README.md) | 光棍节时点、互斥红线与整体路线规划 |
| 01 | [**新人开局与天赋指南**](Common/docs/guides/01-新人开局与天赋指南.md) | 捏人刷属性思路、全 25 天赋梯队、解锁捷径与隐藏难度 |
| 02 | [**武功招式获取与流派指南**](Common/docs/guides/02-武功招式获取与流派指南.md) | 60 门可习武功流派、隐藏属性加成与强力配招 |
| 03 | [**内功心法获取与搭配指南**](Common/docs/guides/03-内功心法获取与搭配指南.md) | 14 本内功满级总收益对比与毕业搭配 |
| 04 | [**武器防具饰品与图纸获取大全**](Common/docs/guides/04-武器防具饰品与图纸获取大全.md) | 208 件装备与打铁图纸获取全速查 |
| 05 | [**天书策略与称号收集指南**](Common/docs/guides/05-天书策略与称号收集指南.md) | 14 本天书前置条件（含唯我毒尊互斥预警）+ 42 称号 |
| 06 | [**养成时间轴与闲逛防错过攻略**](Common/docs/guides/06-养成时间轴与闲逛防错过攻略.md) | 4 年 180 回合节点、全女主/情圣/夜叉/沈澜防错过指南 |
| 07 | [**大地图四城支线与忘忧谷攻略**](Common/docs/guides/07-大地图四城支线与忘忧谷攻略.md) | 杜康村/洛阳/杭州/成都支线与七贤/动物伙伴入队 |
| 08 | [**商店宝箱送礼与小游戏速查**](Common/docs/guides/08-商店宝箱送礼与小游戏速查.md) | 养成商店、神装宝箱、送礼飙好感与文考答案 |
| 09 | [**全结局路线与江湖历练指南**](Common/docs/guides/09-全结局路线与江湖历练指南.md) | 6 大主线分歧、33 主结局、红颜子结局与历练刷法 |
| 10 | [**终局大地图全五线流程攻略**](Common/docs/guides/10-终局大地图全五线流程攻略.md) | 盟主/天王/龙王/东厂/大忠五线终局大地图全流程 |

> **AI Agent / Mod 开发者**：如需机读 JSON 数据集与游戏机制逆向规格书，请查阅 [**`Common/docs/intel/AGENT_INDEX.md`**](Common/docs/intel/AGENT_INDEX.md)。

---

## 仓库目录与常用命令速览

```text
WuXiaMods/
├─ Build-And-Install.ps1 / 编译并安装.bat   # 进阶玩家一键编译 + 部署入口
├─ Uninstall.ps1         / 卸载还原.bat     # 还原原版 Mod.dll，清理框架注入
├─ Export-Release.ps1                       # 维护者一键打包小白 Release 安装包 + 离线攻略
├─ Common/
│  ├─ src/                                  # 公共 SDK（Mod/Runner/UiKit/HotkeyClient/ModBus/ModPackage/SemVer/CompatChecker/DataMod/ZipCreate/MemProbe）
│  ├─ builder/                              # 注入壳 (Mod.il/Shim.cs) 与离线契约单测
│  ├─ release/                              # 一键安装包内置安装器 (一键安装.bat / Install-Release.ps1)
│  ├─ tools/                                # Resolve-GameRoot / Set-AuthorProfile / Add-Contributor / New-Mod / Pack-Mod / Test-ModMeta / Test-Isolation / Test-Docs / Publish-Guides / Export-Release
│  └─ docs/                                 # 架构说明 / intel 机制库 / guides 玩家攻略库
├─ Examples/HelloWuxia/                     # 官方可运行三方 Mod 最小示例
├─ docs/                                    # 小白指南 / 编译指南 / 三方 Mod SDK 开发指南 / 版本治理规范
├─ ModManager/ HotkeyManager/ ... QuickBattle/  # 16 个内置功能 Mod
├─ mods.txt                                 # 启动加载清单
├─ CONTRIBUTING.md / LICENSE
```

```powershell
# 1) 源码一键编译与安装（自动识别 Steam 目录）
.\Build-And-Install.ps1

# 2) 为普通玩家导出包含离线攻略的一键安装包 (输出到 dist\)
.\Export-Release.ps1 -Version 1.0.0

# 3) 创建并打包独立三方 Mod
.\Common\tools\New-Mod.ps1 -Name MyMod -Mode External -OutDir ..\MyMod
.\Common\tools\Build-ThirdPartyMod.ps1 -ModPath ..\MyMod -Deploy
.\Common\tools\Pack-Mod.ps1 -ModPath ..\MyMod
```

---

## 版权与声明

- 本项目为粉丝自制学习与研究项目，**与河洛工作室及游戏发行方无任何关联**。
- 《侠客风云传》游戏本体、美术、纹理、立绘、对话与题库文本的版权均归原权利人所有；**本仓库及 Release 压缩包均不包含任何游戏原版二进制文件（如 `ModHook.dll`、`Assembly-CSharp.dll` 等）或受版权保护的游戏资产**。
- 仓库内逆向技术说明（[情报库](Common/docs/intel/README.md)）仅用于互操作与学习研究，请支持正版游戏。
- 本仓库自研源码、脚本与文档采用 [MIT](LICENSE) 协议开源；该协议**不覆盖**任何游戏原版内容。

[MIT](LICENSE) © 2026 WuXiaMods contributors
