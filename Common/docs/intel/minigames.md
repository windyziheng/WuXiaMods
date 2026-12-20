# 小游戏逆向资料与实现

全部结论来自游戏内 IL 反汇编（`il` / `ilfile` 命令）与运行时字段观测。
所有小游戏界面都继承 `Heluo.Wulin.UILayer`，实例由 `UIManager`（`Dictionary<Type, UILayer>`）持有。

`Game.LoadScene("<名字>")` 对 `Mining / Herbs / Hunt / Fish / TreasureBox / Alchemy / Blacksmith /
Cooking / Flower / Liquor / PuzzleGame` 这些名字会走 `PrefabSmallGame` 直接实例化预制体，
因此在标题界面就能打开它们做测试，不必先玩到那个进度。

自动接管的判定统一是：`UIManager` 里出现对应层实例（或场景里能找到该组件）→ 驱动上线；
层根 `m_Group` 不可见 → 驱动休眠。每次打开只结算一次。

> **玩家决策边界**：打猎点弓、打铁/炼丹点配方、厨艺点开始、花卉选花卡，这些环节一律等玩家先操作，
> 驱动只做其后的执行。测试时可用 REPL `mock hunt|flower|alchemy [序号]|cooking|herbs|mining` 模拟前置选择。

---

## 1. 挖矿 `Heluo.Wulin.UI.UIMining`

玩法：地鼠洞显示矿石图标，按提示点中正确的那一个；点错倒扣 2 秒。

| 字段 | 含义 |
|---|---|
| `m_bStart` / `m_bWaitNext` / `m_bCheck` | 计时中 / 本轮已出题 / 判定中 |
| `m_iAnswer` | 正确按钮的 BtnID |
| `m_iAllGet` | 总命中数 |

- `PlayGophersIcon()`：设 `m_bWaitNext=1`，随机答案，然后对每个洞 `UITweener.ResetToBeginning()` + `Play()`。
- **上升进度在 `UITweener.mFactor`（属性 `tweenFactor`）上，顶点是 `0.5`**——0→1 是"冒出来再落回洞"的完整来回。
- 时间到置 `m_bStart=0`，`SetNext()` 随即 `SetEnd()` 发奖。

实现：`(m_bWaitNext || !m_bStart) && !m_bCheck` 时，**等 `mFactor >= 0.48`** 再点 `m_iAnswer` 对应的洞，
1.2 秒兜底防卡。实测每次落锤 `factor=0.48 / t≈0.61s`，0 失误；计时自然结束后由游戏发奖、闸门关面板。

---

## 2. 采药 `Heluo.Wulin.UI.UIHerbs`

先挖一株作为"题目"，再挖同类药材得分。

| 字段 | 含义 |
|---|---|
| `m_iOneSelect` | 目标药材按钮 ID（`-1` 未建立） |
| `m_bCheckItem` | 判定开关：第一次挖药为 0，第二次起为 1 |
| `m_iRightCount` | 成功配对数 |

- `PlayResult()`：`m_iOneSelect == -1` 时建立目标，否则 `m_bCheckItem = 1`。
- `CheckItem()`：两者 `m_iItemID` 相同则 `m_iRightCount++`，随后 `PlayAlphaOut()` 重置一轮。

实现：建目标时选"剩余最多"的药材；配对时点同类；间隔 0.55 **游戏秒**等动画（`Time.time` 计拍，与采药加速同源提速，1.0x 时等同现实 0.55 秒）。
**所有洞都挖完（`m_BtnHerbsList` 无可用按钮）→ 0.6 游戏秒后调游戏自己的 `EndGame()` 结算**；没挖完不提前结束。

---

## 3. 开宝箱 `Heluo.Wulin.UI.UITreasureBox`

有限步数内把前 9 格变成同色。

- `GameStart()`：按 `m_iColorAmount` 生成 45 格并洗牌，`m_iMaxMove` 取自宝箱数据。
- `CheckEnd()`：前 9 格全等 → `SetEnd(true)` 发奖；步数用尽 → `SetEnd(false)`。

实现：棋盘为空时先从 `TreasureBoxManager` 的节点里借一个合法的（难度 2..5、步数 > 0），
`GameStart()` 后把前 9 格归一，再调 `CheckEnd()` 判胜发奖。

---

## 4. 打猎 `Heluo.Wulin.UI.UIHunt`

| 环节 | 游戏规则 |
|---|---|
| 装备 | 背包中 `m_iItemType == 5` 且非 100051 的物品是弓；`BtnBowOnClick` 设 `m_BowDataNode` |
| 伤害 | `HuntArrow.m_iAtk = 弓.m_iAtk + (int)(猎技 × 0.1)`（`ReloadArrow()`） |
| 血量 | `HuntAnimal.m_iHp = AnimalDataNode.m_iAnimalHp`（`ProduceAnimal()`） |
| 箭矢 | `m_iArrowAmount = CheckItemAmount(100051)`；每射一箭 `Fire()` 里 `m_iUseArrowAmount++`，剩余为 0 直接 `EndGame()` |
| 命中 | `OnTriggerStay2D` 扣血，≤0 后 `SetRewardItem()` 抽奖，`PlayHitEnd()` 调 `UIHunt.SetReward(item, animal, point)` |
| 结算 | `EndGame()` 遍历 `m_HuntRewardNodeList` → `PlayerStatus.AddItem` |

