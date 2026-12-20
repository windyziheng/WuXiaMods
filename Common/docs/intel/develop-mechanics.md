# 养成模式事件系统触发语义解码报告

版本：侠客风云传 v1.0.3.1（原版数据，Mods\Library 模组未启用）
命名空间：`Heluo.Wulin`（Unity/NGUI）
证据来源：`Mods\AnswerHighlight\analysis\` 下的 IL dump（`il-*.txt`）与数据 dump（`textfile-*.txt`）；第二批补充 dump 位于 `reverse\repl\`（`il_*.txt`，lead 通过 REPL 执行）；另引用 `Mods\AutoMiniGame\logs\ilall-UIPuzzleGame.txt`、`Mods\ModManager\logs\ilall-QuestDataManager.txt`。
**引用约定**：`il-UIDevelop.txt L7091` 指该 dump 文件的第 7091 行（非 IL 偏移）；数据行号同理。所有数据文件为 CRLF 行尾。
**修订**：第三版（最终）。紧急事件抽取+点击结算（UIEmergency 全）、奖励分发器（DoRewardID 全类型+战斗内 DoReward）、AddCollectionQuest/CheckQuest/CheckItemAmount/IsHaveTalent、按钮状态写入/消费、忘忧谷 m_iNextQuestID 装填、战斗结果闭环、拼图/饮酒胜负写入方、小游戏返回路径（PrefabSmallGameEnd→SmallGameCallBack）、任务接取调用点（MovieEventMap.SetQuest→AddQuest/RemoveQuest）均已解码；DevelopBtnRandomQuest 判定为 v1.0.3.1 死功能；原"死字段"结论（sImage/iPhy）已修正。PlayerStatus.AddQuest/RemoveQuest 本体已补 dump 闭环（§7.3/§11）；剩余仅低优先 D/H（§10）。

---

## 0. 结论速览

- 养成事件总表 `DevelopQuestData` 共 **2091 条数据行**（文件 2093 行 = 2 行头 + 2091 数据；`# lines=2092` 的计数含列名行）。
- 事件触发有五条入口：**回合到期自动演出（PlotData）**、**紧急事件回合（UIEmergency：条件过滤后均匀随机不放回抽最多 3 个）**、**闲逛按钮随机抽取（iType 4–12 池）**、**忘忧谷按钮定向事件（LotusBtnData，对话驱动装填）**、**对话选项/战斗奖励/条件路由跳转**。
- `iCondition` 逗号分组为 **AND（短路）**；条件码 2–16 为正向判定，102–116 为对应的反向/补集判定（109/114 与 14/9 重复）。
- `iDevelopType`（字段 `m_iEndEventType`）是"演出结束后的跳转类型"：0=普通对话收尾，1=拼图小游戏，2=游戏结束，3=进入战斗，5=条件路由（仅 iType=3 节点），6=直跳对话组，8=离开养成去大地图，9=饮酒小游戏；7 为空操作分支（数据未用）。
- `iArg3`（`m_strEndEventValue`）语义随 `iDevelopType` 变化：对话组 ID / 战斗 ID / 下一事件 ID / GoToMapData ID / 小游戏编号。
- `sEndAdd` 双重语义：① iType=3 条件路由失败时的后备事件；② 普通事件对话结束后的**链式下一事件**（经 `m_strOverName` 在 `NextTalkMsg` 消费）。不是结局 ID。
- `sImage` 与 `iPhy` 由 **UIEmergency 消费**：紧急按钮图标=sImage，体力消耗标签=iPhy（文案 200085「体力消耗：」）；普通/闲逛事件不读它们，闲逛体力消耗来自地点按钮 `DevelopBtnData.iPhy`（30001–30009 均为 6）。
- `iSaveQuestID=1` → 事件开场即写入 `PlayerStatus.m_DevelopQuestList`（完成标记）并触发成就检查；`=0` 不记录。
- **战斗奖励类型 21 不直接演出事件**：它置 `m_bDevelopBattle=true`、`m_iDevelopBattleResultID=元组第 3 值（事件 ID）`，回到养成后由 SetInitialState→SetTalkScene 演出并记录完成；**不做条件预检**。类型 35=UIEnd.PlayEnd(arg,0) 直接播结局。
- 紧急事件 iPhy 全 0（免费，门槛恒过）；小游戏返回统一走 PrefabSmallGameEnd→SmallGameCallBack→Start→SetInitialState。
- **DevelopBtnRandomQuest（按钮随机事件表）为 v1.0.3.1 死功能**：Game 无对应属性、全 dump 零引用（§6）。
- **10015003（蓝婷）不是 DevelopQuestData 事件 ID**，而是收集型任务（collection quest）字符串，见 §9.3。

---

## 1. DevelopQuestData 列语义（13 列）

> 注意：地图/收集任务表 `QuestDataManager` 用的是**另一套条件码**（6=NPC好感、7=物品、10=未收集…），与本节 `iCondition` 不同套，见 [routes-and-quests.md](routes-and-quests.md) §一。

加载器：`Heluo.Wulin.DevelopQuestDataManager.LoadFile`（il-DevelopQuestDataManager.txt L1–281）。
表头（textfile-DevelopQuestData.txt L2）：`#iID iType iCondition iArg1 iArg2 iDevelopType iArg3 sImage sBackground sMusic sEndAdd iPhy iSaveQuestID`

| 列 | 表头名 | 字段 | 加载证据 | 语义 |
|---|---|---|---|---|
| 0 | iID | m_iEventID | L41–46 | 事件唯一 ID |
| 1 | iType | m_iEventType | L47–52 | 事件池路由（§2） |
| 2 | iCondition | m_OpenConditionNodeList[].m_iOpenCondition | L53–65, L92–102 | 逗号分隔条件码组（§3） |
| 3 | iArg1 | …m_strOpenConditionValue1 | L66–78, L103–107 | 条件参数 1（字符串，按组对应） |
| 4 | iArg2 | …m_strOpenConditionValue2 | L79–91, L108–112 | 条件参数 2 |
| 5 | iDevelopType | m_iEndEventType | L126–131 | 演出结束跳转类型（§4） |
| 6 | iArg3 | m_strEndEventValue | L132–136 | 跳转目标（对话组/战斗/事件/地图，§4） |
| 7 | sImage | m_strImage | L137–141 | **紧急事件按钮图标**（UIEmergency.SetEmergencyQuest 设为 UISprite.spriteName/hover/normal/pressed，il_UIEmergency_SetEmergencyQuest.txt L520–554）；其他事件不读 |
| 8 | sBackground | m_strBackgroundImage | L143–148 | 背景图名，加载路径 `2dtexture/gameui/develop/developbackground/`（il-UIDevelop.txt L6810–6871） |
| 9 | sMusic | m_strBackgroundMusic | L149–154 | BGM 名（SetBackgroundAudio，il-UIDevelop.txt L6872–6901, L7526） |
| 10 | sEndAdd | m_strEndAdd | L155–160 | 链式下一事件 / 路由失败后备（§5.4/§5.5） |
| 11 | iPhy | m_iPhy | L161–166 | **紧急事件体力门槛/展示值**（UIEmergency 标签 = 200085「体力消耗：」+iPhy；点击时 PhysicalCheck(iPhy) 纯门槛不扣减；**60 条紧急数据全 0**⇒实际免费，§4.2.1）；普通/闲逛事件不读 |
| 12 | iSaveQuestID | m_iSaveType | L167–172 | 1=写入完成列表 m_DevelopQuestList；0=不记录 |

条件三列按逗号拆成平行数组，逐组构造 `OpenConditionNode`（L92–125），组数 = iCondition 的逗号段数。

### 1.1 iType 池路由（互斥）

LoadFile 尾部分发（il-DevelopQuestDataManager.txt）：

| iType | 目标列表 | 证据 | 对应地点按钮 |
|---|---|---|---|
| 4 | m_DevelopFreeQuestList（逍遥谷闲逛） | GetDevelopQuestList L314–319 | 30001 |
| 5 | m_DevelopForestQuestList（森林） | L178–186 / L320–325 | 30002 |
| 6 | m_DevelopLakeQuestList（湖畔） | L187–195 / L326–331 | 30003 |
| 7 | m_DevelopLotusQuestList（忘忧谷） | L196–204 / L332–337 | 30004 |
| 8 | m_DevelopTownQuestList（城镇） | L205–213 / L338–343 | 30005 |
| 9 | m_DevelopFairQuestList（市集） | L214–222 / L344–349 | 30006 |
| 10 | m_DevelopTavernQuestList（酒馆） | L223–231 / L350–355 | 30007 |
| 11 | m_DevelopTeahouseQuestList（茶馆） | L232–240 / L356–361 | 30008 |
| 12 | m_DevelopFightQuestList（比武场） | L241–249 / L362–367 | 30009 |
| 99 | m_DevelopEmergencyQuestList（紧急事件） | L250–258 / L368–373 | —（UIEmergency） |
| 其他（0、3 等） | m_DevelopQuestNodeList（主列表） | L259–262 / L374–376 | — |

**关键约束**：`GetDevelopQuestNode(iEventID)` 只搜索主列表 m_DevelopQuestNodeList（L283–310）。因此 sEndAdd/iArg3/PlotData 引用的事件必须是 iType∈{0,3,…}（非 4–12/99），否则查不到（SetPlot 会 LogError「事件編號找不到」，il-UIDevelop.txt L6200–6208）。数据验证：所有闲逛池事件的 sEndAdd 目标均为 iType=0 事件（如 1093001(iType4)→1093009(iType0)，textfile-DevelopQuestData.txt L4–5；9090001(iType12)→9090002(iType0)，L1175–1176）。

---

## 2. iCondition 条件枚举全表

判定函数：`UIDevelop.DevelopQuestDataOpenClick(DevelopQuestNode) : Boolean`（il-UIDevelop.txt **L7091–7524**）。
结构：loc0=ok 初始 true（L7093–7094）；遍历 m_OpenConditionNodeList，**任何一组失败即置 false 并在下一轮循环头短路退出**（L7107–7109）⇒ **逗号多组 = AND**。
参数解析：条件码 12/13/112/113 保留字符串参数，其余 Parse 为 int（L7114–7133）。
两级 switch：`cond−2`（15 分支，L7137–7140）→ `cond−102`（15 分支，L7141–7144）→ 都不命中则空操作（L7145，即 cond 0/1 恒通过）。
**回合值 = m_iPlotRound + 1**（1-based，L7200–7214）。心情值域 1–5 正常，6=中毒、7=受伤（SetMood 精灵分支，il-UIDevelop.txt L6029–6175）。

### 2.1 正向条件（2–16）

