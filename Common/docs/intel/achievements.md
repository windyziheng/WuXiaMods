# 《侠客风云传》v1.0.3.1 成就系统与「江湖历练」调查报告

- 调查对象：原版游戏数据（`Config\TextFiles` 经 REPL 转储）+ 托管代码 IL 转储。`Mods\Library` 内数据 Mod 已禁用，仅作 schema 参考，不作为结论依据。
- 证据文件缩写：
  - **AM** = `Mods\AnswerHighlight\analysis\il-AchievementManager.txt`（1311 行）
  - **RM** = `Mods\AnswerHighlight\analysis\il-RoundManager.txt`（551 行）
  - **PS** = `Mods\AutoMiniGame\logs\ilall-PlayerStatus.txt`（5341 行）
  - 其余 IL/表文件在引用处给出相对路径与行号。
- 方法：只读分析；所有结论附 IL 行号或表行号；无法从已转储代码证实的环节一律列入 §8「待补充 dump」，不做臆测。

---

## 0. 结论摘要

1. **「江湖历练」不是成就点数，也不是换称号的货币，而是成就系统第三个分类（页签）的名称**，对应 `AchievementData.iType=2` 的 32 条「特殊成就」。证据：`String_table` 中成就系统只有三个分类名（武林通鉴 / 侠客风云 / 江湖历练，行 346–348、1256–1258），与 AchievementData 的三个 iType 分组一一对应；全部已转储代码中不存在任何「点数 / 货币」字段或消费逻辑（§2）。
2. 因此「江湖历练获得方式」= **iType2 这 32 条成就各自的解锁条件**（开箱、乞丐结局、陷阱/滑冰电影、打杂 500 次、收集事件、称号等），全表翻译见 §7.3。
3. 成就进度 `m_iNow` 与完成状态 `m_iOpenType` **全局持久化于 Steam 云存档 Round.dat**，跨存档累计；但「同一事件是否重复计数」的去重名单是**按存档 GUID 分开**的（§5）。这是理解 31030「虔诚信徒×3」等成就的关键。
4. 更正两条既有认知（§3.4）：`GetAchievementCountNow(id)` 返回的是 **m_iNow（当前进度计数）**，不是 m_iOpenType；返回 m_iOpenType 的是 `GetAchievementOpen(id)`。AchievementData 实际为 **164 条数据行**（`# lines=165` 含列头）。
5. 补充 dump 全部闭环（§4.1/§6/§7.2.1/§8）：**911143「武林通鉴」= 成就界面标题已证实**（CalculateAchi），完成数/总数展示=m_iFinishCount/类总数；**SetMovie 调用方=PlayMovieGroup**（每播一组按组 ID 上报）；**宝箱 iStatus=开箱结果**（成功协程开头传 0、失败传 1，任何箱型成功都计）；**任务→收集**=EventCubeTriggleNode（nodeType0+任务存在+非反相→RemoveQuest+AddCollectionQuest）；**金饭碗发放链闭环**（31022 完成态 → 开场说书人 CheckAchievement → 奖励 500063 → 990134×1）；**GetPropert 属性组映射全译**。**天赋 216 门槛=31022 进度≥1（1 个乞丐结局）**，与金饭碗要求的「完成态（5 种）」是两条不同门槛。

---

## 1. 证据盘点

| 文件 | 内容 | 状态 |
|---|---|---|
| `analysis\textfile-AchievementData.txt` | 成就总表，164 数据行，9 列 | 已全读 |
| `analysis\il-AchievementManager.txt` | 成就管理器全部 15 个方法 | 已全读 |
| `analysis\il-RoundManager.txt` | 周目/云存档管理器全部 27 个方法 | 已全读 |
| `analysis\il-UIEnd.txt` | 结局播放 → 成就触发链 | 关键段已读 |
| `analysis\il-UIStart.txt` | 天赋解锁判定、圣堂之力、开局授予称号 | 关键段已读 |
| `analysis\il-UIDevelop.txt` | 养成按钮/事件 → 成就触发链 | 关键段已读 |
| `analysis\il-UIMining.txt` | 挖矿全收集触发 | 关键段已读 |
| `analysis\il-UIStatus.txt` | 称号持有/装备 UI | 关键段已读 |
| `analysis\il-ChildEndDataManager.txt` | 子结局条件判定 CheckEnd | 已全读 |
| `analysis\il-MovieEventMap+_SetCollection_c__Iterator31-MoveNext.txt` | 电影收集节点 → AddCollectionQuest | 已全读 |
| `analysis\il-MovieEventMap+_SetQuest_c__Iterator30-MoveNext.txt` | 电影任务节点 → AddQuest | 已全读 |
| `Mods\AutoMiniGame\logs\ilall-PlayerStatus.txt` | AddTitle / AddCollectionQuest / QuestCheckAchievement / LoadRoundGuidData | 关键段已读 |
| `analysis\textfile-{TitleData,TalentData,DevelopBtnData,DevelopQuestData,MainEndData,ChildEndData,TreasureBox,String_table,EndMoveData,JourneyData}.txt` | 配套数据表 | 已读 |
| `reverse\movies\M0000/M0001/M0005/M0016/M0022/M0023/M0026.txt` | 场景电影组转储（含 strDesc） | 关键组已读 |
| `analysis\textfile-UnAchievementData.txt` | 原版转储为 `null` | 无内容（§8） |
| `reverse\repl\il_UIAchievement_Show.txt` / `il_UIAchievement_CalculateAchi.txt` | Show → CalculateAchi；911143 标题绑定、完成数/总数展示 | 已全读（SetAchiNodeData/ReSetVisible 低优先残留，§8） |
| `reverse\repl\il_MovieEventMap_PlayMovieGroup.txt` | **SetMovie(group.ID) 调用方** | 关键段已读 |
| `reverse\repl\il_MovieEventTrigger_PlayMovie.txt` | 无 Achievement 调用（排除） | 已 grep |
| `reverse\repl\ilfile_TreasureBox_OpenBoxAndGetReward_c__Iterator45_MoveNext.txt` | 成功开箱 → SetTresureOpen(0,…) + 发奖励 | 已全读 |
| `reverse\repl\il_EventCubeTriggleNode_QuestToCollection.txt` | 任务→收集节点级转换 | 已全读 |
| `reverse\repl\il_TreasureBox_GameEnd.txt` | 宝箱结算 → SetTresureOpen(1,…) 失败分支 | 已全读 |
| `reverse\repl\il_MovieEventMap_SetMovieStatus.txt` / `il_MovieEventMap_PlayMovie.txt` | 电影播放入口（均无 SetMovie 调用） | 已全读 |
| `reverse\repl\il_MovieEventCube_QuestToCollection.txt` | 任务→收集：委托节点级转换 | 已全读 |
| `reverse\repl\il_RewardDataManager_DoRewardID.txt` | 奖励类型 7/13/20/21 → 道具/称号/电影/养成成就 | 关键段已读 |
| `reverse\repl\il_MovieEventMap_SetRewardIndex.txt` | 电影奖励节点 → DoRewardID | 已全读 |
| `analysis\textfile-RewardData.txt` | 奖励 500063=(7,990134,1,0) 金饭碗 | 关键行已读 |
| `reverse\repl\il_PlayerStatus_GetPropert.txt` / `il_PlayerStatus_BuildBasePropert.txt` / `search_PlayerStatus_PropertyCount.txt` | 属性组/索引映射 | 已全读 |
| `Mods\AutoMiniGame\logs\il-UITreasureBox-SetEnd.txt` | 解谜胜负 → m_iGameResult | 关键段已读 |
| `analysis\textfile-{NpcData,AbilityBookData,ItemData}.txt` | NPC 名/技艺书 sLink/道具 990134 | 关键行已读 |
| `Heluo.Wulin.UI.UIAchievement` 其余 IL | SetAchiNodeData / ReSetVisible（单条渲染、iEndMove、页签切换） | 未转储（低优先，§8） |