实现：**等玩家点弓开局**（`m_bStart` 置位）后才接手，不替玩家选弓。
`damage = 已装备弓.m_iAtk + 猎技×0.1`；一只猎物需 `ceil(HP/伤害)` 箭；每箭调游戏 `Fire()` 扣真实箭矢；
按弓的 `m_fReload` 装填节奏出箭；**优先射最少箭能放倒的目标、等目标出生满 0.35 秒（升到一半）再射**；
分数封顶 `hunt_point_cap`（默认 4000），箭耗尽或到顶由游戏自身计时结束。
（测试用 `mock hunt` 会加弓+箭并开 `DebugAutoStart` 让驱动自行装备开局。）

---

## 5. 钓鱼 `Heluo.Wulin.UI.UIFish`

抽鱼规则（`GetGameLv` / `GetFish` / `CheckFish`）：

1. `m_iLv = PlayerStatus.GetPropert(3, 2) / 10`（0..11 档）。
2. 概率表取 `m_ValleyDataNode.m_Probability{m_iLv+1}`，`roll = Random.Range(0,51)`，取首个 `roll < list[i]` 的档位。
3. `fishId = m_aiFishID[band]`；**该格为 0 时用 `PlayerStatus.m_iSpecialGame`（事件鱼）**。
4. 鱼饵校验：`m_iBaitType` 1/2/3 分别需要 100105 / 100106 / 100265，不匹配就重抽。

成本（`GetFish()` 钓到后）：`PlayerStatus.LessBackpackItem(ItemDataNode(m_iBaitID), 1)`，剩余为 0 时 `m_iBaitID = -1`。

### 钓点是怎么定的

钓点不是菜单选项，而是**水面区域**决定的：

```
玩家点水面 → UIFish.ValleyOnClick(go)
   └─ go.GetComponent<RiverData>().m_iRiverType
        └─ UIFish.SetValleyData(该值) → Game.ValleyData.GetValleyDataNode(该值) → m_ValleyDataNode
```

`RiverData` 挂在水面对象（`RiverTop/RiverBase/RiverBottom/RiverBubble`）上，字段
`m_iRiverType / m_fMoveSpeed / m_iDirection / m_iDepth`。`ValleyDataManager` 全量数据含 0..6 号节点（见 `AnswerHighlight\analysis\data-ValleyDataManager.txt`，本地-only）；钓点回退只依赖界面真实 `RiverData.m_iRiverType`。

实现：完全复刻抽鱼规则（事件鱼只在游戏设了 `m_iSpecialGame` 时出现）；**每条鱼耗 1 鱼饵**，
用完自动换玩家拥有的另一种鱼饵（`m_iItemType == 7` 且非鱼竿 100102\~100104），耗尽则停止并 `EndGame()`。
从养成菜单进入时游戏不设 `m_ValleyDataNode`，驱动读界面真实 `RiverData.m_iRiverType` 回退（等价于玩家点那片水）。

---

## 6. 打铁 / 炼丹 `Heluo.Wulin.UI.UIAlchemy`

两者同一个类，`PrefabSmallGame` 按名字实例化 "Blacksmith" 或 "Alchemy" 预制体，只有音乐不同。
`iType` 0 = 炼丹（书 `GetBookIDList(1,5)`，技能 `GetPropert(3,4)`）；2 = 打铁（`GetBookIDList(1,6)`，`GetPropert(3,5)`）。

### 边界：玩家的选择不能被代劳

`BtnCastingOnClick(go)` 内部完成：校验 `m_iRequestSkill` → 逐个 `MaterialNode` 校验并
`PlayerStatus.LessBackpackItem` **扣材料** → `m_AlchemyScene = GetAlchemyScene(bookID, skill)` →
显示丹炉、隐藏选单 → `AlchemyGameControl.SetData(m_AlchemyScene)` 进入合成棋盘。
因此驱动**绝不点配方**，只在玩家点完之后接手。

### 棋盘是 2048 式合成盘（含特殊块）

`AlchemyGameControl`：`iCol×iRow`（实测 5×5）的 `DataArray`，矿石等级 1\~N，目标形如"重剑 0/8"，
`totalMoves/maxMoveCount` 是步数。还有蛋/鸡/狐狸/笼子/炸弹等特殊块（`SpawnEgg/CheckChick/CheckCage/...`）。

- `MoveUp/Down/Left/Right` 只算分，**真正的输入入口是 `OnSwipe(string)`**（`Update→OnKey` 与拖拽都转发到它，
  只有它才 `UpdateMoves/UpdateScore/bGenerate=true`）。
- `OnSwipe` 守卫：`bBooster / bGameOver / bGenerate / !CheckAllTileMoveFinish()` 任一成立即返回
  （`CheckAllTileMoveFinish` 只要有一块 `TileData.bMoveing==true` 就返回 false）。

