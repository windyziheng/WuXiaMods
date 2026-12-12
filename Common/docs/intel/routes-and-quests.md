# 路线分流与任务系统（补查报告）

> 本篇补齐 2026-12 复核时列出的"仍未查清"项：**地图任务系统（条件判定器）**、**六条主线的分流结构与入口**、
> **结局 4/5 可达性复核**、**朝廷线沈澜/薇霓判定链**、**成就界面页签与回放**。
> 证据：`UITalk.QuestOpenCheck/QuestCloseCheck/CheckTalkMsg`、`QuestNode`/`QuestOpenNode`/`FinshQuestNode` 字段、
> `UIAchievement.BtnMoveOnClick`（IL 在本地 `AnswerHighlight/analysis/`）；数据表 `QuestDataManager`、
> 电影图（本地 `reverse/movies/`）。**均为 v1.0.3.1 原版。**

---

## 一、地图任务系统（QuestData）

### 1.1 数据结构

`QuestDataManager` 共 **2073** 条任务（`# lines=2075`）。`QuestNode` 字段：

| 字段 | 含义 |
|---|---|
| `m_strQuestID` / `m_strQuestName` / `m_strQuestTip` | ID / 名称 / 提示（提示常写明"与谁交谈""某前置"） |
| `m_iQuestType` | 0=普通、1=收集类（地图任务几乎全为 1） |
| `m_iOpenTime` / `m_iCloseTime` | 出现的时间窗（0=不限） |
| `m_QuestOpenNodeList` | 开启条件（`QuestOpenNode{m_iCondition,m_strGType,m_iAmount}`） |
| `m_FinshQuestNodeList` | 完成条件（`FinshQuestNode{m_iCondition,m_strType,m_iAmount}`） |
| `m_iGetManager` | 接取时的对话组 ID |
| `m_iQuestIngManager` | 进行中（已接未完成）时的对话组 ID |
| `m_iFinshQuestManager` | 可完成/完成时的对话组 ID |
| `m_iGiftID` | 完成奖励（RewardData ID） |
| `m_iRepeat` | 1=可重复（不自动完成） |

### 1.2 接取流程（`UITalk.CheckTalkMsg(questID)`）

```
QuestOpenCheck 失败            → 该 NPC 不提供此任务（返回 false）
已可完成(QuestCloseCheck 真)   → 播 m_iFinshQuestManager
已接取(CheckQuest 真)          → 播 m_iQuestIngManager
否则                          → PlayerStatus.AddQuest(questID) + 播 m_iGetManager
```

即**地图任务是"和 NPC 对话"接取的**，不是自动弹出；接取后靠条件满足自动完成（见 1.4）。

### 1.3 开启条件码（`QuestOpenCheck`；先判时间窗 `m_iOpenTime ≤ 现在 ≤ m_iCloseTime`）

| 码 | 判定 | 数据中使用次数 |
|---|---|---|
| 1 | 基础属性 g0[GType] ≥ Amount | 16 |
| 2 | 基本功 g1[GType] ≥ Amount | 1 |
| 3 | 套路等级 `GetRoutineLv(GType)` ≥ Amount | 0（代码支持，数据未用） |
| 4 | 生产 g3[GType] ≥ Amount | 3 |
| 5 | 艺能 g4[GType] ≥ Amount | 49 |
| 6 | **NPC 好感** `GetNpcFriendly(GType)` ≥ Amount | 104 |
| 7 | **物品数量** `CheckItemAmount(GType)` ≥ Amount | 834 |
| 9 | **已收集** `CheckCollectionQuest(GType)`（纯布尔，Amount 忽略） | 61 |
| 10 | **未收集** `!CheckCollectionQuest(GType)`（纯布尔） | **4216**（最常用） |
| 11 | 金钱 ≥ Amount | 13 |
| 12 | 武艺 g2[GType] ≥ Amount | 4 |

- 多条条件以 `*` 连接 = **AND**；任一不满足即整体失败。
- **注意：这套条件码与养成 `DevelopQuestData.iCondition` 完全不同套**（那里 6=艺能、7=回合）。看任务表时不要混用。
- 码 10 占绝大多数：任务靠"某旗标尚未收集"来显示，旗标一旦收集任务即消失——这就是地图任务的开关方式。

### 1.4 完成条件码（`QuestCloseCheck`）

| 码 | 判定 |
|---|---|
| 1 | **无条件（自身完成）** |
| 2 | 物品 `GType` 数量 ≥ Amount |
| 3 | 金钱 ≥ Amount |
| 6 | `PlayerStatus.TimeToCheck()` 返回真（时间到）后完成 |
| 8 | 当前时辰 == Amount |
| 9 | 另一收集 `CheckCollectionQuest(GType)` 为真 |
| 其他/缺省 | 同 1（自身完成） |

**完成 = `PlayerStatus.AddCollectionQuest(questID)`**（任务 ID 写进 `m_CollectionList`）。
仅当 `m_iRepeat == 0`、且是最后一个完成条件、且尚未收集时才写；
`m_iRepeat == 1` 的任务不会自动完成（可重复接取）。