---

## 2. 「江湖历练」的本质

### 2.1 字符串证据（唯一出处）

`analysis\textfile-String_table.txt`：

```
行346: 140001  成就系统字符串  武林通鉴
行347: 140002  成就系统字符串  侠客风云
行348: 140003  成就系统字符串  江湖历练
行1256: 911143  成就  武林通鉴
行1257: 911144  成就  侠客风云
行1258: 911145  成就  江湖历练
```

全表搜索「历练 / 成就」仅这 6 条（无「历练点数」「成就点数」之类字符串）。消费方已证实为 `UIAchievement.CalculateAchi`：**m_LabelTitle = StringTable.GetString(911143)**（`reverse\repl\il_UIAchievement_CalculateAchi.txt` 行 5–8）——成就界面标题即「武林通鉴」；911144/911145 的页签切换代码未转储（低优先残留，§8）。

### 2.2 与数据分组的对应

- `AchievementData` 恰好三个 iType 分组：iType0=31 条（主结局）、iType1=101 条（子结局+养成事件收集）、iType2=32 条（特殊成就）。
- `AchievementManager.LoadFile` 按 iType 建 `AchievementKindNode`（AM 行 39–45、211–247），每类维护 `m_iFinishCount`（已完成数，AM 行 177–186）。
- 成就界面入口：`UIStart.OnGameAchievementClick`（`analysis\il-UIStart.txt` 行 3263–3293）找到 tag=cForm 下名为 `cFormAchievement` 的对象 → `UIAchievement::Show`（行 3282）→ `CalculateAchi`（reverse\repl\il_UIAchievement_Show.txt 行 8–10）。

**已证实部分**：CalculateAchi 无条件置 m_LabelTitle=911143「武林通鉴」（行 5–8），并按 `m_iType` 取对应分类节点展示（行 9–31）——911143 与成就界面/分类体系的绑定成立。**已证实（UIAchievement 全量 IL）**：`m_iType` 0/1/2 分别绑定 911143 武林通鉴 / 911144 侠客风云 / **911145 江湖历练**（`il-UIAchievement.txt` IL_005C–00C8）。即"江湖历练"确为 iType2 分类。

### 2.3 排除「点数 / 货币」假说

- `TitleData` 只有 3 列：`iID / sTitle / sTip`（`textfile-TitleData.txt` 行 2），**无任何价格/消耗列**。
- 称号获取 = `PlayerStatus.AddTitle(iID)`（PS 行 2308–2325）：查表有效 → `AchievementManager.SetTitle(titleID)` + `m_TitleIDList.Add`。来源：
  1. **开局固定授予 10001「江湖小虾米」**：`UIStart.BtnPlayerOkOnClick` 内 `ldc.i4 10001; callvirt PlayerStatus::AddTitle`（`il-UIStart.txt` 行 2882–2884）。
  2. **奖励类型 13**：`UIDevelop.SetTalkReward`（`il-UIDevelop.txt` 行 9036–9042）与 `RewardDataManager.DoRewardID`（`reverse\repl\il_RewardDataManager_DoRewardID.txt` 行 303–309）均有 `iType==13 → AddTitle` 分支。
- 称号 UI 无任何购买逻辑：`UIStatus.SetTitleData`（`il-UIStatus.txt` 行 3737–3893）中「持有数」= `m_TitleIDList.Count`（行 3757–3765）、「总数」= TitleData 全表条数（行 3766–3774）；`CheckPlayerTitle`（行 4042–4065）只查持有；`BtnTitleUseOnClick`（行 4067 起）仅把选中称号写入 `m_iTitleID`（行 4089–4090，装备/展示），无扣费。
- 相关字符串只有 `120023 称号 目前新获取的江湖称号`、`210013 提示讯息 恭喜获得新称号！`（String_table 行 296、471）。
- `JourneyData`（行 2：`iID/sTip/sTimeBtn`）是剧情旅程回顾文本，与货币无关。

**结论**：江湖历练 = iType2 成就分类名。该分类下每条成就的解锁条件见 §7.3。界面计数展示已证实：`LabelFinishCount`=该类 `m_iFinishCount`（已完成数）、`LabelMaxCount`=该类成就总数（CalculateAchi 行 15–31）——**「历练」相关展示就是成就完成计数，不存在独立点数/货币**。

---

## 3. 成就系统架构

### 3.1 数据加载（AM LoadFile，行 1–209）

- 列解析（行 39–90）：`[0]iType [1]iID [2]sAchName [3]sAchExplain [4]sUIImage [5]iEndMove [6]iCheckType [7]strCheckValue [8]iCount`。
- **状态从云存档恢复**：`m_iOpenType ← RoundManager.GetAchievementState(id)`（行 91–95）；`m_iNow ← RoundManager.GetAchievementNow(id)`（行 96–100）。
- checkType **3/4/5/12**：`strCheckValue.Split(',')` → `Int32.Parse` → `m_checkValueList`（行 102–151）。
- checkType **2/10**：`Split(',')` → 字符串原样 `m_checkStringList.AddRange`（行 153–176）。
- 加载时若 `m_iOpenType==1` → 所属分类 `m_iFinishCount++`（行 177–186）。

### 3.2 统一解锁模式（所有 Set* 共用）

以 SetMainEnd 第一遍为例（AM 行 316–346）：

```
m_iNow++                                  (行316–321)
if (m_iNow >= m_iCount && m_iOpenType==0) (行322–329)
    m_iOpenType = 1                       (行330–332)
    RoundManager.SetAchievementFinish(id) (行333–335)
    RoundManager.SetAchievementNow(id, m_iNow) (行336–340)
else
    RoundManager.SetAchievementNow(id, m_iNow) (行342–346)
```

即：**进度每次触发都 +1 并立即写云存档；达到 iCount 且未完成过才置完成**。`iCount=0` 的成就（23xxx/24xxx）首次触发即完成。完成后 `m_iNow` 仍会继续累计（不封顶）。

### 3.3 持久化（RM）

- `GetAchievementState`（RM 行 355–368）：`myRound.AchievemetIsFinish(id)` → 1/0。
- `GetAchievementNow`（行 370–379）：`myRound.AchievemetNowCount(id)`。
- `SetAchievementFinish`（行 381–390）/`SetAchievementNow`（行 392–402）：写入后 `SaveRound()`。
- 注意字段名拼写为 **Achievemet**（原文如此）。`SaveRound`（行 97–122）把 `myRound` JSON 序列化后经 `SteamRemoteStorage` 写入云端 **Round.dat**；`LoadRound`（行 56–95）反之。

### 3.4 两个查询 getter（更正既有认知）

- `GetAchievementCountNow(iID)`（AM 行 1220–1264）：命中返回 **`m_iNow`**（行 1242–1244，`ldfld m_iNow; ret`），未命中返回 0。**不是** m_iOpenType。
- `GetAchievementOpen(iID)`（AM 行 1266–1310）：命中返回 **`m_iOpenType`**（行 1288–1290），未命中返回 0。
- 用途区分：天赋解锁判定用 `GetAchievementCountNow`（§6）；电影分支节点 `MovieEventMap.CheckAchievement` 用 `GetAchievementOpen`（`il-MovieEventMap+_CheckAchievement_c__Iterator3E-MoveNext.txt` 行 48–87）：>0 → 播 iOption3 节点，否则播 iOption4——按「是否已完成」选剧情分支（如金饭碗发放，§6）。

---

## 4. checkType 语义复核（含触发源）

去重守卫全部落在 **当前存档 GUID 的名单**上（§5.3）。下表「+1」均指 `m_iNow++` 并走 §3.2 解锁模式。