### 驱动策略：棋盘感知 + 方向轮换，首次合成即停

1. 等玩家选完配方（`m_AlchemyNode` 与 `m_AlchemyScene` 非空、丹炉 `activeInHierarchy`）。
2. **棋盘感知选向**：按行/列统计"同级矿石对"（2048 压缩后任意同线同级都能合，不只当前相邻），
   优先朝可合并轴滑；只走 `bCanMoveX` 合法方向；**方向轮换、绝不连续重复同一方向**，避免非合并棋盘卡死。
   无可合并对时也轮换合法方向（每次合法滑动会生成新矿，逐步凑出可合并对）。
3. 每 0.3 秒一次 `OnSwipe`；**分数 / 最高矿石等级 / 连击 任一上升即判定合成成功，立即停手**
   调游戏 `SetEnd(true)` 发奖（日志 `alchemy: merge succeeded ... - settle & stop`）。
4. 兜底：`GroupBudget`（默认 15 组）仍无合成 → 同样按成功结算（日志 `no merge possible, fallback settle`）。
5. 卡死的 `bMoveing` 会被 `Unstick` 清零；结算后按统一规则关面板。

实测（`mock alchemy 0..7`）：**8/8 配方全部合成，0 兜底，多数仅 2 步**（`max 2→3, score 80`）。
初始矿石不足时靠合法滑动生成新矿 + 方向轮换凑对，而非直接放弃。

---

## 7. 厨艺 `Heluo.Wulin.UI.UICooking`

| 字段/方法 | 含义 |
|---|---|
| `BtnStartOnClick(go)` | `SetQuestData()` 出题（随机抽书并 `RemoveAt`、加载贴图），`m_bStart=1` |
| `CookingNode` | `m_iNowSalt/m_iMaxSalt`、`m_iNowMSG/m_iMaxMSG`、`m_iNowChili/m_iMaxChili`、`m_bComplete`、`m_iItemID` |
| `CookingCompleteCheck(i)` | 三项都等于上限 → `m_bComplete=1`、`m_iGet++`；全部完成时 `m_bStart=0` 并 `SetEnd()` |

实现：**等玩家点开始**，然后把每道菜 `m_iNowX` 补到 `m_iMaxX`，逐个调 `CookingCompleteCheck(i)`，
全部完成由游戏自己 `SetEnd()` 发奖。
（`mock cooking` 直接构造 4 个 `CookingNode`（salt3/msg2/chili1）模拟"已开局"，绕开标题界面缺贴图包的问题。）

---

## 8. 花卉 `Heluo.Wulin.UI.UIFlower`

| 字段/方法 | 含义 |
|---|---|
| `BtnFlowerOnClick(go)` | 选花卡；受 `Input.GetMouseButtonUp(0)` 门控（由玩家点） |
| `SetFlowerImage(id)` | 设 `m_FlowerDataNode` 与 `m_iCheckID` |
| `BtnEventOnClick(go)` | 按 `BtnData.m_iBtnID` 取花的标记：0 水 / 1 虫 / 2 肥 / 3 歌；`m_iAns==1` 才 `m_iProficiency+=2`、`m_iSkillful+=50` |
| `EndGame()` | 按 `m_iCheckID` 找 BookNode 加熟练度，再按 `m_FlowerDataNode.m_strGiftItmeID` 发花礼 |

实现：**等玩家选完花卡**，检测 `m_iWatering` 剩余次数，逐次挑"值为 1 的正确养护事件"作答
（每次前清 `m_bBtnDown`，间隔 0.8 秒），次数耗尽调 `EndGame()` 发花礼。
（`mock flower` 用 `GetFlowerList()[0]` 的 id 调 `SetFlowerImage` 模拟选卡。）

---

## 9. 针灸 `Heluo.Wulin.UI.UIDevelop`（养成模式子游戏 · 纯视觉提示）

针灸**不是独立界面**，而是养成界面 `UIDevelop` 的子游戏（与"绘画"并列）：

| 字段/方法 | 含义 |
|---|---|
| `m_GameAcupuncture` | 针灸面板（Control）。`SetText()` 在当前 `TalkNode.m_strImage=="Game2"` 时激活它并置 `m_bInGame=1`（`Game1`=绘画） |
| `m_ButtonAcupunctureList` | `List<Control>`，20 个穴位按钮。每个按钮 GameObject 挂 `BtnData.m_iBtnID` ＋ 指示点 widget（`UISprite` 红点），**无子节点** |
| `m_TalkTypeNode.m_TalkNodeList[m_iTalkIndex]` | 当前对话节点 `TalkNode` |
| `ButtonAcupunctureOnClick(go)` | 正确判定：`go.GetComponent<BtnData>().m_iBtnID == TalkNode.m_iNpcNameID`。点对走成功剧情（`TalkButtonNodeList[0]`），点错走失败对话（`[1]`）；点任意按钮都收起面板并推进对话 |