> 也就是说：**"任务完成"与"收集旗标"是同一套东西**。这就是为什么结局/女主条件里的 `(6,0,XXXX)` 既可能是任务 ID、也可能是收集 ID。

---

## 二、六条主线的分流结构

### 2.1 分流是怎么实现的（结论）

- 各线由一组 **`M00xxxxxx` 地图任务**串联推进，任务名自带路线前缀，例如：
  - 龙王线 **30 条**：`M00202006 龍王線_加入天龍教`（提示"觸發天龍教大廳前"）、`M00202001 龍王線_殺死荊棘`、
    `M00202021 龍王線_造反殺龍王`、`M00191008 龍王線_收服各派`、`M00042003 龍王線_逍遙谷暫時擋` 等。
  - 朝廷线：`M00130101 一入杭州-誠王進城`（提示"杭州的任務起始都用該任務作檢查"）、
    `M00131006 破廟柯降龍加入（大忠線）`、`M00281001 靈隱寺會見陳公公`、`M00080001~8 進入海鯊幫（東廠線）`、
    `M00080006~8 海鯊幫劇情（大忠線）` 等（含"東廠"字 47 条、含"大忠"字 36 条）。
  - 天王线：`M99000107 天王線_天龍教擋門`、`M99000111/112 天王線幫助鑄劍山莊/幫助蕭遙等人`、
    `M99000121 天王線還易筋經` 等。
- **真正"播电影"的是场景里的 `MovieEventTrigger`（预制体/场景资源侧）**，不在 Config 数据表中。
  因此"走到天龍教大厅触发加入剧情"这类**时空定位条件无法从表推导**，只能从任务提示（`sQTip`）与电影组描述还原。
- 能确定的是**终局入口**（各线最终战/结局组的上游），见 2.2。

### 2.2 各线终局入口（电影图实证）

| 线 | 入口组 | 上游 |
|---|---|---|
| 盟主 | `22040001` 決戰天龍教_開場 | ← `20006003` 盟主進攻天龍、`23460006` 榮登盟主 |
| 盟主·圣堂 | `22620001` 聖堂結局_入場 | ← `20420005` 北丑授鑰 |
| 霸主(龙王) | `22020006` 加入天龍教 | 组内 4 个 `SetQuest REMOVE`（M00202006/M00191011/M00202035/M00042003）：**接取并完成入教任务后清除这 4 个挡门任务** |
| 天王 | `22080001` 雙天決戰 | ← `29980053` FINAL BATTLE SKY |
| 朝廷·东厂 | `23000006` 宝藏岛抉择 | ← `23000005`、`29980046`、`Reward20 800010` |
| 朝廷·大忠 | `23000009` 宝藏岛抉择 | ← `23000008`、`Reward20 800015` |

> `Reward20 = (20, 电影组ID, 0, 0) → PlayerStatus.CheckMovieAndPlay`（条件满足才播）。
> 800010/800015 分别是宝藏岛两场战斗的胜利奖励，所以朝廷线抉择由**打赢某场战斗**进入。

---

## 三、结局 4 / 5 可达性复核（原为"推测"，现为实证）

### 3.1 结论

在 v1.0.3.1 **不可达**。两处触发节点既不是组入口、也没有任何入边：

| 结局 | 触发节点 | 组入口 | 该节点入边 | 判定 |
|---|---|---|---|---|
| 4 | `23000006` N122（SetRewardIndex 800018） | 组入口 = N118/N119/N126/N128 | N122 ← N121；**N121 入边=0 且非入口** | 不可达 |
| 5 | `23000009` N98（SetRewardIndex 800019） | 组入口 = N15/N91/N102/N104 | N98 ← N97；**N97 入边=0 且非入口** | 不可达 |

- 全局扫描：`SetRewardIndex` 中 `800018`/`800019` **仅这两处**，无其它播放点。
- 两个抉择点的实际选项（`TextOutOption`）只通向另外两条路：
  - 东厂 `23000006` N117：①继续助诚王 → N127 → 战斗链 → 结局16；②别无奢求 → N123 → 结局7。
  - 大忠 `23000009` N72：①入朝为相 → N103 → 战斗链 → 结局14；②多谢前辈厚意 → N101 → 结局7。
- 即结局 4/5 是**旧版"直接给结局"的遗留分支**，现版本被战斗链后的 16/14 取代。

### 3.2 方法论与数据质量（重要）

初次复核时结论相同，但当时基于**有缺陷的解析**；本次已修正并重算：

- 电影转储 929 个组（33 场景），其中 **89 个组 ID 在多个场景重复**（同一组数据被复制到多个场景，比对时需按场景取一份）。
- **QDump 未转义字符串内的换行**：含换行的对白会把一条节点记录拆成多行，旧解析器因此丢失该节点后半段字段
  （`NextNodeID`/`iOption*` 等），可能误判"无入边"。
- 已新增 `Common/tools/intel/movielib.js`：按"下一条 node/组头"为界把续行拼回，4 个脚本统一改用它。
  重算后**结局集合与触发点数量不变**（27 个触发点 / 21 个可用结局 ID），4/5 仍为孤儿——结论稳健。