| checkType | 方法（AM 行号） | 匹配逻辑 | 去重守卫 | 数据中的使用 |
|---|---|---|---|---|
| 0 | SetMainEnd 第一遍（278–355） | `TryParse(strCheckValue)==iEndID`（行 304–315） | `QueryEndNumber(iEndID)` 为真直接 ret（行 280–283） | iType0 全部 31 条 |
| 1 | SetChildEnd（428–518） | `TryParse(strCheckValue)==iEndID` | 同上 | 20xxx/21xxx/22xxx 共 31 条 |
| 2 | SetCollectionQuest（520–604） | `m_checkStringList.Contains(strCollection)` | `QueryCollection(str)` | 31023、31026–28、31032–37、31039、31042–47 |
| 3 | SetMovie（606–690） | `m_checkValueList.Contains(iMovie)` | `QueryMovie(iMovie)` | 31024/31025/31030/31038/31040/31041。调用方=`MovieEventMap.PlayMovieGroup` 末尾 SetMovie(group.ID)（repl 行 71–74） |
| 4 | SetMainEnd 第二遍（356–414） | `m_checkValueList.Contains(iEndID)`（行 369–374） | 与第一遍共用行 280–283 守卫 | 31020/31021/31022（乞丐结局列表） |
| 5 | SetDevelopBtn（692–772） | `m_checkValueList.Contains(iBtn)`（行 715–722） | **无守卫 → 纯累计，不去重** | 31029（打杂+下厨 500 次） |
| 6 | SetTresureOpen(iStatus,strChestID)（774–864） | `TryParse(strCheckValue)==iStatus`（行 801–812） | `QueryChest(strChestID)`（行 776–779）；末尾 `SetChest`（行 862–863） | 31017/31018/31019（strCheckValue 均为 0）。iStatus=开箱结果：成功协程 OpenBoxAndGetReward 开头传 0（repl 迭代器行 12–17），GameEnd 失败分支传 1 不计；无箱型过滤 |
| 7 | SetMinningAllGet（866–938） | 无条件 +1 | 无 | **数据未使用（死代码）** |
| 10 | SetDevelopQuest（940–1024） | `m_checkStringList.Contains(strDevelop)` | `QueryDevelop(str)` | 23xxx/24xxx 共 70 条 |
| 11 | SetTitle（1026–1110） | `TryParse(strCheckValue)==title` | **无守卫** | 30001（称号 10001） |
| 12 | SetNoHaveGFriend(iEndID,childEndList)（1112–1218） | 列表含 iEndID → 跳过（行 1135–1140）；列表含任一 childEnd → 跳过（行 1141–1166）；否则 +1 | 无守卫；末尾再调 `RoundManager.SetMainEnd(iEndID)`（行 1216–1217） | 31031 |

### 4.1 触发源（已证实的调用链）

- **主结局**：`UIEnd.PlayEnd(iID,iType)` 当 `m_iPlayType==0` → `AchievementManager.SetMainEnd(iID)`（`il-UIEnd.txt` 行 244–249）。
- **子结局 + 12 型**：`UIEnd.SetMainEnd()`（行 260–323）：`m_iPlayType==0` 且 `MainEndDataNode.m_iChildEndPlay!=0`（行 282–287）时，`m_ChildEndIDList = ChildEndDataManager.CheckEnd()`（行 288–291），逐个 `SetChildEnd`（行 300–302），再 `SetNoHaveGFriend(m_iID, m_ChildEndIDList)`（行 311–316）。`m_iPlayType!=0` 时改为显示成就面板 `m_AchiBase`（行 318–322）。
  - **注意**：`iChildEndPlay==0` 的主结局（2/6/8/11/12/17/18 及全部乞丐结局，`textfile-MainEndData.txt`）**不会**触发 SetChildEnd / SetNoHaveGFriend。
- **收集（checkType2）**：`PlayerStatus.AddCollectionQuest(strID)`（PS 行 898–909）→ `QuestCheckAchievement(strID,0)`（PS 行 4074–4080）→ `SetCollectionQuest`。AddCollectionQuest 的上游：
  - 电影 `SetCollection` 节点：`MovieEventMap+<SetCollection>c__Iterator31.MoveNext` 行 103–107，用节点的 `strScenesName` 作为收集 ID（先 CheckCollectionQuest 去重）。
  - `UITalk` 对话收集（`il-UITalk.txt` 行 1607、2739–2894 共 7 处）。
  - 任务→收集转换（已证实）：`MovieEventCube.QuestToCollection`（repl）遍历 mustHaveList/oneHaveList → `EventCubeTriggleNode.QuestToCollection`（repl）：**m_nodeType==0 且 CheckQuest(strValue)==true 且 m_bInverse==false → RemoveQuest + AddCollectionQuest**（行 3–37）。20000037/38 等 SetQuest 型 ID 由此进入收集列表。
- **养成事件（checkType10）**：`QuestCheckAchievement(eventID.ToString(),1)` → `SetDevelopQuest`。UIDevelop 中 7 处调用，均发生在 `iSaveQuestID=1` 的养成事件首次记入 `m_DevelopQuestList` 时：
  - `WanderBtnMaskCheck`（行 3958–4182，调用 4099）、`BtnWanderOnClick`（5070–5300，调用 5198）、`CheckConnectionQuest`（6566–6720，调用 6614/6689/6716）、`SetTalkScene`（6722–6913，调用 6746）、`NextTalkMsg`（8515–8840，调用 8745）。
- **按钮（checkType5）**：`UIDevelop.SetBtnEventReward()` 开头即 `SetDevelopBtn(m_DevelopBtnDataNode.m_iBtnID)`（`il-UIDevelop.txt` 行 5605–5611）——每结算一次养成按钮奖励计一次，无去重。
- **称号（checkType11）**：`PlayerStatus.AddTitle` → `SetTitle`（PS 行 2316–2319）。
- **奖励驱动（补充触发源）**：`RewardDataManager.DoRewardID`（`reverse\repl\il_RewardDataManager_DoRewardID.txt`）：奖励类型 **7 → AddItem**（行 295–302）；**13 → AddTitle**（行 303–309）；**20 → PlayerStatus.CheckMovieAndPlay**（行 352–358；PS 行 2584–2614：m_EventList 去重后 → `MovieEventTrigger.PlayMovie`）；**21 → 养成战斗结算事件**：对应 DevelopQuestNode.m_iEventType==2 且未入 m_DevelopQuestList 时 Add + `QuestCheckAchievement(eventID,1)`（行 359–397）——checkType10 的又一触发源。电影节点 `SetRewardIndex` 直接调 `DoRewardID(iTextOrder)`（`reverse\repl\il_MovieEventMap_SetRewardIndex.txt` 行 3–6）。
- **电影分支节点 CheckAchievement（只读，非触发）**：`GetAchievementOpen(iOption1)>0` → 播 iOption3 节点，否则播 iOption4（`il-MovieEventMap+_CheckAchievement_c__Iterator3E-MoveNext.txt` 行 48–87）。实例：金饭碗发放（§6）。
- **挖矿（checkType7）**：`UIMining.SetEnd`（`il-UIMining.txt` 行 1489 起）：单局挖矿集齐 **100001–100009 共 9 种不同矿石**（行 1514–1556）→ `SetMinningAllGet`（行 1557–1558）。因数据未引用，实际无成就效果。
- **宝箱（checkType6）调用方（已闭环）**：`TreasureBox.GameEnd`（`reverse\repl\il_TreasureBox_GameEnd.txt` 行 6–24）：`m_iGameResult==1`（解谜成功，由 `UITreasureBox.SetEnd(bWin)` 置位：胜→1，`Mods\AutoMiniGame\logs\il-UITreasureBox-SetEnd.txt` 行 23–25；败→0，行 178–179）→ `OpenBoxAndGetReward` 协程；**否则 → `SetTresureOpen(1, m_strBoxID)`**（行 16–20，`ldc.i4.1`）并置 m_OpenOK=false。成功协程 `Iterator45.MoveNext` 第一状态**开头即 `SetTresureOpen(0, m_strBoxID)`**（`reverse\repl\ilfile_TreasureBox_OpenBoxAndGetReward_c__Iterator45_MoveNext.txt` 行 12–17），随后 m_bOpen=true、记入 m_TreasureBoxIDList、TreasureBox.CheckAchievement()、播 Open 动画；第二状态 DoRewardID(m_iRewardID) 发奖励（行 71–76）。**iStatus=开箱结果（0 成功/1 失败），无箱型过滤**；原「iStatus↔iBoxType」推断作废。
- **电影（checkType3）调用方（已证实）**：`MovieEventMap.PlayMovieGroup`（`reverse\repl\il_MovieEventMap_PlayMovieGroup.txt` 行 71–74）：播放组内 bMovieStart 节点后 **`SetMovie(group.ID)`**——每播一个电影组按组 ID 上报一次，去重在 AchievementManager 侧（QueryMovie，每存档每组 1 次）。SetMovieStatus / PlayMovie / MovieEventTrigger.PlayMovie 均无 SetMovie 调用（已排除）。