**正确穴位 = `m_iBtnID == 当前 TalkNode.m_iNpcNameID` 的那个按钮**（穴位答案存在 `m_iNpcNameID` 字段里）。

### 实现：只改颜色，绝不代操作（`AcupunctureHint.cs`）

参考 `AnswerHighlight.Highlight` 的"每帧重assert"模式：

1. 触发：`UIDevelop` 层存在 ＋ `m_GameAcupuncture` 激活 ＋ `m_bInGame`（针灸盘正在显示）。
2. 算 `correctId = TalkNode.m_iNpcNameID`，遍历 `m_ButtonAcupunctureList` 找 `m_iBtnID==correctId` 的按钮。
3. 把该按钮指示点 `UISprite.mColor` 改绿（`Ngui.SetColor`，默认 `00FF00`，`acupuncture_color` 可调）；其余按钮不动。
4. 缓存被改色 widget 的原色；答案变化或面板收起时恢复原色（`RevertAll`），保证只有正确穴是绿点。
5. 每帧重assert（防 hover 重置），仅颜色不同时才写。**不点击、不改计时、不替玩家选穴**——玩家照样自己点。

实测（真实养成存档）：`correctId=9 matched=1 marker=UISprite orig=RGBA(1,0,0,1)`（白底红 tint 的 sprite，改绿干净），截图见人体图上**一颗绿点、其余红点不变** ✓。
配置：`acupuncture=1`、`acupuncture_color=00FF00`；REPL `auto acupuncture on|off|status`。

---

## 10. 拼图 `Heluo.Wulin.UI.UIPuzzleGame`（养成模式 · 忘忧谷-丹青入口）

真正的"绘画拼图"是独立层 `UIPuzzleGame`（**不是** `UIDevelop` 的辨真伪子游戏），从养成模式
忘忧谷-丹青入口进入。

| 字段/方法 | 含义 |
|---|---|
| `m_QuestionLeftList` / `m_QuestionRightList` | 两个 3×4 盘（`QuestionGridNode.m_QuestionGrid`），共 24 块 |
| 块 sprite | 索引 0–11 在 `m_AtlasLeft` 的 UIAtlas、12–23 在 `m_AtlasRight`；`spriteName`=索引字符串 |
| `PuzzleAnswer.m_iAnswerID` / `m_bRight` | 每格的**正确块索引** / 当前显示是否等于正确块 |
| `GetGridIndex()` | 把 24 块随机打乱到两盘，置 `m_bRight=(显示==m_iAnswerID)` |
| `QuestionLeftOnPress(go,state)` | 玩家输入：按非空格=与光标(`m_UISprite`)交换块；按空格=放入光标块并 `ClickEnd()` |
| `ClickEnd()` | **全部**左+右格 `m_bRight` 才赢；赢→`m_bGameStart=false`；`m_iIndex<9`或`==12`→`m_LabelEnd`+`m_iGameResult=1`；`m_iIndex 9..11`→`m_iIndex++`+`AddIndex/SetAtlas/ResetGrid`（下一幅） |
| `Update()` | 计时 `m_fOverTime=100+GetPropert(4,4)/5`；到点→输(`m_iGameResult=0`)。**不改计时** |
| `m_BtnStart`(确定) / `LabelEndOnClick` | 开局按钮 / 结算关闭（`Game.PrefabSmallGameEnd`） |

### 实现：完美摆块通关（`AutoPuzzle.cs`）

1. 触发：`UIPuzzleGame` 层存在 + `m_Group` 激活。
2. **自动开局**：`m_bGameStart=false` 且"确定"按钮可见 → 调 `BtnStartOnClick(null)`（养成模式自动开局，同挖矿/采药）。
3. 开局后（`m_bGameStart=true`）**每轮一次**：遍历两盘每格，读 `m_iAnswerID`，把该格 UISprite 设成正确块
   （atlas 按 `answer<12`、`spriteName=answer`）、`m_bRight=true`；清空光标；调游戏自己的 `ClickEnd()` → 完美通关。
4. **多轮**：`m_iIndex` 变化或 `m_bGameStart` 上升沿 → 重新武装，逐轮解（9→12）。
5. 结算 `m_LabelEnd` 出现后按统一 autoclose 延时关一次（`CloseGate`）。
6. 不改计时、不跳过游戏自身结算；摆块后由 `ClickEnd` 走游戏自己的赢/推进逻辑。

实测（真实存档，`m_iIndex=1` 单轮）：自动点确定 → `placed all correct tiles, ClickEnd (round 1)` →
`m_iGameResult=1`（赢）→ 结算标签 `dismissed once` ✓。

### 最后一次丹青事件：8 幅图 / 4 轮的兼容性（代码确认）