| 码 | 语义 | 参数 | 判定 | IL 证据 |
|---|---|---|---|---|
| 0/1 | 空操作，恒通过 | — | 落入 default | L7145 |
| 2 | NPC 好感 ≥ | arg1=NPC ID, arg2=阈值 | GetNpcFriendly(arg1)≥arg2 | L7146–7155 |
| 3 | 基本功 ≥ | arg1=招式索引, arg2=阈值 | GetPropert(1,arg1)≥arg2 | L7156–7166 |
| 4 | 武艺（套路）≥ | arg1=索引, arg2=阈值 | GetPropert(2,arg1)≥arg2 | L7167–7177 |
| 5 | 生产技能 ≥ | arg1=索引, arg2=阈值 | GetPropert(3,arg1)≥arg2 | L7178–7188 |
| 6 | 艺能 ≥ | arg1=索引, arg2=阈值 | GetPropert(4,arg1)≥arg2 | L7189–7199 |
| 7 | 回合窗口（闭区间） | arg1=起, arg2=止 | arg1≤round+1≤arg2 | L7200–7214 |
| 8 | 心情窗口 | arg1, arg2 | 见 §2.3 | L7215–7262 |
| 9 | 事件已完成 | arg1=事件 ID | m_DevelopQuestList.Contains(arg1) | L7263–7270 |
| 10 | 金钱 ≥ | arg2=阈值（arg1 无用） | m_iMoney≥arg2 | L7271–7279 |
| 11 | 物品数量 ≥ | arg1=物品 ID, arg2=数量 | CheckItemAmount(arg1)≥arg2 | L7280–7289 |
| 12 | 主线任务状态 | arg1=任务 ID（字符串） | CheckQuest(strArg1) | L7290–7295 |
| 13 | 收集任务已完成 | arg1=收集 ID（字符串） | CheckCollectionQuest(strArg1) | L7296–7301 |
| 14 | 事件**未**完成 | arg1=事件 ID | !Contains(arg1) | L7302–7309 |
| 15 | 基础属性 ≥ | arg1=属性索引, arg2=阈值 | GetPropert(0,arg1)≥arg2 | L7310–7320 |
| 16 | 拥有天赋 | arg1=天赋 ID | IsHaveTalent(arg1) | L7321–7327 |

### 2.2 反向条件（102–116）

| 码 | 语义 | 判定 | IL 证据 |
|---|---|---|---|
| 102 | NPC 好感 ≤ arg2 | friendly>arg2 则失败 | L7328–7337 |
| 103 | 基本功 ≤ arg2 | GetPropert(1,arg1)>arg2 失败 | L7338–7348 |
| 104 | 武艺 ≤ arg2 | GetPropert(2,arg1)>arg2 失败 | L7349–7359 |
| 105 | 生产 ≤ arg2 | GetPropert(3,arg1)>arg2 失败 | L7360–7370 |
| 106 | 艺能 ≤ arg2 | GetPropert(4,arg1)>arg2 失败 | L7371–7381 |
| 107 | 回合**不在**开区间 (arg1,arg2) | round+1≤arg1 或 round+1≥arg2 通过 | L7382–7396 |
| 108 | 心情窗口取反 | 见 §2.3 | L7397–7444 |
| 109 | 事件未完成（=14 重复） | Contains 则失败 | L7445–7452 |
| 110 | 金钱 ≤ arg2 | money>arg2 失败 | L7453–7461 |
| 111 | 物品 ≤ arg2 | amount>arg2 失败 | L7462–7471 |
| 112 | 主线任务**未**达成 | CheckQuest(str) 为真则失败 | L7472–7479 |
| 113 | 收集任务**未**完成 | CheckCollectionQuest(str) 为真则失败 | L7480–7487 |
| 114 | 事件已完成（=9 重复） | !Contains 则失败 | L7488–7495 |
| 115 | 基础属性 ≤ arg2 | GetPropert(0,arg1)>arg2 失败 | L7496–7506 |
| 116 | **没有**天赋 | IsHaveTalent 为真则失败 | L7507–7513 |

### 2.3 心情条件 8/108 的精确规则

- 心情=6（中毒）或 7（受伤）：**一律失败**（8: L7218–7226；108: L7400–7408）。
- 双参数均非 0：
  - cond 8：arg1≤mood≤arg2（闭区间）通过（L7227–7239）。
  - cond 108：arg1<mood<arg2（开区间）时失败，即 mood≤arg1 或 mood≥arg2 通过（L7409–7421）。
- arg1=0、arg2≠0：两者行为相同，mood≤arg2 通过（8: L7240–7249；108: L7422–7431）。
- arg1≠0、arg2=0：两者行为相同，mood≥arg1 通过（8: L7250–7259；108: L7432–7441）。
- 双 0：失败（8: L7260–7261；108: L7442–7443）。
- ⚠ 108 的单边分支并未取反（与 8 相同），只有双边区间是补集——代码怪癖，照实记录。

### 2.4 属性读取语义（GetPropert）

`PlayerStatus.GetPropert(iType,iIndex)`（il-PlayerStatus-GetPropert.txt）：iType=0 时按索引 0–6 返回 实战/武学/道德/名声/悟性/气血/内力（含装备加成）；iType=1–4 在 m_PropertyGroupsNodeList 中查组查项，返回 `Min(m_iValue+装备加成, m_iMax)`（L107–114）；查无返回 0 并 LogWarning（L133–160）。条件 3–6/15 读的是**封顶后的当前值**。

其余判定口径（第二批 dump 确认）：
- `CheckQuest(str)`（il_PlayerStatus_CheckQuest.txt L1–21）= **m_QuestList.Contains(str.Trim()) OR m_TimeQuestList.Contains(str.Trim())**——即"任务在进行中"（普通任务列表或限时任务列表），**不是**完成判定；完成判定用 CheckCollectionQuest。cond12/112 即此口径。
- `CheckItemAmount(iID)`（il_PlayerStatus_CheckItemAmount.txt L1–35）= 遍历 m_BackpackList，累加所有 `_ItemDataNode.m_iItemID==iID` 的 `m_iAmount`（背包总持有数，可跨格叠加）。
- `IsHaveTalent(id)`（il_PlayerStatus_IsHaveTalent.txt L1–23）= id 等于 **m_iTalent1ID / m_iTalent2ID / m_iTalent3ID 三个天赋槽之一**。
- `GetNpcFriendly(id)`（il-NpcDataManager-GetNpcFriendly.txt）= m_NpcFriendlyNodeList 中对应 m_iFriendly，查无返回 0。
- `CheckCollectionQuest(str)` = m_CollectionList.Contains(str.Trim())。

### 2.5 条件码数据使用统计（按行计，一行可含多码）

| 码 | 行数 | 码 | 行数 |
|---|---|---|---|
| 0（无条件） | 1582 | 11/111 | 13 / 0 |
| 2/102 | 64 / 0 | 12/112 | 0 / 0 |
| 3/4/5/6 合计 | 132（103–106 均 0） | 13/113 | 28 / 3 |
| 7/107 | 275 / 0 | 14/109 | 16 / 0 |
| 8/108 | 3 / 0 | 15/115 | 2 / 1 |
| 9/114 | 244 / 0 | 16/116 | 0 / 0 |
| 10/110 | 10 / 0 | 1/101 | 0 / 0 |

有条件行共 **509**。反向码几乎未用（仅 113×3、115×1）。cond 12（主线任务）在养成表中完全未用。示例：9008518 行 `iCondition="9,7,6" iArg1="9008516,100,0" iArg2="0,200,70"` = 9008516 已完成 AND 回合∈[100,200] AND 艺能(4,0)≥70（textfile-DevelopQuestData.txt L510）。

---

## 3. iDevelopType（m_iEndEventType）语义表

消费点全查（grep 确认仅以下位置读取该字段）：il-DevelopQuestDataManager.txt L131（加载）；il-UIDevelop.txt L6583/6620（CheckConnectionQuest）、L6750（SetTalkScene）、L8565–8696（NextTalkMsg）。

| 值 | 语义 | iArg3 含义 | 消费证据 | 数据行数 |
|---|---|---|---|---|
| 0 | 普通对话事件，播完即止（或走 sEndAdd 链） | 对话组 ID | SetTalkScene L6776–6782 | 1719 |
| 1 | 对话后进入拼图小游戏 PuzzleGame | 小游戏编号（0–9） | NextTalkMsg L8579–8606；返回后 SetInitialState L430–473 | 11 |
| 2 | **游戏结束**（失败结局画面） | 无用（0） | SetTalkScene L6749–6766（m_bGameOver=true） | 1 |
| 3 | 对话后进入战斗 | **战斗 ID**（BattleAreaData） | NextTalkMsg L8607–8625（BattleControl.StartBattle） | 184 |
| 4 | 代码未引用 | — | — | 0 |
| 5 | 条件路由成功分支：跳下一事件（仅 iType=3 节点生效） | **下一事件 ID** | CheckConnectionQuest L6582–6618 | 156 |
| 6 | 条件路由成功分支：直跳对话组（仅 iType=3） | 对话组 ID | CheckConnectionQuest L6619–6637 | 0 |
| 7 | NextTalkMsg 空操作分支 | — | L8650 附近（switch 7 无动作） | 0 |
| 8 | 离开养成，传送到大地图 | **GoToMapData ID** | NextTalkMsg L8626–8655（LoadStage） | 18 |
| 9 | 饮酒小游戏 Liquor | 小游戏编号 | NextTalkMsg L8656–8690 | 1 |
| 99 | 代码未引用（数据异常行） | "Bird" | — | 1（9990001，L375） |

小游戏胜负后续事件**复用条件列**：iDevelopType=1/9 的事件 iCondition=0，iArg1=胜利后续事件 ID，iArg2=失败后续事件 ID（SetInitialState L435–454：m_iGameResult==0→arg2，否则→arg1）。数据例：7400201 `0 0 7400003 7400004 1 0`（textfile-DevelopQuestData.txt L358）；7700101 `0 0 7700201 7700301 9 1`（L370）。
战斗结果事件 ID 写入 `PlayerStatus.m_iDevelopBattleResultID`：**写入方=RewardDataManager.DoRewardID 类型 21**（战斗胜/败奖励，§5.3），战前 NextTalkMsg 置 0；返回养成后 SetInitialState L474–500 据此 SetTalkScene。

数据异常：8017022（L401）iType=0 却带 iDevelopType=5——主列表节点不会被 CheckConnectionQuest 按 type-3 处理，其路由字段实际无效（按普通对话演出）；9990001（L375）iDevelopType=99、iArg3="Bird"、背景 DM99999，无代码消费，疑似调试/彩蛋行。

---

## 4. 回合调度与触发流程

### 4.1 PlotData（回合表）

加载：`DevelopPlotManager.LoadFile`（il-DevelopPlotManager.txt L1–86）：col0→m_iPlotType、col1→m_strPlotArg、col2→m_strQuestID、col3→m_iStoreID，按行序入 m_PlotNodeList。**行索引 = 回合号 m_iPlotRound（0-based）**。
数据：textfile-PlotData.txt 共 180 回合 = **105 个 type0（自动事件）+ 44 个 type1（紧急事件回合）+ 31 个 type3（自由行动）**。type0 行 col1=事件 ID、col2=条件失败后备事件 ID（如 L18 `0 1000087 1000086`）；col3=商店 ID（9000001/9000002/9000005…）。

### 4.2 SetPlot（il-UIDevelop.txt L6177–6369）

