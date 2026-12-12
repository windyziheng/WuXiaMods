# 侠客风云传 UI / 立绘设计风格分析（含引用证据）

> 目的：为后续 **UI 调整类 Mod** 提供风格基线与机制依据。
> 证据目录：`Mods\Common\analysis\ui-style\`（下文简称 `ev\`）；所有结论均标注出处。
> 取证四通道：① 磁盘资源勘察 ② 游戏内反射/IL（公共 REPL）③ 截图目视 ④ 像素采样。
> 注：本目录引用的文本/IL 证据在 `Common\analysis\ui-style\`（入库）；截图与纹理像素证据**仅本地保留**（公开仓库按 `.gitignore` 排除游戏衍生内容），复现命令见 §9。
> 调查时游戏版本 **1.0.3.1**（窗口标题，`ev\shot-01-main-menu.png` / `ev\shot-07-original.png`）。

---

## 1. 引擎与 UI 框架

| 事实 | 值 | 证据 |
|---|---|---|
| Unity 版本 | **4.6.9f1** | `wuxia_Data\mainData` 与 `resources.assets` 序列化头版本串（本次勘察） |
| UI 框架 | **NGUI 3.x**（UILabel:UIWidget、UISprite/UITexture:UIBasicSprite、UIPanel:UIRect、UIAtlas/UIFont/UITextList） | `ev\members-UILabel.txt`、`members-UISprite.txt`、`members-UITexture.txt`、`members-UIPanel.txt`、`members-UIAtlas.txt`、`members-UIFont.txt`、`members-UITextList.txt` |
| 设计分辨率 | **1920×1080**，`scalingStyle=Constrained`，`minimumHeight=1080`、`maximumHeight=1536`、`fitWidth/fitHeight=True` | `ev\fields-UIRoot.txt`（运行时 UIRoot 实例字段） |
| UI 根 | 单一 `UI Root`（含 Camera + 14 个 cForm 子对象） | `ev\tree-UIRoot.txt` |
| 界面注册表 | `UIManager` = `Dictionary<Type, UILayer>`，14 层（UIForm/UITime/UIMovie/UIStart/UIAchievement/UITalk/UIWordImage/UISystem/UIStatus/UIMapMessage/UILoad/UISaveLoad/UIStore/UIQuestion） | `ev\ui-layers.txt`；架构见 `Common\docs\architecture.md` §5 |
| 界面预制体来源 | `Config\cForm.pk`（411MB）+ 语言补丁 `cFormPatch_ch.pk` / `cFormPatch_en.pk` | `ev\il-Game-Awake.txt` IL_03FB–0423、IL_04D7；磁盘目录勘察 |

**对 Mod 的含义**：所有坐标/尺寸都在 1920×1080 设计空间；NGUI 的 `UIRect` 锚定 + `UIPanel.depth` 决定布局与遮挡；改布局优先动 `transform.localPosition/localScale` 与锚定，而不是改分辨率。

## 2. 美术风格：四档人物 + 水墨场景 + 文房材质隐喻

### 2.1 人物立绘四档（同一世界观、四种画风）

| 档位 | 使用场合 | 风格描述 | 证据（截图/像素） |
|---|---|---|---|
| **写实水墨** | 标题/开局_key art、事件 CG | 灰褐单色水墨、飞白笔触、墨点飞溅、纸纹底；人物比例写实、动态构图 | `ev\shot-07-original.png`（三人武者 sepia 水墨）、`ev\shot-01-main-menu.png`（独坐剑客灰墨） |
| **半写实胸像** | 存盘卡头像、大地图头像 | 正常头身比、赛璐璐+软渐变、粗墨线描边；命名 `B1<编号>`，280×330 ARGB32 | `ev\shot-bigmap-couplet.png`（10 张存盘卡共用同一少侠半身像）；像素 `ev\textures\portrait-bighead-B100001.png`（db791b3b…5eda） |
| **半身墨溅** | 养成对话事件图 | 半写实半身+飞白墨溅笔触衬底、透明底；命名 `<编号>`，600×600 ARGB32 | 像素 `ev\textures\portrait-talkevent-100014.png`（6482581c…71f0）、`portrait-talkevent-100023.png`（bd270bce…5ab6） |
| **Q 版（chibi）** | 养成站桩对话、小游戏、左上玩家头像 | 约 2.5–3 头身、大头大眼、粗黑描边、赛璐璐平涂+少量渐变；表情夸张（哭喊/汗滴/闭眼抚琴）；命名 `<编号>_<表情>`，640×640 | `ev\shot-01-current.png`（四徒+师父）、`ev\shot-final-question.png`（哭喊主角+抚琴仙音）、`ev\shot-06-develop-house.png`（左上头像）；像素 `ev\textures\portrait-qhead-100021_03.png`（de07f66e…dd5b，抱兔大笑=_03 表情变体） |

- Q 版立绘带**表情/朝向/动画**维度：`TalkNpcQHeadNode { m_strNpcQName, m_iDirectionSet, m_strMood, m_iAniLoop }`（`ev\members-TalkNpcQHeadNode.txt`）——同一角色有多套 mood 图，替换立绘需按 mood/方向成套替换。像素实证：`100021_03` 即 100021 的 `_03` 表情变体（大笑），与 `m_strMood` 维度吻合。
- 立绘包归属（像素取证三档）：`B1*`→`BigHead.pk`/`MapHead.pk`；半身墨溅→`DevelopTalkEvent.pk`；Q 版→`DevelopQHead.pk`（Load key 前缀 `2dtexture/gameui/develop/developqhead/`，`ev\ilall-UIDevelop.txt` IL_0749）。
- 背景一律**手绘水墨场景**（室内木构/书法挂轴/盆景；山水瀑布/松亭），低饱和土色+墨绿，与人物粗描边形成"纸面绘画"统一感（`ev\shot-01-current.png`、`ev\shot-final-question.png`）。

### 2.2 UI 材质隐喻（"文房四宝"式拟物）

| 隐喻 | 出现位置 | 证据 |
|---|---|---|
| 卷轴/纸 | 养成底部状态栏（展开卷轴+木轴+紫流苏）、问答卷面板、小游戏说明纸底 | `ev\shot-01-current.png`、`ev\shot-final-question.png`、`ev\shot-mining-01.png` |
| 木构/漆器 | 左上名牌框、顶部斗拱横梁、按钮底座 | `ev\shot-01-current.png`、`ev\shot-bigmap-couplet.png` |
| 玉石 | 存盘卡墨绿底、激活页签翠绿渐变、圆形玉质关闭钮 | `ev\shot-bigmap-couplet.png` |
| 灯笼/葫芦 | 右上时间红灯笼（竖排"第二年/一月/中旬"）、左上葫芦形计数 badge | `ev\shot-01-current.png` |
| 笔触/撕纸 | 小游戏"开始"按钮=撕纸笔触块 | `ev\shot-mining-01.png` |
| 回纹/云纹 | 存盘卡四角回纹金边、纸底暗纹书法与云卷 | `ev\shot-bigmap-couplet.png` |
| 对话气泡 | 白底粗黑描边圆角气泡+尾巴；选项为灰褐圆角条 | `ev\shot-01-current.png`、`ev\shot-final-question.png` |

**风格基线结论**：新 UI 元素应沿用"纸/木/玉/墨"材质 + 粗墨描边 + 回纹金边 + 竖排汉字点缀；避免扁平化/现代渐变/无描边白卡，否则与整体水墨拟物语言冲突。

## 3. 调色板（像素采样，定量）

采样方法：`System.Drawing` 点采样 + 区域直方图主色（`ev\palette-samples.txt`）。

| 语义 | HEX | 出处 |
|---|---|---|
| 存盘卡墨绿底 | `#072E1A` | bigmap-couplet (600,300) |
| 存盘屏纸金底 | `#BBAD68` | bigmap-couplet (100,600) |
| 人名朱砂橙 | `#BF683F` | bigmap-couplet 区域(420,225)-(560,255) |
| 未激活页签漆褐/黑 | `#735028` / `#000705` | bigmap-couplet 区域(1330,35)-(1580,85) |
| 养成卷轴纸白 | `#CCC9B5` | shot-01-current (960,1000) |
| 时间灯笼红 | `#7F1615` / `#AE1311` | shot-01-current (1855,160)+区域 |
| 对话气泡白 | `#FFFFFF` | shot-01-current (1300,150) |
| 门派徽记绿 | `#588F33` | shot-01-current (300,980) |
| 小游戏羊皮纸 | `#C2A690` | mining-01 (300,300) |
| 笔触按钮灰褐 | `#B09D94` | mining-01 (1300,580) |
| 对话选项条灰褐 | `#BAAEA1` | final-question (1000,960) |
| 正确答案绿（本 Mod 高亮） | `#00FF00` | final-question 区域(990,750)-(1080,775) |