每轮 = 左+右两幅（各 12 块），故 8 幅 = 4 轮 = `m_iIndex` **9→10→11→12**（`ClickEnd` 在 9/10/11 推进、12 收尾）。
当前实现兼容，依据：
- `PuzzleAnswer.Start/Update` 为空 → `m_iAnswerID` 是 prefab 序列化的**每格常量**，跨轮不变；驱动每轮重读。
- `ClickEnd` 推进时调 `SetAtlas/CuttingImage` 重建 `m_AtlasLeft/Right`；驱动每轮**重新读** atlas，故 10/11/12 轮用各自的图。
- 推进分支**隐藏 `m_LabelEnd`**、且**不**重显"确定"（`SetStartBtn` 不在推进路径）→ 不会提前自动关、不会重复自动开局。
- 重武装双保险：`m_iIndex` 变化 **或** `m_bGameStart` 上升沿 → 每轮各解一次；第 12 轮赢→`m_iGameResult=1`→关一次；`clears` 累计 4。
- 每轮 `PlayAnimation` 重置 `m_fOverTime/m_fTime`；驱动快速摆块，不碰计时。

> **用户实测（2026-12-07）：最后一次丹青 8 幅/4 轮兼容，自动化通关正常** ✓（此前单轮亦实测）。
配置：`puzzle=1`；REPL `auto puzzle on|off|status`。

---

## 11. 挖矿、打猎与采药整体加速（`SpeedControl.cs` / `AutoHerbs.cs`）

不修改游戏原版倒计时公式、刷怪规则或结算逻辑，仅在局内按 `初始剩余时长 / 目标时长` 推进 Unity `Time.timeScale`，将整局真实耗时等比压缩至 `20秒` / `10秒` / `5秒`（默认各项 `*_speed_enabled=0`、时长均为 `原版`），单位游戏时间收益保持一致；采药另外支持 `一键全挖` 档位（`InstantMode = -1`）：

- **生效前提**：总开关 `enabled=1` + 对应 `*_speed_enabled=1` + 对应玩法自动化开启（`mining=1` / `hunt=1` / `herbs=1`）+ 对应时长非 `原版`。
- **挖矿同步**：`UIMining` 总时长 `60 + 挖矿技能×0.1`（60\~72 秒），每个地鼠洞挂有 `TweenPosition`（`dur=1.30s` 上升/缩回）与 `TweenScale`（`dur=0.50s` 打击缩放，`onFinished` 调 `SetNext`），锤子挂有 `TweenRotation`（`dur=0.20s`，`onFinished` 调 `OnHitAniFinish` 重启地鼠上升 tween）；三者默认均 `ignoreTimeScale=true`。
  - 开局将 `UIMining`（排除结算面板 `m_EndBackground`）下 40 个 `UITweener` 暂置 `ignoreTimeScale=false` 与 `Time.timeScale` 同步加速；并在局末与离开时精确恢复。
  - **高倍速低帧防过冲**：`PlayGophersIcon` 会同步 `ResetToBeginning()+Play()` 触发第 1 次 `UITweener.Update()`，同帧 `Update()` 触发第 2 次；若在高缩放（如 `WindowScale 1718x1360` 降帧至 25–48 FPS）下再等 `mFactor >= 0.48`，单帧大 `deltaTime` 会令地鼠直接过冲 `1.0` 缩回、把 `m_bHit=true` 带入 `SetNext()` 清零连击 `m_iGet`（导致高阶矿与宝箱无法产出）。现改为：加速态（`SpeedControl.IsActive`）下只要出题即刻命中，配合 `SpeedGuard.LateUpdate()` 同帧补采，并按真实帧耗时快升慢降包络计算 `maxSafeScale = (0.35 * moleDur) / frameDt` 且局内暂钳 `Time.maximumDeltaTime`（离开即还）。
  - **低帧重入防死锁**：`GophersIconOnPress` 在遍历 12 洞的循环内同步 `Play()` 锤子与命中缩放；当单帧 `Time.deltaTime >= 0.20s` / `0.50s` 时，命中动画在循环中途同步完成并执行 `OnHitAniFinish()`（把 12 洞 `enabled` 全置 `true`），随即被后续迭代 `enabled=false` 覆写关闭，导致 `SetNext()` 永不触发、`m_bCheck=true` 彻底卡死。`AutoMining` 在 `GophersIconOnPress` 后及每帧加入死锁检测与 `OnHitAniFinish` 修复看门狗，并对 0 击到期局增加 `m_fOverTime <= 0.001f` 防重开守卫；另提供 `auto mining diag` 诊断命令。
  - 倒计时归零后的收尾段维持加速最多 2 现实秒直至 `SetEnd()`。