1. 取 `m_PlotNodeList[m_iPlotRound]`；eventID=Parse(m_strPlotArg)；node=GetDevelopQuestNode(eventID)（L6181–6199）；node 为空且 ID≠0 → LogError（L6200–6208）。
2. 播放过场 tween、SetBelowProperty；非读档时调 UISaveLoad.**AutomaticDSave**（每回合开始自动存档，L6219–6252）。
3. **PlotType=0**（L6253–6302）：
   - ok=DevelopQuestDataOpenClick(node)；ok→`MainlineQuestOpen(node)`；
   - 失败→fallback=Parse(m_strQuestID)：fallback≠0→取 node2，node2.iType==3→CheckConnectionQuest(node2)，否则 MainlineQuestOpen(node2)；fallback==0→自由行动 UI（NaimBackground 开、BelowProperty 关、SetStartEnvironment）。
4. **PlotType=1**（L6303–6354）：SaveDevelopValue；找 cFormEmergency→`UIEmergency.SetEmergencyQuest(m_iPlotRound)`；ReSetBtnBackground；若 m_bHaveEmergencyQuest→清标志+CloseBelowProperty，否则显示 BelowProperty。
   - `NoEmergencyQuest()`（L6370–6375）把 m_bHaveEmergencyQuest 置 **true**——标志语义是"本回合**没有**可用紧急事件"；调用方已确认=UIEmergency.SetEmergencyQuest 候选为 0 分支（il_UIEmergency_SetEmergencyQuest.txt L466–496）。
5. **其他 PlotType（3）**（L6355–6368）：自由行动 UI。
6. `MainlineQuestOpen(node)`（L6377–6395）：隐藏 NaimBackground、显示 BelowProperty、ReSetBtnBackground、`SetTalkScene(node)`。
7. `EmergencyQuestOpen(node)`（L6396–6404）：ReSetVisible + SetTalkScene(node)。
8. SetStartEnvironment（L6405–6564）：按季节切换 BGM（春 10153/夏 M900100/秋 10055/冬 10056）。

#### 4.2.1 紧急事件抽取规则（UIEmergency.SetEmergencyQuest，已 dump，728 行）

`Heluo.Wulin.UI.UIEmergency.SetEmergencyQuest(Int32 iPlotRound)`（reverse\repl\il_UIEmergency_SetEmergencyQuest.txt）：
1. 取 iType=99 池（L5–8）；隐藏全部紧急按钮（L9–28）。
2. 逐事件过滤：**已在 m_DevelopQuestList → 跳过**（L32–40）；然后跑条件循环（L41–438）——**自带一套与 DevelopQuestDataOpenClick 同构的条件 switch**（2–15 / 102–115，AND 短路），通过者入候选列表（L439–445）。
3. **显示数 = min(候选数, 3)**（L454–465）。
4. 候选为 0 → 找 cFormDevelop → **UIDevelop.NoEmergencyQuest()**（L466–496，即 §4.2 标志的调用方）→ 返回。
5. 否则对每个按钮位 i：**idx=Random.Range(0,候选数)，取候选[idx] 后 RemoveAt(idx)——均匀随机、不放回抽样**（L497–515）；按钮图标 = 事件 **m_strImage**（spriteName/hover/normal/pressed，L520–554）；激活面板、播放 tween（L562–587）。
6. 每个显示位：按 BtnData.m_iBtnID==位序 匹配按钮并激活，取事件 **m_iPhy**（L651–654）；对应标签文本 = **StringTable[200085]「体力消耗：」+ iPhy**（L696–709）。

**与 UIDevelop 条件判定器的差异（怪癖，照实记录）**：
- cond 7 回合窗用**原始 iPlotRound（0-based）**（L173–188），而 UIDevelop 用 m_iPlotRound+1 ⇒ 同一窗口数值下紧急事件比正常事件**晚 1 回合**生效；cond 107 却又用 iPlotRound+1（L305–317），同法内部不一致。
- cond 16/116（天赋）**不在 switch 内**→ 空操作恒通过（L72–77 仅 14+14 分支）。
- 参数一律先 Int32.Parse（L58–65），cond 112/113 再用原始字符串调 CheckQuest/CheckCollectionQuest（L393–408）；若紧急事件配非数字收集 ID 会在 Parse 处抛异常——现有 60 条数据全为数字 ID，未触发。
- 紧急池 60 条，条件多为"回合窗口+属性阈值"（如 6000001 `7,3 / 40,0 / 200,100` = 回合 40–200 且基本功(1,0)≥100，textfile-DevelopQuestData.txt L1606）。

**点击结算**（il-UIEmergency.txt，987 行，ilall）：
- `BtnEmergencyOnClick(go)`（L904–986）：btnID=go.BtnData.m_iBtnID→按 LabelData.m_iIndex==btnID 取 LabelEmergencyNode.**m_iAmount**（即抽取时存入的 iPhy）→cFormDevelop→**UIDevelop.PhysicalCheck(iPhy)**；通过→**UIDevelop.EmergencyQuestOpen(m_BtnEmergencyNodeList[btnID]._DevelopQuestNode)**（ReSetVisible+SetTalkScene）；隐藏紧急面板。
- **体力口径**：PhysicalCheck 是纯门槛（m_iPhysical≥iPhy，不扣减，il-UIDevelop.txt L4284–4300）；紧急全链路（点击→EmergencyQuestOpen→SetTalkScene→NextTalkMsg）**无任何体力扣减**，且 **60 条紧急事件 iPhy 全为 0**（grep 验证）⇒ 标签恒显示「体力消耗：0」，门槛恒过。紧急事件实际免费。
- `BtnCancelOnClick`（L867–902）：隐藏面板→UIDevelop.**CloseBelowProperty**（放弃紧急事件，回到自由行动）。
- 事件对话奖励照常走 SetTalkReward（如 6000001 徐子易夜访：称号 20303「洞烛先机」+名声+10，textfile-TalkManager.txt L15133）。

### 4.3 回合推进

- `OnRoundEnd`（L10869–11003）：延迟 1 秒后 **m_iPlotRound++**（L10888–10893）；m_iMonthInterval=(interval+1>4)?0:interval+1（L10894–10907）；interval==0 时月份+1（12→1 且年份+1，L10908–10934）；季节按月份 1–3/4–6/7–9/10–12（L10935–10994）；SetYearMonthTime/SetMood/SetPhysical 后**再次 SetPlot**（L10995–11002）。每月 **5 回合**（0=初 / 1=上旬 / 2=中旬 / 3=下旬 / 4=底，String_table 100064–100068），全养成 36 个月共 **180 回合**（1年9月初 \~ 4年8月底）。
- `ReposeOnClick`（休息，L4197–4241）：m_iMood=min(mood+physical,5)、m_iPhysical+=10、提示 200003「你的体力增加了！」、**m_bRoundEnd=true** 结束回合。
- Update（L10320 起）：m_bOnEven→OnEven()；m_bMsgRoundEnd→OnRoundEnd()。
- `OnEven`（L10618–10670）：按钮演出动画结束（iLoopSwitch=0 等动画播完；=1 等 3 秒）→OnEvenEnd。
- `OnEvenEnd`（L10672–10867）：汇总按钮奖励文案（RewardNode 类型 1/6/2/27/28/3/24 的格式化消息）入 m_StrMsgList，显示消息组。奖励数值此前已由 SetBtnEventReward 应用。

### 4.4 CheckConnectionQuest —— iType=3 条件路由（L6566–6720）

- 节点 iType==3：
  - ok=DevelopQuestDataOpenClick(node)（L6574–6577）。
  - **ok 且 iDevelopType=5**：next=GetDevelopQuestNode(Parse(iArg3))；next.iSaveType==1 且未记录→Add+QuestCheckAchievement(id,1)；SetTalkScene(next)（L6582–6618）。
  - **ok 且 iDevelopType=6**：m_TalkTypeNode=TalkData.GetTalkTypeNode(Parse(iArg3))；显示 BelowProperty；SetText()（L6619–6637）。
  - ok 但其他 iDevelopType：无动作。
  - **失败**：Parse(sEndAdd)==0→自由行动 UI 返回（L6638–6652）；否则 next=GetDevelopQuestNode(Parse(sEndAdd))；next 仍是 type3→**递归** CheckConnectionQuest(next)；否则按 saveType 记录后 SetTalkScene(next)（L6653–6693）。
- 节点 iType!=3：按 saveType 记录后直接 SetTalkScene(node)（L6694–6720）。

⇒ **iType=3 是纯路由节点**：成功走 iDevelopType=5/6（iArg3），失败走 sEndAdd 后备；可级联。数据中 155 条 iType=3 全部 iDevelopType=5。典型：6014033 `3 9 6002117 0 5 6014034 … sEndAdd=6014030`（L253）= 若 6002117 已完成→6014034，否则→6014030。

### 4.5 SetTalkScene —— 事件开场（L6722–6913）

1. **iSaveType==1 且未记录→立即 Add 到 m_DevelopQuestList + QuestCheckAchievement(id,1)**（L6724–6746）。完成标记在**开场**写入，不是对话结束。
2. GameGlobal.m_bPlayerTalk=true（L6747–6748）。
3. iDevelopType==2→游戏结束画面：m_EndBackgroud 激活、m_bGameOver=true、隐藏 TalkGroups、返回（L6749–6766）。
4. sEndAdd.Length>1→**m_strOverName=sEndAdd**（L6767–6775）。
5. m_TalkTypeNode=TalkData.GetTalkTypeNode(Parse(iArg3))⇒ **iArg3=对话组 ID**（L6776–6782）；查无→LogError「抓不到對話 請相關人員檢查」+恢复自由 UI（L6783–6809）。
6. 加载背景图/BGM，SetText()，激活 TalkGroups（L6810–6912）。

### 4.6 NextTalkMsg —— 对话收尾与链式跳转（L8515–8839）

- 索引未超组尾→SetText 继续（L8517–8534）。
- 组尾：m_bPlayerTalk=false、SetPhysical、SetMood（L8535–8540）。
- **m_strOverName.Length>2**（即有 sEndAdd）：next=GetDevelopQuestNode(Parse(m_strOverName))（L8541–8551）；
  - next.iType==3→CheckConnectionQuest(next)（L8554–8561）；
  - 按 next.iDevelopType 分支：1→存 m_DevelopQuestNode、m_bDevelopTalkLinkToSmallGame=true、m_iGameResult=0、SaveDevelopValue、LoadStage("PuzzleGame")（L8579–8606）；3→m_bDevelopBattle=true、m_iDevelopBattleResultID=0、SaveDevelopValue、BattleControl.StartBattle(Parse(next.iArg3))（L8607–8625）；8→GetGoToMapDataNode(Parse(next.iArg3))、设传送坐标/时间、LoadStage(地图)（L8626–8655）；9→同 1 但 LoadStage("Liquor")（L8656–8690）；7→空操作；
  - default：next.iType==2 时记录完成（Add+成就），然后 SetTalkScene(next)（L8696–8760 区域）。
