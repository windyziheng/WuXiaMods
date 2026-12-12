# 游戏情报库（侠客风云传 v1.0.3.1 原版）

本目录是本项目对《侠客风云传》（Tale of Wuxia）v1.0.3.1 **原版数据**的机制调查与结构化整理，
面向"改 Mod 前先搞清原版规则"的场景：数值、条件、触发链、事件表。

- **数据基准**：`Config\TextFiles` 原版表（全部数据 Mod 停用）+ 运行时反射/IL 取证。所有结论附行号证据，见各文档。
- **适用版本**：v1.0.3.1（Steam AppID 377530）。其它版本（含 v1.0.2.x、玩家自制整合版）不保证一致。

> ⚠️ 本目录中的文档全部为**机制描述与事实整理**，不含游戏原始资源文件。
> 逆向取证的**原始产物**（IL 反汇编全文、电影节点全量转储、原版数据表 dump、REPL 回执、截图）
> 仅保留在本地 `reverse/`，**不入库**——见下方"入库政策"。

---

## 目录

| 主题 | 文档 | 内容 |
|---|---|---|
| **总览** | [overview.md](overview.md) | 六项调查的整合版：养成系统总览 + 各主题速览 |
| 结局 | [endings.md](endings.md) | 33 个主线结局的达成条件、六大路线分歧、战斗胜负表、子结局结算规则 |
| 女主攻略 | [heroines.md](heroines.md) | 10 女主 + 仙音/夜叉/薇霓/沈澜 + 8 个组合结局：事件链、条件、关键选项 |
| 送礼好感 | [gifts.md](gifts.md) | 421 件礼物 × 46 个可追踪 NPC 的好感增量、天赋缩放、体力消耗 |
| 特殊天赋 | [talents.md](talents.md) | 9 个可解锁天赋的解锁条件（开局自带的 16 个不列） |
| 江湖历练/成就 | [achievements.md](achievements.md) | 「江湖历练」=成就第三页签；164 条成就条件、计数与去重规则 |
| 养成事件 · 机制 | [develop-mechanics.md](develop-mechanics.md) | 事件五类触发入口、条件码表、演出类型、奖励分发、任务/收集写入 |
| 养成事件 · 总表 | [events-catalog.md](events-catalog.md) | 2091 条事件分类表（180 回合日程 / 紧急 / 闲逛 / 路由 / 战斗 / 小游戏） |
| 路线与任务 | [routes-and-quests.md](routes-and-quests.md) | 地图任务系统（接取/开启/完成条件码）、六线分流结构、结局4/5 可达性、朝廷线沈澜/薇霓判定 |
| 小游戏 | [minigames.md](minigames.md) | 挖矿/采药/宝箱/打猎/钓鱼/打铁/炼丹/厨艺/花卉/针灸/拼图 机制与结算 |
| 题库问答 | [qanda.md](qanda.md) | 文考 275 题 + 对话问答 237 题的结构与覆盖范围 |
| UI/立绘风格 | [ui-style.md](ui-style.md) | 引擎与 UI 框架、美术风格、调色板、字体、资源组织与覆盖机制 |

---

## 六项速查（细节见对应文档）

1. **结局**：33 个主线结局由「电影节点 SetRewardIndex → RewardData `(35,结局ID)`」或「战斗失败奖励」触发。
   关键更正：电影 Check 节点是**值 ≥ 阈值 → iOption3**；霸主线 **名声≥500→天下霸图(2)，<500→武林霸主(6)**。
   子结局（女主 CG）**只在 iChildEndPlay=1 的主线结局 {1,3,4,5,7,9,10,13,14,15,16} 通关时结算**。
2. **江湖历练**：不是点数/货币，而是成就系统第三页签（iType=2，32 条特殊成就）。
   进度累计在 Steam 云存档 Round.dat，**去重按存档 GUID**（故"虔诚信徒×3"需 3 个不同存档）。