- **打猎同步**：`UIHunt` 固定 90 秒，选弓前保持 `1.0x`，玩家选弓开局（`m_bStart=true`）后生效；`AutoHunt` 的射箭冷却 `nextShot` 与超时改用 `Time.time` 与游戏时钟同源加速。
- **采药同步与一键全挖**：`UIHerbs` 总时长 `60 + 采药技能×0.5`（`SetHerbsGameStart`，技能 `GetPropert(3,3)`），锄头/按钮/药材/洞/缩放整条动画链均为 NGUI `UITweener`，`20/10/5秒` 档开局时同样将 `UIHerbs`（排除 `m_EndBackground`）下 `UITweener` 暂置 `ignoreTimeScale=false`；`AutoHerbs` 的按压间隔 `nextPress`（0.55s）与挖完防抖 `emptySince`（0.6s）改用 `Time.time` 同源加速。`EndGame()` **同步**置 `m_bEnd` 并弹结算面板（无挖矿式动画收尾段），无需 tail guard。当开启 `herbs_speed_enabled=1` 且 `herbs_duration=一键全挖` 时，`AutoHerbs` 按剩余未挖穴位 `m_iItemID` 两两配对，先写入 `m_iIndex` 再调用原生 `RewardNodeCheck(id)` 累积奖励并更新 `m_iRightCount`，视觉瞬间翻开全盘药材展示 `0.35s` 后隐藏全部 `m_ItemIcon`（防 `ReSetData()` 不清残留）并调用原生 `EndGame()` 发奖，不改 `Time.timeScale`。
- **零残留还原**：独立常驻组件 `SpeedGuard`（`DontDestroyOnLoad`，不受 `Runner` 门控挂起影响）每帧核验状态并在结算弹出、离开界面、F9 打开、Mod 停用、外部 `timeScale==0` 或退出时立即精确还原 `Time.timeScale = 1.0f` 与全部被修改的 `UITweener.ignoreTimeScale`。结算后 3 秒自动关闭（`CloseGate`）始终按现实原速计时。
- **已知上限**：有效倍率受 `Time.maximumDeltaTime` 限制（PerfBoost `physics_guard=1` 时压至 0.06s，60fps 下约 3.6x 封顶），三项加速同样适用；档位为压缩目标上限，`speed status` 的 `maxDt` 可查。

---

## 统一行为：结算面板关闭（CloseGate）

关闭逻辑集中在 `CloseGate`（`AutoMiniGame\src\Payload\CloseGate.cs`），**每个驱动各持一个实例**
（同时可能有两个小游戏界面挂着，共用静态闸门会互相冲掉"已结束"标记导致重复关闭）。
**延时严格绑定到单次小游戏实例**：

| 情况 | 行为 |
|---|---|
| 游戏判定结束（结算标记置位或结算面板出现） | 记 `due = now + 3s`，到点调该 UI 自己的 `BtnCloseOnClick(null)` |
| 倒计时内玩家手动关掉结算面板 | `MarkDone(layer)`：清待触发延时并把本实例记为已结束 → **不再补点关闭、也不再重打** |
| 该实例已关过一次（自动或手动） | `IsDone(layer)` 为真 → 驱动完全停手（不按键、不开局、不关闭） |
| 同一 UI 复用但开了新一局 | 各驱动按"新一局信号"`Rearm()`（见下表） |
| UI 对象销毁（层为 null） | `Reset()`：全清，下次新实例重新开始 |

**为何手动关闭要 `MarkDone` 而非只 `Cancel`**：宝箱/钓鱼的关闭（`ReSetData`）会清结算标记，
但**不清**残留棋面（宝箱 `m_NumList` 仍是已归一化的九格、钓鱼 `doneThisRound` 被复位）。
若只 `Cancel`（不记已结束），驱动下一帧会把残局当新局再打一遍 → `CheckEnd`/`EndGame` 再次发奖、
面板反复弹起。`MarkDone` 把"本实例已打完一局"记住，残局不再被重打；只有真正的新一局（下表信号）才 `Rearm`。
（`SetEnd`/`EndGame` 自身有 `m_bSetEnd`/`m_bEnd` 幂等守卫，结算中不会重复发奖；漏洞只在"关闭后残局重打"。）

结束判据 = **游戏自身结算标记 或 结算面板可见**（取或）：挖矿/采药/打猎/钓鱼看 `m_bEnd`，
宝箱看 `m_bSetEnd`，打铁看 `totalMoves` 耗尽/结束面板（`bGameOver` 不可靠、未采用），厨艺/花卉看结束面板。`m_EndBackground` 作补充信号
（结算面板本身会隐藏 `m_Group`，故不能只看 `m_Group`）。

**铁律：不替游戏改计时、不续时、不强制结束。** 挖矿完美命中会续时，驱动也只是正常打，
直到游戏自身计时走完、`SetEnd()` 弹面板，再开始那 3 秒倒计时。

### 各驱动的"新一局信号"（同 UI 复用时重新武装）

| 小游戏 | 信号 |
|---|---|
| 挖矿 / 采药 | `m_Group` 激活上升沿（棋盘打开） |
| 打猎 / 钓鱼 / 厨艺 | `m_bStart` 上升沿 |
| 开宝箱 | `m_TreasureBoxNode` 对象变化（主）＋ `m_NumList` 数量上升沿（兜底） |
| 花卉 | `m_GameGroup` 激活上升沿（**不是** `m_iWatering`） |
| 打铁 / 炼丹 | `m_AlchemyScene` 对象变化 |

