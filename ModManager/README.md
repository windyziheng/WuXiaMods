# ModManager · 内嵌游戏设置界面的 Mod 管理器

在**游戏内**管理所有 Mod：启停、加载顺序、优先级、各 Mod 动态配置（热重载），
外加状态总览、日志查看与自检。入口在**系统设置菜单**（齿轮 → 竹卷**第 4 块**木牌
"Mod管理"，系统设定之下），也可用热键 **F9** 或 REPL `mgr open` 开关面板。

设计契约与运行期取证：`docs\design.md`、`analysis\probe-*.txt`。

## 能力

| 能力 | 操作 | 生效 |
|---|---|---|
| 启用/停用 | 列表行"开/关"按钮；`mgr enable|disable <mod>` | 即时（停用=休眠：Tick 挂起，REPL 诊断仍活着） |
| 启动加载 | 详情"启动加载"；`mgr load <mod>` | 即时（Mono 域内 LoadFrom + Bootstrap.Run） |
| 加载顺序 | 行内 ▲▼；`mgr move <mod> up|down|top|bottom` | 写 mods.txt，下次重启 |
| 优先级 | 详情右上 −/+；`mgr priority <mod> <n>` | 即时保存 |
| 按优先级排序 | 左下"按优先级排序"；`mgr sort` | 稳定降序重排 mods.txt，下次重启 |
| 动态配置 | 详情配置区：bool 开关 / 数值 ±步进（蓝色比例条） / enum 循环 / 文本·颜色输入框（失焦即提交）；`mgr set <mod> <key> <val>` | 写 config.txt（保留注释）+ 热重载，即时 |
| 单项重置 | 每个配置行右侧"重置"按钮；`mgr reset <mod> <key>` | 删该键（保留注释）回到 schema 默认/隐式默认 + 热重载，即时 |
| 清单成员 | "加入清单/移出清单"；`mgr add|remove <mod>` | 下次重启 |
| 日志/状态/自检 | "查看日志"、`mgr log/info/list/selftest` | 即时 |
| 导入/卸载三方 Mod | 左上"导入 Mod" / 右侧"卸载 Mod"；`mgr import\|uninstall` | 统一支持代码/数据/混合包，保护内置/社区目录，覆盖升级保留配置 |
| 在线检查更新与一键升级 | 顶部右上"检查更新"；`mgr update open\|check\|apply\|mock\|status` | 隐藏 TLS 1.2 子进程探测 GitHub Release、SHA-256 校验与锁安全替换（官方/社区 Mod 随套件原子更新，个人配置与三方包 100% 保留） |
| 7 维三方兼容检测 | 列表行徽章/状态卡/详情页诊断卡；`mgr compat all\|<id>` | 针对非 GitHub 集成三方 Mod 检测 API/依赖/冲突/游戏版本/运行态；`不兼容` 条目启用前弹窗二次确认（支持 `force` 强行启用） |
| 快捷键管理直达 | 顶部右上角"快捷键管理"（F11） | 一键切换至全局快捷键管理中心 |
| 启动健康弹窗 | 启动稳定进入主菜单后自动提示（可配置 `startup_tip`）；`mgr banner` | 汇总入口链/代码 Mod/异常/数据 Mod 状态，异常态直达排查或反馈 |
| 问题反馈与诊断打包 | 顶部右上角"问题反馈"（或启动报错卡"反馈问题"）；`mgr feedback open|saves|preview|pack` | 玩家授权后本地生成脱敏 `.zip` 至 `<游戏根>\BugReports\`，支持可滚动下拉选择（分类/关联 Mod/含真实时间的存档）、1 帧隐屏抓图与绝不覆盖真实存档的临时快照，并引导提交至 GitHub Issue |

**自我保护**：管理器自身不能被停用或移出清单（界面与 REPL 均拒绝）。

## 界面布局（1920×1080 全屏，参考原设置页 GameSetting 的逻辑与布局）

> 共享 UI 基础设施：`Common\src\Ngui.cs` + `Common\src\UiKit.cs`；
> 验收清单/踩坑手册：`Common\docs\ui-build-playbook.md`（其他 UI Mod 直接复用）。

- **入口**：系统菜单第 4 块木牌"Mod管理"（系统设定之下；原 4-6 块下移一槽），
  复制原木牌的 pivot/锚点/标签样式（43 号+阴影+渐变），同款 TweenPosition 同步滑入；
  点击经游戏自己的 `UISystem.FormClose()` 关闭原菜单后打开管理器。
- **主面板充满窗口**：背景=原设置纹理裁剪重组（标题带/青横线/木框）+不透明底。
  标题分区留白：分区标题行 / Mod 名+优先级行 / 作者行 / 介绍行（自动换行）。
  **左 Mod 列表、右配置+日志均为可滑动裁剪区**（拖拽/滚轮，SoftClip 子面板），
  新增 Mod/配置键自动扩容，无需分页。行内列对齐：左=名称+青框红勾复选框(启停)+
  状态+▲▼+优先级；右=键名+控件（bool 复选框 / 数值±步进+蓝色比例条 / 青框输入条 /
  enum 循环）。底栏不重叠：反馈 | 排序 | 重载 | 日志 | 启动加载 | 清单 | 游戏原位"確定"。
- 红勾/绿钮贴图取自原设置页（`assets\check.png`、`assets\btn-green.png`）。
- 排序机制：游戏共用 UI Root 单一 UIPanel（widget depth 排序），管理器深度=全场最大+10。
- **分辨率适应**：UIRoot 为 Constrained(1920×1080 fit-both)，非 16:9 会露出更大设计空间；
  面板按实测可见设计空间参数化布局（横 F/列 K/纵 Hv），分辨率变化时原地重建。
  已实测 1280×720 / 1600×900 / 1920×1080 / 1280×1024 / 1920×1200 / 2560×1080 / 1024×768。
  注意：游戏自身在切分辨率时可能重播片头电影覆盖层（按键可跳过），属游戏行为。
- 热键 F9 / REPL `mgr open|close|toggle` 亦可开关面板；`mgr res <w> <h>` / `mgr uiinfo` 供分辨率排查，`mgr world` 查大地图世界状态探针。

## 文件

```
Mods\
  manager.txt               管理器状态（folder|enabled|priority），公共 Runner 门控依据
  mods.txt                  清单（行序=加载顺序；管理器保注释重写）
  ModManager\
    config.txt              自身配置：hotkey=F9 / startup_tip / update_check / update_mirror / log_lines / log
    config.schema.txt       自身配置 schema
    modinfo.txt             展示元数据
    src\Payload\            Bootstrap/ManagerConfig/ModRegistry/ModOps/ManagerUI/Commands
                            FolderPicker/VanillaBugFix/StartupBannerUI/StartupReport
                            BugReportCore/FeedbackHelper/FeedbackCollector/FeedbackUI
                            UpdateCore/UpdateHelper/UpdateUI
                            （Ngui/UiKit/ZipCreate/SemVer/CompatChecker 在 Common\src，编译进负载）
    payload\ModManager.dll  负载
    docs\design.md          设计契约
    analysis\               本轮 REPL 取证（UISystem/图集/UIInput/IL 等）
    tools\Send-Cmd.ps1      REPL 便捷包装
    build.ps1               构建包装
```

其它 Mod 新增两个可选文件：`config.schema.txt`（键类型/范围/选项，驱动配置编辑器）、
`modinfo.txt`（name/version/author/description）。无 schema 时按键=值原始编辑。

## 构建 / 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\ModManager\build.ps1          # 编译负载（公共 src + 本 Mod src）
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\Common\tools\Test-Manager.ps1 # 游戏外文件契约测试（73 项）
# 游戏内经 Steam 重启后：
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\ModManager\tools\Send-Cmd.ps1 "mgr selftest"
powershell -NoProfile -ExecutionPolicy Bypass -File Mods\ModManager\tools\Send-Cmd.ps1 "mgr list"
```

公共层配套改动（编译进所有负载）：`ManagerState/ModManifest/ConfigSchema/ConfigFile`
+ Runner 门控（0.5s 轮询 manager.txt）+ `ModEntry.Hooks`（跨程序集热重载）+
REPL `reload`/`gate`。详见 `Mods\Common\docs\architecture.md` §7。