语义色代码（NGUI 内联颜色码机制）：悬停红 `[A50000]`、正常黑 `[000000]`（`ev\il-TextParser-ChangeColor.txt` + AnswerHighlight 逆向）；对话选项不吃内联码，需直接改 `UILabel.color`（`ev\il-UITalk-SetSelectTalk.txt` + AnswerHighlight README）。

## 4. 字体与排版

- **动态 TTF 四族**（运行时 `fonts` 实测，`ev\fonts.txt`，13 个 Font 资产）：`wuxiaText`（正文）、`wuxiaName`（名字）、`wuxiaTextFont`、`wuxiaYoungFont`，全部 `dynamic=True`、资产默认 `fontSize=16`，各自挂独立动态 `Font Texture` 图集；另有 `Arial`/`arial effecttool`/`arial effecttool msg` 辅助字体。`UIFont "ChnieseFont"`（游戏自身拼写）按 `mFontUsage` 分发 wuxiaText（56 处引用）/wuxiaName（6 处）——`ev\fields-UILabel.txt`。
- 字号实例：灯笼竖排标签 `mFontSize=23`、`mColor=RGBA(1,1,1,1)`（同上）——实际渲染字号由 UILabel 实例覆盖，资产 16 仅为默认。
- 排版特征：标题/名牌用**楷体/笔楷风格**，正文/数据用**黑体**；时间、状态栏属性名、回合数用**竖排**（`ev\shot-01-current.png`、`ev\shot-bigmap-couplet.png` 目视）。
- 字体资产在内存中解密后可用公共命令 `fonts` 列出（dynamic/size/图集），`atlas` 列图集 sprite 矩形——见 §8 与 `Common\docs\repl.md`。

