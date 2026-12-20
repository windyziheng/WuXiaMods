# AI 机读数据集 Schema 契约（`Common/docs/intel/data/`）

本目录包含由 [`extract-codex.js`](../../../tools/intel/extract-codex.js) 直接从《侠客风云传》v1.0.3.1 原版表与 33 场景电影转储生成的 **10 份标准化 JSON 数据集**。
所有文件共享统一元信息头 `_meta`：

```json
{
  "_meta": {
    "gameVersion": "1.0.3.1",
    "source": "Tale of Wuxia vanilla TextFiles + 33 scene movie dumps",
    "generator": "Common/tools/intel/extract-codex.js",
    "generatedAt": "YYYY-MM-DD"
  }
}
```

---

## 一、数据集清单与结构契约

### 1. `martial-arts.json`（60 门主角可习武功）
- 顶层：`count: 60`, `unused70xxx: [{id, name}]`（未投放的 70000/70027/70036）, `items: MartialArt[]`
- `MartialArt` 字段：
  - `id` (int): `RoutineData.iRoutineID`（`70001..70060` + `10708 杜康鸡神功` + `10709 无敌极限流`）
  - `name` (string): 武功名称
  - `category` (string): 按 `iWearAmsType`（col 3）解码的 10 大流派（拳掌/指爪/腿法/剑法/刀法/棍法/短柄/暗器/琴功/双武）
  - `wearWeaponType` (int) / `wearWeaponName` (string): 装备武器类型约束
  - `routineType` (int): `RoutineData.iRoutineType`（col 11）
  - `specialAdd` (`{propGroup, propIndex, propName, percent}` | null): 隐藏伤害加成属性与百分比（col 12\~13）
  - `expTier` (int): 修炼经验档位（`sExp`，1\~4）
  - `skills` (`Skill[]`): 1\~3 招，每招含 `skillId, name, learnLevel, minDamage, maxDamage, mpCost, cd, range, aoe, targetArea, targetType, afterMove, conditions[{id, name, desc}]`
  - `secretManual` (`{itemId, name, useLimit[]}` | null): 若通过秘籍物品学习（`ItemData.iRecover=20`）
  - `sources` (`Source[]`): 全量获取来源（`develop_talk` / `reward` / `secret_manual`）

### 2. `neigong.json`（14 本主角内功心法）
- 顶层：`count: 14`, `items: Neigong[]`
- `Neigong` 字段：
  - `id` (int): `60001..60014`
  - `name`, `expTier`, `desc`
  - `perLevel` / `maxTotalGain`: `{atk, def, hp, mp, lightExp, poison}`（满级总计为 Lv1→Lv10 共 9 次升级累计值）
  - `hasZhenYuanHuTi` (bool): 是否含通用隐藏词条 `700009 真元护体`（气血 >80% 免疫内伤，全 14 本均为 `true`）
  - `rawEffects`: `BattleNeigong` 原始被动效果元组
  - `secretManual` / `sources`: 秘籍与全量获取链

### 3. `equipment.json`（209 装备 + 37 图纸 + 96 打铁配方）
- 顶层：`counts: {weapons:161, armors:22, accessories:26, blueprints:37, forgeRecipes:96}`, `items[]`, `blueprints[]`, `forgeRecipes[]`
- `EquipmentItem` 字段：
  - `id`, `name`, `slot` (`weapon` | `armor` | `accessory`), `weaponType`, `weaponCategory`
  - `buyPrice`, `sellPrice`, `useLimit[]`
  - `stats`: `{atk, def, crit, dodge, counter, antiCrit, antiCounter, baseProps[], conditions[{id, name, desc}]}`
  - `sources[]`: 涵盖 `store`、`chest_direct`、`develop_talk`、`reward`(任务/宝箱/战斗/电影/地图对话)、`mining_box`(含最低连击与鉴定等级)、`appraisal_box`、`blacksmith`
  - `craftRecipes[]` (可选): 对应打铁配方（`recipeId, needLevel, materials[], blueprintItemId, recipeUnlockSources[]`）