> 花卉为何不能用 `m_iWatering`：关闭时 `ReSetData` 会把 `m_iWatering` **重置回 2**、却**不清** `m_FlowerDataNode`。
> 若以 `m_iWatering>0` 作新一局信号，游戏自己关闭就会重新抬起它 → 闸门反复 `Rearm`、残局反复重打（无限自动点击）。
> `m_GameGroup`（照料界面）只由 `BtnFlowerOnClick` 抬起，而该方法 gated 在 `Input.GetMouseButtonUp`（真实鼠标点击），
> 关闭时 `ReSetData` 会把它设回 inactive。驱动自身从不激活 `m_GameGroup`，故它是可靠的"玩家本局已选卡"信号；
> 游玩判定也加了 `m_GameGroup` 激活守卫，节点残留也不会在关闭后重打。

> 宝箱为何改用节点变化：`GameStart` 对 `m_NumList` 是**同一 List 原地 `Clear()+Add()`**（一帧内完成，
> 数量从不观察到空），故"非空上升沿"在首局后永远不触发；而每开一个新宝箱 `GameStart` 都会按
> `PlayerStatus.m_strTreasureBoxID` 重新赋一个 `m_TreasureBoxNode`，节点引用变化才是可靠的新一局信号。

---

## 附：书籍数据链路（打铁/炼丹/厨艺/花卉的前置）

```
UI 打开 → PlayerStatus.GetBookIDList(kind, type)
   kind=1 技艺 → m_AbilityIDList (List<BookTypeNode>)
   找 BookTypeNode.m_iType == type 的分组 → 返回 m_BookNodeList
```

| 玩法 | 调用 |
|---|---|
| 炼丹 | `GetBookIDList(1, 5)` |
| 打铁 | `GetBookIDList(1, 6)` |
| 厨艺 | `GetBookIDList(1, 8)` |
| 花卉 | `GetBookIDList(1, 16)` |

学会书籍走 `PlayerStatus.AddAbility(id)`：按 id 首位判 1=技艺 / 2=武学 →
`AbilityBookDataManager.GetAbilityNode(id)` → 插入对应 `BookTypeNode`。
标题界面 `m_AbilityBookNodeList` 为 null（书籍表开局才加载），故这些玩法需真实存档或 `mock` 验证。

### 文本数据读取（官方覆盖通道）

`Game.ExtractTextFile(name)`：① 散档优先 `{程序目录}Mods/{m_strVersion}/Config/TextFiles/{name}.txt`
（UTF-16LE，命中打 `Mod active`）；② 否则从 `g_TextFiles` 取资产 `"textfiles/"+name`。
`AbilityBookDataManager.LoadFile` 按 Tab 分隔解析：`id / abilityType / strAbilityID / strBookMsg / strBookImage / valueLink`。

---

## 验证状态

| 小游戏 | 状态 |
|---|---|
| 挖矿 / 采药 / 开宝箱 / 钓鱼 | 标题界面直接自动游玩，端到端通过（发奖 + 3 秒关闭） |
| 打猎 | `mock hunt`：kills=13、point=102、箭矢真实消耗 ✓ |
| 打铁 / 炼丹 | `mock alchemy 0..7`：8/8 合成、0 兜底、多数 2 步 ✓ |
| 厨艺 | `mock cooking`：4 菜完成、结算关闭 ✓ |
| 花卉 | `mock flower`：answers=4、正确事件、结算关闭 ✓ |
| 针灸（养成模式） | 真实存档：`correctId=9 matched=1 marker=UISprite orig=红tint`，正确穴位红点改绿、其余不变；纯视觉不代点击 ✓ |
| 拼图（忘忧谷-丹青） | 真实存档：自动点确定→摆满正确块→`ClickEnd`→`m_iGameResult=1`、结算 `dismissed once` ✓（单轮；多轮逻辑已实现未实测） |
| 挖矿/打猎/采药加速 | 标题界面端到端实测通过（见下"加速实测"）：整局压至目标档位、收益不变、零残留还原 ✓ |

### 边界用例（本轮新增验证）