- 无 sEndAdd：隐藏 TalkGroups、SetStartEnvironment；按 m_bBattleBreak/m_bWanderEven/m_bLotusEven 恢复对应 UI（L8761–8839；闲逛分支 L8822–8838 带 Debug.LogError「閒逛」标记）。

⇒ **sEndAdd = 对话结束后的链式下一事件 ID**（普通事件）；与 §4.4 的路由失败后备是同一字段的两种消费路径。

### 4.7 SetInitialState —— 跨场景返回（L426–563）

优先级分支：
1. m_bDevelopTalkLinkToSmallGame（小游戏返回）：m_iGameResult==0→取 m_DevelopQuestNode.m_OpenConditionNodeList[0].arg2（失败后续），否则 arg1（胜利后续）；GetDevelopQuestNode→m_bLotusEven=true、SetTalkScene（L430–473）。
2. m_bDevelopBattle（战斗返回）：node=GetDevelopQuestNode(**m_iDevelopBattleResultID**)；m_bBattleBreak=true；SetTalkScene（L474–500）。**写入方已确认**：RewardDataManager.DoRewardID 类型 21（§5.3）；战前 NextTalkMsg 置 0（L8616 附近）。闭环：NextTalkMsg(type3)→StartBattle→BattleControl.EndBattle→DoRewardID(胜/败奖励)→类型21 置标志→回养成→本分支演出。
3. m_bBtnToSmallGame（生产小游戏返回）：恢复按钮节点（m_iSmallGameBtnID）、CheckTalentMood(4)、SetBtnEventValue、SetPhysical、SetMood、显示消息（L501–546）。**此处不调 SetBtnEventReward**——生产属性奖励在小游戏场景内发放（如 UIMining.SetEnd 调 PlayerStatus.SetPropert，il-UIMining.txt L1840）。
4. m_bLoadInDevelop（读档）：自由 UI（L547–560）。
5. 否则 SetPlot()（L561–562）。

**小游戏胜负值 m_iGameResult 的写入方**（UIPuzzleGame 已 dump，Mods\AutoMiniGame\logs\ilall-UIPuzzleGame.txt）：
- `ClickEnd`：全部拼图格正确（m_bWin）且 m_iIndex<9 或 ==12 → **m_iGameResult=1**（L1813–1815 / L1832–1834，成功文案 300055）；否则进入下一轮（m_iIndex++）。
- `Update`：超时（m_fOverTime−(Time.time−m_fTime)≤0）→ **m_iGameResult=0**（L1062–1064，文案 300056）。
- `BtnCancelOnClick`：主动取消 → **m_iGameResult=0**（L1934–1936）。
- 结束点击 `LabelEndOnClick`/取消 → `Game.PrefabSmallGameEnd`（L1929 / L1953）返回养成 UI。
- 拼图内容取自 m_DevelopQuestNode.m_strEndEventValue（iArg3=拼图编号，GameOpen L172–173）。
- **UILiquor（饮酒，已 dump，il-UILiquor.txt 1207 行）**：GameOpen 取玩家酒量=GetPropert(4,6)（艺能 idx6，L192–197）；`EndGame`（L1043–1124）：m_bGameLose→**m_iGameResult=0**（L1074–1076，醉态图 100014_25、文案 303107/303109）；胜→**m_iGameResult=1**（L1090–1092）+**AddPropertValue(0,4,1) 悟性+1**（L1093–1097）；`BtnLeaveOnClick`=提前离席→m_bGameLose=true→EndGame（L1034–1041）；Update：结束后 1.5 秒→ReSetData+**Game.PrefabSmallGameEnd**（L1129–1146）；选择超时且已有胜负→EndGame（L1151–1169）。
- TreasureBox.GameEnd 也读 m_iGameResult==1 决定开箱成功（il-TreasureBox-GameEnd.txt L7–14），说明该值是通用小游戏结果标志。

**小游戏返回路径（闭环）**：`Game.PrefabSmallGameEnd()`（reverse\repl\il_Game_PrefabSmallGameEnd.txt，127 行）：恢复主相机；m_bUIDevelop→重新激活 m_goDevelop（否则恢复地图 BGM）；m_strTreasureBoxID 非空→对应 TreasureBox.GameEnd；WorldTime.Hour=m_fNowTime；非养成→UITime.ShowTime；**cFormDevelop→UIDevelop.SmallGameCallBack()**（L111–113）；m_bPlayingSmallGame=false。`SmallGameCallBack`（il-UIDevelop.txt L161–199）= **重调 UIDevelop.Start()**（→SetInitialState 按标志分支）+隐藏选择框+按钮背景 tween/音效。拼图/饮酒/生产小游戏均经此回到养成。

### 4.8 对话内选项按钮（ButtonSelectOnClick，L9815–10000）

TalkButtonNode.m_iButtonType：1→sBArg=对话组 ID→SetText；2→"|"分隔对话组随机→SetText；**3→sBArg=事件 ID→CheckConnectionQuest**；4→关闭无动作；**5→"|"分隔事件 ID 随机抽一→CheckConnectionQuest**；6→sBArg=GoToMapData ID→SaveDevelopValue+LoadStage 离开养成。
对话组跳转由 TalkManager 数据驱动（例：风吹雪告白组 9009675 的选项，textfile-TalkManager.txt L10777）。

### 4.9 训练按钮 flow（打杂/基本功/心法/武艺）

BtnDazaOnClick L4409、BtnBasicOnClick L4496、BtnNeigongOnClick L4698、BtnRoutineOnClick L4866，同一模式：
守卫标志（m_bOnEven/m_bRoundEnd/m_bNoEnoughPhysical/m_bOverScene/m_bMsgRoundEnd）→GetDevelopBtnDataNode（空→LogError「找不到按鈕資料」）→**PhysicalCheck(btn.m_iPhy)**→ReSetBtnSelectBox→PlayEventAni(m_strMovie)→**CheckTalentMood(1)**→**SetBtnEventReward**→**SetBtnEventValue**→SetPhysical→SetMood→m_bOnEven=true。
- PhysicalCheck（L4284–4300）：m_iPhysical≥iPhy 否则提示 200048「所需体力不足！」。
- SetPhysical（L4302–4347）：上限 10；≤0→m_bNoEnoughPhysical=true（提示 200001「还得要休息1回合！」，EventPhysicalClick L4183）。
- CheckTalentMood(iType)（L6001–6027）：mood+=GetTalentValue(iType)，钳制 1–5。
- SetBtnEventValue（L5935–5999）：PhyType=0→体力−iPhy；=1→体力+iPhy；MoodType=1→心情+iMood（≤5）；否则心情−iMood（≥1）。
- **四个训练按钮均不引用 DevelopBtnRandomQuestManager**（跨文件 grep 确认，§6）。

### 4.10 闲逛 BtnWanderOnClick（L5070–5299）——完整决策链

1. 守卫标志同上（L5076–5091）。
2. btnID→iType 映射：30001→4 … 30009→12（L5100–5152）。
3. list=GetDevelopQuestList(iType)；空→直接返回（L5153–5160）。
4. 候选过滤：DevelopQuestDataOpenClick(node)==true **且** !m_DevelopQuestList.Contains(id)；每个候选顺带 QuestCheckAchievement(id,1)（L5161–5206）。
5. 候选为空→提示 210016「该地点似乎没有甚么特殊事件！」返回（L5207–5219）。
6. 取地点按钮节点；**PhysicalCheck(btn.m_iPhy)**（地点按钮 iPhy=6）（L5220–5239）。
7. **idx=Random.Range(0,候选数)——均匀随机抽取**（L5240–5248）。
8. 提示 200064「{0}对你好感减少了！」（NPC **100017=无瑕子**，textfile-NpcData.txt L19）并 **SetNpcFriendly(100017,−1)**（L5254–5271）——闲逛扣师父好感。
9. m_bWanderEven=true、SetBtnEventValue（扣地点按钮体力/心情）、过场 tween、**SetTalkScene(node)**（L5272–5298）。
10. **不调 SetBtnEventReward**：地点按钮表里的奖励组（type6 好感 100017 +3/+5）不会被应用，实际生效的是硬编码 −1。

### 4.11 WanderBtnMaskCheck —— 闲逛按钮可用性预检（L3958–4181）

m_bWandering=true；对 iType 4–12 逐一：映射按钮 30001–30009（L3963–4024）；池空→对应按钮置灰 Color(0.7,0.7,0.7,0.49)（L4025–4059）；否则按"条件通过且未完成"过滤候选（L4060–4087+），候选空→置灰，否则恢复白色 Color(1,1,1,1)。作用：进入闲逛界面时预先标记哪些地点有事件。

### 4.12 忘忧谷按钮 BtnLotusOnClick（L4971–5069）

btnID→DevelopBtnDataNode→PhysicalCheck；扫 PlayerStatus.m_LotusBtnIDList 找匹配 LotusBtnDataNode.m_iBtnID；node=GetDevelopQuestNode(**LotusBtnDataNode.m_iNextQuestID**)；ok=DevelopQuestDataOpenClick(node)：ok→m_bLotusEven=true、SetTalkScene(node)；失败→退回普通训练（PlayEventAni+SetBtnEventReward+SetPhysical+SetMood）。
忘忧谷按钮的完整装填链（三步，均已确认）：
1. **解锁/移除**：对话奖励类型 34（§5.2）或地图奖励类型 34（§5.3），btnType=Parse(gArg)/10000==5 时：amount=0→向 m_LotusBtnIDList 添加 {m_iBtnID=Parse(gArg), **m_iNextQuestID=0**}；amount=1→按 btnID 移除（SetTalkReward，il-UIDevelop.txt L9200–9283 区域；DoRewardID L889–945）。数据例：2075001 对话组奖励 `34,80005,0`（开忘忧谷页签）、`34,30004,0`（开忘忧谷闲逛按钮）、`34,50007,0`（开酒艺按钮）（textfile-TalkManager.txt L763–764）；7000361 组 `34,50001,1`（乐理出师移除，L2597）。
2. **装填下一课事件**：SetText 显示 **bInFields==2** 的台词时，扫 m_LotusBtnIDList，凡 m_iBtnID==TalkNode.**m_iNextBtnID** → 置该节点 m_iNextQuestID = TalkNode.**m_iNextQuestID**（il-UIDevelop.txt **L7977–8012**）。TalkManager 加载：仅当 col5(bInFields)==2 时，**col7→m_iNextQuestID（事件 ID）、col10→m_iNextBtnID（按钮 ID）**（il-TalkManager-LoadFile.txt L148–165）——即平时放 iButtonType1/2 的列在此模式下被复用。数据例：1102002 组 col7=7400001（绘画课）、col10=50005（绘画按钮）（textfile-TalkManager.txt L164）；2073002 组 col7=2073003、col10=50003（L761）。7000xxx/7100xxx/7300xxx/7400xxx/7500xxx/7600xxx/7700xxx 事件族即忘忧谷七艺课程链。
3. **消费**：BtnLotusOnClick 按 btnID 找到节点→GetDevelopQuestNode(m_iNextQuestID)→条件判定→SetTalkScene 或退回普通训练（L4971–5069）。