---

## 5. RoundManager 两层存储与周目计数规则

### 5.1 全局层 `myRound`（RoundData → 云存档 Round.dat）

字段：`finishGuidList`（通关存档 GUID 列表）、`iNormalLevelCount / iProLevelCount / iMasterLevelCount`（难度 1/2/3 通关次数）、`iStartBegger`（带天生废柴通关次数）、成就完成/进度表（Achievemet*）。

### 5.2 存档层 `nowGuidSaveData`（GuidSaveData → 云端以 GUID 命名的文件）

字段：`guid`、`iDifficulty`、`openTalentList`、`finishList`（本存档达成过的结局 ID）、`collectionQuestList`、`developQuestList`、`movieList`、`openChestList`。
- `OpenGuidData(guid)`（RM 行 124–170）：按 GUID 读/建；`SaveGuidData`（行 172–197）写回。
- `PlayerStatus.LoadRoundGuidData()`（PS 行 44–63）：以存档 `m_gGuid` 打开；**新 GUID** 时记录 `m_iBattleDifficulty` 与开局三天赋（`SetNowGuildDifficulty` RM 行 199–207、`SetNowGuildTalent` 行 209–223）。天赋 216「天生废柴」由此进入 openTalentList。

### 5.3 去重 scope（关键规则）

`QueryEndNumber`（RM 行 404–414）/`QueryCollection`（433–443）/`QueryDevelop`（462–473）/`QueryMovie`（494–504）/`QueryChest`（523–533）全部检查 **nowGuidSaveData 的对应名单**。对应 Set*（416–431 / 445–460 / 475–492 / 506–521 / 535–550）先 Contains 再 Add。

**推论**：同一结局/电影/宝箱/收集/养成事件，在**同一存档**内只计 1 次；在**不同存档（不同 GUID）**中会再次计入全局 `m_iNow`。成就进度本身跨存档累计（§3.3）。

### 5.4 通关计数 SetMainEnd（RM 行 225–301）

```
iEndID >= 20 → 跳过通关计数（行233–235），仅 SaveRound + 记录结局
iEndID < 20 且 guid≠Empty 且 finishGuidList 不含该 guid：
    finishGuidList.Add(guid)                       (行247–251)
    按 guid.iDifficulty：1→iNormalLevelCount++     (行252–261)
                       2→iProLevelCount++          (行262–271)
                       3→iMasterLevelCount++       (行272–281)
    openTalentList.Contains(216) → iStartBegger++  (行282–292)
    SaveRound                                      (行293)
最后：QueryEndNumber→SetEndNumber（本存档 finishList，行296–300）
```

- `SetChildEnd`（行 303–310）：只记本存档 finishList，**不计通关**。
- **`GetFinishCount()`（行 334–343）= finishGuidList.Count** = 「达成过 <20 主结局」的**不同存档数**。
  - MainEndData 中 ID<20 的结局共 18 个（1–18，行3–20），其中 4/5 无成就条目；有成就的真结局 16 个：1,2,3,6,7,8,9,10,11,12,13,14,15,16,17,18。达成 4/5 同样计通关。
  - 乞丐/失败结局 32,33,86–95,97,98,99 均 ≥20，**不计通关**（但仍可解锁对应成就、仍记入本存档 finishList）。
  - 同一存档反复通关只算 1 次（GUID 去重）；新开存档再通关才 +1。
- **`GetTemplePowerCount()`（行 312–332）= `Mathf.Min(7, iMasterLevelCount+iProLevelCount+iNormalLevelCount)`**，即圣堂之力上限 7，等于三难度通关次数之和（封顶 7）。
  - 用途：`UIStart.ShowCreatePlayerBackground`（`il-UIStart.txt` 行 1264–1269）取该值；`UpdateTemple`（行 1657–1739）：每启用 1 点 → 初始气血上限 +100（基 800）、内力上限 +100（基 400）、属性点 +10（基 30）（行 1715–1738），同时锁定一组属性（`m_bTempleLockList`，`RandomValue` 行 1741 起按索引段隐藏属性）。玩家在开局圣堂界面自行决定启用几点（行 3867–3924 的加减逻辑）。
- **`GetStartBeggerCount()`（行 345–353）= iStartBegger** = 携带天赋 216「天生废柴」且首次通关（<20 结局）的存档数。

---

## 6. 成就 → 天赋解锁链

`TalentData.sOpenCondition`（`textfile-TalentData.txt` 行 2 第 3 列）格式 `iType,iValue`；判定在 `UIStart.GetTalentDataNode`（`il-UIStart.txt` 行 2489–2608），不满足则从可选列表剔除：

| 需求 iType | 判定（行号） | 语义 |
|---|---|---|
| 1 | 2510–2519 | `GetFinishCount() >= iValue`（通关次数） |
| 2 | 2520–2531 | `GetAchievementCountNow(iValue) > 0`（指定成就有进度） |
| 3 | 2532–2547 | `count(10007)+count(20007) >= iValue`（宝藏王+富甲天下进度和） |
| 4 | 2548–2559 | `count(21012) >= iValue`（情圣进度） |
| 5 | 2560–2569 | `GetStartBeggerCount() >= iValue`（废柴通关次数） |
| 6 | 2570–2581 | `count(31022) >= iValue`（乞丐中的霸主进度） |

实际天赋需求（TalentData 行号）：

| 天赋 | sOpenCondition | 解锁条件（翻译） |
|---|---|---|
| 215 人见人爱（行17） | 1,1 | 通关 1 次 |
| 305 救世菩萨（行25） | 1,1 | 通关 1 次 |
| 306 混世魔王（行26） | 1,1 | 通关 1 次 |
| 307 心宽体胖（行27） | 1,1 | 通关 1 次 |
| 304 老子有钱（行24） | 3,1 | 达成 10007 宝藏王 **或** 20007 富甲天下（进度和≥1） |
| 214 前世情缘（行16） | 4,1 | 达成 21012 情圣（子结局 68） |
| 217 转世神童（行19） | 5,1 | 带天生废柴通关 1 次 |
| 216 天生废柴（行18） | 6,1 | 31022 乞丐中的霸主**进度≥1**＝任意 1 个乞丐结局（代码查 GetAchievementCountNow=m_iNow 进度；成就本身需 5 种，天赋门槛只要 1 种） |
| 218 双手情人（行20） | 2,31047 | 31047 左拥右抱有进度（收集 20000037，count=1 即达成） |