## 5. UI 结构与命名约定（改 UI 的寻址地图）

- 层级：`UI Root → Camera(Anchor→Overlay 三层) + cForm<Name>`；每个 cForm 内 `Group`（总开关）→ `XxxBackground/Base`（底图）→ `Btn*`/`Label*`/`Lbl*`/`Texture`/`Sprite`/`Icon`（ widgets）——`ev\tree-UIRoot.txt`（含 cFormDevelop/cFormEmergency/cFormRelay 等未注册进 UIManager 字典的常驻对象）。
- **按钮状态对**：`BtnXxxOn` / `BtnXxxOff`（选中/未选中两对象互斥显隐）、`BtnXxxDown`（按下态）——tree 中大量实例（cFormStore/cFormSaveLoad/cFormRelay）。改按钮外观需同时改 On/Off 两套。
- **底图命名**：`XxxBackground`、`XxxBase`、`TitleBackground`、`PropertyBackground`；整幅背景用 `UITexture`（独立 Texture2D），小图用 `UISprite`（图集）。
- 文本节点：`Label*`/`Lbl*`/`*Explain`/`*Title`/`*Name`；提示浮层 `ToopTip`（游戏拼写）/`ToolTip1/2`。
- 实例：`UITexture.mTexture = Texture2D(home_page001)` 1924×1080（`ev\fields-UITexture.txt`）；`UISprite.mAtlas = UIAtlas(DevelopBase)`、`mSpriteName = "home_page002_02"`（`ev\fields-UISprite.txt`）。注意 **home_page001 是 Texture2D 对象名**，Load key 为包内全路径（推断 `2dtexture/gameui/develop/developbackground/home_page001`，拼接逻辑见 §6.2）——散文件覆盖必须用 key 而非对象名。
- 养成主界面：`UIDevelop.m_astrTextureID = DevelopBtn_21..60`（按钮贴图 ID 表）、`m_Painting = UIAtlas(Painting)`、`m_TalkEvent = UIAtlas(PaintingGame)`（`ev\fields-UIDevelop.txt`）。