### 4.13 生产按钮 BtnOutputOnClick（L5301–5528）

iBtnType=1 的生产按钮（40001–40009）→UILoad.LoadStage 进入对应小游戏（Mining/Hunt/Fish/Herbs/Alchemy/Blacksmith/Cooking/Flower），设 m_bBtnToSmallGame/m_iSmallGameBtnID；**不是 DevelopQuest 事件**。返回后走 §4.7 分支 3。

---

## 5. 奖励系统

### 5.1 按钮奖励 SetBtnEventReward（L5605–5933）

先 AchievementManager.SetDevelopBtn(btnID)（L5607–5611）；遍历 m_DevelopBtnDataNode.m_RewardNodeList，按 m_iType 分发：

| 类型 | 效果 | 证据 |
|---|---|---|
| 1 | SetPropert(0, msgID, Parse(arg), amount, mood)；arg==1（武学）时 amount+=GetTalentValue(24) | L5633–5659 |
| 2 | 基本功经验：AddBasicPropert(Parse(arg), m_AddValue)；arg==5（内功）额外 SetNeigongExp(当前心法, m_AddValue) | L5660–5746 |
| 3 | 武艺经验：AddRoutinePropert(arg, m_AddValue)+SetRoutineExp(arg, m_AddValue) | L5747–5832 |
| 4/5 | SetPropert(3/4, msgID, arg, amount, mood)（生产/艺能直接值） | L5833–5865 |
| 6 | SetNpcFriendly(Parse(arg), amount) | L5866–5878 |
| 15 | SetMapNpcFriendly(amount) | L5879–5887 |
| 24 | AddPropertExp(2, Parse(arg), amount) | L5888–5900 |
| 27/28 | m_iAttack/m_iDefense += amount | L5901–5920 |

**经验公式**（类型 2/3 相同，L5663–5688）：
`m_AddValue = amount × (GetPropert(0,1)/10 + GetPropert(0,4)/10 + m_iMood) × 20`
即 **amount×(武学/10+悟性/10+心情)×20**（整数除法）。
天赋加成：类型 2 按 arg 重映射天赋 ID（0→20,1→19,2→8,3→7,4→21,5→9，L5692–5714）；类型 3 用 GetRoutineData(arg).m_iTalent；`m_AddValue = RoundToInt((1+GetTalentPercentValue(天赋)) × m_AddValue)`（L5715–5728）。
**RewardNode.m_iCondition 在整个已 dump IL 中只有一处写入（il-DevelopBtnDataManager.txt L70），无任何判定读取**——按钮奖励条件字段未被求值，大概率死字段（低优先确认项 §10-D）。

### 5.2 对话奖励 SetTalkReward（L8881–9368，完整读取）

在 **SetText 每显示一句台词时调用**（L7925–7926），随后 TalkRewardClick（L7927–7928）只负责生成奖励文案。读取当前 TalkNode.m_TalkRewardNodeList[m_iTalkIndex]，先 SaveDevelopValue；字段 m_iGType/m_iAmount/m_iMsgID/m_strGArg：

| GType | 效果 |
|---|---|
| 1 | SetPropert(0, msgID, Parse(gArg), amount, mood)（基础属性直接值） |
| 2 | SetPropert(1, …)（基本功**直接值**，非经验） |
| 3 | SetPropert(2, …)+SetRoutineExp(Parse(gArg), amount×(武学/10+心情+悟性/10)×20)（**无天赋乘区**） |
| 4/5 | SetPropert(3/4, …) |
| 6 | SetNpcFriendly(Parse(gArg), amount) |
| 7 | AddItem(Parse(gArg), amount) |
| 13 | AddTitle(Parse(gArg))（称号） |
| 14 | ChangeMoney(amount) |
| 15 | SetMapNpcFriendly(amount) |
| 16 | SetRoutineData(Parse(gArg))（学会套路） |
| 17 | AddNeigong(Parse(gArg))（学会心法） |
| 18 | AddYearCourdeNode(Parse(gArg))（历练记录，JourneyData 文案，il-JourneyDataManager.txt L39–55） |
| 19 | AddAbility(Parse(gArg)) |
| 20 | MovieEventTrigger.PlayMovie(Parse(gArg)) |
| 22 | m_iPhysical+=amount + SetPhysical |
| 23 | SetNeigongExp(Parse(gArg), amount) |
| 24 | AddPropertExp(2, Parse(gArg), amount) |
| 25 | SetRoutineExp(Parse(gArg), amount) |
| 26 | m_iMood+=amount，钳制 1–5 |
| 27/28 | m_iAttack/m_iDefense+=amount |
| 29 | ChangeMoney( GetNpcFriendly(100017)×100 + (道德+名声)×25 )（卖画收入；文案 200067「获得{0}钱！」） |
| 32 | AddBasicPropert(Parse(gArg), amount)（原始经验，无公式） |
| 34 | btnType=Parse(gArg)/10000；==5→忘忧谷按钮增删（§4.12）；否则 SetDevelopBtnStatus(Parse(gArg), amount)+ReSetBtnStatus（按钮解锁/禁用） |
| 35 | UIEnd.PlayEnd(Parse(gArg), 0)（**触发结局**，il-UIEnd.txt L188） |
| 36 | m_PlayerIconID=gArg |
| 38 | PlayerPrefs.SetInt("Recall"+gArg,1)+UIStart.SetRecallOpen(38)（回忆解锁） |

TalkRewardClick（L8328–8513）：仅格式化消息——类型 6 的好感消息量 = RoundToInt(amount×(1+GetTalentPercentValue(26+NPC性别)))（异性缘天赋，L8376–8412）；类型 29 按上式算钱（L8428–8465）；另加 TalkNode.m_iPromptID 提示文案。

### 5.3 RewardData（地图/战斗奖励表）——DoRewardID 全类型表（已 dump）

`Heluo.Wulin.RewardDataManager.DoRewardID(Int32 iRewardID)`（reverse\repl\il_RewardDataManager_DoRewardID.txt，1132 行；**DoReward 方法不存在**，il_RewardDataManager_DoReward.txt 为 "method not found" 存根）。调用方：MovieEventMap.SetReward、UIQuestion、UIStart、UITalk、**BattleControl.EndBattle**。
数据格式 `(type,arg,amount,msgID)*…`（textfile-RewardData.txt L2）；加载后 type→**m_iCondition**、arg→**m_strGType**、amount→m_iAmount、msgID→m_iMsgID。逐元组执行：
- 前置：type=41 时 arg 保留字符串，其余 Parse（L35–45）；**type=38 且 PlayerPrefs["Recall"+arg]==1 → 跳过该元组**（L55–70）。
- 文案：msgID≠0 时取 StringTable 并按类型格式化——type1 Format(msg,amount)；type6 好感量=RoundToInt(amount×(1+GetTalentPercentValue(26+NPC性别)))再 Format(msg,NPC名,量)；type7 Format(msg,物品名)；type40 Format(msg,战斗角色名)；其余 Format(msg,amount)；经 cFormManager→**UIMapMessage.SetMsg** 显示（L71–195）。

| type | 效果 | IL 证据 |
|---|---|---|
| 1 | SetPropert(0, msg, arg, amount, mood) 基础属性直接值 | L196–208 |
| 2 | SetPropert(1, …) 基本功直接值 | L209–219 |
| 3 | SetPropert(2, …)+SetRoutineExp(arg, amount×(武学/10+心情+悟性/10)×20)（无天赋乘区） | L220–260 |
| 4/5 | SetPropert(3/4, …) 生产/艺能直接值 | L261–286 |
| 6 | SetNpcFriendly(arg, amount) | L287–294 |
| 7 | AddItem(arg, amount) | L295–302 |
| 13 | AddTitle(arg) 称号 | L303–309 |
| 14 | ChangeMoney(amount) | L310–316 |
| 15 | SetMapNpcFriendly(amount) | L317–323 |
| 16 | SetRoutineData(arg) 学套路 | L324–330 |
| 17 | AddNeigong(arg) 学心法 | L331–337 |
| 18 | AddYearCourdeNode(arg) 历练记录 | L338–344 |
| 19 | AddAbility(arg) | L345–351 |
| 20 | **PlayerStatus.CheckMovieAndPlay(arg)**（条件满足才播影片；与对话奖励 20 的 PlayMovie 不同） | L352–358 |
| **21** | **m_bDevelopBattle=true；m_iDevelopBattleResultID=amount（元组第 3 值=事件 ID）**；node=GetDevelopQuestNode(amount)；仅当 node≠null 且 **node.m_iEventType==2** 且未完成→立即 Add+QuestCheckAchievement(id,1)。**不调 DevelopQuestDataOpenClick、不调 SetTalkScene**；事件在回到养成时经 SetInitialState 分支 2 演出（saveType==1 才记录完成）。数据中无 iType=2 行，故立即记录分支实际不触发 | **L359–397** |
| 22 | m_iPhysical+=amount，钳制 [0,10] | L398–421 |
| 23 | SetNeigongExp(arg, amount) | L422–429 |
| 24 | AddPropertExp(2, arg, amount) | L430–438 |
| 25 | SetRoutineExp(arg, amount) | L439–446 |
| 26 | m_iMood+=amount，钳制 **[0,5]**（对话奖励 26 钳制 [1,5]，下限不同） | L447–471 |
| 27/28 | m_iAttack/m_iDefense+=amount | L472–491 |
| 30 | 从地图进生产小游戏：存场景名/坐标/朝向/时间(+0.2h)、m_iSpecialGame=amount；arg 0→Mining(需物品100101)、1→Hunt(100051)、2→Fish(CheckBait&&CheckRod)、3→Herbs(100107)、4/5→Blacksmith、6→Cooking、7→Flower；amount==0→提示 210015 不进入；否则 UILoad.LoadStage | L492–699 |
| 31 | **m_iPlotRound=amount**；月旬/月/年/季节推进 1 格（同 OnRoundEnd 历法）；LoadStage("Develop")——剧情跳回养成并指定回合 | L700–837 |
| 32 | AddBasicPropert(arg, amount) 原始基本功经验 | L838–845 |
| 33 | UITime.HideTime + UIStart.GameStart（重开流程） | L846–888 |
| 34 | btnType=arg/10000；==5→忘忧谷按钮增删（amount0 添加{btnID,nextQuestID=0}/amount1 移除）；否则 **SetDevelopBtnStatus(arg, amount)** | L889–945 |
| **35** | UI 为空则 Main.CreateUI("cFormEnd")；**UIEnd.PlayEnd(arg, 0)** 直接播结局 | **L946–968** |
| 36 | m_PlayerIconID=arg.ToString() | L969–976 |
| 37 | GameGlobal.m_bPrequel=false；LoadStage("GameStart") | L977–1014 |
| 38 | PlayerPrefs.SetInt("Recall"+arg,1)+UIStart.SetRecallOpen(arg)（已解锁则整组跳过，见前置） | L1015–1055 |
| 39 | WorldTime.Hour += 0.25×arg（地图时间推进 arg×15 分钟） | L1056–1080 |
| 40 | arg==0→RemoveBattleTeamMember(amount)；否则 AddBattleTeamMember(amount)（队友入/离队） | L1081–1093 |
| **41** | **AddCollectionQuest(arg.Trim()) + m_TimeQuestList.Remove(arg.Trim())**——奖励直接写收集完成并移除对应限时任务 | **L1094–1107** |
| 42 | SetNeigongLv(arg, amount) 心法等级 | L1108–1115 |
| 43 | ReSetPlayerDataTemple()（少林 Temple 数据重置） | L1116–1120 |

