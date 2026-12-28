# AnswerHighlight · 侠客风云传问答正确答案绿色高亮

在 `Mods\AnswerHighlight\` 下的问答辅助 Mod。游戏里凡是**问答形式的对话**（有一个或多个正确答案），
本 Mod 会**自动把正确选项标成绿色**，方便你一眼看出该选哪个。

- **不修改 `Assembly-CSharp.dll`、不修改存档、不替换任何游戏资源**；全部逻辑以托管插件方式运行在游戏自己的 Mono 域里。
- 与 `AutoMiniGame`（小游戏自动通关）**相互独立**：独立程序集、独立 `config.txt`、独立日志、独立开关。
  关掉任意一个都不影响另一个。
- **答案是运行时读取的，不是写死的**——所以即使选项被随机打乱、即使仙音乐曲问答每次随机播放不同曲子，
  都能自动标对。
- **公共能力（入口链/脚手架/REPL/构建/文档）全部在 `Mods\Common`**，本目录只有问答高亮自己的逻辑。

---

## 覆盖的问答类型（两套系统）

游戏里的问答由两套界面呈现，本 Mod 都覆盖：

| 系统 | 界面类 | 正确答案判据（逆向自游戏 IL + 全量数据扫描） | 高亮方式 |
|---|---|---|---|
| **文考问答** `UIQuestion` | 卷轴答题面板（养成/大地图事件通用，共 3 组 275 题） | `AnswerBtnNode.m_iAnswerType == 1` | 选项文字颜色码 `TextParser.ChangeColor(text,"[00FF00]")`（游戏悬停变红用的同一函数） |
| **对话问答** `UIDevelop`/`UITalk` | 对话气泡选项（237 题：大地图对对子、忘忧谷七贤、节日问答、灯谜、赌奇偶、仙音乐曲等） | 两条判据：①**唯一分支**——错误项共用失败分支、正确项独占成功分支；②**肯定/纠正回应**——正确项回应表扬、错误项纠正（须恰好一肯定+至少一纠正，排除导航对话） | 直接给 `UILabel.color` 染绿（对话选项不吃文字颜色码），保存/恢复原色 |

合计 **512 题**（275 文考 + 237 对话）。全量扫描 `TalkManager` 2022 组 + `MapTalkManager` 4875 组（1266 个多选项节点），
237 个判为问答并全部给出正确答案；导航/送礼/角色扮演对话（无明确对错）不高亮。详见 `Common\docs\intel\qanda.md`。

### 为什么仙音乐曲问答能自动标对

仙音随机播放一首曲子（日/月/星/辰之曲），然后问“这是哪一首曲子”。逆向发现（对话组 `7000023`）：

```
一、日之曲 -> 7000028      二、月之曲 -> 7000027      三、星之曲 -> 7000028      四、辰之曲 -> 7000028
```

- `7000027` = “很好，你果然有些天份，这个琴送给你…”（**答对**）
- `7000028` = “不对不对，看来你今天没有很用心在听！”（**答错**）

游戏把**成功分支挂到本轮随机播放的那首曲子**上，其余三首共用失败分支。
所以“**分支去向唯一的那个选项**”永远是正确答案——无需写死，随曲子变化自动跟随。
（仅当出现“≥3 个选项、恰好 1 个唯一分支 + 其余共用一个分支”的明确问答模式时才高亮，普通二选一对话不会误标。）

---

## 工作原理

注入链、入口分支、Runner/REPL 脚手架等**公共机制**见 `Mods\Common\README.md` 与
`Mods\Common\docs\architecture.md`。本 Mod 在清单 `Mods\mods.txt` 中登记，由共用入口守卫加载：

```
Shim.dll（公共入口）→ Mods\AnswerHighlight\payload\AnswerHighlight.dll
  └→ AnswerHighlight.Bootstrap.Run()（薄壳）→ 公共 ModEntry/Runner
       ├→ Highlight.Tick()      文考问答高亮（本 Mod 逻辑）
       ├→ TalkHighlight.Tick()  对话/仙音问答高亮（本 Mod 逻辑）
       └→ REPL：本 Mod 命令表 + 公共 ReplCore
