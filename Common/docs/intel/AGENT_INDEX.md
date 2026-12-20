# AI Agent 快速导航索引（v1.0.3.1 原版数据契约）

> **受众**：AI Agent、自动化脚本、Mod 开发者与数据校验器。  
> **人类玩家请直接阅读**：[`Mods/Common/docs/guides/README.md`](../guides/README.md)（通俗攻略版）。

本索引将《侠客风云传》v1.0.3.1 原版情报收敛为 **两层**：
1. **机器直读 JSON 事实库**（`data/*.json`）—— 低 Token、无歧义 ID/数值/条件/获取链，适合脚本查询、一致性检查、游戏内百科数据编译；
2. **机制与 IL 取证规格书**（本目录 `*.md`）—— 精确字段名、方法签名、枚举语义与代码怪癖，适合写纯反射 C# 3.0 Mod 或验证边界行为。

---

## 一、快速查询路由（按任务找文件）

| 你要查/做什么 | 优先读 JSON（机读） | 补充读 MD（机制/IL 契约） |
|---|---|---|
| 全部 60 门主角武功招式、3 招数值、状态、加成属性与获取链 | [data/martial-arts.json](data/martial-arts.json) | [martial-arts.md](martial-arts.md) |
| 全部 14 本主角内功、1\~10 级成长总属性、被动词条与获取链 | [data/neigong.json](data/neigong.json) | [martial-arts.md](martial-arts.md) |
| 全部 209 件装备（武器/防具/饰品）、37 图纸、96 打铁配方与获取链 | [data/equipment.json](data/equipment.json) | [equipment.md](equipment.md) |
| 14 天书策略 + 2 基础策略、前置/解锁双阶段条件 | [data/tactics.json](data/tactics.json) | [tactics-and-titles.md](tactics-and-titles.md) |
| 全部 25 个天赋（开局 16 + 解锁 9）、解锁条件与效果元组 | [data/talents.json](data/talents.json) | [talents.md](talents.md) |
| 全 67 商店（养成 10 期轮换含精确回合 + 57 大地图商店） | [data/stores.json](data/stores.json) | [world-quests-and-stores.md](world-quests-and-stores.md) |
| 全 111 个地图宝箱（难度、钥匙、奖励解码） | [data/chests.json](data/chests.json) | [world-quests-and-stores.md](world-quests-and-stores.md) |
| 全 42 个称号获取来源 | [data/titles.json](data/titles.json) | [tactics-and-titles.md](tactics-and-titles.md) |
| 全 208 条闲逛事件（回合窗、截止回合、条件、标签、人物、奖励） | [data/wander-events.json](data/wander-events.json) | [develop-mechanics.md](develop-mechanics.md) · [events-catalog.md](events-catalog.md) |
| 四城支线（含杜康村全量）、忘忧谷七艺、可入队队友与动物伙伴 | [data/world-quests.json](data/world-quests.json) | [world-quests-and-stores.md](world-quests-and-stores.md) · [routes-and-quests.md](routes-and-quests.md) |
| 33 主线结局、六大路线分流、子结局与红颜事件链 | — | [endings.md](endings.md) · [heroines.md](heroines.md) · [routes-and-quests.md](routes-and-quests.md) |
| 421 件礼物 × 46 NPC 好感增减与天赋缩放 | — | [gifts.md](gifts.md) |
| 164 条成就与 32 条「江湖历练」去重/计数规则 | — | [achievements.md](achievements.md) |
| 11 类小游戏机制、时间缩放与结算 IL | — | [minigames.md](minigames.md) |
| 275 文考 + 237 对话问答结构 | — | [qanda.md](qanda.md) |
| 引擎调色板、字体、立绘与 NGUI 构建规范 | — | [ui-style.md](ui-style.md) · [../ui-build-playbook.md](../ui-build-playbook.md) |

---

## 二、核心机制速查（防 AI 幻觉红线）

1. **养成历法**：`PlotData` 共 **180 回合**，每月 **5 旬**（`m_iMonthInterval` ∈ `{0=初, 1=上旬, 2=中旬, 3=下旬, 4=底}`），第 1 回合 = `1年9月初`，第 180 回合 = `4年8月底`；光棍节商店固定在第 `12 / 72 / 132` 回合。
2. **条件码切勿混用**：
   - `DevelopQuestData.iCondition`：`2=好感, 3=基本功, 4=武艺, 5=生产, 6=艺能, 7=回合闭区间(m_iPlotRound+1), 9=事件已完成, 11=物品, 13=收集已完成, 14=事件未完成, 15=基础属性, 16=天赋`（`102..116` 为反向）。
   - `QuestDataManager.sOConditions`：`1=基础属性, 2=基本功, 4=生产, 5=艺能, 6=NPC好感, 7=物品, 9=已收集, 10=未收集, 11=金钱, 12=武艺`。
3. **养成回合偏移怪癖**：正常事件 `UIDevelop.DevelopQuestDataOpenClick` 用 `m_iPlotRound + 1`（1-based）；紧急事件 `UIEmergency.SetEmergencyQuest` 对 `cond 7` 用原始 `m_iPlotRound`（0-based），比正常事件晚 1 回合。
4. **武功与装备字段避坑**：
   - 武功大类由 `RoutineData.iWearAmsType`（col 3：`1拳/2指/3腿/4剑/5刀/6棍/7短柄/8暗器/9琴/14双武`）决定，**不是** `iRoutineType`（col 11）。
   - 武功隐藏属性伤害加成在 `RoutineData.sSpecialAdd`（col 12：`组,索引`）与 col 13（加成百分比）。
   - 96 条打铁配方在 `AlchemyProduceData`（`iType=2`），成品物品 ID 在 `AlchemyScene.iSuccessItemID`（col 5），不在 `BlacksmithData`（仅 19 条早期配方）。
   - 宝箱奖励除 `TreasureBox.iRewardID`（col 6）外，还有直发物品列 `TreasureBox.iItem`（col 7，如骨尺剑/潜蛟/齐天棍）。
5. **版权与入库红线**：
   - 严禁将 `AnswerHighlight/analysis/textfile-*.txt`、`Common/docs/intel/reverse/`、原始完整对白剧本、游戏纹理/立绘提交入库。
   - `data/*.json` 仅保留事实性 ID、名称、数值、条件表达式与解码来源链。

---

## 三、数据再生与一键校验命令

```powershell
# 1) 从本地 TextFiles 与电影转储全量重生成 data/*.json
node Mods\Common\tools\intel\extract-codex.js

# 2) 一键校验全部 JSON Schema、跨表引用完整性、版权对白零泄漏与全部 Markdown 链接
node Mods\Common\tools\intel\validate-intel.js

# 3) 重生成养成事件净版总表（不含对白原文）
node Mods\Common\tools\intel\gen-develop-catalog.js --clean
```

字段详细契约见 [data/schema.md](data/schema.md)。