**战斗闭环**（il_BattleControl_EndBattle.txt，198 行）：`BattleControl.EndBattle(iVictoryFactionID)`：卸事件钩子→取 BattleAreaNode(iLastBattleID)→**实战+1+GetTalentValue(25)**（AddPropertValue(0,0,…)，L44–58）→临时套路清空（L59–70）→**iVictoryFactionID==0→奖励 ID=m_iFailResultID（败），否则 m_iRewardID（胜）**（L110–128）→按 CheckRewardHaveChangeScene 与 bLoadNewScene 分支，**DoRewardID(奖励ID) 恰好执行一次**（L139–143 或 L190–192）→恢复旧场景/BGM。
数据链示例：BattleAreaData 200039 胜利奖励 910007（textfile-BattleAreaData.txt L185）→ `(21,0,9007005,0)*(1,0,5,200011)`（textfile-RewardData.txt L881）→ 置战斗返回标志→回养成演出 9007005（秦红殇）。同型：920368→6002123（王蓉）、910085→9009675（风吹雪告白）、920013→9009763（纪玟）、920042→9101049（任清璇**战败**路）、791015/791016→9101059/9101060。

**战斗内触发奖励**：`BattleControl.DoReward(BattleTriggerClip btc)`（reverse\repl\il_BattleControl_DoReward.txt，12 行）= **DoRewardID(btc.m_iTriggerValue1)** + **DoNextSchedule(btc)**——战斗演出触发 clip 携带 RewardData ID，战斗中即可发放奖励（含类型 21 预设战斗结果事件），随后推进战斗调度。与 EndBattle 的结算奖励互为补充。

**按钮状态写入/消费**（第二批 dump）：
- `PlayerStatus.SetDevelopBtnStatus(iIndex,iType)`（il_PlayerStatus_SetDevelopBtnStatus.txt L1–41）：在 m_DevelopBtnStatusList 找 m_iBtnID==iIndex；**iType==0→m_bStatus=1（启用）；iType==1→m_bStatus=0（禁用）**。
- `UIDevelop.ReSetBtnStatus()`（il_UIDevelop_ReSetBtnStatus.txt，381 行）：遍历状态表，按 m_bStatus 显隐——**btnID==20006 特判→m_BtnInner（内功按钮）**（L6–29）；其余匹配 m_BtnNaimList（艺能）/m_BtnDazaList（打杂）/m_BtnBasicList（基本功）/m_BtnOutputList（生产）/m_BtnWanderist（闲逛地点，连同 LabelWanderBase/Name 按 BtnType==Index 联动，L210–369）。

---

## 6. DevelopBtnRandomQuest（按钮随机事件表）——加载存在、消费缺失

- 加载器：`DevelopBtnRandomQuestManager.LoadFile`（il-DevelopBtnRandomQuestManager.txt L1–184）：按 col0 BtnType 分组（CheckBtnQuestList→DevelopBtnQuestListNode.m_iBtnID）；字段 m_iQuestType(col1,L53)、m_iProbability(col2,L59)、m_iQuestID(col3,L65)、m_iTalkManagerID(col4,L71)、m_strBackgroundImageID(col5,L76)、m_strMusicID(col6,L81)、m_iLinkBattle(col7,L87)、m_iSaveQuestID(col8,L93)。GetDevelopBtnQuestListNode(iBtnID) L156–183。
- 数据（textfile-DevelopBtnRandomQuest.txt，54 行）：每个训练按钮（10001–10006、20001–20005、40001–40008、50001–50008）恰好 2 条：概率 100→事件 9090001（对话 9090001、战斗 200120、save=1）；概率 50→事件 9090003（对话 9090003、战斗 200079）。iType 全 0。
- **跨全部已 dump IL grep（AnswerHighlight\analysis、repl、AutoMiniGame\logs、ModManager\logs、QuickSave\analysis、MapSpeed\analysis、Common\analysis）：DevelopBtnRandomQuest / GetDevelopBtnQuestListNode / m_iProbability(按钮义) 无任何外部调用者**；四个训练按钮、SetBtnEventReward、PlayerStatus（ilall）、UIStatus（ilall）均不引用。
- **结案：v1.0.3.1 死功能**。reverse\repl\members_Game.txt 确认 **Game 只有 DevelopBtnData（DevelopBtnDataManager）属性，没有 DevelopBtnRandomQuestManager 属性/访问器**（L51 附近全表唯一命中）；结合全 dump 零引用 ⇒ 该表虽被 LoadFile 加载入内存，但无任何代码消费，概率 100/50 两条目不参与实际触发。9090001/9090003 实际只经比武场闲逛池（iType=12）进入。
- 目标事件 9090001/9090003 存在于 DevelopQuestData 且为 **iType=12（比武场闲逛池）**，cond7 回合窗 [30,300]/[45,300]，sEndAdd→9090002/9090004（iType=0、iDevelopType=3、战斗 200120/200079）（textfile-DevelopQuestData.txt L1175–1178）。即"训练按钮随机触发的比武事件"与闲逛池共用 9090xxx 事件族；9090xxx 奇数 ID 为闲逛对话、偶数后继为战斗（L1175–1253 共 24 条闲逛池行）。

### DevelopBtnData 列映射勘误

加载器（il-DevelopBtnDataManager.txt）：col0→m_iBtnID(L46)、col2→m_strMovie(L51)；奖励组自 col3 起 stride 5、循环条件 idx<len−6（L52–116）⇒ **只有 3 个奖励组**（col3–7/8–12/13–17），组内 [cond,type,arg,amount,msg]，type==0 的组跳过（L55–62）；col18→**m_iPhyType**(L122)、col19→m_iPhy(L128)、col20→**m_iMoodType**(L134)、col21→m_iMood(L140)、col22→m_iLoopSwitch(L146)、col23→m_iBtnType(L152)。
⚠ 表头把 col18/col20 写作 "bCondition4"/"bCondition5"（textfile-DevelopBtnData.txt L2）是**误导**：IL 证明它们是体力/心情的增减类型标志，不存在第 4 奖励组。
按钮分区：10001–10006 打杂、20001–20006 基本功、30001–30009 地点（iPhy=6，奖励组多为 type6 好感 100017）、40001–40009 生产（iBtnType=1）、50001–50008 艺能（iBtnType=2，iPhy=3）、60001–60014 心法（iBtnType=4，iPhy=5：武学+1、内功经验+5）、70001–70014 武艺（iBtnType=3，iPhy=5：套路经验+5、武学+1）、80001–80009 分类页签（无奖励无体力）。

---

## 7. PlayerStatus 完成状态写入点

### 7.1 m_DevelopQuestList（养成事件完成列表，List<int>）

**写入（Add）全部在 UIDevelop**，模式统一为"iSaveType==1 且 !Contains→Add + QuestCheckAchievement(id.ToString(),1)"：
| 位置 | 场景 |
|---|---|
| il-UIDevelop.txt L6604–6614 | CheckConnectionQuest 路由成功目标（type5） |
| L6672–6689 | CheckConnectionQuest 失败后备目标 |
| L6699–6716 | CheckConnectionQuest 非 type3 节点 |
| L6729–6746 | **SetTalkScene 开场记录（主路径）** |
| L8728–8745 | NextTalkMsg default 链式目标（iType==2 时） |

读取：条件 9/14/109/114（L7264/7303/7446/7489）、闲逛过滤（L4076/5175）、ChildEndData 结局判定（il-ChildEndDataManager.txt L240）、UITalk 特殊对话 type7（il-UITalk.txt L1657）、MovieEventMap CheckQuest 迭代器（il-MovieEventMap+_CheckQuest_c__Iterator38-MoveNext.txt L81）。
⚠ iType=2 的事件在 NextTalkMsg 链式分支才记录；主列表普通事件在 SetTalkScene 开场记录。

### 7.2 m_CollectionList（收集任务列表，List<string>）

- 读取：`PlayerStatus.CheckCollectionQuest(str)` = m_CollectionList.Contains(str.Trim())（il-PlayerStatus-CheckCollectionQuest.txt L1–12）。
- **写入方法已解码**：`PlayerStatus.AddCollectionQuest(str)`（il_PlayerStatus_AddCollectionQuest.txt，170 行）= **m_CollectionList.Add(str.Trim())（无去重）** + QuestCheckAchievement(str.Trim(),0)（L3–12）；随后解锁地图 NPC 标记：m_NpcQuestOpenList 中 m_strQuestID==str 的节点→激活 GameObject、NpcCollider.m_bQuestOpen=false、移出列表（L13–82）；m_NpcOpenList 中 m_strQuestID==str 且 GetNpcFriendly(Parse(go.name))≥m_iFriendly 的节点→激活、m_bOpen=false、移出（L83–167）。
- 调用点（四处）：
  - UITalk.QuestCloseCheck：任务完成条件满足（FinshQuestNode 条件 1/2/3/8/9）、最后一条完成节点、非重复任务、未收集过→AddCollectionQuest(questID)（il-UITalk.txt L2739/2770/2801/2840/2869/2894）。
  - UITalk 特殊对话 SpecialTalkNode type5：CheckQuest 通过→AddCollectionQuest(m_strMsgID)（L1607）。
  - MovieEventMap._SetCollection 迭代器（il-MovieEventMap+_SetCollection_c__Iterator31-MoveNext.txt L107）。
  - **RewardDataManager.DoRewardID 类型 41**（il_RewardDataManager_DoRewardID.txt L1094–1107，同时 m_TimeQuestList.Remove）。
- 结局判定 ChildEndData 条件类型 6 = **CheckCollectionQuest(str) OR (TryParse(int) && m_DevelopQuestList.Contains(int))**（il-ChildEndDataManager.txt L219–248）——同一 ID 可走两条收集通道。类型 5=NPC 好感≥（L197–218）、7=金钱≥（L249–282）、默认=GetPropert(type,index)≥value（L180–196）。

### 7.3 m_TimeQuestList（限时任务列表）