成就表内红字标注与此一致：10007/20007【开启天赋：老子有钱】、21012【前世情缘】、31047【双手情人】。
**注意（两条门槛不同，均已证实）**：
- 天赋 216 天生废柴：iType6 查 `GetAchievementCountNow(31022)>=1`，即 **m_iNow 进度≥1（1 个乞丐结局）**。
- 【开局道具：金饭碗】（道具 990134，ItemData 行 831）：开场说书人电影 M0005/M0026 组 10500001「說書人講古」的起始节点 node224 `CheckAchievement(iOption1=31022, iOption3=225)`（movies\M0005.txt 行 231、M0026.txt 行 231）——查的是 **GetAchievementOpen（完成态，需 5 种乞丐结局）**；成立则 node225 `SetRewardIndex(500063)` → `MovieEventMap.SetRewardIndex`（repl 行 3–6）→ `RewardDataManager.DoRewardID(500063)` → RewardData 行 339 `(7,990134,1,0)` = 类型 7 AddItem → **金饭碗×1**。

---

## 7. 全表 164 条成就条件翻译

通用规则：除注明外均为「该存档首次达成即 +1，全局累计到 iCount 解锁」；iCount=1 即一次达成。

### 7.1 iType0「武林通鉴」——主结局（31 条，全部 checkType0，iCount=1）

| ID | 成就名 | 条件：达成结局（MainEndData iEndID） |
|---|---|---|
| 10001 | 武林盟主 | 主结局 1 武林盟主 |
| 10002 | 天下霸图 | 主结局 2 天下霸图 |
| 10003 | 安国侯 | 主结局 3 安国侯 |
| 10006 | 武林霸主 | 主结局 6 武林霸主 |
| 10007 | 宝藏王 | 主结局 7 宝藏王【开启天赋：老子有钱】 |
| 10008 | 时空旅者 | 主结局 8 时空旅者 |
| 10009 | 逍遥掌门 | 主结局 9 逍遥掌门 |
| 10010 | 逍遥大侠 | 主结局 10 逍遥大侠 |
| 10011 | 白色异界 | 主结局 11 白色异界 |
| 10012 | 云舟侠侣 | 主结局 12 云舟侠侣 |
| 10013 | 火烧天都峰 | 结局 98 火烧天都峰 |
| 10014 | 浪子回头 | 结局 97 浪子回头 |
| 10015 | 正义的乞丐 | 结局 91 盟主线乞丐 |
| 10016 | 野心的乞丐 | 结局 92 龙王线乞丐 |
| 10017 | 有理想的乞丐 | 结局 93 天王线乞丐 |
| 10018 | 诚王喜欢的乞丐 | 结局 94 东厂线乞丐 |
| 10019 | 皇帝喜欢的乞丐 | 结局 95 大忠线乞丐 |
| 10020 | 有妹子的乞丐 | 结局 32 唐冠男乞丐 |
| 10021 | 讨厌蛇的乞丐 | 结局 99 夜叉线乞丐 |
| 10022 | 弱鸡侠 | 结局 33 弱鸡侠 |
| 10023 | 大漠孤魂 | 结局 86 大漠孤魂 |
| 10024 | 被背叛的乞丐 | 结局 87 大忠线宝藏岛对玄漓公战斗失败 |
| 10025 | 失败的乞丐 | 结局 88 大忠线宝藏岛后战斗失败 |
| 10026 | 可怜的乞丐 | 结局 89 东厂线宝藏岛对玄漓公战斗失败 |
| 10027 | 悲剧的乞丐 | 结局 90 东厂线宝藏岛后战斗失败 |
| 10028 | 西域使节，大忠 | 主结局 13 大忠西域使节 |
| 10029 | 入朝为相 | 主结局 14 入朝为相 |
| 10030 | 西域使节，东厂 | 主结局 15 东厂西域使节 |
| 10031 | 开国功臣 | 主结局 16 开国功臣 |
| 10032 | 紫兮衣兮 | 主结局 17 朝廷线沈澜结局 |
| 10033 | 北风其凉 | 主结局 18 霸主线沈澜结局 |

注：10004/10005 缺号；MainEndData 中结局 4/5 存在但无成就。乞丐类结局（≥20）不计入 GetFinishCount（§5.4）。

### 7.2 iType1「侠客风云」（101 条）

#### 7.2.1 子结局成就（checkType1，iCount=1，共 31 条）

条件 = 主结局播放时 `ChildEndDataManager.CheckEnd()` 判定该子结局成立（§4.1）。子结局条件串来自 `textfile-ChildEndData.txt`，元组 `(类型,参数,阈值)`，`*` 为 AND；类型语义（`il-ChildEndDataManager.txt` 行 82–311）：**5**=NPC 友好度 `GetNpcFriendly(参数)≥阈值`（行 197–218）；**6**=收集旗标 `CheckCollectionQuest(阈值串)` 或养成事件 `m_DevelopQuestList.Contains(阈值)`（行 219–248）；**7**=金钱 `m_iMoney≥阈值`（行 249–282）；**其余**=属性/技艺 `GetPropert(类型,参数)≥阈值`（行 177–196）。

**GetPropert 组/索引映射（已证实）**：`GetPropert(iType,iIndex)` 在 m_PropertyGroupsNodeList 中按组类型+索引取值并叠加装备加成、以 m_iMax 封顶（`reverse\repl\il_PlayerStatus_GetPropert.txt` 行 44–160）。组结构由 `BuildBasePropert` 按 `m_aiPropertyCount=[7,6,10,9,9]` 生成（`reverse\repl\il_PlayerStatus_BuildBasePropert.txt`；`reverse\repl\search_PlayerStatus_PropertyCount.txt` 行 93）：

| 组 | 索引→名称 | 证据 |
|---|---|---|
| 0（7 项） | 0 实战经验、1 武学常识、2 道德、3 名声、4 悟性、5 气血、6 内力 | GetPropert iType==0 装备加成分支 Real/Wushu/Ethics/Reputation/Savvy/Hp/Mp（行 53–82）；上限 0–3=500、4=100、5/6=9999（BuildBasePropert 行 26–47） |
| 1（6 基本功） | 0 眼功、1 耳功、2 软功、3 硬功、4 轻功、5 内功 | DevelopBtnData 20001–20006 顺序（iArg 0–5） |
| 2（10 套路） | 0 拳掌、1 指爪、2 腿法、3 剑法、4 刀法、5 棍法、6 短柄、7 暗器、8 琴功、9 双手 | DevelopBtnData 70001–70014 顺序；m_astrBookPropert 含 2,0–2,9 |
| 3（9 生产） | 0 挖矿、1 打猎、2 钓鱼、3 采药、4 炼丹、5 打铁、6 鉴定、7 捉毒、8 下厨 | AbilityBookData.sLink：挖矿/打猎/钓鱼/采药/炼丹/打铁/鉴定→3,0–3,6（行 12/14/31/42/80/91/190），全部菜肴→3,8（行 193–209）；7=捉毒为排除法（m_astrBookPropert 跳过 3,7） |
| 4（9 艺能） | 0 乐理、1 棋艺、2 毒术、3 医术、4 绘画、5 书法、6 酒艺、7 花卉、8 茶道 | AbilityBookData.sLink：琴谱→4,0（行 210–227）、棋谱→4,1（行 228–232）、毒术/医术/绘画/书法/酒艺/花卉→4,2–4,7（行 233–318）、全部茶叶→4,8（行 341–359） |