| 用例 | 结果 |
|---|---|
| 钓鱼换饵 | 蚯蚓×3＋红虫×3 → granted=6、两种饵 `CheckItemAmount` 均归零，耗尽第一种自动切第二种 ✓ |
| 打猎封顶 | 活体 `set AutoHunt PointCap 300`＋充足箭 → 约 50s `capped=True`、`m_iPoint=304`（跨过封顶那一击后精确停手）✓ |
| 宝箱手动提前关闭 | 结算后 3s 内手关 → `MarkDone`、`m_bSetEnd` 持续 False、无二次发奖、无补点关闭 ✓（修复前会残局重打） |
| 宝箱新一局 | 换宝箱节点（M000105→M000106）→ `Rearm`、自动打完、`dismissed once` 单次关闭 ✓ |
| 采药挖完即结束 | 新局挖满 50 洞、`m_bEnd=True` 瞬间 `m_iRightCount=25`（全对）→ 是"挖完"触发而非计时到点 ✓ |
| 采药新一局 / 关闭 | `m_Group` 激活上升沿 `Rearm`、结算后 `dismissed once` 单次关闭 ✓ |
| 花卉无限自动点击 | **已修复**：旧 `m_iWatering` 信号被游戏关闭重置→反复重打（曾自动刷 22 局）。改 `m_GameGroup` 信号后，单局 answers=2、`dismissed once`×1、`re-armed`×0，关闭后静默等待玩家再次选卡 ✓ |
| 养成模式采药/挖矿不自动 | **已修复**：养成模式隐藏 `GameExplanation`/`BtnStart`，旧逻辑只点可见开局按钮→卡死。改为"棋盘打开(`m_Group`激活)且未开局"时直接调 `BtnStartOnClick(null)` 开局。`mock herbs` 复现：采药自动开局挖满 50 洞 rightCount=25 单次关闭 ✓ |
| 挖矿无限循环 | **已修复**：上一条的"未开局就自动开局"兜底，会在计时到点 `m_bStart` 落下、但 `SetNext→SetEnd` 还没弹结算的空档反复重开（每次 `CheckOverTiem` 把 `m_fOverTime` 重置为 now+60）→ 无限刷。兜底加守卫 **`m_iAllGet==0` 才开局**：已采到矿(`m_iAllGet>0`)说明本局已打过、正等结算，绝不重开；`ReSetData` 关闭时清零 `m_iAllGet`，真实重进又是新局。受控状态验证：棋盘开+`m_bStart=false`+`m_iAllGet=7` → 驱动不再调开局 ✓（整局需真实存档，标题界面 `CheckOverTiem` 无挖矿数据无法跑满） |

> **养成模式真实存档自测（用户实测，2026-11-26）**：基本全部通过。日志显示厨艺/采药/炼丹均为"单次 `dismissed once`＋玩家主动重进才 `re-armed`"，花卉单次关闭，无无限循环。上述三处修复（花卉信号、养成自动开局、挖矿开局守卫）在真实存档下成立。

### 加速实测（2026-12-15，标题界面，采药加速新增后全量回归）

| 用例 | 结果 |
|---|---|
| 采药 10秒档 | 第1局 `base=60.0s scale=6.00x tweens=300`、`elapsed=9.97s`、presses=50；第2局技能升 12 后 `base=66.0s scale=6.60x`、`elapsed=9.14s`、`m_iRightCount=25`（全对），结算面板采药 12→24、医术 5→10、6 种药材发奖 ✓ |
| 采药基准随技能动态 | 第3局技能 24 → `base=72.0s scale=7.20x`（`60+技能×0.5` 实时读取）✓ |
| F9 让出/恢复 | 局内 `mgr open` → `restored reason=ModManager open`；`mgr close` → 重新 apply 且基准保留 ✓ |
| 局内开关 | `speed off` → `restored reason=config disabled`；`speed on` → 重新接管（门控复位后基准按剩余时长重读，与挖矿/打猎同语义）✓ |
| 采药原版（加速关） | 全程无 apply、无 tween 补丁，实测 63.6s（对比加速局 \~10s，约 6.4x 压缩）；挖完即结算路径 1x 正常 ✓ |
| 采药一键全挖（2026-12-19） | 第 1/2 局连续入局均一次性完成全图挖掘与结算：`pairs=25`、`m_iRightCount=25`、`m_HerbsRewardNodeList=6`（共 50 株，采药 `0→12` / 医术 `0→5`）、3s 自动关闭仅触发一次（`dismissed once`）；切回 `10秒` 档回归 `base=72.0s scale=7.20x tweens=300 elapsed=8.27s`，终态 `timeScale=1.00 patchedTweens=0`、全套件 `errors=0`（`chain=8 mod=8`） ✓ |
| 挖矿回归 | `base=60.0s scale=6.00x tweens=40`、命中 factor 0.48\~0.49、`elapsed=10.14s` 还原 ✓ |
| 挖矿窗口缩放低帧加固（2026-12-20） | `WindowScale 1718x1360` + `5秒` 档全矩阵：144 FPS（23 击/23 连击/5.05s）、48 FPS ×3 局（24/24/25 击/0 断连击/0 死锁/\~5.1s）、25 FPS ×2 局（自适应 9.04→11.21x/24/24 击/0 断连击/\~5.7s）、15 FPS ×1 局（自适应 6.52x/23 击/23 连击/10.65s）、杜康村 `M0005` 实景 61 FPS 含波动（7.83→11.12x/25 击/25 连击/7.04s）及原版 1x 回归（`factor=0.48 t≈0.62s`），全过程 `CloseGate` 单次关闭、`timeScale=1.00`、`maxDt=0.060` 零残留、`errors=0` ✓ |
| 打猎回归 | `mock hunt` → `base=90.0s scale=9.00x`、箭耗尽由游戏结束、`elapsed=2.34s` 还原；测后 `DebugAutoStart` 复位＋`reload` ✓ |
| 零残留 | 终态 `timeScale=1.00 patchedTweens=0`；`health` errors=0、chain=8 mod=8 ✓ |

> 本机标题界面帧率极高（Runner \~1000 ticks/s），`maxDt=0.060`（PerfBoost physics_guard）未构成瓶颈，实测耗时与目标档位吻合；低帧率机器有效倍率仍受 `Time.maximumDeltaTime` 封顶（见 §11）。