已确认的读写点：
- 读：UITalk.SleepTimeCheck(iTime) 遍历 m_TimeQuestList→QuestDataManager.GetQuestNode，检查 FinshQuestNode 条件 6（时间条件 m_strType≤nowTime+ceil(iTime/2)）（il-UITalk.txt L1073–1142）；地图对话睡眠按钮（sBArg 逗号分隔：时间,金钱,对话,…,体力）先 SleepTimeCheck 再扣钱/加体力/推进时间（L755–829）；**CheckQuest 也查它**（§2.4）。
- 删：**DoRewardID 类型 41** m_TimeQuestList.Remove(arg.Trim())（L1101–1106）——限时任务完成转收集。
- 存档：UISaveLoad.SaveData/LoadData 整体序列化（Mods\QuickSave\analysis\il-UISaveLoad-SaveData.txt L640–641 / LoadData L367–368）。
- **接取/移除调用点已定位**：`MovieEventMap+<SetQuest>c__Iterator30.MoveNext`（reverse\repl\ilfile_MovieEventMap_SetQuest_c__Iterator30_MoveNext.txt，110 行）：电影节点 men.**bCrossFade==true→PlayerStatus.RemoveQuest(men.strScenesName)**（"刪除進行中任務"，L52–69）；**否则→PlayerStatus.AddQuest(men.strScenesName)**（"進行中任務"，L70–82）；任务 ID 即 MovieEventNode.strScenesName；随后按 NextNodeID 续播电影（L83–99）。
- **AddQuest/RemoveQuest 方法本体已补 dump**（reverse\repl\il_PlayerStatus_AddQuest.txt / il_PlayerStatus_RemoveQuest.txt）：AddQuest=若 CheckQuest 假→查 QuestNode 加入 m_QuestList（限时任务另入 m_TimeQuestList）；RemoveQuest=若 CheckQuest 真→m_QuestList.Remove(Trim)。与 CheckQuest=两列表 Contains 口径一致，闭环。另 m_QuestList 的已知 Add：UIStart.BtnPlayerOkOnClick 开局加入 "M00000000"（il-UIStart.txt L2902–2905）。

### 7.4 成就侧通道（不双写列表）

`PlayerStatus.QuestCheckAchievement(strID,iType)`（il-PlayerStatus-QuestCheckAchievement.txt L1–14）：iType=0→AchievementManager.SetCollectionQuest(strID)；iType=1→SetDevelopQuest(strID)。
- SetDevelopQuest（il-AchievementManager.txt L940–1024）：RoundManager.QueryDevelop 已存在→返回；否则对 m_iCheckType==10 且 checkStringList 含该 ID 的成就 m_iNow++，达标→SetAchievementFinish；最后 RoundManager.SetDevelop(strID)。
- SetCollectionQuest（L520–604）：同构，m_iCheckType==2，RoundManager.SetCollection。
⇒ 成就系统只写 **RoundManager（周目持久化）**，**不回写 PlayerStatus 的两个列表**；列表写入仅 §7.1/§7.2 的调用点。AchievementData 中女主成就的核对字段即事件 ID（如 24010 秦红殇︻一︼ check=9007005，textfile-AchievementData.txt L120；24020 王蓉︻四︼ check=6002123，L130）。

---

## 8. 全表统计（2091 行）

### 8.1 按 iType（触发池）

| iType | 池 | 行数 |
|---|---|---|
| 0 | 主列表（自动/链式/战斗/小游戏/结局） | 1668 |
| 3 | 条件路由节点 | 155 |
| 4 | 逍遥谷闲逛 | 47 |
| 5 | 森林闲逛 | 37 |
| 6 | 湖畔闲逛 | 17 |
| 7 | 忘忧谷闲逛 | 26 |
| 8 | 城镇闲逛 | 19 |
| 9 | 市集闲逛 | 21 |
| 10 | 酒馆闲逛 | 11 |
| 11 | 茶馆闲逛 | 6 |
| 12 | 比武场闲逛 | 24 |
| 99 | 紧急事件 | 60 |
| 合计 | | **2091** |

闲逛池（4–12）合计 **208** 行；全部带条件（以回合窗 7 + 前置 9 为主）。

### 8.2 按 iDevelopType（演出跳转）

| 值 | 0 | 1 | 2 | 3 | 5 | 8 | 9 | 99 |
|---|---|---|---|---|---|---|---|---|
| 行数 | 1719 | 11 | 1 | 184 | 156 | 18 | 1 | 1 |

（4/6/7 为 0。156 条 type5 = 155 条 iType3 + 1 条异常 iType0 行 8017022。）

### 8.3 其他维度

- iSaveQuestID=1：**672** 行；=0：1419 行。
- sEndAdd≠0：**871** 行（链式/后备边）。
- iCondition=0：1582 行；有条件：509 行（条件码分布见 §2.5）。
- iPhy：普通/闲逛事件抽样全 0；仅紧急事件（99）消费（体力标签，§1/§4.2.1）。sImage 同理仅紧急按钮图标消费。
- PlotData：180 回合 = 105 自动 + 44 紧急 + 31 自由。
- DevelopBtnData：71 按钮；DevelopBtnRandomQuest：54 条（27 按钮×2）。

---

## 9. 女主结局事件前驱链（1–2 层反查）

反查方法：sEndAdd 列正向匹配（col10）+ iArg3 列（col6，type5 路由）+ TalkManager 选项按钮（iButtonType=3/5）+ RewardData 类型 21 + BattleAreaData 胜负奖励 + PlotData。

### 9.1 总表

| 结局事件 | 行号 | 直接前驱（触发方式） | 二层前驱 |
|---|---|---|---|
| 9009543 史燕 | L959 | 9009541（sEndAdd，L958） | 9009540（森林闲逛，回合 136–200 且 9009530 完成，L957）对话组 9009540 选项「一、跟上去看看」type3→9009541（TalkManager L8855） |
| 9009765 纪玟 | L1367 | 9009760（sEndAdd，L1362）；9009763（sEndAdd，L1365） | 9009760←路由 9009759（cond5 生产 idx1≥80，type5，L1361）；9009763←**战斗 210007 胜利奖励 920013**（BattleAreaData L256；RewardData L975），战斗由 9009762（iDevelopType3，L1364）发起 |
| 8051204 沈湘芸 | L717 | 本身即 iType7 忘忧谷池事件：cond9=8051203 完成 AND 回合[100,200] | 8051203（iType9 市集，cond9=8051202，L716）←8051202（iType7，cond9=8051201，L715）←8051201（iType7，cond9=8051101，L714）←8051101（iType7，cond2 好感 100035≥50 AND 回合[70,100]，L703） |
| 8054072 齐丽 | L904 | 8054066（sEndAdd，L901）；8054071（iType9 市集，sEndAdd，L903） | 8054066←路由 8054065（cond9=9009946 完成，type5，L900）；8054071 条件=回合[113,200] AND 8054067 完成 AND 9009946 完成 |
| 9007005 秦红殇 | L465 | **战斗 200039 胜利奖励 910007（类型 21）**（BattleAreaData L185；RewardData L881） | 战斗由 9007004（iDevelopType3，L464）发起←9007003（sEndAdd，L463）←9007002（路由 9007001 相关链）；9007001 为湖畔闲逛（回合 151–200 且 9006009 完成，L461）。战败奖励 910008 走另一分支 |
| 9009677 风吹雪 | L1139 | 对话组 9009675 选项「一、但愿执子之手，与子偕老」type3→9009677；「二、结拜义兄妹」→9009678（TalkManager L10777） | 事件 9009675（L1137）←**战斗 200078 胜利奖励 910085（类型 21）**（BattleAreaData L224；RewardData L959）；战斗由 9009674（iDevelopType3，L1136）发起。9009677 自身 sEndAdd→9009679 |
| 9008518 赵雅儿 | L510 | 本身即 iType7 池事件：cond9=9008516 AND 回合[100,200] AND 艺能(4,0)≥70 | 9008516（sEndAdd 链 L508）←9008515（L507）←9008514←对话组 9008513 选项「一、那敢情好啊！」type3（TalkManager L5345）；9008513 为 iType7 池（cond9=9008511，回合[100,200]，L506） |
| 9101053 任清璇 | L1566 | 9101049/9101050/9101052（sEndAdd，L1562/1563/1565）；9101059/9101060（sEndAdd，L1572/1573） | 9101050/9101052←对话组 9101048 三选项（TalkManager L14781）；9101048←**战斗 210025 胜利奖励 920041**（RewardData L1003）；9101049←**同一战斗战败奖励 920042**（BattleAreaData L274）；战斗由 9101047（iDevelopType3，L1560）发起。9101059/9101060←战斗 791008 胜/败奖励 791015/791016（BattleAreaData L396；RewardData L759–760），战斗由 9101058（L1571）发起 |
| 3032009 王蓉（小师妹线） | L103 | 3032006（sEndAdd，L101） | 3032005→3032004→3032003→3032002（sEndAdd 链 L97–100）；3032002←对话组 3032098 选项「一、去说些临别的话吧！」type3（TalkManager L1205）；3032098←路由 3032099（cond9=7900090 AND 6002123 完成，type5，L95）←3032001（sEndAdd，L94；PlotData L100 自动回合）。3032009 自身 sEndAdd→3032007；后续路由 9009223（cond9=3032009，L776）消费该标记 |
| 6002123 王蓉（背她回谷） | L1735 | **战斗 210099 胜利奖励 920368（类型 21）**（BattleAreaData L348；RewardData L1330） | 战斗由 6002122（iDevelopType3，L1734）发起←6002121（sEndAdd，L1733）←6002120（iType4 逍遥谷闲逛，回合[83,95] AND 3016001 完成，L1732） |
| 6014034 / 6014030（香儿线双分支） | L252 / L251 | 路由 6014033（cond9=6002117 完成；成功 type5→6014034，失败 sEndAdd→6014030，L253） | 6014033←6014003（sEndAdd，L246）←6014013（sEndAdd，L249）←路由 6014012（cond2 好感 100016≥70 AND 2115016 完成 AND 收集 10016003 AND 7800041/7910062/7910085 未完成，L247）；6002117←对话组 6002115 选项「一、香儿姑娘，我愿助妳一臂之力！」type3（TalkManager L15598）；6002115 为 PlotData L178 自动回合（cond9=9100005 AND 9009682 完成，L1730）。6014034→6014032（iDevelopType8 去地图 27）、6014030→6014031（去地图 26） |
| 10015003 蓝婷 | **无事件行** | 收集任务（§9.3） | — |

### 9.2 触发方式归纳

- **sEndAdd 链式**：史燕、齐丽（部分）、王蓉小师妹线、任清璇（对话分支后）。
- **闲逛池条件事件本体即结局**：沈湘芸 8051204、赵雅儿 9008518（iType7，cond9 前置+回合窗）。
- **战斗胜利奖励（RewardData 类型 21）**：秦红殇、风吹雪（先触发告白对话再选项）、纪玟（其一）、王蓉 6002123、任清璇（胜/败两条路）。闭环已验证：EndBattle 选胜/败奖励 ID→DoRewardID→类型21 置 m_bDevelopBattle+m_iDevelopBattleResultID→回养成 SetInitialState 演出（il_BattleControl_EndBattle.txt L110–192；il_RewardDataManager_DoRewardID.txt L359–397）。
- **type3 条件路由**：香儿线 6014034/6014030（以 6002117"帮助香儿"选择为开关）。
- **对话选项（TalkManager iButtonType=3）**：风吹雪最终抉择、任清璇奉承分支、王蓉临别分支、赵雅儿邀约分支。
- 所有结局行本身：iDevelopType=0、iPhy=0、iSaveQuestID=1、iCondition=0（池事件除外）——即"无条件演出+记录完成"，门槛全部在前驱。

