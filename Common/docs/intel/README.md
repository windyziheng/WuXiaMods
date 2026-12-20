# 游戏情报库 · AI 机读与技术取证层（侠客风云传 v1.0.3.1 原版）

本仓库的游戏数据与攻略知识已重构为**双轨体系**：

| 轨道 | 目录 | 面向受众 | 特点 |
|---|---|---|---|
| **轨道一：技术取证 & AI 机读层** | **`Common/docs/intel/`**（本目录） | AI Agent、Mod 开发者、自动化校验与工具管线 | 10 份标准化 JSON 事实数据集（`data/*.json`）+ 精确 IL/字段/条件码规格书，零歧义、低 Token、可机检 |
| **轨道二：真实玩家攻略层** | [**`Common/docs/guides/`**](../guides/README.md) | 真正游玩《侠客风云传》的玩家 & 线上攻略知识库 | 通俗易懂、有人味、带防错过红线与实战点评，100% 由轨道一实测数据兜底 |

> **AI Agent 入口**：直接阅读 [**AGENT_INDEX.md**](AGENT_INDEX.md) 与 [data/schema.md](data/schema.md)。  
> **数据基准**：`Config\TextFiles` v1.0.3.1 原版表（全部数据 Mod 停用）+ 33 场景电影转储 + 运行时反射/IL 取证。  
> ⚠️ 本目录与 `data/` 仅包含**机制描述与结构化事实元数据**，不含游戏原始对白剧本或美术资源。原始产物（IL 反汇编全文、电影转储、全表 dump、REPL 回执、截图）仅留本地 `reverse/`（已 gitignore）。

---

## 一、AI 机读数据集（`data/`）

由 [`extract-codex.js`](../../tools/intel/extract-codex.js) 生成，经 [`validate-intel.js`](../../tools/intel/validate-intel.js) 校验：

| 文件 | 覆盖规模 | 内容摘要 |
|---|---|---|
| [data/schema.md](data/schema.md) | 契约文档 | 全部 JSON 字段定义、属性/武器枚举解码 |
| [data/martial-arts.json](data/martial-arts.json) | 60 门武功 | 主角全可习套路（3 招数值/状态/加成属性%/秘籍/全获取链） |
| [data/neigong.json](data/neigong.json) | 14 本心法 | 1\~10 级成长总属性、被动词条、隐藏真元护体、全获取链 |
| [data/equipment.json](data/equipment.json) | 209 装备 + 37 图纸 + 96 配方 | 武器 9 系/防具/饰品全属性、商店/宝箱/挖矿/打铁/事件全来源（208/208 可获取 100% 覆盖） |
| [data/tactics.json](data/tactics.json) | 14 天书 + 2 基础 | 策略点、效果、双阶段前置与解锁紧急事件全条件 |
| [data/talents.json](data/talents.json) | 全 25 天赋 | 开局 16 + 解锁 9 的组别、解锁口径与底层效果元组 |
| [data/stores.json](data/stores.json) | 全 67 商店 | 养成 10 期轮换商店（含精确回合/历法）+ 57 处大地图商店与 NPC |
| [data/chests.json](data/chests.json) | 全 111 宝箱 | 按地图归类、开箱类型/难度、奖励与直发物品全解码 |
| [data/titles.json](data/titles.json) | 全 42 称号 | 称号描述与获取来源 |
| [data/wander-events.json](data/wander-events.json) | 全 208 闲逛事件 | 地点池、回合窗、历法、条件、标签、关键人物与核心奖励 |
| [data/world-quests.json](data/world-quests.json) | 四城 + 七艺 + 同伴 | 杜康/洛阳/杭州/成都/乐山任务、忘忧七艺按钮、全部可入队同伴含 5 只动物伙伴 |

---

## 二、技术规格与机制文档（本目录 `*.md`）