```

负载缺失或出错时入口自动跳过/隔离，`AutoMiniGame` 完全不受影响。

---

## 安装 / 构建 / 卸载

```powershell
# 构建本 Mod 负载（公共 src + 本 Mod src，包装 Common\build-payload.ps1）
powershell -NoProfile -ExecutionPolicy Bypass -File "Mods\AnswerHighlight\build.ps1"
# 共用入口有改动时才需要重建（清单驱动，通常无需）
powershell -NoProfile -ExecutionPolicy Bypass -File "Mods\Common\build-entry.ps1"
```

**构建/安装后，请在 Steam 里完全退出游戏再重新启动**（直接启动会 Steamworks 未初始化闪退）。
启动后看 `Mods\Common\logs\native.txt`（链 status=8）与本 Mod `logs\native.txt`（status=8 即加载成功）、`logs\mod.log`。

卸载本 Mod：删除 `payload\AnswerHighlight.dll` 或 `Mods\mods.txt` 里对应行（或把 `config.txt` 的 `enabled` 设 0），
其它 Mod 照常。彻底卸载共用入口：`Mods\Common\build-entry.ps1 -Uninstall`。

---

## 配置 `Mods\AnswerHighlight\config.txt`

```ini
enabled=1      # 总开关（0=完全关闭高亮）
question=1     # 文考问答 UIQuestion（275 题，两模式通用）
talk=1         # 对话问答（含仙音乐曲问答）
color=00FF00   # 高亮颜色（NGUI RRGGBB 十六进制），00FF00=绿
log=1          # 详细日志
autodump=0     # 启动时导出完整问答题库到 analysis\（仅调查用）
```

改配置后可经 ModManager（`mgr set`/`mgr reload`）或本 Mod REPL `reload` 热重载即时生效；重启游戏亦可。也可用游戏内 REPL 即时开关（见下）。
另支持公共 `mode.txt` 入口分支（log/types/runner，见 Common 文档）。

---

## 游戏内 REPL

`tools\Send-Cmd.ps1 "命令"`（包装公共客户端，独立通道：`Mods\AnswerHighlight\cmd.txt` → `logs\repl.txt`）。
公共命令（scene/ui/types/members/fields/get/set/call/il/log/…）见 `Mods\Common\docs\repl.md`；本 Mod 专属：

| 命令 | 作用 |
|---|---|
| `highlight on\|off\|status` | 总高亮开关（文考+对话）；返回文考状态 |
| `talk` | 对话高亮状态 |
| `catalog` | 导出全部 275 题文考目录 → `analysis\catalog.txt` / `catalog.tsv` |
| `scanqa` | 全量扫描两套对话库（养成+大地图），逐题判对 → `analysis\qa-scan.txt` / `qa-unclassified.txt` |
| `dumptalk` | 导出当前实时对话问答状态（含仙音）→ `analysis\talk-live.txt` |
| `talkgroup <id>` | 按 id 导出某对话组（含解析后文本），用于核对成功/失败分支 |
| `dumpmovie` | 导出大地图电影事件图 → `analysis\movie-events.txt` |
| `dumpq` / `dumpdata <Type>` / `textfile <name>` | 全量题库/管理器数据/原始文本导出 |
| `il/ilfile/ilall` | 覆写公共命令：反汇编写入 `analysis\` |
| `closeq` | 关闭测试用答题面板（不发奖） |

日志分析与验证（公共）：`Mods\Common\tools\Get-ModLog.ps1`（错误过滤/实时跟踪）、
`Test-ModHealth.ps1`（一键体检）；游戏内 `health` / `errors` / `selftest` 命令。
异常含堆栈持久化在 `logs\errors.log`。

---

## 实测验证

| 场景 | 结果 |
|---|---|
| 文考问答（如“七进七出被曹操激赏的人物”） | 正确项“赵云”绿色 ✓（选项随机打乱仍标对） |
| 仙音乐曲问答（本轮播“月之曲”/“电之曲”） | 正确曲目绿色 ✓，其余黑色；成功/失败分支已核对 |
| 节日问答（元宵节由来） | “汉文帝扫除诸吕之日”绿色 ✓（肯定/纠正判据） |
| 大地图对对子（洛阳/杭州，秋月/祖冲之/绿水长流…） | 全量扫描判对 ✓（唯一分支判据，与实测同源逻辑） |
| 全量扫描 | 1266 多选项节点 → 237 问答全部判对；导航对话不误标 ✓ |
| 关闭高亮 | 恢复原色，不再染色 ✓ |

---

## 目录结构（只剩本 Mod 自己的东西）

```
Mods\AnswerHighlight\
  config.txt              运行配置
  build.ps1               包装 Common\build-payload.ps1
  payload\AnswerHighlight.dll  托管负载（公共 src + 本 Mod src 编译产物）
  src\Payload\            Bootstrap(薄壳)/Config/Highlight/TalkHighlight/Repl(专属命令)/QDump
  tools\Send-Cmd.ps1      包装公共 REPL 客户端
  analysis\               逆向导出：catalog.txt/tsv（275题）、talk-live、movie-events、各类 IL
  ..\Common\docs\intel\qanda.md   问答系统说明与题库（公共情报库）
  logs\                   native.txt / mod.log / repl.txt
```

## 参考
- 公共入口链、安装纪律、排查：`Mods\Common\README.md`、`Mods\Common\docs\`。
- 全部判据来自游戏内 IL 反汇编与运行时观测，见 `analysis\`（本地）与 `Common\docs\intel\qanda.md`。