| ID | 成就名 | 子结局 | 条件要点（ChildEndData 行号） |
|---|---|---|---|
| 20001 | 一代宗师 | 53 | 开创新武学：实战经验≥400、武学常识≥400、悟性≥80（行3） |
| 20002 | 铸剑大师 | 54 | 挖矿≥100 且 打铁≥100（行4） |
| 20003 | 食神 | 55 | 下厨≥100（行5） |
| 20004 | 酒神 | 56 | 酒艺≥100（行6） |
| 20005 | 文化保存家 | 58 | 鉴定≥100、绘画≥100、书法≥100（行7） |
| 20006 | 炼金术师 | 30 | 毒术≥100、挖矿≥100、炼丹≥100（行8） |
| 20007 | 富甲天下 | 51 | 金钱≥500000：(7,0,500000)（行9）【开启天赋：老子有钱】 |
| 21001 | 开孤儿院 | 59 | 史燕结局：史燕友好 100 + 事件 9009543（行10） |
| 21002 | 民族融合 | 60 | 蓝婷结局：蓝婷友好 100 + 事件 10015003（行11） |
| 21003 | 动物保护 | 61 | 纪玟结局：纪玟友好 100 + 事件 9009765（行12） |
| 21004 | 神医侠侣 | 62 | 沈湘芸结局：沈湘芸友好 100 + 事件 8051204（行13） |
| 21005 | 门派经营 | 63 | 齐丽结局：齐丽友好 100 + 事件 8054072（行14） |
| 21006 | 圣堂守护 | 64 | 秦红殇结局：秦红殇友好 100 + 事件 9007005（行15） |
| 21007 | 东瀛浪迹 | 65 | 风吹雪结局：风吹雪友好 100 + 事件 9009677（行16） |
| 21008 | 赵雅儿 | 66 | 赵雅儿结局：赵雅儿友好 100 + 事件 9008518（行17） |
| 21009 | 植物学家 | 67 | 任清璇结局：任清璇友好 100 + 事件 9101053（行18） |
| 21010 | 王蓉 | 69 | 王蓉结局：王蓉友好 100 + 事件 3032009（行19） |
| 21011 | 夜叉 | 49 | 夜叉结局：收集 7800041 + 6014034（行20） |
| 21012 | 情圣 | 68 | 10 位女主友好全 100 + 各自事件全完成 + 6002123（行21）【开启天赋：前世情缘】 |
| 21013 | 琴瑟和鸣 | 31 | 仙音结局：收集 M99000166（行22） |
| 22001 | 剑侠情缘 | 48 | 傅剑寒、赵雅儿结局：收集 9008507（行23） |
| 22002 | 齐丽关伟 | 75 | 齐丽、关伟结局：收集 10001047（行24） |
| 22003 | 欢喜冤家 | 72 | 荆棘、小师妹结局：收集 3032008 + 6014034（行25） |
| 22004 | 东瀛浪客 | 73 | 荆棘结局：王蓉友好 100 + 3032009 + 6002123 + 6014034（行26） |
| 22005 | 济世救人 | 71 | 沈澜、沈湘芸结局：**医术 g4[3]≥100** + 沈湘芸/沈澜友好 100 + 2073007 + 6014034（行27） |
| 22006 | 共饮杜康 | 46 | 酒友结局：100091/100092/100094 友好 100 + 6014034 + 7900003（行28） |
| 22007 | 合家团圆 | 74 | 逍遥谷结局：王蓉/谷月轩/荆棘/无瑕子/老胡友好 100 + 6014034（行30） |
| 22008 | 乘鹰快婿 | 76 | 朝廷线薇霓结局：收集 M99000169（行31） |
| 22009 | 盟主黄沙紫衣 | 77 | 盟主线追沈澜：收集 7910058 + 6014030（行32） |
| 22010 | 大忠东厂黄沙紫衣 | 78 | 朝廷线攻略沈澜失败：收集 M99000168（行33） |
| 22011 | 再世孟尝 | 79 | 众多好友友好 100（100091/92/94/98/297/299/72/85/78/36/43/89/81/96/66）+ 7920123/7900129/10007001/4050001（行34） |

NPC ID 已用 `textfile-NpcData.txt` 核实：100059 史燕（行61）、100058 蓝婷（行60）、100056 纪玟（行58）、100035 沈湘芸（行37）、100060 齐丽（行62）、100057 秦红殇（行59）、100061 风吹雪（行63）、100055 赵雅儿（行57）、100054 任清璇（行56）、100021 王蓉（行23）、100033 沈澜（行35）、100015 谷月轩（行17）、100016 荆棘（行18）、100017 无瑕子（行19）、100019 老胡（行21）。属性类元组（0/3/4 型）已按上表映射译出；仅组 3 索引 7=捉毒为排除法推断（无直接书证）。ChildEndData 的 47 与 MainEndData 的 80 无成就条目（80 不在 ChildEndData）。

#### 7.2.2 养成事件收集（checkType10，iCount=0，共 70 条）

条件 = 对应养成事件（`DevelopQuestData.iID`，`iSaveQuestID=1`）在该存档首次触发（§4.1）。**DevelopQuestData 无名称列**（行 2：`iID/iType/iCondition/iArg1/iArg2/iDevelopType/iArg3/sImage/sBackground/sMusic/sEndAdd/iPhy/iSaveQuestID`），故事件保留 ID。`iEndMove` 列的 `DevelopQ_XXXX` 为成就回放影片名（消费方应在 UIAchievement.SetAchiNodeData，未转储，§8 低优先残留）。

**共享事件 ID 的组：一次触发整组同时解锁**（SetDevelopQuest 遍历所有 checkType10 条目做 Contains 匹配）：