| 主题 | 文档 | 内容 |
|---|---|---|
| **AI 总导航** | [AGENT_INDEX.md](AGENT_INDEX.md) | AI Agent 按任务路由查询表、防幻觉红线、一键校验命令 |
| **总览** | [overview.md](overview.md) | 六项核心逆向调查整合版 |
| **武功与内功** | [martial-arts.md](martial-arts.md) | 60 套路 + 14 心法列语义、`sSpecialAdd` 隐藏加成与勘误 |
| **装备与打铁** | [equipment.md](equipment.md) | `ItemData` 属性码、96 打铁配方真实表、挖矿宝箱与宝箱直发列 |
| **天书/称号/动物** | [tactics-and-titles.md](tactics-and-titles.md) | 14 天书双阶段紧急事件链（含唯我毒尊互斥与惺惺相惜核查）、42 称号、5 动物伙伴 |
| **商店/宝箱/四城** | [world-quests-and-stores.md](world-quests-and-stores.md) | 养成 10 期商店轮换、111 宝箱地图分布、四城支线前缀与忘忧谷课程链 |
| **全 25 天赋** | [talents.md](talents.md) | 开局 16 + 可解锁 9 完整机制、解锁判定代码与天生废柴勘误 |
| 结局 | [endings.md](endings.md) | 33 个主线结局的达成条件、六大路线分歧、战斗胜负表、子结局结算规则 |
| 女主攻略 | [heroines.md](heroines.md) | 10 女主 + 仙音/夜叉/薇霓/沈澜 + 8 个组合结局：事件链、条件、关键选项 |
| 送礼好感 | [gifts.md](gifts.md) | 421 件礼物 × 46 个可追踪 NPC 的好感增量、天赋缩放、体力消耗 |
| 江湖历练/成就 | [achievements.md](achievements.md) | 「江湖历练」= 成就第三页签；164 条成就条件、计数与去重规则 |
| 养成事件 · 机制 | [develop-mechanics.md](develop-mechanics.md) | 事件五类触发入口、条件码表、每月 5 旬历法、演出类型、奖励分发、任务/收集写入 |
| 养成事件 · 总表 | [events-catalog.md](events-catalog.md) | 2091 条事件分类表（180 回合日程 / 紧急 / 闲逛 / 路由 / 战斗 / 小游戏） |
| 路线与任务 | [routes-and-quests.md](routes-and-quests.md) | 地图任务条件码、六线分流结构、结局 4/5 不可达实证、朝廷线沈澜/薇霓判定 |
| 小游戏 | [minigames.md](minigames.md) | 挖矿/采药/宝箱/打猎/钓鱼/打铁/炼丹/厨艺/花卉/针灸/拼图 机制与结算 |
| 题库问答 | [qanda.md](qanda.md) | 文考 275 题 + 对话问答 237 题的结构与覆盖范围 |
| UI/立绘风格 | [ui-style.md](ui-style.md) | 引擎与 UI 框架、美术风格、调色板、字体、资源组织与覆盖机制 |

---

## 三、入库政策与证据复现

| 类别 | 位置 | 是否入 git |
|---|---|---|
| 机制/数值文档 + 结构化 JSON 事实库 | `Common/docs/intel/*.md`、`Common/docs/intel/data/*.json` | ✅ 入库 |
| 面向真实玩家的通俗攻略库 | `Common/docs/guides/*.md` | ✅ 入库 |
| 取证、提取与校验脚本 | `Common/tools/intel/` | ✅ 入库 |
| IL 反汇编全文、电影全量转储、原版表 dump、REPL 回执、截图 | `Common/docs/intel/reverse/`、`AnswerHighlight/analysis/` | ❌ **仅本地**（`.gitignore`） |

```powershell
# 全量重生成 10 份 AI JSON 数据集（依赖本地 textfile-*.txt 与 reverse/movies/）
node Mods\Common\tools\intel\extract-codex.js

# 一键校验 JSON Schema、引用完整性、零版权对白泄漏与全部文档链接
node Mods\Common\tools\intel\validate-intel.js

# 养成事件净版总表
node Mods\Common\tools\intel\gen-develop-catalog.js --clean
```