3. **送礼**：增量 = 物品 `sNpcLike` 的 `(NPCID,值)` 元组（首匹配），无通用基础值；
   实际增量 = `RoundToInt(值 ×(1+天赋%))`；上限 100、−1=未结识；写信固定 +10；养成驿站每次 −4 体力。
4. **天赋**：9 个可解锁。注意 **天生废柴只需任意 1 个乞丐结局**（查成就进度≥1，而非成就所需的 5 种）。
5. **女主**：每人的"攻略成功标记"落库方式不同——对话链 / 战斗**胜利**奖励（type21）/ 电影 SetCollection。
   反直觉点：剑侠情缘需**打输** 200043；风吹雪打赢 200078 后须选"告白"；仙音须**未攻略任何其他女主**。
6. **养成事件**：2091 条；五类入口为「回合到期自动 / 紧急事件 / 闲逛随机 / 忘忧谷定向 / 链式与奖励跳转」。
   条件码 `iCondition` 2–16 正向、102–116 反向，逗号分组为 AND。

---

## 入库政策（重要）

| 类别 | 位置 | 是否入 git |
|---|---|---|
| 机制/数值/条件的整理文档（本目录 `*.md`） | `Common/docs/intel/` | ✅ 入库 |
| 逆向工具（可再生成证据的脚本） | `Common/tools/intel/` | ✅ 入库 |
| IL 反汇编全文、电影节点全量转储、原版数据表 dump、REPL 回执、截图 | `Common/docs/intel/reverse/`、`AnswerHighlight/analysis/` | ❌ **仅本地**（`.gitignore`） |

> 例外：`Common/analysis/ui-style/`（UI 风格取证的文本/IL 笔记，47 个文件）仍在库内，供 `ui-style.md` 逐条引用。

理由：后一类是**游戏内容的复制**（完整对白、数值表）与**逆向分析产物**，涉及版权，不入公开仓库；
前一类是本项目自己的机制描述与事实整理。若需复核某条结论，用下列命令在本地重新生成证据。

## 证据与复现

工具在 `Common/tools/intel/`（需要游戏运行 + AnswerHighlight 的 REPL 通道）：

```powershell
# 1) 导出单表/IL（游戏内 REPL）：写 cmd.txt 后读 logs/repl.txt
powershell -NoProfile -File Common\tools\intel\send.ps1 -Cmd 'dumpdata DevelopQuestData'
powershell -NoProfile -File Common\tools\intel\send.ps1 -Cmd 'il UIDevelop DevelopQuestDataOpenClick'

# 2) 33 场景电影图全量转储（会覆盖 reverse\movies\）
powershell -NoProfile -File Common\tools\intel\dump-movies.ps1

# 3) 结局触发图分析（读 reverse\movies\ → 写 reverse\ending-analysis.md）
node Common\tools\intel\analyze-movies.js

# 4) 女主标记链反查（写 reverse\heroine-chains.md）
node Common\tools\intel\trace-heroines.js

# 5) 养成事件总表
node Common\tools\intel\gen-develop-catalog.js --clean   # 净版 → docs\intel\events-catalog.md（入库）
node Common\tools\intel\gen-develop-catalog.js           # 带对白首句 → reverse\（本地）
```

数据表 dump 落在 `AnswerHighlight\analysis\textfile-*.txt`（UTF-8，制表符分隔，`# lines=N` 首行 + `#列名` 次行）。

## 已知边界

- 结局 4/5 的触发节点在当前版本是孤儿（无入边、非组入口），已做图论复核，确认被 16/14 取代；见 [routes-and-quests.md](routes-and-quests.md) §三。
- 各路线**在场景中的时空触发点**由场景预制体 `MovieEventTrigger` 决定（不在 Config 表内），只能从任务提示与电影组描述还原；分流结构与终局入口已查明，见 [routes-and-quests.md](routes-and-quests.md)。
- ~~薇霓/沈澜判定、QuestData 条件码判定器~~ **已查明**：见 [routes-and-quests.md](routes-and-quests.md) §一/§四。
- 详见 `reverse/review.md`「仍未查清」一节。