| 成就 ID | 成就名 | 事件 ID | iEndMove |
|---|---|---|---|
| 23001–23008 | 儿时记趣︻一︼…︻八︼（月轩逗鱼/月轩的背影/荆棘中的荆棘/师傅请喝改口茶/好动的荆棘/活泼的荆棘/睡觉的荆棘/被围观睡觉的荆棘） | **1125001**（共享） | DevelopQ_1607/1608/1601/1602/1603/1604/1605/1606 |
| 23009/23010 | 师傅墨宝 / 鬼画符 | **1101001**（共享） | DevelopQ_0008/0007 |
| 23011 | 三人成侠 | 2011001 | DevelopQ_1612 |
| 23012 | 三侠戏水 | 1000093 | DevelopQ_1610 |
| 23013–23015 | 虞美人花 / 仙人掌花 / 含笑花 | **1103001**（共享） | DevelopQ_0010/0011/0012 |
| 23016–23019 | 抓破美人脸 / 眼儿媚 / 红妆素里 / 倚兰娇 | **7500030**（共享） | DevelopQ_3201/3204/3203/3202 |
| 23020 | 八仙过海 | 7500010 | DevelopQ_3205 |
| 23021 | 风尘三侠 | 7500020 | DevelopQ_3206 |
| 23022–23025 | 素心建兰 / 青兰花 / 蜜兰 / 墨兰 | **7500080**（共享） | DevelopQ_3210/3211/3212/3213 |
| 23026/23027 | 秋葵图页 / 花篮图页 | **7400003**（共享） | DevelopQ_3101/3102 |
| 23028/23029 | 芙蓉锦鸡图轴 / 枇杷鸟图页 | **7400012**（共享） | DevelopQ_3103/3104 |
| 23030/23031 | 赵佶瑞鹤图卷 / 桂菊山禽图轴 | **7400022**（共享） | DevelopQ_3105/3106 |
| 23032/23033 | 行墓仪仗图 / 庄园生活图卷 | **7400032**（共享） | DevelopQ_3107/3108 |
| 23034/23035 | 唐人奕棋图 / 女仙图轴 | **7400042**（共享） | DevelopQ_3109/3110 |
| 23036/23037 | 李仙像轴 / 仙人像轴 | **7400052**（共享） | DevelopQ_3111/3112 |
| 23038/23039 | 踏歌图卷 / 太行晴雪图轴 | **7400062**（共享） | DevelopQ_3113/3114 |
| 23040/23041 | 王蒙春山读书图轴 / 仙山楼阁图轴 | **7400072**（共享） | DevelopQ_3115/3116 |
| 23042/23043 | 仇英桃源仙境图轴 / 卫贤高士图轴 | **7400082**（共享） | DevelopQ_3117/3118 |
| 23044 | 兰亭序 | 7300020 | DevelopQ_3009 |
| 23045 | 玄秘塔碑 | 7300030 | DevelopQ_3010 |
| 23046 | 肚痛帖 | 7300031 | DevelopQ_3011 |
| 24001 | 沈湘云︻一︼ | 3020197 | DevelopQ_3501 |
| 24002 | 沈湘云︻二︼ | 8051204 | DevelopQ_3502 |
| 24003 | 任清璇︻一︼ | 9101003 | DevelopQ_5401 |
| 24004 | 任清璇︻二︼ | 9101004 | DevelopQ_5402 |
| 24005 | 任清璇︻三︼ | 9101048 | DevelopQ_5404 |
| 24006 | 任清璇︻四︼ | 9101053 | DevelopQ_5405 |
| 24007 | 赵雅儿︻一︼ | 9008518 | DevelopQ_5501 |
| 24008 | 纪玟︻一︼ | 9009740 | DevelopQ_5601 |
| 24009 | 纪玟︻二︼ | 9009758 | DevelopQ_5602 |
| 24010 | 秦红殇︻一︼ | 9007005 | DevelopQ_5701 |
| 24011 | 秦红殇︻二︼ | 9006008 | DevelopQ_5702 |
| 24012 | 蓝婷︻一︼ | 1100044 | DevelopQ_5801 |
| 24013 | 史燕︻一︼ | 9009543 | DevelopQ_5901 |
| 24014 | 齐丽︻一︼ | 8054072 | DevelopQ_6001 |
| 24015 | 风吹雪︻一︼ | 9009630 | DevelopQ_6101 |
| 24016 | 风吹雪︻二︼ | 9009675 | DevelopQ_6102 |
| 24017–24019 | 王蓉︻一︼…︻三︼ | **3032002**（共享） | DevelopQ_2101/2102/2103 |
| 24020 | 王蓉︻四︼ | 6002123 | DevelopQ_2104 |
| 24021 | 姬无双︻一︼ | 7800041 | DevelopQ_1101 |
| 24022 | 石头 | 3063002 | DevelopQ_1609 |
| 24023 | 沈澜︻一︼ | 7910056 | DevelopQ_6105 |
| 24024 | 薇霓︻一︼ | 7900069 | DevelopQ_6104 |

### 7.3 iType2「江湖历练」——特殊成就（32 条）

| ID | 成就名 | checkType | 条件翻译 | iCount |
|---|---|---|---|---|
| 30001 | 江湖小虾米 | 11 | 获得称号 10001「江湖小虾米」（TitleData 行3）。开局即授予（il-UIStart 2882–2884）→ **任意新开局即解锁** | 1 |
| 31017 | 夺宝奇侠 | 6 | **成功开箱**（iStatus=0）累计 20 个（按宝箱 ID 去重/存档）。iStatus=开箱结果：成功协程 OpenBoxAndGetReward 开头传 0（repl 迭代器行 12–17），GameEnd 失败分支传 1 不计；**无箱型过滤，任何箱型成功开启都计**。TreasureBox 表共 111 箱（iBoxType=0 有 69 个） | 20 |
| 31018 | 我爱箱子 | 6 | 同上 40 个 | 40 |
| 31019 | 箱神 | 6 | 同上 60 个 | 60 |
| 31020 | 小乞儿 | 4 | 达成乞丐结局列表 {33,86,87,88,89,90,91,92,93,94,95,32,99} 中任意 1 个 | 1 |
| 31021 | 乞丐师兄 | 4 | 同上列表累计 3 个（不同结局 ID；跨存档或同存档读档换结局均可） | 3 |
| 31022 | 乞丐中的霸主 | 4 | 同上列表累计 5 个。天赋 216 天生废柴的门槛是其**进度≥1**（1 个乞丐结局即可，§6 勘误）；【开局道具：金饭碗】需**完成本成就（5 种）**后于下局开场说书人电影发放（CheckAchievement 查完成态 → 奖励 500063 → 990134×1，§6） | 5 |
| 31023 | 抓耙子 | 2 | 收集旗标 M00051025：M0005 电影组 10500006「銷魂騰蛇蕭鎧消失」的 SetCollection 节点（movies\M0005.txt 行538–548）；结合成就说明，即「告发受伤白衣男子」剧情 | 1 |
| 31024 | 走路不看路 | 3 | 触发 M0023 四个陷阱电影：22300096 陷阱4 / 22300097 陷阱5 / 22300098 陷阱6 / 22300099 陷阱1（movies\M0023.txt 行987–1048）。单存档可集齐 | 4 |
| 31025 | 溜冰达人 | 3 | 触发 M0022 四个滑冰摔倒电影：22260004 右側滑倒上 / 22260005 右側滑倒下 / 22260006 左側滑倒上 / 22260007 左側滑倒下（movies\M0022.txt 行177–243）。单存档可集齐 | 4 |
| 31026 | 铁头功 | 2 | 收集 20000005：M0022「臥冰求怪鯰魚（盟主線）」事件分支之一（movies\M0022.txt 行85） | 1 |
| 31027 | 太阳之手 | 2 | 收集 20000006：同上事件分支（行86） | 1 |
| 31028 | 拉拉队长 | 2 | 收集 20000007：同上事件分支（行87） | 1 |
| 31029 | 新好男人 | 5 | 使用养成按钮累计 500 次：10001 打掃 / 10002 挑水 / 10003 砍柴 / 10004 洗衣 / 10005 泡茶 / 10006 磨墨（打杂六种）+ **40008 下廚**（DevelopBtnData 行3–8、31）。无去重，纯累计 | 500 |
| 31030 | 虔诚信徒 | 3 | 电影 90001006「worship」（M0001 烧香拜佛，movies\M0001.txt 行4489–4490）触发 3 次。**每存档只计 1 次 → 需 3 个不同存档** | 3 |
| 31031 | 你是一个好人 | 12 | 以「会播子结局」的主结局（iChildEndPlay=1：1/3/4/5/7/9/10/13/14/15/16）通关，且本局排除列表 17 项均未达成：{12,17,18,31,32,49,59,60,61,62,63,64,65,66,67,69,76}（主结局 ID 或子结局 ID 命中即跳过）。**注意：不含情圣68与配对结局46–48/71–79**——达成这些不阻止本成就 | 1 |
| 31032 | 罪有应得 | 2 | 收集 20000008（恶人恶报事件） | 1 |
| 31033 | 火烧屁股 | 2 | 收集 20000009（黄骆跑走事件） | 1 |
| 31034 | 咚！ | 2 | 收集 20000010 | 1 |
| 31035 | 你，已经饱了 | 2 | 收集 20000001（被喂食事件） | 1 |
| 31036 | 二师兄的爱心 | 2 | 收集 20000002 | 1 |
| 31037 | 最佳拍檔 | 2 | 收集 20000004（店小二事件） | 1 |
| 31038 | 山无陵天地合 | 3 | 电影 21600009「佛劍魔刀_幫_勝利」（M0016，movies\M0016.txt 行749–750） | 1 |
| 31039 | 双拳难敌四手 | 2 | 收集 20000014 | 1 |
| 31040 | 佛魔入海 | 3 | 电影 21600007「佛劍魔刀_不幫_勝利」（行432–433） | 1 |
| 31041 | 一念佛魔 | 3 | 电影 21600008「佛劍魔刀_不幫_失敗」（行608–609） | 1 |
| 31042 | 修罗场 | 2 | 收集 20000016 | 1 |
| 31043 | 抉择 | 2 | 收集 20000017：M0026「標記，轉生」SetCollection（movies\M0026.txt 行1893） | 1 |
| 31044 | 终结 | 2 | 收集 20000018：M0026「標記，轉生後再次時空旅者」（行1905） | 1 |
| 31045 | 打鬼特攻队 | 2 | 收集 20000039（M0000 大地图事件，movies\M0000.txt 行826） | 1 |
| 31046 | 一笑倾城 | 2 | 收集 20000038（已转储场景电影中未找到设置节点；可能在资源包电影，或经任务→收集转换进入，机制已证实见 §4.1） | 1 |
| 31047 | 左拥右抱 | 2 | 收集 20000037：M0005 中以 SetQuest 出现（movies\M0005.txt 行1974），经事件立方体任务→收集转换进入收集列表（EventCubeTriggleNode：nodeType0+任务存在+非反相 → RemoveQuest+AddCollectionQuest，§4.1）。**开启天赋：双手情人**（§6） | 1 |