---

## 四、朝廷线：沈澜 / 薇霓 的判定链（补全）

`M0039` 有四个"最终结局"组，由 `Reward20` 或前一组 `PlayNextMovie` 进入：

| 组 | 名称 | 上游 | 关键判定 |
|---|---|---|---|
| `23990007` | 最終結局_有薇妮（大忠） | Reward20 500079 | N84 `CheckQuest(7910058 追沈澜)` → 85/99；N139 `SetCollection M99000168`（黃沙紫衣） |
| `23990008` | 最終結局_沒薇妮（大忠線） | Reward20 500080 | N46 `CheckQuest(7910058)` 真→139 / 假→136（进红颜链）；N139–N149 依次查 11 个女主标记 + 收集 10015003，全无 → N160 沈澜告白 → N181 抉择 |
| `23990017` | 最終結局_有薇妮（東廠線） | Reward20 500084 | N84 `CheckQuest(7910058)`；N184 `SetCollection M99000168` |
| `23990019` | 最終結局_沒薇妮2（東廠線） | ← `23990018` PlayNextMovie | 与 23990008 同构；N181 抉择，N278 `SetCollection M99000168` |

**N181 四选项**（原文）：①"因为我是个傻蛋" → N203（→ 结局17 紫兮衣衣）；②"我觉得…你很可怜…"；③"我答应了湘芸会照顾你……"；④"我在你爹娘的坟前发过誓了……" → 205/236/238（→ 结局14/16 并记 `M99000168`）。

要点：
- **结局17（子结局口径的"紫兮衣兮"）要求**：没追薇霓 + **有追沈澜(7910058)** + **11 个女主标记与 10015003 全无** + 选①。
- 只要有任一其他红颜，或选②③④ → 走 14/16，并写 **`M99000168` 黃沙紫衣**（= 子结局 78「攻略沈澜失败」）。
- 有薇妮组同样会写 `M99000168`（N139/N184），说明**"有薇霓"与"追到沈澜"互斥**：攻略薇霓就记黄沙紫衣。
- 薇霓标记 `M99000169` 的设置点在 M0011/M0039 的"有薇妮"分支电影（`紀錄有追薇霓`），与本节四组互为印证。

---

## 五、成就界面：页签与回放（原为"推断"）

`UIAchievement`（本机 `AnswerHighlight\analysis\il-UIAchievement.txt`（本地））：

- **页签标题按 `m_iType` 绑定**（`IL_005C–00C8`）：
  `0 → 911143 武林通鉴`、`1 → 911144 侠客风云`、`2 → 911145 江湖历练`。
  ⇒ 之前"按顺序推断"的页签对应**现已证实**：**江湖历练 = iType 2 分类**。
- 分页：`m_iNowPage * m_iCountOnePage + m_iIndex` 取条目（`BtnNextOnClick`/`BtnPrevOnClick`），
  `m_iMaxPage = 总数 / 每页数`。
- 条目有 `m_strEndMove != "0"` 时才显示"回放"按钮（`SetAchiNodeData`）。
- **回放行为按 `m_iCheckType` 分流**（`BtnMoveOnClick`）：
  - `0` 或 `1`（主结局/子结局成就）→ `UIEnd.PlayEnd(Parse(m_strEndMove), 1)`，**iType=1 测试模式**（不写成就/周目）。
  - `10`（养成事件收集）→ 从 `2dtexture/gameui/develop/developtalkevent/<m_strEndMove>` 载图（`DevelopQ_xxxx` 是**图片名**，不是结局 ID）。
  - 其它 → 从 `2dtexture/gameui/achievement/<m_strEndMove>` 载图标（`AchiXXXXX`）。
- `TreasureBox.CheckAchievement()` 经 dump 证实是**空方法**（仅 `ret`）——宝箱协程里对它的调用无副作用。
- `RewardDataManager.GetMapRewardNode` = 按 `m_iRewardID` 线性查找；
  `CheckRewardHaveChangeScene(rewardID)` = 遍历元组判断是否含换场景类型（供地图侧预判）。

---

## 六、已关闭 / 仍存的边界

**已关闭**：QuestData 条件判定器与完成码；地图任务接取机制；结局4/5 可达性；朝廷线沈澜/薇霓判定；
成就页签绑定与 iEndMove 回放语义；宝箱 CheckAchievement（空方法）；GetMapRewardNode/CheckRewardHaveChangeScene。

**仍存的边界**（属资源侧或引擎约定，表/IL 无法给出）：
1. **进入各线的时空触发点**：由场景内 `MovieEventTrigger` 预制体决定，Config 表只有任务提示文字。
   要做完整"路线时刻表"，需解析场景资源（超出本情报库范围）。
2. **各线在养成期的第一步**（何时出现"加入天龍教/救天王/助诚王"对话）同样依赖场景触发器。
3. `Mathf.RoundToInt`（银行家舍入）为 Unity 引擎约定；地图驿站入口按钮的门控未逐一回溯；
   天赋槽装备/互斥规则未验证。均不影响已给出的数值与条件结论。