### 4. `tactics.json`（14 天书 + 2 基础策略）
- 顶层：`count: 16`, `items: Tactic[]`
- `Tactic` 字段：`id`, `name`, `desc`, `cost`(策略点), `targetFaction`, `targetType`, `targetWeapon`, `targetWeaponName`, `conditions[]`, `unlock`: `{preludeEventId, preludePool, preludeConditions[], unlockEventId, unlockPool, unlockConditions[], battleId, note?}`

### 5. `talents.json`（全 25 天赋）
- 顶层：`count: 25`, `items: Talent[]`
- `Talent` 字段：`id`, `group` (1工作/2武学/3性格), `groupName`, `name`, `desc`, `isDefault`, `unlockType`, `unlockValue`, `unlockText`, `effects[{type, op, value}]`

### 6. `stores.json`（全 67 商店）
- 顶层：`count: 67`, `developStores[]`(10 个养成轮换商店，含精确 `rounds[]` 与 `dateRange`), `worldStores[]`(57 个大地图/城市场景商店，含开门 NPC)
- 商品项：`{itemId, name, buyPrice, limit}`

### 7. `chests.json`（全 111 宝箱）
- 顶层：`count: 111`, `items: Chest[]`
- `Chest` 字段：`boxId`, `map`, `mapName`, `boxType`(0直接开/1钥匙或任务/2推箱子), `needQuest`, `keyItem`, `moveCount`, `level`, `rewardId`, `rewards[]`

### 8. `titles.json`（全 42 称号）
- 顶层：`count: 42`, `items: Title[]`
- `Title` 字段：`id`, `name`, `desc`, `sources[]`

### 9. `wander-events.json`（全 208 闲逛事件）
- 顶层：`count: 208`, `items: WanderEvent[]`
- `WanderEvent` 字段：`id`, `poolType`(4..12), `location`, `title`, `summary`, `tags[]`, `primaryNpc`, `avatars[]`, `roundStart`, `roundEnd`, `isPermanent`, `window`, `conditions[]`, `endEventType`, `chainNext`, `saveFlag`, `keyRewards[]`

### 10. `world-quests.json`（四城支线 + 忘忧七艺 + 同伴/动物伙伴）
- 顶层：`dukang[]` (`M0005*`), `luoyang[]` (`M0001*`), `hangzhou[]` (`M0013*`), `chengdu[]` (`M0016*`), `lotusButtons[]` (`50001..50008`), `companions[]` (全部 `RewardData type=40` 可入队角色，含 5 只动物伙伴)

---

## 二、通用枚举速查

- **武器/武学大类 (`iWearAmsType` / `iAmsType`)**：`0=无限制/特殊`, `1=拳掌/拳套`, `2=指爪`, `3=腿法`, `4=剑`, `5=刀`, `6=棍`, `7=短柄`, `8=暗器`, `9=琴`, `14=双武`
- **属性分组 (`PROP_NAMES`)**：
  - 组 0（基础）：`0实战, 1武学, 2道德, 3名声, 4悟性, 5气血, 6内力`
  - 组 1（基本功）：`0眼功, 1耳功, 2软功, 3硬功, 4轻功, 5内功`
  - 组 2（武艺）：`0拳掌, 1指爪, 2腿法, 3剑法, 4刀法, 5棍法, 6短柄, 7暗器, 8琴功, 9双武`
  - 组 3（生产）：`0挖矿, 1打猎, 2钓鱼, 3采药, 4炼丹, 5打铁, 6鉴定, 7捉毒, 8厨艺`
  - 组 4（艺能）：`0乐理, 1棋艺, 2毒术, 3医术, 4绘画, 5书法, 6酒艺, 7花卉, 8茶道`
- **招式区域 (`BattleAbility.TargetArea`)**：`0=单体/溅射`, `1=直线`, `2=扇形`, `3=自身周围`