checkType2 的数字 ID 是「收集旗标」字符串，触发途径：电影 SetCollection 节点 / UITalk 对话 / 任务完成转收集（§4.1）。这些 ID 与 M0000 大地图电影组共用号段，但设置节点散布各场景（如 20000005–07 在 M0022、20000017/18 在 M0026）。未逐一核对设置节点的 ID，以成就说明为准。

---

## 8. 待补充 dump 清单（不臆测）

1. ~~UIAchievement 页签绑定/计数展示~~ **已解决**：`CalculateAchi` 已转储（`reverse\repl\il_UIAchievement_CalculateAchi.txt`）——**m_LabelTitle = GetString(911143)「武林通鉴」**（行 5–8，字符串绑定证实）；按 `m_iType` 取 `GetAchiKindNode`（行 9–14）；**LabelMaxCount=该类总数**（行 15–24）、**LabelFinishCount=m_iFinishCount 已完成数**（行 25–31）；分页 m_iMaxPage=总数/每页数（行 32–60）；末尾 ReSetVisible + SetAchiNodeData（行 61–74）。**页签/回放已闭环**（`UIAchievement` 全量 IL）：`m_iType` 0/1/2 → 911143/911144/**911145**（江湖历练）；`SetAchiNodeData` 在 `m_strEndMove != "0"` 时显示"回放"按钮；`BtnMoveOnClick`：checkType 0/1 → `UIEnd.PlayEnd(Parse(EndMove), 1)`（测试模式，不写成就），checkType 10 → 载 `2dtexture/gameui/develop/developtalkevent/<EndMove>` 图，其它 → 载 `2dtexture/gameui/achievement/<EndMove>` 图标。
2. ~~SetMovie 调用方~~ **已解决**：`MovieEventMap.PlayMovieGroup`（`reverse\repl\il_MovieEventMap_PlayMovieGroup.txt` 行 71–74）——播完组内 bMovieStart 节点后 **`SetMovie(group.ID)`**，即每次播放电影组都按组 ID 上报（去重在 AchievementManager 侧 QueryMovie，每存档每组只计 1 次）。`MovieEventTrigger.PlayMovie` 无 Achievement 调用（已 grep 排除）；SetMovieStatus/PlayMovie 亦无（前轮已排除）。
3. ~~宝箱成功路径/iStatus 语义~~ **已解决**：`TreasureBox+<OpenBoxAndGetReward>c__Iterator45.MoveNext`（`reverse\repl\ilfile_TreasureBox_OpenBoxAndGetReward_c__Iterator45_MoveNext.txt`）**第一状态开头即 `SetTresureOpen(0, m_strBoxID)`**（行 12–17，`ldc.i4.0`）→ m_bOpen=true、m_TreasureBoxIDList.Add、TreasureBox.CheckAchievement()、播 Open 动画；第二状态 `DoRewardID(m_TreasureBoxNode.m_iRewardID)` 发箱内奖励（行 71–76）。**无 iBoxType 过滤 → 任何箱型成功开启都计数**；失败分支 GameEnd 传 1 不计（前轮已证）。原「iStatus↔iBoxType」「仅 0 型」推断均作废。**`TreasureBox.CheckAchievement` 已转储＝空方法**（仅 `ret`，协程里的调用无副作用）；0 型箱（无解谜）的交互入口仍未定位（GameStart/OnTriggerEnter 不存在，m_iGameResult 由 UITreasureBox.SetEnd 置位已证）。
4. ~~任务→收集转换~~ **已解决**：`EventCubeTriggleNode.QuestToCollection`（`reverse\repl\il_EventCubeTriggleNode_QuestToCollection.txt`）：**m_nodeType==0**（行 3–6）且 **CheckQuest(strValue)==true**（任务在 m_QuestList 中）且 **m_bInverse==false**（行 7–24 双重守卫）→ **RemoveQuest(strValue) + AddCollectionQuest(strValue)**（行 25–37）→ 触发 SetCollectionQuest。即事件立方体（mustHaveList/oneHaveList）条件满足时把已完成任务转为收集旗标。注：转换条件是 CheckQuest 为**真**（非假）。
5. ~~金饭碗发放逻辑~~ **已解决**（§6）：990134 金饭碗 ← 奖励 500063（RewardData 行 339，类型 7 AddItem）← 电影节点 SetRewardIndex（`reverse\repl\il_MovieEventMap_SetRewardIndex.txt` → DoRewardID）← M0005/M0026 组 10500001 node224 CheckAchievement(31022) 完成态分支。
6. ~~GetPropert 属性映射~~ **已解决**（§7.2.1 附录）：组 0–4 索引全部译出，证据为 repl 的 GetPropert/BuildBasePropert/PropertyCount 转储 + AbilityBookData.sLink + DevelopBtnData。仅组 3 索引 7=捉毒为排除法推断。
7. ~~`UIEnd.PlayEnd(iType=1)` 的调用方~~ **已解决**：`UIAchievement.BtnMoveOnClick` —— checkType 0/1 的成就回放走 `PlayEnd(Parse(m_strEndMove), 1)`（测试模式，不写成就/周目），见 §8.1。
8. **`UnAchievementData` 原版内容为 null**（`textfile-UnAchievementData.txt`）：用途不明；Mod 库版本有内容但已禁用，不作依据。
9. `PlayerStatus.EventCheckAchievement(Int32)` 为空实现（PS 行 4089–4091，仅 ret），无需补充，仅备案。

---

## 9. 玩家视角速查：江湖历练（iType2）怎么拿

- **开局即得**：30001 江湖小虾米。
- **开箱**：31017/31018/31019 = 成功开箱累计 20/40/60 个（任何箱型，成功才计；解谜失败不计；同存档按宝箱 ID 去重，跨存档可再计）。
- **乞丐结局**：31020/31021/31022 = 累计 1/3/5 种乞丐结局（13 种可选）。天赋「天生废柴」只需 31022 进度≥1（任意 1 个乞丐结局）；**完成 31022（5 种）**后，下局开场说书人电影发金饭碗 990134×1（§6）。
- **剧情收集**：31023 告发白衣剑客；31026–28 卧冰求怪鲶鱼三分支（M0022 盟主线）；31032–37/31039/31042–47 各特殊事件（含 31047 左拥右抱 → 天赋双手情人）。
- **场景电影**：31024 踩 4 个陷阱（M0023）；31025 滑冰摔 4 种（M0022）；31038/31040/31041 佛剑魔刀三结局电影（M0016）；31030 拜佛 3 次（**必须 3 个不同存档**）。
- **刷子**：31029 打杂六项+下厨累计 500 次（不去重）。
- **好人卡**：31031 以带子结局的主结局通关且没泡到任何妹子。
- 所有进度跨存档累计（Round.dat）；「同一事件能否再计」取决于存档 GUID 级去重名单（§5.3）。

（完）