## 6. 资源组织与加载/覆盖机制（UI Mod 的关键机制）

### 6.1 包目录 ↔ 运行时注册表（一一对应）

磁盘 `Image\*.pk` / `Config\*.pk` 与 `Game` 静态字段对应（`ev\members-Game.txt`）：
`g_MapHeadBundle/g_BigHeadBundle/g_DevelopBackground/g_DevelopTalkEvent/g_DevelopQHead/g_AbilityBook/g_Routin/g_Item/g_NeigongBundle/g_FlowerImage/g_UIEnd/g_LoadBackground/g_Achievement/g_cForm`（类型 **PatchAssetBundle**）；补丁包 `g_ImagePatch(Image/Patch.pk)`、`g_ImageFirstPatch(Image/Patch01.pk)`、`g_cFormPatch(ch/en)`；普通包 `g_TextFiles/g_SmallGame/g_Movie/g_EffectText`。

- 立绘/头像分包：`BigHead.pk`(66MB 大头)、`MapHead.pk`(289MB 大地图头像)、`DevelopQHead.pk`(498MB Q 版头)、`DevelopTalkEvent.pk`(254MB 对话事件图)、`DevelopBackground.pk`(184MB 养成背景)、`UIEnd.pk`(268MB 结局图)。
- 磁盘包**加密**：所有 Image pk 前 16 字节同为 `B7 58 AF 21 C8 93 99 01 5D 96 F6 3D D0 52 DC 6D`（本次勘察；另见 `Common\docs\architecture.md` §1）→ **不能直接改包**，只能走覆盖通道或运行时替换。

### 6.2 三级加载顺序与散文件 PNG 覆盖通道（IL 实证）

`PatchAssetBundle.Load(name)`（`ev\il-PatchAssetBundle-Load.txt`）：
1. **IL_0000–0042**：`File.Exists(strOutSidePath + name + ".png")` → 命中则 `new Texture2D(2,2,…)` + `File.ReadAllBytes` + `LoadImage` 直接返回散文件 PNG；
2. **IL_004A–0088**：遍历 `patchAssetBundleList`（Patch.pk/Patch01.pk 或 cFormPatch）`Contains/Load`；
3. **IL_0089+**：回落 `origAssetBundle.Load`。

`strOutSidePath` 赋值（`ev\il-PatchAssetBundle-CreateFromFile.txt` IL_0000–001E）：`= 包路径去扩展名 + "/"`，且为 **static、后创建者覆盖**。`Game.Awake` 创建顺序以 `Image/Achievement.pk` 收尾（`ev\ilall-Game.txt`、`ev\il-Game-Awake.txt` IL_04D7 起），运行时基路径实测 `H:/SteamLibrary/steamapps/common/Tale of Wuxia/`（`wuxia_Data\output_log.txt` 的 `g_strDataPathToApplicationPath` 日志）。
→ 散文件覆盖目录 = **最后一次 `CreateFromFile` 的包路径去扩展名 + "/"**（静态 last-wins），文件名 = **Load 的字符串 key + ".png"**。对任何 PatchAssetBundle 的 Load 生效。