### 9.3 蓝婷 10015003 的修正

10015003 **不在 DevelopQuestData**。它是 QuestDataManager 的任务「藍婷感情結局」（iQType=1，sFinshQType=(1,0,0)，textfile-QuestDataManager.txt L14）。
- 结局判定：ChildEndData 结局 60 = `(5,100058,100)*(6,0,10015003)`（好感≥100 AND 收集/完成标记，textfile-ChildEndData.txt L11）；结局 68（后宫结局）要求 10 位 NPC 好感≥100 + 全部 11 个女主标记（含 10015003）（L21）。
- 养成表内 4 个 type3 路由以 cond13 引用它：7910064/7910081/7910087/7910104（L1973/1990/1996/2013），决定蓝婷线后续分支。
- 写入通道：任务完成→UITalk.QuestCloseCheck→AddCollectionQuest("10015003")（§7.2）；相关任务 M99000117「藍婷給投名狀」开启条件 (9,10015003,0)（QuestDataManager L2017）。
- ChildEndData 类型 6 的双通道（collection OR developList）意味着其他 10 个女主 ID 走 m_DevelopQuestList，蓝婷走 m_CollectionList。

---

## 10. 待补充清单（最终版）

### 10.1 本版已解决（原编号）

- #1 紧急抽取 → §4.2.1（含 NoEmergencyQuest 调用方、sImage/iPhy 消费）。
- #2 奖励分发 → §5.3 全类型表（DoReward 不存在，解析全在 DoRewardID；类型 21/35/41 精确语义）。
- #3 AddCollectionQuest → §7.2（Trim 后 Add 无去重 + 成就 0 型 + NPC 标记解锁）。
- #4/#5/#6 CheckQuest/CheckItemAmount/IsHaveTalent → §2.4。
- #7 按钮状态 → §5.3 尾（SetDevelopBtnStatus 写入 + ReSetBtnStatus 消费，20006 内功特判）。
- #8 战斗结果 ID → DoRewardID 类型 21（§5.3）+ EndBattle 闭环；拼图胜负 → UIPuzzleGame（§4.7）。
- #10 忘忧谷 m_iNextQuestID → SetText bInFields==2 装填（§4.12）。

### 10.2 第三版状态：仅剩 1 项高优先 + 2 项低优先

**本版已解决**：
- A 调用点 → MovieEventMap.SetQuest 迭代器 30：bCrossFade→RemoveQuest，否则 AddQuest（§7.3）。
- B → UILiquor 全解码（EndGame 胜=1/负=0，胜+悟性1，离席=负，1.5 秒后 PrefabSmallGameEnd，§4.7）。
- C → **死功能结案**：Game 无 DevelopBtnRandomQuestManager 属性（members_Game.txt）+全 dump 零引用（§6）。
- E → BattleControl.DoReward(BattleTriggerClip)=DoRewardID(m_iTriggerValue1)+DoNextSchedule（§5.3）。
- F → UIEmergency 点击结算全解码；紧急 iPhy 全 0、无扣减（§4.2.1）。
- G → PrefabSmallGameEnd→UIDevelop.SmallGameCallBack→Start→SetInitialState 闭环（§4.7）。

**仍缺**：

| # | 待确定 | 精确"类型.方法" | 说明 |
|---|---|---|---|
| ~~A′~~ | ~~任务列表写入最后一环~~ **已解决** | PlayerStatus.AddQuest/RemoveQuest（reverse\repl\il_PlayerStatus_AddQuest.txt / il_PlayerStatus_RemoveQuest.txt） | AddQuest=CheckQuest 假→查 QuestNode 加入 m_QuestList（限时另入 m_TimeQuestList）；RemoveQuest=CheckQuest 真→m_QuestList.Remove(Trim)。见 §7.3/§11 |
| D | RewardNode.m_iCondition（按钮奖励条件）判定方 | 全 IL 搜索 "RewardNode::m_iCondition" 的 ldfld（低优先） | 仅 il-DevelopBtnDataManager.txt L70 一处 stfld、零读取；大概率死字段，可按死字段标注结案 |
| ~~H~~ | ~~GetMapRewardNode / CheckRewardHaveChangeScene~~ **已解决** | RewardDataManager（两方法已转储） | `GetMapRewardNode`=按 `m_iRewardID` 线性查找；`CheckRewardHaveChangeScene`=遍历元组判断是否含换场景类型。辅助语义，不影响主结论 |

已确认**不需要**补充的：GetNpcFriendly、UIEnd.PlayEnd、ChildEndData 条件判定、SetDevelopBtnStatus/ReSetBtnStatus、AddCollectionQuest/CheckQuest/CheckItemAmount/IsHaveTalent、UIEmergency 全部（含 SetEmergencyQuest/BtnEmergencyOnClick/BtnCancelOnClick）、RewardDataManager.DoRewardID、BattleControl.EndBattle/DoReward、UIPuzzleGame 全部、UILiquor 全部、Game.PrefabSmallGame/PrefabSmallGameEnd、UIDevelop.SmallGameCallBack、MovieEventMap.SetQuest 迭代器 30。

---

## 11. 证据文件索引

| 文件 | 内容 |
|---|---|
| il-UIDevelop.txt（11410 行） | 养成 UI 全部 91 方法；核心：SetPlot L6177、CheckConnectionQuest L6566、SetTalkScene L6722、DevelopQuestDataOpenClick L7091、SetText L7553、NextTalkMsg L8515、SetTalkReward L8881、BtnWanderOnClick L5070、WanderBtnMaskCheck L3958、SetInitialState L426、OnRoundEnd L10869 |
| il-DevelopQuestDataManager.txt（377 行） | 事件表加载/路由/查询 |
| il-DevelopPlotManager.txt（86 行） | 回合表加载 |
| il-DevelopBtnDataManager.txt（205 行） | 按钮表加载（3 奖励组+体力/心情类型） |
| il-DevelopBtnRandomQuestManager.txt（184 行） | 按钮随机事件表加载（无消费者） |
| il-PlayerStatus-*.txt | GetPropert/CheckCollectionQuest/QuestCheckAchievement 等 |
| il-AchievementManager.txt（1311 行） | SetDevelopQuest L940/SetCollectionQuest L520（成就侧通道） |
| il-ChildEndDataManager.txt（312 行） | 结局条件判定（类型 5/6/7/默认） |
| il-UITalk.txt（3158 行） | 地图对话：QuestCloseCheck L2696、SleepTimeCheck L1073、SpecialTalk L1560–1700 |
| il-NpcDataManager-GetNpcFriendly.txt | 好感读取 |
| textfile-DevelopQuestData.txt（2093 行） | 2091 事件行 |
| textfile-PlotData.txt（182 行） | 180 回合 |
| textfile-DevelopBtnData.txt（73 行） | 71 按钮 |
| textfile-DevelopBtnRandomQuest.txt（56 行） | 54 条随机事件配置 |
| textfile-TalkManager.txt（20755 行） | 对话组/选项/对话奖励 |
| textfile-RewardData.txt / textfile-BattleAreaData.txt | 战斗胜负奖励→类型 21 事件触发链 |
| textfile-QuestDataManager.txt / textfile-ChildEndData.txt / textfile-AchievementData.txt | 蓝婷任务/结局条件/成就核对 |
| textfile-NpcData.txt / textfile-String_table.txt | NPC 100017=无瑕子；提示文案（200085=体力消耗：，L446） |
| reverse\repl\il_UIEmergency_SetEmergencyQuest.txt（728 行） | 紧急抽取：过滤→min(候选,3)→不放回随机；sImage/iPhy 消费；NoEmergencyQuest 调用方 |
| reverse\repl\il_RewardDataManager_DoRewardID.txt（1132 行） | 奖励全类型 1–43；类型 21 战斗返回标志、35 结局、41 收集+限时移除 |
| reverse\repl\il_RewardDataManager_DoReward.txt | "method not found" 存根（DoReward 不存在） |
| reverse\repl\il_BattleControl_EndBattle.txt（198 行） | 胜/败奖励 ID 选择→DoRewardID 一次；实战+1(天赋25) |
| reverse\repl\il_PlayerStatus_{AddCollectionQuest,CheckQuest,CheckItemAmount,IsHaveTalent,SetDevelopBtnStatus}.txt | §2.4/§5.3/§7.2 判定与写入口径 |
| reverse\repl\il_UIDevelop_ReSetBtnStatus.txt（381 行） | 按钮状态消费（20006 内功特判） |
| reverse\repl\members_BattleControl.txt / members_MovieEventMap.txt / types_MovieEventMap_.txt | 候选方法/迭代器真实类型名（SetQuest=c__Iterator30） |
| Mods\AutoMiniGame\logs\ilall-UIPuzzleGame.txt（1955 行） | 拼图胜负写入（ClickEnd/Update/BtnCancelOnClick） |
| Mods\AutoMiniGame\logs\il-Game-PrefabSmallGame.txt（381 行） | 小游戏预制体装载（PuzzleGame/Liquor/生产/宝箱） |
| Mods\ModManager\logs\ilall-QuestDataManager.txt | 任务表仅加载/查询，无列表写入（排除依据） |
| Mods\QuickSave\analysis\il-UISaveLoad-{SaveData,LoadData}.txt | m_QuestList/m_TimeQuestList 存档序列化 |
| Mods\AnswerHighlight\analysis\il-UIEmergency.txt（987 行，ilall） | 紧急按钮点击结算（PhysicalCheck→EmergencyQuestOpen）、取消（CloseBelowProperty） |
| Mods\AnswerHighlight\analysis\il-UILiquor.txt（1207 行，ilall） | 饮酒胜负（EndGame）、酒量=GetPropert(4,6)、胜+悟性1、离席=负、返回 |
| reverse\repl\il_Game_PrefabSmallGameEnd.txt（127 行） | 小游戏返回：恢复 cFormDevelop→UIDevelop.SmallGameCallBack |
| reverse\repl\il_BattleControl_DoReward.txt（12 行） | 战斗内触发奖励 DoRewardID(m_iTriggerValue1)+DoNextSchedule |
| reverse\repl\members_Game.txt | Game 无 DevelopBtnRandomQuestManager 属性（死功能结案依据） |
| reverse\repl\ilfile_MovieEventMap_SetQuest_c__Iterator30_MoveNext.txt（110 行） | 任务接取/移除调用点（AddQuest/RemoveQuest，strScenesName） |
| reverse\repl\il_PlayerStatus_AddQuest.txt / il_PlayerStatus_RemoveQuest.txt | 任务列表写入本体（lead 补 dump）：AddQuest=若 CheckQuest 假→查 QuestNode 加入 m_QuestList（限时任务另入 m_TimeQuestList）；RemoveQuest=若 CheckQuest 真→m_QuestList.Remove(Trim)。与 CheckQuest=两列表 Contains 口径一致 |

（完）