**本轮实证（已验证，含两处关键修正）**：

1. **key 是全路径，不是对象名**。`UIDevelop.SetStartEnvironment` 的 Load key 为 `2dtexture/gameui/develop/developbackground/060400HIP`（`ev\ilall-UIDevelop.txt` IL_0005–000A）；`SetTalkScene` 用前缀 `2dtexture/gameui/develop/developbackground/` + `DevelopQuestNode.m_strBackgroundImage` 拼接（IL_0127/014E）。把标记 PNG 放在 `Image\Achievement\home_page001.png`（对象名）**不命中**；放在 `<根>\2dtexture\gameui\develop\developbackground\060400HIP.png` 才命中。
2. **根目录随场景变化**。主菜单启动序以 `Image/Achievement.pk` 收尾 → 根 = `Image\Achievement\`；进入养成时 `Game.ToLoadScene` 按序重建 bundle，**以 `Image/MapHead.pk` 收尾**（`ev\il-Game-ToLoadScene-MoveNext.txt` PC14）→ 根变为 `Image\MapHead\`。同一标记文件在 Achievement 根下无效、移到 MapHead 根下立即生效。
3. **每次 Load 都重查 File.Exists**（IL 无缓存分支）；已赋值给 widget 的旧图保留到下一次 Load。故放文件后需触发对应 Load（本轮用 `call UIDevelop SetStartEnvironment`）。
4. 覆盖分支 `new Texture2D(2,2,…)+LoadImage` **不设 name**（IL_001F–0042）→ 覆盖图在 `textures` 里无名，取证以截图为准。

实证链：`ev\shot-06-develop-house.png`（正常室内，2c3f00c7…f941）→ 放置标记 PNG → `ev\shot-07-override-magenta.png`（品红+黑带标记，8ec663bb…cbb5）→ 删除标记并重 Load → `ev\shot-08-develop-restored.png`（恢复原图，5b33d150…55d5）。原室内背景像素另存 `ev\textures\develop-house-060400HIP.png`（1920×1080，66678b85…ff54）。

### 6.3 文本覆盖通道

`Game.ExtractTextFile(name)` 优先读 `Mods\<版本>\Config\TextFiles\<name>.txt`（UTF-16LE、Tab 分隔）——`Common\docs\architecture.md` §2（已反汇编确认）。改文案/题库走这里，无需碰包。

### 6.4 养成场景机制与无点击导航（REPL 配方）

- **养成不切换 Unity 场景**：`Game.ToLoadScene` 的 `sName=="Develop"` 分支只 `Main.CreateUI("cFormDevelop")` + 回调收尾（`ev\il-Game-ToLoadScene-MoveNext.txt` IL_052D–05B2），`Application.loadedLevelName` 保持 **"Loading"**。室内/室外是 UIDevelop 背景组（`m_BackgroundGroupList`/`m_ScenesBackgroundTexture`）与 `MapData.SetInOutSide` 的显隐切换，不是场景加载——UI Mod 不要按场景名判断养成状态，用 `objects cFormDevelop` 的 active 状态。
- **无点击读档配方**（合成点击受前台抢占影响不稳定，本轮全程用 REPL 调用替代）：
  1. `call UIStart OnGameLoadClick null` 打开存盘表单；
  2. `set UISaveLoad m_iIndex <槽位号-1>`（槽位两列排布：左奇右偶，`ev\shot-02-saveload.png`）；
  3. `call UISaveLoad LoadData`（直接读档；正常按钮流程会先隐藏表单，直调需补下一步）；
  4. 等 Loading 完成后 `call UISaveLoad BtnCloseOnClick null` 关掉残留表单，露出 cFormDevelop。
- 室内背景 Load key 实例：`2dtexture/gameui/develop/developbackground/060400HIP`（`SetStartEnvironment`）；回合结束图 key `…/DM99999`（`ev\ilall-UIDevelop.txt` IL_008F/026F）。

## 7. 交互与变色机制

- 文考选项：游戏用 `TextParser.ChangeColor(text, "[RRGGBB]")` 重着色（悬停 `[A50000]`），**鼠标事件会重置颜色** → 持久染色需每帧重申（AnswerHighlight 的先例）。
- 对话选项：`UILabel.color` 直接 tint（不吃内联码），需保存/恢复原色防串色（同上）。
- 按钮显隐状态对（On/Off）与 `Group.activeSelf` 是界面开关的总闸（tree 证据）。

## 8. 对后续 UI Mod 的路线建议

| 路线 | 机制 | 适用 | 风险/注意 |
|---|---|---|---|
| A 散文件 PNG 覆盖 | §6.2 通道（**已实证**）：`<最后创建包目录>\<Load key 全路径>.png` | 换背景/立绘/按钮贴图，**零代码** | key≠对象名；根目录随场景 last-wins（主菜单 Achievement / 养成 MapHead）；放文件后需触发对应 Load；覆盖图无名，截图取证 |
| B 图集替换 | `UIAtlas.mReplacement`（NGUI 内置换图集钩子，`ev\members-UIAtlas.txt`） | 整套小图换肤 | 需 sprite 名/矩形对齐（`atlas <名>` 导出矩形） |
| C 运行时 widget 修改 | 公共 REPL `set/call` 或新 Mod：`UILabel.color/mFontSize/mText`、`UITexture.mTexture`、`UISprite.mSpriteName`、transform/锚定、`UIPanel.depth` | 布局/配色/字号微调、动态主题 | 悬停重着色需每帧重申；On/Off 双套同改 |
| D 文案数据覆盖 | §6.3 TextFiles 通道 | 标签/题库/说明文字 | UTF-16LE + Tab 格式 |
| E 结构重排 | 按 §5 命名约定寻址 cForm 子树 | 大改布局 | 设计空间 1920×1080；NGUI 锚定/depth 顺序 |

**验证手段**（公共层已具备）：`textures/savetex/fonts/atlas` 取证 → 改后 `shot` 截图对比 → `selftest`/`Test-ModHealth.ps1` 回归 → `Get-ModLog.ps1 -ErrorsOnly` 盯异常。

## 9. 证据索引与复现

`ev\` 内文件（本次调查产出）：
- 截图：`shot-01-current.png`(sha256 517de173…09bd)、`shot-01-main-menu.png`(9418c755…574a)、`shot-07-original.png`(bfcf82d9…023e00)、`shot-bigmap-couplet.png`(2f3e5026…c9b)、`shot-final-question.png`(146cbaa3…d23)、`shot-mining-01.png`(59dba25e…62d)、`shot-02-saveload.png`(72eedfed…7aed)、`shot-06-develop-house.png`(2c3f00c7…f941)、`shot-07-override-magenta.png`(8ec663bb…cbb5，覆盖实证)、`shot-08-develop-restored.png`(5b33d150…55d5，恢复对照)
- 像素导出 `textures\`：图集/标题 `DevelopBase.png`、`SaveLoad.png`、`TalkBubbleBase.png`、`TimeBase.png`、`Titlebase.png`、`Wooden_Atlas.png`、`Title_main_bg.png`、`Title_main.png`；立绘三档 `portrait-bighead-B100001.png`(db791b3b…5eda)、`portrait-talkevent-100014.png`(6482581c…71f0)、`portrait-talkevent-100023.png`(bd270bce…5ab6)、`portrait-qhead-100021_03.png`(de07f66e…dd5b)；背景 `develop-house-060400HIP.png`(66678b85…ff54)
- 运行时 dump：`ui-layers.txt`、`tree-UIRoot.txt`、`fields-UIRoot.txt`、`fields-UILabel.txt`、`fields-UITexture.txt`、`fields-UISprite.txt`、`fields-UIDevelop.txt`、`members-{UILabel,UISprite,UITexture,UIFont,UIAtlas,UIRoot,UIPanel,UITextList,UIForm,UIDevelop,Game,PatchAssetBundle,ImageData,TalkNpcQHeadNode}.txt`、`types-UI.txt`(74 类)、`types-Head.txt`、`scene.txt`、`fonts.txt`、`textures-all.txt`、`atlas-list.txt`、`atlas-DevelopBase.txt`、`atlas-TalkBubbleBase.txt`
- IL：`il-PatchAssetBundle-Load.txt`、`il-PatchAssetBundle-CreateFromFile.txt`、`il-PatchAssetBundle-CreateOrigAssetBundle.txt`、`il-Game-Awake.txt`、`il-Game-Start.txt`、`ilall-Game.txt`、`il-TextParser-ChangeColor.txt`、`il-UITalk-SetSelectTalk.txt`、`ilall-UIDevelop.txt`、`il-Game-ChangeToLoadingScene-MoveNext.txt`、`il-Game-ToLoadScene-MoveNext.txt`
- 采样：`palette-samples.txt`

复现命令（游戏运行时；注意 `SplitArgs` 丢弃空引号 token，`textures ""` 会把限数当过滤串，须用非空子串）：
```powershell
Send-Cmd.ps1 -Mod AutoMiniGame "ui" / "tree `"UI Root`" 3" / "fields UIRoot" / "fields UILabel"
Send-Cmd.ps1 -Mod AutoMiniGame "textures B1 60" / "textures 1000 60" / "atlas DevelopBase" / "fonts"
Send-Cmd.ps1 -Mod AutoMiniGame "savetex B100001 `"ev\textures\portrait-bighead-B100001.png`""
# 覆盖通道实证配方（§6.2）：先按当前场景确定根目录（养成=Image\MapHead），
# 放 <根>\2dtexture\gameui\develop\developbackground\060400HIP.png，再：
Send-Cmd.ps1 -Mod AutoMiniGame "call UIDevelop SetStartEnvironment"   # 触发 Load → shot 对比
# 无点击读档（§6.4）：
Send-Cmd.ps1 -Mod AutoMiniGame "set UISaveLoad m_iIndex 1" / "call UISaveLoad LoadData" / "call UISaveLoad BtnCloseOnClick null"
```

## 10. 本轮完成状态与遗留事项

原"待补"三项已全部完成（无需再重启）：
1. ✅ `fonts` 清单与 `scene` 回显复核（§4；unity=4.6.9f1、screen=1920×1080）；
2. ✅ 立绘三档 + 背景 + 8 张图集/标题原图像素导出（§2.1、§9 `textures\`）；
3. ✅ 覆盖通道实证并修正两条规则（key=全路径、根目录 last-wins 随场景变化；§6.2 实证链 shot-06→07→08）。

遗留事项（均已处置或可回滚）：
- 测试散文件与 `Image\Achievement\`、`Image\MapHead\` 目录**已删除**（目录原不存在，系本轮创建）；游戏背景已恢复原图（shot-08）。
- 取证期间用 REPL 加载了用户存盘 **槽位 02**（养成 第二年一月初，室内），游戏当前停留在该养成进度；`auto all on` 已恢复。未写任何存档。
- 合成点击（GameTools focus/click）受 Windows 前台抢占影响不可靠——后续 UI 自动化优先 REPL `call` 配方（§6.4）。
- 早前为创建 `Image\Achievement` 授予的 ACL 变更仍有回滚脚本：`Mods\Common\acl-recovery\acl-backup-*.ps1`（如不再需要散文件目录可执行恢复）。
